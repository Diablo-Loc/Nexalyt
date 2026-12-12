function Initialize-NexalytWindowInterop {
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
        [DllImport("user32.dll", SetLastError=true)] public static extern bool GetWindowRect(IntPtr window, out Rect rect);
        [DllImport("user32.dll", SetLastError=true)] public static extern int MapWindowPoints(IntPtr from, IntPtr to, ref Rect rect, uint points);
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
        [DllImport("user32.dll")] public static extern IntPtr GetWindowDpiAwarenessContext(IntPtr window);
        [DllImport("user32.dll")] public static extern IntPtr GetThreadDpiAwarenessContext();
        [DllImport("user32.dll", SetLastError=true)] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] public static extern bool AreDpiAwarenessContextsEqual(IntPtr first, IntPtr second);
        public static bool SameDpi(IntPtr first, IntPtr second) {
            return AreDpiAwarenessContextsEqual(GetWindowDpiAwarenessContext(first),GetWindowDpiAwarenessContext(second));
        }
        public static Rect BoundsInParent(IntPtr child, IntPtr parent, uint expectedPid) {
            uint actual;
            Rect rect;
            if(GetParent(child)!=parent || GetWindowThreadProcessId(parent,out actual)==0 || actual!=expectedPid ||
               !GetWindowRect(child,out rect)) throw new InvalidOperationException("WinUtil geometry owner changed.");
            MapWindowPoints(IntPtr.Zero,parent,ref rect,2);
            return rect;
        }
        public static void PrepareThread(IntPtr parent, uint expectedPid) {
            uint actual;
            if(GetWindowThreadProcessId(parent,out actual)==0 || actual!=expectedPid) throw new InvalidOperationException("Nexalyt DPI parent changed.");
            IntPtr context=GetWindowDpiAwarenessContext(parent);
            if(context==IntPtr.Zero || SetThreadDpiAwarenessContext(context)==IntPtr.Zero ||
               !AreDpiAwarenessContextsEqual(context,GetThreadDpiAwarenessContext())) throw new InvalidOperationException("WinUtil DPI context could not be matched.");
        }
        public static void Attach(IntPtr child, IntPtr parent, uint expectedPid) {
            uint actual;
            if (GetWindowThreadProcessId(parent, out actual)==0 || actual!=expectedPid) throw new InvalidOperationException("Nexalyt window owner changed.");
            if (!SameDpi(child,parent)) throw new InvalidOperationException("WinUtil DPI contexts differ.");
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
}

function Initialize-NexalytUiThread {
    Initialize-NexalytWindowInterop
    $identity = $sync.NexalytHost
    $parent = [Diagnostics.Process]::GetProcessById($identity.Id)
    try {
        if ($parent.StartTime.ToUniversalTime().Ticks -ne $identity.Ticks -or $parent.SessionId -ne [Diagnostics.Process]::GetCurrentProcess().SessionId) { throw 'Nexalyt DPI host changed.' }
    } finally { $parent.Dispose() }
    # Only this dedicated UI thread; never alter Windows display settings or the host process.
    [AppContext]::SetSwitch('Switch.System.Windows.DoNotScaleForDpiChanges',$false)
    [Nexalyt.WinUtilWindow]::PrepareThread([IntPtr]$identity.Handle,[uint32]$identity.Id)
}

