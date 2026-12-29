using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;
using RFiDGear.Builder.Runtime;

// Test executable only. Fixed projects, fixed card, fresh synthetic keys and a private
// pipe name. Never accepts an installation, a project path, a vault or a key as input.
internal static partial class OfficialBridgeLab
{
    internal const string Card = "01020304050607";
    internal const int CardType = 0x5000;

    internal static ApplicationDefinition Application() => new()
        {
            Id = "010203", Name = "Lab", KeyCount = 4, KeyType = "DF_KEY_AES",
            ChangeKeyMode = "ChangeKeyUsingMK", TransportKeySettings = "0F", ProductiveKeySettings = "05",
            Files =
            [
                new()
                {
                    Id = 3, Name = "Lab", Type = "StdDataFile", Size = 79, Communication = "CM_PLAIN",
                    Access = new() { Read = 3, Write = 2, ReadWrite = 1, Change = 0 }
                }
            ]
        };

    internal static OfficialBridgeCheckPlan Project() =>
        OfficialBridgeCheckPlan.Create(new ComposedProfiles([], [Application()], []), new ProjectDefinition()).ForApprovedCard();

    [SupportedOSPlatform("windows")]
    internal static async Task<int> RunAsync(string suffix, OfficialBridgePeer peer, string scenario)
    {
        if (scenario.StartsWith("flow-", StringComparison.Ordinal))
            return await SyntheticFlowAsync(suffix, peer, scenario);
        bool readerScan = scenario is "reader-only" or "reader-empty" or "reader-no-mode"
            or "reader-ev2" or "reader-unknown" or "reader-multiple";
        bool recheck = scenario is "recheck-match" or "recheck-different" or "recheck-held" or "recheck-other" or "recheck-revoked";
        bool multi = scenario is "multi-library" or "multi-different" or "multi-revoked" or "multi-extension"
            or "auto-multi" or "auto-multi-different" or "auto-multi-revoked";
        bool picc = scenario is "picc-ok" or "picc-rejected" or "picc-permission" or "picc-transport"
            or "picc-withheld" or "auto-picc" or "auto-picc-revoked";
        bool automatic = recheck || scenario is "auto-picc" or "auto-picc-revoked" or "auto-multi" or "auto-multi-different" or "auto-multi-revoked" ||
            scenario is "auto-library" or "auto-revoked" or "auto-swapped" or "auto-different"
            or "auto-revoked-before-approval" or "auto-disconnect" or "auto-expired" or "auto-uid-missing" or "auto-uid-wrong";
        if (!Guid.TryParseExact(suffix, "N", out _) ||
            !automatic && !multi && !picc && !readerScan && scenario is not ("match" or "different" or "denied" or "swapped" or "reconnect" or "revision" or "library" or "revoked" or
                "file-policy" or "file-permission" or "file-no-data" or
                "interrupted" or "lost-start" or "receipt-only" or "afterClientExit" or "afterBridgeRestart" or
                "lookup-running" or "lookup-unknown" or "uid-missing" or "uid-wrong")) return 2;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var folder = Directory.CreateTempSubdirectory("SieEncode-Read-");
        var key = RandomNumberGenerator.GetBytes(16);
        string current = "prepare";
        try
        {
            string pipe = "SieEncode.OriginalLab." + suffix;
            if (readerScan)
            {
                current = "reader";
                using var owner = System.Diagnostics.Process.GetProcessById(peer.ProcessId);
                Require(owner.StartTime.ToUniversalTime().Ticks == peer.StartedUtcTicks);
                byte[]? temporary = null;
                try
                {
                    var seen = await OfficialBridgeInspector.CheckReaderPeerAsync(owner, peer.Image, pipe, "1.0", limit.Token,
                        bytes => { Require(temporary is null); temporary = bytes; });
                    Require(scenario != "reader-no-mode" && !seen.InventoryComplete && !seen.ProductiveWritingApproved);
                    if (scenario is "reader-multiple" or "reader-empty")
                    {
                        Require(temporary is null && seen.TypeCode is null && seen.UidByteCount is null);
                        Require(scenario == "reader-empty"
                            ? seen is { State: OfficialReaderState.NoCard, CardCount: 0 }
                            : seen is { State: OfficialReaderState.MultipleCards, CardCount: 2 });
                    }
                    else
                    {
                        var (id, type, label) = scenario switch
                        {
                            "reader-ev2" => ("00010203040506", 0x6200, new OfficialReaderType("MIFARE DESFire EV2", "4K")),
                            "reader-unknown" => ("01234567", 0x5001, new OfficialReaderType("Unbekannter Kartentyp")),
                            _ => (Card, CardType, new OfficialReaderType("MIFARE DESFire EV1"))
                        };
                        Require(seen is { State: OfficialReaderState.OneCard, CardCount: 1 } && seen.TypeCode == type &&
                            seen.UidByteCount == id.Length / 2 && OfficialReaderType.Describe(type) == label &&
                            temporary is not null && Convert.ToHexString(temporary) == id && !seen.ToString().Contains(id));
                    }
                }
                catch (InvalidDataException) when (scenario == "reader-no-mode") { Require(temporary is null); }
                finally { if (temporary is not null) CryptographicOperations.ZeroMemory(temporary); }
                Console.WriteLine("PASS isolated read-only check");
                return 0;
            }
            string receipt = Path.Combine(folder.FullName, "request.json");
            if (scenario is "interrupted" or "lost-start" or "receipt-only" or "afterClientExit" or
                "afterBridgeRestart" or "lookup-running" or "lookup-unknown")
            {
                var lab = folder.Parent ?? throw new InvalidDataException();
                Require(lab.Name.StartsWith("SieEncode-Original-Read-", StringComparison.Ordinal) && lab.LinkTarget is null);
                receipt = Path.Combine(lab.FullName, suffix + ".request.json");
                if (scenario is "afterClientExit" or "afterBridgeRestart" or "lookup-running" or "lookup-unknown")
                {
                    current = "receipt";
                    await CheckAfterExitAsync(pipe, peer, receipt, scenario, limit.Token);
                    Console.WriteLine("PASS isolated read-only check");
                    return 0;
                }
            }
            using var vault = automatic || multi || picc || scenario is "library" or "revoked"
                ? new OfficialBridgeVaultLab(folder.FullName, multiple: multi, extension: scenario == "multi-extension",
                    different: scenario is "multi-different" or "auto-multi-different", transportCardOnly: picc) : null;
            var plan = vault?.Plan ?? Project();
            string path = Path.Combine(folder.FullName, "check.rfPrj");
            Require(RfPrjSecretProtection.FindPlaintextSecretElements(plan.Project).Count == 0);
            using var archive = RfPrjArchive.SaveNewLocked(path, plan.Project);
            Require(plan.MatchesGeneratedProject(RfPrjArchive.LoadPrepared(path)));
            string Digest()
            {
                archive.Position = 0;
                return Convert.ToHexString(SHA256.HashData(archive));
            }

            // The local receipt precedes startRun. Only opaque correlation fields, no key, UID, or path.
            var digest = Digest();
            OfficialBridgeRecheck? next = null;
            var run = await OfficialBridgeInspector.WithPeerAsync(pipe, peer, async (channel, token) =>
            {
                current = "hello";
                var session = automatic ? await OfficialBridgeProtocol.OpenCardLabAsync(channel, token)
                    : await OfficialBridgeProtocol.OpenAsync(channel, token);
                Require(session.Status.IdleStatusObserved && session.Status.RequiredCapabilitiesObserved);
                var rpc = new Client(channel, session, token, automatic ? 0 : plan.Checks.Count);
                current = "load";
                var loaded = await rpc.CallAsync("loadProject", new { path });
                current = "scan";
                var scan = await rpc.CallAsync("scanReader", new { });
                current = "register";
                var provider = await rpc.CallAsync("registerKeyProvider", new { ownRunsOnly = true });
                current = "correlate";
                var job = new OfficialBridgeCheckRun(session, plan, digest, path, Card, CardType, loaded, scan, provider);
                SaveReceipt(receipt, job);

                Require(Digest() == digest);
                if (automatic)
                {
                    next = await rpc.CheckCardAsync(job, recheck ? "first-read" : scenario,
                        Digest, receipt, vault!, stage => current = stage);
                    if (recheck)
                    {
                        current = "first-reader-tick";
                        WaitForFixture(pipe, token);
                    }
                    return job;
                }
                current = "admit";
                var arguments = new
                {
                    requestId = job.RequestId, expectProjectPath = path, expectTaskCount = job.TaskCount,
                    variables = RunVariables(job, scenario),
                    expectProjectRevision = scenario == "revision" ? new string('0', 32) : job.Revision
                };
                if (scenario is "lost-start" or "receipt-only")
                {
                    if (scenario == "lost-start")
                    {
                        // Do not read the pipe at all. The lab signal only lets the host
                        // pin the exact point of failure before this client exits.
                        await rpc.SendUnansweredStartAsync(arguments);
                        WaitForFixture(pipe, token);
                    }
                    Require(!job.CloseRequests() && job.RunId is null && job.ConfirmedRequests == 0);
                    return job;
                }
                var start = await rpc.CallAsync("startRun", arguments, expectRejection: scenario == "revision");
                if (scenario == "revision")
                {
                    Require(start.GetProperty("neverStarted").GetBoolean() &&
                        start.GetProperty("kind").GetString() == "projectMismatch");
                    return job;
                }
                job.ConfirmStart(start);
                if (scenario == "interrupted")
                {
                    current = "interrupt";
                    var callback = await rpc.TakeUnansweredCallbackAsync();
                    bool received = false;
                    Require(!job.TryConfirmRequest(session, Digest(), callback, _ =>
                    {
                        received = true;
                        return false;
                    }));
                    Require(received);
                    return job; // Close the pipe while the host is still waiting for this answer.
                }
                current = "lookup";
                var lookup = await rpc.LookupAsync(job.RequestId, query =>
                    rpc.Resolve(job, Digest(), query, vault, scenario, key));

                // Treat the first result as lost. No report is accepted on this connection.
                if (scenario == "reconnect") return job;
                current = "verify";
                var report = OfficialBridgeReadback.Assess(job, session.Instance, Digest(), lookup);
                if (picc)
                {
                    RequirePicc(job, scenario, vault!, rpc.CallbackCount, report);
                    return job;
                }
                if (multi)
                {
                    RequireMulti(job, scenario, vault!, rpc.CallbackCount, report);
                    return job;
                }
                var verdict = report.Verdict;
                switch (scenario)
                {
                    case "library":
                    case "match": Require(verdict == BridgeCheckVerdict.Matched); break;
                    case "revoked":
                        Require(vault!.RefusedAfterUpdate && job.ConfirmedRequests == 1 &&
                            verdict is BridgeCheckVerdict.KeyUnavailable or BridgeCheckVerdict.Unconfirmed);
                        RequireKeyRefusal(lookup);
                        break;
                    case "different": Require(verdict == BridgeCheckVerdict.Different); break;
                    case "file-policy":
                    case "file-permission":
                    case "file-no-data":
                        RequireFileOutcome(scenario, report, rpc.CallbackCount);
                        break;
                    case "denied":
                        Require(job.ConfirmedRequests == 0 && verdict is BridgeCheckVerdict.KeyUnavailable or BridgeCheckVerdict.Unconfirmed);
                        RequireKeyRefusal(lookup);
                        break;
                    case "uid-missing":
                    case "uid-wrong":
                    case "swapped":
                        Require(job.ConfirmedRequests == 0 && rpc.CallbackCount == 0 && verdict == BridgeCheckVerdict.Unconfirmed);
                        RequireBlockedUid(lookup.GetProperty("result"), job.TaskCount);
                        break;
                    default: throw new InvalidDataException();
                }
                return job;
            }, limit.Token);

            if (recheck)
            {
                current = "removal";
                await RecheckAsync(next ?? throw new InvalidDataException(), pipe, peer, scenario, path,
                    Digest, receipt + ".second", vault!, stage => current = stage, limit.Token);
            }
            if (scenario == "reconnect")
            {
                current = "resume";
                var saved = ReadReceipt(receipt);
                Require(saved == OfficialBridgeReceipt.Capture(run) && saved.ArchiveSha256 == Digest());
                var result = await OfficialBridgeInspector.WithPeerAsync(pipe, peer, async (channel, token) =>
                {
                    var session = await OfficialBridgeProtocol.OpenAsync(channel, token);
                    Require(session.Instance == run.Instance && session.ConnectionId != run.ConnectionId &&
                        session.Status.RequiredCapabilitiesObserved);
                    var rpc = new Client(channel, session, token);
                    var lookup = await rpc.LookupAsync(saved.RequestId, null);
                    return OfficialBridgeReadback.Evaluate(run, session.Instance, Digest(), lookup);
                }, limit.Token);
                Require(result == BridgeCheckVerdict.Matched);
            }
            Console.WriteLine("PASS isolated read-only check");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Lab check failed at {current} ({ex.GetType().Name}).");
            return 1;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            folder.Delete(recursive: true);
        }
    }

