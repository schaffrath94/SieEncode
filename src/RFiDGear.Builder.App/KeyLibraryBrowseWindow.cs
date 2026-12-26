using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RFiDGear.Builder.Core;
using Choice = RFiDGear.Builder.App.KeyLibraryAssignmentWindow.VaultChoice;

namespace RFiDGear.Builder.App;

/// <summary>Project-independent read-only view. Only metadata is retained in
/// the list; explicit reveal and copy reopen the authenticated local vault.</summary>
internal sealed class KeyLibraryBrowseWindow : Window
{
    private readonly string trustDirectory;
    private readonly Func<Choice[]> discover;
    private readonly Func<IReadOnlyList<WindowsVaultIdentity>> listIdentities;
    private readonly ComboBox sources = new() { Name = "LibrarySource", DisplayMemberPath = nameof(Choice.Label) };
    private readonly KeyLibraryDevicePicker device = new();
    private readonly KeyLibraryTable table = new();
    private readonly TextBlock syncStatus = new() { Name = "LibrarySync", TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock permissions = new() { Name = "LibraryPermissions", FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock status = new() { Name = "LibraryMessage", TextWrapping = TextWrapping.Wrap };
    private readonly Button reveal = new() { Content = "Schlüsselwert anzeigen", IsEnabled = false };
    private readonly Button refresh = new() { Content = "Aktualisieren" };
    private readonly Button manage = new() { Content = "Kunden und Schlüssel verwalten" };
    private readonly Button setup = new() { Content = "Zugang einrichten" };
    private readonly Button team = new() { Content = "Hauptverwaltung öffnen" };
    private readonly Button connect = new() { Content = "Zentralverbindung einrichten oder ändern", HorizontalAlignment = HorizontalAlignment.Left };
    private readonly ScrollViewer connectionSteps;
    private readonly DockPanel sourceBar;
    private readonly ScrollViewer firstUse;
    private readonly StackPanel teamSteps = new();
    private KeyLibrarySnapshot? catalog;
    private GroupPolicyCheckpoint? checkpoint;
    private FileRevision? file;
    private KeyLibraryDisclosureAccess? access;
    private bool busy;
    private bool changingSources;
    private bool canManage;
    private bool noPersonalDevice;
    private bool offerConnection;
    internal bool SetupRequested { get; private set; }

    internal KeyLibraryBrowseWindow(Window owner, string localTrustDirectory,
        Func<Choice[]>? discoverSources = null, Func<IReadOnlyList<WindowsVaultIdentity>>? identities = null)
    {
        Owner = owner;
        trustDirectory = Path.GetFullPath(localTrustDirectory);
        discover = discoverSources ?? (() => KeyLibraryAssignmentWindow.DiscoverAvailableVaults(trustDirectory, includeUnconfigured: true));
        listIdentities = identities ?? WindowsVaultIdentityService.List;
        Title = "SieEncode · Schlüsselbibliothek";
        Width = Math.Min(1040, SystemParameters.WorkArea.Width);
        Height = Math.Min(740, SystemParameters.WorkArea.Height);
        MinWidth = 740;
        MinHeight = 530;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "PageBrush");
        var root = new DockPanel { Margin = new Thickness(18, 12, 18, 12) };
        var top = new StackPanel();
        var header = new DockPanel();
        DockPanel.SetDock(manage, Dock.Right);
        header.Children.Add(manage);
        DockPanel.SetDock(refresh, Dock.Right);
        header.Children.Add(refresh);
        var guide = new Button { Content = "Anleitung", MinWidth = 0 };
        DockPanel.SetDock(guide, Dock.Right);
        header.Children.Add(guide);
        guide.Click += (_, _) =>
        {
            try { MainWindow.OpenKeyLibraryGuide(this); }
            catch (Exception ex) { ShowError("Anleitung konnte nicht geöffnet werden. " + ex.Message); }
        };
        header.Children.Add(new TextBlock { Text = "Schlüsselbibliothek", FontSize = 23,
            FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        top.Children.Add(header);
        sourceBar = device.GroupBar(sources);
        top.Children.Add(sourceBar);
        var connection = new StackPanel { Children = { permissions, syncStatus } };
        var banner = new Border { Child = new ScrollViewer { Content = connection, MaxHeight = 88,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(3, 5, 3, 12) };
        banner.SetResourceReference(StyleProperty, "InfoBanner");
        top.Children.Add(banner);
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);

        var bottom = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        setup.SetResourceReference(StyleProperty, "PrimaryButton");
        setup.HorizontalAlignment = team.HorizontalAlignment = HorizontalAlignment.Left;
        actions.Children.Add(reveal);
        var close = new Button { Content = "Schließen", IsCancel = true };
        actions.Children.Add(close);
        DockPanel.SetDock(actions, Dock.Right);
        bottom.Children.Add(actions);
        bottom.Children.Add(new ScrollViewer { Content = status, MaxHeight = 75,
            VerticalAlignment = VerticalAlignment.Center, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);
        var steps = new StackPanel { MaxWidth = 625, Margin = new Thickness(16, 20, 16, 12) };
        steps.Children.Add(Step("Ich möchte eine vorhandene Bibliothek nutzen", heading: true));
        steps.Children.Add(Step("Richten Sie Ihren persönlichen Zugang ein und geben Sie nur die öffentliche Gerätedatei an die Hauptverwaltung weiter."));
        steps.Children.Add(Step("Registrieren Sie den signierten Gruppenstand nach dem Abgleich des Fingerabdrucks. Öffnen Sie danach die Schlüsselbibliothek erneut."));
        steps.Children.Add(setup);
        teamSteps.Children.Add(Step("Ich richte die Bibliothek für mein Team ein", heading: true));
        teamSteps.Children.Add(Step("Öffnen Sie die Hauptverwaltung nur, wenn Sie für das Team zuständig sind. Prüfen Sie zuerst, ob bereits eine Verwaltung besteht."));
        teamSteps.Children.Add(team);
        steps.Children.Add(teamSteps);
        firstUse = new ScrollViewer { Content = steps, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var instructions = new StackPanel { MaxWidth = 625, Margin = new Thickness(16, 8, 16, 8) };
        instructions.Children.Add(Step("Wie bekomme ich den Schlüsselbestand?", heading: true));
        instructions.Children.Add(Step("Fragen Sie die Hauptverwaltung nach der richtigen Bibliotheksgruppe, der HTTPS-Adresse und dem Fingerabdruck des Serverzertifikats. Sie brauchen keine neue Identität und keine private Sicherung."));
        instructions.Children.Add(connect);
        connectionSteps = new ScrollViewer { Content = instructions, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        root.Children.Add(new Grid { Children = { firstUse, connectionSteps, table } });
        Content = root;

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.F || Keyboard.Modifiers != ModifierKeys.Control) return;
            table.FocusSearch();
            e.Handled = true;
        };
        table.SelectionChanged += UpdateActions;
        sources.SelectionChanged += async (_, _) =>
        {
            if (!changingSources) await LoadAsync();
        };
        device.DeviceChanged += async () => await LoadAsync(device.Access?.DeviceFingerprint);
        refresh.Click += async (_, _) => await RefreshSourcesAsync();
        connect.Click += async (_, _) =>
        {
            if (busy || !offerConnection || sources.SelectedItem is not Choice choice) return;
            try
            {
                if (choice.ConfigureCentral(this, trustDirectory, device, listIdentities))
                    await RefreshSourcesAsync();
            }
            catch (Exception ex)
            {
                ResetCatalog();
                syncStatus.Text = "Verbindung nicht gespeichert. Bitte „Aktualisieren“ wählen.";
                ShowError(ex.Message);
            }
        };
        manage.Click += async (_, _) => await OpenManagementAsync();
        team.Click += async (_, _) => await OpenManagementAsync(teamSetup: true);
        setup.Click += (_, _) => { if (!busy) { SetupRequested = true; Close(); } };
        reveal.Click += async (_, _) => await RevealAsync();
        Closing += (_, e) => { if (busy) e.Cancel = true; };
        MainWindow.InitializeAutomationContract(this, "LibraryBrowse");
        _ = RefreshSourcesAsync();
    }

    private static TextBlock Step(string text, bool heading = false) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, FontSize = heading ? 17 : 14,
        FontWeight = heading ? FontWeights.SemiBold : FontWeights.Normal,
        Margin = new Thickness(4, heading ? 14 : 2, 4, 8)
    };

    private async Task OpenManagementAsync(bool teamSetup = false)
    {
        if (busy) return;
        try
        {
            if (teamSetup)
                new GroupAdministrationWindow(this, trustDirectory).ShowDialog();
            else if (sources.SelectedItem is Choice choice)
                KeyLibraryManagementWindow.ShowFor(this, trustDirectory, choice.LibraryId,
                    choice.GroupId, device.Access?.DeviceFingerprint);
            await RefreshSourcesAsync();
        }
        catch (Exception ex) { ShowError("Verwaltung konnte nicht geöffnet werden. " + ex.Message); }
    }

    private async Task RefreshSourcesAsync()
    {
        if (busy) return;
        var previous = sources.SelectedItem as Choice;
        var filter = catalog is null ? null : table.CaptureFilter();
        var previousAccess = access;
        var previousPolicy = checkpoint;
        var previousDevice = device.Access?.DeviceFingerprint;
        changingSources = true;
        try
        {
            sources.ItemsSource = null;
            var choices = discover();
            sources.ItemsSource = choices;
            sources.SelectedItem = previous is null
                ? choices.Length == 1 ? choices[0] : null
                : choices.SingleOrDefault(c => c.LibraryId == previous.LibraryId && c.GroupId == previous.GroupId);
        }
        catch (Exception ex)
        {
            ResetCatalog();
            syncStatus.Text = "Die verfügbaren Bibliotheken konnten nicht geprüft werden.";
            ShowError(ex.Message);
            return;
        }
        finally { changingSources = false; }
        await LoadAsync(previousDevice);
        if (catalog is not null && filter is not null && previousPolicy == checkpoint && previousAccess == access)
            table.RestoreFilter(filter);
    }

    private void ResetCatalog()
    {
        catalog = null; checkpoint = null; file = null; access = null;
        canManage = sources.SelectedItem is Choice choice && choice.HasLocalAdministration(trustDirectory);
        noPersonalDevice = offerConnection = false;
        device.ClearDevices();
        permissions.Text = "";
        status.Text = "";
        status.Foreground = Brushes.DarkSlateGray;
        table.SetCatalog(null, resetFilters: true);
        UpdateActions();
    }

    private void ShowError(string message)
    {
        status.Foreground = Brushes.Firebrick;
        status.Text = message;
    }

    private async Task LoadAsync(string? preferredDevice = null)
    {
        if (busy) return;
        ResetCatalog();
        if (sources.SelectedItem is not Choice choice)
        {
            if (sources.Items.Count == 0)
            {
                permissions.Text = "Auf diesem Arbeitsplatz ist noch keine Schlüsselbibliothek verfügbar.";
                syncStatus.Text = "Wählen Sie den passenden Einstieg. Ihre vorhandenen Daten bleiben erhalten.";
            }
            else syncStatus.Text = "Wählen Sie oben die gewünschte Bibliothek und Gruppe.";
            return;
        }

        busy = true;
        UpdateActions();
        syncStatus.Text = "Bibliothek wird geprüft …";
        try
        {
            var view = await choice.OpenAsync(trustDirectory, device, listIdentities, preferredDevice);
            if (view is null)
            {
                offerConnection = choice.RegistrationOnly && device.Access is not null;
                if (offerConnection)
                {
                    permissions.Text = "Persönlicher Zugang registriert · kein lokaler Katalog";
                    syncStatus.Text = "Die Zentralverbindung fehlt. Prüfen Sie vor der Einrichtung die gewählte Gruppe.";
                }
                else syncStatus.Text = "Bitte den persönlichen Zugang wählen. Es gelten nur die Freigaben dieses Geräts.";
                return;
            }
            catalog = view.Catalog;
            checkpoint = view.Policy;
            file = view.File;
            access = view.Access;
            permissions.Text = $"{view.Person} · " + KeyLibraryDevicePicker.Permissions(access);
            syncStatus.Text = $"Lokal · Katalog {catalog.Revision}   |   {view.Sync}";
            table.SetCatalog(catalog);
        }
        catch (Exception ex)
        {
            catalog = null; checkpoint = null; file = null; access = null;
            table.SetCatalog(null, resetFilters: true);
            permissions.Text = "";
            syncStatus.Text = "Bibliothek nicht geöffnet.";
            noPersonalDevice = device.Items.Count == 0;
            offerConnection = device.Access is not null && !File.Exists(choice.Path);
            ShowError(ex.Message);
        }
        finally { busy = false; UpdateActions(); }
    }

    private void UpdateActions()
    {
        sources.IsEnabled = !busy && sources.Items.Count > 0;
        refresh.IsEnabled = device.IsEnabled = !busy;
        sourceBar.Visibility = sources.Items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        manage.Visibility = canManage ? Visibility.Visible : Visibility.Collapsed;
        manage.IsEnabled = setup.IsEnabled = team.IsEnabled = !busy;
        connectionSteps.Visibility = connect.Visibility = offerConnection ? Visibility.Visible : Visibility.Collapsed;
        connect.IsEnabled = offerConnection && !busy;
        firstUse.Visibility = setup.Visibility = !busy && catalog is null &&
            (sources.Items.Count == 0 || noPersonalDevice)
            ? Visibility.Visible : Visibility.Collapsed;
        teamSteps.Visibility = team.Visibility = sources.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        table.Visibility = reveal.Visibility = catalog is null ? Visibility.Collapsed : Visibility.Visible;
        reveal.IsEnabled = !busy && access?.CanView == true && table.SelectedKey is not null;
        reveal.ToolTip = access?.CanView == false ? "Für dieses Gerät ist keine Klartextanzeige freigegeben." : null;
        ToolTipService.SetShowOnDisabled(reveal, true);
    }

    private async Task RevealAsync()
    {
        if (busy || sources.SelectedItem is not Choice choice || table.SelectedKey is not { } selected ||
            catalog is null || checkpoint is null || file is null || access?.CanView != true) return;
        busy = true; sources.IsEnabled = false; refresh.IsEnabled = false; UpdateActions();
        try
        {
            var revision = catalog.Revision;
            var expectedPolicy = checkpoint;
            var expectedFile = file;
            var actor = access;
            var historical = selected.Status != KeyLibraryContracts.Active
                ? "\n\nACHTUNG: Historische oder kompromittierte Version; nicht für neue produktive Konfigurationen verwenden." : "";
            if (MessageBox.Show(this, $"{table.SelectedCustomerName} · {selected.Name} · v{selected.Version}\n{selected.KeyType} · {KeyLibraryTable.DescribeStatus(selected.Status)}\nID {selected.KeyId:D}\n\nSchlüssel bewusst im Klartext anzeigen? Lokaler Nachweis wird erfasst. Kopien sind nicht durch späteren Rechteentzug rückrufbar." + historical,
                Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;

            using var lease = CentralGroupPolicyWorkflow.Acquire(choice.LibraryId);
            CentralGroupPolicyWorkflow.RequireNoPending(choice.LibraryId);
            var trust = choice.Trust(trustDirectory);
            var identities = listIdentities();
            try
            {
                var identity = device.RequireSelected(identities.Select(i => i.Certificate));
                if (device.Access != actor)
                    throw new CryptographicException("Persönlicher Zugang wurde geändert. Bitte aktualisieren.");
                string ReadAndRecord(bool copying) => KeyLibraryAuditWorkflow.ReadAndRecord(
                    choice.LibraryId, choice.GroupId, choice.Path, trust, identity, actor, expectedPolicy,
                    revision, expectedFile, selected, copying);
                var value = ReadAndRecord(false);
                var view = new KeyLibrarySecretViewWindow(this, selected, value, actor.CanCopy, () => ReadAndRecord(true));
                view.ShowDialog();
                view.RequireValidAccess();
                status.Foreground = Brushes.DarkSlateGray;
                status.Text = await KeyLibraryAuditWorkflow.TryFlushAsync(choice.LibraryId, identity);
            }
            finally { foreach (var identity in identities) identity.Certificate.Dispose(); }
        }
        catch (Exception ex)
        {
            ResetCatalog();
            syncStatus.Text = "Klartext nicht freigegeben. Bitte „Aktualisieren“ wählen.";
            ShowError(ex.Message);
        }
        finally { busy = false; sources.IsEnabled = true; refresh.IsEnabled = true; UpdateActions(); }
    }
}
