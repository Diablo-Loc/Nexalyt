using Nexalyt.Domain;

namespace Nexalyt.Modules.Telemetry;

public readonly record struct CpuSnapshot(CpuCounters Counters, int ProcessorGroupCount);

public readonly record struct PhysicalMemorySnapshot(ulong TotalBytes, ulong AvailableBytes);

public readonly record struct BatterySnapshot(byte Flags, byte RemainingPercent, byte AcLineStatus = byte.MaxValue);

// Typed synchronous read seam. No handles, arbitrary commands, paths or writer methods.
public interface IWindowsSystemReader
{
    WindowsReadResult<CpuSnapshot> ReadCpu();
    WindowsReadResult<PhysicalMemorySnapshot> ReadPhysicalMemory();
    WindowsReadResult<BatterySnapshot> ReadBattery();
}

public sealed record WindowsReadResult<T> where T : struct
{
    public WindowsReadResult(T value)
    {
        Value = value;
    }

    public T? Value { get; }
    public string? Reason { get; }

    public WindowsReadResult(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        Reason = reason;
    }
}
