using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace Nexalyt.Desktop;

internal sealed record WindowsServicingState(bool RestartRequired, bool ActiveTask)
{
    internal bool Unreadable { get; init; }
    internal string? Worker { get; init; }

    // Component servicing does not own the current user's Store cache or the
    // read-only WMI query. Never infer this from a generic busy/unknown result.
    internal bool ComponentWorkerOnly => ActiveTask && !Unreadable && !RestartRequired &&
        (TiWorkerPresent || Worker is "MoUsoCoreWorker" or "dism" or "sfc");
    internal string HoldCode => Unreadable ? "Unknown" : RestartRequired ? "Reboot" :
        TiWorkerPresent ? "TiWorker" : Worker ?? "Busy";

    // An inaccessible registry or process provider cannot clear a servicing guard.
    // Distinguish it from a busy worker, so unrelated tasks do not wait five minutes.
    internal static WindowsServicingState Observe(Func<WindowsServicingState> read)
    {
        try { return read(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            System.Security.SecurityException or System.ComponentModel.Win32Exception or
            InvalidOperationException or NotSupportedException)
        { return new(false, true) { Unreadable = true }; }
    }

    // This observation only changes how long we wait. It never authorizes work.
    internal bool CoordinatorOnly => ActiveTask && !RestartRequired && !Unreadable && !TiWorkerPresent && Worker == "MoUsoCoreWorker";

    internal bool TiWorkerPresent { get; init; }
    // Only reported for one worker in the absence of other servicing signals.
    internal DateTime? SoleWorkerStartUtc { get; init; }
}

// Fixed in-app tasks reuse the authenticated WindowsRepair helper and its journal.
// No user-supplied commands, service stops, ResetBase or direct directory deletion.
internal static class WindowsCleanupTasks
{
    // Fixed Windows components only. No text, path, service or argument from the UI.
    private const string ScriptHeader = """
        $ErrorActionPreference='Stop'
        $ProgressPreference='SilentlyContinue'
        [Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
        $sys=[Environment]::SystemDirectory
        $env:PSModulePath=[IO.Path]::Combine($sys,'WindowsPowerShell\v1.0\Modules')
        """;
    private const string BootCheck = """
        $drive=[IO.Path]::GetPathRoot($sys).Substring(0,2)
        if($drive -notmatch '^[A-Z]:$'){throw 'Drive'}
        $v=Get-CimInstance -ClassName Win32_Volume -Filter "DriveLetter='$drive'" -OperationTimeoutSec 15
        if($null -eq $v -or $v.FileSystem -ne 'NTFS' -or $v.DriveType -ne 3 -or $null -eq $v.DirtyBitSet){throw 'Volume'}
        if(!$v.DirtyBitSet){'NX:NOT_NEEDED';exit 0}
        $boot=[Microsoft.Win32.Registry]::GetValue('HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Session Manager','BootExecute',$null)
        if(@($boot).Count -ne 1 -or @($boot)[0] -ne 'autocheck autochk *'){'NX:BLOCKED';exit 0}
        & ([IO.Path]::Combine($sys,'chkntfs.exe')) /c $drive | Out-Null
        if($LASTEXITCODE -ne 0){throw 'Schedule'}
        'NX:SCHEDULED'
        """;
    private const string UpdateRecovery = """
        $xpath="*[System[Provider[@Name='Microsoft-Windows-WindowsUpdateClient'] and (EventID=31 or EventID=20 or EventID=19 or EventID=41) and TimeCreated[timediff(@SystemTime) <= 604800000]]]"
        $query=[System.Diagnostics.Eventing.Reader.EventLogQuery]::new('System',[System.Diagnostics.Eventing.Reader.PathType]::LogName,$xpath)
        $query.ReverseDirection=$true
        $reader=[System.Diagnostics.Eventing.Reader.EventLogReader]::new($query)
        try{$event=$reader.ReadEvent([TimeSpan]::FromSeconds(3))}finally{$reader.Dispose()}
        if($null -eq $event -or ($event.Id -ne 31 -and $event.Id -ne 20) -or $null -eq $event.TimeCreated -or $event.TimeCreated -gt (Get-Date)){'NX:NOT_NEEDED';exit 0}
        $installError=$event.Id -eq 20
        $services=@(Get-Service -Name 'BITS','wuauserv')
        if($services.Count -ne 2 -or @($services | Where-Object {$_.StartType -eq 'Disabled' -or $_.Status -notin @('Running','Stopped')}).Count){'NX:BLOCKED';exit 0}
        $session=New-Object -ComObject Microsoft.Update.Session
        $installer=$session.CreateUpdateInstaller()
        if($installer.IsBusy -or $installer.RebootRequiredBeforeInstallation){'NX:BLOCKED';exit 0}
        foreach($service in $services){
            if($service.Status -eq 'Stopped'){
                $service.Start()
                $service.WaitForStatus('Running',[TimeSpan]::FromSeconds(20))
            }
        }
        if($installer.IsBusy -or $installer.RebootRequiredBeforeInstallation){'NX:BLOCKED';exit 0}
        if($installError){
            # Search only. An installation error is not evidence of a damaged download.
            $searcher=$session.CreateUpdateSearcher()
            $searcher.Online=$true
            $scan=$searcher.Search('IsInstalled=0 and IsHidden=0')
            if($scan.ResultCode -eq 2){'NX:INSTALL_CHECKED'}else{'NX:INSTALL_FAILED'}
            exit 0
        }
        $module=[IO.Path]::Combine($sys,'WindowsPowerShell\v1.0\Modules\DeliveryOptimization\DeliveryOptimization.psd1')
        Import-Module -Name $module -ErrorAction Stop
        $items=@(DeliveryOptimization\Get-DeliveryOptimizationStatus -ErrorAction Stop)
        if($installer.IsBusy -or $installer.RebootRequiredBeforeInstallation -or $items.Count -gt 5000 -or @($items | Where-Object { [string]$_.Status -notin @('Complete','Caching') }).Count){'NX:STARTED';exit 0}
        DeliveryOptimization\Delete-DeliveryOptimizationCache -Force -ErrorAction Stop
        $searcher=$session.CreateUpdateSearcher()
        $searcher.Online=$true
        $result=$searcher.Search('IsInstalled=0 and IsHidden=0')
        if($result.ResultCode -eq 2){'NX:RESCANNED'}else{'NX:CHECK_AGAIN'}
        """;
    internal static (string File, string[] Arguments) FixedScript(WindowsRepairTask task) =>
        (@"WindowsPowerShell\v1.0\powershell.exe", ["-NoLogo", "-NoProfile", "-NonInteractive", "-Command",
            ScriptHeader + "\n" + (task switch
            {
                WindowsRepairTask.ScheduleCheck => BootCheck,
                WindowsRepairTask.RecoverUpdate => UpdateRecovery,
                _ => throw new ArgumentOutOfRangeException(nameof(task))
            })]);

