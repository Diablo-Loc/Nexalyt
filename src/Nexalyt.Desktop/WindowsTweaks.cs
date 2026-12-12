using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32;

namespace Nexalyt.Desktop;

internal sealed record TweakChoice(int Value, string Label);
internal sealed record WindowsTweak(string Id, string Name, string Group, string Key, string ValueName, string Impact, string SettingsUri, string Risk = "Thấp", string Source = "https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-common",
    TweakChoice[]? Choices = null, bool StringValue = false, int MinimumBuild = 0, bool Machine = false)
{
    public IReadOnlyList<TweakChoice> Options => Choices ?? WindowsTweaks.BinaryChoices(Id);
    internal bool Allows(int value) => Options.Any(option => option.Value == value);
    internal string Describe(int value) => Options.FirstOrDefault(option => option.Value == value)?.Label ?? "Ngoài phạm vi · " + value;
}
internal sealed record TweakState(bool Exists, int? Value, string Identity, string Status,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool StringValue = false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? RawValue = null)
{
    [System.Text.Json.Serialization.JsonIgnore] public bool Readable => !Exists || Value is not null;
    public bool Supported => Identity.Length == 64 && (!Exists || Value is not null);
    public string Display => Exists ? Value is { } value ? StringValue ? "REG_SZ · " + value : value == 0 ? "Tắt (0)" : value == 1 ? "Bật (1)" : "DWORD · " + value : Status : "Chưa đặt · Windows quyết định";
}
internal sealed record TweakRow(WindowsTweak Definition, TweakState State)
{
    public string Access => State.Supported ? Definition.Machine ? "Cần UAC riêng" : "Có thể xem trước" : State.Readable ? "Chỉ đọc · khóa ghi" : "Chưa đủ dữ liệu";
    public string Display => State.Exists && State.Value is { } value ? Definition.Describe(value) : State.Display;
}
internal sealed record TweakReceipt(int Version, string Id, TweakState Before, int After, DateTimeOffset At)
{
    [System.Text.Json.Serialization.JsonIgnore] public string Label => WindowsTweaks.Definition(Id).Name + " · " + At.ToLocalTime().ToString("dd/MM HH:mm:ss", System.Globalization.CultureInfo.CurrentCulture);
}
// Fixed HKCU/HKLM catalog only. Machine preferences require the authenticated optional helper; no arbitrary Registry path, service or driver change.
internal static class WindowsTweaks
{
    internal const string Action = "Windows Tweaks · áp dụng", RestoreAction = "Windows Tweaks · khôi phục";
    private const string Marker = "NXTWEAK1:";
    private const string WinUtilSource = "https://github.com/ChrisTitusTech/winutil/blob/70c23c80641d7370532af2f619b2842658600842/config/tweaks.json";
    private static readonly TweakChoice[] Binary = [new(0, "Tắt · 0"), new(1, "Bật · 1")];
    internal static IReadOnlyList<TweakChoice> BinaryChoices(string id) => id switch
    {
        "file-extensions" => [new(0, "Hiện phần mở rộng · 0"), new(1, "Ẩn phần mở rộng · 1")],
        "taskbar-center" => [new(0, "Canh trái · 0"), new(1, "Canh giữa · 1")],
        "light-apps" or "light-system" => [new(0, "Giao diện tối · 0"), new(1, "Giao diện sáng · 1")],
        "background-apps" or "restrict-ink" or "restrict-text" => [new(0, "Không hạn chế · 0"), new(1, "Yêu cầu hạn chế · 1")],
        "disable-autoplay" => [new(0, "Cho phép AutoPlay · 0"), new(1, "Tắt AutoPlay · 1")],
        _ => Binary
    };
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
        new("disable-autoplay", "Tắt AutoPlay cho thiết bị và phương tiện", "Thiết bị", @"Software\Microsoft\Windows\CurrentVersion\Explorer\AutoplayHandlers", "DisableAutoplay", "1 tắt, 0 cho phép AutoPlay theo tùy chọn từng thiết bị. Không thay AutoRun policy hay bảo mật Windows. Kiểm tra lại trong Settings; không cần cắm thiết bị lạ để thử.", "ms-settings:autoplay"),
        new("advertising-id", "Mã quảng cáo theo tài khoản", "Quyền riêng tư", "Software\\Microsoft\\Windows\\CurrentVersion\\AdvertisingInfo", "Enabled", "1 cho phép ứng dụng dùng mã quảng cáo; 0 tắt. Không tắt toàn bộ telemetry hoặc bảo mật Windows. Ứng dụng có thể cần mở lại; kiểm tra Quyền riêng tư → Chung.", "ms-settings:privacy-general", "Thấp", WinUtilSource),
        new("tailored-experiences", "Trải nghiệm cá nhân hóa từ dữ liệu chẩn đoán", "Quyền riêng tư", "Software\\Microsoft\\Windows\\CurrentVersion\\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", "1 cho phép cá nhân hóa từ dữ liệu chẩn đoán; 0 tắt cờ này. Không thay mức dữ liệu chẩn đoán hoặc dịch vụ. Policy có thể ghi đè; kiểm tra lại trong Settings.", "ms-settings:privacy-feedback", "Thấp", WinUtilSource),
        new("online-speech", "Nhận dạng giọng nói trực tuyến", "Quyền riêng tư", "Software\\Microsoft\\Speech_OneCore\\Settings\\OnlineSpeechPrivacy", "HasAccepted", "0 rút đồng ý, 1 cho phép nhận dạng giọng nói trực tuyến theo tài khoản. Có thể ảnh hưởng đọc chính tả và ứng dụng dùng dịch vụ giọng nói; không thay microphone/driver. Kiểm tra lại quyền trong Windows.", "ms-settings:privacy-speech", "Vừa", WinUtilSource),
        new("typing-personalization", "Cá nhân hóa nhập liệu", "Quyền riêng tư", "Software\\Microsoft\\Input\\TIPC", "Enabled", "0 tắt, 1 bật cờ cá nhân hóa nhập liệu. Có thể giảm gợi ý/chất lượng từ điển cá nhân. Khôi phục cấu hình không khôi phục dữ liệu Windows đã loại bỏ; xem lại trong Windows Settings.", "ms-settings:privacy-speechtyping", "Vừa", WinUtilSource),
        new("restrict-ink", "Hạn chế thu thập nét viết cá nhân", "Quyền riêng tư", "Software\\Microsoft\\InputPersonalization", "RestrictImplicitInkCollection", "1 yêu cầu hạn chế thu thập nét viết, 0 bỏ hạn chế. Có thể giảm gợi ý nhận dạng chữ viết; không tắt thiết bị bút. Khôi phục cờ không khôi phục từ điển đã mất. Kiểm tra lại nhập liệu viết tay.", "ms-settings:privacy-speechtyping", "Vừa", WinUtilSource),
        new("restrict-text", "Hạn chế thu thập văn bản cá nhân", "Quyền riêng tư", "Software\\Microsoft\\InputPersonalization", "RestrictImplicitTextCollection", "1 yêu cầu hạn chế thu thập văn bản, 0 bỏ hạn chế. Có thể ảnh hưởng gợi ý chính tả cá nhân. Không chặn bàn phím hoặc xóa tệp; kiểm tra lại gợi ý sau mở lại ứng dụng.", "ms-settings:privacy-speechtyping", "Vừa", WinUtilSource),
        new("hidden-files", "Hiện tệp ẩn trong File Explorer", "File Explorer", "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "Hidden", "1 hiện tệp ẩn, 2 ẩn. Không hiện tệp hệ điều hành được bảo vệ và không đổi thuộc tính tệp. Mở cửa sổ Explorer mới để kiểm tra.", "ms-settings:developers", "Thấp", WinUtilSource, Choices: [new(1, "Hiện tệp ẩn · 1"), new(2, "Ẩn tệp ẩn · 2")]),
        new("explorer-launch", "Trang mở đầu của File Explorer", "File Explorer", "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "LaunchTo", "1 mở This PC, 2 mở Home/Quick Access tùy Windows. Không xóa Home/Gallery hoặc dữ liệu gần đây. Mở một cửa sổ Explorer mới để kiểm tra.", "ms-settings:developers", "Thấp", WinUtilSource, Choices: [new(1, "This PC · 1"), new(2, "Home / Quick Access · 2")]),
        new("selection-alpha", "Vùng chọn trong suốt của Explorer", "Giao diện", "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "ListviewAlphaSelect", "1 dùng vùng chọn trong suốt, 0 vùng chọn đơn giản ở nơi Windows hỗ trợ. Đây là hiệu ứng Explorer, không phải tăng FPS; kiểm tra bằng kéo chọn tệp ở cửa sổ mới.", "ms-settings:easeofaccess-visualeffects", "Thấp", WinUtilSource),
        new("icon-shadow", "Bóng chữ biểu tượng Desktop", "Giao diện", "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "ListviewShadow", "1 bật, 0 tắt bóng chữ ở Desktop. Khả năng áp dụng tùy bản Windows, có thể cần đăng nhập lại. Không tự khởi động Explorer; không hứa cải thiện game.", "ms-settings:easeofaccess-visualeffects", "Thấp", WinUtilSource),
        new("taskbar-animations", "Hiệu ứng thanh tác vụ", "Giao diện", "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "TaskbarAnimations", "1 bật, 0 tắt cờ hiệu ứng thanh tác vụ. Có thể cần đăng nhập lại và một số hiệu ứng Windows 11 không theo cờ này. Không can thiệp game hoặc ép tắt DWM.", "ms-settings:easeofaccess-visualeffects", "Thấp", WinUtilSource),
        new("aero-peek", "Xem trước Desktop bằng Peek", "Giao diện", "Software\\Microsoft\\Windows\\DWM", "EnableAeroPeek", "1 bật, 0 tắt Peek khi Windows còn hỗ trợ. Không tắt DWM, tăng xung hay đổi driver GPU. Kiểm tra thao tác xem trước Desktop; Windows có thể bỏ qua cờ này.", "ms-settings:taskbar", "Thấp", WinUtilSource),
        new("taskbar-end-task", "Lệnh End task trên thanh tác vụ", "Thanh tác vụ", "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced\\TaskbarDeveloperSettings", "TaskbarEndTask", "Windows 11: 1 hiện, 0 ẩn lệnh End task. Nexalyt chỉ đổi hiển thị; không kết thúc ứng dụng. Nếu người dùng dùng lệnh này có thể mất dữ liệu chưa lưu. Kiểm tra menu chuột phải của một ứng dụng thử.", "ms-settings:developers", "Vừa", WinUtilSource, MinimumBuild: 22621),
        new("start-track-apps", "Theo dõi ứng dụng thường dùng trong Start", "Start", "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "Start_TrackProgs", "1 bật, 0 tắt theo dõi ứng dụng thường dùng theo tài khoản. Có thể làm mất danh sách gợi ý; khôi phục cờ không khôi phục lịch sử. Không gỡ ứng dụng. Kiểm tra Start sau đăng nhập lại.", "ms-settings:personalization-start", "Vừa", WinUtilSource),
        new("toast-notifications", "Thông báo dạng banner của ứng dụng", "Thông báo", "Software\\Microsoft\\Windows\\CurrentVersion\\PushNotifications", "ToastEnabled", "0 tắt, 1 bật cờ thông báo ứng dụng theo tài khoản. Có thể bỏ lỡ cảnh báo quan trọng; không mặc định tắt và không đổi thông báo bảo mật/Defender hoặc policy. Đối chiếu trong Settings rồi thử một thông báo phù hợp.", "ms-settings:notifications", "Vừa", WinUtilSource),
        new("taskbar-search", "Cách hiển thị Tìm kiếm trên thanh tác vụ", "Thanh tác vụ", "Software\\Microsoft\\Windows\\CurrentVersion\\Search", "SearchboxTaskbarMode", "Windows 11: 0 ẩn, 1 biểu tượng, 2 hộp tìm kiếm, 3 biểu tượng và nhãn trên bản có hỗ trợ. Không tắt Windows Search hay lập chỉ mục. Kiểm tra taskbar; build Windows có thể giới hạn kiểu hiển thị.", "ms-settings:taskbar", "Thấp", WinUtilSource, Choices: [new(0, "Ẩn · 0"), new(1, "Biểu tượng · 1"), new(2, "Hộp tìm kiếm · 2"), new(3, "Biểu tượng và nhãn · 3")], MinimumBuild: 22000),
        new("drag-full-windows", "Hiện nội dung cửa sổ khi kéo", "Giao diện", "Control Panel\\Desktop", "DragFullWindows", "1 hiện nội dung khi kéo cửa sổ; 0 chỉ hiện khung nơi Windows hỗ trợ. REG_SZ, không đổi DWM hoặc driver. Có thể cần đăng nhập lại; kéo thử cửa sổ sau mở mới.", "ms-settings:easeofaccess-visualeffects", "Thấp", WinUtilSource, StringValue: true),
        new("window-animations", "Hiệu ứng thu nhỏ/phóng to cửa sổ", "Giao diện", "Control Panel\\Desktop\\WindowMetrics", "MinAnimate", "1 bật, 0 tắt hiệu ứng cửa sổ nơi Windows hỗ trợ. REG_SZ; có thể cần đăng nhập lại. Không tự đăng xuất, không suy ra tăng FPS.", "ms-settings:easeofaccess-visualeffects", "Thấp", WinUtilSource, StringValue: true),
        new("window-snapping", "Sắp xếp cửa sổ bằng Snap", "Giao diện", "Control Panel\\Desktop", "WindowArrangementActive", "1 cho phép Snap, 0 tắt cờ sắp xếp cửa sổ. REG_SZ; các tùy chọn Snap khác giữ nguyên. Kiểm tra kéo cửa sổ đến cạnh màn hình sau đăng nhập lại nếu cần.", "ms-settings:multitasking", "Thấp", WinUtilSource, StringValue: true),
        new("menu-delay", "Độ trễ mở menu Windows", "Chuột & Bàn phím", "Control Panel\\Desktop", "MenuShowDelay", "Chọn 0, 200 hoặc 400 ms cho độ trễ menu hệ thống. REG_SZ; menu ứng dụng tự vẽ có thể không theo. 0 dễ mở menu ngoài ý muốn; không phải tối ưu độ trễ game. Có thể cần đăng nhập lại.", "ms-settings:easeofaccess-visualeffects", "Vừa", WinUtilSource, Choices: [new(0, "Ngay lập tức · 0 ms"), new(200, "Ngắn · 200 ms"), new(400, "400 ms")], StringValue: true),
        new("keyboard-delay", "Độ trễ trước khi lặp phím", "Chuột & Bàn phím", "Control Panel\\Keyboard", "KeyboardDelay", "0 ngắn nhất, 3 dài nhất trước khi phím bắt đầu lặp; không đổi thời gian phản hồi lần nhấn đầu tiên. REG_SZ; có thể cần đăng nhập lại, thử trong trình soạn thảo. Không tự tắt Sticky/Filter Keys.", "ms-settings:easeofaccess-keyboard", "Vừa", WinUtilSource, Choices: [new(0, "Ngắn nhất · 0"), new(1, "Ngắn · 1"), new(2, "Dài · 2"), new(3, "Dài nhất · 3")], StringValue: true),
        new("keyboard-speed", "Tốc độ lặp phím", "Chuột & Bàn phím", "Control Panel\\Keyboard", "KeyboardSpeed", "0 chậm nhất, 31 nhanh nhất cho phím giữ để lặp. Không tăng polling rate hay FPS; REG_SZ, có thể cần đăng nhập lại. Thử nhập văn bản và khôi phục nếu khó gõ. Không thay tùy chọn trợ năng khác.", "ms-settings:easeofaccess-keyboard", "Vừa", "https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-systemparametersinfow", Choices: Enumerable.Range(0, 32).Select(value => new TweakChoice(value, value + (value == 0 ? " · chậm nhất" : value == 31 ? " · nhanh nhất" : ""))).ToArray(), StringValue: true)
,
        new("machine-long-paths", "Win32 · hỗ trợ đường dẫn dài", "Hệ thống · HKLM", @"SYSTEM\CurrentControlSet\Control\FileSystem", "LongPathsEnabled", "1 cho phép đường dẫn dài với ứng dụng có manifest hỗ trợ; 0 giữ giới hạn truyền thống. Không sửa tệp hoặc ép mọi ứng dụng tương thích. Có thể cần khởi động lại do cache theo tiến trình; Nexalyt không tự khởi động lại. Cần UAC riêng.", "ms-settings:developers", "Vừa", "https://learn.microsoft.com/en-us/windows/win32/fileio/maximum-file-path-limitation", Machine: true),
        new("machine-fast-startup", "Fast Startup · khởi động nhanh", "Nguồn · HKLM", @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled", "1 cho phép Fast Startup nếu Windows/hibernate hỗ trợ; 0 yêu cầu tắt. Có thể thay đổi hành vi shutdown/boot và ảnh hưởng dual boot. Không bật/tắt hibernate, xóa hiberfil hoặc tự khởi động máy. Policy/OEM có thể ghi đè; đọc lại cờ chưa chứng minh hiệu lực boot. Cần UAC riêng.", "ms-settings:powersleep", "Vừa", "https://learn.microsoft.com/en-us/windows/configuration/unified-write-filter/hibernate-once-resume-many-horm", Machine: true)
    ];
    internal static WindowsTweak Definition(string id) => Catalog.SingleOrDefault(t => t.Id == id) ?? throw new IOException("TweakOutsideSupportedCatalog");
    internal static void OpenSettings(string id)
    {
        var uri = Definition(id).SettingsUri;
        if (!uri.StartsWith("ms-settings:", StringComparison.Ordinal) || uri.Any(char.IsWhiteSpace) || uri.Contains('?') || uri.Contains('/')) { throw new InvalidOperationException("SettingsTargetRejected"); }
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = uri, UseShellExecute = true, Verb = "open" });
    }
    internal static void NormalAccount()
    { using var user = WindowsIdentity.GetCurrent(); if (user.IsSystem || new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator)) { throw new IOException("NormalUiRequired"); } }
    internal static TweakState ReadCore(RegistryKey key, string name, WindowsTweak? definition = null)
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
        return ReadValue(key, name, identity, "Đã đọc Registry; hiệu ứng thực tế cần kiểm tra trong Windows", definition);
    }
    private static TweakState ReadValue(RegistryKey key, string name, string identity, string status, WindowsTweak? definition = null)
    {
        var exists = key.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase);
        var isString = definition?.StringValue == true;
        int? value = null; string? raw = null;
        if (exists && key.GetValueKind(name) == (isString ? RegistryValueKind.String : RegistryValueKind.DWord))
        {
            var data = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (!isString && data is int number) { value = number; }
            else if (isString && data is string text && text.Length <= 16 && int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var parsed)) { value = parsed; raw = text; }
        }
        if (value is { } candidate && !(definition?.Allows(candidate) ?? candidate is 0 or 1)) { value = null; raw = null; }
        return new(exists, value, identity, exists && value is null ? "Kiểu/giá trị ngoài phạm vi · chỉ đọc. " + status : status, isString, raw);
    }
    internal static TweakState ReadWithoutWriteAdmission(RegistryKey key, string name, string reason, WindowsTweak? definition = null) => ReadValue(key, name, "", reason, definition);
    internal static TweakState InspectCore(RegistryKey key, string name, WindowsTweak? definition = null)
    {
        try { return ReadCore(key, name, definition); }
        catch (IOException e) when (e.Message is "TweakKeyUntrustedWriter" or "TweakKeyOwnerUnverified" or "TweakAclUnsupported")
        {
            var reason = e.Message switch
            {
                "TweakKeyUntrustedWriter" => "Đã đọc giá trị; khóa ghi vì ACL cho nhóm/tài khoản khác quyền sửa. Không sửa ACL hoặc nâng quyền để vượt chặn.",
                "TweakKeyOwnerUnverified" => "Đã đọc giá trị; chủ sở hữu chưa được bộ ghi xác minh. Chỉ đọc.",
                _ => "Đã đọc giá trị; kiểu ACL chưa được bộ ghi hỗ trợ. Chỉ đọc."
            };
            return ReadWithoutWriteAdmission(key, name, reason, definition);
        }
    }
    internal static RegistryKey Open(string id, bool write)
    {
        if (id is "taskbar-center" or "start-tips" && !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) { throw new IOException("Windows11RequiredForThisTweak"); }
        var definition = Definition(id);
        if (definition.MinimumBuild > 0 && !OperatingSystem.IsWindowsVersionAtLeast(10, 0, definition.MinimumBuild)) { throw new IOException("WindowsBuildRequiredForThisTweak"); }
        if (definition.Machine) { RegistryMaintenanceHelper.ProtectedMachinePath(definition.Key); }
        using var root = RegistryKey.OpenBaseKey(definition.Machine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);
        return root.OpenSubKey(definition.Key, write ? RegistryKeyPermissionCheck.ReadWriteSubTree : RegistryKeyPermissionCheck.ReadSubTree,
            RegistryRights.QueryValues | RegistryRights.ReadPermissions | (write ? RegistryRights.SetValue : 0)) ?? throw new IOException("TweakKeyMissing_OpenWindowsSettings");
    }
    internal static IReadOnlyList<TweakRow> Read()
    {
        var rows = new List<TweakRow>();
        foreach (var definition in Catalog)
        {
            try { using var key = Open(definition.Id, false); rows.Add(new(definition, InspectCore(key, definition.ValueName, definition))); }
            catch (IOException e) when (e.Message == "TweakKeyMissing_OpenWindowsSettings") { rows.Add(new(definition, new(true, null, "", "Khóa chưa tồn tại trên máy này · chỉ đọc, không tự tạo."))); }
            catch (IOException e) when (e.Message is "Windows11RequiredForThisTweak" or "WindowsBuildRequiredForThisTweak") { rows.Add(new(definition, new(true, null, "", "Bản Windows này chưa được tùy chọn hỗ trợ · không áp dụng."))); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { rows.Add(new(definition, new(true, null, "", "Không xác minh được quyền/chủ sở hữu hoặc dữ liệu · giữ chỉ đọc, không tự nâng quyền."))); }
        }
        return rows;
    }
    internal static void Validate(TweakReceipt receipt)
    {
        var definition = Definition(receipt.Id); var before = receipt.Before;
        if (receipt.Version != 1 || !before.Supported || !definition.Allows(receipt.After) || before.StringValue != definition.StringValue ||
            before.Exists && (before.Value is not { } value || !definition.Allows(value) || value == receipt.After) ||
            !before.Exists && (before.Value is not null || before.RawValue is not null) ||
            !definition.StringValue && before.RawValue is not null || definition.StringValue && before.Exists &&
                (before.RawValue is null || before.RawValue.Length > 16 || !int.TryParse(before.RawValue, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var original) || original != before.Value) ||
            receipt.At > DateTimeOffset.UtcNow.AddSeconds(10)) { throw new IOException("TweakReceiptRejected"); }
    }
    internal static void ChangeCore(RegistryKey key, string name, TweakReceipt receipt, bool restore)
    {
        Validate(receipt); var definition = Definition(receipt.Id);
        if (!string.Equals(name, definition.ValueName, StringComparison.Ordinal)) { throw new IOException("TweakValueOutsideDefinition"); }
        var applied = receipt.Before with { Exists = true, Value = receipt.After, RawValue = definition.StringValue ? receipt.After.ToString(System.Globalization.CultureInfo.InvariantCulture) : null };
        var now = ReadCore(key, name, definition); var expected = restore ? applied : receipt.Before;
        if (now.Identity != expected.Identity || now.Exists != expected.Exists || now.Value != expected.Value || now.RawValue != expected.RawValue || now.StringValue != expected.StringValue || !now.Supported ||
            !restore && DateTimeOffset.UtcNow - receipt.At > TimeSpan.FromMinutes(5)) { throw new IOException("TweakStateChanged"); }
        var target = restore ? receipt.Before : applied;
        if (!target.Exists) { key.DeleteValue(name, true); }
        else if (definition.StringValue) { key.SetValue(name, target.RawValue!, RegistryValueKind.String); }
        else { key.SetValue(name, target.Value!.Value, RegistryValueKind.DWord); }
        key.Flush(); var after = ReadCore(key, name, definition);
        if (after.Identity != target.Identity || after.Exists != target.Exists || after.Value != target.Value || after.RawValue != target.RawValue || after.StringValue != target.StringValue) { throw new IOException("TweakReadbackUnverified"); }
    }
    internal static MaintenanceHistoryEntry Change(TweakReceipt receipt, bool restore, string? ledger = null, RegistryKey? ownedFixture = null)
    {
        NormalAccount(); Validate(receipt); if (Definition(receipt.Id).Machine && ownedFixture is null) { throw new IOException("MachineTweakRequiresAuthenticatedHelper"); } var evidence = Marker + JsonSerializer.Serialize(receipt);
        using var journal = new MaintenanceJournal(ledger ?? MaintenanceJournal.DefaultRoot, Guid.NewGuid(), restore ? RestoreAction : Action, StartupManager.Hash(evidence));
        using var key = ownedFixture is null ? Open(receipt.Id, true) : null;
        journal.Append("Authorized", evidence); journal.Append("Started", evidence);
        try { ChangeCore(ownedFixture ?? key!, Definition(receipt.Id).ValueName, receipt, restore); journal.Append("Completed", evidence); return new(DateTimeOffset.UtcNow, restore ? RestoreAction : Action, "Completed", "Đọc lại khớp; hiệu ứng Windows cần kiểm tra sau mở lại ứng dụng/đăng nhập. " + receipt.Label); }
        catch { journal.Append("RecoveryRequired", evidence); throw; }
    }
    internal static Task<MaintenanceHistoryEntry> ChangeAsync(TweakReceipt receipt, bool restore) => Definition(receipt.Id).Machine ? MachineTweakHelper.RunAsync(receipt, restore) : Task.Run(() => Change(receipt, restore));
    internal static IReadOnlyList<TweakReceipt> Pending(string root)
    {
        var restored = MaintenanceJournal.ReadRecords(root, RestoreAction).Where(r => r.State == "Completed").Select(r => r.Evidence).ToHashSet(StringComparer.Ordinal);
        return MaintenanceJournal.ReadRecords(root, Action).Where(r => r.State is "Started" or "Completed" or "RecoveryRequired" && r.Evidence.StartsWith(Marker, StringComparison.Ordinal) && !restored.Contains(r.Evidence)).Select(r => r.Evidence).Distinct(StringComparer.Ordinal).Select(e => JsonSerializer.Deserialize<TweakReceipt>(e[Marker.Length..]) ?? throw new IOException("TweakHistoryInvalid")).Where(r => { Validate(r); return true; }).ToArray();
    }
}

// Typed fixed-catalog helper; reuses installed-package, pipe identity and bounded framing.
internal static class MachineTweakHelper
{
    internal sealed record Request(TweakReceipt Receipt, bool Restore, string User, bool OwnedTrial = false);
    internal static async Task<MaintenanceHistoryEntry> RunAsync(TweakReceipt receipt, bool restore)
    {
        WindowsTweaks.NormalAccount(); WindowsTweaks.Validate(receipt);
        if (!WindowsTweaks.Definition(receipt.Id).Machine) { throw new IOException("MachineCatalogRequired"); }
        var evidence = "NXTWEAK1:" + JsonSerializer.Serialize(receipt);
        using var journal = new MaintenanceJournal(MaintenanceJournal.DefaultRoot, Guid.NewGuid(), restore ? WindowsTweaks.RestoreAction : WindowsTweaks.Action, StartupManager.Hash(evidence));
        var exe = System.IO.Path.Combine(AppContext.BaseDirectory, "Nexalyt.exe"); WindowsRepair.AssertInstalled(exe);
        using var identity = WindowsIdentity.GetCurrent(); using var parent = System.Diagnostics.Process.GetCurrentProcess(); var id = Guid.NewGuid();
        using var pipe = new System.IO.Pipes.NamedPipeServerStream("Nexalyt-Tweak-" + id.ToString("N"), System.IO.Pipes.PipeDirection.InOut, 1, System.IO.Pipes.PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.Asynchronous | System.IO.Pipes.PipeOptions.CurrentUserOnly);
        var start = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas", WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden, WorkingDirectory = Environment.SystemDirectory };
        foreach (var arg in new[] { "--machine-tweak-helper", id.ToString("N"), parent.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), parent.StartTime.ToUniversalTime().Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) }) { start.ArgumentList.Add(arg); }
        journal.Append("Authorized", evidence);
        try
        {
            using var child = await AdministrationSession.StartHelperAsync(start);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await pipe.WaitForConnectionAsync(timeout.Token);
            if (!IntelCpuLiveSession.IsOwnedPipePeer(pipe, child.Id)) { throw new IOException("MachineHelperPeerMismatch"); }
            await RegistryMaintenanceHelper.WriteAsync(pipe, JsonSerializer.Serialize(new Request(receipt, restore, identity.User!.Value)), timeout.Token);
            if (await RegistryMaintenanceHelper.ReadAsync(pipe, timeout.Token) != "PREPARED:" + StartupManager.Hash(evidence)) { throw new IOException("MachineHelperNotPrepared"); }
            journal.Append("Started", evidence);
            await RegistryMaintenanceHelper.WriteAsync(pipe, "COMMIT", timeout.Token);
            var result = await RegistryMaintenanceHelper.ReadAsync(pipe, timeout.Token);
            await AdministrationSession.WaitForHelperExitAsync(child, timeout.Token);
            if (result != "VERIFIED" || AdministrationSession.HelperExitCode(child) != 0) { throw new IOException("MachineHelperUnverified"); }
            using var key = WindowsTweaks.Open(receipt.Id, false); var state = WindowsTweaks.ReadCore(key, WindowsTweaks.Definition(receipt.Id).ValueName);
            if (state.Identity != receipt.Before.Identity || state.Exists != (!restore || receipt.Before.Exists) || state.Value != (restore ? receipt.Before.Value : receipt.After)) { throw new IOException("MachineParentReadbackUnverified"); }
            journal.Append("Completed", evidence); return new(DateTimeOffset.UtcNow, restore ? WindowsTweaks.RestoreAction : WindowsTweaks.Action, "Completed", "HKLM đã đọc lại khớp; hiệu lực Windows chưa được chứng minh. " + receipt.Label);
        }
        catch (System.ComponentModel.Win32Exception error) when (error.NativeErrorCode == 1223) { journal.Append("Cancelled", evidence); return new(DateTimeOffset.UtcNow, WindowsTweaks.Action, "Cancelled", "Đã từ chối UAC; chưa chạy bộ ghi."); }
        catch (Exception error) when (error is not OutOfMemoryException) { journal.Append("RecoveryRequired", evidence); throw new IOException("MachineHelperUnverified", error); }
    }
    internal static async Task<int> HelperAsync(string[] args)
    {
        if (args is not ["--machine-tweak-helper", var nonce, var pidText, var ticksText] || !Guid.TryParseExact(nonce, "N", out var id) || !int.TryParse(pidText, out var pid) || !long.TryParse(ticksText, out var ticks)) { return 2; }
        using var user = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator)) { return 3; }
        WindowsRepair.AssertInstalled(Environment.ProcessPath!);
        using var parent = System.Diagnostics.Process.GetProcessById(pid); using var self = System.Diagnostics.Process.GetCurrentProcess();
        if (parent.StartTime.ToUniversalTime().Ticks != ticks || parent.SessionId != self.SessionId || !string.Equals(parent.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) { return 4; }
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var pipe = new System.IO.Pipes.NamedPipeClientStream(".", "Nexalyt-Tweak-" + id.ToString("N"), System.IO.Pipes.PipeDirection.InOut, System.IO.Pipes.PipeOptions.Asynchronous);
        await pipe.ConnectAsync(10000, timeout.Token);
        if (!RegistryMaintenanceHelper.GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var server) || server != (uint)pid) { return 5; }
        var request = JsonSerializer.Deserialize<Request>(await RegistryMaintenanceHelper.ReadAsync(pipe, timeout.Token)) ?? throw new IOException("MachineRequestInvalid");
        if (request.User != user.User?.Value) { return 6; }
        if (request.OwnedTrial) { return await OwnedMachineGpuTrial.HelperAsync(pipe, request, id, parent, timeout.Token); }
        WindowsTweaks.Validate(request.Receipt); var definition = WindowsTweaks.Definition(request.Receipt.Id);
        if (request.User != user.User?.Value || !definition.Machine) { return 6; }
        using var key = WindowsTweaks.Open(definition.Id, true);
        var expected = request.Restore ? request.Receipt.Before with { Exists = true, Value = request.Receipt.After } : request.Receipt.Before;
        var now = WindowsTweaks.ReadCore(key, definition.ValueName);
        if (now.Identity != expected.Identity || now.Exists != expected.Exists || now.Value != expected.Value) { return 7; }
        await RegistryMaintenanceHelper.WriteAsync(pipe, "PREPARED:" + StartupManager.Hash("NXTWEAK1:" + JsonSerializer.Serialize(request.Receipt)), timeout.Token);
        if (await RegistryMaintenanceHelper.ReadAsync(pipe, timeout.Token) != "COMMIT" || parent.HasExited) { return 8; }
        using var guard = WindowsTweaks.Open(definition.Id, false);
        WindowsTweaks.ChangeCore(key, definition.ValueName, request.Receipt, request.Restore);
        await RegistryMaintenanceHelper.WriteAsync(pipe, "VERIFIED", timeout.Token); return 0;
    }
}
