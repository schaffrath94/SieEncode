using System.Xml.Linq;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;

internal static class OfficialBridgeProjectTests
{
    internal static void Verify()
    {
        static void Require(bool ok) { if (!ok) throw new Exception("Official read-only check plan mismatch."); }
        static void Reject(Action action)
        {
            try { action(); }
            catch (InvalidDataException) { return; }
            throw new Exception("Unsafe or incomplete check plan accepted.");
        }

        static ApplicationDefinition Example(string id) => new()
        {
            Id = id, Name = "private-name", KeyCount = 4, KeyType = "DF_KEY_AES", ChangeKeyMode = "ChangeKeyUsingMK",
            TransportKeySettings = "0F", ProductiveKeySettings = "05",
            Files =
            [
                new()
                {
                    Id = 3, Name = "private-filename", Type = "BackupFile", Size = 79, Communication = "CM_MAC",
                    Access = new() { Read = 3, Write = 2, ReadWrite = 1, Change = 0 },
                    CreationSettings = new() { Communication = "CM_PLAIN", Access = new() }
                }
            ]
        };

        foreach (var type in new[] { "DF_KEY_AES", "DF_KEY_DES", "DF_KEY_3K3DES" })
        {
            var card = OfficialBridgeCheckPlan.CreateCardAuthentication(type);
            var expected = card.Checks.Single();
            var auth = card.Project.Tasks.Single();
            Require(expected.TaskType == "AuthenticateApplication" && expected.ApplicationId == "000000" &&
                expected.Algorithm == type && expected.FileNumber is null &&
                TaskXml.Get(auth, "AppNumberCurrent") == "0x000000" &&
                TaskXml.Get(auth.Descendants("KeyBindingEntry").Single(), "Reference") == expected.Reference &&
                RfPrjSecretProtection.FindPlaintextSecretElements(card.Project).Count == 0);
        }
        Reject(() => OfficialBridgeCheckPlan.CreateCardAuthentication(""));
        Reject(() => OfficialBridgeCheckPlan.CreateCardAuthentication("unknown"));

        var source = new ProfileDefinition
        {
            Profile = new() { Id = "source", Kind = "base", Version = "1" }, Applications = [Example("010203")]
        };
        var addition = new ProfileDefinition
        {
            Profile = new() { Id = "addition", Kind = "customer", Version = "1" }, Applications = [Example("040506")]
        };
        var library = ProfileLibrary.FromProfiles([source, addition]);
        var saved = new ProjectDefinition { Profiles = new() { Base = "source", Customers = ["addition"] } };
        Reject(() => OfficialBridgeCheckPlan.CreateForBoundProject(library, saved));
        ProfileBindingService.BindCurrent(saved, library);
        var all = OfficialBridgeCheckPlan.CreateForBoundProject(library, saved);
        Require(all.RequiresUid && all.TaskCount == 7 && all.Checks.Count(x => x.FileNumber == 3) == 2);
        saved.Project.CardMode = CardOperationMode.ExtendExisting;
        var incremental = OfficialBridgeCheckPlan.CreateForBoundProject(library, saved);
        Require(incremental.TaskCount == 4 && incremental.Checks.All(check => check.ApplicationId == "040506"));
        saved.Productive.PiccKey.Type = saved.Transport.PiccKey.Type = "DF_KEY_AES";
        var slots = ProjectKeyLibraryResolution.RequiredSlots(saved, library);
        var links = slots.Keys.Select(slot => new ProjectKeyLibraryBinding(slot, new(Guid.NewGuid(), 1))).ToArray();
        var libraryBinding = new ProjectKeyLibrarySelection(Guid.NewGuid(), Guid.NewGuid(), links);
        saved.Project.KeyLibrary = libraryBinding;
        Require(OfficialBridgeCheckPlan.CreateForBoundProject(library, saved).TaskCount == 4);
        saved.Project.KeyLibrary = libraryBinding with { Bindings = links[1..] };
        Reject(() => OfficialBridgeCheckPlan.CreateForBoundProject(library, saved));
        saved.Project.KeyLibrary = libraryBinding with { Bindings = [.. links[1..], links[0] with { Slot = "unrelated" }] };
        Reject(() => OfficialBridgeCheckPlan.CreateForBoundProject(library, saved));
        saved.Project.KeyLibrary = null;
        var installed = library.Get("source");
        installed.Profile.Version = "2";
        Reject(() => OfficialBridgeCheckPlan.CreateForBoundProject(library, saved));
        installed.Profile.Version = "1";
        library.Get("addition").Applications[0].Files[0].Size++;
        Reject(() => OfficialBridgeCheckPlan.CreateForBoundProject(library, saved));

        var first = Example("010203");
        var extra = Example("040506");
        var basis = new ProfileDefinition { Profile = new() { Kind = "base" }, Applications = [first] };
        var profiles = new ComposedProfiles([basis], [first, extra], []);
        var project = new ProjectDefinition();
        project.Transport.PiccKey.Value = new string('A', 32);
        project.Productive.PiccKey.Value = new string('B', 32);
        var plan = OfficialBridgeCheckPlan.Create(profiles, project);
        Require(plan.Checks.Count == 6 && plan.Project.Tasks.Count == 6);
        Require(plan.Checks.Select(s => s.TaskType).SequenceEqual(
            new[] { "ReadAppSettings", "CheckAppKeyCount", "CheckFileSettings" }.Concat(
                ["ReadAppSettings", "CheckAppKeyCount", "CheckFileSettings"])));
        Require(plan.Checks.Select(s => s.Reference).Distinct().Count() == 6);
        Require(RfPrjSecretProtection.FindPlaintextSecretElements(plan.Project).Count == 0);
        for (int i = 0; i < plan.Checks.Count; i++)
        {
            var spec = plan.Checks[i];
            var task = plan.Project.Tasks[i];
            var serialized = task.ToString(SaveOptions.DisableFormatting);
            Require(!new[] { "private-", project.Transport.PiccKey.Value, project.Productive.PiccKey.Value,
                RfPrjSecretProtection.ReferencePrefix, "DesfireAppKeyCurrent", "DesfireMasterKey", "DataFilePath" }
                .Any(value => serialized.Contains(value, StringComparison.Ordinal)));
            Require(TaskXml.Get(task, "SelectedTaskType") == spec.TaskType &&
                TaskXml.Get(task, "AppNumberCurrent") == "0x" + spec.ApplicationId &&
                TaskXml.Get(task, "SelectedExecuteConditionErrorLevel") == "Empty" &&
                TaskXml.Get(task, "SelectedDesfireAppKeyNumberCurrent") == "0");
            var binding = task.Descendants("KeyBindingEntry").Single();
            Require(TaskXml.Get(binding, "Slot") == "desfire.app.current" &&
                TaskXml.Get(binding, "ProviderId") == "bridge-client" && TaskXml.Get(binding, "Reference") == spec.Reference);
            if (spec.TaskType == "CheckFileSettings")
                Require(spec.FileNumber == 3 && TaskXml.Get(task, "SelectedDesfireFileCryptoMode") == "CM_MAC" &&
                    TaskXml.Get(task, "FileSizeRelation") == "Equal" && TaskXml.Get(task, "FileSettingsCompareMode") == "AllSelected" &&
                    task.Elements().Count(e => e.Name.LocalName.EndsWith("Compared", StringComparison.Ordinal) && e.Value == "true") == 7);
        }

        project.Project.CardMode = CardOperationMode.ExtendExisting;
        Reject(() => OfficialBridgeCheckPlan.Create(new([], [extra], []), project));
        Reject(() => OfficialBridgeCheckPlan.Create(new([basis], [first], []), project));
        var extension = OfficialBridgeCheckPlan.Create(profiles, project);
        Require(extension.Checks.Count == 3 && extension.Checks.All(check => check.ApplicationId == extra.Id));
        Require(!plan.Checks.Select(c => c.Reference).Intersect(extension.Checks.Select(c => c.Reference)).Any());
        Require(first.Name == "private-name" && project.Productive.PiccKey.Value == new string('B', 32));
        project.Project.CardMode = "unknown";
        Reject(() => OfficialBridgeCheckPlan.Create(profiles, project));
        project.Project.CardMode = CardOperationMode.FullCard;
        Reject(() => OfficialBridgeCheckPlan.Create(new([], [], []), project));
        Reject(() => OfficialBridgeCheckPlan.Create(new([], [first, first], []), project));
        var variable = new VariableDefinition { Id = "demo", Scope = "card", Type = "text" };
        var duplicate = new ProfileDefinition { Applications = [first], Variables = [variable, variable] };
        Require(ProfileValidator.Validate(duplicate).Count(issue => issue.Code == "VARIABLE_DUPLICATE") == 1);
        Reject(() => OfficialBridgeCheckPlan.Create(new([], [first], duplicate.Variables), project));
        Reject(() => OfficialBridgeCheckPlan.Create(new([], [Example("000000")], []), project));
        extra.Files[0].Type = "ValueFile";
        Reject(() => OfficialBridgeCheckPlan.Create(profiles, project));
        extra.Files[0].Type = "StdDataFile";
        extra.Files[0].Access.Read = 5;
        Reject(() => OfficialBridgeCheckPlan.Create(profiles, project));
        extra.Files[0].Access.Read = 2;
        extra.Files.Add(extra.Files[0]);
        Reject(() => OfficialBridgeCheckPlan.Create(profiles, project));
    }
}
