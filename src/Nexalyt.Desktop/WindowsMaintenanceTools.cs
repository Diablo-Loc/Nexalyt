using System.Diagnostics;
using System.IO;

namespace Nexalyt.Desktop;

internal enum MaintenanceTool { Storage, Applications, Startup, Troubleshooting, Graphics, Recovery }
// Navigation only: no shell commands, arguments, elevation, deletion, repair or arbitrary URI input.
internal static class WindowsMaintenanceTools
{
    internal static string Uri(MaintenanceTool tool) => tool switch
    {
        MaintenanceTool.Graphics => "ms-settings:display-advancedgraphics",
        MaintenanceTool.Recovery => "ms-settings:recovery",
        MaintenanceTool.Storage => "ms-settings:storagesense",
        MaintenanceTool.Applications => "ms-settings:appsfeatures",
        MaintenanceTool.Startup => "ms-settings:startupapps",
        MaintenanceTool.Troubleshooting => "ms-settings:troubleshoot",
        _ => throw new ArgumentOutOfRangeException(nameof(tool))
    };
    internal static string LocalFolder(string path)
    {
        var folder = DeepStorage.ResolveRoot(DeepStorage.Group(path));
        if (!Directory.Exists(folder)) { throw new IOException("SelectedFolderUnavailable"); }
        return folder;
    }
    internal static void OpenFolder(string path)
    {
        var folder = LocalFolder(path);
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var executable = Path.Combine(windows, "explorer.exe");
        WindowsRepair.ProtectedPath(windows, true); WindowsRepair.ProtectedPath(executable, false);
        if ((File.GetAttributes(windows) & FileAttributes.ReparsePoint) != 0 || (File.GetAttributes(executable) & FileAttributes.ReparsePoint) != 0) { throw new IOException("ExplorerPathRejected"); }
        using var lease = File.Open(executable, FileMode.Open, FileAccess.Read, FileShare.Read);
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, WorkingDirectory = windows };
        start.ArgumentList.Add(folder); using var process = Process.Start(start);
    }
    internal static void Open(MaintenanceTool tool)
    { using var process = Process.Start(new ProcessStartInfo { FileName = Uri(tool), UseShellExecute = true, Verb = "open" }); }
}
