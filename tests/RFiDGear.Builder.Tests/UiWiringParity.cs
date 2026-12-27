using System.Text.Json;
using System.Xml.Linq;

internal static class UiWiringParity
{
    private const string MainPage = "src/RFiDGear.Builder.App/MainWindow.xaml";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    public static void Verify()
    {
        var root = Directory.GetCurrentDirectory();
        using var baseline = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "docs/design/rc15-inventory.json")));
        var rows = baseline.RootElement.GetProperty("controls").EnumerateArray().ToArray();
        foreach (var group in rows.GroupBy(row => row.GetProperty("file").GetString()!))
        {
            var current = XDocument.Load(Path.Combine(root, group.Key));
            var failures = Missing(group.ToArray(), current);
            if (failures.Count > 0) throw new InvalidOperationException(group.Key + ": " + string.Join("; ", failures));
        }

        // The two old path selectors are intentionally retired, not optional. Verify both
        // new actions against the unchanged RC15 inventory and reject any route back.
        var replaced = rows.Where(row => Replacement(row) is not null).ToArray();
        if (replaced.Length != 2 || replaced.Select(row => Replacement(row)!.Value.Name).Distinct().Count() != 2)
            throw new InvalidOperationException("RC15 host-selector baseline changed.");

        // Prove this gate detects disconnected actions, lost fields and changed dispatch targets.
        var mainRows = rows.Where(row => row.GetProperty("file").GetString()!.EndsWith("/MainWindow.xaml")).ToArray();
        var main = XDocument.Load(Path.Combine(root, "src/RFiDGear.Builder.App/MainWindow.xaml"));
        foreach (var name in new[] { "WorkplaceReaderCheckButton", "OfficialBridgeButton", "RFiDGearExecutableText" })
        {
            var copy = new XDocument(main);
            var node = copy.Descendants().Single(n => (string?)n.Attribute(Xaml + "Name") == name);
            node.SetAttributeValue(name == "RFiDGearExecutableText" ? "IsReadOnly" : "Click", "False");
            if (Missing(mainRows, copy).Count == 0) throw new InvalidOperationException("Missing separate-host control: " + name);
        }
        foreach (var handler in new[] { "BrowseRFiDGear_Click", "UseBundledRuntime_Click" })
        {
            var copy = new XDocument(main);
            copy.Root!.Add(new XElement("Button", new XAttribute("Click", handler)));
            if (Missing(mainRows, copy).Count == 0) throw new InvalidOperationException("Legacy host selector accepted.");
        }
        foreach (var mutation in new[] { "handler", "field", "tag" })
        {
            var copy = new XDocument(main);
            var row = mainRows.First(row => mutation switch
            {
                "handler" => row.GetProperty("events").TryGetProperty("Click", out _),
                "field" => row.GetProperty("name").GetString()!.Length > 0,
                _ => row.GetProperty("tag").GetString()!.Length > 0
            });
            var node = copy.Descendants().First(node => Matches(row, node));
            if (mutation == "handler") node.Attribute("Click")!.Remove();
            else if (mutation == "field") node.Remove();
            else node.SetAttributeValue("Tag", "__wrong_dispatch_target__");
            if (Missing(mainRows, copy).Count == 0)
                throw new InvalidOperationException("UI parity gate missed mutation: " + mutation);
        }
    }

    private static List<string> Missing(JsonElement[] rows, XDocument current)
    {
        var nodes = current.Descendants().ToList();
        var missing = new List<string>();
        if (rows.Any(row => row.GetProperty("file").GetString() == MainPage))
        {
            if (nodes.Any(node => (string?)node.Attribute("Click") is "BrowseRFiDGear_Click" or "UseBundledRuntime_Click" ||
                (string?)node.Attribute(Xaml + "Name") == "UseBundledRuntimeButton"))
                missing.Add("retired executable selector reintroduced");
            if (nodes.Count(node => (string?)node.Attribute(Xaml + "Name") == "RFiDGearExecutableText" &&
                (string?)node.Attribute("IsReadOnly") == "True") != 1) missing.Add("read-only installation path");
        }
        foreach (var row in rows)
        {
            var match = nodes.FirstOrDefault(node => Matches(row, node));
            if (match is not null) nodes.Remove(match);
            else missing.Add(row.GetProperty("container").GetString() + "/" +
                row.GetProperty("control").GetString() + " " + row.GetProperty("name").GetString() +
                " " + row.GetProperty("events").GetRawText());
        }
        return missing;
    }

    private static (string Name, string Handler)? Replacement(JsonElement row)
    {
        if (row.GetProperty("file").GetString() != MainPage ||
            row.GetProperty("container").GetString() != "PageSettings" ||
            row.GetProperty("control").GetString() != "Button" ||
            !row.GetProperty("events").TryGetProperty("Click", out var click)) return null;
        return (row.GetProperty("name").GetString(), click.GetString()) switch
        {
            ("", "BrowseRFiDGear_Click") => ("WorkplaceReaderCheckButton", "RefreshReaderSetup_Click"),
            ("UseBundledRuntimeButton", "UseBundledRuntime_Click") => ("OfficialBridgeButton", "CheckOfficialBridge_Click"),
            _ => null
        };
    }

    private static bool Matches(JsonElement row, XElement node)
    {
        if (node.Name.LocalName != row.GetProperty("control").GetString()) return false;
        var replacement = Replacement(row);
        var name = replacement?.Name ?? row.GetProperty("name").GetString();
        if (!string.IsNullOrEmpty(name) && (string?)node.Attribute(Xaml + "Name") != name) return false;
        var tag = row.GetProperty("tag").GetString();
        if (!string.IsNullOrEmpty(tag) && (string?)node.Attribute("Tag") != tag) return false;
        return row.GetProperty("events").EnumerateObject().All(binding =>
        {
            var expected = binding.Name == "Click" && replacement is { } updated ? updated.Handler : binding.Value.GetString();
            // These three RC15 navigation entries now restore the workspace's last page.
            // WorkspaceShell.Workspace_Click delegates to Navigate; WPF smoke covers history.
            if (binding.Name == "Click" && expected == "Navigate_Click" &&
                row.GetProperty("file").GetString() == "src/RFiDGear.Builder.App/MainWindow.xaml" &&
                name is "NavProjectsButton" or "NavStationButton" or "NavTestStationButton")
                expected = "Workspace_Click";
            return (string?)node.Attribute(binding.Name) == expected;
        });
    }
}
