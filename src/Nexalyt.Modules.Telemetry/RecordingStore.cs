using System.Runtime.Versioning;
using System.Threading.Channels;

namespace Nexalyt.Modules.Telemetry;

// One bounded capture or explicit repository operation;no worker while idle and no app-data default.
[SupportedOSPlatform("windows")]
public sealed class RecordingStore : IRecordingSessionStore
{
    private readonly object _gate = new();
    private readonly Func<RecordingProcess> _create;
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _captureStop, _beginCancellation;
    private int _retired;
    private Task? _retirement, _captureCancellation;
    private RecordingStoreError _requestedFailure;
    private RecordingProcess? _transport, _accountedTransport;
    private TimeSpan _completedWorkerCpu;
    private Channel<(byte[] Payload, long Sequence, int Charge)>? _queue;
    private Task? _capture, _operation;
    private Task? _dispose;
    private HistoryFrame? _last;
    private byte[]? _lastPayload;
    private string? _profile;
    private Guid _recording;
    private int _accepted, _committed, _outstanding, _bytes;
    private long _rejected, _lost, _sourceStart;
    private string? _sourceAlias;
    private long? _acknowledged;
    private RecordingFileState _state;
    private RecordingStoreError _error;
    private string? _boundaryCode, _boundaryStage; private uint? _nativeStatus;
    private bool _disposed, _finishing;

    public RecordingStore(CollectorDeployment deployment, string approvedRoot)
    { ArgumentNullException.ThrowIfNull(deployment); _ = RecordingFileBoundary.ParseRoot(approvedRoot); _create = () => new(deployment, approvedRoot); }
    internal RecordingStore(string executable, string hash, string root, string fixture) => _create = () => new(executable, hash, root, fixture);
    public RecordingFileStatus Status
    {
        get
        {
            lock (_gate)
            {
                return new(_state, _recording, _accepted, _committed, _acknowledged, _lost,
                Math.Max(0, _accepted - _committed), _transport?.CleanupPending == true, _error, _boundaryCode, _boundaryStage, _nativeStatus);
            }
        }
    }
    public (TimeSpan CpuTime, long WorkingSetBytes, long PrivateBytes, int Handles)? Resources
    {
        get
        {
            lock (_gate)
            {
                if (_transport is null || ReferenceEquals(_transport, _accountedTransport)) { return (_completedWorkerCpu, 0, 0, 0); }
                if (_transport.Resources is not { } active) { return null; }
                return (_completedWorkerCpu + active.CpuTime, active.WorkingSetBytes, active.PrivateBytes, active.Handles);
            }
        }
    }
    private void AccountResources(RecordingProcess transport)
    {
        lock (_gate)
        {
            if (transport.CleanupPending || ReferenceEquals(_accountedTransport, transport)) { return; }
            _completedWorkerCpu += transport.Resources?.CpuTime ?? TimeSpan.Zero; _accountedTransport = transport;
        }
    }
    public async Task BeginAsync(HistoryFrame source, string profile, Guid consent, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (consent == Guid.Empty) { throw new ArgumentException("StorageConsentRequired"); }
        var projected = RecordingCodec.Project(profile, source, out var payload);
        Task begin; CancellationTokenSource linked;
        lock (_gate)
        {
            RequireIdle(); _state = RecordingFileState.Starting; _error = RecordingStoreError.None; _boundaryCode = _boundaryStage = null; _nativeStatus = null;
            _capture = null;
            _recording = Guid.NewGuid(); _profile = profile; _last = projected; _lastPayload = null;
            _sourceStart = source.CaptureStarted; _sourceAlias = source.Observations[0].DeviceAlias;
            _accepted = _committed = _outstanding = _bytes = 0; _lost = _rejected = 0; _acknowledged = null; _finishing = false; _requestedFailure = RecordingStoreError.None;
            _captureStop?.Dispose(); _captureStop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            _queue = Channel.CreateBounded<(byte[] Payload, long Sequence, int Charge)>(new BoundedChannelOptions(RecordingWriter.MaximumOutstandingFrames)
            { SingleReader = true, SingleWriter = false, FullMode = BoundedChannelFullMode.Wait, AllowSynchronousContinuations = false });
            var transport = _transport = _create(); _beginCancellation = linked = CancellationTokenSource.CreateLinkedTokenSource(token, _lifetime.Token);
            _operation = begin = Task.Run(() => BeginCoreAsync(transport, projected, payload, consent, linked.Token), CancellationToken.None);
        }
        try { await begin.ConfigureAwait(false); }
        finally { lock (_gate) { if (ReferenceEquals(_operation, begin)) { _operation = null; } if (ReferenceEquals(_beginCancellation, linked)) { _beginCancellation = null; } linked.Dispose(); } }
    }

