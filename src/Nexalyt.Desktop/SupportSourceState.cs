namespace Nexalyt.Desktop;

// No paths, usernames, serials, raw exceptions, process IDs or credentials.
// Included only when the user selects diagnostic metadata and reviews the package.
internal sealed record SupportSources(string Live, string Sensors, int? SensorReadings, bool? Elevated, string? DeploymentFailure = null, string? SensorFailure = null, string? Memory = null, string? GpuTemperature = null, string[]? FailedSensorGroups = null);
internal static class SupportSourceState
{
    private static SupportSources _current = new("NotStarted", "NotStarted", null, null);
    internal static SupportSources Current => Volatile.Read(ref _current);
    internal static SupportSources Sanitize(SupportSources value) => new(
        value.Live is "Live" or "Starting" or "Interrupted" or "Paused" or "NotStarted" ? value.Live : "Unavailable",
        value.Sensors is "Starting" or "Ready" or "Partial" or "PermissionDenied" or "DeploymentMissing" or "IntegrityRejected" or "Timeout" or "Failed" or "Stopped" or "NotStarted" ? value.Sensors : "Failed",
        value.SensorReadings is >= 0 and <= 256 ? value.SensorReadings : null, value.Elevated,
        value.DeploymentFailure is "DeploymentMissing" or "DeploymentAccessDenied" or "UntrustedWriterPermissions" or "UntrustedDeploymentOwner" or
            "DeploymentLinkRejected" or "DeploymentIntegrityMismatch" or "UnsupportedLaunchContext" or "DeploymentLayoutInvalid" or "DeploymentManifestInvalid" ? value.DeploymentFailure : null,
        value.SensorFailure is { Length: > 0 and <= 80 } code && code.All(char.IsAsciiLetterOrDigit) &&
            (code.StartsWith("Sensor", StringComparison.Ordinal) || code is "IOException" or "Win32Exception" or "UnauthorizedAccessException" or "OperationCanceledException" or "JsonException" or "InvalidOperationException") ? code : null,
        value.Memory is "Starting" or "ReadingsAvailable" or "ModulesWithoutTemperature" or "NoModulesDetected" or "BusUnavailable" or "PermissionRequired" ? value.Memory : null,
        value.GpuTemperature is "Measured" or "GpuNvapiIntegrityRejected" or "GpuPciIdentityUnavailable" or "GpuNvapiInitializationFailed" or
            "GpuPciIdentityMismatch" or "GpuNvapiReadFailed" or "GpuSensorUnsupported" or "GpuSensorAccessDenied" or "GpuValueInvalid" ? value.GpuTemperature : null,
        PortableSensorProtocol.ValidGroups(value.FailedSensorGroups) ? value.FailedSensorGroups?.ToArray() : null);
    internal static void StartupFailure(string code)
    {
        var allowed = code is "DeploymentMissing" or "DeploymentAccessDenied" or "UntrustedWriterPermissions" or "UntrustedDeploymentOwner" or
            "DeploymentLinkRejected" or "DeploymentIntegrityMismatch" or "UnsupportedLaunchContext" or "DeploymentLayoutInvalid" or "DeploymentManifestInvalid";
        Volatile.Write(ref _current, Current with { DeploymentFailure = allowed ? code : "DeploymentVerificationFailed" });
        SupportSession.Current?.Capture("startup-error");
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
