using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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
    private readonly CheckBox _aiWholeScope = new() { Content = new TextBlock { Text = "Phân tích toàn bộ phạm vi qua các lô đã nêu", TextWrapping = TextWrapping.Wrap }, IsChecked = false, Margin = new Thickness(0, 4, 0, 4) };
    private readonly TextBox _aiNeeds = new() { MaxLength = 600, Height = 48, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, ToolTip = "Ví dụ: chơi game và lập trình; cần Docker, VPN, in ấn, chia sẻ tệp, cập nhật nền… Không nhập thông tin bí mật.", Margin = new Thickness(0, 4, 0, 4) };
    private readonly ScrollViewer _aiReviewScroll = new() { MaxHeight = 160, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly TextBox _aiPreview = new() { IsReadOnly = true, TextWrapping = TextWrapping.NoWrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new FontFamily("Consolas"), FontSize = 11 };
    private readonly TextBlock _aiStatus = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightSkyBlue, MaxHeight = 56, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Button _aiSend = AiButton("Gửi phân tích");
    private readonly Button _aiPrevious = AiButton("‹");
    private readonly Button _aiNext = AiButton("›");
    private readonly Button _aiCancel = AiButton("Dừng");
    private AdministrationAiSnapshot? _aiSnapshot;
    private AdministrationAiSnapshot? _aiOriginalScope;
    private AdministrationAiBatch? _aiBatch;
    private AdministrationAiBatch? _aiPrepared;
    private AdministrationAiAdvice[] _aiPartialRows = [];
    private string? _aiResumeQuestion;
    private CancellationTokenSource? _aiRequest;
    private readonly StackPanel _aiMessages = new();
    private readonly ScrollViewer _aiChatScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly Queue<string> _aiChatContext = new();
    private AdministrationAiAdvice? _aiChatQuestion;
    private int _aiChatCharacters;
    private readonly StackPanel _aiQuestionSuggestions = new() { Margin = new Thickness(0, 12, 0, 0) };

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
        var close = AiButton("×"); close.ToolTip = "Đóng trợ lý"; DockPanel.SetDock(close, Dock.Right); close.Click += (_, _) => CloseAdministrationAi(); header.Children.Add(close);
        var reset = AiButton("+"); reset.ToolTip = "Cuộc trò chuyện mới"; DockPanel.SetDock(reset, Dock.Right); reset.Click += (_, _) => ResetAdministrationChat(); header.Children.Add(reset);
        System.Windows.Automation.AutomationProperties.SetName(close, "Đóng trợ lý");
        System.Windows.Automation.AutomationProperties.SetName(reset, "Cuộc trò chuyện mới");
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
        var advanced = new StackPanel(); advanced.Children.Add(choices); advanced.Children.Add(_aiMachine);
        _aiPreview.Height = 120; advanced.Children.Add(_aiPreview);
        var pages = new WrapPanel(); pages.Children.Add(_aiPrevious); pages.Children.Add(_aiNext); advanced.Children.Add(pages);
        options.Children.Add(advanced);
        options.Children.Add(new TextBlock { Text = "Google nhận các mục đã chọn, câu hỏi và ngữ cảnh gần nhất. Có thể tính phí API.", FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8), ToolTip = "Dữ liệu có tên, trạng thái, phụ thuộc và lời khuyên cục bộ. Không gửi lệnh, đối số, tài khoản, SID, nhật ký hoặc khóa API trong nội dung. Kiểm tra bản xem trước nếu tên mục có thông tin riêng tư." });
        var actions = new WrapPanel { VerticalAlignment = VerticalAlignment.Bottom };
        _aiSend.Content = "↑"; _aiSend.Width = 32; _aiSend.FontSize = 19; _aiSend.Padding = new Thickness(0); _aiSend.ToolTip = "Gửi tin nhắn · Enter";
        System.Windows.Automation.AutomationProperties.SetName(_aiSend, "Gửi tin nhắn Gemini");
        _aiCancel.Content = "■"; _aiCancel.Width = 32; _aiCancel.Padding = new Thickness(0); _aiCancel.ToolTip = "Dừng trả lời";
        foreach (var button in new[] { _aiSend, _aiCancel }) { actions.Children.Add(button); }
        var footer = new StackPanel();
        var review = new Expander { Header = "Phạm vi & dữ liệu gửi", FontSize = 11, Content = _aiReviewScroll };
        _aiReviewScroll.Content = options;
        review.Expanded += (_, _) => PreviewAdministrationQuestion();
        footer.Children.Add(review);
        options.Children.Insert(0, _aiWholeScope);
        footer.Children.Add(_aiConsent);
        var composer = new Grid(); composer.ColumnDefinitions.Add(new()); composer.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        _aiNeeds.Background = Brushes.Transparent; _aiNeeds.Foreground = Brushes.AliceBlue; _aiNeeds.CaretBrush = Brushes.Aqua; _aiNeeds.BorderThickness = new Thickness(0); _aiNeeds.Padding = new Thickness(0);
        _aiNeeds.Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="TextBox"><ScrollViewer x:Name="PART_ContentHost" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" Focusable="False" Background="Transparent"/></ControlTemplate>
            """);
        _aiNeeds.ToolTip = "Enter để gửi · Shift+Enter xuống dòng"; composer.Children.Add(_aiNeeds);
        var placeholder = new TextBlock { Text = "Hỏi về dịch vụ hoặc mô tả nhu cầu…", Foreground = new SolidColorBrush(Color.FromRgb(121, 151, 174)), FontSize = 12, TextWrapping = TextWrapping.Wrap, IsHitTestVisible = false };
        _aiNeeds.TextChanged += (_, _) =>
        {
            placeholder.Visibility = _aiNeeds.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_aiPrepared is not null)
            {
                _aiConsent.IsChecked = false;
                _aiPreview.Clear();
            }
            _aiPrepared = null;
        };
        _aiNeeds.LostKeyboardFocus += (_, _) => { if (review.IsExpanded) { PreviewAdministrationQuestion(); } };
        _aiConsent.Checked += (_, _) => PreviewAdministrationQuestion();
        composer.Children.Add(placeholder); Grid.SetColumn(actions, 1); composer.Children.Add(actions);
        footer.Children.Add(new Border { Child = composer, Background = new SolidColorBrush(Color.FromRgb(18, 38, 56)), BorderBrush = new SolidColorBrush(Color.FromRgb(47, 79, 101)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(10), Margin = new Thickness(0, 4, 0, 0) });
        footer.Children.Add(_aiStatus);
        DockPanel.SetDock(footer, Dock.Bottom); layout.Children.Add(footer);
        _aiChatScroll.Content = _aiMessages; layout.Children.Add(_aiChatScroll);
        RegisterName("AdministrationChatInput", _aiNeeds);
        _aiNeeds.KeyDown += (sender, args) => { if (args.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { args.Handled = true; SendAdministrationAi(sender, args); } };
        _aiPanel.Child = layout; _aiPanel.Background = new SolidColorBrush(Color.FromRgb(16, 34, 54)); _aiPanel.BorderBrush = new SolidColorBrush(Color.FromRgb(57, 96, 121));
        _aiPanel.BorderThickness = new Thickness(1); _aiPanel.CornerRadius = new CornerRadius(12); _aiPanel.Padding = new Thickness(16);
        System.Windows.Documents.TextElement.SetForeground(_aiPanel, Brushes.AliceBlue);
        System.Windows.Documents.TextElement.SetFontFamily(_aiPanel, new FontFamily("Segoe UI"));
        System.Windows.Documents.TextElement.SetFontSize(_aiPanel, 12);
        foreach (var field in new[] { _aiPreview })
        { field.Background = new SolidColorBrush(Color.FromRgb(11, 27, 43)); field.Foreground = Brushes.AliceBlue; field.BorderBrush = new SolidColorBrush(Color.FromRgb(41, 70, 93)); }
        _aiSend.Background = new SolidColorBrush(Color.FromRgb(30, 105, 122)); _aiSend.BorderBrush = new SolidColorBrush(Color.FromRgb(72, 157, 175)); _aiSend.Foreground = Brushes.White;
        _aiCancel.Visibility = Visibility.Collapsed;
        Panel.SetZIndex(_aiPanel, 20); ServicesRoot.Children.Add(_aiPanel); RegisterName("AdministrationAiPanel", _aiPanel);
        _aiScope.SelectionChanged += (_, _) => CaptureAdministrationAi();
        _aiMachine.Checked += (_, _) => CaptureAdministrationAi(); _aiMachine.Unchecked += (_, _) => CaptureAdministrationAi();
        _aiWholeScope.Checked += (_, _) => { _aiConsent.IsChecked = false; ShowAiSendPlan(); };
        _aiWholeScope.Unchecked += (_, _) => { _aiConsent.IsChecked = false; ShowAiSendPlan(); };
        _aiPrevious.Click += (_, _) => ShowAdministrationAiBatch((_aiBatch?.Page ?? 0) - 1);
        _aiNext.Click += (_, _) => ShowAdministrationAiBatch((_aiBatch?.Page ?? 0) + 1);
        _aiSend.Click += SendAdministrationAi;
        _aiCancel.Click += (_, _) => _aiRequest?.Cancel();
        Unloaded += (_, _) => CloseAdministrationAi();
        SizeChanged += (_, _) => FitAdministrationAi();
        ResetAdministrationChat();
    }
    private void FitAdministrationAi()
    {
        _aiPanel.Width = Math.Clamp(ActualWidth - 24, 200, 430);
        var compact = ActualHeight < 440;
        _aiPanel.Margin = new Thickness(8, 8, 8, compact ? 8 : 40);
        _aiPanel.Height = Math.Clamp(ActualHeight - (compact ? 24 : 60), 200, 620);
        _aiNeeds.Height = compact ? 32 : 48;
        _aiReviewScroll.MaxHeight = Math.Clamp(_aiPanel.Height - 305, 60, 160);
    }
    private void CloseAdministrationAi()
    {
        _aiPanel.Visibility = Visibility.Collapsed;
        _aiRequest?.Cancel();
        _aiConsent.IsChecked = false;
        _aiPrepared = null;
        _aiChatContext.Clear();
    }
    private async void OpenAdministrationAi()
    {
        if (_aiRequest is not null) { return; }
        _aiModels.ItemsSource = GeminiPreferences.Models.Count > 0 ? GeminiPreferences.Models : new[] { new GeminiModelOption(GeminiPreferences.Model, GeminiPreferences.Model) };
        _aiModels.SelectedValue = GeminiPreferences.Model;
        FitAdministrationAi(); _aiPanel.Visibility = Visibility.Visible;
        _aiPrepared = _aiBatch = null; _aiPreview.Clear(); _aiConsent.IsChecked = false;
        RefreshAdministrationSuggestions();
        if (!GeminiPreferences.HasKey) { _aiStatus.Text = "Kết nối Gemini một lần trong Cài đặt. Chưa đọc kiểm kê mới hoặc gửi dữ liệu."; AiBusy(false); return; }
        if (_model.AdministrationInventoryComplete) { CaptureAdministrationAi(); }
        else { await ReadAdministrationAiInventoryAsync(); }
    }
    private void CaptureAdministrationAi()
    {
        if (!IsAdministrationAiOpen || _aiRequest is not null) { return; }
        try
        {
            _aiWholeScope.IsChecked = false;
            _aiConsent.IsChecked = false;
            _aiPrepared = null;
            _aiChatContext.Clear();
            _aiSnapshot = _model.CaptureAdministrationAi(ServiceSections.SelectedIndex == 1, _aiScope.SelectedIndex == 0, _aiMachine.IsChecked == true, _aiScope.SelectedIndex == 2);
            if (_aiScope.SelectedIndex == 2) { _aiSnapshot = AdministrationGemini.Prioritize(_aiSnapshot); }
            _aiOriginalScope = _aiSnapshot;
            _aiPartialRows = []; _aiResumeQuestion = null; _aiChatQuestion = null;
            ShowAdministrationAiBatch(0);
        }
        catch (IOException error) { _aiBatch = null; _aiPreview.Text = ""; _aiStatus.Text = error.Message; AiBusy(false); }
    }
    private void ShowAdministrationAiBatch(int page)
    {
        if (_aiSnapshot is null || _aiRequest is not null) { return; }
        try
        {
            if (_aiResumeQuestion is null && _aiBatch?.Page != page) { _aiChatContext.Clear(); }
            _aiPrepared = null;
            _aiBatch = AdministrationGemini.Batch(_aiSnapshot, page);
            _aiPreview.Text = AdministrationGemini.Preview(_aiBatch);
            _aiConsent.IsChecked = false; FitAdministrationAi();
            _aiStatus.Text = $"Lô {page + 1}/{_aiBatch.Pages} · {_aiBatch.Targets.Length}/{_aiSnapshot.Targets.Length} mục trong phạm vi. " + (_aiSnapshot.Complete ? "Đã hết nguồn kiểm kê; vẫn có thể có mục không đọc đủ." : "Chỉ xét phạm vi này. Danh sách không đại diện toàn máy.");
        }
        catch (IOException error) { _aiBatch = null; _aiStatus.Text = error.Message; _aiPreview.Text = ""; }
        AiBusy(false);
    }
    private AdministrationAiBatch? PreviewAdministrationQuestion()
    {
        if (_aiRequest is not null || _aiBatch is null || !IsAdministrationAiOpen) { return null; }
        if (_aiPrepared is not null) { return _aiPrepared; }
        var question = _aiNeeds.Text.Trim();
        if (question.Length == 0)
        {
            if (_aiChatQuestion is null) { _aiPreview.Text = AdministrationGemini.Preview(_aiBatch); }
            return null;
        }
        try
        {
            _aiPrepared = AdministrationGemini.ForQuestion(_aiBatch, question, _aiChatContext, _aiChatQuestion);
            _aiPreview.Text = AdministrationGemini.Preview(_aiPrepared);
            return _aiPrepared;
        }
        catch (Exception error) when (AdministrationGemini.IsRequestFailure(error))
        {
            _aiPrepared = null; _aiConsent.IsChecked = false; _aiPreview.Clear();
            _aiStatus.Text = error is IOException ? error.Message : "Không thể chuẩn bị dữ liệu. Chưa gửi Google.";
            return null;
        }
    }
    private void ShowAiSendPlan()
    {
        if (_aiBatch is not { } batch) { _aiWholeScope.Visibility = Visibility.Collapsed; return; }
        var whole = _aiWholeScope.IsChecked == true && _aiChatQuestion is null;
        _aiWholeScope.Visibility = batch.Pages > 1 && _aiChatQuestion is null ? Visibility.Visible : Visibility.Collapsed;
        _aiWholeScope.Content = $"Gửi toàn bộ {batch.Snapshot.Targets.Length} mục · {batch.Pages} lượt";
        var page = batch.Page == 0 && _aiScope.SelectedIndex == 2 && batch.Pages > 1 ? " ưu tiên" : " đang xem";
        _aiConsent.Content = new TextBlock { Text = _aiChatQuestion is not null ? "Đồng ý gửi câu trả lời và 1 mục tới Google." :
            whole ? $"Đồng ý gửi {batch.Snapshot.Targets.Length} mục tới Google ({batch.Pages} lượt)." :
            $"Đồng ý gửi {batch.Targets.Length} mục{page} tới Google (1 lượt).", TextWrapping = TextWrapping.Wrap };
        _aiSend.ToolTip = _aiPartialRows.Length > 0 ? "Gửi tiếp cho các mục còn lại" : "Gửi tin nhắn · Enter";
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
        catch (Exception error) when (AdministrationGemini.IsRequestFailure(error))
        {
            _aiPrepared = _aiBatch = null; _aiPreview.Clear();
            _aiChatQuestion = null; _aiResumeQuestion = null; _aiPartialRows = [];
            _aiStatus.Text = error is OperationCanceledException ? "Đã dừng kiểm kê. Chưa gửi Google." :
                error is IOException ? error.Message : "Không đọc được đầy đủ danh sách. Chọn phạm vi nhỏ hơn. Chưa gửi Google.";
            return;
        }
        finally { _aiRequest = null; _aiConsent.IsChecked = false; AiBusy(false); }
        if (IsAdministrationAiOpen) { CaptureAdministrationAi(); }
    }
    private void AiBusy(bool busy)
    {
        _aiSend.IsEnabled = !busy && (_aiBatch is not null || !GeminiPreferences.HasKey); _aiCancel.IsEnabled = busy; _aiCancel.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        _aiScope.IsEnabled = _aiMachine.IsEnabled = _aiConsent.IsEnabled = _aiModels.IsEnabled = _aiNeeds.IsEnabled = !busy;
        _aiWholeScope.IsEnabled = !busy && _aiResumeQuestion is null && _aiChatQuestion is null;
        _aiPrevious.IsEnabled = !busy && _aiChatQuestion is null && _aiBatch is { Page: > 0 };
        _aiNext.IsEnabled = !busy && _aiChatQuestion is null && _aiBatch is { } batch && batch.Page + 1 < batch.Pages;
        ShowAiSendPlan();
        _aiSend.Visibility = busy ? Visibility.Collapsed : Visibility.Visible; _aiNeeds.IsReadOnly = busy || _aiResumeQuestion is not null;
    }
    private async void SendAdministrationAi(object sender, RoutedEventArgs args)
    {
        if (_aiRequest is not null) { return; }
        if (!GeminiPreferences.HasKey) { CloseAdministrationAi(); if (Window.GetWindow(this) is MainWindow main) { main.OpenGeminiSettings(); } return; }
        if (_aiBatch is not { } batch) { return; }
        var question = _aiNeeds.Text.Trim();
        if (question.Length == 0) { _aiStatus.Text = "Nhập câu hỏi hoặc chọn một gợi ý."; _aiNeeds.Focus(); return; }
        if (_aiResumeQuestion is not null && question != _aiResumeQuestion)
        { _aiStatus.Text = "Để đổi câu hỏi, bấm + bắt đầu cuộc trò chuyện mới."; return; }
        if (_aiConsent.IsChecked != true) { _aiStatus.Text = "Xem dữ liệu rồi đánh dấu đồng ý trước khi gửi."; return; }
        var whole = _aiWholeScope.IsChecked == true && _aiChatQuestion is null;
        var scopeTargets = _aiChatQuestion is { } pending ? new[] { pending.Target } : whole ? batch.Snapshot.Targets : batch.Targets;
        if (!_model.CanManage || !_model.AdministrationAiScopeCurrent(scopeTargets)) { _aiStatus.Text = "Dữ liệu đã đổi; đóng và mở lại Gemini để xem trước bản mới."; return; }
        if (!GeminiPreferences.HasKey || _aiModels.SelectedItem is not GeminiModelOption model) { _aiStatus.Text = "Kết nối Gemini trong Cài đặt trước. Chưa gửi dữ liệu."; return; }
        if (PreviewAdministrationQuestion() is not { } prepared) { return; }
        batch = prepared;
        _aiPrepared = null;
        _aiConsent.IsChecked = false;
        using var request = new CancellationTokenSource(); _aiRequest = request; AiBusy(true);
        if (_aiResumeQuestion is null) { AddAdministrationMessage("Bạn", question, true); }
        _aiQuestionSuggestions.Visibility = Visibility.Collapsed;
        _aiStatus.Text = "Gemini đang trả lời…";
        try
        {
            using var client = new GamingGemini();
            var progress = new Progress<(int Done, int Total)>(value => { if (ReferenceEquals(_aiRequest, request) && IsAdministrationAiOpen) { _aiStatus.Text = $"Gemini · đã nhận {value.Done}/{value.Total} lô · có thể Dừng · không tự thử lại."; } });
            var rows = await AdministrationGemini.AnalyzeScopeAsync(batch, true, whole, model.Id, GeminiPreferences.Key, client.AskAdministrationAsync, progress, request.Token);
            // AnalyzeScopeAsync checks cancellation around every request. If Stop races
            // the dispatcher after the last verified page, retain those results.
            if (!IsAdministrationAiOpen || !IsLoaded) { return; }
            var allRows = _aiPartialRows.Concat(rows).ToArray(); _aiPartialRows = []; _aiResumeQuestion = null;
            _aiConsent.IsChecked = false; _aiChatQuestion = null;
            if (_aiOriginalScope is { } original && _aiSnapshot != original)
            {
                _aiSnapshot = original; _aiBatch = AdministrationGemini.Batch(original, 0);
                _aiChatContext.Clear();
            }
            _aiPreview.Text = _aiBatch is null ? "" : AdministrationGemini.Preview(_aiBatch);
            ShowAdministrationAiResults(allRows);
            RememberAdministrationChat("Bạn: " + question); RememberAdministrationChat("Nexalyt: " + AdministrationGemini.Summary(allRows)); _aiNeeds.Clear();
            _aiStatus.Text = _model.AdministrationAiScopeCurrent(allRows.Select(r => r.Target).ToArray())
                ? $"Đã xem {allRows.Length}/{_aiOriginalScope?.Targets.Length ?? allRows.Length} mục · Chưa thay đổi Windows."
                : "Ngữ cảnh cũ · Quét lại trước khi thao tác.";
        }
        catch (AdministrationAiPartialException error)
        {
            if (!IsAdministrationAiOpen || !IsLoaded) { return; }
            _aiResumeQuestion = question; _aiChatQuestion = null;
            _aiPartialRows = _aiPartialRows.Concat(error.Rows).ToArray(); ShowAdministrationAiResults(_aiPartialRows);
            var completed = error.Rows.Select(r => r.Target.Id).ToHashSet(StringComparer.Ordinal);
            var remaining = batch.Snapshot.Targets.Where(t => !completed.Contains(t.Id)).ToArray();
            _aiSnapshot = batch.Snapshot with { Review = Guid.NewGuid().ToString("N"), Targets = remaining, Complete = false };
            try { _aiBatch = remaining.Length == 0 ? null : AdministrationGemini.Batch(_aiSnapshot, 0); }
            catch (IOException) { _aiBatch = null; }
            _aiPreview.Text = _aiBatch is null ? "" : AdministrationGemini.Preview(_aiBatch);
            _aiConsent.IsChecked = false;
            var reason = error.InnerException switch
            {
                InvalidDataException invalid => invalid.Message,
                GeminiIncompleteException incomplete => incomplete.Message,
                OperationCanceledException => "Đã dừng hoặc hết thời gian.",
                _ => "Lượt phân tích bị gián đoạn."
            };
            if (_aiBatch is null)
            {
                _aiStatus.Text = $"Đã giữ {_aiPartialRows.Length} mục. Chọn phạm vi nhỏ hơn để tiếp tục.";
                return;
            }
            AddAdministrationMessage("Nexalyt", $"{reason} Đã giữ {_aiPartialRows.Length} mục. Khi sẵn sàng, xác nhận để gửi tiếp {remaining.Length} mục còn lại.", false);
            _aiStatus.Text = $"Đã nhận {_aiPartialRows.Length} mục · còn {remaining.Length} · không tự gửi lại.";
        }
        catch (OperationCanceledException)
        {
            if (!IsAdministrationAiOpen || !IsLoaded) { return; }
            var reason = request.IsCancellationRequested ? "Đã dừng." : "Đã hết thời gian chờ Gemini.";
            AddAdministrationMessage("Nexalyt", reason + " Câu hỏi vẫn còn. Không tự gửi lại.", false);
            _aiStatus.Text = reason;
        }
        catch (Exception error) when (AdministrationGemini.IsRequestFailure(error))
        {
            _aiConsent.IsChecked = false;
            if (!IsAdministrationAiOpen || !IsLoaded) { return; }
            var failure = error is InvalidDataException or GeminiIncompleteException ? error.Message : "Không đọc được phản hồi Gemini. Câu hỏi vẫn được giữ lại.";
            var local = AdministrationGemini.LocalObservation(batch.Targets);
            AddAdministrationMessage("Nexalyt", failure + "\n\n" + local, false);
            _aiStatus.Text = "Gemini chưa trả lời · không tự gửi lại.";
        }
        finally
        {
            _aiRequest = null; _aiConsent.IsChecked = false;
            // An explicit whole-list choice applies to this question only. A
            // partial continuation still needs consent for its remaining rows.
            if (_aiResumeQuestion is null) { _aiWholeScope.IsChecked = false; }
            AiBusy(false);
        }
    }
    internal void ShowAdministrationAiResults(AdministrationAiAdvice[] rows)
    {
        var reply = AdministrationGemini.Summary(rows);
        var message = AddAdministrationMessage("Nexalyt", reply, false);
        var list = new ListBox
        {
            ItemsSource = rows.OrderBy(r => r.Question.Length > 0 ? 0 : r.Decision is "manual" or "disable" ? 1 : r.Decision == "unknown" ? 2 : 3).ToArray(),
            Height = 140, Background = new SolidColorBrush(Color.FromRgb(10, 26, 40)), Foreground = Brushes.AliceBlue, BorderThickness = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        list.SetValue(VirtualizingPanel.IsVirtualizingProperty, true); list.SetValue(VirtualizingPanel.VirtualizationModeProperty, VirtualizationMode.Recycling);
        list.ItemTemplate = (DataTemplate)System.Windows.Markup.XamlReader.Parse("""
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"><StackPanel Margin="6,5"><TextBlock Text="{Binding Name}" FontSize="12" FontWeight="SemiBold" TextTrimming="CharacterEllipsis"/><TextBlock Foreground="{Binding Color}" FontSize="11" Margin="0,3,0,0"><Run Text="{Binding Label,Mode=OneWay}"/><Run Text=" · "/><Run Text="{Binding RiskLabel,Mode=OneWay}"/></TextBlock></StackPanel></DataTemplate>
            """);
        var details = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, LineHeight = 18, Margin = new Thickness(0, 10, 0, 8), Foreground = Brushes.AliceBlue };
        var select = AiButton("Xem mục"); select.IsEnabled = false; select.ToolTip = "Chọn đúng mục trong danh sách; chưa thay đổi Windows.";
        var answer = AiButton("Trả lời thêm"); answer.Visibility = Visibility.Collapsed;
        var actions = new WrapPanel(); actions.Children.Add(select); actions.Children.Add(answer);
        var body = new StackPanel(); body.Children.Add(list); body.Children.Add(details); body.Children.Add(actions);
        var card = new Expander { Header = $"{rows.Length} mục · xem đề xuất & tác động", Content = body, Margin = new Thickness(0, 10, 0, 0), IsExpanded = rows.Length == 1 };
        list.SelectionChanged += (_, _) =>
        {
            var row = list.SelectedItem as AdministrationAiAdvice; details.Text = row is null ? "" : row.Reason + "\n\nTác động\n" + row.Impact;
            select.IsEnabled = row is not null && _model.AdministrationAiTargetCurrent(row.Target);
            answer.Visibility = row is { Question.Length: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        };
        select.Click += (_, _) =>
        {
            if (list.SelectedItem is AdministrationAiAdvice row && _model.SelectAdministrationAiTarget(row.Target))
            { ServiceSections.SelectedIndex = row.Target.Service is null ? 1 : 0; CloseAdministrationAi(); }
            else { _aiStatus.Text = "Danh sách đã đổi; quét lại trước khi thao tác."; }
        };
        answer.Click += (_, _) =>
        {
            if (list.SelectedItem is not AdministrationAiAdvice row || !_model.AdministrationAiTargetCurrent(row.Target)) { return; }
            if (_aiRequest is not null || _aiResumeQuestion is not null) { return; }
            if (_aiSnapshot is null || !_aiSnapshot.Targets.Contains(row.Target))
            { _aiStatus.Text = "Mục này nằm ngoài phạm vi hiện tại."; return; }
            _aiChatQuestion = row; _aiPrepared = null; _aiConsent.IsChecked = false;
            try { _aiPreview.Text = AdministrationGemini.Preview(AdministrationGemini.Batch(_aiSnapshot with { Targets = [row.Target], Complete = false }, 0)); }
            catch (IOException error) { _aiChatQuestion = null; _aiStatus.Text = error.Message; return; }
            AiBusy(false);
            AddAdministrationMessage("Nexalyt", row.Question, false); _aiNeeds.Focus();
        };
        message.Children.Add(card);
        if (rows.Length == 1) { list.SelectedIndex = 0; }
        if (rows is [{ Question.Length: > 0 } follow] && _aiResumeQuestion is null && _aiBatch is { Targets.Length: 1 })
        { _aiChatQuestion = follow; AddAdministrationMessage("Nexalyt", follow.Question, false); }
        _aiChatScroll.ScrollToEnd();
    }
    private void RememberAdministrationChat(string text)
    {
        _aiChatContext.Enqueue(AdministrationGemini.LimitText(text, 220)); while (_aiChatContext.Count > 4) { _aiChatContext.Dequeue(); }
    }
    internal StackPanel AddAdministrationMessage(string who, string text, bool user)
    {
        var body = new StackPanel();
        body.Children.Add(new TextBlock { Text = who, FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(user ? Color.FromRgb(165, 203, 225) : Color.FromRgb(110, 218, 230)), Margin = new Thickness(0, 0, 0, 5) });
        body.Children.Add(new TextBlock { Text = text, FontSize = 13, LineHeight = 19, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.AliceBlue });
        var bubble = new Border { Child = body, Tag = text.Length, Padding = new Thickness(12), CornerRadius = new CornerRadius(10), Margin = user ? new Thickness(32, 5, 0, 7) : new Thickness(0, 5, 12, 7),
            Background = new SolidColorBrush(user ? Color.FromRgb(28, 58, 78) : Color.FromRgb(16, 36, 53)) };
        _aiMessages.Children.Add(bubble); _aiChatCharacters += text.Length;
        while (_aiMessages.Children.Count > 24 || _aiChatCharacters > 24000)
        {
            if (_aiMessages.Children[0] is Border { Tag: int count }) { _aiChatCharacters -= count; }
            _aiMessages.Children.RemoveAt(0);
        }
        _aiChatScroll.ScrollToEnd(); return body;
    }
    private void ResetAdministrationChat()
    {
        if (_aiRequest is not null) { return; }
        _aiMessages.Children.Clear(); _aiChatContext.Clear(); _aiChatCharacters = 0; _aiChatQuestion = null; _aiPartialRows = []; _aiNeeds.Clear();
        _aiResumeQuestion = null; _aiWholeScope.IsChecked = false; _aiConsent.IsChecked = false;
        if (IsAdministrationAiOpen) { CaptureAdministrationAi(); }
        var welcome = AddAdministrationMessage("Nexalyt", "Bạn đang gặp vấn đề gì? Tôi sẽ đối chiếu danh sách và giúp bạn chọn bước xử lý.", false);
        if (_aiQuestionSuggestions.Parent is Panel previous) { previous.Children.Remove(_aiQuestionSuggestions); }
        welcome.Children.Add(_aiQuestionSuggestions); RefreshAdministrationSuggestions();
    }
    private void RefreshAdministrationSuggestions()
    {
        _aiQuestionSuggestions.Children.Clear(); _aiQuestionSuggestions.Visibility = Visibility.Visible;
        var selected = ServiceSections.SelectedIndex == 1 ? _model.ScheduledSelected?.Name : _model.ServiceSelected?.Display;
        var choices = new[]
        {
            ("Máy chậm, nên kiểm tra gì trước?", "Máy đang chậm. Dựa trên danh sách dịch vụ và tác vụ, tôi nên kiểm tra gì trước? Hãy phân biệt bằng chứng có sẵn với dữ liệu còn thiếu; đừng coi một mục đang chạy là nguyên nhân."),
            ("Mục nào đáng xem để giảm chạy nền?", "Những mục ứng dụng nào đáng xem xét khi tôi muốn giảm chạy nền? Ưu tiên ít ảnh hưởng tính năng. Hỏi nhu cầu trước khi khuyên thay đổi; không hứa lợi ích khi chưa đo."),
            (selected is null ? "Trước khi tắt, cần biết điều gì?" : "Tắt mục đang chọn có ảnh hưởng gì?",
             selected is null ? "Trước khi tắt dịch vụ hoặc tác vụ, tôi cần kiểm tra những gì để tránh mất tính năng? Nêu các bước ngắn gọn trong Nexalyt." :
                "Mục đang chọn: " + selected + ". Nó làm gì, phụ thuộc nào cần lưu ý và tắt nó sẽ ảnh hưởng tính năng nào? Nếu chưa biết nhu cầu thì hỏi tôi trước.")
        };
        for (var i = 0; i < choices.Length; i++)
        {
            var (label, question) = choices[i]; var selectedScope = i == 2 && selected is not null;
            var button = AiButton(""); button.HorizontalContentAlignment = HorizontalAlignment.Stretch; button.Margin = new Thickness(0, 0, 0, 6);
            button.Padding = new Thickness(10, 8, 10, 8); button.Background = new SolidColorBrush(Color.FromRgb(18, 42, 61)); button.BorderBrush = new SolidColorBrush(Color.FromRgb(40, 76, 98));
            var line = new DockPanel(); var arrow = new TextBlock { Text = "↗", Foreground = new SolidColorBrush(Color.FromRgb(106, 210, 224)), Margin = new Thickness(8, 0, 0, 0) };
            DockPanel.SetDock(arrow, Dock.Right); line.Children.Add(arrow); line.Children.Add(new TextBlock { Text = label, FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.AliceBlue }); button.Content = line;
            System.Windows.Automation.AutomationProperties.SetName(button, label);
            button.Click += (_, _) => { if (selectedScope) { _aiScope.SelectedIndex = 0; } _aiNeeds.Text = question; _aiNeeds.Focus(); _aiNeeds.CaretIndex = question.Length; };
            _aiQuestionSuggestions.Children.Add(button);
        }
    }
}
