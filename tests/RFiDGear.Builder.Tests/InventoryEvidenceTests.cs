using System.Xml.Linq;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;
using RFiDGear.Builder.Runtime;

internal static class InventoryEvidenceTests
{
    internal static void Verify()
    {
        var folder = Directory.CreateTempSubdirectory("SieEncode-Inventory-Evidence-");
        try
        {
            var root = folder.FullName;
            File.WriteAllText(Path.Combine(root, "card-recognition.plan.json"),
                """{"cardMode":"ExtendExisting","extensionTargetAids":["000003"]}""");
            var document = RfPrjDocument.Create();
            document.Append(new XElement("anyType", new XElement("CurrentTaskIndex", "10"),
                new XElement("SelectedTaskType", "PICCApplicationInventory")));
            var path = Path.Combine(root, "fixture.rfPrj");
            RfPrjArchive.Save(path, document);
            var operation = new RFiDGearOperationArtifact(RFiDGearOperationKind.CardRecognitionReadOnly, "Erkennung", path,
                true, false, true, document.Summarize());
            var start = DateTimeOffset.UtcNow;
            var session = new RFiDGearOperationSession(operation,
                new RFiDGearLaunchResult(42, "RFiDGear.exe", path, true, false, "AUTORUN=1"),
                new RFiDGearLogSnapshot(start, root, new Dictionary<string, long>()), start, TimeSpan.FromSeconds(30));
            const string successful = """
                [INF] {"Stage":"Task.Outcome","Details":{"RunId":"synthetic","TaskPosition":0,"TaskId":"10","TaskType":"PICCApplicationInventory","Decision":"Executed","Outcome":"Successful","ErrorCode":"NoError","IO":{"PICCApplicationCount":0,"PICCApplicationIds":[],"PICCKeySettings":4,"PICCCreateDeleteWithoutMasterKey":true}}}
                [INF] {"Stage":"TaskLoop.Summary","Details":{"RunId":"synthetic","TotalTasks":1,"Executed":1}}
                [INF] {"Stage":"TaskLoop.Success","Details":{"RunId":"synthetic"}}
                """;
            CardRecognitionFiles Read(string log) => new CardRecognitionService().Create(root, operation,
                RFiDGearOperationService.EvaluateText(session, log, start.AddSeconds(1)));

            var realEmpty = Read(successful).Report;
            if (realEmpty.Structure != "LEER" || !realEmpty.ExtensionEligible || realEmpty.PiccFreeMemoryBytes.HasValue)
                throw new InvalidOperationException("Vollständig gelesene leere Liste wurde nicht erkannt.");

            const string list = "\"PICCApplicationCount\":0,\"PICCApplicationIds\":[]";
            var missing = Read(successful.Replace(list, "\"PICCApplicationCount\":1", StringComparison.Ordinal)).Report;
            if (missing.Structure != "UNBEKANNT" || missing.ExtensionEligible)
                throw new InvalidOperationException($"AID-Liste fehlt trotz Anzahl 1. Struktur={missing.Structure}, Erweiterung={missing.ExtensionEligible}.");

            var substitutions = new (string Name, string Before, string After)[]
            {
                ("ohne Anzahl", list, "\"PICCApplicationIds\":[]"),
                ("ohne Liste bei Null", list, "\"PICCApplicationCount\":0"),
                ("keine Inventurfelder", list + ",", ""),
                ("Anzahl als Text", "Count\":0", "Count\":\"0\""),
                ("Anzahl negativ", "Count\":0", "Count\":-1"),
                ("falsche Anzahl", "Count\":0", "Count\":1"),
                ("konkurrierende Anzahlen", list, "\"PICCApplicationCount\":1," + list),
                ("konkurrierende Listen", list, "\"PICCApplicationIds\":[\"000003\"]," + list),
                ("null statt Liste", "[]", "null"),
                ("Text statt Liste", "[]", "\"\""),
                ("fehlendes IO", "\"IO\"", "\"other\""),
                ("übersprungen", "Executed\"", "Skipped\""),
                ("fehlende Entscheidung", "\"Decision\":\"Executed\",", ""),
                ("abweichende Aufgabe", "TaskId\":\"10", "TaskId\":\"99"),
                ("fehlende Aufgabe", "\"TaskId\":\"10\",", ""),
                ("fehlender Typ", "\"TaskType\":\"PICCApplicationInventory\",", ""),
                ("übersprungen trotz Erfolg", "\"IO\":", "\"SkipReason\":\"conditional\",\"IO\":"),
                ("Erfolg widersprochen", "\"IO\":", "\"IsSuccessful\":false,\"IO\":"),
                ("Berechtigungsfehler", "NoError", "PermissionDenied"),
                ("Fehler statt Erfolg", "Successful", "Failed"),
                ("falsche Anzahl Ergebnisse", "\"Executed\":1", "\"Executed\":0"),
                ("fehlende Zusammenfassung", "TaskLoop.Summary", "Unrelated"),
                ("fehlgeschlagene Zusammenfassung", "\"Executed\":1", "\"Executed\":1,\"TerminalStatus\":\"Failed\""),
                ("widersprüchliche Zusammenfassung", "\"Executed\":1", "\"Executed\":1,\"Failed\":1"),
                ("Abbruch", "TaskLoop.Success", "TaskLoop.Failure"),
                ("Erfolg nur im Freitext", "\"Stage\":\"TaskLoop.Success\"", "\"Note\":\"TaskLoop.Success\"")
            };
            void RequireUnknown(string name, string log)
            {
                var evaluation = RFiDGearOperationService.EvaluateText(session, log, start.AddSeconds(1));
                var files = new CardRecognitionService().Create(root, operation, evaluation);
                if (evaluation.State == RFiDGearOperationState.Successful ||
                    files.Report is not { Structure: "UNBEKANNT", State: "UNKNOWN", ExtensionEligible: false, PiccKeySettings: null } ||
                    !File.ReadAllText(files.TextPath).Contains("Applications: unbekannt", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Fehlende oder widersprüchliche Inventur akzeptiert ({name}).");
            }
            foreach (var (name, before, after) in substitutions)
            {
                var test = successful.Replace(before, after, StringComparison.Ordinal);
                if (test == successful) throw new InvalidOperationException("Ungültige Testvariante: " + name);
                RequireUnknown(name, test);
            }
            RequireUnknown("neuer angefangener Lauf", successful + "\n" + successful.Split('\n')[0]);
            RequireUnknown("fehlender Abschluss", successful[..successful.LastIndexOf("[INF]", StringComparison.Ordinal)]);

            string WithIds(int count, string values) => successful.Replace(list,
                $"\"PICCApplicationCount\":{count},\"PICCApplicationIds\":[{values}]", StringComparison.Ordinal);
            foreach (var invalid in new[] { "null", "3", "\"000000\"", "\"00003\"", "\"0000030\"", "\"00000Z\"", "\" 00003\"" })
                RequireUnknown("ungültige AID " + invalid, WithIds(1, invalid));
            RequireUnknown("doppelte AID", WithIds(2, "\"AB0011\",\"ab0011\""));
            var occupied = Read(WithIds(2, "\"ab0011\",\"000003\"")).Report;
            if (occupied.Structure != "BELEGT" || !occupied.ApplicationIds.SequenceEqual(["000003", "AB0011"]) || occupied.ExtensionEligible)
                throw new InvalidOperationException("Erkannte Ziel-AID wurde ignoriert.");

            const string rights = "\"PICCKeySettings\":4,\"PICCCreateDeleteWithoutMasterKey\":true";
            foreach (var incomplete in new[]
            {
                "\"PICCKeySettings\":4", "\"PICCCreateDeleteWithoutMasterKey\":true", rights.Replace(":4,", ":0,"),
                rights.Replace(":4,", ":260,"), rights.Replace(":4,", ":-1,"), rights.Replace(":4,", ":\"4\","),
                rights.Replace("true", "false"), rights.Replace("true", "\"true\"")
            })
            {
                var denied = Read(successful.Replace(rights, incomplete, StringComparison.Ordinal)).Report;
                if (denied.Structure != "LEER" || denied.CreateDeleteWithoutMasterKey.HasValue || denied.ExtensionEligible)
                    throw new InvalidOperationException("Unzureichend belegte PICC-Rechte haben die Erkennung verfälscht.");
            }
            var zero = Read(successful.Replace(rights, rights + ",\"PICCFreeMemoryBytes\":0", StringComparison.Ordinal)).Report;
            if (zero.PiccFreeMemoryBytes != 0) throw new InvalidOperationException("Gemessene 0 Byte wurden als unbekannt behandelt.");

            foreach (var targets in new[] { "\"000003\",null", "\"000003\",\"000003\"", "\"000000\"", "\"1000000\"", "3" })
            {
                File.WriteAllText(Path.Combine(root, "card-recognition.plan.json"),
                    "{\"cardMode\":\"ExtendExisting\",\"extensionTargetAids\":[" + targets + "]}");
                if (Read(successful).Report.ExtensionEligible)
                    throw new InvalidOperationException("Ungültiges Erweiterungsziel wurde stillschweigend entfernt.");
            }
        }
        finally { folder.Delete(recursive: true); }
    }
}
