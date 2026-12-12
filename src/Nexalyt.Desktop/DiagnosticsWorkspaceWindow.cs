using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Nexalyt.Desktop;

internal sealed class DiagnosticsWorkspaceWindow : Window
{
    private readonly DiagnosticsViewModel _model;
    private readonly Func<Func<Task>, Task> _run;
    private readonly DataGrid _list = new() { AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false, EnableRowVirtualization = true, EnableColumnVirtualization = true, RowHeight = 36, HeadersVisibility = DataGridHeadersVisibility.Column };
    private readonly TextBox _details = new() { IsReadOnly = true, IsUndoEnabled = false, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = Brushes.Transparent, Foreground = Brushes.LightSteelBlue, BorderThickness = new Thickness(0), Padding = new Thickness(12) };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), Foreground = Brushes.LightSteelBlue };
    private readonly WrapPanel _actions = new();
    private bool _busy;
    internal DiagnosticsWorkspaceWindow(DiagnosticsViewModel model, Func<Func<Task>, Task> run)
    {
        _model = model; _run = run; Title = "Nexalyt · Chẩn đoán sâu"; Width = 960; Height = 700; MinWidth = 540; MinHeight = 400;
        MaxHeight = SystemParameters.WorkArea.Height; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(10, 19, 31)); Foreground = Brushes.AliceBlue; FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
        DiagnosticsDialogTheme.Apply(this);
        _list.Style = (Style)FindResource("Nexalyt.Table");
        var root = new Grid { MinHeight = 540 };
        Content = new ScrollViewer { Margin = new Thickness(20), Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        root.SetBinding(HeightProperty, new System.Windows.Data.Binding("ViewportHeight") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(ScrollViewer), 1) });
        foreach (var height in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), new GridLength(160), GridLength.Auto }) { root.RowDefinitions.Add(new RowDefinition { Height = height }); }
        root.Children.Add(new TextBlock { Text = "Chẩn đoán sâu", FontSize = 23, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) });
        Grid.SetRow(_actions, 1); root.Children.Add(_actions);
        Add("Thu thập Windows", async () => { await model.InspectDeepAsync(); await model.ReadEventsAsync(new(model.SelectedLogDays, 500, true)); ShowChecks(); _status.Text = "Đã thu thập; xem trạng thái và bằng chứng từng nguồn. Nguồn thiếu không được coi là đạt."; });
        Add("Nhật ký quanh lần đo", async () => { await model.ReadEventsAsync(new(1, 500, true)); ShowChecks(); _status.Text = "Đã đọc lại nhật ký; mốc ETW được đối chiếu trong trang Độ trễ hệ thống. Không có bản ghi không loại trừ lỗi ngoài bộ lọc."; });
        Add("Dump / WinDbg…", async () =>
        { var file = new Microsoft.Win32.OpenFileDialog { Filter = "Crash evidence|*.dmp;*.txt", Multiselect = false }; if (file.ShowDialog(this) == true) { model.AddDeepCheck(await DiagnosticCrash.OpenAsync(file.FileName, CancellationToken.None)); ShowChecks(); } });
        Add("WPA / LatencyMon…", async () =>
        {
            if (model.Snapshot().Latency is not { } report) { _status.Text = "Đo hoặc mở báo cáo có ETW trước khi đối chiếu."; return; }
            var file = new Microsoft.Win32.OpenFileDialog { Filter = "Reference export|*.txt;*.csv", Multiselect = false };
            if (file.ShowDialog(this) == true) { model.AddDeepCheck(await DiagnosticReferences.OpenAsync(file.FileName, report, CancellationToken.None)); ShowChecks(); }
        });
        Add("SFC / DISM chỉ kiểm tra", async () =>
        {
            if (ProductMessage.Show(this, "Quét ảnh Windows và tệp được bảo vệ bằng công cụ Microsoft. Không yêu cầu sửa hay dọn. Có UAC, có thể mất nhiều phút; Dừng chỉ ngăn bước kế tiếp, không buộc dừng servicing. Tiếp tục?", "Kiểm tra tính toàn vẹn", MessageBoxButton.YesNo, MessageBoxImage.Information, MessageBoxResult.No) != MessageBoxResult.Yes) { return; }
            await model.VerifyIntegrityAsync(new Progress<string>(text => _status.Text = text)); ShowChecks(); _status.Text = "Đã kết thúc kiểm tra; xem kết quả SFC/DISM và phần chưa hoàn tất. Chưa yêu cầu sửa Windows.";
        });
        Add("Lưu báo cáo…", async () =>
        { var file = new Microsoft.Win32.SaveFileDialog { Filter = "Nexalyt diagnostics|*.nxdiag", DefaultExt = ".nxdiag", FileName = "Nexalyt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture), OverwritePrompt = false }; if (file.ShowDialog(this) == true) { await DiagnosticsReports.SaveNewAsync(file.FileName, model.Snapshot(), CancellationToken.None); _status.Text = "Đã lưu báo cáo. Không chứa dump, đường dẫn bộ nhớ hoặc key Gemini; tệp vẫn có tên tiến trình/module và thời điểm — xem trước khi chia sẻ."; } });
        Add("Mở báo cáo…", async () =>
        { var file = ReportDialog(); if (file.ShowDialog(this) == true) { model.OpenReport(await DiagnosticsReports.OpenAsync(file.FileName, CancellationToken.None)); ShowChecks(); _status.Text = "Đang xem báo cáo từ tệp; không phải lần đo mới. Checksum không xác thực tác giả."; } });
        Add("So với báo cáo…", async () =>
        { var file = ReportDialog(); if (file.ShowDialog(this) == true) { _details.Text = DiagnosticsReports.Compare(await DiagnosticsReports.OpenAsync(file.FileName, CancellationToken.None), model.Snapshot()); } });
        var cancel = new Button { Content = "Dừng", Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 0, 7, 10) }; cancel.Click += (_, _) => model.CancelRead(); _actions.Children.Add(cancel);
        _list.Columns.Add(new DataGridTextColumn { Header = "Nhóm", Binding = new System.Windows.Data.Binding("Group"), Width = new DataGridLength(150) });
        _list.Columns.Add(new DataGridTextColumn { Header = "Bằng chứng", Binding = new System.Windows.Data.Binding("Title"), Width = new DataGridLength(1, DataGridLengthUnitType.Star), MinWidth = 180 });
        _list.Columns.Add(new DataGridTextColumn { Header = "Trạng thái", Binding = new System.Windows.Data.Binding("StateLabel"), Width = new DataGridLength(110) });
        _list.Background = new SolidColorBrush(Color.FromRgb(16, 31, 46)); _list.Foreground = Brushes.AliceBlue; _list.RowBackground = _list.Background; _list.AlternatingRowBackground = new SolidColorBrush(Color.FromRgb(22, 42, 59));
        _list.SelectionChanged += (_, _) => { if (_list.SelectedItem is DiagnosticCheck c) { _details.Text = $"{c.Title}\n{c.Evidence}\n\nĐộ chắc chắn: {c.Confidence}\nNên làm: {c.NextStep}\nKiểm chứng: {c.Verify}\n\nNguồn: {c.Source} · {c.At.ToLocalTime():dd/MM HH:mm:ss}"; } };
        Grid.SetRow(_list, 2); root.Children.Add(_list); Grid.SetRow(_details, 3); root.Children.Add(_details); Grid.SetRow(_status, 4); root.Children.Add(_status);
        Closing += (_, e) => { if (_busy) { e.Cancel = true; model.CancelRead(); _status.Text = "Đang dừng và chờ tác vụ sở hữu kết thúc. Với servicing, chờ công cụ đang chạy hoàn tất."; } };
        ShowChecks(); _status.Text = "Chỉ chạy nhóm bạn chọn. Dữ liệu được giữ trong RAM đến khi lưu; không tự sửa Windows hoặc gửi Google.";
    }
    private static Microsoft.Win32.OpenFileDialog ReportDialog() => new() { Filter = "Nexalyt diagnostics|*.nxdiag", Multiselect = false };
    private void Add(string title, Func<Task> operation)
    {
        var button = new Button { Content = title, Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 0, 7, 10) }; _actions.Children.Add(button);
        button.Click += async (_, _) =>
        {
            if (_busy || !_model.CanRead) { return; } _busy = true;
            foreach (var other in _actions.Children.OfType<Button>().Where(b => (string)b.Content != "Dừng")) { other.IsEnabled = false; }
            try { _status.Text = "Đang thực hiện · chỉ đọc"; await _run(operation); if (_status.Text == "Đang thực hiện · chỉ đọc") { _status.Text = "Đã kết thúc yêu cầu; xem bằng chứng và giới hạn nguồn ở trên."; } }
            catch (OperationCanceledException) { _status.Text = "Đã dừng; không coi phần chưa đọc là kết quả đạt."; }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            { _status.Text = e is InvalidDataException or IOException ? e.Message : "Chưa hoàn tất nguồn dữ liệu; giữ bằng chứng trước và không tự thử lại."; }
            finally { _busy = false; foreach (var other in _actions.Children.OfType<Button>()) { other.IsEnabled = true; } }
        };
    }
    private void ShowChecks()
    {
        var report = _model.Snapshot();
        _list.ItemsSource = report.Checks.Concat((report.Logs?.Events ?? []).GroupBy(e => (e.Channel, e.Provider, e.Id)).Select(g => new DiagnosticCheck("Nhật ký", g.Key.Provider + " / " + g.Key.Id, "Observed", $"{g.Count()} bản ghi, gần nhất {g.Max(e => e.At).ToLocalTime():dd/MM HH:mm:ss}. " + string.Join("; ", g.Take(3).Select(e => e.Details)), "Sự kiện đã ghi nhận, chưa xác nhận nguyên nhân", "Xem nhóm phát hiện trong trang Tổng quan.", "Đối chiếu cùng thời điểm với triệu chứng.", report.CreatedUtc, g.Key.Channel))).ToArray();
        if (_list.Items.Count > 0) { _list.SelectedIndex = 0; }
    }
}

// Share the product's existing templates instead of platform-white default controls.
internal static class DiagnosticsDialogTheme
{
    internal static void Apply(Window window)
    {
        window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Nexalyt;component/Themes/Dashboard.xaml", UriKind.Relative) });
        window.Resources[typeof(Button)] = window.FindResource("Nexalyt.ActionButton");
        window.Resources[typeof(ComboBox)] = window.FindResource("Nexalyt.MetricSelector");
        window.Loaded += (_, _) => { if (window.Owner is { } owner) { window.Resources.MergedDictionaries[0] = owner.Resources; } };
    }
}
