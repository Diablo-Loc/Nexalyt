using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Nexalyt.Modules.Telemetry;

internal enum RecordingSaveState { SavedVerified, Cancelled, InvalidInput, InventoryUnsupported, QuotaExceeded, Conflict, BoundaryRejected, IoFailure, PublicationUncertain }
internal sealed record RecordingSaveResult(RecordingSaveState State, Guid RecordingId, bool PartialMayExist, bool PowerLossDurabilityProven = false);
internal sealed record RecordingInventoryItem(Guid RecordingId, bool Partial, long Bytes);
internal sealed record RecordingArchiveRead(RecordingReadState State, bool SealedUnpublished, RecordingReadResult? Content);

// The only storage fault seam: actual handle streams/root inventory/flush and cross-instance admission.
// Tests supply memory-only implementations. No real filesystem constructor is invoked by ordinary CI.
internal interface IRecordingArchiveIo
{
    IEnumerable<string> Names(string root);
    IDisposable Acquire(RecordingFileIdentity root);
    Stream Open(SafeFileHandle heldHandle, bool write);
    void FlushToDisk(Stream stream);
}

// Dormant explicit bounded RAM-session save/read backend, NOT streaming Recording or app activation.
// One operation, no queue/retry/delete/truncate, account-bound containment per owner15Nov decision.
[SupportedOSPlatform("windows")]
internal sealed class RecordingArchive : IAsyncDisposable
{
    internal const long MaximumRootBytes = RecordingFileSelection.MaximumRootBytes;
    internal const int MaximumEntries = 1024;
    private readonly object _gate = new();
    private readonly IRecordingFileApi _files;
    private readonly IRecordingArchiveIo _io;
    private readonly string _root;
    private readonly CancellationTokenSource _lifetime = new();
    private Task? _pending;
    private bool _disposed;

    internal RecordingArchive(IRecordingFileApi files, string root, IRecordingArchiveIo io)
    {
        ArgumentNullException.ThrowIfNull(files); ArgumentNullException.ThrowIfNull(io);
        _ = RecordingFileBoundary.ParseRoot(root); _files = files; _io = io; _root = root;
    }
    internal bool PendingDrain { get { lock (_gate) { return _pending is { IsCompleted: false }; } } }

    internal Task<RecordingSaveResult> SaveAsync(IReadOnlyList<HistoryFrame> frames, string profile, Guid recording,
        Guid consent, RecordingLossCounters losses, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(frames);
        var count = frames.Count;
        if (count is < 1 or > InMemoryHistoryBuffer.MaximumFrames || profile is not (CollectorProfile.CpuRamName or CollectorProfile.CombinedName))
        { return Task.FromResult(new RecordingSaveResult(RecordingSaveState.InvalidInput, recording, false)); }
        var snapshot = new HistoryFrame[count];
        for (var i = 0; i < snapshot.Length; i++) { snapshot[i] = frames[i]; }
        return Start(ct => Save(snapshot, profile, recording, consent, losses, ct), token);
    }

    internal Task<IReadOnlyList<RecordingInventoryItem>> ListAsync(CancellationToken token = default) => Start(ct =>
    {
        using var boundary = RecordingFileBoundary.Open(_files, _root, ct);
        using var admission = _io.Acquire(boundary.RootIdentity);
        return (IReadOnlyList<RecordingInventoryItem>)Inventory(_io, _root, boundary, ct, enforceQuota: false).AsReadOnly();
    }, token);

    internal Task<RecordingArchiveRead> ReadAsync(Guid recording, bool partial, CancellationToken token = default) => Start(ct =>
    {
        using var boundary = RecordingFileBoundary.Open(_files, _root, ct);
        using var admission = _io.Acquire(boundary.RootIdentity);
        using var lease = boundary.OpenRecovery(recording, partial, ct);
        using var content = ReadBytes(boundary, lease, ct);
        var parsed = RecordingCodec.Read(content, ct);
        return new RecordingArchiveRead(parsed.State, partial && parsed.State == RecordingReadState.VerifiedInMemory, parsed);
    }, token);

