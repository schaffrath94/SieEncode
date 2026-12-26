using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.Runtime;

namespace RFiDGear.Builder.App;

public partial class MainWindow
{
    // A folder or EXE typed into the form is not a station configuration.
    private sealed record WorkplacePaths(string Projects, string Profiles, string Backup, string Runtime);

    private WorkplacePaths? savedWorkplace;
    private bool fillingWorkplace;
    private bool workplaceBusy;
    private bool readerSetupBusy;
    private bool profileFolderMissing;
    private bool backupFolderMissing;
    private string? workplaceError;
    private bool WorkplaceChanged => savedWorkplace is { } saved && WorkplaceInputs() != saved;
    private bool RuntimeChanged => savedWorkplace is { } saved && RFiDGearExecutableText.Text.Trim() != saved.Runtime;

    private WorkplacePaths WorkplaceInputs() => new(ProjectsDirectoryText.Text.Trim(), ProfilesDirectoryText.Text.Trim(),
        VaultBackupDirectoryText.Text.Trim(), RFiDGearExecutableText.Text.Trim());

    private void InitializeWorkplaceFolders()
    {
        // A disconnected share must not force another root or prevent repairing the saved paths.
        foreach (var path in new[] { projectsDirectory, profileStore.UserDirectory, profileStore.BaseDirectory, settings.VaultBackup.Directory })
        {
            try { Directory.CreateDirectory(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        CheckWorkplaceFolders();
    }

    private void CheckWorkplaceFolders()
    {
        profileFolderMissing = !Directory.Exists(profileStore.BaseDirectory) || !Directory.Exists(profileStore.UserDirectory);
        backupFolderMissing = !Directory.Exists(settings.VaultBackup.Directory);
        WorkplaceFolderProblem.Text = (profileFolderMissing, backupFolderMissing) switch
        {
            (true, true) => "Profil- und Sicherungsordner nicht erreichbar. Verbindung oder Pfade prüfen.",
            (true, false) => "Profilordner nicht erreichbar. Verbindung oder Profilpfad prüfen.",
            (false, true) => "Sicherungsordner nicht erreichbar. Vor dem Mastering den Speicherort prüfen.",
            _ => ""
        };
        WorkplaceFolderProblem.Visibility = ShowWhen(profileFolderMissing || backupFolderMissing);
        if (backupFolderMissing) WorkplaceBackup.IsExpanded = true;
    }

    private void InitializeWorkplace()
    {
        PageSettings.SelectionChanged += (_, e) =>
        {
            if (e.OriginalSource == PageSettings && currentPage == "Settings")
            {
                RefreshPageHeader();
                RefreshWorkplaceActions();
            }
        };
        foreach (var field in new[] { ProjectsDirectoryText, ProfilesDirectoryText, VaultBackupDirectoryText, RFiDGearExecutableText })
            field.TextChanged += (_, _) =>
            {
                if (fillingWorkplace || savedWorkplace is null) return;
                workplaceError = null;
                if (field == RFiDGearExecutableText)
                    PresentRuntime(RuntimeChanged ? null : rfidgearCapabilities, RuntimeChanged);
                RefreshWorkplaceActions();
            };
    }

    private void DisplaySavedWorkplace()
    {
        savedWorkplace = new(projectsDirectory, settingsStore.ProfilesDirectoryPath(settings),
            settings.VaultBackup.Directory, settings.RFiDGear.ExecutablePath);
        RestoreWorkplaceFields();
    }

    private void RestoreWorkplaceFields()
    {
        if (savedWorkplace is null) return;
        fillingWorkplace = true;
        try
        {
            ProjectsDirectoryText.Text = savedWorkplace.Projects;
            ProfilesDirectoryText.Text = savedWorkplace.Profiles;
            VaultBackupDirectoryText.Text = savedWorkplace.Backup;
            RFiDGearExecutableText.Text = savedWorkplace.Runtime;
            workplaceError = null;
        }
        finally { fillingWorkplace = false; }
        PresentRuntime(rfidgearCapabilities, false);
        RefreshWorkplaceActions();
    }

    private void RevertWorkplace_Click(object sender, RoutedEventArgs e)
    {
        RestoreWorkplaceFields();
        SetStatus("Eingaben zurückgesetzt. Die gespeicherten Ordner und die aktive Programmdatei bleiben unverändert.");
    }

    private void RefreshWorkplaceActions()
    {
        var changed = WorkplaceChanged;
        WorkplaceSaveButton.IsEnabled = changed && !workplaceBusy;
        WorkplaceRevertButton.IsEnabled = changed;
        WorkplaceProfileHint.Text = profileRows.Any(row => row.IsBase)
            ? "Für Teams die gemeinsamen Ordner auswählen."
            : "Für neue Projekte den Ordner mit den Grundprofilen wählen.";
        WorkplaceReloadButton.IsEnabled = !workplaceBusy && savedWorkplace?.Projects == ProjectsDirectoryText.Text.Trim()
            && savedWorkplace?.Profiles == ProfilesDirectoryText.Text.Trim();
        WorkplaceTab.Tag = changed ? "Pending" : null;
        OpenRFiDGearSettingsButton.IsEnabled = !readerSetupBusy && !RuntimeChanged && rfidgearCapabilities is not null;
        WorkplaceReaderCheckButton.IsEnabled = !readerSetupBusy && !RuntimeChanged && !string.IsNullOrEmpty(savedWorkplace?.Runtime);
        WorkplaceReaderSteps.Visibility = ShowWhen(!string.IsNullOrEmpty(savedWorkplace?.Runtime));
        WorkplaceChangeState.Foreground = workplaceError is not null ? Brushes.Firebrick :
            changed || workplaceBusy ? Brushes.SaddleBrown : (Brush)FindResource("MutedTextBrush");
        WorkplaceChangeState.Text = workplaceError ??
            (workplaceBusy ? (changed ? "Ungespeichert. " : "") + "Ordner und Programm erst nach Abschluss des Stationsvorgangs ändern." :
             RuntimeChanged ? "Programmdatei geändert. Erst nach dem Speichern aktiv." :
             changed ? "Ungespeicherte Eingaben. Die bisherigen Ordner gelten weiter." :
             "Gespeichert für dieses Windows-Konto.");
        NavSettingsButton.ToolTip = changed ? "Ungespeicherte Eingaben unter „Ordner und Leser“." :
            "Öffnet „" + (PageSettings.SelectedItem as TabItem)?.Header + "“";
    }

    private bool CanCloseWorkplace()
    {
        if (!WorkplaceChanged) return true;
        if (MessageBox.Show(this, "Ungespeicherte Eingaben unter „Ordner und Leser“ verwerfen?",
            "Einstellungen schließen", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
            return true;
        Navigate("Settings", settingsTab: WorkplaceTab);
        return false;
    }

    private void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        if (workplaceBusy || !WorkplaceChanged) return;
        var written = false;
        try
        {
            var fields = WorkplaceInputs();
            var candidate = new BuilderSettings
            {
                ExpertMode = ExpertModeToggle.IsChecked == true,
                Projects = new ProjectsSettings { Directory = fields.Projects },
                Profiles = new ProfilesSettings { Directory = fields.Profiles },
                VaultBackup = new VaultBackupSettings { Directory = fields.Backup },
                RFiDGear = new RFiDGearSettings { ExecutablePath = fields.Runtime }
            };
            // Check the actual profile subdirectories before committing the new root.
            var nextProfiles = CreateProfileStore(candidate);
            var nextProjects = ProjectPaths.ResolveLibrary(candidate.Projects.Directory, AppContext.BaseDirectory);
            Directory.CreateDirectory(nextProfiles.UserDirectory);
            Directory.CreateDirectory(nextProfiles.BaseDirectory);
            if (fields.Profiles != savedWorkplace?.Profiles) _ = nextProfiles.Load();
            settingsStore.Save(candidate);
            written = true;
            settings = candidate;
            projectsDirectory = nextProjects;
            profileStore = nextProfiles;
            CheckWorkplaceFolders();
            DisplaySavedWorkplace();
            UpdateRFiDGearVersion();
            RefreshProjects();
            LoadProfiles();
            UpdateVaultSetupStatus();
            SetStatus("Ordner und Leser für dieses Windows-Konto gespeichert.");
        }
        catch (Exception exception)
        {
            workplaceError = written ? "Gespeichert. Aktualisierung fehlgeschlagen." :
                exception is FileNotFoundException && RuntimeChanged ? "Nicht gespeichert. Die RFiDGear-Programmdatei prüfen." :
                "Nicht gespeichert. Ordner und Zugriffsrechte prüfen.";
            RefreshWorkplaceActions();
            SetStatus(workplaceError + " " + exception.Message, true);
        }
    }

    private void PreviewRuntime(string path)
    {
        RFiDGearExecutableText.Text = path;
        var report = new RFiDGearCapabilityInspector().Inspect(path);
        PresentRuntime(report, RuntimeChanged);
    }

    private void PresentRuntime(RFiDGearCapabilityReport? report, bool preview)
    {
        var prefix = preview ? "Vorschau · " : "";
        if (report is null)
        {
            RFiDGearVersionText.Text = preview ? "Geänderte Programmdatei noch nicht aktiviert." : "";
            RFiDGearEvidenceText.Text = "";
            RFiDGearCapabilitiesGrid.ItemsSource = null;
            return;
        }
        var available = report.Capabilities.Count(c => c.State == RFiDGearCapabilityState.Available);
        RFiDGearVersionText.Text = prefix + (report.Version.Version is { } version ? $"Version {version}" : "Version unbekannt") +
            $" · {available} von {report.Capabilities.Count} Funktionen nachgewiesen";
        RFiDGearEvidenceText.Text = string.Join(" · ", report.InspectedFiles.Select(Path.GetFileName)) +
            (string.IsNullOrWhiteSpace(report.Error) ? "" : " · Fehler beim Prüfen der Programmdatei: " + report.Error);
        RFiDGearCapabilitiesGrid.ItemsSource = report.Capabilities.Select(capability => new CapabilityRow(
            capability.Name,
            capability.State switch { RFiDGearCapabilityState.Available => "Verfügbar", RFiDGearCapabilityState.Unavailable => "Nicht vorhanden", _ => "Unbekannt" },
            capability.Evidence)).ToArray();
    }

    private void UpdateRFiDGearVersion()
    {
        var path = settings.RFiDGear.ExecutablePath;
        rfidgearCapabilities = null;
        stationReader = null;
        try
        {
            if (File.Exists(path) && string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase))
            {
                rfidgearCapabilities = new RFiDGearCapabilityInspector().Inspect(path);
                stationReader = RFiDGearSettingsInspection.Inspect();
            }
        }
        finally { PresentActiveReader(); }
    }

    private void PresentActiveReader()
    {
        PresentRuntime(rfidgearCapabilities, false);
        var usable = rfidgearCapabilities?.Has(RFiDGearCapabilityId.CustomProjectFile) == true;
        if (!usable) WorkplaceRuntime.IsExpanded = true;
        RFiDGearReaderText.Text = stationReader switch
        {
            null => "Zuerst RFiDGear auswählen und speichern. Danach können Sie den Leser einrichten.",
            { IsConfigured: true } reader => $"Gespeichert · {reader.Provider}" +
                (string.IsNullOrWhiteSpace(reader.Port) ? "" : $" · Port {reader.Port}") + " · Verbindung und Karte ungeprüft",
            _ => "Leserkonfiguration fehlt oder ist nicht lesbar. " + stationReader.Error
        };
        HomeRFiDGearState.Text = rfidgearCapabilities is null ? "Für Kartenaktionen zuerst RFiDGear einrichten." :
            !usable ? "RFiDGear prüfen. Der Projektstart ist nicht nachgewiesen." :
            stationReader is { IsConfigured: true } readerInfo ?
                $"Leser · {readerInfo.Provider} eingestellt. Verbindung und Karte ungeprüft." :
                "Leser noch nicht eingerichtet. Die Projektbearbeitung ist auch ohne Leser möglich.";
        RefreshOperationButtons();
        UpdatePilotOverview();
    }
}
