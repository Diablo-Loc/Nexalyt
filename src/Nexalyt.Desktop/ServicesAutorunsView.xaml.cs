using System.Windows;
using System.Windows.Controls;

namespace Nexalyt.Desktop;

public partial class ServicesAutorunsView : UserControl
{
    private readonly MaintenanceViewModel _model;
    internal ServicesAutorunsView(MaintenanceViewModel model) { InitializeComponent(); _model = model; DataContext = model; }
    private async void ReadServices(object sender, RoutedEventArgs e) => await _model.ReadServicesAsync();
    private async void ReadAutoruns(object sender, RoutedEventArgs e) => await _model.ReadAutorunsAsync();
    private bool Confirm(string text, string title) => MessageBox.Show(Window.GetWindow(this), text, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
    private async void PreviewService(object sender, RoutedEventArgs e)
    {
        var receipt = _model.PreviewService(); if (receipt is null) { return; }
        if (Confirm(receipt.Label + "\n\n" + _model.ServiceDetails + "\n\nChỉ đổi kiểu khởi động. Có thể khiến tính năng liên quan không tự hoạt động. Lưu trạng thái gốc trước khi ghi; UAC xác nhận riêng. Không có danh sách tối ưu tự động và không cam kết FPS.", "Xem trước thay đổi dịch vụ")) { await _model.ChangeServiceAsync(receipt, false); }
    }
    private async void RestoreService(object sender, RoutedEventArgs e)
    {
        var receipt = _model.ServiceRecovery; if (receipt is null) { return; }
        if (Confirm(receipt.Label + "\n\nKhôi phục về " + ServiceCatalog.Mode(receipt.Before.Start) + ". Chỉ ghi khi cấu hình và định danh còn khớp; không ghi đè chỉnh sửa mới. Cần UAC, không tự chạy dịch vụ.", "Xem trước khôi phục dịch vụ")) { await _model.ChangeServiceAsync(receipt, true); }
    }
    private async void ToggleAutorun(object sender, RoutedEventArgs e) { if (_model.CanAutorunChange && Confirm(_model.AutorunDetails + "\n\nĐổi trạng thái bật/tắt HKCU đã nhận diện. Giữ nguyên Run command và lưu bản gốc trước khi ghi.", "Xem trước Autoruns")) { await _model.ChangeAutorunAsync(false); } }
    private async void RestoreAutorun(object sender, RoutedEventArgs e) { if (_model.CanAutorunRestore && Confirm(_model.AutorunDetails + "\n\nKhôi phục trạng thái được lưu, chỉ khi trạng thái hiện tại còn khớp.", "Khôi phục Autoruns")) { await _model.ChangeAutorunAsync(true); } }
    private void OpenStartup(object sender, RoutedEventArgs e) => _model.OpenTool(MaintenanceTool.Startup);
}
