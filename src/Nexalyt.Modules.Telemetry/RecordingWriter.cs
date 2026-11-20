using System.Collections.Concurrent;
using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace Nexalyt.Modules.Telemetry;

public enum RecordingAdmission { Accepted, Duplicate, Busy, QueueFull, Invalid, Replay, Conflict, Closed, LimitReached }
internal enum RecordingWriterState { Starting, Recording, Stopping, SavedVerified, Cancelled, Failed }
internal sealed record RecordingWriterResult(RecordingWriterState State, Guid RecordingId, long? LastAcknowledgedSequence,
    int CommittedFrames, long Uncommitted, string Reason, bool PartialMayExist,
    RecordingBoundaryCode? BoundaryCode = null, RecordingBoundaryStage? BoundaryStage = null, uint? NativeStatus = null);

// Per-frame Data+Commit writer behind explicit storage-role activation;ordinary tests use memory-only I/O.
// Equivalent-account namespace races remain a disclosed residual,not prevented by share0/checks.
[SupportedOSPlatform("windows")]
internal sealed class RecordingWriter : IAsyncDisposable
{
    internal const int MaximumOutstandingFrames = 32;
    internal const int MaximumOutstandingBytes = 2 * 1024 * 1024;
    private const int ControlReservation = 4096; // Conservative bounded commit/footer reserve,never disk preallocation.
    private readonly object _gate = new();
    private readonly BlockingCollection<(HistoryFrame Frame, RecordingLossCounters Losses, int Charge)> _queue = new(MaximumOutstandingFrames);
    private readonly IRecordingFileApi _files;
    private readonly IRecordingArchiveIo _io;
    private readonly string _root, _profile, _sourceAlias;
    private readonly HistoryFrame _source;
    private readonly Guid _recording, _consent;
    private readonly CancellationTokenSource _abort = new();
    private readonly TaskCompletionSource<bool> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Task<RecordingWriterResult> _completion;
    private RecordingWriterState _state = RecordingWriterState.Starting;
    private HistoryFrame? _lastAdmitted;
    private byte[]? _lastPayload;
    private int _accepted, _outstanding, _queuedBytes, _committed;
    private long _externalRejected, _externalLost;
    private long _validationRejected, _queueLost, _uncommitted, _admittedCharge, _fileBudget;
    private long? _acknowledged;
    private bool _stopping;
    private Task? _disposeTask;

