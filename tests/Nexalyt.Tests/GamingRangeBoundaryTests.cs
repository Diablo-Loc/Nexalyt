using System.Diagnostics;
using Nexalyt.Modules.Telemetry.Gaming;

namespace Nexalyt.Tests;

[TestClass]
public sealed class GamingRangeBoundaryTests
{
    [TestMethod]
    [DataRow(1000, true)]
    [DataRow(4400, false)]
    public void EarlyOrPostGapLongFrameExpandsWithoutInventingAStutter(int milliseconds, bool gap)
    {
        var frame = new GameFrame(Stopwatch.Frequency, milliseconds, gap);
        var until = 1 + milliseconds / 1000d;
        var next = new GameFrame((long)Math.Round(until * Stopwatch.Frequency), 10, false);
        var series = new GameFrameSeries("owned.exe", 42, 1, [frame, next], 0, 0, 0, 0)
        {
            RangeFrames = [new(1, frame, false), new(until, next, false)]
        };

        var inside = series.SelectRange(1.1, 1.9, 0)!;
        Assert.AreEqual(1d, inside.AnalysisStartSeconds);
        Assert.AreEqual(until, inside.AnalysisEndSeconds);
        Assert.AreEqual(1, inside.IntervalCount);
        Assert.AreEqual((double)milliseconds, inside.Summary!.MedianMilliseconds);
        Assert.AreEqual(0, inside.Summary.StutterCandidates);
        Assert.AreEqual(0, inside.Summary.TimedSpikes.Count);
        Assert.IsNull(series.SelectRange(0, 1, 0));
        Assert.AreEqual(1, series.SelectRange(1, until, 0)!.IntervalCount);
        Assert.AreEqual(10d, series.SelectRange(until, series.TimelineEnd, 0)!.Summary!.MedianMilliseconds);
    }

    [TestMethod]
    public void AggregateOnlyLegacyFinalSpikeBelongsToFollowingIntervalAndExtendsTimeline()
    {
        var spike = new GamingTimedSpike(new GameFrame(Stopwatch.Frequency, 2000, false), 1);
        var series = new GameFrameSeries("owned.exe", 42, 1, [], 0, 0, 0, 0)
        {
            Timeline = [new(0, 1, 100, 10, 10, 10, false), new(1, 1, 1, 2000, 2000, 2000, false) { Stutters = 1 }],
            Summary = new(101d / 3, 10, null, 1, 101, 3) { TimedSpikes = [spike] }
        };

        Assert.AreEqual(3d, series.TimelineEnd);
        var before = series.SelectRange(0, 1, 0)!;
        Assert.AreEqual(100, before.IntervalCount);
        Assert.AreEqual(0, before.Summary!.StutterCandidates);
        Assert.AreEqual(0, before.Summary.TimedSpikes.Count);
        var inside = series.SelectRange(1.5, 2.5, 0)!;
        Assert.AreEqual(1d, inside.AnalysisStartSeconds);
        Assert.AreEqual(3d, inside.AnalysisEndSeconds);
        Assert.AreEqual(1, inside.IntervalCount);
        Assert.AreEqual(spike, inside.Summary!.TimedSpikes.Single());
        Assert.IsFalse(inside.Summary.HasPercentiles);
        Assert.IsNull(series.SelectRange(3, 4, 0));
    }
}
