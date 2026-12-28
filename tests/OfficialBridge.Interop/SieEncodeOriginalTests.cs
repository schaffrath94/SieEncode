// Optional original-host contract test. Compiled only by the upstream software test
// project via SieEncode.Interop.targets. Only synthetic keys and scripted readers.
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Linq;
using RFiDGear.Bridge;
using RFiDGear.Services.ExternalControl;
using RFiDGear.Services.SecureKeys;
using RFiDGear.Builder.Core;
using RFiDGear.Builder.RfPrj;
using RFiDGear.Infrastructure;
using RFiDGear.Infrastructure.FileAccess;
using RFiDGear.Infrastructure.Tasks;
using RFiDGear.ViewModel.TaskSetupViewModels;
using Xunit;

namespace RFiDGear.Tests;

[Collection("SettingsFileAccess")]
public sealed partial class SieEncodeOriginalTests
{
    [Fact]
    public async Task StudioTalksToOriginalPipeWithoutRunningTasks()
    {
        var name = Guid.NewGuid().ToString("N");
        int statusCount = 0;
        var options = new BridgeServiceOptions
        {
            AppVersion = "1.0",
            InstanceId = "synthetic-host",
            Capabilities = BridgeCatalog.AllCapabilities.ToHashSet(StringComparer.Ordinal),
            GetStatus = () =>
            {
                System.Threading.Interlocked.Increment(ref statusCount);
                return Task.FromResult(new StatusResponse
                {
                    InstanceId = "synthetic-host", StartupComplete = true, UiResponsive = true,
                    AutoMode = new AutoModeStatusDto(), Project = new ProjectStatusDto { Path = "must-not-appear" }
                });
            }
        };
        // Deliberately isolated pipe. Only the original handshake and status callbacks are connected.
        using var server = new BridgeServer("SieEncode.OriginalLab." + name, options);
        Assert.True(server.Start());
        await RunStudioClientAsync(name);
        Assert.Equal(1, System.Threading.Volatile.Read(ref statusCount));
    }

    private static async Task RunStudioClientAsync(string name, string? scenario = null, string? isolatedTemp = null)
    {
        var start = new System.Diagnostics.ProcessStartInfo
        {
            FileName = Environment.GetEnvironmentVariable("SIEENCODE_INTEROP_DOTNET") ?? throw new InvalidOperationException(),
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        start.ArgumentList.Add(Environment.GetEnvironmentVariable("SIEENCODE_INTEROP_TESTS") ?? throw new InvalidOperationException());
        start.ArgumentList.Add(scenario is null ? "official-bridge-lab" : "official-check-lab");
        start.ArgumentList.Add(name);
        start.ArgumentList.Add(Environment.ProcessPath ?? throw new InvalidOperationException());
        if (scenario is not null)
        {
            using var owner = System.Diagnostics.Process.GetCurrentProcess();
            start.ArgumentList.Add(owner.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            start.ArgumentList.Add(owner.StartTime.ToUniversalTime().Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));
            start.ArgumentList.Add(scenario);
        }
        if (isolatedTemp is not null) start.Environment["TEMP"] = start.Environment["TMP"] = isolatedTemp;
        using var child = System.Diagnostics.Process.Start(start) ?? throw new InvalidOperationException();
        var coding = scenario?.StartsWith("flow-", StringComparison.Ordinal) == true;
        using var cancel = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(coding ? 100 : 45));
        try
        {
            var output = child.StandardOutput.ReadToEndAsync(cancel.Token);
            var errors = child.StandardError.ReadToEndAsync(cancel.Token);
            await child.WaitForExitAsync(cancel.Token);
            var error = (await errors).Trim();
            if (error.StartsWith("Lab check failed at ", StringComparison.Ordinal))
                throw new InvalidOperationException(error);
            Assert.Equal(0, child.ExitCode);
            Assert.Empty(error);
            Assert.Equal(scenario is null ? "PASS official bridge observation" : coding ? "PASS synthetic coding flow" : "PASS isolated read-only check",
                (await output).Trim());
        }
        finally { if (!child.HasExited) child.Kill(); }
    }

