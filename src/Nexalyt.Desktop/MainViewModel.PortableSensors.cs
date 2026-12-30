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
        var nextStatus = status ?? (frame is null ? "Cảm biến phần cứng đã dừng."
            : frame.Status == "Starting" ? "Đang nhận diện cảm biến phần cứng · chưa có số đo mới."
            : frame.FailedGroups is { Length: > 0 } failed ? "Cảm biến một phần · nhóm chưa khởi tạo được: " + string.Join(", ", failed)
            : frame.Status == "Partial" ? "Cảm biến phần cứng · dữ liệu một phần · chỉ đọc"
            : frame.Elevated ? "Cảm biến phần cứng · quyền nâng cao · chỉ đọc"
            : "Cảm biến cơ bản · bật quyền nâng cao để đọc nhiệt CPU và bo mạch khi được hỗ trợ.");
        if (frame is null && _portableSensors is null && PortableSensorStatus == nextStatus) { return; }
        _portableSensors = frame;
        PortableSensorStatus = nextStatus;
        // Keep the last rendered identity until the table consumes the transition.
        // An unavailable source must also invalidate a table with unchanged Live history.
        if (_presentedPortableSensors is not null && PortableSensors is null) { RefreshSensorPage(); }
        RefreshOverviewGpuChoices();
        foreach (var name in new[] { nameof(PortableSensorStatus), nameof(OverviewCpuTemperature), nameof(OverviewCpuPower), nameof(OverviewCpuThermalHint), nameof(OverviewCpuClock), nameof(OverviewCpuClockKind), nameof(OverviewCpuClockHint), nameof(OverviewDimmTemperatures), nameof(OverviewDimmTemperatureHint) })
        { PropertyChanged?.Invoke(this, new(name)); }
        if (frame is not null)
        { IntelCpuSampled?.Invoke(frame.SourceQpc, PortableCpuTemperature, PortableCpuPower, null); }
    }

    private IEnumerable<PortableSensorValue> SelectedPortableGpuSensors => SelectedOverviewGpu.PortableDevice is { } device
        ? PortableSensors?.Sensors.Where(sensor => sensor.Device == device) ?? [] : [];
    internal static double? PortableGpuValue(IEnumerable<PortableSensorValue> sensors, string kind, string name)
    {
        var matches = sensors.Where(sensor => sensor.Kind == kind && sensor.Name == name).ToArray();
        // The caller supplies one exact source device. Never choose between duplicate channels.
        return matches.Length == 1 && PortableSensorProtocol.ValidValue(kind, matches[0].Value) ? matches[0].Value : null;
    }
    internal static double? PortableGpuLoad(IEnumerable<PortableSensorValue> source)
    {
        var sensors = source.ToArray();
        if (sensors.Select(s => s.Device).Distinct().Count() != 1) { return null; }
        var core = PortableGpuValue(sensors, "Load", "GPU Core");
        if (core is not null) { return core; }
        // The pinned Intel integrated implementation exposes D3D engine nodes, not
        // a channel called GPU Core. These nodes belong to this one source device.
        if (sensors.Length == 0 ||
            !sensors[0].Device.StartsWith("/gpu-intel-integrated/", StringComparison.Ordinal)) { return null; }
        return sensors.Where(s => s.Kind == "Load" && s.Value is not null && PortableSensorProtocol.ValidValue("Load", s.Value))
            .Select(s => s.Value).DefaultIfEmpty().Max();
    }
    private (double? Used, double? Total, string Label) PortableGpuMemory
    {
        get
        {
            foreach (var (used, total, label) in new[] { ("GPU Memory Used", "GPU Memory Total", "VRAM dùng / tổng · LHM"),
                ("D3D Dedicated Memory Used", "D3D Dedicated Memory Total", "VRAM dùng / tổng · LHM"),
                ("D3D Shared Memory Used", "D3D Shared Memory Total", "RAM chung dùng / tối đa · LHM") })
            {
                var capacity = PortableGpuValue(SelectedPortableGpuSensors, "SmallData", total);
                if (capacity is not > 0) { continue; }
                var value = PortableGpuValue(SelectedPortableGpuSensors, "SmallData", used);
                return (value >= 0 && value <= capacity ? value : null, capacity, label);
            }
            return (null, null, "Bộ nhớ GPU · nguồn LHM");
        }
    }
    private string PortableGpuText(string kind, string name, string unit) => PortableGpuValue(SelectedPortableGpuSensors, kind, name) is { } value
        ? $"{FormatMetricNumber(value)} {unit}" : "N/A";
    private static string PortableGpuHint => "LibreHardwareMonitor 0.9.6 · thiết bị của nguồn cảm biến đang chọn. Intel tích hợp: tải engine D3D cao nhất. Không ghép theo tên/thứ tự với adapter Windows hoặc phiên game. Công suất thiếu giới hạn xác minh giữ N/A.";
    private void AddPortableGpuChoices(List<OverviewGpuChoice> choices)
    {
        // One working NVML adapter must not hide every other NVIDIA source. Keep
        // each portable device independently selectable; never join by vendor/index.
        var portable = (PortableSensors?.Sensors ?? []).Where(sensor => sensor.Device.StartsWith("/gpu-", StringComparison.Ordinal))
            .GroupBy(sensor => sensor.Device, StringComparer.Ordinal).Take(16).Where(group => group.Select(s => s.Hardware).Distinct().Count() == 1)
            .Select(group => new OverviewGpuChoice("portable:" + group.Key, "", group.First().Hardware + " · LHM", false)
            { PortableDevice = group.Key }).ToArray();
        // Prefer an actual self-contained sensor source over Windows-only metadata. This
        // changes the whole source selection; it does not join unrelated adapters.
        var insert = choices.FindIndex(choice => !choice.UsesNvml);
        choices.InsertRange(insert < 0 ? choices.Count : insert, portable);
        for (var index = 0; index < choices.Count; index++) { choices[index] = choices[index] with { Number = (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) }; }
    }

    private IEnumerable<PortableSensorValue> PortableCpuValues => PortableSensors?.Sensors.Where(s =>
        s.Device.StartsWith("/intelcpu/", StringComparison.Ordinal) || s.Device.StartsWith("/amdcpu/", StringComparison.Ordinal)) ?? [];
    private double? PortableCpuTemperature => CpuPackageValue(PortableCpuValues, "Temperature");
    private double? PortableCpuPower => CpuPackageValue(PortableCpuValues, "Power");
    private OverviewDimmReading[] PortableDimmTemperatures => DimmTemperatures(PortableSensors?.Sensors ?? []);
    internal static IEnumerable<PortableSensorValue> DimmReadings(IEnumerable<PortableSensorValue> sensors) => sensors
        .Where(s => s.Device.StartsWith("/memory/dimm/", StringComparison.Ordinal) && s.Kind == "Temperature" &&
            (s.RawId ?? s.Id).EndsWith("/temperature/0", StringComparison.Ordinal) && s.Value is >= 0 and <= 125)
        .GroupBy(s => s.Device, StringComparer.Ordinal).Where(g => g.Count() == 1).Select(g => g.Single());
    internal static OverviewDimmReading[] DimmTemperatures(IEnumerable<PortableSensorValue> sensors) => DimmReadings(sensors)
        .OrderBy(s => s.Device, StringComparer.Ordinal).Take(8)
        .Select(s => new OverviewDimmReading(s.Name, FormatMetricNumber(s.Value!.Value),
            "LibreHardwareMonitor · nhiệt module RAM · " + s.Device + " · Chưa xác minh khe vật lý.") { Celsius = s.Value!.Value }).ToArray();
    private double? PortableCpuClock => CpuCoreClock(PortableCpuValues);
    internal static double? CpuCoreClock(IEnumerable<PortableSensorValue> source) => source.Where(s => s.Kind == "Clock" && s.Value is not null &&
        (s.Name.StartsWith("CPU Core", StringComparison.Ordinal) || s.Name.StartsWith("Core #", StringComparison.Ordinal) ||
         s.Name.StartsWith("P-Core #", StringComparison.Ordinal) || s.Name.StartsWith("E-Core #", StringComparison.Ordinal)) &&
        !s.Name.Contains("Effective", StringComparison.OrdinalIgnoreCase))
        .Select(s => s.Value).DefaultIfEmpty().Max();

    internal static double? CpuPackageValue(IEnumerable<PortableSensorValue> source, string kind)
    {
        string? device = null;
        var best = int.MaxValue;
        double? value = null;
        foreach (var sensor in source)
        {
            // A missing package on a second CPU must not turn the first CPU into a system total.
            device ??= sensor.Device;
            if (device != sensor.Device) { return null; }
            if (sensor.Kind != kind) { continue; }
            var rank = PortableSensorProtocol.PackageRank(kind, sensor.Name);
            if (rank == int.MaxValue || rank > best) { continue; }
            if (sensor.Value is null || kind == "Power" && sensor.Value < 0 || !PortableSensorProtocol.ValidValue(kind, sensor.Value)) { continue; }
            if (rank == best) { value = null; continue; }
            best = rank;
            value = sensor.Value;
        }
        return value;
    }

    private PortableSensorFrame? _presentedPortableSensors;
    private long? _portableSampleQpc;
    private DateTimeOffset _portableSampleUtc;
    private void AddPortableSensorRows(Dictionary<string, List<SensorDisplayRow>> groups, PortableSensorFrame? frame)
    {
        if (frame is null) { _presentedPortableSensors = null; return; }
        // A reconnect can replay the last sample even after the table was cleared.
        if (_portableSampleQpc > frame.SourceQpc) { _presentedPortableSensors = frame; return; }
        var newSample = _portableSampleQpc != frame.SourceQpc;
        if (newSample)
        {
            _portableSampleQpc = frame.SourceQpc;
            _portableSampleUtc = _time.GetUtcNow() - _time.GetElapsedTime(frame.SourceQpc);
        }
        const string dimmPrefix = "/memory/dimm/";
        var multiplePackages = frame.Sensors.Where(s => IsCpuDevice(s.Device))
            .Select(s => s.Device).Distinct(StringComparer.Ordinal).Skip(1).Any();
        static bool IsCpuDevice(string device) => device.StartsWith("/intelcpu/", StringComparison.Ordinal) ||
            device.StartsWith("/amdcpu/", StringComparison.Ordinal);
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
            var cpu = IsCpuDevice(sensor.Device);
            var group = cpu ? "CPU" : sensor.Device.StartsWith("/mainboard", StringComparison.Ordinal)
                ? groups.Keys.FirstOrDefault(key => key.StartsWith("Bo mạch chủ", StringComparison.Ordinal)) ?? "Bo mạch chủ"
                : sensor.Device.StartsWith("/ram", StringComparison.Ordinal) || sensor.Device.StartsWith("/memory", StringComparison.Ordinal) ? "RAM"
                : sensor.Device.StartsWith("/battery", StringComparison.Ordinal) ? "Pin và nguồn"
                : "Cảm biến · " + sensor.Hardware + " · " + sensor.Device;
            var row = AdvancedSensor(sensor.Name, sensor.Value, unit, "LibreHardwareMonitor 0.9.6 · " + (sensor.RawId ?? sensor.Id) +
                (sensor.Reason == "GpuPowerReferenceUnavailable" ? " · Chưa có giới hạn công suất nguồn để xác minh; xem số đo NVML đã kiểm tra." : ""),
                newSample, sensor.Id, _portableSampleUtc);
            if (sensor.Value is null)
            {
                row = row with { Status = sensor.Reason switch
                {
                    "GpuPowerReferenceUnavailable" => "Chưa có giới hạn công suất để xác minh",
                    "SourceValueRejected" => "Nguồn trả số đo ngoài giới hạn; đã loại bỏ",
                    _ => "Nguồn chưa trả số đo; chưa xác định hỗ trợ phần cứng",
                } };
            }
            // Source identifiers are logical indices, never inferred physical socket or slot numbers.
            var label = sensor.Name;
            if (cpu && multiplePackages)
            {
                var vendor = sensor.Device.StartsWith("/amdcpu/", StringComparison.Ordinal) ? "AMD" : "Intel";
                label = $"{vendor} CPU {sensor.Device[(sensor.Device.LastIndexOf('/') + 1)..]} · {label}";
            }
            else if (sensor.Device.StartsWith(dimmPrefix, StringComparison.Ordinal))
            { label = $"DIMM {sensor.Device[dimmPrefix.Length..]} · {label}"; }
            AddRow(groups, group, label == sensor.Name ? row : row with { Name = label });
        }
        foreach (var rows in groups.Where(group => group.Key.StartsWith("Bo mạch chủ", StringComparison.Ordinal)).Select(group => group.Value))
        {
            bool HasBoardReading(string kind) => frame.Sensors.Any(sensor => sensor.Device.StartsWith("/mainboard", StringComparison.Ordinal) &&
                sensor.Kind == kind && sensor.Value is not null);
            rows.RemoveAll(row => row.Current == "N/A" && row.Source == "Chưa có nguồn được xác minh" &&
                (row.Name == "Nhiệt độ bo mạch" && HasBoardReading("Temperature") || row.Name == "Điện áp bo mạch" && HasBoardReading("Voltage")));
        }
        _presentedPortableSensors = frame;
    }
}
