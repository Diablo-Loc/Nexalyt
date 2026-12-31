using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
public sealed class NativeBoundaryTests
{
    private static readonly string[] ImportNames = ["GetSystemTimes", "GlobalMemoryStatusEx", "GetSystemPowerStatus", "GetActiveProcessorGroupCount", "EnumDisplayDevicesW", "PdhOpenQueryW", "PdhAddEnglishCounterW", "PdhGetCounterInfoW", "PdhExpandWildCardPathW", "PdhAddCounterW", "PdhRemoveCounter", "PdhCollectQueryData", "PdhGetFormattedCounterValue", "PdhGetFormattedCounterArrayW", "PdhCloseQuery", "CreateFileW", "DeviceIoControl", "CreateFileW", "NtCreateFile", "GetFileInformationByHandleEx", "GetKernelObjectSecurity", "NtSetInformationFile", "DXCoreCreateAdapterFactory", "nvmlInitWithFlags", "nvmlShutdown", "nvmlDeviceGetCount_v2", "nvmlDeviceGetHandleByIndex_v2", "nvmlDeviceGetMemoryInfo", "nvmlDeviceGetMemoryInfo_v2", "nvmlDeviceGetTemperature", "nvmlDeviceGetClockInfo", "nvmlDeviceGetPowerUsage", "nvmlDeviceGetPowerManagementLimitConstraints", "nvmlDeviceGetUtilizationRates", "nvmlDeviceGetName", "CallNtPowerInformation", "DisplayConfigGetDeviceInfo", "CM_Get_Device_Interface_PropertyW", "CM_Locate_DevNodeW", "CM_Get_DevNode_PropertyW", "ctlInit", "ctlEnumerateDevices", "ctlGetDeviceProperties", "ctlPowerTelemetryGet", "ctlClose", "ctlEnumTemperatureSensors", "ctlTemperatureGetProperties", "ctlTemperatureGetState", "nvmlDeviceGetFieldValues", "nvmlDeviceGetThermalSettings", "nvmlDeviceGetNumFans", "nvmlDeviceGetFanSpeedRPM", "nvmlDeviceGetPciInfo_v3", "nvapi_QueryInterface", "SetupDiGetClassDevsW", "SetupDiEnumDeviceInterfaces", "SetupDiGetDeviceInterfaceDetailW", "SetupDiDestroyDeviceInfoList", "CreateFileW", "DeviceIoControl"];
    private static readonly string[] ReaderNames = ["ReadCpu", "ReadPhysicalMemory", "ReadBattery"];
    private static Type Boundary => typeof(InactiveMeasurementProvider).Assembly.GetType(
        "Nexalyt.Modules.Telemetry.WindowsSystemReader", throwOnError: true)!;

    private static Type GpuBoundary => typeof(InactiveMeasurementProvider).Assembly.GetType(
        "Nexalyt.Modules.Telemetry.WindowsDisplayAdapterReader", throwOnError: true)!;

