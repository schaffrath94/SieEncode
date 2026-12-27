// Compiled into a reviewed upstream test checkout only. No installed host or hardware.
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using RFiDGear.Bridge;
using RFiDGear.Builder.RfPrj;
using RFiDGear.Contracts;
using RFiDGear.ExtensionSdk;
using RFiDGear.Infrastructure;
using RFiDGear.Infrastructure.ExtensionHost;
using RFiDGear.Infrastructure.FileAccess;
using RFiDGear.Infrastructure.ReaderProviders;
using RFiDGear.Infrastructure.Tasks;
using RFiDGear.Models;
using RFiDGear.Services.ExternalControl;
using RFiDGear.Services.SecureKeys;
using RFiDGear.Services.TaskExecution;
using RFiDGear.ViewModel.TaskSetupViewModels;
using Xunit;

namespace RFiDGear.Tests;

public sealed partial class SieEncodeOriginalTests
{
    [Theory]
    [InlineData("reader-no-mode")]
    [InlineData("match")]
    [InlineData("different")]
    [InlineData("file-policy")]
    [InlineData("file-permission")]
    [InlineData("file-no-data")]
    [InlineData("denied")]
    [InlineData("swapped")]
    [InlineData("revision")]
    [InlineData("reconnect")]
    [InlineData("library")]
    [InlineData("revoked")]
    [InlineData("interrupted")]
    [InlineData("lost-start")]
    [InlineData("receipt-only")]
    [InlineData("uid-missing")]
    [InlineData("uid-wrong")]
    [InlineData("multi-library")]
    [InlineData("multi-different")]
    [InlineData("multi-revoked")]
    [InlineData("multi-extension")]
    [InlineData("picc-ok")]
    [InlineData("picc-rejected")]
    [InlineData("picc-permission")]
    [InlineData("picc-transport")]
    [InlineData("picc-withheld")]
    public Task EndToEndReadOnly(string scenario) => StaTestRunner.RunOnStaThreadAsync(async () =>
    {
        var root = Directory.CreateTempSubdirectory("SieEncode-Original-Read-");
        try
        {
            var reader = TestCard(scenario == "different");
            if (scenario == "file-policy")
                reader.FileSettings = new DESFireFileSettings
                {
                    FileType = 1, comSett = 3, accessRights = [0xEF, 0xF0],
                    dataFile = new DataFileSetting { fileSize = 79 }
                };
            if (scenario == "file-permission") reader.FileSettingsResult = ERROR.PermissionDenied;
            if (scenario == "file-no-data") reader.LeaveSettingsUnset = true;
            if (IsPicc(scenario)) reader.AuthenticationResult = scenario switch
            {
                "picc-rejected" => ERROR.AuthFailure,
                "picc-permission" => ERROR.PermissionDenied,
                "picc-transport" => ERROR.TransportError,
                _ => ERROR.NoError
            };
            using var scope = ReaderDeviceScope.Use(reader);
            Assert.Same(reader, ReaderDevice.Instance);
            var provider = new BridgeKeyProvider();
            var registry = SecureKeyRegistry.Create(
                [new SecureKeyProviderRegistration(BridgeKeyProvider.ProviderId, BridgeKeyProvider.DisplayName, provider)],
                Array.Empty<Lazy<ISecureKeyProvider, ISecureKeyProviderMetadata>>());
            var execution = new ReadOnlyExecution(reader, scenario, registry);
            var db = new DatabaseReaderWriter(new ProjectManager(root.FullName));
            using var host = new HeadlessExtensionHost(db, execution, "Lab");
            var suffix = Guid.NewGuid().ToString("N");
            using var running = scenario == "lost-start" ? new EventWaitHandle(false, EventResetMode.AutoReset,
                @"Local\SieEncode.OriginalLab." + suffix + ".fixture") : null;
            var resume = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            if (running is not null)
                execution.PauseAfterAdmission = () =>
                {
                    running.Set();
                    return resume.Task.WaitAsync(TimeSpan.FromSeconds(35));
                };
            ExternalControlService CreateBridge() => new(host, action => { action(); return Task.CompletedTask; },
                () => false, "1.0", "SieEncode.OriginalLab." + suffix, keyProvider: provider,
                journalDirectory: Path.Combine(root.FullName, "journal"));
            using (var service = CreateBridge())
            {
                Assert.True(service.Start());
                service.MarkStartupComplete();
                try
                {
                    await RunStudioClientAsync(suffix, scenario, root.FullName);
                    if (scenario == "lost-start")
                    {
                        Assert.Equal(1, execution.Starts);
                        Assert.Empty(reader.Calls);
                        await RunStudioClientAsync(suffix, "lookup-running", root.FullName);
                    }
                }
                finally { resume.TrySetResult(true); }
                if (scenario is "interrupted" or "lost-start")
                    await RunStudioClientAsync(suffix, "afterClientExit", root.FullName);
                if (scenario == "receipt-only")
                    await RunStudioClientAsync(suffix, "lookup-unknown", root.FullName);
            }
            if (scenario is "interrupted" or "lost-start")
            {
                // A fresh service recovers the journal, not the in-memory task evidence.
                using var restarted = CreateBridge();
                Assert.True(restarted.Start());
                restarted.MarkStartupComplete();
                await RunStudioClientAsync(suffix, "afterBridgeRestart", root.FullName);
            }

            if (scenario == "reader-no-mode")
            {
                Assert.Equal(0, host.Project.TaskCount);
                Assert.Equal(0, execution.Starts);
                // NullAutoModeHost cannot attest an idle automatic session. Refuse before touching the device.
                Assert.Equal(0, reader.ReadChipCalls);
                Assert.Empty(reader.Calls);
                return;
            }
            Assert.Equal(ExpectedCount(scenario), host.Project.TaskCount);
            Assert.Same(reader, ReaderDevice.Instance);
            Assert.Equal(scenario is "revision" or "receipt-only" ? 0 : 1, execution.Starts);
            Assert.True(reader.ReadChipCalls > 0);
            // startRun hydrates the DESFire model before the first bound task,
            // even if its key request is later refused. Record this boundary explicitly.
            int listings = reader.CallsOf("GetMiFareDESFireChipAppIDs").Count;
            Assert.Equal(scenario is "revision" or "receipt-only" ? 0 : 1, listings);
            if (IsPicc(scenario)) AssertPiccRead(reader, scenario);
            else if (IsMulti(scenario)) AssertMultiRead(reader, scenario);
            else if (scenario == "revoked")
            {
                Assert.Single(reader.CallsOf("GetMifareDesfireAppSettings"));
                Assert.Empty(reader.CallsOf("GetMifareDesfireFileSettings"));
            }
            else if (scenario is "revision" or "swapped" or "denied" or "interrupted" or "lost-start" or "receipt-only" or "uid-missing" or "uid-wrong")
            {
                // Provider-specific authentication during directory lookup needs separate review.
                Assert.All(reader.Calls, c => Assert.Equal("GetMiFareDESFireChipAppIDs", c.Method));
            }
            else
            {
                Assert.Single(reader.CallsOf("GetMifareDesfireFileSettings"));
                Assert.Equal(0x010203, reader.LastFileSettingsAppId);
                Assert.Equal(3, reader.LastFileSettingsFileNo);
            }
        }
        finally { root.Delete(recursive: true); }
    });

