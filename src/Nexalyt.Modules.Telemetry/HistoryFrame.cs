using System.Buffers;
using System.Collections.ObjectModel;
using System.Text.Json;
using Nexalyt.Contracts;

namespace Nexalyt.Modules.Telemetry;

// Supplied immutable observations only. Accounting JSON is NOT a recording/import format.
public sealed class HistoryFrame
{
    public const int MaximumObservations = 64;
    public const int MaximumPayloadBytes = 64 * 1024;
    private readonly ReadOnlyCollection<MetricObservation> _observations;

    private HistoryFrame(ReadOnlyCollection<MetricObservation> observations, int payloadBytes, HistorySources? sources = null)
    {
        _observations = observations;
        PayloadBytes = payloadBytes; Sources = sources;
        CaptureStarted = observations.Min(item => item.CaptureStarted);
        CaptureCompleted = Math.Max(observations.Max(item => item.CaptureCompleted), sources?.Completed ?? 0);
    }

    public IReadOnlyList<MetricObservation> Observations => _observations;
    public int PayloadBytes { get; }
    public HistorySources? Sources { get; }
    public long CaptureStarted { get; }
    public long CaptureCompleted { get; }
    public long Sequence => _observations[0].Sequence;

    // Caller owns stable input lists during this call. No caller list is retained.
    public static HistoryResult TryCreate(IReadOnlyList<MetricObservation> observations,
        IReadOnlyList<MetricCapability> declaredCatalog, out HistoryFrame? frame)
    {
        ArgumentNullException.ThrowIfNull(observations);
        ArgumentNullException.ThrowIfNull(declaredCatalog);
        frame = null;
        if (observations.Count is < 1 or > MaximumObservations || observations.Count != declaredCatalog.Count)
        {
            return HistoryResult.InvalidFrame;
        }

        var catalog = new Dictionary<string, MetricCapability>(StringComparer.Ordinal);
        for (var index = 0; index < declaredCatalog.Count; index++)
        {
            var capability = declaredCatalog[index];
            if (capability is null || !ValidCapability(capability) || !catalog.TryAdd(capability.MetricId, capability))
            {
                return HistoryResult.InvalidFrame;
            }
        }

        var owned = new MetricObservation[observations.Count];
        MetricObservation? first = null;
        for (var index = 0; index < owned.Length; index++)
        {
            var item = observations[index];
            if (item is null || item.SchemaVersion != MetricObservation.CurrentSchemaVersion ||
                item.ProviderId.Length > 128 || item.ProviderVersion.Length > 128 ||
                item.Measurement.Reason?.Length > 512 ||
                (item.Measurement.Unit == "%" && item.Measurement.Value is < 0 or > 100) ||
                (item.Measurement.Unit == "bool" && item.Measurement.Value is { } binary && binary is not (0 or 1)) ||
                (item.Measurement.Unit == "GiB" && item.Measurement.Value is < 0) ||
                !catalog.Remove(item.Capability.MetricId, out var expected) || item.Capability != expected)
            {
                return HistoryResult.InvalidFrame;
            }

            first ??= item;
            if (item.SessionId != first.SessionId || item.ProviderId != first.ProviderId ||
                item.ProviderVersion != first.ProviderVersion || item.DeviceAlias != first.DeviceAlias ||
                item.Sequence != first.Sequence || item.TimestampFrequency != first.TimestampFrequency ||
                item.DiscardedReadCount != first.DiscardedReadCount)
            {
                return HistoryResult.InvalidFrame;
            }

            owned[index] = item;
        }

        Array.Sort(owned, (left, right) => StringComparer.Ordinal.Compare(left.Capability.MetricId, right.Capability.MetricId));
        try
        {
            var counter = new AccountingWriter();
            using (var json = new Utf8JsonWriter(counter))
            {
                json.WriteStartObject();
                json.WriteNumber("accountingSchema", 1);
                json.WriteStartArray("observations");
                foreach (var item in owned)
                {
                    WriteObservation(json, item);
                }

                json.WriteEndArray();
                json.WriteEndObject();
                json.Flush();
            }

            frame = new HistoryFrame(Array.AsReadOnly(owned), counter.Written);
            return HistoryResult.Accepted;
        }
        catch (PayloadLimitException)
        {
            return HistoryResult.FrameTooLarge;
        }
    }

