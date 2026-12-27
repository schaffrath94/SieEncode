using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using RFiDGear.Builder.Runtime;

internal static partial class OfficialBridgeTests
{
    private static readonly string[] Capabilities =
    [
        "session", "status", "project.load", "project.revision", "execution.run",
        "execution.resultLookup", "execution.journal", "reader.scan", "keys.provider",
        "keys.context", "execution.verificationDetails", "autoMode", "events.autoMode",
        "autoMode.approval", "execution.resultLog"
    ];

    private static void Require(bool ok)
    {
        if (!ok) throw new Exception("Unexpected external bridge status.");
    }

    private static JsonObject Hello() => JsonSerializer.SerializeToNode(new
    {
        product = "RFiDGear", instanceId = "hidden-host-id", sessionId = "hidden-session-id",
        protocol = new { major = 1, minor = 2 }, events = Array.Empty<string>(), limits = new { maxMessageBytes = 1048576 },
        capabilities = Capabilities.Append("hidden.future.field").ToArray()
    })!.AsObject();

    private static JsonObject Status() => JsonSerializer.SerializeToNode(new
    {
        instanceId = "hidden-host-id", startupComplete = true, readerInitializing = false, stale = false,
        uiResponsive = true, isRunning = false, autoMode = new { enabled = false },
        reader = new { credentials = new[] { new { uid = "hidden-card-id" } } },
        project = new { path = "hidden-path", revision = "hidden-revision" }, extra = "hidden-data"
    })!.AsObject();

    private static string Rpc(int id, JsonObject result) => JsonSerializer.Serialize(new { jsonrpc = "2.0", id, result });
    private static string Frame(string body) => $"Content-Length: {Encoding.UTF8.GetByteCount(body)}\r\n\r\n{body}";

