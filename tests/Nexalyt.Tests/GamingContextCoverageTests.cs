using System.Diagnostics;
using Nexalyt.Desktop;
using Nexalyt.Modules.Telemetry.Gaming;

namespace Nexalyt.Tests;

[TestClass]
public sealed class GamingContextCoverageTests
{
    private static GamingSessionView Session(GamingHardwarePoint[] samples)
    {
        var timeline = Enumerable.Range(0, 10).Select(i => new GamingTimelinePoint(i, i + 1, 40,
            i < 3 ? 16 : 24, 12, 30, false) { PacingPairs = 39, UnevenPairs = i >= 3 ? 20 : 0 }).ToArray();
        var series = new GameFrameSeries("game.exe", 7, 1, [], 0, 0, 0, 0) { Timeline = timeline };
        var stream = new GamingStreamView(series, new(45, 30, 35, 0, 400, 10), false);
        return new GamingSessionView("game", "fixture", new([series], 400, 0, 0, 0, false), [stream],
            new(samples.Length, null, null, null) { Timeline = samples }, DateTimeOffset.UnixEpoch)
            { DurationSeconds = 10, CaptureStart = 0 };
    }

    [TestMethod]
    public void BoardReadingsAreFreshExplicitAndDoNotInferPchFromGenericTemperatures()
    {
        var observations = RecordingArchiveTests.Frame(1, 25).Observations.Select(o =>
            new Nexalyt.Contracts.MetricObservation(o.SessionId, o.DeviceAlias, o.ProviderVersion, o.Capability,
                1, 2 * Stopwatch.Frequency, 3 * Stopwatch.Frequency, Stopwatch.Frequency, Stopwatch.Frequency, 0, o.Measurement)).ToArray();
        Assert.AreEqual(Nexalyt.Modules.Telemetry.HistoryResult.Accepted,
            Nexalyt.Modules.Telemetry.HistoryFrame.TryCreate(observations, observations.Select(o => o.Capability).ToArray(), out var frame));
        var source = new PortableSensorFrame(1, 2 * Stopwatch.Frequency, 0, 1, false, "Complete",
        [
            new("/mainboard", "test", "Temperature", "PCH", "1", 69),
            new("/mainboard", "test", "Temperature", "VR MOS", "2", 71),
            new("/mainboard", "test", "Temperature", "System", "3", 49),
            new("/intelcpu/0", "test", "Temperature", "CPU Core #1", "4", 78),
            new("/intelcpu/0", "test", "Temperature", "CPU Core #1 Distance to TjMax", "5", 101),
            new("/memory/dimm/1", "test", "Temperature", "DIMM", "lhm:FAKE", 52) { RawId = "/memory/dimm/1/temperature/0" },
            new("/nvme/0", "test", "Temperature", "Composite", "6", 60),
            new("/mainboard", "test", "Temperature", "Temperature #1", "7", 95)
        ]);
        var heat = GamingThermals.Read(frame!, source, null, null, null)!;
        Assert.AreEqual(69, heat.Pch);
        Assert.AreEqual(71, heat.Vrm);
        Assert.AreEqual(49, heat.Board);
        Assert.AreEqual(78, heat.CoreMax);
        Assert.AreEqual(52, heat.DimmMax);
        Assert.AreEqual(60, heat.DriveMax);
        Assert.IsNull(GamingThermals.Read(frame!, source with { SourceQpc = 1 }, null, null, null));
        Assert.IsNull(GamingThermals.Read(frame!, source with { SourceQpc = 4 * Stopwatch.Frequency }, null, null, null));
        Assert.IsNull(GamingThermals.Read(frame!, source with { Sensors = source.Sensors[1..] }, null, null, null)!.Pch);
        var point = new GamingHardwarePoint(3, 10, 45, 77, 68, 20, 62, 50) { SystemHeat = heat,
            GpuIdentityVerified = true, GpuAdapterKey = "A", GpuHeat = new(76, 90, null, 8000, 1550) };
        Assert.IsTrue(GamingDiagnosticChart.HasThermalChannel([point], "Junction"));
        Assert.IsFalse(GamingDiagnosticChart.HasThermalChannel([point], "GpuMemoryTemp"));
        Assert.AreEqual(90, GamingDiagnosticChart.Values(point, "Junction").B);
        Assert.AreEqual(69, GamingDiagnosticChart.Values(point, "BoardHeat").A);
        Assert.IsNull(GamingDiagnosticChart.Values(point with { GpuIdentityVerified = false }, "Hotspot").B);
    }

