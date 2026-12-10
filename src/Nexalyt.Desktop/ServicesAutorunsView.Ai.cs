using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Nexalyt.Desktop;

public partial class ServicesAutorunsView
{
    private readonly Border _aiPanel = new() { Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(8, 8, 8, 52) };
    private bool IsAdministrationAiOpen => _aiPanel.Visibility == Visibility.Visible;
    private readonly ComboBox _aiScope = new() { ItemsSource = new[] { "Mục đang chọn", "Danh sách đang lọc", "Cả dịch vụ & tác vụ đã kiểm kê" }, SelectedIndex = 2, MinWidth = 130 };
    private readonly ComboBox _aiModels = new() { DisplayMemberPath = "Name", SelectedValuePath = "Id", MinWidth = 150 };
    private readonly CheckBox _aiMachine = new() { Content = new TextBlock { Text = "Gửi thêm Windows, kiến trúc và số bộ xử lý logic", TextWrapping = TextWrapping.Wrap }, Margin = new Thickness(0, 8, 0, 8) };
    private readonly CheckBox _aiConsent = new() { Content = new TextBlock { Text = "Tôi đồng ý gửi đúng dữ liệu xem trước tới Google", TextWrapping = TextWrapping.Wrap }, Margin = new Thickness(0, 8, 0, 8) };
    private readonly CheckBox _aiWholeScope = new() { Content = new TextBlock { Text = "Phân tích toàn bộ phạm vi qua các lô đã nêu", TextWrapping = TextWrapping.Wrap }, IsChecked = true, Margin = new Thickness(0, 4, 0, 4) };
    private readonly TextBox _aiNeeds = new() { MaxLength = 1000, Height = 48, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, ToolTip = "Ví dụ: chơi game và lập trình; cần Docker, VPN, in ấn, chia sẻ tệp, cập nhật nền… Không nhập thông tin bí mật.", Margin = new Thickness(0, 4, 0, 4) };
    private readonly TextBox _aiPreview = new() { IsReadOnly = true, TextWrapping = TextWrapping.NoWrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new FontFamily("Consolas"), FontSize = 11 };
    private readonly ListBox _aiResults = new() { DisplayMemberPath = "Name", MinHeight = 60, MaxHeight = 130 };
    private readonly TextBlock _aiDetails = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4) };
    private readonly TextBox _aiReply = new() { MaxLength = 600, Height = 46, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Visibility = Visibility.Collapsed, ToolTip = "Trả lời câu hỏi về nhu cầu sử dụng; không nhập thông tin bí mật." };
    private readonly Button _aiReplySend = AiButton("Gửi trả lời");
    private readonly TextBlock _aiStatus = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightSkyBlue, MaxHeight = 56, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Button _aiSend = AiButton("Gửi phân tích");
    private readonly Button _aiPrevious = AiButton("‹");
    private readonly Button _aiNext = AiButton("›");
    private readonly Button _aiSelect = AiButton("Xem trong danh sách");
    private readonly Button _aiCancel = AiButton("Dừng");
    private readonly TabControl _aiTabs = new() { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Visibility = Visibility.Collapsed };
    private AdministrationAiSnapshot? _aiSnapshot;
    private AdministrationAiBatch? _aiBatch;
    private AdministrationAiAdvice[] _aiPartialRows = [];
    private CancellationTokenSource? _aiRequest;

    private static Button AiButton(string text)
    {
        var button = new Button { Content = text, Margin = new Thickness(0, 0, 6, 4), Padding = new Thickness(10, 6, 10, 6), MinHeight = 32, FontSize = 12 };
        button.SetResourceReference(StyleProperty, "Action");
        System.Windows.Automation.AutomationProperties.SetName(button, text); return button;
    }
    private void InitializeAdministrationAi()
    {
        var launcher = AiButton("Gemini"); launcher.ToolTip = "Tư vấn dịch vụ và tác vụ";
        launcher.Margin = new Thickness(8, 0, 0, 8); launcher.Background = new SolidColorBrush(Color.FromRgb(23, 57, 77));
        launcher.BorderBrush = new SolidColorBrush(Color.FromRgb(54, 105, 124)); launcher.Foreground = Brushes.AliceBlue;
        ((Panel)((FrameworkElement)ServiceProfileButton.Parent).Parent).Children.Add(launcher);
        launcher.Click += (_, _) => { if (IsAdministrationAiOpen) { CloseAdministrationAi(); } else { OpenAdministrationAi(); } };
        var layout = new DockPanel { LastChildFill = true };
        var header = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 8) };
        var close = AiButton("Đóng"); DockPanel.SetDock(close, Dock.Right); close.Click += (_, _) => CloseAdministrationAi(); header.Children.Add(close);
        header.Children.Add(new TextBlock { Text = "Trợ lý Gemini", FontSize = 17, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
        DockPanel.SetDock(header, Dock.Top); layout.Children.Add(header);
        var options = new StackPanel();
        var choices = new WrapPanel(); choices.Children.Add(_aiScope); choices.Children.Add(_aiModels);
        foreach (var selector in new[] { _aiScope, _aiModels })
        { selector.Margin = new Thickness(0, 0, 8, 4); selector.SetResourceReference(StyleProperty, "Nexalyt.MetricSelector"); }
        var settings = AiButton("Cài đặt Gemini"); settings.Click += (_, _) => { CloseAdministrationAi(); if (Window.GetWindow(this) is MainWindow main) { main.OpenGeminiSettings(); } };
        choices.Children.Add(settings);
        var inventory = AiButton("Kiểm kê đầy đủ"); inventory.Click += ReadAdministrationAiInventory; choices.Children.Add(inventory);
        options.Children.Add(new TextBlock { Text = "Đề xuất theo nhu cầu. Không tự thay đổi Windows.", FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(159, 183, 203)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) });
        options.Children.Add(new Expander { Header = "Nhu cầu sử dụng", ToolTip = "Không bắt buộc. Ví dụ: cần giữ VPN, Docker, máy in hoặc cập nhật nền.", Content = _aiNeeds, Margin = new Thickness(0, 0, 0, 8) });
        var advanced = new StackPanel(); advanced.Children.Add(choices); advanced.Children.Add(_aiMachine); advanced.Children.Add(_aiWholeScope);
        _aiPreview.Height = 120; advanced.Children.Add(_aiPreview);
        var pages = new WrapPanel(); pages.Children.Add(_aiPrevious); pages.Children.Add(_aiNext); advanced.Children.Add(pages);
        options.Children.Add(new Expander { Header = "Phạm vi & dữ liệu gửi", Content = advanced, Margin = new Thickness(0, 0, 0, 6) });
        options.Children.Add(new TextBlock { Text = "Gửi Google danh sách mục và nhu cầu; không gửi lệnh/tài khoản. Dùng quota API của bạn.", FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8), ToolTip = "Dữ liệu có tên, trạng thái, phụ thuộc và lời khuyên cục bộ. Không gửi lệnh, đối số, tài khoản, SID, nhật ký hoặc khóa API trong nội dung. Kiểm tra bản xem trước nếu tên mục có thông tin riêng tư." });
        var results = new StackPanel(); results.Children.Add(_aiResults); results.Children.Add(_aiDetails); results.Children.Add(_aiReply); results.Children.Add(_aiReplySend); results.Children.Add(_aiSelect);
        _aiReplySend.Visibility = Visibility.Collapsed;
        _aiResults.DisplayMemberPath = "";
        _aiResults.ItemTemplate = (DataTemplate)System.Windows.Markup.XamlReader.Parse("""
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"><StackPanel Margin="3,4"><TextBlock Text="{Binding Name}" FontWeight="SemiBold"/><TextBlock Foreground="{Binding Color}" FontSize="11"><Run Text="{Binding Label}"/><Run Text=" · "/><Run Text="{Binding RiskLabel}"/></TextBlock></StackPanel></DataTemplate>
            """);
        _aiResults.SetValue(VirtualizingPanel.IsVirtualizingProperty, true);
        _aiResults.SetValue(VirtualizingPanel.VirtualizationModeProperty, VirtualizationMode.Recycling);
        _aiTabs.Items.Add(new TabItem { Header = "Đề xuất", Content = new ScrollViewer { Content = results, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } });
        var actions = new WrapPanel();
        foreach (var button in new[] { _aiSend, _aiCancel }) { actions.Children.Add(button); }
        var footer = new StackPanel(); footer.Children.Add(_aiConsent); footer.Children.Add(actions); footer.Children.Add(_aiStatus);
        DockPanel.SetDock(footer, Dock.Bottom); layout.Children.Add(footer);
        var body = new StackPanel(); body.Children.Add(options); body.Children.Add(_aiTabs);
        layout.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        _aiPanel.Child = layout; _aiPanel.Background = new SolidColorBrush(Color.FromRgb(16, 34, 54)); _aiPanel.BorderBrush = new SolidColorBrush(Color.FromRgb(57, 96, 121));
        _aiPanel.BorderThickness = new Thickness(1); _aiPanel.CornerRadius = new CornerRadius(12); _aiPanel.Padding = new Thickness(16);
        System.Windows.Documents.TextElement.SetForeground(_aiPanel, Brushes.AliceBlue);
        System.Windows.Documents.TextElement.SetFontFamily(_aiPanel, new FontFamily("Segoe UI"));
        System.Windows.Documents.TextElement.SetFontSize(_aiPanel, 12);
        foreach (var field in new[] { _aiPreview, _aiNeeds, _aiReply })
        { field.Background = new SolidColorBrush(Color.FromRgb(11, 27, 43)); field.Foreground = Brushes.AliceBlue; field.BorderBrush = new SolidColorBrush(Color.FromRgb(41, 70, 93)); }
        _aiResults.Background = new SolidColorBrush(Color.FromRgb(11, 27, 43)); _aiResults.Foreground = Brushes.AliceBlue; _aiResults.BorderBrush = new SolidColorBrush(Color.FromRgb(41, 70, 93));
        _aiSend.Background = new SolidColorBrush(Color.FromRgb(30, 105, 122)); _aiSend.BorderBrush = new SolidColorBrush(Color.FromRgb(72, 157, 175)); _aiSend.Foreground = Brushes.White;
        _aiCancel.Visibility = Visibility.Collapsed;
        Panel.SetZIndex(_aiPanel, 20); ServicesRoot.Children.Add(_aiPanel); RegisterName("AdministrationAiPanel", _aiPanel);
        _aiScope.SelectionChanged += (_, _) => CaptureAdministrationAi();
        _aiMachine.Checked += (_, _) => CaptureAdministrationAi(); _aiMachine.Unchecked += (_, _) => CaptureAdministrationAi();
        _aiWholeScope.Checked += (_, _) => { _aiConsent.IsChecked = false; ShowAiSendPlan(); };
        _aiWholeScope.Unchecked += (_, _) => { _aiConsent.IsChecked = false; ShowAiSendPlan(); };
        _aiNeeds.TextChanged += (_, _) => { _aiConsent.IsChecked = false; _aiSend.IsEnabled = false; };
        _aiNeeds.LostKeyboardFocus += (_, _) => CaptureAdministrationAi();
        _aiPrevious.Click += (_, _) => ShowAdministrationAiBatch((_aiBatch?.Page ?? 0) - 1);
        _aiNext.Click += (_, _) => ShowAdministrationAiBatch((_aiBatch?.Page ?? 0) + 1);
        _aiSend.Click += SendAdministrationAi;
        _aiCancel.Click += (_, _) => _aiRequest?.Cancel();
        _aiResults.SelectionChanged += (_, _) =>
        {
            var selected = _aiResults.SelectedItem as AdministrationAiAdvice;
            _aiDetails.Text = selected?.Details ?? ""; _aiDetails.Foreground = selected is null ? Brushes.LightSlateGray : (Brush)new BrushConverter().ConvertFromString(selected.Color)!;
            _aiSelect.IsEnabled = selected is not null && _model.AdministrationAiTargetCurrent(selected.Target);
            _aiReply.Text = ""; _aiReply.Visibility = _aiReplySend.Visibility = selected is { Question.Length: > 0 } ? Visibility.Visible : Visibility.Collapsed;
            _aiReplySend.ToolTip = "Gửi câu trả lời và dữ liệu mục đang xem tới Google để đánh giá lại; không tự thay đổi Windows.";
        };
        _aiReplySend.Click += (_, _) =>
        {
            if (_aiRequest is not null || _aiSnapshot is not { } snapshot || _aiResults.SelectedItem is not AdministrationAiAdvice row) { return; }
            if (!_model.CanManage || !_model.AdministrationAiTargetCurrent(row.Target)) { _aiStatus.Text = "Dữ liệu đã đổi; kiểm kê và phân tích lại."; return; }
            try
            {
                var batch = AdministrationGemini.FollowUp(snapshot with { Targets = [row.Target] }, row, _aiReply.Text);
                _aiPartialRows = [];
                _aiSnapshot = batch.Snapshot; _aiWholeScope.IsChecked = false; ShowAdministrationAiBatch(0);
                // This explicitly labelled Send-reply click consents only to this
                // one projected row + the visible reply; never the previous scope.
                _aiConsent.IsChecked = true; SendAdministrationAi(this, new RoutedEventArgs());
            }
            catch (IOException error) { _aiStatus.Text = error.Message; }
        };
        _aiSelect.Click += (_, _) =>
        {
            if (_aiResults.SelectedItem is not AdministrationAiAdvice row || !_model.SelectAdministrationAiTarget(row.Target))
            { _aiStatus.Text = "Mục đã đổi hoặc dữ liệu cũ. Tải lại danh sách và phân tích lại."; return; }
            ServiceSections.SelectedIndex = row.Target.Service is null ? 1 : 0; CloseAdministrationAi();
        };
        Unloaded += (_, _) => CloseAdministrationAi();
        SizeChanged += (_, _) => FitAdministrationAi();
    }
    private void FitAdministrationAi()
    {
        _aiPanel.Width = Math.Clamp(ActualWidth - 24, 200, 430);
        _aiPanel.Height = Math.Clamp(ActualHeight - 72, 160, _aiTabs.Visibility == Visibility.Visible ? 600 : 330);
        _aiTabs.Height = Math.Clamp(_aiPanel.Height - 260, 80, 340);
    }
    private void CloseAdministrationAi() { _aiPanel.Visibility = Visibility.Collapsed; _aiRequest?.Cancel(); _aiConsent.IsChecked = false; }
    private async void OpenAdministrationAi()
    {
        if (_aiRequest is not null) { return; }
        _aiModels.ItemsSource = GeminiPreferences.Models.Count > 0 ? GeminiPreferences.Models : new[] { new GeminiModelOption(GeminiPreferences.Model, GeminiPreferences.Model) };
        _aiModels.SelectedValue = GeminiPreferences.Model;
        FitAdministrationAi(); _aiPanel.Visibility = Visibility.Visible; _aiBatch = null; _aiResults.ItemsSource = null; _aiDetails.Text = ""; _aiConsent.IsChecked = false;
        if (!GeminiPreferences.HasKey) { _aiStatus.Text = "Kết nối Gemini một lần trong Cài đặt. Chưa đọc kiểm kê mới hoặc gửi dữ liệu."; AiBusy(false); return; }
        if (_model.AdministrationInventoryComplete) { CaptureAdministrationAi(); }
        else { await ReadAdministrationAiInventoryAsync(); }
    }
    private void CaptureAdministrationAi()
    {
        if (!IsAdministrationAiOpen || _aiRequest is not null) { return; }
        try
        {
            _aiSnapshot = _model.CaptureAdministrationAi(ServiceSections.SelectedIndex == 1, _aiScope.SelectedIndex == 0, _aiMachine.IsChecked == true, _aiScope.SelectedIndex == 2, _aiNeeds.Text);
            _aiPartialRows = [];
            ShowAdministrationAiBatch(0);
        }
        catch (IOException error) { _aiBatch = null; _aiPreview.Text = ""; _aiResults.ItemsSource = null; _aiStatus.Text = error.Message; AiBusy(false); }
    }
    private void ShowAdministrationAiBatch(int page)
    {
        if (_aiSnapshot is null || _aiRequest is not null) { return; }
        try
        {
            _aiBatch = AdministrationGemini.Batch(_aiSnapshot, page); _aiPreview.Text = _aiBatch.Payload;
            _aiResults.ItemsSource = null; _aiDetails.Text = ""; _aiSelect.IsEnabled = false; _aiConsent.IsChecked = false; _aiTabs.SelectedIndex = 0; _aiTabs.Visibility = Visibility.Collapsed; FitAdministrationAi();
            _aiStatus.Text = $"Lô {page + 1}/{_aiBatch.Pages} · {_aiBatch.Targets.Length}/{_aiSnapshot.Targets.Length} mục trong phạm vi. " + (_aiSnapshot.Complete ? "Đã hết nguồn kiểm kê; vẫn có thể có mục không đọc đủ." : "Kiểm kê còn phần chưa đọc; không đại diện toàn máy.");
        }
        catch (IOException error) { _aiBatch = null; _aiStatus.Text = error.Message; _aiPreview.Text = ""; }
        AiBusy(false);
    }
    private void ShowAiSendPlan()
    {
        if (_aiBatch is not { } batch) { return; }
        var whole = _aiWholeScope.IsChecked == true;
        _aiConsent.Content = new TextBlock { Text = whole ? $"Đồng ý gửi {batch.Snapshot.Targets.Length} mục tới Google ({batch.Pages} lượt)." : $"Đồng ý gửi {batch.Targets.Length} mục đang xem tới Google.", TextWrapping = TextWrapping.Wrap };
        _aiSend.Content = _aiPartialRows.Length > 0 ? "Tiếp tục phân tích" : "Phân tích";
    }
    private async void ReadAdministrationAiInventory(object sender, RoutedEventArgs args)
        => await ReadAdministrationAiInventoryAsync();
    private async Task ReadAdministrationAiInventoryAsync()
    {
        if (_aiRequest is not null) { return; }
        using var request = new CancellationTokenSource(); _aiRequest = request; AiBusy(true);
        _aiStatus.Text = "Đang kiểm kê đầy đủ dịch vụ và tác vụ · chỉ đọc trên máy, chưa gửi Google…";
        try
        { await _model.ReadAllAdministrationAsync(request.Token); request.Token.ThrowIfCancellationRequested(); _aiScope.SelectedIndex = 2; }
        catch (Exception error) when (error is IOException or OperationCanceledException) { _aiStatus.Text = error is OperationCanceledException ? "Đã dừng kiểm kê; chưa gửi Google." : error.Message; }
        finally { _aiRequest = null; _aiConsent.IsChecked = false; AiBusy(false); if (IsAdministrationAiOpen) { CaptureAdministrationAi(); } }
    }
    private void AiBusy(bool busy)
    {
        _aiSend.IsEnabled = !busy && (_aiBatch is not null || !GeminiPreferences.HasKey); _aiCancel.IsEnabled = busy; _aiCancel.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        _aiScope.IsEnabled = _aiMachine.IsEnabled = _aiConsent.IsEnabled = _aiModels.IsEnabled = _aiWholeScope.IsEnabled = _aiNeeds.IsEnabled = !busy;
        _aiReply.IsEnabled = _aiReplySend.IsEnabled = !busy;
        _aiPrevious.IsEnabled = !busy && _aiBatch is { Page: > 0 };
        _aiNext.IsEnabled = !busy && _aiBatch is { } batch && batch.Page + 1 < batch.Pages;
        ShowAiSendPlan();
        if (!GeminiPreferences.HasKey) { _aiSend.Content = "Kết nối Gemini"; }
    }
    private async void SendAdministrationAi(object sender, RoutedEventArgs args)
    {
        if (_aiRequest is not null) { return; }
        if (!GeminiPreferences.HasKey) { CloseAdministrationAi(); if (Window.GetWindow(this) is MainWindow main) { main.OpenGeminiSettings(); } return; }
        if (_aiBatch is not { } batch) { return; }
        if (_aiConsent.IsChecked != true) { _aiStatus.Text = "Xem dữ liệu rồi đánh dấu đồng ý trước khi gửi."; return; }
        var whole = _aiWholeScope.IsChecked == true;
        var scopeTargets = whole ? batch.Snapshot.Targets : batch.Targets;
        if (!_model.CanManage || scopeTargets.Any(t => !_model.AdministrationAiTargetCurrent(t))) { _aiStatus.Text = "Dữ liệu đã đổi; đóng và mở lại Gemini để xem trước bản mới."; return; }
        if (!GeminiPreferences.HasKey || _aiModels.SelectedItem is not GeminiModelOption model) { _aiStatus.Text = "Kết nối Gemini trong Cài đặt trước. Chưa gửi dữ liệu."; return; }
        using var request = new CancellationTokenSource(); _aiRequest = request; AiBusy(true); _aiResults.ItemsSource = null; _aiSelect.IsEnabled = false; _aiTabs.Visibility = Visibility.Collapsed; FitAdministrationAi();
        _aiStatus.Text = "Đang hỏi Gemini · mỗi lô tối đa 60 giây · có thể Dừng · không tự gửi lại…";
        try
        {
            using var client = new GamingGemini();
            var progress = new Progress<(int Done, int Total)>(value => { if (ReferenceEquals(_aiRequest, request) && IsAdministrationAiOpen) { _aiStatus.Text = $"Gemini · đã nhận {value.Done}/{value.Total} lô · có thể Dừng · không tự thử lại."; } });
            var rows = await AdministrationGemini.AnalyzeScopeAsync(batch, true, whole, model.Id, GeminiPreferences.Key, client.AskAdministrationAsync, progress, request.Token);
            request.Token.ThrowIfCancellationRequested();
            if (!IsAdministrationAiOpen || !IsLoaded) { return; }
            var allRows = _aiPartialRows.Concat(rows).ToArray(); _aiPartialRows = [];
            ShowAdministrationAiResults(allRows);
            _aiStatus.Text = allRows.All(r => _model.AdministrationAiTargetCurrent(r.Target))
                ? "Đề xuất AI chưa phải kết luận an toàn. Chọn một mục để xem tác động; thao tác vẫn qua xem trước, xác nhận và guard."
                : "Danh sách đã đổi trong lúc chờ. Kết quả tham khảo cũ; tải lại và phân tích lại trước khi thao tác.";
        }
        catch (AdministrationAiPartialException error)
        {
            if (!IsAdministrationAiOpen || !IsLoaded) { return; }
            _aiPartialRows = _aiPartialRows.Concat(error.Rows).ToArray(); ShowAdministrationAiResults(_aiPartialRows);
            var completed = error.Rows.Select(r => r.Target.Id).ToHashSet(StringComparer.Ordinal);
            var remaining = batch.Snapshot.Targets.Where(t => !completed.Contains(t.Id)).ToArray();
            _aiSnapshot = batch.Snapshot with { Review = Guid.NewGuid().ToString("N"), Targets = remaining };
            _aiBatch = remaining.Length == 0 ? null : AdministrationGemini.Batch(_aiSnapshot, 0);
            _aiPreview.Text = _aiBatch?.Payload ?? "";
            _aiStatus.Text = $"Kết quả một phần · giữ {_aiPartialRows.Length} mục đã nhận; còn {remaining.Length} mục. Không tự gửi lại. Có thể tiếp tục phần còn lại sau khi đồng ý gửi.";
        }
        catch (OperationCanceledException) { _aiStatus.Text = "Đã dừng hoặc một lô hết 60 giây. Google có thể đã xử lý yêu cầu; không tự gửi lại."; }
        catch (Exception error) when (error is IOException or HttpRequestException or JsonException or ArgumentException or InvalidOperationException)
        { _aiStatus.Text = error is InvalidDataException or InvalidOperationException ? error.Message : "Chưa nhận được đề xuất hợp lệ. Giữ nguyên Windows; có thể gửi lại sau."; }
        finally { _aiRequest = null; _aiConsent.IsChecked = false; AiBusy(false); }
    }
    private void ShowAdministrationAiResults(AdministrationAiAdvice[] rows)
    {
        _aiResults.ItemsSource = rows.OrderBy(r => r.Question.Length > 0 ? 0 : r.Decision is "manual" or "enable" or "disable" ? 1 : r.Decision == "unknown" ? 2 : 3).ToArray();
        _aiResults.SelectedIndex = 0; _aiTabs.SelectedIndex = 0; _aiTabs.Visibility = Visibility.Visible; FitAdministrationAi();
    }
}
