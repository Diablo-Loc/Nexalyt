using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace Nexalyt.Desktop;

internal sealed record StartupProbe(string Category, RegistryHive Hive, RegistryView View, string Path, string[] Names, bool Children = false);
internal enum StartupCategory { Unknown, Logon, RunOnce, Explorer, Winlogon, AppInit, ImageHijack, ActiveSetup, BootExecute, AppCertDlls, Lsa, PrintMonitor, Driver }
internal enum StartupGroup { Logon, Once, System, Unclassified }
internal sealed record StartupPresentation(StartupCategory Category, StartupGroup Group, string Trigger);

// Fixed, local read-only catalog. No shell/COM activation, code loading, driver access,
// signature/health inference or writes. These registrations do not prove execution.
internal static class StartupCatalog
{
    internal static string AccessLabel(StartupItem row)
    {
        if (row.CanToggle) { return "Có thể bật/tắt"; }
        if (Describe(row).Group == StartupGroup.System) { return "Thành phần hệ thống"; }
        if (Describe(row).Group == StartupGroup.Once || row.Source is "Startup" or "CommonStartup") { return "Chưa hỗ trợ bật/tắt"; }
        if (row.Approval is null || row.Publisher is "" or "Chưa xác định") { return "Chưa xác minh"; }
        return StartupManager.Protected(row.Name, row.Command, row.Publisher) ? "Được bảo vệ" : "Chưa hỗ trợ bật/tắt";
    }
    internal static string AccessReason(StartupItem row) => row.CanToggle ?
        (StartupManager.MachineSource(row.Source) ? "Bật/tắt qua bộ quản trị; giữ nguyên lệnh, có khôi phục." : "Áp dụng lần đăng nhập sau; không đóng ứng dụng đang chạy.") :
        Describe(row).Group == StartupGroup.System ? "Nguồn hệ thống chỉ xem; không thay đổi tại đây." :
        Describe(row).Group == StartupGroup.Once ? "Windows xử lý mục chạy một lần; chỉ xem." :
        row.Source is "Startup" or "CommonStartup" ? "Mục từ thư mục Startup; chưa có bộ bật/tắt và khôi phục an toàn cho nguồn này." :
        row.Approval is null ? "Chưa nhận diện trạng thái StartupApproved của Windows; không đoán bật/tắt hoặc tự tạo giá trị." :
        row.Publisher is "" or "Chưa xác định" ? "Chưa xác minh được nhà phát hành từ tệp; giữ nguyên mục này." :
        StartupManager.Protected(row.Name, row.Command, row.Publisher) ? "Thành phần Windows hoặc bảo mật được bảo vệ; không cho phép tắt tại đây." :
        "Nguồn này chưa có bộ thay đổi an toàn trong Nexalyt.";
    // Compatibility adapter for the existing readonly source records. UI never
    // infers a source from arbitrary substrings or treats unknown sources as Logon.
    internal static StartupPresentation Describe(StartupItem row)
    {
        var parts = row.Source.Split(" · ", StringSplitOptions.None);
        var category = row.Source is "Startup" or "CommonStartup" ? StartupCategory.Logon : StartupCategory.Unknown;
        if (parts.Length >= 2 && parts[0] is "CurrentUser" or "LocalMachine")
        {
            category = parts[1] switch { "Run" => StartupCategory.Logon, "RunOnce" => StartupCategory.RunOnce, _ => StartupCategory.Unknown };
        }
        else if (parts.Length >= 2)
        {
            category = parts[0] switch
            {
                "Explorer" => StartupCategory.Explorer, "Winlogon" => StartupCategory.Winlogon,
                "AppInit" => StartupCategory.AppInit, "IFEO" => StartupCategory.ImageHijack,
                "Active Setup" => StartupCategory.ActiveSetup, "BootExecute" => StartupCategory.BootExecute,
                "AppCertDlls" => StartupCategory.AppCertDlls, "LSA" => StartupCategory.Lsa,
                "Print Monitors" => StartupCategory.PrintMonitor, "Drivers" => StartupCategory.Driver,
                _ => StartupCategory.Unknown
            };
        }
        return category switch
        {
            StartupCategory.Logon => new(category, StartupGroup.Logon, "Khi đăng nhập"),
            StartupCategory.RunOnce => new(category, StartupGroup.Once, "Một lần khi đăng nhập"),
            StartupCategory.Unknown => new(category, StartupGroup.Unclassified, "Chưa xác định"),
            StartupCategory.ImageHijack => new(category, StartupGroup.System, "Khi mở chương trình tương ứng"),
            StartupCategory.BootExecute => new(category, StartupGroup.System, "Khi khởi động Windows"),
            _ => new(category, StartupGroup.System, "Theo cơ chế của Windows")
        };
    }
    internal const int MaximumRows = 2048, MaximumNames = 128;
    internal static IReadOnlyList<StartupProbe> Probes { get; } = CreateProbes();
    private static StartupProbe[] CreateProbes()
    {
        var probes = new List<StartupProbe>();
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            probes.Add(new("Winlogon", RegistryHive.LocalMachine, view, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon", ["Shell", "Userinit", "Taskman"]));
            probes.Add(new("AppInit", RegistryHive.LocalMachine, view, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Windows", ["AppInit_DLLs"]));
            probes.Add(new("IFEO", RegistryHive.LocalMachine, view, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options", ["Debugger"], true));
            probes.Add(new("Active Setup", RegistryHive.LocalMachine, view, @"SOFTWARE\Microsoft\Active Setup\Installed Components", ["StubPath"], true));
            foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            {
                probes.Add(new("Explorer · Policies Run", hive, view, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer\Run", []));
                probes.Add(new("Explorer · Shell Folders", hive, view, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders", ["Startup", "Common Startup"]));
            }
        }
        probes.Add(new("BootExecute", RegistryHive.LocalMachine, RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Control\Session Manager", ["BootExecute", "Execute"]));
        probes.Add(new("AppCertDlls", RegistryHive.LocalMachine, RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Control\Session Manager\AppCertDlls", []));
        probes.Add(new("LSA", RegistryHive.LocalMachine, RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Control\Lsa", ["Authentication Packages", "Notification Packages", "Security Packages"]));
        probes.Add(new("Print Monitors", RegistryHive.LocalMachine, RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Control\Print\Monitors", ["Driver"], true));
        probes.Add(new("Drivers", RegistryHive.LocalMachine, RegistryView.Registry64, @"SYSTEM\CurrentControlSet\Services", ["ImagePath"], true));
        return probes.ToArray();
    }
    internal static IReadOnlyList<StartupItem> Read(CancellationToken token) => Collect(
        AdvancedAutoruns.Read(token).Select(ToStartup), Query, token);
    internal static StartupItem ToStartup(AutorunItem row) => row.Supported ?? new(row.Name, row.Source, row.Command, row.Publisher, row.State, null, false);
    internal static IReadOnlyList<StartupItem> Collect(IEnumerable<StartupItem> initial,
        Func<StartupProbe, CancellationToken, IReadOnlyList<StartupItem>> query, CancellationToken token)
    {
        var watch = Stopwatch.StartNew(); var rows = new List<StartupItem>();
        foreach (var row in initial)
        {
            token.ThrowIfCancellationRequested();
            if (rows.Count >= MaximumRows) { rows.Add(Gap("Tổng", "Đạt giới hạn mục; chưa đọc hết.")); return rows; }
            rows.Add(row);
        }
        foreach (var probe in Probes)
        {
            token.ThrowIfCancellationRequested();
            if (watch.Elapsed > TimeSpan.FromSeconds(8) || rows.Count >= MaximumRows)
            { rows.Add(Gap(probe.Category, "Đạt giới hạn thời gian/mục; chưa đọc hết.")); break; }
            try
            {
                foreach (var item in query(probe, token))
                {
                    token.ThrowIfCancellationRequested();
                    if (rows.Count >= MaximumRows) { rows.Add(Gap(probe.Category, "Đạt giới hạn mục; chưa đọc hết.")); return rows; }
                    // Deep registrations are strictly observational, including supplied readers.
                    rows.Add(item with { Approval = null, CanToggle = false });
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
            { rows.Add(Gap(probe.Category, "Thiếu quyền / nguồn chưa đọc được.")); }
        }
        return rows.OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
    private static IReadOnlyList<StartupItem> Query(StartupProbe probe, CancellationToken token)
    {
        using var root = RegistryKey.OpenBaseKey(probe.Hive, probe.View);
        using var key = root.OpenSubKey(probe.Path, false);
        if (key is null) { return []; }
        var rows = new List<StartupItem>();
        if (!probe.Children) { ReadValues(key, probe.Path); }
        else
        {
            var children = key.GetSubKeyNames();
            if (children.Length > MaximumNames) { rows.Add(Gap(probe.Category, "Nguồn vượt giới hạn nhánh; chỉ đọc một phần.")); }
            foreach (var child in children.Take(MaximumNames))
            {
                token.ThrowIfCancellationRequested();
                using var entry = key.OpenSubKey(child, false);
                if (entry is not null) { ReadValues(entry, probe.Path + "\\" + child); }
            }
        }
        return rows;
        void ReadValues(RegistryKey entry, string path)
        {
            token.ThrowIfCancellationRequested();
            if (probe.Category == "Drivers" && (entry.GetValue("Type") is not int type || (type & 3) == 0)) { return; }
            var names = probe.Names.Length > 0 ? probe.Names : entry.GetValueNames();
            if (names.Length > MaximumNames) { rows.Add(Gap(probe.Category, "Nguồn vượt giới hạn giá trị; chỉ đọc một phần.")); }
            foreach (var name in names.Take(MaximumNames))
            {
                token.ThrowIfCancellationRequested();
                if (name.Length > 512) { rows.Add(Gap(probe.Category, "Tên quá dài; bỏ qua.")); continue; }
                var raw = entry.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                var texts = raw is string text ? new[] { text } : raw is string[] multiple ? multiple : [];
                if (texts.Length > 32) { rows.Add(Gap(probe.Category, "Giá trị nhiều dòng vượt giới hạn; chỉ đọc một phần.")); }
                foreach (var value in texts.Take(32).Where(value => !string.IsNullOrWhiteSpace(value)))
                {
                    if (value.Length > 4096 || rows.Count >= MaximumRows) { rows.Add(Gap(probe.Category, "Giá trị quá dài / quá nhiều; bỏ qua.")); return; }
                    var label = name.Length > 0 ? name : "(Default)";
                    if (probe.Children) { label = path[(path.LastIndexOf('\\') + 1)..] + " · " + label; }
                    rows.Add(new(label, probe.Category + " · " + probe.Hive + " · " + probe.View + "\\" + path,
                        value, "Chưa xác định", "Cấu hình · chỉ xem", null, false));
                }
            }
        }
    }
    private static StartupItem Gap(string source, string note) => new("Nguồn chưa đọc đủ", source, "", "—", note, null, false);
}
