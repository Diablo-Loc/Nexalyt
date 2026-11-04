using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Contracts;
using Nexalyt.Desktop;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
public sealed class DashboardTests
{
    [TestMethod]
    public async Task InactiveTypedDefaultKeepsReasonsAndNeverClaimsNativeSource()
    {
        IObservationProvider provider = new InactiveMeasurementProvider(TimeProvider.System);
        await using var model = new MainViewModel(provider);
        Assert.AreEqual(DashboardState.Idle, model.State);
        StringAssert.Contains(model.RefreshGuidance, "Choose Refresh");
        Assert.IsTrue(model.Cards.All(card => card.ValueText == "N/A"));
        await model.LoadAsync(CancellationToken.None);
        Assert.AreEqual(DashboardState.Ready, model.State);
        StringAssert.Contains(model.RefreshGuidance, "inactive by design");
        StringAssert.Contains(model.RefreshGuidance, "cannot activate adapters");
        StringAssert.Contains(model.Cards[0].StatusText, "Live monitoring is not enabled");
        StringAssert.Contains(model.ReadingSummary, "Measured: 0; Synthetic: 0; Unavailable: 3; Invalid: 0; Stale: 0");
        Assert.HasCount(3, model.Cards);
        Assert.IsTrue(model.Cards.All(card => card.ValueText == "N/A" && card.Reason == "LiveAdapterNotActivated" &&
            card.Observation?.Capability.Api == "NotActivated" && card.ProviderId == "inactive/v1"));
        model.ExpireReadings();
        Assert.IsTrue(model.Cards.All(card => card.Quality == MeasurementQuality.Unavailable));
    }