    // The original test window normally fakes execution. Hold that seam open and route
    // the exact admitted request through the real loop with our recording reader.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task ApprovedCardAtExecution(bool swapped) =>
        AutoMode.AutoModeMainWindowTests.WithViewModel(async (view, _, window, _) =>
        {
            const string uid = "01020304050607";
            var reader = new KeySlots.KeyRecordingReader { Card = new MifareDesfireChipModel(uid, CARD_TYPE.DESFireEV1) };
            using var scope = ReaderDeviceScope.Use(reader);
            var plan = FilePlan("StdDataFile", "CM_PLAIN", "DF_KEY_AES").ForApprovedCard();
            foreach (var task in await LoadProjectTasksAsync(plan.Project))
                view.ChipTasks.TaskCollection.Add(task);
            var revision = ((IProjectRevisionSource)view.ExtensionHost.Project).GetProjectRevision();
            Assert.False(string.IsNullOrWhiteSpace(revision));
            var registry = SecureKeyRegistry.Create(
                [new SecureKeyProviderRegistration(BridgeKeyProvider.ProviderId, BridgeKeyProvider.DisplayName, new BridgeKeyProvider())],
                Array.Empty<Lazy<ISecureKeyProvider, ISecureKeyProviderMetadata>>());
            var loop = new ReadOnlyExecution(reader, swapped ? "swapped" : "denied", registry);
            var gate = new TaskCompletionSource<TaskExecutionResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            window.Gate = gate.Task;
            window.OnExecute = _ => gate.Task.GetAwaiter().GetResult();

            string pipe = "SieEncode.OriginalLab." + Guid.NewGuid().ToString("N");
            using var service = new ExternalControlService(view.ExtensionHost, action => { action(); return Task.CompletedTask; },
                () => false, "1.0", pipe, runFacts: view.RunFacts);
            Assert.True(service.Start());
            service.MarkStartupComplete();
            using var client = await ExternalControl.BridgeTestClient.ConnectAsync(pipe, 5000);
            await client.HelloAsync(BridgeEvents.CardPresented, BridgeEvents.CardPresentationEnded, BridgeEvents.AutoRunCompleted);
            var started = await client.Service.StartAutoMode(new StartAutoModeRequest { StopOnDisconnect = true, RequireApproval = true });
            Assert.True(started.Enabled && !started.AlreadyEnabled && started.StopOnDisconnect && started.RequireApproval);
            var tick = view.AutoMode.TickAsync();
            try
            {
                var presented = Assert.IsType<CardPresentedEvent>((await client.WaitForEventsAsync(1))[0]);
                Assert.Equal(uid, presented.Uid);
                Assert.False(string.IsNullOrWhiteSpace(presented.PresenceId));
                Assert.Equal(revision, presented.ProjectRevision);
                Assert.True(presented.ExpiresAt > DateTimeOffset.UtcNow);
                await client.Service.ApproveCard(new ApproveCardRequest
                {
                    PresenceId = presented.PresenceId, ExpectProjectRevision = revision,
                    Variables = [new VariablePair { Name = OfficialBridgeCheckPlan.ExpectedUidVariable, Value = uid }]
                });
                var ended = Assert.IsType<CardPresentationEndedEvent>((await client.WaitForEventsAsync(2))[1]);
                Assert.Equal(PresentationEndReasons.Approved, ended.Reason);
                Assert.Equal(presented.PresenceId, ended.PresenceId);
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                while (window.Requests.Count == 0 && !tick.IsCompleted) await Task.Delay(10, deadline.Token);
                var request = Assert.Single(window.Requests);
                Assert.False(string.IsNullOrWhiteSpace(ended.RunId));
                Assert.Equal(ended.RunId, request.RunId);
                Assert.Equal(uid, request.ExpectedCardUid);
                Assert.Empty(reader.Calls);
                var before = reader.ReadChipCalls;
                if (swapped)
                {
                    var failure = await Assert.ThrowsAsync<RFiDGear.Services.AutoMode.ApprovedCardChangedException>(
                        () => loop.ExecuteOnceAsync(request));
                    gate.SetException(failure);
                }
                else gate.SetResult(await loop.ExecuteOnceAsync(request));
                await AutoMode.AutoModeMainWindowTests.Within(tick);
                var result = Assert.IsType<AutoRunCompletedEvent>((await client.WaitForEventsAsync(3))[2]).Result;
                Assert.Equal(ended.RunId, result.RunId);
                Assert.Equal(presented.PresenceId, result.PresenceId);
                Assert.Equal(revision, result.ProjectRevision);
                Assert.Equal(RunSources.AutoMode, result.Source);
                Assert.NotEqual(RunStatuses.Success, result.Status);
                if (!swapped)
                    Assert.Contains(result.TaskOutcomes, outcome => outcome.NormalizedErrorCode == "KeyUnavailable");
                Assert.Equal(1, loop.Starts);
                Assert.Equal(before + 1, reader.ReadChipCalls);
                Assert.Equal(swapped ? 0 : 1, reader.CallsOf("GetMiFareDESFireChipAppIDs").Count);
                Assert.All(reader.Calls, c => Assert.Equal("GetMiFareDESFireChipAppIDs", c.Method));
                Assert.Empty(client.KeyRequests);
            }
            finally
            {
                gate.TrySetCanceled();
                await client.Service.StopAutoMode(new StopAutoModeRequest());
            }
        });

