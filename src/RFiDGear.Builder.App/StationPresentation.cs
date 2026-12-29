using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.Runtime;

namespace RFiDGear.Builder.App;

public partial class MainWindow
{
    // A row selection can change while the operator browses projects. The active
    // station owns the actual (possibly temporary) directory until explicitly reloaded.
    private ProjectCatalogEntry? stationSource;
    private ProjectCatalogEntry? stationProject;
    private RFiDGearReaderSettingsInfo? stationReader;
    private IReadOnlyDictionary<string, string>? preparedValues;
    private bool inspectionWithProject;
    private Button? suggestedStationAction;

    private bool StationIsCurrent => stationProject is not null && stationProject == selectedProject &&
        sessionDefinition is not null && string.Equals(stationProject.ProjectDirectory,
            sessionDefinition.ProjectDirectory, StringComparison.OrdinalIgnoreCase);

    private void RequireStationContext()
    {
        if (!StationIsCurrent)
            throw new InvalidOperationException("Die Auswahl passt nicht zur geladenen Station. In der Projektbibliothek das gewünschte Projekt mit „Zur Kodierstation“ laden.");
    }

    private bool HasProductiveExpectation() => StationIsCurrent &&
        File.Exists(Path.Combine(stationProject!.ProjectDirectory, "card_preflight", "expected-card.json"));

    private void ResetStationTaskEvidence()
    {
        StationTaskOutcomesGrid.ItemsSource = null;
        StationRunEvidenceInfo.Text = "Noch keine strukturierten Task-Ergebnisse.";
    }

    private void ShowStationLoadFailure()
    {

        secureOperationalSession?.Dispose();
        secureOperationalSession = null;
        libraryStationBasis = null;
        hasLocalDataResult = false;
        stationProject = stationSource = null;
        sessionDefinition = null;
        operationCatalog = null;
        stationFields.Clear();
        ResetStationTaskEvidence();
        StationState.Text = "PROJEKT NICHT GELADEN";
        StationStateDetail.Text = StationOperationInfo.Text = "Keine Aktion verfügbar.";
        StationStateBorder.Background = Brushes.LemonChiffon;
        StationProjectName.Text = "Kein Projekt geladen";
        StationProjectSummary.Text = StationProjectPath.Text = StationProjectInfo.Text = "";
        StationCodingStep.Visibility = StationSeriesStep.Visibility = StationCompletionStep.Visibility = Visibility.Collapsed;
        StationCardStep.Visibility = Visibility.Collapsed;
        ResetInspection("Kein Projekt geladen", "Die Station konnte das Projekt nicht öffnen.");
        SetStationGuidance("PROJEKT NICHT GELADEN", "Die Kodierstation hat keinen aktiven Datensatz.",
            "Projekt und Zugriff prüfen. Danach erneut „Zur Kodierstation“ wählen.",
            "Kein Kartenlauf gestartet.", Brushes.LemonChiffon, StationChooseProjectButton);
        RefreshOperationButtons();
    }

