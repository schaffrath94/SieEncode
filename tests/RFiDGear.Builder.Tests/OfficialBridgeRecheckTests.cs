using System.Text.Json;
using System.Text.Json.Nodes;
using RFiDGear.Builder.RfPrj;
using RFiDGear.Builder.Runtime;

internal static partial class OfficialBridgeRunTests
{
    private static OfficialBridgeProtocol.Session SecondSession => CardSession with { ConnectionId = "second-connection" };
    private const string SecondPresence = "second-presentation";

    private static JsonObject EmptyReader() => Object(new
        { reader = new { state = "ready", hasCard = false, credentials = Array.Empty<object>() } });

    private static OfficialBridgeRecheck FirstPass(bool removed = false)
    {
        var (first, log) = FinishCard();
        var attempt = OfficialBridgeRecheck.Begin(first, CardSession, Digest, Json(log));
        if (removed) attempt.ObserveRemoval(SecondSession, Digest, Json(EmptyReader()));
        return attempt;
    }

    private static OfficialBridgeCheckRun Reapply(OfficialBridgeRecheck attempt,
        OfficialBridgeProtocol.Session? session = null, string digest = "", string revision = Revision,
        string uid = OfficialBridgeLab.Card, int type = OfficialBridgeLab.CardType) =>
        attempt.Prepare(session ?? SecondSession, digest == "" ? Digest : digest,
            Json(Object(new { path = Project, taskCount = Plan.TaskCount, revision })),
            Json(Object(new { reader = new { state = "ready", hasCard = true, credentials = new[]
                { new { isPrimary = true, uid, typeCode = type } } } })),
            Json(Object(new { providerId = OfficialBridgeCheckPlan.Provider, ownRunsOnly = true })));

    internal static void FreshReader()
    {
        var (first, log) = FinishCard();
        log["gap"] = true;
        Reject(() => OfficialBridgeRecheck.Begin(first, CardSession, Digest, Json(log)));
        var (matched, receipt) = FinishCard();
        _ = OfficialBridgeRecheck.Begin(matched, CardSession, Digest, Json(receipt));
        Reject(() => OfficialBridgeRecheck.Begin(matched, CardSession, Digest, Json(receipt)));

        foreach (var change in new Action<JsonObject>[]
        {
            x => x["reader"]!["hasCard"] = true,
            x => x["reader"]!["credentials"]!.AsArray().Add(new JsonObject()),
            x => x["reader"]!["state"] = "busy", x => x["reader"]!["state"] = "unknown",
            x => x["reader"]!["state"] = "noReader", x => x["reader"]!["state"] = "readFailed",
            x => x["reader"]!["state"] = null, x => x["reader"]!.AsObject().Remove("credentials"),
            x => x["reader"]!.AsObject().Remove("hasCard"), x => x["reader"] = null, x => x["stale"] = false
        })
        {
            var pending = FirstPass();
            var scan = EmptyReader();
            change(scan);
            Reject(() => pending.ObserveRemoval(SecondSession, Digest, Json(scan)));
            Reject(() => pending.ObserveRemoval(SecondSession, Digest, Json(EmptyReader())));
        }

        foreach (var peer in new[] { CardSession, SecondSession with { Instance = "restarted" },
            SecondSession with { CardApproval = false }, SecondSession with { Status = CardSession.Status with { Busy = true } } })
            Reject(() => FirstPass().ObserveRemoval(peer, Digest, Json(EmptyReader())));
        Reject(() => FirstPass().ObserveRemoval(SecondSession, "new", Json(EmptyReader())));
        Reject(() => Reapply(FirstPass()));
        Reject(() => Reapply(FirstPass(true), SecondSession with { ConnectionId = "other" }));
        Reject(() => Reapply(FirstPass(true), digest: "different"));
        Reject(() => Reapply(FirstPass(true), revision: "edited"));
        Reject(() => Reapply(FirstPass(true), type: 0));
        var replaced = FirstPass(true);
        Reject(() => Reapply(replaced, uid: "01020304050608"));
        Reject(() => Reapply(replaced));
        var once = FirstPass(true);
        _ = Reapply(once);
        Reject(() => Reapply(once));
    }

    internal static void FreshApproval()
    {
        static JsonElement OnSecond(JsonObject envelope)
        {
            envelope["params"]![0]!["sessionId"] = SecondSession.ConnectionId;
            return Json(envelope);
        }
        static OfficialBridgeCheckRun Next(long resultSeq = 1, string presence = SecondPresence)
        {
            var job = Reapply(FirstPass(true));
            var card = job.Card!;
            var enabled = Enabled();
            enabled["params"]![0]!["lastResultSeq"] = resultSeq;
            card.Observe(OnSecond(enabled));
            card.ConfirmStart(Json(Mode()));
            var presented = Offered();
            presented["params"]![0]!["presenceId"] = presence;
            card.Observe(OnSecond(presented));
            var pending = Pending();
            pending["lastResultSeq"] = resultSeq;
            pending["autoMode"]!["pendingPresenceId"] = presence;
            card.Authorize(SecondSession, Digest, Json(pending), () => true, new CardClock());
            card.ConfirmDecision(Json(Object(new { presenceId = presence })));
            return job;
        }
        Reject(() => Next(resultSeq: 0));
        Reject(() => Next(resultSeq: 2));
        Reject(() => Next(presence: Presence));
        var duplicate = Next();
        var ended = Granted();
        ended["params"]![0]!["presenceId"] = SecondPresence;
        Reject(() => duplicate.Card!.Observe(OnSecond(ended)));
        Require(!duplicate.Card!.CanSupply);
        var next = Next();
        ended["params"]![0]!["runId"] = "second-run";
        next.Card!.Observe(OnSecond(ended));
        Require(next.Card.CanSupply);
        Require(!next.TryConfirmRequest(SecondSession, Digest, Json(KeyForCard(next)),
            _ => throw new Exception("Stale run requested a key.")));
    }
}
