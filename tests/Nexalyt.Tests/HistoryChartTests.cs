using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Contracts;
using Nexalyt.Desktop;
using Nexalyt.Domain;

namespace Nexalyt.Tests;

[TestClass]
public sealed class HistoryChartTests
{
    private static readonly Guid Session = Guid.Parse("2050dd3c-ac5b-4d0e-8cc1-dc34e6815475");
    private static MetricObservation Sample(long sequence, double? value, string unit = "%", MeasurementQuality? quality = null,
        long? ticks = null, long discarded = 0) => new(Session, "fixture", "fixture/v1",
        new("fixture.metric", unit, "SuppliedOnly", "test-only"), sequence, ticks ?? sequence * 1000, ticks ?? sequence * 1000,
        1000, null, discarded, new("fixture.metric", value, unit, DateTimeOffset.UnixEpoch.AddSeconds(sequence), "chart-fixture/v1",
            quality ?? (value is null ? MeasurementQuality.Unavailable : MeasurementQuality.Synthetic), value is null ? "SuppliedGap" : null));

    private static (MetricHistoryChart Chart, DrawingGroup Drawing, RenderTargetBitmap Bitmap) Draw(IReadOnlyList<MetricObservation> samples, string unit = "%", double width = 480)
    {
        var chart = new MetricHistoryChart
        {
            Width = width,
            Height = 210,
            Readings = samples,
            Unit = unit,
            Background = Brushes.Black,
            Foreground = Brushes.White,
            BorderBrush = Brushes.Gray,
            LineBrush = Brushes.Cyan
        };
        chart.Measure(new Size(width, 210)); chart.Arrange(new Rect(0, 0, width, 210)); chart.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)width, 210, 96, 96, PixelFormats.Pbgra32); bitmap.Render(chart);
        return (chart, VisualTreeHelper.GetDrawing(chart), bitmap);
    }
    private static GeometryDrawing[] Curves(DrawingGroup drawing) => drawing.Children.OfType<GeometryDrawing>()
        .Where(item => ReferenceEquals(item.Pen?.Brush, Brushes.Cyan)).ToArray();
    private static GeometryDrawing[] Dots(DrawingGroup drawing) => drawing.Children.OfType<GeometryDrawing>()
        .Where(item => item.Geometry is EllipseGeometry && ReferenceEquals(item.Brush, Brushes.Cyan)).ToArray();

    private static IEnumerable<Drawing> Flatten(Drawing drawing) => drawing is DrawingGroup group
        ? group.Children.SelectMany(Flatten) : [drawing];

    [STATestMethod]
    public void ActualDrawingKeepsZeroAndBreaksMissingInvalidDiscardedAndSkippedSamples()
    {
        var samples = new[] { Sample(0, 0), Sample(1, 10), Sample(2, null), Sample(3, 30), Sample(4, 40),
            Sample(6, 60), Sample(7, 70, discarded: 1), Sample(8, null, quality: MeasurementQuality.Invalid) };
        var (_, drawing, bitmap) = Draw(samples);
        Assert.HasCount(6, Dots(drawing));
        bool CyanNear(double x, double y)
        {
            var pixels = new byte[480 * 210 * 4]; bitmap.CopyPixels(pixels, 480 * 4, 0);
            for (var dy = -2; dy <= 2; dy++)
            {
                for (var dx = -2; dx <= 2; dx++)
                {
                    var offset = (((int)Math.Round(y) + dy) * 480 + (int)Math.Round(x) + dx) * 4;
                    if (pixels[offset] > 180 && pixels[offset + 1] > 180 && pixels[offset + 2] < 60) { return true; }
                }
            }
            return false;
        }
        Assert.IsTrue(CyanNear(94.75, 165.9), "A line must actually be drawn between contiguous samples0 and1.");
        Assert.IsFalse(CyanNear(169, 141.6), "N/A sample2 must leave a gap.");
        Assert.IsFalse(CyanNear(317.5, 93), "Missing sequence5 must leave a gap.");
        Assert.IsFalse(CyanNear(391.75, 68.7), "A source discard must leave a gap.");
        Assert.AreEqual(174, Dots(drawing)[0].Geometry.Bounds.Bottom - 1.8, 0.1);
        Assert.IsTrue(Dots(drawing).All(item => new Rect(0, 0, 480, 210).Contains(item.Geometry.Bounds)));
    }

    [STATestMethod]
    [DataRow("empty")]
    [DataRow("missing")]
    [DataRow("status")]
    [DataRow("oversized")]
    [DataRow("replay")]
    [DataRow("clock")]
    [DataRow("metric")]
    public void UnavailableOrInvalidSeriesNeverDrawsZeroOrMisleadingContinuousValues(string scenario)
    {
        var unit = scenario == "status" ? "bool" : "%";
        IReadOnlyList<MetricObservation> values = scenario switch
        {
            "empty" => [],
            "missing" => [Sample(0, null)],
            "status" => [Sample(0, 1, "bool")],
            "oversized" => Enumerable.Range(0, 301).Select(i => Sample(i, 10)).ToArray(),
            "replay" => [Sample(1, 10), Sample(1, 20)],
            "clock" => [Sample(0, 10, ticks: 20), Sample(1, 20, ticks: 10)],
            _ => [Sample(0, 10), Sample(1, 20, "GiB")],
        };
        var (_, drawing, _) = Draw(values, unit); Assert.HasCount(0, Curves(drawing)); Assert.HasCount(0, Dots(drawing));
        Assert.IsTrue(Flatten(drawing).OfType<GlyphRunDrawing>().Any(), "An explicit message is rendered,not a zero series.");
    }

    [STATestMethod]
    public void CaptureTimeControlsSpacingAndExtremeFiniteRangesStayDrawable()
    {
        var (_, timing, _) = Draw([Sample(0, 10, ticks: 0), Sample(1, 20, ticks: 1000), Sample(2, 30, ticks: 10000)]);
        var dots = Dots(timing).Select(item => ((EllipseGeometry)item.Geometry).Center).ToArray();
        Assert.AreEqual(.1, (dots[1].X - dots[0].X) / (dots[2].X - dots[0].X), .0001);
        var (_, extreme, _) = Draw([Sample(0, -double.MaxValue, "u"), Sample(1, 0, "u"), Sample(2, double.MaxValue, "u")], "u");
        Assert.HasCount(3, Dots(extreme));
        Assert.IsTrue(Dots(extreme).All(item => double.IsFinite(item.Geometry.Bounds.Top) && double.IsFinite(item.Geometry.Bounds.Left)));
    }

    [STATestMethod]
    public void CollectionSubscriptionsDetachWhenTheChartLeavesTheView()
    {
        var values = new ObservableCollection<MetricObservation> { Sample(0, 1) };
        var (chart, _, _) = Draw(values);
        chart.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        var listening = typeof(MetricHistoryChart).GetField("_listening", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        Assert.AreSame(values, listening.GetValue(chart));
        chart.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent)); Assert.IsNull(listening.GetValue(chart));
        values.Add(Sample(1, 2)); // Unloaded view is detached; no provider or background operation exists.
        chart.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent)); Assert.AreSame(values, listening.GetValue(chart));
        chart.Readings = Array.Empty<MetricObservation>(); Assert.IsNull(listening.GetValue(chart));
    }

    // Always validates the compiled controls. Optional manual branch is ONLY this test assembly,
    // explicitly Synthetic and labeled NOT HARDWARE;never a production data mode/CLI/profile.
    [STATestMethod]
    [DoNotParallelize]
    public void CompiledChartAndRamSessionStayIndependentOfTheSuppliedLiveSource()
    {
        var priorContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var manual = Environment.GetEnvironmentVariable("NEXALYT_SHOW_CHART_FIXTURE") == "1";
        var source = new ChartSource();
        var model = new MainViewModel(source, manual ? TimeProvider.System : new QuickClock(), enableMonitoring: true, extendedSessions: true);
        var window = new MainWindow(model) { Title = "Nexalyt — SUPPLIED DATA UI CHECK (NOT HARDWARE)" };
        var frame = new DispatcherFrame(); var closed = false; var timedOut = false; var seen = 0;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(manual ? 75 : 10) };
        timer.Tick += (_, _) => { timedOut = true; window.Close(); };
        window.Closed += (_, _) => { closed = true; frame.Continue = false; };
        model.PropertyChanged += (_, args) =>
        {
            if (manual || args.PropertyName != nameof(MainViewModel.MonitoringSamples) || seen == model.MonitoringSamples) { return; }
            seen = model.MonitoringSamples;
            if (seen == 2) { ((Button)window.FindName("StartRecordingButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
            if (seen == 5)
            {
                ((Button)window.FindName("StopRecordingButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.AreEqual(3, model.RecordedFrameCount); Assert.AreEqual(DashboardState.Ready, model.State);
                var details = (TextBlock)window.FindName("RecordingDetailsText");
                System.Windows.Data.BindingOperations.GetBindingExpression(details, TextBlock.TextProperty)!.UpdateTarget();
                Assert.AreEqual(model.RecordingDetails, details.Text);
                StringAssert.Contains(details.Text, "RAM only; not saved.");
            }
            if (seen == 8)
            {
                var chart = (MetricHistoryChart)window.FindName("HistoryChart");
                Assert.AreSame(model.HistoryReadings, chart.Readings); Assert.HasCount(3, chart.Readings!);
                var calls = source.Calls;
                chart.Measure(new Size(480, 210)); chart.Arrange(new Rect(0, 0, 480, 210)); chart.UpdateLayout();
                var image = new RenderTargetBitmap(480, 210, 96, 96, PixelFormats.Pbgra32); image.Render(chart);
                Assert.AreEqual(calls, source.Calls, "Rendering must never poll a provider.");
                model.ShowRecordedSession = false; Assert.HasCount(8, model.HistoryReadings);
                var selector = (ComboBox)window.FindName("HistoryMetricSelector");
                selector.SelectedValue = "memory.physical.used";
                System.Windows.Data.BindingOperations.GetBindingExpression(selector, System.Windows.Controls.Primitives.Selector.SelectedValueProperty)!.UpdateSource();
                Assert.AreEqual("memory.physical.used", model.SelectedHistoryMetric);
                Assert.IsTrue(model.HistoryReadings.All(item => item.Capability.MetricId == "memory.physical.used"));
                ((Button)window.FindName("ClearRecordingButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.AreEqual(0, model.RecordedFrameCount); Assert.HasCount(8, model.HistoryReadings);
                Assert.AreEqual(DashboardState.Ready, model.State); // Explicit RAM clear must not stop Live.
                window.Close();
            }
        };
        Task? run = null;
        try
        {
            window.ApplyTemplate();
            Assert.IsNotNull(window.FindName("HistoryChart"));
            Assert.AreEqual("CPU utilization", model.HistoryMetricChoices[0].Value);
            Assert.IsFalse(model.CanStartRecording);
            if (manual) { window.Show(); }
            timer.Start(); run = model.StartMonitoringAsync(); Dispatcher.PushFrame(frame);
            Assert.IsTrue(closed); Assert.IsFalse(timedOut, "UI fixture exceeded its controlled deadline.");
            Assert.IsTrue(run.IsCompleted); run.GetAwaiter().GetResult();
            if (!manual) { Assert.AreEqual(8, source.Calls); }
        }
        finally
        {
            timer.Stop();
            if (!closed) { window.Close(); }
            var disposal = model.DisposeAsync().AsTask(); Assert.IsTrue(disposal.IsCompleted); disposal.GetAwaiter().GetResult();
            SynchronizationContext.SetSynchronizationContext(priorContext);
        }
    }

    [STATestMethod]
    [DoNotParallelize]
    public void SupplementaryFileContextBindsToTheExistingWindowWithoutHardwareOrFilesystem()
    {
        var prior = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var store = new RecordingDashboardTests.MemoryStore { IncludeSources = true };
        var model = new MainViewModel(new Nexalyt.Modules.Telemetry.InactiveMeasurementProvider(TimeProvider.System), recordingStore: store);
        var window = new MainWindow(model) { Title = "Nexalyt — SUPPLIED FILE CONTEXT (NOT HARDWARE)", WindowState = WindowState.Normal };
        try
        {
            model.RefreshSavedFilesAsync().GetAwaiter().GetResult(); model.SelectedFile = model.SavedFiles[0];
            model.OpenSelectedFileAsync().GetAwaiter().GetResult();
            ((TabItem)window.FindName("HistoryTab")).IsSelected = true;
            model.SelectedHistoryMetric = "counter/0/engine-instance-000";
            window.ApplyTemplate(); window.Measure(new Size(1100, 900)); window.Arrange(new Rect(0, 0, 1100, 900)); window.UpdateLayout();
            var table = (DataGrid)window.FindName("HistoryCounterGrid");
            DependencyObject? node = table;
            while (node is not null && node is not Expander) { node = LogicalTreeHelper.GetParent(node); }
            Assert.IsNotNull(node); ((Expander)node).IsExpanded = true;
            window.UpdateLayout(); Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
            Assert.HasCount(3, table.Items); Assert.IsTrue(table.IsReadOnly);
            Assert.AreSame(model.HistoryReadings, ((MetricHistoryChart)window.FindName("HistoryChart")).Readings);
            Assert.HasCount(8, model.HistoryStorageCards); Assert.AreEqual(0, store.Captured.Count);
        }
        finally
        {
            window.Close();
            model.DisposeAsync().AsTask().GetAwaiter().GetResult();
            SynchronizationContext.SetSynchronizationContext(prior);
        }
    }

    private sealed class ChartSource : IObservationProvider
    {
        private readonly Guid _session = Guid.NewGuid();
        public string Id => "chart-fixture/v1";
        public IReadOnlyList<MetricCapability> Capabilities { get; } = [new("cpu.utilization", "%", "SuppliedOnly", "fixture-only"),
            new("memory.physical.used", "%", "SuppliedOnly", "fixture-only")];
        public int Calls { get; private set; }
        public ValueTask<IReadOnlyList<MetricObservation>> ReadAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); var sequence = Calls++;
            var utc = DateTimeOffset.UtcNow;
            return ValueTask.FromResult<IReadOnlyList<MetricObservation>>(Capabilities.Select((cap, index) =>
            {
                var missing = sequence % 17 == 6;
                return new MetricObservation(_session, "fixture", "fixture/v1", cap, sequence, sequence * 1000, sequence * 1000 + 1,
                    1000, null, 0, new(cap.MetricId, missing ? null : index == 0 ? 45 + 30 * Math.Sin(sequence / 3d) : 60 + 10 * Math.Cos(sequence / 5d),
                        "%", utc, Id, missing ? MeasurementQuality.Unavailable : MeasurementQuality.Synthetic, missing ? "SuppliedGap" : null));
            }).ToArray());
        }
    }
    private sealed class QuickClock : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            new Timer(callback, state, TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }
}
