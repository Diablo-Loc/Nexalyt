#requires -Version 7.2
[CmdletBinding()]
param([switch]$ReleaseReview, [switch]$HostedCi)
. (Join-Path $PSScriptRoot 'Common.ps1')
& (Join-Path $PSScriptRoot 'doctor.ps1')
& (Join-Path $PSScriptRoot 'check-repository.ps1')
& (Join-Path $PSScriptRoot 'check-tooling.ps1')
& (Join-Path $PSScriptRoot 'restore.ps1')
& (Join-Path $PSScriptRoot 'build.ps1')
if (!$ReleaseReview) { & (Join-Path $PSScriptRoot 'lint.ps1') }
else { Write-Output 'ReleaseReview: formatting debt is disclosed; this gate checks build, safety and the explicitly safe test scope.' }
if ($HostedCi) {
    if (!$ReleaseReview) { throw 'Hosted CI uses the explicit safe Release scope.' }
    & (Join-Path $PSScriptRoot 'test-hosted-ci.ps1')
} else { & (Join-Path $PSScriptRoot 'test.ps1') -Safe:$ReleaseReview }
& (Join-Path $PSScriptRoot 'check-website.ps1')
# Configuration tests are included in the full suite above. The standalone
# validate-config.ps1 entry point remains available for focused diagnosis.
& (Join-Path $PSScriptRoot 'test-packaging.ps1')
Write-Output 'Nexalyt automated repository checks passed. Human/module/lab/release gates remain separate.'
