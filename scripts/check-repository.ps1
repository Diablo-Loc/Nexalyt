#requires -Version 7.2
[CmdletBinding()]
param()
. (Join-Path $PSScriptRoot 'Common.ps1')
. (Join-Path $PSScriptRoot 'NativeBoundary.ps1')
$root = Get-NexalytRoot
$files = @(Get-NexalytSourceFiles -Root $root)
$textExtensions = @('.md','.cs','.cpp','.csproj','.props','.json','.slnx','.xml','.config','.toml','.ps1','.yml','.yaml','.xaml','.manifest','.editorconfig','.gitattributes','.gitignore','.html','.css','.js','.svg','.vtt','.py')
$legacyPattern = 'Laptop' + '\s*Health' + '\s*Lab'
foreach ($file in $files) {
    if ($file.Name -match $legacyPattern) { throw "Legacy brand path: $($file.FullName)" }
    if ($file.Extension -notin $textExtensions -and $file.Name -notin @('.editorconfig','.gitattributes','.gitignore')) { continue }
    # Keep the upstream release byte-identical, including its authored whitespace.
    # Only this exact vendor blob has a formatting exemption; application code
    # and the embedding adapter continue through the ordinary checks.
    if ([IO.Path]::GetRelativePath($root, $file.FullName).Replace('\','/') -ceq 'src/Nexalyt.Desktop/ThirdParty/WinUtil/winutil.upstream.ps1') {
        if ((Get-FileHash -LiteralPath $file.FullName).Hash -cne 'E9D05A59D564B4FBB61FCFA1A594504A0F81E8D27C787119E72A99B57DDBE66D') { throw 'Upstream WinUtil release changed.' }
        continue
    }
    $content = [IO.File]::ReadAllText($file.FullName)
    if ([IO.Path]::GetRelativePath($root, $file.FullName).Replace('\','/') -ceq 'src/Nexalyt.Desktop/ThirdParty/WinUtil/winutil.nexalyt.ps1') {
        if ((Get-FileHash -LiteralPath $file.FullName).Hash -cne '015D0625D25F7E1984A44D4F730CD9467EDE11723152C469F3CC4B7B7942DCC8') { throw 'Hosted WinUtil release changed.' }
        $content = [regex]::Replace($content, '(?m)[	 ]+$', '')
    }
    if ($content -match $legacyPattern) { throw "Legacy brand content: $($file.FullName)" }
    if ($content -match '(?m)[\t ]+$') { throw "Trailing whitespace: $($file.FullName)" }
    # NuGet owns lock-file serialization and does not add a final newline.
    if ($file.Name -ne 'packages.lock.json' -and $content.Length -gt 0 -and -not $content.EndsWith("`n")) { throw "Missing final newline: $($file.FullName)" }
    if ($file.Extension -eq '.cpp') {
        Assert-NexalytNativeSource -RelativePath ([IO.Path]::GetRelativePath($root, $file.FullName).Replace('\','/')) -Content $content
    }
    if ($file.Extension -eq '.json') { $null = $content | ConvertFrom-Json -ErrorAction Stop }
    if ($file.Extension -in @('.csproj','.props','.slnx','.xaml','.manifest') -or $file.Name -eq 'NuGet.Config') { $null = [xml]$content }
    if ($file.Extension -eq '.ps1') {
        $tokens = $null; $parseErrors = $null
        $null = [Management.Automation.Language.Parser]::ParseInput($content, [ref]$tokens, [ref]$parseErrors)
        if ($parseErrors.Count -gt 0) { throw "PowerShell syntax error: $($file.FullName): $parseErrors" }
    }
    if ($file.Extension -eq '.md') {
        foreach ($match in [regex]::Matches($content, '\]\(([^)]+)\)')) {
            $link = $match.Groups[1].Value
            if ($link -match '^(https?://|#|mailto:)') { continue }
            $target = [Uri]::UnescapeDataString(($link -split '#')[0])
            if ($target -and -not (Test-Path -LiteralPath (Join-Path $file.DirectoryName $target))) { throw "Broken local link: $($file.Name) -> $link" }
        }
    }
}
$brand = Get-Content -LiteralPath (Join-Path $root 'config/brand.json') -Raw | ConvertFrom-Json
if ($brand.name -ne 'Nexalyt' -or $brand.solution -ne 'Nexalyt.slnx' -or $brand.executable -ne 'Nexalyt.exe') { throw 'Brand contract changed.' }
if ((Split-Path $root -Leaf) -ne 'Nexalyt') { throw 'Extract or open this repository in a folder named Nexalyt.' }
$baseline = Get-Content -LiteralPath (Join-Path $root 'config/safety-baseline.json') -Raw | ConvertFrom-Json
if ($baseline.phase -ne '00' -or $baseline.dataMode -ne 'synthetic-only') { throw 'Phase 00 baseline changed.' }
foreach ($key in @('systemMutationAllowed','liveCollectorsAllowed','adminAllowed','automaticOptimizationAllowed','networkInApplicationAllowed')) {
    if ($baseline.$key -ne $false) { throw "Phase 00 capability must remain false: $key" }
}
$allowed = @{
    'Nexalyt.Domain' = @()
    'Nexalyt.Contracts' = @('Nexalyt.Domain')
    'Nexalyt.Modules.Telemetry' = @('Nexalyt.Contracts')
    'Nexalyt.CollectorHost' = @('Nexalyt.Modules.Telemetry')
    'Nexalyt.SensorHost' = @()
    'Nexalyt.LatencyHost' = @('Nexalyt.Contracts')
    'Nexalyt.Desktop' = @('Nexalyt.Contracts','Nexalyt.Domain','Nexalyt.Modules.Telemetry')
}
foreach ($project in Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -Filter '*.csproj') {
    if (-not $allowed.ContainsKey($project.BaseName)) { throw "New source project needs architecture review: $($project.Name)" }
    $xml = [xml][IO.File]::ReadAllText($project.FullName)
    $assemblyNode = $xml.SelectSingleNode('//AssemblyName')
    $expectedAssembly = if ($project.BaseName -eq 'Nexalyt.Desktop') { 'Nexalyt' } else { $project.BaseName }
    if ($null -ne $assemblyNode -and $assemblyNode.InnerText -cne $expectedAssembly) { throw "Assembly name mismatch: $($project.Name)" }
    if ($project.BaseName -eq 'Nexalyt.Desktop' -and $null -eq $assemblyNode) { throw 'Desktop must explicitly produce the Nexalyt executable.' }
    $namespaceNode = $xml.SelectSingleNode('//RootNamespace')
    if ($null -ne $namespaceNode -and $namespaceNode.InnerText -cne $project.BaseName) { throw "Root namespace mismatch: $($project.Name)" }
    $refs = @($xml.SelectNodes('//ProjectReference') | ForEach-Object { [IO.Path]::GetFileNameWithoutExtension($_.Include) })
    $expectedRefs = ($allowed[$project.BaseName] | Sort-Object) -join ';'
    $actualRefs = ($refs | Sort-Object) -join ';'
    if ($expectedRefs -cne $actualRefs) { throw "Project references violate architecture: $($project.Name)" }
    $packages = @($xml.SelectNodes('//PackageReference'))
    if ($project.BaseName -eq 'Nexalyt.SensorHost') {
        if ($packages.Count -ne 1 -or $packages[0].Include -cne 'LibreHardwareMonitorLib') { throw 'Only the reviewed portable sensor library is permitted in SensorHost.' }
    } elseif ($project.BaseName -eq 'Nexalyt.LatencyHost') {
        if ($packages.Count -ne 1 -or $packages[0].Include -cne 'Microsoft.Diagnostics.Tracing.TraceEvent' -or $packages[0].ExcludeAssets -cne 'build;buildTransitive') { throw 'Only the reviewed TraceEvent reader package is permitted in LatencyHost; native build assets stay excluded.' }
    } elseif ($packages.Count -gt 0) { throw 'No third-party package is admitted in ordinary application modules.' }
}
foreach ($source in $files | Where-Object { $_.Extension -eq '.cs' -and $_.FullName.StartsWith((Join-Path $root 'src')) }) {
    $content = [IO.File]::ReadAllText($source.FullName)
    if ($content -notmatch 'namespace Nexalyt(\.|;)') { throw "Namespace mismatch: $($source.Name)" }
    $relative = [IO.Path]::GetRelativePath($root, $source.FullName).Replace('\', '/')
    Assert-NexalytNativeSource -RelativePath $relative -Content $content
}
# The versioned host outlives the UI. Keep its transport-independent verifier,
# installer recovery exception and signing boundary under the same review as Desktop.
$updatePins = @{
    'installer/UpdateTicket.cs' = '8091340B996AD06B98F133423D238F198C4BF95FC39E3A4170F571F5EB7C7725'
    'installer/UpdateHost.cs' = '6CEA9C759532BB20649BA75F9B3C9D04D80E68C6313840F72DA2CF09B788A10C'
    'installer/Nexalyt.iss' = '1C040A5E6298D7EA65620FFF6DFEB21BBD7BFCD25A0EF41F926B809779F1A508'
    'scripts/sign-update.ps1' = 'BB0C7BAE428874ED9C8903868C6731534A717456A501F282134104550D6FE17C'
}
foreach ($item in $updatePins.Keys) {
    $canonical = [IO.File]::ReadAllText((Join-Path $root $item)).Replace("`r`n","`n")
    if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($canonical))) -cne $updatePins[$item]) {
        throw "Review the signed update and recovery boundary before changing $item."
    }
}
$manifest = [xml][IO.File]::ReadAllText((Join-Path $root 'src/Nexalyt.Desktop/app.manifest'))
if ($manifest.SelectSingleNode('//*[local-name()="requestedExecutionLevel"]').level -ne 'asInvoker') { throw 'Manifest must remain asInvoker.' }
if ($manifest.SelectSingleNode('//*[local-name()="assemblyIdentity"]').name -cne 'Nexalyt') { throw 'Manifest brand mismatch.' }
Write-Output "Nexalyt repository checks passed ($($files.Count) source files). Heuristic checks supplement human review."
. (Join-Path $PSScriptRoot 'SourceArchive.ps1')
$snapshot = @(Get-NexalytArchiveSnapshot -Root $root)
Write-Output "Reviewed source-manifest/content preflight passed: $($snapshot.Count) files."