    public HistoryResult TryAttachSources(GpuInventorySnapshot? inventory, PerformanceCounterSnapshot? counters, StorageHealthSnapshot? storage,
        string? counterState, out HistoryFrame? frame)
    {
        frame = null;
        if (Sources is not null) { return HistoryResult.InvalidFrame; }
        try
        {
            var sources = HistorySources.Create(this, inventory, counters, storage, counterState);
            var charged = checked(PayloadBytes + sources.Encoded.Length + 11);
            if (charged > MaximumPayloadBytes) { return HistoryResult.FrameTooLarge; }
            frame = new(_observations, charged, sources); return HistoryResult.Accepted;
        }
        catch (Exception error) when (error is ArgumentException or InvalidDataException or OverflowException)
        { return HistoryResult.InvalidFrame; }
    }

    internal bool SamePayload(HistoryFrame other)
    {
        if (_observations.Count != other._observations.Count || (Sources is null) != (other.Sources is null) ||
            Sources is not null && !Sources.Encoded.Span.SequenceEqual(other.Sources!.Encoded.Span)) { return false; }
        for (var index = 0; index < _observations.Count; index++)
        {
            var left = _observations[index];
            var right = other._observations[index];
            if (left != right || (left.Measurement.Value is { } leftValue && right.Measurement.Value is { } rightValue &&
                BitConverter.DoubleToInt64Bits(leftValue) != BitConverter.DoubleToInt64Bits(rightValue))) { return false; }
        }

        return true;
    }

    private static bool ValidCapability(MetricCapability capability) =>
        capability.MetricId.Length <= 128 && capability.Unit.Length <= 32 &&
        capability.Api.Length <= 128 && capability.Scope.Length <= 128;

    private static void WriteObservation(Utf8JsonWriter json, MetricObservation item)
    {
        json.WriteStartObject();
        json.WriteNumber("schema", item.SchemaVersion);
        json.WriteString("session", item.SessionId);
        json.WriteString("alias", item.DeviceAlias);
        json.WriteString("provider", item.ProviderId);
        json.WriteString("version", item.ProviderVersion);
        json.WriteString("metric", item.Capability.MetricId);
        json.WriteString("unit", item.Capability.Unit);
        json.WriteString("api", item.Capability.Api);
        json.WriteString("scope", item.Capability.Scope);
        json.WriteNumber("sequence", item.Sequence);
        json.WriteNumber("started", item.CaptureStarted);
        json.WriteNumber("completed", item.CaptureCompleted);
        json.WriteNumber("frequency", item.TimestampFrequency);
        if (item.IntervalTicks is { } interval) { json.WriteNumber("interval", interval); }
        else { json.WriteNull("interval"); }
        json.WriteNumber("discarded", item.DiscardedReadCount);
        json.WriteString("utc", item.Measurement.TimestampUtc);
        if (item.Measurement.Value is { } value) { json.WriteNumber("value", value); }
        else { json.WriteNull("value"); }
        json.WriteNumber("quality", (int)item.Measurement.Quality);
        json.WriteString("reason", item.Measurement.Reason);
        json.WriteEndObject();
    }

    private sealed class PayloadLimitException : Exception;

    // Counts/discards UTF8 output; scratch and total output are independently bounded.
    private sealed class AccountingWriter : IBufferWriter<byte>
    {
        private byte[] _scratch = new byte[4096];
        public int Written { get; private set; }

        public void Advance(int count)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(count, _scratch.Length);
            if (count > MaximumPayloadBytes - Written) { throw new PayloadLimitException(); }
            Written += count;
        }

        public Memory<byte> GetMemory(int sizeHint = 0)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(sizeHint);
            if (sizeHint > MaximumPayloadBytes) { throw new PayloadLimitException(); }
            if (sizeHint > _scratch.Length) { _scratch = new byte[sizeHint]; }
            return _scratch;
        }

        public Span<byte> GetSpan(int sizeHint = 0) => GetMemory(sizeHint).Span;
    }
}
