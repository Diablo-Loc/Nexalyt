using System.IO;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace Nexalyt.Desktop;

internal sealed record AutoScope(int Version, bool AllowTemp, Guid Revision, long Sequence = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Profile = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool GameMode = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? PowerPlan = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Services = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool CheckWindows = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool RepairDetected = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool NestedTemp = false)
{
    internal static AutoScope Default => new(1, false, Guid.Empty);
}
internal sealed record AutoApproval(AutoScope Scope, TweakReceipt? Tweak, PowerReceipt? Power, ServiceProfilePreview? Services, string Notes, bool Unavailable)
{
    public bool NeedsConfirmation => Scope.CheckWindows || Power is not null || Services is { Receipts.Length: > 0 };
    public bool Confirmed { get; init; }
    internal RecommendedAuthority? Recommended { get; init; }
}
internal sealed record RecommendedAuthority(int Version, Guid Run, AutoScope Saved, AutoScope Scope, DateTimeOffset At, bool Confirmed);
internal sealed record RecommendedClaim(int Version, Guid Run, Guid Nonce, string Authorization);
internal sealed record AutoStep(int Index, string Title, string State, string Detail)
{
    public string DisplayState => State switch { "Completed" => "Hoàn thành", "Partial" => "Một phần", "Cancelled" => "Đã dừng", "Skipped" => "Bỏ qua", "Failed" => "Thất bại", "RecoveryRequired" => "Chưa xác minh", _ => State };
    public string Accent => State switch { "Failed" or "RecoveryRequired" or "Chưa xác minh" => "#FF929A", "Partial" or "Một phần" => "#EBC579", "Completed" or "Hoàn thành" or "Đã lưu" => "#62DFB9", "Cancelled" or "Bỏ qua" or "Chờ" => "#A2B7CA", _ => "#79DAE9" };
}
internal sealed record AutoResult(string State, int Deleted, int Skipped, int Failed, long LogicalBytes, long AllocatedBytes,
    bool JournalVerified, string Summary, string Details, IReadOnlyList<AutoStep> Steps)
{
    public double ElapsedSeconds { get; init; }
    public long? AvailableBefore { get; init; }
    public long? AvailableAfter { get; init; }
    public int Adjusted { get; init; }
    public bool RestartRequired { get; init; }
    public string Measurements => AvailableBefore is { } before && AvailableAfter is { } after
        ? $"Trống ổ Windows: {MaintenanceInspection.Size(before)} → {MaintenanceInspection.Size(after)} · chênh lệch quan sát {MaintenanceInspection.Size(after - before)}. Bao gồm hoạt động ứng dụng khác; không quy toàn bộ cho Nexalyt."
        : "Chưa đủ số đo dung lượng trống trước/sau; chỉ dùng kết quả xóa từng tệp đã xác minh.";
}
internal sealed record MaintenanceFollowup(Guid Run, long Generation, DateTimeOffset Started, DateTimeOffset? Boot,
    string Phase, string State, int Deleted, long Bytes, int Adjusted, bool Restart, string Pending, DateTimeOffset? CheckedBoot = null, string Report = "");
