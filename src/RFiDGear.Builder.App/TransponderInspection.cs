using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.Runtime;

namespace RFiDGear.Builder.App;

public partial class MainWindow
{
    // This state belongs to this page only. The station never receives an identifier,
    // a reference or a decision about a card. None of these objects enter a report.
    private OfficialReaderScan? inspectionScan;
    private DateTimeOffset inspectionTime;
    private byte[]? inspectionUid;
    private InspectionReference? inspectionReference;
    private bool? identifiersEqual;
    private int inspectionGeneration;
    private readonly DispatcherTimer revealLimit = new() { Interval = TimeSpan.FromSeconds(15) };
    private readonly DispatcherTimer identifierLimit = new() { Interval = TimeSpan.FromMinutes(2) };

    // Retain a per-reference comparison tag, not a second displayable identifier.
    private sealed class InspectionReference : IDisposable
    {
        private readonly HMACSHA256 comparison = new();
        private readonly byte[] tag;
        public OfficialReaderScan Scan { get; }
        public DateTimeOffset Time { get; }

        public InspectionReference(OfficialReaderScan scan, DateTimeOffset time, byte[] uid)
        {
            Scan = scan;
            Time = time;
            tag = comparison.ComputeHash(uid);
        }

        public bool Matches(byte[] candidate) =>
            CryptographicOperations.FixedTimeEquals(tag, comparison.ComputeHash(candidate));

        public void Dispose()
        {
            comparison.Dispose();
            CryptographicOperations.ZeroMemory(tag);
        }
    }

    private void InitializeTransponderInspection()
    {
        revealLimit.Tick += (_, _) => HideInspectionUid();
        identifierLimit.Tick += (_, _) => { DropInspectionUid(); DescribeInspectionSelection(); };
        Deactivated += (_, _) => HideInspectionUid();
        Closed += (_, _) => LeaveTransponderInspection();
    }

    private void PresentTransponderInspection()
    {
        var separate = SeparateStation;
        var legacy = ShowWhen(!separate);
        CardInspector.Visibility = ShowWhen(separate);
        TestProjectComparisonActions.Visibility = InspectionNextLabel.Visibility = InspectionIntro.Visibility = legacy;
        PresentInspectionHeader();
        TestReaderHint.Visibility = ShowWhen(!separate || !TestAnalyzeCardButton.IsEnabled && !operationStartInProgress);
        TestInspectionDetails.Visibility = ShowWhen(!separate || lastCardRecognitionReport is not null);
        TestAdditionalAnalysis.Visibility = ShowWhen(!separate || TestOpenInventoryPdfButton.IsEnabled);
        // Keep one set of project actions and the original test/report workflow.
        if (separate && TestProjectComparisonActions.Content == TestProjectTools)
        {
            TestProjectComparisonActions.Content = null;
            TestProjectTools.Margin = new Thickness(0);
            InspectionProjectSlot.Children.Add(TestProjectTools);
            InspectionCard.IsSelected = true;
        }
        else if (!separate && InspectionProjectSlot.Children.Contains(TestProjectTools))
        {
            LeaveTransponderInspection();
            InspectionProjectSlot.Children.Remove(TestProjectTools);
            TestProjectTools.Margin = new Thickness(12, 6, 12, 10);
            TestProjectComparisonActions.Content = TestProjectTools;
            InspectionDiscard.Visibility = Visibility.Collapsed;
        }
        if (!separate) return;
        if (previewProject is not null && previewProject != SavedInspectionProject) ClearInspectionPlan();
        if (previewProject is not null)
            TestProjectInfo.Text = $"Projekt · {previewProject.Name} · {previewProject.BaseProfile}";
        InspectionDiscard.Visibility = ShowWhen(inspectionReference is not null || TestInspectionContext.Visibility == Visibility.Visible);
        InspectionDiscard.IsEnabled = !operationStartInProgress;
        DescribeInspectionSelection();
    }

    private void PresentInspectionHeader()
    {
        var separate = SeparateStation;
        var observed = separate && TestInspectionContext.Visibility == Visibility.Visible;
        InspectionHeadline.Text = observed ? TestInspectionState.Text : separate ? "Einzelabfrage ohne Projekt" : "Transponder untersuchen";
        TestInspectionState.Visibility = ShowWhen(!observed);
        TestInspectionResultBorder.Visibility = ShowWhen(!separate || observed || operationStartInProgress);
        TestInspectionResultBorder.Padding = separate ? new Thickness(12, 8, 12, 8) : new Thickness(14, 12, 14, 12);
        TestInspectionResultBorder.Margin = separate ? new Thickness(4, 6, 4, 0) : new Thickness(4, 12, 4, 2);
        TestInspectionSummary.Margin = new Thickness(0, observed ? 0 : 5, 0, 0);
    }

