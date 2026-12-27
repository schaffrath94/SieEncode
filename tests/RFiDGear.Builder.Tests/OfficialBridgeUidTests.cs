using System.Text.Json.Nodes;
using System.Xml.Linq;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;
using RFiDGear.Builder.Runtime;

internal static partial class OfficialBridgeRunTests
{
    internal static void UidPlan()
    {
        var other = OfficialBridgeLab.Application();
        other.Id = "040506";
        var before = OfficialBridgeCheckPlan.Create(
            new ComposedProfiles([], [OfficialBridgeLab.Application(), other], []), new ProjectDefinition());
        var guarded = before.ForApprovedCard();
        Require(!before.RequiresUid && before.TaskCount == 6 && guarded.RequiresUid && guarded.TaskCount == 7);
        Require(guarded.Project.Tasks.Count == guarded.TaskCount && guarded.Checks.Count == 6);
        Require(guarded.Project.Tasks.All(t => !t.Value.Contains(OfficialBridgeLab.Card, StringComparison.Ordinal)));
        Require(RfPrjSecretProtection.FindPlaintextSecretElements(guarded.Project).Count == 0);
        var first = guarded.Project.Tasks[0];
        XNamespace xsi = "http://www.w3.org/2001/XMLSchema-instance";
        Require(first.Attribute(xsi + "type")?.Value == "GenericChipTaskViewModel" &&
            TaskXml.Get(first, "CurrentTaskIndex") == "1" && TaskXml.Get(first, "SelectedTaskType") == "CheckUID" &&
            TaskXml.Get(first, "SelectedUIDOfChip") == "$EXPECTEDUID" && first.Element("KeyBindings") is null &&
            TaskXml.Get(first, "SelectedExecuteConditionErrorLevel") == "Empty");
        for (int i = 1; i < guarded.TaskCount; i++)
        {
            var task = guarded.Project.Tasks[i];
            Require(TaskXml.Get(task, "SelectedExecuteConditionTaskIndex") == "1" &&
                TaskXml.Get(task, "SelectedExecuteConditionErrorLevel") == "NoError" &&
                TaskXml.Get(task.Descendants("KeyBindingEntry").Single(), "Reference") == guarded.Checks[i - 1].Reference);
        }
        Reject(() => guarded.ForApprovedCard());
        Reject(() => Prepare(plan: before));
        TaskXml.Set(before.Project.Tasks[0], "SelectedTaskType", "ChangeFileSettings");
        Reject(() => before.ForApprovedCard());
        Require(guarded.MatchesGeneratedProject(guarded.Project));

        foreach (var mutation in new Action<IReadOnlyList<XElement>>[]
        {
            tasks => tasks[0].Remove(),
            tasks => TaskXml.Set(tasks[0], "SelectedUIDOfChip", OfficialBridgeLab.Card),
            tasks => TaskXml.Set(tasks[0], "SelectedUIDOfChip", "$ANOTHER"),
            tasks => TaskXml.SetCondition(tasks[1], null, "Empty"),
            tasks => TaskXml.SetCondition(tasks[2], 1, "CardNotExpected"),
            tasks => TaskXml.SetCondition(tasks[3], 10, "NoError")
        })
        {
            var plan = OfficialBridgeLab.Project();
            mutation(plan.Project.Tasks);
            Reject(() => Prepare(plan: plan));
        }

        // Even a well-formed provider request may never target the UID task.
        var admitted = Admit();
        var key = Callback(admitted);
        key["taskIndex"] = "1";
        Require(!admitted.TryConfirmRequest(Session, Digest, Json(key), _ => throw new Exception("UID task requested a key.")));
    }

    internal static void UidEvidence()
    {
        foreach (var change in new Action<JsonArray>[]
        {
            tasks => tasks.RemoveAt(0),
            tasks => tasks[0] = tasks[1]!.DeepClone(),
            tasks => tasks[0]!["position"] = 1,
            tasks => tasks[0]!["projectTaskIndex"] = "10",
            tasks => tasks[0]!["taskTypeName"] = "MifareDesfireSetupViewModel",
            tasks => tasks[0]!["skipReason"] = "ExecuteConditionNotMet",
            tasks => tasks[0]!["normalizedErrorCode"] = "CardNotExpected",
            tasks => tasks[0]!["isSuccess"] = false,
            tasks => tasks[0]!["verificationDetails"] = new JsonObject()
        })
        {
            // All keys, matching card, positive summary, and even matching event and log
            // must not override a missing or contradictory UID outcome.
            var single = WithKeys();
            var lookup = Lookup(single);
            change(lookup["result"]!["taskOutcomes"]!.AsArray());
            Require(OfficialBridgeReadback.Evaluate(single, Instance, Digest, Json(lookup)) == BridgeCheckVerdict.Unconfirmed);

            var auto = AdmittedCard();
            for (int i = 0; i < auto.Checks.Count; i++)
                Require(auto.TryConfirmRequest(CardSession, Digest, Json(KeyForCard(auto, i)), _ => true));
            var result = Lookup(auto)["result"]!.AsObject();
            result.Remove("requestId");
            result["source"] = "autoMode";
            result["presenceId"] = Presence;
            change(result["taskOutcomes"]!.AsArray());
            auto.Card!.Observe(Json(Notice(4, "autoRunCompleted", Object(new { result }))));
            var log = Object(new { instanceId = Instance, gap = false, lastResultSeq = 1, results = new[] { result } });
            Require(OfficialBridgeReadback.EvaluateCard(auto, CardSession, Digest, Json(log)) == BridgeCheckVerdict.Unconfirmed);
        }
    }
}
