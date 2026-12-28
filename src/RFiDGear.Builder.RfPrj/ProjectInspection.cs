using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.RfPrj;

public sealed record InspectionIssue(string Code, string Message, string? File = null);
public sealed record InspectedFile(string Name, string Kind, bool Exists, long? Size = null);
public sealed record InspectedProject(string Name, string ManifestVersion, int TaskCount, bool DependencyGraphValid, IReadOnlyDictionary<string, int> TaskTypes);

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ProjectPreflightScope
{
    Build,
    Operational,
    Artifact
}

public sealed class ProjectPreflightReport
{
    public string SchemaVersion { get; init; } = "1.0";
    public string ProjectName { get; init; } = "";
    public string GeneratedAt { get; init; } = "";
    public ProjectPreflightScope Scope { get; init; }
    public string Status => Issues.Count == 0 ? "OK" : "ERROR";
    public List<InspectionIssue> Issues { get; init; } = [];
    public List<InspectedFile> Files { get; init; } = [];
    public List<InspectedProject> Projects { get; init; } = [];
    public List<string> Limitations { get; init; } = [];
}

public static class ProjectPreflight
{
    private static readonly string[] ContractFiles =
    [
        "recovery.plan.json", "card-preflight.plan.json", "card-recognition.plan.json", "project.definition.json", "builder.manifest.json", "acceptance.plan.json",
        "rfidgear.host-contract.json"
    ];

    public static ProjectPreflightReport Inspect(ProjectDefinition project, ProfileLibrary library, string configPath, string projectDirectory,
        ProjectPreflightScope scope = ProjectPreflightScope.Build)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(library);
        var root = Path.GetFullPath(projectDirectory);
        var report = new ProjectPreflightReport
        {
            ProjectName = project.Project.Name,
            GeneratedAt = DateTime.Now.ToString("s", System.Globalization.CultureInfo.InvariantCulture),
            Scope = scope
        };
        var requireProductiveSecrets = scope == ProjectPreflightScope.Build &&
            project.Project.Build.Contains("Coding", StringComparer.OrdinalIgnoreCase);
        foreach (var issue in ProjectContractValidator.Validate(project, library, requireProductiveSecrets,
                     requireTransportSecrets: scope != ProjectPreflightScope.Operational))
            report.Issues.Add(new InspectionIssue(issue.Code, issue.Message));

        if (scope == ProjectPreflightScope.Operational)
            report.Limitations.Add("Grundkeys (Transport) und Produktivschlüssel werden im Betriebscheck absichtlich nicht aus dem Vault geladen. Fehlende Werte in der schlüsselfreien Projektdefinition sind kein Schlüsselfehler. Vollständigkeit und Format müssen mit entsperrtem Vault beim Projektbuild geprüft werden; der Betriebscheck bestätigt keine Authentisierung an einer Karte.");

        ComposedProfiles? composed = null;
        try { composed = library.Compose(project.Profiles.Base, project.Profiles.Customers); }
        catch (Exception exception) { report.Issues.Add(new InspectionIssue("PROFILE_COMPOSITION", exception.Message)); }

        var expectedContracts = ContractFiles.ToList();
        if (project.Project.Build.Contains("Coding", StringComparer.OrdinalIgnoreCase)) expectedContracts.Add("coding.schema.json");
        foreach (var name in expectedContracts) InspectContract(project, configPath, root, name, report);

