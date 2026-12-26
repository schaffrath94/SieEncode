using System.Windows;
using System.Windows.Controls;

namespace RFiDGear.Builder.App;

public partial class ProfileVariantWindow : Window
{
    private readonly ProfileListRow[] variants;

    internal ProfileVariantWindow(ProfileListRow[] variants)
    {
        this.variants = variants;
        InitializeComponent();
        MainWindow.InitializeAutomationContract(this, "Window.ProfileVariant");
        Width = Math.Min(Width, SystemParameters.WorkArea.Width - 32);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height - 32);
        Filter();
    }

    internal ProfileListRow? SelectedVariant { get; private set; }

    private void Search_Changed(object sender, TextChangedEventArgs e) => Filter();

    private void Filter()
    {
        var selection = VariantGrid.SelectedItem as ProfileListRow;
        var rows = variants.Where(row => row.Matches(VariantSearch.Text)).ToArray();
        VariantGrid.ItemsSource = rows;
        VariantGrid.SelectedItem = rows.FirstOrDefault(row => row == selection);
        VariantCount.Text = $"{rows.Length} von {variants.Length}";
        UpdatePreview();
    }

    private void Selection_Changed(object sender, SelectionChangedEventArgs e) => UpdatePreview();

    private void UpdatePreview()
    {
        var selected = VariantGrid.SelectedItem as ProfileListRow;
        VariantStart.IsEnabled = selected is not null;
        VariantHeading.Text = selected?.Identity ?? (VariantGrid.Items.Count == 0
            ? "Keine Treffer. Verkürzen Sie den Suchbegriff oder leeren Sie die Suche."
            : "Wählen Sie eine Zeile, um die Eingaben zu prüfen.");
        VariantInputs.Text = selected?.Requirements ?? "";
        VariantStructure.Text = selected?.Structure ?? "";
        VariantPreview.ScrollToTop();
    }

    private void Start_Click(object sender, RoutedEventArgs e)
    {
        if (VariantGrid.SelectedItem is not ProfileListRow { IsBase: true } row) return;
        SelectedVariant = row;
        DialogResult = true;
    }
}
