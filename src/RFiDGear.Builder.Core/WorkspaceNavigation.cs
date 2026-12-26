namespace RFiDGear.Builder.Core;

/// <summary>Session navigation only; switching workspace never reloads project or card state.</summary>
public sealed class WorkspaceNavigation
{
    private readonly Stack<(string Page, string? Section)> history = new();
    private readonly Dictionary<string, string> lastPages = new(StringComparer.Ordinal);
    public string CurrentPage { get; private set; } = "Home";
    public bool CanGoBack => history.Count > 0;
    public (string Page, string? Section)? BackTarget => history.TryPeek(out var visit) ? visit : null;

    public static string WorkspaceFor(string page) => page switch
    {
        "Projects" or "Editor" or "Profiles" or "Analysis" or "Diff" => "Projects",
        "TestStation" or "Acceptance" => "TestStation",
        "Station" or "Home" or "Settings" or "Help" => page,
        _ => throw new ArgumentException("Unknown page.", nameof(page))
    };

    public string LastPageFor(string workspace) => lastPages.GetValueOrDefault(workspace, workspace);

    // Capture the section on departure. Later visits to the same page can select a different tab.
    public void Navigate(string page, bool addHistory = true, string? leavingSection = null)
    {
        var workspace = WorkspaceFor(page);
        if (addHistory && CurrentPage != page) history.Push((CurrentPage, leavingSection));
        CurrentPage = page;
        lastPages[workspace] = page;
    }

    public bool GoBack()
    {
        if (!history.TryPop(out var visit)) return false;
        Navigate(visit.Page, false);
        return true;
    }
}
