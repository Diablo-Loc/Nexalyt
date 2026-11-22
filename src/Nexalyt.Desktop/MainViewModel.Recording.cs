using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using Nexalyt.Contracts;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Desktop;

public sealed partial class MainViewModel
{
    [Flags]
    internal enum RecordingMetrics
    {
        Cpu = 1, Ram = 2, Gpu = 4, Disk = 8, Power = 16,
        All = Cpu | Ram | Gpu | Disk | Power,
    }

    private const int MaximumRecordingMinutes = 5;
    private const int BytesPerMiB = 1024 * 1024;
    private RecordingMetrics _recordingMetrics = RecordingMetrics.All;
    private int _recordingDurationMinutes = MaximumRecordingMinutes;
    private int _recordingIntervalSeconds;
    private int _recordingRamQuotaMiB = InMemoryHistoryBuffer.MaximumPayloadBytes / BytesPerMiB;
    private long _recordingStartedAt;
    private (long Sequence, long Discarded)? _lastRecordingSource;
    private long? _lastRetainedRecordingTick;
    private long? _firstRecordingSourceTick;

    public IReadOnlyList<int> RecordingDurationChoices { get; } = Array.AsReadOnly(new[] { 1, 3, MaximumRecordingMinutes });
    public IReadOnlyList<int> RecordingIntervalChoices { get; } = Array.AsReadOnly(new[] { 0, 2, 5 });
    public IReadOnlyList<int> RecordingRamQuotaChoices { get; } = Array.AsReadOnly(new[] { 2, 4, InMemoryHistoryBuffer.MaximumPayloadBytes / BytesPerMiB });

    public bool CanChangeRecordingSettings => !_recording && !_fileStarting && !_fileBusy && !_fileFinalizing && !_shutdown;
    public bool CanChangeRecordingRamQuota => CanChangeRecordingSettings && !_saveFile;
    public bool HasApprovedRecordingStorage => _fileStore is not null;
    public bool HasRecordingMetrics => _recordingMetrics != 0;
    public string RecordingSaveLabel => _saveFile ? "Lưu: Đĩa + RAM" : "Lưu: RAM";
    public string RecordingQuotaLabel => _saveFile ? "8 MiB/tệp · 500 MiB/thư mục" : "RAM chung: 8 MiB · tối đa 300 mẫu";
    public string RecordingCardStatus => _fileStarting ? "Đang chuẩn bị ghi đĩa" :
        _fileFinalizing ? "Đang xác minh tệp ghi" :
        _recording ? $"{(_saveFile && !_fileCapturing ? "Đang ghi RAM" : "Đang ghi")} · {RecordedFrameCount} mẫu" :
        _recordingOutcome is "Five-minute limit reached" or "Selected recording duration reached" ? "Đã đạt thời lượng tối đa" :
        _recordingOutcome is "Memory budget reached" or "300-frame limit reached across RAM library" ? "Đã đạt giới hạn ghi" :
        RecordedFrameCount > 0 ? $"Đã dừng · {RecordedFrameCount} mẫu" : "Chưa ghi lại";

    public int RecordingDurationMinutes
    {
        get => _recordingDurationMinutes;
        set => SetRecordingOption(ref _recordingDurationMinutes, value, RecordingDurationChoices, nameof(RecordingDurationMinutes));
    }

    public int RecordingIntervalSeconds
    {
        get => _recordingIntervalSeconds;
        set => SetRecordingOption(ref _recordingIntervalSeconds, value, RecordingIntervalChoices, nameof(RecordingIntervalSeconds));
    }

    public int RecordingRamQuotaMiB
    {
        get => _recordingRamQuotaMiB;
        set => SetRecordingOption(ref _recordingRamQuotaMiB, value, RecordingRamQuotaChoices, nameof(RecordingRamQuotaMiB));
    }

