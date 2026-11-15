using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Desktop;

// Immutable UI-owned recording; frame objects are shared,not duplicated or written to disk.
public sealed class RamRecordingSession
{
    internal RamRecordingSession(int number, IReadOnlyList<HistoryFrame> frames, int bytes,
        int measured, int synthetic, int missing, bool gap, string outcome)
    {
        Frames = Array.AsReadOnly(frames.ToArray()); PayloadBytes = bytes;
        Measured = measured; Synthetic = synthetic; Missing = missing; Gap = gap; Outcome = outcome;
        Label = $"RAM session {number} — {frames.Count} snapshots (not saved)";
    }
    public string Label { get; }
    public int FrameCount => Frames.Count;
    public int PayloadBytes { get; }
    internal IReadOnlyList<HistoryFrame> Frames { get; }
    internal int Measured { get; }
    internal int Synthetic { get; }
    internal int Missing { get; }
    internal bool Gap { get; }
    internal string Outcome { get; }
}
