using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Contracts;
using Nexalyt.Desktop;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
public sealed class MonitoringSessionTests
{
    [TestMethod]
    public async Task FailedCloseStillWaitsForEveryOwnerAndUnexpectedFaultsEscape()
    {
        var late = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var closing = MainWindow.DrainForCloseAsync(Task.FromException(new System.IO.IOException()), late.Task);
        Assert.IsFalse(closing.IsCompleted);
        late.SetResult();
        Assert.IsFalse(await closing);
        Assert.IsFalse(await MainWindow.DrainForCloseAsync(Task.FromCanceled(new CancellationToken(true))));
        Assert.IsTrue(await MainWindow.DrainForCloseAsync(Task.CompletedTask));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            MainWindow.DrainForCloseAsync(Task.FromException(new InvalidOperationException())));
    }

    [TestMethod]
    public void ProductLimitsReduceWorkBeforeStoppingAndKeepUntrustedMeasurementsOut()
    {
        var small = DevelopmentLab.ResourceBudget.Product(2, null);
        Assert.AreEqual(6d, small.CpuLimit);
        Assert.AreEqual(350L << 20, small.PrivateLimit);
        for (var i = 0; i < 4; i++) { small.Add(1000 * i, new(100 * i, 1, 300L << 20, 1), null); }
        Assert.IsTrue(small.MemoryPressure);
        Assert.IsNull(small.FailureCode);
        small.Add(4000, new(500, 1, 200L << 20, 1), null);
        Assert.IsFalse(small.MemoryPressure);
        small.Add(5000, new(700, 1, 200L << 20, 1), null);
        Assert.IsNull(small.FailureCode);
        small.Add(6000, new(900, 1, 200L << 20, 1), null);
        Assert.AreEqual("CpuBudgetExceeded", small.FailureCode);
        var large = DevelopmentLab.ResourceBudget.Product(32, 32L << 30);
        Assert.AreEqual(2d, large.CpuLimit);
        Assert.AreEqual(448L << 20, large.PrivateLimit);
        large.Add(0, new(0, 1, 400L << 20, 1), new(0, 1, 49L << 20, 1));
        Assert.AreEqual("PrivateMemoryBudgetExceeded", large.FailureCode);
        var invalid = DevelopmentLab.ResourceBudget.Product(4, 8L << 30);
        Assert.AreEqual(384L << 20, invalid.PrivateLimit);
        invalid.Add(0, new(double.NaN, 1, 1, 1), null);
        Assert.AreEqual("InvalidResourceSample", invalid.FailureCode);
    }

    [TestMethod]
    public async Task ElevatedLaunchExplainsRecoveryWithoutEnablingAnyCollector()
    {
        await using var model = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System), privatePreview: true);
        model.SetPreviewStartupFailure(DevelopmentLab.DescribeStartupFailure(new System.IO.InvalidDataException("LabRequiresUnelevatedWindowsX64")));
        Assert.AreEqual("details", MainWindow.LiveRecoveryHome(model, false)?.Destination);
        StringAssert.Contains(MainWindow.LiveRecoveryHome(model, true)!.Headline, "normally");
        Assert.IsFalse(model.CanResumePreview || model.CanStartMonitoring);
    }

    [TestMethod]
    public void ProductRendererAndAdministrationRespectUnknownHardwareAndLeaseExpiry()
    {
        Assert.IsTrue(App.PreferSystemRenderer(4, 2, 1, 8L << 30));
        Assert.IsFalse(App.PreferSystemRenderer(4, 2, 2, 8L << 30));
        Assert.IsFalse(App.PreferSystemRenderer(4, 1, 1, 8L << 30));
        Assert.IsFalse(App.PreferSystemRenderer(2, 2, 1, null));
        Assert.IsTrue(AdministrationSession.WithinLease(TimeSpan.FromHours(4), TimeSpan.FromMinutes(29)));
        Assert.IsFalse(AdministrationSession.WithinLease(TimeSpan.FromHours(8), TimeSpan.Zero));
        Assert.IsFalse(AdministrationSession.WithinLease(TimeSpan.FromHours(1), TimeSpan.FromMinutes(30)));
    }

    [TestMethod]
    public void ReportedRc6PilotStopsOnMeasuredUiCpuNotMissingHelperOrMemory()
    {
        // Numeric guard evidence supplied by the owner; no machine identity, PID or paths.
        var budget = new DevelopmentLab.ResourceBudget(20);
        budget.Add(125.4136, new(2703.125, 1, 82993152, 1), null);
        budget.Add(2138.226, new(4031.25, 1, 97611776, 1), null);
        budget.Add(4143.6632, new(5015.625, 1, 99069952, 1), new(343.75, 1, 37814272, 1));
        Assert.IsNull(budget.FailureCode);
        Assert.AreEqual(3.299177310314662, budget.Points[1].ObservedCapacityCpuPercent!.Value, 0.000001);
        Assert.AreEqual(2.4542653342622747, budget.Points[2].ObservedCapacityCpuPercent!.Value, 0.000001);
        Assert.IsTrue(budget.Points[2].CpuCoveragePartial, "A first worker CPU value is a baseline, not an interval charge.");
        budget.Add(6154.165, new(5968.75, 1, 99864576, 1), new(984.375, 1, 44343296, 1));
        Assert.AreEqual("CpuBudgetExceeded", budget.FailureCode);
        Assert.AreEqual(3.9635627284690815, budget.Points[3].ObservedCapacityCpuPercent!.Value, 0.000001);
        Assert.IsTrue(budget.Points[3].Ui.PrivateBytes + budget.Points[3].Worker!.PrivateBytes < DevelopmentLab.ResourceBudget.MaximumPrivateBytes);
        Assert.IsTrue(100 * (budget.Points[3].Ui.CpuMs - budget.Points[2].Ui.CpuMs) /
            ((budget.Points[3].ElapsedMs - budget.Points[2].ElapsedMs) * 20) > DevelopmentLab.ResourceBudget.MaximumCpuPercent,
            "UI CPU alone exceeded the unchanged limit; missing thermal helpers do not explain this stop.");
    }

    [STATestMethod(UseSTASynchronizationContext = true)]
    [DoNotParallelize]
    public async Task GuardStoppedSessionRequiresFreshWindowAndReportsItsOwnCause()
    {
        using var preferences = new ProductExperienceTests.TransientWindowPreferences();
        for (var round = 0; round < 2; round++)
        {
            SupportSourceState.UpdateLiveFailure(null, null, null); // Fresh app context, without real processes.
            await using var model = new MainViewModel(new SuppliedProvider(), new FastDelayClock(), enableMonitoring: true,
                extendedSessions: true, newSession: () => new SuppliedProvider());
            var window = new MainWindow(model);
            window.EnableProductExperience(); model.ConfirmPowerNotificationsReady();
            var budget = new DevelopmentLab.ResourceBudget(1);
            if (round == 0) { budget.Add(0, new(0, 1, DevelopmentLab.ResourceBudget.MaximumPrivateBytes + 1, 1), null); }
            else { for (var i = 0; i <= 3; i++) { budget.Add(2000 * i, new(60 * i, 1, 1, 1), null); } }
            Task? stopped = null; var requested = false;
            void Sample(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
            {
                if (args.PropertyName != nameof(MainViewModel.MonitoringSamples) || model.MonitoringSamples != 1 || requested) { return; }
                requested = true;
                model.RecordGuardFailure(budget); model.ExpireDiagnostics();
                stopped = model.StopForMonitoringGuardAsync(budget.FailureCode!);
            }
            model.PropertyChanged += Sample;
            try
            {
                await model.PrepareMonitoringGuardAsync(default); model.ConfirmMonitoringGuardReady();
                await model.StartMonitoringAsync().WaitAsync(TimeSpan.FromSeconds(5));
                Assert.IsNotNull(stopped); await stopped.WaitAsync(TimeSpan.FromSeconds(5));
                model.CompleteMonitoringGuard(); model.ExpireDiagnostics();
                Assert.AreEqual(budget.FailureCode, SupportSourceState.Current.ResourceGuard?.Code);
                Assert.AreEqual("ResourceGuard", SupportSourceState.Current.LiveFailureCause);
                Assert.IsFalse(model.CanStartMonitoring, "A safety stop must not silently restart or be treated as an ordinary operator pause.");
                await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => model.PrepareMonitoringGuardAsync(default));
            }
            finally
            {
                model.PropertyChanged -= Sample;
                await model.StopMonitoringAsync().WaitAsync(TimeSpan.FromSeconds(5));
                var closed = false; var frame = new DispatcherFrame();
                var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                timeout.Tick += (_, _) => frame.Continue = false;
                window.Closed += (_, _) => { closed = true; frame.Continue = false; };
                window.Close();
                if (!closed) { timeout.Start(); Dispatcher.PushFrame(frame); }
                timeout.Stop(); Assert.IsTrue(closed);
                SupportSourceState.UpdateLiveFailure(null, null, null);
            }
        }
    }

    [TestMethod]
    public void ResourceGuardDoesNotChargeLifetimeCpuAtFirstAppearanceOrAfterGap()
    {
        var budget = new DevelopmentLab.ResourceBudget(1);
        budget.Add(0, new(0, 1, 1, 1), null);
        budget.Add(2000, new(0, 1, 1, 1), new(60000, 1, 1, 1));
        Assert.AreEqual(0d, budget.Points[^1].ObservedCapacityCpuPercent);
        Assert.IsNull(budget.Points[^1].EffectiveCapacityCpuPercent);
        budget.Add(4000, new(0, 1, 1, 1), new(60010, 1, 1, 1));
        Assert.AreEqual(.5, budget.Points[^1].EffectiveCapacityCpuPercent);
        budget.Add(6000, new(0, 1, 1, 1), null);
        budget.Add(8000, new(0, 1, 1, 1), new(90000, 1, 1, 1));
        Assert.AreEqual(0d, budget.Points[^1].ObservedCapacityCpuPercent);
        Assert.IsNull(budget.FailureCode);
        // Missing helper readings do not exempt independently measured UI CPU from the guard.
        for (var i = 1; i <= 3; i++) { budget.Add(8000 + 2000 * i, new(60 * i, 1, 1, 1), null); }
        Assert.AreEqual("CpuBudgetExceeded", budget.FailureCode);
        Assert.IsNull(budget.Points[^1].EffectiveCapacityCpuPercent);
        Assert.AreEqual(3d, budget.Points[^1].ObservedCapacityCpuPercent);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(4)]
    [DataRow(20)]
    [DataRow(64)]
    public void RollingGuardKeepsEightHoursBoundedAndStillDetectsSustainedLoad(int cpu)
    {
        var budget = new DevelopmentLab.ResourceBudget(cpu, rolling: true);
        var workerMs = 0;
        const int intervals = 8 * 60 * 30;
        for (int i = 0; i <= intervals + 3; i++)
        {
            workerMs += (i > intervals || i % 10 is 2 or 3 ? 60 : 10) * cpu;
            budget.Add(i * 2000, new(0, 1, 1, 1), new(workerMs, 1, 1, 1));
            Assert.AreEqual(i == intervals + 3 ? "CpuBudgetExceeded" : null, budget.FailureCode);
        }
        Assert.AreEqual(DevelopmentLab.ResourceBudget.MaximumPoints, budget.Points.Count);
    }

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
        var details = budget.DescribeFailure()!;
        StringAssert.Contains(details, "CpuBudgetExceeded"); StringAssert.Contains(details, "CPU limit=2%");
        StringAssert.Contains(details, "consecutive intervals=3/3"); StringAssert.Contains(details, "logical processors=1");
        StringAssert.Contains(details, "workerCpuMs=340"); StringAssert.Contains(details, "uiCpuMs=0");
        StringAssert.Contains(details, "dtMs=2000"); StringAssert.Contains(details, "pairedWorkerDeltaMs=60");
        Assert.AreEqual(4, details.Split('\n').Count(line => line.StartsWith("tMs=", StringComparison.Ordinal)));
        Assert.IsTrue(details.Length <= DevelopmentLab.ResourceBudget.MaximumFailureDetailsCharacters);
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
        if (exceeded)
        {
            StringAssert.Contains(budget.DescribeFailure()!, "private limitMiB=350");
            Assert.IsTrue(budget.DescribeFailure()!.Length <= DevelopmentLab.ResourceBudget.MaximumFailureDetailsCharacters);
        }
        else { Assert.IsNull(budget.DescribeFailure()); }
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
            StringAssert.Contains(budget.DescribeFailure()!, "No valid triggering interval");
            Assert.IsFalse(budget.DescribeFailure()!.Contains("NaN", StringComparison.Ordinal));
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ResourceEvidenceKeepsMissingWorkerNullAndRetentionBounded(bool extended)
    {
        var budget = new DevelopmentLab.ResourceBudget(1, extended);
        budget.Add(0, new(0, 1, 1, 1), null);
        Assert.IsNull(budget.Points[0].EffectiveCapacityCpuPercent);
        budget.Add(2000, new(0, 1, 1, 1), new(10, 1, 1, 1));
        budget.Add(4000, new(0, 1, 1, 1), null);
        Assert.IsNull(budget.Points[^1].Worker);
        Assert.IsNull(budget.Points[^1].EffectiveCapacityCpuPercent);
        Assert.AreEqual(0d, budget.Points[^1].ObservedCapacityCpuPercent);
        Assert.IsTrue(budget.Points[^1].CpuCoveragePartial);
        for (var index = 3; index < 1000; index++) { budget.Add(index * 2000, new(0, 1, 1, 1), null); }
        Assert.HasCount(extended ? DevelopmentLab.ResourceBudget.ExtendedMaximumPoints : DevelopmentLab.ResourceBudget.MaximumPoints, budget.Points);
        Assert.AreEqual("ResourcePointBoundExceeded", budget.FailureCode);
        Assert.IsNull(budget.Points[0].Ui.ManagedHeapBytes);
        Assert.IsNull(budget.Points[0].UiDispatchDelayMs);
        StringAssert.Contains(budget.DescribeFailure()!, "workerCpuMs=N/A");
        StringAssert.Contains(budget.DescribeFailure()!, "pairedWorkerDeltaMs=N/A");
    }

    [TestMethod]
    public async Task ManualLiveOnlyDefersTheFirstOrdinaryGuardedSession()
    {
        await using var model = new MainViewModel(new SuppliedProvider(), enableMonitoring: true,
            extendedSessions: true, privatePreview: true, continuousMonitoring: true);
        Assert.IsFalse(model.DeferInitialLive(new ProductPreferences().StartLiveAutomatically));
        Assert.IsFalse(model.CanResumePreview);
        Assert.IsTrue(model.DeferInitialLive(false));
        Assert.IsTrue(model.CanResumePreview);
        Assert.AreEqual(0, model.MonitoringSamples);
        await model.PrepareMonitoringGuardAsync(default);
        Assert.IsFalse(model.CanResumePreview);
        Assert.IsFalse(model.DeferInitialLive(false));
        model.CompleteMonitoringGuard();
        Assert.IsFalse(model.CanResumePreview);
        Assert.IsFalse(MainWindow.CanSampleProcesses(false, 5, true, null));
        Assert.IsFalse(MainWindow.CanSampleProcesses(false, 7, true, "Starting"));
        Assert.IsTrue(MainWindow.CanSampleProcesses(false, 12, true, "Starting"));
        Assert.IsTrue(MainWindow.CanSampleProcesses(false, 6, true, "Ready"));
        Assert.IsTrue(MainWindow.CanSampleProcesses(false, 5, false, null));
        Assert.IsTrue(MainWindow.CanSampleProcesses(true, 5, true, "Starting"));
    }

    [TestMethod]
    public async Task OrdinaryLiveCanPassTenMinutesAndRetainsOnlyRecentHistory()
    {
        var clock = new FastDelayClock { FixedTimestamp = 0 };
        var provider = new SuppliedProvider { SourceStep = 1000 };
        await using var model = new MainViewModel(provider, clock, enableMonitoring: true,
            extendedSessions: true, continuousMonitoring: true);
        model.ConfirmPowerNotificationsReady();
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(MainViewModel.MonitoringSamples) || model.MonitoringSamples == 0) { return; }
            clock.FixedTimestamp = model.MonitoringSamples * 1000L;
            if (model.MonitoringSamples == 625) { _ = model.StopMonitoringAsync(); }
        };

        await model.StartMonitoringAsync().WaitAsync(TimeSpan.FromSeconds(20));

        Assert.AreEqual(625, provider.Calls);
        Assert.IsFalse(model.MonitoringTimeLimitReached);
        Assert.HasCount(300, model.HistoryReadings);
        Assert.AreEqual(325L, model.HistoryReadings[0].Sequence);

        var budget = new DevelopmentLab.ResourceBudget(1, extendedSessions: true, rolling: true);
        for (var index = 0; index < 400; index++) { budget.Add(index * 2000, new(0, 1, 1, 1), null); }
        Assert.IsNull(budget.FailureCode);
        Assert.HasCount(DevelopmentLab.ResourceBudget.MaximumPoints, budget.Points);
        budget.Add(800000, new(0, 1, 1, 1), null, gpuHelper: new(0, 1, DevelopmentLab.ResourceBudget.MaximumPrivateBytes, 1));
        Assert.AreEqual("PrivateMemoryBudgetExceeded", budget.FailureCode);
    }

    [TestMethod]
    public async Task GuardFailureContextIsFaultOnlySurvivesStopAndClearsOnSessionOrDispose()
    {
        var budget = new DevelopmentLab.ResourceBudget(1);
        budget.Add(0, new(0, 1, 1, 1), null);
        await using var model = new MainViewModel(new SuppliedProvider(), enableMonitoring: true);
        var empty = model.GuardFailureDetails;
        model.RecordGuardFailure(budget); Assert.AreEqual(empty, model.GuardFailureDetails);
        for (var i = 1; i <= 3; i++) { budget.Add(i * 2000, new(i * 60, 1, 1, 1), null); }
        model.RecordGuardFailure(budget); var first = model.GuardFailureDetails;
        var other = new DevelopmentLab.ResourceBudget(1);
        other.Add(0, new(0, 1, DevelopmentLab.ResourceBudget.MaximumPrivateBytes + 1, 1), null);
        model.RecordGuardFailure(other); Assert.AreEqual(first, model.GuardFailureDetails);
        Assert.IsFalse(model.DiagnosticsEnabled); Assert.IsFalse(model.DiagnosticsText.Contains("CpuBudgetExceeded", StringComparison.Ordinal));
        model.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(MainViewModel.GuardFailureDetails)) { throw new InvalidOperationException("private-observer"); } };
        await model.StopForMonitoringGuardAsync("CpuBudgetExceeded"); model.ExpireDiagnostics();
        Assert.AreEqual(DashboardState.Stopped, model.State); Assert.AreEqual(first, model.GuardFailureDetails);
        await model.DisposeAsync(); Assert.AreEqual(empty, model.GuardFailureDetails);
        model.RecordGuardFailure(budget); Assert.AreEqual(empty, model.GuardFailureDetails);
        await using var renewed = new MainViewModel(new SuppliedProvider(), enableMonitoring: true);
        renewed.RecordGuardFailure(budget); await renewed.PrepareMonitoringGuardAsync(default);
        Assert.AreEqual(empty, renewed.GuardFailureDetails); Assert.IsFalse(renewed.DiagnosticsEnabled);
    }

    [TestMethod]
    public void ReportSerializationHasAnActualUtf8ByteLimitAndNoGrowingBuffer()
    {
        const int limit = 256;
        var value = DevelopmentLab.SerializeReport(new { Text = "Tiếng Việt" }, limit);
        Assert.IsTrue(System.Text.Encoding.UTF8.GetByteCount(value) <= limit);
        using var parsed = JsonDocument.Parse(value);
        Assert.AreEqual("Tiếng Việt", parsed.RootElement.GetProperty("Text").GetString());
        Assert.ThrowsExactly<NotSupportedException>(() => DevelopmentLab.SerializeReport(new { Text = new string('x', limit) }, limit));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DevelopmentLab.SerializeReport(new { }, 1024 * 1024 + 1));
    }

    [TestMethod]
    public async Task ExtendedLimitRetains300FramesAndExplicitRestartUsesFreshSource()
    {
        await RunOnUiAsync(async () =>
        {
            var first = new SuppliedProvider();
            var second = new SuppliedProvider();
            var created = 0;
            await using var model = new MainViewModel(first, new FastDelayClock(), enableMonitoring: true,
                extendedSessions: true, newSession: () => { created++; return second; });
            var views = model.HistoryReadings;
            await model.StartMonitoringAsync();
            Assert.AreEqual(600, model.MonitoringSampleLimit);
            Assert.AreEqual(600, first.Calls);
            Assert.AreEqual(600, model.MonitoringSamples);
            Assert.AreEqual(300, model.HistoryFrameCount);
            Assert.IsTrue(model.HistoryPayloadBytes <= 8 * 1024 * 1024);
            var oldSession = model.HistoryReadings[0].SessionId;
            Assert.IsTrue(model.CanStartMonitoring);
            Assert.AreEqual(0, created, "A completed session must not create its replacement automatically.");
            Task? stop = null;
            void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
            {
                if (created == 1 && e.PropertyName == nameof(MainViewModel.MonitoringSamples) &&
                    model.State == DashboardState.Ready && model.MonitoringSamples == 5) { stop = model.StopMonitoringAsync(); }
            }
            model.PropertyChanged += Changed;
            try { await model.StartMonitoringAsync(); await stop!; }
            finally { model.PropertyChanged -= Changed; }
            Assert.AreEqual(1, created);
            Assert.AreEqual(5, second.Calls);
            Assert.AreSame(views, model.HistoryReadings);
            Assert.AreEqual(0L, model.HistoryReadings[0].Sequence);
            Assert.AreNotEqual(oldSession, model.HistoryReadings[0].SessionId);
            await model.StopAsync();
            Assert.IsFalse(model.CanStartMonitoring, "Closing/disposal is terminal even with a restart factory.");
        });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ExtendedTimeBoundWinsBeforeTheSampleLimit(bool privatePreview)
    {
        await RunOnUiAsync(async () =>
        {
            var clock = new FastDelayClock { FixedTimestamp = 0 };
            var provider = new SuppliedProvider { Quality = MeasurementQuality.Measured, BeforeRead = _ => { clock.FixedTimestamp += 200000; return Task.CompletedTask; } };
            await using var model = new MainViewModel(provider, clock, enableMonitoring: true, extendedSessions: true, privatePreview: privatePreview);
            await model.StartMonitoringAsync();
            Assert.AreEqual(3, provider.Calls);
            Assert.AreEqual(3, model.MonitoringSamples);
            Assert.IsTrue(model.MonitoringTimeLimitReached);
            Assert.AreEqual(DashboardState.Stopped, model.State);
            Assert.IsFalse(model.CanStopMonitoring);
        });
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
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public async Task ManualPreparationStopOrCloseOwnsPendingResourceReadAndNeverSamples(bool close, bool extended)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<DevelopmentLab.ProcessResources>(TaskCreationOptions.RunContinuationsAsynchronously);
        var provider = new SuppliedProvider();
        await using var model = new MainViewModel(provider, enableMonitoring: true, extendedSessions: extended,
            newSession: extended ? () => new SuppliedProvider() : null);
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
        Assert.AreEqual(extended && !close, model.CanStartMonitoring);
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
    [DataRow("read", false)]
    [DataRow("memory", false)]
    [DataRow("deadline", false)]
    [DataRow("output", false)]
    [DataRow("read", true)]
    [DataRow("memory", true)]
    [DataRow("deadline", true)]
    [DataRow("output", true)]
    public async Task ResourceFailureBeforeAdmissionIsTerminalAndPreservesMissingEvidence(string scenario, bool extended)
    {
        var provider = new SuppliedProvider();
        await using var model = new MainViewModel(provider, enableMonitoring: true, extendedSessions: extended,
            newSession: extended ? () => new SuppliedProvider() : null);
        var clock = new FastDelayClock { FixedTimestamp = 0 };
        var window = new MainWindow(model, true, () =>
        {
            if (scenario == "deadline") { clock.FixedTimestamp = extended ? 615000 : 115000; }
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

    [TestMethod]
    public async Task ExtendedStopCannotReplaceAnUncooperativeReadOrPublishItsLateResult()
    {
        await RunOnUiAsync(async () =>
        {
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var first = new SuppliedProvider();
            first.BeforeRead = async _ => { if (first.Calls == 2) { entered.TrySetResult(); await release.Task; } };
            var second = new SuppliedProvider();
            var created = 0;
            await using var model = new MainViewModel(first, new FastDelayClock(), enableMonitoring: true,
                extendedSessions: true, newSession: () => { created++; return second; });
            var run = model.StartMonitoringAsync();
            await entered.Task;
            var stop = model.StopMonitoringAsync();
            try
            {
                Assert.IsFalse(stop.IsCompleted);
                Assert.IsFalse(model.CanStartMonitoring);
                Assert.ThrowsExactly<InvalidOperationException>(() => model.StartMonitoringAsync());
                Assert.AreEqual(0, created);
            }
            finally { release.TrySetResult(); }
            await stop;
            await run;
            Assert.AreEqual(1, model.HistoryFrameCount);
            Assert.AreEqual(0L, model.HistoryReadings[0].Sequence);
            Assert.IsTrue(model.CanStartMonitoring);
            await model.StartMonitoringAsync();
            Assert.AreEqual(1, created);
            Assert.AreEqual(600, second.Calls);
        });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ExtendedFailureOrCloseNeverInvokesTheReplacementFactory(bool close)
    {
        await RunOnUiAsync(async () =>
        {
            var provider = new SuppliedProvider { FaultAfter = close ? int.MaxValue : 1 };
            var created = 0;
            await using var model = new MainViewModel(provider, new FastDelayClock(), enableMonitoring: true,
                extendedSessions: true, newSession: () => { created++; return new SuppliedProvider(); });
            if (close) { await model.StopAsync(); }
            else { await model.StartMonitoringAsync(); }
            Assert.IsFalse(model.CanStartMonitoring);
            Assert.ThrowsExactly<InvalidOperationException>(() => model.StartMonitoringAsync());
            Assert.AreEqual(0, created);
        });
    }

    [TestMethod]
    [DoNotParallelize] // Real bounded subprocess lifecycle; unrelated CPU-heavy fixtures must not consume its wall-clock deadlines.
    public async Task ExplicitRestartWaitsForOwnedFixtureExitAndUsesANewSession()
    {
        await RunOnUiAsync(async () =>
        {
            var executable = Path.Combine(AppContext.BaseDirectory, "CollectorFixture", "Nexalyt.CollectorFixture.exe");
            var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(executable)));
            MetricCapability[] capabilities = [new("fixture.value", "%", "supplied-only", "test-only")];
            var providers = new List<Nexalyt.Modules.Telemetry.IsolatedObservationProvider>(2);
            IObservationProvider Create()
            {
                if (providers.Count > 0)
                {
                    Assert.IsFalse(providers[^1].CleanupPending);
                    Assert.AreEqual(0, providers[^1].LastExitCode);
                    Assert.IsNull(providers[^1].Resources);
                }
                var provider = new Nexalyt.Modules.Telemetry.IsolatedObservationProvider(executable, hash,
                    "fixture/normal", capabilities, TimeSpan.FromSeconds(5));
                providers.Add(provider);
                return provider;
            }
            await using var model = new MainViewModel(Create(), new FastDelayClock(), enableMonitoring: true,
                extendedSessions: true, newSession: Create);
            model.ConfirmPowerNotificationsReady(); // Inject readiness; no SystemEvents registration/native collector.
            Task? stop = null;
            void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
            {
                if (e.PropertyName == nameof(MainViewModel.MonitoringSamples) && model.State == DashboardState.Ready && model.MonitoringSamples == 3)
                {
                    stop = model.StopMonitoringAsync();
                }
            }
            model.PropertyChanged += Changed;
            try
            {
                await model.StartMonitoringAsync();
                Assert.IsNotNull(stop, $"Three-sample stop was never reached:state={model.State};reason={model.Cards[0].Reason};failure={providers[^1].LastReadFailure};exit={providers[^1].LastExitCode}");
                await stop;
                Assert.AreEqual(3, model.HistoryFrameCount);
                var session = model.HistoryReadings[0].SessionId;
                Assert.IsTrue(model.CanStartMonitoring);
                stop = null; // A completed first Stop must not stand in for the second session.
                await model.StartMonitoringAsync();
                Assert.IsNotNull(stop, $"Three-sample stop was never reached:state={model.State};reason={model.Cards[0].Reason};failure={providers[^1].LastReadFailure};exit={providers[^1].LastExitCode}");
                await stop;
                Assert.HasCount(2, providers);
                Assert.AreEqual(3, model.HistoryFrameCount);
                Assert.AreEqual(0L, model.HistoryReadings[0].Sequence);
                Assert.AreNotEqual(session, model.HistoryReadings[0].SessionId);
                Assert.IsFalse(providers[1].CleanupPending);
                Assert.AreEqual(0, providers[1].LastExitCode);
                Assert.IsNull(providers[1].Resources);
                await model.StopForPowerTransitionAsync();
                Assert.IsFalse(model.CanStartMonitoring);
                Assert.ThrowsExactly<InvalidOperationException>(() => model.StartMonitoringAsync());
            }
            finally { model.PropertyChanged -= Changed; }
        });
    }

    [STATestMethod(UseSTASynchronizationContext = true)]
    [DoNotParallelize]
    public async Task ExtendedCompiledControlsRestartAndResetGuardEvidenceWithoutShowingAWindow()
    {
        var clock = new FastDelayClock { ScaleDurations = true };
        var first = new SuppliedProvider { Quality = MeasurementQuality.Measured, Capabilities = GuardCapabilities };
        var second = new SuppliedProvider { Quality = MeasurementQuality.Measured, Capabilities = GuardCapabilities };
        var created = 0;
        await using var model = new MainViewModel(first, clock, enableMonitoring: true, extendedSessions: true,
            newSession: () => { created++; return second; });
        var captures = 0;
        var window = new MainWindow(model, true, () =>
        {
            captures++;
            return Task.FromResult(new DevelopmentLab.ProcessResources(0, 1, 1, 1, 100, 200, 1, 0, 0));
        }, clock, () => true);
        var start = (Button)window.FindName("StartMonitoringButton");
        var stop = (Button)window.FindName("StopMonitoringButton");
        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainViewModel.MonitoringSamples) && model.State == DashboardState.Ready && model.MonitoringSamples == 5)
            {
                stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
        }
        var previousOutput = Console.Out;
        using var output = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
        Console.SetOut(output);
        model.PropertyChanged += Changed;
        try
        {
            for (var index = 0; index < 2; index++)
            {
                window.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
                Assert.IsTrue(start.IsEnabled);
                start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await PumpTrialAsync(window.RunDevelopmentTrialAsync(false));
                Assert.AreEqual(5, model.MonitoringSamples);
                Assert.AreEqual(5, model.HistoryFrameCount);
                Assert.IsTrue(model.CanStartMonitoring);
                Assert.IsFalse(window.IsVisible);
            }
            Assert.AreEqual(1, created);
            Assert.AreEqual(5, first.Calls);
            Assert.AreEqual(5, second.Calls);
            var reports = output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
            Assert.HasCount(2, reports);
            Guid? previousSession = null;
            foreach (var line in reports)
            {
                using var report = JsonDocument.Parse(line);
                Assert.AreEqual(600, report.RootElement.GetProperty("SampleLimit").GetInt32());
                var observations = report.RootElement.GetProperty("Observations");
                Assert.AreEqual(5, observations.GetArrayLength());
                var session = observations[0].GetProperty("Values")[0].GetProperty("SessionId").GetGuid();
                Assert.AreNotEqual(previousSession, session);
                previousSession = session;
                for (var index = 0; index < observations.GetArrayLength(); index++)
                {
                    Assert.AreEqual(index + 1, observations[index].GetProperty("Sample").GetInt32());
                    var values = observations[index].GetProperty("Values");
                    Assert.AreEqual(2, values.GetArrayLength());
                    Assert.IsTrue(values.EnumerateArray().All(value => value.GetProperty("SessionId").GetGuid() == session));
                }
                Assert.IsTrue(report.RootElement.GetProperty("Resources").GetArrayLength() >= 6);
                Assert.IsFalse(report.RootElement.GetProperty("MvpFlowPassed").GetBoolean(), "Fixture/early Stop cannot qualify native flow.");
            }
            Assert.IsTrue(captures >= 12, "Each explicit session has its own guarded baseline.");
        }
        finally
        {
            model.PropertyChanged -= Changed;
            Console.SetOut(previousOutput);
            await model.StopAsync();
            window.Close();
            window.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
        }
    }

    [TestMethod]
    [DataRow("dispose")]
    [DataRow("same")]
    [DataRow("catalog")]
    public async Task FailedRenewalKeepsHistoryAndBlocksFurtherReplacement(string failure)
    {
        await RunOnUiAsync(async () =>
        {
            var first = new SuppliedProvider();
            var created = 0;
            await using var model = new MainViewModel(first, new FastDelayClock(), enableMonitoring: true, extendedSessions: true,
                newSession: () =>
                {
                    created++;
                    return failure == "same" ? first : new SuppliedProvider { Capabilities = [] };
                });
            Task? stop = null;
            void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
            {
                if (e.PropertyName == nameof(MainViewModel.MonitoringSamples) && model.State == DashboardState.Ready &&
                    model.MonitoringSamples == 1) { stop = model.StopMonitoringAsync(); }
            }
            model.PropertyChanged += Changed;
            try { await model.StartMonitoringAsync(); await stop!; }
            finally { model.PropertyChanged -= Changed; }
            if (failure == "dispose") { first.BeforeDispose = () => Task.FromException(new IOException("PrivateFixtureFault")); }
            await Assert.ThrowsExactlyAsync<IOException>(() => model.StartMonitoringAsync());
            Assert.AreEqual(failure == "dispose" ? 0 : 1, created);
            Assert.AreEqual(1, model.HistoryFrameCount);
            Assert.IsFalse(model.CanStartMonitoring);
            Assert.IsTrue(model.Cards.All(card => card.Reason == "MonitoringSessionRenewalFailed"));
            Assert.ThrowsExactly<InvalidOperationException>(() => model.StartMonitoringAsync());
        });
    }

    private static readonly MetricCapability[] GuardCapabilities =
        [new("cpu.utilization", "%", "SuppliedOnly", "test-only"), new("memory.physical.used.percent", "%", "SuppliedOnly", "test-only")];

    [TestMethod]
    public async Task LateSensorRetirementReleasesOnlyTemporaryBlock()
    {
        using var stop = new CancellationTokenSource();
        var session = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Assert.IsFalse(MainWindow.SensorStopBlocked(false, session.Task, stop));
        stop.Cancel();
        Assert.IsFalse(await MainWindow.WaitForSensorStopAsync(session.Task, TimeSpan.Zero));
        Assert.IsTrue(MainWindow.SensorStopBlocked(false, session.Task, stop));
        session.SetResult();
        Assert.IsTrue(await MainWindow.WaitForSensorStopAsync(session.Task, TimeSpan.FromSeconds(1)));
        Assert.IsFalse(MainWindow.SensorStopBlocked(false, session.Task, stop));
        Assert.IsTrue(MainWindow.SensorStopBlocked(true, session.Task, stop));
    }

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
            // Hidden product history presentation is intentionally deferred; requesting it flushes retained source frames.
            model.SetLiveHistoryPresentationActive(true);
            PumpBindings();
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

    [STATestMethod(UseSTASynchronizationContext = true)]
    [DoNotParallelize]
    public async Task FaultReportPreservesActualFixtureTimeoutStageAndReasonAfterStop()
    {
        var executable = Path.Combine(AppContext.BaseDirectory, "CollectorFixture", "Nexalyt.CollectorFixture.exe");
        await using var provider = new IsolatedObservationProvider(executable,
            Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(executable))), "fixture/hang",
            [new("cpu.utilization", "%", "supplied-only", "test-only")], TimeSpan.FromSeconds(2));
        var clock = new FastDelayClock { ScaleDurations = true };
        await using var model = new MainViewModel(provider, clock, enableMonitoring: true, extendedSessions: true);
        model.ConfirmPowerNotificationsReady(); // Supplied readiness; no Window.Show or OS subscription.
        var window = new MainWindow(model, true, () => Task.FromResult(new DevelopmentLab.ProcessResources(0, 1, 1, 1)), clock, () => true);
        var previousOutput = Console.Out;
        using var output = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
        Console.SetOut(output);
        try
        {
            await PumpTrialAsync(window.RunDevelopmentTrialAsync(false));
            using var report = JsonDocument.Parse(output.ToString());
            var root = report.RootElement;
            Assert.AreEqual("MonitoringFaulted", root.GetProperty("FailureCode").GetString());
            Assert.AreEqual("CollectorReadTimedOut", root.GetProperty("ReadFailureReason").GetString());
            var failure = root.GetProperty("CollectorReadFailure");
            Assert.AreEqual("RequestExchange", failure.GetProperty("Stage").GetString());
            Assert.AreEqual("DeadlineExceeded", failure.GetProperty("Cause").GetString());
            Assert.IsTrue(failure.GetProperty("ElapsedMilliseconds").GetDouble() >= 0);
            Assert.AreEqual(JsonValueKind.Null, failure.GetProperty("NativeErrorCode").ValueKind);
            Assert.AreEqual(0, root.GetProperty("Samples").GetInt32());
            Assert.IsFalse(root.GetProperty("CleanupPending").GetBoolean());
            Assert.IsFalse(root.GetProperty("MvpFlowPassed").GetBoolean());
            Assert.IsFalse(model.CanStartMonitoring);
            Assert.IsTrue(model.Cards.All(card => card.Reason == "CollectorReadTimedOut"), "The guard must retain the original timeout reason after cleanup.");
            StringAssert.Contains(model.Cards[0].StatusText, "deadline expired");
            Assert.IsFalse(output.ToString().Contains(executable, StringComparison.Ordinal));
        }
        finally
        {
            Console.SetOut(previousOutput);
            await model.StopAsync();
            window.Close();
            window.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
        }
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

    [STATestMethod(UseSTASynchronizationContext = true)]
    [DoNotParallelize]
    [DataRow(true, false, 1)]
    [DataRow(false, false, 6)]
    [DataRow(true, true, 0)]
    public async Task LiveStartupChecksResourcesBeforeFirstReadWithoutRequiringFiniteLabBaseline(
        bool continuous, bool exceedsPrivateMemoryLimit, int expectedChecks)
    {
        var clock = new FastDelayClock();
        var captures = 0;
        int? checksBeforeFirstRead = null;
        var provider = new SuppliedProvider
        {
            BeforeRead = _ =>
            {
                checksBeforeFirstRead ??= captures;
                return Task.CompletedTask;
            }
        };
        await using var model = new MainViewModel(provider, clock, enableMonitoring: true,
            extendedSessions: true, privatePreview: true, continuousMonitoring: continuous);
        var window = new MainWindow(model, true, () =>
        {
            captures++;
            var memory = exceedsPrivateMemoryLimit ? DevelopmentLab.ResourceBudget.MaximumPrivateBytes + 1 : 1;
            return Task.FromResult(new DevelopmentLab.ProcessResources(0, 1, memory, 1));
        }, clock, () => true);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => closed.TrySetResult();
        Task? paused = null;
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MainViewModel.MonitoringSamples) && model.MonitoringSamples == 1)
            { paused ??= model.StopMonitoringAsync(); }
        };
        try
        {
            var run = window.StartPrivatePreviewAsync();
            await PumpTrialAsync(run);
            if (paused is not null) { await paused; }
            if (exceedsPrivateMemoryLimit)
            {
                Assert.AreEqual(0, provider.Calls);
                Assert.AreEqual(1, captures);
                StringAssert.Contains(model.GuardFailureDetails, "PrivateMemoryBudgetExceeded");
            }
            else
            {
                Assert.AreEqual(1, provider.Calls);
                Assert.AreEqual(expectedChecks, checksBeforeFirstRead);
            }
        }
        finally { window.Close(); await PumpTrialAsync(closed.Task); }
    }

    [STATestMethod]
    [DoNotParallelize]
    [DataRow("pause")]
    [DataRow("read-fault")]
    [DataRow("resource-fault")]
    [DataRow("cpu-fault")]
    [DataRow("close-preparing")]
    [DataRow("close-preparing-drain")]
    [DataRow("close-preparing-wait")]
    [DataRow("close-reading")]
    public void PreviewLoadedAutoStartsOnceRecordingCannotControlLiveAndCloseDrains(string scenario)
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        ProductExperienceTests.PumpFixtureTask(RunAsync(), TimeSpan.FromSeconds(10));
        async Task RunAsync()
        {
            var clock = new FastDelayClock();
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var maintenanceDrain = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var captureReturning = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            MaintenanceViewModel? pendingMaintenance = null;
            var provider = new SuppliedProvider
            {
                Quality = MeasurementQuality.Measured,
                FaultAfter = scenario == "read-fault" ? 2 : int.MaxValue
            };
            if (scenario == "close-reading")
            {
                provider.BeforeRead = async _ => { if (provider.Calls == 2) { entered.TrySetResult(); await release.Task; } };
            }
            await using var model = new MainViewModel(provider, clock, enableMonitoring: true, extendedSessions: true, privatePreview: true);
            var captures = 0;
            var resourceOrigin = clock.GetTimestamp();
            var window = new MainWindow(model, true, async () =>
            {
                captures++;
                if (scenario.StartsWith("close-preparing", StringComparison.Ordinal) && captures == 1) { entered.TrySetResult(); await release.Task; captureReturning.TrySetResult(); }
                return new DevelopmentLab.ProcessResources(scenario == "cpu-fault" && captures > 6
                    ? clock.GetElapsedTime(resourceOrigin).TotalMilliseconds * Environment.ProcessorCount * .1 : 0, 1,
                    scenario == "resource-fault" && captures > 6 ? DevelopmentLab.ResourceBudget.MaximumPrivateBytes + 1 : 1, 1);
            }, clock, () => true); // Nonshown compiled Window; all measurements supplied, no OS power subscription.
            window.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
            var toggle = (CheckBox)window.FindName("DiagnosticsToggle");
            Assert.IsFalse(model.DiagnosticsEnabled);
            toggle.IsChecked = scenario != "cpu-fault";
            Assert.AreEqual(scenario != "cpu-fault", model.DiagnosticsEnabled);
            var closed = false;
            var closeCompleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            window.Closed += (_, _) => { closed = true; closeCompleted.TrySetResult(); };
            var recording = (Button)window.FindName("StartRecordingButton");
            var stopRecording = (Button)window.FindName("StopRecordingButton");
            var pause = (Button)window.FindName("PauseLiveButton");
            void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
            {
                if (scenario != "pause" || args.PropertyName != nameof(MainViewModel.MonitoringSamples)) { return; }
                if (model.MonitoringSamples == 2)
                {
                    recording.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    stopRecording.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                if (model.MonitoringSamples == 5) { pause.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
            }
            model.PropertyChanged += Changed;
            var prior = Console.Out;
            using var output = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
            Console.SetOut(output);
            try
            {
                window.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
                Assert.IsFalse(recording.IsEnabled);
                Assert.IsFalse(stopRecording.IsEnabled);
                Assert.IsFalse(((Button)window.FindName("StartMonitoringButton")).IsVisible);
                window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                var run = window.StartPrivatePreviewAsync();
                Assert.AreSame(run, window.StartPrivatePreviewAsync());
                window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent)); // Repeated Loaded must not create another run.
                if (scenario.StartsWith("close-", StringComparison.Ordinal))
                {
                    await PumpTrialAsync(entered.Task);
                    if (scenario is "close-preparing-drain" or "close-preparing-wait")
                    {
                        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                        var maintenance = (MaintenanceViewModel)typeof(MainWindow).GetField("_maintenance", flags)!.GetValue(window)!;
                        // Loaded starts the follow-up concurrently with Live. Its finally clears
                        // both fields, so let it finish before installing the controlled drain.
                        await maintenance.WaitForIdleAsync(CancellationToken.None);
                        Assert.IsFalse(maintenance.IsWorking);
                        pendingMaintenance = maintenance;
                        typeof(MaintenanceViewModel).GetField("_busy", flags)!.SetValue(maintenance, scenario == "close-preparing-wait");
                        typeof(MaintenanceViewModel).GetField("_active", flags)!.SetValue(maintenance, maintenanceDrain.Task);
                    }
                    window.Close();
                    if (scenario == "close-preparing-drain")
                    {
                        Assert.IsTrue((bool)typeof(MainViewModel).GetField("_shutdown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(model)!, "Live admission must be fenced before maintenance drain yields.");
                    }
                    Assert.IsFalse(closed, "Close retains ownership while a resource/read callback is pending.");
                    release.TrySetResult();
                    if (scenario == "close-preparing-wait")
                    {
                        Assert.IsTrue(window.WaitingForMaintenanceClose);
                        await PumpTrialAsync(captureReturning.Task);
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        Assert.AreEqual(0, provider.Calls, "Pending close must pause admission without cancelling the maintenance choice.");
                        Assert.IsTrue(window.WaitingForMaintenanceClose); Assert.IsFalse(closed);
                        maintenanceDrain.TrySetResult();
                        typeof(MaintenanceViewModel).GetMethod("SetBusy", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(pendingMaintenance, [false]);
                    }
                }
                await PumpTrialAsync(run);
                if (scenario.StartsWith("close-", StringComparison.Ordinal))
                {
                    Assert.AreEqual(scenario == "close-reading" ? 2 : 0, provider.Calls, "Closing must admit no new read while maintenance drains.");
                    maintenanceDrain.TrySetResult();
                    await PumpTrialAsync(closeCompleted.Task);
                    Assert.IsTrue(closed, "Check terminal history only after the owned window actually closes.");
                    Assert.IsFalse((bool)typeof(MainWindow).GetField("_trialStopRequested", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!, "Close must not be reported as a Stop-button qualification.");
                }
                window.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
                Assert.AreEqual(DashboardState.Stopped, model.State);
                Assert.IsFalse(model.CanStartMonitoring, "No automatic or manual budget reset in this Preview.");
                Assert.AreSame(run, window.StartPrivatePreviewAsync());
                Assert.ThrowsExactly<InvalidOperationException>(() => model.StartMonitoringAsync());
                Assert.IsFalse(model.CanStartRecording);
                Assert.IsFalse(model.CanStopRecording);
                model.ExpireDiagnostics();
                window.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
                Assert.AreEqual(model.DiagnosticsText, ((TextBox)window.FindName("DiagnosticsReport")).Text);
                Assert.AreEqual(string.Empty, output.ToString(), "Preview must not emit the lab telemetry trace.");
                if (scenario == "pause")
                {
                    Assert.AreEqual(5, provider.Calls, "Recording controls must not stop Live at sample2.");
                    Assert.AreEqual(5, model.HistoryFrameCount);
                    Assert.AreEqual(5, ((DataGrid)window.FindName("HistoryGrid")).Items.Count);
                    Assert.IsFalse(closed, "Pause retains inspectable history and the Window.");
                }
                else if (scenario.StartsWith("close-preparing", StringComparison.Ordinal)) { Assert.AreEqual(0, provider.Calls); }
                else if (scenario == "close-reading") { Assert.AreEqual(2, provider.Calls); Assert.AreEqual(0, model.HistoryFrameCount); }
                else { Assert.IsTrue(model.Cards.All(card => card.ValueText == "N/A")); }
                if (scenario == "read-fault") { Assert.IsTrue(model.Cards.All(card => card.Reason == "ObservationReadFailed"), "The guard must preserve the source failure instead of replacing it with MonitoringFaulted."); }
                if (scenario == "resource-fault") { Assert.IsTrue(model.Cards.All(card => card.Reason == "PrivateMemoryBudgetExceeded"), "A resource safety cause must still take precedence when it stops the run."); }
                if (scenario is "cpu-fault" or "resource-fault")
                {
                    var reason = scenario == "cpu-fault" ? "CpuBudgetExceeded" : "PrivateMemoryBudgetExceeded";
                    Assert.IsTrue(model.Cards.All(card => card.Reason == reason));
                    StringAssert.Contains(model.GuardFailureDetails, reason);
                    Assert.AreEqual(model.GuardFailureDetails, ((TextBox)window.FindName("GuardFailureContext")).Text);
                    Assert.IsTrue(model.GuardFailureDetails.Length <= DevelopmentLab.ResourceBudget.MaximumFailureDetailsCharacters);
                    if (scenario == "cpu-fault")
                    {
                        Assert.IsFalse(model.DiagnosticsEnabled); StringAssert.Contains(model.RefreshGuidance, "Nexalyt exceeded");
                        toggle.IsChecked = true; model.ExpireDiagnostics();
                        StringAssert.Contains(model.DiagnosticsText, "CpuBudgetExceeded");
                    }
                }
                else { Assert.IsFalse(model.GuardFailureDetails.Contains("Historical resource guard decision", StringComparison.Ordinal)); }
                Assert.IsTrue(model.HistoryFrameCount <= 300);
            }
            finally
            {
                maintenanceDrain.TrySetResult();
                if (pendingMaintenance is not null) { typeof(MaintenanceViewModel).GetMethod("SetBusy", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(pendingMaintenance, [false]); }
                release.TrySetResult();
                model.PropertyChanged -= Changed;
                await model.StopAsync();
                window.Close();
                await PumpTrialAsync(closeCompleted.Task);
                Console.SetOut(prior);
            }
            Assert.IsTrue(closed);
            Assert.IsFalse(model.GuardFailureDetails.Contains("Historical resource guard decision", StringComparison.Ordinal));
            StringAssert.Contains(model.DiagnosticsText, "WindowClosed");
            StringAssert.Contains(model.DiagnosticsText, "ShutdownRequested");
            Assert.IsTrue(System.Text.Encoding.UTF8.GetByteCount(model.DiagnosticsText) <= 16384);
            Assert.IsFalse(model.DiagnosticsText.Contains("SuppliedMonitoringFault", StringComparison.Ordinal));
            if (scenario == "read-fault") { StringAssert.Contains(model.DiagnosticsText, "ObservationReadFailed"); }
            if (scenario == "resource-fault") { StringAssert.Contains(model.DiagnosticsText, "PrivateMemoryBudgetExceeded"); }
            var report = (TextBox)window.FindName("DiagnosticsReport");
            Assert.IsTrue(report.IsReadOnly);
            Assert.IsFalse(report.IsUndoEnabled);

        }
    }

    [STATestMethod]
    [DoNotParallelize]
    public void UnavailablePreviewNeverAutoReadsAndExplainsUnavailability()
    {
        // Loaded starts bounded metadata work; close must resume on this fixture's
        // WPF dispatcher, just as it does in the real Application message loop.
        using var context = new ProductExperienceTests.FixtureDispatcherContext();
        var provider = new SuppliedProvider();
        var model = new MainViewModel(provider, privatePreview: true);
        model.SetPreviewStartupFailure(DevelopmentLab.DescribeStartupFailure(new System.IO.InvalidDataException("LabUntrustedWriterAcl")));
        var window = new MainWindow(model);
        var closed = false;
        var frame = new DispatcherFrame();
        var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        timeout.Tick += (_, _) => frame.Continue = false;
        window.Closed += (_, _) => { closed = true; frame.Continue = false; };
        try
        {
            window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            window.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
            Assert.AreEqual(0, provider.Calls);
            Assert.IsFalse(model.CanStartMonitoring);
            Assert.IsTrue(model.Cards.All(card => card.ValueText == "N/A" && card.Reason == "PreviewDeploymentUnavailable"));
            StringAssert.Contains(model.RefreshGuidance, "untrusted account");
            StringAssert.Contains(model.ReadingSummary, "UntrustedWriterPermissions");
            var panel = (StackPanel)window.FindName("RefreshPanel");
            Assert.AreEqual(model.RefreshGuidance, ((TextBlock)panel.Children[1]).Text);
            var details = panel.Children.OfType<Expander>().Single();
            Assert.IsFalse(details.IsExpanded);
            Assert.AreEqual(model.ReadingSummary, ((TextBlock)details.Content).Text);
            Assert.ThrowsExactly<InvalidOperationException>(() => model.SetPreviewStartupFailure(DevelopmentLab.DescribeStartupFailure(new InvalidOperationException("private-second-error"))));
            Assert.IsFalse(((Button)window.FindName("StartRecordingButton")).IsEnabled);
        }
        finally
        {
            Assert.IsTrue(model.StopAsync().IsCompletedSuccessfully, "A never-started Preview has no worker/read to drain.");
            window.Close();
            if (!closed) { timeout.Start(); Dispatcher.PushFrame(frame); }
            timeout.Stop();
        }
        Assert.IsTrue(closed);
        var disposal = model.DisposeAsync().AsTask();
        Assert.IsTrue(disposal.IsCompletedSuccessfully);
        disposal.GetAwaiter().GetResult();
    }

    [TestMethod]
    public async Task StartupFailureGuidanceIsBoundedAndNeverExportsExceptionDataOrEnablesLive()
    {
        (Exception Error, string Code)[] cases =
        [
            (new System.IO.FileNotFoundException("private-token", "C:\\Users\\private-name\\secret"), "DeploymentMissing"),
            (new System.IO.DirectoryNotFoundException("private-token"), "DeploymentMissing"),
            (new UnauthorizedAccessException("private-token"), "DeploymentAccessDenied"),
            (new System.Security.SecurityException("private-token"), "DeploymentAccessDenied"),
            (new System.IO.InvalidDataException("LabUntrustedWriterAcl"), "UntrustedWriterPermissions"),
            (new System.IO.InvalidDataException("LabUntrustedOwner"), "UntrustedDeploymentOwner"),
            (new System.IO.InvalidDataException("LabReparsePath"), "DeploymentLinkRejected"),
            (new System.IO.InvalidDataException("LabArtifactMismatch"), "DeploymentIntegrityMismatch"),
            (new System.IO.InvalidDataException("LabRequiresUnelevatedWindowsX64"), "UnsupportedLaunchContext"),
            (new System.IO.InvalidDataException("LabPathOutsidePrivateRoot"), "PreviewNotActivated"),
            (new System.IO.InvalidDataException("LabUnexpectedDeploymentEntry"), "DeploymentLayoutInvalid"),
            (new JsonException("private-token"), "DeploymentManifestInvalid"),
            (new FormatException("private-token"), "DeploymentManifestInvalid"),
            (new System.IO.InvalidDataException("LabUntrustedWriterAcl\nprivate-token"), "DeploymentVerificationFailed"),
            (new InvalidOperationException("private-token", new InvalidOperationException("private-inner")), "DeploymentVerificationFailed"),
        ];
        foreach (var (error, code) in cases)
        {
            var failure = DevelopmentLab.DescribeStartupFailure(error);
            Assert.AreEqual(code, failure.Code);
            var provider = new SuppliedProvider();
            await using var model = new MainViewModel(provider, privatePreview: true);
            model.SetPreviewStartupFailure(failure);
            Assert.IsTrue(model.RefreshGuidance.Length < 400);
            Assert.IsFalse((model.RefreshGuidance + model.ReadingSummary).Contains("private-", StringComparison.Ordinal));
            Assert.IsFalse(model.CanStartMonitoring); Assert.IsFalse(model.CanStopMonitoring);
            Assert.IsFalse(model.CanStartRecording); Assert.IsFalse(model.CanStopRecording);
            Assert.IsFalse(model.DiagnosticsEnabled); Assert.AreEqual(0, model.HistoryFrameCount);
            Assert.AreEqual(0, provider.Calls);
            Assert.IsTrue(model.Cards.All(card => card.ValueText == "N/A"));
        }
        await using var live = new MainViewModel(new SuppliedProvider(), enableMonitoring: true);
        Assert.ThrowsExactly<InvalidOperationException>(() => live.SetPreviewStartupFailure(DevelopmentLab.DescribeStartupFailure(new InvalidOperationException())));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task PreviewBoundsAndSyntheticRejectionCannotBeBypassed(bool synthetic)
    {
        await RunOnUiAsync(async () =>
        {
            var provider = new SuppliedProvider { Quality = synthetic ? MeasurementQuality.Synthetic : MeasurementQuality.Measured };
            await using var model = new MainViewModel(provider, new FastDelayClock(), enableMonitoring: true,
                extendedSessions: true, privatePreview: true);
            await model.StartMonitoringAsync();
            Assert.AreEqual(synthetic ? 1 : 600, provider.Calls);
            Assert.AreEqual(synthetic ? 0 : 600, model.MonitoringSamples);
            Assert.AreEqual(synthetic ? 0 : 300, model.HistoryFrameCount);
            Assert.IsFalse(model.CanStartMonitoring);
            Assert.IsTrue(model.Cards.All(card => card.ValueText == "N/A"));
            Assert.IsFalse(model.CanStartRecording);
        });
    }

    [TestMethod]
    [DataRow(null, null, false)]
    [DataRow(CollectorProfile.CpuRamName, null, false)]
    [DataRow(CollectorProfile.CombinedName, "c:\\", true)]
    [DataRow(CollectorProfile.PdhDiskName, @"c:\", true)]
    [DataRow(CollectorProfile.PdhGpuDiskName, @"c:\", true)]
    public void ManifestAndProfileSelectionAreExplicitAndBackwardCompatible(string? name, string? root, bool combined)
    {
        var profile = CollectorProfile.Parse(name, root);
        Assert.AreEqual(combined, profile.IsCombined); Assert.HasCount(combined ? 10 : 2, profile.Capabilities);
        Assert.AreEqual(combined ? "C:\\" : null, profile.VolumeRoot);
        var legacy = JsonSerializer.Deserialize<DevelopmentLab.Manifest>("{\"Ui\":{},\"Collector\":{},\"AutomatedTrial\":false,\"ExtendedSessions\":true}")!;
        Assert.IsFalse(CollectorProfile.Parse(legacy.MonitoringProfile, legacy.VolumeRoot).IsCombined);
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<MetricCapability>)profile.Capabilities).Clear());
    }

    [TestMethod]
    [DataRow("unknown", null)]
    [DataRow(CollectorProfile.CpuRamName, "C:\\")]
    [DataRow(CollectorProfile.CombinedName, null)]
    [DataRow(CollectorProfile.CombinedName, "C:")]
    [DataRow(CollectorProfile.CombinedName, "C:\\folder")]
    [DataRow(CollectorProfile.CombinedName, "\\\\server\\share")]
    public void InvalidProfileOrVolumeNeverFallsBackOrPerformsIo(string? name, string? root) =>
        Assert.ThrowsExactly<ArgumentException>(() => CollectorProfile.Parse(name, root));

    [TestMethod]
    public async Task IntegratedOverviewAcceptsOnlyItsGuardedRenewalFactory()
    {
        var legacy = CollectorProfile.Parse(CollectorProfile.CombinedName, @"C:\");
        var integrated = CollectorProfile.Parse(CollectorProfile.IntegratedOverviewName, @"C:\");
        var clock = new FastDelayClock();
        var reader = new CombinedReaders();
        WindowsObservationProvider Source() => legacy.Compose(reader, clock, Guid.NewGuid(), reader, reader);
        var source = Source();
        await using var model = new MainViewModel(source, clock, enableMonitoring: true, extendedSessions: true,
            newSession: Source, privatePreview: true, previewProfile: integrated);
        Assert.IsTrue(model.CanStartMonitoring);
        Assert.IsFalse(model.CanResumePreview);
        Assert.ThrowsExactly<ArgumentException>(() => new MainViewModel(source, clock, enableMonitoring: true, extendedSessions: true,
            newSession: Source, privatePreview: true, previewProfile: legacy));
        Assert.AreEqual(0, reader.Calls);
    }

    [STATestMethod(UseSTASynchronizationContext = true)]
    [DoNotParallelize]
    public async Task CombinedPreviewAutoLiveUsesTenReadingsRecordingDoesNotStopLiveAndPauseDrains()
    {
        var profile = CollectorProfile.Parse(CollectorProfile.CombinedName, "C:\\");
        var clock = new FastDelayClock(); var reader = new CombinedReaders();
        var source = profile.Compose(reader, clock, Guid.NewGuid(), reader, reader); // ONLY supplied readers; Measured here is adapter calculation behavior,not hardware evidence.
        Assert.AreEqual(0, reader.Calls);
        await using var model = new MainViewModel(source, clock, enableMonitoring: true, extendedSessions: true, privatePreview: true, previewProfile: profile);
        var window = new MainWindow(model, true, () => Task.FromResult(new DevelopmentLab.ProcessResources(0, 1, 1, 1)), clock, () => true);
        Task? stop = null; var readyChecked = false;
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); window.Closed += (_, _) => closed.TrySetResult();
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(MainViewModel.MonitoringSamples)) { return; }
            if (model.MonitoringSamples == 2)
            {
                Assert.HasCount(10, model.Cards); Assert.HasCount(2, model.GpuAdapters);
                Assert.AreEqual("32", model.Cards.Single(card => card.Capability.MetricId == "memory.physical.total").ValueText);
                Assert.AreEqual("8", model.Cards.Single(card => card.Capability.MetricId == "memory.physical.available").ValueText);
                Assert.AreEqual("24", model.Cards.Single(card => card.Capability.MetricId == "memory.physical.used").ValueText);
                Assert.AreEqual("Connected", model.Cards.Single(card => card.Capability.MetricId == "power.ac").ValueText);
                StringAssert.Contains(model.MonitoringNotice, "not SSD health"); StringAssert.Contains(model.Status, "System Overview");
                ((Button)window.FindName("StartRecordingButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                ((Button)window.FindName("StopRecordingButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                readyChecked = true;
            }
            if (model.MonitoringSamples == 5 && stop is null) { stop = model.StopMonitoringAsync(); }
        };
        try
        {
            window.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
            window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            var run = window.StartPrivatePreviewAsync(); await PumpTrialAsync(run); if (stop is not null) { await stop; }
            Assert.IsTrue(readyChecked); Assert.AreEqual(5, model.MonitoringSamples); Assert.AreEqual(5, model.HistoryFrameCount);
            Assert.IsFalse(model.CanStartMonitoring); Assert.IsFalse(model.CanStartRecording); Assert.IsFalse(model.CanStopRecording);
            Assert.AreSame(run, window.StartPrivatePreviewAsync()); Assert.AreEqual(3, reader.DisplayCalls); // Two adapters+one end probe,once for whole session.
            model.SelectedHistoryMetric = "memory.physical.used"; Assert.HasCount(5, model.HistoryReadings);
            Assert.IsTrue(model.HistoryReadings.All(item => item.Measurement.Unit == "GiB" && item.Measurement.Value == 24));
            model.SelectedHistoryMetric = "storage.volume.available"; Assert.IsTrue(model.HistoryReadings.All(item => item.Measurement.Unit == "GiB"));
        }
        finally { window.Close(); await PumpTrialAsync(closed.Task); }
    }

    [STATestMethod(UseSTASynchronizationContext = true)]
    [DoNotParallelize]
    [DataRow(560)]
    [DataRow(960)]
    public async Task FunctionalDashboardKeepsTenReadingsInBoundsWithSharedStylesAndHistory(int width)
    {
        var reader = new CombinedReaders(); // Supplied data only;no Windows/native/drive queries.
        var profile = CollectorProfile.Parse(CollectorProfile.CombinedName, "C:\\");
        await using var model = new MainViewModel(profile.Compose(reader, TimeProvider.System, Guid.NewGuid(), reader, reader));
        await model.LoadAsync(CancellationToken.None); await model.LoadAsync(CancellationToken.None);
        var window = new MainWindow(model);
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => closed.TrySetResult();
        try
        {
            window.ApplyTemplate();
            Assert.AreSame(window.FindResource("Nexalyt.Dashboard"), window.Style);
            Assert.IsNotNull(window.Background); Assert.IsNotNull(window.Foreground);
            ((TabItem)window.FindName("DetailsTab")).IsSelected = true;
            ((Expander)window.FindName("HardwareSourceDetails")).IsExpanded = true;
            var surface = (FrameworkElement)window.Content;
            surface.Measure(new Size(width - 16, 720)); surface.Arrange(new Rect(0, 0, width - 16, 720)); surface.UpdateLayout();
            var view = (ScrollViewer)window.FindName("DetailsScroll");
            window.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
            Assert.IsFalse(window.IsVisible); Assert.IsFalse(model.RequiresPowerNotifications);
            var cards = (ItemsControl)window.FindName("MetricCards"); Assert.HasCount(10, cards.Items);
            var boxes = new List<GroupBox>();
            foreach (var child in VisualChildren(cards)) { if (child is GroupBox box) { boxes.Add(box); } }
            Assert.HasCount(10, boxes);
            Assert.IsTrue(VisualChildren(cards).OfType<TextBlock>().Any(text => text.Text == model.Cards[0].ValueText));
            foreach (var box in boxes)
            {
                Assert.AreSame(window.FindResource("Nexalyt.MetricCard"), box.Style);
                var bounds = box.TransformToAncestor(view).TransformBounds(new Rect(box.RenderSize));
                Assert.IsTrue(bounds.Left >= 0 && bounds.Right <= view.ActualWidth + 1, "Cards must not require horizontal scrolling.");
                Assert.IsTrue(box.ActualWidth >= 190, "Minimum window width retains readable cards.");
                Assert.IsFalse(((StackPanel)box.Content).Children.OfType<Expander>().Single().IsExpanded);
            }
            var first = boxes[0].TransformToAncestor(cards).Transform(new Point());
            var second = boxes[1].TransformToAncestor(cards).Transform(new Point());
            if (width < 730)
            {
                Assert.IsTrue(window.NarrowLayout);
                Assert.AreEqual(1, window.ReadingColumns);
                Assert.AreEqual(first.X, second.X, 1);
                Assert.IsTrue(second.Y > first.Y);
            }
            else
            {
                Assert.IsFalse(window.NarrowLayout);
                Assert.AreEqual(2, window.ReadingColumns);
                Assert.AreEqual(first.Y, second.Y, 1);
                Assert.IsTrue(second.X > first.X);
            }
            var grid = (DataGrid)window.FindName("HistoryGrid"); Assert.HasCount(2, grid.Items);
            Assert.IsTrue(grid.IsReadOnly && grid.EnableRowVirtualization && grid.EnableColumnVirtualization);
            Assert.IsFalse(model.CanStartRecording); Assert.IsFalse(model.CanStopRecording);
            // Export only this nonshown supplied-data content,not a desktop screenshot or physical-DPI proof.
            var page = (FrameworkElement)view.Content;
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(page.ActualWidth),
                (int)Math.Ceiling(page.ActualHeight), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            var drawing = new System.Windows.Media.DrawingVisual();
            using (var context = drawing.RenderOpen())
            {
                var bounds = new Rect(0, 0, page.ActualWidth, page.ActualHeight);
                context.DrawRectangle(window.Background, null, bounds);
                context.DrawRectangle(new System.Windows.Media.VisualBrush(page), null, bounds);
            }
            bitmap.Render(drawing);
            var directory = Path.Combine(Path.GetTempPath(), "Nexalyt-functional-ui-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, "supplied-ui-" + width + ".png");
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using (var output = new FileStream(path, FileMode.CreateNew)) { encoder.Save(output); }
            Console.WriteLine("Supplied-only UI render: " + path);
        }
        finally { window.Close(); await PumpTrialAsync(closed.Task); }

        static IEnumerable<DependencyObject> VisualChildren(DependencyObject parent)
        {
            for (var index = 0; index < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); index++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, index); yield return child;
                foreach (var nested in VisualChildren(child)) { yield return nested; }
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task SteadyLiveKeepsStateStableAndPublishesEverySampleWithoutRepeatedAnnouncements(bool privatePreview)
    {
        await RunOnUiAsync(async () =>
        {
            var clock = new FastDelayClock(); var reader = new CombinedReaders();
            var profile = CollectorProfile.Parse(CollectorProfile.CombinedName, "C:\\");
            await using var model = new MainViewModel(profile.Compose(reader, clock, Guid.NewGuid(), reader, reader), clock,
                enableMonitoring: true, extendedSessions: true, privatePreview: privatePreview, previewProfile: privatePreview ? profile : null);
            var steady = false; var states = 0; var statuses = 0; var readiness = 0; var cards = 0;
            var sampleEvents = 0; var frameSizesCorrect = true; var guidance = new List<string>(); Task? stop = null;
            void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
            {
                if (steady)
                {
                    if (args.PropertyName == nameof(MainViewModel.State)) { states++; }
                    if (args.PropertyName == nameof(MainViewModel.Status)) { statuses++; }
                    if (args.PropertyName is nameof(MainViewModel.CanStartMonitoring) or nameof(MainViewModel.CanStopMonitoring)) { readiness++; }
                    if (args.PropertyName == nameof(MainViewModel.Cards)) { cards++; }
                    if (args.PropertyName == nameof(MainViewModel.RefreshGuidance)) { guidance.Add(model.RefreshGuidance); }
                }
                if (args.PropertyName != nameof(MainViewModel.MonitoringSamples) || model.MonitoringSamples == 0 || model.State != DashboardState.Ready) { return; }
                sampleEvents++; frameSizesCorrect &= model.Cards.Count == 10 && model.HistoryFrameCount == model.MonitoringSamples;
                if (model.MonitoringSamples == 1) { steady = true; }
                if (model.MonitoringSamples == 30) { steady = false; stop = model.StopMonitoringAsync(); }
            }
            model.PropertyChanged += Changed;
            try { await model.StartMonitoringAsync(); await stop!; }
            finally { steady = false; model.PropertyChanged -= Changed; }
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                Scope = "ManagedSuppliedReadersOnly_30Frames7Metrics",
                privatePreview,
                states,
                statuses,
                readiness,
                cards,
                GuidanceEvents = guidance.Count,
                sampleEvents,
                Frames = model.HistoryFrameCount
            }));
            Assert.IsTrue(frameSizesCorrect); Assert.AreEqual(30, sampleEvents); Assert.AreEqual(30, model.HistoryFrameCount);
            CollectionAssert.AreEqual(Enumerable.Range(0, 30).Select(value => (long)value).ToArray(), model.HistoryReadings.Select(item => item.Sequence).ToArray());
            Assert.AreEqual(0, states, "State notifications describe transitions,not each successful Live read.");
            Assert.AreEqual(privatePreview ? 0 : 29, statuses, "Only the legacy lab counter changes Status during steady Live.");
            Assert.AreEqual(0, readiness, "Start/Stop readiness stays fixed between accepted Live samples.");
            Assert.AreEqual(0, cards, "The stable ItemsSource is not re-published during steady Live samples.");
            Assert.AreEqual(privatePreview ? 1 : 0, guidance.Count, "Only the first Private Preview sample changes Preparing guidance to Live.");
            Assert.AreEqual(DashboardState.Stopped, model.State); Assert.IsFalse(model.CanStartMonitoring); Assert.IsFalse(model.CanStopMonitoring);
        });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task SteadyLiveHeldReadStillExpiresDisplayAndFencesCancellationOrFailure(bool fault)
    {
        await RunOnUiAsync(async () =>
        {
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var clock = new FastDelayClock { FixedTimestamp = 1000 };
            var provider = new SuppliedProvider { Quality = MeasurementQuality.Measured };
            provider.BeforeRead = async _ =>
            {
                if (provider.Calls != 2) { return; }
                entered.TrySetResult(); await release.Task; // Deliberately ignore cancellation to test the publication fence.
                if (fault) { throw new IOException("SuppliedOnly"); }
            };
            await using var model = new MainViewModel(provider, clock, enableMonitoring: true, extendedSessions: true, privatePreview: true);
            var states = new List<DashboardState>();
            model.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(MainViewModel.State)) { states.Add(model.State); } };
            var run = model.StartMonitoringAsync(); Task? stop = null;
            try
            {
                await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                Assert.AreEqual(DashboardState.Ready, model.State); Assert.AreEqual(1, model.MonitoringSamples);
                Assert.IsTrue(model.CanStopMonitoring); Assert.IsFalse(model.CanStartMonitoring); Assert.IsFalse(model.CanClearHistory);
                Assert.AreEqual("42", model.Cards[0].ValueText);
                clock.FixedTimestamp = 7000; model.ExpireReadings();
                Assert.AreEqual(MeasurementQuality.Stale, model.Cards[0].Quality); Assert.AreEqual("N/A", model.Cards[0].ValueText);
                Assert.AreEqual(MeasurementQuality.Measured, model.Cards[0].Observation!.Measurement.Quality);
                if (!fault) { stop = model.StopMonitoringAsync(); }
                Assert.IsFalse(run.IsCompleted); release.TrySetResult(); await run; if (stop is not null) { await stop; }
                Assert.AreEqual(2, provider.Calls); Assert.AreEqual(1, model.MonitoringSamples); Assert.AreEqual(1, model.HistoryFrameCount);
                Assert.AreEqual(0L, model.HistoryReadings.Single().Sequence);
                Assert.AreEqual(42d, model.HistoryReadings.Single().Measurement.Value);
                Assert.IsTrue(states.Contains(fault ? DashboardState.Faulted : DashboardState.Cancelled));
                Assert.AreEqual(DashboardState.Stopped, model.State); Assert.IsFalse(model.CanStartMonitoring); Assert.IsFalse(model.CanStopMonitoring);
                Assert.AreEqual(fault ? "ObservationReadFailed" : "RefreshCancelled", model.Cards[0].Reason);
            }
            finally { release.TrySetResult(); await model.StopMonitoringAsync(); await run; }
        });
    }

    private sealed class CombinedReaders : IWindowsSystemReader, IVolumeSpaceReader, IDisplayAdapterReader
    {
        private ulong _sequence;
        public int Calls { get; private set; }
        public int DisplayCalls { get; private set; }
        public WindowsReadResult<CpuSnapshot> ReadCpu() { Calls++; var n = ++_sequence; return new(value: new(new CpuCounters(n, 10 * n, 5 * n), 1)); }
        public WindowsReadResult<PhysicalMemorySnapshot> ReadPhysicalMemory() { Calls++; return new(value: new(32UL << 30, 8UL << 30)); }
        public WindowsReadResult<BatterySnapshot> ReadBattery() { Calls++; return new(value: new(8, 50, 1)); }
        WindowsReadResult<VolumeSpaceSnapshot> IVolumeSpaceReader.Read() { Calls++; return new(value: new(1L << 40, 256L << 30)); }
        DisplayAdapterRead IDisplayAdapterReader.Read(uint index) { Calls++; DisplayCalls++; return index switch { 0 => new(true, "Supplied GPU0", 5), 1 => new(true, "Supplied GPU1", 0), _ => default }; }
    }

    private static async Task RunOnUiAsync(Func<Task> action)
    {
        // The managed UI pump blocks while consuming its queue. Give it its own thread
        // instead of starving pool continuations needed by reads, cancellation and test deadlines.
        await Task.Factory.StartNew(() =>
        {
            Assert.IsFalse(Thread.CurrentThread.IsThreadPoolThread);
            using var context = new DashboardTests.FixtureUiContext(); context.Run(action);
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)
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
            // Non-realtime model tests yield via an asynchronous zero-due callback, rather than relying on
            // 600 nominal2ms OS timers fitting a10s envelope. Scaled Window guard tests retain cadence ratios.
            var delay = ScaleDurations ? TimeSpan.FromMilliseconds(Math.Max(1, dueTime.TotalMilliseconds / 100))
                : dueTime == TimeSpan.FromSeconds(1) || dueTime == TimeSpan.FromSeconds(3) ? TimeSpan.Zero : TimeSpan.FromMilliseconds(2);
            var timer = new Timer(callback, state, HoldDelay ? Timeout.InfiniteTimeSpan : delay, Timeout.InfiniteTimeSpan);
            DelayEntered.TrySetResult();
            return timer;
        }
    }

    [TestMethod]
    [DataRow(CollectorProfile.CpuRamName, false, false, false)]
    [DataRow(CollectorProfile.CombinedName, false, false, false)]
    [DataRow(CollectorProfile.PdhDiskName, false, true, false)]
    [DataRow(CollectorProfile.PdhGpuDiskName, false, true, false)]
    [DataRow(CollectorProfile.HealthName, true, false, false)]
    [DataRow(CollectorProfile.HardwareName, true, true, true)]
    public async Task PreviewNoticeDescribesSelectedSourcesWithoutClaimingMeasurementsOrReading(string name, bool health, bool counters, bool memory)
    {
        var profile = CollectorProfile.Parse(name, name == CollectorProfile.CpuRamName ? null : @"C:\", health ? 0 : null);
        var source = new SuppliedProvider { Capabilities = profile.Capabilities };
        await using var model = new MainViewModel(source, enableMonitoring: true, extendedSessions: true, privatePreview: true, previewProfile: profile);
        Assert.AreEqual(health, model.MonitoringNotice.Contains("one-time startup snapshot", StringComparison.Ordinal));
        Assert.AreEqual(counters, model.MonitoringNotice.Contains("disk read/write rates", StringComparison.Ordinal));
        Assert.AreEqual(memory, model.MonitoringNotice.Contains("dedicated/shared GPU memory usage", StringComparison.Ordinal));
        if (profile.IsCombined)
        {
            StringAssert.Contains(model.MonitoringNotice, "not SSD health");
            StringAssert.Contains(model.MonitoringNotice, "installed VRAM capacity");
            StringAssert.Contains(model.MonitoringNotice, "unverified");
        }
        Assert.AreEqual(0, source.Calls); Assert.IsFalse(model.DiagnosticsEnabled);
    }

    [STATestMethod(UseSTASynchronizationContext = true)]
    [DoNotParallelize]
    public async Task RamRecordingStopsIndependentlyAndRetainedSessionDoesNotRollWithLiveHistory()
    {
        var source = new SuppliedProvider { Quality = MeasurementQuality.Measured, MissingAt = 2 }; var clock = new FastDelayClock();
        await using var model = new MainViewModel(source, clock, enableMonitoring: true, extendedSessions: true, privatePreview: true);
        Assert.IsFalse(model.CanStartRecording);
        Task? stop = null; var seen = 0; string? retainedDetails = null;
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(MainViewModel.MonitoringSamples) || model.MonitoringSamples == seen) { return; }
            seen = model.MonitoringSamples;
            if (model.MonitoringSamples == 1) { model.StartRecording(); }
            if (model.MonitoringSamples == 4)
            {
                model.StopRecording();
                Assert.AreEqual(3, model.RecordedFrameCount); Assert.AreEqual(DashboardState.Ready, model.State);
                Assert.IsTrue(model.CanStopMonitoring); Assert.IsTrue(model.CanStartRecording);
                Assert.HasCount(1, model.RecordedSessions);
                Assert.AreEqual(1L, model.HistoryReadings[0].Sequence); Assert.AreEqual(3L, model.HistoryReadings[^1].Sequence);
                Assert.IsNull(model.HistoryReadings[1].Measurement.Value);
                Assert.AreEqual(MeasurementQuality.Unavailable, model.HistoryReadings[1].Measurement.Quality);
                StringAssert.Contains(model.RecordingDetails, "2 measured, 0 synthetic, 1 missing/invalid/stale");
                StringAssert.Contains(model.RecordingDetails, "Source duration:");
                StringAssert.Contains(model.RecordingDetails, "UTC correlation:");
                retainedDetails = model.RecordingDetails;
            }
            if (model.MonitoringSamples == 6) { stop = model.StopMonitoringAsync(); }
        };
        await PumpTrialAsync(model.StartMonitoringAsync()); if (stop is not null) { await stop; }
        Assert.AreEqual(6, source.Calls); Assert.AreEqual(3, model.RecordedFrameCount); Assert.AreEqual(3, model.HistoryReadings.Count);
        Assert.AreEqual(6, model.HistoryFrameCount); StringAssert.Contains(model.RecordingStatus, "RAM copies are not saved");
        Assert.AreEqual(retainedDetails, model.RecordingDetails, "Live must not change the retained session summary.");
        model.HistorySelectionIndex = 0;
        Assert.AreEqual(1L, model.SelectedHistoryReading!.Sequence);
        model.HistorySelectionIndex = 1;
        Assert.IsNull(model.SelectedHistoryReading!.Measurement.Value);
        Assert.AreEqual("N/A", model.HistorySampleCards.Single().ValueText);
        model.HistorySelectionIndex = 2;
        Assert.AreEqual(3L, model.SelectedHistoryReading!.Sequence);
        model.ShowRecordedSession = false; Assert.AreEqual(6, model.HistoryReadings.Count);
        model.ShowRecordedSession = true; Assert.AreEqual(3, model.HistoryReadings.Count);
        model.ClearRecording(); Assert.AreEqual(0, model.RecordedFrameCount); Assert.AreEqual(0, model.RecordingPayloadBytes);
        Assert.AreEqual("No captured RAM session.", model.RecordingDetails);
        Assert.AreEqual(6, model.HistoryReadings.Count); Assert.IsFalse(model.CanStartRecording);
        await model.StopAsync(); Assert.AreEqual(0, model.HistoryReadings.Count);
    }

    [STATestMethod(UseSTASynchronizationContext = true)]
    [DoNotParallelize]
    [DataRow(false)]
    [DataRow(true)]
    public async Task FileCaptureIsExplicitAndItsFailureNeverStopsHealthyLiveOrRam(bool rejectFile)
    {
        var source = new SuppliedProvider { Quality = MeasurementQuality.Measured };
        var store = new RecordingDashboardTests.MemoryStore { RejectAfter = rejectFile ? 1 : int.MaxValue };
        await using var model = new MainViewModel(source, new FastDelayClock(), enableMonitoring: true, extendedSessions: true,
            privatePreview: true, recordingStore: store);
        Assert.IsFalse(model.SaveRecordingToDisk); model.SaveRecordingToDisk = true;
        Task? start = null, finish = null, stop = null; var seen = 0;
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(MainViewModel.MonitoringSamples) || model.MonitoringSamples == seen) { return; }
            seen = model.MonitoringSamples;
            if (seen == 1) { start = model.StartRecordingAsync(); }
            if (seen == 4)
            {
                finish = model.StopRecordingAsync(); Assert.AreEqual(3, model.RecordedFrameCount);
                Assert.AreEqual(DashboardState.Ready, model.State); Assert.IsTrue(model.CanStopMonitoring);
            }
            if (seen == 6) { stop = model.StopMonitoringAsync(); }
        };
        await PumpTrialAsync(model.StartMonitoringAsync());
        if (start is not null) { await start; }
        if (finish is not null) { await finish; }
        if (stop is not null) { await stop; }
        Assert.AreEqual(6, source.Calls); Assert.AreEqual(3, model.RecordedFrameCount);
        Assert.AreEqual(rejectFile ? 1 : 3, store.Captured.Count);
        Assert.AreEqual(rejectFile ? RecordingFileState.Failed : RecordingFileState.SavedVerified, store.Status.State);
        if (!rejectFile) { StringAssert.Contains(model.FileRecordingSummary, "Saved and verified"); }
    }

    [STATestMethod(UseSTASynchronizationContext = true)]
    [DoNotParallelize]
    [DataRow(false)]
    [DataRow(true)]
    public async Task FileFinalizationNotifiesReadyControlsBeforeAnyPauseOrNextUserAction(bool asynchronousFinish)
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var store = new RecordingDashboardTests.MemoryStore { FinishGate = asynchronousFinish ? release.Task : null };
        var source = new SuppliedProvider { Quality = MeasurementQuality.Measured };
        await using var model = new MainViewModel(source, new FastDelayClock(), enableMonitoring: true, extendedSessions: true,
            privatePreview: true, recordingStore: store);
        model.SaveRecordingToDisk = true;
        Task? start = null, finish = null, completion = null, stop = null;
        var notifiedEnabled = model.CanUseFileLibrary; var notifiedSummary = model.FileRecordingSummary;
        bool? enabledAtCompletion = null, liveContinued = null; string? summaryAtCompletion = null; var seen = 0;
        async Task ObserveCompletionAsync()
        {
            await finish!;
            enabledAtCompletion = notifiedEnabled; summaryAtCompletion = notifiedSummary;
            liveContinued = model.CanStopMonitoring;
            stop = model.StopMonitoringAsync();
        }
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MainViewModel.CanUseFileLibrary)) { notifiedEnabled = model.CanUseFileLibrary; }
            if (args.PropertyName == nameof(MainViewModel.FileRecordingSummary)) { notifiedSummary = model.FileRecordingSummary; }
            if (args.PropertyName != nameof(MainViewModel.MonitoringSamples) || seen == model.MonitoringSamples) { return; }
            seen = model.MonitoringSamples;
            if (seen == 1) { start = model.StartRecordingAsync(); }
            if (seen == 4) { finish = model.StopRecordingAsync(); }
            if (seen == 5) { release.TrySetResult(); completion = ObserveCompletionAsync(); }
        };
        try { await PumpTrialAsync(model.StartMonitoringAsync()); }
        finally { release.TrySetResult(); }
        if (start is not null) { await start; }
        if (completion is not null) { await completion; }
        if (stop is not null) { await stop; }
        Assert.AreEqual(RecordingFileState.SavedVerified, store.Status.State);
        Assert.IsTrue(liveContinued == true, "Stopping recording must not pause healthy Live.");
        Assert.IsTrue(enabledAtCompletion == true, "Observers must re-enable the library without Pause or another UI action.");
        StringAssert.Contains(summaryAtCompletion!, "Saved and verified");
    }

    [STATestMethod(UseSTASynchronizationContext = true)]
    [DoNotParallelize]
    public async Task RejectedHistoryFrameAbortsFileRatherThanPublishingTruncatedCaptureAsComplete()
    {
        var capabilities = Enumerable.Range(0, 64).Select(i => new MetricCapability($"bounded.{i}", "%", new string('A', 128), new string('S', 128))).ToArray();
        var source = new SuppliedProvider { Quality = MeasurementQuality.Measured, Capabilities = capabilities, OversizedReasonAt = 2 };
        var store = new RecordingDashboardTests.MemoryStore();
        await using var model = new MainViewModel(source, new FastDelayClock(), enableMonitoring: true, extendedSessions: true,
            privatePreview: true, recordingStore: store);
        model.SaveRecordingToDisk = true; Task? start = null, finish = null, stop = null; var seen = 0;
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(MainViewModel.MonitoringSamples) || seen == model.MonitoringSamples) { return; }
            seen = model.MonitoringSamples;
            if (seen == 1) { start = model.StartRecordingAsync(); }
            if (seen == 4) { finish = model.StopRecordingAsync(); stop = model.StopMonitoringAsync(); }
        };
        await PumpTrialAsync(model.StartMonitoringAsync());
        if (start is not null) { await start; }
        if (finish is not null) { await finish; }
        if (stop is not null) { await stop; }
        Assert.HasCount(1, store.Captured); Assert.AreEqual(RecordingFileState.Failed, store.Status.State);
        StringAssert.Contains(model.RecordingStatus, "Frame rejected");
        Assert.IsFalse(model.FileRecordingSummary.Contains("Saved and verified", StringComparison.Ordinal));
    }

    [STATestMethod(UseSTASynchronizationContext = true)]
    [DoNotParallelize]
    public async Task RamLibrarySelectionAndDeletionPreserveOtherSessionsAndLive()
    {
        var source = new SuppliedProvider { Quality = MeasurementQuality.Measured };
        await using var model = new MainViewModel(source, new FastDelayClock(), enableMonitoring: true, extendedSessions: true, privatePreview: true);
        Task? stop = null; var seen = 0; RamRecordingSession? first = null;
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(MainViewModel.MonitoringSamples) || model.MonitoringSamples == seen) { return; }
            seen = model.MonitoringSamples;
            if (seen == 1) { model.StartRecording(); }
            if (seen == 3)
            {
                model.StopRecording(); first = model.SelectedRecordedSession;
                Assert.HasCount(1, model.RecordedSessions); Assert.AreEqual(2, model.TotalRecordedFrames);
                model.StartRecording(); Assert.IsFalse(model.CanSelectRecordedSession);
                model.SelectedRecordedSession = first; Assert.IsNull(model.SelectedRecordedSession);
            }
            if (seen == 5)
            {
                model.StopRecording(); Assert.HasCount(2, model.RecordedSessions);
                var second = model.SelectedRecordedSession;
                Assert.AreEqual(4, model.TotalRecordedFrames); Assert.AreEqual(3L, model.HistoryReadings[0].Sequence);
                model.SelectedRecordedSession = first;
                Assert.AreEqual(1L, model.HistoryReadings[0].Sequence); Assert.AreEqual(2L, model.HistoryReadings[^1].Sequence);
                model.ClearRecording(); Assert.HasCount(1, model.RecordedSessions);
                Assert.AreSame(second, model.SelectedRecordedSession); Assert.AreEqual(3L, model.HistoryReadings[0].Sequence);
                Assert.AreEqual(2, model.TotalRecordedFrames); Assert.AreEqual(DashboardState.Ready, model.State);
                Assert.IsTrue(model.CanStopMonitoring); Assert.IsTrue(model.CanStartRecording);
            }
            if (seen == 7) { stop = model.StopMonitoringAsync(); }
        };
        await PumpTrialAsync(model.StartMonitoringAsync()); if (stop is not null) { await stop; }
        Assert.AreEqual(7, source.Calls); Assert.HasCount(1, model.RecordedSessions); Assert.AreEqual(7, model.HistoryFrameCount);
        await model.StopAsync(); Assert.HasCount(0, model.RecordedSessions); Assert.AreEqual(0, model.TotalRecordingPayloadBytes);
    }

    [STATestMethod(UseSTASynchronizationContext = true)]
    [DoNotParallelize]
    public async Task RamLibraryStopsAtEightSessionsWithoutEvictionAndExplicitDeleteReopensAdmission()
    {
        var source = new SuppliedProvider { Quality = MeasurementQuality.Measured };
        await using var model = new MainViewModel(source, new FastDelayClock(), enableMonitoring: true, extendedSessions: true, privatePreview: true);
        Task? stop = null; var seen = 0;
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(MainViewModel.MonitoringSamples) || model.MonitoringSamples == seen) { return; }
            seen = model.MonitoringSamples;
            if (seen == 1) { model.StartRecording(); }
            else if (seen <= 9)
            {
                model.StopRecording();
                if (seen < 9) { model.StartRecording(); }
                else
                {
                    Assert.HasCount(8, model.RecordedSessions); Assert.AreEqual(8, model.TotalRecordedFrames);
                    Assert.IsFalse(model.CanStartRecording); Assert.ThrowsExactly<InvalidOperationException>(model.StartRecording);
                    var first = model.RecordedSessions[0];
                    model.ClearRecording(); Assert.HasCount(7, model.RecordedSessions);
                    Assert.AreSame(first, model.RecordedSessions[0]); Assert.IsTrue(model.CanStartRecording);
                    stop = model.StopMonitoringAsync();
                }
            }
        };
        await PumpTrialAsync(model.StartMonitoringAsync()); if (stop is not null) { await stop; }
        Assert.AreEqual(9, source.Calls); Assert.HasCount(7, model.RecordedSessions);
    }

    [STATestMethod(UseSTASynchronizationContext = true)]
    [DoNotParallelize]
    public async Task RamLibrarySharesFrameBudgetAcrossSessionsRatherThanMultiplyingIt()
    {
        var source = new SuppliedProvider { Quality = MeasurementQuality.Measured };
        await using var model = new MainViewModel(source, new FastDelayClock(), enableMonitoring: true, extendedSessions: true, privatePreview: true);
        Task? stop = null; var seen = 0;
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(MainViewModel.MonitoringSamples) || model.MonitoringSamples == seen) { return; }
            seen = model.MonitoringSamples;
            if (seen == 1) { model.StartRecording(); }
            if (seen == 151) { model.StopRecording(); model.StartRecording(); }
            if (seen == 301)
            {
                Assert.HasCount(2, model.RecordedSessions); Assert.AreEqual(300, model.TotalRecordedFrames);
                Assert.AreEqual(150, model.RecordedFrameCount); Assert.IsFalse(model.CanStopRecording); Assert.IsFalse(model.CanStartRecording);
                Assert.IsTrue(model.TotalRecordingPayloadBytes <= InMemoryHistoryBuffer.MaximumPayloadBytes);
                StringAssert.Contains(model.RecordingStatus, "300-frame limit");
                model.SelectedRecordedSession = model.RecordedSessions[0];
                Assert.AreEqual(1L, model.HistoryReadings[0].Sequence); Assert.AreEqual(150L, model.HistoryReadings[^1].Sequence);
                stop = model.StopMonitoringAsync();
            }
        };
        await PumpTrialAsync(model.StartMonitoringAsync()); if (stop is not null) { await stop; }
        Assert.AreEqual(301, source.Calls); Assert.AreEqual(300, model.TotalRecordedFrames);
    }

    [STATestMethod(UseSTASynchronizationContext = true)]
    [DoNotParallelize]
    [DataRow("frames")]
    [DataRow("bytes")]
    [DataRow("age")]
    [DataRow("fault")]
    public async Task RamSessionStopsAtBudgetOrSourceFailureWithoutStoppingHealthyLive(string scenario)
    {
        var caps = scenario == "bytes" ? Enumerable.Range(0, 48).Select(i =>
            new MetricCapability(new string('m', 100) + i, "%", new string('a', 128), new string('s', 128))).ToArray() :
            new[] { new MetricCapability("cpu.utilization", "%", "SuppliedOnly", "test-only") };
        var source = new SuppliedProvider
        {
            Quality = MeasurementQuality.Measured,
            Capabilities = caps,
            SourceStep = scenario == "age" ? 2000 : 20,
            FaultAfter = scenario == "fault" ? 4 : int.MaxValue
        };
        await using var model = new MainViewModel(source, new FastDelayClock(), enableMonitoring: true, extendedSessions: true, privatePreview: true);
        Task? stop = null; var seen = 0; var sawBound = false;
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(MainViewModel.MonitoringSamples) || model.MonitoringSamples == seen) { return; }
            seen = model.MonitoringSamples;
            Assert.IsTrue(model.RecordedFrameCount <= 300 && model.RecordingPayloadBytes <= 8 * 1024 * 1024);
            if (model.MonitoringSamples == 1) { model.StartRecording(); }
            else if (scenario != "fault" && !model.CanStopRecording && stop is null)
            {
                sawBound = true; Assert.AreEqual(DashboardState.Ready, model.State); Assert.IsTrue(model.CanStopMonitoring);
                stop = model.StopMonitoringAsync();
            }
        };
        await PumpTrialAsync(model.StartMonitoringAsync()); if (stop is not null) { await stop; }
        Assert.IsTrue(model.RecordedFrameCount > 0); Assert.IsFalse(model.CanStopRecording);
        if (scenario == "frames") { Assert.AreEqual(300, model.RecordedFrameCount); StringAssert.Contains(model.RecordingStatus, "300-frame limit"); }
        if (scenario == "bytes") { Assert.IsTrue(model.RecordedFrameCount < 300); StringAssert.Contains(model.RecordingStatus, "Memory budget"); }
        if (scenario == "age") { Assert.IsTrue(model.RecordedFrameCount < 300); StringAssert.Contains(model.RecordingStatus, "Five-minute limit"); }
        if (scenario == "fault") { StringAssert.Contains(model.RecordingStatus, "Live stopped"); }
        else { Assert.IsTrue(sawBound); }
        await model.StopAsync(); Assert.AreEqual(0, model.RecordedFrameCount); Assert.AreEqual(0, model.RecordingPayloadBytes);
    }

    [STATestMethod(UseSTASynchronizationContext = true)]
    [DoNotParallelize]
    public async Task RecordingOptionsFilterAndDownsampleTheSessionWithoutChangingLive()
    {
        var source = new SuppliedProvider
        {
            Quality = MeasurementQuality.Measured,
            SourceStep = 2000,
            Capabilities =
            [
                new("cpu.utilization", "%", "SuppliedOnly", "test-only"),
                new("memory.physical.used.percent", "%", "SuppliedOnly", "test-only"),
            ],
        };
        await using var model = new MainViewModel(source, new FastDelayClock(), enableMonitoring: true,
            extendedSessions: true, privatePreview: true);
        model.RecordingDurationMinutes = 1;
        model.RecordingIntervalSeconds = 5;
        model.RecordingRamQuotaMiB = 2;
        model.RecordRam = model.RecordGpu = model.RecordDisk = model.RecordPower = false;
        var lastSample = 0;
        Task? stop = null;
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(MainViewModel.MonitoringSamples) || model.MonitoringSamples == lastSample) { return; }
            lastSample = model.MonitoringSamples;
            if (lastSample == 1)
            {
                model.RecordCpu = false;
                Assert.IsFalse(model.CanStartRecording);
                model.RecordCpu = true;
                model.StartRecording();
                model.RecordingDurationMinutes = 3;
                Assert.AreEqual(1, model.RecordingDurationMinutes);
                Assert.IsFalse(model.CanChangeRecordingSettings);
            }
            else if (!model.CanStopRecording && stop is null)
            {
                Assert.IsTrue(model.CanStopMonitoring);
                Assert.AreEqual(42d, model.Cards.Single(card => card.Capability.MetricId == "memory.physical.used.percent").NumericValue);
                stop = model.StopMonitoringAsync();
            }
        };

        await PumpTrialAsync(model.StartMonitoringAsync());
        Assert.IsNotNull(stop);
        await stop;
        StringAssert.Contains(model.RecordingStatus, "Selected recording duration");
        var session = model.RecentRecordedSessions.Single();
        Assert.IsGreaterThan(session.FrameCount, source.Calls);
        Assert.IsGreaterThan(1, session.FrameCount);
        Assert.IsFalse(session.Gap, "Intentional downsampling is not source loss.");
        Assert.IsTrue(session.Frames.All(frame => frame.Observations[1].Measurement is
        { Value: null, Quality: MeasurementQuality.Unavailable, Reason: "RecordingMetricExcluded" }));
        Assert.IsTrue(session.Frames.Zip(session.Frames.Skip(1)).All(pair => pair.Second.CaptureCompleted - pair.First.CaptureCompleted >= 5000));
    }

    [STATestMethod(UseSTASynchronizationContext = true)]
    [DoNotParallelize]
    [DataRow(true)]
    [DataRow(false)]
    public async Task RamSessionStartAndStopFenceAnAlreadyInFlightRead(bool startDuringRead)
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var source = new SuppliedProvider { Quality = MeasurementQuality.Measured };
        source.BeforeRead = async token => { if (source.Calls == 2) { entered.TrySetResult(); await release.Task.WaitAsync(token); } };
        await using var model = new MainViewModel(source, new FastDelayClock(), enableMonitoring: true, extendedSessions: true, privatePreview: true);
        Task? stop = null; var seen = 0;
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(MainViewModel.MonitoringSamples) || model.MonitoringSamples == seen) { return; }
            seen = model.MonitoringSamples;
            if (model.MonitoringSamples == 1 && !startDuringRead) { model.StartRecording(); }
            if (model.MonitoringSamples == 3) { if (model.CanStopRecording) { model.StopRecording(); } stop = model.StopMonitoringAsync(); }
        };
        var run = model.StartMonitoringAsync();
        try
        {
            await PumpTrialAsync(entered.Task);
            if (startDuringRead) { model.StartRecording(); } else { model.StopRecording(); }
            release.TrySetResult(); await PumpTrialAsync(run); if (stop is not null) { await stop; }
            Assert.AreEqual(startDuringRead ? 1 : 0, model.RecordedFrameCount);
            if (startDuringRead) { Assert.AreEqual(2L, model.HistoryReadings[0].Sequence); }
        }
        finally { release.TrySetResult(); await model.StopMonitoringAsync(); }
    }

    [STATestMethod]
    [DoNotParallelize]
    public void DarkThemeCanRestoreSystemContrastWithoutTouchingWindowsSettings()
    {
        var model = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System));
        var window = new MainWindow(model);
        var closed = false; var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) => frame.Continue = false;
        window.Closed += (_, _) => { closed = true; frame.Continue = false; };
        try
        {
            window.ApplyContrastTheme(false); var dark = window.Resources["Nexalyt.SurfaceBrush"];
            window.ApplyTemplate();
            var selector = (ComboBox)window.FindName("HistoryMetricSelector");
            var label = ((WrapPanel)selector.Parent).Children.OfType<Label>().Single();
            label.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
            Assert.AreSame(window.Resources["Nexalyt.TextBrush"], label.Foreground, "Metric label must remain readable on the Dark surface.");
            Assert.AreEqual(Visibility.Collapsed, ((TextBlock)window.FindName("CollectorLifecycleText")).Visibility);
            selector.ApplyTemplate();
            Assert.AreSame(window.Resources["Nexalyt.TextBrush"], selector.Foreground);
            Assert.AreSame(window.Resources["Nexalyt.ControlBrush"], selector.Background);
            Assert.IsNotNull(selector.Template.FindName("PART_Popup", selector));
            Assert.IsFalse(selector.IsEditable);
            Assert.AreEqual("Value", selector.DisplayMemberPath);
            Assert.AreEqual("Key", selector.SelectedValuePath);
            window.ApplyContrastTheme(true); Assert.AreSame(SystemColors.WindowBrush, window.Resources["Nexalyt.SurfaceBrush"]);
            Assert.AreSame(SystemColors.WindowTextBrush, window.Resources["Nexalyt.TextBrush"]);
            selector.Dispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
            Assert.AreSame(SystemColors.WindowTextBrush, selector.Foreground);
            Assert.AreSame(SystemColors.ControlBrush, selector.Background);
            window.ApplyContrastTheme(false); Assert.AreSame(dark, window.Resources["Nexalyt.SurfaceBrush"]);
            Assert.IsFalse(model.CanStartRecording); Assert.IsFalse(model.CanStartMonitoring);
        }
        finally
        {
            window.Close();
            if (!closed) { timer.Start(); Dispatcher.PushFrame(frame); }
            timer.Stop(); Assert.IsTrue(closed);
            var disposed = model.DisposeAsync().AsTask();
            Assert.IsTrue(disposed.IsCompleted, "An inactive window has no read to drain.");
            disposed.GetAwaiter().GetResult();
        }
    }

    private sealed class SuppliedProvider : IObservationProvider, IAsyncDisposable
    {
        private readonly Guid _session = Guid.NewGuid();
        public string Id => "supplied-monitoring/v1";
        public IReadOnlyList<MetricCapability> Capabilities { get; init; } = [new("cpu.utilization", "%", "SuppliedOnly", "test-only")];
        public MeasurementQuality Quality { get; init; } = MeasurementQuality.Synthetic;
        public int Calls { get; private set; }
        public int FaultAfter { get; init; } = int.MaxValue;
        public int OversizedReasonAt { get; init; } = int.MaxValue;
        public long SourceStep { get; init; } = 20;
        public long MissingAt { get; init; } = -1;
        public Func<CancellationToken, Task>? BeforeRead { get; set; }
        public Func<Task>? BeforeDispose { get; set; }
        public ValueTask DisposeAsync() => new(BeforeDispose?.Invoke() ?? Task.CompletedTask);
        public async ValueTask<IReadOnlyList<MetricObservation>> ReadAsync(CancellationToken cancellationToken)
        {
            var sequence = Calls++;
            if (BeforeRead is { } read) { await read(cancellationToken); }
            if (sequence >= FaultAfter) { throw new InvalidOperationException("SuppliedFaultOnly"); }
            return Array.AsReadOnly(Capabilities.Select(capability => new MetricObservation(_session, "fixture", "fixture/v1", capability,
                sequence, 10 + sequence * SourceStep, 20 + sequence * SourceStep, 1000, null, 0,
                new(capability.MetricId, sequence == MissingAt ? null : 42, "%", DateTimeOffset.UnixEpoch, Id,
                    sequence == MissingAt ? MeasurementQuality.Unavailable : Quality, sequence >= OversizedReasonAt ? new string('R', 512) : "FixtureOnly"))).ToArray());
        }
    }
}
