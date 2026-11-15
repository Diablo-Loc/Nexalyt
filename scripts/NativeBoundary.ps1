#requires -Version 7.2
# Compile-only exception, ADR0011; a matching hash is not human approval or runtime authority.
function Assert-NexalytNativeSource {
    param([Parameter(Mandatory)][string]$RelativePath, [Parameter(Mandatory)][string]$Content)
    if ($Content -match 'Microsoft\.Win32\.Registry|HttpClient|LibreHardwareMonitor|PresentMon|ManagementObject') {
        throw "Forbidden system/dependency access: $RelativePath"
    }
    # Owner15Nov call_93219df9:expanded CODE/FIXTURE storage boundary only;not actual activation authority.
    $recordingSources = @{
        'src/Nexalyt.Modules.Telemetry/WindowsRecordingFileApi.cs' = '9FD9C7E97E3A05510B82F09D0B140096AAAC2FC858C755C2F36BC0289294DC53'
        'src/Nexalyt.Modules.Telemetry/RecordingFileBoundary.cs' = 'E1FFD5096A1070D1E1815FB9C85228E34A18D0E3859E95B54540486D7FB85EB5'
        'src/Nexalyt.Modules.Telemetry/RecordingArchive.cs' = '99BAF6F6123F21B0FA43E1A59DA751C4AEAC2F32F239E12DB54C288274F73CDB'
        'src/Nexalyt.Modules.Telemetry/RecordingWriter.cs' = 'A9DB55B8C1BEFE4B3C8474D01FE439AC7CEDCABDFE3530B5E6DED59092725470'
        'src/Nexalyt.Modules.Telemetry/RecordingStoreBackend.cs' = 'A6AEF4868B8B191986FA44230D1DFEF45EF5E1F937AEB443E5EEECD918C07C64'
        'src/Nexalyt.Modules.Telemetry/RecordingProcess.cs' = '1FED22D2EA457C41DE91820961C41F7E1025B84696EE444CB4E2F354F4618652'
        'src/Nexalyt.Modules.Telemetry/RecordingStore.cs' = '257E53EB8C3E3271B4C2171A196A6CF3B6B54321162974BFB357819420DB2F8C'
        'src/Nexalyt.Modules.Telemetry/RecordingWorker.cs' = '4F3A0885CFC7F09C6EE50C7A15ADA8A55025A70331234297F6E8C5BC5C21949A'
    }
    if ($recordingSources.Keys -ccontains $RelativePath) {
        $canonicalRecording = $Content.Replace("`r`n", "`n")
        $hashRecording = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($canonicalRecording)))
        if ($hashRecording -cne $recordingSources[$RelativePath]) { throw 'Recording file boundary source drift: review scoped authority, ABI, identity/security and exact hash.' }
        if ($RelativePath -ceq 'src/Nexalyt.Modules.Telemetry/WindowsRecordingFileApi.cs') { return }
    } elseif ($RelativePath -cne 'src/Nexalyt.CollectorHost/Program.cs' -and $Content -match '\bWindowsRecordingFileApi\b|\bRecordingFileBoundary\b|\bRecordingArchive\b|\bHandleRecordingArchiveIo\b|\bRecordingWriter\b|\bRecordingStoreBackend\b|\bRecordingProcess\b|\bRecordingWorker\b') {
        throw "Recording file activation outside approved dormant boundary is forbidden: $RelativePath"
    }
    # ADR0015: owner-approved owned-child lifecycle ONLY; not a native activation exception.
    $processBoundary = 'src/Nexalyt.Modules.Telemetry/IsolatedObservationProvider.cs'
    if ($RelativePath -ceq $processBoundary) {
        $processCanonical = $Content.Replace("`r`n", "`n")
        $processHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($processCanonical)))
        if ($processHash -cne 'F7C4BFB43A1D54BABFB44BEA36E9BB8B51BBF9F4EAEA1D8A5593B9FAC974D141') {
            throw 'Collector lifecycle source drift: review ADR0015, owned-child authority, tests and exact hash before changing this pin.'
        }
    } elseif ($RelativePath -cne 'src/Nexalyt.Modules.Telemetry/RecordingProcess.cs' -and $Content -match 'Process\.Start|\.Kill\s*\(') {
        throw "Forbidden system/dependency access: $RelativePath"
    }
    $workerBoundary = 'src/Nexalyt.Modules.Telemetry/CollectorWorker.cs'
    if ($RelativePath -ceq $workerBoundary) {
        $workerCanonical = $Content.Replace("`r`n", "`n")
        $workerHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($workerCanonical)))
        if ($workerHash -cne '5C9913453892D29FC6427CE6BEC77261AE2A9BB7976E0CD68FE30C4409BEFAE6') {
            throw 'Collector worker source drift: review ADR0015, child-only termination, tests and exact hash before changing this pin.'
        }
    } elseif ($RelativePath -cne 'src/Nexalyt.Modules.Telemetry/RecordingWorker.cs' -and $Content -match '\bEnvironment\.(Exit|FailFast)\s*\(') {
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
        if ($hostHash -cne 'B98C4126A4E1A5970F7237D007581D1A8CE273D0F5E4DEB8D053C8CAEFEFD5E3') {
            throw 'Collector host source drift: review ADR0015, static composition and startup/security tests before changing this pin.'
        }
    }
    # Owner12Nov call_0cf8cef9: two fixed storage read bindings,CODE/FIXTURE only.
    $nvmeBoundary = 'src/Nexalyt.Modules.Telemetry/WindowsNvmeHealthReader.cs'
    if ($RelativePath -ceq $nvmeBoundary) {
        $nvmeCanonical = $Content.Replace("`r`n", "`n")
        $nvmeHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($nvmeCanonical)))
        if ($nvmeHash -cne 'F5795592EBB755D8AA0DF7DB6168591F26ADB2FBC5EE463C863E04F0DCB235E1') { throw 'NVMe binding source drift: review ADR0011,fixed read query,ABI/fixtures and exact hash.' }
        return
    }
    if ($RelativePath -cne $hostBoundary -and $Content -match '\bWindowsNvmeApi\b') { throw "NVMe activation outside reviewed host is forbidden: $RelativePath" }
    # Owner2026-11-11: exactly9 imports and dormant host composition,code/fixture ONLY. No actual invocation.
    $pdhBoundary = 'src/Nexalyt.Modules.Telemetry/WindowsPdhApi.cs'
    if ($RelativePath -ceq $pdhBoundary) {
        $pdhCanonical = $Content.Replace("`r`n", "`n")
        $pdhHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($pdhCanonical)))
        if ($pdhHash -cne '99647A3B8431321E230A1289AD0FEFA03720DA0AD920663F4FB05C25B13804A8') {
            throw 'PDH binding source drift: review ADR0011,9 approved imports,ABI/fixtures and exact hash before changing this pin.'
        }
        return
    }
    if ($RelativePath -cne $hostBoundary -and $Content -match '\bWindowsPdhApi\b') { throw "PDH activation outside reviewed host is forbidden: $RelativePath" }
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
