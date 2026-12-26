using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.App;

/// <summary>Shared, metadata-only list. Filtering never opens the vault or changes a binding.</summary>
internal sealed class KeyLibraryTable : DockPanel
{
    private sealed record CustomerOption(Guid? Id, string Name);
    private sealed record Row(KeyLibraryEntry Entry, string Customer)
    {
        public string Name => Entry.Name;
        public string Type => Entry.KeyType.Replace("DF_KEY_", "", StringComparison.Ordinal);
        public int Version => Entry.Version;
        public string Status => DescribeStatus(Entry.Status);
        public string Purpose => Entry.Purpose;
        public string Host => Entry.HostSystem;

        public bool Matches(string query)
        {
            bool Contains(string value) => value.Contains(query, StringComparison.OrdinalIgnoreCase);
            return Contains(Customer) || Contains(Name) || Contains(Entry.KeyType) ||
                Contains(Purpose) || Contains(Host) || Contains(Status) ||
                Contains($"v{Version}") || Contains(Entry.KeyId.ToString("D")) ||
                Contains(Entry.CustomerId.ToString("D"));
        }
    }

    private readonly ComboBox customers = new() { Name = "LibraryCustomer", DisplayMemberPath = nameof(CustomerOption.Name) };
    private readonly TextBox search = new() { Name = "LibrarySearch" };
    private readonly CheckBox active = new() { Name = "ActiveVersionsOnly", Content = "Nur aktive" };
    private readonly Button reset = new() { Name = "ResetLibraryFilters", Content = "Zurücksetzen", MinWidth = 0 };
    private readonly DataGrid keys = new()
    {
        Name = "LibraryKeys", AutoGenerateColumns = false, IsReadOnly = true,
        IsSynchronizedWithCurrentItem = false, SelectionMode = DataGridSelectionMode.Single,
        CanUserAddRows = false, CanUserDeleteRows = false, MinHeight = 100
    };
    private readonly TextBlock summary = new() { Name = "LibraryCount", Margin = new Thickness(4, 5, 4, 6) };
    private readonly TextBlock details = new() { Name = "SelectedVersion", Margin = new Thickness(4, 7, 4, 0),
        TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock empty = new() { Name = "EmptyLibrary", FontSize = 14,
        TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap,
        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 42, 14, 4), IsHitTestVisible = false };

    private Row[] rows = [];
    private bool updating;
    internal event Action? SelectionChanged;
    internal KeyLibraryEntry? SelectedKey => (keys.SelectedItem as Row)?.Entry;
    internal Guid? CustomerId => (customers.SelectedItem as CustomerOption)?.Id;
    internal string? SelectedCustomerName => (keys.SelectedItem as Row)?.Customer;
    internal string? CustomerName => CustomerId.HasValue ? (customers.SelectedItem as CustomerOption)?.Name : null;
    internal bool HasCustomers => customers.Items.Count > 1;

    internal sealed record FilterState(Guid? Customer, string Query, bool ActiveOnly, KeyLibraryAddress? Selection);

    internal FilterState CaptureFilter() => new(CustomerId, search.Text, active.IsChecked == true,
        SelectedKey is { } key ? new(key.KeyId, key.Version) : null);

    internal void RestoreFilter(FilterState filter)
    {
        var option = customers.Items.OfType<CustomerOption>().SingleOrDefault(c => c.Id == filter.Customer);
        if (option is null) return;
        updating = true;
        try
        {
            customers.SelectedItem = option;
            search.Text = filter.Query;
            active.IsChecked = filter.ActiveOnly;
        }
        finally { updating = false; }
        Filter(filter.Selection);
    }

    internal static string DescribeStatus(string status) => status switch
    {
        KeyLibraryContracts.Active => "Aktiv",
        KeyLibraryContracts.Retired => "Abgelöst",
        KeyLibraryContracts.Compromised => "Kompromittiert",
        _ => "Unbekannt"
    };

