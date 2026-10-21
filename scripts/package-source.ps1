#requires -Version 7.2
[CmdletBinding()]
param([ValidatePattern('^[A-Za-z0-9][A-Za-z0-9._-]*\.zip$')][string]$ArchiveName = 'Nexalyt-Phase00-Remediated.zip')
. (Join-Path $PSScriptRoot 'SourceArchive.ps1')
$root = Get-NexalytRoot
& (Join-Path $PSScriptRoot 'verify.ps1')
$output = Join-Path $root ('artifacts/' + $ArchiveName)
Write-NexalytSourceArchive -Root $root -OutputPath $output
Test-NexalytSourceArchive -Root $root -ArchivePath $output
Get-FileHash -LiteralPath $output -Algorithm SHA256 | Format-List Algorithm,Hash,Path
