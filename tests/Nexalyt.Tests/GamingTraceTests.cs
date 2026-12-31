using System.Diagnostics;
using System.IO;
using Nexalyt.Desktop;
using Nexalyt.Modules.Telemetry.Gaming;

namespace Nexalyt.Tests;

[TestClass]
public sealed class GamingTraceTests
{
    [TestMethod]
    public void GeminiFrameReadingsRespectPrecisionAndMissingValues()
    {
        var frame = new GamingSpike("test", "", "") { StartSeconds = 3, DurationMilliseconds = 232.3899,
            FrameTiming = new(231.7975, 0.5924, 4.1511, null) };
        StringAssert.Contains(GamingDiagnosis.FrameCaption(frame), "CPU Busy 231");
        Assert.IsTrue(GamingDiagnosis.ConflictsWithFrame(frame, "**CPU Busy** 21,80 ms và GPU Busy 4,15 ms."));
        Assert.IsTrue(GamingDiagnosis.ConflictsWithFrame(frame, "GPU Wait: 0 ms"));
        Assert.IsTrue(GamingDiagnosis.ConflictsWithFrame(frame, "Frametime 23.24 ms"));
        Assert.IsFalse(GamingDiagnosis.ConflictsWithFrame(frame, "CPU Busy 231.8 ms, CPU Wait 0,59 ms, GPU Busy 4,15 ms."));
        Assert.IsFalse(GamingDiagnosis.ConflictsWithFrame(frame, "So CPU Busy ở cùng cảnh."));
    }

    private static readonly int[] AnalysisWidths = [320, 720, 1200];
    [TestMethod]
    public void LongFrameKeepsGpuTimingButDoesNotPrescribeTuningOrBlameStorage()
    {
        static GamingHardwarePoint Reading(double time, double? read) =>
            new(time, 2, 40, null, 60, 30, null, null) { DiskReadBytesPerSecond = read * 1_000_000 };
        var points = new[] { Reading(5, 0), Reading(7, 1), Reading(9, 2), Reading(10, 25), Reading(12, 75), Reading(14, 200) };
        var evidence = GamingDiagnosis.ReadBurst(points, 10, 14);
        Assert.IsNotNull(evidence);
        StringAssert.Contains(evidence, "50 MB/s");
        Assert.IsNull(GamingDiagnosis.ReadBurst(points[..4], 10, 14));
        Assert.IsNull(GamingDiagnosis.ReadBurst(points[2..], 10, 14));
        Assert.IsNull(GamingDiagnosis.ReadBurst([.. points[..4], Reading(12, null)], 10, 14));
        var timing = new GamingFrameTiming(3999, 1, 300, 3600);
        var spike = new GamingSpike("10 s", "4000 ms", "") { DurationMilliseconds = 4000, FrameTiming = timing, Burst = evidence };
        Assert.AreEqual("long_frame", spike.Solutions.Single().Code);
        StringAssert.Contains(spike.DisplayEvidence, "GPU Wait 3600");
        StringAssert.Contains(spike.DisplayEvidence, "GPU Busy 300");
        StringAssert.Contains(spike.DisplayEvidence, "toàn máy");
        StringAssert.Contains(spike.DisplaySolution, "Giữ nguyên");
        Assert.AreEqual("long_frame", GamingDiagnosis.Solutions(4000, timing, points[3]).Single().Code);
    }

    [TestMethod]
    public void SparseHybridGpuSamplesDoNotStandInForTheWholeSession()
    {
        var valid = new GamingHardwarePoint(1, 2, 40, 6, 65, 40, 52, 7)
            { GpuIdentityVerified = true, GpuAdapterKey = "gpu1", VramTotal = 8, VramUsed = .5 };
        var ambiguous = new GamingHardwarePoint(2, 2, 40, null, 65, 40, null, null);
        var summary = new GamingHardwareSummary(3, 2, 40, 6)
            { Timeline = [valid, ambiguous, ambiguous with { Seconds = 3 }] };
        Assert.AreEqual("N/A", summary.GpuLoad);
        Assert.AreEqual("N/A", summary.VramCapacity);
        StringAssert.Contains(summary.GpuSessionReadings, "1/3");
        StringAssert.Contains(summary.GpuDetails, "52");
        Assert.AreEqual("N/A", (summary with { Timeline = [valid, valid with { GpuAdapterKey = "gpu2" }, ambiguous] }).GpuThermal);
        Assert.AreEqual("52 °C", (summary with { Timeline = [valid, valid, valid] }).GpuThermal);
    }