    internal KeyLibraryTable()
    {
        var filters = new Grid();
        filters.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        filters.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        filters.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        filters.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        AddFilter(customers, "Kunde", 0);
        AddFilter(search, "Suche nach Name, Zweck, Host oder ID", 1);
        active.VerticalAlignment = VerticalAlignment.Bottom;
        active.Margin = new Thickness(10, 0, 10, 15);
        reset.VerticalAlignment = VerticalAlignment.Bottom;
        Grid.SetColumn(active, 2);
        Grid.SetColumn(reset, 3);
        filters.Children.Add(active);
        filters.Children.Add(reset);
        DockPanel.SetDock(filters, Dock.Top);
        Children.Add(filters);
        DockPanel.SetDock(summary, Dock.Top);
        Children.Add(summary);
        DockPanel.SetDock(details, Dock.Bottom);
        Children.Add(details);
        var selectedCell = new Style(typeof(DataGridCell), (Style)Application.Current.FindResource(typeof(DataGridCell)));
        var highlight = new Trigger { Property = DataGridCell.IsSelectedProperty, Value = true };
        highlight.Setters.Add(new Setter(DataGridCell.BackgroundProperty, Application.Current.FindResource("PrimaryBrush")));
        highlight.Setters.Add(new Setter(DataGridCell.ForegroundProperty, System.Windows.Media.Brushes.White));
        selectedCell.Triggers.Add(highlight);
        keys.CellStyle = selectedCell;
        foreach (var (label, property, weight, minimum) in new (string, string, double, double)[]
        {
            ("Kunde", nameof(Row.Customer), 1.4, 90), ("Schlüssel", nameof(Row.Name), 1.7, 100),
            ("Typ", nameof(Row.Type), 0.8, 78), ("Version", nameof(Row.Version), 0.65, 78),
            ("Status", nameof(Row.Status), 1.1, 123), ("Zweck", nameof(Row.Purpose), 1.1, 86),
            ("Host", nameof(Row.Host), 1, 75)
        })
        {
            var textStyle = new Style(typeof(TextBlock));
            textStyle.Setters.Add(new Setter(TextBlock.MarginProperty, new Thickness(9, 0, 5, 0)));
            textStyle.Setters.Add(new Setter(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center));
            textStyle.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
            textStyle.Setters.Add(new Setter(ToolTipProperty, new Binding(property)));
            keys.Columns.Add(new DataGridTextColumn
            {
                Header = label, Binding = new Binding(property), ElementStyle = textStyle, MinWidth = minimum,
                Width = new DataGridLength(weight, DataGridLengthUnitType.Star)
            });
        }
        Children.Add(new Grid { Children = { keys, empty } });
        customers.SelectionChanged += (_, _) => Filter();
        search.TextChanged += (_, _) => Filter();
        active.Checked += (_, _) => Filter();
        active.Unchecked += (_, _) => Filter();
        reset.Click += (_, _) =>
        {
            updating = true;
            search.Clear();
            active.IsChecked = false;
            customers.SelectedIndex = 0;
            updating = false;
            Filter();
        };
        keys.SelectionChanged += (_, _) => NotifySelection();

        void AddFilter(Control field, string caption, int column)
        {
            AutomationProperties.SetName(field, caption);
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = caption, Margin = new Thickness(4, 0, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis });
            stack.Children.Add(field);
            Grid.SetColumn(stack, column);
            filters.Children.Add(stack);
        }
    }

    internal void FocusSearch()
    {
        if (!IsVisible || !IsEnabled) return;
        Keyboard.Focus(search);
        search.SelectAll();
    }

    internal void SetCatalog(KeyLibrarySnapshot? catalog, Guid? customerId = null,
        KeyLibraryAddress? select = null, bool resetFilters = false)
    {
        var names = catalog?.Customers.ToDictionary(c => c.CustomerId, c => c.Name) ?? [];
        foreach (var key in catalog?.Keys ?? [])
            names.TryAdd(key.CustomerId, "Kunde " + key.CustomerId.ToString("N")[..8]);
        rows = (catalog?.Keys ?? []).Select(k => new Row(k, names[k.CustomerId]))
            .OrderBy(row => row.Customer, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(row => row.Entry.KeyId).ThenByDescending(row => row.Version).ToArray();
        updating = true;
        try
        {
            var all = new CustomerOption(null, "Alle Kunden");
            customers.ItemsSource = names.OrderBy(c => c.Value, StringComparer.CurrentCultureIgnoreCase)
            .Select(c => new CustomerOption(c.Key, string.Equals(c.Value.Trim(), all.Name, StringComparison.OrdinalIgnoreCase)
                ? c.Value + " (" + c.Key.ToString("N")[..8] + ")" : c.Value)).Prepend(all).ToArray();
            customers.SelectedItem = customers.Items.OfType<CustomerOption>().FirstOrDefault(c => c.Id == customerId) ?? all;
            if (resetFilters)
            {
                search.Clear();
                active.IsChecked = false;
            }
            IsEnabled = catalog is not null;
        }
        finally { updating = false; }
        Filter(select);
    }

    private void Filter() => Filter(SelectedKey is { } key ? new(key.KeyId, key.Version) : null);

    private void Filter(KeyLibraryAddress? select)
    {
        if (updating) return;
        var query = search.Text.Trim();
        var customer = CustomerId;
        var onlyActive = active.IsChecked == true;
        reset.IsEnabled = query.Length > 0 || customer.HasValue || onlyActive;
        var matches = rows.Where(r => (!customer.HasValue || r.Entry.CustomerId == customer) &&
            (!onlyActive || r.Entry.Status == KeyLibraryContracts.Active) &&
            (query.Length == 0 || r.Matches(query))).ToArray();
        updating = true;
        try
        {
            keys.ItemsSource = matches;
            keys.SelectedItem = select is null ? null : matches.FirstOrDefault(r =>
                r.Entry.KeyId == select.KeyId && r.Entry.Version == select.Version);
            if (keys.SelectedItem is Row selected) keys.ScrollIntoView(selected);
            summary.Text = $"{matches.Length} von {rows.Length} Schlüsselversionen";
            empty.Visibility = matches.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            empty.Text = rows.Length == 0 ? "Noch keine Schlüssel in Ihrem freigegebenen Bestand."
                : query.Length > 0 || onlyActive ? "Keine Treffer. Prüfen Sie die Filter oder wählen Sie „Zurücksetzen“."
                : "Für diesen Kunden sind noch keine Schlüssel vorhanden.";
        }
        finally { updating = false; }
        NotifySelection();
    }

    private void NotifySelection()
    {
        if (updating) return;
        details.Text = keys.SelectedItem is Row row
            ? $"{row.Customer} · {row.Name} · v{row.Version} · {row.Status} · ID {row.Entry.KeyId:D}"
            : "Wählen Sie eine Zeile, um die genaue Schlüsselversion zu prüfen.";
        details.ToolTip = details.Text;
        SelectionChanged?.Invoke();
    }
}
