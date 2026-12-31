#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$DotNetRoot = 'C:\Program Files\dotnet',
    [Parameter(Mandatory)][string]$GamingSourceDirectory,
    [Parameter(Mandatory)][string]$PawnIOInstaller,
    [Parameter(Mandatory)][string]$PawnIOModulesDirectory,
    [string]$Compiler = 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe',
    [switch]$OwnedTrial
)
. (Join-Path $PSScriptRoot 'Common.ps1')
$root = Get-NexalytRoot
$output = Assert-NexalytWritePath -Root $root -Path ([IO.Path]::GetFullPath($OutputDirectory, $root))
if (!$output.StartsWith((Join-Path $root 'artifacts') + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $output)) { throw 'New artifact directory required; nothing is overwritten.' }
$revision = & git -C $root rev-parse HEAD
if ($LASTEXITCODE -ne 0) { throw 'Source revision unavailable.' }
if (!$OwnedTrial -and (& git -C $root status --porcelain)) { throw 'Checkpoint source before building the distributable candidate; working tree must be clean.' }
[xml]$props = Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props') -Raw
$version = [string]$props.Project.PropertyGroup.InformationalVersion
$fileVersion = [string]$props.Project.PropertyGroup.FileVersion
if ($version -notmatch '^1\.\d+\.\d+(-rc\.\d+)?$') { throw 'Explicit product version required.' }
if (!(Test-Path -LiteralPath $Compiler -PathType Leaf)) { throw 'Install the official Inno Setup compiler separately; packaging never installs tooling.' }
$runtimeVersion = '10.0.15'
$payload = Join-Path $output 'payload'
$publish = Join-Path $output 'publish'
[void][IO.Directory]::CreateDirectory($payload)
function Copy-RegularFile([string]$Source, [string]$Destination) {
    $item = Get-Item -LiteralPath $Source -ErrorAction Stop
    if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Linked or invalid packaging input: $Source" }
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Destination))
    $inputFile = [IO.File]::Open($Source, 'Open', 'Read', 'Read')
    try {
        $targetFile = [IO.File]::Open($Destination, 'CreateNew', 'Write', 'None')
        try { $inputFile.CopyTo($targetFile); $targetFile.Flush($true) } finally { $targetFile.Dispose() }
    } finally { $inputFile.Dispose() }
}
# Publish apphosts that search ONLY ../runtime. The worker directory remains the exact
# seven-file catalog; no shared global runtime dependency or new native source is needed.
Invoke-NexalytEnvironment {
    Invoke-NexalytDotnet -Arguments @('publish','src/Nexalyt.SensorHost/Nexalyt.SensorHost.csproj','-c','Release','--no-restore','--disable-build-servers','--self-contained','false','-p:AppHostDotNetSearch=AppRelative','-p:AppHostRelativeDotNet=../runtime','-p:DebugType=None','-o',(Join-Path $publish 'sensors'))
    Invoke-NexalytDotnet -Arguments @('publish','src/Nexalyt.CollectorHost/Nexalyt.CollectorHost.csproj','-c','Release','--no-restore','--disable-build-servers','--self-contained','false','-p:AppHostDotNetSearch=AppRelative','-p:AppHostRelativeDotNet=../runtime','-o',(Join-Path $publish 'collector'))
    Invoke-NexalytDotnet -Arguments @('publish','src/Nexalyt.LatencyHost/Nexalyt.LatencyHost.csproj','-c','Release','--no-restore','--disable-build-servers','--self-contained','false','-p:AppHostDotNetSearch=AppRelative','-p:AppHostRelativeDotNet=../runtime','-p:DebugType=None','-o',(Join-Path $publish 'latency'))
    $uiArgs = @('publish','src/Nexalyt.Desktop/Nexalyt.Desktop.csproj','-c','Release','--no-restore','--disable-build-servers','--self-contained','false','-p:AppHostDotNetSearch=AppRelative','-p:AppHostRelativeDotNet=../runtime','-p:NexalytProductBuild=true',('-p:NexalytSensorDirectory=' + (Join-Path $publish 'sensors')),('-p:_NexalytCollectorDir=' + (Join-Path $publish 'collector')), '-o',(Join-Path $publish 'ui'))
    Invoke-NexalytDotnet -Arguments $uiArgs
}
$sensorFiles = @(Get-ChildItem -LiteralPath (Join-Path $publish 'sensors') -File)
if ($sensorFiles.Count -gt 32 -or (Get-ChildItem -LiteralPath (Join-Path $publish 'sensors') -Directory)) { throw 'Unexpected sensor payload layout.' }
foreach ($file in $sensorFiles) {
    if ($file.Extension -notin @('.dll','.exe','.json') -or $file.Length -gt 16MB) { throw 'Unexpected sensor payload input.' }
    Copy-RegularFile $file.FullName (Join-Path $payload ('sensors/' + $file.Name))
}
$pawn = [IO.Path]::GetFullPath($PawnIOInstaller, $root)
$pawnSignature = Get-AuthenticodeSignature -LiteralPath $pawn
if ((Get-FileHash -LiteralPath $pawn).Hash -cne '1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032' -or
    $pawnSignature.Status -ne 'Valid' -or $pawnSignature.SignerCertificate.GetNameInfo([Security.Cryptography.X509Certificates.X509NameType]::SimpleName,$false) -cne 'namazso.eu') { throw 'Official PawnIO installer verification failed.' }
