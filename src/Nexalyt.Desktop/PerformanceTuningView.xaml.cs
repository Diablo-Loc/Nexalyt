using System.Windows;
using System.Windows.Controls;

namespace Nexalyt.Desktop;

public partial class PerformanceTuningView : UserControl
{
    private readonly MaintenanceViewModel _model;
    private readonly HashSet<int> _loadedSections = [];
    private async Task ReadSectionAsync()
    {
        if (_model is null || !IsLoaded || !_model.CanManage) { return; }
        var index = TuningSections.SelectedIndex;
        if (!_loadedSections.Add(index)) { return; }
        if (index == 0) { await _model.ReadTweaksAsync(); }
        else if (index == 1) { await _model.ReadPowerAsync(); }
    }
    private async void SectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (ReferenceEquals(args.Source, TuningSections)) { await ReadSectionAsync(); }
    }
    private void ShowRecovery(object sender, RoutedEventArgs args) => TuningRecoveryPopup.IsOpen = !TuningRecoveryPopup.IsOpen;
    private void ShowVerification(object sender, RoutedEventArgs args) => TuningVerificationPopup.IsOpen = !TuningVerificationPopup.IsOpen;
    internal PerformanceTuningView(MaintenanceViewModel model) { InitializeComponent(); _model = model; DataContext = model; Loaded += async (_, _) => await ReadSectionAsync(); }
    private bool Confirm(string message, string title) => ProductMessage.Show(Window.GetWindow(this), message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
    private async void ReadTweaks(object sender, RoutedEventArgs e) => await _model.ReadTweaksAsync();
    private async void ReadPower(object sender, RoutedEventArgs e) => await _model.ReadPowerAsync();
    private async void InspectPower(object sender, RoutedEventArgs e) => await _model.InspectPowerAsync();
    private async void PrepareVerification(object sender, RoutedEventArgs e) => await _model.PrepareTuningVerificationAsync();
    private void OpenTweakSettings(object sender, RoutedEventArgs e)
    {
        if (!_model.CanOpenTweakSettings || _model.TweakSelected is not { } row) { return; }
        try { WindowsTweaks.OpenSettings(row.Definition.Id); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        { ProductMessage.Show(Window.GetWindow(this), "Chưa mở được trang cài đặt này trên Windows. Nexalyt chưa thay cấu hình.", "Windows Settings", MessageBoxButton.OK, MessageBoxImage.Information); }
    }
    private void OpenBackgroundSettings(object sender, RoutedEventArgs e)
    {
        if (!_model.CanOpenBackgroundSettings) { return; }
        try { WindowsMaintenanceTools.Open(MaintenanceTool.Applications); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        { ProductMessage.Show(Window.GetWindow(this), "Chưa mở được Windows Settings. Bạn có thể mở Cài đặt → Ứng dụng → Ứng dụng đã cài. Nexalyt chưa đổi cấu hình.", "Ứng dụng nền", MessageBoxButton.OK, MessageBoxImage.Information); }
    }
    private async void ApplyTweak(object sender, RoutedEventArgs e)
    {
        var receipt = _model.PreviewTweak(); if (receipt is null) { return; }
        if (Confirm(WindowsTweaks.Definition(receipt.Id).Name + "\n\n" + (receipt.Before.Exists ? WindowsTweaks.Definition(receipt.Id).Describe(receipt.Before.Value!.Value) : "Chưa đặt · Windows quyết định") + " → " + WindowsTweaks.Definition(receipt.Id).Describe(receipt.After) + "\n\n" + _model.TweakDetails + "\n\nLưu trạng thái gốc trước khi ghi đúng một giá trị. Mục HKLM cần UAC riêng, chỉ cho tác vụ đã chọn. Không tự đăng xuất/khởi động lại.", "Xem trước Windows Tweak")) { await _model.ChangeTweakAsync(receipt, false); }
    }
    private async void RestoreTweak(object sender, RoutedEventArgs e)
    {
        var receipt = _model.TweakRecovery; if (!_model.CanTweakRestore || receipt is null) { return; }
        if (Confirm(receipt.Label + "\n\nKhôi phục: " + receipt.Before.Display + ". Nếu ban đầu chưa đặt, chỉ xóa đúng giá trị Nexalyt vừa tạo. Không xóa khóa; từ chối nếu cấu hình đã thay đổi bên ngoài.", "Xem trước khôi phục")) { await _model.ChangeTweakAsync(receipt, true); }
    }
    private async void ApplyPower(object sender, RoutedEventArgs e)
    {
        var receipt = await _model.PreviewPowerAsync(); if (receipt is null) { return; }
        var detail = receipt.Operation == "Switch" ? "Gói đang dùng: " + receipt.BeforeActive + "\nĐổi sang: " + receipt.Plan : PowerPlanTools.Setting(receipt.SettingId).Name + "\nGói: " + receipt.Plan + "\n" + (PowerPlanTools.Battery(receipt.SettingId) ? "DC: " : "AC: ") + PowerPlanTools.Value(receipt.Before!, receipt.SettingId) + " → " + receipt.After + " · " + PowerPlanTools.Setting(receipt.SettingId).Unit + "\nGiữ nguyên nguồn còn lại: " + PowerPlanTools.Other(receipt.Before!, receipt.SettingId);
        if (Confirm(detail + (receipt.Reactivate ? "\n\nĐÃ CHỌN: kích hoạt lại đúng cùng gói đang dùng sau áp dụng và sau khôi phục. Kiểm tra các thông số khác không đổi." : "") + "\n\nCó thể đổi tốc độ, nhiệt, quạt hoặc thời lượng pin. Lưu trạng thái gốc và đọc lại cấu hình; không bảo đảm tăng FPS. Windows có thể từ chối quyền; Nexalyt không tự nâng quyền hoặc tạo gói thay thế. Gói chưa dùng chỉ lưu cấu hình cho lần kích hoạt sau.", "Xem trước Power Plan")) { await _model.ChangePowerAsync(receipt, false); }
    }
    private async void RestorePower(object sender, RoutedEventArgs e)
    {
        var receipt = _model.PowerRecovery; if (!_model.CanPowerRestore || receipt is null) { return; }
        if (Confirm(receipt.Label + "\n\n" + (receipt.Operation == "Switch" ? "Chuyển về gói gốc: " + receipt.BeforeActive : "Khôi phục " + (PowerPlanTools.Battery(receipt.SettingId) ? "DC" : "AC") + " về " + PowerPlanTools.Value(receipt.Before!, receipt.SettingId) + "; giữ nguyên nguồn còn lại.") + (receipt.Reactivate ? "\nKích hoạt lại đúng cùng gói sau khôi phục." : "") + "\n\nChỉ khôi phục khi trạng thái hiện tại còn khớp; không ghi đè chỉnh sửa mới.", "Khôi phục Power Plan")) { await _model.ChangePowerAsync(receipt, true); }
    }
    private void OpenAppGpu(object sender, RoutedEventArgs e) { if (Window.GetWindow(this) is { } owner) { AppGpuPreferenceDialog.Show(owner, this); } }
    private void OpenHardware(object sender, RoutedEventArgs e) { if (Window.GetWindow(this) is MainWindow main) { main.OpenHardwareMonitor(); } }
    private void OpenGaming(object sender, RoutedEventArgs e) { if (Window.GetWindow(this) is MainWindow main) { main.OpenGamingBenchmark(); } }
}
