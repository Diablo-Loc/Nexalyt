using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Contracts;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
public sealed class RecordingCodecTests
{
    private static readonly Guid Session = new("3d5d8155-b57a-45bc-8b36-14d26a2526ae");
    private static readonly Guid Recording = new("3422d5a1-0f19-4870-8649-1a7411eaaf02");
    private static readonly Guid Consent = new("098c3bcb-7015-4daa-b3b1-bd5b9f7fc173");
    private static readonly RecordingLossCounters Losses = new(2, 3, 4);

    [TestMethod]
    public void RoundTripPreservesZeroMissingSyntheticAndSourceTimingWithPrivacyProjection()
    {
        var frames = new[] { Frame(1, 0), Frame(3, null, MeasurementQuality.Unavailable, "private-CANARY-path-user-serial"), Frame(4, -0.0, MeasurementQuality.Synthetic, "private-CANARY-reason") };
        using var stream = Encode(frames);
        var bytes = stream.ToArray();
        Assert.IsFalse(Encoding.UTF8.GetString(bytes).Contains("CANARY", StringComparison.Ordinal));
        Assert.IsFalse(Encoding.UTF8.GetString(bytes).Contains("private-alias", StringComparison.Ordinal));
        Assert.AreEqual("NXLYREC1", Encoding.ASCII.GetString(bytes, 0, 8));
        var result = RecordingCodec.Read(stream);
        Assert.AreEqual(RecordingReadState.VerifiedInMemory, result.State);
        Assert.AreEqual(Recording, result.RecordingId);
        Assert.AreEqual(Losses, result.Losses);
        Assert.AreEqual(3, result.Frames.Count);
        for (var index = 0; index < frames.Length; index++)
        {
            var expected = frames[index].Observations[0]; var actual = result.Frames[index].Observations[0];
            Assert.AreEqual(expected.Sequence, actual.Sequence);
            Assert.AreEqual(expected.CaptureStarted, actual.CaptureStarted);
            Assert.AreEqual(expected.CaptureCompleted, actual.CaptureCompleted);
            Assert.AreEqual(expected.IntervalTicks, actual.IntervalTicks);
            Assert.AreEqual(expected.Measurement.TimestampUtc, actual.Measurement.TimestampUtc);
            Assert.AreEqual(expected.Measurement.Quality, actual.Measurement.Quality);
            Assert.AreEqual(expected.Measurement.Value, actual.Measurement.Value);
            Assert.AreEqual(expected.SessionId, actual.SessionId);
            Assert.AreEqual(expected.ProviderId, actual.ProviderId);
            Assert.AreEqual(expected.Capability, actual.Capability);
            Assert.AreEqual("device-1", actual.DeviceAlias);
        }
        Assert.AreEqual("ProviderReasonRedacted", result.Frames[1].Observations[0].Measurement.Reason);
        Assert.AreEqual("ProviderReasonRedacted", result.Frames[2].Observations[0].Measurement.Reason);
        Assert.AreEqual(BitConverter.DoubleToInt64Bits(-0.0), BitConverter.DoubleToInt64Bits(result.Frames[2].Observations[0].Measurement.Value!.Value));
        Assert.IsTrue(stream.CanRead); // Caller still owns it.
    }

