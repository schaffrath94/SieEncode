using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using RFiDGear.Builder.RfPrj;
using RFiDGear.Builder.Runtime;

internal static partial class OfficialBridgeRunTests
{
    internal static void MultipleApplications()
    {
        var folder = Directory.CreateTempSubdirectory("SieEncode-Application-Scope-");
        var firstKey = new byte[16];
        var secondKey = new byte[16];
        var wideKey = new byte[24];
        try
        {
            using var vault = new OfficialBridgeVaultLab(folder.FullName, multiple: true);
            var plan = vault.Plan;
            var checks = plan.Checks;
            Require(checks.Count == 13 && checks.Select(c => c.Reference).Distinct().Count() == 13);
            Require(checks.Where(c => c.FileNumber == 3).Select(c => c.ApplicationId)
                .SequenceEqual(["010203", "040506", "0A0B0C", "000003"]));
            Require(vault.Supply(checks[0], firstKey, false) && vault.Supply(checks[3], secondKey, false));
            Require(!firstKey.SequenceEqual(secondKey));
            Require(vault.Supply(checks[7], wideKey, false));
            Require(!vault.Supply(checks[7], secondKey, false) && secondKey.All(b => b == 0));
            Require(!vault.Supply(checks[0] with { ApplicationId = checks[3].ApplicationId }, firstKey, false) &&
                firstKey.All(b => b == 0));
            Require(!vault.Supply(checks[0] with { Reference = checks[3].Reference }, firstKey, false));

            OfficialBridgeCheckRun Started()
            {
                var job = Prepare(plan: plan);
                job.ConfirmStart(Json(Start(job)));
                return job;
            }

            var run = Started();
            var inbox = new OfficialBridgeLab.KeyInbox(checks.Count);
            JsonElement Envelope(int id, int index) => Json(Object(new
                { jsonrpc = "2.0", id, method = "resolveKey", @params = new[] { Callback(run, index) } }));
            for (int i = 0; i < checks.Count; i++)
            {
                inbox.Hold(Envelope(i, i));
                Require(inbox.TryTake(out var query));
                Require(run.TryConfirmRequest(Session, Digest, query.GetProperty("params")[0], check =>
                    vault.Supply(check, check.Algorithm == "DF_KEY_3K3DES" ? wideKey : firstKey, false)));
            }
            Reject(() => inbox.Hold(Envelope(14, 0)));
            Require(inbox.Count == checks.Count && !inbox.TryTake(out _));
            var success = OfficialBridgeReadback.Assess(run, Instance, Digest, Json(Lookup(run)));
            Require(success.Verdict == BridgeCheckVerdict.Matched && success.Tasks.Count == 13 &&
                success.Tasks.Count(x => x.Fields.Count == 7) == 5);

            foreach (var field in new[] { "applicationId", "reference", "taskIndex", "algorithm" })
            {
                var switched = Started();
                for (int i = 0; i < 3; i++)
                    Require(switched.TryConfirmRequest(Session, Digest, Json(Callback(switched, i)), _ => true));
                var request = Callback(switched, 3);
                request[field] = Callback(switched, field == "algorithm" ? 7 : 0)[field]!.DeepClone();
                Require(!switched.TryConfirmRequest(Session, Digest, Json(request), _ => throw new Exception("Wrong slot.")));
                Require(switched.RequestsClosed && switched.ConfirmedRequests == 3);
            }

            var swapped = Started();
            for (int i = 0; i < checks.Count; i++)
                Require(swapped.TryConfirmRequest(Session, Digest, Json(Callback(swapped, i)), _ => true));
            var evidence = Lookup(swapped);
            var tasks = evidence["result"]!["taskOutcomes"]!;
            tasks[6]!["verificationDetails"] = tasks[3]!["verificationDetails"]!.DeepClone();
            var refused = OfficialBridgeReadback.Assess(swapped, Instance, Digest, Json(evidence));
            Require(refused.Verdict == BridgeCheckVerdict.Unconfirmed && refused.Tasks.Count == 0);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(firstKey);
            CryptographicOperations.ZeroMemory(secondKey);
            CryptographicOperations.ZeroMemory(wideKey);
            folder.Delete(recursive: true);
        }
    }

