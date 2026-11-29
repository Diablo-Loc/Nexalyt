using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Nexalyt.Desktop;

internal enum SupportPromptChoice { Later, Review, Decline }
internal sealed class SupportPrompt : Window
{
    internal SupportPromptChoice Choice { get; private set; }
    internal SupportPrompt(Window owner, SupportIncident incident)
    {
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Nexalyt;component/Themes/Dashboard.xaml", UriKind.Relative) });
        Owner = owner; Icon = owner.Icon; Title = UiText.Translate("Báo lỗi Nexalyt"); Width = 500; MinWidth = 380;
        MaxWidth = SystemParameters.WorkArea.Width - 32; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize;
        MaxHeight = SystemParameters.WorkArea.Height - 32;
        ShowInTaskbar = false; Background = (Brush)FindResource("Nexalyt.SurfaceBrush");
        Foreground = (Brush)FindResource("Nexalyt.TextBrush");
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = incident.Summary, FontSize = 21, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(new TextBlock { Text = UiText.Translate(incident.Category == "previous-interrupted"
            ? "Lần trước chưa ghi nhận đóng bình thường; có thể do lỗi, mất điện hoặc bị kết thúc. Bạn có thể xem và gửi báo cáo để giúp cải thiện Nexalyt."
            : "Thông tin kỹ thuật tối thiểu đã được lưu trên máy. Bạn có muốn xem và gửi báo cáo để giúp sửa lỗi?"),
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 16) });
        body.Children.Add(new TextBlock { Text = UiText.Translate("Chưa gửi dữ liệu. Không tự chụp màn hình hoặc thu thập tài liệu."),
            TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("Nexalyt.MutedBrush"), Margin = new Thickness(0, 0, 0, 18) });
        var buttons = new WrapPanel();
        AddButton(buttons, this, "Xem & gửi báo lỗi", SupportPromptChoice.Review, true);
        AddButton(buttons, this, "Để sau", SupportPromptChoice.Later, false);
        AddButton(buttons, this, "Không gửi", SupportPromptChoice.Decline, false);
        body.Children.Add(buttons); Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }
    private void AddButton(Panel buttons, Window owner, string text, SupportPromptChoice choice, bool primary)
    {
        var button = new Button { Content = UiText.Translate(text), Margin = new Thickness(0, 0, 8, 8), MinHeight = 40,
            Style = (Style)owner.FindResource(primary ? "Nexalyt.PrimaryButton" : "Nexalyt.ActionButton") };
        button.Click += (_, _) => { Choice = choice; DialogResult = true; }; buttons.Children.Add(button);
    }
}
