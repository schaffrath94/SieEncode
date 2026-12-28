using System.Text.Json;
using System.Text.Json.Nodes;

namespace RFiDGear.Builder.Core;

/// <summary>Metadata for local inspection only. No value here activates a host or approves a card operation.</summary>
public static class OfficialHostContract
{
    public const string Id = "SieEncode.RFiDGear.ExternalControl.v2";

    private static bool ValidTime(string? value) => DateTime.TryParseExact(value, "s",
        System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _);

    private static string[]? ReadTargets(JsonObject reader)
    {
        if (!reader.ContainsKey("extensionTargetAids")) return null;
        if (reader["extensionTargetAids"] is not JsonArray { Count: > 0 } targets)
            throw new InvalidDataException();
        var aids = targets.Select(n => ProfileValidator.NormalizeAid(n?.GetValue<string>() ?? "")).ToArray();
        if (aids.Distinct(StringComparer.Ordinal).Count() != aids.Length) throw new InvalidDataException();
        return aids;
    }

    private static bool IsReaderPlan(JsonObject node, string projectName) =>
        node["generatedAt"]?.GetValue<string>() is { } time && ValidTime(time) &&
        JsonNode.DeepEquals(node, ContractArtifactFactory.BuildReaderPlan(projectName, time, ReadTargets(node)));

    // Standalone builds have no trusted profile source. Derive their expected list of
    // projects from the manifest, never from the operations declared in the host file.
    // With a source we also compare build modes and extension targets to the profiles.
    public static bool MatchesLayout(JsonObject manifest, JsonObject host, JsonObject reader,
        string name, ProjectDefinition? project, ComposedProfiles? profiles, out bool coding, JsonObject? acceptance = null)
    {
        coding = true;
        if (manifest["hostContract"]?.GetValue<string>() != Id ||
            manifest["projectName"]?.GetValue<string>() != name ||
            manifest["schemaVersion"]?.GetValue<string>() != "2.0" ||
            manifest["bundledRuntime"]?.GetValue<bool>() != false ||
            manifest["generatedAt"]?.GetValue<string>() is not { } time || !ValidTime(time) ||
            manifest["buildModes"] is not JsonArray { Count: 1 or 2 } modes ||
            manifest["features"] is not JsonObject features) return false;

        var build = modes.Select(n => n?.GetValue<string>() ?? "").ToList();
        var comparer = StringComparer.OrdinalIgnoreCase;
        if (build.Any(mode => !comparer.Equals(mode, "Mastering") && !comparer.Equals(mode, "Coding")) ||
            build.Distinct(comparer).Count() != build.Count) return false;
        coding = build.Contains("Coding", comparer);
        var extension = features.ContainsKey("extensionExistingCard");
        if ((extension && features["extensionExistingCard"]?.GetValue<bool>() != true) ||
            features["cardRecognitionReadOnly"]?.GetValue<bool>() != true ||
            features["cardPreflightReadOnly"]?.GetValue<bool>() != true ||
            features["acceptancePlan"]?.GetValue<bool>() != true ||
            features["masteringFullInitialization"]?.GetValue<bool>() != !extension ||
            features["recoveryFormat"]?.GetValue<bool>() != !extension ||
            features["payloadOnly"]?.GetValue<bool>() != coding ||
            features["finalVerification"]?.GetValue<bool>() != coding) return false;
        var definition = project ?? new ProjectDefinition
        {
            Project = new ProjectSection
            {
                Name = name, Build = build,
                CardMode = extension ? CardOperationMode.ExtendExisting : CardOperationMode.FullCard
            }
        };
        if (definition.Project.Name != name || !definition.Project.Build.SequenceEqual(build, comparer) ||
            CardOperationMode.IsExtension(definition) != extension || project is not null && profiles is null)
            return false;
        var aids = ReadTargets(reader);
        if (extension != (aids is not null)) return false;
        if (extension && profiles is not null)
            aids = CardOperationMode.SelectApplications(profiles, definition)
                .Select(application => ProfileValidator.NormalizeAid(application.Id)).ToArray();
        if (acceptance is not null)
        {
            if (acceptance["projectName"]?.GetValue<string>() != name ||
                acceptance["generatedAt"]?.GetValue<string>() != time ||
                acceptance["cardVerified"]?.GetValue<bool>() != false) return false;
            if (project is not null)
            {
                var stamp = DateTime.ParseExact(time, "s", System.Globalization.CultureInfo.InvariantCulture);
                var context = new ContractArtifactContext(project, profiles!, "", "", stamp);
                if (!JsonNode.DeepEquals(acceptance, ContractArtifactFactory.BuildAcceptancePlan(context, coding))) return false;
            }
        }
        return JsonNode.DeepEquals(host, ContractArtifactFactory.BuildHostContract(definition, time)) &&
               JsonNode.DeepEquals(reader, ContractArtifactFactory.BuildReaderPlan(name, time, aids));
    }

    public static bool HasReaderPlan(string directory, string projectName)
    {
        try
        {
            var path = Path.Combine(directory, "card-recognition.plan.json");
            var file = new FileInfo(path);
            if (!file.Exists || file.Length is <= 0 or > 65536 || file.Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
            return JsonNode.Parse(File.ReadAllText(file.FullName)) is JsonObject node && IsReaderPlan(node, projectName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException or JsonException or ArgumentException)
        {
            return false;
        }
    }
}
