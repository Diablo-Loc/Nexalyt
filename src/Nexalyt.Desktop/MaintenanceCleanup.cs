using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;

namespace Nexalyt.Desktop;

internal enum CleanupKind { UserTemp, SystemTemp, Recycle, Shader, Components, Delivery, CrashDumps, BrowserCache }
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
    internal IReadOnlyList<MaintenanceFile> TempFolders { get; set; } = [];
    internal int ReviewCount => Candidates.Length + TempFolders.Count;
    internal List<MaintenanceScanCursor> ScanCursors { get; } = [];
    internal List<string> SourceIssues { get; } = [];
    internal long CurrentPart { get; set; }
    internal long CompletedPart { get; set; }
    internal long ConfirmedDeletedBytes { get; set; }
    public bool HasMore => ScanCursors.Any(cursor => cursor.HasMore);
    internal bool Temp => Kind is CleanupKind.UserTemp or CleanupKind.SystemTemp;
    internal long ObservedBytes => ScanCursors.Sum(c => c.Coverage.ObservedBytes);
    internal long ObservedFiles => ScanCursors.Sum(c => c.Coverage.ObservedFiles);
    internal bool PartialInventory => HasMore || SourceIssues.Count > 0 || ScanCursors.Any(c =>
        c.Coverage is { Interrupted: true } or { Inaccessible: > 0 } or { Offline: > 0 } or { Linked: > 0 }
            or { PathLimited: > 0 } or { DepthLimited: > 0 } or { Unsupported: > 0 });
    internal string InventorySize => (PartialInventory ? "≥ " : "") + MaintenanceInspection.Size(ObservedBytes);
    internal string PageSize => Bytes is { } bytes ? MaintenanceInspection.Size(bytes) : "Chưa rõ dung lượng";
    internal DateTimeOffset At { get; set; }
    internal bool Ready { get; set; }
    internal bool NeedsAnalysis => Kind is CleanupKind.Components or CleanupKind.Delivery && !Ready && State is not ("Giữ lại" or "Không cần dọn");
    public bool CanChoose => editable() && (Ready || NeedsAnalysis);
    public string Size => CurrentPart > 0 && CompletedPart == CurrentPart ? "Đã xóa " + MaintenanceInspection.Size(ConfirmedDeletedBytes) : Temp && CurrentPart > 0 && ObservedFiles > 0 ? InventorySize : PageSize;
    private bool _selected;
    public bool Selected { get => _selected; set { if (!CanChoose || value == _selected) { return; } _selected = value; Notify(); SelectionChanged?.Invoke(); } }
    internal event Action? SelectionChanged;
    public event PropertyChangedEventHandler? PropertyChanged;
    internal void Reset() { foreach (var cursor in ScanCursors) { cursor.Dispose(); } ScanCursors.Clear(); SourceIssues.Clear(); CurrentPart = CompletedPart = ConfirmedDeletedBytes = 0; _selected = false; Ready = false; Candidates = []; TempFolders = []; Bytes = null; State = "Chưa quét"; Details = ""; At = default; Refresh(); }
    internal void Refresh() { if (!Ready && !NeedsAnalysis) { _selected = false; } foreach (var key in new[] { nameof(CanChoose), nameof(Size), nameof(State), nameof(Details), nameof(Selected), nameof(HasMore) }) { Notify(key); } }
    private void Notify([CallerMemberName] string? key = null) => PropertyChanged?.Invoke(this, new(key));
}
internal sealed record CleanupPreview(long Generation, DateTimeOffset At, IReadOnlyList<CleanerPlan> Files, RecycleSnapshot? Recycle, IReadOnlyList<WindowsRepairTask> SystemTasks, string Text)
{
    // Empty batches contain retained preview facts, not authority to delete.
    // The overall confirmation and every nonempty batch still expire normally.
    internal bool HasCurrentAuthority(DateTimeOffset now) => At <= now && now - At <= TimeSpan.FromMinutes(5) &&
        Files.Where(plan => plan.Targets.Count > 0).All(plan => Volatile.Read(ref plan.Used) == 0 && plan.At <= now && now - plan.At <= TimeSpan.FromMinutes(5));
    internal IReadOnlyDictionary<Guid, CleanupKind> FileGroups { get; init; } = new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, CleanupKind>(new Dictionary<Guid, CleanupKind>());
    internal IReadOnlyList<CleanupWithheld> Withheld { get; init; } = [];
    internal IReadOnlyDictionary<string, string> Locations { get; init; } = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(new Dictionary<string, string>());
}
internal sealed record CleanupWithheld(CleanupKind Kind, IReadOnlyList<string> Names, int EarlierSkipped);
internal sealed record CleanupReportStep(CleanupKind Kind, string Name, int? Files = null, int PreviewSkipped = 0, bool IncludesFolders = false);
internal sealed record CleanupPartEffects(long Deleted, long DeletedBytes, long Retained, long Failed, long ApprovedNotRun);
internal enum CleanupQueueAdmission { Ready, Expired, AlreadyUsed, InvalidPlan }
// Aggregates only reported effects. Unstarted work, interrupted work and system
// tasks without verified byte counts remain separate from confirmed file totals.
internal sealed class CleanupRunReport(IEnumerable<CleanupReportStep> steps)
{
    private sealed record Entry(int Step, CleanerResult? File, string State, string Details, bool Uncertain = false);
    private readonly CleanupReportStep[] _steps = steps.ToArray();
    private readonly List<Entry> _entries = [];
    private int? _active;
    private CleanupQueueAdmission? _admissionStop;
    internal void Start(int step) => _active = step;
    internal void FileFinished(int step, CleanerResult result) { _entries.Add(new(step, result, result.State, result.State + " · " + result.Summary + "\n" + result.Details)); _active = null; }
    internal RecycleSnapshot? RecycleAfter { get; private set; }
    internal void RecycleFinished(int step, RecycleOutcome result)
    {
        ExternalFinished(step, result.State, result.State + " · " + result.Evidence);
        RecycleAfter = result.After;
    }
    internal void ExternalFinished(int step, string state, string details) { _entries.Add(new(step, null, state, details)); _active = null; }
    internal void NoEligibleFiles(int step, string details)
    {
        var result = new CleanerResult(0, _steps[step].PreviewSkipped, 0, 0, 0, null, true, "Skipped", "");
        _entries.Add(new(step, result, "Skipped", details)); _active = null;
    }
    internal void Interrupted(string details)
    {
        if (_active is { } index) { _entries.Add(new(index, null, "Unverified", details, true)); _active = null; }
    }
    // Admission failed before any effects or journal were started. Keep this
    // batch pending rather than attributing unknown effects to untouched files.
    internal void AdmissionStopped(int step, CleanupQueueAdmission reason)
    {
        if (reason is not (CleanupQueueAdmission.Expired or CleanupQueueAdmission.AlreadyUsed or CleanupQueueAdmission.InvalidPlan) || step < 0 || step >= _steps.Length || !_steps[step].Files.HasValue || _entries.Any(entry => entry.Step == step) || _active is { } active && active != step)
        { throw new InvalidOperationException("CleanupAdmissionStateRejected"); }
        _active = null; _admissionStop = reason;
    }
    internal bool NeedsFreshScan => _admissionStop.HasValue;
    private string AdmissionDetails(bool display) => Text(display, _admissionStop switch
    {
        CleanupQueueAdmission.Expired => "Bản xem trước của lô tiếp theo đã hết hạn; lô này chưa chạy. Quét lại toàn bộ để xem trước và xác nhận phần đã duyệt còn lại.",
        CleanupQueueAdmission.AlreadyUsed => "Bản xem trước của lô tiếp theo đã được dùng; không chạy lại. Quét lại toàn bộ để xem trước và xác nhận phần còn lại.",
        CleanupQueueAdmission.InvalidPlan => "Bản xem trước của lô tiếp theo không hợp lệ; lô này chưa chạy. Quét lại toàn bộ để kiểm tra phần còn lại.",
        _ => ""
    });
    private IEnumerable<int> Pending => Enumerable.Range(0, _steps.Length).Except(_entries.Select(entry => entry.Step));
    private int PendingGroups => Pending.Select(i => _steps[i].Kind).Distinct().Count();
    internal bool HasPending => PendingGroups > 0;
    internal CleanupPartEffects Effects(CleanupKind kind)
    {
        var indexes = Enumerable.Range(0, _steps.Length).Where(i => _steps[i].Kind == kind && _steps[i].Files.HasValue).ToHashSet();
        var done = _entries.Where(entry => indexes.Contains(entry.Step)).ToArray();
        return new(done.Sum(entry => (long)(entry.File?.Deleted ?? 0)), done.Sum(entry => entry.File?.LogicalBytes ?? 0),
            done.Sum(entry => (long)(entry.File?.Skipped ?? (entry.Uncertain ? _steps[entry.Step].PreviewSkipped : 0))),
            done.Sum(entry => (long)(entry.File?.Failed ?? (entry.Uncertain ? _steps[entry.Step].Files ?? 0 : 0))),
            indexes.Except(_entries.Select(entry => entry.Step)).Sum(i => (long)(_steps[i].Files ?? 0) + _steps[i].PreviewSkipped));
    }
    private int UnknownFiles => _entries.Where(e => e.Uncertain).Sum(e => _steps[e.Step].Files ?? 0);
    private int Deleted => _entries.Sum(e => e.File?.Deleted ?? 0);
    private long Bytes => _entries.Sum(e => e.File?.LogicalBytes ?? 0);
    private int Kept => _entries.Sum(e => e.File?.Skipped ?? (e.Uncertain ? _steps[e.Step].PreviewSkipped : 0));
    private int Failed => _entries.Sum(e => e.File?.Failed ?? 0) + UnknownFiles;
    private bool HasUnverifiedJournal => _entries.Any(e => e.File is { JournalVerified: false } || e.Uncertain);
    internal string Brief => BuildBrief(false);
    internal string DisplayBrief => BuildBrief(true);
    private string BuildBrief(bool display)
    {
        if (!_steps.Any(step => step.Files.HasValue))
        {
            var external = _entries.Where(entry => !_steps[entry.Step].Files.HasValue).ToArray();
            var review = external.Any(entry => entry.Uncertain || entry.State is "Failed" or "Unverified" or "RecoveryRequired");
            return Format(display, review ? "{0} nhóm Windows · Chưa xác minh dung lượng · Xem kết quả" : "{0} nhóm Windows · Chưa xác minh dung lượng", external.Length);
        }
        var windows = _steps.Count(step => !step.Files.HasValue);
        var completed = windows > 0 && _entries.Count(e => !_steps[e.Step].Files.HasValue && e.State == "Completed" && !e.Uncertain) == windows;
        var brief = Format(display, completed ? "Đã xóa {0} · Giữ {1} · Lỗi/chưa xác minh {2} · Windows báo hoàn tất" : windows > 0
            ? "Đã xóa {0} · Giữ {1} · Lỗi/chưa xác minh {2} · Có tác vụ Windows chưa xác minh"
            : "Đã xóa {0} · Giữ {1} · Lỗi/chưa xác minh {2}", Count(Deleted), Count(Kept), Count(Failed));
        return _entries.Any(entry => entry.State is "Blocked" or "Cancelled") || HasPending
            ? Format(display, "{0} · Chưa hoàn tất · Xem kết quả", brief) : brief;
    }
    private static string Text(bool display, string value) => display ? UiText.Translate(value) : value;
    private static string Format(bool display, string template, params object[] values) =>
        string.Format(System.Globalization.CultureInfo.CurrentCulture, Text(display, template), values);
    private static string Count(int value) => value.ToString("N0", System.Globalization.CultureInfo.CurrentCulture);
    internal string Summary => BuildSummary(false);
    internal string DisplaySummary => BuildSummary(true);
    private string BuildSummary(bool display)
    {
        var files = _steps.Any(s => s.Files.HasValue)
            ? Format(display, _steps.Any(s => s.IncludesFolders) ? "Đã xác nhận xóa {0} mục · {1}; giữ lại {2}; lỗi/chưa xác minh {3}." : "Đã xác nhận xóa {0} tệp · {1}; giữ lại {2}; lỗi/chưa xác minh {3}.", Count(Deleted), MaintenanceInspection.Size(Bytes), Count(Kept), Count(Failed))
            : Text(display, "Không có tác vụ xóa tệp trực tiếp trong lượt này.");
        var external = _entries.Where(e => !_steps[e.Step].Files.HasValue).ToArray();
        var extra = external.Length == 0 ? "" : "\n" + Format(display, "{0} nhóm qua Windows trong báo cáo; chưa xác minh dung lượng thu hồi.", external.Length);
        var externalFailures = external.Count(e => e.Uncertain || e.State is "Failed" or "Unverified" or "RecoveryRequired");
        if (externalFailures > 0) { extra += " " + Format(display, "{0} nhóm có lỗi/chưa xác minh.", externalFailures); }
        var notes = new List<string>();
        if (HasUnverifiedJournal) { notes.Add(Text(display, "Có tác động/nhật ký chưa xác minh; xem chi tiết trước khi tiếp tục.")); }
        if (_entries.Any(e => e.State == "Cancelled")) { notes.Add(Text(display, "Đã hủy; các mục chưa xử lý được giữ lại.")); }
        if (PendingGroups > 0) { notes.Add(Format(display, "Còn {0} nhóm chưa thực hiện hết.", PendingGroups)); }
        if (NeedsFreshScan) { notes.Add(AdmissionDetails(display)); }
        if (notes.Count > 0) { extra += "\n" + string.Join(' ', notes); }
        return files + extra;
    }
    private string GroupSummary(CleanupKind kind, bool display)
    {
        var indexes = Enumerable.Range(0, _steps.Length).Where(i => _steps[i].Kind == kind).ToArray();
        var entries = _entries.Where(e => _steps[e.Step].Kind == kind).ToArray(); var pending = indexes.Length - entries.Length;
        var name = Text(display, _steps[indexes[0]].Name);
        if (_steps[indexes[0]].Files.HasValue)
        {
            var deleted = entries.Sum(e => e.File?.Deleted ?? 0); var bytes = entries.Sum(e => e.File?.LogicalBytes ?? 0);
            var kept = entries.Sum(e => e.File?.Skipped ?? (e.Uncertain ? _steps[e.Step].PreviewSkipped : 0));
            var failed = entries.Sum(e => e.File?.Failed ?? (e.Uncertain ? _steps[e.Step].Files ?? 0 : 0));
            var unverified = entries.Any(e => e.Uncertain || e.File is { JournalVerified: false });
            var folders = indexes.Any(i => _steps[i].IncludesFolders);
            return Format(display, folders ? "{0}: đã xác nhận xóa {1} mục · {2}; giữ lại {3}; lỗi/chưa xác minh {4}." : "{0}: đã xác nhận xóa {1} tệp · {2}; giữ lại {3}; lỗi/chưa xác minh {4}.", name, Count(deleted), MaintenanceInspection.Size(bytes), Count(kept), Count(failed)) + " " +
                (entries.Any(e => e.State == "Cancelled") ? Text(display, "Đã hủy.") + " " : "") +
                Text(display, unverified ? "Nhật ký/tác động chưa xác minh." : entries.Any(e => e.State != "Skipped") ? "Nhật ký các lô đã thực hiện được xác nhận." : "Chưa có tác động được yêu cầu.") + " " +
                (pending > 0 ? Format(display, folders ? "Còn {0} lô chưa thực hiện ({1} mục trong xem trước)." : "Còn {0} lô chưa thực hiện ({1} tệp trong xem trước).", pending, Count(indexes.Where(i => !_entries.Any(e => e.Step == i)).Sum(i => _steps[i].Files ?? 0))) : "");
        }
        var state = entries.LastOrDefault()?.State;
        var label = ExternalLabel(state);
        return Format(display, "{0}: {1}.", name, Text(display, label)) + " " + Text(display, entries.Length > 0 ? "Chưa xác minh dung lượng thu hồi." : "Không coi dung lượng chưa biết là 0 byte.");
    }
    private static string ExternalLabel(string? state) => state switch { "Completed" => "Windows báo hoàn tất", "Partial" => "Kết quả một phần", "Cancelled" => "Đã hủy", "Blocked" or "NotNeeded" or "Skipped" => "Giữ nguyên", "Failed" => "Có lỗi", "Unverified" or "RecoveryRequired" => "Chưa xác minh", null => "Chưa thực hiện", _ => "Chưa xác minh" };
    internal void ApplyExternalResults(IReadOnlyList<CleanupGroup> groups, string drive)
    {
        // A post-read is display evidence only. Never reuse it as a new preview.
        foreach (var step in _steps.Where(s => !s.Files.HasValue))
        {
            var row = groups.Single(g => g.Kind == step.Kind);
            var entry = _entries.LastOrDefault(e => _steps[e.Step].Kind == step.Kind);
            row.Reset();
            row.State = ExternalLabel(entry?.State);
            row.Details = entry?.Details ?? row.State;
            if (row.IsRecycle && RecycleAfter is { } after && string.Equals(after.Drive, drive, StringComparison.OrdinalIgnoreCase))
            {
                row.Bytes = after.Bytes;
                row.At = after.At;
                if (after.Items == 0 && entry?.State == "Completed") { row.State = "Không có mục"; }
            }
            row.Refresh();
        }
    }
    internal string Details => BuildDetails(false);
    internal string DisplayDetails => BuildDetails(true);
    private string BuildDetails(bool display) => (NeedsFreshScan ? AdmissionDetails(display) + "\n\n" : "") + string.Join("\n", _steps.Select(s => s.Kind).Distinct().Select(kind => GroupSummary(kind, display))) + "\n\n" +
        (display && _entries.Count > 0 ? Text(true, "Nhật ký gốc (giữ nguyên)") + "\n\n" : "") +
        string.Join("\n\n", _entries.Select(entry => Format(display, "{0} · bước {1}/{2}", Text(display, _steps[entry.Step].Name), entry.Step + 1, _steps.Length) + "\n" + entry.Details)) +
        (PendingGroups == 0 ? "" : "\n\n" + Text(display, "Chưa thực hiện:") + "\n" + string.Join("\n", Pending.GroupBy(i => _steps[i].Kind).Select(group =>
            Format(display, "• {0} · {1} bước còn chờ", Text(display, _steps[group.First()].Name), group.Count()) +
            (_steps[group.First()].Files.HasValue ? Format(display, group.Any(i => _steps[i].IncludesFolders) ? " · {0} mục trong xem trước" : " · {0} tệp trong xem trước", Count(group.Sum(i => _steps[i].Files ?? 0))) : Text(display, " · dung lượng chưa rõ")))));
}

