using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RFiDGear.Builder.App;

public partial class MainWindow
{
    private readonly Func<IReadOnlyList<WindowsVaultIdentity>> listPersonalIdentities;
    private LocalGroupMembership[] displayedMemberships = [];
    private string homeAccessHint = "Prüfen Sie unter „Mein Zugang“ Ihre Einrichtung und die Gruppen dieses Arbeitsplatzes.";
    private string homeAccessAction = "Mein Zugang";

    private bool EditingSelectedProject =>
        selectedProject is not null && editorProject is not null && !string.IsNullOrEmpty(editorSourcePath) &&
        string.Equals(selectedProject.SourcePath, editorSourcePath, StringComparison.OrdinalIgnoreCase);

    private void OpenHomeProject(object sender, RoutedEventArgs e)
    {
        if (selectedProject is null)
        {
            ShowPersonalAccess();
            return;
        }
        // Never replace a draft of this very project just to return to its editor.
        if (EditingSelectedProject)
        {
            Navigate("Editor");
            return;
        }
        EditSelectedProject_Click(sender, e);
    }

    private void ShowPersonalAccess()
    {
        Navigate("Settings", settingsTab: PersonalAccessTab);
        AccessScroll.ScrollToTop();
    }

    private void OpenWorkplace_Click(object sender, RoutedEventArgs e)
    {
        Navigate("Settings", settingsTab: WorkplaceTab);
        WorkplaceScroll.ScrollToTop();
    }

    private void RefreshAccess_Click(object sender, RoutedEventArgs e) => UpdateVaultSetupStatus();

    private static (string Title, string Detail) DescribePersonalVaultSetup(int count) => count switch
    {
        0 => ("Persönlicher Zugang fehlt", "Legen Sie einmalig einen Zugang für dieses Windows-Konto an. Er gilt auch für weitere Projekte."),
        1 => ("Persönlicher Zugang vorhanden", "Verwenden Sie diesen Zugang weiter. Für ein neues Team können Sie die öffentliche Einladung exportieren."),
        _ => ("Mehrere persönliche Zugänge vorhanden", "Vergleichen Sie die Fingerabdrücke und wählen Sie den passenden Zugang. Legen Sie keinen weiteren Zugang für ein neues Projekt an.")
    };

    private void UpdateVaultSetupStatus(bool invitationSaved = false)
    {
        PersonalAccessOverview? overview;
        try { overview = PersonalAccessOverview.Read(localGroupTrustDirectory, listPersonalIdentities, DateTimeOffset.UtcNow); }
        catch (Exception)
        {
            // Keep the rest of the application usable. Never report old matches or suggest
            // generating replacement keys after a failed certificate or trust-store read.
            overview = null;
        }
        PresentPersonalAccess(overview, invitationSaved);
    }

