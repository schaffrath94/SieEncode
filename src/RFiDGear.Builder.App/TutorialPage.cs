using System.Windows;

namespace RFiDGear.Builder.App;

public partial class MainWindow
{
    private void Tutorial_Click(object sender, RoutedEventArgs e)
    {
        var start = currentPage == "Settings" && PageSettings.SelectedItem is FrameworkElement tab ? tab.Name : currentPage;
        var tutorial = new TutorialWindow(OpenTutorialArea, start) { Owner = this };
        tutorial.ShowDialog();
    }

    private void OpenTutorialArea(string page)
    {
        if (page == nameof(WorkplaceTab)) OpenWorkplace_Click(this, new RoutedEventArgs());
        else if (page == nameof(PersonalAccessTab)) Navigate("Settings", settingsTab: PersonalAccessTab);
        else if ((page == "Editor" && editorProject is null) || (page == "Profiles" && !settings.ExpertMode))
            Navigate("Projects");
        else Navigate(page);
    }
}
