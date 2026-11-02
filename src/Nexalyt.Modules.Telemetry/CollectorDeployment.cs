using System.Security.Cryptography;

namespace Nexalyt.Modules.Telemetry;

// A trusted build-review input, never discovered from a mutable adjacent manifest or user file picker.
// FileShare.Read protects opened bytes against ordinary replacement; it is NOT atomic directory identity.
public sealed class CollectorDeployment
{
    private readonly KeyValuePair<string, byte[]>[] _files;
    public string Executable { get; }
    internal string ExecutableHash => Convert.ToHexString(_files[0].Value);

    public CollectorDeployment(string executable, IReadOnlyDictionary<string, string> reviewedHashes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executable);
        ArgumentNullException.ThrowIfNull(reviewedHashes);
        if (!Path.IsPathFullyQualified(executable) || Path.GetExtension(executable) != ".exe")
        {
            throw new ArgumentException("ExplicitReviewedDeploymentRequired", nameof(executable));
        }
        Executable = Path.GetFullPath(executable);
        var stem = Path.GetFileNameWithoutExtension(Executable);
        string[] names = [stem + ".exe", stem + ".dll", stem + ".deps.json", stem + ".runtimeconfig.json",
            "Nexalyt.Modules.Telemetry.dll", "Nexalyt.Contracts.dll", "Nexalyt.Domain.dll"];
        if (reviewedHashes.Count != names.Length || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length)
        {
            throw new ArgumentException("CompleteDeploymentRequired", nameof(reviewedHashes));
        }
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
