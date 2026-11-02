using System.Text.Json;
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
    public void ResourceBudgetRequiresThreeConsecutiveCpuIntervalsAndIncludesWorker()
    {
        var budget = new DevelopmentLab.ResourceBudget(1);
        budget.Add(0, new(0, 1, 1, 1), new(0, 1, 1, 1));
        budget.Add(2000, new(0, 1, 1, 1), new(60, 1, 1, 1));
        budget.Add(4000, new(0, 1, 1, 1), new(120, 1, 1, 1));
        budget.Add(6000, new(0, 1, 1, 1), new(160, 1, 1, 1)); // Exactly2% resets the streak.
        Assert.IsNull(budget.FailureCode);
        for (var index = 1; index <= 3; index++)
        {
            budget.Add(6000 + 2000 * index, new(0, 1, 1, 1), new(160 + 60 * index, 1, 1, 1));
            Assert.AreEqual(index == 3 ? "CpuBudgetExceeded" : null, budget.FailureCode);
        }
        Assert.AreEqual(3d, budget.Points[^1].EffectiveCapacityCpuPercent);
    }

    [TestMethod]
    [DataRow(350L * 1024 * 1024, 0L, false)]
    [DataRow(350L * 1024 * 1024, 1L, true)]
    [DataRow(long.MaxValue, long.MaxValue, true)]
    public void ResourcePrivateBudgetIncludesWorkerAndCannotOverflow(long uiBytes, long workerBytes, bool exceeded)
    {
        var budget = new DevelopmentLab.ResourceBudget(1);
        budget.Add(0, new(0, 1, uiBytes, 1), new(0, 1, workerBytes, 1));
        Assert.AreEqual(exceeded ? "PrivateMemoryBudgetExceeded" : null, budget.FailureCode);
    }

    [TestMethod]
    public void ResourceBudgetRejectsCounterResetClockAndInvalidSamplesWithoutInventingPoints()
    {
        (double Elapsed, DevelopmentLab.ProcessResources Ui, DevelopmentLab.ProcessResources? Worker)[] invalid =
        [
            (2, new(9, 1, 1, 1), null),
            (2, new(10, 1, 1, 1), new(9, 1, 1, 1)),
            (1, new(10, 1, 1, 1), null),
            (double.NaN, new(10, 1, 1, 1), null),
            (2, new(double.PositiveInfinity, 1, 1, 1), null),
            (2, new(10, -1, 1, 1), null),
            (2, new(10, 1, -1, 1), null),
            (2, new(10, 1, 1, -1), null)
        ];
        foreach (var sample in invalid)
        {
            var budget = new DevelopmentLab.ResourceBudget(1);
            budget.Add(1, new(10, 1, 1, 1), new(10, 1, 1, 1));
            budget.Add(sample.Elapsed, sample.Ui, sample.Worker);
            Assert.AreEqual("InvalidResourceSample", budget.FailureCode);
            Assert.HasCount(1, budget.Points);
        }
    }

    [TestMethod]
    public void ResourceEvidenceKeepsMissingWorkerNullAndRetentionBounded()
    {
        var budget = new DevelopmentLab.ResourceBudget(1);
        budget.Add(0, new(0, 1, 1, 1), null);
        Assert.IsNull(budget.Points[0].EffectiveCapacityCpuPercent);
        budget.Add(2000, new(0, 1, 1, 1), new(10, 1, 1, 1));
        budget.Add(4000, new(0, 1, 1, 1), null);
        Assert.IsNull(budget.Points[^1].Worker);
        Assert.AreEqual(0d, budget.Points[^1].EffectiveCapacityCpuPercent);
        for (var index = 3; index < 1000; index++) { budget.Add(index * 2000, new(0, 1, 1, 1), null); }
        Assert.HasCount(DevelopmentLab.ResourceBudget.MaximumPoints, budget.Points);
        Assert.AreEqual("ResourcePointBoundExceeded", budget.FailureCode);
    }

    [STATestMethod(UseSTASynchronizationContext = true)]
    [DoNotParallelize]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ManualGuardUsesActualControlsAndRetainsWindowHistoryAfterStopOrLimit(bool completeRun)
    {
        var clock = new FastDelayClock { ScaleDurations = true };
        var provider = new SuppliedProvider { Quality = MeasurementQuality.Measured, Capabilities = GuardCapabilities };
        await using var model = new MainViewModel(provider, clock, enableMonitoring: true);
        var captures = 0;
        var window = new MainWindow(model, true, () =>
        {
            captures++;
            return Task.FromResult(new DevelopmentLab.ProcessResources(0, 1, 1, 1));
        }, clock, () => true); // Test-only visibility seam; Window is never shown.
        var stop = (Button)window.FindName("StopMonitoringButton");
        var stopSent = false;
        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (!completeRun && !stopSent && e.PropertyName == nameof(MainViewModel.MonitoringSamples) && model.MonitoringSamples == 5)
            {
                stopSent = true;
                stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
        }
        model.PropertyChanged += Changed;
        var previousOutput = Console.Out;
        using var output = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
        Console.SetOut(output);
        var closed = false;
        window.Closed += (_, _) => closed = true;
        try
        {
            Assert.AreEqual(0, captures, "An idle manual Window does not run a resource sampler or collector.");
            ((Button)window.FindName("StartMonitoringButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var run = window.RunDevelopmentTrialAsync(false); // Same owned task, not a second trial.
            Assert.AreSame(run, window.RunDevelopmentTrialAsync(false));
            await PumpTrialAsync(run);
            Assert.IsTrue(captures >= 6);
            Assert.AreEqual(completeRun ? 30 : 5, provider.Calls);
            Assert.AreEqual(provider.Calls, model.HistoryFrameCount);
            Assert.AreEqual(DashboardState.Stopped, model.State);
            Assert.IsFalse(model.CanStartMonitoring);
            Assert.IsFalse(model.CanStopMonitoring);
            Assert.IsFalse(closed, "Manual Stop/completion must leave the Window and history inspectable.");
            using var report = JsonDocument.Parse(output.ToString());
            var root = report.RootElement;
            Assert.IsFalse(root.GetProperty("AutomatedTrial").GetBoolean());
            Assert.AreEqual(!completeRun, root.GetProperty("StopButtonRequested").GetBoolean());
            Assert.IsFalse(root.GetProperty("ManualStopVerified").GetBoolean(), "A plain supplied provider cannot certify native worker cleanup.");
            Assert.AreEqual(JsonValueKind.Null, root.GetProperty("LastExitCode").ValueKind);
            Assert.IsTrue(root.GetProperty("Resources").GetArrayLength() <= 60);
            Assert.AreEqual(provider.Calls, root.GetProperty("Observations").GetArrayLength());
        }
        finally
        {
            Console.SetOut(previousOutput);
            model.PropertyChanged -= Changed;
            await model.StopAsync();
            window.Close();
            window.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
        }
        Assert.IsTrue(closed);
    }

    [STATestMethod(UseSTASynchronizationContext = true)]
    [DoNotParallelize]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ManualPreparationStopOrCloseOwnsPendingResourceReadAndNeverSamples(bool close)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<DevelopmentLab.ProcessResources>(TaskCreationOptions.RunContinuationsAsynchronously);
        var provider = new SuppliedProvider();
        await using var model = new MainViewModel(provider, enableMonitoring: true);
        var window = new MainWindow(model, true, () => { entered.TrySetResult(); return release.Task; }, null, () => true);
        var closed = false;
        var closedCompletion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => { closed = true; closedCompletion.TrySetResult(); };
        var run = window.RunDevelopmentTrialAsync(false);
        try
        {
            await PumpTrialAsync(entered.Task);
            Assert.IsFalse(model.CanStartMonitoring);
            Assert.IsTrue(model.CanStopMonitoring);
            Assert.ThrowsExactly<InvalidOperationException>(() => model.StartMonitoringAsync());
            if (close) { window.Close(); }
            else { ((Button)window.FindName("StopMonitoringButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
            Assert.IsFalse(run.IsCompleted);
            Assert.IsFalse(closed);
            Assert.AreEqual(0, provider.Calls);
        }
        finally { release.TrySetResult(new(0, 1, 1, 1)); }
        await PumpTrialAsync(run);
        await model.StopAsync();
        if (!close) { window.Close(); }
        await PumpTrialAsync(closedCompletion.Task);
        Assert.IsTrue(closed);
        Assert.AreEqual(0, provider.Calls);
        Assert.AreEqual(0, model.HistoryFrameCount);
    }

    [STATestMethod(UseSTASynchronizationContext = true)]
    [DoNotParallelize]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ManualResourceFailureDuringUncooperativeReadWaitsAndDiscardsLateResult(bool operatorStop)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var exceeded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var provider = new SuppliedProvider { BeforeRead = async _ => { entered.TrySetResult(); await release.Task; } };
        var clock = new FastDelayClock { ScaleDurations = true };
        await using var model = new MainViewModel(provider, clock, enableMonitoring: true);
        var window = new MainWindow(model, true, () =>
        {
            var bytes = entered.Task.IsCompleted ? DevelopmentLab.ResourceBudget.MaximumPrivateBytes + 1 : 1;
            if (bytes > 1) { exceeded.TrySetResult(); }
            return Task.FromResult(new DevelopmentLab.ProcessResources(0, 1, bytes, 1));
        }, clock, () => true);
        var previousOutput = Console.Out;
        using var output = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
        Console.SetOut(output);
        var run = window.RunDevelopmentTrialAsync(false);
        try
        {
            await PumpTrialAsync(exceeded.Task);
            Assert.IsFalse(run.IsCompleted, "A guard abort cannot abandon the owned read.");
            Assert.IsFalse(model.CanStartMonitoring);
            if (operatorStop) { ((Button)window.FindName("StopMonitoringButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
        }
        finally { release.TrySetResult(); }
        try
        {
            await PumpTrialAsync(run);
            Assert.AreEqual(1, provider.Calls);
            Assert.AreEqual(0, model.HistoryFrameCount);
            Assert.IsTrue(model.Cards.All(card => card.Reason == "PrivateMemoryBudgetExceeded"));
            StringAssert.Contains(model.RefreshGuidance, "resource limit or safety check failed");
            using var report = JsonDocument.Parse(output.ToString());
            Assert.AreEqual("PrivateMemoryBudgetExceeded", report.RootElement.GetProperty("FailureCode").GetString());
            Assert.IsFalse(report.RootElement.GetProperty("MvpFlowPassed").GetBoolean());
        }
        finally
        {
            Console.SetOut(previousOutput);
            await model.StopAsync();
            window.Close();
            window.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
        }
    }

    [STATestMethod(UseSTASynchronizationContext = true)]
    [DoNotParallelize]
    [DataRow("read")]
    [DataRow("memory")]
    [DataRow("deadline")]
    [DataRow("output")]
    public async Task ResourceFailureBeforeAdmissionIsTerminalAndPreservesMissingEvidence(string scenario)
    {
        var provider = new SuppliedProvider();
        await using var model = new MainViewModel(provider, enableMonitoring: true);
        var clock = new FastDelayClock { FixedTimestamp = 0 };
        var window = new MainWindow(model, true, () =>
        {
            if (scenario == "deadline") { clock.FixedTimestamp = 115000; }
            return scenario == "read"
                ? Task.FromException<DevelopmentLab.ProcessResources>(new IOException("FixtureOnly"))
                : Task.FromResult(new DevelopmentLab.ProcessResources(0, 1,
                    scenario is "memory" or "output" ? DevelopmentLab.ResourceBudget.MaximumPrivateBytes + 1 : 1, 1));
        }, clock, () => true);
        var previousOutput = Console.Out;
        using var output = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
        using var brokenOutput = new FailingReportWriter();
        Console.SetOut(scenario == "output" ? brokenOutput : output);
        try
        {
            await PumpTrialAsync(window.RunDevelopmentTrialAsync(false));
            Assert.AreEqual(0, provider.Calls);
            Assert.IsFalse(model.CanStartMonitoring);
            if (scenario == "output")
            {
                Assert.AreEqual(1, brokenOutput.Attempts, "A broken evidence sink must not crash the UI or retry output.");
                Assert.IsTrue(model.Cards.All(card => card.Reason == "PrivateMemoryBudgetExceeded"));
                return;
            }
            using var report = JsonDocument.Parse(output.ToString());
            var expected = scenario switch { "read" => "ResourceReadFailed", "memory" => "PrivateMemoryBudgetExceeded", _ => "TrialDeadlineExceeded" };
            Assert.AreEqual(expected, report.RootElement.GetProperty("FailureCode").GetString());
            Assert.AreEqual(scenario == "read" ? 0 : 1, report.RootElement.GetProperty("Resources").GetArrayLength());
            Assert.IsFalse(output.ToString().Contains("FixtureOnly", StringComparison.Ordinal));
            Assert.AreEqual(JsonValueKind.Null, report.RootElement.GetProperty("LastExitCode").ValueKind);
        }
        finally
        {
            Console.SetOut(previousOutput);
            window.Close();
            window.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
        }
    }

    private static readonly MetricCapability[] GuardCapabilities =
        [new("cpu.utilization", "%", "SuppliedOnly", "test-only"), new("memory.physical.used.percent", "%", "SuppliedOnly", "test-only")];

    private sealed class FailingReportWriter : StringWriter
    {
        public int Attempts { get; private set; }
        public override void WriteLine(string? value) { Attempts++; throw new IOException("FixtureOutputFailure"); }
    }

    private static async Task PumpTrialAsync(Task task)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted && watch.Elapsed < TimeSpan.FromSeconds(5))
        {
            Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
            await Task.WhenAny(task, Task.Delay(5));
        }
        await task.WaitAsync(TimeSpan.FromSeconds(1));
    }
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
        public bool ScaleDurations { get; init; }
        public long? FixedTimestamp { get; set; }
        public override long TimestampFrequency => FixedTimestamp is null ? base.TimestampFrequency : 1000;
        public override long GetTimestamp() => FixedTimestamp ?? base.GetTimestamp();
        public TaskCompletionSource DelayEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Delays.Add(dueTime);
            var timer = new Timer(callback, state, HoldDelay ? Timeout.InfiniteTimeSpan :
                TimeSpan.FromMilliseconds(ScaleDurations ? Math.Max(1, dueTime.TotalMilliseconds / 100) : 2), Timeout.InfiniteTimeSpan);
            DelayEntered.TrySetResult();
            return timer;
        }
    }

    private sealed class SuppliedProvider : IObservationProvider
    {
        private readonly Guid _session = Guid.NewGuid();
        public string Id => "supplied-monitoring/v1";
        public IReadOnlyList<MetricCapability> Capabilities { get; init; } = [new("cpu.utilization", "%", "SuppliedOnly", "test-only")];
        public MeasurementQuality Quality { get; init; } = MeasurementQuality.Synthetic;
        public int Calls { get; private set; }
        public int FaultAfter { get; init; } = int.MaxValue;
        public Func<CancellationToken, Task>? BeforeRead { get; set; }
        public async ValueTask<IReadOnlyList<MetricObservation>> ReadAsync(CancellationToken cancellationToken)
        {
            var sequence = Calls++;
            if (BeforeRead is { } read) { await read(cancellationToken); }
            if (sequence >= FaultAfter) { throw new InvalidOperationException("SuppliedFaultOnly"); }
            return Array.AsReadOnly(Capabilities.Select(capability => new MetricObservation(_session, "fixture", "fixture/v1", capability,
                sequence, 10 + sequence * 20, 20 + sequence * 20, 1000, null, 0,
                new(capability.MetricId, 42, "%", DateTimeOffset.UnixEpoch, Id, Quality, "FixtureOnly"))).ToArray());
        }
    }
}
