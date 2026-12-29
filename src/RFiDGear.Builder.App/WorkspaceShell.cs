using System.Windows;
using System.Windows.Controls;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.App;

public partial class MainWindow
{
    // Optional local visual evidence, only invoked by the explicit UI smoke-test path.
    private void CaptureWorkspaceReview()
    {
        var directory = Environment.GetEnvironmentVariable("SIEENCODE_UI_REVIEW_DIRECTORY");
        if (string.IsNullOrWhiteSpace(directory)) return;
        System.IO.Directory.CreateDirectory(directory);
        var originalMode = settings.ExpertMode;
        var originalPage = currentPage;
        var originalAnalysisTab = AnalysisTabs.SelectedIndex;
        var originalFile = AnalysisFilesGrid.SelectedIndex;
        try
        {
            foreach (var expert in new[] { false, true })
            {
                settings.ExpertMode = expert;
                ApplyOperatingMode();
                foreach (var page in new[] { "Station", "Projects", "TestStation", "Analysis", "AnalysisFiles", "AnalysisRecipe" })
                {
                    Navigate(page is "AnalysisFiles" or "AnalysisRecipe" ? "Analysis" : page, false);
                    if (page == "Analysis") AnalysisTabs.SelectedIndex = 0;
                    if (page is "AnalysisFiles" or "AnalysisRecipe")
                    {
                        AnalysisTabs.SelectedIndex = 1;
                        AnalysisFilesGrid.SelectedIndex = 0;
                        AnalysisFilesGrid.UpdateLayout();
                        ((ScrollViewer)AnalysisFilesGrid.Template.FindName("DG_ScrollViewer", AnalysisFilesGrid)).ScrollToTop();
                    }
                    UpdateLayout();
                    Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    UpdateLayout();
                    if (page == "AnalysisRecipe")
                    {
                        var scroll = (ScrollViewer)AnalysisFilesGrid.Template.FindName("DG_ScrollViewer", AnalysisFilesGrid);
                        var row = (DataGridRow)AnalysisFilesGrid.ItemContainerGenerator.ContainerFromIndex(0);
                        scroll.ScrollToVerticalOffset(Math.Max(0, row.ActualHeight - scroll.ViewportHeight));
                        Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                        UpdateLayout();
                    }
                    SaveWorkspaceReview(directory, $"{page}-{(expert ? "expert" : "normal")}.png");
                }
            }
        }
        finally
        {
            AnalysisTabs.SelectedIndex = originalAnalysisTab;
            AnalysisFilesGrid.SelectedIndex = originalFile;
            settings.ExpertMode = originalMode;
            ApplyOperatingMode();
            Navigate(originalPage, false);
        }
    }

    private void SaveWorkspaceReview(string directory, string fileName)
    {
        var surface = (FrameworkElement)Content;
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
            (int)Math.Ceiling(surface.ActualWidth), (int)Math.Ceiling(surface.ActualHeight),
            96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(surface);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var stream = System.IO.File.Create(System.IO.Path.Combine(directory, fileName));
        encoder.Save(stream);
    }

    private static string WorkspaceTitle(string workspace) => workspace switch
    {
        "Projects" => "Projekte",
        "Station" => "Karten kodieren",
        "TestStation" => "Karten untersuchen",
        "Settings" => "Einstellungen", "Help" => "Werkzeuge und Hilfe",
        _ => "Übersicht"
    };

    private static string PageLabel(string page) => page switch
    {
        "Projects" => "Bibliothek", "Editor" => "Projekt bearbeiten", "Profiles" => "Profile und Historie",
        "Analysis" => "Struktur und Taskplan", "Diff" => "Projekt-/Profilvergleich",
        "TestStation" => "Transponderanalyse", "Acceptance" => "Prüfung und Abnahme",
        _ => WorkspaceTitle(page)
    };

    private TabItem? SettingsSection(string? name) =>
        PageSettings.Items.OfType<TabItem>().FirstOrDefault(tab => tab.Name == name);

    private void RefreshPageHeader()
    {
        var workspace = WorkspaceNavigation.WorkspaceFor(currentPage);
        PageTitle.Text = WorkspaceTitle(workspace);
        var detail = currentPage switch
        {
            "Settings" => (PageSettings.SelectedItem as TabItem)?.Header?.ToString(),
            "Home" => "Projekte und Karten",
            _ => PageLabel(currentPage)
        };
        Breadcrumb.Text = detail;
        Breadcrumb.Visibility = ShowWhen(!string.IsNullOrEmpty(detail) && detail != PageTitle.Text);
        CurrentProject.Visibility = ShowWhen(currentPage is "Projects" or "Editor" or "Station" or "Acceptance" or "Analysis");
        CurrentProject.Text = currentPage switch
        {
            "Editor" when editorProject is not null => EditorProjectName.Text + (editorDirty || HasUnsavedEditorKeys ? " · geändert" : " · bearbeitbar"),
            "Editor" => "Kein Projekt geöffnet",
            "Station" => stationProject?.Name ?? "Kein Projekt geladen",
            _ => selectedProject is null ? "Kein Projekt ausgewählt" : selectedProject.Name + " · " + selectedProject.Kind
        };
        BackButton.IsEnabled = navigation.CanGoBack;
        BackButton.ToolTip = navigation.BackTarget is { } target
            ? "Zurück zu „" + (SettingsSection(target.Section)?.Header ?? PageLabel(target.Page)) + "“"
            : "Kein vorheriger Bereich";
    }

