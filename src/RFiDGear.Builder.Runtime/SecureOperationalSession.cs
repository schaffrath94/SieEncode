using System.Text.Json;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;

namespace RFiDGear.Builder.Runtime;

public sealed class SecureOperationalSession : IDisposable
{
    private readonly string sessionsRoot;
    private readonly FileStream activeLock;
    private readonly Dictionary<string, FileRevision> revisions = new(StringComparer.OrdinalIgnoreCase);
    private readonly string source;
    private readonly FileRevision sourceRevision;
    private bool disposed;
    private bool stale;

    internal SecureOperationalSession(string sessionsRoot, string sessionDirectory, ProjectBuildResult build,
        FileStream activeLock, string source, FileRevision sourceRevision)
    {
        this.sessionsRoot = Path.GetFullPath(sessionsRoot);
        SessionDirectory = Path.GetFullPath(sessionDirectory);
        Build = build;
        this.activeLock = activeLock;
        this.source = source;
        this.sourceRevision = sourceRevision;
        foreach (var file in build.Preflight.Files)
        {
            if (Path.GetFileName(file.Name) != file.Name || !file.Exists) throw new InvalidDataException();
            var path = Path.Combine(ProjectDirectory, file.Name);
            var revision = ConcurrentFileWriter.Capture(path);
            if (!revision.Exists || !revisions.TryAdd(file.Name, revision)) throw new InvalidDataException();
        }
        if (!IsCurrent()) throw new InvalidDataException("Der Projektstand hat sich beim Erstellen der Sitzung geändert.");
    }

    public string SessionDirectory { get; }
    public string ProjectDirectory => Build.ProjectDirectory;
    public ProjectBuildResult Build { get; }

    // Never re-run an edited project or infer a fresh authorization from the
    // stored report. A change requires reopening the station and its vault.
    public ProjectPreflightReport CheckCurrent()
    {
        lock (revisions)
        {
            if (!stale && IsCurrent()) return Build.Preflight;
            stale = true;
            return new ProjectPreflightReport
            {
                ProjectName = Build.Preflight.ProjectName,
                GeneratedAt = DateTime.Now.ToString("s", System.Globalization.CultureInfo.InvariantCulture),
                Scope = ProjectPreflightScope.Operational,
                Issues = { new InspectionIssue("SESSION_CHANGED",
                    "Projekt oder temporäre Sitzungsdateien wurden geändert oder sind nicht lesbar. Projekt erneut in die Station laden.") }
            };
        }
    }

    internal void RequireCurrent()
    {
        if (CheckCurrent().Status != "OK")
            throw new InvalidDataException("Der geprüfte Projektstand hat sich geändert. Sitzung erneut öffnen.");
    }

