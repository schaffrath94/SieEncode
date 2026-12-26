using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;

namespace RFiDGear.Builder.App;

public partial class MainWindow
{
    private ProfileListRow[] profileRows = [];

    private void LoadProfiles(string? selectId = null)
    {
        var library = LoadProfileLibrary();
        profileRows = library.Profiles
            .OrderBy(item => item.Profile.Kind, StringComparer.Ordinal)
            .ThenBy(item => item.Profile.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.Profile.Id, StringComparer.Ordinal)
            .Select(profile => ProfileListRow.Create(profile, profileStore.IsManaged(profile)
                ? "Verwaltet" : "Schreibgeschützt")).ToArray();
        ProfilesPathText.Text = $"Grundprofile: {profileStore.BaseDirectory}\nZusatzprofile: {profileStore.UserDirectory}";
        if (selectId is not null)
        {
            ProfileFilter.SelectedIndex = 0;
            ProfileSearch.Clear();
        }
        ApplyProfileFilter(selectId ?? (ProfilesGrid.SelectedItem as ProfileListRow)?.Id);
        if (!profileRows.Any(row => row.IsBase)) ProfileCreationTools.IsExpanded = true;
        RefreshDiffProfiles(library);
    }

    private void ProfileFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (ProfilesGrid is not null) ApplyProfileFilter((ProfilesGrid.SelectedItem as ProfileListRow)?.Id);
    }

    private void ApplyProfileFilter(string? selectId)
    {
        var kind = (ProfileFilter.SelectedItem as ComboBoxItem)?.Tag as string;
        var rows = profileRows.Where(row => (kind is null || row.Kind == kind) && row.Matches(ProfileSearch.Text)).ToArray();
        ProfilesGrid.ItemsSource = rows;
        ProfilesGrid.SelectedItem = rows.SingleOrDefault(row => row.Id == selectId);
        if (ProfilesGrid.SelectedItem is ProfileListRow selected) ProfilesGrid.ScrollIntoView(selected);
        var bases = profileRows.Count(row => row.IsBase);
        ProfileCount.Text = $"{rows.Length} von {profileRows.Length} angezeigt · {bases} Grundprofile · {profileRows.Length - bases} Zusatzprofile";
        UpdateProfileActions();
    }

    private void ProfilesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateProfileActions();

    private void UpdateProfileActions()
    {
        var row = ProfilesGrid.SelectedItem as ProfileListRow;
        var managed = row is { Source: "Verwaltet" };
        ProfileEditButton.IsEnabled = ProfileHistoryButton.IsEnabled = managed;
        ProfileDuplicateButton.IsEnabled = ProfileExportButton.IsEnabled = row is not null;
        ProfileStartButton.IsEnabled = row is { IsBase: true };
        ProfileStartButton.Visibility = ProfileStartButton.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
        ProfileSelectionActions.Visibility = row is null ? Visibility.Collapsed : Visibility.Visible;
        ProfileSelectionTitle.Text = row?.Identity ?? (profileRows.Length == 0
            ? "Noch keine Profile. Legen Sie unten ein Grundprofil an oder importieren Sie eine Vorlage."
            : ProfilesGrid.Items.Count == 0 ? "Keine Treffer. Leeren Sie die Suche und wählen Sie „Alle Profile“."
            : "Wählen Sie ein Profil aus, um Eingaben und mögliche Aktionen zu sehen.");
        ProfileSelectionInputs.Text = row?.Requirements ?? "";
        ProfileSelectionStructure.Text = row?.Structure ?? "";
        ProfileDuplicateButton.Content = row is { IsBase: true } ? "Neue Variante erstellen" : "Zusatzprofil duplizieren";
        ProfileSelectionHint.Text = !managed ? "Diese Vorlage ist schreibgeschützt. Für Änderungen eine eigene Kopie anlegen."
            : row is { IsBase: true } ? "Bearbeiten ergibt eine neue Version derselben ID. Eine Variante erhält eine eigene ID und bleibt separat wählbar."
            : "Das Zusatzprofil kann im Projekt mit einem Grundprofil kombiniert werden.";
    }

    private void StartProfileProject_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (ProfilesGrid.SelectedItem is ProfileListRow { IsBase: true } row) StartProjectWithVariant(row);
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void NewProfile_Click(object sender, RoutedEventArgs e)
        => OpenProfileEditor(new ProfileEditingService().CreateCustomer(), true);

    private void NewBaseProfile_Click(object sender, RoutedEventArgs e)
        => OpenProfileEditor(new ProfileEditingService().CreateBase(), true);

    private void ImportBaseProfile_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dialog = new OpenFileDialog
            {
                Title = "Schlüsselwertfreies SieEncode-Grundprofil importieren",
                Filter = "SieEncode-Profil (*.json)|*.json",
                InitialDirectory = Directory.Exists(profileStore.BaseDirectory) ? profileStore.BaseDirectory : null
            };
            if (dialog.ShowDialog(this) != true) return;
            ProfileDefinition profile;
            using (var stream = File.OpenRead(dialog.FileName))
                profile = JsonSerializer.Deserialize<ProfileDefinition>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                    ?? throw new InvalidDataException("Die ausgewählte Profildatei ist leer.");
            if (!string.Equals(profile.Profile.Kind, "base", StringComparison.Ordinal))
                throw new InvalidDataException("Die ausgewählte Datei ist kein Grundprofil (profile.kind muss 'base' sein).");
            var issues = ProfileValidator.Validate(profile);
            if (issues.Count > 0)
                throw new InvalidDataException(string.Join(Environment.NewLine, issues.Select(issue => $"{issue.Code}: {issue.Message}")));
            var digest = ProfileIdentityService.ComputeDigest(profile);
            var expected = ConcurrentFileWriter.Capture(profileStore.GetBasePath(profile.Profile.Id));
            var summary = $"ID: {profile.Profile.Id}\nName: {profile.Profile.Name}\nVersion: {profile.Profile.Version}\nAnwendungen: {profile.Applications.Count}\nFingerabdruck: {digest[..12]}\n\n" +
                (expected.Exists ? "Diese ID ist schon vergeben. Der bisherige Stand wird bei einer Änderung archiviert. " : "") +
                "Bestehende Projekte behalten ihre Profilbindung. Grundprofil importieren?";
            if (MessageBox.Show(this, summary, "Grundprofil kontrolliert importieren", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            var path = profileStore.SaveBase(profile, expected);
            LoadProfiles(profile.Profile.Id);
            RefreshOpenEditorAfterProfileLibraryChange();
            SetStatus("Grundprofil importiert und validiert: " + path);
        }
        catch (JsonException exception)
        {
            var location = exception.LineNumber is long line
                ? $" Fehler in Zeile {line + 1}."
                : string.Empty;
            ShowError(new InvalidDataException(
                "Die ausgewählte Datei kann nicht als SieEncode-Grundprofil gelesen werden. " +
                "Das JSON-Format oder ein enthaltenes Datenfeld ist ungültig." + location +
                " Bitte prüfen Sie die Datei oder wählen Sie eine gültige Profildatei aus.", exception));
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void ImportRfPrjProfile_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dialog = new OpenFileDialog
            {
                Title = "Bestehendes RFiDGear-Projekt schreibgeschützt analysieren",
                Filter = "RFiDGear-Projekte (*.rfPrj)|*.rfPrj",
                InitialDirectory = Directory.Exists(projectsDirectory) ? projectsDirectory : null
            };
            if (dialog.ShowDialog(this) != true) return;
            var importer = new RfPrjProfileImportService();
            var report = importer.Analyze(dialog.FileName, LoadProfileLibrary());
            var reportDirectory = Path.Combine(Path.GetDirectoryName(settingsStore.SettingsPath)!, "reports", "rfprj-import",
                DateTime.Now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture) + "_" + MakeSafeFileName(Path.GetFileNameWithoutExtension(dialog.FileName)));
            var files = importer.SaveReport(report, reportDirectory);
            var window = new RfPrjImportWindow(importer, files) { Owner = this };
            if (window.ShowDialog() == true && window.Proposal is not null)
            {
                SetStatus("rfPrj wurde als noch ungespeicherter, schlüsselwertfreier Profilvorschlag geöffnet.");
                OpenProfileEditor(window.Proposal, true);
            }
            else SetStatus("rfPrj-Analyse abgeschlossen; Importbericht: " + files.TextPath);
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void ImportBaseFromRfPrj_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dialog = new OpenFileDialog
            {
                Title = "RFiDGear-Projekt als Grundprofil schreibgeschützt analysieren",
                Filter = "RFiDGear-Projekte (*.rfPrj)|*.rfPrj",
                InitialDirectory = Directory.Exists(projectsDirectory) ? projectsDirectory : null
            };
            if (dialog.ShowDialog(this) != true) return;
            var importer = new RfPrjProfileImportService();
            var report = importer.Analyze(dialog.FileName, LoadProfileLibrary());
            var reportDirectory = Path.Combine(Path.GetDirectoryName(settingsStore.SettingsPath)!, "reports", "rfprj-base-import",
                DateTime.Now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture) + "_" + MakeSafeFileName(Path.GetFileNameWithoutExtension(dialog.FileName)));
            var files = importer.SaveReport(report, reportDirectory);
            var window = new RfPrjImportWindow(importer, files) { Owner = this };
            if (window.ShowDialog() != true || window.Proposal is null)
            {
                SetStatus("rfPrj-Grundprofilanalyse abgeschlossen; kein Profil importiert: " + files.TextPath);
                return;
            }
            window.Proposal.Profile.Kind = "base";
            var issues = ProfileValidator.Validate(window.Proposal);
            if (issues.Count > 0) throw new InvalidDataException(string.Join(Environment.NewLine, issues.Select(issue => $"{issue.Code}: {issue.Message}")));
            var digest = ProfileIdentityService.ComputeDigest(window.Proposal);
            var expected = ConcurrentFileWriter.Capture(profileStore.GetBasePath(window.Proposal.Profile.Id));
            if (MessageBox.Show(this,
                $"Grundprofil: {window.Proposal.Profile.Name}\nID: {window.Proposal.Profile.Id}\nVersion: {window.Proposal.Profile.Version}\nAnwendungen: {window.Proposal.Applications.Count}\nFingerabdruck: {digest[..12]}\n\n" +
                (expected.Exists ? "Diese ID ist schon vergeben. Der bisherige Stand wird bei einer Änderung archiviert. " : "") +
                "Schlüsselwerte wurden nicht übernommen. Grundprofil jetzt speichern?",
                "rfPrj als Grundprofil übernehmen", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            var path = profileStore.SaveBase(window.Proposal, expected);
            LoadProfiles(window.Proposal.Profile.Id);
            RefreshOpenEditorAfterProfileLibraryChange();
            SetStatus("Grundprofil keywertfrei aus rfPrj abgeleitet: " + path);
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void EditProfile_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (ProfilesGrid.SelectedItem is not ProfileListRow row) throw new InvalidOperationException("Bitte zuerst ein Profil auswählen.");
            if (row.Source != "Verwaltet") throw new InvalidOperationException("Bitte zuerst eine eigene Kopie der schreibgeschützten Vorlage anlegen.");
            OpenProfileEditor(row.RequireCurrent(LoadProfileLibrary()), false);
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void DuplicateProfile_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (ProfilesGrid.SelectedItem is not ProfileListRow row) return;
            var library = LoadProfileLibrary();
            var source = row.RequireCurrent(library);
            var ids = library.Profiles.Select(item => item.Profile.Id);
            var editing = new ProfileEditingService();
            var draft = row.IsBase ? editing.CreateBaseVariantDraft(source, ids) : editing.CreateCloneDraft(source, ids);
            OpenProfileEditor(draft, true, copyDraft: true);
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void ExportProfile_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (ProfilesGrid.SelectedItem is not ProfileListRow row)
                throw new InvalidOperationException("Bitte zuerst ein Profil auswählen.");
            var profile = row.RequireCurrent(LoadProfileLibrary());
            Directory.CreateDirectory(profileStore.UserDirectory);
            var dialog = new SaveFileDialog
            {
                Title = "Keywertfreie Kodiervorschrift exportieren",
                Filter = "Textdatei (*.txt)|*.txt",
                AddExtension = true,
                DefaultExt = ".txt",
                FileName = profile.Profile.Id + "_Kodiervorschrift.txt",
                InitialDirectory = profileStore.UserDirectory
            };
            if (dialog.ShowDialog(this) != true) return;
            var path = new CodingSpecificationService().Export(profile, dialog.FileName);
            SetStatus("Kodiervorschrift exportiert: " + path);
            if (MessageBox.Show(this, "Kodiervorschrift wurde keywertfrei exportiert.\n\n" + path + "\n\nDatei jetzt öffnen?", "Kodiervorschrift", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void OpenProfileEditor(ProfileDefinition profile, bool isNew, bool copyDraft = false)
    {
        var window = new ProfileEditorWindow(profile, profileStore, isNew, copyDraft) { Owner = this };
        if (window.ShowDialog() == true)
        {
            LoadProfiles(window.SavedProfileId);
            RefreshOpenEditorAfterProfileLibraryChange();
            SetStatus("Profil dauerhaft gespeichert: " + window.SavedPath);
        }
    }

    private void ProfileHistory_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (ProfilesGrid.SelectedItem is not ProfileListRow { Source: "Verwaltet" } row) return;
            row.RequireCurrent(LoadProfileLibrary());
            var window = new ProfileHistoryWindow(profileStore, row.Id) { Owner = this };
            if (window.ShowDialog() == true)
            {
                LoadProfiles(row.Id);
                RefreshOpenEditorAfterProfileLibraryChange();
                SetStatus(row.KindLabel + " als neue Version wiederhergestellt: " + window.RestoredPath);
            }
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void ReloadProfiles_Click(object sender, RoutedEventArgs e)
    {
        try { LoadProfiles(); RefreshOpenEditorAfterProfileLibraryChange(); SetStatus("Profilbibliothek neu geladen."); }
        catch (Exception exception) { ShowError(exception); }
    }

    private void RefreshOpenEditorAfterProfileLibraryChange()
    {
        if (editorProject is null || editorLibrary is null) return;
        var library = LoadProfileLibrary();
        var next = library.Compose(editorProject.Profiles.Base, editorProject.Profiles.Customers);
        EnsureKeyFieldsRetained(next);
        var selectedChanged = next.Profiles.Any(profile =>
            ProfileIdentityService.ComputeDigest(profile) != ProfileIdentityService.ComputeDigest(editorLibrary.Get(profile.Profile.Id)));
        var before = JsonSerializer.SerializeToNode(editorProject, ProjectJson.Options);
        ProjectDraftFactory.Synchronize(editorProject, library);
        editorLibrary = library;
        if (selectedChanged)
        {
            editorVaultVerified = false;
            editorKeysPersisted = false;
        }
        var changed = !System.Text.Json.Nodes.JsonNode.DeepEquals(before,
            JsonSerializer.SerializeToNode(editorProject, ProjectJson.Options));
        suppressEditorChanges = true;
        try
        {
            RefreshEditorProfileChoices(library);
            PopulateDynamicEditorFields();
            EditorProfileConflict.Visibility = EditorReloadProfilesButton.Visibility = Visibility.Collapsed;
        }
        finally { suppressEditorChanges = false; }
        SetEditorDirty(editorDirty || changed);
        RefreshProfileBindingStatus();
    }

    private void OpenProfileFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(profileStore.UserDirectory);
            Process.Start(new ProcessStartInfo("explorer.exe", profileStore.UserDirectory) { UseShellExecute = true });
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void OpenBaseProfileFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(profileStore.BaseDirectory);
            Process.Start(new ProcessStartInfo("explorer.exe", profileStore.BaseDirectory) { UseShellExecute = true });
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void OpenProfileHistoryFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(profileStore.HistoryDirectory);
            Process.Start(new ProcessStartInfo("explorer.exe", profileStore.HistoryDirectory) { UseShellExecute = true });
        }
        catch (Exception exception) { ShowError(exception); }
    }
}
