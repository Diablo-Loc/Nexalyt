using System.Diagnostics;
using System.IO;
using Nexalyt.Desktop;
using Nexalyt.Modules.Telemetry.Gaming;

namespace Nexalyt.Tests;

[TestClass]
public sealed class GamingBenchmarkArchiveTests
{
    private static GamingBenchmarkFile Snapshot()
    {
        var frames = Enumerable.Range(0, 1200).Select(i => new GameFrame(100000 + i * Stopwatch.Frequency / 60, i == 750 ? 125 : 16.667, false)).ToArray();
        var stream = new GameFrameSeries("game.exe", 42, 99, frames, 0, 0, 0, 0);
        var trace = new GamingTrace([stream], 1201, 0, 0, null, false) { HasPreStopEtwSnapshot = true };
        return new(1, Stopwatch.Frequency, "game.exe", "Live ETW", DateTimeOffset.UtcNow, 100000, 20.2, "Stop",
            trace, [new(2, 30, 45, 78, 67, 20, 60, 40) { GpuSource = "fixture verified adapter", GpuIdentityVerified = true, RamUsed = 7.2, RamTotal = 16 }],
            [new(2, [new("background", 1, 123456, 2, 1)])]);
    }

    [TestMethod]
    public async Task LegacyGpuSamplesRemainUnattributedAndApproximationCannotHideLoss()
    {
        var original = Snapshot();
        var legacy = original with { Hardware = [original.Hardware[0] with { GpuIdentityVerified = false }] };
        using var bytes = new MemoryStream();
        await GamingBenchmarkArchive.WriteAsync(bytes, legacy);
        var loaded = await GamingBenchmarkArchive.ReadAsync(bytes);
        Assert.AreEqual(78d, loaded.Hardware[0].Gpu, "Raw stored evidence is preserved on disk.");
        Assert.IsNull(loaded.ToSession("legacy").Hardware.Timeline[0].Gpu, "Unknown attribution is not silently upgraded.");
        Assert.AreEqual(78d, GamingBenchmarkFile.From(loaded.ToSession("legacy")).Hardware[0].Gpu, "Re-export preserves original source evidence, not just its qualified view.");
        var series = original.Trace.Streams[0];
        var approximate = series with { Summary = series.Calculate()! with { PercentilesAreApproximate = true } };
        var loss = (original with { Trace = original.Trace with { Streams = [approximate], EventsLost = 5 } }).ToSession("loss");
        var model = new GamingLabViewModel { Session = loss, Comparison = original.ToSession("reference") };
        StringAssert.Contains(model.ComparisonSummary, "thiếu dữ liệu");
        StringAssert.Contains(model.ComparisonSummary, "xấp xỉ");
        Assert.IsTrue(model.ComparisonRows.All(row => row.Delta == "—"));
    }

    [TestMethod]
    public void SensorContextRejectsNonFiniteOutOfRangeAndUnorderedArchives()
    {
        var snapshot = Snapshot(); var point = snapshot.Hardware[0];
        Assert.ThrowsExactly<InvalidDataException>(() => (snapshot with { Hardware = [point with { Cpu = 101 }] }).Validate());
        Assert.ThrowsExactly<InvalidDataException>(() => (snapshot with { Hardware = [point with { CpuEffectiveMhz = double.NaN }] }).Validate());
        Assert.ThrowsExactly<InvalidDataException>(() => (snapshot with { Hardware = [point, point] }).Validate());
        Assert.ThrowsExactly<InvalidDataException>(() => (snapshot with { Hardware = [null!] }).Validate());
        Assert.ThrowsExactly<InvalidDataException>(() => (snapshot with { Processes = [snapshot.Processes[0], snapshot.Processes[0]] }).Validate());
        Assert.ThrowsExactly<InvalidDataException>(() => (snapshot with { Processes = [new(2, [new("fixture", 1, 12, 150, 1)])] }).Validate());
    }

