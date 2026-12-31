using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Nexalyt.Desktop;

internal sealed record CleanerTarget(string Group, string Name, string RootIdentity, CleanerFileAccess.Facts Facts);
internal enum CleanerPreEffectRejectionReason { Expired, AlreadyUsed, InvalidPlan }
// Only this preflight may use this exception: no journal or target was opened,
// so the coordinator can keep the batch pending without inventing uncertain effects.
internal sealed class CleanerPreEffectRejectionException(CleanerPreEffectRejectionReason reason) : IOException("Bản xem trước hết hạn/đã dùng hoặc không có mục hợp lệ. Hãy kiểm tra lại.")
{
    internal CleanerPreEffectRejectionReason Reason { get; } = reason;
}
internal sealed class CleanerPlan(IReadOnlyList<CleanerTarget> targets, IReadOnlyList<string> skipped, bool shader, string authority = "SelectedPreview", bool recoverFiles = false, bool manualTemp = false, UninstallBaseline? residueScope = null, bool administrative = false)
{
    internal Guid Id { get; } = Guid.NewGuid();
    internal DateTimeOffset At { get; private init; } = DateTimeOffset.UtcNow;
    internal IReadOnlyList<CleanerTarget> Targets { get; } = Array.AsReadOnly(targets.ToArray());
    internal IReadOnlyList<string> Skipped { get; } = Array.AsReadOnly(skipped.ToArray());
    internal bool Shader { get; } = shader;
    internal bool RecoverFiles { get; } = recoverFiles;
    internal bool ManualTemp { get; } = manualTemp;
    internal UninstallBaseline? ResidueScope { get; } = residueScope;
    internal bool Administrative { get; } = administrative;
    internal bool Deep => Targets.Any(t => DeepStorage.IsGroup(t.Group));
    internal string Authority { get; } = authority;
    internal int Used;
    // Review may only narrow a current immutable preview. Retire the original so
    // it cannot restore excluded targets or be executed alongside its replacement.
    internal CleanerPlan KeepTargets(IReadOnlySet<int> indexes)
    {
        ArgumentNullException.ThrowIfNull(indexes);
        var positions = indexes.Take(SafeCleaner.MaximumSelected + 1).ToArray();
        var now = DateTimeOffset.UtcNow;
        if (Targets.Count is 0 or > SafeCleaner.MaximumSelected || positions.Length is 0 or > SafeCleaner.MaximumSelected ||
            positions.Any(index => index < 0 || index >= Targets.Count) || At > now || now - At > TimeSpan.FromMinutes(5) ||
            Volatile.Read(ref Used) != 0)
        { throw new IOException("Bản xem trước hết hạn/đã dùng hoặc lựa chọn không hợp lệ. Hãy kiểm tra lại."); }
        var keep = positions.ToHashSet();
        var retained = Targets.Where((_, index) => keep.Contains(index)).ToArray();
        var omitted = Targets.Where((_, index) => !keep.Contains(index)).Select(target => target.Name + ": giữ lại theo lựa chọn");
        if (Interlocked.CompareExchange(ref Used, 1, 0) != 0)
        { throw new IOException("Bản xem trước đã dùng. Hãy kiểm tra lại."); }
        return new CleanerPlan(retained, Skipped.Concat(omitted).ToArray(), Shader, Authority, RecoverFiles, ManualTemp, ResidueScope, Administrative) { At = At };
    }
    internal string Fingerprint => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        $"Cleaner/v1|{Id:N}|{At:O}|{Shader}|{Authority}|{RecoverFiles}|{ManualTemp}|{Administrative}|{ResidueScope?.App.EntryId}|{ResidueScope?.App.InstallLocation}\n" + string.Join('\n', Targets.Select(t => $"{t.Group}|{t.Name}|{t.RootIdentity}|{t.Facts}")))));
    internal string Preview => (Administrative ? "Thao tác quản trị · chỉ đúng tệp đã chọn, có sao lưu và kiểm chứng.\n" : "") + $"{Targets.Count} mục · {MaintenanceInspection.Size(Targets.Sum(t => t.Facts.Length))} nội dung\n" +
        $"{Skipped.Count} mục được giữ lại/bỏ qua.\n\n" + string.Join('\n', Targets.Select(t => $"• {t.Group} · {t.Name} · {MaintenanceInspection.Size(t.Facts.Length)}")) +
        (RecoverFiles ? "\n\nLưu bản sao mã hóa theo tài khoản trước khi xóa. Sao lưu từng khối, kho tối đa 4 GiB và giữ trống 256 MiB; không lưu/xác minh được thì giữ nguyên tệp. Khôi phục chỉ khi thư mục gốc còn khớp và tên tệp chưa được tạo lại; không khôi phục ứng dụng đã gỡ." : "\n\nXóa vĩnh viễn, không vào Recycle Bin, không có Undo.") + (ManualTemp && Targets.Any(t => t.Facts.Directory) ? " Chỉ dọn thư mục con Temp khi rỗng." : " Không xóa thư mục.") + " Tệp đổi/đang dùng/không an toàn sẽ bỏ qua." +
        (Deep ? "\nDeep Storage: đây có thể là dữ liệu cá nhân; Recommended/Safe chỉ là phân loại ứng viên, không phải bảo đảm có thể xóa." : "") +
        (Shader ? "\nĐóng game và ứng dụng 3D trước. Shader sẽ cần biên dịch lại, có thể gây khựng tạm thời." : Deep ? "\nChỉ xóa đúng các tệp trong bản xem trước; không xóa thư mục hoặc Protected. Xác nhận này không cấp quyền dọn tự động." : ManualTemp ? ManualWarning : "\nChỉ nhận .tmp/.temp/.cache không đổi ít nhất 7 ngày. Tuổi tệp không bảo đảm ứng dụng không cần nó; chỉ xác nhận mục bạn nhận biết.");
    internal string ManualWarning => Targets.Count > 0 && Targets.All(target => BrowserCleanupSources.IsGroup(target.Group))
        ? "\nCache trình duyệt: chỉ xóa tệp cache đã nhận diện và không đổi ít nhất 7 ngày. Đóng trình duyệt trước; cache sẽ được tạo lại khi cần. Không xóa dữ liệu đăng nhập, lịch sử hay dấu trang. Không cấp quyền tự động."
        : Targets.Count > 0 && Targets.All(target => target.Group == CleanupSources.CrashDumps)
        ? "\nBản kết xuất lỗi: chỉ xóa tệp đã nhận diện từ 30 ngày. Những tệp này có thể còn cần để tìm nguyên nhân lỗi; chỉ xác nhận khi không cần giữ. Không cấp quyền tự động."
        : Targets.Count > 0 && Targets.All(target => target.Group is SafeCleaner.ManualTempGroup or SafeCleaner.WindowsTempGroup or CleanupSources.ConfiguredTemp)
        ? "\nTemp thủ công: gồm mọi loại tệp và tệp mới trong phạm vi đã đọc. Đóng ứng dụng trước. Chỉ xóa thư mục con đã chọn khi rỗng. Không cấp quyền tự động."
        : "\nDọn thủ công: chỉ xóa đúng các tệp đã nhận diện và đủ điều kiện của từng nguồn. Đóng ứng dụng liên quan trước; chỉ xác nhận tệp không cần giữ. Không cấp quyền tự động và không xóa thư mục.";
}
internal sealed record CleanerResult(int Deleted, int Skipped, int Failed, long LogicalBytes, long AllocatedBytes, long? FreeDelta,
    bool JournalVerified, string State, string Details)
{
    internal bool Recoverable { get; init; }
    internal string Summary => $"Đã xóa {Deleted} mục ({MaintenanceInspection.Size(LogicalBytes)} nội dung; {MaintenanceInspection.Size(AllocatedBytes)} allocation của các tệp đã xác nhận mất). " +
        $"Bỏ qua {Skipped}; lỗi/chưa xác minh {Failed}. " + (FreeDelta is { } delta ? $"Dung lượng trống toàn ổ đổi {(delta > 0 ? "+" : "")}{MaintenanceInspection.Size(delta)}; có thể gồm ứng dụng khác. " : "Không đo được biến động dung lượng toàn ổ. ") +
        (Recoverable ? "Chỉ các tệp đã lưu bản sao xác minh có khôi phục có điều kiện. " : "Không có Undo. ") + (!JournalVerified ? "Nhật ký chưa hoàn tất; cần kiểm tra, không tự chạy lại." : "Nhật ký đã ghi bền vững.");
}
internal static class SafeCleaner
{
    internal const int MaximumSelected = 40;
    internal const int MaximumManual = 5000;
    internal const string ManualTempGroup = "Temp tài khoản · thủ công";
    internal const string WindowsTempGroup = "Temp Windows · mục đủ quyền";
    internal const string BrowserMustClose = "Đóng Chrome hoặc Edge rồi quét và xem trước lại. Chưa xóa tệp.";
    internal const string BrowserStateUnavailable = "Chưa xác minh được trình duyệt đã đóng. Giữ nguyên cache; hãy thử lại.";
    internal static bool IsManualGroup(string group) => group is ManualTempGroup or WindowsTempGroup || CleanupSources.IsGroup(group);
    internal static string Root(string group) => group switch
    {
        "Temp tài khoản" => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp"),
        ManualTempGroup => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp"),
        WindowsTempGroup => Path.Combine(Path.GetDirectoryName(Environment.SystemDirectory)!, "Temp"),
        "NVIDIA DXCache" => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NVIDIA", "DXCache"),
        "NVIDIA GLCache" => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NVIDIA", "GLCache"),
        _ when CleanupSources.IsGroup(group) => CleanupSources.Root(group),
        _ when DeepStorage.IsGroup(group) => DeepStorage.ResolveRoot(group),
        _ => throw new IOException("SourceNotAllowed")
    };
    internal static string Eligibility(string group, string name, DateTimeOffset modified, DateTimeOffset now)
    {
        if (name.Split('\\').Any(p => !CleanerFileAccess.Component(p)) || name.Length > 1500 || name.Contains("Nexalyt", StringComparison.OrdinalIgnoreCase)) { return "Đường dẫn/tệp được bảo vệ"; }
        if (DeepStorage.IsGroup(group))
        {
            if (!CleanerFileAccess.Component(name)) { return "Chỉ hỗ trợ tệp đơn đã chọn"; }
            var assessment = DeepStorage.Classify(Path.Combine(DeepStorage.ResolveRoot(group), name), false, 0, modified, now);
            return assessment.CanRemove ? "Có thể xem trước · " + assessment.Category : assessment.Reason;
        }
        var extension = Path.GetExtension(name).ToLowerInvariant();
        if (CleanupSources.IsGroup(group)) { return CleanupSources.Eligibility(group, name, modified, now); }
        if (group is ManualTempGroup or WindowsTempGroup) { return "Có thể xem trước · Temp thủ công, mọi loại tệp"; }
        if (group == "Temp tài khoản")
        {
            if (extension is not (".tmp" or ".temp" or ".cache")) { return "Ngoài loại tệp Temp hỗ trợ"; }
            if (modified > now.AddDays(-7)) { return "Mới thay đổi dưới 7 ngày"; }
        }
        else if (group is "NVIDIA DXCache" or "NVIDIA GLCache")
        {
            if (!KnownShaderPath(group, name)) { return "Chưa xác định là cấu trúc cache driver hỗ trợ · giữ nguyên"; }
            if (modified > now.AddDays(-1)) { return "Cache mới thay đổi dưới 24 giờ"; }
        }
        else { return "Nguồn không được phép"; }
        return "Có thể xem trước · chưa xác nhận an toàn để xóa";
    }
    internal static bool KnownShaderPath(string group, string name)
    {
        static bool Hex(string value, int length) => value.Length == length && value.All(char.IsAsciiHexDigit);
        var parts = name.Split('\\'); var extension = Path.GetExtension(parts[^1]).ToLowerInvariant(); var stem = Path.GetFileNameWithoutExtension(parts[^1]);
        // Supported driver layouts were matched against bounded, read-only inspection. No arbitrary subfolders/game cache.
        return group switch
        {
            "NVIDIA DXCache" => parts.Length == 1 && Hex(stem, 16) && extension is ".nvph" or ".bin" or ".toc",
            "NVIDIA GLCache" => parts.Length == 3 && Hex(parts[0], 32) && Hex(parts[1], 16) && Hex(stem, 16) && extension is ".bin" or ".toc",
            _ => false
        };
    }
    internal static CleanerPlan Preview(IEnumerable<MaintenanceFile> selected, bool shader, UninstallBaseline? residueScope = null) => PreviewCore(selected, shader, Root, residueScope: residueScope);
    // The UI always uses the fixed-root wrapper. A test can supply owned fixture roots without touching vendor directories.
    internal static CleanerPlan PreviewCore(IEnumerable<MaintenanceFile> selected, bool shader, Func<string, string> resolveRoot, bool manualTemp = false, Func<string, bool>? sourceBusy = null, UninstallBaseline? residueScope = null, bool administrative = false, Action<Exception>? retained = null)
    {
        // Each bounded journal has at most 128 records. A manual UI operation can
        // approve many of these immutable batches without enlarging that journal.
        var limit = MaximumSelected;
        var rows = selected.Take(limit + 1).ToArray();
        if (rows.Length == 0 || rows.Length > limit || manualTemp && (shader || rows.Any(r => !IsManualGroup(r.Group)))) { throw new IOException("Phạm vi xem trước không hợp lệ hoặc vượt giới hạn."); }
        if (manualTemp && administrative)
        {
            if (residueScope is not null || rows.Any(r => r.Group != WindowsTempGroup)) { throw new IOException("SystemTempScopeRequired"); }
            resolveRoot = Root;
        }
        if (!manualTemp && rows.Any(r => IsManualGroup(r.Group))) { throw new IOException("ManualTempConsentRequired"); }
        if (BrowserBlockReason(rows.Select(row => row.Group), sourceBusy) is { } blocked) { throw new IOException(blocked); }
        var targets = new List<CleanerTarget>(); var skipped = new List<string>(); var now = DateTimeOffset.UtcNow;
        foreach (var row in rows.DistinctBy(r => (r.Group, r.Name)))
        {
            if (!manualTemp && (row.Group != "Temp tài khoản" && !DeepStorage.IsGroup(row.Group)) != shader) { skipped.Add(row.Name + ": thuộc tùy chọn khác"); continue; }
            if (row.TempFolder)
            {
                if (!manualTemp || residueScope is not null || !TempSource(row.Group)) { throw new IOException("ManualTempConsentRequired"); }
                try
                {
                    using var parent = TempParent(row.Group, row.Name, resolveRoot, administrative);
                    using var folder = parent.EmptyDirectory(Path.GetFileName(row.Name), false, row.Group == ManualTempGroup, administrative && row.Group == WindowsTempGroup);
                    var snapshot = CleanerFileAccess.Query(folder.Handle);
                    targets.Add(new(row.Group, row.Name, parent.Identity, snapshot with { Length = 0, Allocation = 0 }));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
                { retained?.Invoke(error); skipped.Add(row.Name + ": " + RetainedReason(error, source: false)); }
                continue;
            }
            CleanerFileAccess root;
            try
            {
                root = new CleanerFileAccess(resolveRoot(row.Group), administrative: administrative);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
            { retained?.Invoke(error); skipped.Add(row.Name + ": " + RetainedReason(error, source: true)); continue; }
            using (root)
            {
                try
                {
                    using var file = root.Leaf(row.Name, false, manualCleanup: manualTemp, accountTemp: manualTemp && row.Group == ManualTempGroup);
                    var facts = CleanerFileAccess.Query(file.Handle); var reason = ResidueEligibility(residueScope, row.Group, row.Name, facts) ?? Eligibility(row.Group, row.Name, DateTimeOffset.FromFileTime(facts.Written), now);
                    if (!reason.StartsWith("Có thể", StringComparison.Ordinal) || !Regular(facts, manualTemp && TempSource(row.Group)) || facts.Length != row.Bytes || facts.Written != row.LastWriteUtc.ToFileTime())
                    { skipped.Add(row.Name + ": " + (reason.StartsWith("Có thể", StringComparison.Ordinal) ? "tệp đổi hoặc thuộc tính không an toàn" : reason)); continue; }
                    targets.Add(new(row.Group, row.Name, root.Identity, facts));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
                { retained?.Invoke(error); skipped.Add(row.Name + ": " + RetainedReason(error, source: false)); }
            }
        }
        return new(targets, skipped, shader, manualTemp: manualTemp, residueScope: residueScope, administrative: administrative);
    }
    private static string? ResidueEligibility(UninstallBaseline? scope, string group, string name, CleanerFileAccess.Facts facts)
    {
        if (scope is null) { return null; }
        if (!DeepStorage.IsGroup(group)) { return "Phạm vi phần dư không hợp lệ"; }
        var path = Path.Combine(DeepStorage.ResolveRoot(group), name);
        return UninstallAnalysis.ResidueMatches(scope, path, facts.Length, DateTimeOffset.FromFileTime(facts.Written)) &&
            UninstallAnalysis.ResiduePathAllowed(path, UninstallAnalysis.RootFor(scope, path)!, (FileAttributes)facts.Attributes)
            ? "Có thể xem trước · dữ liệu ứng dụng đã đối chiếu, cần sao lưu trước xóa" : "Phần dư đã đổi hoặc thuộc loại cần bảo vệ";
    }
    internal static bool Regular(CleanerFileAccess.Facts facts, bool temp = false) => !facts.Directory && !facts.Pending && facts.Links == 1 &&
        facts.Length >= 0 && facts.Allocation >= 0 && (facts.Allocation >= facts.Length || temp && (facts.Attributes & (uint)FileAttributes.Compressed) != 0) &&
        (facts.Attributes & ~(temp ? 0x29A2u : 0x21A0u)) == 0;
    internal static bool TempSource(string group) => group is ManualTempGroup or WindowsTempGroup or CleanupSources.ConfiguredTemp;
    // Hold every ancestor by handle. Never accept the source itself, rooted paths or a traversal.
    private static CleanerFileAccess TempParent(string group, string relative, Func<string, string> resolveRoot, bool administrative)
    {
        if (!TempSource(group) || relative.Split('\\').Length >= CleanerFileAccess.MaximumManualComponents ||
            !Eligibility(group, relative, default, default).StartsWith("Có thể", StringComparison.Ordinal))
        { throw new IOException("InvalidRelativeTarget"); }
        return new CleanerFileAccess(Path.Combine(resolveRoot(group), Path.GetDirectoryName(relative) ?? ""), administrative: administrative);
    }
    internal static bool IsTempBatch(CleanerPlan plan) => plan.ManualTemp && !plan.RecoverFiles &&
        (!plan.Administrative || plan.ResidueScope is null && !plan.Shader && plan.Targets.All(t => t.Group == WindowsTempGroup)) &&
        plan.Authority == "SelectedPreview" && plan.Targets.Count > 0 &&
        plan.Targets.All(t => TempSource(t.Group));

    // One durable intent lists the ordered target hashes BEFORE this batch touches any file.
    // An interrupted batch has no terminal receipt and cannot be resumed from this log.
    internal sealed class TempLog(string directory) : IDisposable
    {
        private MaintenanceJournal? _journal;
        private int _batches;
        private bool? _administrative;
        internal MaintenanceJournal Begin(CleanerPlan plan, string path)
        {
            if (directory != path || !IsTempBatch(plan) || plan.Administrative && directory != MaintenanceJournal.DefaultRoot) { throw new IOException("TempLogScopeRejected"); }
            if ((_administrative ??= plan.Administrative) != plan.Administrative) { throw new IOException("MixedTempAuthority"); }
            if (_batches >= 16) { Dispose(); }
            _journal ??= new MaintenanceJournal(directory, plan.Id, "Dọn tệp thủ công đã chọn", plan.Fingerprint, plan.Administrative);
            _batches++;
            return _journal;
        }
        public void Dispose() { _journal?.Dispose(); _journal = null; _batches = 0; }
    }

    internal static CleanerResult Execute(CleanerPlan plan, string journalRoot, CancellationToken token) => ExecuteCore(plan, journalRoot, Root, token);
    internal static CleanerResult ExecuteCore(CleanerPlan plan, string journalRoot, Func<string, string> resolveRoot, CancellationToken token, string? recoveryStore = null, Func<string, bool>? sourceBusy = null, bool administrative = false, TempLog? tempLog = null, Action<Exception>? retained = null, Action? nonEmpty = null)
    {
        var systemTemp = administrative && tempLog is not null && IsTempBatch(plan) && journalRoot == MaintenanceJournal.DefaultRoot;
        if (systemTemp) { resolveRoot = Root; }
        if (administrative != plan.Administrative || administrative && !systemTemp && (plan.ResidueScope is null || !plan.RecoverFiles)) { throw new IOException("AdministrativeResidueScopeRequired"); }
        if (Interlocked.Exchange(ref plan.Used, 1) != 0)
        { throw new CleanerPreEffectRejectionException(CleanerPreEffectRejectionReason.AlreadyUsed); }
        var admittedAt = DateTimeOffset.UtcNow;
        if (admittedAt - plan.At > TimeSpan.FromMinutes(5) || plan.At > admittedAt)
        { throw new CleanerPreEffectRejectionException(CleanerPreEffectRejectionReason.Expired); }
        if (plan.Targets.Count == 0 || plan.Targets.Count > MaximumSelected ||
            plan.Targets.Any(t => t.Facts.Directory) && (tempLog is null || !IsTempBatch(plan) || plan.ResidueScope is not null) ||
            plan.ManualTemp && (plan.Authority != "SelectedPreview" || plan.Shader || plan.RecoverFiles || plan.Targets.Any(t => !IsManualGroup(t.Group))) ||
            !plan.ManualTemp && plan.Targets.Any(t => IsManualGroup(t.Group)))
        { throw new CleanerPreEffectRejectionException(CleanerPreEffectRejectionReason.InvalidPlan); }
        if (plan.Authority != "SelectedPreview" && !AutoMaintenance.ValidAuthority(plan.Authority)) { throw new IOException("CleanerAuthorityUnknown"); }
        var autoScope = plan.Authority == "SelectedPreview" ? null : AutoMaintenance.ResolveAuthority(plan.Authority, journalRoot);
        if (autoScope is not null && (plan.Shader || plan.Targets.Sum(target => target.Facts.Length) > AutoMaintenance.MaximumBytes || plan.Targets.Any(target => !AutoMaintenance.Candidate(target.Group, target.Name, target.Facts.Length, DateTimeOffset.FromFileTime(target.Facts.Written), DateTimeOffset.UtcNow, autoScope.NestedTemp)))) { throw new IOException("AutoScopeExceeded"); }
        if (plan.ResidueScope is not null && !plan.RecoverFiles) { throw new IOException("ResidueBackupRequired"); }
        if (plan.RecoverFiles && (!plan.Deep || plan.Authority != "SelectedPreview" || plan.Targets.Any(t => t.Facts.Length > UninstallFileRecovery.MaximumFileBytes) || plan.Targets.Sum(t => t.Facts.Length) > UninstallFileRecovery.MaximumPlanBytes)) { throw new IOException("RecoveryScopeOrBudgetRejected"); }
        var deleted = 0; var skipped = plan.Skipped.Count; var failed = 0; long logical = 0, allocated = 0; var details = new List<string>();
        var timer = Stopwatch.StartNew(); var journalVerified = false;
        using var individual = tempLog is null ? new MaintenanceJournal(journalRoot, plan.Id, plan.RecoverFiles ? UninstallFileRecovery.Action : plan.Deep ? "Dọn tệp Deep Storage đã chọn" : plan.Shader ? "Dọn NVIDIA Shader Cache đã chọn" : plan.ManualTemp ? "Dọn tệp thủ công đã chọn" : "Dọn Temp đã chọn", plan.Fingerprint, administrative) : null;
        var journal = individual ?? tempLog!.Begin(plan, journalRoot);
        if (plan.Authority != "SelectedPreview" && !AutoMaintenance.AuthorityCurrent(plan.Authority, journalRoot, journal))
        {
            journal.Append("Cancelled", "Quyền tự động đã thay đổi; không có tác động. Không dùng quyền đã thu hồi.");
            return new(0, plan.Targets.Count, 0, 0, 0, 0, true, "Cancelled", "Quyền tự động đã thay đổi; không xóa tệp.");
        }
        journal.Append("Authorized", $"Plan {plan.Id:N}; hash={plan.Fingerprint}; {plan.Targets.Count} mục; authority={plan.Authority}; bản sao tệp={plan.RecoverFiles}.");
        // One process check for this immutable batch, before opening any cleanup
        // target. A browser started since preview must leave the whole batch intact.
        if (BrowserBlockReason(plan.Targets.Select(target => target.Group), sourceBusy) is { } blocked)
        {
            // Skipped is a verified terminal receipt understood by history readers.
            // The result still distinguishes a blocked source from an ordinary skip.
            journal.Append("Skipped", blocked);
            return new(0, skipped + plan.Targets.Count, 0, 0, 0, null, true, "Blocked", blocked);
        }
        var volume = Path.GetPathRoot(resolveRoot(plan.Targets[0].Group))!;
        var singleVolume = plan.Targets.Select(t => Path.GetPathRoot(resolveRoot(t.Group))).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1;
        long? before = singleVolume ? Free(volume) : null;
        journal.Append("Started", "Đã bắt đầu. Mọi mục được mở lại độc quyền và đối chiếu trước tác động.");
        using var backupStop = CancellationTokenSource.CreateLinkedTokenSource(token); if (plan.RecoverFiles) { backupStop.CancelAfter(TimeSpan.FromSeconds(30)); }
        var outcomes = tempLog is null ? null : new string('-', plan.Targets.Count).ToCharArray();
        if (outcomes is not null)
        {
            var manifest = plan.Targets.Select(t => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
                $"{t.Group}|{t.Name}|{t.RootIdentity}|{t.Facts}"))));
            journal.Append("FileIntent", $"{plan.Id:N} " + string.Join(' ', manifest));
        }
        var cancelled = false; var processed = 0;
        foreach (var target in plan.Targets)
        {
            if (token.IsCancellationRequested || timer.Elapsed > TimeSpan.FromSeconds(30)) { skipped += plan.Targets.Count - processed; cancelled = true; break; }
            processed++; var attempted = false; var confirmed = false; var openingSource = true;
            try
            {
                if (target.Facts.Directory)
                {
                    using var parent = TempParent(target.Group, target.Name, resolveRoot, administrative);
                    openingSource = false;
                    using var folder = parent.EmptyDirectory(Path.GetFileName(target.Name), true, target.Group == ManualTempGroup, administrative && target.Group == WindowsTempGroup);
                    var facts = CleanerFileAccess.Query(folder.Handle);
                    // Removing approved children may change timestamps and directory metadata size.
                    // Require the same parent chain, volume, file ID, attributes and link count.
                    var original = target.Facts;
                    if (parent.Identity != target.RootIdentity ||
                        (facts with { Written = original.Written, Changed = original.Changed, Length = 0, Allocation = 0 }) != original)
                    { skipped++; outcomes![processed - 1] = 'S'; details.Add(target.Name + ": thư mục đã đổi"); continue; }
                    token.ThrowIfCancellationRequested();
                    if (!CleanerFileAccess.DeleteEmptyHeldDirectory(folder.Handle))
                    { skipped++; nonEmpty?.Invoke(); outcomes![processed - 1] = 'S'; details.Add(target.Name + ": còn nội dung"); continue; }
                    attempted = true;
                    folder.CloseFile();
                    if (!folder.Absent()) { throw new IOException("RemovalNotVerified"); }
                    deleted++; outcomes![processed - 1] = 'D'; continue;
                }
                using var root = new CleanerFileAccess(resolveRoot(target.Group), administrative: administrative); openingSource = false;
                using var file = root.Leaf(target.Name, true, plan.RecoverFiles, manualCleanup: plan.ManualTemp, accountTemp: plan.ManualTemp && target.Group == ManualTempGroup);
                var current = CleanerFileAccess.Query(file.Handle);
                if (autoScope is not null && !AutoMaintenance.Candidate(target.Group, target.Name, current.Length, DateTimeOffset.FromFileTime(current.Written), DateTimeOffset.UtcNow, autoScope.NestedTemp) || root.Identity != target.RootIdentity || current != target.Facts || !Regular(current, plan.ManualTemp && TempSource(target.Group)) || !(ResidueEligibility(plan.ResidueScope, target.Group, target.Name, current) ?? Eligibility(target.Group, target.Name, DateTimeOffset.FromFileTime(current.Written), DateTimeOffset.UtcNow)).StartsWith("Có thể", StringComparison.Ordinal))
                { skipped++; details.Add(target.Name + ": đổi sau xem trước/không an toàn"); if (outcomes is null) { journal.Append("Skipped", details[^1]); } else { outcomes[processed - 1] = 'S'; } continue; }
                token.ThrowIfCancellationRequested();
                if (plan.RecoverFiles) { UninstallFileRecovery.Capture(target, file.Handle, backupStop.Token, store: recoveryStore, ledger: journalRoot, journal: journal, installRoot: plan.ResidueScope is { } residue ? UninstallAnalysis.RootFor(residue, Path.Combine(resolveRoot(target.Group), target.Name)) : null, administrative: administrative); }
                if (outcomes is null) { journal.Append("FileIntent", target.Group + " · " + target.Name); }
                attempted = true;
                try { CleanerFileAccess.DeleteHeld(file.Handle); }
                catch (IOException error) when (outcomes is not null && error.Message == "DeleteRejected")
                {
                    // The kernel rejected the request. A successful disposition followed by
                    // a failed absence check remains uncertain and must still stop the run.
                    skipped++; outcomes[processed - 1] = 'S';
                    details.Add(target.Name + ": Windows từ chối xóa, giữ lại"); continue;
                }
                file.CloseFile();
                if (!file.Absent()) { throw new IOException("RemovalNotVerified"); }
                deleted++; logical = checked(logical + current.Length); allocated = checked(allocated + current.Allocation); confirmed = true;
                if (outcomes is null) { journal.Append("FileDeleted", $"{target.Group} · {target.Name} · {current.Length} bytes · allocation {current.Allocation}"); }
                else { outcomes[processed - 1] = 'D'; }
            }
            catch (OperationCanceledException) { skipped++; cancelled = true; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or CryptographicException)
            {
                if (confirmed) { details.Add(target.Name + ": đã xác nhận xóa nhưng nhật ký lỗi; dừng tác vụ"); }
                else if (attempted) { failed++; details.Add(target.Name + ": lỗi hoặc tác động chưa xác minh; không thử lại"); }
                else { retained?.Invoke(error); skipped++; details.Add(target.Name + ": " + RetainedReason(error, openingSource)); }
                try
                {
                    if (outcomes is null || attempted) { journal.Append(attempted ? "FileUncertain" : "Skipped", details[^1]); }
                    else { outcomes[processed - 1] = 'S'; }
                }
                catch (Exception journalError) when (journalError is IOException or UnauthorizedAccessException or CryptographicException)
                { return new(deleted, skipped + plan.Targets.Count - processed, failed, logical, allocated, Difference(before, Free(volume)), false, "RecoveryRequired", string.Join('\n', details)); }
                if (attempted) { skipped += plan.Targets.Count - processed; break; }
            }
        }
        var state = failed > 0 ? "RecoveryRequired" : cancelled ? "Cancelled" : skipped > 0 ? "Partial" : "Completed";
        var provisional = new CleanerResult(deleted, skipped, failed, logical, allocated, Difference(before, Free(volume)), true, state, string.Join('\n', details)) { Recoverable = plan.RecoverFiles };
        try
        {
            journal.Append(state, outcomes is null ? provisional.Summary :
                $"{provisional.Summary} · {plan.Id:N} · D=xóa, S=giữ, -=chưa xác nhận · {new string(outcomes)}");
            journalVerified = true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException) { state = "RecoveryRequired"; }
        return provisional with { JournalVerified = journalVerified, State = state };
    }
    internal static string RetainedReason(Exception error, bool source)
    {
        // Only exact codes authored by this boundary become explanations. Never
        // expose exception text, embedded paths, native status or inner errors.
        var reason = error switch
        {
            FileNotFoundException or DirectoryNotFoundException => "Mục hoặc thư mục chứa không còn tại vị trí đã kiểm tra; giữ nguyên mục này.",
            UnauthorizedAccessException or System.Security.SecurityException => "Windows từ chối quyền truy cập; giữ nguyên mục này.",
            ArgumentException => "Đường dẫn vượt giới hạn hoặc có thành phần không được hỗ trợ; giữ nguyên mục này.",
            IOException => error.Message switch
            {
                "AccountUnavailable" or "NormalAccountRequired" => "Hãy mở Nexalyt bằng quyền thường; giữ nguyên mục này.",
                "LocalPathRequired" or "LocalNtfsRequired" or "ConfiguredTempNotLocal" => "Chỉ hỗ trợ đường dẫn cục bộ trên ổ NTFS cố định; giữ nguyên mục này.",
                "UntrustedWriter" => "Quyền ghi cho tài khoản hoặc nhóm khác chưa đạt điều kiện an toàn; giữ nguyên mục này.",
                "UntrustedSecurity" => "Chưa xác minh được chủ sở hữu hoặc cấu trúc quyền; giữ nguyên mục này.",
                "SecurityUnavailable" => "Chưa đọc được thông tin quyền truy cập; giữ nguyên mục này.",
                "DirectoryRejected" or "ReparseRejected" => "Đường dẫn hoặc thuộc tính chưa đạt điều kiện an toàn; giữ nguyên mục này.",
                "InvalidRelativeTarget" or "InvalidComponent" or "ConfiguredTempUnrecognized" => "Đường dẫn vượt giới hạn hoặc có thành phần không được hỗ trợ; giữ nguyên mục này.",
                "SourceNotAllowed" or "CleanupSourceNotAllowed" or "BrowserCacheSourceNotAllowed" or "ConfiguredTempProtected" => "Nguồn này chưa được hỗ trợ cho dọn trực tiếp; giữ nguyên mục này.",
                "MetadataUnavailable" => "Không đọc được thông tin nhận dạng hoặc thuộc tính tệp; giữ nguyên mục này.",
                "TargetUnavailable" or "VolumeOpenFailed" or "BrowserCacheProfileUnavailable" => "Không mở được mục để kiểm tra; giữ nguyên mục này.",
                _ => "Chưa xác định được lý do chặn; giữ nguyên mục này."
            },
            _ => "Chưa xác định được lý do chặn; giữ nguyên mục này."
        };
        return (source ? "Chưa mở hoặc xác minh được nguồn." : "Chưa mở hoặc xác minh được tệp.") + " " + reason;
    }
    private static string? BrowserBlockReason(IEnumerable<string> groups, Func<string, bool>? sourceBusy)
    {
        var ids = groups.Where(BrowserCleanupSources.IsGroup).Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0) { return null; }
        try
        {
            // Tests inject only a busy-state observation; the production path
            // validates and deduplicates the fixed browser names inside this call.
            if (sourceBusy is null) { BrowserCleanupSources.AssertBrowserClosed(ids); }
            else if (ids.Any(sourceBusy)) { return BrowserMustClose; }
            return null;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return error is IOException && error.Message.StartsWith("BrowserCacheBrowserRunning:", StringComparison.Ordinal)
                ? BrowserMustClose : BrowserStateUnavailable;
        }
    }
    private static long? Free(string volume) { try { return MaintenanceInspection.Space(volume).Available; } catch (IOException) { return null; } }
    private static long? Difference(long? before, long? after) => before is { } b && after is { } a ? a - b : null;
}
