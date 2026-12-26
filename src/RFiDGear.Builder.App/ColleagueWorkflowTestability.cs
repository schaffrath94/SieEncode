using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.App;

public partial class MainWindow
{
    // One workspace and project throughout. No OS interaction, reader or card command.
    private void ColleagueClick(Button button)
    {
        UpdateLayout();
        button.BringIntoView();
        UpdateLayout();
        if (!button.IsVisible || !button.IsEnabled)
            throw new InvalidOperationException($"Bedienweg · Aktion auf {currentPage} nicht erreichbar: {button.Content}");
        TeamUi.Click(button);
        UpdateLayout();
    }

    private void BeginColleagueProject(string root, GroupEnrollmentPackage package, Action provideTestIdentity,
        List<string> checks)
    {
        var local = settingsStore.Load();
        var supplied = local.Profiles.Directory;
        local.Profiles.Directory = Path.Combine(root, "empty-profiles");
        settingsStore.Save(local);
        Show();
        UpdateLayout();
        TeamUi.Check(!settings.ExpertMode && projects.Count == 0 && !profileRows.Any(), "Kein leerer Einstieg.");
        ColleagueClick(HomeNewProjectButton);
        TeamUi.Check(PageSettings.SelectedItem == WorkplaceTab, "Profilordner nicht erreichbar.");
        ProfilesDirectoryText.Text = supplied;
        ProjectsDirectoryText.Text = Path.Combine(root, "shared");
        ColleagueClick(WorkplaceSaveButton);
        ColleagueClick(BackButton);
        TeamUi.Check(currentPage == "Home" && !WorkplaceChanged && profileRows.Count(row => row.IsBase) == 1 &&
            !Directory.Exists(localGroupTrustDirectory), "Ordner und eigener Zugang nicht unabhängig.");
        ColleagueClick(HomeVaultButton);
        TeamUi.Check(PageSettings.SelectedItem == PersonalAccessTab && VaultSetupStatusTitle.Text.Contains("fehlt"),
            "Erster Einstieg zeigt einen fremden Zugang.");
        provideTestIdentity();
        ColleagueClick(RefreshAccessButton);
        TeamUi.Check(VaultRegisterGroupButton.IsVisible && !MembershipDetails.IsVisible, "Registrierung fehlt.");
        VerifyFirstRegistration(this, package);
        ColleagueClick(RefreshAccessButton);
        TeamUi.Check(displayedMemberships.Length == 1 && displayedMemberships[0].LibraryId == package.LibraryId,
            "Testgerät nach Registrierung unbekannt.");
        ColleagueClick(AccessProjectsButton);
        TeamUi.Check(currentPage == "Projects" && ProjectsGrid.Items.Count == 0, "Testbibliothek ist nicht leer.");
        ProjectSearchText.Text = "Projekt noch nicht vorhanden";
        ColleagueClick(ActionFor(PageProjects, "Neues Projekt"));
        checks.Add("Bedienweg · Leerer Start, Testordner und Grundprofil, synthetischer Zugang, signierter Gruppenstand und neuer Entwurf aus der Suche.");
    }

