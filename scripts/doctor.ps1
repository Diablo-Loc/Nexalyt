#requires -Version 7.2
[CmdletBinding()]
param()
. (Join-Path $PSScriptRoot 'Common.ps1')
$root = Get-NexalytRoot
if (-not $IsWindows -or -not [Environment]::Is64BitOperatingSystem) { throw 'Windows x64 is required.' }
if ([Environment]::OSVersion.Version.Build -lt 22000) { throw 'Windows 11 build or later is required; see compatibility policy.' }
if ([Runtime.InteropServices.RuntimeInformation]::OSArchitecture -ne [Runtime.InteropServices.Architecture]::X64) { throw 'ARM64 is outside the Phase 00 target.' }
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'Install the official .NET SDK manually; this script installs nothing.' }
$sdk = (Get-Content -LiteralPath (Join-Path $root 'global.json') -Raw | ConvertFrom-Json).sdk.version
$available = & dotnet --list-sdks
if ($LASTEXITCODE -ne 0 -or -not ($available | Where-Object { $_ -match ('^' + [regex]::Escape($sdk) + '\s') })) { throw "Required SDK $sdk is missing. See docs/SETUP-WINDOWS.md." }
Write-Output "Nexalyt prerequisites OK. SDK=$sdk; PowerShell=$($PSVersionTable.PSVersion). No tools installed."
Write-Output 'This check does not certify Windows lifecycle, hardware compatibility or collector privileges.'
Write-Warning 'Prerequisites only: supported Windows client evidence is a separate gate. See docs/SUPPORTED-ENVIRONMENT-TEST-PLAN.md and finding M03.'
