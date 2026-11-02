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
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Delays.Add(dueTime);
            return new Timer(callback, state, TimeSpan.FromMilliseconds(2), Timeout.InfiniteTimeSpan);
        }
    }

    private sealed class SuppliedProvider : IObservationProvider
    {
        private readonly Guid _session = Guid.NewGuid();
        public string Id => "supplied-monitoring/v1";
        public IReadOnlyList<MetricCapability> Capabilities { get; } = [new("cpu.utilization", "%", "SuppliedOnly", "test-only")];
        public int Calls { get; private set; }
        public int FaultAfter { get; init; } = int.MaxValue;
        public Func<CancellationToken, Task>? BeforeRead { get; init; }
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
