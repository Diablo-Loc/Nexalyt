#requires -Version 7.2
[CmdletBinding()]
param()
. (Join-Path $PSScriptRoot 'Common.ps1')
Invoke-NexalytEnvironment { Invoke-NexalytDotnet -Arguments @('build','Nexalyt.slnx','-c','Release','--no-restore','--disable-build-servers') }
