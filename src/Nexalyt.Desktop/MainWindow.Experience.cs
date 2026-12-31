using System.Windows;
using System.Windows.Controls;
namespace Nexalyt.Desktop;

public partial class MainWindow
{

    public sealed record HomeOverviewPresentation(string Badge, string Headline, string Summary, string Action, string Destination, string Tone, string Evidence = "");
    public static readonly DependencyProperty OverviewHomeProperty = DependencyProperty.Register(nameof(OverviewHome), typeof(HomeOverviewPresentation), typeof(MainWindow),
        new PropertyMetadata(new HomeOverviewPresentation("CHƯA CÓ SỐ ĐO", "Chưa có số liệu trực tiếp", "Xem nguồn và trạng thái trước khi diễn giải kết quả.", "Xem trạng thái Live →", "details", "info")));
    public HomeOverviewPresentation OverviewHome => (HomeOverviewPresentation)GetValue(OverviewHomeProperty);

    internal static HomeOverviewPresentation DescribeHome(bool faulted, bool live, bool fresh, bool recording, bool unsaved,
        bool canResume, IReadOnlyList<DiagnosticFinding> findings)
    {
        if (faulted) { return new("LIVE ĐÃ DỪNG", "Cần xem lại phiên giám sát", "Nexalyt đã dừng Live. Xem lý do trước khi tiếp tục; số cũ không phải số liệu hiện tại.", "Xem lý do dừng →", "details", "attention"); }
        var finding = findings.Where(f => f.Rule is "SYS-STORAGE-HEALTH" or "SYS-SPACE-01" or "SYS-THERMAL" or "SYS-RAM-01" or "SYS-CPU-01").OrderBy(f => f.Rule == "SYS-STORAGE-HEALTH" ? 0 : f.Rule == "SYS-SPACE-01" ? 1 : f.Rule == "SYS-THERMAL" ? 2 : 3).FirstOrDefault();
        if (live && finding is not null)
        {
            var storage = finding.Rule == "SYS-SPACE-01";
            return new("CÓ DẤU HIỆU CẦN XEM", finding.Title, finding.Summary,
                storage ? "Xem dữ liệu chiếm chỗ →" : "Xem bằng chứng →", storage ? "storage" : "diagnostics", "attention", finding.Evidence);
        }
        if (recording) { return new("ĐANG GHI SỐ LIỆU", "Giữ lại diễn biến của máy", "Bạn có thể chuyển trang. Dừng ghi để xem lại hoặc xuất tệp; Live tiếp tục riêng.", "Mở phiên đang ghi →", "history", "info"); }
        if (unsaved) { return new("PHIÊN GHI CHƯA XUẤT", "Giữ lại phiên bạn vừa ghi", "Phiên còn trong bộ nhớ. Xuất tệp từ Lịch sử nếu bạn muốn giữ lại sau khi đóng app.", "Xem & xuất phiên →", "history", "info"); }
        if (!live) { return new("CHƯA THEO DÕI TRỰC TIẾP", canResume ? "Live đang tạm dừng" : "Chưa có số liệu trực tiếp", "Dữ liệu thiếu hoặc đã dừng không cho biết máy khỏe hay có lỗi.", canResume ? "Tiếp tục Live →" : "Xem trạng thái Live →", canResume ? "resume" : "details", "info"); }
        return fresh ? new("SỐ LIỆU ĐANG CẬP NHẬT", "Bạn muốn kiểm tra điều gì?", "Đây là số đo hiện tại, chưa phải kiểm tra toàn diện. Chọn công cụ theo điều bạn đang gặp.", "Chẩn đoán hệ thống →", "diagnostics", "info")
            : new("ĐANG CHỜ SỐ ĐO", "Một số dữ liệu chưa sẵn sàng", "N/A là chưa có số đo hợp lệ, không phải 0 hoặc dấu hiệu hỏng. Xem nguồn và giới hạn đang có.", "Xem nguồn cảm biến →", "hardware", "info");
    }
    internal static HomeOverviewPresentation? LiveRecoveryHome(MainViewModel model, bool english)
    {
        if (model.RequiresNormalLaunch)
        {
            return english
                ? new("LIVE", "Open Nexalyt normally", "On Windows x64, use the regular shortcut. Only the helper needs administrator approval.", "View details →", "details", "info")
                : new("LIVE", "Mở Nexalyt bằng quyền thường", "Trên Windows x64, mở bằng biểu tượng ứng dụng. Chỉ cấp quyền quản trị cho bộ trợ giúp khi cần.", "Xem chi tiết →", "details", "info");
        }
        if (!model.MayRetryTimedOutRead || model.HasUnsavedSystemRecordings || model.HasRetainedGuardFailure) { return null; }
        return english
            ? new("LIVE", "The collector took too long", "The previous collector has closed. You can start a new session here.", "Resume Live →", "resume", "info")
            : new("LIVE", "Bộ thu phản hồi chậm", "Bộ thu trước đã đóng. Bạn có thể mở phiên mới ngay tại đây.", "Tiếp tục Live →", "resume", "info");
    }

