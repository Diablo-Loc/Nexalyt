using System.Globalization;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Desktop;

// Immutable frame payload; export state is UI metadata. frame objects are shared,not duplicated or written to disk.
public sealed class RamRecordingSession
{
    internal RamRecordingSession(int number, IReadOnlyList<HistoryFrame> frames, int bytes,
        int measured, int synthetic, int missing, bool gap, string outcome)
    {
        Frames = Array.AsReadOnly(frames.ToArray()); PayloadBytes = bytes;
        Measured = measured; Synthetic = synthetic; Missing = missing; Gap = gap; Outcome = outcome;
        Label = $"System session {number} — {frames.Count} snapshots (memory copy)";
        var first = frames[0];
        var start = first.Observations[0].Measurement.TimestampUtc;
        var seconds = (frames[^1].CaptureCompleted - first.CaptureStarted) / (double)first.Observations[0].TimestampFrequency;
        var duration = seconds is >= 0 and < 3600
            ? TimeSpan.FromSeconds(seconds).ToString(@"mm\:ss", CultureInfo.InvariantCulture) : "—";
        Title = $"Phiên {number:00} · {start.ToLocalTime():HH:mm}";
        Summary = string.Create(CultureInfo.InvariantCulture, $"RAM · {duration} · {bytes / 1024d:0.#} KiB");
    }
    public bool HasExportedCopy { get; internal set; }
    public string Label { get; }
    public string Title { get; }
    public string Summary { get; }
    public int FrameCount => Frames.Count;
    public int PayloadBytes { get; }
    internal IReadOnlyList<HistoryFrame> Frames { get; }
    internal int Measured { get; }
    internal int Synthetic { get; }
    internal int Missing { get; }
    internal bool Gap { get; }
    internal string Outcome { get; }
}
