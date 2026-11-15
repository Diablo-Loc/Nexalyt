using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nexalyt.Modules.Telemetry;

// Private inherited stdio only. No paths,commands,code or arbitrary destinations in messages.
internal static class RecordingProtocol
{
    internal const string Provider = "nexalyt/recording-worker/v1";
    internal const string RootEnvironment = "NEXALYT_RECORDING_ROOT";
    internal const int MaximumCommands = 1024, PageSize = 64;
    internal enum Operation { Begin, Append, Finish, List, ListNext, Open, ReadNext, Delete, Close }
    internal sealed record Command(int Version, Guid RequestId, Operation Op, Guid RecordingId = default, Guid Consent = default,
        string? Profile = null, Guid SessionId = default, long Frequency = 0, byte[]? Frame = null, RecordingFileSelection? Selected = null, RecordingLossCounters? Losses = null);
    internal sealed record Reply(int Version, Guid RequestId, RecordingStoreError Error = RecordingStoreError.None,
        long? Acknowledged = null, int Committed = 0, RecordingWriterState WriterState = RecordingWriterState.Starting,
        RecordingFileSelection[]? Items = null, bool More = false, RecordingReadState ReadState = RecordingReadState.Incomplete,
        Guid RecordingId = default, int FrameCount = 0, string? Profile = null, Guid SessionId = default, long Frequency = 0,
        byte[]? Frame = null, RecordingLossCounters? Losses = null, bool SealedUnpublished = false, RecordingDeleteState DeleteState = RecordingDeleteState.Uncertain,
        RecordingBoundaryCode? BoundaryCode = null, RecordingBoundaryStage? BoundaryStage = null, uint? NativeStatus = null);
    private static readonly JsonSerializerOptions Options = new()
    {
        MaxDepth = 16,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
    };
    internal static Command ReadCommand(Stream input) => Decode<Command>(CollectorProtocol.Read(input, CollectorProtocol.MaximumMessageBytes));
    internal static async Task<Reply> ReadReplyAsync(Stream input, CancellationToken token) =>
        Decode<Reply>(await CollectorProtocol.ReadAsync(input, CollectorProtocol.MaximumMessageBytes, token).ConfigureAwait(false));
    internal static Task WriteCommandAsync(Stream output, Command command, CancellationToken token) =>
        CollectorProtocol.WriteAsync(output, Encode(command), CollectorProtocol.MaximumMessageBytes, token);
    internal static Task WriteReplyAsync(Stream output, Reply reply, CancellationToken token) =>
        CollectorProtocol.WriteAsync(output, Encode(reply), CollectorProtocol.MaximumMessageBytes, token);
    internal static byte[] Encode<T>(T value)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, Options);
        if (bytes.Length > CollectorProtocol.MaximumMessageBytes) { throw new InvalidDataException("StorageMessageLimit"); }
        return bytes;
    }
    private static T Decode<T>(byte[] bytes)
    {
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 });
        CollectorProtocol.RejectDuplicateProperties(document.RootElement);
        return JsonSerializer.Deserialize<T>(bytes, Options) ?? throw new InvalidDataException("StorageProtocolInvalid");
    }
    internal static void Validate(Command value)
    {
        if (value.Version != 1 || value.RequestId == Guid.Empty || !Enum.IsDefined(value.Op) || value.Frame is { Length: > RecordingCodec.MaximumPayload } ||
            value.Frame is { Length: 0 } || value.Selected is { Valid: false }) { throw new InvalidDataException("StorageProtocolInvalid"); }
        var record = value.RecordingId != Guid.Empty; var consent = value.Consent != Guid.Empty;
        var source = value.Profile is not null || value.SessionId != Guid.Empty || value.Frequency != 0;
        var loss = value.Losses is { ValidationRejected: >= 0, QueueLost: >= 0, Uncommitted: 0 };
        if (value.Op is not (Operation.Append or Operation.Finish) && value.Losses is not null) { throw new InvalidDataException("StorageProtocolInvalid"); }
        var good = value.Op switch
        {
            Operation.Begin => record && consent && value.Profile is CollectorProfile.CpuRamName or CollectorProfile.CombinedName &&
                value.SessionId != Guid.Empty && value.Frequency > 0 && value.Frame is not null && value.Selected is null,
            Operation.Append => loss && record && !consent && !source && value.Frame is not null && value.Selected is null,
            Operation.Finish => loss && record && !consent && !source && value.Frame is null && value.Selected is null,
            Operation.Open => !record && !consent && !source && value.Frame is null && value.Selected is not null,
            Operation.Delete => !record && consent && !source && value.Frame is null && value.Selected is not null,
            _ => !record && !consent && !source && value.Frame is null && value.Selected is null,
        };
        if (!good) { throw new InvalidDataException("StorageProtocolInvalid"); }
    }
    internal static TimeSpan Budget(Operation op) => op is Operation.Begin ? TimeSpan.FromSeconds(10)
        : op is Operation.Append or Operation.ReadNext ? TimeSpan.FromSeconds(2) : TimeSpan.FromSeconds(5);
}