    [TestMethod]
    public void OnlyApprovedPrivateSystem32ImportsExistAndNoneAreInvoked()
    {
        var imports = typeof(InactiveMeasurementProvider).Assembly.GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            .Select(method => (Method: method, Import: method.GetCustomAttribute<DllImportAttribute>()))
            .Where(item => item.Import is not null).ToArray();
        CollectionAssert.AreEquivalent(ImportNames,
            imports.Select(item => item.Method.Name).ToArray());
        foreach (var (method, import) in imports)
        {
            if (method.DeclaringType == typeof(WindowsRecordingFileApi))
            {
                Assert.IsTrue(method.IsPrivate && method.IsStatic);
                Assert.AreEqual(method.Name is "NtCreateFile" or "NtSetInformationFile" ? "ntdll.dll" : method.Name == "GetKernelObjectSecurity" ? "advapi32.dll" : "kernel32.dll", import!.Value);
                Assert.AreEqual(method.Name, import.EntryPoint); Assert.IsTrue(import.ExactSpelling);
                Assert.AreEqual(method.Name is not ("NtCreateFile" or "NtSetInformationFile"), import.SetLastError);
                Assert.AreEqual(DllImportSearchPath.System32, method.GetCustomAttribute<DefaultDllImportSearchPathsAttribute>()!.Paths);
                Assert.AreEqual(method.Name == "CreateFileW" ? typeof(Microsoft.Win32.SafeHandles.SafeFileHandle) : typeof(int), method.ReturnType);
                continue;
            }
            if (method.DeclaringType == typeof(CardEnvironmentReader))
            {
                var displayConfig = method.Name == "DisplayConfigGetDeviceInfo";
                Assert.IsTrue(method.IsPrivate && method.IsStatic);
                Assert.AreEqual(displayConfig ? "user32.dll" : "cfgmgr32.dll", import!.Value);
                Assert.IsTrue(import.ExactSpelling);
                Assert.IsFalse(import.SetLastError);
                Assert.AreEqual(method.Name, import.EntryPoint);
                Assert.AreEqual(displayConfig ? typeof(int) : typeof(uint), method.ReturnType);
                Assert.AreEqual(DllImportSearchPath.System32, method.GetCustomAttribute<DefaultDllImportSearchPathsAttribute>()!.Paths);
                continue;
            }
            if (method.DeclaringType == typeof(IntelUhdObservationProvider))
            {
                Assert.IsTrue(method.IsPrivate && method.IsStatic);
                Assert.AreEqual("ControlLib.dll", import!.Value);
                Assert.IsTrue(import.ExactSpelling);
                Assert.IsFalse(import.SetLastError);
                Assert.AreEqual(method.Name, import.EntryPoint);
                Assert.AreEqual(typeof(uint), method.ReturnType);
                Assert.AreEqual(DllImportSearchPath.System32, method.GetCustomAttribute<DefaultDllImportSearchPathsAttribute>()!.Paths);
                continue;
            }
            if (method.DeclaringType == typeof(WindowsBatteryReader))
            {
                Assert.IsTrue(method.IsPrivate && method.IsStatic);
                Assert.AreEqual(method.Name.StartsWith("SetupDi", StringComparison.Ordinal) ? "setupapi.dll" : "kernel32.dll", import!.Value);
                Assert.AreEqual(method.Name, import.EntryPoint);
                Assert.IsTrue(import.ExactSpelling); Assert.AreEqual(method.Name != "SetupDiDestroyDeviceInfoList", import.SetLastError);
                Assert.AreEqual(DllImportSearchPath.System32, method.GetCustomAttribute<DefaultDllImportSearchPathsAttribute>()!.Paths);
                continue;
            }
            if (method.DeclaringType == typeof(WindowsNativeGpuApi))
            {
                var dx = method.Name == "DXCoreCreateAdapterFactory";
                var cpu = method.Name == "CallNtPowerInformation";
                var nvapi = method.Name == "nvapi_QueryInterface";
                Assert.IsTrue(method.IsPrivate && method.IsStatic);
                Assert.AreEqual(dx ? "dxcore.dll" : cpu ? "powrprof.dll" : nvapi ? "nvapi64.dll" : "nvml.dll", import!.Value);
                Assert.IsTrue(import.ExactSpelling); Assert.IsFalse(import.SetLastError);
                Assert.AreEqual(method.Name, import.EntryPoint);
                Assert.AreEqual(dx || cpu ? typeof(int) : nvapi ? typeof(nint) : typeof(uint), method.ReturnType);
                Assert.AreEqual(dx || cpu ? CallingConvention.Winapi : CallingConvention.Cdecl, import.CallingConvention);
                Assert.AreEqual(DllImportSearchPath.System32, method.GetCustomAttribute<DefaultDllImportSearchPathsAttribute>()!.Paths);
                continue;
            }
            var display = method.Name == "EnumDisplayDevicesW";
            var nvme = method.Name is "CreateFileW" or "DeviceIoControl";
            var pdh = method.Name.StartsWith("Pdh", StringComparison.Ordinal);
            Assert.AreEqual(nvme ? typeof(WindowsNvmeApi) : pdh ? typeof(WindowsPdhApi) : display ? GpuBoundary : Boundary, method.DeclaringType);
            Assert.IsTrue(method.IsPrivate && method.IsStatic);
            Assert.AreEqual(pdh ? "pdh.dll" : display ? "user32.dll" : "kernel32.dll", import!.Value);
            Assert.AreEqual(method.Name, import.EntryPoint);
            Assert.IsTrue(import.ExactSpelling);
            Assert.AreEqual(!pdh && !display && method.Name != "GetActiveProcessorGroupCount", import.SetLastError);
            Assert.AreEqual(DllImportSearchPath.System32,
                method.GetCustomAttribute<DefaultDllImportSearchPathsAttribute>()!.Paths);
            Assert.AreEqual(method.Name == "CreateFileW" ? typeof(Microsoft.Win32.SafeHandles.SafeFileHandle) : pdh ? typeof(uint) : method.Name == "GetActiveProcessorGroupCount" ? typeof(ushort) : typeof(int), method.ReturnType);
            if (pdh || nvme) { continue; }
            if (display)
            {
                var arguments = method.GetParameters(); Assert.HasCount(4, arguments);
                Assert.AreEqual(typeof(nint), arguments[0].ParameterType); Assert.AreEqual(typeof(uint), arguments[1].ParameterType);
                Assert.AreEqual(GpuBoundary.GetNestedType("DisplayDevice", BindingFlags.NonPublic)!.MakeByRefType(), arguments[2].ParameterType);
                Assert.AreEqual(typeof(uint), arguments[3].ParameterType);
            }
            else { Assert.IsTrue(method.GetParameters().All(parameter => parameter.ParameterType.IsByRef)); }
        }

        Assert.IsFalse(typeof(WindowsPdhApi).IsPublic); Assert.IsNull(typeof(WindowsPdhApi).TypeInitializer);
        Assert.IsFalse(GpuBoundary.IsPublic); Assert.IsNull(GpuBoundary.TypeInitializer);
        Assert.IsFalse(Boundary.IsPublic);
        Assert.IsNull(Boundary.TypeInitializer);
        Assert.AreEqual(0, typeof(WindowsObservationProvider).GetConstructors()
            .Count(constructor => constructor.GetParameters().Length == 0));
    }

