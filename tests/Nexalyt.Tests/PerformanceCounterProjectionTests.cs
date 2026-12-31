using System.Collections;
using System.Collections.Specialized;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Contracts;
using Nexalyt.Desktop;
using Nexalyt.Domain;

namespace Nexalyt.Tests;

[TestClass]
[DoNotParallelize]
public sealed class PerformanceCounterProjectionTests
{
    [TestMethod]
    [DataRow("pid_999")]
    [DataRow(@"C:\private")]
    [DataRow("engine-instance-256")]
    [DataRow("engine-instance--01")]
    [DataRow("disk-32")]
    public void IdentityOnlyAcceptsBoundedOpaqueCounterAliases(string alias)
    {
        Assert.Throws<ArgumentException>(() => Reading(alias.StartsWith("disk", StringComparison.Ordinal)
            ? PerformanceCounterKind.DiskReadBytesPerSecond : PerformanceCounterKind.GpuEngineInstance, alias, 0));
    }

    [TestMethod]
    [DataRow(PerformanceCounterKind.GpuDedicatedBytes)]
    [DataRow(PerformanceCounterKind.GpuSharedBytes)]
    public void AdapterMemoryUsesExactByteUnitsAndHonestUsageLabels(PerformanceCounterKind kind)
    {
        var metric = kind == PerformanceCounterKind.GpuDedicatedBytes ? "gpu.adapter.memory.dedicated.usage" : "gpu.adapter.memory.shared.usage";
        PerformanceCounterReading Make(double? value, MeasurementQuality quality = MeasurementQuality.Synthetic) =>
            new(kind, "gpu-memory-07", new(metric, value, "B", DateTimeOffset.UnixEpoch, "Windows.PDH/v1", quality,
                value is null ? "PdhCounterUnavailable" : null));
        var row = new PerformanceCounterRow(Make(1048576));
        Assert.AreEqual("1", row.ValueText); Assert.AreEqual("MiB", row.Unit);
        Assert.AreEqual(1048576, row.Observation.Measurement.Value); StringAssert.Contains(row.Name, "memory 8");
        StringAssert.Contains(row.Name, kind == PerformanceCounterKind.GpuDedicatedBytes ? "dedicated" : "shared");
        StringAssert.Contains(row.Scope, "not installed VRAM"); StringAssert.Contains(row.AccessibleName, "Dữ liệu kiểm thử");
        Assert.AreEqual("0", new PerformanceCounterRow(Make(0)).ValueText);
        Assert.AreEqual("< 0.01", new PerformanceCounterRow(Make(1)).ValueText);
        var missing = new PerformanceCounterRow(Make(null, MeasurementQuality.Unavailable));
        Assert.AreEqual("N/A", missing.ValueText); Assert.AreEqual("PdhCounterUnavailable", missing.Reason);
        Assert.Throws<ArgumentException>(() => Make(1.5)); Assert.Throws<ArgumentException>(() => Make(9_007_199_254_740_992d));
        foreach (var alias in new[] { "gpu-memory-08", "gpu-memory-0", "disk-00", "engine-instance-000" })
        { Assert.Throws<ArgumentException>(() => new PerformanceCounterReading(kind, alias, row.Observation.Measurement)); }
        Assert.Throws<ArgumentException>(() => new PerformanceCounterReading(kind, "gpu-memory-00",
            new(metric, 1, "B/s", DateTimeOffset.UnixEpoch, "Windows.PDH/v1", MeasurementQuality.Synthetic)));
    }

