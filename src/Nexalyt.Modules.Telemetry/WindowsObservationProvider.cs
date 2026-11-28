using System.Collections.ObjectModel;
using Nexalyt.Contracts;
using Nexalyt.Domain;

namespace Nexalyt.Modules.Telemetry;

// Not registered by Desktop. Call only from a reviewed non-UI worker after activation gates.
// At most four sequential source reads, no queue/retry/background task. Cancellation cannot interrupt OS calls.
public sealed class WindowsObservationProvider : IObservationProvider, IGpuInventoryProvider, IStorageHealthSnapshotProvider
{
    public const string ProviderId = "windows-system/v1";
    private static readonly ReadOnlyCollection<MetricCapability> SupportedMetrics = Array.AsReadOnly<MetricCapability>(
    [
        new("cpu.utilization", "%", "GetSystemTimes", "system-single-processor-group"),
        new("memory.physical.used.percent", "%", "GlobalMemoryStatusEx", "system-physical-memory"),
        new("battery.remaining", "%", "GetSystemPowerStatus", "system-battery"),
    ]);

    private readonly IWindowsSystemReader _reader;
    private readonly bool _includeBattery;
    private readonly bool _includePower;
    private readonly bool _includeMemoryDetails;
    private readonly IVolumeSpaceReader? _volumeReader;
    private readonly IDisplayAdapterReader? _gpuReader;
    private readonly IReadOnlyList<MetricCapability> _capabilities;
    private static readonly ReadOnlyCollection<MetricCapability> VolumeMetrics = Array.AsReadOnly<MetricCapability>(
    [
        new("storage.volume.capacity", "GiB", "DriveInfo.TotalSize/AvailableFreeSpace", "selected-logical-drive-reported-space"),
        new("storage.volume.available", "GiB", "DriveInfo.TotalSize/AvailableFreeSpace", "selected-logical-drive-caller-available-space"),
    ]);
    private static readonly ReadOnlyCollection<MetricCapability> MemoryDetails = Array.AsReadOnly<MetricCapability>(
    [
        new("memory.physical.total", "GiB", "GlobalMemoryStatusEx", "system-physical-memory"),
        new("memory.physical.available", "GiB", "GlobalMemoryStatusEx", "system-physical-memory"),
        new("memory.physical.used", "GiB", "GlobalMemoryStatusEx", "system-physical-memory"),
    ]);
    private static readonly ReadOnlyCollection<MetricCapability> CpuMemoryPowerMetrics = Array.AsReadOnly<MetricCapability>(
    [
        .. SupportedMetrics,
        new("power.ac", "bool", "GetSystemPowerStatus", "system-ac-connection"),
        new("battery.charging", "bool", "GetSystemPowerStatus", "system-battery"),
    ]);
    private static readonly ReadOnlyCollection<MetricCapability> CpuMemoryMetrics = Array.AsReadOnly(
        SupportedMetrics.Take(2).ToArray());
    private readonly TimeProvider _time;
    private readonly Guid _sessionId;
    private readonly TimeSpan _maximumCpuInterval;
    private readonly long _timestampFrequency;
    private CpuCounters? _previousCpu;
    private long _previousCpuTimestamp;
    private DateTimeOffset _previousCpuUtc;
    private long _sequence;
    private long _discardedReadCount;
    private int _reading;

    public WindowsObservationProvider(
        IWindowsSystemReader reader, TimeProvider timeProvider, Guid sessionId, TimeSpan maximumCpuInterval,
        bool includeBattery = true, bool includePower = false, IVolumeSpaceReader? volumeReader = null, IDisplayAdapterReader? gpuReader = null,
        bool includeMemoryDetails = false)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(timeProvider);
        if (sessionId == Guid.Empty)
        {
            throw new ArgumentException("Use a new session for start/resume/device changes.", nameof(sessionId));
        }

