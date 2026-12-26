using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.App;

public sealed record ProfileListRow(string Id, string Kind, string Version, string Name, string Source)
{
    public bool IsBase => Kind == "base";
    public string KindLabel => IsBase ? "Grundprofil" : "Zusatzprofil";
    public string Digest { get; private init; } = "";
    public string Identity { get; private init; } = "";
    public string CardFields { get; private init; } = "";
    public string Requirements { get; private init; } = "";
    public string Structure { get; private init; } = "";
    private string SearchText { get; init; } = "";

    internal static ProfileListRow Create(ProfileDefinition profile, string source = "")
    {
        var info = profile.Profile;
        var card = DescribeInputs(profile.Variables, "card");
        var project = DescribeInputs(profile.Variables, "project");
        var names = string.Join(", ", profile.Applications.Select(app => app.Name));
        var fileCount = profile.Applications.Sum(app => app.Files.Count);
        var apps = profile.Applications.Count == 1 ? $"1 Anwendung ({names})" : $"{profile.Applications.Count} Anwendungen";
        var files = fileCount == 1 ? "1 Datei" : $"{fileCount} Dateien";
        var structure = $"{apps} · {files} · {profile.Applications.Sum(app => app.KeyCount)} Anwendungsschlüssel";
        return new(info.Id, info.Kind, info.Version, info.Name, source)
        {
            Digest = ProfileIdentityService.ComputeDigest(profile),
            Identity = $"{info.Name} · Version {info.Version} · ID {info.Id} · Code {info.Code}",
            CardFields = card,
            Requirements = $"Je Karte   {card}\nIm Projekt   {project}",
            Structure = profile.Applications.Count < 2 ? structure : $"{structure}\n{names}",
            SearchText = string.Join(' ', info.Name, info.Id, info.Code, info.Version, names, card, project,
                string.Join(' ', profile.Variables.Select(field => field.Id)))
        };
    }

    internal static string DescribeInputs(IEnumerable<VariableDefinition> variables, string scope)
    {
        var fields = variables.Where(field => field.Scope == scope).Select(field =>
        {
            var label = string.IsNullOrWhiteSpace(field.Label) ? field.Id : MainWindow.NormalizeVisibleFieldLabel(field.Id, field.Label);
            var length = field.Length?.ToString() ?? (field.AllowedLengths is { Count: > 0 } lengths
                ? string.Join("/", lengths)
                : (field.MinLength, field.MaxLength) switch
                {
                    (int min, int max) => $"{min}–{max}",
                    (int min, null) => $"ab {min}",
                    _ => $"bis {field.MaxLength}"
                });
            var unit = field.Type switch
            {
                "digits" => length == "1" ? "Ziffer" : "Ziffern",
                "hex" => "HEX-Zeichen",
                _ => "Zeichen"
            };
            var optional = field.Required ? "" : ", optional";
            var preset = string.IsNullOrEmpty(field.Default) ? "" : ", mit Vorgabe";
            return $"{label} ({length} {unit}{optional}{preset})";
        });
        return string.Join(" · ", fields.DefaultIfEmpty("Keine Eingaben"));
    }

    internal bool Matches(string query) => query.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .All(term => SearchText.Contains(term, StringComparison.CurrentCultureIgnoreCase));

    internal ProfileDefinition RequireCurrent(ProfileLibrary library)
    {
        var profile = library.Profiles.SingleOrDefault(p => p.Profile.Id == Id);
        if (profile is null || profile.Profile.Kind != Kind || ProfileIdentityService.ComputeDigest(profile) != Digest)
            throw new InvalidOperationException("Das gewählte Profil hat sich inzwischen geändert. Bitte die Profile neu laden und die Auswahl erneut prüfen.");
        return profile;
    }
}
