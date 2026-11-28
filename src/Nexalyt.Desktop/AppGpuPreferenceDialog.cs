using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Nexalyt.Desktop;
internal static class AppGpuPreferenceDialog
{
    internal static void Show(Window owner, FrameworkElement source)
    {
        var window = new Window { Owner = owner, Title = "GPU theo ứng dụng", Width = 640, Height = 590, MinWidth = 480, MinHeight = 440, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = new SolidColorBrush(Color.FromRgb(10, 23, 38)), Foreground = Brushes.LightSteelBlue };
        window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Nexalyt;component/Themes/Dashboard.xaml", UriKind.Relative) });
        if (source.TryFindResource(typeof(System.Windows.Controls.Primitives.ScrollBar)) is Style scrollStyle) { window.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = scrollStyle; }
        window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Nexalyt;component/Themes/ExpertOptimization.xaml", UriKind.Relative) });
        var panel = new StackPanel { Margin = new Thickness(22) };
        window.Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        panel.Children.Add(new TextBlock { Text = "GPU theo ứng dụng", FontSize = 23, Foreground = Brushes.White });
        panel.Children.Add(new TextBlock { Text = "Chỉ đổi lựa chọn của Windows cho tệp .exe đã chọn. Không chạy/sửa ứng dụng, driver hoặc tự đóng game. Cần mở lại ứng dụng để kiểm tra hiệu lực.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 14) });
        if (owner.TryFindResource("Nexalyt.MetricSelector") is Style selectorStyle) { window.Resources["Nexalyt.MetricSelector"] = selectorStyle; }
        var graphics = new Button { Content = "Cài đặt đồ họa Windows ↗" }; panel.Children.Add(graphics);
        graphics.Click += (_, _) => { try { WindowsMaintenanceTools.Open(MaintenanceTool.Graphics); } catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { ProductMessage.Show(window, "Chưa mở được Windows Graphics Settings. Không có thay đổi."); } };
        var path = new TextBox { IsReadOnly = true, MinHeight = 34, Text = "Chọn ứng dụng…" }; panel.Children.Add(path);
        var browse = new Button { Content = "Chọn tệp .exe…", Margin = new Thickness(0, 8, 0, 12) }; panel.Children.Add(browse);
        var mode = new ComboBox { ItemsSource = new[] { "Để Windows quyết định", "Tiết kiệm điện", "Hiệu năng cao" }, SelectedIndex = 0, MinHeight = 36 }; panel.Children.Add(mode);
        var apply = new Button { Content = "Xem trước thay đổi…", Margin = new Thickness(0, 10, 0, 12) }; panel.Children.Add(apply);
        panel.Children.Add(new TextBlock { Text = "Khôi phục lựa chọn đã lưu", Margin = new Thickness(0, 8, 0, 8) });
        var recovery = new ComboBox { DisplayMemberPath = "Label", MinHeight = 36 }; panel.Children.Add(recovery);
        var restore = new Button { Content = "Xem trước khôi phục…", Margin = new Thickness(0, 8, 0, 12) }; panel.Children.Add(restore);
        var status = new TextBlock { Text = "Chưa thay đổi. Định dạng Registry không được Windows công bố như API ổn định; giá trị lạ giữ nguyên, không tự đoán.", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightSkyBlue }; panel.Children.Add(status);
        foreach (var control in new Control[] { browse, apply, restore, graphics }) { if (window.TryFindResource("Action") is Style style) { control.Style = style; } }
        foreach (var control in new[] { mode, recovery }) { if (window.TryFindResource("Nexalyt.MetricSelector") is Style style) { control.Style = style; } }
        var busy = false; string? selected = null;
        void Lock(bool value) { busy = value; browse.IsEnabled = mode.IsEnabled = !value; apply.IsEnabled = !value && selected is not null; restore.IsEnabled = !value && recovery.SelectedItem is GpuPreferenceReceipt; }
        async Task Load()
        {
            try { recovery.ItemsSource = await Task.Run(() => AppGpuPreferences.Pending(MaintenanceJournal.DefaultRoot)); recovery.SelectedIndex = 0; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException or System.Text.Json.JsonException or System.Security.SecurityException or ArgumentException) { status.Text = "Chưa đọc được lịch sử có bảo vệ. Không có quyền thay đổi từ thao tác này; không sửa ACL."; }
        }
        browse.Click += (_, _) => { var picker = new Microsoft.Win32.OpenFileDialog { Filter = "Ứng dụng Windows (*.exe)|*.exe", CheckFileExists = true }; if (picker.ShowDialog(window) == true) { selected = picker.FileName; path.Text = selected; Lock(false); } };
        async Task Run(bool undo)
        {
            if (busy || !undo && selected is null || undo && recovery.SelectedItem is not GpuPreferenceReceipt) { return; }
            Lock(true);
            try
            {
                var targetMode = mode.SelectedIndex;
                var receipt = undo ? (GpuPreferenceReceipt)recovery.SelectedItem : await Task.Run(() => AppGpuPreferences.Preview(selected!, targetMode));
                var message = receipt.Path + "\n\nTrước: " + (undo ? receipt.After : receipt.Before ?? "Chưa có giá trị") + "\nSau: " + (undo ? receipt.Before ?? "Xóa đúng giá trị Nexalyt đã tạo" : receipt.After) + "\n\nGiữ nguyên các cờ khác. Lưu gốc trong nhật ký cục bộ có bảo vệ. Không phải xác nhận ứng dụng đã dùng GPU này.";
                if (ProductMessage.Show(window, message, undo ? "Khôi phục GPU ứng dụng" : "Xem trước GPU ứng dụng", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) { return; }
                var result = await Task.Run(() => AppGpuPreferences.Change(receipt, undo)); status.Text = result.Evidence;
                await Load();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException or System.Security.Cryptography.CryptographicException) { status.Text = "Chưa hoàn tất/xác minh: " + (error is IOException ? error.Message : error.GetType().Name) + ". Giữ nguyên cờ lạ, trạng thái mới hoặc mục không đủ quyền; không tự thử lại. Xem Lịch sử nếu thao tác đã bắt đầu."; }
            finally { Lock(false); }
        }
        recovery.SelectionChanged += (_, _) => { if (!busy) { Lock(false); } };
        apply.Click += async (_, _) => await Run(false); restore.Click += async (_, _) => await Run(true);
        window.Closing += (_, args) => { if (busy) { args.Cancel = true; } };
        window.Loaded += async (_, _) => { Lock(true); try { await Load(); } finally { Lock(false); } };
        UiText.AttachRoot(window);
        window.ShowDialog();
    }
}
