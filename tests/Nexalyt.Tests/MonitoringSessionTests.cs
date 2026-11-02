using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Contracts;
using Nexalyt.Desktop;
using Nexalyt.Domain;

namespace Nexalyt.Tests;

[TestClass]
public sealed class MonitoringSessionTests
{
    [TestMethod]
    public async Task DefaultCannotStartMonitoringOrReadHardware()
    {
        var provider = new SuppliedProvider();
        await using var model = new MainViewModel(provider);
        Assert.IsFalse(model.CanStartMonitoring);
        Assert.ThrowsExactly<InvalidOperationException>(() => model.StartMonitoringAsync());
        Assert.AreEqual(0, provider.Calls);
    }

    [TestMethod]
    public async Task ImmediateCloseOwnsStartTaskAndPreventsFirstProviderCall()
    {
        await RunOnUiAsync(async () =>
        {
            var provider = new SuppliedProvider();
            await using var model = new MainViewModel(provider, enableMonitoring: true);
            var run = model.StartMonitoringAsync();
            await model.StopAsync();
            Assert.IsTrue(run.IsCompleted);
            await run;
            Assert.AreEqual(0, provider.Calls);
            Assert.AreEqual(DashboardState.Stopped, model.State);
            Assert.IsFalse(model.CanStopMonitoring);
            Assert.IsFalse(model.CanStartMonitoring);
            Assert.AreEqual(0, model.HistoryFrameCount);
        });
    }

