using System.IO;
using System.Windows;
using System.Windows.Controls;
using Nexalyt.Contracts;
namespace Nexalyt.Desktop;
public partial class LatencyView : UserControl, IDisposable
{
    private CancellationTokenSource? _cancel;
    private Task? _work;
    private bool _closing;
    private LatencyReport? _shownReport;
    internal bool IsWorking => _work is { IsCompleted: false };
    internal Func<Task>? Prepare { get; set; }
    internal event Action? WorkingChanged;
    internal event Action<LatencyReport>? ReportReady;
    internal event Action<int>? ToolRequested;
    internal LatencyView() { InitializeComponent(); }
    private async void Start(object sender, RoutedEventArgs args) => await MeasureAsync();
    internal async Task MeasureAsync()
    {
        if (IsWorking || _closing || DataContext is DiagnosticsViewModel { CanMeasure: false }) { return; }
        if (DataContext is DiagnosticsViewModel model) { model.BeginLatencyAttempt(); }
        _cancel = new();
        // Publish ownership before any preparation or elevated launch can yield.
        var duration = int.Parse(((ComboBoxItem)DurationSelector.SelectedItem).Tag.ToString()!, System.Globalization.CultureInfo.InvariantCulture);
        _work = RunAsync(duration, _cancel.Token); WorkingChanged?.Invoke();
        try { await _work; }
        finally { _cancel.Dispose(); _cancel = null; WorkingChanged?.Invoke(); }
    }
    private async Task RunAsync(int durationSeconds, CancellationToken token)
    {
        await Task.Yield(); DurationSelector.IsEnabled = false; StartButton.IsEnabled = false; StopButton.IsEnabled = true; Activity.IsIndeterminate = true;
        DpcValue.Text = IsrValue.Text = "— µs"; FaultValue.Text = "—"; Drivers.ItemsSource = Processes.ItemsSource = Cpus.ItemsSource = ProcessCpu.ItemsSource = null;
        Coverage.Text = "Chưa có số liệu của lần đo này."; _shownReport = null; TimelinePlot.Children.Clear(); PlotCeiling.Text = PlotEnd.Text = "";
        try
        {
            if (Prepare is null) { throw new IOException("LatencyNotInstalled"); }
            Status.Text = "Đang tạm dừng và chờ bộ đo Live đóng…"; await Prepare(); token.ThrowIfCancellationRequested();
            var report = await LatencyCapture.RunAsync(message => Status.Text = message, token, durationSeconds);
            if (!_closing) { ReportReady?.Invoke(report); Present(report); }
        }
        catch (OperationCanceledException) { Status.Text = token.IsCancellationRequested ? "Đã hủy · bộ thu đã thoát. Chưa có kết quả đo đầy đủ." : "Hết thời gian chờ kết quả · bộ thu đã thoát. Không kết luận về driver."; }
        catch (System.ComponentModel.Win32Exception error) when (error.NativeErrorCode == 1223) { Status.Text = "Bạn đã hủy UAC · chưa bắt đầu đo. Live giữ trạng thái tạm dừng."; }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) { Status.Text = "Bản cài chưa có bộ thu độ trễ. Cần cập nhật bản cài trước khi đo."; }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception or System.Security.SecurityException or System.Text.Json.JsonException or ArgumentException)
        { Status.Text = error is IOException { Message: "LatencyBusy" } ? "Đang có tác vụ khác. Đóng WinUtil hoặc chờ bảo trì / phiên ghi kết thúc rồi đo lại." : "Chưa nhận được kết quả đo hợp lệ. Live giữ trạng thái tạm dừng; không có kết luận về driver."; }
        finally { Activity.IsIndeterminate = false; DurationSelector.IsEnabled = !_closing; StartButton.IsEnabled = !_closing; StopButton.IsEnabled = false; }
    }
    internal void Present(LatencyReport? report)
    {
        if (report is null)
        {
            _shownReport = null; TimelinePlot.Children.Clear(); PlotCeiling.Text = PlotEnd.Text = "";
            DpcValue.Text = IsrValue.Text = "— µs"; FaultValue.Text = "—";
            Drivers.ItemsSource = Processes.ItemsSource = Cpus.ItemsSource = ProcessCpu.ItemsSource = null;
            StartButton.Content = "Đo"; Coverage.Text = "Báo cáo đang xem không có phép đo độ trễ.";
            Status.Text = "Chưa có phép đo độ trễ trong báo cáo đang xem.";
            return;
        }
        LatencyProtocol.Validate(report, report.Nonce); _shownReport = report; RenderPlot(); StartButton.Content = "Đo lại";
        DpcValue.Text = $"{report.HighestDpcUs:N2} µs"; IsrValue.Text = $"{report.HighestIsrUs:N2} µs"; FaultValue.Text = $"{report.HardFaults:N0}";
        Drivers.ItemsSource = report.Modules; Processes.ItemsSource = report.Processes; Cpus.ItemsSource = report.Cpus; ProcessCpu.ItemsSource = report.CpuActivity;
        Status.Text = $"{(report.Complete ? "Đã đo đủ" : "Kết quả một phần")} · {report.DurationSeconds:N1} / {report.RequestedDurationSeconds:N0} giây · {report.StartedUtc.ToLocalTime():HH:mm:ss} · {StopLabel(report.StopReason)}";
        Coverage.Text = $"DPC {report.DpcCount:N0} · ISR {report.IsrCount:N0} · sự kiện mất {report.EventsLost:N0}, buffer mất {report.BuffersLost:N0}. " +
            $"Chưa gắn được driver: {report.UnmappedRoutines:N0}; hard fault chưa gắn tiến trình: {report.UnknownProcessFaults:N0}; sự kiện không hợp lệ: {report.InvalidEvents:N0}. " +
            (report.Limited ? "Đã chạm giới hạn dữ liệu; không suy rộng toàn máy. " : "") +
             $"Khoảng biểu đồ {report.TimelineBucketSeconds} giây. " + IsrClassification(report) + "Tổng thời gian có thể gồm xử lý lồng nhau, không phải % CPU. DPC/ISR không phải độ trễ chuột; hard page fault không đồng nghĩa RAM hỏng. Không tự tắt driver/dịch vụ từ bảng này.";
    }
    private void OpenRecommendedTool(object sender, RoutedEventArgs args)
    { if (DataContext is DiagnosticsViewModel { CanRead: true, LatencyConclusion: { } conclusion }) { ToolRequested?.Invoke(conclusion.Tool); } }
    private void PlotSizeChanged(object sender, SizeChangedEventArgs args) => RenderPlot();
    private void RenderPlot()
    {
        if (TimelinePlot is null || PlotCeiling is null || PlotEnd is null) { return; }
        TimelinePlot.Children.Clear();
        if (_shownReport is not { Timeline.Length: > 0 } report || report.DurationSeconds <= 0 || TimelinePlot.ActualWidth <= 0) { return; }
        var ceiling = report.Timeline.Max(row => Math.Max(row.HighestDpcUs, row.HighestIsrUs));
        PlotCeiling.Text = $"Thang tự động · {ceiling:N1} µs"; PlotEnd.Text = $"{report.DurationSeconds:N1} giây";
        foreach (var interval in report.Timeline)
        {
            var peak = Math.Max(interval.HighestDpcUs, interval.HighestIsrUs);
            var to = Math.Min(report.DurationSeconds, interval.Second + report.TimelineBucketSeconds);
            var x = TimelinePlot.ActualWidth * interval.Second / report.DurationSeconds;
            var width = TimelinePlot.ActualWidth * Math.Max(0, to - interval.Second) / report.DurationSeconds;
            var height = ceiling > 0 ? Math.Max(1, peak / ceiling * 70) : 1;
            var bar = new Button { MinHeight = 0, MinWidth = 0, Padding = new Thickness(0), Width = Math.Max(1, width - 2), Height = height,
                Background = new System.Windows.Media.SolidColorBrush(interval.HighestDpcUs >= interval.HighestIsrUs ? System.Windows.Media.Color.FromRgb(74, 164, 207) : System.Windows.Media.Color.FromRgb(162, 137, 204)),
                ToolTip = $"{report.StartedUtc.AddSeconds(interval.Second).ToLocalTime():HH:mm:ss} · DPC {interval.HighestDpcUs:N2} µs · ISR {interval.HighestIsrUs:N2} µs" };
            System.Windows.Automation.AutomationProperties.SetName(bar, bar.ToolTip as string ?? "Mốc độ trễ");
            bar.Click += (_, _) =>
            {
                if (DataContext is DiagnosticsViewModel model)
                { model.SelectedInterval = model.Timeline.FirstOrDefault(row => row.FromUtc == report.StartedUtc.AddSeconds(interval.Second)); TimeDetails.IsExpanded = true; }
            };
            Canvas.SetLeft(bar, x); Canvas.SetTop(bar, 75 - height); TimelinePlot.Children.Add(bar);
        }
    }
    internal static string IsrClassification(LatencyReport report) => report.IsrClasses.Length == 0 ? "" :
        (report.IsrClassesComplete ? "Phân loại ISR: " : "Phân loại ISR một phần: ") + string.Join("; ", report.IsrClasses.Select(row =>
            $"opcode {row.Opcode}/v{row.Version}/claimed={row.ReturnValue}: {row.Count:N0}, max {row.MaximumUs:N2} µs")) + ". ";
    internal static string StopLabel(string reason) => reason switch { "DurationElapsed" => "hết thời gian đo", "Cancelled" => "bạn đã dừng", "LostEvents" => "nguồn đo mất sự kiện", "EventLimit" => "chạm giới hạn dữ liệu", "ResourceLimit" => "dừng để giữ ngân sách tài nguyên", "ParentExited" => "ứng dụng đã đóng", _ => "nguồn đo chưa hoàn tất" };
    private void Stop(object sender, RoutedEventArgs args) => Cancel();
    internal void Cancel() { if (_cancel is not null) { Status.Text = "Đang dừng · chờ bộ thu đóng phiên đo…"; _cancel.Cancel(); } }
    public void Dispose() { _closing = true; Cancel(); if (!IsWorking) { _cancel?.Dispose(); _cancel = null; } GC.SuppressFinalize(this); }
    internal async Task CloseAsync() { _closing = true; Cancel(); if (_work is { } work) { await work; } }
}
