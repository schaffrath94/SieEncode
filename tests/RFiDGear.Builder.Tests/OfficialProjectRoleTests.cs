using System.IO.Compression;
using System.Xml.Linq;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;

internal static class OfficialProjectRoleTests
{
    internal static void Verify()
    {
        var shells = TaskShellLibrary.Load(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "assets", "task-shells")));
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
