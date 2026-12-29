using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;
using RFiDGear.Builder.Runtime;

namespace RFiDGear.Builder.App;

public partial class MainWindow
{
    private void InitializeAutomationContract()
    {
        var used = DescendantsAndSelf(this).OfType<FrameworkElement>()
            .Select(AutomationProperties.GetAutomationId)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .ToHashSet(StringComparer.Ordinal);
        foreach (var page in pages)
            AssignAutomationIds(page.Value, "Page." + page.Key, used);
        AssignAutomationIds(this, "Window", used);
    }

    internal static void InitializeAutomationContract(DependencyObject root, string prefix)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        AssignAutomationIds(root, prefix, used);
    }

    internal static int VerifyAutomationContract(DependencyObject root)
    {
        var surfaces = DescendantsAndSelf(root).OfType<FrameworkElement>().Where(IsAutomationSurface).ToArray();
        var missing = surfaces.Where(element => string.IsNullOrWhiteSpace(AutomationProperties.GetAutomationId(element))).ToArray();
        if (missing.Length > 0) throw new InvalidOperationException($"{missing.Length} interaktive UI-Elemente besitzen keine Automation-ID.");
        var duplicates = surfaces.GroupBy(AutomationProperties.GetAutomationId, StringComparer.Ordinal).Where(group => group.Count() > 1).Select(group => group.Key).ToArray();
        if (duplicates.Length > 0) throw new InvalidOperationException("Automation-IDs sind nicht eindeutig: " + string.Join(", ", duplicates));
        return surfaces.Length;
    }

    private static void AssignAutomationIds(DependencyObject root, string prefix, HashSet<string> used)
    {
        var counters = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var element in DescendantsAndSelf(root).OfType<FrameworkElement>().Where(IsAutomationSurface))
        {
            if (!string.IsNullOrWhiteSpace(AutomationProperties.GetAutomationId(element))) continue;
            var key = AutomationKey(element);
            counters.TryGetValue(key, out var index);
            counters[key] = ++index;
            var candidate = $"{prefix}.{key}" + (index == 1 ? "" : $".{index}");
            while (!used.Add(candidate)) candidate += ".Next";
            AutomationProperties.SetAutomationId(element, candidate);
        }
    }

    private static bool IsAutomationSurface(FrameworkElement element)
        => element is ButtonBase or TextBoxBase or Selector or PasswordBox or DataGrid ||
           element is TextBlock && !string.IsNullOrWhiteSpace(element.Name) ||
           element is FrameworkElement page && page.Name.StartsWith("Page", StringComparison.Ordinal);

    private static string AutomationKey(FrameworkElement element)
    {
        if (!string.IsNullOrWhiteSpace(element.Name)) return CleanAutomationKey(element.Name);
        if (element is ButtonBase { Content: string content } && !string.IsNullOrWhiteSpace(content))
            return "Button." + CleanAutomationKey(content);
        if (element.Tag is string tag && !string.IsNullOrWhiteSpace(tag))
            return element.GetType().Name + "." + CleanAutomationKey(tag);
        return element.GetType().Name;
    }

    private static string CleanAutomationKey(string value)
    {
        var cleaned = new string(value.Normalize().Select(character => char.IsLetterOrDigit(character) ? character : '.').ToArray());
        while (cleaned.Contains("..", StringComparison.Ordinal)) cleaned = cleaned.Replace("..", ".", StringComparison.Ordinal);
        return cleaned.Trim('.');
    }

    private static IEnumerable<DependencyObject> DescendantsAndSelf(DependencyObject root)
    {
        yield return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var descendant in DescendantsAndSelf(child)) yield return descendant;
    }

#if SIEENCODE_DIALOG_TESTS
    internal void VerifyStationLayout()
    {
        Navigate("TestStation", false);
        void CheckVisibility(FrameworkElement element, bool expected)
        {
            if (element.IsVisible != expected)
                throw new InvalidOperationException($"Teststation · {element.Name} sichtbar={element.IsVisible}, " +
                    $"erwartet={expected}, erweitert={ExpertModeToggle.IsChecked}, Fenster geladen={IsLoaded}, Fenster sichtbar={IsVisible}.");
        }
        foreach (var expert in new[] { false, true, false })
        {
            ExpertModeToggle.IsChecked = expert;
            UpdateLayout();
            CheckVisibility(TestAnalyzeCardButton, true);
            CheckVisibility(TestInspectionResultBorder, true);
            CheckVisibility(TestDeepAnalyzeButton, false);
            CheckVisibility(TestProjectRecognitionButton, expert);
            CheckVisibility(TestRefreshOperationButton, expert);
            CheckVisibility(TestMaintenanceActions, expert);
            if (TestInspectionDetails.IsExpanded)
                throw new InvalidOperationException("Teststation · Kartendetails unerwartet aufgeklappt.");
        }
        TestAdditionalAnalysis.SetCurrentValue(Expander.IsExpandedProperty, true);
        TestInspectionDetails.IsExpanded = true;
        UpdateLayout();
        CheckVisibility(TestOpenInventoryPdfButton, true);
        CheckVisibility(TestAnalysisTree, true);
        CheckVisibility(TestInspectionState, true);
        CheckVisibility(TestOpenRecognitionResultButton, false);
        TestInspectionDetails.IsExpanded = false;
        TestAdditionalAnalysis.IsExpanded = false;
        Console.WriteLine("PASS: Standard, Experte, zurueck zu Standard, Ergebnisübersicht, Kartendetails und Berichte aufklappen.");
        var checks = new List<string>();
        VerifyWorkspaceEntry(Path.Combine(Path.GetDirectoryName(settingsStore.SettingsPath)!, "workspace-entry"), checks);
        foreach (var check in checks) Console.WriteLine("PASS: " + check);
    }