    private static void RequireFileOutcome(string scenario, BridgeCheckReport report, int callbacks)
    {
        var verdict = scenario switch
        {
            "file-permission" => BridgeCheckVerdict.AccessDenied,
            "file-no-data" => BridgeCheckVerdict.TransportError,
            _ => BridgeCheckVerdict.Different
        };
        Require(callbacks == 3 && report.Verdict == verdict && report.Tasks.Count == 3 &&
            report.Tasks.Take(2).All(t => t.Verdict == BridgeCheckVerdict.Matched));
        var file = report.Tasks[2];
        Require(file is { ApplicationId: "010203", FileNumber: 3, TaskType: "CheckFileSettings" } && file.Verdict == verdict);
        if (scenario != "file-policy")
        {
            Require(file.Fields.Count == 0);
            return;
        }

        // Same size, but type, communication and each access nibble differ.
        BridgeFieldComparison[] expected =
        [
            new("fileType", 0, 1), new("fileSize", 79, 79), new("communicationMode", 0, 3),
            new("accessRead", 3, 15), new("accessWrite", 2, 14),
            new("accessReadWrite", 1, 0), new("accessChange", 0, 15)
        ];
        Require(file.Fields.Count == expected.Length && expected.All(item => file.Fields.Contains(item)));
    }