        if (maximumCpuInterval <= TimeSpan.Zero || maximumCpuInterval > TimeSpan.FromMinutes(1))
        {
            throw new ArgumentOutOfRangeException(nameof(maximumCpuInterval));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(timeProvider.TimestampFrequency);
        _reader = reader;
        if (includePower && !includeBattery) { throw new ArgumentException("PowerProfileRequiresBatterySnapshot", nameof(includePower)); }
        _includeBattery = includeBattery;
        _includePower = includePower;
        _includeMemoryDetails = includeMemoryDetails;
        _volumeReader = volumeReader;
        _gpuReader = gpuReader;
        var catalog = includePower ? CpuMemoryPowerMetrics : includeBattery ? SupportedMetrics : CpuMemoryMetrics;
        _capabilities = volumeReader is null ? catalog : Array.AsReadOnly<MetricCapability>([.. catalog, .. VolumeMetrics]);
        if (includeMemoryDetails) { _capabilities = Array.AsReadOnly<MetricCapability>([.. _capabilities, .. MemoryDetails]); }
        _time = timeProvider;
        _sessionId = sessionId;
        _maximumCpuInterval = maximumCpuInterval;
        _timestampFrequency = timeProvider.TimestampFrequency;
    }

    internal WindowsNvmeHealthReader? NvmeReader { get; init; }
    internal WindowsVolumeHealthReader? VolumeHealthReader { get; set; }
    public StorageHealthSnapshot? StorageHealth { get; private set; }
    public GpuInventorySnapshot? GpuInventory { get; private set; }
    internal Action<WorkerReadStage>? ReadStage { get; set; }
    // The integrated sensor profile admits its one-time storage snapshot on the second
    // normal sample, after cold GPU/PDH discovery. No extra request, retry or deadline.
    internal bool DeferInitialStorageHealth { get; set; }
    public string Id => ProviderId;
    public static IReadOnlyList<MetricCapability> CpuMemoryCapabilities => CpuMemoryMetrics;
    public static IReadOnlyList<MetricCapability> CpuMemoryPowerCapabilities => CpuMemoryPowerMetrics;
    public static IReadOnlyList<MetricCapability> VolumeSpaceCapabilities => VolumeMetrics;
    public static IReadOnlyList<MetricCapability> PhysicalMemoryDetailsCapabilities => MemoryDetails;
    public IReadOnlyList<MetricCapability> Capabilities => _capabilities;

