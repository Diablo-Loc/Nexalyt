using System.IO;
using System.Security.Cryptography;

namespace Nexalyt.Desktop;

internal sealed partial class MaintenanceViewModel
{
    public IReadOnlyList<StorageDriveChoice> DeepDrives { get; private set; } = [];
    internal bool DeepDrivesLoaded { get; private set; }
    public IReadOnlyList<StorageBudget> DeepBudgets { get; } = [new("3 phút", 3), new("10 phút", 10), new("30 phút", 30)];
    public StorageBudget DeepBudget { get; set; } = new("3 phút", 3);
    public bool DeepRunning { get; private set; }
    private bool _deepConsumed;
    private long _deepGeneration;
    private StorageScanResult? _deepResult;
    private readonly List<StorageScanResult> _deepPages = [];
    private int _deepPage;
    private DeepStorage.Traversal? _deepTraversal;
    public string DeepPageLabel => _deepPages.Count == 0 ? "" : $"Nhóm {_deepPage + 1} · {_deepResult?.Files.Count ?? 0} tệp";
    public bool CanDeepPrevious => CanManage && !_deepConsumed && _deepPage > 0;
    public bool CanDeepNext => CanManage && !_deepConsumed && _deepResult is { Cancelled: false } result &&
        (_deepPage + 1 < _deepPages.Count || _deepTraversal is { HasMore: true } && _deepPages.Count < 20);
    internal void PreviousDeepPage()
    {
        if (!CanDeepPrevious) { return; }
        _deepResult = _deepPages[--_deepPage]; _deepConsumed = false;
        foreach (var row in _deepResult.Files) { row.Selected = false; }
        NotifyDeepPage();
    }
    internal async Task NextDeepPageAsync()
    {
        if (!CanDeepNext || _deepResult is null) { return; }
        if (_deepPage + 1 < _deepPages.Count)
        {
            _deepResult = _deepPages[++_deepPage]; _deepConsumed = false;
            foreach (var row in _deepResult.Files) { row.Selected = false; }
            NotifyDeepPage(); return;
        }
        await StartDeepRootsAsync(_deepResult.Roots, continueScan: true);
    }
    private void NotifyDeepPage()
    {
        if (!_deepConsumed && _deepResult is { } result)
        {
            DeepStatus = result.Cancelled ? "Đã dừng · kết quả một phần, không xóa tệp" : _deepTraversal is { HasMore: true } ? "Đã đọc nhóm · bấm › để đọc tiếp" : result.Partial ? "Nhóm kết quả có vùng bỏ qua; xem Phạm vi & kết quả" : "Đã đọc hết phạm vi chọn trong phiên quét";
            DeepSummary = $"Nhóm {_deepPage + 1} · {result.Files.Count} tệp giữ lại / {result.FileCount:N0} tệp quan sát · {MaintenanceInspection.Size(result.Bytes)} logic · {result.Skipped:N0} mục/vùng bỏ qua · {result.At.ToLocalTime():HH:mm:ss}. Tối đa 20 nhóm trong RAM; giữ các tệp lớn nhất của lượt đã đọc. Tìm kiếm chỉ trong nhóm đang xem; tổng dung lượng lặp giữa các nhóm cùng lượt, không cộng các trang.";
        }
        foreach (var name in new[] { nameof(DeepStatus), nameof(DeepSummary), nameof(DeepRows), nameof(CanDeepPreview), nameof(DeepPageLabel), nameof(CanDeepPrevious), nameof(CanDeepNext) }) { Changed(name); }
    }
    internal StorageScanResult? DeepVisualSnapshot => _deepResult;
    public bool CanDeepStart => CanManage;
    public bool CanDeepCancel => DeepRunning && _scan is { IsCancellationRequested: false };
    public bool CanDeepPreview => CanManage && !_deepConsumed && _journalAvailable && _deepResult is { Cancelled: false };
    public string DeepStatus { get; private set; } = "Chọn ổ hoặc thư mục để phân tích chỉ đọc. Chưa quét dữ liệu.";
    public string DeepSummary { get; private set; } = "Dung lượng logic đã đọc; không phải dung lượng có thể thu hồi.";
    public string DeepDetails { get; private set; } = "API .NET DirectoryInfo/FileInfo, quyền thường. Không đọc nội dung, không theo liên kết đã nhận diện, không hydrate tệp offline. Thư mục có thể thay đổi trong khi quét; đây không phải snapshot nguyên tử. Hard link có thể được tính theo nhiều tên; sparse/compressed không tương đương allocation. Bảng thư mục chồng lặp cha/con, không cộng các hàng để ra tổng.";
    public IReadOnlyList<string> DeepKinds { get; } = ["Tệp lớn nhất", "Thư mục lớn nhất"];
    private string _deepKind = "Tệp lớn nhất";
    public string DeepKind { get => _deepKind; set { _deepKind = value; Changed(); Changed(nameof(DeepRows)); } }
    public IReadOnlyList<string> DeepCategories { get; } = ["Tất cả", "Recommended", "Safe", "Review", "Protected"];
    private string _deepCategory = "Tất cả";
    public string DeepCategory { get => _deepCategory; set { _deepCategory = value; Changed(); Changed(nameof(DeepRows)); } }
    private string _deepSearch = "";
    public string DeepSearch { get => _deepSearch; set { _deepSearch = value; Changed(); Changed(nameof(DeepRows)); } }
    public IReadOnlyList<StorageEntry> DeepRows => (_deepKind == "Thư mục lớn nhất" ? _deepResult?.Directories : _deepResult?.Files)?
        .Where(r => (_deepCategory == "Tất cả" || r.Category == _deepCategory) && (string.IsNullOrWhiteSpace(_deepSearch) || r.Path.Contains(_deepSearch, StringComparison.OrdinalIgnoreCase)))
        .ToArray() ?? [];
    internal async Task LoadDeepDrivesAsync(Func<StorageDriveChoice[]>? read = null)
    {
        if (!CanManage) { return; } SetBusy(true);
        var selected = DeepDrives.Where(d => d.Selected).Select(d => d.Root).ToHashSet(StringComparer.OrdinalIgnoreCase);
        try
        {
            var work = Task.Run(read ?? (() =>
            {
                var rows = new List<StorageDriveChoice>();
                foreach (var drive in DriveInfo.GetDrives().Take(26))
                {
                    try { if (drive.DriveType is DriveType.Fixed or DriveType.Removable && drive.IsReady) { rows.Add(new(drive.Name, $"{drive.Name} · {drive.DriveType} · {MaintenanceInspection.Size(drive.TotalSize)}", drive.TotalSize, drive.AvailableFreeSpace, drive.VolumeLabel)); } }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
                }
                return rows.ToArray();
            }));
            _active = work; var drives = await work;
            foreach (var drive in drives) { drive.Selected = selected.Contains(drive.Root); }
            if (selected.Count == 0 && drives.Length > 0)
            { (drives.FirstOrDefault(d => string.Equals(d.Root, Path.GetPathRoot(Environment.SystemDirectory), StringComparison.OrdinalIgnoreCase)) ?? drives[0]).Selected = true; }
            DeepDrives = drives; Changed(nameof(DeepDrives));
            DeepStatus = DeepDrives.Count == 0 ? "Chưa đọc được ổ cục bộ. Có thể chọn thư mục; không tự nâng quyền." : "Chọn một hoặc nhiều ổ rồi bấm Phân tích. Không có thao tác xóa trong lúc quét.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { DeepStatus = "Không đọc được danh sách ổ; có thể chọn thư mục cục bộ, không tự nâng quyền."; }
        finally { DeepDrivesLoaded = true; _active = null; SetBusy(false); Changed(nameof(DeepStatus)); }
    }
    internal Task StartDeepAsync() => StartDeepRootsAsync(DeepDrives.Where(d => d.Selected).Select(d => d.Root).ToArray());
    internal async Task StartDeepRootsAsync(IReadOnlyList<string> roots, bool continueScan = false)
    {
        if (!CanManage) { return; }
        if (roots.Count == 0) { DeepStatus = "Chọn ít nhất một ổ, hoặc dùng Phân tích thư mục…"; Changed(nameof(DeepStatus)); return; }
        if (!continueScan) { _deepTraversal?.Dispose(); _deepTraversal = new(); _deepPages.Clear(); _deepPage = 0; }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _scan = stop;
        DeepRunning = true; _deepConsumed = true; SetBusy(true); Changed(nameof(CanDeepCancel));
        var generation = ++_deepGeneration;
        var progress = new Progress<StorageScanProgress>(p =>
        {
            if (!DeepRunning || generation != _deepGeneration) { return; }
            DeepStatus = $"Đang phân tích · {p.Files:N0} tệp · {MaintenanceInspection.Size(p.Bytes)} · {p.Skipped:N0} mục/vùng bỏ qua · {p.Elapsed.TotalSeconds:0}s";
            Changed(nameof(DeepStatus));
        });
        try
        {
            var minutes = DeepBudgets.Any(b => b.Minutes == DeepBudget.Minutes) ? DeepBudget.Minutes : 3;
            var work = DeepStorage.ScanAsync(roots, TimeSpan.FromMinutes(minutes), progress, stop.Token,
                retainedFiles: (20 - _deepPages.Count) * DeepStorage.TopLimit, traversal: _deepTraversal); _active = work;
            var result = await work; _deepConsumed = false;
            _deepPage = _deepPages.Count;
            if (result.Files.Count == 0) { _deepPages.Add(result); }
            else
            {
                foreach (var files in result.Files.Chunk(DeepStorage.TopLimit)) { _deepPages.Add(result with { Files = files }); }
            }
            _deepResult = _deepPages[_deepPage];
            if (_deepPages.Count >= 20) { _deepTraversal?.Dispose(); }
            DeepStatus = result.Cancelled ? "Đã hủy · giữ phần đã quan sát, không có tệp bị xóa" : result.Partial ? "Kết quả một phần · có vùng bỏ qua hoặc chạm giới hạn" : "Đã đọc hết các nguồn được chọn trong lượt này";
            DeepSummary = $"{result.FileCount:N0} tệp · {MaintenanceInspection.Size(result.Bytes)} logic đã quan sát · {result.Skipped:N0} mục/vùng bỏ qua · {result.Elapsed.TotalSeconds:0.0}s · {result.At.ToLocalTime():HH:mm:ss}. Giữ tối đa 4.000 tệp lớn, chia 20 nhóm trong RAM. Khi chạm giới hạn thời gian/mục, quét tiếp từ vị trí đã dừng. Tìm kiếm và bộ lọc chỉ trong nhóm đang xem. Tổng lượt quét lặp ở các trang cùng lượt, không cộng các trang. Có thể chọn thư mục nhỏ hơn để đi sâu tiếp.";
            DeepDetails = $"Nguồn: .NET DirectoryInfo/FileInfo · quyền tài khoản hiện tại\nPhạm vi: {string.Join("; ", result.Roots)}\n{result.Limit}\nGiới hạn: {DeepStorage.EntryLimit:N0} mục, độ sâu 128, tối đa 32 ví dụ bỏ qua; hủy phối hợp giữa các lần đọc. Không đọc nội dung hoặc tự nâng quyền. Không là snapshot nguyên tử; không bảo đảm phát hiện mọi thay thế đường dẫn trong lúc kiểm kê.\nDung lượng logic, không phải allocation hay dung lượng có thể dọn. Hard link có thể đếm trùng; tổng thư mục cha/con chồng lặp. Phân loại không chứng minh tệp là rác; Protected/thư mục chỉ xem.\n" + string.Join('\n', result.Gaps);
            Add("Deep Storage · phân tích chỉ đọc", result.Cancelled ? "Đã hủy" : result.Partial ? "Đọc một phần" : "Đã kiểm kê", DeepSummary + " Không xóa tệp; chi tiết đường dẫn chỉ giữ trong RAM.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
        { _deepTraversal?.Dispose(); DeepStatus = "Không đọc được phạm vi. Không coi lỗi là ổ rỗng; kết quả cũ (nếu có) không còn dùng để dọn."; }
        finally
        {
            DeepRunning = false; _scan = null; _active = null; SetBusy(false);
            NotifyDeepPage();
            foreach (var name in new[] { nameof(DeepStatus), nameof(DeepSummary), nameof(DeepDetails), nameof(DeepRows), nameof(CanDeepCancel), nameof(CanDeepPreview) }) { Changed(name); }
        }
    }
    internal void CancelDeep() { CancelScan(); Changed(nameof(CanDeepCancel)); }
    internal async Task<CleanerPlan?> PreviewDeepAsync()
    {
        if (!CanDeepPreview || _deepResult is null) { return null; }
        var selected = _deepResult.Files.Where(r => r.Selected && r.CanSelect).Take(41).ToArray();
        if (selected.Length is 0 or > 40) { DeepStatus = "Chọn từ 1 đến 40 tệp nhận biết được. Thư mục/Protected không được xóa trực tiếp."; Changed(nameof(DeepStatus)); return null; }
        SetBusy(true);
        try
        {
            var work = Task.Run(() => SafeCleaner.Preview(selected.Select(r => new MaintenanceFile(DeepStorage.Group(Path.GetDirectoryName(r.Path)!), Path.GetFileName(r.Path), r.Bytes, r.Modified)), false));
            _active = work; return await work;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { DeepStatus = "Chưa lập được bản xem trước an toàn. Không xóa hoặc tự nâng quyền."; Changed(nameof(DeepStatus)); return null; }
        finally { _active = null; SetBusy(false); }
    }
    internal async Task ExecuteDeepAsync(CleanerPlan plan)
    {
        if (!plan.Deep || !CanDeepPreview) { throw new IOException("FreshDeepPlanRequired"); }
        _deepConsumed = true; Changed(nameof(CanDeepPreview));
        await ExecuteAsync(plan); DeepStatus = Status + " Quét lại trước khi dọn tiếp."; Changed(nameof(DeepStatus));
    }
}
