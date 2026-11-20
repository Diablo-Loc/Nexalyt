using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Contracts;
using Nexalyt.Desktop;
using Nexalyt.Domain;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
public sealed class NativeGpuTests
{
    [TestMethod]
    public void ActualReaderProjectsBoundedSuppliedValuesAndDoesNotInventSleepOrCapacity()
    {
        var api = new SuppliedApi([
            new(PerformanceCounterKind.NvidiaUtilization, "nvml-gpu-00", 0),
            new(PerformanceCounterKind.NvidiaTemperature, "nvml-gpu-00", 49),
            new(PerformanceCounterKind.NvidiaPower, "nvml-gpu-00", 15.995),
            new(PerformanceCounterKind.NvidiaCoreClock, "nvml-gpu-00", null, "GpuSensorUnsupported"),
            new(PerformanceCounterKind.WindowsGpuIntegratedRole, "dxcore-gpu-00", 0),
            new(PerformanceCounterKind.WindowsGpuSharedMaximum, "dxcore-gpu-00", 1048576)]);
        using (var reader = new NativeGpuReader(api, TimeProvider.System, MeasurementQuality.Synthetic))
        {
            Assert.AreEqual(0, api.Reads, "Construction must perform no native/API read.");
            var snapshot = reader.Capture(Guid.NewGuid(), "fixture", 0, default);
            Assert.HasCount(6, snapshot.Readings); Assert.AreEqual(1, api.Reads);
            Assert.AreEqual(0d, snapshot.Readings[0].Measurement.Value);
            Assert.AreEqual("NVIDIA.NVML/v1", snapshot.Readings[0].Measurement.Source);
            Assert.AreEqual(MeasurementQuality.Synthetic, snapshot.Readings[0].Measurement.Quality);
            Assert.IsNull(snapshot.Readings[3].Measurement.Value);
            Assert.AreEqual("GpuSensorUnsupported", snapshot.Readings[3].Measurement.Reason);
            var role = new PerformanceCounterRow(snapshot.Readings[4]); Assert.AreEqual("Discrete", role.ValueText);
            var shared = new PerformanceCounterRow(snapshot.Readings[5]); Assert.AreEqual("1", shared.ValueText); Assert.AreEqual("MiB", shared.Unit);
            StringAssert.Contains(shared.Name, "maximum shared");
            StringAssert.Contains(new PerformanceCounterRow(snapshot.Readings[0]).Scope, "does not mean sleeping");
        }
        Assert.AreEqual(1, api.Disposals);
    }

    [TestMethod]
    public void InvalidFieldBecomesNaWithoutPoisoningOtherValuesAndFaultRetiresWithoutRetry()
    {
        var api = new SuppliedApi([
            new(PerformanceCounterKind.NvidiaUtilization, "nvml-gpu-00", 101),
            new(PerformanceCounterKind.NvidiaTemperature, "nvml-gpu-00", 45)]);
        using var reader = new NativeGpuReader(api, TimeProvider.System, MeasurementQuality.Synthetic);
        var session = Guid.NewGuid(); var first = reader.Capture(session, "fixture", 0, default);
        Assert.IsNull(first.Readings[0].Measurement.Value); Assert.AreEqual(MeasurementQuality.Invalid, first.Readings[0].Measurement.Quality);
        Assert.AreEqual(45d, first.Readings[1].Measurement.Value);
        api.Failure = new IOException("PRIVATE-CANARY");
        Assert.HasCount(0, reader.Capture(session, "fixture", 1, default).Readings);
        Assert.HasCount(0, reader.Capture(session, "fixture", 2, default).Readings);
        Assert.AreEqual(2, api.Reads);
    }

    [TestMethod]
    public async Task ConcurrentReadAndDisposalDoNotRaceAndCancellationNeverQueuesAnotherRead()
    {
        using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        var api = new SuppliedApi([]) { OnRead = () => { entered.Set(); Assert.IsTrue(release.Wait(TimeSpan.FromSeconds(5))); } };
        using var reader = new NativeGpuReader(api, TimeProvider.System, MeasurementQuality.Synthetic);
        var session = Guid.NewGuid();
        var owner = Task.Run(() => reader.Capture(session, "fixture", 0, default));
        try
        {
            Assert.IsTrue(entered.Wait(TimeSpan.FromSeconds(5)));
            Assert.ThrowsExactly<InvalidOperationException>(() => reader.Capture(session, "fixture", 1, default));
            Assert.ThrowsExactly<InvalidOperationException>(reader.Dispose);
            using var canceled = new CancellationTokenSource(); canceled.Cancel();
            Assert.ThrowsExactly<OperationCanceledException>(() => reader.Capture(session, "fixture", 1, canceled.Token));
            Assert.AreEqual(0, api.Disposals);
        }
        finally { release.Set(); await owner; }
        reader.Dispose(); reader.Dispose(); Assert.AreEqual(1, api.Disposals); Assert.AreEqual(1, api.Reads);
        Assert.ThrowsExactly<ObjectDisposedException>(() => reader.Capture(session, "fixture", 2, default));
    }

