using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace Nexalyt.Desktop;

internal sealed class MonitorSeries
{
    internal const int Seconds = 60;
    private const int Limit = 128;
    private readonly Queue<(DateTimeOffset Time, double Value, bool Break)> _points = new();
    private DateTimeOffset? _last;
    private bool _gap;

    internal int Count => _points.Count;
    public Queue<(DateTimeOffset Time, double Value, bool Break)>.Enumerator GetEnumerator() => _points.GetEnumerator();

    internal void Append(SensorDisplayRow reading, DateTimeOffset end)
    {
        while (_points.TryPeek(out var first) && (end - first.Time).TotalSeconds > Seconds) { _points.Dequeue(); }
        if (reading.PlotValue is not { } value || !double.IsFinite(value) || reading.Timestamp is not { } time)
        {
            _gap = true;
            return;
        }
        if (time <= _last || (end - time).TotalSeconds > Seconds) { return; }
        if (_points.Count == Limit) { _points.Dequeue(); }
        _points.Enqueue((time, value, _gap || _last is null || (time - _last.Value).TotalSeconds > 5));
        _gap = false;
        _last = time;
    }
}

internal readonly record struct MonitorKey(string Device, string Name, string Unit, string Source, int Instance);

internal sealed record MonitorSection(string Name, string Title, string Icon, SolidColorBrush Accent,
    string Summary, bool Expanded, bool Nested = false, bool CanToggle = true)
{
    public string Caption => Summary.Length == 0 ? Title : $"{Title} · {Summary}";
}

internal sealed class MonitorReading(MonitorKey key, SensorDisplayRow reading) : INotifyPropertyChanged
{
    internal MonitorKey Key { get; } = key;
    internal MonitorSeries Series { get; } = new();
    public SensorDisplayRow Reading { get; private set; } = reading;
    internal bool Placeholder { get; } = reading.Current == "N/A" && reading.Timestamp is null;

    // A preference within one device only. Keep junction, core and memory temperature distinct.
    internal (int Slot, int Preference)? CompactPriority { get; } = Priority(key, reading);

    internal static bool IsBoard(string device) => device.StartsWith("Bo mạch", StringComparison.Ordinal) ||
        device.Contains(" · /lpc/", StringComparison.Ordinal);

    // Different zones on one board are not interchangeable. Keep their source names,
    // including anonymous ACPI zones, rather than synthesizing a single system value.
    internal bool ShowEach { get; } =
        key.Unit == "°C" && ShowTemperature(key, reading.MetricId) ||
        IsBoard(key.Device) && key.Unit == "RPM" ||
        key.Device == "CPU" && key.Name.Contains(" CPU ", StringComparison.Ordinal) &&
            key.Name.Contains(" · ", StringComparison.Ordinal) && (key.Unit is "°C" or "W") &&
            PortableSensorProtocol.PackageRank(key.Unit == "°C" ? "Temperature" : "Power", key.Name[(key.Name.IndexOf(" · ", StringComparison.Ordinal) + 3)..]) != int.MaxValue;

    private static bool ShowTemperature(MonitorKey key, string? metric)
    {
        if (key.Name.Contains("limit", StringComparison.OrdinalIgnoreCase) ||
            key.Name.Contains("threshold", StringComparison.OrdinalIgnoreCase) ||
            key.Name.Contains("distance", StringComparison.OrdinalIgnoreCase) ||
            key.Name.Contains("TjMax", StringComparison.OrdinalIgnoreCase)) { return false; }
        if (key.Device == "RAM" && key.Source.Contains("/memory/dimm/", StringComparison.Ordinal))
        {
            // SPD also exposes programmed warning and critical thresholds.
            return key.Source.EndsWith("/temperature/0", StringComparison.Ordinal);
        }
        return IsBoard(key.Device) || metric == "thermal.acpi.zone.temperature" ||
            key.Device.Contains(" · /ec/", StringComparison.Ordinal) ||
            key.Device.Contains(" · /embeddedcontroller/", StringComparison.Ordinal) ||
            key.Name.Contains("PCH", StringComparison.OrdinalIgnoreCase) ||
            key.Name.StartsWith("Chipset", StringComparison.OrdinalIgnoreCase) ||
            key.Name.Equals("System", StringComparison.OrdinalIgnoreCase) ||
            key.Name.StartsWith("System ", StringComparison.OrdinalIgnoreCase) ||
            key.Name.StartsWith("VRM", StringComparison.OrdinalIgnoreCase) ||
            key.Name.StartsWith("VR MOS", StringComparison.OrdinalIgnoreCase) ||
            key.Device is "RAM" or "Pin và nguồn" ||
            key.Device.Contains(" · /gpu-", StringComparison.Ordinal) ||
            key.Device == "CPU" && (key.Name.StartsWith("CCD", StringComparison.OrdinalIgnoreCase) ||
                key.Name.StartsWith("CPU CCD", StringComparison.OrdinalIgnoreCase));
    }

