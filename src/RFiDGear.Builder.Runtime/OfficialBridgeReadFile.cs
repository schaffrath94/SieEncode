using System.Globalization;
using System.Security.Cryptography;
using System.Xml.Linq;
using RFiDGear.Builder.RfPrj;
using static RFiDGear.Builder.Runtime.OfficialBridgeCheckRun;

namespace RFiDGear.Builder.Runtime;

// A new output in a fresh session. Timestamps alone cannot distinguish the
// preceding card's data from the read that belongs to the current request.
internal sealed class OfficialBridgeReadFile
{
    private readonly string root;
    private readonly string path;
    private readonly int length;
    private readonly byte[] digest;
    private readonly OfficialTaskBinding binding;
    private string? request;

    internal OfficialBridgeReadFile(string projectRoot, XElement task, OfficialTaskBinding expected,
        string expectedPath, ReadOnlySpan<byte> expectedBytes)
    {
        if (expected.TaskType != "ReadData" || expected.Slot != "desfire.read" ||
            expectedBytes.Length is < 1 or > 65535 ||
            !Path.IsPathFullyQualified(projectRoot) || !Path.IsPathFullyQualified(expectedPath)) throw Invalid();

        var projection = RfPrjDocument.Create();
        projection.Append(task);
        OfficialTaskBindings.ValidateBound(projection, expected.Artifact, [expected]);

        string Field(string name) =>
            task.Elements(name).Count() == 1 ? TaskXml.Get(task, name) : throw Invalid();
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(projectRoot));
        path = Path.GetFullPath(expectedPath);
        binding = expected;
        length = expectedBytes.Length;
        digest = SHA256.HashData(expectedBytes);
        if (!string.Equals(path, expectedPath, StringComparison.Ordinal) ||
            !path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            path[root.Length..].Contains(':') ||
            Field("SelectedTaskType") != expected.TaskType ||
            Field("CurrentTaskIndex") != expected.TaskIndex.ToString(CultureInfo.InvariantCulture) ||
            Field("AppNumberCurrent") != "0x" + expected.ApplicationId.ToString("X6", CultureInfo.InvariantCulture) ||
            Field("FileSizeCurrent") != length.ToString(CultureInfo.InvariantCulture) ||
            Field("DesfireReadDataFilePath") != path || Field("OverwriteReadDataFileOnRead") != "true" ||
            !task.Descendants("Reference").Select(item => item.Value).SequenceEqual([binding.Reference]) || !Absent())
            throw Invalid();
    }

    private bool LocalParents()
    {
        for (var directory = Directory.GetParent(path); directory is not null; directory = directory.Parent)
        {
            if (!directory.Exists || (directory.Attributes & FileAttributes.ReparsePoint) != 0) return false;
            if (string.Equals(root, directory.FullName, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private bool Absent()
    {
        try
        {
            if (!LocalParents()) return false;
            try { _ = File.GetAttributes(path); return false; }
            catch (FileNotFoundException) { return true; }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    internal bool Claim(OfficialTaskBinding expected, string id) =>
        binding == expected && Interlocked.CompareExchange(ref request, id, null) is null && Absent();

    internal bool BeforeReply(string id) => request == id && Absent();

    internal CodingRunEvaluator.ReadbackState Compare(string id)
    {
        if (request != id || !LocalParents()) return CodingRunEvaluator.ReadbackState.Unconfirmed;
        return CodingRunEvaluator.CompareHexFile(path, length, digest, contiguous: true);
    }
}
