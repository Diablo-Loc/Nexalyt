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
    internal const string ScriptHash = "FB8B30EA86C5995A31D99F0F77D1CC513C99E1948B8E7AE984FF40BBD9AC2706";
    private readonly MaintenanceViewModel _model;
    private readonly Grid _surface = new();
    private readonly StackPanel _welcome = new() { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Stretch, MaxWidth = 960, Margin = new Thickness(20) };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.LightSteelBlue, Margin = new Thickness(0, 12, 0, 0) };
    private readonly Button _retry = new() { Content = "Mở lại WinUtil", Margin = new Thickness(0, 16, 0, 0), Visibility = Visibility.Collapsed };
    private readonly System.Windows.Shapes.Path _spinner = new()
    {
        Data = Geometry.Parse("M 23,3 A 20,20 0 1 1 3,23"), Width = 46, Height = 46,
        StrokeThickness = 3, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        RenderTransformOrigin = new Point(.5, .5), RenderTransform = new RotateTransform(), Stretch = Stretch.Uniform
    };
    private bool _opening;
    private bool _attempted;
    private bool _loading = true;

    internal WinUtilEmbeddedView(MaintenanceViewModel model)
    {
        _model = model;
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Nexalyt;component/Themes/Maintenance.xaml", UriKind.Relative) });
        _spinner.Stroke = (Brush)FindResource("Maintenance.Spectrum");
        _retry.Style = (Style)FindResource("Maintenance.Button");
        _status.Text = "Đang mở WinUtil…";
        _status.TextAlignment = TextAlignment.Center;
        _welcome.MaxWidth = 480;
        _welcome.Children.Add(_spinner);
        _welcome.Children.Add(_status);
        _welcome.Children.Add(_retry);
        _welcome.Children.Add(new TextBlock { Text = "Chris Titus Tech · WinUtil " + Version + " · MIT", Foreground = (Brush)FindResource("Maintenance.Muted"), FontSize = 11, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 20, 0, 0) });
        _surface.Children.Add(_welcome);
        _surface.RowDefinitions.Add(new RowDefinition());
        _surface.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var notes = new DockPanel { Margin = new Thickness(0, 7, 0, 0) };
        var logs = new Button { Content = "Phạm vi & nhật ký", Style = (Style)FindResource("Maintenance.Button"), Padding = new Thickness(12, 5, 12, 5) };
        DockPanel.SetDock(logs, Dock.Right);
        logs.Click += (_, _) => ShowScopeAndLog();
        notes.Children.Add(logs);
        notes.Children.Add(new TextBlock { Text = "WinUtil · chọn từng thao tác. Nhật ký và Undo riêng của công cụ.", TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)FindResource("Maintenance.Muted"), FontSize = 11, Margin = new Thickness(0, 0, 12, 0) });
        Grid.SetRow(notes, 1); _surface.Children.Add(notes);
        Content = _surface;
        _retry.Click += async (_, _) => await OpenAsync();
        Loaded += (_, _) => { _model.PropertyChanged -= ModelChanged; _model.PropertyChanged += ModelChanged; OnVisible(this, EventArgs.Empty); };
        Unloaded += (_, _) => { _model.PropertyChanged -= ModelChanged; UpdateSpinner(); };
        IsVisibleChanged += (_, _) => OnVisible(this, EventArgs.Empty);
    }

    // Opening a tab admits one automatic attempt, never a UAC retry loop.
    internal bool AdmitAutomaticOpen(bool visible, bool hasOwner)
    {
        if (!visible || !hasOwner || _attempted || !_model.CanManage) { return false; }
        _attempted = true;
        return true;
    }

    private async void OnVisible(object? sender, EventArgs args)
    {
        UpdateSpinner();
        if (AdmitAutomaticOpen(IsLoaded && IsVisible, Window.GetWindow(this) is not null)) { await OpenAsync(); }
    }

    private void ModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(MaintenanceViewModel.CanManage)) { OnVisible(this, EventArgs.Empty); }
    }

    private void UpdateSpinner()
    {
        _spinner.Visibility = _loading ? Visibility.Visible : Visibility.Collapsed;
        ((RotateTransform)_spinner.RenderTransform).BeginAnimation(RotateTransform.AngleProperty,
            _loading && IsVisible && IsLoaded ? new System.Windows.Media.Animation.DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.1))
            { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever } : null);
    }

    internal static void VerifyScript(string path)
    {
        using var file = File.OpenRead(path);
        if (!string.Equals(Convert.ToHexString(SHA256.HashData(file)), ScriptHash, StringComparison.Ordinal))
        { throw new IOException("WinUtil payload changed."); }
    }

    internal string SessionStatus => _status.Text;

    private void ShowScopeAndLog()
    {
        var text = "Install / AppX: cài, cập nhật hoặc gỡ ứng dụng; dữ liệu ứng dụng có thể bị ảnh hưởng.\nTweaks / Config / Updates: thay đổi cấu hình, dịch vụ hoặc chính sách; một số thao tác cần khởi động lại.\nWin11 Creator: sửa bộ cài ISO được chọn, không làm mới Windows đang chạy.\n\nNexalyt giữ đầy đủ thao tác WinUtil. Chọn theo mục tiêu; không chạy mọi preset cùng lúc. Dọn dẹp, Gỡ ứng dụng và Dịch vụ của Nexalyt có luồng xác nhận/kiểm chứng riêng.\n\nUndo / Restore Defaults có thể đưa về mặc định, không bảo đảm khôi phục mọi giá trị trước đó. Không xem việc đóng phiên hay mã thoát 0 là bằng chứng mọi tác vụ đã thành công.\n\nNhật ký WinUtil gần nhất:\n";
        try
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinUtil", "logs");
            var folder = new DirectoryInfo(root);
            if (!folder.Exists || (folder.Attributes & FileAttributes.ReparsePoint) != 0) { text += "Chưa có nhật ký đọc được."; }
            else
            {
                var file = folder.EnumerateFiles("*.log", SearchOption.TopDirectoryOnly).Take(1000).Where(file => (file.Attributes & FileAttributes.ReparsePoint) == 0).MaxBy(file => file.LastWriteTimeUtc);
                if (file is null) { text += "Chưa có nhật ký đọc được."; }
                else
                {
                    using var input = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    using var reader = new StreamReader(input, System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                    var chars = new char[128 * 1024]; var count = reader.ReadBlock(chars, 0, chars.Length);
                    text += file.Name + "\n" + new string(chars, 0, count) + (reader.Peek() >= 0 ? "\n[Đã đạt giới hạn hiển thị 128K ký tự]" : "");
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { text += "Không đọc được nhật ký; không suy ra tác vụ thành công."; }
        var background = new SolidColorBrush(Color.FromRgb(12, 27, 43));
        var body = new TextBox { Text = text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(16), Background = background, Foreground = Brushes.LightSteelBlue, BorderThickness = new Thickness(0) };
        var dialog = new Window { Title = "WinUtil · phạm vi và nhật ký", Owner = Window.GetWindow(this), Width = 740, Height = 540, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = body, ShowInTaskbar = false, Background = background, FontFamily = new FontFamily("Segoe UI"), FontSize = 13 };
        dialog.ShowDialog();
    }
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
                _loading = false;
                UpdateSpinner();
                _welcome.Visibility = Visibility.Collapsed;
                host.Visibility = Visibility.Visible;
            }
            else
            {
                host.Visibility = Visibility.Hidden;
                _welcome.Visibility = Visibility.Visible;
                if (hadWindow) { _loading = true; UpdateSpinner(); _status.Text = "Giao diện WinUtil đã đóng; còn tác vụ đang kết thúc. Chờ tiến trình hoàn tất."; }
            }
            await Task.WhenAny(exit, Task.Delay(250));
        }
        await exit;
        _status.Text = "WinUtil đã kết thúc. Mã thoát " + child.ExitCode.ToString(CultureInfo.InvariantCulture) +
            ". Xem nhật ký WinUtil để kiểm tra từng tác vụ.";
    }
    private async Task OpenAsync()
    {
        if (!_model.CanManage || _opening) { return; }
        _opening = true;
        WinUtilWindowHost? host = null;
        _retry.Visibility = Visibility.Collapsed;
        _loading = true;
        UpdateSpinner();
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
            const int section = 0;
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
                _model.WinUtilCloseRequest = (stopTasks, token) => WinUtilLaunchTransport.RequestCloseAsync(pipe, stopTasks, token);
                try { await ObserveSessionAsync(child, host); }
                finally { _model.WinUtilCloseRequest = null; }
            });
        }
        catch (Win32Exception error) when (error.NativeErrorCode == 1223) { _status.Text = "Đã hủy UAC."; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception or InvalidOperationException or OperationCanceledException)
        { _status.Text = "Chưa mở được WinUtil. " + error.Message; }
        finally
        {
            if (host is not null) { _surface.Children.Remove(host); host.Dispose(); host = null; }
            _welcome.Visibility = Visibility.Visible;
            _loading = false;
            UpdateSpinner();
            _retry.Visibility = Visibility.Visible;
            _opening = false;
        }
    }
}

