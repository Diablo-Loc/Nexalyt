using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Contracts;
using Nexalyt.Desktop;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
public sealed class LivePerformanceTrendTests
{
    private static readonly Guid Session = new("e1b9476b-2ce9-4ce6-a585-c6d77e106f56");
    private static readonly DateTimeOffset Epoch = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly MetricCapability Cpu = new("cpu.utilization", "%", "Fixture", "cpu");
    private static readonly MetricCapability Ram = new("memory.physical.used.percent", "%", "Fixture", "ram");

    [TestMethod]
    [DoNotParallelize]
    public void OwnedProcessReadUsesSourceWindowAndExactIdentityWithoutChanges()
    {
        using var own = Process.GetCurrentProcess();
        var target = new GamingTarget(own.ProcessName, own.Id, own.StartTime.ToUniversalTime().Ticks);
        var before = Stopwatch.GetTimestamp();
        var first = MainViewModel.ReadProcessResources(target, 0, CancellationToken.None);
        // Windows CPU accounting is quantized. Back-to-back reads on a fast CI
        // machine can legitimately exceed 100% over a sub-tick source window.
        // Give this real owned-process probe a finite window; deterministic
        // percentage and reused-PID behavior are tested with supplied samples.
        Thread.Sleep(100);
        var second = MainViewModel.ReadProcessResources(target, 128, CancellationToken.None);
        Assert.IsTrue(first.StartedAt >= before && second.CompletedAt <= Stopwatch.GetTimestamp());
        Assert.IsTrue(first.CompletedAt >= first.StartedAt && second.StartedAt >= first.CompletedAt);
        Assert.AreEqual(target.StartTicks, second.Cpu[target.ProcessId].StartedUtcTicks);
        Assert.IsTrue(second.CpuReads <= 128);
        var game = MainViewModel.BuildProcessEvidence([], first.Cpu, second, Environment.ProcessorCount, target, null).Single();
        Assert.IsTrue(game.IsGameTarget && game.WorkingSetAvailable);
        Assert.IsNotNull(game.CpuPercent);
        Assert.AreEqual(first.Cpu[target.ProcessId].ObservedAt, game.CpuWindowStartQpc);
        Assert.AreEqual(second.Cpu[target.ProcessId].ObservedAt, game.CpuWindowEndQpc);
    }

    [TestMethod]
    public void ProcessSelectionPrioritizesLowMemoryGameAndRotatesWithinBudget()
    {
        var candidates = Enumerable.Range(1, 400).Select(i => (i, i == 400 ? "game" : "background")).ToArray();
        var first = MainViewModel.SelectProcessCpuIds(candidates, new HashSet<string>(), 400, 0);
        var next = MainViewModel.SelectProcessCpuIds(candidates, new HashSet<string>(), 400, 128);
        Assert.AreEqual(400, first[0]); Assert.AreEqual(400, next[0]);
        Assert.HasCount(128, first); Assert.HasCount(128, next);
        Assert.IsTrue(next.Except(first).Any());
    }

    [TestMethod]
    public void ExactGameEvidenceRetainsSourceWindowAndRejectsReusedPid()
    {
        var target = new GamingTarget("game", 400, 9);
        var previous = new Dictionary<int, MainViewModel.ProcessCpuSample> { [400] = new("game", 9, Stopwatch.Frequency, 0) };
        var current = new MainViewModel.ProcessSnapshot(2 * Stopwatch.Frequency, 3 * Stopwatch.Frequency, [],
            new() { [400] = new("game", 9, 3 * Stopwatch.Frequency, TimeSpan.TicksPerSecond) }, [400], 400, 400, 128, 1, true, 1024);
        var game = MainViewModel.BuildProcessEvidence([], previous, current, 8, target, null).Single();
        Assert.IsTrue(game.IsGameTarget); Assert.AreEqual(6.25, game.CpuPercent);
        Assert.AreEqual(Stopwatch.Frequency, game.CpuWindowStartQpc);
        var unavailable = MainViewModel.BuildProcessEvidence([], previous, current, 8, target with { StartTicks = 10 }, null).Single();
        Assert.IsNull(unavailable.CpuPercent); Assert.AreEqual("N/A", unavailable.WorkingSetDisplay);
        var retained = MainViewModel.MergeProcessBaselines(previous, current with { Cpu = [] });
        Assert.IsTrue(retained.ContainsKey(400));
        Assert.HasCount(0, MainViewModel.MergeProcessBaselines(previous, current with { Cpu = [], PresentIds = [] }));
    }

