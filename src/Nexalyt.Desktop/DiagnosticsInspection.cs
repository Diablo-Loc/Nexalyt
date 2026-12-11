using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
namespace Nexalyt.Desktop;

// Fixed ordinary-user CIM read in an isolated, owned Windows PowerShell process.
// No inventory text becomes a command. No credentials, network probe or setting writes.
internal static class DiagnosticsInspection
{
    private static readonly JsonSerializerOptions JsonOptions = new() { MaxDepth = 8, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    internal const string Script = """
        $ErrorActionPreference='Stop';$ProgressPreference='SilentlyContinue';$WarningPreference='SilentlyContinue'
        $PSModuleAutoLoadingPreference='None'
        [Console]::OutputEncoding=[Text.UTF8Encoding]::new($false)
        Import-Module ([IO.Path]::Combine($PSHOME,'Modules\Microsoft.PowerShell.Utility\Microsoft.PowerShell.Utility.psd1'))
        Import-Module ([IO.Path]::Combine($PSHOME,'Modules\CimCmdlets\CimCmdlets.psd1'))
        $rows=[Collections.Generic.List[object]]::new()
        function Add($group,$title,$state,$evidence,$next,$source) {
          $rows.Add([ordered]@{Group=$group;Title=$title;State=$state;Evidence=([string]$evidence).Substring(0,[Math]::Min(([string]$evidence).Length,3800));Confidence='Nguồn Windows báo trạng thái; chưa xác nhận nguyên nhân';NextStep=$next;Verify='So cùng thiết bị/tác vụ và mốc thời gian ở lượt sau; không tự đổi cấu hình.';At=[DateTimeOffset]::UtcNow.ToString('o');Source=$source})
        }
        try {
          $devices=@(Get-CimInstance -ClassName Win32_PnPEntity -Filter 'ConfigManagerErrorCode <> 0' -Property Name,ConfigManagerErrorCode -OperationTimeoutSec 3 | Select-Object -First 129)
          if($devices.Count-eq0){Add 'Thiết bị' 'Device Manager không báo mã lỗi hiện tại' 'Observed' 'Các thiết bị truy cập được có ConfigManagerErrorCode=0. Không kiểm tra hoạt động điện/hardware.' 'Nếu vẫn có triệu chứng, đo đúng lúc xảy ra và đối chiếu log.' 'Win32_PnPEntity'}
          foreach($d in $devices|Select-Object -First 128){$name=([string]$d.Name)-replace '[\r\n\t]',' ';if($name.Length-gt128){$name=$name.Substring(0,128)};$code=[uint32]$d.ConfigManagerErrorCode;Add 'Thiết bị' $name $(if($code-in22,24,45){'Observed'}else{'Attention'}) ('Configuration Manager code '+$code+'. Disabled/not-present không tự đồng nghĩa phần cứng hỏng.') 'Đối chiếu thiết bị bạn đang dùng và lỗi mới; chưa tự cài/gỡ driver.' 'Win32_PnPEntity'}
          if($devices.Count-gt128){Add 'Thiết bị' 'Danh sách thiết bị bị giới hạn' 'Partial' 'Giữ tối đa128 thiết bị có mã khác0.' 'Thu hẹp theo thiết bị khi điều tra.' 'CIM bound'}
        }catch{Add 'Thiết bị' 'Chưa đọc đủ trạng thái thiết bị' 'Unavailable' 'Windows từ chối, nguồn không có hoặc quá thời gian; không nâng quyền tự động.' 'Dùng log và Hardware Monitor đang có.' 'Win32_PnPEntity'}
        try {
          $records=@(Get-CimInstance -ClassName Win32_ReliabilityRecords -Filter "TimeGenerated >= '$([DateTime]::UtcNow.AddDays(-7).ToString('yyyyMMddHHmmss.000000+000'))'" -Property SourceName,EventIdentifier,TimeGenerated,ProductName -OperationTimeoutSec 3 | Select-Object -First 129)
          Add 'Độ ổn định' 'Hồ sơ Reliability trong 7 ngày' $(if($records.Count-gt128){'Partial'}else{'Observed'}) ($records.Count.ToString()+' bản ghi đã đọc (tối đa128 chi tiết). Có thể trùng Event Log; không cộng thành sự cố độc lập.') 'Đối chiếu mốc crash/treo và cùng ứng dụng trong nhật ký.' 'Win32_ReliabilityRecords'
          foreach($e in $records|Select-Object -First 48){$n=([string]$e.ProductName)-replace '[\\/:\r\n\t]',' ';if($n.Length-gt128){$n=$n.Substring(0,128)};Add 'Độ ổn định' $n 'Observed' ('ID '+$e.EventIdentifier+'; nguồn '+$e.SourceName+'; thời điểm '+$e.TimeGenerated) 'Đối chiếu với báo cáo crash cùng thời điểm; không suy nguyên nhân từ ProductName.' 'Windows Reliability'}
        }catch{Add 'Độ ổn định' 'Reliability chưa truy cập được' 'Unavailable' 'Không suy Windows không có sự cố khi nguồn này không có dữ liệu.' 'Dùng nhật ký System/Application.' 'Win32_ReliabilityRecords'}
        try {
          $os=Get-CimInstance Win32_OperatingSystem -Property LastBootUpTime,FreePhysicalMemory,TotalVisibleMemorySize -OperationTimeoutSec 3
          Add 'RAM & khởi động' 'Bộ nhớ khả dụng và lần boot' 'Observed' ('RAM khả dụng '+$os.FreePhysicalMemory+' KiB / '+$os.TotalVisibleMemorySize+' KiB; boot '+$os.LastBootUpTime+'. Không là bài kiểm tra lỗi RAM.') 'So lúc có triệu chứng và dùng kiểm tra RAM chủ động nếu cần.' 'Win32_OperatingSystem'
        }catch{Add 'RAM & khởi động' 'Chưa đọc được snapshot Windows' 'Unavailable' 'Nguồn chưa hoàn tất.' 'Giữ số đo Live đang có.' 'Win32_OperatingSystem'}
        try {
          $disks=@(Get-CimInstance -Namespace root\wmi -ClassName MSStorageDriver_FailurePredictStatus -Property PredictFailure -OperationTimeoutSec 3 | Select-Object -First 32)
          if($disks.Count){Add 'Lưu trữ' 'Dự báo lỗi do driver báo' $(if(@($disks|Where-Object PredictFailure).Count){'Attention'}else{'Observed'}) ($disks.Count.ToString()+' đối tượng; cờ PredictFailure='+@($disks|Where-Object PredictFailure).Count+'. Không ánh xạ chắc chắn từng ổ hoặc thay thế NVMe health.') 'Xem đúng ổ và nguồn sức khỏe trong Hardware Monitor; ưu tiên sao lưu khi có cảnh báo.' 'MSStorageDriver_FailurePredictStatus'}else{throw 'not exposed'}
        }catch{Add 'Lưu trữ' 'Driver không cung cấp dự báo SMART tại nguồn này' 'Unavailable' 'Không phải kết luận ổ tốt/xấu. Nexalyt vẫn giữ Windows/NVMe health đã thu.' 'Xem Hardware Monitor; không đọc raw disk hoặc thử sửa.' 'Windows storage provider'}
        try {
          $adapters=@([Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces()|Where-Object{$_.OperationalStatus-eq'Up'-and$_.NetworkInterfaceType-ne'Loopback'}|Select-Object -First 8)
          $previous=@{};foreach($n in $adapters){$v=$n.GetIPStatistics();$previous[$n.Id]=@([long]$v.IncomingPacketsWithErrors,[long]$v.OutgoingPacketsWithErrors,[long]$v.IncomingPacketsDiscarded,[long]$v.OutgoingPacketsDiscarded)}
          Start-Sleep -Milliseconds 1000
          foreach($n in $adapters){$v=$n.GetIPStatistics();$a=$previous[$n.Id];$diff=([long]$v.IncomingPacketsWithErrors-$a[0])+([long]$v.OutgoingPacketsWithErrors-$a[1])+([long]$v.IncomingPacketsDiscarded-$a[2])+([long]$v.OutgoingPacketsDiscarded-$a[3]);Add 'Mạng' ('Adapter '+$n.NetworkInterfaceType) $(if($diff-gt0){'Attention'}else{'Observed'}) ('Trong1giây: thay đổi lỗi/bỏ gói '+$diff+'. Không gửi ping, DNS hoặc đọc IP/MAC. Counter reset/packet loss ngoài máy chưa được loại trừ.') 'Đối chiếu cùng ứng dụng và tải mạng; số0 không chứng minh Internet ổn định.' '.NET NetworkInterface local counters'}
        }catch{Add 'Mạng' 'Chưa đọc được bộ đếm mạng cục bộ' 'Unavailable' 'Không có phép đo RTT/DNS hoặc kết luận kết nối bên ngoài.' 'Xem sự kiện DNS và tác vụ thực tế.' '.NET NetworkInterface'}
        @($rows)|ConvertTo-Json -Depth 4 -Compress
        """;
    internal static async Task<DiagnosticCheck[]> RunAsync(CancellationToken token)
    {
        var exe = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        WindowsRepair.ProtectedPath(exe, false);
        if ((File.GetAttributes(exe) & FileAttributes.ReparsePoint) != 0) { throw new IOException("InspectionToolRedirected"); }
        using var held = File.Open(exe, FileMode.Open, FileAccess.Read, FileShare.Read);
        var start = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = Environment.SystemDirectory };
        foreach (var arg in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(Script)) }) { start.ArgumentList.Add(arg); }
        using var child = Process.Start(start) ?? throw new IOException("InspectionStartFailed");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(20));
        var output = ReadBoundedAsync(child.StandardOutput, 256 * 1024, deadline.Token);
        var errors = ReadBoundedAsync(child.StandardError, 16 * 1024, deadline.Token);
        try
        {
            using var self = Process.GetCurrentProcess(); var last = Stopwatch.GetTimestamp(); var cpu = child.TotalProcessorTime + self.TotalProcessorTime; var high = 0;
            while (!child.HasExited)
            {
                await Task.WhenAny(child.WaitForExitAsync(deadline.Token), Task.Delay(500, deadline.Token)); deadline.Token.ThrowIfCancellationRequested();
                if (child.HasExited) { break; } child.Refresh(); self.Refresh();
                var now = Stopwatch.GetTimestamp(); var next = child.TotalProcessorTime + self.TotalProcessorTime;
                var usage = (next - cpu).TotalMilliseconds / Stopwatch.GetElapsedTime(last, now).TotalMilliseconds / Environment.ProcessorCount * 100;
                high = usage > 2 ? high + 1 : 0; last = now; cpu = next;
                if (high >= 3 || child.PrivateMemorySize64 > 192L * 1024 * 1024 || child.PrivateMemorySize64 + self.PrivateMemorySize64 > 350L * 1024 * 1024 || output.IsFaulted || errors.IsFaulted)
                { deadline.Cancel(); throw new IOException("Kiểm kê dừng vì ngân sách tài nguyên hoặc nguồn trả dữ liệu không hợp lệ."); }
            }
            var json = await output; _ = await errors;
            if (child.ExitCode != 0) { throw new IOException("InspectionFailed"); }
            var rows = JsonSerializer.Deserialize<DiagnosticCheck[]>(json, JsonOptions) ?? throw new InvalidDataException("InspectionEmpty");
            DiagnosticsReports.Validate(new(1, DateTimeOffset.UtcNow, null, null, rows, [], "Windows inspection")); return rows;
        }
        finally
        {
            // Only this held read-only child; never terminate servicing, a shared
            // WMI provider, UI, other processes or a process tree.
            if (!child.HasExited) { child.Kill(); await child.WaitForExitAsync(CancellationToken.None); }
            try { await Task.WhenAll(output, errors); } catch (Exception e) when (e is IOException or OperationCanceledException or InvalidDataException) { }
        }
    }
    private static async Task<string> ReadBoundedAsync(StreamReader reader, int limit, CancellationToken token)
    {
        var text = new StringBuilder(); var block = new char[1024];
        while (await reader.ReadAsync(block, token) is var count && count > 0)
        { if (text.Length + count > limit) { throw new InvalidDataException("InspectionOutputLimit"); } text.Append(block, 0, count); }
        return text.ToString();
    }
}
