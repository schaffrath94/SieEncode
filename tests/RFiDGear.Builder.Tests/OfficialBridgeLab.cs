using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;
using RFiDGear.Builder.Runtime;

// Test executable only. Fixed project, fixed card, fresh synthetic AES key and a private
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
        bool recheck = scenario is "recheck-match" or "recheck-different" or "recheck-held" or "recheck-other" or "recheck-revoked";
        bool automatic = recheck || scenario is "auto-library" or "auto-revoked" or "auto-swapped" or "auto-different"
            or "auto-revoked-before-approval" or "auto-disconnect" or "auto-expired" or "auto-uid-missing" or "auto-uid-wrong";
        if (!Guid.TryParseExact(suffix, "N", out _) ||
            !automatic && scenario is not ("match" or "different" or "denied" or "swapped" or "reconnect" or "revision" or "library" or "revoked" or
                "interrupted" or "afterClientExit" or "afterBridgeRestart" or "uid-missing" or "uid-wrong")) return 2;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var folder = Directory.CreateTempSubdirectory("SieEncode-Read-");
        var key = RandomNumberGenerator.GetBytes(16);
        string current = "prepare";
        try
        {
            string pipe = "SieEncode.OriginalLab." + suffix;
            string receipt = Path.Combine(folder.FullName, "request.json");
            if (scenario is "interrupted" or "afterClientExit" or "afterBridgeRestart")
            {
                var lab = folder.Parent ?? throw new InvalidDataException();
                Require(lab.Name.StartsWith("SieEncode-Original-Read-", StringComparison.Ordinal) && lab.LinkTarget is null);
                receipt = Path.Combine(lab.FullName, suffix + ".request.json");
                if (scenario != "interrupted")
                {
                    current = "receipt";
                    await CheckAfterExitAsync(pipe, peer, receipt, scenario == "afterBridgeRestart", limit.Token);
                    Console.WriteLine("PASS isolated read-only check");
                    return 0;
                }
            }
            using var vault = automatic || scenario is "library" or "revoked" ? new OfficialBridgeVaultLab(folder.FullName) : null;
            var plan = vault?.Plan ?? Project();
            string path = Path.Combine(folder.FullName, "check.rfPrj");
            Require(RfPrjSecretProtection.FindPlaintextSecretElements(plan.Project).Count == 0);
            RfPrjArchive.Save(path, plan.Project);
            using var archive = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            Require(plan.MatchesGeneratedProject(RfPrjArchive.Load(path)));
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
                var rpc = new Client(channel, session, token);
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
                        Digest, receipt, vault!, key, stage => current = stage);
                    if (recheck)
                    {
                        current = "first-reader-tick";
                        WaitForFixture(pipe, token);
                    }
                    return job;
                }
                current = "admit";
                var start = await rpc.CallAsync("startRun", new
                {
                    requestId = job.RequestId, expectProjectPath = path, expectTaskCount = job.TaskCount,
                    variables = RunVariables(job, scenario),
                    expectProjectRevision = scenario == "revision" ? new string('0', 32) : job.Revision
                }, expectRejection: scenario == "revision");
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
                    job.TryConfirmRequest(session, Digest(), query, check =>
                    {
                        if (vault is null) return scenario != "denied";
                        return vault.Supply(check, key, scenario == "revoked" && job.ConfirmedRequests == 1);
                    }), key);

                // Treat the first result as lost. No report is accepted on this connection.
                if (scenario == "reconnect") return job;
                current = "verify";
                var verdict = OfficialBridgeReadback.Evaluate(job, session.Instance, Digest(), lookup);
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
                    Digest, receipt + ".second", vault!, key, stage => current = stage, limit.Token);
            }
            if (scenario == "reconnect")
            {
                current = "resume";
                var saved = JsonSerializer.Deserialize<Receipt>(File.ReadAllBytes(receipt)) ?? throw new InvalidDataException();
                Require(saved == new Receipt(run.RequestId, run.Instance, run.Revision, Digest()));
                var result = await OfficialBridgeInspector.WithPeerAsync(pipe, peer, async (channel, token) =>
                {
                    var session = await OfficialBridgeProtocol.OpenAsync(channel, token);
                    Require(session.Instance == saved.Instance && session.ConnectionId != run.ConnectionId &&
                        session.Status.RequiredCapabilitiesObserved);
                    var rpc = new Client(channel, session, token);
                    var lookup = await rpc.LookupAsync(saved.RequestId, null, null);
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

    private sealed record Receipt(string RequestId, string Instance, string Revision, string ArchiveSha256);

    private static void SaveReceipt(string path, OfficialBridgeCheckRun job)
    {
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        JsonSerializer.Serialize(file, new Receipt(job.RequestId, job.Instance, job.Revision, job.ArchiveSha256));
        file.Flush(flushToDisk: true);
    }

    // A new .NET 8 client has only the prior receipt. It cannot grant keys, reload
    // the project, repeat the run or establish a successful outcome.
    [SupportedOSPlatform("windows")]
    private static async Task CheckAfterExitAsync(string pipe, OfficialBridgePeer peer, string path, bool restarted, CancellationToken token)
    {
        Require(new FileInfo(path) is { LinkTarget: null, Length: > 0 and <= 4096 });
        var saved = JsonSerializer.Deserialize<Receipt>(File.ReadAllBytes(path)) ?? throw new InvalidDataException();
        Require(Guid.TryParseExact(saved.RequestId, "N", out _) && !string.IsNullOrWhiteSpace(saved.Instance) &&
            !string.IsNullOrWhiteSpace(saved.Revision) && saved.ArchiveSha256.Length == 64 && saved.ArchiveSha256.All(Uri.IsHexDigit));

        await OfficialBridgeInspector.WithPeerAsync(pipe, peer, async (channel, ct) =>
        {
            var session = await OfficialBridgeProtocol.OpenAsync(channel, ct);
            Require((session.Instance != saved.Instance) == restarted && session.Status.RequiredCapabilitiesObserved);
            var rpc = new Client(channel, session, ct);
            var lookup = await rpc.LookupAsync(saved.RequestId, null, null);
            if (restarted)
            {
                // "completed" from the journal carries no task outcomes.
                Require(!lookup.TryGetProperty("result", out var missing) || missing.ValueKind == JsonValueKind.Null);
            }
            else
            {
                var result = lookup.GetProperty("result");
                Require(result.GetProperty("requestId").GetString() == saved.RequestId &&
                    result.GetProperty("projectRevision").GetString() == saved.Revision &&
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
    internal sealed class KeyInbox(OfficialBridgeCardApproval? card = null)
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
            Require(!Pending && ids.Count < 3 && (card is null ||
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
    private sealed partial class Client(Stream channel, OfficialBridgeProtocol.Session session, CancellationToken token)
    {
        private int sequence = 2;
        private readonly KeyInbox single = new();
        internal int CallbackCount => single.Count;

        internal async Task<JsonElement> CallAsync(string method, object arguments, bool expectRejection = false,
            Func<JsonElement, bool>? approve = null, byte[]? key = null)
        {
            if (method is not ("loadProject" or "scanReader" or "registerKeyProvider" or "startRun" or "getRunResult"))
                throw new InvalidOperationException();
            int id = ++sequence;
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new { jsonrpc = "2.0", id, method, @params = new[] { arguments } });
            Require(bytes.Length <= session.MessageLimit);
            await OfficialBridgeProtocol.WriteAsync(channel, bytes, token);
            if (single.TryTake(out var beforeReply))
            {
                Require(method == "getRunResult" && approve is not null);
                await AnswerAsync(beforeReply, approve, key);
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
                        Require(method == "getRunResult" && approve is not null);
                        Require(single.TryTake(out var callback));
                        await AnswerAsync(callback, approve, key);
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

        internal async Task<JsonElement> LookupAsync(string requestId, Func<JsonElement, bool>? approve, byte[]? key)
        {
            var answer = await CallAsync("getRunResult", new { requestId, waitMs = 15000 }, approve: approve, key: key);
            Require(answer.GetProperty("state").GetString() == "completed");
            return answer;
        }

        private async Task AnswerAsync(JsonElement callback, Func<JsonElement, bool>? approve, byte[]? key)
        {
            var id = callback.GetProperty("id");
            var arguments = callback.GetProperty("params");
            Require(id.ValueKind is JsonValueKind.Number or JsonValueKind.String && arguments.GetArrayLength() == 1);
            bool allowed = key is { Length: 16 } && approve?.Invoke(arguments[0]) == true;
            object result = allowed ? new { result = "resolved", key } : new { result = "notAuthorized" };
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new { jsonrpc = "2.0", id, result });
            try
            {
                Require(bytes.Length <= session.MessageLimit);
                await OfficialBridgeProtocol.WriteAsync(channel, bytes, token);
            }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
    }
}
