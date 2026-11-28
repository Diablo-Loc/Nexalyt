using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Security.Principal;

namespace Nexalyt.Desktop;

internal static class SensorPrerequisite
{
    // Pinned official redistributable, NOT a machine's installed driver or hardware identity.
    internal const string InstallerHash = "1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032";
    internal static async Task<int> InstallAsync()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ".."));
        var path = Path.Combine(root, "prerequisites", "PawnIO_setup.exe");
        using var identity = WindowsIdentity.GetCurrent();
        DevelopmentLab.CheckPath(path, root, identity.User ?? throw new IOException("SensorIdentityUnavailable"));
        using var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (held.Length is < 1 or > 8 * 1024 * 1024 || !CryptographicOperations.FixedTimeEquals(
            await SHA256.HashDataAsync(held).ConfigureAwait(false), Convert.FromHexString(InstallerHash)))
        { throw new IOException("SensorInstallerIntegrityRejected"); }
        using var installer = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, Verb = "runas", WorkingDirectory = Path.GetDirectoryName(path)! })
            ?? throw new IOException("SensorInstallerLaunchFailed");
        // The official interactive installer owns install/upgrade/restart decisions. Never force-kill it.
        await installer.WaitForExitAsync().ConfigureAwait(false);
        return installer.ExitCode;
    }
}
