using System.Text.Json;
using System.Text.Json.Nodes;
using RFiDGear.Builder.Runtime;

internal static partial class OfficialBridgeRunTests
{
    private const string Presence = "synthetic-presentation";
    private static OfficialBridgeProtocol.Session CardSession => Session with { CardApproval = true };
    private static readonly DateTimeOffset Shown = DateTimeOffset.UnixEpoch.AddDays(1);
    private sealed class CardClock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = Shown.AddSeconds(1);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static JsonObject Notice(int seq, string method, JsonObject data)
    {
        data["sessionId"] = Session.ConnectionId;
        data["seq"] = seq;
        data["at"] = Shown;
        return Object(new { jsonrpc = "2.0", method, @params = new[] { data } });
    }

    private static JsonObject Mode() => Object(new
        { enabled = true, alreadyEnabled = false, stopOnDisconnect = true, requireApproval = true, approvalTimeoutMs = 15000 });
    private static JsonObject Enabled() => Notice(1, "autoModeChanged", Object(new { enabled = true, startedBy = "bridge", lastResultSeq = 0 }));
    private static JsonObject Offered() => Notice(2, "cardPresented", Object(new
        { presenceId = Presence, uid = OfficialBridgeLab.Card, projectRevision = Revision, expiresAt = Shown.AddSeconds(15) }));
    private static JsonObject Granted() => Notice(3, "cardPresentationEnded",
        Object(new { presenceId = Presence, reason = "approved", runId = RunId }));
    private static JsonElement Reply() => Json(Object(new { presenceId = Presence }));
    private static JsonObject Pending() => Object(new
    {
        instanceId = Instance, startupComplete = true, readerInitializing = false, uiResponsive = true,
        stale = false, isRunning = false, lastResultSeq = 0,
        autoMode = new { enabled = true, startedBy = "bridge", requireApproval = true, stopOnDisconnect = true, pendingPresenceId = Presence },
        project = new { path = Project, revision = Revision, loaded = true, taskCount = Plan.TaskCount },
        reader = new { state = "ready", hasCard = true, credentials = new[]
            { new { isPrimary = true, uid = OfficialBridgeLab.Card, typeCode = OfficialBridgeLab.CardType } } }
    });

    private static OfficialBridgeCheckRun OfferedRun()
    {
        var job = Prepare(session: CardSession);
        job.Card!.Observe(Json(Enabled()));
        job.Card.ConfirmStart(Json(Mode()));
        job.Card.Observe(Json(Offered()));
        return job;
    }

    private static OfficialBridgeCheckRun Decided()
    {
        var job = OfferedRun();
        job.Card!.Authorize(CardSession, Digest, Json(Pending()), () => true, new CardClock());
        return job;
    }

    private static JsonObject KeyForCard(OfficialBridgeCheckRun job, int index = 0)
    {
        var request = Callback(job, index);
        request.Remove("requestId");
        request.Remove("projectRevision");
        request["source"] = "autoMode";
        return request;
    }

    internal static void Presentation()
    {
        Reject(() => Prepare(session: CardSession with
            { Status = Session.Status with { MissingApprovalCapabilities = ["autoMode.approval"] } }));
        foreach (var field in Mode().Select(x => x.Key))
        {
            var job = Prepare(session: CardSession);
            var answer = Mode();
            answer[field] = field == "approvalTimeoutMs" ? 30000 : field == "alreadyEnabled";
            Reject(() => job.Card!.ConfirmStart(Json(answer)));
            Reject(() => job.Card!.ConfirmStart(Json(Mode())));
        }
        foreach (var change in new Action<JsonObject>[]
        {
            x => x["id"] = 1, x => x["method"] = "cardPresentationEnded",
            x => x["params"]![0]!["seq"] = 3, x => x["params"]![0]!["sessionId"] = "other",
            x => x["params"]![0]!["uid"] = "01020304050608", x => x["params"]![0]!["projectRevision"] = "other",
            x => x["params"]![0]!["presenceId"] = "", x => x["params"]![0]!["expiresAt"] = Shown.AddHours(1)
        })
        {
            var job = Prepare(session: CardSession);
            job.Card!.ConfirmStart(Json(Mode()));
            job.Card.Observe(Json(Enabled()));
            var item = Offered();
            change(item);
            Reject(() => job.Card.Observe(Json(item)));
            Reject(() => job.Card.Observe(Json(Offered())));
        }
        foreach (var change in new Action<JsonObject>[]
        {
            x => x["instanceId"] = "other", x => x["stale"] = true, x => x["isRunning"] = true, x => x["lastResultSeq"] = 1,
            x => x["activeRun"] = new JsonObject(), x => x["autoMode"]!["stopOnDisconnect"] = false,
            x => x["autoMode"]!["requireApproval"] = false, x => x["autoMode"]!["startedBy"] = "other",
            x => x["autoMode"]!["pendingPresenceId"] = "new", x => x["project"]!["revision"] = "later",
            x => x["project"]!["path"] = "other.rfPrj", x => x["project"]!["taskCount"] = Plan.Checks.Count,
            x => x["reader"]!["credentials"]![0]!["uid"] = "01020304050608",
            x => x["reader"]!["credentials"]!.AsArray().Add(new JsonObject()),
            x => x["reader"]!["credentials"]![0]!["typeCode"] = 1, x => x["reader"]!["state"] = "readFailed"
        })
        {
            var job = OfferedRun();
            var state = Pending();
            change(state);
            Reject(() => job.Card!.Authorize(CardSession, Digest, Json(state), () => throw new Exception("Stale approval."), new CardClock()));
            Require(!job.Card!.DecisionSent);
        }

        var closed = OfferedRun();
        Require(!closed.CloseRequests());
        Reject(() => closed.Card!.Authorize(CardSession, Digest, Json(Pending()), () => throw new Exception("Closed."), new CardClock()));
        var expired = new CardClock { Now = Shown.AddSeconds(15) };
        Reject(() => OfferedRun().Card!.Authorize(CardSession, Digest, Json(Pending()), () => true, expired));
        var slow = new CardClock();
        Reject(() => OfferedRun().Card!.Authorize(CardSession, Digest, Json(Pending()), () => { slow.Now = expired.Now; return true; }, slow));
        Reject(() => OfferedRun().Card!.Authorize(CardSession, Digest, Json(Pending()), () => false, new CardClock()));
        Reject(() => Decided().Card!.Authorize(CardSession, Digest, Json(Pending()), () => true, new CardClock()));
        foreach (var reason in new[] { "cardChanged", "projectChanged", "expired", "clientLost", "stopped", "declined", "notAdmitted" })
        {
            var job = OfferedRun();
            job.Card!.Observe(Json(Notice(3, "cardPresentationEnded", Object(new { presenceId = Presence, reason }))));
            Reject(() => job.Card.Authorize(CardSession, Digest, Json(Pending()), () => true, new CardClock()));
            Require(job.RunId is null && !job.Card.CanSupply);
        }
    }