    private static (int, int)? Priority(MonitorKey key, SensorDisplayRow row)
    {
        if (key.Device == "CPU" && row.Unit == "°C")
        {
            var rank = PortableSensorProtocol.PackageRank("Temperature", row.Name);
            if (rank != int.MaxValue) { return (0, rank + 1); }
            if (row.Name == "Nhiệt CPU package") { return (0, 0); }
        }
        if (key.Device == "CPU")
        {
            if (row.Name == "Xung hiệu dụng trung bình" && row.Unit == "MHz") { return (2, 0); }
            if (row.Unit == "W")
            {
                if (row.Name == "Công suất CPU package") { return (3, 0); }
                var rank = PortableSensorProtocol.PackageRank("Power", row.Name);
                if (rank != int.MaxValue) { return (3, rank + 1); }
            }
            if (row.Name is "Core Max" or "CPU Core Max" && row.Unit == "°C") { return (4, 0); }
        }
        if (key.Device.Contains("/gpu-", StringComparison.Ordinal))
        {
            return (row.Name, row.Unit) switch
            {
                ("GPU Core", "°C") => (0, 0),
                ("GPU Core", "%") => (1, 0),
                ("GPU Memory Used", "MiB") => (2, 0),
                ("D3D Dedicated Memory Used", "MiB") => (2, 1),
                ("GPU Memory Junction" or "GPU Memory Junction Temperature", "°C") => (3, 0),
                ("GPU Memory", "°C") => (4, 0),
                ("GPU Hot Spot" or "GPU Hotspot", "°C") => (5, 0),
                ("GPU Core", "MHz") => (6, 0),
                ("GPU Package" or "GPU Power" or "GPU Board Power", "W") => (7, 0),
                (_, "RPM") => (8, 0),
                ("GPU Memory", "MHz") => (9, 0),
                ("D3D Shared Memory Used", "MiB") => (10, 0),
                _ => null,
            };
        }
        return row.MetricId switch
        {
            "cpu.external.package.temperature" => (0, 8),
            "cpu.utilization" => (1, 0),
            "cpu.windows.pdh.frequency.maximum" => (2, 1),
            "cpu.windows.reported.clock" => (2, 2),
            "cpu.external.package.power" => (3, 8),
            "memory.physical.used" => (0, 0),
            "memory.physical.used.percent" => (1, 0),
            "memory.physical.available" => (2, 0),
            "gpu.nvidia.temperature" or "gpu.intel.temperature" => (0, 0),
            "gpu.nvidia.nvapi.core.temperature" => (0, 1),
            "gpu.nvidia.utilization" => (1, 0),
            "gpu.windows.engine.peak" => (1, 1),
            "gpu.nvidia.memory.used" => (2, 0),
            "gpu.nvidia.memory.junction.temperature" => (3, 0),
            "gpu.nvidia.memory.temperature" => (4, 0),
            "gpu.nvidia.hotspot.temperature" => (5, 0),
            "gpu.nvidia.clock.core" or "gpu.intel.clock" => (6, 0),
            "gpu.nvidia.power" or "gpu.intel.power" => (7, 0),
            "gpu.nvidia.fan.rpm.maximum" => (8, 0),
            "gpu.nvidia.clock.memory" => (9, 0),
            "gpu.windows.memory.shared.resident" => (10, 0),
            "storage.nvme.temperature" => (0, 0),
            "storage.volume.available" => (1, 0),
            "storage.device.read.rate" or "storage.physical.read.rate" => (2, 0),
            "storage.device.write.rate" or "storage.physical.write.rate" => (3, 0),
            "storage.windows.disk.health" or "storage.windows.nvme.health" => (4, 0),
            "battery.remaining" => (0, 0),
            "power.ac" => (1, 0),
            _ => null,
        };
    }
    public string Device => Key.Device;
    private readonly string _label = UiText.Translate(key.Name);
    private bool IsSnapshot => Key.Source is "Intel HM770 DTS · PawnIO" or "Acer WMI";
    public string Name => IsSnapshot && Reading.Timestamp is { } stamp && Reading.Current != "N/A"
        ? $"{_label} · {UiText.Translate("Mẫu lúc")} {stamp.ToLocalTime():HH:mm:ss}" : _label;
    internal string Search { get; } = Fold($"{key.Device} {key.Name} {UiText.Translate(key.Name)} {reading.Category} {key.Unit} {key.Source}");
    public bool Pinned { get; private set; }
    public DateTimeOffset End { get; private set; }
    public string PinAction => (Pinned ? UiText.Translate("Bỏ ghim") : UiText.Translate("Ghim")) + " · " + Name;
    public string Caption => $"{Name}  ·  {Reading.CurrentWithUnit}";
    public SolidColorBrush Accent { get; } = key.Unit switch
    {
        "°C" => Amber, "W" or "V" or "mWh" => Pink, "%" => Mint,
        "MiB" or "GiB" or "B" => Violet, "GHz" or "MHz" or "MT/s" => Cyan, _ => Blue,
    };
    internal static readonly SolidColorBrush Amber = ColorBrush(255, 190, 101);
    internal static readonly SolidColorBrush Cyan = ColorBrush(82, 219, 255);
    internal static readonly SolidColorBrush Pink = ColorBrush(255, 146, 181);
    internal static readonly SolidColorBrush Mint = ColorBrush(77, 232, 188);
    internal static readonly SolidColorBrush Violet = ColorBrush(190, 159, 255);
    internal static readonly SolidColorBrush Blue = ColorBrush(138, 190, 255);

