namespace Nexalyt.Domain;

// Kernel ticks include idle ticks. Supplied data only: no OS access in this type.
public readonly record struct CpuCounters(ulong IdleTicks, ulong KernelTicks, ulong UserTicks);

public static class SystemMetricCalculations
{
    // The caller must pair samples from one session/device/scope. A group-aware
    // adapter requires a separate design; never call a group value whole-machine.
    public static MetricCalculation CpuUtilization(CpuCounters? previous, CpuCounters current,
        int processorGroupCount)
    {
        if (processorGroupCount != 1)
        {
            return MetricCalculation.Unavailable("ProcessorGroupScopeUnsupported");
        }

        if (current.IdleTicks > current.KernelTicks)
        {
            return MetricCalculation.Invalid("InvalidCpuCounters");
        }

        if (previous is not { } prior)
        {
            return MetricCalculation.Unavailable("CpuWarmupRequired");
        }

        if (prior.IdleTicks > prior.KernelTicks)
        {
            return MetricCalculation.Invalid("InvalidCpuCounters");
        }

        if (current.IdleTicks < prior.IdleTicks || current.KernelTicks < prior.KernelTicks ||
            current.UserTicks < prior.UserTicks)
        {
            return MetricCalculation.Invalid("CpuCounterReset");
        }

        ulong idle = current.IdleTicks - prior.IdleTicks;
        ulong kernel = current.KernelTicks - prior.KernelTicks;
        ulong user = current.UserTicks - prior.UserTicks;
        if (idle > kernel)
        {
            return MetricCalculation.Invalid("InvalidCpuCounterDelta");
        }

        // Decimal safely covers a sum of two UInt64 deltas; subtract before
        // conversion so small changes to large absolute counters are preserved.
        decimal total = (decimal)kernel + user;
        return total == 0
            ? MetricCalculation.Unavailable("CpuNoCounterProgress")
            : MetricCalculation.Valid((double)(100m * (total - idle) / total));
    }

    // Physical usage only, not commit charge or evidence of a memory leak.
    public static MetricCalculation PhysicalMemoryUsedPercent(ulong totalBytes, ulong availableBytes)
    {
        if (totalBytes == 0 || availableBytes > totalBytes)
        {
            return MetricCalculation.Invalid("InvalidPhysicalMemorySnapshot");
        }

        return MetricCalculation.Valid((double)(100m * (totalBytes - availableBytes) / totalBytes));
    }

    // One physical snapshot, not installed DIMM capacity, commit charge or free-only memory.
    // Subtract bytes before double conversion; GiB quantities have finite double precision.
    public static (MetricCalculation Total, MetricCalculation Available, MetricCalculation Used) PhysicalMemoryGiB(
        ulong totalBytes, ulong availableBytes)
    {
        if (totalBytes == 0 || availableBytes > totalBytes)
        {
            var invalid = MetricCalculation.Invalid("InvalidPhysicalMemorySnapshot");
            return (invalid, invalid, invalid);
        }
        return (MetricCalculation.Valid(totalBytes / 1073741824d),
            MetricCalculation.Valid(availableBytes / 1073741824d),
            MetricCalculation.Valid((totalBytes - availableBytes) / 1073741824d));
    }

    // Quota-sensitive logical-drive values, not physical disk usage or health. No subtraction across snapshots.
    public static MetricCalculation LogicalVolumeGiB(long reportedTotalBytes, long availableToCallerBytes, bool availableSpace = false)
    {
        if (reportedTotalBytes <= 0 || availableToCallerBytes < 0 || availableToCallerBytes > reportedTotalBytes)
        {
            return MetricCalculation.Invalid("InvalidVolumeSpaceSnapshot");
        }
        return MetricCalculation.Valid((availableSpace ? availableToCallerBytes : reportedTotalBytes) / 1073741824d);
    }

    // Power-status byte semantics only; no wear or lifetime inference.
    public static MetricCalculation BatteryRemainingPercent(byte batteryFlags, byte remainingPercent)
    {
        if (ValidateBatteryFlags(batteryFlags) is { } status) { return status; }

        if (remainingPercent == byte.MaxValue)
        {
            return MetricCalculation.Unavailable("BatteryPercentageUnknown");
        }

        return remainingPercent <= 100
            ? MetricCalculation.Valid(remainingPercent)
            : MetricCalculation.Invalid("InvalidBatteryPercentage");
    }

    // Binary state, not charge rate, battery wear, discharge status or estimated lifetime.
    public static MetricCalculation BatteryCharging(byte batteryFlags) => ValidateBatteryFlags(batteryFlags)
        ?? MetricCalculation.Valid((batteryFlags & 8) != 0 ? 1 : 0);

    // AC offline does not prove a battery is present or discharging.
    public static MetricCalculation AcConnected(byte acLineStatus) => acLineStatus switch
    {
        0 or 1 => MetricCalculation.Valid(acLineStatus),
        byte.MaxValue => MetricCalculation.Unavailable("AcStatusUnknown"),
        _ => MetricCalculation.Invalid("InvalidAcStatus"),
    };

    private static MetricCalculation? ValidateBatteryFlags(byte batteryFlags)
    {
        if (batteryFlags == byte.MaxValue)
        {
            return MetricCalculation.Unavailable("BatteryStatusUnknown");
        }

        if ((batteryFlags & 0x70) != 0)
        {
            return MetricCalculation.Invalid("InvalidBatteryFlags");
        }

        if ((batteryFlags & 0x80) != 0)
        {
            return MetricCalculation.Unavailable("BatteryAbsent");
        }

        return null;
    }

}
