using System.ComponentModel;
using System.Windows;

namespace Nexalyt.Desktop;

public partial class MainWindow
{
    internal bool EnablePortableSensors { get; init; }
    private CancellationTokenSource? _portableSensorStop;
    private Task? _portableSensorTask;
    private PortableSensorFrame? _portableSensorResource;
    private bool _portableSensorElevated;
    private bool _portableSensorExitUnconfirmed;
    private bool _sensorInstallerRunning;

    private void TickPortableSensors()
    {
        if (!EnablePortableSensors || _closing || _sensorInstallerRunning || !PortableSensorSession.Available) { return; }
        if (_viewModel.LiveIndicator != "Live")
        { _portableSensorStop?.Cancel(); _viewModel.PresentPortableSensors(null); return; }
        if (_portableSensorResource is not null && _viewModel.PortableSensors is null)
        { _viewModel.PresentPortableSensors(null, "Dữ liệu cảm biến đã cũ; đang chờ mẫu mới."); }
        if (_portableSensorTask is null && !_portableSensorExitUnconfirmed && ReadyForOptionalWork(5))
        {
            _portableSensorStop = CancellationTokenSource.CreateLinkedTokenSource(_windowLifetime.Token);
            _portableSensorTask = RunPortableSensorsAsync(_portableSensorStop.Token);
        }
    }

    private async Task RunPortableSensorsAsync(CancellationToken token)
    {
        try
        {
            await Task.Run(() => PortableSensorSession.RunAsync(_portableSensorElevated, frame => Dispatcher.InvokeAsync(() =>
            {
                if (_closing || token.IsCancellationRequested || _viewModel.LiveIndicator != "Live") { return; }
                _portableSensorResource = frame;
                SupportSourceState.UpdateSensors(frame.Status, frame);
                _viewModel.PresentPortableSensors(frame);
            }).Task, token), token);
        }
        catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException or Win32Exception or
            OperationCanceledException or ObjectDisposedException or System.Text.Json.JsonException or InvalidOperationException)
        {
            _portableSensorExitUnconfirmed |= error is System.IO.IOException { Message: "SensorHelperExitUnconfirmed" };
            var failureCode = SupportSourceState.SensorFailure(error);
            var status = error is Win32Exception { NativeErrorCode: 1223 } ? "Bạn đã từ chối quyền đọc cảm biến nâng cao. Live cơ bản vẫn hoạt động."
                : token.IsCancellationRequested ? "Cảm biến phần cứng đã dừng."
                : _portableSensorExitUnconfirmed ? "Chưa xác nhận helper cảm biến đã thoát; chưa thể khởi chạy lại."
                : "Không đọc được cảm biến phần cứng. Kiểm tra thành phần cảm biến, quyền truy cập hoặc xuất gói báo lỗi.";
            _viewModel.PresentPortableSensors(null, status + " · " + failureCode);
            SupportSourceState.UpdateSensors(error is Win32Exception { NativeErrorCode: 1223 } ? "PermissionDenied"
                : token.IsCancellationRequested ? "Stopped"
                : error is System.IO.IOException { Message: "SensorArtifactMismatch" or "SensorPeerRejected" or "SensorDeploymentUnexpectedEntry" } ? "IntegrityRejected"
                : error is System.IO.FileNotFoundException or System.IO.DirectoryNotFoundException ? "DeploymentMissing"
                : error is OperationCanceledException ? "Timeout" : "Failed");
        }
        finally { _portableSensorResource = null; }
    }

    private async Task StopPortableSensorsAsync()
    {
        _portableSensorStop?.Cancel();
        _viewModel.PresentPortableSensors(null);
        if (_portableSensorTask is { } task)
        {
            try { await task.WaitAsync(TimeSpan.FromSeconds(8)); }
            catch (TimeoutException) { _portableSensorExitUnconfirmed = true; }
            if (!task.IsCompleted) { return; }
        }
        _portableSensorStop?.Dispose(); _portableSensorStop = null;
    }

    private async void OnEnablePortableSensors(object sender, RoutedEventArgs e)
    {
        if (!EnablePortableSensors || _portableSensorExitUnconfirmed || _closing || _viewModel.LiveIndicator != "Live") { return; }
        if (ProductMessage.Show(this,
            "Đọc cảm biến CPU/bo mạch bằng helper riêng có quyền quản trị. Không thay đổi quạt, xung, điện áp hoặc cấu hình Windows. Nguồn cần PawnIO chính thức đã được cài; phần cứng không cung cấp cảm biến có thể vẫn N/A. Bạn muốn tiếp tục?",
            "Cảm biến nâng cao", MessageBoxButton.YesNo, MessageBoxImage.Information, MessageBoxResult.No) != MessageBoxResult.Yes) { return; }
        await StopPortableSensorsAsync();
        if (_portableSensorExitUnconfirmed || _closing) { return; }
        _portableSensorElevated = true; _portableSensorTask = null;
        TickPortableSensors();
    }

    private async void OnInstallSensorComponent(object sender, RoutedEventArgs e)
    {
        if (_sensorInstallerRunning || !EnablePortableSensors || _closing) { return; }
        if (ProductMessage.Show(this,
            "Mở bộ cài PawnIO 2.2.0 chính thức đi kèm Nexalyt. Đây là driver truy cập cảm biến phần cứng, cần quyền quản trị và có thể yêu cầu khởi động lại. Bạn tự duyệt trong bộ cài; Nexalyt không đổi bảo mật Windows và không tự gỡ driver dùng chung. Tiếp tục?",
            "Thành phần cảm biến", MessageBoxButton.YesNo, MessageBoxImage.Information, MessageBoxResult.No) != MessageBoxResult.Yes) { return; }
        _sensorInstallerRunning = true;
        await StopPortableSensorsAsync();
        try
        {
            var code = await SensorPrerequisite.InstallAsync();
            _viewModel.PresentPortableSensors(null, code == 0 ? "Bộ cài đã thoát. Bật cảm biến nâng cao để kiểm tra dữ liệu thực tế."
                : code == 3010 ? "Bộ cài yêu cầu restart. Lưu công việc và tự khởi động lại khi sẵn sàng."
                : "Thành phần cảm biến chưa được xác minh; mã bộ cài: " + code.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException or Win32Exception)
        { _viewModel.PresentPortableSensors(null, "Chưa cài được thành phần cảm biến; đã hủy hoặc không đủ quyền. Không tự thử lại."); }
        finally { _sensorInstallerRunning = false; }
    }
}
