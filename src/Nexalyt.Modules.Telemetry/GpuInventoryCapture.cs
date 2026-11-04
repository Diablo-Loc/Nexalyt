using System.Globalization;
using Nexalyt.Contracts;
using Nexalyt.Domain;

namespace Nexalyt.Modules.Telemetry;

public readonly record struct DisplayAdapterRead(bool Succeeded, string? Description, uint StateFlags);
public interface IDisplayAdapterReader
{
    DisplayAdapterRead Read(uint index);
}

// Actual native reader is NOT implemented/registered yet. Run only inside owned-worker containment after approval.
public static class GpuInventoryCapture
{
    public static GpuInventorySnapshot Read(IDisplayAdapterReader reader, TimeProvider time, Guid sessionId, string providerId, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(reader); ArgumentNullException.ThrowIfNull(time);
        token.ThrowIfCancellationRequested();
        var frequency = time.TimestampFrequency; var started = time.GetTimestamp();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frequency); ArgumentOutOfRangeException.ThrowIfNegative(started);
        var adapters = new List<GpuAdapterInfo>(GpuInventorySnapshot.MaximumAdapters);
        var truncated = false;
        try
        {
            // Eight entries plus ONE bounded probe; zero return may mean end OR failure, never proof of no GPU.
            for (uint index = 0; index <= GpuInventorySnapshot.MaximumAdapters; index++)
            {
                token.ThrowIfCancellationRequested();
                var value = reader.Read(index);
                token.ThrowIfCancellationRequested();
                if (!value.Succeeded) { break; }
                if (index == GpuInventorySnapshot.MaximumAdapters) { truncated = true; break; }
                var name = value.Description;
                if (string.IsNullOrWhiteSpace(name) || name.Length > 128 || name.Any(character => char.IsControl(character) ||
                    char.IsSurrogate(character) || char.GetUnicodeCategory(character) == UnicodeCategory.Format)) { name = "Unnamed display adapter"; }
                adapters.Add(new("adapter-" + index.ToString(CultureInfo.InvariantCulture), name.Trim(),
                    (value.StateFlags & 1) != 0, (value.StateFlags & 4) != 0, (value.StateFlags & 8) != 0));
            }
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or UnauthorizedAccessException)
        { adapters.Clear(); truncated = false; } // No partial inventory/raw error/fabricated absence after a known failure.
        token.ThrowIfCancellationRequested();
        var completed = time.GetTimestamp();
        if (frequency != time.TimestampFrequency) { throw new InvalidOperationException("GpuInventoryClockChanged"); }
        return new(sessionId, providerId, started, completed, frequency, time.GetUtcNow(),
            adapters.Count == 0 ? MeasurementQuality.Unavailable : MeasurementQuality.Measured, truncated, adapters);
    }
}
