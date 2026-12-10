using System.Buffers.Binary;
using System.Text.Json;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Runtime.CompilerServices;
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

    internal static string Loader(string pipeName, string digest, nint handle, int parentId, long parentTicks, int section, string language = "vi")
    {
        if (!Guid.TryParseExact(pipeName, "N", out _) || digest.Length != 64 || !digest.All(char.IsAsciiHexDigit) ||
            handle == 0 || parentId <= 0 || parentTicks <= 0 || section is < 0 or > 5 || language is not ("vi" or "en"))
        { throw new ArgumentException("Invalid WinUtil launch identity."); }
        return $$"""
            $ErrorActionPreference='Stop'
            $parent=[Diagnostics.Process]::GetProcessById({{parentId.ToString(CultureInfo.InvariantCulture)}})
            try {
                if($parent.StartTime.ToUniversalTime().Ticks -ne {{parentTicks.ToString(CultureInfo.InvariantCulture)}} -or
                   $parent.SessionId -ne [Diagnostics.Process]::GetCurrentProcess().SessionId){throw 'Nexalyt launch identity changed.'}
            } finally {$parent.Dispose()}
            $pipe=[IO.Pipes.NamedPipeClientStream]::new('.','Nexalyt-WinUtil-{{pipeName}}',[IO.Pipes.PipeDirection]::InOut,[IO.Pipes.PipeOptions]::Asynchronous)
            try {
                $pipe.Connect(30000)
                $reader=[IO.BinaryReader]::new($pipe)
                $length=$reader.ReadInt32()
                if($length -le 0 -or $length -gt 2097152){throw 'WinUtil payload size is invalid.'}
                $bytes=$reader.ReadBytes($length)
                if($bytes.Length -ne $length){throw 'WinUtil payload is incomplete.'}
            } catch {$pipe.Dispose(); throw}
            $sha=[Security.Cryptography.SHA256]::Create()
            try {$actual=([BitConverter]::ToString($sha.ComputeHash($bytes))).Replace('-','')} finally {$sha.Dispose()}
            if($actual -cne '{{digest}}'){throw 'WinUtil integrity validation failed.'}
            $source=[Text.Encoding]::UTF8.GetString($bytes).TrimStart([char]0xFEFF)
            # Configure WPF before any upstream assembly/resource initialization can cache this switch.
            [AppContext]::SetSwitch('Switch.System.Windows.DoNotScaleForDpiChanges',$false)
            $global:LASTEXITCODE=0
            $global:NexalytControlPipe=$pipe
            $global:NexalytUiLanguage='{{language}}'
            try {
                & ([scriptblock]::Create($source)) -NexalytParentId {{parentId.ToString(CultureInfo.InvariantCulture)}} -NexalytParentTicks {{parentTicks.ToString(CultureInfo.InvariantCulture)}} -NexalytParentHandle {{handle.ToInt64().ToString(CultureInfo.InvariantCulture)}} -NexalytSection {{section.ToString(CultureInfo.InvariantCulture)}}
            } finally {$global:NexalytControlPipe=$null; $pipe.Dispose()}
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

    internal static NamedPipeServerStream CreatePipe(string name) => new("Nexalyt-WinUtil-" + name, PipeDirection.InOut, 1,
        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    // Fixed lifecycle/status commands only. No action, script or path from the host.
    internal sealed record SessionState(int Version, string ActiveJob, int Queued, string LogName);
    private static readonly ConditionalWeakTable<NamedPipeServerStream, CloseChannel> CloseChannels = new();
    internal static Task<int> RequestCloseAsync(NamedPipeServerStream pipe, bool stopTasks, CancellationToken token) =>
        CloseChannels.GetValue(pipe, stream => new CloseChannel(stream)).RequestCloseAsync(stopTasks, token);
    internal static Task<SessionState?> ReadStatusAsync(NamedPipeServerStream pipe, CancellationToken token) =>
        CloseChannels.GetValue(pipe, stream => new CloseChannel(stream)).ReadStatusAsync(token);

    internal static SessionState DecodeStatus(byte[] bytes)
    {
        if (bytes.Length is < 2 or > 4096) { throw new InvalidDataException("WinUtil status size is invalid."); }
        var state = JsonSerializer.Deserialize<SessionState>(bytes) ?? throw new InvalidDataException("WinUtil status missing.");
        if (state.Version != 1 || state.ActiveJob is null || state.ActiveJob.Length > 512 || state.Queued is < 0 or > 10000 ||
            state.LogName is null || state.LogName.Length > 160 || state.LogName.Length > 0 &&
            (Path.GetFileName(state.LogName) != state.LogName || state.LogName.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '.')) ||
             !state.LogName.StartsWith("winutil_", StringComparison.Ordinal) || !state.LogName.EndsWith(".log", StringComparison.Ordinal)))
        { throw new InvalidDataException("WinUtil status is invalid."); }
        return state;
    }

    private sealed class CloseChannel(NamedPipeServerStream pipe)
    {
        private readonly object _queueLock = new();
        private Task _pending = Task.CompletedTask;
        private bool _failed;
        private Task<object?> Enqueue(byte command, CancellationToken token)
        {
            lock (_queueLock) { var exchange = ExchangeAsync(_pending, command, token); _pending = exchange; return exchange; }
        }
        internal async Task<int> RequestCloseAsync(bool stopTasks, CancellationToken token)
        {
            try { return await Enqueue(stopTasks ? (byte)2 : (byte)1, token).WaitAsync(token) is int reply ? reply : -1; }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return -1; }
        }
        internal async Task<SessionState?> ReadStatusAsync(CancellationToken token)
        {
            try { return await Enqueue(3, token).WaitAsync(token) as SessionState; }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return null; }
        }
        private async Task<object?> ExchangeAsync(Task previous, byte command, CancellationToken admission)
        {
            await previous;
            try
            {
                if (_failed || admission.IsCancellationRequested) { return null; }
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await pipe.WriteAsync(new byte[] { command }, timeout.Token);
                await pipe.FlushAsync(timeout.Token);
                if (command == 3)
                {
                    var lengthBytes = new byte[4]; await pipe.ReadExactlyAsync(lengthBytes, timeout.Token);
                    var length = BinaryPrimitives.ReadInt32LittleEndian(lengthBytes);
                    if (length is < 2 or > 4096) { throw new InvalidDataException("WinUtil status limit."); }
                    var bytes = new byte[length]; await pipe.ReadExactlyAsync(bytes, timeout.Token);
                    return DecodeStatus(bytes);
                }
                var reply = new byte[1]; await pipe.ReadExactlyAsync(reply, timeout.Token);
                if (reply[0] is 0 or 1) { return (int)reply[0]; }
                _failed = true; return null;
            }
            catch (Exception error) when (error is IOException or JsonException or OperationCanceledException or ObjectDisposedException or InvalidOperationException)
            { _failed = true; return null; }
        }
    }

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
