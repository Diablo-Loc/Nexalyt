using System.Windows;
using System.Windows.Controls;

namespace Nexalyt.Desktop;

public partial class MaintenanceView : UserControl
{
    private readonly MaintenanceViewModel _model;
    internal void ShowSection(int index)
    { if (index == 0) { ShowAutoMaintenance(); } else if (index == 3) { ShowManualWindows(this, new RoutedEventArgs()); } else { Sections.SelectedIndex = index == 2 ? 1 : 0; } }
    internal void ShowAutoMaintenance()
    { LegacyRefreshPanel.Visibility = Visibility.Collapsed; RefreshHost.Visibility = Visibility.Visible; Sections.SelectedIndex = 2; }
    internal void ShowApplications(bool installed)
    { Sections.SelectedIndex = 1; AppsMode.SelectedIndex = installed ? 1 : 0; QueueFrame(); }
    internal MaintenanceView(MaintenanceViewModel model)
    {
        InitializeComponent(); _model = model; DataContext = model;
        RefreshHost.Content = new WindowsRefreshView(RefreshBlockReason, _model.RunWindowsRefreshAsync, loadHistory: true,
            verificationRunner: _model.VerifyWindowsRefreshAsync, recoveryOpen: _model.OpenWindowsRecoveryAsync,
            contextDetails: () => _model.RefreshContextReport, sourceRunner: _model.RepairWindowsFromSourceAsync,
            followup: () => { if (RefreshBlockReason() is not null) { return; } if (_model.RefreshSuggestsCleanup) { Sections.SelectedIndex = 0; } else if (Window.GetWindow(this) is MainWindow main) { main.OpenSystemDiagnostics(); } },
            toolsOpen: () => ShowManualWindows(this, new RoutedEventArgs()), plannedRunner: _model.RunWindowsRefreshPlanAsync);
        Loaded += LoadAutoScope; Loaded += (_, _) => QueueAppsRead(); ConfigureFrame();
    }
    private bool _appsReadQueued;
    private bool _appsReadWaiting;
    private Task? _appsEntryRead;
    private void AppsVisibilityChanged(object sender, DependencyPropertyChangedEventArgs args)
    { if (args.NewValue is true) { QueueAppsRead(); } else { _appsReadWaiting = false; RetireAppIcons(); } }
    private void QueueAppsRead()
    {
        if (!_frameReady || !IsLoaded || !AppsWorkspace.IsVisible || Sections.SelectedIndex != 1 || _appsReadQueued) { return; }
        _appsReadQueued = true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(async () =>
        {
            _appsReadQueued = false;
            await ReadAppsForEntryAsync(IsLoaded && AppsWorkspace.IsVisible && Sections.SelectedIndex == 1, _model.ReadAppsAsync);
        }));
    }
    // Coalesce the Loaded/visibility/mode notifications for one visible entry; no timer or retry loop.
    // An explicit supplied reader tests this boundary without opening real inventory or a Window.
    internal Task ReadAppsForEntryAsync(bool visible, Func<Task> read)
    {
        if (!visible || Window.GetWindow(this) is MainWindow { WaitingForMaintenanceClose: true }) { _appsReadWaiting = false; return Task.CompletedTask; }
        if (_appsEntryRead is { IsCompleted: false }) { return _appsEntryRead; }
        if (!_model.CanManage) { _appsReadWaiting = true; return Task.CompletedTask; }
        _appsReadWaiting = false;
        _appsEntryRead = read(); return _appsEntryRead;
    }
    private string? RefreshBlockReason() => !_model.CanManage ? "Một tác vụ bảo trì khác đang chạy." :
        Window.GetWindow(this) is MainWindow { WaitingForMaintenanceClose: true } ? "Nexalyt đang chờ đóng an toàn." :
        Window.GetWindow(this) is MainWindow { HasActiveBenchmark: true } ? "Kết thúc phiên benchmark trước khi làm mới Windows." : null;
    private void OpenSavedMaintenance(object sender, RoutedEventArgs args)
    { ManualWindowsOverlay.Visibility = Visibility.Collapsed; WorkSurface.IsEnabled = true; RefreshHost.Visibility = Visibility.Collapsed; LegacyRefreshPanel.Visibility = Visibility.Visible; Sections.SelectedIndex = 2; }
    private IInputElement? _manualWindowsOpener;
    private void ShowManualWindows(object sender, RoutedEventArgs args)
    {
        if (RefreshBlockReason() is not null) { return; }
        ShowAutoMaintenance(); _manualWindowsOpener = System.Windows.Input.Keyboard.FocusedElement;
        WorkSurface.IsEnabled = false; ManualWindowsOverlay.Visibility = Visibility.Visible;
        ManualWindowsOverlay.MoveFocus(new System.Windows.Input.TraversalRequest(System.Windows.Input.FocusNavigationDirection.First));
    }
    private void CloseManualWindows(object sender, RoutedEventArgs args)
    { ManualWindowsOverlay.Visibility = Visibility.Collapsed; WorkSurface.IsEnabled = true; RestoreOpener(_manualWindowsOpener); _manualWindowsOpener = null; }
    private void ReturnToRefresh(object sender, RoutedEventArgs args) => ShowAutoMaintenance();
    private async void ScanCleanup(object sender, RoutedEventArgs args) => await _model.ScanCleanupAsync();
    private async void ContinueCleanup(object sender, RoutedEventArgs args)
    {
        const string scope = "Quét tiếp thay danh sách ứng viên phần hiện tại. Tệp chưa dọn vẫn được giữ lại. Muốn quay lại phần trước, bấm Quét để bắt đầu lượt mới. Không tự chọn hay xóa tệp.";
        if (_model.NeedsContinueReview && !await ReadInFrame("Quét tiếp", scope, "Quét tiếp", displayText: () => CleanupText.T(scope))) { return; }
        await _model.ScanCleanupAsync(true);
    }
    private void CleanupGroupFocused(object sender, RoutedEventArgs args)
    { if (sender is FrameworkElement { DataContext: CleanupGroup row }) { _model.CleanupSelected = row; } }
    private async void CleanupAction(object sender, RoutedEventArgs args)
    {
        if (!_model.CanCleanupAction) { return; }
        var owner = Window.GetWindow(this);
        if (_model.CleanupGroups.Any(row => row.Selected && row.NeedsAnalysis))
        {
            const string analysis = "Phân tích các nhóm hệ thống đã chọn?\n\nCó thể cần UAC và nhiều phút. Bước này chưa yêu cầu dọn. Không đóng cưỡng bức công cụ Windows đang chạy.";
            if (await ReadInFrame("Phân tích trước khi dọn", analysis, "Phân tích", displayText: () => CleanupText.T(analysis))) { await _model.AnalyzeCleanupAsync(); }
            return;
        }
        var preview = await _model.PreviewCleanupAsync(); if (preview is null || !IsLoaded || !owner.IsVisible || !_model.CanScan || owner is MainWindow { WaitingForMaintenanceClose: true }) { return; }
        if (!preview.Files.Any(plan => plan.Targets.Count > 0) && preview.Recycle is null && preview.SystemTasks.Count == 0)
        {
            _model.CleanupNoTargets();
            await ReadInFrame("Tệp được giữ lại", CleanupText.Preview(preview, false), displayText: () => CleanupText.Preview(preview, true)); return;
        }
        if (preview.Files.Any(plan => plan.Targets.Count > 0)) { preview = await ReviewCleanupFiles(preview); if (preview is null) { return; } }
        var reviewed = preview;
        string Warnings(bool display) => string.Join("\n\n", _model.CleanupGroups.Where(r => r.Selected).Select(r => display ? CleanupText.T(r.Label) + "\n" + CleanupText.T(r.Description) + "\n" + CleanupText.T(r.Warning) : r.Label + "\n" + r.Description + "\n" + r.Warning));
        if (await ReadInFrame("Xem trước lượt dọn", Warnings(false) + "\n\n" + CleanupText.Preview(reviewed, false), "Xác nhận dọn", reviewed.Files.Any(p => p.Targets.Count > 0) || reviewed.Recycle is not null || reviewed.SystemTasks.Count > 0,
            displayText: () => Warnings(true) + "\n\n" + CleanupText.Preview(reviewed, true)))
        { await _model.ExecuteCleanupAsync(reviewed, new System.Windows.Interop.WindowInteropHelper(owner).Handle); }
    }

    private async void RunSuggestedRepair(object sender, RoutedEventArgs args)
    { if (_model.CanSuggestedRepair && _model.SuggestedRepair is { } choice) { _model.SelectedRepair = choice; await ConfirmRepairAsync(choice); } }
    private async void RunCheck(object sender, RoutedEventArgs args)
    { if (!_model.SelectedRepair.Changes) { await ConfirmRepairAsync(_model.SelectedRepair); } }
    private async void LoadAutoScope(object sender, RoutedEventArgs args) { if (Window.GetWindow(this) is not null) { await _model.LoadAutoScopeAsync(); } }
    private async void SaveAutoScope(object sender, RoutedEventArgs args)
    {
        if (!_model.CanManage || !await ReadInFrame("Xem cấu hình trước khi lưu", _model.BuildAutoDraftSummary(false), "Lưu cấu hình", displayText: () => _model.BuildAutoDraftSummary(true))) { return; }
        await _model.SaveAutoScopeAsync();
        if (_model.CanAutoStart) { CloseConfiguration(sender, args); }
        else { await ReadInFrame("Chưa lưu được cấu hình", _model.AutoStatus, displayText: () => UiText.Translate(_model.AutoStatus)); }
    }
    private async void StartAuto(object sender, RoutedEventArgs args)
    {
        if (!_model.CanManage) { return; }
        if (!await ReadInFrame("Bảo trì đề xuất · phạm vi lượt này", AutoMaintenance.RecommendedPreview, "Bắt đầu bảo trì", displayText: () => UiText.Translate(AutoMaintenance.RecommendedPreview))) { return; }
        await _model.StartRecommendedAsync(true);
    }
    private async void StartConfiguredAuto(object sender, RoutedEventArgs args)
    {
        var approval = await _model.PreviewAutoAsync(); if (approval is null) { return; }
        const string warning = "Chỉ chạy phạm vi đã lưu. Dịch vụ và sửa Windows có xác nhận riêng. Dừng giữa các bước, không tự khởi động lại. Khôi phục từng thay đổi được hỗ trợ.";
        string Scope(bool display) => _model.BuildAutoDraftSummary(display) + "\n\n" + (display ? UiText.Translate(warning) : warning) + "\n\n" +
            (display ? UiText.Translate("Phạm vi kiểm tra gốc (giữ nguyên)") : "Phạm vi kiểm tra gốc (giữ nguyên)") + "\n" + approval.Notes;
        if (approval.NeedsConfirmation && !await ReadInFrame("Xem trước lượt tối ưu", Scope(false), "Chạy đã lưu", displayText: () => Scope(true))) { _model.AutoPreviewCancelled(); return; }
        ConfigOverlay.Visibility = Visibility.Collapsed; WorkSurface.IsEnabled = true;
        await _model.StartAutoAsync(approval with { Confirmed = approval.NeedsConfirmation });
    }
    private async void ReadAutoPower(object sender, RoutedEventArgs args) => await _model.ReadPowerAsync();
    private void OpenDeepStorage(object sender, RoutedEventArgs args) { if (Window.GetWindow(this) is MainWindow main) { main.OpenExpertTool(0); } }
    private void OpenPerformance(object sender, RoutedEventArgs args) { if (Window.GetWindow(this) is MainWindow main) { main.OpenExpertTool(3); } }
    private void RecoveryDestinationChanged(object sender, SelectionChangedEventArgs args)
    {
        if (!_frameReady || RefreshRecovery.SelectedIndex <= 0) { return; }
        var destination = RefreshRecovery.SelectedIndex; RefreshRecovery.SelectedIndex = 0;
        if (Window.GetWindow(this) is not MainWindow main) { return; }
        if (destination == 1) { main.OpenTuningRecovery(); } else { main.OpenExpertTool(2); }
    }
    private void OpenAdvancedApps(object sender, RoutedEventArgs args)
    {
        if (!_model.CanOpenSelectedApp || Window.GetWindow(this) is not MainWindow main) { return; }
        _model.RequestUninstallSelection(_model.SelectedInstalledApplication);
        main.OpenExpertTool(1);
    }
    private void OpenAdvancedStartup(object sender, RoutedEventArgs args) { if (Window.GetWindow(this) is MainWindow main) { main.OpenExpertTool(2, true); } }
    private void CancelScan(object sender, RoutedEventArgs args) => _model.CancelScan();
    private void ShowHistory(object sender, RoutedEventArgs args) { if (Window.GetWindow(this) is MainWindow main) { main.OpenMaintenanceHistory(); } }
    private async void ReadApps(object sender, RoutedEventArgs args) =>
        await ReadAppsForEntryAsync(IsLoaded && AppsWorkspace.IsVisible, _model.ReadAppsAsync);
    private async void ChangeStartup(object sender, RoutedEventArgs args) => await ConfirmStartupAsync(false);
    private async void RestoreStartup(object sender, RoutedEventArgs args) => await ConfirmStartupAsync(true);
    private async Task ConfirmStartupAsync(bool restore)
    {
        if (!StartupAdmission(restore) || _model.SelectedStartup is not { } row) { return; }
        var text = $"{(restore ? "Khôi phục trạng thái trước" : row.Action)}\n\n{row.Name}\n{row.Publisher}\n{row.Source}\n\nChỉ đổi trạng thái khởi động, áp dụng lần đăng nhập sau. Không tắt ứng dụng đang chạy hoặc xóa lệnh. Không tiếp tục nếu đây là ứng dụng bảo mật hoặc thành phần máy cần. Nhật ký giữ trạng thái gốc để khôi phục khi còn khớp.";
        if (await ReadInFrame("Xác nhận Startup", text, "Xác nhận thay đổi") && StartupAdmission(restore))
        { await _model.ChangeStartupAsync(restore, row); }
    }
    private bool StartupAdmission(bool restore) => _model.CanChangeStartup && (!restore || _model.CanRestoreStartup) &&
        Window.GetWindow(this) is not MainWindow { WaitingForMaintenanceClose: true } && Window.GetWindow(this) is not MainWindow { HasActiveBenchmark: true };
    private void OpenAppsTools(object sender, RoutedEventArgs args)
    {
        if (!_model.CanManage) { return; }
        foreach (var item in AppsMoreButton.ContextMenu.Items.OfType<MenuItem>())
        { item.Header = UiText.Translate(item.Tag is "1" ? "Khởi động nâng cao…" : "Danh sách gỡ ứng dụng…"); }
        AppsMoreButton.ContextMenu.PlacementTarget = AppsMoreButton; AppsMoreButton.ContextMenu.IsOpen = true;
    }
    private void AppsToolChosen(object sender, RoutedEventArgs args)
    {
        if (!_model.CanManage || sender is not MenuItem { Tag: string tag } || !int.TryParse(tag, out var choice)) { return; }
        if (choice == 1) { OpenAdvancedStartup(sender, args); }
        else if (choice == 2 && Window.GetWindow(this) is MainWindow main) { _model.RequestUninstallSelection(null); main.OpenExpertTool(1); }
    }
    private async void RunRepair(object sender, RoutedEventArgs args) => await ConfirmRepairAsync(_model.SelectedRepair);
    private async Task ConfirmRepairAsync(RepairChoice choice)
    {
        if (RefreshBlockReason() is not null) { return; }
        if (await ReadInFrame(choice.Changes ? "Xác nhận sửa Windows" : "Xác nhận kiểm tra Windows", choice.Name + "\n\n" + choice.Description +
            "\n\nChỉ chạy đúng tác vụ đã chọn. Công cụ cần quyền quản trị dùng helper UAC riêng; Nexalyt giữ quyền thường. Chờ công cụ kết thúc, không cưỡng bức dừng hoặc tự khởi động lại.\n\nTiếp tục?",
            choice.Changes ? "Xác nhận sửa" : "Chạy kiểm tra"))
        { if (RefreshBlockReason() is not null || !_model.RepairChoices.Contains(choice)) { return; } RepairToolsOverlay.Visibility = Visibility.Collapsed; WorkSurface.IsEnabled = ManualWindowsOverlay.Visibility != Visibility.Visible; await _model.RepairAsync(choice); }
    }
}
