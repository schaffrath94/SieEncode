using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RFiDGear.Builder.Runtime;

internal static partial class OfficialBridgeTests
{
    internal static void Installation()
    {
        if (OperatingSystem.IsWindows()) CheckInstallation();
    }

    [SupportedOSPlatform("windows")]
    private static void CheckInstallation()
    {
        using var cancel = new CancellationTokenSource();
        var lab = Directory.CreateTempSubdirectory("SieEncode-ReferenceTest-");
        try
        {
            var program = lab.CreateSubdirectory("program").FullName;
            var shared = lab.CreateSubdirectory("extensions").FullName;
            var user = Path.Combine(lab.FullName, "overrides");
            string image = Path.Combine(program, "RFiDGear.exe");
            string support = Path.Combine(program, "native", "support.dll");
            string extension = Path.Combine(shared, "example.dll");
            Directory.CreateDirectory(Path.GetDirectoryName(support)!);
            File.WriteAllBytes(image, [1]);
            File.WriteAllBytes(support, [2]);
            File.WriteAllBytes(extension, [3]);

            static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
            var app = new OfficialBridgeInstallation.Reference(2, 2,
                Hash(Encoding.UTF8.GetBytes($"RFiDGear.exe\t{Hash([1])}\nnative/support.dll\t{Hash([2])}\n")));
            var ext = new OfficialBridgeInstallation.Reference(1, 1,
                Hash(Encoding.UTF8.GetBytes($"example.dll\t{Hash([3])}\n")));
            OfficialBridgeInstallation Open() => OfficialBridgeInstallation.Open(program, shared, user, app, ext, cancel.Token);

            void Refuse(Action action, string? hint = null)
            {
                try { action(); }
                catch (OfficialBridgeInstallationException failure)
                {
                    Require(hint is null || failure.Message.Contains(hint, StringComparison.Ordinal));
                    Require(failure.InnerException is null && !failure.Message.Contains(lab.Name, StringComparison.OrdinalIgnoreCase)
                        && !failure.Message.Contains("private", StringComparison.OrdinalIgnoreCase));
                    return;
                }
                throw new Exception("Unreviewed installation passed the file check.");
            }

            void RejectOpen() => Refuse(() => { using var unexpected = Open(); });
            using (var verified = Open())
            {
                Require(verified.Image == image && !verified.Report.ProductiveBridgeApproved &&
                    !verified.Report.ProductiveWritingApproved && !JsonSerializer.Serialize(verified.Report).Contains(lab.Name));
                foreach (string file in new[] { image, support, extension })
                {
                    try { using var writer = File.OpenWrite(file); throw new Exception("Installation lock missing."); }
                    catch (IOException) { }
                }
                var extra = Path.Combine(shared, "private.dll");
                File.WriteAllBytes(extra, [4]);
                Refuse(() => verified.Verify(cancel.Token));
                File.Delete(extra);
            }

            // The official 2.3.0 MSI has no shared extensions. Test fresh and upgraded machines.
            Require(OfficialBridgeInspector.ReviewedVersion == "2.3.0");
            var empty = new OfficialBridgeInstallation.Reference(0, 0, Hash([]));
            var clean = Path.Combine(lab.FullName, "shared");
            OfficialBridgeInstallation OpenClean() => OfficialBridgeInstallation.Open(program, clean, user, app, empty, cancel.Token);
            void RejectClean(string hint = "gemeinsamen Erweiterungsordner") => Refuse(() => { using var unexpected = OpenClean(); }, hint);
            using (var verified = OpenClean())
            {
                Require(verified.Report.SharedExtensionFiles == 0 && verified.Report.SharedExtensionTreeSha256 == Hash([]));
                Directory.CreateDirectory(clean);
                verified.Verify(cancel.Token);
                string leftover = Path.Combine(clean, "private.dll");
                File.WriteAllBytes(leftover, []);
                Refuse(() => verified.Verify(cancel.Token));
                RejectClean();
                File.Delete(leftover);
                Directory.CreateDirectory(leftover);
                RejectClean();
                Directory.Delete(leftover);
            }
            using (var upgraded = OpenClean()) upgraded.Verify(cancel.Token);
            Directory.Delete(clean);
            File.WriteAllBytes(clean, []);
            RejectClean();
            File.Delete(clean);
            Refuse(() => { using var wrong = OfficialBridgeInstallation.Open(program, clean, user, app, ext, cancel.Token); });
            Refuse(() => { using var wrong = OfficialBridgeInstallation.Open(clean, shared, user, empty, ext, cancel.Token); });

            // Same size and count, modified bytes, swapped subpaths and partial upgrades.
            File.WriteAllBytes(support, [9]);
            Refuse(() => { using var unexpected = Open(); }, "Programmdateien");
            File.WriteAllBytes(support, [2]);
            File.Move(support, support + ".old");
            RejectOpen();
            File.Move(support + ".old", support);
            File.WriteAllBytes(extension, [9]);
            RejectOpen();
            File.WriteAllBytes(extension, [3]);
            File.Delete(image);
            RejectOpen();
            File.WriteAllBytes(image, [1]);

            Directory.CreateDirectory(user);
            File.WriteAllBytes(Path.Combine(user, ".lock"), []);
            using (var valid = Open()) valid.Verify(cancel.Token);
            using (var cleanUser = OpenClean()) cleanUser.Verify(cancel.Token);
            Directory.CreateDirectory(Path.Combine(user, "private"));
            RejectClean("Windows-Konto");
            RejectOpen();
            cancel.Cancel();
            try { using var unused = Open(); throw new Exception("Cancelled installation check accepted."); }
            catch (OperationCanceledException) { }
        }
        finally { lab.Delete(recursive: true); }
    }
}
