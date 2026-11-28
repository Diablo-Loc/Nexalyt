using System.Text.Json;

namespace Nexalyt.Desktop;

internal sealed record PortableSensorValue(string Device, string Hardware, string Kind, string Name, string Id, double? Value);
internal sealed record PortableSensorFrame(long Sequence, long SourceQpc, long CpuMs, long PrivateBytes, bool Elevated, string Status, PortableSensorValue[] Sensors);
internal static class PortableSensorProtocol
{
    internal const int MaximumBytes = 96 * 1024;
    internal static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = false, UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow };
    internal static bool IsValid(PortableSensorFrame frame, long sequence, long previousQpc, long previousCpuMs, long now) =>
        frame.Sequence == sequence && frame.SourceQpc > previousQpc && frame.SourceQpc <= now && frame.CpuMs >= previousCpuMs &&
        frame.PrivateBytes is > 0 and <= 192 * 1024 * 1024 && frame.Status is "Ready" or "Partial" &&
        frame.Sensors is { Length: <= 256 } && frame.Sensors.All(s =>
            s is not null && s.Device is { Length: > 0 and <= 100 } && s.Hardware is { Length: > 0 and <= 160 } &&
            s.Name is { Length: > 0 and <= 100 } && s.Id is { Length: > 0 and <= 200 } &&
            s.Kind is "Temperature" or "Clock" or "Power" or "Voltage" or "Fan" or "Load" &&
            (s.Value is null || double.IsFinite(s.Value.Value) && s.Value.Value >= (s.Kind == "Temperature" ? -50 : 0) &&
                s.Value.Value <= (s.Kind switch { "Temperature" => 150, "Load" => 100, "Voltage" => 100, "Power" => 3000, _ => 100000 }))) &&
        frame.Sensors.Select(s => s.Id).Distinct(StringComparer.Ordinal).Count() == frame.Sensors.Length;
}
