using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Domain;

namespace Nexalyt.Tests;

[TestClass]
public sealed class MeasurementTests
{
    [TestMethod]
    public void UnavailableDoesNotBecomeZero()
    {
        var observation = Create(null, MeasurementQuality.Unavailable, "Unsupported device");
        Assert.IsNull(observation.Value);
        Assert.AreEqual("Unsupported device", observation.Reason);
    }

    [TestMethod]
    public void MeasuredZeroRemainsValid()
    {
        Assert.AreEqual(0.0, Create(0, MeasurementQuality.Measured).Value);
    }

    [TestMethod]
    public void MissingValueCannotBeMarkedMeasured()
    {
        Assert.ThrowsExactly<ArgumentException>(() => Create(null, MeasurementQuality.Measured));
    }

    [TestMethod]
    public void UnavailableCannotCarryNumericValue()
    {
        Assert.ThrowsExactly<ArgumentException>(() => Create(0, MeasurementQuality.Unavailable, "Missing"));
    }

    [TestMethod]
    [DataRow(MeasurementQuality.Unavailable)]
    [DataRow(MeasurementQuality.Invalid)]
    [DataRow(MeasurementQuality.Stale)]
    public void NonCurrentValuesRequireReason(MeasurementQuality quality)
    {
        Assert.ThrowsExactly<ArgumentException>(() => Create(null, quality));
    }

    [TestMethod]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    public void NonFiniteValuesAreRejected(double value)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Create(value, MeasurementQuality.Measured));
    }

    [TestMethod]
    public void UnknownQualityIsRejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Create(1, (MeasurementQuality)999));
    }

    [TestMethod]
    public void TimestampsAreNormalizedToUtc()
    {
        var time = new DateTimeOffset(2026, 1, 1, 7, 0, 0, TimeSpan.FromHours(7));
        var observation = new Measurement("test", 1, "%", time, "fixture", MeasurementQuality.Synthetic);
        Assert.AreEqual(TimeSpan.Zero, observation.TimestampUtc.Offset);
        Assert.AreEqual(0, observation.TimestampUtc.Hour);
    }

    private static Measurement Create(double? value, MeasurementQuality quality, string? reason = null)
    {
        return new Measurement("test", value, "%", DateTimeOffset.UnixEpoch, "fixture", quality, reason);
    }
}
