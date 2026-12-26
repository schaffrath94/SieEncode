using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.App;

/// <summary>The independent check applies to exactly the address and pin on screen.</summary>
internal sealed class KeyLibraryConnectionFields : StackPanel
{
    private readonly TextBox origin = new() { Name = "LibraryHttpsOrigin", MinWidth = 310 };
    private readonly TextBox pin = new()
    {
        Name = "LibraryServerPin", CharacterCasing = CharacterCasing.Upper,
        FontFamily = new FontFamily("Consolas"), TextWrapping = TextWrapping.Wrap, MinWidth = 310
    };
    private readonly CheckBox confirmed = new()
    {
        Name = "LibraryConnectionConfirmed", Content = "HTTPS-Adresse und Serverzertifikat unabhängig bestätigt."
    };

    internal KeyLibraryConnectionFields(KeyLibrarySyncEndpoint? current = null)
    {
        Children.Add(new Label { Target = origin, Content = "HTTPS-Adresse der Zentrale" });
        Children.Add(origin);
        Children.Add(new Label { Target = pin, Content = "SHA-256-Fingerabdruck des Serverzertifikats" });
        Children.Add(pin);
        Children.Add(confirmed);
        origin.Text = current?.HttpsOrigin ?? "";
        pin.Text = current?.ServerCertificateSha256 ?? "";
        origin.TextChanged += (_, _) => confirmed.IsChecked = false;
        pin.TextChanged += (_, _) => confirmed.IsChecked = false;
    }

    internal KeyLibrarySyncEndpoint? Read(Guid libraryId, bool optional)
    {
        if (optional && string.IsNullOrWhiteSpace(origin.Text) && string.IsNullOrWhiteSpace(pin.Text))
            return null;
        if (confirmed.IsChecked != true)
            throw new InvalidDataException("HTTPS-Adresse und Serverzertifikat unabhängig bestätigen.");
        return KeyLibrarySyncEndpointStore.Validate(new(libraryId, origin.Text.Trim(),
            string.Concat(pin.Text.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant()));
    }

    internal static KeyLibrarySyncEndpoint? Prompt(Window owner, Guid libraryId, string group,
        KeyLibrarySyncEndpoint? current)
    {
        var dialog = new Window
        {
            Owner = owner, Title = "Zentralverbindung", Width = 650,
            MaxHeight = SystemParameters.WorkArea.Height, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var body = new StackPanel { Margin = new Thickness(20) };
        var fields = new KeyLibraryConnectionFields(current);
        var error = new TextBlock { Name = "ConnectionError", Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap };
        var save = new Button { Content = "Bestätigte Zentralverbindung speichern" };
        var cancel = new Button { Content = "Abbrechen", IsCancel = true };
        body.Children.Add(new TextBlock { Text = group, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(new TextBlock
        {
            Text = "Die Verbindung gilt für alle Gruppen dieser Bibliothek in Ihrem Windows-Profil. " +
                "Vergleichen Sie beide Angaben über einen zweiten vertrauenswürdigen Weg mit der Hauptverwaltung. " +
                "Verwenden Sie den Fingerabdruck des Serverzertifikats, nicht den der Gruppenverwaltung.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8)
        });
        body.Children.Add(fields);
        body.Children.Add(error);
        body.Children.Add(new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, save } });
        dialog.Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        KeyLibrarySyncEndpoint? proposed = null;
        save.Click += (_, _) =>
        {
            try
            {
                proposed = fields.Read(libraryId, optional: false);
                if (proposed is null || MessageBox.Show(dialog,
                    $"Diese Verbindung für die Bibliothek {libraryId:D} speichern?\n\n{proposed.HttpsOrigin}\n{proposed.ServerCertificateSha256}\n\nSind beide Angaben unabhängig bestätigt?",
                    dialog.Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
                    return;
                dialog.DialogResult = true;
            }
            catch (InvalidDataException ex) { error.Text = ex.Message; }
        };
        MainWindow.InitializeAutomationContract(dialog, "LibraryConnection");
        return dialog.ShowDialog() == true ? proposed : null;
    }
}
