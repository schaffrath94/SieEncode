using System.Security.Cryptography;
using System.Text.Json;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.Runtime;

public sealed record PayloadPreparationState(
    string SchemaVersion,
    string State,
    DateTimeOffset ChangedAt,
    DateTimeOffset? PreparedAt,
    IReadOnlyList<string> Outputs,
    bool ContainsCardData,
    string Reason);

public sealed record PayloadInvalidationResult(PayloadPreparationState State, int RemovedPayloads, string StatePath);

public sealed class PayloadPreparationStateService
{
    public const string StateFileName = PayloadEngine.PreparationStateFile;

    public PayloadInvalidationResult Invalidate(CodingSessionDefinition definition, string reason)
    {
        ArgumentNullException.ThrowIfNull(definition);
        using var lease = WorkspaceLease.Acquire(definition.ProjectDirectory, "Payload-Sperrzustand");
        return InvalidateUnderHeldLease(definition, reason);
    }

    internal PayloadInvalidationResult InvalidateUnderHeldLease(CodingSessionDefinition definition, string reason)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var outputs = PayloadEngine.CheckedOutputs(definition.Profiles.Applications)
            .Order(StringComparer.OrdinalIgnoreCase).ToArray();
        return Clear(definition.ProjectDirectory, outputs, reason);
    }

    internal PayloadInvalidationResult InvalidateUnderHeldLease(PreparedCodingSession session, string reason) =>
        Clear(session.Definition.ProjectDirectory, session.RequireOwnedOutputs(forCleanup: true), reason);

    private static PayloadInvalidationResult Clear(string projectDirectory, IReadOnlyList<string> outputs, string reason)
    {
        var payloadRoot = PayloadRoot(projectDirectory);
        // Resolve every destination before touching a previous preparation.
        var paths = outputs.Select(output => SafeOutput(payloadRoot, output)).ToArray();
        Directory.CreateDirectory(payloadRoot);
        var existing = paths.Where(IsPresent).ToArray();
        if (existing.Length != 0) MarkPending(payloadRoot, outputs);
        foreach (var path in existing) File.Delete(path);
        if (paths.Any(IsPresent))
            throw new IOException("Die vorbereiteten Nutzdaten konnten nicht vollständig entfernt werden.");
        var state = new PayloadPreparationState("1.0", "NotPrepared", DateTimeOffset.Now, null, outputs, false,
            string.IsNullOrWhiteSpace(reason) ? "Neue Kartendaten wurden noch nicht bewusst bereitgestellt." : reason);
        var statePath = WriteState(payloadRoot, state);
        return new(state, existing.Length, statePath);

        static bool IsPresent(string path)
        {
            try { _ = File.GetAttributes(path); return true; }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { return false; }
        }
    }

    // Publish the blocked state before creating or deleting the first file.
    // On interruption, remaining data must never be advertised as ready or absent.
    private static void MarkPending(string root, IReadOnlyList<string> outputs) =>
        WriteState(root, new("1.0", "NotPrepared", DateTimeOffset.Now, null, outputs, true,
            "Vorbereitung oder Bereinigung unvollständig. Gesperrte Nutzdaten können noch vorhanden sein."));

    internal void MarkPreparingUnderHeldLease(PreparedCodingSession session)
    {
        var outputs = session.RequireOwnedOutputs();
        session.RequirePreparedValues();
        MarkPending(PayloadRoot(session.Definition.ProjectDirectory), outputs);
    }

    internal PayloadPreparationState MarkPreparedUnderHeldLease(PreparedCodingSession session)
    {
        var outputs = session.RequireOwnedOutputs();
        session.RequirePreparedValues();
        var state = new PayloadPreparationState("1.0", "Prepared", DateTimeOffset.Now, session.PreparedAt, outputs, true,
            "Payloads wurden für genau diesen Sitzungsdatensatz vollständig und atomar bereitgestellt.");
        WriteState(PayloadRoot(session.Definition.ProjectDirectory), state);
        return state;
    }

    public PayloadPreparationState RequirePrepared(PreparedCodingSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var expectedOutputs = session.RequireOwnedOutputs();
        session.Owner?.RequireCurrent();
        session.RequirePreparedValues();
        var path = Path.Combine(PayloadRoot(session.Definition.ProjectDirectory), StateFileName);
        if (!File.Exists(path)) throw new InvalidDataException("Payload-Sicherheitsstatus fehlt. RFiDGear wird nicht gestartet; Datensatz neu bereitstellen.");
        PayloadPreparationState state;
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(path));
            var root = json.RootElement;
            var fields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Any(p => !fields.Add(p.Name)))
                throw new InvalidDataException("Payload-Sicherheitsstatus ist nicht eindeutig.");
            state = root.Deserialize<PayloadPreparationState>()
                ?? throw new InvalidDataException("Payload-Sicherheitsstatus ist leer.");
        }
        catch (JsonException exception) { throw new InvalidDataException("Payload-Sicherheitsstatus ist ungültig.", exception); }
        if (state.SchemaVersion != "1.0" || state.State != "Prepared" || state.PreparedAt != session.PreparedAt ||
            !state.ContainsCardData || state.Outputs is null || !state.Outputs.SequenceEqual(expectedOutputs, StringComparer.Ordinal))
            throw new InvalidDataException("Payload-Sicherheitsstatus gehört nicht zur aktiven Sitzung. RFiDGear wird nicht gestartet; Datensatz neu bereitstellen.");
        return state;
    }

    private static string PayloadRoot(string projectDirectory)
    {
        var root = Path.GetFullPath(Path.Combine(projectDirectory, "payloads"));
        _ = SafeOutput(root, StateFileName);
        return root;
    }

    internal static string SafeOutput(string payloadRoot, string output)
    {
        if (Path.IsPathRooted(output)) throw new InvalidDataException("Payloadziel muss relativ sein: " + output);
        var root = payloadRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var path = Path.GetFullPath(Path.Combine(root, output));
        if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Payloadziel verlässt den Payloadordner: " + output);
        if (new FileInfo(path).LinkTarget is not null) throw InvalidLink();
        for (var parent = Directory.GetParent(path); parent is not null; parent = parent.Parent)
        {
            if (parent.LinkTarget is not null) throw InvalidLink();
            if (parent.FullName.Equals(payloadRoot, StringComparison.OrdinalIgnoreCase)) return path;
        }
        throw InvalidLink();

        static InvalidDataException InvalidLink() =>
            new("Das Payloadziel ist über eine Verknüpfung umgeleitet oder liegt außerhalb des Projektordners.");
    }

    private static string WriteState(string payloadRoot, PayloadPreparationState state) =>
        WriteState(payloadRoot, state, Thread.Sleep);

    // Retry only the atomic publication of a blocked marker. A successful
    // preparation must never be granted later by replaying a failed rename.
    internal static string WriteState(string payloadRoot, PayloadPreparationState state, Action<int> wait)
    {
        const int accessDenied = unchecked((int)0x80070005);
        const int sharingViolation = unchecked((int)0x80070020);
        Directory.CreateDirectory(payloadRoot);
        var path = SafeOutput(payloadRoot, StateFileName);
        var previous = ConcurrentFileWriter.Capture(path);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(state, new JsonSerializerOptions { WriteIndented = true });
        var proposed = new FileRevision(true, Convert.ToHexString(SHA256.HashData(bytes)));
        var temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
        var created = false;
        try
        {
            using (var file = File.Open(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                file.Write(bytes);
            }
            for (var attempt = 0; ; attempt++)
            {
                if (ConcurrentFileWriter.Capture(SafeOutput(payloadRoot, StateFileName)) != previous ||
                    ConcurrentFileWriter.Capture(SafeOutput(payloadRoot, Path.GetFileName(temporary))) != proposed)
                    throw new ConcurrentFileChangeException(path);
                try
                {
                    File.Move(temporary, path, overwrite: previous.Exists);
                    created = false;
                    return path;
                }
                catch (Exception ex) when (OperatingSystem.IsWindows() && attempt < 2 &&
                    state is { State: "NotPrepared", PreparedAt: null } &&
                    ex is IOException or UnauthorizedAccessException &&
                    ex.HResult is accessDenied or sharingViolation)
                {
                    wait(attempt == 0 ? 50 : 150);
                }
            }
        }
        finally { if (created) File.Delete(temporary); }
    }
}
