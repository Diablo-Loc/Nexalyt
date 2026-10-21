using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
public sealed class NativeBoundaryTests
{
    private static readonly string[] ImportNames = ["GetSystemTimes", "GlobalMemoryStatusEx", "GetSystemPowerStatus", "GetActiveProcessorGroupCount"];
    private static readonly string[] ReaderNames = ["ReadCpu", "ReadPhysicalMemory", "ReadBattery"];
    private static Type Boundary => typeof(InactiveMeasurementProvider).Assembly.GetType(
        "Nexalyt.Modules.Telemetry.WindowsSystemReader", throwOnError: true)!;

    [TestMethod]
    public void OnlyFourPrivateSystem32ReadImportsExistAndNoneAreInvoked()
    {
        var imports = typeof(InactiveMeasurementProvider).Assembly.GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            .Select(method => (Method: method, Import: method.GetCustomAttribute<DllImportAttribute>()))
            .Where(item => item.Import is not null).ToArray();
        CollectionAssert.AreEquivalent(ImportNames,
            imports.Select(item => item.Method.Name).ToArray());
        foreach (var (method, import) in imports)
        {
            Assert.AreEqual(Boundary, method.DeclaringType);
            Assert.IsTrue(method.IsPrivate && method.IsStatic);
            Assert.AreEqual("kernel32.dll", import!.Value);
            Assert.AreEqual(method.Name, import.EntryPoint);
            Assert.IsTrue(import.ExactSpelling);
            Assert.AreEqual(method.Name != "GetActiveProcessorGroupCount", import.SetLastError);
            Assert.AreEqual(DllImportSearchPath.System32,
                method.GetCustomAttribute<DefaultDllImportSearchPathsAttribute>()!.Paths);
            Assert.AreEqual(method.Name == "GetActiveProcessorGroupCount" ? typeof(ushort) : typeof(int), method.ReturnType);
            Assert.IsTrue(method.GetParameters().All(parameter => parameter.ParameterType.IsByRef));
        }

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
