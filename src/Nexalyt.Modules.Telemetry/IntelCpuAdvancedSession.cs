using Nexalyt.Contracts;

namespace Nexalyt.Modules.Telemetry;

// Dormant fixture coordinator. Advanced work is scheduled separately from Standard reads.
// Desktop does not compose this session and never receives its fixture frames.
internal sealed class IntelCpuAdvancedSession : IAsyncDisposable
{
    private readonly Func<IsolatedObservationProvider> _create;
    private readonly SemaphoreSlim _lifecycle = new(1);
    private IsolatedObservationProvider? _worker;
    private bool _enabled;
    private bool _disposed;

    internal IntelCpuAdvancedSession(Func<IsolatedObservationProvider> create) =>
        _create = create ?? throw new ArgumentNullException(nameof(create));

    internal async Task<bool> ResumeAsync()
    {
        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_worker is { IsRetired: true } retired)
            {
                if (retired.CleanupPending) { return false; }
                await retired.DisposeAsync().ConfigureAwait(false);
                _worker = null;
            }
            _enabled = true;
            return true;
        }
        finally { _lifecycle.Release(); }
    }

    internal async Task<HistoryFrame?> SampleAsync(CancellationToken cancellationToken)
    {
        IsolatedObservationProvider worker;
        ValueTask<IReadOnlyList<MetricObservation>> pending;
        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!_enabled || _disposed) { return null; }
            worker = _worker ??= _create();
            if (!IntelCpuAdvancedSensors.IsFixtureSource(worker.Id))
            {
                throw new InvalidOperationException("IntelCpuAdvancedFixtureSourceRequired");
            }
            // Admission happens while Pause is excluded. The I/O wait does not hold the lifecycle lock.
            pending = worker.ReadAsync(cancellationToken);
        }
        finally { _lifecycle.Release(); }

        IReadOnlyList<MetricObservation> observations;
        try { observations = await pending.ConfigureAwait(false); }
        catch (Exception error) when (error is IOException or TimeoutException or OperationCanceledException)
        {
            await RetireAsync(worker).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return null;
        }

        if (observations.All(IntelCpuAdvancedSensors.IsValidFixtureObservation) &&
            HistoryFrame.TryCreate(observations, worker.Capabilities, out var frame) == HistoryResult.Accepted)
        {
            await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
            try { return _enabled && ReferenceEquals(worker, _worker) ? frame : null; }
            finally { _lifecycle.Release(); }
        }
        await RetireAsync(worker).ConfigureAwait(false);
        return null;
    }

    internal Task PauseAsync() => RetireAsync(expected: null);

    private async Task RetireAsync(IsolatedObservationProvider? expected)
    {
        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            if (expected is not null && !ReferenceEquals(expected, _worker)) { return; }
            _enabled = false;
            if (_worker is { } worker) { await worker.StopAsync().ConfigureAwait(false); }
        }
        finally { _lifecycle.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        await _lifecycle.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed) { return; }
            _disposed = true;
            _enabled = false;
            if (_worker is { } worker) { await worker.DisposeAsync().ConfigureAwait(false); }
        }
        finally { _lifecycle.Release(); }
    }
}
