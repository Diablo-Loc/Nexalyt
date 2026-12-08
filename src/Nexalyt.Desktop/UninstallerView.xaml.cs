using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace Nexalyt.Desktop;

public partial class UninstallerView : UserControl
{
    private readonly MaintenanceViewModel _model;
    private readonly Func<CleanerPlan, bool> _confirm;
    private bool _loadedApps;
    private bool _cancelBegin;
    private UninstallLaunch.Plan? _launchPlan;
    private readonly MaintenanceTextPages _launchPages = new();
    private bool InteractionAdmission => Window.GetWindow(this) is not MainWindow { WaitingForMaintenanceClose: true } && Window.GetWindow(this) is not MainWindow { HasActiveBenchmark: true };
    private bool LaunchAdmission => _model.CanUninstallOpen && InteractionAdmission;
    private async Task ShowLaunchReviewAsync()
    {
        if (!LaunchAdmission) { return; }
        var plan = await _model.PreviewUninstallLaunchAsync();
        if (plan is null || !LaunchAdmission || _model.UninstallSelected is not { } app || !UninstallAnalysis.SameEntry(app, plan.Registration.App)) { return; }
        _launchPlan = plan;
        _launchPages.SetText(plan.Registration.App.Store is { } package
            ? plan.Registration.App.Name + "\n" + package.FullName + "\n\nGỡ gói Microsoft Store cho người dùng hiện tại qua Windows. Dữ liệu và thiết lập của ứng dụng có thể bị xóa; Nexalyt không thể hoàn tác việc gỡ. Không gỡ cho tài khoản khác, không xóa tay WindowsApps, không ép khởi động lại. Sau khi xác nhận, chờ Windows hoàn tất rồi kiểm tra sau gỡ.\n\nSHA256: " + plan.BinaryHash
            : plan.Registration.App.Name + "\n" + plan.Registration.App.Publisher + "\n\n" + UiText.Translate("Trình gỡ đã đăng ký:") + "\n" + plan.File + "\n" + plan.Arguments + "\n\n" + UiText.Translate("Trình gỡ của nhà cung cấp có thể mở cửa sổ riêng và hỏi UAC. Có thể xóa dữ liệu ứng dụng; Nexalyt không thể hoàn tác việc gỡ. Không chạy im lặng, không ép khởi động lại. Hoàn tất trình gỡ rồi kiểm tra sau gỡ tại đây.") + "\n\nSHA256: " + plan.BinaryHash);
        LaunchReview.Visibility = Visibility.Visible; UpdateLaunchReview(); LaunchBack.Focus();
    }
    private void LaunchReviewSized(object sender, SizeChangedEventArgs args) => UpdateLaunchReview();
    private void UpdateLaunchReview()
    {
        if (LaunchBody is null || LaunchReview.Visibility != Visibility.Visible) { return; }
        _launchPages.Resize(LaunchBody.ActualWidth, LaunchBody.ActualHeight, System.Windows.Media.VisualTreeHelper.GetDpi(this).PixelsPerDip);
        LaunchBody.Text = _launchPages.Page; LaunchPrevious.IsEnabled = _launchPages.HasPrevious; LaunchNext.IsEnabled = _launchPages.HasNext;
    }
    private void LaunchPage(object sender, RoutedEventArgs args) { _launchPages.Move(ReferenceEquals(sender, LaunchPrevious) ? -1 : 1); UpdateLaunchReview(); }
    private void CancelLaunch(object sender, RoutedEventArgs args) { _launchPlan = null; LaunchReview.Visibility = Visibility.Collapsed; }
    private async void ConfirmLaunch(object sender, RoutedEventArgs args)
    {
        var plan = _launchPlan; CancelLaunch(sender, args);
        if (plan is not null && LaunchAdmission) { await _model.ExecuteUninstallLaunchAsync(plan); }
    }
    private void PageLayoutChanged(object sender, SizeChangedEventArgs args)
    {
        if (AppDetailColumn is null || sender is not Grid grid) { return; }
        AppDetailColumn.Width = new GridLength(grid.ActualWidth < 950 ? 275 : 320);
        if (UninstallerViewTable1.Columns.Count > 3) { UninstallerViewTable1.Columns[3].Visibility = grid.ActualWidth < 1050 ? Visibility.Collapsed : Visibility.Visible; UninstallerViewTable1.Columns[2].Visibility = grid.ActualWidth < 820 ? Visibility.Collapsed : Visibility.Visible; UninstallerViewTable1.Columns[1].Visibility = grid.ActualWidth < 650 ? Visibility.Collapsed : Visibility.Visible; }
    }
    private void ShowApps(object sender, RoutedEventArgs args) { ApplicationsPane.Visibility = Visibility.Visible; ResiduePane.Visibility = Visibility.Collapsed; ApplicationsChoice.IsChecked = true; }
    private void ShowResidue(object sender, RoutedEventArgs args) { ApplicationsPane.Visibility = Visibility.Collapsed; ResiduePane.Visibility = Visibility.Visible; ResidueChoice.IsChecked = true; }
    private void ShowRecovery(object sender, RoutedEventArgs args) => RecoveryPopup.IsOpen = !RecoveryPopup.IsOpen;
    private void ShowDetails(object sender, RoutedEventArgs args) => UninstallDetailPopup.IsOpen = !UninstallDetailPopup.IsOpen;
    private RegistryResidue[] _observedResidues = [];
    private void ObserveResidueSelection()
    {
        foreach (var row in _observedResidues) { row.PropertyChanged -= ResidueSelectionChanged; }
        _observedResidues = _model.UninstallRegistry.ToArray();
        foreach (var row in _observedResidues) { row.PropertyChanged += ResidueSelectionChanged; }
    }
    private void ResidueSelectionChanged(object? sender, PropertyChangedEventArgs args) =>
        System.Windows.Data.BindingOperations.GetBindingExpressionBase(RegistryPreviewButton, IsEnabledProperty)?.UpdateTarget();
    private void ModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(MaintenanceViewModel.CanManage) && IsLoaded && _model.CanManage && !_loadedApps)
        {
            _loadedApps = true;
            _ = _model.ReadUninstallAppsAsync();
        }
        if (args.PropertyName == nameof(MaintenanceViewModel.UninstallRegistry)) { ObserveResidueSelection(); }
        if (args.PropertyName is nameof(MaintenanceViewModel.UninstallApps) or nameof(MaintenanceViewModel.UninstallStatus)) { UpdateEmptyState(); }
    }
    private void UpdateEmptyState()
    {
        ObserveResidueSelection();
        AppEmptyText.Visibility = _model.UninstallApps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        AppEmptyText.Text = !_loadedApps ? "Tải danh sách để xem ứng dụng." : string.IsNullOrWhiteSpace(_model.UninstallSearch) ? "Chưa có mục để hiển thị. Xem trạng thái bên dưới hoặc bấm Làm mới." : "Không có ứng dụng khớp tìm kiếm.";
    }
    private async void BeginUninstall(object sender, RoutedEventArgs args)
    {
        if (!InteractionAdmission || !_model.CanUninstallPrepare || _model.UninstallSelected is not { } app) { return; }
        _cancelBegin = false;
        await _model.PrepareUninstallAsync();
        if (!_cancelBegin && ReferenceEquals(app, _model.UninstallSelected) && LaunchAdmission) { await ShowLaunchReviewAsync(); }
    }
    internal UninstallerView(MaintenanceViewModel model, Func<CleanerPlan, bool> confirm)
    {
        InitializeComponent(); _model = model; _confirm = confirm; DataContext = model;
        Loaded += async (_, _) =>
        {
            _model.PropertyChanged -= ModelChanged; _model.PropertyChanged += ModelChanged;
            if (!_loadedApps && _model.CanManage) { _loadedApps = true; await _model.ReadUninstallAppsAsync(); }
            UpdateEmptyState();
        };
        Unloaded += (_, _) =>
        {
            _model.PropertyChanged -= ModelChanged;
            foreach (var row in _observedResidues) { row.PropertyChanged -= ResidueSelectionChanged; }
            _observedResidues = [];
        };
    }
    private async void ReadApps(object sender, RoutedEventArgs e) { _loadedApps = true; await _model.ReadUninstallAppsAsync(); UpdateEmptyState(); }
    private async void Prepare(object sender, RoutedEventArgs e) => await _model.PrepareUninstallAsync();
    private async void OpenWindows(object sender, RoutedEventArgs e) { UninstallDetailPopup.IsOpen = false; await ShowLaunchReviewAsync(); }
    private async void Review(object sender, RoutedEventArgs e) { ShowResidue(sender, e); await _model.ReviewUninstallAsync(); }
    private void Cancel(object sender, RoutedEventArgs e) { _cancelBegin = true; _model.CancelUninstall(); }
    private async void Preview(object sender, RoutedEventArgs e) => await PreviewCleanupAsync();
    internal async Task PreviewCleanupAsync(Func<Task<CleanerPlan?>>? preview = null, Func<CleanerPlan, Task>? apply = null)
    {
        if (!InteractionAdmission || !_model.CanUninstallDelete) { return; }
        var plan = await (preview?.Invoke() ?? _model.PreviewUninstallAsync());
        if (plan is { Targets.Count: > 0 } && InteractionAdmission && _model.CanUninstallDelete && _confirm(plan) && InteractionAdmission && _model.CanUninstallDelete)
        { await (apply?.Invoke(plan) ?? _model.ExecuteUninstallCleanupAsync(plan)); }
    }
    private void ClearDataFolders(object sender, RoutedEventArgs e) => _model.ClearUninstallDataRoots();
    private void AddDataFolder(object sender, RoutedEventArgs args)
    {
        if (!_model.CanUninstallPrepare) { return; }
        var picker = new Microsoft.Win32.OpenFolderDialog { Title = "Chọn thư mục dữ liệu riêng của ứng dụng trong AppData/ProgramData" };
        if (picker.ShowDialog(Window.GetWindow(this)) == true && ProductMessage.Show(Window.GetWindow(this), picker.FolderName + "\n\nBạn xác nhận thư mục này thuộc ứng dụng đã chọn? Có thể gồm thiết lập và dữ liệu cá nhân. Nexalyt ghi nhận trước gỡ, rồi cho chọn từng tệp để xem trước và sao lưu trước khi xóa.", "Phạm vi dữ liệu ứng dụng", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
        { _model.AddUninstallDataRoot(picker.FolderName); }
    }
    private async void RestoreFile(object sender, RoutedEventArgs e)
    {
        if (!InteractionAdmission) { return; }
        RecoveryPopup.IsOpen = false;
        var receipt = _model.UninstallFileBackup; if (receipt is null) { return; }
        if (ProductMessage.Show(Window.GetWindow(this), receipt.Label + "\n\nKhôi phục từ bản sao được bảo vệ theo tài khoản. Chỉ tạo mới ở đúng thư mục gốc còn khớp; không ghi đè tệp hiện có. Không khôi phục ứng dụng đã gỡ.", "Xem trước khôi phục tệp", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes && InteractionAdmission) { await _model.RestoreUninstallFileAsync(receipt); }
    }
    private async void PreviewRegistry(object sender, RoutedEventArgs e)
    {
        if (!InteractionAdmission) { return; }
        var row = _model.SelectedUninstallRegistry(); if (row is null) { return; }
        var message = row.Key + "\nGiá trị: " + (row.Registration.ValueName.Length == 0 ? "(Default)" : row.Registration.ValueName) + "\nĐường dẫn liên quan: " + row.Registration.Executable + "\n\n" + row.Reason + "\n\nĐóng ứng dụng và chờ trình gỡ kết thúc trước khi tiếp tục. Chỉ xóa đúng giá trị đã chọn, không xóa khóa hoặc giá trị khác. HKLM cần bạn xác nhận UAC riêng. Lưu bản khôi phục bảo vệ theo tài khoản trước khi đổi. Khôi phục chỉ khi trạng thái còn khớp; không bảo đảm Undo trình gỡ ứng dụng.";
        if (ProductMessage.Show(Window.GetWindow(this), message, "Xem trước dọn đăng ký ứng dụng", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes && InteractionAdmission) { await _model.ChangeUninstallRegistryAsync(row, null); }
    }
    private async void RestoreRegistry(object sender, RoutedEventArgs e)
    {
        if (!InteractionAdmission) { return; }
        RecoveryPopup.IsOpen = false;
        var receipt = _model.UninstallRegistryRestore; if (receipt is null) { return; }
        if (ProductMessage.Show(Window.GetWindow(this), receipt.Name + " · " + receipt.View + "\n\nKhôi phục đúng giá trị Registry đã lưu: " + receipt.Value + "\nChỉ thực hiện khi khóa còn nguyên và giá trị đã dọn chưa được tạo lại. Không ghi đè dữ liệu mới.", "Khôi phục đăng ký đã dọn", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes && InteractionAdmission) { await _model.ChangeUninstallRegistryAsync(null, receipt); }
    }
}