    [TestMethod]
    public void NativeStructLayoutsMatchDocumentedX64FieldsWithoutCallingWindows()
    {
        AssertLayout("FileTime", 8, ("Low", 0), ("High", 4));
        AssertLayout("MemoryStatus", 64, ("Length", 0), ("MemoryLoad", 4),
            ("TotalPhysical", 8), ("AvailablePhysical", 16), ("TotalPageFile", 24),
            ("AvailablePageFile", 32), ("TotalVirtual", 40), ("AvailableVirtual", 48), ("AvailableExtendedVirtual", 56));
        Assert.AreEqual(24, Marshal.SizeOf(typeof(IntelUhdObservationProvider).GetNestedType("TemperatureProperties", BindingFlags.NonPublic)!));
        Assert.AreEqual(40, Marshal.SizeOf(typeof(WindowsNativeGpuApi).GetNestedType("NvFieldValue", BindingFlags.NonPublic)!));
        Assert.AreEqual(32, Marshal.SizeOf(typeof(WindowsBatteryReader).GetNestedType("InterfaceData", BindingFlags.NonPublic)!));
        Assert.AreEqual(64, Marshal.SizeOf(typeof(WindowsNativeGpuApi).GetNestedType("NvThermal", BindingFlags.NonPublic)!));
        Assert.AreEqual(12, Marshal.SizeOf(typeof(WindowsNativeGpuApi).GetNestedType("NvFan", BindingFlags.NonPublic)!));
        AssertLayout("PowerStatus", 12, ("AcLineStatus", 0), ("BatteryFlags", 1),
            ("BatteryPercent", 2), ("SystemStatusFlag", 3), ("BatteryLifeTime", 4), ("BatteryFullLifeTime", 8));
    }

