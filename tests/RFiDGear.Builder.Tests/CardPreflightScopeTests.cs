using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.Runtime;

internal static class CardPreflightScopeTests
{
    internal static void Verify()
    {
        var dir = Directory.CreateTempSubdirectory("SieEncode-Preflight-");
        try
        {
            var root = dir.FullName;
            var first = new { aid = "010203", fileId = 3, size = 4, codingPayload = "payloads/one/value.hex",
                transportOutput = "card_preflight/transport/first.hex", productiveOutput = "card_preflight/productive/first.hex" };
            var second = new { aid = "040506", fileId = 3, size = 4, codingPayload = "payloads/two/value.hex",
                transportOutput = "card_preflight/transport/second.hex", productiveOutput = "card_preflight/productive/second.hex" };
            var plan = new
            {
                schemaVersion = "1.0", projectName = "Synthetic", readOnly = true,
                transportDirectory = "card_preflight/transport", productiveDirectory = "card_preflight/productive",
                files = new[] { first, second }
            };
            const string planName = "card-preflight.plan.json";
            const string expectedName = "card_preflight/expected-card.json";
            const string complete = """{"completedAt":"2026-12-01T10:00:00","outcome":"RFiDGearSuccess"}""";
            void Write(string relative, string data)
            {
                string path = Path.Combine(root, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, data);
            }
            static void Check(bool safe, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
            {
                if (!safe) throw new InvalidOperationException($"Unexpected card preflight decision near line {line}.");
            }

            var service = new CardPreflightService();
            CardPreflightReport Evaluate() => service.Evaluate(root).Report;
            Write(planName, JsonSerializer.Serialize(plan));
            Write(first.transportOutput, "00000000");
            Write(second.transportOutput, "00000001");
            Write(plan.transportDirectory + "/_probe.completed.json", complete);
            var occupied = Evaluate();
            Check(!occupied.Recommendation.CodingRecommended && occupied.Classification.Code == "TRANSPORT_DATEN_VORHANDEN");
            Write(second.transportOutput, "00000000");
            Check(Evaluate().Recommendation.Code == "READY_FOR_CODING");
            var equivalent = JsonSerializer.SerializeToNode(plan)!;
            equivalent["credentialSetsEquivalent"] = true;
            Write(planName, equivalent.ToJsonString());
            Check(!Evaluate().Recommendation.CodingRecommended);
            Write(planName, JsonSerializer.Serialize(plan));
            var (draft, profiles) = OfficialProjectFixture.Draft("DF_KEY_AES", extension: false, coding: true);
            var transport = "A" + draft.Transport.ApplicationKeys["DF_KEY_AES"][1..];
            draft.Productive.ApplicationKeys["010203"][2] = transport.ToLowerInvariant();
            draft.Transport.ApplicationKeys["DF_KEY_AES"] = transport.ToUpperInvariant();
            Write("lab.json", "{}");
            var artifacts = ContractArtifactFactory.Build(new ContractArtifactContext(draft,
                profiles.Compose(draft.Profiles.Base, draft.Profiles.Customers), Path.Combine(root, "lab.json"), "lab", DateTime.Now));
            Check(artifacts[planName]["credentialSetsEquivalent"]!.GetValue<bool>());
            Write(plan.transportDirectory + "/_probe.completed.json", """{"outcome":"RFiDGearFailure","outcome":"RFiDGearSuccess"}""");
            Check(!Evaluate().Recommendation.CodingRecommended);

            // Validate the entire plan before clearing even the first output.
            foreach (var (field, value) in new[] {
                ("transportOutput", first.transportOutput), ("transportOutput", first.productiveOutput),
                ("transportOutput", "card_preflight/transport/../../reserved.hex"),
                ("productiveOutput", "card_preflight/productive/_probe.completed.json"),
                ("codingPayload", first.codingPayload), ("codingPayload", "reserved.hex"), ("aid", first.aid) })
            {
                var altered = JsonSerializer.SerializeToNode(plan)!;
                altered["files"]![1]![field] = value;
                Write(planName, altered.ToJsonString());
                Write("reserved.hex", "previous");
                try { service.Prepare(root, CardPreflightMode.Transport); throw new Exception("Invalid probe plan was accepted."); }
                catch (InvalidDataException) { }
                Check(File.ReadAllText(Path.Combine(root, "reserved.hex")) == "previous");
                Check(File.Exists(Path.Combine(root, first.transportOutput)));
            }
            Write(planName, JsonSerializer.Serialize(plan));
            service.Prepare(root, CardPreflightMode.Transport);
            Write(plan.productiveDirectory + "/_probe.completed.json", complete);
            const string left = "12345678";
            const string right = "89ABCDEF";
            Write(first.productiveOutput, left);
            Write(second.productiveOutput, right);
            static string Hash(string hex) => Convert.ToHexString(SHA256.HashData(Convert.FromHexString(hex)));
            var expected = new
            {
                preparedAt = "2026-12-01T09:00:00", projectName = "Synthetic",
                payloads = new[]
                {
                    new { output = "one/value.hex", length = 4, sha256 = Hash(left) },
                    new { output = @"two\value.hex", length = 4, sha256 = Hash(right) }
                }
            };
            Write(expectedName, JsonSerializer.Serialize(expected));
            Check(Evaluate().Classification.Code == "PRODUKTIV_OK");
            Write(first.productiveOutput, right);
            Check(Evaluate().Productive.PayloadMismatchCount == 1);
            // A stale local payload must not override a different persisted expectation.
            Write(first.codingPayload, right);
            Check(Evaluate().Classification.Code == "PRODUKTIV_DATEN_ABWEICHUNG");
            Write(first.productiveOutput, left);
            Check(Evaluate().Classification.Code == "PRODUKTIV_DATEN_ABWEICHUNG");
            Write(first.codingPayload, left);
            Check(Evaluate().Classification.Code == "PRODUKTIV_OK");
            foreach (var change in new Action<JsonNode>[]
            {
                n => n["payloads"]![1]!["output"] = "ONE/value.hex",
                n => n["payloads"]![0]!["sha256"] = new string('x', 64),
                n => n["payloads"]![0]!["length"] = 5,
                n => n["projectName"] = "Other",
                n => n["payloads"]!.AsArray().RemoveAt(0)
            })
            {
                var document = JsonSerializer.SerializeToNode(expected)!;
                change(document);
                Write(expectedName, document.ToJsonString());
                Check(Evaluate().Classification.Level != "success");
            }
        }
        finally { if (dir.Exists && dir.LinkTarget is null) dir.Delete(recursive: true); }
    }
}
