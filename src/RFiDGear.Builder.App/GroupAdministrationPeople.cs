using System.Collections.ObjectModel;
using System.Security.Cryptography.X509Certificates;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.App;

internal sealed class PersonAdministrationDraft
{
    public string Id { get; init; } = "person-" + Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Neue Person";
    public bool DuplicateName { get; set; }
    public string ListName => DuplicateName ? $"{Name} · {Id[Math.Max(0, Id.Length - 6)..]}" : Name;
    public string Detail => DuplicateName ? $"{DeviceSummary} · {Id}" : DeviceSummary;
    public bool Enabled { get; set; } = true;
    public bool AllowKeyLibraryView { get; set; }
    public bool AllowKeyLibraryCopy { get; set; }
    public bool AllKeyLibraryCustomers { get; set; }
    public bool ShowCustomerScope { get; set; }
    public string Disclosure => !AllowKeyLibraryView ? "Werte verborgen" :
        AllowKeyLibraryCopy ? "Anzeigen und Kopieren" : "Nur Anzeigen";
    public string RightsSummary => (ShowCustomerScope ? $"Kunden · {CustomerScopeLabel}" : "") +
        (AllowKeyLibraryView ? (ShowCustomerScope ? "  |  " : "") + Disclosure : "");
    public Guid[] KeyLibraryCustomers { get; set; } = [];
    public string CustomerScopeLabel => AllKeyLibraryCustomers ? "Alle (auch neue)" :
        KeyLibraryCustomers.Length == 0 ? "Keine" : $"{KeyLibraryCustomers.Length} ausgewählt";
    public string DeviceSummary => !Enabled ? "Deaktiviert" : Devices.Count == 0 ? "Ohne Gerät" :
        $"{Devices.Count(d => d.Enabled)}/{Devices.Count} aktiv";
    public ObservableCollection<DeviceAdministrationDraft> Devices { get; } = [];
}
internal sealed class DeviceAdministrationDraft
{
    public string Name { get; set; } = "Rechner";
    public string Fingerprint { get; init; } = "";
    public string Certificate { get; init; } = "";
    public bool Enabled { get; set; } = true;
    public string State => Enabled ? "Aktiv" : "Inaktiv";
    public string ShortFingerprint => Fingerprint[..Math.Min(12, Fingerprint.Length)] + "…";
}
internal sealed record GroupMemberLabel(string Id, string Label);

internal sealed partial class GroupAdministrationWindow
{
    private readonly ObservableCollection<PersonAdministrationDraft> people = [];
    private bool personMode;
    private bool customerScopeDraft;
    private readonly Button prepareCustomerScopesButton = new() { Content = "Kundentrennung vorbereiten" };

