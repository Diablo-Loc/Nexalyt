#requires -Version 7.2
[CmdletBinding()]
param([Parameter(Mandatory)][string]$OutputDirectory, [switch]$Product, [string]$GpuReview, [string]$GamingSourceDirectory)
. (Join-Path $PSScriptRoot 'Common.ps1')
$root = Get-NexalytRoot
$target = Assert-NexalytWritePath -Root $root -Path ([IO.Path]::GetFullPath($OutputDirectory, $root))
if (-not $target.StartsWith((Join-Path $root 'artifacts') + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Preview package must be inside checkout artifacts.' }
if (Test-Path -LiteralPath $target) { throw 'Preview package target exists; nothing is overwritten.' }
$changes = & git -C $root status --porcelain --untracked-files=all
if ($LASTEXITCODE -ne 0 -or $changes) { throw 'Checkpoint reviewed source before packaging; working tree must be clean.' }
$revision = & git -C $root rev-parse HEAD
if ($LASTEXITCODE -ne 0 -or $revision -notmatch '^[0-9a-f]{40}$') { throw 'Cannot identify package source.' }
[xml]$buildProperties = Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props') -Raw
$version = $buildProperties.Project.PropertyGroup.InformationalVersion
$inactiveStable = !$Product -and $version -match '^\d+\.\d+\.\d+$'
if (!$inactiveStable -and $version -notmatch '^\d+\.\d+\.\d+-(preview|rc)\.\d+$') { throw 'Preview version is invalid.' }
# Stable source CI still verifies the fourteen-file INACTIVE package. This does
# not admit a Stable Product package, embed an activation catalog or launch it.
if ($version -match '-rc\.' -and !$Product) { throw 'A release candidate requires a product package.' }
$gpu = [ordered]@{}
$gpuCatalogPath = $null
if ($GpuReview) {
    if (!$Product) { throw 'GPU review requires a product package.' }
    $approved = Assert-NexalytWritePath -Root $root -Path ([IO.Path]::GetFullPath($GpuReview,$root))
    if ((Get-Item -LiteralPath $approved).Length -gt 16KB) { throw 'GPU review size rejected.' }
    $receipt = Get-Content -LiteralPath $approved -Raw | ConvertFrom-Json -AsHashtable
    if ($receipt.Profile -cne 'hardware-cards-full-preview-v1' -or $null -eq $receipt.Libraries) { throw 'Unsupported GPU review.' }
    $windowsSystem = [Environment]::GetFolderPath([Environment+SpecialFolder]::System)
    foreach ($name in @('dxcore.dll','powrprof.dll','nvml.dll')) {
        $path = Join-Path $windowsSystem $name
        $signature = Get-AuthenticodeSignature -LiteralPath $path
        $digest = (Get-FileHash -LiteralPath $path).Hash
        if ($signature.Status -ne 'Valid' -or $digest -cne $receipt.Libraries[$name]) { throw 'A reviewed System32 sensor library is missing, changed, or not trusted.' }
        $gpu.Add($name, $digest)
    }
    $gpuCatalogPath = Assert-NexalytWritePath -Root $root -Path (Join-Path $root ('.tmp/ProductGpu-' + [guid]::NewGuid().ToString('N') + '.sha256'))
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($gpuCatalogPath))
    $file = [IO.File]::Open($gpuCatalogPath,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
    try {
        $lines = @($gpu.Keys | ForEach-Object { $_ + '|' + $gpu[$_] }) -join [char]10
        $file.Write([Text.Encoding]::ASCII.GetBytes($lines + [char]10))
    } finally { $file.Dispose() }
}
# Build the worker first. The product desktop embeds its seven exact hashes.
Invoke-NexalytEnvironment {
    Invoke-NexalytDotnet -Arguments @('build','src/Nexalyt.CollectorHost/Nexalyt.CollectorHost.csproj','-c','Release','--no-restore','--no-incremental','--disable-build-servers')
    $mode = if ($Product) { 'true' } else { 'false' }
    $argsForDesktop = @('build','src/Nexalyt.Desktop/Nexalyt.Desktop.csproj','-c','Release','--no-restore','--no-incremental','--no-dependencies','--disable-build-servers',"-p:NexalytProductBuild=$mode")
    if ($gpuCatalogPath) { $argsForDesktop += "-p:NexalytProductGpuCatalog=$gpuCatalogPath" }
    Invoke-NexalytDotnet -Arguments $argsForDesktop
}
$activation = if ($Product) {
    'Product candidate: checks the embedded collector catalog and trusted local path before Advanced Live.'
} else {
    'Inactive: no preview.json/lab.json. Packaging grants no native execution.'
}
$shared = @('Nexalyt.Domain.dll','Nexalyt.Contracts.dll','Nexalyt.Modules.Telemetry.dll')
$groups = @(@{ Folder = 'ui'; Project = 'Nexalyt.Desktop'; Assembly = 'Nexalyt' }, @{ Folder = 'collector'; Project = 'Nexalyt.CollectorHost'; Assembly = 'Nexalyt.CollectorHost' })
$held = [Collections.Generic.List[IO.FileStream]]::new()
$entries = [Collections.Generic.List[object]]::new()
try {
    foreach ($group in $groups) {
        # Exactly fourteen named runtime files; no recursive copy, PDB, keys, recordings or test programs.
        $names = @('.exe','.dll','.deps.json','.runtimeconfig.json') | ForEach-Object { $group.Assembly + $_ }
        foreach ($name in @($names) + $shared) {
            $path = Assert-NexalytWritePath -Root $root -Path (Join-Path $root ('src/' + $group.Project + '/bin/Release/net10.0-windows/' + $name))
            $stream = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read); $held.Add($stream)
            if ($stream.Length -lt 1 -or $stream.Length -gt 16MB) { throw 'Preview artifact size rejected.' }
            if ([IO.Path]::GetExtension($name) -eq '.dll' -and [Diagnostics.FileVersionInfo]::GetVersionInfo($path).ProductVersion -ne ($version + '+' + $revision)) { throw 'Artifacts must match the checkpoint; run Release build first.' }
            $digest = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)); $stream.Position = 0
            $entries.Add([pscustomobject]@{ RelativePath = $group.Folder + '/' + $name; Bytes = $stream.Length; SHA256 = $digest; Stream = $stream })
        }
        $runtime = Get-Content -LiteralPath (Join-Path $root ('src/' + $group.Project + '/bin/Release/net10.0-windows/' + $group.Assembly + '.runtimeconfig.json')) -Raw | ConvertFrom-Json
        if ($runtime.runtimeOptions.rollForward -ne 'Disable') { throw 'Runtime roll-forward must remain disabled.' }
        $frameworks = @(if ($group.Folder -eq 'ui') { $runtime.runtimeOptions.frameworks } else { $runtime.runtimeOptions.framework })
        $expected = @(if ($group.Folder -eq 'ui') { 'Microsoft.NETCore.App'; 'Microsoft.WindowsDesktop.App' } else { 'Microsoft.NETCore.App' })
        if ($frameworks.Count -ne $expected.Count -or @(Compare-Object $expected @($frameworks | ForEach-Object name)).Count -ne 0 -or @($frameworks | Where-Object { $_.version -ne '10.0.15' -or $_.name -notin $expected }).Count -ne 0) { throw 'Pinned runtime mismatch.' }
    }
    if ($entries.Count -ne 14) { throw 'Incomplete artifact set.' }
    # Read the catalog from the built desktop without running it. Compare all seven worker digests.
    $desktop = $entries | Where-Object RelativePath -ceq 'ui/Nexalyt.dll'
    $assemblyBytes = [byte[]]::new($desktop.Bytes)
    try { $desktop.Stream.ReadExactly($assemblyBytes) } finally { $desktop.Stream.Position = 0 }
    $assembly = [Reflection.Assembly]::Load($assemblyBytes)
    $catalog = $assembly.GetManifestResourceStream('Nexalyt.ProductCollector.sha256')
    if (($null -ne $catalog) -ne $Product.IsPresent) {
        if ($null -ne $catalog) { $catalog.Dispose() }
        throw 'Desktop build mode and package mode do not match.'
    }
    if ($Product) {
        $reader = [IO.StreamReader]::new($catalog)
        try {
            $hashes = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
            while ($null -ne ($line = $reader.ReadLine())) {
                $pair = $line.Split('|', 2)
                if ($pair.Count -ne 2 -or $hashes.Count -ge 7 -or !$hashes.TryAdd($pair[0], $pair[1])) {
                    throw 'Embedded collector catalog is malformed.'
                }
            }
            foreach ($entry in $entries | Where-Object RelativePath -clike 'collector/*') {
                if (!$hashes.ContainsKey($entry.RelativePath.Substring(10)) -or
                    $hashes[$entry.RelativePath.Substring(10)] -cne $entry.SHA256) {
                    throw 'Embedded collector does not match packaged worker.'
                }
            }
        } finally { $reader.Dispose() }
    }
    $gpuResource = $assembly.GetManifestResourceStream('Nexalyt.ProductGpu.sha256')
    if (($null -ne $gpuResource) -ne ($gpu.Count -eq 3)) {
        if ($null -ne $gpuResource) { $gpuResource.Dispose() }
        throw 'GPU resource mismatch.'
    }
    if ($gpuResource) {
        $reader = [IO.StreamReader]::new($gpuResource)
        try {
            foreach ($name in $gpu.Keys) {
                if ($reader.ReadLine() -cne ($name + '|' + $gpu[$name])) { throw 'Embedded GPU digest mismatch.' }
            }
            if ($null -ne $reader.ReadLine()) { throw 'Unexpected GPU resource entry.' }
        } finally { $reader.Dispose() }
    }
    if ($GamingSourceDirectory) {
        if (!$Product) { throw 'Gaming Lab live capture requires a product package.' }
        $gamingSource = Assert-NexalytWritePath -Root $root -Path ([IO.Path]::GetFullPath($GamingSourceDirectory, $root))
        $gamingFiles = @(
            @{ Source = 'PresentMon-2.6.0-x64.exe'; Name = 'PresentMon-2.6.0-x64.exe'; SHA256 = 'B2A706BC6AD475749E3B7E3409263AA1E6906D45BDCF993F6DBC0F660188F1AF' },
            @{ Source = 'license.txt'; Name = 'LICENSE.txt'; SHA256 = '4C949341B1893C8C6AD82F7FB4EEDF622CD1FD9C22A9AF8F19B2DAC19D1947B6' },
            @{ Source = 'third-party.txt'; Name = 'THIRD_PARTY.txt'; SHA256 = 'E039937F1A2FC2EB8F24A25B4229551A5A8056026D2DA878507E20269EB56267' }
        )
        if (Test-Path -LiteralPath (Join-Path $gamingSource 'Nexalyt.GamingEtwRelay.exe') -PathType Leaf) {
            $gamingFiles += @{ Source = 'Nexalyt.GamingEtwRelay.exe'; Name = 'Nexalyt.GamingEtwRelay.exe';
                SHA256 = '0B76F884A599D2043F5EFB20BC7134827265FB776590FAD38AEF42C7B79A71C9' }
        }
        foreach ($asset in $gamingFiles) {
            $path = Assert-NexalytWritePath -Root $root -Path (Join-Path $gamingSource $asset.Source)
            if ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Gaming asset is linked.' }
            $stream = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
            $held.Add($stream)
            $digest = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)); $stream.Position = 0
            if ($digest -cne $asset.SHA256) { throw 'Gaming asset differs from the reviewed release.' }
            if ($asset.Name -ceq 'PresentMon-2.6.0-x64.exe') {
                $signature = Get-AuthenticodeSignature -LiteralPath $path
                if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Thumbprint -cne 'BF07AF4995EFFDB3CAA3466D6AB616136A1762CC') {
                    throw 'Gaming console signature is untrusted.'
                }
            }
            $entries.Add([pscustomobject]@{ RelativePath = 'ui/gaming/' + $asset.Name; Bytes = $stream.Length; SHA256 = $digest; Stream = $stream })
        }
    }
    [void][IO.Directory]::CreateDirectory($target)
    foreach ($entry in $entries) {
        $destination = Assert-NexalytWritePath -Root $root -Path (Join-Path $target $entry.RelativePath)
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination))
        $copy = [IO.File]::Open($destination, [IO.FileMode]::CreateNew, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
        try {
            $entry.Stream.CopyTo($copy, 65536); $copy.Flush(); $copy.Position = 0
            if ($copy.Length -ne $entry.Bytes -or [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($copy)) -ne $entry.SHA256) { throw 'Copy verification failed; partial package preserved.' }
        } finally { $copy.Dispose() }
    }
    $review = [ordered]@{
        Product = 'Nexalyt (System Performance Suite)'; Version = $version; Source = $revision; SDK = '10.0.404'; Runtime = '10.0.15'; Architecture = 'x64'
        Activation = $activation; SensorLibraries = $gpu
        Accepted = $false; HR12 = 'Open'; M03 = 'Medium/Open'; G03 = 'Human Commercial review Pending'
        Files = @($entries | Select-Object RelativePath,Bytes,SHA256)
    } | ConvertTo-Json -Depth 5
    $guide = @'
