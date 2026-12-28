using System.Globalization;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.RfPrj;

// Local inspection only. A correctly bound task may still be in the wrong
// archive, target the wrong application or run under the wrong condition.
internal sealed class OfficialProjectTasks
{
    private readonly HashSet<string> references = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> roles = new(StringComparer.Ordinal);
    private IReadOnlyList<ApplicationDefinition> applications = [];
    private bool extension;
    private bool hasSource;

    // Called only after MatchesLayout has matched every role against the
    // generated host contract. Standalone files cannot attest their origin.
    internal static OfficialProjectTasks FromLayout(JsonArray projects, JsonObject reader, JsonObject acceptance,
        ProjectDefinition? project, ComposedProfiles? profiles)
    {
        var result = new OfficialProjectTasks
        {
            hasSource = project is not null,
            extension = reader.ContainsKey("extensionTargetAids"),
            applications = project is null ? ReadApplications(acceptance) : CardOperationMode.SelectApplications(profiles!, project)
        };
        var aids = result.applications.Select(a => ProfileValidator.NormalizeAid(a.Id)).ToArray();
        if (aids.Length == 0 || aids.Distinct(StringComparer.Ordinal).Count() != aids.Length ||
            result.extension && !aids.SequenceEqual(reader["extensionTargetAids"]!.AsArray().Select(v => v!.GetValue<string>())))
            throw Invalid();
        foreach (var item in projects)
            result.roles.Add(item!["project"]!.GetValue<string>(), item["kind"]!.GetValue<string>());
        if (result.roles.ContainsValue("coding")) _ = PayloadEngine.CheckedOutputs(result.applications);
        return result;
    }

    private static ApplicationDefinition[] ReadApplications(JsonObject plan)
    {
        static int Number(JsonNode? n, string key) => n?[key]?.GetValue<int>() ?? throw Invalid();
        static string Text(JsonNode? n, string key) => n?[key]?.GetValue<string>() ?? throw Invalid();
        static FileDefinition File(JsonNode? node)
        {
            var access = node?["access"];
            var file = new FileDefinition
            {
                Id = Number(node, "id"), Size = Number(node, "size"), Type = Text(node, "type"),
                Communication = Text(node, "communication"),
                Access = new() { Read = Number(access, "read"), Write = Number(access, "write"),
                    ReadWrite = Number(access, "readWrite"), Change = Number(access, "change") },
                Coding = node?["codingOutput"] is { } output ? new() { Output = output.GetValue<string>() } : null
            };
            if (file.Id is < 0 or > 31 || file.Size is < 1 or > 65535 ||
                file.Type is not ("StdDataFile" or "BackupFile") ||
                file.Communication is not ("CM_PLAIN" or "CM_MAC" or "CM_ENCRYPT")) throw Invalid();
            return file;
        }

        return (plan["applications"]?.AsArray() ?? throw Invalid()).Select(node =>
        {
            var app = new ApplicationDefinition
            {
                Id = Text(node, "aid"), KeyCount = Number(node, "keyCount"), KeyType = Text(node, "keyType"),
                ProductiveKeySettings = Text(node, "keySettings"), ChangeKeyMode = Text(node, "changeKeyMode"),
                Files = (node?["files"]?.AsArray() ?? throw Invalid()).Select(File).ToList()
            };
            if (app.KeyCount is < 1 or > 14 || !ProfileValidator.IsSupportedKeyType(app.KeyType) ||
                app.Id != ProfileValidator.NormalizeAid(app.Id) || app.Id == "000000" ||
                app.Files.Select(f => f.Id).Distinct().Count() != app.Files.Count) throw Invalid();
            return app;
        }).ToArray();
    }