    private void VerifyColleagueHandoff(string path, List<string> checks)
    {
        var hintY = EditorHandoff.TranslatePoint(new Point(), PageEditor).Y;
        TeamUi.Check(EditorHandoff.IsVisible && hintY >= 0 && hintY + EditorHandoff.ActualHeight <= PageEditor.ActualHeight &&
            EditorHandoff.Text.Contains("Projekt schließen") && EditorHandoff.Text.Contains("Zur Kodierstation") &&
            EditorCloseButton.Style == TryFindResource("PrimaryButton"),
            "Nach erfolgreicher Prüfung fehlt der nächste Schritt.");
        ColleagueClick(ActionFor(PageEditor, "Projekt schließen"));
        TeamUi.Check(currentPage == "Projects" && ProjectsGrid.SelectedItem is ProjectCatalogEntry row &&
            row.SourcePath == path && ProjectsGrid.Items.Contains(row), "Gespeichertes Projekt durch Suche verdeckt.");
        var entry = projects.Single();
        TeamUi.Check(!ProjectValidationButton.IsEnabled && ProjectSelectionInfo.Text.Contains("Zur Kodierstation"),
            "Projektprüfung angeboten, obwohl eine geschützte Sitzung fehlt.");
        ColleagueClick(ProjectOpenStationButton);
        TeamUi.Check(currentPage == "Station" && StationIsCurrent && libraryStationBasis?.SourcePath == path &&
            secureOperationalSession is not null && StationProjectName.Text == entry.Name &&
            !StationMasteringStep.IsVisible && !StationRecoveryTransportButton.IsEnabled, "Falsche Stationssitzung.");
        ColleagueClick(StationPreflightButton);
        TeamUi.Check(StationState.Text == "PROJEKT OK" && !StationRecognitionButton.IsEnabled && !TestAnalyzeCardButton.IsEnabled &&
            StationReaderHint.Text.Contains("Ordner und Leser"),
            "Projektprüfung ohne Leser oder Lesersperre fehlt.");
        checks.Add("Bedienweg · Gespeicherte Bibliotheksversionen über die geschützte Station wieder geöffnet und ohne Reader geprüft.");
        var input = FindVisualChild<TextBox>(StationFieldsControl)
            ?? throw new InvalidOperationException("Bedienweg · Kartennummer fehlt.");
        input.BringIntoView();
        UpdateLayout();
        TeamUi.Check(input.IsVisible && input.IsEnabled, "Eingabe nicht erreichbar.");
        input.SetCurrentValue(TextBox.TextProperty, "000123");
        var field = stationFields.Single();
        TeamUi.Check(field.Value == "000123", "Feld der Station nicht mit dem Datensatz verbunden.");
        var session = secureOperationalSession;
        ColleagueClick(NavTestStationButton);
        TestProjectComparisonActions.IsExpanded = true;
        ColleagueClick(TestChooseProjectButton);
        TeamUi.Check(ProjectCompareHint.IsVisible && ProjectValidationButton.IsEnabled, "Rückweg oder Prüfung der geöffneten Sitzung fehlt.");
        TeamUi.Check(!ProjectPreflightPanel.IsVisible && ProjectSelectionInfo.Text.Contains("Vergleich") &&
            ProjectsGrid.ActualHeight >= 114, "Früheres Prüfergebnis überdeckt die Projektauswahl.");
        ColleagueClick(ProjectValidationButton);
        TeamUi.Check(ProjectPreflightPanel.IsVisible && ProjectsGrid.ActualHeight >= 114 &&
            ProjectPreflightNextAction.Text.Contains("Zur Kodierstation"),
            "Die Projektprüfung fordert zum Neuladen einer laufenden Station auf.");
        ProjectSearchText.Text = "Kein Treffer im Test";
        UpdateLayout();
        TeamUi.Check(ProjectsGrid.Items.Count == 0 && selectedProject is null && !ProjectEditButton.IsEnabled &&
            !ProjectOpenStationButton.IsEnabled && !ProjectValidationButton.IsEnabled && !DeleteProjectButton.IsEnabled &&
            !StationIsCurrent && !StationPrepareButton.IsEnabled && !ProjectPreflightPanel.IsVisible &&
            !AcceptanceRunButton.IsEnabled && !AnalysisSelectedButton.IsEnabled && ProjectSelectionInfo.Text.Contains("Kein Treffer") &&
            StatusText.Text == ProjectSelectionInfo.Text,
            "Unsichtbare Auswahl steuert weiterhin Projekt oder Station.");
        ProjectSearchText.Clear();
        TeamUi.Check(ProjectsGrid.SelectedItem is null && selectedProject is null, "Filterwechsel wählt ungefragt ein Projekt.");
        ProjectsGrid.SelectedItem = entry;
        ColleagueClick(BackButton);
        TeamUi.Check(currentPage == "TestStation" && TestProjectComparisonActions.IsExpanded &&
            TestProjectInfo.Text.Contains(entry.Name) && TestReaderHint.Text.Contains("Ordner und Leser") && !TestProjectRecognitionButton.IsEnabled, "Prüfvorlage nicht wiederhergestellt.");
        ColleagueClick(NavStationButton);
        TeamUi.Check(StationIsCurrent && ReferenceEquals(session, secureOperationalSession) &&
            stationFields.Single() == field && field.Value == "000123" && preparedSession is null &&
            operationSession is null && codingLaunch is null, "Station bei der Rückkehr verändert oder Kartenaktion ausgelöst.");
        ColleagueClick(NavProjectsButton);
        ProjectMoreActions.IsExpanded = true;
        UpdateLayout();
        TeamUi.Check(ProjectReloadStationButton.IsVisible && ProjectReloadStationButton.IsEnabled,
            "Das ausdrückliche Neuladen ist nicht erreichbar.");
        ProjectMoreActions.IsExpanded = false;
        ColleagueClick(ProjectOpenStationButton);
        TeamUi.Check(ReferenceEquals(session, secureOperationalSession) && field == stationFields.Single() &&
            field.Value == "000123", "Zur Kodierstation verwirft den begonnenen Datensatz.");
        ColleagueClick(NavProjectsButton);
        ColleagueClick(ProjectEditButton);
        TeamUi.Check(editorSourcePath == path && editorProject?.Project.KeyLibrary is not null,
            "Ursprüngliches Bibliotheksprojekt nicht wieder geöffnet.");
        checks.Add("Bedienweg · Prüfvorlage, Suche ohne Treffer, erneute Auswahl und Rückkehr. Stationswert und Sitzung erhalten, kein Kartenvorgang.");
    }