Nexalyt - Windows x64 portable preview

Open ui\Nexalyt.exe with an ordinary Windows account. This package is INACTIVE:
readings remain N/A until a separately authorized trusted private Preview is
prepared. No activation manifest is included. Do not bypass integrity/permission
checks, run as Administrator or change Windows security. The Overview process
card lists up to five real process groups by resident RAM during Live.
System Information reads the configuration available to the Windows account.
Requires x64 .NET and
Windows Desktop runtime 10.0.15; this package installs/updates nothing.

Implemented: bounded Live/History charts, independent RAM recording and optional
approved-root file recording, session list/read-only replay/selected deletion,
GPU/disk counter history and original startup context, Dark/high-contrast UI.
RAM copies are lost on Close. File storage is disabled without separately approved
activation and explicit user selection. No AppData/automatic purge/overwrite,
installer, background service, driver, optimization or synthetic production source.

package-review.json contains the source revision and fourteen artifact hashes.
Checksums establish integrity only; this is an unsigned development build.
Sensor/accuracy/performance/endurance/supported-Windows qualification is incomplete.
HR12/M03 remain Open; only the Product Owner accepts Phase 01.
'@
    if ($Product) {
        $guide = @"
Nexalyt Hardware Monitor - Windows x64 portable release candidate

Extract the complete package to a private folder in your Windows profile on a
local fixed drive. Keep ui and collector together. Open ui\Nexalyt.exe under
your usual account. Requires .NET Desktop Runtime x64 10.0.15. Advanced Live
starts after security and resource checks. On supported systems, the installed
Intel CPU and DDR5 helpers request Windows consent separately. Declining consent
leaves standard monitoring available. Live reads CPU, per-logical-processor load (up to 64), RAM, battery/AC,
Windows-volume capacity, display inventory, total disk read/write rates and GPU engine load by process when available. Windows Storage checks the health of the uniquely mapped direct-attached Windows disk (ATA, SATA, SAS or NVMe).

Ordinary Live runs until Pause, Close or a safety stop. The chart keeps at
most five minutes in memory. The ten-minute limit applies to test sessions.
Recording captures bounded RAM sessions independently of Live. History opens
the captured samples. Sessions are cleared on close. Disk recording is off.

Unsigned candidate. Public release, compatibility and Live resource targets
are pending. package-review.json lists all fourteen artifact digests.
"@
    }
    if ($gpu.Count -eq 3) {
        $guide = $guide.Replace('Unsigned candidate.',
            "A normal launch requests reviewed NVIDIA and Intel UHD sensors. NVML may wake or keep the discrete GPU awake. For Live without optional NVIDIA/Intel sources, run & .\ui\Nexalyt.exe --overview-live from PowerShell in the package root. Hardware-dependent values remain unavailable when their source cannot be verified.$([Environment]::NewLine)$([Environment]::NewLine)Unsigned candidate.")
    }
    if ($gpu.Count -eq 3) {
        $guide += @'

Intel UHD clock and power (existing supported Intel driver):
  .\ui\Nexalyt.exe --overview-live --intel-uhd-sensors
Intel UHD plus optional i5-13500HX Advanced CPU Sensors on the qualified laptop:
  .\ui\Nexalyt.exe --overview-live --intel-cpu-sensors --intel-uhd-sensors
Advanced CPU uses the separately provisioned helper and asks for Windows UAC.
The helper and PawnIO are external to this portable package.
'@
    }
    if ($GamingSourceDirectory) {
        $guide = $guide.Replace('lists all fourteen artifact digests.', "lists all $($entries.Count) artifact digests.")
        $guide += [Environment]::NewLine + 'Gaming Lab includes Intel PresentMon 2.6.0 and its notices in ui/gaming. The normal account must have permission to start a performance trace. Capture accepts 10–3600 seconds and retains bounded results in RAM.'
        if ($gamingFiles.Name -contains 'Nexalyt.GamingEtwRelay.exe') {
            $guide += [Environment]::NewLine + 'Optional UAC requires the package protected under Program Files\Nexalyt. The portable copy never elevates. Install only through a trusted deployment.'
        }
    }
    foreach ($item in @(@{ Name = 'package-review.json'; Text = $review }, @{ Name = 'README.txt'; Text = "Nexalyt $version" + [Environment]::NewLine + $guide })) {
        $destination = Assert-NexalytWritePath -Root $root -Path (Join-Path $target $item.Name)
        $stream = [IO.File]::Open($destination, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        try { $bytes = [Text.UTF8Encoding]::new($false).GetBytes($item.Text + "`n"); $stream.Write($bytes) } finally { $stream.Dispose() }
    }
    Write-Output "Nexalyt package verified:$($entries.Count) artifacts,source $revision. $activation"
} finally { foreach ($stream in $held) { $stream.Dispose() } }