    public bool RecordCpu { get => _recordingMetrics.HasFlag(RecordingMetrics.Cpu); set => SetRecordingMetric(RecordingMetrics.Cpu, value, nameof(RecordCpu)); }
    public bool RecordRam { get => _recordingMetrics.HasFlag(RecordingMetrics.Ram); set => SetRecordingMetric(RecordingMetrics.Ram, value, nameof(RecordRam)); }
    public bool RecordGpu { get => _recordingMetrics.HasFlag(RecordingMetrics.Gpu); set => SetRecordingMetric(RecordingMetrics.Gpu, value, nameof(RecordGpu)); }
    public bool RecordDisk { get => _recordingMetrics.HasFlag(RecordingMetrics.Disk); set => SetRecordingMetric(RecordingMetrics.Disk, value, nameof(RecordDisk)); }
    public bool RecordPower { get => _recordingMetrics.HasFlag(RecordingMetrics.Power); set => SetRecordingMetric(RecordingMetrics.Power, value, nameof(RecordPower)); }

    private void SetRecordingOption(ref int current, int value, IReadOnlyList<int> choices, string property)
    {
        if (!CanChangeRecordingSettings || value == current || !choices.Contains(value)) { return; }
        current = value;
        PropertyChanged?.Invoke(this, new(property));
    }

    private void SetRecordingMetric(RecordingMetrics flag, bool enabled, string property)
    {
        if (!CanChangeRecordingSettings) { return; }
        var next = enabled ? _recordingMetrics | flag : _recordingMetrics & ~flag;
        if (_recordingMetrics == next) { return; }
        _recordingMetrics = next;
        PropertyChanged?.Invoke(this, new(property));
        PropertyChanged?.Invoke(this, new(nameof(CanStartRecording)));
        PropertyChanged?.Invoke(this, new(nameof(HasRecordingMetrics)));
    }

    internal void UpdateRecordingClock()
    {
        if (!_recording) { return; }
        if (_time.GetElapsedTime(_recordingStartedAt).TotalMinutes >= _recordingDurationMinutes)
        {
            FinishRamRecording(RecordingDurationOutcome);
            NotifyRecording();
        }
        else { PropertyChanged?.Invoke(this, new(nameof(RecordingElapsed))); }
    }

    private string RecordingDurationOutcome => _recordingDurationMinutes == MaximumRecordingMinutes
        ? "Five-minute limit reached" : "Selected recording duration reached";

    private static double RecordingSecondsSince(long tick, HistoryFrame frame) =>
        (frame.CaptureCompleted - tick) / (double)frame.Observations[0].TimestampFrequency;

    private static bool IncludesRecordingMetric(RecordingMetrics selected, string id)
    {
        var group = id.StartsWith("cpu.", StringComparison.Ordinal) ? RecordingMetrics.Cpu :
            id.StartsWith("memory.", StringComparison.Ordinal) ? RecordingMetrics.Ram :
            id.StartsWith("gpu.", StringComparison.Ordinal) ? RecordingMetrics.Gpu :
            id.StartsWith("storage.", StringComparison.Ordinal) ? RecordingMetrics.Disk :
            id.StartsWith("power.", StringComparison.Ordinal) || id.StartsWith("battery.", StringComparison.Ordinal)
                ? RecordingMetrics.Power : RecordingMetrics.All;
        return (selected & group) == group;
    }

