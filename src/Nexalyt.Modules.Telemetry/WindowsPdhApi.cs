using System.Runtime.InteropServices;

namespace Nexalyt.Modules.Telemetry;

// System32 bindings used by the isolated collector; ordinary tests never invoke this type.
internal sealed class WindowsPdhApi : IPdhArrayApi
{
    public uint Open(out nint query) => PdhOpenQueryW(0, 0, out query);
    public uint AddEnglish(nint query, string path, out nint counter) => PdhAddEnglishCounterW(query, path, 0, out counter);
    public uint Add(nint query, string path, out nint counter) => PdhAddCounterW(query, path, 0, out counter);
    public uint Remove(nint counter) => PdhRemoveCounter(counter);
    public uint Collect(nint query) => PdhCollectQueryData(query);
    public uint Value(nint counter, out uint type, out PdhFormattedValue value) =>
        PdhGetFormattedCounterValue(counter, 0x00009200, out type, out value); // DOUBLE | NOSCALE | NOCAP100; validate, never clamp.
    public uint Close(nint query) => PdhCloseQuery(query);

    public uint ReadArray(nint counter, byte[] buffer, ref uint bytes, out uint count, out ulong baseAddress)
    {
        if (bytes > buffer.Length) { throw new ArgumentOutOfRangeException(nameof(bytes)); }
        var pin = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try
        {
            var address = pin.AddrOfPinnedObject();
            baseAddress = (ulong)(nuint)address;
            return PdhGetFormattedCounterArrayW(counter, 0x9200, ref bytes, out count, address);
        }
        finally { pin.Free(); }
    }

    public uint Info(nint counter, byte[]? buffer, ref uint bytes, out nuint baseAddress)
    {
        baseAddress = 0;
        if (buffer is null) { return PdhGetCounterInfoW(counter, 0, ref bytes, 0); }
        if (bytes > buffer.Length) { throw new ArgumentOutOfRangeException(nameof(bytes)); }
        var pin = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try
        {
            var address = pin.AddrOfPinnedObject();
            baseAddress = (nuint)address;
            return PdhGetCounterInfoW(counter, 0, ref bytes, address);
        }
        finally { pin.Free(); }
    }

    public uint Expand(string path, byte[]? buffer, ref uint characters)
    {
        if (buffer is null) { return PdhExpandWildCardPathW(0, path, 0, ref characters, 0); }
        if (characters > buffer.Length / 2) { throw new ArgumentOutOfRangeException(nameof(characters)); }
        var pin = GCHandle.Alloc(buffer, GCHandleType.Pinned);
        try { return PdhExpandWildCardPathW(0, path, pin.AddrOfPinnedObject(), ref characters, 0); }
        finally { pin.Free(); }
    }

    [DllImport("pdh.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PdhOpenQueryW(nint dataSourceNull, nuint userDataZero, out nint query);
    [DllImport("pdh.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PdhAddEnglishCounterW(nint query, string localAllowlistedPath, nuint userDataZero, out nint counter);
    [DllImport("pdh.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PdhGetCounterInfoW(nint counter, byte retrieveExplainTextFalse, ref uint bytes, nint buffer);
    [DllImport("pdh.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PdhExpandWildCardPathW(nint dataSourceNull, string localizedPath, nint buffer, ref uint characters, uint flagsZero);
    [DllImport("pdh.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PdhAddCounterW(nint query, string expandedLocalPath, nuint userDataZero, out nint counter);
    [DllImport("pdh.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PdhRemoveCounter(nint counter);
    [DllImport("pdh.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PdhGetFormattedCounterValue(nint counter, uint format, out uint type, out PdhFormattedValue value);
    [DllImport("pdh.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PdhCloseQuery(nint query);
    [DllImport("pdh.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint bytes, out uint count, nint buffer);
}