    internal RecordingWriter(IRecordingFileApi files, IRecordingArchiveIo io, string root, string profile,
        HistoryFrame source, Guid recording, Guid consent)
    {
        ArgumentNullException.ThrowIfNull(files); ArgumentNullException.ThrowIfNull(io); ArgumentNullException.ThrowIfNull(source);
        _ = RecordingFileBoundary.ParseRoot(root);
        if (recording == Guid.Empty || consent == Guid.Empty) { throw new ArgumentException("RecordingIdentityInvalid"); }
        _source = RecordingCodec.Project(profile, source); // Validate/project before starting any I/O.
        _sourceAlias = source.Observations[0].DeviceAlias;
        _files = files; _io = io; _root = root; _profile = profile; _recording = recording; _consent = consent;
        _completion = Task.Factory.StartNew(Run, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }
    internal Task<bool> Ready => _ready.Task;
    internal Task<RecordingWriterResult> Completion => _completion;
    internal bool PendingDrain => !_completion.IsCompleted;
    internal long? LastAcknowledgedSequence { get { lock (_gate) { return _acknowledged; } } }
    internal int OutstandingFrames { get { lock (_gate) { return _outstanding; } } }
    internal int OutstandingBytes { get { lock (_gate) { return _queuedBytes; } } }

    internal RecordingAdmission TryAppend(HistoryFrame frame)
    {
        if (!Monitor.TryEnter(_gate)) { return RecordingAdmission.Busy; }
        try
        {
            if (_state != RecordingWriterState.Recording || _stopping) { return RecordingAdmission.Closed; }
            HistoryFrame projected; byte[] payload;
            try
            {
                ArgumentNullException.ThrowIfNull(frame);
                if (frame.Observations[0].DeviceAlias != _sourceAlias || frame.Observations[0].SessionId != _source.Observations[0].SessionId ||
                    frame.Observations[0].TimestampFrequency != _source.Observations[0].TimestampFrequency)
                { throw new ArgumentException("RecordingSourceChanged"); }
                projected = RecordingCodec.Project(_profile, frame, out payload);
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException)
            { Increment(ref _validationRejected); return RecordingAdmission.Invalid; }
            if (_lastAdmitted is { } prior)
            {
                if (projected.Sequence == prior.Sequence)
                {
                    if (payload.AsSpan().SequenceEqual(_lastPayload)) { return RecordingAdmission.Duplicate; }
                    Increment(ref _validationRejected); return RecordingAdmission.Conflict;
                }
                if (projected.Sequence < prior.Sequence || projected.CaptureStarted < prior.CaptureCompleted ||
                    projected.Observations[0].DiscardedReadCount < prior.Observations[0].DiscardedReadCount)
                { Increment(ref _validationRejected); return RecordingAdmission.Replay; }
            }
            else if (projected.Sequence <= _source.Sequence || projected.CaptureStarted < _source.CaptureCompleted)
            { Increment(ref _validationRejected); return RecordingAdmission.Replay; }
            if (_accepted == InMemoryHistoryBuffer.MaximumFrames ||
                (double)(projected.CaptureCompleted - _source.CaptureStarted) / _source.Observations[0].TimestampFrequency > 300)
            { StopAdmission(); return RecordingAdmission.LimitReached; }
            var fileCharge = payload.Length + ControlReservation + 96;
            var charge = Math.Max(projected.PayloadBytes + payload.Length + 128, fileCharge);
            if (fileCharge > _fileBudget - _admittedCharge)
            { StopAdmission(); return RecordingAdmission.LimitReached; }
            if (_outstanding == MaximumOutstandingFrames || charge > MaximumOutstandingBytes - _queuedBytes)
            { Increment(ref _queueLost); return RecordingAdmission.QueueFull; }
            var losses = LossSnapshot();
            if (!_queue.TryAdd((projected, losses, charge))) { Increment(ref _queueLost); return RecordingAdmission.QueueFull; }
            _lastAdmitted = projected; _lastPayload = payload; _accepted++; _outstanding++; _queuedBytes += charge; _admittedCharge += fileCharge;
            if (_accepted == InMemoryHistoryBuffer.MaximumFrames) { StopAdmission(); }
            return RecordingAdmission.Accepted;
        }
        finally { Monitor.Exit(_gate); }
    }

    internal void SetExternalLosses(RecordingLossCounters losses)
    {
        lock (_gate)
        {
            if (losses.ValidationRejected < _externalRejected || losses.QueueLost < _externalLost || losses.Uncommitted != 0)
            { throw new ArgumentException("RecordingLossCountsInvalid"); }
            _externalRejected = losses.ValidationRejected; _externalLost = losses.QueueLost;
        }
    }
    private RecordingLossCounters LossSnapshot() => new(checked(_validationRejected + _externalRejected), checked(_queueLost + _externalLost), 0);

    internal Task<RecordingWriterResult> StopAsync()
    {
        lock (_gate)
        {
            if (_state == RecordingWriterState.Starting) { _abort.Cancel(); }
            StopAdmission(); return _completion;
        }
    }
    private void StopAdmission()
    {
        if (_stopping) { return; }
        _stopping = true; if (_state == RecordingWriterState.Recording) { _state = RecordingWriterState.Stopping; }
        _queue.CompleteAdding();
    }
    private RecordingWriterResult Run()
    {
        var created = false; var publishing = false; var reason = "RecordingIoFailure";
        var outcome = RecordingWriterState.Failed;
        RecordingBoundaryCode? code = null; RecordingBoundaryStage? stage = null; uint? nativeStatus = null;
        try
        {
            var token = _abort.Token;
            using var boundary = RecordingFileBoundary.Open(_files, _root, token);
            using var admission = _io.Acquire(boundary.RootIdentity);
            var inventory = RecordingArchive.Inventory(_io, _root, boundary, token);
            if (inventory.Any(i => i.RecordingId == _recording)) { throw new WriterFailureException("RecordingConflict"); }
            if (inventory.Count >= RecordingArchive.MaximumEntries) { throw new WriterFailureException("RecordingQuotaExceeded"); }
            _fileBudget = Math.Min(RecordingCodec.MaximumBytes, RecordingArchive.MaximumRootBytes - inventory.Sum(i => i.Bytes));
            if (_fileBudget < 2 * ControlReservation + RecordingCodec.MaximumPayload) { throw new WriterFailureException("RecordingQuotaExceeded"); }
            token.ThrowIfCancellationRequested(); created = true;
            using var lease = boundary.CreateNew(_recording, token);
            boundary.VerifyForContent(lease, token);
            using var stream = _io.Open(lease.Handle, write: true);
            using var encoder = new RecordingCodec.Encoder(stream, _profile, _recording, _consent, _source);
            lock (_gate)
            {
                _admittedCharge = encoder.BytesWritten + ControlReservation;
                token.ThrowIfCancellationRequested(); _state = RecordingWriterState.Recording;
            }
            _ready.TrySetResult(true);
            foreach (var item in _queue.GetConsumingEnumerable(token))
            {
                token.ThrowIfCancellationRequested(); boundary.VerifyForContent(lease, token);
                encoder.Append(item.Frame, item.Losses, token);
                _io.FlushToDisk(stream); boundary.VerifyForContent(lease, token);
                lock (_gate)
                { _acknowledged = item.Frame.Sequence; _committed++; _outstanding--; _queuedBytes -= item.Charge; }
            }
            token.ThrowIfCancellationRequested();
            RecordingLossCounters finalLosses;
            lock (_gate) { finalLosses = LossSnapshot(); }
            if (_committed == 0) { throw new WriterFailureException("RecordingEmpty"); }
            encoder.Complete(finalLosses, token); _io.FlushToDisk(stream); boundary.VerifyForContent(lease, token);
            if (stream.Length != encoder.BytesWritten || stream.Length > _fileBudget) { throw new IOException("RecordingLengthInvalid"); }
            stream.Position = 0;
            using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var scratch = new byte[RecordingCodec.MaximumPayload]; long total = 0;
                try
                {
                    while (true)
                    {
                        token.ThrowIfCancellationRequested(); var count = stream.Read(scratch);
                        if (count == 0) { break; }
                        total += count;
                        if (total > RecordingCodec.MaximumBytes) { throw new IOException("RecordingReadLimit"); }
                        hash.AppendData(scratch.AsSpan(0, count));
                    }
                    if (!hash.GetHashAndReset().AsSpan().SequenceEqual(encoder.FinalDigest)) { throw new IOException("RecordingHashMismatch"); }
                }
                finally { Array.Clear(scratch); }
            }
            stream.Position = 0; var verified = RecordingCodec.Read(stream, token);
            if (verified.State != RecordingReadState.VerifiedInMemory || verified.RecordingId != _recording ||
                verified.Frames.Count != _committed || verified.Losses != finalLosses)
            { throw new IOException("RecordingVerificationFailed"); }
            boundary.VerifyForContent(lease, token); token.ThrowIfCancellationRequested(); publishing = true;
            var published = boundary.RenamePartial(lease, token);
            if (!published.NamespaceIdentityVerified || published.CancellationObserved) { throw new IOException("RecordingPublicationUncertain"); }
            outcome = RecordingWriterState.SavedVerified; reason = "SavedVerified";
        }
        catch (OperationCanceledException) { outcome = RecordingWriterState.Cancelled; reason = "RecordingCancelled"; }
        catch (WriterFailureException error) { reason = error.Message; }
        catch (RecordingBoundaryException error) { reason = "RecordingBoundaryRejected"; code = error.Code; stage = error.Stage; nativeStatus = error.NativeStatus; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        { reason = publishing ? "RecordingPublicationUncertain" : "RecordingIoFailure"; }
        finally
        {
            lock (_gate)
            {
                _state = outcome; StopAdmission(); _uncommitted = _outstanding;
                while (_queue.TryTake(out _)) { }
                _outstanding = 0; _queuedBytes = 0;
            }
            _ready.TrySetResult(false);
        }
        return new(outcome, _recording, _acknowledged, _committed, _uncommitted, reason, created && outcome != RecordingWriterState.SavedVerified, code, stage, nativeStatus);
    }
    private sealed class WriterFailureException(string reason) : IOException(reason);
    private static void Increment(ref long value) { if (value < long.MaxValue) { value++; } }
    public ValueTask DisposeAsync()
    {
        lock (_gate)
        {
            if (_disposeTask is not null) { return new(_disposeTask); }
            _abort.Cancel(); StopAdmission();
            _disposeTask = DrainAndDisposeAsync();
            return new(_disposeTask);
        }
    }
    private async Task DrainAndDisposeAsync()
    {
        try { await _completion.ConfigureAwait(false); }
        finally { _queue.Dispose(); _abort.Dispose(); }
    }
}
