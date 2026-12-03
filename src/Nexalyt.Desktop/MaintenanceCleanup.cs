using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;

namespace Nexalyt.Desktop;

internal enum CleanupKind { UserTemp, SystemTemp, Recycle, Shader, Components, Delivery }
internal sealed class CleanupGroup(CleanupKind kind, string name, string description, string warning, Func<bool> editable) : INotifyPropertyChanged
{
    public CleanupKind Kind { get; } = kind;
    public string Name { get; } = name;
    public string Label => Name;
    public string Description { get; } = description;
    public bool IsRecycle => Kind == CleanupKind.Recycle;
    public string Glyph => Kind switch {
        CleanupKind.Recycle => "M4,5 H16 L15,19 H5 Z M2,5 H18 M7,5 V2 H13 V5 M8,8 V16 M12,8 V16",
        CleanupKind.Components => "M3,6 H17 V18 H3 Z M3,10 H17 M7,2 V7 M13,2 V7",
        CleanupKind.Delivery => "M10,1 V13 M5,8 L10,13 L15,8 M3,13 V18 H17 V13",
        CleanupKind.Shader => "M3,3 H17 V17 H3 Z M7,7 H13 V13 H7 Z M0,6 H3 M0,10 H3 M0,14 H3 M17,6 H20 M17,10 H20 M17,14 H20",
        _ => "M2,5 H8 L11,8 H18 V18 H2 Z M2,5 V2 H8 L11,5"
    };
    public string Warning { get; } = warning;
    public long? Bytes { get; internal set; }
    public string State { get; internal set; } = "Chưa quét";
    public string Details { get; internal set; } = "";
    internal MaintenanceFile[] Candidates { get; set; } = [];
    internal DateTimeOffset At { get; set; }
    internal bool Ready { get; set; }
    internal bool NeedsAnalysis => Kind is CleanupKind.Components or CleanupKind.Delivery && !Ready && State is not ("Giữ lại" or "Không cần dọn");
    public bool CanChoose => editable() && (Ready || NeedsAnalysis);
    public string Size => Bytes is { } bytes ? MaintenanceInspection.Size(bytes) : "Chưa rõ dung lượng";
    private bool _selected;
    public bool Selected { get => _selected; set { if (!CanChoose || value == _selected) { return; } _selected = value; Notify(); SelectionChanged?.Invoke(); } }
    internal event Action? SelectionChanged;
    public event PropertyChangedEventHandler? PropertyChanged;
    internal void Reset() { _selected = false; Ready = false; Candidates = []; Bytes = null; State = "Chưa quét"; Details = ""; At = default; Refresh(); }
    internal void Refresh() { if (!Ready && !NeedsAnalysis) { _selected = false; } foreach (var key in new[] { nameof(CanChoose), nameof(Size), nameof(State), nameof(Details), nameof(Selected) }) { Notify(key); } }
    private void Notify([CallerMemberName] string? key = null) => PropertyChanged?.Invoke(this, new(key));
}
internal sealed record CleanupPreview(long Generation, DateTimeOffset At, IReadOnlyList<CleanerPlan> Files, RecycleSnapshot? Recycle, IReadOnlyList<WindowsRepairTask> SystemTasks, string Text);

