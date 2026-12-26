using System.Windows;
using System.Windows.Controls;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.App;

/// <summary>Review the proposed recipients without opening any secret values.</summary>
internal sealed class CustomerScopeReviewWindow : Window
{
    private sealed record Row(string Id, string Label, OfflineVaultPerson? Before, OfflineVaultPerson? After);

    internal static bool MembershipChanged(OfflineGroupPolicy current, OfflineGroupPolicy proposed, string? groupId = null)
    {
        var after = proposed.Groups.ToDictionary(g => g.Id, StringComparer.Ordinal);
        foreach (var group in current.Groups)
        {
            if (groupId is not null && group.Id != groupId) continue;
            if (!after.Remove(group.Id, out var updated) ||
                !group.Members.ToHashSet(StringComparer.Ordinal).SetEquals(updated.Members)) return true;
        }
        return groupId is null ? after.Count > 0 : after.ContainsKey(groupId);
    }

    internal CustomerScopeReviewWindow(Window owner, CentralKeyLibraryHead head, KeyLibrarySnapshot catalog,
        OfflineGroupPolicy current, OfflineGroupPolicy proposed)
    {
        Owner = owner;
        Title = "Kundenfreigaben prüfen";
        Width = Math.Min(890, SystemParameters.WorkArea.Width);
        Height = Math.Min(635, SystemParameters.WorkArea.Height);
        MinWidth = 720;
        MinHeight = 490;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "PageBrush");

        var customers = catalog.Customers.ToDictionary(c => c.CustomerId, c => c.Name);
        var previous = current.People.ToDictionary(p => p.Id, StringComparer.Ordinal);
        var next = proposed.People.ToDictionary(p => p.Id, StringComparer.Ordinal);
        var oldGroup = current.Groups.Single(g => g.Id == head.GroupId);
        var group = proposed.Groups.SingleOrDefault(g => g.Id == head.GroupId)
            ?? throw new InvalidOperationException("Die bestehende Bibliotheksgruppe muss erhalten bleiben.");
        var oldMembers = oldGroup.Members.ToHashSet(StringComparer.Ordinal);
        var members = group.Members.ToHashSet(StringComparer.Ordinal);
        if (current.People.Concat(proposed.People).Any(p => p.KeyLibraryCustomers.Any(id => !customers.ContainsKey(id))))
            throw new InvalidOperationException("Kundenfreigabe enthält eine unbekannte Kunden-ID.");

        static bool Active(OfflineVaultPerson? person, HashSet<string> ids) =>
            person is { Enabled: true } && ids.Contains(person.Id) && person.Devices.Any(d => d.Enabled);
        var active = proposed.People.Where(p => Active(p, members)).ToArray();
        var full = active.Count(p => p.AllKeyLibraryCustomers);
        if (full == 0)
            throw new InvalidOperationException("Mindestens ein aktiver persönlicher Vollzugang muss erhalten bleiben.");
        var partial = active.Count(p => !p.AllKeyLibraryCustomers && p.KeyLibraryCustomers.Length > 0);

        static string Scope(OfflineVaultPerson person) => person.AllKeyLibraryCustomers
            ? "Alle, auch künftige" : person.KeyLibraryCustomers.Length == 0
                ? "Keine Kunden" : $"{person.KeyLibraryCustomers.Length} ausgewählt";
        var rows = next.Keys.Union(previous.Keys, StringComparer.Ordinal).Select(id =>
        {
            var before = previous.GetValueOrDefault(id);
            var after = next.GetValueOrDefault(id);
            var label = after is null ? "Entfernt" : Active(after, members) ? Scope(after) : "Ohne Gruppenzugang";
            var change = Active(before, oldMembers) == Active(after, members) ? "" :
                Active(after, members) ? "Zugang neu · " : "Zugang entfällt · ";
            return new Row(id, $"{change}{after?.Name ?? before!.Name} · {label}", before, after);
        }).OrderByDescending(r => Active(r.After, members) && r.After!.AllKeyLibraryCustomers)
            .ThenByDescending(r => Active(r.After, members))
            .ThenBy(r => r.Label, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.Id, StringComparer.Ordinal).ToArray();

