using System.Text.Json;

namespace RFiDGear.Builder.Runtime;

// Listing completeness is independent of authentication, available metadata and payloads.
internal static class InventoryListEvidence
{
    internal static bool IsAid(string? aid) => aid is { Length: 6 } && aid != "000000" && aid.All(Uri.IsHexDigit);

    internal static int? ConfirmedFileCount(JsonElement top)
    {
        if (top.ValueKind != JsonValueKind.Object || HasDuplicateFields(top) ||
            !top.TryGetProperty("readOnly", out var readOnly) || readOnly.ValueKind != JsonValueKind.True)
            throw new InvalidDataException("Die Inventur muss eindeutig und als nur lesend ausgewiesen sein.");
        if (!top.TryGetProperty("applicationId", out var aid) || aid.ValueKind != JsonValueKind.String || !IsAid(aid.GetString()))
            throw new InvalidDataException("Eine gültige Anwendungs-ID fehlt im Inventurnachweis.");
        if (top.TryGetProperty("schemaVersion", out var schema) && (schema.ValueKind != JsonValueKind.String || schema.GetString() != "1.0"))
            throw new InvalidDataException("Unbekannte Version des Inventurnachweises.");
        if (!top.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Array) return null;
        var seen = new HashSet<int>();
        foreach (var file in files.EnumerateArray())
        {
            if (file.ValueKind != JsonValueKind.Object ||
                !file.TryGetProperty("fileId", out var id) || id.ValueKind != JsonValueKind.Number ||
                !id.TryGetInt32(out int number) || number is < 0 or > 31 || !seen.Add(number))
                throw new InvalidDataException("Die Dateinummern der Inventur fehlen, sind ungültig oder doppelt.");
        }
        return top.TryGetProperty("listing", out var listing) && listing.ValueKind == JsonValueKind.String &&
            listing.GetString() == "NoError" && top.TryGetProperty("fileCount", out var count) &&
            count.ValueKind == JsonValueKind.Number && count.TryGetInt32(out int reported) && reported == seen.Count
            ? reported : null;
    }

    internal static bool TryAidList(JsonElement array, out IReadOnlyList<string> ids)
    {
        ids = [];
        if (array.ValueKind != JsonValueKind.Array) return false;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in array.EnumerateArray())
        {
            if (value.ValueKind != JsonValueKind.String || value.GetString() is not string aid ||
                !IsAid(aid) || !seen.Add(aid.ToUpperInvariant())) return false;
        }
        ids = Array.AsReadOnly(seen.Order(StringComparer.Ordinal).ToArray());
        return true;
    }

    internal static bool HasDuplicateFields(JsonElement obj)
    {
        if (obj.ValueKind == JsonValueKind.Array) return obj.EnumerateArray().Any(HasDuplicateFields);
        if (obj.ValueKind != JsonValueKind.Object) return false;
        var fields = new HashSet<string>(StringComparer.Ordinal);
        return obj.EnumerateObject().Any(field => !fields.Add(field.Name) || HasDuplicateFields(field.Value));
    }
}
