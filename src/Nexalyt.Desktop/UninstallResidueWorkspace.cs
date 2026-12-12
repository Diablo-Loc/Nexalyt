using System.ComponentModel;
using System.IO;
using System.Security.Cryptography;

namespace Nexalyt.Desktop;

internal sealed class UninstallDataCandidate(string path, Action changed) : INotifyPropertyChanged
{
    public string Path { get; } = path;
    public string Name => System.IO.Path.GetFileName(Path);
    private bool _selected;
    public bool Selected { get => _selected; set { if (_selected == value) { return; } _selected = value; PropertyChanged?.Invoke(this, new(nameof(Selected))); changed(); } }
    public event PropertyChangedEventHandler? PropertyChanged;
}

// Folder/key nodes are presentation and selection scopes, never recursive-delete authority.
internal sealed class UninstallResidueNode(string name, string path, bool folder) : INotifyPropertyChanged
{
    public string Name { get; } = name;
    public string Path { get; } = path;
    public bool Folder { get; } = folder;
    public string Glyph => Folder ? "\uE8B7" : "\uE8A5";
    private bool _expanded = true, _current;
    public bool Expanded { get => _expanded; set { if (_expanded == value) { return; } _expanded = value; PropertyChanged?.Invoke(this, new(nameof(Expanded))); } }
    public bool Current { get => _current; set { if (_current == value) { return; } _current = value; PropertyChanged?.Invoke(this, new(nameof(Current))); } }
    public List<UninstallResidueNode> Children { get; } = [];
    public StorageEntry? File { get; init; }
    public RegistryResidue? Registry { get; init; }
    internal bool HasScopeSelection { get; set; }
    internal bool? ScopeSelected { get; set; }
    public bool CanSelect => File?.CanSelect ?? Registry?.Eligible ?? (HasScopeSelection || Children.Any(row => row.CanSelect));
    public bool? Selected => HasScopeSelection ? ScopeSelected : File?.Selected ?? Registry?.Selected ?? (Children.Where(row => row.CanSelect).ToArray() is { Length: > 0 } rows
        ? rows.All(row => row.Selected == true) ? true : rows.All(row => row.Selected == false) ? false : null : false);
    public string Detail => File is { } file ? file.Size + (file.CanSelect ? " · Có thể chọn" : " · Giữ lại") : Registry is { } registry ? registry.Eligible ? "Giá trị còn lại" : "Giữ lại" : "";
    public string Reason => File?.Reason ?? Registry?.Reason ?? Path;
    public event PropertyChangedEventHandler? PropertyChanged;
    internal void Notify() { PropertyChanged?.Invoke(this, new(nameof(Selected))); foreach (var child in Children) { child.Notify(); } }
    internal static IReadOnlyList<UninstallResidueNode> Files(IEnumerable<StorageEntry> files, IReadOnlyList<string>? scopes = null)
    {
        var roots = new List<UninstallResidueNode>(); var nodes = new Dictionary<string, UninstallResidueNode>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            var parentPath = System.IO.Path.GetDirectoryName(file.Path)!;
            var scope = scopes?.FirstOrDefault(root => UninstallAnalysis.Within(file.Path, root));
            var chain = new Stack<string>();
            for (var current = parentPath; !string.IsNullOrEmpty(current) && !nodes.ContainsKey(current); current = System.IO.Path.GetDirectoryName(current)) { chain.Push(current); if (current.Equals(scope, StringComparison.OrdinalIgnoreCase)) { break; } }
            while (chain.TryPop(out var directory))
            {
                var leaf = System.IO.Path.GetFileName(directory); var node = new UninstallResidueNode(leaf.Length == 0 ? directory : leaf, directory, true); nodes.Add(directory, node);
                if (nodes.TryGetValue(System.IO.Path.GetDirectoryName(directory) ?? "", out var parent)) { parent.Children.Add(node); } else { roots.Add(node); }
            }
            nodes[parentPath].Children.Add(new(System.IO.Path.GetFileName(file.Path), file.Path, false) { File = file });
        }
        return roots;
    }
    internal static IReadOnlyList<UninstallResidueNode> RegistryTree(IEnumerable<RegistryResidue> rows)
    {
        var roots = new List<UninstallResidueNode>(); var nodes = new Dictionary<string, UninstallResidueNode>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            var registration = row.Registration;
            var key = registration.DeepKey.Length > 0 ? registration.DeepKey : Nexalyt.Desktop.UninstallRegistry.AppPaths + "\\" + registration.Name;
            var parts = new[] { registration.Hive + " · " + registration.View }.Concat(key.Split('\\')).ToArray();
            UninstallResidueNode? parent = null; var path = "";
            foreach (var part in parts)
            {
                path += (path.Length == 0 ? "" : "\\") + part;
                if (!nodes.TryGetValue(path, out var node)) { node = new(part, path, true); nodes.Add(path, node); if (parent is null) { roots.Add(node); } else { parent.Children.Add(node); } }
                parent = node;
            }
            parent!.Children.Add(new(registration.ValueName.Length == 0 ? "(Mặc định)" : registration.ValueName, row.Key, false) { Registry = row });
        }
        return roots;
    }
}

