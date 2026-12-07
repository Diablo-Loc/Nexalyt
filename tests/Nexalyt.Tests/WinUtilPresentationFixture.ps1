param([string]$Adapter, [string]$Upstream, [string]$Output)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework
. ([scriptblock]::Create([IO.File]::ReadAllText($Adapter)))
$source = [IO.File]::ReadAllText($Upstream)
$match = [regex]::Match($source,"(?ms)^\`$inputXML = @'\r?\n(.*?)^'@")
if (-not $match.Success) { throw 'Original XAML was not found.' }
$original = $match.Groups[1].Value
$converted = ConvertTo-NexalytWinUtilXaml $original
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
    foreach ($scale in @(1.0,1.25,1.5,2.0)) {
        $frame = [Windows.Size]::new(1280/$scale,800/$scale)
        foreach ($section in 0..5) {
            $tabs.SelectedIndex = $section
            $visual.Measure($frame); $visual.Arrange([Windows.Rect]::new($frame)); $visual.UpdateLayout()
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
                $point = $control.TranslatePoint([Windows.Point]::new(0,0),$visual)
                if ($point.X -lt -1 -or $point.Y -lt -1 -or $point.X + $control.ActualWidth -gt $frame.Width + 1 -or $point.Y + $control.ActualHeight -gt $frame.Height + 1) {
                    throw "UI overflows at scale $scale / tab $section / $name : $point / $($control.ActualWidth)x$($control.ActualHeight) / $frame"
                }
            }
            $viewportCount++
            if ($scale -eq 1 -and $section -eq 0) {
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
    if ($window.IsVisible) { throw 'Fixture must never show a desktop window.' }
    Write-Output "PRESENTATION-FIXTURE-OK $viewportCount"
} finally { $window.Close() }