    // An individual PICC authentication says nothing about the list of applications,
    // a factory state or the suitability of any other key.
    private static void RequirePicc(OfficialBridgeCheckRun job, string scenario, OfficialBridgeVaultLab vault,
        int callbacks, BridgeCheckReport report)
    {
        Require(job.Checks.Single() is { TaskType: "AuthenticateApplication", ApplicationId: "000000" } &&
            callbacks == 1 && job.RequestsClosed);
        var expected = scenario switch
        {
            "picc-ok" or "auto-picc" => BridgeCheckVerdict.Matched,
            "picc-rejected" => BridgeCheckVerdict.AuthenticationRejected,
            "picc-permission" => BridgeCheckVerdict.AccessDenied,
            "picc-transport" => BridgeCheckVerdict.TransportError,
            "picc-withheld" or "auto-picc-revoked" => BridgeCheckVerdict.KeyUnavailable,
            _ => throw new InvalidDataException()
        };
        Require(report.Verdict == expected);
        if (expected == BridgeCheckVerdict.KeyUnavailable)
        {
            Require(job.ConfirmedRequests == 0 && report.Tasks.Count == 0 &&
                vault.RefusedAfterUpdate == (scenario == "auto-picc-revoked"));
            return;
        }
        var task = report.Tasks.Single();
        Require(job.ConfirmedRequests == 1 && task.Verdict == expected && task.ApplicationId == "000000" &&
            task.FileNumber is null && task.Fields.Count == 0);
    }