    private static KeySlots.KeyRecordingReader TestCard(bool different) => new()
    {
        Card = new MifareDesfireChipModel("01020304050607", CARD_TYPE.DESFireEV1),
        KeySettings = 5, MaxNumberOfKeys = 4,
        FileSettings = new DESFireFileSettings
        {
            FileType = 0, comSett = 0, accessRights = [0x23, 0x01],
            dataFile = new DataFileSetting { fileSize = different ? 80u : 79u }
        }
    };

    private static bool IsPicc(string scenario) => scenario is
        "picc-ok" or "picc-rejected" or "picc-permission" or "picc-transport" or
        "picc-withheld" or "auto-picc" or "auto-picc-revoked";

    private static int ExpectedCount(string scenario) =>
        IsPicc(scenario) ? 2 : 1 + Applications(scenario).Sum(a => 2 + a.files.Length);

    private static void AssertPiccRead(KeySlots.KeyRecordingReader reader, string scenario)
    {
        // The host's pre-task directory query remains distinct from our one explicit check.
        bool withheld = scenario is "picc-withheld" or "auto-picc-revoked";
        var calls = reader.Calls.Where(c => c.Method != "GetMiFareDESFireChipAppIDs").ToArray();
        Assert.Equal(withheld ? 0 : 1, calls.Length);
        Assert.Equal(withheld ? 0 : 1, reader.AuthCalls);
        if (withheld) return;
        Assert.Equal("AuthToMifareDesfireApplication", calls[0].Method);
        Assert.True(calls[0].Keys.Count == 1 && calls[0].Keys[0].Length == 32);
        Assert.Equal(0, reader.LastAuthAppId);
        Assert.Equal(0, reader.LastAuthKeyNumber);
    }

