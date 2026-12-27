using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using RFiDGear.Bridge;
using RFiDGear.ExtensionSdk;
using RFiDGear.Builder.RfPrj;
using RFiDGear.Builder.Runtime;
using RFiDGear.Contracts;
using RFiDGear.Infrastructure;
using RFiDGear.Infrastructure.ReaderProviders;
using RFiDGear.Infrastructure.Tasks;
using RFiDGear.Services.SecureKeys;
using RFiDGear.Tests.KeySlots;
using RFiDGear.ViewModel.TaskSetupViewModels;
using Xunit;

namespace RFiDGear.Tests;

public sealed partial class SieEncodeOriginalTests
{
    // Only the upstream test assembly compiles this file. No external project,
    // settings, key store or interface to a physical reader is accepted here.
    // These are individual task commands, not a workflow or card acceptance.
    [Theory]
    [InlineData("DF_KEY_AES", false)]
    [InlineData("DF_KEY_AES", true)]
    [InlineData("DF_KEY_DES", false)]
    [InlineData("DF_KEY_DES", true)]
    [InlineData("DF_KEY_3K3DES", false)]
    [InlineData("DF_KEY_3K3DES", true)]
    public Task GeneratedTaskKeysUseFakeReader(string algorithm, bool extension) =>
        StaTestRunner.RunOnStaThreadAsync(async () =>
        {
            using var fixture = new OfficialProjectFixture(Shells(), algorithm, extension);
            var project = fixture.Build.ProjectDirectory;
            var preflight = new CardPreflightService();
            preflight.Prepare(project, CardPreflightMode.Transport);
            preflight.Prepare(project, CardPreflightMode.Productive);
            var coding = new CodingSessionService();
            var logs = Directory.CreateDirectory(Path.Combine(project, "synthetic-logs")).FullName;
            using var prepared = coding.Prepare(coding.Load(project), new Dictionary<string, string>(), logs);
            coding.EnsurePreparedPayloads(prepared);
            var expected = fixture.Build.Bindings.ToDictionary(b => b.Reference);
            var projects = Directory.GetFiles(project, "*.rfPrj");
            Assert.Equal(extension ? 6 : 7, projects.Length);
            var types = new HashSet<string>();
            var errors = new HashSet<string>();
            var accepted = 0;
            var refused = 0;
            var directoryChecks = 0;
            foreach (var path in projects.Order(StringComparer.Ordinal))
            {
                var document = RfPrjArchive.Load(path);
                OfficialTaskBindings.Validate(document);
                var originals = await LoadTasksAsync(document);
                var denied = await LoadTasksAsync(document);
                for (var i = 0; i < originals.Length; i++)
                {
                    var item = originals[i];
                    var type = item.SelectedTaskType.ToString();
                    types.Add(type);
                    if (type == "AppExistCheck") directoryChecks++;
                    if (!item.KeyBindings.Any())
                    {
                        errors.Add(type + ": unbound");
                        continue;
                    }
                    var references = item.KeyBindings.ToDictionary(b => b.Slot, b => expected[b.Reference]);
                    foreach (var b in references.Values) Assert.True(expected.Remove(b.Reference));
                    var payload = TaskXml.Get(document.Tasks[i], "DesfireDataFilePath");
                    var output = TaskXml.Get(document.Tasks[i], "DesfireReadDataFilePath");
                    if (type == "WriteData")
                    {
                        Assert.True(LocalLabPath(project, payload, "initialization", "payloads"));
                        var expectedHex = Path.GetFileName(Path.GetDirectoryName(payload)) == "initialization" ?
                            new string('0', 16) : "0123456789ABCDEF";
                        Assert.True(File.Exists(payload) &&
                            string.Concat(File.ReadAllText(payload).Where(c => !char.IsWhiteSpace(c))) == expectedHex);
                    }
                    if (type == "ReadData")
                    {
                        Assert.True(LocalLabPath(project, output, "readback", "readback_mastering", "verification",
                            Path.Combine("card_preflight", "transport"), Path.Combine("card_preflight", "productive")));
                        if (File.Exists(output)) throw new InvalidDataException("A fresh fixture unexpectedly contains an earlier read.");
                    }

                    var first = await ExerciseTask(Path.GetFileName(path), item, references, false, extension);
                    if (type == "ReadData")
                    {
                        if (!File.Exists(output) || string.Concat(File.ReadAllText(output).Where(c => !char.IsWhiteSpace(c))) != new string('0', 16))
                            errors.Add(type + ": missing or incomplete local output");
                        if (File.Exists(output)) File.Delete(output);
                    }
                    var second = await ExerciseTask(Path.GetFileName(path), denied[i], references, true, extension);
                    if (type == "ReadData" && File.Exists(output)) errors.Add(type + ": output after denial");
                    if (first != null) errors.Add(type + ": " + first);
                    if (second != null) errors.Add(type + ": refusal " + second);
                    accepted++;
                    refused++;
                }
            }
            Assert.Empty(expected);
            Assert.True(errors.Count == 0, "Original task mismatch: " + string.Join(", ", errors.Order()));
            Assert.True(accepted > 0 && accepted == refused && directoryChecks == 3);
            foreach (var required in new[] { "AppExistCheck", "CreateApplication", "CreateFile", "ChangeFileSettings",
                "ReadData", "WriteData", "ReadAppSettings", "CheckFileSettings", "CheckAppKeyCount",
                "ApplicationKeyChangeover", "ApplicationKeySettingsChangeover" })
                Assert.Contains(required, types);
            if (extension) Assert.Contains("DeleteApplication", types);
            else foreach (var required in new[] { "FormatDesfireCard", "PICCMasterKeyChangeover", "PICCMasterKeySettingsChangeover" })
                Assert.Contains(required, types);
        });

