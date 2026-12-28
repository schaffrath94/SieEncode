using System.IO.Compression;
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

    public static void Save(string path, RfPrjDocument project)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(project);
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        var temporaryPath = fullPath + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            using (var archive = ZipFile.Open(temporaryPath, ZipArchiveMode.Create))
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
            File.Move(temporaryPath, fullPath, true);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }
}
