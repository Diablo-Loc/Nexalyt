using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32;

namespace Nexalyt.Desktop;

internal sealed record WindowsTweak(string Id, string Name, string Group, string Key, string ValueName, string Impact, string SettingsUri, string Risk = "Thấp", string Source = "https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-common");
internal sealed record TweakState(bool Exists, int? Value, string Identity, string Status)
{
    [System.Text.Json.Serialization.JsonIgnore] public bool Readable => !Exists || Value is 0 or 1;
    public bool Supported => Identity.Length == 64 && (!Exists || Value is 0 or 1);
    public string Display => Exists ? Value is 0 ? "Tắt (0)" : Value is 1 ? "Bật (1)" : Status : "Chưa đặt · Windows quyết định";
}
internal sealed record TweakRow(WindowsTweak Definition, TweakState State)
{
    public string Access => State.Supported ? "Có thể xem trước" : State.Readable ? "Chỉ đọc · khóa ghi" : "Chưa đủ dữ liệu";
}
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
        new("game-mode", "Windows Game Mode", "Gaming", @"Software\Microsoft\GameBar", "AutoGameModeEnabled", "Theo tài khoản · rủi ro thấp. Windows phân bổ tài nguyên theo game được nhận diện; không bảo đảm tăng FPS. Có thể cần mở lại game. Đo lại cùng cảnh trong Gaming Lab.", "ms-settings:gaming-gamemode", "Thấp", "https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-windows-11"),
        new("controller-bar", "Mở Game Bar bằng tay cầm", "Gaming", @"Software\Microsoft\GameBar", "UseNexusForGameBarEnabled", "Theo tài khoản · rủi ro thấp. Chỉ đổi phím mở Game Bar bằng tay cầm; không gỡ Game Bar, tắt ghi hình hay chặn overlay khác. Kiểm tra lại nút tay cầm.", "ms-settings:gaming-gamebar", "Thấp", "https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-windows-11"),
        new("transparency", "Hiệu ứng trong suốt", "Giao diện", @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", "Theo tài khoản · rủi ro thấp. Thay đổi hình thức giao diện, không phải tối ưu GPU game. Có thể cần đăng nhập lại để toàn bộ giao diện nhận cấu hình. Không tự khởi động lại Explorer.", "ms-settings:colors"),
        new("auto-game-mode", "Cho Windows tự nhận diện Game Mode", "Gaming", @"Software\Microsoft\GameBar", "AllowAutoGameMode", "1 cho phép nhận diện tự động; 0 tắt cờ này. Đây là cờ bổ sung, khác AutoGameModeEnabled. Không chứng minh Game Mode đã có hiệu lực; mở lại game và đo cùng cảnh.", "ms-settings:gaming-gamemode", "Vừa", "https://github.com/ChrisTitusTech/winutil/blob/main/config/tweaks.json"),
        new("game-capture", "Cờ cho phép quay game của Windows", "Gaming", @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", "1 cho phép, 0 tắt cờ quay game. Có thể mất chức năng ghi clip Windows. Còn phụ thuộc GameDVR_Enabled và policy; không gỡ Game Bar, không tắt overlay NVIDIA hoặc can thiệp game. Mở lại game rồi kiểm tra chức năng quay.", "ms-settings:gaming-gamedvr", "Vừa", "https://dev.overwolf.com/ow-electron/reference/Overwolf-electron-APIs/recorder/interfaces/XboxDVRInfo/"),
        new("game-dvr", "Cờ Game DVR theo tài khoản", "Gaming", @"System\GameConfigStore", "GameDVR_Enabled", "1 bật, 0 tắt cờ Game DVR. Không đại diện cho toàn bộ trạng thái capture: AppCaptureEnabled hoặc policy có thể còn cho phép quay. Chọn từng cờ theo nhu cầu; thử quay clip sau mở lại game. Không tự tắt để tuyên bố tăng FPS.", "ms-settings:gaming-gamedvr", "Vừa", "https://dev.overwolf.com/ow-electron/reference/Overwolf-electron-APIs/recorder/interfaces/XboxDVRInfo/"),
        new("background-apps", "Hạn chế ứng dụng Store chạy nền", "Ứng dụng nền", @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", "1 yêu cầu hạn chế ứng dụng nền được Windows hỗ trợ; 0 bỏ cờ hạn chế. Có thể chậm thông báo hoặc đồng bộ. Không chặn mọi ứng dụng Win32, không dừng service; policy và phiên bản Windows có thể khác. Kiểm tra thông báo ứng dụng cần dùng trước khi giữ thiết lập.", "ms-settings:appsfeatures", "Vừa", "https://github.com/ChrisTitusTech/winutil/blob/main/config/tweaks.json"),
        new("file-extensions", "Ẩn phần mở rộng tệp đã biết", "File Explorer", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", "1 ẩn, 0 hiện phần mở rộng. Hiện phần mở rộng giúp nhận biết loại tệp; không đổi nội dung hay liên kết tệp. Mở lại Explorer để kiểm tra. Đây là tiện ích sử dụng, không phải tăng hiệu năng.", "ms-settings:developers", "Thấp", "https://github.com/ChrisTitusTech/winutil/blob/main/config/tweaks.json"),
        new("task-view", "Nút Task View trên thanh tác vụ", "Thanh tác vụ", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowTaskViewButton", "1 hiện, 0 ẩn nút Task View. Không vô hiệu hóa desktop ảo. Có thể cần đăng nhập lại; không tự khởi động lại Explorer. Kiểm tra nút trên thanh tác vụ.", "ms-settings:taskbar", "Thấp", "https://github.com/ChrisTitusTech/winutil/blob/main/config/tweaks.json"),
        new("taskbar-center", "Canh giữa biểu tượng thanh tác vụ", "Thanh tác vụ", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarAl", "Windows 11: 1 canh giữa, 0 canh trái. Windows 10 không hỗ trợ tùy chọn này. Có thể cần đăng nhập lại; không phải tối ưu FPS.", "ms-settings:taskbar", "Thấp", "https://github.com/ChrisTitusTech/winutil/blob/main/config/tweaks.json"),
        new("dynamic-scrollbars", "Tự thu gọn thanh cuộn Windows", "Giao diện", @"Control Panel\Accessibility", "DynamicScrollbars", "1 tự thu gọn, 0 luôn hiện ở ứng dụng có hỗ trợ. Không đảm bảo mọi ứng dụng đổi theo; không thay chức năng trợ năng khác. Mở lại ứng dụng để kiểm tra.", "ms-settings:easeofaccess-display", "Thấp", "https://github.com/ChrisTitusTech/winutil/blob/main/config/tweaks.json"),
        new("light-apps", "Chế độ sáng cho ứng dụng", "Giao diện", @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", "1 chế độ sáng, 0 chế độ tối cho ứng dụng theo Windows. Ứng dụng có theme riêng có thể không theo. Không thay theme Nexalyt hoặc hứa giảm tải GPU.", "ms-settings:colors"),
        new("light-system", "Chế độ sáng cho Windows", "Giao diện", @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", "1 chế độ sáng, 0 chế độ tối của giao diện hệ thống. Có thể cần đăng nhập lại; không tự đăng xuất. Kiểm tra Start và taskbar.", "ms-settings:colors"),
        new("recent-docs", "Hiện tệp mở gần đây trong Start / Jump Lists", "Start", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_TrackDocs", "1 bật, 0 tắt hiển thị tệp gần đây ở khu vực Windows hỗ trợ. Tắt có thể khiến Windows xóa danh sách gần đây; khôi phục cờ KHÔNG khôi phục danh sách lịch sử đó. Chỉ áp dụng khi chấp nhận mất danh sách gợi ý; không xóa tệp gốc.", "ms-settings:personalization-start", "Vừa"),
        new("start-tips", "Đề xuất mẹo và ứng dụng trong Start", "Start", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_IrisRecommendations", "Windows 11: 1 cho phép, 0 tắt cờ đề xuất mẹo/ứng dụng khi phiên bản Windows có hỗ trợ. Có thể cần đăng nhập lại và không đại diện cho mọi quảng cáo/đề xuất. Không xóa ứng dụng.", "ms-settings:personalization-start", "Thấp", "https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-windows-11"),
        new("disable-autoplay", "Tắt AutoPlay cho thiết bị và phương tiện", "Thiết bị", @"Software\Microsoft\Windows\CurrentVersion\Explorer\AutoplayHandlers", "DisableAutoplay", "1 tắt, 0 cho phép AutoPlay theo tùy chọn từng thiết bị. Không thay AutoRun policy hay bảo mật Windows. Kiểm tra lại trong Settings; không cần cắm thiết bị lạ để thử.", "ms-settings:autoplay")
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
        return ReadValue(key, name, identity, "Đã đọc Registry; hiệu ứng thực tế cần kiểm tra trong Windows");
    }
    private static TweakState ReadValue(RegistryKey key, string name, string identity, string status)
    {
        var exists = key.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase);
        var supported = exists && key.GetValueKind(name) == RegistryValueKind.DWord && key.GetValue(name) is int value && value is 0 or 1;
        return new(exists, supported ? (int)key.GetValue(name)! : null, identity, exists && !supported ? "Kiểu/giá trị ngoài phạm vi · chỉ đọc. " + status : status);
    }
    internal static TweakState ReadWithoutWriteAdmission(RegistryKey key, string name, string reason) => ReadValue(key, name, "", reason);
    internal static TweakState InspectCore(RegistryKey key, string name)
    {
        try { return ReadCore(key, name); }
        catch (IOException e) when (e.Message is "TweakKeyUntrustedWriter" or "TweakKeyOwnerUnverified" or "TweakAclUnsupported")
        {
            var reason = e.Message switch
            {
                "TweakKeyUntrustedWriter" => "Đã đọc giá trị; khóa ghi vì ACL cho nhóm/tài khoản khác quyền sửa. Không sửa ACL hoặc nâng quyền để vượt chặn.",
                "TweakKeyOwnerUnverified" => "Đã đọc giá trị; chủ sở hữu chưa được bộ ghi xác minh. Chỉ đọc.",
                _ => "Đã đọc giá trị; kiểu ACL chưa được bộ ghi hỗ trợ. Chỉ đọc."
            };
            return ReadWithoutWriteAdmission(key, name, reason);
        }
    }
    private static RegistryKey Open(string id, bool write)
    {
        if (id is "taskbar-center" or "start-tips" && !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) { throw new IOException("Windows11RequiredForThisTweak"); }
        var definition = Definition(id); using var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        return root.OpenSubKey(definition.Key, write ? RegistryKeyPermissionCheck.ReadWriteSubTree : RegistryKeyPermissionCheck.ReadSubTree,
            RegistryRights.QueryValues | RegistryRights.ReadPermissions | (write ? RegistryRights.SetValue : 0)) ?? throw new IOException("TweakKeyMissing_OpenWindowsSettings");
    }
    internal static IReadOnlyList<TweakRow> Read()
    {
        var rows = new List<TweakRow>();
        foreach (var definition in Catalog)
        {
            try { using var key = Open(definition.Id, false); rows.Add(new(definition, InspectCore(key, definition.ValueName))); }
            catch (IOException e) when (e.Message == "TweakKeyMissing_OpenWindowsSettings") { rows.Add(new(definition, new(true, null, "", "Khóa chưa tồn tại trên máy này · chỉ đọc, không tự tạo."))); }
            catch (IOException e) when (e.Message == "Windows11RequiredForThisTweak") { rows.Add(new(definition, new(true, null, "", "Tùy chọn này cần Windows 11 · không áp dụng."))); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { rows.Add(new(definition, new(true, null, "", "Không xác minh được quyền/chủ sở hữu hoặc dữ liệu · giữ chỉ đọc, không tự nâng quyền."))); }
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