    [TestMethod]
    public void SnapshotCopiesOnceRejectsOverflowDuplicateAndUnsafeDiagnosticText()
    {
        var input = new[] { Reading(PerformanceCounterKind.GpuEngineInstance, "engine-instance-000", 0) };
        var snapshot = Snapshot(input);
        input[0] = Reading(PerformanceCounterKind.GpuEngineInstance, "engine-instance-001", 1);
        Assert.AreEqual("engine-instance-000", snapshot.Readings[0].Alias);
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<PerformanceCounterReading>)snapshot.Readings).Clear());
        Assert.Throws<ArgumentException>(() => Snapshot([input[0], input[0]]));
        Assert.Throws<ArgumentException>(() => Snapshot(new PerformanceCounterReading[257]));
        Assert.Throws<ArgumentException>(() => new PerformanceCounterReading(PerformanceCounterKind.GpuEngineInstance, "engine-instance-000",
            new("gpu.engine.instance.utilization", 0, "%", DateTimeOffset.UnixEpoch, "Windows.PDH/v1", MeasurementQuality.Synthetic, "private-pid")));
        var changing = new ChangingCountList(input[0]); _ = Snapshot(changing); Assert.AreEqual(1, changing.CountCalls);
        var json = JsonSerializer.Serialize(snapshot);
        Assert.IsFalse(json.Contains("pid_", StringComparison.Ordinal)); Assert.IsFalse(json.Contains("C:\\", StringComparison.Ordinal));
    }

    [TestMethod]
    public void UnitsZeroMissingAndSyntheticProvenanceRemainExplicit()
    {
        var tiny = new PerformanceCounterRow(Reading(PerformanceCounterKind.DiskReadBytesPerSecond, "disk-00", 1));
        Assert.AreEqual("< 0.01", tiny.ValueText); Assert.AreEqual("MiB/s", tiny.Unit);
        Assert.AreEqual(1, tiny.Observation.Measurement.Value);
        Assert.AreEqual("0", new PerformanceCounterRow(Reading(PerformanceCounterKind.GpuEngineInstance, "engine-instance-000", 0)).ValueText);
        var missing = new PerformanceCounterRow(new(PerformanceCounterKind.GpuEngineInstance, "engine-instance-000",
            new("gpu.engine.instance.utilization", null, "%", DateTimeOffset.UnixEpoch, "Windows.PDH/v1", MeasurementQuality.Unavailable, "PdhWarmup")));
        Assert.AreEqual("N/A", missing.ValueText); StringAssert.Contains(missing.Scope, "not total GPU");
        Assert.Throws<ArgumentException>(() => new PerformanceCounterSnapshot(Guid.NewGuid(), "fixture", 0, 1, 2, 1000,
            DateTimeOffset.UnixEpoch, MeasurementQuality.Measured, [Reading(PerformanceCounterKind.GpuEngineInstance, "engine-instance-000", 1)]));
    }

    [TestMethod]
    [DataRow("session")]
    [DataRow("provider")]
    [DataRow("sequence")]
    [DataRow("future")]
    [DataRow("old-utc")]
    [DataRow("old-value")]
    [DataRow("frequency")]
    [DataRow("replay")]
    public async Task WrongSourceOrStaleCounterDataCannotReplaceHealthyNumericLive(string fault)
    {
        var clock = new Clock(); var source = new Source(clock);
        await using var model = new MainViewModel(source, clock);
        await model.LoadAsync(default); Assert.HasCount(3, model.CounterRows);
        clock.Advance(1); source.Fault = fault; source.CounterReason = "PdhQueryOpenFailed";
        await model.LoadAsync(default); model.FlushCounterPresentation();
        Assert.AreEqual(DashboardState.Ready, model.State);
        Assert.IsNotNull(model.Cards[0].Observation!.Measurement.Value);
        Assert.HasCount(0, model.CounterRows); StringAssert.Contains(model.CounterStatus, "failed validation");
        StringAssert.Contains(model.CounterDetails, "CounterSourceRejected");
        Assert.IsFalse(model.CounterDetails.Contains("PdhQueryOpenFailed", StringComparison.Ordinal)); // Rejected metadata is not diagnostic evidence.
        clock.Advance(1); source.Fault = null; source.CounterReason = null; await model.LoadAsync(default);
        Assert.HasCount(3, model.CounterRows); // A later correlated snapshot is accepted,not the rejected/replayed one.
        StringAssert.Contains(model.CounterDetails, "Current source diagnostic"); Assert.IsFalse(model.CounterDetails.Contains("CounterSourceRejected", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task GetterFailureAndSyntheticPreviewDataStayIsolatedAndPrivateSafe()
    {
        var clock = new Clock(); var source = new Source(clock) { Fault = "getter" };
        await using (var model = new MainViewModel(source, clock))
        {
            await model.LoadAsync(default); Assert.AreEqual(DashboardState.Ready, model.State);
            StringAssert.Contains(model.CounterStatus, "could not be read"); Assert.HasCount(0, model.CounterRows);
            Assert.IsFalse(model.CounterStatus.Contains("private-path", StringComparison.Ordinal));
            await model.StopAsync(); model.FlushCounterPresentation();
            StringAssert.Contains(model.CounterDetails, "CounterSourceUnavailable");
            Assert.IsFalse(model.CounterDetails.Contains("private-path", StringComparison.Ordinal));
        }
        source = new(clock) { NumericQuality = MeasurementQuality.Measured };
        await using var preview = new MainViewModel(source, clock, privatePreview: true);
        await preview.LoadAsync(default);
        Assert.AreEqual(DashboardState.Ready, preview.State); Assert.HasCount(0, preview.CounterRows);
        StringAssert.Contains(preview.CounterStatus, "failed validation");
    }

    [TestMethod]
    public async Task ThirtyUpdatesKeepBoundedStableItemsSourceAndExpireWithoutTouchingNumericHistory()
    {
        var clock = new Clock(); var source = new Source(clock);
        await using var model = new MainViewModel(source, clock);
        var rows = model.CounterRows; var resets = 0; var statusNotifications = 0; var rowsNotifications = 0;
        model.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MainViewModel.CounterStatus)) { statusNotifications++; } if (e.PropertyName == nameof(MainViewModel.CounterRows)) { rowsNotifications++; } };
        ((INotifyCollectionChanged)rows).CollectionChanged += (_, e) => { if (e.Action == NotifyCollectionChangedAction.Reset) { resets++; } };
        for (var i = 0; i < 30; i++)
        {
            await model.LoadAsync(default); Assert.AreSame(rows, model.CounterRows); Assert.HasCount(3, rows);
            model.FlushCounterPresentation(); clock.Advance(1);
        }
        Assert.AreEqual(0, resets); Assert.AreEqual(1, statusNotifications); Assert.AreEqual(0, rowsNotifications); Assert.AreEqual(30, model.HistoryFrameCount);
        StringAssert.Contains(model.CounterStatus, "test counters");
        clock.Advance(5.001); model.ExpireReadings(); model.FlushCounterPresentation();
        Assert.HasCount(0, rows); StringAssert.Contains(model.CounterStatus, "expired"); Assert.AreEqual(30, model.HistoryFrameCount);
        StringAssert.Contains(model.CounterDetails, "CounterSourceExpired");
        await model.StopAsync(); model.FlushCounterPresentation(); Assert.HasCount(0, rows);
        StringAssert.Contains(model.CounterDetails, "Historical diagnostic only"); StringAssert.Contains(model.CounterDetails, "CounterSourceExpired");
    }

    [TestMethod]
    public async Task StopFencesLateCounterPublicationAndThrowingPresentationObserverCannotBlockCleanup()
    {
        var clock = new Clock(); var source = new Source(clock);
        await using var model = new MainViewModel(source, clock);
        await model.LoadAsync(default);
        source.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously); source.Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        clock.Advance(1);
        var read = model.LoadAsync(default); await source.Entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var stop = model.StopAsync();
        try { Assert.IsFalse(stop.IsCompleted); }
        finally { source.Gate.TrySetResult(); await read; await stop; }
        model.FlushCounterPresentation(); Assert.HasCount(0, model.CounterRows); Assert.AreEqual(DashboardState.Stopped, model.State);
        source = new(clock);
        await using var observed = new MainViewModel(source, clock);
        observed.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MainViewModel.CounterStatus)) { throw new InvalidOperationException("private-observer"); } };
        await observed.LoadAsync(default); observed.FlushCounterPresentation();
        Assert.HasCount(0, observed.CounterRows);
        await observed.StopAsync(); Assert.AreEqual(DashboardState.Stopped, observed.State);
    }

    [STATestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ActualCompiledCounterPanelShowsSuppliedQualityAndClearsOnStopWithoutShowingWindow(bool includeMemory)
    {
        // MainViewModel queues WPF Dispatcher continuations. Pump that actual
        // dispatcher with a finite bound rather than relying on MSTest's STA
        // synchronization context to drain unrelated WPF messages.
        using var context = new ProductExperienceTests.FixtureDispatcherContext();
        var clock = new Clock(); var source = new Source(clock) { IncludeMemory = includeMemory };
        var model = new MainViewModel(source, clock);
        var window = new MainWindow(model);
        var uiThread = Environment.CurrentManagedThreadId;
        try
        {
            ProductExperienceTests.PumpFixtureTask(model.LoadAsync(default)); model.FlushCounterPresentation();
            Assert.AreNotEqual(uiThread, source.LastGetterThread);
            var panel = (GroupBox)window.FindName("PerformanceCounterPanel");
            var stack = (StackPanel)panel.Content;
            var expander = (Expander)window.FindName("CounterSourceDetails"); Assert.IsFalse(expander.IsExpanded);
            var grid = (DataGrid)window.FindName("PerformanceCounterGrid");
            var surface = (FrameworkElement)window.Content;
            surface.Measure(new Size(960, 2200)); surface.Arrange(new Rect(0, 0, 960, 2200)); surface.UpdateLayout();
            Assert.HasCount(includeMemory ? 5 : 3, grid.Items); Assert.IsFalse(window.IsVisible);
            if (includeMemory)
            {
                var memory = (PerformanceCounterRow)grid.Items[3];
                Assert.AreEqual("1", memory.ValueText); Assert.AreEqual("MiB", memory.Unit);
                StringAssert.Contains(memory.Name, "dedicated usage");
                StringAssert.Contains(model.CounterScopeNotice, "installed VRAM capacity");
            }
            Assert.AreSame(stack, grid.Parent); Assert.AreEqual(Visibility.Visible, grid.Visibility);
            StringAssert.Contains(((TextBlock)stack.Children[0]).Text, "test counters");
            Assert.AreEqual("GPU engine counter 1", ((PerformanceCounterRow)grid.Items[0]).Name);
            StringAssert.Contains(((PerformanceCounterRow)grid.Items[0]).AccessibleName, "Dữ liệu kiểm thử");
            Assert.IsTrue(grid.EnableRowVirtualization && grid.EnableColumnVirtualization);
            ProductExperienceTests.PumpFixtureTask(model.StopAsync()); model.FlushCounterPresentation(); surface.UpdateLayout(); Assert.HasCount(0, grid.Items);
            Assert.AreEqual(Visibility.Collapsed, grid.Visibility);
        }
        finally
        {
            ProductExperienceTests.PumpFixtureTask(model.StopAsync()); window.DataContext = null;
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            window.Closed += (_, _) => closed.TrySetResult(); window.Close();
            ProductExperienceTests.PumpFixtureTask(closed.Task);
            ProductExperienceTests.PumpFixtureTask(model.DisposeAsync().AsTask());
        }
    }

    [TestMethod]
    [DataRow("good", "3 current source values; 0 unavailable", 3)]
    [DataRow("partial", "2 current source values; 1 unavailable", 2)]
    [DataRow("unavailable", "No current counter values", 0)]
    [DataRow("empty", "No current counter values", 0)]
    [DataRow("warmup", "Waiting for another valid counter snapshot", 0)]
    public async Task AvailabilityDoesNotTreatAnEmptyOrUnavailableSidecarAsWorkingValues(string fault, string expected, int available)
    {
        var clock = new Clock(); var source = new Source(clock) { Fault = fault, CounterQuality = MeasurementQuality.Measured };
        await using var model = new MainViewModel(source, clock);
        await model.LoadAsync(default); model.FlushCounterPresentation();
        Assert.AreEqual(DashboardState.Ready, model.State); StringAssert.Contains(model.CounterStatus, expected);
        Assert.AreEqual(available, model.CounterRows.Count(row => row.Observation.Measurement.Value is not null));
        Assert.IsFalse(model.CounterStatus.Contains("received", StringComparison.Ordinal));
        if (fault == "unavailable") { Assert.IsTrue(model.CounterRows.All(row => row.ValueText == "N/A")); }
        if (fault == "good") { Assert.AreEqual("0", model.CounterRows[0].ValueText); }
    }

    [TestMethod]
    [DataRow("empty", "PdhInfoSizeInvalid", "PdhInfoSizeInvalid")]
    [DataRow("unavailable", "AccessDenied", "AccessDenied")]
    [DataRow("partial", "PdhPartialUnavailable", "PdhPartialUnavailable")]
    [DataRow("empty", null, "NotProvided")]
    public async Task CounterDiagnosticSurvivesStopWithoutRetainingLiveValues(string fault, string? reason, string expected)
    {
        var clock = new Clock(); var source = new Source(clock) { Fault = fault, CounterReason = reason };
        await using var model = new MainViewModel(source, clock);
        await model.LoadAsync(default); model.FlushCounterPresentation();
        StringAssert.Contains(model.CounterDetails, "Current source diagnostic"); StringAssert.Contains(model.CounterDetails, expected);
        StringAssert.Contains(model.CounterDetails, fault == "empty" ? "entries 0" : "entries 3");
        if (fault == "unavailable") { StringAssert.Contains(model.CounterDetails, "first unavailable/invalid reading reason PdhCounterUnavailable"); }
        await model.StopAsync(); model.FlushCounterPresentation();
        var terminal = model.CounterDetails;
        Assert.HasCount(0, model.CounterRows); StringAssert.Contains(model.CounterStatus, "stopped");
        StringAssert.Contains(terminal, "Historical diagnostic only; no current counter values or saved session");
        StringAssert.Contains(terminal, expected); Assert.IsTrue(terminal.Length < 1024);
        Assert.IsFalse(terminal.Contains("engine-instance-", StringComparison.Ordinal)); Assert.IsFalse(terminal.Contains("disk-00", StringComparison.Ordinal));
        Assert.IsFalse(terminal.Contains("1048576", StringComparison.Ordinal)); // Raw supplied source value is not retained in text.
        await model.StopAsync(); model.FlushCounterPresentation(); Assert.AreEqual(terminal, model.CounterDetails);
    }

    [TestMethod]
    public async Task RenewedSessionDropsTerminalDiagnosticBeforeItsFirstReadCompletes()
    {
        await Task.Run(() =>
        {
            using var context = new DashboardTests.FixtureUiContext();
            context.Run(async () =>
            {
                var clock = new Clock(); var first = new Source(clock) { Fault = "empty", CounterReason = "PdhInfoSizeInvalid" };
                var next = new Source(clock) { Gate = new(TaskCreationOptions.RunContinuationsAsynchronously), Entered = new(TaskCreationOptions.RunContinuationsAsynchronously) };
                await using var model = new MainViewModel(first, clock, enableMonitoring: true, extendedSessions: true, newSession: () => next);
                Task? stop = null;
                model.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName == nameof(MainViewModel.MonitoringSamples) && model.State == DashboardState.Ready && model.MonitoringSamples == 1)
                    { stop = model.StopMonitoringAsync(); }
                };
                await model.StartMonitoringAsync(); Assert.IsNotNull(stop); await stop;
                StringAssert.Contains(model.CounterDetails, "PdhInfoSizeInvalid"); stop = null;
                clock.Advance(1); var restart = model.StartMonitoringAsync();
                await next.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
                Assert.IsFalse(model.CounterDetails.Contains("PdhInfoSizeInvalid", StringComparison.Ordinal));
                next.Gate.SetResult(); await restart; Assert.IsNotNull(stop); await stop;
                Assert.IsFalse(model.CounterDetails.Contains("PdhInfoSizeInvalid", StringComparison.Ordinal));
            });
        });
    }

    [STATestMethod]
    [DataRow(560, 360, true)]
    [DataRow(960, 760, true)]
    [DataRow(560, 360, false)]
    public void StopControlsStayInsideViewportWhenContentScrollsWithoutShowingWindow(int width, int height, bool preview)
    {
        var clock = new Clock(); var source = new Source(clock);
        var model = new MainViewModel(source, clock, privatePreview: preview);
        var window = new MainWindow(model);
        var closed = false; var frame = new System.Windows.Threading.DispatcherFrame();
        var timeout = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        timeout.Tick += (_, _) => frame.Continue = false;
        window.Closed += (_, _) => { closed = true; frame.Continue = false; };
        try
        {
            var shell = (DockPanel)window.Content;
            var hardware = (TabItem)window.FindName("HardwareTab"); hardware.IsSelected = true;
            shell.Measure(new Size(width, height)); shell.Arrange(new Rect(0, 0, width, height)); shell.UpdateLayout();
            var scroll = ((HardwareMonitorView)hardware.Content).TableScroll;
            var stop = (Button)window.FindName(preview ? "PauseLiveButton" : "StopMonitoringButton");
            var other = (Button)window.FindName(preview ? "StopMonitoringButton" : "PauseLiveButton");
            Assert.AreEqual(Visibility.Visible, stop.Visibility); Assert.AreEqual(Visibility.Collapsed, other.Visibility);
            Assert.IsTrue(stop.ActualHeight > 0 && stop.ActualWidth > 0);
            var before = stop.TransformToAncestor(shell).TransformBounds(new Rect(stop.RenderSize));
            scroll.ScrollToEnd(); shell.UpdateLayout();
            var after = stop.TransformToAncestor(shell).TransformBounds(new Rect(stop.RenderSize));
            if (scroll.ScrollableHeight > 0) { Assert.IsTrue(scroll.VerticalOffset > 0); }
            Assert.AreEqual(before, after); Assert.IsTrue(after.Top >= 0 && after.Bottom <= shell.ActualHeight);
            Assert.IsTrue(after.Left >= 0 && after.Right <= shell.ActualWidth);
            var lifecycle = (TextBlock)window.FindName("CollectorLifecycleText");
            Assert.IsNull(model.OverviewWorkerNotice);
            Assert.AreEqual(Visibility.Collapsed, lifecycle.Visibility);
            Assert.AreSame(shell, lifecycle.Parent);
            foreach (var name in new[] { "StartRecordingButton", "StopRecordingButton" })
            {
                var button = (Button)window.FindName(name);
                var bounds = button.TransformToAncestor(shell).TransformBounds(new Rect(button.RenderSize));
                Assert.IsTrue(bounds.Width > 0 && bounds.Height > 0 && bounds.Top >= 0 && bounds.Bottom <= shell.ActualHeight);
                Assert.IsTrue(bounds.Left >= 0 && bounds.Right <= shell.ActualWidth);
            }
            var history = (TabItem)window.FindName("HistoryTab");
            history.IsSelected = true; shell.UpdateLayout();
            var clear = (Button)window.FindName("ClearRecordingButton");
            Assert.IsTrue(clear.IsDescendantOf((ScrollViewer)window.FindName("HistoryScroll")));
            Assert.IsFalse(window.IsVisible);
        }
        finally
        {
            window.DataContext = null; window.Close();
            if (!closed) { timeout.Start(); System.Windows.Threading.Dispatcher.PushFrame(frame); }
            timeout.Stop(); Assert.IsTrue(closed, "Nonshown window must complete its queued close.");
        }
    }
    [TestMethod]
    public async Task OverviewKeepsRelativePerformanceAbove100SeparateFromClockAndExpiresBoth()
    {
        var clock = new Clock();
        var source = new Source(clock) { IncludeCpuClock = true };
        await using var model = new MainViewModel(source, clock);
        Assert.IsNull(model.OverviewCpuRelativePerformance);
        await model.LoadAsync(default);
        model.FlushCounterPresentation();

        Assert.AreEqual("2.5 GHz", model.OverviewCpuClock);
        Assert.AreEqual("Xung báo qua PDH", model.OverviewCpuClockKind);
        StringAssert.Contains(model.OverviewCpuRelativePerformance, "157");
        StringAssert.Contains(model.OverviewCpuRelativePerformance, "% danh định");
        StringAssert.Contains(model.OverviewCpuClockHint, "không phải xung hiệu dụng");

        model.PresentIntelCpu(new(0, 50, null, [], [new(0, 0, null), new(0, 1, null)], 10, 1000));
        Assert.AreEqual("2.5 GHz", model.OverviewCpuClock);
        model.PresentIntelCpu(new(1, 50, 15, [], [new(0, 0, 1800), new(0, 1, 0)], 20, 1000));
        Assert.AreEqual("0.9 GHz", model.OverviewCpuClock);
        Assert.AreEqual("Hiệu dụng TB", model.OverviewCpuClockKind);
        model.PresentIntelCpu(new(2, 51, 16, [], [new(0, 0, 2000), new(0, 1, 1200)], 30, 1000));
        Assert.AreEqual("1.6 GHz", model.OverviewCpuClock);

        clock.Advance(10);
        model.ExpireCounterReadings();
        model.FlushCounterPresentation();
        Assert.AreEqual("N/A", model.OverviewCpuClock);
        Assert.IsNull(model.OverviewCpuRelativePerformance);
    }

    private static PerformanceCounterReading Reading(PerformanceCounterKind kind, string alias, double value) =>
        new(kind, alias, new(kind == PerformanceCounterKind.GpuEngineInstance ? "gpu.engine.instance.utilization" :
            kind == PerformanceCounterKind.DiskReadBytesPerSecond ? "storage.physical.read.rate" : "storage.physical.write.rate",
            value, kind == PerformanceCounterKind.GpuEngineInstance ? "%" : "B/s", DateTimeOffset.UnixEpoch,
            "Windows.PDH/v1", MeasurementQuality.Synthetic));
    private static PerformanceCounterSnapshot Snapshot(IReadOnlyList<PerformanceCounterReading> readings) =>
        new(Guid.NewGuid(), "fixture/counters", 0, 10, 20, 1000, DateTimeOffset.UnixEpoch, MeasurementQuality.Synthetic, readings);

    private sealed class ChangingCountList(PerformanceCounterReading value) : IReadOnlyList<PerformanceCounterReading>
    {
        public int CountCalls { get; private set; }
        public int Count => ++CountCalls == 1 ? 1 : int.MaxValue;
        public PerformanceCounterReading this[int index] => value;
        public IEnumerator<PerformanceCounterReading> GetEnumerator() => ((IEnumerable<PerformanceCounterReading>)new[] { value }).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
    private sealed class Clock : TimeProvider
    {
        private long _tick = 10000;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => _tick;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddMilliseconds(_tick);
        public void Advance(double seconds) => _tick += (long)(seconds * 1000);
    }
    private sealed class Source(Clock clock) : IObservationProvider, IPerformanceCounterSnapshotProvider
    {
        private long _sequence; private PerformanceCounterSnapshot? _snapshot;
        private readonly Guid _session = Guid.NewGuid();
        public string Id => "fixture/counter-ui";
        public IReadOnlyList<MetricCapability> Capabilities { get; } = [new("fixture.value", "%", "Supplied", "fixture")];
        public string? Fault;
        public string? CounterReason;
        public bool IncludeMemory;
        public bool IncludeCpuClock;
        public MeasurementQuality NumericQuality = MeasurementQuality.Synthetic;
        public MeasurementQuality CounterQuality = MeasurementQuality.Synthetic;
        public TaskCompletionSource? Gate, Entered;
        public int LastGetterThread;
        public PerformanceCounterSnapshot? PerformanceCounters
        {
            get
            {
                LastGetterThread = Environment.CurrentManagedThreadId;
                return Fault == "getter" ? throw new IOException("private-path") : _snapshot;
            }
        }
        public async ValueTask<IReadOnlyList<MetricObservation>> ReadAsync(CancellationToken token)
        {
            var sequence = _sequence++; var now = clock.GetTimestamp(); var utc = clock.GetUtcNow();
            if (Gate is not null) { Entered!.TrySetResult(); await Gate.Task; } // Deliberately ignores cancellation for late-result fencing.
            var readingUtc = Fault == "old-value" ? utc.AddSeconds(-10) : utc;
            var raw = new[] {
                new PerformanceCounterReading(PerformanceCounterKind.GpuEngineInstance, "engine-instance-000", new("gpu.engine.instance.utilization", 0, "%", readingUtc, "Windows.PDH/v1", CounterQuality)),
                new PerformanceCounterReading(PerformanceCounterKind.DiskReadBytesPerSecond, "disk-00", new("storage.physical.read.rate", 1, "B/s", readingUtc, "Windows.PDH/v1", CounterQuality)),
                new PerformanceCounterReading(PerformanceCounterKind.DiskWriteBytesPerSecond, "disk-00", new("storage.physical.write.rate", 1048576, "B/s", readingUtc, "Windows.PDH/v1", CounterQuality)) };
            if (IncludeMemory)
            {
                raw = [.. raw,
                    new(PerformanceCounterKind.GpuDedicatedBytes, "gpu-memory-00", new("gpu.adapter.memory.dedicated.usage", 1048576, "B", readingUtc, "Windows.PDH/v1", CounterQuality)),
                    new(PerformanceCounterKind.GpuSharedBytes, "gpu-memory-00", new("gpu.adapter.memory.shared.usage", 0, "B", readingUtc, "Windows.PDH/v1", CounterQuality))];
            }
            if (IncludeCpuClock)
            {
                raw = [.. raw,
                    new(PerformanceCounterKind.WindowsPdhReportedFrequency, "cpu-pdh-maximum",
                        new("cpu.windows.pdh.frequency.maximum", 2500, "MHz", readingUtc, "Windows.PDH/v1", CounterQuality)),
                    new(PerformanceCounterKind.WindowsPdhProcessorPerformance, "cpu-pdh-maximum",
                        new("cpu.windows.pdh.performance.maximum", 157.69, "% nominal", readingUtc, "Windows.PDH/v1", CounterQuality))];
            }
            if (Fault == "old-utc")
            {
                utc = utc.AddSeconds(-10); raw = raw.Select(item => new PerformanceCounterReading(item.Kind, item.Alias,
                new(item.Measurement.MetricId, item.Measurement.Value, item.Measurement.Unit, utc, "Windows.PDH/v1", CounterQuality))).ToArray();
            }
            var quality = CounterQuality;
            string? reason = null;
            if (Fault is "unavailable" or "warmup" or "empty")
            {
                quality = MeasurementQuality.Unavailable;
                reason = Fault == "warmup" ? "PdhWarmup" : null;
                raw = Fault == "empty" ? [] : raw.Select(item => new PerformanceCounterReading(item.Kind, item.Alias,
                    new(item.Measurement.MetricId, null, item.Measurement.Unit, item.Measurement.TimestampUtc,
                        "Windows.PDH/v1", MeasurementQuality.Unavailable, reason ?? "PdhCounterUnavailable"))).ToArray();
            }
            else if (Fault == "partial")
            {
                var first = raw[0];
                raw[0] = new(first.Kind, first.Alias, new(first.Measurement.MetricId, null, first.Measurement.Unit,
                    first.Measurement.TimestampUtc, "Windows.PDH/v1", MeasurementQuality.Unavailable, "PdhCounterUnavailable"));
                reason = "PdhPartialUnavailable";
            }
            reason = CounterReason ?? reason;
            _snapshot = new(Fault == "session" ? Guid.NewGuid() : _session, Fault == "provider" ? "other" : Id,
                Fault is "sequence" or "replay" ? 0 : sequence, now - 2, Fault == "future" ? now + 1 : now - 1,
                Fault == "frequency" ? 2000 : 1000, utc, quality, raw, reason);
            IReadOnlyList<MetricObservation> observations = [new(_session, "fixture", "v1", Capabilities[0], sequence, now - 2, now - 1, 1000,
                null, 0, new("fixture.value", 25, "%", clock.GetUtcNow(), Id, NumericQuality))];
            return observations;
        }
    }
}