    private static void RequireMulti(OfficialBridgeCheckRun job, string scenario, OfficialBridgeVaultLab vault,
        int callbacks, BridgeCheckReport report)
    {
        bool extension = scenario == "multi-extension";
        bool different = scenario is "multi-different" or "auto-multi-different";
        int expected = extension ? 10 : 13;
        Require(job.Checks.Count == expected && job.RequestsClosed);
        if (scenario is "multi-revoked" or "auto-multi-revoked")
        {
            Require(vault.RefusedAfterUpdate && job.ConfirmedRequests == 3 && callbacks is >= 4 && callbacks <= expected &&
                report.Verdict is BridgeCheckVerdict.KeyUnavailable or BridgeCheckVerdict.Unconfirmed && report.Tasks.Count == 0);
            return;
        }
        Require(job.ConfirmedRequests == expected && callbacks == expected && report.Tasks.Count == expected &&
            report.Verdict == (different ? BridgeCheckVerdict.Different : BridgeCheckVerdict.Matched));
        string[] aids = ["010203", "040506", "0A0B0C", "000003"];
        Require(report.Tasks.Select(t => t.ApplicationId).Distinct().SequenceEqual(aids.Skip(extension ? 1 : 0)));
        var files = report.Tasks.Where(task => task.FileNumber is not null).ToArray();
        Require(files.Count(file => file.FileNumber == 3) == (extension ? 3 : 4) &&
            files.Length == (extension ? 4 : 5) && files.All(file => file.Fields.Count == 7));
        var differences = report.Tasks.Where(task => task.Verdict != BridgeCheckVerdict.Matched).ToArray();
        Require(differences.Length == (different ? 1 : 0));
        if (different)
        {
            var task = differences.Single();
            Require(task is { ApplicationId: "040506", FileNumber: 7, Verdict: BridgeCheckVerdict.Different } &&
                task.Fields.Where(field => field.Expected != field.Actual).Single() == new BridgeFieldComparison("fileSize", 81, 79));
        }
    }