        string Details(OfflineVaultPerson? person, HashSet<string> ids, bool scoped)
        {
            if (person is null) return "Keine Person im Verzeichnis";
            var state = !person.Enabled ? "Person deaktiviert" : !ids.Contains(person.Id) ? "Kein Gruppenmitglied" :
                $"{person.Devices.Count(d => d.Enabled)} aktive Geräte";
            var rights = !person.AllowKeyLibraryView ? "Werte verborgen" :
                person.AllowKeyLibraryCopy ? "Anzeigen und Kopieren" : "Nur Anzeigen";
            var scope = scoped ? Scope(person) : "Gemeinsamer Bestand";
            var assigned = scoped && !person.AllKeyLibraryCustomers
                ? string.Concat(person.KeyLibraryCustomers.OrderBy(id => customers[id], StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(id => id).Select(id => $"\n• {customers[id]} · {id:D}")) : "";
            var devices = string.Concat(person.Devices.Where(d => d.Enabled).Select(d => $"\n• {d.Name} · {d.Fingerprint}"));
            return $"{person.Name} · {state}\nKundenbereich · {scope}\nBedienrechte · {rights}{assigned}\nAktive Geräte{devices}";
        }

        static TextBlock Note(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 4) };
        var root = new DockPanel { Margin = new Thickness(18) };
        var info = new StackPanel();
        var heading = Note($"{group.Name} · Katalog {catalog.Revision} · Gruppenstand {current.Revision} → {proposed.Revision}");
        heading.FontSize = 17;
        heading.FontWeight = FontWeights.SemiBold;
        info.Children.Add(heading);
        info.Children.Add(Note($"Bibliothek {head.LibraryId:D} · Gruppe {group.Id}"));
        info.Children.Add(Note($"{active.Length} aktive Mitglieder   |   {full} mit allen Kunden, auch künftigen   |   {partial} mit Auswahl   |   {active.Length - full - partial} ohne Kunden"));
        info.Children.Add(Note("Person auswählen und bisherigen Stand mit dem Entwurf vergleichen. Die eingetragenen Rechte erfordern eine aktive Person, Gruppenmitgliedschaft und ein freigegebenes Gerät."));
        var header = new ScrollViewer { Content = info, MaxHeight = 172, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);

        var footer = new StackPanel();
        var warning = current.CustomerScopesEnabled ? "" : "Die Umstellung auf Kundentrennung ist unwiderruflich. ";
        footer.Children.Add(Note(warning + "Alle Kundenbereiche werden neu verschlüsselt. Alte Offline-Kopien können zugänglich bleiben. Kartenschlüssel ändern sich dadurch nicht."));
        var confirm = new CheckBox { Content = "Empfänger, Zugriff auf künftige Kunden und Bedienrechte geprüft." };
        var cancel = new Button { Content = "Zurück zum Entwurf", IsCancel = true };
        var save = new Button { Content = "Signieren und zentral übernehmen", IsEnabled = false };
        footer.Children.Add(confirm);
        footer.Children.Add(new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, save } });
        confirm.Checked += (_, _) => save.IsEnabled = true;
        confirm.Unchecked += (_, _) => save.IsEnabled = false;
        save.Click += (_, _) => { if (confirm.IsChecked == true) DialogResult = true; };
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);

        var people = new ListBox { Name = "ReviewPeople", DisplayMemberPath = nameof(Row.Label),
            ItemsSource = rows, Margin = new Thickness(0, 0, 10, 0) };
        var details = new TextBox { Name = "ReviewScope", IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(8) };
        people.SelectionChanged += (_, _) =>
        {
            details.Text = people.SelectedItem is Row row
                ? $"Person · {row.Id}\n\nBisher\n{Details(row.Before, oldMembers, current.CustomerScopesEnabled)}\n\nEntwurf\n{Details(row.After, members, true)}" : "";
            details.ScrollToHome();
        };
        var body = new Grid { Margin = new Thickness(0, 6, 0, 6) };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        Grid.SetColumn(details, 1);
        body.Children.Add(people);
        body.Children.Add(details);
        root.Children.Add(body);
        Content = root;
        people.SelectedIndex = 0;
        MainWindow.InitializeAutomationContract(this, "CustomerScopeReview");
    }
}