    [TestMethod]
    public async Task InitialNotificationFailureStillDisposesSessionAndCompletesStop()
    {
        await RunOnUiAsync(async () =>
        {
            var provider = new SuppliedProvider();
            await using var model = new MainViewModel(provider, enableMonitoring: true);
            var injected = false;
            model.PropertyChanged += (_, args) =>
            {
                if (!injected && args.PropertyName == nameof(MainViewModel.CanStopMonitoring) && model.CanStopMonitoring)
                {
                    injected = true;
                    throw new InvalidOperationException("SuppliedNotificationFault");
                }
            };
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => model.StartMonitoringAsync());
            Assert.IsTrue(injected);
            Assert.IsFalse(model.CanStopMonitoring, "The initial notification cannot strand the owned session/CTS.");
            Assert.IsFalse(model.CanStartMonitoring);
            Assert.AreEqual(0, provider.Calls);
            await model.StopAsync();
            Assert.AreEqual(DashboardState.Stopped, model.State);
        });
    }

    [STATestMethod(UseSTASynchronizationContext = true)]
    [DoNotParallelize]
    [DataRow(false)]
    [DataRow(true)]
    public async Task CompiledWpfControlsStartStopAndRetainHistoryWithoutShowingAWindow(bool completeBoundedRun)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var provider = new SuppliedProvider
        {
            BeforeRead = completeBoundedRun ? null : async token => { entered.TrySetResult(); await Task.Delay(Timeout.Infinite, token); }
        };
        await using var model = new MainViewModel(provider, new FastDelayClock(), enableMonitoring: true);
        var window = new MainWindow(model);
        var start = (Button)window.FindName("StartMonitoringButton");
        var stop = (Button)window.FindName("StopMonitoringButton");
        var grid = (DataGrid)window.FindName("HistoryGrid");
        void PumpBindings() => window.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (model.State == DashboardState.Stopped && !model.CanStopMonitoring) { finished.TrySetResult(); }
        }
        model.PropertyChanged += Changed;
        var closed = false;
        window.Closed += (_, _) => closed = true;
        try
        {
            PumpBindings();
            Assert.IsFalse(window.IsVisible);
            Assert.IsFalse(model.RequiresPowerNotifications);
            Assert.IsTrue(start.IsEnabled);
            Assert.IsFalse(stop.IsEnabled);
            Assert.IsTrue(model.Cards.All(card => card.StatusText.Contains("Start Monitoring", StringComparison.Ordinal)));
            start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); // Real compiled event connector; supplied data only.
            if (!completeBoundedRun)
            {
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
                PumpBindings();
                Assert.IsFalse(start.IsEnabled);
                Assert.IsTrue(stop.IsEnabled);
                stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            await finished.Task.WaitAsync(TimeSpan.FromSeconds(5));
            PumpBindings();
            Assert.AreEqual(completeBoundedRun ? 30 : 1, provider.Calls);
            Assert.AreEqual(completeBoundedRun ? 30 : 0, model.HistoryFrameCount);
            Assert.AreEqual(model.HistoryFrameCount, grid.Items.Count);
            Assert.IsFalse(start.IsEnabled);
            Assert.IsFalse(stop.IsEnabled);
            Assert.IsFalse(window.IsVisible);
        }
        finally
        {
            await model.StopAsync();
            model.PropertyChanged -= Changed;
            window.DataContext = null;
            window.Close();
            PumpBindings(); // Drain the production deferred-close continuation without a shown Window or OS input.
        }
        Assert.IsTrue(closed);
        Assert.AreEqual(0, model.HistoryFrameCount);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ExplicitSessionIsSequentialBoundedAndRetainsInspectableHistory(bool minimized)
    {
        await RunOnUiAsync(async () =>
        {
            var provider = new SuppliedProvider();
            var clock = new FastDelayClock();
            await using var model = new MainViewModel(provider, clock, enableMonitoring: true) { IsMinimized = minimized };
            Assert.IsTrue(model.CanStartMonitoring);
            Assert.IsFalse(model.CanRefresh);
            var run = model.StartMonitoringAsync();
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => model.LoadAsync(CancellationToken.None));
            Assert.ThrowsExactly<InvalidOperationException>(() => model.StartMonitoringAsync());
            await run;
            Assert.AreEqual(30, provider.Calls);
            Assert.AreEqual(30, model.MonitoringSamples);
            Assert.AreEqual(30, model.HistoryFrameCount);
            Assert.AreEqual(30, model.HistoryReadings.Count);
            Assert.AreEqual(DashboardState.Stopped, model.State);
            Assert.IsFalse(model.CanStartMonitoring);
            Assert.IsFalse(model.CanStopMonitoring);
            StringAssert.Contains(model.RefreshGuidance, "30-sample Development Lab session is complete");
            StringAssert.Contains(model.RefreshGuidance, "history is available");
            Assert.IsTrue(clock.Delays.All(delay => delay == TimeSpan.FromSeconds(minimized ? 3 : 1)));
            model.ClearHistory();
            Assert.AreEqual(0, model.HistoryFrameCount);
        });
    }

    [TestMethod]
    public async Task StopCancelsActiveReadAndPreventsLatePublicationOrRestart()
    {
        await RunOnUiAsync(async () =>
        {
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var provider = new SuppliedProvider { BeforeRead = async token => { entered.TrySetResult(); await Task.Delay(Timeout.Infinite, token); } };
            await using var model = new MainViewModel(provider, enableMonitoring: true);
            var run = model.StartMonitoringAsync();
            await entered.Task;
            await model.StopMonitoringAsync();
            await run;
            Assert.AreEqual(1, provider.Calls);
            Assert.AreEqual(0, model.MonitoringSamples);
            Assert.AreEqual(0, model.HistoryFrameCount);
            Assert.IsTrue(model.Cards.All(card => card.ValueText == "N/A"));
            Assert.IsFalse(model.CanStartMonitoring);
        });
    }

    [TestMethod]
    public async Task FaultStopsSessionPreservesAcceptedHistoryAndReason()
    {
        await RunOnUiAsync(async () =>
        {
            var provider = new SuppliedProvider { FaultAfter = 1 };
            await using var model = new MainViewModel(provider, new FastDelayClock(), enableMonitoring: true);
            await model.StartMonitoringAsync();
            Assert.AreEqual(2, provider.Calls);
            Assert.AreEqual(1, model.MonitoringSamples);
            Assert.AreEqual(1, model.HistoryFrameCount);
            Assert.IsTrue(model.Cards.All(card => card.ValueText == "N/A" && card.Reason == "ObservationReadFailed"));
            Assert.IsFalse(model.CanStartMonitoring);
            StringAssert.Contains(model.RefreshGuidance, "ended after a read failure");
        });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task StopBetweenSamplesCancelsDelayAndClearCannotResetActiveHistory(bool cancelEntryPoint)
    {
        await RunOnUiAsync(async () =>
        {
            var provider = new SuppliedProvider();
            var clock = new FastDelayClock { HoldDelay = true };
            await using var model = new MainViewModel(provider, clock, enableMonitoring: true);
            var run = model.StartMonitoringAsync();
            try
            {
                await clock.DelayEntered.Task.WaitAsync(TimeSpan.FromSeconds(3));
                Assert.AreEqual(1, model.MonitoringSamples);
                Assert.AreEqual(1, model.HistoryFrameCount);
                Assert.IsFalse(model.CanCancel); // Monitoring has one Stop action, never a competing Cancel Refresh.
                Assert.IsTrue(model.CanStopMonitoring);
                Assert.IsFalse(model.CanClearHistory);
                Assert.ThrowsExactly<InvalidOperationException>(model.ClearHistory);
                Assert.AreEqual(1, model.HistoryFrameCount);
                if (cancelEntryPoint) { await model.CancelRefreshAsync(); }
                else { await model.StopMonitoringAsync(); }
                Assert.IsTrue(run.IsCompleted);
                Assert.AreEqual(DashboardState.Stopped, model.State);
            }
            finally { await model.StopMonitoringAsync(); }
            await run;
            Assert.AreEqual(1, provider.Calls);
            Assert.AreEqual(DashboardState.Stopped, model.State);
            Assert.AreEqual(1, model.HistoryFrameCount);
            Assert.IsTrue(model.CanClearHistory);
            Assert.IsFalse(model.CanStartMonitoring);
            model.ClearHistory();
            Assert.AreEqual(0, model.HistoryFrameCount);
        });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task StopOrCloseOwnsUncooperativeReadUntilLateResultDrains(bool close)
    {
        await RunOnUiAsync(async () =>
        {
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var provider = new SuppliedProvider();
            provider.BeforeRead = async _ =>
            {
                if (provider.Calls == 2) { entered.TrySetResult(); await release.Task; } // Deliberately ignores cancellation.
            };
            await using var model = new MainViewModel(provider, new FastDelayClock(), enableMonitoring: true);
            var run = model.StartMonitoringAsync();
            Task? stop = null;
            try
            {
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
                Assert.AreEqual(1, model.MonitoringSamples);
                Assert.IsFalse(model.CanCancel);
                StringAssert.Contains(model.RefreshGuidance, "monitoring is active");
                stop = close ? model.StopAsync() : model.StopMonitoringAsync();
                Assert.IsFalse(stop.IsCompleted);
                Assert.IsFalse(model.CanStartMonitoring);
                Assert.IsFalse(model.CanClearHistory);
                Assert.ThrowsExactly<InvalidOperationException>(model.ClearHistory);
            }
            finally
            {
                release.TrySetResult();
                if (stop is not null) { await stop.WaitAsync(TimeSpan.FromSeconds(3)); }
                await run.WaitAsync(TimeSpan.FromSeconds(3));
            }

            Assert.AreEqual(2, provider.Calls);
            Assert.AreEqual(1, model.MonitoringSamples);
            Assert.AreEqual(close ? 0 : 1, model.HistoryFrameCount);
            if (!close) { Assert.AreEqual(0L, model.HistoryReadings.Single().Sequence); }
            Assert.IsTrue(model.Cards.All(card => card.ValueText == "N/A"));
            Assert.AreEqual(DashboardState.Stopped, model.State);
            Assert.IsFalse(model.CanStopMonitoring);
            Assert.ThrowsExactly<InvalidOperationException>(() => model.StartMonitoringAsync());
        });
    }

    private static async Task RunOnUiAsync(Func<Task> action)
    {
        await Task.Run(() => { using var context = new DashboardTests.FixtureUiContext(); context.Run(action); })
            .WaitAsync(TimeSpan.FromSeconds(10));
    }

    private sealed class FastDelayClock : TimeProvider
    {
        public List<TimeSpan> Delays { get; } = [];
        public bool HoldDelay { get; init; }
        public TaskCompletionSource DelayEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Delays.Add(dueTime);
            var timer = new Timer(callback, state, HoldDelay ? Timeout.InfiniteTimeSpan : TimeSpan.FromMilliseconds(2), Timeout.InfiniteTimeSpan);
            DelayEntered.TrySetResult();
            return timer;
        }
    }

    private sealed class SuppliedProvider : IObservationProvider
    {
        private readonly Guid _session = Guid.NewGuid();
        public string Id => "supplied-monitoring/v1";
        public IReadOnlyList<MetricCapability> Capabilities { get; } = [new("cpu.utilization", "%", "SuppliedOnly", "test-only")];
        public int Calls { get; private set; }
        public int FaultAfter { get; init; } = int.MaxValue;
        public Func<CancellationToken, Task>? BeforeRead { get; set; }
        public async ValueTask<IReadOnlyList<MetricObservation>> ReadAsync(CancellationToken cancellationToken)
        {
            var sequence = Calls++;
            if (BeforeRead is { } read) { await read(cancellationToken); }
            if (sequence >= FaultAfter) { throw new InvalidOperationException("SuppliedFaultOnly"); }
            var capability = Capabilities[0];
            return Array.AsReadOnly<MetricObservation>([new(_session, "fixture", "fixture/v1", capability,
                sequence, 10 + sequence * 20, 20 + sequence * 20, 1000, null, 0,
                new(capability.MetricId, 42, "%", DateTimeOffset.UnixEpoch, Id, MeasurementQuality.Synthetic, "FixtureOnly"))]);
        }
    }
}