    private static OfficialBridgeReceipt ReadReceipt(string path)
    {
        Require(new FileInfo(path) is { LinkTarget: null });
        using var file = File.OpenRead(path);
        Require(file.Length is > 0 and <= 4096);
        var data = new byte[file.Length];
        file.ReadExactly(data);
        return OfficialBridgeReceipt.Parse(data);
    }

    private static void SaveReceipt(string path, OfficialBridgeCheckRun job) =>
        SaveReceipt(path, OfficialBridgeReceipt.Capture(job));

    private static void SaveReceipt(string path, OfficialBridgeReceipt receipt)
    {
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        JsonSerializer.Serialize(file, receipt);
        file.Flush(flushToDisk: true);
    }

    // A new .NET 8 client has only the prior receipt. It cannot grant keys, reload
    // the project, repeat the run or establish a successful outcome.
    [SupportedOSPlatform("windows")]
    private static async Task CheckAfterExitAsync(string pipe, OfficialBridgePeer peer, string path, string scenario, CancellationToken token)
    {
        var saved = ReadReceipt(path);
        Require(!saved.CardApproval);
        await OfficialBridgeInspector.WithPeerAsync(pipe, peer, async (channel, ct) =>
        {
            var session = await OfficialBridgeProtocol.OpenAsync(channel, ct);
            Require(session.Status.RequiredCapabilitiesObserved && saved.SameHost(session) == (scenario != "afterBridgeRestart"));
            var expected = scenario switch
            {
                "lookup-running" => BridgeLookupState.Running,
                "lookup-unknown" => BridgeLookupState.Unknown,
                "afterClientExit" => BridgeLookupState.ResultPresent,
                "afterBridgeRestart" => BridgeLookupState.CompletedWithoutResult,
                _ => throw new InvalidDataException()
            };
            var rpc = new Client(channel, session, ct);
            var lookup = await rpc.CallAsync("getRunResult", new
            {
                requestId = saved.RequestId, waitMs = expected == BridgeLookupState.ResultPresent ? 15000 : 0
            });
            Require(saved.Observe(session, lookup) == expected);
            if (expected == BridgeLookupState.ResultPresent)
            {
                var result = lookup.GetProperty("result");
                Require(result.GetProperty("requestId").GetString() == saved.RequestId &&
                    result.GetProperty("source").GetString() == "bridge" && result.GetProperty("cardUid").GetString() == Card &&
                    result.GetProperty("failedTasks").GetInt32() > 0 && result.GetProperty("status").GetString() == "failure");
                RequireKeyRefusal(lookup);
            }
            return true;
        }, token);
    }

    // Fault injection is restricted to fixed synthetic test cases. Never set a startup variable.
    private static object[] RunVariables(OfficialBridgeCheckRun job, string scenario) =>
        scenario is "uid-missing" or "auto-uid-missing" ? [] :
        [new { name = OfficialBridgeCheckPlan.ExpectedUidVariable,
            value = scenario is "uid-wrong" or "auto-uid-wrong" ? "01020304050608" : job.CardUid }];

