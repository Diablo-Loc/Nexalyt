using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Nexalyt.Desktop;

internal sealed record ServiceItem(string Name, string Display, string Binary, string Account, uint Type, uint Start, uint Error, string Group, string Dependencies, string Dependents, uint State, bool Delayed, uint Triggers, uint Protection, string Publisher, string Limit = "")
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string Mode => ServiceCatalog.Mode(Start) + (Delayed ? " · trễ" : Triggers > 0 ? " · theo trigger" : "");
    [System.Text.Json.Serialization.JsonIgnore]
    public string Status => State switch { 1 => "Đã dừng", 4 => "Đang chạy", 7 => "Tạm dừng", _ => "Đang chuyển trạng thái / chưa đọc" };
    [System.Text.Json.Serialization.JsonIgnore]
    public string Policy => ServiceCatalog.Block(this);
    [System.Text.Json.Serialization.JsonIgnore]
    public bool CanChange => Policy.Length == 0;
    [System.Text.Json.Serialization.JsonIgnore]
    public string Fingerprint => StartupManager.Hash(JsonSerializer.Serialize(this with { Start = 0, State = 0 }));
}
internal sealed record ServiceReceipt(int Version, ServiceItem Before, uint After, DateTimeOffset At)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string Label => $"{Before.Display} · {ServiceCatalog.Mode(Before.Start)} → {ServiceCatalog.Mode(After)} · {At.ToLocalTime():dd/MM HH:mm:ss}";
}
// Local SCM only. ChangeServiceConfig changes start type alone; no stop/start/delete/driver/security operation.
internal static class ServiceCatalog
{
    internal const string Marker = "NXSERVICE1:";
    internal const string ApplyAction = "Services · kiểu khởi động";
    internal const string RestoreAction = "Services · khôi phục";
    internal static string Mode(uint start) => start switch { 0 => "Boot", 1 => "System", 2 => "Tự động", 3 => "Thủ công", 4 => "Vô hiệu hóa", _ => "Chưa xác định" };
    internal static string Block(ServiceItem item)
    {
        if (item.Limit.Length > 0) { return item.Limit; }
        if (item.Type != 0x10 || item.Start is < 2 or > 4 || item.Error > 1 || item.State != 1) { return "Chỉ xem: loại hệ thống/dùng chung hoặc dịch vụ chưa dừng. Không tự dừng tiến trình."; }
        if (item.Protection != 0 || item.Delayed || item.Triggers != 0 || item.Group.Length > 0 || item.Dependencies.Length > 0 || item.Dependents.Length > 0) { return "Chỉ xem: có phụ thuộc, trigger, nhóm, bảo vệ hoặc khởi động trễ; chưa có kế hoạch khôi phục đầy đủ."; }
        if (StartupManager.Protected(item.Name, item.Binary, item.Publisher)) { return "Chỉ xem: Windows/bảo mật hoặc chưa xác minh nhà phát hành và đường dẫn."; }
        return "";
    }
    internal static bool ValidName(string name) => name.Length is > 0 and <= 256 && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.');
    internal static void Validate(ServiceReceipt receipt)
    {
        if (receipt.Version != 1 || !ValidName(receipt.Before.Name) || !receipt.Before.CanChange || receipt.After is < 2 or > 4 || receipt.After == receipt.Before.Start || receipt.At > DateTimeOffset.UtcNow.AddSeconds(10) || (Marker + JsonSerializer.Serialize(receipt)).Length > 2800) { throw new IOException("ServiceReceiptRejected"); }
    }
    internal static void Match(ServiceItem current, ServiceReceipt receipt, bool restore)
    {
        Validate(receipt);
        if (current.Name != receipt.Before.Name || current.Fingerprint != receipt.Before.Fingerprint || current.Start != (restore ? receipt.After : receipt.Before.Start) || !current.CanChange) { throw new IOException("ServiceStateChanged"); }
        if (!restore && DateTimeOffset.UtcNow - receipt.At > TimeSpan.FromMinutes(5)) { throw new IOException("ServicePreviewExpired"); }
    }
    internal static IReadOnlyList<ServiceReceipt> Pending(IReadOnlyList<MaintenanceHistoryEntry> history)
    {
        var done = history.Where(h => h.Action == RestoreAction && h.State == "Completed").Select(h => h.Evidence).ToHashSet(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal); var result = new List<ServiceReceipt>();
        foreach (var h in history.OrderByDescending(h => h.At))
        {
            if (h.Action != ApplyAction || h.State is not ("Started" or "Completed" or "RecoveryRequired") || !h.Evidence.StartsWith(Marker, StringComparison.Ordinal) || done.Contains(h.Evidence) || !seen.Add(h.Evidence)) { continue; }
            try { var r = JsonSerializer.Deserialize<ServiceReceipt>(h.Evidence[Marker.Length..]); if (r is not null) { Validate(r); result.Add(r); } }
            catch (Exception e) when (e is IOException or JsonException or ArgumentException) { }
        }
        return result;
    }
    internal static IReadOnlyList<ServiceItem> Read(CancellationToken token)
    {
        var rows = new List<ServiceItem>(); var clock = Stopwatch.StartNew();
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var keys = machine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services") ?? throw new IOException("ServiceInventoryUnavailable");
        using var scm = OpenManager();
        foreach (var name in keys.GetSubKeyNames().Order(StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            if (rows.Count >= 1500 || clock.Elapsed > TimeSpan.FromSeconds(8)) { rows.Add(Unread("Phạm vi chưa đọc", "Đã đạt giới hạn 1.500 dịch vụ/8 giây; không phải danh sách đầy đủ.")); break; }
            if (!ValidName(name)) { continue; }
            try
            {
                using var metadata = keys.OpenSubKey(name); if (metadata?.GetValue("Type") is not int type || (type & 0x30) == 0) { continue; } // Drivers never enter the executor.
                using var handle = Open(scm, name, false); rows.Add(Query(handle, name));
            }
            catch (Exception e) when (e is IOException or Win32Exception or UnauthorizedAccessException or System.Security.SecurityException) { rows.Add(Unread(name, "Thiếu quyền/không đọc đủ cấu hình; giữ nguyên.")); }
        }
        return rows;
    }
    private static ServiceItem Unread(string name, string reason) => new(name, name, "", "", 0, 9, 0, "", "", "", 0, false, 0, 0, "Chưa xác định", reason);
    internal sealed class ScHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public ScHandle() : base(true) { }
        protected override bool ReleaseHandle() => CloseServiceHandle(handle);
    }
    internal static ScHandle OpenManager()
    {
        var handle = OpenSCManagerW(null, null, 1); if (handle.IsInvalid) { var code = Marshal.GetLastPInvokeError(); handle.Dispose(); throw new Win32Exception(code); }
        return handle;
    }
    internal static ScHandle Open(ScHandle scm, string name, bool write)
    {
        if (!ValidName(name)) { throw new IOException("ServiceNameRejected"); }
        var handle = OpenServiceW(scm, name, 1u | 4u | 8u | (write ? 2u : 0u));
        if (handle.IsInvalid) { var code = Marshal.GetLastPInvokeError(); handle.Dispose(); throw new Win32Exception(code); }
        return handle;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Config { public uint Type, Start, Error; public nint Binary, Group; public uint Tag; public nint Dependencies, Account, Display; }
    internal static string Text(nint buffer, int bytes, nint pointer, bool multi = false)
    {
        if (pointer == 0) { return ""; }
        var delta = (long)pointer - (long)buffer;
        if (delta < 0 || delta >= bytes || delta % 2 != 0) { throw new IOException("ServicePointerRejected"); }
        var words = (bytes - (int)delta) / 2; var parts = new List<string>(); var start = 0;
        for (var i = 0; i < words; i++)
        {
            if (Marshal.ReadInt16(pointer, i * 2) != 0) { continue; }
            if (i == start) { return string.Join("; ", parts); }
            parts.Add(Marshal.PtrToStringUni(pointer + start * 2, i - start)!);
            if (!multi) { return parts[0]; }
            start = i + 1;
        }
        throw new IOException("ServiceStringNotTerminated");
    }
    private static byte[] Option(ScHandle service, uint level)
    {
        var data = new byte[8192]; if (!QueryServiceConfig2W(service, level, data, data.Length, out var needed) || needed > data.Length) { throw new Win32Exception(Marshal.GetLastPInvokeError()); }
        return data;
    }
    internal static ServiceItem Query(ScHandle handle, string name)
    {
        var buffer = Marshal.AllocHGlobal(8192);
        try
        {
            if (!QueryServiceConfigW(handle, buffer, 8192, out var needed) || needed > 8192) { throw new Win32Exception(Marshal.GetLastPInvokeError()); }
            var c = Marshal.PtrToStructure<Config>(buffer);
            var binary = Text(buffer, 8192, c.Binary); var publisher = StartupManager.Publisher(binary);
            var status = new byte[36]; if (!QueryServiceStatusEx(handle, 0, status, status.Length, out _)) { throw new Win32Exception(Marshal.GetLastPInvokeError()); }
            var dependents = Marshal.AllocHGlobal(65536); string dependentNames;
            try
            {
                if (!EnumDependentServicesW(handle, 3, dependents, 65536, out _, out var count) || count > 256) { throw new IOException("ServiceDependentsUnavailable"); }
                var names = new List<string>(); var stride = IntPtr.Size == 8 ? 48 : 36;
                for (var i = 0; i < count; i++) { names.Add(Text(dependents, 65536, Marshal.ReadIntPtr(dependents, i * stride))); }
                dependentNames = string.Join("; ", names);
            }
            finally { Marshal.FreeHGlobal(dependents); }
            return new(name, Text(buffer, 8192, c.Display), binary, Text(buffer, 8192, c.Account), c.Type, c.Start, c.Error, Text(buffer, 8192, c.Group), Text(buffer, 8192, c.Dependencies, true), dependentNames, BitConverter.ToUInt32(status, 4), BitConverter.ToUInt32(Option(handle, 3)) != 0, BitConverter.ToUInt32(Option(handle, 8)), BitConverter.ToUInt32(Option(handle, 12)), publisher);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }
    internal static void Apply(ScHandle handle, ServiceReceipt receipt, bool restore)
    {
        Match(Query(handle, receipt.Before.Name), receipt, restore);
        var start = restore ? receipt.Before.Start : receipt.After;
        if (!ChangeServiceConfigW(handle, uint.MaxValue, start, uint.MaxValue, null, null, 0, null, null, null, null)) { throw new Win32Exception(Marshal.GetLastPInvokeError()); }
        var after = Query(handle, receipt.Before.Name);
        if (after.Fingerprint != receipt.Before.Fingerprint || after.Start != start || after.State != 1) { throw new IOException("ServiceReadbackMismatch"); }
    }
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)][DllImport("advapi32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)] private static extern ScHandle OpenSCManagerW(string? machine, string? database, uint access);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)][DllImport("advapi32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)] private static extern ScHandle OpenServiceW(ScHandle scm, string name, uint access);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)][DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseServiceHandle(nint handle);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)][DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool QueryServiceConfigW(ScHandle service, nint buffer, int bytes, out int needed);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)][DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool QueryServiceConfig2W(ScHandle service, uint level, [Out] byte[] buffer, int bytes, out int needed);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)][DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool QueryServiceStatusEx(ScHandle service, int level, [Out] byte[] buffer, int bytes, out int needed);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)][DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool EnumDependentServicesW(ScHandle service, uint state, nint buffer, int bytes, out int needed, out uint count);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)][DllImport("advapi32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool ChangeServiceConfigW(ScHandle service, uint type, uint start, uint error, string? binary, string? group, nint tag, string? dependencies, string? account, string? password, string? display);
}