    private static TaskShellLibrary Shells() => TaskShellLibrary.Load(
        Environment.GetEnvironmentVariable("SIEENCODE_INTEROP_SHELLS") ?? throw new InvalidOperationException());

    private static async Task<MifareDesfireSetupViewModel[]> LoadTasksAsync(RfPrjDocument document, bool rejected = false) =>
        (await LoadProjectTasksAsync(document, rejected)).Select(item => Assert.IsType<MifareDesfireSetupViewModel>(item)).ToArray();

    private static async Task<object[]> LoadProjectTasksAsync(RfPrjDocument document, bool rejected = false)
    {
        Assert.Empty(RfPrjSecretProtection.FindPlaintextSecretElements(document));
        var folder = Directory.CreateTempSubdirectory("SieEncode-Original-");
        try
        {
            string file = Path.Combine(folder.FullName, "synthetic.rfPrj");
            RfPrjArchive.Save(file, document);
            var loader = new DatabaseReaderWriter(new ProjectManager(Path.Combine(folder.FullName, "profile")));
            var (result, model) = await loader.ReadProjectAsync(file);
            if (rejected)
            {
                Assert.False(result.Success);
                Assert.Equal(DatabaseReaderWriter.DatabaseReadFailureReason.DeserializationFailed, result.FailureReason);
                Assert.Null(model);
                return [];
            }
            Assert.True(result.Success && result.IsSupportedVersion, result.FailureReason.ToString());
            return model.TaskCollection.ToArray();
        }
        finally { folder.Delete(recursive: true); }
    }

    private static OfficialBridgeCheckPlan FilePlan(string fileType, string mode, string algorithm)
    {
        var app = new ApplicationDefinition
        {
            Id = "010203", Name = "Synthetic", KeyType = algorithm, KeyCount = 4,
            ProductiveKeySettings = "05", TransportKeySettings = "0F", ChangeKeyMode = algorithm == "DF_KEY_3K3DES" ? "ChangeKeyUsingKeyNo" : "ChangeKeyUsingMK",
            Files =
            [
                new FileDefinition
                {
                    Id = 3, Name = "Synthetic", Type = fileType, Size = 79, Communication = mode,
                    Access = new AccessDefinition { Read = 3, Write = 2, ReadWrite = 1, Change = 0 }
                }
            ]
        };
        return OfficialBridgeCheckPlan.Create(new ComposedProfiles([], [app], []), new ProjectDefinition());
    }

