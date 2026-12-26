using System.IO;
using Microsoft.Win32;
using System.Net.Http;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.App;

/// <summary>
/// Key-library editing inside SieEncode's existing signed main administration.
/// Each edit requires both the local signing authority and current group-vault access.
/// This is an offline development workflow; server acceptance is not implied.
/// </summary>
internal sealed class KeyLibraryManagementWindow : Window
{
    private sealed record GroupChoice(string Id, string Name);
    private readonly OfflineGroupAdministrationStore administration;
    private readonly OfflineGroupTrustStore trust;
    private readonly Guid libraryId;
    private readonly KeyLibrarySyncEndpointStore endpointStore;
    private FileRevision displayedEndpoint = FileRevision.Missing;
    private readonly CentralKeyLibraryCursorStore cursorStore;
    private readonly Func<IReadOnlyList<WindowsVaultIdentity>> listIdentities;
    private readonly Func<Guid, string, string> vaultPath;
    private readonly TextBox serverOrigin = new() { MinWidth = 310 };
    private readonly TextBox serverPin = new() { MinWidth = 420, CharacterCasing = CharacterCasing.Upper };
    private readonly TextBlock centralStatus = new() { Name = "ManagementSync", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DarkSlateGray };
    private readonly TextBlock auditStatus = new() { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
    private readonly TextBlock status = new() { Name = "ManagementLocal", TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock error = new() { Name = "ManagementError", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Firebrick };
    private readonly TextBlock guidance = new() { Name = "ManagementHint", Margin = new Thickness(4, 6, 4, 4), TextWrapping = TextWrapping.Wrap };
    private readonly ComboBox groupSelection = new() { Name = "ManagementGroup", DisplayMemberPath = nameof(GroupChoice.Name) };
    private readonly Button resumeMerge = ActionButton("Zusammenführung fortsetzen");
    private readonly Button reviewMerge = ActionButton("Verschlüsselte Bestände vergleichen");
    private readonly Button storeConnection = ActionButton("Bestätigte Zentralverbindung speichern");
    private readonly Button refresh = ActionButton("Aktualisieren");
    private readonly Button create = ActionButton("Bibliothek anlegen");
    private readonly Button addCustomer = ActionButton("Kunde anlegen");
    private readonly Button generate = ActionButton("Schlüssel erzeugen");
    private readonly Button import = ActionButton("Schlüssel importieren");
    private readonly Button versionGenerate = ActionButton("Neue Version erzeugen");
    private readonly Button versionImport = ActionButton("Neue Version importieren");
    private readonly MenuItem retire = new() { Header = "Version ablösen" };
    private readonly MenuItem compromise = new() { Header = "Als kompromittiert sperren", Foreground = Brushes.Firebrick };
    private readonly Button reveal = ActionButton("Schlüsselwert anzeigen");
    private readonly Button statusActions = ActionButton("Status ändern ▾");
    private readonly KeyLibraryTable table = new();
    private readonly KeyLibraryDevicePicker device = new();
    private readonly TabControl sections = new() { Name = "ManagementSections" };
    private KeyLibrarySnapshot? catalog;
    private FileRevision? displayedFile;
    private GroupPolicyCheckpoint? displayedPolicy;
    private bool syncing;
    private bool canCreate;
    private bool pending;
    private bool hasEndpoint;
    private string? connectionError;

    // Both entry points hold the same lease and use the registered authority.
    // Finding a local file only makes the shortcut visible. It grants no access.
    internal static void ShowFor(Window owner, string directory, Guid id, string? group = null,
        string? fingerprint = null)
    {
        using var lease = CentralGroupPolicyWorkflow.Acquire(id);
        CentralGroupPolicyWorkflow.RequireNoPolicyPending(id);
        var trust = new OfflineGroupTrustStore(Path.Combine(directory, id.ToString("N") + ".trust.bin"),
            id, new WindowsGroupTrustProtection(id));
        var authority = GroupAdministrationWindow.Authority(directory, id);
        authority.RequireLocalAuthority(trust);
        new KeyLibraryManagementWindow(owner, authority, trust, id, group, fingerprint).ShowDialog();
    }

    internal KeyLibraryManagementWindow(Window owner, OfflineGroupAdministrationStore administration,
        OfflineGroupTrustStore trust, Guid libraryId, string? preferredGroup = null,
        string? preferredDevice = null, Func<IReadOnlyList<WindowsVaultIdentity>>? identities = null,
        Func<Guid, string, string>? resolveVault = null)
    {
        Owner = owner;
        this.administration = administration;
        this.trust = trust;
        this.libraryId = libraryId;
        listIdentities = identities ?? WindowsVaultIdentityService.List;
        vaultPath = resolveVault ?? KeyLibraryVaultStore.DefaultPath;
        endpointStore = new KeyLibrarySyncEndpointStore(
            KeyLibrarySyncEndpointStore.DefaultPath(libraryId), libraryId,
            new WindowsGroupTrustProtection(libraryId, syncState: true));
        cursorStore = new CentralKeyLibraryCursorStore(
            CentralKeyLibraryCursorStore.DefaultPath(libraryId), libraryId,
            new WindowsGroupTrustProtection(libraryId, syncState: true));
        Title = "SieEncode · Schlüsselbibliothek verwalten";
        Width = Math.Min(1080, SystemParameters.WorkArea.Width);
        MinWidth = 800;
        Height = Math.Min(820, SystemParameters.WorkArea.Height);
        MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "PageBrush");
        CentralGroupPolicyWorkflow.RequireNoPolicyPending(libraryId);
        administration.RequireLocalAuthority(trust);
        Closing += (_, e) => { if (syncing) e.Cancel = true; };

        var root = new DockPanel { Margin = new Thickness(18, 12, 18, 10) };
        var top = new StackPanel();
        var header = new DockPanel();
        var close = ActionButton("Schließen");
        close.IsCancel = true;
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        DockPanel.SetDock(refresh, Dock.Right);
        header.Children.Add(refresh);
        header.Children.Add(new TextBlock { Text = "Kunden und Schlüssel verwalten", FontSize = 22,
            FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        top.Children.Add(header);
        top.Children.Add(device.GroupBar(groupSelection));
        var summary = new StackPanel { Children = { status, centralStatus, auditStatus } };
        var banner = new Border { Child = new ScrollViewer { Content = summary, MaxHeight = 82,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(3, 5, 3, 10) };
        banner.SetResourceReference(StyleProperty, "InfoBanner");
        top.Children.Add(banner);
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);

        var inventory = new DockPanel();
        create.SetResourceReference(StyleProperty, "PrimaryButton");
        generate.SetResourceReference(StyleProperty, "PrimaryButton");
        var addActions = new WrapPanel { Children = { create, addCustomer, generate, import } };
        var tasks = new StackPanel { Children = { guidance, addActions } };
        DockPanel.SetDock(tasks, Dock.Top);
        inventory.Children.Add(tasks);
        var menu = new ContextMenu { PlacementTarget = statusActions,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, Items = { retire, compromise } };
        statusActions.Click += (_, _) => menu.IsOpen = true;
        var selectedActions = new WrapPanel { Margin = new Thickness(0, 3, 0, 0),
            Children = { reveal, versionGenerate, versionImport, statusActions } };
        DockPanel.SetDock(selectedActions, Dock.Bottom);
        inventory.Children.Add(selectedActions);
        inventory.Children.Add(table);
        // Keep the grid virtualized. On small screens the inventory can scroll
        // as a whole instead of pushing the selected row under the action bar.
        var inventoryScroll = new ScrollViewer { Content = inventory, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(10) };
        inventory.MinHeight = 324;
        SizeChanged += (_, _) => UpdateHintVisibility();
        inventory.SetBinding(HeightProperty, new System.Windows.Data.Binding(nameof(ScrollViewer.ViewportHeight))
            { Source = inventoryScroll, Mode = System.Windows.Data.BindingMode.OneWay });
        sections.Items.Add(new TabItem { Header = "Kunden und Schlüssel", Padding = new Thickness(14, 8, 14, 8),
            Content = inventoryScroll });
        var syncSettings = new StackPanel { Margin = new Thickness(14, 5, 14, 12) };
        syncSettings.Children.Add(Note($"Bibliothek {libraryId:D}"));
        syncSettings.Children.Add(Note("Bei einem Konflikt beide Bestände vergleichen. Änderungen erst nach der Prüfung bestätigen."));
        reviewMerge.HorizontalAlignment = HorizontalAlignment.Left;
        syncSettings.Children.Add(reviewMerge);
        var connection = new StackPanel();
        connection.Children.Add(Note("Einmalig einrichten. Prüfen Sie Adresse und Fingerabdruck unabhängig von der Verbindung."));
        connection.Children.Add(Note("HTTPS-Adresse der Zentrale"));
        connection.Children.Add(serverOrigin);
        connection.Children.Add(Note("Bestätigter SHA-256-Fingerabdruck des Serverzertifikats"));
        connection.Children.Add(serverPin);
        connection.Children.Add(storeConnection);
        syncSettings.Children.Add(new Expander { Header = "Zentralverbindung einrichten oder ändern", Content = connection });
        sections.Items.Add(new TabItem { Header = "Abgleich und Verbindung", Padding = new Thickness(14, 8, 14, 8),
            Content = new ScrollViewer { Content = syncSettings, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } });
        var footer = new DockPanel();
        DockPanel.SetDock(resumeMerge, Dock.Right);
        footer.Children.Add(resumeMerge);
        footer.Children.Add(new ScrollViewer { Content = error, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = 80, VerticalAlignment = VerticalAlignment.Center });
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        root.Children.Add(sections);
        Content = root;

        storeConnection.Click += async (_, _) =>
        {
            if (syncing) return;
            try
            {
                var proposed = KeyLibrarySyncEndpointStore.Validate(
                    new KeyLibrarySyncEndpoint(libraryId, serverOrigin.Text.Trim(),
                        string.Concat(serverPin.Text.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant()));
                if (MessageBox.Show(this,
                    $"Bitte den folgenden vollständigen Fingerabdruck über einen unabhängigen vertrauenswürdigen Kanal prüfen:\n\n{proposed.HttpsOrigin}\n{proposed.ServerCertificateSha256}\n\nIst er unabhängig bestätigt und ist die HTTPS-Adresse die richtige Zentrale?",
                    Title, MessageBoxButton.YesNo, MessageBoxImage.Warning,
                    MessageBoxResult.No) != MessageBoxResult.Yes) return;
                CentralGroupPolicyWorkflow.RequireNoPending(libraryId);
                administration.RequireLocalAuthority(trust);
                displayedEndpoint = endpointStore.Save(proposed, displayedEndpoint);
                connectionError = null;
                hasEndpoint = true;
                await LoadGroupAsync(device.Access?.DeviceFingerprint);
            }
            catch (Exception exception) { error.Text = exception.Message; }
        };
        resumeMerge.Click += async (_, _) => await SynchronizeCurrentAsync();
        reviewMerge.Click += async (_, _) => await ReviewMergeAsync();
        create.Click += async (_, _) => await ExecuteAndSyncAsync(CreateEmpty);
        addCustomer.Click += async (_, _) => await ExecuteAndSyncAsync(AddCustomer);
        generate.Click += async (_, _) => await ExecuteAndSyncAsync(() => AddKey(generateValue: true));
        import.Click += async (_, _) => await ExecuteAndSyncAsync(() => AddKey(generateValue: false));
        versionGenerate.Click += async (_, _) => await ExecuteAndSyncAsync(() => AddVersion(generateValue: true));
        versionImport.Click += async (_, _) => await ExecuteAndSyncAsync(() => AddVersion(generateValue: false));
        retire.Click += async (_, _) => await ExecuteAndSyncAsync(() => SetStatus(KeyLibraryContracts.Retired));
        compromise.Click += async (_, _) => await ExecuteAndSyncAsync(() => SetStatus(KeyLibraryContracts.Compromised));
        reveal.Click += async (_, _) => await RevealAsync();
        try
        {
            var savedEndpoint = endpointStore.Load(out displayedEndpoint);
            if (savedEndpoint is not null)
            {
                hasEndpoint = true;
                serverOrigin.Text = savedEndpoint.HttpsOrigin;
                serverPin.Text = savedEndpoint.ServerCertificateSha256;
            }
        }
        catch (Exception exception)
        {
            // Corrupted optional connection settings must not make the entire
            // offline key-management window unusable.
            connectionError = "Zentralverbindung ungültig. Kein automatischer Netzabruf. " +
                exception.Message;
        }
        var policy = trust.LoadOffline();
        var names = policy.Policy.Groups.ToLookup(g => g.Name.Trim(), StringComparer.OrdinalIgnoreCase);
        var groups = policy.Policy.Groups.Select(g => new GroupChoice(g.Id,
            names[g.Name.Trim()].Count() > 1 ? $"{g.Name} ({g.Id})" : g.Name)).ToArray();
        groupSelection.ItemsSource = groups;
        var intent = CentralGroupPolicyWorkflow.PendingMerge(libraryId);
        var selectedGroup = intent?.PendingExpected?.GroupId ?? preferredGroup;
        if (selectedGroup is null)
        {
            var local = groups.Where(g => File.Exists(vaultPath(libraryId, g.Id))).ToArray();
            if (local.Length == 1) selectedGroup = local[0].Id;
            else if (groups.Length == 1) selectedGroup = groups[0].Id;
        }
        groupSelection.SelectedItem = groups.SingleOrDefault(g => g.Id == selectedGroup);
        groupSelection.SelectionChanged += async (_, _) => await LoadGroupAsync();
        device.DeviceChanged += async () => await LoadGroupAsync(device.Access?.DeviceFingerprint);
        refresh.Click += async (_, _) =>
        {
            var filter = catalog is null ? null : table.CaptureFilter();
            var actor = device.Access;
            var policy = displayedPolicy;
            await LoadGroupAsync(actor?.DeviceFingerprint);
            if (catalog is not null && filter is not null && device.Access == actor && displayedPolicy == policy)
                table.RestoreFilter(filter);
        };
        table.SelectionChanged += RefreshActions;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.F || Keyboard.Modifiers != ModifierKeys.Control || catalog is null) return;
            sections.SelectedIndex = 0;
            table.FocusSearch();
            e.Handled = true;
        };
        MainWindow.InitializeAutomationContract(this, "LibraryManagement");
        _ = LoadGroupAsync(intent?.PendingDeviceFingerprint ?? preferredDevice);
    }

    private static Button ActionButton(string label) => new() { Content = label, Margin = new Thickness(3) };
    private static TextBlock Note(string value) => new() { Text = value, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 7, 0, 6) };
    private GroupChoice CurrentGroup() => groupSelection.SelectedItem as GroupChoice
        ?? throw new InvalidOperationException("Bitte zuerst die freigegebene Schlüsselgruppe wählen.");
    private string CurrentPath() => vaultPath(libraryId, CurrentGroup().Id);

    private void RequireAuthority()
    {
        CentralGroupPolicyWorkflow.RequireNoPending(libraryId);
        if (administration.RequireLocalAuthority(trust) != displayedPolicy)
            throw new ConcurrentFileChangeException("Gruppenstand");
    }

    private T WithIdentities<T>(Func<X509Certificate2[], T> operation)
    {
        var identities = listIdentities();
        try
        {
            var identity = device.RequireSelected(identities.Select(i => i.Certificate));
            var current = trust.LoadOffline();
            if (current.Checkpoint != displayedPolicy ||
                KeyLibraryDisclosure.RequireMember(current, CurrentGroup().Id, identity, DateTimeOffset.UtcNow) != device.Access)
                throw new CryptographicException("Persönlicher Zugang wurde geändert. Bitte aktualisieren.");
            return operation([identity]);
        }
        finally { foreach (var identity in identities) identity.Certificate.Dispose(); }
    }

    private void ClearCatalog()
    {
        catalog = null;
        displayedFile = null;
        displayedPolicy = null;
        canCreate = false;
        table.SetCatalog(null, resetFilters: true);
    }

    private async Task LoadGroupAsync(string? preferredDevice = null)
    {
        if (syncing) return;
        ClearCatalog();
        device.ClearDevices();
        error.Text = "";
        status.Text = "";
        auditStatus.Visibility = Visibility.Collapsed;
        centralStatus.Text = connectionError ?? (hasEndpoint ? "Noch kein Zentralstand bestätigt." : "Offline · keine Zentrale eingerichtet.");
        if (groupSelection.SelectedItem is not GroupChoice group)
        {
            status.Text = groupSelection.Items.Count == 0
                ? "Noch keine Gruppe. In der Hauptverwaltung Personen und Geräte freigeben, eine Gruppe anlegen und signiert speichern."
                : "Bitte eine Schlüsselgruppe wählen.";
            RefreshActions();
            return;
        }
        if (!Execute(() =>
        {
            CentralGroupPolicyWorkflow.RequireNoPolicyPending(libraryId);
            var intent = CentralGroupPolicyWorkflow.PendingMerge(libraryId);
            pending = intent is not null;
            var identities = listIdentities();
            try
            {
                device.Bind(trust.LoadOffline(), group.Id, identities.Select(i => i.Certificate),
                    requireFull: true, intent?.PendingDeviceFingerprint ?? preferredDevice);
            }
            finally { foreach (var identity in identities) identity.Certificate.Dispose(); }
            if (device.Access is null)
            {
                status.Text = device.Items.Count == 0
                    ? "Kein freigegebenes persönliches Gerät mit vollständigem Kundenzugriff in dieser Gruppe."
                    : "Bitte den persönlichen Zugang wählen. Nur das gewählte Gerät wird verwendet.";
                RefreshActions();
                return;
            }
            Refresh();
        })) return;
        if (device.Access is not null && (pending || displayedFile is not null))
            await SynchronizeCurrentAsync();
    }

    private void Refresh()
    {
        var customer = table.CustomerId;
        var selected = table.SelectedKey;
        ClearCatalog();
        pending = CentralGroupPolicyWorkflow.PendingMerge(libraryId) is not null;
        if (pending)
        {
            status.Text = "Die Zusammenführung ist noch offen. Weitere Änderungen sind gesperrt.";
            RefreshActions();
            return;
        }
        CentralGroupPolicyWorkflow.RequireNoPending(libraryId);
        displayedPolicy = administration.RequireLocalAuthority(trust);
        var path = CurrentPath();
        var file = ConcurrentFileWriter.Capture(path);
        if (!file.Exists)
        {
            var directory = Path.GetDirectoryName(path)!;
            var otherGroup = Directory.Exists(directory) && Directory.EnumerateFiles(directory, "*.key-library.vault.json").Any();
            if (otherGroup)
            {
                status.Text = "Die Bibliothek ist bereits für eine andere Gruppe angelegt. Bitte diese Gruppe auswählen.";
                RefreshActions();
                return;
            }
            displayedFile = file;
            canCreate = trust.LoadOffline().Policy.RecoveryDevices.Any(d => d.Enabled);
            status.Text = canCreate ? "Für diese Gruppe ist noch keine lokale Bibliothek vorhanden."
                : "Zuerst in der Hauptverwaltung einen separaten Recovery-Zugang freigeben.";
            RefreshActions();
            return;
        }
        var state = WithIdentities(ids => KeyLibraryVaultStore.Load(path, trust, CurrentGroup().Id, ids, requireFull: true));
        KeyLibraryVault.Validate(state);
        Display(state.Catalog, file, customer, selected is null ? null : new(selected.KeyId, selected.Version));
    }

    private void Display(KeyLibrarySnapshot snapshot, FileRevision file, Guid? customer, KeyLibraryAddress? select)
    {
        RequireAuthority();
        if (snapshot.LibraryId != libraryId || ConcurrentFileWriter.Capture(CurrentPath()) != file)
            throw new ConcurrentFileChangeException(CurrentPath());
        catalog = snapshot;
        displayedFile = file;
        canCreate = false;
        var account = device.Visibility == Visibility.Visible ? "" : device.SelectedLabel + "   |   ";
        status.Text = $"Lokal · Katalog {snapshot.Revision}   |   {account}" +
            KeyLibraryDevicePicker.Permissions(device.Access!);
        if (customer is null && snapshot.Customers.Length == 1)
            customer = snapshot.Customers[0].CustomerId;
        table.SetCatalog(snapshot, customer, select, resetFilters: true);
        RefreshActions();
    }

    private void RefreshActions()
    {
        var loaded = catalog is not null;
        var selected = table.SelectedKey;
        var ready = !syncing && !pending;
        var editable = ready && loaded;
        groupSelection.IsEnabled = !syncing && !pending;
        device.IsEnabled = !syncing && !pending;
        refresh.IsEnabled = !syncing;
        storeConnection.IsEnabled = ready;
        UpdateHintVisibility();
        serverOrigin.IsEnabled = serverPin.IsEnabled = ready;
        resumeMerge.Visibility = pending ? Visibility.Visible : Visibility.Collapsed;
        resumeMerge.IsEnabled = pending && !syncing && device.Access is not null;
        reviewMerge.IsEnabled = editable && hasEndpoint;
        create.Visibility = canCreate ? Visibility.Visible : Visibility.Collapsed;
        create.IsEnabled = ready && canCreate;
        table.Visibility = addCustomer.Visibility = loaded ? Visibility.Visible : Visibility.Collapsed;
        addCustomer.IsEnabled = editable;
        generate.Visibility = import.Visibility = loaded && table.HasCustomers ? Visibility.Visible : Visibility.Collapsed;
        generate.IsEnabled = import.IsEnabled = editable && table.CustomerId.HasValue;
        reveal.Visibility = statusActions.Visibility = versionGenerate.Visibility = versionImport.Visibility =
            loaded && selected is not null ? Visibility.Visible : Visibility.Collapsed;
        versionGenerate.IsEnabled = versionImport.IsEnabled = editable && selected is not null;
        retire.IsEnabled = editable && selected is { Status: KeyLibraryContracts.Active };
        compromise.IsEnabled = editable && selected is not null && selected.Status != KeyLibraryContracts.Compromised;
        statusActions.IsEnabled = retire.IsEnabled || compromise.IsEnabled;
        reveal.IsEnabled = editable && selected is not null && device.Access?.CanView == true;
        reveal.ToolTip = device.Access?.CanView == false ? "Für dieses Gerät ist keine Klartextanzeige freigegeben." : null;
        ToolTipService.SetShowOnDisabled(reveal, true);
        guidance.Text = pending ? "Warten Sie die Bestätigung ab oder wählen Sie „Zusammenführung fortsetzen“."
            : canCreate ? "Nur für ein neues Team anlegen. Eine bestehende Zentrale unter „Abgleich und Verbindung“ einrichten."
            : !loaded ? "Für Änderungen brauchen Sie den Verwaltungsschlüssel und einen persönlichen Zugang zur Gruppe."
            : !table.HasCustomers ? "Legen Sie zuerst einen Kunden an. Danach können Sie Schlüssel importieren oder erzeugen."
            : table.CustomerId is null ? "Wählen Sie für einen neuen Schlüssel zuerst den Kunden. Zur Bearbeitung eine vorhandene Version markieren."
            : "Für einen neuen Schlüssel „Schlüssel erzeugen“ oder „Schlüssel importieren“ wählen. Für eine neue Version die vorhandene Zeile markieren.";
    }

    private void UpdateHintVisibility()
    {
        guidance.Visibility = ActualHeight is > 0 and < 700 && table.HasCustomers && table.SelectedKey is not null
            ? Visibility.Collapsed : Visibility.Visible;
    }

    private void CreateEmpty()
    {
        RequireAuthority();
        var group = CurrentGroup();
        var path = CurrentPath();
        var directory = Path.GetDirectoryName(path)!;
        if (Directory.Exists(directory) && Directory.EnumerateFiles(directory, "*.key-library.vault.json").Any())
            throw new InvalidOperationException("Für diese zentrale Verwaltung besteht bereits ein verschlüsselter Bibliotheks-Vault. Keine zweite, unabhängige Datenwahrheit erstellen.");
        if (MessageBox.Show(this,
            "Einen leeren, verschlüsselten lokalen Schlüsselbestand anlegen? Dies ist noch keine zentral synchronisierte Bibliothek. Gruppenmitglieder und ein getrennter Recovery-Zugang müssen signiert freigegeben sein.",
            Title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        var empty = new KeyLibraryVaultPayload(new KeyLibrarySnapshot(libraryId, 1, []), []);
        var authorization = administration.SignKeyLibraryMutation(trust, "create",
            group.Id, FileRevision.Missing, empty);
        WithIdentities(ids => KeyLibraryVaultStore.Create(path, empty, trust,
            group.Id, ids, DateTimeOffset.UtcNow, authorization, administration));
        Refresh();
    }

    private void Commit(Func<KeyLibraryVaultPayload,
        (KeyLibraryVaultPayload Next, Guid Customer, KeyLibraryAddress? Key)> edit)
    {
        RequireAuthority();
        var group = CurrentGroup();
        var path = CurrentPath();
        // Compare with the revision the operator actually saw, not a fresh
        // revision captured after a confirmation or a long-running prompt.
        var expected = displayedFile;
        if (expected is not { Exists: true } || ConcurrentFileWriter.Capture(path) != expected)
            throw new ConcurrentFileChangeException(path);
        WithIdentities(ids =>
        {
            var original = KeyLibraryVaultStore.Load(path, trust, group.Id, ids, requireFull: true);
            if (ConcurrentFileWriter.Capture(path) != expected || original.Catalog.Revision != catalog?.Revision)
                throw new ConcurrentFileChangeException(path);
            (KeyLibraryVaultPayload Next, Guid Customer, KeyLibraryAddress? Key) result;
            try { result = edit(original); }
            catch (InvalidDataException ex)
            {
                // A rejected input (e.g. duplicate customer) must not lose the
                // user's selection. A changed policy or file still fails closed.
                RequireAuthority();
                if (ConcurrentFileWriter.Capture(path) != expected)
                    throw new ConcurrentFileChangeException(path);
                error.Text = ex.Message;
                return false;
            }
            var (next, customer, key) = result;
            var reconciled = cursorStore.ReadReconciledHead();
            if (trust.LoadOffline().Policy.CustomerScopesEnabled && reconciled is not null &&
                reconciled.GroupId == group.Id && reconciled.Policy == trust.LoadOffline().Checkpoint)
                KeyLibraryMergeReferenceStore.PreserveExistingBase(path, cursorStore, reconciled, expected);
            var authorization = administration.SignKeyLibraryMutation(trust,
                "update", group.Id, expected, next);
            var written = KeyLibraryVaultStore.Update(path, next, trust, group.Id, ids,
                expected, DateTimeOffset.UtcNow, authorization, administration);
            var verified = KeyLibraryVaultStore.Load(path, trust, group.Id, ids, requireFull: true);
            if (verified.Catalog.Revision != next.Catalog.Revision)
                throw new InvalidDataException("Gespeicherte Bibliotheksrevision stimmt nicht mit der Änderung überein.");
            Display(verified.Catalog, written, customer, key);
            return true;
        });
    }

    private void AddCustomer()
    {
        var name = TextEntryPrompt.Show(this, "Kunde anlegen", "Name des Kunden", "");
        if (name is null) return;
        Commit(current =>
        {
            var result = KeyLibraryEditing.AddCustomer(current, name);
            return (result.Next, result.Customer.CustomerId, null);
        });
    }

    private void AddKey(bool generateValue)
    {
        if (table.CustomerId is not Guid customer || table.CustomerName is not string name)
            throw new InvalidOperationException("Bitte zuerst einen Kunden wählen.");
        var input = KeyLibraryEntryPrompt.Show(this, name, generateValue, null);
        if (input is null) return;
        Commit(current =>
        {
            var result = generateValue
                ? KeyLibraryEditing.GenerateNew(current, customer, input.Name, input.KeyType, input.Purpose, input.HostSystem)
                : KeyLibraryEditing.ImportNew(current, customer, input.Name, input.KeyType, input.Purpose, input.HostSystem, input.Secret);
            return (result.Next, customer, result.Key);
        });
    }

    private KeyLibraryEntry SelectedKey() => table.SelectedKey
        ?? throw new InvalidOperationException("Bitte zuerst einen Schlüssel auswählen.");

    private void AddVersion(bool generateValue)
    {
        var selected = SelectedKey();
        var latest = catalog!.Keys.Where(k => k.KeyId == selected.KeyId).MaxBy(k => k.Version)!;
        var input = KeyLibraryEntryPrompt.Show(this, table.SelectedCustomerName!, generateValue, latest);
        if (input is null) return;
        Commit(current =>
        {
            var result = KeyLibraryEditing.AddVersion(current, selected.KeyId,
                generateValue ? KeyVaultService.GenerateKey(selected.KeyType) : input.Secret);
            return (result.Next, selected.CustomerId, result.Key);
        });
    }

    private void SetStatus(string nextStatus)
    {
        var selected = SelectedKey();
        if (MessageBox.Show(this,
            $"{table.SelectedCustomerName} · {selected.Name} · v{selected.Version}\nID {selected.KeyId:D}\n\n" +
            $"Status dauerhaft auf „{KeyLibraryTable.DescribeStatus(nextStatus)}“ setzen? " +
            "Eine spätere Reaktivierung ist ausgeschlossen. Karten, Leser und Hostsysteme bleiben unverändert.",
            Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        var key = new KeyLibraryAddress(selected.KeyId, selected.Version);
        Commit(current => (KeyLibraryEditing.SetStatus(current, key, nextStatus), selected.CustomerId, key));
    }

    private async Task RevealAsync()
    {
        if (syncing) return;
        syncing = true; groupSelection.IsEnabled = false; RefreshActions();
        var identities = Array.Empty<WindowsVaultIdentity>();
        try
        {
            RequireAuthority();
            var selected = SelectedKey();
            var group = CurrentGroup().Id;
            var path = CurrentPath();
            var file = displayedFile ?? throw new ConcurrentFileChangeException(path);
            var policy = displayedPolicy ?? throw new ConcurrentFileChangeException(path);
            var revision = catalog?.Revision ?? throw new ConcurrentFileChangeException(path);
            if (device.Access is not { CanView: true } actor)
                throw new CryptographicException("Die persönliche Freigabe für die Klartextanzeige fehlt.");
            identities = listIdentities().ToArray();
            var identity = device.RequireSelected(identities.Select(i => i.Certificate));
            var warning = selected.Status == KeyLibraryContracts.Active ? "" :
                "\n\nHistorische oder kompromittierte Version: nicht für neue produktive Konfigurationen verwenden.";
            if (MessageBox.Show(this,
                $"{table.SelectedCustomerName} · {selected.Name} · v{selected.Version}\nID {selected.KeyId:D}\n\n" +
                "Schlüsselwert im Klartext anzeigen? Die Anforderung wird lokal protokolliert. Kopien bleiben außerhalb der Bibliothek verfügbar." + warning,
                Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            string ReadAndRecord(bool copying) => KeyLibraryAuditWorkflow.ReadAndRecord(
                libraryId, group, path, trust, identity, actor, policy,
                revision, file, selected, copying, administration);
            var value = ReadAndRecord(false);
            var view = new KeyLibrarySecretViewWindow(this, selected, value, actor.CanCopy, () => ReadAndRecord(true));
            view.ShowDialog();
            view.RequireValidAccess();
            error.Text = "";
            auditStatus.Text = await KeyLibraryAuditWorkflow.TryFlushAsync(libraryId, identity);
            auditStatus.Visibility = Visibility.Visible;
        }
        catch (Exception exception)
        {
            ClearCatalog();
            status.Text = "Klartextanforderung abgewiesen. Bitte „Aktualisieren“ wählen.";
            centralStatus.Text = "Keine aktuelle Bestätigung der Zentrale.";
            auditStatus.Visibility = Visibility.Collapsed;
            error.Text = exception.Message;
        }
        finally
        {
            foreach (var item in identities) item.Certificate.Dispose();
            syncing = false; groupSelection.IsEnabled = true; RefreshActions();
        }
    }

    // ShowFor holds the shared library lease for
    // this modal window. Never acquire a second lease or run a normal sync
    // during the preview, confirmation or staging operation.
    private async Task ReviewMergeAsync()
    {
        if (syncing) return;
        syncing = true;
        groupSelection.IsEnabled = false;
        RefreshActions();
        WindowsVaultIdentity[] identities = [];
        string? temporary = null;
        var staged = false;
        try
        {
            RequireAuthority();
            var group = CurrentGroup().Id;
            var localPath = CurrentPath();
            var endpoint = endpointStore.Load() ?? throw new InvalidOperationException("Bestätigte HTTPS-Zentrale fehlt.");
            var basis = cursorStore.ReadReconciledHead() ?? throw new InvalidOperationException("Kein bestätigter gemeinsamer Ausgangsstand vorhanden.");
            var enrollment = trust.ExportPublic();
            var policy = GroupEnrollmentPackages.Validate(enrollment);
            if (basis.GroupId != group || basis.Policy != policy.Checkpoint || !policy.Policy.CustomerScopesEnabled)
                throw new InvalidOperationException("Zusammenführung benötigt den aktuellen abgeglichenen Kundenbereich.");
            identities = listIdentities().ToArray();
            var member = device.RequireSelected(identities.Select(i => i.Certificate));
            var access = KeyLibraryDisclosure.RequireMember(policy, group, member, DateTimeOffset.UtcNow);
            if (access != device.Access || !policy.Policy.People.Single(p => p.Id == access.PersonId).AllKeyLibraryCustomers)
                throw new CryptographicException("Vollständiger persönlicher Bibliothekszugang fehlt.");
            _ = KeyLibraryVaultStore.Load(localPath, trust, group, [member], requireFull: true);

            using var transport = new KeyLibraryHttpsTransport(new Uri(endpoint.HttpsOrigin), libraryId,
                endpoint.ServerCertificateSha256, member);
            var head = await transport.ReadHeadAsync();
            cursorStore.RequireNotRolledBack(head);
            if (head.LibraryId != basis.LibraryId || head.Policy != basis.Policy || head.GroupId != group ||
                head.CentralRevision < basis.CentralRevision || head.CatalogRevision < basis.CatalogRevision ||
                head.CentralRevision == basis.CentralRevision && head != basis ||
                head.CentralRevision > basis.CentralRevision && head.CatalogRevision <= basis.CatalogRevision)
                throw new CryptographicException("Zentralstand ist nicht mit der gespeicherten gemeinsamen Basis vereinbar.");
            var historicalBase = head == basis ? null : basis;
            string? historicalPath = null;
            if (historicalBase is not null)
            {
                historicalPath = KeyLibraryMergeReferenceStore.Find(localPath, historicalBase);
                if (historicalPath is null)
                {
                if (MessageBox.Show(this, $"Die Zentrale wurde seit dem letzten Abgleich weiterentwickelt.\n" +
                    $"Gemeinsame Basis: Katalog {basis.CatalogRevision}, Serverrevision {basis.CentralRevision}\n" +
                    $"Aktuelle Zentrale: Katalog {head.CatalogRevision}, Serverrevision {head.CentralRevision}\n\n" +
                    "Für eine sichere Zusammenführung wird die exakt passende verschlüsselte Kopie der gemeinsamen Basis benötigt. " +
                    "Ohne diese Datei bleiben alle Bestände unverändert.",
                    Title, MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
                var old = new OpenFileDialog { Title = "Verschlüsselte Kopie der gemeinsamen Basis auswählen",
                    Filter = "Verschlüsselte Bibliothek (*.json)|*.json", CheckFileExists = true };
                if (old.ShowDialog(this) != true) return;
                historicalPath = Path.GetFullPath(old.FileName);
                if (ConcurrentFileWriter.Capture(historicalPath).Sha256 != basis.CiphertextSha256)
                    throw new CryptographicException("Ausgewählte Basisdatei entspricht nicht dem gespeicherten Abgleichhash.");
                }
            }
            else if (!cursorStore.HasUploadBase(basis))
                throw new InvalidOperationException("Gemeinsamer Abgleichstand fehlt.");
            var extra = MessageBox.Show(this, "Weitere verschlüsselte Offline-Bibliotheken hinzufügen?\n" +
                "Ja: Dateien wählen. Nein: nur Zentralstand und lokalen Bestand vergleichen.",
                Title, MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
            if (extra == MessageBoxResult.Cancel) return;
            string[] paths = [];
            if (extra == MessageBoxResult.Yes)
            {
                var open = new OpenFileDialog { Title = "Verschlüsselte Bibliothekskopien auswählen",
                    Filter = "Verschlüsselte Bibliothek (*.json)|*.json", Multiselect = true, CheckFileExists = true };
                if (open.ShowDialog(this) != true) return;
                paths = open.FileNames.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (paths.Length > (historicalBase is null ? 6 : 5) ||
                    paths.Any(path => string.Equals(path, localPath, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(path, historicalPath, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("Maximal acht Gesamtquellen; keine doppelte lokale oder historische Basisdatei auswählen.");
            }
            var transfer = await transport.DownloadAsync(KeyLibraryDownloadAuthorization.Sign(head, member, DateTimeOffset.UtcNow));
            var claim = KeyLibrarySyncTransport.Verify(transfer, enrollment);
            if (claim.LibraryId != head.LibraryId || claim.Policy != head.Policy || claim.GroupId != group ||
                claim.ExpectedCentralRevision + 1 != head.CentralRevision ||
                claim.CatalogRevision != head.CatalogRevision || claim.NextCiphertextSha256 != head.CiphertextSha256 ||
                await transport.ReadHeadAsync() != head)
                throw new CryptographicException("Heruntergeladener Ausgangsstand stimmt nicht mit der bestätigten Zentrale überein.");
            temporary = Path.Combine(Path.GetDirectoryName(localPath)!, ".merge-review-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temporary);
            var basePath = Path.Combine(temporary, "central-base.json");
            using (var file = new FileStream(basePath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(transfer.EncryptedVault);
                file.Flush(true);
            }
            var centralId = Guid.NewGuid();
            var baseId = historicalBase is null ? centralId : Guid.NewGuid();
            var localId = Guid.NewGuid();
            var sources = new List<KeyLibraryDisasterSource>
            {
                new(centralId, basePath, enrollment, policy.Checkpoint),
                new(localId, localPath, enrollment, policy.Checkpoint)
            };
            var names = new Dictionary<Guid, string> { [centralId] = "Aktueller Zentralstand", [localId] = "Lokaler Bestand" };
            if (historicalBase is not null)
            {
                sources.Add(new(baseId, historicalPath!, enrollment, policy.Checkpoint));
                names.Add(baseId, "Gemeinsame historische Basis");
            }
            foreach (var path in paths)
            {
                var id = Guid.NewGuid();
                names.Add(id, $"Quelle {names.Count - 1} · {Path.GetFileName(path)}");
                sources.Add(new(id, path, enrollment, policy.Checkpoint));
            }
            var review = KeyLibraryDisasterAnalysis.ReviewMerge(trust, administration, group, member,
                DateTimeOffset.UtcNow, sources, head, baseId, historicalBase);
            var dialog = new KeyLibraryMergeReviewWindow(this, review, names);
            if (dialog.ShowDialog() != true) return;
            var resolved = KeyLibraryDisasterAnalysis.PreviewMerge(trust, group, member, false,
                DateTimeOffset.UtcNow, sources, head, baseId, dialog.Decisions, historicalBase);
            if (!resolved.Inventory.Sources.SequenceEqual(review.Preview.Inventory.Sources))
                throw new ConcurrentFileChangeException("Quellbestände der Zusammenführung");
            if (!resolved.CanPrepareCandidate)
            {
                centralStatus.Text = resolved.Issues.Any(i => i.Kind == KeyLibraryMergeIssueKind.DuplicateCustomerName)
                    ? "Die Auswahl ergibt doppelte Kundennamen. Bitte die Bestände erneut vergleichen und eindeutige Namen wählen. Es wurde nichts gespeichert."
                    : resolved.Issues.Length > 0
                        ? "Konflikte verbleiben. Keine Zusammenführung gespeichert."
                        : "Keine Änderungen zusammenzuführen.";
                return;
            }
            var summary = $"Neue Katalogrevision: {resolved.ProposedRevision}\n" +
                $"Ergänzungen: {resolved.AddedCustomers} Kunden, {resolved.AddedKeyVersions} Schlüsselversionen\n" +
                $"Ausdrückliche Konfliktentscheidungen: {resolved.Decisions.Length}\n\n" +
                "Zusammenführung verbindlich bestätigen? Der signierte verschlüsselte Auftrag wird dauerhaft gespeichert und zentral abgeglichen.";
            if (MessageBox.Show(this, summary, Title, MessageBoxButton.YesNo, MessageBoxImage.Warning,
                    MessageBoxResult.No) != MessageBoxResult.Yes) return;
            if (await transport.ReadHeadAsync() != head)
                throw new ConcurrentFileChangeException("Zentralstand der Zusammenführung");
            CentralGroupPolicyWorkflow.StageMergeUnderLease(libraryId, trust, administration, member,
                sources, head, baseId, resolved.ApprovalSha256(head), true, endpoint, resolved.Decisions, historicalBase);
            staged = true;
            centralStatus.Text = "Zusammenführung vorbereitet. Zentraler Abgleich ausstehend.";
        }
        catch (Exception exception)
        {
            error.Text = "Zusammenführung nicht abgeschlossen: " + exception.Message;
        }
        finally
        {
            foreach (var identity in identities) identity.Certificate.Dispose();
            if (temporary is not null)
            {
                try { Directory.Delete(temporary, recursive: true); }
                catch (IOException) { error.Text += " Verschlüsselter Prüfbestand konnte nicht entfernt werden."; }
                catch (UnauthorizedAccessException) { error.Text += " Verschlüsselter Prüfbestand konnte nicht entfernt werden."; }
            }
            syncing = false;
            UpdatePendingState();
        }
        if (staged) await SynchronizeCurrentAsync();
    }

    private async Task ExecuteAndSyncAsync(Action action)
    {
        if (syncing)
        {
            error.Text = "Zentraler Abgleich läuft. Bitte zuerst den aktuellen Revisionsstand abwarten.";
            return;
        }
        var before = displayedFile;
        if (Execute(action) && displayedFile != before)
            await SynchronizeCurrentAsync();
    }

    private async Task SynchronizeCurrentAsync()
    {
        if (syncing || groupSelection.SelectedItem is not GroupChoice group || device.Access is null) return;
        bool mergePending;
        try
        {
            CentralGroupPolicyWorkflow.RequireNoPolicyPending(libraryId);
            mergePending = CentralGroupPolicyWorkflow.PendingMerge(libraryId) is not null;
        }
        catch (Exception exception) { centralStatus.Text = exception.Message; return; }
        KeyLibrarySyncEndpoint? endpoint;
        try { endpoint = endpointStore.Load(); }
        catch (Exception exception)
        {
            centralStatus.Text = "Zentralverbindung nicht vertrauenswürdig: " + exception.Message;
            return;
        }
        if (endpoint is null)
        {
            centralStatus.Text = mergePending
                ? "Zusammenführung ausstehend. Bestätigte HTTPS-Zentrale erforderlich; keine weitere Änderung."
                : "Offline-Betrieb: Keine bestätigte HTTPS-Zentrale eingerichtet.";
            return;
        }

        auditStatus.Visibility = Visibility.Collapsed;
        centralStatus.Text = "Abgleich läuft. Noch keine zentrale Bestätigung.";
        syncing = true;
        RefreshActions();
        WindowsVaultIdentity[] identities = [];
        try
        {
            identities = listIdentities().ToArray();
            var certificate = device.RequireSelected(identities.Select(i => i.Certificate));
            if (mergePending)
            {
                centralStatus.Text = "Ausstehende Zusammenführung wird geprüft und fortgesetzt.";
                var head = await CentralGroupPolicyWorkflow.ResumeMergeUnderLeaseAsync(libraryId,
                    group.Id, trust, administration, [certificate]);
                centralStatus.Text = $"Zusammenführung zentral bestätigt · Katalogrevision {head.CatalogRevision}, Serverrevision {head.CentralRevision}";
                Execute(Refresh);
                return; // Do not run normal upload/download in the same pass.
            }
            RequireAuthority();
            var policy = trust.LoadOffline();
            var active = KeyLibraryDisclosure.RequireMember(policy, group.Id, certificate, DateTimeOffset.UtcNow);
            if (active != device.Access || policy.Policy.CustomerScopesEnabled &&
                !policy.Policy.People.Single(p => p.Id == active.PersonId).AllKeyLibraryCustomers)
                throw new CryptographicException("Persönliche Freigabe wurde geändert.");
            using var transport = new KeyLibraryHttpsTransport(
                new Uri(endpoint.HttpsOrigin), libraryId,
                endpoint.ServerCertificateSha256, certificate);
            var result = await KeyLibraryAutomaticSync.SynchronizeOnceAsync(
                transport, CurrentPath(), trust, cursorStore, group.Id, certificate,
                administration);
            centralStatus.Text = result.Outcome switch
            {
                KeyLibrarySyncOutcome.InSync =>
                    $"Zentrale bestätigt · Katalogrevision {result.Central.CatalogRevision}, Serverrevision {result.Central.CentralRevision}",
                KeyLibrarySyncOutcome.Downloaded =>
                    $"Aktueller zentraler Bestand offline übernommen · Katalogrevision {result.Central.CatalogRevision}",
                KeyLibrarySyncOutcome.Uploaded =>
                    $"Lokale Änderung zentral bestätigt · Katalogrevision {result.Central.CatalogRevision}, Serverrevision {result.Central.CentralRevision}",
                KeyLibrarySyncOutcome.Empty =>
                    "Zentrale erreichbar, aber noch keine Bibliothek vorhanden.",
                KeyLibrarySyncOutcome.AdministrationRequired =>
                    "Lokaler Stand noch nicht zentral bestätigt: gültige Verwaltungsfreigabe erforderlich.",
                KeyLibrarySyncOutcome.Conflict =>
                    "Konflikt mit der Zentrale. Unter „Abgleich und Verbindung“ die Bestände vergleichen. Es wurde nichts überschrieben.",
                _ => "Zentraler Abgleich liefert keinen eindeutigen Status."
            };
            if (result.Outcome == KeyLibrarySyncOutcome.Downloaded) Execute(Refresh);
            centralStatus.Text += await KeyLibraryAuditWorkflow.FlushAsync(libraryId, transport, certificate);
        }
        catch (HttpRequestException)
        {
            centralStatus.Text = mergePending
                ? "Zusammenführung weiterhin ausstehend. Zentralen Stand erneut prüfen; keine weitere Änderung freigegeben."
                : "Abgleich nicht bestätigt. Verbindung, Server-Fingerabdruck und Gerätefreigabe prüfen. Vor einer weiteren Änderung den zentralen Stand erneut abrufen.";
        }
        catch (TaskCanceledException)
        {
            centralStatus.Text = "Zentraler Abgleich nicht abgeschlossen (Timeout). Zentralen Stand erneut prüfen; lokaler Bestand bleibt erhalten.";
        }
        catch (ConcurrentFileChangeException)
        {
            centralStatus.Text = "Zentraler oder lokaler Revisionskonflikt. Kein automatisches Überschreiben; aktuellen Stand erneut prüfen.";
        }
        catch (CryptographicException)
        {
            centralStatus.Text = "Zentralabgleich wegen Zertifikat-, Signatur- oder Berechtigungsfehler abgewiesen. Keine zentrale Bestätigung.";
        }
        catch (Exception exception)
        {
            centralStatus.Text = "Zentralabgleich fehlgeschlagen: " + exception.Message +
                " (lokalen und zentralen Revisionsstand prüfen).";
        }
        finally
        {
            foreach (var identity in identities) identity.Certificate.Dispose();
            syncing = false;
            UpdatePendingState();
        }
    }

    private void UpdatePendingState()
    {
        try { pending = CentralGroupPolicyWorkflow.PendingMerge(libraryId) is not null; }
        catch (Exception ex) { pending = true; error.Text = ex.Message; }
        RefreshActions();
    }

    private bool Execute(Action operation)
    {
        try { error.Text = ""; operation(); return true; }
        catch (Exception ex)
        {
            error.Text = ex.Message;
            ClearCatalog();
            status.Text = "Vorgang nicht bestätigt. Bitte „Aktualisieren“ wählen und die lokale Revision prüfen.";
            centralStatus.Text = "Keine aktuelle Bestätigung der Zentrale.";
            RefreshActions();
            return false;
        }
    }
}

internal sealed record KeyLibraryEntryInput(string Name, string KeyType, string Purpose, string HostSystem, string Secret)
{
    public override string ToString() => "KeyLibraryEntryInput([REDACTED])";
}

internal sealed class KeyLibraryEntryPrompt : Window
{
    private readonly TextBox name = new() { MinWidth = 400 };
    private readonly ComboBox type = new() { ItemsSource = new[] { "DF_KEY_AES", "DF_KEY_DES", "DF_KEY_3K3DES" } };
    private readonly TextBox purpose = new();
    private readonly TextBox host = new();
    private readonly PasswordBox secret = new();
    private KeyLibraryEntryInput? result;
    private KeyLibraryEntryPrompt(Window owner, string customer, bool generateValue, KeyLibraryEntry? previous)
    {
        Owner = owner;
        Title = previous is null ? generateValue ? "Neuen Schlüssel erzeugen" : "Vorhandenen Schlüssel importieren"
            : generateValue ? "Neue Schlüsselversion erzeugen" : "Neue Schlüsselversion importieren";
        Width = 580; MaxHeight = 650; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock { Text = "Kunde · " + customer, FontSize = 17, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        if (previous is null)
        {
            panel.Children.Add(Note("Eindeutige Schlüsselbezeichnung")); panel.Children.Add(name);
            panel.Children.Add(Note("DESFire-Schlüsseltyp")); type.SelectedIndex = 0; panel.Children.Add(type);
            panel.Children.Add(Note("Verwendungszweck (z. B. PICC oder Application)")); panel.Children.Add(purpose);
            panel.Children.Add(Note("Hostsystem (z. B. SIPORT)")); panel.Children.Add(host);
        }
        else panel.Children.Add(Note($"{previous.Name} · {previous.KeyType}\nID {previous.KeyId:D}\n" +
            $"Neueste Version v{previous.Version}. Die neue Version ersetzt keine Projektbindung und löst ältere Versionen nicht automatisch ab."));
        if (!generateValue)
        {
            var instruction = Note("");
            void DescribeFormat() => instruction.Text = "Verdeckter Schlüsselwert · " +
                ((previous?.KeyType ?? type.SelectedItem as string) == "DF_KEY_3K3DES" ? "48" : "32") +
                " Hex-Zeichen ohne Leerzeichen";
            type.SelectionChanged += (_, _) => DescribeFormat();
            DescribeFormat();
            panel.Children.Add(instruction);
            panel.Children.Add(secret);
        }
        var warning = Note("Der neue Stand wird nur lokal gespeichert und ist noch nicht zentral bestätigt. Niemals echte Kundenschlüssel in einem Entwicklungs-/Testlauf verwenden.");
        panel.Children.Add(warning);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var save = new Button { Content = "Übernehmen", IsDefault = true };
        var cancel = new Button { Content = "Abbrechen", IsCancel = true };
        actions.Children.Add(save); actions.Children.Add(cancel); panel.Children.Add(actions);
        save.Click += (_, _) =>
        {
            var chosenType = previous?.KeyType ?? type.SelectedItem as string ?? "";
            var chosenName = previous?.Name ?? name.Text.Trim();
            var value = generateValue ? "" : secret.Password.Trim();
            if (string.IsNullOrWhiteSpace(chosenName) || chosenType.Length == 0)
            {
                MessageBox.Show(this, "Bitte Schlüsselbezeichnung und Typ angeben.", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!generateValue && (value.Length != (chosenType == "DF_KEY_3K3DES" ? 48 : 32) || !value.All(Uri.IsHexDigit)))
            {
                MessageBox.Show(this, "Bitte Anzahl und Format der Hex-Zeichen prüfen.", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            result = new KeyLibraryEntryInput(chosenName, chosenType, purpose.Text.Trim(), host.Text.Trim(), value);
            secret.Clear();
            DialogResult = true;
        };
        cancel.Click += (_, _) => DialogResult = false;
        Closed += (_, _) => secret.Clear();
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    internal static KeyLibraryEntryInput? Show(Window owner, string customer, bool generateValue, KeyLibraryEntry? previous)
    {
        var dialog = new KeyLibraryEntryPrompt(owner, customer, generateValue, previous);
        return dialog.ShowDialog() == true ? dialog.result : null;
    }

    private static TextBlock Note(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 5) };
}

internal sealed class KeyLibrarySecretViewWindow : Window
{
    private bool copyFailed;

    internal void RequireValidAccess()
    {
        if (copyFailed)
            throw new CryptographicException("Kopie nicht bestätigt. Bitte den aktuellen Zugang erneut prüfen.");
    }

    internal KeyLibrarySecretViewWindow(Window owner, KeyLibraryEntry key, string value,
        bool allowCopy, Func<string> verifyCopy)
    {
        Owner = owner;
        Title = $"Schlüsselwert · {key.Name} · v{key.Version}";
        Width = 580; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock { Text = "Sichtbarer Geheimwert – nur für berechtigte Personen. Eine Kopie in der Zwischenablage bleibt möglicherweise auch nach dem Schließen erhalten. Keine automatische Änderung an Karten, Lesern oder SIPORT.", TextWrapping = TextWrapping.Wrap });
        var display = new TextBlock { Name = "VisibleSecret", Text = value, FontFamily = new FontFamily("Consolas"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 12) };
        panel.Children.Add(display);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var copy = new Button { Content = "Für Hostkonfiguration kopieren" };
        copy.IsEnabled = allowCopy;
        var result = new TextBlock { Name = "CopyStatus", TextWrapping = TextWrapping.Wrap,
            Text = allowCopy ? "" : "Ihre Freigabe erlaubt das Anzeigen, aber kein Kopieren." };
        panel.Children.Add(result);
        copy.Click += (_, _) =>
        {
            if (!allowCopy || !copy.IsEnabled) return;
            try
            {
                var verified = verifyCopy();
                Clipboard.SetText(verified);
                result.Text = "Kopiert. Bitte die Zwischenablage nach der Verwendung leeren.";
            }
            catch (Exception)
            {
                copyFailed = true;
                display.Text = "";
                copy.IsEnabled = false;
                result.Foreground = Brushes.Firebrick;
                result.Text = "Kopieren nicht bestätigt. Bitte die Zwischenablage prüfen, das Fenster schließen und die Bibliothek aktualisieren.";
            }
        };
        var close = new Button { Content = "Schließen", IsCancel = true };
        close.Click += (_, _) => Close();
        actions.Children.Add(copy); actions.Children.Add(close); panel.Children.Add(actions);
        Closed += (_, _) => display.Text = "";
        Content = panel;
    }
}