    [TestMethod]
    public void WarmWindowsUseActualFrameTimeAndDoNotBridgeLostCoverage()
    {
        var samples = Enumerable.Range(0, 40).Select(i => new GamingHardwarePoint(i, 40, 50, null, i < 20 ? 60 : 78, 30, null, null)).ToArray();
        var session = Session(samples) with { DurationSeconds = 40 };
        var timeline = Enumerable.Range(0, 40).Select(i => new GamingTimelinePoint(i, i + 1, i < 20 ? 100 : 50,
            i < 20 ? 10 : 20, 10, 25, i == 0)).ToArray();
        var stream = session.Streams[0] with { Stream = session.Streams[0].Stream with { Timeline = timeline } };
        var report = GamingThermals.Drift(session, stream, true);
        StringAssert.Contains(report, "fps=100.00/50.00");
        StringAssert.Contains(report, "cpu_C=60.0/78.0");
        timeline[20] = timeline[20] with { GapBefore = true };
        Assert.AreEqual("", GamingThermals.Drift(session, stream, true));
        timeline[20] = timeline[20] with { GapBefore = false, MaximumMilliseconds = 1900 };
        Assert.AreEqual("", GamingThermals.Drift(session, stream, true));
    }

    [TestMethod]
    public void ThermalCoverageSeparatesHighReadingFromClockEvidenceAndRejectsCrossAdapterJoins()
    {
        var data = Enumerable.Range(2, 10).Select(i => new GamingHardwarePoint(i, 60, 55, 82, 75, 32, 62, 40)
        {
            GpuIdentityVerified = true, GpuAdapterKey = "secret", GpuClockMhz = 1450,
            GpuHeat = new(80, i < 8 ? 78 : 90, null, i < 8 ? 8000 : 5400, 1700),
            SystemHeat = new(81, i < 8 ? 60 : 69, null, null, null, null, null, null, .5, null)
        }).ToArray();
        var rules = GamingDiagnosis.Trends(data, 10, 10.1);
        Assert.IsTrue(rules.Any(r => r.Code == "junction_clock"));
        Assert.IsTrue(rules.Any(r => r.Code == "context_pch"));
        Assert.IsFalse(rules.Any(r => r.Code == "gpu_heat_clock"));
        var flat = data.Select(p => p with { GpuHeat = p.GpuHeat! with { Junction = 90 }, SystemHeat = null }).ToArray();
        Assert.AreEqual(0, GamingDiagnosis.Trends(flat, 10, 10.1).Count);
        var split = data.Select(p => p with { GpuAdapterKey = p.Seconds < 8 ? "A" : "B" }).ToArray();
        Assert.IsFalse(GamingDiagnosis.Trends(split, 10, 10.1).Any(r => r.Code == "junction_clock"));
        var summary = GamingThermals.Summary([flat[0], flat[1], flat[8], flat[9]], true);
        StringAssert.Contains(summary, "vram_junction_C[n=4,mean=90.00,max=90.00");
        StringAssert.Contains(summary, "near_peak_span_s=1.00");
        Assert.IsFalse(summary.Contains("secret", StringComparison.Ordinal));
        Assert.IsFalse(summary.Contains("gpu_memory_C", StringComparison.Ordinal));
        Assert.IsNull(GamingDiagnosis.QualifiedGpu(data[0] with { GpuIdentityVerified = false })!.GpuHeat);
    }

    [TestMethod]
    public void SeparateDeviceHeatFollowsKeyAcrossReorderingAndNeverNamesTheRenderer()
    {
        var data = Enumerable.Range(2, 10).Select(i =>
        {
            var a = new GamingAdapterSample("secret", "privateGPU", 85, 63, 75, 1450, 5, 8)
                { Heat = new(78, i < 8 ? 75 : 90, null, i < 8 ? 8000 : 5400, null) };
            var b = new GamingAdapterSample("other", "privateIntel", 8, 48, 4, 450, null, null);
            return new GamingHardwarePoint(i, 60, 50, null, 70, 35, null, null) { SeparateAdapters = i % 2 == 0 ? [a, b] : [b, a] };
        }).ToArray();
        var rule = GamingDiagnosis.Trends(data, 10, 10.1).Single();
        Assert.AreEqual("device_memory_clock", rule.Code);
        StringAssert.Contains(rule.Observation, "chưa xác định GPU render");
        var evidence = GamingThermals.Summary(data, true, data[1]);
        StringAssert.Contains(evidence, "unattributed_2_vram_junction_C");
        Assert.IsFalse(evidence.Contains("private", StringComparison.Ordinal));
        Assert.IsFalse(evidence.Contains("secret", StringComparison.Ordinal));
    }