    internal static void Comparisons()
    {
        static JsonObject Failure(OfficialBridgeCheckRun job, string error)
        {
            var lookup = Lookup(job);
            var outcome = lookup["result"]!;
            outcome["status"] = "failure";
            outcome["failedTasks"] = 1;
            var file = outcome["taskOutcomes"]![3]!;
            file["isSuccess"] = false;
            file["normalizedErrorCode"] = error;
            if (error == "IsNotTrue")
            {
                var detail = file["verificationDetails"]!;
                detail["overallMatch"] = false;
                detail["unused"] = "do-not-export";
                var size = detail["checks"]![1]!;
                size["result"] = "mismatch";
                size["actual"] = 80;
            }
            else file.AsObject().Remove("verificationDetails");
            return lookup;
        }

        var run = WithKeys();
        var result = OfficialBridgeReadback.Assess(run, Instance, Digest, Json(Failure(run, "IsNotTrue")));
        var diff = result.Tasks.Single(row => row.Verdict == BridgeCheckVerdict.Different);
        Require(result.Verdict == BridgeCheckVerdict.Different && result.Tasks.Count == 3 &&
            diff is { ApplicationId: "010203", FileNumber: 3, TaskIndex: 30, TaskType: "CheckFileSettings" } &&
            diff.Fields.Count == 7 && diff.Fields.Single(f => f.Expected != f.Actual) == new BridgeFieldComparison("fileSize", 79, 80));
        var serialized = JsonSerializer.Serialize(result);
        foreach (var value in new[] { "do-not-export", Project, run.RequestId, RunId, Instance, run.CardUid, run.Checks[2].Reference })
            Require(!serialized.Contains(value, StringComparison.Ordinal));

        foreach (var (error, expected) in new[]
        {
            ("AuthFailure", BridgeCheckVerdict.AuthenticationRejected), ("PermissionDenied", BridgeCheckVerdict.AccessDenied),
            ("TransportError", BridgeCheckVerdict.TransportError), ("KeyUnavailable", BridgeCheckVerdict.KeyUnavailable)
        })
        {
            var job = WithKeys();
            var failed = Json(Failure(job, error));
            var report = OfficialBridgeReadback.Assess(job, Instance, Digest, failed);
            Require(report.Verdict == expected && report.Tasks[2].Fields.Count == 0);
            Require(OfficialBridgeReadback.Evaluate(job, Instance, Digest, failed) == BridgeCheckVerdict.Unconfirmed);
            var early = Admit();
            var premature = OfficialBridgeReadback.Assess(early, Instance, Digest, Json(Failure(early, error)));
            Require(premature.Verdict == BridgeCheckVerdict.Unconfirmed && premature.Tasks.Count == 0);
        }

        var changed = Prepare(plan: OfficialBridgeLab.Project());
        changed.ConfirmStart(Json(Start(changed)));
        TaskXml.Set(changed.Plan.Project.Tasks[1], "AppNumberCurrent", "0x000003");
        Require(!changed.TryConfirmRequest(Session, Digest, Json(Callback(changed)), _ => throw new Exception("Stale plan.")));
        var late = Prepare(plan: OfficialBridgeLab.Project());
        late.ConfirmStart(Json(Start(late)));
        for (int i = 0; i < late.Checks.Count; i++)
            Require(late.TryConfirmRequest(Session, Digest, Json(Callback(late, i)), _ => true));
        TaskXml.Set(late.Plan.Project.Tasks[3], "FileNumberCurrent", 4);
        Require(OfficialBridgeReadback.Evaluate(late, Instance, Digest, Json(Lookup(late))) == BridgeCheckVerdict.Unconfirmed);
    }
}
