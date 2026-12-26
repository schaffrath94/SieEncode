using System.IO;
using System.Security.Cryptography.X509Certificates;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.App;

public partial class MainWindow
{
    // Use real WPF bindings and the signed local store, with a new directory and synthetic certificates only.
    private void VerifyTeamDirectory(string directory, X509Certificate2 first, X509Certificate2 second, List<string> checks)
    {
        static void Check(bool success, string message)
        {
            if (!success) throw new InvalidOperationException("Teamverwaltung: " + message);
        }

        static void Click(ButtonBase button)
        {
            Check(button.IsEnabled, button.Name + " ist gesperrt.");
            if (button is CheckBox box) box.SetCurrentValue(ToggleButton.IsCheckedProperty, box.IsChecked != true);
            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }

        static CheckBox Box(DependencyObject root)
        {
            static CheckBox? Find(DependencyObject element)
            {
                if (element is CheckBox box) return box;
                for (var i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
                    if (Find(VisualTreeHelper.GetChild(element, i)) is { } child) return child;
                return null;
            }
            return Find(root) ?? throw new InvalidOperationException("Kontrollkästchen der Zuordnung fehlt.");
        }

        static void Toggle(GroupAssignmentWindow dialog, string id, bool initial)
        {
            dialog.search.Text = id;
            Check(dialog.options.Items.Count == 1, "ID-Suche nicht eindeutig.");
            dialog.UpdateLayout();
            var row = dialog.options.ItemContainerGenerator.ContainerFromIndex(0);
            var box = Box(row);
            Check(AutomationProperties.GetAutomationId(box) == id && box.IsChecked == initial,
                "Falsche Person oder unerwartete Vorauswahl.");
            Click(box);
        }

        var path = Path.Combine(directory, "Team");
        var window = new GroupAdministrationWindow(this, path)
        {
            ShowInTaskbar = false, ShowActivated = false, Opacity = 0, Width = 805, Height = 610
        };

        // Use the nested dispatcher of the actual dialog. Never invoke native message boxes in this smoke test.
        void Pick(Action open, Action<GroupAssignmentWindow> change, bool accept = true)
        {
            Exception? failure = null;
            var handled = false;
            var operation = window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (window.OwnedWindows.OfType<GroupAssignmentWindow>().SingleOrDefault() is not { } dialog) return;
                try
                {
                    dialog.Opacity = 0;
                    VerifyAutomationContract(dialog);
                    Check(!dialog.accept.IsEnabled, "Unveränderte Auswahl übernehmbar.");
                    change(dialog);
                    Check(dialog.accept.IsEnabled, "Geänderte Auswahl ist gesperrt.");
                    if (accept) Click(dialog.accept);
                    else dialog.DialogResult = false;
                    handled = true;
                }
                catch (Exception e) { failure = e; }
                finally { if (dialog.IsVisible) dialog.Close(); }
            }));
            try { open(); }
            finally { operation.Abort(); }
            if (failure is not null) throw failure;
            Check(handled && window.error.Text == "", "Zuordnung abgebrochen. " + window.error.Text);
        }

        Guid library = default;
        try
        {
            window.Show();
            Check(window.sections.SelectedItem == window.authorityTab && !window.savePolicy.IsEnabled &&
                !window.personsTab.IsEnabled && !window.groupsTab.IsEnabled, "Ohne Bibliothek sind Bearbeitungen möglich.");
            library = window.CreateAdministration();
            Check(window.sections.SelectedItem == window.personsTab && !window.savePolicy.IsEnabled,
                "Ersteinstieg ohne Personenbereich.");
            var people = Enumerable.Range(1, 8).Select(i => window.AddPerson($"Testperson {Math.Min(i, 7)}")).ToArray();
            Check(people[6].DuplicateName && people[7].DuplicateName && !people[0].DuplicateName &&
                people[6].Detail.Contains(people[6].Id) && people[7].Detail.Contains(people[7].Id),
                "Gleichnamige Personen nicht unterscheidbar.");
            var firstPerson = people[0];
            window.AddDevice(firstPerson.Id, CertificateVaultService.ExportInvitation(first, "Dienstgerät"));
            window.AddDevice(firstPerson.Id, CertificateVaultService.ExportInvitation(second, "Ersatzgerät"));
            window.findPerson.Text = "ersatz";
            Check(window.peopleGrid.Items.Count == 1, "Gerätesuche findet die Person nicht.");
            window.peopleGrid.SelectedItem = firstPerson;
            window.deviceGrid.SelectedIndex = 1;
            var device = firstPerson.Devices[1];
            Check(window.deviceFingerprint.Text.Contains(device.Fingerprint), "Vollständiger Fingerabdruck fehlt.");
            Click(window.toggleDevice);
            Check(!device.Enabled && firstPerson.Devices[0].Enabled && firstPerson.Enabled, "Falsches Gerät deaktiviert.");
            window.findPerson.Text = firstPerson.Devices[0].Fingerprint[..18].ToLowerInvariant();
            Check(window.peopleGrid.Items.Count == 1, "Fingerabdrucksuche fehlgeschlagen.");
            window.findPerson.Text = "Keine Treffer";
            Check(window.deviceGrid.Items.Count == 0 && window.personPanel.Visibility == Visibility.Collapsed &&
                window.deviceFingerprint.Text == "", "Veraltete Geräte nach Filterwechsel.");
            window.findPerson.Clear();
            window.peopleGrid.SelectedItem = people[2];
            window.rights.IsExpanded = true;
            Check(!window.allowCopy.IsEnabled && !people[2].AllowKeyLibraryView, "Neue Person mit Klartextrecht.");
            Click(window.allowView);
            Check(window.allowCopy.IsEnabled && !people[2].AllowKeyLibraryCopy, "Kopierrecht automatisch mit erteilt.");
            Click(window.allowCopy);
            Check(people[2].AllowKeyLibraryCopy, "Kopierfreigabe nicht übernommen.");
            Click(window.allowView);
            Check(!people[2].AllowKeyLibraryView && !people[2].AllowKeyLibraryCopy && !window.allowCopy.IsEnabled,
                "Kopierrecht blieb ohne Anzeige erhalten.");
            Click(window.togglePerson);
            Check(!people[2].Enabled, "Falsche Person deaktiviert.");
            Click(window.togglePerson);
            Check(people[2].Enabled && !window.delegatesTab.IsEnabled && !window.exportPolicy.IsEnabled,
                "Unsicherer Zugriffs- oder Entwurfszustand.");
            checks.Add("Teamverwaltung · Geräte- und Fingerabdrucksuche, einzelne Sperre und getrennte Anzeige- und Kopierrechte.");

            int[][] matrix = [[1, 2, 3, 4, 5, 6, 7, 8], [3, 4, 5, 8], [1, 2, 3, 6, 7, 8]];
            window.sections.SelectedItem = window.groupsTab;
            foreach (var name in new[] { "Lokal", "Lokal 2", "Lokal 3" }) window.AddNamedGroup(name);
            try
            {
                window.AddNamedGroup(" lokal 2 ");
                throw new Exception("Doppelte Gruppe akzeptiert.");
            }
            catch (InvalidOperationException e) when (e.Message.Contains("bereits vorhanden")) { }
            var groups = window.grid.Items.Cast<GroupAdministrationDraft>().ToArray();
            Check(groups.Length == 3, "Abgewiesener Name hat eine zusätzliche Gruppe erzeugt.");
            for (var index = 0; index < groups.Length; index++)
            {
                window.grid.SelectedItem = groups[index];
                Pick(() => Click(window.assignPeople), dialog =>
                {
                    if (index == 0)
                    {
                        dialog.search.Text = "Testperson 7";
                        Check(dialog.options.Items.Count == 2, "Gleichnamige Personen nicht einzeln wählbar.");
                    }
                    foreach (var number in matrix[index].Where(n => index == 0 || n != 8))
                        Toggle(dialog, people[number - 1].Id, false);
                    Check(dialog.summary.Text.Contains("ausgeblendet"), "Verdeckte Auswahl nicht angekündigt.");
                    Click(dialog.clear);
                });
            }
            window.grid.SelectedItem = groups[0];
            window.members.SelectedItem = window.members.Items.Cast<GroupMemberLabel>().Single(m => m.Id == people[7].Id);
            window.Width = 740; window.Height = 500;
            window.error.Text = string.Join(" ", Enumerable.Repeat("Zugriff prüfen.", 32));
            window.UpdateLayout();
            var errorTop = window.errorArea.TranslatePoint(new Point(), window).Y;
            Check(window.errorArea.IsVisible && window.errorArea.ActualHeight > 0 &&
                window.savePolicy.IsVisible && window.members.ActualHeight >= 72 && window.grid.ActualHeight >= 112,
                "Fehler oder Gruppenliste bei kleinem Fenster unzugänglich.");
            window.groupScroll.ScrollToBottom();
            window.UpdateLayout();
            Check(window.groupScroll.VerticalOffset > 0 &&
                Math.Abs(window.errorArea.TranslatePoint(new Point(), window).Y - errorTop) < 1 &&
                errorTop > window.sections.TranslatePoint(new Point(), window).Y &&
                errorTop < window.savePolicy.TranslatePoint(new Point(), window).Y, "Fehlerbereich beim Scrollen verschoben.");
            window.error.Text = "";
            window.Width = 1040; window.Height = 730;
            Click(window.openMember);
            Check(window.sections.SelectedItem == window.personsTab && window.peopleGrid.SelectedItem == people[7] &&
                !window.rights.IsExpanded, "Falsche gleichnamige Person geöffnet oder Rechte ungefragt aufgeklappt.");
            Pick(() => Click(window.assignGroups), dialog =>
            {
                Toggle(dialog, groups[1].Id, false);
                Toggle(dialog, groups[2].Id, false);
                dialog.search.Text = "Lokal 3";
                Check(dialog.options.Items.Count == 1 && dialog.summary.Text.Contains("2 ausgewählte"),
                    "Suche hat Zuordnungen verloren.");
            });
            Check(window.groupSummary.Text.Contains("Lokal 2") && window.groupSummary.Text.Contains("Lokal 3"),
                "Personenansicht wurde nicht aktualisiert.");
            Click(window.savePolicy);
            Check(window.error.Text == "" && !window.savePolicy.IsEnabled && window.exportPolicy.IsEnabled &&
                window.delegatesTab.IsEnabled, "Signiertes Speichern fehlgeschlagen. " + window.error.Text);
            var signed = GroupEnrollmentPackages.Validate(GroupAdministrationWindow.Authority(path, library).ExportPublic()).Policy;
            Check(signed.People.Length == 8 && signed.Groups.Length == 3 && signed.Delegations.Length == 0 &&
                signed.People.All(p => !p.AllowKeyLibraryCopy && !p.AllowKeyLibraryView) &&
                !signed.People.Single(p => p.Id == firstPerson.Id).Devices.Single(d => d.Fingerprint == device.Fingerprint).Enabled,
                "Unbeabsichtigte Rechte oder Geräteänderung beim Speichern.");
            for (var i = 0; i < groups.Length; i++)
                Check(matrix[i].Select(number => people[number - 1].Id).ToHashSet().SetEquals(
                    signed.Groups.Single(g => g.Id == groups[i].Id).Members), "Signierte Gruppenmatrix ist falsch.");
            checks.Add("Teamverwaltung · acht Personen in drei überlappenden Gruppen aus beiden Ansichten zugeordnet und signiert nachgelesen.");

            Pick(() => Click(window.assignGroups), dialog => Toggle(dialog, groups[2].Id, true), accept: false);
            Check(groups[2].Members.Contains(people[7].Id) && !window.savePolicy.IsEnabled,
                "Abbruch hat die Mitgliedschaft verändert.");
            window.sections.SelectedItem = window.delegatesTab;
            var grant = window.DelegationScopePicker(firstPerson);
            grant.Opacity = 0;
            Pick(() => grant.ShowDialog(), dialog => Toggle(dialog, groups[1].Id, false));
            Check(grant.SelectedIds.SequenceEqual([groups[1].Id]), "Vollmacht hat weitere Gruppen übernommen.");

            window.sections.SelectedItem = window.personsTab;
            window.peopleGrid.SelectedItem = firstPerson;
            window.deviceGrid.SelectedIndex = 0;
            window.rights.IsExpanded = true;
            window.findGroup.Text = "Lokal 2";
            window.findPerson.Text = "Dienstgerät";
            window.LoadAdministration(library, synchronizeOwnRegistration: false);
            Check(window.peopleGrid.Items.Count == 1 && window.grid.Items.Count == 1 &&
                window.deviceGrid.Items.Count == 2 && window.groupSummary.Text.Contains("Lokal 3"),
                "Neuladen einer gefilterten Verwaltung blendet Gruppen oder Geräte aus.");
            window.CreateAdministration();
            Check(window.findGroup.Text == "" && window.findPerson.Text == "" && window.groupSummary.Text == "" &&
                !window.rights.IsExpanded && window.peopleGrid.Items.Count + window.grid.Items.Count + window.deviceGrid.Items.Count == 0,
                "Daten der vorherigen Bibliothek sichtbar.");
            checks.Add("Teamverwaltung · Abbruch ohne Änderung, Vollmacht ohne Gruppenvorauswahl, gefiltertes Neuladen und Bibliothekswechsel.");
        }
        finally
        {
            if (library != Guid.Empty) window.LoadAdministration(library, synchronizeOwnRegistration: false);
            window.Close();
        }
    }
}
