extern alias SensorTrial;

using LibreHardwareMonitor.Hardware;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class PortableSensorTests
{
    private sealed class ChunkedInput(byte[] bytes, int chunk) : System.IO.MemoryStream(bytes, writable: false)
    {
        internal int Reads { get; private set; }
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        { Reads++; return base.ReadAsync(buffer[..Math.Min(buffer.Length, chunk)], cancellationToken); }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(7)]
    [DataRow(16384)]
    public async Task SensorTransportPreservesFragmentedUtf8AndCoalescedFrames(int chunk)
    {
        var first = System.Text.Encoding.UTF8.GetBytes("{\"Name\":\"Số đo thử\"}\r");
        var second = System.Text.Encoding.UTF8.GetBytes("{\"Sequence\":1}");
        using var stream = new ChunkedInput([.. first, (byte)'\n', .. second, (byte)'\n'], chunk);
        var reader = new PortableSensorSession.FrameReader(stream);
        CollectionAssert.AreEqual(first, (await reader.ReadAsync(CancellationToken.None)).ToArray());
        CollectionAssert.AreEqual(second, (await reader.ReadAsync(CancellationToken.None)).ToArray());
        var eof = await Assert.ThrowsExactlyAsync<System.IO.IOException>(async () => { await reader.ReadAsync(CancellationToken.None); });
        Assert.AreEqual("SensorHelperStopped", eof.Message);
    }

    [TestMethod]
    public async Task SensorTransportRetainsTheExactFrameLimitWithoutByteAtATimeAwaits()
    {
        var full = Enumerable.Repeat((byte)'x', PortableSensorProtocol.MaximumBytes).ToArray();
        using var stream = new ChunkedInput([.. full, (byte)'\n'], 16384);
        var reader = new PortableSensorSession.FrameReader(stream);
        CollectionAssert.AreEqual(full, (await reader.ReadAsync(CancellationToken.None)).ToArray());
        Assert.IsLessThanOrEqualTo(7, stream.Reads, "A full 96KiB frame needs bounded block reads, not 98,305 asynchronous byte reads.");
        using var oversized = new ChunkedInput([.. full, (byte)'x', (byte)'\n'], 16384);
        var limit = await Assert.ThrowsExactlyAsync<System.IO.IOException>(async () => { await new PortableSensorSession.FrameReader(oversized).ReadAsync(CancellationToken.None); });
        Assert.AreEqual("SensorFrameLimit", limit.Message);
        using var partial = new ChunkedInput([(byte)'{'], 1);
        var truncated = await Assert.ThrowsExactlyAsync<System.IO.IOException>(async () => { await new PortableSensorSession.FrameReader(partial).ReadAsync(CancellationToken.None); });
        Assert.AreEqual("SensorFrameTruncated", truncated.Message);
    }

    [TestMethod]
    public async Task SensorTransportHonorsCancellationEvenWithPrefetchedData()
    {
        using var stream = new ChunkedInput([(byte)'1', (byte)'\n', (byte)'2', (byte)'\n'], 16384);
        var reader = new PortableSensorSession.FrameReader(stream);
        await reader.ReadAsync(CancellationToken.None);
        using var stop = new CancellationTokenSource(); stop.Cancel();
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () => { await reader.ReadAsync(stop.Token); });
        Assert.AreEqual(1, stream.Reads, "Cancelling a buffered frame must not start another read or publish a sample.");
    }

    [TestMethod]
    public void SensorGroupsCannotInitializeRawDiskStorageOrUnreviewedSources()
    {
        var storage = false; var controller = false; var gpu = false;
        var failed = new List<string>();
        SensorTrial::Nexalyt.SensorHost.Program.EnableGroups([
            ("Storage", () => storage = true), ("Controller", () => controller = true),
            ("Gpu", () => gpu = true)], failed);
        Assert.IsFalse(storage); Assert.IsFalse(controller); Assert.IsTrue(gpu);
        Assert.HasCount(2, failed); Assert.AreEqual("Storage", failed[0]); Assert.AreEqual("Controller", failed[1]);
    }

    [TestMethod]
    public void MissingAndRejectedChannelsHaveDistinctReasonsWithoutFabricatingValues()
    {
        var sensor = new PortableSensorValue("/amdcpu/0", "Owned fixture", "Temperature", "CPU Package", "temp", null);
        var rows = PortableSensorProtocol.Normalize([sensor, sensor with { Id = "bad", Value = 255 }, sensor with { Id = "zero", Value = 0 }], out var partial);
        Assert.IsTrue(partial); Assert.HasCount(3, rows);
        Assert.AreEqual("SourceValueUnavailable", rows.Single(r => r.RawId == "temp").Reason);
        Assert.AreEqual("SourceValueRejected", rows.Single(r => r.RawId == "bad").Reason);
        Assert.IsNull(rows.Single(r => r.RawId == "bad").Value);
        Assert.AreEqual(0d, rows.Single(r => r.RawId == "zero").Value);
        Assert.IsTrue(PortableSensorProtocol.IsValid(new(0, 100, 0, 1024, true, "Partial", rows), 0, 0, 0, 200));
        Assert.IsFalse(PortableSensorProtocol.IsValid(new(0, 100, 0, 1024, true, "Partial", [rows[0] with { Reason = "PRIVATE-CANARY" }]), 0, 0, 0, 200));
    }

    [TestMethod]
    public void GroupInitializationFailureDoesNotDisableLaterSources()
    {
        var failed = new List<string>();
        var later = false;
        SensorTrial::Nexalyt.SensorHost.Program.EnableGroups([("Memory", () => throw new IOException("Owned fixture failure")),
            ("Gpu", () => later = true)], failed);
        Assert.IsTrue(later); Assert.HasCount(1, failed); Assert.AreEqual("Memory", failed[0]);
    }

    [TestMethod]
    public void PollingOmitsFailedParentsAndChildrenButKeepsFreshSiblingsWithinBudget()
    {
        var parent = new OwnedHardware("parent", true, new OwnedHardware("bad", true), new OwnedHardware("good", false));
        var values = new List<SensorTrial::Nexalyt.Desktop.PortableSensorValue>();
        var budget = 2; var partial = false;
        SensorTrial::Nexalyt.SensorHost.Program.Collect(parent, "/mainboard/0", values, ref budget, ref partial, 0);
        Assert.IsTrue(partial); Assert.HasCount(1, values);
        Assert.AreEqual("good", values[0].Hardware); Assert.AreEqual(42d, values[0].Value);
        Assert.AreEqual(1, budget);
        values.Clear(); budget = 0; partial = false;
        SensorTrial::Nexalyt.SensorHost.Program.Collect(parent, "/mainboard/0", values, ref budget, ref partial, 0);
        Assert.IsEmpty(values); Assert.IsTrue(partial);
    }

    [TestMethod]
    public void UpstreamCollisionsAreDisambiguatedButConflictingValuesAreNotMerged()
    {
        var first = new PortableSensorValue("/gpu-nvidia/0", "Owned GPU fixture", "Power", "GPU Package", "/gpu-nvidia/0/power/0", 18);
        var rail = first with { Name = "GPU Rail", Value = 12 };
        var safe = PortableSensorProtocol.Normalize([first, first, rail], out var partial);
        Assert.IsTrue(partial); Assert.HasCount(2, safe);
        Assert.AreNotEqual(safe[0].Id, safe[1].Id);
        Assert.AreEqual(first.Id, safe[0].RawId);
        Assert.IsNull(safe[0].Value, "Extra GPU wattage must not bypass the original board-limit validation.");
        Assert.AreEqual("GpuPowerReferenceUnavailable", safe[0].Reason);
        Assert.IsTrue(PortableSensorProtocol.IsValid(new(0, 100, 0, 32 * 1024 * 1024, true, "Partial", safe), 0, 0, 0, 200));
        var conflict = PortableSensorProtocol.Normalize([first, first with { Value = 99 }], out partial);
        Assert.IsTrue(partial); Assert.IsEmpty(conflict);
    }
    [TestMethod]
    public void HostSignaturesPinThisMachinesBytesWithoutAcceptingForeignOrChangedFiles()
    {
        var held = new Dictionary<string, string> { ["dxcore.dll"] = new('A', 64), ["powrprof.dll"] = new('B', 64), ["nvml.dll"] = new('C', 64) };
        var signed = new Dictionary<string, string>(held);
        Assert.AreEqual(3, SystemSensorLibraries.Admit(held, signed)?.Count);
        var extra = new Dictionary<string, string>(held) { ["nvapi64.dll"] = new('F', 64) };
        Assert.AreEqual(3, SystemSensorLibraries.AdmitAvailable(held, extra)?.Count);
        signed["nvml.dll"] = new('D', 64);
        Assert.IsNull(SystemSensorLibraries.AdmitAvailable(held, signed));
        Assert.IsNull(SystemSensorLibraries.Admit(held, signed));
        signed.Remove("nvml.dll");
        Assert.AreEqual(2, SystemSensorLibraries.Admit(held, signed)?.Count, "An absent NVIDIA driver must not disable Windows or AMD sources.");
        signed["arbitrary.dll"] = new('E', 64);
        Assert.IsNull(SystemSensorLibraries.Admit(held, signed));
        Assert.IsNull(SystemSensorLibraries.Admit(held, null));
        held["nvapi64.dll"] = new('F', 64); signed = new(held);
        Assert.AreEqual(4, SystemSensorLibraries.Admit(held, signed)?.Count);
        signed["nvapi64.dll"] = new('E', 64);
        Assert.IsNull(SystemSensorLibraries.Admit(held, signed), "A signed different file is not the held source.");
    }

    [TestMethod]
    public void DimmProjectionRejectsThresholdsAmbiguousModulesAndInvalidValues()
    {
        var sensor = new PortableSensorValue("/memory/dimm/3", "Owned DIMM fixture", "Temperature", "DIMM #3", "canonical", 43.25)
            { RawId = "/memory/dimm/3/temperature/0" };
        var readings = MainViewModel.DimmTemperatures([sensor, sensor with { Name = "High limit", RawId = "/memory/dimm/3/temperature/3", Value = 100 },
            sensor with { Device = "/memory/dimm/4", Value = 126 }]);
        Assert.HasCount(1, readings); Assert.AreEqual(43.25d, readings[0].Celsius);
        StringAssert.Contains(readings[0].SourceHint, "Chưa xác minh khe vật lý");
        Assert.IsEmpty(MainViewModel.DimmTemperatures([sensor, sensor with { Value = 50 }]));
        Assert.IsEmpty(MainViewModel.DimmTemperatures([sensor with { Value = null }]));
    }

    [TestMethod]
    public void NvidiaMappingUsesFullSupportedPciIdentityRatherThanProductOrIndex()
    {
        Assert.IsTrue(Nexalyt.Modules.Telemetry.WindowsNativeGpuApi.SameNvidiaPci(0, 7, 1, 0x999910DE, 0xABCD1028, 7, 1, 0x999910DE, 0xABCD1028));
        Assert.IsFalse(Nexalyt.Modules.Telemetry.WindowsNativeGpuApi.SameNvidiaPci(0, 7, 1, 0x999910DE, 0xABCD1028, 8, 1, 0x999910DE, 0xABCD1028));
        Assert.IsFalse(Nexalyt.Modules.Telemetry.WindowsNativeGpuApi.SameNvidiaPci(1, 7, 1, 0x999910DE, 0xABCD1028, 7, 1, 0x999910DE, 0xABCD1028));
        Assert.IsFalse(Nexalyt.Modules.Telemetry.WindowsNativeGpuApi.SameNvidiaPci(0, 7, 1, 0x999910DE, 0xABCD1028, 7, 1, 0x999910DE, 0xABCD1025));
    }

    [TestMethod]
    public void FramesRejectFutureTimeDuplicateIdentityNonfiniteAndOutOfRangeValues()
    {
        var sensor = new PortableSensorValue("/amdcpu/0", "Owned AMD fixture", "Temperature", "CPU (Tctl/Tdie)", "/amdcpu/0/temperature/0", 62.5);
        var frame = new PortableSensorFrame(0, 100, 0, 32 * 1024 * 1024, false, "Ready", [sensor]);
        Assert.IsTrue(PortableSensorProtocol.IsValid(frame, 0, 0, 0, 200));
        Assert.IsFalse(PortableSensorProtocol.IsValid(frame with { SourceQpc = 201 }, 0, 0, 0, 200));
        Assert.IsFalse(PortableSensorProtocol.IsValid(frame with { Sequence = 1 }, 0, 0, 0, 200));
        Assert.IsFalse(PortableSensorProtocol.IsValid(frame with { Sensors = [sensor, sensor] }, 0, 0, 0, 200));
        Assert.IsFalse(PortableSensorProtocol.IsValid(frame with { Sensors = [sensor with { Value = double.NaN }] }, 0, 0, 0, 200));
        Assert.IsFalse(PortableSensorProtocol.IsValid(frame with { Sensors = [sensor with { Value = 151 }] }, 0, 0, 0, 200));
        Assert.IsFalse(PortableSensorProtocol.IsValid(frame with { PrivateBytes = 193 * 1024 * 1024 }, 0, 0, 0, 200));
        Assert.IsTrue(PortableSensorProtocol.IsValid(frame with { Sensors = [sensor with { Value = null }], Status = "Partial" }, 0, 0, 0, 200));
        Assert.IsFalse(PortableSensorProtocol.IsValid(frame with { MemoryStatus = "C:\\private\\raw-error" }, 0, 0, 0, 200));
        Assert.IsTrue(PortableSensorProtocol.IsValid(frame with { Status = "Starting", Sensors = [] }, 0, 0, 0, 200));
        Assert.IsFalse(PortableSensorProtocol.IsValid(frame with { Status = "Starting" }, 0, 0, 0, 200), "Startup progress cannot re-stamp sensor values.");
        Assert.IsTrue(PortableSensorProtocol.IsValid(frame with { Status = "Partial", FailedGroups = ["Memory", "Storage"] }, 0, 0, 0, 200));
        Assert.IsFalse(PortableSensorProtocol.IsValid(frame with { FailedGroups = ["Memory", "Memory"] }, 0, 0, 0, 200));
        Assert.IsFalse(PortableSensorProtocol.IsValid(frame with { FailedGroups = ["C:\\private\\error"] }, 0, 0, 0, 200));
    }

    [TestMethod]
    public void LongIntelInterfaceIdentityIsPreservedWithoutTruncationOrCrossDeviceCollision()
    {
        var device = "/gpu-intel-integrated/" + new string('A', 180);
        var source = new PortableSensorValue(device, "Owned Intel GPU fixture", "Temperature", "GPU Core", device + "/temperature/0", 52);
        var normalized = PortableSensorProtocol.Normalize([source, source with { Device = device + "B", Id = source.Id + "B" }], out var partial);
        Assert.IsFalse(partial); Assert.HasCount(2, normalized);
        Assert.IsTrue(normalized.All(s => s.Device.Length <= 100 && s.Device.StartsWith("/gpu-intel-integrated/", StringComparison.Ordinal)));
        Assert.AreNotEqual(normalized[0].Device, normalized[1].Device);
        Assert.IsTrue(normalized.All(s => s.RawId is null));
        Assert.IsTrue(PortableSensorProtocol.IsValid(new(0, 100, 0, 32 * 1024 * 1024, true, "Ready", normalized), 0, 0, 0, 200));
    }

    [TestMethod]
    public void PacketSelectionKeepsOtherDevicesOnManyCoreCpuAndNeverMergesGpuChannels()
    {
        var cpu = Enumerable.Range(0, 600).Select(index => new PortableSensorValue("/intelcpu/0", "Owned CPU fixture", "Clock", "CPU Core #" + index, "clock/" + index, 1000));
        var gpu = new PortableSensorValue("/gpu-amd/0", "Owned AMD fixture", "Temperature", "GPU Core", "temperature/0", 60);
        var normalized = PortableSensorProtocol.Normalize(cpu.Append(gpu).ToArray(), out var partial);
        Assert.IsTrue(partial); Assert.HasCount(256, normalized);
        Assert.AreEqual(60d, MainViewModel.PortableGpuValue(normalized.Where(s => s.Device == gpu.Device), "Temperature", "GPU Core"));
        Assert.IsNull(MainViewModel.PortableGpuValue([gpu, gpu with { Id = "temperature/1", Value = 70 }], "Temperature", "GPU Core"));
    }

    [TestMethod]
    public void OversubscribedPortableFramePreservesPackageReadingsAndStableIdentity()
    {
        var cores = Enumerable.Range(0, 600).Select(i =>
            new PortableSensorValue("/amdcpu/0", "CPU", "Temperature", $"Core {i}", $"temperature/{i}", 50));
        var die = new PortableSensorValue("/amdcpu/0", "CPU", "Temperature", "CPU (Tctl/Tdie)", "package", 67);
        var watts = die with { Kind = "Power", Name = "Package", Id = "watts", Value = 48 };
        var gpu = new PortableSensorValue("/gpu-amd/0", "GPU", "Load", "GPU Core", "load/0", 65);
        var dimm = new PortableSensorValue("/memory/dimm/0", "RAM", "Temperature", "DIMM", "/memory/dimm/0/temperature/0", 44);
        var expected = PortableSensorProtocol.Normalize([die, watts, gpu, dimm], out var clipped);
        Assert.IsFalse(clipped);
        var large = PortableSensorProtocol.Normalize([.. cores, die, watts, gpu, dimm], out clipped);
        Assert.IsTrue(clipped);
        Assert.HasCount(256, large);
        CollectionAssert.AreEquivalent(expected.Select(s => s.Id).ToArray(), large.Take(4).Select(s => s.Id).ToArray());
        Assert.AreEqual(67d, MainViewModel.CpuPackageValue(large.Where(s => s.Device == die.Device), "Temperature"));
        Assert.AreEqual(48d, MainViewModel.CpuPackageValue(large.Where(s => s.Device == die.Device), "Power"));
        Assert.AreEqual(44d, MainViewModel.DimmTemperatures(large).Single().Celsius);
        Assert.IsTrue(PortableSensorProtocol.IsValid(new(0, 100, 0, 1024, true, "Partial", large), 0, 0, 0, 200));
    }

    [TestMethod]
    public void PackageAttributionRejectsPartialMultiSocketAndAmbiguousChannels()
    {
        var a = new PortableSensorValue("/amdcpu/0", "CPU", "Power", "Package", "watts", 32);
        var b = a with { Device = "/amdcpu/1", Value = null };
        Assert.IsNull(MainViewModel.CpuPackageValue([a, b], "Power"));
        Assert.IsNull(MainViewModel.CpuPackageValue([b with { Kind = "Clock", Name = "Core #1" }, a], "Power"));
        Assert.IsNull(MainViewModel.CpuPackageValue([a, a with { Id = "watts2", Value = 30 }], "Power"));
        Assert.IsNull(MainViewModel.CpuPackageValue([a with { Value = double.NaN }], "Power"));
        var preferred = a with { Name = "CPU Package", Id = "package", Value = 30 };
        Assert.AreEqual(30d, MainViewModel.CpuPackageValue([a, preferred], "Power"));
        Assert.AreEqual(30d, MainViewModel.CpuPackageValue([preferred, a], "Power"));
        Assert.IsEmpty(PortableSensorProtocol.Normalize([a, a with { Hardware = "Different" }], out var partial));
        Assert.IsTrue(partial);
    }

    [TestMethod]
    public void PortableReceiverRejectsContradictoryStatusAndUnverifiedGpuWatts()
    {
        var gpu = new PortableSensorValue("/gpu-amd/0", "GPU", "Power", "GPU Package", "p", 100);
        var frame = new PortableSensorFrame(0, 100, 0, 1024, true, "Partial", [gpu]);
        Assert.IsFalse(PortableSensorProtocol.IsValid(frame, 0, 0, 0, 200));
        Assert.IsFalse(PortableSensorProtocol.IsValid(frame with { Sensors = [gpu with { Kind = "Load", Reason = "SourceValueRejected" }] }, 0, 0, 0, 200));
        Assert.IsTrue(PortableSensorProtocol.IsValid(frame with { Sensors = PortableSensorProtocol.Normalize([gpu], out _) }, 0, 0, 0, 200));
    }

    [TestMethod]
    public void CpuPackageSelectionPreservesMissingValuesAndDoesNotMergeMultipleCpusOrRails()
    {
        var sensor = new PortableSensorValue("/intelcpu/0", "Owned Intel fixture", "Power", "CPU Package", "package", 28);
        Assert.AreEqual(28d, MainViewModel.CpuPackageValue([sensor, sensor with { Name = "CPU Cores", Value = 16 }], "Power"));
        Assert.IsNull(MainViewModel.CpuPackageValue([sensor, sensor with { Device = "/intelcpu/1" }], "Power"));
        Assert.IsNull(MainViewModel.CpuPackageValue([sensor with { Value = null }], "Power"));
        Assert.AreEqual(0d, MainViewModel.CpuPackageValue([sensor with { Value = 0 }], "Power"));
        Assert.AreEqual(57d, MainViewModel.CpuPackageValue([sensor with { Device = "/amdcpu/0", Kind = "Temperature", Name = "Core (Tctl/Tdie)", Value = 57 }], "Temperature"));
        Assert.AreEqual(28d, MainViewModel.CpuPackageValue([sensor with { Device = "/amdcpu/0", Name = "Package" }], "Power"));
        Assert.IsTrue(PortableSensorProtocol.ValidValue("Voltage", -12), "Signed motherboard voltage rails are legitimate data.");
        Assert.IsTrue(PortableSensorProtocol.ValidValue("Current", -3), "Battery current can indicate discharge direction.");
        Assert.IsFalse(PortableSensorProtocol.ValidValue("Temperature", 255), "Unreported firmware sentinel must not be accepted as heat.");
        Assert.IsNull(PortableSensorProtocol.Unit("Control"), "Sensor controls are never exposed as an action channel.");
    }

    [TestMethod]
    public void HybridCoreClockDoesNotSubstituteBusOrEffectiveFrequency()
    {
        var sensor = new PortableSensorValue("/intelcpu/0", "Owned hybrid fixture", "Clock", "P-Core #1", "p1", 4480);
        Assert.AreEqual(4480d, MainViewModel.CpuCoreClock([sensor, sensor with { Name = "E-Core #1", Value = 3480 },
            sensor with { Name = "Bus Speed", Value = 10000 }, sensor with { Name = "CPU Core Effective", Value = 9000 }]));
        Assert.IsNull(MainViewModel.CpuCoreClock([sensor with { Value = null }]));
    }

    [TestMethod]
    [DoNotParallelize]
    public void SupportDiagnosticsKeepOnlyFixedStateCodesAndNoSensitiveFailureMessages()
    {
        SupportSourceState.StartupFailure("C:\\private\\account\\secret-key");
        SupportSourceState.UpdateSensors("C:\\private\\account\\secret-key");
        Assert.AreEqual("DeploymentVerificationFailed", SupportSourceState.Current.DeploymentFailure);
        Assert.AreEqual("Failed", SupportSourceState.Current.Sensors);
        SupportSourceState.UpdateSensors("PermissionDenied");
        Assert.AreEqual("PermissionDenied", SupportSourceState.Current.Sensors);
    }

    [TestMethod]
    [DoNotParallelize]
    public void StartupClassificationSurvivesTheSupportProjectionWithoutExceptionData()
    {
        Exception[] failures = [
            new System.IO.InvalidDataException("LabPathOutsidePrivateRoot"),
            new System.IO.FileNotFoundException("private-token", "C:\\private\\secret-key"),
            new System.IO.DirectoryNotFoundException("private-token"),
            new UnauthorizedAccessException("private-token"),
            new System.Security.SecurityException("private-token"),
            new System.IO.InvalidDataException("LabUntrustedWriterAcl"),
            new System.IO.InvalidDataException("LabUntrustedOwner"),
            new System.IO.InvalidDataException("LabReparsePath"),
            new System.IO.InvalidDataException("LabArtifactMismatch"),
            new System.IO.InvalidDataException("LabRequiresUnelevatedWindowsX64"),
            new System.IO.InvalidDataException("LabDeploymentIncomplete"),
            new System.IO.InvalidDataException("LabUnexpectedDeploymentEntry"),
            new System.IO.InvalidDataException("LabUiDeploymentMismatch"),
            new System.IO.InvalidDataException("LabDeploymentLayoutInvalid"),
            new System.Text.Json.JsonException("private-token"),
            new FormatException("private-token"),
            new System.IO.InvalidDataException("LabUntrustedWriterAcl\nprivate-token"),
            new InvalidOperationException("private-token", new InvalidOperationException("private-inner"))
        ];
        foreach (var failure in failures)
        {
            var expected = DevelopmentLab.DescribeStartupFailure(failure).Code;
            SupportSourceState.StartupFailure(expected);
            Assert.AreEqual(expected, SupportSourceState.Current.DeploymentFailure);
            var projected = SupportSourceState.Sanitize(SupportSourceState.Current);
            Assert.AreEqual(expected, projected.DeploymentFailure);
            Assert.IsFalse(System.Text.Json.JsonSerializer.Serialize(projected).Contains("private-", StringComparison.Ordinal));
        }
        SupportSourceState.StartupFailure("PreviewNotActivated");
        Assert.AreEqual("PreviewNotActivated", SupportSourceState.Sanitize(SupportSourceState.Current).DeploymentFailure);
    }

    [TestMethod]
    [DoNotParallelize]
    public void UnknownStartupCodesBecomeGenericButUnknownImportedCodesAreOmitted()
    {
        foreach (var unknown in new[] { "C:\\private\\secret-key", "UnknownDeploymentCode", "PreviewNotActivated\nprivate-token", "DeploymentVerificationFailed-extra" })
        {
            var imported = new SupportSources("NotStarted", "NotStarted", null, null, unknown);
            Assert.IsNull(SupportSourceState.Sanitize(imported).DeploymentFailure);
            SupportSourceState.StartupFailure(unknown);
            Assert.AreEqual("DeploymentVerificationFailed", SupportSourceState.Current.DeploymentFailure);
            Assert.AreEqual("DeploymentVerificationFailed", SupportSourceState.Sanitize(SupportSourceState.Current).DeploymentFailure);
        }
        Assert.IsNull(SupportSourceState.Sanitize(new("NotStarted", "NotStarted", null, null)).DeploymentFailure);
    }

    // The real traversal is exercised with in-memory library interfaces only. No
    // Computer, driver, registry, bus discovery or physical device is constructed.
    private sealed class OwnedHardware : IHardware
    {
        private readonly bool _fail;
        internal OwnedHardware(string name, bool fail, params IHardware[] children)
        {
            Name = name; _fail = fail; SubHardware = children; Identifier = new("fixture", name);
            Sensors = [new OwnedSensor(this)];
        }
        public HardwareType HardwareType => HardwareType.Motherboard;
        public Identifier Identifier { get; }
        public string Name { get; set; }
        public IHardware Parent => null!;
        public ISensor[] Sensors { get; }
        public IHardware[] SubHardware { get; }
        public IDictionary<string, string> Properties { get; } = new Dictionary<string, string>();
        public string GetReport() => "";
        public void Update() { if (_fail) { throw new IOException("Owned fixture failure"); } }
        public void Accept(IVisitor visitor) { }
        public void Traverse(IVisitor visitor) { }
        event SensorEventHandler IHardware.SensorAdded { add { } remove { } }
        event SensorEventHandler IHardware.SensorRemoved { add { } remove { } }
    }
    private sealed class OwnedSensor(IHardware hardware) : ISensor
    {
        public IControl Control => null!;
        public IHardware Hardware => hardware;
        public Identifier Identifier { get; } = new("fixture", hardware.Name, "temperature", "0");
        public int Index => 0;
        public bool IsDefaultHidden => false;
        public float? Max => 42;
        public float? Min => 42;
        public string Name { get; set; } = "Owned temperature";
        public IReadOnlyList<IParameter> Parameters => [];
        public SensorType SensorType => SensorType.Temperature;
        public float? Value => 42;
        public IEnumerable<SensorValue> Values => [];
        public TimeSpan ValuesTimeWindow { get; set; }
        public void ResetMin() { }
        public void ResetMax() { }
        public void ClearValues() { }
        public void Accept(IVisitor visitor) { }
        public void Traverse(IVisitor visitor) { }
    }
}
