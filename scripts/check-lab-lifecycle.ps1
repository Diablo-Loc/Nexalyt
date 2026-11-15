#requires -Version 7.2
[CmdletBinding()]
param([Parameter(Mandatory)][string]$EvidenceDirectory)
. (Join-Path $PSScriptRoot 'Common.ps1')
$root = Get-NexalytRoot
$directory = Assert-NexalytWritePath -Root $root -Path ([IO.Path]::GetFullPath($EvidenceDirectory, $root))
if (-not $directory.StartsWith((Join-Path $root 'artifacts') + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'LabEvidenceOutsideArtifacts' }
function Read-LifecycleReceipt([string]$name) {
    $path = Assert-NexalytWritePath -Root $root -Path (Join-Path $directory $name)
    if (-not [IO.File]::Exists($path)) { throw 'LabReceiptMissing' }
    $stream = [IO.FileStream]::new($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try {
        if ($stream.Length -lt 2 -or $stream.Length -gt 65536) { throw 'LabReceiptSizeInvalid' }
        $bytes = [byte[]]::new([int]$stream.Length)
        $offset = 0
        while ($offset -lt $bytes.Length) {
            $read = $stream.Read($bytes, $offset, $bytes.Length - $offset)
            if ($read -eq 0) { throw 'LabReceiptShortRead' }
            $offset += $read
        }
    } finally { $stream.Dispose() }
    $options = [Text.Json.JsonDocumentOptions]::new(); $options.MaxDepth = 16
    try { $document = [Text.Json.JsonDocument]::Parse([ReadOnlyMemory[byte]]::new($bytes), $options) }
    catch { throw 'LabReceiptInvalidJson' }
    try {
        if ($document.RootElement.ValueKind -ne [Text.Json.JsonValueKind]::Object) { throw 'LabReceiptTypeInvalid' }
        $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        foreach ($property in $document.RootElement.EnumerateObject()) {
            if (-not $names.Add($property.Name)) { throw 'LabReceiptDuplicateField' }
        }
        return $document.RootElement.Clone()
    } finally { $document.Dispose() }
}
function Read-LifecycleBoolean([Text.Json.JsonElement]$receipt, [string]$name) {
    $value = [Text.Json.JsonElement]::new()
    if (-not $receipt.TryGetProperty($name, [ref]$value) -or $value.ValueKind -notin @([Text.Json.JsonValueKind]::True, [Text.Json.JsonValueKind]::False)) { throw 'LabReceiptTypeInvalid' }
    return $value.GetBoolean()
}
$owned = Read-LifecycleReceipt 'attempt-01-actual-owned-ui.json'
$exit = Read-LifecycleReceipt 'attempt-01-actual-owned-ui-exit.json'
$post = Read-LifecycleReceipt 'attempt-01-actual-postflight.json'
# JSON strings stay strings: PowerShell date conversion must not reinterpret UTC evidence.
$utcText = $owned.GetProperty('StartedUtc').GetString()
try {
    $startedUtc = [DateTimeOffset]::ParseExact($utcText, "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", [Globalization.CultureInfo]::InvariantCulture,
        ([Globalization.DateTimeStyles]::AssumeUniversal -bor [Globalization.DateTimeStyles]::AdjustToUniversal))
} catch { throw 'LabTimestampInvalid' }
$code = $owned.GetProperty('Code').GetString()
if ($code -cnotmatch '^[0-9a-f]{40}$' -or $exit.GetProperty('Code').GetString() -cne $code) { throw 'LabSourceMismatch' }
if (-not (Read-LifecycleBoolean $owned 'OwnedKernelHandleRetained')) { throw 'LabUiOwnershipUnconfirmed' }
if ((Read-LifecycleBoolean $exit 'UiKilled') -or (Read-LifecycleBoolean $post 'UiKilled')) { throw 'LabUiForcedExit' }
if (-not (Read-LifecycleBoolean $exit 'KernelExitConfirmed') -or -not (Read-LifecycleBoolean $post 'UiKernelExitConfirmed')) { throw 'LabUiKernelExitUnconfirmed' }
$exitCode = $exit.GetProperty('ExitCode')
if ($exitCode.ValueKind -ne [Text.Json.JsonValueKind]::Number -or $exitCode.GetInt32() -ne 0) { throw 'LabUiExitFailed' }
if (Read-LifecycleBoolean $post 'ActiveManifestExists') { throw 'LabActivationStillPresent' }
if ($post.GetProperty('ArtifactsVerified').GetInt32() -ne 14 -or (Read-LifecycleBoolean $post 'AclChanged')) { throw 'LabPostflightInvalid' }
[pscustomobject]@{
    Source = $code
    UiStartedUtc = $startedUtc.ToString('o', [Globalization.CultureInfo]::InvariantCulture)
    WrapperLifecycleVerified = $true
    WorkerEvidenceRequiredSeparately = $true
    HardwareQualified = $false
    Phase01Accepted = $false
    Meaning = 'Only owned UI exit and declared postflight; not worker, accuracy, performance, safety or product acceptance.'
}
