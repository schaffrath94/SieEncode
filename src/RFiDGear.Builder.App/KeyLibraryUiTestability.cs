using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using RFiDGear.Builder.Core;
using Choice = RFiDGear.Builder.App.KeyLibraryAssignmentWindow.VaultChoice;

namespace RFiDGear.Builder.App;

public partial class MainWindow
{
    // Use the smoke test's private directory, synthetic certificates and fresh
    // administration. No store lookup, external desktop input, clipboard or server.
    private void VerifyKeyLibraryWindows(string directory, Guid id, string group,
        OfflineGroupAdministrationStore administration, OfflineGroupTrustStore trust,
        X509Certificate2 first, X509Certificate2 second, X509Certificate2 recovery,
        List<string> checks)
    {
        var path = Path.Combine(directory, "synthetic.key-library.vault.json");
        var policy = trust.LoadOffline();
        var groupName = policy.Policy.Groups.Single(g => g.Id == group).Name;
        var source = new Choice(id, group, path) { GroupName = groupName };
        IReadOnlyList<WindowsVaultIdentity> Identities() => new[] { first, second, recovery }
            .Select(c => new WindowsVaultIdentity("Test", CertificateVaultService.Fingerprint(c), new X509Certificate2(c))).ToArray();
        string Resolve(Guid library, string scope) => library == id && group == scope ? path :
            throw new InvalidOperationException("Unerwartete Bibliothek im UI-Test.");
        static T Find<T>(DependencyObject root, string name = "") where T : FrameworkElement =>
            DescendantsAndSelf(root).OfType<T>().Single(c => name.Length == 0 || c.Name == name);
        static Button ButtonFor(DependencyObject root, string caption) =>
            DescendantsAndSelf(root).OfType<Button>().Single(b => Equals(b.Content, caption));
        static void Click(Button b)
        {
            if (!b.IsEnabled || b.Visibility != Visibility.Visible)
                throw new InvalidOperationException("Aktion nicht verfügbar: " + b.Content);
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        static void Check(bool success, string reason)
        {
            if (!success) throw new InvalidOperationException("Schlüsselbibliothek · " + reason);
        }

        var empty = new KeyLibraryBrowseWindow(this, directory, () => [], Identities)
            { ShowInTaskbar = false, ShowActivated = false, Opacity = 0 };
        try
        {
            empty.Show();
            empty.UpdateLayout();
            VerifyAutomationContract(empty);
            Check(ButtonFor(empty, "Zugang einrichten").Visibility == Visibility.Visible &&
                ButtonFor(empty, "Kunden und Schlüssel verwalten").Visibility == Visibility.Collapsed &&
                !ButtonFor(empty, "Schlüsselwert anzeigen").IsEnabled, "Kein sicherer Ersteinstieg.");
            // A standalone unpublished test build can lack the distribution
            // documents. Check the real inline guide when run from a checkout
            // or from the installed Studio folder.
            if (TryFindDistributionRoot() is not null)
            {
                var readable = false;
                var guideCheck = empty.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
                {
                    if (empty.OwnedWindows.Cast<Window>().OfType<HelpDocumentWindow>().SingleOrDefault() is not { } help) return;
                    try
                    {
                        var text = DescendantsAndSelf(help).OfType<TextBox>().FirstOrDefault(b => b.IsReadOnly)?.Text;
                        readable = text?.Contains("Schlüsselzuordnung übernehmen", StringComparison.Ordinal) == true;
                    }
                    finally { help.Close(); }
                }));
                try { Click(ButtonFor(empty, "Anleitung")); }
                finally { guideCheck.Abort(); }
                Check(readable, "Die integrierte Anleitung ist nicht lesbar.");
                checks.Add("Schlüsselbibliothek · integrierte Anleitung aus dem Ersteinstieg geöffnet und gelesen.");
            }
            Click(ButtonFor(empty, "Zugang einrichten"));
            Check(empty.SetupRequested && !File.Exists(path), "Einrichtung hat ohne Bestätigung einen Bestand angelegt.");
        }
        finally { empty.Close(); }

