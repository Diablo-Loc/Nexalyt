using System.IO;
using Nexalyt.Modules.Telemetry;
namespace Nexalyt.Desktop;

// Explicit selected-file export/import, reusing the existing validated/private-projected recording codec.
internal static class SystemRecordingTransfer
{
    internal static byte[] Encode(IReadOnlyList<HistoryFrame> frames, string profile)
    {
        return RecordingTransferCodec.Encode(frames, profile);
    }
    internal static void WriteNew(string path, byte[] bytes)
    {
        ValidatePath(path);
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        file.Write(bytes); file.Flush(true); file.Position = 0;
        if (RecordingTransferCodec.Read(file).State != RecordingReadState.VerifiedInMemory)
        { throw new InvalidDataException("RecordingExportVerificationFailed"); }
    }
    internal static RecordingPlayback Read(string path)
    {
        ValidatePath(path);
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length > RecordingTransferCodec.MaximumBytes) { throw new InvalidDataException("RecordingImportLimit"); }
        var result = RecordingTransferCodec.Read(file);
        if (result.State != RecordingReadState.VerifiedInMemory || result.Frames.Count == 0)
        { throw new InvalidDataException("RecordingNotVerified"); }
        return result;
    }
    private static void ValidatePath(string path)
    {
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
            !Path.GetExtension(path).Equals(".nxlrec", StringComparison.OrdinalIgnoreCase))
        { throw new ArgumentException("RecordingPathInvalid", nameof(path)); }
        LiveChartPreferences.RejectRedirectedPath(path);
    }
}