    private void RefreshOverviewHome()
    {
        var now = DateTimeOffset.UtcNow;
        var live = _viewModel.CanStopMonitoring;
        var fresh = _viewModel.Cards.Any(c => c.Capability.MetricId is "cpu.utilization" or "memory.physical.used.percent" &&
            c.Quality == Nexalyt.Domain.MeasurementQuality.Measured && c.Observation is { } o && now - o.Measurement.TimestampUtc is var age && age >= TimeSpan.Zero && age <= TimeSpan.FromSeconds(15));
        var findings = live ? DiagnosticsAnalysis.System(_viewModel.Cards, null, now,
            _viewModel.CounterRows.Select(row => row.Observation).ToArray(), _viewModel.StorageHealthCards, _viewModel.DiagnosticCpuTemperature, _viewModel.DiagnosticCpuTemperatureSource) : [];
        var next = LiveRecoveryHome(_viewModel, AppPreferences.Current.Language == "en") ??
            DescribeHome(_viewModel.HasRetainedGuardFailure || _viewModel.State == DashboardState.Faulted, live, fresh,
            _viewModel.CanStopRecording, _viewModel.HasUnsavedSystemRecordings, _viewModel.CanResumePreview, findings);
        if (OverviewHome != next) { SetValue(OverviewHomeProperty, next); }
    }
    private void OnHomePrimary(object sender, RoutedEventArgs args)
    {
        // Re-evaluate existing source state at click time; never apply a stored recommendation.
        RefreshOverviewHome();
        switch (OverviewHome.Destination)
        {
            case "history": ShowHistory(); break;
            case "hardware": OpenHardwareMonitor(); break;
            case "storage": _expertToolIndex = 0; ExpertOptimizationTab.IsSelected = true; _deepStoragePage?.ShowTool(0); break;
            case "diagnostics": OpenSystemDiagnostics(); break;
            case "resume": OnResumePreview(sender, args); break;
            default: OpenDetails(); break;
        }
    }
    private void OnHomeGaming(object sender, RoutedEventArgs args) => OpenGamingBenchmark();
    private void OnHomeCleaner(object sender, RoutedEventArgs args) => OpenMaintenanceSection(1);