    private static void RequireBlockedUid(JsonElement result, int taskCount)
    {
        var tasks = result.GetProperty("taskOutcomes");
        Require(result.GetProperty("status").GetString() == "failure" && tasks.GetArrayLength() == taskCount &&
            tasks[0].GetProperty("taskTypeName").GetString() == "GenericChipTaskViewModel" &&
            !tasks[0].GetProperty("isSuccess").GetBoolean() &&
            tasks[0].GetProperty("normalizedErrorCode").GetString() == "CardNotExpected");
        foreach (var task in tasks.EnumerateArray().Skip(1))
            Require(task.GetProperty("skipReason").GetString() == "ExecuteConditionNotMet");
    }

    private static void RequireKeyRefusal(JsonElement lookup) => RequireKeyRefusalFromResult(lookup.GetProperty("result"));

    private static void RequireKeyRefusalFromResult(JsonElement result)
    {
        Require(result.GetProperty("taskOutcomes").EnumerateArray().Any(task =>
            task.GetProperty("normalizedErrorCode").GetString() == "KeyUnavailable"));
    }

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidDataException("Unexpected lab result.");
    }

    // The lab host requests one key at a time. Never answer a repeated RPC ID,
    // a parallel request or (in automatic mode) a request before both acknowledgements.
    internal sealed class KeyInbox(int maximum, OfficialBridgeCardApproval? card = null)
    {
        private readonly HashSet<string> ids = new(StringComparer.Ordinal);
        private JsonElement pending;
        private bool failed;
        internal int Count => ids.Count;
        internal bool Pending => pending.ValueKind != JsonValueKind.Undefined;

        internal void Hold(JsonElement body)
        {
            Require(!failed);
            failed = true;
            OfficialBridgeProtocol.RejectDuplicates(body);
            Require(!Pending && ids.Count < maximum && (card is null ||
                (card.DecisionSent && !card.Completed && card.EndReason is null or "approved")) &&
                body.GetProperty("jsonrpc").GetString() == "2.0" && body.GetProperty("method").GetString() == "resolveKey" &&
                !body.TryGetProperty("error", out _) && !body.TryGetProperty("result", out _) &&
                body.GetProperty("params").GetArrayLength() == 1 && body.TryGetProperty("id", out _));
            var id = body.GetProperty("id");
            string? identity = id.ValueKind switch
            {
                JsonValueKind.Number when id.TryGetInt64(out var number) => number.ToString(System.Globalization.CultureInfo.InvariantCulture),
                JsonValueKind.String => id.GetString(),
                _ => null
            };
            Require(identity is { Length: <= 256 } && !string.IsNullOrWhiteSpace(identity) && ids.Add(identity));
            pending = body.Clone();
            failed = false;
        }

        internal bool TryTake(out JsonElement item)
        {
            item = default;
            // A denied task may still be followed by a request requiring an explicit refusal.
            if (failed || !Pending || card is { AdmissionConfirmed: false }) return false;
            item = pending;
            pending = default;
            return true;
        }
    }

    // The test transport only ever connects to the private GUID pipe above.
    private sealed partial class Client(Stream channel, OfficialBridgeProtocol.Session session, CancellationToken token, int singleLimit = 0)
    {
        private int sequence = 2;
        private readonly KeyInbox single = new(singleLimit);
        internal int CallbackCount => single.Count;

        internal Task SendUnansweredStartAsync(object arguments) => SendAsync("startRun", arguments);

        private async Task<int> SendAsync(string method, object arguments)
        {
            if (method is not ("loadProject" or "scanReader" or "registerKeyProvider" or "startRun" or "getRunResult"))
                throw new InvalidOperationException();
            int id = ++sequence;
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new { jsonrpc = "2.0", id, method, @params = new[] { arguments } });
            Require(bytes.Length <= session.MessageLimit);
            await OfficialBridgeProtocol.WriteAsync(channel, bytes, token);
            return id;
        }

        internal async Task<JsonElement> CallAsync(string method, object arguments, bool expectRejection = false,
            Func<JsonElement, byte[]?>? resolve = null)
        {
            int id = await SendAsync(method, arguments);
            if (single.TryTake(out var beforeReply))
            {
                Require(method == "getRunResult" && resolve is not null);
                await AnswerAsync(beforeReply, resolve!);
            }

            while (true)
            {
                using var packet = await OfficialBridgeProtocol.ReadAsync(channel, session.MessageLimit, token);
                var body = packet.RootElement;
                if (body.TryGetProperty("method", out _))
                {
                    single.Hold(body);
                    if (method == "startRun")
                    {
                        // A key callback can overtake admission. No reply until the run ID is confirmed.
                        Require(!expectRejection);
                    }
                    else
                    {
                        Require(method == "getRunResult" && resolve is not null);
                        Require(single.TryTake(out var callback));
                        await AnswerAsync(callback, resolve!);
                    }
                    continue;
                }

                if (expectRejection)
                {
                    OfficialBridgeProtocol.RejectDuplicates(body);
                    Require(body.GetProperty("jsonrpc").GetString() == "2.0" && body.GetProperty("id").GetInt32() == id &&
                        !body.TryGetProperty("result", out _) && body.GetProperty("error").GetProperty("code").GetInt32() == 1012);
                    return body.GetProperty("error").GetProperty("data").Clone();
                }
                return OfficialBridgeProtocol.Result(packet, id).Clone();
            }
        }

        internal async Task<JsonElement> TakeUnansweredCallbackAsync()
        {
            if (!single.Pending)
            {
                using var packet = await OfficialBridgeProtocol.ReadAsync(channel, session.MessageLimit, token);
                single.Hold(packet.RootElement);
            }
            Require(single.TryTake(out var callback));
            return callback.GetProperty("params")[0];
        }

        internal async Task<JsonElement> LookupAsync(string requestId, Func<JsonElement, byte[]?>? resolve)
        {
            var answer = await CallAsync("getRunResult", new { requestId, waitMs = 15000 }, resolve: resolve);
            Require(answer.GetProperty("state").GetString() == "completed");
            return answer;
        }

        internal byte[]? Resolve(OfficialBridgeCheckRun job, string digest, JsonElement request,
            OfficialBridgeVaultLab? vault, string scenario, byte[]? synthetic = null)
        {
            byte[]? answer = null;
            bool allowed = false;
            try
            {
                allowed = job.TryConfirmRequest(session, digest, request, check =>
                {
                    if (vault is null)
                    {
                        if (scenario == "denied" || synthetic is null || check.Algorithm != "DF_KEY_AES") return false;
                        answer = synthetic.ToArray();
                        return true;
                    }
                    if (scenario == "picc-withheld") return false;
                    bool revoke = scenario switch
                    {
                        "auto-picc-revoked" => true,
                        "revoked" or "auto-revoked" => job.ConfirmedRequests == 1,
                        "multi-revoked" or "auto-multi-revoked" => check.ApplicationId == "040506",
                        _ => false
                    };
                    answer = new byte[check.Algorithm == "DF_KEY_3K3DES" ? 24 : 16];
                    return vault.Supply(check, answer, revoke);
                });
                return allowed ? answer : null;
            }
            finally
            {
                if (!allowed && answer is not null) CryptographicOperations.ZeroMemory(answer);
            }
        }

        private async Task AnswerAsync(JsonElement callback, Func<JsonElement, byte[]?> resolve)
        {
            var id = callback.GetProperty("id");
            var arguments = callback.GetProperty("params");
            Require(id.ValueKind is JsonValueKind.Number or JsonValueKind.String && arguments.GetArrayLength() == 1);
            var key = resolve(arguments[0]);
            try
            {
                object result = key is { Length: 16 or 24 } ? new { result = "resolved", key } : new { result = "notAuthorized" };
                var bytes = JsonSerializer.SerializeToUtf8Bytes(new { jsonrpc = "2.0", id, result });
                try
                {
                    Require(bytes.Length <= session.MessageLimit);
                    await OfficialBridgeProtocol.WriteAsync(channel, bytes, token);
                }
                finally { CryptographicOperations.ZeroMemory(bytes); }
            }
            finally { if (key is not null) CryptographicOperations.ZeroMemory(key); }
        }
    }
}