function ConvertTo-NexalytWinUtilXaml {
    param([string]$Source, [ValidateSet('vi','en')][string]$Language = 'en')
    # Transform presentation only. Preserve every named control and upstream handler.
    [xml]$document = $Source
    $ns = [Xml.XmlNamespaceManager]::new($document.NameTable)
    $ns.AddNamespace('p','http://schemas.microsoft.com/winfx/2006/xaml/presentation')
    $ns.AddNamespace('x','http://schemas.microsoft.com/winfx/2006/xaml')
    $nav = $document.SelectSingleNode('//*[@Name="NavDockPanel"]',$ns)
    if ($nav) {
        $wrap = $document.CreateElement('WrapPanel',$nav.NamespaceURI)
        foreach ($attribute in $nav.Attributes) { $wrap.SetAttribute($attribute.Name,$attribute.Value) }
        while ($nav.HasChildNodes) { [void]$wrap.AppendChild($nav.FirstChild) }
        [void]$nav.ParentNode.ReplaceChild($wrap,$nav)
        $header = $wrap.ParentNode
        $rows = $document.CreateElement('Grid.RowDefinitions',$header.NamespaceURI)
        foreach ($index in 0..1) {
            $row = $document.CreateElement('RowDefinition',$header.NamespaceURI)
            $row.SetAttribute('Height','Auto'); [void]$rows.AppendChild($row)
        }
        [void]$header.PrependChild($rows)
        $wrap.SetAttribute('Grid.ColumnSpan','2')
        $wrap.SetAttribute('Margin','8,6,8,2')
        $search = $document.SelectSingleNode('//*[@Name="GridBesideNavDockPanel"]',$ns)
        $search.SetAttribute('Grid.Row','1'); $search.SetAttribute('Grid.Column','0')
        $search.SetAttribute('Grid.ColumnSpan','2'); $search.SetAttribute('Margin','4,0,4,6')
        $appx = $document.CreateElement('ToggleButton',$wrap.NamespaceURI)
        $appx.SetAttribute('Name','WPFTab6BT'); $appx.SetAttribute('Content','AppX')
        $appx.SetAttribute('Style','{StaticResource TabToggleButton}')
        $appx.SetAttribute('Background','{DynamicResource ButtonAppxBackgroundColor}')
        $appx.SetAttribute('Foreground','{DynamicResource ButtonAppxForegroundColor}')
        $appx.SetAttribute('Height','{DynamicResource TabButtonHeight}')
        $appx.SetAttribute('Margin','0,0,5,0')
        [void]$wrap.AppendChild($appx)
        foreach ($button in $wrap.SelectNodes('p:ToggleButton',$ns)) {
            $button.SetAttribute('Width','Auto'); $button.SetAttribute('MinWidth','84')
            $button.SetAttribute('Padding','12,4'); $button.SetAttribute('FontWeight','SemiBold')
        }
    }
    $themeItem = $document.SelectSingleNode('//*[@Name="AutoThemeMenuItem"]',$ns)
    if ($themeItem) {
        $item = $document.CreateElement('MenuItem',$themeItem.NamespaceURI)
        $item.SetAttribute('Name','NexalytThemeMenuItem'); $item.SetAttribute('Header','Nexalyt')
        [void]$themeItem.ParentNode.PrependChild($item)
    }
    foreach ($name in @('WPFMinimizeButton','WPFMaximizeButton')) {
        $control = $document.SelectSingleNode('//*[@Name="' + $name + '"]',$ns)
        if ($control) { $control.SetAttribute('Visibility','Collapsed') }
    }
    $close = $document.SelectSingleNode('//*[@Name="WPFCloseButton"]',$ns)
    if ($close) { $close.SetAttribute('ToolTip','Close WinUtil workspace'); $close.SetAttribute('AutomationProperties.Name','Close WinUtil workspace') }
    foreach ($style in $document.SelectNodes('//p:Style[@x:Key="AppEntryBorderStyle"]',$ns)) {
        foreach ($setter in $style.SelectNodes('p:Setter',$ns)) {
            switch ($setter.GetAttribute('Property')) {
                'BorderBrush' { $setter.SetAttribute('Value','{DynamicResource BorderColor}') }
                'CornerRadius' { $setter.SetAttribute('Value','10') }
                'Padding' { $setter.SetAttribute('Value','10,8') }
            }
        }
    }
    # Replace only the paint templates, retaining styles, commands, names and events.
    foreach ($style in $document.SelectNodes('//p:Window.Resources/p:Style[@TargetType="Button" or @x:Key="TabToggleButton"]',$ns)) {
        $toggle = $style.GetAttribute('Key','http://schemas.microsoft.com/winfx/2006/xaml') -eq 'TabToggleButton'
        $target = if ($toggle) { 'ToggleButton' } else { 'Button' }
        if (-not $toggle) {
            # Padding and scaled text determine height. A fixed row height clips
            # update-profile buttons whose local Padding is larger than the default.
            $height = $style.SelectSingleNode('p:Setter[@Property="Height"]',$ns)
            if ($height) { $height.SetAttribute('Value','Auto') }
            $minimum = $document.CreateElement('Setter',$style.NamespaceURI)
            $minimum.SetAttribute('Property','MinHeight'); $minimum.SetAttribute('Value','32')
            [void]$style.PrependChild($minimum)
            if ($style.GetAttribute('Key','http://schemas.microsoft.com/winfx/2006/xaml') -eq 'SearchBarClearButtonStyle') {
                $width = $document.CreateElement('Setter',$style.NamespaceURI)
                $width.SetAttribute('Property','MinWidth'); $width.SetAttribute('Value','24')
                [void]$style.PrependChild($width)
            }
        }
        $checked = if ($toggle) { '<Trigger Property="IsChecked" Value="True"><Setter TargetName="Frame" Property="Background" Value="{DynamicResource ButtonBackgroundSelectedColor}"/><Setter TargetName="Frame" Property="BorderBrush" Value="#6BD5D9"/></Trigger>' } else { '' }
        $fragment = $document.CreateDocumentFragment()
        $fragment.InnerXml = @"
<Setter xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" Property="Template"><Setter.Value><ControlTemplate TargetType="$target"><Border Name="Frame" Background="{TemplateBinding Background}" BorderBrush="{DynamicResource BorderColor}" BorderThickness="1" CornerRadius="8" Padding="{TemplateBinding Padding}"><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Border><ControlTemplate.Triggers><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Frame" Property="Background" Value="{DynamicResource ButtonBackgroundMouseoverColor}"/></Trigger><Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Frame" Property="BorderBrush" Value="#DCF0FF"/><Setter TargetName="Frame" Property="BorderThickness" Value="2"/></Trigger><Trigger Property="IsPressed" Value="True"><Setter TargetName="Frame" Property="Opacity" Value=".78"/></Trigger><Trigger Property="IsEnabled" Value="False"><Setter TargetName="Frame" Property="Opacity" Value=".4"/></Trigger>$checked</ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
"@
        $old = $style.SelectSingleNode('p:Setter[@Property="Template"]',$ns)
        if ($old) { [void]$style.ReplaceChild($fragment.FirstChild,$old) }
        else { [void]$style.PrependChild($fragment.FirstChild) }
    }
    if ($Language -eq 'vi') {
        # Labels only: names, tags, package IDs, commands and catalog data stay original.
        $labels = @{
            WPFTab1BT='Ứng dụng'; WPFTab2BT='Tinh chỉnh'; WPFTab3BT='Công cụ'; WPFTab4BT='Cập nhật'; WPFTab5BT='Tạo ISO'; WPFTab6BT='App hệ thống'
            WPFInstall='Cài / cập nhật'; WPFUninstall='Gỡ ứng dụng'; WPFInstallUpgrade='Cập nhật tất cả'
            WPFInstallSelectedAppx='Cài mục đã chọn'; WPFRemoveSelectedAppx='Gỡ mục đã chọn'
            WPFSelectAllAppx='Chọn tất cả'; WPFClearAppxSelection='Bỏ chọn'; WPFDefaultAppxSelection='Chọn mặc định'
            WPFtweaksbutton='Áp dụng'; WPFundoall='Hoàn tác mục đã chọn'; WPFClearTweaksSelection='Bỏ chọn'
            WPFClearInstallSelection='Bỏ chọn'; WPFCollapseAllCategories='Thu gọn nhóm'; WPFExpandAllCategories='Mở rộng nhóm'
            WPFGetInstalled='Chọn ứng dụng đã cài'; WPFGetInstalledTweaks='Đọc tinh chỉnh hiện tại'; WPFBackToTweaks='Về Tinh chỉnh'
        }
        foreach ($name in $labels.Keys) {
            $control = $document.SelectSingleNode('//*[@Name="' + $name + '"]',$ns)
            if (-not $control) { continue }
            if ($control.HasAttribute('Content')) { $control.SetAttribute('Content',$labels[$name]) }
            else {
                $text = $control.SelectSingleNode('.//p:TextBlock',$ns)
                if ($text) { $text.InnerText=$labels[$name] }
            }
            $control.SetAttribute('AutomationProperties.Name',$labels[$name])
        }
        if ($close) { $close.SetAttribute('ToolTip','Đóng khu vực WinUtil'); $close.SetAttribute('AutomationProperties.Name','Đóng khu vực WinUtil') }
    }
    return $document.OuterXml
}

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
        AppInstallUnselectedColor = '#1B2D43'; AppInstallHighlightedColor = '#253F59'
        AppInstallSelectedColor = '#205977'; GroupBorderBackgroundColor = '#132237'
        ComboBoxForegroundColor = '#EDF2FA'; ComboBoxBackgroundColor = '#1B2D43'
        ToggleButtonOnColor = '#6BD5D9'; ToggleButtonOffColor = '#5D7088'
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
    $Window.Resources['HeaderFontFamily'] = [Windows.Media.FontFamily]::new('Segoe UI')
    $Window.Resources['ButtonHeight'] = [double]32
    $Window.Resources['TabButtonHeight'] = [double]34
    $Window.Resources['SearchBarHeight'] = [double]34
    $Window.Resources['ButtonCornerRadius'] = [Windows.CornerRadius]::new(8)
    $Window.Resources['AppEntryMargin'] = [Windows.Thickness]::new(4)
    $themeButton = $Window.FindName('ThemeButton')
    if ($themeButton) {
        # A distinct palette marker prevents the original Auto-theme OS hook
        # from replacing the embedded palette until the user explicitly chooses Auto.
        $themeButton.FontFamily = [Windows.Media.FontFamily]::new('Segoe UI')
        $themeButton.Content = 'N'
    }

}

