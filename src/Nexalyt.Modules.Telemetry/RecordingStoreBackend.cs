using System.Runtime.Versioning;

namespace Nexalyt.Modules.Telemetry;

// Child-only static backend. Only the approved host role can supply real adapters;ordinary tests inject RAM.
[SupportedOSPlatform("windows")]
internal sealed class RecordingStoreBackend : IDisposable
{
    private readonly IRecordingFileApi _files;
    private readonly IRecordingArchiveIo _io;
    private readonly string _root;
    private readonly RecordingArchive _archive;
    private RecordingWriter? _writer;
    private Guid _recording, _session;
    private long _frequency;
    private string? _profile;
    private IReadOnlyList<RecordingFileSelection>? _listing;
    private int _listOffset, _readOffset;
    private RecordingArchiveRead? _reading;
    internal RecordingStoreBackend(IRecordingFileApi files, IRecordingArchiveIo io, string root)
    { _files = files; _io = io; _root = root; _archive = new(files, root, io); }

    internal RecordingProtocol.Reply Execute(RecordingProtocol.Command command)
    {
        RecordingProtocol.Validate(command);
        var reply = new RecordingProtocol.Reply(1, command.RequestId);
        try
        {
            if (_writer is not null && command.Op is not (RecordingProtocol.Operation.Append or RecordingProtocol.Operation.Finish))
            { throw new InvalidOperationException("StorageBusy"); }
            switch (command.Op)
            {
                case RecordingProtocol.Operation.Begin:
                    if (_writer is not null || _reading is not null || _listing is not null) { throw new InvalidOperationException("StorageBusy"); }
                    _recording = command.RecordingId; _session = command.SessionId; _frequency = command.Frequency; _profile = command.Profile;
                    var source = RecordingCodec.DecodeFrame(command.Frame!, _profile!, _session, _frequency);
                    _writer = new(_files, _io, _root, _profile!, source, _recording, command.Consent);
                    if (!_writer.Ready.GetAwaiter().GetResult())
                    {
                        var failure = _writer.Completion.GetAwaiter().GetResult();
                        return reply with
                        {
                            Error = failure.BoundaryCode is not null ? RecordingStoreError.BoundaryRejected :
                            failure.Reason == "RecordingQuotaExceeded" ? RecordingStoreError.QuotaExceeded : RecordingStoreError.OperationFailed,
                            BoundaryCode = failure.BoundaryCode,
                            BoundaryStage = failure.BoundaryStage,
                            NativeStatus = failure.NativeStatus
                        };
                    }
                    return reply with { WriterState = RecordingWriterState.Recording };
                case RecordingProtocol.Operation.Append:
                    if (_writer is null || command.RecordingId != _recording) { throw new InvalidOperationException("StorageNotRecording"); }
                    var frame = RecordingCodec.DecodeFrame(command.Frame!, _profile!, _session, _frequency);
                    _writer.SetExternalLosses(command.Losses!);
                    var accepted = _writer.TryAppend(frame);
                    if (accepted is not (RecordingAdmission.Accepted or RecordingAdmission.Duplicate)) { return reply with { Error = RecordingStoreError.CommitUnconfirmed }; }
                    while (_writer.LastAcknowledgedSequence != frame.Sequence)
                    {
                        if (_writer.Completion.IsCompleted) { return reply with { Error = RecordingStoreError.CommitUnconfirmed }; }
                        Thread.Sleep(5); // Child watchdog/parent deadline enforce the fixed flush budget.
                    }
                    return reply with { Acknowledged = frame.Sequence };
                case RecordingProtocol.Operation.Finish:
                    if (_writer is null || command.RecordingId != _recording) { throw new InvalidOperationException("StorageNotRecording"); }
                    _writer.SetExternalLosses(command.Losses!);
                    var result = _writer.StopAsync().GetAwaiter().GetResult();
                    _writer.DisposeAsync().AsTask().GetAwaiter().GetResult(); _writer = null;
                    return reply with
                    {
                        WriterState = result.State,
                        Acknowledged = result.LastAcknowledgedSequence,
                        Committed = result.CommittedFrames,
                        Error = result.State == RecordingWriterState.SavedVerified ? RecordingStoreError.None : RecordingStoreError.CommitUnconfirmed,
                        BoundaryCode = result.BoundaryCode,
                        BoundaryStage = result.BoundaryStage,
                        NativeStatus = result.NativeStatus
                    };
                case RecordingProtocol.Operation.List:
                    if (_reading is not null || _listing is not null) { throw new InvalidOperationException("StorageBusy"); }
                    _listing = _archive.ListSelectionsAsync().GetAwaiter().GetResult(); _listOffset = 0;
                    return ListPage(reply);
                case RecordingProtocol.Operation.ListNext:
                    if (_listing is null) { throw new InvalidOperationException("StorageNotListing"); }
                    return ListPage(reply);
                case RecordingProtocol.Operation.Open:
                    if (_reading is not null || _listing is not null) { throw new InvalidOperationException("StorageBusy"); }
                    _reading = _archive.ReadSelectionAsync(command.Selected!).GetAwaiter().GetResult(); _readOffset = 0;
                    var content = _reading.Content;
                    var first = content is { Frames.Count: > 0 } ? content.Frames[0].Observations[0] : null;
                    var header = reply with
                    {
                        ReadState = _reading.State,
                        RecordingId = command.Selected!.RecordingId,
                        FrameCount = content?.Frames.Count ?? 0,
                        Profile = content?.Profile,
                        SessionId = first?.SessionId ?? Guid.Empty,
                        Frequency = first?.TimestampFrequency ?? 0,
                        Losses = content?.Losses,
                        SealedUnpublished = _reading.SealedUnpublished
                    };
                    if (header.FrameCount == 0) { _reading = null; }
                    return header;
                case RecordingProtocol.Operation.ReadNext:
                    if (_reading?.Content is not { } reading || _readOffset >= reading.Frames.Count) { throw new InvalidOperationException("StorageNotReading"); }
                    RecordingCodec.Project(reading.Profile!, reading.Frames[_readOffset++], out var payload);
                    var more = _readOffset < reading.Frames.Count;
                    if (!more) { _reading = null; }
                    return reply with { Frame = payload, More = more };
                case RecordingProtocol.Operation.Delete:
                    if (_reading is not null || _listing is not null) { throw new InvalidOperationException("StorageBusy"); }
                    var deletion = _archive.DeleteAsync(command.Selected!, command.Consent).GetAwaiter().GetResult();
                    return reply with
                    {
                        DeleteState = deletion.State,
                        RecordingId = deletion.RecordingId,
                        BoundaryCode = Enum.TryParse<RecordingBoundaryCode>(deletion.BoundaryCode, out var deleteCode) ? deleteCode : null,
                        BoundaryStage = Enum.TryParse<RecordingBoundaryStage>(deletion.BoundaryStage, out var deleteStage) ? deleteStage : null,
                        NativeStatus = deletion.NativeStatus
                    };
                default: throw new InvalidDataException("StorageProtocolInvalid");
            }
        }
        catch (RecordingBoundaryException error) { return reply with { Error = RecordingStoreError.BoundaryRejected, BoundaryCode = error.Code, BoundaryStage = error.Stage, NativeStatus = error.NativeStatus }; }
        catch (InvalidDataException error) { return reply with { Error = error.Message == "RecordingSelectionChanged" ? RecordingStoreError.SelectionChanged : RecordingStoreError.OperationFailed }; }
        catch (Exception error) when (error is not OutOfMemoryException) { return reply with { Error = RecordingStoreError.OperationFailed }; }
    }
    private RecordingProtocol.Reply ListPage(RecordingProtocol.Reply reply)
    {
        var items = _listing!.Skip(_listOffset).Take(RecordingProtocol.PageSize).ToArray(); _listOffset += items.Length;
        var more = _listOffset < _listing!.Count; if (!more) { _listing = null; }
        return reply with { Items = items, More = more };
    }
    public void Dispose()
    {
        _listing = null; _reading = null;
        try { _writer?.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
        finally { _archive.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
    }
}
