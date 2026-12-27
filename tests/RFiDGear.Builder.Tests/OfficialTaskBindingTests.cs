using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;

internal static class OfficialTaskBindingTests
{
    private static void Check(bool value)
    {
        if (!value) throw new InvalidOperationException("Unexpected original host project, bindings or acceptance status.");
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("Malformed original task or credential accepted.");
    }

    internal static void Verify()
    {
        var shells = TaskShellLibrary.Load(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "assets", "task-shells")));
        var refs = new HashSet<string>(StringComparer.Ordinal);
        foreach (var algorithm in new[] { "DF_KEY_AES", "DF_KEY_DES", "DF_KEY_3K3DES" })
        foreach (bool extension in new[] { false, true })
        {
            using var fixture = new OfficialProjectFixture(shells, algorithm, extension);
            var result = fixture.Build;
            var expected = result.Bindings.ToDictionary(b => b.Reference);
            var secrets = fixture.Definition.Productive.ApplicationKeys.Values.SelectMany(k => k)
                .Append(fixture.Definition.Productive.PiccKey.Value).Append(fixture.Definition.Transport.PiccKey.Value)
                .Append(fixture.Definition.Transport.ApplicationKeys[algorithm]).ToArray();
            void NoKeys(string data) => Check(!secrets.Any(k => data.Contains(k, StringComparison.OrdinalIgnoreCase)) &&
                !data.Contains("secret://", StringComparison.OrdinalIgnoreCase));
            NoKeys(JsonSerializer.Serialize(result));
            Check(result.Preflight.Status == "OK" && result.Preflight.Projects.Count == (extension ? 6 : 7));
            var directory = result.ProjectDirectory;
            Check(ProjectPreflight.InspectArtifacts(directory).Status == "OK" &&
                !File.Exists(Path.Combine(directory, "Synthetic_CardRecognition_ReadOnly.rfPrj")));
            foreach (var path in Directory.EnumerateFiles(directory, "*.json")) NoKeys(File.ReadAllText(path));
            foreach (var path in Directory.EnumerateFiles(directory, "*.rfPrj"))
            {
                var document = RfPrjArchive.Load(path);
                OfficialTaskBindings.Validate(document);
                foreach (var task in document.Tasks)
                {
                    NoKeys(task.ToString());
                    foreach (var item in task.Descendants("KeyBindingEntry"))
                    {
                        var reference = item.Element("Reference")!.Value;
                        Check(refs.Add(reference) && expected.Remove(reference, out var b) &&
                            b.TaskType == TaskXml.Get(task, "SelectedTaskType") && b.Slot == item.Element("Slot")!.Value &&
                            b.TaskIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) == TaskXml.Get(task, "CurrentTaskIndex"));
                    }
                }
            }
            Check(expected.Count == 0 && result.Bindings.Any(b => b.Slot == "desfire.app.old") == !extension &&
                result.Bindings.Any(b => b.Slot == "desfire.picc.new") == !extension);
            if (extension || algorithm != "DF_KEY_AES") continue;
            var coding = Path.Combine(directory, "Synthetic_Kodierung.rfPrj");
            void Mutate(Action<XElement> change)
            {
                var doc = RfPrjArchive.Load(coding);
                var task = doc.Tasks.First(t => t.Descendants("KeyBindingEntry").Count() == 3);
                change(task);
                Reject(() => OfficialTaskBindings.Validate(doc));
            }
            Mutate(t => t.Element("KeyBindings")!.Remove());
            Mutate(t => t.Add(new XElement(t.Element("KeyBindings")!)));
            Mutate(t => t.Descendants("Slot").First().Value = "desfire.read");
            Mutate(t => t.Descendants("ProviderId").First().Value = "local");
            Mutate(t => t.Descendants("Reference").First().Value = "job/" + Guid.Empty.ToString("N"));
            Mutate(t => t.Descendants("Reference").First().Value = t.Descendants("Reference").Last().Value);
            Mutate(t => TaskXml.Set(t, "DesfireAppKeyCurrent", secrets[0]));
            Mutate(t => TaskXml.Set(t, "DesfireReadKeyCurrent", RfPrjSecretProtection.ReferencePrefix + "old"));
            Mutate(t => TaskXml.Set(t, "SelectedTaskType", "PICCAuthCheck"));
            Mutate(t => TaskXml.Set(t, "SelectedDesfireAppKeySettingsCreateNewApp", "ChangeKeyUsingKeyNo"));
            Mutate(t => TaskXml.Set(t, "SelectedDesfireAppKeyEncryptionTypeTarget", "unknown"));
            Reject(() => OfficialTaskBindings.BindGenerated(RfPrjArchive.Load(coding)));

            var hostPath = Path.Combine(directory, "rfidgear.host-contract.json");
            var text = File.ReadAllText(hostPath);
            var altered = JsonNode.Parse(text)!;
            altered["executionApproved"] = true;
            File.WriteAllText(hostPath, altered.ToJsonString());
            Check(ProjectPreflight.InspectArtifacts(directory).Issues.Any(i => i.Code == "HOST_LAYOUT"));
            File.WriteAllText(hostPath, text);
            var readerPath = Path.Combine(directory, "card-recognition.plan.json");
            File.Delete(readerPath);
            Check(ProjectPreflight.Inspect(ProjectJson.Load(fixture.Source), fixture.Profiles, fixture.Source, directory,
                ProjectPreflightScope.Operational).Issues.Any(i => i.Code == "HOST_LAYOUT"));
            Check(ProjectPreflight.InspectArtifacts(directory).Issues.Any(i => i.Code == "HOST_LAYOUT"));
        }
        using var master = new OfficialProjectFixture(shells, "DF_KEY_AES", false, coding: false);
        Check(master.Build.Preflight.Projects.Count == 3 && !master.Build.Bindings.Any(b => b.Slot == "desfire.picc.new"));
    }
}