    private static bool IsMulti(string scenario) => scenario is
        "multi-library" or "multi-different" or "multi-revoked" or "multi-extension" or
        "auto-multi" or "auto-multi-different" or "auto-multi-revoked";

    // The test reader returns the same settings for each file. One project expects
    // a different size for a single file of the second application.
    private static (int aid, string algorithm, int[] files)[] Applications(string scenario)
    {
        (int aid, string algorithm, int[] files)[] all =
        [
            (0x010203, "DF_KEY_AES", [3]),
            (0x040506, "DF_KEY_AES", [3, 7]),
            (0x0A0B0C, "DF_KEY_3K3DES", [3]),
            (0x000003, "DF_KEY_DES", [3])
        ];
        return !IsMulti(scenario) ? all[..1] : scenario == "multi-extension" ? all[1..] : all;
    }

    private static void AssertMultiRead(KeySlots.KeyRecordingReader reader, string scenario)
    {
        var expected = Applications(scenario);
        bool revoked = scenario is "multi-revoked" or "auto-multi-revoked";
        if (revoked) expected = expected[..1];
        var calls = reader.Calls.Where(c => c.Method != "GetMiFareDESFireChipAppIDs").ToArray();
        // Assert only counts and equality predicates. Never include a key in failure output.
        // Each file check obtains one key, then authenticates and reads the settings separately.
        Assert.Equal(expected.Sum(a => 2 + 2 * a.files.Length), calls.Length);
        int start = 0;
        var seen = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        foreach (var app in expected)
        {
            var slice = calls.Skip(start).Take(2 + 2 * app.files.Length).ToArray();
            Assert.All(slice.Take(2), c => Assert.Equal("GetMifareDesfireAppSettings", c.Method));
            for (int i = 0; i < app.files.Length; i++)
            {
                Assert.Equal("AuthToMifareDesfireApplication", slice[2 + 2 * i].Method);
                Assert.Equal("GetMifareDesfireFileSettings", slice[3 + 2 * i].Method);
            }
            var slot = slice[0].Keys[0];
            Assert.True(slot.Length == (app.algorithm == "DF_KEY_3K3DES" ? 48 : 32) &&
                seen.Add(slot) && slice.All(c => c.Keys.Count == 1 && c.Keys[0] == slot));
            start += slice.Length;
        }
        Assert.Equal(expected[^1].aid, reader.LastFileSettingsAppId);
        Assert.Equal(expected[^1].files[^1], reader.LastFileSettingsFileNo);
    }

    // Guard the real upstream execution loop. It can only see a scripted reader and
    // the UID gate and the expected metadata checks. Each admitted round gets one execution.
    private sealed class ReadOnlyExecution : ITaskExecutionService, IReaderDeviceProvider
    {
        private readonly KeySlots.KeyRecordingReader reader;
        private readonly string scenario;
        private readonly TaskExecutionService service;
        private int starts;
        public int Starts => Volatile.Read(ref starts);
        internal Func<Task>? PauseAfterAdmission { get; set; }

        internal ReadOnlyExecution(KeySlots.KeyRecordingReader reader, string scenario, SecureKeyRegistry registry)
        {
            this.reader = reader;
            this.scenario = scenario;
            service = new TaskExecutionService(this, new NullDispatcherTimerAdapter(), new NullDispatcherTimerAdapter(), null, registry);
        }