    [TestMethod]
    public void IndependentEnvelopeVerificationCoversMetadataPreviousDigestAndPayload()
    {
        using var stream = Encode([Frame(1)]); var bytes = stream.ToArray();
        var previous = new byte[32]; var offset = 8; long ordinal = 0;
        foreach (var kind in new byte[] { 1, 2, 3, 4 })
        {
            var size = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset));
            Assert.IsTrue(size is >= 1 and <= 65536);
            Assert.AreEqual(kind, bytes[offset + 4]); Assert.AreEqual((byte)0, bytes[offset + 5]);
            Assert.AreEqual((ushort)1, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset + 6)));
            Assert.AreEqual(ordinal++, BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(offset + 8)));
            var material = bytes.AsSpan(offset, 16).ToArray().Concat(previous).Concat(bytes.AsSpan(offset + 48, size).ToArray()).ToArray();
            previous = SHA256.HashData(material);
            CollectionAssert.AreEqual(previous, bytes.AsSpan(offset + 16, 32).ToArray()); offset += 48 + size;
        }
        Assert.AreEqual(bytes.Length, offset);
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(5, 0)]
    [DataRow(8, 0)]
    [DataRow(56, 0)]
    [DataRow(-1, 1)]
    [DataRow(-2, 0)]
    public void TornTailOnlyExposesFullyValidatedDataCommitPairs(int cut, int expectedFrames)
    {
        using var original = Encode([Frame(1)]); var bytes = original.ToArray();
        var boundaries = Boundaries(bytes);
        if (cut == -1) { cut = bytes.Length - 1; }
        if (cut == -2) { cut = boundaries[2]; } // Data is complete, Commit absent.
        using var source = new MemoryStream(bytes[..cut]); var result = RecordingCodec.Read(source);
        Assert.AreEqual(RecordingReadState.Incomplete, result.State);
        Assert.AreEqual(expectedFrames, result.Frames.Count);
        Assert.IsNull(result.Losses); // No completed session or recovered acknowledgement claim.
    }

    [TestMethod]
    [DataRow("prefix")]
    [DataRow("digest")]
    [DataRow("payload")]
    [DataRow("ordinal")]
    [DataRow("length-zero")]
    [DataRow("length-large")]
    [DataRow("trailing")]
    public void CorruptionIsRejectedWithoutSearchingForAValidSuffix(string fault)
    {
        using var original = Encode([Frame(1), Frame(2)]); var bytes = original.ToArray();
        var boundary = Boundaries(bytes); var data = boundary[1];
        switch (fault)
        {
            case "prefix": bytes[0] ^= 1; break;
            case "digest": bytes[data + 16] ^= 1; break;
            case "payload": bytes[data + 60] ^= 1; break;
            case "ordinal": bytes[data + 8] ^= 1; break;
            case "length-zero": BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(data), 0); break;
            case "length-large": BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(data), uint.MaxValue); break;
            case "trailing": bytes = [.. bytes, 0]; break;
        }
        using var source = new MemoryStream(bytes); var result = RecordingCodec.Read(source);
        Assert.AreEqual(RecordingReadState.Corrupt, result.State);
        if (fault != "trailing") { Assert.AreEqual(0, result.Frames.Count); }
    }

    [TestMethod]
    [DataRow("duplicate")]
    [DataRow("unknown")]
    [DataRow("catalog")]
    [DataRow("profile")]
    [DataRow("schema")]
    [DataRow("alias")]
    [DataRow("reason")]
    [DataRow("checkpoint")]
    [DataRow("counter")]
    [DataRow("null-value")]
    [DataRow("quality")]
    [DataRow("utc-offset")]
    [DataRow("depth")]
    [DataRow("utf8")]
    public void RecomputedHashesDoNotBypassClosedSchemasPrivacyOrSemanticValidation(string fault)
    {
        using var original = Encode([Frame(1)]);
        var payloads = Payloads(original.ToArray());
        var start = JsonNode.Parse(payloads[0])!; var data = JsonNode.Parse(payloads[1])!; var commit = JsonNode.Parse(payloads[2])!;
        switch (fault)
        {
            case "duplicate": payloads[0] = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(payloads[0]).Replace("\"schema\":3", "\"schema\":3,\"schema\":3", StringComparison.Ordinal)); break;
            case "unknown": start["host"] = "PRIVATE-CANARY"; break;
            case "catalog": start["catalog"]![0]!["unit"] = "PRIVATE-CANARY"; break;
            case "profile": start["profile"] = "PRIVATE-CANARY"; break;
            case "schema": start["schema"] = 999; break;
            case "alias": start["alias"] = "PRIVATE-CANARY"; break;
            case "reason": data["observations"]![0]!["reason"] = "PRIVATE-CANARY"; break;
            case "checkpoint": commit["sequence"] = 77; break;
            case "counter": commit["queueLost"] = -1; break;
            case "null-value": data["observations"]![0]!["value"] = null; break;
            case "quality": data["observations"]![0]!["quality"] = 99; break;
            case "utc-offset": data["observations"]![0]!["utc"] = "2026-11-13T10:00:00+07:00"; break;
            case "depth": payloads[0] = Encoding.UTF8.GetBytes("{\"schema\":[[[[[[[[[0]]]]]]]]]}"); break;
            case "utf8": payloads[0] = [.. payloads[0][..^1], 0xFF, (byte)'}']; break;
        }
        if (fault is not ("duplicate" or "depth" or "utf8")) { payloads[0] = Encoding.UTF8.GetBytes(start.ToJsonString()); }
        payloads[1] = Encoding.UTF8.GetBytes(data.ToJsonString()); payloads[2] = Encoding.UTF8.GetBytes(commit.ToJsonString());
        using var source = Rechain(payloads); var result = RecordingCodec.Read(source);
        Assert.AreEqual(fault is "profile" or "schema" ? RecordingReadState.Unsupported : RecordingReadState.Corrupt, result.State);
        Assert.AreEqual(0, result.Frames.Count);
    }

    [TestMethod]
    public void RejectsUnreviewedSourceBeforeWritingAndNeverOverwritesExistingBytes()
    {
        using var target = new MemoryStream();
        Assert.ThrowsExactly<ArgumentException>(() => RecordingCodec.Write(target, [Frame(1, provider: "private-host-CANARY")], CollectorProfile.CpuRamName, Recording, Consent, Losses));
        Assert.AreEqual(0L, target.Length);
        target.WriteByte(42); target.Position = 0;
        Assert.ThrowsExactly<InvalidOperationException>(() => RecordingCodec.Write(target, [Frame(1)], CollectorProfile.CpuRamName, Recording, Consent, Losses));
        CollectionAssert.AreEqual(new byte[] { 42 }, target.ToArray());
    }

    [TestMethod]
    public void MaximumFrameCountIsBoundedAndCancellationHasNoDeferredWork()
    {
        using var encoded = Encode(Enumerable.Range(1, 300).Select(i => Frame(i)).ToArray());
        Assert.IsTrue(encoded.Length <= RecordingCodec.MaximumBytes);
        Assert.AreEqual(300, RecordingCodec.Read(encoded).Frames.Count);
        using var target = new MemoryStream();
        Assert.ThrowsExactly<ArgumentException>(() => RecordingCodec.Write(target, Enumerable.Range(1, 301).Select(i => Frame(i)).ToArray(), CollectorProfile.CpuRamName, Recording, Consent, Losses));
        Assert.AreEqual(0L, target.Length);
        Assert.ThrowsExactly<OperationCanceledException>(() => RecordingCodec.Write(target, [Frame(1)], CollectorProfile.CpuRamName, Recording, Consent, Losses, new(true)));
        Assert.AreEqual(0L, target.Length);
        encoded.Position = 0;
        Assert.ThrowsExactly<OperationCanceledException>(() => RecordingCodec.Read(encoded, new(true)));
        Assert.AreEqual(0L, encoded.Position);
    }

    [TestMethod]
    public void ShortReadsAndMidWriteFaultsPreservePartialBytesAndDoNotDisposeCallerStream()
    {
        using var good = Encode([Frame(1)]);
        using var shortReads = new ShortReadMemoryStream(good.ToArray());
        Assert.AreEqual(RecordingReadState.VerifiedInMemory, RecordingCodec.Read(shortReads).State);
        using var broken = new FaultMemoryStream();
        Assert.ThrowsExactly<IOException>(() => RecordingCodec.Write(broken, [Frame(1)], CollectorProfile.CpuRamName, Recording, Consent, Losses));
        Assert.IsTrue(broken.Length > 0); Assert.IsTrue(broken.CanWrite);
        broken.Position = 0;
        Assert.AreEqual(RecordingReadState.Incomplete, RecordingCodec.Read(broken).State);
    }

    [TestMethod]
    public void CombinedCatalogAndExplicitLossCountersRoundTripWithoutCapturingDriveOrDeviceIdentity()
    {
        var catalog = WindowsObservationProvider.CpuMemoryPowerCapabilities.Concat(WindowsObservationProvider.VolumeSpaceCapabilities)
            .Concat(WindowsObservationProvider.PhysicalMemoryDetailsCapabilities).ToArray();
        var items = catalog.Select(cap => new MetricObservation(Session, "private-host-CANARY", "0.1.0-dev", cap, 9, 100, 120, 1000, null, 7,
            new(cap.MetricId, null, cap.Unit, DateTimeOffset.UnixEpoch, WindowsObservationProvider.ProviderId, MeasurementQuality.Unavailable, "CpuWarmupRequired"))).ToArray();
        Assert.AreEqual(HistoryResult.Accepted, HistoryFrame.TryCreate(items, catalog, out var frame));
        using var stream = new MemoryStream();
        RecordingCodec.Write(stream, [frame!], CollectorProfile.CombinedName, Recording, Consent, Losses); stream.Position = 0;
        var result = RecordingCodec.Read(stream);
        Assert.AreEqual(RecordingReadState.VerifiedInMemory, result.State);
        Assert.HasCount(10, result.Frames[0].Observations); Assert.AreEqual(Losses, result.Losses);
        Assert.IsTrue(result.Frames[0].Observations.All(item => item.Measurement.Value is null && item.Measurement.Reason == "CpuWarmupRequired" && item.DiscardedReadCount == 7));
        Assert.IsFalse(Encoding.UTF8.GetString(stream.ToArray()).Contains("CANARY", StringComparison.Ordinal));
    }

    [TestMethod]
    public void CommitDigestCannotReferToAnotherWellHashedDataRecord()
    {
        using var encoded = Encode([Frame(1)]); var payloads = Payloads(encoded.ToArray());
        var commit = JsonNode.Parse(payloads[2])!; commit["dataDigest"] = new string('0', 64);
        payloads[2] = Encoding.UTF8.GetBytes(commit.ToJsonString());
        using var modified = Rechain(payloads); var result = RecordingCodec.Read(modified);
        Assert.AreEqual(RecordingReadState.Corrupt, result.State); Assert.HasCount(0, result.Frames);
    }

    [TestMethod]
    public async Task IndependentSessionsHaveNoSharedDigestStateAndBusyStreamDoesNotQueue()
    {
        var work = Enumerable.Range(1, 8).Select(_ => Task.Run(() =>
        {
            using var stream = Encode([Frame(1), Frame(2)]);
            Assert.AreEqual(RecordingReadState.VerifiedInMemory, RecordingCodec.Read(stream).State);
        }));
        await Task.WhenAll(work);
        using var target = new MemoryStream();
        using var held = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        var owner = Task.Run(() => { lock (target) { held.Set(); release.Wait(); } });
        try
        {
            Assert.IsTrue(held.Wait(TimeSpan.FromSeconds(5)));
            Assert.ThrowsExactly<InvalidOperationException>(() => RecordingCodec.Write(target, [Frame(1)], CollectorProfile.CpuRamName, Recording, Consent, Losses));
        }
        finally { release.Set(); await owner; }
        Assert.AreEqual(0L, target.Length);
    }

    [TestMethod]
    public void IncrementalCommitsRecoverOnlyValidatedPrefixAndRejectDecreasingLosses()
    {
        using var stream = new MemoryStream();
        using (var encoder = new RecordingCodec.Encoder(stream, CollectorProfile.CpuRamName, Recording, Consent, Frame(0)))
        {
            encoder.Append(Frame(1), new(0, 0, 0), default);
            var firstCommitLength = stream.Length;
            encoder.Append(Frame(2), new(1, 2, 0), default);
            Assert.ThrowsExactly<ArgumentException>(() => encoder.Append(Frame(3), new(0, 2, 0), default));
            encoder.Complete(new(2, 3, 0), default);
            CollectionAssert.AreEqual(SHA256.HashData(stream.ToArray()), encoder.FinalDigest);
            using var prefix = new MemoryStream(stream.ToArray()[..(int)firstCommitLength]);
            var incomplete = RecordingCodec.Read(prefix);
            Assert.AreEqual(RecordingReadState.Incomplete, incomplete.State); Assert.HasCount(1, incomplete.Frames);
            Assert.IsNull(incomplete.Losses); // A valid commit prefix cannot prove missing-tail loss counts.
        }
        stream.Position = 0; var result = RecordingCodec.Read(stream);
        Assert.AreEqual(RecordingReadState.VerifiedInMemory, result.State); Assert.HasCount(2, result.Frames);
        Assert.AreEqual(new RecordingLossCounters(2, 3, 0), result.Losses);
    }

    [TestMethod]
    public void SchemaOneNumericRecordingsRemainReadableAfterSchemaTwoUpgrade()
    {
        using var current = Encode([Frame(1)]); var payloads = Payloads(current.ToArray());
        var header = JsonNode.Parse(payloads[0])!.AsObject(); header["schema"] = 1;
        var data = JsonNode.Parse(payloads[1])!.AsObject(); Assert.IsTrue(data.Remove("sources"));
        payloads[0] = Encoding.UTF8.GetBytes(header.ToJsonString()); payloads[1] = Encoding.UTF8.GetBytes(data.ToJsonString());
        using var legacy = Rechain(payloads, refreshDataDigest: true);
        var read = RecordingCodec.Read(legacy);
        Assert.AreEqual(RecordingReadState.VerifiedInMemory, read.State); Assert.HasCount(1, read.Frames);
        Assert.IsNull(read.Frames[0].Sources); Assert.AreEqual(25d, read.Frames[0].Observations[0].Measurement.Value);
    }

    [TestMethod]
    public void LegacySchemaTwoRemainsReadableButCannotSmuggleNewGpuKinds()
    {
        using var current = Encode([Frame(1)]); var legacyPayloads = Payloads(current.ToArray());
        var header = JsonNode.Parse(legacyPayloads[0])!; header["schema"] = 2;
        legacyPayloads[0] = Encoding.UTF8.GetBytes(header.ToJsonString());
        using var legacy = Rechain(legacyPayloads, refreshDataDigest: true);
        Assert.AreEqual(RecordingReadState.VerifiedInMemory, RecordingCodec.Read(legacy).State);

        var numeric = Frame(1); var owner = numeric.Observations[0];
        var reading = new PerformanceCounterReading(PerformanceCounterKind.NvidiaTemperature, "nvml-gpu-00",
            new("gpu.nvidia.temperature", 49, "°C", owner.Measurement.TimestampUtc, "NVIDIA.NVML/v1", MeasurementQuality.Measured));
        var counters = new PerformanceCounterSnapshot(owner.SessionId, owner.ProviderId, owner.Sequence, numeric.CaptureCompleted,
            numeric.CaptureCompleted + 1, owner.TimestampFrequency, owner.Measurement.TimestampUtc, MeasurementQuality.Measured, [reading]);
        Assert.AreEqual(HistoryResult.Accepted, numeric.TryAttachSources(null, counters, null, null, out var enriched));
        using var encoded = Encode([enriched!]); var payloads = Payloads(encoded.ToArray());
        header = JsonNode.Parse(payloads[0])!; header["schema"] = 2; payloads[0] = Encoding.UTF8.GetBytes(header.ToJsonString());
        using var wrongSchema = Rechain(payloads, refreshDataDigest: true);
        Assert.AreEqual(RecordingReadState.Corrupt, RecordingCodec.Read(wrongSchema).State);
    }

    private static HistoryFrame Frame(long sequence, double? value = 25, MeasurementQuality quality = MeasurementQuality.Measured, string? reason = null, string provider = WindowsObservationProvider.ProviderId)
    {
        var catalog = WindowsObservationProvider.CpuMemoryCapabilities;
        var observations = catalog.Select(cap => new MetricObservation(Session, "private-alias-CANARY", "0.1.0-dev", cap, sequence,
            sequence * 100, sequence * 100 + 10, 1000, 100, 0,
            new(cap.MetricId, value, cap.Unit, new DateTimeOffset(2026, 11, 13, 0, 0, 0, TimeSpan.Zero).AddTicks(sequence), provider, quality, reason))).ToArray();
        Assert.AreEqual(HistoryResult.Accepted, HistoryFrame.TryCreate(observations, catalog, out var frame)); return frame!;
    }

    private static MemoryStream Encode(HistoryFrame[] frames)
    {
        var stream = new MemoryStream(); RecordingCodec.Write(stream, frames, CollectorProfile.CpuRamName, Recording, Consent, Losses); stream.Position = 0; return stream;
    }

    private static List<int> Boundaries(byte[] bytes)
    {
        var result = new List<int>();
        for (var offset = 8; offset < bytes.Length; offset += 48 + (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset))) { result.Add(offset); }
        return result;
    }

    private static byte[][] Payloads(byte[] bytes) => Boundaries(bytes).Select(offset => bytes.AsSpan(offset + 48, (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset))).ToArray()).ToArray();

    // Independent fixture serializer deliberately recomputes every envelope, including malicious-but-well-hashed JSON.
    private static MemoryStream Rechain(byte[][] payloads, bool refreshDataDigest = false)
    {
        var result = new MemoryStream(); result.Write("NXLYREC1"u8); byte[] previous = new byte[32];
        for (var index = 0; index < payloads.Length; index++)
        {
            if (refreshDataDigest && index == 2)
            {
                var commit = JsonNode.Parse(payloads[index])!.AsObject(); commit["dataDigest"] = Convert.ToHexString(previous);
                payloads[index] = Encoding.UTF8.GetBytes(commit.ToJsonString());
            }
            var header = new byte[16]; BinaryPrimitives.WriteUInt32LittleEndian(header, (uint)payloads[index].Length);
            header[4] = (byte)(index + 1); BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(6), 1); BinaryPrimitives.WriteInt64LittleEndian(header.AsSpan(8), index);
            previous = SHA256.HashData(header.Concat(previous).Concat(payloads[index]).ToArray());
            result.Write(header); result.Write(previous); result.Write(payloads[index]);
        }
        result.Position = 0; return result;
    }

    private sealed class ShortReadMemoryStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override int Read(Span<byte> buffer) => base.Read(buffer[..Math.Min(buffer.Length, 3)]);
        public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(count, 3));
    }

    private sealed class FaultMemoryStream : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count)
        {
            if (Length > 8) { base.Write(buffer, offset, Math.Min(count, 10)); throw new IOException("InjectedWriteFault"); }
            base.Write(buffer, offset, count);
        }
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (Length > 8) { base.Write(buffer[..Math.Min(buffer.Length, 10)]); throw new IOException("InjectedWriteFault"); }
            base.Write(buffer);
        }
    }
}