internal sealed partial class MaintenanceViewModel
{
    private CleanupGroup[]? _cleanupGroups;
    private long _cleanupGeneration;
    private bool _cleanupConsumed;
    internal bool CleanupQueueActive { get; private set; }
    public IReadOnlyList<CleanupGroup> CleanupGroups => _cleanupGroups ??= CreateCleanupGroups();
    private CleanupGroup[] CreateCleanupGroups()
    {
        CleanupGroup Row(CleanupKind kind, string name, string description, string warning)
        {
            var row = new CleanupGroup(kind, name, description, warning, () => CanScan && !_cleanupConsumed);
            row.SelectionChanged += () => { _cleanupGeneration++; CleanupNotify(); };
            return row;
        }
        return [
            Row(CleanupKind.UserTemp, "Temp tài khoản", "Mọi loại tệp tạm đã quét, kể cả tệp mới.", "Đóng ứng dụng trước. Tệp không bị khóa vẫn có thể còn cần."),
            Row(CleanupKind.SystemTemp, "Temp Windows", "Tệp tạm Windows mà tài khoản hiện tại có quyền xử lý.", "Mục thiếu quyền hoặc đang dùng sẽ được giữ lại."),
            Row(CleanupKind.Recycle, "Thùng rác", "Thùng rác của tài khoản trên đúng ổ đã chọn.", "Xóa vĩnh viễn. Windows có xác nhận riêng; không có Undo."),
            Row(CleanupKind.Shader, "Cache NVIDIA", "Cache DXCache / GLCache đã nhận diện, không gồm dữ liệu game.", "Đóng game. Cache tạo lại có thể gây khựng tạm thời."),
            Row(CleanupKind.Components, "Windows Update · thành phần cũ", "Dọn thành phần cập nhật cũ mà Windows đề nghị loại bỏ.", "Cần quyền quản trị và có thể mất vài phút. Không thể hoàn tác."),
            Row(CleanupKind.Delivery, "Cache phân phối cập nhật", "Dọn cache tải và chia sẻ cập nhật không ghim.", "Cần quyền quản trị. Giữ nguyên khi nguồn đang dùng hoặc chưa xác minh.")
        ];
    }
    private CleanupGroup? _cleanupSelected;
    public CleanupGroup CleanupSelected { get => _cleanupSelected ?? CleanupGroups[0]; set { if (value is null) { return; } _cleanupSelected = value; Changed(); } }
    public bool CleanupWorking => _busy;
    public bool CanCleanupAction => CanScan && _journalAvailable && !_cleanupConsumed && CleanupGroups.Any(g => g.Selected);
    public string CleanupAction => CleanupGroups.Any(g => g.Selected && g.NeedsAnalysis) ? "Phân tích trước" : "Xem trước";
    public string CleanupSelectionSummary
    {
        get
        {
            var selected = CleanupGroups.Where(g => g.Selected).ToArray();
            if (selected.Length == 0) { return "Chưa chọn nhóm nào"; }
            var known = selected.Where(g => g.Bytes.HasValue).ToArray(); var unknown = selected.Length - known.Length;
            return $"{selected.Length} nhóm đã chọn · " + (known.Length == 0 ? "Chưa rõ dung lượng" : "Tối đa " + MaintenanceInspection.Size(known.Sum(g => g.Bytes!.Value))) + (unknown > 0 && known.Length > 0 ? $" + {unknown} nhóm chưa rõ dung lượng" : "");
        }
    }
    public string CleanupNotice => !_journalAvailable ? CleanupAvailability : _cleanupConsumed ? "Lượt dọn đã kết thúc. Quét lại trước lượt tiếp theo." : "Chưa có tác động trước khi bạn xem trước và xác nhận.";
    private void CleanupNotify()
    {
        if (_cleanupGroups is not null) { foreach (var row in _cleanupGroups) { row.Refresh(); } }
        foreach (var key in new[] { nameof(CanCleanupAction), nameof(CleanupAction), nameof(CleanupSelectionSummary), nameof(CleanupNotice), nameof(CleanupWorking), nameof(CleanupSelected) }) { Changed(key); }
    }
    internal static (MaintenanceFootprint Footprint, MaintenanceFile[] Files) InspectManual(string group, string root, CancellationToken token)
    {
        if (group is not (SafeCleaner.ManualTempGroup or SafeCleaner.WindowsTempGroup)) { throw new IOException("ManualTempScopeRequired"); }
        var rows = new List<MaintenanceFile>(); var timer = System.Diagnostics.Stopwatch.StartNew();
        var footprint = MaintenanceInspection.Inspect(group, root, DateTimeOffset.UtcNow, rows, token, () => timer.Elapsed > TimeSpan.FromSeconds(12), retainManual: true);
        return (footprint, rows.Where(r => r.CanSelect).Take(SafeCleaner.MaximumManual).ToArray());
    }
    private static (MaintenanceFootprint[] Sources, MaintenanceFile[] Files) InspectShader(CancellationToken token)
    {
        var rows = new List<MaintenanceFile>(); var sources = new List<MaintenanceFootprint>(); var timer = System.Diagnostics.Stopwatch.StartNew();
        foreach (var name in new[] { "NVIDIA DXCache", "NVIDIA GLCache" })
        { sources.Add(MaintenanceInspection.Inspect(name, SafeCleaner.Root(name), DateTimeOffset.UtcNow, rows, token, () => timer.Elapsed > TimeSpan.FromSeconds(12))); }
        return (sources.ToArray(), rows.Where(r => r.CanSelect).OrderByDescending(r => r.Bytes).Take(SafeCleaner.MaximumSelected).ToArray());
    }
    private void InvalidateRecycleScope()
    {
        _cleanupGeneration++;
        _cleanupGroups?.Single(g => g.Kind == CleanupKind.Recycle).Reset(); CleanupNotify();
    }
    internal async Task ScanCleanupAsync()
    {
        if (!CanScan) { return; }
        _cleanupConsumed = false; _cleanupGeneration++; foreach (var row in CleanupGroups) { row.Reset(); }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _scan = stop;
        SetBusy(true); Status = "Đang quét chỉ đọc…"; Changed(nameof(Status));
        try
        {
            foreach (var row in CleanupGroups)
            {
                stop.Token.ThrowIfCancellationRequested(); Status = "Đang đọc " + row.Name; Changed(nameof(Status));
                if (row.Kind is CleanupKind.Components or CleanupKind.Delivery) { row.State = "Cần phân tích trước"; row.At = DateTimeOffset.UtcNow; continue; }
                if (row.Kind == CleanupKind.Recycle)
                {
                    try { var work = Task.Run(() => RecycleBinAccess.Query(RecycleDrive), stop.Token); _active = work; Recycle = await work; row.Bytes = Recycle.Bytes; row.Ready = Recycle.Items > 0; row.State = row.Ready ? "Có thể xem trước" : "Không có mục"; row.Details = RecycleStatus; }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { row.State = "Giữ lại"; row.Details = "Không đọc được Thùng rác; chưa xác định số mục hoặc dung lượng."; }
                }
                else if (row.Kind == CleanupKind.Shader)
                {
                    var work = Task.Run(() => InspectShader(stop.Token), stop.Token); _active = work; var snapshot = await work;
                    row.Candidates = snapshot.Files; var sources = snapshot.Sources;
                    row.Bytes = sources.All(g => g.Partial && g.Files == 0) ? null : row.Candidates.Sum(g => g.Bytes); row.Ready = row.Candidates.Length > 0; row.State = row.Ready ? sources.Any(g => g.Partial) ? "Có thể xem trước · một phần" : "Có thể xem trước" : sources.Any(g => g.Partial) ? "Giữ lại" : "Không có ứng viên";
                    row.Details = $"{row.Candidates.Length} ứng viên trong mẫu. Tối đa 40 tệp cache/lượt. " + string.Join("\n", sources.Select(g => g.State));
                }
                else
                {
                    var source = row.Kind == CleanupKind.UserTemp ? SafeCleaner.ManualTempGroup : SafeCleaner.WindowsTempGroup;
                    var work = Task.Run(() => InspectManual(source, SafeCleaner.Root(source), stop.Token), stop.Token); _active = work; var result = await work;
                    row.Candidates = result.Files; row.Bytes = result.Footprint.Files == 0 && result.Footprint.Partial ? null : result.Files.Sum(f => f.Bytes);
                    row.Ready = row.Candidates.Length > 0; row.State = row.Ready ? result.Footprint.Partial ? "Có thể xem trước · một phần" : "Có thể xem trước" : result.Footprint.Partial ? "Giữ lại" : "Không có ứng viên";
                    row.Details = $"{result.Footprint.Files:N0} tệp quan sát; {row.Candidates.Length:N0} ứng viên. Tối đa 5.000 mục, 256 thư mục, 4 cấp con, 12 giây/nguồn; thư mục được giữ lại. " + result.Footprint.State;
                }
                row.At = DateTimeOffset.UtcNow; row.Refresh();
            }
            Status = "Đã quét. Chọn nhóm để xem trước; kết quả một phần được ghi rõ.";
        }
        catch (OperationCanceledException) { Status = "Đã dừng quét; không có tệp bị xóa."; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { Status = "Không đọc đủ nguồn. Giữ lại mục chưa xác minh."; }
        finally { _active = null; _scan = null; SetBusy(false); Notify(); CleanupNotify(); Changed(nameof(RecycleStatus)); }
    }
    private static WindowsRepairTask AnalysisTask(CleanupKind kind) => kind == CleanupKind.Components ? WindowsRepairTask.AnalyzeComponents : WindowsRepairTask.AnalyzeDelivery;
    internal async Task AnalyzeCleanupAsync()
    {
        if (!CanCleanupAction) { return; }
        var scope = CleanupGroups.Where(g => g.Selected && g.NeedsAnalysis).ToArray(); if (scope.Length == 0) { return; }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _scan = stop; CleanupQueueActive = true; SetBusy(true);
        try
        {
            foreach (var row in scope)
            {
                if (stop.IsCancellationRequested) { Status = "Đã dừng trước nhóm tiếp theo."; break; }
                RepairActive = true; Status = "Đang phân tích " + row.Name; Changed(nameof(Status));
                var progress = new Progress<string>(text => { row.Details = text; row.Refresh(); });
                var work = WindowsRepair.RunAsync(AnalysisTask(row.Kind), progress); _active = work; var result = await work;
                row.Ready = result.State == "Ready" && !result.Restart; row.State = row.Ready ? "Đủ điều kiện dọn · chưa rõ dung lượng" : result.State == "Cancelled" ? "Cần phân tích trước" : result.State == "NotNeeded" ? "Không cần dọn" : "Giữ lại";
                row.Details = result.Summary + "\n" + result.NextStep + "\n" + result.Output; row.At = DateTimeOffset.UtcNow; row.Refresh();
                Status = result.Summary; if (result.State is "Cancelled" or "Failed" or "Unverified") { break; }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception or System.Security.Cryptography.CryptographicException or OperationCanceledException)
        { Status = "Phân tích chưa hoàn tất; không cho phép dọn nhóm hệ thống chưa xác minh."; }
        finally { _active = null; RepairActive = false; CleanupQueueActive = false; _scan = null; _cleanupGeneration++; SetBusy(false); Notify(); CleanupNotify(); }
        await LoadHistoryAsync();
    }
    internal async Task<CleanupPreview?> PreviewCleanupAsync()
    {
        if (!CanCleanupAction || CleanupGroups.Any(g => g.Selected && (!g.Ready || g.At > DateTimeOffset.UtcNow || DateTimeOffset.UtcNow - g.At > TimeSpan.FromMinutes(5)))) { Status = "Quét/phân tích lại phạm vi trước khi dọn."; Changed(nameof(Status)); return null; }
        var rows = CleanupGroups.Where(g => g.Selected).ToArray(); var generation = _cleanupGeneration; var plans = new List<CleanerPlan>(); var tasks = new List<WindowsRepairTask>(); RecycleSnapshot? recycle = null;
        SetBusy(true);
        try
        {
            foreach (var row in rows)
            {
                _lifetime.Token.ThrowIfCancellationRequested();
                if (row.Kind == CleanupKind.Recycle) { recycle = Recycle; continue; }
                if (row.Kind is CleanupKind.Components or CleanupKind.Delivery) { tasks.Add(row.Kind == CleanupKind.Components ? WindowsRepairTask.CleanComponents : WindowsRepairTask.CleanDelivery); continue; }
                foreach (var batch in row.Candidates.Chunk(SafeCleaner.MaximumSelected))
                {
                    _lifetime.Token.ThrowIfCancellationRequested();
                    var work = Task.Run(() => SafeCleaner.PreviewCore(batch, row.Kind == CleanupKind.Shader, SafeCleaner.Root, row.Kind is CleanupKind.UserTemp or CleanupKind.SystemTemp), _lifetime.Token); _active = work;
                    plans.Add(await work); _lifetime.Token.ThrowIfCancellationRequested();
                }
            }
            var text = string.Join("\n", rows.Select(r => r.Name + " · " + r.Size)) + "\n\n" + string.Join("\n\n", plans.Select(p => p.Preview)) +
                (recycle is null ? "" : $"\n\nThùng rác: toàn bộ tài khoản trên {recycle.Drive}, {recycle.Items} mục. Có xác nhận riêng của Windows.") +
                (tasks.Count == 0 ? "" : "\n\nTác vụ hệ thống: kiểm tra điều kiện lại qua helper UAC trước khi chạy; không tự restart, không Undo. Dung lượng chưa rõ không được tính thành 0 byte.") +
                "\n\nChỉ phạm vi đã đọc/xem trước. Tệp thay đổi/đang dùng/thiếu quyền sẽ giữ lại. Không xóa thư mục.";
            _lifetime.Token.ThrowIfCancellationRequested();
            return new(generation, DateTimeOffset.UtcNow, plans.AsReadOnly(), recycle, tasks.AsReadOnly(), text);
        }
        catch (OperationCanceledException) { Status = "Đã dừng xem trước; chưa có tác động."; return null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { Status = "Không lập được xem trước; chưa có tác động. Quét lại hoặc xem nguồn bị chặn."; return null; }
        finally { _active = null; SetBusy(false); Notify(); }
    }
    internal async Task ExecuteCleanupAsync(CleanupPreview preview, nint owner)
    {
        if (!CanCleanupAction || preview.Generation != _cleanupGeneration || preview.At > DateTimeOffset.UtcNow || DateTimeOffset.UtcNow - preview.At > TimeSpan.FromMinutes(5)) { return; }
        _cleanupConsumed = true; _cleanupGeneration++; CleanupQueueActive = true;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _scan = stop; SetBusy(true);
        var reports = new List<string>();
        async Task Execute()
        {
            foreach (var plan in preview.Files)
            {
                if (stop.IsCancellationRequested) { return; }
                Status = "Đang dọn tệp đã xác nhận…"; Changed(nameof(Status));
                if (plan.Targets.Count == 0) { reports.Add("Không có tệp đủ điều kiện; giữ nguyên.\n" + string.Join('\n', plan.Skipped)); continue; }
                var result = await Task.Run(() => SafeCleaner.Execute(plan, MaintenanceJournal.DefaultRoot, stop.Token)); reports.Add(result.Summary + "\n" + result.Details);
                if (!result.JournalVerified || result.Failed > 0 || result.State is "RecoveryRequired" or "Cancelled") { stop.Cancel(); return; }
            }
            if (preview.Recycle is { } bin && !stop.IsCancellationRequested)
            { Status = "Đang chờ xác nhận Thùng rác của Windows…"; Changed(nameof(Status)); var result = await RecycleBinAccess.EmptyAsync(bin, owner, stop.Token); reports.Add(result.State + " · " + result.Evidence); if (result.State is not ("Completed" or "Partial")) { stop.Cancel(); return; } }
            foreach (var task in preview.SystemTasks)
            {
                if (stop.IsCancellationRequested) { return; }
                RepairActive = true; Status = "Đang chạy tác vụ hệ thống · dừng sau bước hiện tại"; Changed(nameof(Status));
                var progress = new Progress<string>(text => { CleanupDetails = text; Changed(nameof(CleanupDetails)); });
                var result = await WindowsRepair.RunAsync(task, progress); reports.Add(result.State + " · " + result.Summary + "\n" + result.NextStep + "\n" + result.Output);
                RepairActive = false; if (result.State is "Cancelled" or "Failed" or "Unverified" || result.Restart) { stop.Cancel(); return; }
            }
        }
        try { var work = Execute(); _active = work; await work; Status = stop.IsCancellationRequested ? "Đã dừng. Xem phần đã thực hiện và còn chờ; không tự chạy lại." : "Lượt dọn kết thúc. Xem kết quả từng nhóm, mục giữ lại và phần chưa xác minh."; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException or OperationCanceledException or System.Security.Cryptography.CryptographicException)
        { Status = "Chưa hoàn tất/xác minh lượt dọn. Không tự thử lại; xem lịch sử trước khi tiếp tục."; reports.Add(Status + "\n" + e.GetType().Name + ": " + e.Message); }
        finally { CleanupDetails = string.Join("\n\n", reports); HasCleanupResult = true; RepairActive = false; CleanupQueueActive = false; _active = null; _scan = null; SetBusy(false); Changed(nameof(HasCleanupResult)); Notify(); CleanupNotify(); }
        await LoadHistoryAsync();
    }
}
