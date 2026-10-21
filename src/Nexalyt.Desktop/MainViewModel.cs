using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using Nexalyt.Contracts;
using Nexalyt.Domain;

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
public sealed class MainViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private const int MaximumMetrics = 64;
    private readonly object _lifecycleGate = new();
    private readonly IObservationProvider _provider;
    private readonly string _providerId;
    private readonly ReadOnlyCollection<MetricCapability> _capabilities;
    private readonly TimeProvider _time;
    private readonly TimeSpan _displayMaximumAge;
    private IReadOnlyList<MetricObservation>? _lastAccepted;
    private CancellationTokenSource? _readCancellation;
    private Task? _cancelRequest;
    private TaskCompletionSource? _drained;
    private bool _stopping;
    private long _acceptedAt;
    private long _acceptedFrequency;
    private DashboardState _state;

    public MainViewModel(IObservationProvider provider, TimeProvider? timeProvider = null, TimeSpan? displayMaximumAge = null)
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
        _providerId = providerId;
        _capabilities = Array.AsReadOnly(catalog);
        _time = timeProvider ?? TimeProvider.System;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(_time.TimestampFrequency);
        _displayMaximumAge = displayMaximumAge ?? TimeSpan.FromSeconds(5);
        if (_displayMaximumAge <= TimeSpan.Zero || _displayMaximumAge > TimeSpan.FromMinutes(1))
        {
            throw new ArgumentOutOfRangeException(nameof(displayMaximumAge));
        }

        Cards = MissingCards("NotLoaded");
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public string Title { get; } = "Nexalyt — System Performance Suite";
    public IReadOnlyList<MetricCard> Cards { get; private set; }
    public string ReadingsText => string.Join(Environment.NewLine, Cards.Select(card => card.Summary));
    public DashboardState State => _state;
    public bool CanRefresh => !_stopping && _drained is null;
    public bool CanCancel => State == DashboardState.Refreshing;
    public string Status => $"Phase 01C — {State} — live activation remains gated; no optimization";

    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CancellationTokenSource cancellation;
        TaskCompletionSource drained;
        lock (_lifecycleGate)
        {
            if (_stopping || _drained is not null)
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
            SetCards(MissingCards("RefreshInProgress"));
            SetState(DashboardState.Refreshing);
            var previous = _lastAccepted;
            var observations = await Task.Run(async () =>
            {
                cancellation.Token.ThrowIfCancellationRequested();
                var batch = await _provider.ReadAsync(cancellation.Token).ConfigureAwait(false);
                cancellation.Token.ThrowIfCancellationRequested();
                return ValidateAndSnapshot(batch, previous);
            }, cancellation.Token);

            if (_stopping || cancellation.IsCancellationRequested)
            {
                SetCards(MissingCards("RefreshCancelled"));
                SetState(_stopping ? DashboardState.Stopping : DashboardState.Cancelled);
                return;
            }

            _lastAccepted = observations;
            _acceptedAt = _time.GetTimestamp();
            _acceptedFrequency = _time.TimestampFrequency;
            SetCards(Array.AsReadOnly(observations.Select(MetricCard.FromObservation).ToArray()));
            SetState(DashboardState.Ready);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            SetCards(MissingCards("RefreshCancelled"));
            SetState(_stopping ? DashboardState.Stopping : DashboardState.Cancelled);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // UI boundary: no raw exception/path, retry, elevation or fake fallback.
            SetCards(MissingCards(exception is InvalidDataException ? "ObservationContractViolation" : "ObservationReadFailed"));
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

            lock (_lifecycleGate)
            {
                cancellation.Dispose();
                _readCancellation = null;
                _cancelRequest = null;
                _drained = null;
            }

            SetState(_stopping ? DashboardState.Stopped : State);
            drained.TrySetResult();
        }
    }

    public async Task CancelRefreshAsync()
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

    public async Task StopAsync()
    {
        Task? drain;
        lock (_lifecycleGate)
        {
            _stopping = true;
            drain = _drained?.Task;
        }

        SetCards(MissingCards("MonitorStopped"));
        SetState(drain is null ? DashboardState.Stopped : DashboardState.Stopping);
        await CancelRefreshAsync();
        if (drain is not null)
        {
            // Retain ownership even if a provider ignores cancellation. Never abandon/retry it.
            await drain;
        }

        SetCards(MissingCards("MonitorStopped"));
        SetState(DashboardState.Stopped);
    }

    public ValueTask DisposeAsync() => new(StopAsync());

    public void ExpireReadings()
    {
        if (State != DashboardState.Ready || !Cards.Any(card => card.Quality is MeasurementQuality.Measured or MeasurementQuality.Synthetic))
        {
            return;
        }

        var now = _time.GetTimestamp();
        if (_acceptedAt < 0 || _acceptedFrequency <= 0 || _time.TimestampFrequency != _acceptedFrequency || now < _acceptedAt ||
            (decimal)(now - _acceptedAt) / _acceptedFrequency >= _displayMaximumAge.Ticks / (decimal)TimeSpan.TicksPerSecond)
        {
            SetCards(Array.AsReadOnly(Cards.Select(card => card.AsStale()).ToArray()));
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
                (observation.Measurement.Unit == "%" && observation.Measurement.Value is < 0 or > 100))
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

    private ReadOnlyCollection<MetricCard> MissingCards(string reason) =>
        Array.AsReadOnly(_capabilities.Select(capability => MetricCard.Missing(capability, _providerId, reason)).ToArray());

    private void SetCards(IReadOnlyList<MetricCard> cards)
    {
        Cards = cards;
        PropertyChanged?.Invoke(this, new(nameof(Cards)));
        PropertyChanged?.Invoke(this, new(nameof(ReadingsText)));
    }

    private void SetState(DashboardState state)
    {
        _state = state;
        foreach (var name in StateProperties)
        {
            PropertyChanged?.Invoke(this, new(name));
        }
    }

    private static readonly string[] StateProperties = [nameof(State), nameof(Status), nameof(CanRefresh), nameof(CanCancel)];
}
