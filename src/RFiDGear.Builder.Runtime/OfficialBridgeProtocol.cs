using System.Globalization;
using System.Text;
using System.Text.Json;

namespace RFiDGear.Builder.Runtime;

/// <summary>A bounded observation of protocol 1. No reader, project, card or key identifiers leave the probe.</summary>
public sealed record OfficialBridgeObservation(
    bool StartupComplete, bool UiResponsive, bool Stale, bool ReaderInitializing, bool Busy,
    IReadOnlyList<string> MissingCapabilities, IReadOnlyList<string> MissingApprovalCapabilities)
{
    public bool IdleStatusObserved => StartupComplete && UiResponsive && !Stale && !ReaderInitializing && !Busy;
    public bool RequiredCapabilitiesObserved => MissingCapabilities.Count == 0;
    public bool ApprovalCapabilitiesObserved => RequiredCapabilitiesObserved && MissingApprovalCapabilities.Count == 0;
    public bool ProductiveBridgeApproved => false;
    public bool ProductiveWritingApproved => false;
}

/// <summary>
/// Bounded handshake for protocol 1. The status probe subscribes to nothing. A separate
/// lab handshake accepts only the four events required for one approved presentation.
/// </summary>
internal static partial class OfficialBridgeProtocol
{
    private static readonly string[] Required =
    [
        "session", "status", "project.load", "project.revision", "execution.run",
        "execution.resultLookup", "execution.journal", "reader.scan", "keys.provider",
        "keys.context", "execution.verificationDetails"
    ];
    private static readonly string[] PerPresentation = ["autoMode", "events.autoMode", "autoMode.approval", "execution.resultLog"];
    private const int MessageLimit = 1024 * 1024;

    private static InvalidDataException Invalid() => new("Ungültige Antwort der RFiDGear-Bridge.");

    internal sealed record Session(string Instance, string ConnectionId, int MessageLimit, OfficialBridgeObservation Status,
        bool CardApproval = false);

    private static readonly string[] CardNotices = ["autoModeChanged", "cardPresented", "cardPresentationEnded", "autoRunCompleted"];

    internal static async Task<OfficialBridgeObservation> ObserveAsync(Stream pipe, CancellationToken token) =>
        (await OpenAsync(pipe, token).ConfigureAwait(false)).Status;

    internal static Task<Session> OpenAsync(Stream pipe, CancellationToken token) =>
        HandshakeAsync(pipe, [], token);

    internal static Task<Session> OpenCardLabAsync(Stream pipe, CancellationToken token) =>
        HandshakeAsync(pipe, CardNotices, token);

    // Only the explicit, newly launched installation check waits for startup. It
    // stays on this connection, subscribes to nothing and repeats only getStatus.
    internal static async Task<OfficialBridgeObservation> ObserveStartupAsync(Stream pipe, string version, CancellationToken token) =>
        (await HandshakeAsync(pipe, [], token, version).ConfigureAwait(false)).Status;