    private void LeaveTransponderInspection()
    {
        inspectionGeneration++;
        DropInspectionUid();
        ForgetReference();
        ClearInspectionPlan();
        InspectionCard.IsSelected = true;
    }

    private void InvalidateInspectionScan(bool keepReference)
    {
        DropInspectionUid();
        inspectionScan = null;
        identifiersEqual = null;
        if (!keepReference) ForgetReference();
    }

    private void DisplayInspectionScan(OfficialReaderScan? scan, byte[]? identifier)
    {
        inspectionScan = scan;
        inspectionTime = DateTimeOffset.Now;
        if (scan is { State: OfficialReaderState.OneCard, CardCount: 1 } &&
            identifier is { Length: > 0 } && identifier.Length == scan.UidByteCount)
        {
            inspectionUid = identifier.ToArray();
            identifiersEqual = inspectionReference?.Matches(identifier);
            identifierLimit.Start();
        }
        if (inspectionReference is null) InspectionCard.IsSelected = true;
        else InspectionCompare.IsSelected = true;
        if (currentPage == "TestStation") PageTestStation.ScrollToTop();
    }

    private void InspectionDiscard_Click(object sender, RoutedEventArgs e)
    {
        if (operationStartInProgress || !SeparateStation) return;
        ResetInspection("Noch keine Karte untersucht", "Karteninhalt und freier Speicher sind unbekannt.");
        TestInspectionNextAction.Text = "Eine Testkarte auflegen und „Transponder erkennen“ wählen.";
        InspectionCard.IsSelected = true;
        SetStatus("Readerbefund und Vergleich verworfen.");
        RefreshOperationButtons();
    }

    private void DropInspectionUid()
    {
        HideInspectionUid();
        identifierLimit.Stop();
        if (inspectionUid is not null) CryptographicOperations.ZeroMemory(inspectionUid);
        inspectionUid = null;
        InspectionIdentifier.Visibility = Visibility.Collapsed;
    }

    private void HideInspectionUid()
    {
        revealLimit.Stop();
        InspectionUid.Text = "";
        InspectionUid.Visibility = InspectionReverse.Visibility = Visibility.Collapsed;
        InspectionReverse.IsChecked = false;
        InspectionReveal.Content = "UID 15 s anzeigen";
        InspectionRemember.Visibility = Visibility.Visible;
    }

    private void InspectionReveal_Click(object sender, RoutedEventArgs e)
    {
        if (revealLimit.IsEnabled) { HideInspectionUid(); return; }
        if (operationStartInProgress || inspectionUid is null || !InspectionCard.IsSelected ||
            !PageTestStation.IsVisible || currentPage != "TestStation") return;
        InspectionUid.Visibility = InspectionReverse.Visibility = Visibility.Visible;
        InspectionRemember.Visibility = Visibility.Collapsed;
        InspectionReveal.Content = "UID ausblenden";
        revealLimit.Start();
        DrawInspectionUid();
    }

    private void InspectionOrder_Changed(object sender, RoutedEventArgs e)
    {
        if (revealLimit.IsEnabled) DrawInspectionUid();
    }

    private void DrawInspectionUid()
    {
        if (inspectionUid is not { } uid) return;
        var reverse = InspectionReverse.IsChecked == true;
        var order = reverse ? "Umgekehrt" : "Reader";
        InspectionUid.Text = order + " · " + string.Join(" ", Enumerable.Range(0, uid.Length)
            .Select(i => uid[reverse ? uid.Length - 1 - i : i].ToString("X2")));
    }

    private void InspectionRemember_Click(object sender, RoutedEventArgs e)
    {
        if (operationStartInProgress || inspectionUid is null || inspectionScan is null) return;
        HideInspectionUid();
        ForgetReference();
        inspectionReference = new(inspectionScan, inspectionTime, inspectionUid);
        InspectionCompare.IsSelected = true;
        DescribeInspectionSelection();
    }

