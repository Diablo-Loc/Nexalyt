using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Contracts;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
public sealed class HistorySourcesTests
{
    [TestMethod]
    public void OverviewDiskReadSurvivesCaptureButProcessIdentityNeverEntersHistory()
    {
        var frame = RecordingArchiveTests.Frame(1, 25);
        var owner = frame.Observations[0];
        var utc = owner.Measurement.TimestampUtc;
        var alias = PerformanceCounterReading.ProcessGpuAlias(owner.SessionId, 423, 123456);
        PerformanceCounterReading Create(PerformanceCounterKind kind, string key, double value)
        {
            var (metric, unit, source) = PerformanceCounterReading.Specification(kind);
            return new(kind, key, new(metric, value, unit, utc, source, MeasurementQuality.Synthetic));
        }

        var counters = new PerformanceCounterSnapshot(owner.SessionId, owner.ProviderId, owner.Sequence, owner.CaptureStarted,
            owner.CaptureCompleted, owner.TimestampFrequency, utc, MeasurementQuality.Synthetic,
            [Create(PerformanceCounterKind.OverviewProcessGpu, alias, 5), Create(PerformanceCounterKind.OverviewDiskRead, "disk-total", 100)]);
        Assert.AreEqual(HistoryResult.Accepted, frame.TryAttachSources(null, counters, null, null, out var attached));
        var capturedRate = attached!.Sources!.Counters!.Readings.Single();
        Assert.AreEqual(PerformanceCounterKind.OverviewDiskRead, capturedRate.Kind);
        var row = new Nexalyt.Desktop.PerformanceCounterRow(capturedRate);
        Assert.AreEqual("Tổng đọc các ổ vật lý", row.Name);
        Assert.AreEqual("MiB/s", row.Unit);
        Assert.AreEqual("< 0.01", row.ValueText);
        RecordingCodec.Project(CollectorProfile.CpuRamName, attached, out var encoded);
        Assert.DoesNotContain(alias, Encoding.UTF8.GetString(encoded));
    }
    [TestMethod]
    public void FullCounterInventoryAndHealthContextSurvivesRecordingWithSourceTimesAndPrivacy()
    {
        var frame = FrameWithSources(1, 256);
        Assert.AreEqual(256, frame.Sources!.Counters!.Readings.Count);
        Assert.AreEqual(120L, frame.CaptureCompleted);
        Assert.IsGreaterThan(RecordingArchiveTests.Frame(1, 25).PayloadBytes, frame.PayloadBytes);
        using var bytes = new MemoryStream();
        RecordingCodec.Write(bytes, [frame, FrameWithSources(2, 256)], CollectorProfile.CpuRamName, Guid.NewGuid(), Guid.NewGuid(), new(0, 0, 0));
        Assert.IsFalse(Encoding.UTF8.GetString(bytes.ToArray()).Contains("CANARY", StringComparison.Ordinal));
        bytes.Position = 0; var result = RecordingCodec.Read(bytes);
        Assert.AreEqual(RecordingReadState.VerifiedInMemory, result.State); Assert.HasCount(2, result.Frames);
        var restored = result.Frames[1]; var context = restored.Sources!;
        Assert.HasCount(256, context.Counters!.Readings); Assert.AreEqual(2L, context.Counters.Sequence);
        Assert.AreEqual(1L, context.Storage!.Sequence, "Startup health stays at original source capture,not each numeric sample.");
        Assert.AreEqual(20L, context.Inventory!.CaptureCompleted); Assert.IsTrue(context.InventoryNamesOmitted);
        Assert.AreEqual("Description omitted from recording", context.Inventory.Adapters[0].Name);
        Assert.AreEqual(0d, context.Counters.Readings[0].Measurement.Value);
        Assert.IsNull(context.Counters.Readings[1].Measurement.Value);
        Assert.AreEqual(MeasurementQuality.Unavailable, context.Counters.Readings[1].Measurement.Quality);
        Assert.AreEqual(220L, restored.CaptureCompleted);
        Assert.AreEqual(frame.Sources!.Storage!.Observations[0].Measurement.TimestampUtc, context.Storage.Observations[0].Measurement.TimestampUtc);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task WindowsVolumeHealthPreservesSourceAndOriginalStartupTime(bool direct)
    {
        var numeric = RecordingArchiveTests.Frame(1, 25);
        var owner = numeric.Observations[0];
        var cap = (direct ? StorageHealthSnapshot.WindowsDirectDiskCapabilities : StorageHealthSnapshot.WindowsCapabilities)[0];
        var alias = direct ? StorageHealthSnapshot.WindowsDirectDiskAlias : StorageHealthSnapshot.WindowsAlias;
        var clock = owner.Measurement.TimestampUtc;
        MetricObservation Create(double code) => new(owner.SessionId, alias,
            StorageHealthSnapshot.WindowsProviderVersion, cap, owner.Sequence, owner.CaptureStarted, owner.CaptureCompleted,
            owner.TimestampFrequency, null, 0, new(cap.MetricId, code, cap.Unit, clock, StorageHealthSnapshot.WindowsProviderId,
                MeasurementQuality.Synthetic));
        WindowsPhysicalDiskDetails? details = direct ? new("Drive-model CANARY", 512_000_000_000, 17) : null;
        var health = new StorageHealthSnapshot(owner.SessionId, owner.ProviderId, owner.Sequence, MeasurementQuality.Synthetic, [Create(0)], details);
        Assert.ThrowsExactly<ArgumentException>(() => new StorageHealthSnapshot(owner.SessionId, owner.ProviderId,
            owner.Sequence, MeasurementQuality.Synthetic, [Create(42)]));
        using var wire = new MemoryStream();
        await CollectorProtocol.WriteReplyAsync(wire, new(CollectorProtocol.Version, Guid.NewGuid(), numeric.Observations.ToArray(),
            StorageHealth: health), default);
        wire.Position = 0;
        var reply = await CollectorProtocol.ReadReplyAsync(wire, default);
        Assert.IsTrue(reply.StorageHealth!.IsWindowsVolume);
        Assert.AreEqual(details, reply.StorageHealth.WindowsPhysicalDisk);

        Assert.AreEqual(HistoryResult.Accepted, numeric.TryAttachSources(null, null, reply.StorageHealth, null, out var attached));
        using var bytes = new MemoryStream();
        RecordingCodec.Write(bytes, [attached!], CollectorProfile.CpuRamName, Guid.NewGuid(), Guid.NewGuid(), new(0, 0, 0));
        bytes.Position = 0;
        var result = RecordingCodec.Read(bytes);
        var restored = result.Frames.Single().Sources!.Storage!;
        Assert.IsTrue(restored.IsWindowsVolume);
        Assert.AreEqual(clock, restored.Observations[0].Measurement.TimestampUtc);
        Assert.IsNull(restored.WindowsPhysicalDisk);
        Assert.IsFalse(Encoding.UTF8.GetString(bytes.ToArray()).Contains("CANARY", StringComparison.Ordinal));
        Assert.AreEqual(0d, restored.Observations[0].Measurement.Value);
        Assert.AreEqual(cap, restored.Observations[0].Capability);
        Assert.AreEqual(alias, restored.Observations[0].DeviceAlias);
    }

    [TestMethod]
    public async Task DiskHealthListUsesBoundedLiveTransportAndStaysOutsideRecordingContext()
    {
        var frame = RecordingArchiveTests.Frame(1, 25);
        var owner = frame.Observations[0];
        var observations = NvmeHealthDecoder.Project(default, owner.SessionId, StorageHealthSnapshot.MappedNvmeAlias,
            owner.Sequence, owner.CaptureStarted, owner.CaptureCompleted, owner.TimestampFrequency,
            owner.Measurement.TimestampUtc, MeasurementQuality.Measured);
        WindowsDiskStatus[] disks = [new(0, 17, 0, 512_000_000_000, "NVMe Model"),
            new(1, 17, 1, 1_000_000_000_000, "Second NVMe", new double?[] { 47, 100, 10, 2, 0, 1000, 5, 0 }),
            new(2, 1, null, 64_000_000_000)];
        var health = new StorageHealthSnapshot(owner.SessionId, owner.ProviderId, owner.Sequence,
            MeasurementQuality.Measured, observations, windowsDisks: disks, windowsVolumeDiskNumber: 0);
        Assert.ThrowsExactly<ArgumentException>(() => new StorageHealthSnapshot(owner.SessionId, owner.ProviderId,
            owner.Sequence, MeasurementQuality.Measured, observations, windowsDisks: [disks[0], disks[0]]));
        using var wire = new MemoryStream();
        await CollectorProtocol.WriteReplyAsync(wire, new(CollectorProtocol.Version, Guid.NewGuid(), frame.Observations.ToArray(),
            StorageHealth: health), default);
        wire.Position = 0;
        var reply = await CollectorProtocol.ReadReplyAsync(wire, default);
        var received = reply.StorageHealth!.WindowsDisks!;
        CollectionAssert.AreEqual(disks.Select(disk => disk with { Smart = null }).ToArray(),
            received.Select(disk => disk with { Smart = null }).ToArray());
        CollectionAssert.AreEqual(disks[1].Smart!.ToArray(), received[1].Smart!.ToArray());
        Assert.AreEqual(0u, reply.StorageHealth.WindowsVolumeDiskNumber);
        Assert.AreEqual(HistoryResult.Accepted, frame.TryAttachSources(null, null, reply.StorageHealth, null, out var attached));
        Assert.IsNull(attached!.Sources!.Storage!.WindowsDisks);
    }

    [TestMethod]
    public void ContextChargesHistoryCapacityAndChangesDuplicateIdentity()
    {
        var first = FrameWithSources(1, 12); var numeric = RecordingArchiveTests.Frame(1, 25);
        var buffer = new InMemoryHistoryBuffer(payloadByteLimit: first.PayloadBytes);
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(first));
        Assert.AreEqual(HistoryResult.Duplicate, buffer.TryAppend(FrameWithSources(1, 12)));
        var conflict = FrameWithSources(1, 12, firstReading: 1);
        Assert.AreEqual(first.PayloadBytes, conflict.PayloadBytes);
        Assert.AreEqual(HistoryResult.Conflict, buffer.TryAppend(conflict));
        RecordingCodec.Project(CollectorProfile.CpuRamName, first, out var encoded);
        using var wireFrame = JsonDocument.Parse(encoded);
        var sourceBytes = Encoding.UTF8.GetByteCount(wireFrame.RootElement.GetProperty("sources").GetRawText());
        Assert.AreEqual(numeric.PayloadBytes + sourceBytes + 11, first.PayloadBytes);
        Assert.AreEqual(HistoryResult.Conflict, buffer.TryAppend(numeric));
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryAppend(FrameWithSources(2, 12)));
        Assert.AreEqual(HistoryResult.Accepted, buffer.TryGetSnapshot(first.Observations[0].SessionId, 220, 1000, out var snapshot));
        Assert.HasCount(1, snapshot!.Frames); Assert.AreEqual(2L, snapshot.Frames[0].Sequence);
    }

    [TestMethod]
    public void BadOwnerPrivateStatusAndReattachmentAreRejectedWithoutMutatingTheNumericFrame()
    {
        var numeric = RecordingArchiveTests.Frame(1, 25); var good = FrameWithSources(1, 2);
        var c = good.Sources!.Counters!;
        var foreign = new PerformanceCounterSnapshot(Guid.NewGuid(), c.ProviderId, c.Sequence, c.CaptureStarted, c.CaptureCompleted,
            c.TimestampFrequency, c.TimestampUtc, c.SourceQuality, c.Readings);
        Assert.AreEqual(HistoryResult.InvalidFrame, numeric.TryAttachSources(null, foreign, null, null, out _));
        Assert.AreEqual(HistoryResult.InvalidFrame, numeric.TryAttachSources(null, null, null, "CANARY-private-status", out _));
        Assert.AreEqual(HistoryResult.InvalidFrame, good.TryAttachSources(null, null, null, null, out _));
        Assert.IsNull(numeric.Sources);
    }

    [TestMethod]
    public void ClosedSourceSchemaRejectsForgedFieldsAndSequenceInIpcBeforeAdmission()
    {
        var frame = FrameWithSources(1, 2); RecordingCodec.Project(CollectorProfile.CpuRamName, frame, out var bytes);
        var root = JsonNode.Parse(bytes)!.AsObject(); root["sources"]!["CANARY"] = true;
        Assert.ThrowsExactly<ArgumentException>(() => RecordingCodec.DecodeFrame(JsonSerializer.SerializeToUtf8Bytes(root), CollectorProfile.CpuRamName,
            frame.Observations[0].SessionId, 1000));
        root = JsonNode.Parse(bytes)!.AsObject(); root["sources"]!["counters"]!["sequence"] = 2;
        Assert.ThrowsExactly<ArgumentException>(() => RecordingCodec.DecodeFrame(JsonSerializer.SerializeToUtf8Bytes(root), CollectorProfile.CpuRamName,
            frame.Observations[0].SessionId, 1000));
    }

    [TestMethod]
    public void SupplementaryPayloadCannotBypassTheExisting64KiBFrameLimit()
    {
        var original = RecordingArchiveTests.Frame(1, 25).Observations[0];
        var catalog = Enumerable.Range(0, 48).Select(i => new MetricCapability($"bounded.metric.{i}", "B", new string('A', 64), new string('S', 64))).ToArray();
        var observations = catalog.Select(cap => new MetricObservation(original.SessionId, "bounded", original.ProviderVersion, cap,
            1, 100, 110, 1000, null, 0, new(cap.MetricId, 1, "B", original.Measurement.TimestampUtc, original.ProviderId,
                MeasurementQuality.Synthetic, new string('R', 512)))).ToArray();
        Assert.AreEqual(HistoryResult.Accepted, HistoryFrame.TryCreate(observations, catalog, out var large));
        var context = FrameWithSources(1, 256).Sources!;
        Assert.AreEqual(HistoryResult.FrameTooLarge, large!.TryAttachSources(null, context.Counters, null, null, out var rejected));
        Assert.IsNull(rejected); Assert.IsNull(large.Sources);
    }

    internal static HistoryFrame FrameWithSources(long sequence, int counters = 3, int firstReading = 0)
    {
        var numeric = RecordingArchiveTests.Frame(sequence, 25); var first = numeric.Observations[0];
        var utc = first.Measurement.TimestampUtc;
        var inventory = new GpuInventorySnapshot(first.SessionId, first.ProviderId, 10, 20, 1000, utc.AddSeconds(-sequence), MeasurementQuality.Synthetic,
            false, [new("adapter-0", "CANARY-private-driver-description", true, true, false)]);
        var readings = Enumerable.Range(0, counters).Select(i => new PerformanceCounterReading(PerformanceCounterKind.GpuEngineInstance,
            $"engine-instance-{i:D3}", new("gpu.engine.instance.utilization", i == 1 ? null : i == 0 ? firstReading : i % 100, "%", utc, "Windows.PDH/v1",
            i == 1 ? MeasurementQuality.Unavailable : MeasurementQuality.Synthetic, i == 1 ? "PdhCounterUnavailable" : null))).ToArray();
        var performance = new PerformanceCounterSnapshot(first.SessionId, first.ProviderId, sequence, sequence * 100, sequence * 100 + 20,
            1000, utc, MeasurementQuality.Synthetic, readings);
        var health = new StorageHealthSnapshot(first.SessionId, first.ProviderId, 1, MeasurementQuality.Synthetic,
            NvmeHealthDecoder.Project(default, first.SessionId, "nvme-slot-0", 1, 100, 105, 1000, utc.AddSeconds(1 - sequence), MeasurementQuality.Synthetic));
        Assert.AreEqual(HistoryResult.Accepted, numeric.TryAttachSources(inventory, performance, health, null, out var result)); return result!;
    }
}