    private void PresentPersonalAccess(PersonalAccessOverview? overview, bool invitationSaved = false)
    {
        var known = overview is not null;
        var count = overview?.Identities ?? 0;
        var registered = overview?.Registrations > 0;
        var hasGroups = overview?.Matches.Length > 0;
        var personal = DescribePersonalVaultSetup(count);
        var invalid = overview is { Identities: > 0, ValidIdentities: 0 };
        VaultSetupStatusTitle.Text = !known ? "Zugang derzeit nicht prüfbar" :
            invalid ? "Kein gültiger persönlicher Zugang" : personal.Title;
        VaultSetupStatusText.Text = !known ? "Windows-Zertifikate und lokale Registrierung prüfen. Keine Ersatzidentität anlegen." :
            invalid ? "Prüfen Sie die Gültigkeit Ihrer Zertifikate und wenden Sie sich an die Hauptverwaltung." : personal.Detail;
        VaultSetupStatusBorder.Background = !known || invalid ? Brushes.MistyRose :
            count == 0 ? Brushes.LemonChiffon : Brushes.Honeydew;
        VaultSetupStatusBorder.BorderBrush = !known || invalid ? Brushes.Firebrick :
            count == 0 ? Brushes.DarkGoldenrod : Brushes.SeaGreen;

        InitializeTeamVaultButton.Content = !known ? "Persönlichen Zugang prüfen" :
            count == 0 ? "Persönlichen Zugang einrichten" : "Eigenen Zugang ansehen / Einladung exportieren";
        InitializeTeamVaultButton.IsEnabled = known;
        VaultRegisterGroupButton.Visibility = registered ? Visibility.Collapsed : Visibility.Visible;
        VaultUpdateGroupButton.Visibility = registered || !known ? Visibility.Visible : Visibility.Collapsed;
        AdditionalLibrary.Visibility = registered ? Visibility.Visible : Visibility.Collapsed;
        if (!registered) AdditionalLibrary.IsExpanded = false;

        displayedMemberships = overview?.Matches ?? [];
        MembershipRows.ItemsSource = displayedMemberships;
        MembershipDetails.Visibility = hasGroups ? Visibility.Visible : Visibility.Collapsed;
        if (!hasGroups) MembershipDetails.IsExpanded = false;

        var primary = (Style)FindResource("PrimaryButton");
        var regular = (Style)FindResource(typeof(Button));
        var reliable = overview is { Unverified: 0 };
        var needsFolder = ProjectFolderProblem.Visibility == Visibility.Visible;
        InitializeTeamVaultButton.Style = reliable && count == 0 ? primary : regular;
        VaultRegisterGroupButton.Style = reliable && count > 0 && !registered && !invalid ? primary : regular;
        VaultUpdateGroupButton.Style = reliable && registered && !hasGroups && !invalid && count > 0 ? primary : regular;
        AccessProjectsButton.Style = reliable && hasGroups && !needsFolder ? primary : regular;
        AccessWorkplaceButton.Style = reliable && hasGroups && needsFolder ? primary : regular;
        RefreshAccessButton.Style = !reliable ? primary : (Style)FindResource("CompactButton");

        AccessProblem.Text = overview?.Unverified switch
        {
            1 => "Eine lokale Registrierung konnte nicht geprüft werden. Prüfen Sie die Datei mit der Hauptverwaltung.",
            > 1 => $"{overview.Unverified} lokale Registrierungen konnten nicht geprüft werden. Prüfen Sie die Dateien mit der Hauptverwaltung.",
            _ => ""
        };
        AccessProblem.Visibility = AccessProblem.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        VaultGroupStatus.Text = !known ? "Der lokale Gruppenstand konnte nicht geprüft werden." :
            !registered ? "Geben Sie nur die öffentliche Einladung an die Hauptverwaltung. Sobald Sie den signierten Gruppenstand erhalten, registrieren Sie ihn hier." :
            hasGroups ? GroupSummary(overview!) :
            count == 0 || invalid ? "Ein Gruppenstand liegt vor. Zum Abgleich fehlt ein gültiger persönlicher Zugang." :
            overview is { } local && local.Unverified == local.Registrations ? "Kein prüfbarer Gruppenstand. Bestehende Registrierung vor Änderungen klären." :
            overview is { Inactive: true } ? "Person oder Gerät ist im lokalen Stand deaktiviert. Lassen Sie den Zugang durch die Hauptverwaltung prüfen." :
            overview is { Unassigned: true } ? "Gerät erkannt, aber keiner Gruppe zugeordnet. Bitten Sie die Hauptverwaltung um die passende Gruppe." :
            "Kein passendes Gerät im lokalen Gruppenstand. Prüfen Sie den Fingerabdruck Ihrer öffentlichen Einladung mit der Hauptverwaltung.";

        (AccessHeading.Text, AccessNextStep.Text) = overview switch
        {
            null => ("Einrichtung prüfen", "Nach Klärung der Ursache „Status neu prüfen“ wählen."),
            { Unverified: > 0 } => ("Gruppenstand prüfen lassen", "Angezeigt werden nur geprüfte Zuordnungen. Vorhandene Dateien behalten und die Registrierung mit der Hauptverwaltung klären."),
            { Identities: 0 } => ("Persönlichen Zugang einrichten", "Beginnen Sie mit Schritt 1. Schritt 2 brauchen Sie nur für die Zusammenarbeit im Team."),
            { ValidIdentities: 0 } => ("Zugang prüfen lassen", "Erst nach Klärung mit der Hauptverwaltung fortfahren."),
            { Registrations: 0 } when invitationSaved =>
                ("Einladung gespeichert", "Datei übergeben und Fingerabdruck separat bestätigen. Danach den ersten Gruppenstand registrieren."),
            { Registrations: 0 } => ("Persönlicher Zugang eingerichtet", "Für Teamzugriff die Einladung weitergeben oder einen erhaltenen Gruppenstand registrieren. Für eigene Projekte können Sie direkt zur Projektliste."),
            { Matches.Length: > 0 } when needsFolder => ("Projektordner nicht erreichbar", "Die lokale Gruppenzuordnung ist vorhanden. Unter „Ordner und Leser“ die Verbindung prüfen oder den Projektordner ändern."),
            { Matches.Length: > 0 } => ("Gruppenzuordnung gefunden", "Öffnen Sie ein Projekt oder die Schlüsselbibliothek. Die Anwendung prüft den Zugriff für die gewählte Quelle separat."),
            _ => ("Teamfreigabe prüfen", "Gleichen Sie den Zugang ab und importieren Sie den neuen signierten Stand, sobald er vorliegt.")
        };
        homeAccessHint = reliable && count == 0
            ? "Für Teamprojekte „Persönlichen Zugang einrichten“ wählen. Für eigene Projekte ist kein Teamzugang erforderlich."
            : AccessHeading.Text + " · " + AccessNextStep.Text;
        homeAccessAction = reliable && count == 0 ? "Persönlichen Zugang einrichten" : "Mein Zugang";
        UpdatePilotOverview();
    }

    private static string GroupSummary(PersonalAccessOverview overview)
    {
        var groups = overview.Matches.SelectMany(m => m.Groups).Distinct(StringComparer.Ordinal).ToArray();
        var summary = overview.Matches.Select(m => m.LibraryId).Distinct().Count() == 1
            ? string.Join(", ", groups.Take(3)) + (groups.Length > 3 ? $" und {groups.Length - 3} weitere" : "")
            : "Mehrere Bibliotheken. Prüfen Sie die Zuordnung unter „Meine Geräte und Gruppen“.";
        return $"Lokal geprüft · {summary}\nNeuere Freigaben gelten hier erst nach dem Import.";
    }
}
