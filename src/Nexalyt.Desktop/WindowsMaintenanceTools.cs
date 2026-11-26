using System.Diagnostics;

namespace Nexalyt.Desktop;

internal enum MaintenanceTool { Storage, Applications, Startup, Troubleshooting }
// Navigation only: no shell commands, arguments, elevation, deletion, repair or arbitrary URI input.
internal static class WindowsMaintenanceTools
{
    internal static string Uri(MaintenanceTool tool) => tool switch
    {
        MaintenanceTool.Storage => "ms-settings:storagesense",
        MaintenanceTool.Applications => "ms-settings:appsfeatures",
        MaintenanceTool.Startup => "ms-settings:startupapps",
        MaintenanceTool.Troubleshooting => "ms-settings:troubleshoot",
        _ => throw new ArgumentOutOfRangeException(nameof(tool))
    };
    internal static void Open(MaintenanceTool tool)
    { using var process = Process.Start(new ProcessStartInfo { FileName = Uri(tool), UseShellExecute = true, Verb = "open" }); }
}
