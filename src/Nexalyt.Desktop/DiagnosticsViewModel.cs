using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;

namespace Nexalyt.Desktop;

internal sealed class DiagnosticsViewModel(MainViewModel sources, Func<(GamingSessionView? Session, GamingStreamView? Stream)> currentGame) : INotifyPropertyChanged, IDisposable
{
    private readonly CancellationTokenSource _lifetime = new();
    private GamingLabViewModel? _importer;
    private DiagnosticEventBatch? _events;
    private GamingSessionView? _game;
    private GamingStreamView? _stream;
    private DiagnosticFinding? _systemSelection, _gameSelection;
    private bool _busy;
    public event PropertyChangedEventHandler? PropertyChanged;
    public IReadOnlyList<DiagnosticFinding> SystemFindings { get; private set; } = [];
    public IReadOnlyList<DiagnosticFinding> GameFindings { get; private set; } = [];
    public DiagnosticFinding? SystemSelection { get => _systemSelection; set { _systemSelection = value; Changed(); } }
    public DiagnosticFinding? GameSelection { get => _gameSelection; set { _gameSelection = value; Changed(); } }
    public bool CanRead => !_busy;
    public string SystemStatus { get; private set; } = "Dùng dữ liệu đã thu · không tự quét hoặc sửa máy";
    public string EventStatus { get; private set; } = "Nhật ký Windows chưa đọc · không đồng nghĩa Windows không có lỗi";
    public string GameStatus { get; private set; } = "Dùng phiên đang xem trong Gaming Lab hoặc mở .nxbench đã lưu";

    internal void AnalyzeSystem()
    {
        var findings = DiagnosticsAnalysis.System(sources.Cards, _events, DateTimeOffset.UtcNow).ToList();
        if (sources.MonitoringSamples > 0 && sources.State is DashboardState.Stopped or DashboardState.Faulted)
        {
            findings.Insert(0, new("DIAG-LIVE-STOPPED", "Live đã dừng · số đo hiện tại không còn đủ", "Nhật ký và phiên đã lưu vẫn phân tích được. Số đo cũ không được coi là tình trạng máy lúc này.",
                sources.RefreshGuidance + "\n" + sources.CollectorLifecycleDetails,
                "Có thể do bạn Pause, lỗi đọc hoặc giới hạn an toàn của Nexalyt; không đồng nghĩa máy hay game bị lỗi.",
                "Xem lý do dừng trong Chi tiết nâng cao. Nếu giới hạn tài nguyên đã dừng Live, giữ lại bằng chứng; không tắt bảo vệ để tiếp tục đo.",
                "Ở lượt đo mới, kiểm tra Live còn hoạt động và phiên có mẫu cảm biến/tiến trình. So cùng cảnh và thời lượng.",
                "Thiếu dữ liệu Live còn mới; không suy nguyên nhân từ dữ liệu cũ.", "Giới hạn nguồn dữ liệu"));
        }
        SystemFindings = findings;
        SystemSelection = SystemFindings[0];
        SystemStatus = $"Đánh giá lúc {DateTime.Now:HH:mm:ss} · {SystemFindings.Count} kết quả/giới hạn · chỉ dùng số đo hợp lệ còn mới và phần nhật ký đã đọc";
        Changed(nameof(SystemFindings)); Changed(nameof(SystemStatus));
    }

    internal async Task ReadEventsAsync()
    {
        if (_busy || _lifetime.IsCancellationRequested) { return; }
        SetBusy(true); EventStatus = "Đang đọc metadata System/Application · mục tiêu tối đa 8 giây…"; Changed(nameof(EventStatus));
        try
        {
            var batch = await WindowsDiagnosticEvents.ReadAsync(_lifetime.Token);
            if (_lifetime.IsCancellationRequested) { return; }
            _events = batch; EventStatus = batch.Coverage; AnalyzeSystem(); AnalyzeGame();
        }
        catch (OperationCanceledException)
        { if (!_lifetime.IsCancellationRequested) { EventStatus = "Đã dừng đọc vì hết thời gian; chưa có kết quả mới, không suy Windows không có lỗi."; } }
        catch (Exception error) when (error is IOException or InvalidOperationException or System.Security.SecurityException or UnauthorizedAccessException)
        { EventStatus = "Chưa đọc được nhật ký; số đo và phiên game vẫn dùng được. Không nâng quyền hay sửa Windows."; }
        finally { SetBusy(false); Changed(nameof(EventStatus)); }
    }

    internal void UseCurrentGame()
    {
        var context = currentGame();
        if (context.Session is null || context.Stream is null)
        { GameStatus = "Chưa có phiên trong Gaming Lab. Mở .nxbench hoặc chọn một phiên ở Gaming Lab trước."; Changed(nameof(GameStatus)); return; }
        _game = context.Session; _stream = context.Stream; AnalyzeGame();
    }

    internal async Task ImportGameAsync(string path)
    {
        if (_busy || _lifetime.IsCancellationRequested) { return; }
        SetBusy(true);
        _importer = new();
        try
        {
            await _importer.ImportAsync(path);
            if (_lifetime.IsCancellationRequested) { return; }
            if (_importer.Session is { } session && _importer.AnalysisStream is { } stream)
            { _game = session; _stream = stream; AnalyzeGame(); }
            else { GameStatus = _importer.Status; Changed(nameof(GameStatus)); }
        }
        finally { await _importer.CloseAsync(); _importer = null; SetBusy(false); }
    }

    private void AnalyzeGame()
    {
        if (_game is null || _stream is null) { return; }
        GameFindings = DiagnosticsAnalysis.Game(_game, _stream, _events);
        GameSelection = GameFindings[0];
        GameStatus = $"{_game.DisplayName} · {_game.AnalysisRange ?? "Toàn phiên"} · {_stream.Metrics?.Intervals:N0} khoảng khung · {_game.Hardware.Count} mẫu cảm biến · {_game.Processes.Count} mẫu tiến trình. " + (_game.CaptureStartUtc is null ? "Phiên cũ chưa có mốc UTC đã kiểm tra." : "Có ánh xạ UTC cho đối chiếu sự kiện.") + " Ưu tiên tối đa 8 mốc; toàn bộ biểu đồ ở Gaming Lab.";
        Changed(nameof(GameFindings)); Changed(nameof(GameStatus));
    }
    private void SetBusy(bool busy) { _busy = busy; Changed(nameof(CanRead)); }
    private void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
    public void Dispose() { _lifetime.Cancel(); _ = _importer?.CloseAsync(); _lifetime.Dispose(); }
}
