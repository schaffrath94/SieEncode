using System.IO;
using System.Windows;
using System.Windows.Controls;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;
using RFiDGear.Builder.Runtime;

namespace RFiDGear.Builder.App;

public partial class MainWindow
{
    private void VerifyWorkspaceEntry(string root, List<string> checks)
    {
        var screen = App.CreateIsolatedTestWindow("Home", root, () => []);
        screen.Owner = this;
        screen.ShowActivated = screen.ShowInTaskbar = false;
        screen.Opacity = 0;
        screen.Width = screen.MinWidth;
        screen.Height = screen.MinHeight;
        try
        {
            screen.Show();
            screen.UpdateLayout();
            screen.ExerciseWorkspaceEntry(root, checks);
            VerifyUnavailableWorkplace(Path.Combine(root, "unavailable"), checks);
        }
        finally
        {
            screen.RestoreWorkplaceFields();
            screen.ClearEditor();
            screen.Close();
        }
    }

    private void VerifyUnavailableWorkplace(string root, List<string> checks)
    {
        var screen = App.CreateIsolatedTestWindow("Home", root, () => []);
        screen.Owner = this;
        screen.ShowActivated = screen.ShowInTaskbar = false;
        screen.Opacity = 0;
        var local = screen.settingsStore.Load();
        var originalProfiles = local.Profiles.Directory;
        var originalBackup = local.VaultBackup.Directory;
        // A file as a parent simulates an inaccessible share. No network or reader.
        local.Profiles.Directory = Path.Combine(screen.settingsStore.SettingsPath, "profiles");
        local.VaultBackup.Directory = Path.Combine(screen.settingsStore.SettingsPath, "backup");
        var marker = Path.Combine(root, "removed.exe");
        File.WriteAllText(marker, "synthetic");
        local.RFiDGear.ExecutablePath = marker;
        screen.settingsStore.Save(local, createProjectsDirectory: false);
        File.Move(marker, marker + ".fixture");
        var snapshot = ConcurrentFileWriter.Capture(screen.settingsStore.SettingsPath);
        try
        {
            screen.Show();
            screen.UpdateLayout();
            TeamUi.Click(screen.HomeWorkplaceButton);
            screen.UpdateLayout();
            if (!screen.WorkplaceFolderProblem.IsVisible || !screen.WorkplaceBackup.IsExpanded ||
                screen.ProfilesDirectoryText.Text != local.Profiles.Directory || screen.VaultBackupDirectoryText.Text != local.VaultBackup.Directory ||
                screen.OpenRFiDGearSettingsButton.IsEnabled || screen.WorkplaceChanged)
                throw new InvalidOperationException("Nicht erreichbare Arbeitsplatzpfade wurden verdeckt oder ersetzt.");
            if (screen.settings.RFiDGear.ExecutablePath != "" || screen.RFiDGearExecutableText.Text != "" ||
                !screen.RFiDGearExecutableText.IsReadOnly || screen.TestAnalyzeCardButton.IsEnabled ||
                ConcurrentFileWriter.Capture(screen.settingsStore.SettingsPath) != snapshot)
                throw new InvalidOperationException("Alter Programmpfad wurde aktiviert oder beim Start überschrieben.");
            // A file in place of a directory still has to fail the save and restore the old UI mode.
            var projects = screen.settings.Projects.Directory;
            screen.settings.Projects.Directory = screen.settingsStore.SettingsPath;
            screen.ExpertModeToggle.IsChecked = true;
            screen.settings.Projects.Directory = projects;
            if (screen.settings.ExpertMode || screen.ExpertModeToggle.IsChecked == true ||
                screen.TestMaintenanceActions.Visibility != Visibility.Collapsed || ConcurrentFileWriter.Capture(screen.settingsStore.SettingsPath) != snapshot)
                throw new InvalidOperationException("Fehlgeschlagener Ansichtswechsel verändert Modus oder Einstellungen.");
            screen.ProfilesDirectoryText.Text = originalProfiles;
            screen.VaultBackupDirectoryText.Text = originalBackup;
            screen.RFiDGearExecutableText.Text = "";
            TeamUi.Click(screen.WorkplaceSaveButton);
            if (screen.WorkplaceChanged || screen.WorkplaceFolderProblem.IsVisible ||
                screen.settingsStore.Load().Profiles.Directory != originalProfiles || !Directory.Exists(originalBackup))
                throw new InvalidOperationException("Arbeitsplatz konnte nach Pfadfehlern nicht wiederhergestellt werden.");
            checks.Add("Einstieg · Nicht erreichbare Profil- und Sicherungsordner sichtbar. Alter EXE-Pfad ignoriert, Modus bei Speicherfehler beibehalten. Korrektur gespeichert.");
        }
        finally
        {
            screen.RestoreWorkplaceFields();
            screen.Close();
        }
    }

