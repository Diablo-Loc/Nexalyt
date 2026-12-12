using System.IO;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Nexalyt.Desktop;

internal sealed class HardwareDiagnosticsWindow : Window, IDisposable
{
    private readonly MainViewModel _sources;
    private readonly DiagnosticsViewModel _model;
    private readonly Func<Func<Task>, Task> _run;
    private readonly ComboBox _component = new() { ItemsSource = new[] { "CPU", "RAM", "GPU", "Ổ đĩa" }, SelectedIndex = 0 };
    private readonly ComboBox _duration = new() { ItemsSource = new[] { 10, 30, 120, 300, 900, 1800 }, SelectedIndex = 0 };
    private readonly ComboBox _load = new() { ItemsSource = new[] { 10, 25, 50, 75, 100 }, SelectedIndex = 0 };
    private readonly ComboBox _threads = new() { ItemsSource = Enumerable.Range(1, Math.Min(Environment.ProcessorCount, 256)).ToArray(), SelectedIndex = 0 };
    private readonly ComboBox _memory = new() { ItemsSource = new[] { 16, 64, 128, 256, 512, 1024, 2048, 4096, 8192, 16384 }, SelectedIndex = 0 };
    private readonly ComboBox _gpuMode = new() { ItemsSource = new[] { "Compute", "VRAM" }, SelectedIndex = 0 };
    private readonly ComboBox _vram = new() { ItemsSource = new[] { 256, 512, 1024, 2048, 4096 }, SelectedIndex = 0 };
    private readonly CheckBox _benchmark = new() { Content = "Benchmark I/O trực tiếp", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 14, 8, 8) };
    private readonly ComboBox _disk = new() { ItemsSource = new[] { 16, 64, 256, 512, 1024, 2048, 4096 }, SelectedIndex = 0 };
    private readonly ComboBox _volume = new();
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightSteelBlue, Margin = new Thickness(0, 12, 0, 10) };
    private readonly HardwarePlot _plot;
    private readonly DataGrid _samples = new() { AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false, EnableRowVirtualization = true, RowHeight = 32 };
    private readonly Button _start = new() { Content = "Bắt đầu kiểm tra", Padding = new Thickness(14, 9, 14, 9) };
    private readonly Button _stop = new() { Content = "Dừng khẩn cấp", IsEnabled = false, Padding = new Thickness(14, 9, 14, 9), Margin = new Thickness(10, 0, 0, 0), Foreground = Brushes.Salmon };
    private readonly Dictionary<ComboBox, FrameworkElement> _optionGroups = [];
    private readonly List<HardwareTestPoint> _points = [];
    private readonly ObservableCollection<PointDisplay> _displayRows = [];
    private readonly PointDisplay _livePoint = new();
    private string _plotCaption = "Nhiệt độ thực · thang 0–100°C · trước / trong / sau";
    private CancellationTokenSource? _cancel;
    private bool _closeRequested;
    internal HardwareDiagnosticsWindow(MainViewModel sources, DiagnosticsViewModel model, Func<Func<Task>, Task> run, IReadOnlyList<string>? volumes = null)
    {
        _sources = sources; _model = model; _run = run;
        _plot = new HardwarePlot(() => _points, () => _plotCaption) { Height = 140, ClipToBounds = true };
        _volume.ItemsSource = volumes ?? DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed).Select(d => d.Name).ToArray(); _volume.SelectedIndex = 0;
        Title = "Nexalyt · Kiểm tra phần cứng"; Width = 900; Height = 660; MinWidth = 560; MinHeight = 420; MaxHeight = SystemParameters.WorkArea.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(10, 19, 31)); Foreground = Brushes.AliceBlue; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
        DiagnosticsDialogTheme.Apply(this);
        _samples.Style = (Style)FindResource("Nexalyt.Table");
        _samples.ItemsSource = _displayRows;
        ScrollViewer.SetCanContentScroll(_samples, true);
        VirtualizingPanel.SetVirtualizationMode(_samples, VirtualizationMode.Recycling);
        var root = new Grid { MinHeight = 460 };
        var surface = new DockPanel { Margin = new Thickness(20) }; Content = surface;
        var scroll = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }; surface.Children.Add(scroll);
        root.SetBinding(HeightProperty, new System.Windows.Data.Binding("ViewportHeight") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(ScrollViewer), 1) });
        foreach (var size in new[] { GridLength.Auto, GridLength.Auto, GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto }) { root.RowDefinitions.Add(new RowDefinition { Height = size }); }
        root.Children.Add(new TextBlock { Text = "Kiểm tra phần cứng", FontSize = 23, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) });
        var options = new WrapPanel(); Grid.SetRow(options, 1); root.Children.Add(options);
        void Option(string label, ComboBox selector)
        { var group = new StackPanel { Margin = new Thickness(0, 0, 12, 8) }; group.Children.Add(new TextBlock { Text = label, Foreground = Brushes.LightSteelBlue, Margin = new Thickness(0, 0, 0, 5) }); selector.MinWidth = 90; selector.Padding = new Thickness(8); group.Children.Add(selector); options.Children.Add(group); _optionGroups.Add(selector, group); }
        Option("Thành phần", _component); Option("Thời gian (giây)", _duration); Option("Tải mục tiêu (%)", _load); Option("Luồng CPU", _threads); Option("RAM thử (MiB)", _memory); Option("Ghi thử tối đa (MiB)", _disk); Option("Ổ thử", _volume); Option("Bài GPU", _gpuMode); Option("VRAM (MiB)", _vram); options.Children.Add(_benchmark);
        Grid.SetRow(_status, 2); root.Children.Add(_status); Grid.SetRow(_plot, 3); root.Children.Add(_plot);
        foreach (var column in new[] { ("Giây", "Seconds"), ("Pha", "Stage"), ("Nhiệt °C", "TemperatureC"), ("VRAM °C", "MemoryTemperatureC"), ("Tải thực %", "UtilizationPercent"), ("Công suất W", "PowerW"), ("Xung MHz", "ClockMhz"), ("Đã kiểm", "VerifiedUnits"), ("Sai khác", "Errors") })
        { _samples.Columns.Add(new DataGridTextColumn { Header = column.Item1, Binding = new System.Windows.Data.Binding("Point." + column.Item2) { StringFormat = column.Item2 is "Stage" ? null : column.Item2 is "Errors" or "VerifiedUnits" ? "{0:N0}" : "{0:N1}", TargetNullValue = "—" }, Width = new DataGridLength(1, DataGridLengthUnitType.Star), MinWidth = 70 }); }
        Grid.SetRow(_samples, 4); root.Children.Add(_samples);
        var actions = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) }; DockPanel.SetDock(actions, Dock.Bottom); surface.Children.Insert(0, actions); actions.Children.Add(_start);
        _stop.Click += (_, _) => RequestStop(); actions.Children.Add(_stop);
        _start.Click += async (_, _) => await StartAsync(options);
        _component.SelectionChanged += (_, _) => Describe(); _gpuMode.SelectionChanged += (_, _) => Describe(); _benchmark.Click += (_, _) => Describe();
        _plot.SizeChanged += (_, _) => _plot.InvalidateVisual();
        Closing += (_, e) => { if (_cancel is not null) { e.Cancel = true; _closeRequested = true; RequestStop(); } };
        Describe();
    }
    public void Dispose() { RequestStop(); GC.SuppressFinalize(this); }
    internal void RequestStop() { _cancel?.Cancel(); if (_cancel is not null) { _status.Text = "Đang dừng workload và xác nhận tiến trình thử đã thoát…"; } }
    private void Describe()
    {
        _points.Clear(); _displayRows.Clear(); _plot.InvalidateVisual();
        var component = (HardwareComponent)_component.SelectedIndex;
        var cpuStop = HardwareSafety.CpuStop(_sources.HardwareTelemetryFor(component));
        _plotCaption = component == HardwareComponent.Ram ? "Nhiệt DIMM lớn nhất nếu đủ nguồn; nếu không: CPU guard · thang 0–100°C" : component == HardwareComponent.Disk ? "Nhiệt ổ đĩa được giữ trong kết quả benchmark I/O trực tiếp" : "Nhiệt độ thực · thang 0–100°C · trước / trong / sau";
        _gpuMode.IsEnabled = component == HardwareComponent.Gpu; _vram.IsEnabled = component == HardwareComponent.Gpu && _gpuMode.SelectedIndex == 1; _benchmark.IsEnabled = component == HardwareComponent.Disk;
        _duration.IsEnabled = component != HardwareComponent.Disk; _load.IsEnabled = component != HardwareComponent.Disk;
        _threads.IsEnabled = component == HardwareComponent.Cpu; _memory.IsEnabled = component == HardwareComponent.Ram; _disk.IsEnabled = _volume.IsEnabled = component == HardwareComponent.Disk;
        foreach (var pair in _optionGroups) { pair.Value.Visibility = pair.Key.IsEnabled ? Visibility.Visible : Visibility.Collapsed; }
        _benchmark.Visibility = component == HardwareComponent.Disk ? Visibility.Visible : Visibility.Collapsed;
        _samples.Columns[3].Visibility = component == HardwareComponent.Gpu && _gpuMode.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        _status.Text = component switch
        {
            HardwareComponent.Cpu => $"CPU: giá trị số nguyên có checkpoint, tải mục tiêu theo duty cycle. Dừng khi CPU ≥{cpuStop}°C, mất cảm biến hoặc watchdog. Không đổi điện áp/xung.",
            HardwareComponent.Ram => $"RAM: ghi/đọc mẫu địa chỉ trong vùng cấp phát riêng, tối đa50% RAM khả dụng và giữ2GiB dự phòng. Không kiểm toàn bộ RAM vật lý. Bài lớn cần đủ nhiệt SPD khớp số DIMM SMBIOS; dừng RAM70°C, CPU{cpuStop}°C hoặc RAM khả dụng dưới2GiB. Chỉ hoàn tất khi đã kiểm đủ vùng cấp phát.",
            HardwareComponent.Disk => "Ổ đĩa: chỉ tạo tệp thử riêng, kiểm dữ liệu rồi đóng/xóa đúng handle. Không chạm tệp có sẵn; tốc độ gồm đường Windows/cache, không phải kiểm toàn bộ bề mặt ổ. Benchmark: ghi/đọc tuần tự + 4KiB random read QD1, bỏ cache Windows, tệp thử mới. Cần đúng ổ NVMe và nhiệt đọc lại, dừng65°C / lỗi sức khỏe. Không ghi ổ thô hay xóa cache hệ thống.",
            _ => "GPU: compute theo lô hoặc kiểm vùng VRAM đã chọn, đúng LUID. Giữ ít nhất nửa ngân sách GPU còn trống. VRAM cần nhiệt bộ nhớ riêng; dừng core82°C / VRAM85°C hoặc mất nguồn. Không kiểm raster/RT hay mọi byte VRAM vật lý."
        };
    }
    internal static string Confirmation(HardwareTestPlan plan) =>
        (plan.StorageBenchmark ? $"Benchmark I/O trực tiếp: tệp thử mới {plan.DiskMiB} MiB trên {plan.Volume}, chỉ ghi một lượt rồi đọc tuần tự/4KiB ngẫu nhiên QD1. Giới hạn {plan.Seconds} giây. Cần nguồn nhiệt NVMe đúng ổ; không đủ nguồn sẽ từ chối trước khi ghi. " : plan.Component == HardwareComponent.Disk
            ? $"Ổ đĩa: một lượt ghi/đọc tối đa {plan.DiskMiB} MiB vào tệp thử mới trên {plan.Volume}. Kết thúc khi kiểm đủ dữ liệu; thời hạn dừng theo cấu hình, không phải bài tải nhiệt 120 giây. Không chạm tệp có sẵn. "
            : $"Kiểm tra {plan.Component}, {plan.Seconds} giây, tải mục tiêu {plan.LoadPercent}%, {plan.Threads} luồng. Có thể làm máy nóng/chậm và lộ lỗi đang có. Lưu công việc, giữ tản nhiệt thông thoáng. ")
        + (plan.Component is HardwareComponent.Cpu or HardwareComponent.Ram ? $"Dừng khi CPU ≥{plan.CpuStopC}°C hoặc mất nguồn nhiệt. " : "") + (plan.VramMiB > 0 ? $"Vùng VRAM yêu cầu {plan.VramMiB} MiB; cần cảm biến nhiệt VRAM riêng. " : "") + "Không đổi cấu hình Windows. Chạy bài thử này?";
    private async Task StartAsync(Panel options)
    {
        if (_cancel is not null || !_model.CanRead) { return; }
        var component = (HardwareComponent)_component.SelectedIndex;
        var volume = ResolveVolume(component, _volume.SelectedItem as string, Environment.SystemDirectory);
        if (volume is null) { _status.Text = "Chọn một ổ thử hợp lệ trước khi bắt đầu."; return; }
        var cpuStop = HardwareSafety.CpuStop(_sources.HardwareTelemetryFor(component));
        var plan = new HardwareTestPlan(component, component == HardwareComponent.Disk ? 300 : (int)_duration.SelectedItem, component == HardwareComponent.Disk ? 10 : (int)_load.SelectedItem, component == HardwareComponent.Cpu ? (int)_threads.SelectedItem : 1,
            component == HardwareComponent.Ram ? (int)_memory.SelectedItem : 16, component == HardwareComponent.Disk ? (int)_disk.SelectedItem : 16, volume, 0, _sources.HardwareTelemetryFor(component).GpuLuid)
        { CpuStopC = cpuStop, ComputeStress = component == HardwareComponent.Gpu && _gpuMode.SelectedIndex == 0, VramMiB = component == HardwareComponent.Gpu && _gpuMode.SelectedIndex == 1 ? (int)_vram.SelectedItem : 0,
          StorageBenchmark = component == HardwareComponent.Disk && _benchmark.IsChecked == true, StorageDisk = component == HardwareComponent.Disk ? _sources.HardwareStorageDisk : null };
        var refusal = HardwareSafety.Check(plan, _sources.HardwareTelemetryFor(component), DateTimeOffset.UtcNow, false);
        if (refusal is not null) { _status.Text = refusal + " Bật Live/cảm biến hợp lệ trong Hardware Monitor rồi kiểm tra lại; không tự bỏ guard."; return; }
        if (ProductMessage.Show(this, Confirmation(plan), plan.HighLoad ? "Xác nhận tải cao có chủ đích" : "Xác nhận kiểm tra phần cứng", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) { return; }
        _cancel = new(); _start.IsEnabled = false; _stop.IsEnabled = true; options.IsEnabled = false; _points.Clear(); _livePoint.Update(null); _displayRows.Clear(); _displayRows.Add(_livePoint); _plot.InvalidateVisual();
        try
        {
            await _run(async () =>
            {
                var result = await HardwareTestSession.RunAsync(plan, () => _sources.HardwareTelemetryFor(component), point =>
                { if (_points.Count >= 256) { _points.RemoveAt(1); } _points.Add(point); _livePoint.Update(point); _plot.InvalidateVisual(); _status.Text = $"{component} · {point.Seconds:N1}s · {point.VerifiedUnits:N0} đã kiểm · {point.Errors:N0} sai khác · nguồn {_sources.HardwareTelemetryFor(component).Source}"; }, text => _status.Text = text, _cancel.Token);
                _model.RecordHardware(result); _status.Text = result.Summary + " Lưu/so lại trong Chẩn đoán sâu → Lưu báo cáo.";
            });
        }
        catch (Exception e) when (e is IOException or InvalidDataException or OperationCanceledException or ArgumentException or System.ComponentModel.Win32Exception or InvalidOperationException)
        { _status.Text = "Bài thử chưa hoàn tất: " + e.Message + ". Không coi là phần cứng đạt/không đạt khi chưa đủ bằng chứng."; }
        finally { _displayRows.Clear(); foreach (var point in _points) { var row = new PointDisplay(); row.Update(point); _displayRows.Add(row); } _cancel.Dispose(); _cancel = null; _start.IsEnabled = true; _stop.IsEnabled = false; options.IsEnabled = true; if (_closeRequested) { Close(); } }
    }
    internal static string? ResolveVolume(HardwareComponent component, string? selected, string systemDirectory)
    {
        var root = component == HardwareComponent.Disk ? selected : Path.GetPathRoot(systemDirectory);
        return root is { Length: 3 } && char.IsAsciiLetter(root[0]) && root[1..] == ":\\" ? char.ToUpperInvariant(root[0]) + ":\\" : null;
    }
    // Keep one live row/canvas while loading. A growing/recreated visual tree
    // makes automation clients repeatedly enumerate every peer under CPU load.
    // All real points stay in memory and the complete table is published on exit.
    private sealed class PointDisplay : INotifyPropertyChanged
    {
        public HardwareTestPoint? Point { get; private set; }
        internal void Update(HardwareTestPoint? point) { Point = point; PropertyChanged?.Invoke(this, new(nameof(Point))); }
        public event PropertyChangedEventHandler? PropertyChanged;
    }
    private sealed class HardwarePlot(Func<IReadOnlyList<HardwareTestPoint>> read, Func<string> caption) : FrameworkElement
    {
        protected override void OnRender(DrawingContext drawing)
        {
            base.OnRender(drawing);
            drawing.DrawRectangle(new SolidColorBrush(Color.FromRgb(13, 29, 43)), null, new Rect(RenderSize));
            var points = read();
            var end = points.Count == 0 ? 1 : Math.Max(1, points[^1].Seconds);
            var geometry = new StreamGeometry();
            using (var context = geometry.Open())
            {
                double? previous = null; string? source = null;
                foreach (var p in points)
                {
                    if (p.TemperatureC is not { } value) { previous = null; continue; }
                    var at = new Point(p.Seconds / end * ActualWidth, 135 - Math.Clamp(value, 0, 100) / 100 * 130);
                    if (previous is null || source != p.TemperatureSource || p.Seconds - previous > 2.5) { context.BeginFigure(at, false, false); }
                    else { context.LineTo(at, true, false); }
                    previous = p.Seconds; source = p.TemperatureSource;
                }
            }
            geometry.Freeze(); drawing.DrawGeometry(null, new Pen(Brushes.MediumTurquoise, 2), geometry);
            drawing.DrawText(new FormattedText(caption(), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 11, Brushes.LightSteelBlue, VisualTreeHelper.GetDpi(this).PixelsPerDip), new Point(8, 8));
        }
    }
}
