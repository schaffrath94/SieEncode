using System.IO;
using System.Windows;
using System.Windows.Media;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;
using RFiDGear.Builder.Runtime;

namespace RFiDGear.Builder.App;

public partial class OfficialBridgeWindow : Window
{
    private readonly Func<CancellationToken, Task<OfficialBridgeFiles>> inspect;
    private readonly Func<bool, CancellationToken, Task<OfficialBridgeStartup>> start;
    private readonly CancellationTokenSource lifetime = new();
    private readonly Func<CancellationToken, Task<string>> preview;
    private bool checking, verified, submitted, previewing;

    internal OfficialBridgeWindow(ProjectCatalogEntry? entry, string libraryRoot, ProfileStore profiles)
        : this(OfficialBridgeInspector.InspectInstallationAsync, OfficialBridgeInspector.CheckStartupAsync,
            token => Task.Run(() => Preview(entry, libraryRoot, profiles), token)) { }

    internal OfficialBridgeWindow(Func<CancellationToken, Task<OfficialBridgeFiles>> inspect,
        Func<bool, CancellationToken, Task<OfficialBridgeStartup>> start, Func<CancellationToken, Task<string>> preview)
    {
        this.preview = preview;
        this.inspect = inspect;
        this.start = start;
        InitializeComponent();
        Detail.Text = $"Studio prüft den Standardordner und die Erweiterungen für RFiDGear {OfficialBridgeInspector.ReviewedVersion} (x64).";
        MainWindow.InitializeAutomationContract(this, "OfficialBridge");
    }

    private async void ProjectScope_Expanded(object sender, RoutedEventArgs e)
    {
        if (previewing || lifetime.IsCancellationRequested) return;
        previewing = true;
        ScopeInfo.Text = "Gespeicherten Projektstand prüfen …";
        try
        {
            var text = await preview(lifetime.Token);
            if (!lifetime.IsCancellationRequested) ScopeInfo.Text = text;
        }
        catch (Exception)
        {
            if (!lifetime.IsCancellationRequested)
                ScopeInfo.Text = "Vorschau nicht möglich. Projekt im Editor öffnen und Profile sowie Schlüsselzuordnungen prüfen.";
        }
        finally { previewing = false; }
    }

    // Only the saved definition from the catalog. Never unlock a vault, use a
    // transient station session, migrate an artifact or send the plan to a host.
    internal static string Preview(ProjectCatalogEntry? entry, string libraryRoot, ProfileStore profiles,
        Action<InspectionProjectScope>? inspectScope = null)
    {
        if (entry is null) return "Unter „Projekte“ ein gespeichertes Projekt wählen und die Prüfung erneut öffnen.";
        if (entry.ArtifactOnly) return "Für die Vorschau ein bearbeitbares Projekt wählen. Ein fertiger Build reicht dafür nicht aus.";
        const string changed = "Projektauswahl nicht mehr aktuell. Unter „Projekte“ die Liste aktualisieren und das Projekt erneut wählen.";
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(libraryRoot));
        var path = Path.GetFullPath(entry.SourcePath);
        var relative = Path.GetRelativePath(root, path);
        if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
            !path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) return changed;
        for (string? part = path; !string.Equals(part, root, StringComparison.OrdinalIgnoreCase); part = Path.GetDirectoryName(part))
            if (part is null || (File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0) return changed;

        // Keep the selected source stable while the installed profile versions are checked.
        using var source = File.OpenRead(path);
        if (File.GetLastWriteTime(path) != entry.Modified) return changed;
        var project = ProjectJson.Load(path);
        if (project.Project.Name != entry.Name || project.Profiles.Base != entry.BaseProfile) return changed;
        var library = profiles.Load();
        if (ProfileBindingService.Evaluate(project, library).Any(status => !status.IsMatch))
            return "Die Profilstände stimmen nicht überein. Im Projekteditor die Versionen prüfen.";
        var plan = OfficialBridgeCheckPlan.CreateForBoundProject(library, project);
        inspectScope?.Invoke(InspectionProjectScope.FromPlan(plan, library, project));
        int applications = plan.Checks.Select(check => check.ApplicationId).Distinct().Count();
        int files = plan.Checks.Count(check => check.FileNumber is not null);
        var scope = CardOperationMode.IsExtension(project) ? "Erweiterung · nur neue Anwendungen" : "Gesamtes Projekt";
        return $"{scope}\nAnwendungen {applications} · Dateien {files} · Prüfaufgaben {plan.TaskCount} einschließlich UID-Prüfung";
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
            Detail.Text = $"{files.ProgramFiles} Programmdateien geprüft. Keine zusätzlichen Erweiterungen gefunden. RFiDGear wurde noch nicht gestartet.";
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
