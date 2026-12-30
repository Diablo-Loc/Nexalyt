using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;
using Nexalyt.Modules.Telemetry.Gaming;

namespace Nexalyt.Desktop;

public partial class GamingLabView : UserControl
{
    private GamingLabViewModel? _model;
    private bool _closing;
    private DiagnosticEventBatch? _windowsEvents;
    private CancellationTokenSource? _windowsEventRead;
    private Task? _windowsEventTask;
    private void RefreshWindowsCorrelation()
    {
        if (GameEventContext is null) { return; }
        var detail = _model is { AnalysisSession: { } session, AnalysisStream: { } stream } &&
            session.CaptureStartUtc is { } utc && session.ClockUncertaintySeconds is { } error &&
            FocusedEvent is { StartSeconds: { } start, EndSeconds: { } end }
            ? DiagnosticsAnalysis.EventContext(utc, start, end, error, _windowsEvents, stream.Stream.Application)
            : "Chọn mốc có thời gian ghi nhận để đối chiếu.";
        if (_model?.AnalysisSession?.ImportName is not null)
        { detail = "Nhật ký máy hiện tại · chưa xác minh cùng máy với phiên đã mở. " + detail; }
        GameEventContext.ToolTip = detail;
        GameEventContext.Text = detail.Contains("Không thấy sự kiện trong phần log", StringComparison.Ordinal)
            ? "Không thấy sự kiện gần mốc này trong phần nhật ký đã đọc."
            : detail.StartsWith("Khung UTC ", StringComparison.Ordinal) && detail.IndexOf("giây. ", StringComparison.Ordinal) is >= 0 and var at
                ? detail[(at + 6)..] : detail;
    }
    private async void ReadGamingWindowsEvents(object sender, RoutedEventArgs args)
    {
        if (_closing || _windowsEventRead is not null) { return; }
        using var stop = new CancellationTokenSource(); _windowsEventRead = stop;
        _windowsEvents = null;
        GameEventContext.ToolTip = null;
        GameEventRead.IsEnabled = false;
        GameEventContext.Text = "Đang đọc nhật ký Windows · tối đa 8 giây…";
        try
        {
            _windowsEventTask = ReadGamingWindowsEventsCoreAsync(stop.Token);
            await _windowsEventTask;
        }
        finally { _windowsEventRead = null; _windowsEventTask = null; if (!_closing) { GameEventRead.IsEnabled = true; } }
    }
    private async Task ReadGamingWindowsEventsCoreAsync(CancellationToken token)
    {
        try
        {
            var batch = await WindowsDiagnosticEvents.ReadAsync(token);
            if (_closing || token.IsCancellationRequested) { return; }
            _windowsEvents = batch; RefreshWindowsCorrelation();
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or UnauthorizedAccessException or System.Security.SecurityException or OperationCanceledException)
        { if (!_closing) { GameEventContext.Text = "Không đọc được nhật ký Windows trong lượt này."; } }
    }
    private MainViewModel? _sources;
    private GamingGemini? _gemini;
    private CancellationTokenSource? _questionLifetime;
    private sealed class ChatEntry(string role, string text, bool isUser = false, string? warning = null, string? measured = null) : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        public string Role { get; private set; } = role;
        public string DisplayText { get; private set; } = isUser ? text : FormatReply(text);
        public bool IsUser { get; } = isUser;
        public string? Warning { get; private set; } = warning;
        public string? Measured { get; private set; } = measured;
        public bool CanRetry { get; private set; }
        internal void Update(string author, string value, string? note = null, string? context = null, bool retry = false)
        {
            var layoutChanged = Role != author || Warning != note || Measured != context || CanRetry != retry;
            Role = author;
            DisplayText = FormatReply(value);
            Warning = note;
            Measured = context;
            CanRetry = retry;
            PropertyChanged?.Invoke(this, new(layoutChanged ? "" : nameof(DisplayText)));
        }
    }

    internal static string FormatReply(string text)
    {
        var plain = text.Replace("**", "", StringComparison.Ordinal).Replace("`", "", StringComparison.Ordinal)
            .Replace("cpu_busy_ms", "CPU Busy", StringComparison.OrdinalIgnoreCase)
            .Replace("cpu_wait_ms", "CPU Wait", StringComparison.OrdinalIgnoreCase)
            .Replace("gpu_busy_ms", "GPU Busy", StringComparison.OrdinalIgnoreCase)
            .Replace("gpu_wait_ms", "GPU Wait", StringComparison.OrdinalIgnoreCase)
            .Replace("disk_read_Bps", "tốc độ đọc toàn máy", StringComparison.OrdinalIgnoreCase)
            .Replace("disk_write_Bps", "tốc độ ghi toàn máy", StringComparison.OrdinalIgnoreCase);
        return System.Text.RegularExpressions.Regex.Replace(plain, @"(?m)^[ \t]*[*-][ \t]+", "• ");
    }
    private sealed class Conversation
    {
        internal System.Collections.ObjectModel.ObservableCollection<ChatEntry> Messages { get; } = [];
        internal List<GamingGemini.Turn> History { get; } = [];
        internal bool HistoryHasConfiguration { get; set; }
        internal string Draft { get; set; } = "";
        internal string? RetryQuestion { get; set; }
        internal long LastUsed { get; set; }
    }
    // A short chat history must not pin the retained frame and sensor arrays.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, object> _chatScopes = new();
    private readonly Dictionary<(object Session, object Stream, double? Start, double? End, GamingPatternKind? Kind, object? Reference, object? OtherStream, bool Confirmed), Conversation> _conversations = [];
    private GamingSpike? FocusedEvent
    {
        get
        {
            if (_model?.Spikes is not { Count: > 0 } events) { return null; }
            // AnalysisStream changes before WPF has rebound the list to the new range.
            return DiagnosisSpikes.SelectedItem is GamingSpike selected && events.Any(e => ReferenceEquals(e, selected))
                ? selected : events[0];
        }
    }
    private (object Session, object Stream, double? Start, double? End, GamingPatternKind? Kind, object? Reference, object? OtherStream, bool Confirmed)? ConversationKey
    {
        get
        {
            if (_model is not { AnalysisSession: { } session, AnalysisStream: { } stream }) { return null; }
            var focus = FocusedEvent;
            return (_chatScopes.GetOrCreateValue(session), _chatScopes.GetOrCreateValue(stream), focus?.StartSeconds, focus?.EndSeconds, focus?.PatternKind,
                _model.ComparisonAnalysisSession is { } other ? _chatScopes.GetOrCreateValue(other) : null,
                _model.ComparisonAnalysisStream is { } reference ? _chatScopes.GetOrCreateValue(reference) : null,
                _model.ComparisonConditionsConfirmed);
        }
    }
    private string ChatScope => FocusedEvent is { } spike ? $"Mốc {spike.Position} · {spike.DisplayTitle}"
        : _model?.HasEvidence == true ? "Phân tích khoảng đang xem" : "Chọn phiên ở tab Đo hiệu năng";
    private Conversation _conversation = new();
    private long _conversationSequence;
    internal (GamingSessionView? Session, GamingStreamView? Stream) DiagnosticContext => (_model?.AnalysisSession, _model?.AnalysisStream);
    internal (GamingSessionView? Session, GamingStreamView? Stream) WholeDiagnosticContext => (_model?.Session, _model?.Stream);
    internal bool ShowDiagnosticBenchmark(GamingSessionView session, GamingStreamView stream, GamingStreamView analysis)
    {
        if (_model?.UseDiagnosticSession(session, stream, analysis) != true) { return false; }
        LabTabs.SelectedIndex = 0; TimelineChart.Zoom(0); return true;
    }
    internal GamingTarget? CaptureTarget => _model?.IsCapturing == true ? _model.Target : null;
    internal bool IsCapturing => _model?.IsCapturing == true;
    internal bool HasUnsavedSessions => _model?.HasUnsavedSessions == true;
    internal bool IsStartingBenchmark => _startingBenchmark;
    internal Func<bool>? MaintenanceRunning { get; set; }

    private readonly System.Windows.Threading.DispatcherTimer _captureTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    public GamingLabView()
    {
        InitializeComponent();
        DiagnosisChart.TimeSelected += seconds =>
        {
            var closest = DiagnosisSpikes.Items.OfType<GamingSpike>().Where(p => p.StartSeconds.HasValue)
                .MinBy(p => (p.StartSeconds <= seconds && seconds < p.EndSeconds ? 0 : 1,
                    Math.Abs(p.StartSeconds!.Value - seconds)));
            if (closest is not null) { DiagnosisSpikes.SelectedItem = closest; }
        };
        ChatMessages.ItemsSource = _conversation.Messages;
        ChatMessages.PreviewMouseWheel += ScrollChat;
        ChatMessages.IsVisibleChanged += (_, _) => { if (!ChatMessages.IsVisible) { StopChatScroll(); } };
        ChatMessages.PreviewMouseDown += (_, _) => StopChatScroll();
        _captureTimer.Tick += (_, _) => _model?.UpdateCaptureTime();
        Unloaded += (_, _) => { _captureTimer.Stop(); _questionLifetime?.Cancel(); GamingAssistantPanel.Visibility = Visibility.Collapsed; };
        Loaded += (_, _) => { if (IsCapturing) { _captureTimer.Start(); } };
    }

    internal void Connect(MainViewModel sources)
    {
        _sources = sources;
        _model = new() { ConfirmUnsavedEviction = ConfirmSessionEvictionAsync, Overview = sources.Overview };
        sources.GamingHardwareSampled += ObserveGamingHardware;
        sources.ProcessResourcesSampled += _model.ObserveProcesses;
        sources.IntelCpuSampled += _model.ObserveIntelCpu;
        _model.PropertyChanged += SelectionChanged;
        DataContext = _model;
        GeminiPreferences.Changed += RefreshGeminiConnection;
        RefreshGeminiConnection();
    }

    private void ObserveGamingHardware(Nexalyt.Modules.Telemetry.HistoryFrame frame, IReadOnlyList<Nexalyt.Contracts.MetricObservation> intel)
        => _model?.ObserveHardware(frame, intel, _sources?.GamingCounters, _sources);

    internal async Task StopForCloseAsync()
    {
        _closing = true;
        _windowsEventRead?.Cancel();
        if (_sources is not null && _model is not null)
        {
            _sources.GamingHardwareSampled -= ObserveGamingHardware;
            _sources.ProcessResourcesSampled -= _model.ObserveProcesses;
            _sources.IntelCpuSampled -= _model.ObserveIntelCpu;
        }
        _questionLifetime?.Cancel();
        _gemini?.Dispose();
        GeminiPreferences.Changed -= RefreshGeminiConnection;
        await Task.WhenAll(_model?.CloseAsync() ?? Task.CompletedTask, _windowsEventTask ?? Task.CompletedTask);
    }

    internal void EnableCapture() => _model?.EnableCapture();
    internal void ShowDiagnosis() => DiagnosisTab.IsSelected = true;
    private void ReturnToMeasurement(object sender, RoutedEventArgs args) => LabTabs.SelectedIndex = 0;
    private void ToggleGamingAssistant(object sender, RoutedEventArgs args)
    {
        if (GamingAssistantPanel.IsVisible) { CloseGamingAssistant(sender, args); return; }
        GamingAssistantPanel.Visibility = Visibility.Visible;
        UpdateChatContext();
        if (SystemParameters.ClientAreaAnimation && RenderCapability.Tier > 0)
        {
            // Animate only the transform. No idle render loop or forced display refresh.
            AssistantOffset.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(18, 0, TimeSpan.FromMilliseconds(165))
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
        }
        if (GeminiPreferences.HasKey) { GeminiQuestion.Focus(); }
    }
    private ScrollViewer? _scrollingChat;
    private double _scrollFrom, _scrollTo;
    private long _scrollStart;
    private void ScrollChat(object sender, MouseWheelEventArgs args)
    {
        // Precision wheels and touchpads already deliver small deltas.
        if (!SystemParameters.ClientAreaAnimation || RenderCapability.Tier == 0 || Math.Abs(args.Delta) < 120 ||
            Keyboard.Modifiers != ModifierKeys.None || SystemParameters.WheelScrollLines <= 0) { return; }
        var viewer = _scrollingChat ?? FindChatScroller(ChatMessages);
        if (viewer is null || viewer.ScrollableHeight <= 0) { return; }
        args.Handled = true;
        _scrollFrom = viewer.VerticalOffset;
        var step = Math.Min(viewer.ViewportHeight, 24d * SystemParameters.WheelScrollLines);
        _scrollTo = Math.Clamp((_scrollingChat is null ? _scrollFrom : _scrollTo) - args.Delta / 120d * step, 0, viewer.ScrollableHeight);
        _scrollStart = Stopwatch.GetTimestamp();
        if (_scrollingChat is not null) { return; }
        _scrollingChat = viewer;
        CompositionTarget.Rendering += AnimateChatScroll;
    }

    private static ScrollViewer? FindChatScroller(DependencyObject node)
    {
        if (node is ScrollViewer viewer) { return viewer; }
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            if (FindChatScroller(VisualTreeHelper.GetChild(node, i)) is { } found) { return found; }
        }
        return null;
    }

    private void AnimateChatScroll(object? sender, EventArgs args)
    {
        if (_scrollingChat is not { IsVisible: true } viewer) { StopChatScroll(); return; }
        var t = Math.Min(1, Stopwatch.GetElapsedTime(_scrollStart).TotalMilliseconds / 120);
        viewer.ScrollToVerticalOffset(_scrollTo + (_scrollFrom - _scrollTo) * Math.Pow(1 - t, 3));
        if (t >= 1) { StopChatScroll(); }
    }

    private void StopChatScroll()
    {
        if (_scrollingChat is null) { return; }
        CompositionTarget.Rendering -= AnimateChatScroll;
        _scrollingChat = null;
    }

    private void AssistantKeyDown(object sender, KeyEventArgs args)
    {
        if (args.Key != Key.Escape || GeminiModel.IsDropDownOpen) { return; }
        args.Handled = true;
        if (LogDrawer.IsVisible) { LogDrawer.Visibility = Visibility.Collapsed; LogToggle.Focus(); }
        else { CloseGamingAssistant(sender, args); }
    }
    private void ToggleLogDrawer(object sender, RoutedEventArgs args) =>
        LogDrawer.Visibility = LogDrawer.IsVisible ? Visibility.Collapsed : Visibility.Visible;

    private void CloseGamingAssistant(object sender, RoutedEventArgs args)
    {
        _questionLifetime?.Cancel();
        LogDrawer.Visibility = GamingAssistantPanel.Visibility = Visibility.Collapsed;
        GamingGeminiLauncher.Focus();
    }

    private void UpdateChatContext()
    {
        var focus = FocusedEvent;
        ChatContext.Text = focus?.StartSeconds is { } time ? $"Gaming Lab  /  {time:0.##} s" : ChatScope;
        if (_model?.Pair?.Evidence is not null) { ChatContext.Text += "  ·  So sánh A/B"; }
        ChatContext.ToolTip = ChatScope;
        AskComparison.Visibility = _model?.Pair?.Evidence is null ? Visibility.Collapsed : Visibility.Visible;
        IncludeMachine.IsChecked = false;
        var setup = MachineProjection();
        IncludeMachine.Visibility = setup.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        IncludeMachine.ToolTip = "Gửi cho Google cùng câu hỏi này khi được chọn\n" + setup;
        WelcomeHeadline.Text = focus?.DisplayTitle ?? "Phân tích phiên game";
        WelcomeData.Text = focus is { DurationMilliseconds: not null, PatternKind: null, StartSeconds: not null }
            ? GamingDiagnosis.FrameCaption(focus) : _model?.DiagnosticTitle ?? "Mở một phiên để bắt đầu.";
        if (_questionLifetime is null) { GeminiAnswer.Text = ""; }
    }
    private void DiagnosisChannelChanged(object sender, SelectionChangedEventArgs args)
    {
        if (DiagnosisChart is not null && DiagnosisChannel.SelectedValue is string channel) { DiagnosisChart.Channel = channel; }
    }
    private void DiagnosisLayoutChanged(object sender, SizeChangedEventArgs args)
    {
        if (DiagnosisSolutionPanel is null) { return; }
        var narrow = args.NewSize.Width < 760;
        Grid.SetColumn(DiagnosisSolutionPanel, narrow ? 0 : 1);
        Grid.SetRow(DiagnosisSolutionPanel, narrow ? 1 : 0);
        Grid.SetColumnSpan(DiagnosisProofPanel, narrow ? 2 : 1);
        Grid.SetColumnSpan(DiagnosisSolutionPanel, narrow ? 2 : 1);
        DiagnosisProofPanel.Margin = narrow ? new(0, 0, 0, 12) : new(0, 0, 7, 0);
        DiagnosisSolutionPanel.Margin = narrow ? new(0) : new(7, 0, 0, 0);
        GamingAssistantPanel.Width = Math.Max(0, Math.Min(args.NewSize.Width - 12, Math.Clamp(args.NewSize.Width * .60, 640, 820)));
        GeminiQuestion.MaxHeight = Math.Clamp(args.NewSize.Height * .2, 50, 140);
        LogDrawer.MaxHeight = Math.Clamp(args.NewSize.Height * .2, 52, 150);
    }
    internal void StopForPowerTransition() => _model?.Stop("Đã dừng do máy chuyển trạng thái nguồn.");

    private bool _gpuChannelPreferred;
    private void SelectionChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(GamingLabViewModel.ComparisonAnalysisStream)) { SetComparisonFields(); }
        if (args.PropertyName == nameof(GamingLabViewModel.ComparisonConditionsConfirmed))
        {
            _questionLifetime?.Cancel();
            SelectConversation();
            return;
        }
        if (args.PropertyName != nameof(GamingLabViewModel.AnalysisStream)) { return; }
        var preferGpu = _model?.AnalysisStream?.Stream.Timeline.Any(p => p.Timing.GpuBusy.HasValue || p.Timing.GpuWait.HasValue) == true;
        var points = _model?.AnalysisSession?.Hardware.Timeline ?? [];
        foreach (var item in DiagnosisChannel.Items.OfType<ComboBoxItem>())
        {
            if (item.Tag is not ("Hotspot" or "Junction" or "GpuMemoryTemp" or "BoardHeat" or "StorageHeat")) { continue; }
            var present = GamingDiagnosticChart.HasThermalChannel(points, (string)item.Tag);
            if (!present && item.IsSelected) { DiagnosisChannel.SelectedValue = "Thermal"; }
            item.Visibility = present ? Visibility.Visible : Visibility.Collapsed;
            item.IsEnabled = present;
        }
        if (preferGpu != _gpuChannelPreferred)
        {
            if (preferGpu && DiagnosisChannel.SelectedValue is "Io") { DiagnosisChannel.SelectedValue = "GpuTime"; }
            if (!preferGpu && DiagnosisChannel.SelectedValue is "GpuTime") { DiagnosisChannel.SelectedValue = "Io"; }
            _gpuChannelPreferred = preferGpu;
        }
        AnalysisError.Text = string.Empty;
        SetAnalysisFields();
        RefreshWindowsCorrelation();
    }

    private void SetAnalysisFields()
    {
        AnalysisFrom.Text = (_model?.AnalysisPlotStart ?? 0).ToString("0.##", CultureInfo.CurrentCulture);
        AnalysisTo.Text = _model is { AnalysisDuration: > 0 } model
            ? (Math.Ceiling(model.AnalysisPlotEnd * 100) / 100).ToString("0.##", CultureInfo.CurrentCulture) : "";
    }

    private void OpenAnalysisRange(object sender, RoutedEventArgs args)
    {
        DiagnosisTab.IsSelected = true;
        AnalysisFrom.Focus();
    }

    private void ApplyAnalysisRange(object sender, RoutedEventArgs args)
    {
        if (_model is not { } model) { return; }
        static bool Parse(string value, out double seconds) =>
            double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out seconds) ||
            double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out seconds);
        AnalysisError.Text = Parse(AnalysisFrom.Text.Trim(), out var start) && Parse(AnalysisTo.Text.Trim(), out var end)
            ? model.SetAnalysisRange(start, end) ?? string.Empty : "Nhập hai mốc thời gian bằng giây.";
    }

    private void ResetAnalysisRange(object sender, RoutedEventArgs args) => _model?.ClearAnalysisRange();

    private void SetComparisonFields()
    {
        if (_model is not { } model) { return; }
        static string Number(double n) => (Math.Ceiling(n * 100) / 100).ToString("0.##", CultureInfo.CurrentCulture);
        CompareCurrentFrom.Text = Number(model.AnalysisStream?.Stream.AnalysisStartSeconds ?? 0);
        CompareCurrentTo.Text = Number(model.AnalysisStream?.Stream.AnalysisEndSeconds ?? model.AnalysisDuration);
        CompareReferenceFrom.Text = Number(model.ComparisonAnalysisStream?.Stream.AnalysisStartSeconds ?? 0);
        CompareReferenceTo.Text = Number(model.ComparisonAnalysisStream?.Stream.AnalysisEndSeconds ?? model.ComparisonDuration);
        ComparisonError.Text = "";
    }

    private void ApplyComparisonScopes(object sender, RoutedEventArgs args)
    {
        static bool Parse(string text, out double number) => double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.CurrentCulture, out number) ||
            double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number);
        var error = Parse(CompareCurrentFrom.Text, out var start) && Parse(CompareCurrentTo.Text, out var end) &&
            Parse(CompareReferenceFrom.Text, out var otherStart) && Parse(CompareReferenceTo.Text, out var otherEnd)
            ? _model?.SetComparisonScopes(start, end, otherStart, otherEnd) : "Nhập bốn mốc thời gian bằng giây.";
        ComparisonError.Text = error ?? "";
    }

    private void ResetComparisonScopes(object sender, RoutedEventArgs args)
    { _model?.ClearAnalysisRange(both: true); }

    private void SelectConversation()
    {
        StopChatScroll();
        _conversation.Draft = GeminiQuestion.Text;
        if (ConversationKey is { } key)
        {
            if (!_conversations.TryGetValue(key, out var conversation))
            {
                if (_conversations.Count >= 8) { _conversations.Remove(_conversations.MinBy(pair => pair.Value.LastUsed).Key); }
                _conversations.Add(key, conversation = new());
            }
            conversation.LastUsed = ++_conversationSequence;
            _conversation = conversation;
        }
        else { _conversation = new(); }
        GeminiQuestion.Text = _conversation.Draft;
        ChatMessages.ItemsSource = _conversation.Messages;
        ChatWelcome.Visibility = _conversation.Messages.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateChatContext();
        GeminiAnswer.Text = "";
    }

    private void AddChat(Conversation conversation, ChatEntry message)
    {
        // The local thread is bounded separately from the shorter follow-up context.
        while (conversation.Messages.Count >= 24) { conversation.Messages.RemoveAt(0); }
        conversation.Messages.Add(message);
        if (ReferenceEquals(conversation, _conversation))
        {
            ChatWelcome.Visibility = Visibility.Collapsed;
            ChatMessages.ScrollIntoView(message);
            // Bring the beginning of a long answer into view, not its last line.
            if (!message.IsUser)
            {
                Dispatcher.InvokeAsync(() =>
                {
                    if (ReferenceEquals(conversation, _conversation) && conversation.Messages.LastOrDefault() == message &&
                        ChatMessages.ItemContainerGenerator.ContainerFromIndex(conversation.Messages.Count - 1) is ListBoxItem item &&
                        item.ActualHeight > ChatMessages.ActualHeight)
                    { item.BringIntoView(new Rect(0, 0, 1, 1)); }
                }, System.Windows.Threading.DispatcherPriority.Loaded);
            }
        }
    }

    private void SpikesRebound(object sender, System.Windows.Data.DataTransferEventArgs args)
    {
        // The selector can retain a value-equal spike from a different session.
        if (args.Property == ItemsControl.ItemsSourceProperty && sender is ListBox { Items.Count: > 0 } list &&
            !ReferenceEquals(list.SelectedItem, list.Items[0]))
        {
            list.SelectedIndex = -1;
            list.SelectedIndex = 0;
        }
    }

    private void DiagnosisSpikeChanged(object sender, SelectionChangedEventArgs args)
    {
        // WPF may clear selection after the derived ItemsSource is replaced on a range/session change.
        if (sender is ListBox { SelectedIndex: < 0, Items.Count: > 0 } list)
        { list.SelectedIndex = 0; }
        RefreshWindowsCorrelation();
        if (GeminiQuestion is not null)
        {
            _questionLifetime?.Cancel();
            SelectConversation();
        }
    }

    private void NewGeminiConversation(object sender, RoutedEventArgs args)
    {
        _questionLifetime?.Cancel();
        if (ConversationKey is { } key) { _conversations.Remove(key); }
        SelectConversation();
    }

    private void UseGeminiSuggestion(object sender, RoutedEventArgs args)
    {
        if (_questionLifetime is not null) { return; }
        if (sender is Button { Tag: string question }) { GeminiQuestion.Text = question; if (!EnsureGeminiKey()) { return; } GeminiQuestion.Focus(); GeminiQuestion.CaretIndex = question.Length; }
    }

    private void GeminiQuestionKeyDown(object sender, KeyEventArgs args)
    {
        if (args.Key == Key.Enter && Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Control)
        { args.Handled = true; if (!args.IsRepeat) { AskGemini(sender, args); } }
    }

    private void CancelGemini(object sender, RoutedEventArgs args) => _questionLifetime?.Cancel();

    private void RetryChat(object sender, RoutedEventArgs args)
    {
        if (sender is not Button { DataContext: ChatEntry entry } || _questionLifetime is not null ||
            entry != _conversation.Messages.LastOrDefault() || _conversation.RetryQuestion is not { } pending) { return; }
        if (GeminiQuestion.Text.Trim() is { Length: > 0 } draft && draft != pending)
        { GeminiAnswer.Text = "Bạn đang soạn câu khác. Gửi hoặc xóa câu đó trước khi thử lại."; return; }
        GeminiQuestion.Text = pending;
        AskGemini(sender, args);
    }

    private string MachineProjection() => GamingDiagnosis.MachineEvidence(_model?.AnalysisSession?.Machine,
        _model?.Pair?.Evidence is null ? null : _model.ComparisonAnalysisSession?.Machine);

    private async void AskGemini(object sender, RoutedEventArgs args)
    {
        if (_closing || _questionLifetime is not null || _model is not { AnalysisSession: { } session, AnalysisStream: { Metrics: not null } stream }) { return; }
        var question = GeminiQuestion.Text.Trim();
        if (question.Length is < 1 or > GamingGemini.MaxGameQuestion) { GeminiQuestion.Focus(); return; }
        if (!EnsureGeminiKey()) { return; }
        var selectedModel = (GeminiModel.SelectedItem as GeminiModelOption)?.Id ?? GeminiPreferences.Model;
        if (!GamingGemini.IsModelId(selectedModel)) { GeminiAnswer.Text = "Chọn model trong Cài đặt Gemini."; return; }
        using var cancellation = new CancellationTokenSource();
        var conversation = _conversation;
        var focus = FocusedEvent;
        var key = GeminiPreferences.Key;
        var pair = _model.Pair;
        var machine = IncludeMachine.IsChecked == true ? MachineProjection() : "";
        IncludeMachine.IsEnabled = false;
        // A user who deselects sharing must not re-send specs echoed in previous answers.
        if (machine.Length == 0 && conversation.HistoryHasConfiguration)
        { conversation.History.Clear(); conversation.HistoryHasConfiguration = false; }
        _questionLifetime = cancellation;
        GeminiSend.Visibility = Visibility.Collapsed;
        GeminiCancel.Visibility = Visibility.Visible;
        GeminiAnswer.Text = "";
        GeminiModel.IsEnabled = false;
        LogDrawer.Visibility = Visibility.Collapsed;
        conversation.Draft = "";
        GeminiQuestion.Clear();
        GeminiQuestion.Focus();
        if (conversation.Messages.LastOrDefault() is { CanRetry: true } errorEntry)
        {
            if (conversation.RetryQuestion == question) { conversation.Messages.RemoveAt(conversation.Messages.Count - 1); }
            else { errorEntry.Update("Chưa gửi được", errorEntry.DisplayText); }
        }
        if (conversation.RetryQuestion != question) { AddChat(conversation, new("Bạn", question, true)); }
        conversation.RetryQuestion = question;
        var answer = new ChatEntry("Gemini", "Đang đọc phiên đo…");
        AddChat(conversation, answer);
        void Unavailable(string message)
        {
            if (pair is { Readings.Length: > 0 } && !cancellation.IsCancellationRequested)
            { answer.Update("Nexalyt · So sánh tại máy", pair.LocalReport, message, pair.MeasurementText, retry: true); }
            else { answer.Update("Gemini", message, retry: true); }
        }
        var progress = new Progress<GamingGemini.ChatProgress>(part =>
        {
            if (_questionLifetime != cancellation || cancellation.IsCancellationRequested || conversation != _conversation) { return; }
            var viewer = FindChatScroller(ChatMessages);
            var follow = viewer is not null && viewer.ScrollableHeight - viewer.VerticalOffset < 32 && _scrollingChat is null;
            if (pair is not null && part.Draft is { } draft && GamingDiagnosis.PairConflict(pair, FormatReply(draft)) is not null)
            { answer.Update("Nexalyt", pair.LocalReport, "Đang kiểm tra nhận định của Gemini…"); }
            else { answer.Update("Gemini", part.Retrying ? "Google đang bận. Đang thử lại một lần…" : part.Draft ?? ""); }
            if (follow)
            {
                // Reveal the growing reply until its first line reaches the top. Leave manual scrolling alone.
                Dispatcher.InvokeAsync(() =>
                {
                    if (conversation == _conversation && conversation.Messages.LastOrDefault() == answer &&
                        _scrollingChat is null && ChatMessages.ItemContainerGenerator.ContainerFromItem(answer) is ListBoxItem item)
                    {
                        var top = item.TranslatePoint(new Point(), viewer!).Y;
                        if (top > 0) { viewer!.ScrollToVerticalOffset(Math.Min(viewer.ScrollableHeight, viewer.VerticalOffset + top)); }
                    }
                }, System.Windows.Threading.DispatcherPriority.Loaded);
            }
        });
        try
        {
            _gemini ??= new();
            // Project immutable saved data off the dispatcher. Do not collect anything on send.
            var evidence = await Task.Run(() => GamingDiagnosis.SelectedEvidence(session, stream, focus, pair), cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            if (machine.Length > 0)
            { evidence += "\nCấu hình lúc đo, không xác định GPU render.\n" + machine; }
            var reply = await _gemini.AskAsync(selectedModel, key, evidence, question, null, null, cancellation.Token,
                gameHistory: conversation.History, progress: progress);
            cancellation.Token.ThrowIfCancellationRequested();
            if (pair is not null && GamingDiagnosis.PairConflict(pair, FormatReply(reply)) is { } conflict)
            {
                answer.Update("Nexalyt", pair.LocalReport,
                    "Gemini nhận định ngược số đo. " + conflict, pair.MeasurementText);
                conversation.RetryQuestion = null;
                return;
            }
            string? discrepancy = null;
            string? measuredContext = null;
            if (focus is { PatternKind: null, DurationMilliseconds: not null, StartSeconds: not null })
            {
                discrepancy = GamingDiagnosis.CheckClaim(focus, FormatReply(reply));
                measuredContext = GamingDiagnosis.FrameContext(session, stream, focus);
                if (measuredContext.Length == 0) { measuredContext = GamingDiagnosis.FrameCaption(focus); }
            }
            if (discrepancy is null)
            {
                if (conversation.History.Count >= 8) { conversation.History.RemoveAt(0); }
                conversation.History.Add(new(question, reply));
                conversation.HistoryHasConfiguration |= machine.Length > 0;
            }
            conversation.RetryQuestion = null;
            if (pair is { Readings.Length: > 0 })
            { measuredContext = pair.MeasurementText + (measuredContext is null ? "" : "\n\nMốc của A · " + measuredContext); }
            answer.Update("Gemini", reply, discrepancy, measuredContext);
        }
        catch (OperationCanceledException)
        {
            Unavailable(cancellation.IsCancellationRequested ? "Đã dừng." : "Google chưa phản hồi sau 60 giây.");
        }
        catch (GeminiIncompleteException error)
        {
            if (pair is { Readings.Length: > 0 }) { Unavailable("Phản hồi Gemini bị ngắt."); }
            else { answer.Update("Gemini", error.PartialText, "Phản hồi bị ngắt trước khi hoàn tất.", retry: true); }
        }
        catch (Exception error) when (error is ArgumentException or InvalidDataException or HttpRequestException or IOException or JsonException or InvalidOperationException)
        {
            var message = error is ArgumentException or InvalidDataException ? error.Message
                : error is HttpRequestException ? "Không kết nối được Google. Kiểm tra mạng rồi thử lại."
                : "Phản hồi bị gián đoạn.";
            Unavailable(message);
        }
        finally
        {
            _questionLifetime = null;
            IncludeMachine.IsChecked = false;
            IncludeMachine.IsEnabled = true;
            GeminiModel.IsEnabled = GeminiPreferences.HasKey;
            GeminiSend.Visibility = Visibility.Visible;
            GeminiCancel.Visibility = Visibility.Collapsed;
            if (conversation == _conversation && conversation.RetryQuestion is not null && GeminiQuestion.Text.Length == 0)
            { GeminiQuestion.Text = question; GeminiQuestion.CaretIndex = question.Length; }
        }
    }
    private bool _updatingGeminiModels;
    private void RefreshGeminiConnection()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(RefreshGeminiConnection); return; }
        _updatingGeminiModels = true;
        try
        {
            GeminiConnection.ToolTip = GeminiPreferences.HasKey ? "Cài đặt Gemini" : "Kết nối Gemini trong Cài đặt";
            GeminiConnection.Foreground = GeminiPreferences.HasKey ? Brushes.LightSteelBlue : Brushes.Gold;
            GeminiModel.ItemsSource = GeminiPreferences.Models.Count > 0 ? GeminiPreferences.Models :
                new[] { new GeminiModelOption(GeminiPreferences.Model, GeminiPreferences.HasKey ? GeminiPreferences.Model : "Chọn model") };
            GeminiModel.SelectedValue = GeminiPreferences.Model;
            GeminiModel.IsEnabled = GeminiPreferences.HasKey && _questionLifetime is null;
            if (GeminiPreferences.HasKey && GeminiAnswer.Text.StartsWith("Thêm API key ở Settings", StringComparison.Ordinal))
            { GeminiAnswer.Text = ""; }
        }
        finally { _updatingGeminiModels = false; }
    }
    private bool EnsureGeminiKey()
    {
        if (GeminiPreferences.HasKey) { return true; }
        GeminiAnswer.Text = "Thêm API key ở Settings để dùng Gemini; nội dung đang nhập được giữ lại.";
        OpenGeminiSettings(this, new RoutedEventArgs()); return false;
    }
    private void OpenGeminiSettings(object sender, RoutedEventArgs args)
    { if (Window.GetWindow(this) is MainWindow main) { main.OpenGeminiSettings(); } }
    private void ChatFocus(object sender, KeyboardFocusChangedEventArgs args)
    { if (!GeminiPreferences.HasKey) { args.Handled = true; EnsureGeminiKey(); } }
    private void ChooseGeminiModel(object sender, SelectionChangedEventArgs args)
    {
        if (_updatingGeminiModels || GeminiModel.SelectedItem is not GeminiModelOption model || !GeminiPreferences.HasKey) { return; }
        try { GeminiPreferences.Save(GeminiPreferences.Key, model.Id); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException or ArgumentException)
        { GeminiAnswer.Text = "Model đã chọn dùng cho lượt gửi này; chưa lưu được lựa chọn trên máy."; }
    }
    private bool _loadedTargets;

    private async void OnTargetsOpened(object sender, EventArgs args)
    {
        if (_loadedTargets || _model is not { CanOperate: true } model || sender is not ComboBox selector) { return; }
        _loadedTargets = true;
        await model.RefreshTargetsAsync();
        if (selector.IsVisible && selector.IsKeyboardFocusWithin && model.CanOperate) { selector.IsDropDownOpen = true; }
    }

    private async void RefreshTargets(object sender, RoutedEventArgs args)
    { if (_model is { } model) { await model.RefreshTargetsAsync(); } }

    private void ToggleSessions(object sender, RoutedEventArgs args)
    {
        if (sender is ToggleButton { IsChecked: true }) { ShowSessions(); }
        else { SessionPopup.IsOpen = false; }
    }

    private void ShowSessions()
    {
        if (_closing || !IsVisible) { return; }
        var anchor = DiagnosisTab.IsSelected ? AnalysisSessions : TraceTools;
        SessionPopup.PlacementTarget = anchor;
        SessionPopup.DataContext = DataContext;
        anchor.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
        SessionPopup.IsOpen = true;
    }

    private void OnSessionPopupClosed(object? sender, EventArgs args)
    {
        if (SessionPopup.PlacementTarget is ToggleButton anchor)
        { anchor.SetCurrentValue(ToggleButton.IsCheckedProperty, false); }
    }

    private void OnSessionPopupOpened(object? sender, EventArgs args)
    {
        SessionScroll.ScrollToHome();
        SetComparisonFields();
        FrameOptions.IsExpanded = false;
        ImportSessionButton.Focus();
    }

    private void OnDurationPopupOpened(object? sender, EventArgs args)
    {
        CustomDurationPanel.Visibility = Visibility.Collapsed;
        DurationError.Visibility = Visibility.Collapsed;
        if (DurationOptions.Children[0] is Button first) { first.Focus(); }
    }

    private void OnPopupKeyDown(object sender, KeyEventArgs args)
    {
        if (args.Key != Key.Escape) { return; }
        // Let the combo box dismiss its own list first.
        for (var source = args.OriginalSource as DependencyObject; source is Visual; source = VisualTreeHelper.GetParent(source))
        {
            if (source is ComboBox { IsDropDownOpen: true }) { return; }
        }
        args.Handled = true;
        if (DurationPopup.IsOpen) { CloseDuration(); }
        else { CloseSessions(sender, args); }
    }

    private void CloseSessions(object sender, RoutedEventArgs args)
    {
        SessionPopup.IsOpen = false;
        SessionPopup.PlacementTarget?.Focus();
    }

    private void OnViewSession(object sender, SelectionChangedEventArgs args)
    {
        if (_model is { } model && sender is ComboBox { SelectedItem: GamingSessionView session } selector && (selector.IsDropDownOpen || selector.IsKeyboardFocusWithin))
        {
            if (ReferenceEquals(session, model.Comparison)) { model.SwapSessions(); }
            else { model.Session = session; }
        }
    }

    private void OnCompareSession(object sender, SelectionChangedEventArgs args)
    {
        if (_model is { } model && sender is ComboBox { SelectedItem: GamingSessionView session } selector && (selector.IsDropDownOpen || selector.IsKeyboardFocusWithin))
        { model.Comparison = session; }
    }

    private void ClearComparison(object sender, RoutedEventArgs args)
    { if (_model is { } model) { model.Comparison = null; } }

    private async void ImportTrace(object sender, RoutedEventArgs args)
    {
        if (_model is not { CanOperate: true } model) { return; }
        var reference = sender is Button { Tag: "B" };
        SessionPopup.IsOpen = false;
        var dialog = new OpenFileDialog
        {
            Title = reference ? "Mở tệp đối chiếu B" : "Mở tệp phiên A",
            Filter = "Phiên Nexalyt / CSV (*.nxbench;*.csv)|*.nxbench;*.csv|Phiên Nexalyt (*.nxbench)|*.nxbench|CSV PresentMon (*.csv)|*.csv",
            CheckFileExists = true,
            InitialDirectory = model.BenchmarkFolder()
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) { ShowSessions(); return; }
        await OpenSessionAsync(model, dialog.FileName, reference);
    }

    private async Task OpenSessionAsync(GamingLabViewModel model, string path, bool reference)
    {
        var previous = reference ? model.Comparison : model.Session;
        await model.ImportAsync(path, reference);
        if (!ReferenceEquals(_model, model) || !IsVisible || _closing) { return; }
        if (ReferenceEquals(previous, reference ? model.Comparison : model.Session)) { ShowSessions(); }
        else { SessionPopup.IsOpen = false; }
    }

    private async void ReloadSession(object sender, RoutedEventArgs args)
    {
        if (_model is not { CanOperate: true } model) { return; }
        var reference = sender is Button { Tag: "B" };
        if ((reference ? model.Comparison : model.Session)?.ReloadPath is { } path)
        { await OpenSessionAsync(model, path, reference); }
    }

    private void SwapSessions(object sender, RoutedEventArgs args) => _model?.SwapSessions();

    private async void ChooseTraceFolder(object sender, RoutedEventArgs args)
    {
        if (_model is not { CanOperate: true } model) { return; }
        SessionPopup.IsOpen = false;
        var picker = new OpenFolderDialog { Title = "Chọn thư mục chứa phiên benchmark hoặc CSV", InitialDirectory = model.BenchmarkFolder() };
        if (picker.ShowDialog(Window.GetWindow(this)) == true) { await model.LoadTraceFolderAsync(picker.FolderName); }
        ShowSessions();
    }

    private async void RefreshFolder(object sender, RoutedEventArgs args)
    { if (_model is { CanOperate: true } model) { await model.RefreshFolderAsync(); } }

    private async void OpenSelectedTrace(object sender, RoutedEventArgs args)
    {
        if (_model is not { CanOperate: true, SelectedTrace: { } trace } model) { return; }
        await OpenSessionAsync(model, trace.Path, sender is Button { Tag: "B" });
    }

    private void ChooseDuration(object sender, RoutedEventArgs args)
    {
        if (_model is not { CanOperate: true } model || sender is not Button { Tag: string value } ||
            !int.TryParse(value, CultureInfo.InvariantCulture, out var seconds) || !GamingCapture.IsValidDuration(seconds)) { return; }
        model.CaptureDuration = seconds;
        CloseDuration();
    }

    private void ShowCustomDuration(object sender, RoutedEventArgs args)
    {
        if (_model is not { CanOperate: true } model) { return; }
        CustomDurationInput.Text = model.CaptureDuration.ToString(CultureInfo.InvariantCulture);
        CustomDurationPanel.Visibility = Visibility.Visible;
        CustomDurationInput.Focus();
        CustomDurationInput.SelectAll();
    }

    private void ApplyCustomDuration(object sender, RoutedEventArgs args)
    {
        if (_model is not { CanOperate: true } model) { return; }
        if (!int.TryParse(CustomDurationInput.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) ||
            !GamingCapture.IsValidDuration(seconds))
        {
            DurationError.Visibility = Visibility.Visible;
            CustomDurationInput.Focus();
            return;
        }
        model.CaptureDuration = seconds;
        CloseDuration();
    }

    private void OnCustomDurationKeyDown(object sender, KeyEventArgs args)
    { if (args.Key == Key.Enter) { args.Handled = true; ApplyCustomDuration(sender, args); } }

    private void CloseDuration()
    {
        DurationToggle.SetCurrentValue(ToggleButton.IsCheckedProperty, false);
        DurationToggle.Focus();
    }

    private bool _startingBenchmark;

    private async void StartCapture(object sender, RoutedEventArgs args) => await StartBenchmarkAsync();

    private async Task StartBenchmarkAsync()
    {
        if (_startingBenchmark || _model is not { CanStart: true } model) { return; }
        if (MaintenanceRunning?.Invoke() == true)
        {
            ProductMessage.Show(Window.GetWindow(this), "Chờ tác vụ bảo trì hoàn tất trước khi bắt đầu benchmark.",
                "Benchmark", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        _startingBenchmark = true;
        var previousSession = model.Session;
        var gpuTiming = AppPreferences.Current.BenchmarkGpuTiming;
        var investigate = InvestigateNext.IsChecked == true;
        InvestigateNext.IsChecked = false;
        _captureTimer.Start();
        try
        {
            if (!model.CanTryWithPermission) { await model.StartAsync(gpuTiming: gpuTiming, investigate: investigate); }
            if (model.CanTryWithPermission && model.Target is { } target)
            {
                var consent = ProductMessage.Show(Window.GetWindow(this),
                    (investigate ? "Phiên truy vết có thể hiện riêng yêu cầu quyền cho LatencyHost và bộ thu khung hình. " : "") +
                    $"Windows cần quyền bổ sung để thu khung hình cho {target.Name} trong {model.DurationLabel}{(gpuTiming ? " · GPU Busy / Wait" : "")}. Tiếp tục để Windows hỏi xác nhận? Chỉ bộ thu được cấp quyền, Nexalyt vẫn chạy quyền thường.",
                    "Cấp quyền thu benchmark", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
                if (consent == MessageBoxResult.Yes) { await model.StartAsync(elevated: true, gpuTiming: gpuTiming, investigate: investigate); }
            }
        }
        finally { _captureTimer.Stop(); _model?.UpdateCaptureTime(); _startingBenchmark = false; }
        if (!_closing && !ReferenceEquals(previousSession, model.Session) && model.Session is { Source: "Live ETW" })
        {
            var save = ProductMessage.Show(Window.GetWindow(this),
                "Phiên benchmark đã kết thúc. Bạn có muốn lưu để mở lại và so sánh sau này? Chọn Không để giữ tạm trong RAM.",
                "Lưu phiên benchmark", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes);
            if (save == MessageBoxResult.Yes) { await SaveCurrentSessionAsync(); }
        }
    }

    private async void SaveSession(object sender, RoutedEventArgs args) => await SaveCurrentSessionAsync();

    private async Task<bool> ConfirmSessionEvictionAsync(GamingSessionView oldest)
    {
        if (_closing) { return false; }
        var choice = ProductMessage.Show(Window.GetWindow(this),
            $"Đã có bốn phiên trong RAM. Phiên {oldest.Label} chưa có bản lưu còn truy cập được.\nCó: lưu phiên cũ rồi tiếp tục.\nKhông: bỏ phiên đó khỏi RAM.\nHủy: giữ nguyên, chưa mở phiên mới.",
            "Giữ phiên benchmark chưa lưu", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
        if (choice == MessageBoxResult.No) { return true; }
        if (choice != MessageBoxResult.Yes) { return false; }
        await SaveCurrentSessionAsync(oldest);
        return oldest.SavedPath is { } path && File.Exists(path);
    }
    private async Task SaveCurrentSessionAsync(GamingSessionView? selected = null)
    {
        if (_model is not { CanSaveSession: true } model || (selected ?? model.Session) is not { } session) { return; }
        var name = string.Concat(session.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        var dialog = new SaveFileDialog
        {
            Title = "Lưu phiên benchmark",
            Filter = "Phiên benchmark Nexalyt (*.nxbench)|*.nxbench",
            DefaultExt = ".nxbench",
            AddExtension = true,
            OverwritePrompt = true,
            InitialDirectory = model.BenchmarkFolder(),
            FileName = $"{name}_{session.At:yyyyMMdd_HHmmss}.nxbench"
        };
        dialog.FileOk += (_, e) =>
        {
            if (!File.Exists(dialog.FileName)) { return; }
            e.Cancel = true;
            ProductMessage.Show(Window.GetWindow(this), "Tên tệp đã tồn tại. Chọn tên mới để giữ nguyên phiên cũ.", "Chọn tên khác", MessageBoxButton.OK, MessageBoxImage.Information);
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) { return; }
        await model.SaveSessionAsync(dialog.FileName, session);
        if (session.SavedPath != Path.GetFullPath(dialog.FileName))
        { ProductMessage.Show(Window.GetWindow(this), model.Status + "\nPhiên vẫn giữ trong RAM. Bạn có thể bấm Lưu phiên để thử lại.", "Chưa lưu được phiên", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void StopCapture(object sender, RoutedEventArgs args) => _model?.Stop();

    internal async Task ToggleBenchmarkAsync()
    {
        if (LabTabs.SelectedIndex != 0) { return; }
        if (_model is { CanStop: true } active) { active.Stop(); }
        else { await StartBenchmarkAsync(); }
    }

    private void ShowFrametime(object sender, RoutedEventArgs e) { if (TimelineChart is { } chart) { chart.SetFps(false); TimelineTitle.Text = "Frametime theo thời gian"; } }
    private void ShowFps(object sender, RoutedEventArgs e) { TimelineChart.SetFps(true); TimelineTitle.Text = "FPS theo thời gian"; }
    private void ZoomIn(object sender, RoutedEventArgs e) => TimelineChart.Zoom(2);
    private void ZoomOut(object sender, RoutedEventArgs e) => TimelineChart.Zoom(.5);
    private void ResetZoom(object sender, RoutedEventArgs e) { _model?.ClearAnalysisRange(); TimelineChart.Zoom(0); }
}

public sealed class GamingFrameChart : FrameworkElement
{
    public static readonly DependencyProperty SeriesProperty = Register(nameof(Series), typeof(GameFrameSeries), null, Reset);
    public static readonly DependencyProperty ReferenceSeriesProperty = Register(nameof(ReferenceSeries), typeof(GameFrameSeries), null, InvalidateChart);
    public static readonly DependencyProperty ReferenceOffsetSecondsProperty = Register(nameof(ReferenceOffsetSeconds), typeof(double), 0d, InvalidateChart);
    public static readonly DependencyProperty ReferenceCaptureStartProperty = Register(nameof(ReferenceCaptureStart), typeof(long?), null, InvalidateChart);
    public static readonly DependencyProperty CaptureStartProperty = Register(nameof(CaptureStart), typeof(long?), null, Reset);
    public static readonly DependencyProperty SpikesProperty = Register(nameof(Spikes), typeof(IReadOnlyList<GameFrame>), null, InvalidateChart);
    public static readonly DependencyProperty IncludeAllSpikeMarkersProperty = Register(nameof(IncludeAllSpikeMarkers), typeof(bool), true, InvalidateChart);
    public static readonly DependencyProperty IsDistributionProperty = Register(nameof(IsDistribution), typeof(bool), false, Reset);

    public static readonly DependencyProperty CaptureDurationProperty = Register(nameof(CaptureDuration), typeof(double), 0d, InvalidateChart);
    public double CaptureDuration { get => (double)GetValue(CaptureDurationProperty); set => SetValue(CaptureDurationProperty, value); }
    private string _hoverText = "";
    private GameFrameSeries? _hoverReference;
    private long? _hoverReferenceStart;
    private GameFrame[] _referenceHoverFrames = [];
    private double[] _referenceHoverTimes = [];

    private static readonly Brush HoverBackground = MakePen("#091322", 1).Brush;
    private static readonly Pen GridPen = MakePen("#263752", 1);
    private static readonly Pen CurrentPen = MakePen("#19E5FF", 1.4);
    private static readonly Pen ReferencePen = MakePen("#AB82FF", 1);
    private static readonly Pen MarkerPen = MakePen("#FFD359", 1);
    private static readonly Brush Muted = MakePen("#ACC0DC", 1).Brush;
    private static readonly Typeface ChartFace = new("Segoe UI");
    private const int DistributionBins = 17;
    private double[] _times = [];
    private GameFrame[] _displayFrames = [];
    private int[] _bins = new int[DistributionBins];
    private double _zoom = 1;
    private double _center = .5;
    private bool _fps;
    private int _hover = -1;
    private DrawingGroup? _chart;
    private Size _chartSize;
    private double _chartDpi;
    private double _scale;

    public GameFrameSeries? Series { get => (GameFrameSeries?)GetValue(SeriesProperty); set => SetValue(SeriesProperty, value); }
    public GameFrameSeries? ReferenceSeries { get => (GameFrameSeries?)GetValue(ReferenceSeriesProperty); set => SetValue(ReferenceSeriesProperty, value); }
    public double ReferenceOffsetSeconds { get => (double)GetValue(ReferenceOffsetSecondsProperty); set => SetValue(ReferenceOffsetSecondsProperty, value); }
    public long? ReferenceCaptureStart { get => (long?)GetValue(ReferenceCaptureStartProperty); set => SetValue(ReferenceCaptureStartProperty, value); }
    public long? CaptureStart { get => (long?)GetValue(CaptureStartProperty); set => SetValue(CaptureStartProperty, value); }
    public IReadOnlyList<GameFrame>? Spikes { get => (IReadOnlyList<GameFrame>?)GetValue(SpikesProperty); set => SetValue(SpikesProperty, value); }
    public bool IncludeAllSpikeMarkers { get => (bool)GetValue(IncludeAllSpikeMarkersProperty); set => SetValue(IncludeAllSpikeMarkersProperty, value); }
    public bool IsDistribution { get => (bool)GetValue(IsDistributionProperty); set => SetValue(IsDistributionProperty, value); }

    private static DependencyProperty Register(string name, Type type, object? value = null, PropertyChangedCallback? changed = null) =>
        DependencyProperty.Register(name, type, typeof(GamingFrameChart),
            new FrameworkPropertyMetadata(value, FrameworkPropertyMetadataOptions.AffectsRender, changed));

    private static Pen MakePen(string color, double thickness)
    {
        var pen = new Pen(new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)), thickness);
        pen.Freeze();
        return pen;
    }

    private static void Reset(DependencyObject sender, DependencyPropertyChangedEventArgs _) =>
        ((GamingFrameChart)sender).Rebuild();

    private static void InvalidateChart(DependencyObject sender, DependencyPropertyChangedEventArgs _)
    {
        var chart = (GamingFrameChart)sender;
        chart._chart = null;
        chart._hover = -1;
        chart._hoverReference = null;
        chart._referenceHoverFrames = [];
        chart._referenceHoverTimes = [];
    }

    private void Rebuild()
    {
        _hover = -1;
        ToolTip = null;
        if (IsMouseCaptured) { ReleaseMouseCapture(); }
        Cursor = Cursors.Arrow;
        _zoom = 1;
        _center = .5;
        _chart = null;
        Array.Clear(_bins);
        _times = [];
        _displayFrames = [];
        _hoverReference = null;
        _referenceHoverFrames = [];
        _referenceHoverTimes = [];
        if (Series is not { IntervalCount: > 0 } series) { return; }
        if (IsDistribution)
        {
            if (series.Histogram.Length == DistributionBins) { series.Histogram.CopyTo(_bins, 0); }
            else { foreach (var frame in series.Frames) { _bins[(int)Math.Min(DistributionBins - 1, frame.Milliseconds / 4)]++; } }
            return;
        }
        (_displayFrames, _times) = DisplaySeries(series, CaptureStart);
    }

    private static (GameFrame[] Frames, double[] Times) DisplaySeries(GameFrameSeries series, long? captureStart)
    {
        if (series.Frames.Length == 0)
        {
            return (series.Timeline.Select(bucket => new GameFrame(0, bucket.MeanMilliseconds,
                    bucket.GapBefore || series.TimelineContinuityUnknown)).ToArray(),
                series.Timeline.Select(bucket => bucket.EndSeconds).ToArray());
        }
        var elapsed = 0d;
        var times = new double[series.Frames.Length];
        for (var i = 0; i < times.Length; i++)
        {
            var frame = series.Frames[i];
            var time = captureStart is { } start ? Stopwatch.GetElapsedTime(start, frame.Qpc).TotalSeconds : elapsed;
            elapsed += frame.Milliseconds / 1000;
            times[i] = Math.Max(i == 0 ? 0 : times[i - 1], time);
        }
        return (series.Frames, times);
    }

    internal void SetFps(bool enabled)
    {
        _fps = enabled;
        _chart = null;
        _hover = -1;
        InvalidateVisual();
    }

    private Point? _panOrigin;
    private double _panStartCenter;
    private MouseButton _panButton;

    internal void Zoom(double factor) => ZoomAt(factor, .5);

    private void ZoomAt(double factor, double position)
    {
        if (_times.Length == 0 || IsDistribution) { return; }
        if (IsMouseCaptured) { ReleaseMouseCapture(); }
        var (start, end) = Window;
        var anchor = (start + position * (end - start) - AxisStart) / Duration;
        _zoom = factor == 0 ? 1 : Math.Clamp(_zoom * factor, 1, 16);
        var half = .5 / _zoom;
        _center = factor == 0 ? .5 : Math.Clamp(anchor + (.5 - position) / _zoom, half, 1 - half);
        RefreshViewport();
    }

    private void RefreshViewport()
    {
        _chart = null;
        _hover = -1;
        Cursor = _zoom > 1 ? Cursors.Hand : Cursors.Arrow;
        InvalidateVisual();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        var plot = Plot;
        var position = e.GetPosition(this);
        if (_times.Length == 0 || IsDistribution || _panOrigin.HasValue || !plot.Contains(position) || e.Delta == 0) { return; }
        ZoomAt(e.Delta > 0 ? 1.5 : 1 / 1.5, (position.X - plot.Left) / plot.Width);
        e.Handled = true;
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (IsDistribution || !Plot.Contains(e.GetPosition(this)) || _times.Length == 0) { return; }
        if (e.ChangedButton == MouseButton.Left && e.ClickCount == 2)
        {
            Zoom(0);
            e.Handled = true;
            return;
        }
        if (_zoom <= 1 || e.ChangedButton is not (MouseButton.Left or MouseButton.Middle)) { return; }
        var (start, end) = Window;
        _panStartCenter = ((start + end) / 2 - AxisStart) / Duration;
        if (!CaptureMouse()) { return; }
        _panButton = e.ChangedButton;
        _panOrigin = e.GetPosition(this);
        Cursor = Cursors.ScrollWE;
        ClearHover();
        e.Handled = true;
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_panOrigin.HasValue || e.ChangedButton != _panButton) { return; }
        ReleaseMouseCapture();
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _panOrigin = null;
        Cursor = _zoom > 1 ? Cursors.Hand : Cursors.Arrow;
    }

    private double AxisStart => Series?.AnalysisStartSeconds ?? 0;
    private double Duration => _times.Length == 0 ? 60 :
        Math.Max(.01, Math.Max(Series?.AnalysisEndSeconds ?? Math.Max(CaptureDuration, Math.Max(1, _times[^1] + _displayFrames[^1].Milliseconds / 1000)),
            (ReferenceSeries?.AnalysisEndSeconds ?? ReferenceSeries?.Timeline.LastOrDefault().EndSeconds ?? AxisStart) + ReferenceOffsetSeconds) - AxisStart);
    private (double Start, double End) Window
    {
        get
        {
            var width = 1 / _zoom;
            var offset = Math.Clamp(_center - width / 2, 0, 1 - width);
            return (AxisStart + offset * Duration, AxisStart + (offset + width) * Duration);
        }
    }

    private Rect Plot => new Rect(IsDistribution ? 36 : 56, 9, Math.Max(0, ActualWidth - (IsDistribution ? 48 : 68)),
        Math.Max(0, ActualHeight - 47));

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var plot = Plot;
        var point = e.GetPosition(this);
        if (_panOrigin is { } origin)
        {
            var half = .5 / _zoom;
            _center = Math.Clamp(_panStartCenter - (point.X - origin.X) / Math.Max(1, plot.Width) / _zoom, half, 1 - half);
            _chart = null;
            _hover = -1;
            InvalidateVisual();
            e.Handled = true;
            return;
        }
        if (_times.Length == 0 || !plot.Contains(point)) { ClearHover(); return; }
        var (start, end) = Window;
        var time = start + (end - start) * (point.X - plot.Left) / plot.Width;
        var index = Array.BinarySearch(_times, time);
        if (index < 0)
        {
            index = Math.Min(_times.Length - 1, ~index);
            if (index > 0 && time - _times[index - 1] < _times[index] - time) { index--; }
        }
        if (index == _hover) { return; }
        _hover = index;
        var frame = _displayFrames[index];
        _hoverText = Series is { Frames.Length: 0 } reduced
            ? BucketTooltip(reduced.Timeline[index])
            : $"{_times[index]:0.000} s\nĐang xem · {MetricText(frame.Milliseconds)}";
        if (ReferenceSeries is { } reference)
        {
            var selectedTime = _times[index] - ReferenceOffsetSeconds;
            var bucket = reference.Timeline.FirstOrDefault(item => item.StartSeconds <= selectedTime && item.EndSeconds >= selectedTime);
            if (bucket.Intervals > 0)
            {
                if (reference.Frames.Length > 0)
                {
                    if (!ReferenceEquals(_hoverReference, reference) || _hoverReferenceStart != ReferenceCaptureStart)
                    {
                        _hoverReference = reference;
                        _hoverReferenceStart = ReferenceCaptureStart;
                        (_referenceHoverFrames, _referenceHoverTimes) = DisplaySeries(reference, ReferenceCaptureStart);
                    }
                    var at = Array.BinarySearch(_referenceHoverTimes, selectedTime);
                    if (at < 0)
                    {
                        at = Math.Min(_referenceHoverTimes.Length - 1, ~at);
                        if (at > 0 && selectedTime - _referenceHoverTimes[at - 1] < _referenceHoverTimes[at] - selectedTime) { at--; }
                    }
                    _hoverText += $"\nĐối chiếu · {MetricText(_referenceHoverFrames[at].Milliseconds)} · {_referenceHoverTimes[at]:0.000} s gốc";
                }
                else { _hoverText += $"\nĐối chiếu · TB {MetricText(bucket.MeanMilliseconds)} · {bucket.StartSeconds:0.###}–{bucket.EndSeconds:0.###} s gốc\nMin {MetricText(bucket.MinimumMilliseconds)} · Max {MetricText(bucket.MaximumMilliseconds)}"; }
            }
            else { _hoverText += "\nĐối chiếu N/A tại mốc này"; }
        }
        if (frame.GapBefore) { _hoverText += "\nCó khoảng gián đoạn dữ liệu trước mốc này."; }
        InvalidateVisual();
    }

    private string MetricText(double milliseconds) => _fps
        ? $"FPS {1000 / milliseconds:0.#}"
        : $"Frametime {milliseconds:0.##} ms";

    private string BucketTooltip(GamingTimelinePoint bucket) =>
        $"{bucket.StartSeconds:0.###}–{bucket.EndSeconds:0.###} s · {bucket.Intervals:N0} khung\n" +
        (_fps
            ? $"FPS TB {1000 / bucket.MeanMilliseconds:0.#}\nMin {1000 / bucket.MaximumMilliseconds:0.#} · Max {1000 / bucket.MinimumMilliseconds:0.#}"
            : $"Frametime TB {bucket.MeanMilliseconds:0.##} ms\nMin {bucket.MinimumMilliseconds:0.##} · Max {bucket.MaximumMilliseconds:0.##} ms");

    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); ClearHover(); }

    private void ClearHover()
    {
        if (_hover < 0) { return; }
        _hover = -1;
        ToolTip = null;
        InvalidateVisual();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (_chart is null || _chartSize != RenderSize || _chartDpi != dpi)
        {
            _chartSize = RenderSize;
            _chartDpi = dpi;
            var chart = new DrawingGroup();
            using (var context = chart.Open()) { DrawChart(context); }
            chart.Freeze();
            _chart = chart;
        }
        drawingContext.DrawDrawing(_chart);
        if (_hover < 0 || _displayFrames.Length == 0) { return; }
        var plot = Plot;
        var (start, end) = Window;
        var x = plot.Left + plot.Width * (_times[_hover] - start) / (end - start);
        if (x < plot.Left || x > plot.Right || _scale <= 0) { return; }
        var y = plot.Bottom - plot.Height * ChartValue(_displayFrames[_hover]) / _scale;
        drawingContext.DrawLine(MarkerPen, new(x, plot.Top), new(x, plot.Bottom));
        drawingContext.DrawEllipse(CurrentPen.Brush, MarkerPen, new(x, Math.Clamp(y, plot.Top, plot.Bottom)), 4, 4);
        var details = Format(_hoverText, Muted);
        var firstLine = _hoverText.IndexOf('\n');
        var comparison = _hoverText.IndexOf("\nĐối chiếu", StringComparison.Ordinal);
        var gap = _hoverText.IndexOf("\nCó khoảng gián đoạn", StringComparison.Ordinal);
        var currentEnd = comparison >= 0 ? comparison : gap >= 0 ? gap : _hoverText.Length;
        if (firstLine >= 0 && currentEnd > firstLine + 1)
        {
            details.SetForegroundBrush(CurrentPen.Brush, firstLine + 1, currentEnd - firstLine - 1);
            details.SetFontWeight(FontWeights.SemiBold, firstLine + 1, currentEnd - firstLine - 1);
        }
        if (comparison >= 0)
        {
            var referenceEnd = gap >= 0 ? gap : _hoverText.Length;
            details.SetForegroundBrush(ReferencePen.Brush, comparison + 1, referenceEnd - comparison - 1);
            details.SetFontWeight(FontWeights.SemiBold, comparison + 1, referenceEnd - comparison - 1);
        }
        if (gap >= 0) { details.SetForegroundBrush(MarkerPen.Brush, gap + 1, _hoverText.Length - gap - 1); }
        details.MaxTextWidth = Math.Min(360, Math.Max(80, plot.Width - 20));
        var width = details.Width + 18;
        var height = details.Height + 14;
        var left = Math.Clamp(x + 12, plot.Left, Math.Max(plot.Left, plot.Right - width));
        var top = Math.Clamp(plot.Top + 5, 0, Math.Max(0, ActualHeight - height));
        drawingContext.DrawRoundedRectangle(HoverBackground, GridPen, new Rect(left, top, width, height), 6, 6);
        drawingContext.DrawText(details, new(left + 9, top + 7));
    }

    private void DrawChart(DrawingContext drawingContext)
    {
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        var plot = Plot;
        if (plot.Width < 40 || plot.Height < 22) { return; }
        if (IsDistribution) { DrawDistribution(drawingContext, plot); return; }

        var (start, end) = Window;
        var frames = _displayFrames;
        var max = 0d;
        var lowIndex = 0;
        var highIndex = 0;
        if (frames is { Length: > 0 } && _times.Length == frames.Length)
        {
            lowIndex = Math.Max(0, LowerBound(start) - 1);
            highIndex = Math.Min(frames.Length, LowerBound(end) + 1);
            for (var i = lowIndex; i < highIndex; i++) { max = Math.Max(max, ChartValue(frames[i])); }
        }
        if (ReferenceSeries is { } other && (!ReferenceEquals(_hoverReference, other) || _hoverReferenceStart != ReferenceCaptureStart))
        {
            _hoverReference = other;
            _hoverReferenceStart = ReferenceCaptureStart;
            (_referenceHoverFrames, _referenceHoverTimes) = DisplaySeries(other, ReferenceCaptureStart);
        }
        var reference = _referenceHoverFrames;
        var referenceTimes = _referenceHoverTimes;
        var referenceFirst = LowerBound(referenceTimes, start - ReferenceOffsetSeconds);
        var referenceLast = LowerBound(referenceTimes, end - ReferenceOffsetSeconds);
        if (referenceLast < referenceTimes.Length && referenceTimes[referenceLast] + ReferenceOffsetSeconds <= end) { referenceLast++; }
        for (var i = referenceFirst; i < referenceLast; i++) { max = Math.Max(max, ChartValue(reference[i])); }
        var envelopes = Series is { Frames.Length: 0 } reduced ? reduced.Timeline : [];
        foreach (var bucket in envelopes)
        {
            if (bucket.EndSeconds < start || bucket.StartSeconds > end) { continue; }
            max = Math.Max(max, _fps ? 1000 / bucket.MinimumMilliseconds : bucket.MaximumMilliseconds);
        }
        var referenceEnvelopes = ReferenceSeries is { Frames.Length: 0 } reducedReference ? reducedReference.Timeline : [];
        foreach (var bucket in referenceEnvelopes)
        {
            if (bucket.EndSeconds + ReferenceOffsetSeconds < start || bucket.StartSeconds + ReferenceOffsetSeconds > end) { continue; }
            max = Math.Max(max, _fps ? 1000 / bucket.MinimumMilliseconds : bucket.MaximumMilliseconds);
        }
        var scale = _scale = AxisMaximum(max, _fps ? 120 : 64);
        DrawGrid(drawingContext, plot, scale, false);
        for (var tick = 0; tick <= 6; tick++)
        {
            var x = plot.Left + plot.Width * tick / 6;
            drawingContext.DrawLine(GridPen, new(x, plot.Top), new(x, plot.Bottom));
            Center(drawingContext, $"{start + (end - start) * tick / 6:0.#}s", x, plot.Bottom + 4);
        }
        Center(drawingContext, CaptureStart.HasValue ? "Thời gian từ lúc bắt đầu thu (s)" : "Thời gian khung tích lũy (s)",
            plot.Left + plot.Width / 2, plot.Bottom + 23);
        Write(drawingContext, _fps ? "FPS" : "ms", new(0, plot.Top + plot.Height / 2));

        if (frames is null || highIndex <= lowIndex)
        {
            Center(drawingContext, "Chưa có phiên benchmark · Nhập trace hoặc bắt đầu thu", plot.Left + plot.Width / 2, plot.Top + plot.Height / 2);
            return;
        }

        drawingContext.PushClip(new RectangleGeometry(plot));
        double X(double t) => plot.Left + plot.Width * (t - start) / (end - start);
        double Y(GameFrame frame) => plot.Bottom - plot.Height * ChartValue(frame) / scale;
        // Preserve extrema within each visible pixel, including peaks between stride samples.
        // End a group at every gap so neither the envelope nor the line joins unrelated frames.
        void DrawSeries(GameFrame[] values, double[] times, int first, int limit, double offset, Pen pen)
        {
            Point? previous = null;
            while (first < limit)
            {
                var x = X(times[first] + offset);
                var current = new Point(x, Y(values[first]));
                var low = current.Y;
                var high = current.Y;
                var last = first + 1;
                while (last < limit && !values[last].GapBefore && X(times[last] + offset) < x + 1)
                {
                    var y = Y(values[last++]);
                    low = Math.Min(low, y);
                    high = Math.Max(high, y);
                }
                if (low < high) { drawingContext.DrawLine(pen, new(x, low), new(x, high)); }
                if (!values[first].GapBefore && previous is { } prior) { drawingContext.DrawLine(pen, prior, current); }
                else { drawingContext.DrawEllipse(pen.Brush, null, current, 1.4, 1.4); }
                previous = current;
                first = last;
            }
        }
        DrawSeries(reference, referenceTimes, referenceFirst, referenceLast, ReferenceOffsetSeconds, ReferencePen);
        if (ReferenceSeries?.TimelineContinuityUnknown != true)
        {
            foreach (var bucket in referenceEnvelopes)
            {
                if (bucket.EndSeconds + ReferenceOffsetSeconds < start || bucket.StartSeconds + ReferenceOffsetSeconds > end) { continue; }
                var x = X(bucket.EndSeconds + ReferenceOffsetSeconds);
                drawingContext.DrawLine(ReferencePen, new(x, Y(new(0, bucket.MinimumMilliseconds, false))),
                    new(x, Y(new(0, bucket.MaximumMilliseconds, false))));
            }
        }
        if (Series?.TimelineContinuityUnknown != true)
        {
            foreach (var bucket in envelopes)
            {
                if (bucket.EndSeconds < start || bucket.StartSeconds > end) { continue; }
                var x = X(bucket.EndSeconds);
                drawingContext.DrawLine(CurrentPen,
                    new(x, Y(new(0, bucket.MinimumMilliseconds, false))), new(x, Y(new(0, bucket.MaximumMilliseconds, false))));
            }
        }
        DrawSeries(frames, _times, lowIndex, highIndex, 0, CurrentPen);

        var marker = 0;
        // Mark every event. Reserve text space in severity order so nearby labels stay legible.
        List<Rect>? labels = null;
        void Mark(Point position)
        {
            drawingContext.DrawEllipse(MarkerPen.Brush, null, position, 3, 3);
            var text = Format($"S{marker}", MarkerPen.Brush);
            if (plot.Width < text.Width) { return; }
            var left = Math.Clamp(position.X - text.Width / 2, plot.Left, plot.Right - text.Width);
            var top = position.Y - text.Height - 5;
            if (top < plot.Top) { top = position.Y + 5; }
            if (top + text.Height > plot.Bottom) { return; }
            var bounds = new Rect(left - 3, top - 2, text.Width + 6, text.Height + 4);
            labels ??= [];
            foreach (var taken in labels) { if (taken.IntersectsWith(bounds)) { return; } }
            labels.Add(bounds);
            drawingContext.DrawText(text, new(left, top));
        }

        if (Spikes is { Count: > 0 } && Series?.Summary is { TimedSpikes.Count: > 0 } summary)
        {
            foreach (var spike in summary.TimedSpikes)
            {
                marker++;
                if (!IncludeAllSpikeMarkers && !Spikes.Contains(spike.Frame)) { continue; }
                if (spike.Seconds < start || spike.Seconds > end) { continue; }
                Mark(new(X(spike.Seconds), Y(spike.Frame)));
            }
        }
        else if (Spikes is { } spikes)
        {
            foreach (var spike in spikes)
            {
                marker++;
                var index = Array.BinarySearch(frames, spike, FrameClockComparer.Instance);
                if (index < lowIndex || index >= highIndex || frames[index] != spike) { continue; }
                Mark(new(X(_times[index]), Y(spike)));
            }
        }

        drawingContext.Pop();
    }

    private sealed class FrameClockComparer : IComparer<GameFrame>
    {
        internal static readonly FrameClockComparer Instance = new();
        public int Compare(GameFrame left, GameFrame right) => left.Qpc.CompareTo(right.Qpc);
    }

    private int LowerBound(double time) => LowerBound(_times, time);

    private static int LowerBound(double[] times, double time)
    {
        var index = Array.BinarySearch(times, time);
        return index < 0 ? ~index : index;
    }

    private double ChartValue(GameFrame frame) => _fps ? 1000 / frame.Milliseconds : frame.Milliseconds;

    private static double AxisMaximum(double maximum, double empty) =>
        maximum <= 0 ? empty : Math.Max(4, Math.Ceiling(maximum / 4) * 4);

    private void DrawDistribution(DrawingContext drawingContext, Rect plot)
    {
        var count = Series?.IntervalCount ?? 0;
        var scale = count == 0 ? 40 : Math.Max(10, Math.Ceiling(_bins.Max() * 100d / count / 10) * 10);
        DrawGrid(drawingContext, plot, scale, true);
        var width = plot.Width / DistributionBins;
        for (var bin = 0; bin < DistributionBins; bin++)
        {
            var x = plot.Left + bin * width;
            if (count > 0 && _bins[bin] > 0)
            {
                var height = _bins[bin] * 100d / count / scale * plot.Height;
                drawingContext.DrawRectangle(CurrentPen.Brush, null, new Rect(x + 2, plot.Bottom - height, Math.Max(1, width - 4), height));
            }
            if (bin % 2 == 0) { Center(drawingContext, bin == DistributionBins - 1 ? "≥64" : $"{bin * 4}", x + width / 2, plot.Bottom + 4); }
        }
        if (count == 0 || _bins.All(bin => bin == 0)) { Center(drawingContext, "Chưa có dữ liệu phân bố", plot.Left + plot.Width / 2, plot.Top + plot.Height / 2); }
        Center(drawingContext, "Frametime (ms)", plot.Left + plot.Width / 2, plot.Bottom + 23);
    }

    private void DrawGrid(DrawingContext drawingContext, Rect plot, double scale, bool percentage)
    {
        for (var tick = 0; tick <= 4; tick++)
        {
            var y = plot.Bottom - tick * plot.Height / 4;
            drawingContext.DrawLine(GridPen, new(plot.Left, y), new(plot.Right, y));
            var value = scale * tick / 4;
            var label = Format($"{value:0.#}{(percentage ? "%" : "")}", Muted);
            drawingContext.DrawText(label, new(plot.Left - label.Width - 6, y - 7));
        }
    }

    private FormattedText Format(string label, Brush color) => new(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
        ChartFace, 12, color, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private void Write(DrawingContext drawingContext, string label, Point point) => drawingContext.DrawText(Format(label, Muted), point);

    private void Center(DrawingContext drawingContext, string label, double x, double y)
    {
        var text = Format(label, Muted);
        drawingContext.DrawText(text, new(x - text.Width / 2, y));
    }
}
public enum GamingSensorChannel { Cpu, Gpu, Ram, Temperature }

// Analysis-only presentation of retained data. No timer, collector, interpolation or native call.
public sealed class GamingDiagnosticChart : FrameworkElement
{
    private static DependencyProperty Register(string name, Type type, object? initial) =>
        DependencyProperty.Register(name, type, typeof(GamingDiagnosticChart), new FrameworkPropertyMetadata(initial, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty SeriesProperty = Register(nameof(Series), typeof(GameFrameSeries), null);
    public static readonly DependencyProperty PointsProperty = Register(nameof(Points), typeof(IReadOnlyList<GamingHardwarePoint>), null);
    public static readonly DependencyProperty StartSecondsProperty = Register(nameof(StartSeconds), typeof(double), 0d);
    public static readonly DependencyProperty EndSecondsProperty = Register(nameof(EndSeconds), typeof(double), 0d);
    public static readonly DependencyProperty SelectedSecondsProperty = Register(nameof(SelectedSeconds), typeof(double?), null);
    public static readonly DependencyProperty SelectedMillisecondsProperty = Register(nameof(SelectedMilliseconds), typeof(double?), null);
    public static readonly DependencyProperty ChannelProperty = Register(nameof(Channel), typeof(string), "Io");
    public GameFrameSeries? Series { get => (GameFrameSeries?)GetValue(SeriesProperty); set => SetValue(SeriesProperty, value); }
    public IReadOnlyList<GamingHardwarePoint>? Points { get => (IReadOnlyList<GamingHardwarePoint>?)GetValue(PointsProperty); set => SetValue(PointsProperty, value); }
    public double StartSeconds { get => (double)GetValue(StartSecondsProperty); set => SetValue(StartSecondsProperty, value); }
    public double EndSeconds { get => (double)GetValue(EndSecondsProperty); set => SetValue(EndSecondsProperty, value); }
    public double? SelectedSeconds { get => (double?)GetValue(SelectedSecondsProperty); set => SetValue(SelectedSecondsProperty, value); }
    public double? SelectedMilliseconds { get => (double?)GetValue(SelectedMillisecondsProperty); set => SetValue(SelectedMillisecondsProperty, value); }
    public string Channel { get => (string)GetValue(ChannelProperty); set => SetValue(ChannelProperty, value); }
    public event Action<double>? TimeSelected;
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (ActualWidth <= 68 || End <= StartSeconds) { return; }
        var seconds = StartSeconds + Math.Clamp((e.GetPosition(this).X - 48) / (ActualWidth - 60), 0, 1) * (End - StartSeconds);
        if (Channel == "GpuTime")
        {
            var point = GpuPoints().FirstOrDefault(p => p.StartSeconds <= seconds && (seconds < p.EndSeconds || seconds == End && seconds == p.EndSeconds));
            if (point.Intervals == 0) { ToolTip = null; return; }
            var coverage = point.GpuPairs is { } pairs ? $" · {pairs}/{point.Intervals} khung có cả hai" : "";
            ToolTip = $"{point.StartSeconds:0.##}–{point.EndSeconds:0.##} s · TB theo khung{coverage}\nGPU Busy {N(point.Timing.GpuBusy)} / GPU Wait {N(point.Timing.GpuWait)} · ms";
            return;
        }
        var near = Points?.MinBy(p => Math.Abs(p.Seconds - seconds));
        if (near is null || Math.Abs(near.Seconds - seconds) > 2) { ToolTip = $"{seconds:0.##} s · Không có số đo cảm biến gần mốc"; return; }
        var (a, b) = Values(near, Channel);
        static string N(double? v) => v is { } number ? number.ToString("0.##", CultureInfo.CurrentCulture) : "Không có số đo";
        var labels = ChannelLabel;
        ToolTip = near.SeparateAdapters is { Length: > 0 } && Channel is ("Load" or "Thermal" or "Hotspot" or "Junction" or "GpuMemoryTemp" or "Clock" or "Power" or "Memory")
            ? $"Mẫu gốc {near.Seconds:0.##} s · {labels.Split(" / ")[0]} {N(a)} {labels.Split(" · ")[^1]}\n{string.Join("\n", near.SeparateAdapters.Select(DeviceReading))}"
            : $"Mẫu gốc {near.Seconds:0.##} s · {labels}\n{N(a)} / {N(b)}";
    }
    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); ToolTip = null; }
    private IEnumerable<GamingTimelinePoint> GpuPoints() => (Series?.TimingTimeline ?? Series?.Timeline ?? [])
        .Where(p => p.StartSeconds >= StartSeconds && p.EndSeconds <= End);
    private double End => EndSeconds > StartSeconds ? EndSeconds : Series?.Timeline.LastOrDefault().EndSeconds ?? StartSeconds;
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (ActualWidth > 68 && End > StartSeconds)
        { TimeSelected?.Invoke(StartSeconds + Math.Clamp((e.GetPosition(this).X - 48) / (ActualWidth - 60), 0, 1) * (End - StartSeconds)); }
    }
    private static readonly Brush[] DevicePalette = [Brushes.Plum, Brushes.Gold, Brushes.LightGreen, Brushes.Coral,
        Brushes.CornflowerBlue, Brushes.Pink, Brushes.Silver, Brushes.Bisque];
    private string[] _deviceKeys = [];

    private string ChannelLabel => Channel switch
    {
        "Load" => "CPU / GPU · %", "Thermal" => "CPU / GPU · °C", "Hotspot" => "CPU / GPU Hotspot · °C",
        "Junction" => "CPU / VRAM Junction · °C", "GpuMemoryTemp" => "CPU / Bộ nhớ GPU · °C",
        "BoardHeat" => "PCH / VRM · °C", "StorageHeat" => "RAM / Ổ lưu trữ · °C",
        "Clock" => "CPU hiệu dụng / GPU nguồn báo · MHz", "Power" => "CPU / GPU · W",
        "Memory" => "RAM / VRAM · GiB", _ => "Đọc / ghi toàn máy · MB/s"
    };

    internal static bool HasThermalChannel(IReadOnlyList<GamingHardwarePoint> points, string channel) =>
        points.Any(p => channel switch
        {
            "BoardHeat" => p.SystemHeat?.Pch.HasValue == true || p.SystemHeat?.Vrm.HasValue == true,
            "StorageHeat" => p.SystemHeat?.DimmMax.HasValue == true || p.SystemHeat?.DriveMax.HasValue == true,
            _ => p.GpuIdentityVerified && HeatValue(p.GpuHeat, channel).HasValue ||
                 p.SeparateAdapters?.Any(d => HeatValue(d.Heat, channel).HasValue) == true
        });

    private static double? HeatValue(GamingGpuHeat? heat, string channel) => channel switch
    {
        "Hotspot" => heat?.Hotspot, "Junction" => heat?.Junction, "GpuMemoryTemp" => heat?.Memory, _ => null
    };

    private static double? DeviceValue(GamingHardwarePoint point, string key, string channel)
    {
        if (point.GpuIdentityVerified && point.GpuAdapterKey == key) { return Values(point, channel).B; }
        var device = point.SeparateAdapters?.FirstOrDefault(a => a.Key == key);
        return channel switch
        {
            "Load" => device?.Load, "Thermal" => device?.Temperature, "Clock" => device?.ClockMhz,
            "Power" => device?.Power, "Memory" => device?.UsedGiB, _ => HeatValue(device?.Heat, channel),
        };
    }
    private string DeviceReading(GamingAdapterSample sample)
    {
        var index = Array.IndexOf(_deviceKeys, sample.Key);
        return (index < 0 ? "" : $"GPU {index + 1} · ") + sample.Readings();
    }
    internal static (double? A, double? B) Values(GamingHardwarePoint raw, string channel)
    {
        var p = GamingDiagnosis.QualifiedGpu(raw)!;
        return channel switch
        {
            "Load" => (p.Cpu, p.Gpu), "Thermal" => (p.CpuTemperature, p.GpuTemperature),
            "BoardHeat" => (p.SystemHeat?.Pch, p.SystemHeat?.Vrm),
            "StorageHeat" => (p.SystemHeat?.DimmMax, p.SystemHeat?.DriveMax),
            "Hotspot" or "Junction" or "GpuMemoryTemp" => (p.CpuTemperature, HeatValue(p.GpuHeat, channel)),
            "Clock" => (p.CpuEffectiveMhz, p.GpuClockMhz), "Power" => (p.CpuPower, p.GpuPower),
            "Memory" => (p.RamUsed, p.VramUsed), _ => (p.DiskReadBytesPerSecond / 1_000_000, p.DiskWriteBytesPerSecond / 1_000_000),
        };
    }
    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        if (ActualWidth < 140 || ActualHeight < 160) { return; }
        const double left = 48;
        var right = ActualWidth - 12;
        var end = End;
        var span = Math.Max(.001, end - StartSeconds);
        double X(double seconds) => left + (right - left) * (seconds - StartSeconds) / span;
        var fg = new SolidColorBrush(Color.FromRgb(216, 232, 246));
        var muted = new SolidColorBrush(Color.FromRgb(160, 184, 206));
        var cyan = new SolidColorBrush(Color.FromRgb(121, 216, 231));
        var purple = new SolidColorBrush(Color.FromRgb(195, 169, 238));
        var grid = new Pen(new SolidColorBrush(Color.FromRgb(42, 61, 83)), 1);
        void Text(string text, double x, double y, Brush? brush = null) => drawingContext.DrawText(new FormattedText(text,
            CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, brush ?? fg,
            VisualTreeHelper.GetDpi(this).PixelsPerDip), new Point(x, y));
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        var frames = Series?.Timeline.Where(p => p.EndSeconds >= StartSeconds && p.StartSeconds <= end).ToArray() ?? [];
        var frameScale = Math.Max(SelectedMilliseconds ?? 20, Math.Max(20, frames.Select(p => p.MaximumMilliseconds).DefaultIfEmpty(20).Max()));
        var bottom = ActualHeight - 27;
        void Axis(double top, double low, double max)
        {
            foreach (var ratio in new[] { 0d, .5, 1d })
            { var y = low - (low - top) * ratio; drawingContext.DrawLine(grid, new(left, y), new(right, y)); Text((max * ratio).ToString("0.#", CultureInfo.CurrentCulture), 0, y - 7, muted); }
        }
        Text("Frametime · TB / đỉnh theo cụm · ms", left, 0);
        Axis(25, 102, frameScale);
        Point? prior = null;
        foreach (var p in frames)
        {
            var x = X(Math.Clamp((p.StartSeconds + p.EndSeconds) / 2, StartSeconds, Math.Max(StartSeconds, end)));
            var point = new Point(x, 102 - 77 * Math.Clamp(p.MeanMilliseconds / frameScale, 0, 1));
            if (prior is { } last && !p.GapBefore && Series?.TimelineContinuityUnknown != true) { drawingContext.DrawLine(new(cyan, 1.6), last, point); }
            else { drawingContext.DrawEllipse(cyan, null, point, 2, 2); }
            drawingContext.DrawLine(new(cyan, 1), point, new(x, 102 - 77 * Math.Clamp(p.MaximumMilliseconds / frameScale, 0, 1)));
            prior = point;
        }
        if (frames.Length == 0) { Text("Không có số đo khung hình", left, 58, muted); }
        var labels = ChannelLabel;
        var gpu = Channel == "GpuTime";
        var points = gpu ? Array.Empty<GamingHardwarePoint>() : (Points ?? []).Where(p => p.Seconds >= StartSeconds && p.Seconds <= end).ToArray();
        // Keep the same slot for a device even if a sample changes adapter order or lacks a reading.
        _deviceKeys = Channel is ("Load" or "Thermal" or "Hotspot" or "Junction" or "GpuMemoryTemp" or "Clock" or "Power" or "Memory") &&
            Points is { } source && source.Any(p => p.SeparateAdapters is { Length: > 0 })
            ? source.SelectMany(p => p.SeparateAdapters?.Select(a => a.Key)
                ?? (p.GpuIdentityVerified && p.GpuAdapterKey is { } key ? [key] : Array.Empty<string>()))
                .Distinct(StringComparer.Ordinal).Take(DevicePalette.Length).ToArray() : [];
        var samples = gpu ? GpuPoints().Select(p =>
            (Seconds: (p.StartSeconds + p.EndSeconds) / 2, Gap: p.GapBefore || Series?.TimelineContinuityUnknown == true,
             A: p.Timing.GpuBusy, B: p.Timing.GpuWait, Start: p.StartSeconds, End: p.EndSeconds)).ToArray()
            : points.Select(p =>
            {
                var values = Values(p, Channel);
                return (p.Seconds, Gap: false, values.A, values.B, Start: p.Seconds, End: p.Seconds);
            }).ToArray();
        var curves = new List<(Brush Brush, double?[] Values)> { (cyan, samples.Select(s => s.A).ToArray()) };
        if (_deviceKeys.Length > 0)
        {
            var unit = labels.Split(" · ")[^1];
            var extraHeat = Channel is "Hotspot" or "Junction" or "GpuMemoryTemp";
            Text(extraHeat ? labels : $"{(Channel == "Memory" ? "RAM" : "CPU")} · {unit}", left, 119, cyan);
            var x = left + (extraHeat ? 178 : 78);
            for (var i = 0; i < _deviceKeys.Length; i++)
            {
                var values = points.Select(p => DeviceValue(p, _deviceKeys[i], Channel)).ToArray();
                if (!values.Any(v => v.HasValue)) { continue; }
                curves.Add((DevicePalette[i], values));
                if (x + 46 <= right) { Text($"{(Channel == "Memory" ? "VRAM" : "GPU")} {i + 1}", x, 119, DevicePalette[i]); x += 56; }
            }
        }
        else
        {
            curves.Add((purple, samples.Select(s => s.B).ToArray()));
            if (gpu)
            {
                Text("GPU Busy", left, 119, cyan);
                Text("Wait · ms", left + 76, 119, purple);
            }
            else { Text(labels, left, 119); }
        }
        var maximum = curves.SelectMany(c => c.Values).Max();
        var sensorScale = Channel == "Load" ? 100 : Math.Max(1, maximum ?? 1);
        Axis(146, bottom, sensorScale);
        foreach (var (brush, values) in curves)
        {
            var pen = new Pen(brush, 1.5) { DashStyle = brush == cyan ? DashStyles.Solid : DashStyles.Dash };
            Point? previous = null; double? previousTime = null;
            for (var i = 0; i < samples.Length; i++)
            {
                if (values[i] is not { } v || !double.IsFinite(v)) { previous = null; previousTime = null; continue; }
                if (previousTime is { } t && (samples[i].Gap || samples[i].Seconds <= t ||
                    (gpu ? samples[i].Start != samples[i - 1].End : samples[i].Seconds - t > 3))) { previous = null; }
                var p = new Point(X(samples[i].Seconds), bottom - (bottom - 146) * Math.Clamp(v / sensorScale, 0, 1));
                if (previous is { } last) { drawingContext.DrawLine(pen, last, p); }
                else { drawingContext.DrawEllipse(brush, null, p, 2, 2); }
                previous = p; previousTime = samples[i].Seconds;
            }
        }
        if (maximum is null) { Text(gpu ? "Phiên này không có thời gian GPU trong đoạn" : "Không có số đo phần cứng", left, 168, muted); }
        foreach (var ratio in ActualWidth < 400 ? new[] { 0d, .5, 1 } : new[] { 0d, .25, .5, .75, 1 })
        { var time = StartSeconds + span * ratio; Text($"{time:0.#} s", Math.Clamp(X(time) - 12, left, right - 35), ActualHeight - 17, muted); }
        if (SelectedSeconds is { } selected && selected >= StartSeconds && selected <= end)
        {
            var selectionBrush = new SolidColorBrush(Color.FromRgb(238, 193, 123));
            drawingContext.DrawLine(new(selectionBrush, 1.3) { DashStyle = DashStyles.Dash }, new(X(selected), 24), new(X(selected), bottom));
            if (SelectedMilliseconds is { } ms)
            { drawingContext.DrawEllipse(selectionBrush, null, new(X(selected), 102 - 77 * Math.Clamp(ms / frameScale, 0, 1)), 4, 4); }
        }
    }
}