internal sealed class UninstallFileBatchPlan(UninstallBaseline baseline, UninstallReview review, IReadOnlyList<StorageEntry> files, long bytes)
{
    internal IReadOnlyList<FileRecoveryReceipt> Directories { get; init; } = [];
    internal UninstallBaseline Baseline { get; } = baseline;
    internal UninstallReview Review { get; } = review;
    internal IReadOnlyList<StorageEntry> Files { get; } = files;
    internal long Bytes { get; } = bytes;
    internal DateTimeOffset At { get; } = DateTimeOffset.UtcNow;
    private int _used;
    internal void Claim(UninstallBaseline? baseline, UninstallReview? review)
    {
        if (!ReferenceEquals(Baseline, baseline) || !ReferenceEquals(Review, review) || DateTimeOffset.UtcNow - At > TimeSpan.FromMinutes(5) || Interlocked.Exchange(ref _used, 1) != 0) { throw new IOException("ResidueSelectionExpired"); }
    }
}

internal static class UninstallFileBatches
{
    internal static async Task RunAsync(IReadOnlyList<StorageEntry> files, Func<bool> admit,
        Func<StorageEntry[], Task<CleanerPlan>> preview, Func<CleanerPlan, Task<CleanerResult>> execute,
        Action<CleanerResult, int> completed, CancellationToken token)
    {
        using var pacer = new StorageWorkPacer();
        foreach (var chunk in files.Chunk(SafeCleaner.MaximumSelected))
        {
            token.ThrowIfCancellationRequested(); if (!admit()) { throw new IOException("ApplicationChanged"); }
            var plan = await preview(chunk).ConfigureAwait(false);
            if (!plan.RecoverFiles || plan.Targets.Count > SafeCleaner.MaximumSelected || plan.ResidueScope is null) { throw new IOException("ResidueBackupRequired"); }
            var approved = chunk.ToDictionary(row => row.Path, StringComparer.OrdinalIgnoreCase);
            if (plan.Targets.Any(target => !approved.TryGetValue(Path.Combine(SafeCleaner.Root(target.Group), target.Name), out var row) || row.Bytes != target.Facts.Length || row.Modified.ToFileTime() != target.Facts.Written)) { throw new IOException("ResiduePreviewWidened"); }
            token.ThrowIfCancellationRequested();
            var result = plan.Targets.Count == 0 ? new CleanerResult(0, chunk.Length, 0, 0, 0, null, true, "Skipped", "Không còn tệp đủ điều kiện") : await execute(plan).ConfigureAwait(false);
            completed(result, chunk.Length); await pacer.YieldAsync(token).ConfigureAwait(false);
            if (!result.JournalVerified || result.Failed > 0) { throw new IOException("ResidueBatchUnverified"); }
            if (result.State is "Cancelled" or "Blocked") { throw new OperationCanceledException("ResidueBatchStopped", token); }
            if (result.Deleted + result.Skipped + result.Failed != chunk.Length) { throw new IOException("ResidueBatchAccountingMismatch"); }
        }
    }
}

