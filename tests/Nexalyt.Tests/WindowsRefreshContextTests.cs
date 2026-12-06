using Nexalyt.Desktop;
using Nexalyt.Domain;

namespace Nexalyt.Tests;

[TestClass]
public sealed class WindowsRefreshContextTests
{
    private static MetricCard Card(DateTimeOffset at, MeasurementQuality quality, string unit = "%", double value = 99) =>
        MetricCard.FromObservation(new(Guid.NewGuid(), "cpu", "1", new("cpu.utilization", unit, "supplied", "system"),
            1, 1, 2, 1000, 1, 0, new("cpu.utilization", value, unit, at, "supplied", quality)));

    [TestMethod]
    public void ContextUsesFreshMeasuredValuesAndPreservesTheirSourceTimes()
    {
        var now = DateTimeOffset.UtcNow;
        var context = WindowsRefreshContext.Capture([Card(now.AddSeconds(-2), MeasurementQuality.Measured)], null, now);
        Assert.HasCount(1, context.Samples);
        Assert.AreEqual(now.AddSeconds(-2), context.Samples[0].TimestampUtc);
        Assert.IsTrue(context.Findings.Any(finding => finding.Rule == "SYS-CPU-01"));
        var before = WindowsRefreshContext.Describe(context, context, true);
        StringAssert.Contains(before, "99 %");
        StringAssert.Contains(before, "DISM/SFC itself");
        StringAssert.Contains(before, "Repeat the same task");
    }

    [TestMethod]
    public void UnknownSyntheticStaleFutureWrongUnitAndInvalidValuesCannotBecomeSlownessEvidence()
    {
        var now = DateTimeOffset.UtcNow;
        var context = WindowsRefreshContext.Capture([
            Card(now, MeasurementQuality.Synthetic), Card(now.AddSeconds(-16), MeasurementQuality.Measured),
            Card(now.AddSeconds(1), MeasurementQuality.Measured), Card(now, MeasurementQuality.Measured, "MHz"),
            Card(now, MeasurementQuality.Measured, value: 120)], null, now);
        Assert.HasCount(0, context.Samples); Assert.HasCount(0, context.Findings);
        StringAssert.Contains(WindowsRefreshContext.Describe(context, context, true), "No valid Live sample");
    }

    [TestMethod]
    public void RecoveryNavigationUsesOneFixedPageAndRejectsUnknownTargets()
    {
        Assert.AreEqual("ms-settings:recovery", WindowsMaintenanceTools.Uri(MaintenanceTool.Recovery));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => WindowsMaintenanceTools.Uri((MaintenanceTool)999));
    }
}
