using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;
using RFiDGear.Builder.Runtime;

internal static partial class OfficialBridgeRunTests
{
    internal static void PayloadDestinations()
    {
        var shells = TaskShellLibrary.Load(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..",
            "..", "..", "..", "assets", "task-shells")));
        using var sample = new OfficialProjectFixture(shells, OfficialProjectFixture.Draft(
            "DF_KEY_AES", extension: false, coding: true, multiple: true), null);
        var directory = sample.Build.ProjectDirectory;
        var definition = new CodingSessionService().Load(directory);
        var files = definition.Profiles.Applications.SelectMany(a => a.Files).ToArray();
        var old = Path.Combine(directory, "payloads", files[0].Coding!.Output);
        File.WriteAllText(old, "previous");
        var state = new PayloadPreparationStateService();
        foreach (var bad in new[] { "../other.hex", @"nested\..\alpha.hex", "a//b", @"\root", "alpha.hex.",
            "alpha.hex ", "CON.txt", "folder/AUX", "nested:file", "ALPHA.hex", "alpha.hex/other.hex",
            "x/./y.hex", PayloadPreparationStateService.StateFileName })
        {
            files[1].Coding!.Output = bad;
            Reject(() => state.Invalidate(definition, "synthetic"));
            Require(File.ReadAllText(old) == "previous");
        }
        files[1].Coding!.Output = @"Extra\data.hex";
        files[2].Coding!.Output = "EXTRA/Data.HEX";
        Reject(() => CodingSessionService.Preview(definition, new Dictionary<string, string>()));
        files[2].Coding!.Output = "extra";
        Reject(() => state.Invalidate(definition, "synthetic"));
        Require(File.ReadAllText(old) == "previous");
        files[2].Coding!.Output = "Extra/more.hex";
        Require(CodingSessionService.Preview(definition, new Dictionary<string, string>()) == (3, 20));
        files[2].Id = files[1].Id;
        Reject(() => state.Invalidate(definition, "synthetic"));
        Require(File.ReadAllText(old) == "previous");

        var profile = sample.Profiles.Profiles.Single();
        profile.Applications[1].Files[0].Coding!.Output = "alpha.hex";
        Require(ProjectContractValidator.Validate(sample.Definition, sample.Profiles).Any(issue => issue.Code == "CODING_OUTPUT"));
    }

    internal static void MultiplePayloads()
    {
        var shells = TaskShellLibrary.Load(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..",
            "..", "..", "..", "assets", "task-shells")));
        foreach (bool extension in new[] { false, true })
        {
            var folder = Directory.CreateTempSubdirectory("SieEncode-Multi-");
            try
            {
                using var vault = new OfficialBridgeVaultLab(folder.FullName, multiple: true, extension: extension, codingShells: shells);
                var session = vault.Coding?.Session ?? throw new InvalidDataException();
                var service = new CodingSessionService();
                using var prepared = service.PrepareInSession(session, new Dictionary<string, string>(), folder.FullName);
                service.EnsurePreparedPayloads(prepared);
                Require(vault.CanApprove() && session.CheckCurrent().Status == "OK");
                var first = extension ? "F10203" : "010203";
                var outputs = new[] { extension ? "bravo.hex" : "alpha.hex", "gamma.hex", "delta.hex" };
                Require(prepared.Payloads.Select(p => (p.Aid, p.FileId)).SequenceEqual([(first, 3), ("040506", 3), ("040506", 7)]) &&
                    prepared.Payloads.Select(p => p.Output).SequenceEqual(outputs) &&
                    prepared.Expectations.Select(p => p.Output).SequenceEqual(outputs) &&
                    !prepared.Payloads[0].Bytes.AsSpan().SequenceEqual(prepared.Payloads[1].Bytes));

                var coding = session.Build.Bindings.Where(b => b.Artifact == "Synthetic_Kodierung.rfPrj").ToArray();
                var files = coding.Where(b => b.FileNumber is not null).ToArray();
                var aid = Convert.ToUInt32(first, 16);
                Require(files.Select(b => (b.ApplicationId, b.FileNumber, b.Slot, b.KeyNumber)).SequenceEqual([
                    (aid, 3, "desfire.write", 1), (aid, 3, "desfire.read", 2),
                    (0x040506u, 3, "desfire.write", 2), (0x040506u, 3, "desfire.read", 1),
                    (0x040506u, 7, "desfire.write", 1), (0x040506u, 7, "desfire.read", 2),
                    (aid, 3, "desfire.read", 2), (0x040506u, 3, "desfire.read", 1), (0x040506u, 7, "desfire.read", 2)]));
                Require(!extension || session.Build.Bindings.All(b => b.ApplicationId != 0x010203 &&
                    b.TargetApplicationId != 0x010203 && !b.TaskType.StartsWith("PICC", StringComparison.Ordinal)));
                void Change(int position, string name, string value)
                {
                    var projection = RfPrjArchive.Load(prepared.Definition.CodingProjectPath);
                    TaskXml.Set(projection.Tasks[position], name, value);
                    Reject(() => CodingSessionService.ValidatePayloadTasks(prepared.Definition, prepared.Payloads, projection, session.Build.Bindings));
                }
                var writes = prepared.TaskMap.Where(t => t.Type == "WriteData").ToArray();
                var last = prepared.TaskMap.Count - 1;
                Change(writes[0].Position, "DesfireDataFilePath", writes[1].InputPath);
                Change(writes[0].Position, "RefreshDesfireDataFromFileBeforeWrite", "false");
                Change(writes[0].Position + 1, "DesfireReadDataFilePath", prepared.Expectations[0].Path);
                Change(last - 2, "DesfireReadDataFilePath", prepared.Expectations[1].Path);
                Change(last - 1, "SelectedExecuteConditionTaskIndex", writes[0].Index);
                Change(last, "SelectedExecuteConditionErrorLevel", "Empty");
                Change(last, "FileSizeCurrent", "8");
                Change(last, "OverwriteReadDataFileOnRead", "false");
                var reordered = prepared.Payloads.Reverse().ToArray();
                Reject(() => service.EnsurePreparedPayloads(prepared with { Payloads = reordered }));
                Reject(() => service.EnsurePreparedPayloads(prepared with { Expectations = prepared.Expectations.Reverse().ToArray() }));
                var payload = prepared.Payloads[0];
                var path = Path.Combine(session.ProjectDirectory, "payloads", payload.Output);
                // Even if the caller changes both its buffer and the matching file,
                // the authorized values from preparation must remain authoritative.
                payload.Bytes[0] ^= 1;
                File.WriteAllText(path, PayloadEngine.ToHexFileText(payload.Bytes));
                Reject(() => service.EnsurePreparedPayloads(prepared));
            }
            finally { if (folder.Exists && folder.LinkTarget is null) folder.Delete(recursive: true); }
        }
    }
}
