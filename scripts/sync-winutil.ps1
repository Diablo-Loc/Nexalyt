#requires -Version 7.2
[CmdletBinding()]
param()
. (Join-Path $PSScriptRoot 'Common.ps1')
$root = Get-NexalytRoot
$directory = Join-Path $root 'src/Nexalyt.Desktop/ThirdParty/WinUtil'
$original = Join-Path $directory 'winutil.upstream.ps1'
if ((Get-FileHash -LiteralPath $original).Hash -cne 'E9D05A59D564B4FBB61FCFA1A594504A0F81E8D27C787119E72A99B57DDBE66D') {
    throw 'Upstream WinUtil changed; review a new release before regenerating.'
}
$source = [IO.File]::ReadAllText($original).Replace("`r`n", "`n")
$adapter = [IO.File]::ReadAllText((Join-Path $directory 'embedding.ps1')).Replace("`r`n", "`n")
$changes = [ordered]@{
    '    [switch]$Offline' = '    [int]$NexalytParentId,
    [long]$NexalytParentTicks,
    [long]$NexalytParentHandle,
    [ValidateRange(0,5)][int]$NexalytSection = 0,
    [switch]$Offline'
    'function Test-WinUtilOwnsFileProcess {' = $adapter + 'function Test-WinUtilOwnsFileProcess {'
    '$sync.version = "26.11.13"' = '$sync.version = "26.11.13"
$sync.NexalytHost = @{ Id = $NexalytParentId; Ticks = $NexalytParentTicks; Handle = $NexalytParentHandle; Section = $NexalytSection; Language = $global:NexalytUiLanguage }
$sync.NexalytControlPipe = $global:NexalytControlPipe
$sync.NexalytStatusPipe = $global:NexalytStatusPipe'
    '    $buildClock = [System.Diagnostics.Stopwatch]::StartNew()' = '    Initialize-NexalytUiThread
    $buildClock = [System.Diagnostics.Stopwatch]::StartNew()'
    '    [xml]$XAML = $inputXML' = '    [xml]$XAML = ConvertTo-NexalytWinUtilXaml $inputXML -Language $sync.NexalytHost.Language'
    '        $sync["Form"].DragMove()' = '        Invoke-NexalytDragMove'
    '    $sync["Form"].ShowDialog() | Out-Null' = '    Initialize-NexalytEmbedding
    $sync["Form"].ShowDialog() | Out-Null'
}
foreach ($change in $changes.GetEnumerator()) {
    if ([regex]::Matches($source, [regex]::Escape($change.Key)).Count -ne 1) { throw "WinUtil patch anchor changed: $($change.Key)" }
    $source = $source.Replace($change.Key, $change.Value)
}
$target = Assert-NexalytWritePath -Root $root -Path (Join-Path $directory 'winutil.nexalyt.ps1')
[IO.File]::WriteAllText($target, $source, [Text.UTF8Encoding]::new($true))
Get-FileHash -LiteralPath $target
