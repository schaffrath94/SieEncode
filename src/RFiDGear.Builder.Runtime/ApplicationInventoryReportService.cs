using System.Text;
using System.Text.Json;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;

namespace RFiDGear.Builder.Runtime;

public sealed record ApplicationInventoryReportFiles(string TextPath, string JsonPath, string Summary)
{
    public bool ListingComplete { get; init; }
}

// The authentication result and the result of reading application settings are independent.
public sealed record ApplicationSettingsEvidence(string? Settings, string? KeyType, int? MaxKeys)
{
    public static ApplicationSettingsEvidence FromRuntime(JsonElement top)
    {
        string? Read(string name) => top.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.String
            ? item.GetString() : null;
        if (Read("applicationSettings") != "NoError") return new(null, null, null);
        var settings = Read("keySettings");
        var type = Read("keyType");
        return new(settings is { Length: 2 } && settings.All(Uri.IsHexDigit) ? settings.ToUpperInvariant() : null,
            type is "DF_KEY_DES" or "DF_KEY_3K3DES" or "DF_KEY_AES" ? type : null,
            top.TryGetProperty("maxNumberOfKeys", out var count) && count.ValueKind == JsonValueKind.Number &&
            count.TryGetInt32(out int max) && max is >= 1 and <= 14 ? max : null);
    }
}

public sealed class ApplicationInventoryReportService
{
    public ApplicationInventoryReportFiles Create(string root, string runtimeArtifactPath, string? expectedAid = null)
    {
        var directory = Path.GetFullPath(root);
        var source = Path.GetFullPath(runtimeArtifactPath);
        var prefix = directory.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!source.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || !File.Exists(source))
            throw new InvalidDataException("Runtime-Inventur fehlt oder liegt außerhalb des Analyseordners.");
        // Use the same snapshot for validation, display, comparison and the archived evidence.
        var snapshot = File.ReadAllText(source);
        using var json = JsonDocument.Parse(snapshot);
        var top = json.RootElement;
        var count = InventoryListEvidence.ConfirmedFileCount(top);
        var aid = Value(top, "applicationId", "unbekannt");
        if (expectedAid != null && !string.Equals(aid, ProfileValidator.NormalizeAid(expectedAid), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Die Inventur gehört nicht zur ausgewählten Anwendung.");
        var auth = Value(top, "authentication", "unbekannt");
        var listing = Value(top, "listing", "unbekannt");
        var authText = auth switch
        {
            "NoError" => "erfolgreich",
            "AuthFailure" or "PermissionDenied" => "abgelehnt",
            _ => "ungeklärt"
        };
        var settings = ApplicationSettingsEvidence.FromRuntime(top);
        var keySettings = settings.Settings ?? "nicht sicher gelesen";
        var keyType = settings.KeyType ?? "nicht sicher gelesen";
        var maxKeys = settings.MaxKeys?.ToString() ?? "nicht sicher gelesen";
        var readable = top.TryGetProperty("files", out var entries) && entries.ValueKind == JsonValueKind.Array
            ? entries.EnumerateArray().Count(file => FileInventoryEvidence.FromRuntime(file).State == InventoryReadState.Complete)
            : 0;
        var builder = new StringBuilder();
        builder.AppendLine("SieEncode Teststation · Application-Inventur (nur lesend)")
            .AppendLine($"Application: {aid}").AppendLine($"Authentisierung: {auth}")
            .AppendLine($"KeySettings: {keySettings} · KeyType: {keyType} · MaxKeys: {maxKeys}")
            .AppendLine($"Auflistung: {listing} · Dateien: {(count is int knownCount ? knownCount : "nicht vollständig inventarisierbar")} · Inhalte vollständig gelesen: {readable}").AppendLine();
        if (top.TryGetProperty("files", out var files) && files.ValueKind == JsonValueKind.Array)
        {
            foreach (var file in files.EnumerateArray())
            {
                var evidence = FileInventoryEvidence.FromRuntime(file);
                string Meta(string name, string fallback) => evidence.MetadataRead ? Value(file, name, fallback) : fallback;
                builder.AppendLine($"File {Value(file, "fileId", "?")} · {Meta("fileType", "Typ unbekannt")} · {Meta("declaredSize", "Größe unbekannt")} Byte")
                    .AppendLine($"  Kommunikation: {Meta("communicationMode", "unbekannt")} · Metadaten: {Value(file, "metadataResult", "unbekannt")} · Inhalt: {Value(file, "contentResult", "nicht versucht")}");
                builder.AppendLine("  Lesenachweis: " + evidence.Description);
                if (evidence.MetadataRead && file.TryGetProperty("access", out var access) && access.ValueKind == JsonValueKind.Object) builder.AppendLine($"  Rechte: Lesen Key {Value(access, "read", "?")} · Schreiben Key {Value(access, "write", "?")} · Lesen/Schreiben Key {Value(access, "readWrite", "?")} · Ändern Key {Value(access, "change", "?")}");
                if (file.TryGetProperty("hex", out var hex) && hex.ValueKind == JsonValueKind.String)
                {
                    builder.AppendLine("  HEX: " + hex.GetString());
                    builder.AppendLine("  ASCII: " + Value(file, "ascii", ""));
                }
                builder.AppendLine();
            }
        }
        builder.AppendLine("Hinweis: Nicht lesbar bedeutet nicht leer. Value- und Record-Files werden in dieser Version inventarisiert, aber ihr Inhalt noch nicht ausgelesen.");
        var reportDirectory = Path.Combine(directory, "report"); Directory.CreateDirectory(reportDirectory);
        var textPath = Path.Combine(reportDirectory, "application-inventory.result.txt");
        var jsonPath = Path.Combine(reportDirectory, "application-inventory.result.json");
        File.WriteAllText(textPath, builder.ToString()); File.WriteAllText(jsonPath, snapshot);
        var pdfPath = Path.Combine(reportDirectory, "application-inventory.result.pdf");
        new CardReportPdfService().Save(new InventoryCardReportFactory().Create(top, source), pdfPath);
        File.AppendAllText(textPath, Environment.NewLine + "PDF-Istreport: " + pdfPath + Environment.NewLine);
        return new(textPath, jsonPath, count is int known
            ? $"AID {aid} · Dateien aufgelistet {known} · Inhalte vollständig gelesen {readable} · Anmeldung {authText}."
            : $"AID {aid} · Dateiliste nicht vollständig bestätigt · Anmeldung {authText}. Dateien können vorhanden sein.")
        {
            ListingComplete = count.HasValue
        };
    }

    private static string Value(JsonElement element, string name, string fallback)
        => element.TryGetProperty(name, out var value) && value.ValueKind is not JsonValueKind.Null and not JsonValueKind.Undefined ? value.ToString() : fallback;
}