    [Theory]
    [InlineData("StdDataFile", "CM_PLAIN", "DF_KEY_DES")]
    [InlineData("BackupFile", "CM_MAC", "DF_KEY_3K3DES")]
    [InlineData("StdDataFile", "CM_ENCRYPT", "DF_KEY_AES")]
    public Task NativeBindingsAndExactChecksArriveInOriginal(string fileType, string mode, string algorithm) =>
        StaTestRunner.RunOnStaThreadAsync(async () =>
        {
            var plan = FilePlan(fileType, mode, algorithm);
            var loaded = await LoadTasksAsync(plan.Project);
            Assert.Equal(3, loaded.Length);
            for (int i = 0; i < loaded.Length; i++)
            {
                var item = loaded[i];
                var expected = plan.Checks[i];
                Assert.Equal(expected.TaskType, item.SelectedTaskType.ToString());
                Assert.Equal(expected.TaskIndex.ToString(System.Globalization.CultureInfo.InvariantCulture), item.CurrentTaskIndex);
                Assert.Equal(0x010203, item.AppNumberCurrentAsInt);
                Assert.Equal(algorithm, item.SelectedDesfireAppKeyEncryptionTypeCurrent.ToString());
                Assert.Equal("0", item.SelectedDesfireAppKeyNumberCurrent);
                var binding = Assert.Single(item.KeyBindings);
                Assert.Equal(Services.SecureKeys.BridgeKeyProvider.ProviderId, binding.ProviderId);
                Assert.Equal(Services.SecureKeys.SecureKeySlots.DesfireAppCurrent, binding.Slot);
                Assert.Equal(expected.Reference, binding.Reference);
                Assert.True(Services.SecureKeys.SecureKeySyntax.IsValidReferenceFor(binding.ProviderId, binding.Reference));
                Assert.True(item.IsKeyBound(binding.Slot));
                Assert.False(item.ShouldSerializeDesfireAppKeyCurrent());
                await ExerciseCheckAsync(item, expected);
            }
            Assert.Equal("ReadAppSettings", loaded[0].SelectedTaskType.ToString());
            Assert.Equal("Exact", loaded[0].AppSettingsCompareMode.ToString());
            Assert.True(loaded[0].IsAllowChangeMKChecked);
            Assert.False(loaded[0].IsAllowListingWithoutMKChecked);
            Assert.True(loaded[0].IsAllowCreateDelWithoutMKChecked);
            Assert.False(loaded[0].IsAllowConfigChangableChecked);
            Assert.Equal("CheckAppKeyCount", loaded[1].SelectedTaskType.ToString());
            Assert.Equal("4", loaded[1].SelectedDesfireAppMaxNumberOfKeys);
            var file = loaded[2];
            Assert.Equal("CheckFileSettings", file.SelectedTaskType.ToString());
            Assert.Equal("3", file.FileNumberCurrent);
            Assert.Equal(79, file.FileSizeCurrentAsInt);
            Assert.Equal(fileType, file.SelectedDesfireFileType.ToString());
            Assert.Equal(mode, file.SelectedDesfireFileCryptoMode.ToString());
            Assert.Equal("AR_KEY3", file.SelectedDesfireFileAccessRightRead.ToString());
            Assert.Equal("AR_KEY2", file.SelectedDesfireFileAccessRightWrite.ToString());
            Assert.Equal("AR_KEY1", file.SelectedDesfireFileAccessRightReadWrite.ToString());
            Assert.Equal("AR_KEY0", file.SelectedDesfireFileAccessRightChange.ToString());
            Assert.Equal("AllSelected", file.FileSettingsCompareMode.ToString());
            Assert.Equal("Equal", file.FileSizeRelation.ToString());
            Assert.True(file.IsFileSizeCompared && file.IsFileTypeCompared && file.IsFileCommunicationModeCompared &&
                file.IsFileReadRightCompared && file.IsFileWriteRightCompared && file.IsFileReadWriteRightCompared && file.IsFileChangeRightCompared);
        });

    // Only the upstream in-memory provider and scripted reader. No registration on a
    // real bridge, no Windows credential store, and no caller-provided project here.
    private static async Task ExerciseCheckAsync(MifareDesfireSetupViewModel task, OfficialBridgeCheck check)
    {
        int bytes = check.Algorithm == "DF_KEY_3K3DES" ? 24 : 16;
        foreach (var scenario in new[] { "denied", "match", "mismatch" })
        {
            bool match = scenario == "match";
            var vault = new SecureKeys.SlotVault(OfficialBridgeCheckPlan.Provider,
                _ => scenario == "denied" ? null : new string('A', bytes * 2), bytes);
            var reader = new KeySlots.KeyRecordingReader
            {
                KeySettings = check.Algorithm == "DF_KEY_3K3DES" ? (byte)(match ? 0xE5 : 0x05) : (byte)(match ? 5 : 7),
                MaxNumberOfKeys = (byte)(match ? 4 : 5),
                FileSettings = new DESFireFileSettings
                {
                    FileType = (byte)task.SelectedDesfireFileType,
                    comSett = (byte)task.SelectedDesfireFileCryptoMode,
                    accessRights = [0x23, 0x01],
                    dataFile = new DataFileSetting { fileSize = match ? 79u : 80u }
                }
            };
            await RunReadOnlyAsync(task, vault, reader);
            var request = Assert.Single(vault.Requests);
            Assert.Equal(0x010203u, request.Scope.ApplicationId);
            Assert.Equal(0, request.Scope.KeyNumber);
            Assert.Equal(OfficialBridgeCheckPlan.Slot, request.SlotId);
            Assert.Equal(check.Reference, request.Reference);
            if (scenario == "denied")
            {
                Assert.Equal(ERROR.KeyUnavailable, task.CurrentTaskErrorLevel);
                Assert.Empty(reader.Calls);
                Assert.Empty(vault.ReturnedKeys);
            }
            else
            {
                Assert.Equal(match ? ERROR.NoError : ERROR.IsNotTrue, task.CurrentTaskErrorLevel);
                Assert.NotEmpty(reader.Calls);
                Assert.Single(vault.ReturnedKeys);
                if (check.FileNumber is int number)
                {
                    Assert.Equal(0x010203, reader.LastFileSettingsAppId);
                    Assert.Equal(number, reader.LastFileSettingsFileNo);
                }
            }
        }
    }

