using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;

namespace Nexalyt.Desktop;

// Explicit development composition only. This validates technical trust, not Commercial Release G03 acceptance.
public sealed class DevelopmentLab : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new() { UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow };
    private readonly List<FileStream> _held = [];
    public sealed record Manifest(Dictionary<string, string> Ui, Dictionary<string, string> Collector, bool AutomatedTrial);
    public Nexalyt.Modules.Telemetry.CollectorDeployment Deployment { get; private set; } = null!;
    public bool AutomatedTrial { get; private set; }

    public static DevelopmentLab Open(string manifestPath)
    {
        var lab = new DevelopmentLab();
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess ||
                new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
            {
                throw new InvalidDataException("LabRequiresUnelevatedWindowsX64");
            }
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Nexalyt-PrivateLab");
            var path = Path.GetFullPath(manifestPath);
            if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                !Path.IsPathFullyQualified(manifestPath) || Path.GetFileName(path) != "lab.json")
            {
                throw new InvalidDataException("LabPathOutsidePrivateRoot");
            }
            if (new DriveInfo(Path.GetPathRoot(root)!).DriveType != DriveType.Fixed)
            {
                throw new InvalidDataException("LabRequiresLocalFixedVolume");
            }
            var parent = Path.GetDirectoryName(path)!;
            CheckPath(path, root, identity.User!);
            var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            lab._held.Add(file);
            if (file.Length is < 1 or > 16 * 1024) { throw new InvalidDataException("LabManifestBounds"); }
            var manifest = JsonSerializer.Deserialize<Manifest>(file, JsonOptions) ?? throw new InvalidDataException("LabManifestInvalid");
            var ui = Path.Combine(parent, "ui");
            var collector = Path.Combine(parent, "collector");
            if (!Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar).Equals(ui, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("LabUiDeploymentMismatch");
            }
            lab.VerifyFiles(ui, "Nexalyt", manifest.Ui, root, identity.User!);
            lab.VerifyFiles(collector, "Nexalyt.CollectorHost", manifest.Collector, root, identity.User!);
            lab.Deployment = new(Path.Combine(collector, "Nexalyt.CollectorHost.exe"), manifest.Collector);
            lab.AutomatedTrial = manifest.AutomatedTrial;
            return lab;
        }
        catch { lab.Dispose(); throw; }
    }

    private void VerifyFiles(string directory, string stem, Dictionary<string, string> hashes, string root, SecurityIdentifier user)
    {
        string[] names = [stem + ".exe", stem + ".dll", stem + ".deps.json", stem + ".runtimeconfig.json",
            "Nexalyt.Contracts.dll", "Nexalyt.Domain.dll", "Nexalyt.Modules.Telemetry.dll"];
        if (hashes is null || hashes.Count != names.Length) { throw new InvalidDataException("LabDeploymentIncomplete"); }
        var count = 0;
        foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
        {
            if (++count > names.Length || !names.Contains(Path.GetFileName(entry), StringComparer.Ordinal) || Directory.Exists(entry))
            {
                throw new InvalidDataException("LabUnexpectedDeploymentEntry");
            }
        }
        if (count != names.Length) { throw new InvalidDataException("LabDeploymentIncomplete"); }
        foreach (var name in names)
        {
            var path = Path.Combine(directory, name);
            CheckPath(path, root, user);
            var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            _held.Add(file);
            if (!hashes.TryGetValue(name, out var hash) || hash is null || hash.Length != 64 || file.Length is < 1 or > 16 * 1024 * 1024 ||
                !CryptographicOperations.FixedTimeEquals(SHA256.HashData(file), Convert.FromHexString(hash)))
            {
                throw new InvalidDataException("LabArtifactMismatch");
            }
        }
    }

    private static void CheckPath(string path, string root, SecurityIdentifier user)
    {
        for (var current = path; current is not null; current = Path.GetDirectoryName(current))
        {
            var isDirectory = Directory.Exists(current);
            var item = isDirectory ? (FileSystemInfo)new DirectoryInfo(current) : new FileInfo(current);
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0) { throw new InvalidDataException("LabReparsePath"); }
            FileSystemSecurity acl = isDirectory ? new DirectoryInfo(current).GetAccessControl() : new FileInfo(current).GetAccessControl();
            var withinRoot = current.Equals(root, StringComparison.OrdinalIgnoreCase) ||
                current.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            if (acl.GetOwner(typeof(SecurityIdentifier)) is not SecurityIdentifier owner || !Trusted(owner, user, withinRoot))
            {
                throw new InvalidDataException("LabUntrustedOwner");
            }
            var forbidden = FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles |
                FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;
            if (withinRoot) { forbidden |= FileSystemRights.Write; }
            foreach (FileSystemAccessRule rule in acl.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                if (rule.AccessControlType != AccessControlType.Allow || (rule.PropagationFlags & PropagationFlags.InheritOnly) != 0 ||
                    (rule.FileSystemRights & forbidden) == 0) { continue; }
                var sid = (SecurityIdentifier)rule.IdentityReference;
                if (!Trusted(sid, user, withinRoot))
                {
                    throw new InvalidDataException("LabUntrustedWriterAcl");
                }
            }
        }
    }

    private static bool Trusted(SecurityIdentifier sid, SecurityIdentifier user, bool privatePath) =>
        sid == user || sid.IsWellKnown(WellKnownSidType.LocalSystemSid) || sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) ||
        (!privatePath && sid.Value == "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464"); // OS TrustedInstaller ancestor, not arbitrary users.

    public void Dispose()
    {
        foreach (var file in _held) { file.Dispose(); }
        _held.Clear();
    }
}
