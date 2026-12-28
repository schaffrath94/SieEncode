using System.Text.Json;
using System.Xml.Linq;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;
using RFiDGear.Builder.Runtime;

internal static class InventoryEvidenceTests
{
    internal static void VerifyFileListing()
    {
        var folder = Directory.CreateTempSubdirectory("SieEncode-Application-Evidence-");
        try
        {
            var root = folder.FullName;
            var path = Path.Combine(root, "application-inventory.runtime.json");
            ApplicationInventoryReportFiles Read(string data)
            {
                File.WriteAllText(path, data);
                return new ApplicationInventoryReportService().Create(root, path);
            }

            const string denied = """
                {"schemaVersion":"1.0","readOnly":true,"applicationId":"000003","authentication":"AuthFailure","listing":"PermissionDenied","fileCount":null,"readableContentCount":null,"files":[]}
                """;
            var report = Read(denied);
            if (!report.Summary.Contains("nicht vollständig", StringComparison.Ordinal))
                throw new InvalidOperationException("Eine verweigerte Dateiliste wurde als vollständig bewertet.");
            if (report.ListingComplete || !File.ReadAllText(report.TextPath).Contains("nicht vollständig", StringComparison.Ordinal))
                throw new InvalidOperationException("Eine verweigerte Dateiliste wurde im Textbericht als leer bewertet.");

            const string empty = """
                {"schemaVersion":"1.0","readOnly":true,"applicationId":"000003","authentication":"AuthFailure","listing":"NoError","fileCount":0,"files":[]}
                """;
            static bool IsComplete(string input, int files)
            {
                using var document = JsonDocument.Parse(input);
                var result = new InventoryCardReportFactory().Create(document.RootElement, "synthetic");
                if (result.Applications.Single().Files.Count != files)
                    throw new InvalidOperationException("Dateieinträge sind in der Auswertung verloren gegangen.");
                return result.Findings.Any(f => f.Message.StartsWith("Dateiliste dieser Application vollständig", StringComparison.Ordinal));
            }
            if (!Read(empty).ListingComplete || !IsComplete(empty, 0) || IsComplete(denied, 0))
                throw new InvalidOperationException("Status der Anmeldung hat die bestätigte Auflistung überschrieben.");

            foreach (var partial in new[]
            {
                empty.Replace(",\"files\":[]", ""), empty.Replace("[]", "null"), empty.Replace("[]", "\"\""),
                empty.Replace("Count\":0", "Count\":1"), empty.Replace("Count\":0", "Count\":-1"),
                empty.Replace("Count\":0", "Count\":\"0\""), empty.Replace("Count\":0", "Count\":null"),
                empty.Replace("NoError", "PermissionDenied"), empty.Replace("\"listing\"", "\"unrelated\"")
            })
                if (IsComplete(partial, 0)) throw new InvalidOperationException("Unvollständige Dateiliste als leer übernommen.");

            const string three = """
                {"schemaVersion":"1.0","readOnly":true,"applicationId":"000003","authentication":"NoError","listing":"NoError","fileCount":3,"readableContentCount":3,
                "applicationSettings":"PermissionDenied","keySettings":"0F","maxNumberOfKeys":4,"keyType":"DF_KEY_AES",
                "files":[{"fileId":1,"metadataResult":"NoError","contentResult":"NoError","declaredSize":1,"hex":"AA"},
                {"fileId":2,"metadataResult":"PermissionDenied","contentResult":"NotAttempted","fileType":"ValueFile","declaredSize":38,"access":{"read":7}},
                {"fileId":5,"metadataResult":"NoError","contentResult":"NoError","declaredSize":4,"hex":"BB","truncated":true}]}
                """;
            var details = Read(three);
            if (!details.ListingComplete || !IsComplete(three, 3) ||
                !details.Summary.Contains("Inhalte vollständig gelesen 1", StringComparison.Ordinal) ||
                !File.ReadAllText(details.TextPath).Contains("PermissionDenied", StringComparison.Ordinal) ||
                File.ReadAllText(details.JsonPath) != three)
                throw new InvalidOperationException("Vollständige Dateiliste, gesperrte Metadaten und begrenzte Leseergebnisse vermischt.");
            using (var document = JsonDocument.Parse(three))
            {
                var app = new InventoryCardReportFactory().Create(document.RootElement, "synthetic").Applications.Single();
                var text = File.ReadAllText(details.TextPath);
                if (app.KeyCount != null || app.Files[1].Size != null ||
                    text.Contains("DF_KEY_AES", StringComparison.Ordinal) || text.Contains("ValueFile", StringComparison.Ordinal) ||
                    text.Contains("Lesen Key 7", StringComparison.Ordinal))
                    throw new InvalidOperationException("Nicht lesbare Einstellungen als gesichert ausgewiesen.");
            }
            using (var document = JsonDocument.Parse(three.Replace("\"applicationSettings\":\"PermissionDenied\"", "\"applicationSettings\":\"NoError\"")
                .Replace("\"authentication\":\"NoError\"", "\"authentication\":\"AuthFailure\"")))
                if (ApplicationSettingsEvidence.FromRuntime(document.RootElement) != new ApplicationSettingsEvidence("0F", "DF_KEY_AES", 4))
                    throw new InvalidOperationException("Gelesene Einstellungen trotz bestätigter Rückmeldung verworfen.");

            var partialList = three.Replace("Count\":3,", "Count\":null,");
            if (Read(partialList).ListingComplete || IsComplete(partialList, 3))
                throw new InvalidOperationException("Unbestätigte Auflistung mit bekannten Dateien muss unvollständig bleiben.");

            foreach (var invalid in new[]
            {
                three.Replace("\"fileId\":2", "\"fileId\":1"), three.Replace("\"fileId\":2", "\"fileId\":32"),
                three.Replace("\"fileId\":2", "\"fileId\":-1"), three.Replace("\"fileId\":2", "\"fileId\":null"),
                three.Replace("\"fileId\":2", "\"fileId\":1,\"fileId\":2"), empty.Replace("[]", "[null]"),
                empty.Replace("true", "false"), empty.Replace("000003", "000000"), empty.Replace("1.0", "2.0"),
                empty.Replace("\"listing\":", "\"listing\":\"PermissionDenied\",\"listing\":")
            })
            {
                try { Read(invalid); }
                catch (InvalidDataException) { continue; }
                throw new InvalidOperationException("Ein mehrdeutiger oder fremder Dateinachweis wurde ausgewertet.");
            }
            File.WriteAllText(path, empty);
            var service = new ApplicationInventoryReportService();
            if (!service.Create(root, path, "0x000003").ListingComplete)
                throw new InvalidOperationException("Korrekt ausgewählte AID abgewiesen.");
            try { service.Create(root, path, "0x000004"); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Dateiliste einer anderen als der ausgewählten AID akzeptiert.");
        }
        finally { folder.Delete(recursive: true); }
    }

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
            if (realEmpty.Structure != "LEER" || realEmpty.State != "RECOGNIZED" ||
                realEmpty.ExtensionEligible || realEmpty.PiccFreeMemoryBytes.HasValue)
                throw new InvalidOperationException("Eine vollständig leere Liste muss erkennbar bleiben, ohne eine Erweiterung freizugeben.");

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

            // Exercise every invalid target against an otherwise eligible card and
            // matching project. Missing space or an empty card cannot mask a bad list.
            var existing = WithIds(1, "\"AB0011\"").Replace(rights,
                rights + ",\"PICCFreeMemoryBytes\":4096", StringComparison.Ordinal);
            File.WriteAllText(Path.Combine(root, "project.definition.json"),
                """{"applications":[{"id":"000003"}]}""");
            File.WriteAllText(Path.Combine(root, "acceptance.plan.json"),
                """{"schemaVersion":"1.0","projectName":"Lab","generatedAt":"2026-12-01T10:00:00","applications":[{"aid":"000003","files":[{"id":3,"size":8}]}]}""");
            void TargetPlan(string values) => File.WriteAllText(Path.Combine(root, "card-recognition.plan.json"),
                $$"""{"projectName":"Lab","generatedAt":"2026-12-01T10:00:00","readOnly":true,"cardMode":"ExtendExisting","extensionTargetAids":[{{values}}]}""");
            TargetPlan("\"000003\"");
            if (!Read(existing).Report.ExtensionEligible)
                throw new InvalidOperationException("Der vollständige Vergleichsfall für die Erweiterung wird blockiert.");
            foreach (var targets in new[] { "\"000003\",null", "\"000003\",\"000003\"", "\"000000\"", "\"1000000\"", "3" })
            {
                TargetPlan(targets);
                if (Read(existing).Report.ExtensionEligible)
                    throw new InvalidOperationException("Ungültiges Erweiterungsziel wurde stillschweigend entfernt.");
            }
        }
        finally { folder.Delete(recursive: true); }
    }
}
