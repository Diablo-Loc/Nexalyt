using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Contracts;
using Nexalyt.Domain;

namespace Nexalyt.Tests;

[TestClass]
public sealed class MetricObservationTests
{
    [TestMethod]
    public void EnvelopePreservesUnavailableReasonAndUtcNormalization()
    {
        var measurement = new Measurement("cpu.utilization", null, "%", new DateTimeOffset(2026, 10, 21, 7, 0, 0, TimeSpan.FromHours(7)),
            "fixture/v1", MeasurementQuality.Unavailable, "Warmup");
        var observation = Create(measurement: measurement);
        Assert.AreEqual("fixture/v1", observation.ProviderId);
        Assert.AreEqual(TimeSpan.Zero, observation.Measurement.TimestampUtc.Offset);
        Assert.AreEqual("Warmup", observation.Measurement.Reason);
        Assert.AreEqual(1, observation.SchemaVersion);
    }

    [TestMethod]
    [DataRow("session")]
    [DataRow("alias")]
    [DataRow("long-alias")]
    [DataRow("version")]
    [DataRow("sequence")]
    [DataRow("start")]
    [DataRow("end")]
    [DataRow("frequency")]
    [DataRow("interval")]
    [DataRow("discarded")]
    [DataRow("metric")]
    [DataRow("unit")]
    public void InvalidEnvelopeCannotBeConstructed(string invalid)
    {
        Assert.Throws<ArgumentException>(() => new MetricObservation(
            invalid == "session" ? Guid.Empty : Guid.NewGuid(),
            invalid == "alias" ? "C:/private" : invalid == "long-alias" ? new string('a', 65) : "device-1",
            invalid == "version" ? " " : "1.0",
            new("cpu.utilization", "%", "FixtureApi", "fixture"),
            invalid == "sequence" ? -1 : 0,
            invalid == "start" ? -1 : 10,
            invalid == "end" ? 9 : 20,
            invalid == "frequency" ? 0 : 1000,
            invalid == "interval" ? 0 : null,
            invalid == "discarded" ? -1 : 0,
            new(invalid == "metric" ? "other" : "cpu.utilization", 0,
                invalid == "unit" ? "bytes" : "%", DateTimeOffset.UtcNow, "fixture/v1", MeasurementQuality.Synthetic)));
    }

    [TestMethod]
    public void CapabilityRejectsMissingSemantics()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new MetricCapability(" ", "%", "api", "scope"));
        Assert.ThrowsExactly<ArgumentException>(() => new MetricCapability("metric", " ", "api", "scope"));
        Assert.ThrowsExactly<ArgumentException>(() => new MetricCapability("metric", "%", " ", "scope"));
        Assert.ThrowsExactly<ArgumentException>(() => new MetricCapability("metric", "%", "api", " "));
    }

    private static MetricObservation Create(Measurement measurement) => new(
        Guid.NewGuid(), "device-1", "1.0", new("cpu.utilization", "%", "FixtureApi", "fixture"),
        0, 10, 20, 1000, null, 0, measurement);
}
