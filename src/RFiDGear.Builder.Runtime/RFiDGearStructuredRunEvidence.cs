using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RFiDGear.Builder.RfPrj;

namespace RFiDGear.Builder.Runtime;

public sealed record RFiDGearStructuredTaskOutcome(
    int Position, string Index, string Type, string Decision, string SkipReason,
    string Outcome, string ErrorCode, string Timestamp)
{
    public IReadOnlyList<string> PiccApplicationIds { get; init; } = [];
    // Only the live structured parser can attest an explicit, count-matched list.
    // The default empty array of a missing IO block must never establish an empty card.
    internal bool ConfirmedPiccList { get; init; }
    public bool? PiccAuthMatched { get; init; }
    public string PiccAuthResult { get; init; } = "";
    public int? PiccKeySettings { get; init; }
    public int? PiccFreeMemoryBytes { get; init; }
    public bool? PiccCreateDeleteWithoutMasterKey { get; init; }
}

public sealed record RFiDGearStructuredRunEvidence(
    string RunIdHash, string TerminalEvent,
    IReadOnlyList<RFiDGearStructuredTaskOutcome> TaskOutcomes,
    bool Correlated, string CorrelationError)
{
    internal RFiDGearStructuredTaskOutcome? ConfirmedInventory(IReadOnlyList<RfPrjTaskSummary> tasks)
    {
        if (!Correlated || TerminalEvent != "TaskLoop.Success" || tasks.Count != TaskOutcomes.Count) return null;
        RFiDGearStructuredTaskOutcome? inventory = null;
        for (int i = 0; i < tasks.Count; ++i)
        {
            var result = TaskOutcomes[i];
            if (result.Position != i || tasks[i].Position != i ||
                result.Index != tasks[i].Index || result.Type != tasks[i].Type) return null;
            if (result.Type != "PICCApplicationInventory") continue;
            if (inventory != null || !result.ConfirmedPiccList || result.Outcome != "Successful" || result.ErrorCode != "NoError") return null;
            inventory = result;
        }
        return inventory;
    }

    public static RFiDGearStructuredRunEvidence Empty { get; } = new("", "", [], false, "Keine strukturierten RFiDGear-Laufereignisse vorhanden.");
}

public static class RFiDGearStructuredRunParser
{
    private sealed record ParsedEvent(string Stage, string RunId, JsonElement Details, bool Ambiguous);

