using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Nexalyt.Desktop;
internal enum ProductCloseChoice { Wait, StopAndClose }
internal static class ProductMessage
{
    internal static Window CreateCloseDialog(Window? owner)
    {
        var window = new Window
        {
            Owner = owner, Title = UiText.Translate("Đóng Nexalyt"), Width = 500, MinWidth = 320,
            SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
            Background = new SolidColorBrush(Color.FromRgb(10, 18, 29)), Foreground = Brushes.LightSteelBlue
        };
        window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Nexalyt;component/Themes/Dashboard.xaml", UriKind.Relative) });
        var panel = new StackPanel { Margin = new Thickness(24) };
        window.Content = panel;
        panel.Children.Add(new TextBlock { Text = UiText.Translate("Đóng ứng dụng"), FontSize = 22, Foreground = Brushes.White });
        panel.Children.Add(new TextBlock { Text = UiText.Translate("Chọn cách xử lý công việc đang chạy."), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 16) });
        var choice = new ComboBox
        {
            Name = "CloseMode", ItemsSource = new[] { UiText.Translate("Chờ tác vụ hoàn tất"), UiText.Translate("Dừng tác vụ và đóng tất cả") },
            SelectedIndex = 0, MinHeight = 40, Style = (Style)window.FindResource("Nexalyt.MetricSelector")
        };
        System.Windows.Automation.AutomationProperties.SetName(choice, UiText.Translate("Cách đóng ứng dụng"));
        panel.Children.Add(choice);
        var description = new TextBlock { Name = "CloseDescription", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 12) };
        panel.Children.Add(description);
        panel.Children.Add(new TextBlock
        {
            Text = UiText.Translate("Dữ liệu trong bộ nhớ chưa lưu sẽ mất khi thoát. Các thay đổi đã áp dụng không tự hoàn tác."),
            TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightSlateGray, Margin = new Thickness(0, 0, 0, 18)
        });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = UiText.Translate("Hủy"), IsCancel = true, MinWidth = 88, Margin = new Thickness(0, 0, 8, 0), Style = (Style)window.FindResource("Nexalyt.ActionButton") };
        var confirm = new Button { Name = "ConfirmClose", IsDefault = true, MinWidth = 124, Style = (Style)window.FindResource("Nexalyt.PrimaryButton") };
        void Update()
        {
            var stop = choice.SelectedIndex == 1;
            window.Tag = stop ? ProductCloseChoice.StopAndClose : ProductCloseChoice.Wait;
            description.Text = UiText.Translate(stop
                ? "Bỏ hàng đợi, yêu cầu dừng tác vụ và đóng Nexalyt cùng WinUtil. Việc đã chạy có thể chưa hoàn tất. Công cụ sửa Windows hoặc trình cài đặt chưa thể ngắt vẫn cần kết thúc an toàn."
                : "Giữ công việc đang chạy. Nexalyt và WinUtil sẽ tự đóng sau khi hoàn tất; bạn có thể chọn Giữ app mở trong lúc chờ.");
            confirm.Content = UiText.Translate(stop ? "Dừng và đóng" : "Chờ và đóng");
        }
        choice.SelectionChanged += (_, _) => Update();
        confirm.Click += (_, _) => window.DialogResult = true;
        cancel.Click += (_, _) => window.DialogResult = false;
        actions.Children.Add(cancel); actions.Children.Add(confirm); panel.Children.Add(actions);
        Update();
        return window;
    }

    internal static ProductCloseChoice? ChooseClose(Window owner)
    {
        var window = CreateCloseDialog(owner);
        return window.ShowDialog() == true ? (ProductCloseChoice)window.Tag : null;
    }
    internal static MessageBoxResult Show(Window owner, string message, string title = "Nexalyt", MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage image = MessageBoxImage.None, MessageBoxResult defaultResult = MessageBoxResult.None)
    {
        if (image == MessageBoxImage.Error && title != "Lỗi ứng dụng") { SupportSession.Current?.Capture("operation-error"); }
        return MessageBox.Show(owner, UiText.Translate(message), UiText.Translate(title), buttons, image, defaultResult);
    }
    internal static MessageBoxResult Show(string message, string title = "Nexalyt", MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage image = MessageBoxImage.None, MessageBoxResult defaultResult = MessageBoxResult.None)
    {
        if (image == MessageBoxImage.Error && title != "Lỗi ứng dụng") { SupportSession.Current?.Capture("operation-error"); }
        return MessageBox.Show(UiText.Translate(message), UiText.Translate(title), buttons, image, defaultResult);
    }
}
