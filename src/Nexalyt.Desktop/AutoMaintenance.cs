using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nexalyt.Desktop;

internal sealed record AutoScope(int Version, bool AllowTemp, Guid Revision, long Sequence = 0)
{
    internal static AutoScope Default => new(1, false, Guid.Empty);
}
internal sealed record AutoStep(int Index, string Title, string State, string Detail)
{
    public string DisplayState => State switch { "Completed" => "Hoàn thành", "Partial" => "Một phần", "Cancelled" => "Đã dừng", "Skipped" => "Bỏ qua", "Failed" => "Thất bại", "RecoveryRequired" => "Chưa xác minh", _ => State };
    public string Accent => State switch { "Failed" or "RecoveryRequired" or "Chưa xác minh" => "#FF929A", "Partial" or "Một phần" => "#EBC579", "Completed" or "Hoàn thành" or "Đã lưu" => "#62DFB9", "Cancelled" or "Bỏ qua" or "Chờ" => "#A2B7CA", _ => "#79DAE9" };
}
internal sealed record AutoResult(string State, int Deleted, int Skipped, int Failed, long LogicalBytes, long AllocatedBytes,
    bool JournalVerified, string Summary, string Details, IReadOnlyList<AutoStep> Steps);
// Fixed workflow over existing scanner/preview/executor/history. No second cleaner or automatic privileged actions.
internal static class AutoMaintenance
{
    internal const string ProfileAction = "Auto Maintenance · Cấu hình";
    internal const long MaximumBytes = 256L * 1024 * 1024;
    private const string Prefix = "AutoTemp/v1/";
    private static readonly JsonSerializerOptions Json = new() { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 4 };
    internal static string Digest(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private const string ScopeMarker = "AutoScope:";
    private static List<(AutoScope Scope, bool Complete)> Scopes(string directory)
    {
        var results = new List<(AutoScope, bool)>();
        foreach (var entry in MaintenanceJournal.ReadAction(directory, ProfileAction))
        {
            var text = entry.Evidence; var offset = text.IndexOf(ScopeMarker, StringComparison.Ordinal);
            if (offset >= 0) { text = text[(offset + ScopeMarker.Length)..]; }
            var scope = JsonSerializer.Deserialize<AutoScope>(text, Json);
            if (scope is not { Version: 1, Sequence: > 0 and < long.MaxValue } || scope.Revision == Guid.Empty) { throw new IOException("Cấu hình tự động chưa xác minh; không dùng lại quyền xóa cũ."); }
            results.Add((scope, entry.State == "Completed"));
        }
        return results;
    }
    internal static AutoScope Load(string directory)
    {
        var scopes = Scopes(directory); if (scopes.Count == 0) { return AutoScope.Default; }
        var newest = scopes.OrderByDescending(entry => entry.Scope.Sequence).First();
        if (!newest.Complete || scopes.Count(entry => entry.Scope.Sequence == newest.Scope.Sequence) != 1) { throw new IOException("Cấu hình tự động mới nhất chưa xác minh; lưu lại phạm vi trước khi chạy."); }
        return newest.Scope;
    }
    internal static AutoScope Save(string directory, bool allowTemp)
    {
        var id = Guid.NewGuid();
        using var journal = new MaintenanceJournal(directory, id, ProfileAction, Digest($"AutoProfile/v1|{id:N}|{allowTemp}"));
        // Existing global journal lock serializes configuration generations, independent of wall-clock changes.
        var existing = Scopes(directory); var sequence = existing.Count == 0 ? 1 : checked(existing.Max(entry => entry.Scope.Sequence) + 1);
        var scope = new AutoScope(1, allowTemp, id, sequence); var text = JsonSerializer.Serialize(scope);
        journal.Append("Authorized", ScopeMarker + text);
        journal.Append("Completed", text); return scope;
    }
    internal static string ProfileDescription(string evidence)
    {
        try
        {
            var scope = JsonSerializer.Deserialize<AutoScope>(evidence, Json);
            return scope is { Version: 1 } ? scope.AllowTemp
                ? "Đã lưu quyền dọn Temp tự động: .tmp/.temp ở gốc Temp tài khoản, ít nhất 30 ngày; tối đa 40 tệp / 256 MiB. Không Undo; tác vụ rủi ro giữ nguyên."
                : "Đã lưu chế độ chỉ kiểm tra; không cấp quyền xóa tự động."
                : "Cấu hình thuộc phiên bản chưa được hỗ trợ; không tự sử dụng quyền xóa.";
        }
        catch (JsonException) { return evidence; }
    }
    internal static bool ValidAuthority(string authority) => authority.StartsWith(Prefix, StringComparison.Ordinal) &&
        Guid.TryParseExact(authority[Prefix.Length..], "N", out var id) && id != Guid.Empty;
    internal static bool AuthorityCurrent(string authority, string directory)
    {
        if (!ValidAuthority(authority)) { return false; }
        var scope = Load(directory); return scope.AllowTemp && authority == Prefix + scope.Revision.ToString("N");
    }
    internal static bool Candidate(string group, string name, long bytes, DateTimeOffset modified, DateTimeOffset now) =>
        group == "Temp tài khoản" && CleanerFileAccess.Component(name) && Path.GetExtension(name).ToLowerInvariant() is ".tmp" or ".temp" &&
        bytes is >= 0 and <= MaximumBytes && modified <= now.AddDays(-30);
    internal static Task<AutoResult> RunAsync(AutoScope expected, IProgress<AutoStep> progress, CancellationToken token) =>
        RunCoreAsync(expected, MaintenanceInspection.ScanAutoAsync, SafeCleaner.Root, MaintenanceJournal.DefaultRoot, progress, token);
    // Test delegates supply owned fixture sources only; production roots/store/scanner remain fixed above.
    internal static async Task<AutoResult> RunCoreAsync(AutoScope expected, Func<CancellationToken, Task<MaintenanceSnapshot>> scan,
        Func<string, string> resolveRoot, string journalRoot, IProgress<AutoStep> progress, CancellationToken token)
    {
        var id = Guid.NewGuid(); var state = "Completed"; var deleted = 0; var skipped = 0; var failed = 0;
        long logical = 0, allocated = 0; var details = new List<string>(); var summary = ""; var changed = false;
        var steps = new AutoStep?[4]; var stage = 0;
        string[] titles = ["Kiểm tra", "Chọn tác vụ", "Dọn Temp", "Kết quả & lịch sử"];
        void Step(int index, string title, string status, string detail) { stage = index; var item = new AutoStep(index, title, status, detail); steps[index] = item; progress.Report(item); details.Add(title + ": " + status + " · " + detail); }
        try
        {
            token.ThrowIfCancellationRequested(); var scope = Load(journalRoot);
            if (scope != expected) { throw new IOException("Cấu hình đã đổi. Tải lại cấu hình trước khi bắt đầu."); }
            Step(0, "Kiểm tra", "Đang chạy", "Chỉ đọc metadata Temp · tối đa 5.000 mục / 12 giây.");
            var snapshot = await scan(token); token.ThrowIfCancellationRequested();
            Step(0, "Kiểm tra", snapshot.Partial ? "Một phần" : "Hoàn thành", $"{snapshot.Groups.Sum(row => row.Files)} tệp đã quan sát; không suy ra mọi tệp có thể xóa.");
            details.AddRange(snapshot.Groups.Take(8).Select(row => row.Group + ": " + row.State));
            if (snapshot.Partial) { state = "Partial"; }
            Step(1, "Chọn tác vụ", "Đang chạy", "Đối chiếu phạm vi đã lưu và điều kiện an toàn.");
            if (!scope.AllowTemp)
            {
                Step(1, "Chọn tác vụ", "Bỏ qua", "Chưa được cấp quyền dọn Temp tự động.");
                Step(2, "Dọn Temp", "Bỏ qua", "Giữ nguyên dữ liệu; chỉ kiểm tra."); summary = "Đã kiểm tra; chưa được cấp quyền dọn nên không xóa tệp.";
            }
            else
            {
                var selected = new List<MaintenanceFile>(40); long bytes = 0;
                foreach (var file in snapshot.Largest.Take(40))
                {
                    if (!Candidate(file.Group, file.Name, file.Bytes, file.LastWriteUtc, DateTimeOffset.UtcNow) || bytes + file.Bytes > MaximumBytes) { skipped++; continue; }
                    selected.Add(file); bytes += file.Bytes;
                }
                Step(1, "Chọn tác vụ", "Hoàn thành", $"{selected.Count} ứng viên trong giới hạn; Bin, NVIDIA cache, Repair và Startup giữ nguyên.");
                if (selected.Count == 0)
                { state = snapshot.Partial ? "Partial" : "Skipped"; Step(2, "Dọn Temp", "Bỏ qua", "Không có ứng viên đủ điều kiện trong phần đã đọc."); summary = "Không có tác vụ dọn phù hợp; dữ liệu được giữ nguyên."; }
                else
                {
                    var preview = SafeCleaner.PreviewCore(selected, false, resolveRoot); skipped += preview.Skipped.Count;
                    if (preview.Targets.Count == 0)
                    { state = "Partial"; Step(2, "Dọn Temp", "Bỏ qua", "Ứng viên không vượt qua kiểm tra handle/quyền/định danh; giữ nguyên."); summary = "Không có tệp vượt qua kiểm tra an toàn; không xóa."; }
                    else
                    {
                        token.ThrowIfCancellationRequested();
                        if (Load(journalRoot) != scope) { throw new IOException("Quyền tự động đã đổi trước tác động; không xóa."); }
                        var plan = new CleanerPlan(preview.Targets, preview.Skipped, false, Prefix + scope.Revision.ToString("N"));
                        Step(2, "Dọn Temp", "Đang chạy", $"Đối chiếu lại từng tệp trước khi xóa · {plan.Targets.Count} mục.");
                        var result = SafeCleaner.ExecuteCore(plan, journalRoot, resolveRoot, token);
                        deleted = result.Deleted; skipped += result.Skipped - preview.Skipped.Count; failed = result.Failed;
                        logical = result.LogicalBytes; allocated = result.AllocatedBytes; changed = deleted > 0;
                        state = result.State == "Cancelled" && changed ? "Partial" : result.State;
                        if (snapshot.Partial && state == "Completed") { state = "Partial"; }
                        if (!result.JournalVerified) { state = "RecoveryRequired"; }
                        summary = result.Summary; details.Add(result.Details);
                        Step(2, "Dọn Temp", state, $"Xác nhận mất {deleted} tệp · {MaintenanceInspection.Size(logical)} nội dung; bỏ qua {result.Skipped}, lỗi/chưa rõ {failed}.");
                    }
                }
            }
        }
        catch (OperationCanceledException)
        { state = changed ? "Partial" : "Cancelled"; summary = changed ? "Đã dừng sau một phần tác vụ; giữ nguyên số tệp đã xác nhận xóa." : "Đã hủy; không có tệp nào được xác nhận xóa."; Step(stage, titles[stage], state, summary); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or CryptographicException or JsonException or ArgumentException)
        { state = changed ? "RecoveryRequired" : "Failed"; summary = "Chưa hoàn tất/xác minh. Không tự nâng quyền hoặc chạy lại."; details.Add(error.Message); Step(stage, titles[stage], state, summary); }
        var verified = false;
        try
        {
            Step(3, "Kết quả & lịch sử", "Đang ghi", "Lưu vào nhật ký bảo trì hiện có; không tự chạy tác vụ khác.");
            // Cleaner logs effects first. Summarize only after its exclusive journal lock has been released.
            using var journal = new MaintenanceJournal(journalRoot, id, "Auto Maintenance", Digest($"Auto/v1|{id:N}|{expected}"));
            journal.Append("Started", "Tổng kết lượt tự động; tác động dọn tệp có nhật ký riêng trước tác động.");
            var evidence = $"{state}: {summary}\nĐã xóa {deleted}; bỏ qua {skipped}; lỗi/chưa rõ {failed}; nội dung {logical} bytes; allocation {allocated} bytes. Không khẳng định toàn bộ allocation là dung lượng trống toàn ổ tăng. Không Undo.\n" + string.Join('\n', details);
            journal.Append(state is "Completed" or "Partial" or "Cancelled" or "Failed" or "Skipped" ? state : "RecoveryRequired", evidence[..Math.Min(evidence.Length, 2900)]);
            verified = true; Step(3, "Kết quả & lịch sử", "Đã lưu", "Nhật ký bảo trì đã ghi bền vững.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or System.Security.SecurityException)
        { state = "RecoveryRequired"; summary += " Nhật ký tổng kết chưa xác minh; xem lịch sử trước khi chạy lại."; Step(3, "Kết quả & lịch sử", "Chưa xác minh", "Không báo hoàn tất khi chưa lưu được kết quả."); }

        for (var index = 0; index < steps.Length; index++)
        {
            steps[index] ??= new(index, titles[index], "Bỏ qua", "Không chạy trong lượt này.");
            if (steps[index]!.State is "Đang chạy" or "Đang ghi") { steps[index] = steps[index]! with { State = state == "Cancelled" ? "Đã dừng" : "Chưa hoàn tất" }; }
        }
        return new(state, deleted, skipped, failed, logical, allocated, verified, summary, string.Join('\n', details), steps.Select(step => step!).ToArray());
    }
}