    public static RFiDGearStructuredRunEvidence Parse(string? rawLog, IReadOnlyList<RfPrjTaskSummary> taskMap)
    {
        ArgumentNullException.ThrowIfNull(taskMap);
        var recognition = taskMap.Any(task => task.Type == "PICCApplicationInventory");
        var events = ParseEvents(rawLog, recognition).ToArray();
        if (events.Length == 0) return RFiDGearStructuredRunEvidence.Empty;

        var terminalIndex = Array.FindLastIndex(events, item => item.Stage is "TaskLoop.Success" or "TaskLoop.Failure");
        var terminal = terminalIndex >= 0 ? events[terminalIndex] : null;
        var priorTerminalIndex = terminalIndex > 0
            ? Array.FindLastIndex(events, terminalIndex - 1, terminalIndex, item => item.Stage is "TaskLoop.Success" or "TaskLoop.Failure")
            : -1;
        var segmentEnd = terminalIndex >= 0 ? terminalIndex : events.Length - 1;
        var segment = events.Skip(priorTerminalIndex + 1).Take(segmentEnd - priorTerminalIndex).ToArray();
        var selectedRunId = terminal?.RunId;
        if (string.IsNullOrWhiteSpace(selectedRunId))
            selectedRunId = segment.LastOrDefault(item => item.Stage == "Task.Outcome" && !string.IsNullOrWhiteSpace(item.RunId))?.RunId;
        if (string.IsNullOrWhiteSpace(selectedRunId))
            return new("", terminal?.Stage ?? "", [], false, "Strukturierte RFiDGear-Ereignisse enthalten keine RunId.");
        if (segment.Any(item => string.IsNullOrWhiteSpace(item.RunId) || item.RunId != selectedRunId))
            return new(Hash(selectedRunId), terminal?.Stage ?? "", [], false, "Task- und Terminalereignisse sind nicht auf genau eine RunId korreliert.");

        if (recognition && (segment.Any(item => item.Ambiguous) ||
            terminalIndex >= 0 && terminalIndex != events.Length - 1))
            return Failure(selectedRunId, terminal, [], "Die Inventur enthält mehrdeutige oder nachlaufende Ereignisse.");

        var outcomes = new List<RFiDGearStructuredTaskOutcome>();
        var positions = new HashSet<int>();
        foreach (var item in segment.Where(item => item.Stage == "Task.Outcome"))
        {
            var position = Int(item.Details, "TaskPosition") ?? Int(item.Details, "TaskExecutionIndex") ?? Int(item.Details, "ExecutionIndex");
            if (position is not int execution || execution < 0 || execution >= taskMap.Count)
                return Failure(selectedRunId, terminal, outcomes, "Task.Outcome enthält keine gültige TaskPosition.");
            if (!positions.Add(execution))
                return Failure(selectedRunId, terminal, outcomes, $"TaskPosition {execution} ist im Lauf doppelt enthalten.");
            var expected = taskMap[execution];
            var index = Text(item.Details, "TaskId");
            if (index.Length == 0) index = Text(item.Details, "CurrentTaskIndex");
            if (index.Length == 0) index = expected.Index;
            var type = Text(item.Details, "TaskType");
            if (type.Length == 0) type = expected.Type;
            if (index != expected.Index || type != expected.Type)
                return Failure(selectedRunId, terminal, outcomes, $"Task.Outcome an Position {execution} passt nicht zum angeforderten Taskplan.");
            var parsedOutcome = new RFiDGearStructuredTaskOutcome(execution, index, type, Text(item.Details, "Decision"),
                Text(item.Details, "SkipReason"), Text(item.Details, "Outcome"),
                Text(item.Details, "ErrorCode"), Text(item.Details, "Timestamp"));
            bool hasIo = item.Details.TryGetProperty("IO", out var io) && io.ValueKind == JsonValueKind.Object;
            if (type == "PICCApplicationInventory" && parsedOutcome.Outcome == "Successful")
            {
                if (!hasIo || !WasExecuted(item.Details, parsedOutcome) || !TryApplicationIds(io, out var ids))
                    return Failure(selectedRunId, terminal, outcomes, "Vollständige AID-Liste mit übereinstimmender Anzahl fehlt.");
                var settings = NonNegativeInt(io, "PICCKeySettings");
                if (settings > byte.MaxValue) settings = null;
                bool? allowed = io.TryGetProperty("PICCCreateDeleteWithoutMasterKey", out var flag) &&
                    flag.ValueKind is JsonValueKind.True or JsonValueKind.False ? flag.GetBoolean() : null;
                parsedOutcome = parsedOutcome with
                {
                    ConfirmedPiccList = true,
                    PiccApplicationIds = ids,
                    PiccKeySettings = settings,
                    PiccFreeMemoryBytes = NonNegativeInt(io, "PICCFreeMemoryBytes"),
                    PiccCreateDeleteWithoutMasterKey = settings is int bits && allowed == ((bits & 4) != 0) ? allowed : null
                };
            }
            else if (hasIo && type == "PICCAuthCheck")
            {
                var result = Text(io, "PICCAuthResult");
                var matched = io.TryGetProperty("PICCAuthMatched", out var match) &&
                    match.ValueKind is JsonValueKind.True or JsonValueKind.False ? match.GetBoolean() : (bool?)null;
                var consistent = matched switch
                {
                    true => result == "NoError",
                    false => result is "AuthFailure" or "PermissionDenied",
                    _ => false
                };
                parsedOutcome = parsedOutcome with
                {
                    PiccAuthMatched = consistent && WasExecuted(item.Details, parsedOutcome) ? matched : null,
                    PiccAuthResult = result
                };
            }
            outcomes.Add(parsedOutcome);
        }

        var summary = segment.LastOrDefault(item => item.Stage == "TaskLoop.Summary");
        if (recognition && terminal?.Stage == "TaskLoop.Success" &&
            (summary == null || segment.Count(item => item.Stage == "TaskLoop.Summary") != 1 ||
            segment[^2] != summary || NonNegativeInt(summary.Details, "TotalTasks") != taskMap.Count ||
            NonNegativeInt(summary.Details, "Executed") != taskMap.Count ||
            summary.Details.TryGetProperty("TerminalStatus", out _) && Text(summary.Details, "TerminalStatus") != "Succeeded" ||
            summary.Details.TryGetProperty("Successful", out _) && NonNegativeInt(summary.Details, "Successful") != taskMap.Count ||
            new[] { "Failed", "Skipped", "Unknown", "UnhandledFailures", "InvalidSkips", "AcceptedFailures" }
                .Any(name => summary.Details.TryGetProperty(name, out _) && NonNegativeInt(summary.Details, name) != 0)))
            return Failure(selectedRunId, terminal, outcomes, "Die Inventur hat keine eindeutige erfolgreiche Laufzusammenfassung.");
        if (summary is not null)
        {
            var total = Int(summary.Details, "TotalTasks");
            var executed = Int(summary.Details, "Executed");
            if (total != taskMap.Count)
                return Failure(selectedRunId, terminal, outcomes, $"TaskLoop.Summary meldet {total?.ToString(CultureInfo.InvariantCulture) ?? "keine"} statt {taskMap.Count} erwarteter Tasks.");
            if (executed is int executedCount && executedCount != outcomes.Count)
                return Failure(selectedRunId, terminal, outcomes, $"TaskLoop.Summary meldet {executedCount} ausgeführte Tasks, aber {outcomes.Count} korrelierte Taskresultate.");
        }
        if (terminal is not null && outcomes.Count != taskMap.Count)
            return Failure(selectedRunId, terminal, outcomes, $"Terminaler Lauf enthält {outcomes.Count} statt {taskMap.Count} erwarteter Taskresultate.");

        var correlated = segment.Length > 0 && segment.All(item => item.RunId == selectedRunId);
        return new(Hash(selectedRunId), terminal?.Stage ?? "", outcomes.OrderBy(item => item.Position).ToArray(),
            correlated, correlated ? "" : "Task- und Terminalereignisse sind nicht auf eine RunId korreliert.");
    }

