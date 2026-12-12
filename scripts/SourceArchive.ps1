#requires -Version 7.2
. (Join-Path $PSScriptRoot 'Common.ps1')

function Assert-NexalytArchiveRelativePath {
    param([Parameter(Mandatory)][string]$RelativePath)
    if ([IO.Path]::IsPathRooted($RelativePath) -or $RelativePath.Contains('\') -or
        $RelativePath.Contains(':') -or $RelativePath -match '(^|/)(\.|\.\.|\.git|artifacts|bin|obj|\.packages|\.tmp|\.dotnet-home|\.nuget-http)(/|$)' -or
        $RelativePath -match '//|/$') { throw "Unsafe archive path: $RelativePath" }
    $name = [IO.Path]::GetFileName($RelativePath)
    $extension = [IO.Path]::GetExtension($RelativePath).ToLowerInvariant()
    if ($name -match '^(\.env|id_rsa|id_ed25519|credentials|secrets)(\.|$)' -or
        $extension -in @('.key','.pem','.pfx','.p12','.snk','.jks','.keystore','.etl','.dmp','.db','.sqlite','.sqlite3','.csv','.log','.zip','.7z','.exe','.dll','.pdb','.bak','.sql','.jsonl','.ndjson','.user','.suo')) {
        throw "Sensitive or generated file is forbidden: $RelativePath"
    }
    $allowed = @('.md','.cs','.csproj','.props','.json','.slnx','.config','.toml','.ps1','.yml','.yaml','.xaml','.xml','.manifest')
    if ($RelativePath -ceq 'src/Nexalyt.Desktop/GamingEtwRelay.cpp') { return }
    if ($RelativePath -ceq 'src/Nexalyt.Desktop/Assets/Nexalyt.ico') { return }
    # Owner-authorized public product site: static first-party assets only, no runtime data.
    if ($RelativePath -cin @('website/index.html','website/en.html','website/guide.html','website/guide-en.html',
        'website/privacy.html','website/privacy-en.html','website/style.css','website/site.js','website/brand.svg','.github/CODEOWNERS',
        'scripts/render-tutorial.py','website/media/overview.webp','website/media/gaming.webp','website/media/diagnostics.webp',
        'website/media/cleaner.webp','website/media/storage.webp','website/media/expert.webp','website/media/settings.webp',
        'website/media/support.webp','website/media/nexalyt-tour.mp4','website/media/tour-vi.vtt','website/media/tour-en.vtt',
        'website/media/tour-chapters.json')) { return }
    # Full WinUtil MIT notice is part of the pinned source distribution.
    if ($RelativePath -ceq 'src/Nexalyt.Desktop/ThirdParty/WinUtil/LICENSE') { return }
    # Phase07 installer source only; never add arbitrary scripts/binaries or user documents.
    if ($RelativePath -cin @('installer/Nexalyt.iss','installer/TERMS.txt','installer/INSTALL-NOTES.txt')) { return }
    if ($extension -notin $allowed -and $name -notin @('.editorconfig','.gitattributes','.gitignore')) {
        throw "File type needs explicit source-policy review: $RelativePath"
    }
}

function Get-NexalytArchiveSnapshot {
    param([Parameter(Mandatory)][string]$Root)
    $Root = [IO.Path]::GetFullPath($Root)
    $manifestName = 'config/source-archive-manifest.json'
    $manifestPath = Assert-NexalytWritePath -Root $Root -Path (Join-Path $Root $manifestName)
    $manifest = [IO.File]::ReadAllText($manifestPath) | ConvertFrom-Json -AsHashtable
    if ($manifest.schemaVersion -ne 1 -or $manifest.files.Count -lt 1 -or $manifest.files.Count -gt 1000) { throw 'Invalid source manifest.' }
    $declared = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($relative in $manifest.files) {
        if ($relative -isnot [string]) { throw 'Source manifest paths must be strings.' }
        Assert-NexalytArchiveRelativePath -RelativePath $relative
        if (-not $declared.Add($relative)) { throw "Duplicate manifest path: $relative" }
    }
    if (-not $declared.Contains($manifestName)) { throw 'Source manifest must include itself.' }
    $available = @(Get-NexalytSourceFiles -Root $Root)
    foreach ($file in $available) {
        $relative = [IO.Path]::GetRelativePath($Root, $file.FullName).Replace('\','/')
        Assert-NexalytArchiveRelativePath -RelativePath $relative
        if (-not $declared.Contains($relative)) { throw "Unlisted source file: $relative" }
    }
    $result = [Collections.Generic.List[object]]::new()
    $total = 0L
    $utf8 = [Text.UTF8Encoding]::new($false, $true)
    foreach ($relative in ($manifest.files | Sort-Object -CaseSensitive)) {
        $path = Assert-NexalytWritePath -Root $Root -Path (Join-Path $Root $relative)
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing source file: $relative" }
        if ((Get-Item -LiteralPath $path).Length -gt 4MB) { throw "Source file exceeds size limit: $relative" }
        [byte[]]$bytes = [IO.File]::ReadAllBytes($path)
        $total += $bytes.Length
        if ($total -gt 16MB) { throw 'Source snapshot exceeds total size limit.' }
        $reviewedBinary = $relative -ceq 'src/Nexalyt.Desktop/Assets/Nexalyt.ico' -or
            $relative -cmatch '^website/media/(overview|gaming|diagnostics|cleaner|storage|expert|settings|support)\.webp$' -or
            $relative -ceq 'website/media/nexalyt-tour.mp4'
        $content = if ($reviewedBinary) { '' } else { $utf8.GetString($bytes) }
        if ($content -match '-----BEGIN (?:RSA |EC |DSA |OPENSSH |ENCRYPTED )?PRIVATE KEY-----' -or
            $content -match 'gh[pousr]_[A-Za-z0-9]{36,}' -or $content -match 'AKIA[A-Z0-9]{16}' -or
            $content -match '(?im)(?:password|api[_-]?key|client[_-]?secret|access[_-]?token)\s*[:=]\s*["'']?[A-Za-z0-9+/=_-]{12,}') {
            throw "Recognizable secret content rejected (value redacted): $relative"
        }
        $result.Add([pscustomobject]@{ RelativePath = $relative; Content = $bytes; Hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)) })
    }
    if ($result.Count -ne $available.Count) { throw 'Manifest/source inventory mismatch.' }
    return $result.ToArray()
}

