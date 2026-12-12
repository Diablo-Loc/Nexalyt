#requires -Version 7.2
[CmdletBinding()]
param([switch]$Safe)
. (Join-Path $PSScriptRoot 'Common.ps1')
Invoke-NexalytEnvironment {
    # Hosted run 48924796465: these durable journal fixtures passed in 83s and 60s.
    # Keep the normal inactivity guard for every other test. Both runs are mandatory.
    $catalog = 'RecoveryCatalogSurvivesMoreThan8192JournalRecordsWithoutRelaxingCheckpointReaders'
    $batches = 'SelectedResidueBatchesDeleteAndRestoreOwnedFilesBeyondTheSingleBatchLimit'
    $class = 'Nexalyt.Tests.UninstallFileRecoveryTests'
    $normal = "FullyQualifiedName!=$class.$catalog&FullyQualifiedName!=$class.$batches"
    if ($Safe) {
        Write-Output 'Safe scope excludes ExplicitOwnedInactivePlanRoundtrip (real Power Plan mutation); no test is silently skipped.'
        $normal += '&FullyQualifiedName!~ExplicitOwnedInactivePlanRoundtrip'
    }
    $groups = @(
        @{ File = 'Nexalyt.Tests.trx'; Timeout = '45s'; Filter = $normal }
        @{ File = 'Nexalyt.RecoveryScale.trx'; Timeout = '180s'; Filter = "FullyQualifiedName=$class.$catalog|FullyQualifiedName=$class.$batches" }
    )
    foreach ($group in $groups) {
        $started = [DateTime]::UtcNow
        $arguments = @('test','tests/Nexalyt.Tests/Nexalyt.Tests.csproj','-c','Release','--no-build','--no-restore',
            '--blame-hang-timeout',$group.Timeout,'--blame-hang-dump-type','none','--logger',"trx;LogFileName=$($group.File)",
            '--results-directory','artifacts/test-results','--filter',$group.Filter)
        Invoke-NexalytDotnet -Arguments $arguments
        $result = Join-Path (Get-NexalytRoot) "artifacts/test-results/$($group.File)"
        if (-not (Test-Path -LiteralPath $result) -or (Get-Item -LiteralPath $result).LastWriteTimeUtc -lt $started) { throw 'No fresh TRX evidence was produced.' }
        $trx = [xml][IO.File]::ReadAllText($result)
        $counters = $trx.SelectSingleNode('//*[local-name()="Counters"]')
        if ($null -eq $counters -or [int]$counters.total -le 0 -or [int]$counters.total -ne [int]$counters.passed -or [int]$counters.failed -ne 0) { throw 'Tests must execute at least one case, all passed, with no skipped or failed cases.' }
        Write-Output "Verified fresh TRX: $($counters.passed)/$($counters.total) passed."
        if ($group.File -eq 'Nexalyt.RecoveryScale.trx') {
            $names = $trx.TestRun.Results.UnitTestResult.testName
            foreach ($required in @($catalog, "$batches (81)", "$batches (241)")) {
                if ($required -notin $names) { throw "Missing recovery scale case: $required" }
            }
        }
    }
}