    private static RFiDGearStructuredRunEvidence Failure(string runId, ParsedEvent? terminal,
        IReadOnlyList<RFiDGearStructuredTaskOutcome> outcomes, string error)
        => new(Hash(runId), terminal?.Stage ?? "", outcomes, false, error);

    private static IEnumerable<ParsedEvent> ParseEvents(string? rawLog, bool checkDuplicates)
    {
        foreach (var line in (rawLog ?? "").Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var start = line.IndexOf('{');
            if (start < 0) continue;
            var parsed = TryParseEvent(line[start..], checkDuplicates);
            if (parsed is not null) yield return parsed;
        }
    }

    private static ParsedEvent? TryParseEvent(string json, bool checkDuplicates)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            var stage = Text(root, "Stage");
            if (stage is not ("Task.Outcome" or "TaskLoop.Summary" or "TaskLoop.Success" or "TaskLoop.Failure")) return null;
            var details = root.TryGetProperty("Details", out var nested) && nested.ValueKind == JsonValueKind.Object ? nested : root;
            return new(stage, Text(details, "RunId"), details.Clone(), checkDuplicates && InventoryListEvidence.HasDuplicateFields(root));
        }
        catch (JsonException) { return null; }
    }

    private static string Hash(string value)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("de.rfidgear.host.v1/run/" + value)));

    private static string Text(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return "";
        return value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : value.ToString();
    }

    private static int? Int(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value)) return null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)) return number;
        return int.TryParse(value.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out number) ? number : null;
    }

    private static bool WasExecuted(JsonElement details, RFiDGearStructuredTaskOutcome task) =>
        task is { Decision: "Executed", SkipReason: "", Outcome: "Successful", ErrorCode: "NoError" } &&
        Text(details, "TaskId") == task.Index && Text(details, "TaskType") == task.Type &&
        (!details.TryGetProperty("IsSuccessful", out var success) || success.ValueKind == JsonValueKind.True);

    private static int? NonNegativeInt(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number &&
        value.TryGetInt32(out int number) && number >= 0 ? number : null;

    private static bool TryApplicationIds(JsonElement io, out IReadOnlyList<string> ids)
    {
        ids = [];
        if (NonNegativeInt(io, "PICCApplicationCount") is not int count ||
            !io.TryGetProperty("PICCApplicationIds", out var array) || array.ValueKind != JsonValueKind.Array ||
            count != array.GetArrayLength()) return false;
        return InventoryListEvidence.TryAidList(array, out ids);
    }
}
