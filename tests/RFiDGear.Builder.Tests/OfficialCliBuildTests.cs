using System.Diagnostics;
using System.Text.Json;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;

/// <summary>Separate processes exercise the shipped CLI code with disposable synthetic inputs.</summary>
internal static class OfficialCliBuildTests
{
    internal static async Task Verify()
    {
        var repo = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var cli = Path.Combine(repo, "src", "RFiDGear.Builder.Cli", "bin", "Release", "net8.0", "RFiDGear.Builder.Cli.dll");
        var shells = Path.Combine(repo, "assets", "task-shells");
        if (!File.Exists(cli)) throw new InvalidOperationException("Build the release CLI first.");
        using var sample = new OfficialProjectFixture(TaskShellLibrary.Load(shells), "DF_KEY_AES", false);
        var root = Path.GetDirectoryName(sample.Source)!;
        var profiles = Directory.CreateDirectory(Path.Combine(root, "profiles"));
        foreach (var profile in sample.Profiles.Profiles)
            File.WriteAllText(Path.Combine(profiles.FullName, profile.Profile.Id + ".json"),
                JsonSerializer.Serialize(profile, ProjectJson.Options));
        var input = Path.Combine(root, "input.json");
        var output = Directory.CreateDirectory(Path.Combine(root, "cli-output")).FullName;
        var generated = sample.Definition;
        File.WriteAllText(input, JsonSerializer.Serialize(generated, ProjectJson.Options));
        var secrets = generated.Productive.ApplicationKeys.Values.SelectMany(v => v)
            .Append(generated.Productive.PiccKey.Value).Append(generated.Transport.PiccKey.Value)
            .Append(generated.Transport.ApplicationKeys["DF_KEY_AES"]).ToArray();

        void Inspect(string text)
        {
            if (text.Contains("secret://", StringComparison.OrdinalIgnoreCase) ||
                secrets.Any(k => text.Contains(k, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Found a synthetic key or old reference in CLI output.");
        }

        async Task Invoke(bool success, params string[] args)
        {
            var start = new ProcessStartInfo("dotnet")
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = root,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            start.ArgumentList.Add(cli);
            foreach (var arg in args) start.ArgumentList.Add(arg);
            using var child = Process.Start(start) ?? throw new InvalidOperationException("No CLI process.");
            var stdout = child.StandardOutput.ReadToEndAsync();
            var stderr = child.StandardError.ReadToEndAsync();
            try { await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(35)); }
            catch (TimeoutException) { if (!child.HasExited) child.Kill(entireProcessTree: true); throw; }
            Inspect(await stdout);
            Inspect(await stderr);
            if (child.ExitCode != (success ? 0 : 1))
                throw new InvalidOperationException($"Unexpected CLI result for {args[0]} ({child.ExitCode}).");
        }

        await Invoke(true, "build-main-projects", profiles.FullName, shells, input, output);
        await Invoke(true, "build-support-projects", profiles.FullName, shells, input, output);
        await Invoke(true, "build-contract-artifacts", profiles.FullName, input, "synthetic", output);
        var paths = Directory.GetFiles(output, "*.rfPrj");
        if (paths.Length != 7 || ProjectPreflight.InspectArtifacts(output).Status != "OK")
            throw new InvalidDataException("Generated CLI project set is inconsistent.");
        foreach (var path in paths)
        {
            var document = RfPrjArchive.Load(path);
            OfficialTaskBindings.Validate(document);
            foreach (var task in document.Tasks) Inspect(task.ToString());
        }
        foreach (var path in Directory.GetFiles(output, "*.json")) Inspect(File.ReadAllText(path));
        var acceptance = Path.Combine(output, "Synthetic_Acceptance_Application_Productive.rfPrj");
        var snapshot = File.ReadAllBytes(acceptance);
        await Invoke(false, "migrate-acceptance-project", acceptance);
        if (!File.ReadAllBytes(acceptance).AsSpan().SequenceEqual(snapshot))
            throw new InvalidOperationException("Legacy migration changed an original project.");
        var temp = Path.Combine(root, "invalid");
        await Invoke(false, "build-main-projects", profiles.FullName, shells, sample.Source, temp);
        await Invoke(false, "build-support-projects", profiles.FullName, shells, sample.Source, temp);
        if (Directory.Exists(temp)) throw new InvalidDataException("Unresolved keys produced a partial build.");
        var previous = Path.Combine(output, "initialization", "010203_File03_8x00.hex");
        if (!File.Exists(previous)) throw new InvalidDataException("Missing mastering input.");
        File.WriteAllText(previous, "previous");
        generated.Project.Build = ["Coding"];
        File.WriteAllText(input, JsonSerializer.Serialize(generated, ProjectJson.Options));
        await Invoke(true, "build-main-projects", profiles.FullName, shells, input, output);
        if (File.ReadAllText(previous) != "previous")
            throw new InvalidDataException("Coding-only CLI build changed a mastering input.");
        Console.WriteLine("PASS original CLI: 7 archives, 4 successful builds, 3 refusals, preserved mastering input and no synthetic key in files or messages");
    }
}