    [TestMethod]
    public async Task TwoGameplayRangesRemainIndependentAndDoNotClaimPerformanceImprovement()
    {
        const string header = "Application,ProcessID,SwapChainAddress,CPUStartQPC,FrameTime,FrameType,DisplayedTime,EtwEventsLost\n";
        var start = Stopwatch.Frequency;
        using var reader = new StringReader(header + string.Join('\n', Enumerable.Range(1, 2401).Select(i =>
            $"game.exe,42,0xA,{start + i * Stopwatch.Frequency / 60},16.667,Application,1,0")));
        var trace = (await GamingTraceReader.ReadAsync(reader, 42, null, TestContext.CancellationToken, start)) with
        { EventsLost = 0, BuffersLost = 0, OverflowedPresents = 0 };
        var series = trace.Streams[0]; var stream = new GamingStreamView(series, series.Calculate(), false);
        var points = Enumerable.Range(0, 40).Select(i => new GamingHardwarePoint(i, i, 45, null, null, null, null, null)).ToArray();
        var session = new GamingSessionView("game.exe", "fixture", trace, [stream], new(points.Length, 20, 45, null) { Timeline = points }, DateTimeOffset.UtcNow)
        { CaptureStart = start, DurationSeconds = 40 };
        var reference = session with { Name = "reference" };
        var model = new GamingLabViewModel { Session = session, Comparison = reference };
        Assert.IsNull(model.SetComparisonScopes(5, 25, 10, 30));
        Assert.AreEqual(5d, model.AnalysisStream!.Stream.AnalysisStartSeconds);
        Assert.AreEqual(10d, model.ComparisonAnalysisStream!.Stream.AnalysisStartSeconds);
        Assert.AreEqual(-5d, model.ComparisonTimeOffset);
        Assert.AreEqual(10d, model.ResourceComparison!.Timeline[0].Seconds);
        Assert.AreSame(session, model.Session); Assert.AreSame(reference, model.Comparison);
        StringAssert.Contains(model.ComparisonAssessment, "Chưa xác nhận");
        var rangeNotifications = 0;
        model.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(GamingLabViewModel.ComparisonAnalysisStream)) { rangeNotifications++; } };
        model.ComparisonConditionsConfirmed = true;
        Assert.AreEqual(0, rangeNotifications, "Confirming conditions must not reset draft range inputs through a fake scope-change notification.");
        StringAssert.Contains(model.ComparisonAssessment, "chưa chứng minh");
        Assert.IsTrue(model.ComparisonRows.All(row => row.Direction == 0));
        var selection = model.AnalysisStream;
        Assert.IsNotNull(model.SetComparisonScopes(1, 5, 80, 90));
        Assert.AreSame(selection, model.AnalysisStream, "Invalid reference must not partially apply the current range.");
        Assert.IsNull(model.SetComparisonRange(10, 35));
        Assert.IsFalse(model.ComparisonConditionsConfirmed);
        model.ComparisonConditionsConfirmed = true;
        StringAssert.Contains(model.ComparisonAssessment, "Thời lượng");
        model.ClearAnalysisRange(); Assert.AreSame(stream, model.AnalysisStream);
        Assert.AreEqual(10d, model.ComparisonAnalysisStream.Stream.AnalysisStartSeconds);
        model.ClearComparisonRange(); Assert.AreSame(stream, model.ComparisonAnalysisStream);
        model.Comparison = reference with { Trace = trace with { OverflowedPresents = null } };
        StringAssert.Contains(model.ComparisonAssessment, "Thiếu bộ đếm");
        model.Comparison = reference with { Trace = trace with { EventsLost = 2 } };
        Assert.IsNull(model.ChartReference); Assert.IsTrue(model.ComparisonRows.All(row => row.Delta == "—"));
        await model.CloseAsync(); Assert.IsNotNull(model.SetComparisonRange(1, 3));
    }

    [TestMethod]
    public async Task LateRangesKeepMissingPercentilesInsteadOfComparingZeroP99()
    {
        const string header = "Application,ProcessID,SwapChainAddress,CPUStartQPC,FrameTime,FrameType,DisplayedTime,EtwEventsLost\n";
        using var reader = new StringReader(header + string.Join('\n', Enumerable.Range(1, 140001).Select(i =>
            $"game.exe,42,0xA,{i},0.5,Application,1,0")));
        var trace = (await GamingTraceReader.ReadAsync(reader, 42, null, TestContext.CancellationToken)) with
        { EventsLost = 0, BuffersLost = 0, OverflowedPresents = 0 };
        var series = trace.Streams[0]; var stream = new GamingStreamView(series, series.Calculate(), false);
        var session = new GamingSessionView("game.exe", "fixture", trace, [stream], new(0, null, null, null), DateTimeOffset.UtcNow);
        var model = new GamingLabViewModel { Session = session, Comparison = session with { Name = "reference" } };
        Assert.IsNull(model.SetComparisonScopes(66, 69, 10, 13));
        Assert.IsFalse(model.AnalysisStream!.Metrics!.HasPercentiles);
        Assert.AreEqual("N/A", model.ComparisonRows[2].Current);
        Assert.AreEqual("—", model.ComparisonRows[2].Delta);
        StringAssert.Contains(model.ComparisonSummary, "Không có phân vị");
        Assert.IsGreaterThan(0d, model.AnalysisStream.Metrics.AverageFps);
        await model.CloseAsync();
    }

    [TestMethod]
    public void CaptureClockRejectsMissingLateOrJumpedWallClockAnchors()
    {
        var utc = DateTimeOffset.UtcNow;
        var start = Stopwatch.Frequency;
        var clock = (Qpc: start, Utc: utc, Error: .25);
        var mapped = GamingLabViewModel.MapCaptureClock(start, clock, start + 10 * Stopwatch.Frequency, utc.AddSeconds(10));
        Assert.AreEqual(utc, mapped.Utc); Assert.AreEqual(1.25, mapped.Error);
        Assert.IsNull(GamingLabViewModel.MapCaptureClock(start, null, start, utc).Utc);
        Assert.IsNull(GamingLabViewModel.MapCaptureClock(start, clock, start + 10 * Stopwatch.Frequency, utc.AddSeconds(15)).Utc);
        Assert.IsNull(GamingLabViewModel.MapCaptureClock(start, (start + Stopwatch.Frequency, utc, .25), start + 2 * Stopwatch.Frequency, utc.AddSeconds(1)).Utc);
    }

    [TestMethod]
    public async Task VersionTwoKeepsOptionalClockAndLegacyArchivesHaveNoInferredClock()
    {
        var snapshot = Snapshot();
        Assert.IsNull(snapshot.ToSession("legacy").CaptureStartUtc);
        var upgraded = snapshot with { Schema = 2, CaptureStartUtc = DateTimeOffset.UtcNow.AddSeconds(-20), ClockUncertaintySeconds = 1.25 };
        using var bytes = new MemoryStream();
        await GamingBenchmarkArchive.WriteAsync(bytes, upgraded);
        var reopened = (await GamingBenchmarkArchive.ReadAsync(bytes)).ToSession("new");
        Assert.AreEqual(upgraded.CaptureStartUtc, reopened.CaptureStartUtc);
        Assert.AreEqual(1.25, reopened.ClockUncertaintySeconds);
        Assert.ThrowsExactly<InvalidDataException>(() => (snapshot with { CaptureStartUtc = DateTimeOffset.UtcNow, ClockUncertaintySeconds = 1 }).Validate());
        Assert.ThrowsExactly<InvalidDataException>(() => (upgraded with { ClockUncertaintySeconds = double.NaN }).Validate());
    }

    [TestMethod]
    public async Task RoundTripKeepsMetricsSensorsProcessesAndUnknownLoss()
    {
        var snapshot = Snapshot();
        using var bytes = new MemoryStream();
        await GamingBenchmarkArchive.WriteAsync(bytes, snapshot);
        var loaded = await GamingBenchmarkArchive.ReadAsync(bytes);
        var session = loaded.ToSession("saved.nxbench");
        var expected = snapshot.Trace.Streams[0].Calculate()!;
        var measured = session.Streams[0].Metrics!;
        Assert.AreEqual(expected.AverageFps, measured.AverageFps);
        Assert.AreEqual(expected.OnePercentLow, measured.OnePercentLow);
        Assert.AreEqual(expected.P99Milliseconds, measured.P99Milliseconds);
        Assert.AreEqual(expected.StutterCandidates, measured.StutterCandidates);
        CollectionAssert.AreEqual(snapshot.Trace.Streams[0].Frames, session.Trace.Streams[0].Frames);
        Assert.AreEqual(snapshot.Hardware[0], session.Hardware.Timeline[0]);
        Assert.AreEqual(snapshot.Processes[0].Rows[0], session.Processes[0].Rows[0]);
        Assert.IsNull(session.Trace.OverflowedPresents);
        Assert.IsTrue(session.Trace.HasPreStopEtwSnapshot);
        Assert.AreEqual(snapshot.CaptureStart, session.CaptureStart);
        Assert.AreEqual(snapshot.DurationSeconds, session.DurationSeconds);
    }

    [TestMethod]
    public async Task ChangedAndTruncatedFilesAreRejected()
    {
        using var original = new MemoryStream();
        await GamingBenchmarkArchive.WriteAsync(original, Snapshot());
        var data = original.ToArray();
        data[^10] ^= 1;
        using var changed = new MemoryStream(data);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => GamingBenchmarkArchive.ReadAsync(changed));
        using var truncated = new MemoryStream(data[..^8]);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => GamingBenchmarkArchive.ReadAsync(truncated));
    }

    [TestMethod]
    public async Task UnknownSchemaAndNonFiniteSensorTimesAreRejectedBeforeWriting()
    {
        using var bytes = new MemoryStream();
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => GamingBenchmarkArchive.WriteAsync(bytes, Snapshot() with { Schema = 99 }));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => GamingBenchmarkArchive.WriteAsync(bytes, Snapshot() with { Hardware = [new(double.NaN, null, null, null, null, null, null, null)] }));
        Assert.AreEqual(0, bytes.Length);
    }

    [TestMethod]
    public async Task FileSaveReopenAndDuplicateNamePreserveOriginal()
    {
        var directory = Path.Combine(Path.GetTempPath(), "Nexalyt-Benchmark-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "session.nxbench");
        var model = new GamingLabViewModel { Session = Snapshot().ToSession("capture") };
        await model.SaveSessionAsync(path);
        Assert.IsTrue(File.Exists(path), model.Status);
        var original = await File.ReadAllBytesAsync(path);
        await model.SaveSessionAsync(path);
        CollectionAssert.AreEqual(original, await File.ReadAllBytesAsync(path));
        var reopened = new GamingLabViewModel();
        await reopened.ImportAsync(path);
        Assert.IsNotNull(reopened.Session, reopened.Status);
        Assert.AreEqual(model.Session.Streams[0].Metrics?.AverageFps, reopened.Session.Streams[0].Metrics?.AverageFps);
        Assert.AreEqual(1, reopened.Session.Hardware.Count);
        Assert.AreEqual(path, reopened.Session.SavedPath);
        File.Delete(path);
        Directory.Delete(directory);
    }

    [TestMethod]
    public void LongManualSensorSnapshotsStayBoundedAndSpanTheSession()
    {
        var samples = new List<int>();
        var stride = 1;
        for (var second = 0; second < 86400; second++)
        {
            if (second % stride != 0) { continue; }
            GamingLabViewModel.CompactSamples(samples, 3602, ref stride);
            samples.Add(second);
            Assert.IsLessThanOrEqualTo(3602, samples.Count);
        }
        Assert.AreEqual(0, samples[0]);
        Assert.IsGreaterThan(86000, samples[^1]);
        Assert.IsGreaterThan(1, stride);
    }

    [TestMethod]
    public void ManualDurationIsExplicitAndRetainsBoundedSensorSamples()
    {
        Assert.IsTrue(GamingCapture.IsValidDuration(0));
        var model = new GamingLabViewModel { CaptureDuration = 0 };
        Assert.AreEqual("Dừng thủ công", model.DurationLabel);
    }

    public TestContext TestContext { get; set; } = null!;
}