// Checkpoints use the existing account-protected history. They contain no executable work or replay authority.
internal static class MaintenanceFollowups
{
    internal const string Action = "Auto Maintenance · Theo dõi";
    private static readonly JsonSerializerOptions Json = new() { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    internal static MaintenanceFollowup? Load(string directory)
    {
        var rows = MaintenanceJournal.ReadAction(directory, Action);
        var records = rows.Select(row =>
        {
            if (row.State != "Completed") { throw new IOException("FollowupHistoryUnverified"); }
            var record = JsonSerializer.Deserialize<MaintenanceFollowup>(row.Evidence, Json) ?? throw new IOException("FollowupInvalid");
            Validate(record); return record;
        }).ToArray();
        if (records.Length == 0) { return null; }
        var generation = records.Max(r => r.Generation); var current = records.Where(r => r.Generation == generation).ToArray();
        if (current.Select(r => r.Run).Distinct().Count() != 1 || current.Count(r => r.Phase == "Prepared") != 1 || current.Count(r => r.Phase == "Final") > 1)
        { throw new IOException("FollowupSequenceAmbiguous"); }
        return current.OrderByDescending(r => r.Phase == "Rechecked" ? 2 : r.Phase == "Final" ? 1 : 0).ThenByDescending(r => r.CheckedBoot).First();
    }
    private static void Validate(MaintenanceFollowup record)
    {
        if (record.Run == Guid.Empty || record.Generation <= 0 || record.Generation == long.MaxValue || record.Phase is not ("Prepared" or "Final" or "Rechecked") ||
            record.Deleted is < 0 or > 40 || record.Bytes is < 0 or > AutoMaintenance.MaximumBytes || record.Adjusted < 0 || record.State is null || record.Pending is null || record.Report is null || record.State.Length > 80 ||
            record.Pending.Length > 900 || record.Report.Length > 1000 || record.Boot > record.Started || record.Phase == "Rechecked" && record.CheckedBoot is null)
        { throw new IOException("FollowupInvalid"); }
    }
    internal static MaintenanceFollowup Prepare(string directory, Guid run, DateTimeOffset? boot, AutoScope scope)
    {
        using var journal = new MaintenanceJournal(directory, Guid.NewGuid(), Action, AutoMaintenance.Digest(run.ToString("N") + "/prepared"));
        var previous = Load(directory); var generation = checked((previous?.Generation ?? 0) + 1);
        var record = new MaintenanceFollowup(run, generation, DateTimeOffset.UtcNow, boot, "Prepared", "Started", 0, 0, 0, false,
            $"Đã chọn Temp={scope.AllowTemp}, Windows={scope.CheckWindows}, cấu hình nâng cao={scope.GameMode || scope.PowerPlan is not null || scope.Services is not null}. Nếu thiếu tổng kết, xem nhật ký từng tác vụ; không tự chạy lại.");
        Validate(record); journal.Append("Completed", JsonSerializer.Serialize(record, Json)); return record;
    }
    internal static void Save(string directory, MaintenanceFollowup record)
    {
        Validate(record);
        using var journal = new MaintenanceJournal(directory, Guid.NewGuid(), Action, AutoMaintenance.Digest(record.Run.ToString("N") + "/" + record.Phase));
        var current = Load(directory);
        if (current?.Run != record.Run || current.Generation != record.Generation || current.Started != record.Started || current.Boot != record.Boot || record.Phase == "Prepared" || current.Phase != "Prepared" && record.Phase == "Final" ||
            record.Phase == "Rechecked" && (!NewBoot(current, record.CheckedBoot, DateTimeOffset.UtcNow) || record.State != current.State || record.Deleted != current.Deleted || record.Bytes != current.Bytes || record.Adjusted != current.Adjusted || record.Restart != current.Restart || record.Pending != current.Pending))
        { throw new IOException("FollowupChanged"); }
        journal.Append("Completed", JsonSerializer.Serialize(record, Json));
    }
    internal static bool NewBoot(MaintenanceFollowup record, DateTimeOffset? boot, DateTimeOffset now) =>
        record.Boot is { } previous && boot is { } current && current > record.Started && current > previous && current <= now;
    internal static DiagnosticEventBatch SinceBoot(DiagnosticEventBatch batch, DateTimeOffset boot, DateTimeOffset now) => boot > now
        ? batch with { Events = [], MissingChannel = true, Coverage = "Mốc thời gian chưa xác minh; không kết luận lỗi tái diễn hoặc đã hết." }
        : batch with { Events = batch.Events.Where(item => item.At >= boot && item.At <= now).ToArray(),
            Coverage = batch.Coverage + " Chỉ đối chiếu từ mốc khởi động mới trong phần đã đọc; không chứng minh mọi lỗi đã hết." };
    internal static string Describe(MaintenanceFollowup record) => record.State == "Started"
        ? "Lượt trước chưa có tổng kết xác minh; tác động có thể đã xảy ra. Xem lịch sử từng tác vụ, không tự chạy lại. " + record.Pending + " " + record.Report
        : $"Lượt trước: {record.State}; đã xác minh xóa {record.Deleted} tệp/{MaintenanceInspection.Size(record.Bytes)}, {record.Adjusted} thay đổi cấu hình. " + record.Pending + " " + record.Report;
    internal static MaintenanceHistoryEntry HistoryRow(MaintenanceHistoryEntry row)
    {
        try { var record = JsonSerializer.Deserialize<MaintenanceFollowup>(row.Evidence, Json) ?? throw new IOException("FollowupInvalid"); Validate(record); return row with { Evidence = Describe(record) }; }
        catch (Exception error) when (error is JsonException or IOException or ArgumentException)
        { return row with { State = "Cần kiểm tra · chưa xác minh", Evidence = "Bản theo dõi chưa đọc/xác minh được; không tự chạy lại tác vụ." }; }
    }
}
// Fixed workflow over existing scanner/preview/executor/history; no replay of modifying work on launch.
internal static class AutoMaintenance
{
    internal const string ProfileAction = "Auto Maintenance · Cấu hình";
    internal const long MaximumBytes = 256L * 1024 * 1024;
    private const string Prefix = "AutoTemp/v1/";
    private const string RunPrefix = "AutoTempRun/v1/";
    internal const string RecommendedAction = "Auto Maintenance · Lượt đề xuất";
    private const string RecommendedMarker = "RecommendedScope/v1:";
    private const string ClaimMarker = "RecommendedClaim/v1:";
    private const string EndMarker = "RecommendedEnd/v1:";
    private static readonly JsonSerializerOptions Json = new() { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 4 };
    internal static string Digest(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private const string ScopeMarker = "AutoScope:";
    internal static readonly string[] Profiles = ["Chỉ kiểm tra", "Cân bằng", "Gaming", "Expert"];
    internal const string RecommendedPreview = "Nexalyt sẽ tự kiểm tra và chỉ thực hiện việc phù hợp:\n\n• Dọn tối đa 40 tệp .tmp/.temp tại gốc Temp tài khoản và tối đa 4 cấp con, không đổi ít nhất 30 ngày, tối đa 256 MiB. Xóa vĩnh viễn, không Undo.\n• DISM ScanHealth quét kho thành phần và SFC kiểm tra. Chỉ sửa bằng RestoreHealth hoặc SFC khi xác nhận có hỏng, rồi kiểm tra lại. Sửa không Undo; có thể tải nguồn sửa. Windows yêu cầu UAC riêng cho công cụ.\n\nKhông xóa Documents, Downloads, dữ liệu game/app; không gỡ ứng dụng, đổi startup/dịch vụ, Power Plan, mạng hoặc dọn Windows Update. Không tự restart. Dừng an toàn giữa các công cụ.\n\nĐây là bảo trì có giới hạn, không phải reset Windows hay cam kết hết mọi lỗi/tăng tốc. Cho phép đúng phạm vi trên cho lượt này?";
    internal static AutoApproval PrepareRecommended(string directory, bool confirmed)
    {
        if (!confirmed) { throw new IOException("RecommendedMaintenanceNotConfirmed"); }
        var run = Guid.NewGuid();
        var authority = new RecommendedAuthority(1, run, Load(directory), RecommendedScope(run), DateTimeOffset.UtcNow, true);
        ValidateRecommended(authority, requireFresh: true);
        WriteRecommendedRecord(directory, RecommendedOperation(run, "authority"), RecommendedMarker + JsonSerializer.Serialize(authority, Json));
        var approval = new AutoApproval(authority.Scope, null, null, null, RecommendedPreview, false) { Confirmed = true, Recommended = authority };
        ValidateApproval(authority.Scope, approval); return approval;
    }
    private static AutoScope RecommendedScope(Guid run) => new(4, true, run, 1, "Cân bằng", CheckWindows: true, RepairDetected: true, NestedTemp: true);
    internal static Guid RecommendedOperation(Guid run, string phase) => new(SHA256.HashData(Encoding.UTF8.GetBytes($"Recommended/v1/{phase}/{run:N}")).AsSpan(0, 16));
    private static void WriteRecommendedRecord(string directory, Guid operation, string data)
    {
        using var journal = new MaintenanceJournal(directory, operation, RecommendedAction, Digest(data));
        journal.Append("Authorized", data); journal.Append("Completed", data);
    }
    private static string ReadRecommendedRecord(string directory, Guid operation, string marker)
    {
        var rows = MaintenanceJournal.ReadOperation(directory, operation, RecommendedAction);
        if (rows.Count != 2 || rows[0].State != "Authorized" || rows[1].State != "Completed" || rows[0].Evidence != rows[1].Evidence || !rows[1].Evidence.StartsWith(marker, StringComparison.Ordinal))
        { throw new IOException("RecommendedAuthorityUnverified"); }
        return rows[1].Evidence[marker.Length..];
    }
    private static void ValidateRecommended(RecommendedAuthority authority, bool requireFresh)
    {
        if (authority is null || authority.Saved is null || authority.Scope is null) { throw new IOException("RecommendedAuthorityUnverified"); }
        ValidateScope(authority.Saved); ValidateScope(authority.Scope);
        var now = DateTimeOffset.UtcNow;
        if (authority.Version != 1 || !authority.Confirmed || authority.Run == Guid.Empty || authority.Scope != RecommendedScope(authority.Run) ||
            authority.At > now || requireFresh && now - authority.At > TimeSpan.FromMinutes(5))
        { throw new IOException("RecommendedAuthorityInvalidOrExpired"); }
    }
    private static RecommendedAuthority ReadRecommended(string directory, Guid run, bool requireFresh, MaintenanceJournal? activeJournal = null)
    {
        var text = ReadRecommendedRecord(directory, RecommendedOperation(run, "authority"), RecommendedMarker);
        var authority = JsonSerializer.Deserialize<RecommendedAuthority>(text, Json) ?? throw new IOException("RecommendedAuthorityUnverified");
        ValidateRecommended(authority, requireFresh);
        if (authority.Run != run || JsonSerializer.Serialize(authority, Json) != text || Load(directory, activeJournal) != authority.Saved)
        { throw new IOException("RecommendedScopeChanged"); }
        return authority;
    }
    private static RecommendedClaim ClaimRecommended(string directory, RecommendedAuthority authority)
    {
        if (ReadRecommended(directory, authority.Run, requireFresh: true) != authority) { throw new IOException("RecommendedApprovalChanged"); }
        var claim = new RecommendedClaim(1, authority.Run, Guid.NewGuid(), Digest(JsonSerializer.Serialize(authority, Json)));
        // Deterministic CreateNew makes a claim sticky across failures/restarts.
        // A second runner cannot claim the same operation, even in parallel.
        WriteRecommendedRecord(directory, authority.Run, ClaimMarker + JsonSerializer.Serialize(claim, Json));
        return claim;
    }
    private static RecommendedClaim CurrentRecommended(string directory, RecommendedAuthority authority, bool requireFresh, MaintenanceJournal? activeJournal = null)
    {
        if (ReadRecommended(directory, authority.Run, requireFresh, activeJournal) != authority) { throw new IOException("RecommendedApprovalChanged"); }
        var text = ReadRecommendedRecord(directory, authority.Run, ClaimMarker);
        var claim = JsonSerializer.Deserialize<RecommendedClaim>(text, Json) ?? throw new IOException("RecommendedClaimUnverified");
        if (claim.Version != 1 || claim.Run != authority.Run || claim.Nonce == Guid.Empty || claim.Authorization is null || claim.Authorization != Digest(JsonSerializer.Serialize(authority, Json)) || JsonSerializer.Serialize(claim, Json) != text)
        { throw new IOException("RecommendedClaimUnverified"); }
        try { _ = MaintenanceJournal.ReadOperation(directory, RecommendedOperation(authority.Run, "end"), RecommendedAction); }
        catch (FileNotFoundException) { return claim; }
        throw new IOException("RecommendedRunAlreadyEnded");
    }
    private static void EndRecommended(string directory, RecommendedAuthority authority, RecommendedClaim claim)
    {
        // Finishing does not renew authority or depend on its age/current settings.
        // Only the runner that created this exact claim may close it.
        var text = ReadRecommendedRecord(directory, authority.Run, ClaimMarker);
        if (JsonSerializer.Serialize(claim, Json) != text || claim.Run != authority.Run || claim.Authorization != Digest(JsonSerializer.Serialize(authority, Json)))
        { throw new IOException("RecommendedClaimOwnerMismatch"); }
        WriteRecommendedRecord(directory, RecommendedOperation(authority.Run, "end"), EndMarker + JsonSerializer.Serialize(claim, Json));
    }
    internal static string RecommendedDescription(string evidence)
    {
        try
        {
            if (evidence.StartsWith(RecommendedMarker, StringComparison.Ordinal))
            {
                var authority = JsonSerializer.Deserialize<RecommendedAuthority>(evidence[RecommendedMarker.Length..], Json) ?? throw new IOException("RecommendedAuthorityUnverified");
                ValidateRecommended(authority, requireFresh: false);
                return "Đã ghi phạm vi riêng cho một lượt đề xuất; tùy chỉnh đã lưu được giữ nguyên. Chưa chứng minh tác vụ đã chạy.";
            }
            var end = evidence.StartsWith(EndMarker, StringComparison.Ordinal);
            if (end || evidence.StartsWith(ClaimMarker, StringComparison.Ordinal))
            {
                var claim = JsonSerializer.Deserialize<RecommendedClaim>(evidence[(end ? EndMarker : ClaimMarker).Length..], Json) ?? throw new IOException("RecommendedClaimUnverified");
                if (claim.Version != 1 || claim.Run == Guid.Empty || claim.Nonce == Guid.Empty || claim.Authorization is not { Length: 64 } || !claim.Authorization.All(char.IsAsciiHexDigit))
                { throw new IOException("RecommendedClaimUnverified"); }
                return end ? "Đã đóng quyền lượt đề xuất. Xem tổng kết bảo trì để biết kết quả từng tác vụ."
                    : "Lượt đề xuất đã nhận quyền một lần. Xem tổng kết bảo trì; không tự chạy lại khi thiếu kết quả.";
            }
        }
        catch (Exception error) when (error is IOException or JsonException) { }
        return "Bản ghi quyền lượt đề xuất chưa được nhận diện; không tự chạy lại.";
    }
    internal static void ValidateScope(AutoScope scope)
    {
        if (scope.Sequence < 0 || scope.Sequence == long.MaxValue || scope.Revision == Guid.Empty && scope.Sequence != 0 || scope.Revision != Guid.Empty && scope.Sequence == 0 ||
            scope.Version is not (1 or 2 or 3 or 4) || scope.Version < 4 && scope.NestedTemp || scope.NestedTemp && !scope.AllowTemp || scope.Version < 3 && (scope.CheckWindows || scope.RepairDetected) || scope.RepairDetected && (!scope.CheckWindows || scope.Profile == "Chỉ kiểm tra") ||
            scope.Version == 1 && (scope.Profile is not null || scope.GameMode || scope.PowerPlan is not null || scope.Services is not null) ||
            scope.Version >= 2 && (scope.Profile is null || !Profiles.Contains(scope.Profile, StringComparer.Ordinal)) ||
            scope.Profile == "Chỉ kiểm tra" && (scope.AllowTemp || scope.GameMode || scope.PowerPlan is not null || scope.Services is not null) ||
            scope.Profile == "Cân bằng" && (scope.GameMode || scope.PowerPlan is not null || scope.Services is not null) ||
            scope.PowerPlan == Guid.Empty || scope.Services is not null && !ServiceProfilePlans.Known(scope.Services))
        { throw new IOException("Phạm vi hồ sơ tự động không hợp lệ; không dùng lại quyền thay đổi."); }
    }
    private static List<(AutoScope Scope, bool Complete)> Scopes(string directory, MaintenanceJournal? activeJournal = null)
    {
        var results = new List<(AutoScope, bool)>();
        foreach (var entry in MaintenanceJournal.ReadAuthorityAction(directory, ProfileAction, activeJournal))
        {
            var text = entry.Evidence; var offset = text.IndexOf(ScopeMarker, StringComparison.Ordinal);
            if (offset >= 0) { text = text[(offset + ScopeMarker.Length)..]; }
            var scope = JsonSerializer.Deserialize<AutoScope>(text, Json);
            if (scope is null || scope.Sequence is <= 0 or long.MaxValue || scope.Revision == Guid.Empty) { throw new IOException("Cấu hình tự động chưa xác minh; không dùng lại quyền xóa cũ."); }
            ValidateScope(scope);
            results.Add((scope, entry.State == "Completed"));
        }
        return results;
    }
    internal static AutoScope Load(string directory, MaintenanceJournal? activeJournal = null)
    {
        var scopes = Scopes(directory, activeJournal); if (scopes.Count == 0) { return AutoScope.Default; }
        var newest = scopes.OrderByDescending(entry => entry.Scope.Sequence).First();
        if (!newest.Complete || scopes.Count(entry => entry.Scope.Sequence == newest.Scope.Sequence) != 1) { throw new IOException("Cấu hình tự động mới nhất chưa xác minh; lưu lại phạm vi trước khi chạy."); }
        return newest.Scope;
    }
    internal static AutoScope Save(string directory, bool allowTemp, string? profile = null, bool gameMode = false, Guid? powerPlan = null, string? services = null, bool checkWindows = false, bool repairDetected = false, bool nestedTemp = false)
    {
        var id = Guid.NewGuid();
        var version = nestedTemp ? 4 : checkWindows || repairDetected ? 3 : profile is null ? 1 : 2;
        ValidateScope(new(version, allowTemp, id, 1, profile, gameMode, powerPlan, services, checkWindows, repairDetected, nestedTemp));
        using var journal = new MaintenanceJournal(directory, id, ProfileAction, Digest($"AutoProfile/v4|{id:N}|{allowTemp}|{profile}|{gameMode}|{powerPlan}|{services}|{checkWindows}|{repairDetected}|{nestedTemp}"));
        // Existing global journal lock serializes configuration generations, independent of wall-clock changes.
        var existing = Scopes(directory, journal); var sequence = existing.Count == 0 ? 1 : checked(existing.Max(entry => entry.Scope.Sequence) + 1);
        var scope = new AutoScope(version, allowTemp, id, sequence, profile, gameMode, powerPlan, services, checkWindows, repairDetected, nestedTemp); ValidateScope(scope); var text = JsonSerializer.Serialize(scope);
        journal.Append("Authorized", ScopeMarker + text);
        journal.Append("Completed", text); return scope;
    }
    internal static string ProfileDescription(string evidence)
    {
        try
        {
            var scope = JsonSerializer.Deserialize<AutoScope>(evidence, Json);
            if (scope is null) { return "Cấu hình chưa đọc được."; } ValidateScope(scope);
            if (scope.Version >= 2) { return $"Hồ sơ {scope.Profile} · Temp: {scope.AllowTemp} · Game Mode: {scope.GameMode} · Power Plan: {(scope.PowerPlan is null ? "giữ nguyên" : "xác nhận riêng mỗi lượt")} · dịch vụ: {scope.Services ?? "giữ nguyên"} · Temp thư mục con: {scope.NestedTemp} · kiểm tra Windows: {scope.CheckWindows} · sửa khi phát hiện: {scope.RepairDetected} (xác nhận mỗi lượt). Không cấp quyền tác vụ ngoài danh sách."; }
            return scope.Version == 1 ? scope.AllowTemp
                ? "Đã lưu quyền dọn Temp tự động: .tmp/.temp ở Temp tài khoản theo phạm vi đã lưu, ít nhất 30 ngày; tối đa 40 tệp / 256 MiB. Không Undo; tác vụ rủi ro giữ nguyên."
                : "Đã lưu chế độ chỉ kiểm tra; không cấp quyền xóa tự động."
                : "Cấu hình thuộc phiên bản chưa được hỗ trợ; không tự sử dụng quyền xóa.";
        }
        catch (Exception error) when (error is JsonException or IOException) { return "Cấu hình chưa được hỗ trợ/xác minh; không tự áp dụng."; }
    }
    private static bool AuthorityId(string authority, string prefix, out Guid id)
    {
        id = Guid.Empty;
        return authority.StartsWith(prefix, StringComparison.Ordinal) && Guid.TryParseExact(authority[prefix.Length..], "N", out id) && id != Guid.Empty;
    }
    internal static bool ValidAuthority(string authority) => AuthorityId(authority, Prefix, out _) || AuthorityId(authority, RunPrefix, out _);
    internal static AutoScope ResolveAuthority(string authority, string directory, MaintenanceJournal? activeJournal = null)
    {
        if (AuthorityId(authority, RunPrefix, out var run))
        {
            var recommended = ReadRecommended(directory, run, requireFresh: true, activeJournal);
            _ = CurrentRecommended(directory, recommended, requireFresh: true, activeJournal);
            return recommended.Scope;
        }
        if (!AuthorityId(authority, Prefix, out var revision)) { throw new IOException("CleanerAuthorityUnknown"); }
        var scope = Load(directory, activeJournal);
        if (!scope.AllowTemp || scope.Revision != revision) { throw new IOException("AutoAuthorityRevoked"); }
        return scope;
    }
    internal static bool AuthorityCurrent(string authority, string directory, MaintenanceJournal? activeJournal = null)
    {
        if (!ValidAuthority(authority)) { return false; }
        try { _ = ResolveAuthority(authority, directory, activeJournal); return true; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or JsonException or System.Security.SecurityException) { return false; }
    }
    internal static bool Candidate(string group, string name, long bytes, DateTimeOffset modified, DateTimeOffset now, bool nested = false) =>
        group == "Temp tài khoản" && name.Split('\\') is var parts && parts.Length <= (nested ? 5 : 1) && parts.All(CleanerFileAccess.Component) &&
        !name.Contains("Nexalyt", StringComparison.OrdinalIgnoreCase) && Path.GetExtension(name).ToLowerInvariant() is ".tmp" or ".temp" &&
        bytes is >= 0 and <= MaximumBytes && modified <= now.AddDays(-30) &&
        (!nested || DeepStorage.Classify(Path.Combine(SafeCleaner.Root("Temp tài khoản"), name), false, 0, modified, now).CanRemove);
    internal static async Task<AutoApproval> PreviewExtras(AutoScope scope, string root, CancellationToken token)
    {
        ValidateScope(scope); if (Load(root) != scope) { throw new IOException("Hồ sơ đã đổi; tải lại trước khi chạy."); }
        TweakReceipt? tweak = null; PowerReceipt? power = null; ServiceProfilePreview? services = null; var notes = new List<string>(); var unavailable = false;
        if (scope.CheckWindows)
        {
            notes.Add("Kiểm tra Windows: DISM ScanHealth quét mới kho thành phần rồi SFC /verifyonly qua helper hiện có; Windows hỏi UAC cho từng công cụ. Có thể mất nhiều phút, chỉ hủy giữa các công cụ.");
            notes.Add(scope.RepairDetected ? "Cho phép riêng lượt này: chỉ chạy DISM RestoreHealth khi DISM xác nhận kho có thể sửa, hoặc SFC /scannow khi kiểm tra xác nhận vi phạm. Sau sửa kiểm tra lại. Có thể tải nguồn sửa; không Undo, không tự restart; không reset mạng/Update hoặc dừng dịch vụ." : "Không cho phép sửa Windows. Nếu phát hiện hỏng sẽ báo bước tiếp, không tự sửa.");
        }
        async Task Inspect(string title, Func<Task> read)
        {
            token.ThrowIfCancellationRequested();
            try { await read(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or CryptographicException or JsonException or System.ComponentModel.Win32Exception)
            { unavailable = true; notes.Add(title + ": bỏ qua vì chưa đủ nguồn/quyền/định danh; không tự nâng quyền."); }
        }
        if (scope.GameMode)
        {
            await Inspect("Game Mode", () =>
            {
                var row = WindowsTweaks.Read().Single(r => r.Definition.Id == "game-mode");
                if (!row.State.Supported) { throw new IOException("GameModeNotAdmitted"); }
                if (row.State.Value == 1) { notes.Add("Game Mode: đã lưu bật; không cần đổi. Hiệu lực game không được suy từ cờ này."); }
                else { tweak = new(1, "game-mode", row.State, 1, DateTimeOffset.UtcNow); WindowsTweaks.Validate(tweak); notes.Add("Bật Game Mode theo quyền đã lưu; lưu gốc để khôi phục."); }
                return Task.CompletedTask;
            });
        }
        if (scope.PowerPlan is { } plan)
        {
            await Inspect("Power Plan", async () =>
            {
                if (await PowerPlanTools.Active() == plan) { notes.Add("Power Plan đã được dùng; không kích hoạt lại."); }
                else { power = await PowerPlanTools.Preview(plan, "Switch", "", 0); notes.Add("Xác nhận đổi gói nguồn " + power.BeforeActive + " → " + plan + "; lưu gốc, không chỉnh thông số AC/DC."); }
            });
        }
        if (scope.Services is { } name)
        {
            await Inspect("Profile dịch vụ", () =>
            {
                services = ServiceProfilePlans.Build(ServiceProfilePlans.Load(root, name), ServiceCatalog.Read(token));
                notes.Add(services.Receipts.Length == 0 ? "Profile dịch vụ: không có mục cần đổi; không tự thêm dịch vụ." : "Cần xác nhận profile dịch vụ " + name + ":\n" + services.Summary);
                return Task.CompletedTask;
            });
        }
        token.ThrowIfCancellationRequested(); return new(scope, tweak, power, services, string.Join('\n', notes), unavailable);
    }
    private static async Task<(string State, int Changed, string Detail)> ApplyExtras(AutoScope scope, AutoApproval approval, string root, RegistryKey? ownedTweakFixture, CancellationToken token)
    {
        var changed = 0; var details = new List<string> { approval.Notes };
        void Current() { token.ThrowIfCancellationRequested(); if (Load(root) != scope) { throw new IOException("Quyền hồ sơ đã đổi; dừng trước thao tác kế tiếp."); } }
        try
        {
            Current();
            ValidateApproval(scope, approval);
            if (!approval.Unavailable && scope.GameMode && approval.Tweak is null && WindowsTweaks.Read().Single(r => r.Definition.Id == "game-mode").State.Value != 1)
            { return ("Partial", 0, "Game Mode đổi sau kiểm tra; giữ nguyên, đọc lại trước khi chạy."); }
            if (!approval.Unavailable && scope.PowerPlan is { } selected && approval.Power is null && await PowerPlanTools.Active() != selected)
            { return ("Partial", 0, "Gói nguồn đổi sau kiểm tra; không chuyển gói khi chưa xem trước/xác nhận."); }
            if (approval.Tweak is { } tweak) { Current(); var result = WindowsTweaks.Change(tweak, false, root, ownedTweakFixture); if (result.State != "Completed") { return ("RecoveryRequired", changed, result.Evidence); } changed++; }
            if (approval.Power is { } power) { Current(); var result = await PowerPlanTools.Change(power, false, root); if (result.State != "Completed") { return ("RecoveryRequired", changed, result.Evidence); } changed++; }
            if (approval.Services is { } services)
            {
                foreach (var receipt in services.Receipts)
                {
                    Current();
                    if (JsonSerializer.Serialize(ServiceProfilePlans.Load(root, services.Profile)) != JsonSerializer.Serialize(services.Settings)) { throw new IOException("ServiceProfileChanged"); }
                    var result = await ServiceMaintenanceHelper.RunAsync(receipt, false);
                    if (result.State != "Completed") { return (result.State is "RecoveryRequired" or "Unverified" ? "RecoveryRequired" : changed > 0 ? "Partial" : result.State, changed, result.Evidence); } changed++;
                }
            }
            details.Add($"{changed} thao tác cấu hình đã đọc lại/xác minh. Khôi phục từng thay đổi tại Cấu hình & Hiệu năng hoặc Dịch vụ & Khởi động; Lịch sử dùng để đối chiếu nhật ký. Không có Undo toàn bộ hoặc cam kết tăng FPS.");
            return (approval.Unavailable ? "Partial" : "Completed", changed, string.Join('\n', details));
        }
        catch (OperationCanceledException) { return (changed > 0 ? "Partial" : "Cancelled", changed, "Đã dừng trước tác vụ tiếp theo; các thao tác đã ghi giữ nhật ký khôi phục."); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or CryptographicException or JsonException or System.ComponentModel.Win32Exception)
        { return ("RecoveryRequired", changed, "Chưa hoàn tất/xác minh tác vụ cấu hình; dừng tại đây, xem Lịch sử trước khi chạy lại. " + error.Message); }
    }
    internal static void ValidateApproval(AutoScope scope, AutoApproval approval)
    {
        ValidateScope(scope);
        if (approval.Scope != scope || approval.NeedsConfirmation && !approval.Confirmed ||
            approval.Tweak is { } t && (!scope.GameMode || t.Id != "game-mode" || t.After != 1) ||
            approval.Power is { } p && (p.Operation != "Switch" || p.Plan != scope.PowerPlan) ||
            approval.Services is { } s && (s.Profile != scope.Services || s.Settings.Profile != scope.Services))
        { throw new IOException("AutoApprovalMismatchOrNotConfirmed"); }
        if (approval.Recommended is { } recommended)
        {
            ValidateRecommended(recommended, requireFresh: false);
            if (!approval.Confirmed || recommended.Scope != scope || approval.Tweak is not null || approval.Power is not null || approval.Services is not null)
            { throw new IOException("RecommendedApprovalMismatch"); }
        }
        if (approval.Tweak is { } tweak) { WindowsTweaks.Validate(tweak); }
        if (approval.Power is { } power) { PowerPlanTools.Validate(power); }
        if (approval.Services is { } services) { ServiceProfilePlans.Validate(services.Settings); foreach (var receipt in services.Receipts) { ServiceCatalog.Validate(receipt); } }
    }
    internal static async Task<AutoResult> RunAsync(AutoScope expected, IProgress<AutoStep> progress, CancellationToken token, AutoApproval? approval = null, IReadOnlyList<DiagnosticFinding>? findings = null)
    {
        var boot = await WindowsDiagnosticEvents.ReadBootAsync(token);
        return await RunCoreAsync(expected, expected.NestedTemp ? MaintenanceInspection.ScanNestedAutoAsync : MaintenanceInspection.ScanAutoAsync, SafeCleaner.Root, MaintenanceJournal.DefaultRoot, progress, token, MaintenanceInspection.Space, approval,
            repair: task => WindowsRepair.RunAsync(task, new RepairProgress(text => progress.Report(new(4, "Kiểm tra Windows", "Đang chạy", task + " · " + text)))), findings: findings, boot: boot);
    }
    private sealed class RepairProgress(Action<string> report) : IProgress<string>
    {
        public void Report(string value)
        {
            // DISM accumulates carriage-return progress lines. Keep the live card bounded;
            // the existing task journal still retains original output and the actual result.
            var line = value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? "Đang chờ công cụ Windows…";
            report(line[..Math.Min(line.Length, 240)]);
        }
    }
    // Small coordinator over the existing fixed-task Repair executor; no command runner or second repair engine.
    internal static async Task<(string State, bool Restart, bool RepairAttempted, string Detail)> CheckIntegrityAsync(
        AutoScope scope, Func<WindowsRepairTask, Task<RepairResult>> run, Action current, CancellationToken token)
    {
        var evidence = new List<string>(); var restart = false; var attempted = false;
        async Task<RepairResult> Invoke(WindowsRepairTask task)
        {
            token.ThrowIfCancellationRequested(); current();
            // Once servicing starts, finish/drain it. Cancellation only prevents the next task.
            if (task is WindowsRepairTask.RestoreHealth or WindowsRepairTask.RepairFiles) { attempted = true; }
            var result = await run(task); restart |= result.Restart;
            evidence.Add($"{task}: {result.State}; Exit={result.ExitCode}; Restart={result.Restart}. {result.Summary} {result.NextStep}");
            return result;
        }
        try
        {
            if (!scope.CheckWindows || scope.RepairDetected && scope.Profile == "Chỉ kiểm tra") { throw new IOException("IntegrityScopeInvalid"); }
            var store = await Invoke(WindowsRepairTask.ScanHealth);
            if (restart || store.State is not ("Completed" or "Partial")) { return (store.State, restart, attempted, string.Join('\n', evidence)); }
            if (store.State == "Partial")
            {
                if (!scope.RepairDetected || !store.Output.Contains("component store is repairable", StringComparison.OrdinalIgnoreCase))
                { return ("Partial", restart, attempted, string.Join('\n', evidence)); }
                var restore = await Invoke(WindowsRepairTask.RestoreHealth);
                if (restart || restore.State is not ("Completed" or "Partial")) { return (restore.State, restart, attempted, string.Join('\n', evidence)); }
                store = await Invoke(WindowsRepairTask.ScanHealth);
                if (restart || store.State != "Completed") { return (store.State, restart, attempted, string.Join('\n', evidence)); }
            }
            var files = await Invoke(WindowsRepairTask.VerifyFiles);
            if (!restart && files.State == "Partial" && scope.RepairDetected &&
                (files.Output.Contains("found integrity violations", StringComparison.OrdinalIgnoreCase) || files.Output.Contains("found corrupt files but was unable", StringComparison.OrdinalIgnoreCase)))
            {
                var repaired = await Invoke(WindowsRepairTask.RepairFiles);
                if (restart || repaired.State is not ("Completed" or "Partial")) { return (repaired.State, restart, attempted, string.Join('\n', evidence)); }
                files = await Invoke(WindowsRepairTask.VerifyFiles);
            }
            return (restart ? "Partial" : files.State, restart, attempted, string.Join('\n', evidence) + "\nChỉ xác minh phạm vi DISM/SFC; cần thử lại triệu chứng. Không chứng minh máy như cài mới hoặc tăng hiệu năng.");
        }
        catch (OperationCanceledException) { return (attempted ? "Partial" : "Cancelled", restart, attempted, string.Join('\n', evidence) + "\nĐã dừng trước công cụ tiếp theo; không hủy cưỡng bức servicing."); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or CryptographicException)
        { return ("RecoveryRequired", restart, attempted, string.Join('\n', evidence) + "\nChưa xác minh lượt Windows: " + error.Message); }
    }
    // Test delegates supply owned fixture sources only; production roots/store/scanner remain fixed above.
    internal static async Task<AutoResult> RunCoreAsync(AutoScope expected, Func<CancellationToken, Task<MaintenanceSnapshot>> scan,
        Func<string, string> resolveRoot, string journalRoot, IProgress<AutoStep> progress, CancellationToken token,
        Func<string, (long Capacity, long Available)>? readSpace = null, AutoApproval? approval = null, RegistryKey? ownedTweakFixture = null,
        Func<WindowsRepairTask, Task<RepairResult>>? repair = null, IReadOnlyList<DiagnosticFinding>? findings = null, DateTimeOffset? boot = null)
    {
        var clock = Stopwatch.StartNew(); MaintenanceSnapshot? observed = null; long? availableBefore = null, availableAfter = null;
        var id = Guid.NewGuid(); var state = "Completed"; var deleted = 0; var skipped = 0; var failed = 0; var adjusted = 0;
        long logical = 0, allocated = 0; var details = new List<string>(); var summary = ""; var changed = false;
        var restartRequired = false;
        MaintenanceFollowup? followup = null;
        RecommendedClaim? recommendedClaim = null;
        var recommended = approval?.Recommended;
        void Current(bool requireFresh = false)
        {
            if (recommended is not null)
            {
                if (recommendedClaim is null || CurrentRecommended(journalRoot, recommended, requireFresh) != recommendedClaim) { throw new IOException("RecommendedClaimChanged"); }
            }
            else if (Load(journalRoot) != expected) { throw new IOException("AutoScopeChanged"); }
        }
        var steps = new AutoStep?[6]; var stage = 0;
        string[] titles = ["Kiểm tra", "Chọn tác vụ", "Dọn Temp", "Cấu hình hiệu năng", "Kiểm tra Windows", "Kết quả & lịch sử"];
        // Existing Diagnostics rules only advise; no finding creates cleanup/repair/tweak authority.
        var advice = (findings ?? []).Where(f => f.Rule != "DIAG-COVERAGE").Take(3).ToArray();
        if (findings?.LastOrDefault(f => f.Rule == "DIAG-COVERAGE") is { } coverage) { details.Add("Nguồn Diagnostics: " + coverage.Summary + " " + coverage.Missing); }
        foreach (var finding in advice) { details.Add($"Chẩn đoán [{finding.Rule}]: {finding.Title}. {finding.Summary}\nMức chắc chắn: {finding.Confidence}. {finding.Suspected}\nNên thử: {finding.FirstStep}\nKiểm chứng: {finding.Verify}\nGiới hạn: {finding.Missing}"); }
        void Step(int index, string title, string status, string detail) { stage = index; var item = new AutoStep(index, title, status, detail); steps[index] = item; progress.Report(item); details.Add(title + ": " + status + " · " + detail); }
        try
        {
            token.ThrowIfCancellationRequested(); var scope = expected;
            if (recommended is not null)
            {
                ValidateApproval(scope, approval!);
                recommendedClaim = ClaimRecommended(journalRoot, recommended);
            }
            else if (Load(journalRoot) != expected) { throw new IOException("Cấu hình đã đổi. Tải lại cấu hình trước khi bắt đầu."); }
            if (scope.CheckWindows || scope.GameMode || scope.PowerPlan is not null || scope.Services is not null)
            { if (approval is null) { throw new IOException("Thiếu bước kiểm tra/xác nhận tác vụ cấu hình; chưa thực hiện bất kỳ tác vụ nào."); } ValidateApproval(scope, approval); }
            if (scope.CheckWindows && repair is null) { throw new IOException("IntegrityExecutorUnavailable"); }
            followup = MaintenanceFollowups.Prepare(journalRoot, id, boot, scope);
            Step(0, "Kiểm tra", "Đang chạy", "Chỉ đọc metadata Temp · tối đa 5.000 mục / 12 giây.");
            var snapshot = await scan(token); observed = snapshot; token.ThrowIfCancellationRequested();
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
                    if (!Candidate(file.Group, file.Name, file.Bytes, file.LastWriteUtc, DateTimeOffset.UtcNow, scope.NestedTemp) || bytes + file.Bytes > MaximumBytes) { skipped++; continue; }
                    selected.Add(file); bytes += file.Bytes;
                }
                Step(1, "Chọn tác vụ", "Hoàn thành", $"{selected.Count} ứng viên trong giới hạn; Bin, NVIDIA cache và Startup giữ nguyên; Windows chỉ theo phạm vi riêng đã duyệt.");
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
                        Current(requireFresh: true);
                        var plan = new CleanerPlan(preview.Targets, preview.Skipped, false, (recommended is null ? Prefix : RunPrefix) + scope.Revision.ToString("N"));
                        Step(2, "Dọn Temp", "Đang chạy", $"Đối chiếu lại từng tệp trước khi xóa · {plan.Targets.Count} mục.");
                        Current(requireFresh: true);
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
            if (approval is not null && (state is "Completed" or "Partial" or "Skipped") && (scope.GameMode || scope.PowerPlan is not null || scope.Services is not null))
            {
                token.ThrowIfCancellationRequested(); Step(3, "Cấu hình hiệu năng", "Đang chạy", "Tái sử dụng Windows Tweaks, Power Plan và profile dịch vụ; UAC vẫn cần bạn xác nhận khi Windows yêu cầu.");
                var extra = await ApplyExtras(scope, approval, journalRoot, ownedTweakFixture, token); adjusted = extra.Changed; changed |= adjusted > 0; details.Add(extra.Detail);
                if (extra.State != "Completed") { state = (extra.State is "Cancelled" or "Failed") && changed ? "Partial" : extra.State; }
                else if (adjusted > 0 && state == "Skipped") { state = "Completed"; }
                summary += $" {adjusted} thay đổi cấu hình đã xác minh. Không tự dọn Bin/cache hoặc Startup.";
                Step(3, "Cấu hình hiệu năng", extra.State, extra.Detail);
            }
            if (scope.CheckWindows && repair is not null && (state is "Completed" or "Partial" or "Skipped"))
            {
                Step(4, "Kiểm tra Windows", "Đang chạy", "Kiểm tra bằng DISM/SFC; chỉ sửa khi có bằng chứng và đúng quyền xác nhận lượt này.");
                var integrity = await CheckIntegrityAsync(scope, repair, () => Current(), token);
                changed |= integrity.RepairAttempted; restartRequired = integrity.Restart; details.Add(integrity.Detail);
                if (restartRequired) { state = "Partial"; }
                else if (integrity.State != "Completed") { state = changed && (integrity.State is "Failed" or "Cancelled") ? "Partial" : integrity.State; }
                else if (state == "Skipped") { state = "Completed"; }
                summary += " Windows: " + integrity.State + (restartRequired ? ". Windows yêu cầu khởi động lại; lưu công việc rồi tự restart, không tự kiểm tra tiếp." : ". Không tự restart. Không coi đây là reset Windows hoặc bảo đảm hết mọi lỗi.");
                Step(4, "Kiểm tra Windows", restartRequired ? "Partial" : integrity.State, integrity.Detail);
            }
        }
        catch (OperationCanceledException)
        { state = changed ? "Partial" : "Cancelled"; summary = changed ? "Đã dừng sau một phần tác vụ; giữ nguyên số tệp đã xác nhận xóa." : "Đã hủy; không có tệp nào được xác nhận xóa."; Step(stage, titles[stage], state, summary); }
        catch (IOException error) when (error.Message is "AutoScopeChanged" or "AutoAuthorityRevoked" or "RecommendedScopeChanged" or "RecommendedRunAlreadyEnded")
        { state = changed ? "Partial" : "Cancelled"; summary = "Phạm vi đã đổi hoặc quyền lượt này đã kết thúc; dừng trước tác vụ tiếp theo. Không tự chạy lại."; Step(stage, titles[stage], state, summary); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or CryptographicException or JsonException or ArgumentException)
        { state = changed ? "RecoveryRequired" : "Failed"; summary = "Chưa hoàn tất/xác minh. Không tự nâng quyền hoặc chạy lại."; details.Add(error.Message); Step(stage, titles[stage], state, summary); }
        if (recommended is not null && recommendedClaim is not null)
        {
            try { EndRecommended(journalRoot, recommended, recommendedClaim); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or JsonException or System.Security.SecurityException)
            { state = "RecoveryRequired"; summary += " Chưa xác minh đóng quyền lượt đề xuất; không tự chạy lại."; details.Add("Chưa xác minh đóng quyền lượt đề xuất; không tự chạy lại."); }
        }
        if (readSpace is not null && observed is { Capacity: > 0, Available: >= 0 } observation && observation.Available <= observation.Capacity)
        {
            availableBefore = observation.Available;
            try
            {
                var after = readSpace(observation.Volume);
                if (after.Capacity == observation.Capacity && after.Available >= 0 && after.Available <= after.Capacity) { availableAfter = after.Available; }
                else { details.Add("Dung lượng sau: chưa xác minh cùng dung lượng ổ; không báo chênh lệch."); }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
            { details.Add("Dung lượng sau chưa đọc được; không thay thế kết quả dọn từng tệp bằng ước tính."); }
        }
        if (advice.Length > 0) { summary += " Nhận định: " + advice[0].Title + ". Nên thử: " + advice[0].FirstStep + " Kiểm chứng: " + advice[0].Verify; }
        var measurements = new AutoResult(state, deleted, skipped, failed, logical, allocated, false, summary, "", [])
        { AvailableBefore = availableBefore, AvailableAfter = availableAfter };
        details.Add(measurements.Measurements);
        var verified = false;
        try
        {
            Step(5, "Kết quả & lịch sử", "Đang ghi", "Lưu vào nhật ký bảo trì hiện có; không tự chạy tác vụ khác.");
            // Cleaner logs effects first. Summarize only after its exclusive journal lock has been released.
            using var journal = new MaintenanceJournal(journalRoot, id, "Auto Maintenance", Digest($"Auto/v1|{id:N}|{expected}"));
            journal.Append("Started", "Tổng kết lượt tự động; tác động dọn tệp có nhật ký riêng trước tác động.");
            var evidence = $"{state}: {summary}\nĐã xóa {deleted}; bỏ qua {skipped}; lỗi/chưa rõ {failed}; nội dung {logical} bytes; allocation {allocated} bytes. Không khẳng định toàn bộ allocation là dung lượng trống toàn ổ tăng. Không Undo.\n" + string.Join('\n', details);
            if (evidence.Length > 2900) { evidence = evidence[..2750] + "\nĐã rút gọn tổng kết; nhật ký từng tác vụ giữ bằng chứng và trạng thái khôi phục riêng."; }
            journal.Append(state is "Completed" or "Partial" or "Cancelled" or "Failed" or "Skipped" ? state : "RecoveryRequired", evidence);
            verified = true; Step(5, "Kết quả & lịch sử", "Đã lưu", "Nhật ký bảo trì đã ghi bền vững.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or System.Security.SecurityException)
        { state = "RecoveryRequired"; summary += " Nhật ký tổng kết chưa xác minh; xem lịch sử trước khi chạy lại."; Step(5, "Kết quả & lịch sử", "Chưa xác minh", "Không báo hoàn tất khi chưa lưu được kết quả."); }

        for (var index = 0; index < steps.Length; index++)
        {
            steps[index] ??= new(index, titles[index], "Bỏ qua", "Không chạy trong lượt này.");
            if (steps[index]!.State is "Đang chạy" or "Đang ghi") { steps[index] = steps[index]! with { State = state == "Cancelled" ? "Đã dừng" : "Chưa hoàn tất" }; }
        }
        if (followup is not null)
        {
            try { MaintenanceFollowups.Save(journalRoot, followup with { Phase = "Final", State = state, Deleted = deleted, Bytes = logical, Adjusted = adjusted, Restart = restartRequired,
                Pending = restartRequired ? "Cần bạn lưu công việc và tự restart. Sau đó cần kiểm tra Windows chỉ đọc có xác nhận/UAC riêng; không tự chạy lại sửa chữa." :
                    state is "Completed" or "Skipped" ? "Cần thử lại triệu chứng trong cùng điều kiện; không coi bảo trì xong là mọi lỗi đã hết." : "Còn phần bỏ qua/thiếu/chưa xác minh. Xem chi tiết; không tự chạy lại dọn/sửa hoặc thay đổi cấu hình." }); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or JsonException)
            { state = "RecoveryRequired"; verified = false; summary += " Chưa lưu được theo dõi sau restart; không tự tiếp tục tác vụ."; }
        }
        return new(state, deleted, skipped, failed, logical, allocated, verified, summary, string.Join('\n', details), steps.Select(step => step!).ToArray())
        { ElapsedSeconds = clock.Elapsed.TotalSeconds, AvailableBefore = availableBefore, AvailableAfter = availableAfter, Adjusted = adjusted, RestartRequired = restartRequired };
    }
}
