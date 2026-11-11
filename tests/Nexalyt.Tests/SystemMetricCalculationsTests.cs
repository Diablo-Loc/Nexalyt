using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Domain;

namespace Nexalyt.Tests;

[TestClass]
[TestCategory("Measurement")]
public sealed class SystemMetricCalculationsTests
{
    [TestMethod]
    public void CpuGoldenVectorIncludesIdleInsideKernel()
    {
        var result = SystemMetricCalculations.CpuUtilization(new(100, 300, 100), new(170, 500, 200), 1);
        Assert.AreEqual(CalculationStatus.Valid, result.Status);
        Assert.AreEqual(100d * 230 / 300, result.Value!.Value, 1e-10);
        Assert.IsNull(result.ReasonCode);
    }

    [TestMethod]
    public void CpuIdleAndFullyBusyAreRealZeroAndHundred()
    {
        Assert.AreEqual(0d, SystemMetricCalculations.CpuUtilization(new(0, 0, 0), new(100, 100, 0), 1).Value);
        Assert.AreEqual(100d, SystemMetricCalculations.CpuUtilization(new(0, 0, 0), new(0, 100, 100), 1).Value);
    }

    [TestMethod]
    public void CpuWarmupAndNoProgressRemainUnavailableNotZero()
    {
        AssertMissing(SystemMetricCalculations.CpuUtilization(null, new(0, 0, 0), 1),
            CalculationStatus.Unavailable, "CpuWarmupRequired");
        AssertMissing(SystemMetricCalculations.CpuUtilization(new(10, 20, 30), new(10, 20, 30), 1),
            CalculationStatus.Unavailable, "CpuNoCounterProgress");
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(2)]
    [DataRow(-1)]
    public void CpuUnknownOrMultipleGroupScopeIsNotWholeMachine(int groups)
    {
        AssertMissing(SystemMetricCalculations.CpuUtilization(new(0, 0, 0), new(0, 100, 100), groups),
            CalculationStatus.Unavailable, "ProcessorGroupScopeUnsupported");
    }

    [TestMethod]
    public void CpuEachCounterResetIsRejectedWithoutClamping()
    {
        CpuCounters previous = new(5, 10, 10);
        AssertMissing(SystemMetricCalculations.CpuUtilization(previous, new(4, 20, 20), 1),
            CalculationStatus.Invalid, "CpuCounterReset");
        AssertMissing(SystemMetricCalculations.CpuUtilization(previous, new(5, 9, 20), 1),
            CalculationStatus.Invalid, "CpuCounterReset");
        AssertMissing(SystemMetricCalculations.CpuUtilization(previous, new(5, 20, 9), 1),
            CalculationStatus.Invalid, "CpuCounterReset");
    }

    [TestMethod]
    public void CpuImpossibleSnapshotsAndDeltasAreRejected()
    {
        AssertMissing(SystemMetricCalculations.CpuUtilization(null, new(11, 10, 10), 1),
            CalculationStatus.Invalid, "InvalidCpuCounters");
        AssertMissing(SystemMetricCalculations.CpuUtilization(new(11, 10, 10), new(20, 30, 20), 1),
            CalculationStatus.Invalid, "InvalidCpuCounters");
        AssertMissing(SystemMetricCalculations.CpuUtilization(new(0, 100, 0), new(50, 110, 100), 1),
            CalculationStatus.Invalid, "InvalidCpuCounterDelta");
    }

    [TestMethod]
    public void CpuLargeAbsoluteCountersPreserveSmallDeltasAndDoNotOverflow()
    {
        Assert.AreEqual(75d, SystemMetricCalculations.CpuUtilization(
            new(100, ulong.MaxValue - 10, ulong.MaxValue - 10),
            new(105, ulong.MaxValue, ulong.MaxValue), 1).Value);
        Assert.AreEqual(100d, SystemMetricCalculations.CpuUtilization(
            new(0, 0, 0), new(0, ulong.MaxValue, ulong.MaxValue), 1).Value);
    }

