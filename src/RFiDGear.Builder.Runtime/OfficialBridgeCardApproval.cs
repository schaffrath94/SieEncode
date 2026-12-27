using System.Text.Json;
using static RFiDGear.Builder.Runtime.OfficialBridgeCheckRun;

namespace RFiDGear.Builder.Runtime;

/// <summary>One read-only presentation on a single ordered connection. No access to vaults or transport.</summary>
internal sealed class OfficialBridgeCardApproval(OfficialBridgeCheckRun run, string projectPath, int typeCode)
{
    internal const int TimeoutMs = 15000;
    internal string? PresenceId { get; private set; }
    internal string? RunId { get; private set; }
    internal string? EndReason { get; private set; }
    internal bool DecisionSent { get; private set; }
    internal bool AdmissionConfirmed => !blocked && accepted && RunId is not null && !Completed;
    internal bool CanSupply => AdmissionConfirmed && !run.RequestsClosed;
    internal bool Completed => completion.ValueKind != JsonValueKind.Undefined;
    internal bool Aborted { get; private set; }
    private bool blocked, started, enabled, accepted;
    private long sequence, baseline;
    private DateTimeOffset presented, expires;
    private JsonElement completion;
    private OfficialBridgeCardApproval? prior;

    internal void Follow(OfficialBridgeCardApproval first) => Apply(() =>
    {
        if (prior is not null || started || enabled || !first.Completed || first.Aborted ||
            first.PresenceId is null || first.RunId is null) throw Invalid();
        prior = first;
    });

    // Notifications can precede their associated RPC replies. Both are mandatory.
    internal void ConfirmStart(JsonElement answer) => Apply(() =>
    {
        OfficialBridgeProtocol.RejectDuplicates(answer);
        if (started || !Yes(answer, "enabled") || Yes(answer, "alreadyEnabled") ||
            !Yes(answer, "stopOnDisconnect") || !Yes(answer, "requireApproval") ||
            answer.GetProperty("approvalTimeoutMs").GetInt32() != TimeoutMs) throw Invalid();
        started = true;
    });

    internal void Observe(JsonElement envelope) => Apply(() =>
    {
        OfficialBridgeProtocol.RejectDuplicates(envelope);
        if (Aborted || EndReason is not (null or "approved") ||
            Text(envelope, "jsonrpc") != "2.0" || envelope.TryGetProperty("id", out _) ||
            envelope.TryGetProperty("error", out _) || envelope.TryGetProperty("result", out _)) throw Invalid();
        var args = envelope.GetProperty("params");
        if (args.GetArrayLength() != 1) throw Invalid();
        var item = args[0];
        if (Text(item, "sessionId") != run.ConnectionId || item.GetProperty("seq").GetInt64() != ++sequence)
            throw Invalid();

        // A failed execution first reports its result, then stops the mode.
        // Such a stop can overtake listRunResults. It must never confirm success.
        if (Completed)
        {
            if (Text(envelope, "method") != "autoModeChanged" || Yes(item, "enabled") || Present(item, "startedBy") ||
                Text(item, "lastStopReason") is not ("runAborted" or "runTimedOut") ||
                item.GetProperty("lastResultSeq").GetInt64() != baseline + 1) throw Invalid();
            Aborted = true;
            return;
        }
        switch (Text(envelope, "method"))
        {
            case "autoModeChanged":
                if (enabled || !Yes(item, "enabled") || Text(item, "startedBy") != "bridge") throw Invalid();
                baseline = item.GetProperty("lastResultSeq").GetInt64();
                if (baseline < 0 || baseline == long.MaxValue ||
                    (prior is not null && baseline != prior.AfterResultSeq + 1)) throw Invalid();
                enabled = true;
                break;
            case "cardPresented":
                if (!enabled || PresenceId is not null || Text(item, "projectRevision") != run.Revision ||
                    Text(item, "uid") != run.CardUid) throw Invalid();
                presented = item.GetProperty("at").GetDateTimeOffset();
                expires = item.GetProperty("expiresAt").GetDateTimeOffset();
                if (expires <= presented || expires - presented > TimeSpan.FromMilliseconds(TimeoutMs)) throw Invalid();
                PresenceId = RequiredId(item, "presenceId");
                if (PresenceId == prior?.PresenceId) throw Invalid();
                break;
            case "cardPresentationEnded":
                if (PresenceId is null || EndReason is not null || Text(item, "presenceId") != PresenceId) throw Invalid();
                EndReason = RequiredId(item, "reason");
                if (EndReason == "approved")
                {
                    if (!DecisionSent) throw Invalid();
                    RunId = RequiredId(item, "runId");
                    if (RunId == prior?.RunId) throw Invalid();
                }
                else if (EndReason is not ("cardChanged" or "projectChanged" or "declined" or "expired" or "stopped" or "clientLost" or "notAdmitted")
                    || Present(item, "runId")) throw Invalid();
                break;
            case "autoRunCompleted":
                if (RunId is null || !MatchesResult(item.GetProperty("result"))) throw Invalid();
                completion = item.GetProperty("result").Clone();
                break;
            default: throw Invalid();
        }
    });

