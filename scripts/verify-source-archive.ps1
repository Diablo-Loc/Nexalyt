#requires -Version 7.2
[CmdletBinding()]
param([ValidatePattern('^[A-Za-z0-9][A-Za-z0-9._-]*\.zip$')][string]$ArchiveName = 'Nexalyt-Phase00-Remediated.zip')
. (Join-Path $PSScriptRoot 'SourceArchive.ps1')
$root = Get-NexalytRoot
Test-NexalytSourceArchive -Root $root -ArchivePath (Join-Path $root ('artifacts/' + $ArchiveName))
