using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.App;

internal sealed class GroupEnrollmentWindow : Window
{
    private readonly GroupEnrollmentPackage package;
    private readonly string localPath;
    private readonly KeyLibraryConnectionFields connection = new();
    private readonly TextBox fingerprint = new() { Name = "AdministratorFingerprint", FontFamily = new FontFamily("Consolas"),
        TextWrapping = TextWrapping.Wrap, MaxHeight = 86, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly CheckBox confirmed = new() { Name = "ConfirmAuthority", Content = new TextBlock {
        Text = "Bibliotheks-ID und Verwaltungsschlüssel unabhängig mit dem Verantwortlichen abgeglichen.",
        TextWrapping = TextWrapping.Wrap } };
    private readonly TextBlock error = new() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap };

    public GroupEnrollmentWindow(Window owner, GroupEnrollmentPackage candidate, string localTrustDirectory)
    {
        // Keep a private validated snapshot. File changes after opening cannot replace the confirmed key.
        package = GroupEnrollmentPackages.Read(GroupEnrollmentPackages.Write(candidate));
        var verified = GroupEnrollmentPackages.Validate(package);
        localPath = Path.Combine(Path.GetFullPath(localTrustDirectory), package.LibraryId.ToString("N") + ".trust.bin");
        Owner = owner; Title = "Offline-Gruppenverwaltung registrieren"; Width = 740; MinWidth = 510;
        MaxHeight = Math.Min(710, SystemParameters.WorkArea.Height);
        SizeToContent = SizeToContent.Height; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = (Brush)FindResource("PageBrush");
        var root = new DockPanel { Margin = new Thickness(20) };
        var body = new StackPanel();
        body.Children.Add(new TextBlock { Text = "Ersten Gruppenstand bestätigen", FontSize = 21, FontWeight = FontWeights.SemiBold });
        body.Children.Add(Note("Lassen Sie sich Bibliotheks-ID und Fingerabdruck über einen zweiten Weg bestätigen, zum Beispiel telefonisch. Die Signatur der Datei allein belegt die Zugehörigkeit zu Ihrem Team nicht."));
        body.Children.Add(new TextBlock { Text = "1 · Bibliotheks-ID vergleichen", FontWeight = FontWeights.SemiBold });
        body.Children.Add(Note($"{package.LibraryId:D}   ·   Stand {verified.Policy.Revision}   ·   Gruppen: {verified.Policy.Groups.Length}"));
        body.Children.Add(new TextBlock { Text = "2 · Fingerabdruck der Hauptverwaltung einfügen", FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(fingerprint);
        var hint = Note("");
        body.Children.Add(hint);
        body.Children.Add(confirmed);
        body.Children.Add(Note("Gilt für dieses Windows-Konto. Die Registrierung ersetzt keinen vorhandenen Stand. Ob Ihr Gerät zu den Gruppen gehört, sehen Sie anschließend unter „Mein Zugang“. Der Projektzugriff wird separat geprüft."));
        var central = new StackPanel();
        central.Children.Add(Note("Optional. Wenn die bestätigten Angaben fehlen, lassen Sie beide Felder leer. Sie können die Verbindung später in der Schlüsselbibliothek einrichten."));
        central.Children.Add(connection);
        body.Children.Add(new Expander { Header = "Zentrale Schlüsselbibliothek · einmalige Verbindung",
            Content = central, IsExpanded = false });
        var bottom = new StackPanel();
        DockPanel.SetDock(bottom, Dock.Bottom);
        bottom.Children.Add(new ScrollViewer { Content = error, MaxHeight = 90, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var footer = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Abbrechen", IsCancel = true };
        var save = new Button { Content = "Verwaltung registrieren" };
        save.SetResourceReference(StyleProperty, "PrimaryButton");
        void CheckInput()
        {
            var value = Normalize(fingerprint.Text);
            var complete = value.Length == 64 && value.All(char.IsAsciiHexDigit);
            hint.Text = confirmed.IsChecked == true ? "Abgleich bestätigt. Sie können die Verwaltung registrieren." :
                complete ? "Format vollständig. Bitte den unabhängigen Abgleich bestätigen." :
                "Erwartet werden 64 Hex-Zeichen (SHA-256). Leerzeichen sind erlaubt.";
            confirmed.IsEnabled = complete;
            save.IsEnabled = complete && confirmed.IsChecked == true;
        }
        fingerprint.TextChanged += (_, _) => { confirmed.IsChecked = false; error.Text = ""; CheckInput(); };
        confirmed.Checked += (_, _) => CheckInput();
        confirmed.Unchecked += (_, _) => CheckInput();
        CheckInput();
        save.Click += (_, _) =>
        {
            try
            {
                var endpoint = connection.Read(package.LibraryId, optional: true);
                using var lease = CentralGroupPolicyWorkflow.Acquire(package.LibraryId);
                CentralGroupPolicyWorkflow.RequireNoPending(package.LibraryId);
                Register(fingerprint.Text, confirmed.IsChecked == true);
                if (endpoint is not null)
                {
                    try
                    {
                        new KeyLibrarySyncEndpointStore(KeyLibrarySyncEndpointStore.DefaultPath(package.LibraryId),
                            package.LibraryId, new WindowsGroupTrustProtection(package.LibraryId, syncState: true)).Save(endpoint);
                    }
                    catch (Exception exception)
                    {
                        MessageBox.Show(this, "Die öffentliche Registrierung ist gespeichert. Zentralverbindung konnte nicht gespeichert werden: " +
                            exception.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                }
                DialogResult = true;
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or CryptographicException or ArgumentException or UnauthorizedAccessException or InvalidOperationException)
            { confirmed.IsChecked = false; error.Text = exception.Message; }
        };
        footer.Children.Add(cancel); footer.Children.Add(save);
        bottom.Children.Add(footer); root.Children.Add(bottom);
        root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = root;
        MainWindow.InitializeAutomationContract(this, "GroupEnrollment");
    }

    internal void Register(string independentlyConfirmedFingerprint, bool identityConfirmed)
    {
        if (!identityConfirmed) throw new InvalidDataException("Bitte Bibliotheks-ID und Schlüssel zuerst unabhängig bestätigen.");
        var normalized = Normalize(independentlyConfirmedFingerprint);
        new OfflineGroupTrustStore(localPath, package.LibraryId, new WindowsGroupTrustProtection(package.LibraryId))
            .Enroll(package.AdministratorPublicKey, normalized, package.Policy);
    }

    private static string Normalize(string value) => string.Concat(value.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();
    private static TextBlock Note(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
}
