using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Nexalyt.Contracts;
using Nexalyt.Domain;

namespace Nexalyt.Modules.Telemetry;

internal enum RecordingReadState { VerifiedInMemory, Incomplete, Corrupt, Unsupported, LimitExceeded, IoFailure }
internal sealed record RecordingLossCounters(long ValidationRejected, long QueueLost, long Uncommitted);
internal sealed record RecordingReadResult(RecordingReadState State, IReadOnlyList<HistoryFrame> Frames,
    Guid RecordingId, RecordingLossCounters? Losses);

// ADR0014 format only. Caller exclusively owns the memory stream; no file authority, durability or app activation.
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
            if (recordingId == Guid.Empty || consentReference == Guid.Empty || frames.Count is < 1 or > InMemoryHistoryBuffer.MaximumFrames || !ValidLosses(losses))
            { throw new ArgumentException("RecordingInputInvalid"); }
            frames = frames.ToArray(); // Snapshot the bounded reference list before validation/encoding.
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
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var previousDigest = new byte[32];
            var scratch = new byte[MaximumPayload];
            var envelope = new byte[EnvelopeSize];
            long ordinal = 0;
            destination.Write("NXLYREC1"u8);
            Emit(1, json => WriteStart(json, profile, recordingId, consentReference, first, catalog));
            for (var index = 0; index < frames.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var frame = frames[index];
                Emit(2, json => WriteFrame(json, frame));
                var dataOrdinal = ordinal - 1;
                var dataDigest = Convert.ToHexString(previousDigest);
                Emit(3, json => WriteCheckpoint(json, recordingId, first.SessionId, frame, index + 1, losses, dataOrdinal, dataDigest));
            }
            cancellationToken.ThrowIfCancellationRequested();
            Emit(4, json => WriteCheckpoint(json, recordingId, first.SessionId, frames[^1], frames.Count, losses));

            void Emit(byte kind, Action<Utf8JsonWriter> write)
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var payload = new MemoryStream(scratch, 0, scratch.Length, true, true);
                payload.SetLength(0);
                using (var json = new Utf8JsonWriter(payload, new JsonWriterOptions { MaxDepth = 8 })) { write(json); json.Flush(); }
                var length = checked((int)payload.Length);
                if (length is < 1 or > MaximumPayload || destination.Length > MaximumBytes - EnvelopeSize - length)
                { throw new IOException("RecordingEncodedLimit"); }
                envelope.AsSpan().Clear();
                BinaryPrimitives.WriteUInt32LittleEndian(envelope, (uint)length);
                envelope[4] = kind;
                BinaryPrimitives.WriteUInt16LittleEndian(envelope.AsSpan(6), 1);
                BinaryPrimitives.WriteInt64LittleEndian(envelope.AsSpan(8), ordinal++);
                hash.AppendData(envelope.AsSpan(0, 16)); hash.AppendData(previousDigest); hash.AppendData(scratch.AsSpan(0, length));
                hash.GetHashAndReset(previousDigest);
                previousDigest.CopyTo(envelope, 16);
                destination.Write(envelope); destination.Write(scratch, 0, length);
            }
        }
        finally { Monitor.Exit(destination); }
    }

    internal static RecordingReadResult Read(MemoryStream source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        if (!Monitor.TryEnter(source)) { throw new InvalidOperationException("RecordingStreamBusy"); }
        var frames = new List<HistoryFrame>();
        Guid recording = Guid.Empty;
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
            long frequency = 0;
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
                        if (root.GetProperty("schema").GetInt32() != 1 || root.GetProperty("policy").GetInt32() != 1)
                        { return Result(RecordingReadState.Unsupported); }
                        recording = NonemptyGuid(root, "recording"); _ = NonemptyGuid(root, "consent"); session = NonemptyGuid(root, "session");
                        if (root.GetProperty("alias").GetString() != "device-1" || root.GetProperty("provider").GetString() != WindowsObservationProvider.ProviderId || root.GetProperty("version").GetString() != Version)
                        { return Result(RecordingReadState.Corrupt); }
                        catalog = Catalog(root.GetProperty("profile").GetString());
                        frequency = root.GetProperty("frequency").GetInt64();
                        if (frequency <= 0 || !ValidCatalog(root.GetProperty("catalog"), catalog)) { return Result(RecordingReadState.Corrupt); }
                        break;
                    case 2 when catalog is not null && pending is null:
                        if (frames.Count == InMemoryHistoryBuffer.MaximumFrames) { return Result(RecordingReadState.LimitExceeded); }
                        pending = ReadFrame(root, catalog, session, frequency);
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
                        if (expectedLosses is not null && losses != expectedLosses) { return Result(RecordingReadState.Corrupt); }
                        expectedLosses = losses;
                        frames.Add(pending); retainedBytes += pending.PayloadBytes; pending = null;
                        break;
                    case 4 when catalog is not null && pending is null && frames.Count > 0:
                        Fields(root, "recording", "session", "sequence", "frames", "sourceDiscarded", "validationRejected", "queueLost", "uncommitted");
                        if (Checkpoint(root, recording, session, frames[^1], frames.Count) != expectedLosses || source.ReadByte() != -1)
                        { return Result(RecordingReadState.Corrupt); }
                        return new(RecordingReadState.VerifiedInMemory, frames.AsReadOnly(), recording, expectedLosses);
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

        RecordingReadResult Result(RecordingReadState state) => new(state, frames.AsReadOnly(), recording, null);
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
        json.WriteStartObject(); json.WriteNumber("schema", 1); json.WriteNumber("policy", 1);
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
        json.WriteEndArray(); json.WriteEndObject();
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

    private static HistoryFrame ReadFrame(JsonElement root, MetricCapability[] catalog, Guid session, long frequency)
    {
        Fields(root, "sequence", "discarded", "observations");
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

    private static void Fields(JsonElement root, params string[] fields)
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
