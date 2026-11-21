using System.Globalization;
using Nexalyt.Contracts;
using Nexalyt.Domain;

namespace Nexalyt.Desktop;

// Display state is separate from the immutable source observation (not a rewritten measurement).
public sealed class MetricCard
{
    private MetricCard(MetricCapability capability, MetricObservation? observation,
        MeasurementQuality quality, string? reason, string providerId)
    {
        Capability = capability;
        Observation = observation;
        Quality = quality;
        Reason = reason ?? string.Empty;
        ProviderId = providerId;
    }

    public MetricCapability Capability { get; }
    public MetricObservation? Observation { get; }
    public MeasurementQuality Quality { get; }
    public string Reason { get; }
    public string ProviderId { get; }
    public string Title => Capability.MetricId switch
    {
        "cpu.utilization" => "CPU utilization",
        "memory.physical.used.percent" => "Physical memory used",
        "memory.physical.total" => "Physical RAM total",
        "memory.physical.available" => "Physical RAM available",
        "memory.physical.used" => "Physical RAM used",
        "battery.remaining" => "Battery remaining",
        "power.ac" => "AC power",
        "battery.charging" => "Battery charging",
        "storage.volume.capacity" => "Selected drive reported capacity",
        "storage.volume.available" => "Drive space available to Nexalyt",
        "storage.windows.nvme.health" => "Trạng thái ổ NVMe chứa Windows",
        "storage.windows.disk.health" => "Trạng thái ổ vật lý chứa Windows",
        "storage.nvme.temperature" => "NVMe controller temperature",
        "storage.nvme.spare.available" => "NVMe available spare",
        "storage.nvme.spare.threshold" => "NVMe spare threshold",
        "storage.nvme.endurance.used" => "NVMe rated endurance used",
        "storage.nvme.critical.warning" => "NVMe controller warning",
        "storage.nvme.power.on.hours" => "NVMe power-on hours",
        "storage.nvme.unclean.shutdowns" => "NVMe unclean shutdowns",
        "storage.nvme.media.errors" => "NVMe media/data errors",
        _ => Capability.MetricId,
    };

    public double? NumericValue => Quality is MeasurementQuality.Measured or MeasurementQuality.Synthetic ? Observation?.Measurement.Value : null;

    public string ValueText => Quality is MeasurementQuality.Measured or MeasurementQuality.Synthetic
        ? (Capability.MetricId, Observation!.Measurement.Value!.Value) switch
        {
            ("power.ac", 0) => "Disconnected",
            ("power.ac", 1) => "Connected",
            ("battery.charging", 0) => "Not charging",
            ("battery.charging", 1) => "Charging",
            ("storage.windows.nvme.health" or "storage.windows.disk.health", 0) => "Bình thường",
            ("storage.windows.nvme.health" or "storage.windows.disk.health", 1) => "Cảnh báo",
            ("storage.windows.nvme.health" or "storage.windows.disk.health", 2) => "Không khỏe",
            ("storage.nvme.critical.warning", 0) => "No warning reported",
            ("storage.nvme.critical.warning", _) => "Warning reported",
            ("storage.volume.capacity" or "storage.volume.available" or "memory.physical.total" or "memory.physical.available" or "memory.physical.used", > 0 and < 0.01) => "< 0.01",
            (_, var value) => value.ToString("0.##", CultureInfo.InvariantCulture),
        } : "N/A";