    private void VerifyPersonalColleagueProject(string root, X509Certificate2 device, List<string> checks)
    {
        IReadOnlyList<WindowsVaultIdentity> Identities() =>
            [new("Schulung", CertificateVaultService.Fingerprint(device), new X509Certificate2(device))];
        var screen = App.CreateIsolatedTestWindow("Home", root, Identities);
        var store = screen.settingsStore;
        var trustDirectory = screen.localGroupTrustDirectory;
        string path;
        string vault;
        FileRevision saved;
        FileRevision secured;
        try
        {
            ShowScreen();
            screen.ColleagueClick(screen.HomeNewProjectButton);
            screen.EditorProjectName.Text = "Eigenes Testprojekt";
            screen.ColleagueClick(screen.EditorGenerateKeysButton);
            screen.ColleagueClick(screen.EditorSaveButton);
            path = screen.editorSourcePath;
            vault = ProjectKeyVault.GetPath(path);
            saved = ConcurrentFileWriter.Capture(path);
            TeamUi.Check(screen.HasUnsavedEditorKeys && !screen.EditorBuildButton.IsEnabled &&
                screen.StatusText.Text.Contains("noch im Vault") &&
                !File.Exists(vault) && screen.selectedProject?.CanOpenStation == false, "Zwischenspeichern ist keine Freigabe.");
            screen.GrantSyntheticDevice();
            secured = ConcurrentFileWriter.Capture(vault);
            TeamUi.Check(secured.Exists && screen.editorVaultVerified && !screen.HasUnsavedEditorKeys &&
                screen.selectedProject is { CanOpenStation: true, HasVault: true, HasLibraryBinding: false } &&
                screen.EditorBuildButton.IsEnabled && ConcurrentFileWriter.Capture(path) == saved,
                "Freigabe und Bibliothekszeile sind nicht auf demselben Stand.");
            screen.ColleagueClick(screen.EditorBuildButton);
            TeamUi.Check(screen.EditorValidation.Text.Contains("SICHERER BUILD OK") &&
                screen.EditorHandoff.IsVisible && screen.EditorHandoff.Text.Contains("Projekt schließen") &&
                !Directory.EnumerateFiles(screen.projectsDirectory, "*.rfPrj", SearchOption.AllDirectories).Any(),
                "Persönlicher Prüfbuild oder Hinweis zum Wechsel in die Station fehlt.");
            screen.ColleagueClick(screen.EditorCloseButton);
            checks.Add("Bedienweg · Eigener Entwurf, neue Testschlüssel, ausdrückliche Empfängerauswahl, Vault und temporärer Prüfbuild im Standardmodus.");
        }
        finally { CloseScreen(); }

        // Recreate the window against the same saved files without reseeding the settings or the profile.
        screen = new MainWindow("Home", store, trustDirectory, Identities, detectBundledRuntime: false);
        string session;
        try
        {
            ShowScreen();
            screen.ColleagueClick(screen.HomeChooseProjectButton);
            screen.ProjectSearchText.Text = "Eigenes";
            screen.ProjectsGrid.SelectedItem = screen.ProjectsGrid.Items.OfType<ProjectCatalogEntry>().Single();
            screen.ColleagueClick(screen.ProjectEditButton);
            TeamUi.Check(screen.editorSourcePath == path && !screen.editorVaultVerified && !screen.EditorBuildButton.IsEnabled,
                "Neues Studiofenster hat die vorige Sitzung übernommen.");
            screen.ColleagueClick(screen.EditorUnlockVaultButton);
            TeamUi.Check(screen.editorVaultVerified && screen.EditorBuildButton.IsEnabled &&
                screen.editorVaultVersion == KeyVaultService.CertificateVersion, "Entsperren mit dem Testgerät fehlgeschlagen.");
            screen.ColleagueClick(screen.EditorCloseButton);
            screen.ColleagueClick(screen.ProjectOpenStationButton);
            screen.ColleagueClick(screen.StationPreflightButton);
            session = screen.secureOperationalSession!.SessionDirectory;
            TeamUi.Check(screen.StationIsCurrent && screen.StationState.Text == "PROJEKT OK" &&
                screen.libraryStationBasis is null && screen.preparedSession is null && screen.operationSession is null &&
                screen.ProjectSearchText.Text == "Eigenes", "Projektprüfung nach Wiederöffnen oder passende Suche verloren.");
        }
        finally { CloseScreen(); }
        TeamUi.Check(!Directory.Exists(session) && ConcurrentFileWriter.Capture(vault) == secured &&
            ConcurrentFileWriter.Capture(path) == saved, "Sitzung nicht aufgeräumt oder Projekt und Vault verändert.");
        checks.Add("Bedienweg · Zweites Studiofenster mit gespeicherten Testpfaden. Über das Testgerät entsperrt, Projekt geprüft und temporäre Sitzung beim Schließen entfernt.");

        void ShowScreen()
        {
            screen.Owner = this;
            screen.loadEditorVaultIdentities = Identities;
            screen.projectLibrarySources = () => [];
            screen.ShowActivated = screen.ShowInTaskbar = false;
            screen.Opacity = 0;
            screen.Width = screen.MinWidth;
            screen.Height = screen.MinHeight;
            screen.Show();
            screen.UpdateLayout();
        }

        void CloseScreen()
        {
            screen.ClearEditor();
            screen.Close();
        }
    }

