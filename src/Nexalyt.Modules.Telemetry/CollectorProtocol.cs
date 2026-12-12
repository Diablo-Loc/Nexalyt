using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;
using Nexalyt.Contracts;

namespace Nexalyt.Modules.Telemetry;

// Private inherited stdio only. Not an import/recording format or a general command channel.
public static class CollectorProtocol
{
    public const int Version = 1;
    public const int MaximumMessageBytes = 128 * 1024;
    private static readonly JsonSerializerOptions Options = new()
    {
        MaxDepth = 16,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
    };

    // Resolve the fixed managed contract graph during bootstrap, before the first
    // measurement deadline. No provider/read/measurement, synthetic frame or extra timer.
    private static readonly Lazy<int> PreparedContracts = new(() =>
    {
        Options.MakeReadOnly(populateMissingResolver: true);
        var queue = new Queue<Type>([typeof(Startup), typeof(Request), typeof(Reply)]);
        var seen = new HashSet<Type>();
        while (queue.TryDequeue(out var type))
        {
            if (!seen.Add(type)) { continue; }
            if (seen.Count > 128) { throw new InvalidDataException("CollectorContractGraphLimit"); }
            var contract = Options.GetTypeInfo(type);
            foreach (var property in contract.Properties) { queue.Enqueue(property.PropertyType); }
            if (type.GetElementType() is { } element) { queue.Enqueue(element); }
            foreach (var argument in type.GenericTypeArguments) { queue.Enqueue(argument); }
        }
        return seen.Count;
    });
    internal static int PrepareContracts() => PreparedContracts.Value;

    public sealed record Request(int Version, Guid RequestId, string ProviderId);
    public sealed record Reply(int Version, Guid RequestId, MetricObservation[] Observations,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GpuInventorySnapshot? GpuInventory = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PerformanceCounterSnapshot? PerformanceCounters = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StorageHealthSnapshot? StorageHealth = null);
    public sealed record Startup(int Version, Guid Nonce, string ProviderId);

    public static async Task<Startup> ReadStartupAsync(Stream input, CancellationToken token)
    {
        var bytes = await ReadAsync(input, 1024, token).ConfigureAwait(false);
        return DecodeStartup(bytes);
    }

    // Dedicated child input thread only. Console stdin's async fallback can occupy the shared pool.
    internal static Startup ReadStartup(Stream input) => DecodeStartup(Read(input, 1024));

    private static Startup DecodeStartup(byte[] bytes)
    {
        using var document = JsonDocument.Parse(bytes, new() { MaxDepth = 16 });
        RejectDuplicateProperties(document.RootElement);
        var startup = Decode<Startup>(bytes);
        ValidateStartup(startup);
        return startup;
    }

    // The exact startup envelope is echoed as readiness; it contains no measurements or credentials.
    public static Task WriteStartupAsync(Stream output, Startup startup, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(startup);
        ValidateStartup(startup);
        return WriteAsync(output, JsonSerializer.SerializeToUtf8Bytes(startup, Options), 1024, token);
    }

    private static void ValidateStartup(Startup startup)
    {
        if (startup.Version != Version || startup.Nonce == Guid.Empty ||
            string.IsNullOrWhiteSpace(startup.ProviderId) || startup.ProviderId.Length > 128)
        {
            throw new InvalidDataException("CollectorStartupRejected");
        }
    }

    public static async Task<Request> ReadRequestAsync(Stream input, CancellationToken token)
    {
        var bytes = await ReadAsync(input, 1024, token).ConfigureAwait(false);
        return DecodeRequest(bytes);
    }

    internal static Request ReadRequest(Stream input) => DecodeRequest(Read(input, 1024));

    private static Request DecodeRequest(byte[] bytes)
    {
        using var document = JsonDocument.Parse(bytes, new() { MaxDepth = 16 });
        RejectDuplicateProperties(document.RootElement);
        var request = Decode<Request>(bytes);
        if (request.Version != Version || request.RequestId == Guid.Empty ||
            string.IsNullOrWhiteSpace(request.ProviderId) || request.ProviderId.Length > 128)
        {
            throw new InvalidDataException("CollectorProtocolViolation");
        }

        return request;
    }

