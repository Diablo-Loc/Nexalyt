using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Nexalyt.Desktop;

internal sealed record DiagnosticsChatContext(bool System, string Title, string Evidence, bool Latency = false);
internal sealed record DiagnosticsChatMessage(string Title, string Text, bool User = false)
{
    public string Background => User ? "#30264C" : "#142B40";
    public string DisplayText => System.Text.RegularExpressions.Regex.Replace(
        Text.Replace("**", "", StringComparison.Ordinal).Replace(@"\le", "≤", StringComparison.Ordinal).Replace("$", "", StringComparison.Ordinal),
        @"(?m)^\s*[*-]\s+", "• ");
    public override string ToString() => Title;
}

// Three independent RAM-only conversations, one request at a time, using the existing bounded Google transport.
internal sealed class DiagnosticsConversation
{
    internal ObservableCollection<DiagnosticsChatMessage> Messages { get; } = [];
    internal string Draft { get; set; } = "";
    internal string? LastQuestion { get; set; }
    internal string? LastAnswer { get; set; }
    internal string? LastEvidence { get; set; }
    internal string? RetryQuestion { get; set; }
    internal string? RetryEvidence { get; set; }
    internal void Add(DiagnosticsChatMessage message)
    {
        Messages.Add(message);
        while (Messages.Count > 24 || Messages.Sum(m => m.Text.Length) > 24000) { Messages.RemoveAt(0); }
    }
}

