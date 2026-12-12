param([string]$Adapter, [int]$ParentId, [long]$ParentTicks, [long]$ParentHandle, [switch]$RejectAttach, [string]$GeometryEventPrefix)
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
$advance = [Threading.EventWaitHandle]::OpenExisting("$GeometryEventPrefix.Advance")
$settled = [Threading.EventWaitHandle]::OpenExisting("$GeometryEventPrefix.Settled")
$state = @{ Stage = 0; Waiting = $true; Width = 0; Height = 0; Last = 'waiting for parent'; Pass = $false; Error = $null }
$clock = [Diagnostics.Stopwatch]::StartNew()
$check = [Windows.Threading.DispatcherTimer]::new()
$check.Interval = [TimeSpan]::FromMilliseconds(50)
$check.Add_Tick({
    try {
        if ($clock.Elapsed.TotalSeconds -ge 12) { throw "Geometry timed out at stage $($state.Stage): $($state.Last)" }
        if ($state.Waiting) {
            if (-not $advance.WaitOne(0)) { return }
            $state.Waiting = $false
        }
        $child = $sync.NexalytChildHandle
        $parent = [IntPtr]$ParentHandle
        if ([Nexalyt.WinUtilWindow]::GetParent($child) -ne $parent) { throw 'Owned fixture lost its embedding parent.' }
        if (-not [Nexalyt.WinUtilWindow]::SameDpi($child,$parent)) { throw 'Owned fixture DPI context differs from its parent.' }
        $rect = [Nexalyt.WinUtilWindow+Rect]::new()
        $parentRect = [Nexalyt.WinUtilWindow+Rect]::new()
        if (-not [Nexalyt.WinUtilWindow]::GetClientRect($child,[ref]$rect) -or
            -not [Nexalyt.WinUtilWindow]::GetClientRect($parent,[ref]$parentRect)) { throw 'Owned fixture window disappeared.' }
        $bounds = [Nexalyt.WinUtilWindow]::BoundsInParent($child,$parent,[uint32]$ParentId)
        $source = [Windows.Interop.HwndSource]::FromHwnd($child)
        $dip = $source.CompositionTarget.TransformFromDevice.Transform([Windows.Vector]::new($parentRect.Right,$parentRect.Bottom))
        $state.Last = "parent=$($parentRect.Right)x$($parentRect.Bottom) client=$($rect.Right)x$($rect.Bottom) bounds=$($bounds.Left),$($bounds.Top),$($bounds.Right),$($bounds.Bottom) WPF=$($sync.Form.ActualWidth)x$($sync.Form.ActualHeight) expected=$($dip.X)x$($dip.Y)"
        if ($parentRect.Right -lt 32 -or $parentRect.Bottom -lt 32) { return }
        if ($state.Stage -eq 1 -and ($parentRect.Right -le $state.Width -or $parentRect.Bottom -le $state.Height)) { return }
        if ($state.Stage -eq 2 -and ($parentRect.Right -ge $state.Width -or $parentRect.Bottom -ge $state.Height)) { return }
        if ($state.Stage -eq 3 -and ($parentRect.Right -ne $state.Width -or $parentRect.Bottom -ne $state.Height)) { throw 'Parent resized during drift recovery.' }
        if ($rect.Right -ne $parentRect.Right -or $rect.Bottom -ne $parentRect.Bottom -or
            $bounds.Left -ne 0 -or $bounds.Top -ne 0 -or $bounds.Right -ne $parentRect.Right -or $bounds.Bottom -ne $parentRect.Bottom -or
            [Math]::Abs($sync.Form.ActualWidth - $dip.X) -ge 1 -or [Math]::Abs($sync.Form.ActualHeight - $dip.Y) -ge 1) { return }

        $state.Width = $parentRect.Right
        $state.Height = $parentRect.Bottom
        if ($state.Stage -lt 2) {
            $state.Stage++
            $state.Waiting = $true
            $state.Last = 'waiting for parent resize'
            [void]$settled.Set()
            return
        }
        if ($state.Stage -eq 2) {
            # Prove that the owned child actually drifted before observing the adapter recover it.
            if (-not [Nexalyt.WinUtilWindow]::MoveWindow($child,121,87,$state.Width,$state.Height,$false)) { throw 'Cannot inject owned fixture drift.' }
            $offset = [Nexalyt.WinUtilWindow]::BoundsInParent($child,$parent,[uint32]$ParentId)
            if ($offset.Left -ne 121 -or $offset.Top -ne 87 -or
                ($offset.Right - $offset.Left) -ne $state.Width -or ($offset.Bottom - $offset.Top) -ne $state.Height) { throw 'Owned position-only drift was not observed.' }
            $state.Stage = 3
            return
        }
        $state.Pass = $true
    } catch {
        $state.Error = $_.Exception.Message
    }
    $check.Stop()
    $sync.Form.Close()
})
try {
    $check.Start()
    # Parent was created without WS_VISIBLE, so this child remains invisible too.
    $sync.Form.ShowDialog() | Out-Null
} finally {
    $check.Stop()
    $advance.Dispose()
    $settled.Dispose()
}
if (-not $state.Pass) { throw "Owned hidden-window geometry failed: $($state.Error)" }
# Synchronize with the real observer even when the parent dispatcher runs late.
$closed = [Threading.EventWaitHandle]::OpenExisting("$GeometryEventPrefix.Closed")
try {
    $observedDrain = [Threading.EventWaitHandle]::OpenExisting("$GeometryEventPrefix.ObservedDrain")
    try {
        $null = $closed.Set()
        if (-not $observedDrain.WaitOne(5000)) { throw 'Parent did not observe remaining work after the owned window closed.' }
    } finally { $observedDrain.Dispose() }
} finally { $closed.Dispose() }
Write-Output 'EMBEDDED-FIXTURE-OK'
