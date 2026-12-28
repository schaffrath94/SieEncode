using System.Globalization;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;
using RFiDGear.Builder.Runtime;

internal static partial class OfficialBridgeLab
{
    // Test executable only. This endpoint exists solely inside the original testhost
    // running SyntheticDesfireReader. No installed-host discovery or project argument.
    [SupportedOSPlatform("windows")]
    private static async Task<int> SyntheticFlowAsync(string suffix, OfficialBridgePeer peer, string scenario)
    {
        if (!Guid.TryParseExact(suffix, "N", out var id) || id == Guid.Empty || suffix != id.ToString("N") ||
            !SyntheticCodingFlow.Cases.Contains(scenario, StringComparer.Ordinal)) return 2;
        var root = new DirectoryInfo(Path.GetTempPath());
        if (!root.Name.StartsWith("SieEncode-Original-Flow-", StringComparison.Ordinal) || root.LinkTarget is not null)
            return 2;
        var flow = new SyntheticCodingFlow(scenario);
        string stage = "fixture";
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            var shells = TaskShellLibrary.Load(Environment.GetEnvironmentVariable("SIEENCODE_INTEROP_SHELLS") ??
                throw new InvalidOperationException());
            using var vault = new OfficialBridgeVaultLab(root.FullName, multiple: flow.Multiple, extension: flow.Extension, codingShells: shells);
            var fixture = vault.Coding ?? throw new InvalidOperationException();
            string project = fixture.Build.ProjectDirectory;
            var preflight = new CardPreflightService();
            preflight.Prepare(project, CardPreflightMode.Transport);
            preflight.Prepare(project, CardPreflightMode.Productive);
            var coding = new CodingSessionService();
            using var prepared = coding.PrepareInSession(fixture.Session!, new Dictionary<string, string>(),
                Directory.CreateDirectory(Path.Combine(project, "synthetic-logs")).FullName);
            vault.BindPreparation(prepared);
            var metadata = vault.Plan;
            using var inputs = new LockedInputs();
            Require(prepared.Payloads.Count == flow.Files.Length);
            foreach (var target in flow.Files)
            {
                var value = prepared.Payloads.Single(p => p.Aid == target.Aid.ToString("X6", CultureInfo.InvariantCulture) &&
                    p.FileId == target.Id && p.Output == target.Output);
                Require(Convert.ToHexString(value.Bytes) == target.Hex);
                inputs.Add(Path.Combine(project, "payloads", target.Output), Convert.FromHexString(target.Hex));
                if (flow.Mastering)
                    inputs.Add(Path.Combine(project, "initialization", Initialization(target)), new byte[target.Size]);
            }
            stage = "plan";
            var steps = Steps(fixture, flow).ToArray();
            var used = new HashSet<string>(StringComparer.Ordinal);
            var pathRoot = Directory.CreateDirectory(Path.Combine(project, "flow"));
            string receiptRoot = Directory.CreateDirectory(Path.Combine(root.FullName, "receipts")).FullName;
            stage = "connect";
            var stopped = await OfficialBridgeInspector.WithPeerAsync("SieEncode.OriginalLab." + suffix, peer, async (channel, token) =>
            {
                stage = "hello";
                var session = await OfficialBridgeProtocol.OpenAsync(channel, token);
                Require(session.Status.IdleStatusObserved && session.Status.RequiredCapabilitiesObserved && !session.CardApproval);
                var client = new Client(channel, session, token, steps.Sum(x => x.Keys.Length) + metadata.Checks.Count);
                var provider = await client.CallAsync("registerKeyProvider", new { ownRunsOnly = true });
                long previous = 0;
                bool removed = false;
                foreach (var step in steps)
                {
                    var prefix = "step-" + step.Ordinal.ToString(CultureInfo.InvariantCulture);
                    stage = prefix + "-project";
                    string path = Path.Combine(pathRoot.FullName, prefix + ".rfPrj");
                    using var archive = RfPrjArchive.SaveNewLocked(path, step.Document);
                    var digest = Digest(archive);
                    Require(inputs.Match() && vault.CanApprove());
                    var loaded = await client.CallAsync("loadProject", new { path });
                    if (step.Independent && !removed)
                    {
                        removed = true;
                        stage = "remove";
                        var scanReader = (await client.CallAsync("scanReader", new { })).GetProperty("reader");
                        Require(scanReader.GetProperty("state").GetString() == "ready");
                        if (scanReader.GetProperty("hasCard").GetBoolean())
                        {
                            Require(scenario == "flow-held" && scanReader.GetProperty("credentials").GetArrayLength() == 1);
                            return scenario;
                        }
                        Require(scanReader.GetProperty("credentials").GetArrayLength() == 0);
                    }
                    stage = prefix + "-reader";
                    var scan = await client.CallAsync("scanReader", new { });
                    var file = step.ReadPath is null ? null : new OfficialBridgeReadFile(project,
                        step.Document.Tasks[1], step.Keys.Single(), step.ReadPath, step.Initial ? new byte[step.File!.Size] : Convert.FromHexString(step.File!.Hex));
                    OfficialBridgeTaskRun job;
                    try
                    {
                        job = new(session, step.Keys, digest, path, Card, CardType, loaded, scan, provider, file);
                    }
                    catch (InvalidDataException) when (step.Independent && scenario == "flow-other")
                    {
                        Require(scan.GetProperty("reader").GetProperty("credentials")[0].GetProperty("uid").GetString()
                            == "01020304050608");
                        return scenario;
                    }

                    stage = prefix + "-receipt";
                    Require(used.Add(job.Revision) && used.Add(job.RequestId) && vault.CanApprove());
                    string receipt = Path.Combine(receiptRoot, job.RequestId + ".json");
                    var correlation = OfficialBridgeReceipt.Capture(job);
                    SaveReceipt(receipt, correlation);
                    Require(OfficialBridgeReceipt.Parse(File.ReadAllBytes(receipt)) == correlation);
                    Require(step.ReadPath is null || !Path.Exists(step.ReadPath));
                    Require(Digest(archive) == digest && inputs.Match());
                    stage = prefix + "-start";
                    var start = await client.CallAsync("startRun", new
                    {
                        requestId = job.RequestId, expectProjectPath = path, expectProjectRevision = job.Revision,
                        expectTaskCount = OfficialBridgeTaskRun.TaskCount,
                        variables = new[] { new { name = OfficialBridgeCheckPlan.ExpectedUidVariable, value = Card } }
                    });
                    job.ConfirmStart(start);
                    Require(used.Add(job.RunId!));
                    bool refused = false;
                    stage = prefix + "-lookup";
                    var lookup = await client.LookupAsync(job.RequestId, request =>
                    {
                        byte[]? answer = null;
                        bool allowed = false;
                        try
                        {
                            allowed = job.TryConfirmRequest(session, Digest(archive), request, binding =>
                            {
                                Require(inputs.Match());
                                if (scenario == "flow-cancel" && step.IsPayloadWrite)
                                {
                                    // The input is still open for reading. Cancellation must
                                    // deny this very request even before deletion can finish.
                                    try { coding.InvalidatePreparedPayloads(prepared, "synthetic cancellation"); }
                                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                                    var marker = Path.Combine(project, "payloads", PayloadPreparationStateService.StateFileName);
                                    Require(inputs.Match() && JsonSerializer.Deserialize<PayloadPreparationState>(
                                        File.ReadAllText(marker)) is { State: "NotPrepared", ContainsCardData: true });
                                }
                                if (scenario == "flow-project-edit" && step.IsPayloadWrite)
                                    File.AppendAllText(fixture.Source, " ");
                                if (scenario == "flow-multi-revoked" && step.IsPayloadWrite &&
                                    binding.ApplicationId == SyntheticCodingFlow.Second) vault.Revoke();
                                if (binding.Slot == "desfire.app.new")
                                {
                                    if (scenario == "flow-revision") vault.AdvanceLibrary();
                                    if (scenario == "flow-revoked" || scenario == "flow-partial-key" && binding.KeyNumber == 2)
                                        vault.Revoke();
                                }
                                if (!vault.CanApprove() || scenario == "flow-denied" && step.IsPayloadWrite)
                                {
                                    refused = true;
                                    return false;
                                }
                                answer = ResolveTestSlot(fixture.Definition, flow, step, binding);
                                return true;
                            });
                            return allowed ? answer : null;
                        }
                        finally { if (!allowed && answer is not null) CryptographicOperations.ZeroMemory(answer); }
                    });

                    stage = prefix + "-outcome-" + job.ConfirmedRequests.ToString(CultureInfo.InvariantCulture);
                    Require(correlation.Observe(session, lookup) == BridgeLookupState.ResultPresent);
                    var evidence = job.TakeResult(session, Digest(archive), lookup, previous);
                    if (evidence == BridgeTaskEvidence.Unconfirmed)
                    {
                        if (refused && scenario is "flow-denied" or "flow-revoked" or "flow-cancel" or "flow-project-edit" or
                            "flow-revision" or "flow-partial-key" or "flow-multi-revoked") RequireKeyRefusal(lookup);
                        else if (scenario == "flow-swapped" && step.IsPayloadWrite)
                        {
                            Require(job.ConfirmedRequests == 0);
                            RequireBlockedUid(lookup.GetProperty("result"), OfficialBridgeTaskRun.TaskCount);
                        }
                        else if (scenario == "flow-uncertain" && step.IsPayloadWrite)
                        {
                            var result = lookup.GetProperty("result");
                            Require(result.GetProperty("status").GetString() == "failure" &&
                                result.GetProperty("taskOutcomes")[1].GetProperty("normalizedErrorCode").GetString() == "TransportError");
                        }
                        else
                        {
                            stage += OutcomeShape(lookup);
                            throw new InvalidDataException();
                        }
                        return scenario;
                    }
                    Require(vault.CanApprove());
                    previous = job.ResultSequence;
                    if (step.ExpectAbsent)
                    {
                        // Only the synthetic fixture can assert an independently known initial directory.
                        // A single IsNotTrue from AppExistCheck cannot authorize a real card.
                        if (evidence == BridgeTaskEvidence.Completed)
                        {
                            Require(scenario == "flow-collision");
                            return scenario;
                        }
                        Require(evidence == BridgeTaskEvidence.ApplicationCheckNegative && scenario != "flow-collision");
                    }
                    else if (evidence == BridgeTaskEvidence.ReadbackDifferent)
                    {
                        Require(step.Initial && scenario == "flow-occupied" ||
                            step.Initial && scenario == "flow-multi-occupied" && step.File?.Aid == SyntheticCodingFlow.Second ||
                            step.Independent && scenario is ("flow-multi-crossed" or "flow-multi-backup-lost") &&
                                step.File is { Aid: SyntheticCodingFlow.Second, Id: 3, Backup: true } ||
                            step.Immediate && scenario == "flow-immediate" ||
                            step.Independent && scenario is ("flow-independent" or "flow-backup-lost") ||
                            step.Productive && !step.Independent && scenario == "flow-second");
                        return scenario;
                    }
                    else Require(evidence == BridgeTaskEvidence.Completed);
                }

                stage = "metadata";
                var metaPath = Path.Combine(pathRoot.FullName, "metadata.rfPrj");
                using var metaLock = RfPrjArchive.SaveNewLocked(metaPath, metadata.Project);
                Require(vault.CanApprove() && metadata.MatchesGeneratedProject(RfPrjArchive.LoadPrepared(metaPath)));
                var metaLoaded = await client.CallAsync("loadProject", new { path = metaPath });
                var metaScan = await client.CallAsync("scanReader", new { });
                var check = new OfficialBridgeCheckRun(session, metadata, Digest(metaLock), metaPath, Card, CardType,
                    metaLoaded, metaScan, provider);
                Require(used.Add(check.Revision) && used.Add(check.RequestId));
                SaveReceipt(Path.Combine(receiptRoot, check.RequestId + ".json"), check);
                check.ConfirmStart(await client.CallAsync("startRun", new
                {
                    requestId = check.RequestId, expectProjectPath = metaPath, expectProjectRevision = check.Revision,
                    expectTaskCount = check.TaskCount, variables = RunVariables(check, "match")
                }));
                Require(used.Add(check.RunId!));
                var metaResult = await client.LookupAsync(check.RequestId,
                    request => client.Resolve(check, Digest(metaLock), request, vault, "match"));
                Require(metaResult.GetProperty("result").GetProperty("resultSeq").GetInt64() > previous);
                var report = OfficialBridgeReadback.Assess(check, session.Instance, Digest(metaLock), metaResult);
                if (report.Verdict != BridgeCheckVerdict.Matched)
                    stage += "-" + report.Verdict + "-" + check.ConfirmedRequests + OutcomeShape(metaResult);
                if (scenario == "flow-backup-size")
                {
                    Require(report.Verdict == BridgeCheckVerdict.TransportError &&
                        report.Tasks.Count == flow.Metadata().Count() &&
                        report.Tasks.Count(t => t.Verdict == BridgeCheckVerdict.TransportError &&
                            t.TaskType == "CheckFileSettings" && t.FileNumber == 3 && t.Fields.Count == 0) == 1 &&
                        report.Tasks.Where(t => t.TaskType != "CheckFileSettings")
                            .All(t => t.Verdict == BridgeCheckVerdict.Matched));
                    return scenario;
                }
                Require(report.Tasks.Count == flow.Metadata().Count() &&
                    report.Tasks.Count(t => t.Fields.Count == 7) == flow.Files.Length);
                if (scenario == "flow-multi-type")
                {
                    Require(report.Verdict == BridgeCheckVerdict.Different);
                    var mismatch = report.Tasks.Single(t => t.Verdict != BridgeCheckVerdict.Matched);
                    Require(mismatch is { Verdict: BridgeCheckVerdict.Different, TaskType: "CheckFileSettings",
                        ApplicationId: "040506", FileNumber: 3 } &&
                        mismatch.Fields.Single(f => f.Expected != f.Actual) is
                            { Field: "fileType", Expected: 1, Actual: 0 });
                    return scenario;
                }
                if (scenario == "flow-metadata")
                {
                    Require(report.Verdict == BridgeCheckVerdict.Different);
                    return scenario;
                }
                Require(report.Verdict == BridgeCheckVerdict.Matched);
                return "complete";
            }, timeout.Token);
            stage = "terminal";
            Require(vault.RefusedAfterUpdate == (scenario is "flow-revoked" or "flow-cancel" or "flow-project-edit" or "flow-revision" or "flow-partial-key" or "flow-multi-revoked"));
            Require(stopped == (flow.Complete ? "complete" : scenario));
            Console.WriteLine("PASS synthetic coding flow");
            return 0;
        }
        catch (Exception ex)
        {
            var line = new System.Diagnostics.StackTrace(ex, true).GetFrames()
                .FirstOrDefault(f => Path.GetFileName(f.GetFileName()) == "OfficialBridgeCodingLab.cs")?.GetFileLineNumber();
            Console.Error.WriteLine($"Lab check failed at {stage} line {line} ({ex.GetType().Name}).");
            return 1;
        }
    }

    // Never echo host-supplied status text, paths, identifiers or card data, even on failure.
    private static string OutcomeShape(JsonElement lookup)
    {
        static string Label(JsonElement element, string property) =>
            element.TryGetProperty(property, out var item) && item.ValueKind == JsonValueKind.String &&
                item.GetString() is "failure" or "success" or "completedWithIntentionalFailures" or "NoError" or "IsNotTrue" or
                    "none" or "PermissionDenied" or "TransportError" or "KeyUnavailable" or "AuthFailure" or "Empty" or
                    "NotTrue" or "InvalidKey" or "NotReady" or "bridgeFault" or "ExecuteConditionNotMet"
                ? item.GetString()! : "?";
        var result = lookup.GetProperty("result");
        return "-" + Label(result, "status") + "-" + Label(result, "failureReason") + "-" +
            result.GetProperty("failedTasks").GetInt32() + "-" + string.Join('-',
                result.GetProperty("taskOutcomes").EnumerateArray().Select(task =>
                    Label(task, "normalizedErrorCode") + (task.TryGetProperty("isSuccess", out var ok) && ok.ValueKind == JsonValueKind.True ? "+" : "!")));
    }

    private sealed record Step(int Ordinal, RfPrjDocument Document, OfficialTaskBinding[] Keys, string? ReadPath, SyntheticFile? File,
        bool ExpectAbsent, bool IsPayloadWrite, bool Initial, bool Immediate, bool Independent, bool Productive);

    private static IEnumerable<Step> Steps(OfficialProjectFixture fixture, SyntheticCodingFlow flow)
    {
        var root = fixture.Build.ProjectDirectory;
        int ordinal = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (file, expected) in flow.Projects())
        {
            using var source = LockInput(Path.Combine(root, file));
            fixture.Session!.RequireCurrent();
            var projection = RfPrjArchive.LoadPrepared(source.Name);
            OfficialTaskBindings.ValidateBound(projection, file, fixture.Build.Bindings);
            var tasks = projection.Tasks;
            Require(expected.Select(t => t.Type).SequenceEqual(tasks.Select(t => TaskXml.Get(t, "SelectedTaskType"))));
            for (int i = 0; i < tasks.Count; ++i)
            {
                var task = tasks[i];
                var plan = expected[i];
                var target = plan.File;
                var keys = fixture.Build.Bindings.Where(b => b.Artifact == file && b.TaskIndex == (i + 1) * 10).ToArray();
                Require(keys.Length != 0 && keys.All(b => b.TaskType == plan.Type && (b.TargetApplicationId ?? b.ApplicationId) == plan.Aid &&
                    b.FileNumber == target?.Id && seen.Add(b.Reference)) &&
                    keys.Select(b => b.Reference).SequenceEqual(task.Descendants("Reference").Select(e => e.Value)));
                var condition = TaskXml.Get(task, "SelectedExecuteConditionTaskIndex");
                var level = TaskXml.Get(task, "SelectedExecuteConditionErrorLevel");
                bool start = i == 0 || plan.Absent || file is SyntheticCodingFlow.Transport or SyntheticCodingFlow.Productive;
                Require(start ? condition == "" && level == "Empty" :
                    condition == (i * 10).ToString(CultureInfo.InvariantCulture) &&
                    level == (plan.Type == "CreateApplication" ? "IsNotTrue" : "NoError"));

                bool independent = plan.Final;
                bool immediate = file == SyntheticCodingFlow.Coding && plan.Type == "ReadData" && !independent;
                string? read = null;
                if (plan.Type == "ReadData")
                {
                    read = TaskXml.Get(task, "DesfireReadDataFilePath");
                    Require(!Path.Exists(read) && Path.GetFullPath(read) == Path.Combine(root, file switch
                    {
                        SyntheticCodingFlow.Master => Path.Combine("readback_mastering", Initialization(target!)),
                        SyntheticCodingFlow.Transport => Path.Combine("card_preflight", "transport", $"{target!.Aid:X6}_File{target.Id:D2}.hex"),
                        SyntheticCodingFlow.Productive => Path.Combine("card_preflight", "productive", $"{target!.Aid:X6}_File{target.Id:D2}.hex"),
                        _ => Path.Combine(independent ? "verification" : "readback", target!.Output)
                    }));
                }
                if (plan.Type == "WriteData")
                {
                    var input = TaskXml.Get(task, "DesfireDataFilePath");
                    Require(Path.GetFullPath(input) == (file == SyntheticCodingFlow.Master
                        ? Path.Combine(root, "initialization", Initialization(target!))
                        : Path.Combine(root, "payloads", target!.Output)));
                }
                // Restore the original chain on the Studio side: no next start until
                // the exact preceding result and any fresh readback have been checked.
                var document = OfficialBridgeCheckPlan.StartWithUidCheck(projection.ManifestVersion);
                TaskXml.SetCondition(document.Append(task), OfficialBridgeCheckPlan.UidTaskIndex, "NoError");
                Require(RfPrjSecretProtection.FindPlaintextSecretElements(document).Count == 0);
                yield return new(++ordinal, document, keys, read, target, plan.Absent,
                    file == SyntheticCodingFlow.Coding && plan.Type == "WriteData",
                    file is SyntheticCodingFlow.Master or SyntheticCodingFlow.Transport, immediate, independent,
                    independent || file == SyntheticCodingFlow.Productive);
            }
        }
    }

    // Only the explicitly resolved, version-pinned test library. Never a local operator or customer vault.
    private static byte[] ResolveTestSlot(ProjectDefinition project, SyntheticCodingFlow flow, Step step, OfficialTaskBinding binding)
    {
        Require(binding.ApplicationId == 0 || flow.Files.Any(f => f.Aid == binding.ApplicationId));
        string Productive(int number) => project.Productive.ApplicationKeys[
            binding.ApplicationId.ToString("X6", CultureInfo.InvariantCulture)][number];
        string key = binding.Slot switch
        {
            "desfire.picc.new" => project.Productive.PiccKey.Value,
            "desfire.picc.current" when binding.TaskType == "PICCMasterKeySettingsChangeover" => project.Productive.PiccKey.Value,
            "desfire.picc.current" => project.Transport.PiccKey.Value,
            "desfire.app.current" when binding.TaskType == "AppExistCheck" => project.Transport.PiccKey.Value,
            "desfire.app.current" when binding.TaskType == "ApplicationKeySettingsChangeover" => Productive(0),
            "desfire.app.new" => Productive(binding.KeyNumber),
            "desfire.read" when step.Productive => Productive(binding.KeyNumber),
            "desfire.read" or "desfire.write" or "desfire.app.current" or "desfire.app.old" => project.Transport.ApplicationKeys["DF_KEY_AES"],
            _ => throw new InvalidDataException()
        };
        return Convert.FromHexString(key);
    }

    private static string Initialization(SyntheticFile file) => $"{file.Aid:X6}_File{file.Id:D2}_{file.Size}x00.hex";

    private sealed class LockedInputs : IDisposable
    {
        private readonly List<(FileStream Stream, byte[] Value)> inputs = [];

        internal void Add(string path, byte[] value)
        {
            inputs.Add((LockInput(path), value));
            Require(MatchesInput(path, value));
        }

        internal bool Match() => inputs.Count > 0 && inputs.All(pair => MatchesInput(pair.Stream.Name, pair.Value));

        public void Dispose()
        {
            foreach (var pair in inputs) pair.Stream.Dispose();
        }
    }

    private static FileStream LockInput(string path)
    {
        Require(new FileInfo(path).LinkTarget is null);
        return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
    }

    private static string Digest(FileStream file)
    {
        file.Position = 0;
        return Convert.ToHexString(SHA256.HashData(file));
    }

    // The builder writes spaced, uppercase input. The original host writes
    // contiguous hex on readback. Do not ignore unexpected characters in either file.
    private static bool MatchesInput(string path, byte[] expected)
    {
        using var input = LockInput(path);
        var canonical = System.Text.Encoding.ASCII.GetBytes(PayloadEngine.ToHexFileText(expected));
        if (input.Length != canonical.Length) return false;
        var data = new byte[canonical.Length];
        input.ReadExactly(data);
        return data.SequenceEqual(canonical);
    }

}