    // Deliberately fragment responses. Record only the two requests sent by the client.
    private sealed class Duplex(string replies) : MemoryStream(Encoding.UTF8.GetBytes(replies))
    {
        public readonly MemoryStream Sent = new();
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default) =>
            base.ReadAsync(buffer[..Math.Min(buffer.Length, 7)], token);
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken token = default) =>
            Sent.WriteAsync(buffer, token);
    }

    private static OfficialBridgeObservation Read(string raw)
    {
        using var wire = new Duplex(raw);
        var observation = OfficialBridgeProtocol.ObserveAsync(wire, CancellationToken.None).GetAwaiter().GetResult();
        var sent = Encoding.UTF8.GetString(wire.Sent.ToArray());
        var frames = sent.Split("Content-Length: ", StringSplitOptions.RemoveEmptyEntries);
        Require(frames.Length == 2);
        for (int i = 0; i < frames.Length; i++)
        {
            var pair = frames[i].Split("\r\n\r\n");
            Require(pair.Length == 2 && int.Parse(pair[0]) == Encoding.UTF8.GetByteCount(pair[1]));
            using var body = JsonDocument.Parse(pair[1]);
            var root = body.RootElement;
            Require(root.GetProperty("method").GetString() == (i == 0 ? "hello" : "getStatus"));
            var request = root.GetProperty("params").EnumerateArray().Single();
            Require(i == 0 ? request.GetProperty("events").GetArrayLength() == 0 : !request.EnumerateObject().Any());
        }
        Require(!observation.ProductiveBridgeApproved && !observation.ProductiveWritingApproved);
        Require(!JsonSerializer.Serialize(observation).Contains("hidden", StringComparison.Ordinal));
        return observation;
    }

    private static void Reject(string raw)
    {
        try { _ = Read(raw); }
        catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException)
        {
            Require(!ex.Message.Contains("hidden", StringComparison.Ordinal));
            return;
        }
        throw new Exception("Malformed external status accepted.");
    }

    public static void Verify()
    {
        var hello = Frame(Rpc(1, Hello()));
        var status = Frame(Rpc(2, Status()));
        var ok = Read(hello + status);
        var subscribed = Hello();
        string[] events = ["autoModeChanged", "cardPresented", "cardPresentationEnded", "autoRunCompleted"];
        subscribed["events"] = JsonSerializer.SerializeToNode(events);
        using (var wire = new Duplex(Frame(Rpc(1, subscribed)) + status))
        {
            var session = OfficialBridgeProtocol.OpenCardLabAsync(wire, CancellationToken.None).GetAwaiter().GetResult();
            Require(session.CardApproval && session.Status.ApprovalCapabilitiesObserved);
        }
        foreach (var missing in events)
        {
            subscribed["events"] = JsonSerializer.SerializeToNode(events.Select(e => e == missing ? "other" : e));
            using var wire = new Duplex(Frame(Rpc(1, subscribed)) + status);
            try
            {
                _ = OfficialBridgeProtocol.OpenCardLabAsync(wire, CancellationToken.None).GetAwaiter().GetResult();
                throw new Exception("Incomplete event subscription accepted.");
            }
            catch (InvalidDataException) { }
        }
        Require(ok.IdleStatusObserved && ok.RequiredCapabilitiesObserved && ok.ApprovalCapabilitiesObserved);
        foreach (var name in Capabilities)
        {
            var partial = Hello();
            partial["capabilities"] = JsonSerializer.SerializeToNode(Capabilities.Where(x => x != name));
            var input = Frame(Rpc(1, partial)) + status;
            if (name is "session" or "status") { Reject(input); continue; }
            var observation = Read(input);
            Require(!observation.ApprovalCapabilitiesObserved);
            Require(observation.MissingCapabilities.Concat(observation.MissingApprovalCapabilities).Single() == name);
            Require(observation.RequiredCapabilitiesObserved == observation.MissingApprovalCapabilities.Contains(name));
        }
        foreach (var field in new[] { "startupComplete", "readerInitializing", "uiResponsive", "stale", "isRunning" })
        {
            var busy = Status();
            busy[field] = !busy[field]!.GetValue<bool>();
            Require(!Read(hello + Frame(Rpc(2, busy))).IdleStatusObserved);
            busy.Remove(field);
            Reject(hello + Frame(Rpc(2, busy)));
        }
        foreach (var change in new Action<JsonObject>[]
        {
            s => s["autoMode"]!["enabled"] = true,
            s => s["autoMode"]!["pendingPresenceId"] = "hidden-presentation",
            s => s["activeRun"] = new JsonObject { ["requestId"] = "hidden-run" }
        })
        {
            var state = Status();
            change(state);
            Require(!Read(hello + Frame(Rpc(2, state))).IdleStatusObserved);
        }
        foreach (var change in new Action<JsonObject>[]
        {
            h => h["protocol"]!["major"] = 2, h => h["sessionId"] = "",
            h => h["events"] = new JsonArray("cardPresented"),
            h => h["capabilities"]!.AsArray().Add("session"), h => h["product"] = "hidden-other-host",
            h => h["limits"]!["maxMessageBytes"] = 12, h => h.Remove("instanceId")
        })
        {
            var broken = Hello();
            change(broken);
            Reject(Frame(Rpc(1, broken)) + status);
        }
        var changed = Status();
        changed["instanceId"] = "hidden-different";
        Reject(hello + Frame(Rpc(2, changed)));
        Reject(hello + Frame(Rpc(1, Status())));
        Reject(hello + Frame(Rpc(2, Status()).Replace("\"stale\":false", "\"stale\":true,\"stale\":false")));
        Reject(hello + Frame(Rpc(2, Status()).Replace("\"result\":", "\"error\":{},\"result\":")));
        Reject(hello + Frame("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"resolveKey\"}"));
        Reject(hello + Frame("hidden-non-json"));
        Reject(hello + status[..^1]);
        Reject("Content-Length: 1048577\r\n\r\n");
        Reject("Content-Length: 1\r\n" + hello + status);
        Reject(new string('x', 2049));
        if (OperatingSystem.IsWindows()) CheckPeerAsync().GetAwaiter().GetResult();
    }

    [SupportedOSPlatform("windows")]
    private static async Task CheckPeerAsync()
    {
        // Incomplete or older installations fail locally. Give the component,
        // never the user's path. These placeholders must never reach the pipe.
        var lab = Directory.CreateTempSubdirectory("SieEncode-Components-");
        try
        {
            string image = Path.Combine(lab.FullName, "RFiDGear.exe");
            File.WriteAllBytes(image, [1]);
            foreach (string component in new[] { "RFiDGear.dll", "RFiDGear.Bridge.Contracts.dll" })
            {
                try { await OfficialBridgeInspector.InspectAsync(image); throw new Exception("Incomplete bridge accepted."); }
                catch (InvalidOperationException failure)
                {
                    Require(failure.Message.Contains(component, StringComparison.Ordinal));
                    Require(!failure.Message.Contains(lab.Name, StringComparison.OrdinalIgnoreCase));
                }
                File.WriteAllBytes(Path.Combine(lab.FullName, component), [1]);
            }
        }
        finally { lab.Delete(recursive: true); }

        // The wrong image must be refused before even sending the handshake.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        string name = "SieEncode.OriginalLab." + Guid.NewGuid().ToString("N");
        using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        // A fast rejection can close the client before Windows has armed ConnectNamedPipe.
        // Listen first so that both the rejection and zero-byte read are actually observed.
        var accepting = server.WaitForConnectionAsync(timeout.Token);
        var client = OfficialBridgeInspector.ObserveEndpointAsync(name, "different.exe", timeout.Token);
        await accepting;
        try { await client; throw new Exception("Wrong pipe peer accepted."); }
        catch (InvalidDataException) { }
        Require(await server.ReadAsync(new byte[1], timeout.Token) == 0);
        server.Disconnect();

        // Even a matched server cannot stall the caller indefinitely.
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        accepting = server.WaitForConnectionAsync(timeout.Token);
        var stopped = OfficialBridgeInspector.ObserveEndpointAsync(name, Environment.ProcessPath!, linked.Token);
        await accepting;
        Require(await server.ReadAsync(new byte[1], timeout.Token) == 1);
        linked.Cancel();
        try { await stopped.WaitAsync(timeout.Token); throw new Exception("Missing cancellation."); }
        catch (OperationCanceledException) when (!timeout.IsCancellationRequested) { }
    }
}