        public ReaderDevice GetInstance()
        {
            Assert.Same(reader, ReaderDevice.Instance);
            return reader;
        }

        public event EventHandler<TaskExecutionCompletedEventArgs>? ExecutionCompleted
        {
            add => service.ExecutionCompleted += value;
            remove => service.ExecutionCompleted -= value;
        }

        public int CurrentTaskIndex => service.CurrentTaskIndex;
        public void HandleTaskTimeout() => service.HandleTaskTimeout();

        public async Task<TaskExecutionResult> ExecuteOnceAsync(TaskExecutionRequest request, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref starts) != 1 || request.RunSelectedOnly ||
                request.TaskDescriptors != null || !string.IsNullOrEmpty(request.ReportOutputPath))
                throw new InvalidOperationException("Unexpected lab execution.");
            var all = request.TaskHandler.TaskCollection;
            Assert.Equal(ExpectedCount(scenario), all.Count);
            var first = Assert.IsType<GenericChipTaskViewModel>(all[0]);
            Assert.Equal(TaskType_GenericChipTask.CheckUID, first.SelectedTaskType);
            Assert.Equal("$EXPECTEDUID", first.SelectedUIDOfChip);
            Assert.Equal("1", first.CurrentTaskIndex);
            Assert.Equal("Empty", first.SelectedExecuteConditionErrorLevel.ToString());
            var variables = request.VariablesFromArgs;
            if (scenario is "uid-missing" or "auto-uid-missing")
                Assert.False(variables?.ContainsKey("$EXPECTEDUID") == true);
            else Assert.Equal(scenario is "uid-wrong" or "auto-uid-wrong" ? "01020304050608" : "01020304050607",
                variables!["$EXPECTEDUID"]);
            var tasks = all.Skip(1).Cast<MifareDesfireSetupViewModel>().ToArray();
            int position = 0;
            if (IsPicc(scenario))
            {
                var card = Assert.Single(tasks);
                Assert.Equal(TaskType_MifareDesfireTask.AuthenticateApplication, card.SelectedTaskType);
                Assert.Equal(0, card.AppNumberCurrentAsInt);
                Assert.Equal("DF_KEY_AES", card.SelectedDesfireAppKeyEncryptionTypeCurrent.ToString());
            }
            else
            {
                foreach (var application in Applications(scenario))
                {
                    Assert.Equal(TaskType_MifareDesfireTask.ReadAppSettings, tasks[position].SelectedTaskType);
                    Assert.Equal(TaskType_MifareDesfireTask.CheckAppKeyCount, tasks[position + 1].SelectedTaskType);
                    for (int i = 0; i < application.files.Length; i++)
                    {
                        var file = tasks[position + 2 + i];
                        Assert.Equal(TaskType_MifareDesfireTask.CheckFileSettings, file.SelectedTaskType);
                        Assert.Equal(application.files[i].ToString(System.Globalization.CultureInfo.InvariantCulture), file.FileNumberCurrent);
                    }
                    for (int i = 0; i < 2 + application.files.Length; i++, position++)
                    {
                        Assert.Equal(application.aid, tasks[position].AppNumberCurrentAsInt);
                        Assert.Equal(application.algorithm, tasks[position].SelectedDesfireAppKeyEncryptionTypeCurrent.ToString());
                    }
                }
            }
            Assert.Equal(tasks.Length, tasks.Select(t => Assert.Single(t.KeyBindings).Reference).Distinct().Count());
            foreach (var task in tasks)
            {
                Assert.Equal(first.CurrentTaskIndex, task.SelectedExecuteConditionTaskIndex);
                Assert.Equal("NoError", task.SelectedExecuteConditionErrorLevel.ToString());
                Assert.Equal("0", task.SelectedDesfireAppKeyNumberCurrent);
                Assert.False(task.ShouldSerializeDesfireAppKeyCurrent());
                var binding = Assert.Single(task.KeyBindings);
                Assert.Equal(BridgeKeyProvider.ProviderId, binding.ProviderId);
                Assert.Equal(SecureKeySlots.DesfireAppCurrent, binding.Slot);
            }
            if (scenario == "swapped") reader.Card = new MifareDesfireChipModel("01020304050608", CARD_TYPE.DESFireEV1);
            if (PauseAfterAdmission is not null) await PauseAfterAdmission();
            return await service.ExecuteOnceAsync(request, cancellationToken);
        }
    }
}
