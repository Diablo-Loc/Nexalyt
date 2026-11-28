using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
namespace Nexalyt.Desktop;
public partial class SupportView : UserControl
{
    private readonly ObservableCollection<SupportAttachment> _files = [];
    private SupportPackage? _preview;
    private bool _exported;
    public SupportView()
    {
        InitializeComponent(); Attachments.ItemsSource = _files;
        SupportContact.Text = ReleaseDistribution.Contact.Publisher + " · " + ReleaseDistribution.Contact.Email;
        PreviousState.Visibility = SupportSession.Current?.PreviousInterrupted == true || SupportSession.Current?.Available != true ? Visibility.Visible : Visibility.Collapsed;
        PreviousState.Text = UiText.Translate(SupportSession.Current?.PreviousInterrupted == true
            ? "Phiên trước không ghi nhận đóng bình thường. Có thể do lỗi, mất điện hoặc bị kết thúc; chưa xác định nguyên nhân. Không tự chạy lại dọn hay sửa Windows."
            : SupportSession.Current?.Available == true ? "Nhật ký tối thiểu được lưu cục bộ. Chỉ xuất khi bạn chủ động chọn." : "Nhật ký cục bộ chưa khả dụng; bạn vẫn có thể mô tả và xuất phản hồi.");
    }
    private void Changed(object sender, RoutedEventArgs args)
    { _preview = null; _exported = false; if (ExportButton is not null) { ExportButton.IsEnabled = false; EmailButton.IsEnabled = false; ReportPreview.Text = ""; PackagePreviewPanel.Visibility = Visibility.Collapsed; } }
    private void AddAttachment(object sender, RoutedEventArgs args)
    {
        var dialog = new OpenFileDialog { Title = UiText.Translate("Chọn ảnh hoặc log"), Multiselect = true, Filter = "Images and UTF-8 logs|*.png;*.jpg;*.jpeg;*.txt;*.log" };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) { return; }
        try
        {
            foreach (var path in dialog.FileNames)
            {
                var slot = Enumerable.Range(1, SupportReport.MaximumAttachments).FirstOrDefault(i => !_files.Any(f => f.Alias.StartsWith("attachment-" + i.ToString("00", System.Globalization.CultureInfo.InvariantCulture) + ".", StringComparison.Ordinal)));
                var added = SupportReport.Attach(path, slot);
                if (_files.Sum(f => (long)f.Bytes.Length) + added.Bytes.Length > SupportReport.MaximumTotalBytes) { throw new InvalidDataException("AttachmentTotalLimit"); }
                _files.Add(added);
            }
            Status.Text = ""; Changed(sender, args);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or DecoderFallbackException)
        { Changed(sender, args); Status.Text = UiText.Translate("Chưa thêm được tệp: kiểm tra định dạng, kích thước và quyền đọc. Tệp đã thêm vẫn được giữ để bạn xem."); }
    }
    private void RemoveAttachment(object sender, RoutedEventArgs args)
    { if (Attachments.SelectedItem is SupportAttachment item) { _files.Remove(item); Changed(sender, args); } }
    private void AttachmentSelected(object sender, SelectionChangedEventArgs args)
    {
        if (AttachmentImage is null) { return; }
        AttachmentImage.Source = null; AttachmentText.Text = ""; AttachmentNote.Text = "";
        AttachmentPreviewPanel.Visibility = Attachments.SelectedItem is SupportAttachment ? Visibility.Visible : Visibility.Collapsed;
        if (Attachments.SelectedItem is not SupportAttachment item) { return; }
        if (Path.GetExtension(item.Alias) is ".txt" or ".log") { AttachmentText.Text = Encoding.UTF8.GetString(item.Bytes); return; }
        try
        {
            using var bytes = new MemoryStream(item.Bytes, false);
            var decoder = System.Windows.Media.Imaging.BitmapDecoder.Create(bytes, System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat, System.Windows.Media.Imaging.BitmapCacheOption.None);
            var frame = decoder.Frames[0];
            if ((long)frame.PixelWidth * frame.PixelHeight > 20_000_000) { throw new InvalidDataException("ImagePixelLimit"); }
            var width = Math.Max(1, Math.Min(frame.PixelWidth, Math.Min(640, (int)Math.Sqrt(1_000_000d * frame.PixelWidth / frame.PixelHeight))));
            bytes.Position = 0;
            var image = new System.Windows.Media.Imaging.BitmapImage(); image.BeginInit();
            image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; image.DecodePixelWidth = width; image.StreamSource = bytes;
            image.EndInit(); image.Freeze(); AttachmentImage.Source = image;
            AttachmentNote.Text = UiText.Translate("Ảnh gốc do bạn chọn. Kiểm tra thông tin riêng trước khi xuất; ứng dụng không tự xóa chữ trong ảnh.");
        }
        catch (Exception error) when (error is IOException or ArgumentException or NotSupportedException or System.IO.FileFormatException)
        { AttachmentNote.Text = UiText.Translate("Không xem trước được ảnh này. Bạn có thể bỏ tệp và chọn ảnh khác."); }
    }
    private void Preview(object sender, RoutedEventArgs args)
    {
        try
        {
            _preview = SupportReport.Preview((string)Kind.SelectedValue, Description.Text, IncludeDiagnostics.IsChecked == true, _files);
            ReportPreview.Text = _preview.Preview; PackagePreviewPanel.Visibility = Visibility.Visible; ExportButton.IsEnabled = true;
            Status.Text = UiText.Translate("Báo cáo đã được chuẩn bị, chưa gửi đi đâu. Kiểm tra mô tả, ảnh và thông tin trước khi xuất.");
        }
        catch (ArgumentException) { Status.Text = UiText.Translate("Nhập mô tả trước khi xem báo cáo; kiểm tra giới hạn tệp đính kèm."); }
    }
    private async void Export(object sender, RoutedEventArgs args)
    {
        if (_preview is not { } reviewed) { return; }
        var dialog = new SaveFileDialog { Title = UiText.Translate("Xuất gói báo cáo"), Filter = "ZIP report (*.zip)|*.zip", DefaultExt = ".zip",
            FileName = "Nexalyt-report-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture), OverwritePrompt = true };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) { return; }
        ExportButton.IsEnabled = false;
        try { await Task.Run(() => SupportReport.ExportNew(dialog.FileName, reviewed)); _exported = ReferenceEquals(_preview, reviewed); EmailButton.IsEnabled = _exported && ReleaseDistribution.Contact.HasEmail; Status.Text = UiText.Translate("Đã xuất và xác minh gói báo cáo. Mở email hỗ trợ, tự đính kèm ZIP vừa lưu và kiểm tra trước khi gửi. Nexalyt chưa gửi dữ liệu."); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        { Status.Text = UiText.Translate("Chưa xuất được báo cáo. Chọn tên tệp mới và kiểm tra quyền ghi; không ghi đè hoặc tự xóa tệp."); }
        finally { ExportButton.IsEnabled = ReferenceEquals(_preview, reviewed); }
    }
    private void OpenEmail(object sender, RoutedEventArgs args)
    {
        if (!_exported || ReleaseDistribution.Contact.Mail is not { } mail) { return; }
        try { ReleaseDistribution.Open(mail); Status.Text = UiText.Translate("Đã yêu cầu Windows mở email. Hãy đính kèm gói ZIP vừa xuất và tự bấm Gửi; Nexalyt không xác nhận email đã được nhận."); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        { Status.Text = UiText.Translate("Windows chưa mở được ứng dụng email. Bạn có thể tự gửi gói ZIP tới: ") + ReleaseDistribution.Contact.Email; }
    }
}
