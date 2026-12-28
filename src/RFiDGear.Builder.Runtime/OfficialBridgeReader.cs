using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text.Json;

namespace RFiDGear.Builder.Runtime;

public enum OfficialReaderState { Unknown, NoReader, Busy, ReadFailed, NoCard, OneCard, MultipleCards }

/// <summary>One observation. Never carries a UID, a reader name, a project, or permission to operate on a card.</summary>
public sealed record OfficialReaderScan(OfficialReaderState State, int? TypeCode = null)
{
    public bool InventoryComplete => false;
    public bool ProductiveWritingApproved => false;
}

internal static partial class OfficialBridgeProtocol
{
    // One unprivileged scan on a verified connection. No events, project load, provider or run.
    internal static async Task<OfficialReaderScan> ScanReaderAsync(Stream pipe, string expectedVersion, CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedVersion);
        var session = await HandshakeAsync(pipe, [], token, expectedVersion, forScan: true).ConfigureAwait(false);
        if (!session.Status.IdleStatusObserved || !session.Status.ApprovalCapabilitiesObserved) throw Invalid();
        // The handshake uses ids 1 through at most 61. Never retry a scan.
        var request = JsonSerializer.SerializeToUtf8Bytes(new
            { jsonrpc = "2.0", id = 100, method = "scanReader", @params = new[] { new { } } });
        if (request.Length > session.MessageLimit) throw Invalid();
        await WriteAsync(pipe, request, token).ConfigureAwait(false);
        try
        {
            using var reply = await ReadAsync(pipe, session.MessageLimit, token).ConfigureAwait(false);
            return ParseReaderScan(Result(reply, 100));
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw Invalid();
        }
    }

    // The pinned scanReader response contains just the reader. A getStatus
    // snapshot also contains a reader, even if it is stale or no scan was made.
    internal static OfficialReaderScan ParseReaderScan(JsonElement scan)
    {
        try
        {
            RejectDuplicates(scan);
            if (scan.ValueKind != JsonValueKind.Object || scan.EnumerateObject().Count() != 1) throw Invalid();
            var reader = scan.GetProperty("reader");
            var state = reader.GetProperty("state").GetString();
            var cards = reader.GetProperty("credentials");
            var count = cards.GetArrayLength();
            if (count > 64 || reader.GetProperty("hasCard").GetBoolean() != (count > 0)) throw Invalid();
            if (state != "ready")
            {
                if (count != 0) throw Invalid();
                return new(state switch
                {
                    "unknown" => OfficialReaderState.Unknown,
                    "noReader" => OfficialReaderState.NoReader,
                    "readFailed" => OfficialReaderState.ReadFailed,
                    "busy" => OfficialReaderState.Busy,
                    _ => throw Invalid()
                });
            }
            if (count == 0) return new(OfficialReaderState.NoCard);
            var unique = new HashSet<string>(StringComparer.Ordinal);
            int primary = 0;
            foreach (var card in cards.EnumerateArray())
            {
                var uid = Id(card, "uid");
                if (uid.Length is < 2 or > 64 || uid.Length % 2 != 0 ||
                    !uid.All(char.IsAsciiHexDigitUpper) || !unique.Add(uid)) throw Invalid();
                if (card.GetProperty("isPrimary").GetBoolean()) primary++;
                if (card.GetProperty("typeCode").GetInt32() < 0) throw Invalid();
            }
            if (primary != 1) throw Invalid();
            return count == 1
                ? new(OfficialReaderState.OneCard, cards[0].GetProperty("typeCode").GetInt32())
                : new(OfficialReaderState.MultipleCards);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw Invalid();
        }
    }
}

[SupportedOSPlatform("windows")]
public static partial class OfficialBridgeInspector
{
    /// <summary>Explicit operator action. Only a pinned, project-free host may read the reader once.</summary>
    public static async Task<OfficialReaderScan> ScanReaderAsync(bool operatorConfirmed, CancellationToken token = default)
    {
        if (!operatorConfirmed)
            throw new InvalidOperationException("Bitte die einmalige Readerabfrage ohne Projekt bestätigen.");
        using var installation = await Task.Run(() => OfficialBridgeInstallation.OpenInstalled(token), token).ConfigureAwait(false);
        using var user = WindowsIdentity.GetCurrent();
        if (user.User?.Value is not { } sid || new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator))
            throw new InvalidOperationException("Bitte SieEncode für den Reader ohne Administratorrechte öffnen.");
        token.ThrowIfCancellationRequested();
        try
        {
            using var host = SelectOrStartReaderHost(installation.Image);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(TimeSpan.FromSeconds(40));
            var scan = await CheckReaderPeerAsync(host, installation.Image, "RFiDGear.Bridge." + sid,
                OfficialBridgeInstallation.Version, limit.Token).ConfigureAwait(false);
            installation.Verify(token);
            if (host.HasExited) throw new InvalidDataException();
            return scan;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (OfficialBridgeInstallationException) { throw; }
        catch (Exception ex)
        {
            throw new InvalidOperationException(ex is TimeoutException or OperationCanceledException
                ? "Keine rechtzeitige Antwort. RFiDGear schließen und die Readerabfrage erneut aufrufen."
                : "Readerabfrage abgebrochen. RFiDGear ohne Projekt und ohne Automatik verwenden. Andere Instanzen zuerst schließen.");
        }
    }

    private static Process SelectOrStartReaderHost(string image)
    {
        using var current = Process.GetCurrentProcess();
        Process? selected = null;
        try
        {
            foreach (var name in new[] { "RFiDGear", "SieEncode.Runtime" })
            {
                var candidates = Process.GetProcessesByName(name);
                try
                {
                    foreach (var host in candidates)
                    {
                        if (host.HasExited || host.SessionId != current.SessionId) continue;
                        if (selected is not null || !string.Equals(host.MainModule?.FileName, image, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException();
                        selected = host;
                    }
                }
                finally
                {
                    foreach (var host in candidates) if (host != selected) host.Dispose();
                }
            }
            return selected ?? Process.Start(StartupOptions(image)) ?? throw new InvalidOperationException();
        }
        catch { selected?.Dispose(); throw; }
    }

    internal static Task<OfficialReaderScan> CheckReaderPeerAsync(Process host, string image, string pipe,
        string version, CancellationToken token) =>
        WithLiveHostAsync(host, image, pipe, (stream, ct) => OfficialBridgeProtocol.ScanReaderAsync(stream, version, ct), token);
}
