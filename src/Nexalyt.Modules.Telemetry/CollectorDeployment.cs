using System.Security.Cryptography;

namespace Nexalyt.Modules.Telemetry;

// A trusted build-review input, never discovered from a mutable adjacent manifest or user file picker.
// FileShare.Read protects opened bytes against ordinary replacement; it is NOT atomic directory identity.
public sealed class CollectorDeployment
{
    private static readonly char[] PathSeparators = ['\\', '/'];
    private readonly KeyValuePair<string, byte[]>[] _files;
    private readonly KeyValuePair<string, byte[]>[] _sensorFiles;
    internal bool HasGpuLibraries => _sensorFiles.Length > 0;
    internal bool HasCardSensorLibraries => _sensorFiles.Any(file => file.Key == "powrprof.dll");
    internal bool HasEnvironmentSensorLibraries => _sensorFiles.Any(file => file.Key == "cfgmgr32.dll");
    internal bool EnablesNvidia => _sensorFiles.Any(file => file.Key == "nvml.dll");
    internal string? NvapiHash => _sensorFiles.FirstOrDefault(file => file.Key == "nvapi64.dll").Value is { } bytes ? Convert.ToHexString(bytes) : null;
    public string Executable { get; }
    internal string ExecutableHash => Convert.ToHexString(_files[0].Value);

    public CollectorDeployment(string executable, IReadOnlyDictionary<string, string> reviewedHashes, IReadOnlyDictionary<string, string>? sensorLibraries = null)
    {
        ArgumentNullException.ThrowIfNull(reviewedHashes);
        Executable = ValidateExecutablePath(executable);
        var stem = Path.GetFileNameWithoutExtension(Executable);
        string[] names = [stem + ".exe", stem + ".dll", stem + ".deps.json", stem + ".runtimeconfig.json",
            "Nexalyt.Modules.Telemetry.dll", "Nexalyt.Contracts.dll", "Nexalyt.Domain.dll"];
        if (reviewedHashes.Count != names.Length || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length)
        {
            throw new ArgumentException("CompleteDeploymentRequired", nameof(reviewedHashes));
        }
        if (sensorLibraries is not null && (sensorLibraries.Count is < 1 or > 6 ||
            !sensorLibraries.ContainsKey("dxcore.dll") || sensorLibraries.ContainsKey("cfgmgr32.dll") != sensorLibraries.ContainsKey("user32.dll") ||
            sensorLibraries.Keys.Any(name => name is not ("dxcore.dll" or "nvml.dll" or "nvapi64.dll" or "powrprof.dll" or "cfgmgr32.dll" or "user32.dll"))))
        { throw new ArgumentException("SensorLibraryAllowlistRequired", nameof(sensorLibraries)); }
        _sensorFiles = sensorLibraries is null ? [] : sensorLibraries.Select(file =>
            new KeyValuePair<string, byte[]>(file.Key, file.Value is { Length: 64 } ? Convert.FromHexString(file.Value) :
                throw new ArgumentException("SensorLibraryHashRequired", nameof(sensorLibraries)))).ToArray();
        _files = new KeyValuePair<string, byte[]>[names.Length];
        for (var index = 0; index < names.Length; index++)
        {
            if (!reviewedHashes.TryGetValue(names[index], out var hash) || hash is null || hash.Length != 64)
            {
                throw new ArgumentException("CompleteDeploymentRequired", nameof(reviewedHashes));
            }
            _files[index] = new(names[index], Convert.FromHexString(hash));
        }
    }

    // Pure validation BEFORE filesystem/network I/O. Trusted local fixed-volume deployment is still required.
    internal static string ValidateExecutablePath(string executable)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executable);
        if (!Path.IsPathFullyQualified(executable) || executable.Length < 4 || !char.IsAsciiLetter(executable[0]) ||
            executable[1] != ':' || (executable[2] != '\\' && executable[2] != '/') || Path.GetExtension(executable) != ".exe")
        {
            throw new ArgumentException("ExplicitLocalExecutableRequired", nameof(executable));
        }
        // Disallow ADS/device/UNC namespaces and Win32 trailing-dot/space aliases, including in ancestors.
        foreach (var component in executable[3..].Split(PathSeparators, StringSplitOptions.RemoveEmptyEntries))
        {
            if (component.Contains(':', StringComparison.Ordinal) || component.EndsWith('.') || component.EndsWith(' '))
            {
                throw new ArgumentException("AmbiguousExecutablePath", nameof(executable));
            }
        }
        return Path.GetFullPath(executable);
    }

    internal async Task<FileStream[]> OpenVerifiedAsync(CancellationToken token)
    {
        var held = new List<FileStream>(_files.Length);
        try
        {
            var directory = Path.GetDirectoryName(Executable)!;
            RejectReparsePath(directory);
            var names = _files.Select(item => item.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var count = 0;
            // Dedicated deployment directory only: reject runtimeconfig.dev/probing inputs, local hosts,
            // subdirectories/PDBs and any unreviewed extra. Enumeration stops at the first unexpected entry.
            foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
            {
                token.ThrowIfCancellationRequested();
                if (++count > _files.Length || !names.Contains(Path.GetFileName(entry)) || Directory.Exists(entry))
                {
                    throw new InvalidDataException("CollectorDeploymentUnexpectedEntry");
                }
            }
            if (count != _files.Length) { throw new InvalidDataException("CompleteDeploymentRequired"); }
            foreach (var (name, expected) in _files)
            {
                token.ThrowIfCancellationRequested();
                var path = Path.Combine(directory, name);
                RejectReparsePath(path);
                var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                    4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
                held.Add(file);
                // Seven files, each at most16MiB; hashes stream through4096-byte buffers, never ReadAllBytes.
                if (file.Length is < 1 or > 16 * 1024 * 1024 ||
                    !CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(file, token).ConfigureAwait(false), expected))
                {
                    throw new InvalidDataException("CollectorArtifactMismatch");
                }
            }
            foreach (var (name, expected) in _sensorFiles)
            {
                token.ThrowIfCancellationRequested();
                var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), name);
                RejectReparsePath(path);
                var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096,
                    FileOptions.Asynchronous | FileOptions.SequentialScan);
                held.Add(file);
                if (file.Length is < 1 or > 64 * 1024 * 1024 ||
                    !CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(file, token).ConfigureAwait(false), expected))
                { throw new InvalidDataException("SensorLibraryMismatch"); }
            }
            return held.ToArray();
        }
        catch
        {
            foreach (var file in held) { await file.DisposeAsync().ConfigureAwait(false); }
            throw;
        }
    }

    internal static void RejectReparsePath(string path)
    {
        for (var current = path; current is not null; current = Path.GetDirectoryName(current))
        {
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidDataException("CollectorArtifactReparsePoint");
            }
        }
    }
}
