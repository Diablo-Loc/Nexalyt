using System.Text.Json;

namespace Nexalyt.Desktop;

internal sealed record PortableSensorValue(string Device, string Hardware, string Kind, string Name, string Id, double? Value)
{
    public string? RawId { get; init; }
    public string? Reason { get; init; }
}
internal sealed record PortableSensorFrame(long Sequence, long SourceQpc, long CpuMs, long PrivateBytes, bool Elevated, string Status, PortableSensorValue[] Sensors)
{
    public string? MemoryStatus { get; init; }
    public string[]? FailedGroups { get; init; }
}
internal static class PortableSensorProtocol
{
    internal const int MaximumBytes = 96 * 1024;
    internal static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = false, UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow };
    internal static PortableSensorValue[] Normalize(IReadOnlyList<PortableSensorValue> source, out bool partial)
    {
        partial = false;
        var result = new List<PortableSensorValue>();
        foreach (var group in source.GroupBy(s => (s.Device, s.Id, s.Kind, s.Name)))
        {
            var entries = group.ToArray();
            var sensor = entries[0];
            if (entries.Length > 1) { partial = true; }
            // Conflicting values with the same identity are ambiguous: never pick one or average them.
            if (entries.Select(s => s.Value).Distinct().Count() != 1) { partial = true; continue; }
            if (sensor.Device.Length is 0 or > 512 || sensor.Hardware.Length is 0 or > 160 || sensor.Name.Length is 0 or > 100 || sensor.Id.Length is 0 or > 768 || Unit(sensor.Kind) is null)
            { partial = true; continue; }
            var key = JsonSerializer.Serialize(new[] { sensor.Device, sensor.Id, sensor.Kind, sensor.Name }, Json);
            var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key)));
            var value = ValidValue(sensor.Kind, sensor.Value) ? sensor.Value : null;
            partial |= value is null && sensor.Value is not null;
            // An observed GPU package-power spike cannot be certified against a generic 3000W envelope.
            // The original NVML source already checks the actual board limit; this extra source has no such reference.
            var powerWithoutReference = sensor.Device.StartsWith("/gpu-", StringComparison.Ordinal) && sensor.Kind == "Power";
            if (powerWithoutReference) { value = null; partial = true; }
            // Intel/D3D identifiers may contain a full PnP interface path. Keep their exact
            // identity without rejecting the entire device or exposing a truncated alias.
            var device = sensor.Device.Length <= 100 ? sensor.Device : CanonicalDevice(sensor.Device);
            result.Add(sensor with { Device = device, Id = "lhm:" + digest, RawId = sensor.Id.Length <= 200 ? sensor.Id : null, Value = value,
                Reason = powerWithoutReference ? "GpuPowerReferenceUnavailable" : sensor.Value is null ? "SourceValueUnavailable"
                    : value is null ? "SourceValueRejected" : null });
        }
        // Round-robin devices so a many-core CPU cannot fill the packet before GPU/board/storage.
        var devices = result.GroupBy(s => s.Device).Select(g => g.OrderBy(s => s.Kind is "Temperature" or "Power" ? 0 : 1).ToArray()).ToArray();
        var selected = new List<PortableSensorValue>(256);
        for (var index = 0; selected.Count < 256 && devices.Any(device => index < device.Length); index++)
        {
            foreach (var device in devices)
            { if (index < device.Length && selected.Count < 256) { selected.Add(device[index]); } }
        }
        partial |= selected.Count != result.Count;
        return selected.ToArray();
    }
    private static string CanonicalDevice(string device)
    {
        var separator = device.IndexOf('/', 1);
        var prefix = separator is > 1 and <= 30 ? device[..separator] : "/device";
        return prefix + "/" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(device)));
    }
    internal static bool ValidGroups(string[]? groups) => groups is null || groups.Length <= 6 && groups.Distinct(StringComparer.Ordinal).Count() == groups.Length &&
        groups.All(group => group is "Cpu" or "Gpu" or "Memory" or "Motherboard" or "Storage" or "Battery");
    internal static string? Unit(string kind) => kind switch
    {
        "Temperature" => "°C", "Clock" => "MHz", "Power" => "W", "Voltage" => "V", "Current" => "A", "Fan" => "RPM",
        "Load" or "Level" or "Humidity" => "%", "Frequency" => "Hz", "Flow" => "L/h", "Factor" => "",
        "Data" => "GiB", "SmallData" => "MiB", "Throughput" => "B/s", "TimeSpan" => "s", "Timing" => "ns", "Energy" => "mWh",
        "Noise" => "dBA", "Conductivity" => "µS/cm", _ => null,
    };
    internal static bool ValidValue(string kind, double? value) => Unit(kind) is not null &&
        (value is null || double.IsFinite(value.Value) && value.Value >= (kind switch { "Temperature" => -50, "Voltage" => -100, "Current" => -1000, "Power" => -3000, _ => 0 }) &&
            value.Value <= (kind switch { "Temperature" => 150, "Load" or "Level" or "Humidity" => 100, "Voltage" => 100,
                "Power" => 3000, "Current" => 1000, "Clock" or "Fan" or "Noise" => 100000, _ => 1e18 }));
    internal static string Failure(PortableSensorFrame frame, long sequence, long previousQpc, long previousCpuMs, long now)
    {
        if (frame.Sequence != sequence) { return "Sequence"; }
        if (frame.SourceQpc <= previousQpc || frame.SourceQpc > now) { return "Timestamp"; }
        if (frame.CpuMs < previousCpuMs) { return "CpuTime"; }
        if (frame.PrivateBytes is <= 0 or > 192 * 1024 * 1024) { return "Memory"; }
        if (frame.Sensors is null || frame.Sensors.Length > 256) { return "Count"; }
        if (frame.Sensors.Any(s => s is null)) { return "NullSensor"; }
        if (frame.Sensors.Select(s => s.Id).Distinct(StringComparer.Ordinal).Count() != frame.Sensors.Length) { return "DuplicateIdentity"; }
        return "SensorValueOrIdentity";
    }
    internal static bool IsValid(PortableSensorFrame frame, long sequence, long previousQpc, long previousCpuMs, long now) =>
        frame.Sequence == sequence && frame.SourceQpc > previousQpc && frame.SourceQpc <= now && frame.CpuMs >= previousCpuMs &&
        frame.PrivateBytes is > 0 and <= 192 * 1024 * 1024 && frame.Status is "Starting" or "Ready" or "Partial" &&
        (frame.Status != "Starting" || frame.Sensors is { Length: 0 }) && ValidGroups(frame.FailedGroups) &&
        frame.MemoryStatus is null or "Starting" or "ReadingsAvailable" or "ModulesWithoutTemperature" or "NoModulesDetected" or "BusUnavailable" or "PermissionRequired" &&
        frame.Sensors is { Length: <= 256 } && frame.Sensors.All(s =>
            s is not null && s.Device is { Length: > 0 and <= 100 } && s.Hardware is { Length: > 0 and <= 160 } &&
            s.Name is { Length: > 0 and <= 100 } && s.Id is { Length: > 0 and <= 200 } &&
            (s.RawId is null || s.RawId.Length <= 200) &&
            s.Reason is null or "GpuPowerReferenceUnavailable" or "SourceValueUnavailable" or "SourceValueRejected" &&
            ValidValue(s.Kind, s.Value)) &&
        frame.Sensors.Select(s => s.Id).Distinct(StringComparer.Ordinal).Count() == frame.Sensors.Length;
}
