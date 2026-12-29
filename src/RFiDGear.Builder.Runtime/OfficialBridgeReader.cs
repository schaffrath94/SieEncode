using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;

namespace RFiDGear.Builder.Runtime;

public enum OfficialReaderState { Unknown, NoReader, Busy, ReadFailed, NoCard, OneCard, MultipleCards }

/// <summary>One observation. Never carries a UID, a reader name, a project, or permission to operate on a card.</summary>
public sealed record OfficialReaderScan(OfficialReaderState State, int? TypeCode = null)
{
    // Null means the reader did not give a usable response. Zero means ready with an empty field.
    public int? CardCount { get; init; }
    public int? UidByteCount { get; init; }
    public bool InventoryComplete => false;
    public bool ProductiveWritingApproved => false;
}

/// <summary>Scoped access to the single identifier for the foreground analysis only. Never log or persist.</summary>
public delegate void TemporaryCardUid(ReadOnlySpan<byte> identifier);

internal static partial class OfficialBridgeProtocol
{
    // One unprivileged scan on a verified connection. No events, project load, provider or run.
    internal static async Task<OfficialReaderScan> ScanReaderAsync(Stream pipe, string expectedVersion, CancellationToken token,
        Action<byte[]>? retainSingle = null)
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
            return ParseReaderScan(Result(reply, 100), retainSingle);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw Invalid();
        }
    }

    // The pinned scanReader response contains just the reader. A getStatus
    // snapshot also contains a reader, even if it is stale or no scan was made.
    internal static OfficialReaderScan ParseReaderScan(JsonElement scan, Action<byte[]>? retainSingle = null)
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
            if (count == 0) return new(OfficialReaderState.NoCard) { CardCount = 0 };
            var unique = new HashSet<string>(StringComparer.Ordinal);
            int primary = 0;
            foreach (var card in cards.EnumerateArray())
            {
                var uid = Id(card, "uid");
                if (uid.Length is < 2 or > 64 || uid.Length % 2 != 0 ||
                    !uid.All(char.IsAsciiHexDigitUpper) || !unique.Add(uid)) throw Invalid();
                if (card.GetProperty("isPrimary").GetBoolean()) primary++;
                // The pinned CARD_TYPE defines zero as NOTAG, inconsistent with a credential.
                if (card.GetProperty("typeCode").GetInt32() <= 0) throw Invalid();
            }
            if (primary != 1) throw Invalid();
            if (count > 1) return new(OfficialReaderState.MultipleCards) { CardCount = count };
            var single = unique.Single();
            var observation = new OfficialReaderScan(OfficialReaderState.OneCard, cards[0].GetProperty("typeCode").GetInt32())
                { CardCount = 1, UidByteCount = single.Length / 2 };
            retainSingle?.Invoke(Convert.FromHexString(single));
            return observation;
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
    public static Task<OfficialReaderScan> ScanReaderAsync(bool operatorConfirmed, CancellationToken token = default) =>
        ReadOnceAsync(operatorConfirmed, null, token);

    /// <summary>Like ScanReaderAsync, with a temporary identifier only after all post-scan checks.</summary>
    public static Task<OfficialReaderScan> InspectTransponderAsync(bool operatorConfirmed, TemporaryCardUid receive,
        CancellationToken token = default) =>
        ReadOnceAsync(operatorConfirmed, receive ?? throw new ArgumentNullException(nameof(receive)), token);

    private static async Task<OfficialReaderScan> ReadOnceAsync(bool operatorConfirmed, TemporaryCardUid? receive,
        CancellationToken token)
    {
        if (!operatorConfirmed)
            throw new InvalidOperationException("Bitte die einmalige Readerabfrage ohne Projekt bestätigen.");
        using var installation = await Task.Run(() => OfficialBridgeInstallation.OpenInstalled(token), token).ConfigureAwait(false);
        using var user = WindowsIdentity.GetCurrent();
        if (user.User?.Value is not { } sid || new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator))
            throw new InvalidOperationException("Bitte SieEncode für den Reader ohne Administratorrechte öffnen.");
        token.ThrowIfCancellationRequested();
        byte[]? pending = null;
        try
        {
            using var host = SelectOrStartReaderHost(installation.Image);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(TimeSpan.FromSeconds(40));
            var scan = await CheckReaderPeerAsync(host, installation.Image, "RFiDGear.Bridge." + sid,
                OfficialBridgeInstallation.Version, limit.Token, receive is null ? null : bytes => pending = bytes).ConfigureAwait(false);
            installation.Verify(token);
            limit.Token.ThrowIfCancellationRequested();
            if (host.HasExited) throw new InvalidDataException();
            if (pending is not null && scan.State == OfficialReaderState.OneCard) receive!(pending);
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
        finally
        {
            if (pending is not null) CryptographicOperations.ZeroMemory(pending);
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
        string version, CancellationToken token, Action<byte[]>? retainSingle = null) =>
        WithLiveHostAsync(host, image, pipe,
            (stream, ct) => OfficialBridgeProtocol.ScanReaderAsync(stream, version, ct, retainSingle), token);
}