    internal static RepairResult InterpretFixed(WindowsRepairTask task, int code, string output)
    {
        if (code != 0) { return new("Failed", "Công cụ báo lỗi. Kiểm tra lại trước khi chạy tiếp.", code, false, ""); }
        return (task, output.Trim()) switch
        {
            (_, "NX:NOT_NEEDED") => new("NotNeeded", task == WindowsRepairTask.ScheduleCheck ? "Windows không đánh dấu ổ cần sửa." : "Không có lỗi tải hoặc cài đặt gần đây đủ điều kiện.", code, false, ""),
            (_, "NX:BLOCKED") => new("Blocked", "Windows đang bận hoặc điều kiện an toàn chưa đạt.", code, false, ""),
            (WindowsRepairTask.ScheduleCheck, "NX:SCHEDULED") => new("Partial", "Đã gửi yêu cầu kiểm tra khi khởi động. Xem Wininit sau khi khởi động lại.", code, true, ""),
            (WindowsRepairTask.RecoverUpdate, "NX:INSTALL_CHECKED") => new("Completed", "Đã quét lại Windows Update sau lỗi cài đặt. Chưa cài lại gói. Kiểm tra mã lỗi trong CBS.", code, false, ""),
            (WindowsRepairTask.RecoverUpdate, "NX:INSTALL_FAILED") => new("Failed", "Không quét lại được sau lỗi cài đặt. Xem nhật ký Windows Update.", code, false, ""),
            (WindowsRepairTask.RecoverUpdate, "NX:RESCANNED") => new("Partial", "Quét Windows Update thành công. Thử lại bản cập nhật từng lỗi.", code, false, ""),
            (WindowsRepairTask.RecoverUpdate, "NX:CHECK_AGAIN") => new("Partial", "Đã yêu cầu dọn cache. Quét lại Windows Update chưa thành công.", code, false, ""),
            (WindowsRepairTask.RecoverUpdate, "NX:STARTED") => new("Blocked", "Đã kiểm tra dịch vụ. Cache đang bận, chưa dọn.", code, false, ""),
            _ => new("Unverified", "Chưa xác minh được kết quả.", code, false, "")
        };
    }

