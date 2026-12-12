using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace Nexalyt.Desktop;

// Selected residue only. Reuses the authenticated broker, held-file Cleaner,
// private DPAPI backups and journal. No commands, recursive deletion or ACL repair.
internal static class UninstallFileHelper
{
    internal sealed record FileEvidence(string Path, long Bytes, DateTimeOffset Modified);
    private sealed record Request(string Operation, string User, DateTimeOffset At, InstalledApplication? App,
        string[] DataRoots, FileEvidence[] Before, FileEvidence[] Selected, CleanerTarget[] Targets, FileRecoveryReceipt? Recovery)
    { public FileRecoveryReceipt[]? Directories { get; init; } }
    private sealed record Reply(string State, string Digest, CleanerTarget[] Targets, string[] Skipped, CleanerResult? Result, string Detail);
    private const int MaximumMessage = 1024 * 1024;
    private static async Task WriteAsync(Stream stream, string text, CancellationToken token)
    {
        var bytes = Encoding.UTF8.GetBytes(text); if (bytes.Length > MaximumMessage) { throw new IOException("FileRequestTooLarge"); }
        await RegistryMaintenanceHelper.WriteAsync(stream, bytes.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), token);
        for (var offset = 0; offset < bytes.Length; offset += 6000)
        { await RegistryMaintenanceHelper.WriteAsync(stream, Convert.ToBase64String(bytes, offset, Math.Min(6000, bytes.Length - offset)), token); }
    }
    private static async Task<string> ReadAsync(Stream stream, CancellationToken token)
    {
        var header = await RegistryMaintenanceHelper.ReadAsync(stream, token);
        if (!int.TryParse(header, out var length) || length is < 1 or > MaximumMessage) { throw new IOException("FileRequestSizeRejected"); }
        using var output = new MemoryStream(length);
        while (output.Length < length)
        {
            var part = Convert.FromBase64String(await RegistryMaintenanceHelper.ReadAsync(stream, token));
            if (part.Length != Math.Min(6000, length - output.Length)) { throw new IOException("FileRequestFrameRejected"); }
            output.Write(part);
        }
        return new UTF8Encoding(false, true).GetString(output.ToArray());
    }
    private static FileEvidence Evidence(StorageEntry entry) => new(entry.Path, entry.Bytes, entry.Modified);
    private static Request NewRequest(string operation, UninstallBaseline baseline, IReadOnlyList<StorageEntry> selected, CleanerPlan? plan = null)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var paths = selected.Select(row => row.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return new(operation, identity.User!.Value, plan?.At ?? DateTimeOffset.UtcNow, baseline.App, baseline.DataRoots.ToArray(),
            baseline.Before?.Files is UninstallEvidenceIndex index
                ? selected.Where(row => index.Matches(row.Path, row.Bytes, row.Modified)).Select(Evidence).ToArray()
                : baseline.Before?.Files.Where(row => paths.Contains(row.Path)).Select(Evidence).ToArray() ?? [], selected.Select(Evidence).ToArray(), plan?.Targets.ToArray() ?? [], null);
    }
    internal static bool NeedsAdministrator(IEnumerable<StorageEntry> selected)
    {
        foreach (var row in selected)
        {
            try { using var root = new CleanerFileAccess(Path.GetDirectoryName(row.Path)!); using var handle = root.Leaf(Path.GetFileName(row.Path), true); }
            catch (IOException error) when (CleanerFileAccess.IsAccessDenied(error)) { return true; }
            catch (UnauthorizedAccessException) { return true; }
            catch (System.ComponentModel.Win32Exception error) when (error.NativeErrorCode == 5) { return true; }
        }
        return false;
    }
    internal static async Task<CleanerPlan> PreviewAsync(UninstallBaseline baseline, IReadOnlyList<StorageEntry> selected)
    {
        var reply = await RunAsync(NewRequest("Preview", baseline, selected));
        if (reply.State != "Previewed") { throw new IOException(reply.Detail); }
        return new(reply.Targets, reply.Skipped, false, recoverFiles: true, residueScope: baseline, administrative: true);
    }
    internal static async Task<CleanerResult> ExecuteAsync(CleanerPlan plan, UninstallBaseline baseline)
    {
        if (!plan.Administrative || !plan.RecoverFiles || Interlocked.Exchange(ref plan.Used, 1) != 0) { throw new IOException("AdministrativePreviewRequired"); }
        var selected = plan.Targets.Select(target => new StorageEntry(Path.Combine(SafeCleaner.Root(target.Group), target.Name), false, target.Facts.Length,
            DateTimeOffset.FromFileTime(target.Facts.Written), new("Review", "Đã xem trước", true))).ToArray();
        var reply = await RunAsync(NewRequest("Delete", baseline, selected, plan));
        return AccountPreviewSkips(plan, reply.Result ?? throw new IOException(reply.Detail));
    }
    internal static CleanerResult AccountPreviewSkips(CleanerPlan plan, CleanerResult result) => result with
    {
        Skipped = checked(result.Skipped + plan.Skipped.Count),
        State = result.State == "Completed" && plan.Skipped.Count > 0 ? "Partial" : result.State,
        Details = string.Join('\n', plan.Skipped.Concat(result.Details.Length == 0 ? [] : new[] { result.Details }))
    };
    internal static async Task RestoreAsync(FileRecoveryReceipt receipt)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var request = new Request("Restore", identity.User!.Value, DateTimeOffset.UtcNow, null, [], [], [], [], receipt);
        var reply = await RunAsync(request);
        if (reply.State != "Restored") { throw new IOException(reply.Detail); }
    }
    internal static async Task<CleanerResult> PruneDirectoriesAsync(UninstallBaseline baseline, IReadOnlyList<StorageEntry> witnesses, IReadOnlyList<FileRecoveryReceipt> directories)
    {
        if (directories.Count is < 1 or > 40 || witnesses.Count is < 1 or > 40) { throw new IOException("DirectoryBatchRejected"); }
        var request = NewRequest("PruneDirectory", baseline, witnesses) with { Directories = directories.ToArray() };
        var reply = await RunAsync(request);
        if (reply.State != "Pruned" || reply.Result is not { JournalVerified: true } result || result.Deleted + result.Skipped + result.Failed != directories.Count) { throw new IOException("DirectoryBatchUnverified"); }
        return result;
    }
    private static async Task<Reply> RunAsync(Request request)
    {
        using var identity = WindowsIdentity.GetCurrent();
        if (new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) { throw new IOException("NormalUiRequired"); }
        var exe = Path.Combine(AppContext.BaseDirectory, "Nexalyt.exe"); WindowsRepair.AssertInstalled(exe);
        var payload = JsonSerializer.Serialize(request); var digest = StartupManager.Hash(payload);
        // Close the consent receipt before the helper reads the complete recovery
        // catalog. A live exclusive writer would otherwise make that catalog
        // unverifiable. Keep authorization and verified effects distinct.
        RecordAdministrativeEvent(MaintenanceJournal.DefaultRoot, "Completed", digest, request.Operation + " · " + (request.App?.Name ?? request.Recovery?.Name) + " · đã xác nhận đúng phạm vi; chưa kiểm chứng kết quả.", authorization: true);
        using var parent = Process.GetCurrentProcess(); var nonce = Guid.NewGuid();
        using var pipe = new NamedPipeServerStream("Nexalyt-AppFiles-" + nonce.ToString("N"), PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var start = new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Environment.SystemDirectory };
        foreach (var argument in new[] { "--uninstall-file-helper", nonce.ToString("N"), parent.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), parent.StartTime.ToUniversalTime().Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) }) { start.ArgumentList.Add(argument); }
        Process? child = null;
        try
        {
            child = await AdministrationSession.StartHelperAsync(start);
            using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(2)); await pipe.WaitForConnectionAsync(stop.Token);
            if (!IntelCpuLiveSession.IsOwnedPipePeer(pipe, child.Id)) { throw new IOException("AdministrativeFilePeerMismatch"); }
            await WriteAsync(pipe, payload, stop.Token);
            var reply = JsonSerializer.Deserialize<Reply>(await ReadAsync(pipe, stop.Token)) ?? throw new IOException("AdministrativeFileReplyMissing");
            await AdministrationSession.WaitForHelperExitAsync(child, stop.Token);
            if (reply.Digest != digest || AdministrationSession.HelperExitCode(child) != 0 || reply.State == "Rejected") { throw new IOException(reply.Detail); }
            RecordAdministrativeEvent(MaintenanceJournal.DefaultRoot, "Completed", digest, reply.State + " · " + reply.Detail); return reply;
        }
        catch (Exception error) when (error is IOException or OperationCanceledException or System.ComponentModel.Win32Exception)
        { RecordAdministrativeEvent(MaintenanceJournal.DefaultRoot, "RecoveryRequired", digest, "Chưa xác minh tác vụ quản trị; đọc lại lịch sử và trạng thái trước khi thử tiếp."); throw; }
        finally { pipe.Dispose(); if (child is not null) { await AdministrationSession.WaitForHelperExitAsync(child); child.Dispose(); } }
    }
    internal static void RecordAdministrativeEvent(string ledger, string state, string digest, string detail, bool authorization = false)
    {
        using var journal = new MaintenanceJournal(ledger, Guid.NewGuid(), authorization ? "Ứng dụng · xác nhận tệp quản trị" : "Ứng dụng · tệp quản trị", digest);
        journal.Append(state, detail + " · " + digest);
    }
    private static UninstallBaseline ValidateScope(Request request)
    {
        if (request.DataRoots is null || request.Before is null || request.Selected is null || request.Targets is null || request.App is not { RealEntry: true } app || request.Selected.Length is < 1 or > 40 || request.Before.Length != request.Selected.Length || request.Targets.Length > 40)
        { throw new IOException("AdministrativeFileScopeRejected"); }
        var roots = UninstallAnalysis.EvidenceRoots(app, request.DataRoots);
        var before = request.Before.Select(row => new StorageEntry(row.Path, false, row.Bytes, row.Modified, new("Review", "Ghi nhận trước gỡ", true))).ToArray();
        var baseline = new UninstallBaseline(app, request.At, new(request.At, roots, before, [], before.Length, before.Length, before.Sum(row => row.Bytes), 0, true, false, "Phạm vi đã chọn", TimeSpan.Zero, []), [], "Phạm vi đã chọn") { DataRoots = request.DataRoots };
        if (request.Selected.Select(row => row.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() != request.Selected.Length ||
            request.Selected.Any(row => !UninstallAnalysis.ResidueMatches(baseline, row.Path, row.Bytes, row.Modified))) { throw new IOException("AdministrativeFileEvidenceRejected"); }
        var apps = StartupManager.Applications(true);
        if (!UninstallAnalysis.ConfirmedAbsent(app, apps) || !UninstallAnalysis.Exclusive(app, apps, request.DataRoots)) { throw new IOException("ApplicationChanged"); }
        return baseline;
    }
    internal static string DescribeFailure(Exception error) => error.Message switch
    {
        "ApplicationChanged" => "Ứng dụng còn đăng ký hoặc phạm vi dùng chung. Kiểm tra sau gỡ lại; chưa xóa.",
        "AdministrativeFileEvidenceRejected" or "AdministrativePreviewChanged" => "Tệp không khớp bản ghi trước gỡ/xem trước. Kiểm tra lại trước khi dọn.",
        "AdministrativeFileConsentExpired" => "Xem trước đã hết hạn. Xem trước lại và xác nhận đúng tệp.",
        "AdministrativeRecoveryNotAuthorized" => "Không tìm thấy bản khôi phục khớp trong nhật ký riêng. Giữ nguyên dữ liệu.",
        _ => SafeCleaner.RetainedReason(error, false) + " · giữ dữ liệu, kiểm tra Chi tiết và Lịch sử."
    };
    internal static async Task<int> HelperAsync(string[] args)
    {
        if (args is not ["--uninstall-file-helper", var nonce, var pidText, var ticksText] || !Guid.TryParseExact(nonce, "N", out var id) || !int.TryParse(pidText, out var pid) || !long.TryParse(ticksText, out var ticks)) { return 2; }
        using var identity = WindowsIdentity.GetCurrent();
        if (identity.User is null || identity.IsSystem || !new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) { return 3; }
        WindowsRepair.AssertInstalled(Environment.ProcessPath!);
        using var parent = Process.GetProcessById(pid); using var self = Process.GetCurrentProcess();
        if (parent.StartTime.ToUniversalTime().Ticks != ticks || parent.SessionId != self.SessionId || !string.Equals(parent.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) { return 4; }
        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var pipe = new NamedPipeClientStream(".", "Nexalyt-AppFiles-" + id.ToString("N"), PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(10000, stop.Token);
        if (!RegistryMaintenanceHelper.GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var server) || server != (uint)pid) { return 5; }
        var payload = await ReadAsync(pipe, stop.Token); var digest = StartupManager.Hash(payload);
        try
        {
            var request = JsonSerializer.Deserialize<Request>(payload) ?? throw new IOException("AdministrativeFileRequestMissing");
            if (request.DataRoots is null || request.Selected is null || request.Before is null || request.Targets is null || request.DataRoots.Length > 8 || request.Selected.Length > 40 || request.Before.Length > 40 || request.Targets.Length > 40 || request.Selected.Any(row => row is null || row.Bytes < 0 || row.Bytes > UninstallFileRecovery.MaximumFileBytes || row.Path != Path.GetFullPath(row.Path)) || request.Before.Any(row => row is null) || request.Targets.Any(target => target is null || target.Facts is null) || request.User != identity.User.Value || request.At > DateTimeOffset.UtcNow.AddSeconds(10) || DateTimeOffset.UtcNow - request.At > TimeSpan.FromMinutes(5)) { throw new IOException("AdministrativeFileConsentExpired"); }
            Reply reply;
            if (request.Operation == "Restore" && request.Recovery is { RequiresAdministrator: true } recovery && request.Selected.Length == 0 && request.Targets.Length == 0)
            {
                if (!UninstallFileRecovery.Pending(MaintenanceJournal.DefaultRoot, true).Contains(recovery)) { throw new IOException("AdministrativeRecoveryNotAuthorized"); }
                UninstallFileRecovery.Restore(recovery, token: stop.Token, administrative: true);
                reply = new("Restored", digest, [], [], null, "Đã tạo lại tệp và đọc lại hash khớp; bản sao còn nguyên.");
            }
            else
            {
                var baseline = ValidateScope(request);
                if (request.Operation == "PruneDirectory" && request.Targets.Length == 0 && request.Recovery is null && request.Directories is { Length: > 0 and <= 40 } directories && directories.All(row => row is { Directory: true }) && directories.Select(row => row.Id).Distinct().Count() == directories.Length)
                {
                    foreach (var directory in directories)
                    {
                        var path = Path.Combine(DeepStorage.ResolveRoot(directory.Group), directory.Name);
                        if (directory.InstallRoot != UninstallAnalysis.RootFor(baseline, path) || !request.Selected.Any(row => UninstallAnalysis.Within(row.Path, path) && !row.Path.Equals(path, StringComparison.OrdinalIgnoreCase))) { throw new IOException("DirectoryScopeRejected"); }
                    }
                    var deleted = 0;
                    using var directoryJournal = new MaintenanceJournal(MaintenanceJournal.DefaultRoot, Guid.NewGuid(), UninstallFileRecovery.Action, digest, true);
                    directoryJournal.Append("Started", "Chỉ dọn tối đa 40 thư mục đã xem trước nếu rỗng; có thông tin khôi phục.");
                    foreach (var directory in directories)
                    { if (UninstallFileRecovery.DeleteEmptyDirectory(directory with { RequiresAdministrator = true }, MaintenanceJournal.DefaultRoot, true, directoryJournal, stop.Token)) { deleted++; } }
                    directoryJournal.Append("Completed", $"Thư mục: {deleted} đã dọn, {directories.Length - deleted} giữ lại.");
                    reply = new("Pruned", digest, [], [], new(deleted, directories.Length - deleted, 0, 0, 0, null, true, "Completed", "Đã kiểm tra đúng các thư mục rỗng đã xác nhận."), "Đã kiểm tra thư mục rỗng.");
                }
                else if (request.Operation == "Preview" && request.Targets.Length == 0)
                {
                    var plan = SafeCleaner.PreviewCore(request.Selected.Select(row => new MaintenanceFile(DeepStorage.Group(Path.GetDirectoryName(row.Path)!), Path.GetFileName(row.Path), row.Bytes, row.Modified)), false, SafeCleaner.Root, residueScope: baseline, administrative: true);
                    reply = new("Previewed", digest, plan.Targets.ToArray(), plan.Skipped.ToArray(), null, "Đã kiểm tra quyền và đối chiếu tệp; chưa xóa.");
                }
                else if (request.Operation == "Delete" && request.Targets.Length == request.Selected.Length)
                {
                    if (request.Targets.Any(target => !request.Selected.Any(row => row.Path.Equals(Path.Combine(SafeCleaner.Root(target.Group), target.Name), StringComparison.OrdinalIgnoreCase) && row.Bytes == target.Facts.Length && row.Modified.ToFileTime() == target.Facts.Written))) { throw new IOException("AdministrativePreviewChanged"); }
                    var plan = new CleanerPlan(request.Targets, [], false, recoverFiles: true, residueScope: baseline, administrative: true);
                    var result = SafeCleaner.ExecuteCore(plan, MaintenanceJournal.DefaultRoot, SafeCleaner.Root, stop.Token, administrative: true);
                    reply = new("Completed", digest, [], [], result, result.Summary);
                }
                else { throw new IOException("AdministrativeFileOperationRejected"); }
            }
            await WriteAsync(pipe, JsonSerializer.Serialize(reply), stop.Token); return 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException or JsonException or ArgumentException)
        { await WriteAsync(pipe, JsonSerializer.Serialize(new Reply("Rejected", digest, [], [], null, DescribeFailure(error))), stop.Token); return 7; }
    }
}