    public ValueTask<IReadOnlyList<MetricObservation>> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Interlocked.CompareExchange(ref _reading, 1, 0) != 0)
        {
            throw new InvalidOperationException("ObservationReadAlreadyInProgress");
        }

        try
        {
            if (_time.TimestampFrequency != _timestampFrequency)
            {
                throw new InvalidOperationException("MonotonicFrequencyChanged");
            }

            var sequence = checked(_sequence++);
            ReadStage?.Invoke(WorkerReadStage.DisplayInventory);
            var inventory = GpuInventory ?? (_gpuReader is null ? null : GpuInventoryCapture.Read(_gpuReader, _time, _sessionId, Id, cancellationToken));
            ReadStage?.Invoke(WorkerReadStage.SystemMetrics);
            var cpu = Capture(SupportedMetrics[0], _reader.ReadCpu, CalculateCpu, sequence, cancellationToken, out _);
            var memory = Capture(SupportedMetrics[1], _reader.ReadPhysicalMemory,
                (snapshot, _, _) => (SystemMetricCalculations.PhysicalMemoryUsedPercent(
                    snapshot.TotalBytes, snapshot.AvailableBytes), null), sequence, cancellationToken, out var physicalMemory);
            MetricObservation[] values;
            if (_includeBattery)
            {
                var battery = Capture(SupportedMetrics[2], _reader.ReadBattery,
                    (snapshot, _, _) => (SystemMetricCalculations.BatteryRemainingPercent(
                        snapshot.Flags, snapshot.RemainingPercent), null), sequence, cancellationToken, out var power);
                values = _includePower
                    ? [cpu, memory, battery,
                        Project(battery, power, CpuMemoryPowerMetrics[3], snapshot => SystemMetricCalculations.AcConnected(snapshot.AcLineStatus)),
                        Project(battery, power, CpuMemoryPowerMetrics[4], snapshot => SystemMetricCalculations.BatteryCharging(snapshot.Flags))]
                    : [cpu, memory, battery];
            }
            else { values = [cpu, memory]; }
            if (_volumeReader is not null)
            {
                var capacity = Capture(VolumeMetrics[0], _volumeReader.Read,
                    (snapshot, _, _) => (SystemMetricCalculations.LogicalVolumeGiB(snapshot.ReportedTotalBytes,
                        snapshot.AvailableToCallerBytes), null), sequence, cancellationToken, out var volume);
                var available = Project(capacity, volume, VolumeMetrics[1], snapshot => SystemMetricCalculations.LogicalVolumeGiB(
                    snapshot.ReportedTotalBytes, snapshot.AvailableToCallerBytes, availableSpace: true));
                values = [.. values, capacity, available];
            }
            if (_includeMemoryDetails)
            {
                (MetricCalculation Total, MetricCalculation Available, MetricCalculation Used) amounts;
                if (physicalMemory.Value is { } snapshot)
                { amounts = SystemMetricCalculations.PhysicalMemoryGiB(snapshot.TotalBytes, snapshot.AvailableBytes); }
                else
                {
                    var missing = MetricCalculation.Unavailable(physicalMemory.Reason!);
                    amounts = (missing, missing, missing);
                }
                values = [.. values,
                    Project(memory, MemoryDetails[0], amounts.Total),
                    Project(memory, MemoryDetails[1], amounts.Available),
                    Project(memory, MemoryDetails[2], amounts.Used)];
            }
            var health = StorageHealth;
            if (health is null && (!DeferInitialStorageHealth || sequence > 0) && NvmeReader is { } reader)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var started = _time.GetTimestamp();
                uint? diskNumber = null;
                WindowsPhysicalDiskDetails? disk = null;
                IReadOnlyList<WindowsDiskStatus>? disks = null;
                if (reader.MapsWindowsVolume && VolumeHealthReader is { } mappedVolume)
                {
                    ReadStage?.Invoke(WorkerReadStage.StorageMapping);
                    disk = mappedVolume.Read(cancellationToken, out diskNumber, out disks, includeDiskList: reader.SourceQuality == MeasurementQuality.Measured).Disk;
                }
                ReadStage?.Invoke(WorkerReadStage.StorageSmart);
                var result = reader.ReadOnce(cancellationToken, diskNumber, disk);
                if (reader.MapsWindowsVolume && disks is not null)
                {
                    var inventoryDisks = disks.ToArray();
                    for (var index = 0; index < inventoryDisks.Length; index++)
                    {
                        var item = inventoryDisks[index];
                        if (item.Number == diskNumber || item.BusType != 17 || item.Model is null) { continue; }
                        if (_time.GetElapsedTime(started) >= TimeSpan.FromMilliseconds(750)) { break; }
                        var smart = reader.ReadIdentifiedDisk(item, cancellationToken);
                        if (smart.Value is not { } snapshot) { continue; }
                        inventoryDisks[index] = item with
                        {
                            Smart = Array.AsReadOnly(NvmeHealthDecoder.Project(snapshot, _sessionId, reader.Alias, sequence,
                                started, _time.GetTimestamp(), _timestampFrequency, _time.GetUtcNow(), reader.SourceQuality)
                                .Select(sample => sample.Measurement.Value).ToArray())
                        };
                    }
                    disks = inventoryDisks;
                }
                cancellationToken.ThrowIfCancellationRequested();
                var completed = _time.GetTimestamp(); var utc = _time.GetUtcNow();
                if (_time.TimestampFrequency != _timestampFrequency || started < 0 || completed < started)
                { throw new InvalidOperationException("MonotonicClockDiscontinuity"); }
                var projected = result.Value is { } raw
                    ? NvmeHealthDecoder.Project(raw, _sessionId, reader.Alias, sequence, started, completed, _timestampFrequency, utc, reader.SourceQuality)
                    : Array.AsReadOnly(StorageHealthSnapshot.Capabilities.Select(cap => new MetricObservation(_sessionId, reader.Alias,
                        "decoder-v1", cap, sequence, started, completed, _timestampFrequency, null, 0,
                        new(cap.MetricId, null, cap.Unit, utc, NvmeHealthDecoder.ProviderId, MeasurementQuality.Unavailable, result.Reason))).ToArray());
                health = new(_sessionId, Id, sequence, reader.SourceQuality, projected,
                    projected.Any(item => item.Measurement.Value is not null) ? disk : null, disks,
                    diskNumber is <= 999 ? diskNumber : null);
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (health is null && (!DeferInitialStorageHealth || sequence > 0) && VolumeHealthReader is { } volumeHealth)
            {
                var started = _time.GetTimestamp();
                ReadStage?.Invoke(WorkerReadStage.StorageMapping);
                var (state, reason, disk) = volumeHealth.Read(cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                var completed = _time.GetTimestamp();
                var utc = _time.GetUtcNow();
                if (_time.TimestampFrequency != _timestampFrequency || started < 0 || completed < started)
                { throw new InvalidOperationException("MonotonicClockDiscontinuity"); }
                var capability = StorageHealthSnapshot.WindowsDirectDiskCapabilities[0];
                var frame = new MetricObservation(_sessionId, StorageHealthSnapshot.WindowsDirectDiskAlias,
                    StorageHealthSnapshot.WindowsProviderVersion, capability, sequence, started, completed, _timestampFrequency, null, 0,
                    new(capability.MetricId, state, capability.Unit, utc, StorageHealthSnapshot.WindowsProviderId,
                        state.HasValue ? MeasurementQuality.Measured : MeasurementQuality.Unavailable, reason));
                health = new(_sessionId, Id, sequence, MeasurementQuality.Measured, [frame], disk);
            }
            StorageHealth = health;
            GpuInventory = inventory; // Publish only with a complete, uncancelled numeric frame. Once per source session.
            IReadOnlyList<MetricObservation> observations = Array.AsReadOnly(values);
            return ValueTask.FromResult(observations);
        }
        catch
        {
            // A partial/cancelled attempt is discarded as a whole; never bridge its CPU baseline.
            _previousCpu = null;
            _discardedReadCount = checked(_discardedReadCount + 1);
            throw;
        }
        finally
        {
            Volatile.Write(ref _reading, 0);
        }
    }

    private MetricObservation Capture<T>(MetricCapability capability, Func<WindowsReadResult<T>> read,
        Func<T, long, DateTimeOffset, (MetricCalculation Calculation, long? Interval)> calculate,
        long sequence, CancellationToken cancellationToken, out WindowsReadResult<T> result) where T : struct
    {
        cancellationToken.ThrowIfCancellationRequested();
        var started = _time.GetTimestamp();
        try
        {
            result = read();
        }
        catch (DllNotFoundException)
        {
            result = new WindowsReadResult<T>("NativeLibraryUnavailable");
        }
        catch (EntryPointNotFoundException)
        {
            result = new WindowsReadResult<T>("NativeEntryPointUnavailable");
        }
        catch (BadImageFormatException)
        {
            result = new WindowsReadResult<T>("NativeArchitectureMismatch");
        }
        catch (UnauthorizedAccessException)
        {
            result = new WindowsReadResult<T>("AccessDenied");
        }
        catch (System.IO.IOException) when (typeof(T) == typeof(VolumeSpaceSnapshot))
        {
            result = new WindowsReadResult<T>("VolumeReadFailed");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var completed = _time.GetTimestamp();
        var utc = _time.GetUtcNow();
        if (_time.TimestampFrequency != _timestampFrequency)
        {
            throw new InvalidOperationException("MonotonicFrequencyChanged");
        }

        // A broken monotonic clock cannot produce a valid envelope. No clamping/fabrication.
        if (started < 0 || completed < started)
        {
            throw new InvalidOperationException("MonotonicClockDiscontinuity");
        }

        MetricCalculation calculation;
        long? interval = null;
        if (result.Value is { } snapshot)
        {
            (calculation, interval) = calculate(snapshot, completed, utc);
        }
        else
        {
            calculation = MetricCalculation.Unavailable(result.Reason!);
            if (capability.MetricId == "cpu.utilization")
            {
                _previousCpu = null;
            }
        }

        return CreateObservation(capability, calculation, sequence, started, completed, utc, interval);
    }

    private MetricObservation Project<T>(MetricObservation first, WindowsReadResult<T> read,
        MetricCapability capability, Func<T, MetricCalculation> calculate) where T : struct
    {
        var calculation = read.Value is { } snapshot ? calculate(snapshot) : MetricCalculation.Unavailable(read.Reason!);
        return Project(first, capability, calculation);
    }

    private MetricObservation Project(MetricObservation first, MetricCapability capability, MetricCalculation calculation)
    {
        return CreateObservation(capability, calculation, first.Sequence, first.CaptureStarted,
            first.CaptureCompleted, first.Measurement.TimestampUtc, null);
    }

    private MetricObservation CreateObservation(MetricCapability capability, MetricCalculation calculation,
        long sequence, long started, long completed, DateTimeOffset utc, long? interval)
    {
        var quality = calculation.Status switch
        {
            CalculationStatus.Valid => MeasurementQuality.Measured,
            CalculationStatus.Invalid => MeasurementQuality.Invalid,
            _ => MeasurementQuality.Unavailable,
        };
        var measurement = new Measurement(capability.MetricId, calculation.Value, capability.Unit,
            utc, Id, quality, calculation.ReasonCode);
        return new MetricObservation(_sessionId, "local-system", "0.1.0-dev", capability, sequence,
            started, completed, _timestampFrequency, interval, _discardedReadCount, measurement);
    }

    private (MetricCalculation Calculation, long? Interval) CalculateCpu(
        CpuSnapshot snapshot, long timestamp, DateTimeOffset utc)
    {
        long? interval = null;
        string? discontinuity = null;
        if (_previousCpu.HasValue)
        {
            if (timestamp <= _previousCpuTimestamp || utc < _previousCpuUtc)
            {
                discontinuity = "CpuClockDiscontinuity";
            }
            else
            {
                interval = timestamp - _previousCpuTimestamp;
                var elapsedSeconds = (decimal)interval.Value / _timestampFrequency;
                // UTC is correlation metadata, never a rate denominator. A >1s discrepancy
                // with the monotonic clock segments the series; this is a policy tolerance.
                if (Math.Abs((utc - _previousCpuUtc).Ticks / (decimal)TimeSpan.TicksPerSecond - elapsedSeconds) > 1)
                {
                    discontinuity = "CpuClockDiscontinuity";
                }
                else if (elapsedSeconds > _maximumCpuInterval.Ticks / (decimal)TimeSpan.TicksPerSecond)
                {
                    discontinuity = "CpuSamplingGap";
                }
            }
        }

        var calculation = SystemMetricCalculations.CpuUtilization(
            discontinuity is null ? _previousCpu : null, snapshot.Counters, snapshot.ProcessorGroupCount);
        if (discontinuity is not null && calculation.Status != CalculationStatus.Invalid && snapshot.ProcessorGroupCount == 1)
        {
            calculation = MetricCalculation.Unavailable(discontinuity);
        }

        // Do not retain bad counters or ambiguous processor groups as a future baseline.
        _previousCpu = calculation.Status == CalculationStatus.Invalid || snapshot.ProcessorGroupCount != 1
            ? null : snapshot.Counters;
        _previousCpuTimestamp = timestamp;
        _previousCpuUtc = utc;
        return (calculation, calculation.Status == CalculationStatus.Valid ? interval : null);
    }
}