public partial class DiagnosticsChatView : UserControl, IDisposable
{
    private readonly DiagnosticsConversation[] _conversations = [new(), new(), new()];
    private DiagnosticsChatContext _context = new(true, "Chẩn đoán toàn hệ thống", "Chưa có bằng chứng.");
    private int ConversationIndex => _context.Latency ? 2 : _context.System ? 0 : 1;
    private DiagnosticsConversation Current => _conversations[ConversationIndex];
    private GamingGemini? _client;
    private CancellationTokenSource? _request;
    private bool _disposed;
    private bool _refreshingModels;
    public DiagnosticsChatView() { InitializeComponent(); SizeChanged += (_, _) => FitPanel(); RefreshConnection(); ShowConversation(); }
    internal void SetContext(DiagnosticsChatContext context)
    {
        if (_disposed) { return; }
        Current.Draft = Question.Text;
        _context = context;
        ContextTitle.Text = context.Title; ContextTitle.ToolTip = context.Title; EvidencePreview.Text = context.Evidence;
        FirstSuggestion.Content = context.Latency ? "Kết quả này nói gì?" : "Nên thử gì trước?";
        FirstSuggestion.Tag = context.Latency ? "Giải thích ngắn kết quả đo độ trễ này, điểm đáng chú ý và việc nên kiểm tra đầu tiên. Phân biệt ISR-MSI50 và ISR67, không quy driver gây lỗi chỉ vì có đỉnh lớn." : "Với mục đang xem, tôi nên thử gì trước và làm sao biết đã cải thiện?";
        SecondSuggestion.Content = context.Latency ? "Kiểm tra lại thế nào?" : "Còn thiếu dữ liệu gì?";
        SecondSuggestion.Tag = context.Latency ? "Hướng dẫn một phép thử an toàn để kiểm chứng giả thuyết từ lần đo này; giữ guard, không tự đổi Windows hoặc bảo mật." : "Bằng chứng nào còn thiếu để phân biệt các nguyên nhân? Hướng dẫn ngắn, dễ làm.";
        ShowConversation();
    }
    private void ShowConversation()
    {
        Question.Text = Current.Draft; Messages.ItemsSource = Current.Messages;
        Welcome.Visibility = Current.Messages.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Status.Text = _request is null ? "" : "Đang trả lời… Bạn có thể bấm Dừng.";
    }
    private void FitPanel()
    {
        if (Parent is FrameworkElement parent)
        { ChatPanel.Width = Math.Clamp(parent.ActualWidth - 28, 200, 430); ChatPanel.Height = Math.Clamp(parent.ActualHeight - 28, 240, 600); }
    }
    private void OnLoaded(object sender, RoutedEventArgs args)
    { GeminiPreferences.Changed += RefreshConnection; RefreshConnection(); if (Parent is FrameworkElement parent) { parent.SizeChanged += ParentSizeChanged; } }
    private void OnUnloaded(object sender, RoutedEventArgs args)
    { GeminiPreferences.Changed -= RefreshConnection; if (Parent is FrameworkElement parent) { parent.SizeChanged -= ParentSizeChanged; } _request?.Cancel(); }
    private void ParentSizeChanged(object sender, SizeChangedEventArgs args) => FitPanel();
    private void OpenChat(object sender, RoutedEventArgs args)
    { Launcher.Visibility = Visibility.Collapsed; ChatPanel.Visibility = Visibility.Visible; FitPanel(); Question.Focus(); }
    private void CloseChat(object sender, RoutedEventArgs args)
    { Current.Draft = Question.Text; _request?.Cancel(); ChatPanel.Visibility = Visibility.Collapsed; Launcher.Visibility = Visibility.Visible; Launcher.Focus(); }
    private void OpenSettings(object sender, RoutedEventArgs args)
    { Current.Draft = Question.Text; if (Window.GetWindow(this) is MainWindow main) { main.OpenGeminiSettings(); } }
    private void RefreshConnection()
    {
        if (_disposed) { return; }
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(RefreshConnection); return; }
        _refreshingModels = true;
        try
        {
            Connection.ToolTip = GeminiPreferences.HasKey ? "Gemini đã có key · Mở Settings" : "Chưa có key · Mở Settings để kết nối";
            System.Windows.Automation.AutomationProperties.SetName(Connection, GeminiPreferences.HasKey ? "Cài đặt Gemini · Key đã lưu" : "Kết nối Gemini trong Settings");
            Connection.Foreground = GeminiPreferences.HasKey ? System.Windows.Media.Brushes.MediumAquamarine : System.Windows.Media.Brushes.LightSlateGray;
            Models.ItemsSource = GeminiPreferences.Models.Count > 0 ? GeminiPreferences.Models :
                new[] { new GeminiModelOption(GeminiPreferences.Model, GeminiPreferences.HasKey ? GeminiPreferences.Model + " · chưa tải danh mục" : "Chưa kết nối") };
            Models.SelectedValue = GeminiPreferences.Model;
            Models.IsEnabled = GeminiPreferences.HasKey && _request is null;
        }
        finally { _refreshingModels = false; }
    }
    private void ChooseModel(object sender, SelectionChangedEventArgs args)
    {
        if (_refreshingModels || _request is not null || !GeminiPreferences.HasKey || Models.SelectedItem is not GeminiModelOption model) { return; }
        try { GeminiPreferences.Save(GeminiPreferences.Key, model.Id); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        { Status.Text = "Chọn được model cho lượt này, nhưng chưa lưu được lựa chọn trên máy."; }
    }
    private void NewConversation(object sender, RoutedEventArgs args)
    {
        if (_request is not null) { Status.Text = "Bấm Dừng trước khi tạo cuộc trò chuyện mới."; return; }
        _conversations[ConversationIndex] = new(); ShowConversation();
    }
    private void Suggestion(object sender, RoutedEventArgs args)
    { if (sender is Button { Tag: string question }) { Question.Text = question; Question.Focus(); } }
    private void QuestionKeyDown(object sender, KeyEventArgs args)
    { if (args.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { args.Handled = true; SendQuestion(sender, args); } }
    private void CancelRequest(object sender, RoutedEventArgs args) => _request?.Cancel();
    private async void LoadModels(object sender, RoutedEventArgs args)
    {
        if (_request is not null) { return; }
        if (!GeminiPreferences.HasKey) { OpenSettings(sender, args); return; }
        var key = GeminiPreferences.Key;
        using var request = new CancellationTokenSource(); _request = request; SetBusy(true); Status.Text = "Đang tải model chat từ Google…";
        try
        {
            _client ??= new(); var models = await _client.ListModelsAsync(key, request.Token);
            if (!_disposed && key == GeminiPreferences.Key && !request.IsCancellationRequested)
            { GeminiPreferences.SetModels(models); Models.SelectedIndex = Math.Max(0, models.ToList().FindIndex(m => m.Id == GeminiPreferences.Model)); Status.Text = ""; }
        }
        catch (OperationCanceledException) { if (!_disposed) { Status.Text = "Đã dừng hoặc hết thời gian tải model. Có thể thử lại."; } }
        catch (Exception error) when (error is ArgumentException or InvalidDataException or HttpRequestException or IOException or JsonException or InvalidOperationException)
        { if (!_disposed) { Status.Text = ErrorMessage(error); } }
        finally { _request = null; if (!_disposed) { SetBusy(false); } }
    }
    private async void SendQuestion(object sender, RoutedEventArgs args)
    {
        if (_disposed || _request is not null) { return; }
        var question = Question.Text.Trim(); Current.Draft = Question.Text;
        if (question.Length is < 1 or > 1500) { Status.Text = "Nhập câu hỏi về mục đang xem, tối đa 1.500 ký tự."; return; }
        if (!GeminiPreferences.HasKey) { Status.Text = "Thêm key ở Settings; câu hỏi đang nhập được giữ lại."; OpenSettings(sender, args); return; }
        if (Models.SelectedItem is not GeminiModelOption model || !GamingGemini.IsModelId(model.Id))
        { Status.Text = "Bấm ↻ để tải và chọn model chat."; return; }
        var context = _context; var conversation = Current; var key = GeminiPreferences.Key;
        using var request = new CancellationTokenSource(); _request = request; SetBusy(true);
        if (conversation.RetryQuestion != question || conversation.RetryEvidence != context.Evidence)
        { conversation.Add(new("BẠN · " + context.Title, question, true)); }
        conversation.RetryQuestion = question; conversation.RetryEvidence = context.Evidence; RefreshMessages(conversation);
        Status.Text = "Gemini đang trả lời · tối đa 60 giây · không tự gửi lại.";
        try
        {
            _client ??= new();
            var sameContext = conversation.LastEvidence == context.Evidence;
            var answer = await _client.AskAsync(model.Id, key, context.Evidence, question,
                sameContext ? conversation.LastQuestion : null, sameContext ? conversation.LastAnswer : null, request.Token, context.System, latencyDiagnostics: context.Latency);
            request.Token.ThrowIfCancellationRequested();
            if (_disposed) { return; }
            conversation.LastQuestion = question; conversation.LastAnswer = answer; conversation.LastEvidence = context.Evidence; conversation.Draft = ""; conversation.RetryQuestion = null; conversation.RetryEvidence = null;
            conversation.Add(new("GEMINI · " + context.Title, answer));
            if (ReferenceEquals(conversation, Current)) { Question.Clear(); Status.Text = ""; }
        }
        catch (OperationCanceledException)
        { if (!_disposed) { conversation.Add(new("TRẠNG THÁI", "Đã dừng hoặc quá 60 giây. Câu hỏi được giữ lại. Google có thể đã xử lý yêu cầu; Nexalyt không tự gửi lại.")); } }
        catch (GeminiIncompleteException error)
        { if (!_disposed) { if (error.PartialText.Length > 0) { conversation.Add(new("GEMINI · CHƯA ĐẦY ĐỦ", error.PartialText)); } conversation.Add(new("TRẠNG THÁI", error.Message)); } }
        catch (Exception error) when (error is ArgumentException or InvalidDataException or HttpRequestException or IOException or JsonException or InvalidOperationException)
        { if (!_disposed) { conversation.Add(new("TRẠNG THÁI", ErrorMessage(error))); } }
        finally
        {
            _request = null;
            if (!_disposed)
            { SetBusy(false); RefreshMessages(conversation); if (ReferenceEquals(conversation, Current) && conversation.Draft.Length > 0) { Question.Text = conversation.Draft; Status.Text = "Chưa có trả lời đầy đủ · câu hỏi được giữ lại để sửa hoặc gửi lại."; } }
        }
    }
    private static string ErrorMessage(Exception error) => error is ArgumentException or InvalidDataException ? error.Message :
        error is HttpRequestException ? "Không kết nối được Google hoặc kết nối bị ngắt. Kiểm tra mạng rồi thử lại; không tự gửi trùng." :
        "Không đọc được phản hồi. Câu hỏi được giữ lại; Local Diagnosis vẫn dùng được.";
    private void RefreshMessages(DiagnosticsConversation conversation)
    { if (ReferenceEquals(conversation, Current)) { Welcome.Visibility = conversation.Messages.Count == 0 ? Visibility.Visible : Visibility.Collapsed; if (conversation.Messages.Count > 0) { Messages.ScrollIntoView(conversation.Messages[^1]); } } }
    private void SetBusy(bool busy)
    { Send.IsEnabled = !busy; Reload.IsEnabled = !busy; Question.IsReadOnly = busy; Models.IsEnabled = !busy && GeminiPreferences.HasKey; Cancel.Visibility = busy ? Visibility.Visible : Visibility.Collapsed; }
    public void Dispose()
    {
        if (_disposed) { return; }
        _disposed = true; _request?.Cancel(); GeminiPreferences.Changed -= RefreshConnection;
        if (Parent is FrameworkElement parent) { parent.SizeChanged -= ParentSizeChanged; }
        _client?.Dispose(); GC.SuppressFinalize(this);
    }
}