    private static OfficialBridgeCheckRun AdmittedCard(bool ackFirst = false)
    {
        var job = Decided();
        if (ackFirst) job.Card!.ConfirmDecision(Reply());
        job.Card!.Observe(Json(Granted()));
        if (!ackFirst)
        {
            Require(!job.Card.CanSupply);
            job.Card.ConfirmDecision(Reply());
        }
        Require(job.Card.CanSupply && job.RunId == RunId);
        return job;
    }

    internal static void CardKeys()
    {
        static JsonElement Envelope(OfficialBridgeCheckRun job, object? id, int index = 0) =>
            Json(Object(new { jsonrpc = "2.0", id, method = "resolveKey", @params = new[] { KeyForCard(job, index) } }));

        foreach (bool ackFirst in new[] { true, false })
        {
            var job = Decided();
            var card = job.Card!;
            var inbox = new OfficialBridgeLab.KeyInbox(job.Checks.Count, card);
            inbox.Hold(Envelope(job, 1));
            Require(!inbox.TryTake(out _));
            if (ackFirst) card.ConfirmDecision(Reply());
            else card.Observe(Json(Granted()));
            Require(!inbox.TryTake(out _));
            if (ackFirst) card.Observe(Json(Granted()));
            else card.ConfirmDecision(Reply());
            Require(inbox.TryTake(out var query) && !inbox.TryTake(out _));
            Require(job.TryConfirmRequest(CardSession, Digest, query.GetProperty("params")[0], _ => true));
            Reject(() => inbox.Hold(Envelope(job, 1, 1)));
            Require(!inbox.TryTake(out _) && job.ConfirmedRequests == 1);
        }
        var pending = OfferedRun();
        Reject(() => new OfficialBridgeLab.KeyInbox(pending.Checks.Count, pending.Card).Hold(Envelope(pending, "early")));
        var overlap = Decided();
        var queue = new OfficialBridgeLab.KeyInbox(overlap.Checks.Count, overlap.Card);
        queue.Hold(Envelope(overlap, "one"));
        Reject(() => queue.Hold(Envelope(overlap, "two", 1)));
        overlap.Card!.Observe(Json(Granted()));
        overlap.Card.ConfirmDecision(Reply());
        Require(!queue.TryTake(out _));
        foreach (object? id in new object?[] { null, " ", new string('x', 257), false, 1.5 })
            Reject(() => new OfficialBridgeLab.KeyInbox(overlap.Checks.Count).Hold(Envelope(overlap, id)));

        var early = Decided();
        early.Card!.ConfirmDecision(Reply());
        Require(!early.TryConfirmRequest(CardSession, Digest, Json(KeyForCard(early)), _ => throw new Exception("Premature key.")));
        var foreign = Decided();
        Reject(() => foreign.Card!.ConfirmDecision(Json(Object(new { presenceId = "foreign" }))));
        var replay = AdmittedCard(true);
        Reject(() => replay.Card!.ConfirmDecision(Reply()));
        Require(!replay.Card!.CanSupply);
        var stopped = AdmittedCard();
        Reject(() => stopped.Card!.Observe(Json(Notice(4, "autoModeChanged", Object(new { enabled = false })))));
        Require(!stopped.TryConfirmRequest(CardSession, Digest, Json(KeyForCard(stopped)), _ => true));

        foreach (var change in new Action<JsonObject>[]
        {
            x => x["source"] = "bridge", x => x["source"] = "gui", x => x["runId"] = "another",
            x => x["requestId"] = "other", x => x["projectRevision"] = Revision, x => x["presenceId"] = "other",
            x => x["cardUid"] = "01020304050608", x => x["applicationId"] = 0, x => x["reference"] = "other",
            x => x["slotId"] = "another", x => x["keyNumber"] = 1, x => x["taskIndex"] = "20",
            x => x["algorithm"] = "des", x => x["usage"] = "change", x => x["interactive"] = true
        })
        {
            var job = AdmittedCard();
            var ask = KeyForCard(job);
            change(ask);
            Require(!job.TryConfirmRequest(CardSession, Digest, Json(ask), _ => throw new Exception("Unbound key.")));
            Require(!job.TryConfirmRequest(CardSession, Digest, Json(KeyForCard(job)), _ => true));
        }
        foreach (var host in new[] { Session, CardSession with { ConnectionId = "reconnected" }, CardSession with { Instance = "other" } })
        {
            var job = AdmittedCard();
            Require(!job.TryConfirmRequest(host, Digest, Json(KeyForCard(job)), _ => true));
        }
        var edited = AdmittedCard();
        Require(!edited.TryConfirmRequest(CardSession, "different", Json(KeyForCard(edited)), _ => true));
        var declined = AdmittedCard();
        Require(!declined.TryConfirmRequest(CardSession, Digest, Json(KeyForCard(declined)), _ => false));
        Require(!declined.Card!.CanSupply);
        Require(!declined.TryConfirmRequest(CardSession, Digest, Json(KeyForCard(declined)), _ => true));
    }