    private void ForgetReference()
    {
        inspectionReference?.Dispose();
        inspectionReference = null;
        identifiersEqual = null;
    }

    private void InspectionForget_Click(object sender, RoutedEventArgs e)
    {
        ForgetReference();
        InspectionCard.IsSelected = true;
    }

    private static string ChipName(OfficialReaderScan scan)
    {
        if (scan.TypeCode is not int code) return "Typ unbekannt";
        var type = OfficialReaderType.Describe(code);
        return type.SizeClass is null ? type.Name : $"{type.Name} · {type.SizeClass}";
    }

    private void InspectionTree_Changed(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        HideInspectionUid();
        DescribeInspectionSelection();
    }

    private void InspectionViewProject_Click(object sender, RoutedEventArgs e) => InspectionProject.IsSelected = true;

    private void InspectionDetails(string title, string explanation, params (string Key, string Value)[] rows)
    {
        InspectionHeading.Text = title;
        InspectionExplanation.Text = explanation;
        InspectionFields.ItemsSource = rows.Select(row => new KeyValuePair<string, string>(row.Key, row.Value)).ToArray();
    }

    private void DescribeInspectionSelection()
    {
        if (!SeparateStation || InspectionTree.SelectedItem is not TreeViewItem item) return;
        var card = inspectionScan is { State: OfficialReaderState.OneCard, TypeCode: not null } ? inspectionScan : null;
        var project = item == InspectionProject || item.Tag is InspectionProjectScope.Application or InspectionProjectScope.PlannedFile;
        var compare = item == InspectionCompare;
        var canCompare = !operationStartInProgress && inspectionUid is not null;
        InspectionSource.Text = project ? "PROJEKT · SOLLWERTE" : compare ? "LOKALER VERGLEICH" :
            inspectionScan is null ? "KARTENANALYSE" : $"READER · {inspectionTime:HH:mm:ss} · MOMENTAUFNAHME";
        InspectionIdentifier.Visibility = ShowWhen(item == InspectionCard && canCompare);
        InspectionSetup.Visibility = ShowWhen(!project && !operationStartInProgress &&
            (!OfficialHostAvailable || inspectionScan?.State == OfficialReaderState.NoReader));
        InspectionViewProject.Visibility = ShowWhen(item == InspectionContents);
        InspectionSetReference.Visibility = ShowWhen(compare && canCompare &&
            (inspectionReference is null || identifiersEqual.HasValue));
        InspectionSetReference.Content = inspectionReference is null ? "Als Referenz übernehmen" : "Referenz ersetzen";
        InspectionRemember.Content = InspectionSetReference.Content;
        InspectionForget.Visibility = ShowWhen(compare && inspectionReference is not null && !operationStartInProgress);
        InspectionProjectSlot.Visibility = ShowWhen(item == InspectionProject);
        var files = (item.Tag as InspectionProjectScope.Application)?.Files;
        InspectionFileStrip.ItemsSource = files;
        InspectionFileStrip.Visibility = ShowWhen(files is { Length: > 0 });

        if (project) { DescribeProjectSelection(item); return; }
        if (compare) { DescribeComparison(); return; }
        if (item == InspectionContents)
        {
            InspectionDetails("Kartenbelegung unbekannt",
                "Die Readerabfrage liefert keine vollständigen Listen. Auch eine erkannte Karte kann bereits Anwendungen enthalten. Die Projektvorgaben zeigen nur, was geplant ist.",
                ("Anwendungen (AIDs)", "Nicht ausgelesen"), ("Dateien", "Nicht ausgelesen"),
                ("PICC-Einstellungen", "Nicht ausgelesen"));
            return;
        }
        if (item == InspectionChip)
        {
            var size = card?.TypeCode is int code ? OfficialReaderType.Describe(code).SizeClass : null;
            InspectionDetails("Chip und Speicher",
                "Die Größenklasse stammt aus dem Typcode. Freier Speicher und Produktionsdaten lassen sich daraus nicht ableiten.",
                ("Größenklasse", size ?? "Unbekannt"), ("Freier Speicher", "Nicht ausgelesen"),
                ("Hardwareversion", "Nicht ausgelesen"), ("Produktionsdatum", "Nicht ausgelesen"),
                ("ATQA / SAK", "Nicht ausgelesen"));
            return;
        }
        if (card is null)
        {
            if (TestInspectionContext.Visibility != Visibility.Visible)
                InspectionDetails(operationStartInProgress ? "Abfrage läuft" : "Eine Testkarte untersuchen",
                    "Nur am freigegebenen Testplatz eine einzelne Testkarte auflegen und „Transponder erkennen“ bestätigen. Es werden keine Schlüssel übergeben.",
                    ("Mit Reader", "Typ und Kennung prüfen"), ("Ohne Reader", "Projektvorgaben ansehen"));
            else
                InspectionDetails("Karteninhalt unbekannt",
                    "Erst bei genau einer gemeldeten Kennung lassen sich Typ und UID anzeigen. Für die Projektvorgaben ist kein Reader nötig.",
                    ("Kennungen", inspectionScan?.CardCount?.ToString() ?? "Nicht ermittelt"), ("Schreiben", "Gesperrt"));
            return;
        }
        var uid = card.UidByteCount is int length ? $"{length} Byte" : "Länge unbekannt";
        InspectionDetails(ChipName(card),
            canCompare ? "UID nur vor Blicken geschützt anzeigen. Das Umkehren der Bytefolge gilt nur für die Anzeige." :
                "Für eine erneute UID-Anzeige die Karte hier noch einmal erkennen.",
            ("Typcode", $"0x{card.TypeCode:X4}"), ("Kennung (UID)", uid + (canCompare ? "" : " · nicht mehr verfügbar")),
            ("Karteninhalt", "Unbekannt · keine Inventur"));
    }

