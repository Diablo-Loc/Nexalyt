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

    internal static string Loader(string pipeName, string digest, nint handle, int parentId, long parentTicks, int section, string language = "vi", bool statusChannel = false)
    {
        if (!Guid.TryParseExact(pipeName, "N", out _) || digest.Length != 64 || !digest.All(char.IsAsciiHexDigit) ||
            handle == 0 || parentId <= 0 || parentTicks <= 0 || section is < 0 or > 5 || language is not ("vi" or "en"))
        { throw new ArgumentException("Invalid WinUtil launch identity."); }
        var statusSetup = statusChannel ? $$"""
            $statusPipe=[IO.Pipes.NamedPipeClientStream]::new('.','Nexalyt-WinUtil-{{pipeName}}-status',[IO.Pipes.PipeDirection]::InOut,[IO.Pipes.PipeOptions]::Asynchronous)
            try {$statusPipe.Connect(5000)} catch {$statusPipe.Dispose();$statusPipe=$null}
            """ : "$statusPipe=$null";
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
            {{statusSetup}}
            $global:NexalytStatusPipe=$statusPipe
            $global:NexalytControlPipe=$pipe
            $global:NexalytUiLanguage='{{language}}'
            try {
                & ([scriptblock]::Create($source)) -NexalytParentId {{parentId.ToString(CultureInfo.InvariantCulture)}} -NexalytParentTicks {{parentTicks.ToString(CultureInfo.InvariantCulture)}} -NexalytParentHandle {{handle.ToInt64().ToString(CultureInfo.InvariantCulture)}} -NexalytSection {{section.ToString(CultureInfo.InvariantCulture)}}
            } finally {$global:NexalytControlPipe=$null; $global:NexalytStatusPipe=$null; if($statusPipe){$statusPipe.Dispose()}; $pipe.Dispose()}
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

    internal static NamedPipeServerStream CreateStatusPipe(string name) => new("Nexalyt-WinUtil-" + name + "-status", PipeDirection.InOut, 1,
        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    internal static async Task<bool> ConnectStatusAsync(NamedPipeServerStream pipe, Process child)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await pipe.WaitForConnectionAsync(timeout.Token);
            if (IntelCpuLiveSession.IsOwnedPipePeer(pipe, child.Id)) { return true; }
        }
        catch (Exception error) when (error is IOException or OperationCanceledException or ObjectDisposedException or InvalidOperationException) { }
        pipe.Dispose(); return false;
    }

    // Fixed lifecycle/status commands only. No action, script or path from the host.
    internal sealed record SessionState(int Version, string ActiveJob, int Queued, string LogName);
    private static readonly ConditionalWeakTable<NamedPipeServerStream, CloseChannel> CloseChannels = new();
    internal static Task<int> RequestCloseAsync(NamedPipeServerStream pipe, bool stopTasks, CancellationToken token) =>
        CloseChannels.GetValue(pipe, stream => new CloseChannel(stream)).RequestCloseAsync(stopTasks, token);
    private static readonly ConditionalWeakTable<NamedPipeServerStream, StatusChannel> StatusChannels = new();
    internal static Task<SessionState?> ReadStatusAsync(NamedPipeServerStream pipe, CancellationToken token) =>
        StatusChannels.GetValue(pipe, stream => new StatusChannel(stream)).ReadAsync(token);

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
        private readonly object _gate = new();
        private Task<int> _pending = Task.FromResult(0);
        private bool _pendingStop;
        private bool _failed;
        internal async Task<int> RequestCloseAsync(bool stopTasks, CancellationToken token)
        {
            // One admitted command/reply at most. A timed-out/cancelled UI wait
            // cannot cancel its one-byte drain or enqueue repeated close requests.
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(token);
            wait.CancelAfter(TimeSpan.FromSeconds(5));
            try
            {
                while (true)
                {
                    wait.Token.ThrowIfCancellationRequested();
                    Task<int> exchange; bool sameChoice;
                    lock (_gate)
                    {
                        if (_pending.IsCompletedSuccessfully && _pending.Result == 1) { return 1; }
                        if (_pending.IsCompleted) { _pendingStop = stopTasks; _pending = ExchangeAsync(stopTasks, wait.Token); }
                        exchange = _pending; sameChoice = _pendingStop == stopTasks;
                    }
                    var reply = await exchange.WaitAsync(wait.Token);
                    if (sameChoice || reply != 0) { return reply; }
                    // A previous wait was declined. Only now admit the newly
                    // requested stop choice; never interpret its old ack as this one.
                }
            }
            catch (OperationCanceledException) when (wait.IsCancellationRequested) { return -1; }
        }
        private async Task<int> ExchangeAsync(bool stopTasks, CancellationToken admission)
        {
            try
            {
                if (_failed || admission.IsCancellationRequested) { return -1; }
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await pipe.WriteAsync(new byte[] { stopTasks ? (byte)2 : (byte)1 }, timeout.Token);
                await pipe.FlushAsync(timeout.Token);
                var reply = new byte[1];
                // Retain the sole pending reply until it arrives or this owned
                // child/pipe exits. UI callers still have a finite five-second wait.
                await pipe.ReadExactlyAsync(reply, CancellationToken.None);
                if (reply[0] is 0 or 1) { return reply[0]; }
                _failed = true; return -1;
            }
            catch (Exception error) when (error is IOException or OperationCanceledException or ObjectDisposedException or InvalidOperationException)
            { _failed = true; return -1; }
        }
    }

    private sealed class StatusChannel(NamedPipeServerStream pipe)
    {
        private readonly object _gate = new();
        private Task<SessionState?> _pending = Task.FromResult<SessionState?>(null);
        private bool _failed;
        internal async Task<SessionState?> ReadAsync(CancellationToken token)
        {
            Task<SessionState?> exchange;
            lock (_gate)
            {
                if (_pending.IsCompleted) { _pending = ExchangeAsync(token); }
                exchange = _pending;
            }
            try { return await exchange.WaitAsync(token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return null; }
        }
        private async Task<SessionState?> ExchangeAsync(CancellationToken admission)
        {
            try
            {
                if (_failed || admission.IsCancellationRequested) { return null; }
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await pipe.WriteAsync(new byte[] { 3 }, timeout.Token); await pipe.FlushAsync(timeout.Token);
                var header = new byte[4]; await pipe.ReadExactlyAsync(header, timeout.Token);
                var length = BinaryPrimitives.ReadInt32LittleEndian(header);
                if (length is < 2 or > 4096) { throw new InvalidDataException("WinUtil status limit."); }
                var bytes = new byte[length]; await pipe.ReadExactlyAsync(bytes, timeout.Token);
                return DecodeStatus(bytes);
            }
            catch (Exception error) when (error is IOException or InvalidDataException or JsonException or OperationCanceledException or ObjectDisposedException or InvalidOperationException)
            {
                _failed = true; pipe.Dispose(); return null;
                // Only the optional status stream is retired. Control stays independent.
            }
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
