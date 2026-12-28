using System.Security.Cryptography;
using System.Text;
using RFiDGear.Builder.Core;

namespace RFiDGear.Builder.RfPrj;

public static class MasteringInitializationService
{
    public static void Prepare(ComposedProfiles profiles, string outputDirectory)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        Prepare(profiles.Applications, outputDirectory);
    }

    public static void Prepare(ComposedProfiles profiles, ProjectDefinition project, string outputDirectory) =>
        PrepareForBuild(profiles, project, outputDirectory);

    internal static IReadOnlyDictionary<string, FileRevision> PrepareForBuild(
        ComposedProfiles profiles, ProjectDefinition project, string outputDirectory)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        if (!project.Project.Build.Contains("Mastering", StringComparer.OrdinalIgnoreCase)) return new Dictionary<string, FileRevision>();
        return Prepare(CardOperationMode.SelectApplications(profiles, project), outputDirectory);
    }

    private static IReadOnlyDictionary<string, FileRevision> Prepare(
        IReadOnlyList<ApplicationDefinition> applications, string outputDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);

        var directory = Path.Combine(Path.GetFullPath(outputDirectory), "initialization");
        var expected = new Dictionary<string, FileRevision>(StringComparer.OrdinalIgnoreCase);
        if ((Directory.CreateDirectory(directory).Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Der Ordner für die Initialisierung darf keine Verknüpfung sein.");
        foreach (var application in applications)
        {
            var aid = ProfileValidator.NormalizeAid(application.Id);
            foreach (var file in application.Files.Where(RequiresZeroFill))
            {
                var name = $"{aid}_File{file.Id:D2}_{file.Size}x00.hex";
                var path = Path.Combine(directory, name);
                var temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
                try
                {
                    var contents = Encoding.UTF8.GetBytes(PayloadEngine.ToHexFileText(new byte[file.Size]));
                    expected.Add(name, new FileRevision(true, Convert.ToHexString(SHA256.HashData(contents))));
                    using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        stream.Write(contents);
                    File.Move(temporary, path, true);
                }
                finally { if (File.Exists(temporary)) File.Delete(temporary); }
            }
        }
        return expected.AsReadOnly();
    }

    internal static bool IsRegularInput(string path)
    {
        var info = new FileInfo(path);
        return info.Directory is { Exists: true } parent && (parent.Attributes & FileAttributes.ReparsePoint) == 0 &&
            info.Exists && (info.Attributes & FileAttributes.ReparsePoint) == 0 && info.Length is > 0 and <= 3 * 65535;
    }

    internal static bool RequiresZeroFill(FileDefinition file)
        => file.MasteringInitialization?.Type switch
        {
            "none" => false,
            "zeroFill" or null => file.Type is "StdDataFile" or "BackupFile",
            var value => throw new InvalidDataException($"Unbekannte Mastering-Initialisierung: {value}")
        };
}
