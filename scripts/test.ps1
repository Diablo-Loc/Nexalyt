#requires -Version 7.2
[CmdletBinding()]
param([switch]$Safe)
. (Join-Path $PSScriptRoot 'Common.ps1')
Invoke-NexalytEnvironment {
    $started = [DateTime]::UtcNow
    $arguments = @('test','tests/Nexalyt.Tests/Nexalyt.Tests.csproj','-c','Release','--no-build','--no-restore','--blame-hang-timeout','45s','--blame-hang-dump-type','none','--logger','trx;LogFileName=Nexalyt.Tests.trx','--results-directory','artifacts/test-results')
    if ($Safe) {
        Write-Output 'Safe scope excludes ExplicitOwnedInactivePlanRoundtrip (real Power Plan mutation); no test is silently skipped.'
        $arguments += @('--filter','FullyQualifiedName!~ExplicitOwnedInactivePlanRoundtrip')
    }
    Invoke-NexalytDotnet -Arguments $arguments
    $result = Join-Path (Get-NexalytRoot) 'artifacts/test-results/Nexalyt.Tests.trx'
    if (-not (Test-Path -LiteralPath $result) -or (Get-Item -LiteralPath $result).LastWriteTimeUtc -lt $started) { throw 'No fresh TRX evidence was produced.' }
    $trx = [xml][IO.File]::ReadAllText($result)
    $counters = $trx.SelectSingleNode('//*[local-name()="Counters"]')
    if ($null -eq $counters -or [int]$counters.total -le 0 -or [int]$counters.total -ne [int]$counters.passed -or [int]$counters.failed -ne 0) { throw 'Tests must execute at least one case, all passed, with no skipped or failed cases.' }
    Write-Output "Verified fresh TRX: $($counters.passed)/$($counters.total) passed."
}
