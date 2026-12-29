using System.Text.Json;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;

namespace RFiDGear.Builder.Runtime;

public sealed record CodingSessionField(
    string Id, string Label, string Type, bool Required, string InitialValue, string Hint, int MaxLength);

public sealed record CodingSessionDefinition(
    string ProjectName,
    string ProjectDirectory,
    string CodingProjectPath,
    string VerificationDirectory,
    IReadOnlyList<CodingSessionField> CardFields,
    int PayloadCount,
    ComposedProfiles Profiles,
    IReadOnlyDictionary<string, string> ProjectValues,
    string KeySetIdentity = "");

public sealed record PreparedCodingSession(
    CodingSessionDefinition Definition,
    DateTimeOffset PreparedAt,
    IReadOnlyList<PayloadArtifact> Payloads,
    IReadOnlyList<VerificationExpectation> Expectations,
    IReadOnlyList<RfPrjTaskSummary> TaskMap,
    RFiDGearLogSnapshot LogSnapshot,
    WorkspaceLease WorkspaceLease) : IDisposable
{
    internal SecureOperationalSession? Owner { get; init; }

    // A record copy shares the lifetime of the original preparation. In-memory
    // revocation must also work if Windows has locked the state file itself.
    private sealed record Preparation(CodingSessionDefinition Definition, DateTimeOffset At, WorkspaceLease Lease)
    {
        internal volatile bool Revoked;
    }
    private readonly Preparation origin = new(Definition, PreparedAt, WorkspaceLease);
    private readonly IReadOnlyList<string> preparedOutputs = CaptureOutputs(Definition, Payloads);

    private static IReadOnlyList<string> CaptureOutputs(CodingSessionDefinition definition, IReadOnlyList<PayloadArtifact> payloads)
    {
        var outputs = PayloadEngine.CheckedOutputs(definition.Profiles.Applications);
        if (!outputs.SequenceEqual(payloads.Select(p => p.Output), StringComparer.Ordinal))
            throw new InvalidDataException("Die Ausgabeziele stimmen nicht mit der Vorbereitung überein.");
        return Array.AsReadOnly(outputs.Order(StringComparer.OrdinalIgnoreCase).ToArray());
    }

    // Cleanup must work even after the profile or the underlying data changed.
    // Never redirect it to a new definition, lease or list of filenames.
    internal IReadOnlyList<string> RequireOwnedOutputs(bool forCleanup = false)
    {
        if (!origin.Lease.IsHeld)
            throw new InvalidOperationException("Die exklusive Kodiersitzung ist nicht mehr aktiv.");
        if (!ReferenceEquals(origin.Lease, WorkspaceLease) || !ReferenceEquals(origin.Definition, Definition) ||
            origin.At != PreparedAt || Path.GetFullPath(Definition.ProjectDirectory) != origin.Lease.Directory)
            throw new InvalidDataException("Die Vorbereitung gehört nicht zur aktiven Kodiersitzung.");
        if (forCleanup) origin.Revoked = true;
        else if (origin.Revoked) throw new InvalidDataException("Der vorbereitete Datensatz ist bereits gesperrt.");
        return preparedOutputs;
    }

    // PayloadArtifact and VerificationExpectation expose byte arrays. A change to
    // both the caller's array and the file must not redefine the prepared value.
    private readonly (string Aid, int Id, string Output, int Length, byte[] Hash)[] approved = Payloads
        .Select(p => (p.Aid, p.FileId, p.Output, p.Bytes.Length, System.Security.Cryptography.SHA256.HashData(p.Bytes))).ToArray();
    private readonly (string Path, long Baseline)[] verification = Expectations
        .Select(e => (e.Path, e.BaselineLastWriteTicksUtc)).ToArray();

    internal CodingRunEvaluator.ReadbackState CheckFile(int index, string path) =>
        CodingRunEvaluator.CompareHexFile(path, approved[index].Length, approved[index].Hash);

    internal void RequirePreparedValues()
    {
        if (Payloads.Count != approved.Length || Expectations.Count != approved.Length ||
            verification.Length != approved.Length || approved.Length == 0) throw Changed();
        var destinations = Definition.Profiles.Applications.SelectMany(app =>
            app.Files.Where(file => file.Coding is not null).Select(file =>
                (ProfileValidator.NormalizeAid(app.Id), file.Id, file.Coding!.Output)));
        if (!destinations.SequenceEqual(approved.Select(a => (a.Aid, a.Id, a.Output)))) throw Changed();
        for (var i = 0; i < approved.Length; i++)
        {
            var original = approved[i];
            var payload = Payloads[i];
            var expected = Expectations[i];
            if (payload.Aid != original.Aid || payload.FileId != original.Id || payload.Output != original.Output ||
                expected.Output != original.Output || expected.Path != verification[i].Path ||
                expected.BaselineLastWriteTicksUtc != verification[i].Baseline || payload.Bytes.Length != original.Length ||
                !payload.Bytes.AsSpan().SequenceEqual(expected.ExpectedBytes) ||
                !System.Security.Cryptography.SHA256.HashData(payload.Bytes).AsSpan().SequenceEqual(original.Hash))
                throw Changed();
        }

        static InvalidDataException Changed() =>
            new("Die vorbereiteten Nutzdaten oder Rückleseziele wurden verändert. Bitte den Datensatz erneut vorbereiten.");
    }
    public void Dispose() => origin.Lease.Dispose();
}

