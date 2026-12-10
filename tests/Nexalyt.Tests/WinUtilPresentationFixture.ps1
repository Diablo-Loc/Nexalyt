param([string]$Adapter, [string]$Upstream, [string]$Output)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework
. ([scriptblock]::Create([IO.File]::ReadAllText($Adapter)))
# Only supplied state and a memory stream: no visible window or upstream job.
function Stop-WinUtilQueuedWork { $script:stopCalls++; $sync.JobQueue.Clear() }
foreach ($stop in @($false,$true)) {
foreach ($state in @('idle','active','queued','cancelled')) {
    $script:stopCalls = 0
    $form = [pscustomobject]@{ IsVisible = $true; Calls = 0; Refuse = $state -eq 'cancelled' }
    $form | Add-Member ScriptMethod Close { $this.Calls++; if (-not $this.Refuse) { $this.IsVisible = $false } }
    $sync = @{ Form = $form; ActiveJob = $null; JobQueue = [Collections.Queue]::new() }
    if ($state -eq 'active') { $sync.ActiveJob = 'supplied job' }
    if ($state -eq 'queued') { $sync.JobQueue.Enqueue('supplied job') }
    $sync.NexalytControlPipe = [IO.MemoryStream]::new()
    $sync.NexalytControlPipe.WriteByte($(if ($stop) { 2 } else { 1 }))
    $sync.NexalytControlPipe.Position = 0
    Receive-NexalytCloseRequest
    $reply = $sync.NexalytControlPipe.ToArray()[1]
    if (($reply -eq 1) -ne ($state -eq 'idle' -or ($stop -and $state -ne 'cancelled'))) { throw "Unsafe close reply: $state" }
    if (-not $stop -and $state -in @('active','queued') -and $form.Calls -ne 0) { throw 'Wait must not interrupt jobs.' }
    if (($script:stopCalls -eq 1) -ne $stop) { throw 'Stop requires the explicit stop command.' }
    $sync.NexalytControlPipe.Dispose()
    $sync.NexalytControlPipe = $null
}
}
$script:dragCalls = 0
$mock = [pscustomobject]@{}
$mock | Add-Member -MemberType ScriptMethod -Name DragMove -Value { $script:dragCalls++ }
$sync = @{ Form = $mock; NexalytDetached = $false }
Invoke-NexalytDragMove
if ($script:dragCalls -ne 0) { throw 'Embedded workspace must not initiate a window drag.' }
$sync.NexalytDetached = $true
Invoke-NexalytDragMove
if ($script:dragCalls -ne 1) { throw 'Detached fallback lost its window drag behavior.' }
$source = [IO.File]::ReadAllText($Upstream)
$match = [regex]::Match($source,"(?ms)^\`$inputXML = @'\r?\n(.*?)^'@")
if (-not $match.Success) { throw 'Original XAML was not found.' }
$original = $match.Groups[1].Value
$converted = ConvertTo-NexalytWinUtilXaml $original
[xml]$vietnamese = ConvertTo-NexalytWinUtilXaml $original -Language 'vi'
if ($vietnamese.SelectSingleNode('//*[@Name="WPFTab2BT"]').InnerText.Trim() -ne 'Tinh chỉnh') { throw 'Vietnamese navigation missing.' }
if ($vietnamese.SelectSingleNode('//*[@Name="WPFMinimizeButton"]').Visibility -ne 'Collapsed') { throw 'Duplicate child minimize must be collapsed.' }
if (-not $vietnamese.SelectSingleNode('//*[@Name="WPFCloseButton"]') -or -not $vietnamese.SelectSingleNode('//*[@Name="NexalytThemeMenuItem"]')) { throw 'Workspace close/theme must remain available.' }