    private static async Task RunReadOnlyAsync(MifareDesfireSetupViewModel task, SecureKeys.SlotVault vault,
        KeySlots.KeyRecordingReader reader)
    {
        if (task.SelectedTaskType is not (TaskType_MifareDesfireTask.AuthenticateApplication or
            TaskType_MifareDesfireTask.CheckFileSettings or TaskType_MifareDesfireTask.ReadAppSettings or
            TaskType_MifareDesfireTask.CheckAppKeyCount))
            throw new InvalidOperationException("Not a lab check.");
        using var scope = ReaderDeviceScope.Use(reader);
        Assert.Same(reader, Infrastructure.ReaderProviders.ReaderDevice.Instance);
        var previous = Services.SecureKeys.KeyResolutionScope.Current;
        try
        {
            vault.Install(taskIndex: task.CurrentTaskIndex);
            await task.CommandDelegator.ExecuteAsync(task.SelectedTaskType);
        }
        finally { Services.SecureKeys.KeyResolutionScope.SetDefault(previous); }
    }

    [Theory]
    [InlineData("DF_KEY_AES", ERROR.NoError)]
    [InlineData("DF_KEY_AES", ERROR.AuthFailure)]
    [InlineData("DF_KEY_AES", ERROR.TransportError)]
    [InlineData("DF_KEY_AES", ERROR.KeyUnavailable)]
    [InlineData("DF_KEY_DES", ERROR.NoError)]
    [InlineData("DF_KEY_DES", ERROR.AuthFailure)]
    [InlineData("DF_KEY_DES", ERROR.TransportError)]
    [InlineData("DF_KEY_DES", ERROR.KeyUnavailable)]
    [InlineData("DF_KEY_3K3DES", ERROR.NoError)]
    [InlineData("DF_KEY_3K3DES", ERROR.AuthFailure)]
    [InlineData("DF_KEY_3K3DES", ERROR.TransportError)]
    [InlineData("DF_KEY_3K3DES", ERROR.KeyUnavailable)]
    public Task StandardAuthenticationCanProbeTheCardLevel(string algorithm, ERROR answer) =>
        StaTestRunner.RunOnStaThreadAsync(async () =>
    {
        var plan = OfficialBridgeCheckPlan.CreateCardAuthentication(algorithm);
        var loaded = Assert.Single(await LoadTasksAsync(plan.Project));
        Assert.Equal(TaskType_MifareDesfireTask.AuthenticateApplication, loaded.SelectedTaskType);
        int bytes = algorithm == "DF_KEY_3K3DES" ? 24 : 16;
        var reader = new KeySlots.KeyRecordingReader { AuthenticationResult = answer };
        var vault = new SecureKeys.SlotVault(OfficialBridgeCheckPlan.Provider,
            _ => answer == ERROR.KeyUnavailable ? null : new string('A', bytes * 2), bytes);
        await RunReadOnlyAsync(loaded, vault, reader);
        var request = Assert.Single(vault.Requests);
        Assert.Equal(Assert.Single(plan.Checks).Reference, request.Reference);
        Assert.Equal(OfficialBridgeCheckPlan.Slot, request.SlotId);
        Assert.Equal(algorithm, loaded.SelectedDesfireAppKeyEncryptionTypeCurrent.ToString());
        Assert.Equal(0u, request.Scope.ApplicationId);
        Assert.Equal(0, request.Scope.KeyNumber);
        if (answer == ERROR.KeyUnavailable)
        {
            Assert.Equal(ERROR.KeyUnavailable, loaded.CurrentTaskErrorLevel);
            Assert.Empty(vault.ReturnedKeys);
            Assert.Empty(reader.Calls);
            return;
        }
        Assert.Equal(0, reader.LastAuthAppId);
        Assert.Equal(0, reader.LastAuthKeyNumber);
        Assert.Equal(1, reader.AuthCalls);
        Assert.Equal(answer, loaded.CurrentTaskErrorLevel);
    });