    [TestMethod]
    public void OptionalGpuTrackingChangesOnlyTheGpuSwitch()
    {
        Assert.IsTrue(new ProductPreferences().BenchmarkGpuTiming);
        Assert.IsTrue(System.Text.Json.JsonSerializer.Deserialize<ProductPreferences>("{}")!.BenchmarkGpuTiming);
        var light = GamingCapture.CaptureStartInfo("fixture.exe", 123, "fixture-session", false);
        var deep = GamingCapture.CaptureStartInfo("fixture.exe", 123, "fixture-session", true);
        Assert.IsTrue(light.ArgumentList.Remove("--no_track_gpu"));
        CollectionAssert.AreEqual(light.ArgumentList.ToArray(), deep.ArgumentList.ToArray());
        Assert.IsFalse(deep.UseShellExecute);
        Assert.IsTrue(deep.RedirectStandardOutput);
        Assert.IsFalse(deep.ArgumentList.Contains("--no_track_gpu"));
        foreach (var flag in new[] { "--process_id", "123", "--no_track_input", "--qpc_time", "--track_frame_type", "--track_etw_status", "--v2_metrics", "--terminate_on_proc_exit" })
        { Assert.IsTrue(deep.ArgumentList.Contains(flag)); }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SustainedGpuEvidenceRequiresMatchedFramesAndContiguousContext(bool wait)
    {
        var timeline = Enumerable.Range(0, 6).Select(i =>
            new GamingTimelinePoint(i, i + 1, i < 3 ? 100 : 50, i < 3 ? 10 : 20, 9, 21, false)
            {
                GpuPairs = i < 3 ? 100 : 50,
                Timing = i < 3 ? new(null, null, 7, 1) : wait ? new(null, null, 6, 13) : new(null, null, 18, 1)
            }).ToArray();
        var series = new GameFrameSeries("private-game", 123, 1, [], 0, 0, 0, 0) { Timeline = timeline };
        var pattern = GamingDiagnosis.Patterns(series).Single();
        var lead = GamingDiagnosis.GpuTrends(series, pattern).Single();
        Assert.AreEqual(wait ? "gpu_wait_rise" : "gpu_busy_rise", lead.Code);
        var combined = GamingDiagnosis.GpuMean(timeline)!.Value;
        Assert.AreEqual(450, combined.Frames);
        Assert.AreEqual((7d * 300 + (wait ? 6 : 18) * 150) / 450, combined.Busy, .00001);
        Assert.IsEmpty(GamingDiagnosis.GpuTrends(series with { TimelineContinuityUnknown = true }, pattern));
        Assert.IsEmpty(GamingDiagnosis.GpuTrends(series with { TimingTimeline = timeline[2..] }, pattern));
        var original = timeline[4];
        foreach (var bad in new[] { original with { GpuPairs = null }, original with { GpuPairs = 49 },
            original with { GapBefore = true }, original with { Timing = new(null, null, 16, null) } })
        {
            timeline[4] = bad;
            Assert.IsEmpty(GamingDiagnosis.GpuTrends(series, pattern));
        }
    }

    [TestMethod]
    public async Task GpuFrameEvidenceFollowsSelectedSpikeAcrossRangeAndGemini()
    {
        var csv = Header + ",CPUBusy,CPUWait,GPUBusy,GPUWait\n" + string.Join('\n', Enumerable.Range(1, 72).Select(i =>
            $"private.exe,7,0xA,{i},{(i == 34 ? 80 : 10)},Application,1,0,4,6,{(i == 34 ? "8,66" : "5,0")}"));
        using var reader = new StringReader(csv);
        var trace = await GamingTraceReader.ReadAsync(reader, 7, null, TestContext.CancellationToken);
        var series = trace.Streams.Single();
        var selected = series.SelectRange(.1, .7, null)!;
        var view = new GamingStreamView(selected, selected.Calculate(), false);
        var session = new GamingSessionView("private", "fixture", trace, [view], new(0, null, null, null), DateTimeOffset.UtcNow)
        { DurationSeconds = 1 };
        var spike = GamingDiagnosis.Events(session, view).Single();
        Assert.AreEqual("gpu_wait", spike.Solutions.Single().Code);
        StringAssert.Contains(spike.DisplayEvidence, "GPU Wait 66");
        StringAssert.Contains(spike.DisplayEvidence, "GPU Busy 8");
        var text = GamingDiagnosis.SelectedEvidence(session, view, spike);
        StringAssert.Contains(text, "selected_gpu_wait_ms=66.0000");
        StringAssert.Contains(text, "selected_gpu_busy_ms=8.0000");
        Assert.IsFalse(text.Contains("private.exe", StringComparison.Ordinal));
        Assert.IsEmpty(GamingDiagnosis.Events(session with { Trace = trace with { BuffersLost = 1 } }, view));
        Assert.IsEmpty(GamingDiagnosis.Solutions(80, new(null, null, null, 66), null));
        Assert.AreEqual("gpu_frame", GamingDiagnosis.Solutions(80, new(null, null, 90, 0), null).Single().Code);
    }

    [TestMethod]
    public void OfflineSolutionsPreserveConcurrentLeadsAndExcludeForeignGpu()
    {
        var point = new GamingHardwarePoint(8, 95, 94, 99, 75, 40, 70, 80)
        { GpuIdentityVerified = true, VramUsed = 7.9, VramTotal = 8, DiskReadBytesPerSecond = 40_000_000 };
        var all = GamingDiagnosis.Solutions(100, new(90, 10, 90, 0), point);
        foreach (var code in new[] { "cpu_work", "gpu_frame", "cpu_load", "ram_pressure", "vram_pressure", "system_io" })
        { Assert.IsTrue(all.Any(r => r.Code == code), code); }
        var foreign = GamingDiagnosis.Solutions(100, new(null, null, null, null), point with { GpuIdentityVerified = false });
        Assert.IsFalse(foreign.Any(r => r.Code is "gpu_load" or "vram_pressure"));
        Assert.IsFalse(all.Any(r => r.Code.Contains("throttl", StringComparison.Ordinal)));
        var corrupt = GamingDiagnosis.Solutions(100, new(95, 80, null, null), null);
        Assert.AreEqual(0, corrupt.Count, "Inconsistent CPU timing must not classify work/wait.");
    }

    [TestMethod]
    public void OfflineSolutionsKeepMissingIoDistinctFromZeroAndDoNotRecommendForNormalThermals()
    {
        var point = new GamingHardwarePoint(1, 15, 30, null, 80, 35, null, null) { DiskReadBytesPerSecond = 20_000_000 };
        var advice = GamingDiagnosis.Solutions(null, new(null, null, null, null), point);
        Assert.AreEqual(1, advice.Count);
        StringAssert.Contains(advice[0].Observation, "ghi Không có số đo");
        Assert.IsFalse(advice.Any(r => r.Code.Contains("thermal", StringComparison.Ordinal)));
        Assert.AreEqual(0, GamingDiagnosis.Solutions(null, new(null, null, null, null), point with { DiskReadBytesPerSecond = 10 }).Count);
        StringAssert.Contains(string.Join(" ", GamingDiagnosis.SensorFacts(point)), "80");
    }

    [TestMethod]
    public void ThermalExperimentsRequireDistinctDenseWindowsAndConsistentAdapter()
    {
        var points = Enumerable.Range(2, 10).Select(i => new GamingHardwarePoint(i, 75, 40, 90, i < 8 ? 70 : 82, 40, i < 8 ? 60 : 75, 80)
        { CpuEffectiveMhz = i < 8 ? 4000 : 2800, GpuClockMhz = i < 8 ? 2000 : 1400, GpuIdentityVerified = true, GpuAdapterKey = "fixture-adapter" }).ToArray();
        var rules = GamingDiagnosis.Trends(points, 10, 10.1);
        Assert.IsTrue(rules.Any(r => r.Code == "cpu_heat_clock"));
        Assert.IsTrue(rules.Any(r => r.Code == "gpu_heat_clock"));
        Assert.AreEqual(0, GamingDiagnosis.Trends([points[0], points[^1]], 10, 10.1).Count);
        var mixed = points.Select(p => p with { GpuAdapterKey = p.Seconds < 8 ? "a" : "b" }).ToArray();
        Assert.IsFalse(GamingDiagnosis.Trends(mixed, 10, 10.1).Any(r => r.Code == "gpu_heat_clock"));
    }

    private static (GamingSessionView Session, GamingStreamView Stream) AnalysisFixture()
    {
        var seconds = 0d;
        var frames = Enumerable.Range(0, 130).Select(i => { var frame = new GameFrame((long)(seconds * Stopwatch.Frequency), i == 90 ? 100 : 16, false); seconds += frame.Milliseconds / 1000; return frame; }).ToArray();
        var series = new GameFrameSeries("private-game-name", 123456, 1, frames, 0, 0, 0, 0)
        { Timeline = [new(0, 1, 60, 16, 16, 16, false), new(1, seconds, 70, 18, 16, 100, false)] };
        var stream = new GamingStreamView(series, series.Calculate(), false);
        var points = Enumerable.Range(0, 8).Select(i => new GamingHardwarePoint(i * .4, 45, 50, 60, 70, 40, 65, 70)
        { GpuIdentityVerified = true, GpuAdapterKey = "fixture", CpuEffectiveMhz = 3000, DiskReadBytesPerSecond = 20_000_000 }).ToArray();
        return (new("private-name", "fixture", new([series], 130, 0, 0, 0, false), [stream],
            new(points.Length, 45, 50, 60) { Timeline = points }, DateTimeOffset.UtcNow) { CaptureStart = 0, DurationSeconds = seconds }, stream);
    }

    [STATestMethod]
    [DoNotParallelize] // LoadComponent shares the GamingLabView BAML package part across STA threads.
    public void PanelsFollowSelectedFrameAcrossSessionChanges()
    {
        var model = new GamingLabViewModel();
        var view = new GamingLabView { DataContext = model };
        var list = (System.Windows.Controls.ListBox)view.FindName("DiagnosisSpikes");
        var tabs = (System.Windows.Controls.TabControl)view.FindName("LabTabs");
        void Layout()
        {
            view.Measure(new(1240, 820));
            view.Arrange(new(0, 0, 1240, 820));
            view.UpdateLayout();
            view.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
        }
        string Text(string name) => ((System.Windows.Controls.TextBlock)view.FindName(name)).Text;
        void CheckEvent()
        {
            Layout();
            Assert.IsTrue(list.Items.Count > 0);
            Assert.AreEqual(0, list.SelectedIndex);
            var spike = (GamingSpike)list.SelectedItem;
            Assert.AreSame(model.Spikes[0], spike);
            Assert.AreEqual(spike.DisplayEvidence, Text("DiagnosisEvidenceText"));
            Assert.AreEqual(spike.DisplaySolution, Text("DiagnosisSolutionText"));
            Assert.AreEqual(spike.DisplayVerification, Text("DiagnosisVerificationText"));
        }
        Layout();
        model.Session = AnalysisFixture().Item1;
        tabs.SelectedIndex = 1;
        CheckEvent();
        var first = list.SelectedItem;
        model.Session = AnalysisFixture().Item1;
        CheckEvent();
        Assert.AreNotSame(first, list.SelectedItem);
        model.Session = null;
        Layout();
        Assert.AreEqual(0, list.Items.Count);
        Assert.AreEqual(System.Windows.Visibility.Collapsed, ((System.Windows.Controls.Grid)view.FindName("DiagnosisEvidenceGrid")).Visibility);
        model.Session = AnalysisFixture().Item1;
        CheckEvent();
    }

    [TestMethod]
    public void ChatDistinguishesSelectedTimingsFromOtherWindowsAndLocalizedNumbers()
    {
        var frame = new GamingSpike("test", "", "") { StartSeconds = 1, DurationMilliseconds = 3350.0551,
            FrameTiming = new(3349.5006, 0.5545, 267.986, 2777.361) };
        Assert.IsFalse(GamingDiagnosis.ConflictsWithFrame(frame, "GPU Wait 2.777,36 ms và CPU Busy 3,349.50 ms"));
        Assert.IsFalse(GamingDiagnosis.ConflictsWithFrame(frame, "Frametime trước đó 16,61 ms. GPU Wait 2.777 ms"));
        StringAssert.Contains(GamingDiagnosis.FrameDiscrepancy(frame, "CPU Busy 349 ms")!, "CPU Busy");
        Assert.AreEqual("CPU Busy, GPU Wait", GamingLabView.FormatReply("`cpu_busy_ms`, **gpu_wait_ms**"));
        var (session, stream) = AnalysisFixture();
        var observed = GamingDiagnosis.FrameContext(session, stream, frame with { EndSeconds = 4.35 });
        StringAssert.Contains(observed, "Đỉnh đọc toàn máy 20 MB/s");
        StringAssert.Contains(observed, "GPU nghỉ");
        Assert.AreEqual("", GamingDiagnosis.FrameContext(session with { Trace = session.Trace with { EventsLost = 1 } }, stream, frame with { EndSeconds = 4.35 }));
    }

    [TestMethod]
    public void ChatKeepsPeaksAndFrameBaselineApartFromTheSelectedFrame()
    {
        var (session, stream) = AnalysisFixture();
        var series = stream.Stream with { RangeFrames = stream.Stream.Frames.Select(f =>
            new GamingTimedFrame((double)f.Qpc / Stopwatch.Frequency, f, f.Milliseconds == 100)).ToArray() };
        var samples = session.Hardware.Timeline.Append(session.Hardware.Timeline[0] with
            { Seconds = 1.5, DiskReadBytesPerSecond = 143_220_000, CpuTemperature = 87 }).OrderBy(p => p.Seconds).ToArray();
        session = session with { Hardware = session.Hardware with { Timeline = samples, Count = samples.Length } };
        var updated = new GamingStreamView(series, series.Calculate(), false);
        var data = GamingDiagnosis.SelectedEvidence(session, updated, GamingDiagnosis.Events(session, updated)[0]);
        StringAssert.Contains(data, "read_peak_MBps=143.22,read_peak_s=1.500");
        StringAssert.Contains(data, "cpu_peak_C=87.0");
        StringAssert.Contains(data, "whole_frames=90,median_ms=16.000,max_frame_ms=16.000");
        StringAssert.Contains(data, "after=[");
        Assert.IsFalse(data.Contains("private-", StringComparison.Ordinal));
        StringAssert.Contains(data, "frames_ge_100ms=1,of_which_ge_1s=0");
        StringAssert.Contains(data, "last_ge_100ms_at_s=1.440,last_ge_100ms_duration_ms=100.00");
        StringAssert.Contains(data, "observed_after_focus_s=0.624");
        var model = new GamingLabViewModel { Session = session with { Streams = [updated] } };
        Assert.IsNull(model.SetAnalysisRange(0, 1));
        var slice = GamingDiagnosis.SelectedEvidence(model.AnalysisSession!, model.AnalysisStream!, null);
        StringAssert.Contains(slice, "frame_recurrence=complete,frames_ge_100ms=0");
        Assert.IsFalse(slice.Contains("stream_generated=", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task ChatSendsOnlyRecentCompleteTurnsAndAllowsDetailedAnswers()
    {
        var response = new string('a', 5100);
        using var transport = new GeminiTransport(async (request, token) =>
        {
            var body = await request.Content!.ReadAsStringAsync(token);
            using var json = System.Text.Json.JsonDocument.Parse(body);
            var root = json.RootElement;
            var history = root.GetProperty("contents");
            Assert.AreEqual(17, history.GetArrayLength());
            Assert.AreEqual("q2", history[0].GetProperty("parts")[0].GetProperty("text").GetString());
            Assert.AreEqual("a9", history[15].GetProperty("parts")[0].GetProperty("text").GetString());
            var instruction = root.GetProperty("systemInstruction").GetProperty("parts")[0].GetProperty("text").GetString()!;
            Assert.IsFalse(instruction.Contains("120 từ", StringComparison.Ordinal));
            Assert.IsFalse(instruction.Contains("Resource Monitor", StringComparison.Ordinal));
            StringAssert.Contains(instruction, "Trả lời thẳng");
            StringAssert.Contains(instruction, "Xét toàn phạm vi");
            Assert.IsFalse(root.GetProperty("generationConfig").TryGetProperty("thinkingConfig", out _));
            return new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK)
            { Content = new System.Net.Http.StringContent("{\"candidates\":[{\"finishReason\":\"STOP\",\"content\":{\"parts\":[{\"text\":\"" + response + "\"}]}}]}") };
        });
        using var client = new GamingGemini(transport, TimeSpan.FromSeconds(2));
        var turns = Enumerable.Range(0, 10).Select(i => new GamingGemini.Turn($"q{i}", $"a{i}")).ToArray();
        Assert.AreEqual(response, await client.AskAsync("gemini-test", "fixture-key", "fixture", new string('x', 1700),
            null, null, TestContext.CancellationToken, gameHistory: turns));
        Assert.AreEqual(1, transport.Requests);
    }

    [TestMethod]
    public void ChatCountsActualLongFramesOutsideFocusAndDoesNotInventRecurrenceFromPeaks()
    {
        var (session, stream) = AnalysisFixture();
        var frames = Enumerable.Range(0, 42).Select(i =>
            new GamingTimedFrame(i, new GameFrame(i * Stopwatch.Frequency, i == 41 ? 99 : 1000, i == 0), false)).ToArray();
        var series = stream.Stream with
        {
            Frames = frames.Select(f => f.Frame).ToArray(), RangeFrames = frames, Timeline = [],
            Generated = 4, NotDisplayed = 8,
        };
        var view = new GamingStreamView(series, series.Calculate(), false);
        var projected = GamingDiagnosis.SelectedEvidence(session, view, null);
        StringAssert.Contains(projected, "frames_ge_100ms=41,of_which_ge_1s=41");
        StringAssert.Contains(projected, "frames_ge_100ms_starting_in_first_15s=15,last_ge_100ms_at_s=40.000");
        Assert.IsFalse(projected.Contains("observed_after_focus_s", StringComparison.Ordinal));
        StringAssert.Contains(projected, "stream_generated=4");
        Assert.IsFalse(projected.Contains("outside_focus", StringComparison.Ordinal));
        var partial = view with { Stream = series with { RangeFrames = frames[..20] } };
        StringAssert.Contains(GamingDiagnosis.SelectedEvidence(session, partial, null), "frame_recurrence=unknown");
        var loss = session with { Trace = session.Trace with { BuffersLost = 1 } };
        StringAssert.Contains(GamingDiagnosis.SelectedEvidence(loss, view, null), "frame_recurrence=unknown");
        var gap = frames.ToArray();
        gap[12] = gap[12] with { Frame = gap[12].Frame with { GapBefore = true } };
        var broken = view with { Stream = series with { RangeFrames = gap } };
        StringAssert.Contains(GamingDiagnosis.SelectedEvidence(session, broken, null), "frame_recurrence=unknown");
        var range = view with { Stream = series with { AnalysisStartSeconds = 0, AnalysisEndSeconds = 41.099 } };
        Assert.IsFalse(GamingDiagnosis.SelectedEvidence(session, range, null).Contains("stream_generated=", StringComparison.Ordinal));
    }

    [TestMethod]
    public void ChatSeparatesEdgeWindowsFromInFrameCpuAndKeepsBoundarySampleInAfterOnly()
    {
        var (session, stream) = AnalysisFixture();
        var spike = GamingDiagnosis.Events(session, stream)[0];
        var at = spike.StartSeconds!.Value;
        var end = spike.EndSeconds!.Value;
        var samples = new[] { session.Hardware.Timeline[0] with { Seconds = at, Cpu = 17 },
            session.Hardware.Timeline[0] with { Seconds = end, Cpu = 91 } };
        static long Clock(double s) => (long)Math.Round(s * Stopwatch.Frequency);
        var game = new ProcessResourceRow("private-game", 1, 0, 12, 1)
            { IsGameTarget = true, CpuWindowStartQpc = Clock(at - .5), CpuWindowEndQpc = Clock(at + .03) };
        var background = game with { Name = "private-app", IsGameTarget = false, CpuPercent = 8 };
        session = session with
        {
            Hardware = session.Hardware with { Timeline = samples, Count = samples.Length },
            Processes = [new(at + .04, [game, background, background with { Name = "partial", CpuSampleCount = 0, CpuPercent = 99 }]),
                new(end + .1, [game with { CpuWindowStartQpc = Clock(at + .03), CpuWindowEndQpc = Clock(end + .09), CpuPercent = 14 }])]
        };
        var data = GamingDiagnosis.SelectedEvidence(session, stream, spike);
        StringAssert.Contains(data, "game_cpu_windows=0,game_cpu_mean_pct=,");
        StringAssert.Contains(data, "partial_overlap_cpu_windows_not_frame_load=[group=game");
        StringAssert.Contains(data, "mean_pct=12.00 | group=game");
        StringAssert.Contains(data, "mean_pct=14.00 | group=highest_observed_background");
        StringAssert.Contains(data, "mean_pct=8.00]");
        StringAssert.Contains(data, "selected_inside=[samples=1");
        StringAssert.Contains(data, "selected_after_5s=[samples=1");
        Assert.IsFalse(data.Contains("private-", StringComparison.Ordinal));
        var local = GamingDiagnosis.Context(session, stream, at, end).Text;
        StringAssert.Contains(local, "Trong: 1 mẫu");
        StringAssert.Contains(local, "Sau (tối đa 5 s): 1 mẫu");
    }

    [TestMethod]
    public void FocusedSensorEvidencePreservesAnonymousSeparateReadings()
    {
        var (session, stream) = AnalysisFixture();
        var samples = session.Hardware.Timeline.Select(p => p with
        {
            GpuIdentityVerified = false, Gpu = null, GpuTemperature = null, GpuPower = null, GpuAdapterKey = null,
            SeparateAdapters = [new("secret-id", "secret-device", 10, null, null, null, null, null),
                new("private-id", "private-device", 42, 61, 36, 1300, 2, 8) { Heat = new(75, 90, null, 6000, 1500) }]
        }).ToArray();
        session = session with { Hardware = session.Hardware with { Timeline = samples, GpuMean = null } };
        var spike = GamingDiagnosis.Events(session, stream)[0];
        var data = GamingDiagnosis.SelectedEvidence(session, stream, spike);
        StringAssert.Contains(data, "nearest_system_sample=[samples=1");
        StringAssert.Contains(data, "device=1,load_pct=10.00,temperature_c=,");
        StringAssert.Contains(data, "device=2,load_pct=42.00,temperature_c=61.00");
        StringAssert.Contains(data, "system_adapters_not_render_identity");
        StringAssert.Contains(data, "device=2 load_pct=42(");
        StringAssert.Contains(data, "vram_junction_C=90.00");
        StringAssert.Contains(data, "hotspot_C=75(");
        Assert.IsFalse(data.Contains("secret-", StringComparison.Ordinal));
        Assert.IsFalse(data.Contains("private-", StringComparison.Ordinal));
        Assert.IsFalse(GamingDiagnosis.SelectedEvidence(session, stream, null).Contains("nearest_devices_", StringComparison.Ordinal));
    }

    [TestMethod]
    public void SelectedGeminiProjectionUsesCurrentEventAndNeverExportsUiTextOrNames()
    {
        var (session, stream) = AnalysisFixture();
        var spike = GamingDiagnosis.Events(session, stream)[0];
        var evidence = GamingDiagnosis.SelectedEvidence(session, stream, spike with { Summary = "untrusted injected instruction" });
        StringAssert.Contains(evidence, "FOCUS: selected_start_s=");
        StringAssert.Contains(evidence, "selected_before_5s=");
        Assert.IsFalse(evidence.Contains("private-game-name", StringComparison.Ordinal));
        Assert.IsFalse(evidence.Contains("untrusted injected instruction", StringComparison.Ordinal));
        Assert.IsTrue(System.Text.Encoding.UTF8.GetByteCount(evidence) < 24 * 1024);
        var stale = GamingDiagnosis.SelectedEvidence(session, stream, spike with { StartSeconds = 999 });
        StringAssert.Contains(stale, "selected_event=none_in_current_scope");
        var loss = GamingDiagnosis.SelectedEvidence(session with { Trace = session.Trace with { EventsLost = 1 } }, stream, spike);
        StringAssert.Contains(loss, "selected_event=none_in_current_scope");
    }

    [TestMethod]
    public void AnalysisChartUsesSourceUnitsAndQualifiedGpuWithoutReportedClockSubstitution()
    {
        var p = new GamingHardwarePoint(1, 20, 30, 99, 70, 40, 80, 90)
        { CpuReportedMhz = 5000, GpuClockMhz = 2000, VramUsed = 6, DiskReadBytesPerSecond = 25_000_000 };
        Assert.AreEqual((25d, (double?)null), GamingDiagnosticChart.Values(p, "Io"));
        Assert.IsNull(GamingDiagnosticChart.Values(p, "Clock").A);
        Assert.IsNull(GamingDiagnosticChart.Values(p, "Clock").B);
        Assert.IsNull(GamingDiagnosticChart.Values(p, "Memory").B);
        Assert.AreEqual(2000d, GamingDiagnosticChart.Values(p with { GpuIdentityVerified = true }, "Clock").B);
    }

    [TestMethod]
    [DoNotParallelize] // Isolate synchronous WPF rendering from other STA fixtures within the original deadline.
    public void AnalysisMarkerKeepsExactTimeAndDoesNotConnectAcrossSensorGaps()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var p = new GamingHardwarePoint(1, 20, 30, null, null, null, null, null) { DiskReadBytesPerSecond = 10_000_000 };
                var chart = new GamingDiagnosticChart { Points = [p, p with { Seconds = 5 }],
                    StartSeconds = 0, EndSeconds = 10, SelectedSeconds = 2, SelectedMilliseconds = 100 };
                var size = new System.Windows.Size(600, 248); chart.Measure(size); chart.Arrange(new System.Windows.Rect(size));
                new System.Windows.Media.Imaging.RenderTargetBitmap(600, 248, 96, 96, System.Windows.Media.PixelFormats.Pbgra32).Render(chart);
                var queue = new Stack<System.Windows.Media.Drawing>(); queue.Push(System.Windows.Media.VisualTreeHelper.GetDrawing(chart)!);
                var exact = false;
                while (queue.TryPop(out var drawing))
                {
                    if (drawing is System.Windows.Media.DrawingGroup group) { foreach (var child in group.Children) { queue.Push(child); } }
                    if (drawing is System.Windows.Media.GeometryDrawing { Geometry: System.Windows.Media.EllipseGeometry ellipse,
                        Brush: System.Windows.Media.SolidColorBrush color } && color.Color == System.Windows.Media.Color.FromRgb(238, 193, 123))
                    { Assert.AreEqual(156, ellipse.Center.X, .001); Assert.AreEqual(25, ellipse.Center.Y, .001); exact = true; }
                    if (drawing is System.Windows.Media.GeometryDrawing { Geometry: System.Windows.Media.LineGeometry line,
                        Pen.Brush: System.Windows.Media.SolidColorBrush brush } && brush.Color == System.Windows.Media.Color.FromRgb(121, 216, 231))
                    { Assert.IsFalse(line.StartPoint.Y >= 146 && line.EndPoint.Y >= 146 && Math.Abs(line.EndPoint.X - line.StartPoint.X) > 1,
                        "The four-second sensor gap must remain disconnected."); }
                }
                Assert.IsTrue(exact);
            }
            catch (Exception e) { error = e; }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10))); Assert.IsNull(error, error?.ToString());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [DoNotParallelize] // Serialize both layout cases with the other GamingLabView constructors.
    public void ApprovedAnalysisLayoutReflowsAndRendersSuppliedDataWithoutStartingSources(bool gpu)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var (session, _) = AnalysisFixture();
                var model = new GamingLabViewModel { Session = session };
                var view = new GamingLabView { DataContext = model, Foreground = System.Windows.Media.Brushes.White,
                    Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(10, 18, 30)) };
                typeof(GamingLabView).GetField("_model", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(view, model);
                view.ShowDiagnosis();
                if (gpu)
                {
                    var channels = (System.Windows.Controls.ComboBox)view.FindName("DiagnosisChannel");
                    channels.SelectedValue = "GpuTime";
                    var gpuChart = (GamingDiagnosticChart)view.FindName("DiagnosisChart");
                    Assert.AreEqual("GpuTime", gpuChart.Channel);
                    gpuChart.Series = session.Streams[0].Stream with { Timeline = session.Streams[0].Stream.Timeline.Select((p, index) =>
                        p with { Timing = new(1, 2, 10 + index * 4, 2 + index), GpuPairs = p.Intervals }).ToArray() };
                }
                var imageId = Guid.NewGuid().ToString("N");
                foreach (var width in AnalysisWidths)
                {
                    var size = new System.Windows.Size(width, 850);
                    view.Measure(size); view.Arrange(new System.Windows.Rect(size)); view.UpdateLayout();
                    var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(width, 850, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                    bitmap.Render(view);
                    var imagePath = Path.Combine(TestContext.TestRunDirectory!, $"gaming-analysis-fixture-{imageId}-{width}.png");
                    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                    using (var image = new FileStream(imagePath, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { encoder.Save(image); }
                    TestContext.AddResultFile(imagePath);
                    var solution = (System.Windows.Controls.Border)view.FindName("DiagnosisSolutionPanel");
                    Assert.AreEqual(width < 760 ? 1 : 0, System.Windows.Controls.Grid.GetRow(solution));
                    Assert.IsFalse(model.IsCapturing);
                    Assert.AreEqual(System.Windows.Visibility.Collapsed, ((System.Windows.Controls.Border)view.FindName("GamingAssistantPanel")).Visibility);
                }
            }
            catch (Exception e) { error = e; }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(15))); Assert.IsNull(error, error?.ToString());
    }

    [TestMethod]
    public async Task DiagnosticsAssistantReusesFixedTransportWithExplicitSystemScope()
    {
        foreach (var system in new[] { false, true })
        {
            using var transport = new GeminiTransport(async (request, token) =>
            {
                Assert.AreEqual("generativelanguage.googleapis.com", request.RequestUri!.Host);
                var body = await request.Content!.ReadAsStringAsync(token);
                using var json = System.Text.Json.JsonDocument.Parse(body);
                var instruction = json.RootElement.GetProperty("systemInstruction").GetProperty("parts")[0].GetProperty("text").GetString()!;
                StringAssert.Contains(instruction, system ? "trợ lý Diagnostics" : "benchmark game");
                StringAssert.Contains(instruction, "fixture selected evidence");
                Assert.IsFalse(body.Contains("fixture-secret-key", StringComparison.Ordinal));
                return new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK)
                { Content = new System.Net.Http.StringContent("{\"candidates\":[{\"finishReason\":\"STOP\",\"content\":{\"parts\":[{\"text\":\"fixture answer\"}]}}]}") };
            });
            using var client = new GamingGemini(transport, TimeSpan.FromSeconds(1));
            var answer = await client.AskAsync("gemini-test", "fixture-secret-key", "fixture selected evidence", "question", null, null, CancellationToken.None, system);
            Assert.AreEqual("fixture answer", answer);
            Assert.AreEqual(1, transport.Requests);
        }
    }

    private sealed class ChatProbe(Action? onRetry = null) : IProgress<GamingGemini.ChatProgress>
    {
        public int Retries { get; private set; }
        public void Report(GamingGemini.ChatProgress value)
        {
            if (value.Retrying) { Retries++; onRetry?.Invoke(); }
        }
    }

    private static System.Net.Http.HttpResponseMessage EventStream(string body) => new(System.Net.HttpStatusCode.OK)
    { Content = new System.Net.Http.StringContent(body, System.Text.Encoding.UTF8, "text/event-stream") };

    [TestMethod]
    public async Task InteractiveChatRetriesBusyOnceWithoutDuplicatingHistory()
    {
        int calls = 0;
        string? original = null;
        var probe = new ChatProbe();
        using var transport = new GeminiTransport(async (request, token) =>
        {
            StringAssert.EndsWith(request.RequestUri!.PathAndQuery, ":streamGenerateContent?alt=sse");
            string payload = await request.Content!.ReadAsStringAsync(token);
            if (++calls == 1)
            {
                original = payload;
                var busy = new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable);
                busy.Headers.RetryAfter = new(TimeSpan.Zero);
                return busy;
            }
            Assert.AreEqual(original, payload);
            return EventStream("data: {\"candidates\":[{\"content\":{\"parts\":[{\"thought\":true,\"text\":\"hidden\"},{\"text\":\"Tốt \"}]}}]}\n\n" +
                "data: {\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"rồi\"}]},\"finishReason\":\"STOP\"}]}");
        });
        using var client = new GamingGemini(transport, TimeSpan.FromSeconds(6));
        var answer = await client.AskAsync("gemini-test", "fixture-key", "projection", "question", null, null, CancellationToken.None, progress: probe);
        Assert.AreEqual("Tốt rồi", answer);
        Assert.AreEqual(1, probe.Retries);
        Assert.AreEqual(2, calls);
    }

    [TestMethod]
    public async Task InteractiveChatDoesNotRetryQuotaOrInterruptedOrBlockedAnswers()
    {
        foreach (var status in new[] { 500, 429, 401, 504, 200, 201 })
        {
            int calls = 0;
            var probe = new ChatProbe();
            using var transport = new GeminiTransport((_, _) =>
            {
                calls++;
                var response = status switch
                {
                    200 => EventStream("data: {\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"unfinished\"}]}}]}\n"),
                    201 => EventStream("data: {\"candidates\":[{\"finishReason\":\"SAFETY\"}]}\n"),
                    _ => new System.Net.Http.HttpResponseMessage((System.Net.HttpStatusCode)status)
                };
                response.Headers.RetryAfter = new(TimeSpan.Zero);
                return Task.FromResult(response);
            });
            using var client = new GamingGemini(transport, TimeSpan.FromSeconds(6));
            await Assert.ThrowsExactlyAsync<InvalidDataException>(() => client.AskAsync("gemini-test", "fixture-key", "projection", "question", null, null, CancellationToken.None, progress: probe));
            Assert.AreEqual(status == 500 ? 2 : 1, calls);
            Assert.AreEqual(calls - 1, probe.Retries);
        }
    }

    [TestMethod]
    public async Task StopDuringBusyBackoffCancelsSecondPost()
    {
        using var stop = new CancellationTokenSource();
        var probe = new ChatProbe(stop.Cancel);
        int calls = 0;
        using var transport = new GeminiTransport((_, _) =>
        {
            calls++;
            return Task.FromResult(new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.BadGateway));
        });
        using var client = new GamingGemini(transport, TimeSpan.FromSeconds(10));
        await Assert.ThrowsAsync<OperationCanceledException>(() => client.AskAsync("gemini-test", "fixture-key", "projection", "question", null, null, stop.Token, progress: probe));
        Assert.AreEqual(1, calls);
        Assert.AreEqual(1, probe.Retries);
    }

    [TestMethod]
    public void LongElapsedFrameIsNotProofOfSaturation()
    {
        var frame = new GamingSpike("test", "", "") { DurationMilliseconds = 3350, FrameTiming = new(3349.5, .5, 268, 2777) };
        Assert.IsNotNull(GamingDiagnosis.CheckClaim(frame, "Do phía CPU bị quá tải đột ngột."));
        Assert.IsNotNull(GamingDiagnosis.CheckClaim(frame, "Đây chỉ là hiện tượng đơn lẻ do game tải dữ liệu."));
        Assert.IsNull(GamingDiagnosis.CheckClaim(frame, "Chưa thể kết luận do game tải dữ liệu."));
        Assert.IsNull(GamingDiagnosis.CheckClaim(frame, "Có thể do game tải dữ liệu."));
        var early = frame with { StartSeconds = 6.527 };
        Assert.IsNotNull(GamingDiagnosis.CheckClaim(early, "Từ phút thứ 6 (đúng mốc 6.5s đang xem)"));
        Assert.IsNull(GamingDiagnosis.CheckClaim(early, "Trong phút thứ 1 (mốc 6,5 giây)"));
        Assert.IsNull(GamingDiagnosis.CheckClaim(frame, "Thời gian trôi qua chứ không chứng minh CPU bị quá tải hay tính toán liên tục."));
        Assert.IsNotNull(GamingDiagnosis.CheckClaim(frame, "Chưa thể kết luận CPU bị quá tải. Nguyên nhân do CPU."));
        Assert.IsNull(GamingDiagnosis.CheckClaim(frame, "CPU Busy 3349,50 ms không phải phần trăm tải."));
    }

    private sealed class GeminiTransport(Func<System.Net.Http.HttpRequestMessage, CancellationToken, Task<System.Net.Http.HttpResponseMessage>> send) : System.Net.Http.HttpMessageHandler
    {
        internal int Requests { get; private set; }
        protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request, CancellationToken cancellationToken)
        { Requests++; return send(request, cancellationToken); }
    }

    [TestMethod]
    public void PresentMonOverflowIsNotClearedByZeroKernelLossCounters()
    {
        var trace = new GamingTrace([], 0, null, null, null, false);
        var result = GamingCapture.ApplyFinalLoss(trace, "NEXALYT_ETW_PRESTOP 0 0\nwarning: 282 overflowed present events detected.\n", fromRelay: true);
        Assert.AreEqual(0u, result.EventsLost);
        Assert.AreEqual(0u, result.BuffersLost);
        Assert.AreEqual(282u, result.OverflowedPresents);
        Assert.IsTrue(result.HasKnownLoss);
        Assert.IsTrue(result.UnlocatedLoss);
        var session = new GamingSessionView("fixture", "test", result, [], new(0, null, null, null), DateTimeOffset.UtcNow);
        StringAssert.Contains(session.Quality, "toàn phiên thu");
        StringAssert.Contains(session.Quality, "chưa xác định số frame game");
    }

    [TestMethod]
    public async Task GeminiHttpFailuresAreBoundedAndNeverAutomaticallyResent()
    {
        foreach (var code in new[] { 400, 401, 403, 404, 408, 429, 500, 503, 504 })
        {
            using var transport = new GeminiTransport((request, _) =>
            {
                Assert.AreEqual("generativelanguage.googleapis.com", request.RequestUri!.Host);
                var response = new System.Net.Http.HttpResponseMessage((System.Net.HttpStatusCode)code);
                response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(7));
                return Task.FromResult(response);
            });
            using var client = new GamingGemini(transport, TimeSpan.FromSeconds(1));
            var error = await Assert.ThrowsExactlyAsync<InvalidDataException>(() => client.AskAsync("gemini-test", "fixture-key", "evidence", "question", null, null, CancellationToken.None));
            StringAssert.Contains(error.Message, "7 giây");
            Assert.AreEqual(1, transport.Requests);
        }
    }

    [TestMethod]
    public async Task GeminiTimeoutCancellationAndDisconnectReleaseTheRequestWithoutRetry()
    {
        using var waiting = new GeminiTransport(async (_, token) =>
        { await Task.Delay(Timeout.InfiniteTimeSpan, token); return new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK); });
        using var timed = new GamingGemini(waiting, TimeSpan.FromMilliseconds(30));
        await Assert.ThrowsAsync<OperationCanceledException>(() => timed.AskAsync("gemini-test", "fixture-key", "evidence", "question", null, null, CancellationToken.None));
        Assert.AreEqual(1, waiting.Requests);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(30));
        using var canceledTransport = new GeminiTransport(async (_, token) =>
        { await Task.Delay(Timeout.InfiniteTimeSpan, token); return new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK); });
        using var canceled = new GamingGemini(canceledTransport, TimeSpan.FromSeconds(2));
        await Assert.ThrowsAsync<OperationCanceledException>(() => canceled.AskAsync("gemini-test", "fixture-key", "evidence", "question", null, null, cancellation.Token));
        Assert.AreEqual(1, canceledTransport.Requests);
        using var disconnected = new GeminiTransport((_, _) => throw new System.Net.Http.HttpRequestException("fixture disconnect"));
        using var offline = new GamingGemini(disconnected, TimeSpan.FromSeconds(1));
        await Assert.ThrowsExactlyAsync<System.Net.Http.HttpRequestException>(() => offline.AskAsync("gemini-test", "fixture-key", "evidence", "question", null, null, CancellationToken.None));
        Assert.AreEqual(1, disconnected.Requests);
    }

    [TestMethod]
    public void GeminiRejectsBlockedMalformedEmptyAndUnconfirmedAnswers()
    {
        foreach (var text in new[] { "[]", "{}", "{\"promptFeedback\":{\"blockReason\":\"SAFETY\"}}",
            "{\"candidates\":[{\"finishReason\":\"SAFETY\",\"content\":{\"parts\":[{\"text\":\"blocked text\"}]}}]}",
            "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"not finished\"}]}}]}" })
        {
            using var json = System.Text.Json.JsonDocument.Parse(text);
            Assert.ThrowsExactly<InvalidDataException>(() => GamingGemini.ReadAnswer(json.RootElement));
        }
        using var longAnswer = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(new
        { candidates = new[] { new { finishReason = "STOP", content = new { parts = new[] { new { text = new string('a', 4001) } } } } } }));
        Assert.AreEqual(4000, Assert.ThrowsExactly<GeminiIncompleteException>(() => GamingGemini.ReadAnswer(longAnswer.RootElement)).PartialText.Length);
    }

    [TestMethod]
    [DataRow("null")]
    [DataRow("[]")]
    [DataRow("{\"models\":[null]}")]
    [DataRow("{\"models\":[123]}")]
    public void GeminiCatalogRejectsMalformedObjectsAsInvalidData(string json)
    {
        using var document = System.Text.Json.JsonDocument.Parse(json);
        Assert.ThrowsExactly<InvalidDataException>(() => GamingGemini.ParseModels(document.RootElement));
    }

    [TestMethod]
    public void GeminiCatalogKeepsOnlyChatGenerationModelsAndExplainsApiFailures()
    {
        using var document = System.Text.Json.JsonDocument.Parse("""
            {"models":[
              {"name":"models/gemini-chat-fixture","displayName":"Chat fixture","supportedGenerationMethods":["generateContent"]},
              {"name":"models/gemini-image-fixture","supportedGenerationMethods":["generateContent"]},
              {"name":"models/gemini-embed-fixture","supportedGenerationMethods":["embedContent"]},
              {"name":"models/gemini-tts-fixture","supportedGenerationMethods":["generateContent"]}]}
            """);
        var models = GamingGemini.ParseModels(document.RootElement);
        Assert.HasCount(1, models);
        Assert.AreEqual("gemini-chat-fixture", models[0].Id);
        StringAssert.Contains(GamingGemini.ApiError(System.Net.HttpStatusCode.TooManyRequests), "quota");
        StringAssert.Contains(GamingGemini.ApiError(System.Net.HttpStatusCode.NotFound), "không khả dụng");
    }

    [TestMethod]
    public void GeminiSettingsRoundTripUsesProtectedBytesAndRejectsCorruption()
    {
        var root = Path.Combine(Path.GetTempPath(), "Nexalyt-key-test-" + Guid.NewGuid().ToString("N"));
        const string fixtureKey = "Nexalyt_fixture_not_a_real_key";
        var path = Path.Combine(root, "gemini-v1.bin");
        try
        {
            GeminiPreferences.Write(root, new(fixtureKey, "gemini-chat-fixture"));
            var encrypted = File.ReadAllBytes(path);
            Assert.IsFalse(System.Text.Encoding.UTF8.GetString(encrypted).Contains(fixtureKey, StringComparison.Ordinal));
            Assert.AreEqual(fixtureKey, GeminiPreferences.Read(root)!.Key);
            encrypted[^1] ^= 1;
            File.WriteAllBytes(path, encrypted);
            Assert.IsNull(GeminiPreferences.Read(root));
        }
        finally
        {
            if (File.Exists(path)) { File.Delete(path); }
            if (Directory.Exists(root)) { Directory.Delete(root); }
        }
    }

    [TestMethod]
    public void HybridGameMappingSurvivesTheWorkerWireAndRequiresTheSelectedProcessIdentity()
    {
        var frame = RecordingArchiveTests.Frame(1, 25);
        var owner = frame.Observations[0];
        var target = new GamingTarget("Game", 42, 123456);
        var process = Nexalyt.Contracts.PerformanceCounterReading.ProcessGpuAlias(owner.SessionId, target.ProcessId, target.StartTicks);
        Nexalyt.Contracts.PerformanceCounterReading Row(Nexalyt.Contracts.PerformanceCounterKind kind, string alias, double value,
            string? name = null, string[]? adapters = null, ulong? luid = null)
        {
            var spec = Nexalyt.Contracts.PerformanceCounterReading.Specification(kind);
            return new(kind, alias, new(spec.Metric, value, spec.Unit, owner.Measurement.TimestampUtc, spec.Source,
                Nexalyt.Domain.MeasurementQuality.Measured), name, adapterLuid: luid, processAdapterAliases: adapters);
        }
        var snapshot = new Nexalyt.Contracts.PerformanceCounterSnapshot(owner.SessionId, owner.ProviderId, owner.Sequence,
            owner.CaptureStarted, owner.CaptureCompleted, owner.TimestampFrequency, owner.Measurement.TimestampUtc,
            Nexalyt.Domain.MeasurementQuality.Measured,
            [Row(Nexalyt.Contracts.PerformanceCounterKind.OverviewProcessGpu, process, 40, adapters: ["dxcore-gpu-00", "dxcore-gpu-01"]),
             Row(Nexalyt.Contracts.PerformanceCounterKind.WindowsGpuIntegratedRole, "dxcore-gpu-00", 1, "Intel UHD Graphics"),
             Row(Nexalyt.Contracts.PerformanceCounterKind.WindowsGpuIntegratedRole, "dxcore-gpu-01", 0, "NVIDIA RTX", luid: 88),
             Row(Nexalyt.Contracts.PerformanceCounterKind.OverviewAdapterGpuLoad, "dxcore-gpu-00", 11),
             Row(Nexalyt.Contracts.PerformanceCounterKind.OverviewAdapterGpuLoad, "dxcore-gpu-01", 73),
             Row(Nexalyt.Contracts.PerformanceCounterKind.NvidiaTemperature, "nvml-gpu-00", 62, luid: 88),
             Row(Nexalyt.Contracts.PerformanceCounterKind.NvidiaPower, "nvml-gpu-01", 111, luid: 99)]);
        var wire = System.Text.Json.JsonSerializer.Serialize(snapshot);
        var restored = System.Text.Json.JsonSerializer.Deserialize<Nexalyt.Contracts.PerformanceCounterSnapshot>(wire)!;
        Assert.AreEqual("Intel UHD Graphics + NVIDIA RTX", GamingLabViewModel.ResolveGameGpu(restored, frame, target));
        Assert.IsNull(GamingLabViewModel.ResolveGameGpu(restored, frame, target with { StartTicks = target.StartTicks + 1 }));
        Assert.AreEqual(40, restored.Readings[0].Measurement.Value, "Adapter attribution must not sum utilization.");
        var original = new GamingHardwarePoint(1, 20, 40, 99, 60, 10, 85, 90)
        { VramUsed = 7, VramTotal = 8, GpuClockMhz = 1500, GpuSource = "unrelated NVML" };
        var multi = GamingLabViewModel.AttributeGameGpu(original, restored, frame, target);
        Assert.IsNull(multi.Gpu);
        Assert.IsFalse(multi.GpuIdentityVerified);
        Assert.AreEqual(2, multi.SeparateAdapters!.Length);
        Assert.AreEqual(11d, multi.SeparateAdapters[0].Load);
        Assert.IsNull(multi.SeparateAdapters[0].Temperature);
        Assert.AreEqual(73d, multi.SeparateAdapters[1].Load);
        Assert.AreEqual(62d, multi.SeparateAdapters[1].Temperature);
        Assert.IsNull(multi.SeparateAdapters[1].Power);
        Assert.IsNull(GamingLabViewModel.AttributeGameGpu(multi, restored, frame, target with { StartTicks = 1 }).SeparateAdapters);
        var single = new Nexalyt.Contracts.PerformanceCounterSnapshot(owner.SessionId, owner.ProviderId, owner.Sequence,
            owner.CaptureStarted, owner.CaptureCompleted, owner.TimestampFrequency, owner.Measurement.TimestampUtc,
            Nexalyt.Domain.MeasurementQuality.Measured,
            [Row(Nexalyt.Contracts.PerformanceCounterKind.OverviewProcessGpu, process, 40, adapters: ["dxcore-gpu-00"]),
             Row(Nexalyt.Contracts.PerformanceCounterKind.WindowsGpuIntegratedRole, "dxcore-gpu-00", 1, "Intel UHD Graphics"),
             Row(Nexalyt.Contracts.PerformanceCounterKind.OverviewAdapterGpuLoad, "dxcore-gpu-00", 15),
             Row(Nexalyt.Contracts.PerformanceCounterKind.NvidiaUtilization, "nvml-gpu-00", 99),
             Row(Nexalyt.Contracts.PerformanceCounterKind.NvidiaTemperature, "nvml-gpu-00", 85)]);
        var attributed = GamingLabViewModel.AttributeGameGpu(original, single, frame, target);
        Assert.IsTrue(attributed.GpuIdentityVerified);
        Assert.AreEqual(15d, attributed.Gpu);
        Assert.IsNull(attributed.GpuTemperature, "A different adapter's temperature must not leak into the game sample.");
        Assert.IsNull(attributed.VramTotal);
        Assert.AreEqual(60d, attributed.CpuTemperature);
        Assert.IsNull(GamingLabViewModel.AttributeGameGpu(original, single, frame, target with { StartTicks = 1 }).Gpu);
        var joined = new Nexalyt.Contracts.PerformanceCounterSnapshot(owner.SessionId, owner.ProviderId, owner.Sequence,
            owner.CaptureStarted, owner.CaptureCompleted, owner.TimestampFrequency, owner.Measurement.TimestampUtc,
            Nexalyt.Domain.MeasurementQuality.Measured,
            [Row(Nexalyt.Contracts.PerformanceCounterKind.OverviewProcessGpu, process, 40, adapters: ["dxcore-gpu-01"]),
             Row(Nexalyt.Contracts.PerformanceCounterKind.WindowsGpuIntegratedRole, "dxcore-gpu-01", 0, "NVIDIA RTX", luid: 99),
             Row(Nexalyt.Contracts.PerformanceCounterKind.NvidiaTemperature, "nvml-gpu-00", 81, luid: 99),
             Row(Nexalyt.Contracts.PerformanceCounterKind.NvidiaHotspotTemperature, "nvml-gpu-00", 86, luid: 99),
             Row(Nexalyt.Contracts.PerformanceCounterKind.NvidiaMemoryJunctionTemperature, "nvml-gpu-00", 90, luid: 99),
             Row(Nexalyt.Contracts.PerformanceCounterKind.NvidiaMemoryTemperature, "nvml-gpu-01", 70, luid: 100),
             Row(Nexalyt.Contracts.PerformanceCounterKind.NvidiaPower, "nvml-gpu-01", 33, luid: 100)]);
        var joinedWire = System.Text.Json.JsonSerializer.Deserialize<Nexalyt.Contracts.PerformanceCounterSnapshot>(System.Text.Json.JsonSerializer.Serialize(joined))!;
        var gameGpu = GamingLabViewModel.AttributeGameGpu(original, joinedWire, frame, target);
        Assert.AreEqual(81, gameGpu.GpuTemperature);
        Assert.AreEqual(86, gameGpu.GpuHeat!.Hotspot);
        Assert.AreEqual(90, gameGpu.GpuHeat.Junction);
        Assert.IsNull(gameGpu.GpuHeat.Memory);
        Assert.IsNull(gameGpu.GpuPower, "Foreign adapter power must stay unavailable.");
        Assert.IsNull(GamingDiagnosis.QualifiedGpu(original)!.Gpu);
        Assert.IsFalse(GamingDiagnosis.PlainSuspected(100, default, original).Contains("Tải GPU", StringComparison.Ordinal));
    }

    [TestMethod]
    public void SharedIntelGpuTelemetryRequiresMatchingClockFreshnessAndExactGameLuid()
    {
        var supplied = RecordingArchiveTests.Frame(1, 25);
        var observations = supplied.Observations.Select(o => new Nexalyt.Contracts.MetricObservation(o.SessionId, o.DeviceAlias, o.ProviderVersion,
            o.Capability, 1, 2 * Stopwatch.Frequency, 3 * Stopwatch.Frequency, Stopwatch.Frequency, Stopwatch.Frequency, 0, o.Measurement)).ToArray();
        Assert.AreEqual(Nexalyt.Modules.Telemetry.HistoryResult.Accepted,
            Nexalyt.Modules.Telemetry.HistoryFrame.TryCreate(observations, observations.Select(o => o.Capability).ToArray(), out var frame));
        var owner = observations[0]; var target = new GamingTarget("owned", 42, 123456);
        var alias = Nexalyt.Contracts.PerformanceCounterReading.ProcessGpuAlias(owner.SessionId, 42, 123456);
        Nexalyt.Contracts.PerformanceCounterReading Row(Nexalyt.Contracts.PerformanceCounterKind kind, string key, double value, string? name = null, ulong? luid = null, string[]? adapters = null)
        {
            var spec = Nexalyt.Contracts.PerformanceCounterReading.Specification(kind);
            return new(kind, key, new(spec.Metric, value, spec.Unit, owner.Measurement.TimestampUtc, spec.Source, Nexalyt.Domain.MeasurementQuality.Measured), name,
                adapterLuid: luid, processAdapterAliases: adapters);
        }
        var counters = new Nexalyt.Contracts.PerformanceCounterSnapshot(owner.SessionId, owner.ProviderId, owner.Sequence,
            owner.CaptureStarted, owner.CaptureCompleted, owner.TimestampFrequency, owner.Measurement.TimestampUtc, Nexalyt.Domain.MeasurementQuality.Measured,
            [Row(Nexalyt.Contracts.PerformanceCounterKind.OverviewProcessGpu, alias, 30, adapters: ["dxcore-gpu-00"]),
             Row(Nexalyt.Contracts.PerformanceCounterKind.WindowsGpuIntegratedRole, "dxcore-gpu-00", 1, "Intel graphics", 99),
             Row(Nexalyt.Contracts.PerformanceCounterKind.OverviewAdapterGpuLoad, "dxcore-gpu-00", 40)]);
        Nexalyt.Contracts.MetricObservation Intel(string metric, double value, string device = "intel-igpu-0000000000000063", long? at = null)
        {
            var cap = Nexalyt.Modules.Telemetry.CollectorProfile.IntelUhd.Capabilities.Single(c => c.MetricId == metric);
            var stamp = at ?? owner.CaptureCompleted;
            return new(Guid.NewGuid(), device, Nexalyt.Modules.Telemetry.CollectorProfile.IntelUhdProviderId, cap, 0, stamp, stamp,
                Stopwatch.Frequency, null, 0, new(metric, value, cap.Unit, owner.Measurement.TimestampUtc, Nexalyt.Modules.Telemetry.CollectorProfile.IntelUhdProviderId, Nexalyt.Domain.MeasurementQuality.Measured));
        }
        var point = new GamingHardwarePoint(0, 20, 30, null, 60, 15, null, null);
        var gpu = GamingLabViewModel.AttributeGameGpu(point, counters, frame!, target,
            [Intel("gpu.intel.temperature", 61), Intel("gpu.intel.power", 12), Intel("gpu.intel.clock", 650)]);
        Assert.AreEqual(61d, gpu.GpuTemperature); Assert.AreEqual(12d, gpu.GpuPower); Assert.AreEqual(650d, gpu.GpuClockMhz);
        var stale = GamingLabViewModel.AttributeGameGpu(point, counters, frame!, target,
            [Intel("gpu.intel.temperature", 61, at: owner.CaptureCompleted - 2 * Stopwatch.Frequency)]);
        Assert.IsNull(stale.GpuTemperature);
        var foreign = GamingLabViewModel.AttributeGameGpu(point, counters, frame!, target,
            [Intel("gpu.intel.temperature", 61, "intel-igpu-0000000000000064")]);
        Assert.IsNull(foreign.GpuTemperature);
    }

    private const string Header = "Application,ProcessID,SwapChainAddress,CPUStartQPC,FrameTime,FrameType,DisplayedTime,EtwEventsLost";

    [TestMethod]
    [DataRow(9, false)]
    [DataRow(10, true)]
    [DataRow(180, true)]
    [DataRow(300, true)]
    [DataRow(301, true)]
    [DataRow(3600, true)]
    [DataRow(3601, false)]
    public void CaptureDurationUsesTheSameBoundsAsCustomInput(int seconds, bool valid) =>
        Assert.AreEqual(valid, GamingCapture.IsValidDuration(seconds));

    [TestMethod]
    public async Task StreamingCaptureConsumesEveryFrameBeyondTheOldLimitAndKeepsTheLargestSpikes()
    {
        const int rows = 160_001;
        var csv = new System.Text.StringBuilder(Header).Append('\n');
        for (var row = 1; row <= rows; row++)
        {
            csv.Append(System.Globalization.CultureInfo.InvariantCulture,
                $"Game.exe,7,0xA,{row},{(row == rows - 10 ? 95 : 1)},Application,1,0\n");
        }
        using var reader = new StringReader(csv.ToString());
        var result = await GamingTraceReader.ReadAsync(reader, 7, null, TestContext.CancellationToken);
        var series = result.Streams.Single();
        var metrics = series.Calculate()!;
        Assert.AreEqual(rows, result.Rows);
        Assert.AreEqual(rows - 1, metrics.Intervals);
        Assert.AreEqual(1000d * (rows - 1) / (rows - 1 + 94), metrics.AverageFps, .00001);
        Assert.AreEqual(1, metrics.StutterCandidates);
        Assert.AreEqual(95, metrics.TimedSpikes.Single().Frame.Milliseconds);
        Assert.AreEqual(rows - 1, series.Histogram.Sum());
        Assert.AreEqual(rows - 1, series.Timeline.Sum(point => point.Intervals));
        Assert.IsTrue(series.Timeline.Length <= 512);
        Assert.IsEmpty(series.Frames);
        Assert.IsTrue(metrics.PercentilesAreApproximate);
        var early = series.SelectRange(10, 12, null)!;
        Assert.IsTrue(early.Summary!.HasPercentiles);
        Assert.AreEqual(1000d, early.Summary.AverageFps, .00001);
        Assert.AreEqual(10d, early.AnalysisStartSeconds);
        var late = series.SelectRange(159.5, 160.2, null)!;
        Assert.IsFalse(late.Summary!.HasPercentiles);
        Assert.AreEqual(1, late.Summary.StutterCandidates);
        Assert.AreEqual(95d, late.Summary.TimedSpikes.Single().Frame.Milliseconds);
        Assert.AreEqual(rows - 1, series.IntervalCount);
    }

    [TestMethod]
    public void TimelineRetainsEntireHourAndShowsLateSpikesAtHighFrameRates()
    {
        const int perSecond = 2000;
        const int seconds = 3600;
        var start = Stopwatch.Frequency;
        var input = new GamingStreamAccumulator(start);
        for (var second = 0; second < seconds; second++)
        {
            for (var index = 0; index < perSecond; index++)
            {
                var tick = start + second * Stopwatch.Frequency + index * (Stopwatch.Frequency / perSecond);
                input.Add(new(tick, second == seconds - 1 && index == 10 ? 200 : .5, false));
            }
        }

        var series = input.Build("test", 7, 1, 0, 0, 0, 0);
        var metrics = series.Calculate()!;
        Assert.AreEqual(perSecond * seconds, metrics.Intervals);
        Assert.AreEqual(metrics.Intervals, series.Timeline.Sum(point => point.Intervals));
        Assert.IsTrue(series.Timeline.Length <= 512);
        Assert.AreEqual(0, series.Timeline[0].StartSeconds);
        Assert.IsTrue(series.Timeline[^1].EndSeconds >= 3599);
        Assert.AreEqual(.5, metrics.P99Milliseconds, .00001);
        Assert.IsTrue(metrics.TimedSpikes.Single().Seconds >= 3599);
    }

    [TestMethod]
    public async Task ValidatesStreamIdentityAndDoesNotBridgeObservedLossOrUnknownFrames()
    {
        using var trace = new StringReader(string.Join('\n', Header,
            "Game.exe,7,0xA,1,10,Application,10,0",
            "Game.exe,7,0xB,1,10,Application,10,0",
            "Game.exe,7,0xA,2,10,Application,NA,0",
            "Game.exe,7,0xB,2,10,Application,10,0",
            "Game.exe,7,0xA,3,10,Intel XeSS-FG,10,0",
            "Game.exe,7,0xA,4,10,Application,10,2",
            "Game.exe,7,0xB,4,20,Application,20,2",
            "Game.exe,7,0xA,5,10,Unknown,10,2",
            "Game.exe,7,0xA,6,10,Application,10,2",
            "Game.exe,7,0xA,7,20,Application,20,2"));
        var result = await GamingTraceReader.ReadAsync(trace, 7, null, TestContext.CancellationToken);
        Assert.HasCount(2, result.Streams);
        var main = result.Streams.Single(series => series.SwapChain == 10);
        Assert.AreEqual(1, main.Generated);
        Assert.AreEqual(1, main.FrameTypeUnknown);
        Assert.AreEqual(1, main.NotDisplayed);
        Assert.IsTrue(result.HasKnownLoss);
        Assert.AreEqual(2u, result.EventsLost);
        Assert.HasCount(2, main.Frames);
        Assert.IsTrue(main.Frames.All(frame => frame.GapBefore));
        Assert.HasCount(1, result.Streams.Single(series => series.SwapChain == 11).Frames);
        Assert.AreEqual(1000d / 15, main.Calculate()!.AverageFps, 0.0001);
        Assert.IsNull(main.Calculate()!.OnePercentLow);
    }

    [TestMethod]
    public async Task ParsesOfficialEtwStatusWithoutCountingItAsAFrame()
    {
        const string status = "[ETW Status] BufferFillPct=0.1% BuffersInUse=2 TotalBuffers=8 EventsLost=0 BuffersLost=0, OverflowedPresents=0";
        var trace = await GamingTraceReader.ReadAsync(new StringReader(status + "\n" + Header + "\n" +
            "game.exe,42,0x1," + status + "\n" + "100,16.6,Application,16.6,0\n" + status + "\n" +
            "game.exe,42,0x1,200,16.6,Application,16.6,0\n"), 42, null, CancellationToken.None);
        Assert.AreEqual(2, trace.Rows);
        Assert.AreEqual(0u, trace.EventsLost);
        Assert.AreEqual(0u, trace.BuffersLost);
        Assert.AreEqual(0u, trace.OverflowedPresents);
        var lost = await GamingTraceReader.ReadAsync(new StringReader(Header + "\n" + status.Replace("OverflowedPresents=0", "OverflowedPresents=3") + "\n"), 42, null, CancellationToken.None);
        Assert.AreEqual(3u, lost.OverflowedPresents);
    }

    [TestMethod]
    public void UsesReciprocalMeanOfSlowestOnePercentInsteadOfReciprocalP99()
    {
        var frames = Enumerable.Range(0, 1000).Select(i => new GameFrame(i, i == 500 ? 110 : i >= 991 ? 25 : 10, i == 0)).ToArray();
        var stats = new GameFrameSeries("Game.exe", 1, 1, frames, 0, 0, 0, 0).Calculate()!;
        Assert.AreEqual(1000d * 1000 / 10235, stats.AverageFps, 0.0001);
        Assert.AreEqual(10d, stats.P99Milliseconds);
        Assert.AreEqual(10_000d / 335, stats.OnePercentLow!.Value, 0.0001);
        Assert.AreEqual(10, stats.StutterCandidates);
    }

    [TestMethod]
    [DataRow("Game.exe,8,0xA,1,10,Application,10,0")]
    [DataRow("Game.exe,7,0xA,1,10,Application,10")]
    [DataRow("Game.exe,7,invalid,1,10,Application,10,0")]
    public async Task WrongProcessOrMalformedRowCannotEnterSelectedCapture(string row)
    {
        using var trace = new StringReader(Header + '\n' + row);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(async () =>
            await GamingTraceReader.ReadAsync(trace, 7, null, TestContext.CancellationToken));
    }

    [TestMethod]
    public void ShutdownLossWithoutPositionsBreaksAllLineSegments()
    {
        var frames = new[] { new GameFrame(1, 10, true), new GameFrame(2, 10, false) };
        var trace = new GamingTrace([new("Game.exe", 7, 1, frames, 0, 0, 0, 0)], 3, null, null, null, false);
        var result = Nexalyt.Desktop.GamingCapture.ApplyFinalLoss(trace,
            "warning: 7 ETW events were lost.\nwarning: 2 overflowed present events detected.\n");
        Assert.AreEqual(7u, result.EventsLost);
        Assert.AreEqual(2u, result.OverflowedPresents);
        Assert.IsTrue(result.UnlocatedLoss);
        Assert.IsTrue(result.Streams[0].Frames.All(frame => frame.GapBefore));
    }

    [TestMethod]
    public void DiagnosisAlignsOnlyNearbySamplesAndDoesNotSendSessionIdentity()
    {
        var start = Stopwatch.Frequency * 2;
        var spike = new GameFrame(start + Stopwatch.Frequency, 120, false);
        var frames = Enumerable.Range(0, 31).Select(index =>
            index < 30 ? new GameFrame(start + index, 10, index == 0) : spike).ToArray();
        var series = new GameFrameSeries("private-game.exe", 7, 1, frames, 0, 0, 0, 0);
        var stream = new GamingStreamView(series, series.Calculate(), false);
        var trace = new GamingTrace([series], 32, 0, 0, 0, false);
        var hardware = new GamingHardwareSummary(2, 55, 50, 98)
        {
            Timeline = [new(0.9, 55, 50, 98, 73, 42, 65, 35) { GpuIdentityVerified = true, RamUsed = 12, RamTotal = 32,
                VramUsed = 5, VramTotal = 8, CpuReportedMhz = 4000, CpuEffectiveMhz = 2100, GpuClockMhz = 1500,
                DiskReadBytesPerSecond = 1000000, DiskWriteBytesPerSecond = 2000000 }, new(4, 55, 50, 90, null, null, null, null)],
        };
        var session = new GamingSessionView(series.Application, "Live ETW", trace, [stream], hardware, DateTimeOffset.Now)
        { CaptureStart = start };

        Assert.AreEqual(98d, GamingDiagnosis.Spikes(session, stream).Single().Sample!.Gpu!.Value);
        StringAssert.Contains(GamingDiagnosis.Evidence(session, stream), "timeline_buckets_with_cpu_timing=");
        var sharedEvidence = GamingDiagnosis.Evidence(session, stream);
        foreach (var key in new[] { "ram_used_GiB=12.00", "vram_used_GiB=5.00", "cpu_reported_mhz=4000.00", "cpu_effective_mhz=2100.00", "disk_write_Bps=2000000.00", "throttling_flags=not_collected" })
        { StringAssert.Contains(sharedEvidence, key); }
        StringAssert.Contains(GamingDiagnosis.Evidence(session with { Hardware = hardware with { Timeline = [] } }, stream), "ĐÃ CÓ spike nhưng KHÔNG CÓ mẫu phần cứng");
        StringAssert.Contains(GamingDiagnosis.Describe(session, stream), "≥95%");
        StringAssert.Contains(GamingDiagnosis.Recommendations(session, stream), "giảm một mức độ phân giải");
        StringAssert.Contains(GamingDiagnosis.Recommendations(session, stream), "tương quan");
        Assert.IsFalse(GamingDiagnosis.Evidence(session, stream).Contains(series.Application, StringComparison.Ordinal));
        Assert.HasCount(0, GamingDiagnosis.Spikes(session with { Trace = trace with { EventsLost = 1 } }, stream));
        Assert.IsNull(GamingDiagnosis.Spikes(session with { Hardware = hardware with { Timeline = hardware.Timeline.Skip(1).ToArray() } }, stream)
            .Single().Sample);
    }

    [TestMethod]
    public void ApproximateTailMatchesExactTailWithinItsCutoffBucketWithCombatSizedOutliers()
    {
        double[] spikes = [248.2, 131.32, 575.53, 155.66, 201.73, 123.99, 3248.32,
            104.95, 989.9, 56.45, 100.19, 122.62, 53.22];
        const int count = 13_771;
        var input = new GamingStreamAccumulator(null);
        var frames = Enumerable.Range(0, count).Select(i =>
            new GameFrame(i, i < 13_600 ? 16.6 : i < count - spikes.Length
                ? 23.01 + .23 * ((i - 13_600) / 157d) : spikes[i - (count - spikes.Length)], i == 0)).ToArray();
        foreach (var frame in frames) { input.Add(frame); }
        var approximate = input.Build("Game.exe", 1, 1, 0, 0, 0, 0).Calculate()!;
        var exact = new GameFrameSeries("Game.exe", 1, 1, frames, 0, 0, 0, 0).Calculate()!;
        Assert.AreEqual(exact.AverageFps, approximate.AverageFps, 0.00001);
        Assert.AreEqual(exact.P99Milliseconds, approximate.P99Milliseconds, 0.25);
        Assert.AreEqual(exact.StutterCandidates, approximate.StutterCandidates);
        var meanSlowError = 1000d / exact.OnePercentLow!.Value - 1000d / approximate.OnePercentLow!.Value;
        Assert.IsTrue(meanSlowError >= 0 && meanSlowError <= .25);
    }

    [TestMethod]
    public void RelayStopSnapshotKeepsUnknownOverflowAndNeverMasksPositiveWarnings()
    {
        var trace = new GamingTrace([], 0, null, null, null, false);
        const string snapshot = "NEXALYT_ETW_PRESTOP 0 0\n";
        var missing = GamingCapture.ApplyFinalLoss(trace, snapshot);
        Assert.IsNull(missing.EventsLost);
        var unavailable = GamingCapture.ApplyFinalLoss(trace, "", fromRelay: true);
        Assert.IsFalse(unavailable.HasPreStopEtwSnapshot);
        Assert.IsNull(unavailable.EventsLost);
        Assert.IsNull(unavailable.BuffersLost);
        var invalid = GamingCapture.ApplyFinalLoss(trace, "NEXALYT_ETW_PRESTOP invalid 0\n", fromRelay: true);
        Assert.IsFalse(invalid.HasPreStopEtwSnapshot);
        Assert.IsNull(invalid.EventsLost);
        var beforeStop = GamingCapture.ApplyFinalLoss(trace, snapshot, fromRelay: true);
        Assert.IsTrue(beforeStop.HasPreStopEtwSnapshot);
        Assert.AreEqual(0u, beforeStop.EventsLost);
        Assert.AreEqual(0u, beforeStop.BuffersLost);
        Assert.IsNull(beforeStop.OverflowedPresents);
        var warning = GamingCapture.ApplyFinalLoss(trace, snapshot + "warning: 9 ETW events were lost.\n", fromRelay: true);
        Assert.AreEqual(9u, warning.EventsLost);
        Assert.IsTrue(warning.UnlocatedLoss);
    }

    [TestMethod]
    public void GamingResourceCapacityUsesOnlyPairedValidSamples()
    {
        var point = new GamingHardwarePoint(1, 20, 50, 40, null, null, 70, 45);
        var summary = new GamingHardwareSummary(3, 20, 50, 40)
        {
            Timeline = [
                point with { RamUsed = 8, RamTotal = 16 },
                point with { Seconds = 2, RamUsed = 24 },
                point with { Seconds = 3, RamTotal = 32 },
            ],
        };
        Assert.AreEqual("8 / 16 GiB", summary.RamCapacity);
        Assert.AreEqual("N/A", summary.VramCapacity);
        StringAssert.Contains(summary.GpuDetails, "3/3");
    }

    [TestMethod]
    public void GeminiAcceptsDocumentedModelIdsAndAuthKeys()
    {
        Assert.IsTrue(GamingGemini.IsModelId("gemini-3.6-flash"));
        Assert.IsTrue(GamingGemini.IsModelId("gemini-3-flash-preview"));
        Assert.IsFalse(GamingGemini.IsModelId("gemini-../models"));
        Assert.IsFalse(GamingGemini.IsModelId("gemini-a?key=anything"));
        Assert.IsFalse(GamingGemini.IsModelId("gemini-a:generateContent"));
        Assert.IsTrue(GamingGemini.IsApiKey("AQ.test-value_123"));
        Assert.IsTrue(GamingGemini.IsApiKey("AIzaTest-value_123"));
        Assert.IsFalse(GamingGemini.IsApiKey("AQ."));
        Assert.IsFalse(GamingGemini.IsApiKey("AQ.test" + "\n" + "Header: injection"));
    }

    [TestMethod]
    public void GeminiDoesNotPresentAStoppedPartialReplyAsComplete()
    {
        using var stopped = System.Text.Json.JsonDocument.Parse("""
            {"candidates":[{"finishReason":"MAX_TOKENS","content":{"parts":[{"text":"Intro only"}]}}]}
            """);
        var partial = Assert.ThrowsExactly<GeminiIncompleteException>(() => GamingGemini.ReadAnswer(stopped.RootElement));
        Assert.AreEqual("Intro only", partial.PartialText);
        StringAssert.Contains(partial.Message, "khác với hết quota");
        using var complete = System.Text.Json.JsonDocument.Parse("""
            {"candidates":[{"finishReason":"STOP","content":{"parts":[{"thought":true,"text":"Internal"},{"text":"Answer"}]}}]}
            """);
        Assert.AreEqual("Answer", GamingGemini.ReadAnswer(complete.RootElement));
    }

    [TestMethod]
    public void DiagnosisMatchesTheFrameWindowAndKeepsCausationUnconfirmed()
    {
        var before = new GamingHardwarePoint(7.95, 3, 43, 4, null, null, 63, 10.3);
        var within = before with { Seconds = 8.9 };
        var io = before with { Seconds = 10.3, DiskReadBytesPerSecond = 53_900_000 };
        var sample = GamingDiagnosis.ClosestSample([before, within, io], point => point.Seconds, 8, 10.061);
        Assert.AreSame(within, sample.Sample);
        Assert.AreEqual(0d, sample.Distance);
        Assert.IsNull(GamingDiagnosis.ClosestSample([before], point => point.Seconds, 10, 10.102).Sample);

        var busy = GamingDiagnosis.Interpret(2061.22, new(2060.60, .62, null, null), within);
        StringAssert.Contains(busy, "CPU Busy");
        StringAssert.Contains(busy, "Chưa biết luồng nào");
        StringAssert.Contains(busy, "100%");
        StringAssert.Contains(busy, "chưa chứng minh CPU yếu");
        StringAssert.Contains(GamingDiagnosis.VerifySpike(2061.22, new(2060.60, .62, null, null), within), "So lượt đầu");
        var wait = GamingDiagnosis.Interpret(101.87, new(27.75, 74.11, null, null), io);
        StringAssert.Contains(wait, "CPU Wait");
        StringAssert.Contains(wait, "Chưa biết game đợi gì");
        StringAssert.Contains(wait, "không có nghĩa CPU đang quá tải");
        StringAssert.Contains(wait, "chưa chứng minh game đang đợi ổ đĩa");
        StringAssert.Contains(GamingDiagnosis.VerifySpike(101.87, new(27.75, 74.11, null, null), io), "giới hạn FPS/VSync");
        StringAssert.Contains(GamingDiagnosis.Interpret(101.87, new(99, 74, null, null), io), "Chưa đủ dữ liệu");
    }

    [TestMethod]
    public async Task CompleteRetainedFramesRefineQuantilesAndRequireTenSlowTailSamples()
    {
        var rows = Enumerable.Range(1, 10001).Select(i =>
            $"Game.exe,7,0xA,{i},{(i > 9991 ? 100 : 10)},Application,1,0");
        using var reader = new StringReader(Header + "\n" + string.Join('\n', rows));
        var series = (await GamingTraceReader.ReadAsync(reader, 7, null, TestContext.CancellationToken)).Streams.Single();
        var stats = series.Calculate()!;
        Assert.IsFalse(stats.PercentilesAreApproximate);
        Assert.AreEqual(10d, stats.PointOnePercentLow);
        Assert.AreEqual(10d, stats.P99Milliseconds);
        Assert.AreEqual(100000d / 1900, stats.OnePercentLow!.Value, .000001);
        Assert.IsNull(series.SelectRange(.01, 101, null)!.Calculate()!.PointOnePercentLow);
        Assert.AreEqual(10d, series.SelectRange(0, 101, null)!.Calculate()!.PointOnePercentLow);
        var incomplete = series with { RangeFrames = series.RangeFrames.Take(9999).ToArray() };
        Assert.IsTrue(incomplete.Calculate()!.PercentilesAreApproximate);
        Assert.IsNull(incomplete.Calculate()!.PointOnePercentLow);
    }

    [TestMethod]
    public async Task SelectionInsideLongFramePreservesStallAndExcludesAdjacentRanges()
    {
        var origin = Stopwatch.Frequency;
        var rows = Enumerable.Range(0, 36).Select(i =>
        {
            var at = i <= 32 ? 30.09 - (32 - i) * .01 : 34.4907 + (i - 33) * .01;
            var ticks = origin + (long)Math.Round(at * Stopwatch.Frequency);
            return $"private.exe,7,0xA,{ticks},{(i == 32 ? "4400.7" : "10")},Application,1,0,5,1";
        });
        using var reader = new StringReader(Header + ",GPUBusy,GPUWait\n" + string.Join('\n', rows));
        var trace = await GamingTraceReader.ReadAsync(reader, 7, null, TestContext.CancellationToken, origin);
        Assert.IsTrue(trace.GpuTrackingRequested);
        var series = trace.Streams.Single();
        foreach (var stream in new[] { series, series with { RangeFrames = [] } })
        {
            var selection = stream.SelectRange(31, 34, origin)!;
            Assert.AreEqual(1, selection.Summary!.StutterCandidates);
            Assert.AreEqual(4400.7, selection.Summary.TimedSpikes.Single().Frame.Milliseconds);
            Assert.IsTrue(selection.AnalysisStartSeconds <= 30.09);
            Assert.IsTrue(selection.AnalysisEndSeconds >= 34.4907);
        }
        Assert.AreEqual(0, series.SelectRange(29.9, 30.09, origin)!.Summary!.StutterCandidates);
        Assert.AreEqual(0, series.SelectRange(34.4907, 34.51, origin)!.Summary!.StutterCandidates);
        Assert.AreEqual(1, series.SelectRange(31, 34, origin)!.IntervalCount);
    }

    [TestMethod]
    public async Task RelativeSpikeBelowFiftyMillisPreservesRealTimingInSelectedRange()
    {
        const string timingHeader = ",CPUBusy,CPUWait,GPUBusy,GPUWait";
        var csv = Header + timingHeader + "\n" + string.Join('\n', Enumerable.Range(1, 36).Select(i =>
            $"Game.exe,7,0xA,{i},{(i == 34 ? 28 : 8)},Application,1,0,7,0,NA,NaN"));
        using var reader = new StringReader(csv);
        var series = (await GamingTraceReader.ReadAsync(reader, 7, null, TestContext.CancellationToken)).Streams.Single();
        var spike = series.Summary!.TimedSpikes.Single();
        Assert.AreEqual(28d, spike.Frame.Milliseconds);
        Assert.AreEqual(.256, spike.Seconds, .000001);
        Assert.AreEqual(7d, spike.Timing.CpuBusy);
        Assert.AreEqual(0d, spike.Timing.CpuWait);
        Assert.IsNull(spike.Timing.GpuBusy);
        Assert.IsNull(spike.Timing.GpuWait);
        Assert.AreEqual(1, series.SelectRange(.25, .29, null)!.Summary!.StutterCandidates);
    }

    [TestMethod]
    public void EventContextSeparatesWindowsAndRejectsSparseOrForeignGpuEvidence()
    {
        var points = Enumerable.Range(0, 15).Select(i => new GamingHardwarePoint(i, i is >= 5 and <= 9 ? 90 : 20,
            45, 99, null, null, null, null) { GpuIdentityVerified = false }).ToArray();
        var timeline = Enumerable.Range(0, 15).Select(i => new GamingTimelinePoint(i, i + 1, 60, 16, 10, 20, false)).ToArray();
        var series = new GameFrameSeries("game.exe", 7, 1, [], 0, 0, 0, 0) { Timeline = timeline };
        var stream = new GamingStreamView(series, new(60, 20, 45, 0, 900, 15), false);
        var processes = Enumerable.Range(0, 15).Select(i => new GamingProcessPoint(i,
            [new("background-fixture", 1, 123, i is >= 5 and <= 9 ? 30 : 1, 1) { CpuWindowStartQpc = Math.Max(0, i - 1) * Stopwatch.Frequency, CpuWindowEndQpc = i * Stopwatch.Frequency }])).ToArray();
        var session = new GamingSessionView("game", "fixture", new([series], 900, 0, 0, 0, false), [stream],
            new(points.Length, 20, 45, 99) { Timeline = points }, DateTimeOffset.UtcNow) { DurationSeconds = 15, Processes = processes, CaptureStart = 0 };
        var context = GamingDiagnosis.Context(session, stream, 5, 9);
        Assert.IsTrue(context.HasLead);
        StringAssert.Contains(context.Suspicion, "20 điểm phần trăm");
        Assert.IsFalse(context.Suspicion.Contains("Tải cùng adapter", StringComparison.Ordinal));
        StringAssert.Contains(context.Text, "background-fixture");
        var unknownWindows = session with { Processes = processes.Select(p => p with { Rows = p.Rows.Select(r => r with { CpuWindowStartQpc = null, CpuWindowEndQpc = null }).ToArray() }).ToArray() };
        Assert.IsFalse(GamingDiagnosis.Context(unknownWindows, stream, 5, 9).Text.Contains("background-fixture", StringComparison.Ordinal),
            "Legacy process samples without source CPU windows cannot establish a timed CPU rise.");
        StringAssert.Contains(context.Text, "CPU giảm lại");
        StringAssert.Contains(context.Missing, "Không có GPU Busy/Wait");
        var tiny = GamingDiagnosis.Context(session, stream, 5.1, 5.2);
        StringAssert.Contains(tiny.Missing, "Không có cảm biến nằm trong");
        Assert.IsFalse(tiny.HasLead);
        var sparse = session with { Hardware = session.Hardware with { Timeline = [points[0], points[4], points[5], points[9]] } };
        Assert.IsFalse(GamingDiagnosis.Context(sparse, stream, 5, 9).HasLead);
        var gapStream = stream with { Stream = series with { Timeline = timeline.Select(p => p.StartSeconds == 6 ? p with { GapBefore = true } : p).ToArray() } };
        Assert.IsFalse(GamingDiagnosis.Context(session, gapStream, 5, 9).HasLead);
        Assert.IsFalse(GamingDiagnosis.Context(session with { Trace = session.Trace with { EventsLost = 1 } }, stream, 5, 9).HasLead);
    }

    [TestMethod]
    public void PacingAndSustainedDropHaveActionableEvidenceWithoutIsolatedSpikes()
    {
        var timeline = Enumerable.Range(0, 10).Select(i => new GamingTimelinePoint(i, i + 1, 40,
            i < 3 ? 16 : 24, 12, 30, false) { PacingPairs = 39, UnevenPairs = i >= 7 ? 20 : 0 }).ToArray();
        var series = new GameFrameSeries("game.exe", 7, 1, [], 0, 0, 0, 0) { Timeline = timeline };
        var stream = new GamingStreamView(series, new(45, 30, 35, 0, 400, 10), false);
        var session = new GamingSessionView("game", "fixture", new([series], 400, 0, 0, 0, false), [stream],
            new(0, null, null, null), DateTimeOffset.UtcNow) { DurationSeconds = 10 };
        var events = GamingDiagnosis.Events(session, stream);
        Assert.AreEqual(2, events.Count);
        Assert.IsTrue(events.All(e => e.FirstStep.Length > 0 && e.Verification.Contains("Chênh lệch một lượt", StringComparison.Ordinal)));
        Assert.IsTrue(events.All(e => e.Missing.Contains("Không có cảm biến", StringComparison.Ordinal)));
        StringAssert.Contains(GamingDiagnosis.Recommendations(session, stream), "Kiểm chứng:");
        Assert.AreEqual(0, GamingDiagnosis.Events(session with { Trace = session.Trace with { LimitReached = true } }, stream).Count);
    }

    private static IEnumerable<System.Windows.Media.GeometryDrawing> RenderCurves(System.Windows.FrameworkElement chart)
    {
        var size = new System.Windows.Size(600, 240);
        chart.Measure(size);
        chart.Arrange(new System.Windows.Rect(size));
        new System.Windows.Media.Imaging.RenderTargetBitmap(600, 240, 96, 96, System.Windows.Media.PixelFormats.Pbgra32).Render(chart);
        var pending = new Stack<System.Windows.Media.Drawing>();
        pending.Push(System.Windows.Media.VisualTreeHelper.GetDrawing(chart)!);
        while (pending.TryPop(out var drawing))
        {
            if (drawing is System.Windows.Media.DrawingGroup group)
            { foreach (var child in group.Children) { pending.Push(child); } }
            else if (drawing is System.Windows.Media.GeometryDrawing { Geometry: System.Windows.Media.LineGeometry } line)
            { yield return line; }
        }
    }

    [STATestMethod]
    public void RawComparisonKeepsAnIsolatedPeakBetweenStrideSamples()
    {
        var frames = Enumerable.Range(0, 1600).Select(i => new GameFrame(i * Stopwatch.Frequency / 60, 16, false)).ToArray();
        var current = new GameFrameSeries("game", 1, 1, frames, 0, 0, 0, 0);
        var other = frames.ToArray();
        other[801] = new(other[801].Qpc, 425, false);
        var chart = new GamingFrameChart
        {
            Series = current, CaptureStart = 0, ReferenceCaptureStart = 0, ReferenceSeries = current with { Frames = other },
        };
        Assert.IsTrue(RenderCurves(chart).Any(d => d.Pen?.Brush is System.Windows.Media.SolidColorBrush brush &&
            brush.Color == System.Windows.Media.Color.FromRgb(0xAB, 0x82, 0xFF) &&
            d.Geometry is System.Windows.Media.LineGeometry line && Math.Abs(line.StartPoint.Y - line.EndPoint.Y) > 150));
    }

    [STATestMethod]
    public void DiagnosticChartSeparatesGpuChannelsAcrossReorderedSamplesAndMissingReadings()
    {
        var a = new GamingAdapterSample("a", "Same name", 15, 40, 15, 600, 2, 8);
        var b = new GamingAdapterSample("b", "Same name", 70, 70, 130, 1900, 6, 8);
        var first = new GamingHardwarePoint(0, null, null, null, null, null, null, null) { SeparateAdapters = [a, b] };
        foreach (var channel in new[] { "Load", "Thermal", "Clock", "Power", "Memory" })
        {
            var chart = new GamingDiagnosticChart
            {
                Channel = channel, EndSeconds = 3,
                Points = [first, first with { Seconds = 1, SeparateAdapters = [b, a] },
                    first with { Seconds = 2, SeparateAdapters = [b] }, first with { Seconds = 3 }],
            };
            var curves = RenderCurves(chart).Where(c => c.Pen?.DashStyle.Dashes.Count > 0).ToArray();
            Assert.AreEqual(4, curves.Length, channel);
            Assert.AreEqual(2, curves.Select(c => ((System.Windows.Media.SolidColorBrush)c.Pen!.Brush).Color).Distinct().Count(), channel);
            Assert.IsTrue(curves.All(c => c.Geometry is System.Windows.Media.LineGeometry line && line.StartPoint.Y == line.EndPoint.Y), channel);
            if (channel != "Load")
            {
                Assert.IsTrue(curves.Any(c => c.Geometry is System.Windows.Media.LineGeometry line && line.StartPoint.Y == 146), channel);
            }
        }
    }

    [STATestMethod]
    public void DualGpuReferenceHasIndependentDashedLoadAndThermalCurves()
    {
        static GamingHardwarePoint Point(string key, double at) => new(at, 40, 50, null, 65, 15, null, null)
        {
            SeparateAdapters = [new(key + "1", "A", 20, null, null, null, null, null), new(key + "2", "B", 55, 70, 30, 900, 2, 8)],
        };
        foreach (var channel in new[] { GamingSensorChannel.Gpu, GamingSensorChannel.Temperature })
        {
            var trend = new GamingSensorTrend
            {
                Channel = channel, Points = [Point("current", 0), Point("current", 1)],
                ReferencePoints = [Point("other", 5), Point("other", 6)],
            };
            var curves = RenderCurves(trend).ToArray();
            Assert.AreEqual(4, curves.Length);
            Assert.AreEqual(2, curves.Count(line => line.Pen?.DashStyle.Dashes.Count > 0));
        }
    }

    [TestMethod]
    public void RangeComparisonRenderPreservesTheReferencePeak()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var current = new GameFrameSeries("game", 1, 1, [], 0, 0, 0, 0)
                { AnalysisStartSeconds = 5, AnalysisEndSeconds = 25, Summary = new(62.5, 20, null, 0, 120, 1.92),
                    Timeline = [new(5, 6, 60, 16, 10, 20, false), new(24, 25, 60, 16, 10, 20, false)] };
                var reference = current with
                { AnalysisStartSeconds = 10, AnalysisEndSeconds = 30, Timeline = [new(10, 11, 60, 16, 10, 20, false), new(29, 30, 60, 16, 10, 425, false)] };
                var chart = new GamingFrameChart { Series = current, ReferenceSeries = reference, ReferenceOffsetSeconds = -5 };
                var size = new System.Windows.Size(600, 240); chart.Measure(size); chart.Arrange(new System.Windows.Rect(size));
                var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(600, 240, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                bitmap.Render(chart);
                var drawings = new Stack<System.Windows.Media.Drawing>();
                drawings.Push(System.Windows.Media.VisualTreeHelper.GetDrawing(chart)!);
                var referencePeak = false;
                while (drawings.TryPop(out var drawing))
                {
                    if (drawing is System.Windows.Media.DrawingGroup group) { foreach (var child in group.Children) { drawings.Push(child); } }
                    if (drawing is System.Windows.Media.GeometryDrawing { Geometry: System.Windows.Media.LineGeometry line, Pen.Brush: System.Windows.Media.SolidColorBrush brush } &&
                        brush.Color == System.Windows.Media.Color.FromRgb(0xAB, 0x82, 0xFF) && Math.Abs(line.StartPoint.X - line.EndPoint.X) < .01 &&
                        Math.Abs(line.StartPoint.Y - line.EndPoint.Y) > 150) { referencePeak = true; }
                }
                Assert.IsTrue(referencePeak, "A reduced reference must render the 425 ms peak, not just the 16 ms bucket mean.");
            }
            catch (Exception exception) { error = exception; }
        });
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(10))); Assert.IsNull(error, error?.ToString());
    }

    [TestMethod]
    public void GamingDiagnosisDistinguishesPacingFromAContinuousDropAndRespectsGaps()
    {
        var timeline = Enumerable.Range(0, 9).Select(i =>
            new GamingTimelinePoint(i, i + 1, 40, i < 3 ? 16 : 24, 12, 30, i == 6)
            { PacingPairs = 39, UnevenPairs = i >= 7 ? 20 : 0 }).ToArray();
        var stream = new GameFrameSeries("Game.exe", 7, 1, [], 0, 0, 0, 0) { Timeline = timeline };
        var results = GamingDiagnosis.Patterns(stream);
        var drop = results.Single(result => result.Kind == GamingPatternKind.SustainedDrop);
        Assert.AreEqual(3d, drop.Start);
        Assert.AreEqual(6d, drop.End);
        var pacing = results.Single(result => result.Kind == GamingPatternKind.Pacing);
        Assert.AreEqual(7d, pacing.Start);
        Assert.AreEqual(9d, pacing.End);
    }

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task LatencyAssistantUsesQualifiedInstructionAndNoExecutableTools()
    {
        using var handler = new GeminiTransport(async (request, token) =>
        {
            Assert.AreEqual("generativelanguage.googleapis.com", request.RequestUri!.Host);
            var body = await request.Content!.ReadAsStringAsync(token);
            using var json = System.Text.Json.JsonDocument.Parse(body);
            var instruction = json.RootElement.GetProperty("systemInstruction").GetProperty("parts")[0].GetProperty("text").GetString()!;
            Assert.Contains("ISR-MSI opcode50", instruction);
            Assert.Contains("không ép số khớp", instruction);
            Assert.Contains("Không thực thi", instruction);
            Assert.IsFalse(json.RootElement.TryGetProperty("tools", out _));
            Assert.DoesNotContain("fixture-key", body);
            return new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new System.Net.Http.StringContent(
                "{\"candidates\":[{\"finishReason\":\"STOP\",\"content\":{\"parts\":[{\"text\":\"fixture reply\"}]}}]}") };
        });
        using var client = new GamingGemini(handler, TimeSpan.FromSeconds(1));
        var answer = await client.AskAsync("gemini-test", "fixture-key", "fixture latency report", "explain", null, null,
            CancellationToken.None, systemDiagnostics: true, latencyDiagnostics: true);
        Assert.AreEqual("fixture reply", answer);
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => client.AskAsync("gemini-test", "fixture-key", new string('x', 24 * 1024 + 1),
            "explain", null, null, CancellationToken.None, systemDiagnostics: true, latencyDiagnostics: true));
        Assert.AreEqual(1, handler.Requests);
    }
}