    // Only the in-process preparation under its workspace lease may update this
    // generated record. Never adopt the hash of an arbitrary file found afterwards.
    internal void SavePreparedRecord(WorkspaceLease lease, byte[] bytes)
    {
        lock (revisions)
        {
            if (!lease.IsHeld || !string.Equals(lease.Directory, Path.GetFullPath(ProjectDirectory), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Die exklusive Kodiersitzung gehört nicht zu diesem Projekt.");
            RequireCurrent();
            const string name = CodingSessionService.LastCodingFile;
            var expected = revisions.GetValueOrDefault(name, FileRevision.Missing);
            var proposed = new FileRevision(true, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
            try
            {
                var written = ConcurrentFileWriter.Write(Path.Combine(ProjectDirectory, name), expected,
                    temporary => File.WriteAllBytes(temporary, bytes));
                if (written != proposed) throw new InvalidDataException("Der gespeicherte Kodierstand stimmt nicht überein.");
                revisions[name] = proposed;
                RequireCurrent();
            }
            catch
            {
                stale = true;
                throw;
            }
        }
    }

    private bool IsCurrent()
    {
        try
        {
            if (disposed || revisions.Count == 0 || !sourceRevision.Exists ||
                ConcurrentFileWriter.Capture(source) != sourceRevision ||
                !SecureOperationalSessionService.IsSessionDirectory(sessionsRoot, SessionDirectory) ||
                !string.Equals(Path.GetDirectoryName(Path.GetFullPath(ProjectDirectory)), SessionDirectory, StringComparison.OrdinalIgnoreCase) ||
                File.GetAttributes(ProjectDirectory).HasFlag(FileAttributes.ReparsePoint) || !Build.HasCurrentInitialization()) return false;
            var count = 0;
            foreach (var file in Directory.EnumerateFiles(ProjectDirectory))
            {
                var ext = Path.GetExtension(file);
                if (!ext.Equals(".json", StringComparison.OrdinalIgnoreCase) &&
                    !ext.Equals(".rfPrj", StringComparison.OrdinalIgnoreCase)) continue;
                if (!revisions.TryGetValue(Path.GetFileName(file), out var revision) ||
                    File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint) ||
                    ConcurrentFileWriter.Capture(file) != revision) return false;
                count++;
            }
            return count == revisions.Count;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    public void Dispose()
    {
        lock (revisions)
        {
            if (disposed) return;
            disposed = true;
            activeLock.Dispose();
        }
        try { SecureOperationalSessionService.RemoveSession(sessionsRoot, SessionDirectory); }
        catch (DirectoryNotFoundException) { }
    }
}

public sealed class SecureOperationalSessionService
{
    public static string DefaultSessionsRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SieEncode", "Sessions");

    public SecureOperationalSession Materialize(
        ProjectDefinition hydratedProject,
        ProfileLibrary library,
        TaskShellLibrary shells,
        string sourceConfigPath,
        string builderVersion,
        string? sessionsRoot = null)
    {
        ArgumentNullException.ThrowIfNull(hydratedProject);
        var root = Path.GetFullPath(sessionsRoot ?? DefaultSessionsRoot);
        Directory.CreateDirectory(root);
        RemoveAbandonedSessions(root);
        var safeName = string.Concat(hydratedProject.Project.Name.Select(character =>
            Path.GetInvalidFileNameChars().Contains(character) ? '_' : character)).Trim();
        if (string.IsNullOrWhiteSpace(safeName)) safeName = "Projekt";
        var sessionDirectory = Path.Combine(root, $"{safeName}-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}");
        var source = Path.GetFullPath(sourceConfigPath);
        var sourceRevision = ConcurrentFileWriter.Capture(source);
        if (!sourceRevision.Exists || Directory.Exists(sessionDirectory))
            throw new InvalidDataException("Keine eindeutige Projektsitzung möglich.");
        Directory.CreateDirectory(sessionDirectory);
        FileStream? activeLock = null;
        try
        {
            // Acquire ownership before creating the cleanup marker or building any files.
            activeLock = new FileStream(Path.Combine(sessionDirectory, ".active.lock"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            File.WriteAllText(Path.Combine(sessionDirectory, ".sieencode-session"),
                $"temporary=true{Environment.NewLine}createdUtc={DateTimeOffset.UtcNow:O}{Environment.NewLine}",
                new System.Text.UTF8Encoding(false));
            var runtimeProject = JsonSerializer.Deserialize<ProjectDefinition>(
                JsonSerializer.Serialize(hydratedProject, ProjectJson.Options), ProjectJson.Options)
                ?? throw new InvalidDataException("Projekt konnte für die sichere Sitzung nicht kopiert werden.");
            runtimeProject.TransientKeyLibraryResolution = hydratedProject.TransientKeyLibraryResolution;
            runtimeProject.Project.OutputDirectory = sessionDirectory;
            var build = new ProjectBuildService().Build(runtimeProject, library, shells, sourceConfigPath, sessionDirectory, builderVersion);
            return new SecureOperationalSession(root, sessionDirectory, build, activeLock, source, sourceRevision);
        }
        catch
        {
            activeLock?.Dispose();
            if (activeLock is not null) RemoveSession(root, sessionDirectory);
            throw;
        }
    }

    internal static bool IsSessionDirectory(string root, string directory)
    {
        var path = Path.GetFullPath(directory);
        if (!string.Equals(Path.GetDirectoryName(path), Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)),
                StringComparison.OrdinalIgnoreCase) ||
            !Directory.Exists(path) || File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) return false;
        var name = Path.GetFileName(path);
        if (name.Length < 49 || name[^48] != '-' || name[^33] != '-' ||
            !Guid.TryParseExact(name[^32..], "N", out _) ||
            !DateTime.TryParseExact(name[^47..^33], "yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out _)) return false;
        var marker = new FileInfo(Path.Combine(path, ".sieencode-session"));
        if (!marker.Exists || marker.Length is <= 0 or > 160 || marker.Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
        var lines = File.ReadAllLines(marker.FullName);
        return lines.Length == 2 && lines[0] == "temporary=true" && lines[1].StartsWith("createdUtc=", StringComparison.Ordinal) &&
            DateTimeOffset.TryParseExact(lines[1]["createdUtc=".Length..], "O", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out _);
    }

    internal static bool RemoveSession(string root, string directory)
    {
        if (!IsSessionDirectory(root, directory)) return false;
        var lockPath = Path.Combine(directory, ".active.lock");
        if (!File.Exists(lockPath) || File.GetAttributes(lockPath).HasFlag(FileAttributes.ReparsePoint)) return false;
        using (new FileStream(lockPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        if (!IsSessionDirectory(root, directory)) return false;
        Directory.Delete(Path.GetFullPath(directory), recursive: true);
        return true;
    }

    public int RemoveAbandonedSessions(string? sessionsRoot = null)
    {
        var root = Path.GetFullPath(sessionsRoot ?? DefaultSessionsRoot);
        if (!Directory.Exists(root)) return 0;
        var removed = 0;
        foreach (var directory in Directory.EnumerateDirectories(root, "*", SearchOption.TopDirectoryOnly))
        {
            try
            {
                if (RemoveSession(root, directory)) removed++;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return removed;
    }
}
