using System.Windows;

namespace RFiDGear.Builder.App;

internal sealed partial class GroupAdministrationWindow
{
    private void AssignGroups()
    {
        if (!personMode) throw new InvalidOperationException("Bitte die bisherigen Gruppen zuerst auf Personen umstellen.");
        var person = SelectedPerson();
        var dialog = new GroupAssignmentWindow(this, "Gruppen zuordnen", $"{person.Name} · {person.Id}",
            "Alle Gruppen dieser Person markieren. Die Mitgliedschaft gilt für ihre aktiven Geräte. Eine Verwaltungsvollmacht wird dabei nicht erteilt.",
            groups.Select(g => new GroupAssignmentWindow.Choice(g.Id, DelegationGroupLabel(g), $"{g.Members.Count} Mitglieder",
                g.Members.Contains(person.Id))));
        if (dialog.ShowDialog() != true) return;
        RequireStore();
        var selected = dialog.SelectedIds.ToHashSet(StringComparer.Ordinal);
        var removed = groups.Where(g => g.Members.Contains(person.Id) && !selected.Contains(g.Id)).ToArray();
        if (removed.Length > 0 && !ConfirmRemoval(person.Name, removed.Select(DelegationGroupLabel))) return;
        foreach (var group in removed) group.Members.Remove(person.Id);
        foreach (var group in groups.Where(g => selected.Contains(g.Id) && !g.Members.Contains(person.Id)))
            group.Members.Add(person.Id);
        MarkChanged();
        RefreshDirectory();
    }

    private void AssignPeople()
    {
        if (!personMode) throw new InvalidOperationException("Bitte die bisherigen Gruppen zuerst auf Personen umstellen.");
        var group = SelectedGroup();
        var previous = group.Members.ToHashSet(StringComparer.Ordinal);
        if (!previous.IsSubsetOf(people.Select(p => p.Id)))
            throw new InvalidOperationException("Die Gruppe enthält unbekannte Personen. Bitte zuerst die Verwaltung neu laden.");
        var dialog = new GroupAssignmentWindow(this, "Mitglieder zuordnen", DelegationGroupLabel(group),
            "Alle Mitglieder dieser Gruppe markieren. Andere Gruppen bleiben unverändert. Deaktivierte Personen behalten ihre Zuordnung für eine spätere Aktivierung.",
            people.Select(p => new GroupAssignmentWindow.Choice(p.Id, p.Name,
                p.Detail, previous.Contains(p.Id))));
        if (dialog.ShowDialog() != true) return;
        RequireStore();
        var selected = dialog.SelectedIds.ToHashSet(StringComparer.Ordinal);
        var removed = previous.Except(selected).ToHashSet(StringComparer.Ordinal);
        if (removed.Count > 0 && !ConfirmRemoval(DelegationGroupLabel(group),
                people.Where(p => removed.Contains(p.Id)).Select(p => $"{p.Name} ({p.Id})"))) return;
        foreach (var id in removed) group.Members.Remove(id);
        foreach (var id in dialog.SelectedIds.Where(id => !previous.Contains(id))) group.Members.Add(id);
        MarkChanged();
        RefreshDirectory();
    }

    private void RemoveMember()
    {
        var group = SelectedGroup();
        if (members.SelectedItem is not GroupMemberLabel member || !group.Members.Contains(member.Id)) return;
        if (!ConfirmRemoval(DelegationGroupLabel(group), [member.Label])) return;
        group.Members.Remove(member.Id);
        MarkChanged();
        RefreshDirectory();
    }

    private bool ConfirmRemoval(string subject, IEnumerable<string> removed)
    {
        var names = removed.ToArray();
        var list = string.Join("\n", names.Take(5)) + (names.Length > 5 ? $"\n… und {names.Length - 5} weitere" : "");
        return MessageBox.Show(this, $"{subject}\n\n{names.Length} Zuordnung(en) entfernen?\n{list}\n\n" +
            "Alte Offline-Kopien und bekannte Kartenschlüssel können weiter genutzt werden. Nach dem Signieren den neuen Stand verteilen und betroffene Projekt-Vaults neu verschlüsseln. Bei einer Kompromittierung auch die Kartenschlüssel und zugehörigen Leser/SAMs kontrolliert umstellen.",
            "Mitgliedschaft ändern", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
    }
}
