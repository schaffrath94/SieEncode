using System.Text.Json.Nodes;
using System.Xml.Linq;
using RFiDGear.Builder.RfPrj;
using RFiDGear.Builder.Runtime;

internal static partial class OfficialBridgeRunTests
{
    internal static void TaskCorrelation()
    {
        const string artifact = "Synthetic_Kodierung.rfPrj";
        var bindings = new OfficialTaskBinding[]
        {
            new(40, "ApplicationKeyChangeover", "desfire.app.current", "DF_KEY_AES", "job/" + Guid.NewGuid().ToString("N"),
                artifact, 0x010203, 0, "authenticate"),
            new(40, "ApplicationKeyChangeover", "desfire.app.old", "DF_KEY_AES", "job/" + Guid.NewGuid().ToString("N"),
                artifact, 0x010203, 1, "changeKeyCurrent"),
            new(40, "ApplicationKeyChangeover", "desfire.app.new", "DF_KEY_AES", "job/" + Guid.NewGuid().ToString("N"),
                artifact, 0x010203, 1, "changeKeyNew")
        };

        OfficialBridgeTaskRun Create(OfficialTaskBinding[]? expected = null, bool admit = true,
            OfficialBridgeReadFile? file = null)
        {
            var job = new OfficialBridgeTaskRun(Session, expected ?? bindings, Digest, Project, OfficialBridgeLab.Card,
                OfficialBridgeLab.CardType, Json(Object(new { path = Project, taskCount = 2, revision = Revision })),
                Json(Object(new { reader = new { state = "ready", hasCard = true, credentials = new[]
                    { new { isPrimary = true, uid = OfficialBridgeLab.Card, typeCode = OfficialBridgeLab.CardType } } } })),
                Json(Object(new { providerId = OfficialBridgeCheckPlan.Provider, ownRunsOnly = true })), file);
            if (admit) job.ConfirmStart(Json(Ack(job)));
            return job;
        }
        static JsonObject Ack(OfficialBridgeTaskRun job) =>
            Object(new { requestId = job.RequestId, runId = RunId, state = "running", duplicate = false });

        JsonObject Need(OfficialBridgeTaskRun job, int index)
        {
            var b = bindings[index];
            return Object(new
            {
                source = "bridge", requestId = job.RequestId, runId = RunId, projectRevision = Revision,
                cardUid = OfficialBridgeLab.Card, taskIndex = "40", slotId = b.Slot, reference = b.Reference,
                applicationId = b.ApplicationId, keyNumber = b.KeyNumber, algorithm = "aes128", usage = b.Usage, interactive = false
            });
        }
        OfficialBridgeTaskRun Ready(int count = 3)
        {
            var job = Create();
            for (int i = 0; i < count; i++)
                Require(job.TryConfirmRequest(Session, Digest, Json(Need(job, i)), b => b == bindings[i]));
            return job;
        }

        static JsonObject Terminal(OfficialBridgeTaskRun job)
        {
            var lookup = Lookup(WithKeys());
            var result = lookup["result"]!;
            result["requestId"] = job.RequestId;
            result["totalTasks"] = 2;
            result["resultSeq"] = 7;
            var tasks = result["taskOutcomes"]!.AsArray();
            while (tasks.Count > 2) tasks.RemoveAt(tasks.Count - 1);
            tasks[1]!["projectTaskIndex"] = "40";
            return lookup;
        }
        static void Closed(OfficialBridgeTaskRun job) =>
            Require(job.TakeResult(Session, Digest, Json(Terminal(job)), 6) == BridgeTaskEvidence.Unconfirmed);

        var directory = Directory.CreateTempSubdirectory("SieEncode-Read-Output-");
        try
        {
            string path = Path.Combine(directory.FullName, "read.hex");
            var read = bindings[0] with { TaskType = "ReadData", FileNumber = 3, KeyNumber = 2, Slot = "desfire.read" };
            XNamespace xsi = "http://www.w3.org/2001/XMLSchema-instance";
            var task = new XElement("anyType", new XAttribute(xsi + "type", "MifareDesfireSetupViewModel"),
                new XElement("SelectedTaskType", read.TaskType), new XElement("FileNumberCurrent", read.FileNumber),
                new XElement("SelectedDesfireReadKeyNumber", read.KeyNumber),
                new XElement("SelectedDesfireReadKeyEncryptionType", read.Algorithm),
                new XElement("CurrentTaskIndex", 40), new XElement("AppNumberCurrent", "0x010203"),
                new XElement("FileSizeCurrent", 4), new XElement("DesfireReadDataFilePath", path),
                new XElement("OverwriteReadDataFileOnRead", "true"),
                new XElement("KeyBindings", new XElement("KeyBindingEntry", new XElement("Slot", read.Slot),
                    new XElement("ProviderId", OfficialBridgeCheckPlan.Provider), new XElement("Reference", read.Reference))));
            byte[] wanted = [0x01, 0x02, 0xAB, 0xCD];
            OfficialBridgeReadFile FileCheck() => new(directory.FullName, task, read, path, wanted);
            bool Answer(OfficialBridgeTaskRun job, Action? beforeReply = null)
            {
                var query = Need(job, 0);
                query["slotId"] = read.Slot;
                query["keyNumber"] = read.KeyNumber;
                return job.TryConfirmRequest(Session, Digest, Json(query), _ => { beforeReply?.Invoke(); return true; });
            }
            Reject(() => Create([read]));
            Reject(() => Create(file: FileCheck()));
            Reject(() => new OfficialBridgeReadFile(Path.Combine(directory.FullName, "other"), task, read, path, wanted));
            Reject(() => new OfficialBridgeReadFile(directory.FullName, task, read, path, wanted[..3]));
            Reject(() => new OfficialBridgeReadFile(directory.FullName, task, read with { Reference = "different" }, path, wanted));
            foreach (var change in new[] { read with { FileNumber = 4 }, read with { FileNumber = null },
                read with { Algorithm = "DF_KEY_DES" }, read with { KeyNumber = 1 }, read with { ApplicationId = 0x020304 } })
                Reject(() => new OfficialBridgeReadFile(directory.FullName, task, change, path, wanted));
            var claimed = FileCheck();
            var first = Create([read], file: claimed);
            Reject(() => Create([read], file: claimed));
            var hex = Convert.ToHexString(wanted);
            File.WriteAllText(path, hex);
            Reject(() => FileCheck());
            Require(!Answer(first));
            Closed(first);
            File.Delete(path);
            var race = Create([read], file: FileCheck());
            Require(!Answer(race, () => File.WriteAllText(path, hex)));
            Closed(race);
            File.Delete(path);
            foreach (var (data, expectedState) in new (string?, BridgeTaskEvidence)[]
            {
                (null, BridgeTaskEvidence.Unconfirmed), ("", BridgeTaskEvidence.Unconfirmed),
                (hex[..^2], BridgeTaskEvidence.Unconfirmed), (hex + "00", BridgeTaskEvidence.Unconfirmed),
                (hex + "\n", BridgeTaskEvidence.Unconfirmed), ("01 02 AB CD", BridgeTaskEvidence.Unconfirmed),
                ("0102ABCG", BridgeTaskEvidence.Unconfirmed), ("0102ABCF", BridgeTaskEvidence.ReadbackDifferent),
                (hex, BridgeTaskEvidence.Completed)
            })
            {
                var job = Create([read], file: FileCheck());
                Require(Answer(job));
                if (data is not null) File.WriteAllText(path, data);
                Require(job.TakeResult(Session, Digest, Json(Terminal(job)), 6) == expectedState);
                File.WriteAllText(path, hex);
                Closed(job);
                File.Delete(path);
            }
            var locked = Create([read], file: FileCheck());
            Require(Answer(locked));
            File.WriteAllText(path, hex);
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Closed(locked);
            Closed(locked);
        }
        finally { if (directory.Exists && directory.LinkTarget is null) directory.Delete(recursive: true); }

        var success = Ready();
        var receipt = OfficialBridgeReceipt.Capture(success);
        Require(receipt.Observe(Session, Json(Terminal(success))) == BridgeLookupState.ResultPresent);
        Require(success.TakeResult(Session, Digest, Json(Terminal(success)), 6) == BridgeTaskEvidence.Completed &&
            success.ResultSequence == 7 && success.ConfirmedRequests == 3);
        Closed(success);
        foreach (var first in new[] { "DeleteApplication", "FormatDesfireCard", "Unknown" })
            Reject(() => Create([bindings[0] with { TaskType = first }]));
        Reject(() => Create([]));
        Reject(() => Create([bindings[0], bindings[0]]));
        Reject(() => Create([bindings[0], bindings[1] with { Artifact = "other.rfPrj" }]));
        Reject(() => Create([bindings[0], bindings[1] with { TaskIndex = 41 }]));
        Reject(() => Create([bindings[0] with { TaskIndex = 1 }]));

        var early = Create(admit: false);
        Require(!early.TryConfirmRequest(Session, Digest, Json(Need(early, 0)), _ => true));
        Reject(() => early.ConfirmStart(Json(Ack(early))));
        var duplicate = Create(admit: false);
        var ack = Ack(duplicate);
        ack["duplicate"] = true;
        Reject(() => duplicate.ConfirmStart(Json(ack)));
        Reject(() => duplicate.ConfirmStart(Json(Ack(duplicate))));
        var again = Ready();
        Reject(() => again.ConfirmStart(Json(Ack(again))));
        Closed(again);
        Closed(Ready(2));
        var replay = Ready();
        Require(!replay.TryConfirmRequest(Session, Digest, Json(Need(replay, 2)), _ => true));
        Closed(replay);

        foreach (var alter in new Action<JsonObject>[]
        {
            x => x["source"] = "autoMode", x => x["presenceId"] = "foreign", x => x["cardUid"] = "11",
            x => x["projectRevision"] = "new", x => x["requestId"] = "other", x => x.Remove("runId"),
            x => x["interactive"] = true, x => x["taskIndex"] = "040", x => x["applicationId"] = 0,
            x => x["slotId"] = bindings[2].Slot, x => x["reference"] = bindings[0].Reference,
            x => x["algorithm"] = "des", x => x["usage"] = "authenticate", x => x["keyNumber"] = 0
        })
        {
            var job = Ready(1);
            var request = Need(job, 1);
            alter(request);
            int offers = 0;
            Require(!job.TryConfirmRequest(Session, Digest, Json(request), _ => { offers++; return true; }));
            Require(offers == 0 && !job.TryConfirmRequest(Session, Digest, Json(Need(job, 1)), _ => true));
            Closed(job);
        }
        var refused = Ready(2);
        Require(!refused.TryConfirmRequest(Session, Digest, Json(Need(refused, 2)), _ => false));
        Require(!refused.TryConfirmRequest(Session, Digest, Json(Need(refused, 2)), _ => true));
        Closed(refused);
        foreach (var (session, digest) in new[]
        {
            (Session, new string('A', 64)), (Session with { Instance = "restarted" }, Digest),
            (Session with { ConnectionId = "reconnected" }, Digest), (Session with { CardApproval = true }, Digest)
        })
        {
            var job = Ready(1);
            Require(!job.TryConfirmRequest(session, digest, Json(Need(job, 1)), _ => true));
            Closed(job);
            var terminal = Ready();
            Require(terminal.TakeResult(session, digest, Json(Terminal(terminal)), 6) == BridgeTaskEvidence.Unconfirmed);
            Closed(terminal);
        }
        foreach (var alter in new Action<JsonNode>[]
        {
            x => x["status"] = "failure", x => x["failureReason"] = "bridgeFault", x => x["resultSeq"] = 6,
            x => x["source"] = "autoMode", x => x["runId"] = "other", x => x["cardUid"] = "01",
            x => x["failedTasks"] = 1, x => x["requestId"] = "other", x => x["projectRevision"] = "other",
            x => x["inventoryDetails"] = new JsonObject(), x => x["taskOutcomes"]!.AsArray().RemoveAt(0),
            x => x["taskOutcomes"]![0]!["isSuccess"] = false, x => x["taskOutcomes"]![1]!["position"] = 0,
            x => x["taskOutcomes"]![1]!["skipReason"] = "ExecuteConditionNotMet",
            x => x["taskOutcomes"]![1]!["projectTaskIndex"] = "41",
            x => x["taskOutcomes"]![1]!["normalizedErrorCode"] = "IsNotTrue",
            x => x["taskOutcomes"]![1]!["verificationDetails"] = new JsonObject()
        })
        {
            var job = Ready();
            var terminal = Terminal(job);
            alter(terminal["result"]!);
            Require(job.TakeResult(Session, Digest, Json(terminal), 6) == BridgeTaskEvidence.Unconfirmed && job.ResultSequence == 0);
            Closed(job);
        }
    }
}
