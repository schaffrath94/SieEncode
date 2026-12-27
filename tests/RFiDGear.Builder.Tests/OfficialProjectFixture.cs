using System;
using System.IO;
using System.Linq;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;

// Test input shared with the isolated original-host loader. Never takes a user project.
internal sealed class OfficialProjectFixture : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("SieEncode-Original-Project-");
    internal ProjectDefinition Definition { get; }
    internal ProfileLibrary Profiles { get; }
    internal ProjectBuildResult Build { get; }
    internal string Source { get; }

    internal OfficialProjectFixture(TaskShellLibrary shells, string algorithm, bool extension, bool coding = true)
    {
        try
        {
            ProfileDefinition Profile(string id, string kind, string aid) => new()
            {
                Profile = new() { Id = id, Code = id.ToUpperInvariant(), Name = id, Kind = kind, Version = "1.0" },
                Applications =
                [
                    new()
                    {
                        Id = aid, Name = id, KeyType = algorithm, KeyCount = 3, TransportKeySettings = "0F",
                        ProductiveKeySettings = "0B", ChangeKeyMode = extension ? "ChangeKeyUsingKeyNo" : "ChangeKeyUsingMK",
                        Files =
                        [
                            new()
                            {
                                Id = 3, Name = "Synthetic", Type = extension ? "BackupFile" : "StdDataFile", Size = 8,
                                Communication = "CM_ENCRYPT", Access = new() { Read = 2, Write = 1, ReadWrite = 0, Change = 0 },
                                CreationSettings = new() { Communication = "CM_PLAIN", Access = new() { Read = 0, Write = 0, ReadWrite = 0, Change = 0 } },
                                Coding = new() { Output = id + ".hex", Recipe = [new() { Op = "fixedHex", Value = "0123456789ABCDEF" }] }
                            }
                        ]
                    }
                ]
            };
            var primary = Profile("alpha", "base", "010203");
            var extra = Profile("bravo", "customer", "F10203");
            Profiles = ProfileLibrary.FromProfiles(extension ? [primary, extra] : [primary]);
            var project = Definition = new ProjectDefinition
            {
                Project = new()
                {
                    Name = "Synthetic", OutputDirectory = "generated",
                    Build = coding ? ["Mastering", "Coding"] : ["Mastering"],
                    CardMode = extension ? CardOperationMode.ExtendExisting : CardOperationMode.FullCard
                },
                Profiles = new() { Base = "alpha", Customers = extension ? ["bravo"] : [] },
                Transport = new()
                {
                    PiccKey = new() { Type = "DF_KEY_DES", Value = KeyVaultService.GenerateKey("DF_KEY_DES") },
                    ApplicationKeys = new() { [algorithm] = KeyVaultService.GenerateKey(algorithm) }
                },
                Productive = new()
                {
                    PiccKey = new() { Type = algorithm, Value = KeyVaultService.GenerateKey(algorithm) },
                    PiccKeySettings = "0F", ApplicationKeys = new()
                    {
                        [extension ? "F10203" : "010203"] = Enumerable.Range(0, 3).Select(_ => KeyVaultService.GenerateKey(algorithm)).ToList()
                    }
                }
            };
            ProfileBindingService.BindCurrent(project, Profiles);
            Source = Path.Combine(root.FullName, "Synthetic.project.json");
            ProjectJson.Save(Source, ProjectJson.WithoutAllSecrets(project));
            Build = new ProjectBuildService().Build(project, Profiles, shells, Source, root.FullName, "synthetic");
        }
        catch { Dispose(); throw; }
    }

    public void Dispose()
    {
        if (root.Exists && root.LinkTarget is null) root.Delete(recursive: true);
    }
}
