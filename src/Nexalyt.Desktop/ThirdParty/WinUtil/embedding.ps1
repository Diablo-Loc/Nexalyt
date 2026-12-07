function Set-NexalytWinUtilAppearance {
    param([Windows.Window]$Window)
    # UI resources only. Never change the Windows theme or upstream action catalog.
    $palette = @{
        MainBackgroundColor = '#132237'; MainForegroundColor = '#EDF2FA'
        MainGradientTopColor = '#132237'; MainGradientBottomColor = '#0B1524'
        SurfaceBackgroundColor = '#1B2D43'; ToolTipBackgroundColor = '#1B2D43'
        LabelboxForegroundColor = '#B3C3D9'; BorderColor = '#38516D'
        ButtonBackgroundColor = '#22364F'; ButtonForegroundColor = '#EDF2FA'
        ButtonBackgroundMouseoverColor = '#2C4662'; ButtonBackgroundSelectedColor = '#205977'
        ButtonBackgroundPressedColor = '#205977'; LinkForegroundColor = '#6BD5D9'
        LinkHoverForegroundColor = '#A5EBEE'
    }
    foreach ($section in @('Install','Tweaks','Config','Updates','Win11ISO','Appx')) {
        $palette["Button${section}BackgroundColor"] = '#22364F'
        $palette["Button${section}ForegroundColor"] = '#EDF2FA'
    }
    foreach ($key in $palette.Keys) {
        $Window.Resources[$key] = [Windows.Media.SolidColorBrush]::new([Windows.Media.ColorConverter]::ConvertFromString($palette[$key]))
    }
    $Window.Resources['CBorderColor'] = [Windows.Media.ColorConverter]::ConvertFromString('#38516D')
    $Window.Resources['CMainGradientTopColor'] = [Windows.Media.ColorConverter]::ConvertFromString('#132237')
    $Window.Resources['CMainGradientBottomColor'] = [Windows.Media.ColorConverter]::ConvertFromString('#0B1524')
    $Window.Resources['CButtonBackgroundMouseoverColor'] = [Windows.Media.ColorConverter]::ConvertFromString('#2C4662')
    $Window.FontFamily = [Windows.Media.FontFamily]::new('Segoe UI')
}

