using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace Nexalyt.Desktop;

internal sealed record StartupItem(string Name, string Source, string Command, string Publisher, string State, string? Approval, bool CanToggle)
{
    public string Action => State == "Đang bật" ? "Tắt mục đã chọn…" : "Bật mục đã chọn…";
}
internal sealed record InstalledApplication(string Name, string Version, string Publisher, string Source)
{
    public string EntryId { get; init; } = "";
    public string InstallLocation { get; init; } = "";
    public string DisplayIcon { get; init; } = "";
    public string IconRoot { get; init; } = ""; // Presentation-only Appx asset scope; never removal authority.
    public StorePackage? Store { get; init; }
    public bool StoreInventoryGap { get; init; }
    public bool RealEntry => EntryId.Length > 0;
    public string KindLabel => Store is not null ? "Store" : StoreInventoryGap ? "Chưa đọc đủ" : "Desktop";
}
internal sealed record StartupReceipt(string Name, string CommandHash, string Before, string After)
{
    public string Scope { get; init; } = "";
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public Guid Operation { get; init; }
    // New restore entries preserve the original apply receipt. Old journals
    // stored an inverse receipt instead; this flag keeps the two unambiguous.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool OriginalReceipt { get; init; }
}
// Only existing recognized StartupApproved states. HKCU uses the normal UI; HKLM uses the dedicated consented helper. Run commands never change.
internal static class StartupManager
{
    internal const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    internal const string ApprovalKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    internal const string Approval32Key = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32";
    internal static bool MachineSource(string source) => source is "LocalMachine · Run · 64-bit" or "LocalMachine · Run · 32-bit";
    internal const string EnableAction = "Startup · Bật", DisableAction = "Startup · Tắt", RestoreAction = "Startup · Khôi phục";
    private const string Marker = "NXSTARTUP1:";
    internal static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    internal static string? Executable(string command)
    {
        var expanded = Environment.ExpandEnvironmentVariables(command).Trim(); string path;
        if (expanded.StartsWith('"')) { var end = expanded.IndexOf('"', 1); if (end < 2) { return null; } path = expanded[1..end]; }
        else { var end = expanded.IndexOf(".exe", StringComparison.OrdinalIgnoreCase); if (end < 0) { return null; } path = expanded[..(end + 4)]; }
        return Path.IsPathFullyQualified(path) && path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !path.StartsWith(@"\\", StringComparison.Ordinal) ? path : null;
    }
    internal static string Publisher(string command)
    {
        try { return Executable(command) is { } path && File.Exists(path) ? FileVersionInfo.GetVersionInfo(path).CompanyName ?? "Chưa xác định" : "Chưa xác định"; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return "Chưa xác định"; }
    }
    internal static bool Recognized(byte[]? state) => state is { Length: 12 } && state[0] is 2 or 3 && state.AsSpan(1, 3).SequenceEqual(new byte[3]);
    internal static bool Protected(string name, string command, string publisher)
    {
        var text = name + " " + command + " " + publisher;
        string[] protectedWords = ["microsoft", "windows", "defender", "security", "antivirus", "antimalware", "kaspersky", "eset", "bitdefender", "avast", "avg", "norton", "mcafee", "crowdstrike", "sentinel", "sophos", "malwarebytes", "trend micro", "fortinet"];
        return publisher is "" or "Chưa xác định" || protectedWords.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase)) ||
            Executable(command) is not { } exe || exe.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
    internal static IReadOnlyList<StartupItem> Read()
    {
        var rows = new List<StartupItem>();
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view); using var run = root.OpenSubKey(RunKey);
                using var approvalRoot = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
                using var approval = view == RegistryView.Registry64 || hive == RegistryHive.LocalMachine ? approvalRoot.OpenSubKey(view == RegistryView.Registry64 ? ApprovalKey : Approval32Key) : null;
                if (run is null) { continue; }
                foreach (var name in run.GetValueNames().Take(256))
                {
                    if (run.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not string command || command.Length > 4096) { continue; }
                    if (hive == RegistryHive.CurrentUser && rows.Any(row => row.Name == name && row.Command == command && row.Source.StartsWith(hive.ToString(), StringComparison.Ordinal))) { continue; }
                    var bytes = approval?.GetValue(name) as byte[]; var known = Recognized(bytes) && approval!.GetValueKind(name) == RegistryValueKind.Binary; var publisher = Publisher(command);
                    var source = $"{hive} · Run · {(view == RegistryView.Registry64 ? 64 : 32)}-bit";
                    var toggle = (hive == RegistryHive.LocalMachine || view == RegistryView.Registry64) && known && !Protected(name, command, publisher);
                    rows.Add(new(name, source, command, publisher, known ? bytes![0] == 2 ? "Đang bật" : "Đang tắt" : "Windows quản lý · chưa xác minh trạng thái", known ? Convert.ToBase64String(bytes!) : null, toggle));
                }
            }
            catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            { rows.Add(new("Không đọc được nguồn", hive + " · " + view, "", "—", "Thiếu quyền / nguồn không khả dụng", null, false)); }
        }
        }
        foreach (var folder in new[] { Environment.SpecialFolder.Startup, Environment.SpecialFolder.CommonStartup })
        {
            try
            {
                var path = Environment.GetFolderPath(folder);
                if (Directory.Exists(path))
                {
                foreach (var file in Directory.EnumerateFiles(path).Take(256))
                { if (Path.GetFileName(file).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) { continue; } rows.Add(new(Path.GetFileName(file), folder.ToString(), file, "Chưa xác định", "Quản lý trong Windows", null, false)); }
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { rows.Add(new("Không đọc được thư mục Startup", folder.ToString(), "", "—", "Thiếu quyền / chưa đọc", null, false)); }
        }
        return rows.OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
    internal static MaintenanceHistoryEntry Change(StartupItem selected, bool restore)
    {
        if (selected.Source != "CurrentUser · Run · 64-bit") { throw new IOException("StartupSourceRequiresDedicatedHelper"); }
        if (!selected.CanToggle || selected.Approval is null) { throw new IOException("Chỉ hỗ trợ mục HKCU Run có trạng thái đã nhận diện; mục hệ thống/bảo mật/không rõ nhà phát hành giữ nguyên."); }
        if (Publisher(selected.Command) != selected.Publisher || Protected(selected.Name, selected.Command, selected.Publisher)) { throw new IOException("StartupPublisherChangedOrProtected"); }
        using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        return ChangeCore(root, RunKey, ApprovalKey, selected, restore, MaintenanceJournal.DefaultRoot);
    }
    // Tests supply a newly created isolated registry namespace. The UI has no configurable registry path.
    internal static MaintenanceHistoryEntry ChangeCore(RegistryKey root, string runPath, string approvalPath, StartupItem selected, bool restore, string journalRoot)
    {
        if (!selected.CanToggle || selected.Name.Length is 0 or > 255 || selected.Approval is null || Protected(selected.Name, selected.Command, selected.Publisher)) { throw new IOException("StartupTargetProtected"); }
        using var run = root.OpenSubKey(runPath, false) ?? throw new IOException("StartupSourceMissing");
        using var approval = root.OpenSubKey(approvalPath, true) ?? throw new IOException("StartupStateMissing");
        var command = run.GetValue(selected.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
        var before = approval.GetValue(selected.Name) as byte[];
        if (command != selected.Command || approval.GetValueKind(selected.Name) != RegistryValueKind.Binary || !Recognized(before) || Convert.ToBase64String(before!) != selected.Approval) { throw new IOException("Startup đã đổi; tải lại trước khi xác nhận."); }
        byte[] after; StartupReceipt? original = null;
        if (restore)
        {
            original = FindRestore(selected, RecoveryRecords(journalRoot)) ?? throw new IOException("Không có trạng thái gốc khớp mục hiện tại để khôi phục.");
            after = Convert.FromBase64String(original.Before);
        }
        else
        {
            after = (byte[])before!.Clone(); after[0] = before[0] == 2 ? (byte)3 : (byte)2;
            Array.Clear(after, 4, 8);
            if (after[0] == 3) { BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(after, 4); }
        }
        if (!Recognized(after) || before!.SequenceEqual(after)) { throw new IOException("Startup không cần thay đổi."); }
        var id = Guid.NewGuid();
        var receipt = restore ? original! with { OriginalReceipt = true } : new StartupReceipt(selected.Name, Hash(command!), Convert.ToBase64String(before!), Convert.ToBase64String(after)) { Operation = id, Scope = selected.Source };
        var receiptText = Marker + JsonSerializer.Serialize(receipt);
        using var journal = new MaintenanceJournal(journalRoot, id, restore ? RestoreAction : after[0] == 2 ? EnableAction : DisableAction, Hash(receiptText + id));
        journal.Append("Authorized", "Giữ nguyên Run command; chỉ đổi trạng thái đã xác nhận. " + receiptText);
        journal.Append("Started", receiptText);
        // Recheck both values immediately before the single fixed REG_BINARY write; no delete/create key or Run mutation.
        if (run.GetValue(selected.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string != command || approval.GetValue(selected.Name) is not byte[] check || !check.SequenceEqual(before)) { throw new IOException("StartupChangedBeforeWrite"); }
        try
        {
            approval.SetValue(selected.Name, after, RegistryValueKind.Binary); approval.Flush();
            if (approval.GetValueKind(selected.Name) != RegistryValueKind.Binary || approval.GetValue(selected.Name) is not byte[] observed || !observed.SequenceEqual(after) || run.GetValue(selected.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string != command) { throw new IOException("StartupPostCheckFailed"); }
            var evidence = $"{selected.Name}: đã {(restore ? "khôi phục đúng trạng thái trước" : after[0] == 2 ? "bật" : "tắt")} và đọc lại REG_BINARY. Áp dụng lần đăng nhập sau; không tắt tiến trình đang chạy.\n" + receiptText;
            journal.Append("Completed", evidence); return new(DateTimeOffset.UtcNow, "Startup", "Completed", evidence);
        }
        catch
        { journal.Append("RecoveryRequired", "Có thể đã đổi trạng thái startup; giữ trạng thái gốc, không tự thử lại. " + receiptText); throw; }
    }
    internal static StartupReceipt? FindRestore(StartupItem selected, IReadOnlyList<MaintenanceHistoryEntry> history)
    {
        if (!selected.CanToggle || selected.Approval is null || !ReceiptState(selected.Approval)) { return null; }
        var parsed = history.Select(entry => (Entry: entry, Receipt: ParseReceipt(entry))).Where(item => item.Receipt is not null).ToArray();
        var applies = parsed.Where(item => item.Entry.Action is EnableAction or DisableAction &&
            item.Entry.State is "Started" or "Completed" or "RecoveryRequired" && !item.Receipt!.OriginalReceipt)
            .GroupBy(item => ReceiptKey(item.Receipt!), StringComparer.Ordinal)
            .Select(group => group.OrderByDescending(item => item.Entry.At).First()).ToArray();
        var retired = new HashSet<string>(StringComparer.Ordinal);
        foreach (var restore in parsed.Where(item => item.Entry.Action == RestoreAction && item.Entry.State == "Completed"))
        {
            var receipt = restore.Receipt!;
            var matching = applies.Where(apply => (receipt.OriginalReceipt || apply.Entry.At <= restore.Entry.At) &&
                apply.Receipt!.Name == receipt.Name && apply.Receipt.CommandHash == receipt.CommandHash && apply.Receipt.Scope == receipt.Scope &&
                (receipt.OriginalReceipt
                    ? apply.Receipt.Before == receipt.Before && apply.Receipt.After == receipt.After && apply.Receipt.Operation == receipt.Operation
                    : apply.Receipt.Before == receipt.After && apply.Receipt.After == receipt.Before)).ToArray();
            // A legacy inverse receipt has no operation ID. If several applies
            // match it, none may be guessed as the remaining restore authority.
            foreach (var apply in matching) { retired.Add(ReceiptKey(apply.Receipt!)); }
        }
        foreach (var apply in applies.OrderByDescending(item => item.Entry.At))
        {
            var receipt = apply.Receipt!;
            if (!retired.Contains(ReceiptKey(receipt)) && receipt.Name == selected.Name &&
                (receipt.Scope == selected.Source || receipt.Scope.Length == 0 && !MachineSource(selected.Source)) &&
                receipt.CommandHash == Hash(selected.Command) && receipt.After == selected.Approval)
            {
                return receipt;
            }
        }
        return null;
    }
    private static bool ReceiptState(string value)
    {
        try { return Recognized(Convert.FromBase64String(value)); }
        catch (FormatException) { return false; }
    }
    private static StartupReceipt? ParseReceipt(MaintenanceHistoryEntry entry)
    {
        var offset = entry.Evidence.IndexOf(Marker, StringComparison.Ordinal); if (offset < 0) { return null; }
        try
        {
            var receipt = JsonSerializer.Deserialize<StartupReceipt>(entry.Evidence[(offset + Marker.Length)..]);
            return receipt is not null && receipt.Name is { Length: > 0 and <= 255 } && receipt.CommandHash is { Length: 64 } &&
                receipt.CommandHash.All(char.IsAsciiHexDigit) && receipt.Scope is { Length: <= 128 } && receipt.Before is not null && receipt.After is not null &&
                ReceiptState(receipt.Before) && ReceiptState(receipt.After) &&
                Convert.FromBase64String(receipt.Before)[0] != Convert.FromBase64String(receipt.After)[0] ? receipt : null;
        }
        catch (Exception error) when (error is JsonException or FormatException or ArgumentException) { return null; }
    }
    private static string ReceiptKey(StartupReceipt receipt) => Hash(JsonSerializer.Serialize(receipt with { OriginalReceipt = false }));
    internal static IReadOnlyList<MaintenanceHistoryEntry> RecoveryRecords(string root) =>
        new[] { EnableAction, DisableAction, RestoreAction }.SelectMany(action => MaintenanceJournal.ReadRecords(root, action))
            .OrderByDescending(entry => entry.At).Take(1000).ToArray();
    internal static IReadOnlyList<InstalledApplication> Applications(bool preserveSources = false)
    {
        var rows = new List<InstalledApplication>();
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            // HKCU Software/Uninstall is shared on supported Windows x64.
            if (hive == RegistryHive.CurrentUser && view == RegistryView.Registry32) { continue; }
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view); using var uninstall = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
                if (uninstall is null) { continue; }
                var names = uninstall.GetSubKeyNames(); if (names.Length > 512 && preserveSources) { rows.Add(new("Nguồn vượt 512 mục · kiểm kê một phần", "—", "—", hive + " · " + view)); }
                foreach (var name in names.Take(512))
                {
                    using var item = uninstall.OpenSubKey(name); if (item?.GetValue("DisplayName") is not string display || display.Length > 512) { continue; }
                    rows.Add(new(display, item.GetValue("DisplayVersion") as string ?? "—", item.GetValue("Publisher") as string ?? "Chưa xác định", hive + " · " + view) { EntryId = hive + "|" + view + "|" + name, InstallLocation = item.GetValue("InstallLocation", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? "", DisplayIcon = item.GetValue("DisplayIcon", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? "" });
                }
            }
            catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException or IOException) { rows.Add(new("Nguồn ứng dụng chưa đọc được", "—", "—", hive + " · " + view)); }
        }
        }
        return (preserveSources ? rows : rows.DistinctBy(row => (row.Name, row.Version, row.Publisher))).OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
}