    private static SolidColorBrush ColorBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    internal static string Fold(string value)
    {
        var text = new StringBuilder(value.Length);
        foreach (var ch in value.ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            { text.Append(ch == 'đ' ? 'd' : ch); }
        }
        return text.ToString();
    }

    internal void Update(SensorDisplayRow next, DateTimeOffset end)
    {
        if (Reading == next && End == end) { return; }
        Series.Append(next, end);
        var changed = Reading != next;
        Reading = next;
        End = end;
        if (changed)
        {
            Notify(nameof(Reading));
            if (IsSnapshot) { Notify(nameof(Name)); Notify(nameof(PinAction)); }
            Notify(nameof(Caption));
        }
        Notify(nameof(End));
    }

    internal void SetPinned(bool pinned)
    {
        if (Pinned == pinned) { return; }
        Pinned = pinned;
        Notify(nameof(Pinned));
        Notify(nameof(PinAction));
    }

    private void Notify(string name) => PropertyChanged?.Invoke(this, new(name));
    public event PropertyChangedEventHandler? PropertyChanged;
}

// Draw only realized rows. Gaps are explicit and the horizontal scale is shared across devices.
public sealed class MonitorPlot : FrameworkElement
{
    public static readonly DependencyProperty EndProperty = DependencyProperty.Register(nameof(End),
        typeof(DateTimeOffset), typeof(MonitorPlot), new FrameworkPropertyMetadata(default(DateTimeOffset), FrameworkPropertyMetadataOptions.AffectsRender));
    public DateTimeOffset End { get => (DateTimeOffset)GetValue(EndProperty); set => SetValue(EndProperty, value); }
    private Pen? _line;
    private Brush? _fill;

    public MonitorPlot() => DataContextChanged += (_, _) => InvalidateVisual();

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (DataContext is not MonitorReading row || row.Series.Count == 0 || ActualHeight < 6 || ActualWidth < 12) { return; }
        var color = row.Accent;
        if (_line?.Brush != color)
        {
            _line = new Pen(color, 1.45) { LineJoin = PenLineJoin.Round };
            _line.Freeze();
            _fill = new LinearGradientBrush(color.Color with { A = 65 }, color.Color with { A = 3 }, 90);
            _fill.Freeze();
        }
        var min = double.PositiveInfinity;
        var max = double.NegativeInfinity;
        foreach (var p in row.Series) { min = Math.Min(min, p.Value); max = Math.Max(max, p.Value); }
        var floor = row.Reading.Unit switch { "°C" => 5, "%" => 10, _ => Math.Max(.001, Math.Abs(max) * .05) };
        var range = Math.Max(floor, max - min);
        if (!double.IsFinite(range)) { return; }
        var low = min - (range - (max - min)) / 2;
        var right = ActualWidth - 3;
        var bottom = ActualHeight - 2;
        var end = row.End;
        var area = new StreamGeometry();
        var stroke = new StreamGeometry();
        Point? previous = null;
        var single = false;
        using (var a = area.Open())
        using (var s = stroke.Open())
        {
            foreach (var sample in row.Series)
            {
                var x = right - (right - 3) * (end - sample.Time).TotalSeconds / MonitorSeries.Seconds;
                var point = new Point(x, bottom - (bottom - 5) * ((sample.Value - low) / range));
                if (sample.Break || previous is null)
                {
                    if (previous is { } last)
                    {
                        a.LineTo(new(last.X, bottom), false, false);
                        if (single) { drawingContext.DrawEllipse(_line.Brush, null, last, 2, 2); }
                    }
                    a.BeginFigure(new(x, bottom), true, true);
                    s.BeginFigure(point, false, false);
                    single = true;
                }
                else
                {
                    s.LineTo(point, true, true);
                    single = false;
                }
                a.LineTo(point, false, false);
                previous = point;
            }
            if (previous is { } final) { a.LineTo(new(final.X, bottom), false, false); }
        }
        drawingContext.DrawGeometry(_fill, null, area);
        drawingContext.DrawGeometry(null, _line, stroke);
        if (previous is { } dot) { drawingContext.DrawEllipse(_line.Brush, null, dot, 2, 2); }
    }
}