    private void DescribeComparison()
    {
        if (inspectionReference is not { } previous)
        {
            InspectionDetails("Zwei Abfragen vergleichen",
                "Eine Karte erkennen und als Referenz übernehmen. Dann erneut „Transponder erkennen“ wählen. " +
                "Die Referenz gilt nur auf dieser Seite.");
            return;
        }
        var first = $"{previous.Time:HH:mm:ss} · {ChipName(previous.Scan)}";
        if (identifiersEqual is not bool same || inspectionScan is null)
        {
            InspectionDetails("Zweite Einzelkarte abfragen",
                "Dieselbe Karte erneut auflegen oder eine andere Testkarte verwenden. Oben „Transponder erkennen“ wählen.",
                ("Referenz", first), ("Vergleich", "Neue Einzelabfrage erforderlich"));
            return;
        }
        var sameType = previous.Scan.TypeCode == inspectionScan.TypeCode;
        InspectionDetails(same ? "Kennung stimmt überein" : "Kennung weicht ab",
            "Verglichen wird die Bytefolge aus RFiDGear. Wechselnde Kennungen sind möglich. Eine gleiche UID belegt weder Echtheit noch gleichen Inhalt.",
            ("Referenz", first), ("Letzte Abfrage", $"{inspectionTime:HH:mm:ss} · {ChipName(inspectionScan)}"),
            ("Typcode", $"0x{previous.Scan.TypeCode:X4} → 0x{inspectionScan.TypeCode:X4} · " + (sameType ? "gleich" : "abweichend")),
            ("UID-Länge", $"{previous.Scan.UidByteCount} → {inspectionScan.UidByteCount} Byte"));
    }

    private ProjectCatalogEntry? SavedInspectionProject =>
        selectedProject is not null && selectedProject == stationProject ? stationSource : selectedProject;
    private ProjectCatalogEntry? previewProject;
    private InspectionProjectScope? inspectionPlan;
    private string? inspectionPlanProblem;

    private void ClearInspectionPlan()
    {
        previewProject = null;
        inspectionPlan = null;
        inspectionPlanProblem = null;
        InspectionProject.Items.Clear();
        InspectionProject.IsExpanded = false;
        TestPreviewPlanButton.Content = "Prüfumfang anzeigen";
    }

