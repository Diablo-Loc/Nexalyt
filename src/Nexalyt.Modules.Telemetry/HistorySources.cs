using System.Buffers;
using System.Text.Json;
using Nexalyt.Contracts;
using Nexalyt.Domain;

namespace Nexalyt.Modules.Telemetry;

// Immutable, privacy-projected context for the same admitted frame; never reads a device or a clock.
public sealed class HistorySources
{
    private HistorySources(GpuInventorySnapshot? inventory, PerformanceCounterSnapshot? counters, StorageHealthSnapshot? storage, string? counterState)
    {
        Inventory = inventory; Counters = counters; Storage = storage; CounterState = counterState;
        // Charge the exact JSON length without retaining a second copy of the readings.
        try
        {
            var counter = new HistoryFrame.AccountingWriter();
            using var json = new Utf8JsonWriter(counter);
            Write(json);
            json.Flush();
            EncodedLength = counter.Written;
        }
        catch (HistoryFrame.PayloadLimitException error)
        {
            throw new ArgumentException("HistorySourcesLimit", error);
        }
    }
    public GpuInventorySnapshot? Inventory { get; }
    public PerformanceCounterSnapshot? Counters { get; }
    public StorageHealthSnapshot? Storage { get; }
    public string? CounterState { get; }
    public bool InventoryNamesOmitted => Inventory is not null;
    internal int EncodedLength { get; }

    internal bool SamePayload(HistorySources other)
    {
        if (ReferenceEquals(this, other)) { return true; }
        if (EncodedLength != other.EncodedLength) { return false; }
        // Exact byte equality is only needed on duplicate admission, including signed zero.
        var left = new ArrayBufferWriter<byte>(EncodedLength);
        var right = new ArrayBufferWriter<byte>(EncodedLength);
        using (var json = new Utf8JsonWriter(left)) { Write(json); json.Flush(); }
        using (var json = new Utf8JsonWriter(right)) { other.Write(json); json.Flush(); }
        return left.WrittenSpan.SequenceEqual(right.WrittenSpan);
    }
    internal long Completed => Math.Max(Counters?.CaptureCompleted ?? 0, Math.Max(Inventory?.CaptureCompleted ?? 0, Storage?.Observations[0].CaptureCompleted ?? 0));

