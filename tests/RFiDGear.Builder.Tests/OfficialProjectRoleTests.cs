using System.IO.Compression;
using System.Security.Cryptography;
using System.Xml.Linq;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;

internal static class OfficialProjectRoleTests
{
    private static TaskShellLibrary Shells() =>
        TaskShellLibrary.Load(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "assets", "task-shells")));

    internal static void PublishedJob()
    {
        static void Reject<T>(Func<FileStream> open) where T : Exception
        {
            try { using var unexpected = open(); }
            catch (T) { return; }
            throw new Exception("Unapproved archive opened.");
        }

        using var fixture = new OfficialProjectFixture(Shells(), "DF_KEY_AES", false);
        var root = fixture.Build.ProjectDirectory;
        var source = RfPrjArchive.LoadPrepared(Path.Combine(root, "Synthetic_Kodierung.rfPrj"));
        var write = source.Tasks.First(t => TaskXml.Get(t, "SelectedTaskType") == "WriteData");
        var job = OfficialBridgeCheckPlan.StartWithUidCheck(source.ManifestVersion);
        TaskXml.SetCondition(job.Append(write), OfficialBridgeCheckPlan.UidTaskIndex, "NoError");
        var path = Path.Combine(root, "jobs", "single.rfPrj");
        byte[] digest;
        using (var locked = RfPrjArchive.SaveNewLocked(path, job))
        {
            if (locked.CanWrite || locked.Position != 0) throw new Exception("Expected a fresh read handle.");
            digest = SHA256.HashData(locked);
            var tasks = RfPrjArchive.LoadPrepared(path).Tasks;
            if (tasks.Count != 2 || TaskXml.Get(tasks[0], "SelectedTaskType") != "CheckUID" ||
                TaskXml.Get(tasks[0], "SelectedUIDOfChip") != OfficialBridgeCheckPlan.ExpectedUidVariable ||
                TaskXml.Get(tasks[1], "SelectedExecuteConditionTaskIndex") != "1" ||
                TaskXml.Get(tasks[1], "SelectedExecuteConditionErrorLevel") != "NoError" ||
                TaskXml.Get(tasks[1], "SelectedTaskType") != "WriteData")
                throw new Exception("Guarded job did not survive serialization.");
            if (OperatingSystem.IsWindows())
                Reject<IOException>(() => File.Open(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite));
        }
        Reject<IOException>(() => RfPrjArchive.SaveNewLocked(path, source));
        var original = File.ReadAllBytes(path);
        if (!SHA256.HashData(original).SequenceEqual(digest) ||
            Directory.EnumerateFiles(Path.GetDirectoryName(path)!).Count() != 1)
            throw new Exception("Publishing an existing job changed the job directory.");

        void Change(Action<IReadOnlyList<XElement>> edit)
        {
            var changed = RfPrjArchive.LoadPrepared(path);
            edit(changed.Tasks);
            RfPrjArchive.Save(path, changed);
            Reject<InvalidDataException>(() => RfPrjArchive.OpenVerified(path, digest));
            File.WriteAllBytes(path, original);
        }
        Change(tasks => TaskXml.Set(tasks[0], "SelectedUIDOfChip", ""));
        Change(tasks => TaskXml.SetCondition(tasks[1], null, "Empty"));
        Change(tasks => TaskXml.Set(tasks[1], "SelectedTaskType", "ReadData"));
        Change(tasks => TaskXml.Set(tasks[1], "DesfireDataFilePath", "another.hex"));
        Change(tasks => tasks[1].Descendants("Reference").Single().Value = "job/" + Guid.NewGuid().ToString("N"));
        using var restored = RfPrjArchive.OpenVerified(path, digest);
        if (!SHA256.HashData(restored).SequenceEqual(digest)) throw new Exception("Unchanged job was lost.");
    }

    internal static void Verify()
    {
        var shells = Shells();
        var missed = new List<string>();
        foreach (var extension in new[] { false, true })
        {
            using var fixture = new OfficialProjectFixture(shells,
                OfficialProjectFixture.Draft("DF_KEY_AES", extension, coding: true, multiple: true), null);
            var root = fixture.Build.ProjectDirectory;
            string FileFor(string role) => Path.Combine(root, $"Synthetic_{role}.rfPrj");
            var source = ProjectJson.Load(fixture.Source);
            void Inspect(string label, bool valid = false)
            {
                var files = ProjectPreflight.InspectArtifacts(root);
                var project = ProjectPreflight.Inspect(source, fixture.Profiles, fixture.Source, root, ProjectPreflightScope.Operational);
                if ((files.Status == "OK") != valid) missed.Add(label + "/artifacts");
                if ((project.Status == "OK") != valid) missed.Add(label + "/operational");
            }
            void Swap(string role, string other)
            {
                var first = FileFor(role);
                var second = FileFor(other);
                var a = File.ReadAllBytes(first);
                var b = File.ReadAllBytes(second);
                try
                {
                    File.WriteAllBytes(first, b);
                    File.WriteAllBytes(second, a);
                    Inspect(role + "/" + other);
                }
                finally
                {
                    File.WriteAllBytes(first, a);
                    File.WriteAllBytes(second, b);
                }
            }
            void Mutate(string role, string type, Action<XElement> change, string label)
            {
                var path = FileFor(role);
                var previous = File.ReadAllBytes(path);
                try
                {
                    var document = RfPrjArchive.Load(path);
                    var task = document.Tasks.First(t => TaskXml.Get(t, "SelectedTaskType") == type);
                    change(task);
                    RfPrjArchive.Save(path, document);
                    Inspect(label);
                }
                finally { File.WriteAllBytes(path, previous); }
            }

            void ExtraEntry(string label, Func<string, string> entryName)
            {
                var path = FileFor("Kodierung");
                var original = File.ReadAllBytes(path);
                try
                {
                    using (var zip = ZipFile.Open(path, ZipArchiveMode.Update))
                        zip.CreateEntry(entryName(Path.GetFileName(path)));
                    // Older standalone imports can have accompanying files.
                    if (RfPrjArchive.Load(path).Tasks.Count == 0)
                        throw new Exception("Legacy inspection lost its project database.");
                    Inspect(label);
                }
                finally { File.WriteAllBytes(path, original); }
            }

            Inspect("baseline", valid: true);
            ExtraEntry("second project entry", fileName => fileName.ToUpperInvariant());
            ExtraEntry("unexpected attachment", _ => "info.txt");
            Swap("CardPreflight_Transport", extension ? "Erweiterung_Rueckbau" : "Recovery_Format_TransportPICC");
            Swap("CardPreflight_Transport", "CardPreflight_Productive");
            Swap("Acceptance_Application_Productive", "Kodierung");
            if (!extension) Swap("Recovery_Format_TransportPICC", "Recovery_Format_ProductivePICC_ToTransport");
            else Mutate("Erweiterung_Rueckbau", "DeleteApplication", t => TaskXml.Set(t, "AppNumberNew", "0x010203"), "base app");
            Mutate("Mastering", "CreateApplication", t => TaskXml.SetCondition(t, 10, "NoError"), "existing app");
            Mutate("Mastering", "CreateApplication", t => TaskXml.Set(t, "AppNumberNew", "0xA1B2C3"), "unplanned app");
            Mutate("Mastering", "CreateFile", t => TaskXml.SetCondition(t, null, "Empty"), "detached file");
            Mutate("Kodierung", "ApplicationKeyChangeover", t => TaskXml.SetCondition(t, 10, "NoError"), "early key change");
            Mutate("Kodierung", "WriteData", t => t.Parent!.Parent!.Add(new XElement("TaskCollection")), "ambiguous collection");
            Mutate("Kodierung", "WriteData", t => t.Add(new XElement("SelectedExecuteConditionErrorLevel", "Empty")), "ambiguous condition");
            Mutate("Kodierung", "WriteData", t => TaskXml.Set(t, "RefreshDesfireDataFromFileBeforeWrite", "false"), "embedded write");
            Mutate("Kodierung", "WriteData", t => TaskXml.Set(t, "SelectedDesfireFileType", extension ? "StdDataFile" : "BackupFile"), "changed type");
            Mutate("Kodierung", "ReadData", t => TaskXml.Set(t, "FileNumberCurrent", 7), "crossed read");
            Mutate("Kodierung", "ReadData", t => TaskXml.Set(t, "OverwriteReadDataFileOnRead", "false"), "stale output");
            Mutate("Acceptance_Application_Productive", "CheckFileSettings", t => TaskXml.Set(t, "IsFileSizeCompared", "false"), "ignored size");
            Mutate("CardPreflight_Productive", "ReadData", t => TaskXml.Set(t, "FileSizeCurrent", 4), "short preflight");
            Inspect("restored", valid: true);
        }
        if (missed.Count != 0) throw new Exception($"Unexpected preflight results: {missed.Count}, first {missed[0]}.");
    }
}
