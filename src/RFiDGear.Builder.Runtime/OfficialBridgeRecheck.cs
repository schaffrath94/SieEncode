using System.Text.Json;
using static RFiDGear.Builder.Runtime.OfficialBridgeCheckRun;

namespace RFiDGear.Builder.Runtime;

/// <summary>
/// A single opportunity for an independent second read of the same approved archive.
/// An empty reader observation is required on a new connection to the same host.
/// </summary>
internal sealed class OfficialBridgeRecheck
{
    private readonly OfficialBridgeCheckRun first;
    private string? connection;
    private bool consumed;

    private OfficialBridgeRecheck(OfficialBridgeCheckRun first) => this.first = first;

    internal static OfficialBridgeRecheck Begin(OfficialBridgeCheckRun first, OfficialBridgeProtocol.Session host,
        string digest, JsonElement log)
    {
        if (OfficialBridgeReadback.EvaluateCard(first, host, digest, log) != BridgeCheckVerdict.Matched)
            throw Invalid();
        return new(first);
    }

    // Only the direct scanReader response is admissible here, never a cached getStatus snapshot.
    internal void ObserveRemoval(OfficialBridgeProtocol.Session host, string digest, JsonElement scan)
    {
        if (consumed) throw Invalid();
        consumed = true;
        OfficialBridgeProtocol.RejectDuplicates(scan);
        if (connection is not null || !Fresh(host, digest) || scan.ValueKind != JsonValueKind.Object ||
            scan.EnumerateObject().Count() != 1 || !scan.TryGetProperty("reader", out var reader) ||
            reader.ValueKind != JsonValueKind.Object ||
            !reader.TryGetProperty("state", out var state) || state.ValueKind != JsonValueKind.String || !state.ValueEquals("ready") ||
            !reader.TryGetProperty("hasCard", out var hasCard) || hasCard.ValueKind != JsonValueKind.False ||
            !reader.TryGetProperty("credentials", out var cards) || cards.ValueKind != JsonValueKind.Array ||
            cards.GetArrayLength() != 0) throw Invalid();
        connection = host.ConnectionId;
        consumed = false;
    }

    // The test client processes one response at a time. Any failed step consumes this attempt.
    internal OfficialBridgeCheckRun Prepare(OfficialBridgeProtocol.Session host, string digest,
        JsonElement loaded, JsonElement scan, JsonElement provider)
    {
        if (consumed) throw Invalid();
        consumed = true;
        if (connection is null || host.ConnectionId != connection || !Fresh(host, digest)) throw Invalid();
        var next = new OfficialBridgeCheckRun(host, first.Plan, digest, first.ProjectPath,
            first.CardUid, first.CardType, loaded, scan, provider);
        // A revision identifies project inputs in this host process, not an execution.
        // Reloading our immutable archive must yield the same revision and a fresh run.
        if (next.RequestId == first.RequestId || next.Revision != first.Revision) throw Invalid();
        next.Card!.Follow(first.Card!);
        return next;
    }

    private bool Fresh(OfficialBridgeProtocol.Session host, string digest) =>
        host.CardApproval && host.Status.ApprovalCapabilitiesObserved && host.Status.IdleStatusObserved &&
        host.Instance == first.Instance && !string.IsNullOrWhiteSpace(host.ConnectionId) &&
        host.ConnectionId != first.ConnectionId && digest == first.ArchiveSha256;
}