    private RecordingSaveResult Save(HistoryFrame[] frames, string profile, Guid recording, Guid consent, RecordingLossCounters losses, CancellationToken token)
    {
        var created = false; var publishing = false;
        try
        {
            token.ThrowIfCancellationRequested();
            using var encoded = new MemoryStream();
            RecordingCodec.Write(encoded, frames, profile, recording, consent, losses, token); // Closed privacy projection before file effects.
            encoded.Position = 0;
            var expected = RecordingCodec.Read(encoded, token);
            if (expected.State != RecordingReadState.VerifiedInMemory) { return new(RecordingSaveState.InvalidInput, recording, false); }
            using var boundary = RecordingFileBoundary.Open(_files, _root, token);
            using var admission = _io.Acquire(boundary.RootIdentity);
            var inventory = Inventory(_io, _root, boundary, token);
            if (inventory.Any(item => item.RecordingId == recording)) { return new(RecordingSaveState.Conflict, recording, false); }
            if (inventory.Count >= MaximumEntries) { return new(RecordingSaveState.QuotaExceeded, recording, false); }
            var used = inventory.Sum(item => item.Bytes);
            if (encoded.Length > MaximumRootBytes - used) { return new(RecordingSaveState.QuotaExceeded, recording, false); }
            token.ThrowIfCancellationRequested();
            created = true; // Creation may have effects even if post-create validation throws.
            using var lease = boundary.CreateNew(recording, token);
            if (boundary.VerifyForContent(lease, token).Length != 0) { throw new IOException("NonemptyNewPartial"); }
            using (var destination = _io.Open(lease.Handle, write: true))
            {
                if (!destination.CanRead || !destination.CanWrite || !destination.CanSeek || destination.Length != 0 || destination.Position != 0)
                { throw new IOException("RecordingStreamInvalid"); }
                for (var offset = 0; offset < encoded.Length;)
                {
                    token.ThrowIfCancellationRequested(); boundary.VerifyForContent(lease, token);
                    var count = (int)Math.Min(RecordingCodec.MaximumPayload, encoded.Length - offset);
                    destination.Write(encoded.GetBuffer(), offset, count); offset += count;
                }
                boundary.VerifyForContent(lease, token); token.ThrowIfCancellationRequested();
                _io.FlushToDisk(destination); // Successful return is required, not a power-loss guarantee.
                token.ThrowIfCancellationRequested(); destination.Position = 0;
                using var verified = CopyBounded(destination, token);
                if (!encoded.GetBuffer().AsSpan(0, (int)encoded.Length).SequenceEqual(verified.GetBuffer().AsSpan(0, (int)verified.Length)))
                { throw new IOException("RecordingReadbackMismatch"); }
                verified.Position = 0;
                var parsed = RecordingCodec.Read(verified, token);
                if (parsed.State != RecordingReadState.VerifiedInMemory || parsed.RecordingId != recording || parsed.Frames.Count != frames.Length)
                { throw new IOException("RecordingReadbackInvalid"); }
                if (boundary.VerifyForContent(lease, token).Length != encoded.Length) { throw new IOException("RecordingLengthChanged"); }
                token.ThrowIfCancellationRequested(); publishing = true;
                var published = boundary.RenamePartial(lease, token);
                if (!published.NamespaceIdentityVerified || published.CancellationObserved)
                { return new(RecordingSaveState.PublicationUncertain, recording, true); }
            }
            return new(RecordingSaveState.SavedVerified, recording, false);
        }
        catch (OperationCanceledException) { return new(publishing ? RecordingSaveState.PublicationUncertain : RecordingSaveState.Cancelled, recording, created); }
        catch (RecordingBoundaryException error) { return new(publishing ? RecordingSaveState.PublicationUncertain : RecordingSaveState.BoundaryRejected, recording, created || error.Stage == RecordingBoundaryStage.PartialCreate); }
        catch (ArgumentException) { return new(RecordingSaveState.InvalidInput, recording, created); }
        catch (InvalidDataException error) { return new(error.Message == "RecordingRootOverQuota" ? RecordingSaveState.QuotaExceeded : RecordingSaveState.InventoryUnsupported, recording, created); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { return new(publishing ? RecordingSaveState.PublicationUncertain : RecordingSaveState.IoFailure, recording, created); }
    }

    internal static List<RecordingInventoryItem> Inventory(IRecordingArchiveIo io, string root, RecordingFileBoundary boundary, CancellationToken token, bool enforceQuota = true)
    {
        var result = new List<RecordingInventoryItem>(); var ids = new HashSet<Guid>(); long total = 0;
        foreach (var name in io.Names(root))
        {
            token.ThrowIfCancellationRequested();
            if (result.Count == MaximumEntries || !RecordingFileBoundary.ValidLeaf(name)) { throw new InvalidDataException("RecordingInventoryUnsupported"); }
            var id = Guid.ParseExact(name[..32], "N"); var partial = name.EndsWith(".partial", StringComparison.Ordinal);
            if (name != RecordingFileBoundary.Leaf(id, partial) || !ids.Add(id)) { throw new InvalidDataException("RecordingInventoryAmbiguous"); }
            using var lease = boundary.OpenRecovery(id, partial, token);
            var facts = boundary.VerifyForContent(lease, token);
            total = checked(total + facts.Length);
            if (enforceQuota && total > MaximumRootBytes) { throw new InvalidDataException("RecordingRootOverQuota"); }
            result.Add(new(id, partial, facts.Length)); // Charge partial/corrupt files too; no auto-purge.
        }
        return result;
    }

    internal Task<IReadOnlyList<RecordingFileSelection>> ListSelectionsAsync(CancellationToken token = default) => Start(ct =>
    {
        using var boundary = RecordingFileBoundary.Open(_files, _root, ct);
        using var admission = _io.Acquire(boundary.RootIdentity);
        var items = Inventory(_io, _root, boundary, ct, enforceQuota: false);
        var selected = new List<RecordingFileSelection>(items.Count);
        foreach (var item in items)
        {
            using var file = boundary.OpenRecovery(item.RecordingId, item.Partial, ct);
            var facts = boundary.VerifyForContent(file, ct);
            selected.Add(new(item.RecordingId, item.Partial, facts.Length, boundary.SelectionToken(file, ct)));
        }
        return (IReadOnlyList<RecordingFileSelection>)selected.AsReadOnly();
    }, token);

    internal Task<RecordingArchiveRead> ReadSelectionAsync(RecordingFileSelection selection, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(selection);
        if (!selection.Valid) { throw new ArgumentException("RecordingSelectionInvalid"); }
        return Start(ct =>
        {
            using var boundary = RecordingFileBoundary.Open(_files, _root, ct);
            using var admission = _io.Acquire(boundary.RootIdentity);
            using var file = boundary.OpenRecovery(selection.RecordingId, selection.Partial, ct);
            if (boundary.SelectionToken(file, ct) != selection.SelectionToken) { throw new InvalidDataException("RecordingSelectionChanged"); }
            using var bytes = ReadBytes(boundary, file, ct);
            var content = RecordingCodec.Read(bytes, ct);
            if (content.RecordingId != Guid.Empty && content.RecordingId != selection.RecordingId) { return new RecordingArchiveRead(RecordingReadState.Corrupt, false, null); }
            boundary.VerifyForContent(file, ct);
            return new RecordingArchiveRead(content.State, selection.Partial && content.State == RecordingReadState.VerifiedInMemory, content);
        }, token);
    }

    internal Task<RecordingDeleteResult> DeleteAsync(RecordingFileSelection selection, Guid consent, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(selection);
        if (!selection.Valid || consent == Guid.Empty) { throw new ArgumentException("RecordingDeleteConsentInvalid"); }
        return Start(ct =>
        {
            var effectPossible = false;
            try
            {
                using var boundary = RecordingFileBoundary.Open(_files, _root, ct);
                using var admission = _io.Acquire(boundary.RootIdentity);
                using var file = boundary.OpenSelectedDelete(selection.RecordingId, selection.Partial, ct);
                if (boundary.SelectionToken(file, ct) != selection.SelectionToken) { return new(RecordingDeleteState.SelectionChanged, selection.RecordingId, false); }
                ct.ThrowIfCancellationRequested(); effectPossible = true;
                return boundary.DeleteSelected(file, selection.SelectionToken, consent, ct)
                    ? new(RecordingDeleteState.Deleted, selection.RecordingId, true)
                    : new(RecordingDeleteState.SelectionChanged, selection.RecordingId, false);
            }
            catch (OperationCanceledException) { return new RecordingDeleteResult(RecordingDeleteState.Cancelled, selection.RecordingId, effectPossible); }
            catch (RecordingBoundaryException error) { return new RecordingDeleteResult(effectPossible ? RecordingDeleteState.Uncertain : RecordingDeleteState.BoundaryRejected, selection.RecordingId, effectPossible, error.Code.ToString(), error.Stage.ToString(), error.NativeStatus); }
            catch (IOException) { return new RecordingDeleteResult(effectPossible ? RecordingDeleteState.Uncertain : RecordingDeleteState.IoFailure, selection.RecordingId, effectPossible); }
        }, token);
    }

    private MemoryStream ReadBytes(RecordingFileBoundary boundary, RecordingFileBoundary.FileLease lease, CancellationToken token)
    {
        if (boundary.VerifyForContent(lease, token).Length > RecordingCodec.MaximumBytes) { throw new InvalidDataException("RecordingReadLimit"); }
        using var source = _io.Open(lease.Handle, write: false);
        var result = CopyBounded(source, token);
        try { boundary.VerifyForContent(lease, token); return result; }
        catch { result.Dispose(); throw; }
    }

    private static MemoryStream CopyBounded(Stream source, CancellationToken token)
    {
        var result = new MemoryStream(); var buffer = new byte[RecordingCodec.MaximumPayload];
        try
        {
            while (true)
            {
                token.ThrowIfCancellationRequested(); var count = source.Read(buffer);
                if (count == 0) { result.Position = 0; return result; }
                if (count > RecordingCodec.MaximumBytes - result.Length) { throw new InvalidDataException("RecordingReadLimit"); }
                result.Write(buffer, 0, count);
            }
        }
        catch { result.Dispose(); throw; }
        finally { Array.Clear(buffer); }
    }

    private Task<T> Start<T>(Func<CancellationToken, T> action, CancellationToken token)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_pending is { IsCompleted: false }) { throw new InvalidOperationException("RecordingArchiveBusy"); }
            var linked = CancellationTokenSource.CreateLinkedTokenSource(token, _lifetime.Token);
            var task = Task.Factory.StartNew(() =>
            {
                try { return action(linked.Token); }
                finally { linked.Dispose(); }
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            _pending = task; return task;
        }
    }