    [TestMethod]
    public void ChartPreferencesSurviveReloadAndIgnoreInvalidData()
    {
        var directory = Directory.CreateTempSubdirectory("Nexalyt-chart-preferences-");
        var path = Path.Combine(directory.FullName, "live-chart-v1.dat");
        try
        {
            Assert.AreEqual((byte)15, LiveChartPreferences.Read(directory.FullName));
            LiveChartPreferences.Write(directory.FullName, 0b1010);
            Assert.AreEqual((byte)10, LiveChartPreferences.Read(directory.FullName));
            LiveChartPreferences.Write(directory.FullName, 0);
            Assert.AreEqual((byte)0, LiveChartPreferences.Read(directory.FullName));
            File.WriteAllText(path, "invalid");
            Assert.AreEqual((byte)15, LiveChartPreferences.Read(directory.FullName));
        }
        finally
        {
            File.Delete(path);
            directory.Delete();
        }
    }

    [TestMethod]
    public void SustainedSamplesStayBoundedAndRangeSelectionDoesNotMutateHistory()
    {
        var trend = new LivePerformanceTrend();
        var buffer = new InMemoryHistoryBuffer();
        HistorySnapshot? snapshot = null;
        HistoryFrame? current = null;
        for (var index = 0; index < 2400; index++)
        {
            current = Frame(index * 1000L, index, index % 100, 65);
            Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(current));
        }
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryGetSnapshot(Session, current!.CaptureCompleted, 1000, out snapshot));
        trend.SetSnapshot(snapshot);
        Assert.IsNotNull(snapshot);
        Assert.HasCount(300, snapshot.Frames);
        Assert.AreEqual(2100L, snapshot.FirstRetainedSequence);
        Assert.AreEqual(2100L, snapshot.EvictedCount);
        Assert.IsTrue(snapshot.PayloadBytes <= InMemoryHistoryBuffer.MaximumPayloadBytes);
        Assert.IsTrue(trend.OneMinute);
        Assert.AreEqual(61, trend.Count);
        Assert.AreEqual(39d, trend.Stats(TrendSeries.Cpu).Min, 0.000001);
        Assert.AreEqual(69d, trend.Stats(TrendSeries.Cpu).Mean, 0.000001);
        Assert.AreEqual(99d, trend.Stats(TrendSeries.Cpu).Max);
        trend.ThreeMinutes = true;
        Assert.AreEqual(181, trend.Count);
        trend.ShowRam = false;
        Assert.IsFalse(trend.IsVisible(TrendSeries.Ram));
        trend.FiveMinutes = true;
        Assert.AreEqual(300, trend.Count);
        Assert.AreEqual(300, trend.RetainedFrameCount);
        Assert.AreEqual(0d, trend.Stats(TrendSeries.Cpu).Min);
        Assert.AreSame(current, snapshot.Frames[^1]);
    }

    [TestMethod]
    public void KindsAndAdapterAliasesStaySeparateAndMissingValuesAreGaps()
    {
        var trend = new LivePerformanceTrend();
        var buffer = new InMemoryHistoryBuffer();
        var first = Frame(1000, 1, 0, 60, addCounters: true);
        var missing = Frame(2000, 2, null, 61);
        var paused = Frame(13000, 3, 90, 62, addCounters: true);
        foreach (var frame in new[] { first, missing, paused }) { buffer.TryAppend(frame); }
        buffer.TryGetSnapshot(Session, paused.CaptureCompleted, 1000, out var snapshot);
        trend.SetSnapshot(snapshot);
        trend.SelectGpu("nvml-gpu-00", "NVIDIA 1 · NVML");

        Assert.AreEqual(0d, trend.Read(0).Cpu!.Value.Value);
        Assert.IsNull(trend.Read(1).Cpu);
        Assert.IsNull(trend.Read(1).Gpu);
        Assert.AreEqual(28d, trend.Read(0).Gpu!.Value.Value);
        Assert.AreEqual(3d, trend.Read(0).Read!.Value.Value);
        Assert.AreEqual(0d, trend.Read(0).Write!.Value.Value);
        Assert.AreEqual(1004L, trend.Read(0).Gpu!.Value.Ticks);
        Assert.AreEqual(Epoch.AddMilliseconds(1003), trend.Read(0).Gpu!.Value.Utc);
        Assert.IsFalse(trend.Read(2).Gpu!.Value.ConnectsTo(trend.Read(0).Gpu!.Value, trend.Frequency));
        Assert.IsFalse(trend.Read(2).Ram!.Value.ConnectsTo(trend.Read(1).Ram!.Value, trend.Frequency));
        Assert.AreEqual(1, trend.NearestFrame(2020));
        Assert.AreEqual(-1, trend.NearestFrame(7500));
        Assert.AreEqual(45d, trend.Stats(TrendSeries.Cpu).Mean);
        Assert.AreEqual(2, trend.Stats(TrendSeries.Cpu).Count);

        trend.SelectGpu("nvml-gpu-01", "NVIDIA 2 · NVML");
        Assert.AreEqual(71d, trend.Read(0).Gpu!.Value.Value);
        trend.SelectGpu("dxcore-gpu-00", "iGPU");
        Assert.IsNull(trend.Read(0).Gpu, "An iGPU load must not be graphed as discrete GPU.");
        Assert.AreEqual(0, trend.Stats(TrendSeries.Gpu).Count);
        trend.SelectGpu("dxcore-gpu-01", "dGPU");
        Assert.AreEqual(42d, trend.Read(0).Gpu!.Value.Value);
        Assert.IsNull(trend.Read(1).Gpu);
        Assert.AreEqual(3d, trend.Read(2).Read!.Value.Value);
        trend.SetSnapshot(null);
        Assert.AreEqual(0, trend.RetainedFrameCount);
        Assert.IsNull(trend.EndUtc);
    }

    [TestMethod]
    public void DiskUsesTheWindowsTotalWithoutMixingLegacyDevicesAndPreservesSmallRates()
    {
        var trend = new LivePerformanceTrend();
        var buffer = new InMemoryHistoryBuffer();
        var legacy = Frame(1000, 1, 50, 50, addCounters: true);
        var total = Frame(2000, 2, 50, 50, addCounters: true, includeDiskTotal: true);
        buffer.TryAppend(legacy);
        buffer.TryGetSnapshot(Session, legacy.CaptureCompleted, 1000, out var snapshot);
        trend.SetSnapshot(snapshot);
        Assert.AreEqual(3d, trend.Read(0).Read!.Value.Value);

        buffer.TryAppend(total);
        buffer.TryGetSnapshot(Session, total.CaptureCompleted, 1000, out snapshot);
        trend.SetSnapshot(snapshot);
        Assert.IsNull(trend.Read(0).Read);
        Assert.AreEqual(0.0005d, trend.Read(1).Read!.Value.Value, 0.00000001);
        Assert.AreEqual(8d, trend.Read(1).Write!.Value.Value);
        Assert.AreEqual("<0.001 / <0.001 / <0.001", trend.ReadSummary);
    }

    [TestMethod]
    public void ProcessCpuNormalizesAgainstTotalCapacityAndRejectsInvalidDeltas()
    {
        var twoSeconds = TimeSpan.FromSeconds(2);
        Assert.AreEqual(12.5, MainViewModel.ProcessCpuPercentage(0, twoSeconds.Ticks, twoSeconds, 8));
        Assert.AreEqual(0d, MainViewModel.ProcessCpuPercentage(4, 4, twoSeconds, 8));
        Assert.IsNull(MainViewModel.ProcessCpuPercentage(5, 4, twoSeconds, 8));
        Assert.IsNull(MainViewModel.ProcessCpuPercentage(0, 1, TimeSpan.Zero, 8));
        Assert.IsNull(MainViewModel.ProcessCpuPercentage(0, TimeSpan.FromSeconds(3).Ticks, twoSeconds, 1));
    }

    [TestMethod]
    public void GroupCpuSumsMatchingMembersAndRejectsAReusedPid()
    {
        MainViewModel.ProcessGroup[] groups = [new("chrome", 3, 2048)];
        var previous = new Dictionary<int, MainViewModel.ProcessCpuSample>
        {
            [1] = new("chrome", 9, 0, 0),
            [2] = new("Chrome", 10, 0, 0),
            [3] = new("chrome", 11, 0, 0),
        };
        var current = new Dictionary<int, MainViewModel.ProcessCpuSample>
        {
            [1] = new("Chrome", 9, Stopwatch.Frequency, TimeSpan.TicksPerSecond),
            [2] = new("chrome", 10, Stopwatch.Frequency, TimeSpan.TicksPerSecond),
            [3] = new("chrome", 15, Stopwatch.Frequency, TimeSpan.TicksPerSecond),
        };
        var row = MainViewModel.SummarizeProcessResources(groups, previous, current, 8).Single();
        Assert.AreEqual("chrome (3)", row.DisplayName);
        Assert.AreEqual(2048L, row.WorkingSetBytes);
        Assert.AreEqual(25d, row.CpuPercent);
        Assert.AreEqual(2, row.CpuSampleCount);
        StringAssert.StartsWith(row.CpuDisplay, "≥");
        Assert.IsNull(MainViewModel.SummarizeProcessResources(groups, null, current, 8).Single().CpuPercent);
    }

    [TestMethod]
    public void AnInvalidReadingOrDiscardedSequenceCannotBridgeThePlot()
    {
        var trend = new LivePerformanceTrend();
        var buffer = new InMemoryHistoryBuffer();
        var frames = new[] { Frame(1000, 1, 31, 50), Frame(2000, 2, null, 50), Frame(3000, 3, 70, null),
            Frame(4000, 4, 61, 50, discarded: 1) };
        foreach (var frame in frames) { buffer.TryAppend(frame); }
        buffer.TryGetSnapshot(Session, frames[^1].CaptureCompleted, 1000, out var snapshot);
        trend.SetSnapshot(snapshot);
        Assert.IsNull(trend.Read(1).Cpu);
        Assert.IsNull(trend.Read(2).Ram);
        Assert.IsFalse(trend.Read(3).Cpu!.Value.ConnectsTo(trend.Read(2).Cpu!.Value, trend.Frequency));
        Assert.AreEqual(70d, trend.Stats(TrendSeries.Cpu).Peak.Value);
    }

    [STATestMethod]
    [DoNotParallelize]
    public void SuppliedThroughputAndGpuRenderHaveABoundedUpdateCost()
    {
        var trend = new LivePerformanceTrend();
        var buffer = new InMemoryHistoryBuffer();
        var snapshots = new HistorySnapshot[2];
        for (var i = 0; i <= 300; i++)
        {
            var frame = Frame((i + 1) * 1000L, i, i % 100, 60, addCounters: true);
            buffer.TryAppend(frame);
            if (i >= 299)
            {
                buffer.TryGetSnapshot(Session, frame.CaptureCompleted, 1000, out var current);
                snapshots[i - 299] = current!;
            }
        }

        trend.SelectGpu("nvml-gpu-00", "NVIDIA 1 · NVML");
        trend.SetSnapshot(snapshots[0]);
        var chart = new LivePerformanceChart { Trend = trend, Foreground = Brushes.White, Background = Brushes.Black };
        chart.Measure(new Size(680, 190));
        chart.Arrange(new Rect(0, 0, 680, 190));
        var visual = new DrawingVisual();
        const int updates = 200;
        foreach (var minutes in new[] { 5, 1, 1, 5 })
        {
            if (minutes == 1) { trend.OneMinute = true; }
            else { trend.FiveMinutes = true; }
            for (var i = 0; i < 20; i++) { Render(chart, visual); }

            var started = Stopwatch.GetTimestamp();
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < updates; i++)
            {
                trend.SetSnapshot(snapshots[(i + 1) & 1]);
                Render(chart, visual);
            }

            var bytes = (GC.GetAllocatedBytesForCurrentThread() - before) / updates;
            var ms = Stopwatch.GetElapsedTime(started).TotalMilliseconds / updates;
            Console.WriteLine($"Live trend {minutes} min: {trend.Count} displayed / {trend.RetainedFrameCount} retained frames, {bytes} bytes/update, {ms:0.###} ms/update.");
            Assert.AreEqual(minutes == 1 ? 61 : 300, trend.Count);
            Assert.AreEqual(300, trend.RetainedFrameCount);
            Assert.IsLessThan(128 * 1024L, bytes, "Bound per redraw for the supplied CPU/RAM/GPU and read/write plot.");
            Assert.IsLessThan(25.0, ms, "Mean supplied redraw JIT-warmed on the running build machine.");
        }
    }

    [TestMethod]
    public void UpdatingDropsThePreviousSnapshotReference()
    {
        var trend = new LivePerformanceTrend();
        var obsolete = ReplaceSnapshot(trend);
        GC.Collect();
        Assert.IsFalse(obsolete.IsAlive);
        GC.KeepAlive(trend);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference ReplaceSnapshot(LivePerformanceTrend trend)
    {
        var buffer = new InMemoryHistoryBuffer(2);
        var first = Frame(1000, 1, 30, 50);
        buffer.TryAppend(first);
        buffer.TryGetSnapshot(Session, first.CaptureCompleted, 1000, out var old);
        trend.SetSnapshot(old);
        var weak = new WeakReference(old!);
        var next = Frame(2000, 2, 32, 51);
        buffer.TryAppend(next);
        buffer.TryGetSnapshot(Session, next.CaptureCompleted, 1000, out var latest);
        trend.SetSnapshot(latest);
        return weak;
    }

    private static void Render(LivePerformanceChart chart, DrawingVisual visual)
    {
        using var context = visual.RenderOpen();
        chart.DrawPlot(context);
    }

    [TestMethod]
    public void GamingProjectionSelectsUniqueWindowsDiscreteAdapterAndRejectsAmbiguousNvml()
    {
        var windows = MainViewModel.ProjectGamingHardware(Frame(25, 1, 12, 40, addCounters: true, includeNvml: false));
        Assert.AreEqual("dxcore-gpu-01", windows.Alias);
        Assert.AreEqual(42d, windows.Point.Gpu);
        Assert.AreEqual("Windows · DXCore", windows.Point.GpuSource);
        Assert.IsNull(windows.Point.GpuTemperature);

        var mixed = MainViewModel.ProjectGamingHardware(Frame(25, 1, 12, 40, addCounters: true));
        Assert.IsTrue(mixed.Ambiguous);
        Assert.IsNull(mixed.Point.Gpu);
    }

    private static HistoryFrame Frame(long ticks, long sequence, double? cpu, double? ram, bool addCounters = false, long discarded = 0, bool includeDiskTotal = false, bool includeNvml = true)
    {
        MetricObservation Observation(MetricCapability metric, double? value) =>
            new(Session, "system", "fixture", metric, sequence, ticks, ticks + 3, 1000, null, discarded,
                new(metric.MetricId, value, metric.Unit, Epoch.AddMilliseconds(ticks + 2), "fixture",
                    value.HasValue ? MeasurementQuality.Measured : MeasurementQuality.Invalid, value.HasValue ? null : "Missing"));
        var result = HistoryFrame.TryCreate([Observation(Cpu, cpu), Observation(Ram, ram)], [Cpu, Ram], out var frame);
        if (result != HistoryResult.Accepted) { throw new InvalidOperationException(result.ToString()); }
        if (!addCounters) { return frame!; }

        PerformanceCounterReading Counter(PerformanceCounterKind kind, string alias, double value)
        {
            var (id, unit, source) = PerformanceCounterReading.Specification(kind);
            return new(kind, alias, new(id, value, unit, Epoch.AddMilliseconds(ticks + 3), source, MeasurementQuality.Measured));
        }
        var counters = new PerformanceCounterSnapshot(Session, "fixture", sequence, ticks, ticks + 4, 1000, Epoch.AddMilliseconds(ticks + 4),
            MeasurementQuality.Measured,
            [
                .. includeNvml ? new[]
                {
                    Counter(PerformanceCounterKind.NvidiaUtilization, "nvml-gpu-00", 28),
                    Counter(PerformanceCounterKind.NvidiaUtilization, "nvml-gpu-01", 71),
                } : [],
                Counter(PerformanceCounterKind.DiskReadBytesPerSecond, "disk-00", 3_000_000), Counter(PerformanceCounterKind.DiskWriteBytesPerSecond, "disk-00", 0),
                Counter(PerformanceCounterKind.DiskReadBytesPerSecond, "disk-01", 50_000_000),
                .. includeDiskTotal ? new[]
                {
                    Counter(PerformanceCounterKind.OverviewDiskRead, "disk-total", 500),
                    Counter(PerformanceCounterKind.OverviewDiskWrite, "disk-total", 8_000_000),
                } : [],
                Counter(PerformanceCounterKind.WindowsGpuIntegratedRole, "dxcore-gpu-00", 1),
                Counter(PerformanceCounterKind.WindowsGpuEngineLoad, "dxcore-gpu-00", 80),
                Counter(PerformanceCounterKind.WindowsGpuIntegratedRole, "dxcore-gpu-01", 0),
                Counter(PerformanceCounterKind.WindowsGpuEngineLoad, "dxcore-gpu-01", 42),
            ]);
        result = frame!.TryAttachSources(null, counters, null, null, out var attached);
        if (result != HistoryResult.Accepted) { throw new InvalidOperationException(result.ToString()); }
        return attached!;
    }
}