    private static bool LocalLabPath(string project, string path, params string[] folders) =>
        Path.IsPathFullyQualified(path) && folders.Any(f => string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)),
            Path.Combine(project, f), StringComparison.OrdinalIgnoreCase)) && Path.GetExtension(path) == ".hex";

    // The upstream provider is real. Only its transport is local to this test.
    // Bind each random answer to a single run, file, task, card and request.
    private sealed class SyntheticChannel(string artifact, string run,
        IReadOnlyDictionary<string, OfficialTaskBinding> bindings, IReadOnlyDictionary<string, string> values,
        string? denied) : IBridgeKeyChannel
    {
        internal const string Card = "04A1B2C3D4E5F6";
        internal readonly List<ResolveKeyRequest> Requests = [];
        internal bool Refused;
        internal bool Invalid;
        public KeySupplierAvailability Availability => KeySupplierAvailability.Connected;

        public Task<ResolveKeyResponse?> RequestKeyAsync(ResolveKeyRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Invalid |= Refused || request.RunId != run || request.CardUid != Card ||
                Requests.Any(previous => previous.Reference == request.Reference) ||
                !bindings.TryGetValue(request.SlotId, out var binding) ||
                !binding.MatchesRequest(artifact, request.TaskIndex, request.SlotId, request.Reference,
                    request.Algorithm, request.Usage, request.ApplicationId, request.KeyNumber, request.Interactive);
            Requests.Add(request);
            if (Invalid || request.Reference == denied)
            {
                Refused = true;
                return Task.FromResult<ResolveKeyResponse?>(new() { Result = KeyResolveResults.NotAuthorized });
            }
            var bytes = Convert.FromHexString(values[request.SlotId]);
            try
            {
                return Task.FromResult<ResolveKeyResponse?>(new()
                    { Result = KeyResolveResults.Resolved, Key = Convert.ToBase64String(bytes) });
            }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
    }

    private static async Task<string?> ExerciseTask(string artifact, MifareDesfireSetupViewModel task,
        IReadOnlyDictionary<string, OfficialTaskBinding> bindings, bool refuse, bool extension)
    {
        var type = task.SelectedTaskType.ToString();
        var values = bindings.ToDictionary(p => p.Key, p => Convert.ToHexString(
            RandomNumberGenerator.GetBytes(p.Value.Algorithm == "DF_KEY_3K3DES" ? 24 : 16)));
        var run = Guid.NewGuid().ToString("N");
        var channel = new SyntheticChannel(artifact, run, bindings, values,
            refuse ? task.KeyBindings.Last().Reference : null);
        var provider = new BridgeKeyProvider();
        var registry = SecureKeyRegistry.Create(
            [new SecureKeyProviderRegistration(BridgeKeyProvider.ProviderId, BridgeKeyProvider.DisplayName, provider)],
            Array.Empty<Lazy<ISecureKeyProvider, ISecureKeyProviderMetadata>>());
        var reader = new KeyRecordingReader { Connected = true };
        using (ReaderDeviceScope.Use(reader))
        {
            Assert.Same(reader, ReaderDevice.Instance);
            Assert.Null(KeyResolutionScope.Current);
            try
            {
                provider.Attach(channel);
                KeyResolutionScope.SetDefault(new KeyResolutionContext(registry, run, task.CurrentTaskIndex,
                    SyntheticChannel.Card, interactive: false));
                await task.CommandDelegator.ExecuteAsync(task.SelectedTaskType);
                Assert.Same(reader, ReaderDevice.Instance);
            }
            finally { KeyResolutionScope.SetDefault(null); provider.Detach(channel); }
        }
        if (channel.Invalid || channel.Refused != refuse) return "request mismatch";
        foreach (var request in channel.Requests)
        {
            if (!bindings.TryGetValue(request.SlotId, out var b) || request.Reference != b.Reference ||
                request.RunId != run || request.TaskIndex != b.TaskIndex.ToString(CultureInfo.InvariantCulture) ||
                request.Interactive) return "context";
            var required = b.Algorithm switch
            {
                "DF_KEY_AES" => KeyAlgorithms.Aes128,
                "DF_KEY_3K3DES" => KeyAlgorithms.TripleDes3K,
                "DF_KEY_DES" => KeyAlgorithms.Des,
                _ => throw new InvalidDataException("Unknown test algorithm.")
            };
            if (request.Algorithm != required) return "algorithm";
            var cardLevel = type == "AppExistCheck" || b.Slot.StartsWith("desfire.picc.", StringComparison.Ordinal);
            var expectedNumber = b.Slot switch
            {
                "desfire.read" => task.SelectedDesfireReadKeyNumber,
                "desfire.write" => task.SelectedDesfireWriteKeyNumber,
                "desfire.app.old" or "desfire.app.new" => task.SelectedDesfireAppKeyNumberCurrent,
                "desfire.app.current" when type == "ApplicationKeyChangeover" && extension => task.SelectedDesfireAppKeyNumberCurrent,
                _ => "0"
            };
            if (request.ApplicationId != (cardLevel ? 0u : (extension ? 0xF10203u : 0x010203u)) ||
                request.KeyNumber?.ToString(CultureInfo.InvariantCulture) != expectedNumber) return "scope";
            var usage = b.Slot switch
            {
                "desfire.picc.new" or "desfire.app.new" => KeyUsages.ChangeKeyNew,
                "desfire.app.old" => KeyUsages.ChangeKeyCurrent,
                _ => KeyUsages.Authenticate
            };
            if (request.Usage != usage) return "usage";
        }
        if (channel.Requests.Count == 0) return "no request (" + task.CurrentTaskErrorLevel + ")";
        if (refuse)
            return reader.Calls.Count == 0 && task.CurrentTaskErrorLevel == ERROR.KeyUnavailable &&
                channel.Requests.Any(r => r.Reference == task.KeyBindings.Last().Reference) ? null : "unexpected result";
        if (!bindings.Keys.Order().SequenceEqual(channel.Requests.Select(r => r.SlotId).Order())) return "slot set";
        if (reader.Calls.Count == 0) return "no reader call (" + task.CurrentTaskErrorLevel + ")";
        // Do not put even synthetic material into assertion messages.
        var observed = reader.Calls.SelectMany(c => c.Keys).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!observed.SetEquals(values.Values)) return "unexpected key use";
        if (values.Values.Any(value => (task.StatusText ?? "").Contains(value, StringComparison.OrdinalIgnoreCase))) return "unexpected output";
        return null;
    }
}
