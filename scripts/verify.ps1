#requires -Version 7.2
[CmdletBinding()]
param()
. (Join-Path $PSScriptRoot 'Common.ps1')
& (Join-Path $PSScriptRoot 'doctor.ps1')
& (Join-Path $PSScriptRoot 'check-repository.ps1')
& (Join-Path $PSScriptRoot 'check-tooling.ps1')
& (Join-Path $PSScriptRoot 'restore.ps1')
& (Join-Path $PSScriptRoot 'build.ps1')
& (Join-Path $PSScriptRoot 'lint.ps1')
& (Join-Path $PSScriptRoot 'test.ps1')
# Configuration tests are included in the full suite above. The standalone
# validate-config.ps1 entry point remains available for focused diagnosis.
& (Join-Path $PSScriptRoot 'test-packaging.ps1')
Write-Output 'Nexalyt automated repository checks passed. Human/module/lab/release gates remain separate.'
