using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;
using RFiDGear.Builder.Runtime;

namespace RFiDGear.Builder.App;

public partial class MainWindow
{
    private void CheckStationSeriesPreview(string root, CodingFieldInput field, TextBox input,
        Action<Button> click, Action<string> review, List<string> checks)
    {
        StationSeriesStep.IsExpanded = true;
        StationMode.SelectedIndex = 1;
        StationSequenceValue.Text = "000234";
        click(StationPrepareButton);
        if (!input.IsReadOnly || input.Text != "000234" || field.Value != input.Text || StationState.Text != LocalPreviewTitle)
            throw new InvalidOperationException("Vorschau der fortlaufenden Nummer stimmt nicht mit dem Eingabefeld überein.");
        StationSequenceStep.Text = "0";
        if (StationState.Text == LocalPreviewTitle) throw new InvalidOperationException("Schrittweite übernimmt altes Ergebnis.");
        click(StationPrepareButton);
        if (StationGuidanceTitle.Text != "SERIE PRÜFEN" || !StationSeriesStep.IsExpanded)
            throw new InvalidOperationException("Ungültige Schrittweite ohne Korrekturhinweis.");
        StationSequenceStep.Text = "2";
        click(StationPrepareButton);
        if (StationState.Text != LocalPreviewTitle || StationSequenceValue.Text != "000234")
            throw new InvalidOperationException("Korrektur hat die Nummer erhöht oder abgelehnt.");
        StationSequenceValue.Text = "000235";
        if (StationState.Text == LocalPreviewTitle || input.Text != "000235")
            throw new InvalidOperationException("Änderung der Nummer übernimmt ein altes Ergebnis.");
        click(StationPrepareButton);
        StationMode.SelectedIndex = 2;
        if (StationState.Text == LocalPreviewTitle || StationPrepareButton.IsEnabled)
            throw new InvalidOperationException("Leere Liste übernimmt ein altes Ergebnis.");
        var list = Path.Combine(root, "preview.txt");
        File.WriteAllLines(list, ["000345", "000346"]);
        LoadStationList(list, field.Id);
        click(StationPrepareButton);
        if (StationState.Text != LocalPreviewTitle || stationQueueIndex != 0 || !input.IsReadOnly || input.Text != "000345")
            throw new InvalidOperationException("Falscher Listeneintrag oder unerwartete Fortschaltung.");
        review("liste");
        LoadStationList(list, field.Id);
        if (StationState.Text == LocalPreviewTitle) throw new InvalidOperationException("Neue Liste hat das alte Prüfergebnis behalten.");
        click(StationPrepareButton);
        File.WriteAllLines(list, [$"{field.Id};{field.Id.ToUpperInvariant()}", "000345;000346"]);
        LoadStationList(list, field.Id);
        if (StationPrepareButton.IsEnabled || !StationStateDetail.Text.Contains("mehrere Spalten"))
            throw new InvalidOperationException("Mehrdeutige Spalten erlauben eine beliebige Nummer.");
        File.WriteAllText(list, "");
        LoadStationList(list, field.Id);
        if (StationPrepareButton.IsEnabled || stationQueue.Count != 0 || StationState.Text != "LISTE NICHT GELADEN")
            throw new InvalidOperationException("Nach Listenfehler bleibt ein alter Datensatz freigegeben.");
        // A second synthetic field exercises the assignment selector, without
        // ever passing a modified project or data definition to the encoder.
        var second = new CodingFieldInput(new CodingSessionField("other", "Zweite Nummer", "digits", false, "001", "", 6));
        stationFields.Add(second);
        try
        {
            File.WriteAllLines(list, ["000456"]);
            LoadStationList(list, field.Id);
            StationSeriesField.SelectedItem = second;
            if (StationPrepareButton.IsEnabled || stationQueue.Count != 0 || field.Value != "000123")
                throw new InvalidOperationException("Neues Nummernfeld übernimmt die alte Liste.");
            File.WriteAllLines(list, [$"{field.Id};comment", "000456;sample"]);
            LoadStationList(list, second.Id);
            if (StationPrepareButton.IsEnabled || !StationStateDetail.Text.Contains("Nummernfeld fehlt"))
                throw new InvalidOperationException("Liste ohne ausgewählte Spalte verwendet die manuelle Nummer.");
            File.WriteAllLines(list, [$"{field.Id};other", "000456;002"]);
            LoadStationList(list, second.Id);
            if (field.Value != "000456" || second.Value != "002" || !field.FromSeries || !second.FromSeries)
                throw new InvalidOperationException("CSV-Zuordnung für zwei Felder unvollständig.");
        }
        finally
        {
            StationSeriesField.SelectedItem = field;
            stationFields.Remove(second);
        }
        StationMode.SelectedIndex = 0;
        StationSeriesStep.IsExpanded = false;
        click(StationPrepareButton);
        if (input.IsReadOnly || field.Value != "000123" || input.Text != field.Value)
            throw new InvalidOperationException("Rückkehr zur Einzelkarte überschreibt die manuelle Eingabe.");
        checks.Add("Einzelkarte, Nummer und Liste · tatsächlicher Wert sichtbar, fehlerhafte Eingaben korrigierbar, Position und Einzelwert erhalten.");
    }

