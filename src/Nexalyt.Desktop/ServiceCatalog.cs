using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Nexalyt.Desktop;

internal sealed record AdministrationPage<T>(IReadOnlyList<T> Items, string? Cursor, bool Complete);
internal sealed record AdministrationNeeds(bool AutomaticApplicationUpdates = true);
internal sealed record LocalAdministrationAdvice(string Label, string Level, string Color, string Reason, string SuggestedAction = "Giữ nguyên")
{
    internal static LocalAdministrationAdvice Unknown => new("Chưa đủ dữ liệu", "Chưa xác định", "#8EA4B8", "Chưa có bằng chứng lợi ích hoặc nhu cầu sử dụng; không tự chọn thay đổi.");
}
internal sealed record ServiceItem(string Name, string Display, string Binary, string Account, uint Type, uint Start, uint Error, string Group, string Dependencies, string Dependents, uint State, bool Delayed, uint Triggers, uint Protection, string Publisher, string Limit = "")
{
    public uint Controls { get; init; }
    public string TriggerDefinition { get; init; } = "";
    [System.Text.Json.Serialization.JsonIgnore]
    public string Mode => ServiceCatalog.Mode(Start) + (Start == 2 && Delayed ? " · trễ" : Triggers > 0 ? " · theo trigger" : "");
    [System.Text.Json.Serialization.JsonIgnore]
    public string Status => State switch { 1 => "Đã dừng", 4 => "Đang chạy", 7 => "Tạm dừng", _ => "Đang chuyển trạng thái / chưa đọc" };
    [System.Text.Json.Serialization.JsonIgnore]
    public string Policy => ServiceCatalog.Block(this);
    [System.Text.Json.Serialization.JsonIgnore]
    public bool CanChange => Policy.Length == 0;
    [System.Text.Json.Serialization.JsonIgnore]
    public bool CanConfigure => CanChange;
    [System.Text.Json.Serialization.JsonIgnore]
    public string Capability => CanConfigure ? "Cần quản trị" : CanChange ? "Start / Stop qua quản trị" : Limit.Length > 0 ? "Chưa đọc đủ" : "Giữ nguyên · xem lý do";
    [System.Text.Json.Serialization.JsonIgnore]
    public LocalAdministrationAdvice Advice => ServiceCatalog.Advice(this);
    [System.Text.Json.Serialization.JsonIgnore]
    public string PublisherVerification => Publisher + " · metadata, chưa xác minh chữ ký";
    [System.Text.Json.Serialization.JsonIgnore]
    public string Fingerprint => StartupManager.Hash(JsonSerializer.Serialize(this with { Start = 0, State = 0, Controls = 0 }));
}
internal sealed record ServiceReceipt(int Version, ServiceItem Before, uint After, DateTimeOffset At)
{
    public string Operation { get; init; } = "Configure";
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? RestartRun { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? ProfileName { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? ProfileRun { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int ProfileStep { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string Label => $"{Before.Display} · {Operation switch { "Configure" => ServiceCatalog.Mode(Before.Start) + " → " + ServiceCatalog.Mode(After), "Delay" => After == 1 ? "Bật khởi động trễ" : "Tắt khởi động trễ", "Start" => "Khởi động", "Pause" => "Tạm ngưng xử lý", "Continue" => "Tiếp tục xử lý", _ => "Dừng" }} · {At.ToLocalTime():dd/MM HH:mm:ss}";
    [System.Text.Json.Serialization.JsonIgnore]
    public string RestoreTarget => Operation == "Configure" ? Before.Mode : Operation == "Delay" ? Before.Delayed ? "bật khởi động trễ" : "tắt khởi động trễ" : Before.Status;


}
// Local SCM only: selected start type or confirmed Start/Stop. No create/delete/driver/security operation.
internal static class ServiceCatalog
{
    internal const string Marker = "NXSERVICE1:";
    internal const string ApplyAction = "Services · kiểu khởi động";
    internal const string RestoreAction = "Services · khôi phục";
    internal static string Mode(uint start) => start switch { 0 => "Boot", 1 => "System", 2 => "Tự động", 3 => "Thủ công", 4 => "Vô hiệu hóa", _ => "Chưa xác định" };
    internal static string Block(ServiceItem item)
    {
        if (item.Limit.Length > 0) { return item.Limit; }
        if (item.Type != 0x10) { return "Dịch vụ hệ thống/dùng chung tiến trình; chỉ hỗ trợ thay đổi dịch vụ ứng dụng có tiến trình riêng."; }
        if (item.Start is < 2 or > 4 || item.Error > 1) { return "Cấu hình khởi động/khôi phục lỗi thuộc phạm vi hệ thống cần giữ nguyên."; }
        if (item.State is not (1 or 4 or 7)) { return "Dịch vụ đang chuyển trạng thái chưa ổn định. Tải lại sau khi trạng thái ổn định."; }
        if (item.Protection != 0) { return "Dịch vụ có mức bảo vệ Windows; giữ nguyên."; }
        if (item.Group.Length > 0 || item.Dependencies.Split("; ", StringSplitOptions.RemoveEmptyEntries).Any(d => d.StartsWith('+'))) { return "Có nhóm tải/phụ thuộc nhóm chưa hỗ trợ khôi phục; giữ nguyên."; }
        if (item.Triggers > 0 && item.TriggerDefinition.Length != 64) { return "Chưa đọc đủ định nghĩa trigger; tải lại trước khi thay đổi."; }
        if (StartupManager.Protected(item.Name, item.Binary, item.Publisher)) { return "Chỉ xem: Windows/bảo mật hoặc chưa xác minh nhà phát hành và đường dẫn."; }
        return "";
    }
    internal static LocalAdministrationAdvice Advice(ServiceItem item)
    {
        if (item.Limit.Length > 0) { return LocalAdministrationAdvice.Unknown with { Reason = item.Limit }; }
        if (!item.CanChange) { return new("Giữ nguyên", "Được bảo vệ / ngoài phạm vi", "#91B5E8", item.Policy); }
        if (item.Dependents.Length > 0) { return new("Giữ nguyên", "Có phụ thuộc", "#91B5E8", "Có dịch vụ khác cần mục này: " + item.Dependents + ". Xem chuỗi phụ thuộc trước khi dừng."); }
        if (item.Start == 4) { return new("Đang tắt", "Cần xem nhu cầu", "#8EA4B8", "Đang vô hiệu hóa; chưa có bằng chứng cần bật lại. Không coi đây là lỗi."); }
        if (item.Triggers > 0) { return new("Giữ nguyên", "Chạy theo nhu cầu", "#91B5E8", "Windows có trigger khởi chạy; không suy ra cần vô hiệu hóa chỉ vì đang chạy."); }
        return LocalAdministrationAdvice.Unknown with { Reason = "Dịch vụ ứng dụng " + item.Publisher + ". Có thể quản trị sau xem trước; chưa đủ dữ liệu để khuyên tắt hoặc hứa giảm CPU/RAM." };
    }
    internal static LocalAdministrationAdvice Recommend(ServiceItem item, AdministrationNeeds needs)
    {
        var basic = Advice(item);
        if (!item.CanConfigure || item.Dependents.Length > 0 || item.Triggers > 0 || item.Start != 2 || needs.AutomaticApplicationUpdates) { return basic; }
        var updater = item.Name.StartsWith("GoogleUpdater", StringComparison.OrdinalIgnoreCase) && item.Publisher.Equals("Google LLC", StringComparison.OrdinalIgnoreCase) ||
            item.Name.Equals("MozillaMaintenance", StringComparison.OrdinalIgnoreCase) && item.Publisher.Equals("Mozilla Corporation", StringComparison.OrdinalIgnoreCase);
        return updater ? new("Cân nhắc thủ công", "Ảnh hưởng cập nhật ứng dụng", "#E6B45F", "Bạn chọn tự cập nhật ứng dụng. Đây là bộ cập nhật ứng dụng đã nhận diện theo tên/metadata, chưa phải chữ ký xác minh. Chuyển thủ công có thể làm mất cập nhật nền/bản vá; kiểm tra bằng chứng và xác nhận riêng. Không có số đo lợi ích hiệu năng.", "Thủ công") : basic;
    }
    internal static bool ValidName(string name) => name.Length is > 0 and <= 256 && name is not ("." or "..") && !name.Any(c => char.IsControl(c) || c is '/' or '\\');
    internal static void Validate(ServiceReceipt receipt)
    {
        if (receipt.Before is not { } before || new[] { before.Name, before.Display, before.Binary, before.Account, before.Group, before.Dependencies, before.Dependents, before.Publisher, before.Limit, before.TriggerDefinition }.Any(value => value is null))
        { throw new IOException("ServiceReceiptRejected"); }
        if ((receipt.ProfileName is not null || receipt.ProfileRun is not null) &&
            (!ServiceProfilePlans.Known(receipt.ProfileName ?? "") || !Guid.TryParseExact(receipt.ProfileRun, "N", out var run) || run == Guid.Empty || receipt.ProfileStep is < 0 or > 11)) { throw new IOException("ServiceProfileReceiptRejected"); }
        if (receipt.ProfileRun is null && receipt.ProfileStep != 0) { throw new IOException("ServiceProfileReceiptRejected"); }
        if (receipt.RestartRun is not null && (!Guid.TryParseExact(receipt.RestartRun, "N", out var restart) || restart == Guid.Empty || receipt.Operation is not ("Start" or "Stop") || receipt.ProfileRun is not null)) { throw new IOException("ServiceRestartReceiptRejected"); }
        if (receipt.Version != 1 || !ValidName(receipt.Before.Name) || !receipt.Before.CanChange || receipt.Operation is not ("Configure" or "Delay" or "Start" or "Stop" or "Pause" or "Continue") || receipt.At > DateTimeOffset.UtcNow.AddSeconds(10) || (Marker + JsonSerializer.Serialize(receipt)).Length > 2800 ||
            (receipt.Operation == "Configure" && (!receipt.Before.CanConfigure || receipt.After is < 2 or > 4 || receipt.After == receipt.Before.Start)) ||
            (receipt.Operation == "Delay" && (receipt.Before.Start != 2 || receipt.After > 1 || (receipt.After == 1) == receipt.Before.Delayed)) ||
            (receipt.Operation == "Pause" && (receipt.Before.State != 4 || (receipt.Before.Controls & 2) == 0 || receipt.After != 7)) ||
            (receipt.Operation == "Continue" && (receipt.Before.State != 7 || (receipt.Before.Controls & 2) == 0 || receipt.After != 4)) ||
            (receipt.Operation == "Start" && (receipt.Before.State != 1 || receipt.Before.Start == 4 || receipt.After != 4)) ||
            (receipt.Operation == "Stop" && (receipt.Before.State != 4 || (receipt.Before.Controls & 1) == 0 || receipt.After != 1))) { throw new IOException("ServiceReceiptRejected"); }
    }
    internal static void Match(ServiceItem current, ServiceReceipt receipt, bool restore)
    {
        Validate(receipt);
        var expected = receipt.Operation == "Configure" ? (restore ? receipt.After : receipt.Before.Start) : receipt.Before.Start;
        var state = receipt.Operation is "Configure" or "Delay" ? receipt.Before.State : restore ? receipt.After : receipt.Before.State;
        if (current.Name != receipt.Before.Name || FingerprintMatches(current, receipt, restore, false) == false || current.Start != expected || receipt.Operation is not ("Configure" or "Delay") && current.State != state || !current.CanChange) { throw new IOException("ServiceStateChanged"); }
        if (!restore && DateTimeOffset.UtcNow - receipt.At > TimeSpan.FromMinutes(5)) { throw new IOException("ServicePreviewExpired"); }
    }
    internal static string ReceiptKey(string evidence)
    {
        if (!evidence.StartsWith(Marker, StringComparison.Ordinal)) { return ""; }
        try { var r = JsonSerializer.Deserialize<ServiceReceipt>(evidence[Marker.Length..]); if (r is null) { return ""; } Validate(r); return StartupManager.Hash(JsonSerializer.Serialize(r)); }
        catch (Exception e) when (e is IOException or JsonException or ArgumentException) { return ""; }
    }
    internal static IReadOnlyList<ServiceReceipt> Pending(IReadOnlyList<MaintenanceHistoryEntry> history)
    {
        var restarted = history.Where(h => h.Action == ApplyAction && h.State == "Completed" && h.Evidence.StartsWith(Marker, StringComparison.Ordinal)).Select(h => { try { var r = JsonSerializer.Deserialize<ServiceReceipt>(h.Evidence[Marker.Length..]); if (r is not null) { Validate(r); } return r; } catch (Exception e) when (e is IOException or JsonException or ArgumentException) { return null; } }).Where(r => r?.RestartRun is not null).GroupBy(r => r!.RestartRun!).Where(g => g.Any(a => a!.Operation == "Start" && g.Any(b => b!.Operation == "Stop" && b.Before.Name == a.Before.Name && b.Before.Fingerprint == a.Before.Fingerprint && b.Before.Start == a.Before.Start))).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        var done = history.Where(h => h.Action == RestoreAction && h.State == "Completed").Select(h => ReceiptKey(h.Evidence)).ToHashSet(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal); var result = new List<ServiceReceipt>();
        foreach (var h in history.OrderByDescending(h => h.At))
        {
            if (h.Action != ApplyAction || h.State is not ("Started" or "Completed" or "RecoveryRequired") || !h.Evidence.StartsWith(Marker, StringComparison.Ordinal) || done.Contains(ReceiptKey(h.Evidence)) || !seen.Add(h.Evidence)) { continue; }
            try { var r = JsonSerializer.Deserialize<ServiceReceipt>(h.Evidence[Marker.Length..]); if (r is not null) { Validate(r); if (r.RestartRun is null || !restarted.Contains(r.RestartRun)) { result.Add(r); } } }
            catch (Exception e) when (e is IOException or JsonException or ArgumentException) { }
        }
        return result;
    }
    internal static IReadOnlyList<ServiceItem> Read(CancellationToken token)
    {
        var page = ReadPage(token);
        return page.Complete ? page.Items : [.. page.Items, Unread("Phạm vi chưa đọc", "Kết quả một phần; dùng quét tiếp để đọc nguồn còn lại.")];
    }
    internal static AdministrationPage<ServiceItem> ReadPage(CancellationToken token, string? after = null)
    {
        var rows = new List<ServiceItem>(); var clock = Stopwatch.StartNew(); string? cursor = after;
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var keys = machine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services") ?? throw new IOException("ServiceInventoryUnavailable");
        using var scm = OpenManager();
        foreach (var name in keys.GetSubKeyNames().Order(StringComparer.OrdinalIgnoreCase))
        {
            if (after is not null && StringComparer.OrdinalIgnoreCase.Compare(name, after) <= 0) { continue; }
            token.ThrowIfCancellationRequested();
            if (rows.Count >= 1500 || clock.Elapsed > TimeSpan.FromSeconds(8)) { return new(rows, cursor, false); }
            cursor = name;
            if (!ValidName(name)) { continue; }
            try
            {
                using var metadata = keys.OpenSubKey(name); if (metadata?.GetValue("Type") is not int type || (type & 0x30) == 0) { continue; } // Drivers never enter the executor.
                using var handle = Open(scm, name, false); rows.Add(Query(handle, name));
            }
            catch (Exception e) when (e is IOException or Win32Exception or UnauthorizedAccessException or System.Security.SecurityException) { rows.Add(Unread(name, "Thiếu quyền/không đọc đủ cấu hình; giữ nguyên.")); }
        }
        return new(rows, null, true);
    }
    internal static IReadOnlyList<ServiceItem> ReadForProfile(ServiceProfileSettings profile, CancellationToken token)
    {
        ServiceProfilePlans.Validate(profile); using var scm = OpenManager(); var result = new Dictionary<string, ServiceItem>(StringComparer.OrdinalIgnoreCase);
        void ReadOne(string name)
        {
            token.ThrowIfCancellationRequested(); if (result.ContainsKey(name)) { return; }
            try { using var service = Open(scm, name, false); result.Add(name, Query(service, name)); }
            catch (Exception e) when (e is IOException or Win32Exception or UnauthorizedAccessException or System.Security.SecurityException) { result.Add(name, Unread(name, "Chưa đọc được dịch vụ thuộc hồ sơ/phụ thuộc; không áp dụng.")); }
        }
        foreach (var entry in profile.Entries) { ReadOne(entry.Name); }
        foreach (var name in result.Values.Where(s => profile.Entries.Any(e => e.Name == s.Name && e.Operation == "Stop")).SelectMany(s => s.Dependents.Split("; ", StringSplitOptions.RemoveEmptyEntries)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray())
        { if (result.Count >= 800) { throw new IOException("ServiceProfileDependencyLimit"); } ReadOne(name); }
        return result.Values.ToArray();
    }
    private static ServiceItem Unread(string name, string reason) => new(name, name, "", "", 0, 9, 0, "", "", "", 0, false, 0, 0, "Chưa xác định", reason);
    internal static ServiceItem ReadExact(string name)
    {
        using var scm = OpenManager(); using var service = Open(scm, name, false);
        return Query(service, name);
    }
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
    internal static ScHandle Open(ScHandle scm, string name, bool write, string operation = "Configure")
    {
        if (!ValidName(name)) { throw new IOException("ServiceNameRejected"); }
        var handle = OpenServiceW(scm, name, 1u | 4u | 8u | (write ? operation is "Configure" or "Delay" ? 2u : operation == "Start" ? 16u : operation == "Stop" ? 32u : operation is "Pause" or "Continue" ? 64u : throw new IOException("ServiceOperationRejected") : 0u));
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
    private static uint Option(ScHandle service, uint level)
    {
        var buffer = Marshal.AllocHGlobal(8192);
        try { if (!QueryServiceConfig2W(service, level, buffer, 8192, out var needed) || needed > 8192) { throw new Win32Exception(Marshal.GetLastPInvokeError()); } return unchecked((uint)Marshal.ReadInt32(buffer)); }
        finally { Marshal.FreeHGlobal(buffer); }
    }
    internal static void Range(nint buffer, int bytes, nint pointer, long length)
    {
        var offset = (long)pointer - (long)buffer;
        if (length < 0 || offset < 0 || offset > bytes || length > bytes - offset) { throw new IOException("ServiceTriggerPointerRejected"); }
    }
    internal static string TriggerHash(nint buffer, int bytes, uint count)
    {
        if (count == 0) { return ""; }
        if (count > 32) { throw new IOException("ServiceTriggerLimit"); }
        Range(buffer, bytes, buffer, IntPtr.Size * 3);
        var pointer = Marshal.ReadIntPtr(buffer, IntPtr.Size == 8 ? 8 : 4); var stride = IntPtr.Size == 8 ? 32 : 20;
        Range(buffer, bytes, pointer, count * stride);
        using var data = new MemoryStream(); using var writer = new BinaryWriter(data);
        for (var i = 0; i < count; i++)
        {
            var item = pointer + i * stride; writer.Write(Marshal.ReadInt32(item)); writer.Write(Marshal.ReadInt32(item, 4));
            var subtype = Marshal.ReadIntPtr(item, 8); Range(buffer, bytes, subtype, 16); var guid = new byte[16]; Marshal.Copy(subtype, guid, 0, 16); writer.Write(guid);
            var items = Marshal.ReadInt32(item, IntPtr.Size == 8 ? 16 : 12); if (items is < 0 or > 32) { throw new IOException("ServiceTriggerDataLimit"); }
            writer.Write(items); var values = Marshal.ReadIntPtr(item, IntPtr.Size == 8 ? 24 : 16); var valueStride = IntPtr.Size == 8 ? 16 : 12;
            if (items > 0) { Range(buffer, bytes, values, items * valueStride); }
            for (var j = 0; j < items; j++)
            {
                var value = values + j * valueStride; var length = Marshal.ReadInt32(value, 4); if (length is < 0 or > 4096) { throw new IOException("ServiceTriggerDataLimit"); }
                writer.Write(Marshal.ReadInt32(value)); writer.Write(length); var content = new byte[length];
                if (length > 0) { var source = Marshal.ReadIntPtr(value, 8); Range(buffer, bytes, source, length); Marshal.Copy(source, content, 0, length); }
                writer.Write(content);
            }
        }
        writer.Flush(); return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data.ToArray()));
    }
    private static string Triggers(ScHandle service, out uint count)
    {
        var buffer = Marshal.AllocHGlobal(8192);
        try { if (!QueryServiceConfig2W(service, 8, buffer, 8192, out var needed) || needed > 8192) { throw new Win32Exception(Marshal.GetLastPInvokeError()); } count = unchecked((uint)Marshal.ReadInt32(buffer)); return TriggerHash(buffer, 8192, count); }
        finally { Marshal.FreeHGlobal(buffer); }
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
            var triggerHash = Triggers(handle, out var triggerCount);
            return new(name, Text(buffer, 8192, c.Display), binary, Text(buffer, 8192, c.Account), c.Type, c.Start, c.Error, Text(buffer, 8192, c.Group), Text(buffer, 8192, c.Dependencies, true), dependentNames, BitConverter.ToUInt32(status, 4), Option(handle, 3) != 0, triggerCount, Option(handle, 12), publisher) { Controls = BitConverter.ToUInt32(status, 8), TriggerDefinition = triggerHash };
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }
    internal static void Apply(ScHandle handle, ServiceReceipt receipt, bool restore)
    {
        var target = restore ? receipt.Operation == "Configure" ? receipt.Before.Start : receipt.Operation == "Delay" ? receipt.Before.Delayed ? 1u : 0u : receipt.Before.State : receipt.After;
        ApplyCore(() => Query(handle, receipt.Before.Name),
            () => { if (receipt.Operation is not ("Configure" or "Delay")) { CheckControlPrerequisites(handle, receipt.Before.Name, target); } },
            () =>
        {
            if (receipt.Operation == "Configure")
            {
                if (!ChangeServiceConfigW(handle, uint.MaxValue, target, uint.MaxValue, null, null, 0, null, null, null, null)) { throw new Win32Exception(Marshal.GetLastPInvokeError()); }
            }
            else if (receipt.Operation == "Delay") { if (!ChangeServiceConfig2W(handle, 3, BitConverter.GetBytes(target))) { throw new Win32Exception(Marshal.GetLastPInvokeError()); } }
            else if (EffectiveOperation(receipt, restore) is "Pause" or "Continue") { if (!ControlService(handle, target == 7 ? 2u : 3u, new byte[28])) { throw new Win32Exception(Marshal.GetLastPInvokeError()); } }
            else if (target == 4) { if (!StartServiceW(handle, 0, 0)) { throw new Win32Exception(Marshal.GetLastPInvokeError()); } }
            else { if (!ControlService(handle, 1, new byte[28])) { throw new Win32Exception(Marshal.GetLastPInvokeError()); } }
        }, () =>
        {
            if (receipt.Operation is "Configure" or "Delay") { return; }
            var watch = Stopwatch.StartNew();
            while (Query(handle, receipt.Before.Name).State != target) { if (watch.Elapsed > TimeSpan.FromSeconds(20)) { throw new IOException("ServiceTransitionNotVerified"); } Thread.Sleep(100); }
        }, receipt, restore);
    }
    // The native executor and supplied fixtures share these checks. Preparation may
    // take time, so compare the exact configuration again immediately before writing.
    internal static void ApplyCore(Func<ServiceItem> read, Action prepare, Action write, Action wait, ServiceReceipt receipt, bool restore)
    {
        Match(read(), receipt, restore); prepare(); Match(read(), receipt, restore);
        write(); wait(); VerifyResult(read(), receipt, restore);
    }
    internal static bool CanRestore(ServiceItem item, ServiceReceipt receipt)
    {
        if (item.Name != receipt.Before?.Name) { return false; }
        try { Match(item, receipt, true); return true; }
        catch (IOException) { return false; }
    }
    internal static void VerifyResult(ServiceItem after, ServiceReceipt receipt, bool restore)
    {
        Validate(receipt);
        var start = receipt.Operation == "Configure" ? restore ? receipt.Before.Start : receipt.After : receipt.Before.Start;
        var state = receipt.Operation is "Configure" or "Delay" ? receipt.Before.State : restore ? receipt.Before.State : receipt.After;
        if (after.Name != receipt.Before.Name || FingerprintMatches(after, receipt, restore, true) == false || after.Start != start || receipt.Operation is not ("Configure" or "Delay") && after.State != state) { throw new IOException("ServiceReadbackMismatch"); }
    }
    private static bool FingerprintMatches(ServiceItem item, ServiceReceipt receipt, bool restore, bool after)
    {
        if (receipt.Operation != "Delay") { return item.Fingerprint == receipt.Before.Fingerprint; }
        var delayed = restore == after ? receipt.Before.Delayed : receipt.After == 1;
        return item.Delayed == delayed && (item with { Delayed = receipt.Before.Delayed }).Fingerprint == receipt.Before.Fingerprint;
    }
    internal static string EffectiveOperation(ServiceReceipt r, bool restore)
    {
        if (r.Operation is "Configure" or "Delay") { return r.Operation; }
        var target = restore ? r.Before.State : r.After;
        var from = restore ? r.After : r.Before.State;
        return target == 7 ? "Pause" : target == 1 ? "Stop" : from == 7 ? "Continue" : "Start";
    }
    internal static void CheckControlPrerequisites(ScHandle handle, string name, uint target)
    {
        var current = Query(handle, name);
        if (target == 7 || target == 4 && current.State == 7)
        { if ((current.Controls & 2) == 0) { throw new IOException("Dịch vụ không hỗ trợ tạm dừng/tiếp tục."); } return; }
        var names = (target == 4 ? current.Dependencies : current.Dependents).Split("; ", StringSplitOptions.RemoveEmptyEntries);
        if (names.Length > 64) { throw new IOException("ServiceDependencyLimit"); }
        using var scm = OpenManager();
        foreach (var dependency in names)
        {
            using var other = Open(scm, dependency, false); var state = Query(other, dependency).State;
            if (target == 4 && state != 4) { throw new IOException("Cần khởi động trước dịch vụ phụ thuộc: " + dependency + ". Không tự khởi động dây chuyền."); }
            if (target == 1 && state != 1) { throw new IOException("Cần dừng trước dịch vụ đang phụ thuộc: " + dependency + ". Không tự dừng dây chuyền."); }
        }
        if (target == 1 && (current.Controls & 1) == 0) { throw new IOException("Dịch vụ không nhận yêu cầu dừng; không cưỡng bức."); }
        if (target == 4)
        {
            var executable = StartupManager.Executable(current.Binary) ?? throw new IOException("ServiceExecutableUnresolved");
            if (executable.Contains(' ') && !current.Binary.TrimStart().StartsWith('"')) { throw new IOException("ServiceUnquotedPathRejected"); }
            for (var part = executable; part is not null; part = Path.GetDirectoryName(part)) { if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0) { throw new IOException("ServiceExecutableReparseRejected"); } if (part.Length > 3) { WindowsRepair.ProtectedPath(part, Directory.Exists(part)); } }
        }
    }
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)][DllImport("advapi32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)] private static extern ScHandle OpenSCManagerW(string? machine, string? database, uint access);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)][DllImport("advapi32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)] private static extern ScHandle OpenServiceW(ScHandle scm, string name, uint access);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)][DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseServiceHandle(nint handle);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)][DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool QueryServiceConfigW(ScHandle service, nint buffer, int bytes, out int needed);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)][DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool QueryServiceConfig2W(ScHandle service, uint level, nint buffer, int bytes, out int needed);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)][DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool QueryServiceStatusEx(ScHandle service, int level, [Out] byte[] buffer, int bytes, out int needed);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)][DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool EnumDependentServicesW(ScHandle service, uint state, nint buffer, int bytes, out int needed, out uint count);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)][DllImport("advapi32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool ChangeServiceConfigW(ScHandle service, uint type, uint start, uint error, string? binary, string? group, nint tag, string? dependencies, string? account, string? password, string? display);
    // Fixed level3, one 4-byte BOOL; never writes failure actions, security or triggers.
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)][DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool ChangeServiceConfig2W(ScHandle service, uint level, [In] byte[] value);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)][DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool StartServiceW(ScHandle service, uint count, nint args);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)][DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)][return: MarshalAs(UnmanagedType.Bool)] private static extern bool ControlService(ScHandle service, uint control, [Out] byte[] status);
}
