using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace Nexalyt.Desktop;

public partial class ServicesAutorunsView : UserControl
{
    private bool _stacked;
    private void PageLayoutChanged(object sender, SizeChangedEventArgs args) => UpdatePageLayout();
    internal void UpdatePageLayout()
    {
        if (ServiceWorkspace is null || TaskWorkspace is null || ActualWidth <= 0) { return; }
        var stack = ActualWidth < 900;
        foreach (var grid in new[] { ServiceWorkspace, TaskWorkspace })
        {
            var list = (FrameworkElement)grid.Children[0]; var divider = (FrameworkElement)grid.Children[1]; var detail = (Border)grid.Children[2];
            Grid.SetRow(detail, stack ? 1 : 0); Grid.SetColumn(detail, stack ? 0 : 2);
            grid.ColumnDefinitions[1].Width = new(stack ? 0 : 10);
            if (stack || _stacked != stack) { grid.ColumnDefinitions[2].Width = new(stack ? 0 : 310); }
            grid.RowDefinitions[1].Height = stack ? new GridLength(ActualHeight < 440 ? 64 : 185) : new GridLength(0);
            list.Margin = stack ? new Thickness(0, 0, 0, 8) : new Thickness(0);
            divider.Visibility = stack ? Visibility.Collapsed : Visibility.Visible;
            detail.Padding = new Thickness(stack && ActualHeight < 440 ? 4 : stack ? 10 : 14);
            ((Border)list).Padding = new Thickness(stack && ActualHeight < 440 ? 4 : 10);
            var heading = (TextBlock)((Grid)detail.Child).Children[0]; heading.FontSize = stack && ActualHeight < 440 ? 16 : 18; heading.Margin = new Thickness(0, 0, 0, stack && ActualHeight < 440 ? 2 : 9);
        }
        _stacked = stack;
        var shortFrame = stack && ActualHeight < 440;
        // Reserve a complete data row on short frames even when Windows theme
        // metrics consume more space. Counts remain available in normal frames;
        // they must not displace the list or its actions at compact sizes.
        ServiceListCount.Visibility = TaskListCount.Visibility = shortFrame ? Visibility.Collapsed : Visibility.Visible;
        ServiceModeLabel.Visibility = shortFrame ? Visibility.Collapsed : Visibility.Visible;
        ((StackPanel)ServiceModeLabel.Parent).Visibility = shortFrame ? Visibility.Collapsed : Visibility.Visible;
        ServiceActions.Margin = new Thickness(0, shortFrame ? 2 : 12, 0, 0);
        if (ServiceActions.ColumnDefinitions.Count < 3) { ServiceActions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) }); }
        ServiceActions.ColumnDefinitions[2].Width = shortFrame ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Grid.SetRow(ServiceRunButton, shortFrame ? 0 : 1); Grid.SetRow(ServiceStopButton, shortFrame ? 0 : 1); Grid.SetColumn(ServicePreviewButton, shortFrame ? 2 : 1);
        ServiceRunButton.Content = stack ? "Thao tác…" : "Chạy…";
        ServiceRunButton.SetBinding(IsEnabledProperty, new Binding(stack ? nameof(MaintenanceViewModel.CanServiceConfigure) : nameof(MaintenanceViewModel.CanServiceStart)));
        ServicePreviewButton.Content = shortFrame ? "Kiểu khởi động…" : "Xem trước…";
        ServicePreviewButton.Margin = new Thickness(shortFrame ? 6 : 0, 0, 0, shortFrame ? 0 : 7);
        ServicePreviewButton.SetBinding(IsEnabledProperty, new Binding(shortFrame ? nameof(MaintenanceViewModel.CanServiceConfigure) : nameof(MaintenanceViewModel.CanServiceChange)));
        TaskToggleButton.Margin = new Thickness(0, shortFrame ? 2 : 12, 0, 0); TaskToggleButton.Height = shortFrame ? 28 : 36;
        ServiceModeSelector.Height = shortFrame ? 28 : 34;
        foreach (var button in new[] { ServicePreviewButton, ServiceRunButton, ServiceStopButton }) { button.Height = shortFrame ? 28 : 34; }
        foreach (TabItem tab in ServiceSections.Items) { tab.Padding = shortFrame ? new Thickness(10, 6, 10, 6) : new Thickness(17, 11, 17, 11); }
        ServiceExtraActions.Visibility = stack ? Visibility.Collapsed : Visibility.Visible;
        ServiceInfoScroll.Visibility = stack && ActualHeight < 440 ? Visibility.Collapsed : Visibility.Visible;
        TaskInfoScroll.Visibility = stack && ActualHeight < 440 ? Visibility.Collapsed : Visibility.Visible;
        ServicePublisherColumn.Visibility = ActualWidth < 1100 ? Visibility.Collapsed : Visibility.Visible;
        ServiceModeColumn.Visibility = ActualWidth < 620 ? Visibility.Collapsed : Visibility.Visible;
        TaskModeColumn.Visibility = ActualWidth < 620 ? Visibility.Collapsed : Visibility.Visible;
        foreach (var table in new[] { ServicesAutorunsViewTable1, ServicesAutorunsViewTable3 })
        {
            table.RowHeight = shortFrame ? 38 : 44; table.ColumnHeaderHeight = shortFrame ? 30 : 34;
            table.Columns[1].Width = new DataGridLength(ActualWidth < 620 ? 86 : 100); table.Columns[^1].Width = new DataGridLength(ActualWidth < 620 ? 125 : 145);
            var fixedWidth = table.Columns.Skip(1).Where(column => column.Visibility == Visibility.Visible).Sum(column => column.Width.Value);
            table.Columns[0].Width = new DataGridLength(Math.Max(125, table.ActualWidth - fixedWidth - 22));
        }
        TaskTabHeader.Text = ActualWidth < 620 ? "Tác vụ" : "Tác vụ theo lịch";
        foreach (var popup in new[] { ServiceProfilePopup, ServiceRecoveryPopup, TaskRecoveryPopup, ServiceConfigurePopup })
        { if (popup.Child is Border border) { border.Width = Math.Min(560, Math.Max(260, ActualWidth - 24)); border.MaxHeight = Math.Clamp(ActualHeight - 60, 180, 540); } }
        foreach (var button in new[] { ServiceProfileButton, ServiceRecoveryButton, TaskRecoveryButton })
        {
            var profile = ReferenceEquals(button, ServiceProfileButton); var label = profile ? "Hồ sơ dịch vụ" : "Khôi phục";
            button.ToolTip = label; System.Windows.Automation.AutomationProperties.SetName(button, label);
            if (ActualWidth < 500)
            { if (button.Content is not TextBlock) { button.Content = new TextBlock { FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"), Text = profile ? "\uE713" : "\uE81C", FontSize = 15 }; } }
            else if (button.Content is not string) { button.Content = profile ? "Hồ sơ" : "Khôi phục"; }
        }
    }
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
    internal ServicesAutorunsView(MaintenanceViewModel model) { InitializeComponent(); _model = model; DataContext = model; InitializeAdministrationAi(); Loaded += async (_, _) =>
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
    private async void ContinueServices(object sender, RoutedEventArgs e) => await _model.ContinueServicesAsync();
    private async void ContinueTasks(object sender, RoutedEventArgs e) => await _model.ContinueTasksAsync();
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
        if (_stacked && ActualHeight < 440) { if (_model.CanServiceConfigure) { ServiceConfigurePopup.IsOpen = true; } return; }
        await PreviewServiceChangeAsync();
    }
    private async void ConfirmServiceConfiguration(object sender, RoutedEventArgs e)
    { ServiceConfigurePopup.IsOpen = false; await PreviewServiceChangeAsync(); }
    private async Task PreviewServiceChangeAsync()
    {
        var plan = _model.PreviewServicePlan(); if (plan.Count == 0) { return; }
        if (Confirm(string.Join("\n", plan.Select(r => r.Label)) + "\n\n" + _model.ServiceDetails + "\n\nChỉ đổi kiểu khởi động. Có thể khiến tính năng liên quan không tự hoạt động. Lưu trạng thái gốc trước khi ghi; UAC xác nhận riêng. Không có danh sách tối ưu tự động và không cam kết FPS.", "Xem trước thay đổi dịch vụ")) { await _model.RunServicePlanAsync(plan); }
    }
    private async void RestoreService(object sender, RoutedEventArgs e)
    {
        var receipt = _model.ServiceRecovery; if (receipt is null) { return; }
        if (Confirm(receipt.Label + "\n\nKhôi phục về " + receipt.RestoreTarget + ". Chỉ ghi khi cấu hình và định danh còn khớp; không ghi đè chỉnh sửa mới. Cần UAC. Với Start/Stop, khôi phục yêu cầu dịch vụ trở về trạng thái trước đó; không hoàn tác công việc đã chạy.", "Xem trước khôi phục dịch vụ")) { await _model.ChangeServiceAsync(receipt, true); }
    }
    private void OpenStartup(object sender, RoutedEventArgs e)
    { if (_model.CanManage && Window.GetWindow(this) is MainWindow main) { main.OpenMaintenanceApplications(false); } }
    private async void StartService(object sender, RoutedEventArgs e)
    {
        if (_stacked)
        {
            var menu = new ContextMenu { PlacementTarget = ServiceRunButton, DataContext = _model };
            foreach (var option in new[] { ("Chạy…", "Start", nameof(MaintenanceViewModel.CanServiceStart)), ("Dừng…", "Stop", nameof(MaintenanceViewModel.CanServiceStop)), ("Khởi động lại…", "Restart", nameof(MaintenanceViewModel.CanServiceRestart)), ("Tạm ngưng xử lý…", "Pause", nameof(MaintenanceViewModel.CanServicePause)), ("Tiếp tục xử lý…", "Continue", nameof(MaintenanceViewModel.CanServiceContinue)) })
            {
                if (option.Item2 == "Pause" && !_model.ShowServicePause || option.Item2 == "Continue" && !_model.ShowServiceContinue) { continue; }
                var item = new MenuItem { Header = option.Item1 }; item.SetBinding(IsEnabledProperty, new Binding(option.Item3));
                item.Click += async (_, _) => { if (option.Item2 == "Restart") { RestartService(this, new RoutedEventArgs()); } else { await ControlService(option.Item2); } }; menu.Items.Add(item);
            }
            menu.IsOpen = true; return;
        }
        await ControlService("Start");
    }
    private async void StopService(object sender, RoutedEventArgs e) => await ControlService("Stop");
    private async void PauseService(object sender, RoutedEventArgs e) => await ControlService("Pause");
    private async void ContinueService(object sender, RoutedEventArgs e) => await ControlService("Continue");
    private async void RestartService(object sender, RoutedEventArgs e)
    {
        var plan = _model.PreviewServicePlan(true); if (plan.Count == 0) { return; }
        if (Confirm(_model.ServiceDetails + "\n\nDừng rồi chạy lại đúng dịch vụ này. Tính năng liên quan có thể gián đoạn. Nếu bước sau lỗi, giữ lịch sử và trạng thái thực; không tự thử lại. Khôi phục trạng thái không hoàn tác công việc đã chạy.", "Khởi động lại dịch vụ")) { await _model.RunServicePlanAsync(plan); }
    }
    private async Task ControlService(string operation)
    {
        var r = _model.PreviewService(operation); if (r is null) { return; }
        var name = operation switch { "Start" => "Chạy dịch vụ", "Stop" => "Dừng dịch vụ", "Pause" => "Tạm ngưng xử lý", _ => "Tiếp tục xử lý" };
        var impact = operation switch
        {
            "Start" => "Chạy mã dịch vụ theo tài khoản đã cấu hình. Chức năng và tác vụ nền có thể bắt đầu hoạt động.",
            "Stop" => "Gửi yêu cầu dừng hẳn dịch vụ. Chức năng liên quan có thể gián đoạn; không cưỡng bức tiến trình.",
            "Pause" => "Yêu cầu dịch vụ tạm ngưng xử lý. Có thể tiếp tục sau; không đồng nghĩa giải phóng RAM.",
            _ => "Tiếp tục dịch vụ đang tạm ngưng xử lý. Không khởi động dịch vụ đã dừng."
        };
        if (Confirm(r.Label + "\n\n" + _model.ServiceDetails + "\n\n" + impact + "\nKhông tác động dây chuyền. Trigger/ứng dụng có thể chạy lại dịch vụ. Khôi phục trạng thái không hoàn tác công việc đã thực hiện.", name)) { await _model.ChangeServiceAsync(r, false); }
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

public sealed class ServiceAdviceConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) => values is [ServiceItem item, bool automatic, ..] ? ServiceCatalog.Recommend(item, new(automatic)) : LocalAdministrationAdvice.Unknown;
    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
