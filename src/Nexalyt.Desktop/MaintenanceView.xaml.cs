using System.Windows;
using System.Windows.Controls;

namespace Nexalyt.Desktop;

public partial class MaintenanceView : UserControl
{
    private readonly MaintenanceViewModel _model;
    internal MaintenanceView(MaintenanceViewModel model) { InitializeComponent(); _model = model; DataContext = model; }
    private async void Scan(object sender, RoutedEventArgs args) => await _model.ScanAsync();
    private void CancelScan(object sender, RoutedEventArgs args) => _model.CancelScan();
    private void Verify(object sender, RoutedEventArgs args) => _model.VerifyStorage();
    private void ShowCleanup(object sender, RoutedEventArgs args) => Sections.SelectedIndex = 1;
    private void ShowApps(object sender, RoutedEventArgs args) => Sections.SelectedIndex = 2;
    private void ShowHistory(object sender, RoutedEventArgs args) { if (Window.GetWindow(this) is MainWindow main) { main.OpenMaintenanceHistory(); } }
    private void ShowDiagnostics(object sender, RoutedEventArgs args) { if (Window.GetWindow(this) is MainWindow main) { main.OpenSystemDiagnostics(); } }
    private void OpenStorage(object sender, RoutedEventArgs args) => Confirm(MaintenanceTool.Storage);
    private void OpenApplications(object sender, RoutedEventArgs args) => Confirm(MaintenanceTool.Applications);
    private void OpenStartup(object sender, RoutedEventArgs args) => Confirm(MaintenanceTool.Startup);
    private void OpenTroubleshooting(object sender, RoutedEventArgs args) => Confirm(MaintenanceTool.Troubleshooting);
    private void SelectEligible(object sender, RoutedEventArgs args) => _model.SelectEligible();
    private async void PreviewTemp(object sender, RoutedEventArgs args) => await PreviewAndCleanAsync(false);
    private async void PreviewShader(object sender, RoutedEventArgs args) => await PreviewAndCleanAsync(true);
    private async void QueryRecycle(object sender, RoutedEventArgs args) => await _model.QueryRecycleAsync();
    private async void EmptyRecycle(object sender, RoutedEventArgs args)
    {
        if (_model.Recycle is not { } selected) { return; }
        var owner = Window.GetWindow(this);
        if (MessageBox.Show(owner, $"Xóa vĩnh viễn TOÀN BỘ Recycle Bin của tài khoản trên {selected.Drive}?\n\n{selected.Items:N0} mục · {MaintenanceInspection.Size(selected.Bytes)}. Các mục hiện có lúc xác nhận Windows đều thuộc phạm vi này.\nKhông có Undo. Chỉ tiếp tục nếu bạn đã kiểm tra và không cần khôi phục dữ liệu trong thùng rác.\n\nWindows sẽ yêu cầu xác nhận thêm.", "Xác nhận Recycle Bin riêng", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
        { await _model.EmptyRecycleAsync(selected, new System.Windows.Interop.WindowInteropHelper(owner).Handle); }
    }
    private async Task PreviewAndCleanAsync(bool shader)
    {
        var plan = await _model.PreviewAsync(shader); if (plan is null) { return; }
        var owner = Window.GetWindow(this);
        var dialog = new Window
        {
            Owner = owner,
            Title = shader ? "Xem trước NVIDIA Shader Cache" : "Xem trước dọn Temp",
            Width = Math.Min(760, owner.ActualWidth * .9),
            Height = Math.Min(650, owner.ActualHeight * .85),
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(11, 24, 40)),
            ResizeMode = ResizeMode.CanResize
        };
        var grid = new Grid { Margin = new Thickness(22) };
        grid.RowDefinitions.Add(new() { Height = GridLength.Auto }); grid.RowDefinitions.Add(new()); grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var heading = new TextBlock { Text = "Kiểm tra đúng danh sách trước khi xóa", FontSize = 20, Foreground = System.Windows.Media.Brushes.White, Margin = new Thickness(0, 0, 0, 16) }; grid.Children.Add(heading);
        var text = new TextBox
        {
            Text = plan.Preview + (plan.Skipped.Count > 0 ? "\n\nCác mục bỏ qua:\n" + string.Join('\n', plan.Skipped) : ""),
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = System.Windows.Media.Brushes.Transparent,
            Foreground = System.Windows.Media.Brushes.LightSteelBlue,
            BorderThickness = new Thickness(0),
            FontSize = 14,
            Padding = new Thickness(2, 2, 12, 2)
        };
        Grid.SetRow(text, 1); grid.Children.Add(text);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        var cancel = new Button { Content = "Hủy", IsCancel = true, IsDefault = true, Style = (Style)FindResource("Action") };
        var execute = new Button { Content = "Xác nhận xóa vĩnh viễn", IsEnabled = plan.Targets.Count > 0, Style = (Style)FindResource("Action") };
        execute.Click += (_, _) => dialog.DialogResult = true; buttons.Children.Add(cancel); buttons.Children.Add(execute); Grid.SetRow(buttons, 2); grid.Children.Add(buttons); dialog.Content = grid;
        if (dialog.ShowDialog() == true) { await _model.ExecuteAsync(plan); }
    }
    private void Confirm(MaintenanceTool tool)
    {
        if (MessageBox.Show(Window.GetWindow(this), "Nexalyt chỉ mở trang công cụ Windows này. Bạn sẽ xem và xác nhận mọi thao tác trong Windows.\n\nKhông tự xóa, sửa, gỡ ứng dụng hoặc thay đổi startup. Nexalyt không có Undo cho thao tác bạn thực hiện bên ngoài.\n\nTiếp tục mở?",
            MaintenanceViewModel.ToolName(tool), MessageBoxButton.YesNo, MessageBoxImage.Information, MessageBoxResult.No) == MessageBoxResult.Yes)
        { _model.OpenTool(tool); }
    }
}
