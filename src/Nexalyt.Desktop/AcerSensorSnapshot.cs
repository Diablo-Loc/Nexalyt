using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nexalyt.Desktop;

// Explicit, one-shot Acer read. The elevated process runs only the fixed in-assembly command.
internal static class AcerSensorSnapshot
{
    private const string ShellDigest = "3247BCFD60F6DD25F34CB74B5889AB10EF1B3EC72B4D4B3D95B5B25B534560B8";
    private const int MaximumBytes = 1024;
    private static readonly JsonSerializerOptions Json = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 4,
    };

    internal sealed record Row(string Kind, string? Status, int? Value);
    internal sealed record Reply(string Status, Row[] Rows, string? PchStatus = null, uint[]? PchRaw = null);
    internal sealed record Snapshot(DateTimeOffset Captured, int? ExternalTemperature, int? CpuFan, int? GpuFan,
        int? PchTemperature, string PchStatus);

    internal static Snapshot Read(CancellationToken token)
    {
        using var user = WindowsIdentity.GetCurrent();
        var sid = user.User?.Value ?? throw new IOException("AcerUserUnavailable");
        if (new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator))
        { throw new IOException("AcerRequiresStandardParent"); }
        var exe = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        for (string? part = exe; part is not null; part = Path.GetDirectoryName(part))
        {
            if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0) { throw new IOException("AcerShellPathInvalid"); }
        }
        using var lease = File.Open(exe, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (lease.Length is < 1 or > 2 * 1024 * 1024 || !CryptographicOperations.FixedTimeEquals(
                SHA256.HashData(lease), Convert.FromHexString(ShellDigest)))
        { throw new IOException("AcerShellDigestChanged"); }

        var channel = "Nexalyt-Acer-" + Guid.NewGuid().ToString("N");
        using var pipe = new NamedPipeServerStream(channel, PipeDirection.In, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var uiDirectory = Path.GetDirectoryName(typeof(AcerSensorSnapshot).Assembly.Location)
            ?? throw new IOException("AcerPackagePathUnavailable");
        var pchRoot = Path.GetFullPath(Path.Combine(uiDirectory, "..", "pch"));
        var pchPath = Convert.ToBase64String(Encoding.Unicode.GetBytes(pchRoot));
        var payload = ReadOnlyCommand.Replace("__SID__", sid, StringComparison.Ordinal)
            .Replace("__PCH_PATH__", pchPath, StringComparison.Ordinal)
            .Replace("__CHANNEL__", channel, StringComparison.Ordinal);
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(payload));
        var start = new ProcessStartInfo(exe)
        {
            Arguments = "-NoProfile -NonInteractive -EncodedCommand " + encoded,
            WorkingDirectory = Environment.SystemDirectory,
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        token.ThrowIfCancellationRequested();
        using var child = Process.Start(start) ?? throw new IOException("AcerHelperStartFailed");
        Snapshot? result = null;
        Exception? failure = null;
        bool exited;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(16));
            pipe.WaitForConnectionAsync(timeout.Token).GetAwaiter().GetResult();
            if (!IntelCpuLiveSession.IsOwnedPipePeer(pipe, child.Id)) { throw new IOException("AcerPeerMismatch"); }
            var bytes = new byte[MaximumBytes];
            int count = 0;
            while (count < bytes.Length)
            {
                var read = pipe.ReadAsync(bytes.AsMemory(count), timeout.Token).AsTask().GetAwaiter().GetResult();
                if (read == 0) { throw new IOException("AcerReplyIncomplete"); }
                var newline = bytes.AsSpan(count, read).IndexOf((byte)'\n');
                if (newline >= 0)
                {
                    if (newline != read - 1) { throw new IOException("AcerReplyTrailingData"); }
                    count += newline;
                    break;
                }
                count += read;
            }
            if (count == bytes.Length) { throw new IOException("AcerReplyTooLarge"); }
            var reply = JsonSerializer.Deserialize<Reply>(bytes.AsSpan(0, count), Json)
                ?? throw new IOException("AcerReplyMissing");
            result = Validate(reply);
        }
        catch (Exception error) when (error is not OutOfMemoryException) { failure = error; }
        finally
        {
            pipe.Dispose();
            exited = child.WaitForExit(3_000);
        }
        if (!exited) { throw new IOException("AcerHelperExitUnconfirmed"); }
        if (failure is not null) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure); }
        if (child.ExitCode != 0) { throw new IOException("AcerHelperFailed"); }
        token.ThrowIfCancellationRequested();
        return result!;
    }

    internal static Snapshot Validate(Reply reply)
    {
        if (reply.Status != "Complete" || reply.Rows is not { Length: 4 } ||
            reply.Rows[0] is not { Kind: "Capabilities", Status: null, Value: >= 0 and <= 65535 })
        { throw new IOException("AcerReplyRejected"); }
        var mask = reply.Rows[0].Value!.Value;
        var pchTemperature = reply.PchStatus == "Read" ? DecodePch(reply.PchRaw) : null;
        var pchStatus = pchTemperature.HasValue ? "Measured" : reply.PchStatus switch
        {
            "Missing" or "Unverified" or "Unavailable" => reply.PchStatus,
            _ => "Invalid",
        };
        return new(DateTimeOffset.UtcNow, Read(1, "ExternalTemperature2", 3, 1, 150), Read(2, "CpuFan", 2, 0, 50_000),
            Read(3, "GpuFan", 6, 0, 50_000), pchTemperature, pchStatus);

        int? Read(int index, string kind, int id, int min, int max)
        {
            var row = reply.Rows[index];
            var supported = (mask & (1 << (id - 1))) != 0;
            if (row?.Kind == kind)
            {
                if (supported && row.Status == "Measured" && row.Value is { } value && value >= min && value <= max) { return value; }
                if (!supported && row.Status == "Unsupported" && row.Value is null) { return null; }
            }
            throw new IOException("AcerReadingRejected");
        }
    }

    private static int? DecodePch(uint[]? samples)
    {
        if (samples is not { Length: 3 }) { return null; }
        int latest = 0;
        foreach (var raw in samples)
        {
            if (raw == uint.MaxValue || (raw & 0x200) == 0) { return null; }
            var value = (int)(raw & 0x1FF);
            if (value >= 0x100) { value -= 0x200; }
            if (value is < -10 or > 127) { return null; }
            latest = value;
        }
        return latest;
    }

    private const string ReadOnlyCommand = """
        $ErrorActionPreference='Stop'
        $identity=[Security.Principal.WindowsIdentity]::GetCurrent()
        if (-not [Environment]::Is64BitProcess -or $identity.User.Value -ne '__SID__' -or
            -not [Security.Principal.WindowsPrincipal]::new($identity).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {exit 26}
        $work=@"
        `$ErrorActionPreference='Stop'
        `$model=Get-CimInstance Win32_ComputerSystem -OperationTimeoutSec 2
        if (`$model.Manufacturer -notlike 'Acer*' -or `$model.Model -notmatch '(^| )PHN16-71`$') {throw 'Acer model mismatch'}
        `$class=Get-CimClass -Namespace root/wmi -ClassName AcerGamingFunction -OperationTimeoutSec 2
        `$method=`$class.CimClassMethods['GetGamingSysInfo']
        if ([guid]`$class.CimClassQualifiers['guid'].Value -ne [guid]'7A4DDFE7-5B5D-40B4-8595-4408E0CC7F56' -or
            `$method.Qualifiers['WmiMethodId'].Value -ne 5 -or
            `$method.Parameters['gmInput'].CimType -ne 'UInt32' -or `$method.Parameters['gmOutput'].CimType -ne 'UInt64') {throw 'Acer protocol mismatch'}
        Add-Type -AssemblyName System.Management
        `$scope=[System.Management.ManagementScope]::new('root\wmi')
        `$scope.Connect()
        `$lookup=[System.Management.ObjectQuery]::new('SELECT * FROM AcerGamingFunction WHERE Active = TRUE')
        `$search=[System.Management.ManagementObjectSearcher]::new(`$scope,`$lookup)
        `$search.Options.Timeout=[TimeSpan]::FromSeconds(2)
        try {
            `$matches=`$search.Get()
            `$only=@(`$matches | Select-Object -First 2)
            if (`$only.Count -ne 1) {throw 'Expected one active Acer instance'}
            `$device=`$only[0]
            `$options=[System.Management.InvokeMethodOptions]::new()
            `$options.Timeout=[TimeSpan]::FromSeconds(2)
            function Read-Acer([uint32]`$selector) {
                `$argsWmi=`$device.GetMethodParameters('GetGamingSysInfo')
                try {
                    if (`$argsWmi.Properties['gmInput'].Type -ne [System.Management.CimType]::UInt32) {throw 'WMI input type mismatch'}
                    `$argsWmi['gmInput']=`$selector
                    `$response=`$device.InvokeMethod('GetGamingSysInfo',`$argsWmi,`$options)
                    try {
                        `$prop=`$response.Properties['gmOutput']
                        if (`$null -eq `$prop -or `$prop.Type -ne [System.Management.CimType]::UInt64 -or `$null -eq `$prop.Value) {throw 'WMI output type mismatch'}
                        [uint64]`$prop.Value
                    } finally {if (`$response) {`$response.Dispose()}}
                } finally {`$argsWmi.Dispose()}
            }
        `$cap=Read-Acer 0
        if ((`$cap -band 255) -ne 0) {throw 'Capabilities command returned failure'}
        `$mask=(`$cap -shr 24) -band 65535
        [pscustomobject]@{Kind='Capabilities';Value=`$mask}
        foreach (`$entry in @(@{Id=3;Name='ExternalTemperature2';Max=150},@{Id=2;Name='CpuFan';Max=50000},@{Id=6;Name='GpuFan';Max=50000})) {
            if ((`$mask -band (1 -shl (`$entry.Id - 1))) -eq 0) {
                [pscustomobject]@{Kind=`$entry.Name;Status='Unsupported';Value=`$null}
                continue
            }
            `$raw=Read-Acer ([uint32](1 -bor (`$entry.Id -shl 8)))
            if ((`$raw -band 255) -ne 0) {
                [pscustomobject]@{Kind=`$entry.Name;Status='FirmwareError';Value=`$null}
                break
            }
            `$n=(`$raw -shr 8) -band 65535
            `$ok=`$n -le `$entry.Max -and (`$entry.Id -ne 3 -or `$n -gt 0)
            [pscustomobject]@{Kind=`$entry.Name;Status=`$(if (`$ok) {'Measured'} else {'Invalid'});Value=`$(if (`$ok) {`$n} else {`$null})}
        }
        } finally {if (`$matches) {`$matches.Dispose()}; `$search.Dispose()}
        function Hold-Pinned([string]`$path, [string]`$digest, [int]`$limit) {
            for (`$part=`$path; `$part; `$part=[IO.Path]::GetDirectoryName(`$part)) {
                if (([IO.File]::GetAttributes(`$part) -band [IO.FileAttributes]::ReparsePoint) -ne 0) {throw 'Reparse point'}
            }
            `$handle=[IO.File]::Open(`$path,'Open','Read','Read')
            `$sha=[Security.Cryptography.SHA256]::Create()
            try {
                if (`$handle.Length -lt 1 -or `$handle.Length -gt `$limit -or
                    [BitConverter]::ToString(`$sha.ComputeHash(`$handle)).Replace('-','') -cne `$digest) {throw 'Pinned file mismatch'}
                `$handle.Position=0
                `$handle
            } catch {`$handle.Dispose(); throw} finally {`$sha.Dispose()}
        }
        function Read-Pch {
            `$root=[Text.Encoding]::Unicode.GetString([Convert]::FromBase64String('__PCH_PATH__'))
            `$assembly=Join-Path `$root 'PchTrial.dll'
            `$module=Join-Path `$root 'IntelPCHThermal.bin'
            if (-not [IO.File]::Exists(`$assembly) -or -not [IO.File]::Exists(`$module)) {return @{PchStatus='Missing';PchRaw=`$null}}
            `$driverRoot='C:\Windows\System32\DriverStore\FileRepository\pawnio.inf_amd64_a72a2f969b8b7496'
            `$held=[Collections.Generic.List[IO.FileStream]]::new()
            try {
                `$held.Add((Hold-Pinned `$assembly '41B90981B985E35A4B1A7D1CBFBB0642B072305CBD814F5F3139E4229CA946E9' 5120))
                `$held.Add((Hold-Pinned `$module '478500AE78AEBEF3AE7A0B5FE4848D2D5737E8F7C5D51200C284A61C21D7865D' 13380))
                `$held.Add((Hold-Pinned (Join-Path `$driverRoot 'PawnIO.sys') 'FCA6E7D58B0CF38DBB913A2B9E532F48629145D395F454B16A9F58E97B8D3940' 4MB))
                `$held.Add((Hold-Pinned (Join-Path `$driverRoot 'PawnIO.cat') 'A37D46840280EFEC92063D3A21014C803939E599B4C0DA4A4D063B79EECA9446' 1MB))
                `$held.Add((Hold-Pinned 'C:\Program Files\PawnIO\PawnIOLib.dll' 'D71F62627D66983BB9F5B1C269F27BCD8C1B8A46E794377A6330F84C198F4443' 1MB))
                `$svc=Get-CimInstance Win32_SystemDriver -Filter "Name='PawnIO'" -OperationTimeoutSec 2
                if (`$svc.State -ne 'Running' -or `$svc.PathName -ine (Join-Path `$driverRoot 'PawnIO.sys')) {return @{PchStatus='Unavailable';PchRaw=`$null}}
                `$devices=@(Get-PnpDevice -PresentOnly -Class System | Where-Object InstanceId -Like 'PCI\VEN_8086&DEV_7A0C&SUBSYS_170F1025&REV_11*' | Select-Object -First 2)
                if (`$devices.Count -ne 1 -or (Get-PnpDeviceProperty -InstanceId `$devices[0].InstanceId -KeyName DEVPKEY_Device_LocationPaths).Data -notcontains 'PCIROOT(0)#PCI(1F00)') {
                    return @{PchStatus='Unverified';PchRaw=`$null}
                }
                [void][Reflection.Assembly]::Load([IO.File]::ReadAllBytes(`$assembly))
                `$response=[PchTrial]::Read([IO.File]::ReadAllBytes(`$module))
                if (`$response -cnotmatch '^Identity=8086:7A0C@00:1F\.0;Route=2;Raw=0x([0-9A-F]{8});Raw=0x([0-9A-F]{8});Raw=0x([0-9A-F]{8});Close=0x00000000`$') {
                    return @{PchStatus='Unavailable';PchRaw=`$null}
                }
                @{PchStatus='Read';PchRaw=@([Convert]::ToUInt32(`$Matches[1],16),[Convert]::ToUInt32(`$Matches[2],16),[Convert]::ToUInt32(`$Matches[3],16))}
            } catch { @{PchStatus='Unverified';PchRaw=`$null} }
            finally {foreach (`$handle in `$held) {`$handle.Dispose()}}
        }
        Read-Pch
        "@
        $client=[IO.Pipes.NamedPipeClientStream]::new('.','__CHANNEL__',[IO.Pipes.PipeDirection]::Out)
        $client.Connect(1500)
        $writer=[IO.StreamWriter]::new($client)
        $writer.AutoFlush=$true
        $ps=[PowerShell]::Create()
        $null=$ps.AddScript($work)
        $pending=$ps.BeginInvoke()
        if (-not $pending.AsyncWaitHandle.WaitOne(12000)) {
            $writer.WriteLine('{"Status":"Deadline","Rows":[]}')
            [Environment]::Exit(22)
        }
        try {
            $result=@($ps.EndInvoke($pending))
            $pch=$result[-1]
            $rows=@($result | Select-Object -First 4 Kind,Status,Value)
            $writer.WriteLine(([ordered]@{Status='Complete';Rows=$rows;PchStatus=$pch.PchStatus;PchRaw=$pch.PchRaw} | ConvertTo-Json -Compress -Depth 3))
        } catch {
            $writer.WriteLine('{"Status":"Failed","Rows":[]}')
            exit 1
        } finally {
            $ps.Dispose()
            $writer.Dispose()
            $client.Dispose()
        }
        """;
}

