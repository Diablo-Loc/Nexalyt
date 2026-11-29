using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Nexalyt.Desktop;

internal enum SupportPromptChoice { Later, Review, Decline, Sent }
internal sealed class SupportPrompt : Window
{
    internal SupportPromptChoice Choice { get; private set; }
    internal SupportPrompt(Window owner, SupportIncident incident)
    {
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Nexalyt;component/Themes/Dashboard.xaml", UriKind.Relative) });
        Owner = owner; Icon = owner.Icon; Title = UiText.Translate("Báo lỗi Nexalyt"); Width = 660; MinWidth = 380;
        MaxWidth = SystemParameters.WorkArea.Width - 32; Height = Math.Min(690, SystemParameters.WorkArea.Height - 32);
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.CanResize;
        MaxHeight = SystemParameters.WorkArea.Height - 32;
        ShowInTaskbar = false; Background = (Brush)FindResource("Nexalyt.SurfaceBrush");
        Foreground = (Brush)FindResource("Nexalyt.TextBrush");
        var body = new Grid { Margin = new Thickness(14) };
        body.RowDefinitions.Add(new RowDefinition()); body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var report = new SupportView { IncidentReportMode = true };
        report.PrepareIncident(incident, readyToSend: true);
        ((TextBlock)report.FindName("ConnectionStatus")).Text = UiText.Translate(incident.Category == "previous-interrupted"
            ? "Phiên trước kết thúc bất thường; chưa xác định nguyên nhân. Nhật ký đã sẵn sàng để bạn xem và gửi."
            : "Đã chuẩn bị lỗi và nhật ký đã lọc. Bấm Gửi báo cáo nếu bạn đồng ý.");
        report.DeliveryConfirmed += () => Choice = SupportPromptChoice.Sent;
        body.Children.Add(report);
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(10, 12, 0, 0) };
        AddButton(buttons, this, "Để sau", SupportPromptChoice.Later, false);
        AddButton(buttons, this, "Không gửi", SupportPromptChoice.Decline, false);
        report.DeliveryConfirmed += () => buttons.Visibility = Visibility.Collapsed;
        Closing += (_, args) => { if (report.IsSending) { args.Cancel = true; } };
        Grid.SetRow(buttons, 1); body.Children.Add(buttons);
        Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        UiText.AttachRoot(this);
    }
    private void AddButton(Panel buttons, Window owner, string text, SupportPromptChoice choice, bool primary)
    {
        var button = new Button { Content = UiText.Translate(text), Margin = new Thickness(0, 0, 8, 8), MinHeight = 40,
            Style = (Style)owner.FindResource(primary ? "Nexalyt.PrimaryButton" : "Nexalyt.ActionButton") };
        button.Click += (_, _) =>
        {
            if (Content is ScrollViewer { Content: Grid grid } && grid.Children.OfType<SupportView>().Any(report => report.IsSending)) { return; }
            Choice = choice; DialogResult = true;
        };
        buttons.Children.Add(button);
    }
}
