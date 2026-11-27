using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32;

namespace Nexalyt.Desktop;

internal sealed record WindowsTweak(string Id, string Name, string Group, string Key, string ValueName, string Impact, string SettingsUri);
internal sealed record TweakState(bool Exists, int? Value, string Identity, string Status)
{
    public bool Supported => Identity.Length == 64 && (!Exists || Value is 0 or 1);
    public string Display => Exists ? Value is 0 ? "Tắt (0)" : Value is 1 ? "Bật (1)" : Status : "Chưa đặt · Windows quyết định";
}
internal sealed record TweakRow(WindowsTweak Definition, TweakState State);
internal sealed record TweakReceipt(int Version, string Id, TweakState Before, int After, DateTimeOffset At)
{
    [System.Text.Json.Serialization.JsonIgnore] public string Label => WindowsTweaks.Definition(Id).Name + " · " + At.ToLocalTime().ToString("dd/MM HH:mm:ss", System.Globalization.CultureInfo.CurrentCulture);
}
// Fixed HKCU preferences only. No policy/HKLM/service/driver/security changes or arbitrary Registry path.
internal static class WindowsTweaks
{
    internal const string Action = "Windows Tweaks · áp dụng", RestoreAction = "Windows Tweaks · khôi phục";
    private const string Marker = "NXTWEAK1:";
    internal static readonly WindowsTweak[] Catalog = [
        new("game-mode", "Windows Game Mode", "Gaming", @"Software\Microsoft\GameBar", "AutoGameModeEnabled", "Theo tài khoản · rủi ro thấp. Windows phân bổ tài nguyên theo game được nhận diện; không bảo đảm tăng FPS. Có thể cần mở lại game. Đo lại cùng cảnh trong Gaming Lab.", "ms-settings:gaming-gamemode"),
        new("controller-bar", "Mở Game Bar bằng tay cầm", "Gaming", @"Software\Microsoft\GameBar", "UseNexusForGameBarEnabled", "Theo tài khoản · rủi ro thấp. Chỉ đổi phím mở Game Bar bằng tay cầm; không gỡ Game Bar, tắt ghi hình hay chặn overlay khác. Kiểm tra lại nút tay cầm.", "ms-settings:gaming-gamebar"),
        new("transparency", "Hiệu ứng trong suốt", "Giao diện", @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", "Theo tài khoản · rủi ro thấp. Thay đổi hình thức giao diện, không phải tối ưu GPU game. Có thể cần đăng nhập lại để toàn bộ giao diện nhận cấu hình. Không tự khởi động lại Explorer.", "ms-settings:colors")
    ];
    internal static WindowsTweak Definition(string id) => Catalog.SingleOrDefault(t => t.Id == id) ?? throw new IOException("TweakOutsideSupportedCatalog");
    internal static void NormalAccount()
    { using var user = WindowsIdentity.GetCurrent(); if (user.IsSystem || new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator)) { throw new IOException("NormalUiRequired"); } }
    internal static TweakState ReadCore(RegistryKey key, string name)
    {
        var acl = key.GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access);
        var sd = new RawSecurityDescriptor(acl.GetSecurityDescriptorBinaryForm(), 0); using var user = WindowsIdentity.GetCurrent();
        bool Trusted(SecurityIdentifier? sid) => sid == user.User || sid?.Value is "S-1-5-18" or "S-1-5-32-544";
        if (!Trusted(sd.Owner) || sd.DiscretionaryAcl is null) { throw new IOException("TweakKeyOwnerUnverified"); }
        foreach (var item in sd.DiscretionaryAcl)
        {
            if (item is not CommonAce ace || ace.IsCallback) { throw new IOException("TweakAclUnsupported"); }
            if ((ace.AceFlags & AceFlags.InheritOnly) != 0) { continue; }
            if (ace.AceQualifier == AceQualifier.AccessAllowed && (ace.AccessMask & (int)(RegistryRights.SetValue | RegistryRights.CreateSubKey | RegistryRights.Delete | RegistryRights.ChangePermissions | RegistryRights.TakeOwnership)) != 0 && !Trusted(ace.SecurityIdentifier)) { throw new IOException("TweakKeyUntrustedWriter"); }
        }
        var identity = StartupManager.Hash(key.Name + "|" + acl.GetSecurityDescriptorSddlForm(AccessControlSections.Owner | AccessControlSections.Access));
        var exists = key.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase);
        var supported = exists && key.GetValueKind(name) == RegistryValueKind.DWord && key.GetValue(name) is int value && value is 0 or 1;
        return new(exists, supported ? (int)key.GetValue(name)! : null, identity, exists && !supported ? "Kiểu/giá trị ngoài phạm vi · chỉ đọc" : "Đã đọc Registry; hiệu ứng thực tế cần kiểm tra trong Windows");
    }
    private static RegistryKey Open(string id, bool write)
    {
        var definition = Definition(id); using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        return root.OpenSubKey(definition.Key, write ? RegistryKeyPermissionCheck.ReadWriteSubTree : RegistryKeyPermissionCheck.ReadSubTree,
            RegistryRights.QueryValues | RegistryRights.ReadPermissions | (write ? RegistryRights.SetValue : 0)) ?? throw new IOException("TweakKeyMissing_OpenWindowsSettings");
    }
    internal static IReadOnlyList<TweakRow> Read()
    {
        var rows = new List<TweakRow>();
        foreach (var definition in Catalog)
        {
            try { using var key = Open(definition.Id, false); rows.Add(new(definition, ReadCore(key, definition.ValueName))); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { rows.Add(new(definition, new(true, null, "", "Chưa đọc đủ quyền/khóa. Mở Settings; không tự tạo khóa hoặc nâng quyền."))); }
        }
        return rows;
    }
    internal static void Validate(TweakReceipt receipt)
    {
        _ = Definition(receipt.Id);
        if (receipt.Version != 1 || !receipt.Before.Supported || receipt.After is < 0 or > 1 || receipt.Before.Exists && receipt.Before.Value == receipt.After || receipt.At > DateTimeOffset.UtcNow.AddSeconds(10)) { throw new IOException("TweakReceiptRejected"); }
    }
    internal static void ChangeCore(RegistryKey key, string name, TweakReceipt receipt, bool restore)
    {
        Validate(receipt); var now = ReadCore(key, name); var expected = restore ? receipt.Before with { Exists = true, Value = receipt.After } : receipt.Before;
        if (now.Identity != expected.Identity || now.Exists != expected.Exists || now.Value != expected.Value || !now.Supported || !restore && DateTimeOffset.UtcNow - receipt.At > TimeSpan.FromMinutes(5)) { throw new IOException("TweakStateChanged"); }
        if (restore && !receipt.Before.Exists) { key.DeleteValue(name, true); } else { key.SetValue(name, restore ? receipt.Before.Value!.Value : receipt.After, RegistryValueKind.DWord); }
        key.Flush(); var after = ReadCore(key, name); var target = restore ? receipt.Before : receipt.Before with { Exists = true, Value = receipt.After };
        if (after.Identity != target.Identity || after.Exists != target.Exists || after.Value != target.Value) { throw new IOException("TweakReadbackUnverified"); }
    }
    internal static MaintenanceHistoryEntry Change(TweakReceipt receipt, bool restore, string? ledger = null, RegistryKey? ownedFixture = null)
    {
        NormalAccount(); Validate(receipt); var evidence = Marker + JsonSerializer.Serialize(receipt);
        using var journal = new MaintenanceJournal(ledger ?? MaintenanceJournal.DefaultRoot, Guid.NewGuid(), restore ? RestoreAction : Action, StartupManager.Hash(evidence));
        using var key = ownedFixture is null ? Open(receipt.Id, true) : null;
        journal.Append("Authorized", evidence); journal.Append("Started", evidence);
        try { ChangeCore(ownedFixture ?? key!, Definition(receipt.Id).ValueName, receipt, restore); journal.Append("Completed", evidence); return new(DateTimeOffset.UtcNow, restore ? RestoreAction : Action, "Completed", "Đọc lại khớp; hiệu ứng Windows cần kiểm tra sau mở lại ứng dụng/đăng nhập. " + receipt.Label); }
        catch { journal.Append("RecoveryRequired", evidence); throw; }
    }
    internal static IReadOnlyList<TweakReceipt> Pending(string root)
    {
        var restored = MaintenanceJournal.ReadRecords(root, RestoreAction).Where(r => r.State == "Completed").Select(r => r.Evidence).ToHashSet(StringComparer.Ordinal);
        return MaintenanceJournal.ReadRecords(root, Action).Where(r => r.State is "Started" or "Completed" or "RecoveryRequired" && r.Evidence.StartsWith(Marker, StringComparison.Ordinal) && !restored.Contains(r.Evidence)).Select(r => r.Evidence).Distinct(StringComparer.Ordinal).Select(e => JsonSerializer.Deserialize<TweakReceipt>(e[Marker.Length..]) ?? throw new IOException("TweakHistoryInvalid")).Where(r => { Validate(r); return true; }).ToArray();
    }
}
