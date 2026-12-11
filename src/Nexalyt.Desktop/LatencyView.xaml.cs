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
    internal bool IsWorking => _work is { IsCompleted: false };
    internal Func<Task>? Prepare { get; set; }
    internal event Action? WorkingChanged;
    internal event Action<LatencyReport>? ReportReady;
    internal LatencyView() { InitializeComponent(); }
    private async void Start(object sender, RoutedEventArgs args) => await MeasureAsync();
    internal async Task MeasureAsync()
    {
        if (IsWorking || _closing) { return; }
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
        Coverage.Text = "Chưa có số liệu của lần đo này.";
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
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception or System.Security.SecurityException or System.Text.Json.JsonException or ArgumentException)
        { Status.Text = error is IOException { Message: "LatencyBusy" } ? "Đang có tác vụ khác. Đóng WinUtil hoặc chờ bảo trì / phiên ghi kết thúc rồi đo lại." : "Chưa nhận được kết quả đo hợp lệ. Live giữ trạng thái tạm dừng; không có kết luận về driver."; }
        finally { Activity.IsIndeterminate = false; DurationSelector.IsEnabled = !_closing; StartButton.IsEnabled = !_closing; StopButton.IsEnabled = false; }
    }
    internal void Present(LatencyReport report)
    {
        LatencyProtocol.Validate(report, report.Nonce);
        DpcValue.Text = $"{report.HighestDpcUs:N2} µs"; IsrValue.Text = $"{report.HighestIsrUs:N2} µs"; FaultValue.Text = $"{report.HardFaults:N0}";
        Drivers.ItemsSource = report.Modules; Processes.ItemsSource = report.Processes; Cpus.ItemsSource = report.Cpus; ProcessCpu.ItemsSource = report.CpuActivity;
        Status.Text = $"{(report.Complete ? "Đã đo đủ" : "Kết quả một phần")} · {report.DurationSeconds:N1} / {report.RequestedDurationSeconds:N0} giây · {report.StartedUtc.ToLocalTime():HH:mm:ss} · {StopLabel(report.StopReason)}";
        Coverage.Text = $"DPC {report.DpcCount:N0} · ISR {report.IsrCount:N0} · sự kiện mất {report.EventsLost:N0}, buffer mất {report.BuffersLost:N0}. " +
            $"Chưa gắn được driver: {report.UnmappedRoutines:N0}; hard fault chưa gắn tiến trình: {report.UnknownProcessFaults:N0}; sự kiện không hợp lệ: {report.InvalidEvents:N0}. " +
            (report.Limited ? "Đã chạm giới hạn dữ liệu; không suy rộng toàn máy. " : "") +
             $"Khoảng biểu đồ {report.TimelineBucketSeconds} giây. " + IsrClassification(report) + "Tổng thời gian có thể gồm xử lý lồng nhau, không phải % CPU. DPC/ISR không phải độ trễ chuột; hard page fault không đồng nghĩa RAM hỏng. Không tự tắt driver/dịch vụ từ bảng này.";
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