#endif
    public string RunUiSmokeTest()
    {
        RunSelfTest();
        var checks = new List<string>();
        var startupRoot = Path.GetDirectoryName(settingsStore.SettingsPath)!;
        if (!Path.GetFileName(startupRoot).StartsWith("startup-test-", StringComparison.Ordinal) ||
            new[] { projectsDirectory, settingsStore.ResolveProfilesDirectory(settings), settings.VaultBackup.Directory }
                .Any(path => !Path.GetFullPath(path).StartsWith(startupRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("UI-Smoke benötigt vollständig isolierte Startpfade.");
        checks.Add("Teststart: Einstellungen, Projektbibliothek, Profile und Vault-Backups in eigenem Testverzeichnis; keine Migration produktiver Einstellungen.");
        checks.Add("Nebenfenster: Profil-Editor, Profilhistorie und rfPrj-Import initialisiert, versioniert und automatisierbar");
        VerifyAutomationContract(checks);
        VerifyDesignContract(checks);
        VerifyProjectUxHierarchyContract(checks);
        ProfileEditorWindow.VerifyDigitRecipe(profileStore);
        checks.Add("Profileditor · ASCII-Füllziffer als Einzelziffer und HEX-Byte, Übernahme und Bytevorschau ohne Speichern.");
        VerifyStationOperatorUiContract(checks);
        VerifyCardInspectionPresentationContract(checks);
        VerifyOperatingModeContract(checks);
        VerifyPreflightPresentationContract(checks);
        VerifyNavigationContract(checks);
        VerifyOfficialBridgeDialog(checks);
        VerifyDynamicCardDialogs(checks);
        VerifyVaultDialogContract(checks);
        VerifyKeyLibraryMergeReview(checks);
        VerifyWindowsGroupTrust(checks);
        VerifyExpertNavigationClicks(checks);
        VerifyWorkspaceStateContract(checks);
        VerifyConstrainedLayoutContract(checks);
        VerifyWorkspaceEntry(Path.Combine(startupRoot, "workspace-entry"), checks);
        VerifyIsolatedProjectFlows(checks);
        VerifyProfileRefreshDirtyState(checks);
        VerifyProfileVariants(Path.Combine(startupRoot, "profile-variants"), checks);
        VerifyStationWorkflow(Path.Combine(startupRoot, "station-workflow"), checks);
        VerifyMissingVaultGuidance(checks);
        VerifyEditorVaultButtons(checks);

        var reportDirectory = Path.Combine(Path.GetTempPath(), "SieEncode", "ui-smoke");
        Directory.CreateDirectory(reportDirectory);
        var matrix = new CompatibilityMatrixService().Run(
            TaskShellLibrary.Load(Path.Combine(AppContext.BaseDirectory, "assets", "task-shells")),
            Path.Combine(reportDirectory, "compatibility-matrix"), Version);
        if (!matrix.Report.Successful)
            throw new InvalidOperationException("Synthetische Kodiermatrix fehlgeschlagen: " +
                string.Join(" | ", matrix.Report.Scenarios.Where(item => item.Status != "OK").Select(item => item.Id + ": " + item.Error)));
        checks.Add("Kodiermodell: 5/5 erfundene Projekte mit AES, DES, 3K3DES, Plain/MAC/Encrypt, Standard-/Backup-Dateien sowie modularen HEX/ASCII/UTF-8/BCD/Integer-Bausteinen vollständig gebaut und geprüft (Software-Nachweis)");
        var reportPath = Path.Combine(reportDirectory, "ui-smoke-result.json");
        File.WriteAllText(reportPath, JsonSerializer.Serialize(new
        {
            schemaVersion = "1.0",
            version = Version,
            generatedAt = DateTimeOffset.Now,
            status = "OK",
            startupSettingsPath = settingsStore.SettingsPath,
            checks,
            compatibilityMatrix = new { status = "OK", scenarios = matrix.Report.Scenarios.Count, matrix.TextPath, matrix.JsonPath, hardwareEvidence = false }
        }, new JsonSerializerOptions { WriteIndented = true }));
        return reportPath;
    }

    private void VerifyKeyLibraryMergeReview(List<string> checks)
    {
        var source = Guid.NewGuid();
        var branch = Guid.NewGuid();
        var names = new Dictionary<Guid, string> { [source] = "Zentrale", [branch] = "Testbestand" };
        var policy = new GroupPolicyCheckpoint(1, new string('A', 64));
        var inventory = new KeyLibraryDisasterReport(Guid.NewGuid(), "keys", policy,
        [
            new(source, 1, policy, true, new string('B', 64), 1, 1, KeyLibraryDisasterCentralRelation.ExactKnownCiphertext),
            new(branch, 2, policy, true, new string('C', 64), 1, 1, KeyLibraryDisasterCentralRelation.NewerCatalogUnconfirmed)
        ], []);
        var key = Guid.NewGuid();
        var status = new KeyLibraryMergeIssue(KeyLibraryMergeIssueKind.Status, null, key, 1, [source, branch]);
        var metadata = new KeyLibraryMergeIssue(KeyLibraryMergeIssueKind.CustomerMetadata, Guid.NewGuid(), null, null, [source, branch]);
        var statusRow = new KeyLibraryMergeReviewIssue(status,
            [new(source, KeyLibraryContracts.Active, false), new(branch, KeyLibraryContracts.Compromised, true)]);
        var metadataRow = new KeyLibraryMergeReviewIssue(metadata,
            [new(source, "Test A", true), new(branch, "Test B", true)]);
        KeyLibraryMergeReviewWindow Dialog(params KeyLibraryMergeReviewIssue[] rows) =>
            new(this, new(new(inventory, source, rows.Select(row => row.Issue).ToArray(), 0, 0, null), rows), names)
            { Opacity = 0, ShowInTaskbar = false, ShowActivated = false };
        static Button Next(Window window) => DescendantsAndSelf(window).OfType<Button>().Single(b => b.IsDefault);
        static void ClickNext(Window window) => Next(window).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        var blocked = Dialog(statusRow, new(status with { Kind = KeyLibraryMergeIssueKind.SecretValue }, []));
        try
        {
            DescendantsAndSelf(blocked).OfType<ComboBox>().Single().SelectedIndex = 0;
            ClickNext(blocked);
            if (Next(blocked).IsEnabled || blocked.Decisions.Length != 0)
                throw new InvalidOperationException("Wertkonflikt wurde zur Übernahme angeboten.");
        }
        finally { blocked.Close(); }

        var dialog = Dialog(statusRow, metadataRow);
        var timeout = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        timeout.Tick += (_, _) => dialog.Close();
        try
        {
            var boxes = DescendantsAndSelf(dialog).OfType<ComboBox>().ToArray();
            if (boxes.Length != 2 || boxes[0].Items.Count != 1 || boxes[1].Items.Count != 2 ||
                boxes.Any(b => b.SelectedIndex >= 0) || Next(dialog).IsEnabled)
                throw new InvalidOperationException("Konfliktentscheidung ist vorgewählt oder erlaubt eine Statusrücknahme.");
            boxes[0].SelectedIndex = 0;
            ClickNext(dialog);
            if (Next(dialog).IsEnabled || dialog.Decisions.Length != 0)
                throw new InvalidOperationException("Unvollständige Konfliktauswahl übernommen.");
            boxes[1].SelectedIndex = 1;
            if (!Next(dialog).IsEnabled) throw new InvalidOperationException("Vollständige Konfliktauswahl bleibt gesperrt.");
            dialog.Loaded += (_, _) => dialog.Dispatcher.BeginInvoke(new Action(() => ClickNext(dialog)));
            timeout.Start();
            if (dialog.ShowDialog() != true || !dialog.Decisions.SequenceEqual(new KeyLibraryMergeDecision[]
                {
                    new(status.Kind, null, key, 1, branch), new(metadata.Kind, metadata.CustomerId, null, null, branch)
                }))
                throw new InvalidOperationException("Konfliktentscheidung ist nicht an die gewählte Quelle gebunden.");
        }
        finally { timeout.Stop(); dialog.Close(); }
        checks.Add("Bibliotheksvergleich prüft ausdrückliche Auswahl, Statusverschärfung, Quellbindung und gesperrte Wertkonflikte.");
    }

    private void VerifyProfileRefreshDirtyState(List<string> checks)
    {
        string? importedPath = null;
        string? customerPath = null;
        try
        {
            LoadEditor(ProjectDraftFactory.Create(LoadEditorLibrary(), "Synthetic refresh"), "");
            SetEditorDirty(false);
            ReloadProfiles_Click(this, new RoutedEventArgs());
            if (editorDirty) throw new InvalidOperationException("Unverändertes Projekt nach Profil-Refresh als geändert markiert.");

            var originalBase = editorProject!.Profiles.Base;
            var originalBindings = JsonSerializer.Serialize(editorProject.Profiles.Bindings, ProjectJson.Options);
            var imported = JsonSerializer.Deserialize<ProfileDefinition>(
                JsonSerializer.Serialize(LoadEditorLibrary().Profiles.First(profile => profile.Profile.Id == originalBase), ProjectJson.Options),
                ProjectJson.Options)!;
            imported.Profile.Id = "SYNTHETIC-REFRESH-" + Guid.NewGuid().ToString("N");
            imported.Profile.Name = "Synthetic imported profile";
            importedPath = profileStore.SaveBase(imported);
            ReloadProfiles_Click(this, new RoutedEventArgs());
            if (!EditorBaseProfile.Items.Cast<ProfileChoice>().Any(choice => choice.Id == imported.Profile.Id))
                throw new InvalidOperationException("Importiertes Profil fehlt in der geöffneten Editorauswahl.");
            if (EditorBaseProfile.SelectedValue as string != originalBase || editorProject.Profiles.Base != originalBase ||
                JsonSerializer.Serialize(editorProject.Profiles.Bindings, ProjectJson.Options) != originalBindings || editorDirty)
                throw new InvalidOperationException("Profilimport verändert Auswahl, Bindung oder Änderungsstatus des offenen Projekts.");
            checks.Add("Profilimport: neues Grundprofil sofort im offenen Editor verfügbar; bisherige Auswahl und Profilbindung unverändert.");

            SetEditorDirty(true);
            ReloadProfiles_Click(this, new RoutedEventArgs());
            if (!editorDirty) throw new InvalidOperationException("Profil-Refresh verwirft bestehenden Änderungsstatus.");

            var variable = editorProject!.Values.Keys.First();
            editorProject.Values.Remove(variable);
            SetEditorDirty(false);
            ReloadProfiles_Click(this, new RoutedEventArgs());
            if (!editorDirty || !editorProject.Values.ContainsKey(variable))
                throw new InvalidOperationException("Tatsächliche Projektsynchronisierung nicht als Änderung erkannt.");
            checks.Add("Profil-Refresh: unverändertes Projekt bleibt sauber; bestehende und synchronisierte Änderungen bleiben speicherpflichtig.");

            var customer = new ProfileEditingService().CreateCustomer();
            customer.Profile.Id = "SYNTHETIC-CUSTOMER-" + Guid.NewGuid().ToString("N");
            customer.Variables.Add(new VariableDefinition
            {
                Id = "refreshCustomerText", Label = "Synthetic customer text", Scope = "project",
                Type = "text", Length = 4, Default = "TEST"
            });
            customerPath = profileStore.SaveCustomer(customer);
            ReloadProfiles_Click(this, new RoutedEventArgs());
            var choice = EditorCustomerProfiles.Items.Cast<ProfileChoice>().Single(item => item.Id == customer.Profile.Id);
            EditorCustomerProfiles.SelectedItems.Add(choice);
            if (!editorProject.Profiles.Customers.Contains(customer.Profile.Id) ||
                !editorValues.Any(field => field.Id == "refreshCustomerText"))
                throw new InvalidOperationException("Zusatzprofilauswahl übernimmt ihre Projektfelder nicht.");
            var editedField = editorValues.First(field => field.Id != "refreshCustomerText");
            var editedId = editedField.Id;
            editedField.Value = "0043";
            editorValues.Single(field => field.Id == "refreshCustomerText").Value = "EDIT";
            ReloadProfiles_Click(this, new RoutedEventArgs());
            if (!EditorCustomerProfiles.SelectedItems.Cast<ProfileChoice>().Any(item => item.Id == customer.Profile.Id) ||
                editorValues.Single(field => field.Id == editedId).Value != "0043" ||
                editorValues.Single(field => field.Id == "refreshCustomerText").Value != "EDIT" || !editorDirty)
                throw new InvalidOperationException("Profil-Refresh verliert Zusatzprofilauswahl oder ungespeicherte Projektwerte.");
            EditorCustomerProfiles.SelectedItems.Remove(EditorCustomerProfiles.SelectedItems.Cast<ProfileChoice>().Single(item => item.Id == customer.Profile.Id));
            if (editorProject.Profiles.Customers.Contains(customer.Profile.Id) ||
                editorValues.Any(field => field.Id == "refreshCustomerText") ||
                editorValues.Single(field => field.Id == editedId).Value != "0043")
                throw new InvalidOperationException("Zusatzprofil-Abwahl entfernt falsche Projektwerte.");
            checks.Add("Zusatzprofile: Import, Auswahl, ungespeicherte Werte nach Refresh und gezielte Abwahl über Editor-Steuerelemente geprüft.");
        }
        finally
        {
            if (importedPath is not null && File.Exists(importedPath)) File.Delete(importedPath);
            if (customerPath is not null && File.Exists(customerPath)) File.Delete(customerPath);
            SetEditorDirty(false);
        }
    }

    private void VerifyMissingVaultGuidance(List<string> checks)
    {
        try
        {
            var project = ProjectJson.WithoutAllSecrets(ProjectDraftFactory.Create(LoadEditorLibrary(), "Synthetic missing vault"));
            var path = Path.Combine(projectsDirectory, "missing-vault-" + Guid.NewGuid().ToString("N") + ".project.json");
            LoadEditor(project, path);
            if (EditorWorkflowValues.Text != "✓ Pflichtfelder" || EditorWorkflowKeys.Text != "! Vault fehlt" ||
                !EditorNextStep.Text.Contains("fehlt der Vault", StringComparison.Ordinal) || EditorBuildButton.IsEnabled)
                throw new InvalidOperationException("Fehlender Vault wird nicht getrennt von Pflichtfeldern angezeigt oder Neubau ist freigegeben.");
            EditorProjectName.Text = "";
            if (EditorWorkflowValues.Text != "! Pflichtfelder" ||
                !EditorNextStep.Text.Contains("Projektname fehlt", StringComparison.Ordinal) || EditorBuildButton.IsEnabled)
                throw new InvalidOperationException("Echter Pflichtfeldfehler wird durch Vault-Hinweis verdeckt.");
            checks.Add("Fehlender Vault: eigene Schlüsselanzeige und konkrete Anleitung; echte Pflichtfeldfehler bleiben sichtbar, Neubau bleibt gesperrt.");
        }
        finally { SetEditorDirty(false); }
    }

    private void VerifyAutomationContract(List<string> checks)
    {
        var count = VerifyAutomationContract(this);
        checks.Add($"Automation-Vertrag: {count} interaktive Elemente vollständig und eindeutig adressierbar");
    }

    private void VerifyOfficialBridgeDialog(List<string> checks)
    {
        if (!DescendantsAndSelf(HelpExpertTools).Contains(OfficialBridgeButton))
            throw new InvalidOperationException("Der optionale RFiDGear-Test gehört in die Expertenwerkzeuge.");

        // Use the real dialog controls, a synthetic inventory and a status-only
        // response. Smoke tests must never inspect or launch an installation.
        var files = new OfficialBridgeFiles("2.3.0", 149, 0, "synthetic-program", "synthetic-extensions");
        var idle = new OfficialBridgeObservation(true, true, false, false, false, [], []);
        foreach (string scenario in new[] { "missing", "ready", "busy", "failure" })
        {
            int starts = 0, inspections = 0, previews = 0;
            var dialog = new OfficialBridgeWindow(_ =>
            {
                inspections++;
                return scenario == "missing" ? Task.FromException<OfficialBridgeFiles>(new InvalidOperationException("Dateien fehlen.")) :
                    Task.FromResult(files);
            }, (confirmed, _) =>
            {
                starts++;
                if (!confirmed) throw new InvalidOperationException("Fehlende Bestätigung.");
                return scenario == "failure" ? Task.FromException<OfficialBridgeStartup>(new IOException("hidden-host-path")) :
                    Task.FromResult(new OfficialBridgeStartup(files, idle with { Busy = scenario == "busy" }));
            }, _ =>
            {
                previews++;
                return scenario == "failure" ? Task.FromException<string>(new IOException("hidden-project-path"))
                    : Task.FromResult("Vorschau im Test");
            });
            try
            {
                VerifyAutomationContract(dialog);
                void Click() => dialog.RunProbe.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Click();
                dialog.RaiseEvent(new RoutedEventArgs(LoadedEvent));
                dialog.RaiseEvent(new RoutedEventArgs(LoadedEvent));
                Click();
                if (inspections != 1 || starts != 0 || dialog.RunProbe.IsEnabled ||
                    dialog.Prepared.IsEnabled != (scenario != "missing"))
                    throw new InvalidOperationException("Unzulässiger Programmstart oder fehlende Installationsprüfung.");
                if (scenario != "missing" && (!dialog.Outcome.Text.Contains(OfficialBridgeInspector.ReviewedVersion, StringComparison.Ordinal)
                    || !dialog.Detail.Text.Contains("149 Programmdateien", StringComparison.Ordinal)
                    || !dialog.Detail.Text.Contains("Keine zusätzlichen Erweiterungen", StringComparison.Ordinal)))
                    throw new InvalidOperationException("Falscher Dateistand im RFiDGear-Dialog.");
                if (previews != 0 || dialog.ProjectScope.IsExpanded)
                    throw new InvalidOperationException("Vorschau ohne ausdrückliche Auswahl geladen.");
                var before = dialog.Outcome.Text;
                dialog.ProjectScope.IsExpanded = true;
                if (previews != 1 || starts != 0 || inspections != 1 || dialog.RunProbe.IsEnabled ||
                    before != dialog.Outcome.Text || dialog.ScopeInfo.Text.Contains("hidden-", StringComparison.Ordinal) ||
                    (scenario == "failure" ? !dialog.ScopeInfo.Text.Contains("Projekt im Editor", StringComparison.Ordinal)
                        : dialog.ScopeInfo.Text != "Vorschau im Test"))
                    throw new InvalidOperationException("Die lokale Vorschau muss unabhängig vom Host und ohne Start funktionieren.");
                dialog.ProjectScope.IsExpanded = false;
                dialog.ProjectScope.IsExpanded = true;
                if (previews != 2 || starts != 0) throw new InvalidOperationException("Die Vorschau aktualisiert den Projektstand nicht.");
                dialog.Prepared.IsChecked = true;
                if (scenario == "missing")
                {
                    Click();
                    if (dialog.RunProbe.IsEnabled || starts != 0 || dialog.Outcome.Text != "Installation nicht bestätigt")
                        throw new InvalidOperationException("Start trotz fehlender Installation.");
                    continue;
                }
                if (!dialog.RunProbe.IsEnabled) throw new InvalidOperationException("Statustest bleibt nach Freigabe gesperrt.");
                dialog.Prepared.IsChecked = false;
                Click();
                if (starts != 0 || dialog.RunProbe.IsEnabled) throw new InvalidOperationException("Abgewählte Bestätigung blieb wirksam.");
                dialog.Prepared.IsChecked = true;
                Click();
                Click();
                if (starts != 1 || dialog.RunProbe.IsEnabled || dialog.Prepared.IsEnabled ||
                    dialog.Outcome.Text.StartsWith("Statustest bestanden", StringComparison.Ordinal) != (scenario == "ready") ||
                    dialog.Detail.Text.Contains("hidden-", StringComparison.Ordinal))
                    throw new InvalidOperationException("Statustest erlaubt Doppelstart oder zeigt einen unzutreffenden Befund.");
            }
            finally { dialog.Close(); }
        }
        checks.Add("Lokale Projektvorschau · erst beim Aufklappen, auch ohne Installation, ohne Start und ohne Pfade im Fehlerfall.");
        checks.Add("Separates RFiDGear · Expertenwerkzeug, Dateiprüfung, Bestätigung, Einzelstart, Leerlauf und Ablehnungen mit simulierten Antworten.");
    }

    private static void VerifyDynamicCardDialogs(List<string> checks)
    {
        foreach (var dialog in new Window[] { new ApplicationInspectionDialog(["A1B2C3"]), new TransponderFormatDialog() })
        {
            try
            {
                VerifyAutomationContract(dialog);
                var elements = DescendantsAndSelf(dialog).OfType<FrameworkElement>().ToArray();
                var password = elements.OfType<PasswordBox>().Single();
                password.Password = "";
                var action = elements.OfType<Button>().Single(button => (string)button.Content != "Abbrechen");
                action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (dialog is ApplicationInspectionDialog inspection && inspection.Request is not null ||
                    dialog is TransponderFormatDialog format && format.Request is not null)
                    throw new InvalidOperationException("Ungültige Dialogeingabe erzeugt eine Kartenanforderung.");
                if (!elements.OfType<TextBlock>().Any(text => text.Text.Contains("Hex-Zeichen", StringComparison.Ordinal)))
                    throw new InvalidOperationException("Dynamische Dialogaktion erreicht die Eingabeprüfung nicht.");
                if (dialog.Content is not ScrollViewer scroll || scroll.VerticalScrollBarVisibility != ScrollBarVisibility.Auto)
                    throw new InvalidOperationException("Dynamischer Kartendialog besitzt keinen vertikalen Scrollzugang.");
                // Deliberately short viewport models the space remaining under display scaling.
                scroll.Measure(new Size(540, 180));
                scroll.Arrange(new Rect(0, 0, 540, 180));
                scroll.UpdateLayout();
                if (scroll.ScrollableHeight <= 0)
                    throw new InvalidOperationException("Dialoginhalt ist im kleinen Fenster nicht scrollbar.");
                scroll.ScrollToEnd();
                scroll.UpdateLayout();
                var bottom = action.TranslatePoint(new Point(0, action.ActualHeight), scroll).Y;
                if (bottom > scroll.ActualHeight + 1 || bottom <= 0)
                    throw new InvalidOperationException("Dialogaktion ist nach Scrollen nicht im sichtbaren Bereich.");
                VerifyCancelClick(dialog);
                if (dialog is ApplicationInspectionDialog cancelledInspection && cancelledInspection.Request is not null ||
                    dialog is TransponderFormatDialog cancelledFormat && cancelledFormat.Request is not null)
                    throw new InvalidOperationException("Abbrechen erzeugt eine Kartenanforderung.");
            }
            finally { dialog.Close(); }
        }
        checks.Add("Dynamische Kartendialoge: Automation-IDs, tatsächliche Click-Validierung ohne Kartenanforderung und scrollbare Aktionsleiste bei geringer Höhe geprüft.");
    }

    private void VerifyNavigationContract(List<string> checks)
    {
        foreach (var page in pages.Keys)
        {
            Navigate(page, addHistory: false);
            var visible = pages.Where(candidate => candidate.Value.Visibility == Visibility.Visible).Select(candidate => candidate.Key).ToArray();
            if (visible.Length != 1 || visible[0] != page) throw new InvalidOperationException($"Navigation '{page}' zeigt nicht genau eine Seite.");
        }

        var forbidden = DescendantsAndSelf(this).OfType<ButtonBase>()
            .Select(button => button.Content?.ToString() ?? "")
            .Where(content => string.Equals(content, "Preflight", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (forbidden.Length > 0) throw new InvalidOperationException("Die mehrdeutige UI-Bezeichnung 'Preflight' ist noch vorhanden.");
        checks.Add($"Navigation: {pages.Count} interne Seiten erreichbar; normale Oberfläche verwendet eindeutige Prüfbegriffe");
    }

    private void VerifyOperatingModeContract(List<string> checks)
    {
        var original = settings.ExpertMode;
        try
        {
            var expertSurfaces = new FrameworkElement[]
            {
                NavProfilesButton, ProjectAdvancedActions, EditorTransportSettings, EditorAdvancedActions,
                StationOpenRFiDGearButton, StationDetailedPreflight, StationAdvancedCardActions, TestMaintenanceActions,
                StationTechnicalDetails, HelpExpertTools, SettingsCapabilityDetails, EditorBuildSettings,
                EditorAuditVaultButton, ProjectOpenFolderButton, StationProjectPath, StationProjectFolderButton
            };
            settings.ExpertMode = false;
            ExpertModeToggle.IsChecked = false;
            ApplyOperatingMode();
            if (expertSurfaces.Any(element => element.Visibility != Visibility.Collapsed))
                throw new InvalidOperationException("Der Normalmodus blendet nicht alle Expertenfunktionen aus.");
            if (OperatingModeText.Text != "Standardansicht" || ExpertModeToggle.Height != 36 ||
                ExpertModeToggle.ToolTip?.ToString()?.Contains("erweiterte Funktionen", StringComparison.Ordinal) != true)
                throw new InvalidOperationException("Der kompakte Modusschalter kennzeichnet die geführte Normalansicht nicht eindeutig.");

            settings.ExpertMode = true;
            ExpertModeToggle.IsChecked = true;
            ApplyOperatingMode();
            if (expertSurfaces.Any(element => element.Visibility != Visibility.Visible))
                throw new InvalidOperationException("Der Expertenmodus stellt nicht alle Fachfunktionen bereit.");
            if (StationDetailedPreflight.Visibility != Visibility.Visible || StationAdvancedCardActions.Visibility != Visibility.Visible)
                throw new InvalidOperationException("Die Expertenansicht stellt die vorhandenen Prüf- und Wartungsaktionen nicht bereit.");
            if (OperatingModeText.Text != "Erweiterte Ansicht" ||
                ExpertModeToggle.ToolTip?.ToString()?.Contains("Standardansicht", StringComparison.Ordinal) != true)
                throw new InvalidOperationException("Der kompakte Modusschalter kennzeichnet den Expertenmodus nicht eindeutig.");
            checks.Add("Bedienmodus: Normalansicht reduziert auf den geführten Ablauf; Expertenansicht ergänzt Fachdetails, bestehende Prüf- und Wartungsaktionen bleiben als Expertenbereiche verfügbar");
        }
        finally
        {
            settings.ExpertMode = original;
            ExpertModeToggle.IsChecked = original;
            ApplyOperatingMode();
        }
    }

    private void VerifyPreflightPresentationContract(List<string> checks)
    {
        var report = new ProjectPreflightReport { ProjectName = "UI-Fehlerprojekt", Scope = ProjectPreflightScope.Operational };
        report.Issues.Add(new InspectionIssue("PROJECT_STALE", "Technischer Rohtext", "builder.manifest.json"));
        report.Issues.Add(new InspectionIssue("FILE_MISSING", "Erwartete Vertragsdatei fehlt.", "card-recognition.plan.json"));
        report.Issues.Add(new InspectionIssue("FILE_MISSING", "Erwartetes RFiDGear-Projekt fehlt.", "UI-Fehlerprojekt_CardRecognition_ReadOnly.rfPrj"));
        DisplayProjectPreflight(report);
        var rows = ProjectPreflightIssuesGrid.ItemsSource?.Cast<object>().ToArray() ?? [];
        if (ProjectPreflightPanel.Visibility != Visibility.Visible || ProjectPreflightIssuesGrid.Visibility != Visibility.Visible || rows.Length != 2 ||
            !ProjectPreflightSummary.Text.Contains("2 konkrete", StringComparison.Ordinal) ||
            !ProjectPreflightNextAction.Text.Contains("Nächster Schritt", StringComparison.Ordinal) ||
            ProjectPreflightRepairButton.Visibility != Visibility.Visible)
            throw new InvalidOperationException("Fehlerhafte Projektprüfungen werden nicht als verständliche Befund- und Reparaturliste dargestellt.");
        var dialogText = DescribePreflightFailure(report);
        if (!dialogText.Contains("Projektstand", StringComparison.Ordinal) || !dialogText.Contains("Projekt öffnen und erneut bauen", StringComparison.Ordinal) ||
            !dialogText.Contains("älteren SieEncode-Version", StringComparison.Ordinal) || !dialogText.Contains("Vault entsperren", StringComparison.Ordinal))
            throw new InvalidOperationException("Projektprüfungsfehler enthalten in Sperrmeldungen keine konkrete Ursache und Reparatur.");
        ProjectPreflightPanel.Visibility = Visibility.Collapsed;
        checks.Add("Projektprüfung: technische Befunde werden als Bereich, Ursache, Datei und konkrete Reparatur angezeigt und in Sperrmeldungen übernommen");
    }

    private void VerifyDesignContract(List<string> checks)
    {
        var buttons = DescendantsAndSelf(this).OfType<Button>().ToArray();
        var navigation = buttons.Where(button => Equals(button.Style, TryFindResource("NavButton")) || Equals(button.Style, TryFindResource("NavButtonActive"))).ToArray();
        if (navigation.Count(button => Equals(button.Style, TryFindResource("NavButtonActive"))) != 1)
            throw new InvalidOperationException("Genau ein Navigationspunkt muss als aktuelle Seite hervorgehoben sein.");
        var compact = buttons.Where(button => Equals(button.Style, TryFindResource("CompactButton"))).ToArray();
        var ordinary = buttons.Except(navigation).Except(compact).ToArray();
        if (ordinary.Any(button => Math.Abs(button.Height - 40) > 0.1)) throw new InvalidOperationException("Normale Schaltflächen verwenden nicht durchgängig exakt 40 px Höhe.");
        if (navigation.Any(button => Math.Abs(button.Height - 44) > 0.1)) throw new InvalidOperationException("Navigationsschaltflächen verwenden nicht durchgängig exakt 44 px Höhe.");
        if (compact.Any(button => Math.Abs(button.Height - 38) > 0.1)) throw new InvalidOperationException("Kompakte Schaltflächen verwenden nicht durchgängig exakt 38 px Höhe.");
        var combos = DescendantsAndSelf(this).OfType<ComboBox>().ToArray();
        if (combos.Any(combo => combo.MinHeight < 40)) throw new InvalidOperationException("Auswahllisten unterschreiten die Standardhöhe von 40 px.");
        var groupBoxes = DescendantsAndSelf(this).OfType<GroupBox>().ToArray();
        if (groupBoxes.Any(group => group.Template is null || group.BorderThickness != new Thickness(1)))
            throw new InvalidOperationException("Bereichskarten verwenden nicht durchgängig das gemeinsame Rahmen-Template.");
        if (!Equals(DeleteProjectButton.Style, TryFindResource("DangerButton")) || DeleteProjectButton.Visibility != Visibility.Visible)
            throw new InvalidOperationException("Die sichtbare Projekt-Löschaktion ist nicht eindeutig als destruktive Aktion gestaltet.");
        checks.Add($"Designvertrag: {ordinary.Length} Standardbuttons exakt 40 px, {navigation.Length} Navigationselemente exakt 44 px, {groupBoxes.Length} einheitliche Bereichskarten");
    }

    private void VerifyProjectUxHierarchyContract(List<string> checks)
    {
        // These checks are read-only assertions about the UI layout. They do not
        // click project, card, vault or delete actions.
        var secondary = DescendantsAndSelf(ProjectMoreActions).ToHashSet();
        if (!secondary.Contains(DeleteProjectButton) || !secondary.Contains(ProjectOpenFolderButton) ||
            secondary.Contains(ProjectEditButton) || secondary.Contains(ProjectOpenStationButton))
            throw new InvalidOperationException("Projektbibliothek mischt sichere Hauptaktionen und seltene Neben-/Löschaktionen.");
        if (ProjectMoreActions.IsExpanded)
            throw new InvalidOperationException("Projekt-Nebenaktionen sind nicht standardmäßig eingeklappt.");

        if (PageEditor.Content is not StackPanel editorLayout)
            throw new InvalidOperationException("Projekteditor besitzt keine geordnete Oberfläche.");
        var readiness = editorLayout.Children.OfType<Border>()
            .Single(border => DescendantsAndSelf(border).Contains(EditorNextStep));
        var projectDetails = editorLayout.Children.OfType<GroupBox>()
            .Single(box => DescendantsAndSelf(box).Contains(EditorProjectName));
        if (editorLayout.Children.IndexOf(readiness) >= editorLayout.Children.IndexOf(projectDetails))
            throw new InvalidOperationException("Der nächste sichere Projektschritt ist erst nach dem Formular sichtbar.");

        var keyOptions = DescendantsAndSelf(PageEditor).OfType<Expander>()
            .Single(expander => Equals(expander.Header, "Weitere Ausgangsschlüssel verwalten"));
        var keyContents = DescendantsAndSelf(keyOptions).ToHashSet();
        if (!keyContents.Contains(EditorAddInitialKeySetButton) ||
            !keyContents.Contains(EditorDeleteInitialKeySetButton) || keyOptions.IsExpanded)
            throw new InvalidOperationException("Verwaltung der Ausgangsschlüsselsätze überlädt weiterhin den Hauptablauf.");

        var primaryStyle = TryFindResource("PrimaryButton");
        var editorMainActions = new[]
        {
            EditorBindProfilesButton, EditorGenerateKeysButton, EditorChooseLibraryButton, EditorUnlockVaultButton,
            EditorSaveVaultButton, EditorManageVaultAccessButton, EditorSaveButton, EditorBuildButton, EditorCloseButton
        };
        if (editorMainActions.Count(button => Equals(button.Style, primaryStyle)) > 1)
            throw new InvalidOperationException("Projekteditor zeigt mehrere konkurrierende Hauptaktionen.");
        // SieEncode 1.0 starts with new projects only. Older technical import
        // adapters can remain in source, but are not operator navigation.
        if (ImportLegacyButton.Visibility != Visibility.Collapsed ||
            VaultUnreleasedCompatibility.Visibility != Visibility.Collapsed)
            throw new InvalidOperationException("Unveröffentlichte Legacy-Importe überladen den neuen 1.0-Bedienweg.");
        if (!DescendantsAndSelf(PageEditor).Contains(EditorCreateGroupProjectButton) ||
            !DescendantsAndSelf(EditorGroupProjectSetupPanel).Contains(EditorCreateGroupProjectButton))
            throw new InvalidOperationException("Gruppen-Vault für neue 1.0-Projekte im Editor nicht erreichbar.");
        if (editorProject is not null && (IsEditorGroupVault || editorProject.Project.KeyLibrary is not null) &&
            (EditorGroupProjectSetupPanel.Visibility != Visibility.Collapsed || EditorCreateGroupProjectButton.IsEnabled))
            throw new InvalidOperationException("Gruppen-Vault trotz festgelegter Schlüsselquelle angeboten.");
        checks.Add("1.0-Projektbedienung: keine unveröffentlichten Legacy-Importe im Normalweg; neue Gruppen-Vault-Einrichtung direkt im Editor. Haupt- und Löschaktionen getrennt; Schlüsselverwaltung eingeklappt, höchstens eine hervorgehobene Editoraktion.");
    }

    private void VerifyStationOperatorUiContract(List<string> checks)
    {
        // Assertions only. No reader, card, vault, filesystem mutation or launch.
        // The two explicit writing operations retain their own event handlers.
        if (StationMasteringStep.IsExpanded || StationAdditionalReadOnlyActions.IsExpanded ||
            StationProjectMoreActions.IsExpanded || StationFailureOptions.IsExpanded)
            throw new InvalidOperationException("Kodierstation klappt seltene oder potenziell schreibende Aktionen unaufgefordert auf.");
        if (StationGuidanceEvidencePanel is null ||
            !DescendantsAndSelf(StationGuidanceEvidencePanel).Contains(StationGuidanceEvidence))
            throw new InvalidOperationException("Technischer Laufnachweis ist nicht mehr erreichbar.");
        var extraReadOnly = DescendantsAndSelf(StationAdditionalReadOnlyActions).ToHashSet();
        var optionalPreparation = DescendantsAndSelf(StationMasteringStep).ToHashSet();
        var errorOptions = DescendantsAndSelf(StationFailureOptions).ToHashSet();
        if (!extraReadOnly.Contains(StationReadProjectContentButton) ||
            !optionalPreparation.Contains(StationMasteringAutoButton) ||
            !errorOptions.Contains(StationRetryButton) || !errorOptions.Contains(StationSkipButton))
            throw new InvalidOperationException("Kodierstation hat wichtige Zusatzaktionen verloren.");

        var stationActions = new[]
        {
            StationPreflightButton, StationRecognitionButton, StationLegacyTransportButton,
            StationMasteringAutoButton, StationPrepareButton, StationStartAutoModeButton,
            StationCheckReadbacksButton, StationExportButton
        };
        if (stationActions.Count(button => Equals(button.Style, TryFindResource("PrimaryButton"))) > 1)
            throw new InvalidOperationException("Kodierstation bietet mehrere gleichrangige Hauptaktionen gleichzeitig.");
        if (preparedSession is null && Equals(StationStartAutoModeButton.Style, TryFindResource("PrimaryButton")))
            throw new InvalidOperationException("Kodierstart ohne vorbereiteten Datensatz hervorgehoben.");
        if (preparedSession is null && StationCheckReadbacksButton.IsEnabled)
            throw new InvalidOperationException("Manuelle Readback-Prüfung schon vor einem Kodierlauf freigegeben.");
        if (CurrentTrackedLaunch() is not null &&
            (StationPrepareButton.IsEnabled || StationMarkFailedButton.IsEnabled))
            throw new InvalidOperationException("Neuer Datensatz oder F9-Abschluss bei noch laufendem Kartenprozess angeboten.");
        if (CanOperatorMarkFailed(false, false) || CanOperatorMarkFailed(false, true) ||
            CanOperatorMarkFailed(true, true) || !CanOperatorMarkFailed(true, false))
            throw new InvalidOperationException("F9-Zustandsregel gibt einen laufenden oder nicht vorbereiteten Datensatz frei.");

        checks.Add("Kodierstation: getrennte Kartenprüfung/Vorbereitung/Kodierung; zusätzliche Aktionen eingeklappt; technischer Nachweis erreichbar; höchstens eine Hauptaktion und keine Readback-Prüfung vor einem Lauf. Neuer Datensatz/F9 bleibt während eines laufenden Hostprozesses gesperrt. UI-Vertrag ohne Hardwarelauf.");
    }

    private void VerifyCardInspectionPresentationContract(List<string> checks)
    {
        // Synthetic data only. This tests the presentation boundary, not a real reader/card.
        var unconfirmed = new CardRecognitionReport("UNKNOWN", "UNBEKANNT", "UNBEKANNT",
            [], [], [], "AID-Inventur nicht vollständig.", "Kartenstatus prüfen.", true, "synthetic");
        var confirmedEmpty = new CardRecognitionReport("RECOGNIZED", "LEER", "UNBEKANNT",
            [], [], [], "Vollständige Inventur: keine AIDs.", "Erst den PICC-Schlüsselstatus klären.", true, "synthetic");
        var populated = new CardRecognitionReport("RECOGNIZED", "BELEGT", "UNBEKANNT",
            ["A1B2C3"], [], [], "Vollständige Inventur: 1 Application.", "Fileanalyse bei Bedarf.", true, "synthetic");
        var inconsistent = confirmedEmpty with { ApplicationIds = ["A1B2C3"] };
        var unsafeReport = confirmedEmpty with { ReadOnly = false };
        if (HasConfirmedEmptyInventory(unconfirmed) || HasConfirmedEmptyInventory(inconsistent) ||
            HasConfirmedEmptyInventory(unsafeReport) || !HasConfirmedEmptyInventory(confirmedEmpty))
            throw new InvalidOperationException("Unvollständige/nicht lesende Erkennung wird als leere Karte angezeigt.");
        var unknownState = DescribeCardInspection(unconfirmed);
        var emptyState = DescribeCardInspection(confirmedEmpty);
        var populatedState = DescribeCardInspection(populated);
        if (unknownState.Complete || !unknownState.Title.Contains("UNGEKLÄRT", StringComparison.Ordinal) ||
            !unknownState.NextAction.Contains("Keine Formatierung", StringComparison.Ordinal) ||
            !emptyState.Complete || !emptyState.Title.Contains("KEINE ANWENDUNGEN", StringComparison.Ordinal) ||
            !populatedState.Complete || !populatedState.Title.Contains("ANWENDUNGEN ERKANNT · 1", StringComparison.Ordinal) ||
            DescribeCardInspection(inconsistent).Complete || DescribeCardInspection(unsafeReport).Complete)
            throw new InvalidOperationException("Kartenübersicht verwechselt bestätigte Inventur mit unbekanntem Zustand.");
        if (CanInspectApplicationFiles(unconfirmed) || CanInspectApplicationFiles(confirmedEmpty) ||
            !CanInspectApplicationFiles(populated) || CanInspectApplicationFiles(inconsistent) ||
            CanInspectApplicationFiles(unsafeReport))
            throw new InvalidOperationException("Vertiefte Application-Untersuchung wird ohne bestätigten, widerspruchsfreien Lesebefund angeboten.");

        try
        {
            PopulateTestAnalysisTree(unconfirmed);
            var root = TestAnalysisTree.Items.OfType<TreeViewItem>().Single();
            var headers = root.Items.OfType<TreeViewItem>().Select(node => node.Header?.ToString() ?? "").ToArray();
            if (headers.Any(header => header.StartsWith("0 Applications", StringComparison.Ordinal)) ||
                !headers.Any(header => header.Contains("Kartenbelegung unbekannt", StringComparison.Ordinal)))
                throw new InvalidOperationException("Unvollständige Inventur erscheint als leerer Transponder im Detailbaum.");
            PopulateTestAnalysisTree(confirmedEmpty);
            root = TestAnalysisTree.Items.OfType<TreeViewItem>().Single();
            if (!root.Items.OfType<TreeViewItem>().Any(node =>
                    node.Header?.ToString()?.Contains("0 Applications", StringComparison.Ordinal) == true))
                throw new InvalidOperationException("Bestätigt leere Karte fehlt im technischen Befund.");
        }
        finally
        {
            TestAnalysisTree.Items.Clear();
            TestAnalysisTree.Items.Add(new TreeViewItem { Header = "Noch kein Transponder analysiert", IsExpanded = true });
        }
        if (TestInspectionDetails.IsExpanded || (!settings.ExpertMode && TestAdditionalAnalysis.IsExpanded))
            throw new InvalidOperationException("Kartendetails/Berichte sind im Standard-Startzustand nicht eingeklappt.");
        checks.Add("Kartenuntersuchung: nur vollständige read-only Inventur darf 0 Applications als leer anzeigen; unbekannt und widersprüchlich fail-closed, Expertennachweise bleiben aufklappbar. Synthetische UI-Prüfung vorgemerkt.");
    }

    private void VerifyConstrainedLayoutContract(List<string> checks)
    {
        var originalWidth = Width;
        var originalHeight = Height;
        try
        {
            Width = MinWidth;
            Height = MinHeight;
            Measure(new Size(MinWidth, MinHeight));
            Arrange(new Rect(0, 0, MinWidth, MinHeight));
            UpdateLayout();
            foreach (var page in pages)
            {
                Navigate(page.Key, addHistory: false);
                Measure(new Size(MinWidth, MinHeight));
                Arrange(new Rect(0, 0, MinWidth, MinHeight));
                UpdateLayout();
                if (page.Value.ActualWidth < 500 || page.Value.ActualHeight < 400)
                    throw new InvalidOperationException($"Seite '{page.Key}' besitzt bei {MinWidth:0}×{MinHeight:0} keinen erreichbaren Arbeitsbereich.");
            }
            var longPages = new FrameworkElement[] { PageHome, PageEditor, PageStation, PageProfiles, PageSettings };
            static bool HasVerticalAccess(FrameworkElement page) =>
                page is ScrollViewer { VerticalScrollBarVisibility: ScrollBarVisibility.Auto or ScrollBarVisibility.Visible } ||
                DescendantsAndSelf(page).OfType<ScrollViewer>().Any(scroll => scroll.VerticalScrollBarVisibility is ScrollBarVisibility.Auto or ScrollBarVisibility.Visible);
            if (longPages.Any(page => !HasVerticalAccess(page)))
                throw new InvalidOperationException("Eine lange Arbeitsseite besitzt bei kleinem Fenster keinen vertikalen Zugriff auf alle Aktionen.");
            checks.Add($"Layoutvertrag: alle {pages.Count} Seiten bei {MinWidth:0}×{MinHeight:0} angeordnet; Kodierentscheidung fixiert und verbleibende lange Arbeitsbereiche vollständig scrollbar (DPI-Feldprüfung bleibt Release-Gate)");
        }
        finally
        {
            Width = originalWidth;
            Height = originalHeight;
            Measure(new Size(originalWidth, originalHeight));
            Arrange(new Rect(0, 0, originalWidth, originalHeight));
            UpdateLayout();
        }
    }

    private void VerifyIsolatedProjectFlows(List<string> checks)
    {
        var fixture = Path.Combine(Path.GetTempPath(), "SieEncode", "ui-fixture-" + Guid.NewGuid().ToString("N"));
        var libraryRoot = Path.Combine(fixture, "projects");
        var externalSources = Path.Combine(fixture, "external-sources");
        Directory.CreateDirectory(libraryRoot);
        Directory.CreateDirectory(externalSources);
        try
        {
            var library = LoadProfileLibrary();
            var previousReport = lastTestReportPath;
            try
            {
                lastTestReportPath = Path.Combine(fixture, "application-inventory.result.txt");
                if (LatestInventoryPdfPath() is not null) throw new InvalidOperationException("Fehlendes PDF wird angeboten.");
                File.WriteAllText(Path.ChangeExtension(lastTestReportPath, ".pdf"), "synthetic path fixture");
                if (LatestInventoryPdfPath() != Path.ChangeExtension(lastTestReportPath, ".pdf")) throw new InvalidOperationException("Inventur-PDF nicht erreichbar.");
                lastTestReportPath = Path.Combine(fixture, "recognition.result.txt");
                if (LatestInventoryPdfPath() is not null) throw new InvalidOperationException("Veraltetes Inventur-PDF wird für einen anderen Bericht angeboten.");
                checks.Add("PDF-Istreport: passender Inventurpfad erreichbar; fehlende und veraltete Berichte gesperrt.");
                var valuesDialog = new InventoryComparisonValuesDialog("Synthetic", "A1B2C3",
                    [new VariableDefinition { Id = "serial", Scope = "card", Default = "007", Label = "Seriennummer" }]);
                if (valuesDialog.Values.GetValueOrDefault("serial") != "007") throw new InvalidOperationException("Vergleichsformular verliert explizite Profilvorbelegung.");
                valuesDialog.Close();
                var reportOptions = new ComparisonReportOptionsDialog();
                var imagePath = Path.Combine(fixture, "synthetic-card.png");
                var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
                png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(System.Windows.Media.Imaging.BitmapSource.Create(2, 1, 96, 96,
                    System.Windows.Media.PixelFormats.Rgb24, null, new byte[] { 255, 0, 0, 0, 0, 255 }, 6)));
                using (var imageStream = File.Create(imagePath)) png.Save(imageStream);
                var picture = ComparisonReportOptionsDialog.LoadPicture(imagePath, "Synthetic");
                File.Delete(imagePath);
                if (picture.Width != 2 || picture.Height != 1 || !picture.Rgb.SequenceEqual(new byte[] { 255, 0, 0, 0, 0, 255 }))
                    throw new InvalidOperationException("Kartenbild verliert Farbe, Seitenverhältnis oder Freigabe der Quelldatei.");
                var jpegPixels = new byte[32 * 16 * 3];
                for (var i = 0; i < 32 * 16; i++)
                {
                    jpegPixels[i * 3] = (byte)(i % 32 * 8);
                    jpegPixels[i * 3 + 1] = (byte)(i / 32 * 16);
                }
                var jpegSource = System.Windows.Media.Imaging.BitmapSource.Create(32, 16, 96, 96,
                    System.Windows.Media.PixelFormats.Rgb24, null, jpegPixels, 32 * 3);
                RFiDGear.Builder.RfPrj.CardReportImage? normalJpeg = null;
                for (ushort orientation = 0; orientation <= 8; orientation++)
                {
                    var metadata = new System.Windows.Media.Imaging.BitmapMetadata("jpg");
                    if (orientation > 0) metadata.SetQuery("/app1/ifd/{ushort=274}", orientation);
                    var jpeg = new System.Windows.Media.Imaging.JpegBitmapEncoder { QualityLevel = 95 };
                    jpeg.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(jpegSource, null, metadata, null));
                    var jpegPath = Path.Combine(fixture, "synthetic-oriented.jpg");
                    using (var imageStream = File.Create(jpegPath)) jpeg.Save(imageStream);
                    var oriented = ComparisonReportOptionsDialog.LoadPicture(jpegPath, "Synthetic");
                    File.Delete(jpegPath);
                    normalJpeg ??= oriented;
                    var expected = RFiDGear.Builder.RfPrj.CardReportImageOrientation.Apply(normalJpeg, orientation);
                    if (oriented.Width != expected.Width || oriented.Height != expected.Height || !oriented.Rgb.SequenceEqual(expected.Rgb))
                        throw new InvalidOperationException($"JPEG-EXIF-Ausrichtung {orientation} wurde nicht korrekt übernommen.");
                }
                checks.Add("Kartenbilder: PNG-Farben und JPEG-Import ohne/mit allen acht EXIF-Ausrichtungen geprüft.");
                if (reportOptions.Documentation is not null) throw new InvalidOperationException("Optionale Dokumentation ist unerwartet vorausgewählt.");
                if (reportOptions.Detail != RFiDGear.Builder.RfPrj.CardReportDetail.Full) throw new InvalidOperationException("Vollbericht-Standard fehlt.");
                ((StackPanel)reportOptions.Content).Children.OfType<RadioButton>().Last().IsChecked = true;
                if (reportOptions.Detail != RFiDGear.Builder.RfPrj.CardReportDetail.Compact) throw new InvalidOperationException("Kompaktbericht nicht auswählbar.");
                ((StackPanel)reportOptions.Content).Children.OfType<CheckBox>().Single().IsChecked = true;
                if (reportOptions.Documentation is null || reportOptions.Documentation.HasContent) throw new InvalidOperationException("Leere Dokumentationsauswahl erzeugt unerwartete Inhalte.");
                ((StackPanel)reportOptions.Content).Children.OfType<CheckBox>().Single().IsChecked = false;
                if (reportOptions.Documentation is not null) throw new InvalidOperationException("Abgewählte Dokumentation bleibt aktiv.");
                reportOptions.Close();
                checks.Add("Inhaltsvergleich: Kartenwerteformular mit expliziter Profilvorbelegung initialisiert.");
            }
            finally { lastTestReportPath = previousReport; }
            var shells = TaskShellLibrary.Load(Path.Combine(AppContext.BaseDirectory, "assets", "task-shells"));
            BuildFixtureProject("UI-Bearbeitbar", Path.Combine(libraryRoot, "UI-Bearbeitbar.project.json"), libraryRoot, library, shells);
            BuildFixtureProject("UI-Artefakt", Path.Combine(externalSources, "UI-Artefakt.project.json"), libraryRoot, library, shells);

            projectsDirectory = libraryRoot;
            RefreshProjects();
            if (projects.Count != 2) throw new InvalidOperationException($"UI-Testbibliothek erwartet 2 Projekte, gefunden: {projects.Count}.");
            ProjectSearchText.Text = "UI-Bearbeitbar";
            if (ProjectsGrid.Items.OfType<ProjectCatalogEntry>().Count() != 1)
                throw new InvalidOperationException("Die Projektsuche filtert die sichtbare Bibliothek nicht eindeutig.");
            ProjectSearchText.Text = "";
            if (ProjectsGrid.Items.OfType<ProjectCatalogEntry>().Count() != 2)
                throw new InvalidOperationException("Die Projektsuche stellt nach dem Leeren nicht alle Projekte wieder her.");

            var editable = projects.Single(entry => entry.Name == "UI-Bearbeitbar" && !entry.ArtifactOnly);
            if (editable.HasVault || !editable.HasOperationalBuild || !editable.HasRecognition || editable.Kind != "Einsatzbereit" || editable.KeyState != "Neubau gesperrt")
                throw new InvalidOperationException("Projekt mit nutzbarem Build, aber ohne Vault wird in Nutzung und Neubaufähigkeit nicht korrekt getrennt.");
            SelectProject(editable);
            var definitionBefore = ConcurrentFileWriter.Capture(editable.SourcePath);
            var preview = OfficialBridgeWindow.Preview(editable, libraryRoot, profileStore);
            var storedProject = ProjectJson.Load(editable.SourcePath);
            var composition = library.Compose(storedProject.Profiles.Base, storedProject.Profiles.Customers);
            int appCount = composition.Applications.Count;
            int fileCount = composition.Applications.Sum(app => app.Files.Count);
            if (!preview.Contains($"Anwendungen {appCount} · Dateien {fileCount} · Prüfaufgaben {1 + 2 * appCount + fileCount} ", StringComparison.Ordinal) ||
                preview.Contains(editable.Name, StringComparison.Ordinal) || preview.Contains(editable.SourcePath, StringComparison.Ordinal) ||
                ConcurrentFileWriter.Capture(editable.SourcePath) != definitionBefore ||
                !OfficialBridgeWindow.Preview(null, libraryRoot, profileStore).Contains("Projekte", StringComparison.Ordinal) ||
                !OfficialBridgeWindow.Preview(projects.Single(e => e.ArtifactOnly), libraryRoot, profileStore).Contains("bearbeitbares", StringComparison.Ordinal) ||
                !OfficialBridgeWindow.Preview(editable with { Modified = DateTime.MinValue }, libraryRoot, profileStore).Contains("aktualisieren", StringComparison.Ordinal) ||
                !OfficialBridgeWindow.Preview(editable, externalSources, profileStore).Contains("aktualisieren", StringComparison.Ordinal))
                throw new InvalidOperationException("Die Projektvorschau bestätigt einen falschen Stand oder verändert das Projekt.");
            checks.Add("Lokale Projektvorschau · Umfang aus gesicherter Projektdatei, unveränderte Quelle, alte Auswahl und fremder Ordner abgewiesen.");
            var editableReport = RunSelectedPreflight();
            if (editableReport.Status != "OK" || editableReport.Scope != ProjectPreflightScope.Operational)
                throw new InvalidOperationException("Schlüsselfreie Prüfung des bearbeitbaren Projekts ist fehlgeschlagen.");
            if (!LoadStation(editable) || StationProjectName.Text != editable.Name || !StationPreflightButton.IsEnabled ||
                StationCardStep.Visibility != Visibility.Visible || StationCodingStep.Visibility != Visibility.Visible)
                throw new InvalidOperationException("Bearbeitbares Projekt lässt sich nicht konsistent in die Kodierstation laden.");
            VerifyOperatorUiContract(checks);
            VerifyOperationStartGate(checks);
            VerifySeriesUiFlows(checks);
            RunAnalysis(ProjectJson.Load(editable.SourcePath), editable.SourcePath, Path.Combine(fixture, "analysis"));
            var analyzed = lastAnalysisFiles!.Report;
            if (AnalysisApplicationsGrid.Items.Count != analyzed.Applications.Count || analyzed.Applications.Count == 0)
                throw new InvalidOperationException("Anwendungs- und Schlüsselkontext fehlen in der Expertenanalyse.");
            foreach (var pair in new[] { (AnalysisMasteringGrid, analyzed.MasteringTasks), (AnalysisCodingGrid, analyzed.CodingTasks) })
            {
                var displayed = pair.Item1.Items.Cast<AnalysisTaskRow>().ToArray();
                if (displayed.Length != pair.Item2.Count || displayed.Where((row, index) =>
                    row.Settings != pair.Item2[index].Settings || row.FileContract != pair.Item2[index].FileContract ||
                    row.Position != pair.Item2[index].Position).Any())
                    throw new InvalidOperationException("Taskdetails verlieren Einstellungen, Reihenfolge oder Dateiverträge.");
            }
            checks.Add("Expertenanalyse: vollständiger Anwendungskontext und unveränderte Einstellungen/Dateiverträge aller geplanten Tasks verfügbar.");
            var analyzedProject = ProjectJson.Load(editable.SourcePath);
            var expectedFiles = library.Compose(analyzedProject.Profiles.Base, analyzedProject.Profiles.Customers).Applications
                .SelectMany(app => app.Files.Select(file => (Aid: ProfileValidator.NormalizeAid(app.Id), File: file))).ToArray();
            var displayedFiles = AnalysisFilesGrid.Items.Cast<AnalysisFileRow>().ToArray();
            if (displayedFiles.Length != expectedFiles.Length || expectedFiles.Any(expected =>
                !displayedFiles.Any(row => row.Aid == expected.Aid && row.File.StartsWith($"{expected.File.Id:D2} · ") &&
                    row.Details == FileExpertDescription.FromFile(expected.File))))
                throw new InvalidOperationException("Dateirechte oder Datenrezepte fehlen in der Expertenansicht.");
            checks.Add("Expertenanalyse: Dateirechte, Erstellungseinstellungen und vollständige Datenrezepte stimmen mit den synthetischen Profilen überein.");
            CaptureWorkspaceReview();
            UpdateLayout();
            InitializeAutomationContract();
            VerifyAutomationContract(this);

            var artifact = projects.Single(entry => entry.Name == "UI-Artefakt" && entry.ArtifactOnly);
            SelectProject(artifact);
            var artifactReport = RunSelectedPreflight();
            if (artifactReport.Status != "OK" || artifactReport.Scope != ProjectPreflightScope.Artifact)
                throw new InvalidOperationException("Strukturelle Prüfung des reinen Bauartefakts ist fehlgeschlagen.");
            if (!LoadStation(artifact) || StationProjectName.Text != artifact.Name || !StationPreflightButton.IsEnabled)
                throw new InvalidOperationException("Reines Bauartefakt lässt sich nicht konsistent in die Kodierstation laden.");
            UpdateLayout();
            InitializeAutomationContract();
            VerifyAutomationContract(this);

            var recognitionPlan = Path.Combine(editable.ProjectDirectory, "card-recognition.plan.json");
            var recognitionProject = Path.Combine(editable.ProjectDirectory, editable.Name + "_CardRecognition_ReadOnly.rfPrj");
            if (File.Exists(recognitionProject))
                throw new InvalidOperationException("Neuer Build erzeugt eine alte Kartenerkennung.");
            File.Delete(recognitionPlan);
            if (!ProjectPreflight.InspectArtifacts(editable.ProjectDirectory).Issues.Any(i => i.Code == "HOST_LAYOUT"))
                throw new InvalidOperationException("Der fehlende Readerplan im neuen Build muss die Prüfung sperren.");
            checks.Add("Originalprojekt · unvollständiger Readerplan bleibt auch ohne Quelldatei gesperrt.");

            // Keep the historical compatibility check independent. Convert only this
            // temporary UI fixture into the pre-recognition, reference-only format.
            if (editable.Name != "UI-Bearbeitbar" || !Path.GetFullPath(editable.ProjectDirectory).StartsWith(
                    Path.GetFullPath(libraryRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Falscher Ordner für die synthetische Altprojektprüfung.");
            var oldManifestPath = Path.Combine(editable.ProjectDirectory, "builder.manifest.json");
            var oldManifest = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(oldManifestPath))!.AsObject();
            oldManifest.Remove("hostContract");
            oldManifest.Remove("bundledRuntime");
            oldManifest["schemaVersion"] = "1.0";
            File.WriteAllText(oldManifestPath, oldManifest.ToJsonString());
            File.WriteAllText(Path.Combine(editable.ProjectDirectory, "rfidgear.host-contract.json"),
                JsonSerializer.Serialize(new { projectName = editable.Name, schemaVersion = "1.1", contractId = "de.rfidgear.host.v1" }));
            foreach (var path in Directory.EnumerateFiles(editable.ProjectDirectory, "*.rfPrj"))
            {
                var old = RfPrjArchive.Load(path);
                foreach (var task in old.Tasks.Where(t => t.Element("KeyBindings") is not null))
                {
                    task.Element("KeyBindings")!.Remove();
                    TaskXml.Set(task, "DesfireAppKeyCurrent", RfPrjSecretProtection.ReferencePrefix + "synthetic");
                }
                RfPrjArchive.Save(path, old);
            }
            RefreshProjects();
            var legacy = projects.Single(entry => entry.Name == "UI-Bearbeitbar" && !entry.ArtifactOnly);
            if (!legacy.HasOperationalBuild || legacy.HasRecognition || legacy.Kind != "Altbuild nutzbar" || legacy.KeyState != "Neubau gesperrt")
                throw new InvalidOperationException("Kompatibler Altbuild wird in der Projektbibliothek nicht eindeutig als nutzbar, aber nicht neu baubar dargestellt.");
            SelectProject(legacy);
            var legacyReport = RunSelectedPreflight();
            if (legacyReport.Status != "OK" || !IsLegacyCompatibilityReport(legacyReport))
                throw new InvalidOperationException("Kompatibler Altbuild wird durch das additive Erkennungsmodul vollständig gesperrt.");
            var runtimeCanAutorun = File.Exists(settings.RFiDGear.ExecutablePath) &&
                rfidgearCapabilities?.Has(RFiDGearCapabilityId.AutorunOnce) == true;
            if (!LoadStation(legacy) || StationRecognitionButton.IsEnabled || StationRecognitionButton.Visibility != Visibility.Collapsed ||
                StationPreflightTransportButton.IsEnabled != runtimeCanAutorun || StationLegacyTransportButton.IsEnabled != runtimeCanAutorun ||
                StationLegacyTransportButton.Visibility != Visibility.Visible || !StationPrepareButton.IsEnabled)
                throw new InvalidOperationException("Kodierstation gibt beim Altbuild nicht exakt die vorhandenen sicheren Funktionen frei.");
            DisplayProjectPreflight(legacyReport);
            if (!ProjectPreflightTitle.Text.Contains("Altprojekt verwendbar", StringComparison.Ordinal) ||
                !ProjectPreflightSummary.Text.Contains("Transponder-Erkennung", StringComparison.Ordinal))
                throw new InvalidOperationException("Altprojekt-Einschränkung wird dem Bediener nicht verständlich erklärt.");

            var collisionName = "Bestehendes Projekt";
            var collisionPath = Path.Combine(libraryRoot, collisionName, collisionName + ".project.json");
            Directory.CreateDirectory(Path.GetDirectoryName(collisionPath)!);
            var collisionProject = ProjectDraftFactory.Create(library, collisionName);
            ProjectJson.Save(collisionPath, ProjectJson.WithoutProductiveSecrets(collisionProject));
            var collisionBefore = File.ReadAllBytes(collisionPath);
            LoadEditor(ProjectDraftFactory.Create(library, collisionName), "");
            VerifyPiccFlagBindings(checks);
            var collisionRejected = false;
            try { SaveEditorProject(saveAs: false); }
            catch (InvalidOperationException exception) when (exception.Message.Contains("niemals still überschrieben", StringComparison.Ordinal)) { collisionRejected = true; }
            if (!collisionRejected || !collisionBefore.SequenceEqual(File.ReadAllBytes(collisionPath)))
                throw new InvalidOperationException("Ein neuer Projektentwurf kann ein gleichnamiges Projekt still überschreiben.");
            ClearEditor();

            checks.Add("Projektbibliothek: Nutzung, Neubaufähigkeit, Vault, kompatibler Altbuild und reines Bauartefakt sichtbar unterschieden");
            checks.Add("Projektverwaltung: Suche filtert und setzt vollständig zurück; gleichnamige Neuprojekte überschreiben keine vorhandene Definition");
            checks.Add("Projektprüfung: Betriebscheck ohne Vault, kompatibler Altbuild und struktureller Artefaktcheck erfolgreich");
            checks.Add("Kodierstation: aktuelle und alte Projekttypen geladen; nur vorhandene Funktionen freigegeben; keine Hardwareaktion gestartet");
        }
        finally
        {
            selectedProject = null;
            sessionDefinition = null;
            operationCatalog = null;
            projects.Clear();
            if (Directory.Exists(fixture)) Directory.Delete(fixture, recursive: true);
        }
    }

    private void VerifySeriesUiFlows(List<string> checks)
    {
        if (stationFields.Count == 0) throw new InvalidOperationException("UI-Serientest benötigt mindestens ein Kartendatenfeld.");
        var seriesField = stationFields[0];
        StationSeriesField.SelectedIndex = 0;

        StationMode.SelectedIndex = 1;
        UpdateSeriesUi();
        if (CurrentSeriesMode() != CodingSeriesMode.Sequential || StationSequencePanel.Visibility != Visibility.Visible || StationListPanel.Visibility != Visibility.Collapsed)
            throw new InvalidOperationException("Der sichtbare Modus 'Fortlaufend' wurde nicht korrekt aufgebaut.");
        StationSequenceValue.Text = "0099";
        StationSequenceStep.Text = "2";
        ApplySeriesInput();
        if (seriesField.Value != "0099") throw new InvalidOperationException("Die fortlaufende Nummer wurde nicht in die sichtbaren Kartendaten übernommen.");
        AdvanceSeriesInput();
        if (StationSequenceValue.Text != "0101" || seriesField.Value != "0101" || StationState.Text != "NÄCHSTE NUMMER")
            throw new InvalidOperationException("Die sichtbare Serienfortschaltung erhält Nummernbreite oder Zustand nicht.");

        StationMode.SelectedIndex = 2;
        UpdateSeriesUi();
        if (CurrentSeriesMode() != CodingSeriesMode.List || StationListPanel.Visibility != Visibility.Visible || StationSequencePanel.Visibility != Visibility.Collapsed)
            throw new InvalidOperationException("Der sichtbare Modus 'Liste' wurde nicht korrekt aufgebaut.");
        stationQueue = new IReadOnlyDictionary<string, string>[]
        {
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [seriesField.Id] = "L-0001" },
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [seriesField.Id] = "L-0002" }
        };
        stationQueueIndex = 0;
        ApplySeriesInput();
        if (seriesField.Value != "L-0001") throw new InvalidOperationException("Der erste sichtbare Listendatensatz wurde nicht übernommen.");
        AdvanceSeriesInput();
        if (stationQueueIndex != 1 || seriesField.Value != "L-0002" || StationState.Text != "NÄCHSTER LISTENEINTRAG")
            throw new InvalidOperationException("Die sichtbare Listenfortschaltung erreicht den zweiten Datensatz nicht.");
        AdvanceSeriesInput();
        if (stationQueueIndex != 2 || StationState.Text != "LISTE ABGESCHLOSSEN" || !StationQueueInfo.Text.Contains("2 Datensätze", StringComparison.Ordinal))
            throw new InvalidOperationException("Das sichtbare Listenende wird nicht eindeutig gemeldet.");

        StationMode.SelectedIndex = 0;
        UpdateSeriesUi();
        stationQueue = [];
        stationQueueIndex = -1;
        checks.Add("Serienoberfläche: Fortlaufend und Liste sichtbar umgeschaltet, Werte übernommen und bis zum Listenende fortgeschaltet");
    }

    private void VerifyOperatorUiContract(List<string> checks)
    {
        if (!StationGuidanceTitle.Text.StartsWith("PROJEKT GELADEN", StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(StationGuidanceExplanation.Text) ||
            string.IsNullOrWhiteSpace(StationGuidanceNextAction.Text) ||
            string.IsNullOrWhiteSpace(StationGuidanceEvidence.Text))
            throw new InvalidOperationException("Die primäre Bedienentscheidung ist nach dem Laden eines Projekts nicht vollständig sichtbar.");
        if (!Equals(StationPrepareButton.Content, "1 · Daten prüfen und bereitstellen (Enter)") ||
            !Equals(StationStartAutoModeButton.Content, "2 · Kodierung ausdrücklich starten") ||
            !Equals(StationCheckReadbacksButton.Content, "Ergebnis aktualisieren (F8)") ||
            StationCheckReadbacksButton.ToolTip is not string hint || !hint.Contains("automatisch", StringComparison.Ordinal))
            throw new InvalidOperationException("Der normale Kodierweg zeigt zwei erforderliche Aktionen und die optionale manuelle Ergebnisaktualisierung nicht eindeutig.");
        if (StationOpenRFiDGearButton is null || StationMasteringAutoButton is null ||
            StationRecoveryTransportButton is null || StationApplicationAcceptanceButton is null)
            throw new InvalidOperationException("Experten- oder erweiterte Kartenfunktionen gingen bei der UI-Vereinfachung verloren.");
        checks.Add("Bedienentscheidung: Erklärung, nächste Aktion und Nachweis sichtbar; Kodierlauf automatisch überwacht; optionale Ergebnisaktualisierung sowie Experten- und Kartenfunktionen erhalten");
    }

    private void VerifyOperationStartGate(List<string> checks)
    {
        var transportWasEnabled = StationPreflightTransportButton.IsEnabled;
        var masteringWasEnabled = StationMasteringAutoButton.IsEnabled;
        var recoveryWasEnabled = StationRecoveryTransportButton.IsEnabled;
        StationPreflightTransportButton.IsEnabled = true;
        if (!TryBeginOperationStart()) throw new InvalidOperationException("Die Betriebsstart-Sperre lässt sich nicht erstmals belegen.");
        try
        {
            if (TryBeginOperationStart()) throw new InvalidOperationException("Ein zweiter Betriebsstart wurde während eines offenen Sicherheitsdialogs zugelassen.");
            if (StationPreflightTransportButton.IsEnabled || StationMasteringAutoButton.IsEnabled || StationRecoveryTransportButton.IsEnabled)
                throw new InvalidOperationException("Betriebsaktionen bleiben während eines offenen Sicherheitsdialogs bedienbar.");
        }
        finally { EndOperationStart(); }
        if (operationStartInProgress || StationPreflightTransportButton.IsEnabled != transportWasEnabled ||
            StationMasteringAutoButton.IsEnabled != masteringWasEnabled ||
            StationRecoveryTransportButton.IsEnabled != recoveryWasEnabled)
            throw new InvalidOperationException("Betriebsaktionen erhielten nach Freigabe der Start-Sperre nicht ihren vorherigen Capability-Zustand zurück.");
        checks.Add("Betriebsstart: modale Sicherheitsdialoge sperren alle weiteren Reader-/Kartenstarts gegen Reentrancy");
    }

    private static void BuildFixtureProject(string name, string sourcePath, string libraryRoot, ProfileLibrary library, TaskShellLibrary shells)
    {
        var project = ProjectDraftFactory.Create(library, name);
        project.Project.OutputDirectory = ".";
        project.Productive.PiccKey.Value = new string('A', 32);
        foreach (var aid in project.Productive.ApplicationKeys.Keys.ToArray())
            project.Productive.ApplicationKeys[aid] = project.Productive.ApplicationKeys[aid].Select((_, index) => new string((char)('B' + index), 32)).ToList();
        ProjectJson.Save(sourcePath, ProjectJson.WithoutProductiveSecrets(project));
        var result = new ProjectBuildService().Build(project, library, shells, sourcePath, libraryRoot, Version + "-ui-smoke");
        if (result.Preflight.Status != "OK") throw new InvalidOperationException($"UI-Testprojekt '{name}' konnte nicht gebaut werden.");
    }
}
