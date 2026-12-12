using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;
using Nexalyt.Modules.Telemetry;
namespace Nexalyt.Desktop;

// On-demand workload child only: owned new file, aligned direct I/O, QD1.
// No raw-disk write, pre-existing file, cache purge, service or persistent engine.
internal static class HardwareStorage
{
    private const int Block = 1048576;
    internal static uint Word(long byteOffset) => unchecked((uint)(byteOffset / 4) * 2654435761u) ^ 0xA55A3CC3u;
    internal static double Percentile95(IReadOnlyList<double> values)
    { if (values.Count == 0) { return 0; } var sorted = values.Order().ToArray(); return sorted[(int)Math.Ceiling(sorted.Length * .95) - 1]; }
    internal static HardwareStorageResult Run(HardwareTestPlan plan, Action<long, long> progress, CancellationToken token)
    {
        plan.Validate(); if (!plan.StorageBenchmark || plan.StorageDisk is null) { throw new IOException("StorageBenchmarkMappingRequired"); }
        var drive = new DriveInfo(plan.Volume); var total = plan.DiskMiB * 1048576L;
        if (!drive.IsReady || drive.DriveType != DriveType.Fixed || drive.AvailableFreeSpace < 4L * 1024 * 1024 * 1024 + total) { throw new IOException("StorageReserveRequired"); }
        var before = HardwareStorageHealth.Read(plan.Volume, plan.StorageDisk, token);
        var peakC = before.Celsius; double? endC = null;
        void Thermal(HardwareStorageHealth.Sample sample, bool running)
        {
            peakC = sample.Celsius is { } celsius ? Math.Max(peakC ?? celsius, celsius) : peakC; endC = sample.Celsius;
            if (sample.Failure is not null || sample.Celsius is not { } c || !double.IsFinite(c) || c < 0 || c >= (running ? 65 : 55) ||
                sample.CriticalWarning != 0 || sample.MediaErrors > before.MediaErrors || DateTimeOffset.UtcNow - sample.At > TimeSpan.FromSeconds(3))
            { throw new IOException("StorageThermalOrHealthGuard"); }
        }
        Thermal(before, false);
        var last = Stopwatch.StartNew();
        void Check()
        {
            token.ThrowIfCancellationRequested();
            if (last.Elapsed >= TimeSpan.FromSeconds(1)) { Thermal(HardwareStorageHealth.Read(plan.Volume, plan.StorageDisk, token), true); last.Restart(); }
        }
        var folder = Path.Combine(plan.Volume, "Nexalyt-Hardware-" + Guid.NewGuid().ToString("N"));
        if (Directory.Exists(folder) || File.Exists(folder)) { throw new IOException("OwnedStorageRootExists"); }
        using var user = WindowsIdentity.GetCurrent(); var acl = new DirectorySecurity(); acl.SetAccessRuleProtection(true, false); acl.SetOwner(user.User!);
        foreach (var sid in new[] { user.User!, new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null) })
        { acl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow)); }
        new DirectoryInfo(folder).Create(acl);
        nint allocation = 0;
        try
        {
            if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) { throw new IOException("OwnedStorageRedirected"); }
            using var handle = CreateFileW(Path.Combine(folder, "owned-benchmark.bin"), 0xC0000000, 0, 0, 1, 0xA4000000, 0); // new, no share, WRITE_THROUGH|NO_BUFFERING|DELETE_ON_CLOSE
            if (handle.IsInvalid) { throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()); }
            allocation = Marshal.AllocHGlobal(Block + 65535); var aligned = (nint)((allocation.ToInt64() + 65535) & ~65535L);
            var bytes = new byte[Block]; long written = 0, read = 0; double writeSeconds = 0, readSeconds = 0;
            for (long offset = 0; offset < total; offset += Block)
            {
                Check(); Fill(bytes, offset); Marshal.Copy(bytes, 0, aligned, Block); var at = Stopwatch.GetTimestamp();
                if (!WriteFile(handle, aligned, Block, out var count, 0) || count != Block) { throw new IOException("StorageDirectWriteFailed"); }
                writeSeconds += Stopwatch.GetElapsedTime(at).TotalSeconds; written += count;
            }
            var flush = Stopwatch.GetTimestamp(); if (!FlushFileBuffers(handle)) { throw new IOException("StorageFlushFailed"); } writeSeconds += Stopwatch.GetElapsedTime(flush).TotalSeconds;
            for (long offset = 0; offset < total; offset += Block)
            {
                Check(); Seek(handle, offset); var at = Stopwatch.GetTimestamp();
                if (!ReadFile(handle, aligned, Block, out var count, 0) || count != Block) { throw new IOException("StorageDirectReadFailed"); }
                readSeconds += Stopwatch.GetElapsedTime(at).TotalSeconds; Marshal.Copy(aligned, bytes, 0, Block);
                var errors = Verify(bytes, offset); progress(Block, errors); if (errors != 0) { throw new IOException("StorageDataMismatch"); } read += count;
            }
            var latencies = new List<double>(1024); uint random = 0x13579BDF;
            for (var i = 0; i < 1024; i++)
            {
                Check(); random = unchecked(random * 1664525u + 1013904223u); var offset = (random % (total / 4096)) * 4096;
                var at = Stopwatch.GetTimestamp(); Seek(handle, offset);
                if (!ReadFile(handle, aligned, 4096, out var count, 0) || count != 4096) { throw new IOException("StorageDirect4KiBUnsupportedOrFailed"); }
                latencies.Add(Stopwatch.GetElapsedTime(at).TotalMilliseconds); Marshal.Copy(aligned, bytes, 0, 4096);
                var errors = Verify(bytes.AsSpan(0, 4096), offset); progress(4096, errors); if (errors != 0) { throw new IOException("StorageRandomDataMismatch"); }
            }
            Thermal(HardwareStorageHealth.Read(plan.Volume, plan.StorageDisk, token), true);
            return new(written, writeSeconds, read, readSeconds, latencies.Count, latencies.Sum() / 1000, Percentile95(latencies)) { StartC = before.Celsius, PeakC = peakC, EndC = endC };
        }
        finally
        {
            if (allocation != 0) { Marshal.FreeHGlobal(allocation); }
            if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) == 0 && !Directory.EnumerateFileSystemEntries(folder).Any()) { Directory.Delete(folder, false); }
        }
    }
    internal static void Fill(Span<byte> bytes, long offset)
    { for (var i = 0; i < bytes.Length; i += 4) { BinaryPrimitives.WriteUInt32LittleEndian(bytes[i..], Word(offset + i)); } }
    internal static long Verify(ReadOnlySpan<byte> bytes, long offset)
    { long errors = 0; for (var i = 0; i < bytes.Length; i += 4) { if (BinaryPrimitives.ReadUInt32LittleEndian(bytes[i..]) != Word(offset + i)) { errors++; } } return errors; }
    private static void Seek(SafeFileHandle handle, long offset)
    { if (!SetFilePointerEx(handle, offset, out _, 0)) { throw new IOException("StorageSeekFailed"); } }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, nint security, uint disposition, uint flags, nint template);
    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ReadFile(SafeFileHandle file, nint buffer, uint size, out uint read, nint overlapped);
    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool WriteFile(SafeFileHandle file, nint buffer, uint size, out uint written, nint overlapped);
    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetFilePointerEx(SafeFileHandle file, long offset, out long position, uint method);
    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool FlushFileBuffers(SafeFileHandle file);
}