    private void ExerciseWorkspaceEntry(string root, List<string> checks)
    {
        static void Check(bool success, string reason)
        {
            if (!success) throw new InvalidOperationException("Einstieg · " + reason);
        }

        void Click(Button button)
        {
            UpdateLayout();
            Check(button.IsVisible && button.IsEnabled, button.Name + " nicht erreichbar.");
            TeamUi.Click(button);
            UpdateLayout();
        }

        void ReviewStation(string state)
        {
            var directory = Environment.GetEnvironmentVariable("SIEENCODE_UI_REVIEW_DIRECTORY");
            if (string.IsNullOrWhiteSpace(directory)) return;
            Directory.CreateDirectory(directory);
            UpdateLayout();
            SaveWorkspaceReview(directory, $"Station-Original-{state}.png");
        }

        void CheckHome(Button action)
        {
            var primary = DescendantsAndSelf(PageHome).OfType<Button>()
                .Where(b => b.IsVisible && b.Style == TryFindResource("PrimaryButton")).ToArray();
            Check(currentPage == "Home" && primary.Length == 1 && primary[0] == action && action.IsEnabled,
                "Falsche Empfehlung. Erwartet " + action.Name + ", gefunden " + string.Join(", ", primary.Select(b => b.Name)));
            Check(HomeChooseProjectButton.IsVisible && HomeAnalyzeCardButton.IsVisible && HomeWorkplaceButton.IsVisible &&
                HomeStationButton.IsVisible != HomeLoadStationButton.IsVisible, "Einstiege fehlen oder sind doppelt.");
        }

        CheckHome(HomeNewProjectButton);
        Check(AppBrandIcon.Source is not null && AppBrandIcon.IsVisible, "Kennzeichen der Anwendung fehlt.");
        Check(!BackButton.IsEnabled && PageHome.ScrollableHeight < 1 && !HomeDraftPanel.IsVisible &&
            !HomeRFiDGearState.Text.Contains("Bereit"), "Erster Start bei Mindestgröße nicht eindeutig.");
        var tour = new TutorialWindow(OpenTutorialArea, "Station")
        {
            Owner = this, ShowActivated = false, ShowInTaskbar = false, Opacity = 0
        };
        try
        {
            tour.Width = tour.MinWidth;
            tour.Height = tour.MinHeight;
            tour.Show();
            tour.UpdateLayout();
            Check(tour.StepBody.Text.Contains("Daten lokal prüfen (Enter)") &&
                tour.StepSafety.Text.Contains(LocalPreviewTitle), "Tour nennt eine nicht verfügbare Stationsaktion.");
            for (var index = 0; index < tour.StepsList.Items.Count; index++)
            {
                tour.StepsList.SelectedIndex = index;
                tour.UpdateLayout();
                Check(tour.OpenAreaButton.IsVisible && tour.OpenAreaButton.TranslatePoint(
                          new Point(0, tour.OpenAreaButton.ActualHeight), tour).Y < tour.ActualHeight &&
                    tour.StepTitle.ActualHeight > 0 && tour.StepSafety.ActualHeight > 0 && tour.StepScroll.ViewportHeight > 100 &&
                    !tour.StepBody.Text.Contains("Kodierung ausdrücklich starten"), "Tour verdeckt Hinweise oder Aktionen.");
            }
            tour.StepsList.SelectedIndex = 1;
            TeamUi.Click(tour.OpenAreaButton);
            UpdateLayout();
            Check(currentPage == "Settings" && PageSettings.SelectedItem == WorkplaceTab, "Tour öffnet falschen Reiter.");
        }
        finally { if (tour.IsVisible) tour.Close(); }
        Click(BackButton);
        OpenTutorialArea(nameof(PersonalAccessTab));
        Check(currentPage == "Settings" && PageSettings.SelectedItem == PersonalAccessTab, "Tour öffnet nicht den persönlichen Zugang.");
        Click(BackButton);
        checks.Add("Hilfe und Tour · Zwölf Schritte bei Mindestgröße, lokale Stationsprüfung und direkte Einstiege in beide Einstellungen.");
        Click(HomeAnalyzeCardButton);
        Check(currentPage == "TestStation" && !TestProjectComparisonActions.IsExpanded && operationSession is null,
            "Analyse-Einstieg führt nicht zur unabhängigen Untersuchung.");
        Click(BackButton);
        Click(HomeStationButton);
        Check(currentPage == "Station" && stationProject is null && preparedSession is null, "Station startet einen Auftrag.");
        Click(BackButton);
        checks.Add("Einstieg · Drei Aufgaben bei Mindestgröße. Stationsnavigation ohne Projekt, Leserstart oder Schreibaktion.");

        Click(HomeWorkplaceButton);
        Check(PageSettings.SelectedItem == WorkplaceTab && Breadcrumb.Text == "Ordner und Leser" &&
            !WorkplaceSaveButton.IsEnabled && !WorkplaceRevertButton.IsEnabled && !OpenRFiDGearSettingsButton.IsEnabled &&
            WorkplaceReaderCheckButton.IsVisible && RFiDGearExecutableText.IsReadOnly &&
            WorkplaceReaderCheckButton.TranslatePoint(new Point(0, WorkplaceReaderCheckButton.ActualHeight), WorkplaceScroll).Y <= WorkplaceScroll.ViewportHeight,
            "Arbeitsplatz ohne Laufzeit bietet eine falsche Aktion an.");
        var original = WorkplaceInputs();
        var before = ConcurrentFileWriter.Capture(settingsStore.SettingsPath);
        var newFolder = Path.Combine(root, "Team");
        ProjectsDirectoryText.Text = newFolder;
        Check(WorkplaceChanged && WorkplaceSaveButton.IsEnabled && !WorkplaceReloadButton.IsEnabled,
            "Vorgemerkter Ordner kann vorzeitig neu geladen werden.");
        Click(NavHomeButton);
        CheckHome(HomeWorkplaceButton);
        Click(HomeVaultButton);
        Check(PageSettings.SelectedItem == PersonalAccessTab && InitializeTeamVaultButton.IsVisible,
            "Persönlicher Direkteinstieg öffnet den falschen Reiter.");
        Click(BackButton);
        Check(BackButton.ToolTip?.ToString()?.Contains("Ordner und Leser") == true, "Rückweg zum Arbeitsplatz fehlt.");
        Click(BackButton);
        Check(PageSettings.SelectedItem == WorkplaceTab && ProjectsDirectoryText.Text == newFolder &&
            !Directory.Exists(newFolder) && ConcurrentFileWriter.Capture(settingsStore.SettingsPath) == before,
            "Zurück hat einen älteren Einstellungsbesuch oder die Eingabe verloren.");
        PageSettings.SelectedItem = TeamManagementTab;
        Click(NavHelpButton);
        Click(NavSettingsButton);
        Check(PageSettings.SelectedItem == TeamManagementTab && Breadcrumb.Text == "Verwaltung und Recovery" &&
            TeamAdminButton.IsVisible && TeamDelegateButton.IsVisible && !TeamRecoveryOptions.IsExpanded,
            "Letzte Einstellungsseite oder Überschrift nicht erhalten.");
        PageSettings.SelectedItem = WorkplaceTab;
        Click(WorkplaceRevertButton);
        Check(WorkplaceInputs() == original && !WorkplaceChanged && !Directory.Exists(newFolder),
            "Zurücksetzen schreibt Ordner oder verliert die ursprünglichen Einstellungen.");
        checks.Add("Einstieg · Direktwahl, letzter Reiter und Zurück über zwei unterschiedliche Einstellungsbesuche. Eingaben bleiben bis zur Entscheidung erhalten.");

        // A non-executable file exercises the passive preview path only.
        var marker = Path.Combine(root, "preview.exe");
        File.WriteAllText(marker, "synthetic");
        var homeRuntime = HomeRFiDGearState.Text;
        PreviewRuntime(marker);
        Check(RuntimeChanged && RFiDGearVersionText.Text.StartsWith("Vorschau", StringComparison.Ordinal) &&
            rfidgearCapabilities is null && stationReader is null && HomeRFiDGearState.Text == homeRuntime &&
            !TestAnalyzeCardButton.IsEnabled && !OpenRFiDGearSettingsButton.IsEnabled && !WorkplaceReaderCheckButton.IsEnabled,
            "Vorschau verändert den aktiven Laufzeit- oder Leserstand.");
        RFiDGearExecutableText.Text = Path.Combine(root, "missing.exe");
        Click(WorkplaceSaveButton);
        Check(WorkplaceChanged && workplaceError is not null && ConcurrentFileWriter.Capture(settingsStore.SettingsPath) == before &&
            settings.RFiDGear.ExecutablePath == original.Runtime && rfidgearCapabilities is null,
            "Fehlgeschlagene Übernahme ersetzt die aktive Programmdatei.");
        Click(WorkplaceRevertButton);
        var invalidProfiles = Directory.CreateDirectory(Path.Combine(root, "invalid-profiles"));
        File.WriteAllText(Path.Combine(invalidProfiles.FullName, "base"), "synthetic");
        ProfilesDirectoryText.Text = invalidProfiles.FullName;
        Click(WorkplaceSaveButton);
        Check(workplaceError is not null && ConcurrentFileWriter.Capture(settingsStore.SettingsPath) == before,
            "Unbrauchbarer Profil-Unterordner wurde übernommen.");
        Click(WorkplaceRevertButton);
        checks.Add("Einstieg · Vorschau getrennt, ungültige Programmdatei und Profil-Unterordner abgewiesen. Kein Programm gestartet.");

        // Synthetic capability and reader metadata only. Never invoke either placeholder.
        var active = Path.Combine(root, "active.exe");
        File.WriteAllText(active, "synthetic");
        settings.RFiDGear.ExecutablePath = active;
        var activeReport = new RFiDGearCapabilityReport(active, new(active, null, null, false), [],
            [new RFiDGearCapability(RFiDGearCapabilityId.CustomProjectFile, "Projekt", RFiDGearCapabilityState.Available, "synthetic")]);
        rfidgearCapabilities = activeReport;
        stationReader = new("", true, "Testleser", "", "", true, null);
        DisplaySavedWorkplace();
        WorkplaceRuntime.IsExpanded = false;
        PresentActiveReader();
        UpdateLayout();
        Check(OpenRFiDGearSettingsButton.IsVisible && OpenRFiDGearSettingsButton.IsEnabled &&
            WorkplaceReaderCheckButton.IsEnabled && RFiDGearReaderText.Text.Contains("ungeprüft") &&
            HomeRFiDGearState.Text.Contains("Testleser") && HomeRFiDGearState.Text.Contains("ungeprüft"),
            "Reader-Einstellung wird als Verbindungsnachweis angezeigt.");
        PreviewRuntime(marker);
        Check(ReferenceEquals(rfidgearCapabilities, activeReport) && stationReader?.Provider == "Testleser" &&
            RuntimeChanged && !OpenRFiDGearSettingsButton.IsEnabled && !TestAnalyzeCardButton.IsEnabled,
            "Aktiver Leser oder die Laufzeit wurde durch eine Vorschau ersetzt.");
        Click(WorkplaceRevertButton);
        Check(OpenRFiDGearSettingsButton.IsEnabled && WorkplaceInputs().Runtime == active,
            "Gespeicherte Laufzeit nach Abbruch nicht wieder erreichbar.");
        settings.RFiDGear.ExecutablePath = original.Runtime;
        DisplaySavedWorkplace();
        UpdateRFiDGearVersion();
        checks.Add("Einstieg · Gespeicherter Testleser ohne Verbindungsnachweis, zweite Programmdatei nur als Vorschau. Kein Readerprozess.");

        ProfilesDirectoryText.Text = Path.Combine(root, "empty-profiles");
        Click(WorkplaceSaveButton);
        Click(NavHomeButton);
        CheckHome(HomeWorkplaceButton);
        Check(HomePilotProjectState.Text.Contains("Profilordner") && !profileRows.Any(row => row.IsBase),
            "Fehlendes Grundprofil bleibt auf der Startseite ohne Hinweis.");
        Click(HomeNewProjectButton);
        Check(PageSettings.SelectedItem == WorkplaceTab && WorkplaceProfileHint.Text.Contains("Grundprofil"),
            "Neues Projekt führt nicht zum benötigten Profilordner.");
        ProfilesDirectoryText.Text = original.Profiles;
        Click(WorkplaceSaveButton);
        Check(profileRows.Any(row => row.IsBase) && !WorkplaceChanged, "Grundprofil fehlt nach der Korrektur des Ordners.");
        checks.Add("Einstieg · Start ohne Grundprofil, direkter Weg zur Ordnerwahl und Rückkehr zum konfigurierten Testprofil.");

        ProjectsDirectoryText.Text = newFolder;
        ExpertModeToggle.IsChecked = true;
        UpdateLayout();
        Check(settingsStore.Load().Projects.Directory == original.Projects && WorkplaceChanged &&
            SettingsCapabilityDetails.Visibility == Visibility.Visible, "Ansichtswechsel übernimmt Eingaben oder versteckt den Nachweis.");
        ExpertModeToggle.IsChecked = false;
        Click(WorkplaceSaveButton);
        Check(!WorkplaceChanged && !WorkplaceSaveButton.IsEnabled && Directory.Exists(newFolder) &&
            projectsDirectory == newFolder && settingsStore.Load().Projects.Directory == newFolder,
            "Explizites Speichern des neuen Ordners fehlt.");
        var shells = TaskShellLibrary.Load(Path.Combine(AppContext.BaseDirectory, "assets", "task-shells"));
        BuildFixtureProject("Schulung", Path.Combine(projectsDirectory, "Schulung.project.json"),
            projectsDirectory, LoadProfileLibrary(), shells);
        Click(WorkplaceReloadButton);
        Click(NavHomeButton);
        CheckHome(HomeChooseProjectButton);
        Click(HomeChooseProjectButton);
        ProjectsGrid.SelectedItem = projects.Single();
        Click(NavHomeButton);
        CheckHome(HomeLoadStationButton);
        Click(HomeLoadStationButton);
        Check(currentPage == "Station" && StationIsCurrent && preparedSession is null && operationSession is null,
            "Ausgewählter Auftrag wurde nicht ausschließlich geladen.");
        var field = stationFields.Single();
        field.Value = "000123";
        Click(NavHomeButton);
        CheckHome(HomeStationButton);
        Click(HomeStationButton);
        Check(field == stationFields.Single() && field.Value == "000123", "Stationsrückkehr lädt den Auftrag ein zweites Mal.");
        checks.Add("Einstieg · Ordner bewusst gespeichert und neu geladen. Ausgewähltes Projekt direkt geladen, Stationswerte bei Rückkehr erhalten.");

        Check(!detectInstalledHost && !StationRecognitionButton.IsEnabled && !TestAnalyzeCardButton.IsEnabled,
            "Ein isoliertes Fenster darf keinen echten Reader verwenden.");
        syntheticReaderImage = active;
        var requests = 0;
        var pending = new TaskCompletionSource<OfficialReaderScan>();
        syntheticReaderScan = receive =>
        {
            Check(!TestAnalyzeCardButton.IsEnabled && !StationRecognitionButton.IsEnabled && !QuickStartCodingButton.IsEnabled &&
                !StationMasteringAutoButton.IsEnabled && !StationStartAutoModeButton.IsEnabled,
                "Gleichzeitiger Start während der Readerabfrage möglich.");
            requests++;
            Check((receive is not null) == (requests is 2 or 3 or 4), "UID-Anzeige außerhalb der Kartenanalyse angefordert.");
            return requests switch
            {
                1 => Task.FromResult(new OfficialReaderScan(OfficialReaderState.OneCard, 0x5000)),
                2 => Task.FromResult(new OfficialReaderScan(OfficialReaderState.NoCard)),
                3 => Task.FromResult(new OfficialReaderScan(OfficialReaderState.MultipleCards)),
                5 => pending.Task,
                6 => Task.FromResult(new OfficialReaderScan(OfficialReaderState.NoReader)),
                7 => Task.FromResult(new OfficialReaderScan(OfficialReaderState.ReadFailed)),
                8 => Task.FromResult(new OfficialReaderScan(OfficialReaderState.OneCard, 0x5000)),
                _ => Task.FromException<OfficialReaderScan>(new IOException("private-fixture"))
            };
        };
        try
        {
            settings.RFiDGear.ExecutablePath = DiscoverInstalledHost();
            DisplaySavedWorkplace();
            UpdateRFiDGearVersion();
            RefreshOperationButtons();
            Check(LoadStation(stationSource!), "Projekt für die separate Station nicht geladen.");
            field = stationFields.Single();
            field.Value = "000123";
            UpdateLayout();
            var input = FindVisualChild<TextBox>(StationFieldsControl)!;
            var bottom = StationPrepareButton.TranslatePoint(new Point(0, StationPrepareButton.ActualHeight), StationScroll).Y;
            Check(input is { IsVisible: true, IsEnabled: true, IsReadOnly: false } && input.Text == field.Value &&
                StationPrepareButton.Style == FindResource("PrimaryButton") && bottom <= StationScroll.ViewportHeight &&
                StationCardStep.TranslatePoint(new Point(), StationScroll).Y > bottom && StationWriteNotice.IsVisible &&
                !StationReaderSetupButton.IsVisible && !StationOptions.IsVisible, "Lokaler erster Schritt bei Mindestgröße fehlt.");
            ReviewStation("normal");
            RejectOfficialInstallation("Bitte den gemeinsamen Erweiterungsordner prüfen.");
            WorkplaceRuntime.IsExpanded = false;
            UpdateRFiDGearVersion(); // Rediscovery of a path is not a successful inspection.
            RefreshOperationButtons();
            Check(RFiDGearReaderText.Text.Contains("Erweiterungsordner") && RFiDGearReaderText.Text.Contains("Installation prüfen") &&
                !OpenRFiDGearSettingsButton.IsEnabled && WorkplaceReaderCheckButton.IsEnabled &&
                !StationRecognitionButton.IsEnabled && !TestAnalyzeCardButton.IsEnabled && requests == 0,
                "Paketfehler nicht sichtbar oder Readerabfrage nach Ablehnung verfügbar.");
            Check(StationReaderSetupButton.IsVisible && StationPrepareButton.IsEnabled &&
                !StationRecognitionButton.IsVisible, "Fehlende Installation blockiert die lokale Prüfung oder zeigt keinen Ausweg.");
            Click(StationReaderSetupButton);
            Check(PageSettings.SelectedItem == WorkplaceTab, "Defekte Installation führt nicht zur Einrichtung.");
            Click(BackButton);
            Click(StationPrepareButton);
            Check(StationState.Text == LocalPreviewTitle && field.Value == "000123" && requests == 0,
                "Rückkehr zur lokalen Prüfung hat die Eingaben verloren oder eine Readeranfrage ausgelöst.");
            ReviewStation("ohne-reader");
            ShowOfficialInstallation(new OfficialBridgeFiles("2.3.0", 149, 0, "test", "empty"));
            RefreshOperationButtons();
            Check(RFiDGearReaderText.Text.Contains("2.3.0 geprüft") &&
                StationRecognitionButton.IsEnabled && TestAnalyzeCardButton.IsEnabled && requests == 0 &&
                !StationStartAutoModeButton.IsEnabled && field.Value == "000123",
                "Erneute Paketprüfung hat Readerzugriff, Schreibsperre oder Eingaben falsch übernommen.");
            checks.Add("Installation · Ablehnungsgrund, Sperre und erneute Dateiprüfung ohne Programmstart.");
            ExpertModeToggle.IsChecked = true;
            StationProjectMoreActions.IsExpanded = true;
            UpdateLayout();
            Check(StationPreviewPlanButton.IsVisible && StationPreviewPlanButton.IsEnabled &&
                StationOperationInfo.IsVisible && StationOperationInfo.Text.Contains("freier Speicher unbekannt") &&
                !StationDetailedPreflight.IsVisible && !StationAdvancedCardActions.IsVisible && !StationOpenRFiDGearButton.IsVisible,
                "Expertenansicht vermischt den Prüfumfang mit nicht belegten Kartenfunktionen.");
            ReviewStation("experte");
            StationProjectMoreActions.IsExpanded = false;
            ExpertModeToggle.IsChecked = false;
            var stored = ConcurrentFileWriter.Capture(settingsStore.SettingsPath);
            Click(StationPreflightButton);
            Check(StationGuidanceTitle.Text == "PROJEKT LOKAL GEPRÜFT" && StationWriteNotice.IsVisible &&
                StationPrepareButton.Style == FindResource("PrimaryButton"), "Projektprüfung bietet keine lokale Fortsetzung.");
            checks.Add("Kodierstation · Eingabe vor Reader, lokaler Weg ohne Installation, Rückkehr mit Eingaben und Expertenumfang.");
            string[] Snapshot() => Directory.EnumerateFiles(sessionDefinition!.ProjectDirectory, "*", SearchOption.AllDirectories)
                .Select(p => p + ":" + File.GetLastWriteTimeUtc(p).Ticks + ":" + new FileInfo(p).Length)
                .Order(StringComparer.Ordinal).ToArray();
            var beforePreview = Snapshot();
            Check(StationPrepareButton.Content.ToString()!.Contains("Daten lokal prüfen") &&
                !StationMasteringStep.IsVisible && !StationOpenRFiDGearButton.IsVisible, "Alte Stationswege angeboten.");
            Click(StationPrepareButton);
            Check(StationState.Text == LocalPreviewTitle && preparedSession is null && seriesService is null &&
                beforePreview.SequenceEqual(Snapshot()) && !StationStartAutoModeButton.IsEnabled && requests == 0,
                "Lokale Vorschau hat den Ordner geändert, eine Nummer belegt oder den Reader abgefragt.");
            field.Value = "000124";
            Check(StationState.Text != LocalPreviewTitle && !StatusText.Text.Contains("lokal geprüft"),
                "Die Eingabeänderung lässt ein altes Prüfergebnis stehen.");
            field.Value = "AB12";
            Click(StationPrepareButton);
            Check(StationGuidanceTitle.Text == "EINGABE UNGÜLTIG" && StationGuidanceExplanation.Text.Contains("Ziffern") &&
                !StationGuidanceExplanation.Text.Contains("AB12") && !StationStartAutoModeButton.IsEnabled,
                "Eingabefehler ohne Korrekturhinweis oder mit echtem Feldwert.");
            ReviewStation("eingabefehler");
            field.Value = "000123";
            Click(StationPrepareButton);
            Check(StationState.Text == LocalPreviewTitle, "Nach Eingabefehler keine lokale Wiederholung.");
            CheckStationSeriesPreview(root, field, input!, Click, ReviewStation, checks);
            Check(StationState.Text == LocalPreviewTitle && beforePreview.SequenceEqual(Snapshot()) && requests == 0 &&
                preparedSession is null && seriesService is null, "Serie hat Dateien, Reader oder Nummern verändert.");
            checks.Add("Datensatz lokal geprüft · keine Bereitstellung, keine Nummer, kein Reader, keine alten Ergebnisse.");
            Click(StationRecognitionButton);
            Check(requests == 1 && StationState.Text == LocalPreviewTitle &&
                StationCardStepExplanation.Text.Contains("EINE KARTE ERKANNT") &&
                StationCardStepExplanation.Text.Contains("5000") && StationWriteNotice.IsVisible &&
                TestInspectionSummary.Text.Contains("unbekannt") && !StationMasteringAutoButton.IsEnabled &&
                !StationApplicationAcceptanceButton.IsEnabled && !StationRecoveryTransportButton.IsEnabled &&
                !StationStartAutoModeButton.IsEnabled && !StationOpenRFiDGearButton.IsEnabled &&
                operationSession is null && lastCardRecognitionReport is null && field.Value == "000123",
                "Readerabfrage hat eine Inventur oder Schreibfreigabe ersetzt.");
            ReviewStation("erkannt");
            field.Value = "000124";
            Check(StationState.Text != LocalPreviewTitle && StationCardStepExplanation.Text.Contains("5000"),
                "Feldänderung löscht auch den getrennten Readerbefund.");
            Click(StationPrepareButton);
            Click(NavTestStationButton);
            Check(TestPreviewPlanButton.IsEnabled && !TestProjectRecognitionButton.IsEnabled && !TestFormatCardButton.IsEnabled &&
                !TestProjectProductiveButton.IsEnabled && !TestDeepAnalyzeButton.IsEnabled,
                "Projektvorschau und Kartenrechte nicht getrennt.");
            Check(TestProjectRecognitionButton.Visibility == Visibility.Collapsed &&
                TestProjectComparisonActions.Header.ToString() == "Prüfumfang im Projekt ansehen" &&
                QuickStartCodingButton.Visibility == Visibility.Collapsed &&
                TestMaintenanceActions.Visibility == Visibility.Collapsed &&
                TestCloseRFiDGearButton.Visibility == Visibility.Collapsed, "Unverfügbare Kartenaktionen eingeblendet.");
            Click(TestAnalyzeCardButton);
            Check(TestInspectionState.Text == "KEINE KARTE GEMELDET" &&
                TestInspectionNextAction.Text.Contains("RFiDGear nach der Abfrage schließen") &&
                !TestInspectionSummary.Text.Contains("5000") && !TestOpenInventoryPdfButton.IsEnabled &&
                StationState.Text == LocalPreviewTitle && StationCardStepExplanation.Text.Contains("KEINE KARTE GEMELDET") &&
                !StationCardStepExplanation.Text.Contains("5000"),
                "Eine alte Karte oder ein alter Bericht blieb sichtbar.");
            Click(TestAnalyzeCardButton);
            Check(TestInspectionState.Text == "MEHRERE KENNUNGEN GEMELDET", "Mehrere Karten als Einzelkarte eingeordnet.");
            Click(TestAnalyzeCardButton);
            Check(requests == 4 && TestInspectionState.Text == "ABFRAGE NICHT BESTÄTIGT" &&
                !TestInspectionSummary.Text.Contains("private-fixture") && TestAnalyzeCardButton.IsEnabled &&
                !operationStartInProgress && !TestOpenRecognitionResultButton.IsEnabled && operationSession is null &&
                ConcurrentFileWriter.Capture(settingsStore.SettingsPath) == stored,
                "Readerfehler wurde wiederholt, zeichnete Daten auf oder blockiert eine spätere ausdrückliche Anfrage.");
            Click(NavStationButton);
            Click(StationRecognitionButton);
            Check(requests == 5 && operationStartInProgress && !StationRecognitionButton.IsEnabled &&
                !StationPrepareButton.IsEnabled && !TestAnalyzeCardButton.IsEnabled &&
                StationCardStepExplanation.Text == "READER WIRD ABGEFRAGT" && StationState.Text == LocalPreviewTitle,
                "Wiederanlauf hat alten Befund oder parallele Eingaben zugelassen.");
            var duplicate = ScanOfficialReaderAsync(fromStation: true);
            Check(duplicate.IsCompletedSuccessfully && requests == 5, "Laufende Abfrage doppelt angenommen.");
            pending.SetResult(new OfficialReaderScan(OfficialReaderState.Busy));
            Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Check(requests == 5 && StationCardStepExplanation.Text.Contains("READER BELEGT") &&
                StationRecognitionButton.IsEnabled && !operationStartInProgress, "Gleichzeitige Abfrage oder automatischer Neustart.");
            Click(StationRecognitionButton);
            Check(StationCardStepExplanation.Text.Contains("KEIN READER") && StationReaderSetupButton.IsVisible &&
                StationRecognitionButton.IsEnabled, "Fehlender Reader ohne Weg zu den Einstellungen oder Wiederholung.");
            Click(StationRecognitionButton);
            Check(StationCardStepExplanation.Text.Contains("KARTE NICHT BEURTEILBAR") &&
                !StationReaderSetupButton.IsVisible, "Lesefehler falsch eingeordnet.");
            Click(StationRecognitionButton);
            Check(requests == 8 && StationCardStepExplanation.Text.Contains("EINE KARTE ERKANNT") &&
                StationState.Text == LocalPreviewTitle && StationWriteNotice.IsVisible && !StationStartAutoModeButton.IsEnabled,
                "Erneute Abfrage ersetzt vorherige Ergebnisse oder die Kartensperre.");
            checks.Add("Originalstation · Acht ausdrückliche Abfragen über beide Einstiege. Kein Doppelstart, keine automatische Wiederholung, keine Kartenfreigabe.");
            CheckLocalPreflightRecovery(root, Click, checks);
            VerifyTransponderInspection(Click, checks);
        }
        finally
        {
            installationProblem = null;
            syntheticReaderImage = null;
            syntheticReaderScan = null;
            settings.RFiDGear.ExecutablePath = original.Runtime;
            DisplaySavedWorkplace();
            UpdateRFiDGearVersion();
        }

        Click(NavHomeButton);
        Click(HomeNewProjectButton);
        Check(currentPage == "Editor" && selectedProject is null && ProjectsGrid.SelectedItem is null &&
            !ProjectOpenStationButton.IsEnabled, "Neuer Entwurf lässt eine alte Stationsauswahl aktiv.");
        EditorProjectName.Text = "Entwurf Schulung";
        var edited = editorProject;
        Click(NavHomeButton);
        CheckHome(HomeResumeButton);
        Check(HomeDraftName.Text == "Entwurf Schulung" && !HomePilotStationState.Text.Contains("Bereit"),
            "Entwurf oder abweichende Stationsauswahl unklar.");
        Click(HomeResumeButton);
        Click(NavHomeButton);
        Click(NavProjectsButton);
        Check(currentPage == "Editor" && editorDirty && ReferenceEquals(edited, editorProject) &&
            EditorProjectName.Text == "Entwurf Schulung", "Rückkehr zur Bearbeitung ersetzt den Entwurf.");
        Click(NavHomeButton);
        Click(HomeChooseProjectButton);
        Check(currentPage == "Projects" && EditorProjectName.Text == "Entwurf Schulung", "Projektwahl statt Bibliothek zum Editor umgeleitet.");
        checks.Add("Einstieg · Neuer Entwurf trennt die bisherige Auswahl. Entwurf fortsetzen, Projektwahl und letzte Projektseite bleiben eindeutig.");
    }
}
