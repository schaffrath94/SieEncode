using System.Windows;

namespace RFiDGear.Builder.App;

/// <summary>Value-only selection. Nothing in the actual administration draft changes until accepted.</summary>
internal sealed partial class GroupAssignmentWindow : Window
{
    internal sealed record Choice(string Id, string Title, string Detail, bool Included = false);

    private sealed class Entry(Choice choice, Action changed)
    {
        public string Id => choice.Id;
        public string Title => choice.Title;
        public string Detail => choice.Detail;
        public bool Included => choice.Included;
        private bool selected = choice.Included;
        public bool Selected
        {
            get => selected;
            set
            {
                if (selected == value) return;
                selected = value;
                changed();
            }
        }
        public bool Matches(string query) => Title.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
            Detail.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
            Id.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private readonly Entry[] entries;
    private readonly bool delegation;
    internal string[] SelectedIds { get; private set; } = [];

    internal GroupAssignmentWindow(Window owner, string title, string name, string instruction,
        IEnumerable<Choice> choices, bool forDelegation = false)
    {
        InitializeComponent();
        Owner = owner;
        Width = Math.Min(630, SystemParameters.WorkArea.Width);
        Height = Math.Min(600, SystemParameters.WorkArea.Height);
        Title = title;
        subject.Text = name;
        subject.ToolTip = name;
        hint.Text = instruction;
        delegation = forDelegation;
        entries = choices.OrderBy(c => c.Title, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(c => c.Id, StringComparer.Ordinal).Select(c => new Entry(c, RefreshSummary)).ToArray();
        if (entries.Length == 0 || entries.Select(e => e.Id).Distinct(StringComparer.Ordinal).Count() != entries.Length ||
            entries.Any(e => string.IsNullOrWhiteSpace(e.Id) || delegation && e.Included))
            throw new InvalidOperationException("Die Zuordnung erfordert eine eindeutige Liste ohne vorgewählte Vollmachten.");
        options.ItemsSource = entries;
        if (delegation) accept.Content = "Auswahl prüfen";
        clear.Click += (_, _) => { search.Clear(); search.Focus(); };
        search.TextChanged += (_, _) =>
        {
            var query = search.Text.Trim();
            options.Items.Filter = item => ((Entry)item).Matches(query);
            RefreshSummary();
        };
        accept.Click += (_, _) =>
        {
            if (!accept.IsEnabled) return;
            SelectedIds = entries.Where(e => e.Selected).Select(e => e.Id).ToArray();
            DialogResult = true;
        };
        Loaded += (_, _) => search.Focus();
        RefreshSummary();
        MainWindow.InitializeAutomationContract(this, "GroupAssignment");
    }

    private void RefreshSummary()
    {
        var count = entries.Count(e => e.Selected);
        var added = entries.Count(e => e.Selected && !e.Included);
        var removed = entries.Count(e => !e.Selected && e.Included);
        var hidden = entries.Count(e => e.Selected && !e.Matches(search.Text.Trim()));
        clear.IsEnabled = search.Text.Length != 0;
        summary.Text = $"{options.Items.Count} von {entries.Length} sichtbar  ·  {count} ausgewählt" +
            (delegation ? "" : $"  ·  {added} neu  ·  {removed} entfernt") +
            (hidden == 0 ? "" : $"\n{hidden} ausgewählte Einträge sind durch die Suche ausgeblendet.");
        accept.IsEnabled = delegation ? count > 0 : added + removed > 0;
    }
}
