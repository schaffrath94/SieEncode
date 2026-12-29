using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RFiDGear.Builder.Runtime;

namespace RFiDGear.Builder.App;

public partial class MainWindow
{
    private const string BridgeWriteBlocked =
        "Kartenaufträge sind bis zur Prüfung der Inventur, der Schlüsselübergabe und des Rücklesens gesperrt.";
    private bool SeparateStation => detectInstalledHost || syntheticReaderScan is not null;
    private const string LocalPreviewTitle = "DATEN LOKAL GEPRÜFT";

    private void PresentOriginalActions()
    {
        var legacy = ShowWhen(!SeparateStation);
        QuickStartCodingButton.Visibility = TestProjectRecognitionButton.Visibility =
            TestProjectProductiveButton.Visibility = TestProjectTransportButton.Visibility =
            TestProjectAcceptanceButton.Visibility = TestRefreshOperationButton.Visibility =
            TestCloseRFiDGearButton.Visibility = legacy;
        TestMaintenanceActions.Visibility = ShowWhen(!SeparateStation && settings.ExpertMode);
        TestProjectComparisonActions.Header = SeparateStation ? "Prüfumfang im Projekt ansehen" : "Mit einem Projekt vergleichen";
        TestProjectFileActions.Header = SeparateStation ? "Hardware-Abnahmeplan" : "Dateien, Einstellungen und Abnahmeplan";
        TestReaderDiagnostics.Header = SeparateStation ? "Reader einrichten" : "Reader-Einstellungen und Laufdiagnose";
        PresentTransponderInspection();
    }

    // A local result describes only the current inputs. Reader observations have
    // their own lifetime and can never serve as a project or write decision.
    private bool hasLocalDataResult;
    private string? stationReaderNext;
    private bool stationReaderNeedsSetup;

    private void LoadOriginalStation(int profiles, int payloads)
    {
        if (StationSteps.Children.IndexOf(StationCodingStep) > StationSteps.Children.IndexOf(StationCardStep))
        {
            // Keep tab order and visual order identical, including the optional reader.
            StationSteps.Children.Remove(StationCodingStep);
            StationSteps.Children.Insert(StationSteps.Children.IndexOf(StationCardStep), StationCodingStep);
        }
        var library = libraryStationBasis is { } basis
            ? $" · Bibliotheksrevision {basis.Library.CatalogRevision} · Gruppenstand {basis.Library.Policy.Revision} · {basis.SyncStatus}" : "";
        StationProjectInfo.Text = $"{profiles} Profil(e) · {payloads} Nutzdatenblöcke" + library;
        StationCardStep.Header = "Readerabfrage · optional";
        StationOperationInfo.Text = "Anwendungen, Dateien und freier Speicher unbekannt. Kein Abgleich mit dem Projekt.";
        StationSeriesHint.Text = "Nur der angezeigte Datensatz wird geprüft. Nummer und Listenposition bleiben unverändert.";
        StationStateDetail.Text = "Die lokale Prüfung umfasst Projekt und Eingaben. Keine Karte nötig.";
        SetStationGuidance("PROJEKT GELADEN", StationStateDetail.Text, LocalInputNext(),
            StationProjectInfo.Text, Brushes.AliceBlue, StationPrepareButton);
    }

    private string LocalInputNext() => CurrentSeriesMode() switch
    {
        CodingSeriesMode.List when stationQueue.Count == 0 => "Unter „Serienmodus · Liste“ eine TXT- oder CSV-Datei laden.",
        CodingSeriesMode.Sequential => "Nummer und Schrittweite prüfen, dann „Daten lokal prüfen“ wählen.",
        _ => stationFields.Count == 0 ? "„Daten lokal prüfen“ wählen." : "Felder ausfüllen und „Daten lokal prüfen“ wählen."
    };

