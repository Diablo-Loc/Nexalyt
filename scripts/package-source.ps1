#requires -Version 7.2
[CmdletBinding()]
param()
. (Join-Path $PSScriptRoot 'Common.ps1')
$root = Get-NexalytRoot
& (Join-Path $PSScriptRoot 'verify.ps1')
$output = Assert-NexalytWritePath -Root $root -Path (Join-Path $root 'artifacts/Nexalyt-Phase00-Starter.zip')
if (Test-Path -LiteralPath $output) { throw 'Archive exists. Preserve or rename it before packaging again.' }
[void][IO.Directory]::CreateDirectory((Split-Path $output -Parent))
$archive = [IO.Compression.ZipFile]::Open($output, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($file in (Get-NexalytSourceFiles -Root $root | Sort-Object FullName)) {
        if ($file.Extension -in @('.pfx','.p12','.etl','.dmp','.exe','.dll') -or $file.Name -like '.env*') { throw "Refusing sensitive/binary source artifact: $($file.Name)" }
        $relative = [IO.Path]::GetRelativePath($root, $file.FullName).Replace('\','/')
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, ('Nexalyt/' + $relative), [IO.Compression.CompressionLevel]::Optimal)
    }
} finally { $archive.Dispose() }
Get-FileHash -LiteralPath $output -Algorithm SHA256 | Format-List Algorithm,Hash,Path