    public string ProductShortVersion { get; } = ReleaseDistribution.CurrentVersion;
    public string ProductIdentityText => "Nexalyt · " + ProductShortVersion;
    public string ProductVersionText => ProductShortVersion + " · Windows x64";
    private void OnExpertFlyout(object sender, RoutedEventArgs args)
    {
        if (ExpertOptimizationTab.Template.FindName("ExpertFlyout", ExpertOptimizationTab) is System.Windows.Controls.Primitives.Popup popup)
        { ExpertOptimizationTab.IsSelected = true; popup.IsOpen = !popup.IsOpen; args.Handled = true; }
    }
    private void CloseExpertFlyout()
    {
        if (ExpertOptimizationTab.Template.FindName("ExpertFlyout", ExpertOptimizationTab) is System.Windows.Controls.Primitives.Popup popup) { popup.IsOpen = false; }
    }
    private void OnShellPopupKeyDown(object sender, System.Windows.Input.KeyEventArgs args)
    {
        if (args.Key == System.Windows.Input.Key.Escape && sender is System.Windows.Controls.Primitives.Popup popup) { popup.IsOpen = false; args.Handled = true; }
    }
    private void OnShellPopupOpened(object? sender, EventArgs args)
    {
        if (sender is System.Windows.Controls.Primitives.Popup { Child: FrameworkElement content }) { UiText.Schedule(content); }
    }
    private void OnShowActivity(object sender, RoutedEventArgs args)
    {
        ActivitySummaryText.Text = UiText.Translate(!string.IsNullOrEmpty(ActivityLabel) ? ActivityLabel
            : _viewModel.CanStopMonitoring ? "Live đang hoạt động. Không có tác vụ thay đổi hệ thống đang chạy." : "Không có tác vụ đang chạy.");
        ActivityFlyout.IsOpen = !ActivityFlyout.IsOpen;
    }
    private void OnActivityDestination(object sender, RoutedEventArgs args) { ActivityFlyout.IsOpen = false; OnOpenActiveTask(sender, args); }
    private void OnActivityHistory(object sender, RoutedEventArgs args) { ActivityFlyout.IsOpen = false; OpenMaintenanceHistory(); }
    private void OnActivitySupport(object sender, RoutedEventArgs args) { ActivityFlyout.IsOpen = false; OpenSupport(); }
    private TabItem? _settingsOrigin;
    private TabItem? _maintenanceOrigin;
    private CancellationTokenSource? _maintenanceCloseWait;
    private bool _maintenanceCloseQueued;
    private bool _stopTasksOnClose;
    private bool _winUtilCloseBlocked;
    private TaskCompletionSource? _pendingCloseAdmission;
    private void ResolvePendingLiveAdmission()
    {
        var pending = _pendingCloseAdmission; _pendingCloseAdmission = null;
        pending?.TrySetResult();
    }
    public static readonly DependencyProperty WaitingForMaintenanceCloseProperty = DependencyProperty.Register(
        nameof(WaitingForMaintenanceClose), typeof(bool), typeof(MainWindow), new PropertyMetadata(false));
    public bool WaitingForMaintenanceClose => (bool)GetValue(WaitingForMaintenanceCloseProperty);
    internal async Task RequestMaintenanceCloseAsync(bool stopTasks = false)
    {
        if (WaitingForMaintenanceClose || _closing) { return; }
        _pendingCloseAdmission ??= new(TaskCreationOptions.RunContinuationsAsynchronously);
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(_windowLifetime.Token);
        _maintenanceCloseWait = wait;
        _stopTasksOnClose = stopTasks;
        SetValue(WaitingForMaintenanceCloseProperty, true);
        _winUtilCloseBlocked = false;
        // A closing window must never receive a new cleanup approval, in either mode.
        if (stopTasks) { _diagnosticsPage?.CancelLatency(); }
        if (stopTasks || _maintenance.CleanupPreviewRunning) { _maintenance.CancelScan(); }
        // Live is continuous, not a maintenance task to wait out. Pause it now,
        // retaining history/session ownership if the user later keeps the app open.
        // Wait mode still lets a recording/benchmark and its hardware stream finish.
        var liveStop = Task.CompletedTask; var guardStop = Task.CompletedTask;
        if (_viewModel.CanStopMonitoring && (stopTasks || !_viewModel.CanStopRecording && !HasActiveBenchmark))
        {
            _closeLiveStopRequested = true;
            liveStop = _viewModel.StopMonitoringAsync();
            guardStop = _cancelDevelopmentTrial?.Invoke() ?? Task.CompletedTask;
        }
        RefreshActivity();
        try
        {
            await Task.WhenAll(guardStop, liveStop);
            wait.Token.ThrowIfCancellationRequested();
            if (_maintenance.EmbeddedWinUtilOpen && !await _maintenance.CloseEmbeddedWinUtilAsync(stopTasks, wait.Token))
            {
                wait.Token.ThrowIfCancellationRequested();
                // A refusal, lost connection or timeout never permits abandoning a child.
                _expertToolIndex = 3;
                ExpertOptimizationTab.IsSelected = true;
                _deepStoragePage?.ShowTool(3);
                _winUtilCloseBlocked = true;
                return;
            }
            await _maintenance.WaitForIdleAsync(wait.Token);
            if (!stopTasks)
            {
                while (HasActiveBenchmark || _viewModel.CanStopRecording)
                { await Task.Delay(250, wait.Token); }
            }
            _maintenanceCloseQueued = true;
            // The original Closing event must unwind before the terminal Close.
            _ = Dispatcher.BeginInvoke(() => { if (!_closing && _maintenanceCloseQueued) { Close(); } });
        }
        catch (OperationCanceledException) when (wait.IsCancellationRequested) { }
        catch (System.IO.IOException) { SupportSession.Current?.Record("close-pending"); }
        finally
        {
            _maintenanceCloseWait = null;
            SetValue(WaitingForMaintenanceCloseProperty, false);
            if (!_maintenanceCloseQueued) { ResolvePendingLiveAdmission(); }
            RefreshActivity();
        }
    }
    internal void CancelMaintenanceClose()
    {
        _maintenanceCloseQueued = false;
        _stopTasksOnClose = false;
        if (!_closing) { _explicitExit = false; }
        _maintenanceCloseWait?.Cancel();
        ResolvePendingLiveAdmission();
    }
    private void OnCancelMaintenanceClose(object sender, RoutedEventArgs args) { CancelMaintenanceClose(); ActivityFlyout.IsOpen = false; }
    private void TrackMaintenanceOrigin(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(() => TrackMaintenanceOrigin(sender, args)); return; }
        if (_closing) { return; }
        if (!_maintenance.IsWorking) { _maintenanceOrigin = null; _winUtilCloseBlocked = false; }
        else { _maintenanceOrigin ??= DashboardTabs.SelectedItem as TabItem; }
        RefreshActivity();
    }
    public static readonly DependencyProperty ActivityLabelProperty = DependencyProperty.Register(
        nameof(ActivityLabel), typeof(string), typeof(MainWindow), new PropertyMetadata(""));
    public string ActivityLabel => (string)GetValue(ActivityLabelProperty);

    private void RefreshActivity()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(RefreshActivity); return; }
        if (_closing) { return; }
        var interrupted = _viewModel.HasRetainedGuardFailure || _viewModel.State == DashboardState.Faulted;
        var text = WaitingForMaintenanceClose ? "Đang chờ tác vụ kết thúc để đóng · có thể giữ app mở" : _winUtilCloseBlocked ? "WinUtil chưa xác nhận đóng · kiểm tra tại WinUtil" : interrupted ? "Live đã dừng · xem lý do" : _diagnosticsPage?.LatencyWorking == true ? "Đang kiểm tra chẩn đoán" : _gamingLabPage?.IsCapturing == true ? "Đang ghi benchmark"
            : _maintenance.EmbeddedWinUtilOpen ? "WinUtil đang mở"
            : _maintenance.IsWorking ? "Đang bảo trì"
            : _viewModel.CanStopRecording ? "Đang ghi số liệu" : SupportSession.Current?.PreviousInterrupted == true ? "Có báo cáo phiên trước" : "";
        SetValue(ActivityLabelProperty, text);
    }
    private void OnOpenActiveTask(object sender, RoutedEventArgs args)
    {
        if (_viewModel.HasRetainedGuardFailure || _viewModel.State == DashboardState.Faulted) { DetailsTab.IsSelected = true; }
        else if (_diagnosticsPage?.LatencyWorking == true) { RecommendationsTab.IsSelected = true; }
        else if (_gamingLabPage?.IsCapturing == true) { OpenGamingBenchmark(); }
        else if (_maintenance.IsWorking && _maintenanceOrigin is { } origin) { origin.IsSelected = true; }
        else if (_viewModel.CanStopRecording) { ShowHistory(); }
        else if (SupportSession.Current?.PreviousInterrupted == true) { OpenSupport(); }
        else { DetailsTab.IsSelected = true; }
    }
    internal void ReturnFromSettings()
    {
        if (_settingsOrigin is { } origin) { origin.IsSelected = true; _settingsOrigin = null; }
        else { OpenGamingDiagnosis(); }
    }
    internal void OpenMaintenanceSection(int index)
    {
        if (index is < 0 or > 3) { return; }
        OptimizationTab.IsSelected = true;
        _maintenancePage?.ShowSection(index);
    }
    internal void OpenMaintenanceApplications(bool installed)
    {
        if (!_maintenance.CanManage || WaitingForMaintenanceClose || HasActiveBenchmark) { return; }
        if (installed) { OpenExpertTool(1); return; }
        OptimizationTab.IsSelected = true; _maintenancePage?.ShowApplications(installed);
    }
    private async void OnExportSystemRecording(object sender, RoutedEventArgs args)
    {
        if (!_viewModel.CanExportSystemRecording) { return; }
        var dialog = new Microsoft.Win32.SaveFileDialog { Title = UiText.Translate("Xuất phiên số liệu hệ thống"),
            ClientGuid = new Guid("2a370f4b-ceca-4fc3-b17e-b3cfa72d4150"), InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Filter = "Nexalyt system recording (*.nxlrec)|*.nxlrec", DefaultExt = ".nxlrec", FileName = "Nexalyt-system-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture), OverwritePrompt = true };
        if (dialog.ShowDialog(this) == true) { await _viewModel.ExportSystemRecordingAsync(dialog.FileName); }
    }
    private async void OnImportSystemRecording(object sender, RoutedEventArgs args)
    {
        if (!_viewModel.CanImportSystemRecording) { return; }
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = UiText.Translate("Mở số liệu hệ thống"), Filter = "Nexalyt system recording (*.nxlrec)|*.nxlrec",
            ClientGuid = new Guid("2a370f4b-ceca-4fc3-b17e-b3cfa72d4150"), InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) };
        if (dialog.ShowDialog(this) == true) { await _viewModel.ImportSystemRecordingAsync(dialog.FileName); ShowHistory(); }
    }
    private void OnOverviewDiagnose(object sender, RoutedEventArgs args) => OpenSystemDiagnostics();
    private void OnGuideMaintenance(object sender, RoutedEventArgs args) => OpenMaintenanceSection(0);
    private void OnGuideSupport(object sender, RoutedEventArgs args) => OpenSupport();
    private void OnOverviewHardware(object sender, RoutedEventArgs args) => OpenHardwareMonitor();
}
