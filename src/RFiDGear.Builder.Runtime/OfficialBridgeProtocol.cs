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
/// Read-only subset of the header-delimited RFiDGear v1 protocol. Studio targets .NET 8
/// and never loads the external host or its .NET 10 assemblies. No general method invoker,
/// callbacks, subscriptions, retries or authorization decisions.
/// </summary>
internal static class OfficialBridgeProtocol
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

    internal sealed record Session(string Instance, string ConnectionId, int MessageLimit, OfficialBridgeObservation Status);

    internal static async Task<OfficialBridgeObservation> ObserveAsync(Stream pipe, CancellationToken token) =>
        (await OpenAsync(pipe, token).ConfigureAwait(false)).Status;

    internal static async Task<Session> OpenAsync(Stream pipe, CancellationToken token)
    {
        try
        {
            await WriteAsync(pipe, JsonSerializer.SerializeToUtf8Bytes(new
            {
                jsonrpc = "2.0", id = 1, method = "hello",
                @params = new[] { new { clientName = "SieEncode", clientVersion = "1.0", protocolMajorMin = 1,
                    protocolMajorMax = 1, events = Array.Empty<string>() } }
            }), token).ConfigureAwait(false);
            using var hello = await ReadAsync(pipe, MessageLimit, token).ConfigureAwait(false);
            var info = Result(hello, 1);
            var protocol = info.GetProperty("protocol");
            if (info.GetProperty("product").GetString() != "RFiDGear" || protocol.GetProperty("major").GetInt32() != 1 ||
                protocol.GetProperty("minor").GetInt32() < 0 || info.GetProperty("events").GetArrayLength() != 0)
                throw Invalid();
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

            var request = JsonSerializer.SerializeToUtf8Bytes(new
                { jsonrpc = "2.0", id = 2, method = "getStatus", @params = new[] { new { } } });
            if (request.Length > limit) throw Invalid();
            await WriteAsync(pipe, request, token).ConfigureAwait(false);
            using var status = await ReadAsync(pipe, limit, token).ConfigureAwait(false);
            var state = Result(status, 2);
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
            return new(instance, connectionId, limit, observation);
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
