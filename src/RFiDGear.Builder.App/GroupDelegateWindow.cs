using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.App;

internal sealed partial class GroupDelegateWindow : Window
{
    private sealed record PersonLabel(string Id, string Label);
    private readonly string directory;
    private readonly ObservableCollection<GroupAdministrationDraft> groups = [];
    private Dictionary<string, PersonLabel> memberLabels = new(StringComparer.Ordinal);
    private VerifiedGroupPolicy? loaded;
    private OfflineGroupTrustStore? trust;
    private string? personId;
    private string? grantId;
    private bool dirty;

    internal GroupDelegateWindow(Window owner, string localDirectory)
    {
        InitializeComponent();
        Owner = owner;
        MinHeight = Math.Min(MinHeight, SystemParameters.WorkArea.Height);
        Width = Math.Min(930, SystemParameters.WorkArea.Width);
        Height = Math.Min(706, SystemParameters.WorkArea.Height);
        directory = Path.GetFullPath(localDirectory);
        libraries.ItemsSource = Directory.Exists(directory) ? Directory.EnumerateFiles(directory, "*.trust.bin")
            .Select(Path.GetFileName).Select(n => n!.Replace(".trust.bin", "", StringComparison.Ordinal))
            .Where(n => Guid.TryParseExact(n, "N", out _)).Select(Guid.Parse).ToArray() : [];
        libraries.SelectionChanged += (_, _) => RefreshActions();
        people.SelectionChanged += (_, _) => RefreshActions();
        loadLibrary.Click += (_, _) => Run(() =>
        {
            if (libraries.SelectedItem is not Guid id) throw new InvalidOperationException("Bitte eine registrierte Bibliothek auswählen.");
            if (ConfirmDiscard()) LoadLibrary(id);
        });
        loadPerson.Click += (_, _) => Run(() =>
        {
            if (people.SelectedItem is not PersonLabel selected) throw new InvalidOperationException("Bitte die eigene Person auswählen.");
            if (ConfirmDiscard()) LoadPerson(selected.Id);
        });
        exportInvitationButton.Click += (_, _) => Run(ExportInvitation);
        backup.Click += (_, _) => Run(() => ShowPrivateBackup(false));
        restore.Click += (_, _) => Run(() => ShowPrivateBackup(true));
        grid.ItemsSource = groups;
        grid.CellEditEnding += (_, e) =>
        {
            if (e.EditAction != DataGridEditAction.Commit) return;
            dirty = true;
            if (e.EditingElement is TextBox edited && grid.SelectedItem == e.Row.Item)
            {
                groupTitle.Text = $"Mitglieder · {edited.Text}";
                groupTitle.ToolTip = edited.Text;
            }
        };
        grid.SelectionChanged += (_, _) => SelectMembers();
        assignMembers.Click += (_, _) => Run(AssignMembers);
        exportChangeButton.Click += (_, _) => Run(ExportChange);
        close.Click += (_, _) => Close();
        Closing += (_, e) => { if (!ConfirmDiscard()) e.Cancel = true; };
        // Loading a single local registration does not create a key or grant.
        if (libraries.Items.Count == 1 && libraries.Items[0] is Guid onlyLibrary)
        {
            try { LoadLibrary(onlyLibrary); }
            catch (Exception exception) { error.Text = "Registrierten Gruppenstand nicht geladen: " + exception.Message; }
        }
        RefreshActions();
        MainWindow.InitializeAutomationContract(this, "GroupDelegate");
    }