    // Real upstream host service and provider on a private pipe, with a held fake run.
    // Always deny. No key material passes through this client, even for an owned run.
    [Theory]
    [InlineData("DF_KEY_AES", "aes128")]
    [InlineData("DF_KEY_DES", "des")]
    [InlineData("DF_KEY_3K3DES", "tripleDes3K")]
    public Task KeyContextIsBoundToTheOriginalRunAndDenialPrecedesTheReader(string algorithm, string expectedAlgorithm) =>
        StaTestRunner.RunOnStaThreadAsync(async () =>
        {
            var plan = OfficialBridgeCheckPlan.CreateCardAuthentication(algorithm);
            var task = Assert.Single(await LoadTasksAsync(plan.Project));
            var slot = Assert.Single(plan.Checks);
            var host = new CardCheckAssistant.FakeExtensionHost();
            host.ProjectHost.CurrentPath = Path.Combine(Path.GetTempPath(), "synthetic.rfPrj");
            host.ProjectHost.TaskCount = 1;
            host.ProjectHost.Revision = "lab-original";
            var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            host.ExecutionHost.RunGate = gate;
            var pipe = "SieEncode.OriginalLab." + Guid.NewGuid().ToString("N");
            var provider = new BridgeKeyProvider();
            var registry = SecureKeyRegistry.Create(
                [new SecureKeyProviderRegistration(OfficialBridgeCheckPlan.Provider, BridgeKeyProvider.DisplayName, provider)],
                Array.Empty<Lazy<RFiDGear.Contracts.ISecureKeyProvider, RFiDGear.ExtensionSdk.ISecureKeyProviderMetadata>>());
            using var service = new ExternalControlService(host, action => { action(); return Task.CompletedTask; },
                () => false, "1.0", pipe, keyProvider: provider);
            Assert.True(service.Start());
            service.MarkStartupComplete();
            using var client = await ExternalControl.BridgeTestClient.ConnectAsync(pipe);
            var hello = await client.HelloAsync();
            Assert.Contains("keys.context", hello.Capabilities);
            client.KeyHandler = (_, _) => Task.FromResult(new ResolveKeyResponse { Result = KeyResolveResults.NotAuthorized });
            var registered = await client.Service.RegisterKeyProvider(new RegisterKeyProviderRequest { OwnRunsOnly = true });
            Assert.True(registered.OwnRunsOnly);
            Assert.Equal(OfficialBridgeCheckPlan.Provider, registered.ProviderId);

            async Task DeniedAsync(string run)
            {
                var reader = new KeySlots.KeyRecordingReader();
                using var scope = ReaderDeviceScope.Use(reader);
                Assert.Same(reader, Infrastructure.ReaderProviders.ReaderDevice.Instance);
                using var keys = KeyResolutionScope.Open(new KeyResolutionContext(registry, run, task.CurrentTaskIndex,
                    "01020304", interactive: false));
                Assert.Equal(TaskType_MifareDesfireTask.AuthenticateApplication, task.SelectedTaskType);
                await task.CommandDelegator.ExecuteAsync(TaskType_MifareDesfireTask.AuthenticateApplication);
                Assert.Equal(ERROR.KeyUnavailable, task.CurrentTaskErrorLevel);
                Assert.Empty(reader.Calls);
            }

            try
            {
                var run = await client.Service.StartRun(new StartRunRequest
                    { RequestId = "lab-check", ExpectProjectRevision = "lab-original" });
                Assert.Equal(Assert.Single(host.ExecutionHost.RunIds), run.RunId);
                host.ProjectHost.Revision = "lab-changed";
                await DeniedAsync("unrelated");
                Assert.Empty(client.KeyRequests);
                await DeniedAsync(run.RunId);
                var request = Assert.Single(client.KeyRequests);
                Assert.Equal("lab-check", request.RequestId);
                Assert.Equal(run.RunId, request.RunId);
                Assert.Equal(RunSources.Bridge, request.Source);
                Assert.Equal("lab-original", request.ProjectRevision);
                Assert.Equal("01020304", request.CardUid);
                Assert.Equal(task.CurrentTaskIndex, request.TaskIndex);
                Assert.Equal(slot.Reference, request.Reference);
                Assert.Equal(OfficialBridgeCheckPlan.Slot, request.SlotId);
                Assert.Equal(0L, request.ApplicationId);
                Assert.Equal(0, request.KeyNumber);
                Assert.Equal("authenticate", request.Usage);
                Assert.Equal(expectedAlgorithm, request.Algorithm);
                Assert.False(request.Interactive);
            }
            finally { gate.TrySetResult(true); }
            await client.Service.GetRunResult(new GetRunResultRequest { RequestId = "lab-check", WaitMs = 5000 });
        });