    public string Unit => Capability.MetricId is "power.ac" or "battery.charging" or "storage.nvme.critical.warning" or "storage.windows.nvme.health" or "storage.windows.disk.health" ? string.Empty : Capability.Unit;
    // Fixed presentation copy: unknown provider diagnostics belong in Advanced Details, not the overview.
    public string StatusText => Quality switch
    {
        MeasurementQuality.Measured when Capability.MetricId.StartsWith("storage.volume.", StringComparison.Ordinal) =>
            "Logical drive space reported by Windows; quotas may apply. This does not identify an SSD or its health.",
        MeasurementQuality.Measured when Capability.MetricId == "memory.physical.total" =>
            "Physical RAM reported by Windows; this is not installed DIMM capacity or commit limit.",
        MeasurementQuality.Measured when Capability.MetricId == "memory.physical.available" =>
            "RAM immediately reusable by Windows, including standby and free memory; this is not free-only RAM.",
        MeasurementQuality.Measured when Capability.MetricId == "memory.physical.used" =>
            "Reported total minus available RAM in the same snapshot; this is not process memory or evidence of a leak.",
        MeasurementQuality.Measured when Capability.MetricId == "storage.windows.nvme.health" =>
            "Trạng thái Windows Storage báo tại thời điểm khởi động cho đúng ổ NVMe chứa phân vùng đã chọn. Không phải phần trăm tuổi thọ.",
        MeasurementQuality.Measured when Capability.MetricId == "storage.windows.disk.health" =>
            "Windows Storage báo trạng thái ổ vật lý chứa phân vùng khi bắt đầu giám sát. Chỉ số này không phải phần trăm tuổi thọ.",
        MeasurementQuality.Measured when Capability.MetricId == "storage.nvme.temperature" => "Controller-reported composite temperature; no generic overheating limit is inferred.",
        MeasurementQuality.Measured when Capability.MetricId is "storage.nvme.spare.available" or "storage.nvme.spare.threshold" => "Controller spare capacity, not free disk space.",
        MeasurementQuality.Measured when Capability.MetricId == "storage.nvme.endurance.used" => "Vendor endurance estimate; reaching 100% alone does not establish drive failure.",
        MeasurementQuality.Measured when Capability.MetricId == "storage.nvme.critical.warning" => "Controller warning bits only; absence of warnings does not guarantee overall drive health.",
        MeasurementQuality.Measured when Capability.MetricId.StartsWith("storage.nvme.", StringComparison.Ordinal) => "Lifetime controller counter; not a diagnosis of a current fault.",
        MeasurementQuality.Measured => "Value reported by the source; source qualification is separate.",
        MeasurementQuality.Synthetic => "Test data — not a machine measurement.",
        _ => Reason switch
        {
            "LiveAdapterNotActivated" => "Live monitoring is not enabled. No hardware fault is implied.",
            "NotLoaded" => "Choose Refresh to request a snapshot.",
            "LivePreparing" => "Live Monitoring will start after safety checks.",
            "PreviewDeploymentUnavailable" => "Live is unavailable: Preview deployment could not be verified. No collector started.",
            "MonitoringNotStarted" => "Choose Start Monitoring to begin this session.",
            "RefreshInProgress" => "Reading a new snapshot…",
            "RefreshCancelled" => "Refresh cancelled. No late result will be displayed.",
            "MonitorStopped" => "Monitoring stopped.",
            "PowerLifecycleRequiresNewSession" => "Power monitoring changed or could not be established. This session is stopped; no automatic resume.",
            "CollectorReadTimedOut" => "The collector deadline expired. This session cannot restart; no late value is displayed.",
            "CollectorSessionRetired" => "The collector session is retired and cannot restart. See the monitor guidance.",
            "CollectorCleanupUnconfirmed" => "Collector cleanup is not confirmed. Do not start a replacement; request review.",
            "ObservationReadFailed" or "CancellationCallbackFailed" => "The read could not finish safely. See the monitor guidance before retrying.",
            "ObservationContractViolation" => "Source data failed validation; no value is displayed.",
            "DisplayFreshnessExpired" => "This display value expired. A fresh snapshot is required.",
            "CpuWarmupRequired" => "Another valid CPU snapshot is needed before utilization can be calculated.",
            "CpuSamplingGap" => "The CPU sampling interval was too long; a new baseline is needed.",
            "BatteryAbsent" => "No battery is reported by this source.",
            "BatteryStatusUnknown" or "BatteryPercentageUnknown" => "The battery source cannot report this value. No battery failure is implied.",
            "AcStatusUnknown" => "AC connection status is unknown. Battery activity cannot be inferred.",
            "VolumeNotReady" or "VolumeNotFound" => "The selected drive is not currently available. No drive failure is inferred.",
            "VolumeTypeUnsupported" => "This source supports only a selected drive reported as fixed. No network or removable-drive capacity query was made.",
            "VolumeReadFailed" => "Drive space could not be read. Nexalyt will not retry with Administrator rights.",
            "AccessDenied" => "Read access was denied. Nexalyt will not elevate automatically.",
            "WindowsStorageMappingAmbiguous" => "Windows chưa xác định duy nhất ổ vật lý chứa phân vùng hệ thống.",
            "WindowsStorageDirectDiskNotConfirmed" => "Windows chưa xác nhận phân vùng thuộc một ổ vật lý kết nối trực tiếp được hỗ trợ.",
            "WindowsStorageNvmeNotConfirmed" => "Windows chưa xác nhận ổ chứa phân vùng là NVMe.",
            "WindowsStorageHealthNotReported" or "WindowsStorageSourceUnavailable" => "Windows Storage chưa trả trạng thái sức khỏe có thể dùng.",
            "StorageDescriptorAccessDenied" => "Read access to storage capability information was denied; no health query was attempted.",
            "StorageDescriptorQueryUnavailable" => "The selected storage transport did not provide a usable capability descriptor; no health query was attempted.",
            "NvmeTransportNotExposed" => "The selected device does not expose an NVMe transport through this API. A RAID/USB bridge may hide it; this is not a drive-health diagnosis.",
            "NvmeVolumeOpenUnavailable" => "Không mở được phân vùng Windows bằng quyền hiện tại.",
            "NvmeVolumeMappingUnconfirmed" => "Chưa xác minh được phân vùng Windows nằm trên một ổ NVMe vật lý duy nhất.",
            "NvmeDeviceIdentityUnconfirmed" or "NvmeDeviceModelMismatch" => "Thiết bị NVMe không khớp thông tin ổ vật lý Windows đã xác nhận.",
            "NvmeDeviceIdentityChanged" => "Ánh xạ ổ đĩa đã thay đổi trong lúc đọc SMART. Kết quả đã bị loại bỏ.",
            "NvmeOpenAccessDenied" => "Opening the selected storage device was denied. Nexalyt will not elevate automatically.",
            "NvmeQueryAccessDenied" => "The opened device denied the health query. Nexalyt will not elevate automatically.",
            "NvmeOpenInvalidFunction" or "NvmeOpenNotSupported" or "NvmeOpenInvalidParameter" or "NvmeOpenFailed" =>
                "The selected device could not be opened for this source. No drive-health failure is inferred.",
            "NvmeQueryInvalidFunction" or "NvmeQueryNotSupported" or "NvmeQueryInvalidParameter" or "NvmeQueryNotReady" or "NvmeQueryFailed" =>
                "The device health query did not succeed. This does not prove the drive is unhealthy or lacks support.",
            "NvmeEnduranceEstimateSaturated" => "The source reports more than 254% of rated endurance used; an exact percentage is unavailable.",
            "NvmeCounterOutsideExactRange" => "The lifetime counter exceeds the exact numeric display range; no rounded count is substituted.",
            "NvmeTemperatureUnavailable" => "No usable composite temperature was supplied.",
            "NvmeTemperatureOutsidePlausibleRange" => "The reported temperature is outside Nexalyt's plausibility range; no value is displayed.",
            "NvmeSparePercentageInvalid" => "The source spare-capacity percentage is invalid.",
            _ => Quality switch
            {
                MeasurementQuality.Stale => "This source reading is no longer current.",
                MeasurementQuality.Invalid => "The source returned invalid data; no value is displayed.",
                _ => "No reading is available. Advanced Details contains the source explanation.",
            },
        },
    };
    public string Summary => $"{Capability.MetricId}: {ValueText} {Unit} [{Quality}] {Reason}";
    public string SourceDetails => Observation is not { } observation
        ? $"Provider {ProviderId}; no accepted observation."
        : string.Create(CultureInfo.InvariantCulture,
            $"Provider {observation.ProviderId} @ {observation.ProviderVersion} | API {Capability.Api} | scope {Capability.Scope} | source quality {observation.Measurement.Quality} | device {observation.DeviceAlias} | session {observation.SessionId:D} | sequence {observation.Sequence} | discarded reads {observation.DiscardedReadCount}") +
            (Capability.MetricId == "storage.nvme.critical.warning" && observation.Measurement.Value is { } warning
                ? $" | raw warning mask 0x{(byte)warning:X2}; bits0..4: spare, temperature threshold, reliability, read-only, backup memory; bits5..7 remain uninterpreted until controller revision/capabilities are known."
                : string.Empty);

    public string TimingDetails => Observation is not { } observation
        ? "No source timestamp."
        : string.Create(CultureInfo.InvariantCulture,
            $"UTC {observation.Measurement.TimestampUtc:O} | monotonic {observation.CaptureStarted}..{observation.CaptureCompleted} @ {observation.TimestampFrequency} Hz | interval ticks {observation.IntervalTicks?.ToString(CultureInfo.InvariantCulture) ?? "snapshot / unavailable"}");

    public static MetricCard FromObservation(MetricObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        return new(observation.Capability, observation, observation.Measurement.Quality,
            observation.Measurement.Reason, observation.ProviderId);
    }

    public static MetricCard Missing(MetricCapability capability, string providerId, string reason)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new(capability, null, MeasurementQuality.Unavailable, reason, providerId);
    }

    public MetricCard AsStale() => Quality is MeasurementQuality.Measured or MeasurementQuality.Synthetic
        ? new(Capability, Observation, MeasurementQuality.Stale, "DisplayFreshnessExpired", ProviderId) : this;
}
