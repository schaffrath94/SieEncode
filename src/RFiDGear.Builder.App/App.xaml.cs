using System.Windows;
using System.IO;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.App;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
#if SIEENCODE_DIALOG_TESTS
        if (e.Args is ["--test-station-layout"])
        {
            try
            {
                var window = CreateIsolatedTestWindow("TestStation");
                window.ShowActivated = window.ShowInTaskbar = false;
                window.Opacity = 0;
                await ShowLoadedTestWindowAsync(window);
                window.VerifyStationLayout();
                window.Close();
                Shutdown(0);
            }
            catch (Exception exception) { Console.Error.WriteLine(exception); Shutdown(1); }
            return;
        }
        if (e.Args.Length == 3 && e.Args[0] == "--dialog-tests")
        {
            try { DialogTestWorkspace.Start(e.Args[1], e.Args[2]); }
            catch (Exception exception) { Console.Error.WriteLine(exception); Shutdown(1); }
            return;
        }
#endif
        if (e.Args.Contains("--self-test", StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var window = CreateIsolatedTestWindow("Home");
                window.RunSelfTest();
                window.Close();
                var stationWindow = CreateIsolatedTestWindow("Station");
                stationWindow.RunStartupModeSelfTest();
                stationWindow.Close();
                Shutdown(0);
            }
            catch (Exception exception) { Console.Error.WriteLine(exception); Shutdown(1); }
            return;
        }
        if (e.Args.Contains("--ui-smoke-test", StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var window = CreateIsolatedTestWindow("Home");
                await ShowLoadedTestWindowAsync(window);
                var report = window.RunUiSmokeTest();
                Console.WriteLine("UI smoke test: " + report);
                window.Close();
                Shutdown(0);
            }
            catch (Exception exception) { Console.Error.WriteLine(exception); Shutdown(1); }
            return;
        }
        if (e.Args.Contains("--ui-test-workspace", StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var window = CreateIsolatedTestWindow("Home");
                window.Title += " · Testdaten";
                window.Show();
            }
            catch (Exception exception) { Console.Error.WriteLine(exception); Shutdown(1); }
            return;
        }
        // Neither the old path override nor an installed baseline is a valid bridge acceptance.
        var smoke = e.Args.Contains("--hardware-smoke-test", StringComparer.OrdinalIgnoreCase);
        if (smoke || e.Args.Contains("--teststation-hardware-acceptance", StringComparer.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("Alte Hardwareprüfung gesperrt. Die Inventur des separat installierten RFiDGear ist noch nicht freigegeben.");
            Shutdown(smoke ? 2 : 3);
            return;
        }
        var startupPage = e.Args.Contains("--station", StringComparer.OrdinalIgnoreCase) ? "Station" : "Home";
        new MainWindow(startupPage).Show();
    }

    private static async Task ShowLoadedTestWindowAsync(MainWindow window)
    {
        // Operating mode and station permissions are applied in Window_Loaded.
        var loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Loaded += (_, _) => loaded.TrySetResult(true);
        window.Show();
        await loaded.Task.WaitAsync(TimeSpan.FromSeconds(15));
        window.UpdateLayout();
    }

    private static MainWindow CreateIsolatedTestWindow(string startupPage) =>
        CreateIsolatedTestWindow(startupPage, Path.Combine(Path.GetTempPath(), "SieEncode", "startup-test-" + Guid.NewGuid().ToString("N")), () => []);

    internal static MainWindow CreateIsolatedTestWindow(string startupPage, string root,
        Func<IReadOnlyList<WindowsVaultIdentity>> identityProvider)
    {
        var store = new BuilderSettingsStore(Path.Combine(root, "studio.settings.json"));
        var settings = new BuilderSettings();
        settings.Projects.Directory = Path.Combine(root, "projects");
        settings.Profiles.Directory = Path.Combine(root, "profiles");
        settings.VaultBackup.Directory = Path.Combine(root, "vault-backups");
        // Seed before constructing the window: no legacy migration or user-default paths.
        store.Save(settings);
        var baseProfiles = Path.Combine(settings.Profiles.Directory, "base");
        Directory.CreateDirectory(baseProfiles);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "test-fixtures", "Synthetic-AES-Mixed.base.json"),
            Path.Combine(baseProfiles, "Synthetic-AES-Mixed.base.json"));
        // Installed self-tests use the same synthetic start as source builds, without probing a real reader configuration.
        return new MainWindow(startupPage, store, Path.Combine(root, "group-trust"), identityProvider, detectInstalledHost: false);
    }
}
