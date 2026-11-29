using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
namespace Nexalyt.Desktop;
public partial class SupportView : UserControl
{
    private readonly ObservableCollection<SupportAttachment> _files = [];
    private SupportPackage? _preview;
    private bool _sending, _accepted;
    private SupportIncident? _incident;
    private Action? _cancelSend;
    public SupportView()
    {
        InitializeComponent(); Attachments.ItemsSource = _files;
        ConnectionStatus.Text = UiText.Translate(SentryReportClient.Destination is null
            ? "Kênh gửi trực tuyến chưa kết nối. Bạn vẫn có thể xuất ZIP."
            : "Gửi trực tiếp · không cần tài khoản hoặc ứng dụng email.");
        Loaded += (_, _) => RefreshIncidents(); Unloaded += (_, _) => _cancelSend?.Invoke();
        SupportContact.Text = ReleaseDistribution.Contact.Publisher + " · " + ReleaseDistribution.Contact.Email;
        PreviousState.Visibility = SupportSession.Current?.PreviousInterrupted == true || SupportSession.Current?.Available != true ? Visibility.Visible : Visibility.Collapsed;
        PreviousState.Text = UiText.Translate(SupportSession.Current?.PreviousInterrupted == true
            ? "Phiên trước không ghi nhận đóng bình thường. Có thể do lỗi, mất điện hoặc bị kết thúc; chưa xác định nguyên nhân. Không tự chạy lại dọn hay sửa Windows."
            : SupportSession.Current?.Available == true ? "Nhật ký tối thiểu được lưu cục bộ. Chỉ xuất khi bạn chủ động chọn." : "Nhật ký cục bộ chưa khả dụng; bạn vẫn có thể mô tả và xuất phản hồi.");
    }
    private void Changed(object sender, RoutedEventArgs args)
    {
        _preview = null; _accepted = false;
        if (ExportButton is null) { return; }
        ExportButton.IsEnabled = false; ExportButton.Visibility = Visibility.Collapsed;
        SendButton.IsEnabled = false; SendButton.Visibility = Visibility.Collapsed;
        PreviewButton.Content = UiText.Translate("Xem & gửi"); PreviewButton.Visibility = Visibility.Visible; PreviewButton.IsEnabled = !string.IsNullOrWhiteSpace(Description.Text);
        ReportPreview.Text = ""; PackagePreviewPanel.Visibility = Visibility.Collapsed; ReviewCard.Visibility = Visibility.Collapsed;
        SendDisclosure.Text = UiText.Translate("Chưa gửi dữ liệu."); Status.Text = "";
    }
    private void RefreshIncidents()
    {
        var values = SupportSession.Current?.Incidents.Where(i => i.Disposition != "sent").Reverse().ToArray() ?? [];
        IncidentChoice.ItemsSource = values;
        IncidentPanel.Visibility = values.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_incident is not null) { IncidentChoice.SelectedItem = values.FirstOrDefault(i => i.Id == _incident.Id); }
    }
    private void IncidentSelected(object sender, SelectionChangedEventArgs args)
    { if (IncidentChoice.SelectedItem is SupportIncident incident) { PrepareIncident(incident); } }
    internal void PrepareIncident(SupportIncident incident)
    {
        _incident = incident;
        Kind.SelectedValue = "problem";
        if (string.IsNullOrWhiteSpace(Description.Text)) { Description.Text = incident.Summary + ". "; }
        IncludeDiagnostics.IsChecked = true;
        IncidentPanel.Visibility = Visibility.Visible; ClearIncidentButton.Visibility = Visibility.Visible;
        Changed(this, new RoutedEventArgs());
        PreviousState.Text = incident.Summary; PreviousState.Visibility = Visibility.Visible;
    }
    private void ClearIncident(object sender, RoutedEventArgs args)
    { _incident = null; IncidentChoice.SelectedIndex = -1; ClearIncidentButton.Visibility = Visibility.Collapsed; PreviousState.Visibility = Visibility.Collapsed; Changed(sender, args); }
    private void ResizeContent(object sender, SizeChangedEventArgs args)
    {
        if (PrivacyColumn is null) { return; }
        var compact = ActualWidth < 820;
        PrivacyColumn.Width = compact ? new GridLength(0) : new GridLength(300);
        Grid.SetColumn(PrivacyCard, compact ? 0 : 1); Grid.SetRow(PrivacyCard, compact ? 1 : 0);
        MessageCard.Margin = compact ? new Thickness(0, 0, 0, 12) : new Thickness(0, 0, 14, 0);
    }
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
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or DecoderFallbackException)
        { Changed(sender, args); Status.Text = UiText.Translate("Chưa thêm được tệp: kiểm tra định dạng, kích thước và quyền đọc. Tệp đã thêm vẫn được giữ để bạn xem."); }
    }
    private void RemoveAttachment(object sender, RoutedEventArgs args)
    { if (Attachments.SelectedItem is SupportAttachment item) { _files.Remove(item); Changed(sender, args); } }
    private void AttachmentSelected(object sender, SelectionChangedEventArgs args)
    {
        if (AttachmentImage is null) { return; }
        AttachmentImage.Source = null; AttachmentText.Text = ""; AttachmentNote.Text = "";
        RemoveAttachmentButton.Visibility = Attachments.SelectedItem is SupportAttachment ? Visibility.Visible : Visibility.Collapsed;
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
        catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException or NotSupportedException or System.IO.FileFormatException)
        { AttachmentNote.Text = UiText.Translate("Không xem trước được ảnh này. Bạn có thể bỏ tệp và chọn ảnh khác."); }
    }
    private void Preview(object sender, RoutedEventArgs args)
    {
        if (_accepted)
        { _files.Clear(); ClearIncident(sender, args); Description.Clear(); IncludeDiagnostics.IsChecked = false; Description.Focus(); return; }
        try
        {
            _preview = SupportReport.Preview((string)Kind.SelectedValue, Description.Text, IncludeDiagnostics.IsChecked == true, _files, _incident);
            using var document = JsonDocument.Parse(_preview.Manifest);
            ReviewDescription.Text = document.RootElement.GetProperty("Description").GetString();
            var detail = UiText.Translate(IncludeDiagnostics.IsChecked == true ? "Có thông tin kỹ thuật" : "Không kèm thông tin môi trường");
            ReviewSummary.Text = UiText.Translate($"{_preview.Attachments.Count} tệp đính kèm · {detail}");
            ReviewCard.Visibility = Visibility.Visible;
            ReportPreview.Text = _preview.Preview; PackagePreviewPanel.Visibility = Visibility.Visible; PackagePreviewPanel.IsExpanded = false;
            ExportButton.IsEnabled = true; ExportButton.Visibility = Visibility.Visible;
            PreviewButton.Visibility = Visibility.Collapsed; SendButton.Visibility = Visibility.Visible;
            SendButton.IsEnabled = SentryReportClient.Destination is not null;
            SendDisclosure.Text = UiText.Translate("Bấm Gửi để đồng ý gửi nội dung đã xem tới Sentry. Dịch vụ có thể thấy thông tin kết nối mạng, gồm IP.");
            Status.Text = UiText.Translate("Kiểm tra nội dung bên dưới trước khi gửi.");
            ReviewCard.BringIntoView();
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
        try { await Task.Run(() => SupportReport.ExportNew(dialog.FileName, reviewed)); Status.Text = UiText.Translate("Đã xuất và xác minh ZIP. Chưa gửi dữ liệu trực tuyến."); }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        { Status.Text = UiText.Translate("Chưa xuất được báo cáo. Chọn tên tệp mới và kiểm tra quyền ghi; không ghi đè hoặc tự xóa tệp."); }
        finally { ExportButton.IsEnabled = ReferenceEquals(_preview, reviewed); }
    }
    private async void Send(object sender, RoutedEventArgs args)
    {
        if (_sending || _accepted || _preview is not { } reviewed) { return; }
        if (Window.GetWindow(this) is MainWindow { SupportSendAllowed: false })
        { Status.Text = UiText.Translate("Chờ tác vụ bảo trì hoặc benchmark kết thúc trước khi gửi báo cáo."); return; }
        _sending = true; using var stop = new CancellationTokenSource(); _cancelSend = stop.Cancel;
        SendButton.IsEnabled = false; ExportButton.IsEnabled = false; PreviewButton.IsEnabled = false;
        EditorContent.IsEnabled = false; SendProgress.Visibility = Visibility.Visible; CancelSendButton.Visibility = Visibility.Visible;
        Status.Text = UiText.Translate("Đang gửi và chờ xác nhận từ Sentry…");
        try
        {
            var result = await SentryReportClient.SendAsync(reviewed, true, SupportSession.Current, stop.Token);
            _accepted = result.State is "Accepted" or "AcceptedNotSaved" or "AlreadyAccepted";
            Status.Text = UiText.Translate(result.State switch
            {
                "Accepted" => "Sentry đã chấp nhận báo cáo. Mã: ",
                "AlreadyAccepted" => "Báo cáo này đã được Sentry chấp nhận trước đó. Mã: ",
                "AcceptedNotSaved" => "Sentry đã chấp nhận nhưng chưa lưu được xác nhận cục bộ. Không gửi lại. Mã: ",
                "NotConfigured" => "Kênh gửi trực tuyến chưa kết nối. Bạn vẫn có thể xuất ZIP.",
                "RateLimited" => "Đã chạm giới hạn gửi hoặc Sentry đang giới hạn tiếp nhận. Giữ báo cáo và thử lại sau; không tự gửi lại.",
                "StorageUnavailable" => "Chưa lưu được trạng thái gửi an toàn. Bạn có thể xuất ZIP; không đổi quyền Windows.",
                "Busy" => "Đang có một báo cáo được gửi. Hãy chờ kết quả.",
                "Rejected" => "Sentry chưa chấp nhận yêu cầu. Giữ báo cáo hoặc xuất ZIP để gửi theo cách khác.",
                "Timeout" => "Hết thời gian chờ; chưa xác minh được Sentry đã nhận. Báo cáo vẫn được giữ để bạn gửi lại hoặc xuất ZIP.",
                "Cancelled" => "Đã dừng chờ; chưa xác minh được Sentry đã nhận. Không tự gửi lại.",
                "Offline" => "Lỗi kết nối; chưa xác minh được Sentry đã nhận. Báo cáo vẫn được giữ để gửi lại hoặc xuất ZIP.",
                _ => "Chưa xác minh được việc tiếp nhận. Kiểm tra nội dung, giữ báo cáo hoặc xuất ZIP; không báo thành công.",
            }) + (_accepted ? result.Receipt : "");
            if (_accepted && _incident is not null) { SupportSession.Current?.SetDisposition(_incident.Id, "sent"); }
        }
        finally
        {
            _sending = false; _cancelSend = null;
            EditorContent.IsEnabled = true; SendProgress.Visibility = Visibility.Collapsed; CancelSendButton.Visibility = Visibility.Collapsed;
            PreviewButton.IsEnabled = true; ExportButton.IsEnabled = _preview is not null;
            SendButton.IsEnabled = !_accepted && _preview is not null && SentryReportClient.Destination is not null;
            if (_accepted) { SendButton.Visibility = Visibility.Collapsed; PreviewButton.Visibility = Visibility.Visible; PreviewButton.Content = UiText.Translate("Báo cáo mới"); }
        }
    }
    private void CancelSend(object sender, RoutedEventArgs args) => _cancelSend?.Invoke();
}
