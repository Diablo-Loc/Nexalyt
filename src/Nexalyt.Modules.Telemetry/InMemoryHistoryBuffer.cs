using Nexalyt.Contracts;

namespace Nexalyt.Modules.Telemetry;

public enum HistoryResult
{
    Accepted, Duplicate, Busy, InvalidFrame, FrameTooLarge, SourceMismatch,
    Replay, Conflict, ClockRegression, CounterOverflow,
}

public sealed class HistorySnapshot
{
    internal HistorySnapshot(HistoryFrame[] frames, long generation, long accepted, long rejected,
        long duplicates, long evicted, long expired, long sourceDiscarded, int payloadBytes)
    {
        Frames = Array.AsReadOnly(frames);
        Generation = generation;
        AcceptedCount = accepted;
        RejectedCount = rejected;
        DuplicateCount = duplicates;
        EvictedCount = evicted;
        ExpiredCount = expired;
        SourceDiscardedReadCount = sourceDiscarded;
        PayloadBytes = payloadBytes;
    }

    public IReadOnlyList<HistoryFrame> Frames { get; }
    public long Generation { get; }
    public long AcceptedCount { get; }
    public long RejectedCount { get; }
    public long DuplicateCount { get; }
    public long EvictedCount { get; }
    public long ExpiredCount { get; }
    public long SourceDiscardedReadCount { get; }
    public int PayloadBytes { get; }
    public bool HistoryTruncated => EvictedCount != 0;
    public long? FirstRetainedSequence => Frames.Count == 0 ? null : Frames[0].Sequence;
}

// No worker, queue, callbacks, clock reads or I/O. Contention returns Busy without waiting.
// Consumers own snapshots; retaining them is outside this buffer's memory budget.
public sealed class InMemoryHistoryBuffer
{
    public const int MaximumFrames = 300;
    public const int MaximumPayloadBytes = 8 * 1024 * 1024;
    private readonly object _gate = new();
    private readonly HistoryFrame?[] _slots;
    private readonly int _byteLimit;
    private readonly TimeSpan _maximumAge;
    private SourceIdentity? _source;
    private int _head;
    private int _count;
    private int _bytes;
    private long _generation;
    private long _accepted;
    private long _rejected;
    private long _duplicates;
    private long _evicted;
    private long _expired;
    private long _sequence;
    private long _captureCompleted;
    private long _watermark;
    private long _sourceDiscarded;

    public InMemoryHistoryBuffer(int capacity = MaximumFrames, int payloadByteLimit = MaximumPayloadBytes,
        TimeSpan? maximumAge = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(capacity, MaximumFrames);
        ArgumentOutOfRangeException.ThrowIfLessThan(payloadByteLimit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(payloadByteLimit, MaximumPayloadBytes);
        var age = maximumAge ?? TimeSpan.FromMinutes(5);
        if (age <= TimeSpan.Zero || age > TimeSpan.FromMinutes(5))
        {
            throw new ArgumentOutOfRangeException(nameof(maximumAge));
        }

        _slots = new HistoryFrame[capacity];
        _byteLimit = payloadByteLimit;
        _maximumAge = age;
    }

    public HistoryResult TryAppend(HistoryFrame frame, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(frame);
        cancellationToken.ThrowIfCancellationRequested();
        if (!Monitor.TryEnter(_gate)) { return HistoryResult.Busy; }
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var first = frame.Observations[0];
            if (frame.PayloadBytes > _byteLimit) { return Reject(HistoryResult.FrameTooLarge); }
            if (_source is not null)
            {
                if (!_source.Matches(frame)) { return Reject(HistoryResult.SourceMismatch); }
                if (frame.Sequence < _sequence) { return Reject(HistoryResult.Replay); }
                if (frame.Sequence == _sequence)
                {
                    var last = _count == 0 ? null : At(_count - 1);
                    if (last is null) { return Reject(HistoryResult.Replay); }
                    if (!last.SamePayload(frame)) { return Reject(HistoryResult.Conflict); }
                    if (_duplicates == long.MaxValue) { return HistoryResult.CounterOverflow; }
                    _duplicates++;
                    return HistoryResult.Duplicate;
                }

                if (frame.CaptureStarted < _captureCompleted || frame.CaptureCompleted < _watermark ||
                    first.DiscardedReadCount < _sourceDiscarded)
                {
                    return Reject(HistoryResult.ClockRegression);
                }
            }

            var expired = ExpiryCount(frame.CaptureCompleted, first.TimestampFrequency);
            var remove = expired;
            var retainedBytes = _bytes;
            for (var index = 0; index < expired; index++) { retainedBytes -= At(index).PayloadBytes; }
            while (remove < _count &&
                (_count - remove >= _slots.Length || retainedBytes + frame.PayloadBytes > _byteLimit))
            {
                retainedBytes -= At(remove++).PayloadBytes;
            }

            if (_accepted == long.MaxValue || !CanEvict(remove, expired)) { return HistoryResult.CounterOverflow; }
            // Allocate source metadata before mutating the ring; never retain an uncharged frame.
            var source = _source ?? new SourceIdentity(frame);
            cancellationToken.ThrowIfCancellationRequested();
            Evict(remove, expired);
            _slots[(_head + _count) % _slots.Length] = frame;
            _count++;
            _bytes += frame.PayloadBytes;
            _accepted++;
            _source = source;
            _sequence = frame.Sequence;
            _captureCompleted = frame.CaptureCompleted;
            _watermark = frame.CaptureCompleted;
            _sourceDiscarded = first.DiscardedReadCount;
            return HistoryResult.Accepted;
        }
        finally { Monitor.Exit(_gate); }
    }

