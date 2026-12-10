namespace Nexalyt.Contracts;

public sealed record LatencyModuleRow(string Module, long DpcCount, long IsrCount, double TotalUs, double MaximumUs);
public sealed record LatencyProcessRow(int ProcessId, int Instance, string Process, long HardFaults);
public sealed record LatencyCpuRow(int Cpu, long DpcCount, long IsrCount, double TotalUs, double MaximumUs);
public sealed record LatencyReport(int Schema, Guid Nonce, DateTimeOffset StartedUtc, double DurationSeconds,
    string StopReason, long EventsRead, long EventsLost, long BuffersLost, bool SessionStopped, bool Limited, long InvalidEvents,
    long UnmappedRoutines, long UnknownProcessFaults, long DpcCount, long IsrCount, long HardFaults,
    double HighestDpcUs, double HighestIsrUs, LatencyModuleRow[] Modules, LatencyProcessRow[] Processes, LatencyCpuRow[] Cpus)
{
    public bool Complete => StopReason == "DurationElapsed" && DurationSeconds >= 29.5 && EventsLost == 0 && BuffersLost == 0 && SessionStopped && !Limited && InvalidEvents == 0;
}

public static class LatencyProtocol
{
    public const int MaximumWireBytes = 96 * 1024;
    public const int MaximumEvents = 1_000_000;
    public const int MaximumAggregates = 4096;
    public const int DurationSeconds = 30;
    public static string SessionName(Guid nonce) => nonce == Guid.Empty ? throw new ArgumentException("Missing nonce", nameof(nonce)) : "Nexalyt-Latency-" + nonce.ToString("N");
    public static bool SafeName(string? value) => value is { Length: > 0 and <= 128 } && !value.Any(c => char.IsControl(c) || c is '/' or '\\' or ':');
    public static byte[] Encode(LatencyReport report)
    {
        Validate(report, report.Nonce);
        var payload = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(report);
        while (payload.Length > MaximumWireBytes)
        {
            // UTF-16 names can expand under JSON escaping. Preserve global totals
            // and disclose row truncation instead of losing the complete receipt.
            report = report with { Limited = true, Modules = report.Modules[..(report.Modules.Length / 2)],
                Processes = report.Processes[..(report.Processes.Length / 2)], Cpus = report.Cpus[..(report.Cpus.Length / 2)] };
            payload = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(report);
        }
        return payload;
    }
    public static void Validate(LatencyReport report, Guid nonce)
    {
        static bool Count(long value) => value is >= 0 and <= MaximumEvents;
        static bool Time(double value) => double.IsFinite(value) && value is >= 0 and <= 35_000_000;
        static bool Total(double value) => double.IsFinite(value) && value is >= 0 and <= 35_000_000_000_000;
        if (report is null || report.Schema != 1 || report.Nonce != nonce || nonce == Guid.Empty ||
            report.StartedUtc.Offset != TimeSpan.Zero || report.StartedUtc > DateTimeOffset.UtcNow.AddSeconds(5) ||
            !double.IsFinite(report.DurationSeconds) || report.DurationSeconds is < 0 or > 40 ||
            report.StopReason is not ("DurationElapsed" or "Cancelled" or "ParentExited" or "LostEvents" or "EventLimit" or "ResourceLimit" or "ReadFailed") ||
            !Count(report.EventsRead) || !Count(report.InvalidEvents) || !Count(report.UnmappedRoutines) || !Count(report.UnknownProcessFaults) ||
            report.InvalidEvents > report.EventsRead || report.UnmappedRoutines > report.DpcCount + report.IsrCount || report.UnknownProcessFaults > report.HardFaults ||
            !Count(report.DpcCount) || !Count(report.IsrCount) || !Count(report.HardFaults) || report.DpcCount + report.IsrCount + report.HardFaults > report.EventsRead ||
            report.EventsLost < 0 || report.BuffersLost < 0 ||
            report.DpcCount == 0 && report.HighestDpcUs != 0 || report.IsrCount == 0 && report.HighestIsrUs != 0 || !Time(report.HighestDpcUs) || !Time(report.HighestIsrUs) ||
            report.Modules is null || report.Processes is null || report.Cpus is null || report.Modules.Length > 128 || report.Processes.Length > 128 || report.Cpus.Length > 256)
        { throw new InvalidDataException("LatencyReportRejected"); }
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
