using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.App;

/// <summary>
/// One Studio editor dialog for exact, key-free assignments. It opens an already
/// authorized local encrypted library on demand, and retains metadata only.
/// No user-entered secret or decrypted library payload is stored in the project.
/// </summary>
internal sealed class KeyLibraryAssignmentWindow : Window
{
    private const string VaultSuffix = ".key-library.vault.json";
    internal sealed record VaultChoice(Guid LibraryId, string GroupId, string Path)
    {
        public string? GroupName { get; init; }
        public bool RegistrationOnly { get; init; }
        public string ShortLabel => $"{GroupName ?? GroupId} · Bibliothek {LibraryId.ToString("N")[..8]}" +
            (RegistrationOnly ? " · nur registriert" : "");
        public string Label => (GroupName is null ? $"{GroupId} · {LibraryId:D}"
            : $"{GroupName} · {LibraryId:D} · {GroupId}") + (RegistrationOnly ? " · nur registriert" : "");

        internal bool HasLocalAdministration(string directory) => File.Exists(System.IO.Path.Combine(
            directory, "Administrations", LibraryId.ToString("N") + ".admin.bin"));

        internal OfflineGroupTrustStore Trust(string directory) => new(
            System.IO.Path.Combine(directory, LibraryId.ToString("N") + ".trust.bin"),
            LibraryId, new WindowsGroupTrustProtection(LibraryId));

        internal bool ConfigureCentral(Window owner, string directory, KeyLibraryDevicePicker picker,
            Func<IReadOnlyList<WindowsVaultIdentity>> listIdentities)
        {
            using var lease = CentralGroupPolicyWorkflow.Acquire(LibraryId);
            var expectedAccess = picker.Access ?? throw new InvalidOperationException("Bitte den persönlichen Zugang wählen.");
            var expectedPolicy = picker.Checkpoint;
            void RequireSameAccess()
            {
                CentralGroupPolicyWorkflow.RequireNoPending(LibraryId);
                var policy = Trust(directory).LoadOffline();
                var identities = listIdentities();
                try
                {
                    var certificate = picker.RequireSelected(identities.Select(i => i.Certificate));
                    if (policy.Checkpoint != expectedPolicy ||
                        KeyLibraryDisclosure.RequireMember(policy, GroupId, certificate, DateTimeOffset.UtcNow) != expectedAccess)
                        throw new CryptographicException("Freigabe geändert. Bitte die Bibliothek aktualisieren.");
                }
                finally { foreach (var identity in identities) identity.Certificate.Dispose(); }
            }

            RequireSameAccess();
            var store = new KeyLibrarySyncEndpointStore(KeyLibrarySyncEndpointStore.DefaultPath(LibraryId),
                LibraryId, new WindowsGroupTrustProtection(LibraryId, syncState: true));
            var current = store.Load(out var opened);
            var proposed = KeyLibraryConnectionFields.Prompt(owner, LibraryId, Label, current);
            if (proposed is null) return false;
            RequireSameAccess();
            store.Save(proposed, opened);
            return true;
        }

        // Browsing and project assignment must use the same selected device for
        // synchronization and decryption. Return metadata only, never the payload.
        internal async Task<MemberView?> OpenAsync(string directory, KeyLibraryDevicePicker picker,
            Func<IReadOnlyList<WindowsVaultIdentity>> listIdentities, string? preferredDevice)
        {
            using var lease = CentralGroupPolicyWorkflow.Acquire(LibraryId);
            var trust = Trust(directory);
            var identities = listIdentities();
            try
            {
                var certificates = identities.Select(i => i.Certificate).ToArray();
                var pending = CentralGroupPolicyWorkflow.Pending(LibraryId);
                var previous = trust.LoadOffline();
                picker.Bind(previous, GroupId, certificates, requireFull: false,
                    pending?.PendingDeviceFingerprint ?? preferredDevice);
                if (picker.Items.Count == 0)
                    throw new CryptographicException("Kein aktives persönliches Gerät für diese Gruppe. Bitte die Freigabe mit der Hauptverwaltung prüfen.");
                if (picker.Access is not { } selected) return null;
                if (RegistrationOnly)
                {
                    CentralGroupPolicyWorkflow.RequireNoPending(LibraryId);
                    return null;
                }
                var certificate = picker.RequireSelected(certificates);
                var result = await CentralGroupPolicyWorkflow.RefreshMemberAsync(LibraryId,
                    GroupId, trust, [certificate], allowPolicyAdoption: !HasLocalAdministration(directory));
                CentralGroupPolicyWorkflow.RequireNoPending(LibraryId);
                var policy = trust.LoadOffline();
                var current = KeyLibraryDisclosure.RequireMember(policy, GroupId, certificate, DateTimeOffset.UtcNow);
                if (current.PersonId != selected.PersonId || current.DeviceFingerprint != selected.DeviceFingerprint)
                    throw new CryptographicException("Persönlicher Zugang wurde geändert. Bitte aktualisieren.");
                var file = ConcurrentFileWriter.Capture(Path);
                if (!file.Exists)
                    throw new InvalidOperationException("Noch kein Offline-Bestand für diese Gruppe. Verbindung und Schlüsselgruppe prüfen.");
                var opened = KeyLibraryVaultStore.Load(Path, trust, GroupId, [certificate]);
                KeyLibraryVault.Validate(opened);
                if (ConcurrentFileWriter.Capture(Path) != file || trust.LoadOffline().Checkpoint != policy.Checkpoint)
                    throw new ConcurrentFileChangeException(Path);
                // The sync may have adopted a newer signed policy.
                if (previous.Checkpoint != policy.Checkpoint)
                    picker.Bind(policy, GroupId, certificates, requireFull: false, current.DeviceFingerprint);
                if (picker.Access != current) throw new CryptographicException("Persönlichen Zugang erneut prüfen.");
                var person = policy.Policy.People.Single(p => p.Id == current.PersonId);
                return new(opened.Catalog, file, policy.Checkpoint, current, person.Name, result);
            }
            finally { foreach (var identity in identities) identity.Certificate.Dispose(); }
        }
    }