    private void PreviewInspectionProject()
    {
        if (!TestPreviewPlanButton.IsEnabled || operationStartInProgress) return;
        InspectionProject.IsSelected = true;
        ClearInspectionPlan();
        var saved = SavedInspectionProject;
        try
        {
            InspectionProjectScope? scope = null;
            var summary = OfficialBridgeWindow.Preview(saved, projectsDirectory, profileStore, result => scope = result);
            if (scope is null) inspectionPlanProblem = summary;
            else
            {
                foreach (var app in scope.Applications)
                {
                    var node = new TreeViewItem
                    {
                        Header = $"AID {app.Aid} · {app.Files.Length} {(app.Files.Length == 1 ? "Datei" : "Dateien")}",
                        Tag = app, FontWeight = FontWeights.Normal, IsExpanded = scope.Applications.Length == 1
                    };
                    foreach (var file in app.Files)
                        node.Items.Add(new TreeViewItem { Header = $"Datei {file.Number} · {file.Size} B", Tag = file });
                    InspectionProject.Items.Add(node);
                }
                previewProject = saved;
                inspectionPlan = scope;
                InspectionProject.IsExpanded = true;
                TestPreviewPlanButton.Content = "Vorgaben aktualisieren";
            }
        }
        catch
        {
            ClearInspectionPlan();
            inspectionPlanProblem = "Projekt oder Profilstand nicht mehr verfügbar. Projektliste aktualisieren und erneut wählen.";
        }
        if (inspectionPlanProblem is not null) SetStatus(inspectionPlanProblem, true);
        PresentTransponderInspection();
    }

    private void OpenInspectionFile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: InspectionProjectScope.PlannedFile file } ||
            InspectionTree.SelectedItem is not TreeViewItem { Tag: InspectionProjectScope.Application } application) return;
        var target = application.Items.OfType<TreeViewItem>().FirstOrDefault(node => ReferenceEquals(node.Tag, file));
        if (target is null) return;
        application.IsExpanded = true;
        target.IsSelected = true;
        target.Focus();
    }

    private void DescribeProjectSelection(TreeViewItem item)
    {
        if (item.Tag is InspectionProjectScope.Application app)
        {
            var rows = new List<(string, string)>
            {
                ("Schlüsseltyp", app.Algorithm), ("Schlüsselplätze", app.KeyCount.ToString()),
                ("KeySettings", $"0x{app.Settings} · Berechtigungsbits"), ("Dateien", app.Files.Length.ToString())
            };
            if (settings.ExpertMode)
            {
                var flags = Convert.ToByte(app.Settings, 16);
                string Allowed(int mask) => (flags & mask) != 0 ? "Ja" : "Nein";
                rows.Add(("Masterkey änderbar", Allowed(1)));
                rows.Add(("Freie Dateiliste", Allowed(2)));
                rows.Add(("Anlegen / Löschen", (flags & 4) != 0 ? "Ohne Masterkey" : "Nur mit Masterkey"));
                rows.Add(("Einstellungen änderbar", Allowed(8)));
            }
            InspectionDetails($"AID {app.Aid}", app.Files.Length == 0 ? "Im Projekt ist für diese Anwendung keine Datei geplant."
                : "Eine Datei auswählen, um deren Kommunikation und Rechte zu prüfen.", rows.ToArray());
        }
        else if (item.Tag is InspectionProjectScope.PlannedFile file && item.Parent is TreeViewItem { Tag: InspectionProjectScope.Application parent })
        {
            InspectionDetails($"AID {parent.Aid} · Datei {file.Number}",
                "Die Nummern bezeichnen Schlüsselplätze der Anwendung. Es werden keine Schlüsselwerte geladen.",
                ("Dateityp", file.Type), ("Größe", $"{file.Size} Byte"), ("Kommunikation", file.Communication),
                ("Lesen", $"Platz {file.Read}"), ("Schreiben", $"Platz {file.Write}"),
                ("Lesen und Schreiben", $"Platz {file.ReadWrite}"), ("Rechte ändern", $"Platz {file.Change}"));
        }
        else if (inspectionPlan is { } plan)
        {
            InspectionDetails(plan.Extension ? "Erweiterung · nur neue Anwendungen" : "Gesamtes Projekt",
                "Links eine AID aufklappen und eine Datei auswählen. Die Angaben stammen aus dem gespeicherten Projekt. Es fand kein Kartenvergleich statt.",
                ("Anwendungen", plan.Applications.Length.ToString()), ("Dateien", plan.Applications.Sum(app => app.Files.Length).ToString()),
                ("Geplante Prüfungen", $"{plan.TaskCount} einschließlich UID-Prüfung"));
        }
        else
        {
            InspectionDetails(inspectionPlanProblem is null ? "Gespeichertes Projekt" : "Vorgaben nicht verfügbar",
                inspectionPlanProblem ?? "Die Vorschau öffnet keinen Vault und startet keine Kartenaktion.");
        }
    }
}
