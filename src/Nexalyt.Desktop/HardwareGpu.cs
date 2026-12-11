using System.IO;
using System.Runtime.InteropServices;
using System.Text;
namespace Nexalyt.Desktop;

// Small deterministic D3D11 compute/readback workload. All calls live in the
// disposable workload child, never UI/collector. System32 DLLs, no shader input.
internal sealed class HardwareGpu : IDisposable
{
    internal const int Elements = 65536;
    internal const string Shader = """
        RWStructuredBuffer<uint> data : register(u0);
        [numthreads(256,1,1)] void main(uint3 id : SV_DispatchThreadID) {
          uint x = id.x ^ 123;
          [unroll] for(uint j=0;j<32;j++) x=(x^(x>>13))*1664525u+1013904223u;
          data[id.x]=x;
        }
        """;
    [StructLayout(LayoutKind.Sequential)] internal struct BufferDescription { internal uint ByteWidth, Usage, BindFlags, CpuAccessFlags, MiscFlags, StructureByteStride; }
    [StructLayout(LayoutKind.Sequential)] internal struct UavDescription { internal uint Format, ViewDimension, FirstElement, NumElements, Flags; }
    [StructLayout(LayoutKind.Sequential)] internal struct Mapped { internal nint Data; internal uint RowPitch, DepthPitch; }
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int EnumAdapter(nint self, uint index, out nint adapter);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int AdapterDescription(nint self, [Out] byte[] description);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateBuffer(nint self, ref BufferDescription description, nint initial, out nint buffer);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateUav(nint self, nint resource, ref UavDescription description, out nint view);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateShader(nint self, nint code, nuint length, nint linkage, out nint shader);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void SetShader(nint self, nint shader, nint instances, uint count);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void SetViews(nint self, uint start, uint count, ref nint view, nint counters);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Dispatch(nint self, uint x, uint y, uint z);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Copy(nint self, nint destination, nint source);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Map(nint self, nint resource, uint subresource, uint type, uint flags, out Mapped mapped);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Unmap(nint self, nint resource, uint subresource);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Flush(nint self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate nint BlobPointer(nint self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate nuint BlobSize(nint self);
    private static T Method<T>(nint instance, int slot) where T : Delegate => instance == 0 ? throw new IOException("D3DObjectMissing") : Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), slot * nint.Size));
    private nint _device, _context, _buffer, _staging, _shader, _view;
    internal ulong AdapterLuid { get; }
    internal HardwareGpu(int index, ulong? expected)
    {
        if (index is < 0 or > 15 || expected is null || !Environment.Is64BitProcess) { throw new IOException("GpuSelectionRequired"); }
        nint factory = 0, adapter = 0, blob = 0, messages = 0;
        try
        {
            var iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387"); Marshal.ThrowExceptionForHR(CreateDXGIFactory1(ref iid, out factory));
            var description = new byte[312]; var matched = false;
            for (uint candidate = 0; candidate < 16; candidate++)
            {
                Release(ref adapter);
                var found = Method<EnumAdapter>(factory, 12)(factory, candidate, out adapter);
                if (found == unchecked((int)0x887A0002)) { break; } Marshal.ThrowExceptionForHR(found);
                Marshal.ThrowExceptionForHR(Method<AdapterDescription>(adapter, 10)(adapter, description));
                if (BitConverter.ToUInt64(description, 296) == expected && (BitConverter.ToUInt32(description, 304) & 2) == 0) { matched = true; break; }
            }
            if (!matched) { throw new IOException("GpuIdentityMismatchOrSoftware"); }
            AdapterLuid = expected.Value;
            uint[] levels = [0xb000]; Marshal.ThrowExceptionForHR(D3D11CreateDevice(adapter, 0, 0, 0, levels, 1, 7, out _device, out _, out _context));
            var source = Encoding.ASCII.GetBytes(Shader);
            Marshal.ThrowExceptionForHR(D3DCompile(source, (nuint)source.Length, 0, 0, 0, Encoding.ASCII.GetBytes("main\0"), Encoding.ASCII.GetBytes("cs_5_0\0"), 1u << 15, 0, out blob, out messages));
            Marshal.ThrowExceptionForHR(Method<CreateShader>(_device, 18)(_device, Method<BlobPointer>(blob, 3)(blob), Method<BlobSize>(blob, 4)(blob), 0, out _shader));
            var normal = new BufferDescription { ByteWidth = Elements * 4, Usage = 0, BindFlags = 0x80, MiscFlags = 0x40, StructureByteStride = 4 };
            Marshal.ThrowExceptionForHR(Method<CreateBuffer>(_device, 3)(_device, ref normal, 0, out _buffer));
            var staging = new BufferDescription { ByteWidth = Elements * 4, Usage = 3, CpuAccessFlags = 0x20000 };
            Marshal.ThrowExceptionForHR(Method<CreateBuffer>(_device, 3)(_device, ref staging, 0, out _staging));
            var view = new UavDescription { ViewDimension = 1, NumElements = Elements };
            Marshal.ThrowExceptionForHR(Method<CreateUav>(_device, 8)(_device, _buffer, ref view, out _view));
            Method<SetShader>(_context, 69)(_context, _shader, 0, 0);
            Method<SetViews>(_context, 68)(_context, 0, 1, ref _view, 0);
        }
        catch { Dispose(); throw; }
        finally { Release(ref blob); Release(ref messages); Release(ref adapter); Release(ref factory); }
    }
    internal long Verify()
    {
        Method<Dispatch>(_context, 41)(_context, Elements / 256, 1, 1);
        Method<Copy>(_context, 47)(_context, _staging, _buffer); Method<Flush>(_context, 111)(_context);
        var watch = System.Diagnostics.Stopwatch.StartNew(); Mapped mapped;
        while (true)
        {
            var code = Method<Map>(_context, 14)(_context, _staging, 0, 1, 0x100000, out mapped);
            if (code >= 0) { break; }
            if (code != unchecked((int)0x887A000A)) { Marshal.ThrowExceptionForHR(code); }
            if (watch.ElapsedMilliseconds > 1500) { throw new IOException("GpuReadbackTimeout"); } Thread.Sleep(2);
        }
        try
        {
            long errors = 0;
            for (var i = 0; i < Elements; i++) { if (unchecked((uint)Marshal.ReadInt32(mapped.Data, i * 4)) != HardwareWorkloads.Pattern((uint)i, 123)) { errors++; } }
            return errors;
        }
        finally { Method<Unmap>(_context, 15)(_context, _staging, 0); }
    }
    private static void Release(ref nint value) { if (value != 0) { Marshal.Release(value); value = 0; } }
    public void Dispose() { Release(ref _view); Release(ref _shader); Release(ref _staging); Release(ref _buffer); Release(ref _context); Release(ref _device); }
    [DllImport("dxgi.dll", ExactSpelling = true)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int CreateDXGIFactory1(ref Guid iid, out nint factory);
    [DllImport("d3d11.dll", ExactSpelling = true)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int D3D11CreateDevice(nint adapter, uint type, nint software, uint flags, [In] uint[] levels, uint count, uint sdk, out nint device, out uint selectedLevel, out nint context);
    [DllImport("d3dcompiler_47.dll", ExactSpelling = true)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int D3DCompile([In] byte[] source, nuint size, nint name, nint defines, nint include, [In] byte[] entry, [In] byte[] target, uint flags, uint effectFlags, out nint code, out nint errors);
}
