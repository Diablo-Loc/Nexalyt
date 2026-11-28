using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
namespace Nexalyt.Desktop;
public partial class DistributionView : UserControl
{
    private ProductRelease? _latest;
    public DistributionView()
    {
        InitializeComponent(); var contact = ReleaseDistribution.Contact;
        ContactText.Text = contact.Publisher + (contact.HasEmail ? " · " + contact.Email : " · " + UiText.Translate("Kênh hỗ trợ chưa được nhà phát triển công bố."));
        CheckButton.IsEnabled = DownloadButton.IsEnabled = contact.HasRepository; EmailButton.IsEnabled = contact.HasEmail;
        Status.Text = UiText.Translate(contact.HasRepository ? "Chỉ kết nối GitHub khi bạn bấm kiểm tra. Không tự tải hoặc cài đặt." : "Kênh phát hành chưa được công bố. Bạn vẫn có thể xuất gói báo lỗi trong Hỗ trợ & Góp ý.");
    }
    private async void Check(object sender, RoutedEventArgs args)
    {
        CheckButton.IsEnabled = false; _latest = null; NotesPanel.Visibility = Visibility.Collapsed;
        Status.Text = UiText.Translate("Đang kiểm tra bản phát hành chính thức…");
        try
        {
            _latest = await ReleaseDistribution.CheckAsync(ReleaseDistribution.Contact, CancellationToken.None);
            Status.Text = UiText.Translate(_latest is null ? "Chưa có bản phát hành chính thức khả dụng; chưa thể xác minh phiên bản mới nhất."
                : ReleaseDistribution.IsNewer(_latest.Version, ReleaseDistribution.CurrentVersion) ? "Có bản mới: {0}. Mở trang tải, đóng Nexalyt rồi chạy bộ cài để nâng cấp." : "Không có bản ổn định mới hơn trong kênh chính thức.").Replace("{0}", _latest?.Version, StringComparison.Ordinal);
            if (_latest is not null) { Notes.Text = _latest.Notes; NotesPanel.Visibility = Visibility.Visible; }
        }
        catch (Exception error) when (error is HttpRequestException or IOException or System.Text.Json.JsonException or InvalidOperationException or TaskCanceledException or ArgumentException)
        { Status.Text = UiText.Translate("Chưa kiểm tra được phiên bản: mạng, giới hạn dịch vụ hoặc thông tin phát hành chưa hợp lệ. Thử lại sau hoặc mở trang tải chính thức."); }
        finally { CheckButton.IsEnabled = ReleaseDistribution.Contact.HasRepository; }
    }
    private void Download(object sender, RoutedEventArgs args) => Open(_latest?.Page ?? ReleaseDistribution.Contact.Releases);
    private void Email(object sender, RoutedEventArgs args) => Open(ReleaseDistribution.Contact.Mail);
    private void Open(Uri? uri)
    {
        if (uri is null) { return; }
        try { ReleaseDistribution.Open(uri); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        { Status.Text = UiText.Translate("Windows chưa mở được trình duyệt hoặc ứng dụng email. Kênh liên hệ hiển thị ở trên."); }
    }
}
