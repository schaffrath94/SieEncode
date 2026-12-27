using System.Globalization;
using System.Text.Json;
using RFiDGear.Builder.RfPrj;

namespace RFiDGear.Builder.Runtime;

internal enum BridgeCheckVerdict { Unconfirmed, Matched, Different, AuthenticationRejected, AccessDenied, KeyUnavailable, TransportError }

// Keep only locally known names and validated numeric metadata. No callback reference,
// raw host messages, card identifier, key, file content or project path is part of the report.
internal sealed record BridgeFieldComparison(string Field, int Expected, int Actual);
internal sealed record BridgeTaskComparison(int TaskIndex, string TaskType, string ApplicationId, int? FileNumber,
    BridgeCheckVerdict Verdict, IReadOnlyList<BridgeFieldComparison> Fields);
internal sealed record BridgeCheckReport(BridgeCheckVerdict Verdict, IReadOnlyList<BridgeTaskComparison> Tasks);

/// <summary>Only checks already selected by Studio. No general task success or write approval.</summary>
internal static class OfficialBridgeReadback
{
    private static readonly BridgeCheckReport Unconfirmed = new(BridgeCheckVerdict.Unconfirmed, []);

    internal static BridgeCheckVerdict Evaluate(OfficialBridgeCheckRun run, string instance, string archiveSha256,
        JsonElement lookup) => Assess(run, instance, archiveSha256, lookup).Verdict;

    internal static BridgeCheckVerdict EvaluateCard(OfficialBridgeCheckRun run, OfficialBridgeProtocol.Session host,
        string archiveSha256, JsonElement log) => AssessCard(run, host, archiveSha256, log).Verdict;

    internal static BridgeCheckReport Assess(OfficialBridgeCheckRun run, string instance, string archiveSha256,
        JsonElement lookup) => EvaluateCore(run, instance, archiveSha256, lookup, null);

    internal static BridgeCheckReport AssessCard(OfficialBridgeCheckRun run, OfficialBridgeProtocol.Session host,
        string archiveSha256, JsonElement log) => EvaluateCore(run, host.Instance, archiveSha256, log, host);