    internal static bool IsTask(WindowsRepairTask task) => task is WindowsRepairTask.AnalyzeComponents or WindowsRepairTask.CleanComponents or WindowsRepairTask.AnalyzeDelivery or WindowsRepairTask.CleanDelivery;
    internal static string ModulePath => Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\Modules\DeliveryOptimization\DeliveryOptimization.psd1");
    internal static (string File, string[] Arguments) Command(WindowsRepairTask task) => task switch
    {
        WindowsRepairTask.AnalyzeComponents => ("Dism.exe", ["/Online", "/Cleanup-Image", "/AnalyzeComponentStore", "/English"]),
        WindowsRepairTask.CleanComponents => ("Dism.exe", ["/Online", "/Cleanup-Image", "/StartComponentCleanup", "/English"]),
        WindowsRepairTask.AnalyzeDelivery or WindowsRepairTask.CleanDelivery => (@"WindowsPowerShell\v1.0\powershell.exe", ["-NoLogo", "-NoProfile", "-NonInteractive", "-Command", DeliveryScript(task == WindowsRepairTask.CleanDelivery)]),
        _ => throw new ArgumentOutOfRangeException(nameof(task))
    };
    private static string DeliveryScript(bool clean) =>
        "$ErrorActionPreference='Stop'; [Console]::OutputEncoding=[Text.UTF8Encoding]::new($false); " +
        "$env:PSModulePath=[IO.Path]::Combine([Environment]::SystemDirectory,'WindowsPowerShell\\v1.0\\Modules'); " +
        "Import-Module -Name ([IO.Path]::Combine([Environment]::SystemDirectory,'WindowsPowerShell\\v1.0\\Modules\\DeliveryOptimization\\DeliveryOptimization.psd1')) -ErrorAction Stop; " +
        "$null=Get-Command DeliveryOptimization\\Delete-DeliveryOptimizationCache -ErrorAction Stop; " +
        "$items=@(DeliveryOptimization\\Get-DeliveryOptimizationStatus -ErrorAction Stop); " +
        "if($items.Count -gt 5000){throw 'DeliveryInventoryLimit'}; " +
        "if(@($items | Where-Object { [string]$_.Status -notin @('Complete','Caching') }).Count){Write-Output 'NEXALYT:BUSY'; exit 0}; " +
        (clean ? "DeliveryOptimization\\Delete-DeliveryOptimizationCache -Force -ErrorAction Stop; " +
            "$null=@(DeliveryOptimization\\Get-DeliveryOptimizationStatus -ErrorAction Stop); Write-Output 'NEXALYT:DELIVERY_COMMAND_COMPLETED';" :
            "Write-Output 'NEXALYT:DELIVERY_READY';");
    internal static RepairResult Interpret(WindowsRepairTask task, int code, string output)
    {
        _ = Command(task);
        var restart = code is 3010 or 1641;
        RepairResult Result(string state, string summary, string next) => new(state, summary, code, restart, output) { NextStep = next };
        if (code is not (0 or 3010 or 1641)) { return Result("Failed", "Tác vụ hệ thống chưa hoàn tất.", "Giữ mã lỗi và kết quả gốc. Không tự thử lại hoặc thay đổi bảo vệ Windows."); }
        if (output.Contains("NEXALYT:BUSY", StringComparison.Ordinal)) { return Result("Blocked", "Windows đang dùng nguồn cập nhật; chưa dọn.", "Đợi tác vụ hiện tại kết thúc rồi chủ động phân tích lại."); }
        if (task == WindowsRepairTask.AnalyzeComponents)
        {
            var matches = System.Text.RegularExpressions.Regex.Matches(output, @"(?im)^\s*Component Store Cleanup Recommended\s*:\s*(Yes|No)\s*$", System.Text.RegularExpressions.RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
            if (matches.Count == 1)
            {
                return matches[0].Groups[1].Value.Equals("Yes", StringComparison.OrdinalIgnoreCase)
                    ? Result("Ready", "Có thành phần thay thế đủ điều kiện dọn.", "Chưa rõ dung lượng thu hồi. Xem trước và xác nhận trước khi thực hiện.")
                    : Result("NotNeeded", "Windows không đề nghị dọn kho thành phần.", "Giữ nguyên. Không coi tổng dung lượng WinSxS là dung lượng rác.");
            }
        }
        if (task == WindowsRepairTask.AnalyzeDelivery && output.Contains("NEXALYT:DELIVERY_READY", StringComparison.Ordinal))
        { return Result("Ready", "Nguồn phân phối hỗ trợ tác vụ dọn cache không ghim.", "Chưa rõ số byte có thể thu hồi. Xem trước và xác nhận riêng."); }
        if (task == WindowsRepairTask.CleanDelivery && output.Contains("NEXALYT:DELIVERY_COMMAND_COMPLETED", StringComparison.Ordinal))
        { return Result("Partial", "Lệnh dọn cache không ghim đã hoàn tất; chưa xác minh số mục/byte đã xóa.", "Không coi mã thoát hoặc thay đổi dung lượng toàn ổ là bằng chứng xóa từng tệp. Không tự chạy lại."); }
        if (task == WindowsRepairTask.CleanComponents && output.Contains("The operation completed successfully.", StringComparison.OrdinalIgnoreCase))
        { return Result("Partial", "Windows báo tác vụ dọn thành phần hoàn tất; chưa xác minh số byte thu hồi.", "Xem kết quả gốc và trạng thái restart. Không tự chạy lại hoặc hứa hoàn tác."); }
        return Result("Unverified", "Chưa diễn giải được kết quả; chưa cho phép bước dọn tiếp theo.", "Giữ output gốc. Không suy ra đủ điều kiện từ mã thoát 0 hoặc dữ liệu thiếu.");
    }
    internal static void VerifySource(WindowsRepairTask task)
    {
        if (task is WindowsRepairTask.AnalyzeDelivery or WindowsRepairTask.CleanDelivery)
        {
            var directory = Path.GetDirectoryName(ModulePath)!;
            var pending = new Queue<(string Path, int Depth)>(); pending.Enqueue((directory, 0)); var entries = 0;
            while (pending.TryDequeue(out var current))
            {
                WindowsRepair.ProtectedPath(current.Path, true);
                foreach (var path in Directory.EnumerateFileSystemEntries(current.Path))
                {
                    if (++entries > 256) { throw new IOException("DeliveryModuleLayoutLimit"); }
                    var attributes = File.GetAttributes(path);
                    if ((attributes & FileAttributes.ReparsePoint) != 0) { throw new IOException("DeliveryModuleLayoutRejected"); }
                    var folder = (attributes & FileAttributes.Directory) != 0; WindowsRepair.ProtectedPath(path, folder);
                    if (folder) { if (current.Depth >= 3) { throw new IOException("DeliveryModuleDepthLimit"); } pending.Enqueue((path, current.Depth + 1)); }
                }
            }
            WindowsRepair.ProtectedPath(directory, true);
        }
    }
    internal static bool ServicingPending() => ReadServicingState() is { RestartRequired: true } or { ActiveTask: true };
    internal static WindowsServicingState ReadServicingState()
    {
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var reboot = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
        using var update = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
        if (reboot is not null || update is not null) { return new(true, false); }
        // The installer process can remain resident long after its execute sequence.
        // Never acquire or create the system mutex. An inaccessible marker is a busy signal.
        using var installation = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Installer\InProgress");
        if (installation is not null) { return new(false, true) { Worker = "MSI" }; }
        try
        {
            if (Mutex.TryOpenExisting(@"Global\_MSIExecute", out var executing))
            { executing.Dispose(); return new(false, true) { Worker = "MSI" }; }
        }
        catch (UnauthorizedAccessException) { return new(false, true) { Unreadable = true }; }
        foreach (var name in new[] { "dism", "sfc", "TiWorker", "MoUsoCoreWorker" })
        {
            var processes = Process.GetProcessesByName(name);
            try
            {
                if (processes.Length == 0) { continue; }
                if (name != "TiWorker") { return new(false, true) { Worker = name }; }
                DateTime? started = null;
                if (processes.Length == 1)
                {
                    try { started = processes[0].StartTime.ToUniversalTime(); }
                    catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
                }
                return new(false, true) { TiWorkerPresent = true, SoleWorkerStartUtc = started };
            }
            finally { foreach (var process in processes) { process.Dispose(); } }
        }
        return new(false, false);
    }
    internal static async Task<RepairResult> RunHelperAsync(WindowsRepairTask task, Func<string, Task> progress)
    {
        VerifySource(task);
        if (ServicingPending()) { return new("Blocked", "Có cập nhật/cài đặt hoặc restart đang chờ; chưa thực hiện tác vụ.", 0, false, "") { NextStep = "Hoàn tất công việc Windows rồi chủ động phân tích lại." }; }
        if (task is WindowsRepairTask.CleanComponents or WindowsRepairTask.CleanDelivery)
        {
            var analysis = task == WindowsRepairTask.CleanComponents ? WindowsRepairTask.AnalyzeComponents : WindowsRepairTask.AnalyzeDelivery;
            var check = await WindowsRepair.RunFixedToolAsync(analysis, progress);
            if (!CanCleanAfter(check)) { return check with { Summary = "Không thực hiện dọn: " + check.Summary }; }
            if (ServicingPending()) { return new("Blocked", "Trạng thái Windows đã đổi; không dọn.", 0, false, ""); }
        }
        return await WindowsRepair.RunFixedToolAsync(task, progress);
    }
    internal static bool CanCleanAfter(RepairResult check) => check.State == "Ready" && !check.Restart;
}
