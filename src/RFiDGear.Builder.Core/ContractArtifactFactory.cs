using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace RFiDGear.Builder.Core;

public sealed record ContractArtifactContext(
    ProjectDefinition Project,
    ComposedProfiles Profiles,
    string SourceConfigPath,
    string BuilderVersion,
    DateTime GeneratedAt);

public static class ContractArtifactFactory
{
    private static readonly JsonSerializerOptions ProfileJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static IReadOnlyDictionary<string, JsonNode> Build(ContractArtifactContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var coding = context.Project.Project.Build.Contains("Coding", StringComparer.OrdinalIgnoreCase);
        var artifacts = new Dictionary<string, JsonNode>(StringComparer.OrdinalIgnoreCase)
        {
            ["recovery.plan.json"] = BuildRecoveryPlan(context, coding),
            ["card-preflight.plan.json"] = BuildCardPreflightPlan(context, coding),
            ["card-recognition.plan.json"] = BuildCardRecognitionPlan(context),
            ["project.definition.json"] = BuildProjectDefinition(context),
            ["builder.manifest.json"] = BuildManifest(context, coding),
            ["acceptance.plan.json"] = BuildAcceptancePlan(context, coding),
            ["rfidgear.host-contract.json"] = BuildHostContract(context.Project, Timestamp(context))
        };
        if (coding) artifacts["coding.schema.json"] = BuildCodingSchema(context);
        return artifacts;
    }