    private void StationSeriesField_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || !SeparateStation || !StationIsCurrent) return;
        // A one-column list belongs to the field chosen at import time.
        ResetPreviewList("Nummernfeld geändert. Liste erneut laden.");
        StationSequenceValue.Clear();
        RefreshOperationButtons();
    }

    private void StationSequence_Changed(object sender, TextChangedEventArgs e)
    {
        if (IsLoaded && SeparateStation && StationIsCurrent && CurrentSeriesMode() == CodingSeriesMode.Sequential)
            RefreshSeriesPreview();
    }

    private void ResetPreviewList(string message)
    {
        stationQueue = [];
        stationQueueIndex = -1;
        StationQueueInfo.Text = message;
        RefreshSeriesPreview();
    }

    private void RefreshSeriesPreview()
    {
        ClearLocalDataPreview();
        var mode = CurrentSeriesMode();
        var row = mode == CodingSeriesMode.List && stationQueueIndex >= 0 && stationQueueIndex < stationQueue.Count
            ? stationQueue[stationQueueIndex] : null;
        var seriesId = SeriesFieldId();
        foreach (var field in stationFields)
        {
            if (mode == CodingSeriesMode.Sequential && field.Id == seriesId)
                field.ShowSeriesValue(StationSequenceValue.Text, "Aus „Aktuelle Nummer“");
            else if (row is not null && row.TryGetValue(field.Id, out var item))
                field.ShowSeriesValue(item, "Aus der Liste");
            else
                field.ShowSeriesValue(null, "");
        }
        if (suggestedStationAction == StationPrepareButton)
            StationGuidanceNextAction.Text = LocalInputNext();
    }

    private void ClearLocalDataPreview()
    {
        if (!hasLocalDataResult) return;
        hasLocalDataResult = false;
        StationState.Text = "EINGABEN PRÜFEN";
        StationStateDetail.Text = "Die Eingaben haben sich geändert. Bitte erneut prüfen.";
        StationStateBorder.Background = Brushes.AliceBlue;
        SetStationGuidance(StationState.Text, StationStateDetail.Text, LocalInputNext(),
            StationProjectInfo.Text, Brushes.AliceBlue, StationPrepareButton);
        SetStatus("Lokale Prüfung ausstehend.");
    }

    private void ShowLocalProjectFailure()
    {
        ProjectPreflightPanel.Visibility = Visibility.Collapsed;
        ProjectPreflightIssuesGrid.ItemsSource = null;
        AcceptanceResult.Text = "Projektprüfung ausstehend.";
        ShowLocalProblem("PROJEKT NICHT GEPRÜFT", "Projektstand, Dateien oder Zugriff konnten nicht bestätigt werden.",
            "Unter „Projekte“ die Liste aktualisieren, Zugang prüfen und das Projekt erneut laden.", false);
    }

    private void CheckLocalStationData(CodingSessionDefinition definition)
    {
        ClearLocalDataPreview();
        try { ApplySeriesInput(); }
        catch (InvalidDataException ex)
        {
            StationSeriesStep.IsExpanded = true;
            ShowLocalProblem("SERIE PRÜFEN", ex.Message, "Nummer und Schrittweite korrigieren und erneut prüfen.", true);
            return;
        }

        // Every attempt must recheck the project, including the current library
        // access. Never reuse a previous manual preflight or a reader observation.
        try
        {
            var report = RunSelectedPreflight();
            DisplayProjectPreflight(report);
            AcceptanceResult.Text = ProjectPreflightSummary.Text;
            if (report.Status != "OK")
            {
                ShowLocalProblem("PROJEKT MUSS KORRIGIERT WERDEN", DescribePreflightFailure(report),
                    "Unter „Projekte“ die Befunde prüfen und das Projekt korrigieren.", false);
                return;
            }
        }
        catch
        {
            ShowLocalProjectFailure();
            return;
        }

        var values = stationFields.ToDictionary(f => f.Id, f => f.Value, StringComparer.OrdinalIgnoreCase);
        try { ShowLocalDataPreview(CodingSessionService.Preview(definition, values)); }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or ArgumentException or FormatException or OverflowException)
        {
            if (CodingSessionService.FindCardInputError(definition, values) is not { } issue)
            {
                ShowLocalProblem("DATEN NICHT GEPRÜFT", "Die Daten konnten nicht nach Projektvorgabe aufbereitet werden.",
                    "Eingaben, Profil und Kodierrezept prüfen.", true);
                return;
            }
            var field = stationFields.FirstOrDefault(f => f.Id == issue.Id);
            var next = "Eingabe korrigieren und erneut prüfen.";
            if (field is { FromSeries: true })
            {
                StationSeriesStep.IsExpanded = true;
                next = CurrentSeriesMode() == CodingSeriesMode.List
                    ? "Ersten Datensatz korrigieren und Liste neu laden." : "„Aktuelle Nummer“ korrigieren und erneut prüfen.";
            }
            ShowLocalProblem("EINGABE UNGÜLTIG", issue.Message, next, true);
            if (field is { FromSeries: false } && StationFieldsControl.ItemContainerGenerator.ContainerFromItem(field) is { } item)
                FindVisualChild<TextBox>(item)?.Focus();
        }
    }

    private void ShowLocalDataPreview((int Payloads, int Bytes) result)
    {
        hasLocalDataResult = true;
        StationState.Text = LocalPreviewTitle;
        StationStateDetail.Text = $"{result.Payloads} Nutzdatenblöcke · {result.Bytes} Byte. Keine Datei bereitgestellt, keine Nummer verbraucht.";
        StationStateBorder.Background = Brushes.AliceBlue;
        SetStationGuidance(LocalPreviewTitle, StationStateDetail.Text, "Prüfung abgeschlossen. Bei Änderungen erneut prüfen.",
            StationProjectInfo.Text, Brushes.AliceBlue);
        SetStatus("Projekt und Eingaben lokal geprüft. Keine Kartenaktion.");
    }

    private void ShowLocalProblem(string title, string reason, string next, bool input)
    {
        hasLocalDataResult = input;
        StationState.Text = title;
        StationStateDetail.Text = reason;
        StationStateBorder.Background = Brushes.MistyRose;
        SetStationGuidance(title, reason, next, StationProjectInfo.Text, Brushes.MistyRose,
            input ? StationPrepareButton : StationPreflightButton);
        SetStatus(title + " · " + next, true);
    }

    private void ResetStationReader()
    {
        stationReaderNext = null;
        stationReaderNeedsSetup = false;
        StationCardStepExplanation.Text = "Noch keine Abfrage. Nur eine freigegebene Testkarte verwenden.";
    }

    private string? syntheticReaderImage;
    private Func<TemporaryCardUid?, Task<OfficialReaderScan>>? syntheticReaderScan;

    // Discover the standard installation on disk. A matching path is never a trust decision.
    private string DiscoverInstalledHost()
    {
        var path = detectInstalledHost ? OfficialBridgeInspector.InstalledImage : syntheticReaderImage;
        return File.Exists(path) ? path : "";
    }

    private string? installationProblem;
    private bool OfficialHostAvailable => installationProblem is null && !RuntimeChanged && settings.RFiDGear.ExecutablePath.Length != 0 &&
        string.Equals(settings.RFiDGear.ExecutablePath, DiscoverInstalledHost(), StringComparison.OrdinalIgnoreCase);
    private string OfficialReaderHint => installationProblem is not null
        ? "RFiDGear gesperrt. Unter „Ordner und Leser“ den Hinweis beachten und „Installation prüfen“ wählen."
        : OfficialHostAvailable ? "Separates RFiDGear · Transpondererkennung ohne Schlüssel. Inventur und Schreiben noch gesperrt."
        : "Separates RFiDGear erforderlich. Unter „Ordner und Leser“ die Installation prüfen.";

    private void ShowOfficialInstallation(OfficialBridgeFiles? verified = null)
    {
        if (verified is not null && installationProblem is not null)
        {
            installationProblem = null;
            if (SeparateStation) ResetStationReader();
        }
        var present = OfficialHostAvailable;
        if (!present) WorkplaceRuntime.IsExpanded = true;
        RFiDGearVersionText.Text = installationProblem is not null
            ? $"RFiDGear {OfficialBridgeInspector.ReviewedVersion} (x64) · Installation nicht bestätigt"
            : verified is not null
            ? $"Paketdateien geprüft · RFiDGear {verified.Version} · {verified.ProgramFiles + verified.SharedExtensionFiles} Dateien"
            : present ? "Separates RFiDGear gefunden. Paketdateien vor jeder Abfrage prüfen."
            : $"RFiDGear {OfficialBridgeInspector.ReviewedVersion} (x64) im Standardordner erforderlich.";
        RFiDGearEvidenceText.Text = "Nur die separat geprüfte Installation wird verwendet. Frühere Programmpfade bleiben unberücksichtigt.";
        RFiDGearReaderText.Foreground = installationProblem is not null ? Brushes.Firebrick : (Brush)FindResource("TextBrush");
        RFiDGearReaderText.Text = installationProblem is not null
            ? installationProblem + " Danach „Installation prüfen“ wählen."
            : verified is not null ? $"RFiDGear {verified.Version} geprüft. Reader und Karte wurden nicht abgefragt."
            : present ? "Reader und Karte ungeprüft. Zur Erkennung eine freigegebene Testkarte verwenden." : OfficialReaderHint;
        HomeRFiDGearState.Text = installationProblem is not null ? OfficialReaderHint
            : present ? "RFiDGear gefunden · Reader und Karte ungeprüft." : "Projektarbeit auch ohne RFiDGear möglich.";
        RFiDGearCapabilitiesGrid.ItemsSource = new[]
        {
            new CapabilityRow("Projektvorschau", "Lokal", "Aus der gespeicherten Projekt- und Profilversion, ohne Schlüssel."),
            new CapabilityRow("Readerabfrage", installationProblem is not null ? "Gesperrt" : verified is not null ? "Paket geprüft" : "Ungeprüft", "Einmaliger Scan nach Bestätigung und Prozessprüfung."),
            new CapabilityRow("Inventur", "Ausstehend", "Vollständige Anwendungs- und Dateilisten fehlen."),
            new CapabilityRow("Kartenaufträge", "Gesperrt", BridgeWriteBlocked)
        };
    }

    // A failed package check must remain visible outside the technical expander.
    // Finding the same EXE again cannot clear a previously rejected installation.
    private void RejectOfficialInstallation(string reason)
    {
        installationProblem = reason;
        if (SeparateStation) ResetStationReader();
        ShowOfficialInstallation();
        SetStatus(reason, true);
    }

    private async void RefreshReaderSetup_Click(object sender, RoutedEventArgs e)
    {
        if (RuntimeChanged || readerSetupBusy || !detectInstalledHost) return;
        if (!TryBeginOperationStart(originalReader: true)) return;
        try
        {
            // Keep unsaved folder edits intact if the operator installed or removed the host.
            var image = DiscoverInstalledHost();
            settings.RFiDGear.ExecutablePath = image;
            if (savedWorkplace is { } saved) savedWorkplace = saved with { Runtime = image };
            RFiDGearExecutableText.Text = image;
            ShowOfficialInstallation();
            if (image.Length == 0)
            {
                RejectOfficialInstallation($"Bitte RFiDGear {OfficialBridgeInspector.ReviewedVersion} (x64) im Standardordner installieren.");
                return;
            }
            var files = await OfficialBridgeInspector.InspectInstallationAsync();
            ShowOfficialInstallation(files);
            SetStatus("Originalinstallation geprüft. Kein Programm gestartet und keine Karte abgefragt.");
        }
        catch (OfficialBridgeInstallationException ex) { RejectOfficialInstallation(ex.Message); }
        catch { RejectOfficialInstallation("Installationsdateien nicht lesbar. Bitte die Installation und die Leserechte prüfen."); }
        finally { EndOperationStart(); }
    }

    private async void OpenRFiDGearSettings_Click(object sender, RoutedEventArgs e)
    {
        if (!detectInstalledHost || !OfficialHostAvailable || readerSetupBusy)
        {
            OpenWorkplace_Click(sender, e);
            SetStatus("Bitte zuerst die separate Installation unter „Ordner und Leser“ prüfen.", true);
            return;
        }
        if (MessageBox.Show(this, "Keine Karte auflegen. In RFiDGear darf kein Projekt automatisch starten.\n\n" +
            "Geprüftes RFiDGear nur zur Einrichtung des Readers öffnen?", "Reader einrichten",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes ||
            !TryBeginOperationStart(originalReader: true)) return;
        try
        {
            await OfficialBridgeInspector.OpenReaderSettingsAsync(true);
            SetStatus("Reader in RFiDGear auswählen, speichern und RFiDGear danach schließen.");
        }
        catch (OfficialBridgeInstallationException ex) { RejectOfficialInstallation(ex.Message); }
        catch { SetStatus("RFiDGear konnte nicht sicher geöffnet werden. Installation prüfen und andere Instanzen schließen.", true); }
        finally { EndOperationStart(); }
    }

    private void PreviewStationPlan_Click(object sender, RoutedEventArgs e)
    {
        if (sender == StationPreviewPlanButton && (!StationIsCurrent || !StationPreviewPlanButton.IsEnabled)) return;
        if (sender == TestPreviewPlanButton && SeparateStation) { PreviewInspectionProject(); return; }
        var saved = SavedInspectionProject;
        try
        {
            var scope = OfficialBridgeWindow.Preview(saved, projectsDirectory, profileStore);
            MessageBox.Show(this, scope + "\n\nLokale Vorschau ohne Kartenaktion. " + BridgeWriteBlocked, "Prüfumfang",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch { SetStatus("Projektvorschau nicht möglich. Gespeichertes Projekt und Profilstände überprüfen.", true); }
    }

    private async Task ScanOfficialReaderAsync(bool fromStation)
    {
        if (fromStation && !StationIsCurrent || hostRun is not null || codingLaunch is not null ||
            CurrentTrackedLaunch() is not null || !TryBeginOperationStart(originalReader: true)) return;
        byte[]? pendingUid = null;
        var generation = inspectionGeneration;
        try
        {
            if (!OfficialHostAvailable)
            {
                ShowReaderObservation("READER NICHT VERFÜGBAR", "Die Originalinstallation fehlt oder wurde geändert.",
                    "Unter „Ordner und Leser“ die Installation prüfen.", fromStation, false);
                return;
            }
            if (detectInstalledHost)
            {
                if (MessageBox.Show(this, "Nur eine freigegebene Testkarte verwenden. In RFiDGear darf kein Projekt automatisch starten.\n\n" +
                    "SieEncode startet bei Bedarf das geprüfte RFiDGear mit externer Steuerung und fragt den Reader einmal ab. " +
                    "Es wird kein Projekt geladen und kein Schlüssel übergeben. Die Steuerung bleibt bis zum Schließen von RFiDGear aktiv.\n\n" +
                    "Reader jetzt abfragen?", "Transponder erkennen", MessageBoxButton.YesNo, MessageBoxImage.Question,
                    MessageBoxResult.No) != MessageBoxResult.Yes) return;
            }
            else if (syntheticReaderScan is null) return;

            const string waiting = "Originalinstallation und Programmverbindung werden geprüft.";
            ResetInspection("READER WIRD ABGEFRAGT", waiting, keepReference: !fromStation);
            StationCardStepExplanation.Text = "READER WIRD ABGEFRAGT";
            StationReaderHint.Text = stationReaderNext = "Bitte die Rückmeldung abwarten.";
            SetTestInspectionPresentation(StationCardStepExplanation.Text, waiting, stationReaderNext, Brushes.AliceBlue);
            SetStatus("Reader wird einmal abgefragt.");
            PresentInspectionHeader();
            DescribeInspectionSelection();
            TemporaryCardUid? receive = !fromStation && currentPage == "TestStation" && PageTestStation.IsVisible
                ? bytes => pendingUid = bytes.ToArray() : null;
            var scan = !detectInstalledHost ? await syntheticReaderScan!(receive)
                : receive is null ? await OfficialBridgeInspector.ScanReaderAsync(true)
                : await OfficialBridgeInspector.InspectTransponderAsync(true, receive);
            var (title, detail, next) = scan.State switch
            {
                OfficialReaderState.OneCard => ("EINE KARTE ERKANNT", $"{ChipName(scan)} · 0x{scan.TypeCode:X4} · Karteninhalt unbekannt.",
                    "RFiDGear nach der Abfrage schließen. Schreiben bleibt gesperrt."),
                OfficialReaderState.MultipleCards => ("MEHRERE KENNUNGEN GEMELDET", scan.CardCount is int count ? $"{count} Kennungen gemeldet. Keine Karte ausgewählt." : "Keine Karte ausgewählt.", "Nur eine Testkarte auflegen und erneut prüfen."),
                OfficialReaderState.NoCard => ("KEINE KARTE GEMELDET", "Der Reader meldet keine lesbare Karte.", "Kartenlage und Verbindung prüfen."),
                OfficialReaderState.NoReader => ("KEIN READER", "RFiDGear meldet keinen Reader.", "Reader anschließen und in RFiDGear einrichten."),
                OfficialReaderState.Busy => ("READER BELEGT", "Eine andere Abfrage läuft.", "Vorgang beenden und erneut prüfen."),
                _ => ("KARTE NICHT BEURTEILBAR", "Keine verlässliche Rückmeldung vom Reader.", "Kartenlage und Reader prüfen.")
            };
            if (scan.State != OfficialReaderState.OneCard)
                next = "RFiDGear nach der Abfrage schließen. " + next;
            ShowReaderObservation(title, detail, next, fromStation, scan.State == OfficialReaderState.OneCard,
                needsSetup: scan.State == OfficialReaderState.NoReader, scan: scan,
                identifier: generation == inspectionGeneration && currentPage == "TestStation" && PageTestStation.IsVisible
                    ? pendingUid : null);
        }
        catch (OfficialBridgeInstallationException ex)
        {
            RejectOfficialInstallation(ex.Message);
            ShowReaderObservation("INSTALLATION NICHT BESTÄTIGT", ex.Message,
                "RFiDGear gegebenenfalls schließen. Unter „Ordner und Leser“ erneut „Installation prüfen“ wählen.", fromStation, false);
        }
        catch
        {
            ShowReaderObservation("ABFRAGE NICHT BESTÄTIGT", "Kein auswertbarer Kartenbefund.",
                "RFiDGear schließen. Unter „Ordner und Leser“ die Installation prüfen und ohne Projekt erneut versuchen.", fromStation, false, needsSetup: true);
        }
        finally
        {
            if (pendingUid is not null) CryptographicOperations.ZeroMemory(pendingUid);
            EndOperationStart();
        }
    }

    private void ShowReaderObservation(string title, string detail, string next, bool fromStation, bool detected,
        bool needsSetup = false, OfficialReaderScan? scan = null, byte[]? identifier = null)
    {
        ResetInspection(title, detail, keepReference: !fromStation);
        DisplayInspectionScan(scan, identifier);
        ShowInspectionContext();
        var background = detected ? Brushes.AliceBlue : Brushes.LemonChiffon;
        SetTestInspectionPresentation(title, detail, next, background);
        if (StationIsCurrent)
        {
            var source = fromStation ? "Letzte Abfrage" : "Letzte Abfrage in „Karten untersuchen“";
            stationReaderNeedsSetup = needsSetup;
            StationCardStepExplanation.Text = $"{source} · {DateTime.Now:dd.MM. HH:mm:ss} · {title}" +
                (detected ? "\n" + detail : "");
            StationReaderHint.Text = stationReaderNext = next;
            if (fromStation && currentPage == "Station") StationCardStep.BringIntoView();
        }
        SetStatus(detected ? "Einmalige Readerabfrage beendet. Für einen neuen Befund erneut „Transponder erkennen“ wählen."
            : title + " · " + next, !detected);
    }
}