    [TestMethod]
    public void SeparateDevicesCountOncePerInstantAndKeepLocalLabelsPrivate()
    {
        var a = new GamingAdapterSample("privateKeyA", "privateGpuA", 21, null, null, null, null, null);
        var b = new GamingAdapterSample("privateKeyB", "privateGpuB", 45, 64, 18, 900, 2, 8);
        var session = Session(Enumerable.Range(0, 10).Select(i => new GamingHardwarePoint(i, 40, 50,
            null, 45, 60, null, null) { SeparateAdapters = i == 6 ? null : i == 7 ? [a] : [a, b] }).ToArray());
        var hw = session.Hardware;
        StringAssert.Contains(hw.GpuSessionReadings, "9/10");
        var sample = hw.Timeline[0];
        Assert.IsFalse($"{sample.Load} {sample.Thermals} {sample.Power} {sample.Clocks} {sample.MemoryAndIo}".Contains("GPU N/A", StringComparison.Ordinal));
        Assert.IsFalse(hw.Timeline[6].HasGpuLoad);
        Assert.IsFalse(hw.Timeline[7].HasGpuTemperature);
        StringAssert.Contains(hw.GpuDetails, "64°C (8/10)");
        StringAssert.Contains(hw.RamDetails, "2 GiB VRAM (8/10)");
        Assert.IsFalse(hw.GpuDetails.Contains("0/10 mẫu", StringComparison.Ordinal));
        var text = GamingDiagnosis.Context(session, session.Streams[0], 5, 9).Text;
        // The sample at 9s belongs to the next interval. Recheck the full five samples separately.
        StringAssert.Contains(text, "privateGpuA · 21% (3/4)");
        StringAssert.Contains(text, "64°C (2/4)");
        text = GamingDiagnosis.Context(session, session.Streams[0], 5, 10).Text;
        StringAssert.Contains(text, "privateGpuA · 21% (4/5)");
        StringAssert.Contains(text, "64°C (3/5)");
        Assert.IsFalse(text.Contains("GPU đúng adapter (0/5)", StringComparison.Ordinal));
        var evidence = GamingDiagnosis.Evidence(session, session.Streams[0]);
        StringAssert.Contains(evidence, "session_gpu_load_samples=9,");
        StringAssert.Contains(evidence, "session_gpu_thermal_samples=8,");
        StringAssert.Contains(evidence, "mean_selected_system_gpu_pct=;");
        Assert.IsFalse(evidence.Contains("private", StringComparison.Ordinal));
    }

    [TestMethod]
    public void WindowFiltersEachAdapterMetricByItsOwnCoverage()
    {
        var samples = Enumerable.Range(0, 10).Select(i => new GamingHardwarePoint(i, 40, 50,
            i == 5 ? 97 : null, 45, 60, 70, i == 6 ? 88 : null)
            { GpuIdentityVerified = true, GpuAdapterKey = "test" }).ToArray();
        var session = Session(samples);
        var text = GamingDiagnosis.Context(session, session.Streams[0], 5, 9).Text;
        StringAssert.Contains(text, "(1/4)");
        text = GamingDiagnosis.Context(session, session.Streams[0], 5, 10).Text;
        StringAssert.Contains(text, "(1/5)");
        StringAssert.Contains(text, "70°C");
        Assert.IsFalse(text.Contains("97%", StringComparison.Ordinal));
        Assert.IsFalse(text.Contains("88 W", StringComparison.Ordinal));
    }

    [TestMethod]
    public void TemperatureAndClockObservationsMustCoincide()
    {
        var samples = Enumerable.Range(2, 10).Select(i => new GamingHardwarePoint(i, 75, 40, 90,
            i % 2 == 0 ? i < 8 ? 70 : 82 : null, 40, i % 2 == 0 ? i < 8 ? 60 : 75 : null, 80)
            {
                CpuEffectiveMhz = i % 2 == 1 ? i < 8 ? 4000 : 2800 : null,
                GpuClockMhz = i % 2 == 1 ? i < 8 ? 2000 : 1400 : null,
                GpuIdentityVerified = true, GpuAdapterKey = "test"
            }).ToArray();
        Assert.AreEqual(0, GamingDiagnosis.Trends(samples, 10, 10.1).Count);
    }