    internal sealed record MemberView(KeyLibrarySnapshot Catalog, FileRevision File,
        GroupPolicyCheckpoint Policy, KeyLibraryDisclosureAccess Access, string Person, string Sync);
    private sealed record KeyChoice(KeyLibraryEntry Entry, string CustomerName)
    {
        public KeyLibraryAddress Address => new(Entry.KeyId, Entry.Version);
        public string Label => $"{CustomerName} · {Entry.Name} · v{Entry.Version} · {Entry.KeyId.ToString("N")[..8]}";
        public string Details => $"Kunde {Entry.CustomerId:D} · Schlüssel {Entry.KeyId:D} · Version {Entry.Version}";
        public bool Matches(string query) => Label.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            Details.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            Entry.KeyId.ToString("N").Contains(query, StringComparison.OrdinalIgnoreCase) ||
            Entry.CustomerId.ToString("N").Contains(query, StringComparison.OrdinalIgnoreCase);
    }
    private sealed record SlotPicker(string Slot, string Type, string Caption, ApplicationKeyUsage? Usage, ComboBox Selection,
        TextBlock Hint, KeyChoice[] Available, ProjectKeyLibraryBinding? Pinned);
    private sealed record ReviewedSlot(string Slot, KeyLibraryAddress Address, Guid CustomerId);

    private readonly TextBox search = new() { Name = "AssignmentSearch", VerticalContentAlignment = VerticalAlignment.Center };
    private readonly Button resetSearch = new() { Content = "Filter löschen" };
    private readonly Button nextOpen = new() { Content = "Zum nächsten offenen Platz" };
    private readonly Button reload = new() { Content = "Neu laden", ToolTip = "Bibliothek erneut prüfen. Ungespeicherte Auswahlen werden verworfen." };
    private readonly Button setup = new() { Content = "Zugang einrichten", Visibility = Visibility.Collapsed };
    private readonly Button review = new() { Content = "Auswahl prüfen", IsEnabled = false };
    private readonly Button back = new() { Content = "Auswahl bearbeiten", Visibility = Visibility.Collapsed };
    private readonly CheckBox confirm = new() { Name = "ConfirmAssignment", Visibility = Visibility.Collapsed };
    private readonly DockPanel filter = new() { Visibility = Visibility.Collapsed };
    private readonly StackPanel options = new();
    private readonly StackPanel summary = new() { Name = "AssignmentReview", Visibility = Visibility.Collapsed };
    private readonly ScrollViewer scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly TextBlock heading = new() { FontWeight = FontWeights.SemiBold, FontSize = 17, TextWrapping = TextWrapping.Wrap };
    private ReviewedSlot[]? reviewed;
    private bool reviewNeedsConfirmation;
    private bool filtering;
    internal bool SetupRequested { get; private set; }