    private static async Task<Session> HandshakeAsync(Stream pipe, string[] events, CancellationToken token,
        string? launchedVersion = null, bool forScan = false)
    {
        try
        {
            await WriteAsync(pipe, JsonSerializer.SerializeToUtf8Bytes(new
            {
                jsonrpc = "2.0", id = 1, method = "hello",
                @params = new[] { new { clientName = "SieEncode", clientVersion = "1.0", protocolMajorMin = 1,
                    protocolMajorMax = 1, events } }
            }), token).ConfigureAwait(false);
            using var hello = await ReadAsync(pipe, MessageLimit, token).ConfigureAwait(false);
            var info = Result(hello, 1);
            var protocol = info.GetProperty("protocol");
            if (info.GetProperty("product").GetString() != "RFiDGear" || protocol.GetProperty("major").GetInt32() != 1 ||
                protocol.GetProperty("minor").GetInt32() < 0 || info.GetProperty("events").GetArrayLength() != events.Length ||
                !events.ToHashSet(StringComparer.Ordinal).SetEquals(info.GetProperty("events").EnumerateArray().Select(e => e.GetString() ?? "")))
                throw Invalid();
            if (launchedVersion is not null && Id(info, "appVersion") != launchedVersion) throw Invalid();
            var instance = Id(info, "instanceId");
            var connectionId = Id(info, "sessionId");
            int limit = Math.Min(MessageLimit, info.GetProperty("limits").GetProperty("maxMessageBytes").GetInt32());
            var capabilities = new HashSet<string>(StringComparer.Ordinal);
            foreach (var cap in info.GetProperty("capabilities").EnumerateArray())
            {
                if (capabilities.Count >= 128 || cap.GetString() is not { Length: > 0 and <= 128 } value ||
                    !capabilities.Add(value)) throw Invalid();
            }
            if (!capabilities.Contains("session") || !capabilities.Contains("status"))
                throw new InvalidDataException("Der Host bietet den benötigten Bridge-Status nicht an.");

            for (int id = 2; ; id++)
            {
                var request = JsonSerializer.SerializeToUtf8Bytes(new
                    { jsonrpc = "2.0", id, method = "getStatus", @params = new[] { new { } } });
                if (request.Length > limit) throw Invalid();
                await WriteAsync(pipe, request, token).ConfigureAwait(false);
                using var status = await ReadAsync(pipe, limit, token).ConfigureAwait(false);
                var state = Result(status, id);
                if (Id(state, "instanceId") != instance) throw Invalid();
                bool busy = state.GetProperty("isRunning").GetBoolean() || Present(state, "activeRun");
                if (Present(state, "autoMode"))
                {
                    var mode = state.GetProperty("autoMode");
                    busy |= mode.GetProperty("enabled").GetBoolean() || Present(mode, "pendingPresenceId");
                }
                else if (capabilities.Contains("autoMode")) throw Invalid();

                var observation = new OfficialBridgeObservation(state.GetProperty("startupComplete").GetBoolean(), state.GetProperty("uiResponsive").GetBoolean(),
                    state.GetProperty("stale").GetBoolean(), state.GetProperty("readerInitializing").GetBoolean(), busy,
                    Required.Where(c => !capabilities.Contains(c)).ToArray(),
                    PerPresentation.Where(c => !capabilities.Contains(c)).ToArray());
                if (events.Length != 0 && !observation.ApprovalCapabilitiesObserved) throw Invalid();
                if (launchedVersion is null) return new(instance, connectionId, limit, observation, events.Length != 0);
                if (busy || !observation.ApprovalCapabilitiesObserved || state.GetProperty("lastResultSeq").GetInt64() != 0)
                    throw Invalid();
                var project = state.GetProperty("project");
                var reader = state.GetProperty("reader");
                if (project.GetProperty("loaded").GetBoolean() || project.GetProperty("taskCount").GetInt32() != 0 ||
                    Present(project, "path") || Present(project, "revision")) throw Invalid();
                if (!forScan && (reader.GetProperty("hasCard").GetBoolean() ||
                    reader.GetProperty("credentials").GetArrayLength() != 0)) throw Invalid();
                if (observation.IdleStatusObserved)
                {
                    if (!forScan && reader.GetProperty("state").GetString() != "noReader") throw Invalid();
                    return new(instance, connectionId, limit, observation);
                }
                if (id >= 61) throw new TimeoutException();
                await Task.Delay(TimeSpan.FromMilliseconds(500), token).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            // Parser errors can contain private values. Do not retain the failing response.
            throw Invalid();
        }
    }

    private static string Id(JsonElement element, string property)
    {
        string? value = element.GetProperty(property).GetString();
        return !string.IsNullOrWhiteSpace(value) && value.Length <= 256 ? value : throw Invalid();
    }

    private static bool Present(JsonElement value, string name) =>
        value.TryGetProperty(name, out var item) && item.ValueKind != JsonValueKind.Null;

    internal static JsonElement Result(JsonDocument message, int expected)
    {
        var rpc = message.RootElement;
        RejectDuplicates(rpc);
        if (rpc.GetProperty("jsonrpc").GetString() != "2.0" || rpc.GetProperty("id").GetInt32() != expected ||
            rpc.TryGetProperty("error", out _) || rpc.TryGetProperty("method", out _)) throw Invalid();
        return rpc.GetProperty("result");
    }

    internal static void RejectDuplicates(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var pair in element.EnumerateObject())
            {
                if (!names.Add(pair.Name)) throw Invalid();
                RejectDuplicates(pair.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var item in element.EnumerateArray()) RejectDuplicates(item);
    }

    internal static async Task WriteAsync(Stream pipe, byte[] request, CancellationToken token)
    {
        var header = Encoding.ASCII.GetBytes(FormattableString.Invariant($"Content-Length: {request.Length}\r\n\r\n"));
        await pipe.WriteAsync(header, token).ConfigureAwait(false);
        await pipe.WriteAsync(request, token).ConfigureAwait(false);
        await pipe.FlushAsync(token).ConfigureAwait(false);
    }

    internal static async Task<JsonDocument> ReadAsync(Stream pipe, int limit, CancellationToken token)
    {
        // Read only the header, never consume a byte from a later response.
        var header = new byte[2048];
        int length = 0;
        while (true)
        {
            if (length == header.Length) throw Invalid();
            await pipe.ReadExactlyAsync(header.AsMemory(length, 1), token).ConfigureAwait(false);
            length++;
            if (length >= 4 && header.AsSpan(length - 4, 4).SequenceEqual("\r\n\r\n"u8)) break;
        }
        int count = 0;
        foreach (var line in Encoding.ASCII.GetString(header, 0, length - 4).Split("\r\n"))
        {
            int colon = line.IndexOf(':');
            if (colon <= 0 || line.Any(char.IsControl)) throw Invalid();
            if (line[..colon].Equals("Content-Type", StringComparison.OrdinalIgnoreCase)) continue;
            if (!line[..colon].Equals("Content-Length", StringComparison.OrdinalIgnoreCase) || count != 0 ||
                !int.TryParse(line.AsSpan(colon + 1).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out count) ||
                count <= 0 || count > limit) throw Invalid();
        }
        if (count == 0) throw Invalid();
        var body = new byte[count];
        await pipe.ReadExactlyAsync(body, token).ConfigureAwait(false);
        return JsonDocument.Parse(body, new JsonDocumentOptions { MaxDepth = 16 });
    }
}
