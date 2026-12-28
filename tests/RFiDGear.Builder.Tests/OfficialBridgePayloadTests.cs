using System.Text.Json.Nodes;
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

    internal static void PreparedWorkspace()
    {
        var shells = TaskShellLibrary.Load(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..",
            "..", "..", "..", "assets", "task-shells")));
        using var sample = new OfficialProjectFixture(shells, "DF_KEY_AES", false);
        var directory = sample.Build.ProjectDirectory;
        var service = new CodingSessionService();
        var missed = new List<string>();
        void Refuse(string label, Action operation)
        {
            try { operation(); }
            catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException) { return; }
            missed.Add(label);
        }

        using var first = service.Prepare(service.Load(directory), new Dictionary<string, string>(), directory);
        service.EnsurePreparedPayloads(first);
        var root = Path.Combine(directory, "payloads");
        var marker = Path.Combine(root, PayloadPreparationStateService.StateFileName);
        var originalState = File.ReadAllText(marker);
        void Change(string label, string json)
        {
            File.WriteAllText(marker, json);
            try { Refuse(label, () => service.EnsurePreparedPayloads(first)); }
            finally { File.WriteAllText(marker, originalState); }
        }
        var state = JsonNode.Parse(originalState)!.AsObject();
        state["SchemaVersion"] = "2.0";
        Change("unknown state version", state.ToJsonString());
        Change("ambiguous state", "{\"State\":\"NotPrepared\"," + originalState[1..]);

        state["SchemaVersion"] = "1.0";
        state["Outputs"] = null;
        Change("missing outputs", state.ToJsonString());

        using var second = new OfficialProjectFixture(shells, "DF_KEY_AES", false);
        var other = second.Build.ProjectDirectory;
        using var independent = service.Prepare(service.Load(other), new Dictionary<string, string>(), other);
        Refuse("unrelated lease", () => service.EnsurePreparedPayloads(first with { WorkspaceLease = independent.WorkspaceLease }));
        Refuse("unrelated project", () => service.InvalidatePreparedPayloads(first with { Definition = independent.Definition }, "test"));
        var independentFile = Path.Combine(other, "payloads", independent.Payloads.Single().Output);
        if (!File.Exists(independentFile)) missed.Add("other project lost its file");
        else service.EnsurePreparedPayloads(independent);

        first.Dispose();
        using (var replacement = WorkspaceLease.Acquire(directory, "synthetic"))
            Refuse("substituted lease", () => service.EnsurePreparedPayloads(first with { WorkspaceLease = replacement }));

        using var next = service.Prepare(service.Load(directory), new Dictionary<string, string>(), directory);
        var original = next.Payloads.Single().Output;
        var unrelated = Path.Combine(root, "unrelated.hex");
        File.WriteAllText(unrelated, "keep");
        // An editor can change a mutable output definition after preparation.
        // Cleanup is still required, but only for the original session's outputs.
        next.Definition.Profiles.Applications.Single().Files.Single().Coding!.Output = "unrelated.hex";
        Refuse("changed destination", () => service.EnsurePreparedPayloads(next));
        var cleared = service.InvalidatePreparedPayloads(next, "test");
        if (cleared.RemovedPayloads != 1 || !cleared.State.Outputs.SequenceEqual([original]) ||
            File.Exists(Path.Combine(root, original)) || !File.Exists(unrelated) || File.ReadAllText(unrelated) != "keep")
            missed.Add("cleanup followed edited destination");
        if (missed.Count != 0) throw new Exception("Preparation error: " + string.Join(", ", missed));
    }

    internal static void WorkspaceMarker()
    {
        if (!OperatingSystem.IsWindows()) return;
        var folder = Directory.CreateTempSubdirectory("SieEncode-Status-");
        try
        {
            var root = folder.FullName;
            var path = Path.Combine(root, PayloadPreparationStateService.StateFileName);
            var blocked = new PayloadPreparationState("1.0", "NotPrepared", DateTimeOffset.UtcNow, null,
                ["sample.hex"], true, "synthetic");
            File.WriteAllText(path, "initial");
            FileStream Hold() => File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var waits = new List<int>();
            using (var held = Hold())
            {
                try
                {
                    PayloadPreparationStateService.WriteState(root, blocked, waits.Add);
                    throw new Exception("Persistent marker lock was ignored.");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                Require(waits.SequenceEqual([50, 150]) && File.ReadAllText(path) == "initial");
                waits.Clear();
                try
                {
                    PayloadPreparationStateService.WriteState(root,
                        blocked with { State = "Prepared", PreparedAt = DateTimeOffset.UtcNow }, waits.Add);
                    throw new Exception("A blocked preparation became ready.");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                Require(waits.Count == 0 && File.ReadAllText(path) == "initial");
            }
            using (var held = Hold())
                PayloadPreparationStateService.WriteState(root, blocked, delay => { waits.Add(delay); held.Dispose(); });
            Require(waits.Count is 1 or 2 && JsonNode.Parse(File.ReadAllText(path))!["State"]!.GetValue<string>() == "NotPrepared");

            foreach (var changeSource in new[] { false, true })
            {
                File.WriteAllText(path, "before");
                using var held = Hold();
                try
                {
                    PayloadPreparationStateService.WriteState(root, blocked, _ =>
                    {
                        held.Dispose();
                        var changed = changeSource ? Directory.EnumerateFiles(root, "*.tmp-*").Single() : path;
                        File.WriteAllText(changed, "changed");
                    });
                    throw new Exception("Changed status accepted during rename.");
                }
                catch (ConcurrentFileChangeException) { }
                Require(File.ReadAllText(path) == (changeSource ? "before" : "changed"));
                Require(!Directory.EnumerateFiles(root, "*.tmp-*").Any());
            }
        }
        finally { if (folder.Exists && folder.LinkTarget is null) folder.Delete(recursive: true); }
    }

    internal static void WorkspaceInterruption()
    {
        var shells = TaskShellLibrary.Load(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..",
            "..", "..", "..", "assets", "task-shells")));
        using var sample = new OfficialProjectFixture(shells, "DF_KEY_AES", false);
        var directory = sample.Build.ProjectDirectory;
        var service = new CodingSessionService();
        var definition = service.Load(directory);
        var folder = Path.Combine(directory, "payloads");
        var marker = Path.Combine(folder, PayloadPreparationStateService.StateFileName);
        var output = Path.Combine(folder, PayloadEngine.CheckedOutputs(definition.Profiles.Applications).Single());
        var missed = new List<string>();
        PreparedCodingSession Prepare() => service.Prepare(definition, new Dictionary<string, string>(), directory);
        static void ExpectIoError(Action operation)
        {
            try { operation(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }
            throw new Exception("Synthetic file reservation was ignored.");
        }
        bool Blocked(bool dataMayRemain)
        {
            var state = JsonNode.Parse(File.ReadAllText(marker))!;
            return state["State"]!.GetValue<string>() == "NotPrepared" &&
                state["ContainsCardData"]!.GetValue<bool>() == dataMayRemain && state["PreparedAt"] is null;
        }

        // Force a failure after writing the payload and before declaring it ready.
        var reserved = Directory.CreateDirectory(Path.Combine(directory, CodingSessionService.LastCodingFile));
        ExpectIoError(() => { using var unexpected = Prepare(); });
        if (File.Exists(output) || !Blocked(false)) missed.Add("interrupted preparation left output");
        reserved.Delete();

        if (OperatingSystem.IsWindows())
            foreach (var target in new[] { marker, output })
            {
                using var session = Prepare();
                var copy = session with { };
                using (var held = File.Open(target, FileMode.Open, FileAccess.Read, FileShare.Read))
                    ExpectIoError(() => service.InvalidatePreparedPayloads(session, "synthetic"));
                Require(File.Exists(output));
                if (target == output && !Blocked(true)) missed.Add("locked output remained ready");
                try { service.EnsurePreparedPayloads(copy); missed.Add("interrupted cleanup could be reused"); }
                catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException) { }
                service.InvalidatePreparedPayloads(session, "retry cleanup");
                Require(!File.Exists(output) && Blocked(false));
            }
        using var fresh = Prepare();
        service.EnsurePreparedPayloads(fresh);
        service.InvalidatePreparedPayloads(fresh, "test complete");
        Require(!File.Exists(output) && Blocked(false) && !Directory.EnumerateFiles(folder, "*.tmp-*").Any());
        if (missed.Count != 0) throw new Exception("Cleanup error: " + string.Join(", ", missed));
    }

    internal static void IndependentReport()
    {
        var shells = TaskShellLibrary.Load(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..",
            "..", "..", "..", "assets", "task-shells")));
        using var sample = new OfficialProjectFixture(shells, OfficialProjectFixture.Draft(
            "DF_KEY_AES", extension: true, coding: true, multiple: true), null);
        var directory = sample.Build.ProjectDirectory;
        var coding = new CodingSessionService();
        using var prepared = coding.Prepare(coding.Load(directory), new Dictionary<string, string>(), directory);
        var service = new AcceptanceReportService();
        var lastFile = Path.Combine(directory, "Letzte_Kodierung.json");
        var source = File.ReadAllText(lastFile);
        var first = prepared.Expectations[0];
        var report = service.Create(directory).Report;
        Require(report.Result == "Nicht prüfbar");
        void Read(VerificationExpectation entry)
        {
            File.WriteAllText(entry.Path, PayloadEngine.ToHexFileText(entry.ExpectedBytes));
            File.SetLastWriteTimeUtc(entry.Path, prepared.PreparedAt.UtcDateTime.AddSeconds(1));
        }
        Read(first);
        report = service.Create(directory).Report;
        Require(report.Result == "Nicht prüfbar" && report.Checks.Count(c => c.Area == "Daten" && c.Status == "OK") == 1);
        foreach (var entry in prepared.Expectations.Skip(1)) Read(entry);
        report = service.Create(directory).Report;
        Require(report.Result == "OK im automatisch prüfbaren Umfang" && report.Summary.Deviation == 0 &&
            report.Checks.Count(c => c.Area == "Daten" && c.Status == "OK") == 3);

        void Unsafe(Action<JsonNode> change)
        {
            var snapshot = JsonNode.Parse(source)!;
            change(snapshot);
            File.WriteAllText(lastFile, snapshot.ToJsonString());
            try
            {
                var altered = service.Create(directory).Report;
                Require(altered.Result is "Nicht prüfbar" or "Abweichung");
            }
            catch (InvalidDataException) { }
        }
        Unsafe(n => n["payloads"]![0]!["verificationPath"] = n["payloads"]![0]!["payloadPath"]!.GetValue<string>());
        Unsafe(n => n["payloads"]![0]!["verificationPath"] = prepared.Expectations[1].Path);
        Unsafe(n => n["payloads"]![0]!["output"] = "gamma.hex");
        Unsafe(n => n["payloads"]![0]!["size"] = 2);
        Unsafe(n => n["payloads"]!.AsArray().Add(n["payloads"]![0]!.DeepClone()));
        Unsafe(n => n["payloads"]![0]!["expectedHex"] = "XX" + Convert.ToHexString(first.ExpectedBytes));
        Unsafe(n => n["timestamp"] = "invalid");
        Unsafe(n => n["project"] = "Another");
        File.WriteAllText(lastFile, source);
        File.SetLastWriteTimeUtc(first.Path, prepared.PreparedAt.UtcDateTime);
        Require(service.Create(directory).Report.Result == "Nicht prüfbar");

        var planPath = Path.Combine(directory, "acceptance.plan.json");
        var plan = JsonNode.Parse(File.ReadAllText(planPath))!;
        plan["verificationDirectory"] = "payloads";
        File.WriteAllText(planPath, plan.ToJsonString());
        Reject(() => service.Create(directory));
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
                vault.BindPreparation(prepared);
                Reject(() => vault.BindPreparation(prepared));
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
                var destinations = prepared.Definition.Profiles.Applications.SelectMany(a => a.Files)
                    .Select(f => f.Coding!).Take(2).ToArray();
                var (one, two) = (destinations[0].Output, destinations[1].Output);
                (destinations[0].Output, destinations[1].Output) = (two, one);
                Reject(() => service.EnsurePreparedPayloads(prepared));
                (destinations[0].Output, destinations[1].Output) = (one, two);
                service.EnsurePreparedPayloads(prepared);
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
                Require(!vault.CanApprove() && vault.RefusedAfterUpdate);
            }
            finally { if (folder.Exists && folder.LinkTarget is null) folder.Delete(recursive: true); }
        }
    }
}
