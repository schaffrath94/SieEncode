using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml;

namespace RFiDGear.Builder.RfPrj;

public static class RfPrjArchive
{
    private const string DatabaseEntry = "taskdatabase.xml";

    public static RfPrjDocument Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var archive = ZipFile.OpenRead(path);
        var entries = archive.Entries.Where(entry => string.Equals(entry.FullName.Replace('\\', '/'), DatabaseEntry, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (entries.Length != 1) throw new InvalidDataException($"rfPrj muss genau eine {DatabaseEntry} enthalten; gefunden: {entries.Length}.");
        using var stream = entries[0].Open();
        return RfPrjDocument.Parse(stream);
    }

    // The original host also accepts an older project entry named after the
    // archive itself. Studio-generated jobs must have a single interpretation.
    // Keep Load above compatible with accompanying files in historical imports.
    internal static RfPrjDocument LoadPrepared(string path)
    {
        const int maxBytes = 64 * 1024 * 1024; // RFiDGear 2.3.0 ProjectManager
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Das vorbereitete RFiDGear-Projekt ist umgeleitet.");
        using var archive = ZipFile.OpenRead(path);
        if (archive.Entries.Count != 1 || archive.Entries[0].FullName != DatabaseEntry ||
            archive.Entries[0].Length is <= 0 or > maxBytes)
            throw new InvalidDataException("Vorbereitetes rfPrj muss ausschließlich eine gültige taskdatabase.xml enthalten. Projekt neu bauen.");

        var entry = archive.Entries[0];
        using var stream = entry.Open();
        var xml = new byte[(int)entry.Length];
        stream.ReadExactly(xml);
        if (stream.ReadByte() != -1)
            throw new InvalidDataException("Die Länge der vorbereiteten Aufgabendatei stimmt nicht.");
        using var input = new MemoryStream(xml, writable: false);
        return RfPrjDocument.Parse(input);
    }

    public static void Save(string path, RfPrjDocument project) => SaveCore(path, project, overwrite: true);

    // Per-run archives are new, never replacements. Capture the bytes under
    // exclusive ownership before publication, not from whatever the path
    // happens to contain when the client reopens it.
    internal static FileStream SaveNewLocked(string path, RfPrjDocument project)
    {
        var fullPath = Path.GetFullPath(path);
        var digest = SaveCore(fullPath, project, overwrite: false);
        return OpenVerified(fullPath, digest!);
    }

    internal static FileStream OpenVerified(string path, ReadOnlySpan<byte> expected)
    {
        var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ||
                !SHA256.HashData(file).AsSpan().SequenceEqual(expected))
                throw new InvalidDataException("Der vorbereitete Einzelauftrag wurde vor der Übergabe verändert.");
            file.Position = 0;
            return file;
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    private static byte[]? SaveCore(string path, RfPrjDocument project, bool overwrite)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(project);
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        var temporaryPath = fullPath + ".tmp-" + Guid.NewGuid().ToString("N");
        var created = false;
        try
        {
            byte[]? digest = null;
            using (var output = new FileStream(temporaryPath, FileMode.CreateNew,
                overwrite ? FileAccess.Write : FileAccess.ReadWrite, FileShare.None))
            {
                created = true;
                using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
                {
                    var entry = archive.CreateEntry(DatabaseEntry, CompressionLevel.Optimal);
                    using var stream = entry.Open();
                    var settings = new XmlWriterSettings
                    {
                        Encoding = new UTF8Encoding(false),
                        Indent = true,
                        NewLineChars = "\r\n",
                        NewLineHandling = NewLineHandling.Replace,
                        CloseOutput = false
                    };
                    using var writer = XmlWriter.Create(stream, settings);
                    project.Xml.Save(writer);
                }
                if (!overwrite)
                {
                    output.Position = 0;
                    digest = SHA256.HashData(output);
                }
            }
            File.Move(temporaryPath, fullPath, overwrite);
            created = false;
            return digest;
        }
        finally
        {
            if (created) File.Delete(temporaryPath);
        }
    }
}
