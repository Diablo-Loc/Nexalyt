using Nexalyt.Contracts;

namespace Nexalyt.Modules.Telemetry;

// Concrete owned-worker composition only; constructors/getters never perform native work.
internal sealed class PdhObservationProvider : IObservationProvider, IGpuInventoryProvider, IPerformanceCounterSnapshotProvider, IStorageHealthSnapshotProvider, IDisposable
{
    private readonly WindowsObservationProvider _source;
    private readonly PdhReader _counters;
    private PerformanceCounterSnapshot? _snapshot;
    private int _busy;
    private bool _disposed;

    internal PdhObservationProvider(WindowsObservationProvider source, PdhReader counters)
    {
        ArgumentNullException.ThrowIfNull(source); ArgumentNullException.ThrowIfNull(counters);
        _source = source; _counters = counters;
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
            var snapshot = _counters.Capture(first.SessionId, Id, first.Sequence, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            Volatile.Write(ref _snapshot, snapshot);
            return observations;
        }
        finally { Volatile.Write(ref _busy, 0); }
    }

    public void Dispose()
    {
        Enter();
        try
        {
            _disposed = true;
            Volatile.Write(ref _snapshot, null);
            // Reader is idempotent after success;failed close remains explicit without another native close attempt.
            _counters.Dispose();
        }
        finally { Volatile.Write(ref _busy, 0); }
    }
    private void Enter()
    {
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) { throw new InvalidOperationException("PdhOperationInProgress"); }
    }
}