internal sealed partial class MaintenanceViewModel
{
    public IReadOnlyList<UninstallDataCandidate> UninstallRelatedRoots { get; private set; } = [];
    private int _relatedRootGeneration;
    internal async Task DiscoverUninstallDataRootsAsync(InstalledApplication app)
    {
        var generation = ++_relatedRootGeneration; UninstallRelatedRoots = []; Changed(nameof(UninstallRelatedRoots));
        try
        {
            var roots = await Task.Run(() => FindRelatedDataRoots(app));
            if (generation != _relatedRootGeneration || !ReferenceEquals(app, UninstallSelected) || _lifetime.IsCancellationRequested) { return; }
            UninstallRelatedRoots = roots.Select(path => new UninstallDataCandidate(path, () => { if (CanUninstallPrepare) { Changed(nameof(UninstallDataScope)); } })).ToArray(); Changed(nameof(UninstallRelatedRoots));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException) { }
    }
    internal static string[] FindRelatedDataRoots(InstalledApplication app, IReadOnlyList<string>? bases = null)
    {
        if (UninstallStore.IsStore(app)) { return []; }
        var display = System.Text.RegularExpressions.Regex.Replace(app.Name, @"\s+(?:version\s+)?v?\d[\d.\-]*(?:\s+.*)?$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant).Trim();
        var names = new[] { display, Path.GetFileName(UninstallAnalysis.InstallRoot(app) ?? "") }.Where(name => name.Length is >= 4 and <= 100 && CleanerFileAccess.Component(name) && name.All(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.') && !new[] { "Microsoft", "Windows", "Common", "Shared", "Packages", "Current", "Application", "Programs", "Temp", "Nexalyt" }.Contains(name, StringComparer.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var roots = bases ?? new[] { Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.CommonApplicationData }.Select(Environment.GetFolderPath).ToArray();
        var result = new List<string>();
        foreach (var root in roots.Where(root => root.Length > 3))
        {
            foreach (var name in names)
            {
                var candidate = Path.Combine(root, name);
                if (!Directory.Exists(candidate)) { continue; }
                try { MaintenanceInspection.RequirePlainPath(candidate); _ = UninstallAnalysis.EvidenceRoots(app, [candidate]); if (!result.Contains(candidate, StringComparer.OrdinalIgnoreCase)) { result.Add(candidate); } }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException) { }
            }
        }
        return result.Take(8).ToArray();
    }
    public IReadOnlyList<UninstallResidueNode> UninstallFileTree { get; private set; } = [];
    private readonly HashSet<string> _collapsedUninstallBranches = new(StringComparer.OrdinalIgnoreCase);
    private string _uninstallFocusedResidue = "";
    private IReadOnlyList<RegistryResidue>? _uninstallRegistryTreeSource;
    private IReadOnlyList<UninstallResidueNode> _uninstallRegistryTree = [];
    private void RememberResidueTree(IEnumerable<UninstallResidueNode> nodes)
    {
        foreach (var node in nodes)
        {
            if (node.Folder) { if (node.Expanded) { _collapsedUninstallBranches.Remove(node.Path); } else if (_collapsedUninstallBranches.Count < 4096) { _collapsedUninstallBranches.Add(node.Path); } }
            if (node.Current) { _uninstallFocusedResidue = node.Path; }
            RememberResidueTree(node.Children);
        }
    }
    private void RestoreResidueTree(IEnumerable<UninstallResidueNode> nodes)
    {
        foreach (var node in nodes) { node.Expanded = !_collapsedUninstallBranches.Contains(node.Path); node.Current = node.Path.Equals(_uninstallFocusedResidue, StringComparison.OrdinalIgnoreCase); RestoreResidueTree(node.Children); }
    }
    public IReadOnlyList<UninstallResidueNode> UninstallRegistryTree
    {
        get
        {
            if (!ReferenceEquals(_uninstallRegistryTreeSource, UninstallRegistry))
            {
                RememberResidueTree(_uninstallRegistryTree); _uninstallRegistryTreeSource = UninstallRegistry;
                _uninstallRegistryTree = UninstallResidueNode.RegistryTree(UninstallRegistry); RestoreResidueTree(_uninstallRegistryTree);
            }
            return _uninstallRegistryTree;
        }
    }
    public string UninstallLaunchOutcome { get; private set; } = "";
    public bool UninstallReviewExpired => _uninstallReview is not null && DateTimeOffset.UtcNow - _uninstallReviewedAt > TimeSpan.FromMinutes(5);
    public string UninstallReviewNotice => UninstallReviewExpired ? "Kết quả đã quá 5 phút. Bấm Quét lại để xác minh trước khi dọn." : "Chỉ dọn mục bạn chọn, có xem trước và sao lưu. Mục giữ lại không được chọn tự động.";
    public string UninstallRegistryEmpty => UninstallRegistry.Count > 0 ? "" : "Không tìm thấy giá trị Registry phù hợp trong phạm vi đã kiểm tra. Xem phạm vi bên dưới; đây không phải kết luận toàn bộ Registry đã sạch.";
    public string UninstallFilesEmpty => UninstallFilePageBusy ? "Đang lọc toàn bộ phần dư…" : UninstallFileMatches > 0 ? "" : UninstallFiles.Count > 0 ? "Không có mục khớp. Xóa tìm kiếm hoặc đổi bộ lọc; lựa chọn đang giữ nguyên." : "Không còn tệp trong phạm vi đã đọc. Mở Nguồn & phạm vi để xem các vị trí chưa xác minh.";
    internal void RefreshUninstallAdmission()
    {
        Changed(nameof(UninstallReviewExpired)); Changed(nameof(UninstallReviewNotice));
        Changed(nameof(CanUninstallSelectedFiles)); Changed(nameof(CanUninstallRegistry));
    }
    internal void BuildUninstallFileTree()
    {
        RememberResidueTree(UninstallFileTree);
        UninstallFileTree = UninstallResidueNode.Files(UninstallFilePage, _uninstallBaseline is { } baseline ? UninstallAnalysis.EvidenceRoots(baseline.App, baseline.DataRoots) : null);
        RestoreResidueTree(UninstallFileTree);
        if (UninstallFiles is UninstallEvidenceIndex index)
        {
            void Apply(UninstallResidueNode node) { if (node.Folder) { node.HasScopeSelection = true; node.ScopeSelected = index.ScopeSelection(node.Path); } foreach (var child in node.Children) { Apply(child); } }
            foreach (var root in UninstallFileTree) { Apply(root); }
        }
        Changed(nameof(UninstallFileTree)); Changed(nameof(UninstallFilesEmpty));
    }
    internal async Task SelectUninstallFileScopeAsync(string? scope, bool selected, bool respectFilter = true)
    {
        if (!CanEditUninstallResidues || UninstallFiles.Count == 0) { return; }
        var token = _lifetime.Token; SetBusy(true);
        try
        {
            var source = UninstallFiles;
            var positions = respectFilter && ReferenceEquals(_uninstallFileQuerySource, source) ? _uninstallFileOrdinals : null;
            var search = respectFilter ? _uninstallResidueSearch.Trim() : ""; var filter = respectFilter ? _uninstallResidueFilter : "All";
            var work = Task.Run(() =>
            {
                if (source is UninstallEvidenceIndex index)
                {
                    if (respectFilter && (search.Length > 0 || filter != "All")) { index.SelectQuery(positions ?? index.QueryOrdinals(search, filter, token), scope, selected, token); }
                    else { index.SelectScope(scope, selected, token); }
                }
                else { foreach (var row in source) { if (row.CanSelect && (scope is null || UninstallAnalysis.Within(row.Path, scope)) && UninstallEvidenceIndex.MatchesQuery(row.Path, row.CanSelect, row.Selected, search, filter)) { row.Selected = selected; } } }
            }); _active = work; await work;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or OperationCanceledException)
        { UninstallStatus = "Chưa xác minh được lựa chọn. Quét lại trước khi dọn."; _uninstallReview = null; }
        finally { _active = null; SetBusy(false); NotifyUninstallFileSelection(); }
        if (_uninstallResidueFilter == "Selected") { _uninstallFileQuerySource = null; }
        await LoadUninstallFilePageAsync();
    }
    internal void SelectUninstallRegistryScope(UninstallResidueNode? node, bool selected)
    {
        if (!CanManage) { return; }
        static IEnumerable<RegistryResidue> Rows(UninstallResidueNode node) => node.Registry is { } row ? [row] : node.Children.SelectMany(Rows);
        foreach (var row in node is null ? UninstallRegistry : Rows(node)) { row.Selected = selected; }
        Changed(nameof(UninstallRegistryTree)); Changed(nameof(CanUninstallRegistry));
    }
    internal async Task<UninstallFileBatchPlan?> PreviewUninstallFileBatchAsync(string? ledger = null, string? backupStore = null)
    {
        RefreshUninstallAdmission();
        if (!CanUninstallSelectedFiles || _uninstallBaseline is not { } baseline || _uninstallReview is not { } review) { return null; }
        var token = _lifetime.Token; SetBusy(true);
        try
        {
            var work = Task.Run(() =>
            {
                IReadOnlyList<StorageEntry> files = UninstallFiles is UninstallEvidenceIndex index ? index.Selected : Array.AsReadOnly(UninstallFiles.Where(row => row.Selected && row.CanSelect).ToArray());
                if (files.Count == 0) { return null; }
                if (files.Count > UninstallFileRecovery.MaximumStoreEntries) { throw new IOException("FileBackupQuotaReached"); }
                long bytes = 0;
                using var pacer = new StorageWorkPacer(); var observed = 0;
                // The authenticated reader is exclusive. Release this validation
                // lease before directory preview opens its own baseline lookup.
                using (var lookup = (baseline.Before?.Files as UninstallEvidenceIndex)?.CreateLookup())
                {
                    foreach (var row in files) { token.ThrowIfCancellationRequested(); if (!row.CanSelect || !(lookup?.Matches(row.Path, row.Bytes, row.Modified) ?? UninstallAnalysis.ResidueMatches(baseline, row.Path, row.Bytes, row.Modified))) { throw new IOException("ResidueEvidenceChanged"); } bytes = checked(bytes + row.Bytes); if (++observed % 128 == 0) { pacer.YieldAsync(token).AsTask().GetAwaiter().GetResult(); } }
                }
                _ = UninstallFileRecovery.Pending(ledger ?? MaintenanceJournal.DefaultRoot);
                var directories = UninstallFileRecovery.PreviewDirectories(baseline, files, token);
                UninstallFileRecovery.EnsureCapacity(bytes, checked(files.Count + directories.Length), token, backupStore);
                return new UninstallFileBatchPlan(baseline, review, files, bytes) { Directories = directories };
            }); _active = work; return await work;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or OperationCanceledException or OverflowException)
        { UninstallStatus = error is IOException && error.Message.StartsWith("FileBackupQuota", StringComparison.Ordinal)
                ? "Lựa chọn vượt dung lượng hoặc số mục còn trống trong kho sao lưu. Chưa xóa tệp; giảm lựa chọn rồi xem trước lại."
                : "Không lập được xem trước hoặc chưa đọc đủ bản khôi phục. Không xóa; tải lại Lịch sử và quét lại để kiểm tra dữ liệu."; return null; }
        finally { _active = null; SetBusy(false); UninstallNotify(); }
    }
    internal async Task ExecuteUninstallFileBatchAsync(UninstallFileBatchPlan plan)
    {
        if (!CanManage || !_journalAvailable) { return; }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _scan = stop;
        var deleted = 0; var skipped = 0; var failed = 0; var processed = 0; long bytes = 0; var directoriesDeleted = 0; var directoriesKept = 0;
        try
        {
            plan.Claim(_uninstallBaseline, _uninstallReview); if (!CanUninstallDelete) { throw new IOException("ResidueSelectionExpired"); }
            _uninstallScanning = true; SetBusy(true);
            var progress = new Progress<string>(text => { UninstallStatus = text; Changed(nameof(UninstallStatus)); });
            var work = Task.Run(() => UninstallFileBatches.RunAsync(plan.Files,
                () => { var apps = StartupManager.Applications(true); return UninstallAnalysis.ConfirmedAbsent(plan.Baseline.App, apps) && UninstallAnalysis.Exclusive(plan.Baseline.App, apps, plan.Baseline.DataRoots); },
                async chunk =>
                {
                    UninstallFileRecovery.EnsureCapacity(chunk.Sum(row => row.Bytes), chunk.Length, stop.Token);
                    if (UninstallFileHelper.NeedsAdministrator(chunk)) { return await UninstallFileHelper.PreviewAsync(plan.Baseline, chunk).ConfigureAwait(false); }
                    var preview = SafeCleaner.Preview(chunk.Select(row => new MaintenanceFile(DeepStorage.Group(Path.GetDirectoryName(row.Path)!), Path.GetFileName(row.Path), row.Bytes, row.Modified)), false, residueScope: plan.Baseline);
                    return new CleanerPlan(preview.Targets, preview.Skipped, false, recoverFiles: true, residueScope: plan.Baseline);
                },
                async preview => preview.Administrative ? await UninstallFileHelper.ExecuteAsync(preview, plan.Baseline).ConfigureAwait(false)
                    : SafeCleaner.Execute(new(preview.Targets, preview.Skipped, false, recoverFiles: true, residueScope: plan.Baseline), MaintenanceJournal.DefaultRoot, stop.Token),
                (result, count) =>
                {
                    deleted += result.Deleted; skipped += result.Skipped; failed += result.Failed; bytes = checked(bytes + result.LogicalBytes); processed += count;
                    ((IProgress<string>)progress).Report($"Đang dọn phần dư · {processed:N0}/{plan.Files.Count:N0} tệp đã xử lý · {deleted:N0} đã xóa.");
                }, stop.Token)); _active = work; await work;
            var directoryWork = Task.Run(async () =>
            {
                foreach (var chunk in plan.Directories.GroupBy(row => DeepStorage.ResolveRoot(row.Group).Count(c => c == '\\')).SelectMany(group => group.Chunk(40)))
                {
                    stop.Token.ThrowIfCancellationRequested();
                    var apps = StartupManager.Applications(true);
                    if (!UninstallAnalysis.ConfirmedAbsent(plan.Baseline.App, apps) || !UninstallAnalysis.Exclusive(plan.Baseline.App, apps, plan.Baseline.DataRoots)) { throw new IOException("ApplicationChanged"); }
                    var administrative = new List<FileRecoveryReceipt>();
                    using (var journal = new MaintenanceJournal(MaintenanceJournal.DefaultRoot, Guid.NewGuid(), UninstallFileRecovery.Action, StartupManager.Hash(string.Join('|', chunk.Select(row => row.Id)))))
                    {
                        journal.Append("Started", "Kiểm tra tối đa 40 thư mục đã xem trước; không xóa đệ quy.");
                        foreach (var directory in chunk)
                        {
                            try { if (UninstallFileRecovery.DeleteEmptyDirectory(directory, MaintenanceJournal.DefaultRoot, token: stop.Token, active: journal)) { directoriesDeleted++; } else { directoriesKept++; } }
                            catch (Exception error) when (CleanerFileAccess.IsAccessDenied(error)) { administrative.Add(directory); }
                            catch (IOException) { directoriesKept++; }
                        }
                        journal.Append("Completed", "Đã xử lý thư mục trong lô; mục thiếu quyền được chuyển sang bước quản trị đã xác nhận.");
                    }
                    if (administrative.Count > 0)
                    {
                        var witnesses = administrative.Select(directory => plan.Files.First(row => UninstallAnalysis.Within(row.Path, Path.Combine(DeepStorage.ResolveRoot(directory.Group), directory.Name)))).DistinctBy(row => row.Path, StringComparer.OrdinalIgnoreCase).ToArray();
                        var result = await UninstallFileHelper.PruneDirectoriesAsync(plan.Baseline, witnesses, administrative).ConfigureAwait(false);
                        directoriesDeleted += result.Deleted; directoriesKept += result.Skipped + result.Failed;
                    }
                    ((IProgress<string>)progress).Report($"Đang kiểm tra thư mục rỗng · {directoriesDeleted:N0} đã dọn · {directoriesKept:N0} giữ lại.");
                }
            }); _active = directoryWork; await directoryWork;
            UninstallStatus = $"Đã dọn {deleted:N0} tệp · {MaintenanceInspection.Size(bytes)}; giữ lại/bỏ qua {skipped:N0}, lỗi {failed:N0}. Thư mục rỗng: {directoriesDeleted:N0} đã dọn, {directoriesKept:N0} giữ lại. Khôi phục thư mục cha trước, rồi tệp; các mục không chọn được giữ nguyên.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or OperationCanceledException or System.ComponentModel.Win32Exception or OverflowException or System.Security.SecurityException or ArgumentException or InvalidOperationException)
        { UninstallStatus = $"Đã dừng: xác nhận xóa {deleted:N0} tệp · {MaintenanceInspection.Size(bytes)}; bỏ qua {skipped:N0}, lỗi/chưa xác minh {failed:N0}; {Math.Max(0, plan.Files.Count - processed):N0} tệp chưa hoàn tất. Thư mục: {directoriesDeleted:N0} đã dọn, {directoriesKept:N0} giữ lại, {Math.Max(0, plan.Directories.Count - directoriesDeleted - directoriesKept):N0} chưa xác minh. Không tự chạy lại. Xem Lịch sử và quét lại."; }
        finally { _active = null; _scan = null; _uninstallScanning = false; _uninstallReview = null; SetBusy(false); await LoadHistoryAsync(); await RefreshFileBackupsAsync(); UninstallNotify(); }
    }
    internal async Task ExecuteUninstallRegistryBatchAsync(IReadOnlyList<RegistryResidue> rows)
    {
        if (!CanManage || !_journalAvailable || _uninstallBaseline is not { } initial || UninstallReviewExpired || rows.Count == 0 || rows.Any(row => !row.Eligible || !UninstallRegistry.Contains(row))) { return; }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token); _scan = stop; _uninstallScanning = true; SetBusy(true);
        var completed = 0;
        try
        {
            var work = Task.Run(async () =>
            {
                var baseline = initial;
                foreach (var selected in rows)
                {
                    stop.Token.ThrowIfCancellationRequested();
                    var apps = StartupManager.Applications(true);
                    if (!UninstallAnalysis.ConfirmedAbsent(baseline.App, apps) || !UninstallAnalysis.Exclusive(baseline.App, apps, baseline.DataRoots)) { throw new IOException("RegistryEvidenceChanged"); }
                    var selectedBefore = selected.Registration;
                    var before = baseline.Registrations.SingleOrDefault(row => row.Key == selectedBefore.Key && row.RawValue == selectedBefore.RawValue && row.Executable == selectedBefore.Executable) ?? throw new IOException("RegistrySelectionChanged");
                    var observed = DeepRegistry.Reobserve(baseline.App, before, stop.Token);
                    var eligible = before.DeepKey.Length > 0 ? DeepRegistry.Eligible(before, observed, baseline, true, true) : observed is not null && before.Fingerprint == observed.Fingerprint && Nexalyt.Desktop.UninstallRegistry.MissingExecutable(before.Executable);
                    if (!eligible) { throw new IOException("RegistryEvidenceChanged"); }
                    var fresh = new RegistryResidue(before, true, selected.Reason);
                    MaintenanceHistoryEntry result;
                    if (fresh.Registration.DeepKey.Length > 0)
                    {
                        var receipt = DeepRegistry.Prepare(fresh.Registration, baseline);
                        result = await RegistryMaintenanceHelper.RunAsync(receipt, false).ConfigureAwait(false);
                        if (result.State == "Completed") { baseline = UninstallCheckpoints.Save(DeepRegistry.Advance(baseline, receipt, false), MaintenanceJournal.DefaultRoot); _uninstallBaseline = baseline; }
                    }
                    else { result = Nexalyt.Desktop.UninstallRegistry.Apply(fresh.Registration); }
                    if (result.State != "Completed") { throw new IOException("RegistryChangeUnverified"); }
                    completed++;
                }
            }); _active = work; await work;
            UninstallStatus = $"Đã dọn {completed:N0}/{rows.Count:N0} giá trị Registry đã chọn, có bản khôi phục. Các khóa cha và giá trị khác được giữ nguyên.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or OperationCanceledException or System.ComponentModel.Win32Exception or System.Security.SecurityException or ArgumentException or InvalidOperationException)
        { UninstallStatus = $"Đã dừng dọn Registry: {completed:N0}/{rows.Count:N0} giá trị đã xác nhận hoàn tất. Mục còn lại chưa xác minh, không tự thử lại. Xem Lịch sử."; }
        finally { _active = null; _scan = null; _uninstallScanning = false; _uninstallReview = null; SetBusy(false); await LoadHistoryAsync(); UninstallNotify(); }
    }
}