    private void CheckLocalPreflightRecovery(string root, Action<Button> click, List<string> checks)
    {
        var path = Path.Combine(root, "Team", "Schulung.project.json");
        if (detectInstalledHost || stationSource?.SourcePath != path || !File.Exists(path))
            throw new InvalidOperationException("Erwartetes isoliertes Projekt für die Unterbrechung fehlt.");
        var offline = path + ".fixture";
        File.Move(path, offline);
        try
        {
            click(StationPrepareButton);
            if (StationState.Text != "PROJEKT NICHT GEPRÜFT" || ProjectPreflightPanel.Visibility != Visibility.Collapsed ||
                AcceptanceResult.Text != "Projektprüfung ausstehend." ||
                StationStartAutoModeButton.IsEnabled || !StationCardStepExplanation.Text.Contains("EINE KARTE ERKANNT"))
                throw new InvalidOperationException("Fehlendes Projekt übernimmt alten Erfolg oder verfälscht Readerbefund.");
        }
        finally { File.Move(offline, path); }
        click(StationPrepareButton);
        if (StationState.Text != LocalPreviewTitle || !LoadStation(stationSource!) ||
            StationCardStepExplanation.Text.Contains("5000") || StationState.Text == LocalPreviewTitle ||
            TestInspectionContext.Visibility != Visibility.Collapsed || StationStartAutoModeButton.IsEnabled)
            throw new InvalidOperationException("Wiederholung oder Trennung beim Neuladen fehlgeschlagen.");
        checks.Add("Projekt unterbrochen · aktuelle Datei erneut geprüft, alte Ergebnisse verworfen und nach Wiederkehr neu geprüft.");
    }

    // Only the isolated WPF smoke path enters here. No card/reader action is clicked.
    private void VerifyStationWorkflow(string root, List<string> checks)
    {
        var screen = App.CreateIsolatedTestWindow("Station", root, () => []);
        screen.Owner = this;
        screen.ShowActivated = screen.ShowInTaskbar = false;
        screen.Opacity = 0;
        screen.Width = screen.MinWidth;
        screen.Height = screen.MinHeight;
        try
        {
            if (screen.TestMaintenanceActions.Visibility != Visibility.Collapsed || screen.TestFormatCardButton.IsEnabled ||
                screen.StationAdvancedCardActions.Visibility != Visibility.Collapsed)
                throw new InvalidOperationException("Wartung muss vor dem Laden der Betriebsart gesperrt bleiben.");
            screen.Show();
            screen.UpdateLayout();
            screen.ExerciseStationWorkflow(root, checks);
        }
        finally
        {
            screen.preparedSession?.Dispose();
            screen.preparedSession = null;
            screen.Close();
        }
    }