        var bindings = InspectHostLayout(root, report, project, composed, out _);
        foreach (var name in ExpectedProjects(project, bindings is not null)) InspectRfPrj(root, name, report, bindings);
        if (scope == ProjectPreflightScope.Operational && bindings is null)
        {
            var additiveRecognitionFiles = report.Issues
                .Where(IsMissingAdditiveRecognitionArtifact)
                .ToArray();
            foreach (var issue in additiveRecognitionFiles) report.Issues.Remove(issue);
            if (additiveRecognitionFiles.Length > 0)
                report.Limitations.Add("Kompatibler Altbuild: Das frühere RC15-Erkennungsmodul fehlt. Die lokale Prüfung ersetzt keine Kartenfreigabe. Für die neue Schnittstelle das Projekt neu bauen.");
        }
        return report;
    }

    public static ProjectPreflightReport InspectArtifacts(string projectDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectDirectory);
        var root = Path.GetFullPath(projectDirectory);
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException($"Projektordner nicht gefunden: {root}");

        var definitionPath = Path.Combine(root, "project.definition.json");
        var projectName = Path.GetFileName(root);
        if (File.Exists(definitionPath))
        {
            try
            {
                using var definition = JsonDocument.Parse(File.ReadAllText(definitionPath));
                if (definition.RootElement.TryGetProperty("project", out var project) &&
                    project.TryGetProperty("name", out var name) && !string.IsNullOrWhiteSpace(name.GetString()))
                    projectName = name.GetString()!;
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or IOException or UnauthorizedAccessException) { }
        }

        var report = new ProjectPreflightReport
        {
            ProjectName = projectName,
            GeneratedAt = DateTime.Now.ToString("s", System.Globalization.CultureInfo.InvariantCulture),
            Scope = ProjectPreflightScope.Artifact,
            Limitations =
            {
                "Die Quelldefinition fehlt. Profilbindung und Aktualität gegenüber einer *.project.json können deshalb nicht geprüft werden.",
                "Produktive Schlüsselwerte werden für die strukturelle Artefaktprüfung nicht geladen."
            }
        };

        var bindings = InspectHostLayout(root, report, null, null, out var coding);
        foreach (var name in new[] { "project.definition.json", "builder.manifest.json", "recovery.plan.json", "card-preflight.plan.json", "acceptance.plan.json" })
            InspectArtifactContract(root, projectName, name, required: true, report);
        if (bindings is null || coding)
            InspectArtifactContract(root, projectName, "coding.schema.json", required: true, report);
        InspectArtifactContract(root, projectName, "card-recognition.plan.json", required: bindings is not null, report);
        InspectArtifactContract(root, projectName, "rfidgear.host-contract.json", required: bindings is not null, report);

        var rfPrjFiles = Directory.EnumerateFiles(root, "*.rfPrj", SearchOption.TopDirectoryOnly)
            .Order(StringComparer.OrdinalIgnoreCase).ToArray();
        if (rfPrjFiles.Length == 0)
            report.Issues.Add(new InspectionIssue("RFPRJ_MISSING", "Der Projektordner enthält kein RFiDGear-Projekt."));
        foreach (var path in rfPrjFiles) InspectRfPrj(root, Path.GetFileName(path), report, bindings);
        return report;
    }

    private static void InspectArtifactContract(string root, string projectName, string name, bool required, ProjectPreflightReport report)
    {
        var path = Path.Combine(root, name);
        var exists = File.Exists(path);
        report.Files.Add(new InspectedFile(name, "contract", exists, exists ? new FileInfo(path).Length : null));
        if (!exists)
        {
            if (required) report.Issues.Add(new InspectionIssue("FILE_MISSING", "Erwartete Vertragsdatei fehlt.", name));
            else report.Limitations.Add($"Optionaler Vertrag '{name}' ist in diesem älteren Build nicht vorhanden.");
            return;
        }

        try
        {
            var node = JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? throw new InvalidDataException("JSON-Wurzel ist kein Objekt.");
            var artifactProjectName = node["projectName"]?.GetValue<string>() ?? node["project"]?["name"]?.GetValue<string>();
            if (!string.IsNullOrWhiteSpace(artifactProjectName) && !string.Equals(artifactProjectName, projectName, StringComparison.Ordinal))
                report.Issues.Add(new InspectionIssue("PROJECT_NAME_MISMATCH", $"Projektname '{artifactProjectName}' passt nicht zu '{projectName}'.", name));
            if (name == "builder.manifest.json" && node["rfPrjManifestVersion"]?.GetValue<string>() != "2.0.6")
                report.Issues.Add(new InspectionIssue("RFPRJ_VERSION", "Erwartete rfPrj-Manifestversion 2.0.6 fehlt.", name));
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException or InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException)
        {
            report.Issues.Add(new InspectionIssue("JSON_INVALID", exception.Message, name));
        }
    }

    private static void InspectContract(ProjectDefinition project, string configPath, string root, string name, ProjectPreflightReport report)
    {
        var path = Path.Combine(root, name);
        var exists = File.Exists(path);
        report.Files.Add(new InspectedFile(name, "contract", exists, exists ? new FileInfo(path).Length : null));
        if (!exists) { report.Issues.Add(new InspectionIssue("FILE_MISSING", "Erwartete Vertragsdatei fehlt.", name)); return; }
        try
        {
            var node = JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? throw new InvalidDataException("JSON-Wurzel ist kein Objekt.");
            var artifactProjectName = node["projectName"]?.GetValue<string>() ?? node["project"]?["name"]?.GetValue<string>();
            if (!string.Equals(artifactProjectName, project.Project.Name, StringComparison.Ordinal))
                report.Issues.Add(new InspectionIssue("PROJECT_NAME_MISMATCH", $"Projektname '{artifactProjectName}' passt nicht zu '{project.Project.Name}'.", name));
            if (name == "builder.manifest.json")
            {
                var expectedHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(configPath)));
                var actualHash = node["configSha256"]?.GetValue<string>();
                if (!string.Equals(expectedHash, actualHash, StringComparison.OrdinalIgnoreCase))
                    report.Issues.Add(new InspectionIssue("PROJECT_STALE", "Builder-Manifest gehört nicht zum aktuellen Stand der Projektkonfiguration.", name));
                if (node["rfPrjManifestVersion"]?.GetValue<string>() != "2.0.6")
                    report.Issues.Add(new InspectionIssue("RFPRJ_VERSION", "Erwartete rfPrj-Manifestversion 2.0.6 fehlt.", name));
            }
            var text = node.ToJsonString();
            foreach (var secret in ProductiveSecrets(project))
                if (text.Contains(secret, StringComparison.Ordinal))
                {
                    report.Issues.Add(new InspectionIssue("SECRET_IN_CONTRACT", "Vertragsdatei enthält einen produktiven Schlüsselwert.", name));
                    break;
                }
        }
        catch (Exception exception) { report.Issues.Add(new InspectionIssue("JSON_INVALID", exception.Message, name)); }
    }

    // Older operational builds can lack the optional recognition pair. A partial new
    // build must not inherit that compatibility exception or claim a full inventory.
    private static OfficialProjectTasks? InspectHostLayout(string root, ProjectPreflightReport report, ProjectDefinition? project,
        ComposedProfiles? profiles, out bool coding)
    {
        coding = true;
        JsonObject? Read(string file)
        {
            var path = Path.Combine(root, file);
            return File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject : null;
        }
        try
        {
            var manifest = Read("builder.manifest.json");
            var host = Read("rfidgear.host-contract.json");
            var recognition = Read("card-recognition.plan.json");
            if (manifest?["hostContract"] is null && manifest?["schemaVersion"]?.GetValue<string>() != "2.0" &&
                host?["schemaVersion"]?.GetValue<string>() != "2.0" && recognition?["schemaVersion"]?.GetValue<string>() != "2.0") return null;
            var acceptance = Read("acceptance.plan.json");
            if (manifest is null || host is null || recognition is null || acceptance is null ||
                !OfficialHostContract.MatchesLayout(manifest, host, recognition, report.ProjectName, project, profiles, out coding, acceptance) ||
                File.Exists(Path.Combine(root, "coding.schema.json")) != coding ||
                File.Exists(Path.Combine(root, report.ProjectName + "_CardRecognition_ReadOnly.rfPrj")))
                throw new InvalidDataException();
            if (host["preparedProjects"] is not JsonArray list) throw new InvalidDataException();
            var prepared = list.Select(p => p?["project"]?.GetValue<string>()).ToArray();
            var names = Directory.EnumerateFiles(root, "*.rfPrj", SearchOption.TopDirectoryOnly).Select(Path.GetFileName);
            if (prepared.Length == 0 || !prepared.Order(StringComparer.Ordinal).SequenceEqual(names.Order(StringComparer.Ordinal)))
                throw new InvalidDataException();
            report.Limitations.Add("Nur lokale Vorbereitung für das separate RFiDGear. Keine Karteninventur oder Freigabe zur Ausführung.");
            return OfficialProjectTasks.FromLayout(list, recognition, acceptance, project, profiles);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or
            InvalidDataException or JsonException or ArgumentException)
        {
            report.Issues.Add(new InspectionIssue("HOST_LAYOUT", "Die Dateien für das separate RFiDGear sind unvollständig oder widersprüchlich. Projekt in einem neuen Ordner bauen."));
        }
        // An invalid separate-host layout must never fall back to legacy inspection.
        return new OfficialProjectTasks();
    }

    private static void InspectRfPrj(string root, string name, ProjectPreflightReport report, OfficialProjectTasks? bindings)
    {
        var path = Path.Combine(root, name);
        var exists = File.Exists(path);
        report.Files.Add(new InspectedFile(name, "rfPrj", exists, exists ? new FileInfo(path).Length : null));
        if (!exists) { report.Issues.Add(new InspectionIssue("FILE_MISSING", "Erwartetes RFiDGear-Projekt fehlt.", name)); return; }
        try
        {
            var project = bindings is null ? RfPrjArchive.Load(path) : RfPrjArchive.LoadPrepared(path);
            if (bindings is not null) bindings.Validate(root, name, project);
            else if (project.Tasks.Any(t => t.Element("KeyBindings") is not null))
                throw new InvalidDataException("Schlüsselbindungen ohne passenden Vertrag für das Original.");
            var plaintextSecrets = RfPrjSecretProtection.FindPlaintextSecretElements(project);
            if (plaintextSecrets.Count > 0)
            {
                var message = $"RFiDGear-Projekt enthält {plaintextSecrets.Count} Klartext-Schlüsselfeld(er) und muss in das Referenzformat migriert werden.";
                if (report.Scope == ProjectPreflightScope.Build)
                    report.Issues.Add(new InspectionIssue("RFPRJ_PLAINTEXT_SECRET", message, name));
                else
                    report.Limitations.Add($"Unsicheres Altprojekt '{name}': {message}");
            }
            var tasks = project.Summarize();
            var graphIssues = ValidateDependencies(tasks);
            foreach (var issue in graphIssues) report.Issues.Add(issue with { File = name });
            var masteringInputsRequired = name.EndsWith("_Mastering.rfPrj", StringComparison.OrdinalIgnoreCase);
            foreach (var issue in ValidateIoPaths(tasks, root, masteringInputsRequired,
                         requireZero: bindings is not null && masteringInputsRequired))
                report.Issues.Add(issue with { File = name });
            if (project.ManifestVersion != "2.0.6") report.Issues.Add(new InspectionIssue("RFPRJ_VERSION", $"rfPrj verwendet Manifestversion '{project.ManifestVersion}' statt 2.0.6.", name));
            if (tasks.Count == 0) report.Issues.Add(new InspectionIssue("TASKS_EMPTY", "RFiDGear-Projekt enthält keine Tasks.", name));
            report.Projects.Add(new InspectedProject(name, project.ManifestVersion, tasks.Count, graphIssues.Count == 0,
                tasks.GroupBy(task => task.Type, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal)));
        }
        catch (Exception exception) { report.Issues.Add(new InspectionIssue("RFPRJ_INVALID", exception.Message, name)); }
    }

    public static List<InspectionIssue> ValidateDependencies(IReadOnlyList<RfPrjTaskSummary> tasks)
    {
        var issues = new List<InspectionIssue>();
        var prior = new HashSet<string>(StringComparer.Ordinal);
        var all = new HashSet<string>(StringComparer.Ordinal);
        foreach (var task in tasks)
        {
            if (string.IsNullOrWhiteSpace(task.Index) || !all.Add(task.Index))
                issues.Add(new InspectionIssue("TASK_INDEX", $"Taskposition {task.Position} besitzt keinen eindeutigen Index."));
            if (string.IsNullOrWhiteSpace(task.ConditionIndex))
            {
                if (task.ConditionLevel != "Empty")
                    issues.Add(new InspectionIssue("TASK_ROOT_CONDITION", $"Unabhängiger Task {task.Index} verwendet nicht den Bedingungslevel Empty."));
            }
            else if (!prior.Contains(task.ConditionIndex))
                issues.Add(new InspectionIssue("TASK_DEPENDENCY", $"Task {task.Index} verweist nicht auf einen vorherigen Task."));
            if (!string.IsNullOrWhiteSpace(task.Index)) prior.Add(task.Index);
        }
        return issues;
    }

    public static List<InspectionIssue> ValidateIoPaths(IReadOnlyList<RfPrjTaskSummary> tasks, string projectDirectory, bool requireInputFiles = false)
        => ValidateIoPaths(tasks, projectDirectory, requireInputFiles, requireZero: false);

    private static List<InspectionIssue> ValidateIoPaths(IReadOnlyList<RfPrjTaskSummary> tasks, string projectDirectory,
        bool requireInputFiles, bool requireZero)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        var issues = new List<InspectionIssue>();
        var root = Path.GetFullPath(projectDirectory);
        var prefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        foreach (var task in tasks)
        {
            Check(task, "Eingabedatei", task.InputPath, validateInput: requireInputFiles);
            Check(task, "Readback-Ziel", task.OutputPath);
        }
        return issues;

        void Check(RfPrjTaskSummary task, string label, string value, bool validateInput = false)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            try
            {
                var resolved = Path.GetFullPath(Path.IsPathRooted(value) ? value : Path.Combine(root, value));
                if (!resolved.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    issues.Add(new InspectionIssue("TASK_IO_PATH_OUTSIDE",
                        $"Task {task.Index} ({task.Type}) verwendet {label} außerhalb des Projektordners: {resolved}"));
                    return;
                }
                if (!validateInput) return;
                if (!File.Exists(resolved))
                {
                    issues.Add(new InspectionIssue("TASK_INPUT_MISSING", $"Task {task.Index} ({task.Type}) benötigt die fehlende Eingabedatei: {resolved}"));
                    return;
                }
                if (requireZero && !MasteringInitializationService.IsRegularInput(resolved))
                {
                    issues.Add(new InspectionIssue("TASK_INITIALIZATION_INPUT", $"Task {task.Index} benötigt eine lokale, reguläre Initialisierungsdatei."));
                    return;
                }
                try
                {
                    var compact = string.Concat(File.ReadAllText(resolved).Where(character => !char.IsWhiteSpace(character)));
                    var bytes = Convert.FromHexString(compact);
                    if (int.TryParse(task.FileSize, out var expected) && bytes.Length != expected)
                        issues.Add(new InspectionIssue("TASK_INPUT_SIZE", $"Task {task.Index} ({task.Type}) erwartet {expected} Byte, Eingabedatei besitzt aber {bytes.Length} Byte: {resolved}"));
                    else if (requireZero && bytes.Any(value => value != 0))
                        issues.Add(new InspectionIssue("TASK_INITIALIZATION_CONTENT", $"Task {task.Index} benötigt eine vollständige Nullinitialisierung. Projekt erneut bauen."));
                }
                catch (FormatException exception)
                {
                    issues.Add(new InspectionIssue("TASK_INPUT_INVALID", $"Task {task.Index} ({task.Type}) besitzt keine gültige Hex-Eingabedatei: {resolved} ({exception.Message})"));
                }
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                issues.Add(new InspectionIssue("TASK_IO_PATH_INVALID",
                    $"Task {task.Index} ({task.Type}) besitzt einen ungültigen Pfad für {label}: {exception.Message}"));
            }
        }
    }

    private static IEnumerable<string> ExpectedProjects(ProjectDefinition project, bool separate)
    {
        var name = project.Project.Name;
        if (project.Project.Build.Contains("Mastering", StringComparer.OrdinalIgnoreCase)) yield return name + "_Mastering.rfPrj";
        if (project.Project.Build.Contains("Coding", StringComparer.OrdinalIgnoreCase)) yield return name + "_Kodierung.rfPrj";
        yield return name + "_CardPreflight_Transport.rfPrj";
        if (!separate) yield return name + "_CardRecognition_ReadOnly.rfPrj";
        if (!CardOperationMode.IsExtension(project)) yield return name + "_Recovery_Format_TransportPICC.rfPrj";
        else yield return name + "_Erweiterung_Rueckbau.rfPrj";
        if (project.Project.Build.Contains("Coding", StringComparer.OrdinalIgnoreCase))
        {
            yield return name + "_Acceptance_Application_Productive.rfPrj";
            yield return name + "_CardPreflight_Productive.rfPrj";
            if (!CardOperationMode.IsExtension(project)) yield return name + "_Recovery_Format_ProductivePICC_ToTransport.rfPrj";
        }
    }

    private static IEnumerable<string> ProductiveSecrets(ProjectDefinition project)
    {
        if (project.Productive.PiccKey.Value.Length >= 16) yield return project.Productive.PiccKey.Value;
        foreach (var key in project.Productive.ApplicationKeys.Values.SelectMany(keys => keys).Where(key => key.Length >= 16).Distinct(StringComparer.Ordinal))
            yield return key;
    }

    private static bool IsMissingAdditiveRecognitionArtifact(InspectionIssue issue)
        => issue.Code == "FILE_MISSING" &&
           (string.Equals(issue.File, "card-recognition.plan.json", StringComparison.OrdinalIgnoreCase) ||
            issue.File?.EndsWith("_CardRecognition_ReadOnly.rfPrj", StringComparison.OrdinalIgnoreCase) == true);
}

public sealed record TaskMapProject(string Name, string ManifestVersion, IReadOnlyList<RfPrjTaskSummary> Tasks);
public sealed record TaskMapDocument(string SchemaVersion, string GeneratedAt, IReadOnlyList<TaskMapProject> Projects);

public static class TaskMapExporter
{
    public static TaskMapDocument InspectDirectory(string projectDirectory)
    {
        var root = Path.GetFullPath(projectDirectory);
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException($"Projektordner nicht gefunden: {root}");
        var projects = Directory.EnumerateFiles(root, "*.rfPrj", SearchOption.TopDirectoryOnly)
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(path =>
            {
                var project = RfPrjArchive.Load(path);
                return new TaskMapProject(Path.GetFileName(path), project.ManifestVersion, project.Summarize());
            }).ToArray();
        return new TaskMapDocument("1.0", DateTime.Now.ToString("s", System.Globalization.CultureInfo.InvariantCulture), projects);
    }
}
