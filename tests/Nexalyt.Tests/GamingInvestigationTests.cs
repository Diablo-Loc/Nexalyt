using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using Nexalyt.Contracts;
using Nexalyt.Desktop;
using Nexalyt.LatencyHost;
using Nexalyt.Modules.Telemetry.Gaming;

namespace Nexalyt.Tests;

[TestClass]
public sealed class GamingInvestigationTests
{
    private static readonly long Clock = Stopwatch.Frequency;
    private static readonly Guid Id = Guid.NewGuid();
    private static GamingSessionView Session()
    {
        var frames = Enumerable.Range(0, 200).Select(i => new GameFrame(Clock + i * Clock / 50,
            i == 50 ? 150 : 20, false)).ToArray();
        for (var i = 51; i < frames.Length; i++) { frames[i] = frames[i] with { Qpc = frames[i].Qpc + Clock * 13 / 100 }; }
        var series = new GameFrameSeries("fixture.exe", 10, 1, frames, 0, 0, 0, 0);
        var trace = new GamingTrace([series], 201, 0, 0, 0, false) { HasPreStopEtwSnapshot = true };
        return new("fixture", "Live ETW", trace, [new(series, series.Calculate(), false)], new(0, null, null, null), DateTimeOffset.UtcNow)
        {
            CaptureStart = Clock, DurationSeconds = 4.3, ClockUncertaintySeconds = 1.25,
            CaptureStartUtc = DateTimeOffset.UtcNow.AddSeconds(-10),
            Investigation = new(4.3, [
                new(StallSource.Read, .99, 1.02, "private-app", 4096, false, "private-services", true),
                new(StallSource.Dpc, 1.02, 1.021, "private-driver", 0, false, null, false),
                new(StallSource.Isr, .95, 1, "edge-before", 0, false, null, false),
                new(StallSource.HardFault, 1.15, 1.16, "edge-after", 0, true, null, false)],
                [new(1.1, false)], [new(1.8, true, "private-task")], true, true, "Cancelled")
        };
    }

