namespace Nexalyt.Modules.Telemetry;

// Ephemeral UI/IPC selection,not persisted telemetry or authority by filename alone.
public sealed record RecordingFileSelection(Guid RecordingId, bool Partial, long Bytes, string SelectionToken)
{
    internal const long MaximumRootBytes = 500L * 1024 * 1024;
    internal bool Valid => RecordingId != Guid.Empty && Bytes is >= 0 and <= MaximumRootBytes &&
        SelectionToken is { Length: 64 } && SelectionToken.All(char.IsAsciiHexDigit);
    [System.Text.Json.Serialization.JsonIgnore]
    public string Label => $"{RecordingId:N} — {Bytes:N0} bytes" + (Partial ? " — incomplete/unpublished" : " — validation required");
}
public enum RecordingDeleteState { Deleted, Cancelled, SelectionChanged, BoundaryRejected, IoFailure, Uncertain }
public sealed record RecordingDeleteResult(RecordingDeleteState State, Guid RecordingId, bool EffectMayHaveOccurred,
    string? BoundaryCode = null, string? BoundaryStage = null, uint? NativeStatus = null);

public enum RecordingFileState { Inactive, Starting, Recording, Stopping, SavedVerified, Failed }
public enum RecordingStoreError { None, OperationFailed, BoundaryRejected, SelectionChanged, QuotaExceeded, CommitUnconfirmed, InvalidOperation, TimedOut, Cancelled, CleanupUnconfirmed, ProtocolInvalid }
public sealed record RecordingFileStatus(RecordingFileState State, Guid RecordingId, int AcceptedFrames, int CommittedFrames,
    long? LastAcknowledgedSequence, long QueueLost, int UnacknowledgedFrames, bool CleanupPending, RecordingStoreError Error, string? BoundaryCode = null, string? BoundaryStage = null, uint? NativeStatus = null);
public sealed record RecordingPlayback(Guid RecordingId, RecordingReadState State, IReadOnlyList<HistoryFrame> Frames,
    RecordingLossCounters? Losses, bool SealedUnpublished);

// Single concrete store boundary for MVVM injection;the default application supplies none.
public interface IRecordingSessionStore : IAsyncDisposable
{
    RecordingFileStatus Status { get; }
    void Retire();
    void AbortCapture(Guid recordingId);
    Task BeginAsync(HistoryFrame source, string profile, Guid consent, CancellationToken token = default);
    RecordingAdmission TryAppend(HistoryFrame frame);
    Task FinishAsync(CancellationToken token = default);
    Task<IReadOnlyList<RecordingFileSelection>> ListAsync(CancellationToken token = default);
    Task<RecordingPlayback> OpenAsync(RecordingFileSelection selected, CancellationToken token = default);
    Task<RecordingDeleteResult> DeleteAsync(RecordingFileSelection selected, Guid consent, CancellationToken token = default);
}