    public async ValueTask DisposeAsync()
    {
        Task? pending;
        lock (_gate) { if (_disposed) { pending = _pending; } else { _disposed = true; _lifetime.Cancel(); pending = _pending; } }
        try { if (pending is not null) { await pending.ConfigureAwait(false); } }
        finally { _lifetime.Dispose(); }
    }
}

// Dormant real I/O adapter. No factory registers it or constructs a Windows file API.
[SupportedOSPlatform("windows")]
internal sealed class HandleRecordingArchiveIo : IRecordingArchiveIo
{
    public IEnumerable<string> Names(string root) => Directory.EnumerateFileSystemEntries(root, "*", SearchOption.TopDirectoryOnly).Select(Path.GetFileName)!;
    public Stream Open(SafeFileHandle heldHandle, bool write)
    {
        var borrowed = new SafeFileHandle(heldHandle.DangerousGetHandle(), ownsHandle: false);
        try { return new FileStream(borrowed, write ? FileAccess.ReadWrite : FileAccess.Read, 4096, isAsync: false); }
        catch { borrowed.Dispose(); throw; }
    }
    public void FlushToDisk(Stream stream)
    {
        if (stream is not FileStream file) { throw new ArgumentException("FileStreamRequired", nameof(stream)); }
        file.Flush(flushToDisk: true);
    }
    public IDisposable Acquire(RecordingFileIdentity root) => new RootAdmission(root);
    private sealed class RootAdmission : IDisposable
    {
        private readonly Mutex _mutex;
        internal RootAdmission(RecordingFileIdentity root)
        {
            _mutex = new Mutex(false, $"Global\\Nexalyt.Recording.{root.Volume:X16}.{root.Low:X16}.{root.High:X16}");
            try
            {
                if (!_mutex.WaitOne(0)) { throw new IOException("RecordingRootBusy"); }
            }
            catch (AbandonedMutexException) { _mutex.ReleaseMutex(); _mutex.Dispose(); throw new IOException("RecordingRootRecoveryRequired"); }
            catch { _mutex.Dispose(); throw; }
        }
        public void Dispose() { _mutex.ReleaseMutex(); _mutex.Dispose(); }
    }
}
