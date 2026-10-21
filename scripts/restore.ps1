#requires -Version 7.2
[CmdletBinding()]
param([switch]$UpdateLock)
. (Join-Path $PSScriptRoot 'Common.ps1')
& (Join-Path $PSScriptRoot 'doctor.ps1')
Invoke-NexalytEnvironment {
    if ($UpdateLock) {
        Invoke-NexalytDotnet -Arguments @('restore','Nexalyt.slnx','--force-evaluate','-p:RestoreLockedMode=false')
    } else {
        Invoke-NexalytDotnet -Arguments @('restore','Nexalyt.slnx','--locked-mode')
    }
}
