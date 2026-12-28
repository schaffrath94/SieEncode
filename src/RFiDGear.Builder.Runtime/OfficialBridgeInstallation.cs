using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace RFiDGear.Builder.Runtime;

/// <summary>Exact on-disk match to a reviewed x64 MSI. No signature or loaded-module claim.</summary>
public sealed record OfficialBridgeFiles(string Version, int ProgramFiles, int SharedExtensionFiles,
    string ProgramTreeSha256, string SharedExtensionTreeSha256)
{
    public bool ProductiveBridgeApproved => false;
    public bool ProductiveWritingApproved => false;
}

/// <summary>Fixed, operator-safe guidance. Never include a path, OS error or extension name.</summary>
public sealed class OfficialBridgeInstallationException : InvalidOperationException
{
    internal OfficialBridgeInstallationException(string message) : base(message) { }
}

[SupportedOSPlatform("windows")]
public static partial class OfficialBridgeInspector
{
    // These are locations for discovery, never launch authorization.
    public static string InstalledImage => Path.Combine(OfficialBridgeInstallation.ProgramDirectory, "RFiDGear.exe");
    public static string ReviewedVersion => OfficialBridgeInstallation.Version;

    // This check needs no running processes, pipe or reader. The launch path checks again.
    public static Task<OfficialBridgeFiles> InspectInstallationAsync(CancellationToken token = default) =>
        Task.Run(() =>
        {
            using var installation = OfficialBridgeInstallation.OpenInstalled(token);
            return installation.Report;
        }, token);
}

/// <summary>Hold read handles from the file check through the last status response.</summary>
[SupportedOSPlatform("windows")]
internal sealed class OfficialBridgeInstallation : IDisposable
{
    // Reference computed from the extracted x64 MSI of the official v2.3.0 release.
    // Never derive an accepted reference from the installed copy or a Studio project.
    internal const string Version = "2.3.0";
    internal sealed record Reference(int Count, long Bytes, string Tree);
    private static readonly Reference Program = new(149, 98352183,
        "BE1D2420241A446ABCAFFE72344369591A5ED6AC90F16872B1FC532F8EFB98EB");
    private static readonly Reference Extensions = new(0, 0,
        "E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855");

    private readonly List<FileStream> handles = [];
    private readonly string program, shared, user;
    private readonly Reference programFiles, extensionFiles;
    internal string Image => Path.Combine(program, "RFiDGear.exe");
    internal OfficialBridgeFiles Report => new(Version, programFiles.Count, extensionFiles.Count,
        programFiles.Tree, extensionFiles.Tree);

    private OfficialBridgeInstallation(string program, string shared, string user,
        Reference programFiles, Reference extensionFiles)
    {
        this.program = program;
        this.shared = shared;
        this.user = user;
        this.programFiles = programFiles;
        this.extensionFiles = extensionFiles;
    }

    internal static string ProgramDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Messgeraetetechnik Hansen", "RFiDGear");

    internal static OfficialBridgeInstallation OpenInstalled(CancellationToken token)
    {
        if (!Environment.Is64BitProcess)
            throw new InvalidOperationException("Die Prüfung benötigt SieEncode für Windows x64.");
        return Open(ProgramDirectory,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "RFiDGear", "Extensions"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "RFiDGear", "InstalledExtensions"), Program, Extensions, token);
    }

    // Only the private, fixed locations above are reachable through the supported API.
    internal static OfficialBridgeInstallation Open(string program, string shared, string user,
        Reference expectedProgram, Reference expectedShared, CancellationToken token)
    {
        var installation = new OfficialBridgeInstallation(program, shared, user, expectedProgram, expectedShared);
        try
        {
            installation.Verify(token);
            return installation;
        }
        catch
        {
            installation.Dispose();
            throw;
        }
    }

    internal void Verify(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string reason = $"Bitte das Originalpaket RFiDGear {Version} (x64) im Standardordner installieren oder reparieren. Die Programmdateien fehlen oder weichen ab.";
        try
        {
            CheckTree(program, programFiles, token);
            reason = $"RFiDGear {Version} enthält keine gemeinsamen Erweiterungen. Bitte den gemeinsamen Erweiterungsordner auf ältere Dateien und Leserechte prüfen.";
            CheckTree(shared, extensionFiles, token, allowAbsent: extensionFiles == Extensions);
            reason = "Bitte die RFiDGear-Erweiterungen für dieses Windows-Konto prüfen. Nur die Installation ohne zusätzliche Erweiterungen wird unterstützt.";
            // A user-installed version takes precedence over the machine-wide copy.
            // The upstream extension service can create a regular .lock file here.
            if (NoLinks(user, optional: true))
            {
                foreach (var entry in new DirectoryInfo(user).EnumerateFileSystemInfos())
                    if (entry is not FileInfo || entry.Name != ".lock" ||
                        entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Do not export installation paths, personal extension names or OS errors.
            throw new OfficialBridgeInstallationException(reason);
        }
    }

    private static bool NoLinks(string path, bool optional = false)
    {
        if (!Path.IsPathFullyQualified(path) || new Uri(path).IsUnc ||
            new DriveInfo(Path.GetPathRoot(path)!).DriveType != DriveType.Fixed) throw new InvalidDataException();
        var directories = new Stack<string>();
        for (var dir = new DirectoryInfo(path); dir != null; dir = dir.Parent) directories.Push(dir.FullName);
        foreach (var dir in directories)
        {
            FileAttributes attributes;
            try { attributes = File.GetAttributes(dir); }
            catch (Exception ex) when (optional && ex is FileNotFoundException or DirectoryNotFoundException) { return false; }
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                throw new InvalidDataException();
        }
        return true;
    }

    private void CheckTree(string root, Reference reference, CancellationToken token, bool allowAbsent = false)
    {
        // An upgrade can leave an empty shared directory. A fresh setup may omit it.
        // In both cases enforce count, bytes and SHA-256, including during rechecks.
        var pending = new Stack<DirectoryInfo>();
        if (NoLinks(root, optional: allowAbsent)) pending.Push(new DirectoryInfo(root));
        var entries = new List<string>(reference.Count);
        int directories = 0;
        long remaining = reference.Bytes;
        while (pending.TryPop(out var directory))
        {
            foreach (var node in directory.EnumerateFileSystemInfos())
            {
                token.ThrowIfCancellationRequested();
                if (node.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
                if (node is DirectoryInfo child)
                {
                    if (++directories > reference.Count) throw new InvalidDataException();
                    pending.Push(child);
                    continue;
                }
                if (entries.Count >= reference.Count) throw new InvalidDataException();
                var relative = Path.GetRelativePath(root, node.FullName).Replace('\\', '/');
                if (relative.Any(char.IsControl)) throw new InvalidDataException();
                var file = new FileStream(node.FullName, FileMode.Open, FileAccess.Read, FileShare.Read,
                    65536, FileOptions.SequentialScan);
                handles.Add(file);
                if ((remaining -= file.Length) < 0) throw new InvalidDataException();
                entries.Add(relative + "\t" + Convert.ToHexString(SHA256.HashData(file)) + "\n");
            }
        }
        if (entries.Count != reference.Count || remaining != 0) throw new InvalidDataException();
        entries.Sort(StringComparer.Ordinal);
        string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat(entries))));
        if (digest != reference.Tree) throw new InvalidDataException();
    }

    public void Dispose()
    {
        foreach (var handle in handles) handle.Dispose();
        handles.Clear();
    }
}