public sealed class CodingSessionService
{
    internal const string LastCodingFile = "Letzte_Kodierung.json";
    private readonly RFiDGearLogMonitor logMonitor = new();
    private readonly PayloadPreparationStateService payloadState = new();

    public CodingSessionDefinition Load(string projectDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectDirectory);
        var root = Path.GetFullPath(projectDirectory);
        var schemaPath = Path.Combine(root, "coding.schema.json");
        if (!File.Exists(schemaPath)) throw new FileNotFoundException("coding.schema.json fehlt.", schemaPath);

        using var document = JsonDocument.Parse(File.ReadAllText(schemaPath));
        var schema = document.RootElement;
        var projectName = RequiredString(schema, "projectName");
        var keySetIdentity = OptionalString(schema, "keySetIdentity") ?? "";
        if (keySetIdentity.Length > 0 && (keySetIdentity.Length != 64 || keySetIdentity.Any(character => !Uri.IsHexDigit(character))))
            throw new InvalidDataException("coding.schema.json enthält keine gültige Keyset-ID.");
        var codingProjectPath = SafeChild(root, RequiredString(schema, "codingProject"), "RFiDGear-Kodierprojekt");
        if (!File.Exists(codingProjectPath)) throw new FileNotFoundException("RFiDGear-Kodierprojekt fehlt.", codingProjectPath);
        var verificationDirectory = OptionalString(schema, "finalVerificationDirectory") ?? "verification";
        _ = SafeChild(root, verificationDirectory, "Verification-Ordner");

