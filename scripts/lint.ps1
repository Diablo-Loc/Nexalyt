#requires -Version 7.2
[CmdletBinding()]
param()
. (Join-Path $PSScriptRoot 'Common.ps1')
& (Join-Path $PSScriptRoot 'check-repository.ps1')
Invoke-NexalytEnvironment { Invoke-NexalytDotnet -Arguments @('format','Nexalyt.slnx','--verify-no-changes','--no-restore','--verbosity','minimal') }
