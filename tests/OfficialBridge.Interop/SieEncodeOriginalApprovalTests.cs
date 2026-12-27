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
using RFiDGear.Services.ExternalControl;
using RFiDGear.Services.SecureKeys;
using RFiDGear.Services.TaskExecution;
using Xunit;

namespace RFiDGear.Tests;

public sealed partial class SieEncodeOriginalTests
{
    [Theory]
    [InlineData("auto-library")]
    [InlineData("auto-different")]
    [InlineData("auto-swapped")]
    [InlineData("auto-revoked")]
    [InlineData("auto-revoked-before-approval")]
    [InlineData("auto-expired")]
    [InlineData("auto-disconnect")]
    [InlineData("auto-uid-missing")]
    [InlineData("auto-uid-wrong")]
    public Task EndToEndCardApproval(string scenario) =>
        AutoMode.AutoModeMainWindowTests.WithViewModel(async (view, _, window, _) =>
        {
            var root = Directory.CreateTempSubdirectory("SieEncode-Original-Card-");
            var gate = new TaskCompletionSource<TaskExecutionResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                var reader = TestCard(scenario == "auto-different");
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
                var client = RunStudioClientAsync(suffix, scenario, root.FullName);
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
                await client;
                while (view.AutoMode.IsEnabled) await Task.Delay(10, deadline.Token);
                Assert.Equal(1, loop.Starts);
                Assert.Equal(scenario == "auto-swapped" ? 0 : 1, reader.CallsOf("GetMiFareDESFireChipAppIDs").Count);
                if (scenario == "auto-swapped") Assert.Empty(reader.Calls);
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
                root.Delete(recursive: true);
            }
        });
}
