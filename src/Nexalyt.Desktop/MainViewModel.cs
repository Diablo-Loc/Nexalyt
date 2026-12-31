using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using Nexalyt.Contracts;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Desktop;

public enum DashboardState
{
    Idle,
    Refreshing,
    Cancelling,
    Ready,
    Cancelled,
    Faulted,
    Stopping,
    Stopped,
}

// UI-affine public operations/notifications. Only provider reads/validation run on the worker.
public sealed partial class MainViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private const int MaximumMetrics = 64;
    private readonly object _lifecycleGate = new();
    private IObservationProvider _provider;
    private readonly Func<IObservationProvider>? _newSession;
    private readonly string _providerId;
    private readonly ReadOnlyCollection<MetricCapability> _capabilities;
    private readonly TimeProvider _time;
    private readonly DiagnosticBuffer _diagnostics;
    private bool _diagnosticsChanged;
    private readonly TimeSpan _displayMaximumAge;
    private readonly InMemoryHistoryBuffer _history = new();
    // UI-owned immutable frame references, separate from rolling Live history. No queue or file I/O.
    private readonly List<HistoryFrame> _recordedFrames = new(InMemoryHistoryBuffer.MaximumFrames);
    internal const int MaximumRamSessions = 8;
    private readonly ObservableCollection<RamRecordingSession> _recordedSessions = [];
    private readonly ReadOnlyObservableCollection<RamRecordingSession> _recordedSessionView;
    private RamRecordingSession? _selectedRecordedSession;
    private int _recordingNumber;
    private bool _recording, _showRecordedSession;
    private int _recordedBytes, _recordedMeasured, _recordedSynthetic, _recordedMissing;
    private bool _recordedGap;
    private long _recordingGeneration;
    private string _recordingOutcome = "Not started";
    private readonly ObservableCollection<MetricCard> _cards = [];
    private readonly ObservableCollection<MetricObservation> _historyReadings = [];
    private HistorySnapshot? _historySnapshot;
    private string? _selectedHistoryMetric;
    private bool _updatingHistory, _followLatestHistory = true;
    private MetricObservation? _selectedHistoryReading;
    private Guid _historySelectionSession;
    private long? _historySelectionSequence;
    private int _historySelectionIndex = -1;
    private IReadOnlyList<MetricCard> _historySampleCards = Array.Empty<MetricCard>();
    private string _historySelectionStatus = "No historical sample selected.";
    private string _historyStatistics = "No retained numeric samples.";
    private IReadOnlyList<MetricObservation>? _lastAccepted;
    private StorageHealthSnapshot? _storageHealth;
    private IReadOnlyList<MetricCard> _storageHealthCards = Array.Empty<MetricCard>();
    private string _storageHealthSummary = "No storage health snapshot. This source may not be included; no device support or health is inferred.";
    private string? _storageDiagnostic;
    private bool _storageChanged, _storagePresentationFailed;
    public IReadOnlyList<MetricCard> StorageHealthCards => _storageHealthCards;
    public string StorageHealthSummary => _storageHealthSummary;
    public string OverviewStorageHealthLabel => _storageHealth?.IsWindowsVolume == true && StorageHealthCards.Count > 0
                ? StorageHealthCards[0] is { NumericValue: not null } measured
            ? $"Ổ Windows · {measured.ValueText}"
            : $"Ổ Windows · {StorageHealthCards[0].StatusText}"
        : _storageHealth?.Observations[0].DeviceAlias == StorageHealthSnapshot.MappedNvmeAlias && StorageHealthCards.Count >= 4
        ? _storageHealth.WindowsPhysicalDisk is null ? $"NVMe ổ Windows · {StorageHealthCards[0].StatusText}"
            : $"NVMe ổ Windows · {StorageHealthCards[0].ValueText}{(StorageHealthCards[0].NumericValue is null ? "" : " °C")} · Đã dùng {StorageHealthCards[3].ValueText}{(StorageHealthCards[3].NumericValue is null ? "" : "% độ bền")}"
        : PreviewProfile?.IncludesStorageHealth != true
        ? "SSD health · Chưa bật trong bản này"
        : StorageHealthCards.Count == 0 ? "SSD health · Chưa có số đo" : StorageHealthSummary;
    public string StorageHealthDetails => _storageDiagnostic is { } detail
        ? (_storageHealth is null ? "Historical diagnostic only; no current storage values or saved session. " : "Startup source diagnostic; not Live. ") + detail
        : "No accepted storage health diagnostic.";
    // Fixed product coverage, not a machine probe or an assertion that a source works on this device.
    private static readonly IReadOnlyList<SystemOverviewEntry> SensorCoverage = Array.AsReadOnly<SystemOverviewEntry>([
        new("CPU / physical RAM", "Available with verified deployment", "Implemented", "Windows system counters", "Live values and source quality appear on the Live page; accuracy qualification is separate."),
        new("Battery / AC power", "Available with system monitoring", "Implemented", "Windows system power status", "Charge and AC status only; battery wear and discharge power are not measured."),
        new("Logical drive capacity", "Available with system monitoring", "Implemented", "DriveInfo", "Selected logical drive only; not SSD identity or health."),
        new("Graphics adapter names", "Startup inventory", "Implemented", "Windows display inventory", "Names do not prove physical device identity, activity or power state."),
        new("GPU engine / memory usage", "Experimental; may be N/A", "Unqualified", "PDH counters", "Only an approved hardware profile enables these sources. Instance counters are not whole-device usage or installed VRAM capacity."),
        new("Disk read / write speed", "Experimental; may be N/A", "Unqualified", "PDH counters", "Reported instances are not mapped to a logical drive or confirmed SSD."),
        new("NVMe health / temperature", "Experimental startup snapshot", "Unqualified", "Selected NVMe health query", "One explicitly selected slot; permission and driver support vary. No overall health guarantee."),
        new("GPU temperature, clocks and power", "Optional reviewed sensor profile", "Implemented; device support varies", "Installed NVIDIA NVML", "Source-local readings appear below when explicitly enabled. Polling may wake or keep NVIDIA graphics awake. No driver is installed by Nexalyt."),
        new("Reported GPU memory capacity", "Optional reviewed sensor profile", "Implemented; source-specific", "Windows DXCore / NVIDIA NVML", "Capacity, framebuffer total/used and maximum shared memory have different scopes. They are not interchangeable or cross-mapped by index."),
        new("CPU temperature, clocks and power", "Automatic isolated sensor host", "Detected hardware, installed driver and Windows permission dependent", "Hardware sensor library / vendor drivers", "The product preserves sensor identity, units and freshness. No fixed CPU topology is assumed. Reported clocks are not relabeled as effective clocks."),
        new("iGPU / dGPU active or sleeping", "Unknown", "No qualified source", "Not collected", "No inferred Active/Idle state. The NVIDIA NVML source may wake or keep the discrete GPU awake."),
        new("Session recording", "Bounded RAM and optional file recording", "Explicit opt-in", "Existing accepted Live frames", "RAM copies are volatile. File recording requires a separately approved storage root; see Session files for availability and save status."),
    ]);
    public IReadOnlyList<SystemOverviewEntry> HardwareCoverage { get; } = SensorCoverage;
    private GpuInventorySnapshot? _gpuInventory;
    private bool _gpuChanged;
    private bool _gpuPresentationFailed;
    private IReadOnlyList<GpuAdapterCard> _gpuAdapters = Array.Empty<GpuAdapterCard>();
    private IReadOnlyList<GpuDescriptionGroup> _gpuDescriptionGroups = Array.Empty<GpuDescriptionGroup>();
    private readonly ObservableCollection<PerformanceCounterRow> _counterRows = [];
    private readonly ReadOnlyObservableCollection<PerformanceCounterRow> _counterView;
    private PerformanceCounterSnapshot? _counterSnapshot, _lastCounterAccepted;

    private string? _counterError = "CounterSourceNotIncluded";
    private bool _counterChanged, _counterPresentationFailed;
    private long _counterAcceptedAt;
    private string? _counterPublishedStatus, _counterPublishedDetails, _counterTerminalDetails;
    private CancellationTokenSource? _readCancellation;
    private Task? _cancelRequest;
    private TaskCompletionSource? _drained;
    private bool _stopping;
    private int _powerTransition;
    private long _acceptedAt;
    private long _acceptedFrequency;
    private DashboardState _state;
    private readonly bool _monitoringEnabled;
    private bool _powerNotificationsReady;
    private bool _monitoringGuardReady = true;
    private bool _monitoringPreparation;
    private bool _monitoringGuardActive;
    private bool _shutdown;
    private Guid _acceptedSessionId;
    private Guid _retiredSessionId;
    private CancellationTokenSource? _monitoringCancellation;
    private Task? _monitoringTask;
    private bool _monitoringUsed;
    private bool _preserveStoppedHistory;
    private string? _monitoringFailure;
    private string? _guardFailureDetails;
    private (string Code, string Guidance)? _previewStartupFailure;
    public const int MaximumMonitoringSamples = 30;
    public int MonitoringSampleLimit { get; }
    internal bool ExtendedSessions { get; }
    internal bool ContinuousMonitoring { get; }
    internal TimeSpan MonitoringTimeLimit => TimeSpan.FromSeconds(ExtendedSessions ? 600 : 100);
    internal bool MonitoringTimeLimitReached { get; private set; }

    public MainViewModel(IObservationProvider provider, TimeProvider? timeProvider = null, TimeSpan? displayMaximumAge = null,
        bool enableMonitoring = false, bool extendedSessions = false, Func<IObservationProvider>? newSession = null, bool privatePreview = false, SystemOverview? systemOverview = null, CollectorProfile? previewProfile = null, IRecordingSessionStore? recordingStore = null, bool continuousMonitoring = false)
    {
        ArgumentNullException.ThrowIfNull(provider);
        var providerId = provider.Id;
        ArgumentException.ThrowIfNullOrWhiteSpace(providerId);
        var capabilities = provider.Capabilities;
        var capabilityCount = capabilities?.Count ?? 0;
        if (providerId.Length > 128 || capabilityCount is <= 0 or > MaximumMetrics)
        {
            throw new ArgumentException("A bounded nonempty capability catalog is required.", nameof(provider));
        }

        var catalog = new MetricCapability[capabilityCount];
        for (var index = 0; index < catalog.Length; index++)
        {
            var capability = capabilities![index];
            if (capability is null || capability.MetricId.Length > 128 || capability.Unit.Length > 32 ||
                capability.Api.Length > 128 || capability.Scope.Length > 128)
            {
                throw new ArgumentException("Invalid or oversized capability.", nameof(provider));
            }

            catalog[index] = capability;
        }

        if (catalog.Select(capability => capability.MetricId).Distinct(StringComparer.Ordinal).Count() != catalog.Length)
        {
            throw new ArgumentException("Duplicate metric capability.", nameof(provider));
        }

        _provider = provider;
        _fileStore = recordingStore; _fileView = new(_savedFiles);
        if ((extendedSessions && !enableMonitoring) || (newSession is not null && !extendedSessions))
        {
            throw new ArgumentException("Explicit extended monitoring profile required.", nameof(extendedSessions));
        }
        if (privatePreview && enableMonitoring && !extendedSessions) { throw new ArgumentException("PreviewRequiresBoundedExtendedProfile", nameof(extendedSessions)); }
        if (previewProfile is { IsCombined: true } && (!privatePreview || !enableMonitoring || !extendedSessions ||
            (newSession is not null && !continuousMonitoring && !previewProfile.IsIntegratedOverview) ||
            !catalog.SequenceEqual(previewProfile.Capabilities))) { throw new ArgumentException("CombinedPreviewProfileMismatch", nameof(previewProfile)); }
        PreviewProfile = previewProfile ?? CollectorProfile.CpuRam;
        Overview = systemOverview ?? SystemOverview.Unavailable;
        _startupGpuChoices = CreateStartupGpuChoices(Overview.DisplayAdapterNames);
        OverviewGpuChoices = _startupGpuChoices;
        HomeGpuChoices = _startupGpuChoices;
        _selectedOverviewGpuKey = _startupGpuChoices[0].Key;
        IsPrivatePreview = privatePreview;
        ExtendedSessions = extendedSessions;
        ContinuousMonitoring = continuousMonitoring;
        MonitoringSampleLimit = extendedSessions ? 600 : MaximumMonitoringSamples;
        _newSession = newSession;
        _monitoringEnabled = enableMonitoring;
        _powerNotificationsReady = !RequiresPowerNotifications;
        _providerId = providerId;
        _capabilities = Array.AsReadOnly(catalog);
        _time = timeProvider ?? TimeProvider.System;
        _diagnostics = new(_time);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(_time.TimestampFrequency);
        _retentionUtc = _time.GetUtcNow(); _retentionTicks = _time.GetTimestamp(); _retentionFrequency = _time.TimestampFrequency;
        _displayMaximumAge = displayMaximumAge ?? TimeSpan.FromSeconds(5);
        if (_displayMaximumAge <= TimeSpan.Zero || _displayMaximumAge > TimeSpan.FromMinutes(1))
        {
            throw new ArgumentOutOfRangeException(nameof(displayMaximumAge));
        }

        _counterView = new(_counterRows);
        _recordedSessionView = new(_recordedSessions);
        _recordedSessions.CollectionChanged += (_, _) => PropertyChanged?.Invoke(this, new(nameof(RecentRecordedSessions)));
        _counterPublishedStatus = CounterStatus; _counterPublishedDetails = CounterDetails;
        Cards = new ReadOnlyObservableCollection<MetricCard>(_cards);
        HistoryReadings = new ReadOnlyObservableCollection<MetricObservation>(_historyReadings);
        foreach (var card in MissingCards(privatePreview ? enableMonitoring ? "LivePreparing" : "PreviewDeploymentUnavailable" : enableMonitoring ? "MonitoringNotStarted" : "NotLoaded")) { _cards.Add(card); }
        HistoryMetrics = Array.AsReadOnly(catalog.Select(item => item.MetricId).ToArray());
        HistoryMetricChoices = Array.AsReadOnly(_cards.Select(card => new KeyValuePair<string, string>(card.Capability.MetricId, card.Title)).ToArray());
        _selectedHistoryMetric = HistoryMetrics[0];
        NotifyRecording();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public string Title { get; } = "Nexalyt — System Performance Suite";
    public IReadOnlyList<MetricCard> Cards { get; }
    public string ReadingsText => string.Join(Environment.NewLine, Cards.Select(card => card.Summary));
    public DashboardState State => _state;
    public CollectorProfile PreviewProfile { get; }
    private bool IsCombinedPreview => PreviewProfile.IsCombined;
    public SystemOverview Overview { get; }
    public IReadOnlyList<GpuAdapterCard> GpuAdapters => _gpuAdapters;
    public IReadOnlyList<GpuDescriptionGroup> GpuDescriptionGroups => _gpuDescriptionGroups;
    public string GpuSummary => _gpuPresentationFailed ? "Display inventory presentation is unavailable. Live numeric monitoring is unaffected."
        : _gpuInventory is null ? "GPU inventory is not available for this view. GPU activity and sensors have not been measured."
        : _gpuInventory.Quality == MeasurementQuality.Unavailable ? "The source did not provide display inventory. This does not prove that no GPU exists."
        : (_gpuInventory.Quality == MeasurementQuality.Synthetic ? "Supplied test display inventory - not your hardware. " : "Startup display inventory. ") +
            "Reports are grouped by identical name, not physical GPU identity or count. Activity, sleep and integrated/discrete role remain unverified." +
            (_gpuInventory.IsTruncated ? " Inventory is limited; additional display reports may be omitted." : string.Empty);
    public string GpuDetails => _gpuInventory is not { } inventory ? "No accepted inventory snapshot."
        : $"API: {inventory.SourceApi}; quality: {inventory.Quality}; captured UTC: {inventory.TimestampUtc:O}; retained display records: {inventory.Adapters.Count}; description groups: {_gpuDescriptionGroups.Count}; limited: {inventory.IsTruncated}. Session-local aliases, not physical identity. Inventory is not refreshed during this session.";
    public IReadOnlyList<PerformanceCounterRow> CounterRows => _counterPresentationFailed ? Array.Empty<PerformanceCounterRow>() : _counterView;
    public string CounterStatus => _counterPresentationFailed ? "Additional counter display is unavailable. CPU/RAM monitoring is unaffected."
        : _counterError switch
        {
            "CounterSourceRejected" => "Additional counter data failed validation. No value is displayed; CPU/RAM monitoring continues.",
            "CounterSourceUnavailable" => "Additional counters could not be read. No hardware failure is inferred.",
            "CounterSourceExpired" => "Additional counter values expired. A fresh source snapshot is required.",
            "CounterSourceStopped" => "Additional counters are stopped. No current value is displayed.",
            _ => _counterSnapshot is null ? "GPU engine and disk activity counters are not included with this monitoring profile."
                : DescribeCounterAvailability(_counterSnapshot),
        };
    private static string DescribeCounterAvailability(PerformanceCounterSnapshot snapshot)
    {
        var available = 0;
        foreach (var reading in snapshot.Readings) { if (reading.Kind != PerformanceCounterKind.OverviewProcessGpu && reading.Measurement.Value is not null) { available++; } }
        var prefix = snapshot.SourceQuality == MeasurementQuality.Synthetic ? "Supplied test counters — not your hardware. " : string.Empty;
        if (available == 0)
        {
            return prefix + (snapshot.Reason == "PdhWarmup" ? "Waiting for another valid counter snapshot."
                : "No current counter values are available. N/A is not zero; no hardware failure is inferred.");
        }
        var coverage = snapshot.Reason == "PdhGpuEngineLimit" ? " GPU engine readings are omitted because the instance limit was exceeded; other channels continue." : string.Empty;
        var unavailable = snapshot.Readings.Count(reading =>
            reading.Kind != PerformanceCounterKind.OverviewProcessGpu && reading.Measurement.Value is null);
        return $"{prefix}{available} current source values; {unavailable} unavailable. Adapter and disk scope is shown with each source." + coverage;
    }

    public string CollectorLifecycleStatus
    {
        get
        {
            var collector = IsolatedCollector;
            if (collector is null) { return "Collector status is not provided by this source."; }
            if (collector.CleanupPending)
            {
                return collector.IsRetired || State is DashboardState.Stopping or DashboardState.Cancelling
                ? "Collector cleanup is pending; process exit is not confirmed." : "Collector session is active; process exit is not yet confirmed.";
            }
            if (collector.LastExitCode is { } exit)
            { return exit == 0 ? "Collector stopped normally; process exit confirmed." : "Collector ended unexpectedly. Inspect Advanced Details."; }
            return collector.IsRetired ? "Collector stopped; process exit information is unavailable." : "Collector has not started.";
        }
    }
    public string? OverviewWorkerNotice => IsolatedCollector is { } worker
        ? worker.CleanupPending && (worker.IsRetired || State is DashboardState.Stopping or DashboardState.Cancelling or DashboardState.Faulted)
            ? State is DashboardState.Stopping or DashboardState.Cancelling
                ? "Đang dừng Live và xác nhận worker đã thoát…"
                : "Chưa xác nhận worker đã thoát. Xem Chi tiết nâng cao."
            : worker.LastExitCode is not (null or 0) ? "Worker đã dừng bất thường. Xem Chi tiết nâng cao." : null
        : null;

    public string CollectorLifecycleDetails
    {
        get
        {
            if (IsolatedCollector is not { } collector) { return "No owned-worker evidence is provided by this source."; }
            var state = $"Owned worker: retired={collector.IsRetired}; cleanup pending={collector.CleanupPending}; exit code={collector.LastExitCode?.ToString(CultureInfo.InvariantCulture) ?? "N/A"}. Process exit is not hardware/driver safety qualification.";
            var failure = DiagnosticBuffer.DescribeReadFailure(collector.LastReadFailure);
            if (collector.LastReadFailure is not null && collector.WorkerReadStage is { } phase) { failure += $" Worker read phase={phase} (request-correlated diagnostic, not proof of cause)."; }
            return failure.Length == 0 ? state : state + " Retained failed attempt: " + failure +
                ". readMs is total attempt time, including verification/startup; phase-only cost is unknown. Optional event collection remains separately controlled.";
        }
    }
    public string CounterScopeNotice { get; } = "Unassigned GPU engine instances are not total GPU usage or proof of Active/Idle. Reported disk instances are not mapped to a drive letter or confirmed SSDs. Counter instances are fixed at session start; later games/hotplug may be absent. PDH memory values are usage, not installed VRAM capacity. DXCore reports capacity/shared maximum/type; NVIDIA sensor values are scoped to their NVML device. These source-local device numbers are not cross-mapped. Zero utilization is not proof of sleep.";
    public string CounterDetails => _counterSnapshot is { } snapshot ? "Current source diagnostic. " + DescribeCounterDiagnostic(snapshot)
        : _counterTerminalDetails is { } terminal ? "Historical diagnostic only; no current counter values or saved session. " + terminal
        : "No accepted performance-counter snapshot.";

    private static string DescribeCounterDiagnostic(PerformanceCounterSnapshot snapshot)
    {
        var available = 0;
        string? firstIssue = null;
        foreach (var reading in snapshot.Readings)
        {
            if (reading.Measurement.Value is not null) { available++; }
            else { firstIssue ??= reading.Measurement.Reason; }
        }
        // Only validated fixed reasons/counts/clocks; no source values,aliases,paths or exceptions retained.
        var text = string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"Source schema {snapshot.SchemaVersion}; sequence {snapshot.Sequence}; source quality {snapshot.SourceQuality}; entries {snapshot.Readings.Count}; available {available}; N/A {snapshot.Readings.Count - available}; source reason {snapshot.Reason ?? "NotProvided"}; first unavailable/invalid reading reason {firstIssue ?? "NotProvided"}; capture {snapshot.CaptureStarted}..{snapshot.CaptureCompleted} @ {snapshot.TimestampFrequency} Hz; UTC {snapshot.TimestampUtc:O}. No physical-device mapping.");
        return text.Length <= 768 ? text : "Source diagnostic exceeded the display limit; no values retained.";
    }


    public bool IsPrivatePreview { get; }
    public bool DiagnosticsEnabled
    {
        get => _diagnostics.Enabled;
        set
        {
            if (value == _diagnostics.Enabled) { return; }
            _diagnostics.SetEnabled(value, State);
            _diagnosticsChanged = false;
            if (value) { RecordDiagnostic(DiagnosticEvent.Context, _monitoringFailure ?? Cards[0].Reason); }
            NotifyDiagnostics();
            PropertyChanged?.Invoke(this, new(nameof(DiagnosticsEnabled)));
        }
    }
    public string DiagnosticsText => _diagnostics.Report;
    internal void RecordDiagnostic(DiagnosticEvent kind, string? reason = null)
    {
        if (!_diagnostics.Enabled) { return; }
        var collector = IsolatedCollector;
        if (_diagnostics.Add(kind, State, reason, collector?.CleanupPending, collector?.LastExitCode, collector?.LastReadFailure)) { _diagnosticsChanged = true; }
    }
    internal void RecordDiagnosticResources(DevelopmentLab.ResourcePoint point)
    {
        if (_diagnostics.Resources(point)) { _diagnosticsChanged = true; }
    }
    internal bool HasRetainedGuardFailure => _guardFailureDetails is not null;
    internal SupportGuardFailure? GuardFailureSnapshot { get; private set; }
    public string GuardFailureDetails => _guardFailureDetails ?? "No retained resource guard failure context.";
    internal void RecordGuardFailure(DevelopmentLab.ResourceBudget budget)
    {
        if (_shutdown || _guardFailureDetails is not null) { return; }
        if (budget.DescribeFailure() is not { } details) { return; }
        _guardFailureDetails = details; GuardFailureSnapshot = budget.SupportFailure(); _diagnosticsChanged = true;
    }
    internal void ClearGuardFailure()
    {
        if (_guardFailureDetails is null) { return; }
        _guardFailureDetails = null; GuardFailureSnapshot = null; _diagnosticsChanged = true;
    }
    internal void ExpireDiagnostics()
    {
        _diagnosticsChanged |= _diagnostics.Expire();
        if (!_diagnosticsChanged) { return; }
        _diagnosticsChanged = false;
        NotifyDiagnostics(); // Existing UI tick: no diagnostic observer reentrancy inside Start/Stop.
    }
    private void NotifyDiagnostics()
    {
        try { PropertyChanged?.Invoke(this, new(nameof(DiagnosticsText))); PropertyChanged?.Invoke(this, new(nameof(GuardFailureDetails))); }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            _diagnostics.SetEnabled(false); // Optional diagnostic observers cannot prevent Live Stop/cleanup.
        }
    }
    public bool CanStartRecording => _monitoringEnabled && _monitoringCancellation is { IsCancellationRequested: false } && State == DashboardState.Ready &&
        HasRecordingMetrics && !_recording && !_fileBusy && !_fileStarting && !_fileFinalizing && _recordedSessions.Count < MaximumRamSessions && TotalRecordedFrames < InMemoryHistoryBuffer.MaximumFrames &&
        TotalRecordingPayloadBytes < InMemoryHistoryBuffer.MaximumPayloadBytes && !_shutdown && !_stopping && Volatile.Read(ref _powerTransition) == 0;
    public bool CanStopRecording => _recording && !_shutdown;
    public bool CanClearRecording => !_recording && !_shutdown && _filePlayback is null && _selectedRecordedSession is not null;
    public ReadOnlyObservableCollection<RamRecordingSession> RecordedSessions => _recordedSessionView;
    private int _recentRecordingRowLimit = 3;
    public IReadOnlyList<RamRecordingSession> RecentRecordedSessions =>
        _recordedSessions.AsEnumerable().Reverse().Take(_recentRecordingRowLimit).ToArray();

    internal void SetRecentRecordingRowLimit(int rows)
    {
        var limit = Math.Clamp(rows, 0, 3);
        if (_recentRecordingRowLimit == limit) { return; }
        _recentRecordingRowLimit = limit;
        PropertyChanged?.Invoke(this, new(nameof(RecentRecordedSessions)));
    }
    public bool CanSelectRecordedSession => !_recording && !_shutdown && _recordedSessions.Count > 0;
    public int TotalRecordedFrames => _recordedSessions.Sum(session => session.FrameCount) + (_recording ? _recordedFrames.Count : 0);
    public int TotalRecordingPayloadBytes => _recordedSessions.Sum(session => session.PayloadBytes) + (_recording ? _recordedBytes : 0);
    public RamRecordingSession? SelectedRecordedSession
    {
        get => _selectedRecordedSession;
        set
        {
            if (ReferenceEquals(value, _selectedRecordedSession) && _filePlayback is null || _recording || _shutdown) { return; }
            if (value is null || !_recordedSessions.Contains(value)) { return; }
            SelectRamSession(value);
        }
    }
    private void SelectRamSession(RamRecordingSession value)
    {
        _filePlayback = null;
        _selectedRecordedSession = value;
        _recordedFrames.Clear(); _recordedFrames.AddRange(value.Frames);
        _recordedBytes = value.PayloadBytes; _recordedMeasured = value.Measured;
        _recordedSynthetic = value.Synthetic; _recordedMissing = value.Missing;
        _recordedGap = value.Gap; _recordingOutcome = value.Outcome; _showRecordedSession = true;
        _followLatestHistory = true; _historySelectionSequence = null;
        UpdateReviewCatalog(_capabilities); UpdateHistoryReadings(); NotifyRecording(); NotifyHistory();
    }
    public bool HasRecordedSession => _recording || _recordedFrames.Count > 0 || _filePlayback is not null;
    public int RecordedFrameCount => _recordedFrames.Count;
    public int RecordingPayloadBytes => _recordedBytes;
    public string RecordingDetails { get; private set; } = "No captured RAM session.";
    public string RecordingHeadline => $"System recording · {_recordingOutcome} · {RecordedFrameCount} samples";
    public string RecordingElapsed
    {
        get
        {
            if (_recording) { return _time.GetElapsedTime(_recordingStartedAt).ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture); }
            if (_recordedFrames.Count == 0) { return "00:00:00"; }
            var first = _recordedFrames[0];
            var last = _recordedFrames[^1];
            var seconds = (last.CaptureCompleted - first.CaptureStarted) / (double)first.Observations[0].TimestampFrequency;
            return seconds >= 0 && seconds < TimeSpan.MaxValue.TotalSeconds
                ? TimeSpan.FromSeconds(seconds).ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture)
                : "—";
        }
    }
    public string RecordingStatus { get; private set; } = string.Empty;
    public bool ShowRecordedSession
    {
        get => _showRecordedSession;
        set
        {
            if (value == _showRecordedSession) { return; }
            if (value && !HasRecordedSession) { throw new InvalidOperationException("NoRamSession"); }
            _showRecordedSession = value;
            if (!value && _filePlayback is not null) { _filePlayback = null; UpdateReviewCatalog(_capabilities); }
            UpdateHistoryReadings(); NotifyHistory();
            PropertyChanged?.Invoke(this, new(nameof(ShowRecordedSession)));
        }
    }

    public void StartRecording()
    {
        if (!CanStartRecording) { throw new InvalidOperationException("RamRecordingStartUnavailable"); }
        _filePlayback = null;
        _selectedRecordedSession = null; _recordedFrames.Clear(); _recordedBytes = 0;
        _recordedMeasured = _recordedSynthetic = _recordedMissing = 0; _recordedGap = false;
        _recordingStartedAt = _time.GetTimestamp();
        _firstRecordingSourceTick = _lastRetainedRecordingTick = null;
        _lastRecordingSource = null;
        _recording = true; _recordingGeneration++; _recordingOutcome = "Capturing";
        _showRecordedSession = true;
        UpdateReviewCatalog(_capabilities); UpdateHistoryReadings(); NotifyRecording(); NotifyHistory();
    }

    public void StopRecording()
    {
        if (!CanStopRecording) { throw new InvalidOperationException("RamRecordingNotActive"); }
        FinishRamRecording("Stopped by user");
        NotifyRecording();
    }

    public void ClearRecording()
    {
        if (!CanClearRecording) { throw new InvalidOperationException("RamRecordingClearUnavailable"); }
        if (_selectedRecordedSession is not { } selected || !_recordedSessions.Remove(selected))
        { throw new InvalidOperationException("RamRecordingSelectionUnavailable"); }
        if (_recordedSessions.Count > 0) { SelectRamSession(_recordedSessions[^1]); }
        else { ClearRamRecording(); }
    }

    private void FinishRamRecording(string outcome)
    {
        if (!_recording) { return; }
        _recording = false; _recordingGeneration++; _recordingOutcome = outcome;
        _lastRecordingSource = null;
        BeginFinishFileCapture();
        if (_recordedFrames.Count > 0)
        {
            _recordingNumber = _recordingNumber == int.MaxValue ? 1 : _recordingNumber + 1;
            var session = new RamRecordingSession(_recordingNumber, _recordedFrames, _recordedBytes,
                _recordedMeasured, _recordedSynthetic, _recordedMissing, _recordedGap, outcome);
            _recordedSessions.Add(session); _selectedRecordedSession = session;
        }
        if (_recordedFrames.Count == 0) { _showRecordedSession = false; UpdateHistoryReadings(); NotifyHistory(); }
    }

    private void ClearRamRecording()
    {
        _filePlayback = null;
        _recordedSessions.Clear(); _selectedRecordedSession = null;
        _recording = false; _recordingGeneration++; _recordedFrames.Clear(); _recordedBytes = 0;
        _recordingOutcome = "Cleared"; _showRecordedSession = false;
        _lastRecordingSource = null;
        _recordedMeasured = _recordedSynthetic = _recordedMissing = 0; _recordedGap = false;
        UpdateHistoryReadings(); NotifyRecording(); NotifyHistory();
    }

    private void CaptureRamFrame(HistoryFrame? sourceFrame, HistoryFrame? recorded, bool retain, long generation)
    {
        if (!_recording || generation != _recordingGeneration) { return; }
        if (sourceFrame is null || retain && recorded is null)
        {
            if (_fileCapturing && _fileStore is { } rejected) { rejected.AbortCapture(rejected.Status.RecordingId); }
            FinishRamRecording("Frame rejected");
        }
        else if (_time.GetElapsedTime(_recordingStartedAt).TotalMinutes >= _recordingDurationMinutes ||
                 _firstRecordingSourceTick is { } first && RecordingSecondsSince(first, sourceFrame) > _recordingDurationMinutes * 60)
        {
            FinishRamRecording(RecordingDurationOutcome);
        }
        else
        {
            var discarded = sourceFrame.Observations[0].DiscardedReadCount;
            if (_lastRecordingSource is { } previous)
            {
                _recordedGap |= sourceFrame.Sequence - previous.Sequence != 1 ||
                    discarded != previous.Discarded;
            }
            _lastRecordingSource = (sourceFrame.Sequence, discarded);
            if (!retain) { return; }
            var frame = recorded!;
            var sessionQuota = _saveFile ? InMemoryHistoryBuffer.MaximumPayloadBytes : _recordingRamQuotaMiB * BytesPerMiB;
            if (frame.PayloadBytes > InMemoryHistoryBuffer.MaximumPayloadBytes - TotalRecordingPayloadBytes ||
                frame.PayloadBytes > sessionQuota - _recordedBytes)
            {
                FinishRamRecording("Memory budget reached");
            }
            else
            {
                _firstRecordingSourceTick ??= sourceFrame.CaptureStarted;
                _lastRetainedRecordingTick = sourceFrame.CaptureCompleted;
                foreach (var item in frame.Observations)
                {
                    if (item.Measurement.Quality == MeasurementQuality.Measured) { _recordedMeasured++; }
                    else if (item.Measurement.Quality == MeasurementQuality.Synthetic) { _recordedSynthetic++; }
                    else { _recordedMissing++; }
                }
                _recordedFrames.Add(frame); _recordedBytes += frame.PayloadBytes;
                if (_fileCapturing && _fileStore is { } store)
                {
                    var admission = store.TryAppend(frame);
                    if (admission is not (RecordingAdmission.Accepted or RecordingAdmission.Duplicate))
                    {
                        _fileMessage = $"File admission stopped: {admission}. RAM capture continues; no complete file is claimed.";
                        store.AbortCapture(store.Status.RecordingId);
                        BeginFinishFileCapture();
                    }
                }
                if (TotalRecordedFrames == InMemoryHistoryBuffer.MaximumFrames) { FinishRamRecording("300-frame limit reached across RAM library"); }
            }
        }
        NotifyRecording();
    }

    private void NotifyRecording()
    {
        if (_recordedFrames.Count == 0) { RecordingDetails = "No captured RAM session."; }
        else
        {
            var first = _recordedFrames[0]; var last = _recordedFrames[^1];
            var seconds = (double)(last.CaptureCompleted - first.CaptureStarted) / first.Observations[0].TimestampFrequency;
            var start = first.Observations.Min(item => item.Measurement.TimestampUtc);
            var end = last.Observations.Max(item => item.Measurement.TimestampUtc);
            RecordingDetails = string.Create(CultureInfo.InvariantCulture,
                $"Source duration: {seconds:0.###} s. UTC correlation: {start:yyyy-MM-dd HH:mm:ss.fff} to {end:yyyy-MM-dd HH:mm:ss.fff}. Numeric core readings: {_recordedMeasured} measured, {_recordedSynthetic} synthetic, {_recordedMissing} missing/invalid/stale. ") +
                (_recordedGap ? "Source gaps detected; missing event count is unknown. " : "No sequence/discard discontinuity observed. ") +
                "RAM only; not saved. Source timestamps and quality are retained; this is not an accuracy certificate.";
        }
        RecordingStatus = $"RAM session only — {_recordingOutcome}; {_recordedFrames.Count} snapshots. " +
            "RAM copies are not saved by themselves; closing loses these copies. Stop Recording leaves Live running. " +
            $"Library: {_recordedSessions.Count}/{MaximumRamSessions} completed sessions, {TotalRecordedFrames}/300 snapshots, {TotalRecordingPayloadBytes}/8388608 accounted bytes. " +
            "Delete a selected RAM session to free capacity. " + FileRecordingSummary;
        foreach (var name in new[] { nameof(CanExportSystemRecording), nameof(CanImportSystemRecording), nameof(TransferStatus), nameof(CanStartRecording), nameof(CanStopRecording), nameof(CanClearRecording), nameof(HasRecordedSession),
            nameof(RecordedSessions), nameof(SelectedRecordedSession), nameof(CanSelectRecordedSession), nameof(TotalRecordedFrames), nameof(TotalRecordingPayloadBytes),
            nameof(RecordingCardStatus), nameof(RecordingSaveLabel), nameof(RecordingQuotaLabel), nameof(CanChangeRecordingSettings),
            nameof(CanChangeRecordingRamQuota), nameof(FileRecordingSummary), nameof(CanChooseFileRecording), nameof(CanUseFileLibrary), nameof(CanOpenFile), nameof(CanDeleteFile),
            nameof(RecordedFrameCount), nameof(RecordingPayloadBytes), nameof(RecordingHeadline), nameof(RecordingElapsed), nameof(RecordingStatus), nameof(RecordingDetails), nameof(ShowRecordedSession) })
        { PropertyChanged?.Invoke(this, new(name)); }
    }
    private bool CanUseIdleHistory => !_monitoringPreparation && (!_stopping || (_preserveStoppedHistory && State == DashboardState.Stopped)) && _drained is null;
    private bool CollectorRetired => _provider is IsolatedObservationProvider { IsRetired: true };
    public bool RequiresPowerNotifications => _provider is IsolatedObservationProvider;
    public bool CanRefresh => !_monitoringEnabled && CanUseIdleHistory && !CollectorRetired && Volatile.Read(ref _powerTransition) == 0;
    public bool CanCancel => !_monitoringEnabled && State == DashboardState.Refreshing;
    public string Status => IsPrivatePreview
        ? !_monitoringEnabled ? "Live Monitoring: unavailable" : IsCombinedPreview ? $"Live System Overview: {State}" : $"Live CPU / RAM: {State}"
        : _monitoringEnabled
        ? $"CPU / RAM Development Lab — {State} — {MonitoringSamples}/{MonitoringSampleLimit} samples"
        : $"Monitor — {State} — live activation remains gated; no optimization";
    private bool _operatorPausedPreview;
    private int _previewReadAttempts;
    private long? _previewBudgetStarted;
    private bool RecoverableRead => RenewableProduct &&
        _monitoringFailure is "CollectorReadTimedOut" or "CollectorSessionRetired" &&
        _provider is IsolatedObservationProvider { RetiredAfterTimeout: true };
    private bool PreviewMayRenew => RecoverableRead || _operatorPausedPreview && (ContinuousMonitoring || PreviewProfile.IsIntegratedOverview &&
        _previewReadAttempts < MonitoringSampleLimit && PreviewRemaining > TimeSpan.Zero);
    private TimeSpan PreviewRemaining => _previewBudgetStarted is { } started
        ? MonitoringTimeLimit - _time.GetElapsedTime(started) : MonitoringTimeLimit;
    private bool _manualFirstStart;
    public bool CanResumePreview => IsPrivatePreview && CanStartMonitoring &&
        (CanRenewSession || _manualFirstStart && !_monitoringUsed && !_monitoringGuardActive);

    internal bool DeferInitialLive(bool autoStart)
    {
        if (autoStart || !ContinuousMonitoring || !IsPrivatePreview || !CanStartMonitoring || _monitoringUsed) { return false; }
        _manualFirstStart = true;
        PropertyChanged?.Invoke(this, new(nameof(CanResumePreview)));
        return true;
    }

    internal void MarkOperatorPause()
    {
        if ((ContinuousMonitoring || PreviewProfile.IsIntegratedOverview) && _monitoringCancellation is not null)
        { _operatorPausedPreview = true; }
    }

    private bool CanRenewSession => (!IsPrivatePreview || PreviewMayRenew) && ExtendedSessions && _newSession is not null && _monitoringUsed && !_monitoringGuardActive &&
        State == DashboardState.Stopped && _drained is null && _monitoringCancellation is null &&
        _monitoringTask?.IsCompleted != false && (RecoverableRead || (_monitoringFailure is null or "RefreshCancelled") &&
        (_provider is not IsolatedObservationProvider isolated || (!isolated.CleanupPending &&
            (isolated.LastExitCode == 0 || (isolated.LastExitCode is null && isolated.IsRetired && isolated.Resources is null)))));
    public bool CanStartMonitoring => _monitoringEnabled && (!IsPrivatePreview || !_monitoringUsed || PreviewMayRenew) && !_shutdown && _powerNotificationsReady && _monitoringGuardReady &&
        _monitoringCancellation is null && Volatile.Read(ref _powerTransition) == 0 &&
        ((!_monitoringUsed && !_stopping && !CollectorRetired) || CanRenewSession);
    public bool CanStopMonitoring => _monitoringPreparation || _monitoringCancellation is not null;
    public int MonitoringSamples { get; private set; }
    internal Task MonitoringCompletion => _monitoringTask ?? Task.CompletedTask;
    internal IsolatedObservationProvider? IsolatedCollector => _provider as IsolatedObservationProvider;
    public bool IsMinimized { get; set; }
    internal bool ConserveLive { get; set; }
    public string MonitoringNotice => IsPrivatePreview
        ? _monitoringEnabled
            ? IsCombinedPreview
                ? DescribeCombinedPreviewNotice()
                : ContinuousMonitoring ? "Live runs until paused, closed or stopped by a safety check. " + RecordingAvailabilityNotice
                : $"CPU/RAM monitoring: Live starts automatically after safety checks; at most {MonitoringSampleLimit} samples or {MonitoringTimeLimit.TotalMinutes:0} minutes, then stops without automatic restart. Recent history is RAM only. No GPU polling or Windows changes. " + RecordingAvailabilityNotice
            : "Live Monitoring is unavailable because this application deployment could not be verified. No collector has started. Use a complete verified installation; do not run as Administrator or change Windows security settings."
        : _monitoringEnabled
        ? $"Read-only CPU/RAM Development Lab. Start explicitly; at most{MonitoringSampleLimit} samples or{MonitoringTimeLimit.TotalSeconds:0}s, then the worker stops. No disk recording or Windows changes."
        : "Live collection is inactive. Missing readings are N/A, not zero. No Windows changes or optimization.";
    private string DescribeCombinedPreviewNotice()
    {
        var sources = $"Live system overview: CPU/RAM, battery/power, selected drive {PreviewProfile.VolumeRoot} space and startup display inventory.";
        if (PreviewProfile.IncludesWindowsVolumeHealth) { sources += " Windows reports health for the single supported physical disk mapped to the Windows volume at startup."; }
        else if (PreviewProfile.IncludesStorageHealth) { sources += " Selected-device NVMe health is a one-time startup snapshot, not Live."; }
        if (PreviewProfile.IncludesPerformanceCounters)
        {
            sources += " Configured optional counters: disk read/write rates";
            if (PreviewProfile.IncludesGpuPerformanceCounters) { sources += ", GPU engine instances"; }
            if (PreviewProfile.IncludesGpuMemory) { sources += ", dedicated/shared GPU memory usage"; }
            sources += ". Availability and physical-device mapping are unverified.";
        }
        if (PreviewProfile.IncludesNativeGpu) { sources += " GPU sensor polling is enabled and may wake or keep NVIDIA graphics awake; this is separate from recording."; }
        return sources + (ContinuousMonitoring ? " Live runs until paused, closed or stopped by a safety check. " :
            $" At most {MonitoringSampleLimit} reads or {MonitoringTimeLimit.TotalMinutes:0} minutes; Pause Live/Close stops the owned worker, no automatic restart. ") +
            "Drive space is not SSD health. GPU activity/sleep and installed VRAM capacity across sources remain unverified; optional capacity and sensor values keep their source-specific meaning; missing readings are N/A. No Windows changes. " + RecordingAvailabilityNotice;
    }
    public string ReadingSummary => State == DashboardState.Ready
        ? $"Current display — Measured: {Cards.Count(card => card.Quality == MeasurementQuality.Measured)}; " +
            $"Synthetic: {Cards.Count(card => card.Quality == MeasurementQuality.Synthetic)}; " +
            $"Unavailable: {Cards.Count(card => card.Quality == MeasurementQuality.Unavailable)}; " +
            $"Invalid: {Cards.Count(card => card.Quality == MeasurementQuality.Invalid)}; " +
            $"Stale: {Cards.Count(card => card.Quality == MeasurementQuality.Stale)}. N/A is not zero."
        : _previewStartupFailure is { } startup
        ? $"Startup check: {startup.Code}. No collector started. No current snapshot is displayed."
        : "No current snapshot is displayed. RAM history, if present, is historical only.";

    // Called by the composition root before binding the never-started unavailable Preview.
    internal void SetPreviewStartupFailure((string Code, string Guidance) failure)
    {
        if (!IsPrivatePreview || _monitoringEnabled || _state != DashboardState.Idle || _previewStartupFailure is not null)
        { throw new InvalidOperationException("StartupFailureRequiresUnavailablePreview"); }
        _previewStartupFailure = failure;
    }
    public bool IsUnactivatedPreview => _previewStartupFailure?.Code == "PreviewNotActivated";
    internal bool RequiresNormalLaunch => _previewStartupFailure?.Code == "UnsupportedLaunchContext";
    internal bool MayRetryTimedOutRead => CanResumePreview && RecoverableRead;

    public string RefreshGuidance => IsPrivatePreview ? PreviewGuidance : _monitoringEnabled ? MonitoringGuidance
        : CollectorRetired && State is not (DashboardState.Stopping or DashboardState.Stopped)
        ? _provider is IsolatedObservationProvider { CleanupPending: true } || Cards[0].Reason == "CollectorCleanupUnconfirmed"
            ? "Collector cleanup is not confirmed. This session cannot retry; no replacement worker is allowed. Stop and request review."
            : "Collector session retired; no late result is displayed. Refresh cannot restart it. A separately authorized new session is required; no automatic retry or elevation."
        : State switch
        {
            DashboardState.Idle => "Choose Refresh to request one snapshot. There is no automatic collection or retry.",
            DashboardState.Refreshing => "Reading one snapshot off the UI thread. Cancel requests cancellation; no second refresh is admitted.",
            DashboardState.Cancelling => "Cancellation requested. Waiting for the owned read and callbacks to finish; retry is disabled until they drain.",
            DashboardState.Cancelled => "Refresh cancelled; no late result is displayed. Choose Refresh to try again after the attempt drains.",
            DashboardState.Faulted => FaultGuidance + (CanRefresh
                ? " Choose Refresh to retry manually. No automatic retry or elevation."
                : " Waiting for the owned attempt to drain before retry. No automatic retry or elevation."),
            DashboardState.Stopping => "Stopping: waiting for the owned read and callbacks. No replacement worker or new refresh is allowed.",
            DashboardState.Stopped when Volatile.Read(ref _powerTransition) != 0 =>
                "Power lifecycle protection stopped this session. A new authorized session is required; no automatic resume or current values.",
            DashboardState.Stopped => "Monitor stopped. This monitor instance cannot restart; no current values are retained.",
            _ when Cards.All(card => card.Reason == "LiveAdapterNotActivated" && card.Capability.Api == "NotActivated") =>
                "Live collection is inactive by design. Refresh cannot activate adapters. N/A does not mean a hardware fault.",
            _ when Cards.Any(card => card.Reason == "DisplayFreshnessExpired") =>
                "Display freshness expired or its clock changed. Choose Refresh for a new snapshot; RAM history is not a current reading.",
            _ => "Snapshot accepted, not proof of source accuracy or availability. Inspect each quality/reason; Synthetic is not a machine measurement. Choose Refresh for another snapshot.",
        };
    private string PreviewGuidance => !_monitoringEnabled
        ? _previewStartupFailure is { } startup
            ? startup.Guidance + " Current values remain N/A; no collector started and no automatic retry."
            : "Live unavailable: its required deployment manifest or files are missing, invalid or not trusted. Current values remain N/A; no automatic retry."
        : Cards[0].Reason == "CollectorCleanupUnconfirmed"
        ? "Live cleanup is not confirmed. This monitoring session cannot restart. Keep the app open and request support."
        : Volatile.Read(ref _powerTransition) != 0
        ? RenewableProduct ? "Live is waiting for power transition cleanup. Current readings are unavailable."
            : "Live stopped for a power transition. No automatic resume; current readings are unavailable."
        : RecoverableRead && CanResumePreview
        ? "The collector timed out and closed. Resume Live to start a fresh session."
        : State == DashboardState.Stopped
        ? (_monitoringFailure is not (null or "RefreshCancelled")
            ? _monitoringFailure switch
            {
                "CpuBudgetExceeded" => "Live stopped because Nexalyt exceeded the monitoring session's CPU budget. Inspect the resource guard context in Advanced Details. ",
                "PrivateMemoryBudgetExceeded" => "Live stopped because Nexalyt exceeded the monitoring session's private memory budget. Inspect the resource guard context in Advanced Details. ",
                _ => "Live stopped after a read failure or safety check. See Advanced Details; no automatic retry. "
            }
            : !ContinuousMonitoring && (MonitoringSamples == MonitoringSampleLimit || MonitoringTimeLimitReached ||
                PreviewProfile.IsIntegratedOverview && (_previewReadAttempts >= MonitoringSampleLimit || PreviewRemaining <= TimeSpan.Zero))
                ? "Live reached the monitoring session's sample/time limit and stopped safely. "
                : "Live is paused. ") + (CanResumePreview
                ? "Choose Resume Live for a fresh guarded worker. Saved RAM recordings remain available."
                : "Recent Live history remains in RAM. This monitoring session does not restart automatically.")
        : State is DashboardState.Stopping or DashboardState.Cancelling
        ? "Stopping Live: waiting for the owned read and worker cleanup."
        : State == DashboardState.Faulted
        ? FaultGuidance + " Live is ending without automatic retry."
        : !_powerNotificationsReady || !_monitoringGuardReady || MonitoringSamples == 0
        ? "Preparing Live Monitoring and checking safety limits. Recording becomes available when Live is ready and never starts automatically."
        : IsCombinedPreview ? "Supported Live readings update automatically. Display inventory is a startup snapshot; GPU activity/sleep remains unverified. " + RecordingAvailabilityNotice
        : "Live CPU/RAM updates automatically. Recording is separate; recent history is volatile and bounded.";
    private string MonitoringGuidance => Cards[0].Reason == "CollectorCleanupUnconfirmed"
        ? "Collector cleanup is not confirmed. This session cannot restart; do not start a replacement. Stop and request review."
        : Volatile.Read(ref _powerTransition) != 0
        ? "Power lifecycle protection stopped this session. A new authorized session is required; no automatic resume or current values."
        : State == DashboardState.Stopped
        ? (_monitoringFailure is not (null or "RefreshCancelled")
            ? _monitoringFailure is "PrivateMemoryBudgetExceeded" or "CpuBudgetExceeded" or "InvalidResourceSample" or
                "ResourcePointBoundExceeded" or "ResourceReadFailed" or "TrialDeadlineExceeded" or "WindowNotVisible" or
                "StartUnavailable" or "ReadinessFailed" or "TrialOperationFailed" or "ReportWriteFailed"
                ? "Monitoring stopped after a resource limit or safety check failed. No current values are displayed; see Advanced Details. "
                : "Monitoring ended after a read failure. No current values are displayed; inspect the source explanation in Advanced Details. "
            : MonitoringSamples == MonitoringSampleLimit
                ? $"The {MonitoringSampleLimit}-sample Development Lab session is complete. "
                : "Monitoring stopped. ") +
            "Retained RAM history is available for inspection or clearing. " +
            (CanStartMonitoring ? "Choose Start Monitoring for a fresh session; prior RAM history will be cleared."
                : "This session cannot restart.")
        : State is DashboardState.Stopping or DashboardState.Cancelling
        ? "Stopping monitoring: waiting for the owned read and worker cleanup. No new samples or replacement worker are admitted."
        : State == DashboardState.Faulted
        ? FaultGuidance + " This session is ending; no automatic retry or restart."
        : CollectorRetired
        ? "Collector session retired. Start cannot replace or restart it; a new authorized session is required."
        : !_powerNotificationsReady
        ? "Preparing power lifecycle protection. Start remains unavailable until initialization succeeds. No sampling has started."
        : !_monitoringGuardReady
        ? "Checking resource limits before monitoring. Stop cancels preparation; no hardware sampling has started."
        : CanStartMonitoring
        ? "Choose Start Monitoring to begin this bounded CPU/RAM session."
        : "CPU/RAM monitoring is active. Stop ends the session and its owned worker; accepted RAM history remains inspectable.";
    private string FaultGuidance => Cards[0].Reason switch
    {
        "ObservationContractViolation" => "Snapshot rejected: source data failed validation. No partial or fabricated values are displayed.",
        "CancellationCallbackFailed" => "A cancellation callback failed. Current values are hidden; this does not prove the source stopped safely.",
        _ => "The snapshot could not be read. Current values are hidden; private exception details are not displayed.",
    };
    public IReadOnlyList<string> HistoryMetrics { get; private set; }
    public IReadOnlyList<KeyValuePair<string, string>> HistoryMetricChoices { get; private set; }
    public string HistoryMetricLabel => HistoryMetricChoices.FirstOrDefault(item => item.Key == SelectedHistoryMetric).Value ?? "Metric";
    public string HistoryMetricUnit => _selectedHistoryMetric is { } metric && _historyCounterChoices.TryGetValue(metric, out var counter) ? counter.Unit : ReviewCapabilities.FirstOrDefault(item => item.MetricId == SelectedHistoryMetric)?.Unit ?? "";
    public string HistoryChartCaption => _filePlayback is { } file ? file.State == RecordingReadState.VerifiedInMemory && !file.SealedUnpublished ? "File session — historical, validated format" : "File prefix — incomplete/corrupt/unpublished; not a complete session" : ShowRecordedSession ? "Captured system session — historical memory copy" :
        _monitoringCancellation is not null && State == DashboardState.Ready ? "Live trend — recent source samples in RAM" : "History trend — historical samples in RAM";
    // Read-only live UI projections; immutable observations/snapshots remain separate from these bindings.
    public IReadOnlyList<MetricObservation> HistoryReadings { get; }
    public int HistoryFrameCount => _historySnapshot?.Frames.Count ?? 0;
    public int HistoryPayloadBytes => _historySnapshot?.PayloadBytes ?? 0;
    public long HistoryEvictedCount => _historySnapshot?.EvictedCount ?? 0;
    public bool CanClearHistory => !ShowRecordedSession && CanUseIdleHistory && _monitoringCancellation is null && HistoryFrameCount > 0;
    public string HistoryStatus { get; private set; } = "NoAcceptedFrames";
    public string HistoryOverview => _filePlayback is { } file ? $"File review: {file.State}; {file.Frames.Count} validated snapshots. Historical, not Live. No resume,repair or automatic publication." : ShowRecordedSession ? $"Captured system session: {RecordedFrameCount} snapshots — historical, not Live. Memory copy; use Export to keep a file. Live history continues separately." : $"{HistoryFrameCount} recent snapshots — RAM only, not live or saved. " +
        (HistoryStatus == "Cleared" ? "History cleared. " : string.Empty) +
        (HistoryEvictedCount > 0 ? "Older history rolled off to stay within memory/time limits. " : string.Empty) +
        (HistoryStatus is not ("Accepted" or "Cleared" or "NoAcceptedFrames")
            ? "The latest snapshot could not be added to history; current readings are separate. See Advanced Details."
            : "Older snapshots roll off as new source snapshots arrive.");
    public string HistoryStatistics => _historyStatistics; // Cached; accessibility reads do not recompute or allocate.
    public string HistorySummary => _filePlayback is { } file ? FilePlaybackDetails(file) : ShowRecordedSession ? $"Captured RAM session — {RecordedFrameCount}/300 frames; {RecordingPayloadBytes}/8388608 accounted bytes. Memory copy; see export status. Original timestamp/unit/source/quality/gaps retained; this is not the rolling Live history." : $"Volatile RAM only — {HistoryFrameCount}/{InMemoryHistoryBuffer.MaximumFrames} frames; " +
        $"{HistoryPayloadBytes}/{InMemoryHistoryBuffer.MaximumPayloadBytes} accounted bytes; " +
        $"{HistoryEvictedCount} evicted; {HistoryStatus}. Historical source values, NOT live or saved. " +
        "5-minute age advances with accepted source frames, not the display clock.";

    public string? SelectedHistoryMetric
    {
        get => _selectedHistoryMetric;
        set
        {
            if (value is not null && !HistoryMetrics.Contains(value, StringComparer.Ordinal))
            {
                throw new ArgumentException("Select a declared history metric.", nameof(value));
            }

            if (_selectedHistoryMetric == value) { return; }
            _selectedHistoryMetric = value;
            UpdateHistoryReadings();
            PropertyChanged?.Invoke(this, new(nameof(SelectedHistoryMetric)));
            PropertyChanged?.Invoke(this, new(nameof(HistoryMetricLabel)));
            PropertyChanged?.Invoke(this, new(nameof(HistoryMetricUnit)));
        }
    }

    public void ClearHistory()
    {
        if (ShowRecordedSession || !CanUseIdleHistory || _monitoringCancellation is not null) { throw new InvalidOperationException("HistoryClearNotReady"); }
        ClearHistoryCore(); // Does not reset the source high-water mark or current cards.
    }

    public Task LoadAsync(CancellationToken cancellationToken) => LoadCoreAsync(monitoringRead: false, cancellationToken);

    private async Task LoadCoreAsync(bool monitoringRead, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CancellationTokenSource cancellation;
        TaskCompletionSource drained;
        lock (_lifecycleGate)
        {
            if (_stopping || _drained is not null || CollectorRetired || Volatile.Read(ref _powerTransition) != 0 ||
                (_monitoringEnabled && (!monitoringRead || !_powerNotificationsReady || !_monitoringGuardReady)))
            {
                throw new InvalidOperationException("DashboardNotReadyForRefresh");
            }

            cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _readCancellation = cancellation;
            _cancelRequest = null;
            drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _drained = drained;
        }

        try
        {
            if (!_monitoringEnabled) { SetCards(MissingCards("RefreshInProgress")); }
            // After warmup,Live stays Ready while the next bounded read runs;freshness still expires old values.
            if (!monitoringRead || State != DashboardState.Ready) { SetState(DashboardState.Refreshing); }
            var previous = _lastAccepted;
            var previousCounters = _lastCounterAccepted;
            var previousHealth = _storageHealth;
            var recordingGeneration = _recordingGeneration;
            var recordingActive = _recording;
            var recordingMetrics = _recording ? _recordingMetrics : RecordingMetrics.All;
            var recordingInterval = _recording ? _recordingIntervalSeconds : 0;
            var lastRecordingTick = _recording ? _lastRetainedRecordingTick : null;
            var result = await Task.Run(async () =>
            {
                cancellation.Token.ThrowIfCancellationRequested();
                var batch = await _provider.ReadAsync(cancellation.Token).ConfigureAwait(false);
                cancellation.Token.ThrowIfCancellationRequested();
                var observations = ValidateAndSnapshot(batch, previous);
                if (IsPrivatePreview && observations.Any(item => item.Measurement.Quality == MeasurementQuality.Synthetic))
                {
                    throw new InvalidDataException("ObservationContractViolation");
                }
                var inventory = (_provider as IGpuInventoryProvider)?.GpuInventory;
                if (inventory is not null && (inventory.SessionId != observations[0].SessionId || inventory.ProviderId != _providerId ||
                    inventory.TimestampFrequency != observations[0].TimestampFrequency || inventory.CaptureCompleted > observations.Max(item => item.CaptureCompleted) ||
                    (IsPrivatePreview && inventory.Quality == MeasurementQuality.Synthetic)))
                { throw new InvalidDataException("ObservationContractViolation"); }
                var outcome = HistoryFrame.TryCreate(observations, _capabilities, out var frame);
                cancellation.Token.ThrowIfCancellationRequested();
                var health = (_provider as IStorageHealthSnapshotProvider)?.StorageHealth;
                if (health is not null && !ReferenceEquals(health, previousHealth))
                {
                    if (previousHealth is not null || IsPrivatePreview && (!PreviewProfile.IncludesStorageHealth || health.SourceQuality == MeasurementQuality.Synthetic))
                    { throw new InvalidDataException("StorageSnapshotRejected"); }
                    CollectorProtocol.ValidateStorageHealthOwner(health, observations);
                    var capture = health.Observations[0]; var now = _time.GetUtcNow();
                    if (capture.TimestampFrequency != _time.TimestampFrequency || capture.CaptureCompleted > _time.GetTimestamp() ||
                        capture.Measurement.TimestampUtc > now || now - capture.Measurement.TimestampUtc > TimeSpan.FromSeconds(5) ||
                        (PreviewProfile.NvmeSlot is { } slot && capture.DeviceAlias != "nvme-slot-" + slot) ||
                        (capture.DeviceAlias == StorageHealthSnapshot.MappedNvmeAlias) != PreviewProfile.IncludesMappedNvme)
                    { throw new InvalidDataException("StorageSnapshotRejected"); }
                }
                var counters = ReadCounterProjection(observations, previousCounters);
                if (frame is not null)
                {
                    outcome = frame.TryAttachSources(inventory, counters.Snapshot, health, counters.Error, out frame);
                }
                var retain = recordingActive && frame is not null && (lastRecordingTick is not { } tick || recordingInterval == 0 ||
                    RecordingSecondsSince(tick, frame) >= recordingInterval);
                var recordingFrame = retain ? ProjectRecordingFrame(frame!, recordingMetrics, _capabilities) : null;
                return (Observations: observations, Frame: frame, RecordingFrame: recordingFrame, Retain: retain,
                    Outcome: outcome, Inventory: inventory, Counters: counters, Health: health);
            }, cancellation.Token);

            // CancelAsync can defer linked-token callbacks: fence against the original request/Close before publication.
            if (_stopping || _shutdown || cancellationToken.IsCancellationRequested || cancellation.IsCancellationRequested || CollectorRetired || Volatile.Read(ref _powerTransition) != 0)
            {
                SetCards(MissingCards("RefreshCancelled"));
                SetState(_stopping ? DashboardState.Stopping : DashboardState.Cancelled);
                return;
            }

            var observations = result.Observations;
            var receivedAt = _time.GetTimestamp();
            var receivedFrequency = _time.TimestampFrequency;
            cancellation.Token.ThrowIfCancellationRequested();
            // Acceptance is a synchronous UI-owned commit; cancellation after this boundary may lose to completion.
            _lastAccepted = observations;
            if (!_gpuPresentationFailed && !ReferenceEquals(_gpuInventory, result.Inventory))
            {
                _gpuInventory = result.Inventory;
                _gpuChanged = true;
                _gpuAdapters = result.Inventory is { } inventory ? Array.AsReadOnly(inventory.Adapters.Select(adapter =>
                    new GpuAdapterCard(adapter, inventory.Quality == MeasurementQuality.Synthetic)).ToArray()) : Array.Empty<GpuAdapterCard>();
                _gpuDescriptionGroups = Array.AsReadOnly(_gpuAdapters.GroupBy(card => card.Name, StringComparer.Ordinal)
                    .Select(group => new GpuDescriptionGroup(group.ToArray())).ToArray());
            }
            SetStorageHealth(result.Health);
            SetCounterProjection(result.Counters.Snapshot, result.Counters.Rows, result.Counters.Error, receivedAt);
            _acceptedSessionId = observations[0].SessionId;
            _acceptedAt = receivedAt;
            _acceptedFrequency = receivedFrequency;
            // Preparation/encoding ran on the worker. Admission is bounded and never waits for a lock.
            var outcome = result.Frame is { } frame ? _history.TryAppend(frame, CancellationToken.None) : result.Outcome;
            if (outcome == HistoryResult.Accepted && result.Frame is { } accepted)
            {
                var first = accepted.Observations[0];
                if (first.TimestampFrequency == System.Diagnostics.Stopwatch.Frequency) { GamingHardwareSampled?.Invoke(accepted, _intelUhdReadings); }
                outcome = _history.TryGetSnapshot(first.SessionId, accepted.CaptureCompleted, first.TimestampFrequency,
                    out var snapshot, CancellationToken.None);
                if (outcome == HistoryResult.Accepted) { _historySnapshot = snapshot; }
            }

            HistoryStatus = outcome.ToString();
            CaptureRamFrame(result.Frame, result.RecordingFrame, result.Retain, recordingGeneration);
            if (!_deferLiveHistoryPresentation) { UpdateHistoryReadings(); }
            SetCards(observations.Select(MetricCard.FromObservation).ToArray());
            if (!monitoringRead || State != DashboardState.Ready) { SetState(DashboardState.Ready); }
            NotifyHistory();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested ||
            RenewableProduct && Volatile.Read(ref _powerTransition) != 0 &&
            _provider is IsolatedObservationProvider { LastReadFailure.Cause: "Cancelled", CleanupPending: false })
        {
            SetCards(MissingCards("RefreshCancelled"));
            SetState(_stopping ? DashboardState.Stopping : DashboardState.Cancelled);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // UI boundary: no raw exception/path, retry, elevation or fake fallback.
            var reason = _provider is IsolatedObservationProvider { IsRetired: true } isolated
                ? isolated.CleanupPending ? "CollectorCleanupUnconfirmed"
                    : exception is TimeoutException ? "CollectorReadTimedOut" : "CollectorSessionRetired"
                : exception is InvalidDataException ? "ObservationContractViolation" : "ObservationReadFailed";
            SetCards(MissingCards(reason));
            SetState(_stopping ? DashboardState.Stopping : DashboardState.Faulted);
        }
        finally
        {
            Task? cancelRequest;
            lock (_lifecycleGate)
            {
                cancelRequest = _cancelRequest;
                _readCancellation = null;
            }

            try
            {
                if (cancelRequest is not null)
                {
                    try
                    {
                        await cancelRequest;
                    }
                    catch (Exception exception) when (exception is not OutOfMemoryException)
                    {
                        SetCards(MissingCards("CancellationCallbackFailed"));
                        SetState(_stopping ? DashboardState.Stopping : DashboardState.Faulted);
                    }
                }
            }
            finally
            {
                lock (_lifecycleGate)
                {
                    cancellation.Dispose();
                    _readCancellation = null;
                    _cancelRequest = null;
                    _drained = null;
                }

                // Notification failures must propagate, but cannot strand a stop after work/callbacks drained.
                try
                {
                    // Manual refresh/terminal paths still publish readiness after drain. Successful Live polls
                    // cannot change Start/Stop readiness and must not re-announce unchanged state/status.
                    if (!monitoringRead || _stopping || State != DashboardState.Ready)
                    {
                        SetState(_stopping ? _provider is IsolatedObservationProvider { CleanupPending: true }
                            ? DashboardState.Stopping : DashboardState.Stopped : State);
                    }
                }
                finally { drained.TrySetResult(); }
            }
        }
    }

    public Task CancelRefreshAsync() => _monitoringEnabled ? StopMonitoringAsync() : CancelReadAsync();

    private async Task CancelReadAsync()
    {
        Task? request;
        lock (_lifecycleGate)
        {
            if (_readCancellation is null)
            {
                return;
            }

            request = _cancelRequest ??= _readCancellation.CancelAsync();
        }

        SetCards(MissingCards("RefreshCancelled"));
        SetState(_stopping ? DashboardState.Stopping : DashboardState.Cancelling);
        try
        {
            await request;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            SetCards(MissingCards("CancellationCallbackFailed"));
            SetState(_stopping ? DashboardState.Stopping : DashboardState.Faulted);
        }
    }

    // Thread-safe event boundary ONLY: retire the transport immediately, without touching UI-bound state.
    private int _powerEpoch;
    internal int PowerEpoch => Volatile.Read(ref _powerEpoch);
    internal bool RenewableProduct => ContinuousMonitoring && IsPrivatePreview && _fileStore is null &&
        _newSession is not null && RequiresPowerNotifications;
    internal bool WasLiveAtSuspend { get; private set; }

    public Task RetireForPowerTransition()
    {
        lock (_lifecycleGate)
        {
            _fileStore?.Retire();
            if (_provider is not IsolatedObservationProvider isolated) { return Task.CompletedTask; }
            if (Interlocked.Exchange(ref _powerTransition, 1) == 0)
            {
                WasLiveAtSuspend = RenewableProduct && _monitoringCancellation is { IsCancellationRequested: false } &&
                    !_operatorPausedPreview && !_stopping && !_shutdown;
            }
            Interlocked.Increment(ref _powerEpoch);
            return isolated.StopAsync();
        }
    }

    // UI-affine completion, also used if power-notification registration is unavailable.
    public async Task StopForPowerTransitionAsync()
    {
        _ = RetireForPowerTransition(); // StopAsync observes that same owned task and reports cleanup faults.
        await StopAsync();
    }

    internal Task DrainProductPowerAsync()
    {
        if (!RenewableProduct || Volatile.Read(ref _powerTransition) == 0) { return StopForPowerTransitionAsync(); }
        return _monitoringTask is null ? StopCoreAsync(preserveHistory: true) : StopMonitoringAsync();
    }

    internal bool FinishProductPowerTransition(int epoch)
    {
        lock (_lifecycleGate)
        {
            if (!RenewableProduct || epoch != _powerEpoch || _powerTransition == 0 || _shutdown ||
                _monitoringGuardActive || _monitoringTask?.IsCompleted == false || _monitoringCancellation is not null ||
                State != DashboardState.Stopped || _drained is not null ||
                _monitoringFailure is not (null or "RefreshCancelled" or "PowerLifecycleRequiresNewSession" or "CollectorSessionRetired") ||
                _provider is not IsolatedObservationProvider { IsRetired: true, CleanupPending: false, Resources: null,
                    LastExitCode: null or 0, LastReadFailure: null or { Cause: "Cancelled" } }) { return false; }
            _monitoringUsed = true;
            _manualFirstStart = false;
            _operatorPausedPreview = true;
            _monitoringFailure = null;
            Volatile.Write(ref _powerTransition, 0);
        }
        SetCards(MissingCards("MonitorStopped"));
        NotifyMonitoring();
        return CanResumePreview;
    }

    // UI-affine lifecycle confirmation, only after Window successfully subscribes; not collector execution authority.
    public void ConfirmPowerNotificationsReady()
    {
        if (_stopping || CollectorRetired || Volatile.Read(ref _powerTransition) != 0) { return; }
        _powerNotificationsReady = true;
        NotifyMonitoring();
    }

    internal async Task PrepareMonitoringGuardAsync(CancellationToken token)
    {
        if (!CanStartMonitoring) { throw new InvalidOperationException("MonitoringStartNotAvailable"); }
        var renew = CanRenewSession;
        ClearGuardFailure();
        _monitoringGuardReady = false;
        _manualFirstStart = false;
        _monitoringPreparation = true;
        _monitoringGuardActive = true;
        NotifyMonitoring();
        if (renew) { await RenewSessionAsync(token); }
    }

    internal void CompleteMonitoringGuard()
    {
        _monitoringGuardActive = false;
        _monitoringGuardReady = true;
        NotifyMonitoring();
    }

    internal void ConfirmMonitoringGuardReady()
    {
        if (_stopping || CollectorRetired || Volatile.Read(ref _powerTransition) != 0) { return; }
        _monitoringPreparation = false;
        _monitoringGuardReady = true;
        NotifyMonitoring();
    }

    public Task StartMonitoringAsync()
    {
        if (!CanStartMonitoring) { throw new InvalidOperationException("MonitoringStartNotAvailable"); }
        var renew = CanRenewSession;
        ClearGuardFailure();
        _monitoringUsed = true;
        RecordDiagnostic(DiagnosticEvent.LiveStarting);
        _monitoringCancellation = new();
        if (ContinuousMonitoring || PreviewProfile.IsIntegratedOverview)
        {
            _operatorPausedPreview = false;
            if (!ContinuousMonitoring)
            {
                _previewBudgetStarted ??= _time.GetTimestamp();
                var remaining = PreviewRemaining;
                _monitoringCancellation.CancelAfter(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero);
            }
        }
        else if (!ContinuousMonitoring) { _monitoringCancellation.CancelAfter(MonitoringTimeLimit); }
        // Owned UI-affine loop; every read itself runs on the existing non-UI worker. No accumulating timer ticks.
        return _monitoringTask = MonitorAsync(renew, _monitoringCancellation.Token);
    }

    private async Task MonitorAsync(bool renew, CancellationToken token)
    {
        await Task.Yield(); // Publish the owned task before callbacks can synchronously request Stop/Close.
        long? started = null;
        try
        {
            if (renew) { await RenewSessionAsync(token); _monitoringUsed = true; }
            NotifyMonitoring();
            started = _time.GetTimestamp(); _overviewLiveStartedAt = started;
            while (!_stopping && (ContinuousMonitoring ||
                MonitoringSamples < MonitoringSampleLimit && _time.GetElapsedTime(started.Value) < MonitoringTimeLimit))
            {
                token.ThrowIfCancellationRequested();
                if (!ContinuousMonitoring && PreviewProfile.IsIntegratedOverview)
                {
                    if (_previewReadAttempts >= MonitoringSampleLimit || PreviewRemaining <= TimeSpan.Zero) { break; }
                    _previewReadAttempts++;
                }
                await LoadCoreAsync(monitoringRead: true, token);
                if (State != DashboardState.Ready) { _monitoringFailure = Cards[0].Reason; break; }
                if (MonitoringSamples < int.MaxValue) { MonitoringSamples++; }
                NotifyMonitoringSample();
                if (ContinuousMonitoring || MonitoringSamples < MonitoringSampleLimit)
                {
                    await Task.Delay(TimeSpan.FromSeconds(IsMinimized ? 3 : ConserveLive ? 2 : 1), _time, token);
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { /* Stop owns cancellation and cleanup. */ }
        catch (InvalidOperationException error) when (error.Message == "DashboardNotReadyForRefresh" &&
            (_stopping || CollectorRetired || Volatile.Read(ref _powerTransition) != 0))
        {
            // Power/retirement can win after the button readiness check but before the first read's admission.
            _monitoringFailure = Volatile.Read(ref _powerTransition) != 0 ? "PowerLifecycleRequiresNewSession" : "CollectorSessionRetired";
        }
        finally
        {
            MonitoringTimeLimitReached = !ContinuousMonitoring && started is { } timestamp && _time.GetElapsedTime(timestamp) >= MonitoringTimeLimit;
            try { await StopCoreAsync(preserveHistory: RenewableProduct || Volatile.Read(ref _powerTransition) == 0); }
            finally
            {
                _monitoringCancellation?.Dispose();
                _monitoringCancellation = null;
                NotifyMonitoring();
            }
        }
    }

    public async Task StopMonitoringAsync()
    {
        if (_monitoringCancellation is { } cancellation) { await cancellation.CancelAsync(); }
        FinishRamRecording("Live stopped"); NotifyRecording();
        if (_monitoringTask is { } task) { await task; }
        else if (ExtendedSessions && (_monitoringPreparation || (_monitoringUsed && State == DashboardState.Stopped)))
        {
            _monitoringUsed = true; // Cancelled preparation still retires its dormant provider before any explicit restart.
            await StopCoreAsync(preserveHistory: true);
        }
        else { await StopAsync(); }
    }

    internal async Task StopForMonitoringGuardAsync(string reason)
    {
        RecordDiagnostic(DiagnosticEvent.SafetyStop, reason);
        _monitoringFailure = reason; // Fixed development-guard code, never raw exception text.
        await StopMonitoringAsync();
        if (State == DashboardState.Stopped)
        {
            _monitoringFailure = reason; // Cancellation of the in-flight read must not replace the guard's cause.
            SetCards(MissingCards(reason));
            NotifyMonitoring();
        }
    }

    private void NotifyMonitoringSample()
    {
        PropertyChanged?.Invoke(this, new(nameof(MonitoringSamples)));
        PropertyChanged?.Invoke(this, new(nameof(LiveIndicator)));
        PropertyChanged?.Invoke(this, new(nameof(LiveElapsed)));
        if (!IsPrivatePreview) { PropertyChanged?.Invoke(this, new(nameof(Status))); } // Legacy lab counter.
        else if (MonitoringSamples == 1) { PropertyChanged?.Invoke(this, new(nameof(RefreshGuidance))); }
    }

    private void NotifyMonitoring()
    {
        foreach (var name in new[] { nameof(CanStartMonitoring), nameof(CanResumePreview), nameof(CanStopMonitoring), nameof(MonitoringSamples), nameof(LiveIndicator), nameof(LiveElapsed), nameof(Status), nameof(RefreshGuidance), nameof(CanClearHistory), nameof(CollectorLifecycleStatus), nameof(CollectorLifecycleDetails), nameof(OverviewWorkerNotice) })
        {
            PropertyChanged?.Invoke(this, new(name));
        }
    }

    public async Task StopAsync()
    {
        if (!_shutdown) { RecordDiagnostic(DiagnosticEvent.ShutdownRequested); }
        _shutdown = true; // Close/disposal is terminal, unlike explicit Stop Monitoring.
        if (_monitoringCancellation is { } cancellation) { await cancellation.CancelAsync(); }
        if (_monitoringTask is { IsCompleted: false } task) { await task; }
        await StopCoreAsync(preserveHistory: false);
        await CloseFileStoreAsync();
    }

    private async Task StopCoreAsync(bool preserveHistory)
    {
        ExpireAcerSnapshot(false);
        Task? drain;
        lock (_lifecycleGate)
        {
            _stopping = true;
            _monitoringPreparation = false;
            drain = _drained?.Task;
        }
        FinishRamRecording("Live stopped"); NotifyRecording();

        SetCards(MissingCards("MonitorStopped"));
        SetState(drain is null && _provider is not IsolatedObservationProvider ? DashboardState.Stopped : DashboardState.Stopping);
        await CancelReadAsync();
        IOException? cleanupFailure = null;
        if (drain is not null)
        {
            // Retain ownership even if a provider ignores cancellation. Never abandon/retry it.
            await drain;
        }

        if (_provider is IsolatedObservationProvider isolated)
        {
            try { await isolated.StopAsync(); }
            catch (IOException) when (_shutdown && isolated is { CleanupPending: false, LastExitCode: not null })
            {
                // Kernel exit, pipe drain and handle release are already confirmed. Keep the
                // provider failure in diagnostics, but do not trap the window on terminal Close.
                RecordDiagnostic(DiagnosticEvent.Fault, "CollectorCleanupUnconfirmed");
            }
            catch (IOException)
            {
                SetCards(MissingCards("CollectorCleanupUnconfirmed"));
                SetState(DashboardState.Faulted);
                cleanupFailure = new IOException("CollectorCleanupUnconfirmed");
            }
        }
        try { await DrainFileCaptureAsync(); }
        catch (IOException error) { cleanupFailure ??= error; SetState(DashboardState.Faulted); }
        if (cleanupFailure is not null) { throw new IOException("OwnedWorkerCleanupUnconfirmed", cleanupFailure); }

        preserveHistory &= !_shutdown; // Close may have started while an explicit stop was draining.
        _preserveStoppedHistory = preserveHistory;
        SetCards(MissingCards(Volatile.Read(ref _powerTransition) != 0 ? "PowerLifecycleRequiresNewSession" :
            preserveHistory && _monitoringFailure is not null ? _monitoringFailure : "MonitorStopped"));
        SetState(DashboardState.Stopped);
        _lastAccepted = null;
        _lastCounterAccepted = null;
        if (!preserveHistory) { ClearHistoryCore(); ClearRamRecording(); _savedFiles.Clear(); _selectedFile = null; }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        ClearGuardFailure();
        _storageDiagnostic = null; _storageChanged = true;
    }

    private async Task RenewSessionAsync(CancellationToken token)
    {
        IObservationProvider? next = null;
        try
        {
            if (_provider is IAsyncDisposable disposable) { await disposable.DisposeAsync(); }
            token.ThrowIfCancellationRequested();
            if (_shutdown || Volatile.Read(ref _powerTransition) != 0) { throw new OperationCanceledException(token); }
            next = _newSession!(); // Static composition supplies a dormant provider; never a hardware read.
            if (next is null || ReferenceEquals(next, _provider) || next.Id != _providerId ||
                next is IsolatedObservationProvider { IsRetired: true } or IsolatedObservationProvider { CleanupPending: true } ||
                (next is IsolatedObservationProvider) != RequiresPowerNotifications || next.Capabilities.Count != _capabilities.Count ||
                Enumerable.Range(0, _capabilities.Count).Any(index => next.Capabilities[index] != _capabilities[index]))
            {
                throw new InvalidDataException("MonitoringSessionCatalogMismatch");
            }
            lock (_lifecycleGate)
            {
                token.ThrowIfCancellationRequested();
                if (_shutdown || Volatile.Read(ref _powerTransition) != 0) { throw new OperationCanceledException(token); }
                _provider = next;
                next = null;
                _stopping = false;
            }
            _retiredSessionId = _acceptedSessionId;
            _counterTerminalDetails = null; _counterChanged = true;
            _storageDiagnostic = null; _storageChanged = true;
            _lastAccepted = null;
            _lastCounterAccepted = null;
            _monitoringUsed = false;
            _preserveStoppedHistory = false;
            _monitoringFailure = null;
            MonitoringSamples = 0;
            MonitoringTimeLimitReached = false;
            ClearHistoryCore();
            SetCards(MissingCards("MonitoringNotStarted"));
            SetState(DashboardState.Idle);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            if (next is IAsyncDisposable disposable && !ReferenceEquals(next, _provider))
            {
                try { await disposable.DisposeAsync(); }
                catch (Exception cleanupError) when (cleanupError is not OutOfMemoryException)
                {
                    lock (_lifecycleGate) { _provider = next; } // Retain ownership if disposal could not be confirmed.
                    _monitoringFailure = "CollectorCleanupUnconfirmed";
                    throw new IOException("CollectorCleanupUnconfirmed");
                }
            }
            _monitoringFailure = "MonitoringSessionRenewalFailed";
            throw new IOException("MonitoringSessionRenewalFailed");
        }
    }

    public void ExpireReadings()
    {
        ExpireCounterReadings();
        if (State != DashboardState.Ready || !Cards.Any(card => card.Quality is MeasurementQuality.Measured or MeasurementQuality.Synthetic))
        {
            return;
        }

        var now = _time.GetTimestamp();
        if (_acceptedAt < 0 || _acceptedFrequency <= 0 || _time.TimestampFrequency != _acceptedFrequency || now < _acceptedAt ||
            (decimal)(now - _acceptedAt) / _acceptedFrequency >= _displayMaximumAge.Ticks / (decimal)TimeSpan.TicksPerSecond)
        {
            SetCards(Cards.Select(card => card.AsStale()).ToArray());
        }
    }

    private ReadOnlyCollection<MetricObservation> ValidateAndSnapshot(
        IReadOnlyList<MetricObservation> batch, IReadOnlyList<MetricObservation>? previous)
    {
        if (batch is null || batch.Count != _capabilities.Count)
        {
            throw new InvalidDataException("ObservationContractViolation");
        }

        var snapshot = new MetricObservation[_capabilities.Count];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < snapshot.Length; index++)
        {
            var observation = batch[index];
            if (observation is null || observation.ProviderId != _providerId ||
                observation.SchemaVersion != MetricObservation.CurrentSchemaVersion ||
                observation.ProviderVersion.Length > 128 || observation.Measurement.Reason?.Length > 512 ||
                !seen.Add(observation.Capability.MetricId) || !_capabilities.Contains(observation.Capability) ||
                (observation.Measurement.Unit == "%" && observation.Measurement.Value is < 0 or > 100) ||
                (observation.Measurement.Unit == "bool" && observation.Measurement.Value is { } binary && binary is not (0 or 1)) ||
                (observation.Measurement.Unit == "GiB" && observation.Measurement.Value is < 0))
            {
                throw new InvalidDataException("ObservationContractViolation");
            }

            if (index > 0 && !SameFrame(snapshot[0], observation))
            {
                throw new InvalidDataException("ObservationContractViolation");
            }

            snapshot[index] = observation;
        }

        var first = snapshot[0];
        if (previous is null && first.SessionId == _retiredSessionId) { throw new InvalidDataException("ObservationContractViolation"); }
        if (previous is not null)
        {
            var prior = previous[0];
            if (first.SessionId != prior.SessionId || first.Sequence <= prior.Sequence || first.DeviceAlias != prior.DeviceAlias ||
                first.ProviderVersion != prior.ProviderVersion || first.TimestampFrequency != prior.TimestampFrequency ||
                first.DiscardedReadCount < prior.DiscardedReadCount || snapshot.Any(current =>
                    current.CaptureStarted < previous.Single(old => old.Capability.MetricId == current.Capability.MetricId).CaptureCompleted))
            {
                throw new InvalidDataException("ObservationContractViolation");
            }
        }

        return Array.AsReadOnly(snapshot);
    }

    private static bool SameFrame(MetricObservation left, MetricObservation right) =>
        left.SessionId == right.SessionId && left.DeviceAlias == right.DeviceAlias &&
        left.ProviderVersion == right.ProviderVersion && left.Sequence == right.Sequence &&
        left.TimestampFrequency == right.TimestampFrequency && left.DiscardedReadCount == right.DiscardedReadCount;

    private MetricCard[] MissingCards(string reason) =>
        _capabilities.Select(capability => MetricCard.Missing(capability, _providerId, reason)).ToArray();

    private void ClearHistoryCore()
    {
        var outcome = _history.TryReset();
        HistoryStatus = outcome == HistoryResult.Accepted ? "Cleared" : outcome.ToString();
        if (outcome == HistoryResult.Accepted) { _historySnapshot = null; }
        UpdateHistoryReadings();
        NotifyHistory();
    }

    private bool _deferLiveHistoryPresentation;

    internal void SetLiveHistoryPresentationActive(bool active)
    {
        if (_deferLiveHistoryPresentation == !active) { return; }
        _deferLiveHistoryPresentation = !active;
        if (active) { UpdateHistoryReadings(); }
    }

    private void UpdateHistoryReadings()
    {
        _updatingHistory = true;
        try
        {
            IReadOnlyList<HistoryFrame>? frames = ShowRecordedSession ? ReviewFrames : _historySnapshot?.Frames;
            SynchronizeHistorySourceCatalog(frames);
            if (frames is not { Count: > 0 } || _selectedHistoryMetric is not { } metric)
            {
                if (_historyReadings.Count > 0) { _historyReadings.Clear(); }
            }
            else
            {
                var first = HistoricalValue(frames[0], metric);
                var removed = 0;
                while (removed < _historyReadings.Count && !ReferenceEquals(_historyReadings[removed], first)) { removed++; }
                if (removed == _historyReadings.Count)
                {
                    if (removed > 0) { _historyReadings.Clear(); } // Metric switch or no retained overlap.
                }
                else
                {
                    for (var index = 0; index < removed; index++) { _historyReadings.RemoveAt(0); }
                }
                // A captured session may share the first frame but end before the rolling view.
                while (_historyReadings.Count > frames.Count) { _historyReadings.RemoveAt(_historyReadings.Count - 1); }
                // Evict before appending: the live projection never exceeds the snapshot's300-frame bound.
                for (var index = _historyReadings.Count; index < frames.Count; index++)
                {
                    _historyReadings.Add(HistoricalValue(frames[index], metric));
                }
            }
        }
        finally { _updatingHistory = false; }
        RefreshHistorySelection();
        var statistics = DescribeHistoryStatistics();
        if (_historyStatistics != statistics)
        {
            _historyStatistics = statistics;
            PropertyChanged?.Invoke(this, new(nameof(HistoryStatistics)));
        }
        PropertyChanged?.Invoke(this, new(nameof(HistoryReadings)));
    }

    public bool FollowLatestHistory
    {
        get => _followLatestHistory;
        set
        {
            if (_updatingHistory || value == _followLatestHistory) { return; }
            _followLatestHistory = value;
            RefreshHistorySelection();
        }
    }
    public int HistorySelectionMaximum => Math.Max(0, _historyReadings.Count - 1);
    public bool HasHistorySamples => _historyReadings.Count > 0;
    public int HistorySelectionIndex
    {
        get => _historySelectionIndex;
        set
        {
            // Slider/ItemsControl coercion during collection changes is not user intent.
            if (!_updatingHistory && value >= 0 && value < _historyReadings.Count)
            { SelectedHistoryReading = _historyReadings[value]; }
        }
    }
    public MetricObservation? SelectedHistoryReading
    {
        get => _selectedHistoryReading;
        set
        {
            if (_updatingHistory || value is null || (!_followLatestHistory && ReferenceEquals(value, _selectedHistoryReading))) { return; }
            if (!_historyReadings.Any(item => ReferenceEquals(item, value))) { return; }
            _historySelectionSession = value.SessionId; _historySelectionSequence = value.Sequence;
            _followLatestHistory = false;
            RefreshHistorySelection();
        }
    }
    // Following moves the chart cursor, not table keyboard focus/scroll. An explicit row selection pins it.
    public MetricObservation? SelectedHistoryTableReading
    {
        get => _followLatestHistory ? null : _selectedHistoryReading;
        set => SelectedHistoryReading = value;
    }
    public IReadOnlyList<MetricCard> HistorySampleCards => _historySampleCards;
    public string HistorySelectionStatus => _historySelectionStatus;

    private void RefreshHistorySelection()
    {
        IReadOnlyList<HistoryFrame>? frames = ShowRecordedSession ? ReviewFrames : _historySnapshot?.Frames;
        var index = -1;
        if (frames is { Count: > 0 } && _historyReadings.Count == frames.Count)
        {
            if (_followLatestHistory) { index = frames.Count - 1; }
            else if (_historySelectionSequence is { } sequence)
            {
                for (var i = 0; i < frames.Count; i++)
                {
                    if (frames[i].Observations[0].SessionId == _historySelectionSession && frames[i].Sequence == sequence) { index = i; break; }
                }
            }
        }
        _historySelectionIndex = index;
        _selectedHistoryReading = index >= 0 ? _historyReadings[index] : null;
        SelectHistorySources(index >= 0 ? frames![index] : null);
        if (index >= 0)
        {
            var frame = frames![index];
            _historySelectionSession = frame.Observations[0].SessionId; _historySelectionSequence = frame.Sequence;
            if (_historySampleCards.Count == 0 || !ReferenceEquals(_historySampleCards[0].Observation, frame.Observations[0]))
            { _historySampleCards = Array.AsReadOnly(frame.Observations.Select(MetricCard.FromObservation).ToArray()); }
            var utc = frame.Observations.Min(item => item.Measurement.TimestampUtc);
            _historySelectionStatus = string.Create(CultureInfo.InvariantCulture,
                $"Historical sample {index + 1}/{frames.Count} — {utc:yyyy-MM-dd HH:mm:ss.fff} UTC. Source quality is retained; these values are {"historical, not Live"}.");
        }
        else
        {
            _historySampleCards = Array.Empty<MetricCard>();
            _historySelectionStatus = _historySelectionSequence is null ? "No historical sample selected."
                : "Selected sample is not retained in this view. Choose another sample or Follow latest; no value is substituted.";
        }
        // Publish together after all selection state is coherent; WPF can synchronously coerce slider/row bindings.
        _updatingHistory = true;
        try
        {
            foreach (var name in HistorySelectionProperties) { PropertyChanged?.Invoke(this, new(name)); }
        }
        finally { _updatingHistory = false; }
    }

    private string DescribeHistoryStatistics()
    {
        var readings = _historyReadings;
        if (readings.Count == 0) { return "No retained numeric samples."; }
        var unit = readings[0].Measurement.Unit;
        if (unit is "bool" or "bitmask") { return "Statistics are not calculated for status/bitmask readings."; }
        var count = 0; var measured = false; var synthetic = false;
        double minimum = double.PositiveInfinity, maximum = double.NegativeInfinity, mean = 0;
        foreach (var item in readings)
        {
            var reading = item.Measurement;
            if (reading.Value is not { } value || reading.Quality is not (MeasurementQuality.Measured or MeasurementQuality.Synthetic)) { continue; }
            count++; measured |= reading.Quality == MeasurementQuality.Measured; synthetic |= reading.Quality == MeasurementQuality.Synthetic;
            minimum = Math.Min(minimum, value); maximum = Math.Max(maximum, value);
            mean += value / count - mean / count; // Convex update avoids overflowing a sum of finite source values.
        }
        if (count == 0) { return "No retained numeric samples; missing or invalid values are excluded."; }
        if (measured && synthetic) { return "Statistics unavailable: measured and test values are mixed."; }
        return string.Create(CultureInfo.InvariantCulture,
            $"{(synthetic ? "Supplied test samples" : "Historical measured samples")}: Min {minimum:G6} | Max {maximum:G6} | Avg (sample mean) {mean:G6} {unit} | {count}/{readings.Count} numeric. Not time-weighted or Live.");
    }

    internal void SetLiveTrendVisible(bool visible) => LiveTrend.SetPresentationActive(visible);

    private void NotifyHistory()
    {
        LiveTrend.SetSnapshot(_historySnapshot);
        foreach (var name in HistoryProperties) { PropertyChanged?.Invoke(this, new(name)); }
    }

    private void SetCards(MetricCard[] cards)
    {
        for (var index = 0; index < cards.Length; index++)
        {
            if (!ReferenceEquals(_cards[index], cards[index])) { _cards[index] = cards[index]; }
        }
        // The collection is stable for the lifetime of the view and item replacements
        // already notify the ItemsControl. Avoid re-publishing the ItemsSource on every
        // accepted Live sample; manual refresh/state transitions still announce it.
        if (!_monitoringEnabled || State != DashboardState.Ready)
        {
            PropertyChanged?.Invoke(this, new(nameof(Cards)));
        }
        PropertyChanged?.Invoke(this, new(nameof(OverviewCpu)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewRam)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewRamCapacity)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewRamAvailable)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewDisk)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewPowerStatus)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewMemoryLabel)));
        PropertyChanged?.Invoke(this, new(nameof(OverviewStorageLabel)));
        PropertyChanged?.Invoke(this, new(nameof(ReadingsText)));
        PropertyChanged?.Invoke(this, new(nameof(ReadingSummary)));
        if (!_monitoringEnabled || State != DashboardState.Ready) { PropertyChanged?.Invoke(this, new(nameof(RefreshGuidance))); }
    }

    private (PerformanceCounterSnapshot? Snapshot, PerformanceCounterRow[] Rows, string? Error) ReadCounterProjection(
        ReadOnlyCollection<MetricObservation> observations, PerformanceCounterSnapshot? previous)
    {
        try
        {
            var snapshot = (_provider as IPerformanceCounterSnapshotProvider)?.PerformanceCounters;
            if (snapshot is null) { return (null, [], "CounterSourceNotIncluded"); }
            var first = observations[0];
            var now = _time.GetTimestamp();
            var utc = _time.GetUtcNow();
            if (snapshot.SessionId != first.SessionId || snapshot.ProviderId != _providerId || snapshot.Sequence != first.Sequence ||
                snapshot.TimestampFrequency != first.TimestampFrequency || snapshot.TimestampFrequency != _time.TimestampFrequency ||
                snapshot.CaptureCompleted > now || snapshot.CaptureStarted < observations.Min(item => item.CaptureStarted) ||
                snapshot.TimestampUtc > utc || utc - snapshot.TimestampUtc > _displayMaximumAge ||
                snapshot.Readings.Any(item => utc - item.Measurement.TimestampUtc > _displayMaximumAge) ||
                (previous is not null && previous.SessionId == snapshot.SessionId &&
                    (snapshot.Sequence <= previous.Sequence || snapshot.CaptureStarted < previous.CaptureCompleted)) ||
                (IsPrivatePreview && snapshot.SourceQuality == MeasurementQuality.Synthetic))
            { return (null, [], "CounterSourceRejected"); }
            return (snapshot, snapshot.Readings.Where(reading => reading.Kind != PerformanceCounterKind.OverviewProcessGpu).Select(reading => new PerformanceCounterRow(reading)).ToArray(), null);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        { return (null, [], "CounterSourceUnavailable"); } // Isolate optional-source faults;never expose exception text.
    }

    private void SetCounterProjection(PerformanceCounterSnapshot? snapshot, PerformanceCounterRow[] rows, string? error, long receivedAt)
    {
        if (_counterPresentationFailed) { return; }
        if (snapshot is null && _counterSnapshot is null && error == _counterError && rows.Length == 0 && _counterRows.Count == 0) { return; }
        if (snapshot is not null) { _counterTerminalDetails = null; }
        else if (error != "CounterSourceStopped")
        {
            _counterTerminalDetails = $"Display event {error ?? "CounterSourceUnavailable"}. " +
                (_counterSnapshot is { } previous ? DescribeCounterDiagnostic(previous) : "No accepted source metadata for this event.");
        }
        else if (_counterSnapshot is { } previous) { _counterTerminalDetails = DescribeCounterDiagnostic(previous); }
        _counterSnapshot = snapshot; _counterError = error; _counterAcceptedAt = receivedAt;

        if (snapshot is not null) { _lastCounterAccepted = snapshot; }
        try
        {
            while (_counterRows.Count > rows.Length) { _counterRows.RemoveAt(_counterRows.Count - 1); }
            for (var i = 0; i < rows.Length; i++)
            {
                if (i < _counterRows.Count) { _counterRows[i] = rows[i]; }
                else { _counterRows.Add(rows[i]); }
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            _counterPresentationFailed = true; _counterSnapshot = null;
            _counterTerminalDetails = "Counter presentation failed; source values are not current. No exception text retained.";
            try { _counterRows.Clear(); } catch (Exception nested) when (nested is not OutOfMemoryException) { }
        }
        _counterChanged = true;
    }

    internal void ExpireCounterReadings()
    {
        if (_counterSnapshot is not { } snapshot) { return; }
        var now = _time.GetTimestamp();
        if (_time.TimestampFrequency != snapshot.TimestampFrequency || now < _counterAcceptedAt ||
            _time.GetElapsedTime(_counterAcceptedAt, now) > _displayMaximumAge ||
            _time.GetUtcNow() - snapshot.TimestampUtc > _displayMaximumAge || _time.GetUtcNow() < snapshot.TimestampUtc)
        { SetCounterProjection(null, [], "CounterSourceExpired", now); }
    }

    internal void FlushCounterPresentation()
    {
        if (!_counterChanged) { return; }
        _counterChanged = false;
        try
        {
            RefreshOverviewGpuChoices();
            // Stable ItemsSource already observes bounded slot changes;no redundant reset or state announcement.
            if (_counterPresentationFailed) { PropertyChanged?.Invoke(this, new(nameof(CounterRows))); }
            var status = CounterStatus; var details = CounterDetails;
            if (_counterPublishedStatus != status)
            { _counterPublishedStatus = status; PropertyChanged?.Invoke(this, new(nameof(CounterStatus))); }
            if (_counterPublishedDetails != details)
            { _counterPublishedDetails = details; PropertyChanged?.Invoke(this, new(nameof(CounterDetails))); }
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            _counterPresentationFailed = true; _counterSnapshot = null;
            _counterTerminalDetails = "Counter presentation failed; source values are not current. No exception text retained.";
            try { _counterRows.Clear(); } catch (Exception nested) when (nested is not OutOfMemoryException) { }
        }
    }


    private void SetStorageHealth(StorageHealthSnapshot? health)
    {
        if (_storagePresentationFailed || ReferenceEquals(_storageHealth, health)) { return; }
        _storageHealth = health; _storageChanged = true;
        if (health is not null)
        {
            var available = health.Observations.Count(item => item.Measurement.Value is not null);
            var issue = health.Observations.FirstOrDefault(item => item.Measurement.Value is null)?.Measurement.Reason;
            // Retain one bounded diagnostic, never values, aliases, paths or arbitrary source text.
            var reason = issue switch
            {
                null => "NotProvided",
                "AccessDenied" or "NvmeSelectedSlotUnavailable" or "NvmeWin32InvalidFunction" or "NvmeWin32NotSupported" or
                "NvmeWin32InvalidParameter" or "NvmeReadFailed" or "NvmeOpenAccessDenied" or "NvmeOpenInvalidFunction" or
                "NvmeOpenNotSupported" or "NvmeOpenInvalidParameter" or "NvmeOpenFailed" or "NvmeQueryAccessDenied" or
                "NvmeQueryInvalidFunction" or "NvmeQueryNotSupported" or "NvmeQueryInvalidParameter" or "NvmeQueryNotReady" or "NvmeQueryFailed" or "NvmeResponseInvalid" or "NvmeReadAlreadyAttempted" or
                "StorageDescriptorAccessDenied" or "StorageDescriptorQueryUnavailable" or "NvmeTransportNotExposed" or
                "NvmeVolumeMappingUnconfirmed" or "NvmeVolumeOpenUnavailable" or "NvmeDeviceIdentityUnconfirmed" or
                "NvmeDeviceModelMismatch" or "NvmeDeviceIdentityChanged" or
                "NativeCallUnavailable" or "NvmeTemperatureUnavailable" or "NvmeTemperatureOutsidePlausibleRange" or
                "NvmeEnduranceEstimateSaturated" or "NvmeSparePercentageInvalid" or "NvmeCounterOutsideExactRange" => issue,
                _ => "UnrecognizedReason",
            };
            _storageDiagnostic = health.IsWindowsVolume
                ? $"Windows Storage startup sample; {available} values; UTC {health.Observations[0].Measurement.TimestampUtc:O}."
                : string.Create(CultureInfo.InvariantCulture,
                $"NVMe schema {health.SchemaVersion}; sequence {health.Sequence}; source quality {health.SourceQuality}; entries {health.Observations.Count}; available {available}; N/A {health.Observations.Count - available}; first unavailable/invalid reading reason {reason}; UTC {health.Observations[0].Measurement.TimestampUtc:O}.");
        }
        _storageHealthCards = health is null ? Array.Empty<MetricCard>()
            : Array.AsReadOnly(health.Observations.Select(MetricCard.FromObservation).ToArray());
        _storageHealthSummary = health is null ? "Storage snapshot cleared; no current health reading."
            : health.IsWindowsVolume ? $"Trạng thái ổ vật lý chứa phân vùng {PreviewProfile?.VolumeRoot} theo Windows Storage lúc mở phiên. UTC {health.Observations[0].Measurement.TimestampUtc:O}. {StorageHealthCards[0].StatusText}"
            : health.Observations[0].DeviceAlias == StorageHealthSnapshot.MappedNvmeAlias
            ? $"NVMe ổ vật lý chứa phân vùng {PreviewProfile.VolumeRoot} lúc mở phiên. UTC {health.Observations[0].Measurement.TimestampUtc:O}. {StorageHealthCards[0].StatusText}"
            : $"Startup snapshot - not Live. Captured UTC: {health.Observations[0].Measurement.TimestampUtc:O}. " +
              (health.SourceQuality == MeasurementQuality.Synthetic ? "Supplied test data. " : string.Empty) +
              "Selected slot is not stable device identity or a mapping to C:. No overall health guarantee.";
    }

    internal void FlushGpuPresentation()
    {
        if (_storageChanged)
        {
            _storageChanged = false;
            try
            {
                PropertyChanged?.Invoke(this, new(nameof(StorageHealthCards)));
                PropertyChanged?.Invoke(this, new(nameof(StorageHealthSummary)));
                PropertyChanged?.Invoke(this, new(nameof(OverviewStorageHealthLabel)));
                PropertyChanged?.Invoke(this, new(nameof(OverviewStorageLabel)));
                PropertyChanged?.Invoke(this, new(nameof(StorageHealthDetails)));
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                _storagePresentationFailed = true; _storageHealth = null; _storageHealthCards = Array.Empty<MetricCard>();
                _storageHealthSummary = "Storage snapshot presentation unavailable.";
                _storageDiagnostic = null;
            }
        }
        if (!_gpuChanged) { return; }
        _gpuChanged = false; // Existing UI tick, never new observers/reentrancy inside Start/Stop commit.
        try
        {
            PropertyChanged?.Invoke(this, new(nameof(GpuAdapters)));
            PropertyChanged?.Invoke(this, new(nameof(GpuDescriptionGroups)));
            PropertyChanged?.Invoke(this, new(nameof(OverviewGpuLabel)));
            PropertyChanged?.Invoke(this, new(nameof(GpuSummary)));
            PropertyChanged?.Invoke(this, new(nameof(GpuDetails)));
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            _gpuPresentationFailed = true; _gpuInventory = null; _gpuAdapters = Array.Empty<GpuAdapterCard>(); _gpuDescriptionGroups = Array.Empty<GpuDescriptionGroup>();
        }
    }

    private void SetState(DashboardState state)
    {
        if (state is DashboardState.Cancelled or DashboardState.Faulted or DashboardState.Stopping or DashboardState.Stopped && _gpuInventory is not null)
        {
            _gpuInventory = null; _gpuAdapters = Array.Empty<GpuAdapterCard>(); _gpuDescriptionGroups = Array.Empty<GpuDescriptionGroup>(); _gpuChanged = true;
        }
        if (state is DashboardState.Cancelled or DashboardState.Faulted or DashboardState.Stopping or DashboardState.Stopped)
        { SetStorageHealth(null); SetCounterProjection(null, [], "CounterSourceStopped", _time.GetTimestamp()); }
        var previous = _state;
        _state = state;
        if (previous != state)
        {
            if (state == DashboardState.Faulted) { RecordDiagnostic(DiagnosticEvent.Fault, Cards[0].Reason); }
            else if (state == DashboardState.Stopping) { RecordDiagnostic(DiagnosticEvent.Stopping, _monitoringFailure); }
            else if (state == DashboardState.Stopped) { RecordDiagnostic(DiagnosticEvent.Stopped, _monitoringFailure); }
        }
        foreach (var name in StateProperties)
        {
            PropertyChanged?.Invoke(this, new(name));
        }
    }

    private static readonly string[] StateProperties = [nameof(State), nameof(Status), nameof(LiveIndicator), nameof(LiveElapsed), nameof(ReadingSummary), nameof(RefreshGuidance),
        nameof(HistoryChartCaption), nameof(CanStartRecording), nameof(CanStopRecording), nameof(CanRefresh), nameof(CanCancel), nameof(CanClearHistory), nameof(CanStartMonitoring), nameof(CanStopMonitoring), nameof(CollectorLifecycleStatus), nameof(CollectorLifecycleDetails), nameof(OverviewWorkerNotice)];
    private static readonly string[] HistorySelectionProperties = [nameof(HistorySelectionMaximum), nameof(HasHistorySamples),
        nameof(HistorySelectionIndex), nameof(SelectedHistoryReading), nameof(SelectedHistoryTableReading), nameof(HistorySampleCards), nameof(HistorySelectionStatus), nameof(FollowLatestHistory),
        nameof(HistoryCounterRows), nameof(HistoryStorageCards), nameof(HistorySourceSummary), nameof(HistorySourceDetails)];
    private static readonly string[] HistoryProperties = [nameof(HistoryFrameCount), nameof(HistoryPayloadBytes), nameof(HistoryEvictedCount),
        nameof(HistoryStatus), nameof(HistoryOverview), nameof(HistorySummary), nameof(CanClearHistory), nameof(HistoryChartCaption)];
}