    [TestMethod]
    public void FrameUsesOverlapAndNeverExposesNamesToGemini()
    {
        var s = Session();
        var finding = GamingFinding.At(s, 1, 1.15, 0, s.DurationSeconds);
        StringAssert.Contains(finding.Detail, "private-services");
        var repeated = s with { Investigation = s.Investigation! with { Activities =
            [.. s.Investigation.Activities, new(StallSource.Read, 2.1, 2.2, "private-app", 1, false, null, false)] } };
        var again = GamingFinding.At(repeated, 1, 1.15, 0, 4.3,
            [new("test", "", "") { StartSeconds = 2.1, EndSeconds = 2.3 }]);
        StringAssert.Contains(again.Projection, "other_peaks_overlapping_retained_spikes=1");
        Assert.IsFalse(again.Projection.Contains("private-", StringComparison.Ordinal));
        StringAssert.Contains(finding.Detail, "private-task");
        StringAssert.Contains(finding.Detail, "private-driver");
        Assert.IsFalse(finding.Detail.Contains("edge-", StringComparison.Ordinal));
        StringAssert.Contains(finding.Projection, "game_not_foreground=1");
        StringAssert.Contains(finding.Projection, "overlap_ms=20.000");
        StringAssert.Contains(finding.Projection, "shared=True");
        Assert.IsFalse(finding.Projection.Contains("private", StringComparison.Ordinal));
        var spike = GamingDiagnosis.Events(s, s.Streams[0]).Single(p => p.DurationMilliseconds == 150);
        var projection = GamingDiagnosis.SelectedEvidence(s, s.Streams[0], spike);
        StringAssert.Contains(projection, "kind=Dpc");
        Assert.IsFalse(projection.Contains("private-", StringComparison.Ordinal));
        StringAssert.Contains(spike.DisplaySolution, "chuyển cửa sổ");
        StringAssert.Contains(spike.TraceDetail, "private-app");
        Assert.IsFalse(GamingFinding.At(s, 1, 1.15, 1, 1.15).Detail.Contains("private-app", StringComparison.Ordinal));
        Assert.IsFalse(GamingFinding.At(s with { Investigation = GamingEvidence.Unavailable }, 1, 1.15, 0, 4).Detail.Contains("private-", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task ArchiveRetainsRelativeEvidenceAndRejectsUntrustedInput()
    {
        var file = GamingBenchmarkFile.From(Session());
        using var stream = new MemoryStream();
        await GamingBenchmarkArchive.WriteAsync(stream, file, TestContext.CancellationToken);
        var opened = (await GamingBenchmarkArchive.ReadAsync(stream, TestContext.CancellationToken)).ToSession("file.nxbench");
        CollectionAssert.AreEqual(file.Investigation!.Activities, opened.Investigation!.Activities);
        var item = file.Investigation.Activities[0];
        foreach (var invalid in new[] { item with { Start = double.NaN }, item with { End = 6 },
            item with { Name = "bad/name" }, item with { Services = "bad\nname" }, item with { Bytes = -1 } })
        {
            Assert.ThrowsExactly<InvalidDataException>(() =>
                (file with { Investigation = file.Investigation with { Activities = [invalid] } }).Validate());
        }
        var old = file with { Investigation = null };
        var model = new GamingLabViewModel { Session = opened, Comparison = old.ToSession("other.nxbench") };
        Assert.IsNull(model.ChartReference);
        StringAssert.Contains(model.ComparisonAssessment, "truy vết");
    }

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void KernelUsesSameQpcAndRejectsPidReuseOrUnknownCompletions()
    {
        var a = new LatencyAccumulator(300);
        a.EnableGaming(Clock);
        a.ProcessStart(77, "fixture.exe");
        a.ThreadStart(10, 77);
        a.ImageLoad(4, 100, 100, "fixture.sys");
        a.RelativeTime(100);
        Assert.IsTrue(a.InterruptStart(BitConverter.GetBytes(Clock + Clock * 99 / 1000)));
        a.Interrupt(true, 0, 110, 1);
        a.RelativeTime(110);
        a.DiskStart(13, 10, true);
        a.RelativeTime(115);
        a.DiskEnd(13, 4096, true);
        a.DiskEnd(12, 1024, true);
        a.HardFault(10, 2);
        a.DiskStart(42, 10, false);
        a.ProcessStart(77, "other.exe");
        a.RelativeTime(200);
        a.DiskEnd(42, 512, false);
        var trace = a.Build(Id, DateTimeOffset.UtcNow, 1, "Cancelled", 0, true).Gaming!;
        trace.Validate(1);
        Assert.AreEqual(4, trace.Peaks.Length);
        Assert.IsTrue(trace.Partial);
        Assert.AreEqual("fixture.sys", trace.Peaks.Single(p => p.Kind == StallSource.Dpc).Name);
        var read = trace.Peaks.Single(p => p.Kind == StallSource.Read);
        Assert.AreEqual(Clock + Clock * 115 / 1000, read.EndQpc);
        Assert.AreEqual(5, read.Milliseconds, .001);
        Assert.AreEqual("fixture.exe", read.Name);
        Assert.IsNull(trace.Peaks.Single(p => p.Kind == StallSource.Write).Name);
        Assert.ThrowsExactly<InvalidDataException>(() => (trace with { Frequency = 0 }).Validate(1));
    }

    [TestMethod]
    public void ModeHasExplicitWireCommandAndStillHonoursPayloadLimit()
    {
        var name = LatencyProtocol.SessionName(Id);
        var normal = LatencySessionLease.Properties(name, true);
        var game = LatencySessionLease.Properties(name, true, true);
        Assert.AreEqual(LatencySessionLease.Keywords, BinaryPrimitives.ReadUInt32LittleEndian(normal.AsSpan(72)));
        Assert.AreEqual(LatencySessionLease.Keywords | 0x500u, BinaryPrimitives.ReadUInt32LittleEndian(game.AsSpan(72)));
        Assert.ThrowsExactly<InvalidDataException>(() => LatencyProtocol.ReadStartCommand(LatencyProtocol.GamingCommand()));
        var a = new LatencyAccumulator(300);
        var report = a.Build(Id, DateTimeOffset.UtcNow, 1, "Cancelled", 0, true);
        Assert.IsNull(report.Gaming);
        var peaks = Enumerable.Repeat(new StallPeak(StallSource.Read, Clock + 100000, 1, new string('á', 128), 10, 10), StallTrace.Capacity).ToArray();
        var bytes = LatencyProtocol.Encode(report with { Gaming = new(Clock, Clock, peaks, false) });
        Assert.IsTrue(bytes.Length <= LatencyProtocol.MaximumWireBytes);
        Assert.IsTrue(System.Text.Json.JsonSerializer.Deserialize<LatencyReport>(bytes)!.Gaming!.Partial);
    }

    [TestMethod]
    public async Task DisabledModeRunsOnlyTheSuppliedCapture()
    {
        await Assert.ThrowsAsync<OperationCanceledException>(() => GamingObservation.MeasureAsync(true, new("fixture", 1, 1),
            Task.CompletedTask, () => throw new AssertFailedException("capture started after stop")));
        var trace = Session().Trace;
        var result = await GamingObservation.MeasureAsync(false, new("fixture", 1, 1), Task.CompletedTask,
            () => Task.FromResult(new GamingCaptureResult(trace, 0, 1, "ok")));
        Assert.IsNull(result.Evidence);
        Assert.AreSame(trace, result.Frames.Trace);
    }
}
