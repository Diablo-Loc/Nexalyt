using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;

namespace Nexalyt.Desktop;

// The elevated loader executes only the immutable source hash baked into its
// command. It reads bytes from a private pipe, never from a mutable script path.
internal static class WinUtilLaunchTransport
{
    internal const int MaximumBytes = 2 * 1024 * 1024;

    internal static byte[] ReadPayload(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length is <= 0 or > MaximumBytes) { throw new IOException("WinUtil payload size is invalid."); }
        var bytes = new byte[(int)file.Length];
        file.ReadExactly(bytes);
        if (Convert.ToHexString(SHA256.HashData(bytes)) != WinUtilEmbeddedView.ScriptHash) { throw new IOException("WinUtil payload changed."); }
        return bytes;
    }

    internal static string Loader(string pipeName, string digest, nint handle, int parentId, long parentTicks, int section)
    {
        if (!Guid.TryParseExact(pipeName, "N", out _) || digest.Length != 64 || !digest.All(char.IsAsciiHexDigit) ||
            handle == 0 || parentId <= 0 || parentTicks <= 0 || section is < 0 or > 5)
        { throw new ArgumentException("Invalid WinUtil launch identity."); }
        return $$"""
            $ErrorActionPreference='Stop'
            $parent=[Diagnostics.Process]::GetProcessById({{parentId.ToString(CultureInfo.InvariantCulture)}})
            try {
                if($parent.StartTime.ToUniversalTime().Ticks -ne {{parentTicks.ToString(CultureInfo.InvariantCulture)}} -or
                   $parent.SessionId -ne [Diagnostics.Process]::GetCurrentProcess().SessionId){throw 'Nexalyt launch identity changed.'}
            } finally {$parent.Dispose()}
            $pipe=[IO.Pipes.NamedPipeClientStream]::new('.','Nexalyt-WinUtil-{{pipeName}}',[IO.Pipes.PipeDirection]::In)
            try {
                $pipe.Connect(30000)
                $reader=[IO.BinaryReader]::new($pipe)
                $length=$reader.ReadInt32()
                if($length -le 0 -or $length -gt 2097152){throw 'WinUtil payload size is invalid.'}
                $bytes=$reader.ReadBytes($length)
                if($bytes.Length -ne $length){throw 'WinUtil payload is incomplete.'}
            } finally {$pipe.Dispose()}
            $sha=[Security.Cryptography.SHA256]::Create()
            try {$actual=([BitConverter]::ToString($sha.ComputeHash($bytes))).Replace('-','')} finally {$sha.Dispose()}
            if($actual -cne '{{digest}}'){throw 'WinUtil integrity validation failed.'}
            $source=[Text.Encoding]::UTF8.GetString($bytes).TrimStart([char]0xFEFF)
            # Configure WPF before any upstream assembly/resource initialization can cache this switch.
            [AppContext]::SetSwitch('Switch.System.Windows.DoNotScaleForDpiChanges',$false)
            $global:LASTEXITCODE=0
            & ([scriptblock]::Create($source)) -NexalytParentId {{parentId.ToString(CultureInfo.InvariantCulture)}} -NexalytParentTicks {{parentTicks.ToString(CultureInfo.InvariantCulture)}} -NexalytParentHandle {{handle.ToInt64().ToString(CultureInfo.InvariantCulture)}} -NexalytSection {{section.ToString(CultureInfo.InvariantCulture)}}
            exit $global:LASTEXITCODE
            """;
    }

    internal static ProcessStartInfo StartInfo(string loader, bool elevated = true)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
        { UseShellExecute = elevated, CreateNoWindow = !elevated, WindowStyle = ProcessWindowStyle.Hidden };
        if (elevated) { start.Verb = "runas"; }
        else { start.RedirectStandardOutput = true; start.RedirectStandardError = true; }
        foreach (var argument in new[] { "-NoProfile", "-STA", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(loader)) })
        { start.ArgumentList.Add(argument); }
        return start;
    }

    internal static NamedPipeServerStream CreatePipe(string name) => new("Nexalyt-WinUtil-" + name, PipeDirection.Out, 1,
        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    internal static async Task SendAsync(NamedPipeServerStream pipe, Process child, byte[] bytes)
    {
        if (bytes.Length is <= 0 or > MaximumBytes) { throw new IOException("WinUtil payload size is invalid."); }
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await pipe.WaitForConnectionAsync(stop.Token);
        if (!IntelCpuLiveSession.IsOwnedPipePeer(pipe, child.Id)) { throw new IOException("WinUtil pipe peer changed."); }
        await pipe.WriteAsync(BitConverter.GetBytes(bytes.Length), stop.Token);
        await pipe.WriteAsync(bytes, stop.Token);
        await pipe.FlushAsync(stop.Token);
    }
}
