using System.Text.Json;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;

namespace RFiDGear.Builder.Runtime;

public sealed record CardRecognitionReport(
    string State, string Structure, string PiccState, IReadOnlyList<string> ApplicationIds,
    IReadOnlyList<string> ExpectedApplicationIds, IReadOnlyList<string> MatchingCredentials,
    string Summary, string Recommendation, bool ReadOnly, string CreatedAt)
{
    public string CardMode { get; init; } = CardOperationMode.FullCard;
    public int? PiccKeySettings { get; init; }
    public int? PiccFreeMemoryBytes { get; init; }
    public bool? CreateDeleteWithoutMasterKey { get; init; }
    public IReadOnlyList<string> ExtensionTargetAids { get; init; } = [];
    public bool ExtensionEligible { get; init; }
}

public sealed record CardRecognitionFiles(CardRecognitionReport Report, string TextPath, string JsonPath);

public sealed class CardRecognitionService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public CardRecognitionFiles Create(string projectDirectory, RFiDGearOperationArtifact operation,
        RFiDGearOperationEvaluation evaluation, DateTimeOffset? now = null)
    {
        if (operation.Kind != RFiDGearOperationKind.CardRecognitionReadOnly)
            throw new InvalidOperationException("Erkennungsbericht benötigt die strikt lesende Erkennungsoperation.");

        var root = Path.GetFullPath(projectDirectory);
        // Use the same definition for the report and the extension size check.
        var definitionPath = Path.Combine(root, "project.definition.json");
        using var project = File.Exists(definitionPath) ? JsonDocument.Parse(File.ReadAllText(definitionPath)) : null;
        var definition = project?.RootElement ?? default;
        var expected = ReadExpectedApplicationIds(definition);
        var plan = ReadPlan(root, definition);
        var evidence = evaluation.StructuredRun;
        var outcomes = evidence?.TaskOutcomes ?? [];
        var inventory = evaluation.State == RFiDGearOperationState.Successful
            ? evidence?.ConfirmedInventory(operation.Tasks) : null;
        var inventoryValid = inventory != null;
        var probesValid = inventoryValid && outcomes.Where(item => item.Type == "PICCAuthCheck").All(item => item.PiccAuthMatched.HasValue);
        var observed = inventoryValid ? inventory!.PiccApplicationIds : [];
        var cardMode = plan.CardMode;
        var extensionTargets = plan.ExtensionTargetAids;
        var settings = inventoryValid ? inventory!.PiccKeySettings : null;
        var createDeleteWithoutMasterKey = inventoryValid ? inventory!.PiccCreateDeleteWithoutMasterKey : null;
        var targetAlreadyPresent = observed.Intersect(extensionTargets, StringComparer.Ordinal).Order().ToArray();
        // A size lower bound can rule a card out. It cannot prove the space
        // required by the chip for application metadata or backup transactions.
        string? blocked = cardMode != CardOperationMode.ExtendExisting ? null :
            !inventoryValid ? "Die vollständige Liste der Anwendungen fehlt." :
            !probesValid ? "Die Rückmeldungen der PICC-Prüfungen sind unvollständig oder widersprüchlich." :
            observed.Count == 0 ? "Es wurde keine bestehende Anwendung erkannt. Bitte den Kartenmodus prüfen." :
            extensionTargets.Count == 0 || !extensionTargets.All(expected.Contains) || plan.MinimumFileBytes is null
                ? "Zielanwendungen und Prüfplan passen nicht zusammen. Bitte das Projekt erneut erstellen." :
            targetAlreadyPresent.Length > 0 ? $"Die Zielanwendung ist bereits vorhanden ({string.Join(", ", targetAlreadyPresent)}). Nicht überschreiben." :
            createDeleteWithoutMasterKey != true ? "Die erforderliche PICC-Berechtigung zum Anlegen neuer Anwendungen fehlt oder ist ungeklärt." :
            inventory!.PiccFreeMemoryBytes is not int free ? "Der freie Kartenspeicher ist unbekannt." :
            free <= plan.MinimumFileBytes.Value ? "Für die geplanten Dateien und deren Verwaltung ist zu wenig Speicher frei." : null;
        var extensionEligible = cardMode == CardOperationMode.ExtendExisting && blocked is null;

        var matches = new List<string>();
        foreach (var task in operation.Tasks.Where(task => task.Type == "PICCAuthCheck"))
        {
            var outcome = outcomes.FirstOrDefault(item => item.Position == task.Position);
            if (probesValid && outcome is { Type: "PICCAuthCheck", PiccAuthMatched: true, PiccAuthResult: "NoError" })
                matches.Add(CredentialName(task.Description));
        }

        var structure = !inventoryValid ? "UNBEKANNT" : ClassifyStructure(observed, expected);
        var picc = ClassifyPicc(matches);
        var state = !inventoryValid ? "UNKNOWN" : "RECOGNIZED";
        var summary = !inventoryValid
            ? "Der Transponder konnte nicht vollständig und autoritativ inventarisiert werden. Er wird nicht als leer eingestuft."
            : structure == "LEER"
                ? $"Die vollständige AID-Inventur war erfolgreich und enthält 0 Applications. PICC-Schlüsselstatus: {picc}."
                : $"Die vollständige AID-Inventur enthält {observed.Count} Application(s): {string.Join(", ", observed)}. PICC-Schlüsselstatus: {picc}.";
        var recommendation = cardMode == CardOperationMode.ExtendExisting
            ? blocked is not null ? "Erweiterung gesperrt. " + blocked :
                "Die Zielanwendungen sind frei. Den tatsächlichen Speicherbedarf und den Erhalt aller bestehenden Anwendungen separat prüfen. Keine Schreibfreigabe."
            : structure switch
        {
            "LEER" when picc is "STANDARD_AES" or "STANDARD_DES" => "Leerer Transponder mit passendem Standardzugang erkannt; Mastering kann bewusst gestartet werden.",
            "LEER" => "Struktur ist leer, der PICC-Schlüsselstatus ist aber nicht eindeutig Standard. Vor einem Schreiblauf Schlüsselzustand klären.",
            "ERWARTET_VOLLSTAENDIG" => "Die erwarteten Projekt-AIDs sind vollständig vorhanden. Für Details anschließend Produktivprüfung/Abnahme verwenden.",
            "ERWARTET_TEILWEISE" or "GEMISCHT" => "Nicht überschreiben. Teil- oder Fremdbelegung zuerst fachlich prüfen.",
            "FREMD" => "Nicht überschreiben. Der Transponder enthält ausschließlich nicht zum Projekt gehörende Applications.",
            "BELEGT" => "Projektlose Analyse abgeschlossen. Die aufgeführten Applications werden nur inventarisiert und nicht bewertet.",
            _ => "Keine Schreibaktion freigeben; Reader, Karte und Diagnosebericht prüfen."
        };

        var report = new CardRecognitionReport(state, structure, picc, observed, expected, matches,
            summary, recommendation, true, (now ?? DateTimeOffset.Now).ToString("O"))
        {
            CardMode = cardMode,
            PiccKeySettings = settings,
            PiccFreeMemoryBytes = inventoryValid ? inventory!.PiccFreeMemoryBytes : null,
            CreateDeleteWithoutMasterKey = createDeleteWithoutMasterKey,
            ExtensionTargetAids = extensionTargets,
            ExtensionEligible = extensionEligible
        };
        var directory = Path.Combine(root, "recognition");
        Directory.CreateDirectory(directory);
        var jsonPath = Path.Combine(directory, "card-recognition.result.json");
        var textPath = Path.Combine(directory, "card-recognition.result.txt");
        File.WriteAllText(jsonPath, JsonSerializer.Serialize(report, JsonOptions));
        File.WriteAllText(textPath, Render(report));
        return new(report, textPath, jsonPath);
    }

    private sealed record RecognitionPlan(string CardMode, IReadOnlyList<string> ExtensionTargetAids, long? MinimumFileBytes = null);

    private static RecognitionPlan ReadPlan(string root, JsonElement definition)
    {
        var path = Path.Combine(root, "card-recognition.plan.json");
        if (!File.Exists(path)) return new(CardOperationMode.FullCard, []);
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var mode = document.RootElement.TryGetProperty("cardMode", out var modeValue) ? modeValue.GetString() ?? CardOperationMode.FullCard : CardOperationMode.FullCard;
        if (InventoryListEvidence.HasDuplicateFields(document.RootElement))
            return new(mode, []);
        if (!document.RootElement.TryGetProperty("extensionTargetAids", out var aids) ||
            !InventoryListEvidence.TryAidList(aids, out var targets)) return new(mode, []);
        return new(mode, targets, mode == CardOperationMode.ExtendExisting
            ? MinimumTargetBytes(root, document.RootElement, targets, definition) : null);
    }

    private static long? MinimumTargetBytes(string root, JsonElement reader, IReadOnlyList<string> targets, JsonElement definition)
    {
        static string? Text(JsonElement item, string field) =>
            item.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        var path = Path.Combine(root, "acceptance.plan.json");
        if (!File.Exists(path) || targets.Count == 0 || !reader.TryGetProperty("readOnly", out var readOnly) ||
            readOnly.ValueKind != JsonValueKind.True || Text(reader, "schemaVersion") is not ("1.0" or "2.0") ||
            definition.ValueKind != JsonValueKind.Object || !definition.TryGetProperty("project", out var project) ||
            project.ValueKind != JsonValueKind.Object || !definition.TryGetProperty("applications", out var source) ||
            source.ValueKind != JsonValueKind.Array) return null;
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var plan = document.RootElement;
        if (plan.ValueKind != JsonValueKind.Object || InventoryListEvidence.HasDuplicateFields(plan) ||
            Text(plan, "schemaVersion") != "1.0" || string.IsNullOrWhiteSpace(Text(plan, "projectName")) ||
            Text(reader, "projectName") != Text(plan, "projectName") || string.IsNullOrWhiteSpace(Text(plan, "generatedAt")) ||
            Text(reader, "generatedAt") != Text(plan, "generatedAt") ||
            Text(project, "name") != Text(plan, "projectName") || Text(project, "generatedAt") != Text(plan, "generatedAt") ||
            !plan.TryGetProperty("applications", out var apps) || apps.ValueKind != JsonValueKind.Array) return null;
        // The definition includes existing applications. Only charge the selected
        // additions, but require every target to have exactly one source.
        var definitions = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in source.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || Text(item, "id") is not string id) return null;
            var aid = id.Trim();
            if (aid.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) aid = aid[2..];
            if (!InventoryListEvidence.IsAid(aid) || !definitions.TryAdd(aid, item)) return null;
        }

        var remaining = targets.ToHashSet(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var app in apps.EnumerateArray())
        {
            if (app.ValueKind != JsonValueKind.Object || Text(app, "aid") is not string aid || !remaining.Remove(aid) ||
                !definitions.TryGetValue(aid, out var original) || FileLayout(original) is not { } expected ||
                FileLayout(app) is not { } actual || expected.Count != actual.Count) return null;
            foreach (var (id, file) in expected)
            {
                if (!actual.TryGetValue(id, out var planned) || planned != file) return null;
                total += file.Size;
            }
        }
        return remaining.Count == 0 ? total : null;

        static Dictionary<int, (string Type, int Size)>? FileLayout(JsonElement app)
        {
            if (!app.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Array) return null;
            var layout = new Dictionary<int, (string, int)>();
            foreach (var file in files.EnumerateArray())
            {
                if (file.ValueKind != JsonValueKind.Object || !file.TryGetProperty("id", out var number) ||
                    number.ValueKind != JsonValueKind.Number || !number.TryGetInt32(out var id) ||
                    id is < 0 or > 31 || !file.TryGetProperty("size", out var size) ||
                    size.ValueKind != JsonValueKind.Number || !size.TryGetInt32(out var bytes) || bytes is < 1 or > 65535 ||
                    Text(file, "type") is not string type || type is not ("StdDataFile" or "BackupFile") ||
                    !layout.TryAdd(id, (type, bytes))) return null;
            }
            return layout;
        }
    }

    private static string[] ReadExpectedApplicationIds(JsonElement definition)
    {
        if (definition.ValueKind != JsonValueKind.Object || InventoryListEvidence.HasDuplicateFields(definition) ||
            !definition.TryGetProperty("applications", out var applications) || applications.ValueKind != JsonValueKind.Array) return [];
        return applications.EnumerateArray()
            .Select(item => item.ValueKind == JsonValueKind.Object && item.TryGetProperty("id", out var id) ? NormalizeAid(id.ToString()) : "")
            .Where(item => item.Length > 0).Distinct(StringComparer.Ordinal).Order().ToArray();
    }

    private static string ClassifyStructure(IReadOnlyCollection<string> observed, IReadOnlyCollection<string> expected)
    {
        if (observed.Count == 0) return "LEER";
        var observedSet = observed.ToHashSet(StringComparer.Ordinal);
        var expectedSet = expected.ToHashSet(StringComparer.Ordinal);
        if (expectedSet.Count == 0) return "BELEGT";
        if (expectedSet.Count > 0 && observedSet.SetEquals(expectedSet)) return "ERWARTET_VOLLSTAENDIG";
        var expectedPresent = observedSet.Count(expectedSet.Contains);
        if (expectedPresent == 0) return "FREMD";
        if (observedSet.All(expectedSet.Contains)) return "ERWARTET_TEILWEISE";
        return "GEMISCHT";
    }

    private static string ClassifyPicc(IReadOnlyList<string> matches) => matches.Count switch
    {
        0 => "UNBEKANNT",
        1 => matches[0],
        _ => "MEHRDEUTIG (" + string.Join(" + ", matches) + ")"
    };

    private static string CredentialName(string description)
    {
        foreach (var value in new[] { "STANDARD_DES", "STANDARD_AES", "TRANSPORT", "PRODUCTIVE" })
            if (description.Contains(value, StringComparison.Ordinal)) return value;
        return "UNBENANNT";
    }

    private static string NormalizeAid(string value)
    {
        var clean = value.Trim().Replace("0x", "", StringComparison.OrdinalIgnoreCase).ToUpperInvariant();
        return uint.TryParse(clean, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var id)
            ? id.ToString("X6", System.Globalization.CultureInfo.InvariantCulture)
            : "";
    }

    private static string Render(CardRecognitionReport report) =>
        "SieEncode Transponder-Erkennung (nur lesend)\r\n" +
        $"Zeit: {report.CreatedAt}\r\nStatus: {report.State}\r\nStruktur: {report.Structure}\r\n" +
        $"PICC-Schlüsselstatus: {report.PiccState}\r\nApplications: {(report.State != "RECOGNIZED" ? "unbekannt" : report.ApplicationIds.Count == 0 ? "keine" : string.Join(", ", report.ApplicationIds))}\r\n" +
        $"Erwartet: {(report.ExpectedApplicationIds.Count == 0 ? "keine Projekt-AIDs" : string.Join(", ", report.ExpectedApplicationIds))}\r\n\r\n" +
        $"PICC-KeySettings: {(report.PiccKeySettings is int settings ? settings.ToString("X2") : "nicht sicher gelesen")}\r\n" +
        $"Freier PICC-Speicher: {(report.PiccFreeMemoryBytes is int freeMemory ? freeMemory + " Byte" : "nicht sicher gelesen")}\r\n" +
        (report.PiccKeySettings is int flags
            ? $"  Masterkey änderbar: {YesNo((flags & 1) != 0)}\r\n  Applications ohne Masterkey auflisten: {YesNo((flags & 2) != 0)}\r\n  Applications ohne Masterkey erstellen/löschen: {YesNo((flags & 4) != 0)}\r\n  Konfiguration änderbar: {YesNo((flags & 8) != 0)}\r\n"
            : "") +
        $"Create/Delete ohne PICC-Masterkey: {(report.CreateDeleteWithoutMasterKey is bool allowed ? allowed ? "ja" : "nein" : "unbekannt")}\r\n" +
        (report.CardMode == CardOperationMode.ExtendExisting
            ? $"Erweiterungsziel: {(report.ExtensionTargetAids.Count == 0 ? "keine" : string.Join(", ", report.ExtensionTargetAids))}\r\nVorprüfung der Erweiterung: {(report.ExtensionEligible ? "bestanden" : "gesperrt")} · keine Schreibfreigabe\r\n"
            : "") + "\r\n" +
        report.Summary + "\r\nEmpfehlung: " + report.Recommendation + "\r\n\r\n" +
        "Sicherheitsregel: Nur eine erfolgreiche vollständige Inventur mit 0 Applications gilt als leer. Lesefehler oder fehlgeschlagene Schlüsselproben reichen dafür nicht aus.\r\n";

    private static string YesNo(bool value) => value ? "ja" : "nein";
}
