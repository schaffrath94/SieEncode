using System.Globalization;
using System.Text.Json;
using RFiDGear.Builder.RfPrj;
using static RFiDGear.Builder.Runtime.OfficialBridgeCheckRun;

namespace RFiDGear.Builder.Runtime;

internal enum BridgeTaskEvidence { Unconfirmed, Completed, ApplicationCheckNegative, ReadbackDifferent }

// Correlation only. The isolated integration lab supplies one generated, secret-free
// task behind CheckUID per start. No transport, vault, write permit or retry here.
// Even a completed command does not establish card contents or a complete inventory.
internal sealed class OfficialBridgeTaskRun
{
    internal const int TaskCount = 2;
    internal string RequestId { get; } = Guid.NewGuid().ToString("N");
    internal string Instance { get; }
    internal string Revision { get; }
    internal string ArchiveSha256 { get; }
    internal string? RunId { get; private set; }
    internal int ConfirmedRequests { get; private set; }
    internal long ResultSequence { get; private set; }
    private readonly string connection;
    private readonly string uid;
    private readonly OfficialTaskBinding[] bindings;
    private readonly OfficialBridgeReadFile? output;
    private bool closed;

    internal OfficialBridgeTaskRun(OfficialBridgeProtocol.Session host, IReadOnlyList<OfficialTaskBinding> expected,
        string archiveSha256, string path, string cardUid, int typeCode, JsonElement loaded, JsonElement scan, JsonElement provider,
        OfficialBridgeReadFile? readFile = null)
    {
        if (host.CardApproval || expected.Count is < 1 or > 3) throw Invalid();
        bindings = expected.ToArray();
        var first = bindings[0];
        if (first.TaskIndex <= OfficialBridgeCheckPlan.UidTaskIndex ||
            first.TaskType is not ("AppExistCheck" or "CreateApplication" or "CreateFile" or "ChangeFileSettings" or
                "WriteData" or "ReadData" or "ApplicationKeyChangeover" or "ApplicationKeySettingsChangeover" or
                "PICCMasterKeyChangeover" or "PICCMasterKeySettingsChangeover") ||
            bindings.Any(b => b.TaskIndex != first.TaskIndex || b.TaskType != first.TaskType || b.Artifact != first.Artifact ||
                string.IsNullOrWhiteSpace(b.Artifact) || string.IsNullOrWhiteSpace(b.Reference) || string.IsNullOrWhiteSpace(b.Slot)) ||
            bindings.Select(b => b.Reference).Distinct(StringComparer.Ordinal).Count() != bindings.Length ||
            bindings.Select(b => b.Slot).Distinct(StringComparer.Ordinal).Count() != bindings.Length)
            throw Invalid();

        Revision = ValidateContext(host, TaskCount, archiveSha256, path, cardUid, typeCode, loaded, scan, provider);
        output = readFile;
        if ((first.TaskType == "ReadData") != (output is not null) ||
            output is not null && (bindings.Length != 1 || !output.Claim(first, RequestId))) throw Invalid();
        Instance = host.Instance;
        connection = host.ConnectionId;
        uid = cardUid;
        ArchiveSha256 = archiveSha256;
    }

    internal void ConfirmStart(JsonElement answer)
    {
        if (closed || RunId is not null) { closed = true; throw Invalid(); }
        closed = true;
        RunId = ConfirmSingleStart(answer, RequestId);
        closed = false;
    }

    private static bool Present(JsonElement value, string name) =>
        value.TryGetProperty(name, out var item) && item.ValueKind != JsonValueKind.Null;

    private bool Matches(OfficialBridgeProtocol.Session host, string digest) =>
        !host.CardApproval && host.Status.RequiredCapabilitiesObserved && host.Instance == Instance &&
        host.ConnectionId == connection && digest == ArchiveSha256;

