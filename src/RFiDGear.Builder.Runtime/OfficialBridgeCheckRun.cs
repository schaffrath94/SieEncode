using System.Globalization;
using System.Text.Json;
using RFiDGear.Builder.RfPrj;

namespace RFiDGear.Builder.Runtime;

/// <summary>
/// Correlates one read-only check on one connection. Contains no keys and never
/// grants access to the Studio vault. Only the isolated software lab consumes it.
/// </summary>
internal sealed class OfficialBridgeCheckRun
{
    internal string RequestId { get; } = Guid.NewGuid().ToString("N");
    internal string Instance { get; }
    internal string ConnectionId { get; }
    internal string Revision { get; }
    internal string ArchiveSha256 { get; }
    internal string CardUid { get; }
    internal int CardType { get; }
    internal string ProjectPath { get; }
    internal OfficialBridgeCheckPlan Plan { get; }
    private string? singleRunId;
    internal string? RunId => Card?.RunId ?? singleRunId;
    internal OfficialBridgeCardApproval? Card { get; }
    internal IReadOnlyList<OfficialBridgeCheck> Checks { get; }
    internal int TaskCount { get; }
    internal int ConfirmedRequests { get; private set; }
    private bool closed;
    private bool evaluated;
    internal bool RequestsClosed => closed;

    internal OfficialBridgeCheckRun(OfficialBridgeProtocol.Session host, OfficialBridgeCheckPlan plan,
        string archiveSha256, string path, string uid, int typeCode, JsonElement loaded, JsonElement scan, JsonElement provider)
    {
        if (!plan.RequiresUid || plan.Checks.Count == 0 || !plan.MatchesGeneratedProject(plan.Project)) throw Invalid();
        Revision = ValidateContext(host, plan.TaskCount, archiveSha256, path, uid, typeCode, loaded, scan, provider);
        Instance = host.Instance;
        ConnectionId = host.ConnectionId;
        ArchiveSha256 = archiveSha256;
        CardUid = uid;
        CardType = typeCode;
        ProjectPath = path;
        Plan = plan;
        TaskCount = plan.TaskCount;
        Checks = Array.AsReadOnly(plan.Checks.ToArray());
        if (host.CardApproval)
        {
            if (!host.Status.ApprovalCapabilitiesObserved) throw Invalid();
            Card = new OfficialBridgeCardApproval(this, path, typeCode);
        }
    }

    internal static string ValidateContext(OfficialBridgeProtocol.Session host, int taskCount, string archiveSha256,
        string path, string uid, int typeCode, JsonElement loaded, JsonElement scan, JsonElement provider)
    {
        if (!host.Status.IdleStatusObserved || !host.Status.RequiredCapabilitiesObserved ||
            string.IsNullOrWhiteSpace(host.Instance) || string.IsNullOrWhiteSpace(host.ConnectionId) ||
            archiveSha256.Length != 64 || !archiveSha256.All(Uri.IsHexDigit) ||
            !Path.IsPathFullyQualified(path) || taskCount < 2)
            throw Invalid();

        OfficialBridgeProtocol.RejectDuplicates(loaded);
        OfficialBridgeProtocol.RejectDuplicates(provider);
        if (!string.Equals(loaded.GetProperty("path").GetString(), path, StringComparison.OrdinalIgnoreCase) ||
            loaded.GetProperty("taskCount").GetInt32() != taskCount ||
            provider.GetProperty("providerId").GetString() != OfficialBridgeCheckPlan.Provider ||
            !provider.GetProperty("ownRunsOnly").GetBoolean())
            throw Invalid();

        var observed = OfficialBridgeProtocol.ParseReaderScan(scan);
        if (observed.State != OfficialReaderState.OneCard || observed.TypeCode != typeCode ||
            !IdentifiedDesfire(typeCode) ||
            scan.GetProperty("reader").GetProperty("credentials")[0].GetProperty("uid").GetString() != uid)
            throw Invalid();

        return RequiredId(loaded, "revision");
    }

    // RFiDGear 2.3.0 CARD_TYPE. A diagnostic may display any type. For
    // DESFire jobs reject generic, reserved and other families even if both
    // sides repeat the same code. A known type is not a hardware approval.
    private static bool IdentifiedDesfire(int code) => code is
        0x5000 or 0x5100 or 0x5200 or 0x5300 or 0x5400 or
        0x6000 or 0x6100 or 0x6200 or 0x6300 or 0x6400 or 0x6500 or
        0x7000 or 0x7100 or 0x7200 or 0x7300 or 0x7400 or 0x7500;