    [TestMethod]
    public void OversizedOrDuplicateApiResultFailsClosedWithoutNativeInvocation()
    {
        var item = new GpuScalar(PerformanceCounterKind.NvidiaTemperature, "nvml-gpu-00", 40);
        using var oversized = new NativeGpuReader(new SuppliedApi(Enumerable.Repeat(item, 81).ToArray()), TimeProvider.System, MeasurementQuality.Synthetic);
        Assert.ThrowsExactly<InvalidDataException>(() => oversized.Capture(Guid.NewGuid(), "fixture", 0, default));
        using var duplicate = new NativeGpuReader(new SuppliedApi([item, item]), TimeProvider.System, MeasurementQuality.Synthetic);
        Assert.ThrowsExactly<ArgumentException>(() => duplicate.Capture(Guid.NewGuid(), "fixture", 0, default));
    }

    [TestMethod]
    public async Task NewKindsSurviveActualIpcAndRecordingReplayWithTheirSourceAndQuality()
    {
        var frame = RecordingArchiveTests.Frame(1, 25); var owner = frame.Observations[0]; var utc = owner.Measurement.TimestampUtc;
        var kinds = Enum.GetValues<PerformanceCounterKind>().Where(PerformanceCounterReading.IsNativeGpu).ToArray();
        var readings = kinds.Select(kind =>
        {
            var spec = PerformanceCounterReading.Specification(kind);
            return new PerformanceCounterReading(kind, kind <= PerformanceCounterKind.WindowsGpuIntegratedRole ? "dxcore-gpu-00" : "nvml-gpu-00",
                new(spec.Metric, 0, spec.Unit, utc, spec.Source, MeasurementQuality.Measured));
        }).ToArray();
        var snapshot = new PerformanceCounterSnapshot(owner.SessionId, owner.ProviderId, owner.Sequence, frame.CaptureCompleted,
            frame.CaptureCompleted + 1, owner.TimestampFrequency, utc, MeasurementQuality.Measured, readings);
        using var wire = new MemoryStream();
        await CollectorProtocol.WriteReplyAsync(wire, new(CollectorProtocol.Version, Guid.NewGuid(), frame.Observations.ToArray(), PerformanceCounters: snapshot), default);
        wire.Position = 0; var received = (await CollectorProtocol.ReadReplyAsync(wire, default)).PerformanceCounters!;
        Assert.AreEqual(HistoryResult.Accepted, frame.TryAttachSources(null, received, null, null, out var attached));
        using var recording = new MemoryStream();
        RecordingCodec.Write(recording, [attached!], CollectorProfile.CpuRamName, Guid.NewGuid(), Guid.NewGuid(), new(0, 0, 0));
        recording.Position = 0; var replay = RecordingCodec.Read(recording);
        Assert.AreEqual(RecordingReadState.VerifiedInMemory, replay.State); Assert.HasCount(10, replay.Frames[0].Sources!.Counters!.Readings);
        for (var i = 0; i < readings.Length; i++)
        {
            var actual = replay.Frames[0].Sources!.Counters!.Readings[i];
            Assert.AreEqual(readings[i].Kind, actual.Kind); Assert.AreEqual(readings[i].Measurement, actual.Measurement);
        }
    }