function Initialize-NexalytEmbedding {
    if (-not $sync.NexalytHost) { throw "Nexalyt host identity is required." }
    $hostIdentity = $sync.NexalytHost
    $parent = [Diagnostics.Process]::GetProcessById($hostIdentity.Id)
    try {
        if ($parent.StartTime.ToUniversalTime().Ticks -ne $hostIdentity.Ticks -or
            $parent.SessionId -ne [Diagnostics.Process]::GetCurrentProcess().SessionId) { throw "Nexalyt host changed." }
    } finally { $parent.Dispose() }
    Set-NexalytWinUtilAppearance -Window $sync.Form
    if ($hostIdentity.ContainsKey('Section')) {
        # Navigation only: no preset, installation or tweak is selected/applied.
        Invoke-WPFTab ("WPFTab" + ([int]$hostIdentity.Section + 1) + "BT")
    }

    if (-not ("Nexalyt.WinUtilWindow" -as [type])) {
        Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
namespace Nexalyt {
    public static class WinUtilWindow {
        [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] public static extern IntPtr GetParent(IntPtr child);
        [DllImport("user32.dll", SetLastError=true)] public static extern IntPtr SetParent(IntPtr child, IntPtr parent);
        [DllImport("user32.dll", SetLastError=true)] public static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
        [DllImport("user32.dll", SetLastError=true)] public static extern bool GetClientRect(IntPtr window, out Rect rect);
        [DllImport("user32.dll", SetLastError=true)] public static extern bool MoveWindow(IntPtr window, int x, int y, int width, int height, bool repaint);
        [DllImport("user32.dll", EntryPoint="SetWindowLongPtrW", SetLastError=true)] public static extern IntPtr SetStyle(IntPtr window, int index, IntPtr value);
        [DllImport("user32.dll", EntryPoint="GetWindowLongPtrW", SetLastError=true)] public static extern IntPtr GetStyle(IntPtr window, int index);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr window, uint flags);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr window);
        [DllImport("user32.dll", SetLastError=true)] public static extern bool PostMessageW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
        public static void HostState(IntPtr parent, uint expectedPid, bool minimize) {
            IntPtr root=GetAncestor(parent,2);
            uint actual;
            if (root==IntPtr.Zero || GetWindowThreadProcessId(root,out actual)==0 || actual!=expectedPid) throw new InvalidOperationException("Nexalyt host window changed.");
            int command=minimize ? 0xF020 : IsZoomed(root) ? 0xF120 : 0xF030;
            if (!PostMessageW(root,0x112,new IntPtr(command),IntPtr.Zero)) throw new InvalidOperationException("Nexalyt window command failed.");
        }
        public static void Attach(IntPtr child, IntPtr parent, uint expectedPid) {
            uint actual;
            if (GetWindowThreadProcessId(parent, out actual)==0 || actual!=expectedPid) throw new InvalidOperationException("Nexalyt window owner changed.");
            long style=GetStyle(child,-16).ToInt64();
            SetStyle(child,-16,new IntPtr((style & ~0x80000000L) | 0x40000000L));
            SetParent(child,parent);
            if (GetParent(child)!=parent) throw new InvalidOperationException("WinUtil attachment failed.");
            uint verified;
            if (GetWindowThreadProcessId(parent,out verified)==0 || verified!=expectedPid) throw new InvalidOperationException("Nexalyt window lost.");
        }
        public static void Detach(IntPtr child) {
            SetParent(child,IntPtr.Zero);
            long style=GetStyle(child,-16).ToInt64();
            SetStyle(child,-16,new IntPtr((style & ~0x40000000L) | 0x80000000L));
        }
    }
}
"@
    }
    $sync.Form.WindowStyle = [Windows.WindowStyle]::None
    $sync.Form.ResizeMode = [Windows.ResizeMode]::NoResize
    $sync.Form.MinWidth = 0
    $sync.Form.MinHeight = 0
    $sync.Form.ShowInTaskbar = $false
    # Establish and verify native parentage while the child is still hidden.
    # An attachment failure must throw before upstream ShowDialog can run.
        $hostIdentity = $sync.NexalytHost
        $handle = ([Windows.Interop.WindowInteropHelper]::new($sync.Form)).EnsureHandle()
        [Nexalyt.WinUtilWindow]::Attach($handle, [IntPtr]$hostIdentity.Handle, [uint32]$hostIdentity.Id)
        $sync.NexalytChildHandle = $handle
        $sync.NexalytSize = ""
        $timer = [Windows.Threading.DispatcherTimer]::new()
        $timer.Interval = [TimeSpan]::FromMilliseconds(250)
        $timer.Add_Tick({
            $hostIdentity = $sync.NexalytHost
            $parentAlive = $false
            try {
                $parent = [Diagnostics.Process]::GetProcessById($hostIdentity.Id)
                try { $parentAlive = -not $parent.HasExited -and $parent.StartTime.ToUniversalTime().Ticks -eq $hostIdentity.Ticks }
                finally { $parent.Dispose() }
            } catch [ArgumentException] { }
            $rect = [Nexalyt.WinUtilWindow+Rect]::new()
            if (-not $parentAlive -or -not [Nexalyt.WinUtilWindow]::GetClientRect([IntPtr]$hostIdentity.Handle, [ref]$rect)) {
                # Keep WinUtil's active-job close workflow available if its host exits.
                $sync.NexalytTimer.Stop()
                [Nexalyt.WinUtilWindow]::Detach($sync.NexalytChildHandle)
                $sync.Form.ShowInTaskbar = $true
                $sync.Form.WindowStyle = [Windows.WindowStyle]::SingleBorderWindow
                $sync.Form.ResizeMode = [Windows.ResizeMode]::CanResize
                $sync.Form.Width = 1100
                $sync.Form.Height = 760
                $sync.Form.Title = "WinUtil - Nexalyt host closed"
                return
            }
            $width = [Math]::Max(1, $rect.Right)
            $height = [Math]::Max(1, $rect.Bottom)
            $size = "$width/$height"
            if ($sync.NexalytSize -ne $size) {
                if (-not [Nexalyt.WinUtilWindow]::MoveWindow($sync.NexalytChildHandle, 0, 0, $width, $height, $true)) { throw "WinUtil resize failed." }
                $sync.NexalytSize = $size
            }
        })
        $sync.NexalytTimer = $timer
        $timer.Start()
    $sync.Form.Add_StateChanged({
        if ($sync.Form.WindowState -ne [Windows.WindowState]::Normal) {
            $minimize = $sync.Form.WindowState -eq [Windows.WindowState]::Minimized
            $sync.Form.WindowState = [Windows.WindowState]::Normal
            $sync.NexalytSize = ""
            [Nexalyt.WinUtilWindow]::HostState([IntPtr]$sync.NexalytHost.Handle, [uint32]$sync.NexalytHost.Id, $minimize)
        }
    })
    $sync.Form.Add_Closed({ if ($sync.NexalytTimer) { $sync.NexalytTimer.Stop() } })
}