        // An offline registration is visible to the member even without a
        // project, vault or server. It is not a usable station/project source.
        Choice[] Registered() => KeyLibraryAssignmentWindow.IncludeRegistrations(directory, [], Identities, true);
        var pendingSource = Registered().Single();
        Check(pendingSource.RegistrationOnly && pendingSource.LibraryId == id && pendingSource.GroupId == group &&
            !KeyLibraryAssignmentWindow.IncludeRegistrations(directory, [], Identities, false).Any() &&
            !KeyLibraryAssignmentWindow.IncludeRegistrations(directory, [], () =>
                [new("Test", CertificateVaultService.Fingerprint(recovery), new X509Certificate2(recovery))], true).Any(),
            "Registrierung fehlt, wurde als Projektquelle verwendet oder einem Recovery-Gerät angeboten.");
        var registered = new KeyLibraryBrowseWindow(this, directory, Registered, Identities)
            { ShowInTaskbar = false, ShowActivated = false, Opacity = 0, Width = 805, Height = 610 };
        try
        {
            registered.Show();
            registered.UpdateLayout();
            VerifyAutomationContract(registered);
            var picker = Find<KeyLibraryDevicePicker>(registered);
            var connect = ButtonFor(registered, "Zentralverbindung einrichten oder ändern");
            Check(picker.SelectedIndex == -1 && !connect.IsEnabled, "Verbindung ohne Gerätewahl angeboten.");
            picker.SelectedIndex = 0;
            registered.UpdateLayout();
            Check(connect.IsVisible && !ButtonFor(registered, "Schlüsselwert anzeigen").IsEnabled &&
                Find<TextBlock>(registered, "LibrarySync").Text.Contains("Zentralverbindung fehlt", StringComparison.Ordinal),
                "Nachträgliche Einrichtung nicht erreichbar.");
            Exception? dialogFailure = null;
            var checkedDialog = false;
            var probe = registered.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                var dialog = registered.OwnedWindows.Cast<Window>().SingleOrDefault();
                if (dialog is null) return;
                try
                {
                    VerifyAutomationContract(dialog);
                    var fields = Find<KeyLibraryConnectionFields>(dialog);
                    var address = Find<TextBox>(dialog, "LibraryHttpsOrigin");
                    var pin = Find<TextBox>(dialog, "LibraryServerPin");
                    var confirmed = Find<CheckBox>(dialog, "LibraryConnectionConfirmed");
                    var save = ButtonFor(dialog, "Bestätigte Zentralverbindung speichern");
                    Check(fields.Read(id, optional: true) is null && confirmed.IsChecked == false,
                        "Optionale Einrichtung hat Vorgaben übernommen.");
                    address.Text = "http://localhost:7443/";
                    pin.Text = new string('A', 64);
                    confirmed.IsChecked = true;
                    Click(save);
                    Check(Find<TextBlock>(dialog, "ConnectionError").Text.Contains("HTTPS", StringComparison.Ordinal),
                        "Ungültige Adresse akzeptiert.");
                    address.Text = "https://localhost:7443/";
                    Check(confirmed.IsChecked == false, "Adresswechsel hat die Bestätigung übernommen.");
                    confirmed.IsChecked = true;
                    pin.Text = new string('B', 64);
                    Click(save);
                    Check(confirmed.IsChecked == false && Find<TextBlock>(dialog, "ConnectionError").Text.Contains("unabhängig", StringComparison.Ordinal),
                        "Neuer Fingerabdruck ohne unabhängige Bestätigung.");
                    confirmed.IsChecked = true;
                    Check(fields.Read(id, optional: false) == new KeyLibrarySyncEndpoint(id, address.Text, pin.Text),
                        "Bestätigte Angaben wurden verändert.");
                    checkedDialog = true;
                }
                catch (Exception ex) { dialogFailure = ex; }
                finally { dialog.Close(); }
            }));
            try { Click(connect); }
            finally { probe.Abort(); }
            if (dialogFailure is not null) throw dialogFailure;
            Check(checkedDialog && CentralGroupPolicyWorkflow.Endpoint(id) is null &&
                !File.Exists(pendingSource.Path) && trust.LoadOffline().Checkpoint == policy.Checkpoint,
                "Abbruch änderte Registrierung, Bestand oder Serververbindung.");
        }
        finally { registered.Close(); }
        checks.Add("Schlüsselbibliothek · registrierte Gruppe ohne Projekt, persönliche Gerätewahl, neue Bestätigung für Adress- und Zertifikatswechsel, Abbruch ohne Speicherung.");

        using (CentralGroupPolicyWorkflow.Acquire(id))
        {
            var window = new KeyLibraryManagementWindow(this, administration, trust, id,
                identities: Identities, resolveVault: Resolve);
            try
            {
                VerifyAutomationContract(window);
                var device = Find<KeyLibraryDevicePicker>(window);
                var create = ButtonFor(window, "Bibliothek anlegen");
                Check(device.Items.Count == 2 && device.SelectedIndex == -1 && !create.IsEnabled,
                    "Gerät vorgewählt oder Recovery als persönliches Gerät angeboten.");
                device.SelectedIndex = 0;
                Check(create.IsEnabled && create.Visibility == Visibility.Visible && !File.Exists(path),
                    "Erstmaliges Anlegen fehlt oder wurde ohne Auftrag ausgeführt.");
            }
            finally { window.Close(); }
            var initial = new KeyLibraryVaultPayload(new(id, 1, []), []);
            var change = administration.SignKeyLibraryMutation(trust, "create", group, FileRevision.Missing, initial);
            KeyLibraryVaultStore.Create(path, initial, trust, group, [first], DateTimeOffset.UtcNow, change, administration);
        }
        checks.Add("Schlüsselbibliothek · Einrichtung, zwei persönliche Geräte ohne automatische Vorwahl und getrennter Recovery-Zugang.");

        var firstFingerprint = CertificateVaultService.Fingerprint(first);
        using (CentralGroupPolicyWorkflow.Acquire(id))
        {
            var window = new KeyLibraryManagementWindow(this, administration, trust, id, group,
                firstFingerprint, Identities, Resolve) { ShowInTaskbar = false, ShowActivated = false, Opacity = 0 };
            try
            {
                window.Show();
                window.UpdateLayout();
                VerifyAutomationContract(window);
                var table = Find<KeyLibraryTable>(window);
                var grid = Find<DataGrid>(table);
                var generate = ButtonFor(window, "Schlüssel erzeugen");
                var reveal = ButtonFor(window, "Schlüsselwert anzeigen");
                var revision = Find<TextBlock>(window, "ManagementLocal");
                var error = Find<TextBlock>(window, "ManagementError");
                var filter = Find<TextBox>(table, "LibrarySearch");
                Check(table.IsVisible && !generate.IsEnabled && !table.HasCustomers && !reveal.IsEnabled,
                    "Leere Bibliothek bietet Schlüssel ohne Kunden an.");

                // Complete only this test window's in-process WPF prompt.
                void Prompt(string action, string? caption, Action<Window>? fill = null)
                {
                    var button = ButtonFor(window, action);
                    var finished = false;
                    Exception? failure = null;
                    var work = window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
                    {
                        var prompt = window.OwnedWindows.Cast<Window>().SingleOrDefault(w => w.IsVisible);
                        try
                        {
                            if (prompt is null) throw new InvalidOperationException("Eingabedialog fehlt.");
                            fill?.Invoke(prompt);
                            if (caption is null) prompt.Close();
                            else Click(ButtonFor(prompt, caption));
                            finished = !prompt.IsVisible;
                        }
                        catch (Exception ex) { failure = ex; }
                        finally { if (prompt?.IsVisible == true) prompt.Close(); }
                    }));
                    try { Click(button); }
                    finally { work.Abort(); }
                    if (failure is not null) throw failure;
                    Check(finished, "Dialog nicht abgeschlossen: " + action);
                    window.UpdateLayout();
                }

                Prompt("Kunde anlegen", "OK", w => Find<TextBox>(w).Text = "Beispiel Nord");
                Check(table.CustomerName == "Beispiel Nord" && generate.IsEnabled, "Kunde nicht übernommen.");
                Prompt("Schlüssel erzeugen", "Übernehmen", w =>
                {
                    var fields = DescendantsAndSelf(w).OfType<TextBox>().ToArray();
                    fields[0].Text = "Zutritt"; fields[1].Text = "PICC"; fields[2].Text = "SIPORT";
                });
                var key = table.SelectedKey ?? throw new InvalidOperationException("Neuer Schlüssel nicht ausgewählt.");
                // Simulate denied re-authorization before any clipboard access.
                var denied = new KeyLibrarySecretViewWindow(window, key, "synthetic", true,
                    () => throw new CryptographicException("Freigabe entzogen."));
                try
                {
                    var copy = ButtonFor(denied, "Für Hostkonfiguration kopieren");
                    Click(copy);
                try { denied.RequireValidAccess(); throw new InvalidOperationException("Fenster meldet trotz abgewiesener Kopie einen gültigen Zugang."); }
                catch (CryptographicException) { }
                    Check(!copy.IsEnabled && Find<TextBlock>(denied, "VisibleSecret").Text.Length == 0 &&
                        Find<TextBlock>(denied, "CopyStatus").Text.Contains("nicht bestätigt", StringComparison.Ordinal),
                        "Kopierfehler lässt einen Wert sichtbar oder eine weitere Kopie zu.");
                }
                finally { denied.Close(); }
                checks.Add("Schlüsselbibliothek · fehlgeschlagene Kopierfreigabe verbirgt die Anzeige und sperrt die Aktion ohne Zwischenablagezugriff.");
                Check(key.Version == 1 && key.CustomerId == table.CustomerId && !reveal.IsEnabled,
                    "Falsche Kundenzuordnung oder unberechtigte Anzeige in der Hauptverwaltung.");
                Prompt("Neue Version erzeugen", "Übernehmen");
                Check(table.SelectedKey is { Version: 2 } next && next.KeyId == key.KeyId &&
                    table.CustomerId == key.CustomerId && grid.Items.Count == 2 && !reveal.IsEnabled,
                    "Neue Version oder Kundenauswahl verloren.");
                Prompt("Kunde anlegen", "OK", w => Find<TextBox>(w).Text = "Beispiel Süd");
                Check(table.CustomerName == "Beispiel Süd" && grid.Items.Count == 0 && table.SelectedKey is null,
                    "Beim Kundenwechsel blieb ein fremder Schlüssel ausgewählt.");
                Prompt("Schlüssel importieren", "Übernehmen", w =>
                {
                    DescendantsAndSelf(w).OfType<TextBox>().First().Text = "Zutritt";
                    Find<PasswordBox>(w).Password = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
                });
                Check(table.SelectedKey?.CustomerId == table.CustomerId && table.SelectedKey?.KeyId != key.KeyId &&
                    grid.Items.Count == 1 && revision.Text.Contains("Katalog 6", StringComparison.Ordinal),
                    "Import im falschen Kunden oder lokale Revision nicht sichtbar.");
                var beforeCancel = ConcurrentFileWriter.Capture(path);
                Prompt("Neue Version importieren", null);
                Check(ConcurrentFileWriter.Capture(path) == beforeCancel && table.SelectedKey?.Version == 1,
                    "Abbruch hat die Auswahl oder den Bestand geändert.");
                Prompt("Kunde anlegen", "OK", w => Find<TextBox>(w).Text = "Beispiel Nord");
                Check(error.Text.Contains("bereits vorhanden", StringComparison.Ordinal) &&
                    ConcurrentFileWriter.Capture(path) == beforeCancel && table.SelectedKey?.Version == 1 &&
                    table.CustomerName == "Beispiel Süd", "Doppelter Kundenname hat Auswahl oder Katalog geändert.");
                Click(ButtonFor(window, "Aktualisieren"));
                Check(error.Text.Length == 0 && table.CustomerName == "Beispiel Süd" && table.SelectedKey?.Version == 1,
                    "Aktualisieren verlor die Auswahl oder behielt den alten Fehler.");
                Click(ButtonFor(table, "Zurücksetzen"));
                Check(grid.Items.Count == 3 && !generate.IsEnabled, "Ohne Kundenfilter ist eine Neuanlage möglich.");
                filter.Text = "siport";
                Check(grid.Items.Count == 2 && table.SelectedKey is null && !reveal.IsEnabled,
                    "Suche hält eine fremde Auswahl aktiv.");
                grid.SelectedIndex = 0;
                Check(table.SelectedKey?.KeyId == key.KeyId && table.SelectedKey.Version == 2,
                    "Neueste Version nicht zuerst angezeigt.");
                filter.Text = key.KeyId.ToString("D");
                Check(table.SelectedKey?.Version == 2 && grid.Items.Count == 2 && !reveal.IsEnabled,
                    "ID-Suche hat die exakte Version gewechselt.");
                filter.Clear();
                window.UpdateLayout();
                Check(grid.ActualHeight >= 100 && grid.ActualWidth > 640, "Tabelle nicht sichtbar.");
                window.Width = 805; window.Height = 610;
                window.UpdateLayout();
                Check(grid.ActualHeight >= 110, "Tabelle bei kleiner Fensterhöhe verdeckt.");
                var edit = ButtonFor(window, "Neue Version erzeugen");
                Check(edit.TranslatePoint(new Point(0, edit.ActualHeight), (UIElement)window.Content).Y <=
                    ((FrameworkElement)window.Content).ActualHeight + 1, "Versionsaktionen am unteren Rand verdeckt.");
                window.Width = 1080; window.Height = 790;
                window.UpdateLayout();
                checks.Add("Schlüsselbibliothek · Kundenwechsel, Erzeugung, Import, neue Version, Abbruch, gleichnamige Schlüssel, ID- und Hostsuche im Verwaltungsdialog.");

                var current = KeyLibraryVaultStore.Load(path, trust, group, [first], requireFull: true);
                var other = KeyLibraryEditing.AddCustomer(current, "Änderung an anderer Stelle").Next;
                var signed = administration.SignKeyLibraryMutation(trust, "update", group, beforeCancel, other);
                var newerFile = KeyLibraryVaultStore.Update(path, other, trust, group, [first], beforeCancel,
                    DateTimeOffset.UtcNow, signed, administration);
                Prompt("Kunde anlegen", "OK", w => Find<TextBox>(w).Text = "Veralteter Entwurf");
                Check(ConcurrentFileWriter.Capture(path) == newerFile && error.Text.Length > 0 &&
                    !generate.IsEnabled && table.SelectedKey is null, "Veralteter Dialog übernahm eine fremde Revision.");
                Click(ButtonFor(window, "Aktualisieren"));
                Check(error.Text.Length == 0 && revision.Text.Contains("Katalog 7", StringComparison.Ordinal),
                    "Aktualisieren nach Revisionskonflikt fehlgeschlagen.");
                checks.Add("Schlüsselbibliothek · Änderung seit Dialogöffnung abgewiesen, neuere Datei unverändert, manuelle Aktualisierung erfolgreich.");
            }
            finally { window.Close(); }
        }

        var available = new[] { source };
        var browser = new KeyLibraryBrowseWindow(this, directory, () => available, Identities);
        try
        {
            VerifyAutomationContract(browser);
            var device = Find<KeyLibraryDevicePicker>(browser);
            var table = Find<KeyLibraryTable>(browser);
            var grid = Find<DataGrid>(table);
            var reveal = ButtonFor(browser, "Schlüsselwert anzeigen");
            var manage = ButtonFor(browser, "Kunden und Schlüssel verwalten");
            Check(device.Items.Count == 2 && device.SelectedIndex == -1 && grid.Items.Count == 0 &&
                manage.Visibility == Visibility.Visible, "Leseansicht hat eine Identität vorgewählt oder Verwaltung versteckt.");
            device.SelectedIndex = 1;
            Check(grid.Items.Count == 3 && device.Access?.DeviceFingerprint == CertificateVaultService.Fingerprint(second),
                "Die Wahl des zweiten persönlichen Geräts wurde nicht berücksichtigt.");
            grid.SelectedIndex = 0;
            Check(!reveal.IsEnabled && table.SelectedKey is not null, "Unberechtigte Anzeige im Lesedialog.");
            var key = table.SelectedKey!;
            var sample = new KeyLibrarySnapshot(id, 8, [key, key with { Version = 3, Status = KeyLibraryContracts.Retired }]);
            table.SetCatalog(sample);
            grid.SelectedIndex = 0;
            Find<CheckBox>(table, "ActiveVersionsOnly").IsChecked = true;
            Check(grid.Items.Count == 1 && table.SelectedKey is null, "Ausgeblendete historische Auswahl blieb aktiv.");
            available = [];
            Click(ButtonFor(browser, "Aktualisieren"));
            Check(grid.Items.Count == 0 && !reveal.IsEnabled && manage.Visibility == Visibility.Collapsed &&
                Find<TextBlock>(browser, "LibraryPermissions").Text.Contains("noch keine", StringComparison.Ordinal),
                "Nach Quellenverlust blieben Katalog, Aktion oder Berechtigungsanzeige erhalten.");
        }
        finally { browser.Close(); }
        checks.Add("Schlüsselbibliothek · explizite Gerätewahl, keine Klartextfreigabe, aktive Versionen und Rücknahme der Anzeige nach Quellenverlust.");

        // Project assignment must follow the same explicit device choice. The
        // new project exercises transport and target slots, including two customers.
        var profiles = LoadProfileLibrary();
        var draft = ProjectDraftFactory.Create(profiles, "Testprojekt Bibliothek");
        var required = ProjectKeyLibraryResolution.RequiredSlots(draft, profiles);
        var library = KeyLibraryVaultStore.Load(path, trust, group, [first], requireFull: true);
        var north = library.Catalog.Customers.Single(c => c.Name == "Beispiel Nord").CustomerId;
        var south = library.Catalog.Customers.Single(c => c.Name == "Beispiel Süd").CustomerId;
        // Only metadata is passed to the final rights review. Duplicate
        // display names must not hide a different person or their scope.
        var existing = policy.Policy.People.Single();
        var originalGroup = policy.Policy.Groups.Single(g => g.Id == group);
        var full = existing with { AllKeyLibraryCustomers = true };
        var partial = new OfflineVaultPerson("limited", existing.Name, true, [existing.Devices.Last()])
        {
            KeyLibraryCustomers = [south], AllowKeyLibraryView = true
        };
        var disabled = new OfflineVaultPerson("inactive", "Test inaktiv", false, []) { AllKeyLibraryCustomers = true };
        var proposed = policy.Policy with
        {
            Revision = checked(policy.Checkpoint.Revision + 1), CustomerScopesEnabled = true,
            People = [full with { Devices = [existing.Devices.First()] }, partial, disabled],
            Groups = [originalGroup with { Members = [full.Id, partial.Id, disabled.Id] }]
        };
        var reviewed = new CentralKeyLibraryHead(id, 1, ConcurrentFileWriter.Capture(path).Sha256, group,
            policy.Checkpoint, library.Catalog.Revision);
        var review = new CustomerScopeReviewWindow(this, reviewed, library.Catalog, policy.Policy, proposed)
            { ShowInTaskbar = false, ShowActivated = false, Opacity = 0, Width = 805, Height = 530 };
        try
        {
            review.Show();
            review.UpdateLayout();
            VerifyAutomationContract(review);
            var people = Find<ListBox>(review, "ReviewPeople");
            var detail = Find<TextBox>(review, "ReviewScope");
            var save = ButtonFor(review, "Signieren und zentral übernehmen");
            Check(!save.IsEnabled && save.IsVisible && people.ActualHeight > 40 && people.Items.Count == 3 &&
                detail.Text.Contains(full.Id, StringComparison.Ordinal) && detail.Text.Contains("auch künftige", StringComparison.Ordinal),
                "Vollzugang ist in der Vorschau nicht eindeutig oder ohne Prüfung freigegeben.");
            people.SelectedIndex = 1;
            Check(detail.Text.Contains(partial.Id, StringComparison.Ordinal) && detail.Text.Contains(south.ToString("D"), StringComparison.Ordinal) &&
                !detail.Text.Contains(north.ToString("D"), StringComparison.Ordinal) && detail.Text.Contains("Nur Anzeigen", StringComparison.Ordinal) &&
                detail.Text.Contains(partial.Devices.Single().Fingerprint, StringComparison.Ordinal),
                "Kunden- oder Bedienfreigabe in der Vorschau verwechselt.");
            people.SelectedIndex = 2;
            Check(detail.Text.Contains("deaktiviert", StringComparison.Ordinal), "Ruhender Vollzugang nicht erkennbar.");
            var confirm = Find<CheckBox>(review);
            confirm.IsChecked = true;
            Check(save.IsEnabled, "Bestätigung ohne Wirkung.");
            confirm.IsChecked = false;
            Check(!save.IsEnabled, "Widerrufene Bestätigung weiter gültig.");
            CentralGroupPolicyWorkflow.RequireReviewedHead(reviewed, reviewed with { });
            try
            {
                CentralGroupPolicyWorkflow.RequireReviewedHead(reviewed, reviewed with { CentralRevision = 2 });
                throw new Exception("Stale customer review accepted.");
            }
            catch (InvalidOperationException) { }
        }
        finally { review.Close(); }
        Check(trust.LoadOffline().Checkpoint == policy.Checkpoint && ConcurrentFileWriter.Capture(path).Sha256 == reviewed.CiphertextSha256,
            "Vorschau verändert Rechte oder Bestand.");
        checks.Add("Schlüsselbibliothek · Kundenfreigaben vor Signatur, gleichnamige Personen, ruhender Zugang, Bestätigungsrücknahme und veraltete Zentralrevision.");

        foreach (var type in required.Values.Distinct())
        {
            if (library.Catalog.Keys.Any(k => k.KeyType == type)) continue;
            var expected = ConcurrentFileWriter.Capture(path);
            library = KeyLibraryEditing.GenerateNew(library, north, "Transport " + type, type, "", "").Next;
            var signed = administration.SignKeyLibraryMutation(trust, "update", group, expected, library);
            KeyLibraryVaultStore.Update(path, library, trust, group, [first], expected, DateTimeOffset.UtcNow, signed, administration);
        }
        var originalFile = ConcurrentFileWriter.Capture(path);
        var secondPresent = true;
        IReadOnlyList<WindowsVaultIdentity> AvailableDevices() => secondPresent ? Identities() :
            [new("Test", firstFingerprint, new X509Certificate2(first))];
        var assignment = new KeyLibraryAssignmentWindow(this, draft, profiles, directory, () => [source], AvailableDevices)
            { ShowInTaskbar = false, ShowActivated = false, Opacity = 0 };
        Exception? assignmentFailure = null;
        var assignmentWork = assignment.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            try
            {
                var picker = Find<KeyLibraryDevicePicker>(assignment);
                var accept = ButtonFor(assignment, "Schlüsselzuordnung übernehmen");
                var message = Find<TextBlock>(assignment, "AssignmentStatus");
                var search = Find<TextBox>(assignment, "AssignmentSearch");
                var review = ButtonFor(assignment, "Auswahl prüfen");
                var confirm = Find<CheckBox>(assignment, "ConfirmAssignment");
                ComboBox[] Slots() => DescendantsAndSelf(assignment).OfType<ComboBox>()
                    .Where(b => b.Tag is string slot && required.ContainsKey(slot)).ToArray();
                Check(picker.SelectedIndex == -1 && Slots().Length == 0 && !accept.IsEnabled,
                    "Projektzuordnung verwendet ungefragt einen persönlichen Zugang.");
                picker.SelectedIndex = 1;
                VerifyAutomationContract(assignment);
                void Assign()
                {
                    var boxes = Slots();
                    Check(boxes.Length == required.Count && !accept.IsEnabled && boxes.All(b => b.SelectedIndex < 0),
                        "Schlüsselplätze fehlen oder wurden beim Gerätewechsel vorbelegt.");
                    Check(!review.IsEnabled && !accept.IsEnabled, "Unvollständige Zuordnung freigegeben.");
                    search.Text = "Beispiel Nord";
                    Check(boxes.All(b => b.SelectedIndex < 0 && b.Items.Count > 0),
                        "Filter hat automatisch zugeordnet oder passende Versionen entfernt.");
                    search.Clear();
                    foreach (var box in boxes)
                    {
                        var slot = (string)box.Tag;
                        var customer = slot == ProjectKeyLibraryResolution.ProductivePicc ? south : north;
                        var key = library.Catalog.Keys.First(k => k.CustomerId == customer && k.KeyType == required[slot] &&
                            k.Status == KeyLibraryContracts.Active);
                        box.SelectedValue = new KeyLibraryAddress(key.KeyId, key.Version);
                    }
                    Check(!accept.IsEnabled && review.IsEnabled && message.Text.Contains("2 Kunden", StringComparison.Ordinal),
                        "Kundenübergreifende Zuordnung ist nicht erkennbar.");
                    var selected = boxes.Select(b => b.SelectedValue).ToArray();
                    search.Text = "Kein Treffer im Test";
                    Check(boxes.All(b => b.Items.Count == 1) && boxes.Select(b => b.SelectedValue).SequenceEqual(selected),
                        "Schlüsselfilter hat eine gesetzte Version verändert.");
                    Click(ButtonFor(assignment, "Filter löschen"));
                    Click(review);
                    Check(!accept.IsEnabled && confirm.Visibility == Visibility.Visible, "Mehrere Kunden ohne Abgleich freigegeben.");
                    TeamUi.Click(confirm);
                    Click(ButtonFor(assignment, "Auswahl bearbeiten"));
                    Check(confirm.IsChecked != true && !accept.IsEnabled && boxes.Select(b => b.SelectedValue).SequenceEqual(selected),
                        "Rückkehr zur Auswahl hat Versionen verloren oder die Bestätigung beibehalten.");
                    Click(review);
                    TeamUi.Click(confirm);
                    Check(accept.IsEnabled, "Bestätigte Zuordnung gesperrt.");
                }
                Assign();
                secondPresent = false;
                Click(accept);
                Check(!accept.IsEnabled && assignment.SelectedCatalog is null && message.Text.Contains("fehlt", StringComparison.Ordinal),
                    "Ein anderes Gerät hat eine bereits getroffene Zuordnung übernommen.");
                picker.SelectedIndex = 0;
                Assign();
                Click(accept);
            }
            catch (Exception ex) { assignmentFailure = ex; }
            finally { if (assignment.IsVisible) assignment.Close(); }
        }));
        try { assignment.ShowDialog(); }
        finally { assignmentWork.Abort(); }
        if (assignmentFailure is not null) throw assignmentFailure;
        Check(assignment.SelectedCatalog is not null && assignment.SelectedBindings?.Length == required.Count &&
            ConcurrentFileWriter.Capture(path) == originalFile, "Projektzuordnung hat die Bibliothek geändert.");
        var bound = ProjectKeyLibraryResolution.Bind(draft, profiles, assignment.SelectedCatalog!,
            assignment.SelectedCustomerId, assignment.SelectedBindings!);
        ProjectKeyLibraryResolution.EnsureSafeStoredProject(bound);
        Check(bound.Project.KeyLibrary!.Bindings.Single(b => b.Slot == ProjectKeyLibraryResolution.ProductivePicc).CustomerId == south,
            "Kunde des Zielschlüssels ging beim Übernehmen verloren.");
        checks.Add("Schlüsselbibliothek · Projektzuordnung mit zwei Kunden, entferntem Gerät, erneuter Auswahl und schlüsselfreier Projektbindung.");
        VerifyPersonalAccess(directory, administration.ExportPublic(), first, second, recovery, bound, checks);
        VerifyProjectCreation(directory, administration.ExportPublic(), source, library.Catalog, first, north, assignment,
            (address, status) =>
            {
                var previous = ConcurrentFileWriter.Capture(path);
                var next = KeyLibraryEditing.SetStatus(library, address, status);
                var mutation = administration.SignKeyLibraryMutation(trust, "update", group, previous, next);
                KeyLibraryVaultStore.Update(path, next, trust, group, [first], previous, DateTimeOffset.UtcNow, mutation, administration);
                library = next;
            }, checks);
    }
}
