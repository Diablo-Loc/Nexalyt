#requires -Version 7.2
[CmdletBinding()]
param()
. (Join-Path $PSScriptRoot 'Common.ps1')
Invoke-NexalytEnvironment {
    $started = [DateTime]::UtcNow
    Invoke-NexalytDotnet -Arguments @('test','tests/Nexalyt.Tests/Nexalyt.Tests.csproj','-c','Release','--no-build','--no-restore','--filter','TestCategory=Configuration','--logger','trx;LogFileName=Nexalyt.Configuration.trx','--results-directory','artifacts/test-results')
    $result = Join-Path (Get-NexalytRoot) 'artifacts/test-results/Nexalyt.Configuration.trx'
    if (-not (Test-Path -LiteralPath $result) -or (Get-Item -LiteralPath $result).LastWriteTimeUtc -lt $started) { throw 'No fresh configuration TRX evidence.' }
    $trx = [xml][IO.File]::ReadAllText($result)
    $counters = $trx.SelectSingleNode('//*[local-name()="Counters"]')
    if ($null -eq $counters -or [int]$counters.total -lt 6 -or [int]$counters.total -ne [int]$counters.passed) { throw 'Configuration tests must all execute and pass.' }
    Write-Output "Configuration syntax/policy checks: $($counters.passed)/$($counters.total) passed."
}
