#requires -Version 7.2
# Compile-only exception, ADR0011; a matching hash is not human approval or runtime authority.
function Assert-NexalytNativeSource {
    param([Parameter(Mandatory)][string]$RelativePath, [Parameter(Mandatory)][string]$Content)
    if ($Content -match 'Microsoft\.Win32\.Registry|HttpClient|LibreHardwareMonitor|PresentMon|ManagementObject') {
        throw "Forbidden system/dependency access: $RelativePath"
    }
    # ADR0015: owner-approved owned-child lifecycle ONLY; not a native activation exception.
    $processBoundary = 'src/Nexalyt.Modules.Telemetry/IsolatedObservationProvider.cs'
    if ($RelativePath -ceq $processBoundary) {
        $processCanonical = $Content.Replace("`r`n", "`n")
        $processHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($processCanonical)))
        if ($processHash -cne '2C454FF6A2DCF3159E824230BAF0DB1AF5629A476B68D251D9FEC028D1A57D83') {
            throw 'Collector lifecycle source drift: review ADR0015, owned-child authority, tests and exact hash before changing this pin.'
        }
    } elseif ($Content -match 'Process\.Start|\.Kill\s*\(') {
        throw "Forbidden system/dependency access: $RelativePath"
    }
    $workerBoundary = 'src/Nexalyt.Modules.Telemetry/CollectorWorker.cs'
    if ($RelativePath -ceq $workerBoundary) {
        $workerCanonical = $Content.Replace("`r`n", "`n")
        $workerHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($workerCanonical)))
        if ($workerHash -cne '1A021B3914875037F86A13D3E70EBBE145EB079118345D4AB19D48A1EE3558F9') {
            throw 'Collector worker source drift: review ADR0015, child-only termination, tests and exact hash before changing this pin.'
        }
    } elseif ($Content -match '\bEnvironment\.(Exit|FailFast)\s*\(') {
        throw "Worker-only termination outside child boundary: $RelativePath"
    }
    if ($RelativePath -clike 'src/Nexalyt.Desktop/*' -and $Content -match '\bCollectorWorker\b') {
        throw "Worker execution/reference in Desktop is forbidden: $RelativePath"
    }
    $boundary = 'src/Nexalyt.Modules.Telemetry/WindowsSystemReader.cs'
    if ($RelativePath -ceq $boundary) {
        # Canonical LF text hash is stable across checkouts; source archive still hashes exact bytes.
        $canonical = $Content.Replace("`r`n", "`n")
        $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($canonical)))
        if ($hash -cne 'B3F9EB416B3EDE9BC448CD9C9E38509BC26AA86222E7BD3EF3A01F7593383760') {
            throw 'Native boundary source drift: review ADR0011, signatures, tests and exact hash before changing this pin.'
        }
    } elseif ($Content -match '\bDllImport\b|\bLibraryImport\b|\bNativeLibrary\b|GetDelegateForFunctionPointer|GetFunctionPointer|UnmanagedCallersOnly|delegate\s*\*|\bextern\b|\bunsafe\b|\bWindowsSystemReader\b') {
        throw "Native access/activation outside compile-only boundary: $RelativePath"
    }
}