internal sealed class WinUtilWindowHost : HwndHost
{
    protected override HandleRef BuildWindowCore(HandleRef parent)
    {
        // A clipped, caption-free dark host must never expose a white STATIC label.
        var handle = CreateWindowExW(0, "static", "", 0x56000004, 0, 0, 1, 1, parent.Handle, 0, 0, 0);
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
    internal Func<bool, CancellationToken, Task<int>>? WinUtilCloseRequest { get; set; }
    internal bool EmbeddedWinUtilOpen { get; private set; }
    internal async Task<bool> CloseEmbeddedWinUtilAsync(bool stopTasks, CancellationToken token)
    {
        // Startup/UAC admission may still be finishing when the host is closed.
        for (var attempt = 0; EmbeddedWinUtilOpen && WinUtilCloseRequest is null && attempt < 20; attempt++)
        { await Task.Delay(250, token); }
        while (EmbeddedWinUtilOpen)
        {
            if (WinUtilCloseRequest is not { } close) { return false; }
            var reply = await close(stopTasks, token);
            token.ThrowIfCancellationRequested();
            if (reply < 0) { return !EmbeddedWinUtilOpen; }
            if (reply == 1) { return true; }
            await Task.Delay(250, token);
        }
        return true;
    }
    internal async Task RunEmbeddedWinUtilAsync(Func<Task> run)
    {
        if (!CanManage) { return; }
        EmbeddedWinUtilOpen = true;
        SetBusy(true);
        Status = "WinUtil đang mở. Đóng cửa sổ WinUtil khi các tác vụ đã kết thúc.";
        Changed(nameof(Status));
        try { _active = run(); await _active; }
        finally
        {
            _active = null;
            EmbeddedWinUtilOpen = false;
            Status = "Phiên WinUtil đã kết thúc. Xem nhật ký của công cụ để kiểm tra tác vụ.";
            Changed(nameof(Status));
            SetBusy(false);
        }
    }
}
