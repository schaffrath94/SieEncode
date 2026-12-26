using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;
using RFiDGear.Builder.Runtime;

namespace RFiDGear.Builder.App;

public partial class MainWindow
{
    private readonly ObservableCollection<EditorTextField> editorValues = [];
    private readonly ObservableCollection<EditorTextField> editorTransportKeys = [];
    private readonly ObservableCollection<EditorKeyField> editorProductiveKeys = [];
    private readonly ObservableCollection<InitialKeySet> editorInitialKeySets = [];
    private ProfileLibrary? editorLibrary;
    private ProjectDefinition? editorProject;
    private string editorSourcePath = "";
    private FileRevision editorProjectRevision = FileRevision.Missing;
    private FileRevision editorVaultRevision = FileRevision.Missing;
    private bool editorDirty;
    private bool editorKeysPersisted;
    private bool editorVaultVerified;
    private int editorVaultVersion;
    private ProjectKeyVaultPayload? editorVaultPayload;
    private bool suppressEditorChanges;
    private Func<IReadOnlyList<WindowsVaultIdentity>> loadEditorVaultIdentities = WindowsVaultIdentityService.List;

    private void InitializeProjectEditor()
    {
        EditorProjectValues.ItemsSource = editorValues;
        EditorTransportKeys.ItemsSource = editorTransportKeys;
        EditorProductiveKeys.ItemsSource = editorProductiveKeys;
        EditorInitialKeySet.ItemsSource = editorInitialKeySets;
        EditorSaveButton.IsEnabled = false;
        EditorBuildButton.IsEnabled = false;
    }

    private void EditSelectedProject_Click(object sender, RoutedEventArgs e)
    {
        if (selectedProject is null) { SetStatus("Bitte zuerst ein Projekt auswählen.", true); return; }
        if (selectedProject.ArtifactOnly)
        {
            try { OpenMigratedProject(new LegacyProjectMigrationService().Import(selectedProject.SourcePath, LoadProfileLibrary())); }
            catch (Exception exception) { ShowError(exception); }
            return;
        }
        OpenProjectEditor(selectedProject);
    }