    private void ExerciseStationWorkflow(string root, List<string> checks)
    {
        static void Check(bool success, string reason)
        {
            if (!success) throw new InvalidOperationException("Stationsablauf · " + reason);
        }

        bool Primary(Button button) => Equals(button.Style, TryFindResource("PrimaryButton"));
        Check(!StationPreflightButton.IsVisible && !StationCodingStep.IsVisible && !StationOptions.IsVisible &&
            StationChooseProjectButton.IsVisible && Primary(StationChooseProjectButton), "Einstieg ohne Projekt ist nicht eindeutig.");
        var shells = TaskShellLibrary.Load(Path.Combine(AppContext.BaseDirectory, "assets", "task-shells"));
        BuildFixtureProject("Schulung", Path.Combine(projectsDirectory, "Schulung.project.json"),
            projectsDirectory, LoadProfileLibrary(), shells);
        RefreshProjects();
        var project = projects.Single();
        TeamUi.Click(StationChooseProjectButton);
        ProjectsGrid.SelectedItem = project;
        Check(currentPage == "Projects" && ProjectOpenStationButton.IsEnabled, "Projekt ist nicht auswählbar.");
        StationRunEvidenceInfo.Text = "Früherer Lauf";
        StationTaskOutcomesGrid.ItemsSource = new[] { "Alt" };
        TeamUi.Click(ProjectOpenStationButton);
        UpdateLayout();
        Check(currentPage == "Station" && StationIsCurrent && Primary(StationPreflightButton) &&
            StationTaskOutcomesGrid.ItemsSource is null && !StationRunEvidenceInfo.Text.Contains("Früherer") &&
            !StationMasteringStep.IsExpanded && !StationSeriesStep.IsExpanded && !StationStartAutoModeButton.IsVisible &&
            !StationCheckReadbacksButton.IsVisible && !StationOperationInfo.IsVisible, "Projektstart zeigt verfrühte Aktionen.");
        checks.Add("Stationsablauf · Leerer Start, Projektauswahl und Laden mit echten WPF-Schaltflächen. Keine vorzeitigen Start- oder Ergebnisaktionen.");

        // Supply capability metadata for presentation only. The file is deliberately
        // non-executable. Neither an installed runtime nor a configured device is required.
        var marker = Path.Combine(root, "nur-anzeige.fixture");
        File.WriteAllText(marker, "synthetic");
        // New projects use scanReader and contain no executable legacy inventory.
        // Continue testing the old comparison presentation with a non-runnable marker.
        Check(operationCatalog is not null && operationCatalog.Find(RFiDGearOperationKind.CardRecognitionReadOnly) is null,
            "Ein neuer Build hat eine alte Inventur als startbaren Auftrag eingetragen.");
        operationCatalog = operationCatalog! with
        {
            Operations = [.. operationCatalog!.Operations, new RFiDGearOperationArtifact(
                RFiDGearOperationKind.CardRecognitionReadOnly, "synthetic", marker, true, false, false, [])]
        };
        settings.RFiDGear.ExecutablePath = marker;
        rfidgearCapabilities = new RFiDGearCapabilityReport(marker, new(marker, null, null, false), [],
            Enum.GetValues<RFiDGearCapabilityId>().Select(id =>
                new RFiDGearCapability(id, id.ToString(), RFiDGearCapabilityState.Available, "synthetic")).ToArray());
        stationReader = new("", true, "Testreader", "", "", true, null);
        RefreshOperationButtons();
        UpdateLayout();
        TeamUi.Click(StationPreflightButton);
        UpdateLayout();
        Check(Primary(StationRecognitionButton) && !Primary(StationPrepareButton) &&
            !Primary(StationMasteringAutoButton) && !StationStartAutoModeButton.IsEnabled &&
            StationScroll.ViewportHeight > 200 && StationGuidanceScroll.ScrollableHeight < 1,
            "Lesende Prüfung fehlt oder der Hinweis verdeckt die Station.");
        var prepareRight = StationPrepareButton.TranslatePoint(new Point(StationPrepareButton.ActualWidth, 0), PageStation).X;
        var field = stationFields.Single();
        field.Value = "000123";
        Navigate("TestStation");
        UpdateLayout();
        Check(!TestProjectComparisonActions.IsExpanded && !TestMaintenanceActions.IsVisible && !TestFormatCardButton.IsEnabled &&
            TestAnalyzeCardButton.IsVisible && !TestDeepAnalyzeButton.IsVisible, "Analyse ohne Projekt ist nicht der Einstiegsweg.");
        TestProjectComparisonActions.SetCurrentValue(Expander.IsExpandedProperty, true);
        TeamUi.Click(TestChooseProjectButton);
        Check(currentPage == "Projects" && ProjectCompareHint.IsVisible, "Rückweg zum Vergleich fehlt.");
        TeamUi.Click(BackButton);
        UpdateLayout();
        Check(currentPage == "TestStation" && TestProjectComparisonActions.IsExpanded &&
            TestProjectRecognitionButton.IsEnabled && PrepareSelectedProjectForTest(TestProjectRecognitionButton) && field == stationFields.Single() &&
            field.Value == "000123", "Vergleich verwirft Eingaben oder führt zur falschen Seite.");
        checks.Add("Stationsablauf · Projektprüfung, lesender Vorschlag und Rückkehr zum Vergleich bei Mindestgröße. Eingaben bleiben erhalten.");

        var reading = new CardRecognitionReport("RECOGNIZED", "GEMISCHT", "UNBEKANNT",
            ["112233", "445566"], ["112233", "778899"], [], "Synthetische Inventur.",
            "Nicht überschreiben. Abweichungen zuerst prüfen.", true, DateTimeOffset.Now.ToString("O"))
            { PiccFreeMemoryBytes = 2048 };
        BeginReading("Struktur prüfen", project: true);
        ShowRecognition(new(reading, marker, ""));
        RefreshOperationButtons();
        UpdateLayout();
        Check(TestInventoryOverview.IsVisible && TestInventoryOverview.Text.Contains("1 von 2") &&
            TestInventoryOverview.Text.Contains("2048") && TestInspectionContext.Text.Contains(project.Name) &&
            TestInspectionResultBorder.Background == Brushes.LemonChiffon && TestDeepAnalyzeButton.IsVisible &&
            StationOpenRecognitionResultButton.IsEnabled, "Vergleich verschweigt Abweichungen oder seine Herkunft.");
        var app = new ApplicationInspectionDialog(reading.ApplicationIds, "445566");
        Check(DescendantsAndSelf(app).OfType<ComboBox>().Any(box => Equals(box.SelectedItem, "445566")),
            "Die im Baum ausgewählte Anwendung geht im Lesedialog verloren.");
        app.Close();
        Check(TryBeginOperationStart(), "Start einer neuen Prüfung unerwartet blockiert.");
        BeginReading("Neue Inventur", project: false);
        Check(!TestDeepAnalyzeButton.IsEnabled && !TestOpenRecognitionResultButton.IsVisible &&
            !StationOpenRecognitionResultButton.IsEnabled && !TestInventoryOverview.IsVisible &&
            !TestInspectionContext.IsVisible && lastCardRecognitionReport is null && lastTestReportPath is null,
            "Vorheriger Bericht bleibt während einer neuen Prüfung aktiv.");
        EndOperationStart();
        ShowUnconfirmedOperation();
        RefreshOperationButtons();
        Check(!TestInventoryOverview.IsVisible && !TestDeepAnalyzeButton.IsEnabled &&
            TestInspectionState.Text.Contains("UNGEKLÄRT"), "Abbruch zeigt noch den alten Befund.");
        checks.Add("Stationsablauf · Projektbezug, zusätzliche Anwendungen, AID-Vorauswahl und neuer Lesestart mit Abbruch ohne übernommene Befunde.");

        ShowRecognition(new(reading with { Structure = "BELEGT", ExpectedApplicationIds = [] }, marker, ""));
        RefreshOperationButtons();
        Check(TestInspectionContext.Text.StartsWith("Ohne Projekt", StringComparison.Ordinal) &&
            !StationOpenRecognitionResultButton.IsEnabled && !StationReadProjectContentButton.IsEnabled,
            "Unabhängige Analyse wird als Projekterkennung angeboten.");
        BeginReading("Dateien prüfen", project: true);
        var stamp = DateTimeOffset.Now.ToString("s");
        var file = new CardPreflightFileResult("112233", 1, "Prüffeld", 8, "", true, 8, true, "not-applicable", "", "");
        var transport = new CardPreflightProbeResult("Transport", true, stamp, "RFiDGearSuccess",
            1, 1, 0, 0, 0, 0, 0, [file]);
        var failed = transport with { Mode = "Productive", RFiDGearOutcome = "RFiDGearFailure", ReadableCount = 0 };
        var aggregate = new CardPreflightReport("1.0", project.Name, stamp, true, "",
            new("TRANSPORT_MASTERING_OK", "success", "Transportprüfung", ""),
            new("", "", "", "", "", false, false), transport, failed, []);
        bool Display(CardPreflightReport report, CardPreflightMode mode, bool run) =>
            PresentFileProbe(new(report, "", marker), mode, run);
        Check(Display(aggregate, CardPreflightMode.Transport, true) &&
            TestInspectionState.Text == "DATEIPRÜFUNG BESTÄTIGT" && TestInspectionContext.Text.Contains(project.Name) &&
            TestAnalysisInfo.Text.Contains("Transportdaten"), "Bestätigte Dateiprüfung fehlt in der Analyse.");
        Check(!Display(aggregate, CardPreflightMode.Productive, false) &&
            TestInspectionResultBorder.Background == Brushes.MistyRose &&
            TestInspectionSummary.Text.Contains("Produktivdaten") && !Primary(StationPrepareButton),
            "Ein alter Transporterfolg überdeckt den aktuellen Fehler.");
        var reverse = aggregate with
        {
            Classification = aggregate.Classification with { Code = "PRODUKTIV_OK" },
            Transport = failed with { Mode = "Transport" },
            Productive = transport with { Mode = "Productive", PayloadComparedCount = 1, PayloadMatchCount = 1 }
        };
        Check(!Display(reverse, CardPreflightMode.Transport, false) &&
            !Display(reverse, CardPreflightMode.Productive, false) &&
            !Display(reverse with { EvaluatedAt = "anderer Lauf" }, CardPreflightMode.Productive, true) &&
            !Display(reverse with { ReadOnly = false }, CardPreflightMode.Productive, true) &&
            !Display(reverse with { Productive = reverse.Productive with { PayloadMismatchCount = 1 } }, CardPreflightMode.Productive, true) &&
            Display(reverse, CardPreflightMode.Productive, true),
            "Dateiprüfung verwechselt Laufstatus, Zeitpunkt, Prüfart oder Sollwertvergleich.");
        checks.Add("Stationsablauf · Nur der bestätigte aktuelle Transport- oder Produktivlauf zählt. Alte Gegenprobe, Fehler und Sollabweichung abgelehnt.");
        // Keep the synthetic marker out of the persisted settings during the mode switch.
        settings.RFiDGear.ExecutablePath = "";
        Check(!PrepareSelectedProjectForTest(TestProjectRecognitionButton) && !TestProjectRecognitionButton.IsEnabled,
            "Ein Wechsel der Laufzeit nach Auswahl der Prüfvorlage wurde nicht erkannt.");
        ExpertModeToggle.IsChecked = true;
        UpdateLayout();
        Check(TestMaintenanceActions.IsVisible && !TestMaintenanceActions.IsExpanded &&
            TestProjectFileActions.IsExpanded && TestReaderDiagnostics.IsExpanded, "Expertenzugang oder Wartungstrennung fehlt.");
        settings.RFiDGear.ExecutablePath = marker;
        RefreshOperationButtons();
        TestMaintenanceActions.IsExpanded = true;
        UpdateLayout();
        Check(TestFormatCardButton.IsVisible && TestFormatCardButton.IsEnabled, "Wartungszugang in erweiterter Ansicht fehlt.");
        settings.RFiDGear.ExecutablePath = "";
        ExpertModeToggle.IsChecked = false;
        Check(!TestMaintenanceActions.IsExpanded && !TestFormatCardButton.IsEnabled, "Wartung bleibt im Standardmodus aktiv.");
        settings.RFiDGear.ExecutablePath = marker;
        Navigate("Station");
        SelectProject(project with { SourcePath = Path.Combine(root, "andere-auswahl.project.json") });
        Check(!StationIsCurrent && StationSelectionNotice.IsVisible && !StationPreflightButton.IsEnabled &&
            !StationRecognitionButton.IsEnabled && !StationMasteringAutoButton.IsEnabled &&
            !StationPrepareButton.IsEnabled, "Andere Auswahl nutzt noch die alten Stationsartefakte.");
        SelectProject(project);
        Check(StationIsCurrent && StationPrepareButton.IsEnabled && !StationSelectionNotice.IsVisible,
            "Unveränderte Station lässt sich nicht wieder auswählen.");
        checks.Add("Stationsablauf · Projektlose Befunde bleiben getrennt. Prüfergebnis auch in der Analyse, Wartung nur erweitert, fremde Auswahl blockiert.");

        // PID 0 is an inert test result. Only the application's exit handling runs.
        var closed = new RFiDGearLaunchResult(0, marker, "", false, false, "");
        codingLaunch = closed;
        WaitForRuntimeExit(closed, manual: true);
        Check(!StationPrepareButton.IsEnabled && !TestAnalyzeCardButton.IsEnabled &&
            StationSelectionNotice.IsVisible && !StationGuidanceBorder.IsVisible && !TryBeginOperationStart(),
            "Ein offener manueller Prozess gibt den nächsten Start frei.");
        OperationTimer_Tick(this, EventArgs.Empty);
        Check(waitingForExit is null && codingLaunch is null && !operationTimer.IsEnabled &&
            StationPrepareButton.IsEnabled && StationGuidanceTitle.Text == "RFIDGEAR GESCHLOSSEN",
            "Beendeter manueller Prozess blockiert weiter oder wird als Kartenerfolg behandelt.");
        SetStationGuidance("TESTERGEBNIS", "Synthetische Prüfung", "Ergebnis prüfen", "Nachweis", Brushes.LemonChiffon);
        WaitForRuntimeExit(closed, manual: false);
        OperationTimer_Tick(this, EventArgs.Empty);
        Check(StationGuidanceTitle.Text == "TESTERGEBNIS" && StationGuidanceNextAction.Text == "Ergebnis prüfen" &&
            StationGuidanceBorder.IsVisible, "Nach verspätetem Prozessende fehlt die vorherige Entscheidung.");
        checks.Add("Stationsablauf · Simuliertes Prozessende nach manuellem Start und verzögertem Abschluss ohne Kartenfreigabe.");

        var definition = sessionDefinition!;
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [field.Id] = field.Value };
        preparedSession = sessionService.Prepare(definition, values, Path.Combine(root, "test-logs"));
        preparedValues = values;
        seriesService = new CodingSeriesService(definition.ProjectDirectory, definition.ProjectName,
            CurrentSeriesMode(), keySetIdentity: definition.KeySetIdentity);
        seriesLogSnapshot = preparedSession.LogSnapshot;
        RefreshOperationButtons();
        UpdateLayout();
        Check(!StationFieldsControl.IsEnabled && !StationSeriesOptions.IsEnabled &&
            !StationPrepareButton.IsVisible && !StationCheckReadbacksButton.IsVisible &&
            StationStartAutoModeButton.IsEnabled && Primary(StationStartAutoModeButton) &&
            StationMarkFailedButton.IsEnabled && !TestAnalyzeCardButton.IsEnabled,
            "Bereitgestellter Datensatz ist noch änderbar oder doppelt startbar.");
        Check(StationStartAutoModeButton.TranslatePoint(new Point(), PageStation).X > prepareRight,
            "Ein zweiter Klick auf Bereitstellen könnte einen Schreibstart treffen.");
        var held = preparedSession;
        var activeFolder = projectsDirectory;
        Navigate("Home");
        Check(Primary(HomeStationButton) && !HomeLoadStationButton.IsVisible, "Ein offener Datensatz geht auf der Startseite unter.");
        TeamUi.Click(HomeWorkplaceButton);
        ProjectsDirectoryText.Text = Path.Combine(root, "uncommitted");
        Check(!WorkplaceSaveButton.IsEnabled && !WorkplaceReloadButton.IsEnabled && WorkplaceRevertButton.IsEnabled,
            "Ein Ordnerwechsel kann den bereitgestellten Datensatz ersetzen.");
        TeamUi.Click(WorkplaceRevertButton);
        TeamUi.Click(NavStationButton);
        UpdateLayout();
        Check(activeFolder == projectsDirectory && preparedSession == held && StationStartAutoModeButton.IsEnabled &&
            !ProjectReloadStationButton.IsEnabled,
            "Rückkehr zur bereitgestellten Sitzung verändert Ordner oder Datensatz.");
        Check(TryBeginOperationStart(coding: true) && !TryBeginOperationStart(coding: true) &&
            !StationStartAutoModeButton.IsEnabled && !StationMarkFailedButton.IsEnabled,
            "Ein ausstehender Start lässt F9 oder einen zweiten Start zu.");
        EndOperationStart();
        stationReader = null;
        RefreshOperationButtons();
        Check(!StationStartAutoModeButton.IsEnabled && StationGuidanceTitle.Text.Contains("GESPERRT") &&
            !Primary(StationStartAutoModeButton), "Fehlende Reader-Einstellung lässt Start hervorgehoben.");
        checks.Add("Stationsablauf · Synthetische Daten bereitgestellt. Eingaben gesperrt, Start einmalig und Leserstatus geprüft. Kein Host gestartet.");