    [TestMethod]
    public void NewProfileRequiresLibraryOptInAndOldProfilesRemainUnchanged()
    {
        var profile = CollectorProfile.Parse(CollectorProfile.SensorsName, @"C:\", 0);
        Assert.IsTrue(profile.IncludesNativeGpu && profile.IncludesStorageHealth && profile.IncludesPerformanceCounters);
        Assert.IsFalse(profile.IncludesGpuPerformanceCounters);
        Assert.IsFalse(CollectorProfile.Parse(CollectorProfile.HardwareName, @"C:\", 0).IncludesNativeGpu);
        Assert.ThrowsExactly<ArgumentException>(() => CollectorProfile.Parse(CollectorProfile.SensorsName, @"C:\"));
        Assert.AreEqual(24, Marshal.SizeOf(typeof(WindowsNativeGpuApi).GetNestedType("NvMemory", System.Reflection.BindingFlags.NonPublic)!));
        Assert.AreEqual(8, Marshal.SizeOf(typeof(WindowsNativeGpuApi).GetNestedType("NvUtil", System.Reflection.BindingFlags.NonPublic)!));
    }
    [TestMethod]
    public void WarmupDiskMustNotDiscardValidGpuValuesOrForgeTheirQuality()
    {
        var utc = new DateTimeOffset(2026, 11, 16, 0, 0, 0, TimeSpan.Zero); var session = Guid.NewGuid();
        var warmup = new PerformanceCounterSnapshot(session, "fixture", 0, 100, 110, 1000, utc,
            MeasurementQuality.Unavailable, [new(PerformanceCounterKind.DiskReadBytesPerSecond, "disk-00",
                new("storage.physical.read.rate", null, "B/s", utc, "Windows.PDH/v1", MeasurementQuality.Unavailable, "PdhWarmup"))], "PdhWarmup");
        var gpu = new PerformanceCounterSnapshot(session, "fixture", 0, 111, 120, 1000, utc,
            MeasurementQuality.Measured, [new(PerformanceCounterKind.NvidiaTemperature, "nvml-gpu-00",
                new("gpu.nvidia.temperature", 49, "°C", utc, "NVIDIA.NVML/v1", MeasurementQuality.Measured))]);
        var merged = PdhObservationProvider.Combine(warmup, gpu);
        Assert.AreEqual(MeasurementQuality.Measured, merged.SourceQuality); Assert.HasCount(2, merged.Readings);
        Assert.IsNull(merged.Readings[0].Measurement.Value); Assert.AreEqual("PdhWarmup", merged.Readings[0].Measurement.Reason);
        Assert.AreEqual(49d, merged.Readings[1].Measurement.Value);
        Assert.AreEqual(100L, merged.CaptureStarted); Assert.AreEqual(120L, merged.CaptureCompleted);
        var synthetic = new PerformanceCounterSnapshot(session, "fixture", 0, 111, 120, 1000, utc,
            MeasurementQuality.Synthetic, []);
        Assert.ThrowsExactly<InvalidDataException>(() => PdhObservationProvider.Combine(gpu, synthetic));
    }

    [TestMethod]
    public void NvidiaSensorProjectionRejectsObservedAnomaliesAndKeepsSupportedReadings()
    {
        const string alias = "nvml-gpu-00";
        var temperature = WindowsNativeGpuApi.TemperatureReading(alias, 0, 0);
        Assert.IsNull(temperature.Value);
        Assert.AreEqual("GpuValueInvalid", temperature.Reason);
        Assert.AreEqual(49d, WindowsNativeGpuApi.TemperatureReading(alias, 0, 49).Value);
        Assert.AreEqual("GpuSensorUnsupported", WindowsNativeGpuApi.TemperatureReading(alias, 3, 0).Reason);
        var power = WindowsNativeGpuApi.PowerReading(alias, 0, 590_006, 140_000);
        Assert.IsNull(power.Value);
        Assert.AreEqual("GpuValueInvalid", power.Reason);
        Assert.AreEqual(19.126, WindowsNativeGpuApi.PowerReading(alias, 0, 19_126, 140_000).Value);
        Assert.AreEqual("GpuPowerReferenceUnavailable", WindowsNativeGpuApi.PowerReading(alias, 0, 19_126, null).Reason);
        Assert.AreEqual(0d, WindowsNativeGpuApi.PowerReading(alias, 0, 0, 140_000).Value);
        Assert.AreEqual("GpuSensorAccessDenied", WindowsNativeGpuApi.PowerReading(alias, 4, 0, 140_000).Reason);
    }

    private sealed class SuppliedApi(IReadOnlyList<GpuScalar> values) : INativeGpuApi
    {
        internal int Reads, Disposals;
        internal Action? OnRead;
        internal Exception? Failure;
        public IReadOnlyList<GpuScalar> Read(CancellationToken token)
        { token.ThrowIfCancellationRequested(); Reads++; OnRead?.Invoke(); if (Failure is { } failure) { throw failure; } return values; }
        public void Dispose() => Disposals++;
    }
}