    private static RfPrjDocument Single(XElement task)
    {
        var document = RfPrjDocument.Create();
        document.Append(task);
        return RfPrjSecretProtection.Protect(document, "synthetic.rfPrj").Project;
    }

    [Theory]
    [InlineData("PICCApplicationInventory", "AppExistCheck")]
    [InlineData("PICCAuthCheck", "AppExistCheck")]
    [InlineData("ApplicationFileInventory", "ReadAppSettings")]
    public Task LocalInventoryTypesNeedADifferentContract(string local, string control) =>
        StaTestRunner.RunOnStaThreadAsync(async () =>
        {
            var factory = new SupportProjectFactory(Shells());
            var task = local switch
            {
                "PICCApplicationInventory" => factory.BuildStandaloneCardRecognition().Tasks[0],
                "PICCAuthCheck" => factory.BuildCardRecognition(new ProjectDefinition(), false).Tasks[1],
                _ => factory.BuildApplicationFileInventory("010203", "DF_KEY_AES", 0, new string('0', 32), "synthetic.json", false).Tasks.Single()
            };
            Assert.Equal(local, TaskXml.Get(task, "SelectedTaskType"));
            Assert.False(Enum.IsDefined(typeof(TaskType_MifareDesfireTask), local));
            var project = Single(task);
            await LoadTasksAsync(project, rejected: true);
            // Change only the enum name in an isolated control. Never run this task.
            TaskXml.Set(project.Tasks.Single(), "SelectedTaskType", control);
            Assert.Equal(control, Assert.Single(await LoadTasksAsync(project)).SelectedTaskType.ToString());
        });

    [Fact]
    public Task StudioTaskShellsKeepTheirNames() => StaTestRunner.RunOnStaThreadAsync(async () =>
    {
        var shells = Shells();
        Assert.Equal(12, shells.TaskTypes.Count);
        foreach (var name in shells.TaskTypes)
        {
            var loaded = Assert.Single(await LoadTasksAsync(Single(shells.Create(name))));
            Assert.Equal(name, loaded.SelectedTaskType.ToString());
        }
    });

    [Fact]
    public Task ASecretUriInAnOldFieldIsNotAProviderBinding() => StaTestRunner.RunOnStaThreadAsync(async () =>
    {
        var task = Shells().Create("CheckFileSettings");
        TaskXml.Set(task, "DesfireAppKeyCurrent", new string('0', 32));
        var project = Single(task);
        Assert.StartsWith(RfPrjSecretProtection.ReferencePrefix, TaskXml.Get(project.Tasks.Single(), "DesfireAppKeyCurrent"));
        var loaded = Assert.Single(await LoadTasksAsync(project));
        Assert.Empty(loaded.KeyBindings);
    });
}
