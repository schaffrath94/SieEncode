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
        public string Label => $"{CustomerName} · {Entry.Name} · v{Entry.Version} · {Entry.KeyType} · ID {Entry.KeyId.ToString("N")[..8]}";
    }
    private sealed record SlotPicker(string Slot, string Type, ComboBox Selection);

    private readonly ProjectDefinition project;
    private readonly ProfileLibrary profiles;
    private readonly string trustDirectory;
    private readonly ComboBox vaults = new() { Name = "AssignmentSource", DisplayMemberPath = nameof(VaultChoice.Label) };
    private readonly KeyLibraryDevicePicker device = new();
    private readonly Func<IReadOnlyList<WindowsVaultIdentity>> listIdentities;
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
        Title = "Schlüssel aus Bibliothek zuordnen";
        Width = Math.Min(960, SystemParameters.WorkArea.Width);
        Height = Math.Min(760, SystemParameters.WorkArea.Height);
        MinWidth = 680;
        MinHeight = 460;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new DockPanel { Margin = new Thickness(18, 12, 18, 12) };
        var top = new StackPanel();
        top.Children.Add(Note("1 · Bibliothek und persönlichen Zugang wählen"));
        top.Children.Add(device.GroupBar(vaults));
        top.Children.Add(new ScrollViewer { Content = syncInfo, MaxHeight = 60,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        configureCentral.Click += async (_, _) => await ConfigureCentralAsync();
        top.Children.Add(new Expander { Header = "Erweitert · Zentralverbindung",
            Content = configureCentral, IsExpanded = false });
        top.Children.Add(Note("2 · Jedem Platz eine aktive Version zuordnen. Das Projekt speichert nur Verweise, keine Schlüsselwerte."));
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);
        var bottom = new StackPanel { Children = { status } };
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var cancel = new Button { Content = "Abbrechen", IsCancel = true, MinWidth = 100 };
        cancel.Click += (_, _) => DialogResult = false;
        accept.Click += (_, _) =>
        {
            try { CommitAssignment(); }
            catch (Exception ex) { ShowError(ex); }
        };
        buttons.Children.Add(accept);
        buttons.Children.Add(cancel);
        bottom.Children.Add(buttons);
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);
        root.Children.Add(new ScrollViewer { Content = slotsPanel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = root;

        Closing += (_, e) => { if (syncing) e.Cancel = true; };
        vaults.SelectionChanged += async (_, _) => await LoadSelectedVaultAsync();
        device.DeviceChanged += async () => await LoadSelectedVaultAsync(device.Access?.DeviceFingerprint);
        MainWindow.InitializeAutomationContract(this, "LibraryAssignment");
        vaults.ItemsSource = discoverSources?.Invoke() ?? DiscoverAvailableVaults(trustDirectory);
        if (vaults.Items.Count == 1) vaults.SelectedIndex = 0;
        else status.Text = vaults.Items.Count == 0
            ? "Keine vorbereitete verschlüsselte Schlüsselbibliothek auf diesem Arbeitsplatz. Die Bibliothek muss zunächst von einer berechtigten SieEncode-Verwaltung eingerichtet und bereitgestellt werden."
            : "Bitte die richtige Bibliothek und deren freigegebene Gruppe auswählen.";
    }

    internal static bool HasLocalVaults(string? localTrustDirectory = null) =>
        (localTrustDirectory is null ? DiscoverLocalVaults() :
            DiscoverAvailableVaults(localTrustDirectory)).Length > 0;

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
        status.Text = syncInfo.Text = "";
        accept.IsEnabled = false;
        configureCentral.IsEnabled = false;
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

            var required = ProjectKeyLibraryResolution.RequiredSlots(project, profiles);
            var customerNames = catalog.Customers.ToDictionary(c => c.CustomerId, c => c.Name);
            foreach (var (slot, type) in required)
            {
                var picker = new ComboBox
                {
                    Tag = slot,
                    MinWidth = 340,
                    DisplayMemberPath = nameof(KeyChoice.Label),
                    SelectedValuePath = nameof(KeyChoice.Address),
                    ItemsSource = catalog.Keys
                        .Where(key => key.KeyType == type && key.Status == KeyLibraryContracts.Active)
                        .OrderBy(key => customerNames.GetValueOrDefault(key.CustomerId), StringComparer.CurrentCultureIgnoreCase)
                        .ThenBy(key => key.Name, StringComparer.CurrentCultureIgnoreCase)
                        .ThenBy(key => key.KeyId).ThenByDescending(key => key.Version)
                        .Select(key => new KeyChoice(key,
                            customerNames.GetValueOrDefault(key.CustomerId, "Kunde " + key.CustomerId.ToString("N")[..8]))).ToArray()
                };
                var existing = project.Project.KeyLibrary;
                if (existing is not null && existing.LibraryId == catalog.LibraryId)
                {
                    var pinned = existing.Bindings.FirstOrDefault(binding => binding.Slot == slot);
                    if (pinned is not null)
                        picker.SelectedValue = pinned.Key;
                }
                picker.ToolTip = slot;
                System.Windows.Automation.AutomationProperties.SetName(picker, DescribeSlot(slot) + " · " + type);
                picker.SelectionChanged += (_, _) => RefreshReadyState();
                var row = new StackPanel { Margin = new Thickness(0, 4, 0, 8) };
                row.Children.Add(Note(DescribeSlot(slot) + " · " + type.Replace("DF_KEY_", "", StringComparison.Ordinal)));
                if (picker.Items.Count == 0)
                    row.Children.Add(Note("Keine aktive Version dieses Typs verfügbar. Bitte die Freigabe und den Schlüsseltyp prüfen."));
                row.Children.Add(picker);
                slotsPanel.Children.Add(row);
                pickers.Add(new SlotPicker(slot, type, picker));
            }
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
            vaults.IsEnabled = device.IsEnabled = true;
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

    private static string DescribeSlot(string slot) => slot.Split('/') switch
    {
        ["transport", "picc"] => "Karte · bisheriger Transportschlüssel (PICC)",
        ["productive", "picc"] => "Karte · Zielschlüssel (PICC)",
        ["transport", "application", _] => "Anwendungen · bisheriger Transportschlüssel",
        ["productive", "application", var aid, var number] => $"Anwendung {aid} · Zielschlüssel Nummer {number}",
        _ => slot
    };

    private void RefreshReadyState()
    {
        var choices = pickers.Select(p => p.Selection.SelectedItem).OfType<KeyChoice>().ToArray();
        var missing = pickers.Count - choices.Length;
        var customers = choices.Select(c => c.Entry.CustomerId).Distinct().Count();
        accept.IsEnabled = !syncing && catalog is not null && pickers.Count > 0 && missing == 0;
        status.Foreground = customers > 1 ? Brushes.SaddleBrown : Brushes.DimGray;
        status.Text = catalog is null ? "Bibliothek nicht freigegeben."
            : $"{choices.Length} von {pickers.Count} Plätzen zugeordnet." + (customers > 1
                ? $" Achtung, die Auswahl betrifft {customers} Kunden. Prüfen Sie die kundenspezifischen Zuordnungen."
                : missing > 0 ? " Bitte für jeden offenen Platz eine Version wählen." : " Bitte Kunde und Versionen vor dem Übernehmen prüfen.");
    }

    private void CommitAssignment()
    {
        if (syncing) throw new InvalidOperationException("Schlüsselbibliothek wird noch geprüft.");
        if (vaults.SelectedItem is not VaultChoice choice)
            throw new InvalidOperationException("Keine Schlüsselbibliothek ausgewählt.");
        using var lease = CentralGroupPolicyWorkflow.Acquire(choice.LibraryId);
        CentralGroupPolicyWorkflow.RequireNoPending(choice.LibraryId);
        if (catalog is null || pickers.Count == 0 ||
            pickers.Any(item => item.Selection.SelectedItem is not KeyChoice))
            throw new InvalidOperationException("Bitte alle Schlüsselplätze ausdrücklich zuordnen.");
        var choices = pickers.Select(item => (item.Slot, Key: (KeyChoice)item.Selection.SelectedItem)).ToArray();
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
        accept.IsEnabled = false;
        status.Foreground = Brushes.Firebrick;
        status.Text = "Keine Schlüssel freigegeben: " + error.Message;
    }

    private static TextBlock Note(string text) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 5)
    };
}
