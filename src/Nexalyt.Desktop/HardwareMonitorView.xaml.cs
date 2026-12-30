using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Nexalyt.Desktop;

public partial class HardwareMonitorView : UserControl, INotifyPropertyChanged
{
    private readonly ObservableCollection<object> _items = [];
    private readonly Dictionary<MonitorKey, MonitorReading> _readings = [];
    private readonly List<MonitorReading> _ordered = [];
    private readonly HashSet<MonitorKey> _pins = [];
    private readonly HashSet<string> _expandedCompact = new(StringComparer.Ordinal);
    private readonly HashSet<string> _collapsed = new(StringComparer.Ordinal);
    private readonly HashSet<string> _filteredCollapsed = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Device, string Name, string Unit, string Source), int> _instances = [];
    private readonly List<MonitorReading> _next = [];
    private string[] _devices = [];
    private string? _device;
    private MonitorKey? _open;
    private DateTimeOffset _latest;
    private bool _adjusting;
    private bool _ready;
    private double _savedOffset;

    public HardwareMonitorView()
    {
        InitializeComponent();
        Readings.ItemsSource = _items;
        _ready = true;
        Rebuild();
    }

    public double StatsWidth { get; private set; } = 300;
    public double TrendWidth { get; private set; } = 150;
    public double CurrentWidth { get; private set; } = 120;
    public Visibility Icons { get; private set; } = Visibility.Visible;
    public Visibility SmallChart => TrendWidth > 0 ? Visibility.Collapsed : Visibility.Visible;
    public event PropertyChangedEventHandler? PropertyChanged;

    internal ScrollViewer TableScroll
    {
        get
        {
            Readings.ApplyTemplate();
            return (ScrollViewer)Readings.Template.FindName("HardwareScroll", Readings);
        }
    }

    protected override Size MeasureOverride(Size constraint)
    {
        var w = constraint.Width;
        var narrow = w < 805;
        PinIcon.Visibility = w < 370 ? Visibility.Collapsed : Visibility.Visible;
        Filters.SetValue(System.Windows.Documents.TextElement.FontSizeProperty, w < 370 ? 12d : 14d);
        var shortView = constraint.Height < 330;
        TitleBar.Visibility = shortView ? Visibility.Collapsed : Visibility.Visible;
        Title.FontSize = w < 470 ? 18 : 24;
        Grid.SetRow(Filters, narrow ? 1 : 0);
        Grid.SetColumn(Filters, narrow ? 0 : 1);
        Grid.SetColumnSpan(Filters, narrow ? 3 : 1);
        Filters.Width = narrow ? double.NaN : 350;
        Filters.Margin = narrow ? new Thickness(0, 7, 0, 0) : new Thickness(10, 0, 0, 0);
        Devices.Width = Math.Clamp(w * .32, 136, 198);
        var stats = w >= 680 ? Math.Clamp(Math.Round(w * .31), 246, 420) : 0;
        var trend = w >= 870 || w is >= 520 and < 680 ? Math.Clamp(Math.Round(w * .15), 106, 220) : 0;
        var current = w < 420 ? 93 : w < 870 ? 113 : 135;
        var icons = w < 430 ? Visibility.Collapsed : Visibility.Visible;
        if (StatsWidth != stats || TrendWidth != trend || Icons != icons || CurrentWidth != current)
        {
            StatsWidth = stats;
            TrendWidth = trend;
            CurrentWidth = current;
            Icons = icons;
            PropertyChanged?.Invoke(this, new(string.Empty));
        }
        return base.MeasureOverride(constraint);
    }

    private void ChangeModel(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is MainViewModel old) { old.SensorRowsUpdated -= Refresh; }
        if (e.NewValue is MainViewModel model) { model.SensorRowsUpdated += Refresh; }
        Refresh();
    }

    private void Refresh() => Present((DataContext as MainViewModel)?.SensorGroups ?? []);

    // Called once per published snapshot, never on a timer. Keep the visual tree intact between layout changes.
    internal void Present(IReadOnlyList<SensorDisplayGroup> groups)
    {
        if (groups.Count == 0)
        {
            if (_ordered.Count > 0) { _savedOffset = TableScroll.VerticalOffset; }
            _ordered.Clear();
            _next.Clear();
            _readings.Clear();
            _instances.Clear();
            _latest = default;
            _items.Clear();
            _devices = [];
            SetDevices();
            Info.IsChecked = false;
            Rebuild();
            return;
        }

        var wasEmpty = _ordered.Count == 0;
        var availabilityChanged = false;
        var end = _latest;
        foreach (var group in groups)
        {
            foreach (var row in group.Rows)
            {
                if (row.PlotValue.HasValue && row.Timestamp is { } time && time > end) { end = time; }
            }
        }
        _latest = end;
        _next.Clear();
        _instances.Clear();
        foreach (var group in groups)
        {
            foreach (var sensor in group.Rows)
            {
                var id = (group.Name, sensor.Name, sensor.Unit, sensor.Source);
                _instances.TryGetValue(id, out var instance);
                _instances[id] = instance + 1;
                var key = new MonitorKey(group.Name, sensor.Name, sensor.Unit, sensor.Source, instance);
                if (!_readings.TryGetValue(key, out var row))
                {
                    row = new MonitorReading(key, sensor);
                    row.SetPinned(_pins.Contains(key));
                    row.Expand(key == _open);
                    _readings.Add(key, row);
                }
                if ((row.CompactPriority.HasValue || row.ShowEach) && (row.Reading.Current == "N/A") != (sensor.Current == "N/A"))
                { availabilityChanged = true; }
                row.Update(sensor, end);
                _next.Add(row);
            }
        }
        if (_ordered.SequenceEqual(_next))
        {
            if (availabilityChanged && IsCompact) { Rebuild(); }
            return;
        }
        _ordered.Clear();
        _ordered.AddRange(_next);
        if (_readings.Count != _ordered.Count)
        {
            _readings.Clear();
            foreach (var row in _ordered) { _readings.Add(row.Key, row); }
        }
        var devices = groups.Select(group => group.Name).OrderBy(Rank).ToArray();
        if (!_devices.SequenceEqual(devices))
        {
            _devices = devices;
            SetDevices();
        }
        Rebuild();
        if (wasEmpty && _savedOffset > 0) { TableScroll.ScrollToVerticalOffset(_savedOffset); }
    }

    private static bool IsCpuBranch(string device) => device is "CPU · Từng nhân" or "CPU · Từng luồng";

    private static int Rank(string device) => device switch
    {
        "CPU" => 0,
        "RAM" => 3,
        _ when IsCpuBranch(device) => 1,
        _ when IsGpu(device) => 2,
        _ => 4,
    };

    private static bool IsGpu(string name) =>
        name.Contains("GPU", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Graphics", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Radeon", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("GeForce", StringComparison.OrdinalIgnoreCase);

    private static (string Icon, SolidColorBrush Accent) StyleFor(string device) => device switch
    {
        "RAM" => ("MemoryStick", MonitorReading.Mint),
        "Pin và nguồn" => ("Energy", MonitorReading.Mint),
        _ when device.StartsWith("CPU", StringComparison.Ordinal) => ("Hardware", MonitorReading.Cyan),
        _ when device.StartsWith("Bo mạch", StringComparison.Ordinal) => ("Bus", MonitorReading.Amber),
        _ when IsGpu(device) => ("GraphicsCard", MonitorReading.Violet),
        _ when device.StartsWith("Ổ ", StringComparison.Ordinal) || device.Contains("Đĩa ", StringComparison.Ordinal)
            || device.Contains("NVMe", StringComparison.Ordinal) => ("Storage", MonitorReading.Blue),
        _ => ("Pulse", MonitorReading.Blue),
    };

    private void SetDevices()
    {
        _adjusting = true;
        try
        {
            Devices.ItemsSource = new[] { UiText.Translate("Mọi thiết bị") }.Concat(_devices.Select(UiText.Translate)).ToArray();
            Devices.SelectedIndex = Array.IndexOf(_devices, _device) + 1;
            if (_devices.Length > 0 && Devices.SelectedIndex == 0) { _device = null; }
        }
        finally { _adjusting = false; }
    }

    private bool IsCompact => Compact.IsChecked == true && string.IsNullOrWhiteSpace(Search.Text) && _device is null;

    private static IEnumerable<MonitorReading> Primary(IEnumerable<MonitorReading> rows)
    {
        // Prefer a measured value, preserving the original row and device key.
        return rows.Where(row => row.CompactPriority.HasValue && row.Reading.Current != "N/A")
            .GroupBy(row => row.CompactPriority!.Value.Slot)
            .OrderBy(group => group.Key)
            .Select(group => group.MinBy(row => row.CompactPriority!.Value.Preference)!)
            .Concat(rows.Where(row => row.Pinned || (row.ShowEach && row.Reading.Current != "N/A")))
            .Distinct();
    }

    private HashSet<string> ClosedGroups => Search.Text.Length > 0 || All.IsChecked != true || _device != null
        ? _filteredCollapsed : _collapsed;

    // In Compact the primary rows are the minimum view. CPU branches share one switch.
    private int AddCompactDevice(List<object> visible, string device, IEnumerable<string> members,
        ILookup<string, MonitorReading> matches)
    {
        var parts = members.Select(name => (Name: name, Main: Primary(matches[name]).ToArray())).ToArray();
        var mainCount = parts.Sum(part => part.Main.Length);
        var fullCount = parts.Sum(part => matches[part.Name].Count());
        var more = fullCount - mainCount;
        var expanded = more > 0 && _expandedCompact.Contains(device);
        if (fullCount == 0 || (mainCount == 0 && !expanded)) { return 0; }
        var (icon, accent) = StyleFor(device);
        var action = more == 0 ? "" : expanded ? UiText.Translate("Thu gọn") : $"{UiText.Translate("Xem thêm")} ({more})";
        visible.Add(new MonitorSection(device, UiText.Translate(device), icon, accent, action, expanded, CanToggle: more > 0));
        foreach (var part in parts)
        {
            if (part.Main.Length == 0 && (!expanded || !matches.Contains(part.Name))) { continue; }
            if (part.Name != device)
            {
                visible.Add(new MonitorSection(part.Name, UiText.Translate(part.Name["CPU · ".Length..]),
                    icon, accent, "", true, Nested: true, CanToggle: false));
            }
            visible.AddRange(part.Main);
            if (expanded)
            {
                visible.AddRange(matches[part.Name].Except(part.Main).OrderBy(row => row.Placeholder));
            }
        }
        return expanded ? fullCount : mainCount;
    }

    private void Rebuild(bool resetScroll = false)
    {
        if (!_ready || _adjusting) { return; }
        if (resetScroll) { _filteredCollapsed.Clear(); }
        var words = MonitorReading.Fold(Search.Text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var pinOnly = Pins.IsChecked == true;
        var heatOnly = Heat.IsChecked == true;
        var matches = _ordered.Where(row => (_device is null || row.Device == _device)
            && (!heatOnly || row.Reading.Unit == "°C") && (!pinOnly || row.Pinned)
            && words.All(word => row.Search.Contains(word, StringComparison.Ordinal))).ToLookup(row => row.Device);
        var compact = IsCompact;
        var visible = new List<object>();
        var total = 0;
        if (compact)
        {
            foreach (var group in _devices.GroupBy(name => IsCpuBranch(name) ? "CPU" : name))
            {
                total += AddCompactDevice(visible, group.Key, group, matches);
            }
        }
        else
        {
            foreach (var device in _devices)
            {
                var rows = matches[device];
                var count = rows.Count();
                if (count == 0) { continue; }
                total += count;
                var nested = matches.Contains("CPU") && IsCpuBranch(device);
                if (nested && ClosedGroups.Contains("CPU")) { continue; }
                var expanded = !ClosedGroups.Contains(device);
                var (icon, accent) = StyleFor(device);
                var title = nested ? device["CPU · ".Length..] : device;
                visible.Add(new MonitorSection(device, UiText.Translate(title), icon, accent,
                    $"{count} {UiText.Translate("chỉ số")}", expanded, nested));
                if (expanded)
                {
                    // Keep a stable order even if a measurement temporarily becomes unavailable.
                    visible.AddRange(rows.OrderBy(row => row.Placeholder ? 2 : row.Key.Unit == "°C" ? 0 : 1));
                }
            }
        }
        ReplaceRange(visible);
        Count.Text = $"{total} {UiText.Translate("chỉ số")}  ·  {_ordered.Count(row => row.Pinned)} {UiText.Translate("đã ghim")}";
        Empty.Visibility = total == 0 ? Visibility.Visible : Visibility.Collapsed;
        Reset.Visibility = _ordered.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        Message.Text = UiText.Translate(_ordered.Count == 0 ? "Chưa có số đo. Các nhóm sẽ hiện khi Live có dữ liệu từ thiết bị."
            : compact ? "Chưa có số đo chính. Chọn Tất cả để xem từng nguồn."
            : pinOnly ? "Chọn ngôi sao cạnh chỉ số để ghim." : "Không có chỉ số khớp.");
        if (resetScroll) { TableScroll.ScrollToTop(); }
    }

    // A collapsed group must not recycle every row above it or move keyboard focus.
    private void ReplaceRange(List<object> next)
    {
        var first = 0;
        while (first < next.Count && first < _items.Count && Equals(next[first], _items[first])) { first++; }
        var oldEnd = _items.Count;
        var newEnd = next.Count;
        while (oldEnd > first && newEnd > first && Equals(next[newEnd - 1], _items[oldEnd - 1])) { oldEnd--; newEnd--; }
        if (oldEnd - first + newEnd - first > 96)
        {
            var offset = TableScroll.VerticalOffset;
            Readings.ItemsSource = null;
            _items.Clear();
            foreach (var item in next) { _items.Add(item); }
            Readings.ItemsSource = _items;
            if (offset > 0) { TableScroll.ScrollToVerticalOffset(offset); }
            return;
        }
        for (var i = oldEnd - 1; i >= first; i--) { _items.RemoveAt(i); }
        for (var i = first; i < newEnd; i++) { _items.Insert(i, next[i]); }
    }

    private void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (!_ready) { return; }
        Clear.Visibility = Search.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Hint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Rebuild(true);
    }

    private void FilterChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready || _adjusting) { return; }
        if (sender == Compact || sender == All)
        {
            _adjusting = true;
            if (sender == All) { _collapsed.Clear(); }
            else { _expandedCompact.Clear(); }
            _device = null;
            Devices.SelectedIndex = 0;
            Search.Clear();
            _adjusting = false;
        }
        Rebuild(true);
    }

    private void ResetCompact(object sender, RoutedEventArgs e)
    {
        if (_open is { } key && _readings.TryGetValue(key, out var detail)) { detail.Expand(false); }
        _open = null;
        if (_expandedCompact.Count == 0 && Search.Text.Length == 0) { return; }
        _expandedCompact.Clear();
        if (Search.Text.Length != 0) { Search.Clear(); }
        else { Rebuild(true); }
    }

    private void DeviceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_adjusting) { return; }
        _device = Devices.SelectedIndex > 0 ? _devices[Devices.SelectedIndex - 1] : null;
        if (_device != null && Compact.IsChecked == true)
        {
            _adjusting = true;
            All.IsChecked = true;
            _adjusting = false;
        }
        Rebuild(true);
    }

    private void ClearSearch(object sender, RoutedEventArgs e) { Search.Clear(); Search.Focus(); }
    private void ResetFilters(object sender, RoutedEventArgs e)
    {
        _adjusting = true;
        _device = null;
        Devices.SelectedIndex = 0;
        _collapsed.Clear();
        Search.Clear();
        All.IsChecked = true;
        _adjusting = false;
        Rebuild(true);
    }

    private void ToggleSection(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: MonitorSection { CanToggle: true } section }) { return; }
        var toggled = IsCompact ? _expandedCompact : ClosedGroups;
        if (!toggled.Add(section.Name)) { toggled.Remove(section.Name); }
        Rebuild();
    }

    private void TogglePin(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: MonitorReading row }) { return; }
        if (!_pins.Add(row.Key)) { _pins.Remove(row.Key); }
        row.SetPinned(_pins.Contains(row.Key));
        Rebuild();
    }

    private void ToggleDetails(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: MonitorReading row }) { return; }
        var expand = !row.Expanded;
        if (_open is { } old && _readings.TryGetValue(old, out var previous)) { previous.Expand(false); }
        _open = expand ? row.Key : null;
        row.Expand(expand);
        if (expand && sender is Button { Parent: DockPanel { Parent: StackPanel panel } })
        {
            panel.Dispatcher.InvokeAsync(() =>
            {
                if (panel.IsVisible && ReferenceEquals(panel.DataContext, row) && row.Expanded) { panel.BringIntoView(); }
            }, System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    private void CloseInfo(object sender, RoutedEventArgs e) => Info.IsChecked = false;
    private void OnShortcut(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        { Search.Focus(); Search.SelectAll(); e.Handled = true; }
        if (e.Key != Key.Escape) { return; }
        if (Info.IsChecked == true) { Info.IsChecked = false; e.Handled = true; }
        else if (Search.IsKeyboardFocusWithin) { Search.Clear(); e.Handled = true; }
    }
}