    [TestMethod]
    public void ReaderSeamHasOnlyThreeTypedReadsAndNoActivationFactory()
    {
        CollectionAssert.AreEquivalent(ReaderNames,
            typeof(IWindowsSystemReader).GetMethods().Select(method => method.Name).ToArray());
        Assert.IsTrue(typeof(IWindowsSystemReader).GetMethods().All(method => method.GetParameters().Length == 0));
        var publicTypes = typeof(InactiveMeasurementProvider).Assembly.GetExportedTypes();
        Assert.IsFalse(publicTypes.Any(type => type != typeof(IWindowsSystemReader) && typeof(IWindowsSystemReader).IsAssignableFrom(type)));
    }

    [TestMethod]
    public void CompiledGpuBindingLayoutAndPureProjectionMatchNativeShapeWithoutCallingReader()
    {
        var type = GpuBoundary.GetNestedType("DisplayDevice", BindingFlags.NonPublic)!;
        Assert.AreEqual(LayoutKind.Sequential, type.StructLayoutAttribute!.Value); Assert.AreEqual(840, Marshal.SizeOf(type));
        Assert.AreEqual(new IntPtr(0), Marshal.OffsetOf(type, "Size")); Assert.AreEqual(new IntPtr(4), Marshal.OffsetOf(type, "DeviceName"));
        Assert.AreEqual(new IntPtr(68), Marshal.OffsetOf(type, "Description")); Assert.AreEqual(new IntPtr(324), Marshal.OffsetOf(type, "Flags"));
        Assert.AreEqual(new IntPtr(328), Marshal.OffsetOf(type, "Ignored"));
        var raw = new byte[840]; Array.Fill(raw, (byte)0x51); raw.AsSpan(68, 256).Clear();
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(raw, 840);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(raw.AsSpan(324), 5);
        System.Text.Encoding.Unicode.GetBytes("GPU \u03A9\0private-unused").CopyTo(raw, 68);
        var value = Project(raw, type);
        Assert.IsTrue(value.Succeeded); Assert.AreEqual("GPU \u03A9", value.Description); Assert.AreEqual(5u, value.StateFlags);
        raw.AsSpan(68, 256).Clear(); // Empty name remains empty here; the capture policy supplies the safe label.
        Assert.AreEqual(string.Empty, Project(raw, type).Description);
        System.Text.Encoding.Unicode.GetBytes(new string('x', 128)).CopyTo(raw, 68);
        Assert.AreEqual(new string('x', 128), Project(raw, type).Description); // No terminator: bounded at128 words, never crosses into flags/IDs.
        Assert.IsFalse(typeof(InactiveMeasurementProvider).Assembly.GetExportedTypes().Any(candidate => candidate != typeof(IDisplayAdapterReader) &&
            typeof(IDisplayAdapterReader).IsAssignableFrom(candidate)));
    }

    private static DisplayAdapterRead Project(byte[] raw, Type type)
    {
        // Reads managed supplied bytes into the ACTUAL compiled private struct; no unmanaged allocation,constructor or Read invocation.
        var boxed = typeof(NativeBoundaryTests).GetMethod(nameof(ReadSuppliedStruct), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(type).Invoke(null, [raw]);
        return (DisplayAdapterRead)GpuBoundary.GetMethod("Project", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [boxed])!;
    }
    private static object ReadSuppliedStruct<T>(byte[] raw) where T : struct => System.Runtime.InteropServices.MemoryMarshal.Read<T>(raw);

    private static void AssertLayout(string name, int size, params (string Field, int Offset)[] fields)
    {
        var type = Boundary.GetNestedType(name, BindingFlags.NonPublic)!;
        Assert.AreEqual(LayoutKind.Sequential, type.StructLayoutAttribute!.Value);
        Assert.AreEqual(size, Marshal.SizeOf(type));
        foreach (var (field, offset) in fields)
        {
            Assert.AreEqual(offset, Marshal.OffsetOf(type, field).ToInt32(), name + "." + field);
        }
    }
}
