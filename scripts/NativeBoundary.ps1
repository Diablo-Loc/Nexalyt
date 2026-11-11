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
        if ($processHash -cne '07439470490EEEAF4C67CEFC2BFB39BA35981D2FB6108F95EF15B0709C28C410') {
            throw 'Collector lifecycle source drift: review ADR0015, owned-child authority, tests and exact hash before changing this pin.'
        }
    } elseif ($Content -match 'Process\.Start|\.Kill\s*\(') {
        throw "Forbidden system/dependency access: $RelativePath"
    }
    $workerBoundary = 'src/Nexalyt.Modules.Telemetry/CollectorWorker.cs'
    if ($RelativePath -ceq $workerBoundary) {
        $workerCanonical = $Content.Replace("`r`n", "`n")
        $workerHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($workerCanonical)))
        if ($workerHash -cne '55D07623668366B24EB17F9C44BBB4A7ECD1159D15375B97A4BF3489C966BF48') {
            throw 'Collector worker source drift: review ADR0015, child-only termination, tests and exact hash before changing this pin.'
        }
    } elseif ($Content -match '\bEnvironment\.(Exit|FailFast)\s*\(') {
        throw "Worker-only termination outside child boundary: $RelativePath"
    }
    if ($RelativePath -clike 'src/Nexalyt.Desktop/*' -and $Content -match '\bCollectorWorker\b') {
        throw "Worker execution/reference in Desktop is forbidden: $RelativePath"
    }
    # ADR0015 permits dormant finite profile composition in this child, NOT runtime activation consent.
    $hostBoundary = 'src/Nexalyt.CollectorHost/Program.cs'
    if ($RelativePath -ceq $hostBoundary) {
        $hostCanonical = $Content.Replace("`r`n", "`n")
        $hostHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($hostCanonical)))
        if ($hostHash -cne 'D4A28F284EC13A751208485774193F38A171C9DB36188A426F5233DC7018E117') {
            throw 'Collector host source drift: review ADR0015, static composition and startup/security tests before changing this pin.'
        }
    }
    # Owner2026-11-11: exactly9 dormant PDH imports,code/fixture ONLY. No registration/invocation.
    $pdhBoundary = 'src/Nexalyt.Modules.Telemetry/WindowsPdhApi.cs'
    if ($RelativePath -ceq $pdhBoundary) {
        $pdhCanonical = $Content.Replace("`r`n", "`n")
        $pdhHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($pdhCanonical)))
        if ($pdhHash -cne '99647A3B8431321E230A1289AD0FEFA03720DA0AD920663F4FB05C25B13804A8') {
            throw 'PDH binding source drift: review ADR0011,9 approved imports,ABI/fixtures and exact hash before changing this pin.'
        }
        return
    }
    if ($Content -match '\bWindowsPdhApi\b') { throw "PDH activation outside dormant binding is forbidden: $RelativePath" }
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
