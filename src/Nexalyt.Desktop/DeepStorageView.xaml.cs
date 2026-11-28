using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Nexalyt.Desktop;

public partial class DeepStorageView : UserControl
{
    private readonly MaintenanceViewModel _model;
    private UninstallerView? _uninstaller;
    private ServicesAutorunsView? _services;
    private PerformanceTuningView? _tuning;
    // Presentation only: selected-item workspace stacks without changing task state.
    internal static void ArrangeWorkspace(Grid layout, bool header = false)
    {
        if (layout.ColumnDefinitions.Count != 2 || layout.RowDefinitions.Count != 2 || layout.Children.Count < 2 ||
            layout.Children[1] is not FrameworkElement detail) { return; }
        var stacked = layout.ActualWidth < (header ? 850 : 980);
        layout.ColumnDefinitions[0].Width = new GridLength(header ? 1 : 1.55, GridUnitType.Star);
        layout.ColumnDefinitions[1].Width = stacked ? new GridLength(0) : header ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
        Grid.SetColumn(detail, stacked ? 0 : 1); Grid.SetRow(detail, stacked ? 1 : 0);
        detail.Margin = stacked ? new Thickness(0, 14, 0, 0) : new Thickness(14, 0, 0, 0);
        if (header) { detail.HorizontalAlignment = stacked ? HorizontalAlignment.Left : HorizontalAlignment.Right; }
    }
    private void HeaderLayoutChanged(object sender, SizeChangedEventArgs args) { if (sender is Grid grid) { ArrangeWorkspace(grid, true); } }
    private void OpenSmartOptimize(object sender, RoutedEventArgs args) { if (Window.GetWindow(this) is MainWindow main) { main.OpenAutoMaintenance(); } }
    private void ToolChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_model is not null && ServicesTab is { IsSelected: true } && _services is null) { _services = new ServicesAutorunsView(_model); ServicesHost.Content = _services; }
        if (_model is not null && TuningTab is { IsSelected: true } && _tuning is null) { _tuning = new PerformanceTuningView(_model); TuningHost.Content = _tuning; }
        if (_model is null || UninstallerTab is null || !UninstallerTab.IsSelected || _uninstaller is not null) { return; }
        _uninstaller = new UninstallerView(_model, ConfirmCleanup); UninstallerHost.Content = _uninstaller;
    }
    internal DeepStorageView(MaintenanceViewModel model)
    {
        InitializeComponent(); _model = model; DataContext = model;
        Loaded += async (_, _) => { if (Window.GetWindow(this) is not null && _model.DeepDrives.Count == 0) { await _model.LoadDeepDrivesAsync(); } };
    }
    private async void ReadDrives(object sender, RoutedEventArgs args) => await _model.LoadDeepDrivesAsync();
    private async void ScanDrives(object sender, RoutedEventArgs args) => await _model.StartDeepAsync();
    private void CancelDeep(object sender, RoutedEventArgs args) => _model.CancelDeep();
    private async void ScanFolder(object sender, RoutedEventArgs args)
    {
        if (!_model.CanDeepStart) { return; }
        var dialog = new OpenFolderDialog { Title = "Chọn thư mục để phân tích chỉ đọc", Multiselect = false };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) { await _model.StartDeepRootsAsync([dialog.FolderName]); }
    }
    private void ShowHistory(object sender, RoutedEventArgs args) { if (Window.GetWindow(this) is MainWindow main) { main.OpenMaintenanceHistory(); } }
    private async void PreviewDeep(object sender, RoutedEventArgs args)
    {
        var plan = await _model.PreviewDeepAsync(); if (plan is null) { return; }
        if (ConfirmCleanup(plan)) { await _model.ExecuteDeepAsync(plan); }
    }
    internal bool ConfirmCleanup(CleanerPlan plan)
    {
        var owner = Window.GetWindow(this);
        var dialog = new Window { Owner = owner, Title = plan.RecoverFiles ? "Xem trước dọn phần dư · có bản sao" : "Xem trước Deep Storage · xóa vĩnh viễn", Width = Math.Min(800, owner.ActualWidth * .9), Height = Math.Min(640, owner.ActualHeight * .85), WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = System.Windows.Media.Brushes.MidnightBlue };
        var grid = new Grid { Margin = new Thickness(20) }; grid.RowDefinitions.Add(new() { Height = GridLength.Auto }); grid.RowDefinitions.Add(new()); grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var heading = new TextBlock { Text = plan.RecoverFiles ? "Lưu bản sao đã kiểm chứng trước khi dọn tệp đã chọn" : "Có thể là dữ liệu cá nhân — đọc đúng từng tệp trước khi xác nhận", Foreground = System.Windows.Media.Brushes.White, FontSize = 18, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14) }; grid.Children.Add(heading);
        var text = new TextBox { Text = plan.Preview + (plan.Skipped.Count > 0 ? "\n\nBỏ qua:\n" + string.Join('\n', plan.Skipped) : ""), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Foreground = System.Windows.Media.Brushes.LightSteelBlue, Background = System.Windows.Media.Brushes.Transparent, BorderThickness = new Thickness(0) }; Grid.SetRow(text, 1); grid.Children.Add(text);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        var cancel = new Button { Content = "Hủy", IsCancel = true, IsDefault = true, Style = (Style)FindResource("Action") };
        var execute = new Button { Content = plan.RecoverFiles ? "Sao lưu & dọn tệp" : "Xác nhận xóa vĩnh viễn", IsEnabled = plan.Targets.Count > 0, Style = (Style)FindResource("Action") };
        execute.Click += (_, _) => dialog.DialogResult = true; buttons.Children.Add(cancel); buttons.Children.Add(execute); Grid.SetRow(buttons, 2); grid.Children.Add(buttons); dialog.Content = grid;
        return dialog.ShowDialog() == true;
    }
}