    private async Task BeginCoreAsync(RecordingProcess transport, HistoryFrame source, byte[] payload, Guid consent, CancellationToken token)
    {
        try
        {
            await transport.StartAsync(token).ConfigureAwait(false);
            var first = source.Observations[0];
            var ready = await transport.ExchangeAsync(new(1, Guid.NewGuid(), RecordingProtocol.Operation.Begin, _recording, consent,
                _profile, first.SessionId, first.TimestampFrequency, payload), token).ConfigureAwait(false);
            RequireSuccess(ready);
            if (ready.WriterState != RecordingWriterState.Recording) { throw new InvalidDataException("StorageReplyInvalid"); }
            token.ThrowIfCancellationRequested();
            lock (_gate)
            {
                if (_disposed || _finishing || Volatile.Read(ref _retired) != 0) { throw new OperationCanceledException(); }
                _state = RecordingFileState.Recording;
                _capture = Task.Run(() => PumpAsync(transport), CancellationToken.None);
            }
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        { await FailAsync(transport, error).ConfigureAwait(false); throw new IOException("StorageStartFailed"); }
    }
    public RecordingAdmission TryAppend(HistoryFrame frame)
    {
        if (!Monitor.TryEnter(_gate)) { return RecordingAdmission.Busy; }
        try
        {
            if (_state != RecordingFileState.Recording || _finishing || _disposed) { return RecordingAdmission.Closed; }
            HistoryFrame projected; byte[] payload;
            try
            {
                ArgumentNullException.ThrowIfNull(frame);
                if (frame.Observations[0].DeviceAlias != _sourceAlias) { throw new ArgumentException("StorageSourceChanged"); }
                projected = RecordingCodec.Project(_profile!, frame, out payload);
                if (projected.Observations[0].SessionId != _last!.Observations[0].SessionId ||
                    projected.Observations[0].TimestampFrequency != _last.Observations[0].TimestampFrequency)
                { throw new ArgumentException("StorageSourceChanged"); }
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException)
            { Increment(ref _rejected); return RecordingAdmission.Invalid; }
            if (projected.Sequence == _last!.Sequence)
            {
                if (_lastPayload is not null && payload.AsSpan().SequenceEqual(_lastPayload)) { return RecordingAdmission.Duplicate; }
                Increment(ref _rejected); return RecordingAdmission.Conflict;
            }
            if (projected.Sequence < _last.Sequence || projected.CaptureStarted < _last.CaptureCompleted ||
                projected.Observations[0].DiscardedReadCount < _last.Observations[0].DiscardedReadCount)
            { Increment(ref _rejected); return RecordingAdmission.Replay; }
            if ((double)(projected.CaptureCompleted - _sourceStart) / projected.Observations[0].TimestampFrequency > 300)
            { CompleteQueue(); return RecordingAdmission.LimitReached; }
            var charge = payload.Length + 4096 + 96;
            if (_outstanding == RecordingWriter.MaximumOutstandingFrames || charge > RecordingWriter.MaximumOutstandingBytes - _bytes)
            { Increment(ref _lost); return RecordingAdmission.QueueFull; }
            if (!_queue!.Writer.TryWrite((payload, projected.Sequence, charge))) { Increment(ref _lost); return RecordingAdmission.QueueFull; }
            _last = projected; _lastPayload = payload; _outstanding++; _bytes += charge; _accepted++;
            if (_accepted == InMemoryHistoryBuffer.MaximumFrames) { CompleteQueue(); }
            return RecordingAdmission.Accepted;
        }
        finally { Monitor.Exit(_gate); }
    }
    private async Task PumpAsync(RecordingProcess transport)
    {
        var token = _captureStop!.Token;
        try
        {
            // Asynchronous bounded channel;no blocked pool thread while waiting for the next Live frame.
            while (true)
            {
                (byte[] Payload, long Sequence, int Charge) next;
                try { next = await _queue!.Reader.ReadAsync(token).ConfigureAwait(false); }
                catch (ChannelClosedException) { break; }
                if (Volatile.Read(ref _retired) != 0) { throw new OperationCanceledException(); }
                if (next.Payload is null) { break; }
                RecordingLossCounters losses; lock (_gate) { losses = new(_rejected, _lost, 0); }
                var response = await transport.ExchangeAsync(new(1, Guid.NewGuid(), RecordingProtocol.Operation.Append,
                    _recording, Frame: next.Payload, Losses: losses), token).ConfigureAwait(false);
                RequireSuccess(response);
                if (response.Acknowledged != next.Sequence) { throw new InvalidDataException("StorageCommitInvalid"); }
                lock (_gate) { _committed++; _acknowledged = next.Sequence; _outstanding--; _bytes -= next.Charge; }
            }
            RecordingLossCounters finalLosses; lock (_gate) { finalLosses = new(_rejected, _lost, 0); }
            var complete = await transport.ExchangeAsync(new(1, Guid.NewGuid(), RecordingProtocol.Operation.Finish, _recording, Losses: finalLosses), token).ConfigureAwait(false);
            RequireSuccess(complete);
            if (_committed == 0 || complete.WriterState != RecordingWriterState.SavedVerified || complete.Committed != _committed || complete.Acknowledged != _acknowledged)
            { throw new InvalidDataException("StorageFinalizationInvalid"); }
            if (!await transport.StopAsync(abort: false).ConfigureAwait(false) || !transport.NormalExit) { throw new IOException("StorageCleanupUnconfirmed"); }
            AccountResources(transport);
            lock (_gate) { _state = RecordingFileState.SavedVerified; _error = RecordingStoreError.None; }
        }
        catch (Exception error) when (error is not OutOfMemoryException) { await FailAsync(transport, error).ConfigureAwait(false); }
        finally { lock (_gate) { CompleteQueue(); while (_queue!.Reader.TryRead(out _)) { } _outstanding = 0; _bytes = 0; } }
    }
    public async Task FinishAsync(CancellationToken token = default)
    {
        Task? task; Task? cancellation = null;
        lock (_gate)
        {
            if (_state == RecordingFileState.Starting)
            { _requestedFailure = RecordingStoreError.Cancelled; CompleteQueue(); cancellation = _beginCancellation?.CancelAsync(); }
            if (_state == RecordingFileState.Recording) { _state = RecordingFileState.Stopping; CompleteQueue(); }
            task = _capture ?? _operation;
        }
        if (cancellation is not null) { await cancellation.ConfigureAwait(false); }
        if (task is null) { return; }
        try { await task.WaitAsync(TimeSpan.FromSeconds(5), token).ConfigureAwait(false); }
        catch (IOException) when (!Status.CleanupPending) { }
        catch (Exception error) when (error is TimeoutException or OperationCanceledException)
        {
            lock (_gate) { _requestedFailure = token.IsCancellationRequested ? RecordingStoreError.Cancelled : RecordingStoreError.TimedOut; }
            if (_captureStop is { } stop) { await stop.CancelAsync().ConfigureAwait(false); }
            try { await task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None).ConfigureAwait(false); }
            catch (TimeoutException) { throw new IOException("StorageCleanupUnconfirmed"); } // Still owned,never abandoned.
        }
    }
    private void CompleteQueue() { if (_finishing) { return; } _finishing = true; if (_state == RecordingFileState.Recording) { _state = RecordingFileState.Stopping; } _queue?.Writer.TryComplete(); }
    private void RequireIdle()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Volatile.Read(ref _retired) != 0) { throw new InvalidOperationException("StorageRetired"); }
        if (_state is RecordingFileState.Starting or RecordingFileState.Recording or RecordingFileState.Stopping ||
            _operation is { IsCompleted: false } || _capture is { IsCompleted: false } || _captureCancellation is { IsCompleted: false } || _transport?.CleanupPending == true)
        { throw new InvalidOperationException("StorageBusyOrCleanupPending"); }
    }
    public Task<IReadOnlyList<RecordingFileSelection>> ListAsync(CancellationToken token = default) => RunOperationAsync(async (transport, ct) =>
    {
        var items = new List<RecordingFileSelection>(); var ids = new HashSet<(Guid, bool)>();
        var op = RecordingProtocol.Operation.List;
        while (true)
        {
            var page = await transport.ExchangeAsync(new(1, Guid.NewGuid(), op), ct).ConfigureAwait(false); RequireSuccess(page);
            if (page.Items is null || (page.More && page.Items.Length == 0) || page.Items.Length > RecordingArchive.MaximumEntries - items.Count)
            { throw new InvalidDataException("StorageListInvalid"); }
            foreach (var item in page.Items) { if (!ids.Add((item.RecordingId, item.Partial))) { throw new InvalidDataException("StorageListInvalid"); } items.Add(item); }
            if (!page.More) { break; }
            op = RecordingProtocol.Operation.ListNext;
        }
        return (IReadOnlyList<RecordingFileSelection>)items.AsReadOnly();
    }, token);
    public Task<RecordingPlayback> OpenAsync(RecordingFileSelection selected, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(selected); if (!selected.Valid) { throw new ArgumentException("StorageSelectionInvalid"); }
        return RunOperationAsync(async (transport, ct) =>
        {
            var header = await transport.ExchangeAsync(new(1, Guid.NewGuid(), RecordingProtocol.Operation.Open, Selected: selected), ct).ConfigureAwait(false); RequireSuccess(header);
            if (header.RecordingId != selected.RecordingId || header.SealedUnpublished && !selected.Partial) { throw new InvalidDataException("StorageReadInvalid"); }
            var frames = new List<HistoryFrame>(header.FrameCount); var bytes = 0;
            for (var index = 0; index < header.FrameCount; index++)
            {
                var page = await transport.ExchangeAsync(new(1, Guid.NewGuid(), RecordingProtocol.Operation.ReadNext), ct).ConfigureAwait(false); RequireSuccess(page);
                if (page.Frame is null || page.More != (index + 1 < header.FrameCount)) { throw new InvalidDataException("StorageReadInvalid"); }
                var frame = RecordingCodec.DecodeFrame(page.Frame, header.Profile!, header.SessionId, header.Frequency);
                if (frames.Count > 0 && (frame.Sequence <= frames[^1].Sequence || frame.CaptureStarted < frames[^1].CaptureCompleted ||
                    frame.Observations[0].DiscardedReadCount < frames[^1].Observations[0].DiscardedReadCount)) { throw new InvalidDataException("StorageReadInvalid"); }
                bytes = checked(bytes + frame.PayloadBytes); if (bytes > InMemoryHistoryBuffer.MaximumPayloadBytes) { throw new InvalidDataException("StorageReadLimit"); }
                frames.Add(frame);
            }
            if (header.ReadState == RecordingReadState.VerifiedInMemory && (frames.Count == 0 || header.Losses is null) ||
                header.Losses is { } loss && !RecordingCodec.MonotonicLosses(null, loss)) { throw new InvalidDataException("StorageReadInvalid"); }
            return new RecordingPlayback(selected.RecordingId, header.ReadState, frames.AsReadOnly(), header.Losses, header.SealedUnpublished);
        }, token);
    }
    public Task<RecordingDeleteResult> DeleteAsync(RecordingFileSelection selected, Guid consent, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(selected); if (!selected.Valid || consent == Guid.Empty) { throw new ArgumentException("StorageDeleteConsentRequired"); }
        return RunOperationAsync(async (transport, ct) =>
        {
            var reply = await transport.ExchangeAsync(new(1, Guid.NewGuid(), RecordingProtocol.Operation.Delete, Consent: consent, Selected: selected), ct).ConfigureAwait(false); RequireSuccess(reply);
            if (reply.RecordingId != selected.RecordingId) { throw new InvalidDataException("StorageDeleteInvalid"); }
            lock (_gate)
            {
                _boundaryCode = reply.BoundaryCode?.ToString(); _boundaryStage = reply.BoundaryStage?.ToString(); _nativeStatus = reply.NativeStatus;
                if (reply.DeleteState == RecordingDeleteState.Uncertain) { _error = RecordingStoreError.CommitUnconfirmed; }
            }
            return new RecordingDeleteResult(reply.DeleteState, selected.RecordingId, reply.DeleteState is RecordingDeleteState.Deleted or RecordingDeleteState.Uncertain,
                reply.BoundaryCode?.ToString(), reply.BoundaryStage?.ToString(), reply.NativeStatus);
        }, token);
    }
    private Task<T> RunOperationAsync<T>(Func<RecordingProcess, CancellationToken, Task<T>> action, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        lock (_gate)
        {
            RequireIdle(); _error = RecordingStoreError.None; _boundaryCode = _boundaryStage = null; _nativeStatus = null; var transport = _transport = _create();
            var task = Task.Run(async () =>
            {
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, _lifetime.Token);
                try
                {
                    await transport.StartAsync(linked.Token).ConfigureAwait(false); var result = await action(transport, linked.Token).ConfigureAwait(false);
                    if (!await transport.StopAsync(abort: false).ConfigureAwait(false) || !transport.NormalExit) { throw new IOException("StorageCleanupUnconfirmed"); }
                    AccountResources(transport); return result;
                }
                catch (Exception error) when (error is not OutOfMemoryException)
                { await FailAsync(transport, error).ConfigureAwait(false); throw new IOException("StorageOperationFailed"); }
            }, CancellationToken.None);
            _operation = task; return task;
        }
    }
    private async Task FailAsync(RecordingProcess transport, Exception error)
    {
        var cleaned = await transport.StopAsync(abort: true).ConfigureAwait(false);
        if (cleaned) { AccountResources(transport); }
        lock (_gate)
        {
            _state = RecordingFileState.Failed;
            if (error is StorageCommandException command)
            { _boundaryCode = command.Reply.BoundaryCode?.ToString(); _boundaryStage = command.Reply.BoundaryStage?.ToString(); _nativeStatus = command.Reply.NativeStatus; }
            _error = !cleaned ? RecordingStoreError.CleanupUnconfirmed : _requestedFailure != RecordingStoreError.None ? _requestedFailure : error is OperationCanceledException
                ? (_lifetime.IsCancellationRequested ? RecordingStoreError.Cancelled : RecordingStoreError.TimedOut)
                : error is StorageCommandException failure ? failure.Reply.Error : error is InvalidDataException ? RecordingStoreError.ProtocolInvalid : RecordingStoreError.OperationFailed;
            CompleteQueue();
        }
    }
    private static void RequireSuccess(RecordingProtocol.Reply reply)
    { if (reply.Error != RecordingStoreError.None) { throw new StorageCommandException(reply); } }
    private sealed class StorageCommandException(RecordingProtocol.Reply reply) : IOException("StorageCommandFailed")
    { internal RecordingProtocol.Reply Reply { get; } = reply; }
    private static void Increment(ref long count) { if (count < long.MaxValue) { count++; } }
    public void AbortCapture(Guid recordingId)
    {
        lock (_gate)
        {
            if (_disposed || recordingId == Guid.Empty || recordingId != _recording) { return; }
            _requestedFailure = RecordingStoreError.Cancelled; CompleteQueue();
            _captureCancellation = _state == RecordingFileState.Starting ? _beginCancellation?.CancelAsync() : _captureStop?.CancelAsync();
        }
    }
    public void Retire()
    {
        lock (_gate)
        {
            if (_disposed || Volatile.Read(ref _retired) != 0) { return; }
            Volatile.Write(ref _retired, 1); _retirement = _lifetime.CancelAsync(); CompleteQueue();
        } // No file work or UI-bound mutation in the power-notification callback.
    }
    public ValueTask DisposeAsync()
    {
        lock (_gate)
        {
            if (_dispose is not null) { return new(_dispose); }
            _disposed = true; Volatile.Write(ref _retired, 1); _retirement ??= _lifetime.CancelAsync(); CompleteQueue(); _dispose = DisposeCoreAsync(); return new(_dispose);
        }
    }
    private async Task DisposeCoreAsync()
    {
        try
        {
            if (_captureCancellation is { } cancelling) { await cancelling.ConfigureAwait(false); }
            if (_retirement is { } retirement) { await retirement.ConfigureAwait(false); }
            if (_operation is { } operation) { try { await operation.ConfigureAwait(false); } catch (IOException) { } }
            if (_capture is { } capture) { await capture.ConfigureAwait(false); }
            if (_transport is { } transport && !await transport.StopAsync(abort: true).ConfigureAwait(false)) { throw new IOException("StorageCleanupUnconfirmed"); }
        }
        finally { _captureStop?.Dispose(); _lifetime.Dispose(); }
    }
}