    // As with the read-only plan, one refused, repeated or unexpected request ends the attempt.
    internal bool TryConfirmRequest(OfficialBridgeProtocol.Session host, string digest, JsonElement request,
        Func<OfficialTaskBinding, bool> authorize)
    {
        if (closed) return false;
        closed = true;
        if (RunId is null || !Matches(host, digest) || ConfirmedRequests >= bindings.Length) return false;
        try
        {
            OfficialBridgeProtocol.RejectDuplicates(request);
            string? Text(string name) => request.GetProperty(name).GetString();
            var binding = bindings[ConfirmedRequests];
            if (Text("source") != "bridge" || Present(request, "presenceId") || Text("requestId") != RequestId ||
                Text("runId") != RunId || Text("projectRevision") != Revision || Text("cardUid") != uid ||
                !binding.MatchesRequest(binding.Artifact, Text("taskIndex"), Text("slotId"), Text("reference"),
                    Text("algorithm"), Text("usage"), request.GetProperty("applicationId").GetInt64(),
                    request.GetProperty("keyNumber").GetInt32(), request.GetProperty("interactive").GetBoolean()) ||
                output?.BeforeReply(RequestId) == false || !authorize(binding) || output?.BeforeReply(RequestId) == false)
                return false;
            ConfirmedRequests++;
            closed = false;
            return true;
        }
        catch (Exception ex) when (ex is KeyNotFoundException or FormatException or InvalidOperationException or InvalidDataException)
        {
            return false;
        }
    }

    internal BridgeTaskEvidence TakeResult(OfficialBridgeProtocol.Session host, string digest, JsonElement lookup,
        long previousSequence)
    {
        if (closed) return BridgeTaskEvidence.Unconfirmed;
        closed = true;
        if (RunId is null || ConfirmedRequests != bindings.Length || !Matches(host, digest) || previousSequence < 0 ||
            OfficialBridgeReceipt.Capture(this).Observe(host, lookup) != BridgeLookupState.ResultPresent)
            return BridgeTaskEvidence.Unconfirmed;
        try
        {
            var result = lookup.GetProperty("result");
            var sequence = result.GetProperty("resultSeq").GetInt64();
            if (result.GetProperty("runId").GetString() != RunId || result.GetProperty("cardUid").GetString() != uid ||
                result.GetProperty("failureReason").GetString() != "none" || sequence <= previousSequence ||
                Present(result, "inventoryDetails")) return BridgeTaskEvidence.Unconfirmed;

            var tasks = result.GetProperty("taskOutcomes");
            var gate = tasks[0];
            var operation = tasks[1];
            if (!IsTask(gate, 0, OfficialBridgeCheckPlan.UidTaskIndex, "GenericChipTaskViewModel") ||
                !gate.GetProperty("isSuccess").GetBoolean() || gate.GetProperty("normalizedErrorCode").GetString() != "NoError" ||
                !IsTask(operation, 1, bindings[0].TaskIndex, "MifareDesfireSetupViewModel")) return BridgeTaskEvidence.Unconfirmed;

            var outcome = (result.GetProperty("status").GetString(), result.GetProperty("failedTasks").GetInt32(),
                operation.GetProperty("isSuccess").GetBoolean(), operation.GetProperty("normalizedErrorCode").GetString()) switch
            {
                ("success", 0, true, "NoError") => BridgeTaskEvidence.Completed,
                ("completedWithIntentionalFailures", 1, false, "IsNotTrue") when bindings[0].TaskType == "AppExistCheck" =>
                    BridgeTaskEvidence.ApplicationCheckNegative,
                _ => BridgeTaskEvidence.Unconfirmed
            };
            if (outcome == BridgeTaskEvidence.Completed && output is not null)
                outcome = output.Compare(RequestId) switch
                {
                    CodingRunEvaluator.ReadbackState.Matched => BridgeTaskEvidence.Completed,
                    CodingRunEvaluator.ReadbackState.Different => BridgeTaskEvidence.ReadbackDifferent,
                    _ => BridgeTaskEvidence.Unconfirmed
                };
            if (outcome != BridgeTaskEvidence.Unconfirmed) ResultSequence = sequence;
            return outcome;
        }
        catch (Exception ex) when (ex is KeyNotFoundException or FormatException or InvalidOperationException or InvalidDataException)
        {
            return BridgeTaskEvidence.Unconfirmed;
        }
    }

    private static bool IsTask(JsonElement task, int position, int index, string type) =>
        task.GetProperty("position").GetInt32() == position &&
        task.GetProperty("projectTaskIndex").GetString() == index.ToString(CultureInfo.InvariantCulture) &&
        task.GetProperty("taskTypeName").GetString() == type &&
        !Present(task, "skipReason") && !Present(task, "verificationDetails") && !Present(task, "inventoryDetails");
}