    // Re-read the host status after the presentation, and check local authority
    // and time immediately before handing the approval to the transport.
    internal void Authorize(OfficialBridgeProtocol.Session host, string digest, JsonElement status,
        Func<bool> authorize, TimeProvider clock) => Apply(() =>
    {
        OfficialBridgeProtocol.RejectDuplicates(status);
        if (run.RequestsClosed || !run.Matches(host, digest) || !started || !enabled || DecisionSent || PresenceId is null ||
            EndReason is not null || Text(status, "instanceId") != run.Instance ||
            !Yes(status, "startupComplete") || !Yes(status, "uiResponsive") || Yes(status, "readerInitializing") ||
            Yes(status, "stale") || Yes(status, "isRunning") || Present(status, "activeRun") ||
            status.GetProperty("lastResultSeq").GetInt64() != baseline) throw Invalid();
        var mode = status.GetProperty("autoMode");
        var project = status.GetProperty("project");
        var reader = status.GetProperty("reader");
        var cards = reader.GetProperty("credentials");
        if (!Yes(mode, "enabled") || !Yes(mode, "stopOnDisconnect") || !Yes(mode, "requireApproval") ||
            Text(mode, "startedBy") != "bridge" || Text(mode, "pendingPresenceId") != PresenceId ||
            !Yes(project, "loaded") || Text(project, "revision") != run.Revision ||
            !string.Equals(Text(project, "path"), projectPath, StringComparison.OrdinalIgnoreCase) ||
            project.GetProperty("taskCount").GetInt32() != run.TaskCount ||
            !Yes(reader, "hasCard") || Text(reader, "state") != "ready" || cards.GetArrayLength() != 1 ||
            !Yes(cards[0], "isPrimary") || cards[0].GetProperty("typeCode").GetInt32() != typeCode ||
            Text(cards[0], "uid") != run.CardUid) throw Invalid();
        if (!InTime(clock) || !authorize() || !InTime(clock)) throw Invalid();
        DecisionSent = true;
    });

    private bool InTime(TimeProvider clock)
    {
        var now = clock.GetUtcNow();
        return presented <= now && now < expires;
    }

    internal void ConfirmDecision(JsonElement reply) => Apply(() =>
    {
        OfficialBridgeProtocol.RejectDuplicates(reply);
        if (!DecisionSent || accepted || Text(reply, "presenceId") != PresenceId) throw Invalid();
        accepted = true;
    });

    internal long AfterResultSeq => baseline;

    private bool MatchesResult(JsonElement result) =>
        Text(result, "source") == "autoMode" && !Present(result, "requestId") &&
        Text(result, "presenceId") == PresenceId && Text(result, "runId") == RunId &&
        Text(result, "projectRevision") == run.Revision && result.GetProperty("resultSeq").GetInt64() == baseline + 1;

    // A result without its original event or with a gap never establishes success.
    internal JsonElement TakeResult(OfficialBridgeProtocol.Session host, string digest, JsonElement log)
    {
        if (blocked) throw Invalid();
        blocked = true;
        OfficialBridgeProtocol.RejectDuplicates(log);
        if (!run.Matches(host, digest) || !accepted || !Completed || Text(log, "instanceId") != run.Instance ||
            Yes(log, "gap") || log.GetProperty("lastResultSeq").GetInt64() != baseline + 1) throw Invalid();
        var results = log.GetProperty("results");
        if (results.GetArrayLength() != 1 || results[0].GetRawText() != completion.GetRawText()) throw Invalid();
        return completion;
    }

    private void Apply(Action step)
    {
        if (blocked) throw Invalid();
        blocked = true;
        try { step(); }
        catch (Exception ex) when (ex is KeyNotFoundException or FormatException or InvalidOperationException or JsonException)
        { throw Invalid(); }
        blocked = false;
    }

    private static bool Yes(JsonElement obj, string name) => obj.GetProperty(name).GetBoolean();
    private static string? Text(JsonElement obj, string name) => obj.GetProperty(name).GetString();
    private static bool Present(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var item) && item.ValueKind != JsonValueKind.Null;
}
