using System;
using System.IO;
using System.Linq;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;
using RFiDGear.Builder.Runtime;

// Test input shared with the isolated original-host loader. Never takes a user project.
internal sealed class OfficialProjectFixture : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("SieEncode-Original-Project-");
    internal ProjectDefinition Definition { get; }
    internal ProfileLibrary Profiles { get; }
    internal ProjectBuildResult Build { get; }
    internal string Source { get; }
    internal SecureOperationalSession? Session { get; }

    internal OfficialProjectFixture(TaskShellLibrary shells, string algorithm, bool extension, bool coding = true)
        : this(shells, Draft(algorithm, extension, coding), null) { }

    internal OfficialProjectFixture(TaskShellLibrary shells,
        (ProjectDefinition Project, ProfileLibrary Profiles) example, ProjectDefinition? bound)
    {
        try
        {
            (Definition, Profiles) = example;
            ProfileBindingService.BindCurrent(Definition, Profiles);
            Source = Path.Combine(root.FullName, "Synthetic.project.json");
            ProjectJson.Save(Source, bound ?? ProjectJson.WithoutAllSecrets(Definition));
            if (bound is not null)
                Session = new SecureOperationalSessionService().Materialize(Definition, Profiles, shells, Source, "synthetic",
                    Path.Combine(root.FullName, "sessions"));
            Build = Session?.Build ?? new ProjectBuildService().Build(Definition, Profiles, shells, Source, root.FullName, "synthetic");
        }
        catch { Dispose(); throw; }
    }

    internal static (ProjectDefinition Project, ProfileLibrary Profiles) Draft(string algorithm, bool extension, bool coding, bool multiple = false)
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
        if (multiple)
        {
            var second = Profile("gamma", "customer", "040506").Applications.Single();
            var other = second.Files.Single();
            other.Coding!.Recipe.Single().Value = "89ABCDEF01234567";
            // Same file number and size as the first application, different file type and permissions.
            other.Type = extension ? "StdDataFile" : "BackupFile";
            other.Access = new() { Read = 1, Write = 2, ReadWrite = 0, Change = 0 };
            var additional = Profile("delta", "customer", second.Id).Applications.Single().Files.Single();
            additional.Id = 7;
            additional.Size = 4;
            additional.Name = "Additional";
            additional.Coding!.Recipe.Single().Value = "0123ABCD";
            second.Files.Add(additional);
            (extension ? extra : primary).Applications.Add(second);
        }
        var profiles = ProfileLibrary.FromProfiles(extension ? [primary, extra] : [primary]);
        var project = new ProjectDefinition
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
        if (multiple)
            project.Productive.ApplicationKeys["040506"] = Enumerable.Range(0, 3).Select(_ => KeyVaultService.GenerateKey(algorithm)).ToList();
        return (project, profiles);
    }

    public void Dispose()
    {
        Session?.Dispose();
        if (root.Exists && root.LinkTarget is null) root.Delete(recursive: true);
    }
}