    [TestMethod]
    public async Task CardsShowSourceSessionQualityTimingAndRealZero()
    {
        var provider = new FixtureProvider();
        var clock = new FixtureClock();
        provider.Read = _ => ValueTask.FromResult<IReadOnlyList<MetricObservation>>(provider.Batch(value: 0));
        await using var model = new MainViewModel(provider, clock);
        var changed = new List<string?>();
        model.PropertyChanged += (_, args) => changed.Add(args.PropertyName);
        await model.LoadAsync(CancellationToken.None);
        var card = model.Cards[0];
        Assert.AreEqual("CPU utilization", card.Title);
        Assert.AreEqual("0", card.ValueText);
        Assert.AreEqual("%", card.Unit);
        Assert.AreEqual(MeasurementQuality.Synthetic, card.Quality);
        StringAssert.Contains(card.SourceDetails, provider.Id);
        StringAssert.Contains(card.SourceDetails, "SuppliedFixture");
        StringAssert.Contains(card.SourceDetails, provider.Session.ToString("D"));
        StringAssert.Contains(card.SourceDetails, "sequence 0");
        StringAssert.Contains(card.TimingDetails, "UTC 2026-10-21T00:00:00.0000000+00:00");
        StringAssert.Contains(card.TimingDetails, "monotonic 10..20 @ 1000 Hz");
        StringAssert.Contains(model.ReadingsText, "0 % [Synthetic]");
        Assert.IsTrue(model.CanRefresh);
        Assert.IsFalse(model.CanCancel);
        CollectionAssert.Contains(changed, nameof(MainViewModel.Cards));
        CollectionAssert.Contains(changed, nameof(MainViewModel.ReadingsText));
        CollectionAssert.Contains(changed, nameof(MainViewModel.CanRefresh));
        CollectionAssert.Contains(changed, nameof(MainViewModel.ReadingSummary));
        CollectionAssert.Contains(changed, nameof(MainViewModel.RefreshGuidance));
        StringAssert.Contains(model.ReadingSummary, "Measured: 0; Synthetic: 2");
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<MetricCard>)model.Cards).Clear());
    }

    [TestMethod]
    [DataRow(MeasurementQuality.Unavailable, "AccessDenied")]
    [DataRow(MeasurementQuality.Unavailable, "CpuWarmupRequired")]
    [DataRow(MeasurementQuality.Unavailable, "CpuSamplingGap")]
    [DataRow(MeasurementQuality.Unavailable, "BatteryAbsent")]
    [DataRow(MeasurementQuality.Invalid, "CpuCounterReset")]
    [DataRow(MeasurementQuality.Stale, "SourceStale")]
    public async Task NonNumericSourceStatesStayMissingWithTheirReason(MeasurementQuality quality, string reason)
    {
        var provider = new FixtureProvider();
        provider.Read = _ => ValueTask.FromResult<IReadOnlyList<MetricObservation>>(provider.Batch(quality: quality, reason: reason));
        await using var model = new MainViewModel(provider);
        await model.LoadAsync(CancellationToken.None);
        Assert.AreEqual("N/A", model.Cards[0].ValueText);
        Assert.AreEqual(quality, model.Cards[0].Quality);
        Assert.AreEqual(reason, model.Cards[0].Reason);
    }

    [TestMethod]
    public async Task DisplayExpiryUsesMonotonicTimeAndDoesNotRewriteSourceObservation()
    {
        var provider = new FixtureProvider();
        var clock = new FixtureClock();
        await using var model = new MainViewModel(provider, clock, TimeSpan.FromSeconds(5));
        await model.LoadAsync(CancellationToken.None);
        var original = model.Cards[0].Observation;
        clock.Ticks += 4999;
        model.ExpireReadings();
        Assert.AreEqual("42", model.Cards[0].ValueText);
        clock.Ticks++;
        model.ExpireReadings();
        Assert.AreEqual("N/A", model.Cards[0].ValueText);
        Assert.AreEqual(MeasurementQuality.Stale, model.Cards[0].Quality);
        Assert.AreEqual("DisplayFreshnessExpired", model.Cards[0].Reason);
        StringAssert.Contains(model.Cards[0].StatusText, "display value expired");
        Assert.AreSame(original, model.Cards[0].Observation);
        Assert.AreEqual(42.0, original!.Measurement.Value);
        Assert.AreEqual(MeasurementQuality.Synthetic, original.Measurement.Quality);
        StringAssert.Contains(model.Cards[0].SourceDetails, "source quality Synthetic");
        Assert.AreEqual(1, provider.Calls); // freshness tick never polls
        StringAssert.Contains(model.ReadingSummary, "Measured: 0; Synthetic: 0; Unavailable: 0; Invalid: 0; Stale: 2");
        StringAssert.Contains(model.RefreshGuidance, "Display freshness expired");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task DisplayClockDiscontinuityHidesCurrentValue(bool changeFrequency)
    {
        var provider = new FixtureProvider();
        var clock = new FixtureClock();
        await using var model = new MainViewModel(provider, clock);
        await model.LoadAsync(CancellationToken.None);
        if (changeFrequency)
        {
            clock.Frequency++;
        }
        else
        {
            clock.Ticks--;
        }

        model.ExpireReadings();
        Assert.AreEqual(MeasurementQuality.Stale, model.Cards[0].Quality);
        Assert.AreEqual("N/A", model.Cards[0].ValueText);
    }

    [TestMethod]
    public async Task PreCancellationNeverCallsProviderOrChangesIdleState()
    {
        var provider = new FixtureProvider();
        await using var model = new MainViewModel(provider);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => model.LoadAsync(cancellation.Token));
        Assert.AreEqual(0, provider.Calls);
        Assert.AreEqual(DashboardState.Idle, model.State);
    }

    [TestMethod]
    public async Task CancelledUncooperativeReadRetainsOwnershipAndDiscardsLateResult()
    {
        var provider = new FixtureProvider();
        var entered = NewSignal();
        var release = NewSignal();
        provider.Read = async _ =>
        {
            entered.TrySetResult();
            await release.Task;
            return provider.Batch(); // deliberately ignores cancellation
        };
        await using var model = new MainViewModel(provider);
        var load = model.LoadAsync(CancellationToken.None);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.IsFalse(model.CanRefresh);
            Assert.IsTrue(model.CanCancel);
            StringAssert.Contains(model.RefreshGuidance, "Cancel requests cancellation");
            await model.CancelRefreshAsync();
            Assert.AreEqual(DashboardState.Cancelling, model.State);
            StringAssert.Contains(model.RefreshGuidance, "retry is disabled");
            Assert.IsFalse(load.IsCompleted);
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => model.LoadAsync(CancellationToken.None));
            Assert.AreEqual(1, provider.Calls);
            Assert.IsTrue(model.Cards.All(card => card.ValueText == "N/A"));
        }
        finally
        {
            release.TrySetResult();
            await load.WaitAsync(TimeSpan.FromSeconds(10));
        }

        Assert.AreEqual(DashboardState.Cancelled, model.State);
        StringAssert.Contains(model.RefreshGuidance, "no late result");
        Assert.IsTrue(model.CanRefresh);
        Assert.IsTrue(model.Cards.All(card => card.ValueText == "N/A"));
        provider.Read = _ => ValueTask.FromResult<IReadOnlyList<MetricObservation>>(provider.Batch(sequence: 1));
        await model.LoadAsync(CancellationToken.None);
        Assert.AreEqual("42", model.Cards[0].ValueText);
    }

    [TestMethod]
    public async Task StopWaitsForWorkerDrainWithoutPublishingOrAllowingRestart()
    {
        var provider = new FixtureProvider();
        var entered = NewSignal();
        var release = NewSignal();
        provider.Read = async _ =>
        {
            entered.TrySetResult();
            await release.Task;
            return provider.Batch();
        };
        await using var model = new MainViewModel(provider);
        var load = model.LoadAsync(CancellationToken.None);
        Task? stop = null;
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            stop = model.StopAsync();
            Assert.AreEqual(DashboardState.Stopping, model.State);
            StringAssert.Contains(model.RefreshGuidance, "No replacement worker");
            Assert.IsFalse(stop.IsCompleted);
            Assert.IsFalse(model.CanRefresh);
        }
        finally
        {
            release.TrySetResult();
            await load.WaitAsync(TimeSpan.FromSeconds(10));
            if (stop is not null)
            {
                await stop.WaitAsync(TimeSpan.FromSeconds(10));
            }
        }

        Assert.AreEqual(DashboardState.Stopped, model.State);
        StringAssert.Contains(model.RefreshGuidance, "cannot restart");
        Assert.AreEqual("MonitorStopped", model.Cards[0].Reason);
        Assert.AreEqual("N/A", model.Cards[0].ValueText);
        await model.StopAsync(); // idempotent terminal stop
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => model.LoadAsync(CancellationToken.None));
    }

    [TestMethod]
    public async Task FaultIsSanitizedClearsCurrentValuesAndAllowsExplicitRetry()
    {
        var provider = new FixtureProvider();
        await using var model = new MainViewModel(provider);
        await model.LoadAsync(CancellationToken.None);
        provider.Read = _ => throw new InvalidOperationException("private-user-path: secret");
        await model.LoadAsync(CancellationToken.None);
        Assert.AreEqual(DashboardState.Faulted, model.State);
        Assert.AreEqual("ObservationReadFailed", model.Cards[0].Reason);
        Assert.AreEqual("N/A", model.Cards[0].ValueText);
        Assert.IsFalse(model.ReadingsText.Contains("private-user-path", StringComparison.Ordinal));
        StringAssert.Contains(model.RefreshGuidance, "Choose Refresh to retry manually");
        Assert.IsFalse(model.RefreshGuidance.Contains("private-user-path", StringComparison.Ordinal));
        StringAssert.Contains(model.ReadingSummary, "No current snapshot");
        Assert.AreEqual(1, model.HistoryFrameCount); // failed attempt cannot erase historical evidence
        provider.Read = _ => ValueTask.FromResult<IReadOnlyList<MetricObservation>>(provider.Batch(sequence: 1));
        await model.LoadAsync(CancellationToken.None);
        Assert.AreEqual(DashboardState.Ready, model.State);
        Assert.AreEqual(3, provider.Calls); // no automatic retry
        Assert.AreEqual(2, model.HistoryFrameCount);
        StringAssert.Contains(model.RefreshGuidance, "Snapshot accepted");
    }

    [TestMethod]
    public async Task UnexpectedOperationCanceledExceptionIsAFaultNotUserCancellation()
    {
        var provider = new FixtureProvider { Read = _ => throw new OperationCanceledException("provider fault") };
        await using var model = new MainViewModel(provider);
        await model.LoadAsync(CancellationToken.None);
        Assert.AreEqual(DashboardState.Faulted, model.State);
        Assert.AreEqual("ObservationReadFailed", model.Cards[0].Reason);
    }

    [TestMethod]
    public async Task ThrowingCancellationCallbackIsObservedWithoutMessageLeakOrEarlyRestart()
    {
        var provider = new FixtureProvider();
        var entered = NewSignal();
        var release = NewSignal();
        provider.Read = async token =>
        {
            using var registration = token.Register(() => throw new InvalidOperationException("private callback"));
            entered.TrySetResult();
            await release.Task;
            return provider.Batch();
        };
        await using var model = new MainViewModel(provider);
        var load = model.LoadAsync(CancellationToken.None);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await model.CancelRefreshAsync();
            Assert.AreEqual(DashboardState.Faulted, model.State);
            Assert.AreEqual("CancellationCallbackFailed", model.Cards[0].Reason);
            Assert.IsFalse(model.CanRefresh);
            StringAssert.Contains(model.RefreshGuidance, "cancellation callback failed");
            StringAssert.Contains(model.RefreshGuidance, "drain before retry");
            Assert.IsFalse(model.RefreshGuidance.Contains("private callback", StringComparison.Ordinal));
        }
        finally
        {
            release.TrySetResult();
            await load.WaitAsync(TimeSpan.FromSeconds(10));
        }

        Assert.AreEqual(DashboardState.Faulted, model.State);
        Assert.AreEqual("CancellationCallbackFailed", model.Cards[0].Reason);
        StringAssert.Contains(model.RefreshGuidance, "Choose Refresh to retry manually");
    }

    [TestMethod]
    [DataRow("empty")]
    [DataRow("null-batch")]
    [DataRow("null-item")]
    [DataRow("duplicate")]
    [DataRow("provider")]
    [DataRow("capability")]
    [DataRow("frame-session")]
    [DataRow("frame-sequence")]
    [DataRow("frame-frequency")]
    [DataRow("frame-discarded")]
    [DataRow("frame-alias")]
    [DataRow("frame-version")]
    [DataRow("percent-range")]
    [DataRow("percent-negative")]
    [DataRow("reason-size")]
    [DataRow("version-size")]
    public async Task InvalidBatchesFailClosedWithoutPartialValues(string invalid)
    {
        var provider = new FixtureProvider();
        provider.Read = _ =>
        {
            var batch = provider.Batch().ToArray();
            switch (invalid)
            {
                case "empty": return ValueTask.FromResult<IReadOnlyList<MetricObservation>>([]);
                case "null-batch": return ValueTask.FromResult<IReadOnlyList<MetricObservation>>(null!);
                case "null-item": batch[1] = null!; break;
                case "duplicate": batch[1] = batch[0]; break;
                default: batch[1] = provider.Observation(1, invalid); break;
            }

            return ValueTask.FromResult<IReadOnlyList<MetricObservation>>(batch);
        };
        await using var model = new MainViewModel(provider);
        await model.LoadAsync(CancellationToken.None);
        Assert.AreEqual(DashboardState.Faulted, model.State);
        Assert.IsTrue(model.Cards.All(card => card.ValueText == "N/A" && card.Reason == "ObservationContractViolation"));
        StringAssert.Contains(model.RefreshGuidance, "source data failed validation");
        StringAssert.Contains(model.RefreshGuidance, "Choose Refresh to retry manually");
    }

    [TestMethod]
    public async Task MixedQualitySummaryNeverPromotesSyntheticOrMissingValuesToMeasurements()
    {
        var provider = new FixtureProvider();
        var qualities = Enum.GetValues<MeasurementQuality>();
        provider.Catalog = Array.AsReadOnly(qualities.Select(quality =>
            new MetricCapability(quality.ToString(), "%", "SuppliedFixture", "fixture-only")).ToArray());
        provider.Read = _ => ValueTask.FromResult<IReadOnlyList<MetricObservation>>(Array.AsReadOnly(
            qualities.Select((quality, index) => provider.Observation(index, quality: quality, value: 0)).ToArray()));
        await using var model = new MainViewModel(provider);
        await model.LoadAsync(CancellationToken.None);
        StringAssert.Contains(model.ReadingSummary, "Measured: 1; Synthetic: 1; Unavailable: 1; Invalid: 1; Stale: 1");
        Assert.AreEqual(2, model.Cards.Count(card => card.ValueText == "0"));
        Assert.AreEqual(3, model.Cards.Count(card => card.ValueText == "N/A"));
        StringAssert.Contains(model.RefreshGuidance, "Synthetic is not a machine measurement");
        Assert.AreEqual(1, provider.Calls);
    }

    [TestMethod]
    [DataRow("replay")]
    [DataRow("session")]
    [DataRow("frequency")]
    [DataRow("alias")]
    [DataRow("version")]
    [DataRow("discarded")]
    [DataRow("time-reset")]
    public async Task AcceptedFrameCannotBeReplayedOrReidentifiedInsideViewModel(string invalid)
    {
        var provider = new FixtureProvider();
        provider.Read = _ => ValueTask.FromResult<IReadOnlyList<MetricObservation>>(provider.Batch(discarded: 1));
        await using var model = new MainViewModel(provider);
        await model.LoadAsync(CancellationToken.None);
        provider.Read = _ => ValueTask.FromResult<IReadOnlyList<MetricObservation>>(
            Enumerable.Range(0, 2).Select(index => provider.Observation(index, invalid, sequence: 1, discarded: 1)).ToArray());
        await model.LoadAsync(CancellationToken.None);
        Assert.AreEqual(DashboardState.Faulted, model.State);
        Assert.IsTrue(model.Cards.All(card => card.ValueText == "N/A"));
    }

    [TestMethod]
    public async Task SnapshotIsIndependentOfMutableProviderList()
    {
        var provider = new FixtureProvider();
        var mutable = provider.Batch().ToArray();
        provider.Read = _ => ValueTask.FromResult<IReadOnlyList<MetricObservation>>(mutable);
        await using var model = new MainViewModel(provider);
        await model.LoadAsync(CancellationToken.None);
        mutable[0] = null!;
        Assert.AreEqual("42", model.Cards[0].ValueText);
        Assert.IsNotNull(model.Cards[0].Observation);
    }

    [TestMethod]
    public async Task ProviderRunsOffUiContextAndNotificationsReturnToOwningContext()
    {
        var finished = NewSignal();
        var thread = new Thread(() =>
        {
            try
            {
                using var context = new FixtureUiContext();
                context.Run(async () =>
                {
                    var uiThread = Environment.CurrentManagedThreadId;
                    var workerThread = 0;
                    SynchronizationContext? workerContext = context;
                    var entered = NewSignal();
                    using var release = new ManualResetEventSlim();
                    var provider = new FixtureProvider();
                    provider.Read = _ =>
                    {
                        workerThread = Environment.CurrentManagedThreadId;
                        workerContext = SynchronizationContext.Current;
                        entered.TrySetResult();
                        if (!release.Wait(TimeSpan.FromSeconds(10), CancellationToken.None))
                        {
                            throw new TimeoutException("Fixture gate was not released.");
                        }

                        return ValueTask.FromResult<IReadOnlyList<MetricObservation>>(provider.Batch());
                    };
                    await using var model = new MainViewModel(provider);
                    var notificationThreads = new List<int>();
                    model.PropertyChanged += (_, _) => notificationThreads.Add(Environment.CurrentManagedThreadId);
                    var load = model.LoadAsync(CancellationToken.None);
                    try
                    {
                        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
                        Assert.IsFalse(load.IsCompleted);
                        Assert.AreEqual(uiThread, Environment.CurrentManagedThreadId);
                        Assert.AreEqual(DashboardState.Refreshing, model.State);
                    }
                    finally
                    {
                        release.Set();
                        await load.WaitAsync(TimeSpan.FromSeconds(10));
                    }

                    Assert.AreEqual(DashboardState.Ready, model.State);
                    Assert.AreNotEqual(uiThread, workerThread);
                    Assert.IsNull(workerContext);
                    await model.StopAsync();
                    Assert.IsTrue(notificationThreads.Count > 0 && notificationThreads.All(id => id == uiThread));
                });
                finished.TrySetResult();
            }
            catch (Exception exception)
            {
                finished.TrySetException(exception);
            }
        })
        { IsBackground = true, Name = "Nexalyt fixture UI context" };
        thread.Start();
        await finished.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [TestMethod]
    public void ConstructorRejectsInvalidCatalogAndFreshnessBudget()
    {
        var provider = new FixtureProvider();
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MainViewModel(provider, displayMaximumAge: TimeSpan.Zero));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MainViewModel(provider, displayMaximumAge: TimeSpan.FromMinutes(2)));
        provider.Catalog = [];
        Assert.ThrowsExactly<ArgumentException>(() => new MainViewModel(provider));
        provider.Catalog = Enumerable.Repeat(new MetricCapability("cpu", "%", "fixture", "fixture"), 65).ToArray();
        Assert.ThrowsExactly<ArgumentException>(() => new MainViewModel(provider));
        provider.Catalog = [provider.Catalog[0], provider.Catalog[0]];
        Assert.ThrowsExactly<ArgumentException>(() => new MainViewModel(provider));
        provider.Catalog = [null!];
        Assert.ThrowsExactly<ArgumentException>(() => new MainViewModel(provider));
        provider.Catalog = [new(new string('a', 129), "%", "fixture", "fixture")];
        Assert.ThrowsExactly<ArgumentException>(() => new MainViewModel(provider));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MainViewModel(new FixtureProvider(), new FixtureClock { Frequency = 0 }));
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    [TestMethod]
    public async Task PresentationKeepsRawReasonsInDetailsWithoutOverridingNumericQuality()
    {
        var provider = new FixtureProvider();
        const string unknownReason = "private-diagnostic-fixture";
        provider.Read = _ => ValueTask.FromResult<IReadOnlyList<MetricObservation>>(
            provider.Batch(quality: MeasurementQuality.Unavailable, reason: unknownReason));
        await using var model = new MainViewModel(provider);
        await model.LoadAsync(CancellationToken.None);
        var card = model.Cards[0];
        Assert.AreEqual("N/A", card.ValueText);
        Assert.AreEqual(unknownReason, card.Reason);
        Assert.IsFalse(card.StatusText.Contains(unknownReason, StringComparison.Ordinal));
        StringAssert.Contains(card.StatusText, "Advanced Details");
        provider.Read = _ => ValueTask.FromResult<IReadOnlyList<MetricObservation>>(
            provider.Batch(sequence: 1, value: 0, reason: "RefreshCancelled"));
        await model.LoadAsync(CancellationToken.None);
        Assert.AreEqual("0", model.Cards[0].ValueText);
        StringAssert.Contains(model.Cards[0].StatusText, "Test data");
        Assert.AreEqual("RefreshCancelled", model.Cards[0].Reason);
        provider.Read = _ => ValueTask.FromResult<IReadOnlyList<MetricObservation>>(
            provider.Batch(sequence: 2, value: 0, quality: MeasurementQuality.Measured, reason: "LiveAdapterNotActivated"));
        await model.LoadAsync(CancellationToken.None);
        StringAssert.Contains(model.Cards[0].StatusText, "qualification is separate");
        Assert.AreEqual("0", model.Cards[0].ValueText);
    }

    [TestMethod]
    public async Task FinalNotificationFailureCannotStrandAnAlreadyDrainedStop()
    {
        var provider = new FixtureProvider();
        var entered = NewSignal();
        var release = NewSignal();
        provider.Read = async _ => { entered.SetResult(); await release.Task; return provider.Batch(); };
        await using var model = new MainViewModel(provider);
        var throwOnce = true;
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MainViewModel.State) && model.State == DashboardState.Stopped && throwOnce)
            {
                throwOnce = false;
                throw new InvalidOperationException("Fixture UI notification failed");
            }
        };
        var load = model.LoadAsync(CancellationToken.None);
        Task? stop = null;
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            stop = model.StopAsync();
            Assert.IsFalse(stop.IsCompleted);
        }
        finally { release.TrySetResult(); }
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => load);
        await stop!.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.AreEqual(DashboardState.Stopped, model.State);
        Assert.IsFalse(model.CanRefresh);
        Assert.AreEqual(0, model.HistoryFrameCount);
    }

    // Managed test pump only: no WPF Window, Dispatcher, native import or UI launch.
    internal sealed class FixtureUiContext : SynchronizationContext, IDisposable
    {
        private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = new();
        public Action? BeforeDispatch { get; set; }

        public override void Post(SendOrPostCallback callback, object? state) => _queue.Add((callback, state));

        public void Run(Func<Task> action)
        {
            var previous = Current;
            SetSynchronizationContext(this);
            try
            {
                var task = action();
                task.GetAwaiter().OnCompleted(_queue.CompleteAdding);
                foreach (var (callback, state) in _queue.GetConsumingEnumerable())
                {
                    BeforeDispatch?.Invoke();
                    callback(state);
                }

                task.GetAwaiter().GetResult();
            }
            finally
            {
                SetSynchronizationContext(previous);
            }
        }

        public void Dispose() => _queue.Dispose();
    }

    [TestMethod]
    [DataRow(-1d)]
    [DataRow(0.5d)]
    [DataRow(2d)]
    public async Task CorruptBinaryStatesCannotEnterHistoryOrDashboard(double value)
    {
        var provider = new FixtureProvider { Catalog = WindowsObservationProvider.CpuMemoryPowerCapabilities.Skip(3).ToArray() };
        var input = provider.Batch(value: value);
        Assert.AreEqual(HistoryResult.InvalidFrame, HistoryFrame.TryCreate(input, provider.Capabilities, out _));
        provider.Read = _ => ValueTask.FromResult<IReadOnlyList<MetricObservation>>(input);
        await using var model = new MainViewModel(provider);
        await model.LoadAsync(CancellationToken.None);
        Assert.AreEqual(DashboardState.Faulted, model.State); Assert.AreEqual(0, model.HistoryFrameCount);
        Assert.IsTrue(model.Cards.All(card => card.ValueText == "N/A" && card.Reason == "ObservationContractViolation"));
    }

    [TestMethod]
    public async Task NegativeGiBCannotEnterHistoryOrDashboard()
    {
        var provider = new FixtureProvider { Catalog = WindowsObservationProvider.VolumeSpaceCapabilities };
        var input = provider.Batch(value: -0.01);
        Assert.AreEqual(HistoryResult.InvalidFrame, HistoryFrame.TryCreate(input, provider.Capabilities, out _));
        provider.Read = _ => ValueTask.FromResult<IReadOnlyList<MetricObservation>>(input);
        await using var model = new MainViewModel(provider); await model.LoadAsync(CancellationToken.None);
        Assert.AreEqual(DashboardState.Faulted, model.State); Assert.AreEqual(0, model.HistoryFrameCount);
        Assert.IsTrue(model.Cards.All(card => card.ValueText == "N/A"));
    }

    private sealed class FixtureClock : TimeProvider
    {
        public long Ticks { get; set; } = 1000;
        public long Frequency { get; set; } = 1000;
        public override long GetTimestamp() => Ticks;
        public override long TimestampFrequency => Frequency;
    }

    private sealed class FixtureProvider : IObservationProvider
    {
        public FixtureProvider() => Read = _ => ValueTask.FromResult<IReadOnlyList<MetricObservation>>(Batch());
        public string Id => "fixture-observation/v1";
        public Guid Session { get; } = Guid.NewGuid();
        private Guid ReplacementSession { get; } = Guid.NewGuid();
        public int Calls { get; private set; }
        public IReadOnlyList<MetricCapability> Catalog { get; set; } = Array.AsReadOnly<MetricCapability>(
            [new("cpu.utilization", "%", "SuppliedFixture", "fixture-only"),
             new("battery.remaining", "%", "SuppliedFixture", "fixture-only")]);
        public IReadOnlyList<MetricCapability> Capabilities => Catalog;
        public Func<CancellationToken, ValueTask<IReadOnlyList<MetricObservation>>> Read { get; set; }

        public ValueTask<IReadOnlyList<MetricObservation>> ReadAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Read(cancellationToken);
        }

        public ReadOnlyCollection<MetricObservation> Batch(long sequence = 0, double value = 42,
            MeasurementQuality quality = MeasurementQuality.Synthetic, string? reason = "Supplied fixture", long discarded = 0) =>
            Array.AsReadOnly(Enumerable.Range(0, 2).Select(index => Observation(index, sequence: sequence,
                value: value, quality: quality, reason: reason, discarded: discarded)).ToArray());

        public MetricObservation Observation(int index, string? invalid = null, long sequence = 0,
            double value = 42, MeasurementQuality quality = MeasurementQuality.Synthetic,
            string? reason = "Supplied fixture", long discarded = 0)
        {
            var capability = invalid == "capability" ? new MetricCapability("unknown", "%", "BadApi", "wrong-scope") : Catalog[index];
            return new(
                invalid is "session" or "frame-session" ? ReplacementSession : Session,
                invalid is "alias" or "frame-alias" ? "changed-device" : "fixture-device",
                invalid is "version" or "frame-version" ? "changed-version" : invalid == "version-size" ? new string('v', 129) : "fixture/v1", capability,
                invalid == "replay" ? 0 : invalid == "frame-sequence" ? 99 : sequence,
                invalid == "time-reset" ? 1 : 10 + sequence * 20,
                invalid == "time-reset" ? 2 : 20 + sequence * 20,
                invalid is "frequency" or "frame-frequency" ? 2000 : 1000, null,
                invalid is "discarded" or "frame-discarded" ? discarded + (invalid == "discarded" ? -1 : 1) : discarded,
                new(capability.MetricId, quality is MeasurementQuality.Measured or MeasurementQuality.Synthetic
                    ? invalid == "percent-range" ? 101 : invalid == "percent-negative" ? -1 : value : null, capability.Unit,
                    new(2026, 10, 21, 0, 0, 0, TimeSpan.Zero),
                    invalid == "provider" ? "wrong-provider" : Id, quality, invalid == "reason-size" ? new string('r', 513) : reason));
        }
    }
}