[xml]$before = $original
[xml]$after = $converted
foreach ($node in $before.SelectNodes('//*[@Name][not(ancestor::*[local-name()="ControlTemplate" or local-name()="DataTemplate"])]')) {
    $controlName = $node.GetAttribute('Name')
    if (-not $after.SelectSingleNode('//*[@Name="' + $controlName + '"]')) { throw "Original control lost: $controlName" }
}
$themeMatch = [regex]::Match($source,"(?ms)^\`$sync.configs.themes = @'\r?\n(.*?)^'@")
$themes = $themeMatch.Groups[1].Value | ConvertFrom-Json
$window = [Windows.Markup.XamlReader]::Parse($converted)
try {
    # Populate UI resources from pinned JSON data, never execute upstream functions.
    foreach ($section in @($themes.shared,$themes.Dark)) {
        foreach ($property in $section.PSObject.Properties) {
            $name = $property.Name; $value = [string]$property.Value
            $window.Resources[$name] = if ($name -like '*Color*') { [Windows.Media.SolidColorBrush]::new([Windows.Media.ColorConverter]::ConvertFromString($value)) }
                elseif ($name -like '*FontFamily*') { [Windows.Media.FontFamily]::new($value) }
                elseif ($name -like '*Radius*') { [Windows.CornerRadius]::new([double]::Parse($value,[Globalization.CultureInfo]::InvariantCulture)) }
                elseif ($name -like '*RowHeight*') { [Windows.GridLength]::new([double]::Parse($value,[Globalization.CultureInfo]::InvariantCulture)) }
                elseif ($name -like '*Margin' -or $name -like '*Thickness*') { ([Windows.ThicknessConverter]::new()).ConvertFromInvariantString($value) }
                else { [double]::Parse($value,[Globalization.CultureInfo]::InvariantCulture) }
            if ($name -in @('BorderColor','ButtonBackgroundMouseoverColor','AppIconShadowColor','MainGradientTopColor','MainGradientBottomColor')) {
                $window.Resources["C$name"] = [Windows.Media.ColorConverter]::ConvertFromString($value)
            }
        }
    }
    Set-NexalytWinUtilAppearance $window
    $sync = [hashtable]::Synchronized(@{ Form = $window })
    Initialize-NexalytClientSurface -Window $window
    $tabs = $window.FindName('WPFTabNav')
    $visual = $window.Content
    $visual.UseLayoutRounding = $true
    # Supply cards as UI data only. No installed-app query, package manager or handlers.
    $panel = [Windows.Controls.WrapPanel]::new()
    foreach ($name in @('Browser A','Browser B','Editor A','Editor B','Media A','Utility A')) {
        $card = [Windows.Controls.Border]::new()
        $card.Style = $window.Resources['AppEntryBorderStyle']
        $card.Width = 230
        $label = [Windows.Controls.CheckBox]::new()
        $label.Content = $name
        $label.Foreground = $window.Resources['MainForegroundColor']
        $label.FontFamily = [Windows.Media.FontFamily]::new('Segoe UI')
        $label.FontSize = 14
        $label.Padding = [Windows.Thickness]::new(8)
        $card.Child = $label
        [void]$panel.Children.Add($card)
    }
    [void]$window.FindName('appspanel').Children.Add($panel)
    $viewportCount = 0
    function Get-VisualDescendants {
        param([Windows.DependencyObject]$Root)
        $Root
        for ($index=0; $index -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($Root); $index++) {
            Get-VisualDescendants ([Windows.Media.VisualTreeHelper]::GetChild($Root,$index))
        }
    }
    foreach ($pixels in @(@(800,600),@(3840,2160),@(1280,720),@(1366,768),@(1920,1080),@(2560,1440),@(3440,1440),@(1080,1920))) {
    foreach ($scale in @(1.0,1.25,1.5,1.75,2.0,2.5,3.0)) {
        $frame = [Windows.Size]::new($pixels[0]/$scale,$pixels[1]/$scale)
        foreach ($section in 0..5) {
            $tabs.SelectedIndex = $section
            Set-NexalytCanvasSize -Width $frame.Width -Height $frame.Height
            $visual.Measure($frame); $visual.Arrange([Windows.Rect]::new($frame)); $visual.UpdateLayout()
            Set-NexalytCanvasSize -Width $frame.Width -Height $frame.Height
            $visual.UpdateLayout()
            if ($visual.ViewportWidth -gt $frame.Width + 1 -or $visual.ViewportHeight -gt $frame.Height + 1) { throw 'Native viewport exceeds available frame.' }
            $canvas = $sync.NexalytCanvas
            $bounds = $canvas.TransformToAncestor($visual).TransformBounds([Windows.Rect]::new(0,0,$canvas.ActualWidth,$canvas.ActualHeight))
            if ([Math]::Abs($bounds.Width-$canvas.ActualWidth) -gt 1 -or [Math]::Abs($bounds.Height-$canvas.ActualHeight) -gt 1) { throw 'Text and hit targets must not shrink to fit.' }
            if ($canvas.Width -gt $frame.Width+1 -and $visual.ExtentWidth -le $visual.ViewportWidth) { throw 'Narrow canvas must be horizontally reachable.' }
            if ($canvas.Height -gt $frame.Height+1 -and $visual.ExtentHeight -le $visual.ViewportHeight) { throw 'Short canvas must be vertically reachable.' }
            foreach ($axis in @('Horizontal','Vertical')) {
                $bar = $visual.Template.FindName("PART_${axis}ScrollBar",$visual)
                if ($bar -and $bar.Visibility -eq 'Visible') {
                    if ($bar.ActualWidth -lt 10 -or $bar.ActualHeight -lt 10) { throw "Unusable $axis scrollbar" }
                    $track = $bar.Template.FindName('PART_Track',$bar)
                    if (-not $track -or $track.Thumb.ActualWidth -le 0 -or $track.Thumb.ActualHeight -le 0) { throw "Missing $axis scroll thumb" }
                }
            }
            foreach ($button in @(Get-VisualDescendants $tabs | Where-Object { $_ -is [Windows.Controls.Button] -and $_.ActualHeight -gt 0 })) {
                foreach ($label in @(Get-VisualDescendants $button | Where-Object { $_ -is [Windows.Controls.TextBlock] -and $_.Text.Length -gt 0 -and $_.ActualHeight -gt 0 })) {
                    $position = $label.TranslatePoint([Windows.Point]::new(0,0),$button)
                    if ($position.Y -lt -1 -or $position.Y + $label.ActualHeight -gt $button.ActualHeight + 1) { throw "Button label is clipped: $($button.Name) / $($label.Text)" }
                }
            }
            foreach ($button in $window.FindName('NavDockPanel').Children) {
                if ($button -is [Windows.Controls.Primitives.ToggleButton] -and $button.Content -is [Windows.Controls.TextBlock]) {
                    $label = $button.Content
                    $origin = $label.TranslatePoint([Windows.Point]::new(0,0),$button)
                    if ($origin.Y -lt -1 -or $origin.Y + $label.ActualHeight -gt $button.ActualHeight + 1) { throw "Navigation label clipped: $($button.Name) at $scale" }
                }
            }
            foreach ($name in @('NavDockPanel','GridBesideNavDockPanel','SearchBar','WPFCloseButton','SettingsButton','WPFTabNav')) {
                $control = $window.FindName($name)
                if (-not $control -or $control.Visibility -ne 'Visible') { continue }
                $point = $control.TranslatePoint([Windows.Point]::new(0,0),$sync.NexalytCanvas)
                if ($point.X -lt -1 -or $point.Y -lt -1 -or $point.X + $control.ActualWidth -gt $sync.NexalytCanvas.Width + 1 -or $point.Y + $control.ActualHeight -gt $sync.NexalytCanvas.Height + 1) {
                    throw "UI overflows at scale $scale / tab $section / $name : $point / $($control.ActualWidth)x$($control.ActualHeight) / $frame"
                }
            }
            $viewportCount++
            if ($pixels[0] -eq 1280 -and $scale -eq 1 -and $section -eq 0) {
                [void][IO.Directory]::CreateDirectory($Output)
                $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new(1280,800,96,96,[Windows.Media.PixelFormats]::Pbgra32)
                $bitmap.Render($visual)
                $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
                $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
                $file = [IO.File]::Create((Join-Path $Output 'embedded-install.png'))
                try { $encoder.Save($file) } finally { $file.Dispose() }
            }
        }
    }
    }
    if ($window.IsVisible) { throw 'Fixture must never show a desktop window.' }
    Write-Output "PRESENTATION-FIXTURE-OK $viewportCount"
} finally { $window.Close() }