Copy-RegularFile $pawn (Join-Path $payload 'prerequisites/PawnIO_setup.exe')
# Official, unchanged module. No driver execution, third-party DLL, compiler or trial files.
# Extract only a fixed data/source list from the two reviewed release inputs.
function Copy-PawnEntry([string]$Archive, [string]$Digest, [string]$Prefix, [hashtable]$Entries) {
    $archivePath = Join-Path $PawnIOModulesDirectory $Archive
    $item = Get-Item -LiteralPath $archivePath
    if ($item.Length -gt 2MB -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Invalid module archive.' }
    $stream = [IO.File]::OpenRead($item.FullName)
    try {
        if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) -cne $Digest) { throw "Unreviewed PawnIO input: $Archive" }
        $stream.Position = 0
        $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Read, $true)
        try {
            foreach ($key in $Entries.Keys) {
                $part = $zip.GetEntry($Prefix + $key)
                if (!$part -or $part.Length -lt 1 -or $part.Length -gt 1MB) { throw "Missing or invalid PawnIO input: $key" }
                $target = Join-Path $payload $Entries[$key]
                [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
                [IO.Compression.ZipFileExtensions]::ExtractToFile($part, $target, $false)
            }
        } finally { $zip.Dispose() }
    } finally { $stream.Dispose() }
}
Copy-PawnEntry 'release.zip' '09698897CE19B92F1043A2E322CFCF0B1FE823E0B576971B178A65244FB0AF9D' '' @{
    'IntelPCHThermal.bin' = 'prerequisites/IntelPCHThermal.bin'
}
if ((Get-FileHash (Join-Path $payload 'prerequisites/IntelPCHThermal.bin')).Hash -cne '478500AE78AEBEF3AE7A0B5FE4848D2D5737E8F7C5D51200C284A61C21D7865D') { throw 'Unexpected PCH module.' }
$sourceFiles = @{ '.github/workflows/ci.yml' = 'notices/PawnIO.Modules/build/ci.yml' }
foreach ($entry in 'COPYING','IntelPCHThermal.p','include/core.inc','include/extra.inc','include/native.inc','include/ntstatus.inc','include/pawnio.inc','include/registry.inc','include/util.inc') {
    $sourceFiles[$entry] = "notices/PawnIO.Modules/$entry"
}
Copy-PawnEntry 'upstream.zip' '2AB927E3B99291A31BD10705C003B45D27683749A5F843E0F400E01DD581E442' 'PawnIO.Modules-40a95f0c812b09f78e05b2d5aa4614cbcef67b0a/' $sourceFiles
$core = @('Nexalyt.Domain.dll','Nexalyt.Contracts.dll','Nexalyt.Modules.Telemetry.dll')
foreach ($role in @('ui','collector')) {
    $stem = if ($role -eq 'ui') { 'Nexalyt' } else { 'Nexalyt.CollectorHost' }
    foreach ($name in (@('.exe','.dll','.deps.json','.runtimeconfig.json') | ForEach-Object { $stem + $_ }) + $core) {
        Copy-RegularFile (Join-Path $publish "$role/$name") (Join-Path $payload "$role/$name")
    }
    $runtime = Get-Content (Join-Path $payload "$role/$stem.runtimeconfig.json") -Raw | ConvertFrom-Json
    if ($runtime.runtimeOptions.rollForward -ne 'Disable') { throw 'Pinned runtime policy changed.' }
    if ($role -eq 'ui' -and $runtime.runtimeOptions.configProperties.'System.Runtime.TieredCompilation' -cne $false) {
        throw 'UI startup compilation policy missing; do not package a build with unqualified background tier promotion.'
    }
}
# Fixed managed ETW reader payload. No KernelTraceControl/msdia native binaries,
# symbol downloaders, relogger COM interop, scripts or arbitrary auxiliary files.
$latencyNames = @('Nexalyt.LatencyHost.exe','Nexalyt.LatencyHost.dll','Nexalyt.LatencyHost.deps.json','Nexalyt.LatencyHost.runtimeconfig.json',
    'Nexalyt.Contracts.dll','Nexalyt.Domain.dll','Microsoft.Diagnostics.Tracing.TraceEvent.dll','Microsoft.Diagnostics.FastSerialization.dll',
    'Microsoft.Diagnostics.NETCore.Client.dll','Microsoft.Extensions.DependencyInjection.Abstractions.dll','Microsoft.Extensions.Logging.Abstractions.dll')
