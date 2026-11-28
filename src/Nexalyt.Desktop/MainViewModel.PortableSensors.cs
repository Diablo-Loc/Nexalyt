namespace Nexalyt.Desktop;

public sealed partial class MainViewModel
{
    private PortableSensorFrame? _portableSensors;
    internal PortableSensorFrame? PortableSensors => _portableSensors is { } frame &&
        _time.TimestampFrequency == System.Diagnostics.Stopwatch.Frequency && frame.SourceQpc <= _time.GetTimestamp() &&
        _time.GetElapsedTime(frame.SourceQpc) <= TimeSpan.FromSeconds(4) ? frame : null;
    public string PortableSensorStatus { get; private set; } = "Cảm biến phần cứng chưa khởi động.";

    internal void PresentPortableSensors(PortableSensorFrame? frame, string? status = null)
    {
        _portableSensors = frame;
        PortableSensorStatus = status ?? (frame is null ? "Cảm biến phần cứng đã dừng."
            : frame.Elevated ? "Cảm biến phần cứng · quyền nâng cao · chỉ đọc"
            : "Cảm biến cơ bản · bật quyền nâng cao để đọc nhiệt CPU và bo mạch khi được hỗ trợ.");
        _presentedPortableSensors = null;
        foreach (var name in new[] { nameof(PortableSensorStatus), nameof(OverviewCpuTemperature), nameof(OverviewCpuPower), nameof(OverviewCpuThermalHint), nameof(OverviewCpuClock), nameof(OverviewCpuClockKind), nameof(OverviewCpuClockHint) })
        { PropertyChanged?.Invoke(this, new(name)); }
        if (frame is not null)
        { IntelCpuSampled?.Invoke(frame.SourceQpc, PortableCpuTemperature, PortableCpuPower, null); }
    }

    private IEnumerable<PortableSensorValue> PortableCpuValues => PortableSensors?.Sensors.Where(s =>
        s.Device.StartsWith("/intelcpu/", StringComparison.Ordinal) || s.Device.StartsWith("/amdcpu/", StringComparison.Ordinal)) ?? [];
    private double? PortableCpuTemperature => CpuPackageValue(PortableCpuValues, "Temperature");
    private double? PortableCpuPower => CpuPackageValue(PortableCpuValues, "Power");
    private double? PortableCpuClock => PortableCpuValues.Where(s => s.Kind == "Clock" && s.Value is not null && s.Name.StartsWith("CPU Core", StringComparison.Ordinal))
        .Select(s => s.Value).DefaultIfEmpty().Max();

    internal static double? CpuPackageValue(IEnumerable<PortableSensorValue> source, string kind)
    {
        var candidates = source.Where(s => s.Kind == kind && s.Value is not null &&
            (s.Name == "CPU Package" || kind == "Temperature" && s.Name is "Core (Tctl/Tdie)" or "CPU (Tctl/Tdie)" or "CPU Die (average)" or "CPU Cores (Tdie)"));
        // Do not silently sum package/core rails or merge multiple physical CPUs.
        var devices = candidates.GroupBy(s => s.Device).ToArray();
        return devices.Length == 1 ? devices[0].Select(s => s.Value).Max() : null;
    }

    private PortableSensorFrame? _presentedPortableSensors;
    private void AddPortableSensorRows(Dictionary<string, List<SensorDisplayRow>> groups)
    {
        if (PortableSensors is not { } frame) { _presentedPortableSensors = null; return; }
        var newSample = !ReferenceEquals(_presentedPortableSensors, frame);
        foreach (var sensor in frame.Sensors)
        {
            var unit = sensor.Kind switch { "Temperature" => "°C", "Clock" => "MHz", "Power" => "W", "Voltage" => "V", "Fan" => "RPM", _ => "%" };
            var cpu = sensor.Device.StartsWith("/intelcpu/", StringComparison.Ordinal) || sensor.Device.StartsWith("/amdcpu/", StringComparison.Ordinal);
            var group = cpu ? "CPU · " + sensor.Hardware : "Cảm biến · " + sensor.Hardware + " · " + sensor.Device;
            var row = AdvancedSensor(sensor.Name, sensor.Value, unit, "LibreHardwareMonitor 0.9.6 · " + sensor.Id,
                newSample, sensor.Id);
            AddRow(groups, group, row);
        }
        _presentedPortableSensors = frame;
    }
}
