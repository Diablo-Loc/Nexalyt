using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Win32.SafeHandles;
using Nexalyt.Contracts;
namespace Nexalyt.LatencyHost;

internal interface ILatencySessionApi
{
    uint Start(string name, byte[] properties, out ulong handle);
    uint Control(ulong handle, string name, byte[] properties, uint mode);
}

// Fixed modern kernel session, never NT Kernel Logger, never replace/attach/restart.
// Do not call TraceEventSession.Stop: upstream also resets global sampling settings.
internal sealed class LatencySessionLease(Guid nonce, ILatencySessionApi api)
{
    private readonly string _name = LatencyProtocol.SessionName(nonce);
    private ulong _handle;
    internal bool Started => _handle != 0;
    internal bool Stopped { get; private set; }
    internal long EventsLost { get; private set; }
    internal long BuffersLost { get; private set; }
    internal static uint Keywords => 0x10000000u | (uint)(KernelTraceEventParser.Keywords.DeferedProcedureCalls | KernelTraceEventParser.Keywords.Interrupt |
        KernelTraceEventParser.Keywords.ImageLoad | KernelTraceEventParser.Keywords.Process | KernelTraceEventParser.Keywords.Thread | KernelTraceEventParser.Keywords.MemoryHardFaults);
    internal static byte[] Properties(string name, bool start, bool gaming = false)
    {
        if (!name.StartsWith("Nexalyt-Latency-", StringComparison.Ordinal) || !Guid.TryParseExact(name[16..], "N", out var id) || id == Guid.Empty) { throw new IOException("LatencySessionRejected"); }
        var text = Encoding.Unicode.GetBytes(name + "\0"); var data = new byte[120 + text.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(0), (uint)data.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(116), 120); text.CopyTo(data, 120);
        if (start)
        {
            if (id == new Guid("9e814aad-3204-11d2-9a82-006008a86939")) { throw new IOException("LatencyReservedSessionGuid"); }
            id.TryWriteBytes(data.AsSpan(24, 16)); // Private system logger must not use SystemTraceControlGuid.
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(40), 1); // QPC timestamps
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(44), 0x00020000); // WNODE_FLAG_TRACED_GUID
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(48), 64); // KiB per buffer
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(52), 64); // 4 MiB initial
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(56), 512); // 32 MiB maximum
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(64), 0x02000100); // SYSTEM_LOGGER | REAL_TIME
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(68), 1); // seconds per flush
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(72), Keywords | (gaming ?
                (uint)(KernelTraceEventParser.Keywords.DiskIO | KernelTraceEventParser.Keywords.DiskIOInit) : 0u));
        }
        return data;
    }
    internal void Start() => Start(false);
    internal void Start(bool gaming)
    {
        if (Started || Stopped) { throw new IOException("LatencySessionAlreadyUsed"); }
        var result = api.Start(_name, Properties(_name, true, gaming), out var handle);
        if (result != 0) { throw new Win32Exception((int)result); }
        if (handle == 0) { throw new IOException("LatencySessionHandleMissing"); }
        _handle = handle;
    }
    internal (long Events, long Buffers) Loss()
    {
        if (!Started || Stopped) { throw new IOException("LatencySessionNotOwned"); }
        var buffer = Properties(_name, false); var result = api.Control(_handle, _name, buffer, 0);
        if (result != 0) { throw new Win32Exception((int)result); }
        return (BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(88)), BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(100)));
    }
    internal bool Stop()
    {
        if (!Started || Stopped) { return true; }
        var properties = Properties(_name, false);
        var result = api.Control(_handle, _name, properties, 1);
        if (result == 0) { EventsLost = BinaryPrimitives.ReadUInt32LittleEndian(properties.AsSpan(88)); BuffersLost = BinaryPrimitives.ReadUInt32LittleEndian(properties.AsSpan(100)); }
        if (result is 0 or 4201) { Stopped = true; return true; }
        return false; // Caller retains ownership; never stop another named session or claim success.
    }
    internal sealed class WindowsApi : ILatencySessionApi
    {
        public uint Start(string name, byte[] properties, out ulong handle) => StartTraceW(out handle, name, properties);
        public uint Control(ulong handle, string name, byte[] properties, uint mode) => ControlTraceW(handle, name, properties, mode);
    }
    internal static bool IsParent(SafePipeHandle pipe, int expected) => expected > 0 && GetNamedPipeServerProcessId(pipe, out var actual) && actual == (uint)expected;
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint StartTraceW(out ulong handle, string name, [In, Out] byte[] properties);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint ControlTraceW(ulong handle, string name, [In, Out] byte[] properties, uint control);
    [DllImport("kernel32.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint process);
}
