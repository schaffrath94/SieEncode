using System.IO;
using System.Security.Cryptography.X509Certificates;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.App;

public partial class MainWindow
{
    // Use the member's isolated DPAPI directory, test vault and synthetic certificate throughout.
    // The safe project check creates a disposable build. No reader or Runtime is launched.
    private void VerifyProjectCreation(string directory, GroupEnrollmentPackage package,
        KeyLibraryAssignmentWindow.VaultChoice source, KeyLibrarySnapshot catalog, X509Certificate2 certificate,
        Guid customer, KeyLibraryAssignmentWindow earlierChoice, Action<KeyLibraryAddress, string> changeStatus,
        List<string> checks)
    {
        static void Check(bool success, string reason)
        {
            if (!success) throw new InvalidOperationException("Projektanlage · " + reason);
        }

        VerifyPersonalColleagueProject(Path.Combine(directory, "personal-project"), certificate, checks);
        var root = Path.Combine(directory, "new-project");
        var hasIdentity = false;
        IReadOnlyList<WindowsVaultIdentity> Identities() => hasIdentity
            ? [new("Testgerät", CertificateVaultService.Fingerprint(certificate), new X509Certificate2(certificate))] : [];
        var screen = App.CreateIsolatedTestWindow("Home", root, Identities);
        screen.loadEditorVaultIdentities = Identities;
        screen.projectLibrarySources = () => [];
        screen.Owner = this;
        screen.ShowActivated = screen.ShowInTaskbar = false;
        screen.Opacity = 0;
        screen.Width = screen.MinWidth;
        screen.Height = screen.MinHeight;
        var vaultBefore = ConcurrentFileWriter.Capture(source.Path);
        try
        {
            screen.BeginColleagueProject(root, package, () => hasIdentity = true, checks);
            Check(screen.currentPage == "Editor" && screen.EditorChooseLibraryButton.IsVisible &&
                screen.EditorGenerateKeysButton.IsVisible && !screen.EditorUnlockVaultButton.IsVisible &&
                !screen.EditorBuildButton.IsEnabled && screen.editorProject?.Project.KeyLibrary is null,
                "Der neue Entwurf bietet nicht beide unabhängigen Wege an.");
            var roles = new ApplicationDefinition
            {
                KeyCount = 4,
                Files = [new FileDefinition
                {
                    Id = 11, Name = "Testdatei",
                    Access = new() { Read = 2, Write = 1, ReadWrite = 2, Change = 0 },
                    CreationSettings = new() { Access = new() { Read = 3, Write = 3, ReadWrite = 3, Change = 3 } }
                }]
            };
            Check(ApplicationKeyUsage.For(roles, 0).Summary == "Anwendungsmaster, Rechte ändern" &&
                ApplicationKeyUsage.For(roles, 1).Summary == "Schreiben" &&
                ApplicationKeyUsage.For(roles, 2).Files == "Datei 0B (HEX) · Testdatei · Lesen, Lesen/Schreiben" &&
                ApplicationKeyUsage.For(roles, 3).Files == "" && screen.EditorValuesHint.Text.Contains("je Karte"),
                "Dateirechte im Zielzustand oder Abgrenzung der je Karte erforderlichen Daten fehlerhaft.");
            var name = "Testanlage Bibliothek";
            screen.EditorProjectName.Text = "";
            TeamUi.Click(screen.EditorGoToStep);
            Check(screen.editorStepTarget == screen.EditorProjectName && screen.EditorNextStep.Text.Contains("Projektname fehlt"),
                "Pflichtfeld Projektname nicht erreichbar.");
            screen.EditorProjectName.Text = name;
            screen.PageEditor.ScrollToTop();
            TeamUi.Click(screen.EditorGoToStep);
            screen.UpdateLayout();
            Check(screen.editorStepTarget == screen.EditorKeySection && screen.PageEditor.VerticalOffset > 0 &&
                screen.EditorChooseLibraryButton.TranslatePoint(new Point(0, screen.EditorChooseLibraryButton.ActualHeight),
                    screen.PageEditor).Y <= screen.PageEditor.ActualHeight &&
                string.IsNullOrEmpty(screen.editorSourcePath), "Sprung zur Schlüsselquelle hat Aktion ausgelöst oder ist wirkungslos.");

            var draft = screen.editorProject!;
            Assign(dialog =>
            {
                var setup = ActionFor(dialog, "Zugang einrichten");
                Check(setup.IsVisible && !ActionFor(dialog, "Auswahl prüfen").IsEnabled, "Einrichtung ohne Bestand fehlt.");
                TeamUi.Click(setup);
            });
            Check(screen.currentPage == "Settings" && screen.PageSettings.SelectedItem == screen.PersonalAccessTab &&
                ReferenceEquals(draft, screen.editorProject) && screen.editorDirty && screen.StatusText.Text.Contains("← Zurück"),
                "Einrichtung hat Entwurf verworfen oder Rückweg fehlt.");
            screen.ColleagueClick(screen.BackButton);
            Check(screen.currentPage == "Editor" && screen.EditorProjectName.Text == name &&
                ReferenceEquals(draft, screen.editorProject), "Rückweg aus der Zugangseinrichtung verliert das Projekt.");
            screen.projectLibrarySources = () => KeyLibraryAssignmentWindow.IncludeRegistrations(
                screen.localGroupTrustDirectory, [source], Identities, false);
            var required = ProjectKeyLibraryResolution.RequiredSlots(draft, screen.editorLibrary!);
            ComboBox[] Slots(DependencyObject dialog) => DescendantsAndSelf(dialog).OfType<ComboBox>()
                .Where(box => box.Tag is string id && required.ContainsKey(id)).ToArray();
            KeyLibraryAddress KeyFor(string slot)
            {
                var key = catalog.Keys.Where(k => k.CustomerId == customer && k.KeyType == required[slot] &&
                    k.Status == KeyLibraryContracts.Active).OrderByDescending(k => k.Version).First();
                return new(key.KeyId, key.Version);
            }
            Assign(dialog =>
            {
                var boxes = Slots(dialog);
                Check(boxes.Length == required.Count && boxes.All(b => b.SelectedIndex < 0), "Ungefragte erste Schlüsselwahl.");
                TeamUi.Click(ActionFor(dialog, "Zum nächsten offenen Platz"));
                boxes[0].SelectedValue = KeyFor((string)boxes[0].Tag);
                TeamUi.Click(ActionFor(dialog, "Abbrechen"));
            });
            Check(ReferenceEquals(screen.editorProject, draft) && draft.Project.KeyLibrary is null &&
                screen.editorDirty && screen.EditorProjectName.Text == name, "Abbruch hat den Entwurf geändert.");
            checks.Add("Projektanlage · Pflichtfeld und Navigation, beide Schlüsselquellen, fehlender Bestand und Abbruch ohne Entwurfsverlust.");

            Assign(dialog =>
            {
                dialog.Width = 760; dialog.Height = 580;
                dialog.UpdateLayout();
                var rights = DescendantsAndSelf(dialog).OfType<Expander>().First(e => Equals(e.Header, "Rechte je Datei"));
                rights.IsExpanded = true;
                rights.BringIntoView();
                dialog.UpdateLayout();
                Check(rights.Content is TextBlock text && text.Text.Contains("Datei") && text.Text.Contains("Rechte ändern"),
                    "Dateirechte eines Anwendungsschlüssels fehlen im Dialog.");
                rights.IsExpanded = false;
                var search = DescendantsAndSelf(dialog).OfType<TextBox>().Single(b => b.Name == "AssignmentSearch");
                var boxes = Slots(dialog);
                search.Text = KeyFor((string)boxes[0].Tag).KeyId.ToString("N");
                Check(boxes[0].Items.Count > 0 && boxes.All(b => b.SelectedIndex < 0), "Suche nach ID hat falsche Vorauswahl erzeugt.");
                search.Clear();
                foreach (var box in boxes) box.SelectedValue = KeyFor((string)box.Tag);
                TeamUi.Click(ActionFor(dialog, "Auswahl prüfen"));
                var accept = ActionFor(dialog, "Schlüsselzuordnung übernehmen");
                VerifyAutomationContract(dialog);
                dialog.UpdateLayout();
                Check(accept.IsEnabled && accept.IsVisible && !search.IsVisible, "Eindeutige Einzelkundenzuordnung fehlt.");
                TeamUi.Click(accept);
            });
            var project = screen.editorProject!;
            var binding = project.Project.KeyLibrary ?? throw new InvalidOperationException("Zuordnung nicht übernommen.");
            ProjectKeyLibraryResolution.EnsureSafeStoredProject(project);
            Check(binding.Bindings.Length == required.Count && binding.Bindings.All(b => b.Key == KeyFor(b.Slot)) &&
                screen.editorDirty && screen.editorVaultPayload is null && screen.EditorBuildButton.IsEnabled &&
                !screen.EditorGenerateKeysButton.IsVisible && !screen.EditorInitialKeySection.IsVisible &&
                screen.EditorReferenceSummary.Text.Contains(binding.LibraryId.ToString("D")) &&
                screen.EditorReferenceSummary.Text.Contains("Version 2") && screen.EditorProjectName.Text == name,
                "Exakte Referenzen oder Trennung der Schlüsselquellen fehlen.");
            screen.ColleagueClick(screen.EditorSaveButton);
            var projectFile = screen.editorSourcePath;
            var saved = ProjectJson.Load(projectFile);
            ProjectKeyLibraryResolution.EnsureSafeStoredProject(saved);
            var savedHash = ConcurrentFileWriter.Capture(projectFile);
            Check(!screen.editorDirty && saved.Project.KeyLibrary!.Bindings.SequenceEqual(binding.Bindings) &&
                !File.Exists(ProjectKeyVault.GetPath(projectFile)), "Projekt speichert falsche Quelle.");
            screen.ColleagueClick(screen.EditorBuildButton);
            Check(screen.EditorValidation.Text.Contains("BIBLIOTHEKSBUILD OK") &&
                !Directory.EnumerateFiles(screen.projectsDirectory, "*.rfPrj", SearchOption.AllDirectories).Any() &&
                !File.Exists(ProjectKeyVault.GetPath(projectFile)) && ConcurrentFileWriter.Capture(projectFile) == savedHash &&
                ConcurrentFileWriter.Capture(source.Path) == vaultBefore, "Temporärer Prüfbuild hat dauerhafte Dateien verändert.");
            checks.Add("Projektanlage · Neue Bibliothekszuordnung über den Editor, exaktes Wiederöffnen und temporäre Prüfung ohne Projekt-Vault oder bleibenden Kartenauftrag.");
            screen.VerifyColleagueHandoff(projectFile, checks);
            Check(ConcurrentFileWriter.Capture(projectFile) == savedHash && ConcurrentFileWriter.Capture(source.Path) == vaultBefore,
                "Der Stationswechsel hat das Bibliotheksprojekt oder den Katalog verändert.");

            // Even a valid address must not be silently adopted for another customer.
            var altered = ProjectJson.Load(projectFile);
            var original = altered.Project.KeyLibrary!.Bindings;
            var wrongCustomer = original[0] with { CustomerId = Guid.NewGuid() };
            var unavailable = original[1] with { Key = original[1].Key with { Version = int.MaxValue } };
            original[0] = wrongCustomer;
            original[1] = unavailable;
            screen.LoadEditor(altered, projectFile);
            Assign(dialog =>
            {
                var slots = Slots(dialog);
                var missing = slots.Where(b => b.SelectedIndex < 0).ToArray();
                Check(missing.Length == 2 && missing.Select(b => (string)b.Tag).ToHashSet().SetEquals([wrongCustomer.Slot, unavailable.Slot]),
                    "Fremder Kunde oder fehlende Version durch stillen Ersatz belegt.");
                foreach (var box in missing) box.SelectedValue = KeyFor((string)box.Tag);
                TeamUi.Click(ActionFor(dialog, "Auswahl prüfen"));
                var accept = ActionFor(dialog, "Schlüsselzuordnung übernehmen");
                var confirm = DescendantsAndSelf(dialog).OfType<CheckBox>().Single(b => b.Name == "ConfirmAssignment");
                Check(confirm.IsVisible && !accept.IsEnabled, "Geänderte Bindung ohne Bestätigung freigegeben.");
                TeamUi.Click(confirm);
                Check(accept.IsEnabled, "Geprüfte Änderung nicht freigegeben.");
                missing[0].SelectedIndex = -1;
                Check(!accept.IsEnabled && confirm.IsChecked != true, "Geänderte Auswahl hat eine Bestätigung übernommen.");
                TeamUi.Click(ActionFor(dialog, "Abbrechen"));
            });
            Check(ConcurrentFileWriter.Capture(projectFile) == savedHash, "Abgebrochene Änderung hat Projekt überschrieben.");

            screen.LoadStoredEditor(projectFile);
            var fixedKey = binding.Bindings.First(b => b.Key.Version == 2).Key;
            Assign(dialog =>
            {
                TeamUi.Click(ActionFor(dialog, "Auswahl prüfen"));
                screen.projectLibrarySources = () => [source, source with { GroupId = "other" }];
                TeamUi.Click(ActionFor(dialog, "Schlüsselzuordnung übernehmen"));
                var status = DescendantsAndSelf(dialog).OfType<TextBlock>().Single(b => b.Name == "AssignmentStatus");
                Check(dialog.SelectedCatalog is null && status.Text.Contains("Mehrere Gruppen") && !Slots(dialog).Any(),
                    "Mehrdeutige Gruppenquelle wurde trotz unklarer Zuordnung übernommen.");
                TeamUi.Click(ActionFor(dialog, "Abbrechen"));
            });
            screen.projectLibrarySources = () => [source];
            Check(!screen.editorDirty && ConcurrentFileWriter.Capture(projectFile) == savedHash,
                "Unklare Gruppenquelle hat eine Projektänderung ausgelöst.");
            checks.Add("Projektanlage · Zweite Quelle derselben Bibliothek vor dem Übernehmen erkannt, Projekt unverändert.");
            Assign(dialog =>
            {
                var slots = Slots(dialog);
                Check(slots.Length == required.Count && slots.All(b => Equals(b.SelectedValue, KeyFor((string)b.Tag))),
                    "Unveränderte Versionen wurden nicht exakt vorausgewählt.");
                TeamUi.Click(ActionFor(dialog, "Auswahl prüfen"));
                changeStatus(fixedKey, KeyLibraryContracts.Retired);
                TeamUi.Click(ActionFor(dialog, "Schlüsselzuordnung übernehmen"));
                var status = DescendantsAndSelf(dialog).OfType<TextBlock>().Single(b => b.Name == "AssignmentStatus");
                Check(dialog.SelectedCatalog is null && status.Text.Contains("seit der Auswahl geändert") && !Slots(dialog).Any(),
                    "Eine während der Prüfung abgelöste Version blieb freigegeben.");
                TeamUi.Click(ActionFor(dialog, "Abbrechen"));
            });
            var otherKey = binding.Bindings.First(b => b.Key != fixedKey).Key;
            changeStatus(otherKey, KeyLibraryContracts.Compromised);
            Assign(dialog =>
            {
                var slots = Slots(dialog);
                Check(slots.Length == required.Count && slots.All(box =>
                {
                    var pinned = KeyFor((string)box.Tag);
                    return pinned == fixedKey || pinned == otherKey ? box.SelectedIndex < 0 : Equals(box.SelectedValue, pinned);
                }) && !ActionFor(dialog, "Auswahl prüfen").IsEnabled, "Inaktive Version wurde ersetzt oder freigegeben.");
                TeamUi.Click(ActionFor(dialog, "Abbrechen"));
            });
            Check(ConcurrentFileWriter.Capture(projectFile) == savedHash && !screen.editorDirty,
                "Geänderter Bibliotheksstatus hat die Projektdefinition überschrieben.");
            checks.Add("Projektanlage · Aktive Verweise exakt vorausgewählt, Statuswechsel während der Prüfung erkannt, abgelöste und kompromittierte Versionen ohne automatischen Ersatz.");

            File.AppendAllText(projectFile, Environment.NewLine);
            var changedHash = ConcurrentFileWriter.Capture(projectFile);
            try { screen.ApplyLibraryChoice(earlierChoice); throw new Exception("Parallele Änderung übernommen."); }
            catch (ConcurrentFileChangeException) { }
            Check(screen.editorProjectRevision == savedHash && ConcurrentFileWriter.Capture(projectFile) == changedHash,
                "Versionskonflikt hat die geladene Revision ersetzt.");
            screen.LoadStoredEditor(projectFile);
            var adjacent = ProjectKeyVault.GetPath(projectFile);
            File.WriteAllBytes(adjacent, [2, 4, 6]);
            var adjacentHash = ConcurrentFileWriter.Capture(adjacent);
            screen.RefreshEditorWorkflow();
            Check(!screen.EditorChooseLibraryButton.IsEnabled && !screen.EditorBuildButton.IsEnabled &&
                !screen.EditorSaveButton.IsEnabled && screen.EditorWorkflowKeys.Text.Contains("Zwei Schlüsselquellen"),
                "Der Quellenkonflikt wurde vor der Aktion nicht angezeigt.");
            try { screen.SaveEditorProject(false); throw new Exception("Zusätzlichen Projekt-Vault ignoriert."); }
            catch (InvalidOperationException ex) when (ex.Message.Contains("Projekt-Vault")) { }
            Check(ConcurrentFileWriter.Capture(projectFile) == changedHash && ConcurrentFileWriter.Capture(adjacent) == adjacentHash,
                "Vorhandene Dateien beim Quellenkonflikt verändert.");
            checks.Add("Projektanlage · Fremder Kunde, fehlende Version, geänderte Auswahl, konkurrierende Projektänderung und zweiter Vault sicher abgefangen.");

            screen.ClearEditor();
            screen.Navigate("Home");
            TeamUi.Click(ActionFor(screen.PageHome, "Neues Projekt"));
            screen.EditorProjectName.Text = "Testanlage Eigene Schlüssel";
            TeamUi.Click(screen.EditorSaveButton);
            Check(screen.EditorWorkflowKeys.Text.Contains("Quelle wählen") && screen.EditorChooseLibraryButton.IsEnabled &&
                screen.EditorGenerateKeysButton.IsEnabled && !screen.HasUnsavedEditorKeys && !screen.editorDirty,
                "Zwischenspeichern eines leeren Entwurfs meldet einen verlorenen Vault.");
            TeamUi.Click(screen.EditorGenerateKeysButton);
            Check(screen.HasUnsavedEditorKeys && screen.EditorCreateGroupProjectButton.IsEnabled &&
                screen.EditorGroupProjectSetupPanel.IsVisible && screen.editorProject!.Project.KeyLibrary is null,
                "Eigene Schlüssel trotz lokalem Katalog nicht erreichbar.");
            TeamUi.Click(screen.EditorSaveButton);
            Check(screen.HasUnsavedEditorKeys && !screen.editorDirty && screen.EditorManageVaultAccessButton.IsEnabled &&
                !screen.EditorBuildButton.IsEnabled && !File.Exists(ProjectKeyVault.GetPath(screen.editorSourcePath)) &&
                ProjectJson.Load(screen.editorSourcePath).Productive.ApplicationKeys.Values.SelectMany(keys => keys).All(string.IsNullOrEmpty),
                "Zwischenspeichern wurde mit gesicherten Schlüsseln verwechselt.");
            checks.Add("Projektanlage · Eigene Schlüssel trotz Bibliothek, Gruppenweg verfügbar und Schlüsselsicherung nach Zwischenspeichern weiterhin offen.");
            var definition = screen.editorSourcePath;
            var independentHash = ConcurrentFileWriter.Capture(definition);
            var independentVault = ProjectKeyVault.GetPath(definition);
            File.WriteAllText(independentVault, "{}");
            var external = ConcurrentFileWriter.Capture(independentVault);
            try { screen.SaveEditorProject(false); throw new Exception("Fremde Anlage des Vaults unbemerkt akzeptiert."); }
            catch (ConcurrentFileChangeException ex) when (ex.ConflictingPath == independentVault) { }
            Check(!screen.editorVaultRevision.Exists && screen.HasUnsavedEditorKeys &&
                ConcurrentFileWriter.Capture(independentVault) == external, "Fremder Vault wurde dem Entwurf zugeordnet.");
            screen.LoadStoredEditor(definition);
            File.AppendAllText(independentVault, Environment.NewLine);
            screen.EditorProjectName.Text = "Konflikttest";
            try { screen.SaveEditorProject(false); throw new Exception("Fremde Vault-Revision unbemerkt akzeptiert."); }
            catch (ConcurrentFileChangeException ex) when (ex.ConflictingPath == independentVault) { }
            Check(screen.editorVaultRevision == external && ConcurrentFileWriter.Capture(definition) == independentHash,
                "Projektänderung trotz abweichendem Vault-Stand geschrieben.");
            checks.Add("Projektanlage · Neu hinzugekommener und zwischenzeitlich geänderter Projekt-Vault beim Speichern erkannt.");
        }
        finally
        {
            screen.ClearEditor();
            screen.Close();
        }

        void Assign(Action<KeyLibraryAssignmentWindow> action)
        {
            var handled = false;
            Exception? failure = null;
            var operation = screen.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (screen.OwnedWindows.OfType<KeyLibraryAssignmentWindow>().SingleOrDefault() is not { } dialog) return;
                try
                {
                    dialog.Opacity = 0;
                    action(dialog);
                    handled = true;
                }
                catch (Exception ex) { failure = ex; }
                finally { if (dialog.IsVisible) dialog.Close(); }
            }));
            try { TeamUi.Click(screen.EditorChooseLibraryButton); }
            finally { operation.Abort(); }
            if (failure is not null) throw failure;
            Check(handled, "Zuordnungsdialog wurde nicht erreicht.");
        }
    }
}