    internal static string ConfirmSingleStart(JsonElement answer, string requestId)
    {
        OfficialBridgeProtocol.RejectDuplicates(answer);
        if (answer.GetProperty("requestId").GetString() != requestId ||
            answer.GetProperty("state").GetString() != "running" || answer.GetProperty("duplicate").GetBoolean())
            throw Invalid();
        return RequiredId(answer, "runId");
    }

    internal void ConfirmStart(JsonElement answer)
    {
        // A missing or ambiguous acknowledgement never opens a key callback.
        if (closed || Card is not null || RunId is not null) { closed = true; throw Invalid(); }
        closed = true;
        singleRunId = ConfirmSingleStart(answer, RequestId);
        closed = false;
    }

    // One callback in plan order per task. A rejection locks this attempt.
    internal bool TryConfirmRequest(OfficialBridgeProtocol.Session host, string archiveSha256, JsonElement request,
        Func<OfficialBridgeCheck, bool> authorize)
    {
        if (closed) return false;
        bool permitted = Card is null || Card.CanSupply;
        closed = true;
        if (!permitted || RunId is null || !Matches(host, archiveSha256) || ConfirmedRequests >= Checks.Count)
            return false;
        try
        {
            OfficialBridgeProtocol.RejectDuplicates(request);
            var expected = Checks[ConfirmedRequests];
            string? algorithm = expected.Algorithm switch
            {
                "DF_KEY_AES" => "aes128", "DF_KEY_DES" => "des", "DF_KEY_3K3DES" => "tripleDes3K", _ => null
            };
            bool sourceMatches = Card is null
                ? request.GetProperty("source").GetString() == "bridge" &&
                  request.GetProperty("requestId").GetString() == RequestId &&
                  request.GetProperty("projectRevision").GetString() == Revision
                : request.GetProperty("source").GetString() == "autoMode" &&
                  !Present(request, "requestId") && !Present(request, "projectRevision");
            if (algorithm is null || !sourceMatches || Present(request, "presenceId") || request.GetProperty("runId").GetString() != RunId ||
                request.GetProperty("cardUid").GetString() != CardUid || request.GetProperty("interactive").GetBoolean() ||
                request.GetProperty("taskIndex").GetString() != expected.TaskIndex.ToString(CultureInfo.InvariantCulture) ||
                request.GetProperty("applicationId").GetInt32() != Convert.ToInt32(expected.ApplicationId, 16) ||
                request.GetProperty("keyNumber").GetInt32() != OfficialBridgeCheckPlan.KeyNumber ||
                request.GetProperty("slotId").GetString() != OfficialBridgeCheckPlan.Slot ||
                request.GetProperty("reference").GetString() != expected.Reference ||
                request.GetProperty("usage").GetString() != "authenticate" ||
                request.GetProperty("algorithm").GetString() != algorithm)
                return false;
            if (!authorize(expected)) return false;
            ConfirmedRequests++;
            closed = false;
            return true;
        }
        catch (Exception ex) when (ex is KeyNotFoundException or FormatException or InvalidOperationException or InvalidDataException)
        {
            return false;
        }
    }

    internal bool Matches(OfficialBridgeProtocol.Session host, string digest) =>
        host.Instance == Instance && host.ConnectionId == ConnectionId && ArchiveSha256 == digest &&
        host.CardApproval == (Card is not null) && Plan.MatchesGeneratedProject(Plan.Project);

    private static bool Present(JsonElement value, string name) =>
        value.TryGetProperty(name, out var item) && item.ValueKind != JsonValueKind.Null;

    // Even a rejected result (including a negative diagnosis) consumes this attempt.
    internal bool TryTakeResult(out bool complete)
    {
        complete = CloseRequests();
        if (evaluated) return false;
        evaluated = true;
        return RunId is not null && Plan.MatchesGeneratedProject(Plan.Project);
    }

    internal bool CloseRequests()
    {
        bool complete = !closed && RunId is not null && ConfirmedRequests == Checks.Count;
        closed = true;
        return complete;
    }

    internal static string RequiredId(JsonElement obj, string name)
    {
        var value = obj.GetProperty(name).GetString();
        return !string.IsNullOrWhiteSpace(value) && value.Length <= 256 ? value : throw Invalid();
    }

    internal static InvalidDataException Invalid() => new("Prüfauftrag konnte nicht eindeutig zugeordnet werden.");
}