    internal void Validate(string root, string name, RfPrjDocument document)
    {
        var rootElement = document.Xml.Root!;
        if (!roles.TryGetValue(name, out var role) || rootElement.Name != "ChipTaskHandlerModel" ||
            rootElement.Elements("TaskCollection").Count() != 1 || rootElement.Elements("ManifestVersion").Count() != 1 ||
            rootElement.Element("TaskCollection")!.Elements().Any(t => t.Name != "anyType")) throw Invalid();
        OfficialTaskBindings.Validate(document, references);
        var tasks = document.Tasks;
        var index = 0;
        string NextType() => index < tasks.Count ? TaskXml.Get(tasks[index], "SelectedTaskType") : "";
        static string Aid(ApplicationDefinition app) => ProfileValidator.NormalizeAid(app.Id);

        XElement Take(string type, ApplicationDefinition? app = null, bool independent = false)
        {
            if (NextType() != type) throw Invalid();
            var task = tasks[index++];
            Expect(task, "CurrentTaskIndex", 10 * index);
            var first = independent || index == 1;
            Expect(task, "SelectedExecuteConditionTaskIndex", first ? null : 10 * (index - 1));
            Expect(task, "SelectedExecuteConditionErrorLevel", first ? "Empty" :
                type == "CreateApplication" ? "IsNotTrue" : "NoError");
            if (app is not null)
            {
                var directory = type is "AppExistCheck" or "CreateApplication" or "DeleteApplication";
                Expect(task, directory ? "AppNumberNew" : "AppNumberCurrent", "0x" + Aid(app));
                if (!directory) Expect(task, "SelectedDesfireAppKeyEncryptionTypeCurrent", app.KeyType);
                if (type is "CreateApplication" or "CheckAppKeyCount")
                    Expect(task, "SelectedDesfireAppMaxNumberOfKeys", app.KeyCount);
                if (type is "ApplicationKeySettingsChangeover" or "ReadAppSettings")
                {
                    var expected = new XElement("settings");
                    TaskXml.SetKeySettings(expected, app.ProductiveKeySettings, app.ChangeKeyMode);
                    Compare(task, expected);
                }
            }
            return task;
        }

        void FileTask(string type, ApplicationDefinition app, FileDefinition file, string? relative = null,
            bool creation = false, bool independent = false)
        {
            var task = Take(type, app, independent);
            Expect(task, "FileNumberCurrent", file.Id);
            Expect(task, "FileSizeCurrent", file.Size);
            Expect(task, "SelectedDesfireFileType", file.Type);
            // The acceptance plan describes the final state. Creation settings
            // and explicit zero-fill choices require the source profile.
            if (!creation || hasSource)
            {
                var expected = new XElement("settings");
                if (type == "CheckFileSettings") OfficialBridgeCheckPlan.SetExactFileComparison(expected, file);
                else TaskXml.SetFile(expected, file, creation);
                Compare(task, expected);
                var access = creation ? file.CreationSettings?.Access ?? file.Access : file.Access;
                if (type == "ReadData") Expect(task, "SelectedDesfireReadKeyNumber", access.Read);
                if (type == "WriteData") Expect(task, "SelectedDesfireWriteKeyNumber", access.Write);
                if (type == "ChangeFileSettings" && hasSource)
                    Expect(task, "SelectedDesfireAppKeyNumberCurrent", file.CreationSettings!.Access.Change);
            }
            if (relative is null) return;
            var write = type == "WriteData";
            Expect(task, write ? "RefreshDesfireDataFromFileBeforeWrite" : "OverwriteReadDataFileOnRead", "true");
            Expect(task, write ? "DesfireDataFilePath" : "DesfireReadDataFilePath", Path.Combine(root, relative));
        }

        switch (role)
        {
            case "card-preflight-transport":
            case "card-preflight-productive":
                string mode = role == "card-preflight-transport" ? "transport" : "productive";
                foreach (var app in applications)
                foreach (var file in app.Files)
                    FileTask("ReadData", app, file, Path.Combine("card_preflight", mode,
                        $"{Aid(app)}_File{file.Id:D2}.hex"), independent: true);
                break;
            case "application-acceptance-productive":
                foreach (var app in applications)
                {
                    Expect(Take("ReadAppSettings", app, true), "AppSettingsCompareMode", "Exact");
                    Take("CheckAppKeyCount", app, true);
                    foreach (var file in app.Files) FileTask("CheckFileSettings", app, file, independent: true);
                }
                break;
            case "mastering":
                foreach (var app in applications)
                {
                    Take("AppExistCheck", app, true);
                    Take("CreateApplication", app);
                    foreach (var file in app.Files) FileTask("CreateFile", app, file, creation: true);
                    bool HasNext(string type, FileDefinition file) => NextType() == type &&
                        TaskXml.Get(tasks[index], "FileNumberCurrent") == file.Id.ToString(CultureInfo.InvariantCulture);
                    foreach (var file in app.Files)
                    {
                        var initialize = hasSource ? MasteringInitializationService.RequiresZeroFill(file) : HasNext("WriteData", file);
                        if (!initialize) continue;
                        var input = $"{Aid(app)}_File{file.Id:D2}_{file.Size}x00.hex";
                        FileTask("WriteData", app, file, Path.Combine("initialization", input), creation: true);
                        FileTask("ReadData", app, file, Path.Combine("readback_mastering", input), creation: true);
                    }
                    foreach (var file in app.Files)
                        if (hasSource ? file.CreationSettings is not null : HasNext("ChangeFileSettings", file))
                            FileTask("ChangeFileSettings", app, file);
                    Take("AppExistCheck", app);
                }
                break;
            case "coding":
                foreach (var app in applications) Take("AppExistCheck", app);
                foreach (var app in applications)
                {
                    foreach (var file in app.Files.Where(f => f.Coding is not null))
                    {
                        FileTask("WriteData", app, file, Path.Combine("payloads", file.Coding!.Output));
                        FileTask("ReadData", app, file, Path.Combine("readback", file.Coding.Output));
                    }
                    foreach (var key in Enumerable.Range(1, app.KeyCount - 1).Append(0))
                    {
                        var change = Take("ApplicationKeyChangeover", app);
                        Expect(change, "SelectedDesfireAppKeyNumberCurrent", key);
                        Expect(change, "SelectedDesfireAppKeySettingsCreateNewApp", app.ChangeKeyMode);
                        Expect(change, "SelectedDesfireAppKeyEncryptionTypeTarget", app.KeyType);
                    }
                    Take("ApplicationKeySettingsChangeover", app);
                }
                if (!extension)
                {
                    Take("PICCMasterKeyChangeover");
                    Take("PICCMasterKeySettingsChangeover");
                }
                foreach (var app in applications)
                foreach (var file in app.Files.Where(f => f.Coding is not null))
                    FileTask("ReadData", app, file, Path.Combine("verification", file.Coding!.Output));
                break;
            case "extension-rollback" when extension:
                foreach (var app in applications) Take("DeleteApplication", app, true);
                break;
            case "recovery-transport" or "recovery-productive" when !extension:
                Take("FormatDesfireCard");
                if (role == "recovery-productive") Take("PICCMasterKeyChangeover");
                break;
            default:
                throw Invalid();
        }
        if (index != tasks.Count) throw Invalid();
    }

    private static void Compare(XElement task, XElement expected)
    {
        foreach (var element in expected.Elements()) Expect(task, element.Name.LocalName, element.Value);
    }

    private static void Expect(XElement task, string field, object? expected)
    {
        var elements = task.Elements(field).ToArray();
        if (expected is null ? elements.Length != 0 :
            elements.Length != 1 || elements[0].HasElements || elements[0].HasAttributes ||
            elements[0].Value != Convert.ToString(expected, CultureInfo.InvariantCulture)) throw Invalid();
    }

    private static InvalidDataException Invalid() =>
        new("Aufgaben, Reihenfolge oder Ziele passen nicht zum vorgesehenen RFiDGear-Projekt. Projekt erneut bauen.");
}