function Initialize-NexalytClientSurface {
    param([Windows.Window]$Window)
    if ($sync.NexalytCanvas) { return }
    $sync.NexalytCanvas = $Window.Content
    # Preserve the upstream authored minimum as a scrollable canvas, not an offscreen HWND.
    $sync.NexalytCanvasMinimumWidth = if ($Window.MinWidth -gt 0) { $Window.MinWidth } else { 800.0 }
    $sync.NexalytCanvasMinimumHeight = if ($Window.MinHeight -gt 0) { $Window.MinHeight } else { 600.0 }
    $scroll = [Windows.Controls.ScrollViewer]::new()
    $scroll.HorizontalScrollBarVisibility = [Windows.Controls.ScrollBarVisibility]::Auto
    $scroll.VerticalScrollBarVisibility = [Windows.Controls.ScrollBarVisibility]::Auto
    $scroll.CanContentScroll = $false
    $scroll.SetResourceReference([Windows.Controls.Control]::BackgroundProperty,'MainBackgroundColor')
    # The upstream scrollbar template rotates a fixed-width track. Use a local
    # orientation-aware template so narrow-window access remains visibly usable.
    $barStyle = [Windows.Markup.XamlReader]::Parse(@'
<Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="{x:Type ScrollBar}">
 <Setter Property="Width" Value="12"/><Setter Property="Height" Value="Auto"/><Setter Property="Background" Value="#0B1524"/>
 <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="{x:Type ScrollBar}">
  <Grid Background="{TemplateBinding Background}"><Track x:Name="PART_Track" Orientation="{TemplateBinding Orientation}" IsDirectionReversed="True" Minimum="{TemplateBinding Minimum}" Maximum="{TemplateBinding Maximum}" ViewportSize="{TemplateBinding ViewportSize}" Value="{Binding Value,RelativeSource={RelativeSource TemplatedParent},Mode=TwoWay}">
   <Track.DecreaseRepeatButton><RepeatButton x:Name="Before" Command="{x:Static ScrollBar.PageUpCommand}" Focusable="False"><RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
   <Track.Thumb><Thumb x:Name="Grip" MinHeight="24" Background="#557A96"><Thumb.Template><ControlTemplate TargetType="Thumb"><Border Background="{TemplateBinding Background}" CornerRadius="5" Margin="2"/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
   <Track.IncreaseRepeatButton><RepeatButton x:Name="After" Command="{x:Static ScrollBar.PageDownCommand}" Focusable="False"><RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
  </Track></Grid>
  <ControlTemplate.Triggers>
   <Trigger Property="Orientation" Value="Horizontal"><Setter TargetName="PART_Track" Property="IsDirectionReversed" Value="False"/><Setter TargetName="Grip" Property="MinHeight" Value="0"/><Setter TargetName="Grip" Property="MinWidth" Value="24"/><Setter TargetName="Before" Property="Command" Value="{x:Static ScrollBar.PageLeftCommand}"/><Setter TargetName="After" Property="Command" Value="{x:Static ScrollBar.PageRightCommand}"/></Trigger>
   <Trigger SourceName="Grip" Property="IsMouseOver" Value="True"><Setter TargetName="Grip" Property="Background" Value="#79BDC5"/></Trigger>
   <Trigger SourceName="Grip" Property="IsDragging" Value="True"><Setter TargetName="Grip" Property="Background" Value="#6BD5D9"/></Trigger>
  </ControlTemplate.Triggers>
 </ControlTemplate></Setter.Value></Setter>
 <Style.Triggers><Trigger Property="Orientation" Value="Horizontal"><Setter Property="Width" Value="Auto"/><Setter Property="Height" Value="12"/></Trigger></Style.Triggers>
</Style>
'@)
    $scroll.Resources.Add([Windows.Controls.Primitives.ScrollBar],$barStyle)
    $Window.Content = $null
    # Preserve text and hit targets at their authored size. The outer viewport
    # scrolls only below the supported canvas minimum; never shrink the whole app.
    $scroll.Content = $sync.NexalytCanvas
    $Window.Content = $scroll
    $sync.NexalytClientScroll = $scroll
    $tabs = $Window.FindName('WPFTabNav')
    if ($tabs) {
        $tabs.Add_SelectionChanged({
            param($sender,$eventArgs)
            if ([object]::ReferenceEquals($sender,$eventArgs.OriginalSource)) { $sync.NexalytClientScroll.ScrollToHome() }
        })
    }
}

function Set-NexalytCanvasSize {
    param([double]$Width,[double]$Height)
    $sync.NexalytCanvas.Width = [Math]::Max($sync.NexalytCanvasMinimumWidth,$Width)
    $sync.NexalytCanvas.Height = [Math]::Max($sync.NexalytCanvasMinimumHeight,$Height)
    # A finite layout preserves inner virtual/list scrolling and readable text.
    # Narrow hosts use the orientation-aware outer scrollbars instead of scaling.
    $updateTab = $sync.Form.FindName('WPFTab4')
    if ($updateTab -and $updateTab.Content -is [Windows.Controls.ScrollViewer]) {
        foreach ($child in $updateTab.Content.Content.Children) {
            if ($child -is [Windows.Controls.Primitives.UniformGrid]) { $child.Columns = if ($Width -lt 1050) { 1 } else { 3 } }
        }
    }
    $sync.Form.UpdateLayout()
}

function Set-NexalytViewport {
    param([int]$Width,[int]$Height)
    $width = [Math]::Max(1,$Width)
    $height = [Math]::Max(1,$Height)
    $source = [Windows.Interop.HwndSource]::FromHwnd($sync.NexalytChildHandle)
    $dip = $source.CompositionTarget.TransformFromDevice.Transform([Windows.Vector]::new($width,$height))
    $size = "$width/$height/$($dip.X)/$($dip.Y)"
    $bounds = [Nexalyt.WinUtilWindow]::BoundsInParent($sync.NexalytChildHandle,[IntPtr]$sync.NexalytHost.Handle,[uint32]$sync.NexalytHost.Id)
    $drifted = $bounds.Left -ne 0 -or $bounds.Top -ne 0 -or $bounds.Right -ne $width -or $bounds.Bottom -ne $height
    $logicalChanged = [Math]::Abs($sync.Form.Width-$dip.X) -gt .01 -or [Math]::Abs($sync.Form.Height-$dip.Y) -gt .01
    if ($sync.NexalytSize -ne $size -or $drifted -or $logicalChanged) {
        # WPF setters can reposition a reparented Window. Apply them first; native
        # geometry is the final authority, checked even when dimensions stay unchanged.
        $sync.Form.Left = 0
        $sync.Form.Top = 0
        $sync.Form.Width = $dip.X
        $sync.Form.Height = $dip.Y
        Set-NexalytCanvasSize -Width $dip.X -Height $dip.Y
        $sync.Form.UpdateLayout()
        if (-not [Nexalyt.WinUtilWindow]::MoveWindow($sync.NexalytChildHandle,0,0,$width,$height,$true)) { throw 'WinUtil resize failed.' }
        $sync.NexalytSize = $size
    }
}

function Request-NexalytViewport {
    if ($sync.NexalytViewportPending -or $sync.NexalytWindowClosed) { return }
    $sync.NexalytViewportPending = $true
    [void]$sync.Form.Dispatcher.BeginInvoke([Windows.Threading.DispatcherPriority]::Loaded,[action]{
        $sync.NexalytViewportPending = $false
        if ($sync.NexalytWindowClosed) { return }
        $rect = [Nexalyt.WinUtilWindow+Rect]::new()
        if ([Nexalyt.WinUtilWindow]::GetClientRect([IntPtr]$sync.NexalytHost.Handle,[ref]$rect)) {
            Set-NexalytViewport -Width $rect.Right -Height $rect.Bottom
        }
    })
}

function Invoke-NexalytDragMove {
    # Embedded content is not a second title bar. Keep drag for the standalone
    # fallback only, after its host has actually disappeared.
    if ($sync.NexalytDetached) { $sync.Form.DragMove() }
}

function Receive-NexalytStatusRequest {
    if (-not $sync.NexalytStatusPipe) { return }
    try {
        if (-not $sync.NexalytStatusRead) {
            $sync.NexalytStatusBuffer = [byte[]]::new(1)
            $sync.NexalytStatusRead = $sync.NexalytStatusPipe.ReadAsync($sync.NexalytStatusBuffer,0,1)
        }
        if (-not $sync.NexalytStatusRead.IsCompleted) { return }
        if ($sync.NexalytStatusRead.GetAwaiter().GetResult() -ne 1) {
            $sync.NexalytStatusPipe.Dispose(); $sync.NexalytStatusPipe=$null; return
        }
        $sync.NexalytStatusRead=$null
        if ($sync.NexalytStatusBuffer[0] -eq 3) {
            # Read-only snapshot of this exact shared session; never invoke upstream jobs.
            $job = [string]$sync.ActiveJob
            if ($job.Length -gt 512) { $job = $job.Substring(0,512) }
            $logName = if ($sync.logPath) { [IO.Path]::GetFileName([string]$sync.logPath) } else { '' }
            $status = @{ Version=1; ActiveJob=$job; Queued=[Math]::Min(10000,$sync.JobQueue.Count); LogName=$logName } | ConvertTo-Json -Compress
            $bytes = [Text.Encoding]::UTF8.GetBytes($status)
            $length = [BitConverter]::GetBytes([int]$bytes.Length)
            $sync.NexalytStatusPipe.Write($length,0,4)
            $sync.NexalytStatusPipe.Write($bytes,0,$bytes.Length)
            $sync.NexalytStatusPipe.Flush()
            return
        }
    } catch [IO.IOException] { $sync.NexalytStatusPipe.Dispose(); $sync.NexalytStatusPipe=$null }
      catch [ObjectDisposedException] { $sync.NexalytStatusPipe=$null }
}

function Receive-NexalytCloseRequest {
    if (-not $sync.NexalytControlPipe) { return }
    try {
        if (-not $sync.NexalytCloseRead) {
            $sync.NexalytCloseBuffer = [byte[]]::new(1)
            $sync.NexalytCloseRead = $sync.NexalytControlPipe.ReadAsync($sync.NexalytCloseBuffer,0,1)
        }
        if (-not $sync.NexalytCloseRead.IsCompleted) { return }
        if ($sync.NexalytCloseRead.GetAwaiter().GetResult() -ne 1) {
            $sync.NexalytControlPipe = $null
            return
        }
        $sync.NexalytCloseRead = $null
        $command = $sync.NexalytCloseBuffer[0]
        $accepted = $command -eq 1 -and -not $sync.ActiveJob -and $sync.JobQueue.Count -eq 0
        if ($command -eq 2) {
            # Match upstream's explicit "stop work and close" choice. Its main
            # thread owns pool shutdown after ShowDialog, avoiding a UI deadlock.
            $null = Stop-WinUtilQueuedWork
            $sync.FinishInConsole = $false
            $sync.ForceClose = $true
            $accepted = $true
        }
        # Never bypass the original Closing handler or kill a process tree.
        if ($accepted) {
            $sync.Form.Close()
            $accepted = -not $sync.Form.IsVisible
        }
        $sync.NexalytControlPipe.WriteByte([byte][int]$accepted)
        $sync.NexalytControlPipe.Flush()
    } catch [IO.IOException] { $sync.NexalytControlPipe = $null }
      catch [ObjectDisposedException] { $sync.NexalytControlPipe = $null }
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
    foreach ($name in @('AutoThemeMenuItem','DarkThemeMenuItem','LightThemeMenuItem')) {
        $item = $sync.Form.FindName($name)
        if ($item) { $item.Add_Click({ $sync.ThemeButton.FontFamily = [Windows.Media.FontFamily]::new('Segoe MDL2 Assets') }) }
    }
    $theme = $sync.Form.FindName('NexalytThemeMenuItem')
    if ($theme) {
        $theme.Add_Click({ Set-NexalytWinUtilAppearance -Window $sync.Form; Invoke-WPFPopup -Action 'Hide' -Popups @('Theme') })
    }
    if ($hostIdentity.ContainsKey('Section')) {
        # Navigation only: no preset, installation or tweak is selected/applied.
        Invoke-WPFTab ("WPFTab" + ([int]$hostIdentity.Section + 1) + "BT")
    }

    Initialize-NexalytWindowInterop
    [Windows.Shell.WindowChrome]::SetWindowChrome($sync.Form,$null)
    Initialize-NexalytClientSurface -Window $sync.Form
    $sync.Form.WindowStartupLocation = [Windows.WindowStartupLocation]::Manual
    $sync.Form.Left = 0
    $sync.Form.Top = 0
    $sync.Form.SizeToContent = [Windows.SizeToContent]::Manual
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
        $initialRect = [Nexalyt.WinUtilWindow+Rect]::new()
        if (-not [Nexalyt.WinUtilWindow]::GetClientRect([IntPtr]$hostIdentity.Handle,[ref]$initialRect)) { throw 'WinUtil host size is unavailable.' }
        Set-NexalytViewport -Width $initialRect.Right -Height $initialRect.Bottom
        $timer = [Windows.Threading.DispatcherTimer]::new()
        $timer.Interval = [TimeSpan]::FromMilliseconds(250)
        $timer.Add_Tick({
            Receive-NexalytCloseRequest
            if (-not $sync.NexalytWindowClosed) { Receive-NexalytStatusRequest }
            if ($sync.NexalytWindowClosed) { return }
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
                $sync.NexalytDetached = $true
                $sync.Form.ShowInTaskbar = $true
                $sync.Form.WindowStyle = [Windows.WindowStyle]::SingleBorderWindow
                $sync.Form.ResizeMode = [Windows.ResizeMode]::CanResize
                $sync.Form.Width = 1100
                $sync.Form.Height = 760
                $sync.Form.Title = "WinUtil - Nexalyt host closed"
                return
            }
            Set-NexalytViewport -Width $rect.Right -Height $rect.Bottom
        })
        $sync.NexalytTimer = $timer
        $timer.Start()
    $sync.Form.Add_Loaded({ Request-NexalytViewport })
    $sync.Form.Add_SizeChanged({ Request-NexalytViewport })
    $sync.Form.Add_LocationChanged({ Request-NexalytViewport })
    $sync.Form.Add_DpiChanged({ Request-NexalytViewport })
    $sync.Form.Add_StateChanged({
        if ($sync.Form.WindowState -ne [Windows.WindowState]::Normal) {
            $minimize = $sync.Form.WindowState -eq [Windows.WindowState]::Minimized
            $sync.Form.WindowState = [Windows.WindowState]::Normal
            $sync.NexalytSize = ""
            [Nexalyt.WinUtilWindow]::HostState([IntPtr]$sync.NexalytHost.Handle, [uint32]$sync.NexalytHost.Id, $minimize)
        }
    })
    $sync.Form.Add_Closed({ $sync.NexalytWindowClosed = $true; if ($sync.NexalytTimer) { $sync.NexalytTimer.Stop() } })
}
