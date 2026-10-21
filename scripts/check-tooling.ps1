#requires -Version 7.2
[CmdletBinding()]
param()
. (Join-Path $PSScriptRoot 'Common.ps1')
$root = Get-NexalytRoot
$keys = @('DOTNET_CLI_HOME','NUGET_PACKAGES','NUGET_HTTP_CACHE_PATH','TEMP','TMP','DOTNET_CLI_TELEMETRY_OPTOUT','TESTINGPLATFORM_TELEMETRY_OPTOUT')
$original = @{}
foreach ($key in $keys) { $original[$key] = [Environment]::GetEnvironmentVariable($key, 'Process') }
$originalLocation = (Get-Location).Path
Invoke-NexalytEnvironment {
    if ($env:DOTNET_CLI_TELEMETRY_OPTOUT -ne '1' -or $env:TESTINGPLATFORM_TELEMETRY_OPTOUT -ne '1') { throw 'Telemetry process opt-out was not applied.' }
    $null = Assert-NexalytWritePath -Root (Get-NexalytRoot) -Path $env:TEMP
}
try {
    Invoke-NexalytEnvironment { throw 'Nexalyt expected test failure' }
    throw 'Expected action failure did not propagate.'
} catch {
    if ($_.Exception.Message -ne 'Nexalyt expected test failure') { throw }
}
foreach ($key in $keys) {
    $actual = [Environment]::GetEnvironmentVariable($key, 'Process')
    if (-not [object]::Equals($original[$key], $actual)) { throw "Process environment was not restored: $key" }
}
if ((Get-Location).Path -ne $originalLocation) { throw 'Working directory was not restored.' }
$outside = [IO.Path]::GetFullPath((Join-Path $root '../Nexalyt-outside-probe'))
try {
    $null = Assert-NexalytWritePath -Root $root -Path $outside
    throw 'Containment guard accepted an outside path.'
} catch {
    if ($_.Exception.Message -notlike 'Write escaped checkout:*') { throw }
}
Write-Output 'Nexalyt tooling checks passed: path rejection, error propagation, process environment and directory restoration.'
