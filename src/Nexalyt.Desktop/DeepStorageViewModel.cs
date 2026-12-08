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
    private bool _deepConsumed, _deepQueryRunning, _deepQueryCancelled, _deepHasMore, _deepDeleteRunning;
    private StorageEntry? _deepLocate;
    private int _deepLocateOffset;
    private long _deepGeneration, _deepQueryGeneration, _deepMatches;
    private StorageScanResult? _deepResult, _deepInventory;
    private StorageScanIndex? _deepIndex;
    private DeepStorage.Traversal? _deepTraversal;
    private readonly List<StorageEntry?> _deepAnchors = [null];
    private int _deepPage;
    private Task? _deepQueryTask;
    private CancellationTokenSource? _deepQueryStop;
    public string DeepPageLabel => _deepIndex is null || _deepConsumed ? "" : $"{_deepPage + 1} / {Math.Max(1, (_deepMatches + 199) / 200)} · {_deepMatches:N0} mục";
    public bool CanDeepPrevious => CanManage && !_deepConsumed && _deepPage > 0;
    public bool CanDeepNext => CanManage && !_deepConsumed && _deepHasMore;
    public bool CanDeepContinue => CanManage && !_deepConsumed && _deepTraversal is { HasMore: true };
    internal void PreviousDeepPage() { _ = PreviousDeepPageAsync(); }
    internal Task PreviousDeepPageAsync()
    {
        if (!CanDeepPrevious) { return Task.CompletedTask; }
        if (!DeepTreeMode && DeepBrowseRows.Count > 0)
        { _deepLocate = DeepBrowseRows[0]; _deepLocateOffset = -1; }
        _deepPage--; return RefreshDeepQueryAsync(false);
    }
    internal Task NextDeepPageAsync() { if (!CanDeepNext) { return Task.CompletedTask; } _deepPage++; return RefreshDeepQueryAsync(false); }
    internal Task ContinueDeepAsync() => CanDeepContinue && _deepInventory is { } result ? StartDeepRootsAsync(result.Roots, true) : Task.CompletedTask;
    private bool _deepTreeMode;
    internal bool DeepTreeMode { get => _deepTreeMode; set { if (CanDeepEditQuery) { _deepTreeMode = value; } } }
    public string? DeepFolder { get; private set; }
    public string DeepLocation => DeepFolder ?? (_deepInventory is null ? "Chưa quét" : string.Join(" · ", _deepInventory.Roots));
    public IReadOnlyList<StorageEntry> DeepBrowseRows { get; private set; } = [];
    internal IReadOnlyList<StorageEntry> DeepMapRows { get; private set; } = [];
    internal IReadOnlyList<StorageMapNode> DeepMapNodes { get; private set; } = [];
    public bool DeepQueryRunning => _deepQueryRunning && !DeepRunning;
    internal bool HasDeepIndex => _deepIndex is not null;
    public bool DeepNeedsRescan => _deepConsumed;
    public bool CanDeepEditQuery => !_deepDeleteRunning && !DeepRunning && !_deepConsumed;
    internal Task LocateDeepFileAsync(StorageEntry entry)
    {
        if (!CanManage || !CanDeepEditQuery || entry.Directory) { return Task.CompletedTask; }
        _deepLocate = entry; _deepLocateOffset = 0;
        return RefreshDeepQueryAsync();
    }
    internal long DeepAssessmentEvaluations => _deepIndex?.LastAssessmentEvaluations ?? 0;
    internal async Task<StorageIndexPage?> ReadDeepBranchAsync(string path, StorageEntry? after = null)
    {
        if (!CanManage || DeepRunning || _deepConsumed || _deepIndex is null || _deepInventory is null || !_deepInventory.Roots.Any(root => StorageDeletionPolicy.Within(path, root))) { return null; }
        SetBusy(true);
        try
        {
            var work = _deepIndex.BrowseAsync(_deepInventory.Roots, path, _deepOrder, after, _lifetime.Token, includeMap: false); _active = work;
            var page = await work;
            foreach (var entry in page.Files) { entry.Selected = _deepSelection.ContainsKey(entry.Path); }
            return page;
        }
        finally { if (!_deepQueryRunning) { _active = null; SetBusy(false); } }
    }
    public long DeepBrowseBytes { get; private set; }
    public bool CanDeepUp => CanManage && DeepFolder is not null;
    private StorageDriveChoice? _deepDrive;
    public StorageDriveChoice? DeepDrive { get => _deepDrive; set { _deepDrive = value; Changed(); } }
    internal void ChooseDeepFolder(string path)
    {
        if (!CanManage) { return; }
        var folder = new StorageDriveChoice(Path.GetFullPath(path), path) { Selected = true };
        DeepDrives = new[] { folder }.Concat(DeepDrives.Where(drive => drive.Root.Length <= 3)).ToArray();
        Changed(nameof(DeepDrives)); DeepDrive = folder;
    }
    internal Task OpenDeepFolderAsync(string? path)
    {
        if (!CanManage || _deepConsumed || _deepInventory is null) { return Task.CompletedTask; }
        if (path is not null && !_deepInventory.Roots.Any(root => UninstallAnalysis.Within(path, root))) { return Task.CompletedTask; }
        DeepFolder = path; Changed(nameof(DeepLocation)); Changed(nameof(CanDeepUp));
        return RefreshDeepQueryAsync();
    }
    internal Task UpDeepFolderAsync()
    {
        var root = _deepInventory?.Roots.Any(root => root.TrimEnd((char)92).Equals(DeepFolder?.TrimEnd((char)92), StringComparison.OrdinalIgnoreCase)) == true;
        return OpenDeepFolderAsync(root || DeepFolder is null ? null : Path.GetDirectoryName(DeepFolder));
    }
    internal StorageScanResult? DeepVisualSnapshot => _deepResult;
    private readonly Dictionary<string, StorageEntry> _deepSelection = new(StringComparer.OrdinalIgnoreCase);
    internal IReadOnlyList<StorageEntry> DeepSelection => _deepSelection.Values.ToArray();
    internal void SelectStorage(StorageEntry entry)
    {
        if (_deepConsumed) { entry.Selected = false; return; }
        if (entry.Selected && entry.CanSelect) { _deepSelection[entry.Path] = entry; }
        else { _deepSelection.Remove(entry.Path); }
    }
    internal async Task<StorageDeletePlan?> PreviewStorageDeleteAsync(StorageDeleteMode mode = StorageDeleteMode.Recycle)
    {
        if (!CanDeepPreview) { return null; }
        var selected = DeepSelection;
        if (selected.Count == 0) { return null; }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _scan = stop;
        _deepDeleteRunning = true; SetBusy(true); Changed(nameof(CanDeepEditQuery)); Changed(nameof(CanDeepCancel));
        try { var work = Task.Run(() => StorageDelete.Preview(selected, mode, stop.Token)); _active = work; return await work; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or OperationCanceledException)
        { DeepStatus = "Chưa lập được xem trước · " + StorageDelete.Explain(error); Changed(nameof(DeepStatus)); return null; }
        finally { _active = null; _scan = null; _deepDeleteRunning = false; SetBusy(false); Changed(nameof(CanDeepEditQuery)); Changed(nameof(CanDeepCancel)); }
    }
    internal async Task ExecuteStorageDeleteAsync(StorageDeletePlan plan, nint owner, string? ledger = null)
    {
        if (!CanDeepPreview) { return; }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _scan = stop;
        _deepConsumed = true; _deepDeleteRunning = true; SetBusy(true); Changed(nameof(CanDeepEditQuery)); Changed(nameof(CanDeepCancel));
        try
        {
            var work = StorageDelete.ExecuteAsync(plan, owner, stop.Token, ledger); _active = work;
            var result = await work; DeepStatus = (plan.Mode == StorageDeleteMode.Recycle ? "Thùng rác · " : "Xóa vĩnh viễn · ") + result.Summary + " Quét lại để cập nhật.";
            DeepDetails = result.Details; Add("Ổ đĩa · xóa mục đã chọn", result.Failed > 0 || result.Kept > 0 ? "Cần kiểm tra" : "Đã kiểm chứng", result.Details);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or OperationCanceledException)
        { DeepDetails = StorageDelete.Explain(error); DeepStatus = "Đã dừng · " + DeepDetails + " Không tự thử lại. Quét lại trước khi thao tác tiếp."; }
        finally
        {
            _active = null; _scan = null; _deepDeleteRunning = false;
            foreach (var entry in _deepSelection.Values.Concat(DeepBrowseRows).Concat(DeepMapRows).ToArray()) { entry.Selected = false; }
            _deepSelection.Clear(); DeepBrowseRows = []; DeepMapRows = []; DeepMapNodes = [];
            _deepHasMore = false; _deepMatches = 0;
            if (_deepResult is { } result) { _deepResult = result with { Files = [], Directories = [] }; }
            SetBusy(false);
            foreach (var name in new[] { nameof(DeepNeedsRescan), nameof(CanDeepEditQuery), nameof(DeepRows), nameof(DeepPageLabel), nameof(CanDeepCancel), nameof(DeepStatus), nameof(DeepDetails), nameof(CanDeepPreview) }) { Changed(name); }
        }
    }
    public bool CanDeepStart => CanManage && !_deepQueryRunning && !DeepRunning;
    public bool CanDeepCancel => (DeepRunning || _deepQueryRunning || _deepDeleteRunning) && _scan is { IsCancellationRequested: false };
    public bool CanDeepPreview => CanManage && !_deepQueryRunning && !_deepConsumed && !_deepQueryCancelled && _journalAvailable && _deepResult is not null;
    public string DeepStatus { get; private set; } = "Chọn ổ hoặc thư mục để phân tích.";
    public string DeepSummary { get; private set; } = "Dung lượng logic đã đọc; chỉ mục tạm riêng theo tài khoản.";
    public string DeepDetails { get; private set; } = "Chưa quét. Chỉ mục chỉ giữ metadata trong phiên và được xóa khi đóng.";
    public IReadOnlyList<string> DeepKinds { get; } = ["Tệp lớn nhất", "Thư mục lớn nhất"];
    private string _deepKind = "Tệp lớn nhất";
    public string DeepKind { get => _deepKind; set { _deepKind = value; Changed(); Changed(nameof(DeepRows)); } }
    public IReadOnlyList<string> DeepCategories { get; } = ["Tất cả", "Recommended", "Safe", "Review", "Protected"];
    private string _deepCategory = "Tất cả", _deepSearch = "", _deepFilter = "tree";
    private int _deepOrder;
    public string DeepCategory { get => _deepCategory; set { if (!CanDeepEditQuery) { return; } _deepCategory = value; Changed(); _ = RefreshDeepQueryAsync(); } }
    public string DeepSearch { get => _deepSearch; set { if (!CanDeepEditQuery) { return; } _deepSearch = value; Changed(); _ = RefreshDeepQueryAsync(); } }
    internal string DeepFilter { get => _deepFilter; set { if (!CanDeepEditQuery) { return; } _deepFilter = value; _ = RefreshDeepQueryAsync(); } }
    internal int DeepOrder { get => _deepOrder; set { if (!CanDeepEditQuery) { return; } _deepOrder = value; _ = RefreshDeepQueryAsync(); } }
    public IReadOnlyList<StorageEntry> DeepRows => (_deepKind == "Thư mục lớn nhất" ? _deepResult?.Directories : _deepResult?.Files) ?? [];
    internal Task RefreshDeepQueryAsync(bool resetPage = true)
    {
        if (_deepIndex is null || _deepInventory is null || DeepRunning || _deepDeleteRunning || _deepConsumed || _lifetime.IsCancellationRequested) { return Task.CompletedTask; }
        _deepQueryStop?.Cancel();
        var previous = _deepQueryTask;
        var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _deepQueryStop = stop; _scan = stop; _deepQueryRunning = true; _deepQueryCancelled = false;
        DeepBrowseRows = []; DeepMapRows = []; DeepMapNodes = [];
        DeepStatus = "Đang áp dụng bộ lọc…";
        foreach (var name in new[] { nameof(DeepQueryRunning), nameof(DeepRows), nameof(DeepStatus) }) { Changed(name); }
        var generation = ++_deepQueryGeneration;
        if (resetPage) { _deepPage = 0; _deepAnchors.Clear(); _deepAnchors.Add(null); }
        SetBusy(true); Changed(nameof(CanDeepCancel));
        var locate = _deepLocate; var locateOffset = _deepLocateOffset; _deepLocate = null; _deepLocateOffset = 0;
        var work = ReadIndexAsync(previous, generation, stop, locate, locateOffset); _deepQueryTask = work; _active = work;
        return work;
    }
    private async Task ReadIndexAsync(Task? previous, long generation, CancellationTokenSource stop, StorageEntry? locate, int locateOffset)
    {
        try
        {
            if (previous is not null) { await previous; }
            await Task.Delay(150, stop.Token);
            DeepStatus = $"Đang tìm trên {_deepIndex!.Count:N0} tệp đã đọc…"; Changed(nameof(DeepStatus));
            var browsing = DeepTreeMode && _deepSearch.Trim().Length == 0 && _deepCategory == "Tất cả";
            var queryProgress = new Progress<(long Read, long Total, long Matches)>(point =>
            {
                if (generation != _deepQueryGeneration || !_deepQueryRunning || stop.IsCancellationRequested) { return; }
                DeepStatus = $"Đang lọc {(point.Total > 0 ? 100d * point.Read / point.Total : 0):0}% · {point.Read:N0}/{point.Total:N0} mục · {point.Matches:N0} tệp khớp"; Changed(nameof(DeepStatus));
            });
            var page = browsing
                ? await _deepIndex.BrowseAsync(_deepInventory!.Roots, DeepFolder, _deepOrder, _deepAnchors[_deepPage], stop.Token)
                : await _deepIndex.QueryAsync(_deepSearch.Trim(), _deepCategory, _deepFilter, _deepOrder, _deepAnchors[_deepPage], stop.Token, DeepFolder, queryProgress, locate, locateOffset);
            if (generation != _deepQueryGeneration) { return; }
            if (page.LocatedPage is { } locatedPage)
            {
                _deepPage = locatedPage;
                while (_deepAnchors.Count <= locatedPage) { _deepAnchors.Add(null); }
                _deepAnchors[locatedPage] = page.StartAnchor;
            }
            _deepMatches = page.Matches; _deepHasMore = page.HasMore;
            if (_deepAnchors.Count > _deepPage + 1) { _deepAnchors.RemoveRange(_deepPage + 1, _deepAnchors.Count - _deepPage - 1); }
            if (page.HasMore) { _deepAnchors.Add(page.Files[^1]); }
            DeepBrowseRows = page.Files; DeepBrowseBytes = page.ObservedBytes;
            DeepMapRows = page.MapRows.Count > 0 ? page.MapRows : page.Files;
            DeepMapNodes = page.MapNodes;
            foreach (var row in page.Files) { row.Selected = _deepSelection.ContainsKey(row.Path); }
            _deepResult = _deepInventory! with { Files = page.Files.Where(row => !row.Directory).ToArray(), Directories = browsing ? page.Files.Where(row => row.Directory).ToArray() : _deepInventory!.Directories };
            DeepStatus = $"{page.Matches:N0} " + (browsing ? "mục trong nhánh" : "tệp khớp · " + StorageEntry.FormatSize(page.ObservedBytes)) + $" · {_deepIndex.Count:N0} tệp đã đọc" + (_deepTraversal is { HasMore: true } ? " · còn phạm vi để quét tiếp" : _deepInventory!.Partial ? " · có vùng chưa đọc (xem ⓘ)" : " · đọc xong phạm vi quét");
            DeepSummary = $"{_deepIndex.Count:N0} tệp · {MaintenanceInspection.Size(_deepIndex.Bytes)} logic. Tìm kiếm, phân loại và sắp xếp trên toàn bộ chỉ mục đã đọc; mỗi trang 200 tệp. Chỉ mục tạm tối đa 512 MiB, không giữ toàn bộ đường dẫn trong RAM. Dữ liệu có thể đổi trong lúc quét; tổng thư mục cha/con chồng lặp.";
        }
        catch (OperationCanceledException) { if (generation == _deepQueryGeneration) { _deepQueryCancelled = true; DeepStatus = "Đã dừng tìm kiếm. Đổi bộ lọc hoặc tìm lại để tiếp tục."; } }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (generation == _deepQueryGeneration)
            {
                var fanout = error.Message == "DirectoryFanoutLimit";
                _deepConsumed = !fanout; _deepQueryCancelled = true; _deepHasMore = false; DeepBrowseRows = [];
                if (_deepResult is { } prior) { _deepResult = prior with { Files = [], Directories = [] }; }
                DeepStatus = fanout ? "Thư mục có quá nhiều nhánh trực tiếp. Chuyển sang Tất cả tệp để tìm; chưa xóa dữ liệu." : "Không đọc được chỉ mục. Quét lại trước khi thao tác.";
            }
        }
        finally
        {
            if (generation == _deepQueryGeneration)
            {
                _deepQueryRunning = false; _deepQueryStop = null; _active = null; _scan = null; SetBusy(false);
                foreach (var name in new[] { nameof(DeepQueryRunning), nameof(DeepRows), nameof(DeepBrowseRows), nameof(DeepBrowseBytes), nameof(DeepLocation), nameof(CanDeepUp), nameof(DeepStatus), nameof(DeepSummary), nameof(DeepPageLabel), nameof(CanDeepContinue), nameof(CanDeepCancel), nameof(CanDeepPrevious), nameof(CanDeepNext), nameof(CanDeepPreview) }) { Changed(name); }
            }
            stop.Dispose();
        }
    }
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
            DeepDrivesLoaded = true;
            DeepDrives = drives; Changed(nameof(DeepDrives)); DeepDrive = drives.FirstOrDefault(d => d.Selected) ?? drives.FirstOrDefault();
            if (_deepResult is null) { DeepStatus = DeepDrives.Count == 0 ? "Chưa đọc được danh sách ổ. Bạn có thể chọn thư mục." : "Quét chỉ đọc · chưa thay đổi tệp hoặc thư mục."; }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { DeepStatus = "Không đọc được danh sách ổ; có thể chọn thư mục cục bộ, không tự nâng quyền."; }
        finally { DeepDrivesLoaded = true; _active = null; SetBusy(false); Changed(nameof(DeepStatus)); }
    }
    internal Task StartDeepAsync() => StartDeepRootsAsync(DeepDrives.Where(d => d.Selected).Select(d => d.Root).ToArray());
    internal async Task StartDeepRootsAsync(IReadOnlyList<string> roots, bool continueScan = false)
    {
        if (!CanDeepStart) { return; }
        if (roots.Count == 0) { DeepStatus = "Chọn ít nhất một ổ hoặc thư mục."; Changed(nameof(DeepStatus)); return; }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _scan = stop;
        DeepRunning = true; _deepConsumed = true; SetBusy(true); Changed(nameof(CanDeepCancel));
        var generation = ++_deepGeneration;
        try
        {
            if (!continueScan)
            {
                _deepSelection.Clear();
                _deepTraversal?.Dispose(); _deepIndex?.Dispose(); _deepIndex = new(); _deepTraversal = new();
                _deepIndex.SetRoots(roots);
                _deepResult = null; _deepInventory = null; DeepFolder = null; DeepBrowseRows = []; DeepMapNodes = []; _deepPage = 0; _deepAnchors.Clear(); _deepAnchors.Add(null);
            }
            var progress = new Progress<StorageScanProgress>(p =>
            {
                if (DeepRunning && generation == _deepGeneration)
                {
                    DeepStatus = $"Đang quét · {p.Files:N0} tệp · {MaintenanceInspection.Size(p.Bytes)} · {p.Skipped:N0} vùng chưa đọc";
                    DeepBrowseRows = _deepIndex!.LiveSummary(); DeepBrowseBytes = p.Bytes;
                    DeepMapRows = DeepBrowseRows;
                    if (roots.Count == 1) { DeepFolder = roots[0]; }
                    Changed(nameof(DeepStatus)); Changed(nameof(DeepLocation)); Changed(nameof(DeepRows));
                }
            });
            var minutes = DeepBudgets.Any(b => b.Minutes == DeepBudget.Minutes) ? DeepBudget.Minutes : 3;
            var work = DeepStorage.ScanAsync(roots, TimeSpan.FromMinutes(minutes), progress, stop.Token, traversal: _deepTraversal, observeFile: _deepIndex!.Append, observeDirectory: (path, modified, attributes) => _deepIndex!.Append(path, 0, modified, attributes | FileAttributes.Directory), exclude: _deepIndex!.IsPrivatePath); _active = work;
            var result = await work;
            var directories = (_deepInventory?.Directories ?? []).Concat(result.Directories).GroupBy(d => d.Path, StringComparer.OrdinalIgnoreCase)
                .Select(group => new StorageEntry(group.Key, true, group.Sum(d => d.Bytes), DateTimeOffset.MinValue, group.First().Assessment, group.Any(d => d.Partial))).OrderByDescending(d => d.Bytes).Take(200).ToArray();
            var previousSkipped = continueScan ? _deepInventory?.Skipped ?? 0 : 0;
            var previousGaps = continueScan ? _deepInventory?.Gaps ?? [] : [];
            _deepInventory = result with { Files = [], Directories = directories, FileCount = _deepIndex.Count, Bytes = _deepIndex.Bytes,
                Skipped = checked(previousSkipped + result.Skipped), Partial = result.Partial || previousSkipped > 0,
                Gaps = previousGaps.Concat(result.Gaps).Distinct(StringComparer.OrdinalIgnoreCase).Take(32).ToArray() };
            if (!continueScan && DeepTreeMode && result.Roots.Count == 1) { DeepFolder = result.Roots[0]; }
            _deepResult = _deepInventory;
            _deepConsumed = false;
            DeepStatus = result.Cancelled ? "Đã dừng · giữ phần đã đọc. Xem trước luôn kiểm tra lại toàn bộ lựa chọn." : "Đã đọc dữ liệu, đang chuẩn bị kết quả.";
            DeepDetails = $"{_deepIndex.Count:N0} tệp · {_deepInventory.Skipped:N0} mục/vùng chưa đọc. Dung lượng logic, không phải dung lượng thu hồi; hard link có thể được đếm theo nhiều tên. Không theo liên kết/offline. Xem trước xóa kiểm tra đầy đủ lựa chọn.\n{result.Limit}\n" + string.Join('\n', _deepInventory.Gaps);
            Add("Deep Storage · phân tích chỉ đọc", result.Cancelled ? "Đã hủy" : result.Partial ? "Đọc một phần" : "Đã kiểm kê", $"{_deepIndex.Count:N0} tệp trong chỉ mục tạm; chưa xóa dữ liệu.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
        {
            _deepTraversal?.Dispose();
            if (error is StorageIndexLimitException && _deepIndex is { } retained)
            {
                _deepInventory = new(DateTimeOffset.UtcNow, roots, [], [], retained.Count, retained.Count, retained.Bytes, 0, true, false, "Chỉ mục đạt 512 MiB; chỉ gồm phần đã đọc.", TimeSpan.Zero, []);
                _deepResult = _deepInventory; _deepConsumed = false; if (roots.Count == 1) { DeepFolder = roots[0]; }
                DeepStatus = "Đạt giới hạn chỉ mục · giữ kết quả đã đọc. Chọn nhánh nhỏ hơn để quét tiếp.";
            }
            else { DeepStatus = "Không đọc được phạm vi hoặc chỉ mục. Quét lại trước khi dọn."; }
        }
        finally
        {
            DeepRunning = false; _scan = null; _active = null; SetBusy(false);
            foreach (var name in new[] { nameof(DeepStatus), nameof(DeepDetails), nameof(DeepRows), nameof(CanDeepCancel), nameof(CanDeepPreview), nameof(CanDeepContinue) }) { Changed(name); }
        }
        if (!_deepConsumed) { await RefreshDeepQueryAsync(); }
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
