using Nexalyt.Contracts;
using Nexalyt.Domain;
namespace Nexalyt.Desktop;
public sealed partial class MainViewModel
{
    internal Nexalyt.Contracts.WindowsDiskStatus? HardwareStorageDisk => _storageHealth?.WindowsVolumeDiskNumber is { } n && _storageHealth.WindowsPhysicalDisk is { BusType: 17 } d
        ? new(n, 17, null, d.CapacityBytes, d.Model) : null;
    internal HardwareTelemetry HardwareTelemetryFor(HardwareComponent component)
    {
        var now = DateTimeOffset.UtcNow;
        var active = State == DashboardState.Ready;
        var memory = Cards.FirstOrDefault(c => c.Capability.MetricId == "memory.physical.available" && c.Quality == MeasurementQuality.Measured && c.Capability.Unit == "GiB" && c.Observation is { } o && now - o.Measurement.TimestampUtc >= TimeSpan.Zero && now - o.Measurement.TimestampUtc <= TimeSpan.FromSeconds(3));
        var cpuAt = PortableSensors is { } portable && PortableCpuTemperature is not null ? now - System.Diagnostics.Stopwatch.GetElapsedTime(portable.SourceQpc)
            : IntelCpu is not null ? now - _time.GetElapsedTime(_intelCpuReceived) : DateTimeOffset.MinValue;
        var gpuRow = FindOverviewGpuCounter(OverviewNvidiaTemperatureKind)?.Observation;
        var gpuAt = gpuRow?.Measurement.TimestampUtc ?? DateTimeOffset.MinValue;
        double? FreshGpu(PerformanceCounterKind kind)
        {
            var observation = FindOverviewGpuCounter(kind)?.Observation;
            return active && observation is { Measurement.Quality: MeasurementQuality.Measured, Measurement.Value: { } value } &&
                observation.AdapterLuid == SelectedOverviewGpu.AdapterLuid && now - observation.Measurement.TimestampUtc is var age && age >= TimeSpan.Zero && age <= TimeSpan.FromSeconds(3) ? value : null;
        }
        var dimms = component == HardwareComponent.Ram ? PortableDimmTemperatures : [];
        var dimmAt = PortableSensors is { } ramFrame && !(ramFrame.FailedGroups ?? []).Contains("Memory")
            ? now - System.Diagnostics.Stopwatch.GetElapsedTime(ramFrame.SourceQpc) : DateTimeOffset.MinValue;
        var qualifiedDimms = active && dimmAt <= now && now - dimmAt <= TimeSpan.FromSeconds(3) && dimms.Length == Overview.MemoryDeviceCount && Overview.MemoryDeviceCount is > 0 and <= 8;
        if (component == HardwareComponent.Ram && qualifiedDimms && dimmAt < cpuAt) { cpuAt = dimmAt; }
        var gpuTemp = gpuRow is { Measurement.Quality: MeasurementQuality.Measured } && now - gpuAt >= TimeSpan.Zero && now - gpuAt <= TimeSpan.FromSeconds(3) ? gpuRow.Measurement.Value : null;
        return new(component == HardwareComponent.Gpu ? gpuAt : component == HardwareComponent.Disk ? now : cpuAt,
            active ? DiagnosticCpuTemperature : null, active ? gpuTemp : null, SelectedOverviewGpu.AdapterLuid,
            active && memory?.NumericValue is { } gib ? gib * 1024 : null, PortableCpuPower ?? IntelCpu?.PackageW,
            FreshGpu(PerformanceCounterKind.NvidiaPower), PortableCpuClock ?? CpuReportedMhz, FreshGpu(PerformanceCounterKind.NvidiaCoreClock),
            component == HardwareComponent.Disk ? "Tệp thử riêng · chưa có cảm biến nhiệt ổ ánh xạ còn mới" : component == HardwareComponent.Gpu ? "Exact selected GPU LUID · " + (gpuRow?.Measurement.Source ?? "no temperature") : DiagnosticCpuTemperatureSource)
        { CpuJunctionC = HardwareSafety.CpuJunction(OverviewCpuModel), RamC = qualifiedDimms ? dimms.Max(d => d.Celsius) : null, RamSensors = qualifiedDimms ? dimms.Length : 0, InstalledDimms = Overview.MemoryDeviceCount,
          GpuMemoryC = FreshGpu(PerformanceCounterKind.NvidiaMemoryJunctionTemperature) ?? FreshGpu(PerformanceCounterKind.NvidiaMemoryTemperature),
          CpuPercent = active ? Cards.FirstOrDefault(c => c.Capability.MetricId == "cpu.utilization" && c.Quality == MeasurementQuality.Measured && c.Observation is { } o && now - o.Measurement.TimestampUtc >= TimeSpan.Zero && now - o.Measurement.TimestampUtc <= TimeSpan.FromSeconds(3))?.NumericValue : null,
          GpuPercent = active ? FreshGpu(PerformanceCounterKind.NvidiaUtilization) : null };
    }
}
