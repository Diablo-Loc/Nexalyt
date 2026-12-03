using System.Windows;
using System.Windows.Controls;

namespace Nexalyt.Desktop;

public partial class MaintenanceView : UserControl
{
    private readonly MaintenanceViewModel _model;
    internal void ShowSection(int index) => Sections.SelectedIndex = index switch { 0 => 3, 1 => 0, 2 => 1, 3 => 2, _ => 0 };
    internal void ShowAutoMaintenance() => Sections.SelectedIndex = 3;
    internal MaintenanceView(MaintenanceViewModel model) { InitializeComponent(); _model = model; DataContext = model; Loaded += LoadAutoScope; }
    private static void Reflow(Grid grid, FrameworkElement left, FrameworkElement right, double threshold)
    {
        var narrow = grid.ActualWidth < threshold;
        Grid.SetColumn(right, narrow ? 0 : 1); Grid.SetRow(right, narrow ? 1 : 0);
        Grid.SetColumnSpan(left, narrow ? 2 : 1); Grid.SetColumnSpan(right, narrow ? 2 : 1);
        left.Margin = narrow ? new Thickness(0, 0, 0, 16) : new Thickness(0, 0, 16, 0);
    }
    private void CleanerLayoutChanged(object sender, SizeChangedEventArgs args)
    { if (CleanerFilePanel is not null && CleanerOptions is not null) { Reflow(CleanerLayout, CleanerFilePanel, CleanerOptions, 850); } }
    private void RepairLayoutChanged(object sender, SizeChangedEventArgs args)
    { if (RepairChoicePanel is not null && RepairOutputPanel is not null) { Reflow(RepairLayout, RepairChoicePanel, RepairOutputPanel, 800); } }
    private async void ScanCleanup(object sender, RoutedEventArgs args) => await _model.ScanCleanupAsync();
    private void CleanupGroupFocused(object sender, RoutedEventArgs args)
    { if (sender is FrameworkElement { DataContext: CleanupGroup row }) { _model.CleanupSelected = row; } }
    private async void CleanupAction(object sender, RoutedEventArgs args)
    {
        if (!_model.CanCleanupAction) { return; }
        var owner = Window.GetWindow(this);
        if (_model.CleanupGroups.Any(row => row.Selected && row.NeedsAnalysis))
        {
            if (ProductMessage.Show(owner, "Phân tích các nhóm hệ thống đã chọn?\n\nCó thể cần UAC và nhiều phút. Bước này chưa yêu cầu dọn. Không đóng cưỡng bức công cụ Windows đang chạy.", "Phân tích trước khi dọn", MessageBoxButton.YesNo, MessageBoxImage.Information, MessageBoxResult.No) == MessageBoxResult.Yes) { await _model.AnalyzeCleanupAsync(); }
            return;
        }
        var preview = await _model.PreviewCleanupAsync(); if (preview is null || !IsLoaded || !owner.IsVisible || !_model.CanScan) { return; }
        var dialog = new Window { Owner = owner, Title = "Xem trước lượt dọn", Width = Math.Min(780, owner.ActualWidth * .9), Height = Math.Min(680, owner.ActualHeight * .85), WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(13, 20, 32)) };
        var grid = new Grid { Margin = new Thickness(22) }; grid.RowDefinitions.Add(new()); grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var text = new TextBox { Text = preview.Text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = System.Windows.Media.Brushes.Transparent, Foreground = System.Windows.Media.Brushes.LightSteelBlue, BorderThickness = new Thickness(0), FontSize = 14, Padding = new Thickness(2, 2, 12, 2) }; grid.Children.Add(text);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        var cancel = new Button { Content = "Hủy", IsCancel = true, IsDefault = true, Style = (Style)FindResource("Action") };
        var execute = new Button { Content = "Xác nhận dọn · không Undo", Style = (Style)FindResource("RefreshPrimary"), IsEnabled = preview.Files.Any(p => p.Targets.Count > 0) || preview.Recycle is not null || preview.SystemTasks.Count > 0 };
        execute.Click += (_, _) => dialog.DialogResult = true; buttons.Children.Add(cancel); buttons.Children.Add(execute); Grid.SetRow(buttons, 1); grid.Children.Add(buttons); dialog.Content = grid; UiText.AttachRoot(dialog);
        if (dialog.ShowDialog() == true) { await _model.ExecuteCleanupAsync(preview, new System.Windows.Interop.WindowInteropHelper(owner).Handle); }
    }
    private async void RunSuggestedRepair(object sender, RoutedEventArgs args)
    { if (_model.CanSuggestedRepair && _model.SuggestedRepair is { } choice) { _model.SelectedRepair = choice; await ConfirmRepairAsync(choice); } }
    private async void RunCheck(object sender, RoutedEventArgs args)
    { if (!_model.SelectedRepair.Changes) { await ConfirmRepairAsync(_model.SelectedRepair); } }
    private async void LoadAutoScope(object sender, RoutedEventArgs args) { if (Window.GetWindow(this) is not null) { await _model.LoadAutoScopeAsync(); } }
    private async void SaveAutoScope(object sender, RoutedEventArgs args) => await _model.SaveAutoScopeAsync();
    private async void StartAuto(object sender, RoutedEventArgs args)
    {
        if (!_model.CanManage) { return; }
        if (ProductMessage.Show(Window.GetWindow(this), AutoMaintenance.RecommendedPreview, "Làm mới Windows · xác nhận phạm vi", MessageBoxButton.YesNo,
            MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) { return; }
        await _model.StartRecommendedAsync(true);
    }
    private async void StartConfiguredAuto(object sender, RoutedEventArgs args)
    {
        var approval = await _model.PreviewAutoAsync(); if (approval is null) { return; }
        if (approval.NeedsConfirmation && ProductMessage.Show(Window.GetWindow(this), approval.Notes + "\n\nChỉ thực hiện đúng phạm vi trên, lưu gốc và nhật ký từng tác vụ. Dịch vụ có thể yêu cầu UAC riêng. Không tự khởi động lại; hủy dừng trước mục tiếp theo. Khôi phục theo từng tác vụ, không hứa Undo toàn bộ.\n\nTiếp tục lượt này?", "Xem trước Smart Optimize", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) { return; }
        await _model.StartAutoAsync(approval with { Confirmed = approval.NeedsConfirmation });
    }
    private async void ReadAutoPower(object sender, RoutedEventArgs args) => await _model.ReadPowerAsync();
    private void CancelAuto(object sender, RoutedEventArgs args) => _model.CancelScan();
    private async void Scan(object sender, RoutedEventArgs args) => await _model.ScanAsync();
    private async void ScanExpandedTemp(object sender, RoutedEventArgs args) => await _model.ScanAsync(true);
    private void OpenDeepStorage(object sender, RoutedEventArgs args) { if (Window.GetWindow(this) is MainWindow main) { main.OpenExpertTool(0); } }
    private void OpenPerformance(object sender, RoutedEventArgs args) { if (Window.GetWindow(this) is MainWindow main) { main.OpenExpertTool(3); } }
    private void OpenAdvancedApps(object sender, RoutedEventArgs args)
    {
        if (!_model.CanManage || Window.GetWindow(this) is not MainWindow main) { return; }
        _model.RequestUninstallSelection(_model.SelectedInstalledApplication);
        main.OpenExpertTool(1);
    }
    private void OpenAdvancedStartup(object sender, RoutedEventArgs args) { if (Window.GetWindow(this) is MainWindow main) { main.OpenExpertTool(2, true); } }
    private void CancelScan(object sender, RoutedEventArgs args) => _model.CancelScan();
    private void Verify(object sender, RoutedEventArgs args) => _model.VerifyStorage();
    private void ShowCleanup(object sender, RoutedEventArgs args) => Sections.SelectedIndex = 0;
    private void ShowApps(object sender, RoutedEventArgs args) => Sections.SelectedIndex = 1;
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
        if (ProductMessage.Show(owner, $"Xóa vĩnh viễn TOÀN BỘ Recycle Bin của tài khoản trên {selected.Drive}?\n\n{selected.Items:N0} mục · {MaintenanceInspection.Size(selected.Bytes)}. Các mục hiện có lúc xác nhận Windows đều thuộc phạm vi này.\nKhông có Undo. Chỉ tiếp tục nếu bạn đã kiểm tra và không cần khôi phục dữ liệu trong thùng rác.\n\nWindows sẽ yêu cầu xác nhận thêm.", "Xác nhận Recycle Bin riêng", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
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
        UiText.AttachRoot(dialog);
        if (dialog.ShowDialog() == true) { await _model.ExecuteAsync(plan); }
    }
    private async void ReadApps(object sender, RoutedEventArgs args) => await _model.ReadAppsAsync();
    private async void ChangeStartup(object sender, RoutedEventArgs args) => await ConfirmStartupAsync(false);
    private async void RestoreStartup(object sender, RoutedEventArgs args) => await ConfirmStartupAsync(true);
    private async Task ConfirmStartupAsync(bool restore)
    {
        if (!_model.CanChangeStartup || _model.SelectedStartup is not { } row) { return; }
        var text = $"{(restore ? "Khôi phục trạng thái trước" : row.Action)}\n\n{row.Name}\n{row.Publisher}\n{row.Source}\n\nChỉ đổi trạng thái khởi động, áp dụng lần đăng nhập sau. Không tắt ứng dụng đang chạy hoặc xóa lệnh. Không tiếp tục nếu đây là ứng dụng bảo mật hoặc thành phần máy cần. Nhật ký giữ trạng thái gốc để khôi phục khi còn khớp.";
        if (ProductMessage.Show(Window.GetWindow(this), text, "Xác nhận Startup", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
        { await _model.ChangeStartupAsync(restore); }
    }
    private async void RunRepair(object sender, RoutedEventArgs args) => await ConfirmRepairAsync(_model.SelectedRepair);
    private async Task ConfirmRepairAsync(RepairChoice choice)
    {
        if (!_model.CanManage) { return; }
        if (ProductMessage.Show(Window.GetWindow(this), choice.Name + "\n\n" + choice.Description +
            "\n\nWindows yêu cầu UAC cho helper riêng; Nexalyt vẫn quyền thường. Không tắt cưỡng bức DISM/SFC sau khi bắt đầu. Chỉ chạy đúng thao tác này, không reset mạng/Update hay tự khởi động lại.\n\nTiếp tục?",
            choice.Changes ? "Xác nhận sửa chữa Windows · có thay đổi hệ thống" : "Xác nhận kiểm tra Windows · không yêu cầu sửa",
            MessageBoxButton.YesNo, choice.Changes ? MessageBoxImage.Warning : MessageBoxImage.Information, MessageBoxResult.No) == MessageBoxResult.Yes)
        { await _model.RepairAsync(choice); }
    }
    private void Confirm(MaintenanceTool tool)
    {
        if (ProductMessage.Show(Window.GetWindow(this), "Nexalyt chỉ mở trang công cụ Windows này. Bạn sẽ xem và xác nhận mọi thao tác trong Windows.\n\nKhông tự xóa, sửa, gỡ ứng dụng hoặc thay đổi startup. Nexalyt không có Undo cho thao tác bạn thực hiện bên ngoài.\n\nTiếp tục mở?",
            MaintenanceViewModel.ToolName(tool), MessageBoxButton.YesNo, MessageBoxImage.Information, MessageBoxResult.No) == MessageBoxResult.Yes)
        { _model.OpenTool(tool); }
    }
}
