using System.IO;
using System.Windows;
using System.Windows.Media;
using RFiDGear.Builder.Runtime;

namespace RFiDGear.Builder.App;

public partial class MainWindow
{
    private const string BridgeWriteBlocked =
        "Kartenaufträge sind bis zur Prüfung der Inventur, der Schlüsselübergabe und des Rücklesens gesperrt.";
    private const string InventoryPending =
        "Die Readerabfrage ermittelt weder Anwendungen noch Dateien. Karteninhalt und Eignung zum Beschreiben sind unbekannt.";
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
    }

    private void ClearLocalDataPreview()
    {
        if (StationState.Text != LocalPreviewTitle) return;
        StationState.Text = "EINGABEN PRÜFEN";
        StationStateDetail.Text = "Die bisherige Prüfung gilt nicht mehr.";
        SetStationGuidance(StationState.Text, StationStateDetail.Text, "„Daten lokal prüfen“ wählen.",
            BridgeWriteBlocked, Brushes.AliceBlue, StationPrepareButton);
    }

    private void ShowLocalDataPreview((int Payloads, int Bytes) result)
    {
        StationState.Text = LocalPreviewTitle;
        StationStateDetail.Text = $"{result.Payloads} Nutzdatenblöcke · {result.Bytes} Byte. Keine Datei bereitgestellt, keine Nummer verbraucht.";
        StationStateBorder.Background = Brushes.AliceBlue;
        SetStationGuidance(LocalPreviewTitle, StationStateDetail.Text, "Die Werte lassen sich weiter bearbeiten.",
            BridgeWriteBlocked, Brushes.AliceBlue, StationPrepareButton);
        SetStatus("Lokale Prüfung abgeschlossen. Es wurde keine Karte gelesen oder beschrieben.");
    }

    private string? syntheticReaderImage;
    private Func<Task<OfficialReaderScan>>? syntheticReaderScan;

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
        if (verified is not null) installationProblem = null;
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
        var saved = selectedProject is not null && selectedProject == stationProject ? stationSource : selectedProject;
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

            ResetInspection("READER WIRD ABGEFRAGT", "Originalinstallation und Programmverbindung werden geprüft.");
            var scan = detectInstalledHost ? await OfficialBridgeInspector.ScanReaderAsync(true) : await syntheticReaderScan!();
            var (title, detail, next) = scan.State switch
            {
                OfficialReaderState.OneCard => ("EINE KARTE ERKANNT", $"RFiDGear meldet den Kartentyp 0x{scan.TypeCode:X}. " + InventoryPending,
                    "RFiDGear nach der Prüfung schließen. Die Erkennung gibt keine Kartenaktion frei."),
                OfficialReaderState.MultipleCards => ("MEHRERE KARTEN GEMELDET", "Keine Karte ausgewählt.", "Nur eine Testkarte auflegen und erneut prüfen."),
                OfficialReaderState.NoCard => ("KEINE KARTE GEMELDET", "Der Reader meldet keine lesbare Karte.", "Kartenlage und Verbindung prüfen."),
                OfficialReaderState.NoReader => ("KEIN READER", "RFiDGear meldet keinen Reader.", "Reader anschließen und in RFiDGear einrichten."),
                OfficialReaderState.Busy => ("READER BELEGT", "Eine andere Abfrage läuft.", "Vorgang beenden und erneut prüfen."),
                _ => ("KARTE NICHT BEURTEILBAR", "Keine verlässliche Rückmeldung vom Reader.", "Kartenlage und Reader prüfen.")
            };
            if (scan.State != OfficialReaderState.OneCard)
                next = "RFiDGear nach der Abfrage schließen. " + next;
            ShowReaderObservation(title, detail, next, fromStation, scan.State == OfficialReaderState.OneCard);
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
                "RFiDGear schließen. Unter „Ordner und Leser“ die Installation prüfen und ohne Projekt erneut versuchen.", fromStation, false);
        }
        finally { EndOperationStart(); }
    }

    private void ShowReaderObservation(string title, string detail, string next, bool fromStation, bool detected)
    {
        ResetInspection(title, detail);
        ShowInspectionContext();
        var background = detected ? Brushes.AliceBlue : Brushes.LemonChiffon;
        SetTestInspectionPresentation(title, detail, next, background);
        if (StationIsCurrent)
        {
            StationState.Text = title;
            StationStateDetail.Text = detail;
            SetStationGuidance(title, detail, next, fromStation ? "Readerabfrage ohne Projektvergleich" :
                "Letzte Abfrage unter „Karten untersuchen“ · ohne Projektvergleich", background);
        }
        SetStatus(title + " · " + detail, !detected);
    }
}
