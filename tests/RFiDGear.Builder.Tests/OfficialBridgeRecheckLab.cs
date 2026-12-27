using System.Runtime.Versioning;
using RFiDGear.Builder.Runtime;

internal static partial class OfficialBridgeLab
{
    // Synchronize only the simulated reader and its manually driven clock. A lab
    // signal is never accepted as removal, presence, identity or authorization.
    [SupportedOSPlatform("windows")]
    private static void WaitForFixture(string pipe, CancellationToken token)
    {
        using var ready = EventWaitHandle.OpenExisting(@"Local\" + pipe + ".fixture");
        Require(WaitHandle.WaitAny([ready, token.WaitHandle], 10000) == 0);
    }

    [SupportedOSPlatform("windows")]
    private static async Task RecheckAsync(OfficialBridgeRecheck proof, string pipe, OfficialBridgePeer peer, string scenario,
        string path, Func<string> digest, string receipt, OfficialBridgeVaultLab vault, byte[] key,
        Action<string> stage, CancellationToken token)
    {
        WaitForFixture(pipe, token);
        await OfficialBridgeInspector.WithPeerAsync(pipe, peer, async (channel, ct) =>
        {
            stage("second-hello");
            var session = await OfficialBridgeProtocol.OpenCardLabAsync(channel, ct);
            Require(session.Status.IdleStatusObserved && session.Status.ApprovalCapabilitiesObserved);
            var rpc = new Client(channel, session, ct);
            stage("empty-scan");
            var empty = await rpc.CallAsync("scanReader", new { });
            if (scenario == "recheck-held")
            {
                Require(empty.GetProperty("reader").GetProperty("hasCard").GetBoolean());
                try { proof.ObserveRemoval(session, digest(), empty); }
                catch (InvalidDataException) { return false; }
                throw new InvalidDataException();
            }
            proof.ObserveRemoval(session, digest(), empty);

            stage("reapply");
            WaitForFixture(pipe, ct);
            var loaded = await rpc.CallAsync("loadProject", new { path });
            var scan = await rpc.CallAsync("scanReader", new { });
            var provider = await rpc.CallAsync("registerKeyProvider", new { ownRunsOnly = true });
            stage("second-correlate");
            OfficialBridgeCheckRun job;
            try { job = proof.Prepare(session, digest(), loaded, scan, provider); }
            catch (InvalidDataException) when (scenario == "recheck-other")
            {
                Require(scan.GetProperty("reader").GetProperty("credentials")[0].GetProperty("uid").GetString() == "01020304050608");
                return false;
            }
            Require(scenario != "recheck-other");
            SaveReceipt(receipt, job);
            var second = scenario switch
            {
                "recheck-match" => "auto-library",
                "recheck-different" => "auto-different",
                "recheck-revoked" => "auto-revoked-before-approval",
                _ => throw new InvalidDataException()
            };
            await rpc.CheckCardAsync(job, second, digest, receipt, vault, key, step => stage("second-" + step));
            return true;
        }, token);
    }
}