    private void GrantSyntheticDevice()
    {
        Exception? failure = null;
        var handled = false;
        var work = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (OwnedWindows.OfType<VaultAccessWindow>().SingleOrDefault() is not { } dialog) return;
            try
            {
                dialog.Opacity = 0;
                var recipients = DescendantsAndSelf(dialog).OfType<ListBox>().Single();
                TeamUi.Check(recipients.Items.Count == 0, "Persönlicher Empfänger ungefragt übernommen.");
                TeamUi.Click(ActionFor(dialog, "Zur Empfängerliste hinzufügen"));
                TeamUi.Check(recipients.Items.Count == 1, "Testempfänger fehlt.");
                var testPhrase = Convert.ToBase64String(RandomNumberGenerator.GetBytes(36));
                KeyVaultService.ValidateNewPassphrase(testPhrase);
                foreach (var box in DescendantsAndSelf(dialog).OfType<PasswordBox>()) box.Password = testPhrase;
                TeamUi.Click(ActionFor(dialog, "Vault sicher freigeben"));
                handled = true;
            }
            catch (Exception ex) { failure = ex; }
            finally { if (dialog.IsVisible) dialog.Close(); }
        }));
        try { ColleagueClick(EditorManageVaultAccessButton); }
        finally { work.Abort(); }
        if (failure is not null) throw failure;
        TeamUi.Check(handled, "Dialog für die persönliche Projektfreigabe fehlt.");
    }
}
