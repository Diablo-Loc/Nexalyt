using System.ComponentModel;

namespace Nexalyt.Desktop;

public partial class MainWindow
{
    internal bool EnablePortableSensors { get; init; }
    private CancellationTokenSource? _portableSensorStop;
    private Task? _portableSensorTask;
    private PortableSensorFrame? _portableSensorResource;
    private bool _portableSensorExitFailed;
    private bool _portableSensorExitUnconfirmed => SensorStopBlocked(_portableSensorExitFailed, _portableSensorTask, _portableSensorStop);

    private void TickPortableSensors()
    {
        if (!EnablePortableSensors || _closing) { return; }
        if (_viewModel.LiveIndicator != "Live")
        { _portableSensorStop?.Cancel(); _viewModel.PresentPortableSensors(null); return; }
        if (_portableSensorResource is not null && _viewModel.PortableSensors is null)
        { _viewModel.PresentPortableSensors(null, "Dữ liệu cảm biến đã cũ; đang chờ mẫu mới."); }
        if (_portableSensorTask is null && !_portableSensorExitUnconfirmed && ReadyForOptionalWork(5) && PortableSensorSession.Available)
        {
            if (!AdministrationSession.Ready)
            {
                _viewModel.PresentPortableSensors(null, AppPreferences.Current.Language == "en"
                    ? "Basic Live is active. Advanced sensors need an active administrator session."
                    : "Live cơ bản vẫn chạy. Cảm biến nâng cao cần phiên quản trị còn hiệu lực.");
                SupportSourceState.UpdateSensors("PermissionDenied");
                _portableSensorTask = Task.CompletedTask;
                return;
            }
            _portableSensorStop = CancellationTokenSource.CreateLinkedTokenSource(_windowLifetime.Token);
            _portableSensorTask = RunPortableSensorsAsync(_portableSensorStop.Token);
        }
    }

    private async Task RunPortableSensorsAsync(CancellationToken token)
    {
        try
        {
            await Task.Run(() => PortableSensorSession.RunAsync(frame => Dispatcher.InvokeAsync(() =>
            {
                if (_closing || token.IsCancellationRequested || _viewModel.LiveIndicator != "Live") { return; }
                _portableSensorResource = frame;
                SupportSourceState.UpdateSensors(frame.Status, frame);
                _viewModel.PresentPortableSensors(frame);
            }).Task, token), token);
        }
        catch (Exception error) when (SensorReadFailure(error))
        {
            _portableSensorExitFailed |= error is System.IO.IOException { Message: "SensorHelperExitUnconfirmed" or "AdminLaunchUnverified" };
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
                : error is OperationCanceledException or TimeoutException ? "Timeout" : "Failed");
            if (!token.IsCancellationRequested && error is not Win32Exception { NativeErrorCode: 1223 })
            { SupportSession.Current?.Capture("sensor-error", error); }
        }
        finally { _portableSensorResource = null; }
    }

    private static bool SensorReadFailure(Exception error) => error is System.IO.IOException or System.IO.InvalidDataException
        or UnauthorizedAccessException or Win32Exception or OperationCanceledException or System.Text.Json.JsonException
        or InvalidOperationException or NotSupportedException or TimeoutException or System.Security.SecurityException
        or System.Security.Cryptography.CryptographicException;

    // The session task owns helper retirement. A caller's wait can expire before retirement
    // completes. Only an unconfirmed exit reported by the session itself is permanent.
    internal static bool SensorStopBlocked(bool failed, Task? task, CancellationTokenSource? stop) =>
        failed || task is { IsCompleted: false } && stop?.IsCancellationRequested == true;

    internal static async Task<bool> WaitForSensorStopAsync(Task task, TimeSpan limit)
    {
        using var deadline = new CancellationTokenSource(limit);
        try { await task.WaitAsync(deadline.Token); }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            if (!task.IsCompleted) { return false; }
            await task;
        }
        return true;
    }

    private async Task StopPortableSensorsAsync()
    {
        var stop = _portableSensorStop;
        stop?.Cancel();
        _viewModel.PresentPortableSensors(null);
        if (_portableSensorTask is { } task && !await WaitForSensorStopAsync(task, TimeSpan.FromSeconds(8))) { return; }
        if (ReferenceEquals(stop, _portableSensorStop)) { stop?.Dispose(); _portableSensorStop = null; }
    }

}
