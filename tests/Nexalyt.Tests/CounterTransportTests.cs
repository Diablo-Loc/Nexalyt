using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Contracts;
using Nexalyt.Desktop;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
[DoNotParallelize]
public sealed class CounterTransportTests
{
    private static readonly MetricCapability Capability = new("fixture.value", "%", "supplied-only", "test-only");
    private static string Fixture => Path.Combine(AppContext.BaseDirectory, "CollectorFixture", "Nexalyt.CollectorFixture.exe");
    private static IsolatedObservationProvider Create(string mode, bool enabled = true) => new(Fixture,
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Fixture))), "fixture/" + mode,
        [Capability], TimeSpan.FromSeconds(5), enablePerformanceCounters: enabled);

    [TestMethod]
    public async Task AdapterMemoryRoundtripPreservesBytesQualityAndOpaqueIdentityWithinExistingFrame()
    {
        var reply = Reply(0); var prior = reply.PerformanceCounters!;
        PerformanceCounterReading[] readings = [
            new(PerformanceCounterKind.GpuDedicatedBytes, "gpu-memory-00", new("gpu.adapter.memory.dedicated.usage", 1048576, "B", prior.TimestampUtc, "Windows.PDH/v1", MeasurementQuality.Synthetic)),
            new(PerformanceCounterKind.GpuSharedBytes, "gpu-memory-00", new("gpu.adapter.memory.shared.usage", null, "B", prior.TimestampUtc, "Windows.PDH/v1", MeasurementQuality.Unavailable, "PdhCounterUnavailable"))];
        reply = reply with
        {
            PerformanceCounters = new(prior.SessionId, prior.ProviderId, prior.Sequence, prior.CaptureStarted,
            prior.CaptureCompleted, prior.TimestampFrequency, prior.TimestampUtc, prior.SourceQuality, readings)
        };
        using var stream = new MemoryStream(); await CollectorProtocol.WriteReplyAsync(stream, reply, default);
        Assert.IsTrue(stream.Length <= CollectorProtocol.MaximumMessageBytes + 4); stream.Position = 0;
        var actual = (await CollectorProtocol.ReadReplyAsync(stream, default)).PerformanceCounters!;
        Assert.HasCount(2, actual.Readings); Assert.AreEqual(prior.SessionId, actual.SessionId);
        Assert.AreEqual(prior.Sequence, actual.Sequence); Assert.AreEqual(prior.TimestampUtc, actual.TimestampUtc);
        Assert.AreEqual(PerformanceCounterKind.GpuDedicatedBytes, actual.Readings[0].Kind);
        Assert.AreEqual(1048576d, actual.Readings[0].Measurement.Value); Assert.AreEqual("B", actual.Readings[0].Measurement.Unit);
        Assert.AreEqual(MeasurementQuality.Synthetic, actual.Readings[0].Measurement.Quality);
        Assert.AreEqual(actual.Readings[0].Alias, actual.Readings[1].Alias);
        Assert.IsNull(actual.Readings[1].Measurement.Value); Assert.AreEqual("PdhCounterUnavailable", actual.Readings[1].Measurement.Reason);
        var json = JsonSerializer.SerializeToNode(reply)!;
        json["PerformanceCounters"]!["Readings"]![0]!["Kind"] = 999;
        using var invalid = Framed(json.ToJsonString());
        await Assert.ThrowsAsync<ArgumentException>(async () => await CollectorProtocol.ReadReplyAsync(invalid, default));
    }

    [TestMethod]
    public async Task LegacyReplyOmitsNewFieldAndRoundtripsWithoutCounterOptIn()
    {
        var reply = Reply(0) with { PerformanceCounters = null };
        using var stream = new MemoryStream();
        await CollectorProtocol.WriteReplyAsync(stream, reply, default);
        Assert.IsFalse(Encoding.UTF8.GetString(stream.ToArray()).Contains("PerformanceCounters", StringComparison.Ordinal));
        stream.Position = 0;
        Assert.IsNull((await CollectorProtocol.ReadReplyAsync(stream, default)).PerformanceCounters);
        await using var source = Create("normal", enabled: false);
        Assert.HasCount(1, await source.ReadAsync(default)); Assert.IsNull(source.PerformanceCounters);
        await source.StopAsync(); Assert.IsFalse(source.CleanupPending); Assert.AreEqual(0, source.LastExitCode);
    }

    [TestMethod]
    public async Task MaximumSnapshotFitsUnchangedFrameCapAndReachesDashboardThroughOwnedWorker()
    {
        using var stream = new MemoryStream();
        await CollectorProtocol.WriteReplyAsync(stream, Reply(256), default);
        Assert.IsTrue(stream.Length <= CollectorProtocol.MaximumMessageBytes + 4);
        stream.Position = 0;
        Assert.HasCount(256, (await CollectorProtocol.ReadReplyAsync(stream, default)).PerformanceCounters!.Readings);
        await using var source = Create("counter-max");
        await using var model = new MainViewModel(source);
        StringAssert.Contains(model.CollectorLifecycleStatus, "has not started");
        await model.LoadAsync(default);
        StringAssert.Contains(model.CollectorLifecycleStatus, "session is active");
        Assert.AreEqual(DashboardState.Ready, model.State); Assert.HasCount(256, model.CounterRows);
        Assert.AreEqual("0", model.CounterRows[0].ValueText);
        Assert.AreEqual(MeasurementQuality.Synthetic, model.CounterRows[0].Observation.Measurement.Quality);
        Assert.AreEqual(model.Cards[0].Observation!.SessionId, source.PerformanceCounters!.SessionId);
        var rows = model.CounterRows;
        await model.LoadAsync(default);
        Assert.AreSame(rows, model.CounterRows); Assert.HasCount(256, rows); Assert.AreEqual(1L, source.PerformanceCounters!.Sequence);
        await model.StopAsync();
        Assert.HasCount(0, rows); Assert.IsNull(source.PerformanceCounters);
        StringAssert.Contains(model.CollectorLifecycleStatus, "stopped normally; process exit confirmed");
        StringAssert.Contains(model.CollectorLifecycleDetails, "exit code=0");
        Assert.IsFalse(source.CleanupPending); Assert.AreEqual(0, source.LastExitCode);
    }

    [TestMethod]
    public async Task MissingSidecarClearsCurrentRowsAndLaterCorrelatedDataCanReturn()
    {
        await using var source = Create("counter-missing");
        await using var model = new MainViewModel(source);
        await model.LoadAsync(default); Assert.HasCount(1, model.CounterRows);
        await model.LoadAsync(default); Assert.HasCount(0, model.CounterRows); Assert.IsNull(source.PerformanceCounters);
        Assert.AreEqual(DashboardState.Ready, model.State);
        await model.LoadAsync(default); Assert.HasCount(1, model.CounterRows); Assert.AreEqual(2L, source.PerformanceCounters!.Sequence);
        Assert.AreEqual(3, model.HistoryFrameCount); // Sidecar never enters numeric history/recording.
        await model.StopAsync(); Assert.IsFalse(source.CleanupPending); Assert.IsNull(source.PerformanceCounters);
    }

    [TestMethod]
    public async Task CounterGetterHangIsContainedByExistingChildDeadlineAndCannotPublishPartialFrame()
    {
        await using var source = Create("counter-getter-hang");
        await using var model = new MainViewModel(source);
        var started = Stopwatch.StartNew();
        await model.LoadAsync(default);
        Assert.IsTrue(started.Elapsed < TimeSpan.FromSeconds(10));
        Assert.AreNotEqual(DashboardState.Ready, model.State);
        Assert.AreEqual(0, model.HistoryFrameCount); Assert.HasCount(0, model.CounterRows);
        Assert.IsNull(source.PerformanceCounters); Assert.IsTrue(source.IsRetired);
        Assert.AreEqual(CollectorWorker.DeadlineExitCode, source.LastExitCode); Assert.IsFalse(source.CleanupPending);
    }

    [TestMethod]
    public async Task CallerCancellationAfterPublicationClearsRetainedSnapshotAndConfirmsOwnedExit()
    {
        await using var source = Create("counter-second-hang");
        await source.ReadAsync(default); Assert.IsNotNull(source.PerformanceCounters);
        using var cancel = new CancellationTokenSource();
        var read = source.ReadAsync(cancel.Token).AsTask();
        cancel.CancelAfter(TimeSpan.FromMilliseconds(100));
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await read);
        Assert.IsNull(source.PerformanceCounters); Assert.IsTrue(source.IsRetired); Assert.IsFalse(source.CleanupPending);
        Assert.IsNotNull(source.LastExitCode);
    }

    [TestMethod]
    public async Task CounterHighWaterSurvivesMissingSidecarAndRejectsLaterOverlappingCapture()
    {
        await using var source = Create("counter-forged-overlap");
        await source.ReadAsync(default); Assert.IsNotNull(source.PerformanceCounters);
        await source.ReadAsync(default); Assert.IsNull(source.PerformanceCounters);
        await Assert.ThrowsExactlyAsync<IOException>(async () => await source.ReadAsync(default));
        Assert.IsNull(source.PerformanceCounters); Assert.IsTrue(source.IsRetired); Assert.IsFalse(source.CleanupPending);
        Assert.AreEqual("ProtocolOrArtifactRejected", source.LastReadFailure!.Value.Cause);
    }
    [TestMethod]
    public async Task DefaultOptOutRejectsUnsolicitedCountersAndConfirmsCleanup()
    {
        await using var source = Create("counter", enabled: false);
        await Assert.ThrowsExactlyAsync<IOException>(async () => await source.ReadAsync(default));
        Assert.IsTrue(source.IsRetired); Assert.IsNull(source.PerformanceCounters); Assert.IsFalse(source.CleanupPending);
    }

    [TestMethod]
    [DataRow("session")]
    [DataRow("provider")]
    [DataRow("sequence")]
    [DataRow("frequency")]
    [DataRow("future")]
    [DataRow("old-utc")]
    [DataRow("old-value")]
    public async Task UntrustedWorkerCannotPublishWrongOwnerOrTimeline(string fault)
    {
        await using var source = Create("counter-forged-" + fault);
        await Assert.ThrowsExactlyAsync<IOException>(async () => await source.ReadAsync(default));
        Assert.IsTrue(source.IsRetired); Assert.IsNull(source.PerformanceCounters); Assert.IsFalse(source.CleanupPending);
        Assert.AreEqual("ProtocolOrArtifactRejected", source.LastReadFailure!.Value.Cause);
    }

    [TestMethod]
    public void NativeDeploymentCannotOptInWithoutMatchingReviewedCounterProfile()
    {
        string[] names = ["Nexalyt.CollectorHost.exe", "Nexalyt.CollectorHost.dll", "Nexalyt.CollectorHost.deps.json",
            "Nexalyt.CollectorHost.runtimeconfig.json", "Nexalyt.Modules.Telemetry.dll", "Nexalyt.Contracts.dll", "Nexalyt.Domain.dll"];
        var deployment = new CollectorDeployment(Path.Combine(AppContext.BaseDirectory, names[0]),
            names.ToDictionary(name => name, _ => new string('A', 64), StringComparer.Ordinal));
        var error = Assert.ThrowsExactly<ArgumentException>(() => new IsolatedObservationProvider(deployment,
            "fixture/counter", [Capability], TimeSpan.FromSeconds(2), enablePerformanceCounters: true));
        StringAssert.Contains(error.Message, "CounterProfileOptInMismatch");
    }

    [TestMethod]
    [DataRow("schema")]
    [DataRow("schema-kind")]
    [DataRow("missing-schema")]
    [DataRow("overflow")]
    [DataRow("duplicate")]
    public async Task WireSchemaCountAndDuplicateAreRejectedBeforeAdmission(string fault)
    {
        var root = JsonSerializer.SerializeToNode(Reply(1))!.AsObject();
        var counters = root["PerformanceCounters"]!.AsObject();
        switch (fault)
        {
            case "schema": counters["SchemaVersion"] = 2; break;
            case "schema-kind": counters["SchemaVersion"] = "1"; break;
            case "missing-schema": counters.Remove("SchemaVersion"); break;
            case "overflow":
                counters["Readings"] = new JsonArray(Enumerable.Range(0, 257).Select(_ => counters["Readings"]![0]!.DeepClone()).ToArray());
                break;
        }
        var json = root.ToJsonString();
        if (fault == "duplicate") { json = json.Replace("\"SchemaVersion\":1", "\"SchemaVersion\":1,\"SchemaVersion\":1", StringComparison.Ordinal); }
        using var input = Framed(json);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => CollectorProtocol.ReadReplyAsync(input, default));
    }

    [TestMethod]
    public async Task UnknownFieldsAndPrivateIdentityCannotEnterDecodedSnapshot()
    {
        var root = JsonSerializer.SerializeToNode(Reply(1))!;
        root["PerformanceCounters"]!["PrivatePath"] = "private-data";
        using (var input = Framed(root.ToJsonString()))
        { await Assert.ThrowsExactlyAsync<JsonException>(() => CollectorProtocol.ReadReplyAsync(input, default)); }
        root["PerformanceCounters"]!.AsObject().Remove("PrivatePath");
        root["PerformanceCounters"]!["Readings"]![0]!["Alias"] = "pid_999";
        using (var input = Framed(root.ToJsonString()))
        { await Assert.ThrowsAsync<ArgumentException>(() => CollectorProtocol.ReadReplyAsync(input, default)); }
    }

    [TestMethod]
    public async Task WriterRejectsCounterOwnerMismatchWithoutWritingPartialMessage()
    {
        var reply = Reply(1); var snapshot = reply.PerformanceCounters!;
        var forged = new PerformanceCounterSnapshot(Guid.NewGuid(), snapshot.ProviderId, snapshot.Sequence, snapshot.CaptureStarted,
            snapshot.CaptureCompleted, snapshot.TimestampFrequency, snapshot.TimestampUtc, snapshot.SourceQuality, snapshot.Readings);
        using var output = new MemoryStream();
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => CollectorProtocol.WriteReplyAsync(output,
            reply with { PerformanceCounters = forged }, default));
        Assert.AreEqual(0L, output.Length);
    }

    [TestMethod]
    public async Task UnexpectedWorkerExitNeverGetsNormalStopLabel()
    {
        await using var source = Create("crash");
        await using var model = new MainViewModel(source);
        await model.LoadAsync(default);
        Assert.AreEqual(DashboardState.Faulted, model.State);
        StringAssert.Contains(model.CollectorLifecycleStatus, "ended unexpectedly");
        StringAssert.Contains(model.CollectorLifecycleDetails, "exit code=17");
        StringAssert.Contains(model.CollectorLifecycleDetails, "readStage=RequestExchange; cause=IoFailure");
        StringAssert.Contains(model.CollectorLifecycleDetails, "total attempt time");
        Assert.IsFalse(model.DiagnosticsEnabled);
        StringAssert.Contains(model.DiagnosticsText, "Diagnostics off");
        Assert.IsFalse(model.CollectorLifecycleDetails.Contains(Path.GetDirectoryName(Fixture)!, StringComparison.OrdinalIgnoreCase));
        Assert.IsFalse(model.CollectorLifecycleStatus.Contains("exit confirmed", StringComparison.Ordinal));
    }
    [TestMethod]
    [DataRow(128, 64, 64, 128, 64)]
    [DataRow(128, 64, 65, 128, 0)]
    [DataRow(128, 16, 150, 0, 16)]
    [DataRow(128, 96, 163, 0, 0)]
    public async Task MonitorBudgetPreservesWholeChannelsThroughWireAndHistory(int logical, int processes, int supplemental, int expectedCpu, int expectedProcesses)
    {
        var reply = Reply(supplemental);
        var second = reply.PerformanceCounters!;
        var utc = second.TimestampUtc;
        var rows = new List<PerformanceCounterReading>();
        for (var i = 0; i < logical; i++)
        {
            rows.Add(new(PerformanceCounterKind.LogicalProcessorUtilization, FormattableString.Invariant($"cpu-{i / 64:000}-{i % 64:00}"),
                new("cpu.logical.utilization", i % 100, "%", utc, "Windows.PDH/v1", MeasurementQuality.Synthetic)));
        }
        var kind = PerformanceCounterKind.OverviewProcessGpu;
        var spec = PerformanceCounterReading.Specification(kind);
        for (var i = 0; i < processes; i++)
        {
            rows.Add(new(kind, PerformanceCounterReading.ProcessGpuAlias(second.SessionId, i + 1, utc.UtcTicks),
                new(spec.Metric, 1, spec.Unit, utc, spec.Source, MeasurementQuality.Synthetic)));
        }
        var first = new PerformanceCounterSnapshot(second.SessionId, second.ProviderId, second.Sequence, second.CaptureStarted,
            second.CaptureStarted, second.TimestampFrequency, utc, MeasurementQuality.Synthetic, rows);
        var combined = PdhObservationProvider.Combine(first, second);
        using var wire = new MemoryStream();
        await CollectorProtocol.WriteReplyAsync(wire, reply with { PerformanceCounters = combined }, default);
        wire.Position = 0;
        var decoded = await CollectorProtocol.ReadReplyAsync(wire, default);
        var snapshot = decoded.PerformanceCounters!;
        Assert.AreEqual(expectedCpu, snapshot.Readings.Count(r => r.Kind == PerformanceCounterKind.LogicalProcessorUtilization));
        Assert.AreEqual(expectedProcesses, snapshot.Readings.Count(r => r.Kind == kind));
        Assert.AreEqual(supplemental, snapshot.Readings.Count(r => r.Kind == PerformanceCounterKind.GpuEngineInstance));
        Assert.AreEqual(HistoryResult.Accepted, HistoryFrame.TryCreate(decoded.Observations, [Capability], out var frame));
        Assert.AreEqual(HistoryResult.Accepted, frame!.TryAttachSources(null, snapshot, null, null, out var stored));
        Assert.AreEqual(expectedCpu + supplemental, stored!.Sources!.Counters!.Readings.Count);
    }

    private static CollectorProtocol.Reply Reply(int count)
    {
        var session = Guid.NewGuid(); var started = Stopwatch.GetTimestamp(); var utc = DateTimeOffset.UtcNow;
        var observation = new MetricObservation(session, "fixture", "1", Capability, 0, started, started, Stopwatch.Frequency,
            null, 0, new(Capability.MetricId, 0, "%", utc, "fixture/counter", MeasurementQuality.Synthetic, "FixtureOnly"));
        var readings = Enumerable.Range(0, count).Select(index => new PerformanceCounterReading(PerformanceCounterKind.GpuEngineInstance,
            $"engine-instance-{index:000}", new("gpu.engine.instance.utilization", 0, "%", utc, "Windows.PDH/v1", MeasurementQuality.Synthetic))).ToArray();
        return new(1, Guid.NewGuid(), [observation], PerformanceCounters: new(session, "fixture/counter", 0, started,
            Stopwatch.GetTimestamp(), Stopwatch.Frequency, utc, MeasurementQuality.Synthetic, readings));
    }
    private static MemoryStream Framed(string json)
    {
        var bytes = Encoding.UTF8.GetBytes(json); var framed = new byte[4 + bytes.Length];
        BinaryPrimitives.WriteInt32LittleEndian(framed, bytes.Length); bytes.CopyTo(framed, 4);
        return new MemoryStream(framed, writable: false);
    }
}