        // Even a later model update must never rename the prepared record in history.
        field.Value = "000999";
        settings.RFiDGear.ExecutablePath = "";
        StationCompletionStep.IsExpanded = true;
        TeamUi.Click(StationMarkFailedButton);
        UpdateLayout();
        Check(preparedSession is null && preparedValues is null && lastFailedValues?[field.Id] == "000123" &&
            StationFailureOptions.IsExpanded && StationRetryButton.IsEnabled && StationExportButton.IsEnabled &&
            StationFieldsControl.IsEnabled && !StationMode.IsEnabled && !StationSkipButton.IsEnabled &&
            StationCounts.Text.Contains("1 Fehler"), "Fehlerabschluss oder Datensatzzuordnung ist inkonsistent.");
        Check(LoadStation(project) && StationRetryButton.IsEnabled && StationExportButton.IsEnabled,
            "Erneutes Öffnen hat die laufende Sitzung gelöscht.");
        TeamUi.Click(StationExportButton);
        Check(seriesService is null && StationMode.IsEnabled && !StationExportButton.IsEnabled &&
            !StationRetryButton.IsEnabled && !StationFailureOptions.IsVisible, "Sitzungsabschluss bleibt im Fehlermodus.");
        checks.Add("Stationsablauf · F9 dokumentiert den bereitgestellten Datensatz als Fehler. Kein automatischer Neuversuch, Export schließt die Sitzung.");

