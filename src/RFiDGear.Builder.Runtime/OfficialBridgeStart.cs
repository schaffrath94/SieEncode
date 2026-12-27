using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace RFiDGear.Builder.Runtime;

/// <summary>One pinned startup and idle status observation. No continuing access to the pipe.</summary>
public sealed record OfficialBridgeStartup(OfficialBridgeFiles Installation, OfficialBridgeObservation Status)
{
    public bool StartedProcessMatched => true;
    public bool ProductiveBridgeApproved => false;
    public bool ProductiveWritingApproved => false;
}

[SupportedOSPlatform("windows")]
public static partial class OfficialBridgeInspector
{
    /// <summary>Explicit diagnostic only. The operator closes the visible host after the check.</summary>
    public static async Task<OfficialBridgeStartup> CheckStartupAsync(bool confirmedNoReaderOrProject,
        CancellationToken token = default)
    {
        if (!confirmedNoReaderOrProject)
            throw new InvalidOperationException("Bitte zuerst den Reader abziehen und das automatische Laden eines Projekts ausschließen.");
        using var installation = await Task.Run(() => OfficialBridgeInstallation.OpenInstalled(token), token).ConfigureAwait(false);
        using var user = WindowsIdentity.GetCurrent();
        if (user.User?.Value is not { } sid || new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator))
            throw new InvalidOperationException("Bitte den Statustest in der normalen Windows-Sitzung ohne Administratorrechte ausführen.");
        if (ExistingHost())
            throw new InvalidOperationException("RFiDGear oder SieEncode.Runtime läuft bereits. Den aktuellen Vorgang beenden und das Programm selbst schließen.");

        token.ThrowIfCancellationRequested();
        bool started = false;
        try
        {
            using var child = Process.Start(StartupOptions(installation.Image)) ?? throw new InvalidOperationException();
            started = true;
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(TimeSpan.FromSeconds(35));
            var status = await CheckStartedPeerAsync(child, installation.Image, "RFiDGear.Bridge." + sid, limit.Token)
                .ConfigureAwait(false);
            installation.Verify(token);
            if (child.HasExited) throw new InvalidDataException();
            return new(installation.Report, status);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            // The one-shot start is never repeated, and no existing process is stopped.
            if (!started) throw new InvalidOperationException("Die geprüfte RFiDGear-Installation konnte nicht gestartet werden.");
            string reason = ex is TimeoutException or OperationCanceledException
                ? "RFiDGear hat den Start oder die Statusabfrage nicht rechtzeitig abgeschlossen."
                : "Der gestartete Prozess, die Dateien oder der erwartete Leerlauf ohne Reader und Projekt wurden nicht bestätigt.";
            throw new InvalidOperationException(reason + " Falls RFiDGear geöffnet ist, bitte selbst schließen.");
        }
    }

    /// <summary>Operator setup only, without external control or a Studio project.</summary>
    public static async Task OpenReaderSettingsAsync(bool confirmedNoCardOrProject, CancellationToken token = default)
    {
        if (!confirmedNoCardOrProject)
            throw new InvalidOperationException("Bitte den Start ohne aufgelegte Karte und ohne automatisches Projekt bestätigen.");
        using var installation = await Task.Run(() => OfficialBridgeInstallation.OpenInstalled(token), token).ConfigureAwait(false);
        using var user = WindowsIdentity.GetCurrent();
        if (new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator) || ExistingHost())
            throw new InvalidOperationException("SieEncode ohne Administratorrechte öffnen und laufende RFiDGear-Instanzen zuerst schließen.");
        token.ThrowIfCancellationRequested();
        using var child = Process.Start(StartupOptions(installation.Image, externalControl: false))
            ?? throw new InvalidOperationException("Die geprüfte Installation konnte nicht geöffnet werden.");
        installation.Verify(token);
    }

    private static bool ExistingHost()
    {
        using var current = Process.GetCurrentProcess();
        foreach (var name in new[] { "RFiDGear", "SieEncode.Runtime" })
        {
            var processes = Process.GetProcessesByName(name);
            try
            {
                if (processes.Any(p => !p.HasExited && p.SessionId == current.SessionId)) return true;
            }
            finally { foreach (var process in processes) process.Dispose(); }
        }
        return false;
    }

    internal static ProcessStartInfo StartupOptions(string image, bool externalControl = true)
    {
        var options = new ProcessStartInfo(image)
        {
            UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(image)!,
            WindowStyle = ProcessWindowStyle.Normal
        };
        if (externalControl) options.ArgumentList.Add("EXTERNALCONTROL=1");
        // Do not forward Studio-specific configuration, secrets or .NET startup overrides.
        var inherited = options.Environment;
        foreach (string key in inherited.Keys.ToArray())
            if (!SystemVariables.Contains(key)) inherited.Remove(key);
        inherited["PATH"] = Environment.SystemDirectory + Path.PathSeparator +
            Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        return options;
    }

    private static readonly HashSet<string> SystemVariables = new(StringComparer.OrdinalIgnoreCase)
    {
        "SystemRoot", "SystemDrive", "windir", "TEMP", "TMP", "ProgramData", "ProgramFiles", "ProgramFiles(x86)",
        "CommonProgramFiles", "CommonProgramFiles(x86)", "ProgramW6432", "CommonProgramW6432", "ALLUSERSPROFILE",
        "USERPROFILE", "APPDATA", "LOCALAPPDATA", "USERDOMAIN", "USERNAME", "COMPUTERNAME", "HOMEDRIVE", "HOMEPATH",
        "PROCESSOR_ARCHITECTURE", "NUMBER_OF_PROCESSORS"
    };

    internal static async Task<OfficialBridgeObservation> CheckStartedPeerAsync(Process child, string expectedImage,
        string pipeName, CancellationToken token) =>
        await WithLiveHostAsync(child, expectedImage, pipeName,
            (stream, ct) => OfficialBridgeProtocol.ObserveStartupAsync(stream, OfficialBridgeInstallation.Version, ct), token)
            .ConfigureAwait(false);

    private static async Task<T> WithLiveHostAsync<T>(Process child, string expectedImage, string pipeName,
        Func<Stream, CancellationToken, Task<T>> exchange, CancellationToken token)
    {
        if (child.HasExited) throw new InvalidDataException();
        var peer = new OfficialBridgePeer(expectedImage, child.Id, child.StartTime.ToUniversalTime().Ticks);
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        var exit = child.WaitForExitAsync(lifetime.Token);
        var check = WithPeerAsync(pipeName, peer, exchange, lifetime.Token);
        try
        {
            if (await Task.WhenAny(check, exit).ConfigureAwait(false) == exit)
                await lifetime.CancelAsync().ConfigureAwait(false);
            var result = await check.ConfigureAwait(false);
            if (child.HasExited) throw new InvalidDataException();
            return result;
        }
        finally { await lifetime.CancelAsync().ConfigureAwait(false); }
    }
}