    // Advance only in the active source's monotonic clock domain. Expiry occurs without a new sample.
    // For an unbound empty buffer use Guid.Empty; this read does not bind a source or start a clock.
    public HistoryResult TryGetSnapshot(Guid sessionId, long timestamp, long timestampFrequency,
        out HistorySnapshot? snapshot, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(timestamp);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(timestampFrequency);
        snapshot = null;
        cancellationToken.ThrowIfCancellationRequested();
        if (!Monitor.TryEnter(_gate)) { return HistoryResult.Busy; }
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_source is not null && (sessionId != _source.SessionId || timestampFrequency != _source.Frequency) ||
                _source is null && sessionId != Guid.Empty)
            {
                return Reject(HistoryResult.SourceMismatch);
            }

            if (_source is not null && timestamp < _watermark) { return Reject(HistoryResult.ClockRegression); }
            var expired = _source is null ? 0 : ExpiryCount(timestamp, timestampFrequency);
            if (!CanEvict(expired, expired)) { return HistoryResult.CounterOverflow; }
            // Allocate/copy before expiry, so allocation failure cannot partly expire history.
            var frames = new HistoryFrame[_count - expired];
            for (var index = 0; index < frames.Length; index++) { frames[index] = At(index + expired); }
            var bytes = frames.Sum(frame => frame.PayloadBytes);
            var result = new HistorySnapshot(frames, _generation, _accepted, _rejected, _duplicates,
                _evicted + expired, _expired + expired, _sourceDiscarded, bytes);
            cancellationToken.ThrowIfCancellationRequested();
            Evict(expired, expired);
            if (_source is not null) { _watermark = timestamp; }
            snapshot = result;
            return HistoryResult.Accepted;
        }
        finally { Monitor.Exit(_gate); }
    }

    public HistoryResult TryReset(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Monitor.TryEnter(_gate)) { return HistoryResult.Busy; }
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_generation == long.MaxValue) { return HistoryResult.CounterOverflow; }
            Array.Clear(_slots);
            _source = null;
            _head = _count = _bytes = 0;
            _accepted = _rejected = _duplicates = _evicted = _expired = 0;
            _sequence = _captureCompleted = _watermark = _sourceDiscarded = 0;
            _generation++;
            return HistoryResult.Accepted;
        }
        finally { Monitor.Exit(_gate); }
    }

    private HistoryFrame At(int offset) => _slots[(_head + offset) % _slots.Length]!;

    private int ExpiryCount(long timestamp, long frequency)
    {
        var count = 0;
        while (count < _count && (decimal)(timestamp - At(count).CaptureCompleted) * TimeSpan.TicksPerSecond >=
            (decimal)_maximumAge.Ticks * frequency) { count++; }
        return count;
    }

    private bool CanEvict(int count, int expired) => _evicted <= long.MaxValue - count && _expired <= long.MaxValue - expired;

    private void Evict(int count, int expired)
    {
        for (var index = 0; index < count; index++)
        {
            _bytes -= _slots[_head]!.PayloadBytes;
            _slots[_head] = null;
            _head = (_head + 1) % _slots.Length;
        }

        _count -= count;
        _evicted += count;
        _expired += expired;
    }

    private HistoryResult Reject(HistoryResult reason)
    {
        if (_rejected == long.MaxValue) { return HistoryResult.CounterOverflow; }
        _rejected++;
        return reason;
    }

    private sealed class SourceIdentity
    {
        private readonly string _alias;
        private readonly string _provider;
        private readonly string _version;
        private readonly MetricCapability[] _catalog;

        public SourceIdentity(HistoryFrame frame)
        {
            var first = frame.Observations[0];
            SessionId = first.SessionId;
            Frequency = first.TimestampFrequency;
            _alias = first.DeviceAlias;
            _provider = first.ProviderId;
            _version = first.ProviderVersion;
            _catalog = frame.Observations.Select(item => item.Capability).ToArray();
        }

        public Guid SessionId { get; }
        public long Frequency { get; }

        public bool Matches(HistoryFrame frame)
        {
            var first = frame.Observations[0];
            if (SessionId != first.SessionId || Frequency != first.TimestampFrequency ||
                _alias != first.DeviceAlias || _provider != first.ProviderId || _version != first.ProviderVersion ||
                _catalog.Length != frame.Observations.Count) { return false; }
            for (var index = 0; index < _catalog.Length; index++)
            {
                if (_catalog[index] != frame.Observations[index].Capability) { return false; }
            }

            return true;
        }
    }
}
