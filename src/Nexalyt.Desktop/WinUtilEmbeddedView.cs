using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Nexalyt.Desktop;

// WinUtil owns its UI thread and jobs in a dedicated elevated process.
// Nexalyt hosts its window and waits for its normal exit, never kills its work.
internal sealed class WinUtilEmbeddedView : UserControl
{
    internal const string Version = "26.11.13";
    internal const string ScriptHash = "A41AE1C2ACD4E0F0509C1977C46989BF15AEE67CB04F9D95161FC271B2CFF161";
    private readonly MaintenanceViewModel _model;
    private readonly Grid _surface = new();
    private readonly StackPanel _welcome = new() { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 600 };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightSteelBlue, Margin = new Thickness(0, 12, 0, 0) };
    private readonly Button _open = new() { Content = "Mở WinUtil " + Version, Padding = new Thickness(20, 10, 20, 10), Margin = new Thickness(0, 16, 0, 0) };
    private bool _opening;

    internal WinUtilEmbeddedView(MaintenanceViewModel model)
    {
        _model = model;
        _welcome.Children.Add(new TextBlock { Text = "Chris Titus Tech · WinUtil", FontSize = 24, Foreground = Brushes.White });
        _welcome.Children.Add(new TextBlock { Text = "Install · Tweaks · Config · Updates · Win11ISO · AppX", Foreground = Brushes.LightSteelBlue, Margin = new Thickness(0, 12, 0, 0), TextWrapping = TextWrapping.Wrap });
        _welcome.Children.Add(new TextBlock { Text = "WinUtil yêu cầu UAC. Các thay đổi Windows được thực hiện theo lựa chọn trong công cụ gốc. Đóng WinUtil trước khi đóng Nexalyt.", Foreground = Brushes.LightSteelBlue, Margin = new Thickness(0, 12, 0, 0), TextWrapping = TextWrapping.Wrap });
        _welcome.Children.Add(_open);
        _welcome.Children.Add(_status);
        _surface.Children.Add(_welcome);
        Content = _surface;
        _open.Click += Open;
    }

    internal static void VerifyScript(string path)
    {
        using var file = File.OpenRead(path);
        if (!string.Equals(Convert.ToHexString(SHA256.HashData(file)), ScriptHash, StringComparison.Ordinal))
        { throw new IOException("WinUtil payload changed."); }
    }

    internal static ProcessStartInfo StartInfo(string script, nint handle, int parentId, long parentTicks)
    {
        if (handle == 0 || parentId <= 0 || parentTicks <= 0) { throw new ArgumentException("Invalid embedding identity."); }
        var executable = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var start = new ProcessStartInfo(executable) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Path.GetDirectoryName(script)! };
        foreach (var value in new[] { "-NoProfile", "-STA", "-ExecutionPolicy", "Bypass", "-File", script,
            "-NexalytParentId", parentId.ToString(CultureInfo.InvariantCulture),
            "-NexalytParentTicks", parentTicks.ToString(CultureInfo.InvariantCulture),
            "-NexalytParentHandle", handle.ToInt64().ToString(CultureInfo.InvariantCulture) })
        { start.ArgumentList.Add(value); }
        return start;
    }

    internal string SessionStatus => _status.Text;
    internal async Task ObserveSessionAsync(Process child, WinUtilWindowHost host)
    {
        _status.Text = "Đang khởi tạo WinUtil…";
        var exit = child.WaitForExitAsync();
        var hadWindow = false;
        while (!exit.IsCompleted)
        {
            if (host.ContainsChildFrom(child.Id))
            {
                hadWindow = true;
                _welcome.Visibility = Visibility.Collapsed;
                host.Visibility = Visibility.Visible;
            }
            else
            {
                host.Visibility = Visibility.Hidden;
                _welcome.Visibility = Visibility.Visible;
                if (hadWindow) { _status.Text = "Giao diện WinUtil đã đóng; còn tác vụ đang kết thúc. Chờ tiến trình hoàn tất."; }
            }
            await Task.WhenAny(exit, Task.Delay(250));
        }
        await exit;
        _status.Text = "WinUtil đã kết thúc. Mã thoát " + child.ExitCode.ToString(CultureInfo.InvariantCulture) +
            ". Xem nhật ký WinUtil để kiểm tra từng tác vụ.";
    }
    private async void Open(object sender, RoutedEventArgs args)
    {
        if (!_model.CanManage || _opening) { return; }
        _opening = true;
        WinUtilWindowHost? host = null;
        _open.IsEnabled = false;
        try
        {
            // Both the script and all ancestors must be protected against replacement
            // between integrity validation and the elevated child opening its file.
            WindowsRepair.AssertInstalled(Path.Combine(AppContext.BaseDirectory, "Nexalyt.exe"));
            var script = Path.Combine(AppContext.BaseDirectory, "ThirdParty", "WinUtil", "winutil.nexalyt.ps1");
            for (var path = script; path is not null && path.Length > 3; path = Path.GetDirectoryName(path))
            {
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) { throw new IOException("WinUtil package redirects a path."); }
                WindowsRepair.ProtectedPath(path, Directory.Exists(path));
            }
            VerifyScript(script);
            host = new WinUtilWindowHost { Visibility = Visibility.Hidden };
            _surface.Children.Add(host);
            _surface.UpdateLayout();
            using var parent = Process.GetCurrentProcess();
            var start = StartInfo(script, host.Handle, parent.Id, parent.StartTime.ToUniversalTime().Ticks);
            await _model.RunEmbeddedWinUtilAsync(async () =>
            {
                using var child = Process.Start(start) ?? throw new IOException("WinUtil did not start.");
                await ObserveSessionAsync(child, host);
            });
        }
        catch (Win32Exception error) when (error.NativeErrorCode == 1223) { _status.Text = "Đã hủy UAC."; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception or InvalidOperationException)
        { _status.Text = "Chưa mở được WinUtil. " + error.Message; }
        finally
        {
            if (host is not null) { _surface.Children.Remove(host); host.Dispose(); host = null; }
            _welcome.Visibility = Visibility.Visible;
            _open.IsEnabled = true;
            _opening = false;
        }
    }
}