    [TestMethod]
    [DataRow(16, 4, 75)]
    [DataRow(16, 16, 0)]
    [DataRow(16, 0, 100)]
    public void PhysicalMemoryGoldenSnapshots(int total, int available, int expected)
    {
        var result = SystemMetricCalculations.PhysicalMemoryUsedPercent((ulong)total, (ulong)available);
        Assert.AreEqual(CalculationStatus.Valid, result.Status);
        Assert.AreEqual((double)expected, result.Value);
    }

    [TestMethod]
    [DataRow(16, 4, 12)]
    [DataRow(16, 16, 0)]
    [DataRow(16, 0, 16)]
    public void PhysicalMemoryAmountsPreserveGiBAndRealZero(int total, int available, int used)
    {
        var amounts = SystemMetricCalculations.PhysicalMemoryGiB((ulong)total << 30, (ulong)available << 30);
        Assert.AreEqual((double)total, amounts.Total.Value);
        Assert.AreEqual((double)available, amounts.Available.Value);
        Assert.AreEqual((double)used, amounts.Used.Value);
    }

    [TestMethod]
    public void PhysicalMemoryAmountsRejectBadSnapshotsAndSubtractBeforeRounding()
    {
        foreach (var (total, available) in new[] { (0UL, 0UL), (0UL, 1UL), (10UL, 11UL) })
        {
            var invalid = SystemMetricCalculations.PhysicalMemoryGiB(total, available);
            foreach (var value in new[] { invalid.Total, invalid.Available, invalid.Used })
            { AssertMissing(value, CalculationStatus.Invalid, "InvalidPhysicalMemorySnapshot"); }
        }
        var amounts = SystemMetricCalculations.PhysicalMemoryGiB(ulong.MaxValue, ulong.MaxValue - 1);
        Assert.AreEqual(1 / 1073741824d, amounts.Used.Value); // Rounding inputs first would lose the one-byte difference.
        Assert.IsTrue(double.IsFinite(amounts.Total.Value!.Value));
    }

    [TestMethod]
    public void PhysicalMemoryBadDataDoesNotUnderflowOrInventAValue()
    {
        AssertMissing(SystemMetricCalculations.PhysicalMemoryUsedPercent(0, 0),
            CalculationStatus.Invalid, "InvalidPhysicalMemorySnapshot");
        AssertMissing(SystemMetricCalculations.PhysicalMemoryUsedPercent(10, 11),
            CalculationStatus.Invalid, "InvalidPhysicalMemorySnapshot");
        Assert.AreEqual(100d, SystemMetricCalculations.PhysicalMemoryUsedPercent(ulong.MaxValue, 0).Value);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(50)]
    [DataRow(100)]
    public void BatteryPercentagePreservesValidZero(int percentage)
    {
        byte flags = percentage switch { 0 => 4, 100 => 1, _ => 0 };
        var result = SystemMetricCalculations.BatteryRemainingPercent(flags, (byte)percentage);
        Assert.AreEqual(CalculationStatus.Valid, result.Status);
        Assert.AreEqual((double)percentage, result.Value);
    }

    [TestMethod]
    public void BatteryUnknownStatusPrecedesNoBatteryBit()
    {
        AssertMissing(SystemMetricCalculations.BatteryRemainingPercent(255, 50),
            CalculationStatus.Unavailable, "BatteryStatusUnknown");
        AssertMissing(SystemMetricCalculations.BatteryRemainingPercent(128, 255),
            CalculationStatus.Unavailable, "BatteryAbsent");
        AssertMissing(SystemMetricCalculations.BatteryRemainingPercent(8, 255),
            CalculationStatus.Unavailable, "BatteryPercentageUnknown");
    }

    [TestMethod]
    public void BatteryReservedFlagsAndOutOfRangePercentAreInvalid()
    {
        AssertMissing(SystemMetricCalculations.BatteryRemainingPercent(16, 50),
            CalculationStatus.Invalid, "InvalidBatteryFlags");
        AssertMissing(SystemMetricCalculations.BatteryRemainingPercent(0, 101),
            CalculationStatus.Invalid, "InvalidBatteryPercentage");
        AssertMissing(SystemMetricCalculations.BatteryRemainingPercent(0, 254),
            CalculationStatus.Invalid, "InvalidBatteryPercentage");
    }