internal sealed partial class MaintenanceViewModel
{
    private CleanupGroup[]? _cleanupGroups;
    private long _cleanupGeneration;
    private bool _cleanupConsumed;
    private string _cleanupFeedback = "Quét để bắt đầu.";
    private bool _cleanupAttention;
    private bool _cleanupLatestResult;
    private string _cleanupResultBrief = "";
    private Func<string>? _cleanupResultDisplay;
    private Func<string>? _cleanupBriefDisplay;
    private readonly CleanupCoverage _cleanupCoverage = new();
    internal MaintenanceViewModel() { UiText.Instance.PropertyChanged += CleanupLanguageChanged; }
    private void CleanupLanguageChanged(object? sender, PropertyChangedEventArgs args)
    { if (args.PropertyName == nameof(UiText.Language)) { Changed(nameof(CleanupFooter)); AutoLanguageChanged(); } }
    public string CleanupFeedback => _cleanupFeedback;
    internal CleanupCoverageTotals CleanupTotals => _cleanupCoverage.Totals;
    public string CleanupFooter => !_journalAvailable ? "Nhật ký chưa xác minh. Xem Trạng thái." : _cleanupLatestResult ? _cleanupBriefDisplay?.Invoke() ?? _cleanupResultBrief : _cleanupAttention ? _cleanupFeedback : CleanupSelectionSummary;
    public string CleanupCaption { get; private set; } = "Quét để bắt đầu.";
    public bool CanContinueCleanup => CanScan && CleanupGroups.Any(group => group.HasMore);
    internal bool NeedsContinueReview => !_cleanupConsumed && CleanupGroups.Any(group => group.HasMore && group.ReviewCount > 0);
    internal void CleanupReviewExpired() => CleanupFeedbackChanged("Bản xem trước hết hạn. Quét lại để tiếp tục.", "Cần quét lại", true);
    internal void CleanupNoTargets() => CleanupFeedbackChanged("Không có tệp đủ điều kiện. Chưa xóa tệp.", "Tệp được giữ lại", true);
    internal string CleanupResultDisplay() => _cleanupResultDisplay?.Invoke() ?? CleanupText.T(CleanupResultSummary) + "\n\n" + CleanupDetails;
    private static long NotRequested(CleanupCoverageTotals totals) => totals.Candidates - totals.Deleted - totals.Retained - totals.Failed - totals.ApprovedNotRun;
    public string CleanupCoverageBrief => CleanupTotals.HasMoreGroups > 0 ? "Còn phần tiếp theo" : CleanupTotals.HasScanGaps ? "Có nguồn chưa đọc đủ" : NotRequested(CleanupTotals) > 0 ? "Còn ứng viên chưa yêu cầu xử lý" : CleanupTotals.Failed > 0 || CleanupTotals.ApprovedNotRun > 0 ? "Còn mục chưa hoàn tất/xác minh" : CleanupTotals.Retained > 0 ? "Đã xử lý phần đã chọn · có tệp giữ lại" : CleanupTotals.CursorObservedFiles > 0 ? "Đã xử lý ứng viên trong phạm vi quét" : "Chưa có ứng viên được xác minh";
    internal string CleanupCoverageDetails(bool display)
    {
        string Text(string value) => display ? CleanupText.T(value) : value;
        string Format(string template, params object[] values) => string.Format(System.Globalization.CultureInfo.CurrentCulture, Text(template), values);
        var totals = CleanupTotals;
        var lines = new List<string>
        {
            Text("Phạm vi quét hiện tại"), Text(CleanupCoverageBrief),
            Format("Đã quan sát {0} mục · {1}. Ứng viên theo chính sách: {2}.", totals.CursorObservedFiles, MaintenanceInspection.Size(totals.CursorObservedBytes), totals.Candidates),
            Format("Đã xóa xác nhận {0} mục · {1}; giữ lại {2}; lỗi/chưa xác minh {3}.", totals.Deleted, MaintenanceInspection.Size(totals.DeletedBytes), totals.Retained, totals.Failed),
            Format("Ứng viên chưa yêu cầu xử lý: {0}. Ứng viên còn cần xem lại: {1}.", NotRequested(totals), totals.ApprovedNotRun),
            Format("Mục hoặc nhánh không đọc đủ: {0}. Số này không phải số tệp rác còn lại.", totals.ScanSkippedEntries),
            Text("Quét thủ công tới 64 cấp và giới hạn đường dẫn an toàn; mỗi phần vẫn có giới hạn thời gian và số mục. Chỉ dọn thư mục con Temp khi rỗng. Không theo liên kết, không đổi quyền."),
            Text("Phạm vi không bao gồm mọi dữ liệu ứng dụng hoặc đường dẫn tùy chỉnh. Mục chưa nhận diện không được coi là rác.")
        };
        foreach (var row in CleanupGroups.Where(row => row.ScanCursors.Count > 0 || row.SourceIssues.Count > 0))
        {
            var coverage = row.ScanCursors.Select(cursor => cursor.Coverage).ToArray();
            lines.Add(Format("{0}: ngoài chính sách {1}; thiếu truy cập {2}; liên kết/ngoại tuyến {3}; vượt độ sâu/đường dẫn {4}.", Text(row.Name),
                coverage.Sum(part => part.IgnoredFiles), coverage.Sum(part => part.Inaccessible), coverage.Sum(part => part.Linked + part.Offline), coverage.Sum(part => part.DepthLimited + part.PathLimited)));
            if (row.SourceIssues.Count > 0) { lines.AddRange(row.SourceIssues.Select(Text)); }
            if (row.ScanCursors.Any(cursor => cursor.Coverage.Interrupted)) { lines.Add(Text("Đã dừng giữa nguồn; quét lại để đọc phần còn lại.")); }
        }
        return string.Join("\n\n", lines);
    }
    private void DisposeCleanupCursors() { if (_cleanupGroups is not null) { foreach (var group in _cleanupGroups) { foreach (var cursor in group.ScanCursors) { cursor.Dispose(); } } } }
    private void CleanupFeedbackChanged(string text, string caption, bool attention = false, bool result = false)
    {
        Status = _cleanupFeedback = text; CleanupCaption = caption; _cleanupAttention = attention; _cleanupLatestResult = result;
        Changed(nameof(Status)); CleanupNotify();
    }
    internal bool CleanupQueueActive { get; private set; }
    public string CleanupResultSummary { get; private set; } = "Chưa có lượt dọn.";
    public IReadOnlyList<CleanupGroup> CleanupGroups => _cleanupGroups ??= CreateCleanupGroups();
    private CleanupGroup[] CreateCleanupGroups()
    {
        CleanupGroup Row(CleanupKind kind, string name, string description, string warning)
        {
            var row = new CleanupGroup(kind, name, description, warning, () => CanScan && !_cleanupConsumed);
            row.SelectionChanged += () => { _cleanupGeneration++; _cleanupAttention = _cleanupLatestResult = false; _cleanupFeedback = "Chưa có tác động trước khi bạn xem trước và xác nhận."; CleanupNotify(); };
            return row;
        }
        return [
            Row(CleanupKind.UserTemp, "Temp tài khoản", "Mọi loại tệp tạm đã quét, kể cả tệp mới.", "Đóng ứng dụng trước. Tệp không bị khóa vẫn có thể còn cần."),
            Row(CleanupKind.SystemTemp, "Temp Windows", "Tệp tạm Windows mà tài khoản hiện tại có quyền xử lý.", "Mục thiếu quyền hoặc đang dùng sẽ được giữ lại."),
            Row(CleanupKind.Recycle, "Thùng rác", "Thùng rác của tài khoản trên đúng ổ đã chọn.", "Xóa vĩnh viễn. Windows có xác nhận riêng; không có Undo."),
            Row(CleanupKind.Shader, "Cache NVIDIA", "Cache DXCache / GLCache đã nhận diện, không gồm dữ liệu game.", "Đóng game. Cache tạo lại có thể gây khựng tạm thời."),
            Row(CleanupKind.Components, "Windows Update · thành phần cũ", "Dọn thành phần cập nhật cũ mà Windows đề nghị loại bỏ.", "Cần quyền quản trị và có thể mất vài phút. Không thể hoàn tác."),
            Row(CleanupKind.Delivery, "Cache phân phối cập nhật", "Dọn cache tải và chia sẻ cập nhật không ghim.", "Cần quyền quản trị. Giữ nguyên khi nguồn đang dùng hoặc chưa xác minh."),
            Row(CleanupKind.BrowserCache, "Cache Chrome và Edge", "Chỉ cache HTTP và mã JavaScript/WebAssembly trong hồ sơ chuẩn đã nhận diện, từ 7 ngày.", "Đóng trình duyệt trước. Có thể phải tải lại nội dung web; không dọn mật khẩu, cookie, lịch sử hoặc dữ liệu web ngoại tuyến."),
            Row(CleanupKind.CrashDumps, "Bản kết xuất lỗi cũ", "Tệp .dmp/.dxdmp trực tiếp trong CrashDumps của tài khoản, từ 30 ngày.", "Xóa sẽ mất dữ liệu chẩn đoán. Giữ lại nếu đang điều tra lỗi hoặc gửi hỗ trợ; không chọn mặc định.")
        ];
    }
    private CleanupGroup? _cleanupSelected;
    public CleanupGroup CleanupSelected { get => _cleanupSelected ?? CleanupGroups[0]; set { if (value is null || ReferenceEquals(value, _cleanupSelected)) { return; } _cleanupSelected = value; Changed(); } }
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
        foreach (var key in new[] { nameof(CanCleanupAction), nameof(CleanupAction), nameof(CleanupSelectionSummary), nameof(CleanupNotice), nameof(CleanupWorking), nameof(CleanupSelected), nameof(CanContinueCleanup), nameof(CleanupFeedback), nameof(CleanupFooter), nameof(CleanupCaption), nameof(CleanupCoverageBrief) }) { Changed(key); }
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
    internal Func<bool>? LiveActive { get; set; }
    private async Task YieldToLiveAsync(long started, CancellationToken token)
    {
        if (LiveActive?.Invoke() != true) { return; }
        var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        // Bound I/O-induced waits on large reviews. Keep the larger backoff on low-core machines.
        var pause = (int)Math.Clamp(elapsed * (90d / Environment.ProcessorCount - 1), 0, Math.Clamp(960 / Environment.ProcessorCount, 25, 150));
        if (pause > 0) { await Task.Delay(pause, token); }
    }
    internal async Task ScanCleanupAsync(bool continueRemaining = false)
    {
        if (!CanScan || continueRemaining && !CanContinueCleanup) { return; }
        _cleanupConsumed = false; _cleanupGeneration++;
        if (!continueRemaining) { Recycle = null; Changed(nameof(RecycleStatus)); _cleanupCoverage.Reset(); foreach (var row in CleanupGroups) { row.Reset(); } }
        else { foreach (var row in CleanupGroups.Where(group => !group.HasMore && group.CurrentPart > 0 && group.CompletedPart == group.CurrentPart)) { row.Ready = false; row.Candidates = []; row.TempFolders = []; row.Bytes = null; row.State = "Phần này đã xử lý"; row.Refresh(); } }
        var scope = CleanupGroups.Where(row => !continueRemaining || row.HasMore).ToArray();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _scan = stop;
        SetBusy(true); CleanupFeedbackChanged("Đang quét chỉ đọc…", continueRemaining ? "Đang quét phần tiếp theo" : "Đang quét");
        try
        {
            foreach (var row in scope)
            {
                row.Ready = false; row.Candidates = []; row.TempFolders = []; row.Bytes = null; row.Refresh();
                stop.Token.ThrowIfCancellationRequested(); Status = "Đang đọc " + row.Name; Changed(nameof(Status));
                if (row.Kind is CleanupKind.Components or CleanupKind.Delivery) { row.State = "Cần phân tích trước"; row.At = DateTimeOffset.UtcNow; continue; }
                if (row.Kind == CleanupKind.Recycle)
                {
                    try { var work = Task.Run(() => RecycleBinAccess.Query(RecycleDrive), stop.Token); _active = work; Recycle = await work; row.Bytes = Recycle.Bytes; row.Ready = Recycle.Items > 0; row.State = row.Ready ? "Có thể xem trước" : "Không có mục"; row.Details = RecycleStatus; }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { row.State = "Giữ lại"; row.Details = "Không đọc được Thùng rác; chưa xác định số mục hoặc dung lượng."; }
                }
                else
                {
                    var pacing = LiveActive?.Invoke() == true;
                    var work = Task.Run(() => { if (row.ScanCursors.Count == 0) { InitializeCleanupCursors(row); } return ReadCleanupPart(row, pacing, stop.Token); }, stop.Token); _active = work; var result = await work;
                    ApplyCleanupPart(row, result);
                    row.Ready = row.ReviewCount > 0;
                    row.State = row.Ready ? row.HasMore || result.Footprint.Partial ? "Có thể xem trước · một phần" : "Có thể xem trước" : row.HasMore ? "Còn phần tiếp theo" : result.Footprint.Partial ? "Giữ lại" : "Không có ứng viên";
                    row.Details = $"{result.Footprint.Files:N0} tệp quan sát trong phần này; {row.Candidates.Length:N0} ứng viên. " + result.Footprint.State + "\n" + string.Join("\n", row.SourceIssues) + "\n" +
                        (row.HasMore ? "Còn phần tiếp theo. Quét tiếp thay thế ứng viên phần hiện tại; không tự dọn hay chọn thêm tệp." : HasCoverageGaps(row) ? "Nguồn chưa đọc đủ; xem Trạng thái và quét lại khi có thể. Không suy ra phần còn lại là rác." : "Đã hết phần có thể duyệt trong phạm vi hỗ trợ; không có nghĩa toàn bộ máy đã sạch.");
                }
                if (row.Temp)
                {
                    var summary = $"{row.ObservedFiles:N0} tệp đã đọc · {row.InventorySize}" +
                        (row.PartialInventory ? " · một phần" : "");
                    row.State = $"{row.Candidates.Length:N0} tệp · {row.TempFolders.Count:N0} thư mục · {row.PageSize}" +
                        (row.HasMore ? " · Quét tiếp" : row.PartialInventory ? " · chưa đọc hết" : "");
                    row.Details = summary + "\n" + row.State + "\nXem trước toàn bộ ứng viên đã đọc. Tệp bận hoặc đổi sau khi quét được giữ lại.\n" + row.Details;
                }
                row.At = DateTimeOffset.UtcNow; row.Refresh();
            }
            stop.Token.ThrowIfCancellationRequested();
            CleanupFeedbackChanged(CleanupGroups.Any(group => group.HasMore) ? "Dung lượng đã đọc theo nhóm. Chỉ xem trước phần hiện tại. Bấm Quét tiếp để đổi phần." : "Đã quét trong phạm vi hỗ trợ. Chọn nhóm để xem trước.", "Đã quét");
        }
        catch (OperationCanceledException) { CleanupFeedbackChanged("Đã dừng quét. Chưa xóa tệp.", "Đã dừng", true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { CleanupFeedbackChanged("Quét chưa hoàn tất. Xem Trạng thái.", "Quét chưa hoàn tất", true); }
        finally { _active = null; _scan = null; SetBusy(false); Notify(); CleanupNotify(); Changed(nameof(RecycleStatus)); }
    }
    private static bool HasCoverageGaps(CleanupGroup row) => row.SourceIssues.Count > 0 || row.ScanCursors.Any(cursor =>
        cursor.Coverage.Inaccessible > 0 || cursor.Coverage.Linked > 0 || cursor.Coverage.Offline > 0 || cursor.Coverage.DepthLimited > 0 || cursor.Coverage.PathLimited > 0 || cursor.Coverage.Unsupported > 0 || cursor.Coverage.Interrupted);
    internal void ApplyCleanupPart(CleanupGroup row, MaintenanceScanPart result)
    {
        var files = result.Files.ToArray(); var ordinal = checked(row.CurrentPart + 1);
        _cleanupCoverage.StartPart(row.Kind, ordinal, result.Footprint.Files + result.TempFolders.Count, result.Footprint.Bytes, files.Length + result.TempFolders.Count, result.Footprint.Skipped, row.HasMore, HasCoverageGaps(row));
        row.Candidates = files; row.TempFolders = result.TempFolders; row.Bytes = result.Footprint.Files == 0 && result.Footprint.Partial ? null : files.Sum(file => file.Bytes);
        row.CurrentPart = ordinal;
    }
    private static void InitializeCleanupCursors(CleanupGroup row)
    {
        var sources = new List<string>();
        switch (row.Kind)
        {
            case CleanupKind.UserTemp:
                sources.Add(SafeCleaner.ManualTempGroup);
                try
                {
                    var configured = CleanupSources.ManualTempPath();
                    if (CleanupSources.SeparateTempSource(configured, SafeCleaner.Root(SafeCleaner.ManualTempGroup), SafeCleaner.Root(SafeCleaner.WindowsTempGroup))) { sources.Add(CleanupSources.ConfiguredTemp); }
                }
                catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException) { row.SourceIssues.Add("TEMP được cấu hình chưa xác minh; giữ nguyên."); }
                break;
            case CleanupKind.SystemTemp: sources.Add(SafeCleaner.WindowsTempGroup); break;
            case CleanupKind.Shader: sources.AddRange(["NVIDIA DXCache", "NVIDIA GLCache"]); break;
            case CleanupKind.CrashDumps: sources.Add(CleanupSources.CrashDumps); break;
            case CleanupKind.BrowserCache:
                var inventory = BrowserCleanupSources.Discover(); sources.AddRange(inventory.Groups);
                if (inventory.Partial) { row.SourceIssues.Add("Chưa kiểm kê đủ hồ sơ trình duyệt; phần chưa nhận diện được giữ lại."); }
                break;
            default: throw new IOException("CleanupScanSourceRejected");
        }
        foreach (var source in sources)
        {
            try { row.ScanCursors.Add(new(source, SafeCleaner.Root(source), row.Kind != CleanupKind.Shader)); }
            catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException) { row.SourceIssues.Add("Nguồn chưa xác minh: " + source + ". Không tự đổi quyền hoặc đường dẫn."); }
        }
    }
    private static MaintenanceScanPart ReadCleanupPart(CleanupGroup row, bool pacing, CancellationToken token)
    {
        if (!row.Temp) { return ReadPage(row, pacing, token); }
        // The cursor still bounds each read. Review all observed Temp candidates together.
        // Stop with an explicit partial result if the retained metadata or time budget runs out.
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        var files = new List<MaintenanceFile>(); var folders = new List<MaintenanceFile>();
        var observed = 0; var older = 0; var skipped = 0; long bytes = 0, olderBytes = 0, chars = 0;
        do
        {
            var previous = folders.Count;
            var page = ReadPage(row, pacing, token, folders);
            for (var i = previous; i < folders.Count; i++) { chars += folders[i].Name.Length; }
            var part = page.Footprint;
            files.AddRange(page.Files);
            chars += page.Files.Sum(f => f.Name.Length);
            observed += part.Files; older += part.OlderFiles; skipped += part.Skipped;
            bytes = checked(bytes + part.Bytes); olderBytes = checked(olderBytes + part.OlderBytes);
        }
        while (row.HasMore && !token.IsCancellationRequested && elapsed.Elapsed < TimeSpan.FromSeconds(pacing ? 120 : 60)
            && files.Count + folders.Count <= 94000 && chars < 6000000 && observed < 200000);
        return new(new(row.Name, observed, bytes, older, olderBytes, skipped, row.PartialInventory,
            row.HasMore ? "Còn phần chưa đọc." : "Đã duyệt hết các vị trí truy cập được."), files.AsReadOnly()) { TempFolders = folders.AsReadOnly() };
    }
    private static MaintenanceScanPart ReadPage(CleanupGroup row, bool pacing, CancellationToken token, List<MaintenanceFile>? folders = null)
    {
        var files = new List<MaintenanceFile>(); var footprints = new List<MaintenanceFootprint>(); var clock = System.Diagnostics.Stopwatch.StartNew();
        // Inventory and consent can span multiple unchanged 40-file journals.
        // The same entry, directory and time bounds still apply to each part.
        var maximum = SafeCleaner.MaximumManual;
        foreach (var cursor in row.ScanCursors.Where(cursor => cursor.HasMore))
        {
            var slice = System.Diagnostics.Stopwatch.StartNew();
            bool Expired()
            {
                // Yield between short bursts of metadata work so Live and the UI keep their budget.
                if (pacing && slice.ElapsedMilliseconds >= 8)
                {
                    token.WaitHandle.WaitOne(Math.Clamp(720 / Environment.ProcessorCount - 8, 1, 150));
                    slice.Restart();
                }
                return token.IsCancellationRequested || clock.Elapsed > TimeSpan.FromSeconds(12);
            }
            var part = cursor.ReadNext(token, Expired, maximumCandidates: maximum - files.Count, tempFolders: folders); files.AddRange(part.Files); footprints.Add(part.Footprint);
            if (files.Count >= maximum || token.IsCancellationRequested) { break; }
        }
        return new(new(row.Name, footprints.Sum(p => p.Files), footprints.Sum(p => p.Bytes), footprints.Sum(p => p.OlderFiles), footprints.Sum(p => p.OlderBytes), footprints.Sum(p => p.Skipped), HasCoverageGaps(row) || footprints.Any(p => p.Partial), string.Join("\n", footprints.Select(p => p.State))), files.AsReadOnly());
    }
    private static WindowsRepairTask AnalysisTask(CleanupKind kind) => kind == CleanupKind.Components ? WindowsRepairTask.AnalyzeComponents : WindowsRepairTask.AnalyzeDelivery;
    internal Task AnalyzeCleanupAsync() => AnalyzeCleanupCoreAsync(WindowsRepair.RunAsync, LoadHistoryAsync);
    internal async Task AnalyzeCleanupCoreAsync(Func<WindowsRepairTask, IProgress<string>, Task<RepairResult>> run, Func<Task> history)
    {
        if (!CanCleanupAction) { return; }
        var scope = CleanupGroups.Where(g => g.Selected && g.NeedsAnalysis).ToArray(); if (scope.Length == 0) { return; }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _scan = stop; CleanupQueueActive = true; SetBusy(true);
        CleanupFeedbackChanged("Đang phân tích các nhóm đã chọn…", "Đang phân tích");
        var incomplete = new List<string>();
        try
        {
            foreach (var row in scope)
            {
                if (stop.IsCancellationRequested) { Status = "Đã dừng trước nhóm tiếp theo."; break; }
                RepairActive = true; Status = "Đang phân tích " + row.Name; Changed(nameof(Status));
                var accepting = true;
                var progress = new MaintenanceOperationProgress(text => { row.Details = text; row.Refresh(); }, () => accepting);
                RepairResult result;
                try { var work = run(AnalysisTask(row.Kind), progress); _active = work; result = await work; }
                catch (Exception error) when (error is TimeoutException or InvalidDataException or IOException or
                    System.ComponentModel.Win32Exception or UnauthorizedAccessException or NotSupportedException)
                {
                    // Eligibility reads are independent. Never admit a failed group to execution.
                    var message = error is TimeoutException
                        ? WindowsRefreshViewModel.Text("Hết thời gian chờ. Kiểm tra trước khi thử lại.", "Timed out. Check before retrying.")
                        : WindowsRefreshViewModel.Text("Không đọc được kết quả phân tích.", "Analysis result unavailable.");
                    result = new RepairResult("Unverified", message, -1, false, "");
                }
                finally { accepting = false; }
                ApplyCleanupAnalysis(row, result);
                row.Details = result.Summary + "\n" + result.NextStep + "\n" + result.Output; row.At = DateTimeOffset.UtcNow; row.Refresh();
                if (result.State is "Failed" or "Unverified" or "Blocked") { incomplete.Add(row.Name); }
                if (result.State is "Cancelled" or "RecoveryRequired" || result.Restart || stop.IsCancellationRequested)
                { incomplete.Clear(); CleanupFeedbackChanged(result.Summary, "Đã dừng", true); break; }
                CleanupFeedbackChanged(result.Summary, "Đã phân tích", incomplete.Count > 0);
            }
            if (incomplete.Count > 0 && !stop.IsCancellationRequested)
            { CleanupFeedbackChanged("Chưa xác minh · " + string.Join(", ", incomplete), "Xem từng nhóm", true); }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception or System.Security.Cryptography.CryptographicException or OperationCanceledException)
        { CleanupFeedbackChanged("Phân tích chưa hoàn tất. Xem Trạng thái.", "Chưa hoàn tất", true); }
        finally { _active = null; RepairActive = false; CleanupQueueActive = false; _scan = null; _cleanupGeneration++; SetBusy(false); Notify(); CleanupNotify(); }
        await history();
    }
    internal static void ApplyCleanupAnalysis(CleanupGroup row, RepairResult result)
    {
        row.Ready = result.State == "Ready" && !result.Restart;
        row.State = row.Ready ? row.Kind == CleanupKind.Delivery ? "Hỗ trợ tác vụ · chưa rõ cache" : "Đủ điều kiện dọn · chưa rõ dung lượng" : result.State == "Cancelled" ? "Cần phân tích trước" : result.State == "NotNeeded" ? "Không cần dọn" : "Giữ lại";
    }
    internal bool CleanupPreviewRunning { get; private set; }
    internal async Task<CleanupPreview?> PreviewCleanupAsync()
    {
        if (!CanCleanupAction) { return null; }
        if (CleanupGroups.Any(g => g.Selected && (!g.Ready || g.At > DateTimeOffset.UtcNow || DateTimeOffset.UtcNow - g.At > TimeSpan.FromMinutes(5)))) { CleanupFeedbackChanged("Bản quét hết hạn. Quét lại để tiếp tục.", "Cần quét lại", true); return null; }
        var rows = CleanupGroups.Where(g => g.Selected).ToArray(); var generation = _cleanupGeneration; var plans = new List<CleanerPlan>(); var fileGroups = new Dictionary<Guid, CleanupKind>(); var locations = new Dictionary<string, string>(StringComparer.Ordinal); var tasks = new List<WindowsRepairTask>(); RecycleSnapshot? recycle = null;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _scan = stop;
        CleanupPreviewRunning = true;
        SetBusy(true);
        try
        {
            foreach (var row in rows)
            {
                stop.Token.ThrowIfCancellationRequested();
                if (row.Kind == CleanupKind.Recycle) { recycle = Recycle; continue; }
                if (row.Kind is CleanupKind.Components or CleanupKind.Delivery) { tasks.Add(row.Kind == CleanupKind.Components ? WindowsRepairTask.CleanComponents : WindowsRepairTask.CleanDelivery); continue; }
                foreach (var batch in row.Candidates.Concat(row.TempFolders).Chunk(SafeCleaner.MaximumSelected))
                {
                    stop.Token.ThrowIfCancellationRequested();
                    var started = System.Diagnostics.Stopwatch.GetTimestamp();
                    var work = Task.Run(() => SafeCleaner.PreviewCore(batch, row.Kind == CleanupKind.Shader, SafeCleaner.Root, row.Kind != CleanupKind.Shader), stop.Token); _active = work;
                    var plan = await work; await YieldToLiveAsync(started, stop.Token); plans.Add(plan); fileGroups.Add(plan.Id, row.Kind);
                    foreach (var group in plan.Targets.Select(target => target.Group).Distinct(StringComparer.Ordinal)) { locations.TryAdd(group, SafeCleaner.Root(group)); }
                    stop.Token.ThrowIfCancellationRequested();
                }
            }
            var text = string.Join("\n", rows.Select(r => r.Name + " · " + r.PageSize)) + "\n\n" + (plans.Count <= 25 ? string.Join("\n\n", plans.Select(p => p.Preview)) : $"{plans.Sum(p => p.Targets.Count):N0} mục trong danh sách xem trước") +
                (recycle is null ? "" : $"\n\nThùng rác: toàn bộ tài khoản trên {recycle.Drive}, {recycle.Items} mục. Có xác nhận riêng của Windows.") +
                (tasks.Count == 0 ? "" : "\n\nTác vụ hệ thống: kiểm tra điều kiện lại qua helper UAC trước khi chạy; không tự restart, không Undo. Dung lượng chưa rõ không được tính thành 0 byte.") +
                "\n\nChỉ phạm vi đã đọc/xem trước. Tệp thay đổi/đang dùng/thiếu quyền sẽ giữ lại. Chỉ xóa thư mục con Temp đã chọn khi rỗng.";
            stop.Token.ThrowIfCancellationRequested();
            return new(generation, DateTimeOffset.UtcNow, plans.AsReadOnly(), recycle, tasks.AsReadOnly(), text)
            { FileGroups = new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, CleanupKind>(fileGroups), Locations = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(locations) };
        }
        catch (OperationCanceledException) { CleanupFeedbackChanged("Đã dừng xem trước; chưa có tác động.", "Đã dừng", true); return null; }
        catch (IOException e) when (e.Message is SafeCleaner.BrowserMustClose or SafeCleaner.BrowserStateUnavailable) { CleanupFeedbackChanged(e.Message, "Cần đóng trình duyệt", true); return null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { CleanupFeedbackChanged("Không lập được xem trước. Quét lại hoặc xem Trạng thái.", "Cần kiểm tra", true); return null; }
        finally { CleanupPreviewRunning = false; _active = null; _scan = null; SetBusy(false); Notify(); }
    }
    internal async Task ExecuteCleanupAsync(CleanupPreview preview, nint owner)
    {
        if (!CanCleanupAction || preview.Generation != _cleanupGeneration) { return; }
        if (!preview.HasCurrentAuthority(DateTimeOffset.UtcNow)) { CleanupReviewExpired(); return; }
        if (preview.FileGroups.Count != preview.Files.Count || preview.Files.Any(p => !preview.FileGroups.TryGetValue(p.Id, out var kind) || kind is not (CleanupKind.UserTemp or CleanupKind.SystemTemp or CleanupKind.Shader or CleanupKind.BrowserCache or CleanupKind.CrashDumps)) || preview.SystemTasks.Any(task => task is not (WindowsRepairTask.CleanComponents or WindowsRepairTask.CleanDelivery)))
        { Status = "Không xác minh được nhóm trong bản xem trước; chưa có tác động."; Changed(nameof(Status)); return; }
        string Name(CleanupKind kind) => CleanupGroups.Single(g => g.Kind == kind).Name;
        static CleanupKind SystemKind(WindowsRepairTask task) => task switch
        {
            WindowsRepairTask.CleanComponents => CleanupKind.Components,
            WindowsRepairTask.CleanDelivery => CleanupKind.Delivery,
            _ => throw new IOException("CleanupTaskScopeRejected")
        };
        var steps = preview.Withheld.Select(batch => new CleanupReportStep(batch.Kind, Name(batch.Kind), 0, batch.Names.Count + batch.EarlierSkipped)).ToList();
        steps.AddRange(preview.Files.Select(plan => new CleanupReportStep(preview.FileGroups[plan.Id], Name(preview.FileGroups[plan.Id]), plan.Targets.Count, plan.Skipped.Count, plan.Targets.Any(t => t.Facts.Directory))));
        if (preview.Recycle is not null) { steps.Add(new(CleanupKind.Recycle, Name(CleanupKind.Recycle))); }
        steps.AddRange(preview.SystemTasks.Select(task => new CleanupReportStep(SystemKind(task), Name(SystemKind(task)))));
        var report = new CleanupRunReport(steps); var index = 0; var latestProgress = "";
        _cleanupConsumed = true; _cleanupGeneration++; CleanupQueueActive = true;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _scan = stop; SetBusy(true);
        async Task Execute()
        {
            using var tempLog = new SafeCleaner.TempLog(MaintenanceJournal.DefaultRoot);
            foreach (var batch in preview.Withheld)
            { report.NoEligibleFiles(index++, "Giữ lại theo lựa chọn; chưa yêu cầu xóa.\n" + string.Join('\n', batch.Names)); }
            foreach (var plan in preview.Files)
            {
                if (stop.IsCancellationRequested) { return; }
                // This batch requests no deletion: its retained preview facts
                // can be reported without consuming or renewing an authority.
                if (plan.Targets.Count == 0) { report.NoEligibleFiles(index++, "Không có tệp đủ điều kiện; giữ nguyên.\n" + string.Join('\n', plan.Skipped)); continue; }
                var admission = QueueAdmission(plan.At, Volatile.Read(ref plan.Used), DateTimeOffset.UtcNow);
                if (admission != CleanupQueueAdmission.Ready) { report.AdmissionStopped(index, admission); return; }
                report.Start(index); latestProgress = "";
                Status = "Đang dọn tệp đã xác nhận…"; Changed(nameof(Status));
                var started = System.Diagnostics.Stopwatch.GetTimestamp();
                var result = await Task.Run(() =>
                {
                    if (SafeCleaner.IsTempBatch(plan)) { return SafeCleaner.ExecuteCore(plan, MaintenanceJournal.DefaultRoot, SafeCleaner.Root, stop.Token, tempLog: tempLog); }
                    tempLog.Dispose();
                    return SafeCleaner.Execute(plan, MaintenanceJournal.DefaultRoot, stop.Token);
                });
                report.FileFinished(index++, result with { Details = result.Details + (plan.Skipped.Count > 0 ? "\n\nGiữ lại/bỏ qua từ bản xem trước:\n" + string.Join('\n', plan.Skipped) : "") });
                if (!result.JournalVerified || result.Failed > 0 || result.State is "RecoveryRequired" or "Cancelled" or "Blocked") { stop.Cancel(); return; }
                if (!stop.IsCancellationRequested) { await YieldToLiveAsync(started, stop.Token); }
            }
            tempLog.Dispose();
            if (preview.Recycle is { } bin && !stop.IsCancellationRequested)
            {
                report.Start(index); latestProgress = "";
                Status = "Đang chờ xác nhận Thùng rác của Windows…"; Changed(nameof(Status));
                var result = await RecycleBinAccess.EmptyAsync(bin, owner, stop.Token); report.RecycleFinished(index++, result);
                if (result.State is not ("Completed" or "Partial")) { stop.Cancel(); return; }
            }
            foreach (var task in preview.SystemTasks)
            {
                if (stop.IsCancellationRequested) { return; }
                report.Start(index); latestProgress = "";
                RepairActive = true; Status = "Đang chạy tác vụ hệ thống · dừng sau bước hiện tại"; Changed(nameof(Status));
                // Keep the previous completed report available while the next task runs.
                var taskIndex = index;
                var progress = new MaintenanceOperationProgress(text => latestProgress = text, () => RepairActive && index == taskIndex);
                var result = await WindowsRepair.RunAsync(task, progress); report.ExternalFinished(index++, result.State, result.State + " · " + result.Summary + "\n" + result.NextStep + "\n" + result.Output);
                RepairActive = false; if (result.State is "Cancelled" or "Failed" or "Unverified" || result.Restart) { stop.Cancel(); return; }
            }
        }
        try { var work = Execute(); _active = work; await work; Status = report.NeedsFreshScan ? "Đã dừng trước lô tiếp theo. Quét lại toàn bộ để xem trước và xác nhận phần còn lại." : stop.IsCancellationRequested || report.HasPending ? "Đã dừng. Xem kết quả từng nhóm; không tự chạy lại." : "Lượt dọn đã kết thúc. Quét lại trước lượt tiếp theo."; }
        catch (CleanerPreEffectRejectionException error)
        {
            report.AdmissionStopped(index, error.Reason switch
            {
                CleanerPreEffectRejectionReason.Expired => CleanupQueueAdmission.Expired,
                CleanerPreEffectRejectionReason.AlreadyUsed => CleanupQueueAdmission.AlreadyUsed,
                _ => CleanupQueueAdmission.InvalidPlan
            });
            Status = "Đã dừng trước lô tiếp theo. Quét lại toàn bộ để xem trước và xác nhận phần còn lại.";
        }
        catch (TimeoutException)
        {
            Status = WindowsRefreshViewModel.Text("Hết thời gian chờ. Kiểm tra lịch sử trước khi chạy lại.", "Timed out. Check history before retrying.");
            report.Interrupted(Status);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException or OperationCanceledException or System.Security.Cryptography.CryptographicException or System.Security.SecurityException or NotSupportedException)
        { Status = "Chưa hoàn tất/xác minh lượt dọn. Không tự thử lại; xem lịch sử trước khi tiếp tục."; report.Interrupted(Status + "\n" + e.GetType().Name + ": " + e.Message + "\n" + latestProgress); }
        finally
        {
            if (preview.Recycle is not null) { Recycle = null; Changed(nameof(RecycleStatus)); }
            report.ApplyExternalResults(CleanupGroups, RecycleDrive);
            CompleteCleanupCoverage(report, steps.Where(step => step.Files.HasValue).Select(step => step.Kind).Distinct());
            RecordCleanupResult(report); RepairActive = false; CleanupQueueActive = false; _active = null; _scan = null; SetBusy(false); CleanupFeedbackChanged(Status, report.NeedsFreshScan ? "Cần quét lại" : "Lượt dọn đã kết thúc", result: true); Changed(nameof(CleanupResultSummary)); Changed(nameof(HasCleanupResult)); Notify(); CleanupNotify();
        }
        await LoadHistoryAsync();
    }
    internal static CleanupQueueAdmission QueueAdmission(DateTimeOffset at, int used, DateTimeOffset now) => used != 0 ? CleanupQueueAdmission.AlreadyUsed : at > now || now - at > TimeSpan.FromMinutes(5) ? CleanupQueueAdmission.Expired : CleanupQueueAdmission.Ready;
    internal void RecordCleanupResult(CleanupRunReport report)
    {
        CleanupResultSummary = report.Summary; CleanupDetails = report.Details;
        _cleanupResultBrief = report.Brief; _cleanupBriefDisplay = () => report.DisplayBrief;
        _cleanupResultDisplay = () => report.DisplayDetails; HasCleanupResult = true; _cleanupLatestResult = true;
    }
    internal void CompleteCleanupCoverage(CleanupRunReport report, IEnumerable<CleanupKind> kinds)
    {
        foreach (var row in kinds.Distinct().Select(kind => CleanupGroups.Single(group => group.Kind == kind)))
        {
            if (row.CurrentPart == 0 || row.CompletedPart == row.CurrentPart) { continue; }
            var effects = report.Effects(row.Kind);
            _cleanupCoverage.CompletePart(row.Kind, row.CurrentPart, effects.Deleted, effects.DeletedBytes, effects.Retained, effects.Failed, effects.ApprovedNotRun);
            row.CompletedPart = row.CurrentPart; row.ConfirmedDeletedBytes = effects.DeletedBytes;
            row.Candidates = []; row.TempFolders = []; row.Ready = false;
            row.State = effects.ApprovedNotRun > 0 ? "Cần quét lại" : row.HasMore ? "Còn phần tiếp theo" : effects.Failed > 0 ? "Cần xem kết quả" : effects.Retained > 0 ? "Có tệp giữ lại" : "Phần này đã xử lý";
            if (effects.ApprovedNotRun > 0) { row.Details += "\n" + CleanupText.F("Ứng viên còn cần xem lại: {0}. Quét lại toàn bộ để xem trước và xác nhận phần còn lại; Quét tiếp chỉ đọc phần chưa quét.", effects.ApprovedNotRun); }
            row.Refresh();
        }
    }
}
