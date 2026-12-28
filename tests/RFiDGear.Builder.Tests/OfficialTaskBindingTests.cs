using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;
using RFiDGear.Builder.Runtime;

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

    internal static void SessionRevalidation()
    {
        var shells = TaskShellLibrary.Load(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "assets", "task-shells")));
        using var sample = new OfficialProjectFixture(shells, "DF_KEY_AES", false);
        var service = new SecureOperationalSessionService();
        var root = Path.Combine(Path.GetDirectoryName(sample.Source)!, "sessions");
        SecureOperationalSession Open() => service.Materialize(sample.Definition, sample.Profiles, shells,
            sample.Source, "synthetic", root);
        void Changed(SecureOperationalSession session) =>
            Check(session.CheckCurrent().Issues.Single().Code == "SESSION_CHANGED");

        var other = Directory.CreateDirectory(Path.Combine(root, "other")).FullName;
        var keep = Path.Combine(other, "keep.txt");
        File.WriteAllText(keep, "synthetic");
        string LabFolder() => Directory.CreateDirectory(Path.Combine(root, $"A-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}")).FullName;
        var unmarked = LabFolder();
        var wrong = LabFolder();
        File.WriteAllText(Path.Combine(wrong, ".active.lock"), "");
        File.WriteAllText(Path.Combine(wrong, ".sieencode-session"), "temporary=false");
        var incomplete = LabFolder();
        var abandoned = LabFolder();
        var active = LabFolder();
        using var held = new FileStream(Path.Combine(active, ".active.lock"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        foreach (var dir in new[] { active, incomplete, abandoned })
            File.WriteAllText(Path.Combine(dir, ".sieencode-session"), $"temporary=true\ncreatedUtc={DateTimeOffset.UtcNow:O}\n");
        File.WriteAllText(Path.Combine(abandoned, ".active.lock"), "");
        Check(service.RemoveAbandonedSessions(root) == 1 && !Directory.Exists(abandoned));
        using var first = Open();
        var second = Open();
        var secondPath = second.SessionDirectory;
        using (second)
        {
            Check(service.RemoveAbandonedSessions(root) == 0 && File.ReadAllText(keep) == "synthetic" &&
                !File.Exists(Path.Combine(other, ".active.lock")) && Directory.Exists(unmarked) &&
                Directory.Exists(wrong) && Directory.Exists(active) && Directory.Exists(incomplete));
            Check(first.CheckCurrent().Status == "OK" && second.CheckCurrent().Status == "OK");
            var path = Path.Combine(second.ProjectDirectory, "rfidgear.host-contract.json");
            var saved = File.ReadAllBytes(path);
            File.AppendAllText(path, " ");
            Changed(second);
            File.WriteAllBytes(path, saved);
            Changed(second);
        }
        Check(!Directory.Exists(secondPath) && first.CheckCurrent().Status == "OK");
        Changed(second);
        using (var removed = Open())
        {
            File.Delete(Path.Combine(removed.ProjectDirectory, "card-recognition.plan.json"));
            Changed(removed);
        }
        using (var mixed = Open())
        {
            const string coding = "Synthetic_Kodierung.rfPrj";
            File.Copy(Path.Combine(first.ProjectDirectory, coding), Path.Combine(mixed.ProjectDirectory, coding), true);
            Changed(mixed);
        }
        using (var extra = Open())
        {
            File.WriteAllText(Path.Combine(extra.ProjectDirectory, "unexpected.rfPrj"), "synthetic");
            Changed(extra);
        }
        var codeService = new CodingSessionService();
        var values = new Dictionary<string, string>();
        using (var station = Open())
        {
            var output = Path.Combine(station.ProjectDirectory, CodingSessionService.LastCodingFile);
            for (int i = 0; i < 2; i++)
            {
                using var record = codeService.PrepareInSession(station, values, root);
                codeService.EnsurePreparedPayloads(record);
                Check(File.Exists(output) && station.CheckCurrent().Status == "OK");
            }
            using var next = codeService.PrepareInSession(station, values, root);
            var prior = File.ReadAllBytes(output);
            File.AppendAllText(output, " ");
            Reject(() => codeService.EnsurePreparedPayloads(next));
            File.WriteAllBytes(output, prior);
            Changed(station);
            Reject(() => codeService.PrepareInSession(station, values, root));
        }
        using (var injected = Open())
        {
            var output = Path.Combine(injected.ProjectDirectory, CodingSessionService.LastCodingFile);
            File.WriteAllText(output, "unowned");
            Reject(() => codeService.PrepareInSession(injected, values, root));
            Check(File.ReadAllText(output) == "unowned");
            Changed(injected);
        }
        using (var otherOwner = Open())
        using (var lease = WorkspaceLease.Acquire(first.ProjectDirectory, "Synthetic different session"))
        {
            try
            {
                otherOwner.SavePreparedRecord(lease, [1]);
                throw new Exception("Unrelated lease accepted.");
            }
            catch (InvalidOperationException) { }
            Check(otherOwner.CheckCurrent().Status == "OK");
        }
        Check(first.CheckCurrent().Status == "OK");
        File.AppendAllText(sample.Source, " ");
        Changed(first);
    }

    internal static void InitializationIntegrity()
    {
        var shells = TaskShellLibrary.Load(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "assets", "task-shells")));
        using var sample = new OfficialProjectFixture(shells, "DF_KEY_AES", extension: true);
        var service = new SecureOperationalSessionService();
        var root = Path.Combine(Path.GetDirectoryName(sample.Source)!, "sessions");
        SecureOperationalSession Open() => service.Materialize(sample.Definition, sample.Profiles, shells,
            sample.Source, "synthetic", root);
        string Input(string dir) => Path.Combine(dir, "initialization", "F10203_File03_8x00.hex");
        var dir = sample.Build.ProjectDirectory;
        var path = Input(dir);
        var zero = File.ReadAllText(path);
        string changed = "01" + zero[2..];
        File.WriteAllText(path, changed);
        var filesRejected = ProjectPreflight.InspectArtifacts(dir).Status == "ERROR";
        var projectRejected = ProjectPreflight.Inspect(ProjectJson.Load(sample.Source), sample.Profiles,
            sample.Source, dir, ProjectPreflightScope.Operational).Status == "ERROR";
        File.WriteAllText(path, zero);
        Check(ProjectPreflight.InspectArtifacts(dir).Status == "OK");

        using var first = Open();
        using var second = Open();
        File.WriteAllText(Input(first.ProjectDirectory), changed);
        var editedRejected = first.CheckCurrent().Status == "ERROR";
        File.WriteAllText(Input(first.ProjectDirectory), zero);
        var stale = first.CheckCurrent().Status == "ERROR";
        Check(second.CheckCurrent().Status == "OK");
        File.Delete(Input(second.ProjectDirectory));
        var deletionRejected = second.CheckCurrent().Status == "ERROR";
        if (!filesRejected || !projectRejected || !editedRejected || !stale || !deletionRejected)
            throw new Exception($"Zero initialization rejected: files={filesRejected}, source={projectRejected}, " +
                $"edit={editedRejected}, stale={stale}, missing={deletionRejected}.");
        using var fresh = Open();
        Check(fresh.CheckCurrent().Status == "OK" && File.ReadAllText(Input(fresh.ProjectDirectory)) == zero);
    }

    internal static void InitializationScope()
    {
        var shells = TaskShellLibrary.Load(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "assets", "task-shells")));
        using var sample = new OfficialProjectFixture(shells, "DF_KEY_AES", extension: true);
        var directory = sample.Build.ProjectDirectory;
        var initialization = Path.Combine(directory, "initialization");
        var target = Path.Combine(initialization, "F10203_File03_8x00.hex");
        var existing = Path.Combine(initialization, "010203_File03_8x00.hex");
        Check(File.Exists(target) && !File.Exists(existing));

        // Simulate older project artifacts left in the same workspace. Only the
        // selected mastering input may be refreshed, never inherited inputs.
        File.WriteAllText(existing, "base");
        var service = new ProjectBuildService();
        ProjectBuildResult Rebuild() => service.Build(sample.Definition, sample.Profiles, shells, sample.Source,
            Path.GetDirectoryName(sample.Source)!, "synthetic");
        Check(Rebuild().ProjectDirectory == directory && File.ReadAllText(existing) == "base");
        File.WriteAllText(target, "previous");
        sample.Definition.Project.Build = ["Coding"];
        var coding = Rebuild();
        Check(coding.ProjectDirectory == directory && coding.Preflight.Status == "OK" &&
            !File.Exists(Path.Combine(directory, "Synthetic_Mastering.rfPrj")) &&
            File.ReadAllText(target) == "previous" && File.ReadAllText(existing) == "base");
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
            foreach (var artifact in result.Bindings.Select(b => b.Artifact).Distinct())
            {
                var document = RfPrjArchive.Load(Path.Combine(directory, artifact));
                OfficialTaskBindings.ValidateBound(document, artifact, result.Bindings);
                foreach (var b in result.Bindings.Where(b => b.Artifact == artifact))
                {
                    bool fileTask = b.TaskType is "CreateFile" or "ChangeFileSettings" or "ReadData" or "WriteData" or "CheckFileSettings";
                    bool directoryTask = b.TaskType is "CreateApplication" or "DeleteApplication" or "AppExistCheck";
                    Check(b.FileNumber == (fileTask ? 3 : null) &&
                        b.TargetApplicationId == (directoryTask ? (extension ? 0xF10203u : 0x010203u) : null));
                }
            }
            var directoryBindings = result.Bindings.Where(b => b.TaskType == "AppExistCheck").ToArray();
            Check(directoryBindings.Length == 3 && directoryBindings.All(b =>
                b.Slot == "desfire.app.current" && b.Algorithm == fixture.Definition.Transport.PiccKey.Type));
            var candidate = directoryBindings[0];
            bool Accept(OfficialTaskBinding entry) => entry.MatchesRequest(candidate.Artifact,
                candidate.TaskIndex.ToString(System.Globalization.CultureInfo.InvariantCulture), candidate.Slot,
                candidate.Reference, "des", "authenticate", 0, 0, false);
            Check(Accept(candidate) && !Accept(candidate with { Reference = directoryBindings[1].Reference }) &&
                !Accept(candidate with { Slot = "desfire.picc.current" }) &&
                !Accept(candidate with { TaskIndex = candidate.TaskIndex + 1 }) &&
                !Accept(candidate with { Algorithm = "DF_KEY_AES" }) &&
                !Accept(candidate with { Usage = "changeKeyNew" }) &&
                !Accept(candidate with { Artifact = "Other.rfPrj" }) &&
                !Accept(candidate with { ApplicationId = 0x010203 }) && !Accept(candidate with { KeyNumber = 1 }));
            foreach (var request in new (long? Aid, int? Number, bool Interactive)[]
                     { (null, 0, false), (0, null, false), (0, 0, true), (1L << 32, 0, false), (-1, 0, false) })
                Check(!candidate.MatchesRequest(candidate.Artifact, candidate.TaskIndex.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    candidate.Slot, candidate.Reference, "des", "authenticate", request.Aid, request.Number, request.Interactive));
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
                            b.Artifact == Path.GetFileName(path) && b.TaskType == TaskXml.Get(task, "SelectedTaskType") && b.Slot == item.Element("Slot")!.Value &&
                            b.TaskIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) == TaskXml.Get(task, "CurrentTaskIndex"));
                    }
                }
            }
            Check(expected.Count == 0 && result.Bindings.Any(b => b.Slot == "desfire.app.old") == !extension &&
                result.Bindings.Any(b => b.Slot == "desfire.picc.new") == !extension);
            if (algorithm != "DF_KEY_AES") continue;
            const string host = "rfidgear.host-contract.json";
            const string recognition = "card-recognition.plan.json";
            const string manifest = "builder.manifest.json";
            void Inconsistent(string file, Action<JsonNode> edit, bool sourceOnly = false)
            {
                var path = Path.Combine(directory, file);
                var content = File.ReadAllText(path);
                try
                {
                    var node = JsonNode.Parse(content)!;
                    edit(node);
                    File.WriteAllText(path, node.ToJsonString());
                    if (!sourceOnly && !ProjectPreflight.InspectArtifacts(directory).Issues.Any(i => i.Code == "HOST_LAYOUT"))
                        throw new InvalidOperationException("Inconsistent standalone " + file + " accepted.");
                    Check(ProjectPreflight.Inspect(ProjectJson.Load(fixture.Source), fixture.Profiles, fixture.Source,
                        directory, ProjectPreflightScope.Operational).Issues.Any(i => i.Code == "HOST_LAYOUT"));
                }
                finally { File.WriteAllText(path, content); }
            }
            if (extension)
            {
                Inconsistent(recognition, n => n["extensionTargetAids"] = new JsonArray());
                Inconsistent(recognition, n => n["extensionTargetAids"]![0] = "FEDCBA", sourceOnly: true);
                Inconsistent(recognition, n => n["extensionTargetAids"]!.AsArray().Add(n["extensionTargetAids"]![0]!.DeepClone()));
                Inconsistent(manifest, n => n["features"]!["extensionExistingCard"] = false);
                continue;
            }
            Inconsistent(host, n => n["safety"]!["requireKeyContext"] = false);
            Inconsistent(host, n => n["safety"]!["requireProjectRevision"] = false);
            Inconsistent(host, n => n["privacy"]!["requestContainsKeys"] = true);
            Inconsistent(host, n => n["resultSemantics"]!["unconfirmedIsSuccess"] = true);
            Inconsistent(host, n => n["resultSemantics"]!["terminalEngineResultImmutable"] = false);
            Inconsistent(host, n => n["generatedAt"] = "2024-01-01T00:00:00");
            Inconsistent(host, n => n["preparedProjects"]![0]!["kind"] = "coding");
            Inconsistent(host, n => n["fallback"] = "bundled");
            Inconsistent(recognition, n => n["additionalProject"] = "another.rfPrj");
            Inconsistent(recognition, n => n["classificationRule"] = "allowed");
            Inconsistent(recognition, n => n["generatedAt"] = "2024-01-01T00:00:00");
            Inconsistent(manifest, n => n["buildModes"] = new JsonArray("Coding"));
            Inconsistent(manifest, n => n["features"]!["cardRecognitionReadOnly"] = false);
            Inconsistent(manifest, n => n["features"]!["finalVerification"] = false);
            Inconsistent(manifest, n => n["features"]!["extensionExistingCard"] = true);
            var coding = Path.Combine(directory, "Synthetic_Kodierung.rfPrj");
            void ChangeDirectoryRequest(string field, string value)
            {
                var document = RfPrjArchive.Load(coding);
                TaskXml.Set(document.Tasks.First(t => TaskXml.Get(t, "SelectedTaskType") == "AppExistCheck"), field, value);
                Reject(() => OfficialTaskBindings.Validate(document));
            }
            void WrongTarget(string type, string field, string value, bool structurallyValid)
            {
                var document = RfPrjArchive.Load(coding);
                var task = document.Tasks.First(t => TaskXml.Get(t, "SelectedTaskType") == type);
                TaskXml.Set(task, field, value);
                if (structurallyValid) OfficialTaskBindings.Validate(document);
                else Reject(() => OfficialTaskBindings.Validate(document));
                Reject(() => OfficialTaskBindings.ValidateBound(document, Path.GetFileName(coding), result.Bindings));
            }
            WrongTarget("AppExistCheck", "AppNumberNew", "0x0F1234", true);
            WrongTarget("WriteData", "FileNumberCurrent", "7", true);
            WrongTarget("ReadData", "SelectedDesfireReadKeyNumber", "1", true);
            WrongTarget("ReadData", "AppNumberCurrent", "0x030405", true);
            foreach (var bad in new[] { "-1", "32", "03", "", " 3" }) WrongTarget("ReadData", "FileNumberCurrent", bad, false);
            ChangeDirectoryRequest("AppNumberCurrent", "1");
            ChangeDirectoryRequest("SelectedDesfireAppKeyNumberCurrent", "1");
            ChangeDirectoryRequest("SelectedDesfireAppKeyEncryptionTypeCurrent", "DF_KEY_AES");
            var generated = new MainProjectFactory(shells).BuildCoding(
                fixture.Profiles.Compose(fixture.Definition.Profiles.Base, fixture.Definition.Profiles.Customers), fixture.Definition, directory);
            var appCheck = generated.Tasks.First(t => TaskXml.Get(t, "SelectedTaskType") == "AppExistCheck");
            Check(TaskXml.Get(appCheck, "DesfireAppKeyCurrent") == fixture.Definition.Transport.PiccKey.Value);
            TaskXml.Set(appCheck, "DesfireAppKeyCurrent", fixture.Definition.Transport.ApplicationKeys[algorithm]);
            Reject(() => OfficialTaskBindings.BindGenerated(generated, Path.GetFileName(coding)));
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
            Reject(() => OfficialTaskBindings.BindGenerated(RfPrjArchive.Load(coding), Path.GetFileName(coding)));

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
        Check(ProjectPreflight.InspectArtifacts(master.Build.ProjectDirectory).Status == "OK");
    }
}
