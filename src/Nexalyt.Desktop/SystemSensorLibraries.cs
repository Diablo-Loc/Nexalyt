using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Nexalyt.Desktop;

// Trust the installed vendor/Windows signature, then pin the actual held bytes for this run.
// Never accept a user-supplied path, a mutable sidecar catalog, or a DLL from the application folder.
internal static class SystemSensorLibraries
{
    private const string Script = """
        $ErrorActionPreference='Stop'
        $result=@{}
        foreach($name in @('dxcore.dll','powrprof.dll','nvml.dll','nvapi64.dll')) {
          $path=Join-Path ([Environment]::SystemDirectory) $name
          try {
            $signature=Get-AuthenticodeSignature -LiteralPath $path
            $publisher=$signature.SignerCertificate.GetNameInfo([System.Security.Cryptography.X509Certificates.X509NameType]::SimpleName,$false)
            $vendor=if($name -in @('nvml.dll','nvapi64.dll')) {
              $company=[Diagnostics.FileVersionInfo]::GetVersionInfo($path).CompanyName
              $publisher -ceq 'NVIDIA Corporation' -or ($publisher -ceq 'Microsoft Windows Hardware Compatibility Publisher' -and $company -ceq 'NVIDIA Corporation')
            } else { $publisher -cin @('Microsoft Windows','Microsoft Corporation','Microsoft Windows Publisher') }
            if($signature.Status -eq 'Valid' -and $vendor) {
              $result[$name]=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
            }
          } catch { }
        }
        ConvertTo-Json -InputObject $result -Compress
        """;

    internal static Dictionary<string, string>? Read(string root, System.Security.Principal.SecurityIdentifier user)
    {
        var held = new List<FileStream>();
        var before = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            foreach (var name in new[] { "dxcore.dll", "powrprof.dll", "nvml.dll", "nvapi64.dll" })
            {
                var path = Path.Combine(Environment.SystemDirectory, name);
                if (!File.Exists(path)) { continue; }
                try
                {
                    DevelopmentLab.CheckPath(path, root, user);
                    var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                    held.Add(file);
                    if (file.Length is >= 1 and <= 64 * 1024 * 1024)
                    { before[name] = Convert.ToHexString(SHA256.HashData(file)); }
                }
                catch (Exception error) when (name is "nvml.dll" or "nvapi64.dll" &&
                    error is IOException or InvalidDataException or UnauthorizedAccessException or System.Security.SecurityException)
                { /* Optional library unavailable. Never admit it without a held digest. */ }
            }
            var executable = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            DevelopmentLab.CheckPath(executable, root, user);
            var start = new ProcessStartInfo(executable)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                WorkingDirectory = Environment.SystemDirectory,
            };
            // A GUI launched by PowerShell7 can inherit incompatible module paths.
            // Constrain only this child to the existing Windows inbox modules.
            start.Environment["PSModulePath"] = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "Modules");
            foreach (var argument in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(Script)) })
            { start.ArgumentList.Add(argument); }
            using var process = Process.Start(start) ?? throw new IOException("SensorSignatureCheckUnavailable");
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var response = ReadBoundedAsync(process.StandardOutput, deadline.Token);
            try { process.WaitForExitAsync(deadline.Token).GetAwaiter().GetResult(); }
            catch (OperationCanceledException)
            {
                // This exact process only: fixed read-only signature checker, never a system servicing task.
                if (!process.HasExited) { process.Kill(); process.WaitForExit(2000); }
                return null;
            }
            var bytes = response.GetAwaiter().GetResult();
            if (process.ExitCode != 0) { return null; }
            var verified = JsonSerializer.Deserialize<Dictionary<string, string>>(bytes);
            return AdmitAvailable(before, verified);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or
            InvalidDataException or JsonException or OperationCanceledException)
        { return null; }
        finally { foreach (var file in held) { file.Dispose(); } }
    }

    internal static Dictionary<string, string>? AdmitAvailable(IReadOnlyDictionary<string, string> held, Dictionary<string, string>? signed)
    {
        // A driver installation can replace an optional file between enumeration
        // and signature inspection. A mismatch on any held file still rejects the set.
        if (!held.ContainsKey("nvml.dll")) { signed?.Remove("nvml.dll"); }
        if (!held.ContainsKey("nvapi64.dll")) { signed?.Remove("nvapi64.dll"); }
        return Admit(held, signed);
    }

    internal static Dictionary<string, string>? Admit(IReadOnlyDictionary<string, string> held, IReadOnlyDictionary<string, string>? signed)
    {
        if (signed is null || signed.Keys.Any(name => name is not ("dxcore.dll" or "powrprof.dll" or "nvml.dll" or "nvapi64.dll"))) { return null; }
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, hash) in signed)
        {
            if (hash is not { Length: 64 } || !hash.All(char.IsAsciiHexDigit) || !held.TryGetValue(name, out var expected) ||
                !string.Equals(hash, expected, StringComparison.OrdinalIgnoreCase)) { return null; }
            result.Add(name, hash.ToUpperInvariant());
        }
        return result.ContainsKey("dxcore.dll") && result.ContainsKey("powrprof.dll") ? result : null;
    }

    private static async Task<string> ReadBoundedAsync(StreamReader reader, CancellationToken token)
    {
        var buffer = new char[1025];
        var count = 0;
        while (count < buffer.Length)
        {
            var read = await reader.ReadAsync(buffer.AsMemory(count), token).ConfigureAwait(false);
            if (read == 0) { return new string(buffer, 0, count); }
            count += read;
        }
        throw new InvalidDataException("SensorSignatureResponseLimit");
    }
}
