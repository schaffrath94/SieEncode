using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Text;
using RFiDGear.Builder.Runtime;

internal static partial class OfficialBridgeTests
{
    internal static void PeerIdentity()
    {
        if (OperatingSystem.IsWindows()) LaunchedPeerAsync().GetAwaiter().GetResult();
    }

    // The test executable can only serve two fixed synthetic status frames on
    // a private test pipe. It never opens a project, device or application.
    [SupportedOSPlatform("windows")]
    internal static async Task<int> ServePeerAsync(string suffix)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var token = limit.Token;
        using var pipe = new NamedPipeServerStream("SieEncode.OriginalLab." + suffix, PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        async Task AcceptAsync()
        {
            var waiting = pipe.WaitForConnectionAsync(token);
            Console.WriteLine("ready");
            await waiting;
        }
        for (int i = 0; i < 3; i++)
        {
            await AcceptAsync();
            Require(await pipe.ReadAsync(new byte[1], token) == 0);
            pipe.Disconnect();
        }
        await AcceptAsync();
        foreach (int id in new[] { 1, 2 })
        {
            using var request = await OfficialBridgeProtocol.ReadAsync(pipe, 65536, token);
            var body = request.RootElement;
            Require(body.GetProperty("id").GetInt32() == id);
            Require(body.GetProperty("method").GetString() == (id == 1 ? "hello" : "getStatus"));
            await OfficialBridgeProtocol.WriteAsync(pipe, Encoding.UTF8.GetBytes(Rpc(id, id == 1 ? Hello() : Status())), token);
        }
        Require(await pipe.ReadAsync(new byte[1], token) == 0);
        return 0;
    }

    [SupportedOSPlatform("windows")]
    private static async Task LaunchedPeerAsync()
    {
        string suffix = Guid.NewGuid().ToString("N");
        string pipe = "SieEncode.OriginalLab." + suffix;
        var image = Environment.ProcessPath ?? throw new InvalidOperationException();
        var options = new ProcessStartInfo(image)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        if (string.Equals(Path.GetFileNameWithoutExtension(image), "dotnet", StringComparison.OrdinalIgnoreCase))
            options.ArgumentList.Add(typeof(OfficialBridgeTests).Assembly.Location);
        options.ArgumentList.Add("official-peer-lab");
        options.ArgumentList.Add(suffix);
        using var child = Process.Start(options) ?? throw new InvalidOperationException();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        try
        {
            async Task ReadyAsync()
            {
                if (await child.StandardOutput.ReadLineAsync(limit.Token) == "ready") return;
                await child.WaitForExitAsync(limit.Token);
                throw new InvalidOperationException($"Synthetic bridge exited before accepting a connection ({child.ExitCode}).");
            }
            var owner = new OfficialBridgePeer(image, child.Id, child.StartTime.ToUniversalTime().Ticks);
            foreach (var other in new[]
            {
                owner with { ProcessId = Environment.ProcessId },
                owner with { StartedUtcTicks = owner.StartedUtcTicks - 1 },
                owner with { Image = Path.ChangeExtension(image, ".other.exe") }
            })
            {
                try
                {
                    await ReadyAsync();
                    await OfficialBridgeInspector.WithPeerAsync(pipe, other, OfficialBridgeProtocol.ObserveAsync, limit.Token);
                    throw new Exception("Unrelated bridge accepted.");
                }
                catch (InvalidDataException) { }
            }
            await ReadyAsync();
            var status = await OfficialBridgeInspector.WithPeerAsync(pipe, owner, OfficialBridgeProtocol.ObserveAsync, limit.Token);
            Require(status.IdleStatusObserved && status.ApprovalCapabilitiesObserved && !status.ProductiveBridgeApproved);
            await child.WaitForExitAsync(limit.Token);
            Require(child.ExitCode == 0);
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
}