foreach ($name in $latencyNames) { Copy-RegularFile (Join-Path $publish "latency/$name") (Join-Path $payload "latency/$name") }
$latencyRuntime = Get-Content (Join-Path $payload 'latency/Nexalyt.LatencyHost.runtimeconfig.json') -Raw | ConvertFrom-Json
if ($latencyRuntime.runtimeOptions.rollForward -ne 'Disable') { throw 'Latency runtime must remain pinned.' }
# Full pinned WinUtil payload and its MIT notice travel together.
foreach ($name in @('winutil.nexalyt.ps1','LICENSE')) {
    Copy-RegularFile (Join-Path $publish "ui/ThirdParty/WinUtil/$name") (Join-Path $payload "ui/ThirdParty/WinUtil/$name")
}
if ((Get-FileHash (Join-Path $payload 'ui/ThirdParty/WinUtil/winutil.nexalyt.ps1')).Hash -cne '015D0625D25F7E1984A44D4F730CD9467EDE11723152C469F3CC4B7B7942DCC8') { throw 'WinUtil distribution changed.' }
$desktopAssembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Join-Path $payload 'ui/Nexalyt.dll')))
$catalog = [IO.StreamReader]::new($desktopAssembly.GetManifestResourceStream('Nexalyt.ProductCollector.sha256'))
try {
    $catalogCount = 0
    while ($null -ne ($line = $catalog.ReadLine())) {
        $pair = $line.Split('|'); if ($pair.Count -ne 2 -or $pair[0] -notmatch '^Nexalyt[.A-Za-z]+$' -or (Get-FileHash (Join-Path $payload ('collector/' + $pair[0]))).Hash -cne $pair[1]) { throw 'Published collector/catalog mismatch.' }
        $catalogCount++
    }
    if ($catalogCount -ne 7) { throw 'Incomplete published collector catalog.' }
} finally { $catalog.Dispose() }
# Ship one private shared runtime, copied from the explicitly selected Microsoft installation.
# SDK, ASP.NET, test tooling, user config and OS/NVIDIA DLLs are not included.
foreach ($file in @('dotnet.exe','LICENSE.txt','ThirdPartyNotices.txt')) { Copy-RegularFile (Join-Path $DotNetRoot $file) (Join-Path $payload "runtime/$file") }
foreach ($role in @("host/fxr/$runtimeVersion", "shared/Microsoft.NETCore.App/$runtimeVersion", "shared/Microsoft.WindowsDesktop.App/$runtimeVersion")) {
    $source = Join-Path $DotNetRoot $role
    if ((Get-Item -LiteralPath $source).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked runtime source rejected.' }
    foreach ($directory in Get-ChildItem -LiteralPath $source -Directory -Recurse) { if ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked runtime directory rejected.' } }
    foreach ($file in Get-ChildItem -LiteralPath $source -File -Recurse) { Copy-RegularFile $file.FullName (Join-Path $payload ("runtime/$role/" + [IO.Path]::GetRelativePath($source, $file.FullName))) }
}
foreach ($native in @('dotnet.exe',"host/fxr/$runtimeVersion/hostfxr.dll","shared/Microsoft.NETCore.App/$runtimeVersion/coreclr.dll")) {
    if ((Get-AuthenticodeSignature -LiteralPath (Join-Path $payload "runtime/$native")).Status -ne 'Valid') { throw 'Microsoft runtime signature verification failed.' }
}
$gaming = @{
    'PresentMon-2.6.0-x64.exe' = 'B2A706BC6AD475749E3B7E3409263AA1E6906D45BDCF993F6DBC0F660188F1AF'
    'Nexalyt.GamingEtwRelay.exe' = '06BDFD363CB924A3206DD2CE21B00CD20201DB9EEAFE168BCA0CD5AAD46C9863'
    'LICENSE.txt' = '4C949341B1893C8C6AD82F7FB4EEDF622CD1FD9C22A9AF8F19B2DAC19D1947B6'
    'THIRD_PARTY.txt' = 'E039937F1A2FC2EB8F24A25B4229551A5A8056026D2DA878507E20269EB56267'
}
foreach ($name in $gaming.Keys) {
    $source = Join-Path $GamingSourceDirectory $name
    if ((Get-FileHash -LiteralPath $source).Hash -cne $gaming[$name]) { throw "Unreviewed capture input: $name" }
    Copy-RegularFile $source (Join-Path $payload "ui/gaming/$name")
}
foreach ($name in @('THIRD-PARTY-NOTICES.md','installer/TERMS.txt','installer/INSTALL-NOTES.txt','installer/SENSOR-NOTICES.md')) { Copy-RegularFile (Join-Path $root $name) (Join-Path $payload ('notices/' + [IO.Path]::GetFileName($name))) }
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$refs=@('mscorlib','System','System.Core','System.Web.Extensions','System.Windows.Forms')|ForEach-Object {"/reference:$fx\$_.dll"}
$compile=@('/nologo','/target:winexe','/platform:x64','/deterministic','/optimize+','/warnaserror+','/nostdlib+','/utf8output','/codepage:65001') + $refs
$roslyn = Join-Path $DotNetRoot 'sdk/10.0.404/Roslyn/bincore/csc.dll'
$updateDir = Join-Path $payload "updates/$fileVersion"
[void][IO.Directory]::CreateDirectory($updateDir)
if ($OwnedTrial) { $compile += '/define:OWNED' }
& (Join-Path $DotNetRoot 'dotnet.exe') $roslyn @compile ("/out:" + (Join-Path $updateDir 'Nexalyt.Update.exe')) (Join-Path $root 'installer/UpdateHost.cs') (Join-Path $root 'installer/UpdateTicket.cs')
if ($LASTEXITCODE -ne 0) { throw 'Update host compilation failed.' }
$entries = @(Get-ChildItem -LiteralPath $payload -Recurse -File | Sort-Object FullName | ForEach-Object {
    [ordered]@{ Path = [IO.Path]::GetRelativePath($payload,$_.FullName).Replace('\','/'); Bytes=$_.Length; SHA256=(Get-FileHash -LiteralPath $_.FullName).Hash }
})
foreach ($entry in $entries) { if ($entry.Path -match '(?i)\.(pdb|cs|cpp|pfx|key|nxlrec|nxbench|bak)$|(^|/)\.git|testhost') { throw 'Nonproduct input in binary payload.' } }
$contact = Get-Content (Join-Path $root 'src/Nexalyt.Desktop/Distribution.json') -Raw | ConvertFrom-Json
$manifest = [ordered]@{ Schema=1; Version=$version; SourceCommit=$revision; DirtySource=[bool](& git -C $root status --porcelain); Runtime=$runtimeVersion; Unsigned=$true; OwnedTrial=[bool]$OwnedTrial; Publisher=$contact.Publisher; ReleaseRepository=$contact.Repository; Files=$entries }
[IO.File]::WriteAllText((Join-Path $payload 'package-manifest.json'), ($manifest | ConvertTo-Json -Depth 8) + "`n")
$compilerArgs = @('/Qp',"/DPayload=$payload",('/DOutput=' + (Join-Path $output 'installer')),"/DProductVersion=$version","/DFileVersion=$fileVersion")
if ($OwnedTrial) { $compilerArgs += '/DOwnedTrial' }
& $Compiler @compilerArgs (Join-Path $root 'installer/Nexalyt.iss')
if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }
$setup = Join-Path $output "installer/Nexalyt-$version-win-x64-setup.exe"
[IO.File]::WriteAllText((Join-Path $output 'SHA256SUMS.txt'), ((Get-FileHash -LiteralPath $setup).Hash + '  ' + [IO.Path]::GetFileName($setup) + "`n"))
Write-Output "Created unsigned product installer: $setup"