function Write-NexalytSourceArchive {
    param([Parameter(Mandatory)][string]$Root, [Parameter(Mandatory)][string]$OutputPath)
    # All files and content are checked before output is created. Serialize the checked bytes,
    # not files reopened after validation, to avoid validation-to-packaging content drift.
    $snapshot = @(Get-NexalytArchiveSnapshot -Root $Root)
    $output = Assert-NexalytWritePath -Root $Root -Path $OutputPath
    if (Test-Path -LiteralPath $output) { throw 'Archive exists; refusing overwrite.' }
    [void][IO.Directory]::CreateDirectory((Split-Path $output -Parent))
    $stream = [IO.FileStream]::new($output, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try {
        $archive = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create, $true)
        try {
            foreach ($file in $snapshot) {
                $entry = $archive.CreateEntry(('Nexalyt/' + $file.RelativePath), [IO.Compression.CompressionLevel]::Optimal)
                $entry.LastWriteTime = [DateTimeOffset]::new(2000, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
                $entryStream = $entry.Open()
                try { $entryStream.Write($file.Content, 0, $file.Content.Length) } finally { $entryStream.Dispose() }
            }
        } finally { $archive.Dispose() }
    } finally { $stream.Dispose() }
}

function Test-NexalytSourceArchive {
    param([Parameter(Mandatory)][string]$Root, [Parameter(Mandatory)][string]$ArchivePath)
    $snapshot = @(Get-NexalytArchiveSnapshot -Root $Root)
    $archivePath = Assert-NexalytWritePath -Root $Root -Path $ArchivePath
    $archive = [IO.Compression.ZipFile]::OpenRead($archivePath)
    try {
        if ($archive.Entries.Count -ne $snapshot.Count) { throw 'Archive entry-count mismatch.' }
        $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        foreach ($entry in $archive.Entries) {
            if (-not $entry.FullName.StartsWith('Nexalyt/', [StringComparison]::Ordinal) -or -not $names.Add($entry.FullName)) { throw 'Invalid or duplicate archive entry.' }
            Assert-NexalytArchiveRelativePath -RelativePath $entry.FullName.Substring(8)
        }
        foreach ($file in $snapshot) {
            $entry = $archive.GetEntry('Nexalyt/' + $file.RelativePath)
            if ($null -eq $entry -or $entry.Length -ne $file.Content.Length) { throw "Archive length/path mismatch: $($file.RelativePath)" }
            $entryStream = $entry.Open()
            try { $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($entryStream)) } finally { $entryStream.Dispose() }
            if ($hash -ne $file.Hash) { throw "Archive content mismatch: $($file.RelativePath)" }
        }
    } finally { $archive.Dispose() }
    Write-Output "Nexalyt source archive verified: $($snapshot.Count) exact entries and SHA256 matches."
}
