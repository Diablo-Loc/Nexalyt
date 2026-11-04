using System.IO;

namespace Nexalyt.Modules.Telemetry;

// Selected logical-drive namespace, not a physical disk, stable device identity or health snapshot.
public readonly record struct VolumeSpaceSnapshot(long ReportedTotalBytes, long AvailableToCallerBytes);

public interface IVolumeSpaceReader
{
    WindowsReadResult<VolumeSpaceSnapshot> Read();
}

// Dormant until composed in an approved owned worker. Even managed DriveInfo calls can block in Windows.
internal sealed class DriveVolumeReader : IVolumeSpaceReader
{
    private readonly string _root;
    public DriveVolumeReader(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        if (root.Length != 3 || !char.IsAsciiLetter(root[0]) || root[1] != ':' || root[2] != '\\')
        {
            throw new ArgumentException("VolumeRootMustBeDriveLetter", nameof(root));
        }
        _root = char.ToUpperInvariant(root[0]) + root[1..]; // Pure syntax only; no lookup/discovery at construction.
    }

    public WindowsReadResult<VolumeSpaceSnapshot> Read()
    {
        if (!OperatingSystem.IsWindows()) { return new("UnsupportedPlatform"); }
        try
        {
            var drive = new DriveInfo(_root);
            if (drive.DriveType != DriveType.Fixed) { return new("VolumeTypeUnsupported"); }
            if (!drive.IsReady) { return new("VolumeNotReady"); }
            return new(value: new(drive.TotalSize, drive.AvailableFreeSpace));
        }
        catch (UnauthorizedAccessException) { return new("AccessDenied"); }
        catch (System.Security.SecurityException) { return new("AccessDenied"); }
        catch (DriveNotFoundException) { return new("VolumeNotFound"); }
        catch (IOException) { return new("VolumeReadFailed"); }
    }
}
