using System.Text.Json;
using System.Text.Json.Nodes;

namespace RFiDGear.Builder.Core;

/// <summary>Metadata for local inspection only. No value here activates a host or approves a card operation.</summary>
public static class OfficialHostContract
{
    public const string Id = "SieEncode.RFiDGear.ExternalControl.v2";

    public static bool IsReaderPlan(JsonObject node, string projectName) =>
        node["schemaVersion"]?.GetValue<string>() == "2.0" &&
        node["projectName"]?.GetValue<string>() == projectName &&
        node["readOnly"]?.GetValue<bool>() == true &&
        node["readerMethod"]?.GetValue<string>() == "scanReader" &&
        node["inventory"]?.GetValue<string>() == "unavailable" &&
        node["piccCredentialProbes"] is JsonArray { Count: 0 } && !node.ContainsKey("project");

    public static bool IsHostPlan(JsonObject node, string projectName) =>
        node["schemaVersion"]?.GetValue<string>() == "2.0" && node["contractId"]?.GetValue<string>() == Id &&
        node["projectName"]?.GetValue<string>() == projectName && node["readerMethod"]?.GetValue<string>() == "scanReader" &&
        node["transport"]?.GetValue<string>() == "RFiDGear.ExternalControl" && node["keyProvider"]?.GetValue<string>() == "bridge-client" &&
        node["executionApproved"]?.GetValue<bool>() == false && node["inventoryComplete"]?.GetValue<bool>() == false &&
        node["privacy"]?["rfPrjMayContainKeys"]?.GetValue<bool>() == false &&
        node["resultSemantics"]?["independentReadbackRequired"]?.GetValue<bool>() == true &&
        node["safety"]?["requireCardApproval"]?.GetValue<bool>() == true && node["safety"]?["retryUnknownRun"]?.GetValue<bool>() == false;

    public static bool MatchesProject(JsonObject node, ProjectDefinition project) =>
        IsHostPlan(node, project.Project.Name) && node["generatedAt"]?.GetValue<string>() is { Length: > 0 } time &&
        JsonNode.DeepEquals(node, ContractArtifactFactory.BuildHostContract(project, time));

    public static bool HasReaderPlan(string directory, string projectName)
    {
        try
        {
            var path = Path.Combine(directory, "card-recognition.plan.json");
            var file = new FileInfo(path);
            if (!file.Exists || file.Length is <= 0 or > 65536 || file.Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
            return JsonNode.Parse(File.ReadAllText(file.FullName)) is JsonObject node && IsReaderPlan(node, projectName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or JsonException or ArgumentException)
        {
            return false;
        }
    }
}
