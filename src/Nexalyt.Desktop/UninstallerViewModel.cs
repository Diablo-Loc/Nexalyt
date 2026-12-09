using System.IO;
using System.Security.Cryptography;

namespace Nexalyt.Desktop;

internal sealed partial class MaintenanceViewModel
{
    private IReadOnlyList<InstalledApplication> _uninstallApps = [];
    private InstalledApplication? _uninstallSelected;
    private UninstallBaseline? _uninstallBaseline;
    private UninstallReview? _uninstallReview;
    private readonly List<UninstallEvidenceIndex> _uninstallReviewIndexes = [];
    private void ReleaseUninstallReviewIndexes(bool all = false)
    {
        lock (_uninstallReviewIndexes)
        {
        if (all && _uninstallReview?.Files is UninstallEvidenceIndex pending) { pending.ReleaseTransient(); }
        foreach (var index in _uninstallReviewIndexes.Where(index => all || !ReferenceEquals(index, _uninstallReview?.Files)).ToArray()) { index.ReleaseTransient(); _uninstallReviewIndexes.Remove(index); }
        if (!all && _uninstallReview?.Files is UninstallEvidenceIndex current && !_uninstallReviewIndexes.Contains(current)) { _uninstallReviewIndexes.Add(current); }
        }
    }
    private DateTimeOffset _uninstallReviewedAt;
    private string[] _uninstallDataRoots = [];
    private string[] _uninstallExplicitRoots = [];
    private string[] SelectedUninstallRoots => _uninstallExplicitRoots.Concat(UninstallRelatedRoots.Where(row => row.Selected).Select(row => row.Path)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    public string UninstallDataScope => SelectedUninstallRoots.Length == 0 ? "Thêm thư mục dữ liệu trước khi gỡ để đối chiếu AppData/ProgramData." : string.Join("\n", SelectedUninstallRoots);
    internal void AddUninstallDataRoot(string path)
    {
        if (!CanUninstallPrepare || UninstallSelected is not { } app) { return; }
        try
        {
            var roots = _uninstallExplicitRoots.Append(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path))).ToArray();
            _ = UninstallAnalysis.EvidenceRoots(app, roots); _uninstallExplicitRoots = roots;
            UninstallStatus = "Đã chọn thư mục dữ liệu. Ghi nhận trước gỡ sẽ đọc phạm vi này; chỉ dọn tệp bạn chọn sau đối chiếu.";
        }
        catch (Exception error) when (error is IOException or ArgumentException) { UninstallStatus = "Thư mục dùng chung, hệ thống, trùng phạm vi hoặc ngoài AppData/ProgramData. Chọn thư mục riêng của ứng dụng."; }
        Changed(nameof(UninstallDataScope)); UninstallNotify();
    }
    internal void ClearUninstallDataRoots()
    {
        if (!CanUninstallPrepare) { return; }
        _uninstallExplicitRoots = []; _uninstallDataRoots = []; foreach (var candidate in UninstallRelatedRoots) { candidate.Selected = false; } Changed(nameof(UninstallDataScope));
        UninstallStatus = "Đã bỏ các thư mục dữ liệu được chọn thêm. Chưa tác động tệp."; UninstallNotify();
    }
    private string _uninstallSearch = "";
    private bool _uninstallScanning;
    private string? _requestedUninstallEntry;
    // Navigation context only: never prepare, launch an uninstall or select residues automatically.
    internal void RequestUninstallSelection(InstalledApplication? app)
    {
        if (!CanManage) { return; }
        _requestedUninstallEntry = app is { RealEntry: true } ? app.EntryId : null;
        if (_requestedUninstallEntry is not null)
        {
            UninstallSearch = ""; ApplyRequestedUninstallSelection();
            if (_uninstallSelected is not null) { _requestedUninstallEntry = null; }
        }
    }
    internal static InstalledApplication? MatchUninstallEntry(IEnumerable<InstalledApplication> apps, string entryId) =>
        apps.FirstOrDefault(app => app.RealEntry && string.Equals(app.EntryId, entryId, StringComparison.Ordinal));
    private void ApplyRequestedUninstallSelection()
    {
        if (_requestedUninstallEntry is null) { return; }
        _uninstallSelected = MatchUninstallEntry(_uninstallApps, _requestedUninstallEntry);
        if (_uninstallSelected is null && _uninstallApps.Count > 0)
        { UninstallStatus = "Ứng dụng đã chọn không còn khớp nguồn đăng ký vừa đọc. Tải lại danh sách; không tự chọn ứng dụng trùng tên hoặc bắt đầu gỡ."; }
        Changed(nameof(UninstallSelected)); UninstallNotify();
    }
    private IReadOnlyList<FileRecoveryReceipt> _uninstallFileBackups = [];
    public IReadOnlyList<FileRecoveryReceipt> UninstallFileBackups => _uninstallFileBackups;
    public string UninstallFileBackupStatus { get; private set; } = "Chưa tải danh sách bản sao tệp.";
    public FileRecoveryReceipt? UninstallFileBackup { get; set; }
    public bool CanRestoreUninstallFile => CanManage && _journalAvailable && _uninstallFileBackups.Count > 0;
    internal async Task RefreshFileBackupsAsync(Func<IReadOnlyList<FileRecoveryReceipt>>? read = null)
    {
        try
        {
            _uninstallFileBackups = await Task.Run(read ?? (() => UninstallFileRecovery.Pending(MaintenanceJournal.DefaultRoot)));
            UninstallFileBackup = _uninstallFileBackups.Count > 0 ? _uninstallFileBackups[0] : null;
            UninstallFileBackupStatus = _uninstallFileBackups.Count > 0 ? $"{_uninstallFileBackups.Count:N0} bản sao tệp/thư mục đã ghi nhận. Khôi phục thư mục cha trước, rồi tệp." : "Chưa có bản sao tệp đã dọn.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or System.Security.SecurityException)
        {
            _uninstallFileBackups = []; UninstallFileBackup = null;
            UninstallFileBackupStatus = "Không đọc được danh sách bản sao tệp; chưa xác minh khả năng khôi phục. Dữ liệu được giữ nguyên. Bấm Làm mới để thử đọc lại.";
        }
        Changed(nameof(UninstallFileBackups)); Changed(nameof(UninstallFileBackup)); Changed(nameof(UninstallFileBackupStatus)); Changed(nameof(CanRestoreUninstallFile));
    }
    internal async Task RestoreUninstallFileAsync(FileRecoveryReceipt receipt)
    {
        if (!CanRestoreUninstallFile || !_uninstallFileBackups.Contains(receipt)) { return; }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _scan = stop; _uninstallScanning = true; SetBusy(true); UninstallNotify();
        try { var work = receipt.RequiresAdministrator ? UninstallFileHelper.RestoreAsync(receipt) : Task.Run(() => UninstallFileRecovery.Restore(receipt, token: stop.Token)); _active = work; await work; UninstallStatus = receipt.Directory ? "Đã tạo lại đúng thư mục và quyền đã ghi nhận. Tiếp tục khôi phục thư mục con rồi tệp; không cài lại ứng dụng." : "Đã khôi phục nội dung và thời gian tệp, đọc lại hash khớp. Không khôi phục ứng dụng đã gỡ."; }
        catch (OperationCanceledException) { UninstallStatus = "Đã dừng khôi phục; nếu đã tạo tệp một phần, giữ nguyên để kiểm tra. Bản sao mã hóa còn nguyên; không tự ghi đè hoặc chạy lại."; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException) { UninstallStatus = "Không khôi phục/hoặc chưa xác minh: tệp có thể đã tồn tại, thư mục đổi hoặc bản sao lỗi. Không ghi đè; giữ bản sao và xem Lịch sử."; }
        finally { _active = null; _scan = null; _uninstallScanning = false; SetBusy(false); }
        await LoadHistoryAsync(); await RefreshFileBackupsAsync(); UninstallNotify();
    }
    private IReadOnlyList<InstalledApplication> _uninstallPage = [];
    private string _uninstallSource = "Tất cả", _uninstallSort = "Tên A–Z";
    private int _uninstallPageNumber, _uninstallMatches, _uninstallQueryGeneration;
    private CancellationTokenSource? _uninstallQueryCancellation;
    public string UninstallSearch { get => _uninstallSearch; set { if (_uninstallSearch == value) { return; } _uninstallSearch = value; Changed(); QueueUninstallQuery(); } }
    public string UninstallSource { get => _uninstallSource; set { if (_uninstallSource == value) { return; } _uninstallSource = value; Changed(); QueueUninstallQuery(); } }
    public string UninstallSort { get => _uninstallSort; set { if (_uninstallSort == value) { return; } _uninstallSort = value; Changed(); QueueUninstallQuery(); } }
    public IReadOnlyList<InstalledApplication> UninstallApps => _uninstallPage;
    public bool UninstallInventoryBusy { get; private set; }
    public bool UninstallQueryBusy { get; private set; }
    public string UninstallPageSummary => UninstallQueryBusy ? "Đang tìm trong toàn bộ danh sách…" : $"{_uninstallMatches:N0} mục · trang {_uninstallPageNumber + 1:N0}/{Math.Max(1, (_uninstallMatches + 199) / 200):N0}";
    public bool CanUninstallPrevious => !UninstallQueryBusy && _uninstallPageNumber > 0;
    public bool CanUninstallNext => !UninstallQueryBusy && (_uninstallPageNumber + 1) * 200 < _uninstallMatches;
    private void QueueUninstallQuery() { _uninstallPageNumber = 0; _ = QueryUninstallAppsAsync(debounce: true); }
    internal async Task QueryUninstallAppsAsync(bool debounce = false)
    {
        if (_lifetime.IsCancellationRequested) { return; }
        _uninstallQueryCancellation?.Cancel();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _uninstallQueryCancellation = stop; var token = stop.Token;
        var generation = ++_uninstallQueryGeneration;
        var apps = _uninstallApps; var search = _uninstallSearch; var source = _uninstallSource; var sort = _uninstallSort; var page = _uninstallPageNumber;
        UninstallQueryBusy = true; UninstallQueryNotify();
        try
        {
            if (debounce) { await Task.Delay(150, token); }
            if (generation != _uninstallQueryGeneration) { return; }
            var result = await Task.Run(() => QueryApplications(apps, search, source, sort, page, token), token);
            if (generation != _uninstallQueryGeneration || _lifetime.IsCancellationRequested) { return; }
            _uninstallPage = result.Page; _uninstallMatches = result.Count;
        }
        catch (OperationCanceledException) { /* Retired view/query must not publish stale data. */ }
        finally
        {
            if (ReferenceEquals(_uninstallQueryCancellation, stop)) { _uninstallQueryCancellation = null; }
            if (generation == _uninstallQueryGeneration) { UninstallQueryBusy = false; UninstallQueryNotify(); }
        }
    }
    internal static (InstalledApplication[] Page, int Count) QueryApplications(IReadOnlyList<InstalledApplication> apps, string search, string source, string sort, int page, CancellationToken token)
    {
        var matches = new List<InstalledApplication>();
        foreach (var app in apps)
        {
            token.ThrowIfCancellationRequested();
            var component = app.Store is { } package && !UninstallStore.CanRemove(package);
            if ((source == "Thành phần hệ thống" ? component : !component && (source == "Tất cả" || UninstallStore.IsStore(app) == (source == "Microsoft Store"))) &&
                (string.IsNullOrWhiteSpace(search) || (app.Name + " " + app.Publisher).Contains(search, StringComparison.OrdinalIgnoreCase))) { matches.Add(app); }
        }
        var comparer = StringComparer.CurrentCultureIgnoreCase;
        try
        {
            matches.Sort((a, b) => { token.ThrowIfCancellationRequested(); var n = sort == "Nhà phát hành" ? comparer.Compare(a.Publisher, b.Publisher) : comparer.Compare(a.Name, b.Name); if (n == 0) { n = StringComparer.Ordinal.Compare(a.EntryId, b.EntryId); } return sort == "Tên Z–A" ? -n : n; });
        }
        catch (InvalidOperationException error) when (error.InnerException is OperationCanceledException) { throw new OperationCanceledException(token); }
        token.ThrowIfCancellationRequested();
        return (matches.Skip(Math.Max(0, page) * 200).Take(200).ToArray(), matches.Count);
    }
    internal async Task MoveUninstallPageAsync(int offset)
    {
        if (offset < 0 ? !CanUninstallPrevious : !CanUninstallNext) { return; }
        _uninstallPageNumber += Math.Sign(offset); await QueryUninstallAppsAsync();
    }
    private void UninstallQueryNotify()
    { foreach (var name in new[] { nameof(UninstallApps), nameof(UninstallQueryBusy), nameof(UninstallPageSummary), nameof(CanUninstallPrevious), nameof(CanUninstallNext) }) { Changed(name); } }
    public bool UninstallHasBaseline => _uninstallBaseline is not null;
    public IReadOnlyList<MaintenanceHistoryEntry> UninstallRecentHistory => History.Where(row => row.Action.StartsWith("Ứng dụng ·", StringComparison.Ordinal)).Take(12).ToArray();
    public bool UninstallVerifiedAbsent => _uninstallReview is { RegistrationMissing: true, CoverageComplete: true };
    public bool UninstallStoreReview => _uninstallBaseline?.App.Store is not null;
    public string UninstallWorkflowName => _uninstallBaseline?.App.Name ?? "Kiểm tra sau gỡ";
    public IReadOnlyList<StorageEntry> UninstallFilePage { get; private set; } = [];
    private int _uninstallFilePageNumber, _uninstallFileQueryGeneration, _uninstallFileMatches;
    private string _uninstallResidueSearch = "", _uninstallResidueFilter = "All";
    private IReadOnlyList<StorageEntry>? _uninstallFileQuerySource;
    private int[]? _uninstallFileOrdinals;
    private string _uninstallFileQuerySearch = "", _uninstallFileQueryFilter = "";
    private CancellationTokenSource? _uninstallFileQueryCancellation;
    public string UninstallResidueSearch { get => _uninstallResidueSearch; set { if (_uninstallResidueSearch == value) { return; } _uninstallResidueSearch = value; Changed(); QueueUninstallFileQuery(); } }
    public string UninstallResidueFilter { get => _uninstallResidueFilter; set { var filter = UninstallEvidenceIndex.QueryFilter(value); if (_uninstallResidueFilter == filter) { return; } _uninstallResidueFilter = filter; Changed(); QueueUninstallFileQuery(); } }
    private void QueueUninstallFileQuery() { _ = LoadUninstallFilePageAsync(reset: true, debounce: true); }
    public bool UninstallFilePageBusy { get; private set; }
    private int UninstallFileMatches => ReferenceEquals(_uninstallFileQuerySource, UninstallFiles) ? _uninstallFileMatches : UninstallFiles.Count;
    public int UninstallFilePages => Math.Max(1, (UninstallFileMatches + 99) / 100);
    public string UninstallFilePageInput { get; set; } = "1";
    public string UninstallFilePageSummary => UninstallFilePageBusy ? "Đang lọc toàn bộ phần dư…" : $"{UninstallFileMatches:N0}/{UninstallFiles.Count:N0} tệp · trang {_uninstallFilePageNumber + 1:N0}/{UninstallFilePages:N0}";
    public bool CanUninstallFilePrevious => CanManage && !UninstallFilePageBusy && _uninstallFilePageNumber > 0;
    public bool CanUninstallFileNext => CanManage && !UninstallFilePageBusy && (_uninstallFilePageNumber + 1) * 100 < UninstallFileMatches;
    public bool CanEditUninstallResidues => CanManage && !UninstallFilePageBusy;
    internal async Task JumpUninstallFilePageAsync()
    {
        if (!CanEditUninstallResidues || !int.TryParse(UninstallFilePageInput, out var page) || page < 1 || page > UninstallFilePages) { UninstallFilePageInput = (_uninstallFilePageNumber + 1).ToString(System.Globalization.CultureInfo.InvariantCulture); Changed(nameof(UninstallFilePageInput)); return; }
        await LoadUninstallFilePageAsync(jump: page - 1);
    }
    internal async Task RefreshUninstallResidueSelectionAsync()
    {
        NotifyUninstallFileSelection();
        if (_uninstallResidueFilter == "Selected") { _uninstallFileQuerySource = null; await LoadUninstallFilePageAsync(reset: true); }
        else { BuildUninstallFileTree(); }
    }
    internal async Task LoadUninstallFilePageAsync(int offset = 0, bool reset = false, bool debounce = false, int? jump = null)
    {
        if (_lifetime.IsCancellationRequested) { return; }
        if (offset < 0 && !CanUninstallFilePrevious || offset > 0 && !CanUninstallFileNext) { return; }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var retired = Interlocked.Exchange(ref _uninstallFileQueryCancellation, stop);
        try { retired?.Cancel(); } catch (ObjectDisposedException) { /* The previous query has already retired. */ }
        var token = stop.Token;
        var generation = ++_uninstallFileQueryGeneration;
        var source = UninstallFiles; var search = _uninstallResidueSearch.Trim(); var filter = _uninstallResidueFilter;
        var page = reset ? 0 : jump ?? _uninstallFilePageNumber + Math.Sign(offset);
        var cached = ReferenceEquals(_uninstallFileQuerySource, source) && search == _uninstallFileQuerySearch && filter == _uninstallFileQueryFilter ? _uninstallFileOrdinals : null;
        UninstallFilePageBusy = true; NotifyUninstallFileQuery();
        try
        {
            if (debounce) { await Task.Delay(150, token); }
            var result = await Task.Run(() =>
            {
                if (source is UninstallEvidenceIndex index)
                {
                    index.EnableBulkSelection();
                    var positions = search.Length == 0 && filter == "All" ? null : cached ?? index.QueryOrdinals(search, filter, token);
                    var count = positions?.Length ?? source.Count; var selectedPage = Math.Clamp(page, 0, Math.Max(0, (count - 1) / 100));
                    return (Rows: positions is null ? index.ReadPage(selectedPage * 100, 100, token) : index.ReadQueryPage(positions, selectedPage * 100, 100, token), Count: count, Positions: positions, Page: selectedPage);
                }
                var matches = source.Where(row => UninstallEvidenceIndex.MatchesQuery(row.Path, row.CanSelect, row.Selected, search, filter)).ToArray();
                token.ThrowIfCancellationRequested(); var fixturePage = Math.Clamp(page, 0, Math.Max(0, (matches.Length - 1) / 100));
                return (Rows: matches.Skip(fixturePage * 100).Take(100).ToArray(), Count: matches.Length, Positions: (int[]?)null, Page: fixturePage);
            }, token);
            if (generation != _uninstallFileQueryGeneration || !ReferenceEquals(source, UninstallFiles) || _lifetime.IsCancellationRequested) { return; }
            _uninstallFilePageNumber = result.Page; _uninstallFileMatches = result.Count; _uninstallFileOrdinals = result.Positions;
            _uninstallFileQuerySource = source; _uninstallFileQuerySearch = search; _uninstallFileQueryFilter = filter;
            UninstallFilePage = result.Rows; BuildUninstallFileTree();
            UninstallFilePageInput = (_uninstallFilePageNumber + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or System.Security.SecurityException)
        {
            if (generation == _uninstallFileQueryGeneration && ReferenceEquals(source, UninstallFiles))
            { UninstallFilePage = []; UninstallFileTree = []; _uninstallReview = null; UninstallStatus = "Không đọc được chỉ mục đối chiếu. Giữ nguyên dữ liệu; quét lại trước khi dọn."; Changed(nameof(UninstallFileTree)); UninstallNotify(); }
        }
        finally
        {
            Interlocked.CompareExchange(ref _uninstallFileQueryCancellation, null, stop);
            if (generation == _uninstallFileQueryGeneration) { UninstallFilePageBusy = false; NotifyUninstallFileQuery(); }
        }
    }
    private void NotifyUninstallFileQuery()
    {
        foreach (var name in new[] { nameof(UninstallFilePage), nameof(UninstallFilePageSummary), nameof(UninstallFilePageBusy), nameof(CanUninstallFilePrevious), nameof(CanUninstallFileNext), nameof(CanEditUninstallResidues), nameof(CanUninstallSelectedFiles), nameof(UninstallFilePageInput), nameof(UninstallFilePages), nameof(UninstallFilesEmpty) }) { Changed(name); }
    }
    public InstalledApplication? UninstallSelected
    {
        get => _uninstallSelected;
        set { if (_busy || value is null || ReferenceEquals(_uninstallSelected, value)) { return; } _uninstallSelected = value; _uninstallDataRoots = []; _uninstallExplicitRoots = []; Changed(); Changed(nameof(UninstallDataScope)); UninstallNotify(); _ = DiscoverUninstallDataRootsAsync(value); }
    }
    public string UninstallStatus { get; private set; } = "Chọn ứng dụng → xem trước → xác nhận gỡ → kiểm tra phần dư.";
    public string UninstallTrackedName => _uninstallBaseline is { } tracked ? "Đang theo dõi: " + tracked.App.Name : "Chưa ghi nhận ứng dụng để kiểm tra sau gỡ";
    public string UninstallScope => _uninstallBaseline is { App.Store: { } } storeBaseline ? storeBaseline.App.Name + " · " + storeBaseline.App.Version + "\n" + storeBaseline.ScopeNote + "\n" + storeBaseline.App.Store.FullName : _uninstallBaseline is { } b ? $"Đang theo dõi: {b.App.Name} · {b.App.Version}\n{b.ScopeNote}\nNguồn: {b.App.Source} · {b.App.EntryId}\nInstallLocation: {(b.App.InstallLocation.Length == 0 ? "chưa cung cấp" : b.App.InstallLocation)}\nGhi nhận lúc {b.At.ToLocalTime():HH:mm:ss}; có thể mở lại để đối chiếu. Mở trình gỡ cần bản ghi trong 30 phút; dọn tệp cần kiểm tra sau gỡ mới trong 5 phút. Đã ghi nhận: {b.Before?.FileCount.ToString("N0", System.Globalization.CultureInfo.CurrentCulture) ?? "chưa đọc"} tệp. {(b.Before?.Files is UninstallEvidenceIndex ? "Chỉ mục đầy đủ tệp đã đọc, không lấy mẫu theo dung lượng; tự tiếp tục qua các lượt quét. Chỉ mục tối đa 512 MiB; đạt hạn mức/thiếu đĩa sẽ dừng và không nhận là hoàn tất." : "Bản ghi mẫu cũ; ghi nhận lại để đối chiếu đầy đủ.")} Có thể hủy; vùng thiếu quyền/liên kết được báo riêng. Thư mục dữ liệu được chủ máy chọn: {string.Join("; ", b.DataRoots)}. Có thể gồm thiết lập và dữ liệu cá nhân; chỉ dọn sau xác nhận và sao lưu.\nNguồn Registry giới hạn / thiếu quyền (tối đa 32 ví dụ):\n{string.Join('\n', b.Registrations.Where(r => r.DeepKey.Length == 0).Select(r => r.Key).Take(32))}" : "Chưa có bản ghi nhận trước gỡ; không suy đoán thư mục từ tên ứng dụng.";
    public string UninstallSelectedDetails => UninstallSelected is { } a ? $"{a.Name} · {a.Version}\n{a.Publisher} · {a.Source}\nInstallLocation: {(a.InstallLocation.Length == 0 ? "chưa cung cấp" : a.InstallLocation)}" + (a.Store is { } p ? "\nMã gói: " + p.FullName + "\nNhà phát hành gói: " + p.Publisher + "\n" + (UninstallStore.CanRemove(p) ? "Gỡ đúng gói cho người dùng hiện tại. Dữ liệu ứng dụng có thể bị xóa; không cam kết hoàn tác." : "Gói hệ thống, thành phần dùng chung hoặc Windows không cho gỡ. Giữ lại để Windows hoạt động ổn định.") : "") : "Chọn ứng dụng để xem nguồn cài đặt.";
    public IReadOnlyList<StorageEntry> UninstallFiles => _uninstallReview?.Files ?? [];
    public IReadOnlyList<StorageEntry> UninstallFolders => _uninstallReview?.After?.Directories ?? [];
    public IReadOnlyList<RegistryResidue> UninstallRegistry => _uninstallReview?.Registrations ?? [];
    public bool CanUninstallRegistry => DateTimeOffset.UtcNow - _uninstallReviewedAt <= TimeSpan.FromMinutes(5) && CanManage && _journalAvailable && UninstallRegistry.Any(row => row.Selected && row.Eligible);
    public string UninstallReviewLabel => _uninstallBaseline is { } baseline ? "Kiểm tra phần dư · " + baseline.App.Name : "Kiểm tra sau gỡ";
    public bool CanRestoreUninstallRegistry => CanManage && _journalAvailable && UninstallRegistryRestore is not null;
    private DeepRegistryReceipt? _uninstallRecovery;
    private IReadOnlyList<DeepRegistryReceipt> _uninstallRecoveries = [];
    private RegistryUndo? _uninstallLegacyRecovery;
    public IReadOnlyList<DeepRegistryReceipt> UninstallRecoveries => _uninstallRecoveries;
    public string UninstallRegistryBackupStatus { get; private set; } = "Chưa tải danh sách bản khôi phục Registry.";
    internal async Task RefreshUninstallRegistryBackupsAsync(string? ledger = null)
    {
        try
        {
            var rows = await Task.Run(() =>
            {
                var root = ledger ?? MaintenanceJournal.DefaultRoot;
                return (Deep: DeepRegistry.Recoveries(root), Legacy: Nexalyt.Desktop.UninstallRegistry.RestoreReceipt(
                    MaintenanceJournal.ReadRecoveryRecords(root, "Ứng dụng · dọn đăng ký App Paths")));
            });
            _uninstallRecoveries = rows.Deep; _uninstallLegacyRecovery = rows.Legacy;
            UninstallRegistryBackupStatus = rows.Deep.Count > 0 || rows.Legacy is not null ? "Đã đọc danh mục khôi phục Registry độc lập với lịch sử gần đây." : "Chưa có bản khôi phục Registry.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or System.Security.SecurityException or ArgumentException)
        {
            _uninstallRecoveries = []; _uninstallLegacyRecovery = null;
            UninstallRegistryBackupStatus = "Không đọc đủ danh mục khôi phục Registry. Giữ nguyên hồ sơ; tải lại Lịch sử để kiểm tra.";
        }
        Changed(nameof(UninstallRegistryBackupStatus)); Changed(nameof(UninstallRecoveries)); Changed(nameof(UninstallRecovery)); Changed(nameof(UninstallRegistryRestore)); Changed(nameof(CanRestoreUninstallRegistry));
    }
    public DeepRegistryReceipt? UninstallRecovery
    {
        get { var rows = UninstallRecoveries; return _uninstallRecovery is { } selected && rows.Contains(selected) ? selected : rows.Count > 0 ? rows[0] : null; }
        set { if (_uninstallRecovery == value) { return; } _uninstallRecovery = value; Changed(); Changed(nameof(UninstallRegistryRestore)); Changed(nameof(CanRestoreUninstallRegistry)); }
    }
    public RegistryUndo? UninstallRegistryRestore
    {
        get
        {
            var deep = UninstallRecovery;
            return deep is null ? _uninstallLegacyRecovery : new RegistryUndo(deep.Hive + " · " + deep.KeyPath + " · " + deep.ValueName, deep.View, deep.Value, deep.Kind, deep.Before, deep.After) { Deep = deep };
        }
    }
    public string UninstallRegistryCoverage => _uninstallBaseline?.App.Store is not null ? "Windows quản lý đăng ký gói Store; không quét hoặc xóa tay Registry của gói." : _uninstallBaseline is { } b ? $"Registry trước gỡ: {b.Registrations.Count(r => r.DeepKey.Length > 0):N0} giá trị tham chiếu · {b.Registrations.Count(r => r.DeepKey.Length == 0):N0} ghi nhận giới hạn/thiếu quyền. HKCU/HKLM 32/64-bit trong phạm vi hỗ trợ; không phải toàn bộ Registry. Xem từng mục bên dưới." : "Chưa ghi nhận nguồn Registry trước gỡ.";
    public string UninstallEvidence => _uninstallBaseline?.App.Store is not null && _uninstallReview is { } storeReview ? storeReview.Summary : _uninstallReview is { } r ? $"{r.Summary}\n{(r.After is null ? "Thư mục không còn quan sát được hoặc không có nguồn hợp lệ; không báo là đã sạch." : $"{r.After.FileCount:N0} tệp / {MaintenanceInspection.Size(r.After.Bytes)} logic quan sát · bỏ qua {r.After.Skipped:N0} · {(r.After.Partial ? "một phần" : "hết phạm vi")}\n{string.Join('\n', r.After.Gaps)}")}\nRegistry: HKCU/HKLM 32/64-bit · App Paths và nhánh ứng dụng Software được hỗ trợ. {UninstallRegistryCoverage} Đối chiếu trực tiếp InstallLocation, không xóa theo tên gần giống. Mục báo giới hạn/thiếu quyền giữ trạng thái chưa xác minh. Không dùng dung lượng quan sát làm dung lượng thu hồi." : "Chưa kiểm tra sau gỡ. Kết quả của trình gỡ bên ngoài chưa được xác minh.";
    public bool CanUninstallPrepare => CanManage && _journalAvailable && UninstallSelected is { RealEntry: true } app && (!UninstallStore.IsStore(app) || app.Store is { } package && UninstallStore.CanRemove(package));
    public bool CanUninstallOpen => CanManage && _journalAvailable && _uninstallBaseline is { } baseline && UninstallSelected is { } app && UninstallAnalysis.SameEntry(app, baseline.App) && DateTimeOffset.UtcNow - baseline.At <= TimeSpan.FromMinutes(30);
    public bool CanUninstallReview => CanManage && _uninstallBaseline is not null;
    public bool CanUninstallDelete => DateTimeOffset.UtcNow - _uninstallReviewedAt <= TimeSpan.FromMinutes(5) && CanManage && _journalAvailable && _uninstallReview is { RegistrationMissing: true, CoverageComplete: true, ExclusiveScope: true } && (UninstallFiles is UninstallEvidenceIndex index ? index.HasRemovable : UninstallFiles.Any(f => f.CanSelect));
    public bool CanUninstallCancel => _uninstallScanning && _scan is { IsCancellationRequested: false };
    public bool CanUninstallSelectedFiles => CanUninstallDelete && !UninstallFilePageBusy && (UninstallFiles is UninstallEvidenceIndex index ? index.SelectionCount > 0 : UninstallFiles.Any(f => f.Selected && f.CanSelect));
    public string UninstallSelectedFileSummary => $"{(UninstallFiles is UninstallEvidenceIndex index ? index.SelectionCount : UninstallFiles.Count(f => f.Selected && f.CanSelect)):N0} tệp đã chọn · có sao lưu trước khi dọn";
    internal void NotifyUninstallFileSelection() { Changed(nameof(CanUninstallSelectedFiles)); Changed(nameof(UninstallSelectedFileSummary)); }
    private void UninstallNotify()
    {
        Changed(nameof(CanEditUninstallResidues));
        ReleaseUninstallReviewIndexes(all: _lifetime.IsCancellationRequested);
        Changed(nameof(UninstallHasBaseline)); Changed(nameof(UninstallWorkflowName)); Changed(nameof(UninstallRecentHistory)); NotifyUninstallFileSelection();
        foreach (var name in new[] { nameof(CanRestoreUninstallFile), nameof(UninstallRecoveries), nameof(UninstallRecovery), nameof(UninstallStatus), nameof(UninstallScope), nameof(UninstallTrackedName), nameof(UninstallReviewLabel), nameof(UninstallSelectedDetails), nameof(UninstallFiles), nameof(UninstallFolders), nameof(UninstallRegistry), nameof(UninstallEvidence), nameof(UninstallRegistryCoverage), nameof(CanUninstallFilePrevious), nameof(CanUninstallFileNext), nameof(CanUninstallSelectedFiles), nameof(UninstallRegistryTree), nameof(UninstallRegistryEmpty), nameof(UninstallFilesEmpty), nameof(UninstallReviewExpired), nameof(UninstallReviewNotice), nameof(CanUninstallPrepare), nameof(CanUninstallOpen), nameof(CanUninstallReview), nameof(CanUninstallDelete), nameof(CanUninstallCancel), nameof(CanUninstallRegistry), nameof(CanRestoreUninstallRegistry) }) { Changed(name); }
    }
    private static async Task<IReadOnlyList<InstalledApplication>> UninstallInventoryAsync()
    {
        var win32 = StartupManager.Applications(true);
        var store = await UninstallStore.InventoryAsync().ConfigureAwait(false);
        return win32.Concat(store).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
    internal async Task ReadUninstallAppsAsync(bool preserveOutcome = false)
    {
        if (!CanManage) { return; }
        UninstallInventoryBusy = true; Changed(nameof(UninstallInventoryBusy));
        SetBusy(true);
        try
        {
            var work = Task.Run(UninstallInventoryAsync); _active = work; _uninstallApps = await work;
            if (_uninstallSelected is { } selected) { _uninstallSelected = MatchUninstallEntry(_uninstallApps, selected.EntryId); }
            var resumeNote = "";
            if (_uninstallBaseline is null)
            {
                try { _uninstallBaseline = await Task.Run(() => UninstallCheckpoints.Load(MaintenanceJournal.DefaultRoot)); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or CryptographicException or System.Text.Json.JsonException or FormatException or ArgumentException)
                { resumeNote = "Không tải được bản ghi trước gỡ; cần ghi nhận lại. Danh sách ứng dụng vẫn xem được. "; }
            }
            if (!preserveOutcome) { UninstallStatus = resumeNote + (!UninstallAnalysis.Complete(_uninstallApps) ? "Có nguồn chưa đọc đủ; xem Chi tiết. " : "") + $"{_uninstallApps.Count(a => a.RealEntry && !UninstallStore.IsStore(a)):N0} Desktop · {_uninstallApps.Count(a => a.Store is { } p && UninstallStore.CanRemove(p)):N0} Store · thành phần hệ thống trong bộ lọc riêng."; }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { UninstallStatus = "Không đọc đủ ứng dụng; không coi lỗi là danh sách rỗng."; }
        finally { _active = null; SetBusy(false); ApplyRequestedUninstallSelection(); _requestedUninstallEntry = null; _uninstallPageNumber = 0; await QueryUninstallAppsAsync(); Changed(nameof(UninstallSelected)); await RefreshFileBackupsAsync(); UninstallInventoryBusy = false; Changed(nameof(UninstallInventoryBusy)); UninstallNotify(); }
    }
    internal async Task PrepareUninstallAsync()
    {
        if (!CanUninstallPrepare || UninstallSelected is not { } app) { return; }
        var progress = UninstallProgress();
        var registryProgress = UninstallRegistryProgress();
        _uninstallDataRoots = SelectedUninstallRoots;
        try { _ = UninstallAnalysis.EvidenceRoots(app, _uninstallDataRoots); }
        catch (IOException) { UninstallStatus = "Phạm vi dữ liệu trùng/chồng lặp, thuộc vùng bảo vệ hoặc vượt 8 thư mục. Bỏ chọn mục không phù hợp trước khi gỡ."; UninstallNotify(); return; }
        await UninstallWorkAsync(async token =>
        {
            var apps = await UninstallInventoryAsync().ConfigureAwait(false);
            var baseline = await UninstallAnalysis.PrepareAsync(app, apps, token, progress, _uninstallDataRoots, registryProgress).ConfigureAwait(false);
            return (baseline, (UninstallReview?)null);
        }, prepare: true);
    }
    internal async Task ReviewUninstallAsync()
    {
        if (!CanUninstallReview || _uninstallBaseline is not { } baseline) { return; }
        var progress = UninstallProgress();
        await UninstallWorkAsync(async token => (baseline, (UninstallReview?)await UninstallAnalysis.ReviewAsync(baseline, await UninstallInventoryAsync().ConfigureAwait(false), token, progress).ConfigureAwait(false)), prepare: false);
    }
    private Progress<StorageScanProgress> UninstallProgress() => new(p =>
    {
        if (!_uninstallScanning) { return; }
        UninstallStatus = $"Đang kiểm kê · {p.Files:N0} tệp · {MaintenanceInspection.Size(p.Bytes)} · {p.Skipped:N0} mục bỏ qua · {p.Elapsed.TotalSeconds:0}s. Có thể dừng; chưa gỡ hoặc xóa tệp.";
        Changed(nameof(UninstallStatus));
    });
    private Progress<string> UninstallRegistryProgress() => new(text =>
    { if (_uninstallScanning) { UninstallStatus = text; Changed(nameof(UninstallStatus)); } });
    private async Task UninstallWorkAsync(Func<CancellationToken, Task<(UninstallBaseline, UninstallReview?)>> action, bool prepare)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _scan = stop; _uninstallScanning = true; SetBusy(true); UninstallNotify();
        try
        {
            var work = Task.Run(async () =>
            {
                var result = await action(stop.Token).ConfigureAwait(false);
                if (prepare) { stop.Token.ThrowIfCancellationRequested(); result = (UninstallCheckpoints.Save(result.Item1, MaintenanceJournal.DefaultRoot), result.Item2); }
                return result;
            }); _active = work; var (baseline, review) = await work;
            _uninstallBaseline = baseline; _uninstallReview = review; _uninstallReviewedAt = DateTimeOffset.UtcNow;
            UninstallStatus = prepare ? "Đã ghi nhận trước gỡ. Xem trước trình gỡ của ứng dụng để tiếp tục." : review!.Summary;
            if (!prepare && _journalAvailable)
            {
                var record = Task.Run(() => RecordUninstall("Observed", review!.Summary)); _active = record; await record;
            }
        }
        catch (OperationCanceledException) { UninstallStatus = "Đã hủy kiểm tra; không có thao tác gỡ hoặc xóa. Kết quả mới chưa được chấp nhận."; _uninstallReview = null; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or CryptographicException or OverflowException)
        {
            UninstallStatus = error is StorageIndexLimitException || error.Message.StartsWith("UninstallEvidenceDiskReserve", StringComparison.Ordinal) || error.Message.StartsWith("UninstallEvidenceStoreQuota", StringComparison.Ordinal)
                ? "Đã dừng vì hạn mức dữ liệu đối chiếu hoặc dung lượng đĩa dự phòng. Không nhận kết quả thiếu là hoàn tất; giữ nguyên tệp ứng dụng và bản ghi hiện có."
                : "Chưa xác minh ứng dụng/phần dư hoặc lịch sử. Đã dừng; ghi nhận lại trước khi tiếp tục.";
            _uninstallReview = null; if (prepare) { _uninstallBaseline = null; }
        }
        finally { _active = null; _scan = null; _uninstallScanning = false; SetBusy(false); UninstallNotify(); }
    }
    private void RecordUninstall(string state, string details)
    {
        using var journal = new MaintenanceJournal(MaintenanceJournal.DefaultRoot, Guid.NewGuid(), "Ứng dụng · đối chiếu sau gỡ", StartupManager.Hash(details));
        journal.Append(state, (_uninstallBaseline?.App.Name ?? "Ứng dụng") + " · " + details + " Không hứa Undo cho trình gỡ bên ngoài.");
    }
    internal async Task<UninstallLaunch.Plan?> PreviewUninstallLaunchAsync(Func<InstalledApplication, UninstallLaunch.Plan>? preview = null)
    {
        if (!CanUninstallOpen || UninstallSelected is not { } app) { return null; }
        SetBusy(true);
        try
        {
            var work = Task.Run(() => (preview ?? UninstallLaunch.Preview)(app)); _active = work; return await work;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or NotSupportedException or CryptographicException or System.ComponentModel.Win32Exception or TimeoutException or InvalidOperationException)
        { UninstallStatus = "Chưa có trình gỡ tương tác hợp lệ hoặc nguồn đã đổi. Không chạy lệnh và không chuyển sang Windows Settings."; return null; }
        finally { _active = null; SetBusy(false); UninstallNotify(); }
    }
    internal async Task ExecuteUninstallLaunchAsync(UninstallLaunch.Plan plan)
    {
        if (!CanUninstallOpen || UninstallSelected is not { } app || !UninstallAnalysis.SameEntry(app, plan.Registration.App)) { return; }
        SetBusy(true); UninstallStatus = UninstallStore.IsStore(app) ? "Windows đang gỡ gói Store đã xác nhận. Chờ hoàn tất; không cưỡng bức dừng hoặc tự thử lại." : "Đang chờ trình gỡ của ứng dụng. Hoàn tất hoặc hủy trong cửa sổ của nhà cung cấp; Nexalyt không cưỡng bức đóng."; UninstallNotify();
        try
        {
            var work = Task.Run(() => UninstallLaunch.RunAsync(plan)); _active = work; var code = await work;
            UninstallStatus = UninstallLaunch.ExitSummary(plan.Registration, code);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or System.ComponentModel.Win32Exception or InvalidOperationException or CryptographicException or ArgumentException or NotSupportedException or TimeoutException)
        { UninstallStatus = "Không bắt đầu hoặc chưa xác minh được việc gỡ. Có thể quyền bị từ chối, bản cài/nguồn đã đổi hoặc nhật ký không hợp lệ. Không tự chạy lại; kiểm tra sau gỡ nếu trình gỡ đã mở."; }
        finally { UninstallLaunchOutcome = UninstallStatus; Changed(nameof(UninstallLaunchOutcome)); _active = null; SetBusy(false); UninstallNotify(); }
    }
    internal void CancelUninstall() { if (_uninstallScanning) { CancelScan(); UninstallNotify(); } }
    internal async Task<CleanerPlan?> PreviewUninstallAsync()
    {
        if (!CanUninstallDelete || _uninstallBaseline is not { } baseline) { return null; }
        var selected = (UninstallFiles is UninstallEvidenceIndex index ? index.Selected : UninstallFiles).Where(f => f.Selected && f.CanSelect).Take(41).ToArray();
        if (selected.Length is 0 or > 40) { UninstallStatus = "Chọn 1–40 tệp bạn nhận biết. Không xóa thư mục/Registry hoặc tự chọn tất cả phần dư."; UninstallNotify(); return null; }
        SetBusy(true);
        try
        {
            var work = Task.Run(async () =>
            {
                var apps = StartupManager.Applications(true);
                if (!UninstallAnalysis.ConfirmedAbsent(baseline.App, apps) || !UninstallAnalysis.Exclusive(baseline.App, apps, baseline.DataRoots) || DateTimeOffset.UtcNow - _uninstallReviewedAt > TimeSpan.FromMinutes(5)) { throw new IOException("UninstallEvidenceChanged"); }
                var preview = SafeCleaner.Preview(selected.Select(f => new MaintenanceFile(DeepStorage.Group(Path.GetDirectoryName(f.Path)!), Path.GetFileName(f.Path), f.Bytes, f.Modified)), false, residueScope: baseline);
                if (UninstallFileHelper.NeedsAdministrator(selected)) { return await UninstallFileHelper.PreviewAsync(baseline, selected).ConfigureAwait(false); }
                if (preview.Targets.Any(t => t.Facts.Length > UninstallFileRecovery.MaximumFileBytes) || preview.Targets.Sum(t => t.Facts.Length) > UninstallFileRecovery.MaximumPlanBytes) { throw new IOException("FileBackupBudgetExceeded"); }
                return new CleanerPlan(preview.Targets, preview.Skipped, false, recoverFiles: true, residueScope: baseline);
            }); _active = work; return await work;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or System.ComponentModel.Win32Exception or OperationCanceledException) { UninstallStatus = "Chưa xác nhận được quyền hoặc bằng chứng đã đổi. Giữ dữ liệu; kiểm tra sau gỡ và xem trước lại."; return null; }
        finally { _active = null; SetBusy(false); UninstallNotify(); }
    }
    internal async Task ExecuteUninstallCleanupAsync(CleanerPlan plan)
    {
        if (!CanUninstallDelete || _uninstallBaseline is not { } baseline) { return; }
        SetBusy(true);
        try
        {
            var work = Task.Run(() => { var apps = StartupManager.Applications(true); return UninstallAnalysis.ConfirmedAbsent(baseline.App, apps) && UninstallAnalysis.Exclusive(baseline.App, apps, baseline.DataRoots) && DateTimeOffset.UtcNow - _uninstallReviewedAt <= TimeSpan.FromMinutes(5); }); _active = work;
            if (!await work) { UninstallStatus = "Ứng dụng/nguồn đã đổi sau xác nhận; không xóa. Kiểm tra lại."; return; }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { UninstallStatus = "Không kiểm tra lại được nguồn ứng dụng; không xóa."; _uninstallReview = null; UninstallNotify(); return; }
        finally { _active = null; SetBusy(false); UninstallNotify(); }
        try
        {
            if (plan.Administrative)
            {
                SetBusy(true);
                try { var work = UninstallFileHelper.ExecuteAsync(plan, baseline); _active = work; var result = await work; UninstallStatus = result.Summary; }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or OperationCanceledException) { UninstallStatus = "Chưa xác minh tác vụ quản trị. Đọc lại trạng thái và Lịch sử; bản sao được giữ nếu đã tạo."; }
                finally { _active = null; SetBusy(false); await LoadHistoryAsync(); }
            }
            else { await ExecuteAsync(plan); UninstallStatus = Status + " Kiểm tra sau gỡ lại trước khi dọn tiếp."; }
        }
        finally { _uninstallReview = null; await RefreshFileBackupsAsync(); UninstallNotify(); }
    }
    internal RegistryResidue? SelectedUninstallRegistry()
    {
        var rows = UninstallRegistry.Where(r => r.Selected && r.Eligible).Take(2).ToArray();
        if (!CanUninstallRegistry || rows.Length != 1) { UninstallStatus = "Chọn đúng một giá trị Registry đủ bằng chứng để xem trước; không có dọn Registry hàng loạt."; UninstallNotify(); return null; }
        return rows[0];
    }
    internal async Task ChangeUninstallRegistryAsync(RegistryResidue? selected, RegistryUndo? restore)
    {
        if (!CanManage || !_journalAvailable || selected is null && restore is null) { return; }
        var baseline = _uninstallBaseline; SetBusy(true);
        try
        {
            Task<MaintenanceHistoryEntry> work; DeepRegistryReceipt? transition = restore?.Deep;
            if (restore?.Deep is { } recovery)
            { work = RegistryMaintenanceHelper.RunAsync(recovery, true); }
            else if (selected?.Registration.DeepKey is { Length: > 0 } && baseline is not null)
            {
                var prepare = Task.Run(() =>
                {
                    var apps = StartupManager.Applications(true);
                    if (!selected.Eligible || !UninstallRegistry.Contains(selected) || !UninstallAnalysis.ConfirmedAbsent(baseline.App, apps) || !UninstallAnalysis.Exclusive(baseline.App, apps) || DateTimeOffset.UtcNow - _uninstallReviewedAt > TimeSpan.FromMinutes(5)) { throw new IOException("RegistryEvidenceChanged"); }
                    return DeepRegistry.Prepare(selected.Registration, baseline);
                }); _active = prepare; var receipt = await prepare; transition = receipt;
                _lifetime.Token.ThrowIfCancellationRequested();
                UninstallStatus = receipt.RequiresElevation ? "Chờ UAC · chỉ thay đổi đúng giá trị đã xác nhận, có bản khôi phục…" : "Đang kiểm tra và ghi bản khôi phục…"; Changed(nameof(UninstallStatus));
                work = RegistryMaintenanceHelper.RunAsync(receipt, false);
            }
            else
            {
                work = Task.Run(() =>
                {
                    if (restore is not null) { return Nexalyt.Desktop.UninstallRegistry.Restore(restore); }
                    if (baseline is null || !selected!.Eligible || !UninstallRegistry.Contains(selected)) { throw new IOException("RegistrySelectionChanged"); }
                    var apps = StartupManager.Applications(true);
                    if (!UninstallAnalysis.ConfirmedAbsent(baseline.App, apps) || !UninstallAnalysis.Exclusive(baseline.App, apps) || DateTimeOffset.UtcNow - _uninstallReviewedAt > TimeSpan.FromMinutes(5)) { throw new IOException("RegistryEvidenceChanged"); }
                    return Nexalyt.Desktop.UninstallRegistry.Apply(selected.Registration);
                });
            }
            _active = work; var result = await work; if (result.State == "Completed" && transition is not null && baseline is not null) { _uninstallBaseline = await Task.Run(() => { var updated = DeepRegistry.Advance(baseline, transition, restore is not null); return UninstallCheckpoints.Save(updated, MaintenanceJournal.DefaultRoot); }); }
            UninstallStatus = result.Evidence.Split("NXAPPREG1:", StringSplitOptions.None)[0];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or CryptographicException or OperationCanceledException)
        { UninstallStatus = "Registry chưa hoàn tất/xác minh; đã dừng, không tự thử lại. Nếu đã dọn nhiều giá trị cùng khóa, khôi phục bản mới nhất trước. Khóa có thay đổi khác sẽ được giữ nguyên; xem Lịch sử."; }
        finally { _active = null; _uninstallReview = null; SetBusy(false); UninstallNotify(); }
        await LoadHistoryAsync(); UninstallNotify();
    }
}
