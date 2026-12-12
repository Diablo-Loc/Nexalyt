using System.IO;
using System.Runtime.InteropServices;
using System.Text;
namespace Nexalyt.Desktop;

// Small deterministic D3D11 compute/readback workload. All calls live in the
// disposable workload child, never UI/collector. System32 DLLs, no shader input.
internal sealed class HardwareGpu : IDisposable
{
    internal const int Elements = 262144;
    internal const int ComputeRounds = 8192;
    internal const int ComputeDispatches = 512;
    internal const string Shader = """
        RWStructuredBuffer<uint> data : register(u0);
        cbuffer Test : register(b0) { uint seed; uint baseIndex; uint mode; uint rounds; }
        [numthreads(256,1,1)] void main(uint3 id : SV_DispatchThreadID) {
          uint x;
          if(mode==2) { x=((id.x+baseIndex)*2654435761u)^seed; }
          else if(mode==1 || mode==3) { x=mode==3 ? data[id.x] : id.x^seed; [loop] for(uint j=0;j<rounds;j++) x=x*1664525u+1013904223u; }
          else { x=id.x^123; [unroll] for(uint j=0;j<32;j++) x=(x^(x>>13))*1664525u+1013904223u; }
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
    [StructLayout(LayoutKind.Sequential)] private struct MemoryBudget { internal ulong Budget, Usage, AvailableReservation, Reservation; }
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int QueryBudget(nint self, uint node, uint group, out MemoryBudget info);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void Update(nint self, nint resource, uint subresource, nint box, nint data, uint row, uint depth);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void SetConstants(nint self, uint first, uint count, ref nint buffer);
    private nint _device, _context, _buffer, _staging, _shader, _view, _constant, _constantData;
    private readonly List<(nint Buffer, nint View)> _memory = [];
    private readonly bool _compute;
    private readonly (uint A, uint B) _computeTransform;
    private readonly int _vramMiB;
    private readonly int _elements;
    private uint _seed = 1;
    internal long VerifiedBytes => _vramMiB > 0 ? _vramMiB * 1048576L : Elements * 4;
    internal static uint MemoryWord(uint index, uint seed) => unchecked(index * 2654435761u) ^ seed;
    internal static (uint A, uint B) Affine(int rounds)
    {
        uint a = 1, b = 0;
        unchecked { for (var i = 0; i < rounds; i++) { a *= 1664525u; b = b * 1664525u + 1013904223u; } }
        return (a, b);
    }
    internal ulong AdapterLuid { get; }
    internal HardwareGpu(int index, ulong? expected, bool compute = false, int vramMiB = 0)
    {
        if (index is < 0 or > 15 || expected is null || !Environment.Is64BitProcess) { throw new IOException("GpuSelectionRequired"); }
        if (vramMiB is < 0 or > 4096 || vramMiB % 16 != 0) { throw new IOException("VramAllocationLimit"); }
        _compute = compute; _computeTransform = compute && vramMiB == 0 ? Affine(ComputeRounds * ComputeDispatches) : default; _vramMiB = vramMiB; _elements = vramMiB > 0 ? 16 * 1024 * 1024 / 4 : Elements;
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
            if (vramMiB > 0)
            {
                var bytes = (ulong)vramMiB * 1048576; var dedicated = BitConverter.ToUInt64(description, 272);
                var iid3 = new Guid("645967A4-1392-4310-A798-8053CE3E93FD"); nint adapter3 = 0;
                try
                {
                    Marshal.ThrowExceptionForHR(Marshal.QueryInterface(adapter, in iid3, out adapter3));
                    Marshal.ThrowExceptionForHR(Method<QueryBudget>(adapter3, 14)(adapter3, 0, 0, out var budget));
                    if (bytes > dedicated / 2 || budget.Budget <= budget.Usage || bytes > (budget.Budget - budget.Usage) / 2)
                    { throw new IOException("VramBudgetInsufficientKeepHalfFree"); }
                }
                finally { Release(ref adapter3); }
            }
            AdapterLuid = expected.Value;
            uint[] levels = [0xb000]; Marshal.ThrowExceptionForHR(D3D11CreateDevice(adapter, 0, 0, 0, levels, 1, 7, out _device, out _, out _context));
            var source = Encoding.ASCII.GetBytes(Shader);
            Marshal.ThrowExceptionForHR(D3DCompile(source, (nuint)source.Length, 0, 0, 0, Encoding.ASCII.GetBytes("main\0"), Encoding.ASCII.GetBytes("cs_5_0\0"), 1u << 15, 0, out blob, out messages));
            Marshal.ThrowExceptionForHR(Method<CreateShader>(_device, 18)(_device, Method<BlobPointer>(blob, 3)(blob), Method<BlobSize>(blob, 4)(blob), 0, out _shader));
            var normal = new BufferDescription { ByteWidth = (uint)_elements * 4, Usage = 0, BindFlags = 0x80, MiscFlags = 0x40, StructureByteStride = 4 };
            Marshal.ThrowExceptionForHR(Method<CreateBuffer>(_device, 3)(_device, ref normal, 0, out _buffer));
            var staging = new BufferDescription { ByteWidth = (uint)_elements * 4, Usage = 3, CpuAccessFlags = 0x20000 };
            Marshal.ThrowExceptionForHR(Method<CreateBuffer>(_device, 3)(_device, ref staging, 0, out _staging));
            var view = new UavDescription { ViewDimension = 1, NumElements = (uint)_elements };
            Marshal.ThrowExceptionForHR(Method<CreateUav>(_device, 8)(_device, _buffer, ref view, out _view));
            var constants = new BufferDescription { ByteWidth = 16, BindFlags = 4 };
            Marshal.ThrowExceptionForHR(Method<CreateBuffer>(_device, 3)(_device, ref constants, 0, out _constant));
            _constantData = Marshal.AllocHGlobal(16);
            Method<SetConstants>(_context, 71)(_context, 0, 1, ref _constant);
            if (_vramMiB > 0)
            {
                _memory.Add((_buffer, _view)); _buffer = 0; _view = 0;
                for (var chunk = 1; chunk < _vramMiB / 16; chunk++)
                {
                    nint buffer = 0, uav = 0;
                    try { Marshal.ThrowExceptionForHR(Method<CreateBuffer>(_device, 3)(_device, ref normal, 0, out buffer)); Marshal.ThrowExceptionForHR(Method<CreateUav>(_device, 8)(_device, buffer, ref view, out uav)); _memory.Add((buffer, uav)); buffer = 0; uav = 0; }
                    finally { Release(ref uav); Release(ref buffer); }
                }
            }
            Method<SetShader>(_context, 69)(_context, _shader, 0, 0);
            Method<SetViews>(_context, 68)(_context, 0, 1, ref _view, 0);
        }
        catch { Dispose(); throw; }
        finally { Release(ref blob); Release(ref messages); Release(ref adapter); Release(ref factory); }
    }
    internal long Verify(CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested(); _seed = unchecked(_seed * 1664525u + 1013904223u);
        if (_vramMiB == 0) { return VerifyBuffer(_buffer, _view, 0, token); }
        long errors = 0;
        // All allocations stay alive across every pass; unique addresses/seeds
        // make aliased/stuck buffers observable. Residency is Windows-managed.
        for (var i = 0; i < _memory.Count; i++) { token.ThrowIfCancellationRequested(); FillBuffer(_memory[i].View, (uint)i * (uint)_elements, token); }
        for (var i = 0; i < _memory.Count; i++) { errors += VerifyBuffer(_memory[i].Buffer, _memory[i].View, (uint)i * (uint)_elements, token); }
        return errors;
    }
    private void FillBuffer(nint view, uint baseIndex, CancellationToken token)
    {
        Marshal.WriteInt32(_constantData, 0, unchecked((int)_seed)); Marshal.WriteInt32(_constantData, 4, unchecked((int)baseIndex));
        Marshal.WriteInt32(_constantData, 8, _vramMiB > 0 ? 2 : _compute ? 1 : 0); Marshal.WriteInt32(_constantData, 12, ComputeRounds);
        Method<Update>(_context, 48)(_context, _constant, 0, 0, _constantData, 0, 0);
        Method<SetViews>(_context, 68)(_context, 0, 1, ref view, 0);
        // Runtime-bounded loop prevents compile-time reduction of the constant LCG.
        // More independent lanes and dependent dispatches amortize driver/readback gaps.
        // Each dispatch stays fixed; readback deadline/cancellation remain enforced.
        for (var n = 0; n < (_compute && _vramMiB == 0 ? ComputeDispatches : 1); n++)
        {
            token.ThrowIfCancellationRequested();
            // Every subsequent dispatch consumes the preceding output. The CPU
            // oracle verifies the whole chain, not512identical overwritten copies.
            if (n == 1) { Marshal.WriteInt32(_constantData, 8, 3); Method<Update>(_context, 48)(_context, _constant, 0, 0, _constantData, 0, 0); }
            Method<Dispatch>(_context, 41)(_context, (uint)_elements / 256, 1, 1);
        }
    }
    private long VerifyBuffer(nint buffer, nint view, uint baseIndex, CancellationToken token)
    {
        if (_vramMiB == 0) { FillBuffer(view, baseIndex, token); }
        Method<Copy>(_context, 47)(_context, _staging, buffer); Method<Flush>(_context, 111)(_context);
        var watch = System.Diagnostics.Stopwatch.StartNew(); Mapped mapped;
        while (true)
        {
            token.ThrowIfCancellationRequested(); var code = Method<Map>(_context, 14)(_context, _staging, 0, 1, 0x100000, out mapped);
            if (code >= 0) { break; }
            if (code != unchecked((int)0x887A000A)) { Marshal.ThrowExceptionForHR(code); }
            if (watch.ElapsedMilliseconds > 1500) { throw new IOException("GpuReadbackTimeout"); } Thread.Sleep(2);
        }
        try
        {
            long errors = 0; var affine = _computeTransform;
            for (var i = 0; i < _elements; i++)
            {
                if ((i & 16383) == 0) { token.ThrowIfCancellationRequested(); }
                var expected = _vramMiB > 0 ? MemoryWord((uint)i + baseIndex, _seed) : _compute ? unchecked(affine.A * ((uint)i ^ _seed) + affine.B) : HardwareWorkloads.Pattern((uint)i, 123);
                if (unchecked((uint)Marshal.ReadInt32(mapped.Data, i * 4)) != expected) { errors++; }
            }
            return errors;
        }
        finally { Method<Unmap>(_context, 15)(_context, _staging, 0); }
    }
    private static void Release(ref nint value) { if (value != 0) { Marshal.Release(value); value = 0; } }
    public void Dispose() { foreach (var item in _memory) { var view = item.View; var buffer = item.Buffer; Release(ref view); Release(ref buffer); } _memory.Clear();
        if (_constantData != 0) { Marshal.FreeHGlobal(_constantData); _constantData = 0; } Release(ref _constant); Release(ref _view); Release(ref _shader); Release(ref _staging); Release(ref _buffer); Release(ref _context); Release(ref _device); }
    [DllImport("dxgi.dll", ExactSpelling = true)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int CreateDXGIFactory1(ref Guid iid, out nint factory);
    [DllImport("d3d11.dll", ExactSpelling = true)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int D3D11CreateDevice(nint adapter, uint type, nint software, uint flags, [In] uint[] levels, uint count, uint sdk, out nint device, out uint selectedLevel, out nint context);
    [DllImport("d3dcompiler_47.dll", ExactSpelling = true)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int D3DCompile([In] byte[] source, nuint size, nint name, nint defines, nint include, [In] byte[] entry, [In] byte[] target, uint flags, uint effectFlags, out nint code, out nint errors);
}
