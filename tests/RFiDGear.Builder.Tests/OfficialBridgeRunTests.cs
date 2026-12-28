using System.Text.Json;
using System.Text.Json.Nodes;
using RFiDGear.Builder.RfPrj;
using RFiDGear.Builder.Runtime;

internal static partial class OfficialBridgeRunTests
{
    private static readonly OfficialBridgeCheckPlan Plan = OfficialBridgeLab.Project();
    private const string Instance = "lab-host";
    private const string Revision = "lab-revision";
    private const string RunId = "lab-run";
    private static readonly string Digest = new('D', 64);
    private static readonly string Project = Path.GetFullPath("synthetic.rfPrj");
    private static readonly OfficialBridgeProtocol.Session Session = new(Instance, "lab-session", 65536,
        new(true, true, false, false, false, [], []));

    private static JsonObject Object(object value) => JsonSerializer.SerializeToNode(value)!.AsObject();
    private static JsonElement Json(JsonNode node) => JsonSerializer.SerializeToElement(node);
    private static void Require(bool condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!condition) throw new Exception($"Read-only bridge check failed near line {line}.");
    }

    private static OfficialBridgeCheckRun Prepare(Action<JsonObject>? change = null,
        OfficialBridgeProtocol.Session? session = null, OfficialBridgeCheckPlan? plan = null,
        string uid = OfficialBridgeLab.Card, int typeCode = OfficialBridgeLab.CardType)
    {
        plan ??= Plan;
        var setup = Object(new
        {
            load = new { path = Project, taskCount = plan.TaskCount, revision = Revision },
            scan = new { reader = new { state = "ready", hasCard = true, credentials = new[]
                { new { isPrimary = true, uid, typeCode } } } },
            provider = new { providerId = OfficialBridgeCheckPlan.Provider, ownRunsOnly = true }
        });
        change?.Invoke(setup);
        return new(session ?? Session, plan, Digest, Project, uid, typeCode,
            Json(setup["load"]!), Json(setup["scan"]!), Json(setup["provider"]!));
    }

    private static JsonObject Start(OfficialBridgeCheckRun run) => Object(new
        { requestId = run.RequestId, runId = RunId, state = "running", duplicate = false });

    private static OfficialBridgeCheckRun Admit()
    {
        var run = Prepare();
        run.ConfirmStart(Json(Start(run)));
        return run;
    }

    private static JsonObject Callback(OfficialBridgeCheckRun run, int index = 0) => Object(new
    {
        source = "bridge", requestId = run.RequestId, runId = RunId, projectRevision = Revision,
        cardUid = OfficialBridgeLab.Card, taskIndex = run.Checks[index].TaskIndex.ToString(System.Globalization.CultureInfo.InvariantCulture),
        slotId = OfficialBridgeCheckPlan.Slot, reference = run.Checks[index].Reference,
        applicationId = Convert.ToInt32(run.Checks[index].ApplicationId, 16),
        keyNumber = 0, algorithm = run.Checks[index].Algorithm switch
        { "DF_KEY_AES" => "aes128", "DF_KEY_DES" => "des", "DF_KEY_3K3DES" => "tripleDes3K", _ => throw new InvalidDataException() },
        usage = "authenticate", interactive = false
    });

    private static OfficialBridgeCheckRun WithKeys()
    {
        var run = Admit();
        for (int i = 0; i < Plan.Checks.Count; i++)
            Require(run.TryConfirmRequest(Session, Digest, Json(Callback(run, i)), _ => true));
        return run;
    }

    private static JsonObject Lookup(OfficialBridgeCheckRun run)
    {
        var tasks = new JsonArray(Object(new
        {
            position = 0, projectTaskIndex = "1", taskTypeName = "GenericChipTaskViewModel",
            normalizedErrorCode = "NoError", isSuccess = true
        }));
        for (int i = 0; i < run.Checks.Count; i++)
        {
            var spec = run.Checks[i];
            var item = Object(new
            {
                position = i + 1, projectTaskIndex = spec.TaskIndex.ToString(System.Globalization.CultureInfo.InvariantCulture),
                taskTypeName = "MifareDesfireSetupViewModel", normalizedErrorCode = "NoError", isSuccess = true
            });
            if (spec.TaskType == "CheckFileSettings")
            {
                var values = new Dictionary<string, int>
                {
                    ["fileType"] = 0, ["fileSize"] = 79, ["communicationMode"] = 0, ["accessRead"] = 3,
                    ["accessWrite"] = 2, ["accessReadWrite"] = 1, ["accessChange"] = 0
                };
                item["verificationDetails"] = Object(new
                {
                    schemaVersion = 1, kind = "desfire.fileSettings", compareMode = "all", overallMatch = true,
                    applicationId = Convert.ToInt32(spec.ApplicationId, 16), fileNumber = spec.FileNumber,
                    checks = values.Select(x => new
                    {
                        name = x.Key, compared = true, result = "match", rule = x.Key == "fileSize" ? "exact" : null,
                        expected = x.Value, actual = x.Value
                    })
                });
            }
            tasks.Add(item);
        }
        return Object(new
        {
            state = "completed",
            result = new
            {
                status = "success", failureReason = "none", source = "bridge", requestId = run.RequestId,
                runId = RunId, projectRevision = Revision, cardUid = OfficialBridgeLab.Card,
                resultSeq = 1, totalTasks = run.TaskCount, failedTasks = 0, taskOutcomes = tasks
            }
        });
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new Exception("Invalid lab input accepted.");
    }

    internal static void CodingLibrary()
    {
        var folder = Directory.CreateTempSubdirectory("SieEncode-Coding-Vault-");
        try
        {
            var shells = TaskShellLibrary.Load(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..",
                "..", "..", "..", "assets", "task-shells")));
            using var vault = new OfficialBridgeVaultLab(folder.FullName, codingShells: shells);
            var project = vault.Coding ?? throw new InvalidDataException();
            var session = project.Session ?? throw new InvalidDataException();
            Require(vault.CanApprove() && session.CheckCurrent().Status == "OK");
            var service = new CodingSessionService();
            using var prepared = service.PrepareInSession(session, new Dictionary<string, string>(), folder.FullName);
            service.EnsurePreparedPayloads(prepared);
            Require(vault.CanApprove() && session.CheckCurrent().Status == "OK");
            File.AppendAllText(project.Source, " ");
            Require(!vault.CanApprove() && session.CheckCurrent().Issues.Single().Code == "SESSION_CHANGED");
        }
        finally { if (folder.Exists && folder.LinkTarget is null) folder.Delete(recursive: true); }
    }

    internal static void Vault()
    {
        var folder = Directory.CreateTempSubdirectory("SieEncode-Read-Vault-");
        var key = new byte[16];
        try
        {
            using var vault = new OfficialBridgeVaultLab(folder.FullName);
            var first = vault.Plan.Checks[0];
            var second = vault.Plan.Checks[1];
            Require(!vault.Supply(first with { ApplicationId = "040506" }, key, false));
            Require(!vault.Supply(first with { Algorithm = "DF_KEY_DES" }, key, false));
            Require(vault.Supply(first, key, false));
            Require(!vault.Supply(first with { Reference = "other" }, key, false) && key.All(b => b == 0));
            Require(!vault.Supply(first with { TaskType = "ChangeFileSettings" }, key, false));
            Require(vault.Supply(first, key, false));
            Require(!vault.Supply(second, key, true) && vault.RefusedAfterUpdate && key.All(b => b == 0));
            Require(!vault.Supply(first, key, false) && key.All(b => b == 0));
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(key);
            folder.Delete(recursive: true);
        }
    }

    internal static void ReaderAdmission()
    {
        // Agreement between two copies of a bad observation does not make it valid.
        foreach (var uid in new[] { "A", "ABC", "010203040506ab", new string('A', 66) })
            Reject(() => Prepare(uid: uid));
        foreach (var code in new[] { -1, 0, 0x4000, 0x4A00, 0x5001, 0x5500, 0x6600, 0x7600, 0x8000, 0x9000, int.MaxValue })
            Reject(() => Prepare(typeCode: code));
        foreach (var code in new[] { 0x5000, 0x5100, 0x5200, 0x5300, 0x5400,
            0x6000, 0x6100, 0x6200, 0x6300, 0x6400, 0x6500, 0x7000, 0x7100, 0x7200, 0x7300, 0x7400, 0x7500 })
        {
            var run = Prepare(x => x["scan"]!["reader"]!["credentials"]![0]!["displayName"] = "untrusted",
                uid: "010203040506AB", typeCode: code);
            Require(run.CardType == code && run.ConfirmedRequests == 0 && run.RunId is null);
        }
        foreach (var stale in new[] { true, false })
            Reject(() => Prepare(x => x["scan"]!["stale"] = stale));
        Reject(() => Prepare(x => x["scan"]!["isRunning"] = false));
        Reject(() => Prepare(x => x["scan"]!["reader"]!["credentials"]![0]!["displayName"] = "DESFireEV1",
            typeCode: 0x9000));
    }

    internal static void Binding()
    {
        var folder = Directory.CreateTempSubdirectory("SieEncode-Plan-");
        try
        {
            var path = Path.Combine(folder.FullName, "check.rfPrj");
            var generated = OfficialBridgeLab.Project();
            RfPrjArchive.Save(path, generated.Project);
            var reloaded = RfPrjArchive.Load(path);
            Require(generated.MatchesGeneratedProject(reloaded));
            TaskXml.Set(reloaded.Tasks[1], "SelectedTaskType", "ReadAppSettings ");
            Require(!generated.MatchesGeneratedProject(reloaded));
            TaskXml.Set(reloaded.Tasks[1], "SelectedTaskType", "ChangeFileSettings");
            Require(!generated.MatchesGeneratedProject(reloaded));
            var changed = generated with { Checks = generated.Checks.Reverse().ToArray() };
            Require(!changed.MatchesGeneratedProject(generated.Project));
            var replacement = new OfficialBridgeCheckPlan(generated.Project, generated.Checks);
            Require(!replacement.MatchesGeneratedProject(generated.Project));
            TaskXml.Set(generated.Project.Tasks[3], "FileNumberCurrent", 4);
            Require(!generated.MatchesGeneratedProject(generated.Project));
        }
        finally { folder.Delete(recursive: true); }

        foreach (var change in new Action<JsonObject>[]
        {
            x => x["load"]!["path"] = "elsewhere.rfPrj",
            x => x["load"]!["taskCount"] = 2,
            x => x["load"]!["revision"] = " ",
            x => x["scan"]!["reader"]!["state"] = "readFailed",
            x => x["scan"]!["reader"]!["hasCard"] = false,
            x => x["scan"]!["reader"]!["credentials"]![0]!["isPrimary"] = false,
            x => x["scan"]!["reader"]!["credentials"]![0]!["uid"] = "01020304050608",
            x => x["scan"]!["reader"]!["credentials"]![0]!["typeCode"] = 0,
            x => x["scan"]!["reader"]!["credentials"]!.AsArray().Add(new JsonObject()),
            x => x["provider"]!["ownRunsOnly"] = false,
            x => x["provider"]!["providerId"] = "foreign"
        }) Reject(() => Prepare(change));

        foreach (var change in new Action<JsonObject>[]
        {
            x => x["requestId"] = "older", x => x["runId"] = "", x => x["state"] = "unknown", x => x["duplicate"] = true
        })
        {
            var run = Prepare();
            var admission = Start(run);
            change(admission);
            Reject(() => run.ConfirmStart(Json(admission)));
            Reject(() => run.ConfirmStart(Json(Start(run))));
            Require(!run.TryConfirmRequest(Session, Digest, Json(Callback(run)), _ => true));
        }

        foreach (var field in Callback(Admit()).Select(x => x.Key))
        {
            var job = Admit();
            var wrong = Callback(job);
            wrong[field] = field switch
            {
                "applicationId" => 0, "keyNumber" => 1, "interactive" => true, _ => "different"
            };
            Require(!job.TryConfirmRequest(Session, Digest, Json(wrong), _ => true));
            Require(!job.TryConfirmRequest(Session, Digest, Json(Callback(job)), _ => true));
            var missing = Admit();
            var incomplete = Callback(missing);
            incomplete.Remove(field);
            Require(!missing.TryConfirmRequest(Session, Digest, Json(incomplete), _ => true));
        }

        // An approved automatic run can be "own" for the host. It still cannot be
        // authorized as a single startRun using a matching card or reference.
        var automatic = Admit();
        var autoRequest = Callback(automatic);
        autoRequest["source"] = "autoMode";
        autoRequest.Remove("requestId");
        autoRequest.Remove("projectRevision");
        Require(!automatic.TryConfirmRequest(Session, Digest, Json(autoRequest), _ => throw new Exception("Unexpected access.")));

        var early = Prepare();
        Require(!early.TryConfirmRequest(Session, Digest, Json(Callback(early)), _ => true));
        var order = Admit();
        Require(!order.TryConfirmRequest(Session, Digest, Json(Callback(order, 2)), _ => true));
        var replay = Admit();
        var request = Json(Callback(replay));
        Require(replay.TryConfirmRequest(Session, Digest, request, _ => true));
        Require(!replay.TryConfirmRequest(Session, Digest, request, _ => true));
        var stale = Admit();
        Require(!stale.TryConfirmRequest(Session with { Instance = "other" }, Digest, Json(Callback(stale)), _ => true));
        var reconnected = Admit();
        Require(!reconnected.TryConfirmRequest(Session with { ConnectionId = "second" }, Digest,
            Json(Callback(reconnected)), _ => true));
        var edited = Admit();
        Require(!edited.TryConfirmRequest(Session, new string('E', 64), Json(Callback(edited)), _ => true));

        var denied = Admit();
        Require(!denied.TryConfirmRequest(Session, Digest, Json(Callback(denied)), _ => false));
        Require(denied.ConfirmedRequests == 0);
        Require(OfficialBridgeReadback.Evaluate(denied, Instance, Digest, Json(Lookup(denied))) == BridgeCheckVerdict.Unconfirmed);
        Require(!denied.TryConfirmRequest(Session, Digest, Json(Callback(denied)), _ => true));
    }

    internal static void Evidence()
    {
        static JsonNode TaskList(JsonObject x) => x["result"]!["taskOutcomes"]!;
        static JsonNode Detail(JsonObject x) => TaskList(x)[3]!["verificationDetails"]!;
        static JsonNode Size(JsonObject x) => Detail(x)["checks"]![1]!;
        static BridgeCheckVerdict Evaluate(OfficialBridgeCheckRun run, JsonObject result) =>
            OfficialBridgeReadback.Evaluate(run, Instance, Digest, Json(result));
        var valid = WithKeys();
        var lookup = Lookup(valid);
        Require(Evaluate(valid, lookup) == BridgeCheckVerdict.Matched);
        Require(Evaluate(valid, lookup) == BridgeCheckVerdict.Unconfirmed);
        var other = WithKeys();
        Require(OfficialBridgeReadback.Evaluate(other, "new-host", Digest, Json(Lookup(other))) == BridgeCheckVerdict.Unconfirmed);
        var edited = WithKeys();
        Require(OfficialBridgeReadback.Evaluate(edited, Instance, new string('E', 64), Json(Lookup(edited))) == BridgeCheckVerdict.Unconfirmed);
        foreach (var change in new Action<JsonObject>[]
        {
            x => x["state"] = "running", x => x["state"] = "unknown", x => x["state"] = "interruptedByRestart",
            x => x.Remove("result"), x => x["result"] = null, x => x["result"]!["source"] = "autoMode",
            x => x["result"]!["status"] = "completedWithIntentionalFailures",
            x => x["result"]!["failureReason"] = "bridgeFault", x => x["result"]!["source"] = "gui",
            x => x["result"]!["requestId"] = "other", x => x["result"]!["runId"] = "other",
            x => x["result"]!["projectRevision"] = "later", x => x["result"]!["cardUid"] = "01020304050608",
            x => x["result"]!["presenceId"] = "automatic", x => x["result"]!["failedTasks"] = 1,
            x => x["result"]!["resultSeq"] = 0, x => x["result"]!["totalTasks"] = 3,
            x => TaskList(x).AsArray().RemoveAt(2), x => TaskList(x)[2] = TaskList(x)[1]!.DeepClone(),
            x => TaskList(x)[1]!["skipReason"] = "notReached", x => TaskList(x)[1]!["projectTaskIndex"] = "30",
            x => TaskList(x)[1]!["isSuccess"] = null, x => TaskList(x)[1]!["taskTypeName"] = "other",
            x => TaskList(x)[1]!["normalizedErrorCode"] = "TransportError",
            x => TaskList(x)[1]!["verificationDetails"] = Detail(x).DeepClone(),
            x => x["result"]!["inventoryDetails"] = new JsonObject(),
            x => TaskList(x)[1]!["inventoryDetails"] = Object(new { kind = "desfire.applicationList", applications = Array.Empty<int>() }),
            x => TaskList(x)[3]!["inventoryDetails"] = Object(new { kind = "desfire.fileList", applicationId = 3 }),
            x => TaskList(x)[3]!.AsObject().Remove("verificationDetails"), x => Detail(x)["schemaVersion"] = 2,
            x => Detail(x)["kind"] = "future", x => Detail(x)["compareMode"] = "any",
            x => Detail(x)["applicationId"] = 0, x => Detail(x)["fileNumber"] = 0, x => Detail(x)["overallMatch"] = false,
            x => Detail(x)["errorCode"] = "notRead", x => Detail(x)["checks"]!.AsArray().RemoveAt(4),
            x => Detail(x)["checks"]![4] = Size(x).DeepClone(), x => Size(x)["rule"] = "atLeast",
            x => Size(x)["actual"] = 0, x => Size(x)["compared"] = false, x => Size(x)["result"] = "notRead",
            x => { Size(x)["expected"] = 80; Size(x)["actual"] = 80; },
            x => Detail(x)["checks"]![3]!["actual"] = 1, x => Detail(x)["checks"]![6]!["expected"] = 15
        })
        {
            var run = WithKeys();
            var changed = Lookup(run);
            change(changed);
            Require(Evaluate(run, changed) == BridgeCheckVerdict.Unconfirmed);
        }

        var optional = WithKeys();
        var withoutDiscovery = Lookup(optional);
        TaskList(withoutDiscovery)[1]!["inventoryDetails"] = null;
        Require(Evaluate(optional, withoutDiscovery) == BridgeCheckVerdict.Matched);

        var difference = WithKeys();
        var compared = Lookup(difference);
        compared["result"]!["status"] = "completedWithIntentionalFailures";
        compared["result"]!["failedTasks"] = 1;
        TaskList(compared)[3]!["isSuccess"] = false;
        TaskList(compared)[3]!["normalizedErrorCode"] = "IsNotTrue";
        Detail(compared)["overallMatch"] = false;
        Size(compared)["actual"] = 80;
        Size(compared)["result"] = "mismatch";
        Require(Evaluate(difference, compared) == BridgeCheckVerdict.Different);
    }
}