    private void RefreshActions()
    {
        var sameLibrary = libraries.SelectedItem is Guid id && id == loaded?.Policy.LibraryId;
        var samePerson = sameLibrary && people.SelectedItem is PersonLabel selected && selected.Id == personId;
        var authorized = samePerson && grantId is not null && groups.Count > 0;
        loadLibrary.IsEnabled = libraries.SelectedItem is Guid;
        people.IsEnabled = sameLibrary;
        loadPerson.IsEnabled = sameLibrary && people.SelectedItem is PersonLabel;
        invitationPanel.IsEnabled = exportInvitationButton.IsEnabled = samePerson;
        editing.IsEnabled = exportChangeButton.IsEnabled = authorized;
        assignMembers.IsEnabled = authorized && grid.SelectedItem is GroupAdministrationDraft;
        selectionHint.Text = libraries.Items.Count == 0 ? "Zuerst in den Einstellungen den ersten Gruppenstand registrieren." :
            !sameLibrary ? "Bibliothek auswählen und „Bibliothek laden“ wählen." :
            people.Items.Count == 0 ? "Keine aktive Person. Bitte die Hauptverwaltung kontaktieren." :
            !samePerson ? "Eigene Person auswählen und „Meine Person laden“ wählen." : "";
        selectionHint.Visibility = samePerson ? Visibility.Collapsed : Visibility.Visible;
        status.Visibility = samePerson || sameLibrary && personId is null && people.Items.Count > 0
            ? Visibility.Visible : Visibility.Collapsed;
        editing.Visibility = groupId.Visibility = authorized ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Run(Action operation)
    {
        try { error.Text = ""; operation(); }
        catch (Exception exception) { error.Text = exception.Message; errorArea.ScrollToTop(); }
        finally { RefreshActions(); }
    }

    internal void LoadLibrary(Guid id)
    {
        var candidate = new OfflineGroupTrustStore(Path.Combine(directory, id.ToString("N") + ".trust.bin"), id, new WindowsGroupTrustProtection(id));
        var verified = candidate.LoadOffline();
        if (verified.Policy.Version != 2) throw new InvalidOperationException("Die Hauptverwaltung muss zuerst ein Personenverzeichnis bereitstellen.");
        trust = candidate; loaded = verified; personId = null; grantId = null;
        groups.Clear(); members.ItemsSource = null; memberLabels.Clear();
        SetActivePeople(verified.Policy, DuplicateNames(verified.Policy));
        libraries.SelectedItem = id; dirty = false;
        invitationPanel.IsExpanded = false;
        status.Text = $"Registrierter Gruppenstand · Revision {verified.Policy.Revision}";
        // A registered person's name does not authorize anything. Automatically load only a
        // unique already-existing local delegate key; never manufacture one or guess between keys.
        var availablePeople = people.Items.Cast<PersonLabel>().ToArray();
        var localKeyOwners = availablePeople.Where(person => File.Exists(KeyPath(id, person.Id))).ToArray();
        if (localKeyOwners.Length == 1)
        {
            people.SelectedItem = localKeyOwners[0];
            LoadPerson(localKeyOwners[0].Id);
        }
        else if (availablePeople.Length == 1)
        {
            // No key (or no usable grant): preselect only, with an explicit loading action.
            people.SelectedItem = availablePeople[0];
        }
        RefreshActions();
    }

    private void SetActivePeople(OfflineGroupPolicy policy, HashSet<string> duplicates) =>
        people.ItemsSource = policy.People.Where(p => p.Enabled).Select(p =>
            new PersonLabel(p.Id, duplicates.Contains(p.Name.Trim()) ? $"{p.Name} · {p.Id}" : p.Name)).ToArray();

    private static HashSet<string> DuplicateNames(OfflineGroupPolicy policy) =>
        policy.People.GroupBy(p => p.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(same => same.Count() > 1).Select(same => same.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

    internal void LoadPerson(string id)
    {
        if (trust is null) throw new InvalidOperationException("Bitte zuerst eine Bibliothek laden.");
        RequireSelectedLibrary();
        var current = trust.LoadOffline();
        var person = current.Policy.People.SingleOrDefault(p => p.Id == id && p.Enabled)
            ?? throw new InvalidOperationException("Aktive Person fehlt im registrierten Stand.");
        OfflineGroupDelegation? grant = null;
        if (File.Exists(KeyPath(current.Policy.LibraryId, id)))
        {
            var invitation = KeyStore(current.Policy.LibraryId, id).ExportPublic();
            grant = current.Policy.Delegations.SingleOrDefault(g => g.PersonId == id && g.Enabled && g.SigningPublicKey.SequenceEqual(invitation.SigningPublicKey));
        }
        var duplicates = DuplicateNames(current.Policy);
        if (loaded?.Checkpoint != current.Checkpoint) SetActivePeople(current.Policy, duplicates);
        loaded = current; personId = id; grantId = grant?.Id;
        people.SelectedItem = people.Items.Cast<PersonLabel>().Single(p => p.Id == id);
        grid.SelectedItem = null;
        groups.Clear();
        memberLabels = current.Policy.People.ToDictionary(p => p.Id, p => new PersonLabel(p.Id, p.Name +
            (p.Enabled ? "" : " · inaktiv") + (duplicates.Contains(p.Name.Trim()) ? " · " + p.Id : "")), StringComparer.Ordinal);
        var scope = grant?.GroupIds.ToHashSet(StringComparer.Ordinal);
        foreach (var group in current.Policy.Groups.Where(g => scope?.Contains(g.Id) == true))
        {
            var draft = new GroupAdministrationDraft { Id = group.Id, Name = group.Name };
            foreach (var member in group.Members) draft.Members.Add(member);
            groups.Add(draft);
        }
        dirty = false;
        invitationPanel.IsExpanded = grant is null;
        var name = duplicates.Contains(person.Name.Trim()) ? $"{person.Name} · {person.Id}" : person.Name;
        status.Text = $"{name} · Gruppenstand {current.Policy.Revision}\n" + (grant is null
            ? "Noch keine aktive Vollmacht. Einladung exportieren, Fingerabdruck unabhängig bestätigen lassen und nach Freigabe den aktuellen Gruppenstand importieren."
            : $"Vollmacht aktiv für {groups.Count} Gruppe(n). Nur diese Gruppen können Sie bearbeiten.");
        grid.SelectedItem = groups.FirstOrDefault(); SelectMembers();
    }

    internal GroupDelegateInvitation GetInvitation(bool allowCreate)
    {
        RequirePerson();
        var latest = trust!.LoadOffline();
        if (!latest.Policy.People.Any(p => p.Id == personId && p.Enabled)) throw new InvalidOperationException("Die Person ist nicht mehr aktiv.");
        var keyStore = KeyStore(loaded!.Policy.LibraryId, personId!);
        if (File.Exists(KeyPath(loaded.Policy.LibraryId, personId!))) return keyStore.ExportPublic();
        if (!allowCreate) throw new InvalidOperationException("Noch kein lokaler Verwaltungsschlüssel vorhanden.");
        return keyStore.Create();
    }

    internal SignedGroupChange CreateChange()
    {
        RequirePerson();
        if (!grid.CommitEdit(DataGridEditingUnit.Cell, true) || !grid.CommitEdit(DataGridEditingUnit.Row, true))
            throw new InvalidOperationException("Bitte Tabellenbearbeitung abschließen.");
        if (grantId is null) throw new InvalidOperationException("Keine aktive Verwaltungsvollmacht geladen.");
        var changes = groups.Where(g =>
        {
            var previous = loaded!.Policy.Groups.Single(p => p.Id == g.Id);
            return g.Name != previous.Name || !g.Members.Order(StringComparer.Ordinal).SequenceEqual(previous.Members.Order(StringComparer.Ordinal));
        }).Select(g => new OfflineVaultGroup(g.Id, g.Name, g.Members.ToArray())).ToArray();
        if (changes.Length == 0) throw new InvalidOperationException("Keine Gruppenänderung zum Exportieren vorhanden.");
        return KeyStore(loaded!.Policy.LibraryId, personId!).SignChange(trust!, grantId, loaded.Checkpoint, changes);
    }

    private void ExportInvitation()
    {
        RequirePerson();
        var exists = File.Exists(KeyPath(loaded!.Policy.LibraryId, personId!));
        if (!exists && MessageBox.Show(this, "Einen separaten lokalen Verwaltungsschlüssel für diese Person erzeugen? Die Hauptverwaltung muss die Einladung danach unabhängig bestätigen; allein entsteht keine Berechtigung.", Title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        var invitation = GetInvitation(allowCreate: !exists);
        if (SavePublic(GroupDelegationTransport.WriteInvitation(invitation), personId + ".group-delegate.json", "Verwaltungseinladung (*.group-delegate.json)|*.group-delegate.json"))
            status.Text = "Einladung gespeichert. Datei an die Hauptverwaltung weitergeben und Fingerabdruck über einen zweiten Weg bestätigen (z. B. telefonisch). Danach den aktualisierten Gruppenstand importieren.\nFingerabdruck:\n" + GroupDelegationTransport.InvitationFingerprint(invitation);
    }

    private void ExportChange()
    {
        var change = CreateChange();
        if (SavePublic(GroupDelegationTransport.WriteChange(change), "gruppenänderung.group-change.json", "Gruppenänderung (*.group-change.json)|*.group-change.json"))
        { dirty = false; status.Text = "Signierte Änderung exportiert. Zur Übernahme an die Hauptverwaltung geben; der registrierte Stand bleibt bis zum nächsten Import unverändert."; }
    }

    private bool SavePublic(byte[] bytes, string fileName, string filter)
    {
        var dialog = new SaveFileDialog { FileName = fileName, Filter = filter };
        if (dialog.ShowDialog(this) != true) return false;
        var expected = ConcurrentFileWriter.Capture(dialog.FileName);
        ConcurrentFileWriter.Write(dialog.FileName, expected, temporary => File.WriteAllBytes(temporary, bytes));
        return true;
    }

    private void SelectMembers()
    {
        var group = grid.SelectedItem as GroupAdministrationDraft;
        groupTitle.Text = group is null ? "Mitglieder" : $"Mitglieder · {group.Name}";
        groupTitle.ToolTip = group?.Name;
        groupId.Text = group is null ? "" : $"Gruppen-ID · {group.Id}";
        members.ItemsSource = group?.Members.Select(id => memberLabels[id]).ToArray();
        RefreshActions();
    }

    private void AssignMembers()
    {
        RequirePerson();
        if (grantId is null || grid.SelectedItem is not GroupAdministrationDraft group || !groups.Contains(group))
            throw new InvalidOperationException("Bitte eine freigegebene Gruppe wählen.");
        var previous = group.Members.ToHashSet(StringComparer.Ordinal);
        var dialog = new GroupAssignmentWindow(this, "Mitglieder zuordnen", $"{group.Name} · {group.Id}",
            "Die Auswahl ändert nur den Entwurf dieser Gruppe. Erst die Hauptverwaltung kann den signierten Antrag übernehmen.",
            memberLabels.Values.Select(p => new GroupAssignmentWindow.Choice(
                p.Id, p.Label, p.Id, previous.Contains(p.Id))));
        if (dialog.ShowDialog() != true) return;
        RequirePerson();
        if (trust!.LoadOffline().Checkpoint != loaded!.Checkpoint)
            throw new InvalidOperationException("Der Gruppenstand wurde geändert. Bitte die Bibliothek neu laden.");
        group.Members.Clear();
        foreach (var id in dialog.SelectedIds) group.Members.Add(id);
        dirty = true;
        SelectMembers();
        status.Text = $"Entwurf für {group.Name} geändert. Nach der Prüfung „Änderung signieren und exportieren“ wählen.";
    }
    private string KeyPath(Guid libraryId, string id) => Path.Combine(directory, "Delegates", libraryId.ToString("N"), id + ".delegate.bin");
    private void ShowPrivateBackup(bool restore)
    {
        RequirePerson();
        if (!ConfirmDiscard()) return;
        var id = personId!;
        var current = trust!.LoadOffline();
        var selectedStore = KeyStore(current.Policy.LibraryId, id);
        GroupPrivateBackupTarget[] choices = restore
            ? current.Policy.Delegations.Where(g => g.Enabled && g.PersonId == id).Select(g =>
                new GroupPrivateBackupTarget($"{id} · Vollmacht {g.Id} · {current.Policy.LibraryId:D}", null,
                    (bytes, password) => { selectedStore.RestorePrivateBackup(bytes, password, trust, g.Id); LoadPerson(id); })).ToArray()
            : [new($"{id} · {current.Policy.LibraryId:D}", selectedStore.ExportPrivateBackup, null)];
        if (choices.Length == 0) throw new InvalidOperationException("Keine aktive registrierte Vollmacht für diese Person. Zuerst den aktuellen Gruppenstand importieren.");
        new GroupPrivateBackupWindow(this, choices, restore).ShowDialog();
    }
    private OfflineGroupDelegateStore KeyStore(Guid libraryId, string id) => new(KeyPath(libraryId, id), libraryId, id, new WindowsGroupDelegateProtection(libraryId, id));
    private void RequireSelectedLibrary()
    {
        if (libraries.SelectedItem is not Guid selected || selected != loaded?.Policy.LibraryId)
            throw new InvalidOperationException("Bitte zuerst die ausgewählte Bibliothek laden.");
    }

    private void RequirePerson()
    {
        RequireSelectedLibrary();
        if (people.SelectedItem is not PersonLabel selected || selected.Id != personId)
            throw new InvalidOperationException("Bitte zuerst die eigene Person auswählen und „Meine Person laden“ wählen.");
    }
    private bool ConfirmDiscard() => !dirty || MessageBox.Show(this, "Nicht exportierte Gruppenänderungen verwerfen?", Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
}
