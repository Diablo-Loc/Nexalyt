param([string]$Adapter, [int]$ParentId, [long]$ParentTicks, [long]$ParentHandle, [switch]$RejectAttach)
$ErrorActionPreference = 'Stop'
. $Adapter
$sync = [hashtable]::Synchronized(@{})
$sync.NexalytHost = @{ Id=$ParentId; Ticks=$ParentTicks; Handle=$ParentHandle; Section=5 }
# Supplied navigation target only; the actual WinUtil source is never loaded.
function Invoke-WPFTab { param([string]$ClickedTab) $sync.FixtureSelectedTab = $ClickedTab }
Initialize-NexalytUiThread
Add-Type -AssemblyName PresentationFramework
$sync.Form = [Windows.Window]::new()
$sync.Form.Content = [Windows.Controls.Grid]::new()
$sync.Form.Width = 50
$sync.Form.Height = 50
$sync.Form.WindowStartupLocation = [Windows.WindowStartupLocation]::CenterScreen
if ($RejectAttach) {
    $sync.NexalytHost.Handle = 1
    $rejected = $false
    try { Initialize-NexalytEmbedding } catch { $rejected = $true }
    if (-not $rejected -or $sync.Form.IsVisible) { throw 'Invalid embedding parent was not rejected before showing.' }
    $sync.Form.Close()
    Write-Output 'REJECTED-BEFORE-SHOW'
    exit 0
}
Initialize-NexalytEmbedding
if ($sync.FixtureSelectedTab -ne 'WPFTab6BT' -or $sync.Form.Resources['MainBackgroundColor'].Color.ToString() -ne '#FF132237') {
    throw 'Selected section or Nexalyt appearance was not applied.'
}
$check = [Windows.Threading.DispatcherTimer]::new()
$check.Interval = [TimeSpan]::FromMilliseconds(1100)
$drift = [Windows.Threading.DispatcherTimer]::new()
$drift.Interval = [TimeSpan]::FromMilliseconds(400)
$drift.Add_Tick({
    $drift.Stop()
    $rect = [Nexalyt.WinUtilWindow+Rect]::new()
    if (-not [Nexalyt.WinUtilWindow]::GetClientRect([IntPtr]$ParentHandle,[ref]$rect)) { throw 'Fixture parent disappeared.' }
    # Inject only a position drift: size remains unchanged, as in the reported regression.
    if (-not [Nexalyt.WinUtilWindow]::MoveWindow($sync.NexalytChildHandle,121,87,$rect.Right,$rect.Bottom,$false)) { throw 'Cannot inject owned fixture drift.' }
})
$drift.Start()
$check.Add_Tick({
    $check.Stop()
    try {
        $rect = [Nexalyt.WinUtilWindow+Rect]::new()
        $parentRect = [Nexalyt.WinUtilWindow+Rect]::new()
        $valid = [Nexalyt.WinUtilWindow]::GetParent($sync.NexalytChildHandle) -eq [IntPtr]$ParentHandle
        $valid = $valid -and [Nexalyt.WinUtilWindow]::GetClientRect($sync.NexalytChildHandle, [ref]$rect)
        $valid = $valid -and [Nexalyt.WinUtilWindow]::GetClientRect([IntPtr]$ParentHandle, [ref]$parentRect)
        $valid = $valid -and $rect.Right -eq $parentRect.Right -and $rect.Bottom -eq $parentRect.Bottom
        $bounds = [Nexalyt.WinUtilWindow]::BoundsInParent($sync.NexalytChildHandle,[IntPtr]$ParentHandle,[uint32]$ParentId)
        $valid = $valid -and $bounds.Left -eq 0 -and $bounds.Top -eq 0 -and $bounds.Right -eq $parentRect.Right -and $bounds.Bottom -eq $parentRect.Bottom
        $valid = $valid -and [Nexalyt.WinUtilWindow]::SameDpi($sync.NexalytChildHandle,[IntPtr]$ParentHandle)
        $source = [Windows.Interop.HwndSource]::FromHwnd($sync.NexalytChildHandle)
        $dip = $source.CompositionTarget.TransformFromDevice.Transform([Windows.Vector]::new($parentRect.Right,$parentRect.Bottom))
        $valid = $valid -and [Math]::Abs($sync.Form.ActualWidth - $dip.X) -lt 1 -and [Math]::Abs($sync.Form.ActualHeight - $dip.Y) -lt 1
        $sync.FixtureValid = $valid
    } finally { $sync.Form.Close() }
})
$check.Start()
# Parent was created without WS_VISIBLE, so this child remains invisible too.
$sync.Form.ShowDialog() | Out-Null
Start-Sleep -Milliseconds 700
if (-not $sync.FixtureValid) { throw 'Owned hidden-window geometry failed: origin must be 0,0 and all four edges must match the host.' }
Write-Output 'EMBEDDED-FIXTURE-OK'
