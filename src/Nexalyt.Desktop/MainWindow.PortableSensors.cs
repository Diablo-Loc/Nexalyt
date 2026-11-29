using System.ComponentModel;

namespace Nexalyt.Desktop;

public partial class MainWindow
{
    internal bool EnablePortableSensors { get; init; }
    private CancellationTokenSource? _portableSensorStop;
    private Task? _portableSensorTask;
    private PortableSensorFrame? _portableSensorResource;
    private bool _portableSensorExitUnconfirmed;

    private void TickPortableSensors()
    {
        if (!EnablePortableSensors || _closing || !PortableSensorSession.Available) { return; }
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
            await Task.Run(() => PortableSensorSession.RunAsync(true, frame => Dispatcher.InvokeAsync(() =>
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
            if (!token.IsCancellationRequested && error is not Win32Exception { NativeErrorCode: 1223 })
            { SupportSession.Current?.Capture("sensor-error", error); }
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

}
