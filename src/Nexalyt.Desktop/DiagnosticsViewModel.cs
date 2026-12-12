using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;

namespace Nexalyt.Desktop;

internal sealed partial class DiagnosticsViewModel(MainViewModel sources, Func<(GamingSessionView? Session, GamingStreamView? Stream)> currentGame,
    Func<(GamingSessionView? Session, GamingStreamView? Stream)>? wholeGame = null) : INotifyPropertyChanged, IDisposable
{
    private readonly CancellationTokenSource _lifetime = new();
    private GamingLabViewModel? _importer;
    private DiagnosticEventBatch? _events;
    private Nexalyt.Contracts.LatencyReport? _latency;
    public DiagnosticConclusion? Conclusion { get; private set; }
    public DiagnosticConclusion? LatencyConclusion { get; private set; }
    public IReadOnlyList<DiagnosticTimeContext> Timeline { get; private set; } = [];
    internal DiagnosticLogScope LogScope { get; private set; } = new();
    internal void AcceptLatencyReport(Nexalyt.Contracts.LatencyReport report)
    {
        if (_disposed) { return; }
        Nexalyt.Contracts.LatencyProtocol.Validate(report, report.Nonce); FreshAdmission(); _latency = report; RefreshInsights();
    }
    private void RefreshInsights()
    {
        var selectedInterval = _selectedInterval;
        Conclusion = DiagnosticInsights.Windows(SystemFindings, _events);
        if (_latency is { } report)
        { LatencyConclusion = DiagnosticInsights.Latency(report, _events, sources.DiagnosticResourceReadings); Timeline = DiagnosticInsights.Timeline(report, _events, sources.DiagnosticResourceReadings); }
        else { LatencyConclusion = null; Timeline = []; }
        Changed(nameof(Conclusion)); Changed(nameof(LatencyConclusion)); Changed(nameof(Timeline));
        SelectedInterval = Timeline.FirstOrDefault(row => selectedInterval is { } prior && row.FromUtc == prior.FromUtc && row.ToUtc == prior.ToUtc) ?? (Timeline.Count > 0 ? Timeline[0] : null); NotifyPresentation();
    }
    internal DiagnosticEventBatch? MaintenanceEvents => _events;
    private GamingSessionView? _game;
    private GamingStreamView? _stream;
    private GamingSessionView? _wholeGame;
    private GamingStreamView? _wholeStream;
    private DateTimeOffset _analysisAt;
    private int _readyGroups;
    private int _assessmentLevel = -1;
    private DiagnosticFinding? _systemSelection, _gameSelection;
    private bool _busy, _disposed;
    public event PropertyChangedEventHandler? PropertyChanged;
    public IReadOnlyList<DiagnosticFinding> SystemFindings { get; private set; } = [];
    public IReadOnlyList<DiagnosticFinding> GameFindings { get; private set; } = [];
    private string _systemFilter = "Tất cả", _systemSearch = "";
    public IReadOnlyList<string> SystemFilters { get; } = ["Tất cả", "Windows & phần cứng", "Ứng dụng", "Tài nguyên", "Thông tin & giới hạn"];
    public string SystemFilter { get => _systemFilter; set { if (!SystemFilters.Contains(value) || value == _systemFilter) { return; } _systemFilter = value; Changed(); RefreshSystemFilter(); } }
    public string SystemSearch { get => _systemSearch; set { if (_systemSearch == value) { return; } _systemSearch = value; Changed(); RefreshSystemFilter(); } }
    public IReadOnlyList<DiagnosticFinding> VisibleSystemFindings => SystemFindings.Where(f =>
        (_systemFilter switch
        {
            "Windows & phần cứng" => f.Rule.StartsWith("WIN-", StringComparison.Ordinal) && !f.Rule.StartsWith("WIN-APPLICATION-", StringComparison.Ordinal) || f.Rule == "SYS-STORAGE-HEALTH",
            "Ứng dụng" => f.Rule.StartsWith("WIN-APPLICATION-", StringComparison.Ordinal),
            "Tài nguyên" => f.Rule is "SYS-CPU-01" or "SYS-RAM-01" or "SYS-SPACE-01" or "SYS-THERMAL",
            "Thông tin & giới hạn" => !f.IsSystemIssue,
            _ => true
        }) && (_systemSearch.Trim() is not { Length: > 0 } text ||
            (f.Title + " " + f.Summary + " " + f.Evidence).Contains(text, StringComparison.OrdinalIgnoreCase))).ToArray();
    public string FilteredSystemCount => $"{VisibleSystemFindings.Count}/{SystemFindings.Count} mục";
    public string WindowsCoverageLabel => _events is null ? "Nhật ký: chưa đọc" : _events.MissingChannel || _events.Truncated ? "Nhật ký: một phần" : "Nhật ký: đã đọc phạm vi";
    private void RefreshSystemFilter()
    {
        var visible = VisibleSystemFindings;
        var desired = visible.Contains(SystemSelection) ? SystemSelection : visible.FirstOrDefault(f => f.IsSystemIssue) ?? (visible.Count > 0 ? visible[0] : null);
        Changed(nameof(VisibleSystemFindings)); Changed(nameof(FilteredSystemCount)); Changed(nameof(DisplayIssues)); Changed(nameof(DisplayNotes)); Changed(nameof(IssueHeading)); Changed(nameof(HasDisplayIssues)); Changed(nameof(HasFilteredOutIssues));
        // ItemsSource reset may synchronously clear a WPF two-way selection; restore after the reset.
        SystemSelection = desired;
    }
    public DiagnosticFinding? SystemSelection { get => _systemSelection; set { _systemSelection = value; Changed(); Changed(nameof(CanOpenTool)); Changed(nameof(RecommendedToolLabel)); } }
    public DiagnosticFinding? GameSelection { get => _gameSelection; set { _gameSelection = value; Changed(); NotifyGamePresentation(); } }
    public bool CanRead => !_busy && !_latencyBusy && !_hardwareBusy && !_disposed;
    internal static int ToolFor(string? rule) => rule is "SYS-DEEP-Windows integrity" or "SYS-DEEP-Mạng" ? 3 : rule is not null && rule.StartsWith("SYS-DEEP-", StringComparison.Ordinal) ? 0 : rule is not null && (rule.StartsWith("WIN-DEVICE-", StringComparison.Ordinal) || rule.StartsWith("WIN-POWERLIMIT-", StringComparison.Ordinal)) ? 0 :
        rule is not null && rule.StartsWith("WIN-INTEGRITY-", StringComparison.Ordinal) ? 3 :
        rule is not null && rule.StartsWith("WIN-MEMORY-", StringComparison.Ordinal) ? 2 :
        rule is not null && rule.StartsWith("WIN-STARTUP-", StringComparison.Ordinal) ? 4 : rule is not null && (rule.StartsWith("WIN-SERVICE-", StringComparison.Ordinal) || rule.StartsWith("WIN-TASK-", StringComparison.Ordinal)) ? 4 :
        rule is not null && (rule.StartsWith("WIN-UPDATE-", StringComparison.Ordinal) || rule.StartsWith("WIN-NETWORK-", StringComparison.Ordinal) || rule.StartsWith("WIN-CRASH-", StringComparison.Ordinal) || rule.StartsWith("WIN-RESTART-", StringComparison.Ordinal)) ? 3 :
        rule is not null && (rule.StartsWith("WIN-HARDWARE-", StringComparison.Ordinal) || rule.StartsWith("WIN-STORAGE-", StringComparison.Ordinal) || rule.StartsWith("WIN-DISPLAY-", StringComparison.Ordinal)) ? 0 :
        rule is not null && rule.StartsWith("WIN-APPLICATION-", StringComparison.Ordinal) ? 5 : rule == "SYS-SPACE-01" ? 1 : rule is "SYS-CPU-01" or "SYS-RAM-01" ? 2 : rule is "SYS-THERMAL" or "SYS-STORAGE-HEALTH" ? 0 : -1;
    public string RecommendedToolLabel => ToolFor(SystemSelection?.Rule) switch { 3 => "Xem công cụ Windows", 4 => "Xem Dịch vụ & Tác vụ", 5 => "Xem ứng dụng", 0 => "Xem phần cứng", 1 => "Phân tích ổ đĩa", 2 => "Xem Tổng quan", _ => "Chưa có công cụ phù hợp" };
    internal static bool AllowsCurrentMeasurements(DashboardState state) => state is not (DashboardState.Stopped or DashboardState.Stopping or DashboardState.Cancelled or DashboardState.Cancelling or DashboardState.Faulted);
    public bool CanOpenTool => CanRead && ToolFor(SystemSelection?.Rule) >= 0;
    public string SystemStatus { get; private set; } = "Dùng dữ liệu đã thu · không tự quét hoặc sửa máy";
    public string EventStatus { get; private set; } = "Nhật ký Windows chưa đọc · không đồng nghĩa Windows không có lỗi";
    public string GameStatus { get; private set; } = "Dùng phiên đang xem trong Gaming Lab hoặc mở .nxbench đã lưu";

    internal void AnalyzeSystem()
    {
        if (_disposed) { return; }
        var previous = SystemSelection;
        _analysisAt = DateTimeOffset.UtcNow;
        var currentMeasurements = AllowsCurrentMeasurements(sources.State);
        var findings = DiagnosticsAnalysis.System(sources.Cards, _events, _analysisAt,
            sources.CounterRows.Select(row => row.Observation).ToArray(), sources.StorageHealthCards, sources.DiagnosticCpuTemperature, sources.DiagnosticCpuTemperatureSource, currentMeasurements).ToList();
        if (!currentMeasurements)
        {
            findings.Insert(0, new("DIAG-LIVE-STOPPED", "Live đã dừng · số đo hiện tại không còn đủ", "Nhật ký và phiên đã lưu vẫn phân tích được. Số đo cũ không được coi là tình trạng máy lúc này.",
                sources.RefreshGuidance + "\n" + sources.CollectorLifecycleDetails,
                "Có thể do bạn Pause, lỗi đọc hoặc giới hạn an toàn của Nexalyt; không đồng nghĩa máy hay game bị lỗi.",
                "Xem lý do dừng trong Chi tiết nâng cao. Nếu giới hạn tài nguyên đã dừng Live, giữ lại bằng chứng; không tắt bảo vệ để tiếp tục đo.",
                "Ở lượt đo mới, kiểm tra Live còn hoạt động và phiên có mẫu cảm biến/tiến trình. So cùng cảnh và thời lượng.",
                "Thiếu dữ liệu Live còn mới; không suy nguyên nhân từ dữ liệu cũ.", "Giới hạn nguồn dữ liệu"));
        }
        findings.AddRange(DeepChecks.Where(c => c.State == "Attention").Select(c => new DiagnosticFinding("SYS-DEEP-" + c.Group, c.Title,
            c.Evidence, c.Source + " · " + c.At.ToString("O", System.Globalization.CultureInfo.InvariantCulture), c.Confidence,
            c.NextStep, c.Verify, "Bằng chứng của lượt kiểm tra sâu; không tự xác nhận nguyên nhân.", c.Confidence, 2) { LastObservedUtc = c.At, Occurrences = 1 }));
        SystemFindings = findings;
        CapturePresentation();
        _readyGroups = (HasFreshMetric("cpu.utilization") ? 1 : 0) +
            (HasFreshMetric("memory.physical.used.percent") ? 1 : 0) +
            (HasFreshVolumePair() ? 1 : 0) +
            (_events is { MissingChannel: false, Truncated: false, WindowEndUtc: { } end } && end <= _analysisAt && _analysisAt - end <= TimeSpan.FromMinutes(5) ? 1 : 0);
        _assessmentLevel = RecentEvent(e => WindowsDiagnosticEvents.Category(e) == "crash" || DiagnosticsAnalysis.HasBugcheck(e)) ? 3 :
            findings.Any(f => f.IsSystemIssue && f.Priority >= 3) ? 2 :
            HasSystemIssue ? 1 : _readyGroups == 4 ? 0 : -1;
        _systemSelection = SystemFindings.FirstOrDefault(f => previous is not null && f.Rule == previous.Rule && f.Title == previous.Title) ?? SystemFindings[0];
        RefreshSystemFilter(); RefreshInsights(); Changed(nameof(WindowsCoverageLabel));
        SystemStatus = $"Đánh giá lúc {DateTime.Now:HH:mm:ss} · {SystemFindings.Count} kết quả/giới hạn · chỉ dùng số đo hợp lệ còn mới và phần nhật ký đã đọc";
        Changed(nameof(SystemFindings)); Changed(nameof(SystemStatus)); Changed(nameof(SystemAssessment)); Changed(nameof(SystemAssessmentNote)); Changed(nameof(SystemAccent)); Changed(nameof(SystemCoverage)); Changed(nameof(SystemFindingCount)); Changed(nameof(GaugeAngle)); Changed(nameof(GaugeNeedleOpacity)); Changed(nameof(SystemCoveragePercent)); Changed(nameof(SystemCoveragePercentText)); Changed(nameof(SystemCoverageCount)); Changed(nameof(SystemCoverageExplanation)); Changed(nameof(SystemAssessmentMethod));
    }

    internal Task ReadEventsAsync() => ReadEventsCoreAsync(token => WindowsDiagnosticEvents.ReadAsync(LogScope, token));
    internal Task ReadEventsAsync(DiagnosticLogScope scope)
    { scope.Validate(); if (!CanRead) { return Task.CompletedTask; } LogScope = scope; return ReadEventsAsync(); }
    internal async Task ReadEventsCoreAsync(Func<CancellationToken, Task<DiagnosticEventBatch>> read)
    {
        if (!CanRead) { return; }
        _readFailed = false; FreshAdmission();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _reading = cancel;
        SetBusy(true); EventStatus = $"Đang đọc metadata {(LogScope.Extended ? 8 : 4)} kênh Windows · mục tiêu tối đa 8 giây…"; Changed(nameof(EventStatus));
        try
        {
            var batch = await read(cancel.Token);
            if (_lifetime.IsCancellationRequested) { return; }
            _readFailed = cancel.IsCancellationRequested; _events = batch; EventStatus = batch.Coverage; AnalyzeSystem(); AnalyzeGame();
        }
        catch (OperationCanceledException)
        { _readFailed = true; if (!_lifetime.IsCancellationRequested) { EventStatus = "Đã dừng đọc; giữ lần đọc cũ nếu có, chưa có kết quả kiểm tra mới."; } }
        catch (Exception error) when (error is IOException or InvalidOperationException or System.Security.SecurityException or UnauthorizedAccessException)
        { _readFailed = true; EventStatus = "Chưa đọc được nhật ký mới; giữ lần đọc cũ nếu có. Không nâng quyền hay sửa Windows."; }
        finally { _reading = null; SetBusy(false); Changed(nameof(EventStatus)); NotifyPresentation(); }
    }

    internal void UseCurrentGame()
    {
        if (!CanRead) { return; }
        var context = currentGame();
        if (context.Session is null || context.Stream is null)
        { GameStatus = (_game is null ? "Chưa có phiên trong Gaming Lab. Mở .nxbench hoặc chọn một phiên ở Gaming Lab trước." : "Gaming Lab chưa có phiên để lấy; giữ nguyên phiên đang hiển thị. Chọn một phiên ở Gaming Lab rồi thử lại."); Changed(nameof(GameStatus)); return; }
        _game = context.Session; _stream = context.Stream;
        var whole = wholeGame?.Invoke() ?? context;
        _wholeGame = whole.Session; _wholeStream = whole.Stream; AnalyzeGame();
    }

    internal async Task ImportGameAsync(string path)
    {
        if (!CanRead) { return; }
        SetBusy(true);
        _importer = new();
        try
        {
            await _importer.ImportAsync(path);
            if (_lifetime.IsCancellationRequested) { return; }
            if (_importer.Session is { } session && _importer.AnalysisStream is { } stream)
            { _game = _wholeGame = session; _stream = _wholeStream = stream; AnalyzeGame(); }
            else { GameStatus = _importer.Status; Changed(nameof(GameStatus)); }
        }
        finally { await _importer.CloseAsync(); _importer = null; SetBusy(false); }
    }

    private void AnalyzeGame()
    {
        if (_game is null || _stream is null) { return; }
        var previous = GameSelection;
        GameFindings = DiagnosticsAnalysis.Game(_game, _stream, _events);
        GameSelection = GameFindings.FirstOrDefault(f => previous is not null && f.Rule == previous.Rule && f.Title == previous.Title) ?? GameFindings[0];
        GameStatus = $"{_game.DisplayName} · {_game.AnalysisRange ?? "Toàn phiên"} · {_stream.Metrics?.Intervals:N0} khoảng khung · {_game.Hardware.Count} mẫu cảm biến · {_game.Processes.Count} mẫu tiến trình. " + (_game.CaptureStartUtc is null ? "Phiên cũ chưa có mốc UTC đã kiểm tra." : "Có ánh xạ UTC cho đối chiếu sự kiện.") + " Ưu tiên tối đa 8 mốc; toàn bộ biểu đồ ở Gaming Lab.";
        Changed(nameof(GameFindings)); Changed(nameof(GameStatus)); NotifyGamePresentation();
    }
    // Presentation only. Coverage is four supported input groups, never a machine health score.
    private bool HasSystemIssue => SystemFindings.Any(f => f.IsSystemIssue);
    private bool HasFreshMetric(string id) => AllowsCurrentMeasurements(sources.State) && sources.Cards.Any(c => c.Capability.MetricId == id &&
        c.Quality == Nexalyt.Domain.MeasurementQuality.Measured && c.NumericValue is { } value && double.IsFinite(value) &&
        (id is "cpu.utilization" or "memory.physical.used.percent" ? c.Capability.Unit == "%" && value is >= 0 and <= 100 : c.Capability.Unit == "GiB" && value >= 0 && (id != "storage.volume.capacity" || value > 0)) &&
        c.Observation is { } observation && _analysisAt - observation.Measurement.TimestampUtc is var age &&
        age >= TimeSpan.Zero && age <= TimeSpan.FromSeconds(15));
    private int ReadyGroups => _readyGroups;
    private bool RecentEvent(Func<WindowsDiagnosticEvent, bool> predicate) => _events?.Events.Any(e =>
        e.At <= _analysisAt && e.At >= _analysisAt.AddHours(-24) &&
        (_events.WindowStartUtc is not { } from || e.At >= from) && (_events.WindowEndUtc is not { } to || e.At <= to) && predicate(e)) == true;
    private int AssessmentLevel => _assessmentLevel;
    public string SystemAssessment => _busy ? "Đang đọc bằng chứng" : AssessmentLevel switch
    {
        3 => "Đã ghi nhận lỗi nghiêm trọng",
        2 => "Ưu tiên kiểm tra",
        1 => "Cần chú ý",
        0 => "Ổn định trong phạm vi đã đọc",
        _ => "Chưa đủ dữ liệu"
    };
    public string SystemAssessmentNote => _busy ? "Chỉ đọc dữ liệu · không thay đổi máy." : AssessmentLevel switch
    {
        3 => "Windows có mã dừng hoặc báo cáo crash hệ thống trong 24 giờ qua. Chưa xác định nguyên nhân hoặc lỗi còn đang xảy ra.",
        2 => "Có sự kiện gần đây hoặc cảnh báo sức khỏe ổ đã thu. Xem nguồn và thời điểm trước khi xử lý.",
        1 => "Có dấu hiệu cần xem lại. Sự kiện lịch sử không chứng minh máy đang lỗi hoặc xác định được thủ phạm.",
        _ => "Chỉ đánh giá phần dữ liệu đã đọc; không có dấu hiệu không đồng nghĩa toàn bộ máy đã được kiểm tra."
    };
    public string SystemAccent => _busy ? "#52DDEB" : AssessmentLevel switch
    {
        3 => "#FF7684",
        2 => "#FF9D58",
        1 => "#F3CB64",
        0 => "#43DEB2",
        _ => "#A8BBD0"
    };
    public double GaugeAngle => AssessmentLevel switch { 3 => 66, 2 => 22, 1 => -22, 0 => -66, _ => -82 };
    public double GaugeNeedleOpacity => AssessmentLevel < 0 || _busy ? .35 : 1;
    public int SystemCoveragePercent => ReadyGroups * 25;
    public string SystemCoveragePercentText => $"{SystemCoveragePercent}%";
    public string SystemCoverageCount => $"{ReadyGroups}/4 nhóm có đủ dữ liệu";
    public string SystemCoverageExplanation => SystemCoverageCount + ". Tỷ lệ nhóm đầu vào sẵn sàng, không phải điểm sức khỏe. Mỗi nhóm chiếm 25%: " +
        "tải CPU, RAM, dung lượng ổ Windows (số đo hợp lệ trong 15 giây) và nhật ký System + Application " +
        "(lần đọc không quá 5 phút tại lúc phân tích, không thiếu kênh hoặc bị cắt). Đây là ảnh chụp tại giờ đánh giá, bấm Kiểm tra Windows để cập nhật. Nguồn thiếu/cũ không được tính. " +
        "100% chỉ là đủ bốn nhóm này, không phải đã kiểm tra toàn bộ phần cứng/Windows.";
    public string SystemAssessmentMethod => GaugeTitle + ". Vòng cung phản ánh mức cần chú ý theo bằng chứng đã đọc. " +
        "Mã dừng hợp lệ hoặc crash hệ thống gần đây được ưu tiên; WHEA corrected vẫn cần theo dõi. " +
        "Xanh chỉ áp dụng cho phạm vi nhật ký System/Application đã hoàn tất; không phải điểm sức khỏe toàn máy.";
    public string SystemCoverage => _events is null ? "Nhật ký chưa đọc · chỉ dùng số đo còn mới khi có."
        : _events.Coverage + (_events.WindowEndUtc is { } at ? $" Lần đọc UTC {at:O}." : " Chưa có mốc đọc xác nhận.");
    public string SystemFindingCount => $"{SystemFindings.Count(f => f.IsSystemIssue)} dấu hiệu · {SystemFindings.Count(f => !f.IsSystemIssue)} thông tin / giới hạn";
    public string GameName => _game?.DisplayName ?? "Chọn hoặc mở phiên benchmark";
    public string GameFrameCount => _stream?.Metrics is { } metrics ? $"{metrics.Intervals:N0} khoảng khung" : "Chưa có khung hình";
    public string GameSensorCount => _game is null ? "Cảm biến · chưa có phiên" : $"Cảm biến · {_game.Hardware.Count:N0} mẫu";
    public string GameProcessCount => _game is null ? "Tiến trình · chưa có phiên" : $"Tiến trình · {_game.Processes.Count:N0} mẫu";
    public string GameQualityNote => _game is null ? "Mở một phiên để xem bằng chứng. Không tự thu game hoặc cảm biến ở trang này."
        : _game.Trace.HasKnownLoss || _game.Trace.LimitReached ? "Phiên mất dữ liệu hoặc chạm giới hạn. Không quy nguyên nhân hoặc coi kết quả là đầy đủ."
        : _game.Hardware.Count == 0 || _game.Processes.Count == 0 ? "Thiếu cảm biến hoặc tiến trình đồng thời; chưa đủ bằng chứng để xác định nguyên nhân."
        : "Có dữ liệu hệ thống trong phiên; chỉ đối chiếu mẫu đúng nguồn và thời điểm. Tương quan không chứng minh nguyên nhân.";
    public Nexalyt.Modules.Telemetry.Gaming.GameFrameSeries? GameSeries => _stream?.Stream;
    public long? GameCaptureStart => _game?.CaptureStart;
    public double GameDuration => _game?.DurationSeconds ?? 0;
    public string GameMissingBrief => GameSelection?.Missing is { } missing
        ? missing.Split(" Khung UTC ", StringSplitOptions.None)[0] : "Mở phiên để xem dữ liệu còn thiếu.";
    private int SelectedSpikeIndex => GameSelection is { Rule: "GAME-SPIKE" } selected ? GameFindings.ToList().IndexOf(selected) : -1;
    public IReadOnlyList<Nexalyt.Modules.Telemetry.Gaming.GameFrame> SelectedGameFrames =>
        SelectedSpikeIndex is >= 0 and var index && _stream?.Metrics is { } metrics && index < metrics.FirstSpikes.Count
            ? [metrics.FirstSpikes[index]] : [];
    public string GameSpikeValue => SelectedGameFrames is { Count: > 0 } frames
        ? $"{frames[0].Milliseconds:0.##} ms" : "—";
    public string GameSpikePosition => SelectedGameFrames is { Count: > 0 } frames && _game?.CaptureStart is { } start
        ? $"Giây {System.Diagnostics.Stopwatch.GetElapsedTime(start, frames[0].Qpc).TotalSeconds:0.#}" : "Khoảng đang xem";
    private void NotifyGamePresentation()
    {
        foreach (var name in new[] { nameof(GameName), nameof(GameFrameCount), nameof(GameSensorCount), nameof(GameProcessCount),
            nameof(GameQualityNote), nameof(GameSeries), nameof(GameCaptureStart), nameof(GameDuration),
            nameof(SelectedGameFrames), nameof(GameSpikeValue), nameof(GameSpikePosition), nameof(GameMissingBrief), nameof(CanOpenGaming) }) { Changed(name); }
    }

    public bool CanOpenGaming => CanRead && _wholeGame is not null && _wholeStream is not null && _stream is not null;
    internal bool OpenGaming(Func<GamingSessionView, GamingStreamView, GamingStreamView, bool> open)
    {
        if (!CanOpenGaming) { return false; }
        if (open(_wholeGame!, _wholeStream!, _stream!)) { return true; }
        GameStatus = "Gaming Lab đang bận thu/xử lý hoặc ngữ cảnh phiên không còn phù hợp. Giữ nguyên phiên; thử lại khi tác vụ kết thúc.";
        Changed(nameof(GameStatus)); return false;
    }

    private static readonly System.Text.Json.JsonSerializerOptions ChatJsonOptions = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    internal DiagnosticsChatContext ChatContext(bool system)
    {
        static string Short(string? value, int max) => value is null ? "" : value.Length <= max ? value : value[..max] + " [rút gọn]";
        var selected = system ? SystemSelection : GameSelection;
        string Project(int count)
        {
        var projection = new
        {
            viewingImportedReport = _importedReport,
            reportWarning = _importedReport ? "Dữ liệu từ tệp, chưa xác thực tác giả; không phải lượt kiểm tra mới, không cấp quyền áp dụng." : "Nhận định theo thời điểm/nguồn từng mục; không mặc định mọi nguồn đều mới.",
            deepChecksTotal = system ? DeepChecks.Count : 0,
            deepChecksOmitted = system ? Math.Max(0, DeepChecks.Count - count) : 0,
            deepChecks = system ? DeepChecks.OrderByDescending(c => c.State == "Attention").ThenByDescending(c => c.At).Take(count).Select(c => new { Group = Short(c.Group,64), Title = Short(c.Title,100), c.State, Evidence = Short(c.Evidence,700), Confidence = Short(c.Confidence,160), NextStep = Short(c.NextStep,200), Verify = Short(c.Verify,200), c.At, Source = Short(c.Source,128) }).ToArray() : null,
            scope = system ? "Chẩn đoán toàn hệ thống, chỉ đọc" : "Điều tra phiên benchmark, chỉ đọc",
            status = system ? GaugeTitle : GameQualityNote,
            coverage = system ? SystemCoverage : $"{GameFrameCount}; {GameSensorCount}; {GameProcessCount}",
            selected = selected is null ? null : new
            {
                selected.Rule,
                selected.Title,
                selected.Summary,
                evidence = system ? Short(selected.Evidence, 1000) : "Dữ liệu số đã lược định danh ở benchmark bên dưới.",
                Suspected = Short(selected.Suspected, 600),
                FirstStep = Short(selected.FirstStep, 600),
                Verify = Short(selected.Verify, 600),
                missing = system ? Short(selected.Missing, 600) : GameMissingBrief,
                selected.Confidence
            },
            benchmark = !system && _game is { } game && _stream is { Metrics: not null } stream
                ? Short(GamingDiagnosis.Evidence(game, stream), 6500) : null
        };
        return System.Text.Json.JsonSerializer.Serialize(projection, ChatJsonOptions);
        }
        var count = Math.Min(8, DeepChecks.Count); var evidence = Project(count);
        while (count > 0 && System.Text.Encoding.UTF8.GetByteCount(evidence) > 22 * 1024) { evidence = Project(--count); }
        return new(system, (system ? "Hệ thống · " : "Game · ") + (selected?.Title ?? "Chưa có phiên"), evidence);
    }
    internal DiagnosticsChatContext LatencyChatContext()
    {
        static string Short(string value) => value.Length <= 64 ? value : value[..64] + "…";
        var report = _latency;
        var projection = new
        {
            scope = "Độ trễ hệ thống",
            status = _latencyBusy ? "Đang đo; báo cáo bên dưới là lần trước nếu có" : report is null ? "Chưa có lần đo" : report.Complete ? "Đã đo đủ thời gian; chưa xác nhận nguyên nhân" : "Kết quả một phần",
            definition = "Thời gian xử lý DPC/ISR theo QPC, gồm cả ISR67 và ISR-MSI50 nếu có. Không phải interrupt-to-process, độ trễ chuột, điểm sức khỏe hay FPS.",
            report = report is null ? null : new
            {
                report.StartedUtc, report.DurationSeconds, report.RequestedDurationSeconds, report.StopReason,
                report.DpcCount, report.IsrCount, report.HighestDpcUs, report.HighestIsrUs, report.HardFaults,
                report.EventsLost, report.BuffersLost, report.Limited, report.InvalidEvents, report.UnmappedRoutines,
                report.CpuCoveragePartial, report.TimelineTruncated, report.ClockDiscontinuous,
                report.IsrClasses, report.IsrClassesComplete,
                drivers = report.Modules.Take(8).Select(row => new { Module = Short(row.Module), row.DpcCount, row.IsrCount, row.HighestDpcUs, row.HighestIsrUs }),
                faults = report.Processes.Take(4).Select(row => new { Process = Short(row.Process), row.HardFaults }),
                cpu = report.CpuActivity.OrderByDescending(row => row.CpuPercent).Take(4).Select(row => new { Process = Short(row.Process), row.FromSeconds, row.ToSeconds, row.CpuPercent })
            },
            interval = SelectedInterval is not { } interval ? null : new { interval.FromUtc, interval.ToUtc, interval.Dpc, interval.Isr, interval.PeakUs, interval.Driver, interval.HardFaults, interval.MatchedEvents, interval.Relationship },
            guidance = LatencyConclusion is null ? null : new { LatencyConclusion.Focus, LatencyConclusion.NextStep, LatencyConclusion.Verify }
        };
        return new(true, "Độ trễ hệ thống · " + LatencyQualityLabel, System.Text.Json.JsonSerializer.Serialize(projection), true);
    }
    private void SetBusy(bool busy) { _busy = busy; NotifyPresentation(); Changed(nameof(CanRead)); Changed(nameof(CanOpenTool)); Changed(nameof(CanOpenGaming)); Changed(nameof(SystemAssessment)); Changed(nameof(SystemAssessmentNote)); Changed(nameof(SystemAccent)); Changed(nameof(GaugeNeedleOpacity)); }
    private void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
    public void Dispose() { if (_disposed) { return; } _disposed = true; _lifetime.Cancel(); _ = _importer?.CloseAsync(); _lifetime.Dispose(); }
}
