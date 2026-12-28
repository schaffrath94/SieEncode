using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using RFiDGear.Builder.Runtime;

internal static partial class OfficialBridgeTests
{
    private static JsonObject StartHello()
    {
        var hello = Hello();
        hello["appVersion"] = "2.3.0";
        return hello;
    }

    private static JsonObject StartStatus()
    {
        var state = Status();
        state["lastResultSeq"] = 0;
        state["project"] = new JsonObject { ["loaded"] = false, ["taskCount"] = 0 };
        state["reader"] = new JsonObject { ["state"] = "noReader", ["hasCard"] = false, ["credentials"] = new JsonArray() };
        return state;
    }

    internal static void StartupContract() => VerifyStartupContractAsync().GetAwaiter().GetResult();

    private static async Task VerifyStartupContractAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var pending = StartStatus();
        pending["startupComplete"] = false;
        pending["readerInitializing"] = true;
        using var wire = new Duplex(Frame(Rpc(1, StartHello())) + Frame(Rpc(2, pending)) + Frame(Rpc(3, StartStatus())));
        var observed = await OfficialBridgeProtocol.ObserveStartupAsync(wire, "2.3.0", limit.Token);
        Require(observed.IdleStatusObserved && observed.ApprovalCapabilitiesObserved);
        Require(!observed.ProductiveBridgeApproved && !observed.ProductiveWritingApproved);
        var frames = Encoding.UTF8.GetString(wire.Sent.ToArray()).Split("Content-Length: ", StringSplitOptions.RemoveEmptyEntries);
        Require(frames.Length == 3);
        for (int i = 0; i < frames.Length; i++)
        {
            using var request = JsonDocument.Parse(frames[i].Split("\r\n\r\n")[1]);
            var call = request.RootElement;
            Require(call.GetProperty("id").GetInt32() == i + 1);
            Require(call.GetProperty("method").GetString() == (i == 0 ? "hello" : "getStatus"));
            var argument = call.GetProperty("params")[0];
            Require(i == 0 ? argument.GetProperty("events").GetArrayLength() == 0 : !argument.EnumerateObject().Any());
        }

        foreach (var corrupt in new Action<JsonObject, JsonObject>[]
        {
            (hello, _) => hello["appVersion"] = "2.1.1", (hello, _) => hello["appVersion"] = "2.3.0.0",
            (hello, _) => hello["appVersion"] = "2.1.0", (hello, _) => hello.Remove("appVersion"),
            (hello, _) => hello["capabilities"]!.AsArray().RemoveAt(Capabilities.Length - 1),
            (_, x) => x["instanceId"] = "unrelated", (_, x) => x["lastResultSeq"] = 1,
            (_, x) => x["isRunning"] = true, (_, x) => x["activeRun"] = new JsonObject(),
            (_, x) => x["autoMode"]!["enabled"] = true, (_, x) => x["autoMode"]!["pendingPresenceId"] = "other",
            (_, x) => x["project"]!["loaded"] = true, (_, x) => x["project"]!["taskCount"] = 1,
            (_, x) => x["project"]!["path"] = "hidden-path", (_, x) => x["project"]!["revision"] = "hidden-revision",
            (_, x) => x["reader"]!["hasCard"] = true, (_, x) => x["reader"]!["state"] = "ready",
            (_, x) => x["reader"]!["state"] = "unknown", (_, x) => x["reader"]!["credentials"]!.AsArray().Add("hidden-card"),
            (_, x) => x.Remove("reader"), (_, x) => x.Remove("project")
        })
        {
            var hello = StartHello();
            var state = StartStatus();
            corrupt(hello, state);
            using var failed = new Duplex(Frame(Rpc(1, hello)) + Frame(Rpc(2, state)));
            try
            {
                await OfficialBridgeProtocol.ObserveStartupAsync(failed, "2.3.0", limit.Token);
                throw new Exception("Invalid fresh host accepted.");
            }
            catch (InvalidDataException ex) { Require(!ex.ToString().Contains("hidden-", StringComparison.Ordinal)); }
        }

