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
            : frame.Status == "Partial" ? "Cảm biến phần cứng · dữ liệu một phần · chỉ đọc"
            : frame.Elevated ? "Cảm biến phần cứng · quyền nâng cao · chỉ đọc"
            : "Cảm biến cơ bản · bật quyền nâng cao để đọc nhiệt CPU và bo mạch khi được hỗ trợ.");
        _presentedPortableSensors = null;
        foreach (var name in new[] { nameof(PortableSensorStatus), nameof(OverviewCpuTemperature), nameof(OverviewCpuPower), nameof(OverviewCpuThermalHint), nameof(OverviewCpuClock), nameof(OverviewCpuClockKind), nameof(OverviewCpuClockHint), nameof(OverviewDimmTemperatures), nameof(OverviewDimmTemperatureHint) })
        { PropertyChanged?.Invoke(this, new(name)); }
        if (frame is not null)
        { IntelCpuSampled?.Invoke(frame.SourceQpc, PortableCpuTemperature, PortableCpuPower, null); }
    }

    private IEnumerable<PortableSensorValue> PortableCpuValues => PortableSensors?.Sensors.Where(s =>
        s.Device.StartsWith("/intelcpu/", StringComparison.Ordinal) || s.Device.StartsWith("/amdcpu/", StringComparison.Ordinal)) ?? [];
    private double? PortableCpuTemperature => CpuPackageValue(PortableCpuValues, "Temperature");
    private double? PortableCpuPower => CpuPackageValue(PortableCpuValues, "Power");
    private OverviewDimmReading[] PortableDimmTemperatures => DimmTemperatures(PortableSensors?.Sensors ?? []);
    internal static OverviewDimmReading[] DimmTemperatures(IEnumerable<PortableSensorValue> sensors) => sensors
        .Where(s => s.Device.StartsWith("/memory/dimm/", StringComparison.Ordinal) && s.Kind == "Temperature" &&
            (s.RawId ?? s.Id).EndsWith("/temperature/0", StringComparison.Ordinal) && s.Value is >= 0 and <= 125)
        .GroupBy(s => s.Device, StringComparer.Ordinal).Where(g => g.Count() == 1).OrderBy(g => g.Key, StringComparer.Ordinal).Take(8)
        .Select(g => new OverviewDimmReading(g.Single().Name, FormatMetricNumber(g.Single().Value!.Value),
            "LibreHardwareMonitor · nhiệt module RAM · " + g.Key + " · Chưa xác minh khe vật lý.") { Celsius = g.Single().Value!.Value }).ToArray();
    private double? PortableCpuClock => CpuCoreClock(PortableCpuValues);
    internal static double? CpuCoreClock(IEnumerable<PortableSensorValue> source) => source.Where(s => s.Kind == "Clock" && s.Value is not null &&
        (s.Name.StartsWith("CPU Core", StringComparison.Ordinal) || s.Name.StartsWith("Core #", StringComparison.Ordinal) ||
         s.Name.StartsWith("P-Core #", StringComparison.Ordinal) || s.Name.StartsWith("E-Core #", StringComparison.Ordinal)) &&
        !s.Name.Contains("Effective", StringComparison.OrdinalIgnoreCase))
        .Select(s => s.Value).DefaultIfEmpty().Max();

    internal static double? CpuPackageValue(IEnumerable<PortableSensorValue> source, string kind)
    {
        string[] names = kind == "Temperature" ? ["CPU Package", "Core (Tdie)", "Core (Tctl/Tdie)", "CPU (Tctl/Tdie)", "CPU Die (average)", "CPU Cores (Tdie)"] : ["CPU Package", "Package"];
        var candidates = source.Where(s => s.Kind == kind && s.Value is not null && (kind != "Power" || s.Value >= 0) && names.Contains(s.Name, StringComparer.Ordinal));
        // Do not silently sum package/core rails or merge multiple physical CPUs.
        var devices = candidates.GroupBy(s => s.Device).ToArray();
        if (devices.Length != 1) { return null; }
        foreach (var name in names)
        {
            var match = devices[0].Where(s => s.Name == name).ToArray();
            if (match.Length == 1) { return match[0].Value; }
            if (match.Length > 1) { return null; }
        }
        return null;
    }

    private PortableSensorFrame? _presentedPortableSensors;
    private void AddPortableSensorRows(Dictionary<string, List<SensorDisplayRow>> groups)
    {
        if (PortableSensors is not { } frame) { _presentedPortableSensors = null; return; }
        var newSample = !ReferenceEquals(_presentedPortableSensors, frame);
        if (groups.TryGetValue("CPU", out var cpuRows))
        {
            cpuRows.RemoveAll(row => row.Current == "N/A" &&
                (row.Name == "Nhiệt CPU package" && PortableCpuTemperature is not null ||
                 row.Name == "Công suất CPU package" && PortableCpuPower is not null ||
                 row.Name == "Điện áp CPU" && PortableCpuValues.Any(s => s.Kind == "Voltage" && s.Value is not null)));
        }
        foreach (var sensor in frame.Sensors)
        {
            var unit = PortableSensorProtocol.Unit(sensor.Kind)!;
            var cpu = sensor.Device.StartsWith("/intelcpu/", StringComparison.Ordinal) || sensor.Device.StartsWith("/amdcpu/", StringComparison.Ordinal);
            var group = cpu ? "CPU" : sensor.Device.StartsWith("/mainboard", StringComparison.Ordinal)
                ? groups.Keys.FirstOrDefault(key => key.StartsWith("Bo mạch chủ", StringComparison.Ordinal)) ?? "Bo mạch chủ"
                : sensor.Device.StartsWith("/ram", StringComparison.Ordinal) || sensor.Device.StartsWith("/memory", StringComparison.Ordinal) ? "RAM"
                : sensor.Device.StartsWith("/battery", StringComparison.Ordinal) ? "Pin và nguồn"
                : "Cảm biến · " + sensor.Hardware + " · " + sensor.Device;
            var row = AdvancedSensor(sensor.Name, sensor.Value, unit, "LibreHardwareMonitor 0.9.6 · " + (sensor.RawId ?? sensor.Id) +
                (sensor.Reason == "GpuPowerReferenceUnavailable" ? " · Chưa có giới hạn công suất nguồn để xác minh; xem số đo NVML đã kiểm tra." : ""),
                newSample, sensor.Id);
            AddRow(groups, group, row);
        }
        _presentedPortableSensors = frame;
    }
}
