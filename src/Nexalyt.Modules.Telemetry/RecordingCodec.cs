using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Nexalyt.Contracts;
using Nexalyt.Domain;

namespace Nexalyt.Modules.Telemetry;

public enum RecordingReadState { VerifiedInMemory, Incomplete, Corrupt, Unsupported, LimitExceeded, IoFailure }
public sealed record RecordingLossCounters(long ValidationRejected, long QueueLost, long Uncommitted);
internal sealed record RecordingReadResult(RecordingReadState State, IReadOnlyList<HistoryFrame> Frames,
    Guid RecordingId, RecordingLossCounters? Losses, string? Profile = null);

// ADR0014 format only. Caller owns supplied streams; no path/file authority, durability or app activation.
internal static class RecordingCodec
{
    internal const int MaximumBytes = 8 * 1024 * 1024;
    internal const int MaximumPayload = 65536;
    private const int EnvelopeSize = 48;
    private const int MaximumRecords = InMemoryHistoryBuffer.MaximumFrames * 2 + 2;
    private const string Version = "0.1.0-dev";
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    internal static void Write(MemoryStream destination, IReadOnlyList<HistoryFrame> frames, string profile,
        Guid recordingId, Guid consentReference, RecordingLossCounters losses, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(frames);
        ArgumentNullException.ThrowIfNull(losses);
        cancellationToken.ThrowIfCancellationRequested();
        if (!Monitor.TryEnter(destination)) { throw new InvalidOperationException("RecordingStreamBusy"); }
        try
        {
            if (!destination.CanWrite || destination.Length != 0 || destination.Position != 0)
            { throw new InvalidOperationException("RecordingDestinationMustBeEmpty"); }
            var count = frames.Count;
            if (recordingId == Guid.Empty || consentReference == Guid.Empty || count is < 1 or > InMemoryHistoryBuffer.MaximumFrames || !ValidLosses(losses))
            { throw new ArgumentException("RecordingInputInvalid"); }
            var snapshot = new HistoryFrame[count];
            for (var index = 0; index < count; index++) { snapshot[index] = frames[index]; }
            frames = snapshot; // Never enumerate an unbounded caller implementation.
            var catalog = Catalog(profile);
            ArgumentNullException.ThrowIfNull(frames[0]);
            var first = frames[0].Observations[0];
            HistoryFrame? prior = null;
            var bytes = 0;
            foreach (var frame in frames)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ValidateFrame(frame, catalog, first.SessionId, first.TimestampFrequency, prior);
                bytes = checked(bytes + frame.PayloadBytes);
                if (bytes > InMemoryHistoryBuffer.MaximumPayloadBytes) { throw new ArgumentException("RecordingInputLimit"); }
                prior = frame;
            }
            using var encoder = new Encoder(destination, profile, recordingId, consentReference, frames[0]);
            foreach (var frame in frames) { encoder.Append(frame, losses, cancellationToken); }
            encoder.Complete(losses, cancellationToken);
        }
        finally { Monitor.Exit(destination); }
    }

    internal static RecordingReadResult Read(Stream source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        if (!Monitor.TryEnter(source)) { throw new InvalidOperationException("RecordingStreamBusy"); }
        var frames = new List<HistoryFrame>();
        Guid recording = Guid.Empty;
        string? profile = null;
        try
        {
            if (!source.CanRead || source.Position != 0) { throw new InvalidOperationException("RecordingSourceMustStartAtZero"); }
            if (source.Length > MaximumBytes) { return Result(RecordingReadState.LimitExceeded); }
            Span<byte> prefix = stackalloc byte[8];
            source.ReadExactly(prefix);
            if (!prefix.SequenceEqual("NXLYREC1"u8)) { return Result(RecordingReadState.Corrupt); }
            var envelope = new byte[EnvelopeSize]; var payload = new byte[MaximumPayload];
            var previousDigest = new byte[32]; var digest = new byte[32];
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            MetricCapability[]? catalog = null;
            Guid session = Guid.Empty;
            long frequency = 0; int schema = 1;
            long processedBytes = 8;
            HistoryFrame? pending = null;
            string? pendingDigest = null;
            var retainedBytes = 0;
            RecordingLossCounters? expectedLosses = null;
            for (long ordinal = 0; ordinal < MaximumRecords; ordinal++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                source.ReadExactly(envelope);
                var length = BinaryPrimitives.ReadUInt32LittleEndian(envelope);
                if (length is < 1 or > MaximumPayload) { return Result(RecordingReadState.Corrupt); }
                processedBytes += EnvelopeSize + length;
                if (processedBytes > MaximumBytes) { return Result(RecordingReadState.LimitExceeded); }
                if (envelope[5] != 0 || BinaryPrimitives.ReadUInt16LittleEndian(envelope.AsSpan(6)) != 1)
                { return Result(RecordingReadState.Unsupported); }
                if (BinaryPrimitives.ReadInt64LittleEndian(envelope.AsSpan(8)) != ordinal) { return Result(RecordingReadState.Corrupt); }
                source.ReadExactly(payload.AsSpan(0, (int)length));
                hash.AppendData(envelope.AsSpan(0, 16)); hash.AppendData(previousDigest); hash.AppendData(payload.AsSpan(0, (int)length));
                hash.GetHashAndReset(digest);
                if (!CryptographicOperations.FixedTimeEquals(digest, envelope.AsSpan(16, 32))) { return Result(RecordingReadState.Corrupt); }
                digest.CopyTo(previousDigest, 0);
                _ = StrictUtf8.GetCharCount(payload, 0, (int)length);
                using var document = JsonDocument.Parse(payload.AsMemory(0, (int)length), new JsonDocumentOptions { MaxDepth = 8 });
                var root = document.RootElement;
                switch (envelope[4])
                {
                    case 1 when ordinal == 0:
                        Fields(root, "schema", "policy", "recording", "consent", "session", "alias", "provider", "version", "profile", "frequency", "catalog");
                        if ((schema = root.GetProperty("schema").GetInt32()) is not (1 or 2 or 3) || root.GetProperty("policy").GetInt32() != 1)
                        { return Result(RecordingReadState.Unsupported); }
                        recording = NonemptyGuid(root, "recording"); _ = NonemptyGuid(root, "consent"); session = NonemptyGuid(root, "session");
                        if (root.GetProperty("alias").GetString() != "device-1" || root.GetProperty("provider").GetString() != WindowsObservationProvider.ProviderId || root.GetProperty("version").GetString() != Version)
                        { return Result(RecordingReadState.Corrupt); }
                        profile = root.GetProperty("profile").GetString(); catalog = Catalog(profile);
                        frequency = root.GetProperty("frequency").GetInt64();
                        if (frequency <= 0 || !ValidCatalog(root.GetProperty("catalog"), catalog)) { return Result(RecordingReadState.Corrupt); }
                        break;
                    case 2 when catalog is not null && pending is null:
                        if (frames.Count == InMemoryHistoryBuffer.MaximumFrames) { return Result(RecordingReadState.LimitExceeded); }
                        pending = ReadFrame(root, catalog, session, frequency, schema);
                        ValidateFrame(pending, catalog, session, frequency, frames.LastOrDefault());
                        if (pending.PayloadBytes > InMemoryHistoryBuffer.MaximumPayloadBytes - retainedBytes)
                        { return Result(RecordingReadState.LimitExceeded); }
                        pendingDigest = Convert.ToHexString(digest);
                        break;
                    case 3 when pending is not null:
                        Fields(root, "recording", "session", "sequence", "frames", "sourceDiscarded", "validationRejected", "queueLost", "uncommitted", "dataOrdinal", "dataDigest");
                        if (root.GetProperty("dataOrdinal").GetInt64() != ordinal - 1 || root.GetProperty("dataDigest").GetString() != pendingDigest)
                        { return Result(RecordingReadState.Corrupt); }
                        var losses = Checkpoint(root, recording, session, pending, frames.Count + 1);
                        if (!MonotonicLosses(expectedLosses, losses)) { return Result(RecordingReadState.Corrupt); }
                        expectedLosses = losses;
                        frames.Add(pending); retainedBytes += pending.PayloadBytes; pending = null;
                        break;
                    case 4 when catalog is not null && pending is null && frames.Count > 0:
                        Fields(root, "recording", "session", "sequence", "frames", "sourceDiscarded", "validationRejected", "queueLost", "uncommitted");
                        var finalLosses = Checkpoint(root, recording, session, frames[^1], frames.Count);
                        if (!MonotonicLosses(expectedLosses, finalLosses) || source.ReadByte() != -1)
                        { return Result(RecordingReadState.Corrupt); }
                        return new(RecordingReadState.VerifiedInMemory, frames.AsReadOnly(), recording, finalLosses, profile);
                    default: return Result(RecordingReadState.Corrupt);
                }
            }
            return Result(RecordingReadState.LimitExceeded);
        }
        catch (EndOfStreamException) { return Result(RecordingReadState.Incomplete); }
        catch (IOException) { return Result(RecordingReadState.IoFailure); }
        catch (UnsupportedProfileException) { return Result(RecordingReadState.Unsupported); }
        catch (Exception error) when (error is JsonException or ArgumentException or InvalidOperationException or FormatException or OverflowException or KeyNotFoundException)
        { return Result(RecordingReadState.Corrupt); }
        finally { Monitor.Exit(source); }

        RecordingReadResult Result(RecordingReadState state) => new(state, frames.AsReadOnly(), recording, null, profile);
    }

    // Produce the closed numeric representation before a streaming queue retains it.
    internal static HistoryFrame Project(string profile, HistoryFrame frame) => Project(profile, frame, out _);

    internal static HistoryFrame Project(string profile, HistoryFrame frame, out byte[] payload)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var catalog = Catalog(profile); var first = frame.Observations[0];
        ValidateFrame(frame, catalog, first.SessionId, first.TimestampFrequency, null);
        using var bytes = new MemoryStream();
        using (var json = new Utf8JsonWriter(bytes, new JsonWriterOptions { MaxDepth = 8 })) { WriteFrame(json, frame); json.Flush(); }
        if (bytes.Length > MaximumPayload) { throw new ArgumentException("RecordingFrameLimit"); }
        payload = bytes.ToArray();
        using var document = JsonDocument.Parse(payload, new JsonDocumentOptions { MaxDepth = 8 });
        return ReadFrame(document.RootElement, catalog, first.SessionId, first.TimestampFrequency);
    }

    internal static HistoryFrame DecodeFrame(byte[] payload, string profile, Guid session, long frequency)
    {
        if (payload.Length is < 1 or > MaximumPayload || session == Guid.Empty || frequency <= 0) { throw new ArgumentException("RecordingFrameInvalid"); }
        _ = StrictUtf8.GetCharCount(payload);
        using var document = JsonDocument.Parse(payload, new JsonDocumentOptions { MaxDepth = 8 });
        var catalog = Catalog(profile); var frame = ReadFrame(document.RootElement, catalog, session, frequency);
        ValidateFrame(frame, catalog, session, frequency, null); return frame;
    }

    internal static bool MonotonicLosses(RecordingLossCounters? prior, RecordingLossCounters current) => ValidLosses(current) &&
        (prior is null || current.ValidationRejected >= prior.ValidationRejected && current.QueueLost >= prior.QueueLost && current.Uncommitted >= prior.Uncommitted);

    // One owned worker only. Caller owns stream,per-frame durable flush,quota and lifetime.
    internal sealed class Encoder : IDisposable
    {
        private readonly Stream _stream;
        private readonly MetricCapability[] _catalog;
        private readonly Guid _recording, _session;
        private readonly long _frequency;
        private readonly IncrementalHash _hash;
        private readonly IncrementalHash _contentHash;
        private readonly byte[] _digest = new byte[32], _scratch = new byte[MaximumPayload], _envelope = new byte[EnvelopeSize];
        private HistoryFrame? _prior;
        private RecordingLossCounters? _losses;
        private long _ordinal;
        private int _frames, _payloadBytes;
        private bool _terminal;
        internal long BytesWritten { get; private set; }
        internal byte[]? FinalDigest { get; private set; }
        internal Encoder(Stream stream, string profile, Guid recording, Guid consent, HistoryFrame source)
        {
            _stream = stream; _catalog = Catalog(profile); var first = source.Observations[0];
            _recording = recording; _session = first.SessionId; _frequency = first.TimestampFrequency;
            _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            IncrementalHash? contentHash = null;
            try
            {
                _contentHash = contentHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                if (!stream.CanWrite || stream.Position != 0 || stream.Length != 0 || recording == Guid.Empty || consent == Guid.Empty)
                { throw new ArgumentException("RecordingEncoderInputInvalid"); }
                ValidateFrame(source, _catalog, _session, _frequency, null);
                stream.Write("NXLYREC1"u8); _contentHash.AppendData("NXLYREC1"u8); BytesWritten = 8;
                Emit(1, json => WriteStart(json, profile, recording, consent, first, _catalog));
            }
            catch { _hash.Dispose(); contentHash?.Dispose(); throw; }
        }
        internal void Append(HistoryFrame frame, RecordingLossCounters losses, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (_terminal || _frames == InMemoryHistoryBuffer.MaximumFrames || !MonotonicLosses(_losses, losses))
            { throw new ArgumentException("RecordingEncoderStateInvalid"); }
            ValidateFrame(frame, _catalog, _session, _frequency, _prior);
            if (frame.PayloadBytes > InMemoryHistoryBuffer.MaximumPayloadBytes - _payloadBytes) { throw new ArgumentException("RecordingFrameLimit"); }
            try
            {
                Emit(2, json => WriteFrame(json, frame));
                var dataOrdinal = _ordinal - 1; var dataDigest = Convert.ToHexString(_digest);
                Emit(3, json => WriteCheckpoint(json, _recording, _session, frame, _frames + 1, losses, dataOrdinal, dataDigest));
                _frames++; _payloadBytes += frame.PayloadBytes; _prior = frame; _losses = losses;
            }
            catch { _terminal = true; throw; }
        }
        internal void Complete(RecordingLossCounters losses, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (_terminal || _prior is null || !MonotonicLosses(_losses, losses)) { throw new ArgumentException("RecordingEncoderStateInvalid"); }
            _terminal = true;
            Emit(4, json => WriteCheckpoint(json, _recording, _session, _prior, _frames, losses));
            FinalDigest = _contentHash.GetHashAndReset();
        }
        private void Emit(byte kind, Action<Utf8JsonWriter> write)
        {
            using var payload = new MemoryStream(_scratch, 0, _scratch.Length, true, true); payload.SetLength(0);
            using (var json = new Utf8JsonWriter(payload, new JsonWriterOptions { MaxDepth = 8 })) { write(json); json.Flush(); }
            var length = checked((int)payload.Length);
            if (length is < 1 or > MaximumPayload || BytesWritten > MaximumBytes - EnvelopeSize - length) { throw new IOException("RecordingEncodedLimit"); }
            _envelope.AsSpan().Clear(); BinaryPrimitives.WriteUInt32LittleEndian(_envelope, (uint)length); _envelope[4] = kind;
            BinaryPrimitives.WriteUInt16LittleEndian(_envelope.AsSpan(6), 1); BinaryPrimitives.WriteInt64LittleEndian(_envelope.AsSpan(8), _ordinal++);
            _hash.AppendData(_envelope.AsSpan(0, 16)); _hash.AppendData(_digest); _hash.AppendData(_scratch.AsSpan(0, length));
            _hash.GetHashAndReset(_digest); _digest.CopyTo(_envelope, 16);
            _stream.Write(_envelope); _stream.Write(_scratch, 0, length);
            _contentHash.AppendData(_envelope); _contentHash.AppendData(_scratch.AsSpan(0, length));
            BytesWritten += EnvelopeSize + length;
        }
        public void Dispose() { _terminal = true; _hash.Dispose(); _contentHash.Dispose(); Array.Clear(_scratch); }
    }

    private static MetricCapability[] Catalog(string? profile) => profile switch
    {
        CollectorProfile.CpuRamName => WindowsObservationProvider.CpuMemoryCapabilities.OrderBy(cap => cap.MetricId, StringComparer.Ordinal).ToArray(),
        CollectorProfile.CombinedName => WindowsObservationProvider.CpuMemoryPowerCapabilities.Concat(WindowsObservationProvider.VolumeSpaceCapabilities)
            .Concat(WindowsObservationProvider.PhysicalMemoryDetailsCapabilities).OrderBy(cap => cap.MetricId, StringComparer.Ordinal).ToArray(),
        _ => throw new UnsupportedProfileException(),
    };

    private static void ValidateFrame(HistoryFrame frame, MetricCapability[] catalog, Guid session, long frequency, HistoryFrame? previous)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (frame.Observations.Count != catalog.Length) { throw new ArgumentException("RecordingCatalogMismatch"); }
        for (var index = 0; index < catalog.Length; index++)
        {
            var item = frame.Observations[index];
            if (item.Capability != catalog[index] || item.SessionId != session || item.TimestampFrequency != frequency || item.ProviderId != WindowsObservationProvider.ProviderId || item.ProviderVersion != Version || item.DeviceAlias != frame.Observations[0].DeviceAlias)
            { throw new ArgumentException("RecordingSourceMismatch"); }
        }
        if (previous is not null && (frame.Sequence <= previous.Sequence || frame.CaptureStarted < previous.CaptureCompleted || frame.Observations[0].DiscardedReadCount < previous.Observations[0].DiscardedReadCount || frame.Observations[0].DeviceAlias != previous.Observations[0].DeviceAlias))
        { throw new ArgumentException("RecordingSequenceMismatch"); }
    }

    private static string? Reason(string? raw) => raw switch
    {
        null => null,
        "CpuWarmupRequired" or "CounterReset" or "CpuNoCounterProgress" or "ProcessorGroupScopeUnsupported" or "SourceStale" or
        "BatteryAbsent" or "BatteryPercentageUnknown" or "BatteryStatusUnknown" or "AcStatusUnknown" or "ProviderReasonRedacted" => raw,
        _ => "ProviderReasonRedacted",
    };

    private static bool ValidLosses(RecordingLossCounters losses) => losses.ValidationRejected >= 0 && losses.QueueLost >= 0 && losses.Uncommitted >= 0;
    private static void WriteStart(Utf8JsonWriter json, string profile, Guid recording, Guid consent, MetricObservation first, MetricCapability[] catalog)
    {
        json.WriteStartObject(); json.WriteNumber("schema", 3); json.WriteNumber("policy", 1);
        json.WriteString("recording", recording); json.WriteString("consent", consent); json.WriteString("session", first.SessionId);
        json.WriteString("alias", "device-1"); json.WriteString("provider", WindowsObservationProvider.ProviderId); json.WriteString("version", Version);
        json.WriteString("profile", profile); json.WriteNumber("frequency", first.TimestampFrequency); json.WriteStartArray("catalog");
        foreach (var cap in catalog)
        {
            json.WriteStartObject(); json.WriteString("metric", cap.MetricId); json.WriteString("unit", cap.Unit);
            json.WriteString("api", cap.Api); json.WriteString("scope", cap.Scope); json.WriteEndObject();
        }
        json.WriteEndArray(); json.WriteEndObject();
    }

    private static void WriteFrame(Utf8JsonWriter json, HistoryFrame frame)
    {
        json.WriteStartObject(); json.WriteNumber("sequence", frame.Sequence); json.WriteNumber("discarded", frame.Observations[0].DiscardedReadCount);
        json.WriteStartArray("observations");
        foreach (var item in frame.Observations)
        {
            json.WriteStartObject(); json.WriteString("metric", item.Capability.MetricId);
            json.WriteNumber("start", item.CaptureStarted); json.WriteNumber("end", item.CaptureCompleted);
            json.WriteString("utc", item.Measurement.TimestampUtc);
            if (item.IntervalTicks is { } interval) { json.WriteNumber("interval", interval); } else { json.WriteNull("interval"); }
            if (item.Measurement.Value is { } value) { json.WriteNumber("value", value); } else { json.WriteNull("value"); }
            json.WriteNumber("quality", (int)item.Measurement.Quality); json.WriteString("reason", Reason(item.Measurement.Reason)); json.WriteEndObject();
        }
        json.WriteEndArray(); json.WritePropertyName("sources");
        if (frame.Sources is { } sources) { json.WriteRawValue(sources.Encoded.Span); } else { json.WriteNullValue(); }
        json.WriteEndObject();
    }

    private static void WriteCheckpoint(Utf8JsonWriter json, Guid recording, Guid session, HistoryFrame frame, int count, RecordingLossCounters losses, long? ordinal = null, string? digest = null)
    {
        json.WriteStartObject(); json.WriteString("recording", recording); json.WriteString("session", session); json.WriteNumber("sequence", frame.Sequence);
        json.WriteNumber("frames", count); json.WriteNumber("sourceDiscarded", frame.Observations[0].DiscardedReadCount);
        json.WriteNumber("validationRejected", losses.ValidationRejected); json.WriteNumber("queueLost", losses.QueueLost); json.WriteNumber("uncommitted", losses.Uncommitted);
        if (ordinal is { } value) { json.WriteNumber("dataOrdinal", value); json.WriteString("dataDigest", digest); }
        json.WriteEndObject();
    }

    private static RecordingLossCounters Checkpoint(JsonElement root, Guid recording, Guid session, HistoryFrame frame, int count)
    {
        var losses = new RecordingLossCounters(root.GetProperty("validationRejected").GetInt64(), root.GetProperty("queueLost").GetInt64(), root.GetProperty("uncommitted").GetInt64());
        if (NonemptyGuid(root, "recording") != recording || NonemptyGuid(root, "session") != session || root.GetProperty("sequence").GetInt64() != frame.Sequence || root.GetProperty("frames").GetInt32() != count || root.GetProperty("sourceDiscarded").GetInt64() != frame.Observations[0].DiscardedReadCount || !ValidLosses(losses))
        { throw new ArgumentException("RecordingCheckpointMismatch"); }
        return losses;
    }

    private static HistoryFrame ReadFrame(JsonElement root, MetricCapability[] catalog, Guid session, long frequency, int schema = 3)
    {
        if (schema == 1) { Fields(root, "sequence", "discarded", "observations"); }
        else { Fields(root, "sequence", "discarded", "observations", "sources"); }
        var sequence = root.GetProperty("sequence").GetInt64(); var discarded = root.GetProperty("discarded").GetInt64();
        var values = root.GetProperty("observations");
        if (values.GetArrayLength() != catalog.Length) { throw new ArgumentException("RecordingCatalogMismatch"); }
        var observations = new MetricObservation[catalog.Length];
        for (var index = 0; index < observations.Length; index++)
        {
            var value = values[index]; var cap = catalog[index];
            Fields(value, "metric", "start", "end", "utc", "interval", "value", "quality", "reason");
            var reason = value.GetProperty("reason").GetString(); var utc = value.GetProperty("utc").GetDateTimeOffset();
            if (value.GetProperty("metric").GetString() != cap.MetricId || reason != Reason(reason) || utc.Offset != TimeSpan.Zero)
            { throw new ArgumentException("RecordingObservationInvalid"); }
            var number = value.GetProperty("value"); var interval = value.GetProperty("interval");
            observations[index] = new(session, "device-1", Version, cap, sequence, value.GetProperty("start").GetInt64(), value.GetProperty("end").GetInt64(), frequency,
                interval.ValueKind == JsonValueKind.Null ? null : interval.GetInt64(), discarded,
                new(cap.MetricId, number.ValueKind == JsonValueKind.Null ? null : number.GetDouble(), cap.Unit, utc, WindowsObservationProvider.ProviderId,
                    (MeasurementQuality)value.GetProperty("quality").GetInt32(), reason));
        }
        if (HistoryFrame.TryCreate(observations, catalog, out var frame) != HistoryResult.Accepted) { throw new ArgumentException("RecordingFrameInvalid"); }
        if (schema >= 2 && root.GetProperty("sources") is { ValueKind: not JsonValueKind.Null } sources)
        {
            var context = HistorySources.Read(sources, frame!);
            if (schema == 2 && context.Counters?.Readings.Any(r => PerformanceCounterReading.IsNativeGpu(r.Kind) || PerformanceCounterReading.IsCardSensor(r.Kind) || PerformanceCounterReading.IsEnvironmentSensor(r.Kind)) == true)
            { throw new ArgumentException("RecordingSchemaKindMismatch"); }
            if (frame!.TryAttachSources(context.Inventory, context.Counters, context.Storage, context.CounterState, out var attached) != HistoryResult.Accepted)
            { throw new ArgumentException("RecordingSourcesInvalid"); }
            frame = attached;
        }
        return frame!;
    }

    private static bool ValidCatalog(JsonElement element, MetricCapability[] catalog)
    {
        if (element.GetArrayLength() != catalog.Length) { return false; }
        for (var index = 0; index < catalog.Length; index++)
        {
            var value = element[index]; var cap = catalog[index]; Fields(value, "metric", "unit", "api", "scope");
            if (value.GetProperty("metric").GetString() != cap.MetricId || value.GetProperty("unit").GetString() != cap.Unit || value.GetProperty("api").GetString() != cap.Api || value.GetProperty("scope").GetString() != cap.Scope) { return false; }
        }
        return true;
    }

    private static Guid NonemptyGuid(JsonElement root, string name)
    {
        var value = root.GetProperty(name).GetGuid();
        if (value == Guid.Empty) { throw new ArgumentException("RecordingIdentityInvalid"); }
        return value;
    }

    internal static void Fields(JsonElement root, params string[] fields)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in root.EnumerateObject())
        {
            if (!fields.Contains(property.Name, StringComparer.Ordinal) || !seen.Add(property.Name)) { throw new ArgumentException("RecordingFieldsInvalid"); }
        }
        if (seen.Count != fields.Length) { throw new ArgumentException("RecordingFieldsMissing"); }
    }

    private sealed class UnsupportedProfileException : Exception;
}
