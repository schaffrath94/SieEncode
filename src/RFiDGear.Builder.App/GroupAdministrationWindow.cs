using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.App;

internal sealed class GroupAdministrationDraft
{
    public string Id { get; set; } = "gruppe-" + Guid.NewGuid().ToString("N");
    public required string Name { get; set; }
    public ObservableCollection<string> Members { get; } = [];
}

internal sealed partial class GroupAdministrationWindow : Window
{
    private readonly string localDirectory;
    private readonly string localTrustDirectory;
    private readonly ObservableCollection<GroupAdministrationDraft> groups = [];
    private OfflineGroupAdministrationStore? store;
    private GroupPolicyCheckpoint? checkpoint;
    private bool dirty;
    private bool lastSignedAccessReduction;
    private bool loading;
    private bool policySyncing;
    private Guid? currentLibrary;
    private readonly TextBlock authorityInfo = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) };
    private bool pendingPolicy;
    private bool pendingMerge;
    private bool endpointInvalid;

    public GroupAdministrationWindow(Window owner, string localTrustDirectory)
    {
        InitializeComponent();
        Owner = owner;
        MinHeight = Math.Min(MinHeight, SystemParameters.WorkArea.Height);
        Width = Math.Min(1040, SystemParameters.WorkArea.Width);
        Height = Math.Min(730, SystemParameters.WorkArea.Height);
        this.localTrustDirectory = Path.GetFullPath(localTrustDirectory);
        localDirectory = Path.Combine(this.localTrustDirectory, "Administrations");
        status.Text = "Wählen Sie die Bibliothek Ihres Teams. Nur für ein neues Team eine unabhängige Hauptverwaltung anlegen.";
        libraries.SelectionChanged += (_, _) =>
        {
            if (loading || libraries.SelectedItem is not Guid id) return;
            if (!ConfirmDiscard()) { SelectLibrary(currentLibrary); return; }
            try { error.Text = ""; LoadAdministration(id, synchronizeOwnRegistration: false); }
            catch (Exception exception) { ShowError(exception); SelectLibrary(currentLibrary); }
        };
        InitializeDirectoryControls();
        AddDelegationControls(delegatePanel);
        InitializeAuthorityControls();
        manage.Click += (_, _) => Run(OpenKeyLibraryManagement);
        audit.Click += (_, _) => Run(OpenAuditReview);
        savePolicy.Click += async (_, _) => { await ConfirmAndSaveGroupsAsync(); RefreshActions(); };
        resumePolicy.Click += async (_, _) => { await ResumePolicyAsync(); RefreshActions(); };
        exportPolicy.Click += (_, _) => Run(ExportPublic);
        close.Click += (_, _) => Close();
        Closing += (_, e) => { if (policySyncing || !ConfirmDiscard()) e.Cancel = true; };
        RefreshLibraries();
        if (libraries.Items.Count == 1 && libraries.Items[0] is Guid onlyLibrary)
        {
            try { LoadAdministration(onlyLibrary, synchronizeOwnRegistration: false); }
            catch (Exception exception) { ShowError(exception); }
        }
        if (currentLibrary is null)
        {
            sections.SelectedItem = authorityTab;
            if (libraries.Items.Count == 0)
            {
                status.Text = "Auf diesem Windows-Konto ist keine Hauptverwaltung eingerichtet.";
                authorityInfo.Text = "Bestehendes Team? Als Mitglied hier schließen und den ersten Gruppenstand in den Einstellungen registrieren. Zur Wiederherstellung der Hauptverwaltung die registrierte Bibliothek und die private Sicherung verwenden.\n\nNur für ein neues Team unten eine eigene Hauptverwaltung anlegen.";
            }
        }
        RefreshActions();
        MainWindow.InitializeAutomationContract(this, "GroupAdministration");
    }

    private void SelectLibrary(Guid? id)
    {
        loading = true;
        try { libraries.SelectedItem = id; }
        finally { loading = false; }
    }

    private void InitializeAuthorityControls()
    {
        authorityPanel.Children.Add(authorityInfo);
        var newAdministration = new StackPanel { Margin = new Thickness(8, 5, 8, 5) };
        newAdministration.Children.Add(Note("Für ein bestehendes Team den ursprünglichen Verwaltungsschlüssel verwenden oder wiederherstellen. Ein neuer Schlüssel ersetzt alte Freigaben nicht."));
        newAdministration.Children.Add(Action("Neue unabhängige Hauptverwaltung erstellen", () =>
        {
            if (ConfirmDiscard() && MessageBox.Show(this, "Eine neue unabhängige Bibliothek mit eigenem Verwaltungsschlüssel erstellen und auf diesem Windows-Benutzer registrieren? Für bestehende Teams deren Registrierung verwenden. Den neuen Schlüssel anschließend über ‚Privaten Schlüssel sichern‘ separat sichern.", Title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
                CreateAdministration();
        }));
        authorityPanel.Children.Add(new Expander { Header = "Nur bei Neugründung · eigene Hauptverwaltung anlegen", Content = newAdministration });
        var advanced = new StackPanel();
        advanced.Children.Add(Action("Privaten Schlüssel sichern", ShowPrivateBackup));
        advanced.Children.Add(Action("Privaten Schlüssel wiederherstellen", ShowPrivateRestore));
        advanced.Children.Add(Action("Eigene Verwaltung lokal registrieren", ShowOwnRegistration));
        advanced.Children.Add(Action("Nachfolgeranfrage prüfen und autorisieren", ShowSuccessorAuthorization));
        authorityPanel.Children.Add(new Expander { Header = "Erweitert · Schlüssel sichern, Wiederherstellung und Nachfolge", Content = advanced });
        AddRecoveryControls(authorityPanel);
        authorityPanel.Children.Add(prepareCustomerScopesButton);
    }

    private void RefreshActions()
    {
        if (loading) return;
        var loaded = currentLibrary is not null;
        var editable = loaded && !pendingPolicy && !pendingMerge && !endpointInvalid;
        libraries.IsEnabled = libraries.Items.Count > 0;
        personsTab.IsEnabled = groupsTab.IsEnabled = loaded;
        delegatesTab.IsEnabled = editable && personMode && !dirty;
        delegatesTab.ToolTip = dirty ? "Zuerst den Entwurf signiert speichern." : null;
        ToolTipService.SetShowOnDisabled(delegatesTab, true);
        manage.IsEnabled = loaded && !pendingPolicy && !dirty;
        audit.IsEnabled = exportPolicy.IsEnabled = editable && !dirty;
        savePolicy.IsEnabled = editable && dirty;
        resumePolicy.Visibility = pendingPolicy ? Visibility.Visible : Visibility.Collapsed;
        savePolicy.Visibility = exportPolicy.Visibility = pendingPolicy ? Visibility.Collapsed : Visibility.Visible;
        revision.Text = loaded ? $"Revision {checkpoint!.Revision}" + (dirty ? " · Entwurf" : "") : "";
        newPerson.IsEnabled = newGroup.IsEnabled = editable;
        personPanel.IsEnabled = editable;
        renameGroup.IsEnabled = editable && grid.SelectedItem is GroupAdministrationDraft;
        assignPeople.IsEnabled = editable && grid.SelectedItem is GroupAdministrationDraft && people.Count > 0;
        removeMember.IsEnabled = editable && members.SelectedItem is GroupMemberLabel;
        openMember.IsEnabled = personMode && members.SelectedItem is GroupMemberLabel;
        assignPeople.Visibility = openMember.Visibility = assignGroups.Visibility = personMode ? Visibility.Visible : Visibility.Collapsed;
        legacyInvitation.Visibility = convert.Visibility = loaded && !personMode ? Visibility.Visible : Visibility.Collapsed;
        legacyInvitation.IsEnabled = editable && grid.SelectedItem is GroupAdministrationDraft;
        convert.IsEnabled = editable;
        assignGroups.IsEnabled = groups.Count > 0;
        RefreshCustomerScopeStatus();
    }

    private void MarkChanged()
    {
        dirty = true;
        status.Text = "Entwurf geändert. Prüfen Sie die Zuordnung und wählen Sie „Änderungen signiert speichern“. Erst danach den neuen Stand exportieren.";
        RefreshActions();
    }

    internal Guid CreateAdministration()
    {
        var id = Guid.NewGuid();
        var package = Store(id).Create();
        try { SynchronizeOwnRegistration(package, allowInitialEnrollment: true); }
        catch (Exception exception) { throw new InvalidOperationException("Verwaltung wurde erstellt, lokale Registrierung aber nicht abgeschlossen. Vorhandene Verwaltung laden und lokal registrieren; keinen Ersatzschlüssel erzeugen.", exception); }
        dirty = false; RefreshLibraries(); LoadAdministration(id);
        status.Text = "Neue Hauptverwaltung registriert. Unter „Recovery und Verwaltung“ zuerst „Privaten Schlüssel sichern“. Dann Personen und Geräte hinzufügen.";
        return id;
    }

    internal void LoadAdministration(Guid id, bool synchronizeOwnRegistration = true)
    {
        var candidate = Store(id);
        var package = candidate.ExportPublic();
        var verified = GroupEnrollmentPackages.Validate(package);
        // Merely opening this window must never silently replace the local trust registration.
        var pending = CentralGroupPolicyWorkflow.Pending(id) is not null;
        var mergePending = CentralGroupPolicyWorkflow.PendingMerge(id) is not null;
        KeyLibrarySyncEndpoint? endpoint = null;
        string? endpointError = null;
        try { endpoint = CentralGroupPolicyWorkflow.Endpoint(id); }
        catch (Exception exception) { endpointError = exception.Message; }
        var registrationStatus = pending
            ? "Zentraler Berechtigungswechsel ausstehend. Bitte fortsetzen; noch keine weitere Änderung oder Veröffentlichung."
            : mergePending
                ? "Zusammenführung ausstehend. In der Schlüsselbibliothek fortsetzen; weitere Verwaltungsänderungen gesperrt."
            : endpointError is not null
                ? "Zentralverbindung ungültig. Gruppenänderungen bleiben gesperrt, bis sie korrigiert ist. " + endpointError
                : endpoint is not null
                ? "Zentrale eingerichtet. Richtlinienänderungen werden über den zentralen Abgleich bestätigt."
                : synchronizeOwnRegistration
                    ? SynchronizeOwnRegistration(package)
                    : "Lokale Registrierung beim automatischen Öffnen nicht verändert; Änderungen erst ausdrücklich signiert speichern.";
        var sameLibrary = currentLibrary == id;
        var personId = sameLibrary ? (peopleGrid.SelectedItem as PersonAdministrationDraft)?.Id : null;
        var groupId = sameLibrary ? (grid.SelectedItem as GroupAdministrationDraft)?.Id : null;
        loading = true;
        try
        {
            pendingPolicy = pending;
            pendingMerge = mergePending;
            endpointInvalid = endpointError is not null;
            if (!sameLibrary)
            {
                findPerson.Clear();
                findGroup.Clear();
                rights.IsExpanded = false;
            }
            LoadPeople(verified.Policy);
            groups.Clear();
            foreach (var group in verified.Policy.Groups)
            {
                var draft = new GroupAdministrationDraft { Id = group.Id, Name = group.Name };
                foreach (var member in group.Members) draft.Members.Add(member);
                groups.Add(draft);
            }
            store = candidate; checkpoint = verified.Checkpoint; currentLibrary = id;
            libraries.SelectedItem = id;
            dirty = lastSignedAccessReduction = false;
            peopleGrid.SelectedItem = people.SingleOrDefault(p => p.Id == personId);
            grid.SelectedItem = groups.SingleOrDefault(g => g.Id == groupId);
            RefreshDelegations(verified.Policy);
            RefreshRecovery(verified.Policy);
        }
        finally { loading = false; }
        error.Text = "";
        authorityInfo.Text = $"Bibliothek {id:D}\nVerwaltungsfingerabdruck\n{OfflineGroupTrustStore.AdministratorFingerprint(package.AdministratorPublicKey)}\n{registrationStatus}";
        status.Text = pending || mergePending || endpointError is not null ? registrationStatus :
            people.Count == 0 ? "Starten Sie mit „Person hinzufügen“. Ordnen Sie dann die öffentliche Geräteeinladung dieser Person zu." :
            groups.Count == 0 ? "Legen Sie unter „Gruppen“ die erste Gruppe an und wählen Sie ihre Mitglieder." :
            "Wählen Sie eine Person oder Gruppe. Geräte gehören zur Person und gelten für alle ihre Gruppen.";
        RefreshDirectory();
        if (!sameLibrary) sections.SelectedItem = personsTab;
    }

    private void AddGroup()
    {
        RequireStore();
        CommitEdits();
        var input = TextEntryPrompt.Show(this, "Gruppe hinzufügen", "Wie heißt die Gruppe?", "");
        if (input is not null) AddNamedGroup(input);
    }

    internal void AddNamedGroup(string input)
    {
        RequireStore();
        var name = GroupName(input);
        var group = new GroupAdministrationDraft { Name = name };
        groups.Add(group);
        findGroup.Clear();
        grid.SelectedItem = group;
        grid.ScrollIntoView(group);
        MarkChanged();
        RefreshDirectory();
    }

    // Snapshot-based offline access is not cryptographically revocable.
    // Detect administrative removals before signing, including a deactivated
    // person/device or a removed group, and require an explicit risk decision.
    private bool ReducesPreviouslySignedAccess()
    {
        RequireStore();
        return ReducesSignedAccess(
            GroupEnrollmentPackages.Validate(store!.ExportPublic()).Policy, groups, people);
    }

    internal static bool ReducesSignedAccess(OfflineGroupPolicy prior,
        IEnumerable<GroupAdministrationDraft> updatedGroups,
        IEnumerable<PersonAdministrationDraft> updatedPeople)
    {
        var groupRows = updatedGroups.ToDictionary(row => row.Id,
            row => row.Members.ToHashSet(StringComparer.Ordinal), StringComparer.Ordinal);
        var personRows = updatedPeople.ToDictionary(row => row.Id, StringComparer.Ordinal);
        if (prior.Groups.Any(group => !groupRows.TryGetValue(group.Id, out var members) ||
            group.Members.Any(member => !members.Contains(member))))
            return true;

        return prior.People.Any(person =>
        {
            if (!person.Enabled) return false;
            if (!personRows.TryGetValue(person.Id, out var updated) || !updated.Enabled ||
                person.AllowKeyLibraryView && !updated.AllowKeyLibraryView ||
                person.AllowKeyLibraryCopy && !updated.AllowKeyLibraryCopy ||
                prior.CustomerScopesEnabled && (person.AllKeyLibraryCustomers && !updated.AllKeyLibraryCustomers ||
                    !updated.AllKeyLibraryCustomers && person.KeyLibraryCustomers.Except(updated.KeyLibraryCustomers).Any())) return true;
            return person.Devices.Any(device => device.Enabled && !updated.Devices.Any(current =>
                current.Fingerprint == device.Fingerprint && current.Enabled));
        });
    }

    private async Task ConfirmAndSaveGroupsAsync()
    {
        if (policySyncing) return;
        try
        {
        error.Text = "";
        RequireStore(); CommitEdits();
        var id = currentLibrary!.Value;
        CentralGroupPolicyWorkflow.RequireNoPending(id);
        if (ReducesPreviouslySignedAccess() &&
            MessageBox.Show(this,
                "ACHTUNG: Sie entfernen oder deaktivieren bestehende Zugänge.\n\n" +
                "Das Signieren sperrt nur Zugänge bei Verwendung des neuen Gruppenstands. " +
                "Ein Mitarbeiter mit alten Offline-Dateien und seinem bisherigen privaten Schlüssel kann historische Projekt-Vaults weiterhin öffnen – selbst wenn er den neuen Gruppenstand nicht importiert.\n\n" +
                "Nach dem Signieren: 1. neuen Gruppenstand verteilen, 2. betroffene aktuelle Gruppen-Vaults mit neuem Inhaltsschlüssel und neuer Empfängerliste verschlüsseln, 3. alle historischen Vault-Kopien nur in geschützt verwalteten Backups belassen, 4. bei echter Schlüsselkompromittierung sämtliche betroffenen DESFire-Kartenschlüssel und Leser/SAM-Konfigurationen kontrolliert rotieren.\n\n" +
                "Dies ist KEINE vollständige Fernsperre. Trotzdem den geänderten Gruppenstand signieren?",
                "Offline-Entzug ist keine sofortige Schlüsselsperre",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        var endpoint = CentralGroupPolicyWorkflow.Endpoint(id);
        if (endpoint is null)
        {
            if (customerScopeDraft) throw new InvalidOperationException("Kundenfreigaben können nur über den bestätigten zentralen Richtlinienwechsel gespeichert werden.");
            SaveGroups();
            return;
        }
        if (!dirty) return;
        if (!personMode)
            throw new InvalidOperationException("Zentrale benötigt personenbasierte Gruppen.");
        var current = GroupEnrollmentPackages.Validate(store!.ExportPublic());
        if (current.Checkpoint != checkpoint)
            throw new InvalidOperationException("Verwaltungsstand wurde verändert. Bitte neu laden.");
        var proposed = current.Policy with
        {
            Revision = checked(current.Policy.Revision + 1),
            CustomerScopesEnabled = customerScopeDraft,
            People = PersonRows(),
            Groups = groups.Select(g => new OfflineVaultGroup(g.Id, g.Name, g.Members.ToArray())).ToArray()
        };
        CentralKeyLibraryHead? reviewedHead = null;
        if (proposed.CustomerScopesEnabled)
        {
            var basis = ReadScopeBasis();
            if (new CustomerScopeReviewWindow(this, basis.Head, basis.Catalog, current.Policy, proposed)
                .ShowDialog() != true) return;
            reviewedHead = basis.Head;
        }
        var reduced = ReducesPreviouslySignedAccess() || !current.Policy.CustomerScopesEnabled && proposed.CustomerScopesEnabled;
        policySyncing = true; IsEnabled = false;
        status.Text = "Berechtigungsänderung wird vorbereitet und zentral bestätigt …";
        var head = await CentralGroupPolicyWorkflow.SaveAsync(id, store!, OwnTrust(id), proposed, endpoint,
            expectedPolicy: current.Checkpoint, reviewedHead: reviewedHead);
        dirty = false;
        LoadAdministration(id, synchronizeOwnRegistration: false);
        lastSignedAccessReduction = reduced;
        status.Text = $"Berechtigungsstand {head.Policy.Revision} zentral bestätigt. Lokale Schlüsselbibliothek aktualisiert. Alte Offline-Kopien bleiben gegebenenfalls zugänglich. Öffentlichen Stand für Kollegen exportieren.";
        }
        catch (Exception exception)
        {
            ShowError(exception);
            RefreshPolicyRecoveryStatus();
        }
        finally { policySyncing = false; IsEnabled = true; }
    }

    // Special administrative changes share the exact same staged central
    // transition, without publishing the proposal to local trust first.
    private async Task ApplySpecialPolicyAsync(Func<VerifiedGroupPolicy, OfflineGroupPolicy> propose,
        Action offlineOperation, string description)
    {
        if (policySyncing) return;
        RequireSavedAdministration();
        var id = currentLibrary!.Value;
        var endpoint = CentralGroupPolicyWorkflow.Endpoint(id);
        if (endpoint is null)
        {
            offlineOperation();
            return;
        }
        var current = GroupEnrollmentPackages.Validate(store!.ExportPublic());
        if (current.Checkpoint != checkpoint)
            throw new InvalidOperationException("Verwaltungsstand wurde geändert. Bitte neu laden.");
        var proposed = propose(current);
        // Delegated membership edits can reactivate an existing grant to
        // all future customers. Review them against the exact catalog too.
        CentralKeyLibraryHead? reviewedHead = null;
        if (proposed.CustomerScopesEnabled && CustomerScopeReviewWindow.MembershipChanged(current.Policy, proposed))
        {
            var basis = ReadScopeBasis();
            if (CustomerScopeReviewWindow.MembershipChanged(current.Policy, proposed, basis.Head.GroupId))
            {
                if (new CustomerScopeReviewWindow(this, basis.Head, basis.Catalog, current.Policy, proposed)
                    .ShowDialog() != true) return;
                reviewedHead = basis.Head;
            }
        }
        if (reviewedHead is null && MessageBox.Show(this,
            description + "\n\nDie Schlüsselbibliothek wird für den neuen Stand frisch verschlüsselt und zentral bestätigt. Historische Kopien und bereits bekannte Schlüsselwerte werden nicht rückwirkend gesperrt.\n\nZentral übernehmen?",
            Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            error.Text = "";
            policySyncing = true; IsEnabled = false;
            status.Text = "Berechtigungsänderung wird vorbereitet und zentral bestätigt …";
            var head = await CentralGroupPolicyWorkflow.SaveAsync(id, store!, OwnTrust(id),
                proposed, endpoint, expectedPolicy: current.Checkpoint, reviewedHead: reviewedHead);
            dirty = false;
            LoadAdministration(id, synchronizeOwnRegistration: false);
            lastSignedAccessReduction = true;
            status.Text = $"Berechtigungsstand {head.Policy.Revision} zentral bestätigt. Schlüsselbibliothek neu verschlüsselt. Bestehende Projekt-Vaults separat abgleichen; historische Kopien bleiben gegebenenfalls zugänglich.";
        }
        catch (Exception exception) { ShowError(exception); RefreshPolicyRecoveryStatus(); }
        finally { policySyncing = false; IsEnabled = true; }
    }

    private Button AsyncPolicyAction(string label, Func<Task> action)
    {
        var button = new Button { Content = label };
        button.Click += async (_, _) =>
        {
            if (policySyncing) return;
            try { error.Text = ""; await action(); }
            catch (Exception exception) { ShowError(exception); RefreshPolicyRecoveryStatus(); }
            finally { RefreshActions(); }
        };
        return button;
    }

    private async Task ResumePolicyAsync()
    {
        if (policySyncing || currentLibrary is not Guid id || store is null) return;
        try
        {
            error.Text = "";
            policySyncing = true; IsEnabled = false;
            var head = await CentralGroupPolicyWorkflow.ResumeAsync(id, store!, OwnTrust(id));
            dirty = false;
            LoadAdministration(id, synchronizeOwnRegistration: false);
            lastSignedAccessReduction = true; // preserve conservative offline-revocation notice on export
            status.Text = $"Berechtigungsstand {head.Policy.Revision} zentral bestätigt und lokal übernommen. Öffentlichen Stand für Kollegen exportieren; historische Offline-Kopien bleiben gegebenenfalls zugänglich.";
        }
        catch (Exception exception) { ShowError(exception); RefreshPolicyRecoveryStatus(); }
        finally { policySyncing = false; IsEnabled = true; }
    }

    private void RefreshPolicyRecoveryStatus()
    {
        if (currentLibrary is not Guid id) return;
        try
        {
            if (CentralGroupPolicyWorkflow.Pending(id) is not null)
            {
                pendingPolicy = true;
                dirty = false; // durable intent now contains the prepared draft
                RefreshActions();
                status.Text = "Berechtigungswechsel ausstehend. Keine weiteren Änderungen speichern oder exportieren. Bei erreichbarer Zentrale denselben Auftrag fortsetzen.";
            }
        }
        catch (Exception exception) { ShowError(exception); }
    }


    internal void SaveGroups()
    {
        RequireStore(); CommitEdits();
        using var lease = CentralGroupPolicyWorkflow.Acquire(currentLibrary!.Value);
        CentralGroupPolicyWorkflow.RequireOfflinePolicyEdit(currentLibrary!.Value);
        if (customerScopeDraft || GroupEnrollmentPackages.Validate(store!.ExportPublic()).Policy.CustomerScopesEnabled)
            throw new InvalidOperationException("Kundenbereichsrichtlinie nur über den zentralen koordinierten Wechsel bearbeiten.");
        var accessReduced = ReducesPreviouslySignedAccess();
        var groupRows = groups.Select(g => new OfflineVaultGroup(g.Id, g.Name, g.Members.ToArray())).ToArray();
        if (!personMode && people.Count > 0) throw new InvalidOperationException("Bitte zuerst die bisherigen Gruppen auf Personen umstellen.");
        var package = personMode ? store!.UpdateDirectory(PersonRows(), groupRows, checkpoint!) : store!.UpdateGroups(groupRows, checkpoint!);
        checkpoint = GroupEnrollmentPackages.Validate(package).Checkpoint;
        dirty = false;
        lastSignedAccessReduction = accessReduced;
        RefreshActions();
        try
        {
            var importStatus = SynchronizeOwnRegistration(package);
            status.Text = accessReduced
                ? $"Gruppenstand {checkpoint.Revision} signiert gespeichert. ACHTUNG: Nur künftige Freigabe geändert, keine vollständige Schlüsselsperre.\n" +
                  "Nächste Aufgaben: neuen signierten Stand an alle Arbeitsplätze verteilen, betroffene aktuelle Projekt-Vaults neu verschlüsseln und bei Kompromittierung auch die DESFire-Kartenschlüssel auf Karten und Lesern/SAMs kontrolliert rotieren. Historische Offline-Kopien bleiben eventuell entschlüsselbar.\n" + importStatus
                : $"Gruppenstand {checkpoint.Revision} signiert gespeichert. {importStatus}";
        }
        catch (Exception exception) { throw new InvalidOperationException("Signierte Änderung gespeichert, lokale Registrierung aber nicht aktualisiert. Verwaltung neu laden; vorhandenes Vertrauen wird nicht ersetzt.", exception); }
        RefreshDirectory();
    }

    private void ExportPublic()
    {
        RequireStore();
        CommitEdits();
        using var lease = CentralGroupPolicyWorkflow.Acquire(currentLibrary!.Value);
        CentralGroupPolicyWorkflow.RequireNoPending(currentLibrary!.Value);
        if (dirty) throw new InvalidOperationException("Bitte Änderungen zuerst signiert speichern oder den Dialog neu laden.");
        var package = store!.ExportPublic();
        var bytes = GroupEnrollmentPackages.Write(package);
        var dialog = new SaveFileDialog { Title = "Nur öffentliche Verwaltungsdaten exportieren", Filter = "Gruppenregistrierung (*.group-enrollment.json)|*.group-enrollment.json", FileName = currentLibrary!.Value.ToString("N") + ".group-enrollment.json" };
        if (dialog.ShowDialog(this) != true) return;
        var revision = ConcurrentFileWriter.Capture(dialog.FileName);
        ConcurrentFileWriter.Write(dialog.FileName, revision, temporary => File.WriteAllBytes(temporary, bytes));
        status.Text = $"Öffentliche Registrierung exportiert.\nBibliotheks-ID: {package.LibraryId:D}\nVerwaltungsfingerabdruck: {OfflineGroupTrustStore.AdministratorFingerprint(package.AdministratorPublicKey)}\nDiese Angaben den Kollegen unabhängig vom Dateiübertragungsweg bestätigen. Kein privater Schlüssel exportiert." +
            (lastSignedAccessReduction
                ? "\n\nACHTUNG: Enthält einen Entzug. Dieser Export ist KEINE rückwirkende Schlüsselsperre. Neuen Gruppenstand verteilen, aktuelle betroffene Projekt-Vaults abgleichen und die Rotation bereits bekannter DESFire-Kartenschlüssel gesondert durchführen."
                : "");
    }

    private void ImportMember()
    {
        RequireStore();
        if (personMode) throw new InvalidOperationException("Bitte die Geräteeinladung direkt bei der Person hinzufügen.");
        if (grid.SelectedItem is not GroupAdministrationDraft group) throw new InvalidOperationException("Bitte zuerst eine Gruppe auswählen.");
        var dialog = new OpenFileDialog { Filter = "Empfängereinladung (*.recipient.json)|*.recipient.json" };
        if (dialog.ShowDialog(this) != true) return;
        var invitation = WindowsVaultIdentityService.ImportInvitation(dialog.FileName);
        using var certificate = invitation.Certificate;
        var fingerprint = CertificateVaultService.Fingerprint(certificate);
        if (MessageBox.Show(this, $"{invitation.DisplayName}\n{fingerprint}\n\nFingerabdruck unabhängig mit der Person abgeglichen?", Title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        if (!group.Members.Contains(fingerprint)) { group.Members.Add(fingerprint); MarkChanged(); RefreshDirectory(); }
    }

    private void OpenAuditReview()
    {
        RequireStore();
        if (dirty) throw new InvalidOperationException("Gruppenänderungen zuerst speichern oder verwerfen.");
        var id = currentLibrary!.Value;
        using var lease = CentralGroupPolicyWorkflow.Acquire(id);
        CentralGroupPolicyWorkflow.RequireNoPending(id);
        var trust = OwnTrust(id);
        var authority = Store(id);
        authority.RequireLocalAuthority(trust);
        new KeyLibraryAuditReviewWindow(this, id, authority, trust).ShowDialog();
    }

    private void OpenKeyLibraryManagement()
    {
        if (store is null || checkpoint is null || currentLibrary is null)
            throw new InvalidOperationException("Bitte eine Verwaltung auswählen oder erstellen.");
        if (dirty)
            throw new InvalidOperationException("Gruppen-/Personenänderungen erst signiert speichern, bevor die Schlüsselbibliothek bearbeitet wird.");
        var id = currentLibrary.Value;
        KeyLibraryManagementWindow.ShowFor(this, localTrustDirectory, id);
        LoadAdministration(id, synchronizeOwnRegistration: false);
    }

    internal static OfflineGroupAdministrationStore Authority(string trustDirectory, Guid id) =>
        new(Path.Combine(trustDirectory, "Administrations", id.ToString("N") + ".admin.bin"),
            id, new WindowsGroupTrustProtection(id, signingAuthority: true));
    private OfflineGroupAdministrationStore Store(Guid id) => Authority(localTrustDirectory, id);
    private void RefreshLibraries()
    {
        loading = true;
        libraries.ItemsSource = Directory.Exists(localDirectory) ? Directory.EnumerateFiles(localDirectory, "*.admin.bin")
            .Select(path => Path.GetFileName(path).Replace(".admin.bin", "", StringComparison.Ordinal)).Where(name => Guid.TryParseExact(name, "N", out _)).Select(Guid.Parse).ToArray() : [];
        loading = false;
    }
    private void RequireStore()
    {
        if (store is null || checkpoint is null || currentLibrary is not Guid id)
            throw new InvalidOperationException("Bitte eine Verwaltung auswählen oder erstellen.");
        CentralGroupPolicyWorkflow.RequireNoPending(id);
    }
    private bool ConfirmDiscard() => !dirty || MessageBox.Show(this, "Den Entwurf mit allen Personen-, Geräte-, Gruppen- und Rechteänderungen verwerfen?", Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
    private void ShowError(Exception exception)
    {
        error.Text = exception.Message;
        errorArea.ScrollToTop();
    }

    private void Run(Action action)
    {
        try { error.Text = ""; action(); }
        catch (Exception e) { ShowError(e); }
        finally { RefreshActions(); }
    }
    private Button Action(string label, Action action) { var button = new Button { Content = label }; button.Click += (_, _) => Run(action); return button; }
    private static TextBlock Note(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
}
