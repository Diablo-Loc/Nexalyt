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
using System.Windows.Automation;
using System.Windows.Controls.Primitives;

namespace Nexalyt.Desktop;

// WinUtil owns its UI thread and jobs in a dedicated elevated process.
// Nexalyt hosts its window and waits for its normal exit, never kills its work.
internal sealed class WinUtilEmbeddedView : UserControl
{
    internal const string Version = "26.11.13";
    internal const string ScriptHash = "8DB6BADC4B161D872A26A737F08D8B949A9ED7FF8D196C89AF46B72FE019CDB1";
    private readonly MaintenanceViewModel _model;
    private readonly Grid _surface = new();
    private readonly StackPanel _welcome = new() { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Stretch, MaxWidth = 960, Margin = new Thickness(20) };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightSteelBlue, Margin = new Thickness(0, 12, 0, 0) };
    private readonly UniformGrid _tools = new() { Columns = 2, Margin = new Thickness(-5, 14, -5, 12) };
    private bool _opening;

    internal WinUtilEmbeddedView(MaintenanceViewModel model)
    {
        _model = model;
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Nexalyt;component/Themes/Maintenance.xaml", UriKind.Relative) });
        _welcome.Children.Add(new TextBlock { Text = "Công cụ Windows", FontSize = 24, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Maintenance.Text") });
        _welcome.Children.Add(new TextBlock { Text = "Mở một khu vực, rồi chọn thao tác trong công cụ.", Foreground = (Brush)FindResource("Maintenance.Muted"), Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap });
        var labels = new[] { ("Cài ứng dụng", "Install · Tìm, cài và cập nhật phần mềm", "\uE896"), ("Tinh chỉnh", "Tweaks · Chọn thay đổi theo nhu cầu", "\uE713"), ("Công cụ hệ thống", "Config · Tính năng và tiện ích Windows", "\uE90F"), ("Windows Update", "Updates · Quản lý chế độ cập nhật", "\uE895"), ("Tạo ISO Windows", "Win11ISO · Chuẩn bị bộ cài Windows 11", "\uE958"), ("Ứng dụng hệ thống", "AppX · Quản lý gói ứng dụng Windows", "\uE71D") };
        for (var section = 0; section < labels.Length; section++)
        {
            var (title, description, glyph) = labels[section];
            var content = new Grid();
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            content.ColumnDefinitions.Add(new ColumnDefinition());
            content.Children.Add(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 22, Foreground = (Brush)FindResource("Maintenance.Spectrum"), VerticalAlignment = VerticalAlignment.Center });
            var text = new StackPanel { Margin = new Thickness(10, 0, 0, 0) };
            text.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 15 });
            text.Children.Add(new TextBlock { Text = description, Foreground = (Brush)FindResource("Maintenance.Muted"), FontSize = 12, Margin = new Thickness(0, 5, 0, 0), TextWrapping = TextWrapping.Wrap });
            Grid.SetColumn(text, 1);
            content.Children.Add(text);
            var button = new Button { Content = content, Tag = section, Style = (Style)FindResource("Maintenance.Button"), Margin = new Thickness(5), Padding = new Thickness(16, 14, 16, 14), HorizontalContentAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(button, title);
            button.Click += Open;
            _tools.Children.Add(button);
        }
        _welcome.Children.Add(_tools);
        _welcome.Children.Add(new TextBlock { Text = "Cần xác nhận UAC khi mở. Các thao tác do bạn chọn trong WinUtil; đóng công cụ sau khi tác vụ hoàn tất.", Foreground = (Brush)FindResource("Maintenance.Muted"), TextWrapping = TextWrapping.Wrap });
        _welcome.Children.Add(new TextBlock { Text = "Chris Titus Tech · WinUtil " + Version + " · MIT", Foreground = (Brush)FindResource("Maintenance.Muted"), FontSize = 11, Margin = new Thickness(0, 12, 0, 0) });
        _welcome.Children.Add(_status);
        _surface.Children.Add(_welcome);
        Content = _surface;
        SizeChanged += (_, _) => _tools.Columns = ActualWidth < 620 ? 1 : 2;
    }

    internal static void VerifyScript(string path)
    {
        using var file = File.OpenRead(path);
        if (!string.Equals(Convert.ToHexString(SHA256.HashData(file)), ScriptHash, StringComparison.Ordinal))
        { throw new IOException("WinUtil payload changed."); }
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
        _tools.IsEnabled = false;
        try
        {
            var script = Path.Combine(AppContext.BaseDirectory, "ThirdParty", "WinUtil", "winutil.nexalyt.ps1");
            var bytes = WinUtilLaunchTransport.ReadPayload(script);
            host = new WinUtilWindowHost { Visibility = Visibility.Hidden };
            _surface.Children.Add(host);
            _surface.UpdateLayout();
            using var parent = Process.GetCurrentProcess();
            var pipeName = Guid.NewGuid().ToString("N");
            using var pipe = WinUtilLaunchTransport.CreatePipe(pipeName);
            var section = (int)((Button)sender).Tag;
            var start = WinUtilLaunchTransport.StartInfo(WinUtilLaunchTransport.Loader(pipeName, ScriptHash, host.Handle, parent.Id, parent.StartTime.ToUniversalTime().Ticks, section));
            await _model.RunEmbeddedWinUtilAsync(async () =>
            {
                _status.Text = "Đang chờ xác nhận UAC…";
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
                using var child = Process.Start(start) ?? throw new IOException("WinUtil did not start.");
                try { await WinUtilLaunchTransport.SendAsync(pipe, child, bytes); }
                catch
                {
                    pipe.Dispose();
                    await child.WaitForExitAsync();
                    throw;
                }
                await ObserveSessionAsync(child, host);
            });
        }
        catch (Win32Exception error) when (error.NativeErrorCode == 1223) { _status.Text = "Đã hủy UAC."; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception or InvalidOperationException or OperationCanceledException)
        { _status.Text = "Chưa mở được WinUtil. " + error.Message; }
        finally
        {
            if (host is not null) { _surface.Children.Remove(host); host.Dispose(); host = null; }
            _welcome.Visibility = Visibility.Visible;
            _tools.IsEnabled = true;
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
