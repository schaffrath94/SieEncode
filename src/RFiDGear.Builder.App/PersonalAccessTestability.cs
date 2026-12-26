using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.App;

public partial class MainWindow
{
    // Only the isolated smoke-test application calls this flow. No real user store, file picker or reader.
    private void VerifyPersonalAccess(string directory, GroupEnrollmentPackage package,
        X509Certificate2 first, X509Certificate2 second, X509Certificate2 recovery, ProjectDefinition bound, List<string> checks)
    {
        var root = Path.Combine(directory, "workplace");
        var trustPath = Path.Combine(root, "group-trust");
        X509Certificate2[] current = [];
        var readFailure = false;
        IReadOnlyList<WindowsVaultIdentity> Identities() => readFailure ? throw new CryptographicException("Test") :
            current.Select(c => new WindowsVaultIdentity("Gleicher Name", CertificateVaultService.Fingerprint(c),
                new X509Certificate2(c))).ToArray();
        var screen = App.CreateIsolatedTestWindow("Home", root, Identities);
        screen.Owner = this;
        screen.ShowActivated = screen.ShowInTaskbar = false;
        screen.Opacity = 0;
        screen.Width = 1100;
        screen.Height = 720;
        var settings = screen.settingsStore.Load();
        var projects = settings.Projects.Directory;
        // A file as a parent simulates an unavailable configured share without a network request.
        settings.Projects.Directory = Path.Combine(screen.settingsStore.SettingsPath, "unavailable");
        screen.settingsStore.Save(settings, createProjectsDirectory: false);
        var before = ConcurrentFileWriter.Capture(screen.settingsStore.SettingsPath);
        try
        {
            screen.Show();
            screen.UpdateLayout();
            TeamUi.Check(screen.currentPage == "Home" && screen.ProjectFolderProblem.Visibility == Visibility.Visible &&
                screen.ProjectsDirectoryText.Text == settings.Projects.Directory &&
                screen.HomePilotVaultState.Text.Contains("Persönlichen Zugang einrichten"), "Start bei fehlendem Projektordner.");
            TeamUi.Click(screen.HomeVaultButton);
            screen.UpdateLayout();
            TeamUi.Check(screen.currentPage == "Settings" && screen.PageSettings.SelectedItem == screen.PersonalAccessTab &&
                screen.InitializeTeamVaultButton.IsVisible && !screen.MembershipDetails.IsVisible &&
                screen.VaultRegisterGroupButton.IsVisible && !screen.VaultUpdateGroupButton.IsVisible, "Einstieg ohne Zugang.");
            OpenPersonal(dialog =>
            {
                TeamUi.Check(ActionFor(dialog, "Neue persönliche Identität anlegen").IsEnabled &&
                    !ActionFor(dialog, "Öffentliche Einladung exportieren").IsEnabled, "Einrichtung ohne Zertifikat.");
            });
            TeamUi.Click(screen.AccessWorkplaceButton);
            screen.UpdateLayout();
            TeamUi.Check(screen.PageSettings.SelectedItem == screen.WorkplaceTab && screen.ProjectFolderProblem.IsVisible &&
                ConcurrentFileWriter.Capture(screen.settingsStore.SettingsPath) == before && !Directory.Exists(trustPath),
                "Zugang hat Einstellungen oder Gruppenstand verändert.");
            screen.ProjectsDirectoryText.Text = projects;
            screen.SaveSettings_Click(screen, new RoutedEventArgs());
            TeamUi.Check(screen.projectsDirectory == projects && screen.ProjectFolderProblem.Visibility == Visibility.Collapsed,
                "Korrigierter Projektordner blieb gesperrt.");
            checks.Add("Ersteinstieg · Start mit unerreichbarem Projektordner, persönlicher Dialog ohne Zertifikat, Pfad erst nach Speichern gewechselt.");

            current = [first, second];
            screen.ShowPersonalAccess();
            screen.UpdateLayout();
            TeamUi.Check(screen.VaultRegisterGroupButton.IsVisible && !screen.MembershipDetails.IsVisible,
                "Lokale Identitäten wurden ohne Registrierung als Gruppenzugang dargestellt.");
            VerifyFirstRegistration(screen, package);
            TeamUi.Click(screen.RefreshAccessButton);
            screen.UpdateLayout();
            TeamUi.Check(screen.VaultUpdateGroupButton.IsVisible && !screen.VaultRegisterGroupButton.IsVisible &&
                screen.MembershipRows.Items.Count == 2 && screen.displayedMemberships.All(m => m.LibraryId == package.LibraryId &&
                    m.Groups.SequenceEqual(["Delegiert geändert"])) && screen.VaultGroupStatus.Text.Contains("Delegiert geändert"),
                "Persönliche Zuordnung zu den beiden Testgeräten fehlt.");
            screen.MembershipDetails.IsExpanded = true;
            OpenPersonal(dialog =>
            {
                var choice = DescendantsAndSelf(dialog).OfType<ComboBox>().Single();
                var fingerprint = DescendantsAndSelf(dialog).OfType<TextBox>().Single(t => t.Name == "PublicDeviceFingerprint");
                var export = ActionFor(dialog, "Öffentliche Einladung exportieren");
                TeamUi.Check(choice.SelectedIndex < 0 && !export.IsEnabled && fingerprint.Text == "", "Ungefragte Geräteauswahl.");
                choice.SelectedIndex = 1;
                dialog.UpdateLayout();
                TeamUi.Check(fingerprint.IsReadOnly && fingerprint.Text == CertificateVaultService.Fingerprint(second) &&
                    export.IsEnabled && DescendantsAndSelf(dialog).OfType<TextBlock>().Any(t => t.Text.Contains("Testrechner 2")),
                    "Ausgewählter Zugang zeigt falsches Gerät.");
                readFailure = true;
                try { dialog.ReloadIdentities(); throw new Exception("Testfehler beim Neuladen unerkannt."); }
                catch (CryptographicException) { }
                TeamUi.Check(fingerprint.Text == "" && !export.IsEnabled &&
                    !ActionFor(dialog, "Neue persönliche Identität anlegen").IsEnabled, "Alter Zugang nach Lesefehler aktiv.");
                readFailure = false;
            });
            checks.Add("Ersteinstieg · Abgleich des Verwaltungsfingerabdrucks, zwei gleichnamige Zugänge, passende Geräte und Gruppen, gesperrter Export nach Lesefehler.");

            var trustFile = Path.Combine(trustPath, package.LibraryId.ToString("N") + ".trust.bin");
            var snapshot = ConcurrentFileWriter.Capture(trustFile);
            readFailure = true;
            TeamUi.Click(screen.RefreshAccessButton);
            TeamUi.Check(!screen.InitializeTeamVaultButton.IsEnabled && screen.displayedMemberships.Length == 0 &&
                screen.MembershipRows.Items.Count == 0, "Veralteter Gruppenstand nach Lesefehler.");
            readFailure = false;
            current = [recovery];
            TeamUi.Click(screen.RefreshAccessButton);
            TeamUi.Check(screen.displayedMemberships.Length == 0 && !screen.MembershipDetails.IsExpanded &&
                screen.VaultGroupStatus.Text.Contains("Kein passendes Gerät"), "Recovery mit persönlichem Zugang verwechselt.");
            current = [first];
            var expired = PersonalAccessOverview.Read(trustPath, Identities, DateTimeOffset.UtcNow.AddDays(3));
            TeamUi.Check(expired.ValidIdentities == 0 && expired.Matches.Length == 0, "Abgelaufener Zugang als Zuordnung anerkannt.");
            var damaged = Path.Combine(trustPath, Guid.NewGuid().ToString("N") + ".trust.bin");
            File.WriteAllBytes(damaged, [1, 2, 3]);
            TeamUi.Click(screen.RefreshAccessButton);
            TeamUi.Check(screen.AccessProblem.IsVisible && screen.displayedMemberships.Single().Device == "Testrechner 1" &&
                ConcurrentFileWriter.Capture(trustFile) == snapshot && File.ReadAllBytes(damaged).Length == 3,
                "Fehlerhafte Registrierung nicht abgegrenzt oder lokalen Stand überschrieben.");
            checks.Add("Ersteinstieg · Keine alten Freigaben bei Lesefehler, Recovery und Ablauf, defekte Zweitregistrierung separat gemeldet.");

            var source = Path.Combine(projects, "team.project.json");
            ProjectJson.Save(source, bound);
            var projectSnapshot = ConcurrentFileWriter.Capture(source);
            screen.RefreshProjects();
            TeamUi.Click(screen.AccessProjectsButton);
            var entry = screen.projects.Single();
            screen.ProjectsGrid.SelectedItem = entry;
            TeamUi.Check(screen.currentPage == "Projects" && entry.HasLibraryBinding && !entry.HasVault &&
                screen.ProjectSelectionInfo.Text.Contains("Bibliothek"), "Bibliotheksprojekt als fehlender Vault angezeigt.");
            screen.Navigate("Home");
            TeamUi.Check(screen.HomePilotVaultState.Text.Contains("Bibliothek") &&
                Equals(screen.HomeVaultButton.Content, "Bibliotheksprojekt öffnen"), "Falscher Projekteinstieg.");
            TeamUi.Click(screen.HomeVaultButton);
            var editor = screen.editorProject;
            TeamUi.Check(screen.currentPage == "Editor" && screen.editorSourcePath == source &&
                editor?.Project.KeyLibrary?.Bindings.Length == bound.Project.KeyLibrary!.Bindings.Length &&
                screen.editorVaultPayload is null, "Projektbindung im Editor verloren.");
            screen.SetEditorDirty(true);
            screen.Navigate("Home");
            TeamUi.Click(screen.HomeVaultButton);
            TeamUi.Check(screen.currentPage == "Editor" && screen.editorDirty && ReferenceEquals(editor, screen.editorProject) &&
                ConcurrentFileWriter.Capture(source) == projectSnapshot, "Rückkehr verwirft Entwurf oder schreibt Projekt.");
            checks.Add("Ersteinstieg · Projektliste und Startseite erkennen Bibliotheksbindung, Editor erhält Entwurf und schlüsselfreie Projektdatei.");
        }
        finally
        {
            screen.ClearEditor();
            screen.Close();
        }

        void OpenPersonal(Action<TeamVaultWindow> inspect)
        {
            Exception? failure = null;
            var handled = false;
            var operation = screen.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (screen.OwnedWindows.OfType<TeamVaultWindow>().SingleOrDefault() is not { } dialog) return;
                try
                {
                    dialog.Opacity = 0;
                    VerifyAutomationContract(dialog);
                    inspect(dialog);
                    handled = true;
                }
                catch (Exception ex) { failure = ex; }
                finally { dialog.Close(); }
            }));
            try { TeamUi.Click(screen.InitializeTeamVaultButton); }
            finally { operation.Abort(); }
            if (failure is not null) throw failure;
            TeamUi.Check(handled, "Persönlicher Dialog öffnete nicht.");
        }
    }

    private static Button ActionFor(DependencyObject dialog, string caption) =>
        DescendantsAndSelf(dialog).OfType<Button>().Single(b => Equals(b.Content, caption));

    private static void VerifyFirstRegistration(MainWindow screen, GroupEnrollmentPackage package)
    {
        var dialog = new GroupEnrollmentWindow(screen, package, screen.localGroupTrustDirectory)
            { Opacity = 0, ShowActivated = false, ShowInTaskbar = false };
        Exception? failure = null;
        var operation = screen.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            try
            {
                var confirm = DescendantsAndSelf(dialog).OfType<CheckBox>().Single(b => b.Name == "ConfirmAuthority");
                var text = DescendantsAndSelf(dialog).OfType<TextBox>().Single(t => t.Name == "AdministratorFingerprint");
                var save = ActionFor(dialog, "Verwaltung registrieren");
                TeamUi.Check(text.Text == "" && !save.IsEnabled && !confirm.IsEnabled, "Vertrauen vorausgewählt.");
                text.Text = new string('G', 64);
                TeamUi.Check(!confirm.IsEnabled, "Ungültiges Eingabeformat wurde akzeptiert.");
                text.Text = new string('0', 64);
                TeamUi.Click(confirm);
                TeamUi.Click(save);
                TeamUi.Check(dialog.IsVisible && !Directory.Exists(screen.localGroupTrustDirectory),
                    "Falscher Fingerabdruck hat einen Vertrauensstand gespeichert.");
                var expected = OfflineGroupTrustStore.AdministratorFingerprint(package.AdministratorPublicKey);
                text.Text = expected[..32] + " " + expected[32..].ToLowerInvariant();
                TeamUi.Check(confirm.IsChecked != true && !save.IsEnabled, "Bestätigung trotz geänderter Eingabe übernommen.");
                TeamUi.Click(confirm);
                TeamUi.Click(save);
            }
            catch (Exception ex) { failure = ex; }
            finally { if (dialog.IsVisible) dialog.Close(); }
        }));
        try { dialog.ShowDialog(); }
        finally { operation.Abort(); }
        if (failure is not null) throw failure;
        TeamUi.Check(dialog.DialogResult == true, "Geprüfte Registrierung nicht übernommen.");
    }
}
