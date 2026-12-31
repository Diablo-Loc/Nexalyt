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
    private SupportAttachment? _selectedAttachment;
    private SupportAttachment? _generatedLog;
    private void RemoveGeneratedLog()
    {
        if (_generatedLog is not null) { _files.Remove(_generatedLog); _generatedLog = null; }
    }
    private string? _preparedLog;
    private bool _refreshingIncidents;
    internal bool IncidentReportMode { get; set; }
    internal bool IsSending => _sending;
    internal event Action? DeliveryConfirmed;
    public SupportView()
    {
        InitializeComponent(); Attachments.ItemsSource = _files; ReviewAttachments.ItemsSource = _files;
        ConnectionStatus.Text = UiText.Translate(SentryReportClient.Destination is null
            ? "Kênh hỗ trợ trực tuyến chưa sẵn sàng. Bạn vẫn có thể lưu bản sao."
            : "Mô tả vấn đề hoặc chia sẻ ý tưởng của bạn.");
        Loaded += (_, _) => { RefreshIncidents(); RefreshDeliveries(); }; Unloaded += (_, _) => _cancelSend?.Invoke();
        SupportContact.Text = ReleaseDistribution.Contact.Publisher + " · " + ReleaseDistribution.Contact.Email;
        PreviousState.Visibility = SupportSession.Current?.PreviousInterrupted == true || SupportSession.Current?.Available != true ? Visibility.Visible : Visibility.Collapsed;
        PreviousState.Text = UiText.Translate(SupportSession.Current?.PreviousInterrupted == true
            ? "Phiên trước không ghi nhận đóng bình thường. Có thể do lỗi, mất điện hoặc bị kết thúc; chưa xác định nguyên nhân. Không tự chạy lại dọn hay sửa Windows."
            : SupportSession.Current?.Available == true ? "Nhật ký tối thiểu được lưu cục bộ. Chỉ xuất khi bạn chủ động chọn." : "Nhật ký cục bộ chưa khả dụng; bạn vẫn có thể mô tả và xuất phản hồi.");
    }
    private void RefreshDeliveries()
    {
        if (SupportSession.Current?.StorageStatus is { } failure)
        {
            PreviousState.Visibility = Visibility.Visible;
            PreviousState.Text = (AppPreferences.Current.Language == "en"
                ? "Local log unavailable. You can still export feedback."
                : "Không ghi được nhật ký cục bộ. Bạn vẫn có thể xuất phản hồi.") + " (" + failure + ")";
        }
        var session = SupportSession.Current;
        DeliveryHistory.Text = session?.Available != true ? UiText.Translate("Không đọc được nhật ký gửi. Dữ liệu cũ được giữ nguyên; bạn có thể lưu ZIP.")
            : session.Deliveries.Count == 0 ? UiText.Translate("Chưa có biên nhận gửi được lưu trên máy.")
            : string.Join(Environment.NewLine, session.Deliveries.Reverse().Select(delivery =>
                delivery.Utc.ToLocalTime().ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.CurrentCulture) + " · " +
                UiText.Translate(delivery.State switch { "accepted" => "Đã gửi", "rejected" => "Bị từ chối", _ => "Chưa xác nhận" }) + " · " + delivery.ReportId));
    }
    private void Changed(object sender, RoutedEventArgs args)
    {
        if (IncludeDiagnostics?.IsChecked != true) { RemoveGeneratedLog(); }
        _preview = null; _accepted = false;
        if (ExportButton is null) { return; }
        ReportPreview.Text = ""; Status.Text = ""; RenderPhase();
    }
    private void RenderPhase()
    {
        var reviewed = _preview is not null;
        ComposeGrid.Visibility = !reviewed && !_accepted ? Visibility.Visible : Visibility.Collapsed;
        ReviewCard.Visibility = reviewed && !_accepted ? Visibility.Visible : Visibility.Collapsed;
        CompletionCard.Visibility = _accepted ? Visibility.Visible : Visibility.Collapsed;
        PackagePreviewPanel.Visibility = reviewed ? Visibility.Visible : Visibility.Collapsed;
        ExportButton.Visibility = reviewed ? Visibility.Visible : Visibility.Collapsed; ExportButton.IsEnabled = reviewed && !_sending;
        EditButton.Visibility = reviewed && !_accepted ? Visibility.Visible : Visibility.Collapsed; EditButton.IsEnabled = !_sending;
        SendButton.Visibility = reviewed && !_accepted ? Visibility.Visible : Visibility.Collapsed;
        SendButton.IsEnabled = reviewed && !_accepted && !_sending && SentryReportClient.Destination is not null;
        PreviewButton.Visibility = (!reviewed || _accepted) && !(IncidentReportMode && _accepted) ? Visibility.Visible : Visibility.Collapsed;
        PreviewButton.Content = UiText.Translate(_accepted ? "Báo cáo mới" : "Xem trước");
        PreviewButton.IsEnabled = !_sending && (_accepted || !string.IsNullOrWhiteSpace(Description.Text));
        SendProgress.Visibility = _sending ? Visibility.Visible : Visibility.Collapsed;
        CancelSendButton.Visibility = _sending ? Visibility.Visible : Visibility.Collapsed;
        SendDisclosure.Text = _accepted ? "" : UiText.Translate(reviewed
            ? "Nội dung này sẽ gửi tới hỗ trợ Nexalyt. Hệ thống có thể ghi nhận IP kết nối."
            : "Chỉ gửi khi bạn xác nhận.");
        EditorContent.IsEnabled = !_sending;
        if (_accepted) { AttachmentPreviewPanel.Visibility = Visibility.Collapsed; }
    }
    private void RefreshIncidents()
    {
        _refreshingIncidents = true;
        try
        {
            var values = SupportSession.Current?.Incidents.Where(i => i.Disposition != "sent").Reverse().ToArray() ?? [];
            IncidentChoice.ItemsSource = values;
            IncidentPanel.Visibility = values.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_incident is not null) { IncidentChoice.SelectedItem = values.FirstOrDefault(i => i.Id == _incident.Id); }
        }
        finally { _refreshingIncidents = false; }
    }
    private void IncidentSelected(object sender, SelectionChangedEventArgs args)
    { if (!_refreshingIncidents && IncidentChoice.SelectedItem is SupportIncident incident) { PrepareIncident(incident); } }
    internal void PrepareIncident(SupportIncident incident, bool readyToSend = false)
    {
        RemoveGeneratedLog();
        var autoDescription = _incident is not null && Description.Text.Trim() == _incident.Summary;
        _incident = incident;
        _preparedLog = null;
        Kind.SelectedValue = "problem";
        if (autoDescription || string.IsNullOrWhiteSpace(Description.Text)) { Description.Text = incident.Summary; }
        IncludeDiagnostics.IsChecked = true;
        IncidentPanel.Visibility = Visibility.Visible; ClearIncidentButton.Visibility = Visibility.Visible;
        Changed(this, new RoutedEventArgs());
        PreviousState.Text = incident.SavedLabel; PreviousState.Visibility = Visibility.Visible;
        if (readyToSend)
        {
            _files.Clear(); _generatedLog = SupportReport.IncidentLog(incident, 1); _files.Add(_generatedLog);
            Description.Text = incident.Summary;
            Preview(this, new RoutedEventArgs());
        }
    }
    private void ClearIncident(object sender, RoutedEventArgs args)
    { RemoveGeneratedLog(); _incident = null; _preparedLog = null; IncidentChoice.SelectedIndex = -1; ClearIncidentButton.Visibility = Visibility.Collapsed; PreviousState.Visibility = Visibility.Collapsed; Changed(sender, args); }
    private void EditReport(object sender, RoutedEventArgs args) { Changed(sender, args); SupportScroll.ScrollToTop(); Description.Focus(); }
    private void AddAttachment(object sender, RoutedEventArgs args)
    {
        var dialog = new OpenFileDialog { Title = UiText.Translate("Chọn ảnh hoặc log"), Multiselect = true, Filter = "Images and UTF-8 logs|*.png;*.jpg;*.jpeg;*.txt;*.log",
            ClientGuid = new Guid("abda5f31-f5a4-4734-bd5f-8f8a13cc1d7a") };
        try
        {
            _preparedLog ??= SupportReport.PrepareLocalLog(AppPreferences.DirectoryPath, _incident);
            dialog.InitialDirectory = Path.GetDirectoryName(_preparedLog); dialog.FileName = _preparedLog;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        { Status.Text = UiText.Translate("Chưa chuẩn bị được nhật ký. Bạn vẫn có thể chọn tệp khác hoặc gửi mô tả."); }
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) { return; }
        try
        {
            foreach (var path in dialog.FileNames)
            {
                var slot = Enumerable.Range(1, SupportReport.MaximumAttachments).FirstOrDefault(i => !_files.Any(f => f.Alias.StartsWith("attachment-" + i.ToString("00", System.Globalization.CultureInfo.InvariantCulture) + ".", StringComparison.Ordinal)));
                var added = SupportReport.Attach(path, slot);
                if (_files.Sum(f => (long)f.Bytes.Length) + added.Bytes.Length > SupportReport.MaximumTotalBytes) { throw new InvalidDataException("AttachmentTotalLimit"); }
                _files.Add(added);
                Attachments.SelectedItem = added;
            }
            Status.Text = ""; Changed(sender, args);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or DecoderFallbackException)
        { Changed(sender, args); Status.Text = UiText.Translate("Chưa thêm được tệp: kiểm tra định dạng, kích thước và quyền đọc. Tệp đã thêm vẫn được giữ để bạn xem."); }
    }
    private void RemoveAttachment(object sender, RoutedEventArgs args)
    { if (_selectedAttachment is { } item) { _files.Remove(item); _selectedAttachment = null; Changed(sender, args); } }
    private void AttachmentSelected(object sender, SelectionChangedEventArgs args)
    {
        if (AttachmentImage is null) { return; }
        AttachmentImage.Source = null; AttachmentText.Text = ""; AttachmentNote.Text = "";
        _selectedAttachment = (sender as ListBox)?.SelectedItem as SupportAttachment;
        RemoveAttachmentButton.Visibility = _selectedAttachment is not null ? Visibility.Visible : Visibility.Collapsed;
        AttachmentPreviewPanel.Visibility = _selectedAttachment is not null ? Visibility.Visible : Visibility.Collapsed;
        if (_selectedAttachment is not { } item) { return; }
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
            var detail = UiText.Translate(IncludeDiagnostics.IsChecked == true ? "Thông tin kỹ thuật bổ sung: Bật" : "Thông tin kỹ thuật bổ sung: Tắt");
            ReviewSummary.Text = UiText.Translate($"{_preview.Attachments.Count} tệp đính kèm · {detail}");
            if (IncludeDiagnostics.IsChecked == true && _incident is { } saved)
            {
                ReviewSummary.Text = UiText.Translate("Sự cố đã lưu") + " · " + saved.Origin + Environment.NewLine + ReviewSummary.Text;
            }
            ReviewCard.Visibility = Visibility.Visible;
            ReportPreview.Text = SupportReport.Describe(_preview); PackagePreviewPanel.IsExpanded = false;
            Status.Text = ""; RenderPhase(); SupportScroll.ScrollToTop();
        }
        catch (ArgumentException) { Status.Text = UiText.Translate("Nhập mô tả trước khi xem báo cáo; kiểm tra giới hạn tệp đính kèm."); }
    }
    private async void Export(object sender, RoutedEventArgs args)
    {
        if (_preview is not { } reviewed) { return; }
        var dialog = new SaveFileDialog { Title = UiText.Translate("Xuất gói báo cáo"), Filter = "ZIP report (*.zip)|*.zip", DefaultExt = ".zip",
            ClientGuid = new Guid("ee57c6f6-9cca-4e2f-b888-70f0bf254c58"), InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            FileName = "Nexalyt-report-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture), OverwritePrompt = true };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) { return; }
        ExportButton.IsEnabled = false;
        try { await Task.Run(() => SupportReport.ExportNew(dialog.FileName, reviewed)); Status.Text = UiText.Translate("Đã lưu và xác minh bản sao ZIP."); }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        { Status.Text = UiText.Translate("Chưa xuất được báo cáo. Chọn tên tệp mới và kiểm tra quyền ghi; không ghi đè hoặc tự xóa tệp."); }
        finally { ExportButton.IsEnabled = ReferenceEquals(_preview, reviewed); }
    }
    private async void Send(object sender, RoutedEventArgs args)
    {
        if (_sending || _accepted || _preview is not { } reviewed) { return; }
        if (Window.GetWindow(this) is MainWindow { SupportSendAllowed: false } or { Owner: MainWindow { SupportSendAllowed: false } })
        { Status.Text = UiText.Translate("Chờ tác vụ bảo trì hoặc benchmark kết thúc trước khi gửi báo cáo."); return; }
        _sending = true; using var stop = new CancellationTokenSource(); _cancelSend = stop.Cancel;
        RenderPhase(); Status.Text = UiText.Translate("Đang gửi báo cáo…");
        try
        {
            var result = await SentryReportClient.SendAsync(reviewed, true, SupportSession.Current, stop.Token);
            PresentDeliveryResult(result);
            if (_accepted && _incident is not null) { SupportSession.Current?.SetDisposition(_incident.Id, "sent"); }
            if (_accepted) { DeliveryConfirmed?.Invoke(); }
        }
        finally
        {
            _sending = false; _cancelSend = null;
            RenderPhase(); SupportScroll.ScrollToTop();
        }
    }
    internal void PresentDeliveryResult(SupportSendResult result)
    {
        if (_preview is null) { return; }
        if (result.State is "Accepted" or "AcceptedNotSaved" or "AlreadyAccepted" &&
            (!Guid.TryParseExact(result.Receipt, "N", out var receipt) || receipt == Guid.Empty)) { result = new("Unverified"); }
        _accepted = result.State is "Accepted" or "AcceptedNotSaved" or "AlreadyAccepted";
        Status.Text = UiText.Translate(result.State switch
        {
            "Accepted" or "AlreadyAccepted" or "AcceptedNotSaved" => "",
            "NotConfigured" => "Kênh hỗ trợ trực tuyến chưa sẵn sàng. Bạn vẫn có thể lưu bản sao.",
            "RateLimited" => "Đã đạt giới hạn gửi. Vui lòng thử sau hoặc lưu bản sao.",
            "StorageUnavailable" => "Chưa lưu được nhật ký gửi an toàn. Hãy lưu bản sao để giữ báo cáo.",
            "Busy" => "Đang có một báo cáo được gửi. Hãy chờ kết quả.",
            "Rejected" => "Chưa gửi được báo cáo. Máy chủ từ chối tiếp nhận; bạn có thể lưu bản sao.",
            "Timeout" => "Hết thời gian chờ. Chưa xác nhận báo cáo đã đến nơi; không tự gửi lại.",
            "Cancelled" => "Đã dừng chờ. Chưa xác nhận báo cáo đã đến nơi; không tự gửi lại.",
            "Offline" => "Không kết nối được. Chưa xác nhận báo cáo đã đến nơi; hãy thử sau hoặc lưu bản sao.",
            _ => "Chưa xác nhận báo cáo đã đến nơi. Hãy giữ bản sao hoặc thử lại sau.",
        });
        if (_accepted)
        {
            ReceiptText.Text = result.Receipt;
            CompletionNote.Text = UiText.Translate(result.State == "AcceptedNotSaved"
                ? "Hệ thống đã nhận báo cáo, nhưng chưa lưu được biên nhận trên máy. Không cần gửi lại."
                : result.State == "AlreadyAccepted" ? "Báo cáo này đã được tiếp nhận trước đó. Không gửi thêm bản trùng."
                : "Cảm ơn bạn. Hệ thống đã xác nhận tiếp nhận báo cáo.");
        }
        RenderPhase();
        RefreshDeliveries();
    }
    private void CopyReceipt(object sender, RoutedEventArgs args)
    {
        if (!_accepted || string.IsNullOrEmpty(ReceiptText.Text)) { return; }
        try { Clipboard.SetText(ReceiptText.Text); Status.Text = UiText.Translate("Đã sao chép mã báo cáo."); }
        catch (System.Runtime.InteropServices.ExternalException) { Status.Text = UiText.Translate("Chưa sao chép được mã. Bạn có thể chọn và sao chép trực tiếp."); }
    }
    private void CancelSend(object sender, RoutedEventArgs args) => _cancelSend?.Invoke();
}
