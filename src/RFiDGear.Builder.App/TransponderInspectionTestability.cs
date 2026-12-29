using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.Runtime;

namespace RFiDGear.Builder.App;

public partial class MainWindow
{
    // Runs only in the isolated dialog harness, through the same buttons as the operator.
    private void VerifyTransponderInspection(Action<Button> click, List<string> checks)
    {
        static void Check(bool success, string reason)
        {
            if (!success) throw new InvalidOperationException("Transponderanalyse · " + reason);
        }

        void Review(string name)
        {
            var directory = Environment.GetEnvironmentVariable("SIEENCODE_UI_REVIEW_DIRECTORY");
            if (string.IsNullOrWhiteSpace(directory)) return;
            Check(InspectionUid.Text.Length == 0, "Offene UID bei der Layoutprüfung.");
            UpdateLayout();
            SaveWorkspaceReview(directory, $"Transponder-{name}.png");
        }

        static void Expire(DispatcherTimer timer)
        {
            var original = timer.Interval;
            var frame = new DispatcherFrame();
            var guard = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            void Finish(object? sender, EventArgs e) => frame.Continue = false;
            try
            {
                guard.Tick += Finish;
                guard.Start();
                timer.Tick += Finish;
                timer.Interval = TimeSpan.FromMilliseconds(10);
                Dispatcher.PushFrame(frame);
            }
            finally
            {
                guard.Stop();
                timer.Tick -= Finish;
                timer.Interval = original;
            }
        }

        string Value(string key) =>
            InspectionFields.Items.Cast<KeyValuePair<string, string>>().Single(field => field.Key == key).Value;

        void Select(TreeViewItem item)
        {
            item.IsSelected = true;
            UpdateLayout();
            Check(item.IsVisible && InspectionTree.SelectedItem == item && InspectionUid.Text == "",
                "Auswahl nicht erreichbar oder UID übernommen.");
        }

        if (detectInstalledHost || syntheticReaderScan is null || stationSource is null)
            throw new InvalidOperationException("Isolierte Readerquelle fehlt.");
        var previous = syntheticReaderScan;
        var source = stationSource.SourcePath;
        var before = ConcurrentFileWriter.Capture(source);
        var stored = ConcurrentFileWriter.Capture(settingsStore.SettingsPath);
        var requests = 0;
        var interrupted = new TaskCompletionSource<OfficialReaderScan>();
        syntheticReaderScan = receive =>
        {
            if (receive is null || !operationStartInProgress || TestAnalyzeCardButton.IsEnabled)
                throw new InvalidOperationException("Abfrage nicht isoliert.");
            requests++;
            if (requests == 2) return Task.FromResult(new OfficialReaderScan(OfficialReaderState.MultipleCards) { CardCount = 3 });
            if (requests == 3) return Task.FromException<OfficialReaderScan>(new IOException("private-fixture"));
            if (requests == 4) return Task.FromResult(new OfficialReaderScan(OfficialReaderState.NoCard) { CardCount = 0 });
            var changed = requests == 6;
            byte[] identifier = changed ? [1, 2, 3, 5] : [0, 1, 2, 3, 4, 5, 6];
            receive(identifier);
            Array.Clear(identifier);
            if (requests == 8) return interrupted.Task;
            return Task.FromResult(new OfficialReaderScan(OfficialReaderState.OneCard,
                changed ? 0x5001 : requests == 7 ? 0x7300 : 0x6200) { CardCount = 1, UidByteCount = identifier.Length });
        };
        try
        {
            click(NavTestStationButton);
            Check(CardInspector.IsVisible && InspectionCard.IsSelected && !InspectionReveal.IsVisible &&
                !WorkspaceNavigationBar.IsVisible &&
                !InspectionDiscard.IsVisible && !TestMaintenanceActions.IsVisible && requests == 0,
                "Alte Kennung, Kartenaktion oder automatische Abfrage beim Einstieg.");
            Review("start");
            click(TestAnalyzeCardButton);
            Check(requests == 1 && InspectionHeading.Text == "MIFARE DESFire EV2 · 4K" &&
                Value("Typcode") == "0x6200" && Value("Kennung (UID)").Contains("7 Byte") &&
                InspectionUid.Text == "" && InspectionReveal.IsVisible && !TestOpenInventoryPdfButton.IsEnabled &&
                !StationStartAutoModeButton.IsEnabled && !TestProjectRecognitionButton.IsEnabled &&
                inspectionUid is not null && revealLimit.Interval == TimeSpan.FromSeconds(15),
                "Einzelkarte falsch dargestellt oder Rechte ausgeweitet.");
            Review("karte");
            var buffer = inspectionUid!;
            click(InspectionReveal);
            Check(InspectionUid.Text == "Reader · 00 01 02 03 04 05 06", "Führende Null oder Readerfolge fehlt.");
            InspectionReverse.IsChecked = true;
            Check(InspectionUid.Text == "Umgekehrt · 06 05 04 03 02 01 00" && buffer[0] == 0,
                "Geänderte Readerkennung oder fehlende Bytefolge.");
            Expire(revealLimit);
            Check(InspectionUid.Visibility == Visibility.Collapsed && InspectionUid.Text == "" &&
                InspectionReverse.IsChecked == false && !revealLimit.IsEnabled, "UID nach Zeitablauf noch sichtbar.");
            click(InspectionReveal);
            Select(InspectionChip);
            Check(Value("Größenklasse") == "4K" && Value("Freier Speicher") == "Nicht ausgelesen",
                "Größenklasse als freier Speicher übernommen.");
            Review("chip");
            Select(InspectionContents);
            Check(Value("Anwendungen (AIDs)") == "Nicht ausgelesen" && !TestDeepAnalyzeButton.IsEnabled,
                "Fehlende Inventur als leer dargestellt.");
            Select(InspectionCard);
            click(InspectionRemember);
            Check(InspectionCompare.IsSelected && identifiersEqual is null && requests == 1,
                "Referenz mit sich selbst verglichen oder Reader erneut gestartet.");
            click(TestAnalyzeCardButton);
            Check(requests == 2 && buffer.All(value => value == 0) && InspectionCompare.IsSelected &&
                identifiersEqual is null && TestInspectionSummary.Text.Contains("3 Kennungen") && inspectionUid is null,
                "Mehrere Karten mit alter UID ausgewertet.");
            click(TestAnalyzeCardButton);
            Check(requests == 3 && identifiersEqual is null && inspectionReference is not null &&
                TestInspectionState.Text == "ABFRAGE NICHT BESTÄTIGT", "Fehlversuch als Vergleich gezählt.");
            click(TestAnalyzeCardButton);
            Check(requests == 4 && identifiersEqual is null && inspectionUid is null &&
                TestInspectionState.Text == "KEINE KARTE GEMELDET", "Leeres Feld als Vergleich gezählt.");
            click(TestAnalyzeCardButton);
            Check(requests == 5 && identifiersEqual == true && InspectionHeading.Text == "Kennung stimmt überein" &&
                !TestProjectRecognitionButton.IsEnabled && !StationStartAutoModeButton.IsEnabled,
                "Übereinstimmung fehlt oder gibt Kartenaktionen frei.");
            click(TestAnalyzeCardButton);
            Check(requests == 6 && identifiersEqual == false && Value("Typcode").Contains("abweichend") &&
                Value("Letzte Abfrage").Contains("Unbekannter Kartentyp"), "Geänderte oder unbekannte Karte falsch zugeordnet.");
            Review("vergleich");
            click(InspectionSetReference);
            Check(identifiersEqual is null, "Ersetzen der Referenz hat den alten Vergleich behalten.");
            click(InspectionForget);
            Check(inspectionReference is null && inspectionUid is not null && InspectionCard.IsSelected,
                "Entfernen der Referenz hat den Einzelbefund verändert.");
            Expire(identifierLimit);
            Check(inspectionUid is null && !InspectionReveal.IsVisible && !InspectionRemember.IsVisible,
                "Kennung nach Ablauf der Aufbewahrung verfügbar.");
            checks.Add("Transponderanalyse · Typ, UID-Reihenfolge, Sichtdauer, Vergleich, fehlende oder mehrere Karten und unbekannter Typ.");

            click(InspectionDiscard);
            Select(InspectionContents);
            click(InspectionViewProject);
            click(TestChooseProjectButton);
            Check(ProjectCompareHint.IsVisible && ProjectCompareHint.Text.Contains("Projektvorgaben"), "Rückweg zur Auswahl fehlt.");
            click(BackButton);
            Check(InspectionProject.IsSelected && TestPreviewPlanButton.IsVisible, "Projektwahl führt nicht zu den Vorgaben zurück.");
            click(TestPreviewPlanButton);
            Check(InspectionProject.IsExpanded && inspectionPlan is not null && InspectionProject.Items.Count > 0 &&
                Value("Anwendungen") == inspectionPlan.Applications.Length.ToString() &&
                InspectionSource.Text.Contains("SOLLWERTE") && requests == 6, "Prüfumfang fehlt oder hat den Reader aufgerufen.");
            Review("projekt");
            var application = InspectionProject.Items.Cast<TreeViewItem>().First(node => node.HasItems);
            application.IsExpanded = true;
            Select(application);
            Check(Value("Schlüsselplätze") != "" && Value("KeySettings").StartsWith("0x"), "Anwendung ohne Vorgaben.");
            Review("anwendung");
            ExpertModeToggle.IsChecked = true;
            UpdateLayout();
            Check(WorkspaceAcceptanceButton.IsVisible && InspectionFileStrip.IsVisible &&
                Value("Masterkey änderbar") is "Ja" or "Nein" && !TestMaintenanceActions.IsVisible,
                "Fachansicht verliert Berechtigungen oder zeigt eine Schreibaktion.");
            Review("experte");
            ExpertModeToggle.IsChecked = false;
            UpdateLayout();
            var file = (TreeViewItem)application.Items[0];
            var shortcut = FindVisualChild<Button>(InspectionFileStrip);
            Check(shortcut is not null && InspectionFileStrip.Items.Count == application.Items.Count,
                "Direkte Dateiauswahl fehlt.");
            click(shortcut!);
            Check(file.IsSelected && !InspectionFileStrip.IsVisible && !WorkspaceNavigationBar.IsVisible,
                "Dateiauswahl führt nicht zum passenden Eintrag.");
            var expected = (InspectionProjectScope.PlannedFile)file.Tag;
            Check(InspectionHeading.Text.Contains(((InspectionProjectScope.Application)application.Tag).Aid) &&
                Value("Größe") == $"{expected.Size} Byte" && Value("Schreiben") == $"Platz {expected.Write}" &&
                Value("Rechte ändern") == $"Platz {expected.Change}" && InspectionSource.Text.Contains("SOLLWERTE") &&
                !TestProjectRecognitionButton.IsEnabled && !TestDeepAnalyzeButton.IsEnabled &&
                lastCardRecognitionReport is null && operationSession is null && requests == 6,
                "Dateivorgabe falsch oder als Kartenbefund gewertet.");
            Check(InspectionFields.TranslatePoint(new Point(0, InspectionFields.ActualHeight), PageTestStation).Y <=
                PageTestStation.ViewportHeight, "Rechte bei Mindestgröße nicht vollständig sichtbar.");
            Review("datei");
            Select(InspectionProject);
            File.Move(source, source + ".inspection-fixture");
            try
            {
                click(TestPreviewPlanButton);
                Check(inspectionPlan is null && InspectionProject.Items.Count == 0 &&
                    InspectionHeading.Text == "Vorgaben nicht verfügbar" && !InspectionFields.HasItems,
                    "Nicht verfügbare Projektquelle zeigt weiter alte Dateivorgaben.");
            }
            finally { File.Move(source + ".inspection-fixture", source); }
            click(TestPreviewPlanButton);
            Check(inspectionPlan is not null && requests == 6 && ConcurrentFileWriter.Capture(source) == before,
                "Projektvorschau nicht wiederhergestellt.");
            checks.Add("Projektvorgaben · Anwendung und Datei aufklappbar, Rechte getrennt vom Ist, Quelle unverändert, veraltete Vorschau verworfen.");

            click(TestAnalyzeCardButton);
            Check(requests == 7 && InspectionCard.IsSelected && InspectionHeading.Text.Contains("EV3"),
                "Neue Kartenabfrage führt nicht zur Einzelkarte.");
            click(InspectionRemember);
            click(InspectionDiscard);
            Check(inspectionReference is null && inspectionUid is null && inspectionScan is null &&
                TestInspectionContext.Visibility == Visibility.Collapsed && !InspectionDiscard.IsVisible &&
                !StationCardStepExplanation.Text.Contains("7300") && inspectionPlan is not null,
                "Befund nicht vollständig verworfen oder lokaler Plan verändert.");
            click(TestAnalyzeCardButton);
            Check(requests == 8 && operationStartInProgress && !InspectionReveal.IsVisible,
                "Kennung vor abgeschlossenem Lesevorgang sichtbar.");
            click(NavStationButton);
            click(NavTestStationButton);
            interrupted.SetResult(new OfficialReaderScan(OfficialReaderState.OneCard, 0x6200) { CardCount = 1, UidByteCount = 7 });
            Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Check(!operationStartInProgress && inspectionUid is null && inspectionPlan is null &&
                !InspectionReveal.IsVisible && InspectionProject.Items.Count == 0 && TestAnalyzeCardButton.IsEnabled,
                "Späte Readerantwort oder alte Projektdetails über Seitenwechsel übernommen.");
            click(TestAnalyzeCardButton);
            click(InspectionRemember);
            Select(InspectionCard);
            click(InspectionReveal);
            click(NavStationButton);
            Check(inspectionReference is null && inspectionUid is null && InspectionUid.Text == "" &&
                !identifierLimit.IsEnabled && !revealLimit.IsEnabled && requests == 9 &&
                ConcurrentFileWriter.Capture(settingsStore.SettingsPath) == stored,
                "Kennung, Referenz oder Timer blieben nach Verlassen oder in Einstellungen zurück.");
            checks.Add("Kartenstatus · Befund verwerfen, späte Antwort und Seitenwechsel ohne übernommene Kennung, neun ausdrückliche synthetische Abfragen.");
        }
        finally
        {
            syntheticReaderScan = previous;
            LeaveTransponderInspection();
        }
    }
}