    private readonly ProjectDefinition project;
    private readonly ProfileLibrary profiles;
    private readonly string trustDirectory;
    private readonly ComboBox vaults = new() { Name = "AssignmentSource", DisplayMemberPath = nameof(VaultChoice.ShortLabel) };
    private readonly KeyLibraryDevicePicker device = new();
    private readonly Func<IReadOnlyList<WindowsVaultIdentity>> listIdentities;
    private readonly Func<VaultChoice[]> projectSources;
    private readonly StackPanel slotsPanel = new();
    private readonly TextBlock status = new() { Name = "AssignmentStatus", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray };
    private readonly Button accept = new() { Content = "Schlüsselzuordnung übernehmen", IsEnabled = false };
    private readonly List<SlotPicker> pickers = [];
    private KeyLibrarySnapshot? catalog;
    private FileRevision? catalogFile;
    private GroupPolicyCheckpoint? catalogPolicy;
    private string? catalogDevice;
    private bool syncing;
    private readonly Button configureCentral = new() { Content = "Zentralverbindung einmalig einrichten", IsEnabled = false, Margin = new Thickness(0, 4, 0, 4) };
    private readonly TextBlock syncInfo = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray };

    internal KeyLibrarySnapshot? SelectedCatalog { get; private set; }
    internal Guid SelectedCustomerId { get; private set; }
    internal ProjectKeyLibraryBinding[]? SelectedBindings { get; private set; }

    internal KeyLibraryAssignmentWindow(Window owner, ProjectDefinition draft,
        ProfileLibrary library, string localTrustDirectory, Func<VaultChoice[]>? discoverSources = null,
        Func<IReadOnlyList<WindowsVaultIdentity>>? identities = null)
    {
        Owner = owner;
        project = draft;
        profiles = library;
        trustDirectory = localTrustDirectory;
        listIdentities = identities ?? WindowsVaultIdentityService.List;
        projectSources = discoverSources ?? (() => IncludeRegistrations(trustDirectory, DiscoverLocalVaults(), listIdentities, false));
        Title = "Schlüssel aus Bibliothek zuordnen";
        Width = Math.Min(960, SystemParameters.WorkArea.Width);
        Height = Math.Min(760, SystemParameters.WorkArea.Height);
        MinWidth = 680;
        MinHeight = 460;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        Background = (Brush)FindResource("PageBrush");
        var root = new DockPanel { Margin = new Thickness(16, 10, 16, 12) };
        var top = new StackPanel();
        top.Children.Add(heading);
        options.Children.Add(device.GroupBar(vaults));
        options.Children.Add(new ScrollViewer { Content = syncInfo, MaxHeight = 46, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        configureCentral.Click += async (_, _) => await ConfigureCentralAsync();
        reload.Click += async (_, _) => await LoadSelectedVaultAsync(device.Access?.DeviceFingerprint);
        var advanced = new Expander { Header = "Erweitert · Zentralverbindung", Content = configureCentral,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) };
        var tools = new DockPanel();
        reload.SetResourceReference(StyleProperty, "CompactButton");
        DockPanel.SetDock(reload, Dock.Right);
        tools.Children.Add(reload);
        tools.Children.Add(advanced);
        options.Children.Add(tools);
        System.Windows.Automation.AutomationProperties.SetName(search, "Kunde, Schlüsselname oder ID suchen");
        search.ToolTip = "Filtert passende Versionen. Eine bestehende Auswahl bleibt sichtbar.";
        filter.Children.Add(new TextBlock { Text = "Kunde, Name oder ID", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4) });
        foreach (var button in new[] { nextOpen, resetSearch })
        {
            button.SetResourceReference(StyleProperty, "CompactButton");
            DockPanel.SetDock(button, Dock.Right);
            filter.Children.Add(button);
        }
        filter.Children.Add(search);
        search.TextChanged += (_, _) => FilterChoices();
        resetSearch.Click += (_, _) => { search.Clear(); search.Focus(); };
        nextOpen.Click += (_, _) =>
        {
            if (pickers.FirstOrDefault(p => p.Selection.SelectedItem is null) is not { } missing) return;
            missing.Selection.BringIntoView();
            missing.Selection.Focus();
        };
        options.Children.Add(filter);
        top.Children.Add(options);
        DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);

        var bottom = new StackPanel();
        bottom.Children.Add(new ScrollViewer { Content = status, MaxHeight = 68, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        System.Windows.Automation.AutomationProperties.SetLiveSetting(status, System.Windows.Automation.AutomationLiveSetting.Polite);
        bottom.Children.Add(confirm);
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 5, 0, 0) };
        var cancel = new Button { Content = "Abbrechen", IsCancel = true };
        setup.Click += (_, _) => { SetupRequested = true; DialogResult = false; };
        back.Click += (_, _) => ReturnToChoices();
        review.Click += (_, _) => ShowReview();
        confirm.Checked += (_, _) => RefreshReadyState();
        confirm.Unchecked += (_, _) => RefreshReadyState();
        accept.Click += (_, _) =>
        {
            try { CommitAssignment(); }
            catch (Exception ex) { ShowError(ex); }
        };
        foreach (var button in new[] { setup, back, review, accept, cancel })
            buttons.Children.Add(button);
        review.SetResourceReference(StyleProperty, "PrimaryButton");
        accept.SetResourceReference(StyleProperty, "PrimaryButton");
        bottom.Children.Add(buttons);
        DockPanel.SetDock(bottom, Dock.Bottom); root.Children.Add(bottom);
        var body = new StackPanel { Children = { slotsPanel, summary } };
        scroll.Content = body;
        root.Children.Add(scroll);
        Content = root;

        Closing += (_, e) => { if (syncing) e.Cancel = true; };
        vaults.SelectionChanged += async (_, _) => await LoadSelectedVaultAsync();
        device.DeviceChanged += async () => await LoadSelectedVaultAsync(device.Access?.DeviceFingerprint);
        MainWindow.InitializeAutomationContract(this, "LibraryAssignment");
        ReturnToChoices();
        var sources = projectSources();
        if (sources.GroupBy(s => s.ShortLabel, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
            vaults.DisplayMemberPath = nameof(VaultChoice.Label);
        vaults.ItemsSource = sources;
        if (vaults.Items.Count == 1) vaults.SelectedIndex = 0;
        else
        {
            reload.IsEnabled = false;
            if (vaults.Items.Count == 0)
            {
                setup.Visibility = Visibility.Visible;
                status.Text = "Noch keine Bibliothek verfügbar. Unter „Mein Zugang“ die Gruppe und in der Schlüsselbibliothek den verschlüsselten Bestand prüfen. Der Entwurf bleibt geöffnet.";
            }
            else status.Text = "Bitte die Bibliothek und die freigegebene Gruppe wählen.";
        }
    }

    internal static VaultChoice[] DiscoverAvailableVaults(string localTrustDirectory, bool includeUnconfigured = false) =>
        IncludeRegistrations(localTrustDirectory, DiscoverLocalVaults(), WindowsVaultIdentityService.List, includeUnconfigured);

    // Registration alone is a starting point for the browser. It must not
    // change the project editor, station source selection or unlock path.
    internal static VaultChoice[] IncludeRegistrations(string localTrustDirectory, IEnumerable<VaultChoice> local,
        Func<IReadOnlyList<WindowsVaultIdentity>> listIdentities, bool includeUnconfigured)
    {
        var choices = local.ToList();
        if (!Directory.Exists(localTrustDirectory)) return choices.ToArray();
        var identities = listIdentities();
        try
        {
            bool HasAccess(VerifiedGroupPolicy policy, string group)
            {
                foreach (var identity in identities)
                {
                    try
                    {
                        KeyLibraryDisclosure.RequireMember(policy, group, identity.Certificate, DateTimeOffset.UtcNow);
                        return true;
                    }
                    catch (CryptographicException) { }
                }
                return false;
            }
            foreach (var file in Directory.EnumerateFiles(localTrustDirectory, "*.trust.bin"))
            {
                var name = Path.GetFileName(file)[..^".trust.bin".Length];
                if (!Guid.TryParseExact(name, "N", out var id)) continue;
                try
                {
                    var verified = new OfflineGroupTrustStore(file, id,
                        new WindowsGroupTrustProtection(id)).LoadOffline();
                    var policy = verified.Policy;
                    if (policy.Version != 2) continue;
                    // Label local sources only from the verified directory. A name
                    // never replaces either stable identifier for lookup.
                    for (int i = 0; i < choices.Count; i++)
                    {
                        var choice = choices[i];
                        if (choice.LibraryId != id) continue;
                        var nameOfGroup = policy.Groups.SingleOrDefault(g => g.Id == choice.GroupId)?.Name;
                        choices[i] = choice with { GroupName = nameOfGroup };
                    }
                    var registrationOnly = CentralGroupPolicyWorkflow.Endpoint(id) is null;
                    if (registrationOnly && (!includeUnconfigured || choices.Any(c => c.LibraryId == id))) continue;
                    foreach (var group in policy.Groups)
                    {
                        if (choices.Any(v => v.LibraryId == id && v.GroupId == group.Id) || !HasAccess(verified, group.Id)) continue;
                        choices.Add(new(id, group.Id, KeyLibraryVaultStore.DefaultPath(id, group.Id))
                            { GroupName = group.Name, RegistrationOnly = registrationOnly });
                    }
                }
                catch (Exception exception) when (exception is IOException or CryptographicException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
                {
                    // An invalid optional registration is not a selectable
                    // central source. Existing offline choices are unaffected.
                }
            }
        }
        finally { foreach (var identity in identities) identity.Certificate.Dispose(); }
        return choices.OrderBy(c => c.LibraryId).ThenBy(c => c.GroupId, StringComparer.Ordinal).ToArray();
    }

    private static VaultChoice[] DiscoverLocalVaults()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SieEncode", "KeyLibrary");
        if (!Directory.Exists(root)) return [];
        var choices = new List<VaultChoice>();
        foreach (var directory in Directory.EnumerateDirectories(root))
        {
            if (!Guid.TryParseExact(Path.GetFileName(directory), "N", out var libraryId))
                continue;
            foreach (var path in Directory.EnumerateFiles(directory, "*" + VaultSuffix, SearchOption.TopDirectoryOnly))
            {
                var filename = Path.GetFileName(path);
                var groupId = filename[..^VaultSuffix.Length];
                try
                {
                    if (string.Equals(Path.GetFullPath(path), KeyLibraryVaultStore.DefaultPath(libraryId, groupId),
                        StringComparison.OrdinalIgnoreCase))
                        choices.Add(new VaultChoice(libraryId, groupId, path));
                }
                catch (ArgumentException) { /* unrelated files are not library vaults */ }
            }
        }
        return choices.OrderBy(choice => choice.LibraryId).ThenBy(choice => choice.GroupId, StringComparer.Ordinal).ToArray();
    }

    private async Task LoadSelectedVaultAsync(string? preferredDevice = null)
    {
        if (syncing) return;
        catalog = null;
        catalogFile = null; catalogPolicy = null; catalogDevice = null;
        pickers.Clear();
        slotsPanel.Children.Clear();
        device.ClearDevices();
        filter.Visibility = Visibility.Collapsed;
        search.Clear();
        ReturnToChoices();
        status.Text = syncInfo.Text = "";
        reload.IsEnabled = configureCentral.IsEnabled = false;
        vaults.ToolTip = (vaults.SelectedItem as VaultChoice)?.Label;
        if (vaults.SelectedItem is not VaultChoice choice) return;
        syncing = true;
        vaults.IsEnabled = device.IsEnabled = configureCentral.IsEnabled = false;
        syncInfo.Text = "Schlüsselbibliothek wird geprüft …";
        try
        {
            var view = await choice.OpenAsync(trustDirectory, device, listIdentities, preferredDevice);
            if (view is null)
            {
                syncInfo.Text = "Bitte den persönlichen Zugang wählen. Es gelten nur die Freigaben dieses Geräts.";
                return;
            }
            catalog = view.Catalog;
            catalogFile = view.File;
            catalogPolicy = view.Policy;
            catalogDevice = view.Access.DeviceFingerprint;
            syncInfo.Text = $"{view.Person} · Katalog {catalog.Revision}   |   {view.Sync}";

            BuildChoices(view.Catalog);
            MainWindow.InitializeAutomationContract(this, "LibraryAssignment");
        }
        catch (Exception ex)
        {
            catalog = null;
            pickers.Clear();
            slotsPanel.Children.Clear();
            syncInfo.Text = "Kein neuer Zentralstand bestätigt.";
            ShowError(ex);
        }
        finally
        {
            syncing = false;
            vaults.IsEnabled = device.IsEnabled = reload.IsEnabled = true;
            configureCentral.IsEnabled = device.Access is not null;
            if (catalog is not null) RefreshReadyState();
        }
    }

    private async Task ConfigureCentralAsync()
    {
        if (syncing || vaults.SelectedItem is not VaultChoice choice) return;
        try
        {
            if (choice.ConfigureCentral(this, trustDirectory, device, listIdentities))
                await LoadSelectedVaultAsync(device.Access?.DeviceFingerprint);
        }
        catch (Exception exception) { ShowError(exception); }
    }

    internal static string DescribeSlot(string slot) => slot.Split('/') switch
    {
        ["transport", "picc"] => "Karte · bisheriger Transportschlüssel (PICC)",
        ["productive", "picc"] => "Karte · Zielschlüssel (PICC)",
        ["transport", "application", var type] => $"Anwendungen · bisheriger Transportschlüssel ({ShortType(type)})",
        ["productive", "application", var aid, var number] => $"Anwendung {aid} · Zielschlüssel Nr. {number}",
        _ => slot
    };

    private static string ShortType(string value) => value.Replace("DF_KEY_", "", StringComparison.Ordinal);

    private void BuildChoices(KeyLibrarySnapshot snapshot)
    {
        var required = ProjectKeyLibraryResolution.RequiredSlots(project, profiles);
        var usage = CardOperationMode.SelectApplications(profiles.Compose(project.Profiles.Base, project.Profiles.Customers), project)
            .SelectMany(app => Enumerable.Range(0, app.KeyCount).Select(number => new
            {
                Slot = ProjectKeyLibraryResolution.ProductiveApplication(app.Id, number),
                Caption = $"{app.Name} · {ProfileValidator.NormalizeAid(app.Id)} · Nr. {number}",
                Rights = ApplicationKeyUsage.For(app, number)
            })).ToDictionary(item => item.Slot, StringComparer.Ordinal);
        var duplicates = snapshot.Customers.GroupBy(c => c.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(same => same.Count() > 1).Select(c => c.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = snapshot.Customers.ToDictionary(c => c.CustomerId, c => duplicates.Contains(c.Name.Trim())
            ? $"{c.Name} ({c.CustomerId:D})" : c.Name);
        var versions = snapshot.Keys.Where(k => k.Status == KeyLibraryContracts.Active)
            .Select(k => new KeyChoice(k, names.GetValueOrDefault(k.CustomerId, $"Kunde {k.CustomerId:D}")))
            .OrderBy(k => k.CustomerName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(k => k.Entry.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(k => k.Entry.KeyId).ThenByDescending(k => k.Entry.Version)
            .GroupBy(k => k.Entry.KeyType).ToDictionary(group => group.Key, group => group.ToArray());
        var previous = project.Project.KeyLibrary;
        foreach (var group in required.GroupBy(pair => pair.Key.StartsWith("transport/", StringComparison.Ordinal)))
        {
            var title = group.Key ? "Vor dem Lauf · bisherige Schlüssel" : "Nach dem Lauf · Zielschlüssel";
            var hint = group.Key
                ? "Wählen Sie die Version, die jetzt auf der Karte bzw. in der Anwendung gilt."
                : "Diese Version soll nach der Einrichtung gelten. Die Auswahl allein verändert keine Karte.";
            var panel = new StackPanel();
            panel.Children.Add(Note(hint));
            slotsPanel.Children.Add(new GroupBox { Header = title, Content = panel });
            foreach (var (slot, type) in group)
            {
                var application = usage.GetValueOrDefault(slot);
                var caption = application?.Caption ?? (slot.StartsWith("transport/application/", StringComparison.Ordinal)
                    ? "Anwendungen · bisheriger Transportschlüssel" : DescribeSlot(slot));
                var available = versions.GetValueOrDefault(type, []);
                var picker = new ComboBox
                {
                    Tag = slot, ItemsSource = available, DisplayMemberPath = nameof(KeyChoice.Label),
                    SelectedValuePath = nameof(KeyChoice.Address), IsSynchronizedWithCurrentItem = false,
                    VerticalAlignment = VerticalAlignment.Center, MaxDropDownHeight = 310
                };
                var pinned = previous?.Bindings.SingleOrDefault(binding => binding.Slot == slot);
                if (pinned is not null && previous!.LibraryId == snapshot.LibraryId)
                    picker.SelectedItem = available.SingleOrDefault(k => k.Address == pinned.Key &&
                        k.Entry.CustomerId == (pinned.CustomerId ?? previous.CustomerId));
                System.Windows.Automation.AutomationProperties.SetName(picker, caption + " · " + ShortType(type));
                if (application is not null)
                    System.Windows.Automation.AutomationProperties.SetHelpText(picker, application.Rights.Summary);
                var detail = Note("");
                var row = new Grid { Margin = new Thickness(0, 3, 0, 2) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.39, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.61, GridUnitType.Star) });
                var role = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 8, 0) };
                role.Children.Add(new TextBlock { Text = caption, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
                role.Children.Add(new TextBlock
                {
                    Text = application is null ? ShortType(type) : $"{ShortType(type)} · {application.Rights.Summary}",
                    TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray
                });
                if (application?.Rights.Files.Length > 0)
                    role.Children.Add(new Expander { Header = "Rechte je Datei", Content = Note(application.Rights.Files) });
                row.Children.Add(role);
                var selection = new StackPanel { Children = { picker, detail } };
                Grid.SetColumn(selection, 1);
                row.Children.Add(selection);
                panel.Children.Add(row);
                pickers.Add(new(slot, type, caption, application?.Rights, picker, detail, available, pinned));
                picker.SelectionChanged += (_, _) =>
                {
                    if (filtering) return;
                    if (reviewed is not null) ReturnToChoices();
                    RefreshReadyState();
                };
            }
        }
        filter.Visibility = Visibility.Visible;
        resetSearch.IsEnabled = false;
    }

    private void FilterChoices()
    {
        if (syncing || catalog is null || reviewed is not null) return;
        var query = search.Text.Trim();
        filtering = true;
        try
        {
            var matches = new Dictionary<string, KeyChoice[]>();
            foreach (var slot in pickers)
            {
                if (!matches.TryGetValue(slot.Type, out var filtered))
                    matches[slot.Type] = filtered = query.Length == 0 ? slot.Available :
                        slot.Available.Where(k => k.Matches(query)).ToArray();
                var current = slot.Selection.SelectedItem as KeyChoice;
                slot.Selection.ItemsSource = current is not null && !current.Matches(query)
                    ? new[] { current }.Concat(filtered).ToArray() : filtered;
                slot.Selection.SelectedItem = current;
            }
        }
        finally { filtering = false; }
        resetSearch.IsEnabled = query.Length > 0;
        RefreshReadyState();
    }

    private void ReturnToChoices()
    {
        reviewed = null;
        reviewNeedsConfirmation = false;
        confirm.IsChecked = false;
        confirm.Visibility = back.Visibility = accept.Visibility = summary.Visibility = Visibility.Collapsed;
        summary.Children.Clear();
        heading.Text = "1 · Schlüssel für die Karte wählen";
        slotsPanel.Visibility = options.Visibility = review.Visibility = Visibility.Visible;
        scroll.ScrollToTop();
        RefreshReadyState();
    }

    private bool IsOriginal(SlotPicker slot, KeyChoice key) =>
        project.Project.KeyLibrary is { } previous && previous.LibraryId == catalog?.LibraryId &&
        slot.Pinned is { } pin && pin.Key == key.Address && (pin.CustomerId ?? previous.CustomerId) == key.Entry.CustomerId;

    private void ShowReview()
    {
        if (syncing || catalog is null || pickers.Count == 0 || !review.IsEnabled ||
            pickers.Any(p => p.Selection.SelectedItem is not KeyChoice)) return;
        var rows = pickers.Select(p => (Slot: p, Key: (KeyChoice)p.Selection.SelectedItem)).ToArray();
        reviewed = rows.Select(r => new ReviewedSlot(r.Slot.Slot, r.Key.Address, r.Key.Entry.CustomerId)).ToArray();
        var mixed = rows.Select(r => r.Key.Entry.CustomerId).Distinct().Count() > 1;
        var changed = project.Project.KeyLibrary is { } previous &&
            (previous.Bindings.Length != rows.Length || rows.Any(r => !IsOriginal(r.Slot, r.Key)));
        heading.Text = "2 · Zuordnung prüfen";
        slotsPanel.Visibility = options.Visibility = review.Visibility = Visibility.Collapsed;
        summary.Children.Clear();
        if (vaults.SelectedItem is VaultChoice source)
        {
            summary.Children.Add(Note($"{project.Project.Name} · Gruppe {source.GroupName ?? source.GroupId}\n{device.SelectedLabel}"));
            summary.Children.Add(new Expander { Header = "Bibliothek und Gerät prüfen",
                Content = Note($"{source.Label}\nGerät {catalogDevice}\n{syncInfo.Text}") });
        }
        if (changed) summary.Children.Add(Note("Die bisherige Zuordnung wird beim Übernehmen im Entwurf ersetzt. Änderungen werden erst beim Speichern in die Projektdatei geschrieben."));
        foreach (var group in rows.GroupBy(r => r.Slot.Slot.StartsWith("transport/", StringComparison.Ordinal)))
        {
            var body = new StackPanel();
            summary.Children.Add(new GroupBox { Header = group.Key ? "Vor dem Lauf" : "Nach dem Lauf", Content = body });
            foreach (var (slot, key) in group)
            {
                var title = Note($"{slot.Caption} · {ShortType(slot.Type)}");
                title.FontWeight = FontWeights.SemiBold;
                body.Children.Add(title);
                body.Children.Add(new TextBlock { Text = $"{key.CustomerName} · {key.Entry.Name} · Version {key.Entry.Version}",
                    TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DarkSlateGray });
                var details = key.Details;
                if (slot.Usage is { } usage)
                {
                    body.Children.Add(Note(usage.Summary));
                    if (usage.Files.Length != 0) details += "\n" + usage.Files;
                }
                if (slot.Pinned is { } pin && !IsOriginal(slot, key))
                {
                    var existing = project.Project.KeyLibrary!;
                    body.Children.Add(Note($"Geändert · bisher Version {pin.Key.Version}. Alte und neue IDs vergleichen."));
                    details += $"\nBisher: Bibliothek {existing.LibraryId:D} · Kunde {pin.CustomerId ?? existing.CustomerId:D} · Schlüssel {pin.Key.KeyId:D} · Version {pin.Key.Version}";
                }
                body.Children.Add(new Expander { Header = slot.Usage is null ? "Vollständige IDs" : "Vollständige IDs und Dateirechte",
                    Margin = new Thickness(0, 0, 0, 4), Content = Note(details) });
            }
        }
        if (project.Project.KeyLibrary is { } old)
        {
            foreach (var removed in old.Bindings.Where(item => rows.All(r => r.Slot.Slot != item.Slot)))
                summary.Children.Add(Note($"Entfällt · {DescribeSlot(removed.Slot)} · {removed.Key.KeyId:D} · Version {removed.Key.Version}"));
        }
        back.Visibility = accept.Visibility = summary.Visibility = Visibility.Visible;
        confirm.Content = Note(mixed && changed ? "Ich habe die Änderungen und die Zuordnung zu mehreren Kunden geprüft."
            : mixed ? "Ich habe die Zuordnung zu mehreren Kunden geprüft."
            : "Ich habe die Änderung der bisherigen Zuordnung geprüft.");
        confirm.IsChecked = false;
        reviewNeedsConfirmation = mixed || changed;
        confirm.Visibility = reviewNeedsConfirmation ? Visibility.Visible : Visibility.Collapsed;
        scroll.ScrollToTop();
        RefreshReadyState();
        MainWindow.InitializeAutomationContract(this, "LibraryAssignment");
    }

    private void RefreshReadyState()
    {
        var choices = pickers.Select(p => p.Selection.SelectedItem).OfType<KeyChoice>().ToArray();
        var missing = pickers.Count - choices.Length;
        var customers = choices.Select(c => c.Entry.CustomerId).Distinct().Count();
        var ready = !syncing && catalog is not null && pickers.Count > 0 && missing == 0;
        var checking = reviewed is not null;
        nextOpen.IsEnabled = !syncing && missing > 0;
        review.IsEnabled = ready && !checking;
        accept.IsEnabled = ready && checking && (!reviewNeedsConfirmation || confirm.IsChecked == true);
        if (catalog is null) { status.Text = ""; return; }
        foreach (var slot in pickers)
        {
            var key = slot.Selection.SelectedItem as KeyChoice;
            var hint = key is not null
                ? !key.Matches(search.Text.Trim()) ? "Auswahl bleibt trotz Filter erhalten." : ""
                : slot.Available.Length == 0 ? $"Keine aktive Version für {ShortType(slot.Type)}. Freigabe und Schlüsseltyp prüfen."
                : slot.Selection.Items.Count == 0 ? "Kein Treffer. Filter ändern oder löschen."
                : slot.Pinned is not null ? "Bisherige Version hier nicht verfügbar. Bitte neu zuordnen." : "Bitte eine Version wählen.";
            slot.Selection.ToolTip = key?.Details ?? hint;
            slot.Hint.Text = hint;
            slot.Hint.Foreground = key is null && slot.Available.Length == 0 ? Brushes.Firebrick : Brushes.DimGray;
            slot.Hint.Visibility = hint.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }
        status.Foreground = customers > 1 ? Brushes.SaddleBrown : Brushes.DimGray;
        status.Text = $"{choices.Length} von {pickers.Count} Plätzen zugeordnet." +
            (customers > 1 ? $" Die Auswahl betrifft {customers} Kunden." : "") +
            (checking ? " Sie übernehmen nur Verweise in den Entwurf." :
            missing > 0 ? " Jedem offenen Platz eine aktive Version zuordnen." : " Bitte die Zuordnung prüfen.");
    }

    private void CommitAssignment()
    {
        if (syncing) throw new InvalidOperationException("Schlüsselbibliothek wird noch geprüft.");
        if (vaults.SelectedItem is not VaultChoice choice)
            throw new InvalidOperationException("Keine Schlüsselbibliothek ausgewählt.");
        using var lease = CentralGroupPolicyWorkflow.Acquire(choice.LibraryId);
        CentralGroupPolicyWorkflow.RequireNoPending(choice.LibraryId);
        var current = MainWindow.ResolveProjectSource(choice.LibraryId, projectSources());
        if (current.GroupId != choice.GroupId ||
            !string.Equals(Path.GetFullPath(current.Path), Path.GetFullPath(choice.Path), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Die geprüfte Gruppe oder der Speicherort hat sich geändert. Auswahl erneut öffnen.");
        if (catalog is null || pickers.Count == 0 ||
            pickers.Any(item => item.Selection.SelectedItem is not KeyChoice))
            throw new InvalidOperationException("Bitte alle Schlüsselplätze ausdrücklich zuordnen.");
        var choices = pickers.Select(item => (item.Slot, Key: (KeyChoice)item.Selection.SelectedItem)).ToArray();
        var actual = choices.Select(c => new ReviewedSlot(c.Slot, c.Key.Address, c.Key.Entry.CustomerId));
        if (reviewed is null || !reviewed.SequenceEqual(actual) ||
            reviewNeedsConfirmation && confirm.IsChecked != true)
            throw new InvalidOperationException("Bitte die aktuelle Zuordnung prüfen und bestätigen.");
        var defaultCustomer = choices[0].Key.Entry.CustomerId;
        var bindings = choices.Select(item => new ProjectKeyLibraryBinding(item.Slot, item.Key.Address,
            item.Key.Entry.CustomerId == defaultCustomer ? null : item.Key.Entry.CustomerId)).ToArray();

        // The same strict core check used at build time rejects type, version,
        // status, customer ownership and incomplete or ambiguous slot maps.
        var bound = ProjectKeyLibraryResolution.Bind(project, profiles, catalog, defaultCustomer, bindings);
        var trust = choice.Trust(trustDirectory);
        if (device.Access?.DeviceFingerprint != catalogDevice)
            throw new CryptographicException("Persönlicher Zugang wurde geändert. Bitte erneut auswählen.");
        if (catalogFile is null || catalogPolicy is null || catalogDevice is null ||
            ConcurrentFileWriter.Capture(choice.Path) != catalogFile || trust.LoadOffline().Checkpoint != catalogPolicy)
            throw new InvalidOperationException("Bibliothek seit der Auswahl geändert. Bitte erneut auswählen.");
        var identities = listIdentities();
        try
        {
            var identity = identities.SingleOrDefault(i => i.Fingerprint == catalogDevice)
                ?? throw new CryptographicException("Persönlicher Zugang der Auswahl fehlt.");
            var resolved = ProjectKeyLibrarySession.Resolve(bound, profiles, choice.Path, trust, choice.GroupId,
                identity.Certificate, DateTimeOffset.UtcNow);
            if (resolved.Basis.VaultFile != catalogFile || resolved.Basis.Policy != catalogPolicy ||
                resolved.Basis.CatalogRevision != catalog.Revision)
                throw new ConcurrentFileChangeException(choice.Path);
        }
        finally { foreach (var identity in identities) identity.Certificate.Dispose(); }
        SelectedCatalog = catalog;
        SelectedCustomerId = defaultCustomer;
        SelectedBindings = bindings;
        DialogResult = true;
    }

    private void ShowError(Exception error)
    {
        catalog = null;
        catalogFile = null; catalogPolicy = null; catalogDevice = null;
        slotsPanel.Children.Clear();
        pickers.Clear();
        filter.Visibility = Visibility.Collapsed;
        ReturnToChoices();
        status.Foreground = Brushes.Firebrick;
        status.Text = "Keine Zuordnung übernommen. " + error.Message + " Bitte die Auswahl neu laden.";
    }

    private static TextBlock Note(string text) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 5)
    };
}
