using System.Text.Json;
using RFiDGear.Builder.Runtime;

internal static partial class OfficialBridgeLab
{
    // Private GUID pipe, simulated reader and temporary vault only. The client
    // disconnects at the end of one presentation, never stops somebody else's mode.
    private sealed partial class Client
    {
        internal async Task<OfficialBridgeRecheck?> CheckCardAsync(OfficialBridgeCheckRun job, string scenario, Func<string> digest,
            string receipt, OfficialBridgeVaultLab vault, Action<string> stage)
        {
            var card = job.Card ?? throw new InvalidDataException();
            var callbacks = new KeyInbox(job.Checks.Count, card);

            async Task FlushAsync()
            {
                if (callbacks.TryTake(out var callback))
                    await AnswerAsync(callback, query => Resolve(job, digest(), query, vault, scenario));
            }

            // Only one call in flight. A resolveKey callback can overtake both
            // the approval reply and cardPresentationEnded. Hold at most one.
            async Task<JsonElement> ReceiveAsync(int? responseId)
            {
                using var packet = await OfficialBridgeProtocol.ReadAsync(channel, session.MessageLimit, token);
                var body = packet.RootElement;
                if (!body.TryGetProperty("method", out var method))
                    return OfficialBridgeProtocol.Result(packet, responseId ?? throw new InvalidDataException()).Clone();
                if (method.GetString() == "resolveKey")
                {
                    callbacks.Hold(body);
                }
                else card.Observe(body);
                await FlushAsync();
                return default;
            }

            async Task<JsonElement> RequestAsync(string method, object arguments)
            {
                if (method is not ("startAutoMode" or "getStatus" or "approveCard" or "listRunResults"))
                    throw new InvalidOperationException();
                int id = ++sequence;
                var bytes = JsonSerializer.SerializeToUtf8Bytes(new { jsonrpc = "2.0", id, method, @params = new[] { arguments } });
                Require(bytes.Length <= session.MessageLimit);
                await OfficialBridgeProtocol.WriteAsync(channel, bytes, token);
                while (true)
                {
                    var reply = await ReceiveAsync(id);
                    if (reply.ValueKind != JsonValueKind.Undefined) return reply;
                }
            }

            stage("start-mode");
            card.ConfirmStart(await RequestAsync("startAutoMode", new
            {
                requireApproval = true, stopOnDisconnect = true, approvalTimeoutMs = OfficialBridgeCardApproval.TimeoutMs
            }));
            stage("presentation");
            while (card.PresenceId is null) await ReceiveAsync(null);
            stage("pending");
            var status = await RequestAsync("getStatus", new { });
            Require(status.GetProperty("autoMode").GetProperty("pendingPresenceId").GetString() == card.PresenceId &&
                card.EndReason is null && !card.DecisionSent && callbacks.Count == 0);
            if (scenario == "auto-disconnect") return null; // Closing the owning pipe must stop this pending mode.
            if (scenario == "auto-expired")
            {
                while (card.EndReason is null) await ReceiveAsync(null);
                Require(card.EndReason == "expired" && !card.DecisionSent && !card.CanSupply && callbacks.Count == 0);
                return null;
            }

            bool CheckAuthority()
            {
                if (!vault.CanApprove()) return false;
                using var file = new FileStream(receipt + ".presence", FileMode.CreateNew, FileAccess.Write, FileShare.None);
                JsonSerializer.Serialize(file, new { job.RequestId, job.Instance, job.Revision, job.ArchiveSha256, card.PresenceId });
                file.Flush(flushToDisk: true);
                return true;
            }
            if (scenario == "auto-revoked-before-approval") vault.Revoke();
            try { card.Authorize(session, digest(), status, CheckAuthority, TimeProvider.System); }
            catch (InvalidDataException) when (scenario == "auto-revoked-before-approval" && vault.RefusedAfterUpdate)
            {
                Require(!card.DecisionSent && !card.CanSupply && callbacks.Count == 0 && !File.Exists(receipt + ".presence"));
                return null;
            }
            Require(scenario != "auto-revoked-before-approval");
            stage("approval");
            card.ConfirmDecision(await RequestAsync("approveCard", new
                { presenceId = card.PresenceId, expectProjectRevision = job.Revision, variables = RunVariables(job, scenario) }));
            await FlushAsync();
            stage("admission");
            while (card.EndReason is null) await ReceiveAsync(null);
            Require(card.EndReason == "approved");
            stage("completion");
            while (!card.Completed) await ReceiveAsync(null);
            Require(!callbacks.Pending);
            if (scenario == "auto-swapped")
                while (!card.Aborted) await ReceiveAsync(null);
            stage("log");
            var log = await RequestAsync("listRunResults", new { afterResultSeq = card.AfterResultSeq, limit = 2 });
            if (scenario == "first-read")
                return OfficialBridgeRecheck.Begin(job, session, digest(), log);
            var report = OfficialBridgeReadback.AssessCard(job, session, digest(), log);
            if (scenario is "auto-picc" or "auto-picc-revoked")
            {
                RequirePicc(job, scenario, vault, callbacks.Count, report);
                return null;
            }
            if (scenario is "auto-multi" or "auto-multi-different" or "auto-multi-revoked")
            {
                RequireMulti(job, scenario, vault, callbacks.Count, report);
                return null;
            }
            var verdict = report.Verdict;
            stage("card-verdict");
            switch (scenario)
            {
                case "auto-library": Require(verdict == BridgeCheckVerdict.Matched); break;
                case "auto-different": Require(verdict == BridgeCheckVerdict.Different); break;
                case "auto-swapped": Require(job.ConfirmedRequests == 0 && callbacks.Count == 0 && verdict == BridgeCheckVerdict.Unconfirmed); break;
                case "auto-uid-wrong":
                case "auto-uid-missing":
                    Require(job.ConfirmedRequests == 0 && callbacks.Count == 0 && verdict == BridgeCheckVerdict.Unconfirmed);
                    RequireBlockedUid(log.GetProperty("results")[0], job.TaskCount);
                    break;
                case "auto-revoked":
                    Require(vault.RefusedAfterUpdate && job.ConfirmedRequests == 1 &&
                        verdict is BridgeCheckVerdict.KeyUnavailable or BridgeCheckVerdict.Unconfirmed);
                    RequireKeyRefusalFromResult(log.GetProperty("results")[0]);
                    break;
                default: throw new InvalidDataException();
            }
            return null;
        }
    }
}