    private void InitializeDirectoryControls()
    {
        peopleGrid.ItemsSource = people;
        grid.ItemsSource = groups;
        peopleGrid.SelectionChanged += (_, _) =>
        {
            if (loading) return;
            rights.IsExpanded = false;
            personPanel.ScrollToTop();
            RefreshPerson();
        };
        grid.SelectionChanged += (_, _) => { if (!loading) RefreshMemberLabels(); };
        deviceGrid.SelectionChanged += (_, _) =>
        {
            if (loading) return;
            RefreshDevice();
            if (deviceGrid.SelectedItem is not null) deviceActions.BringIntoView();
        };
        rights.Expanded += (_, _) => rights.BringIntoView();
        members.SelectionChanged += (_, _) => RefreshActions();
        findPerson.TextChanged += (_, _) =>
        {
            var query = findPerson.Text.Trim();
            peopleGrid.Items.Filter = item => item is PersonAdministrationDraft person &&
                (Matches(person.Name, query) || Matches(person.Id, query) || person.Devices.Any(d =>
                    Matches(d.Name, query) || Matches(d.Fingerprint, query)));
            if (!loading) RefreshPerson();
        };
        findGroup.TextChanged += (_, _) =>
        {
            var query = findGroup.Text.Trim();
            grid.Items.Filter = item => item is GroupAdministrationDraft group &&
                (Matches(group.Name, query) || Matches(group.Id, query));
            if (!loading) RefreshMemberLabels();
        };
        newPerson.Click += (_, _) => Run(() =>
        {
            RequireStore();
            var name = TextEntryPrompt.Show(this, "Person hinzufügen", "Anzeigename der Person", "");
            if (name is null) return;
            var person = AddPerson(name);
            SelectPerson(person);
        });
        renamePerson.Click += (_, _) => Run(() =>
        {
            var person = SelectedPerson();
            var name = TextEntryPrompt.Show(this, "Person umbenennen", "Anzeigename der Person", person.Name);
            if (name is null || name.Trim() == person.Name) return;
            person.Name = CheckedName(name);
            MarkChanged();
            RefreshDirectory();
        });
        togglePerson.Click += (_, _) => Run(() =>
        {
            var person = SelectedPerson();
            person.Enabled = !person.Enabled;
            MarkChanged();
            RefreshDirectory();
        });
        addDevice.Click += (_, _) => Run(ImportPersonDevice);
        toggleDevice.Click += (_, _) => Run(() =>
        {
            var device = SelectedDevice();
            device.Enabled = !device.Enabled;
            MarkChanged();
            RefreshDirectory();
        });
        renameDevice.Click += (_, _) => Run(() =>
        {
            var device = SelectedDevice();
            var name = TextEntryPrompt.Show(this, "Gerät umbenennen", "Gerätename", device.Name);
            if (name is null || name.Trim() == device.Name) return;
            device.Name = CheckedName(name);
            MarkChanged();
            RefreshDirectory();
        });
        allowView.Click += (_, _) => ChangeDisclosure(copy: false);
        allowCopy.Click += (_, _) => ChangeDisclosure(copy: true);
        editCustomerScopeButton.Click += (_, _) => Run(EditSelectedCustomerScope);
        prepareCustomerScopesButton.Click += (_, _) => Run(PrepareCustomerScopes);
        assignGroups.Click += (_, _) => Run(AssignGroups);
        assignPeople.Click += (_, _) => Run(AssignPeople);
        newGroup.Click += (_, _) => Run(AddGroup);
        renameGroup.Click += (_, _) => Run(() =>
        {
            var group = SelectedGroup();
            var name = TextEntryPrompt.Show(this, "Gruppe umbenennen", "Gruppenname", group.Name);
            if (name is null || name.Trim() == group.Name) return;
            group.Name = GroupName(name, group);
            MarkChanged();
            RefreshDirectory();
        });
        removeMember.Click += (_, _) => Run(RemoveMember);
        openMember.Click += (_, _) => Run(() =>
        {
            if (personMode && members.SelectedItem is GroupMemberLabel selected)
                SelectPerson(people.Single(p => p.Id == selected.Id));
        });
        legacyInvitation.Click += (_, _) => Run(ImportMember);
        convert.Click += (_, _) => Run(() =>
        {
            RequireStore();
            if (!personMode && MessageBox.Show(this, "Alle bisherigen Geräte müssen zuvor Personen zugeordnet sein. Die Gruppen werden anschließend im Entwurf auf Personen umgestellt. Alle aktiven Geräte dieser Personen erhalten bei künftigen Freigaben Zugriff. Fortfahren?", Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
                ConvertToPeople();
        });
    }

    private static bool Matches(string value, string query) => value.Contains(query, StringComparison.OrdinalIgnoreCase);

    private static string CheckedName(string input)
    {
        var name = input.Trim();
        if (name.Length is < 1 or > 200 || name.Any(char.IsControl))
            throw new InvalidOperationException("Bitte einen Namen mit 1 bis 200 Zeichen ohne Steuerzeichen eingeben.");
        return name;
    }

    private string GroupName(string input, GroupAdministrationDraft? current = null)
    {
        var name = CheckedName(input);
        if (groups.Any(g => g != current && string.Equals(g.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Eine Gruppe mit diesem Namen ist bereits vorhanden. Bitte einen anderen Namen wählen.");
        return name;
    }

    private PersonAdministrationDraft SelectedPerson()
    {
        RequireStore();
        return peopleGrid.SelectedItem is PersonAdministrationDraft person && peopleGrid.Items.Contains(person)
            ? person : throw new InvalidOperationException("Bitte zuerst eine Person auswählen.");
    }

    private DeviceAdministrationDraft SelectedDevice()
    {
        var person = SelectedPerson();
        return deviceGrid.SelectedItem is DeviceAdministrationDraft device && person.Devices.Contains(device)
            ? device : throw new InvalidOperationException("Bitte ein Gerät dieser Person auswählen.");
    }

    private GroupAdministrationDraft SelectedGroup()
    {
        RequireStore();
        return grid.SelectedItem is GroupAdministrationDraft group && grid.Items.Contains(group)
            ? group : throw new InvalidOperationException("Bitte zuerst eine Gruppe auswählen.");
    }

    private void SelectPerson(PersonAdministrationDraft person)
    {
        sections.SelectedItem = personsTab;
        findPerson.Clear();
        peopleGrid.SelectedItem = person;
        peopleGrid.ScrollIntoView(person);
    }

    private void ChangeDisclosure(bool copy)
    {
        Run(() =>
        {
            var person = SelectedPerson();
            if (copy && !person.AllowKeyLibraryView) throw new InvalidOperationException("Zuerst die Anzeige ausdrücklich freigeben.");
            if (!copy) person.AllowKeyLibraryView = allowView.IsChecked == true;
            person.AllowKeyLibraryCopy = person.AllowKeyLibraryView && copy && allowCopy.IsChecked == true;
            MarkChanged();
        });
        RefreshDirectory();
    }

    internal PersonAdministrationDraft AddPerson(string name)
    {
        RequireStore();
        var person = new PersonAdministrationDraft { Name = CheckedName(name) };
        people.Add(person);
        MarkChanged();
        RefreshDirectory();
        return person;
    }

    internal void AddDevice(string personId, VaultRecipientInvitation invitation)
    {
        RequireStore();
        var person = people.Single(p => p.Id == personId);
        var imported = CertificateVaultService.ImportInvitation(invitation);
        using var certificate = imported.Certificate;
        var fingerprint = CertificateVaultService.Fingerprint(certificate);
        foreach (var owner in people)
            if (owner.Devices.Any(d => d.Fingerprint == fingerprint))
                throw new InvalidOperationException($"Dieses Gerät ist bereits {owner.Name} zugeordnet. Prüfen Sie dort den vorhandenen Zugang.");
        using var incomingKey = certificate.GetRSAPublicKey()!;
        var incomingPublicKey = incomingKey.ExportSubjectPublicKeyInfo();
        foreach (var assignedPerson in people)
        foreach (var device in assignedPerson.Devices)
        {
            using var assignedCertificate = new X509Certificate2(Convert.FromBase64String(device.Certificate));
            using var assignedKey = assignedCertificate.GetRSAPublicKey()!;
            if (incomingPublicKey.SequenceEqual(assignedKey.ExportSubjectPublicKeyInfo()))
                throw new InvalidOperationException($"Dieser Schlüssel gehört bereits zu {assignedPerson.Name} · {device.Name}, auch wenn der Zugang deaktiviert ist. Auf dem neuen Gerät eine eigene Identität erzeugen und deren öffentliche Einladung verwenden.");
        }
        person.Devices.Add(new DeviceAdministrationDraft { Name = imported.DisplayName, Fingerprint = fingerprint, Certificate = Convert.ToBase64String(certificate.RawData) });
        MarkChanged();
        RefreshDirectory();
    }

    private void ImportPersonDevice()
    {
        var person = SelectedPerson();
        var dialog = new OpenFileDialog { Filter = "Empfängereinladung (*.recipient.json)|*.recipient.json" };
        if (dialog.ShowDialog(this) != true) return;
        var imported = WindowsVaultIdentityService.ImportInvitation(dialog.FileName);
        using var certificate = imported.Certificate;
        var invitation = CertificateVaultService.ExportInvitation(certificate, imported.DisplayName);
        if (MessageBox.Show(this, $"Gerät: {invitation.DisplayName}\nPerson: {person.Name} ({person.Id})\n{invitation.Fingerprint}\n\nFingerabdruck unabhängig bestätigt?", Title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
        {
            AddDevice(person.Id, invitation);
            deviceGrid.SelectedItem = person.Devices.Last();
        }
    }

    internal void ConvertToPeople()
    {
        RequireStore();
        if (personMode) return;
        var map = people.SelectMany(p => p.Devices.Select(d => (d.Fingerprint, p.Id))).ToDictionary(x => x.Fingerprint, x => x.Id, StringComparer.Ordinal);
        var replacements = groups.Select(g => g.Members.Select(m => map.TryGetValue(m, out var id) ? id : throw new InvalidOperationException("Für mindestens ein bisheriges Gerät fehlt die Personenzuordnung.")).Distinct(StringComparer.Ordinal).ToArray()).ToArray();
        for (var i = 0; i < groups.Count; i++) { groups[i].Members.Clear(); foreach (var id in replacements[i]) groups[i].Members.Add(id); }
        personMode = true;
        MarkChanged();
        RefreshDirectory();
    }

    private void LoadPeople(OfflineGroupPolicy policy)
    {
        people.Clear(); customerScopeDraft = policy.CustomerScopesEnabled; personMode = policy.Version == 2 || policy.Groups.All(g => g.Members.Length == 0);
        foreach (var person in policy.People)
        {
            var row = new PersonAdministrationDraft { Id = person.Id, Name = person.Name, Enabled = person.Enabled, AllowKeyLibraryView = person.AllowKeyLibraryView, AllowKeyLibraryCopy = person.AllowKeyLibraryCopy,
                AllKeyLibraryCustomers = person.AllKeyLibraryCustomers, KeyLibraryCustomers = person.KeyLibraryCustomers.ToArray() };
            foreach (var device in person.Devices) row.Devices.Add(new DeviceAdministrationDraft { Name = device.Name, Fingerprint = device.Fingerprint, Certificate = device.Certificate, Enabled = device.Enabled });
            people.Add(row);
        }
    }
    private OfflineVaultPerson[] PersonRows() => people.Select(p => new OfflineVaultPerson(p.Id, p.Name, p.Enabled, p.Devices.Select(d => new OfflineVaultDevice(d.Name, d.Fingerprint, d.Certificate, d.Enabled)).ToArray())
        { AllowKeyLibraryView = p.AllowKeyLibraryView, AllowKeyLibraryCopy = p.AllowKeyLibraryCopy,
            AllKeyLibraryCustomers = p.AllKeyLibraryCustomers, KeyLibraryCustomers = p.KeyLibraryCustomers.ToArray() }).ToArray();

    private void RefreshDirectory()
    {
        if (loading) return;
        foreach (var names in people.GroupBy(p => p.Name.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            var duplicate = names.Count() > 1;
            foreach (var row in names)
            {
                row.DuplicateName = duplicate;
                row.ShowCustomerScope = customerScopeDraft;
            }
        }
        var person = peopleGrid.SelectedItem as PersonAdministrationDraft;
        var group = grid.SelectedItem as GroupAdministrationDraft;
        loading = true;
        try
        {
            peopleGrid.Items.Refresh();
            grid.Items.Refresh();
            if (person is not null && peopleGrid.Items.Contains(person)) peopleGrid.SelectedItem = person;
            if (group is not null && grid.Items.Contains(group)) grid.SelectedItem = group;
        }
        finally { loading = false; }
        RefreshPerson();
        RefreshMemberLabels();
    }

    private void RefreshPerson()
    {
        var person = peopleGrid.SelectedItem as PersonAdministrationDraft;
        if (person is not null && !peopleGrid.Items.Contains(person)) person = null;
        peopleTitle.Text = $"Person oder Gerät suchen · {peopleGrid.Items.Count}/{people.Count}";
        personHelp.Visibility = person is null ? Visibility.Visible : Visibility.Collapsed;
        personPanel.Visibility = person is null ? Visibility.Collapsed : Visibility.Visible;
        if (deviceGrid.ItemsSource != person?.Devices)
        {
            deviceGrid.SelectedItem = null;
            deviceGrid.ItemsSource = person?.Devices;
        }
        else deviceGrid.Items.Refresh();
        allowView.IsChecked = person?.AllowKeyLibraryView == true;
        allowCopy.IsChecked = person?.AllowKeyLibraryCopy == true;
        allowCopy.IsEnabled = allowView.IsChecked == true;
        personTitle.Text = person?.Name ?? "";
        personTitle.ToolTip = person?.Id;
        personState.Text = groupSummary.Text = "";
        if (person is null)
        {
            personPrompt.Text = people.Count == 0 ? "Noch keine Person angelegt. Beginnen Sie mit „Person hinzufügen“." :
                peopleGrid.Items.Count == 0 ? "Kein Treffer. Prüfen oder leeren Sie die Suche." :
                "Wählen Sie links eine Person, um ihre Geräte, Gruppen und Schlüsselrechte zu prüfen.";
        }
        else
        {
            var assigned = groups.Where(g => g.Members.Contains(person.Id)).ToArray();
            togglePerson.Content = person.Enabled ? "Person deaktivieren" : "Person aktivieren";
            var state = !person.Enabled ? "Deaktiviert. Die Zuordnungen bleiben bei einer späteren Aktivierung erhalten." :
                person.Devices.Count == 0 ? "Noch kein Gerät. Fügen Sie die öffentliche Einladung dieser Person hinzu." :
                !person.Devices.Any(d => d.Enabled) ? "Kein aktives Gerät." : "Person aktiv";
            personState.Text = person.DuplicateName ? $"{state}  ·  ID {person.Id}" : state;
            groupSummary.Text = !personMode ? "Bisherige Gruppen zuerst auf Personen umstellen." :
                groups.Count == 0 ? "Unter „Gruppen“ zuerst eine Gruppe anlegen." :
                assigned.Length == 0 ? "Noch keiner Gruppe zugeordnet." :
                string.Join(", ", assigned.Take(4).Select(DelegationGroupLabel)) +
                    (assigned.Length > 4 ? $" und {assigned.Length - 4} weitere" : "");
            rights.Header = $"Kunden und Schlüsselrechte · {person.Disclosure}";
        }
        RefreshDevice();
        RefreshActions();
    }

    private void RefreshDevice()
    {
        var device = deviceGrid.SelectedItem as DeviceAdministrationDraft;
        deviceGrid.Visibility = deviceGrid.Items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        deviceActions.Visibility = device is null ? Visibility.Collapsed : Visibility.Visible;
        toggleDevice.Content = device?.Enabled == true ? "Gerät deaktivieren" : "Gerät aktivieren";
        deviceFingerprint.Text = device is not null ? $"{device.Name}  ·  SHA-256 · {device.Fingerprint}" :
            deviceGrid.Items.Count == 0 ? "" : "Gerät auswählen, um den vollständigen Fingerabdruck zu prüfen oder den Zugang zu ändern.";
    }

    private void RefreshMemberLabels()
    {
        var group = grid.SelectedItem as GroupAdministrationDraft;
        if (group is not null && !grid.Items.Contains(group)) group = null;
        groupsTitle.Text = $"Gruppe suchen · {grid.Items.Count}/{groups.Count}";
        groupTitle.Text = group?.Name ?? "Mitglieder";
        groupTitle.ToolTip = group is null ? null : $"{group.Name} · {group.Id}";
        groupState.Text = group is null
            ? groups.Count == 0 ? "Beginnen Sie mit „Gruppe hinzufügen“." :
                grid.Items.Count == 0 ? "Kein Treffer. Bitte die Suche leeren." : "Wählen Sie links eine Gruppe aus."
            : (DelegationGroupLabel(group) == group.Name ? "" : $"ID {group.Id}\n") +
              (people.Count == 0 && personMode ? "Zuerst unter „Personen und Geräte“ eine Person anlegen." :
               group.Members.Count == 0 ? "Diese Gruppe hat noch keine Mitglieder." : $"{group.Members.Count} zugeordnet");
        var byId = people.ToDictionary(p => p.Id, StringComparer.Ordinal);
        members.ItemsSource = group?.Members.Select(id => new GroupMemberLabel(id,
            byId.TryGetValue(id, out var person) ? $"{person.Name} · {person.Detail}" : id)).ToArray();
        RefreshActions();
    }

    private void CommitEdits()
    {
        foreach (var table in new[] { grid, peopleGrid, deviceGrid })
            if (!table.CommitEdit(DataGridEditingUnit.Cell, true) || !table.CommitEdit(DataGridEditingUnit.Row, true)) throw new InvalidOperationException("Bitte ungültige Eingaben in der Tabelle korrigieren.");
    }
}
