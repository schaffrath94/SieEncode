// Compiled into a reviewed upstream test checkout only. No installed host or hardware.
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using RFiDGear.Bridge;
using RFiDGear.Contracts;
using RFiDGear.ExtensionSdk;
using RFiDGear.Infrastructure;
using RFiDGear.Infrastructure.ExtensionHost;
using RFiDGear.Infrastructure.FileAccess;
using RFiDGear.Infrastructure.ReaderProviders;
using RFiDGear.Infrastructure.Tasks;
using RFiDGear.Services.ExternalControl;
using RFiDGear.Services.SecureKeys;
using RFiDGear.Services.TaskExecution;
using RFiDGear.ViewModel.TaskSetupViewModels;
using Xunit;

namespace RFiDGear.Tests;

public sealed partial class SieEncodeOriginalTests
{
    [Theory]
    [InlineData("flow-prepared")]
    [InlineData("flow-new")]
    [InlineData("flow-extend")]
    [InlineData("flow-collision")]
    [InlineData("flow-swapped")]
    [InlineData("flow-denied")]
    [InlineData("flow-uncertain")]
    [InlineData("flow-immediate")]
    [InlineData("flow-revoked")]
    [InlineData("flow-held")]
    [InlineData("flow-other")]
    [InlineData("flow-independent")]
    [InlineData("flow-metadata")]
    [InlineData("flow-revision")]
    [InlineData("flow-project-edit")]
    [InlineData("flow-cancel")]
    [InlineData("flow-partial-key")]
    [InlineData("flow-occupied")]
    [InlineData("flow-second")]
    [InlineData("flow-multi-new")]
    [InlineData("flow-multi-prepared")]
    [InlineData("flow-multi-extend")]
    [InlineData("flow-multi-occupied")]
    [InlineData("flow-multi-crossed")]
    [InlineData("flow-multi-revoked")]
    [InlineData("flow-backup-lost")]
    [InlineData("flow-backup-size")]
    [InlineData("flow-multi-backup-lost")]
    [InlineData("flow-multi-type")]
    public Task SyntheticCodingFlow(string scenario) => StaTestRunner.RunOnStaThreadAsync(async () =>
    {
        Assert.Contains(scenario, global::SyntheticCodingFlow.Cases);
        var flow = new global::SyntheticCodingFlow(scenario);
        var root = Directory.CreateTempSubdirectory("SieEncode-Original-Flow-");
        try
        {
            var reader = new SyntheticDesfireReader(scenario, flow);
            using var scope = ReaderDeviceScope.Use(reader);
            Assert.Same(reader, ReaderDevice.Instance);
            var provider = new BridgeKeyProvider();
            var registry = SecureKeyRegistry.Create(
                [new SecureKeyProviderRegistration(BridgeKeyProvider.ProviderId, BridgeKeyProvider.DisplayName, provider)],
                Array.Empty<Lazy<ISecureKeyProvider, ISecureKeyProviderMetadata>>());
            var execution = new FlowExecution(reader, flow, registry, root.FullName);
            var db = new DatabaseReaderWriter(new ProjectManager(root.FullName));
            using var host = new HeadlessExtensionHost(db, execution, "Lab");
            var suffix = Guid.NewGuid().ToString("N");
            using var service = new ExternalControlService(host, action => { action(); return Task.CompletedTask; },
                () => false, "2.3.0", "SieEncode.OriginalLab." + suffix, keyProvider: provider,
                journalDirectory: Path.Combine(root.FullName, "journal"));
            Assert.True(service.Start());
            service.MarkStartupComplete();
            await RunStudioClientAsync(suffix, scenario, root.FullName);
            Assert.Same(reader, ReaderDevice.Instance);
            reader.CheckFinalState();
            int expected = scenario switch
            {
                "flow-collision" or "flow-occupied" => 1,
                "flow-swapped" or "flow-denied" or "flow-uncertain" or "flow-project-edit" or "flow-cancel" => 3,
                "flow-multi-occupied" => 2,
                "flow-multi-revoked" => 12,
                "flow-multi-crossed" or "flow-multi-backup-lost" => flow.Steps().Count() - 4,
                "flow-immediate" => 4,
                "flow-revoked" or "flow-revision" => 5,
                "flow-partial-key" => 6,
                "flow-second" => flow.Steps().Count(),
                "flow-held" or "flow-other" => flow.Steps().Count() - 2,
                "flow-independent" or "flow-backup-lost" => flow.Steps().Count() - 1,
                _ => flow.Steps().Count() + 1
            };
            Assert.Equal(expected, execution.Starts);
            Assert.Equal(expected, reader.TaskProbes);
            Assert.Equal(expected, Directory.GetFiles(Path.Combine(root.FullName, "receipts"), "*.json").Length);
        }
        finally { if (root.Exists && root.LinkTarget is null) root.Delete(recursive: true); }
    });