    private static (OfficialBridgeCheckRun Job, JsonObject Log) FinishCard(Action<JsonObject>? alter = null)
    {
        var job = AdmittedCard(true);
        for (int i = 0; i < job.Checks.Count; i++)
            Require(job.TryConfirmRequest(CardSession, Digest, Json(KeyForCard(job, i)), _ => true));
        var result = Lookup(job)["result"]!.AsObject();
        result.Remove("requestId");
        result["source"] = "autoMode";
        result["presenceId"] = Presence;
        alter?.Invoke(result);
        job.Card!.Observe(Json(Notice(4, "autoRunCompleted", Object(new { result }))));
        Require(!job.Card.CanSupply);
        return (job, Object(new { instanceId = Instance, gap = false, lastResultSeq = 1, results = new[] { result } }));
    }

    internal static void CardEvidence()
    {
        var (valid, log) = FinishCard();
        Require(OfficialBridgeReadback.EvaluateCard(valid, CardSession, Digest, Json(log)) == BridgeCheckVerdict.Matched);
        Require(OfficialBridgeReadback.EvaluateCard(valid, CardSession, Digest, Json(log)) == BridgeCheckVerdict.Unconfirmed);
        foreach (var field in new[] { "source", "requestId", "presenceId", "projectRevision", "runId", "resultSeq" })
            Reject(() => FinishCard(result => result[field] = "other"));
        foreach (var change in new Action<JsonObject>[]
        {
            x => x["instanceId"] = "other", x => x["lastResultSeq"] = 2, x => x["gap"] = true,
            x => x["results"]!.AsArray().Clear(), x => x["results"]!.AsArray().Add(new JsonObject()),
            x => x["results"]![0]!["runId"] = "other", x => x["results"]![0]!["presenceId"] = "new",
            x => x["results"]![0]!["status"] = "failure"
        })
        {
            var (job, list) = FinishCard();
            change(list);
            Require(OfficialBridgeReadback.EvaluateCard(job, CardSession, Digest, Json(list)) == BridgeCheckVerdict.Unconfirmed);
        }
        // Even a seemingly successful payload accompanied by an explicit abort is not usable.
        var (stopped, priorLog) = FinishCard();
        stopped.Card!.Observe(Json(Notice(5, "autoModeChanged",
            Object(new { enabled = false, lastStopReason = "runAborted", lastResultSeq = 1 }))));
        Require(stopped.Card.Aborted && OfficialBridgeReadback.EvaluateCard(stopped, CardSession, Digest, Json(priorLog)) ==
            BridgeCheckVerdict.Unconfirmed);
        var (wrong, consistent) = FinishCard(x => x["cardUid"] = "01020304050608");
        Require(OfficialBridgeReadback.EvaluateCard(wrong, CardSession, Digest, Json(consistent)) == BridgeCheckVerdict.Unconfirmed);
        var (prior, previous) = FinishCard();
        Require(OfficialBridgeReadback.EvaluateCard(prior, CardSession with { ConnectionId = "other" }, Digest, Json(previous)) ==
            BridgeCheckVerdict.Unconfirmed);
    }
}