    private void ImportLegacyProject_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var dialog = new OpenFileDialog
            {
                Title = "Alte RFiDGear-Projektkonfiguration importieren",
                Filter = "JSON-Projektdateien (*.json)|*.json|Alle Dateien (*.*)|*.*",
                InitialDirectory = Directory.Exists(projectsDirectory) ? projectsDirectory : null
            };
            if (dialog.ShowDialog(this) != true) return;
            OpenMigratedProject(new LegacyProjectMigrationService().Import(dialog.FileName, LoadProfileLibrary()));
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void OpenMigratedProject(LegacyProjectMigrationResult result)
    {
        if (!CanReplaceEditor()) return;
        LoadEditor(result.Project, "");
        ClearProjectSelection();
        CurrentProject.Text = result.Project.Project.Name + " · migriert · ungespeichert";
        SetEditorDirty(true);
        Navigate("Editor");
        var imported = result.ImportedValues.Count == 0 ? "keine Fachwerte" : string.Join(", ", result.ImportedValues.Select(NormalizeVisibleFieldLabel));
        EditorValidation.Text = $"{result.SourceKind} sicher als neuer Entwurf geöffnet · übernommen: {imported}. " + string.Join(" ", result.Warnings);
        SetStatus($"{result.SourceKind} als neuer keyfreier Mastering-Entwurf geöffnet; Quelldatei bleibt unverändert.");
        MessageBox.Show(this,
            $"Ein neuer, noch ungespeicherter Mastering-Entwurf wurde vorbereitet.\n\nQuelle: {result.SourcePath}\nÜbernommen: {imported}\n\n" + string.Join("\n", result.Warnings) +
            "\n\nBitte Profilwahl, Fachwerte und Ausgabeziel prüfen. Erst Speichern erzeugt eine neue *.project.json.",
            "Projekt sicher migriert", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void OpenProjectEditor(ProjectCatalogEntry entry)
    {
        try
        {
            if (!CanReplaceEditor()) return;
            LoadStoredEditor(entry.SourcePath);
            SelectProject(entry);
            Navigate("Editor");
            SetStatus("Projekt zur Bearbeitung geöffnet: " + entry.Name);
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void NewProject_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var variants = LoadProfileLibrary().Profiles.Where(item => item.Profile.Kind == "base")
                .OrderBy(item => item.Profile.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(item => item.Profile.Id, StringComparer.Ordinal)
                .Select(item => ProfileListRow.Create(item)).ToArray();
            if (variants.Length == 0)
            {
                if (settings.ExpertMode)
                {
                    LoadProfiles();
                    Navigate("Profiles");
                    ProfileCreationTools.IsExpanded = true;
                    ProfileCreationTools.BringIntoView();
                    SetStatus("Noch kein Grundprofil vorhanden. Ein Grundprofil anlegen oder importieren.");
                }
                else
                {
                    Navigate("Settings", settingsTab: WorkplaceTab);
                    ProfilesDirectoryText.BringIntoView();
                    ProfilesDirectoryText.Focus();
                    SetStatus("Kein Grundprofil gefunden. Bitte den gemeinsamen Profilordner auswählen und die Einstellungen speichern.");
                }
                return;
            }
            if (variants.Length == 1) StartProjectWithVariant(variants[0]);
            else
            {
                var dialog = new ProfileVariantWindow(variants) { Owner = this };
                if (dialog.ShowDialog() == true && dialog.SelectedVariant is { } selected)
                    StartProjectWithVariant(selected);
            }
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void StartProjectWithVariant(ProfileListRow row)
    {
        if (!CanReplaceEditor()) return;
        var library = LoadProfileLibrary();
        var selected = row.RequireCurrent(library);
        LoadEditor(ProjectDraftFactory.CreateForBase(library, selected.Profile.Id, CreateUniqueProjectName()), "", library);
        ClearProjectSelection();
        CurrentProject.Text = "Neues, ungespeichertes Projekt";
        Navigate("Editor");
        SetEditorDirty(true);
        PageEditor.ScrollToTop();
        EditorProjectName.Focus();
        EditorProjectName.SelectAll();
        SetStatus("Projektname und Profile prüfen. Danach die Schlüsselquelle für dieses Projekt wählen.");
    }

    private ProfileLibrary LoadEditorLibrary()
        => editorLibrary = LoadProfileLibrary();

    private static int ReadVaultVersion(string projectPath)
    {
        if (string.IsNullOrWhiteSpace(projectPath)) return 0;
        var vaultPath = ProjectKeyVault.GetPath(projectPath);
        if (!File.Exists(vaultPath)) return 0;
        try { return ProjectGroupVault.IsGroupVaultFile(vaultPath) ? ProjectGroupVault.ProtectionLevel : JsonSerializer.Deserialize<KeyVaultDocument>(File.ReadAllText(vaultPath), ProjectJson.Options)?.Version ?? 0; }
        catch { return 0; }
    }

    private void LoadStoredEditor(string path)
    {
        // Keep the loaded document and its revision tied to the same file.
        using var source = File.OpenRead(path);
        LoadEditor(ProjectJson.Load(path), path);
    }

    private void RequireCurrentEditorFiles()
    {
        if (string.IsNullOrWhiteSpace(editorSourcePath)) throw new InvalidOperationException("Projekt bitte zuerst speichern.");
        if (ConcurrentFileWriter.Capture(editorSourcePath) != editorProjectRevision)
            throw new ConcurrentFileChangeException(editorSourcePath);
        var vaultPath = ProjectKeyVault.GetPath(editorSourcePath);
        if (ConcurrentFileWriter.Capture(vaultPath) != editorVaultRevision)
            throw new ConcurrentFileChangeException(vaultPath);
    }

    private void LoadEditor(ProjectDefinition project, string sourcePath, ProfileLibrary? selectedLibrary = null)
    {
        suppressEditorChanges = true;
        try
        {
            var library = selectedLibrary ?? LoadProfileLibrary();
            editorProject = ProjectDraftFactory.Synchronize(project, library);
            editorLibrary = library;
            EditorProfileConflict.Visibility = EditorReloadProfilesButton.Visibility = Visibility.Collapsed;
            editorSourcePath = string.IsNullOrWhiteSpace(sourcePath) ? "" : Path.GetFullPath(sourcePath);
            editorStartedWithoutFile = string.IsNullOrWhiteSpace(editorSourcePath);
            editorProjectRevision = string.IsNullOrWhiteSpace(editorSourcePath) ? FileRevision.Missing : ConcurrentFileWriter.Capture(editorSourcePath);
            editorVaultRevision = string.IsNullOrWhiteSpace(editorSourcePath) ? FileRevision.Missing : ConcurrentFileWriter.Capture(ProjectKeyVault.GetPath(editorSourcePath));
            editorKeysModified = false;
            editorKeysPersisted = false;
            editorVaultVerified = false;
            editorGroupRecovery = false;
            editorVaultVersion = ReadVaultVersion(editorSourcePath);
            editorVaultPayload = editorProject.Project.KeyLibrary is null && string.IsNullOrWhiteSpace(editorSourcePath)
                ? ProjectKeyVault.FromProject(editorProject) : null;

            RefreshEditorProfileChoices(library);

            EditorProjectName.Text = editorProject.Project.Name;
            EditorCardMode.ItemsSource = new[]
            {
                new ProfileChoice(CardOperationMode.FullCard, "Neue Karte vollständig aufbauen"),
                new ProfileChoice(CardOperationMode.ExtendExisting, "Bestehende Karte um Zusatzprofil erweitern")
            };
            EditorCardMode.SelectedValue = editorProject.Project.CardMode;
            EditorOutputDirectory.Text = editorProject.Project.OutputDirectory;
            EditorBuildMastering.IsChecked = editorProject.Project.Build.Contains("Mastering", StringComparer.OrdinalIgnoreCase);
            EditorBuildCoding.IsChecked = editorProject.Project.Build.Contains("Coding", StringComparer.OrdinalIgnoreCase);
            SetComboValue(EditorTransportPiccType, editorProject.Transport.PiccKey.Type);
            EditorTransportPiccKey.Text = editorProject.Transport.PiccKey.Value;
            SetComboValue(EditorProductivePiccType, editorProject.Productive.PiccKey.Type);
            EditorProductivePiccKey.Text = editorProject.Productive.PiccKey.Value;
            EditorPiccKeySettings.Text = editorProject.Productive.PiccKeySettings;
            SetPiccSettingsFlags(editorProject.Productive.PiccKeySettings);
            PopulateDynamicEditorFields();
            RefreshInitialKeySets();
            RefreshCardModeUi();
            EditorSourcePath.Text = string.IsNullOrWhiteSpace(editorSourcePath) ? "Noch nicht gespeichert" : editorSourcePath;
            EditorReferenceDetails.IsExpanded = false;
            EditorTransportSettings.IsExpanded = EditorProductiveKeyDetails.IsExpanded = false;
            EditorReferenceSummary.Text = "";
            EditorVaultStatus.Text = editorProject.Project.KeyLibrary is not null ? "" :
                string.IsNullOrWhiteSpace(editorSourcePath) ? "Eine Projektdatei enthält keine Schlüsselwerte." :
                editorVaultRevision.Exists ? "Projekt-Vault vorhanden. Zum Bearbeiten der Schlüssel zuerst entsperren." :
                "Der ursprüngliche Vault fehlt. Vorhandene Builds liefern keine Schlüssel für den Editor.";
            EditorValidation.Text = string.IsNullOrWhiteSpace(editorSourcePath)
                ? "Der Entwurf ist nur in diesem Fenster geöffnet."
                : "Änderungen werden am bestehenden Pfad gespeichert. „Speichern unter“ legt eine separate Kopie an.";
            EditorSaveButton.IsEnabled = true;
            RefreshProfileBindingStatus();
            SetEditorDirty(false);
        }
        finally { suppressEditorChanges = false; }
    }

    private void RefreshEditorProfileChoices(ProfileLibrary library)
    {
        if (editorProject is null) return;
        ProfileChoice[] Options(string kind) => library.Profiles
            .Where(item => item.Profile.Kind == kind)
            .GroupBy(item => $"{item.Profile.Name} · {item.Profile.Version}", StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.CurrentCultureIgnoreCase)
            .SelectMany(group => group.Select(item => new ProfileChoice(item.Profile.Id,
                group.Count() > 1 ? $"{group.Key} ({item.Profile.Id})" : group.Key)))
            .ToArray();
        var bases = Options("base");
        var customers = Options("customer");
        EditorBaseProfile.ItemsSource = bases;
        EditorBaseProfile.SelectedValue = editorProject.Profiles.Base;
        EditorCustomerProfiles.ItemsSource = customers;
        EditorCustomerProfiles.Visibility = customers.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        EditorNoAdditionalProfiles.Visibility = customers.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        EditorCustomerProfiles.SelectedItems.Clear();
        foreach (var choice in customers.Where(choice => editorProject.Profiles.Customers.Contains(choice.Id, StringComparer.Ordinal)))
            EditorCustomerProfiles.SelectedItems.Add(choice);
    }

    private void PopulateDynamicEditorFields()
    {
        if (editorProject is null || editorLibrary is null) return;
        var composition = editorLibrary.Compose(editorProject.Profiles.Base, editorProject.Profiles.Customers);
        IReadOnlyList<ApplicationDefinition> keyApplications;
        IReadOnlyList<VariableDefinition> operationVariables;
        try
        {
            keyApplications = CardOperationMode.SelectApplications(composition, editorProject);
            operationVariables = CardOperationMode.SelectVariables(composition, editorProject);
        }
        catch (InvalidDataException)
        {
            keyApplications = [];
            operationVariables = [];
        }
        var extension = CardOperationMode.IsExtension(editorProject);
        var baseInfo = editorLibrary.Get(editorProject.Profiles.Base).Profile;
        EditorAdditionalLabel.Text = extension ? "Zusatzprofile (mindestens eins)" : "Zusatzprofile (optional)";
        EditorVariantPreview.Text = $"ID {baseInfo.Id} · Code {baseInfo.Code}\n" +
            (extension && keyApplications.Count == 0 ? "Zusatzprofil mit neuer Anwendung auswählen."
                : $"Je Karte   {ProfileListRow.DescribeInputs(operationVariables, "card")}");
        editorValues.Clear();
        foreach (var variable in operationVariables.Where(variable => variable.Scope == "project"))
        {
            var format = variable.Type switch { "hex" => "HEX-Bytes", "text" => "Text", _ => "Ziffern" };
            var length = variable.Length is not null ? $"Länge {variable.Length}" : variable.AllowedLengths is not null ? "Längen " + string.Join("/", variable.AllowedLengths) : variable.MinLength is not null || variable.MaxLength is not null ? $"Länge {variable.MinLength?.ToString() ?? "1"}..{variable.MaxLength?.ToString() ?? "∞"}" : "";
            var constraints = string.IsNullOrEmpty(length) ? format : format + " · " + length;
            var maximum = variable.Length ?? variable.AllowedLengths?.DefaultIfEmpty(0).Max() ?? variable.MaxLength ?? 0;
            editorValues.Add(new EditorTextField(variable.Id, NormalizeVisibleFieldLabel(variable.Id, variable.Label) + (variable.Required ? " *" : ""), editorProject.Values.GetValueOrDefault(variable.Id, variable.Default ?? ""), constraints, MarkEditorDirty, maximum));
        }

        EditorValuesHint.Text = editorValues.Count == 0 ? "Für diese Profile sind keine Projektdaten einzutragen." :
            editorValues.Any(f => f.Label.EndsWith(" *", StringComparison.Ordinal)) ? "Mit * markierte Felder sind erforderlich." :
            "Die folgenden Angaben sind optional.";
        var cardLabels = operationVariables.Where(v => v.Scope == "card")
            .Select(v => NormalizeVisibleFieldLabel(v.Id, v.Label)).ToArray();
        if (cardLabels.Length > 0)
            EditorValuesHint.Text += "\nSpäter je Karte eingeben · " + string.Join(", ", cardLabels);
        editorTransportKeys.Clear();
        foreach (var type in keyApplications.Select(application => application.KeyType).Distinct(StringComparer.OrdinalIgnoreCase).Order())
            editorTransportKeys.Add(new EditorTextField(type, "Application-Grundkey " + type, editorProject.Transport.ApplicationKeys.GetValueOrDefault(type, ""), "", MarkEditorInitialKeysChanged));

        editorProductiveKeys.Clear();
        foreach (var application in keyApplications)
        {
            var aid = ProfileValidator.NormalizeAid(application.Id);
            editorProject.Productive.ApplicationKeys.TryGetValue(aid, out var existing);
            for (var index = 0; index < application.KeyCount; index++)
            {
                var usage = ApplicationKeyUsage.For(application, index);
                editorProductiveKeys.Add(new EditorKeyField(aid, index, application.KeyType,
                    $"{application.Name} · {aid} · Key {index} · {application.KeyType}",
                    existing is not null && index < existing.Count ? existing[index] : "", MarkEditorKeysChanged,
                    usage.Files.Length == 0 ? usage.Summary : usage.Summary + "\n" + usage.Files));
            }
        }
    }

    private void EditorCardMode_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (suppressEditorChanges || editorProject is null || EditorCardMode.SelectedValue is not string mode) return;
        if (mode == CardOperationMode.ExtendExisting && HasUnsavedEditorKeys &&
            (editorProductiveKeys.Any(field => !string.IsNullOrWhiteSpace(field.Value)) || !string.IsNullOrWhiteSpace(EditorProductivePiccKey.Text)))
        {
            suppressEditorChanges = true;
            try { EditorCardMode.SelectedValue = editorProject.Project.CardMode; }
            finally { suppressEditorChanges = false; }
            EditorProfileConflict.Text = "Vor der Kartenerweiterung bitte die ungesicherten Schlüssel des bisherigen Entwurfs im Vault sichern.";
            EditorProfileConflict.Visibility = Visibility.Visible;
            return;
        }
        editorProject.Project.CardMode = mode;
        suppressEditorChanges = true;
        try
        {
            PopulateDynamicEditorFields();
            RefreshCardModeUi();
            EditorProfileConflict.Visibility = Visibility.Collapsed;
        }
        finally { suppressEditorChanges = false; }
        editorKeysPersisted = false;
        editorVaultVerified = false;
        SetEditorDirty(true);
        RefreshEditorWorkflow();
    }

    private void RefreshCardModeUi()
    {
        if (editorProject is null) return;
        var extension = CardOperationMode.IsExtension(editorProject);
        EditorCardModeGuidance.Text = extension
            ? "Wählen Sie unter „2 · Profile“ ein Zusatzprofil mit neuer Anwendung. Bestehende Anwendungen bleiben erhalten. PICC-Schlüsselwechsel und Format-Recovery sind gesperrt. Vor dem Schreiben ist eine erfolgreiche Transponder-Erkennung erforderlich."
            : "Baut einen neuen oder bewusst zurückgesetzten Transponder vollständig aus Grund- und Zusatzprofilen auf.";
        EditorProductivePiccPanel.Visibility = extension ? Visibility.Collapsed : Visibility.Visible;
        EditorGenerateKeysButton.Content = extension ? "Schlüssel für neue Anwendungen erzeugen" : "Neue Schlüssel erzeugen";
    }

    private void EditorProfileSelection_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (suppressEditorChanges || editorProject is null || editorLibrary is null || EditorBaseProfile.SelectedValue is not string baseId) return;
        var customerIds = EditorCustomerProfiles.SelectedItems.Cast<ProfileChoice>().Select(choice => choice.Id).ToList();
        try
        {
            // Validate the whole prospective combination before capturing or pruning any editor data.
            var composition = editorLibrary.Compose(baseId, customerIds);
            EnsureKeyFieldsRetained(composition);
            var baseChanged = editorProject.Profiles.Base != baseId;
            var usePiccDefault = baseChanged && editorStartedWithoutFile && string.IsNullOrEmpty(editorSourcePath) &&
                GetPiccSettingsFlags() == ProjectDraftFactory.DefaultPiccSettings(editorLibrary.Get(editorProject.Profiles.Base));
            var newPiccDefault = usePiccDefault ? ProjectDraftFactory.DefaultPiccSettings(editorLibrary.Get(baseId)) : null;
            CaptureEditorControls(includeProfiles: false);
            editorProject.Profiles.Base = baseId;
            editorProject.Profiles.Customers = customerIds;
            ProjectDraftFactory.Synchronize(editorProject, editorLibrary);
            editorKeysPersisted = false;
            editorVaultVerified = false;
            suppressEditorChanges = true;
            try
            {
                if (newPiccDefault is not null)
                {
                    editorProject.Productive.PiccKeySettings = newPiccDefault;
                    EditorPiccKeySettings.Text = editorProject.Productive.PiccKeySettings;
                    SetPiccSettingsFlags(editorProject.Productive.PiccKeySettings);
                }
                PopulateDynamicEditorFields();
                EditorProfileConflict.Visibility = Visibility.Collapsed;
            }
            finally { suppressEditorChanges = false; }
            SetEditorDirty(true);
            RefreshProfileBindingStatus();
            EditorValidation.Text = EditorBindProfilesButton.IsEnabled
                ? "Prüfen Sie die gewählten Profile und übernehmen Sie die neuen Profilstände."
                : "Profile und Projektdaten sind abgeglichen. Prüfen Sie die benötigten Schlüssel.";
        }
        catch (Exception exception) when (exception is InvalidDataException or KeyNotFoundException)
        {
            suppressEditorChanges = true;
            try { RefreshEditorProfileChoices(editorLibrary); }
            finally { suppressEditorChanges = false; }
            EditorProfileConflict.Text = "Die bisherige Auswahl bleibt erhalten. " + exception.Message;
            EditorProfileConflict.Visibility = Visibility.Visible;
        }
    }

    private void EnsureKeyFieldsRetained(ComposedProfiles next)
    {
        if (!HasUnsavedEditorKeys) return;
        var applications = next.Applications.ToDictionary(app => ProfileValidator.NormalizeAid(app.Id));
        foreach (var group in editorProductiveKeys.GroupBy(field => field.Aid))
        {
            if (group.All(field => string.IsNullOrWhiteSpace(field.Value))) continue;
            if (!applications.TryGetValue(group.Key, out var app) || app.KeyCount != group.Count() || app.KeyType != group.First().KeyType)
                throw new InvalidDataException("Bei diesem Wechsel würden ungesicherte Schlüssel entfallen. Bitte zuerst die Schlüssel im Vault sichern.");
        }
    }

    private void BindCurrentProfiles_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (editorProject is null || editorLibrary is null) throw new InvalidOperationException("Kein Projekt im Editor geöffnet.");
            RequireCurrentEditorProfiles();
            CaptureEditorControls();
            var before = ProfileBindingService.Evaluate(editorProject, editorLibrary).Where(status => !status.IsMatch).Select(ProfileBindingService.DescribeFailure).ToArray();
            if (before.Length > 0 && MessageBox.Show(this,
                "Die aktuell installierten Profilstände werden verbindlich in diesem Projekt hinterlegt:\n\n" + string.Join("\n", before) +
                "\n\nDies ist eine bewusste Projektmigration. Fortfahren?",
                "Profilstände übernehmen", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            RequireCurrentEditorProfiles();
            ProjectDraftFactory.Synchronize(editorProject, editorLibrary);
            ProfileBindingService.BindCurrent(editorProject, editorLibrary);
            SetEditorDirty(true);
            RefreshProfileBindingStatus();
            EditorValidation.Text = "Aktuelle Profilversionen und Inhaltsfingerabdrücke wurden verbindlich übernommen. Bitte Projekt speichern.";
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void RequireCurrentEditorProfiles()
    {
        if (editorProject is null || editorLibrary is null) throw new InvalidOperationException("Kein Projekt geöffnet.");
        try
        {
            var current = LoadProfileLibrary();
            foreach (var id in editorProject.Profiles.Customers.Prepend(editorProject.Profiles.Base))
                ProfileListRow.Create(editorLibrary.Get(id)).RequireCurrent(current);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException or JsonException)
        {
            EditorReloadProfilesButton.Visibility = Visibility.Visible;
            EditorProfileConflict.Text = "Die Profilbibliothek hat sich geändert oder ist nicht erreichbar. Bitte die Quelle prüfen und die Profile neu laden.";
            EditorProfileConflict.Visibility = Visibility.Visible;
            RefreshEditorWorkflow();
            throw;
        }
    }

    private void RefreshProfileBindingStatus()
    {
        if (editorProject is null || editorLibrary is null)
        {
            EditorProfileBindingStatus.Text = "Kein Projekt geladen.";
            EditorBindProfilesButton.IsEnabled = false;
            EditorBuildButton.IsEnabled = false;
            return;
        }
        var statuses = ProfileBindingService.Evaluate(editorProject, editorLibrary);
        var failures = statuses.Where(status => !status.IsMatch).ToArray();
        EditorProfileNotice.Background = failures.Length == 0 ? System.Windows.Media.Brushes.Transparent : System.Windows.Media.Brushes.LemonChiffon;
        EditorBindProfilesButton.Visibility = failures.Length > 0 || settings.ExpertMode ? Visibility.Visible : Visibility.Collapsed;
        if (failures.Length == 0)
        {
            EditorProfileBindingStatus.Text = settings.ExpertMode
                ? "Reproduzierbar gebunden: " + string.Join(" · ", statuses.Select(status => $"{status.ProfileId} {status.CurrentVersion} [{status.CurrentDigest[..12]}]"))
                : "Profile sind aktuell und eindeutig mit diesem Projekt verknüpft.";
            EditorProfileBindingStatus.Foreground = System.Windows.Media.Brushes.DarkGreen;
            EditorBindProfilesButton.IsEnabled = false;
        }
        else
        {
            EditorProfileBindingStatus.Text = settings.ExpertMode
                ? "Build gesperrt: " + string.Join(" · ", failures.Select(ProfileBindingService.DescribeFailure))
                : "Vor dem Erstellen prüfen und bestätigen · " + string.Join(" · ", failures.Select(status =>
                    $"{editorLibrary.Get(status.ProfileId).Profile.Name} ({status.ProfileId}) · " +
                    (status.State == ProfileBindingState.Missing ? $"neu gewählt, Version {status.CurrentVersion}"
                        : status.State == ProfileBindingState.VersionMismatch ? $"Version {status.BoundVersion} → {status.CurrentVersion}"
                        : $"Inhalt bei gleicher Version {status.CurrentVersion} geändert")));
            EditorProfileBindingStatus.Foreground = System.Windows.Media.Brushes.DarkRed;
            EditorBindProfilesButton.IsEnabled = true;
            EditorBuildButton.IsEnabled = false;
        }
        RefreshEditorWorkflow();
    }

    private void EditorControl_Changed(object sender, RoutedEventArgs e)
    {
        if (!suppressEditorChanges && editorProject is not null)
        {
            HighlightChangedControl(sender);
            CaptureEditorControls();
            SetEditorDirty(true);
        }
    }

    private void EditorInitialKeyControl_Changed(object sender, RoutedEventArgs e)
    {
        if (suppressEditorChanges || editorProject is null) return;
        HighlightChangedControl(sender);
        CaptureEditorControls();
        editorVaultPayload = ProjectKeyVault.UpdateFromProject(editorProject, editorVaultPayload);
        editorKeysModified = true;
        editorKeysPersisted = false;
        editorVaultVerified = false;
        SetEditorDirty(true);
    }

    private void RefreshInitialKeySets()
    {
        editorInitialKeySets.Clear();
        if (editorVaultPayload is not null)
        {
            ProjectKeyVault.Normalize(editorVaultPayload);
            foreach (var item in editorVaultPayload.InitialKeySets.OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase))
                editorInitialKeySets.Add(item);
        }
        EditorInitialKeySet.IsEnabled = editorInitialKeySets.Count > 0;
        EditorAddInitialKeySetButton.IsEnabled = editorVaultPayload is not null;
        EditorDeleteInitialKeySetButton.IsEnabled = editorInitialKeySets.Count > 1;
        EditorInitialKeySet.SelectedValue = editorProject?.Transport.KeySetId;
        if (EditorInitialKeySet.SelectedIndex < 0 && editorInitialKeySets.Count > 0) EditorInitialKeySet.SelectedIndex = 0;
    }

    private void EditorInitialKeySet_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (suppressEditorChanges || editorProject is null || editorVaultPayload is null || EditorInitialKeySet.SelectedValue is not string id) return;
        try
        {
            CaptureEditorControls();
            editorVaultPayload = ProjectKeyVault.UpdateFromProject(editorProject, editorVaultPayload);
            editorProject.Transport.KeySetId = id;
            editorProject = ProjectKeyVault.Apply(editorProject, editorVaultPayload);
            suppressEditorChanges = true;
            try
            {
                SetComboValue(EditorTransportPiccType, editorProject.Transport.PiccKey.Type);
                EditorTransportPiccKey.Text = editorProject.Transport.PiccKey.Value;
                PopulateDynamicEditorFields();
            }
            finally { suppressEditorChanges = false; }
            SetEditorDirty(true);
            SetStatus("Ausgangsschlüsselsatz gewählt: " + editorInitialKeySets.First(item => item.Id == id).Name);
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void AddInitialKeySet_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (editorProject is null || editorVaultPayload is null) throw new InvalidOperationException("Vault bitte zuerst entsperren.");
            CaptureEditorControls();
            editorVaultPayload = ProjectKeyVault.UpdateFromProject(editorProject, editorVaultPayload);
            var name = TextEntryPrompt.Show(this, "Ausgangsschlüsselsatz hinzufügen", "Eindeutiger Name, zum Beispiel Standort A oder Kartenbestand 2024", "Neuer Grundkeysatz");
            if (name is null) return;
            if (editorVaultPayload.InitialKeySets.Any(item => string.Equals(item.Name, name, StringComparison.CurrentCultureIgnoreCase)))
                throw new InvalidDataException("Ein Ausgangsschlüsselsatz mit diesem Namen existiert bereits.");
            var id = "keyset-" + Guid.NewGuid().ToString("N")[..12];
            editorProject.Transport.KeySetId = id;
            editorVaultPayload.InitialKeySets.Add(new InitialKeySet
            {
                Id = id,
                Name = name,
                PiccKey = new KeyReference { Type = editorProject.Transport.PiccKey.Type, Value = editorProject.Transport.PiccKey.Value },
                ApplicationKeys = editorProject.Transport.ApplicationKeys.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase)
            });
            editorVaultPayload.SelectedInitialKeySetId = id;
            editorKeysModified = true;
            editorKeysPersisted = false; editorVaultVerified = false;
            suppressEditorChanges = true; try { RefreshInitialKeySets(); } finally { suppressEditorChanges = false; }
            SetEditorDirty(true); RefreshEditorWorkflow();
            SetStatus("Ausgangsschlüsselsatz hinzugefügt; Vault-Änderungen noch speichern.");
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void DeleteInitialKeySet_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (editorProject is null || editorVaultPayload is null || EditorInitialKeySet.SelectedItem is not InitialKeySet selected) return;
            if (editorVaultPayload.InitialKeySets.Count <= 1) throw new InvalidOperationException("Mindestens ein Ausgangsschlüsselsatz muss erhalten bleiben.");
            if (MessageBox.Show(this, $"Ausgangsschlüsselsatz '{selected.Name}' aus dem verschlüsselten Vault löschen?", "Schlüsselsatz löschen", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            editorVaultPayload.InitialKeySets.RemoveAll(item => string.Equals(item.Id, selected.Id, StringComparison.OrdinalIgnoreCase));
            var replacement = editorVaultPayload.InitialKeySets[0];
            editorProject.Transport.KeySetId = replacement.Id;
            editorVaultPayload.SelectedInitialKeySetId = replacement.Id;
            editorProject = ProjectKeyVault.Apply(editorProject, editorVaultPayload);
            editorKeysModified = true;
            editorKeysPersisted = false; editorVaultVerified = false;
            suppressEditorChanges = true;
            try
            {
                SetComboValue(EditorTransportPiccType, editorProject.Transport.PiccKey.Type);
                EditorTransportPiccKey.Text = editorProject.Transport.PiccKey.Value;
                PopulateDynamicEditorFields(); RefreshInitialKeySets();
            }
            finally { suppressEditorChanges = false; }
            SetEditorDirty(true); RefreshEditorWorkflow();
            SetStatus("Ausgangsschlüsselsatz gelöscht; Vault-Änderungen noch speichern.");
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void EditorProductiveControl_Changed(object sender, RoutedEventArgs e)
    {
        if (!suppressEditorChanges && editorProject is not null)
        {
            HighlightChangedControl(sender);
            CaptureEditorControls();
            editorKeysModified = true;
            editorKeysPersisted = false;
            editorVaultVerified = false;
            SetEditorDirty(true);
        }
    }

    private void MarkEditorDirty()
    {
        if (!suppressEditorChanges && editorProject is not null)
        {
            CaptureEditorControls();
            SetEditorDirty(true);
        }
    }

    private void MarkEditorKeysChanged()
    {
        if (!suppressEditorChanges && editorProject is not null)
        {
            CaptureEditorControls();
            editorKeysModified = true;
            editorKeysPersisted = false;
            editorVaultVerified = false;
            SetEditorDirty(true);
        }
    }

    private void MarkEditorInitialKeysChanged()
    {
        if (suppressEditorChanges || editorProject is null) return;
        CaptureEditorControls();
        editorVaultPayload = ProjectKeyVault.UpdateFromProject(editorProject, editorVaultPayload);
        editorKeysModified = true;
        editorKeysPersisted = false;
        editorVaultVerified = false;
        SetEditorDirty(true);
    }

    private void SetEditorDirty(bool dirty)
    {
        editorDirty = dirty;
        if (editorProject is null) return;
        if (dirty && !suppressEditorChanges)
            EditorValidation.Text = "Entwurf geändert. Bitte die Änderungen speichern und erneut prüfen.";
        if (!dirty)
        {
            foreach (var field in editorValues.Concat(editorTransportKeys).Concat(editorProductiveKeys)) field.AcceptChanges();
            foreach (var control in new Control[] { EditorProjectName, EditorOutputDirectory, EditorTransportPiccType, EditorTransportPiccKey, EditorProductivePiccType, EditorProductivePiccKey })
            {
                control.ClearValue(Control.BackgroundProperty);
                control.ClearValue(Control.BorderBrushProperty);
                control.ClearValue(Control.BorderThicknessProperty);
            }
        }
        CurrentProject.Text = editorProject.Project.Name + (dirty ? " · geändert" : " · bearbeitbar");
        RefreshEditorWorkflow();
    }

    private static void HighlightChangedControl(object sender)
    {
        if (sender is not Control control) return;
        control.Background = System.Windows.Media.Brushes.LemonChiffon;
        control.BorderBrush = System.Windows.Media.Brushes.DarkGoldenrod;
        control.BorderThickness = new Thickness(2);
    }

    private void RefreshEditorWorkflow()
    {
        if (EditorWorkflowProfile is null) return;
        if (editorProject is null || editorLibrary is null)
        {
            ResetEditorKeyChoices();
            EditorWorkflowProfile.Text = "○ Profile";
            EditorWorkflowValues.Text = "○ Pflichtfelder";
            EditorWorkflowKeys.Text = "○ Schlüssel/Vault";
            EditorWorkflowSaved.Text = "○ Speicherung";
            EditorNextStep.Text = "Öffnen oder erstellen Sie zuerst ein Projekt.";
            EditorBuildButton.IsEnabled = false;
            EditorGenerateKeysButton.IsEnabled = false;
            EditorUnlockVaultButton.IsEnabled = false;
            EditorSaveVaultButton.IsEnabled = false;
            EditorManageVaultAccessButton.IsEnabled = false;
            EditorAuditVaultButton.IsEnabled = false;
            EditorGroupRecoveryButton.IsEnabled = false;
            EditorGroupRecoveryButton.Visibility = Visibility.Collapsed;
            EditorGroupProjectSetupPanel.Visibility = Visibility.Collapsed;
            EditorCreateGroupProjectButton.IsEnabled = false;
            EditorSaveVaultButton.Visibility = settings.ExpertMode ? Visibility.Visible : Visibility.Collapsed;
            HighlightEditorNextAction(null);
            return;
        }

        var catalogBinding = editorProject.Project.KeyLibrary;
        var vaultExists = !string.IsNullOrWhiteSpace(editorSourcePath) && File.Exists(ProjectKeyVault.GetPath(editorSourcePath));
        var sourceConflict = catalogBinding is not null && (editorVaultRevision.Exists || vaultExists);
        var locked = catalogBinding is null && vaultExists && editorVaultPayload is null;
        var definitionIssues = ProjectContractValidator.Validate(editorProject, editorLibrary, requireProductiveSecrets: false);
        var needsAddition = definitionIssues.Any(issue => issue.Code.StartsWith("EXTENSION_", StringComparison.Ordinal));
        var needsReload = EditorReloadProfilesButton.Visibility == Visibility.Visible;
        var bindings = ProfileBindingService.Evaluate(editorProject, editorLibrary);
        var profilesOk = !needsReload && bindings.All(item => item.IsMatch);
        EditorSaveButton.IsEnabled = !sourceConflict && !locked && !needsAddition && !needsReload &&
            !bindings.Any(item => item.State is ProfileBindingState.VersionMismatch or ProfileBindingState.DigestMismatch);
        ShowEditorKeyChoices(catalogBinding, vaultExists);
        if (needsAddition || needsReload) EditorChooseLibraryButton.IsEnabled = false;
        EditorTransportSettings.IsEnabled = EditorProductiveKeyDetails.IsEnabled = catalogBinding is null && !locked;
        EditorUnlockVaultButton.Visibility = catalogBinding is null && vaultExists ? Visibility.Visible : Visibility.Collapsed;
        EditorAuditVaultButton.Visibility = catalogBinding is null && (settings.ExpertMode || IsEditorGroupVault) ? Visibility.Visible : Visibility.Collapsed;
        if (catalogBinding is not null)
        {
            var definitionOk = definitionIssues.Count == 0;
            bool slotsMatch;
            try
            {
                var needed = ProjectKeyLibraryResolution.RequiredSlots(editorProject, editorLibrary);
                slotsMatch = needed.Count == catalogBinding.Bindings.Length &&
                    needed.Keys.ToHashSet(StringComparer.Ordinal)
                        .SetEquals(catalogBinding.Bindings.Select(item => item.Slot));
            }
            catch (InvalidDataException) { slotsMatch = false; }
            EditorWorkflowProfile.Text = needsAddition ? "! Zusatzprofil wählen" : profilesOk ? "✓ Profile" : "! Profilbindung prüfen";
            EditorWorkflowValues.Text = definitionOk ? "✓ Pflichtfelder" : "! Pflichtfelder prüfen";
            EditorWorkflowKeys.Text = sourceConflict ? "! Zwei Schlüsselquellen" :
                slotsMatch ? "✓ Bibliotheksreferenzen festgelegt" : "! Bibliothekszuordnung erneuern";
            EditorWorkflowSaved.Text = !editorDirty && !string.IsNullOrWhiteSpace(editorSourcePath)
                ? "✓ Gespeichert" : "! Noch nicht gespeichert";
            EditorNextStep.Text = sourceConflict ? "Zum Bibliotheksprojekt gehört kein eigener Vault. Prüfen Sie den Projektordner und öffnen Sie den richtigen Stand erneut."
                : needsReload ? "Laden Sie die Profile neu und prüfen Sie die Auswahl."
                : needsAddition ? "Wählen Sie ein Zusatzprofil mit neuer Anwendung."
                : !profilesOk ? "Prüfen und übernehmen Sie die aktuellen Profilstände."
                : !definitionOk ? definitionIssues.First().Message
                : !slotsMatch ? "Die benötigten Schlüsselplätze haben sich geändert. Prüfen Sie die Zuordnung erneut."
                : "Speichern und prüfen Sie das Projekt. SieEncode prüft dabei den Zugriff auf die genauen Versionen. Es wird keine Karte beschrieben.";
            EditorKeyGuidance.Text = sourceConflict ? "Zwei Schlüsselquellen am selben Projektpfad. Speichern und Prüfen sind gesperrt." :
                slotsMatch ? "Die Versionen sind im Projekt festgelegt." : "Die Schlüsselzuordnung ist unvollständig.";
            EditorVaultStatus.Text = sourceConflict ? "Beide Dateien bleiben unverändert." :
                $"{catalogBinding.Bindings.Length} Verweise auf Bibliotheksschlüssel. Kein separater Projekt-Vault.";
            EditorGenerateKeysButton.IsEnabled = false;
            EditorUnlockVaultButton.IsEnabled = false;
            EditorSaveVaultButton.IsEnabled = false;
            EditorSaveVaultButton.Visibility = Visibility.Collapsed;
            EditorManageVaultAccessButton.IsEnabled = false;
            EditorAuditVaultButton.IsEnabled = false;
            EditorGroupRecoveryButton.Visibility = Visibility.Collapsed;
            EditorGroupProjectSetupPanel.Visibility = Visibility.Collapsed;
            EditorCreateGroupProjectButton.IsEnabled = false;
            EditorBuildButton.IsEnabled = !sourceConflict && profilesOk && definitionOk && slotsMatch;
            var target = !profilesOk ? EditorBindProfilesButton : !definitionOk ? null :
                !slotsMatch ? EditorChooseLibraryButton : EditorBuildButton;
            HighlightEditorNextAction(sourceConflict || needsAddition || needsReload ? null : target);
            GuideEditorTo(sourceConflict ? EditorKeySection : !profilesOk || needsAddition
                ? EditorProfilesSection : !definitionOk ? InvalidProjectField() :
                !slotsMatch ? EditorKeySection : EditorSaveSection);
            return;
        }
        var valuesOk = definitionIssues.Count == 0;
        var fieldIssues = definitionIssues.Where(issue =>
            !issue.Code.StartsWith("TRANSPORT_", StringComparison.Ordinal) &&
            !issue.Code.StartsWith("PRODUCTIVE_", StringComparison.Ordinal)).ToArray();
        var keyIssues = ProjectContractValidator.Validate(editorProject, editorLibrary, requireProductiveSecrets: true)
            .Where(issue => issue.Code.StartsWith("PRODUCTIVE", StringComparison.Ordinal)).ToArray();
        var keysLoaded = !needsAddition && !locked && keyIssues.Length == 0;
        var validTransport = !definitionIssues.Any(issue => issue.Code.StartsWith("TRANSPORT_", StringComparison.Ordinal));
        var backupRequired = editorProject.Project.Build.Contains("Mastering", StringComparer.OrdinalIgnoreCase);
        var backupReady = !backupRequired || IsIndependentVaultBackupConfigured();
        var keysSafe = keysLoaded && editorKeysPersisted && editorVaultVerified && editorVaultVersion >= KeyVaultService.CurrentVersion && backupReady && !editorGroupRecovery;
        var saved = !string.IsNullOrWhiteSpace(editorSourcePath) && !editorDirty;
        var existingDefinition = !string.IsNullOrWhiteSpace(editorSourcePath);
        var newDraft = IsNewKeyDraft(vaultExists);
        var migrationNeedsSave = editorVaultRevision.Exists && (editorDirty || editorVaultPayload is not null && !editorKeysPersisted);
        var recipientVaultNeedsSave = editorVaultVersion >= KeyVaultService.CertificateVersion && !editorKeysPersisted && keysLoaded;

        // 1.0 creates a NEW group project from the current editable draft. This
        // option is not a migration step and cannot modify an existing group binding.
        var mayChooseGroup = profilesOk && valuesOk && keysLoaded && !editorGroupRecovery && !migrationNeedsSave;
        EditorGroupProjectSetupPanel.Visibility = !IsEditorGroupVault && keysLoaded ? Visibility.Visible : Visibility.Collapsed;
        EditorCreateGroupProjectButton.IsEnabled = !IsEditorGroupVault && mayChooseGroup;
        EditorGroupProjectSetupHint.Text = !profilesOk
            ? "Zuerst die Profilbindung prüfen und ausdrücklich übernehmen."
            : fieldIssues.Length > 0 || !valuesOk
                ? "Zuerst die Pflichtfelder vollständig und korrekt ausfüllen."
            : migrationNeedsSave ? "Speichern Sie zuerst Ihre Änderungen am bisherigen Projekt und seinen Schlüsseln."
            : "Für ein Team mit eigenen Projektschlüsseln eine Gruppe mit freigegebenem Recovery-Zugang wählen. Nach Bestätigung entsteht ein neues Projekt.";

        EditorGenerateKeysButton.IsEnabled = !needsAddition && !needsReload && !editorGroupRecovery && !locked;
        EditorManageVaultAccessButton.Visibility = keysLoaded && existingDefinition ? Visibility.Visible : Visibility.Collapsed;
        EditorUnlockVaultButton.IsEnabled = vaultExists;
        EditorGroupRecoveryButton.Visibility = IsEditorGroupVault ? Visibility.Visible : Visibility.Collapsed;
        EditorGroupRecoveryButton.IsEnabled = vaultExists && IsEditorGroupVault;
        EditorSaveVaultButton.IsEnabled = keysLoaded && validTransport && existingDefinition;
        // Editing loaded keys must lead back to a safe save, even in standard mode.
        EditorSaveVaultButton.Visibility = settings.ExpertMode || (recipientVaultNeedsSave && existingDefinition)
                ? Visibility.Visible : Visibility.Collapsed;
        EditorSaveVaultButton.Content = editorVaultVersion >= KeyVaultService.CertificateVersion
            ? "Vault-Änderungen sicher speichern"
            : "Einzelbenutzer-Vault speichern";
        EditorManageVaultAccessButton.IsEnabled = keysLoaded && validTransport && existingDefinition;
        EditorAuditVaultButton.IsEnabled = vaultExists;
        EditorAuditVaultButton.Content = IsEditorGroupVault ? editorGroupRecovery ? "Recovery-Zugang prüfen" : "Gruppen-Vault prüfen" : "Vault / Recovery prüfen";
        EditorManageVaultAccessButton.Content = IsEditorGroupVault ? "Gruppenempfänger abgleichen" : "Mehrbenutzerzugriff";

        EditorWorkflowProfile.Text = needsAddition ? "! Zusatzprofil wählen" : profilesOk ? "✓ Profile" : "! Profile prüfen";
        EditorWorkflowValues.Text = fieldIssues.Length == 0 ? "✓ Pflichtfelder" : "! Pflichtfelder";
        EditorWorkflowKeys.Text = keysSafe
            ? editorVaultVersion >= KeyVaultService.CertificateVersion ? "✓ Vault geprüft + gesichert" : "✓ Vault v2 geprüft + gesichert"
            : !validTransport && keysLoaded ? "! Grundschlüssel prüfen"
            : keysLoaded && editorVaultVersion == 1 ? "! Vault v1 aktualisieren" : keysLoaded ? "! Vault speichern"
            : vaultExists ? "! Vault entsperren" : newDraft ? "○ Quelle wählen" : "! Vault fehlt";
        EditorWorkflowSaved.Text = saved ? "✓ Gespeichert" : "! Noch nicht gespeichert";
        EditorNextStep.Text = needsReload ? "Laden Sie die Profile neu und prüfen Sie die Auswahl."
            : needsAddition ? "Wählen Sie ein Zusatzprofil mit neuer Anwendung."
            : !profilesOk ? "Nächster Schritt: geänderte Profilstände prüfen und bewusst übernehmen."
            : fieldIssues.Length > 0 ? "Nächster Schritt: " + string.Join(" ", fieldIssues.Take(3).Select(issue => issue.Message))
            : locked ? UnlockBeforeSaving
            : !keysLoaded && !newDraft ? "Zu dieser bestehenden Definition fehlt der Vault. Prüfen Sie den ursprünglichen Speicherort. Neue Schlüssel stellen frühere Schlüssel nicht wieder her."
            : !keysLoaded ? "Wählen Sie unter „Schlüssel“ die Bibliothek oder erzeugen Sie eigene Projektschlüssel."
            : !validTransport ? "Grundschlüssel prüfen. Unter „Grundkeys bearbeiten · Experteneinstellung“ die Ausgangsschlüssel kontrollieren. Die Zielschlüssel ersetzen sie nicht."
            : !valuesOk ? "Projektangaben prüfen. " + string.Join(" ", definitionIssues.Take(3).Select(issue => issue.Message))
            : editorVaultVersion == 1 ? "Nächster Schritt: alten Vault mit einer neuen starken Passphrase als Vault v2 speichern. Vorher bleibt der Neubau gesperrt."
            : editorGroupRecovery ? "Recovery-Sitzung: Änderungen bei Bedarf speichern. Vor einem Build über ‚Vault entsperren‘ mit normalem Gruppenzugang öffnen."
            : IsEditorGroupVault && !editorKeysPersisted && keysLoaded
                ? "Nächster Schritt: geänderte Gruppenschlüssel mit „Vault-Änderungen sicher speichern“ sichern und von SieEncode erneut prüfen lassen. Die Gruppenmitgliedschaft wird dadurch nicht geändert."
            : recipientVaultNeedsSave ? "Änderungen mit „Vault-Änderungen sicher speichern“ im vorhandenen Vault sichern."
            : !editorVaultVerified && !IsEditorGroupVault && !existingDefinition
            ? "Für eigene Schlüssel im Team „Gruppen-Vault für dieses Projekt einrichten“ wählen. Für einen persönlichen Vault zuerst „Zwischenspeichern“ wählen."
            : !editorVaultVerified && !vaultExists ? "Über „Mehrbenutzerzugriff“ den persönlichen Zugang wählen und die Schlüssel im Vault sichern."
            : !editorVaultVerified ? "Vault sicher speichern oder mit berechtigtem Zugang entsperren. SieEncode prüft das erneute Öffnen."
            : backupRequired && !backupReady ? "Nächster Schritt: Unter Einstellungen einen vom Projektordner unabhängigen Vault-Sicherungsort wählen. Mastering bleibt bis dahin gesperrt."
            : !editorKeysPersisted ? "Nächster Schritt: Mehrbenutzerzugriff einrichten und Recovery-Passphrase in KeePass ablegen."
            : editorVaultVersion >= KeyVaultService.CertificateVersion
                ? "Bereit: Sicher prüfen. Produktive RFiDGear-Dateien entstehen nur in einer lokalen, kurzlebigen Sitzung."
                : "Bereit im Einzelbenutzermodus. Für den gemeinsamen Einsatz bitte Mehrbenutzerzugriff einrichten.";
        EditorBuildButton.IsEnabled = profilesOk && valuesOk && keysSafe;

        // One visually emphasized *next* action, never several competing primaries.
        // Do not highlight key replacement for an existing project without its original vault:
        // that would suggest a destructive migration is the routine next step.
        Button? nextAction =
            !profilesOk ? (EditorBindProfilesButton.IsEnabled ? EditorBindProfilesButton : null) :
            fieldIssues.Length > 0 ? null :
            locked ? EditorUnlockVaultButton :
            !valuesOk ? null :
            !keysLoaded && newDraft ? EditorChooseLibraryButton :
            !keysLoaded ? null :
            editorGroupRecovery ? EditorUnlockVaultButton :
            recipientVaultNeedsSave ? EditorSaveVaultButton :
            !editorVaultVerified && vaultExists ? EditorUnlockVaultButton :
            !editorKeysPersisted && !existingDefinition ? EditorSaveButton :
            !editorKeysPersisted && existingDefinition ? EditorManageVaultAccessButton :
            keysSafe ? EditorBuildButton : null;
        HighlightEditorNextAction(needsAddition || needsReload ? null : nextAction);
        GuideEditorTo(!profilesOk || needsAddition
            ? EditorProfilesSection : fieldIssues.Length > 0 ? InvalidProjectField() :
            keysSafe || nextAction == EditorSaveButton ? EditorSaveSection : EditorKeySection);
    }

    private void HighlightEditorNextAction(Button? nextAction)
    {
        EditorHandoff.Visibility = nextAction == EditorCloseButton ? Visibility.Visible : Visibility.Collapsed;
        var normal = (Style)FindResource(typeof(Button));
        var primary = (Style)FindResource("PrimaryButton");
        var buttons = new[]
        {
            EditorBindProfilesButton, EditorChooseLibraryButton, EditorGenerateKeysButton, EditorUnlockVaultButton,
            EditorSaveVaultButton, EditorManageVaultAccessButton, EditorSaveButton, EditorBuildButton, EditorCloseButton
        };
        foreach (var button in buttons)
            button.Style = ReferenceEquals(button, nextAction) && button.IsEnabled &&
                button.Visibility == Visibility.Visible ? primary : normal;
    }

    private void CaptureEditorControls(bool includeProfiles = true)
    {
        if (editorProject is null) throw new InvalidOperationException("Kein Projekt im Editor geöffnet.");
        editorProject.Project.Name = EditorProjectName.Text.Trim();
        editorProject.Project.CardMode = EditorCardMode.SelectedValue as string ?? CardOperationMode.FullCard;
        editorProject.Project.OutputDirectory = EditorOutputDirectory.Text.Trim();
        editorProject.Project.Build = [];
        if (EditorBuildMastering.IsChecked == true) editorProject.Project.Build.Add("Mastering");
        if (EditorBuildCoding.IsChecked == true) editorProject.Project.Build.Add("Coding");
        if (includeProfiles)
        {
            editorProject.Profiles.Base = EditorBaseProfile.SelectedValue as string ?? "";
            editorProject.Profiles.Customers = EditorCustomerProfiles.SelectedItems.Cast<ProfileChoice>().Select(choice => choice.Id).ToList();
        }
        editorProject.Transport.PiccKey = new KeyReference { Type = GetComboValue(EditorTransportPiccType), Value = NormalizeHex(EditorTransportPiccKey.Text) };
        foreach (var field in editorTransportKeys) editorProject.Transport.ApplicationKeys[field.Id] = NormalizeHex(field.Value);
        editorProject.Productive.PiccKey = new KeyReference { Type = GetComboValue(EditorProductivePiccType), Value = NormalizeHex(EditorProductivePiccKey.Text) };
        editorProject.Productive.PiccKeySettings = GetPiccSettingsFlags();
        // Only the project inputs of the additional applications are visible in extension mode.
        // Keep the other project fields on the draft. Key values remain limited to the visible slots.
        foreach (var field in editorValues) editorProject.Values[field.Id] = field.Value.Trim();
        var keys = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in editorProductiveKeys.GroupBy(field => field.Aid, StringComparer.OrdinalIgnoreCase))
            keys[group.Key] = group.OrderBy(field => field.Index).Select(field => NormalizeHex(field.Value)).ToList();
        editorProject.Productive.ApplicationKeys = keys;
    }

    private void SaveProject_Click(object sender, RoutedEventArgs e)
    {
        try { SaveEditorProject(saveAs: false); }
        catch (Exception exception) { ShowError(exception); }
    }

    private void SaveProjectAs_Click(object sender, RoutedEventArgs e)
    {
        try { SaveEditorProject(saveAs: true); }
        catch (Exception exception) { ShowError(exception); }
    }

    private const string UnlockBeforeSaving =
        "Wählen Sie „Vault entsperren“. Dort liegen auch die bisherigen Transportschlüssel. Danach können Sie das Projekt speichern.";

    private bool SaveEditorProject(bool saveAs)
    {
        if (editorProject is null || editorLibrary is null) throw new InvalidOperationException("Kein Projekt im Editor geöffnet.");
        if (ProfileBindingService.Evaluate(editorProject, editorLibrary).Any(item =>
            item.State is ProfileBindingState.VersionMismatch or ProfileBindingState.DigestMismatch))
            throw new InvalidOperationException("Die geänderten Profilstände vor dem Speichern prüfen und ausdrücklich übernehmen.");
        if (saveAs && IsEditorGroupVault)
        {
            RequireCurrentEditorProfiles();
            return SaveEditorGroupCopy();
        }
        if (editorProject.Project.KeyLibrary is null && !string.IsNullOrWhiteSpace(editorSourcePath))
        {
            if (!saveAs) RequireCurrentEditorFiles();
            if (editorVaultRevision.Exists && editorVaultPayload is null)
                throw new InvalidOperationException(UnlockBeforeSaving);
        }
        CaptureEditorControls();
        ProjectDraftFactory.Synchronize(editorProject, editorLibrary);
        if (editorProject.Project.KeyLibrary is not null)
            ProjectKeyLibraryResolution.EnsureSafeStoredProject(editorProject);
        var issues = ProjectContractValidator.Validate(editorProject, editorLibrary, requireProductiveSecrets: false);
        if (issues.Count > 0 && issues.All(issue => issue.Code.StartsWith("TRANSPORT_", StringComparison.Ordinal)))
            throw new InvalidDataException("Die Ausgangsschlüssel der Karte fehlen oder sind ungültig. Bitte den zugehörigen Vault entsperren oder im Expertenmodus die Grundkeys prüfen. Neue Zielschlüssel ersetzen die Ausgangsschlüssel nicht.");
        if (issues.Count > 0) throw new InvalidDataException("Projektdefinition ist nicht speicherbar:\n" + string.Join("\n", issues.Select(issue => $"{issue.Code}: {issue.Message}")));

        var target = editorSourcePath;
        if (string.IsNullOrWhiteSpace(target) && !saveAs)
        {
            var safeName = MakeSafeFileName(editorProject.Project.Name);
            target = Path.Combine(projectsDirectory, safeName, safeName + ".project.json");
            if (File.Exists(target))
                throw new InvalidOperationException($"Ein Projekt mit dem Namen '{editorProject.Project.Name}' existiert bereits. Bitte einen eindeutigen Projektnamen vergeben; bestehende Projekte werden niemals still überschrieben.");
        }
        else if (saveAs)
        {
            var dialog = new SaveFileDialog
            {
                Title = "Projektdefinition speichern",
                Filter = "RFiDGear-Projektdefinition (*.project.json)|*.project.json",
                InitialDirectory = projectsDirectory,
                FileName = MakeSafeFileName(editorProject.Project.Name) + ".project.json",
                AddExtension = true,
                DefaultExt = ".project.json"
            };
            if (dialog.ShowDialog(this) != true) return false;
            target = Path.GetFullPath(dialog.FileName);
            var libraryRoot = Path.GetFullPath(projectsDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!target.StartsWith(libraryRoot, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Die Projektdefinition muss innerhalb des unter Einstellungen gewählten übergeordneten Projektordners gespeichert werden.");
        }

        WriteEditorDefinition(target, saveAs);
        return true;
    }

    private void WriteEditorDefinition(string target, bool saveAs)
    {
        if (editorProject is null) throw new InvalidOperationException("Kein Projekt im Editor geöffnet.");
        RequireCurrentEditorProfiles();
        var fullTarget = Path.GetFullPath(target);
        var sameTarget = string.Equals(fullTarget, editorSourcePath, StringComparison.OrdinalIgnoreCase);
        var vaultPath = ProjectKeyVault.GetPath(fullTarget);
        var expectedVault = sameTarget ? editorVaultRevision : FileRevision.Missing;
        if (editorProject.Project.KeyLibrary is not null)
        {
            RequireNoProjectVault(fullTarget);
            if (expectedVault.Exists)
                throw new InvalidOperationException("Am Projektpfad lag ein separater Vault. Bitte die Schlüsselquelle prüfen.");
        }
        else if (ConcurrentFileWriter.Capture(vaultPath) != expectedVault)
        {
            if (sameTarget) throw new ConcurrentFileChangeException(vaultPath);
            throw new InvalidOperationException("Am Ziel liegt bereits ein Projekt-Vault. Bitte einen eigenen Projektnamen wählen.");
        }
        var expectedRevision = sameTarget ? editorProjectRevision
            : saveAs ? ConcurrentFileWriter.Capture(fullTarget) : FileRevision.Missing;
        editorProjectRevision = ProjectJson.Save(fullTarget, ProjectJson.WithoutAllSecrets(editorProject), expectedRevision);
        if (!sameTarget && editorProject.Project.KeyLibrary is null)
        {
            // Save As writes only the definition, never the existing Vault or its verification.
            editorKeysModified |= editorKeysPersisted || editorVaultVerified;
            editorKeysPersisted = editorVaultVerified = false;
            editorVaultVersion = 0;
        }
        editorSourcePath = fullTarget;
        editorVaultRevision = expectedVault;
        EditorSourcePath.Text = editorSourcePath;
        SetEditorDirty(false);
        if (ConcurrentFileWriter.Capture(vaultPath) != expectedVault)
        {
            EditorValidation.Text = "Projektdefinition gespeichert. Der Vault hat sich gleichzeitig geändert. Bitte den Stand neu öffnen.";
            throw new ConcurrentFileChangeException(vaultPath);
        }
        EditorValidation.Text = editorProject.Project.KeyLibrary is not null
            ? "Projektdefinition mit exakten Bibliotheksreferenzen gespeichert. Keine Schlüsselwerte und kein zweiter Projekt-Vault."
            : "Projektdefinition gespeichert und validiert. Sie enthält keine Schlüsselwerte. Änderungen an Schlüsseln müssen separat im Vault gespeichert werden.";
        RefreshProjects(editorSourcePath);
        if (editorProject.Project.KeyLibrary is null && !editorVaultRevision.Exists && HasUnsavedEditorKeys)
            EditorVaultStatus.Text = "Projekt gespeichert. Die neuen Schlüssel sind noch ungesichert. Wählen Sie den Vault-Zugang.";
        SetStatus(HasUnsavedEditorKeys
            ? "Projektdatei gespeichert. Die Schlüsseländerungen müssen noch im Vault gesichert werden."
            : "Projektdatei gespeichert · " + editorSourcePath);
        RefreshEditorWorkflow();
    }

    private void GenerateProductiveKeys_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (editorProject is null) throw new InvalidOperationException("Kein Projekt im Editor geöffnet.");
            if (editorProject.Project.KeyLibrary is not null || editorGroupRecovery)
                throw new InvalidOperationException("Für diese Schlüsselquelle ist die Erzeugung eigener Schlüssel gesperrt.");
            if (editorVaultRevision.Exists && editorVaultPayload is null)
                throw new InvalidOperationException(UnlockBeforeSaving);
            var vaultExists = !string.IsNullOrWhiteSpace(editorSourcePath) && File.Exists(ProjectKeyVault.GetPath(editorSourcePath));
            if (IsNewKeyDraft(vaultExists) && HasUnsavedEditorKeys &&
                MessageBox.Show(this, "Die neuen Zielschlüssel ersetzen die ungesicherten Zielschlüssel dieses Entwurfs. Fortfahren?",
                    "Zielschlüssel ersetzen", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            if (!IsNewKeyDraft(vaultExists))
            {
                var warning = vaultExists
                    ? "Für dieses bestehende Projekt ist ein Vault vorhanden. Neue Schlüssel ersetzen die aktuell geladenen Werte; beim späteren Speichern würde der Vault überschrieben. Nur fortfahren, wenn bewusst eine neue Schlüsselidentität eingeführt werden soll."
                    : "Für dieses bestehende Projekt fehlt der ursprüngliche Vault. Vorhandene Builds und bereits kodierte Karten können alte, nur noch in den rfPrj-Artefakten vorhandene Schlüssel verwenden. Neue Schlüssel stellen diese alten Schlüssel nicht wieder her und erzeugen eine neue Schlüsselidentität.";
                if (MessageBox.Show(this, warning + "\n\nNeue Produktivschlüssel jetzt wirklich erzeugen?", "Neue Schlüssel für bestehendes Projekt", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                {
                    SetStatus("Schlüsselerzeugung abgebrochen. Bestehende Werte wurden nicht verändert.");
                    return;
                }
            }
            CaptureEditorControls();
            if (!CardOperationMode.IsExtension(editorProject))
            {
                editorProject.Productive.PiccKey.Value = KeyVaultService.GenerateKey(editorProject.Productive.PiccKey.Type);
                EditorProductivePiccKey.Text = editorProject.Productive.PiccKey.Value;
            }
            foreach (var field in editorProductiveKeys) field.Value = KeyVaultService.GenerateKey(field.KeyType);
            CaptureEditorControls();
            editorKeysModified = true;
            editorKeysPersisted = false;
            editorVaultVerified = false;
            EditorVaultStatus.Text = "Die neuen Zielschlüssel sind nur in dieser Sitzung vorhanden. Bitte im Vault sichern.";
            SetEditorDirty(true);
            SetStatus("Zielschlüssel erzeugt. Die bisherigen Transportschlüssel bleiben unverändert.");
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void UnlockVault_Click(object sender, RoutedEventArgs e) =>
        UnlockEditorVault(() => MessageBox.Show(this,
            "Beim Entsperren werden die noch ungesicherten Schlüsseländerungen durch den Vault-Inhalt ersetzt. Änderungen verwerfen?",
            "Vault erneut öffnen", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes);

    private void UnlockEditorVault(Func<bool> confirmOverwrite)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(editorSourcePath)) throw new InvalidOperationException("Projekt bitte zuerst speichern.");
            if (editorProject?.Project.KeyLibrary is not null)
                throw new InvalidOperationException("Bibliotheksgebundene Projekte dürfen keinen unabhängigen Projekt-Vault entsperren.");
            var path = ProjectKeyVault.GetPath(editorSourcePath);
            if (!File.Exists(path)) throw new FileNotFoundException("Kein Key-Vault für dieses Projekt gefunden.", path);
            RequireCurrentEditorFiles();
            if (HasUnsavedEditorKeys && !confirmOverwrite()) return;
            var document = JsonSerializer.Deserialize<KeyVaultDocument>(File.ReadAllText(path), ProjectJson.Options) ?? throw new InvalidDataException("Key-Vault ist leer.");
            ProjectKeyVaultPayload payload;
            var windowsIdentity = false;
            if (IsEditorGroupVault)
            {
                payload = LoadEditorGroupKeys(requestGroupRecovery);
                windowsIdentity = true;
            }
            else if (document.Version == KeyVaultService.CertificateVersion)
            {
                var identities = loadEditorVaultIdentities();
                try
                {
                    payload = ProjectKeyVault.LoadWithCertificates(path, identities.Select(identity => identity.Certificate));
                    windowsIdentity = true;
                }
                catch (CryptographicException)
                {
                    var recovery = PasswordPrompt.Show(this, "Vault wiederherstellen", "Keine passende Windows-Identität gefunden. Recovery-Passphrase aus KeePass eingeben.");
                    if (recovery is null) return;
                    payload = ProjectKeyVault.Load(path, recovery);
                }
                finally { foreach (var identity in identities) identity.Certificate.Dispose(); }
            }
            else
            {
                var passphrase = PasswordPrompt.Show(this, "Vault entsperren", "Passphrase für den portablen Projekt-Key-Vault eingeben.");
                if (passphrase is null) return;
                payload = ProjectKeyVault.Load(path, passphrase);
            }
            RequireCurrentEditorFiles();
            editorVaultPayload = payload;
            editorProject = ProjectKeyVault.Apply(editorProject!, payload);
            VerifyLoadedVaultPayload(payload);
            editorKeysModified = false;
            editorKeysPersisted = true;
            editorVaultVerified = true;
            editorVaultVersion = ReadVaultVersion(editorSourcePath);
            suppressEditorChanges = true;
            editorGroupRecovery = IsEditorGroupVault && requestGroupRecovery;
            try
            {
                SetComboValue(EditorTransportPiccType, editorProject.Transport.PiccKey.Type);
                EditorTransportPiccKey.Text = editorProject.Transport.PiccKey.Value;
                SetComboValue(EditorProductivePiccType, editorProject.Productive.PiccKey.Type);
                EditorProductivePiccKey.Text = editorProject.Productive.PiccKey.Value;
                EditorPiccKeySettings.Text = editorProject.Productive.PiccKeySettings;
                SetPiccSettingsFlags(editorProject.Productive.PiccKeySettings);
                PopulateDynamicEditorFields();
                RefreshInitialKeySets();
            }
            finally { suppressEditorChanges = false; }
            EditorVaultStatus.Text = IsEditorGroupVault ? (editorGroupRecovery ? "Recovery-Sitzung für Gruppen-Vault: " : "Gruppen-Vault mit normalem Zugang entsperrt: ") + path : editorVaultVersion == KeyVaultService.CertificateVersion
                ? (windowsIdentity ? "Mehrbenutzer-Vault automatisch mit der persönlichen Windows-Identität entsperrt: " : "Mehrbenutzer-Vault über Recovery-Zugang entsperrt: ") + path
                : editorVaultVersion >= KeyVaultService.CurrentVersion
                ? "Vault v2 für diese Sitzung entsperrt: " + path
                : "Alter Vault v1 entsperrt. Vor dem Neubau bitte mit einer neuen starken Passphrase als Vault v2 speichern.";
            RefreshEditorWorkflow();
            SetStatus("Produktivkeys für diese Sitzung entsperrt.");
        }
        catch (CryptographicException exception) when (IsEditorGroupVault)
        {
            // Only a diagnosis, never a workaround: a validly enrolled group
            // member, a matching project binding and the original ciphertext
            // must all agree before secrets can be loaded.
            const string guidance = "Gruppen-Vault nicht entsperrt. Bitte im eigenen Windows-Benutzer den persönlichen Zugang prüfen. Dann die Hauptverwaltung fragen, ob Person und Gerät zur richtigen Projektgruppe gehören und ob der aktuelle signierte Gruppenstand importiert wurde. Nach Gruppenänderungen den Vault durch eine berechtigte Person ausdrücklich abgleichen lassen. Es kann auch ein Integritäts-/Projektbindungsfehler vorliegen. Keinesfalls neue Kartenschlüssel oder einen Ersatz-Vault erzeugen.";
            editorVaultVerified = false;
            EditorVaultStatus.Text = guidance;
            EditorNextStep.Text = guidance;
            SetStatus("Gruppen-Vault-Zugang nicht bestätigt. Keine Schlüssel freigegeben.", true);
            ShowError(new InvalidOperationException(guidance + "\n\nTechnischer Hinweis: " + exception.Message, exception));
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void VerifyLoadedVaultPayload(ProjectKeyVaultPayload payload)
    {
        if (editorProject is null) throw new InvalidOperationException("Kein Projekt für den Vault-Nachweis geöffnet.");
        var expected = ProjectKeyVault.FromProject(editorProject);
        if (!string.Equals(KeySetIdentityService.Compute(expected), KeySetIdentityService.Compute(payload), StringComparison.Ordinal) ||
            !string.Equals(expected.PiccKeySettings, payload.PiccKeySettings, StringComparison.OrdinalIgnoreCase))
            throw new CryptographicException("Der wieder geöffnete Vault gehört nicht zum aktuell geladenen Schlüsselsatz.");
    }

    private ProjectKeyVaultPayload CreateVaultPayload()
    {
        if (editorProject is null) throw new InvalidOperationException("Kein Projekt im Editor geöffnet.");
        editorVaultPayload = ProjectKeyVault.UpdateFromProject(editorProject, editorVaultPayload);
        return editorVaultPayload;
    }

    private bool IsIndependentVaultBackupConfigured()
    {
        if (string.IsNullOrWhiteSpace(settings.VaultBackup.Directory)) return false;
        var backup = Path.GetFullPath(settings.VaultBackup.Directory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var projects = Path.GetFullPath(projectsDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return !backup.StartsWith(projects, StringComparison.OrdinalIgnoreCase) &&
               !projects.StartsWith(backup, StringComparison.OrdinalIgnoreCase);
    }

    private VaultBackupResult? CreateVerifiedVaultBackupIfConfigured(ProjectKeyVaultPayload? verifiedPayload = null)
    {
        if (string.IsNullOrWhiteSpace(settings.VaultBackup.Directory)) return null;
        if (!IsIndependentVaultBackupConfigured())
            throw new InvalidOperationException("Der Vault-Sicherungsort muss außerhalb der gesamten Projektbibliothek liegen.");
        if (editorProject is null || string.IsNullOrWhiteSpace(editorSourcePath) || (verifiedPayload is null && !editorVaultVerified))
            throw new InvalidOperationException("Vault-Sicherung ist erst nach erfolgreichem Wiederöffnen des aktuellen Vaults möglich.");
        var vaultPath = ProjectKeyVault.GetPath(editorSourcePath);
        if (ConcurrentFileWriter.Capture(vaultPath) != editorVaultRevision) throw new ConcurrentFileChangeException(vaultPath);
        var result = new VaultBackupService().Create(editorSourcePath, vaultPath, settings.VaultBackup.Directory, verifiedPayload ?? ProjectKeyVault.FromProject(editorProject));
        EditorVaultStatus.Text = $"Vault geprüft und unabhängig gesichert · Keyset-ID {result.KeySetIdentity[..12]} · {result.Directory}";
        return result;
    }

    private static bool IsVaultInputIssue(ValidationIssue issue) =>
        issue.Code.StartsWith("TRANSPORT_", StringComparison.Ordinal) ||
        issue.Code.StartsWith("PRODUCTIVE", StringComparison.Ordinal) ||
        issue.Code.StartsWith("PROJECT_", StringComparison.Ordinal);

    private void SaveVault_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (editorProject is null || editorLibrary is null) throw new InvalidOperationException("Kein Projekt im Editor geöffnet.");
            if (editorProject.Project.KeyLibrary is not null)
                throw new InvalidOperationException("Bei bibliotheksgebundenen Projekten gibt es keinen unabhängigen Projekt-Vault.");
            if (string.IsNullOrWhiteSpace(editorSourcePath) && !SaveEditorProject(saveAs: false)) return;
            CaptureEditorControls();
            var issues = ProjectContractValidator.Validate(editorProject, editorLibrary, requireProductiveSecrets: true)
                .Where(IsVaultInputIssue).ToArray();
            if (issues.Length > 0) throw new InvalidDataException("Produktivdaten sind nicht vollständig:\n" + string.Join("\n", issues.Select(issue => $"{issue.Code}: {issue.Message}")));
            RequireCurrentEditorFiles();
            var path = ProjectKeyVault.GetPath(editorSourcePath);
            if (IsEditorGroupVault)
            {
                SaveEditorGroupKeys();
            }
            else if (editorVaultVersion >= KeyVaultService.CertificateVersion)
            {
                var identities = loadEditorVaultIdentities();
                try
                {
                    var existing = JsonSerializer.Deserialize<KeyVaultDocument>(File.ReadAllText(path), ProjectJson.Options)
                        ?? throw new InvalidDataException("Key-Vault ist leer.");
                    var hasRecipientIdentity = identities.Any(identity => identity.Certificate.HasPrivateKey && existing.Recipients.Any(recipient =>
                        string.Equals(recipient.Id, CertificateVaultService.Fingerprint(identity.Certificate), StringComparison.OrdinalIgnoreCase)));
                    if (!hasRecipientIdentity)
                    {
                        // Recovery sessions can save through explicit reauthorization of the existing recipients.
                        ManageVaultAccess_Click(sender, e);
                        return;
                    }
                    editorVaultRevision = ProjectKeyVault.UpdateForExistingRecipients(path, CreateVaultPayload(), identities.Select(identity => identity.Certificate), editorVaultRevision);
                    VerifyLoadedVaultPayload(ProjectKeyVault.LoadWithCertificates(path, identities.Select(identity => identity.Certificate)));
                }
                finally { foreach (var identity in identities) identity.Certificate.Dispose(); }
            }
            else
            {
                var passphrase = PasswordPrompt.Show(this, "Keys verschlüsselt speichern", "Neue Passphrase für diesen portablen Projekt-Key-Vault festlegen.", confirm: true);
                if (passphrase is null) return;
                RequireCurrentEditorFiles();
                editorVaultRevision = ProjectKeyVault.Save(path, CreateVaultPayload(), passphrase, editorVaultRevision);
                VerifyLoadedVaultPayload(ProjectKeyVault.Load(path, passphrase));
            }
            editorKeysModified = false;
            editorKeysPersisted = true;
            editorVaultVerified = true;
            if (editorVaultVersion >= KeyVaultService.CertificateVersion)
                EditorVaultStatus.Text = IsEditorGroupVault && editorGroupRecovery ? "Gruppen-Vault über separaten Recovery-Zugang aktualisiert: " + path
                    : "Mehrbenutzer-Vault mit der persönlichen Windows-Identität aktualisiert; Empfänger und Recovery-Zugang blieben unverändert: " + path;
            else
            {
                editorVaultVersion = KeyVaultService.CurrentVersion;
                EditorVaultStatus.Text = "Keys im gehärteten Vault v2 gespeichert und für diese Sitzung geladen: " + path;
            }
            var backup = CreateVerifiedVaultBackupIfConfigured();
            RefreshProjects(editorSourcePath);
            RefreshEditorWorkflow();
            SetStatus(backup is null
                ? "Produktivkeys gespeichert und wieder geöffnet. Für Mastering noch unabhängigen Sicherungsort konfigurieren."
                : "Produktivkeys gespeichert, wieder geöffnet und unabhängig gesichert.");
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void ManageVaultAccess_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (editorProject?.Project.KeyLibrary is not null)
                throw new InvalidOperationException("Die Schlüsselzugriffsrechte des Bibliotheksprojekts werden in der zentralen Schlüsselverwaltung festgelegt, nicht im Projekt-Vault.");
            RequireCurrentEditorFiles();
            if (IsEditorGroupVault) { ReconcileEditorGroupVault(); return; }
            if (editorProject is null || editorLibrary is null || string.IsNullOrWhiteSpace(editorSourcePath)) throw new InvalidOperationException("Projekt bitte zuerst speichern und Schlüssel laden.");
            CaptureEditorControls();
            var issues = ProjectContractValidator.Validate(editorProject, editorLibrary, requireProductiveSecrets: true)
                .Where(IsVaultInputIssue).ToArray();
            if (issues.Length > 0) throw new InvalidDataException("Produktivdaten sind nicht vollständig:\n" + string.Join("\n", issues.Select(issue => $"{issue.Code}: {issue.Message}")));
            var path = ProjectKeyVault.GetPath(editorSourcePath);
            KeyVaultDocument? existing = null;
            if (File.Exists(path)) existing = JsonSerializer.Deserialize<KeyVaultDocument>(File.ReadAllText(path), ProjectJson.Options);
            // Clean-slate 1.0: no unpublished legacy team recipient template is
            // used to grant access. The operator explicitly chooses recipients
            // in this project's Vault dialog; existing recipients remain intact.
            var dialog = new VaultAccessWindow(this, existing, identityProvider: loadEditorVaultIdentities);
            if (dialog.ShowDialog() != true) return;
            var recipients = dialog.TakeRecipients();
            try
            {
                RequireCurrentEditorFiles();
                editorVaultRevision = ProjectKeyVault.SaveForRecipients(path, CreateVaultPayload(), dialog.RecoveryPassphrase, recipients, editorVaultRevision);
            }
            finally { foreach (var recipient in recipients) recipient.Certificate.Dispose(); }
            VerifyLoadedVaultPayload(ProjectKeyVault.Load(path, dialog.RecoveryPassphrase));
            editorKeysModified = false;
            editorKeysPersisted = true; editorVaultVerified = true; editorVaultVersion = KeyVaultService.CertificateVersion;
            var backup = CreateVerifiedVaultBackupIfConfigured();
            RefreshProjects(editorSourcePath);
            EditorVaultStatus.Text = $"Mehrbenutzer-Vault sicher gespeichert · {existing?.Recipients.Count ?? 0} bisherige / {recipients.Count} aktuelle Empfänger · tägliches Entsperren über Windows-Identität.";
            RefreshEditorWorkflow(); SetStatus(backup is null
                ? "Mehrbenutzerzugriff gespeichert und geprüft; unabhängiger Sicherungsort fehlt noch."
                : "Mehrbenutzerzugriff gespeichert, geprüft und unabhängig gesichert.");
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void AuditVault_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (editorProject?.Project.KeyLibrary is not null)
                throw new InvalidOperationException("Dieses Projekt besitzt keinen unabhängigen Vault. Die Bibliothek wird beim Zuordnen authentisiert geöffnet.");
            if (IsEditorGroupVault) { AuditEditorGroupVault(); return; }
            if (editorProject is null || editorLibrary is null || string.IsNullOrWhiteSpace(editorSourcePath))
                throw new InvalidOperationException("Gespeichertes Projekt bitte zuerst im Editor öffnen.");
            var path = ProjectKeyVault.GetPath(editorSourcePath);
            if (!File.Exists(path)) throw new FileNotFoundException("Kein Key-Vault für dieses Projekt gefunden.", path);
            var before = ConcurrentFileWriter.Capture(path);
            var passphrase = PasswordPrompt.Show(this, editorVaultVersion >= KeyVaultService.CertificateVersion ? "Recovery-Zugang prüfen" : "Vault prüfen",
                editorVaultVersion >= KeyVaultService.CertificateVersion
                    ? "Recovery-Passphrase aus KeePass eingeben. Der technische Test prüft Integrität und Projektvollständigkeit; Schlüsselwerte werden nicht angezeigt."
                    : "Vault-Passphrase eingeben. Es werden Integrität und Projektvollständigkeit geprüft; Schlüsselwerte werden nicht angezeigt.");
            if (passphrase is null) return;
            var audit = ProjectKeyVault.Audit(path, passphrase, editorProject, editorLibrary);
            if (ConcurrentFileWriter.Capture(path) != before) throw new ConcurrentFileChangeException(path);
            if (audit.Status != "OK") throw new InvalidDataException("Vault-Prüfung fehlgeschlagen:\n" + string.Join("\n", audit.Findings));
            var verifiedPayload = ProjectKeyVault.Load(path, passphrase);
            if (editorKeysPersisted)
            {
                VerifyLoadedVaultPayload(verifiedPayload);
                editorVaultVerified = true;
            }
            var backup = CreateVerifiedVaultBackupIfConfigured(verifiedPayload);
            EditorVaultStatus.Text = $"Vault geprüft: OK · Version {audit.Version} · {audit.ApplicationCount} Applications · {audit.KeyCount} Keys · {audit.Kdf} {audit.Iterations:N0} · Fingerprint {audit.FileFingerprint}";
            SetStatus(editorVaultVersion >= KeyVaultService.CertificateVersion
                ? "Recovery-Zugang erfolgreich geprüft; täglicher Zugriff bleibt an freigegebene Windows-Identitäten gebunden."
                : backup is null ? "Vault-Prüfung erfolgreich; unabhängiger Sicherungsort fehlt noch." : "Vault-Prüfung und unabhängige Sicherung erfolgreich; keine Schlüsselwerte ausgegeben.");
        }
        catch (Exception exception) { ShowError(exception); }
    }

    private void CheckBoundEditorProject(ProjectKeyLibrarySelection binding)
    {
        if (editorLibrary is null || editorProject?.Project.KeyLibrary != binding)
            throw new InvalidOperationException("Projekt oder Bibliothekszuordnung hat sich geändert.");
        RequireLibraryDraft();
        CaptureEditorControls();
        if (string.IsNullOrWhiteSpace(editorSourcePath) || editorDirty)
            if (!SaveEditorProject(saveAs: false)) return;
        RequireCurrentEditorProfiles();
        using var lease = CentralGroupPolicyWorkflow.Acquire(binding.LibraryId);
        var resolved = ResolveLibraryProject(editorSourcePath, editorLibrary, binding.LibraryId);
        if (resolved.Basis.SourceFile != editorProjectRevision)
            throw new ConcurrentFileChangeException(editorSourcePath);
        RequireNoProjectVault(editorSourcePath);
        var libraryShells = TaskShellLibrary.Load(Path.Combine(AppContext.BaseDirectory, "assets", "task-shells"));
        using var validationSession = new SecureOperationalSessionService().Materialize(
            resolved.Hydrated, editorLibrary, libraryShells, editorSourcePath, Version);
        RequireNoProjectVault(editorSourcePath);
        if (ConcurrentFileWriter.Capture(resolved.Basis.SourcePath) != resolved.Basis.SourceFile ||
            ConcurrentFileWriter.Capture(resolved.Basis.VaultPath) != resolved.Basis.Library.VaultFile ||
            ProjectLibraryTrust(binding.LibraryId).LoadOffline().Checkpoint != resolved.Basis.Library.Policy)
            throw new InvalidOperationException("Projekt oder Bibliothek während der Prüfung geändert.");
        EditorValidation.Text = $"SICHERER BIBLIOTHEKSBUILD OK · {validationSession.Build.Preflight.Projects.Count} temporäre RFiDGear-Projekte · " + resolved.SyncStatus;
        SetStatus("Bibliotheksprojekt sicher geprüft. Kein permanenter Build und kein separater Projekt-Vault. Keine Kartenaktion ausgeführt.");
        FinishEditorCheck();
    }

    private void FinishEditorCheck()
    {
        RefreshProjects(editorSourcePath);
        EditorNextStep.Text = !EditingSelectedProject
            ? "Projekt geprüft. Vor dem Einsatz den eingestellten Projektordner und die Auswahl prüfen."
            : selectedProject!.CanOpenStation
                ? "Projekt geprüft. „Projekt schließen“ wählen, dann in der Projektbibliothek „Zur Kodierstation“. Dort den Projektnamen prüfen."
                : "Projekt geprüft. „Projekt schließen“ führt zur Bibliothek. Für die Kodierstation wird der Umfang „Kodierung“ benötigt.";
        GuideEditorTo(EditorSaveSection);
        EditorGoToStep.Content = "Zum Prüfergebnis";
        HighlightEditorNextAction(EditorCloseButton);
        PageEditor.UpdateLayout();
        EditorSaveSection.BringIntoView();
    }

    private void BuildProject_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (editorProject is null || editorLibrary is null) throw new InvalidOperationException("Kein Projekt im Editor geöffnet.");
            if (editorProject.Project.KeyLibrary is { } binding)
            {
                CheckBoundEditorProject(binding);
                return;
            }
            CaptureEditorControls();
            if (string.IsNullOrWhiteSpace(editorSourcePath) || editorDirty)
                if (!SaveEditorProject(saveAs: false)) return;
            RequireCurrentEditorProfiles();
            CaptureEditorControls();
            RequireCurrentEditorFiles();
            if (!editorVaultVerified) throw new InvalidOperationException("Build gesperrt: Der aktuelle Vault wurde in dieser Sitzung noch nicht erfolgreich wieder geöffnet.");
            if (IsEditorGroupVault) VerifyEditorGroupBuildAccess();
            if (editorProject.Project.Build.Contains("Mastering", StringComparer.OrdinalIgnoreCase) && !IsIndependentVaultBackupConfigured())
                throw new InvalidOperationException("Mastering-Build gesperrt: Unter Einstellungen muss ein vom Projektordner unabhängiger Vault-Sicherungsort gewählt werden.");
            var recoveryBackup = CreateVerifiedVaultBackupIfConfigured();
            if (editorProject.Project.Build.Contains("Mastering", StringComparer.OrdinalIgnoreCase) && recoveryBackup is null)
                throw new InvalidOperationException("Mastering-Build gesperrt: Die unabhängige Vault-Sicherung konnte nicht erstellt werden.");
            var shells = TaskShellLibrary.Load(Path.Combine(AppContext.BaseDirectory, "assets", "task-shells"));
            if (editorVaultVersion >= KeyVaultService.CertificateVersion)
            {
                using var validationSession = new SecureOperationalSessionService().Materialize(
                    editorProject, editorLibrary, shells, editorSourcePath, Version);
                EditorValidation.Text = $"SICHERER BUILD OK · {validationSession.Build.Preflight.Projects.Count} RFiDGear-Projekte · nur lokal und temporär geprüft";
                SetEditorDirty(false);
                var legacyDirectory = ProjectPaths.ResolveBuiltProject(editorProject, projectsDirectory);
                var legacyProjects = Directory.Exists(legacyDirectory)
                    ? Directory.EnumerateFiles(legacyDirectory, "*.rfPrj", SearchOption.TopDirectoryOnly).ToArray()
                    : [];
                if (legacyProjects.Length > 0 && MessageBox.Show(this,
                    $"Der sichere Sitzungsbuild wurde vollständig geprüft. Im gemeinsamen Projektordner liegen aber noch {legacyProjects.Length} ältere rfPrj-Datei(en), die produktive Schlüssel im Klartext enthalten können.\n\nDiese Altdateien jetzt dauerhaft löschen?",
                    "Unsicheren Altbuild entfernen", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                    foreach (var legacyProject in legacyProjects) File.Delete(legacyProject);
                FinishEditorCheck();
                SetStatus("Projekt geprüft. Laufdateien entstehen beim Öffnen der Kodierstation nur für die lokale Sitzung.");
                return;
            }
            var result = new ProjectBuildService().Build(editorProject, editorLibrary, shells, editorSourcePath, projectsDirectory, Version);
            EditorValidation.Text = $"BUILD OK · {result.Preflight.Projects.Count} RFiDGear-Projekte · Abschlussprüfung ohne Befund · {result.ProjectDirectory}";
            SetEditorDirty(false);
            FinishEditorCheck();
            SetStatus("Projekt erfolgreich gebaut und geprüft: " + result.ProjectDirectory);
        }
        catch (Exception exception)
        {
            RefreshEditorWorkflow();
            EditorValidation.Text = "Projektprüfung fehlgeschlagen. Den gemeldeten Fehler beheben und erneut prüfen.";
            ShowError(exception);
        }
    }

    private void CloseProject_Click(object sender, RoutedEventArgs e)
    {
        if (!CanReplaceEditor()) return;
        ClearEditor();
        Navigate("Projects");
        SetStatus("Editor geschlossen. Die Sitzungsschlüssel des Editors wurden entfernt.");
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (operationStartInProgress)
        {
            SetStatus("RFiDGear wird gestartet. Vor dem Schließen den Start abwarten.", true);
            e.Cancel = true;
            return;
        }
        var runSafety = CurrentRunSafety();
        if (!runSafety.IsSafe)
        {
            MessageBox.Show(this, runSafety.Reason, "RFiDGear-Vorgang noch aktiv", MessageBoxButton.OK, MessageBoxImage.Warning);
            e.Cancel = true;
            return;
        }
        if (!CanCloseWorkplace() || !CanReplaceEditor()) { e.Cancel = true; return; }
        if (preparedSession is not null)
        {
            try
            {
                sessionService.InvalidatePreparedPayloads(preparedSession,
                    "Builder wurde geschlossen; vorbereitete Kartendaten sind nicht mehr freigegeben.");
            }
            catch (Exception exception)
            {
                MessageBox.Show(this, "Die vorbereiteten Kartendaten konnten nicht sicher gesperrt werden. Der Builder bleibt geöffnet.\n\n" + exception.Message,
                    "Kodiersitzung nicht geschlossen", MessageBoxButton.OK, MessageBoxImage.Error);
                e.Cancel = true;
                return;
            }
        }
        operationTimer.Stop();
        preparedSession?.Dispose();
        preparedSession = null;
        secureOperationalSession?.Dispose();
        secureOperationalSession = null;
        projectSecretServer?.Dispose();
        projectSecretServer = null;
        toolSecretServer?.Dispose();
        toolSecretServer = null;
        if (editorProject is not null) ClearEditor();
    }

    private RFiDGearRunSafetyAssessment CurrentRunSafety()
        => RFiDGearRunSafety.Assess(operationSession, operationFinalized, codingLaunch, processProbe);

    private void RequireNoRunningRFiDGear(string action)
    {
        var safety = CurrentRunSafety();
        if (!safety.IsSafe) throw new InvalidOperationException(action + " " + safety.Reason);
    }

    private bool CanReplaceEditor()
    {
        if (!editorDirty && !HasUnsavedEditorKeys) return true;
        var message = HasUnsavedEditorKeys
            ? "Die Schlüsseländerungen sind noch nicht im Vault gesichert. Auch eine gespeicherte Projektdatei enthält diese Werte nicht. Änderungen verwerfen?"
            : "Ungespeicherte Änderungen am Projekt verwerfen?";
        return MessageBox.Show(this, message, "Projekt schließen", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
    }

    private void ClearEditor()
    {
        suppressEditorChanges = true;
        try
        {
            editorKeysModified = false;
            EditorTransportPiccKey.Text = "";
            EditorProductivePiccKey.Text = "";
            foreach (var field in editorProductiveKeys) field.Value = "";
            editorValues.Clear(); editorTransportKeys.Clear(); editorProductiveKeys.Clear(); editorInitialKeySets.Clear();
            editorProject = null; editorLibrary = null; editorSourcePath = ""; editorDirty = false; editorKeysPersisted = false; editorVaultVerified = false;
            editorVaultPayload = null;
            editorProjectRevision = FileRevision.Missing; editorVaultRevision = FileRevision.Missing; editorVaultVersion = 0;
            EditorProjectName.Text = ""; EditorOutputDirectory.Text = ""; EditorSourcePath.Text = "Noch kein Projekt geöffnet";
            EditorCardMode.ItemsSource = null; EditorCardModeGuidance.Text = "Neue Karte vollständig aufbauen.";
            EditorVaultStatus.Text = "Kein Vault geladen."; EditorValidation.Text = "Noch kein Projekt geladen.";
            EditorProfileBindingStatus.Text = "Kein Projekt geladen."; EditorBindProfilesButton.IsEnabled = false;
            EditorVariantPreview.Text = "";
            EditorProfileConflict.Visibility = EditorReloadProfilesButton.Visibility = Visibility.Collapsed;
            EditorBaseProfile.ItemsSource = EditorCustomerProfiles.ItemsSource = null;
            EditorAdditionalLabel.Text = "Zusatzprofile (optional)";
            EditorSaveButton.IsEnabled = false; EditorBuildButton.IsEnabled = false;
            CurrentProject.Text = "Kein Projekt ausgewählt";
            RefreshEditorWorkflow();
        }
        finally { suppressEditorChanges = false; }
    }

    private static string NormalizeHex(string? value)
        => new((value ?? "").Where(character => !char.IsWhiteSpace(character) && character != '-').Select(char.ToUpperInvariant).ToArray());

    private static string MakeSafeFileName(string value)
    {
        var result = string.Concat(value.Select(character => Path.GetInvalidFileNameChars().Contains(character) ? '_' : character)).Trim();
        return string.IsNullOrWhiteSpace(result) ? "Projekt" : result;
    }

    private string CreateUniqueProjectName()
    {
        const string baseName = "Neues Projekt";
        var names = projects.Select(project => project.Name).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        if (!names.Contains(baseName)) return baseName;
        for (var number = 2; ; number++)
        {
            var candidate = $"{baseName} {number}";
            if (!names.Contains(candidate)) return candidate;
        }
    }

    private static string GetComboValue(ComboBox combo)
        => combo.SelectedItem is ComboBoxItem item ? item.Content?.ToString() ?? "" : combo.SelectedValue?.ToString() ?? "";

    private static void SetComboValue(ComboBox combo, string value)
    {
        foreach (var item in combo.Items.OfType<ComboBoxItem>())
            if (string.Equals(item.Content?.ToString(), value, StringComparison.OrdinalIgnoreCase)) { combo.SelectedItem = item; return; }
        combo.SelectedIndex = combo.Items.Count > 0 ? 0 : -1;
    }
}

public sealed record ProfileChoice(string Id, string Display);

public class EditorTextField : INotifyPropertyChanged
{
    private readonly Action changed;
    private string acceptedValue;
    private string value;
    public EditorTextField(string id, string label, string value, string hint, Action changed, int maxLength = 0)
    { Id = id; Label = label; this.value = acceptedValue = value; Hint = hint; this.changed = changed; MaxLength = maxLength; }
    public string Id { get; }
    public string Label { get; }
    public string Hint { get; }
    public int MaxLength { get; }
    public bool IsModified => !string.Equals(value, acceptedValue, StringComparison.Ordinal);
    public string LengthFeedback => MaxLength > 0 ? $"{value.Length} / {MaxLength} Zeichen" : $"{value.Length} Zeichen";
    public string Value { get => value; set { if (this.value == value) return; this.value = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsModified)); OnPropertyChanged(nameof(LengthFeedback)); changed(); } }
    public void AcceptChanges() { acceptedValue = value; OnPropertyChanged(nameof(IsModified)); }
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class EditorKeyField : EditorTextField
{
    public EditorKeyField(string aid, int index, string keyType, string label, string value, Action changed, string hint = "")
        : base(aid + "|" + index, label, value, hint, changed)
    { Aid = aid; Index = index; KeyType = keyType; }
    public string Aid { get; }
    public int Index { get; }
    public string KeyType { get; }
}

internal static class PasswordPrompt
{
    public static string? Show(Window owner, string title, string prompt, bool confirm = false)
    {
        var (dialog, password) = Create(owner, title, prompt, confirm);
        return dialog.ShowDialog() == true ? password.Password : null;
    }

    internal static (Window Dialog, PasswordBox Password) Create(Window owner, string title, string prompt, bool confirm)
    {
        var password = new PasswordBox { MinWidth = 390, Margin = new Thickness(0, 4, 0, 8) };
        var confirmation = new PasswordBox { MinWidth = 390, Margin = new Thickness(0, 4, 0, 8), Visibility = confirm ? Visibility.Visible : Visibility.Collapsed };
        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 90, Margin = new Thickness(4) };
        var cancel = new Button { Content = "Abbrechen", IsCancel = true, MinWidth = 90, Margin = new Thickness(4) };
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok); buttons.Children.Add(cancel);
        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock { Text = prompt, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        panel.Children.Add(password);
        if (confirm)
        {
            panel.Children.Add(new TextBlock { Text = "Passphrase wiederholen" });
            panel.Children.Add(confirmation);
        }
        panel.Children.Add(new TextBlock { Text = confirm ? $"Mindestens {KeyVaultService.MinimumNewPassphraseLength} Zeichen. Empfohlen: zufällig in KeePass erzeugen. Die Passphrase wird nicht gespeichert und kann nicht wiederhergestellt werden." : "Die Passphrase wird nicht gespeichert und kann nicht wiederhergestellt werden.", Foreground = System.Windows.Media.Brushes.DimGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8) });
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = System.Windows.Media.Brushes.Firebrick };
        panel.Children.Add(error);
        panel.Children.Add(buttons);
        var dialog = new Window { Owner = owner, Title = title, Width = 480, MaxHeight = 600, Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.CanResizeWithGrip };
        cancel.Click += (_, _) => dialog.DialogResult = false;
        ok.Click += (_, _) =>
        {
            error.Text = "";
            if (string.IsNullOrWhiteSpace(password.Password)) { error.Text = "Bitte eine Passphrase eingeben."; return; }
            if (confirm && password.Password != confirmation.Password) { error.Text = "Die Passphrasen stimmen nicht überein."; return; }
            if (confirm)
            {
                try { KeyVaultService.ValidateNewPassphrase(password.Password); }
                catch (ArgumentException exception) { error.Text = exception.Message; return; }
            }
            dialog.DialogResult = true;
        };
        MainWindow.InitializeAutomationContract(dialog, "PasswordPrompt");
        return (dialog, password);
    }
}