    private static BridgeCheckReport EvaluateCore(OfficialBridgeCheckRun run, string instance, string archiveSha256,
        JsonElement lookup, OfficialBridgeProtocol.Session? cardHost)
    {
        if (!run.TryTakeResult(out var complete) || instance != run.Instance || archiveSha256 != run.ArchiveSha256)
            return Unconfirmed;
        try
        {
            JsonElement result;
            if (cardHost is not null && run.Card is not null)
            {
                result = run.Card.TakeResult(cardHost, archiveSha256, lookup);
                if (run.Card.Aborted) return Unconfirmed;
            }
            else
            {
                if (cardHost is not null || run.Card is not null) return Unconfirmed;
                OfficialBridgeProtocol.RejectDuplicates(lookup);
                if (Text(lookup, "state") != "completed") return Unconfirmed;
                result = lookup.GetProperty("result");
                if (Text(result, "requestId") != run.RequestId || Text(result, "source") != "bridge" ||
                    Present(result, "presenceId")) return Unconfirmed;
            }
            if (Text(result, "runId") != run.RunId ||
                Text(result, "projectRevision") != run.Revision || Text(result, "cardUid") != run.CardUid ||
                Text(result, "failureReason") != "none" || result.GetProperty("resultSeq").GetInt64() <= 0 ||
                Number(result, "totalTasks") != run.TaskCount)
                return Unconfirmed;

            var tasks = result.GetProperty("taskOutcomes");
            // No current plan requests discovery. A list attached to a comparison, a UID
            // gate or the run itself cannot stand in for the selected operation (#232).
            if (tasks.GetArrayLength() != run.TaskCount || Present(result, "inventoryDetails") ||
                tasks.EnumerateArray().Any(task => Present(task, "inventoryDetails"))) return Unconfirmed;

            // A matching result UID alone says nothing about whether the task actually ran.
            var gate = tasks[0];
            if (Number(gate, "position") != 0 || Present(gate, "skipReason") || Present(gate, "verificationDetails") ||
                Text(gate, "projectTaskIndex") != OfficialBridgeCheckPlan.UidTaskIndex.ToString(CultureInfo.InvariantCulture) ||
                Text(gate, "taskTypeName") != "GenericChipTaskViewModel" ||
                !gate.GetProperty("isSuccess").GetBoolean() || Text(gate, "normalizedErrorCode") != "NoError")
                return Unconfirmed;

            var comparisons = new List<BridgeTaskComparison>(run.Checks.Count);
            int failures = 0;
            var verdict = BridgeCheckVerdict.Matched;
            for (int i = 0; i < run.Checks.Count; i++)
            {
                var check = run.Checks[i];
                var task = tasks[i + 1];
                if (Number(task, "position") != i + 1 || Present(task, "skipReason") ||
                    Text(task, "projectTaskIndex") != check.TaskIndex.ToString(CultureInfo.InvariantCulture) ||
                    Text(task, "taskTypeName") != "MifareDesfireSetupViewModel")
                    return Unconfirmed;

                bool success = task.GetProperty("isSuccess").GetBoolean();
                var error = Text(task, "normalizedErrorCode");
                if (success != (error == "NoError")) return Unconfirmed;
                var fields = new List<BridgeFieldComparison>();
                if (check.TaskType == "CheckFileSettings" && (success || error == "IsNotTrue"))
                {
                    if (!FileEvidence(task.GetProperty("verificationDetails"), check, success, fields))
                        return Unconfirmed;
                }
                else if (Present(task, "verificationDetails")) return Unconfirmed;
                var current = error switch
                {
                    "NoError" => BridgeCheckVerdict.Matched,
                    "IsNotTrue" when check.TaskType != "AuthenticateApplication" => BridgeCheckVerdict.Different,
                    "AuthFailure" => BridgeCheckVerdict.AuthenticationRejected,
                    "PermissionDenied" => BridgeCheckVerdict.AccessDenied,
                    "KeyUnavailable" => BridgeCheckVerdict.KeyUnavailable,
                    "TransportError" => BridgeCheckVerdict.TransportError,
                    _ => BridgeCheckVerdict.Unconfirmed
                };
                if (current == BridgeCheckVerdict.Unconfirmed ||
                    (i >= run.ConfirmedRequests && current != BridgeCheckVerdict.KeyUnavailable))
                    return Unconfirmed;
                comparisons.Add(new(check.TaskIndex, check.TaskType, check.ApplicationId, check.FileNumber,
                    current, fields.AsReadOnly()));
                if (success) continue;
                failures++;
                if (failures > 1 && current != verdict) return Unconfirmed;
                verdict = current;
            }

            if (Number(result, "failedTasks") != failures) return Unconfirmed;
            string status = Text(result, "status");
            if (failures == 0 ? status != "success" : status is not ("failure" or "completedWithIntentionalFailures"))
                return Unconfirmed;
            // Do not hand out partial metadata after a denied callback or a broken exchange.
            if (!complete) return verdict == BridgeCheckVerdict.KeyUnavailable ? new(verdict, []) : Unconfirmed;
            return new(verdict, comparisons.AsReadOnly());
        }
        catch (Exception ex) when (ex is KeyNotFoundException or FormatException or InvalidOperationException or InvalidDataException)
        {
            return Unconfirmed;
        }
    }

    private static bool FileEvidence(JsonElement detail, OfficialBridgeCheck check, bool success,
        List<BridgeFieldComparison> fields)
    {
        if (check.ExpectedFileSettings is not { Count: 7 } expected ||
            Number(detail, "schemaVersion") != 1 || Text(detail, "kind") != "desfire.fileSettings" ||
            Text(detail, "compareMode") != "all" || Present(detail, "errorCode") ||
            Number(detail, "applicationId") != Convert.ToInt32(check.ApplicationId, 16) ||
            Number(detail, "fileNumber") != check.FileNumber || detail.GetProperty("overallMatch").GetBoolean() != success)
            return false;

        var seen = new HashSet<string>(StringComparer.Ordinal);
        bool match = true;
        foreach (var item in detail.GetProperty("checks").EnumerateArray())
        {
            string name = Text(item, "name");
            if (!expected.TryGetValue(name, out int wanted) || !seen.Add(name) ||
                !item.GetProperty("compared").GetBoolean() || Number(item, "expected") != wanted ||
                (name == "fileSize" ? Text(item, "rule") != "exact" : Present(item, "rule")))
                return false;
            int actual = Number(item, "actual");
            if (name switch
                {
                    "fileType" => actual is not (0 or 1),
                    "fileSize" => actual is <= 0 or > 0xFFFFFF,
                    "communicationMode" => actual is not (0 or 1 or 3),
                    _ => actual is < 0 or > 15
                }) return false;
            if (Text(item, "result") != (actual == wanted ? "match" : "mismatch")) return false;
            fields.Add(new(name, wanted, actual));
            match &= actual == wanted;
        }
        return seen.Count == expected.Count && match == success;
    }

    private static bool Present(JsonElement obj, string key) =>
        obj.TryGetProperty(key, out var item) && item.ValueKind != JsonValueKind.Null;
    private static int Number(JsonElement obj, string key) => obj.GetProperty(key).GetInt32();
    private static string Text(JsonElement obj, string key) => obj.GetProperty(key).GetString() ?? throw new InvalidDataException();
}