    [TestMethod]
    public void CalculationResultCannotForgeMissingZeroOrNonFiniteValue()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MetricCalculation.Valid(double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MetricCalculation.Valid(double.PositiveInfinity));
        Assert.ThrowsExactly<ArgumentException>(() => MetricCalculation.Invalid(" "));
        Assert.ThrowsExactly<ArgumentException>(() => MetricCalculation.Unavailable(" "));
    }

    [TestMethod]
    [DataRow(0, CalculationStatus.Valid, 0d, null)]
    [DataRow(1, CalculationStatus.Valid, 1d, null)]
    [DataRow(255, CalculationStatus.Unavailable, null, "AcStatusUnknown")]
    [DataRow(2, CalculationStatus.Invalid, null, "InvalidAcStatus")]
    [DataRow(254, CalculationStatus.Invalid, null, "InvalidAcStatus")]
    public void AcConnectionPreservesOfflineAndUnknownSeparately(int raw, CalculationStatus status, double? value, string? reason)
    {
        var result = SystemMetricCalculations.AcConnected((byte)raw);
        Assert.AreEqual(status, result.Status); Assert.AreEqual(value, result.Value); Assert.AreEqual(reason, result.ReasonCode);
    }

    [TestMethod]
    [DataRow(0, CalculationStatus.Valid, 0d, null)]
    [DataRow(8, CalculationStatus.Valid, 1d, null)]
    [DataRow(9, CalculationStatus.Valid, 1d, null)]
    [DataRow(128, CalculationStatus.Unavailable, null, "BatteryAbsent")]
    [DataRow(255, CalculationStatus.Unavailable, null, "BatteryStatusUnknown")]
    [DataRow(16, CalculationStatus.Invalid, null, "InvalidBatteryFlags")]
    public void ChargingUsesFlagsWithoutInventingChargeOrDischargeRate(int flags, CalculationStatus status, double? value, string? reason)
    {
        var result = SystemMetricCalculations.BatteryCharging((byte)flags);
        Assert.AreEqual(status, result.Status); Assert.AreEqual(value, result.Value); Assert.AreEqual(reason, result.ReasonCode);
    }

    [TestMethod]
    public void LogicalVolumeGiBValidatesSignedBoundsAndPreservesTrueZeroAvailability()
    {
        Assert.AreEqual(1024d, SystemMetricCalculations.LogicalVolumeGiB(1L << 40, 256L << 30).Value);
        Assert.AreEqual(256d, SystemMetricCalculations.LogicalVolumeGiB(1L << 40, 256L << 30, availableSpace: true).Value);
        Assert.AreEqual(0d, SystemMetricCalculations.LogicalVolumeGiB(100, 0, availableSpace: true).Value);
        Assert.AreEqual(1d / 1073741824d, SystemMetricCalculations.LogicalVolumeGiB(1, 1).Value);
        Assert.IsTrue(double.IsFinite(SystemMetricCalculations.LogicalVolumeGiB(long.MaxValue, long.MaxValue).Value!.Value));
        foreach (var (total, available) in new (long, long)[] { (0, 0), (-1, 0), (100, -1), (100, 101), (long.MaxValue, long.MinValue) })
        {
            AssertMissing(SystemMetricCalculations.LogicalVolumeGiB(total, available), CalculationStatus.Invalid, "InvalidVolumeSpaceSnapshot");
            AssertMissing(SystemMetricCalculations.LogicalVolumeGiB(total, available, availableSpace: true), CalculationStatus.Invalid, "InvalidVolumeSpaceSnapshot");
        }
    }

    private static void AssertMissing(MetricCalculation result, CalculationStatus status, string reason)
    {
        Assert.AreEqual(status, result.Status);
        Assert.IsNull(result.Value);
        Assert.AreEqual(reason, result.ReasonCode);
    }
}