    internal static HistorySources Create(HistoryFrame owner, GpuInventorySnapshot? inventory, PerformanceCounterSnapshot? counters,
        StorageHealthSnapshot? storage, string? counterState)
    {
        var first = owner.Observations[0];
        if (!SafeCounterState(counterState)) { throw new ArgumentException("HistoryCounterStateInvalid"); }
        if (inventory is not null)
        {
            if (inventory.SessionId != first.SessionId || inventory.ProviderId != first.ProviderId || inventory.TimestampFrequency != first.TimestampFrequency ||
                inventory.CaptureCompleted > owner.CaptureCompleted) { throw new ArgumentException("HistoryInventoryOwnerInvalid"); }
            // Descriptions are not required for correlation. Never persist arbitrary device/driver text.
            inventory = new(inventory.SessionId, inventory.ProviderId, inventory.CaptureStarted, inventory.CaptureCompleted,
                inventory.TimestampFrequency, inventory.TimestampUtc, inventory.Quality, inventory.IsTruncated,
                inventory.Adapters.Select(a => new GpuAdapterInfo(a.Alias, "Description omitted from recording", a.AttachedToDesktop, a.PrimaryDesktop, a.Mirroring)).ToArray());
        }
        try { CollectorProtocol.ValidateCounterOwner(counters, owner.Observations); }
        catch (InvalidDataException error) { throw new ArgumentException("HistoryCounterOwnerInvalid", error); }
        if (counters is not null && counters.Readings.Any(reading => reading.AdapterName is not null || reading.AdapterLuid is not null || reading.Kind == PerformanceCounterKind.OverviewProcessGpu))
        {
            counters = new(counters.SessionId, counters.ProviderId, counters.Sequence, counters.CaptureStarted,
                counters.CaptureCompleted, counters.TimestampFrequency, counters.TimestampUtc, counters.SourceQuality,
                counters.Readings.Where(reading => reading.Kind != PerformanceCounterKind.OverviewProcessGpu).Select(reading => reading.AdapterName is null && reading.AdapterLuid is null ? reading :
                    new PerformanceCounterReading(reading.Kind, reading.Alias, reading.Measurement)).ToArray(), counters.Reason);
        }
        if (storage is not null)
        {
            var sample = storage.Observations[0];
            if (storage.SessionId != first.SessionId || storage.ProviderId != first.ProviderId || storage.Sequence > first.Sequence ||
                sample.TimestampFrequency != first.TimestampFrequency || (storage.Sequence == first.Sequence && sample.CaptureStarted < owner.CaptureStarted) ||
                (storage.Sequence < first.Sequence && sample.CaptureCompleted > owner.CaptureStarted))
            { throw new ArgumentException("HistoryStorageOwnerInvalid"); }
            ValidateStorageValues(storage);
            storage = new(storage.SessionId, storage.ProviderId, storage.Sequence, storage.SourceQuality, storage.Observations.Select(o =>
                new MetricObservation(o.SessionId, o.DeviceAlias, o.ProviderVersion, o.Capability, o.Sequence, o.CaptureStarted, o.CaptureCompleted,
                    o.TimestampFrequency, o.IntervalTicks, o.DiscardedReadCount, new(o.Measurement.MetricId, o.Measurement.Value, o.Measurement.Unit,
                    o.Measurement.TimestampUtc, o.Measurement.Source, o.Measurement.Quality, SafeStorageReason(o.Measurement.Reason)))).ToArray());
        }
        return new(inventory, counters, storage, counterState);
    }
    private static bool SafeCounterState(string? state) => state is null or "CounterSourceNotIncluded" or "CounterSourceRejected" or "CounterSourceUnavailable";
    private static string? SafeStorageReason(string? reason) => reason is null or
        "WindowsStorageSourceUnavailable" or "WindowsStorageMappingAmbiguous" or "WindowsStorageNvmeNotConfirmed" or
        "WindowsStorageDirectDiskNotConfirmed" or "WindowsStorageHealthNotReported" or "AccessDenied" or "NvmeTemperatureUnavailable" or "NvmeTemperatureOutsidePlausibleRange" or
        "NvmeSparePercentageInvalid" or "NvmeEnduranceEstimateSaturated" or "NvmeCounterOutsideExactRange" or "ProviderReasonRedacted" or
        "StorageDescriptorAccessDenied" or "StorageDescriptorQueryUnavailable" or "NvmeTransportNotExposed" or
        "NvmeApiUnavailable" or "NvmeResponseInvalid" or "NvmeSelectedSlotUnavailable" or "NvmeOpenAccessDenied" or "NvmeOpenInvalidFunction" or
        "NvmeOpenNotSupported" or "NvmeOpenInvalidParameter" or "NvmeOpenFailed" or "NvmeQueryAccessDenied" or "NvmeQueryInvalidFunction" or
        "NvmeQueryNotSupported" or "NvmeQueryInvalidParameter" or "NvmeQueryNotReady" or "NvmeQueryFailed" ? reason : "ProviderReasonRedacted";
    private static void ValidateStorageValues(StorageHealthSnapshot storage)
    {
        for (var i = 0; i < storage.Observations.Count; i++)
        {
            if (storage.Observations[i].Measurement.Value is not { } value) { continue; }
            var valid = storage.IsWindowsVolume ? value is 0 or 1 or 2 : i switch
            {
                0 => value is >= -100 and <= 300,
                1 or 2 => value is >= 0 and <= 100,
                3 => value is >= 0 and <= 254 && value == Math.Truncate(value),
                4 => value is >= 0 and <= 255 && value == Math.Truncate(value),
                _ => value is >= 0 and <= 9_007_199_254_740_991d && value == Math.Truncate(value),
            };
            if (!valid) { throw new ArgumentException("HistoryStorageValueInvalid"); }
        }
    }
    internal void Write(Utf8JsonWriter json)
    {
        json.WriteStartObject(); json.WriteString("counterState", CounterState);
        json.WritePropertyName("inventory");
        if (Inventory is not { } inventory) { json.WriteNullValue(); }
        else
        {
            json.WriteStartObject(); Capture(json, inventory.CaptureStarted, inventory.CaptureCompleted, inventory.TimestampUtc);
            json.WriteNumber("quality", (int)inventory.Quality); json.WriteBoolean("truncated", inventory.IsTruncated); json.WriteStartArray("adapters");
            foreach (var a in inventory.Adapters)
            {
                json.WriteStartObject(); json.WriteString("alias", a.Alias); json.WriteBoolean("desktop", a.AttachedToDesktop);
                json.WriteBoolean("primary", a.PrimaryDesktop); json.WriteBoolean("mirror", a.Mirroring); json.WriteEndObject();
            }
            json.WriteEndArray(); json.WriteEndObject();
        }
        json.WritePropertyName("counters");
        if (Counters is not { } counters) { json.WriteNullValue(); }
        else
        {
            json.WriteStartObject(); Capture(json, counters.CaptureStarted, counters.CaptureCompleted, counters.TimestampUtc);
            json.WriteNumber("sequence", counters.Sequence); json.WriteNumber("quality", (int)counters.SourceQuality);
            json.WriteString("reason", counters.Reason); json.WriteStartArray("readings");
            foreach (var r in counters.Readings)
            {
                json.WriteStartObject(); json.WriteNumber("kind", (int)r.Kind); json.WriteString("alias", r.Alias);
                Value(json, r.Measurement); json.WriteEndObject();
            }
            json.WriteEndArray(); json.WriteEndObject();
        }
        json.WritePropertyName("storage");
        if (Storage is not { } storage) { json.WriteNullValue(); }
        else
        {
            var first = storage.Observations[0]; json.WriteStartObject(); Capture(json, first.CaptureStarted, first.CaptureCompleted, first.Measurement.TimestampUtc);
            json.WriteNumber("sequence", storage.Sequence); json.WriteNumber("quality", (int)storage.SourceQuality); json.WriteString("alias", first.DeviceAlias);
            json.WriteStartArray("values");
            foreach (var o in storage.Observations) { json.WriteStartObject(); Value(json, o.Measurement); json.WriteEndObject(); }
            json.WriteEndArray(); json.WriteEndObject();
        }
        json.WriteEndObject();
    }
    private static void Capture(Utf8JsonWriter json, long start, long end, DateTimeOffset utc)
    { json.WriteNumber("start", start); json.WriteNumber("end", end); json.WriteString("utc", utc); }
    private static void Value(Utf8JsonWriter json, Measurement m)
    {
        json.WriteString("utc", m.TimestampUtc); if (m.Value is { } v) { json.WriteNumber("value", v); } else { json.WriteNull("value"); }
        json.WriteNumber("quality", (int)m.Quality); json.WriteString("reason", m.Reason);
    }
    internal static HistorySources Read(JsonElement root, HistoryFrame owner)
    {
        RecordingCodec.Fields(root, "counterState", "inventory", "counters", "storage");
        var first = owner.Observations[0]; var session = first.SessionId; var provider = first.ProviderId; var frequency = first.TimestampFrequency;
        GpuInventorySnapshot? inventory = null; PerformanceCounterSnapshot? counters = null; StorageHealthSnapshot? storage = null;
        var source = root.GetProperty("inventory");
        if (source.ValueKind != JsonValueKind.Null)
        {
            RecordingCodec.Fields(source, "start", "end", "utc", "quality", "truncated", "adapters");
            var rows = source.GetProperty("adapters"); if (rows.GetArrayLength() > GpuInventorySnapshot.MaximumAdapters) { throw new ArgumentException("HistoryInventoryLimit"); }
            var adapters = new List<GpuAdapterInfo>();
            foreach (var a in rows.EnumerateArray())
            {
                RecordingCodec.Fields(a, "alias", "desktop", "primary", "mirror");
                adapters.Add(new(a.GetProperty("alias").GetString()!, "Description omitted from recording", a.GetProperty("desktop").GetBoolean(),
                    a.GetProperty("primary").GetBoolean(), a.GetProperty("mirror").GetBoolean()));
            }
            inventory = new(session, provider, source.GetProperty("start").GetInt64(), source.GetProperty("end").GetInt64(), frequency,
                Utc(source), (MeasurementQuality)source.GetProperty("quality").GetInt32(), source.GetProperty("truncated").GetBoolean(), adapters);
        }
        source = root.GetProperty("counters");
        if (source.ValueKind != JsonValueKind.Null)
        {
            RecordingCodec.Fields(source, "start", "end", "utc", "sequence", "quality", "reason", "readings");
            var rows = source.GetProperty("readings"); if (rows.GetArrayLength() > PerformanceCounterSnapshot.MaximumReadings) { throw new ArgumentException("HistoryCounterLimit"); }
            var readings = new List<PerformanceCounterReading>();
            foreach (var r in rows.EnumerateArray())
            {
                RecordingCodec.Fields(r, "kind", "alias", "utc", "value", "quality", "reason");
                var kind = (PerformanceCounterKind)r.GetProperty("kind").GetInt32();
                if (kind == PerformanceCounterKind.OverviewProcessGpu) { throw new InvalidDataException("HistoryProcessCounterRejected"); }
                var (metric, unit, sourceApi) = PerformanceCounterReading.Specification(kind);
                readings.Add(new(kind, r.GetProperty("alias").GetString()!, ReadValue(r, metric, unit, sourceApi)));
            }
            counters = new(session, provider, source.GetProperty("sequence").GetInt64(), source.GetProperty("start").GetInt64(), source.GetProperty("end").GetInt64(),
                frequency, Utc(source), (MeasurementQuality)source.GetProperty("quality").GetInt32(), readings, source.GetProperty("reason").GetString());
        }
        source = root.GetProperty("storage");
        if (source.ValueKind != JsonValueKind.Null)
        {
            RecordingCodec.Fields(source, "start", "end", "utc", "sequence", "quality", "alias", "values");
            var alias = source.GetProperty("alias").GetString()!;
            var windows = alias is StorageHealthSnapshot.WindowsAlias or StorageHealthSnapshot.WindowsDirectDiskAlias;
            var catalog = alias switch
            {
                StorageHealthSnapshot.WindowsAlias => StorageHealthSnapshot.WindowsCapabilities,
                StorageHealthSnapshot.WindowsDirectDiskAlias => StorageHealthSnapshot.WindowsDirectDiskCapabilities,
                _ => StorageHealthSnapshot.Capabilities,
            };
            var values = source.GetProperty("values");
            if (values.GetArrayLength() != catalog.Count) { throw new ArgumentException("HistoryStorageCatalog"); }
            var sequence = source.GetProperty("sequence").GetInt64(); var start = source.GetProperty("start").GetInt64(); var end = source.GetProperty("end").GetInt64();
            var utc = Utc(source); var observations = new MetricObservation[catalog.Count];
            for (var i = 0; i < observations.Length; i++)
            {
                var v = values[i]; RecordingCodec.Fields(v, "utc", "value", "quality", "reason"); var cap = catalog[i];
                var measurement = ReadValue(v, cap.MetricId, cap.Unit, windows ? StorageHealthSnapshot.WindowsProviderId : "nvme-health/v1");
                if (measurement.TimestampUtc != utc || measurement.Reason != SafeStorageReason(measurement.Reason)) { throw new ArgumentException("HistoryStorageValue"); }
                observations[i] = new(session, alias, windows ? StorageHealthSnapshot.WindowsProviderVersion : "decoder-v1",
                    cap, sequence, start, end, frequency, null, 0, measurement);
            }
            storage = new(session, provider, sequence, (MeasurementQuality)source.GetProperty("quality").GetInt32(), observations);
        }
        return Create(owner, inventory, counters, storage, root.GetProperty("counterState").GetString());
    }
    internal static (string Metric, string Unit) CounterMetric(PerformanceCounterKind kind)
    { var spec = PerformanceCounterReading.Specification(kind); return (spec.Metric, spec.Unit); }
    private static DateTimeOffset Utc(JsonElement e)
    { var value = e.GetProperty("utc").GetDateTimeOffset(); if (value.Offset != TimeSpan.Zero) { throw new ArgumentException("HistoryUtcInvalid"); } return value; }
    private static Measurement ReadValue(JsonElement e, string metric, string unit, string provider)
    {
        var number = e.GetProperty("value"); return new(metric, number.ValueKind == JsonValueKind.Null ? null : number.GetDouble(), unit,
            Utc(e), provider, (MeasurementQuality)e.GetProperty("quality").GetInt32(), e.GetProperty("reason").GetString());
    }
}
