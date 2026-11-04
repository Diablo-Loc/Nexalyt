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
        if ($processHash -cne 'ADE3F476323D2A24B3EB0B1628E7D0E409A311B733B470AAF40635BAA090C644') {
            throw 'Collector lifecycle source drift: review ADR0015, owned-child authority, tests and exact hash before changing this pin.'
        }
    } elseif ($Content -match 'Process\.Start|\.Kill\s*\(') {
        throw "Forbidden system/dependency access: $RelativePath"
    }
    $workerBoundary = 'src/Nexalyt.Modules.Telemetry/CollectorWorker.cs'
    if ($RelativePath -ceq $workerBoundary) {
        $workerCanonical = $Content.Replace("`r`n", "`n")
        $workerHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($workerCanonical)))
        if ($workerHash -cne 'F66F39635C76D826E20FC5C1D4263EC9EA2CC737CA4161E0F039F85D1CD0CB01') {
            throw 'Collector worker source drift: review ADR0015, child-only termination, tests and exact hash before changing this pin.'
        }
    } elseif ($Content -match '\bEnvironment\.(Exit|FailFast)\s*\(') {
        throw "Worker-only termination outside child boundary: $RelativePath"
    }
    if ($RelativePath -clike 'src/Nexalyt.Desktop/*' -and $Content -match '\bCollectorWorker\b') {
        throw "Worker execution/reference in Desktop is forbidden: $RelativePath"
    }
    # ADR0015/01C8 permits compile-only static CPU/RAM composition in this child, NOT Desktop activation.
    $hostBoundary = 'src/Nexalyt.CollectorHost/Program.cs'
    if ($RelativePath -ceq $hostBoundary) {
        $hostCanonical = $Content.Replace("`r`n", "`n")
        $hostHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($hostCanonical)))
        if ($hostHash -cne '07287C9CF7C36A6C9BD303AB9F8020817263832EB4BB5E54B8A9791E4DDDC409') {
            throw 'Collector host source drift: review ADR0015, static composition and startup/security tests before changing this pin.'
        }
    }
    # Owner2026-11-04 approved ONE additional compile-only display enumeration binding; no execution authority.
    $gpuBoundary = 'src/Nexalyt.Modules.Telemetry/WindowsDisplayAdapterReader.cs'
    $boundary = 'src/Nexalyt.Modules.Telemetry/WindowsSystemReader.cs'
    if ($RelativePath -ceq $gpuBoundary) {
        $gpuCanonical = $Content.Replace("`r`n", "`n")
        $gpuHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($gpuCanonical)))
        if ($gpuHash -cne 'AF5403AD7821EA37B800226B956486DB9EABEC765714E0197EEAED4189E2B364') {
            throw 'GPU binding source drift: review ADR0011, approved single import, ABI/fixture tests and exact hash before changing this pin.'
        }
    } elseif ($RelativePath -ceq $boundary) {
        # Canonical LF text hash is stable across checkouts; source archive still hashes exact bytes.
        $canonical = $Content.Replace("`r`n", "`n")
        $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($canonical)))
        if ($hash -cne '984B5169FDAB710F6729A4EFFBE73958EDE7A2DC55F634CBC4C27BB338E3E803') {
            throw 'Native boundary source drift: review ADR0011, signatures, tests and exact hash before changing this pin.'
        }
    } elseif ($Content -match '\bDllImport\b|\bLibraryImport\b|\bNativeLibrary\b|GetDelegateForFunctionPointer|GetFunctionPointer|UnmanagedCallersOnly|delegate\s*\*|\bextern\b|\bunsafe\b' -or
        ($RelativePath -cne $hostBoundary -and $Content -match '\bWindowsSystemReader\b|\bWindowsDisplayAdapterReader\b')) {
        throw "Native access/activation outside compile-only boundary: $RelativePath"
    }
}
