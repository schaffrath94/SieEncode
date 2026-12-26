using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.App;

// Describe only the final file rights of the selected application. Temporary
// creation settings and library/customer permissions are different concepts.
internal sealed record ApplicationKeyUsage(string Summary, string Files)
{
    internal static ApplicationKeyUsage For(ApplicationDefinition application, int number)
    {
        var files = new List<string>();
        var roles = new List<string>();
        if (number == 0) roles.Add("Anwendungsmaster");
        foreach (var file in application.Files.OrderBy(f => f.Id))
        {
            var rights = new List<string>();
            if (file.Access.Read == number) rights.Add("Lesen");
            if (file.Access.Write == number) rights.Add("Schreiben");
            if (file.Access.ReadWrite == number) rights.Add("Lesen/Schreiben");
            if (file.Access.Change == number) rights.Add("Rechte ändern");
            if (rights.Count == 0) continue;
            roles.AddRange(rights);
            files.Add($"Datei {file.Id:X2} (HEX) · {file.Name} · {string.Join(", ", rights)}");
        }
        var summary = roles.Count == 0 ? "Kein direktes Dateirecht im Zielprofil" : string.Join(", ", roles.Distinct());
        return new(summary, string.Join("\n", files));
    }
}
