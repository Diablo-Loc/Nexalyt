using Nexalyt.Contracts;
using Nexalyt.Domain;

namespace Nexalyt.Modules.Telemetry;

// Concrete owned-worker composition only; constructors/getters never perform native work.
internal sealed class PdhObservationProvider : IObservationProvider, IGpuInventoryProvider, IPerformanceCounterSnapshotProvider, IStorageHealthSnapshotProvider, IDisposable
{
    private readonly WindowsObservationProvider _source;
    private readonly PdhReader? _counters;
    private readonly NativeGpuReader? _gpu;
    private readonly OverviewPdhReader? _overview;
    private PerformanceCounterSnapshot? _snapshot;
    private int _busy;
    private bool _disposed;

    internal PdhObservationProvider(WindowsObservationProvider source, PdhReader? counters, NativeGpuReader? gpu = null, OverviewPdhReader? overview = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (counters is null && gpu is null && overview is null || counters is not null && overview is not null) { throw new ArgumentException("A supplementary source is required."); }
        _source = source; _counters = counters; _gpu = gpu; _overview = overview;
        _source.DeferInitialStorageHealth = gpu is not null;
    }
    public string Id => _source.Id;
    public IReadOnlyList<MetricCapability> Capabilities => _source.Capabilities;
    public GpuInventorySnapshot? GpuInventory => _source.GpuInventory;
    public StorageHealthSnapshot? StorageHealth => _disposed ? null : _source.StorageHealth;
    public PerformanceCounterSnapshot? PerformanceCounters => Volatile.Read(ref _snapshot);

    public async ValueTask<IReadOnlyList<MetricObservation>> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Enter();
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            Volatile.Write(ref _snapshot, null);
            var observations = await _source.ReadAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            var first = observations[0]; // Sealed Windows source supplies its fixed,nonempty bounded catalog.
            _source.ReadStage?.Invoke(WorkerReadStage.PerformanceCounters);
            var snapshot = _overview?.Capture(first.SessionId, Id, first.Sequence, _gpu?.OverviewAdapterAliases, cancellationToken)
                ?? _counters?.Capture(first.SessionId, Id, first.Sequence, cancellationToken);
            if (_gpu is not null)
            {
                _source.ReadStage?.Invoke(WorkerReadStage.GpuSensors);
                var gpu = _gpu.Capture(first.SessionId, Id, first.Sequence, cancellationToken);
                snapshot = snapshot is null ? gpu : Combine(snapshot, gpu);
            }
            cancellationToken.ThrowIfCancellationRequested();
            Volatile.Write(ref _snapshot, snapshot);
            return observations;
        }
        finally { Volatile.Write(ref _busy, 0); }
    }

    internal static PerformanceCounterSnapshot Combine(PerformanceCounterSnapshot first, PerformanceCounterSnapshot next)
    {
        if (first.SessionId != next.SessionId || first.ProviderId != next.ProviderId || first.Sequence != next.Sequence ||
            first.TimestampFrequency != next.TimestampFrequency || next.CaptureStarted < first.CaptureCompleted)
        {
            throw new InvalidDataException("CounterSourceMergeRejected");
        }

        var firstAvailable = first.SourceQuality != MeasurementQuality.Unavailable;
        var nextAvailable = next.SourceQuality != MeasurementQuality.Unavailable;
        if (firstAvailable && nextAvailable && first.SourceQuality != next.SourceQuality)
        {
            throw new InvalidDataException("CounterSourceMergeRejected");
        }

        // An unavailable warmup channel cannot downgrade valid values from another source.
        var quality = firstAvailable ? first.SourceQuality : next.SourceQuality;
        var timestamp = first.TimestampUtc > next.TimestampUtc ? first.TimestampUtc : next.TimestampUtc;
        // Remove entire optional channels. Never claim complete per-CPU coverage from a prefix.
        var excess = first.Readings.Count + next.Readings.Count - PerformanceCounterSnapshot.MaximumReadings;
        var logicalOverflow = false;
        var processOverflow = false;
        IEnumerable<PerformanceCounterReading> readings = first.Readings;
        if (excess > 0)
        {
            var processes = first.Readings.Count(r => r.Kind == PerformanceCounterKind.OverviewProcessGpu);
            var logical = first.Readings.Count(r => r.Kind == PerformanceCounterKind.LogicalProcessorUtilization);
            // Keep all CPU groups when dropping only process detail fits. Otherwise preserve
            // the process channel if removing CPU detail alone is enough.
            logicalOverflow = processes < excess && logical > 0;
            processOverflow = !logicalOverflow || logical < excess;
            if (logicalOverflow) { readings = readings.Where(r => r.Kind != PerformanceCounterKind.LogicalProcessorUtilization); }
            if (processOverflow) { readings = readings.Where(r => r.Kind != PerformanceCounterKind.OverviewProcessGpu); }
        }
        return new(first.SessionId, first.ProviderId, first.Sequence, first.CaptureStarted, next.CaptureCompleted,
            first.TimestampFrequency, timestamp, quality, readings.Concat(next.Readings).ToArray(),
            processOverflow ? "PdhCounterLimit" : logicalOverflow ? "PdhLogicalCpuLimit" : first.Reason ?? next.Reason);
    }

    public void Dispose()
    {
        Enter();
        try
        {
            _disposed = true;
            Volatile.Write(ref _snapshot, null);
            // Reader is idempotent after success;failed close remains explicit without another native close attempt.
            try { _counters?.Dispose(); }
            finally
            {
                try { _overview?.Dispose(); }
                finally { _gpu?.Dispose(); }
            }
        }
        finally { Volatile.Write(ref _busy, 0); }
    }
    private void Enter()
    {
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) { throw new InvalidOperationException("PdhOperationInProgress"); }
    }
}
