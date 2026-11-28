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
    private void PageLayoutChanged(object sender, SizeChangedEventArgs args)
    {
        if (AppDetailColumn is null || sender is not Grid grid) { return; }
        AppDetailColumn.Width = new GridLength(grid.ActualWidth < 950 ? 275 : 320);
        if (UninstallerViewTable1.Columns.Count > 3) { UninstallerViewTable1.Columns[3].Visibility = grid.ActualWidth < 1050 ? Visibility.Collapsed : Visibility.Visible; }
    }
    private void ShowApps(object sender, RoutedEventArgs args) { ApplicationsPane.Visibility = Visibility.Visible; ResiduePane.Visibility = Visibility.Collapsed; ApplicationsChoice.IsChecked = true; }
    private void ShowResidue(object sender, RoutedEventArgs args) { ApplicationsPane.Visibility = Visibility.Collapsed; ResiduePane.Visibility = Visibility.Visible; ResidueChoice.IsChecked = true; }
    private void ShowRecovery(object sender, RoutedEventArgs args) => RecoveryPopup.IsOpen = !RecoveryPopup.IsOpen;
    private void ShowDetails(object sender, RoutedEventArgs args) => UninstallDetailPopup.IsOpen = !UninstallDetailPopup.IsOpen;
    private void ModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(MaintenanceViewModel.UninstallApps) or nameof(MaintenanceViewModel.UninstallStatus)) { UpdateEmptyState(); }
    }
    private void UpdateEmptyState()
    {
        AppEmptyText.Visibility = _model.UninstallApps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        AppEmptyText.Text = !_loadedApps ? "Tải danh sách để xem ứng dụng." : string.IsNullOrWhiteSpace(_model.UninstallSearch) ? "Chưa có mục để hiển thị. Xem trạng thái bên dưới hoặc bấm Làm mới." : "Không có ứng dụng khớp tìm kiếm.";
    }
    private async void BeginUninstall(object sender, RoutedEventArgs args)
    {
        if (!_model.CanUninstallPrepare || _model.UninstallSelected is not { } app) { return; }
        _cancelBegin = false;
        await _model.PrepareUninstallAsync();
        if (!_cancelBegin && ReferenceEquals(app, _model.UninstallSelected) && _model.CanUninstallOpen) { await _model.OpenUninstallSettingsAsync(); }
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
        Unloaded += (_, _) => _model.PropertyChanged -= ModelChanged;
    }
    private async void ReadApps(object sender, RoutedEventArgs e) { _loadedApps = true; await _model.ReadUninstallAppsAsync(); UpdateEmptyState(); }
    private async void Prepare(object sender, RoutedEventArgs e) => await _model.PrepareUninstallAsync();
    private async void OpenWindows(object sender, RoutedEventArgs e) => await _model.OpenUninstallSettingsAsync();
    private async void Review(object sender, RoutedEventArgs e) { ShowResidue(sender, e); await _model.ReviewUninstallAsync(); }
    private void Cancel(object sender, RoutedEventArgs e) { _cancelBegin = true; _model.CancelUninstall(); }
    private async void Preview(object sender, RoutedEventArgs e)
    {
        var plan = await _model.PreviewUninstallAsync();
        if (plan is { Targets.Count: > 0 } && _confirm(plan)) { await _model.ExecuteUninstallCleanupAsync(plan); }
    }
    private async void RestoreFile(object sender, RoutedEventArgs e)
    {
        RecoveryPopup.IsOpen = false;
        var receipt = _model.UninstallFileBackup; if (receipt is null) { return; }
        if (ProductMessage.Show(Window.GetWindow(this), receipt.Label + "\n\nKhôi phục từ bản sao được bảo vệ theo tài khoản. Chỉ tạo mới ở đúng thư mục gốc còn khớp; không ghi đè tệp hiện có. Không khôi phục ứng dụng đã gỡ.", "Xem trước khôi phục tệp", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes) { await _model.RestoreUninstallFileAsync(receipt); }
    }
    private async void PreviewRegistry(object sender, RoutedEventArgs e)
    {
        var row = _model.SelectedUninstallRegistry(); if (row is null) { return; }
        var message = row.Key + "\nGiá trị: " + (row.Registration.ValueName.Length == 0 ? "(Default)" : row.Registration.ValueName) + "\nĐường dẫn liên quan: " + row.Registration.Executable + "\n\n" + row.Reason + "\n\nĐóng ứng dụng và chờ trình gỡ kết thúc trước khi tiếp tục. Chỉ xóa đúng giá trị đã chọn, không xóa khóa hoặc giá trị khác. HKLM cần bạn xác nhận UAC riêng. Lưu bản khôi phục bảo vệ theo tài khoản trước khi đổi. Khôi phục chỉ khi trạng thái còn khớp; không bảo đảm Undo trình gỡ ứng dụng.";
        if (ProductMessage.Show(Window.GetWindow(this), message, "Xem trước dọn đăng ký ứng dụng", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes) { await _model.ChangeUninstallRegistryAsync(row, null); }
    }
    private async void RestoreRegistry(object sender, RoutedEventArgs e)
    {
        RecoveryPopup.IsOpen = false;
        var receipt = _model.UninstallRegistryRestore; if (receipt is null) { return; }
        if (ProductMessage.Show(Window.GetWindow(this), receipt.Name + " · " + receipt.View + "\n\nKhôi phục đúng giá trị Registry đã lưu: " + receipt.Value + "\nChỉ thực hiện khi khóa còn nguyên và giá trị đã dọn chưa được tạo lại. Không ghi đè dữ liệu mới.", "Khôi phục đăng ký đã dọn", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes) { await _model.ChangeUninstallRegistryAsync(null, receipt); }
    }
}
