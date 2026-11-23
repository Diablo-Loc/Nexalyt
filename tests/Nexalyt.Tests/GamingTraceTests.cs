using System.Diagnostics;
using System.IO;
using Nexalyt.Desktop;
using Nexalyt.Modules.Telemetry.Gaming;

namespace Nexalyt.Tests;

[TestClass]
public sealed class GamingTraceTests
{
    private const string Header = "Application,ProcessID,SwapChainAddress,CPUStartQPC,FrameTime,FrameType,DisplayedTime,EtwEventsLost";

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
    public void UsesReciprocalMeanOfSlowestOnePercentInsteadOfReciprocalP99()
    {
        var frames = Enumerable.Range(0, 1000).Select(i => new GameFrame(i, i == 500 ? 110 : i >= 991 ? 25 : 10, i == 0)).ToArray();
        var stats = new GameFrameSeries("Game.exe", 1, 1, frames, 0, 0, 0, 0).Calculate()!;
        Assert.AreEqual(1000d * 1000 / 10235, stats.AverageFps, 0.0001);
        Assert.AreEqual(10d, stats.P99Milliseconds);
        Assert.AreEqual(10_000d / 335, stats.OnePercentLow!.Value, 0.0001);
        Assert.AreEqual(1, stats.StutterCandidates);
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
            Timeline = [new(0.9, 55, 50, 98, 73, 42, 65, 35), new(4, 55, 50, 90, null, null, null, null)],
        };
        var session = new GamingSessionView(series.Application, "Live ETW", trace, [stream], hardware, DateTimeOffset.Now)
        { CaptureStart = start };

        Assert.AreEqual(98d, GamingDiagnosis.Spikes(session, stream).Single().Sample!.Gpu!.Value);
        StringAssert.Contains(GamingDiagnosis.Describe(session, stream), "≥95%");
        Assert.IsFalse(GamingDiagnosis.Evidence(session, stream).Contains(series.Application, StringComparison.Ordinal));
        Assert.HasCount(0, GamingDiagnosis.Spikes(session with { Trace = trace with { EventsLost = 1 } }, stream));
        Assert.IsNull(GamingDiagnosis.Spikes(session with { Hardware = hardware with { Timeline = hardware.Timeline.Skip(1).ToArray() } }, stream)
            .Single().Sample);
    }

    public TestContext TestContext { get; set; } = null!;
}
