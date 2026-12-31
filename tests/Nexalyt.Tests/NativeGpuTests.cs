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
    public async Task HiddenMonitorDropsItsStatisticsAndDoesNotRebroadcastAnUnchangedStop()
    {
        await using var model = new MainViewModel(new SuppliedDashboardSource());
        await model.LoadAsync(default);
        var field = typeof(MainViewModel).GetField("_sensorStatistics",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        model.RefreshSensorPage();
        Assert.IsNull(field.GetValue(model));
        model.SetSensorPageVisible(true);
        Assert.IsNotNull(field.GetValue(model));
        model.SetSensorPageVisible(false);
        Assert.IsNull(field.GetValue(model));
        Assert.AreEqual(0, model.SensorGroups.Count);
        model.PresentPortableSensors(null);
        var changes = 0;
        model.PropertyChanged += (_, _) => changes++;
        model.PresentPortableSensors(null);
        Assert.AreEqual(0, changes);
        model.PresentPortableSensors(null, "source lost");
        Assert.IsGreaterThan(0, changes);
        Assert.IsNull(field.GetValue(model));
    }

    [TestMethod]
    public void StableSensorLayoutUpdatesInterleavedCategoriesAndRebuildsOnReorder()
    {
        var group = new SensorDisplayGroup("fixture");
        var a = new SensorDisplayRow("core", "40", "°C", "", "", "", "", "", null);
        var b = a with { Name = "power", Unit = "W" };
        var c = a with { Name = "board" };
        group.ReplaceRows([a, b, c]);
        var categories = group.Categories;
        group.ReplaceRows([a, b with { Current = "50" }, c with { Current = "43" }]);
        Assert.AreSame(categories, group.Categories);
        Assert.AreEqual("43", categories[0].Readings[1].Reading.Current);
        Assert.AreEqual("50", categories[1].Readings[0].Reading.Current);
        group.ReplaceRows([b, c, a]);
        Assert.AreEqual("power", group.Categories[0].Readings[0].Reading.Name);
        Assert.AreEqual("core", group.Categories[1].Readings[1].Reading.Name);
    }

    [TestMethod]
    public void SensorWindowTracksEvictionMixedQualityGapsAndSequenceReuse()
    {
        var session = Guid.NewGuid();
        var origin = DateTimeOffset.UnixEpoch;
        HistoryFrame Sample(int i, MeasurementQuality quality = MeasurementQuality.Measured)
        {
            var value = quality == MeasurementQuality.Unavailable ? (double?)null : i % 101;
            var item = new MetricObservation(session, "device-1", "1.0", new("cpu.utilization", "%", "FixtureApi", "fixture"),
                i, i * 100L, i * 100L + 10, 1000, null, 0,
                new("cpu.utilization", value, "%", origin.AddMilliseconds(i * 100), "fixture/v1", quality,
                    quality == MeasurementQuality.Unavailable ? "Missing" : null));
            Assert.AreEqual(HistoryResult.Accepted, HistoryFrame.TryCreate([item], [item.Capability], out var frame));
            return frame!;
        }

        var samples = Enumerable.Range(1, 360).Select(i => Sample(i)).ToArray();
        samples[28] = Sample(29, MeasurementQuality.Unavailable);
        var history = new MainViewModel.SensorHistoryStatistics();
        for (var start = 0; start <= 60; start++)
        {
            var window = samples[start..(start + 300)];
            history.Update(window);
            var values = window.Select(f => f.Observations[0].Measurement.Value).OfType<double>().ToArray();
            var stats = history.Values.Values.Single();
            Assert.AreEqual(values.Min(), stats.Minimum);
            Assert.AreEqual(values.Max(), stats.Maximum);
            Assert.AreEqual(values.Average(), stats.Average, 1e-9);
            Assert.IsFalse(stats.IsMixed);
        }

        samples[143] = Sample(144, MeasurementQuality.Synthetic);
        history.Update(samples[60..]);
        Assert.IsTrue(history.Values.Values.Single().IsMixed);
        session = Guid.NewGuid();
        history.Update(Enumerable.Range(1, 40).Select(i => Sample(i)).ToArray());
        Assert.AreEqual(20.5, history.Values.Values.Single().Average, 1e-9);
        history.Update([]);
        Assert.AreEqual(0, history.Values.Count);
    }

    [TestMethod]
    public void NvidiaFramebufferAccountsForInclusiveAndSeparateReservationsWithoutGuessing()
    {
        Assert.AreEqual(40, Marshal.SizeOf(typeof(WindowsNativeGpuApi).GetNestedType("NvMemoryV2", System.Reflection.BindingFlags.NonPublic)!));
        Assert.AreEqual(40, Marshal.SizeOf(typeof(WindowsNativeGpuApi).GetNestedType("NvFieldValue", System.Reflection.BindingFlags.NonPublic)!));
        Assert.AreEqual(0UL, WindowsNativeGpuApi.ActiveFramebufferBytes(8188, 232, 7956, 0));
        Assert.AreEqual(100UL, WindowsNativeGpuApi.ActiveFramebufferBytes(4096, 51, 3945, 151));
        Assert.AreEqual(100UL, WindowsNativeGpuApi.ActiveFramebufferBytes(4096, 51, 3945, 100));
        Assert.AreEqual(4096UL, WindowsNativeGpuApi.ActiveFramebufferBytes(4096, 0, 0, 4096));
        Assert.IsNull(WindowsNativeGpuApi.ActiveFramebufferBytes(4096, 51, 3945, 101));
        Assert.IsNull(WindowsNativeGpuApi.ActiveFramebufferBytes(4096, ulong.MaxValue, 0, 0));
        Assert.IsNull(WindowsNativeGpuApi.ActiveFramebufferBytes(0, 0, 0, 0));
        Assert.IsNull(WindowsNativeGpuApi.ActiveFramebufferBytes(1024, 0, 4096, 0));
    }

    [TestMethod]
    public void PreciseNvidiaReadingKeepsTheFieldTimeAndRejectsInvalidOrStaleValues()
    {
        const string alias = "nvml-gpu-00";
        var now = DateTimeOffset.UnixEpoch.AddSeconds(8);
        var sample = WindowsNativeGpuApi.PreciseCoreTemperature(alias, 7_999_800, 50.125, now);
        Assert.AreEqual(50.125, sample?.Value);
        Assert.AreEqual(now.AddTicks(-2000), sample?.TimestampUtc);
        Assert.IsNull(WindowsNativeGpuApi.PreciseCoreTemperature(alias, 8_000_001, 47, now));
        Assert.IsNull(WindowsNativeGpuApi.PreciseCoreTemperature(alias, 5_999_999, 47, now));
        Assert.IsNull(WindowsNativeGpuApi.PreciseCoreTemperature(alias, 7_000_000, double.NaN, now));
        Assert.IsNull(WindowsNativeGpuApi.PreciseCoreTemperature(alias, 7_000_000, 0, now));
        Assert.IsNull(WindowsNativeGpuApi.PreciseCoreTemperature(alias, 7_000_000, 155, now));
        Assert.IsNull(WindowsNativeGpuApi.PowerReading(alias, 0, 590006, 80000).Value);
    }

    private static readonly string[] TwoGpuNumbers = ["1", "2"];
    [TestMethod]
    public async Task BoardSnapshotNeverReplacesSystemAndRetiresAfterPauseOrExpiry()
    {
        await using var model = new MainViewModel(new SuppliedDashboardSource());
        await model.LoadAsync(default);
        model.SetSensorPageVisible(true);
        var system = new PortableSensorValue("/mainboard/owned", "Fixture", "Temperature", "System", "board-temp", 39);
        model.PresentPortableSensors(new(0, System.Diagnostics.Stopwatch.GetTimestamp(), 0, 1048576, true, "Ready", [system]));
        var sample = new AcerSensorSnapshot.Snapshot(DateTimeOffset.UtcNow, 43, 1500, 0, 57, "Measured");
        model.SetAcerSnapshot(sample);
        SensorDisplayRow[] Rows() => model.SensorGroups.SelectMany(g => g.Rows).ToArray();
        Assert.IsTrue(Rows().Any(r => r.Name == "System" && r.Current == "39"));
        Assert.IsTrue(Rows().Any(r => r.Name.Contains("HM770", StringComparison.Ordinal) && r.Current == "57" && r.PlotValue is null));
        Assert.IsTrue(Rows().Any(r => r.Source == "Acer WMI" && r.Current == "43"));
        model.ExpireAcerSnapshot(false);
        Assert.IsFalse(Rows().Any(r => r.Source is "Acer WMI" or "Intel HM770 DTS · PawnIO"));
        model.SetAcerSnapshot(sample with { Captured = sample.Captured.AddMinutes(-6) });
        model.ExpireAcerSnapshot(true);
        Assert.IsFalse(Rows().Any(r => r.Source is "Acer WMI" or "Intel HM770 DTS · PawnIO"));
        model.SetAcerSnapshot(sample with { PchStatus = "Invalid", PchTemperature = null });
        Assert.IsNotNull(model.AcerNotice);
        Assert.IsFalse(Rows().Any(r => r.Source == "Intel HM770 DTS · PawnIO"));
        Assert.IsTrue(Rows().Any(r => r.Name == "System" && r.Current == "39"));
        model.SetAcerSnapshot(sample);
        await model.StopForPowerTransitionAsync();
        Assert.IsFalse(Rows().Any(r => r.Source is "Acer WMI" or "Intel HM770 DTS · PawnIO"));
    }

    [TestMethod]
    public async Task GenericHardwareDoesNotAdvertiseLegacyAcerChannelsOrDuplicateMissingBoardReadings()
    {
        await using var model = new MainViewModel(new SuppliedDashboardSource());
        await model.LoadAsync(default); model.SetSensorPageVisible(true);
        Assert.IsFalse(model.SensorGroups.SelectMany(group => group.Rows).Any(row => row.Source is "Acer WMI" or "Intel HM770 DTS · PawnIO"));
        var sensor = new PortableSensorValue("/mainboard/owned", "Owned board fixture", "Temperature", "System", "board-temp", 39);
        model.PresentPortableSensors(new(0, System.Diagnostics.Stopwatch.GetTimestamp(), 0, 32 * 1024 * 1024, true, "Ready", [sensor]));
        model.SetSensorPageVisible(false); model.SetSensorPageVisible(true);
        var rows = model.SensorGroups.Where(group => group.Name.StartsWith("Bo mạch chủ", StringComparison.Ordinal)).SelectMany(group => group.Rows).ToArray();
        Assert.IsTrue(rows.Any(row => row.Name == "System" && row.Current == "39"));
        Assert.IsFalse(rows.Any(row => row.Name == "Nhiệt độ bo mạch" && row.Current == "N/A"));
        Assert.IsTrue(rows.Any(row => row.Name == "Điện áp bo mạch" && row.Current == "N/A"));
    }

    [TestMethod]
    public async Task OneNativeNvidiaAdapterDoesNotHideOtherPortableNvidiaDevices()
    {
        await using var model = new MainViewModel(new SuppliedDashboardSource(nvapiTemperature: true));
        await model.LoadAsync(default); model.FlushCounterPresentation();
        var sensor = new PortableSensorValue("/gpu-nvidia/1", "Owned second GPU", "Temperature", "GPU Core", "second-temp", 63);
        model.PresentPortableSensors(new(0, System.Diagnostics.Stopwatch.GetTimestamp(), 0, 32 * 1024 * 1024, true, "Ready", [sensor]));
        Assert.IsTrue(model.OverviewGpuChoices.Any(choice => choice.UsesNvml));
        var choice = model.OverviewGpuChoices.Single(choice => choice.PortableDevice == sensor.Device);
        model.SelectedOverviewGpuKey = choice.Key;
        Assert.AreEqual("63 °C", model.OverviewGpuTemperature);
        Assert.AreEqual("N/A", model.OverviewGpuPower);
        Assert.AreEqual("N/A", model.OverviewGpuClock);
    }

    [TestMethod]
    public async Task HomeCountsAdaptersInsteadOfNativeAndPortableSensorProviders()
    {
        await using var model = new MainViewModel(new SuppliedDashboardSource(includeIntelLuid: true));
        await model.LoadAsync(default); model.FlushCounterPresentation();
        var sensor = new PortableSensorValue("/gpu-nvidia/0", "NVIDIA Fixture", "Temperature", "GPU Core", "temp", 66);
        model.PresentPortableSensors(new(0, System.Diagnostics.Stopwatch.GetTimestamp(), 0, 32 * 1024 * 1024, true, "Ready",
            [sensor, sensor with { Device = "/gpu-intel-integrated/0", Hardware = "Intel Fixture" }]));
        Assert.HasCount(2, model.HomeGpuChoices);
        CollectionAssert.AreEqual(TwoGpuNumbers, model.HomeGpuChoices.Select(choice => choice.Number).ToArray());
        Assert.IsTrue(model.HomeGpuChoices.All(choice => choice.PortableDevice is null));
        Assert.HasCount(2, model.OverviewGpuChoices.Where(choice => choice.PortableDevice is not null).ToArray());
        Assert.AreEqual("nvml-gpu-00", model.HomeGpuChoices[0].Key);
        model.SelectedOverviewGpuKey = model.HomeGpuChoices[1].Key;
        Assert.AreEqual("12", model.OverviewGpuLoadText);
        Assert.AreEqual("N/A", model.OverviewGpuTemperature, "Unmapped LHM readings must not be joined by matching model name.");
    }

    [TestMethod]
    public async Task SameModelWithoutVerifiedIdentityDoesNotBorrowNativeReadings()
    {
        await using var model = new MainViewModel(new SuppliedDashboardSource(nativeIdentity: false));
        await model.LoadAsync(default); model.FlushCounterPresentation();
        Assert.HasCount(2, model.HomeGpuChoices);
        var discrete = model.HomeGpuChoices.Single(choice => choice.Integrated == false);
        Assert.AreEqual("dxcore-gpu-01", discrete.Key);
        model.SelectedOverviewGpuKey = discrete.Key;
        Assert.AreEqual("N/A", model.OverviewGpuTemperature);
        Assert.AreEqual("4 GiB", model.OverviewGpuMemory);
        Assert.AreEqual("N/A", model.OverviewGpuPower);
    }

    [TestMethod]
    public async Task IdenticalGpuModelsRemainTwoDevicesWithSeparateVerifiedReadings()
    {
        await using var model = new MainViewModel(new SuppliedDashboardSource(identicalAdapters: true));
        await model.LoadAsync(default); model.FlushCounterPresentation();
        Assert.HasCount(2, model.HomeGpuChoices);
        Assert.AreEqual(model.HomeGpuChoices[0].Label, model.HomeGpuChoices[1].Label);
        Assert.AreNotEqual(model.HomeGpuChoices[0].AdapterLuid, model.HomeGpuChoices[1].AdapterLuid);
        model.SelectedOverviewGpuKey = model.HomeGpuChoices[0].Key;
        Assert.AreEqual("61", model.OverviewGpuLoadText);
        model.SelectedOverviewGpuKey = model.HomeGpuChoices[1].Key;
        Assert.AreEqual("0", model.OverviewGpuLoadText);
    }

    [TestMethod]
    public async Task PortableGpuIsASeparateCompleteSourceAndNeverBorrowsNativeAdapterValues()
    {
        await using var model = new MainViewModel(new SuppliedDashboardSource(nvapiTemperature: true));
        await model.LoadAsync(default); model.FlushCounterPresentation();
        var device = "/gpu-amd/1";
        var sensor = new PortableSensorValue(device, "Owned AMD fixture", "Temperature", "GPU Core", "temp", 61);
        var source = new PortableSensorFrame(0, System.Diagnostics.Stopwatch.GetTimestamp(), 0, 32 * 1024 * 1024, true, "Ready",
            [sensor, sensor with { Kind = "Clock", Id = "clock", Value = 1780 }, sensor with { Kind = "Load", Id = "load", Value = 0 }]);
        model.PresentPortableSensors(source);
        var choice = model.OverviewGpuChoices.Single(item => item.PortableDevice == device);
        model.SelectedOverviewGpuKey = choice.Key;
        Assert.AreEqual("61 °C", model.OverviewGpuTemperature);
        Assert.AreEqual("1780 MHz", model.OverviewGpuClock);
        Assert.AreEqual("0", model.OverviewGpuLoadText);
        Assert.AreEqual("N/A", model.OverviewGpuPower, "Do not borrow NVML board power from a different GPU.");
        Assert.AreEqual("N/A", model.OverviewGpuMemory);
        StringAssert.Contains(model.OverviewGpuDataHint, "Không ghép");
        model.PresentPortableSensors(source with { SourceQpc = source.SourceQpc - 5 * System.Diagnostics.Stopwatch.Frequency });
        Assert.IsFalse(model.OverviewGpuChoices.Any(item => item.PortableDevice == device));
        Assert.AreEqual("55 °C", model.OverviewGpuTemperature);
    }

    [TestMethod]
    public async Task IntelPortableEngineLoadAndSharedMemoryStayOnTheirOwnSource()
    {
        await using var model = new MainViewModel(new SuppliedDashboardSource());
        await model.LoadAsync(default); model.FlushCounterPresentation();
        var sensor = new PortableSensorValue("/gpu-intel-integrated/owned", "Owned Intel fixture", "Load", "3D", "3d", 3);
        model.PresentPortableSensors(new(0, System.Diagnostics.Stopwatch.GetTimestamp(), 0, 32 * 1024 * 1024, true, "Ready",
            [sensor, sensor with { Name = "Copy", Id = "copy", Value = 8 },
                sensor with { Kind = "SmallData", Name = "D3D Shared Memory Used", Id = "used", Value = 512 },
                sensor with { Kind = "SmallData", Name = "D3D Shared Memory Total", Id = "total", Value = 8192 }]));
        model.SelectedOverviewGpuKey = model.OverviewGpuChoices.Single(choice => choice.PortableDevice == sensor.Device).Key;
        Assert.AreEqual(8d, model.OverviewGpuLoadValue);
        Assert.AreEqual("0.5 / 8 GiB", model.OverviewGpuMemory);
        StringAssert.Contains(model.OverviewGpuMemoryLabel, "RAM chung");
        Assert.AreEqual("N/A", model.OverviewGpuTemperature);
        Assert.IsNull(MainViewModel.PortableGpuLoad([sensor, sensor with { Device = "/gpu-intel-integrated/other", Value = 99 }]));
    }

    [TestMethod]
    public async Task OverviewDisplaysMappedNvapiTemperatureWhenNvmlHasNoTemperatureRow()
    {
        await using var model = new MainViewModel(new SuppliedDashboardSource(nvapiTemperature: true));
        await model.LoadAsync(default); model.FlushCounterPresentation();
        Assert.AreEqual("55 °C", model.OverviewGpuTemperature);
        Assert.AreEqual<ulong?>(0x12345678, model.CounterRows.Single(row => row.Observation.Kind == PerformanceCounterKind.NvidiaNvapiCoreTemperature).Observation.AdapterLuid);
    }

    [TestMethod]
    public void PciMappedNvapiCoreTemperatureRetainsItsLuidAndMeasuredValue()
    {
        using var reader = new NativeGpuReader(new SuppliedApi([
            new(PerformanceCounterKind.NvidiaNvapiCoreTemperature, "nvml-gpu-00", 55, AdapterLuid: 0x12345678),
            new(PerformanceCounterKind.NvidiaUtilization, "nvml-gpu-00", 10, AdapterLuid: 0x12345678)]), TimeProvider.System, MeasurementQuality.Synthetic);
        var frame = reader.Capture(Guid.NewGuid(), "fixture", 0, default);
        Assert.AreEqual(55d, frame.Readings[0].Measurement.Value);
        Assert.AreEqual<ulong?>(0x12345678, frame.Readings[0].AdapterLuid);
        Assert.AreEqual(MeasurementQuality.Synthetic, frame.Readings[0].Measurement.Quality);
        Assert.ThrowsExactly<ArgumentException>(() => new PerformanceCounterReading(PerformanceCounterKind.NvidiaNvapiCoreTemperature,
            "nvml-gpu-00", frame.Readings[0].Measurement, adapterLuid: 0));
    }

    [TestMethod]
    public void FixedGpuSourceFailuresSurviveTheCounterContractWithoutDroppingOtherReadings()
    {
        foreach (var reason in new[] { "GpuNvapiIntegrityRejected", "GpuPciIdentityUnavailable", "GpuNvapiInitializationFailed", "GpuPciIdentityMismatch", "GpuNvapiReadFailed" })
        {
            using var reader = new NativeGpuReader(new SuppliedApi([
                new(PerformanceCounterKind.NvidiaTemperature, "nvml-gpu-00", null, reason),
                new(PerformanceCounterKind.NvidiaUtilization, "nvml-gpu-00", 0)]), TimeProvider.System, MeasurementQuality.Synthetic);
            var frame = reader.Capture(Guid.NewGuid(), "fixture", 0, default);
            Assert.HasCount(2, frame.Readings);
            Assert.AreEqual(reason, frame.Readings[0].Measurement.Reason);
            Assert.AreEqual(0d, frame.Readings[1].Measurement.Value);
        }
        Assert.IsFalse(PerformanceCounterSnapshot.IsSafeReason("GpuNvapi-C:\\private\\account"));
    }

    private static readonly string[] DimmAliases = ["dimm-02", "dimm-05", "dimm-09", "dimm-15"];
    private static readonly string[] DimmTemperatures = ["39", "40", "41", "42"];

    [TestMethod]
    public void NvLogicalGpuAbiRetainsReservedWordsAndPointerAlignment()
    {
        Assert.AreEqual(8, IntPtr.Size);
        Assert.AreEqual(568, Marshal.SizeOf<WindowsNativeGpuApi.LogicalGpuData>());
        Assert.AreEqual((nint)8, Marshal.OffsetOf<WindowsNativeGpuApi.LogicalGpuData>("OsAdapterId"));
        Assert.AreEqual((nint)24, Marshal.OffsetOf<WindowsNativeGpuApi.LogicalGpuData>("Handles"));
        Assert.AreEqual((nint)536, Marshal.OffsetOf<WindowsNativeGpuApi.LogicalGpuData>("Reserved"));
    }

    [TestMethod]
    public async Task IntelReceiptTimeIsNotRestampedAfterDispatcherDelay()
    {
        await using var model = new MainViewModel(new SuppliedDashboardSource());
        var published = 0;
        model.IntelCpuSampled += (_, _, _, _) => published++;
        var now = System.Diagnostics.Stopwatch.GetTimestamp();
        model.PresentIntelCpu(new(0, 55, 18, [], [], 0, 1) { ReceivedAtQpc = now - 4 * System.Diagnostics.Stopwatch.Frequency });
        Assert.IsNull(model.DiagnosticCpuTemperature); Assert.AreEqual(0, published);
        model.PresentIntelCpu(new(1, 55, 18, [], [], 0, 1) { ReceivedAtQpc = System.Diagnostics.Stopwatch.GetTimestamp() });
        Assert.AreEqual(55, model.DiagnosticCpuTemperature); Assert.AreEqual(1, published);
    }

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
    public async Task DashboardGpuChoicesKeepEachSourceAndNeverBorrowOrSumReadings()
    {
        var overview = SystemOverview.CaptureRuntime(new WindowsOverviewInventory(null, null, new(null, null, null, null, null),
            ["NVIDIA Fixture", "Intel Fixture", "Inventory-only Intel"], null));
        await using var model = new MainViewModel(new SuppliedDashboardSource(), systemOverview: overview);
        await model.LoadAsync(default);
        model.FlushCounterPresentation();

        Assert.HasCount(5, model.OverviewGpuChoices);
        Assert.HasCount(2, model.HomeGpuChoices);
        Assert.IsTrue(model.OverviewGpuChoices.Any(choice => choice.Key == "dxcore-gpu-01"));
        Assert.IsTrue(model.CounterRows.Any(row => row.Observation.Alias == "dxcore-gpu-01" &&
            row.Observation.Kind == PerformanceCounterKind.WindowsGpuDedicatedCapacity));
        Assert.AreEqual("nvml-gpu-00", model.SelectedOverviewGpuKey);
        Assert.AreEqual("0", model.OverviewGpu!.ValueText);
        Assert.AreEqual("NVIDIA Fixture · NVIDIA", model.OverviewGpuStatus);
        Assert.AreEqual("NVIDIA Fixture · NVIDIA", model.LiveTrend.GpuLabel);
        Assert.AreEqual("2 / 8 GiB", model.OverviewGpuMemory);
        Assert.AreEqual("3.4 GHz", model.OverviewCpuClock);
        Assert.AreEqual("Xung Windows báo", model.OverviewCpuClockKind);
        Assert.AreEqual("42 °C", model.OverviewGpuTemperature);
        StringAssert.Contains(model.OverviewGpuDataHint, "Trạng thái ngủ chưa xác định");

        model.SelectedOverviewGpuKey = "nvml-gpu-01";
        Assert.AreEqual("61", model.OverviewGpu!.ValueText);
        Assert.AreEqual("N/A", model.OverviewGpuTemperature);
        Assert.AreEqual("N/A", model.OverviewGpuMemory);
        model.SelectedOverviewGpuKey = "dxcore-gpu-00";
        Assert.AreEqual("12", model.OverviewGpu!.ValueText, "An iGPU must never inherit NVIDIA or PDH utilization.");
        Assert.AreEqual("0.5 / 8 GiB", model.OverviewGpuMemory);
        Assert.AreEqual("RAM chung dùng / tối đa", model.OverviewGpuMemoryLabel);
        StringAssert.StartsWith(model.OverviewGpuStatus, "iGPU");

        model.SelectedOverviewGpuKey = model.OverviewGpuChoices.Single(choice => choice.Label == "Inventory-only Intel").Key;
        Assert.IsNull(model.OverviewGpu);
        Assert.AreEqual("N/A", model.OverviewGpuMemory);
        StringAssert.Contains(model.OverviewGpuDataHint, "Chưa có số đo");

        await model.StopAsync();
        model.FlushCounterPresentation();
        Assert.IsNull(model.OverviewGpu);
        Assert.AreEqual("N/A", model.OverviewGpuMemory);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task OverviewDefaultsToGpuOneEvenWithoutALoadSample(bool intelOnly)
    {
        await using var model = new MainViewModel(new SuppliedDashboardSource(firstGpuUnavailable: true, intelOnly: intelOnly));
        await model.LoadAsync(default);
        model.FlushCounterPresentation();

        var first = model.OverviewGpuChoices[0];
        Assert.AreEqual("1", first.Number);
        Assert.AreEqual(first.Key, model.SelectedOverviewGpuKey);
        if (intelOnly)
        {
            Assert.HasCount(1, model.OverviewGpuChoices);
            Assert.AreEqual("dxcore-gpu-00", first.Key);
        }
        else
        {
            Assert.AreEqual("nvml-gpu-00", first.Key);
            Assert.IsNull(model.OverviewGpu!.Observation.Measurement.Value);
        }
    }

    [TestMethod]
    public async Task AmbiguousGpuModelDoesNotHidePhysicalChoices()
    {
        await using var model = new MainViewModel(new SuppliedDashboardSource(duplicateNvidiaName: true));
        await model.LoadAsync(default);
        model.FlushCounterPresentation();

        Assert.IsTrue(model.OverviewGpuChoices.Any(choice => choice.Key == "nvml-gpu-00"));
        Assert.IsTrue(model.OverviewGpuChoices.Any(choice => choice.Key == "nvml-gpu-01"));
        Assert.IsTrue(model.OverviewGpuChoices.Any(choice => choice.Key == "dxcore-gpu-01"));
        model.SelectedOverviewGpuKey = "dxcore-gpu-01";
        Assert.AreEqual("4 GiB", model.OverviewGpuMemory);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(4)]
    public async Task OverviewDimmReadingsFollowAvailableSourceIdsInsteadOfSlotOrder(int count)
    {
        await using var model = new MainViewModel(new SuppliedDashboardSource(dimmCount: count));
        await model.LoadAsync(default);
        model.FlushCounterPresentation();

        Assert.HasCount(count, model.OverviewDimmTemperatures);
        CollectionAssert.AreEqual(DimmAliases.Take(count).ToArray(),
            model.OverviewDimmTemperatures.Select(row => row.Alias).ToArray());
        CollectionAssert.AreEqual(DimmTemperatures.Take(count).ToArray(),
            model.OverviewDimmTemperatures.Select(row => row.ValueText).ToArray());

        model.PresentSpdTemperatures([new(0x52, 49.75), new(0x50, 49.25)]);
        Assert.HasCount(2, model.OverviewDimmTemperatures);
        Assert.AreEqual("SPD 0x50", model.OverviewDimmTemperatures[0].Alias);
        Assert.AreEqual("49.75", model.OverviewDimmTemperatures[1].ValueText);
        StringAssert.Contains(model.OverviewDimmTemperatures[1].SourceHint, "Chưa xác minh khe vật lý");

        model.PresentSpdTemperatures(null);
        await model.StopAsync();
        model.FlushCounterPresentation();
        Assert.HasCount(0, model.OverviewDimmTemperatures);
    }

    [TestMethod]
    public async Task CompactIncludesPortableBoardAndLpcButExcludesSpdThresholds()
    {
        await using var model = new MainViewModel(new SuppliedDashboardSource());
        model.SetSensorPageVisible(true);
        PortableSensorValue[] supplied = [
            new("/mainboard", "Board", "Temperature", "PCH Core", "/lpc/0/temperature/0", 61),
            new("/lpc/0", "Controller", "Temperature", "System 1", "/lpc/0/temperature/1", 44),
            new("/battery/0", "Battery", "Temperature", "Battery", "/battery/0/temperature/0", 35),
            new("/amdcpu/0", "CPU", "Temperature", "CCD1 (Tdie)", "/amdcpu/0/temperature/1", 64),
            new("/gpu-amd/0", "GPU", "Temperature", "GPU VR SoC", "/gpu-amd/0/temperature/1", 55),
            new("/memory/dimm/0", "RAM", "Temperature", "Module", "/memory/dimm/0/temperature/0", 42),
            new("/memory/dimm/0", "RAM", "Temperature", "Critical", "/memory/dimm/0/temperature/3", 95)
        ];
        model.PresentPortableSensors(new(1, System.Diagnostics.Stopwatch.GetTimestamp(), 0, 1024, true, "Ready",
            PortableSensorProtocol.Normalize(supplied, out _)));
        model.RefreshSensorPage();
        var shown = model.SensorGroups.SelectMany(g => g.Rows.Where(r => r.Unit == "°C" && r.PlotValue.HasValue)
            .Select(r => new MonitorReading(new(g.Name, r.Name, r.Unit, r.Source, 0), r)))
            .Where(r => r.ShowEach || r.CompactPriority.HasValue).Select(r => r.Reading.PlotValue!.Value).ToArray();
        double[] expected = [61, 44, 35, 64, 55, 42];
        CollectionAssert.AreEquivalent(expected, shown);
    }

    [TestMethod]
    public async Task HardwareMonitorDropsUnavailablePortableFrameWithoutWaitingForOtherSources()
    {
        await using var model = new MainViewModel(new SuppliedDashboardSource());
        model.SetSensorPageVisible(true);
        var sensor = new PortableSensorValue("/amdcpu/0", "Fixture", "Temperature", "CPU (Tctl/Tdie)", "die", 62);
        var frame = new PortableSensorFrame(1, System.Diagnostics.Stopwatch.GetTimestamp(), 0, 1024, true, "Ready", [sensor]);
        model.PresentPortableSensors(frame);
        model.RefreshSensorPage();
        Assert.IsTrue(model.SensorGroups.SelectMany(g => g.Rows).Any(r => r.Name == sensor.Name));
        model.PresentPortableSensors(null);
        model.RefreshSensorPage();
        Assert.IsFalse(model.SensorGroups.SelectMany(g => g.Rows).Any(r => r.Name == sensor.Name));
    }

    [TestMethod]
    public async Task HardwareMonitorKeepsPortableStatisticsDistinctAndSeedsOnReopen()
    {
        await using var model = new MainViewModel(new SuppliedDashboardSource());
        model.SetSensorPageVisible(true);
        var sensor = new PortableSensorValue("/intelcpu/0", "Fixture", "Temperature", "CPU Package", "cpu0temp", 52);
        var first = new PortableSensorFrame(1, System.Diagnostics.Stopwatch.GetTimestamp() - System.Diagnostics.Stopwatch.Frequency, 0, 1024, true, "Ready", [sensor]);
        model.PresentPortableSensors(first);
        model.RefreshSensorPage();
        var second = first with { Sequence = 2, SourceQpc = System.Diagnostics.Stopwatch.GetTimestamp(), Sensors = [sensor with { Value = 60 }] };
        model.PresentPortableSensors(second);
        model.RefreshSensorPage();
        model.PresentPortableSensors(second with { });
        model.RefreshSensorPage();
        SensorDisplayRow Reading() => model.SensorGroups.SelectMany(g => g.Rows).Single(r => r.Name == sensor.Name);
        Assert.AreEqual("56", Reading().Average);
        var timestamp = Reading().Timestamp;
        Assert.IsNotNull(timestamp);
        model.PresentPortableSensors(null);
        model.PresentPortableSensors(second with { });
        model.RefreshSensorPage();
        Assert.AreEqual("56", Reading().Average);
        Assert.AreEqual(timestamp, Reading().Timestamp);
        model.SetSensorPageVisible(false);
        model.SetSensorPageVisible(true);
        Assert.AreEqual("60", Reading().Average);
    }

    [TestMethod]
    public async Task HardwareMonitorDistinguishesIdenticalPackageAndDimmLabels()
    {
        await using var model = new MainViewModel(new SuppliedDashboardSource());
        model.SetSensorPageVisible(true);
        var cpu = new PortableSensorValue("/amdcpu/0", "Same CPU", "Temperature", "CPU Package", "cpu0", 52);
        var dimm = new PortableSensorValue("/memory/dimm/0", "Same DIMM", "Temperature", "DIMM Temperature", "/memory/dimm/0/temperature/0", 40);
        model.PresentPortableSensors(new(1, System.Diagnostics.Stopwatch.GetTimestamp(), 0, 1024, true, "Ready",
            [cpu, cpu with { Device = "/amdcpu/1", Id = "cpu1", Value = 64 },
             dimm, dimm with { Device = "/memory/dimm/1", Id = "/memory/dimm/1/temperature/0", Value = 45 }]));
        model.RefreshSensorPage();
        var rows = model.SensorGroups.SelectMany(g => g.Rows).ToArray();
        var values = rows.Where(r => r.Source.StartsWith("LibreHardwareMonitor", StringComparison.Ordinal)).ToArray();
        Assert.AreEqual(4, values.Select(r => r.Name).Distinct().Count());
        Assert.IsTrue(values.All(r => r.Average == r.Current));
        Assert.IsFalse(rows.Any(r => r.Name == "Nhiệt độ từng module" && r.Current == "N/A"));
    }

    [TestMethod]
    public async Task HardwareMonitorPairsIdenticalAdaptersByIdentityInsteadOfNameOrOrder()
    {
        await using var model = new MainViewModel(new SuppliedDashboardSource(identicalAdapters: true));
        await model.LoadAsync(default);
        model.FlushCounterPresentation();
        model.SetSensorPageVisible(true);
        var cards = model.SensorGroups.Where(g => g.Name.StartsWith("NVIDIA Fixture", StringComparison.Ordinal)).ToArray();
        Assert.HasCount(2, cards);
        var first = cards.Single(g => g.Name.EndsWith("Windows 00", StringComparison.Ordinal));
        var second = cards.Single(g => g.Name.EndsWith("Windows 01", StringComparison.Ordinal));
        Assert.AreEqual("61", first.Rows.Single(r => r.Name == "Tải nhân GPU").Current);
        Assert.AreEqual("0", second.Rows.Single(r => r.Name == "Tải nhân GPU").Current);
    }

    [TestMethod]
    public async Task HardwareMonitorSeparatesMatchingNamesWithoutAdapterProof()
    {
        await using var model = new MainViewModel(new SuppliedDashboardSource(nativeIdentity: false));
        await model.LoadAsync(default);
        model.FlushCounterPresentation();
        model.SetSensorPageVisible(true);
        var names = model.SensorGroups.Select(g => g.Name).ToArray();
        CollectionAssert.Contains(names, "NVIDIA Fixture · Windows 01");
        CollectionAssert.Contains(names, "NVIDIA Fixture · NVIDIA 00");
    }

    private sealed class SensorClock : TimeProvider
    {
        public TimeSpan Offset { get; set; }
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + Offset;
    }

    [TestMethod]
    public async Task HardwareMonitorExpiresIntegratedSensorWhenNoOtherSourceAdvances()
    {
        var time = new SensorClock();
        await using var model = new MainViewModel(new SuppliedDashboardSource(includeIntelLuid: true), time);
        await model.LoadAsync(default);
        model.FlushCounterPresentation();
        model.SetSensorPageVisible(true);
        var clock = CollectorProfile.IntelUhd.Capabilities[0];
        var tick = time.GetTimestamp();
        model.PresentIntelUhd([new(Guid.NewGuid(), "intel-igpu-0000000000000042", CollectorProfile.IntelUhdProviderId,
            clock, 0, tick, tick, time.TimestampFrequency, null, 0,
            new(clock.MetricId, 650, clock.Unit, time.GetUtcNow(), CollectorProfile.IntelUhdProviderId, MeasurementQuality.Measured))]);
        bool HasSensor() => model.SensorGroups.SelectMany(g => g.Rows).Any(r => r.Name == "Xung nhân GPU" && r.Current == "650");
        model.RefreshSensorPage();
        Assert.IsTrue(HasSensor());
        time.Offset = TimeSpan.FromSeconds(6);
        model.RefreshSensorPage();
        Assert.IsFalse(HasSensor());
    }

    [TestMethod]
    public async Task HardwareMonitorAggregatesAdvancedSensorsWithoutCountingRepeatedRefreshes()
    {
        await using var model = new MainViewModel(new SuppliedDashboardSource(includeIntelLuid: true));
        await model.LoadAsync(default);
        model.FlushCounterPresentation();
        model.SetSensorPageVisible(true);

        model.PresentIntelCpu(new(0, 55, 18.5, [new(0, 0, 51)], [new(0, 0, 720)], 0, 1));
        model.PresentSpdTemperatures([new(0x50, 45)]);
        var timestamp = TimeProvider.System.GetTimestamp();
        var utc = TimeProvider.System.GetUtcNow();
        var clock = CollectorProfile.IntelUhd.Capabilities[0];
        MetricObservation GpuClock(string alias, double mhz) => new(Guid.NewGuid(), alias, CollectorProfile.IntelUhdProviderId,
            clock, 0, timestamp, timestamp, TimeProvider.System.TimestampFrequency, null, 0,
            new(clock.MetricId, mhz, clock.Unit, utc, CollectorProfile.IntelUhdProviderId, MeasurementQuality.Measured));
        model.PresentIntelUhd([GpuClock("intel-igpu-0000000000000042", 650), GpuClock("intel-igpu-0000000000000057", 900)]);
        model.RefreshSensorPage();

        var cpu = model.SensorGroups.Single(group => group.Name == "CPU");
        var package = cpu.Rows.Single(row => row.Name == "Nhiệt CPU package");
        Assert.AreEqual("55", package.Current);
        Assert.AreEqual("Intel DTS", package.Source);
        var categories = cpu.Categories;
        var temperature = categories.Single(category => category.Name == "Nhiệt độ").Readings.Single();
        model.PresentIntelCpu(new(1, 56, 18.5, [new(0, 0, 51)], [new(0, 0, 720)], 0, 1));
        model.RefreshSensorPage();
        Assert.AreSame(categories, cpu.Categories);
        Assert.AreSame(temperature, cpu.Categories.Single(category => category.Name == "Nhiệt độ").Readings.Single());
        Assert.AreEqual("56 °C", temperature.Reading.CurrentWithUnit);
        var board = model.SensorGroups.Single(group => group.Name.StartsWith("Bo mạch chủ", StringComparison.Ordinal));
        Assert.IsFalse(board.Categories.Any(category => category.Name == "Chipset · PCH"), "No qualified chipset source was supplied.");
        Assert.IsTrue(board.Categories.Any(category => category.Name == "Vùng nhiệt · ACPI"));
        Assert.HasCount(1, model.SensorGroups.Where(group => group.Name.StartsWith("NVIDIA Fixture", StringComparison.Ordinal)).ToArray());
        Assert.AreEqual("55", package.Average);
        Assert.AreEqual(55.5, double.Parse(temperature.Reading.Average, System.Globalization.CultureInfo.CurrentCulture));
        model.PresentSpdTemperatures([new(0x50, 47)]);
        model.RefreshSensorPage();
        Assert.AreEqual(55.5, double.Parse(temperature.Reading.Average, System.Globalization.CultureInfo.CurrentCulture));
        Assert.AreEqual("46", model.SensorGroups.Single(group => group.Name == "RAM").Rows.Single(row => row.Name == "Nhiệt module SPD 0x50").Average);
        Assert.AreEqual("51", model.SensorGroups.Single(group => group.Name == "CPU · Từng nhân").Rows.Single().Current);
        Assert.IsTrue(model.SensorGroups.Single(group => group.Name == "RAM").Rows.Any(row => row.Name == "Nhiệt module SPD 0x50"));

        var nvidia = model.SensorGroups.Single(group => group.Rows.Any(row => row.Name == "Hoạt động đọc/ghi bộ nhớ GPU"));
        var memory = nvidia.Rows.Single(row => row.Name == "Hoạt động đọc/ghi bộ nhớ GPU");
        Assert.AreEqual("19", memory.Current);
        Assert.AreEqual("%", memory.Unit);

        var intelGpu = model.SensorGroups.Single(group => group.Name.StartsWith("Intel Fixture", StringComparison.Ordinal));
        var gpuClock = intelGpu.Rows.Single(row => row.Name == "Xung nhân GPU");
        Assert.AreEqual("650", gpuClock.Current);
        Assert.AreEqual("650", gpuClock.Average);
        model.SetSensorPageVisible(false);
        model.SetSensorPageVisible(true);
        Assert.AreEqual("56", model.SensorGroups.Single(group => group.Name == "CPU").Rows.Single(row => row.Name == "Nhiệt CPU package").Average);

        model.PresentIntelCpu(null);
        model.PresentSpdTemperatures(null);
        model.PresentIntelUhd(null);
        model.RefreshSensorPage();
        Assert.IsFalse(model.SensorGroups.Any(group => group.Name == "CPU · Từng nhân"));
        Assert.IsFalse(model.SensorGroups.SelectMany(group => group.Rows).Any(row => row.Name == "Nhiệt module SPD 0x50"));
    }

    [TestMethod]
    public void BatterySamplesRefreshBeforeTheCollectorFreshnessLimit()
    {
        Assert.IsFalse(WindowsNativeGpuApi.BatterySampleNeedsRefresh(1_999));
        Assert.IsTrue(WindowsNativeGpuApi.BatterySampleNeedsRefresh(2_000));
        Assert.IsTrue(WindowsNativeGpuApi.BatterySampleNeedsRefresh(5_000));
        Assert.IsTrue(WindowsNativeGpuApi.BatterySampleNeedsRefresh(-1));
    }

    [TestMethod]
    public void BatteryWearRequiresAbsoluteValidCapacityAndDoesNotClampAboveDesign()
    {
        Assert.IsNull(WindowsBatteryReader.Capacity(90_090, false));
        Assert.IsNull(WindowsBatteryReader.Capacity(uint.MaxValue, true));
        Assert.AreEqual(90_090d, WindowsBatteryReader.Capacity(90_090, true));
        Assert.AreEqual(21.7438d, WindowsBatteryReader.Wear(90_090, 70_501)!.Value, .001d);
        Assert.IsNull(WindowsBatteryReader.Wear(90_090, 95_000));
        Assert.IsNull(WindowsBatteryReader.Wear(null, 70_501));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task HardwareMonitorKeepsOneCardPerDiskAndRetainsCardReader(bool multipleDisks)
    {
        WindowsDiskStatus[] disks = multipleDisks
            ? [new(4, 17, 0, 512_000_000_000, "NVMe"), new(9, 17, 0, 512_000_000_000, "NVMe"), new(12, 1, 0, 64_000_000_000, "PCIE Card Reader")]
            : [new(4, 17, 0, 512_000_000_000, "NVMe")];
        var profile = CollectorProfile.Parse(CollectorProfile.IntegratedOverviewName, @"C:\");
        await using var model = new MainViewModel(new SuppliedDashboardSource(disks: disks, catalog: profile.Capabilities),
            enableMonitoring: true, extendedSessions: true, privatePreview: true, previewProfile: profile);
        model.ConfirmPowerNotificationsReady();
        var accepted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MainViewModel.MonitoringSamples) && model.MonitoringSamples > 0)
            { accepted.TrySetResult(); }
        };
        var monitoring = model.StartMonitoringAsync();
        await Task.WhenAny(monitoring, accepted.Task).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.IsTrue(model.MonitoringSamples > 0, model.Status);
        model.FlushCounterPresentation();
        model.SetSensorPageVisible(true);

        var cards = model.SensorGroups.Where(group => group.Name.Contains(" · Đĩa ", StringComparison.Ordinal)).ToArray();
        Assert.HasCount(disks.Length, cards);
        foreach (var disk in disks)
        {
            var type = disk.Number == 12 ? "Đầu đọc thẻ" : "Ổ vật lý";
            var card = cards.Single(item => item.Name == $"{type} · Đĩa {disk.Number} · {disk.Model}");
            Assert.IsTrue(card.Rows.Any(row => row.Name == "Dung lượng"));
            Assert.IsTrue(card.Rows.Any(row => row.Name == "Tốc độ đọc"));
            Assert.AreEqual(disk.Number == 4, card.Rows.Any(row => row.Unit == "°C"));
        }
    }

    private sealed class SuppliedDashboardSource(bool duplicateNvidiaName = false, int dimmCount = 0,
        bool firstGpuUnavailable = false, bool intelOnly = false, bool includeIntelLuid = false,
        WindowsDiskStatus[]? disks = null, IReadOnlyList<MetricCapability>? catalog = null, bool nvapiTemperature = false,
        bool nativeIdentity = true, bool identicalAdapters = false) : IObservationProvider, IPerformanceCounterSnapshotProvider, IStorageHealthSnapshotProvider
    {
        public string Id => "fixture/gpu";
        public IReadOnlyList<MetricCapability> Capabilities { get; } = catalog ?? [new("cpu.utilization", "%", "fixture", "fixture")];
        public PerformanceCounterSnapshot? PerformanceCounters { get; private set; }
        public StorageHealthSnapshot? StorageHealth { get; private set; }

        public ValueTask<IReadOnlyList<MetricObservation>> ReadAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var utc = TimeProvider.System.GetUtcNow();
            var tick = TimeProvider.System.GetTimestamp();
            var frequency = TimeProvider.System.TimestampFrequency;
            var session = Guid.NewGuid();
            var cap = Capabilities[0];
            var quality = dimmCount > 0 || disks is not null ? MeasurementQuality.Measured : MeasurementQuality.Synthetic;
            var frame = new MetricObservation(session, "fixture", "1", cap, 0, tick, tick, frequency, null, 0,
                new(cap.MetricId, 20, cap.Unit, utc, Id, quality));
            PerformanceCounterReading Reading(PerformanceCounterKind kind, string alias, double? value, string? name = null, ulong? adapterLuid = null)
            {
                var (metric, unit, source) = PerformanceCounterReading.Specification(kind);
                return new(kind, alias, new(metric, value, unit, utc, source, value.HasValue ? quality : MeasurementQuality.Unavailable,
                    value.HasValue ? null : "GpuSensorUnsupported"), name, adapterLuid);
            }

            List<PerformanceCounterReading> readings = [
                Reading(PerformanceCounterKind.NvidiaUtilization, "nvml-gpu-00", firstGpuUnavailable ? null : 0, "NVIDIA Fixture", nativeIdentity ? 0x12345678UL : null),
                Reading(PerformanceCounterKind.NvidiaMemoryActivity, "nvml-gpu-00", 19),
                Reading(PerformanceCounterKind.NvidiaMemoryUsed, "nvml-gpu-00", 2L << 30),
                Reading(PerformanceCounterKind.NvidiaMemoryTotal, "nvml-gpu-00", 8L << 30),
                Reading(PerformanceCounterKind.NvidiaTemperature, "nvml-gpu-00", 42),
                Reading(PerformanceCounterKind.NvidiaUtilization, "nvml-gpu-01", 61, duplicateNvidiaName || identicalAdapters ? "NVIDIA Fixture" : null, identicalAdapters ? 0x42UL : null),
                Reading(PerformanceCounterKind.WindowsGpuIntegratedRole, "dxcore-gpu-00", identicalAdapters ? 0 : 1, identicalAdapters ? "NVIDIA Fixture" : "Intel Fixture", includeIntelLuid || identicalAdapters ? 0x42UL : null),
                Reading(PerformanceCounterKind.WindowsGpuEngineLoad, "dxcore-gpu-00", 12),
                Reading(PerformanceCounterKind.WindowsGpuSharedResident, "dxcore-gpu-00", 512L << 20),
                Reading(PerformanceCounterKind.WindowsCpuReportedClock, "cpu-clock-00", 3400),
                Reading(PerformanceCounterKind.WindowsGpuSharedMaximum, "dxcore-gpu-00", 8L << 30),
                Reading(PerformanceCounterKind.WindowsGpuDedicatedCapacity, "dxcore-gpu-00", 128L << 20),
                Reading(PerformanceCounterKind.WindowsGpuIntegratedRole, "dxcore-gpu-01", 0, "NVIDIA Fixture", 0x12345678),
                Reading(PerformanceCounterKind.WindowsGpuDedicatedCapacity, "dxcore-gpu-01", 4L << 30),
                Reading(PerformanceCounterKind.GpuEngineInstance, "engine-instance-000", 99),
            ];
            if (intelOnly)
            {
                readings.RemoveAll(reading => reading.Alias.StartsWith("nvml-", StringComparison.Ordinal) ||
                    reading.Alias == "dxcore-gpu-01");
            }
            if (nvapiTemperature)
            {
                readings.RemoveAll(reading => reading.Kind == PerformanceCounterKind.NvidiaTemperature);
                readings.Add(Reading(PerformanceCounterKind.NvidiaNvapiCoreTemperature, "nvml-gpu-00", 55, adapterLuid: 0x12345678));
            }
            if (dimmCount > 0)
            {
                for (var index = dimmCount - 1; index >= 0; index--)
                {
                    readings.Add(Reading(PerformanceCounterKind.ExternalDimmTemperature, DimmAliases[index], 39 + index));
                }
                var (metric, unit, source) = PerformanceCounterReading.Specification(PerformanceCounterKind.ExternalDimmTemperature);
                readings.Add(new(PerformanceCounterKind.ExternalDimmTemperature, "dimm-01",
                    new(metric, null, unit, utc, source, MeasurementQuality.Unavailable, "ExternalSensorNotReported")));
            }
            if (disks is not null)
            {
                foreach (var disk in disks)
                {
                    readings.Add(Reading(PerformanceCounterKind.PhysicalDiskRead, FormattableString.Invariant($"disk-rate-{disk.Number:D3}"), 0));
                }
                var observations = NvmeHealthDecoder.Project(default, session, StorageHealthSnapshot.MappedNvmeAlias, 0,
                    tick, tick, frequency, utc, MeasurementQuality.Measured);
                StorageHealth = new(session, Id, 0, MeasurementQuality.Measured, observations,
                    windowsDisks: disks, windowsVolumeDiskNumber: 4);
            }
            PerformanceCounters = new(session, Id, 0, tick, tick, frequency, utc, quality, readings);
            var frames = Capabilities.Select(capability => capability == cap ? frame
                : new MetricObservation(session, "fixture", "1", capability, 0, tick, tick, frequency, null, 0,
                    new(capability.MetricId, null, capability.Unit, utc, Id, MeasurementQuality.Unavailable, "FixtureUnavailable"))).ToArray();
            return ValueTask.FromResult<IReadOnlyList<MetricObservation>>(frames);
        }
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
        using var oversized = new NativeGpuReader(new SuppliedApi(Enumerable.Repeat(item, 164).ToArray()), TimeProvider.System, MeasurementQuality.Synthetic);
        Assert.ThrowsExactly<InvalidDataException>(() => oversized.Capture(Guid.NewGuid(), "fixture", 0, default));
        using var duplicate = new NativeGpuReader(new SuppliedApi([item, item]), TimeProvider.System, MeasurementQuality.Synthetic);
        Assert.ThrowsExactly<ArgumentException>(() => duplicate.Capture(Guid.NewGuid(), "fixture", 0, default));
    }

    [TestMethod]
    public void ThermalProjectionReadsPackageAndExactDimmChannels()
    {
        var readings = CardEnvironmentReader.ProjectThermals(
        [
            ("/intelcpu/0", "CPU Package", "/intelcpu/0/temperature/16", "Temperature", 65),
            ("/intelcpu/0", "CPU Package", "/intelcpu/0/power/0", "Power", 18.5),
            ("/intelcpu/0", "CPU Cores", "/intelcpu/0/power/1", "Power", 100),
            ("/memory/dimm/2", "DIMM #2", "/memory/dimm/2/temperature/0", "Temperature", 42),
            ("/memory/dimm/2", "Threshold", "/memory/dimm/2/temperature/1", "Temperature", 100),
            ("/memory/dimm/4", "DIMM #4", "/memory/dimm/4/temperature/0", "Temperature", double.NaN),
        ]);
        Assert.HasCount(4, readings);
        Assert.AreEqual(65d, readings.Single(row => row.Kind == PerformanceCounterKind.ExternalCpuPackageTemperature).Value);
        Assert.AreEqual(18.5d, readings.Single(row => row.Kind == PerformanceCounterKind.ExternalCpuPackagePower).Value);
        Assert.AreEqual(42d, readings.Single(row => row.Alias == "dimm-02").Value);
        Assert.IsNull(readings.Single(row => row.Alias == "dimm-04").Value);
        var duplicate = CardEnvironmentReader.ProjectThermals(
        [
            ("/memory/dimm/2", "DIMM #2", "/memory/dimm/2/temperature/0", "Temperature", 42),
            ("/memory/dimm/2", "DIMM #2", "/memory/dimm/2/temperature/0", "Temperature", 55),
        ]);
        Assert.IsNull(duplicate.Single(row => row.Alias == "dimm-02").Value);
    }

    [TestMethod]
    public void GpuPowerStateUsesOnlyTheWindowsBinaryState()
    {
        var buffer = new byte[56];
        Assert.IsNull(CardEnvironmentReader.DecodePowerState(buffer));
        buffer[0] = 56;
        buffer[4] = 1;
        Assert.AreEqual(0, CardEnvironmentReader.DecodePowerState(buffer));
        buffer[4] = 4;
        Assert.AreEqual(3, CardEnvironmentReader.DecodePowerState(buffer));
        buffer[4] = 5;
        Assert.IsNull(CardEnvironmentReader.DecodePowerState(buffer));
        Assert.IsNull(CardEnvironmentReader.DecodePowerState(buffer.AsSpan(0, 24)));
    }

    [TestMethod]
    public void NewReadoutsRejectMalformedInputAndUseTheBusiestEngineWithoutSumming()
    {
        var cpuRows = new byte[72];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(cpuRows.AsSpan(8), 2100);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(cpuRows.AsSpan(24), 1);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(cpuRows.AsSpan(32), 4000);
        Assert.AreEqual(4000u, WindowsNativeGpuApi.DecodeProcessorClock(cpuRows));
        cpuRows[24] = 0;
        Assert.IsNull(WindowsNativeGpuApi.DecodeProcessorClock(cpuRows));
        Assert.IsNull(WindowsNativeGpuApi.DecodeProcessorClock(cpuRows.AsSpan(0, 71)));
        Assert.AreEqual("Intel UHD", WindowsNativeGpuApi.DecodeAdapterName("Intel UHD\0"u8));
        Assert.IsNull(WindowsNativeGpuApi.DecodeAdapterName("Intel UHD"u8));
        Assert.IsNull(WindowsNativeGpuApi.DecodeAdapterName("C:\\private\0"u8));
        Assert.AreEqual(60d, WindowsNativeGpuApi.CalculateEngineLoad([10, 10], [600010, 500010], 1000000));
        Assert.AreEqual(0d, WindowsNativeGpuApi.CalculateEngineLoad([10], [10], 1000000));
        Assert.IsNull(WindowsNativeGpuApi.CalculateEngineLoad([10], [9], 1000000));
        Assert.IsNull(WindowsNativeGpuApi.CalculateEngineLoad([10], [1100010], 1000000));
    }

    [TestMethod]
    public async Task NewKindsSurviveActualIpcAndRecordingReplayWithTheirSourceAndQuality()
    {
        var frame = RecordingArchiveTests.Frame(1, 25); var owner = frame.Observations[0]; var utc = owner.Measurement.TimestampUtc;
        var kinds = Enum.GetValues<PerformanceCounterKind>().Where(kind =>
            PerformanceCounterReading.IsNativeGpu(kind) || PerformanceCounterReading.IsCardSensor(kind)).ToArray();
        var readings = kinds.Select(kind =>
        {
            var spec = PerformanceCounterReading.Specification(kind);
            var alias = kind == PerformanceCounterKind.WindowsCpuReportedClock ? "cpu-clock-00" :
                PerformanceCounterReading.IsNvidia(kind) ? "nvml-gpu-00" : "dxcore-gpu-00";
            var name = kind == PerformanceCounterKind.NvidiaUtilization ? "Named NVIDIA fixture" : null;
            var value = kind == PerformanceCounterKind.NvidiaCoreVoltage ? 0.665d : 0d;
            return new PerformanceCounterReading(kind, alias, new(spec.Metric, value, spec.Unit, utc, spec.Source, MeasurementQuality.Measured), name);
        }).ToArray();
        var snapshot = new PerformanceCounterSnapshot(owner.SessionId, owner.ProviderId, owner.Sequence, frame.CaptureCompleted,
            frame.CaptureCompleted + 1, owner.TimestampFrequency, utc, MeasurementQuality.Measured, readings);
        using var wire = new MemoryStream();
        await CollectorProtocol.WriteReplyAsync(wire, new(CollectorProtocol.Version, Guid.NewGuid(), frame.Observations.ToArray(), PerformanceCounters: snapshot), default);
        wire.Position = 0; var received = (await CollectorProtocol.ReadReplyAsync(wire, default)).PerformanceCounters!;
        Assert.AreEqual("Named NVIDIA fixture", received.Readings.Single(reading => reading.Kind == PerformanceCounterKind.NvidiaUtilization).AdapterName);
        Assert.AreEqual(HistoryResult.Accepted, frame.TryAttachSources(null, received, null, null, out var attached));
        Assert.IsTrue(attached!.Sources!.Counters!.Readings.All(reading => reading.AdapterName is null));
        using var recording = new MemoryStream();
        RecordingCodec.Write(recording, [attached!], CollectorProfile.CpuRamName, Guid.NewGuid(), Guid.NewGuid(), new(0, 0, 0));
        recording.Position = 0; var replay = RecordingCodec.Read(recording);
        Assert.AreEqual(RecordingReadState.VerifiedInMemory, replay.State); Assert.HasCount(kinds.Length, replay.Frames[0].Sources!.Counters!.Readings);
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

    [TestMethod]
    public void ExtendedNvidiaThermalsDecodeFixedPointAndKeepTheirSource()
    {
        Assert.AreEqual<double?>(49.40625, WindowsNativeGpuApi.DecodeNvidiaExtendedTemperature(12648));
        Assert.AreEqual<double?>(62, WindowsNativeGpuApi.DecodeNvidiaExtendedTemperature(15872));
        Assert.IsNull(WindowsNativeGpuApi.DecodeNvidiaExtendedTemperature(0));
        Assert.IsNull(WindowsNativeGpuApi.DecodeNvidiaExtendedTemperature(-1));
        Assert.IsNull(WindowsNativeGpuApi.DecodeNvidiaExtendedTemperature(150 * 256 + 1));
        Assert.AreEqual<double?>(0.665, WindowsNativeGpuApi.DecodeNvidiaCoreVoltage(665_000, 0));
        Assert.IsNull(WindowsNativeGpuApi.DecodeNvidiaCoreVoltage(0, 0));
        Assert.IsNull(WindowsNativeGpuApi.DecodeNvidiaCoreVoltage(665_000, 1));
        Assert.IsNull(WindowsNativeGpuApi.DecodeNvidiaCoreVoltage(2_000_001, 0));

        var coreSample = new int[17];
        coreSample[1] = 1;
        coreSample[5] = 42;
        coreSample[6] = 1;
        Assert.AreEqual<int?>(42, WindowsNativeGpuApi.DecodeNvidiaCoreTemperature(coreSample));
        coreSample[1] = 2;
        coreSample[10] = 45;
        coreSample[11] = 1;
        Assert.IsNull(WindowsNativeGpuApi.DecodeNvidiaCoreTemperature(coreSample));

        var rows = new SuppliedApi([
            new(PerformanceCounterKind.NvidiaHotspotTemperature, "nvml-gpu-00", 49.40625),
            new(PerformanceCounterKind.NvidiaMemoryJunctionTemperature, "nvml-gpu-00", 62)]);
        using var reader = new NativeGpuReader(rows, TimeProvider.System, MeasurementQuality.Measured);
        var capture = reader.Capture(Guid.NewGuid(), "windows-system/v1", 1, CancellationToken.None);
        Assert.HasCount(2, capture.Readings);
        Assert.AreEqual("gpu.nvidia.hotspot.temperature", capture.Readings[0].Measurement.MetricId);
        Assert.AreEqual("gpu.nvidia.memory.junction.temperature", capture.Readings[1].Measurement.MetricId);
        Assert.IsTrue(capture.Readings.All(row => row.Measurement.Source == "NVIDIA.NVAPI/v1" && row.Alias == "nvml-gpu-00"));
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
