using System.Text.Json;

namespace RFiDGear.Builder.Runtime;

// Listing completeness is independent of authentication, available metadata and payloads.
internal static class InventoryListEvidence
{
    internal static bool TryAidList(JsonElement array, out IReadOnlyList<string> ids)
    {
        ids = [];
        if (array.ValueKind != JsonValueKind.Array) return false;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in array.EnumerateArray())
        {
            if (value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: 6 } aid ||
                aid == "000000" || !aid.All(Uri.IsHexDigit) || !seen.Add(aid.ToUpperInvariant())) return false;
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
