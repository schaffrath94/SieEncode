using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using RFiDGear.Builder.Runtime;

internal static partial class OfficialBridgeTests
{
    internal static void ReaderContract() => VerifyReaderAsync().GetAwaiter().GetResult();

    private static async Task VerifyReaderAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            await new RFiDGearLauncher().LaunchAsync(new("untrusted.exe", "untrusted.rfPrj"));
            throw new Exception("Legacy station started without an explicit test runner.");
        }
        catch (NotSupportedException) { }
        Require(RFiDGearCapabilityInspector.ForSeparateHost("untrusted.exe").Capabilities.All(
            c => c.State == RFiDGearCapabilityState.Unknown));
        if (OperatingSystem.IsWindows())
        {
            var setup = OfficialBridgeInspector.StartupOptions(OfficialBridgeInspector.InstalledImage, externalControl: false);
            Require(!setup.UseShellExecute && setup.ArgumentList.Count == 0 && setup.Arguments.Length == 0);
            try
            {
                await OfficialBridgeInspector.OpenReaderSettingsAsync(false, limit.Token);
                throw new Exception("Settings started without confirmation.");
            }
            catch (InvalidOperationException ex) { Require(ex.Message.Contains("bestätigen")); }
            try
            {
                await OfficialBridgeInspector.ScanReaderAsync(false, limit.Token);
                throw new Exception("Reader start without confirmation.");
            }
            catch (InvalidOperationException ex) { Require(ex.Message.Contains("bestätigen")); }
            try
            {
                await OfficialBridgeInspector.InspectTransponderAsync(false, _ => throw new Exception("Unexpected identifier."), limit.Token);
                throw new Exception("Inspection without confirmation.");
            }
            catch (InvalidOperationException ex) { Require(ex.Message.Contains("bestätigen")); }
        }
        foreach (var (code, name, size) in new (int, string, string?)[]
        {
            (0x40, "EM4102", null), (0x5A, "ISONAS", null), (0x80, "MIFARE", null), (0x8B, "LEGIC Connect", null),
            (0x4000, "MIFARE DESFire", null), (0x5000, "MIFARE DESFire EV1", null),
            (0x5300, "MIFARE DESFire EV1", "4K"), (0x6200, "MIFARE DESFire EV2", "4K"),
            (0x7300, "MIFARE DESFire EV3", "8K"), (0x7D00, "SmartMX · MIFARE DESFire EV3", "32K"),
            (0x1100, "MIFARE Classic", "1K"), (0x3900, "MIFARE Plus SL2", "2K"), (0xA300, "NTAG 213", null)
        }) Require(OfficialReaderType.Describe(code) == new OfficialReaderType(name, size));
        foreach (var invalidCode in new[] { -1, 0x3700, 0x5001, 0x6600, 0x16200, int.MaxValue })
            Require(OfficialReaderType.Describe(invalidCode) == new OfficialReaderType("Unbekannter Kartentyp"));
        static JsonObject Card(string uid, bool primary = true) => new()
        {
            ["uid"] = uid, ["typeCode"] = 0x5000, ["isPrimary"] = primary, ["displayName"] = "private-name"
        };
        static JsonObject Answer(string state, params JsonObject[] cards) => new()
        {
            ["reader"] = new JsonObject
            {
                ["state"] = state, ["hasCard"] = cards.Length > 0, ["credentials"] = new JsonArray(cards), ["name"] = "private-reader"
            }
        };
        static string Reply(JsonObject result) => Frame(Rpc(100, result));
        const string uid = "01020304050607";

        async Task Probe(string response, OfficialReaderState? expected, Action<JsonObject>? changeStatus = null,
            Action<JsonObject>? changeHello = null, bool expectScan = true)
        {
            var hello = StartHello();
            var state = StartStatus();
            // The status snapshot can predate the scan. A current scan must be requested even with a cached UID.
            state["reader"] = Answer("ready", Card("FFFFFFFF"))["reader"]!.DeepClone();
            changeHello?.Invoke(hello);
            changeStatus?.Invoke(state);
            using var wire = new Duplex(Frame(Rpc(1, hello)) + Frame(Rpc(2, state)) + response);
            int delivered = 0;
            try
            {
                var result = await OfficialBridgeProtocol.ScanReaderAsync(wire, "2.3.0", limit.Token, bytes =>
                {
                    Require(Convert.ToHexString(bytes) == uid);
                    delivered++;
                });
                Require(result.CardCount == (expected switch
                {
                    OfficialReaderState.OneCard => 1, OfficialReaderState.MultipleCards => 2,
                    OfficialReaderState.NoCard => 0, _ => (int?)null
                }) && result.UidByteCount == (expected == OfficialReaderState.OneCard ? 7 : null));
                Require(expected == result.State && result.TypeCode == (expected == OfficialReaderState.OneCard ? 0x5000 : null));
                Require(!result.ProductiveWritingApproved && !result.InventoryComplete &&
                    !JsonSerializer.Serialize(result).Contains(uid) && !result.ToString().Contains(uid) &&
                    !result.ToString().Contains("private-"));
            }
            catch (InvalidDataException ex) when (expected is null)
            {
                Require(!ex.ToString().Contains("private-") && !ex.ToString().Contains(uid));
            }
            Require(delivered == (expected == OfficialReaderState.OneCard ? 1 : 0));
            var frames = Encoding.UTF8.GetString(wire.Sent.ToArray()).Split("Content-Length: ", StringSplitOptions.RemoveEmptyEntries);
            var methods = frames.Select(frame => JsonNode.Parse(frame.Split("\r\n\r\n")[1])!["method"]!.GetValue<string>()).ToArray();
            if (expectScan) Require(methods.SequenceEqual(new[] { "hello", "getStatus", "scanReader" }));
            else Require(methods.Length is 1 or 2 && methods.All(m => m is "hello" or "getStatus"));
            if (expectScan) Require(JsonNode.Parse(frames.Last().Split("\r\n\r\n")[1])!["params"]!.ToJsonString() == "[{}]");
        }

        await Probe(Reply(Answer("ready", Card(uid))), OfficialReaderState.OneCard);
        await Probe(Reply(Answer("ready")), OfficialReaderState.NoCard);
        await Probe(Reply(Answer("ready", Card(uid), Card("12345678", false))), OfficialReaderState.MultipleCards);
        await Probe(Reply(Answer("noReader")), OfficialReaderState.NoReader);
        await Probe(Reply(Answer("readFailed")), OfficialReaderState.ReadFailed);
        await Probe(Reply(Answer("busy")), OfficialReaderState.Busy);
        await Probe(Reply(Answer("unknown")), OfficialReaderState.Unknown);
        foreach (var invalid in new[]
        {
            Answer("noReader", Card(uid)), Answer("later"), Answer("ready", Card(uid, false)),
            Answer("ready", Card(uid), Card(uid, false)), Answer("ready", Card(uid), Card("12345678")),
            Answer("ready", Card("private-not-a-uid")), Answer("ready", Card("ABC")),
            Answer("ready", Card("010203040506ab")), Answer("ready", Card(new string('F', 66)))
        }) await Probe(Reply(invalid), null);
        var cached = Answer("ready", Card(uid));
        cached["stale"] = false;
        await Probe(Reply(cached), null);
        var mismatch = Answer("ready");
        mismatch["reader"]!["hasCard"] = true;
        await Probe(Reply(mismatch), null);
        var badType = Answer("ready", Card(uid));
        badType["reader"]!["credentials"]![0]!["typeCode"] = 0;
        await Probe(Reply(badType), null);
        badType["reader"]!["credentials"]![0]!["typeCode"] = -1;
        await Probe(Reply(badType), null);
        var valid = Reply(Answer("ready", Card(uid)));
        await Probe(Frame(Rpc(101, Answer("ready"))), null);
        await Probe(Frame(Rpc(100, Answer("ready")).Replace("\"ready\"", "\"ready\",\"state\":\"busy\"")), null);
        await Probe(Frame("{\"jsonrpc\":\"2.0\",\"id\":100,\"error\":{\"message\":\"private-error\"}}"), null);
        await Probe(valid, null, s => s["autoMode"]!["enabled"] = true, expectScan: false);
        await Probe(valid, null, s => s["isRunning"] = true, expectScan: false);
        await Probe(valid, null, s => s["project"]!["loaded"] = true, expectScan: false);
        await Probe(valid, null, s => s["lastResultSeq"] = 1, expectScan: false);
        await Probe(valid, null, changeHello: h => h["appVersion"] = "other", expectScan: false);
        await Probe(valid, null, changeHello: h => h["appVersion"] = "2.1.1", expectScan: false);
        await Probe(valid, null, changeHello: h => h["capabilities"]!.AsArray().RemoveAt(Array.IndexOf(Capabilities, "reader.scan")),
            expectScan: false);
    }
}
