#requires -Version 7.2
[CmdletBinding()]
param()
. (Join-Path $PSScriptRoot 'Common.ps1')
$root = Get-NexalytRoot
$site = Join-Path $root 'website'
$pages = @('index.html','en.html','guide.html','guide-en.html','privacy.html','privacy-en.html')
$screens = @('overview','gaming','diagnostics','cleaner','storage','expert','settings','support')
$binary = @($screens | ForEach-Object { "media/$_.webp" }) + 'media/nexalyt-tour.mp4'
$allowed = $pages + @('style.css','site.js','brand.svg','media/tour-chapters.json','media/tour-vi.vtt','media/tour-en.vtt') + $binary
$files = @(Get-ChildItem -LiteralPath $site -File -Recurse)
if ($files.Count -ne $allowed.Count) { throw 'Unexpected website payload count.' }
foreach ($file in $files) {
    $name = [IO.Path]::GetRelativePath($site,$file.FullName).Replace('\','/')
    if ($name -cnotin $allowed -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $file.Length -lt 1 -or $file.Length -gt 4MB) { throw 'Invalid website asset.' }
    if ($name -cin $binary) {
        $bytes = [IO.File]::ReadAllBytes($file.FullName)
        if ($name.EndsWith('.webp') -and ([Text.Encoding]::ASCII.GetString($bytes,0,4) -cne 'RIFF' -or [Text.Encoding]::ASCII.GetString($bytes,8,4) -cne 'WEBP')) { throw 'Invalid reviewed WebP.' }
        if ($name.EndsWith('.mp4') -and [Text.Encoding]::ASCII.GetString($bytes,4,4) -cne 'ftyp') { throw 'Invalid tutorial MP4.' }
        continue
    }
    if ($file.Length -gt 100KB) { throw 'Text asset exceeds static budget.' }
    $content = [IO.File]::ReadAllText($file.FullName)
    if ($content -match '(?i)<script[^>]+src=["'']https?://|\b(?:eval|document\.write)\s*\(|<iframe|@import|url\(["'']?https?://') { throw 'Remote executable/tracking asset is not admitted.' }
    if ($file.Extension -eq '.vtt' -and !$content.StartsWith('WEBVTT')) { throw 'Invalid tutorial caption file.' }
    if ($file.Extension -ne '.html') { continue }
    $ids = @([regex]::Matches($content, '\bid="([^"]+)"') | ForEach-Object { $_.Groups[1].Value })
    if (@($ids | Select-Object -Unique).Count -ne $ids.Count) { throw 'Duplicate HTML ID.' }
    foreach ($target in [regex]::Matches($content, '(?:href="#|aria-controls=")([^"]+)')) {
        if ($target.Groups[1].Value -notin $ids) { throw 'Broken section/tab target.' }
    }
    foreach ($match in [regex]::Matches($content, '(?:href|src|poster)="([^"#]+)')) {
        $link = $match.Groups[1].Value
        if ($link -match '^(https://|mailto:)') { continue }
        $parts = $link -split '#',2
        if ($parts[0] -cnotin $allowed -or !(Test-Path -LiteralPath (Join-Path $site $parts[0]))) { throw 'Broken or unsafe local website link.' }
        if ($parts.Count -eq 2 -and $parts[1]) {
            $destination = [IO.File]::ReadAllText((Join-Path $site $parts[0]))
            if ($destination -notmatch ('\bid="'+[regex]::Escape($parts[1])+'"')) { throw 'Broken cross-page section.' }
        }
    }
    $english = $name -in @('en.html','guide-en.html','privacy-en.html')
    $language = if ($english) { 'en' } else { 'vi' }
    if ($content -notmatch ('<html lang="'+$language+'"') -or $content -notmatch 'hreflang="vi"' -or $content -notmatch 'hreflang="en"') { throw 'Language navigation contract missing.' }
    if ($name -in @('index.html','en.html','guide.html','guide-en.html')) {
        if ($content -notmatch 'preload="none"' -or $content -match '\bautoplay\b' -or $content -notmatch 'tour-vi.vtt' -or $content -notmatch 'tour-en.vtt') { throw 'Consent-first captioned video contract missing.' }
    }
}
[xml]$logo = [IO.File]::ReadAllText((Join-Path $site 'brand.svg'))
if ($logo.DocumentElement.LocalName -ne 'svg') { throw 'Logo is not SVG.' }
foreach ($page in @('index.html','en.html')) {
    $html = [IO.File]::ReadAllText((Join-Path $site $page))
    if ($html -notmatch '3098D1683EE4F18E92C810BF63B728674D504349CC9545DD4E91B967CF1C81E2' -or
        $html -notmatch 'https://github.com/Diablo-Loc/Nexalyt-Releases/releases/download/v1.0.0/Nexalyt-1.0.0-win-x64-setup.exe') { throw 'Reviewed product download/checksum mismatch.' }
}
$tutorial = Get-Content -LiteralPath (Join-Path $site 'media/tour-chapters.json') -Raw | ConvertFrom-Json
$next = 0
foreach ($chapter in $tutorial.chapters) {
    if ($chapter.start -ne $next -or $chapter.duration -lt 8 -or $chapter.screen -cnotin $screens -or !$chapter.en -or !$chapter.vi -or $chapter.captions.Count -ne 2) { throw 'Invalid tutorial chapter sequence.' }
    foreach ($cue in $chapter.captions) { if (!$cue.en -or !$cue.vi) { throw 'Incomplete tutorial translation.' } }
    $next += $chapter.duration
}
if ($next -ne $tutorial.seconds -or $tutorial.version -ne '1.0.0') { throw 'Tutorial duration/version mismatch.' }
Write-Output "Website checks passed: $($files.Count) bounded first-party assets, VI/EN home/guide/privacy, local links, $($tutorial.seconds)s tutorial/captions and reviewed product checksum. Browser playback/layout and hosted availability are separate checks."