    internal static HistoryFrame? ProjectRecordingFrame(HistoryFrame frame, RecordingMetrics selected, IReadOnlyList<MetricCapability> catalog)
    {
        // Keep schema/catalog and timing intact. Omitted measurements retain only their N/A envelope.
        if (selected == RecordingMetrics.All) { return frame; }
        var observations = frame.Observations.Select(item =>
            IncludesRecordingMetric(selected, item.Capability.MetricId) ? item :
            new MetricObservation(item.SessionId, item.DeviceAlias, item.ProviderVersion, item.Capability,
                item.Sequence, item.CaptureStarted, item.CaptureCompleted, item.TimestampFrequency,
                item.IntervalTicks, item.DiscardedReadCount, new(item.Measurement.MetricId, null, item.Measurement.Unit,
                    item.Measurement.TimestampUtc, item.Measurement.Source, MeasurementQuality.Unavailable, "RecordingMetricExcluded")))
            .ToArray();
        if (HistoryFrame.TryCreate(observations, catalog, out var projected) != HistoryResult.Accepted) { return null; }
        if (frame.Sources is not { } sources) { return projected; }
        var gpu = selected.HasFlag(RecordingMetrics.Gpu);
        var disk = selected.HasFlag(RecordingMetrics.Disk);
        var cpu = selected.HasFlag(RecordingMetrics.Cpu);
        var ram = selected.HasFlag(RecordingMetrics.Ram);
        var counters = gpu || disk || cpu || ram ? sources.Counters : null;
        if (counters is not null)
        {
            var readings = counters.Readings.Where(reading => reading.Kind switch
            {
                PerformanceCounterKind.DiskReadBytesPerSecond or PerformanceCounterKind.DiskWriteBytesPerSecond or
                    PerformanceCounterKind.OverviewDiskRead or PerformanceCounterKind.OverviewDiskWrite => disk,
                PerformanceCounterKind.WindowsPdhReportedFrequency or PerformanceCounterKind.WindowsPdhProcessorPerformance or
                    PerformanceCounterKind.LogicalProcessorUtilization or PerformanceCounterKind.WindowsCpuReportedClock or
                    PerformanceCounterKind.ExternalCpuPackageTemperature or PerformanceCounterKind.ExternalCpuPackagePower => cpu,
                PerformanceCounterKind.ExternalDimmTemperature => ram,
                // These device-level readings have no corresponding recording selection.
                PerformanceCounterKind.PhysicalDiskRead or PerformanceCounterKind.PhysicalDiskWrite or
                    PerformanceCounterKind.AcpiThermalZoneTemperature or PerformanceCounterKind.BatteryVoltage or
                    PerformanceCounterKind.BatteryDesignCapacity or PerformanceCounterKind.BatteryFullCapacity or
                    PerformanceCounterKind.BatteryWear => false,
                _ => gpu,
            }).ToArray();
            counters = readings.Length == 0 ? null : new PerformanceCounterSnapshot(counters.SessionId, counters.ProviderId,
                counters.Sequence, counters.CaptureStarted, counters.CaptureCompleted, counters.TimestampFrequency,
                counters.TimestampUtc, counters.SourceQuality, readings, counters.Reason);
        }

        return projected!.TryAttachSources(gpu ? sources.Inventory : null, counters, disk ? sources.Storage : null,
            gpu || disk || cpu || ram ? sources.CounterState : null, out var result) == HistoryResult.Accepted ? result : null;
    }

