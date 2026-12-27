using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace RFiDGear.Builder.Runtime;

/// <summary>Selected files on disk and status of the matching pipe peer. No publisher or loaded-module attestation.</summary>
public sealed record OfficialBridgeInspection(
    string ExecutableSha256, string HostAssemblySha256, string ContractsSha256, OfficialBridgeObservation Status)
{
    public bool PipeProcessPathMatched => true;
    public bool ProductiveBridgeApproved => false;
}

/// <summary>Identity taken from a known process outside the bridge, never from the wire.</summary>
internal sealed record OfficialBridgePeer(string Image, int ProcessId, long StartedUtcTicks);

/// <summary>Explicit diagnostic for an already running official installation. Does not launch or reconfigure either engine.</summary>
[SupportedOSPlatform("windows")]
public static class OfficialBridgeInspector
{
    public static async Task<OfficialBridgeInspection> InspectAsync(string executable,
        CancellationToken cancellationToken = default)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        var token = deadline.Token;
        string? component = null;
        try
        {
            var image = Path.GetFullPath(executable);
            if (!string.Equals(Path.GetFileName(image), "RFiDGear.exe", StringComparison.OrdinalIgnoreCase) ||
                new Uri(image).IsUnc || new DriveInfo(Path.GetPathRoot(image)!).DriveType != DriveType.Fixed)
                throw new InvalidDataException();
            var root = Path.GetDirectoryName(image)!;
            for (var dir = new DirectoryInfo(root); dir is not null; dir = dir.Parent)
                if (dir.LinkTarget is not null) throw new InvalidDataException();

            // Keep the selected files open against replacement during the observation.
            using var exe = Open(image);
            component = "RFiDGear.dll";
            using var host = Open(Path.Combine(root, component));
            component = "RFiDGear.Bridge.Contracts.dll";
            using var contract = Open(Path.Combine(root, component));
            component = null;
            using var user = WindowsIdentity.GetCurrent();
            var sid = user.User?.Value ?? throw new InvalidOperationException();
            var exeHash = await HashAsync(exe, token).ConfigureAwait(false);
            var hostHash = await HashAsync(host, token).ConfigureAwait(false);
            var contractHash = await HashAsync(contract, token).ConfigureAwait(false);
            var status = await ObserveEndpointAsync("RFiDGear.Bridge." + sid, image, token).ConfigureAwait(false);
            return new(exeHash, hostHash, contractHash, status);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("RFiDGear-Bridge antwortet nicht rechtzeitig. Externe Steuerung und laufende Instanz prüfen.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Only fixed component names are safe here. Never forward a path or a host error.
            if (component is not null)
                throw new InvalidOperationException($"RFiDGear-Bridge nicht bestätigt. {component} fehlt oder lässt sich nicht prüfen. Eine vollständige Originalinstallation mit Bridge-Unterstützung auswählen.");
            throw new InvalidOperationException("RFiDGear-Bridge nicht bestätigt. Lokale Installation, laufende EXE, Windows-Benutzer und Bridge-Status prüfen.");
        }
    }

    private static FileStream Open(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.Length == 0 || file.LinkTarget is not null) throw new InvalidDataException();
        return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous);
    }

    private static async Task<string> HashAsync(FileStream file, CancellationToken token) =>
        Convert.ToHexString(await SHA256.HashDataAsync(file, token).ConfigureAwait(false));

    internal static Task<OfficialBridgeObservation> ObserveEndpointAsync(
        string pipeName, string expectedImage, CancellationToken token) =>
        ConnectAsync(pipeName, expectedImage, null, OfficialBridgeProtocol.ObserveAsync, token);

    // Every exchange beyond the passive status call requires the exact process.
    // The path alone could identify two different instances of the same host.
    internal static Task<T> WithPeerAsync<T>(string pipeName, OfficialBridgePeer expected,
        Func<Stream, CancellationToken, Task<T>> exchange, CancellationToken token)
    {
        if (expected is not { ProcessId: > 0, StartedUtcTicks: > 0 } ||
            !Path.IsPathFullyQualified(expected.Image)) throw new InvalidDataException("Ungültige Prozessbindung.");
        return ConnectAsync(pipeName, expected.Image, expected, exchange, token);
    }

    private static async Task<T> ConnectAsync<T>(string pipeName, string expectedImage, OfficialBridgePeer? expected,
        Func<Stream, CancellationToken, Task<T>> exchange, CancellationToken token)
    {
        using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, TokenImpersonationLevel.Identification);
        await pipe.ConnectAsync(token).ConfigureAwait(false);
        if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle, out uint pid) || pid == 0)
            throw new InvalidDataException("Bridge-Prozess nicht bestimmbar.");
        if (expected is not null && pid != expected.ProcessId) throw new InvalidDataException("Anderer Bridge-Prozess.");
        using var peer = Process.GetProcessById(checked((int)pid));
        using var client = Process.GetCurrentProcess();
        if (peer.HasExited || peer.SessionId != client.SessionId ||
            (expected is not null && peer.StartTime.ToUniversalTime().Ticks != expected.StartedUtcTicks) ||
            !string.Equals(peer.MainModule?.FileName, expectedImage, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Anderer Bridge-Prozess.");
        var response = await exchange(pipe, token).ConfigureAwait(false);
        if (peer.HasExited || !GetNamedPipeServerProcessId(pipe.SafePipeHandle, out uint endPid) || pid != endPid)
            throw new InvalidDataException("Bridge-Prozess nicht mehr verfügbar.");
        return response;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint processId);
}
