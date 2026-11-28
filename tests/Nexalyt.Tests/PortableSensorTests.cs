using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class PortableSensorTests
{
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
        signed["nvml.dll"] = new('D', 64);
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
    public void SupportDiagnosticsKeepOnlyFixedStateCodesAndNoSensitiveFailureMessages()
    {
        SupportSourceState.StartupFailure("C:\\private\\account\\secret-key");
        SupportSourceState.UpdateSensors("C:\\private\\account\\secret-key");
        Assert.AreEqual("DeploymentVerificationFailed", SupportSourceState.Current.DeploymentFailure);
        Assert.AreEqual("Failed", SupportSourceState.Current.Sensors);
        SupportSourceState.UpdateSensors("PermissionDenied");
        Assert.AreEqual("PermissionDenied", SupportSourceState.Current.Sensors);
    }
}