        using var cancelled = new CancellationTokenSource();
        using var stalled = new Duplex(Frame(Rpc(1, StartHello())) + Frame(Rpc(2, pending)));
        var reading = OfficialBridgeProtocol.ObserveStartupAsync(stalled, "2.3.0", cancelled.Token);
        cancelled.Cancel();
        try { await reading; throw new Exception("Cancelled probe accepted."); }
        catch (OperationCanceledException) { }
    }

    internal static void StartupProcess()
    {
        if (OperatingSystem.IsWindows()) VerifyStartupProcessAsync().GetAwaiter().GetResult();
    }

    [SupportedOSPlatform("windows")]
    private static async Task VerifyStartupProcessAsync()
    {
        try
        {
            await OfficialBridgeInspector.CheckStartupAsync(confirmedNoReaderOrProject: false);
            throw new Exception("Missing confirmation accepted.");
        }
        catch (InvalidOperationException failure) { Require(failure.Message.Contains("abziehen", StringComparison.Ordinal)); }

        var image = Environment.ProcessPath!;
        var options = OfficialBridgeInspector.StartupOptions(image);
        Require(options.FileName == image && options.WorkingDirectory == Path.GetDirectoryName(image));
        Require(!options.UseShellExecute && options.WindowStyle == ProcessWindowStyle.Normal);
        Require(options.Arguments.Length == 0 && options.ArgumentList.SequenceEqual(new[] { "EXTERNALCONTROL=1" }));
        Require(!options.Environment.Keys.Any(key => key.StartsWith("DOTNET_", StringComparison.OrdinalIgnoreCase) ||
            key.StartsWith("SIEENCODE_", StringComparison.OrdinalIgnoreCase)));

        string suffix = Guid.NewGuid().ToString("N");
        string pipe = "SieEncode.OriginalLab." + suffix;
        var start = new ProcessStartInfo(image) { UseShellExecute = false, CreateNoWindow = true };
        if (string.Equals(Path.GetFileNameWithoutExtension(image), "dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(OfficialBridgeTests).Assembly.Location);
        start.ArgumentList.Add("official-start-lab");
        start.ArgumentList.Add(suffix);
        using var child = Process.Start(start) ?? throw new InvalidOperationException();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(18));
        try
        {
            var observed = await OfficialBridgeInspector.CheckStartedPeerAsync(child, image, pipe, limit.Token);
            Require(observed.IdleStatusObserved && observed.ApprovalCapabilitiesObserved);
            await child.WaitForExitAsync(limit.Token);
            Require(child.ExitCode == 0);
            try
            {
                await OfficialBridgeInspector.CheckStartedPeerAsync(child, image, pipe, limit.Token);
                throw new Exception("Exited host accepted.");
            }
            catch (InvalidDataException) { }
        }
        finally
        {
            if (!child.HasExited)
            {
                child.Kill();
                await child.WaitForExitAsync();
            }
        }
    }

    [SupportedOSPlatform("windows")]
    internal static async Task<int> ServeStartupAsync(string suffix)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var token = limit.Token;
        using var server = new NamedPipeServerStream("SieEncode.OriginalLab." + suffix, PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await server.WaitForConnectionAsync(token);
        foreach (int id in new[] { 1, 2, 3 })
        {
            using var frame = await OfficialBridgeProtocol.ReadAsync(server, 65536, token);
            var call = frame.RootElement;
            Require(call.GetProperty("id").GetInt32() == id);
            Require(call.GetProperty("method").GetString() == (id == 1 ? "hello" : "getStatus"));
            var reply = id == 1 ? StartHello() : StartStatus();
            if (id == 2) reply["readerInitializing"] = true;
            await OfficialBridgeProtocol.WriteAsync(server, Encoding.UTF8.GetBytes(Rpc(id, reply)), token);
        }
        Require(await server.ReadAsync(new byte[1], token) == 0);
        return 0;
    }
}
