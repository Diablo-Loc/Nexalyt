#requires -Version 7.2
[CmdletBinding()]
param()
. (Join-Path $PSScriptRoot 'SourceArchive.ps1')
$fixtureBase = Assert-NexalytWritePath -Root (Get-NexalytRoot) -Path (Join-Path (Get-NexalytRoot) ('artifacts/packaging-tests/' + [Guid]::NewGuid().ToString('N')))
[void][IO.Directory]::CreateDirectory($fixtureBase)
$script:packagingChecks = 0

function New-ArchiveFixture {
    $root = Join-Path $fixtureBase ([Guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory((Join-Path $root 'config'))
    [IO.File]::WriteAllText((Join-Path $root 'README.md'), "Synthetic packaging fixture.`n")
    $manifest = @{ schemaVersion = 1; files = @('README.md','config/source-archive-manifest.json') } | ConvertTo-Json -Depth 5
    [IO.File]::WriteAllText((Join-Path $root 'config/source-archive-manifest.json'), $manifest)
    return $root
}

function Assert-PackagingRejects {
    param([string]$Root, [string]$Label, [Parameter(Mandatory)][string]$ExpectedMessage)
    $output = Join-Path $Root 'artifacts/rejected.zip'
    $failed = $false
    try { Write-NexalytSourceArchive -Root $Root -OutputPath $output } catch {
        if ($_.Exception.Message -notlike $ExpectedMessage) { throw "Unexpected rejection reason for fixture: $Label" }
        $failed = $true
    }
    if (-not $failed -or (Test-Path -LiteralPath $output)) { throw "Preflight must reject without creating output: $Label" }
    $script:packagingChecks++
}

foreach ($name in @('sample.key','sample.pem','sample.pfx','sample.p12','sample.snk','.env','.env.local','secrets.json','credentials.json','data.db','report.csv','raw.etl','memory.dmp','backup.bak','unexpected.md')) {
    $fixture = New-ArchiveFixture
    [IO.File]::WriteAllText((Join-Path $fixture $name), 'Harmless synthetic fixture, no real credential.')
    $expected = if ($name -eq 'unexpected.md') { 'Unlisted source file:*' } else { 'Sensitive or generated file is forbidden:*' }
    Assert-PackagingRejects -Root $fixture -Label $name -ExpectedMessage $expected
}
$fixture = New-ArchiveFixture
$privateMarker = ('-' * 5) + 'BEGIN ' + 'PRIVATE KEY' + ('-' * 5)
[IO.File]::WriteAllText((Join-Path $fixture 'README.md'), $privateMarker)
Assert-PackagingRejects -Root $fixture -Label 'private-key-content-in-allowlisted-file' -ExpectedMessage 'Recognizable secret content rejected*'
$fixture = New-ArchiveFixture
[IO.File]::WriteAllText((Join-Path $fixture 'README.md'), ('ghp_' + ('A' * 40)))
Assert-PackagingRejects -Root $fixture -Label 'recognizable-token-in-allowlisted-file' -ExpectedMessage 'Recognizable secret content rejected*'
foreach ($path in @('../outside.md','C:/outside.md','docs/../outside.md','.git','artifacts/private.md','README.md')) {
    $fixture = New-ArchiveFixture
    $manifest = @{ schemaVersion = 1; files = @('README.md','config/source-archive-manifest.json',$path) } | ConvertTo-Json
    [IO.File]::WriteAllText((Join-Path $fixture 'config/source-archive-manifest.json'), $manifest)
    $expected = if ($path -eq 'README.md') { 'Duplicate manifest path:*' } else { 'Unsafe archive path:*' }
    Assert-PackagingRejects -Root $fixture -Label ('manifest-path-' + $path) -ExpectedMessage $expected
}
$fixture = New-ArchiveFixture
$manifest = @{ schemaVersion = 1; files = @('README.md','missing.md','config/source-archive-manifest.json') } | ConvertTo-Json
[IO.File]::WriteAllText((Join-Path $fixture 'config/source-archive-manifest.json'), $manifest)
Assert-PackagingRejects -Root $fixture -Label 'missing-declared-file' -ExpectedMessage 'Missing source file:*'
$fixture = New-ArchiveFixture
[IO.File]::WriteAllText((Join-Path $fixture '.git'), 'Synthetic worktree metadata; not a repository.')
$output = Join-Path $fixture 'artifacts/positive.zip'
Write-NexalytSourceArchive -Root $fixture -OutputPath $output
Test-NexalytSourceArchive -Root $fixture -ArchivePath $output
$archive = [IO.Compression.ZipFile]::OpenRead($output)
try { if ($null -ne $archive.GetEntry('Nexalyt/.git')) { throw 'Worktree metadata leaked.' } } finally { $archive.Dispose() }
$script:packagingChecks++
$before = (Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash
$refused = $false
try { Write-NexalytSourceArchive -Root $fixture -OutputPath $output } catch {
    if ($_.Exception.Message -ne 'Archive exists; refusing overwrite.') { throw 'Unexpected overwrite-guard failure reason.' }
    $refused = $true
}
if (-not $refused -or (Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash -ne $before) { throw 'Archive overwrite guard failed.' }
$script:packagingChecks++
[IO.File]::WriteAllText((Join-Path $fixture 'README.md'), 'Changed synthetic source.')
$mismatch = $false
try { Test-NexalytSourceArchive -Root $fixture -ArchivePath $output } catch {
    if ($_.Exception.Message -notlike 'Archive *mismatch:*') { throw 'Unexpected source-drift failure reason.' }
    $mismatch = $true
}
if (-not $mismatch) { throw 'Source drift was not detected.' }
$script:packagingChecks++
Write-Output "Nexalyt packaging regression checks passed: $script:packagingChecks. Fixtures preserved under artifacts; no real secrets used."
