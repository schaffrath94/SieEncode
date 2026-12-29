// Imported only into reviewed, isolated upstream test builds.
using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using RFiDGear.Contracts;
using RFiDGear.ExtensionSdk;
using RFiDGear.Infrastructure;
using RFiDGear.Infrastructure.ReaderProviders;
using RFiDGear.Models;
using RFiDGear.Services.ExternalControl;
using RFiDGear.Services.SecureKeys;
using RFiDGear.Services.TaskExecution;
using Xunit;

namespace RFiDGear.Tests;

public sealed partial class SieEncodeOriginalTests
{
    [Theory]
    [InlineData("reader-only")]
    [InlineData("reader-empty")]
    [InlineData("reader-ev2")]
    [InlineData("reader-unknown")]
    [InlineData("reader-multiple")]
    [InlineData("auto-library")]
    [InlineData("auto-picc")]
    [InlineData("auto-picc-revoked")]
    [InlineData("auto-multi")]
    [InlineData("auto-multi-different")]
    [InlineData("auto-multi-revoked")]
    [InlineData("auto-different")]
    [InlineData("auto-swapped")]
    [InlineData("auto-revoked")]
    [InlineData("auto-revoked-before-approval")]
    [InlineData("auto-expired")]
    [InlineData("auto-disconnect")]
    [InlineData("auto-uid-missing")]
    [InlineData("auto-uid-wrong")]
    [InlineData("recheck-match")]
    [InlineData("recheck-different")]
    [InlineData("recheck-held")]
    [InlineData("recheck-other")]
    [InlineData("recheck-revoked")]
    public Task EndToEndCardApproval(string scenario) =>
        AutoMode.AutoModeMainWindowTests.WithViewModel(async (view, _, window, _) =>
        {
            var root = Directory.CreateTempSubdirectory("SieEncode-Original-Card-");
            Task child = Task.CompletedTask;
            var gate = new TaskCompletionSource<TaskExecutionResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                var reader = TestCard(scenario == "auto-different");
                if (scenario == "reader-empty") reader.Card = new GenericChipModel();
                if (scenario == "reader-ev2") reader.Card = new GenericChipModel("00010203040506", CARD_TYPE.DESFireEV2_4K);
                if (scenario == "reader-unknown") reader.Card = new GenericChipModel("01234567", (CARD_TYPE)0x5001);
                if (scenario == "reader-multiple")
                    reader.Card = new GenericChipModel("01234567", CARD_TYPE.DESFireEV1)
                    {
                        Childs = [new GenericChipModel("10111213", CARD_TYPE.Mifare1K)]
                    };
                using var scope = ReaderDeviceScope.Use(reader);
                Assert.Same(reader, ReaderDevice.Instance);
                var provider = new BridgeKeyProvider();
                var registry = SecureKeyRegistry.Create(
                    [new SecureKeyProviderRegistration(BridgeKeyProvider.ProviderId, BridgeKeyProvider.DisplayName, provider)],
                    Array.Empty<Lazy<ISecureKeyProvider, ISecureKeyProviderMetadata>>());
                var loop = new ReadOnlyExecution(reader, scenario == "auto-swapped" ? "swapped" : scenario, registry);
                window.Gate = gate.Task;
                window.OnExecute = _ => gate.Task.GetAwaiter().GetResult();

                // Use the window's real marker. Never tell the key channel a
                // request came from automatic mode just because we expect it to.
                var marker = Assert.IsType<WindowRunMarker>(view.GetType()
                    .GetField("_windowRuns", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(view));
                var dispatcher = Dispatcher.CurrentDispatcher;
                var suffix = Guid.NewGuid().ToString("N");
                using var service = new ExternalControlService(view.ExtensionHost, action => dispatcher.InvokeAsync(action).Task,
                    () => false, "1.0", "SieEncode.OriginalLab." + suffix,
                    journalDirectory: Path.Combine(root.FullName, "journal"),
                    keyProvider: provider, windowRunSource: marker.SourceOf, runFacts: view.RunFacts);
                Assert.True(service.Start());
                service.MarkStartupComplete();

                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(40));
                using var ready = scenario.StartsWith("recheck-", StringComparison.Ordinal)
                    ? new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\SieEncode.OriginalLab." + suffix + ".fixture")
                    : null;
                var client = child = RunStudioClientAsync(suffix, scenario, root.FullName);
                if (scenario.StartsWith("reader-", StringComparison.Ordinal))
                {
                    await client;
                    Assert.False(view.AutoMode.IsEnabled);
                    Assert.Empty(window.Requests);
                    Assert.Equal(0, view.ExtensionHost.Project.TaskCount);
                    Assert.Equal(0, loop.Starts);
                    Assert.Equal(1, reader.ReadChipCalls);
                    Assert.Empty(reader.Calls);
                    return;
                }
                while (!view.AutoMode.IsEnabled && !client.IsCompleted)
                    await Task.Delay(20, deadline.Token);
                if (client.IsCompleted) await client;
                Assert.True(view.AutoMode.IsEnabled);
                var tick = view.AutoMode.TickAsync();
                while (window.Requests.Count == 0 && !client.IsCompleted && !tick.IsCompleted)
                    await Task.Delay(10, deadline.Token);
                if (scenario is "auto-disconnect" or "auto-expired" or "auto-revoked-before-approval")
                {
                    Assert.Empty(window.Requests);
                    await client.WaitAsync(deadline.Token);
                    await tick.WaitAsync(deadline.Token);
                    while (view.AutoMode.IsEnabled) await Task.Delay(10, deadline.Token);
                    Assert.Empty(window.Requests);
                    Assert.Equal(0, loop.Starts);
                    Assert.Empty(reader.Calls);
                    Assert.True(reader.ReadChipCalls > 0);
                    return;
                }
                if (client.IsCompleted || tick.IsCompleted) await client;
                var request = Assert.Single(window.Requests);
                Assert.Equal("01020304050607", request.ExpectedCardUid);
                Assert.Empty(reader.Calls);
                if (scenario == "auto-swapped")
                {
                    var failure = await Assert.ThrowsAsync<RFiDGear.Services.AutoMode.ApprovedCardChangedException>(
                        () => loop.ExecuteOnceAsync(request));
                    gate.SetException(failure);
                }
                else gate.SetResult(await loop.ExecuteOnceAsync(request));
                await tick.WaitAsync(deadline.Token);
                if (ready is not null)
                {
                    Assert.Single(reader.CallsOf("GetMifareDesfireFileSettings"));
                    Assert.Equal(1, loop.Starts);
                    // Stopping and restarting automatic mode does not clear a held card.
                    // Give its real controller one tick before the first connection closes.
                    var card = reader.Card;
                    if (scenario != "recheck-held") reader.Card = new GenericChipModel();
                    int afterRun = reader.ReadChipCalls;
                    await view.AutoMode.TickAsync().WaitAsync(deadline.Token);
                    Assert.True(reader.ReadChipCalls > afterRun);
                    Assert.Single(window.Requests);
                    ready.Set();
                    while (view.AutoMode.IsEnabled && !client.IsCompleted) await Task.Delay(10, deadline.Token);
                    if (client.IsCompleted) await client;

                    int before = reader.ReadChipCalls;
                    ready.Set();
                    while (reader.ReadChipCalls == before && !client.IsCompleted) await Task.Delay(10, deadline.Token);
                    if (client.IsCompleted) await client;
                    Assert.True(reader.ReadChipCalls > before);
                    if (scenario != "recheck-held")
                    {
                        reader.Card = scenario == "recheck-other"
                            ? new MifareDesfireChipModel("01020304050608", CARD_TYPE.DESFireEV1) : card;
                        if (scenario == "recheck-different") reader.FileSettings = TestCard(true).FileSettings;
                        gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
                        window.Gate = gate.Task;
                        ready.Set();
                        if (scenario != "recheck-other")
                        {
                            while (!view.AutoMode.IsEnabled && !client.IsCompleted) await Task.Delay(10, deadline.Token);
                            if (client.IsCompleted) await client;
                            Assert.True(view.AutoMode.IsEnabled);
                            var secondTick = view.AutoMode.TickAsync();
                            if (scenario != "recheck-revoked")
                            {
                                while (window.Requests.Count == 1 && !client.IsCompleted && !secondTick.IsCompleted)
                                    await Task.Delay(10, deadline.Token);
                                if (client.IsCompleted) await client;
                                Assert.Equal(2, window.Requests.Count);
                                var second = window.Requests[1];
                                Assert.NotEqual(request.RunId, second.RunId);
                                Assert.Equal(request.ExpectedCardUid, second.ExpectedCardUid);
                                var verification = new ReadOnlyExecution(reader, scenario, registry);
                                gate.SetResult(await verification.ExecuteOnceAsync(second));
                                Assert.Equal(1, verification.Starts);
                            }
                            await secondTick.WaitAsync(deadline.Token);
                        }
                    }
                    await client.WaitAsync(deadline.Token);
                    while (view.AutoMode.IsEnabled) await Task.Delay(10, deadline.Token);
                    int expected = scenario is "recheck-match" or "recheck-different" ? 2 : 1;
                    Assert.Equal(expected, window.Requests.Count);
                    Assert.Equal(expected, reader.CallsOf("GetMiFareDESFireChipAppIDs").Count);
                    Assert.Equal(expected, reader.CallsOf("GetMifareDesfireFileSettings").Count);
                    return;
                }
                await client;
                while (view.AutoMode.IsEnabled) await Task.Delay(10, deadline.Token);
                Assert.Equal(1, loop.Starts);
                Assert.Equal(scenario == "auto-swapped" ? 0 : 1, reader.CallsOf("GetMiFareDESFireChipAppIDs").Count);
                if (IsPicc(scenario)) AssertPiccRead(reader, scenario);
                else if (IsMulti(scenario)) AssertMultiRead(reader, scenario);
                else if (scenario == "auto-swapped") Assert.Empty(reader.Calls);
                else if (scenario is "auto-uid-missing" or "auto-uid-wrong")
                    Assert.All(reader.Calls, c => Assert.Equal("GetMiFareDESFireChipAppIDs", c.Method));
                else if (scenario == "auto-revoked")
                {
                    Assert.Single(reader.CallsOf("GetMifareDesfireAppSettings"));
                    Assert.Empty(reader.CallsOf("GetMifareDesfireFileSettings"));
                }
                else Assert.Single(reader.CallsOf("GetMifareDesfireFileSettings"));
            }
            finally
            {
                gate.TrySetCanceled();
                // Preserve an earlier assertion and wait for the bounded client to
                // release its open archive before deleting our own temporary lab.
                await child.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                root.Delete(recursive: true);
            }
        });
}
