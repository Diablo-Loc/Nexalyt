namespace Nexalyt.Contracts;

// EndQpc is a completion timestamp, not the point when an operation began.
public enum StallSource { Dpc, Isr, HardFault, Read, Write }
public sealed record StallPeak(StallSource Kind, long EndQpc, double Milliseconds, string? Name, int Pid, int Bytes);
public sealed record StallTrace(long StartQpc, long Frequency, StallPeak[] Peaks, bool Partial)
{
    public const int Capacity = 480;

    public void Validate(double duration)
    {
        if (Frequency != System.Diagnostics.Stopwatch.Frequency || StartQpc <= 0 ||
            Peaks is null || Peaks.Length > Capacity || Peaks.Any(p => p is null ||
            !Enum.IsDefined(p.Kind) || p.EndQpc < StartQpc || (p.EndQpc - StartQpc) / (double)Frequency > duration + .01 ||
            !double.IsFinite(p.Milliseconds) || p.Milliseconds is <= 0 or > 35000 ||
            p.Pid < 0 || p.Bytes < 0 || p.Name is not null && !LatencyProtocol.SafeName(p.Name) ||
            p.Kind is StallSource.Dpc or StallSource.Isr && p.Pid != 0))
        { throw new InvalidDataException("StallTraceRejected"); }
    }
}

