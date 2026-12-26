using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.App;

internal sealed class GroupPolicyUpdateWindow : Window
{
    private readonly OfflineGroupTrustStore store;
    private readonly GroupEnrollmentPackage candidate;
    private readonly GroupPolicyCheckpoint checkpoint;
    private readonly CheckBox confirmation = new() { Content = new TextBlock {
        Text = "Den geprüften neuen Stand für diesen Windows-Benutzer übernehmen.", TextWrapping = TextWrapping.Wrap },
        Margin = new Thickness(0, 10, 0, 10) };

    internal GroupPolicyUpdateWindow(Window owner, GroupEnrollmentPackage package, string localDirectory,
        Func<IReadOnlyList<WindowsVaultIdentity>> identityProvider)
    {
        Owner = owner; Title = "Registrierte Gruppen aktualisieren"; Width = 820; Height = 670;
        MaxHeight = SystemParameters.WorkArea.Height;
        MinWidth = 520;
        Background = (Brush)FindResource("PageBrush");
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        candidate = GroupEnrollmentPackages.Read(GroupEnrollmentPackages.Write(package));
        store = new OfflineGroupTrustStore(Path.Combine(localDirectory, candidate.LibraryId.ToString("N") + ".trust.bin"),
            candidate.LibraryId, new WindowsGroupTrustProtection(candidate.LibraryId));
        var current = store.LoadOffline(); checkpoint = current.Checkpoint;
        var next = store.PreviewPackageUpdate(candidate, checkpoint);
        if (next.Checkpoint == checkpoint) throw new InvalidOperationException("Dieser Gruppenstand ist bereits registriert.");
        var root = new DockPanel { Margin = new Thickness(18, 12, 18, 14) };
        var intro = new StackPanel();
        DockPanel.SetDock(intro, Dock.Top);
        intro.Children.Add(new TextBlock { Text = $"Gruppenstand prüfen · Revision {current.Policy.Revision} → {next.Policy.Revision}",
            FontSize = 20, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        intro.Children.Add(new TextBlock { Text = $"Bibliothek {candidate.LibraryId:D} · Signatur geprüft", Margin = new Thickness(0, 4, 0, 8),
            TextWrapping = TextWrapping.Wrap });
        root.Children.Add(intro);
        var footer = new StackPanel(); DockPanel.SetDock(footer, Dock.Bottom);
        footer.Children.Add(new TextBlock { Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap,
            Text = "Sie übernehmen den gesamten Gruppenstand. Die Projektdateien bleiben unverändert. Früher verteilte Offline-Kopien können weiterhin zugänglich sein." });
        var error = new TextBlock { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap };
        footer.Children.Add(confirmation);
        footer.Children.Add(new ScrollViewer { Content = error, MaxHeight = 75, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var actions = new WrapPanel();
        var accept = new Button { Content = "Geprüften Stand übernehmen", IsEnabled = false };
        accept.SetResourceReference(StyleProperty, "PrimaryButton");
        confirmation.Checked += (_, _) => accept.IsEnabled = true;
        confirmation.Unchecked += (_, _) => accept.IsEnabled = false;
        accept.Click += (_, _) =>
        {
            try { Accept(confirmation.IsChecked == true); DialogResult = true; }
            catch (Exception exception) { confirmation.IsChecked = false; error.Text = exception.Message; }
        };
        var cancel = new Button { Content = "Abbrechen", IsCancel = true };
        actions.Children.Add(accept); actions.Children.Add(cancel); footer.Children.Add(actions);
        root.Children.Add(footer);
        var tabs = new TabControl();
        tabs.Items.Add(new TabItem { Header = "Mein Zugang",
            Content = PersonalComparison(current, next, identityProvider) });
        tabs.Items.Add(new TabItem { Header = "Alle Personen und Rechte",
            Content = ReadOnly("CompletePolicy", Describe(current.Policy, next.Policy)) });
        tabs.SelectedIndex = 0;
        root.Children.Add(tabs); Content = root;
        MainWindow.InitializeAutomationContract(this, "GroupPolicyUpdate");
    }

    private static TextBox ReadOnly(string name, string text) => new()
    {
        Name = name, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Text = text, Padding = new Thickness(10)
    };

    private static ScrollViewer PersonalComparison(VerifiedGroupPolicy before, VerifiedGroupPolicy after,
        Func<IReadOnlyList<WindowsVaultIdentity>> identityProvider)
    {
        var rows = new StackPanel { Margin = new Thickness(8) };
        var identities = identityProvider();
        try
        {
            if (identities.Count == 0)
                rows.Children.Add(Note("Kein persönlicher Zugang in diesem Windows-Konto. Prüfen Sie den vollständigen Stand unter „Alle Personen und Rechte“."));
            var now = DateTimeOffset.UtcNow;
            for (var index = 0; index < identities.Count; index++)
            {
                var identity = identities[index];
                var old = PersonalAccessOverview.Inspect(before, identity, now);
                var next = PersonalAccessOverview.Inspect(after, identity, now);
                var removed = old.Membership is not null && next.Membership is null;
                var change = removed ? "Zuordnung entfällt" :
                    old.Membership is null && next.Membership is not null ? "Neue Zuordnung" :
                    old.Description != next.Description ? "Zuordnung oder Rechte geändert" : "Gerätezuordnung unverändert";
                var title = Note($"{identity.ChoiceLabel}  ·  {change}", bold: true);
                if (removed) title.Foreground = Brushes.Firebrick;
                rows.Children.Add(title);
                var pair = new Grid();
                pair.ColumnDefinitions.Add(new ColumnDefinition());
                pair.ColumnDefinitions.Add(new ColumnDefinition());
                pair.Children.Add(Panel("Bisher", old));
                var proposed = Panel("Nach Übernahme", next);
                Grid.SetColumn(proposed, 1);
                pair.Children.Add(proposed);
                rows.Children.Add(pair);
                rows.Children.Add(new Expander
                {
                    Header = "Fingerabdruck und IDs vergleichen", Margin = new Thickness(4, 2, 4, 14),
                    Content = ReadOnly("DeviceComparison" + index, $"{identity.Fingerprint}\nBisher\n{old.Description}\n\nNach Übernahme\n{next.Description}")
                });
            }
        }
        finally { foreach (var identity in identities) identity.Certificate.Dispose(); }
        rows.Children.Add(Note("Projektzugriff und Schlüsselbestand werden beim Öffnen separat geprüft. Vollmachten und Recovery finden Sie unter „Alle Personen und Rechte“."));
        return new ScrollViewer { Name = "PersonalComparison", Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

        static TextBlock Note(string text, bool bold = false) => new()
        {
            Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 2, 4, 3),
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal
        };

        static Border Panel(string heading, DeviceAssignment assignment)
        {
            var body = new StackPanel();
            var title = Note(heading, bold: true);
            title.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
            body.Children.Add(title);
            if (assignment.Membership is { } member)
            {
                body.Children.Add(Note(member.Title, bold: true));
                body.Children.Add(Note(member.GroupList));
                body.Children.Add(Note(member.CustomerScope));
                body.Children.Add(Note(member.DisplayRights));
            }
            else body.Children.Add(Note(assignment.Description, bold: true));
            var card = new Border { Child = body, Margin = new Thickness(3), Padding = new Thickness(6) };
            card.SetResourceReference(StyleProperty, "SubtleCardBorder");
            return card;
        }
    }

    internal void Accept(bool confirmed)
    {
        if (!confirmed) throw new InvalidOperationException("Bitte die Übernahme des geprüften Standes bestätigen.");
        using var lease = CentralGroupPolicyWorkflow.Acquire(candidate.LibraryId);
        CentralGroupPolicyWorkflow.RequireOfflinePolicyEdit(candidate.LibraryId);
        store.AcceptPackageUpdate(candidate, checkpoint);
    }

    private static string Describe(OfflineGroupPolicy before, OfflineGroupPolicy after)
    {
        var lines = new List<string> { $"Bibliothek: {after.LibraryId:D}", $"Revision {before.Revision} → {after.Revision}",
            "Signatur gegen den bereits bestätigten Verwaltungsschlüssel geprüft.\n",
            "Der neue Stand ersetzt die folgenden lokalen Gruppen- und Personeninformationen. Vault-Dateien werden dadurch noch nicht neu verschlüsselt; alte Kopien bleiben zugänglich.\n" };
        void AddPolicy(string title, OfflineGroupPolicy policy)
        {
            lines.Add(title);
            foreach (var group in policy.Groups)
                lines.Add($"Gruppe {group.Name} ({group.Id}): " + string.Join(", ", group.Members.Select(id => policy.People.FirstOrDefault(p => p.Id == id)?.Name + " (" + id + ")")));
            lines.Add(policy.CustomerScopesEnabled ? "Kryptografische Kundenbereiche aktiv" : "Gemeinsame Bibliothek ohne Kundenbereichstrennung");
            foreach (var person in policy.People)
            {
                lines.Add($"Person {person.Name} ({person.Id}): {(person.Enabled ? "aktiv" : "inaktiv")} · Klartextanzeige: {(person.AllowKeyLibraryView ? "freigegeben" : "gesperrt")} · Kopieren: {(person.AllowKeyLibraryCopy ? "freigegeben" : "gesperrt")}");
                if (policy.CustomerScopesEnabled)
                    lines.Add("  Kundenfreigabe: " + (person.AllKeyLibraryCustomers ? "Alle (auch neue)" :
                        person.KeyLibraryCustomers.Length == 0 ? "Keine" : string.Join(", ", person.KeyLibraryCustomers.Select(id => id.ToString("D")))));
                foreach (var device in person.Devices) lines.Add($"  Gerät {device.Name}: {(device.Enabled ? "aktiv" : "inaktiv")} · {device.Fingerprint}");
            }
            foreach (var grant in policy.Delegations) lines.Add($"Vollmacht {grant.Id}: {grant.PersonId} · {(grant.Enabled ? "aktiv" : "entzogen")} · {string.Join(", ", grant.GroupIds)} · Schlüssel {OfflineGroupTrustStore.AdministratorFingerprint(grant.SigningPublicKey)}");
            foreach (var device in policy.RecoveryDevices) lines.Add($"Separater Recovery-Zugang {device.Name}: {(device.Enabled ? "aktiv" : "inaktiv")} · {device.Fingerprint}");
        }
        AddPolicy("BISHER", before); lines.Add(""); AddPolicy("NEUER STAND", after);
        return string.Join(Environment.NewLine, lines);
    }
}
