using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using RFiDGear.Builder.Runtime;

internal static partial class OfficialBridgeRunTests
{
    internal static void LookupAfterLoss()
    {
        var job = Prepare();
        var saved = OfficialBridgeReceipt.Capture(job);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(saved);
        var text = Encoding.UTF8.GetString(bytes);
        foreach (var hidden in new[] { Instance, Revision, job.CardUid, Project, job.Checks[0].Reference, job.ConnectionId })
            Require(!text.Contains(hidden, StringComparison.Ordinal));
        var parsed = OfficialBridgeReceipt.Parse(bytes);
        Require(parsed == saved);
        void Refuse(string altered) => Reject(() => OfficialBridgeReceipt.Parse(Encoding.UTF8.GetBytes(altered)));
        Refuse(text[..^1]);
        Refuse(text[..^1] + ",\"RequestId\":\"" + job.RequestId + "\"}");
        Refuse(text[..^1] + ",\"cardUid\":\"unexpected\"}");
        Refuse(new string(' ', 4097));
        foreach (var field in Object(saved).Select(pair => pair.Key))
        {
            var missing = Object(saved);
            missing.Remove(field);
            Refuse(missing.ToJsonString());
        }
        foreach (var changed in new[]
        {
            saved with { RequestId = "other" }, saved with { ArchiveSha256 = "wrong" },
            saved with { RevisionDigest = "" }, saved with { InstanceDigest = "x" }, saved with { TaskCount = 1 }
        }) Refuse(JsonSerializer.Serialize(changed));

        var again = Session with { ConnectionId = "another" };
        var restarted = again with { Instance = "another-process" };
        JsonElement State(string state) => Json(Object(new { state }));
        var lost = State("interruptedByRestart");
        Require(parsed.Observe(again, State("running")) == BridgeLookupState.Running);
        Require(parsed.Observe(restarted, State("running")) == BridgeLookupState.Unconfirmed);
        Require(parsed.Observe(again, State("unknown")) == BridgeLookupState.Unknown);
        Require(parsed.Observe(restarted, lost) == BridgeLookupState.InterruptedByRestart);
        Require(parsed.Observe(again, lost) == BridgeLookupState.Unconfirmed);
        Require(parsed.Observe(again, State("unexpected")) == BridgeLookupState.Unconfirmed);
        Require(parsed.Observe(restarted, State("completed")) == BridgeLookupState.CompletedWithoutResult);
        Require(parsed.Observe(again, Json(Object(new { state = "completed", result = (object?)null }))) ==
            BridgeLookupState.CompletedWithoutResult);
        var answer = Json(Lookup(job));
        Require(parsed.Observe(again, answer) == BridgeLookupState.ResultPresent);
        Require(parsed.Observe(restarted, answer) == BridgeLookupState.Unconfirmed);
        Require(parsed.Observe(CardSession, answer) == BridgeLookupState.Unconfirmed);
        Require((parsed with { CardApproval = true }).Observe(again, answer) == BridgeLookupState.Unconfirmed);
        Require(parsed.Observe(again with { Status = again.Status with { MissingCapabilities = ["execution.journal"] } },
            answer) == BridgeLookupState.Unconfirmed);
        foreach (var change in new Action<JsonObject>[]
        {
            x => x["state"] = "unknown", x => x["state"] = "running", x => x["result"]!["source"] = "autoMode",
            x => x["result"]!["runId"] = "", x => x["result"]!["requestId"] = "unrelated",
            x => x["result"]!["projectRevision"] = "updated", x => x["result"]!["presenceId"] = "unexpected",
            x => x["result"]!["totalTasks"] = 0, x => x["result"]!["taskOutcomes"]!.AsArray().RemoveAt(1)
        })
        {
            var value = Lookup(job);
            change(value);
            Require(parsed.Observe(again, Json(value)) == BridgeLookupState.Unconfirmed);
        }

        // A plausible full result without the original start acknowledgement is never a pass.
        Require(OfficialBridgeReadback.Evaluate(job, Instance, Digest, answer) == BridgeCheckVerdict.Unconfirmed);
        Reject(() => job.ConfirmStart(Json(Start(job))));
        Require(!job.TryConfirmRequest(Session, Digest, Json(Callback(job)), _ => throw new Exception("Recovered authority.")));
    }
}
