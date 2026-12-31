namespace Nexalyt.Desktop;

// Numeric snapshots of the existing guard only. No process names/IDs, paths or dumps.
internal sealed record SupportGuardPoint(double ElapsedMs, double? IntervalMs, double? ObservedCpuPercent,
    bool CpuCoveragePartial, long UiPrivateBytes, long? WorkerPrivateBytes, long? StoragePrivateBytes,
    long? SensorPrivateBytes, long? GpuPrivateBytes, long? DimmPrivateBytes,
    double UiCpuMs, double? WorkerCpuMs, double? StorageCpuMs, double? SensorCpuMs, double? GpuCpuMs, double? DimmCpuMs)
{
    internal bool Valid => new double?[] { ElapsedMs, IntervalMs, ObservedCpuPercent, UiCpuMs, WorkerCpuMs, StorageCpuMs, SensorCpuMs, GpuCpuMs, DimmCpuMs }
        .All(v => v is null || double.IsFinite(v.Value) && v.Value >= 0) &&
        new long?[] { UiPrivateBytes, WorkerPrivateBytes, StoragePrivateBytes, SensorPrivateBytes, GpuPrivateBytes, DimmPrivateBytes }.All(v => v is null or >= 0);
}
internal sealed record SupportGuardFailure(string Code, int LogicalProcessors, double CpuLimitPercent, int HighCpuIntervals,
    int RequiredHighCpuIntervals, long PrivateLimitBytes, SupportGuardPoint[] Points)
{
    internal bool Valid => Code is "PrivateMemoryBudgetExceeded" or "CpuBudgetExceeded" or "InvalidResourceSample" or "ResourcePointBoundExceeded" &&
        LogicalProcessors is > 0 and <= 4096 && (CpuLimitPercent == DevelopmentLab.ResourceBudget.MaximumCpuPercent ||
            CpuLimitPercent == DevelopmentLab.ResourceBudget.ProductCpuLimit(LogicalProcessors)) &&
        RequiredHighCpuIntervals == DevelopmentLab.ResourceBudget.MaximumHighCpuIntervals && HighCpuIntervals is >= 0 and <= 3 &&
        (PrivateLimitBytes == DevelopmentLab.ResourceBudget.MaximumPrivateBytes ||
            PrivateLimitBytes == DevelopmentLab.ResourceBudget.ProductPrivateLimit(8L << 30) ||
            PrivateLimitBytes == DevelopmentLab.ResourceBudget.ProductPrivateLimit(16L << 30)) &&
        Points is { Length: <= 4 } && Points.All(p => p is not null && p.Valid);
}