        StationSeriesStep.IsExpanded = true;
        StationMode.SelectedIndex = 2;
        UpdateLayout();
        Check(!StationPrepareButton.IsEnabled && StationListPanel.IsVisible, "Leere Liste erlaubt die Vorbereitung.");
        stationQueue = [new Dictionary<string, string> { [field.Id] = "000234" }];
        stationQueueIndex = 0;
        ApplyQueueItem();
        RefreshOperationButtons();
        Check(StationPrepareButton.IsEnabled && field.Value == "000234", "Erster Listeneintrag ist nicht auswählbar.");
        AdvanceSeriesInput();
        RefreshOperationButtons();
        Check(!StationPrepareButton.IsEnabled && StationPayloadInfo.Text.Contains("vollständig"),
            "Listenende bietet erneut die zuletzt verwendeten Werte an.");
        StationMode.SelectedIndex = 1;
        StationSequenceValue.Text = "000345";
        StationSequenceStep.Text = "2";
        seriesService = new CodingSeriesService(definition.ProjectDirectory, definition.ProjectName,
            CurrentSeriesMode(), keySetIdentity: definition.KeySetIdentity);
        seriesLogSnapshot = new RFiDGearLogMonitor().Snapshot(Path.Combine(root, "test-logs"));
        TeamUi.Click(StationPrepareButton);
        Check(preparedValues?[field.Id] == "000345" && !StationStartAutoModeButton.IsEnabled,
            "Serieneingabe wurde falsch bereitgestellt oder ein Start ohne Runtime zugelassen.");
        TeamUi.Click(StationMarkFailedButton);
        Check(!StationPrepareButton.IsEnabled && StationRetryButton.IsEnabled && StationSkipButton.IsEnabled &&
            !StationSeriesOptions.IsEnabled && !StationFieldsControl.IsEnabled && StationSequenceValue.Text == "000345",
            "Fehlerhafte Seriennummer ist veränderlich oder automatisch weitergezählt.");
        TeamUi.Click(StationRetryButton);
        Check(preparedValues?[field.Id] == "000345" && !StationRetryButton.IsEnabled && hostRun is null,
            "Bewusste Wiederholung hat den Datensatz geändert oder einen Host gestartet.");
        TeamUi.Click(StationMarkFailedButton);
        TeamUi.Click(StationExportButton);
        checks.Add("Stationsablauf · Leere und beendete Liste gesperrt. Fortlaufende Nummer bis zum bewussten Neuversuch über die WPF-Aktionen erhalten.");
    }
}