    private sealed class FlowExecution : ITaskExecutionService, IReaderDeviceProvider
    {
        private readonly SyntheticDesfireReader reader;
        private readonly global::SyntheticCodingFlow flow;
        private readonly SyntheticStep[] steps;
        private readonly TaskExecutionService service;
        private readonly string root;
        private int starts;
        public int Starts => Volatile.Read(ref starts);

        internal FlowExecution(SyntheticDesfireReader reader, global::SyntheticCodingFlow flow, SecureKeyRegistry registry, string root)
        {
            this.reader = reader;
            this.flow = flow;
            this.root = root;
            steps = flow.Steps().ToArray();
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
            var index = Interlocked.Increment(ref starts) - 1;
            if (index > steps.Length || request.RunSelectedOnly || request.TaskDescriptors != null ||
                !string.IsNullOrEmpty(request.ReportOutputPath)) throw new InvalidOperationException("Unexpected lab execution.");
            Assert.Same(reader, ReaderDevice.Instance);
            var all = request.TaskHandler.TaskCollection;
            var metadata = index == steps.Length;
            SyntheticStep[] expected = metadata ? flow.Metadata().ToArray() : [steps[index]];
            Assert.Equal(1 + expected.Length, all.Count);
            var first = Assert.IsType<GenericChipTaskViewModel>(all[0]);
            Assert.Equal(TaskType_GenericChipTask.CheckUID, first.SelectedTaskType);
            Assert.Equal("$EXPECTEDUID", first.SelectedUIDOfChip);
            Assert.Equal("1", first.CurrentTaskIndex);
            Assert.Equal("Empty", first.SelectedExecuteConditionErrorLevel.ToString());
            Assert.Equal("01020304050607", request.VariablesFromArgs!["$EXPECTEDUID"]);
            for (int i = 0; i < expected.Length; i++)
            {
                var task = Assert.IsType<MifareDesfireSetupViewModel>(all[i + 1]);
                Assert.Equal(expected[i].Type, task.SelectedTaskType.ToString());
                Assert.Equal(first.CurrentTaskIndex, task.SelectedExecuteConditionTaskIndex);
                Assert.Equal("NoError", task.SelectedExecuteConditionErrorLevel.ToString());
                Assert.NotEmpty(task.KeyBindings);
                foreach (var binding in task.KeyBindings)
                {
                    Assert.Equal(BridgeKeyProvider.ProviderId, binding.ProviderId);
                    var prefix = metadata ? "check/" : "job/";
                    Assert.True(binding.Reference.StartsWith(prefix, StringComparison.Ordinal) &&
                        Guid.TryParseExact(binding.Reference.AsSpan(prefix.Length), "N", out _));
                }
                if (expected[i].Type is "AppExistCheck" or "CreateApplication")
                {
                    Assert.Equal(0, task.AppNumberCurrentAsInt);
                    Assert.Equal(expected[i].Aid, task.AppNumberNewAsInt);
                }
                else if (expected[i].Type.StartsWith("PICC", StringComparison.Ordinal))
                {
                    Assert.False(flow.Extension);
                    Assert.Equal(0, task.AppNumberCurrentAsInt);
                }
                else Assert.Equal(expected[i].Aid, task.AppNumberCurrentAsInt);
                if (expected[i].File is { } file)
                {
                    Assert.Equal(file.Id, task.FileNumberCurrentAsInt);
                    Assert.Equal(file.Size, task.FileSizeCurrentAsInt);
                    Assert.Equal(file.Backup ? 1 : 0, (int)task.SelectedDesfireFileType);
                }
                if (expected[i].Type == "WriteData")
                {
                    Assert.True(task.RefreshDesfireDataFromFileBeforeWrite);
                    Assert.True(IsFixturePath(task.DesfireDataFilePath, false));
                }
                if (expected[i].Type == "ReadData")
                {
                    Assert.True(task.OverwriteReadDataFileOnRead);
                    Assert.True(IsFixturePath(task.DesfireReadDataFilePath, true));
                }
            }
            reader.BeginStep(expected[0].Type);
            var result = await service.ExecuteOnceAsync(request, cancellationToken);
            if (index == steps.Length - flow.Files.Length * 2 - 1) reader.AwaitRemoval();
            return result;
        }

        private bool IsFixturePath(string path, bool readback)
        {
            if (!Path.IsPathFullyQualified(path) || Path.GetExtension(path) != ".hex" ||
                File.Exists(path) == readback || Directory.Exists(path)) return false;
            var relative = Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar);
            if (relative.Length < 4 || !relative[0].StartsWith("SieEncode-Original-Project-", StringComparison.Ordinal) ||
                relative.Any(p => p is "." or ".." or "")) return false;
            for (var dir = Directory.GetParent(path); dir != null; dir = dir.Parent)
            {
                if (dir.LinkTarget is not null) return false;
                if (string.Equals(dir.FullName, root, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }
    }
}