        var variables = new List<VariableDefinition>();
        var projectValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in RequiredArray(schema, "variables"))
        {
            var variable = new VariableDefinition
            {
                Id = RequiredString(node, "id"), Label = RequiredString(node, "label"),
                Scope = RequiredString(node, "scope"), Type = RequiredString(node, "type"),
                Required = OptionalBoolean(node, "required"), Length = OptionalInt(node, "length"),
                AllowedLengths = OptionalIntArray(node, "allowedLengths"), MinLength = OptionalInt(node, "minLength"),
                MaxLength = OptionalInt(node, "maxLength"), Default = OptionalString(node, "default")
            };
            if (!variables.All(item => !string.Equals(item.Id, variable.Id, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException($"Variable ist mehrfach definiert: {variable.Id}");
            variables.Add(variable);
            if (string.Equals(variable.Scope, "project", StringComparison.OrdinalIgnoreCase))
                projectValues[variable.Id] = OptionalString(node, "value") ?? variable.Default ?? "";
        }

        var applications = new Dictionary<string, ApplicationDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in RequiredArray(schema, "payloads"))
        {
            var aid = ProfileValidator.NormalizeAid(RequiredString(node, "aid"));
            if (!applications.TryGetValue(aid, out var application))
            {
                application = new ApplicationDefinition { Id = aid, Name = OptionalString(node, "appName") ?? aid };
                applications.Add(aid, application);
            }
            var output = RequiredString(node, "output");
            var recipeNode = RequiredProperty(node, "recipe");
            var recipe = JsonSerializer.Deserialize<List<RecipeStep>>(recipeNode.GetRawText(), ProjectJson.Options)
                ?? throw new InvalidDataException($"Kodierrezept ist leer: {output}");
            application.Files.Add(new FileDefinition
            {
                Id = RequiredInt(node, "fileId"), Name = OptionalString(node, "fileName") ?? output,
                Size = RequiredInt(node, "size"), Coding = new CodingDefinition { Output = output, Recipe = recipe }
            });
        }
        if (applications.Count == 0) throw new InvalidDataException("Kodierschema enthält keine Payloads.");

        _ = PayloadEngine.CheckedOutputs(applications.Values);
        var profiles = new ComposedProfiles([], applications.Values.ToArray(), variables);
        var fields = variables.Where(variable => string.Equals(variable.Scope, "card", StringComparison.OrdinalIgnoreCase))
            .Select(variable => new CodingSessionField(variable.Id, variable.Label, variable.Type, variable.Required, variable.Default ?? "", Hint(variable),
                variable.Length ?? variable.AllowedLengths?.DefaultIfEmpty(0).Max() ?? variable.MaxLength ?? 0)).ToArray();
        return new CodingSessionDefinition(projectName, root, codingProjectPath, verificationDirectory, fields,
            applications.Values.Sum(application => application.Files.Count), profiles, projectValues, keySetIdentity);
    }

    // Exercise the same input and payload rules as preparation, without a lease,
    // a log snapshot, pending readbacks, disk writes or a reserved series number.
    public static (int Payloads, int Bytes) Preview(CodingSessionDefinition definition, IReadOnlyDictionary<string, string> cardValues)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(cardValues);
        var (_, payloads) = ValidateAndEncode(definition, cardValues);
        try { return (payloads.Count, payloads.Sum(p => p.Bytes.Length)); }
        finally
        {
            foreach (var payload in payloads) System.Security.Cryptography.CryptographicOperations.ZeroMemory(payload.Bytes);
        }
    }

    // On a failed preview, tell the operator which input can be corrected.
    // Expose only field validation messages, never arbitrary encoder exceptions.
    public static (string Id, string Message)? FindCardInputError(CodingSessionDefinition definition,
        IReadOnlyDictionary<string, string> cardValues)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(cardValues);
        var values = new Dictionary<string, string>(cardValues, StringComparer.OrdinalIgnoreCase);
        foreach (var variable in definition.Profiles.Variables)
        {
            if (!string.Equals(variable.Scope, "card", StringComparison.OrdinalIgnoreCase)) continue;
            try { _ = CheckedValue(variable, values); }
            catch (InvalidDataException ex) { return (variable.Id, ex.Message); }
        }
        return null;
    }

    private static string CheckedValue(VariableDefinition variable, IReadOnlyDictionary<string, string> source)
    {
        source.TryGetValue(variable.Id, out var value);
        value = string.IsNullOrEmpty(value) ? variable.Default ?? "" : value.Trim();
        ValidateValue(variable, value);
        return value;
    }

    private static (Dictionary<string, string> Values, IReadOnlyList<PayloadArtifact> Payloads) ValidateAndEncode(
        CodingSessionDefinition definition, IReadOnlyDictionary<string, string> cardValues)
    {
        var normalizedCardValues = new Dictionary<string, string>(cardValues, StringComparer.OrdinalIgnoreCase);
        foreach (var variable in definition.Profiles.Variables)
        {
            var source = string.Equals(variable.Scope, "project", StringComparison.OrdinalIgnoreCase) ? definition.ProjectValues : normalizedCardValues;
            var value = CheckedValue(variable, source);
            if (string.Equals(variable.Scope, "card", StringComparison.OrdinalIgnoreCase)) normalizedCardValues[variable.Id] = value;
        }
        var payloads = PayloadEngine.BuildAll(definition.Profiles, definition.ProjectValues, normalizedCardValues);
        return (normalizedCardValues, payloads);
    }

    public PreparedCodingSession Prepare(CodingSessionDefinition definition, IReadOnlyDictionary<string, string> cardValues,
        string? logDirectory = null) => PrepareCore(definition, cardValues, logDirectory, null);

    public PreparedCodingSession PrepareInSession(SecureOperationalSession session,
        IReadOnlyDictionary<string, string> cardValues, string? logDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        session.RequireCurrent();
        return PrepareCore(Load(session.ProjectDirectory), cardValues, logDirectory, session);
    }

    private PreparedCodingSession PrepareCore(CodingSessionDefinition definition, IReadOnlyDictionary<string, string> cardValues,
        string? logDirectory, SecureOperationalSession? owner)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(cardValues);
        WorkspaceLease? workspaceLease = null;
        try
        {
            workspaceLease = WorkspaceLease.Acquire(definition.ProjectDirectory, "Kodiersitzung");
            owner?.RequireCurrent();
            payloadState.InvalidateUnderHeldLease(definition, "Neue Sitzung wird vorbereitet; vorherige Payloads sind nicht mehr freigegeben.");
            var (normalizedCardValues, payloads) = ValidateAndEncode(definition, cardValues);
            var document = RfPrjArchive.Load(definition.CodingProjectPath);
            if (owner is not null) ValidatePayloadTasks(definition, payloads, document, owner.Build.Bindings);
            var taskMap = document.Summarize();
            Directory.CreateDirectory(SafeChild(definition.ProjectDirectory, definition.VerificationDirectory, "Verification-Ordner"));
            var expectations = CodingRunEvaluator.CaptureBaseline(definition.ProjectDirectory, definition.VerificationDirectory, payloads);
            var logSnapshot = logMonitor.Snapshot(logDirectory);
            var preparedAt = DateTimeOffset.Now;
            var result = new PreparedCodingSession(definition, preparedAt, payloads, expectations, taskMap, logSnapshot, workspaceLease)
                { Owner = owner };
            payloadState.MarkPreparingUnderHeldLease(result);
            try
            {
                WritePayloads(definition.ProjectDirectory, payloads);
                RequirePayloadFiles(result);
                WriteLastCoding(definition, normalizedCardValues, payloads, preparedAt, owner, workspaceLease);
                WriteExpectedCard(definition, normalizedCardValues, payloads, preparedAt);
                owner?.RequireCurrent();
                payloadState.MarkPreparedUnderHeldLease(result);
            }
            catch (Exception failure)
            {
                try { payloadState.InvalidateUnderHeldLease(result, "Vorbereitung abgebrochen. Datensatz erneut vorbereiten."); }
                catch (Exception cleanup)
                {
                    throw new IOException("Vorbereitung abgebrochen. Gesperrte Nutzdaten konnten nicht vollständig entfernt werden.",
                        new AggregateException(failure, cleanup));
                }
                throw;
            }
            workspaceLease = null;
            return result;
        }
        finally { workspaceLease?.Dispose(); }
    }

    // A prepared original-host session must map each payload to one exact
    // write/immediate-read pair, then to a separate read in the final block.
    internal static void ValidatePayloadTasks(CodingSessionDefinition definition, IReadOnlyList<PayloadArtifact> payloads,
        RfPrjDocument document, IReadOnlyList<OfficialTaskBinding> bindings)
    {
        OfficialTaskBindings.ValidateBound(document, Path.GetFileName(definition.CodingProjectPath), bindings);
        var tasks = document.Tasks;
        var finalStart = tasks.Count - payloads.Count;
        if (payloads.Count == 0 || definition.PayloadCount != payloads.Count || finalStart < 2 * payloads.Count ||
            definition.VerificationDirectory != "verification" ||
            payloads.Select(p => (p.Aid, p.FileId)).Distinct().Count() != payloads.Count) throw Invalid();

        var pairs = 0;
        var pendingRead = false;
        string? prior = null;
        for (int i = 0; i < tasks.Count; ++i)
        {
            var task = tasks[i];
            string Field(string name) => task.Elements(name).Count() == 1 ? TaskXml.Get(task, name) : throw Invalid();
            if (prior is null ? task.Elements("SelectedExecuteConditionTaskIndex").Any() ||
                    Field("SelectedExecuteConditionErrorLevel") != "Empty"
                : Field("SelectedExecuteConditionTaskIndex") != prior ||
                    Field("SelectedExecuteConditionErrorLevel") != "NoError") throw Invalid();
            prior = Field("CurrentTaskIndex");
            var type = Field("SelectedTaskType");
            bool final = i >= finalStart;
            if (final && (pendingRead || pairs != payloads.Count)) throw Invalid();
            if (!final && !pendingRead && type is not ("ReadData" or "WriteData")) continue;

            bool write = !final && !pendingRead;
            if (type != (write ? "WriteData" : "ReadData") || !final && pairs >= payloads.Count) throw Invalid();
            var payload = payloads[final ? i - finalStart : pairs];
            var directory = write ? "payloads" : final ? "verification" : "readback";
            var root = Path.Combine(definition.ProjectDirectory, directory);
            var expectedPath = Path.Combine(root, payload.Output);
            if (Field("AppNumberCurrent") != "0x" + payload.Aid ||
                Field("FileNumberCurrent") != payload.FileId.ToString(System.Globalization.CultureInfo.InvariantCulture) ||
                Field("FileSizeCurrent") != payload.Bytes.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) ||
                Field(write ? "RefreshDesfireDataFromFileBeforeWrite" : "OverwriteReadDataFileOnRead") != "true" ||
                Field(write ? "DesfireDataFilePath" : "DesfireReadDataFilePath") != expectedPath) throw Invalid();
            if (pendingRead) ++pairs;
            pendingRead = write;
        }

        static InvalidDataException Invalid() =>
            new("Kodierprojekt, Schreibdaten und Rückleseziele passen nicht eindeutig zusammen. Bitte das Projekt erneut erstellen.");
    }

    public PayloadInvalidationResult InvalidatePreparedPayloads(PreparedCodingSession session, string reason)
    {
        ArgumentNullException.ThrowIfNull(session);
        return payloadState.InvalidateUnderHeldLease(session, reason);
    }

    public CodingRunEvaluation Evaluate(PreparedCodingSession session, string? logDelta = null, IEnumerable<string>? knownSecrets = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        EnsurePreparedPayloads(session);
        logDelta ??= logMonitor.ReadDelta(session.LogSnapshot).Text;
        return CodingRunEvaluator.Evaluate(session.Expectations, logDelta, session.TaskMap, knownSecrets);
    }

    public void EnsurePreparedPayloads(PreparedCodingSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        payloadState.RequirePrepared(session);
        RequirePayloadFiles(session);
    }

    private static void RequirePayloadFiles(PreparedCodingSession session)
    {
        var root = Path.Combine(session.Definition.ProjectDirectory, "payloads");
        for (var i = 0; i < session.Payloads.Count; i++)
        {
            var payload = session.Payloads[i];
            var path = PayloadPreparationStateService.SafeOutput(root, payload.Output);
            if (!File.Exists(path)) throw new InvalidDataException($"Vorbereitete Payloaddatei fehlt: {payload.Output}");
            var state = session.CheckFile(i, path);
            if (state == CodingRunEvaluator.ReadbackState.Unconfirmed)
                throw new InvalidDataException($"Vorbereitete Payloaddatei ist nicht mehr gültig: {payload.Output}");
            if (state == CodingRunEvaluator.ReadbackState.Different)
                throw new InvalidDataException($"Vorbereitete Payloaddatei wurde nach Sitzungsstart verändert: {payload.Output}. RFiDGear wird nicht gestartet; Datensatz bitte als fehlgeschlagen abschließen und neu vorbereiten.");
        }
    }

    private static void WritePayloads(string projectDirectory, IReadOnlyList<PayloadArtifact> payloads)
    {
        var payloadRoot = Path.GetFullPath(Path.Combine(projectDirectory, "payloads"));
        Directory.CreateDirectory(payloadRoot);
        var targets = payloads.Select(payload => (Payload: payload, Path: PayloadPreparationStateService.SafeOutput(payloadRoot, payload.Output))).ToArray();
        foreach (var target in targets)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target.Path)!);
            var temporary = target.Path + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(temporary, PayloadEngine.ToHexFileText(target.Payload.Bytes));
                File.Move(temporary, target.Path, true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }

    private static void WriteLastCoding(
        CodingSessionDefinition definition,
        IReadOnlyDictionary<string, string> cardValues,
        IReadOnlyList<PayloadArtifact> payloads,
        DateTimeOffset preparedAt, SecureOperationalSession? owner, WorkspaceLease lease)
    {
        var values = new Dictionary<string, string>(definition.ProjectValues, StringComparer.OrdinalIgnoreCase);
        foreach (var pair in cardValues) values[pair.Key] = pair.Value;
        var document = new
        {
            timestamp = preparedAt.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
            project = definition.ProjectName,
            profiles = Array.Empty<string>(),
            values,
            payloadOnly = true,
            codingProject = Path.GetFileName(definition.CodingProjectPath),
            payloads = payloads.Select(payload => new
            {
                aid = payload.Aid,
                fileId = payload.FileId,
                output = payload.Output,
                size = payload.Bytes.Length,
                expectedHex = Convert.ToHexString(payload.Bytes),
                payloadPath = Path.Combine(definition.ProjectDirectory, "payloads", payload.Output),
                readbackPath = Path.Combine(definition.ProjectDirectory, "readback", payload.Output),
                verificationPath = Path.Combine(definition.ProjectDirectory, definition.VerificationDirectory, payload.Output)
            }).ToArray()
        };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(document,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true });
        try
        {
            if (owner is not null)
            {
                owner.SavePreparedRecord(lease, bytes);
                return;
            }
            var path = Path.Combine(definition.ProjectDirectory, LastCodingFile);
            var temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllBytes(temporary, bytes);
                File.Move(temporary, path, true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes); }
    }

    private static void WriteExpectedCard(CodingSessionDefinition definition, IReadOnlyDictionary<string, string> cardValues,
        IReadOnlyList<PayloadArtifact> payloads, DateTimeOffset preparedAt)
    {
        var values = new Dictionary<string, string>(definition.ProjectValues, StringComparer.OrdinalIgnoreCase);
        foreach (var pair in cardValues) values[pair.Key] = pair.Value;
        var document = new
        {
            schemaVersion = "1.0",
            projectName = definition.ProjectName,
            preparedAt = preparedAt.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
            source = "Kodierstation",
            containsKeys = false,
            containsCardData = true,
            values,
            payloads = payloads.Select(payload => new
            {
                output = payload.Output.Replace('\\', '/'),
                length = payload.Bytes.Length,
                sha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(payload.Bytes))
            }).ToArray()
        };
        var path = Path.Combine(definition.ProjectDirectory, "card_preflight", "expected-card.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(document, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true }), new System.Text.UTF8Encoding(false));
            File.Move(temporary, path, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static void ValidateValue(VariableDefinition variable, string value)
    {
        if (value.Length == 0)
        {
            if (variable.Required) throw new InvalidDataException($"{variable.Label} ist erforderlich.");
            return;
        }
        if (string.Equals(variable.Type, "digits", StringComparison.OrdinalIgnoreCase) && value.Any(character => character is < '0' or > '9'))
            throw new InvalidDataException($"{variable.Label} darf nur Ziffern enthalten.");
        if (string.Equals(variable.Type, "hex", StringComparison.OrdinalIgnoreCase) && (value.Length % 2 != 0 || value.Any(character => !Uri.IsHexDigit(character))))
            throw new InvalidDataException($"{variable.Label} muss aus vollständigen HEX-Bytes bestehen (z. B. A0FF01).");
        if (variable.Length is int exact && value.Length != exact) throw new InvalidDataException($"{variable.Label} muss genau {exact} Stellen haben.");
        if (variable.AllowedLengths is { Count: > 0 } allowed && !allowed.Contains(value.Length))
            throw new InvalidDataException($"{variable.Label} muss {string.Join(" oder ", allowed)} Stellen haben.");
        if (variable.MinLength is int minimum && value.Length < minimum) throw new InvalidDataException($"{variable.Label} muss mindestens {minimum} Stellen haben.");
        if (variable.MaxLength is int maximum && value.Length > maximum) throw new InvalidDataException($"{variable.Label} darf höchstens {maximum} Stellen haben.");
    }

    private static string Hint(VariableDefinition variable)
    {
        var format = variable.Type switch { "hex" => "HEX · ", "text" => "Text · ", _ => "Ziffern · " };
        if (variable.Length is int exact) return $"{format}{exact} Zeichen";
        if (variable.AllowedLengths is { Count: > 0 } allowed) return format + string.Join(" / ", allowed) + " Zeichen";
        if (variable.MinLength is int minimum && variable.MaxLength is int maximum) return $"{format}{minimum} bis {maximum} Zeichen";
        if (variable.MinLength is int min) return $"{format}mindestens {min} Zeichen";
        if (variable.MaxLength is int max) return $"{format}höchstens {max} Zeichen";
        return variable.Required ? "Pflichtfeld" : "Optional";
    }

    private static string SafeChild(string root, string relative, string label)
    {
        if (Path.IsPathRooted(relative)) throw new InvalidDataException($"{label} muss relativ zum Projektordner sein: {relative}");
        var normalizedRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var path = Path.GetFullPath(Path.Combine(normalizedRoot, relative));
        if (!path.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException($"{label} verlässt den Projektordner: {relative}");
        return path;
    }

    private static JsonElement RequiredProperty(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) ? value : throw new InvalidDataException($"JSON-Feld fehlt: {name}");
    private static IEnumerable<JsonElement> RequiredArray(JsonElement element, string name)
    {
        var value = RequiredProperty(element, name);
        if (value.ValueKind != JsonValueKind.Array) throw new InvalidDataException($"JSON-Feld ist kein Array: {name}");
        return value.EnumerateArray();
    }
    private static string RequiredString(JsonElement element, string name)
        => OptionalString(element, name) is { Length: > 0 } value ? value : throw new InvalidDataException($"JSON-Textfeld fehlt: {name}");
    private static string? OptionalString(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static int RequiredInt(JsonElement element, string name)
        => OptionalInt(element, name) ?? throw new InvalidDataException($"JSON-Zahlenfeld fehlt: {name}");
    private static int? OptionalInt(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) ? number : null;
    private static bool OptionalBoolean(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False && value.GetBoolean();
    private static List<int>? OptionalIntArray(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().Select(item => item.GetInt32()).ToList() : null;
}
