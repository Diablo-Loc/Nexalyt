#requires -Version 7.2
# Offline release step. Never upload from this script or export the signing key.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$OutputDirectory, [Parameter(Mandatory)][string]$ExpectedSetupSHA256)
. (Join-Path $PSScriptRoot 'Common.ps1')
$root = Get-NexalytRoot
$dir = Assert-NexalytWritePath $root ([IO.Path]::GetFullPath($OutputDirectory, $root))
if (!$dir.StartsWith((Join-Path $root 'artifacts') + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Private build output required.' }
$manifest = Assert-NexalytWritePath $root (Join-Path $dir 'payload/package-manifest.json')
$data = Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json
$version = $data.Version
if ($version -cnotmatch '^1\.[0-9]{1,5}\.[0-9]{1,5}$' -or $data.DirtySource -or $data.OwnedTrial -or
    $data.ReleaseRepository -cne 'Diablo-Loc/Nexalyt-Releases' -or $data.SourceCommit -cne (& git -C $root rev-parse HEAD) -or
    (& git -C $root status --porcelain)) { throw 'Only a clean, reviewed stable release at HEAD can be signed.' }
$setup = Assert-NexalytWritePath $root (Join-Path $dir "installer/Nexalyt-$version-win-x64-setup.exe")
$hash = (Get-FileHash -LiteralPath $setup).Hash
$size = (Get-Item -LiteralPath $setup).Length
if ($hash -ne $ExpectedSetupSHA256 -or $size -gt 256MB -or $size -lt 1MB) { throw 'Check installer digest and size before signing.' }
$body = [Text.Encoding]::ASCII.GetBytes("Nexalyt-win-x64-stable-v1|$version|$hash|$((Get-FileHash -LiteralPath $manifest).Hash)|$size")
$key = [Security.Cryptography.CngKey]::Open('Nexalyt.Update.Stable.RSA.1')
try {
    $rsa = [Security.Cryptography.RSACng]::new($key)
    try {
        $modulus = [Convert]::ToBase64String($rsa.ExportParameters($false).Modulus)
        if (!(Get-Content (Join-Path $root 'installer/UpdateTicket.cs') -Raw).Contains('PublicModulus = "' + $modulus + '";')) { throw 'Signing key mismatch.' }
        $sig = $rsa.SignData($body, [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pkcs1)
        if (!$rsa.VerifyData($body, $sig, [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pkcs1)) { throw 'Signature verification failed.' }
    } finally { $rsa.Dispose() }
} finally { $key.Dispose() }
$file = [IO.File]::Open((Join-Path $dir 'Nexalyt.update'), 'CreateNew', 'Write', 'None')
try { $file.Write([Text.Encoding]::ASCII.GetBytes([Convert]::ToBase64String($body) + '.' + [Convert]::ToBase64String($sig))) }
finally { $file.Dispose() }
