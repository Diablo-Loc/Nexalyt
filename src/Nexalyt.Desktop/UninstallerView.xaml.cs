using System.Windows;
using System.Windows.Controls;

namespace Nexalyt.Desktop;

public partial class UninstallerView : UserControl
{
    private readonly MaintenanceViewModel _model;
    private readonly Func<CleanerPlan, bool> _confirm;
    private void PageLayoutChanged(object sender, SizeChangedEventArgs args) { if (sender is Grid grid) { DeepStorageView.ArrangeWorkspace(grid); } }
    internal UninstallerView(MaintenanceViewModel model, Func<CleanerPlan, bool> confirm)
    {
        InitializeComponent(); _model = model; _confirm = confirm; DataContext = model;
    }
    private async void ReadApps(object sender, RoutedEventArgs e) => await _model.ReadUninstallAppsAsync();
    private async void Prepare(object sender, RoutedEventArgs e) => await _model.PrepareUninstallAsync();
    private async void OpenWindows(object sender, RoutedEventArgs e) => await _model.OpenUninstallSettingsAsync();
    private async void Review(object sender, RoutedEventArgs e) => await _model.ReviewUninstallAsync();
    private void Cancel(object sender, RoutedEventArgs e) => _model.CancelUninstall();
    private async void Preview(object sender, RoutedEventArgs e)
    {
        var plan = await _model.PreviewUninstallAsync();
        if (plan is { Targets.Count: > 0 } && _confirm(plan)) { await _model.ExecuteUninstallCleanupAsync(plan); }
    }
    private async void RestoreFile(object sender, RoutedEventArgs e)
    {
        var receipt = _model.UninstallFileBackup; if (receipt is null) { return; }
        if (MessageBox.Show(Window.GetWindow(this), receipt.Label + "\n\nKhôi phục từ bản sao được bảo vệ theo tài khoản. Chỉ tạo mới ở đúng thư mục gốc còn khớp; không ghi đè tệp hiện có. Không khôi phục ứng dụng đã gỡ.", "Xem trước khôi phục tệp", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes) { await _model.RestoreUninstallFileAsync(receipt); }
    }
    private async void PreviewRegistry(object sender, RoutedEventArgs e)
    {
        var row = _model.SelectedUninstallRegistry(); if (row is null) { return; }
        var message = row.Key + "\nGiá trị: " + (row.Registration.ValueName.Length == 0 ? "(Default)" : row.Registration.ValueName) + "\nĐường dẫn liên quan: " + row.Registration.Executable + "\n\n" + row.Reason + "\n\nĐóng ứng dụng và chờ trình gỡ kết thúc trước khi tiếp tục. Chỉ xóa đúng giá trị đã chọn, không xóa khóa hoặc giá trị khác. HKLM cần bạn xác nhận UAC riêng. Lưu bản khôi phục bảo vệ theo tài khoản trước khi đổi. Khôi phục chỉ khi trạng thái còn khớp; không bảo đảm Undo trình gỡ ứng dụng.";
        if (MessageBox.Show(Window.GetWindow(this), message, "Xem trước dọn đăng ký ứng dụng", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes) { await _model.ChangeUninstallRegistryAsync(row, null); }
    }
    private async void RestoreRegistry(object sender, RoutedEventArgs e)
    {
        var receipt = _model.UninstallRegistryRestore; if (receipt is null) { return; }
        if (MessageBox.Show(Window.GetWindow(this), receipt.Name + " · " + receipt.View + "\n\nKhôi phục đúng giá trị Registry đã lưu: " + receipt.Value + "\nChỉ thực hiện khi khóa còn nguyên và giá trị đã dọn chưa được tạo lại. Không ghi đè dữ liệu mới.", "Khôi phục đăng ký đã dọn", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes) { await _model.ChangeUninstallRegistryAsync(null, receipt); }
    }
}