    public static Task WriteRequestAsync(Stream output, Request request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Version != Version || request.RequestId == Guid.Empty ||
            string.IsNullOrWhiteSpace(request.ProviderId) || request.ProviderId.Length > 128)
        {
            throw new InvalidDataException("CollectorProtocolViolation");
        }

        return WriteAsync(output, JsonSerializer.SerializeToUtf8Bytes(request, Options), 1024, token);
    }

    public static Task<Reply> ReadReplyAsync(Stream input, CancellationToken token) => ReadReplyCoreAsync(input, token);
    internal static async Task<Reply> ReadReplyCoreAsync(Stream input, CancellationToken token, Action? wireRead = null)
    {
        var bytes = await ReadAsync(input, MaximumMessageBytes, token).ConfigureAwait(false);
        wireRead?.Invoke();
        // Read-only derived CLR properties must not silently accept a forged wire schema/provider.
        using var document = JsonDocument.Parse(bytes, new() { MaxDepth = 16 });
        var root = document.RootElement;
        RejectDuplicateProperties(root);
        // Reject readonly schema forgery/count overflow BEFORE constructing managed reading arrays.
        if (root.TryGetProperty("PerformanceCounters", out var counters) && counters.ValueKind != JsonValueKind.Null)
        {
            if (counters.ValueKind != JsonValueKind.Object || !counters.TryGetProperty("SchemaVersion", out var schema) ||
                schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out var version) || version != 1 ||
                !counters.TryGetProperty("Readings", out var readings) || readings.ValueKind != JsonValueKind.Array ||
                readings.GetArrayLength() > PerformanceCounterSnapshot.MaximumReadings)
            { throw new InvalidDataException("CollectorCounterPayloadRejected"); }
        }
        if (root.TryGetProperty("StorageHealth", out var health) && health.ValueKind != JsonValueKind.Null)
        {
            if (health.ValueKind != JsonValueKind.Object || !health.TryGetProperty("SchemaVersion", out var healthSchema) ||
                healthSchema.ValueKind != JsonValueKind.Number || !healthSchema.TryGetInt32(out var healthVersion) || healthVersion != 1 ||
                !health.TryGetProperty("Observations", out var healthItems) || healthItems.ValueKind != JsonValueKind.Array ||
                (healthItems.GetArrayLength() != StorageHealthSnapshot.Capabilities.Count &&
                    healthItems.GetArrayLength() != StorageHealthSnapshot.WindowsCapabilities.Count) ||
                System.Text.Encoding.UTF8.GetByteCount(health.GetRawText()) > StorageHealthSnapshot.MaximumSerializedBytes)
            { throw new InvalidDataException("CollectorStoragePayloadRejected"); }
            foreach (var item in healthItems.EnumerateArray())
            {
                if (item.GetProperty("SchemaVersion").GetInt32() != MetricObservation.CurrentSchemaVersion ||
                    item.GetProperty("ProviderId").GetString() != (healthItems.GetArrayLength() == StorageHealthSnapshot.WindowsCapabilities.Count
                        ? StorageHealthSnapshot.WindowsProviderId : "nvme-health/v1"))
                { throw new InvalidDataException("CollectorStoragePayloadRejected"); }
            }
        }
        var reply = Decode<Reply>(bytes);
        if (reply.Version != Version || reply.RequestId == Guid.Empty || reply.Observations is null ||
            reply.Observations.Length is < 1 or > HistoryFrame.MaximumObservations)
        {
            throw new InvalidDataException("CollectorProtocolViolation");
        }

        var items = root.GetProperty("Observations");
        for (var index = 0; index < reply.Observations.Length; index++)
        {
            var observation = reply.Observations[index];
            if (observation is null || items[index].GetProperty("SchemaVersion").GetInt32() != MetricObservation.CurrentSchemaVersion ||
                items[index].GetProperty("ProviderId").GetString() != observation.ProviderId)
            {
                throw new InvalidDataException("CollectorProtocolViolation");
            }
        }

        if (reply.GpuInventory is not null)
        {
            var inventory = root.GetProperty("GpuInventory");
            if (inventory.GetProperty("SchemaVersion").GetInt32() != 1 || inventory.GetProperty("SourceApi").GetString() != "EnumDisplayDevicesW")
            { throw new InvalidDataException("CollectorProtocolViolation"); }
        }
        ValidateStorageHealthOwner(reply.StorageHealth, reply.Observations);
        return reply;
    }

    public static Task WriteReplyAsync(Stream output, Reply reply, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(reply);
        if (reply.Version != Version || reply.RequestId == Guid.Empty || reply.Observations is null ||
            reply.Observations.Length is < 1 or > HistoryFrame.MaximumObservations || reply.Observations.Any(item => item is null) ||
            HistoryFrame.TryCreate(reply.Observations, reply.Observations.Select(item => item.Capability).ToArray(), out _) != HistoryResult.Accepted)
        {
            throw new InvalidDataException("CollectorProtocolViolation");
        }

        ValidateCounterOwner(reply.PerformanceCounters, reply.Observations);
        ValidateStorageHealthOwner(reply.StorageHealth, reply.Observations);
        if (reply.StorageHealth is not null && JsonSerializer.SerializeToUtf8Bytes(reply.StorageHealth, Options).Length > StorageHealthSnapshot.MaximumSerializedBytes)
        { throw new InvalidDataException("CollectorStoragePayloadRejected"); }
        return WriteAsync(output, JsonSerializer.SerializeToUtf8Bytes(reply, Options), MaximumMessageBytes, token);
    }

    public static void ValidateStorageHealthOwner(StorageHealthSnapshot? health, IReadOnlyList<MetricObservation> observations)
    {
        if (health is null) { return; }
        var first = observations[0]; var capture = health.Observations[0];
        if (health.SessionId != first.SessionId || health.ProviderId != first.ProviderId || health.Sequence != first.Sequence ||
            capture.TimestampFrequency != first.TimestampFrequency || capture.CaptureStarted < observations.Min(item => item.CaptureStarted))
        { throw new InvalidDataException("CollectorStorageOwnerRejected"); }
    }

    internal static void ValidateCounterOwner(PerformanceCounterSnapshot? counters, IReadOnlyList<MetricObservation> observations)
    {
        if (counters is null) { return; }
        var first = observations[0];
        if (counters.SessionId != first.SessionId || counters.ProviderId != first.ProviderId || counters.Sequence != first.Sequence ||
            counters.TimestampFrequency != first.TimestampFrequency || counters.CaptureStarted < observations.Min(item => item.CaptureStarted))
        { throw new InvalidDataException("CollectorCounterOwnerRejected"); }
    }

    private static T Decode<T>(byte[] bytes) where T : class =>
        JsonSerializer.Deserialize<T>(bytes, Options) ?? throw new InvalidDataException("CollectorProtocolViolation");

    internal static void RejectDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) { throw new InvalidDataException("CollectorProtocolViolation"); }
                RejectDuplicateProperties(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray()) { RejectDuplicateProperties(item); }
        }
    }

    internal static byte[] Read(Stream input, int limit)
    {
        Span<byte> header = stackalloc byte[sizeof(int)];
        input.ReadExactly(header);
        var count = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (count < 1 || count > limit) { throw new InvalidDataException("CollectorMessageTooLargeOrEmpty"); }
        var bytes = new byte[count];
        input.ReadExactly(bytes);
        return bytes;
    }

    internal static async Task<byte[]> ReadAsync(Stream input, int limit, CancellationToken token)
    {
        var header = new byte[sizeof(int)];
        await input.ReadExactlyAsync(header, token).ConfigureAwait(false);
        var count = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (count < 1 || count > limit) { throw new InvalidDataException("CollectorMessageTooLargeOrEmpty"); }
        var bytes = new byte[count];
        await input.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        return bytes;
    }

    internal static async Task WriteAsync(Stream output, byte[] bytes, int limit, CancellationToken token)
    {
        if (bytes.Length > limit) { throw new InvalidDataException("CollectorMessageTooLargeOrEmpty"); }
        var header = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(header, bytes.Length);
        await output.WriteAsync(header, token).ConfigureAwait(false);
        await output.WriteAsync(bytes, token).ConfigureAwait(false);
        await output.FlushAsync(token).ConfigureAwait(false);
    }
}