    private void Workspace_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string workspace }) Navigate(navigation.LastPageFor(workspace));
    }

    private void RefreshWorkspaceNavigation()
    {
        var workspace = WorkspaceNavigation.WorkspaceFor(currentPage);
        ProjectWorkspaceTabs.Visibility = workspace == "Projects" ? Visibility.Visible : Visibility.Collapsed;
        InspectWorkspaceTabs.Visibility = workspace == "TestStation" ? Visibility.Visible : Visibility.Collapsed;
        // In the normal analysis view the only visible tab repeats the page title.
        WorkspaceNavigationBar.Visibility = ShowWhen(workspace == "Projects" ||
            workspace == "TestStation" && (currentPage != "TestStation" || settings.ExpertMode || !SeparateStation));
        foreach (var button in new[] { NavHomeButton, NavProjectsButton, NavStationButton, NavTestStationButton, NavHelpButton, NavSettingsButton })
            button.Style = (Style)FindResource((string)button.Tag == workspace ? "NavButtonActive" : "NavButton");

        foreach (var button in new[] { NavProfilesButton, WorkspaceAnalysisButton, WorkspaceDiffButton, WorkspaceAcceptanceButton })
            button.Visibility = settings.ExpertMode || (string)button.Tag == currentPage ? Visibility.Visible : Visibility.Collapsed;
        foreach (var button in ProjectWorkspaceTabs.Children.OfType<Button>().Concat(InspectWorkspaceTabs.Children.OfType<Button>()))
        {
            var active = (string)button.Tag == currentPage;
            button.FontWeight = active ? FontWeights.Bold : FontWeights.Normal;
            button.Style = (Style)FindResource(active ? "PrimaryButton" : "CompactButton");
        }
        WorkspaceModeHint.Visibility = ShowWhen(!settings.ExpertMode && IsExpertPage(currentPage));
        WorkspaceModeHint.Text = "Diese Fachansicht bleibt geöffnet. Weitere Funktionen finden Sie über „Standardansicht“.";
        NavProjectsButton.ToolTip = "Öffnet „" + PageLabel(navigation.LastPageFor("Projects")) + "“";
        NavTestStationButton.ToolTip = "Öffnet „" + PageLabel(navigation.LastPageFor("TestStation")) + "“";
        RefreshPageHeader();
    }

    private void VerifyWorkspaceStateContract(List<string> checks)
    {
        var originalMode = settings.ExpertMode;
        var originalSuppression = suppressOperatingModeChange;
        var originalName = EditorProjectName.Text;
        var originalPage = currentPage;
        try
        {
            suppressOperatingModeChange = true;
            EditorProjectName.Text = "Ungespeicherter Navigationstest";
            Navigate("Editor");
            Navigate("Station");
            Workspace_Click(NavProjectsButton, new RoutedEventArgs());
            if (currentPage != "Editor" || EditorProjectName.Text != "Ungespeicherter Navigationstest")
                throw new InvalidOperationException("Arbeitsbereichwechsel verliert Editorzustand.");
            Navigate("Profiles");
            settings.ExpertMode = false;
            ApplyOperatingMode();
            if (currentPage != "Profiles" || NavProfilesButton.Visibility != Visibility.Visible || !navigation.CanGoBack)
                throw new InvalidOperationException("Normalmodus entfernt die geöffnete Fachansicht oder Historie.");
            Back_Click(BackButton, new RoutedEventArgs());
            if (currentPage != "Editor" || EditorProjectName.Text != "Ungespeicherter Navigationstest")
                throw new InvalidOperationException("Zurücknavigation verliert Editorzustand.");
            checks.Add("Arbeitsbereiche: letzte Unterseite, ungespeicherter Editor und Zurückhistorie bleiben bei Bereichs-/Moduswechsel erhalten.");
        }
        finally
        {
            EditorProjectName.Text = originalName;
            settings.ExpertMode = originalMode;
            ApplyOperatingMode();
            Navigate(originalPage, false);
            suppressOperatingModeChange = originalSuppression;
        }
    }
}
