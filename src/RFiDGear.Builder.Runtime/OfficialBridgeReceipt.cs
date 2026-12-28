using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RFiDGear.Builder.Runtime;

// A receipt permits a status inquiry only. Even a correlated result here cannot
// establish success, authorize another attempt or recover a key-provider session.
internal enum BridgeLookupState
{
    Unconfirmed, Unknown, Running, InterruptedByRestart, CompletedWithoutResult, ResultPresent
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record OfficialBridgeReceipt(
    string RequestId, string InstanceDigest, string RevisionDigest, string ArchiveSha256, int TaskCount,
    [property: JsonRequired] bool CardApproval)
{
    internal static OfficialBridgeReceipt Capture(OfficialBridgeCheckRun job) =>
        new(job.RequestId, Digest(job.Instance), Digest(job.Revision), job.ArchiveSha256, job.TaskCount, job.Card is not null);

    internal static OfficialBridgeReceipt Capture(OfficialBridgeTaskRun job) =>
        new(job.RequestId, Digest(job.Instance), Digest(job.Revision), job.ArchiveSha256, OfficialBridgeTaskRun.TaskCount, false);

    // Keep host-supplied strings out of the local record. Digests do not authenticate the record.
    private static string Digest(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static bool ValidDigest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    private bool Valid => Guid.TryParseExact(RequestId, "N", out var id) && id != Guid.Empty && RequestId == id.ToString("N") &&
        ValidDigest(InstanceDigest) && ValidDigest(RevisionDigest) && ValidDigest(ArchiveSha256) && TaskCount >= 2;

    internal static OfficialBridgeReceipt Parse(ReadOnlyMemory<byte> data)
    {
        if (data.Length is 0 or > 4096) throw OfficialBridgeCheckRun.Invalid();
        try
        {
            using var document = JsonDocument.Parse(data, new JsonDocumentOptions { MaxDepth = 2 });
            OfficialBridgeProtocol.RejectDuplicates(document.RootElement);
            var saved = document.RootElement.Deserialize<OfficialBridgeReceipt>();
            return saved is { Valid: true } ? saved : throw OfficialBridgeCheckRun.Invalid();
        }
        catch (JsonException) { throw OfficialBridgeCheckRun.Invalid(); }
    }

    internal bool SameHost(OfficialBridgeProtocol.Session host) =>
        !string.IsNullOrWhiteSpace(host.Instance) && Digest(host.Instance) == InstanceDigest;

    // Only the correlated getRunResult response is accepted, never an unsolicited event.
    internal BridgeLookupState Observe(OfficialBridgeProtocol.Session host, JsonElement lookup)
    {
        if (!Valid || CardApproval || host.CardApproval || !host.Status.RequiredCapabilitiesObserved ||
            string.IsNullOrWhiteSpace(host.Instance) || string.IsNullOrWhiteSpace(host.ConnectionId))
            return BridgeLookupState.Unconfirmed;
        try
        {
            OfficialBridgeProtocol.RejectDuplicates(lookup);
            var state = lookup.GetProperty("state").GetString();
            bool original = SameHost(host);
            if (!lookup.TryGetProperty("result", out var result) || result.ValueKind == JsonValueKind.Null)
                return state switch
                {
                    "unknown" => BridgeLookupState.Unknown,
                    "running" when original => BridgeLookupState.Running,
                    "interruptedByRestart" when !original => BridgeLookupState.InterruptedByRestart,
                    "completed" => BridgeLookupState.CompletedWithoutResult,
                    _ => BridgeLookupState.Unconfirmed
                };

            if (state != "completed" || !original || result.GetProperty("source").GetString() != "bridge" ||
                result.GetProperty("requestId").GetString() != RequestId ||
                Digest(OfficialBridgeCheckRun.RequiredId(result, "projectRevision")) != RevisionDigest ||
                result.TryGetProperty("presenceId", out var presence) && presence.ValueKind != JsonValueKind.Null ||
                result.GetProperty("resultSeq").GetInt64() <= 0 ||
                result.GetProperty("totalTasks").GetInt32() != TaskCount ||
                result.GetProperty("taskOutcomes").GetArrayLength() != TaskCount)
                return BridgeLookupState.Unconfirmed;
            _ = OfficialBridgeCheckRun.RequiredId(result, "runId");
            return BridgeLookupState.ResultPresent;
        }
        catch (Exception ex) when (ex is KeyNotFoundException or FormatException or InvalidOperationException or InvalidDataException)
        {
            return BridgeLookupState.Unconfirmed;
        }
    }
}
