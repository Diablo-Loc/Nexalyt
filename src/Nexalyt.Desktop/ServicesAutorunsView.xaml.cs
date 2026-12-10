using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace Nexalyt.Desktop;

public partial class ServicesAutorunsView : UserControl
{
    private readonly MaintenanceViewModel _model;
    private readonly HashSet<int> _loadedSections = [];
    internal void ShowAutoruns() => OpenStartup(this, new RoutedEventArgs());
    private async Task LoadSectionAsync()
    {
        if (_model is null || !IsLoaded || !_model.CanManage) { return; }
        var index = ServiceSections.SelectedIndex;
        if (!_loadedSections.Add(index)) { return; }
        if (index == 0) { await _model.ReadServicesAsync(); }
        else if (index == 1) { await _model.ReadTasksAsync(); }
        if (index == 0 && !_model.ServicesFresh || index == 1 && !_model.TasksFresh) { _loadedSections.Remove(index); }
    }
    private async void SectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (ReferenceEquals(args.Source, ServiceSections)) { await LoadSectionAsync(); }
    }
    private void ShowServiceProfile(object sender, RoutedEventArgs args) => ServiceProfilePopup.IsOpen = !ServiceProfilePopup.IsOpen;
    private void ShowServiceRecovery(object sender, RoutedEventArgs args) => ServiceRecoveryPopup.IsOpen = !ServiceRecoveryPopup.IsOpen;
    private void ShowTaskRecovery(object sender, RoutedEventArgs args) => TaskRecoveryPopup.IsOpen = !TaskRecoveryPopup.IsOpen;
    internal ServicesAutorunsView(MaintenanceViewModel model) { InitializeComponent(); _model = model; DataContext = model; Loaded += async (_, _) =>
        {
            _model.PropertyChanged -= AvailabilityChanged;
            _model.PropertyChanged += AvailabilityChanged;
            await LoadSectionAsync();
        };
        Unloaded += (_, _) => _model.PropertyChanged -= AvailabilityChanged; }
    private async void AvailabilityChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(MaintenanceViewModel.CanManage) && _model.CanManage) { await LoadSectionAsync(); }
    }
    private async void ReadServices(object sender, RoutedEventArgs e) => await _model.ReadServicesAsync();
    private async void ProfileChanged(object sender, SelectionChangedEventArgs e) { if (_model is not null && _model.CanManage) { await _model.LoadServiceProfileAsync(); } }
    private void AddProfile(object sender, RoutedEventArgs e) => _model.AddProfileService();
    private void RemoveProfile(object sender, RoutedEventArgs e) => _model.RemoveProfileService();
    private async void SaveProfile(object sender, RoutedEventArgs e) => await _model.SaveServiceProfileAsync();
    private void CancelProfile(object sender, RoutedEventArgs e) { if (_model.CanProfileCancel) { _model.CancelScan(); } }
    private async void ApplyProfile(object sender, RoutedEventArgs e)
    {
        var plan = await _model.PreviewServiceProfileAsync(); if (plan is null || plan.Receipts.Length == 0) { return; }
        if (Confirm(plan.Profile + "\n\n" + plan.Summary + "\n\nChỉ thực hiện các mục trên, UAC riêng từng thao tác. Dừng tạm có thể ngắt chức năng ứng dụng; trigger có thể chạy lại. Hủy dừng trước mục tiếp theo. Thao tác đã làm được lưu để khôi phục; không hoàn tác công việc dịch vụ đã thực hiện.", "Xem trước profile")) { await _model.RunServiceProfileAsync(plan, false); }
    }
    private async void RestoreProfile(object sender, RoutedEventArgs e)
    {
        if (_model.CanProfileRestore && Confirm("Khôi phục lượt " + _model.ServiceProfile + " gần nhất, theo thứ tự ngược:\n\n" + _model.ProfileRecoveryPreview + "\n\nChỉ ghi khi định danh/cấu hình còn khớp. Có thể Start lại dịch vụ đã dừng; UAC riêng từng mục. Không khôi phục công việc dịch vụ đã thực hiện.", "Xem trước khôi phục profile")) { await _model.RunServiceProfileAsync(null, true); }
    }
    private bool Confirm(string text, string title) => _model.CanManage && Window.GetWindow(this) is not MainWindow { WaitingForMaintenanceClose: true } &&
        Window.GetWindow(this) is not MainWindow { HasActiveBenchmark: true } &&
        ProductMessage.Show(Window.GetWindow(this), text, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
    private async void PreviewService(object sender, RoutedEventArgs e)
    {
        var receipt = _model.PreviewService(); if (receipt is null) { return; }
        if (Confirm(receipt.Label + "\n\n" + _model.ServiceDetails + "\n\nChỉ đổi kiểu khởi động. Có thể khiến tính năng liên quan không tự hoạt động. Lưu trạng thái gốc trước khi ghi; UAC xác nhận riêng. Không có danh sách tối ưu tự động và không cam kết FPS.", "Xem trước thay đổi dịch vụ")) { await _model.ChangeServiceAsync(receipt, false); }
    }
    private async void RestoreService(object sender, RoutedEventArgs e)
    {
        var receipt = _model.ServiceRecovery; if (receipt is null) { return; }
        if (Confirm(receipt.Label + "\n\nKhôi phục về " + ServiceCatalog.Mode(receipt.Before.Start) + ". Chỉ ghi khi cấu hình và định danh còn khớp; không ghi đè chỉnh sửa mới. Cần UAC. Với Start/Stop, khôi phục yêu cầu dịch vụ trở về trạng thái trước đó; không hoàn tác công việc đã chạy.", "Xem trước khôi phục dịch vụ")) { await _model.ChangeServiceAsync(receipt, true); }
    }
    private void OpenStartup(object sender, RoutedEventArgs e)
    { if (_model.CanManage && Window.GetWindow(this) is MainWindow main) { main.OpenMaintenanceApplications(false); } }
    private async void StartService(object sender, RoutedEventArgs e) => await ControlService("Start");
    private async void StopService(object sender, RoutedEventArgs e) => await ControlService("Stop");
    private async Task ControlService(string operation)
    {
        var r = _model.PreviewService(operation); if (r is null) { return; }
        if (Confirm(r.Label + "\n\n" + _model.ServiceDetails + "\n\nStart sẽ chạy mã dịch vụ theo tài khoản Windows đã cấu hình. Stop chỉ gửi yêu cầu dừng, không kill tiến trình. Phải xử lý phụ thuộc trước; không tác động dây chuyền. Trigger/ứng dụng có thể chạy lại dịch vụ. Khôi phục trạng thái không hoàn tác công việc đã thực hiện.", "Xem trước " + operation)) { await _model.ChangeServiceAsync(r, false); }
    }
    private async void ReadTasks(object sender, RoutedEventArgs e) => await _model.ReadTasksAsync();
    private async void ToggleTask(object sender, RoutedEventArgs e)
    {
        var r = _model.PreviewTask(); if (r is null) { return; }
        if (Confirm(_model.ScheduledDetails + "\n\n" + (r.Before ? "Tắt" : "Bật") + " tác vụ này? Giữ nguyên action/trigger/tài khoản; lưu trạng thái trước khi đổi. Không tự chạy tác vụ.", "Xem trước Scheduled Task")) { await _model.ChangeTaskAsync(r, false); }
    }
    private async void RestoreTask(object sender, RoutedEventArgs e)
    {
        var r = _model.TaskRecovery; if (r is null) { return; }
        if (Confirm(r.Label + "\n\nKhôi phục trạng thái bật/tắt nếu định nghĩa còn khớp. Không hoàn tác công việc đã chạy, không ghi đè thay đổi mới.", "Khôi phục Scheduled Task")) { await _model.ChangeTaskAsync(r, true); }
    }
}