    private readonly IRecordingSessionStore? _fileStore;
    private readonly ObservableCollection<RecordingFileSelection> _savedFiles = [];
    private readonly ReadOnlyObservableCollection<RecordingFileSelection> _fileView;
    private readonly CancellationTokenSource _fileLifetime = new();
    private RecordingFileSelection? _selectedFile;
    private RecordingPlayback? _filePlayback;
    private Task _fileDrain = Task.CompletedTask;
    private Task? _fileShutdown;
    private bool _fileStoreClosed;
    private readonly DateTimeOffset _retentionUtc;
    private readonly long _retentionTicks, _retentionFrequency;
    private bool _fileCapturing, _fileStarting, _fileBusy, _fileFinalizing, _saveFile;
    private string _fileMessage = "No disk recording has been requested.";
    internal (TimeSpan CpuTime, long WorkingSetBytes, long PrivateBytes, int Handles)? RecordingWorkerResources => (_fileStore as RecordingStore)?.Resources;
    public ReadOnlyObservableCollection<RecordingFileSelection> SavedFiles => _fileView;
    public bool CanChooseFileRecording => _fileStore is not null && !_recording && !_fileStarting && !_fileBusy && !_fileFinalizing && !_shutdown;
    public bool SaveRecordingToDisk
    {
        get => _saveFile;
        set { if (!CanChooseFileRecording || value == _saveFile) { return; } _saveFile = value; NotifyFileUi(); }
    }
    public bool CanUseFileLibrary => _fileStore is not null && !_recording && !_fileStarting && !_fileBusy && !_fileFinalizing && !_shutdown;
    public bool CanOpenFile => CanUseFileLibrary && _selectedFile is not null;
    public bool CanDeleteFile => CanOpenFile;
    public RecordingFileSelection? SelectedFile
    {
        get => _selectedFile;
        set { if (_fileBusy || value is not null && !_savedFiles.Contains(value)) { return; } _selectedFile = value; NotifyFileUi(); }
    }
    public string FileRecordingSummary => _fileStore is null ? "Disk recording is unavailable: no approved storage root." :
        _fileStarting ? "Starting file recording;Live continues." : _fileCapturing ? "Disk recording active;the file is complete only after successful Stop." :
        _fileFinalizing ? "Finishing and verifying the file;Live continues." : _fileMessage;
    private string RecordingAvailabilityNotice => _fileStore is null
        ? "File recording is unavailable without an approved storage root. RAM recording is separate from Live."
        : "File recording is optional and starts only when selected explicitly. See Session files for save status.";
    public string FileRecordingDetails => _fileStore is null ? "No approved storage worker;no file operations are enabled." : FileStatusText(_fileStore.Status);
    private static string FileStatusText(RecordingFileStatus status) =>
        $"Last capture: {status.State}; {status.CommittedFrames}/{status.AcceptedFrames} samples acknowledged after flush, {status.QueueLost} rejected by full queue, {status.UnacknowledgedFrames} unacknowledged (write outcome may be unknown). " +
        (status.BoundaryCode is null ? "" : $"Boundary={status.BoundaryCode}/{status.BoundaryStage}; native status={status.NativeStatus?.ToString("X8", CultureInfo.InvariantCulture) ?? "N/A"}. ") +
        (status.CleanupPending ? "Worker/streams still owned; cleanup is not confirmed. " : "") +
        (status.Error == RecordingStoreError.None ? "Publication is required before saved-session success; flush is not power-loss proof." : $"Stopped: {status.Error}. Incomplete data is preserved when possible; no automatic retry or cleanup.");
    private IReadOnlyList<HistoryFrame> ReviewFrames => _filePlayback?.Frames ?? _recordedFrames;
    private IEnumerable<MetricCapability> ReviewCapabilities => _filePlayback is { Frames.Count: > 0 } playback
        ? playback.Frames[0].Observations.Select(item => item.Capability) : _capabilities;
    private void UpdateReviewCatalog(IEnumerable<MetricCapability> capabilities)
    {
        _historySourceView = null;
        var caps = capabilities.ToArray();
        HistoryMetrics = Array.AsReadOnly(caps.Select(item => item.MetricId).ToArray());
        HistoryMetricChoices = Array.AsReadOnly(caps.Select(cap => new KeyValuePair<string, string>(cap.MetricId, MetricCard.Missing(cap, _providerId, "Historical").Title)).ToArray());
        if (_selectedHistoryMetric is null || !HistoryMetrics.Contains(_selectedHistoryMetric)) { _selectedHistoryMetric = HistoryMetrics.Count > 0 ? HistoryMetrics[0] : null; }
        foreach (var name in new[] { nameof(HistoryMetrics), nameof(HistoryMetricChoices), nameof(SelectedHistoryMetric), nameof(HistoryMetricLabel), nameof(HistoryMetricUnit) })
        { PropertyChanged?.Invoke(this, new(name)); }
    }
    public async Task StartRecordingAsync()
    {
        if (!_saveFile) { StartRecording(); return; }
        if (!CanStartRecording || _fileStore is null || _lastAccepted is null) { throw new InvalidOperationException("FileRecordingUnavailable"); }
        if (HistoryFrame.TryCreate(_lastAccepted, _capabilities, out var source) != HistoryResult.Accepted) { throw new InvalidOperationException("FileRecordingSourceInvalid"); }
        var current = _historySnapshot is { Frames.Count: > 0 } history ? history.Frames[^1] : null;
        if (current is not null && current.Sequence == source!.Sequence &&
            current.Observations[0].SessionId == source.Observations[0].SessionId) { source = current; }
        _fileStarting = true; NotifyFileUi();
        var generation = _recordingGeneration;
        try
        {
            var metrics = _recordingMetrics;
            if (metrics != RecordingMetrics.All)
            {
                var initializationFrame = source!;
                source = await Task.Run(() => ProjectRecordingFrame(initializationFrame, metrics, _capabilities), _fileLifetime.Token);
                if (source is null || _shutdown || _stopping || generation != _recordingGeneration ||
                    Volatile.Read(ref _powerTransition) != 0 || State != DashboardState.Ready)
                {
                    throw new InvalidOperationException("FileRecordingSourceInvalid");
                }
            }
            await _fileStore.BeginAsync(source!, PreviewProfile.IsCombined ? CollectorProfile.CombinedName : CollectorProfile.CpuRamName, Guid.NewGuid(), _fileLifetime.Token);
            if (_shutdown || _stopping || Volatile.Read(ref _powerTransition) != 0 || generation != _recordingGeneration || State != DashboardState.Ready)
            { _fileMessage = "File recording canceled before capture;no complete session is claimed."; _fileStore.Retire(); await _fileStore.DisposeAsync(); return; }
            _fileStarting = false; _fileCapturing = true;
            _fileMessage = "File recording active;Live and RAM capture are independent.";
            StartRecording();
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or OperationCanceledException or ArgumentException)
        { _fileMessage = "File recording could not start safely. No complete file is claimed;existing data is preserved. See Advanced Details."; }
        finally { _fileStarting = false; NotifyFileUi(); }
    }
    public async Task StopRecordingAsync()
    { if (CanStopRecording) { StopRecording(); } await DrainFileCaptureAsync(); }
    private void BeginFinishFileCapture()
    {
        if (!_fileCapturing || _fileStore is null) { return; }
        _fileCapturing = false; _fileFinalizing = true; _fileDrain = FinishFileCaptureAsync();
    }
    private async Task FinishFileCaptureAsync()
    {
        try
        {
            await _fileStore!.FinishAsync();
            _fileMessage = _fileStore.Status.State == RecordingFileState.SavedVerified && !_fileStore.Status.CleanupPending
                ? $"Saved and verified file recording: {_fileStore.Status.CommittedFrames} samples. RAM copies remain volatile. Power-loss durability is not certified."
                : "File recording did not complete. RAM capture is separate;review Advanced Details before another explicit attempt.";
        }
        catch (IOException) { _fileMessage = "File finalization/worker cleanup is unconfirmed. Keep the application open for ownership review; no saved success is claimed."; }
        finally { _fileFinalizing = false; NotifyFileUi(); }
    }
    private Task CloseFileStoreAsync()
    {
        if (_fileStoreClosed) { return Task.CompletedTask; }
        if (_fileShutdown is { IsCompleted: false }) { return _fileShutdown; }
        return _fileShutdown = CloseFileStoreCoreAsync();
    }
    private async Task CloseFileStoreCoreAsync()
    {
        await _fileLifetime.CancelAsync();
        if (_fileStore is not null)
        {
            try { await _fileStore.DisposeAsync(); }
            catch (IOException) when (!_fileStore.Status.CleanupPending) { }
            if (_fileStore.Status.CleanupPending) { throw new IOException("StorageCleanupUnconfirmed"); }
        }
        _fileLifetime.Dispose(); _fileStoreClosed = true;
    }
    private async Task DrainFileCaptureAsync()
    {
        await _fileDrain;
        if (_fileStore?.Status.CleanupPending == true) { throw new IOException("StorageCleanupUnconfirmed"); }
    }
    public async Task RefreshSavedFilesAsync()
    {
        if (!CanUseFileLibrary) { throw new InvalidOperationException("FileLibraryUnavailable"); }
        _fileBusy = true; NotifyFileUi();
        try
        {
            var files = await _fileStore!.ListAsync(_fileLifetime.Token);
            _savedFiles.Clear(); foreach (var file in files) { _savedFiles.Add(file); }
            _selectedFile = null;
            var bytes = files.Sum(item => item.Bytes);
            _fileMessage = string.Create(CultureInfo.InvariantCulture, $"{files.Count} files; {bytes / 1048576d:0.##}/500 MiB logical quota, including incomplete/corrupt files. Nothing is automatically deleted. Select a file to validate and review.");
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or OperationCanceledException)
        { _fileMessage = "File inventory failed safety verification. No repair,purge or automatic retry was performed."; }
        finally { _fileBusy = false; NotifyFileUi(); }
    }
    public async Task OpenSelectedFileAsync()
    {
        if (!CanOpenFile) { throw new InvalidOperationException("FileSelectionUnavailable"); }
        var selected = _selectedFile!; _fileBusy = true; NotifyFileUi();
        try
        {
            var playback = await _fileStore!.OpenAsync(selected, _fileLifetime.Token);
            _filePlayback = playback; _selectedRecordedSession = null; _showRecordedSession = true;
            _followLatestHistory = true; _historySelectionSequence = null;
            UpdateReviewCatalog(ReviewCapabilities); UpdateHistoryReadings(); NotifyHistory();
            _fileMessage = playback.State == RecordingReadState.VerifiedInMemory && !playback.SealedUnpublished ? "Recording opened for historical review." : "Incomplete/corrupt/unpublished data opened as a validated prefix only. See details;no complete session is claimed.";
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or OperationCanceledException)
        { _fileMessage = "Selected file could not be validated. No content was repaired,overwritten or deleted;refresh the inventory before trying another selection."; }
        finally { _fileBusy = false; NotifyFileUi(); }
    }
    // UI supplies a fresh consent only AFTER showing the exact selected row and irreversible-delete warning.
    public async Task DeleteSelectedFileAsync(RecordingFileSelection selected, Guid consent)
    {
        if (!CanDeleteFile || !ReferenceEquals(selected, _selectedFile) || consent == Guid.Empty) { throw new InvalidOperationException("FileDeleteConsentUnavailable"); }
        _fileBusy = true; NotifyFileUi();
        try
        {
            var result = await _fileStore!.DeleteAsync(selected, consent, _fileLifetime.Token);
            if (result.State == RecordingDeleteState.Deleted)
            {
                _savedFiles.Remove(selected); _selectedFile = null;
                if (_filePlayback?.RecordingId == selected.RecordingId) { _filePlayback = null; _showRecordedSession = false; UpdateReviewCatalog(_capabilities); UpdateHistoryReadings(); NotifyHistory(); }
                _fileMessage = "Selected file deletion confirmed. Other recordings were not selected;no secure-erasure guarantee.";
            }
            else { _fileMessage = $"Delete result: {result.State}. No automatic retry. Refresh/review before another explicit action."; }
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or OperationCanceledException)
        { _fileMessage = "Deletion outcome may be uncertain. No retry or other file cleanup was attempted."; }
        finally { _fileBusy = false; NotifyFileUi(); }
    }
    private string FilePlaybackDetails(RecordingPlayback playback)
    {
        var warning = playback.State == RecordingReadState.VerifiedInMemory && !playback.SealedUnpublished ? "Validated complete format;not a power-loss certificate." : "INCOMPLETE/CORRUPT/UNPUBLISHED: only validated prefix frames may be shown;tail completeness is unknown.";
        var retention = "Retention eligibility unknown;no automatic deletion.";
        if (playback.State == RecordingReadState.VerifiedInMemory && playback.Frames.Count > 0)
        {
            var last = playback.Frames[^1].Observations.Max(item => item.Measurement.TimestampUtc); var now = _time.GetUtcNow();
            var clockTrusted = _time.TimestampFrequency == _retentionFrequency && _time.GetTimestamp() >= _retentionTicks;
            if (clockTrusted)
            {
                var expected = _retentionUtc + _time.GetElapsedTime(_retentionTicks, _time.GetTimestamp());
                clockTrusted = Math.Abs((now - expected).TotalSeconds) <= 5;
            }
            if (clockTrusted && now >= last)
            { retention = now - last >= TimeSpan.FromDays(7) ? "7-day raw retention target reached;review before an explicit selected-file deletion." : "Within the 7-day raw retention target. No automatic deletion."; }
            else { retention = "RetentionClockUncertain;expiry cannot authorize deletion. Quota remains enforced."; }
        }
        return $"File review: {playback.State}, {playback.Frames.Count} validated frames. {warning} " +
            (playback.Losses is { } loss ? $"Recorded losses: validation={loss.ValidationRejected},queue={loss.QueueLost},uncommitted={loss.Uncommitted}. " : "Crash-tail loss counts unknown. ") + retention;
    }
    private void NotifyFileUi()
    {
        NotifyRecording();
        foreach (var name in new[] { nameof(SavedFiles), nameof(SelectedFile), nameof(SaveRecordingToDisk), nameof(CanChooseFileRecording), nameof(CanUseFileLibrary), nameof(CanOpenFile), nameof(CanDeleteFile), nameof(FileRecordingSummary), nameof(FileRecordingDetails) })
        { PropertyChanged?.Invoke(this, new(name)); }
    }
}