    private static Visibility ShowWhen(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private void UpdateStationControls(bool operationAvailable, bool running, bool tracked, bool autorun)
    {
        var current = StationIsCurrent;
        var prepared = preparedSession is not null;
        var coding = hostRun is not null || codingLaunch is not null;
        var editable = current && operationAvailable;
        var changed = stationProject is not null && !current;
        StationSelectionNotice.Visibility = ShowWhen(changed || waitingForExit is not null);
        StationGuidanceBorder.Visibility = ShowWhen(waitingForExit is null && (!changed || running || tracked || coding));
        StationSelectionNotice.Text = waitingForExit is not null
            ? "RFiDGear ist noch offen. Karte und Datensatz nicht wechseln. RFiDGear regulär schließen und die Anzeige abwarten."
            : changed
            ? prepared || running || tracked || coding
                ? $"Die Auswahl hat sich geändert. Für „{stationProject!.Name}“ zuerst den laufenden Vorgang klären. Ein neuer Start ist gesperrt."
                : $"Die Auswahl hat sich geändert. „{stationProject!.Name}“ ist pausiert. In der Bibliothek das gewünschte Projekt mit „Zur Kodierstation“ laden."
            : "";
        StationChooseProjectButton.Content = stationProject is null ? "Projekt wählen" : "Anderes Projekt wählen";
        StationChooseProjectButton.Visibility = ShowWhen(!current || !prepared && !running && !tracked && !coding);
        StationPreflightButton.Visibility = ShowWhen(current && !prepared);
        StationPreflightButton.IsEnabled = editable;
        StationWriteNotice.Visibility = ShowWhen(SeparateStation);
        StationPreviewPlanButton.Visibility = ShowWhen(SeparateStation && current && stationSource is { ArtifactOnly: false });
        StationPreviewPlanButton.IsEnabled = editable && StationPreviewPlanButton.Visibility == Visibility.Visible;
        StationProjectFolderButton.IsEnabled = current;
        HardwareAcceptancePlanButton.IsEnabled = current && stationProject is { ArtifactOnly: false };
        StationCardStep.Visibility = ShowWhen(current && (!prepared || settings.ExpertMode));
        StationCodingStep.Visibility = ShowWhen(current || prepared);
        StationOptions.Visibility = ShowWhen(!SeparateStation && current && (!prepared || settings.ExpertMode));
        StationMasteringStep.Visibility = ShowWhen(!SeparateStation && libraryStationBasis is null && !prepared);
        if (SeparateStation)
        {
            StationCodingStep.Header = "Kartendaten lokal prüfen";
            StationPrepareButton.Content = "Daten lokal prüfen (Enter)";
            StationAdvancedCardActions.Visibility = StationOpenRFiDGearButton.Visibility =
                StationCompletionStep.Visibility = Visibility.Collapsed;
            StationDetailedPreflight.Visibility = Visibility.Collapsed;
            StationReaderSetupButton.Visibility = ShowWhen(current && (!OfficialHostAvailable || stationReaderNeedsSetup));
            StationReaderSetupButton.IsEnabled = editable;
            StationRecognitionButton.Visibility = ShowWhen(OfficialHostAvailable);
        }
        StationOperationInfo.Visibility = ShowWhen(settings.ExpertMode);
        StationOpenRecognitionResultButton.IsEnabled = current && inspectionWithProject && File.Exists(lastCardRecognitionReport?.TextPath);
        StationOpenRecognitionResultButton.Visibility = ShowWhen(StationOpenRecognitionResultButton.IsEnabled);
        StationOpenPreflightResultButton.IsEnabled = current && File.Exists(lastCardPreflightReport?.TextPath);

        // A session owns its mode. A prepared dataset owns both the inputs and
        // their serial/list position until the outcome has been recorded.
        var mode = CurrentSeriesMode();
        var failedSeriesItem = lastFailedValues is not null && mode != CodingSeriesMode.Single;
        var listReady = mode != CodingSeriesMode.List || stationQueueIndex >= 0 && stationQueueIndex < stationQueue.Count;
        StationFieldsControl.IsEnabled = editable && !failedSeriesItem;
        StationSeriesOptions.IsEnabled = editable && !failedSeriesItem;
        StationSeriesStep.Visibility = ShowWhen(current && !prepared && (!SeparateStation || stationFields.Count > 0));
        StationSeriesStep.Header = mode switch
        {
            CodingSeriesMode.Sequential => "Serienmodus · Fortlaufend",
            CodingSeriesMode.List => "Serienmodus · Liste",
            _ => seriesService is null ? "Einzelkarte · Serienmodus ändern" : "Einzelkarte · laufende Sitzung"
        };
        StationMode.IsEnabled = StationSeriesField.IsEnabled = seriesService is null;
        StationPrepareButton.IsEnabled = editable && !failedSeriesItem && listReady;
        if (editable)
            StationPayloadInfo.Text = failedSeriesItem ? "Unter „Abschluss und Sitzungsverlauf“ über die Fehlernummer entscheiden."
                : !listReady ? stationQueue.Count > 0 ? "Liste vollständig bearbeitet. Sitzung abschließen oder neue Liste laden."
                    : "Unter „Serienmodus · Liste“ zuerst eine TXT- oder CSV-Datei laden."
                : SeparateStation ? mode == CodingSeriesMode.List ? $"Nur Datensatz {stationQueueIndex + 1} von {stationQueue.Count} · ohne Zeilenwechsel"
                    : mode == CodingSeriesMode.Sequential ? "Die Nummer wird nicht erhöht." : "Die Projektprüfung ist enthalten."
                : stationFields.Count == 0 ? "Keine kartenspezifischen Eingaben erforderlich." : "Das Bereitstellen schreibt keine Karte.";
        StationPrepareButton.Visibility = ShowWhen(!prepared);
        StationCheckReadbacksButton.Visibility = ShowWhen(coding && StationCheckReadbacksButton.IsEnabled);
        StationMarkFailedButton.Visibility = ShowWhen(prepared);
        StationMarkFailedButton.IsEnabled = !running && CanOperatorMarkFailed(prepared, tracked);
        StationFailureOptions.Visibility = ShowWhen(lastFailedValues is not null && !prepared);
        StationRetryButton.IsEnabled = editable && lastFailedValues is not null;
        StationSkipButton.Visibility = ShowWhen(mode != CodingSeriesMode.Single);
        StationSkipButton.IsEnabled = StationRetryButton.IsEnabled && mode != CodingSeriesMode.Single;
        StationFailureOptions.Header = mode == CodingSeriesMode.Single
            ? "Fehlernummer erneut verwenden" : "Nach Fehler · erneut versuchen oder Nummer überspringen";
        StationExportButton.IsEnabled = operationAvailable && seriesService is { Records.Count: > 0 };
        var safety = preparedSession is not null && rfidgearCapabilities is not null && File.Exists(settings.RFiDGear.ExecutablePath)
            ? RFiDGearKeyChangeSafety.Evaluate(rfidgearCapabilities, preparedSession.TaskMap) : null;
        var launchable = !SeparateStation && current && !running && !tracked && !coding && safety?.Allowed == true;
        StationStartAutoModeButton.Visibility = ShowWhen(prepared && !coding);
        StationOpenRFiDGearButton.IsEnabled = launchable && rfidgearCapabilities!.Has(RFiDGearCapabilityId.CustomProjectFile);
        StationStartAutoModeButton.IsEnabled = launchable && stationReader?.IsConfigured == true &&
            rfidgearCapabilities!.Has(RFiDGearCapabilityId.ContinuousAutoMode);
        if (current && preparedSession is not null && !coding && !running && !tracked)
            PresentPreparedData(preparedSession, safety);

        var reader = !autorun && rfidgearCapabilities is null ? OfficialReaderHint : !autorun ? "Automatische Prüfung nicht verfügbar. Unter „Einstellungen“ → „Ordner und Leser“ die RFiDGear-Integration prüfen."
            : stationReader?.IsConfigured == true ? $"Reader eingerichtet · {stationReader.Provider} · Verbindung ungeprüft"
            : "Unter „Einstellungen“ → „Ordner und Leser“ den Reader in RFiDGear auswählen und die Konfiguration neu prüfen.";
        StationReaderHint.Text = SeparateStation
            ? stationReaderNext ?? (!OfficialHostAvailable ? OfficialReaderHint : "RFiDGear prüft einmalig, ob eine Karte aufliegt.")
            : reader;
        TestReaderHint.Text = running ? "RFiDGear arbeitet. Karte bis zum Ergebnis liegen lassen."
            : tracked ? "RFiDGear ist noch offen. Zuerst den Lauf abschließen."
            : prepared || coding ? "In „Karten kodieren“ zuerst den bereitgestellten Datensatz abschließen."
            : reader;
        TestAnalyzeCardButton.Style = (Style)(operationAvailable && (OfficialHostAvailable || autorun)
            ? FindResource("PrimaryButton") : FindResource(typeof(Button)));
    }

    private void PresentPreparedData(PreparedCodingSession data, RFiDGearKeyChangeSafetyResult? safety)
    {
        var ready = StationStartAutoModeButton.IsEnabled;
        var next = ready ? "Karte liegen lassen und „2 · Kodierung ausdrücklich starten“ wählen."
            : safety is { Allowed: false } ? safety.Message : "Leser und RFiDGear unter „Einstellungen“ → „Ordner und Leser“ prüfen.";
        StationPayloadInfo.Text = $"Datensatz von {data.PreparedAt:HH:mm:ss} · Eingaben bis zum Abschluss gesperrt.";
        StationState.Text = ready ? "SITZUNG BEREIT" : "START GESPERRT";
        StationStateDetail.Text = next;
        StationStateBorder.Background = Brushes.LemonChiffon;
        SetStationGuidance(ready ? "BEREIT ZUR KODIERUNG" : "DATEN BEREIT · START GESPERRT",
            "Die Eingaben sind für diesen Datensatz gesichert. Das Bereitstellen schreibt keine Karte.", next,
            $"{data.Payloads.Count} Payloads vorbereitet · {data.Expectations.Count} finale Rücklesungen erwartet",
            Brushes.LemonChiffon, StationStartAutoModeButton);
    }

    private void UpdateProjectComparison(bool available, bool autorun, bool productiveExpectation)
    {
        var entry = selectedProject;
        var loaded = StationIsCurrent;
        bool Supports(RFiDGearOperationKind kind) => !loaded || operationCatalog?.Find(kind) is not null;
        var canRead = entry?.CanOpenStation == true && available && autorun;
        TestProjectRecognitionButton.IsEnabled = canRead && (entry!.HasRecognition || entry.SecureOnDemand) &&
            Supports(RFiDGearOperationKind.CardRecognitionReadOnly);
        TestProjectTransportButton.IsEnabled = canRead && Supports(RFiDGearOperationKind.CardPreflightTransport);
        TestProjectProductiveButton.IsEnabled = canRead && (!loaded || productiveExpectation) &&
            Supports(RFiDGearOperationKind.CardPreflightProductive);
        TestProjectAcceptanceButton.IsEnabled = canRead && Supports(RFiDGearOperationKind.ApplicationAcceptanceProductive) &&
            rfidgearCapabilities?.Has(RFiDGearCapabilityId.ExactAppSettingsCheck) == true &&
            rfidgearCapabilities.Has(RFiDGearCapabilityId.AppKeyCountCheck);
        TestHardwarePlanButton.IsEnabled = entry is { ArtifactOnly: false };
        TestProjectInfo.Text = entry is null
            ? "„Projekt wählen“, eine Zeile in der Bibliothek markieren und mit „← Zurück“ hierher zurückkehren."
            : $"Prüfvorlage · {entry.Name} · {entry.BaseProfile}\n" +
              (SeparateStation && entry.ArtifactOnly ? "Für die lokale Vorschau das gespeicherte Projekt mit seinen Profilen wählen."
              : !autorun && rfidgearCapabilities is null ? "Der Prüfumfang lässt sich lokal anzeigen. Für den Kartenvergleich fehlen noch die vollständigen Inventuren in RFiDGear."
              : !entry.CanOpenStation ? "Für diese Prüfung wird ein einsatzbereites Kodierprojekt benötigt."
              : !available ? "Zuerst den laufenden Vorgang in SieEncode abschließen."
              : !autorun ? "RFiDGear unter „Einstellungen“ → „Ordner und Leser“ prüfen."
              : !TestProjectRecognitionButton.IsEnabled ? "Dieser Projektstand hat keine vollständige Erkennung. Die verfügbaren Einzelprüfungen stehen unten."
              : "Der Vergleich startet nach Bestätigung einen neuen Lesevorgang. Eine frühere Analyse wird dabei ersetzt.");
    }

    private void ResetInspection(string title, string detail, bool project = false, bool keepReference = false)
    {
        if (SeparateStation)
        {
            InvalidateInspectionScan(keepReference);
            ResetStationReader();
        }
        inspectionWithProject = project;
        lastCardRecognitionReport = null;
        lastCardPreflightReport = null;
        lastTestReportPath = null;
        StationOpenRecognitionResultButton.IsEnabled = StationOpenPreflightResultButton.IsEnabled = false;
        StationOpenRecognitionResultButton.Visibility = Visibility.Collapsed;
        TestOpenRecognitionResultButton.IsEnabled = TestOpenInventoryPdfButton.IsEnabled = false;
        TestExportInventoryComparisonButton.IsEnabled = TestDeepAnalyzeButton.IsEnabled = false;
        TestOpenRecognitionResultButton.Visibility = TestDeepAnalyzeButton.Visibility = Visibility.Collapsed;
        TestInventoryOverview.Visibility = TestInspectionContext.Visibility = Visibility.Collapsed;
        TestInventoryOverview.Text = TestInspectionContext.Text = "";
        TestAnalysisInfo.Text = detail;
        TestAnalysisTree.Items.Clear();
        TestAnalysisTree.Items.Add(new TreeViewItem { Header = title });
        SetTestInspectionPresentation(title, detail, "Für einen Projektvergleich zuerst die Prüfvorlage kontrollieren. Die unabhängige Analyse benötigt kein Projekt.", Brushes.AliceBlue);
    }

    private void ShowInspectionContext(string? createdAt = null)
    {
        var time = DateTimeOffset.TryParse(createdAt, out var created) ? created.ToLocalTime() : DateTimeOffset.Now;
        var scope = inspectionWithProject ? $"Projekt · {stationProject?.Name}" : "Ohne Projekt";
        TestInspectionContext.Text = SeparateStation
            ? $"Momentaufnahme · {time:dd.MM.yyyy HH:mm:ss} · ohne Projekt"
            : $"{scope}   ·   {time:dd.MM.yyyy HH:mm:ss}   ·   Letzter Lesevorgang, kein Live-Status";
        TestInspectionContext.Visibility = Visibility.Visible;
    }

    private void BeginReading(string label, bool project)
    {
        var detail = project ? $"Projekt „{stationProject!.Name}“ · {label}" : "Analyse ohne Projekt · nur lesend";
        ResetInspection("LESEVORGANG LÄUFT", detail, project);
        const string next = "Karte bis zum Ergebnis auf dem Reader liegen lassen. SieEncode aktualisiert die Anzeige automatisch.";
        SetTestInspectionPresentation("LESEVORGANG LÄUFT", detail, next, Brushes.LemonChiffon);
        SetStationGuidance("KARTE WIRD GELESEN", detail, next, "RFiDGear · Auswertung steht aus", Brushes.LemonChiffon);
        if (currentPage == "TestStation") PageTestStation.ScrollToTop();
    }

    private void ShowUnconfirmedOperation()
    {
        const string title = "KARTENZUSTAND UNGEKLÄRT";
        const string detail = "Für diesen Vorgang liegt kein gesicherter Abschluss vor.";
        const string next = "Karte nicht verändern. Laufstatus von RFiDGear prüfen und erst nach Abschluss erneut lesen.";
        StationState.Text = title;
        StationStateDetail.Text = detail;
        StationStateBorder.Background = Brushes.MistyRose;
        ResetInspection(title, detail);
        SetTestInspectionPresentation(title, detail, next, Brushes.MistyRose);
        SetStationGuidance(title, detail, next, "Kein auswertbarer Laufnachweis.", Brushes.MistyRose);
    }

    // The full report includes both saved probes. A successful result for the
    // other access mode must never accept or green-light this specific run.
    private bool PresentFileProbe(CardPreflightReportFiles files, CardPreflightMode mode, bool verifiedRun)
    {
        var report = files.Report;
        var productive = mode == CardPreflightMode.Productive;
        var probe = productive ? report.Productive : report.Transport;
        var access = productive ? "Produktivdaten" : "Transportdaten";
        var complete = verifiedRun && report.ReadOnly && probe.Mode == mode.ToString() &&
            probe.Completed && probe.CompletedAt == report.EvaluatedAt && probe.RFiDGearOutcome == "RFiDGearSuccess" &&
            probe.ExpectedCount > 0 && probe.ReadableCount == probe.ExpectedCount &&
            probe.WrongSizeCount == 0 && probe.MissingCount == 0 && probe.Files.Count == probe.ExpectedCount &&
            probe.Files.All(file => file.Readable) && probe.PayloadMismatchCount == 0 &&
            probe.PayloadMatchCount == probe.PayloadComparedCount;
        var accepted = complete && report.Classification.Level == "success" &&
            report.Classification.Code == (productive ? "PRODUKTIV_OK" : "TRANSPORT_MASTERING_OK");
        var title = accepted ? "DATEIPRÜFUNG BESTÄTIGT" : complete ? "DATEIPRÜFUNG · HINWEIS" : "DATEIPRÜFUNG NICHT BESTÄTIGT";
        var detail = $"{access} · {probe.ReadableCount} von {probe.ExpectedCount} Dateien lesbar. " +
            (!complete ? "Der aktuelle Lauf belegt keinen passenden Kartenstand."
            : probe.PayloadComparedCount == 0 ? "Kein Vergleich mit Sollwerten."
            : $"{probe.PayloadMatchCount} von {probe.PayloadComparedCount} Sollwerten stimmen überein.");
        var next = !accepted ? "Karte nicht verändern. Im Gesamtbericht auf die Prüfart und den Zeitpunkt achten. Frühere Ergebnisse können enthalten sein."
            : productive ? "Keine Schreibaktion aus diesem Leseergebnis ableiten."
            : "Vorbereitung nicht wiederholen. Vor dem Bereitstellen Karte und Auftrag abgleichen.";
        var color = accepted ? Brushes.Honeydew : complete ? Brushes.LemonChiffon : Brushes.MistyRose;
        StationState.Text = title;
        StationStateDetail.Text = detail;
        StationStateBorder.Background = color;
        StationOperationInfo.Text = $"Gesamtbericht · {report.Classification.Title} · {files.TextPath}";
        SetStationGuidance(title, detail, next,
            $"{access} · {probe.CompletedAt} · Gesamtbericht mit beiden Prüfarten · {report.Classification.Code}", color,
            accepted && !productive ? StationPrepareButton : null);
        lastTestReportPath = files.TextPath;
        ShowProjectReadResult(report.EvaluatedAt);
        return accepted;
    }

    private void ShowProjectReadResult(string? createdAt = null)
    {
        ShowInspectionContext(createdAt);
        TestAnalysisInfo.Text = StationGuidanceEvidence.Text;
        TestAnalysisTree.Items.Clear();
        TestAnalysisTree.Items.Add(new TreeViewItem { Header = StationGuidanceTitle.Text });
        SetTestInspectionPresentation(StationGuidanceTitle.Text, StationGuidanceExplanation.Text,
            StationGuidanceNextAction.Text, StationGuidanceBorder.Background);
    }

    private void ShowRecognition(CardRecognitionFiles files)
    {
        var report = files.Report;
        lastCardRecognitionReport = files;
        lastTestReportPath = files.TextPath;
        var inspection = DescribeCardInspection(report);
        var caution = report.Structure is "FREMD" or "ERWARTET_TEILWEISE" or "GEMISCHT";
        var color = !inspection.Complete ? Brushes.MistyRose :
            caution || HasConfirmedEmptyInventory(report) || report.CardMode == CardOperationMode.ExtendExisting
                ? Brushes.LemonChiffon : Brushes.Honeydew;
        var overview = new List<string>();
        if (inspection.Complete)
        {
            if (report.ExpectedApplicationIds.Count > 0)
            {
                var matched = report.ApplicationIds.Intersect(report.ExpectedApplicationIds, StringComparer.Ordinal).Count();
                overview.Add($"Passende Anwendungen · {matched} von {report.ExpectedApplicationIds.Count}");
                if (report.ApplicationIds.Count > matched) overview.Add($"Zusätzlich · {report.ApplicationIds.Count - matched}");
            }
            if (report.ApplicationIds.Count > 0)
                overview.Add("AID · " + string.Join(", ", report.ApplicationIds.Take(6)) +
                    (report.ApplicationIds.Count > 6 ? $" und {report.ApplicationIds.Count - 6} weitere" : ""));
            if (report.PiccFreeMemoryBytes is >= 0) overview.Add($"Frei · {report.PiccFreeMemoryBytes} Byte");
        }
        ShowInspectionContext(report.CreatedAt);
        TestInventoryOverview.Text = string.Join("   ·   ", overview);
        TestInventoryOverview.Visibility = ShowWhen(overview.Count > 0);
        TestAnalysisInfo.Text = report.Summary + " PICC · " + report.PiccState;
        PopulateTestAnalysisTree(report);
        SetTestInspectionPresentation(inspection.Title, inspection.Detail, inspection.NextAction, color);

        StationState.Text = "TRANSPONDER · " + report.Structure;
        StationStateDetail.Text = report.Summary + "\n" + report.Recommendation;
        StationStateBorder.Background = color;
        StationOperationInfo.Text = $"PICC · {report.PiccState} · Bericht · {files.TextPath}";
        var heading = inspectionWithProject ? inspection.Title : "OHNE PROJEKT · " + inspection.Title;
        var next = inspectionWithProject && inspection.Complete && report.Structure == "ERWARTET_VOLLSTAENDIG" &&
            report.CardMode != CardOperationMode.ExtendExisting
            ? "Für den Dateivergleich „Weitere Nur-Lese-Prüfungen“ öffnen und „Projektinhalt auslesen“ wählen."
            : inspection.NextAction;
        SetStationGuidance(heading, inspection.Detail, next, TestAnalysisInfo.Text, color);
    }
}
