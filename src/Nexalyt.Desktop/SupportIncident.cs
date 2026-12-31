using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace Nexalyt.Desktop;

// No exception message, source path, line number, arguments, dump or account identity.
internal sealed record SupportIncident(string Id, string Fingerprint, string Category, string ExceptionType,
    int HResult, string[] Frames, DateTimeOffset FirstUtc, DateTimeOffset LastUtc, string Version,
    int Count = 1, string Disposition = "pending", DateTimeOffset? RemindUtc = null)
{
    // Frozen safe source state belongs to the failure, not the next launch's sensors.
    public SupportSources? SourcesAtFailure { get; init; }
    // For a missing close, Version/LastUtc identify the detecting launch, including legacy records.
    public string? PreviousVersion { get; init; }
    public bool PreviousFault { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string SavedLabel => $"{Summary} · {Origin}";
    internal string Origin => Category == "previous-interrupted"
        ? $"{(PreviousVersion is null ? "" : $"Nexalyt {PreviousVersion} · ")}{UiText.Translate("Phát hiện khi mở")} {Version} · {LastUtc.ToLocalTime():dd/MM/yyyy HH:mm:ss}"
        : $"Nexalyt {Version} · {LastUtc.ToLocalTime():dd/MM/yyyy HH:mm:ss}";
    public string Summary => UiText.Translate(Category switch
    {
        "app-crash" => "Nexalyt gặp lỗi không thể tiếp tục",
        "previous-interrupted" => PreviousFault ? "Phiên trước kết thúc không bình thường" : "Phiên trước thiếu dấu đóng",
        "live-interrupted" => SourcesAtFailure?.ResourceGuard?.Code switch
        {
            "PrivateMemoryBudgetExceeded" => "Nexalyt đã dừng Live vì vượt giới hạn bộ nhớ",
            "CpuBudgetExceeded" => "Nexalyt đã dừng Live vì mức sử dụng CPU cao kéo dài",
            "InvalidResourceSample" => "Nexalyt đã dừng Live vì không xác minh được số đo tài nguyên",
            _ => "Giám sát Live bị gián đoạn",
        },
        "sensor-error" => "Nguồn cảm biến gặp lỗi",
        "background-error" => "Tác vụ nền của Nexalyt gặp lỗi",
        "startup-error" => SourcesAtFailure?.DeploymentFailure switch
        {
            "DeploymentMissing" => "Thiếu tệp cần thiết để khởi tạo giám sát",
            "DeploymentAccessDenied" => "Không đủ quyền đọc các tệp giám sát",
            "UntrustedWriterPermissions" or "UntrustedDeploymentOwner" => "Quyền hoặc chủ sở hữu bộ cài chưa được xác minh",
            "DeploymentLinkRejected" => "Đường dẫn bộ cài có liên kết không được hỗ trợ",
            "DeploymentIntegrityMismatch" => "Tệp giám sát không khớp bản đã xác minh",
            "UnsupportedLaunchContext" => "Ngữ cảnh mở Nexalyt không được hỗ trợ",
            "DeploymentLayoutInvalid" or "DeploymentManifestInvalid" => "Bộ tệp hoặc cấu hình giám sát chưa hợp lệ",
            "PreviewNotActivated" => "Bản xem giao diện chưa kích hoạt giám sát",
            _ => "Nexalyt chưa khởi tạo được thành phần",
        },
        _ => "Thao tác trong Nexalyt gặp lỗi",
    });
    internal bool Valid => Guid.TryParseExact(Id, "N", out _) && Fingerprint is { Length: 64 } && Fingerprint.All(char.IsAsciiHexDigit) &&
        Category is "app-crash" or "previous-interrupted" or "live-interrupted" or "sensor-error" or "background-error" or "startup-error" or "operation-error" &&
        SafeSymbol(ExceptionType) && Frames is { Length: <= 6 } && Frames.All(SafeSymbol) &&
        Version is { Length: > 0 and <= 60 } && Version.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '+') &&
        (PreviousVersion is null || (Category == "previous-interrupted" && PreviousVersion.Length <= 60 && ReleaseDistribution.ParseVersion(PreviousVersion) is not null)) &&
        Count is > 0 and <= 65535 && FirstUtc <= LastUtc && Disposition is "pending" or "review" or "deferred" or "declined" or "sent";
    private static bool SafeSymbol(string value) => value is { Length: > 0 and <= 180 } &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '+' or '<' or '>' or '`');
    // Preserve legacy reports for manual review. Do not interrupt a deliberately inactive UI
    // preview with an old unclassified startup reminder; classified real failures remain eligible.
    internal bool CanPrompt(SupportSources current)
    {
        if (Category == "startup-error" && current.DeploymentFailure == "PreviewNotActivated" &&
            SourcesAtFailure?.DeploymentFailure is null or "PreviewNotActivated") { return false; }

        // A deferred interruption from an earlier build does not describe the session
        // that just ended. Keep it in Support without blocking a later build's startup.
        if (Category == "previous-interrupted" && Disposition == "deferred" &&
            ReleaseDistribution.ParseVersion(Version) is not null &&
            ReleaseDistribution.ParseVersion(ReleaseDistribution.CurrentVersion) is not null &&
            ReleaseDistribution.IsNewer(ReleaseDistribution.CurrentVersion, Version)) { return false; }

        // Pre-1.0.1 builds could propagate a missing icon group through the WPF Loaded event.
        // Keep that historical report in Support. Any recurrence on a fixed build still prompts.
        return !(Category == "app-crash" && ExceptionType == "System.IO.InvalidDataException" &&
            Frames.Contains("Nexalyt.Desktop.ApplicationIcons.FromResources", StringComparer.Ordinal) &&
            Frames.Any(frame => frame.StartsWith("Nexalyt.Desktop.MaintenanceView+<AppIconLoaded>", StringComparison.Ordinal)) &&
            ReleaseDistribution.ParseVersion(Version) is { } recorded && recorded.Core < new System.Version(1, 0, 1));
    }
    internal static SupportIncident Create(string category, Exception? error, DateTimeOffset now,
        SupportState? previousSession = null)
    {
        for (var depth = 0; depth < 3 && error?.InnerException is { } inner; depth++) { error = inner; }
        var type = error?.GetType().FullName ?? "NotRecorded";
        if (!SafeSymbol(type)) { type = "ExceptionTypeUnavailable"; }
        var trace = error is OutOfMemoryException or StackOverflowException ? null : error is not null ? new StackTrace(error, false)
            : category == "operation-error" ? new StackTrace(false) : null;
        var frames = trace is null ? [] : trace.GetFrames().Select(frame => frame.GetMethod())
            .Where(method => method?.DeclaringType?.Assembly == typeof(App).Assembly && method.DeclaringType != typeof(SupportIncident) &&
                method.DeclaringType != typeof(SupportSession) && method.DeclaringType != typeof(ProductMessage))
            .Select(method => method!.DeclaringType!.FullName + "." + method.Name).Where(SafeSymbol).Take(6).ToArray();
        var version = ReleaseDistribution.CurrentVersion;
        var interruption = previousSession is not null && category == "previous-interrupted";
        var previousVersion = previousSession?.SessionVersion;
        var previousFault = previousSession?.State == "fault";
        if (previousVersion is not { Length: <= 60 } || ReleaseDistribution.ParseVersion(previousVersion) is null) { previousVersion = null; }
        var sources = interruption ? null : SupportSourceState.Sanitize(SupportSourceState.Current);
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            category + "|" + type + "|" + error?.HResult + "|" + string.Join('|', frames) + "|" + version +
            (interruption ? $"|previous:{previousVersion}|fault:{previousFault}" : "") +
            (sources?.ResourceGuard is { } guard ? "|" + guard.Code : "") +
            (category == "startup-error" ? "|startup:" + (sources?.DeploymentFailure ?? "Unclassified") : ""))));
        var value = new SupportIncident(Guid.NewGuid().ToString("N"), fingerprint, category, type, error?.HResult ?? 0, frames, now, now, version)
        { PreviousVersion = previousVersion, PreviousFault = previousFault };
        if (!value.Valid) { throw new ArgumentException("SupportIncidentInvalid", nameof(category)); }
        return value with { SourcesAtFailure = sources };
    }
}

internal sealed record SupportDelivery(string Key, string ReportId, string State, DateTimeOffset Utc)
{
    internal bool Valid => Key is { Length: 64 } && Key.All(char.IsAsciiHexDigit) && Guid.TryParseExact(ReportId, "N", out var id) && id != Guid.Empty &&
        State is "sending" or "unknown" or "accepted" or "rejected";
}