    [TestMethod]
    public void GamingCaptureRanksOnlyGroupsOutsideTheExactTarget()
    {
        var target = new GamingTarget("Game", 400, 9);
        var current = new MainViewModel.ProcessSnapshot(2 * Stopwatch.Frequency, 3 * Stopwatch.Frequency, [],
            new() { [400] = new("Game", 9, 3 * Stopwatch.Frequency, TimeSpan.TicksPerSecond) }, [400], 2, 2, 2, 0, false, 1024);
        ProcessResourceRow[] rows = [new("GAME", 2, 2048, 40, 2), new("GameHelper", 1, 123, 8, 1)];
        var captured = MainViewModel.BuildProcessEvidence(rows, null, current, 8, target, null);
        Assert.HasCount(2, captured);
        Assert.IsTrue(captured[0].IsGameTarget);
        Assert.AreEqual(1024L, captured[0].WorkingSetBytes);
        Assert.AreEqual("GameHelper", captured[1].Name);
        Assert.HasCount(2, MainViewModel.BuildProcessEvidence(rows, null, current, 8, null, null));
    }

    [TestMethod]
    public void LegacyGameGroupIsNotBackgroundActivityOrASecondObservation()
    {
        var samples = Enumerable.Range(0, 10).Select(i => new GamingHardwarePoint(i, 40, 50, null, null, null, null, null)).ToArray();
        var processes = Enumerable.Range(1, 9).Select(i =>
        {
            var game = new ProcessResourceRow("game", 1, 123, i >= 5 ? 30 : 1, 1)
            {
                IsGameTarget = true,
                CpuWindowStartQpc = (i - 1) * Stopwatch.Frequency,
                CpuWindowEndQpc = i * Stopwatch.Frequency
            };
            return new GamingProcessPoint(i, [game, game with { Name = "GAME", IsGameTarget = false },
                game with { Name = "helper", IsGameTarget = false }]);
        }).ToArray();
        var session = Session(samples) with { Processes = processes };
        Assert.HasCount(3, processes[0].Rows);
        Assert.HasCount(2, processes[0].EvidenceRows.ToArray());
        Assert.AreEqual("helper", processes[0].BackgroundRows.Single().Name);
        var text = GamingDiagnosis.Context(session, session.Streams[0], 5, 9).Text;
        StringAssert.Contains(text, "helper");
        Assert.IsFalse(text.Contains("GAME", StringComparison.Ordinal));
    }

    [TestMethod]
    public void RepeatedProcessObservationCannotLookLikeIndependentWindows()
    {
        var samples = Enumerable.Range(0, 10).Select(i => new GamingHardwarePoint(i, 40, 50, null, null, null, null, null)).ToArray();
        var processes = Enumerable.Range(1, 9).Select(i => new GamingProcessPoint(i,
            [new("owned-process", 1, 123, i >= 5 ? 30 : 1, 1)
            {
                CpuWindowStartQpc = (i - 1) * Stopwatch.Frequency,
                CpuWindowEndQpc = i * Stopwatch.Frequency
            }])).ToArray();
        var session = Session(samples) with { Processes = processes };
        StringAssert.Contains(GamingDiagnosis.Context(session, session.Streams[0], 5, 9).Text, "owned-process");
        var repeated = session with { Processes = processes.Select(p => p.Seconds < 6 ? p : p with { Rows = processes[5].Rows }).ToArray() };
        Assert.IsFalse(GamingDiagnosis.Context(repeated, repeated.Streams[0], 5, 9).Text.Contains("owned-process", StringComparison.Ordinal));
    }

    [TestMethod]
    public void OverlappingPacingAndDropSendTheRequestedRule()
    {
        var session = Session([]);
        var stream = session.Streams[0];
        var events = GamingDiagnosis.Events(session, stream);
        var pacing = events.Single(p => p.PatternKind == GamingPatternKind.Pacing);
        var drop = events.Single(p => p.PatternKind == GamingPatternKind.SustainedDrop);
        Assert.AreEqual(pacing.StartSeconds, drop.StartSeconds);
        Assert.AreEqual(pacing.EndSeconds, drop.EndSeconds);
        StringAssert.Contains(GamingDiagnosis.SelectedEvidence(session, stream, pacing), "local_rule_codes=uneven_pacing");
        StringAssert.Contains(GamingDiagnosis.SelectedEvidence(session, stream, drop), "local_rule_codes=sustained_drop");
    }
}
