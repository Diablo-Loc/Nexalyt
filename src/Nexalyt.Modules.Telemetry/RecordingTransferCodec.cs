using System.IO;
namespace Nexalyt.Modules.Telemetry;

// Selected-file transfer facade over the existing codec. No filesystem/native source or second schema.
public static class RecordingTransferCodec
{
    public const int MaximumBytes = RecordingCodec.MaximumBytes;
    public static byte[] Encode(IReadOnlyList<HistoryFrame> frames, string profile)
    {
        ArgumentNullException.ThrowIfNull(frames);
        if (frames.Count is < 1 or > InMemoryHistoryBuffer.MaximumFrames) { throw new ArgumentException("RecordingInputLimit", nameof(frames)); }
        using var stream = new MemoryStream();
        var losses = new RecordingLossCounters(frames[^1].Observations[0].DiscardedReadCount, 0, 0);
        RecordingCodec.Write(stream, frames, profile, Guid.NewGuid(), Guid.NewGuid(), losses);
        stream.Position = 0; var verified = RecordingCodec.Read(stream);
        if (verified.State != RecordingReadState.VerifiedInMemory || verified.Frames.Count != frames.Count)
        { throw new InvalidDataException("RecordingExportVerificationFailed"); }
        return stream.ToArray();
    }
    public static RecordingPlayback Read(Stream source)
    {
        var result = RecordingCodec.Read(source);
        if (result.State != RecordingReadState.VerifiedInMemory || result.Frames.Count == 0)
        { throw new InvalidDataException("RecordingNotVerified"); }
        return new(result.RecordingId, result.State, result.Frames, result.Losses, false);
    }
}
