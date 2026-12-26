// Compiled into a reviewed upstream test checkout only. No installed host or hardware.
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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
    [InlineData("match")]
    [InlineData("different")]
    [InlineData("denied")]
    [InlineData("swapped")]
    [InlineData("revision")]
    [InlineData("reconnect")]
    [InlineData("library")]
    [InlineData("revoked")]
    [InlineData("interrupted")]
    public Task EndToEndReadOnly(string scenario) => StaTestRunner.RunOnStaThreadAsync(async () =>
    {
        var root = Directory.CreateTempSubdirectory("SieEncode-Original-Read-");
        try
        {
            var reader = new KeySlots.KeyRecordingReader
            {
                Card = new GenericChipModel("01020304050607", CARD_TYPE.DESFireEV1),
                KeySettings = 5, MaxNumberOfKeys = 4,
                FileSettings = new DESFireFileSettings
                {
                    FileType = 0, comSett = 0, accessRights = [0x23, 0x01],
                    dataFile = new DataFileSetting { fileSize = scenario == "different" ? 80u : 79u }
                }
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
            ExternalControlService CreateBridge() => new(host, action => { action(); return Task.CompletedTask; },
                () => false, "1.0", "SieEncode.OriginalLab." + suffix, keyProvider: provider,
                journalDirectory: Path.Combine(root.FullName, "journal"));
            using (var service = CreateBridge())
            {
                Assert.True(service.Start());
                service.MarkStartupComplete();
                await RunStudioClientAsync(suffix, scenario, root.FullName);
                if (scenario == "interrupted")
                    await RunStudioClientAsync(suffix, "afterClientExit", root.FullName);
            }
            if (scenario == "interrupted")
            {
                // A fresh service recovers the journal, not the in-memory task evidence.
                using var restarted = CreateBridge();
                Assert.True(restarted.Start());
                restarted.MarkStartupComplete();
                await RunStudioClientAsync(suffix, "afterBridgeRestart", root.FullName);
            }

            Assert.Equal(3, host.Project.TaskCount);
            Assert.Same(reader, ReaderDevice.Instance);
            Assert.Equal(scenario == "revision" ? 0 : 1, execution.Starts);
            Assert.True(reader.ReadChipCalls > 0);
            // startRun hydrates the DESFire model before the first bound task,
            // even if its key request is later refused. Record this boundary explicitly.
            int listings = reader.CallsOf("GetMiFareDESFireChipAppIDs").Count;
            Assert.Equal(scenario == "revision" ? 0 : 1, listings);
            if (scenario == "revoked")
            {
                Assert.Single(reader.CallsOf("GetMifareDesfireAppSettings"));
                Assert.Empty(reader.CallsOf("GetMifareDesfireFileSettings"));
            }
            else if (scenario is "revision" or "swapped" or "denied" or "interrupted")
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

    // Guard the real upstream execution loop. It can only see a scripted reader and
    // this specific three-task project. A second execution is always a test failure.
    private sealed class ReadOnlyExecution : ITaskExecutionService, IReaderDeviceProvider
    {
        private readonly KeySlots.KeyRecordingReader reader;
        private readonly string scenario;
        private readonly TaskExecutionService service;
        private int starts;
        public int Starts => Volatile.Read(ref starts);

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

        public Task<TaskExecutionResult> ExecuteOnceAsync(TaskExecutionRequest request, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref starts) != 1 || request.RunSelectedOnly ||
                request.TaskDescriptors != null || !string.IsNullOrEmpty(request.ReportOutputPath))
                throw new InvalidOperationException("Unexpected lab execution.");
            var tasks = request.TaskHandler.TaskCollection.Cast<MifareDesfireSetupViewModel>().ToArray();
            Assert.Equal(new[] { TaskType_MifareDesfireTask.ReadAppSettings, TaskType_MifareDesfireTask.CheckAppKeyCount,
                TaskType_MifareDesfireTask.CheckFileSettings }, tasks.Select(t => t.SelectedTaskType));
            foreach (var task in tasks)
            {
                Assert.Equal(0x010203, task.AppNumberCurrentAsInt);
                var binding = Assert.Single(task.KeyBindings);
                Assert.Equal(BridgeKeyProvider.ProviderId, binding.ProviderId);
                Assert.Equal(SecureKeySlots.DesfireAppCurrent, binding.Slot);
            }
            if (scenario == "swapped") reader.Card = new GenericChipModel("01020304050608", CARD_TYPE.DESFireEV1);
            return service.ExecuteOnceAsync(request, cancellationToken);
        }
    }
}
