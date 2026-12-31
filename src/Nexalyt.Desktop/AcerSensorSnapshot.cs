using System.IO;

namespace Nexalyt.Desktop;

// Only the dedicated, verified sensor host accesses the board. The desktop validates
// the exact firmware channels and all three DTS registers before publishing anything.
internal static class AcerSensorSnapshot
{
    internal sealed record Packet(long Sequence, long SourceQpc, long CpuMs, long PrivateBytes, Reply? Sample);
    internal static bool ValidPacket(Packet packet, long sequence, long previous, long cpu, long now) =>
        packet.Sequence == sequence && packet.SourceQpc > previous && packet.SourceQpc <= now &&
        packet.CpuMs >= cpu && packet.PrivateBytes is > 0 and <= 96 * 1024 * 1024;

    internal sealed record Row(string Kind, string? Status, int? Value);
    internal sealed record Reply(string Status, Row[] Rows, string? PchStatus = null, uint[]? PchRaw = null);
    internal sealed record Snapshot(DateTimeOffset Captured, int? ExternalTemperature, int? CpuFan, int? GpuFan,
        int? PchTemperature, string PchStatus);

    internal static Snapshot Validate(Reply reply)
    {
        if (reply.Status != "Complete" || reply.Rows is not { Length: 4 } ||
            reply.Rows[0] is not { Kind: "Capabilities", Status: null, Value: >= 0 and <= 65535 })
        { throw new IOException("AcerReplyRejected"); }
        var mask = reply.Rows[0].Value!.Value;
        var pchTemperature = reply.PchStatus == "Read" ? DecodePch(reply.PchRaw) : null;
        var pchStatus = pchTemperature.HasValue ? "Measured" : reply.PchStatus switch
        {
            "Missing" or "Unverified" or "Unavailable" => reply.PchStatus,
            _ => "Invalid",
        };
        return new(DateTimeOffset.UtcNow, Read(1, "ExternalTemperature2", 3, 1, 150), Read(2, "CpuFan", 2, 0, 50_000),
            Read(3, "GpuFan", 6, 0, 50_000), pchTemperature, pchStatus);

        int? Read(int index, string kind, int id, int min, int max)
        {
            var row = reply.Rows[index];
            var supported = (mask & (1 << (id - 1))) != 0;
            if (row?.Kind == kind)
            {
                if (supported && row is { Status: "Unavailable", Value: null }) { return null; }
                if (supported && row.Status == "Measured" && row.Value is { } value && value >= min && value <= max) { return value; }
                if (!supported && row.Status == "Unsupported" && row.Value is null) { return null; }
            }
            throw new IOException("AcerReadingRejected");
        }
    }

    private static int? DecodePch(uint[]? samples)
    {
        if (samples is not { Length: 3 }) { return null; }
        int latest = 0;
        foreach (var raw in samples)
        {
            if (raw == uint.MaxValue || (raw & 0x200) == 0) { return null; }
            var value = (int)(raw & 0x1FF);
            if (value >= 0x100) { value -= 0x200; }
            if (value is < -10 or > 127) { return null; }
            latest = value;
        }
        return latest;
    }
}

