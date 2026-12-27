using System.Windows;
using System.Windows.Media;
using RFiDGear.Builder.Runtime;

namespace RFiDGear.Builder.App;

public partial class OfficialBridgeWindow : Window
{
    private readonly Func<CancellationToken, Task<OfficialBridgeFiles>> inspect;
    private readonly Func<bool, CancellationToken, Task<OfficialBridgeStartup>> start;
    private readonly CancellationTokenSource lifetime = new();
    private bool checking, verified, submitted;

    internal OfficialBridgeWindow() : this(OfficialBridgeInspector.InspectInstallationAsync, OfficialBridgeInspector.CheckStartupAsync) { }

    internal OfficialBridgeWindow(Func<CancellationToken, Task<OfficialBridgeFiles>> inspect,
        Func<bool, CancellationToken, Task<OfficialBridgeStartup>> start)
    {
        this.inspect = inspect;
        this.start = start;
        InitializeComponent();
        MainWindow.InitializeAutomationContract(this, "OfficialBridge");
    }

    private async void CheckFiles_Loaded(object sender, RoutedEventArgs e)
    {
        if (checking) return;
        checking = true;
        try
        {
            var files = await inspect(lifetime.Token);
            if (lifetime.IsCancellationRequested) return;
            verified = true;
            Prepared.IsEnabled = true;
            Outcome.Text = $"RFiDGear {files.Version} · Dateien stimmen überein";
            Detail.Text = $"{files.ProgramFiles} Programmdateien und {files.SharedExtensionFiles} Dateien im gemeinsamen Erweiterungsordner geprüft. RFiDGear wurde noch nicht gestartet.";
        }
        catch (Exception ex) { Failure("Installation nicht bestätigt", ex); }
    }

    private void Prepared_Changed(object sender, RoutedEventArgs e) =>
        RunProbe.IsEnabled = verified && !submitted && Prepared.IsChecked == true;

    private async void RunProbe_Click(object sender, RoutedEventArgs e)
    {
        if (!verified || submitted || Prepared.IsChecked != true || lifetime.IsCancellationRequested) return;
        submitted = true;
        Prepared.IsEnabled = RunProbe.IsEnabled = false;
        Prepared.IsChecked = false;
        Outcome.Text = "RFiDGear wird geprüft …";
        Detail.Text = "Das Programm öffnet sich in einem eigenen Fenster. Bitte nach dem Test dort schließen.";
        try
        {
            var result = await start(true, lifetime.Token);
            if (lifetime.IsCancellationRequested) return;
            if (!result.StartedProcessMatched || !result.Status.IdleStatusObserved || !result.Status.ApprovalCapabilitiesObserved)
                throw new InvalidOperationException("Der erwartete Leerlauf wurde nicht bestätigt. Bitte RFiDGear schließen.");
            Outcome.Text = $"Statustest bestanden · RFiDGear {result.Installation.Version}";
            Detail.Text = "Die geprüfte Instanz meldet Leerlauf ohne Reader und Projekt. Bitte RFiDGear jetzt schließen, damit die externe Steuerung für diesen Start endet.";
        }
        catch (Exception ex) { Failure("Statustest nicht bestanden", ex); }
    }

    private void Failure(string summary, Exception error)
    {
        if (lifetime.IsCancellationRequested) return;
        Outcome.Foreground = Brushes.DarkRed;
        Outcome.Text = summary;
        Detail.Text = error is InvalidOperationException ? error.Message :
            "Die Prüfung konnte nicht beendet werden. Falls RFiDGear geöffnet ist, bitte selbst schließen.";
    }

    protected override void OnClosed(EventArgs e)
    {
        lifetime.Cancel();
        lifetime.Dispose();
        base.OnClosed(e);
    }
}