// No paths, usernames, serials, raw exceptions, process IDs or credentials.
// Included only when the user selects diagnostic metadata and reviews the package.
internal sealed record SupportSources(string Live, string Sensors, int? SensorReadings, bool? Elevated, string? DeploymentFailure = null, string? SensorFailure = null, string? Memory = null, string? GpuTemperature = null, string[]? FailedSensorGroups = null)
{
    public string? LiveFailureStage { get; init; }
    public string? LiveFailureCause { get; init; }
    public string? WorkerStage { get; init; }
    public string? DiskRead { get; init; }
    public string? DiskWrite { get; init; }
    public SupportGuardFailure? ResourceGuard { get; init; }
}
internal static class SupportSourceState
{
    private static SupportSources _current = new("NotStarted", "NotStarted", null, null);
    internal static SupportSources Current => Volatile.Read(ref _current);
    internal static SupportSources Sanitize(SupportSources value) => new(
        value.Live is "Live" or "Starting" or "Interrupted" or "Paused" or "NotStarted" ? value.Live : "Unavailable",
        value.Sensors is "Starting" or "Ready" or "Partial" or "PermissionDenied" or "DeploymentMissing" or "IntegrityRejected" or "Timeout" or "Failed" or "Stopped" or "NotStarted" ? value.Sensors : "Failed",
        value.SensorReadings is >= 0 and <= 256 ? value.SensorReadings : null, value.Elevated,
        DeploymentState(value.DeploymentFailure),
        value.SensorFailure is { Length: > 0 and <= 80 } code && code.All(char.IsAsciiLetterOrDigit) &&
            (code.StartsWith("Sensor", StringComparison.Ordinal) || code is "IOException" or "Win32Exception" or "UnauthorizedAccessException" or "OperationCanceledException" or "JsonException" or "InvalidOperationException") ? code : null,
        value.Memory is "Starting" or "ReadingsAvailable" or "ModulesWithoutTemperature" or "NoModulesDetected" or "BusUnavailable" or "PermissionRequired" ? value.Memory : null,
        value.GpuTemperature is "Measured" or "GpuNvapiIntegrityRejected" or "GpuPciIdentityUnavailable" or "GpuNvapiInitializationFailed" or
            "GpuPciIdentityMismatch" or "GpuNvapiReadFailed" or "GpuSensorUnsupported" or "GpuSensorAccessDenied" or "GpuValueInvalid" ? value.GpuTemperature : null,
        PortableSensorProtocol.ValidGroups(value.FailedSensorGroups) ? value.FailedSensorGroups?.ToArray() : null)
    {
        LiveFailureStage = value.LiveFailureStage is "ArtifactVerification" or "ProcessStart" or "StartupHandshake" or "RequestExchange" or "ReplyValidation" ? value.LiveFailureStage : null,
        LiveFailureCause = value.LiveFailureCause is "Cancelled" or "DeadlineExceeded" or "ProtocolOrArtifactRejected" or "ProcessStartFailed" or "IoFailure" or "ReadFailed" or "ResourceGuard" ? value.LiveFailureCause : null,
        WorkerStage = value.WorkerStage is "Provider" or "DisplayInventory" or "SystemMetrics" or "StorageMapping" or "StorageSmart" or "PerformanceCounters" or "GpuSensors" or "Publish" or "GpuAdapters" or "NvidiaSensors" or "EnvironmentThermals" or "Battery" ? value.WorkerStage : null,
        DiskRead = DiskState(value.DiskRead), DiskWrite = DiskState(value.DiskWrite),
        ResourceGuard = value.ResourceGuard is { Valid: true } guard ? guard with { Points = guard.Points.ToArray() } : null,
    };
    // Both producers and projections use the same fixed, privacy-safe classification.
    // A development preview that was never activated is distinct from a failed installation.
    private static string? DeploymentState(string? value) => value is "PreviewNotActivated" or "DeploymentVerificationFailed" or
        "DeploymentMissing" or "DeploymentAccessDenied" or "UntrustedWriterPermissions" or "UntrustedDeploymentOwner" or
        "DeploymentLinkRejected" or "DeploymentIntegrityMismatch" or "UnsupportedLaunchContext" or "DeploymentLayoutInvalid" or "DeploymentManifestInvalid" ? value : null;
    private static string? DiskState(string? value) => value is "Measured" or "AccessDenied" or "PdhCounterUnavailable" or "PdhCounterHandleUnavailable" or "PdhCounterTypeUnsupported" or "PdhCounterValueInvalid" ? value
        : value is { Length: 17 } && value.StartsWith("PdhStatus", StringComparison.Ordinal) && value.Skip(9).All(c => char.IsAsciiHexDigitUpper(c)) ? value : null;
    internal static void UpdateLiveFailure(string? stage, string? cause, string? workerStage, SupportGuardFailure? guard = null) =>
        Volatile.Write(ref _current, Sanitize(Current with { LiveFailureStage = stage, LiveFailureCause = cause, WorkerStage = workerStage, ResourceGuard = guard }));
    internal static void UpdateDisks(string? read, string? write) =>
        Volatile.Write(ref _current, Current with { DiskRead = DiskState(read), DiskWrite = DiskState(write) });
    internal static void StartupFailure(string code, SupportSession? session = null)
    {
        Volatile.Write(ref _current, Current with { DeploymentFailure = DeploymentState(code) ?? "DeploymentVerificationFailed" });
        // A deliberately inactive development preview is a capability state, not a failed installation.
        // Keep Live disabled and its guidance visible; do not manufacture a recurring error report.
        if (Current.DeploymentFailure != "PreviewNotActivated") { (session ?? SupportSession.Current)?.Capture("startup-error"); }
    }
    internal static void UpdateLive(string status, string? gpuTemperature = null)
    {
        var safe = status switch { "Live" => "Live", "Đang khởi động" => "Starting", "Giám sát bị gián đoạn" => "Interrupted", "Đã tạm dừng" => "Paused", _ => "Unavailable" };
        var previous = Current;
        var gpu = gpuTemperature is "Measured" or "GpuNvapiIntegrityRejected" or "GpuPciIdentityUnavailable" or "GpuNvapiInitializationFailed" or
            "GpuPciIdentityMismatch" or "GpuNvapiReadFailed" or "GpuSensorUnsupported" or "GpuSensorAccessDenied" or "GpuValueInvalid" ? gpuTemperature : "Unavailable";
        Volatile.Write(ref _current, previous with { Live = safe, GpuTemperature = gpu });
    }
    internal static void UpdateSensors(string code, PortableSensorFrame? frame = null)
    {
        var safe = code is "Starting" or "Ready" or "Partial" or "PermissionDenied" or "DeploymentMissing" or "IntegrityRejected" or "Timeout" or "Failed" or "Stopped" ? code : "Failed";
        var previous = Current;
        Volatile.Write(ref _current, previous with { Sensors = safe, SensorReadings = frame?.Sensors.Count(s => s.Value is not null), Elevated = frame?.Elevated,
            SensorFailure = frame is not null ? null : previous.SensorFailure, Memory = frame?.MemoryStatus,
            FailedSensorGroups = PortableSensorProtocol.ValidGroups(frame?.FailedGroups) ? frame?.FailedGroups?.ToArray() : null });
    }
    internal static string SensorFailure(Exception error)
    {
        var code = error is System.IO.IOException && error.Message.StartsWith("Sensor", StringComparison.Ordinal) &&
            error.Message.Length <= 80 && error.Message.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') ? error.Message : error.GetType().Name;
        Volatile.Write(ref _current, Current with { SensorFailure = code });
        return code;
    }
}