public sealed record LatencyModuleRow(string Module, long DpcCount, long IsrCount, double TotalUs, double MaximumUs)
{
    public double? HighestDpcUs { get; init; }
    public double? HighestIsrUs { get; init; }
}
public sealed record LatencyIsrClass(int Opcode, int Version, int ReturnValue, long Count, double TotalUs, double MaximumUs);
public sealed record LatencyProcessRow(int ProcessId, int Instance, string Process, long HardFaults);
public sealed record LatencyCpuActivity(double FromSeconds, double ToSeconds, int ProcessId, long CreatedUtcTicks, string Process, double CpuPercent);
public sealed record LatencyInterval(int Second, long DpcCount, long IsrCount, double HighestDpcUs, double HighestIsrUs, string? PeakDriver, long HardFaults, int? ProcessId, int? ProcessInstance, string? Process, long ProcessHardFaults);
public sealed record LatencyCpuRow(int Cpu, long DpcCount, long IsrCount, double TotalUs, double MaximumUs)
{
    public double? HighestDpcUs { get; init; }
    public double? HighestIsrUs { get; init; }
}
public sealed record LatencyReport(int Schema, Guid Nonce, DateTimeOffset StartedUtc, double DurationSeconds,
    string StopReason, long EventsRead, long EventsLost, long BuffersLost, bool SessionStopped, bool Limited, long InvalidEvents,
    long UnmappedRoutines, long UnknownProcessFaults, long DpcCount, long IsrCount, long HardFaults,
    double HighestDpcUs, double HighestIsrUs, LatencyModuleRow[] Modules, LatencyProcessRow[] Processes, LatencyCpuRow[] Cpus)
{
    public LatencyIsrClass[] IsrClasses { get; init; } = [];
    public bool IsrClassesComplete { get; init; }
    public int RequestedDurationSeconds { get; init; } = LatencyProtocol.DurationSeconds;
    public int TimelineBucketSeconds { get; init; } = 1;
    public LatencyCpuActivity[] CpuActivity { get; init; } = [];
    public bool CpuCoveragePartial { get; init; }
    public LatencyInterval[] Timeline { get; init; } = [];
    public bool TimelineTruncated { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public StallTrace? Gaming { get; init; }
    public bool ClockDiscontinuous { get; init; }
    public bool Complete => StopReason == "DurationElapsed" && DurationSeconds >= RequestedDurationSeconds - .5 && EventsLost == 0 && BuffersLost == 0 && SessionStopped && !Limited && InvalidEvents == 0 && !TimelineTruncated && !ClockDiscontinuous;
}

public static class LatencyProtocol
{
    public const int MaximumWireBytes = 96 * 1024;
    public const int MaximumEvents = 1_000_000;
    public const int MaximumAggregates = 4096;
    public const int DurationSeconds = 30;
    public const int MaximumDurationSeconds = 300;
    public const int MaximumElapsedSeconds = MaximumDurationSeconds + 10;
    public static bool IsDuration(int seconds) => seconds is 30 or 120 or 300;
    public static int BucketSeconds(int seconds) => seconds switch { 30 => 1, 120 => 4, 300 => 10, _ => throw new ArgumentOutOfRangeException(nameof(seconds)) };
    public static byte[] GamingCommand() => [0x47, 0x41, 0x4D, 0x45, 1];
    public static byte[] StartCommand(int seconds)
    {
        if (!IsDuration(seconds)) { throw new ArgumentOutOfRangeException(nameof(seconds)); }
        var bytes = new byte[5]; bytes[0] = 1;
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(1), seconds); return bytes;
    }
    public static int ReadStartCommand(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != 5 || bytes[0] != 1) { throw new System.IO.InvalidDataException("LatencyStartRejected"); }
        var seconds = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(bytes[1..]);
        if (!IsDuration(seconds)) { throw new System.IO.InvalidDataException("LatencyDurationRejected"); } return seconds;
    }
    public static string SessionName(Guid nonce) => nonce == Guid.Empty ? throw new ArgumentException("Missing nonce", nameof(nonce)) : "Nexalyt-Latency-" + nonce.ToString("N");
    public static bool SafeName(string? value) => value is { Length: > 0 and <= 128 } && !value.Any(c => char.IsControl(c) || c is '/' or '\\' or ':');
    public static byte[] Encode(LatencyReport report)
    {
        Validate(report, report.Nonce);
        var payload = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(report);
        while (payload.Length > MaximumWireBytes)
        {
            if (report.Gaming is { Peaks.Length: > 0 } trace)
            {
                report = report with { Gaming = trace with { Partial = true, Peaks = trace.Peaks[..(trace.Peaks.Length * 3 / 4)] } };
                payload = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(report);
                continue;
            }
            // UTF-16 names can expand under JSON escaping. Preserve global totals
            // and disclose row truncation instead of losing the complete receipt.
            report = report with { Limited = true, Modules = report.Modules[..(report.Modules.Length / 2)],
                Processes = report.Processes[..(report.Processes.Length / 2)], Cpus = report.Cpus[..(report.Cpus.Length / 2)],
                Timeline = report.Modules.Length + report.Processes.Length + report.Cpus.Length == 0 ? report.Timeline[..(report.Timeline.Length / 2)] : report.Timeline,
                TimelineTruncated = report.TimelineTruncated || report.Modules.Length + report.Processes.Length + report.Cpus.Length == 0,
                CpuActivity = report.CpuActivity[..(report.CpuActivity.Length / 2)], CpuCoveragePartial = true };
            payload = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(report);
        }
        return payload;
    }
    public static void Validate(LatencyReport report, Guid nonce)
    {
        static bool Count(long value) => value is >= 0 and <= MaximumEvents;
        static bool Time(double value) => double.IsFinite(value) && value is >= 0 and <= 35_000_000;
        static bool Total(double value) => double.IsFinite(value) && value is >= 0 and <= 35_000_000_000_000;
        if (report is null || report.Schema is not (1 or 2 or 3) || report.Nonce != nonce || nonce == Guid.Empty ||
            report.StartedUtc.Offset != TimeSpan.Zero || report.StartedUtc > DateTimeOffset.UtcNow.AddSeconds(5) ||
            !double.IsFinite(report.DurationSeconds) || report.DurationSeconds < 0 || report.DurationSeconds > report.RequestedDurationSeconds + 10 ||
            !IsDuration(report.RequestedDurationSeconds) || report.TimelineBucketSeconds != BucketSeconds(report.RequestedDurationSeconds) ||
            report.Schema < 3 && (report.RequestedDurationSeconds != DurationSeconds || report.TimelineBucketSeconds != 1) ||
            report.StopReason is not ("DurationElapsed" or "Cancelled" or "ParentExited" or "LostEvents" or "EventLimit" or "ResourceLimit" or "ReadFailed") ||
            !Count(report.EventsRead) || !Count(report.InvalidEvents) || !Count(report.UnmappedRoutines) || !Count(report.UnknownProcessFaults) ||
            report.InvalidEvents > report.EventsRead || report.UnmappedRoutines > report.DpcCount + report.IsrCount || report.UnknownProcessFaults > report.HardFaults ||
            !Count(report.DpcCount) || !Count(report.IsrCount) || !Count(report.HardFaults) || report.DpcCount + report.IsrCount + report.HardFaults > report.EventsRead ||
            report.EventsLost < 0 || report.BuffersLost < 0 ||
            report.DpcCount == 0 && report.HighestDpcUs != 0 || report.IsrCount == 0 && report.HighestIsrUs != 0 || !Time(report.HighestDpcUs) || !Time(report.HighestIsrUs) ||
            report.CpuActivity is null || report.CpuActivity.Length > 128 || report.Schema == 1 && report.CpuActivity.Length != 0 ||
            report.Timeline is null || report.Timeline.Length > 40 || report.Schema == 1 && report.Timeline.Length != 0 ||
            report.Modules is null || report.Processes is null || report.Cpus is null || report.Modules.Length > 128 || report.Processes.Length > 128 || report.Cpus.Length > 256)
        { throw new InvalidDataException("LatencyReportRejected"); }
        report.Gaming?.Validate(report.DurationSeconds);
        if (report.IsrClasses is null || report.IsrClasses.Length > 16 || report.Schema < 3 && (report.IsrClasses.Length != 0 || report.IsrClassesComplete) ||
            report.IsrClasses.Any(row => row is null || row.Opcode is not (50 or 67) || row.Version is < 0 or > 255 || row.ReturnValue is < 0 or > 255 ||
                !Count(row.Count) || row.Count == 0 || !Total(row.TotalUs) || !Time(row.MaximumUs) || row.MaximumUs > report.HighestIsrUs || row.MaximumUs > row.TotalUs) ||
            report.IsrClasses.Select(row => (row.Opcode, row.Version, row.ReturnValue)).Distinct().Count() != report.IsrClasses.Length ||
            report.IsrClasses.Sum(row => row.Count) > report.IsrCount || report.IsrClassesComplete && report.IsrClasses.Sum(row => row.Count) != report.IsrCount)
        { throw new InvalidDataException("LatencyIsrClassesRejected"); }
        if (report.CpuActivity.Any(row => row is null || !double.IsFinite(row.FromSeconds) || !double.IsFinite(row.ToSeconds) || row.FromSeconds < 0 || row.ToSeconds <= row.FromSeconds || row.ToSeconds > report.DurationSeconds ||
            row.ProcessId <= 0 || row.CreatedUtcTicks <= 0 || row.CreatedUtcTicks > DateTimeOffset.UtcNow.AddSeconds(5).UtcTicks || !SafeName(row.Process) || !double.IsFinite(row.CpuPercent) || row.CpuPercent is < 0 or > 100))
        { throw new InvalidDataException("LatencyCpuActivityRejected"); }
        if (report.Timeline.Any(row => row is null || row.Second < 0 || row.Second >= report.RequestedDurationSeconds + 10 || row.Second % report.TimelineBucketSeconds != 0 || row.Second > report.DurationSeconds ||
            !Count(row.DpcCount) || !Count(row.IsrCount) || !Count(row.HardFaults) || !Count(row.ProcessHardFaults) ||
            !Time(row.HighestDpcUs) || !Time(row.HighestIsrUs) || row.HighestDpcUs > report.HighestDpcUs || row.HighestIsrUs > report.HighestIsrUs ||
            row.DpcCount == 0 && row.HighestDpcUs != 0 || row.IsrCount == 0 && row.HighestIsrUs != 0 ||
            row.PeakDriver is not null && !SafeName(row.PeakDriver) || row.ProcessHardFaults > row.HardFaults ||
            (row.Process is null ? row.ProcessId is not null || row.ProcessInstance is not null || row.ProcessHardFaults != 0 : !SafeName(row.Process) || row.ProcessId is not > 0 || row.ProcessInstance is not > 0)) ||
            report.Timeline.Select(row => row.Second).Distinct().Count() != report.Timeline.Length ||
            !report.Timeline.Select(row => row.Second).SequenceEqual(report.Timeline.Select(row => row.Second).Order()) ||
            report.Timeline.Sum(row => row.DpcCount) > report.DpcCount || report.Timeline.Sum(row => row.IsrCount) > report.IsrCount || report.Timeline.Sum(row => row.HardFaults) > report.HardFaults)
        { throw new InvalidDataException("LatencyTimelineRejected"); }
        if (report.Schema >= 2 && !report.TimelineTruncated &&
            (report.Timeline.Sum(row => row.DpcCount) != report.DpcCount || report.Timeline.Sum(row => row.IsrCount) != report.IsrCount || report.Timeline.Sum(row => row.HardFaults) != report.HardFaults))
        { throw new InvalidDataException("LatencyTimelineIncomplete"); }
        bool Peaks(double? dpc, double? isr, long dpcCount, long isrCount, double maximum) =>
            dpc is null && isr is null || dpc is { } d && isr is { } i && Time(d) && Time(i) &&
                d <= report.HighestDpcUs && i <= report.HighestIsrUs && (dpcCount != 0 || d == 0) && (isrCount != 0 || i == 0) && Math.Max(d, i) == maximum;
        if (report.Modules.Any(row => row is null || !Peaks(row.HighestDpcUs, row.HighestIsrUs, row.DpcCount, row.IsrCount, row.MaximumUs)) ||
            report.Cpus.Any(row => row is null || !Peaks(row.HighestDpcUs, row.HighestIsrUs, row.DpcCount, row.IsrCount, row.MaximumUs)))
        { throw new InvalidDataException("LatencySeparatePeaksRejected"); }
        if (report.Modules.Any(row => row is null || !SafeName(row.Module) || !Count(row.DpcCount) || !Count(row.IsrCount) || !Total(row.TotalUs) || !Time(row.MaximumUs) || row.MaximumUs > row.TotalUs || row.MaximumUs > Math.Max(report.HighestDpcUs, report.HighestIsrUs)) ||
            report.Processes.Any(row => row is null || row.ProcessId <= 0 || row.Instance <= 0 || !SafeName(row.Process) || !Count(row.HardFaults)) ||
            report.Cpus.Any(row => row is null || row.Cpu is < 0 or >= 4096 || !Count(row.DpcCount) || !Count(row.IsrCount) || !Total(row.TotalUs) || !Time(row.MaximumUs) || row.MaximumUs > row.TotalUs || row.MaximumUs > Math.Max(report.HighestDpcUs, report.HighestIsrUs)) ||
            report.Modules.Select(row => row.Module).Distinct(StringComparer.OrdinalIgnoreCase).Count() != report.Modules.Length ||
            report.Processes.Select(row => (row.ProcessId, row.Instance)).Distinct().Count() != report.Processes.Length || report.Cpus.Select(row => row.Cpu).Distinct().Count() != report.Cpus.Length ||
            report.Modules.Sum(row => row.DpcCount + row.IsrCount) + report.UnmappedRoutines > report.DpcCount + report.IsrCount ||
            report.Processes.Sum(row => row.HardFaults) + report.UnknownProcessFaults > report.HardFaults ||
            report.Modules.Sum(row => row.DpcCount) > report.DpcCount || report.Modules.Sum(row => row.IsrCount) > report.IsrCount ||
            report.Processes.Sum(row => row.HardFaults) > report.HardFaults || report.Cpus.Sum(row => row.DpcCount) > report.DpcCount || report.Cpus.Sum(row => row.IsrCount) > report.IsrCount)
        { throw new InvalidDataException("LatencyAggregateRejected"); }
    }
}