public sealed class GamingSensorTrend : FrameworkElement
{
    public static readonly DependencyProperty StartSecondsProperty = DependencyProperty.Register(nameof(StartSeconds), typeof(double), typeof(GamingSensorTrend), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty EndSecondsProperty = DependencyProperty.Register(nameof(EndSeconds), typeof(double), typeof(GamingSensorTrend), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ReferenceStartSecondsProperty = DependencyProperty.Register(nameof(ReferenceStartSeconds), typeof(double), typeof(GamingSensorTrend), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ReferenceEndSecondsProperty = DependencyProperty.Register(nameof(ReferenceEndSeconds), typeof(double), typeof(GamingSensorTrend), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    public double StartSeconds { get => (double)GetValue(StartSecondsProperty); set => SetValue(StartSecondsProperty, value); }
    public double EndSeconds { get => (double)GetValue(EndSecondsProperty); set => SetValue(EndSecondsProperty, value); }
    public double ReferenceStartSeconds { get => (double)GetValue(ReferenceStartSecondsProperty); set => SetValue(ReferenceStartSecondsProperty, value); }
    public double ReferenceEndSeconds { get => (double)GetValue(ReferenceEndSecondsProperty); set => SetValue(ReferenceEndSecondsProperty, value); }
    private double Start => EndSeconds > StartSeconds ? StartSeconds : Points is { Count: > 0 } p ? p[0].Seconds : 0;
    private double ReferenceStart => ReferenceEndSeconds > ReferenceStartSeconds ? ReferenceStartSeconds : ReferencePoints is { Count: > 0 } p ? p[0].Seconds : 0;
    private double Span => Math.Max(.001, Math.Max((EndSeconds > StartSeconds ? EndSeconds : Points is { Count: > 0 } p ? p[^1].Seconds : Start) - Start,
        (ReferenceEndSeconds > ReferenceStartSeconds ? ReferenceEndSeconds : ReferencePoints is { Count: > 0 } r ? r[^1].Seconds : ReferenceStart) - ReferenceStart));
    public static readonly DependencyProperty PointsProperty = DependencyProperty.Register(nameof(Points),
        typeof(IReadOnlyList<GamingHardwarePoint>), typeof(GamingSensorTrend),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ReferencePointsProperty = DependencyProperty.Register(nameof(ReferencePoints),
        typeof(IReadOnlyList<GamingHardwarePoint>), typeof(GamingSensorTrend),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public IReadOnlyList<GamingHardwarePoint>? ReferencePoints
    {
        get => (IReadOnlyList<GamingHardwarePoint>?)GetValue(ReferencePointsProperty);
        set => SetValue(ReferencePointsProperty, value);
    }

    public static readonly DependencyProperty ChannelProperty = DependencyProperty.Register(nameof(Channel),
        typeof(GamingSensorChannel), typeof(GamingSensorTrend),
        new FrameworkPropertyMetadata(GamingSensorChannel.Cpu, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty LineProperty = DependencyProperty.Register(nameof(Line),
        typeof(Brush), typeof(GamingSensorTrend), new FrameworkPropertyMetadata(Brushes.SkyBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<GamingHardwarePoint>? Points { get => (IReadOnlyList<GamingHardwarePoint>?)GetValue(PointsProperty); set => SetValue(PointsProperty, value); }
    public GamingSensorChannel Channel { get => (GamingSensorChannel)GetValue(ChannelProperty); set => SetValue(ChannelProperty, value); }
    public Brush Line { get => (Brush)GetValue(LineProperty); set => SetValue(LineProperty, value); }

    private static readonly Brush[] AdapterColors = [Brushes.MediumPurple, Brushes.Turquoise, Brushes.Goldenrod, Brushes.Coral,
        Brushes.CornflowerBlue, Brushes.Pink, Brushes.LightGreen, Brushes.Silver];

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Points is not { Count: > 0 } points || ActualWidth <= 0) { return; }
        var time = Start + Math.Clamp(e.GetPosition(this).X / ActualWidth, 0, 1) * Span;
        var nearest = points.MinBy(point => Math.Abs(point.Seconds - time));
        static string N(double? value, string unit) => value.HasValue ? $"{value:0.#}{unit}" : "N/A";
        string Reading(GamingHardwarePoint? point, double target) => point is null || Math.Abs(point.Seconds - target) > 2 ? "N/A tại mốc này" :
            $"{point.Time} s gốc · " + (Channel switch
            {
                GamingSensorChannel.Cpu => $"CPU {N(point.Cpu, "%")} · {N(point.CpuTemperature, "°C")} · {N(point.CpuPower, "W")}",
                GamingSensorChannel.Gpu when point.SeparateAdapters is { Length: > 0 } => "\n" + point.AdapterBreakdown,
                GamingSensorChannel.Gpu => $"GPU {N(point.Gpu, "%")} · {N(point.GpuTemperature, "°C")} · {N(point.GpuPower, "W")} · {point.GpuIdentityNote}",
                GamingSensorChannel.Ram => $"RAM {N(point.Ram, "%")} · {N(point.RamUsed, "GiB")}/{N(point.RamTotal, "GiB")}",
                GamingSensorChannel.Temperature when point.SeparateAdapters is { Length: > 0 } adapters =>
                    $"CPU {N(point.CpuTemperature, "°C")}" + string.Concat(adapters.Where(a => a.Temperature.HasValue)
                        .Select(a => $" · {a.Name} {N(a.Temperature, "°C")}")),
                _ => $"CPU {N(point.CpuTemperature, "°C")} · GPU {N(point.GpuTemperature, "°C")}",
            });
        var text = "Đang xem · " + Reading(EndSeconds > StartSeconds && time > EndSeconds ? null : nearest, time);
        if (ReferencePoints is { Count: > 0 } other)
        {
            var referenceTime = time - Start + ReferenceStart;
            text += "\nĐối chiếu · " + Reading(ReferenceEndSeconds > ReferenceStartSeconds && referenceTime > ReferenceEndSeconds ? null : other.MinBy(p => Math.Abs(p.Seconds - referenceTime)), referenceTime);
        }
        ToolTip = text;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        ToolTip = null;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        if (Points is not { Count: > 0 } samples || ActualWidth < 3 || ActualHeight < 3) { return; }
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        var scale = 100d;
        if (Channel == GamingSensorChannel.Temperature)
        {
            foreach (var p in samples.Concat(ReferencePoints ?? []))
            {
                scale = Math.Max(scale, Math.Max(p.CpuTemperature ?? 0, p.GpuTemperature ?? 0));
                foreach (var device in p.SeparateAdapters ?? []) { scale = Math.Max(scale, device.Temperature ?? 0); }
            }
        }
        var duration = Span;
        void DrawSession(IReadOnlyList<GamingHardwarePoint> points, double start, bool reference)
        {
            void Curve(Brush color, Func<GamingHardwarePoint, double?> select)
            {
                var pen = new Pen(color, reference ? 1.3 : 1.5);
                if (reference) { pen.DashStyle = DashStyles.Dash; }
                Draw(drawingContext, points, pen, start, duration, scale, select);
            }
            if (Channel == GamingSensorChannel.Cpu) { Curve(Line, p => p.Cpu); return; }
            if (Channel == GamingSensorChannel.Ram) { Curve(Line, p => p.Ram); return; }
            var thermal = Channel == GamingSensorChannel.Temperature;
            if (thermal) { Curve(Line, p => p.CpuTemperature); }
            if (!points.Any(p => p.SeparateAdapters is { Length: > 0 }))
            {
                Curve(thermal ? Brushes.Plum : Line, p => thermal ? p.GpuTemperature : p.Gpu);
                return;
            }
            // Keys are session-scoped. Do not identify devices across recordings by index or name.
            var keys = points.SelectMany(s => s.SeparateAdapters?.Select(a => a.Key)
                ?? (s.GpuAdapterKey is { } key ? [key] : Array.Empty<string>())).Distinct().Take(AdapterColors.Length);
            var index = 0;
            foreach (var key in keys)
            {
                Curve(AdapterColors[index++], p =>
                {
                    if (p.GpuAdapterKey == key && p.GpuIdentityVerified) { return thermal ? p.GpuTemperature : p.Gpu; }
                    var device = p.SeparateAdapters?.FirstOrDefault(a => a.Key == key);
                    return thermal ? device?.Temperature : device?.Load;
                });
            }
        }
        DrawSession(samples, Start, false);
        if (ReferencePoints is { Count: > 0 } other) { DrawSession(other, ReferenceStart, true); }
    }

    private void Draw(DrawingContext drawingContext, IReadOnlyList<GamingHardwarePoint> samples, Pen pen, double start,
        double duration, double scale, Func<GamingHardwarePoint, double?> select)
    {
        Point? prior = null;
        double? priorSeconds = null;
        foreach (var sample in samples)
        {
            if (select(sample) is not { } value) { prior = null; priorSeconds = null; continue; }
            if (priorSeconds is { } previousTime && sample.Seconds - previousTime > 3) { prior = null; }
            var point = new Point(1 + (ActualWidth - 2) * (sample.Seconds - start) / duration,
                1 + (ActualHeight - 2) * (1 - Math.Clamp(value / scale, 0, 1)));
            if (prior is { } previous) { drawingContext.DrawLine(pen, previous, point); }
            else { drawingContext.DrawEllipse(pen.Brush, null, point, 1.5, 1.5); }
            prior = point;
            priorSeconds = sample.Seconds;
        }
    }
}