    public static void SaveAll(string outputDirectory, IReadOnlyDictionary<string, JsonNode> artifacts)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        ArgumentNullException.ThrowIfNull(artifacts);
        var root = Path.GetFullPath(outputDirectory);
        Directory.CreateDirectory(root);
        foreach (var (name, document) in artifacts)
        {
            if (Path.GetFileName(name) != name) throw new InvalidDataException($"Ungültiger Artefaktname: {name}");
            AtomicJson.Write(Path.Combine(root, name), document);
        }
    }

    private static JsonObject BuildRecoveryPlan(ContractArtifactContext context, bool coding)
    {
        var extension = CardOperationMode.IsExtension(context.Project);
        var plan = new JsonObject
        {
        ["schemaVersion"] = "1.0",
        ["projectName"] = context.Project.Project.Name,
        ["generatedAt"] = Timestamp(context),
        ["destructive"] = !extension,
        ["transportProject"] = extension ? null : context.Project.Project.Name + "_Recovery_Format_TransportPICC.rfPrj",
        ["productiveProject"] = !extension && coding ? context.Project.Project.Name + "_Recovery_Format_ProductivePICC_ToTransport.rfPrj" : null,
        ["productiveResetsPiccToTransport"] = !extension && coding,
        ["resultAfterTransport"] = extension ? null : "Applications/Files gelöscht; PICC-MasterKey bleibt Transport.",
        ["resultAfterProductive"] = !extension && coding ? "Applications/Files gelöscht; PICC-MasterKey wird anschließend auf Transport zurückgesetzt." : null,
        ["warning"] = extension
            ? "Formatieren ist gesperrt. Der gezielte Rückbau löscht ausschließlich die neuen Ziel-AIDs des Zusatzprofils."
            : "Recovery ist destruktiv und darf nur bewusst nach einem fehlgeschlagenen/zu verwerfenden Kartenlauf verwendet werden."
        };
        if (extension) plan["extensionRollbackProject"] = context.Project.Project.Name + "_Erweiterung_Rueckbau.rfPrj";
        return plan;
    }

    private static JsonObject BuildCardRecognitionPlan(ContractArtifactContext context)
    {
        var aids = CardOperationMode.IsExtension(context.Project)
            ? CardOperationMode.SelectApplications(context.Profiles, context.Project)
                .Select(application => ProfileValidator.NormalizeAid(application.Id)).ToArray()
            : null;
        return BuildReaderPlan(context.Project.Project.Name, Timestamp(context), aids);
    }

    internal static JsonObject BuildReaderPlan(string projectName, string generatedAt, string[]? extensionAids)
    {
        var plan = new JsonObject
        {
            ["schemaVersion"] = "2.0",
            ["projectName"] = projectName,
            ["generatedAt"] = generatedAt,
            ["readOnly"] = true,
            ["readerMethod"] = "scanReader",
            ["inventory"] = "unavailable",
            ["piccCredentialProbes"] = new JsonArray(),
            ["classificationRule"] = "A reader observation does not classify the card contents or authorize an operation."
        };
        if (extensionAids is not null)
        {
            plan["cardMode"] = CardOperationMode.ExtendExisting;
            plan["extensionTargetAids"] = new JsonArray(extensionAids.Select(value => JsonValue.Create(value)).ToArray());
        }
        return plan;
    }

    private static JsonObject BuildCardPreflightPlan(ContractArtifactContext context, bool coding)
    {
        var files = new JsonArray();
        foreach (var application in CardOperationMode.SelectApplications(context.Profiles, context.Project))
        {
            var aid = ProfileValidator.NormalizeAid(application.Id);
            foreach (var file in application.Files)
            {
                files.Add(new JsonObject
                {
                    ["aid"] = aid,
                    ["applicationName"] = application.Name,
                    ["fileId"] = file.Id,
                    ["name"] = file.Name,
                    ["type"] = file.Type,
                    ["size"] = file.Size,
                    ["communication"] = file.Communication,
                    ["accessText"] = AccessText(file.Access),
                    ["readKeyNo"] = file.Access.Read,
                    ["codingPayload"] = file.Coding is null ? null : Path.Combine("payloads", file.Coding.Output),
                    ["transportOutput"] = Path.Combine("card_preflight", "transport", $"{aid}_File{file.Id:D2}.hex"),
                    ["productiveOutput"] = Path.Combine("card_preflight", "productive", $"{aid}_File{file.Id:D2}.hex")
                });
            }
        }
        return new JsonObject
        {
            ["schemaVersion"] = "1.0",
            ["projectName"] = context.Project.Project.Name,
            ["generatedAt"] = Timestamp(context),
            ["readOnly"] = true,
            ["transportProject"] = context.Project.Project.Name + "_CardPreflight_Transport.rfPrj",
            ["productiveProject"] = coding ? context.Project.Project.Name + "_CardPreflight_Productive.rfPrj" : null,
            ["transportDirectory"] = Path.Combine("card_preflight", "transport"),
            ["productiveDirectory"] = Path.Combine("card_preflight", "productive"),
            ["productiveProbeAvailable"] = coding,
            ["credentialSetsEquivalent"] = coding && CredentialSetsEquivalent(context),
            ["files"] = files,
            ["limitations"] = new JsonArray(
                "Phase 1 prüft erwartete Files ausschließlich über ReadData.",
                "Keine sichere UID-/vollständige AID-/FileSettings-Inventur.",
                "Kein lesbares File bedeutet nicht automatisch, dass der Transponder leer ist.")
        };
    }

    private static JsonObject BuildProjectDefinition(ContractArtifactContext context)
    {
        var applications = new JsonArray();
        foreach (var application in context.Profiles.Applications)
            applications.Add(JsonSerializer.SerializeToNode(application, ProfileJsonOptions));
        return new JsonObject
        {
            ["project"] = new JsonObject { ["name"] = context.Project.Project.Name, ["generatedAt"] = Timestamp(context) },
            ["profiles"] = ProfileSummary(context),
            ["applications"] = applications
        };
    }

    private static JsonObject BuildManifest(ContractArtifactContext context, bool coding)
    {
        var usesChangeFileSettings = CardOperationMode.SelectApplications(context.Profiles, context.Project).SelectMany(application => application.Files).Any(file => file.CreationSettings is not null);
        var features = new JsonObject
        {
            ["changeFileSettings"] = usesChangeFileSettings,
            ["finalVerification"] = coding,
            ["payloadOnly"] = coding,
            ["acceptancePlan"] = true,
            ["cardPreflightReadOnly"] = true,
            ["cardRecognitionReadOnly"] = true,
            ["masteringFullInitialization"] = !CardOperationMode.IsExtension(context.Project),
            ["recoveryFormat"] = !CardOperationMode.IsExtension(context.Project)
        };
        if (CardOperationMode.IsExtension(context.Project)) features["extensionExistingCard"] = true;
        return new JsonObject
        {
            ["schemaVersion"] = "2.0",
            ["builderVersion"] = context.BuilderVersion,
            ["projectName"] = context.Project.Project.Name,
            ["generatedAt"] = Timestamp(context),
            ["sourceConfigPath"] = Path.GetFullPath(context.SourceConfigPath),
            ["configSha256"] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(context.SourceConfigPath))),
            ["buildModes"] = new JsonArray(context.Project.Project.Build.Select(value => JsonValue.Create(value)).ToArray()),
            ["rfPrjManifestVersion"] = "2.0.6",
            ["hostContract"] = OfficialHostContract.Id,
            ["bundledRuntime"] = false,
            ["features"] = features,
            ["profiles"] = ProfileSummary(context)
        };
    }

    internal static JsonObject BuildAcceptancePlan(ContractArtifactContext context, bool coding)
    {
        var applications = new JsonArray();
        foreach (var application in CardOperationMode.SelectApplications(context.Profiles, context.Project))
        {
            var files = new JsonArray();
            foreach (var file in application.Files)
            {
                files.Add(new JsonObject
                {
                    ["id"] = file.Id, ["name"] = file.Name, ["type"] = file.Type, ["size"] = file.Size,
                    ["communication"] = file.Communication,
                    ["access"] = AccessNode(file.Access), ["accessText"] = AccessText(file.Access),
                    ["codingOutput"] = file.Coding?.Output
                });
            }
            applications.Add(new JsonObject
            {
                ["aid"] = ProfileValidator.NormalizeAid(application.Id), ["name"] = application.Name,
                ["keyType"] = application.KeyType, ["keyCount"] = application.KeyCount,
                ["keySettings"] = application.ProductiveKeySettings, ["changeKeyMode"] = application.ChangeKeyMode,
                ["files"] = files
            });
        }
        return new JsonObject
        {
            ["schemaVersion"] = "1.0", ["projectName"] = context.Project.Project.Name, ["generatedAt"] = Timestamp(context),
            ["profiles"] = ProfileSummary(context), ["applications"] = applications,
            ["verificationDirectory"] = coding ? "verification" : null,
            ["applicationAcceptanceProject"] = coding ? context.Project.Project.Name + "_Acceptance_Application_Productive.rfPrj" : null,
            ["applicationAcceptanceEvidence"] = null,
            ["fileSettingsCheckMode"] = coding ? "CheckFileSettings / AllSelected / Equal" : null,
            ["cardVerified"] = false,
            ["note"] = "Schlüsselwerte sind absichtlich nicht Bestandteil dieses Prüfplans."
        };
    }

    // Describes what the Studio build prepared. A file in a project folder cannot
    // grant permission, select a process or enable a card command.
    internal static JsonObject BuildHostContract(ProjectDefinition project, string generatedAt)
    {
        var name = project.Project.Name;
        var coding = project.Project.Build.Contains("Coding", StringComparer.OrdinalIgnoreCase);
        var extension = CardOperationMode.IsExtension(project);
        var projects = new JsonArray();
        void Add(string kind, string suffix) =>
            projects.Add(new JsonObject { ["kind"] = kind, ["project"] = name + suffix + ".rfPrj" });
        if (project.Project.Build.Contains("Mastering", StringComparer.OrdinalIgnoreCase))
            Add("mastering", "_Mastering");
        Add("card-preflight-transport", "_CardPreflight_Transport");
        if (extension) Add("extension-rollback", "_Erweiterung_Rueckbau");
        else Add("recovery-transport", "_Recovery_Format_TransportPICC");
        if (coding)
        {
            Add("card-preflight-productive", "_CardPreflight_Productive");
            Add("application-acceptance-productive", "_Acceptance_Application_Productive");
            Add("coding", "_Kodierung");
            if (!extension) Add("recovery-productive", "_Recovery_Format_ProductivePICC_ToTransport");
        }
        return new JsonObject
        {
            ["schemaVersion"] = "2.0",
            ["contractId"] = OfficialHostContract.Id,
            ["projectName"] = name,
            ["generatedAt"] = generatedAt,
            ["transport"] = "RFiDGear.ExternalControl",
            ["readerMethod"] = "scanReader",
            ["keyProvider"] = "bridge-client",
            ["preparedProjects"] = projects,
            ["executionApproved"] = false,
            ["inventoryComplete"] = false,
            ["resultSemantics"] = new JsonObject
            {
                ["terminalEngineResultImmutable"] = true,
                ["independentReadbackRequired"] = true,
                ["unconfirmedIsSuccess"] = false
            },
            ["safety"] = new JsonObject
            {
                ["requireCardApproval"] = true,
                ["requireProjectRevision"] = true,
                ["requireKeyContext"] = true,
                ["retryUnknownRun"] = false
            },
            ["privacy"] = new JsonObject
            {
                ["requestContainsKeys"] = false,
                ["rfPrjMayContainKeys"] = false
            }
        };
    }

    private static JsonObject BuildCodingSchema(ContractArtifactContext context)
    {
        var variables = new JsonArray();
        foreach (var variable in CardOperationMode.SelectVariables(context.Profiles, context.Project))
        {
            var node = new JsonObject
            {
                ["id"] = variable.Id, ["label"] = variable.Label, ["scope"] = variable.Scope,
                ["type"] = variable.Type, ["required"] = variable.Required
            };
            AddIf(node, "length", variable.Length); AddIf(node, "allowedLengths", variable.AllowedLengths);
            AddIf(node, "minLength", variable.MinLength); AddIf(node, "maxLength", variable.MaxLength); AddIf(node, "default", variable.Default);
            if (variable.Scope == "project") node["value"] = context.Project.Values.GetValueOrDefault(variable.Id, "");
            variables.Add(node);
        }
        var payloads = new JsonArray();
        foreach (var application in CardOperationMode.SelectApplications(context.Profiles, context.Project))
        foreach (var file in application.Files.Where(file => file.Coding is not null))
        {
            payloads.Add(new JsonObject
            {
                ["aid"] = ProfileValidator.NormalizeAid(application.Id), ["appName"] = application.Name,
                ["fileId"] = file.Id, ["fileName"] = file.Name, ["size"] = file.Size,
                ["output"] = file.Coding!.Output,
                ["recipe"] = JsonSerializer.SerializeToNode(file.Coding.Recipe, ProfileJsonOptions)
            });
        }
        return new JsonObject
        {
            ["schemaVersion"] = "1.2", ["projectName"] = context.Project.Project.Name,
            ["keySetIdentity"] = KeySetIdentityService.Compute(ProjectKeyVault.FromProject(context.Project)),
            ["codingProject"] = context.Project.Project.Name + "_Kodierung.rfPrj", ["profiles"] = ProfileSummary(context),
            ["variables"] = variables, ["payloads"] = payloads, ["finalVerificationDirectory"] = "verification"
        };
    }

    private static JsonArray ProfileSummary(ContractArtifactContext context)
    {
        var result = new JsonArray();
        foreach (var profile in context.Profiles.Profiles)
            result.Add(new JsonObject { ["id"] = profile.Profile.Id, ["code"] = profile.Profile.Code, ["version"] = profile.Profile.Version, ["kind"] = profile.Profile.Kind });
        return result;
    }

    private static bool CredentialSetsEquivalent(ContractArtifactContext context)
    {
        foreach (var application in CardOperationMode.SelectApplications(context.Profiles, context.Project))
        {
            var aid = ProfileValidator.NormalizeAid(application.Id);
            if (!context.Project.Productive.ApplicationKeys.TryGetValue(aid, out var productive)) return false;
            if (!context.Project.Transport.ApplicationKeys.TryGetValue(application.KeyType, out var transport)) return false;
            foreach (var file in application.Files)
                if (file.Access.Read >= productive.Count || !string.Equals(productive[file.Access.Read], transport, StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }

    private static JsonObject AccessNode(AccessDefinition access) => new()
    {
        ["read"] = access.Read, ["write"] = access.Write, ["readWrite"] = access.ReadWrite, ["change"] = access.Change
    };

    private static string AccessText(AccessDefinition access) => $"R{access.Read}/W{access.Write}/RW{access.ReadWrite}/C{access.Change}";
    private static string Timestamp(ContractArtifactContext context) => context.GeneratedAt.ToString("s", System.Globalization.CultureInfo.InvariantCulture);
    private static void AddIf<T>(JsonObject target, string name, T? value) where T : struct { if (value.HasValue) target[name] = JsonValue.Create(value.Value); }
    private static void AddIf(JsonObject target, string name, string? value) { if (value is not null) target[name] = value; }
    private static void AddIf(JsonObject target, string name, List<int>? value) { if (value is not null) target[name] = new JsonArray(value.Select(item => JsonValue.Create(item)).ToArray()); }
}

internal static class AtomicJson
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static void Write(string path, JsonNode document)
    {
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        var temporary = fullPath + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            using var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            JsonSerializer.Serialize(stream, document, Options);
            stream.Flush(true);
            stream.Close();
            File.Move(temporary, fullPath, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