internal sealed class WinUtilWindowHost : HwndHost
{
    protected override HandleRef BuildWindowCore(HandleRef parent)
    {
        var handle = CreateWindowExW(0, "static", "Nexalyt WinUtil host", 0x50000000, 0, 0, 1, 1, parent.Handle, 0, 0, 0);
        if (handle == 0) { throw new Win32Exception(Marshal.GetLastWin32Error()); }
        return new HandleRef(this, handle);
    }

    internal bool ContainsChildFrom(int processId)
    {
        var child = GetWindow(Handle, 5); // GW_CHILD on this owned host only.
        return child != 0 && GetWindowThreadProcessId(child, out var owner) != 0 && owner == (uint)processId;
    }

    [DllImport("user32.dll")]
    private static extern nint GetWindow(nint window, uint command);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);

    protected override void DestroyWindowCore(HandleRef window) => DestroyWindow(window.Handle);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowExW(uint extendedStyle, string className, string title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint window);
}

internal sealed partial class MaintenanceViewModel
{
    internal async Task RunEmbeddedWinUtilAsync(Func<Task> run)
    {
        if (!CanManage) { return; }
        SetBusy(true);
        Status = "WinUtil đang mở. Đóng cửa sổ WinUtil khi các tác vụ đã kết thúc.";
        Changed(nameof(Status));
        try { _active = run(); await _active; }
        finally
        {
            _active = null;
            Status = "Phiên WinUtil đã kết thúc. Xem nhật ký của công cụ để kiểm tra tác vụ.";
            Changed(nameof(Status));
            SetBusy(false);
        }
    }
}
