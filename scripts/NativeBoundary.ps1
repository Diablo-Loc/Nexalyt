#requires -Version 7.2
# Compile-only exception, ADR0011; a matching hash is not human approval or runtime authority.
function Assert-NexalytNativeSource {
    param([Parameter(Mandatory)][string]$RelativePath, [Parameter(Mandatory)][string]$Content)
    if ($Content -match 'Microsoft\.Win32\.Registry|HttpClient|LibreHardwareMonitor|PresentMon|ManagementObject') {
        throw "Forbidden system/dependency access: $RelativePath"
    }
    # Owner call_f9f181d2: five dormant filesystem imports and modeled handle-policy tests ONLY.
    $recordingNative = 'src/Nexalyt.Modules.Telemetry/WindowsRecordingFileApi.cs'
    $recordingPolicy = 'src/Nexalyt.Modules.Telemetry/RecordingFileBoundary.cs'
    $recordingArchive = 'src/Nexalyt.Modules.Telemetry/RecordingArchive.cs'
    $recordingWriter = 'src/Nexalyt.Modules.Telemetry/RecordingWriter.cs'
    if ($RelativePath -ceq $recordingNative -or $RelativePath -ceq $recordingPolicy -or $RelativePath -ceq $recordingArchive -or $RelativePath -ceq $recordingWriter) {
        $recordingCanonical = $Content.Replace("`r`n", "`n")
        $recordingHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($recordingCanonical)))
        $recordingExpected = if ($RelativePath -ceq $recordingNative) { '6F90946474627AAED3091C09D1D031750A3928A5BACB969ACFBA42BF2DCD8747' } elseif ($RelativePath -ceq $recordingPolicy) { '89E2D4B46FE383C47917B2F0383124E176536F0E1D4BB1C84AB6AC478F5F908E' } elseif ($RelativePath -ceq $recordingArchive) { '555D417B534E3E0B732988DC28E0A533095219EA793626D779062723ACE76A61' } else { 'A5B2073DC1B54C8E8AEC68F43B6BBCF61CA0928B09AABDB0F5F19858F4A1C100' }
        if ($recordingHash -cne $recordingExpected) { throw 'Recording file boundary source drift: review scoped authority, ABI, identity/security and exact hash.' }
        if ($RelativePath -ceq $recordingNative) { return }
    } elseif ($Content -match '\bWindowsRecordingFileApi\b|\bRecordingFileBoundary\b|\bRecordingArchive\b|\bHandleRecordingArchiveIo\b|\bRecordingWriter\b') {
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
    } elseif ($Content -match 'Process\.Start|\.Kill\s*\(') {
        throw "Forbidden system/dependency access: $RelativePath"
    }
    $workerBoundary = 'src/Nexalyt.Modules.Telemetry/CollectorWorker.cs'
    if ($RelativePath -ceq $workerBoundary) {
        $workerCanonical = $Content.Replace("`r`n", "`n")
        $workerHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($workerCanonical)))
        if ($workerHash -cne '5C9913453892D29FC6427CE6BEC77261AE2A9BB7976E0CD68FE30C4409BEFAE6') {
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
        if ($hostHash -cne '691E0D6DDFB34BF4127E8184D1D4C9FE15FF614C97A109F516305F4EEEC7857A') {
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
