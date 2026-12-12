using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Text.Json;
namespace Nexalyt.Latency;

// Shared, fixed installed deployment review, compiled into UI and helper. No repairs.
internal static class LatencyTrust
{
    internal static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Nexalyt");
    internal static string Helper => Path.Combine(Root, "latency", "Nexalyt.LatencyHost.exe");
    internal static string Ui => Path.Combine(Root, "ui", "Nexalyt.exe");
    private static readonly string[] UiFiles = ["ui/Nexalyt.exe", "ui/Nexalyt.dll", "ui/Nexalyt.deps.json", "ui/Nexalyt.runtimeconfig.json"];
    private static readonly string[] Owners = ["S-1-5-18", "S-1-5-32-544", "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464"];
    private static void Protected(string path)
    {
        var info = File.GetAttributes(path);
        if ((info & FileAttributes.ReparsePoint) != 0) { throw new IOException("LatencyRedirectedPath"); }
        var acl = (info & FileAttributes.Directory) != 0 ? (FileSystemSecurity)new DirectoryInfo(path).GetAccessControl() : new FileInfo(path).GetAccessControl();
        var raw = new RawSecurityDescriptor(acl.GetSecurityDescriptorBinaryForm(), 0);
        if (raw.Owner is null || !Owners.Contains(raw.Owner.Value, StringComparer.Ordinal) || raw.DiscretionaryAcl is null) { throw new IOException("LatencyUntrustedOwner"); }
        foreach (var ace in raw.DiscretionaryAcl)
        {
            if (ace is not CommonAce simple || simple.IsCallback) { throw new IOException("LatencyUnsupportedAcl"); }
            if ((simple.AceFlags & AceFlags.InheritOnly) != 0) { continue; }
            if (simple.AceQualifier == AceQualifier.AccessAllowed && (simple.AccessMask & 0x500D0116) != 0 && !Owners.Contains(simple.SecurityIdentifier.Value, StringComparer.Ordinal)) { throw new IOException("LatencyUntrustedWriter"); }
        }
    }
    internal static IDisposable Verify()
    {
        var held = new List<FileStream>();
        try
        {
            for (var path = Root; path is { Length: > 3 }; path = Path.GetDirectoryName(path)) { Protected(path); }
            var manifest = Path.Combine(Root, "package-manifest.json"); Protected(manifest);
            var manifestStream = new FileStream(manifest, FileMode.Open, FileAccess.Read, FileShare.Read); held.Add(manifestStream);
            if (manifestStream.Length is <= 0 or > 1024 * 1024) { throw new IOException("LatencyManifestLimit"); }
            using var document = JsonDocument.Parse(manifestStream);
            var expected = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in document.RootElement.GetProperty("Files").EnumerateArray())
            {
                var path = row.GetProperty("Path").GetString() ?? "";
                if (UiFiles.Contains(path, StringComparer.Ordinal) || path.StartsWith("latency/", StringComparison.Ordinal))
                {
                    if (path.Contains('\\') || path.Split('/').Any(part => part.Length == 0 || part is "." or ".." || part.Any(c => char.IsControl(c) || c == ':')) || !expected.TryAdd(path, row.GetProperty("SHA256").GetString() ?? "")) { throw new IOException("LatencyCatalogRejected"); }
                }
            }
            if (expected.Count is < 8 or > 40 || !expected.ContainsKey("latency/Nexalyt.LatencyHost.exe") || UiFiles.Any(file => !expected.ContainsKey(file))) { throw new IOException("LatencyCatalogIncomplete"); }
            var directory = Path.Combine(Root, "latency"); Protected(directory);
            var pending = new Queue<string>(); pending.Enqueue(directory); var files = 0; var directories = 0;
            while (pending.TryDequeue(out var current))
            {
                Protected(current);
                if (++directories > 16) { throw new IOException("LatencyDirectoryLimit"); }
                foreach (var child in Directory.EnumerateFileSystemEntries(current))
                {
                    Protected(child);
                    if ((File.GetAttributes(child) & FileAttributes.Directory) != 0) { pending.Enqueue(child); }
                    else if (++files > 36) { throw new IOException("LatencyFileLimit"); }
                }
            }
            if (files + UiFiles.Length != expected.Count) { throw new IOException("LatencyExtraPayload"); }
            foreach (var entry in expected)
            {
                var target = Path.Combine(Root, entry.Key.Replace('/', Path.DirectorySeparatorChar)); Protected(target);
                var stream = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read); held.Add(stream);
                if (entry.Value.Length != 64 || !entry.Value.All(char.IsAsciiHexDigit) || !Convert.ToHexString(SHA256.HashData(stream)).Equals(entry.Value, StringComparison.Ordinal)) { throw new IOException("LatencyPayloadMismatch"); }
            }
            return new Handles(held);
        }
        catch { foreach (var stream in held) { stream.Dispose(); } throw; }
    }
    private sealed class Handles(List<FileStream> files) : IDisposable
    { public void Dispose() { foreach (var file in files) { file.Dispose(); } } }
}
