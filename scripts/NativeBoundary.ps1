#requires -Version 7.2
# Compile-only exception, ADR0011; a matching hash is not human approval or runtime authority.
# Product Live stability review: overview deadline, renderer and journal startup,
# broker lease/child ownership and optional vendor isolation. No new native entry points.
function Assert-NexalytNativeSource {
    param([Parameter(Mandatory)][string]$RelativePath, [Parameter(Mandatory)][string]$Content)
    # Owner10Dec/11Dec approved latency CODE/FIXTURE and deeper diagnosis only, ADR0017.
    # 11Dec: bounded CPU process observations/timeline + four fixed metadata log channels; no real reads.
    # 11Dec owner approved fixed 30/120/300s preset transport and bounded long collection;
    # same APIs/trust/1M events/96KiB/CPU/RAM guards; ADR0017 duration review.
    # Reader-only TraceEvent; own StartTrace/ControlTrace handle; no global profile reset.
    # Owner11Dec2026 expanded Diagnostics to optional, confirmed hardware tests.
    # Fixed ordinary-user owned children, no foreign/tree termination; exact
    # System32 D3D/CIM readers, deterministic workloads, new-file-only disk I/O.
    # Review: docs/DIAGNOSTICS-DEPTH.md and private depth-native-review.json.
    # Owner11Dec deep stress: on-demand worker only. Aligned CREATE_NEW direct
    # I/O on own private file; mapped zero-access NVMe health reuse; GPU bounded
    # shader/budget/allocations. No startup activation or Windows configuration.
    $diagnosticsDepthPins = @{
        'src/Nexalyt.Modules.Telemetry/HardwareStorageHealth.cs' = '71347777E57590CD59BF8AD50B7F473AC7C52FFD4A22F557EAEBB93D20232035'
        'src/Nexalyt.Desktop/HardwareStorage.cs' = '6EFAE44056AD41D5BAF8D2F9D50FF20E712478B460773BE9BC8C37B0A2E52B33'
        'src/Nexalyt.Desktop/DiagnosticsInspection.cs' = '0414087C5B2DBCB05691EAA1F703FBA74F288B1996E270B80E51411FD624C911'
        'src/Nexalyt.Desktop/HardwareGpu.cs' = 'D7AAB3F03AE163901F102C1A89E5642E486127A840972D5273FE7C1EFAAE8923'
        'src/Nexalyt.Desktop/HardwareTestSession.cs' = 'B8225CC11DF1A8D789D977024C4D3DF6C418C6153D5F4C25C4AC5E9611A26D23'
        'src/Nexalyt.Desktop/HardwareDiagnostics.cs' = '0C6456E869B6050860EFB9D5DA66B95466EBC2E79CA4CD87FAA598CBA53B7D46'
        # 1.0.8 enables the isolated reader for matching installed products; the host verifies hardware and hashes.
        'src/Nexalyt.Desktop/App.xaml.cs' = '144A0A4CDA75BA146123831A489987831AA73BAFDCCA37F0AD95D7937142C562'
    }
    if ($diagnosticsDepthPins.ContainsKey($RelativePath)) {
        $actual = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($Content.Replace("`r`n", "`n"))))
        if ($actual -cne $diagnosticsDepthPins[$RelativePath]) { throw "Diagnostics workload/inspection drift: $RelativePath. Review consent, exact child identity, thermal/watchdog, ABI, files and cleanup before repinning." }
        return
    }
    # rc.16 explicit one-benchmark mode only. See docs/plans/gaming-event-correlation.md.
    # New GAME command on existing authenticated transport, DiskIO+Init on owned ETW.
    # 300s / 1M events / 96KiB. UI reads foreground PID, local active SCM status
    # and bounded task events. No elevation of the UI, injection or service control.
    $latencyPins = @{
        'src/Nexalyt.Desktop/GamingObservation.cs' = '61686EA7B59A150354C3C46D08F908B04DBD74754730DFC440EE55384B8B137C'
        'src/Nexalyt.Desktop/WindowsDiagnosticEvents.cs' = '2BB6A3CF226217134A1A652D500A3AA64697B567375E6F058813E490D658F256'
        'src/Nexalyt.LatencyHost/LatencyCpuSampler.cs' = '396F2A02DC3A530BBB9E33CDD5CAD8FB5F94B5FE29F379C7355053E2FEFCEBCF'
        'src/Nexalyt.LatencyHost/LatencySessionLease.cs' = '7E03009E9E683294965B264F2B0D54A3DF1B85286B8333E55D767976C128C8DA'
        'src/Nexalyt.LatencyHost/KernelLatencyCollector.cs' = '65BA6180C145D0BF200392C1A832C99FF9F44BB4E1E3E635D7D38D2805C77C7D'
        'src/Nexalyt.LatencyHost/Program.cs' = 'F80C7DCFC4375E3817D0731814E730B5A61AEC943774DC9E785081EFF21EA693'
        'src/Nexalyt.LatencyHost/LatencyTrust.cs' = 'A87798971891F8B7E1891B81F5708DD8082A2EB9EB6E20C873BE4AFAE49D7AEC'
        'src/Nexalyt.Desktop/LatencyCapture.cs' = 'F3B25B58FDE00EE86FFCFD7363D45FB572D3ED6ED37945D4A03ED674E089CAB7'
    }
    # Aggregate and projection files also retain normal repository checks.
    $correlationPins = @{
        'src/Nexalyt.Desktop/GamingCorrelation.cs' = '9F34F8FABA2B3B14BD46D6880D6FB34B61142A44E8A6F6DD79DB2762B1FFC29E'
        'src/Nexalyt.LatencyHost/LatencyAccumulator.cs' = 'E3A2A5A9B6AAD4D1637D2EEA47866BCAB0D72CCAF47874A949FCF51276F091E9'
        'src/Nexalyt.Contracts/LatencyReport.cs' = '04683CEA64F6CDF25ACAF652EE0E23A2F226343D0EBEB2C907DFF1A505C7C2CD'
    }
    if ($correlationPins.ContainsKey($RelativePath)) {
        $actual = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($Content.Replace("`r`n", "`n"))))
        if ($actual -cne $correlationPins[$RelativePath]) { throw "Review attribution bounds, event ownership and privacy: $RelativePath" }
    }
    if ($latencyPins.ContainsKey($RelativePath)) {
        $actual = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($Content.Replace("`r`n", "`n"))))
        if ($actual -cne $latencyPins[$RelativePath]) { throw "Latency boundary drift: $RelativePath. Review session ownership, trust, bounds and fixtures before repinning." }
        return
    }
    if ($Content -match '\bTraceEventSession\b|new\s+ETWTraceEventSource\s*\(|new\s+KernelTraceEventParser\s*\(') { throw "Latency activation outside reviewed reader boundary: $RelativePath" }
    # ADR0016 owner-authorized portable sensors: fixed protected signature checker;
    # catalogued isolated helper, mutual peer pipe, bounded source-time frames/cleanup;
    # exact official interactive driver installer only after explicit user confirmation.
    # RC.8 narrows SensorHost to CPU/GPU/memory/motherboard/battery before initialization:
    # no LHM Storage/SMART raw-disk open, no new imports, driver action or CFA exemption.
    # Storage keeps the existing Windows collector's zero-access query boundary.
    # Sensor transport now frames bounded UTF-8 blocks instead of awaiting every byte:
    # same 96KiB limit, eight-second whole-frame deadline, peer/elevation/source-time
    # validation, cancellation and exact owned-helper retirement; no samples skipped.
    # The ViewModel below is pure presentation/selection; its library name is source attribution only.
    # 09Dec uninstaller recovery audit: dedicated complete receipt-state catalogs
    # preserve whole-chain/private-root validation, generic8192 checkpoint bound,
    # 1000-file/32MiB history bounds and no new imports. Full-selection backup
    # preflight retains4GiB/reserve limits. Helper preserves preview skip counts;
    # coordinator stops on cancellation/accounting mismatch, never widens targets.
    # Gaming: stamp reception of existing SPD updates. DimmReadings changes only
    # from private to internal to share the exact rejection of duplicate DIMM channels.
    # 1.0.8 isolated board host: same four verified PawnIO exports and signed read-only module. See phase-01-trusted-monitor.
    $portablePins = @{
        'src/Nexalyt.SensorHost/AcerBoardReader.cs' = 'CBDDAA50227CA45553498C455FFF587AFF66BE302361342105A9193A8BBC026D'
        'src/Nexalyt.Desktop/MainViewModel.Sources.cs' = 'BF7C0BC950FE31FA1C05C6D4F1024B8E7C4F9A6E361697ED24990A0677FD33E2'
        # Hardware Monitor. QPC sample identity, source loss, device labels and single-package attribution.
        # Acquisition, native interfaces, privileges and freshness limits are unchanged.
        'src/Nexalyt.Desktop/MainViewModel.PortableSensors.cs' = 'ACD3648BBF930F0D8FAB55868DF8F6D30CC01337397F0E0D34ADAAA99BEC4A72'
        'src/Nexalyt.Desktop/SystemSensorLibraries.cs' = 'BF7A389BA954DD3590E0355297090EFE86A93F6968B8F8B67D6C5DFCCF1FE838'
        'src/Nexalyt.Desktop/PortableSensorSession.cs' = '2B4023A6018003C8BCC33C22BF9610CCC1C0CB534E160BB286205C9D9951B578'
        'src/Nexalyt.Desktop/SensorPrerequisite.cs' = '653159998B6DAB0B8905ECB8F0D16DC78FEBD274B9D7C32D9ABC4371E2D8F6B6'
        'src/Nexalyt.SensorHost/Program.cs' = '566583922D368A90A479FDA484A41CA23FD145C9CEF72EE0830AA0F95702920D'
    }
    if ($portablePins.ContainsKey($RelativePath)) {
        $canonicalPortable = $Content.Replace("`r`n", "`n")
        $portableHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($canonicalPortable)))
        if ($portableHash -cne $portablePins[$RelativePath]) { throw 'Portable sensor boundary drift: review ADR0016, deployment, peers, bounds, privilege and cleanup.' }
        return
    }
    # Stable lookup + owner-approved automatic update at startup. Only the installed
    # versioned helper can accept a signed ticket. See docs/AUTOMATIC-UPDATES.md.
    if ($RelativePath -ceq 'src/Nexalyt.Desktop/StartupUpdate.cs') {
        $actual = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($Content.Replace("`r`n", "`n"))))
        if ($actual -cne '73F7CE759EB5E06B553B8B0B4A0481B8198CD69112DCB051E465DF69884B86BF') { throw 'Review signed update endpoints, bounds, opt-out and handoff.' }
        return
    }
    # rc.3 review: malformed release notes and Gemini model pages rejected locally.
    # No endpoint, authority, consent, request, signature or response limit changes.
    if ($RelativePath -ceq 'src/Nexalyt.Desktop/ReleaseDistribution.cs') {
        $canonicalRelease = $Content.Replace("`r`n", "`n")
        $releaseHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($canonicalRelease)))
        if ($releaseHash -cne '432B2031FAD65A99F07BD722FB91765A38154BD953F354720DE51A762E810E13') { throw 'Release transport drift: review fixed destination, data, timeout, bounds and external-link policy.' }
        return
    }
    # Phase07 owner-authorized, consented Sentry reporting. Public embedded official DSN,
    # no redirects/cookies/credentials/SDK auto telemetry; exact reviewed envelope,
    # same-envelope attachments, 20s/16MiB request/4KiB reply, durable quota/dedup.
    # HTTP success AND matching remote ID required; failures remain uncertain, no auto retry.
    # Release attribution uses the validated, reviewed incident version when present.
    if ($RelativePath -ceq 'src/Nexalyt.Desktop/SentryReportClient.cs') {
        $canonicalSupport = $Content.Replace("`r`n", "`n")
        $supportHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($canonicalSupport)))
        if ($supportHash -cne '3C8F61A68A2154E14A07201FE2E2CDFFB644F6F71889BDC39006A2A5F68074CD') { throw 'Support transport drift: review consent, data projection, destination, limits and receipt semantics.' }
        return
    }
    # Phase05D owner scope: fixed HKCU preference catalog, durable pre-write receipt and exact restore;
    # fixed protected System32 powercfg only, bounded output/lifetime, no shell/UAC/driver or security change.
    # Trial changes only an explicitly supplied owned inactive plan and fresh HKCU fixture; never the active plan.
    # Expanded fixed catalog and /qh inspection; trial role requires consent and exact owned inactive clone, creates fresh GUID HKCU keys only.
    # Read-only inspection may expose values when write admission fails; write/restore still use strict ReadCore and no ACL change.
    # Owner-approved real effect trial: opt-in same-active-plan reactivation, masked whole-plan guard, original restored; no unrelated settings.
    # Owner 28Nov functional depth: 38 fixed HKCU DWORD/numeric REG_SZ choices, exact originals, fixed Settings URI; 10 AC power parameters. No new native import or real mutation trial.
    # Owner 28Nov HKLM/GPU scope: two fixed HKLM DWORDs via authenticated optional helper; one HKCU per-exe preference with exact original restore. No real machine/app mutation trial.
    $tuningPins = @{
        'src/Nexalyt.Desktop/RealGpuHklmEffectTrial.cs' = '4D6D8957B7C1EEC5E6ABB91F503593218B498611BBF3D31208410BA1DBF310F5'
        'src/Nexalyt.Desktop/OwnedMachineGpuTrial.cs' = '086CE81D1761A21E833BC02ABD10411D1C064E412A4A537041A8AE377D40D5DB'
        'tests/Nexalyt.Tests/AppGpuPreferenceTests.cs' = 'BEE67335C724A47F20A5A63812359A08B0ECFA581B4146C7F49CF106AACE99A3'
        'src/Nexalyt.Desktop/AppGpuPreferences.cs' = 'DCEF38868BF3C31E1A0F076F2D3737E5AF606AEE0B8E9DD7B7CF27667BEA5699'
        'src/Nexalyt.Desktop/PerformanceTuningTrial.cs' = 'F905C01646351385BD2E293BC54B93250970F7FC771FBD885D871EA0A83C34C4'
        'src/Nexalyt.Desktop/WindowsTweaks.cs' = 'EB16A771B8BD88D1C8720296530C92C5D1672F43758858BE167B52C05429C203'
        'src/Nexalyt.Desktop/PowerPlanTools.cs' = 'EC299BC4C3D586F86E59017B245456078854FFC96AF5473B28529949A9514A06'
        'tests/Nexalyt.Tests/PerformanceTuningTests.cs' = '22609767619B3F1E9A895BA6221024A4364B0F45861F2BEC766BE37D7BBB1F23'
    }
    if ($tuningPins.ContainsKey($RelativePath)) {
        $canonical = $Content.Replace("`r`n", "`n")
        $digest = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($canonical)))
        if ($digest -cne $tuningPins[$RelativePath]) { throw 'Tuning scope drift: review fixed targets, consent, saved original, conflict checks, bounded owned process and readback.' }
        return
    }
    # Owner Phase05C: bounded local SCM, confirmed third-party start type and Start/Stop with dependency checks and exact recovery.
    # Ten System32 advapi32 imports; no service create/delete/security or driver operation. Existing UAC/framing/history reused.
    # Owner 07Dec startup correction: typed presentation adapter only; existing registry probes and readonly rules unchanged.
    # Owner 07Dec Autoruns-depth request: fixed local registry inventory only, bounded rows/time/strings; deep entries always read-only. No new bindings or mutations.
    # Owner 07Dec full maintenance audit: disposed broker readiness fails closed; malformed receipt scope rejected. No new authority/effects.
    # Owner 07Dec explicitly chooses UAC-at-open same-account administration broker.
    # Fixed five helper modes only, existing peer PID/start/session/SID/install checks;
    # 16KiB frames, replay rejection, 4 children/128 requests/8h and 30min idle bounds.
    # HKLM Run/Run32 only: recognized existing approval, protected publisher/paths,
    # original-source receipts, normal-user journal, explicit prepare/COMMIT/readback.
    # No default Windows changes, shell arguments, new binding, broad admin UI/data,
    # missing-state creation, Run command mutation, security/driver toggles or actual UAC trial.
    # Owner authorizes full pinned WinUtil embedding on 07Dec; code/fixture only.
    # Fixed hash-verified in-memory payload over a current-user pipe, attested child PID, owned HWND and normal exit.
    # Owner 07Dec requests close choices: retain that authenticated pipe for two
    # fixed UI lifecycle bytes (idle close / explicit upstream stop-and-close).
    # No arbitrary command/argument, new native binding, tree kill or Windows
    # servicing termination. Parent waits for confirmed normal child exit.
    # Close correction: carry the pipe through the upstream shared sync table,
    # not a main-runspace global invisible to the separate UI runspace. Serialize
    # admitted one-byte exchanges through acknowledgement, even if the UI wait
    # is cancelled; failed channels are not reused. No new native/Windows effect.
    # Owner10Dec service/task CODE + supplied fixtures only: resumable bounded inventory,
    # configure/runtime recovery separation and existing authenticated same-account helper
    # extended with exactly one typed Task Enabled operation. Third-party own-high/SYSTEM
    # tasks require exact definition/state, protected task DACL + executable ancestors,
    # COMMIT, exit and independent readback; no Run/Register/Delete/XML or ACL writes.
    # No new native declarations, real Windows mutation, AI/network or product UI changes.
    # Follow-up backend review: service revalidation after prerequisites and exact
    # post-operation row refresh; recovery requires the expected post-state.
    # Distinguish pre-COMMIT failures from uncertain effects. Production delegates
    # are exercised with supplied service/task state and private fixture journals,
    # never native writes or Scheduler registration in the automated test scope.
    $servicePins = @{
        'src/Nexalyt.Desktop/WinUtilLaunchTransport.cs' = 'F08501004489C24FF20E7B000AADCC4B927C7353D29886F7A87883B14D67CF00'
        'tests/Nexalyt.Tests/WinUtilEmbeddingTests.cs' = 'DB71133CD8A7F20771EE50813F61652329D4635E88F203D137609273AB3FBC65'
        'src/Nexalyt.Desktop/WinUtilEmbeddedView.cs' = '2BB85DFDA001085CB7EFD67A08CC9A5CF7BFDCE210B4AE494094CE9D744CE147'
        'src/Nexalyt.Desktop/AdministrationSession.cs' = '7B765C61E3BC166EA685591EB960B6FD87718A9B3A26F7C441E12DF3F3F86D43'
        'src/Nexalyt.Desktop/StartupMachineHelper.cs' = '1A9EF21555DCB1C2796016252BBD24F2CCD3A6D5C5B3A2370AF96081BFC47BCF'
        'src/Nexalyt.Desktop/StartupCatalog.cs' = '5ED2A31B1E397DF74AD7814D8C0492D9B4757DC9CA2A51399574E51588DBF874'
        'tests/Nexalyt.Tests/ScheduledTasksTests.cs' = '09945878BC1E1C887DF4DACAB8FB861C587241DE23B0CD33A1B844BE65038B16'
        'src/Nexalyt.Desktop/ScheduledTasks.cs' = '1069AAB06FACB83322C7F214B8EF277B2593615A142E7F732619CC08CE422186'
        'src/Nexalyt.Desktop/ServiceCatalog.cs' = '117F4EE57DF15927CE3266A76758FB91359DFD4BFFC33FBFA332F52A7D408777'
        'src/Nexalyt.Desktop/ServiceMaintenanceHelper.cs' = 'F10D7E212AF81C34ECB6A2E083598AE7683A2BA9126172032527D62202B18204'
        'src/Nexalyt.Desktop/AdvancedAutoruns.cs' = '62D56242EC436870102A068F485F7DF979EB85EF31F8D8A0D751241E62687C81'
        'tests/Nexalyt.Tests/ServicesAutorunsTests.cs' = 'CA9D864684D8EBE1F047BBDB1709E95011DE20C475AA1FB9B79843F5A80215D0'
    }
    if ($servicePins.ContainsKey($RelativePath)) {
        $canonical = $Content.Replace("`r`n", "`n")
        $digest = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($canonical)))
        if ($digest -cne $servicePins[$RelativePath]) { throw 'Services/autoruns scope drift: review local SCM, bounded buffers, unchanged config, protected targets, consent, UAC, durable receipt and exit/readback.' }
        return
    }
    # Phase04 owner-approved fixed DISM/SFC helper and account StartupApproved metadata only.
    # No arbitrary command, Run deletion, machine-wide writes, automatic repair or privilege inheritance.
    # Phase05B owner extension: bounded HKCU/HKLM evidence, one selected value, normal UI + authenticated UAC helper, durable backup before COMMIT, state-matched recovery. No real-app key/tree deletion, command execution or security changes. Trial cleanup removes only its own generated HKLM GUID leaf.
    # Owner 28Nov: bounded metadata checkpoints reuse the existing protected journal; 30-minute lifetime and all selected-residue guards retained.
    # Owner 03Dec: fixed in-app component/DO tasks; same authenticated UAC helper, no raw Windows cache deletion, pinned DO files or ResetBase.
    # Owner 06Dec: fixed repair/maintenance modes; optional manually reviewed DNS flush, standard-user Store reset and local user-policy report. Legacy automatic modes exclude these tools; explicit request245 allows the selected follow-through below. No new imports, shell input, network/policy setting resets or account switching.
    # Owner one-button extension: request245 + exact symptom mask; DNS in held helper, Store/policy under original standard token. Pending receipts span both phases, no automatic retry or policy/network setting reset.
    # Owner-directed in-app uninstall: exact registration, interactive local EXE/MSI, reviewed hash, normal UI, installed deployment and protected journal. No real uninstall in fixture tests.
    # Owner icon request: bounded managed PE/ICO resource reads only; fixed local registered paths, no code loading or execution.
    # 07Dec fixture update supplies the current inventory before restore admission; no new registry/native action.
    # 08Dec owner-selected Store CODE/FIXTURE scope: exact current-user Appx identity, fixed protected
    # System32 PowerShell/module, stdin data only, no all-user/provisioned/forced servicing.
    # Only held read-only inventory child may be timed out; removals await completion. No new imports.
    # 08Dec full Win32 evidence: private encrypted CreateNew metadata only, fixed disk budgets,
    # no new native declarations, user-file content reads/deletion or ACL repair.
    # Successful current-instance transient metadata retires only exact held private leaves after hash
    # verification with existing DeleteHeld; persisted baselines and failed/corrupt metadata stay intact.
    # Existing held-relative Cleaner/DPAPI journal authority; selected helper facts remain <=40.
    # 08Dec approved Revo-style UI: background page reader <=200 rows; unchanged encrypted metadata, selection cap and deletion authority.
    # Store presentation: optional protected StartLayout names and Appx manifest PNG assets; bounded managed decoding only.
    # Raw package fields/flags still control every removal; decoration never grants authority. No new native binding.
    # 09Dec read-only Registry continuation through existing allowed depth; exact-leaf recheck.
    # Full-index ordinal queries and filter-intersected selection; unchanged deletion guards/imports.
    # Owner10Dec installed deep-fixture qualification: one fixed GUID and private roots.
    # Only its freshly created HKCU uninstall key (verified path/no children) is removed
    # after baseline capture. No real/vendor uninstall, arbitrary Registry path, native
    # import, ACL repair or Live activation is accepted by this fixture mode.
    $repairStartupPins = @{
        'src/Nexalyt.Desktop/AdvancedFilesTrial.cs' = 'BE41928DDE7C4E275414A75734961577AFFF71F93902FBF4A96F7B4454A8D4EF'
        'src/Nexalyt.Desktop/UninstallEvidenceIndex.cs' = '6EF761A6952D62651256D19C7C7626DFF2C3B0B2B549BB3AB65C1FECC02BEBEE'
        'tests/Nexalyt.Tests/UninstallEvidenceIndexTests.cs' = '0AF0F9F296324EF08A79C8D83F9EAEBA1746795B5E3AB41AFF1F7690F64DBB1A'
        'src/Nexalyt.Desktop/UninstallStore.cs' = '0AFE7E5863745C419AF0C9E19CAB084C16A72A7A38A5869C0E11AC39A77D128F'
        'tests/Nexalyt.Tests/UninstallStoreTests.cs' = '3458A30EA2E045D203BDBF7CB0D2527B314999F346EBEFAC453E08F7557888E2'
        'src/Nexalyt.Desktop/UninstallFileHelper.cs' = '78357B5A4C2431FCD773C18321E37B8437C34994D1BB5DAE73FC3A1C7A9626A3'
        'src/Nexalyt.Desktop/ApplicationIcons.cs' = 'F7A7980DE4D2156436CBFAE3D54D0E9113A22ABFBDD6786088C862F5441D0A92'
        'src/Nexalyt.Desktop/UninstallLaunch.cs' = '98402A427795CEEBB36BA28AA80F8AB100CCE7D924553828ED125284AC019FA8'
        # One-run scope: held Temp/Recent shortcut targets, shell-confirmed bin, guarded delivery cleanup.
        # Dec 13 one-run choices. Fixed account caches, confirmed additional fixed-drive bins, status-only service,
        # network and bounded CBS/DISM evidence. MSI execute marker, bounded worker waits and independent user phase.
        # Separate consent for NTFS scan and dirty-only chkntfs /c on Windows volume. No force restart, service stop,
        # arbitrary arguments, update store removal or ACL change. Recovery requires recent download failure, protected
        # system components and guarded Delivery Optimization. No new imports. Fixed source and fixture review only.
        # 1.0.7: bounded servicing gates and fixed receipt codes. Read-only WMI and current-user
        # actions stay separate from system writes. Restart only after explicit confirmation and
        # successful drain, protected System32 shutdown.exe /r /t 0, no force, shell or elevation.
        'src/Nexalyt.Desktop/RefreshEvidence.cs' = '5EF98A6ABFC239B1B8C1178D4AC1B678E6EFC00435D32515E7DAB6BA6C9C7D4C'
        'src/Nexalyt.Desktop/RefreshRetry.cs' = '25F3D30D9F311AB8B2A5ACB488143224C4CA40EA08972361C5D37630736F5859'
        # rc.3: bounded counts for denied/locked cache and nonempty folders, verified receipts,
        # journal uncertain tool outcomes. Same deletion, helper, scope and consent checks.
        'src/Nexalyt.Desktop/RefreshBatch.cs' = '7EFF0762ACB64544433593916B7481B1C2B89A910944E0D6D45FF395C0F5E81B'
        'src/Nexalyt.Desktop/WindowsRefreshPlan.cs' = 'A621C3D9CF71D6B4EB8943D580651080A841413ABF6539E490A5AA123AB4536C'
        # 1.0.7-rc.2: optional missing roots still check ancestors. Standard-user UI opens only the
        # held System32 WSReset.exe with the default open verb, no arguments or forced elevation.
        # Windows handles manifest permissions. No shell input, reinstall, credential or retry path.
        'src/Nexalyt.Desktop/WindowsOptionalRepairs.cs' = '0681A454AB5AB7710FEB98B036AF5516324362411A94429E858D4CF486CE71B3'
        # 1.0.9: read-only checks tolerate only a lone update coordinator. Recheck servicing before repair.
        # Same fixed commands, consent, journals, cancellation, restart and cleanup guards.
        # Final review: retain restart or blocked-fallback receipts and isolate missing read-only reports.
        # One bounded retry remains limited to the read-only integrity checks. Mutations still require idle.
        'src/Nexalyt.Desktop/WindowsRefreshMaintenance.cs' = '91250ACDF4C33D2E942DE405E9DB13B1B38B9F37B94D4C28670109C1A372F666'
        'src/Nexalyt.Desktop/WindowsRepairSource.cs' = 'D64E9410134914A3102070CC79BB75F1273DA7D09B099675F20F167EBE5A0F85'
        # RC request 246 returns after a fixed Nexalyt receipt, before servicing. Stable builds reject both endpoints.
        # Verified admin helper opens its own journal with admin role. UI remains standard, waits via broker.
        'src/Nexalyt.Desktop/WindowsRefresh.cs' = 'DB1C1151EF82C5994AD53D00C6401D48C449818024A3CD49E7B5E7D31B5EA627'
        'src/Nexalyt.Desktop/WindowsCleanupTasks.cs' = '05BA5E0281E9D7C0A973012EA31D5B9416E92535523486A2169B2CD337B825AD'
        'src/Nexalyt.Desktop/RegistryMaintenanceHelper.cs' = '5D49C11F90C712146736B86084FCC6A4036DA0905DE71C88BE99660E4BC987BD'
        'src/Nexalyt.Desktop/DeepRegistry.cs' = '00F28538B2379BCEC32EDC42C79330051BBD438C7B0FEDCB4790A87F4FE7ECE8'
        # Revo-style selected residue workspace: immutable ordinal selection, per-batch revalidation/backups; no added native imports.
        'src/Nexalyt.Desktop/UninstallResidueWorkspace.cs' = 'D3CBFFAA3F2510852A005A3F655DE3F873DBB2D2C841351C6CC6E74B7FE13B0D'
        'src/Nexalyt.Desktop/UninstallRegistry.cs' = 'B4ABB98AFDD2B09CD9E963223F99243F4AA09370FE63711352F7F626D2F96958'
        # Store checkpoint audit: display labels ignored only; canonical identity/version/location unchanged.
        'src/Nexalyt.Desktop/UninstallAnalysis.cs' = 'A0CF98DD8629E07F7F6E460AAE7D5FCE683E21494D242CB1C605CD929399214A'
        'src/Nexalyt.Desktop/WindowsRepair.cs' = '4A64D24E762A9788F2EF8888D770168765132E148729577949ACFA7B589CEA21'
        'src/Nexalyt.Desktop/StartupManager.cs' = 'C59B4EBF86689C9364B970A0801BCB86BE493D323518D464944B62712251D6D9'
        'tests/Nexalyt.Tests/RepairStartupTests.cs' = '261C5B1D19E7F5344233858D587D13D9689036B2672248D8C194A12A50C36D0F'
    }
    if ($repairStartupPins.ContainsKey($RelativePath)) {
        $canonical = $Content.Replace(([string][char]13 + [char]10), [string][char]10)
        $digest = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($canonical)))
        if ($digest -cne $repairStartupPins[$RelativePath]) { throw 'Repair/startup scope drift: review fixed tools, normal UI, UAC, protected deployment, journal and reversible selected state.' }
        return
    }
    # 08Dec owner scope: explicit selected-residue administrative role (default stays normal),
    # authenticated fixed file helper, private encrypted backup and CreateNew restore.
    # Existing native declarations/targets unchanged. Restore-target read sharing permits
    # trusted-writer files only; backup reads retain PrivateData confidentiality.
    # Phase05A owner scope: selected Deep Storage file preview reuses held-handle Cleaner; all native bindings unchanged. Phase04 defaults/automatic grant unchanged; no folder deletion or elevation.
    # Owner-approved 05B: encrypted selected-file backup before held deletion; CreateNew restore, no overwrites, ADS/size/state guards. Existing imports only.
    # Phase05E: versioned task-specific profiles reuse fixed Game Mode/Power Plan/service executors and history;
    # separate per-run Power Plan/service confirmation, ordinary UI, no implicit Temp grant; owned fixture key only in tests.
    # Owner Refresh extension: schema3 explicit integrity/conditional repair scope; per-run confirmation, fixed WindowsRepair reuse, scope recheck and no forced servicing termination/reboot. Supplied-output tests only.
    # Maintenance UX: shared constant retains the existing 40-file preview/execution bound; consent, scopes, held handles and journal unchanged.
    # Owner 03Dec: explicit manual Temp all-types scope in 40-file held/journal batches; automatic grant unchanged.
    # 05Dec manual cleanup: up to65 held components only with SelectedPreview;
    # fixed configured TEMP/dump/browser catalog, closed-browser batch guard.
    # Automatic depth/age/type, native imports, exclusive file/ACL/identity,
    # reparse, single-use/expiry and durable journal checks remain in force.
    # Direct UI closeout: distinguish source/leaf failures with authored codes;
    # no added trusted writer/SID, permission repair or native flag change.
    # Efficacy re-audit: cleanup targets reject mutation rights, not read-only
    # sharing; private journal/recovery retain the original confidentiality mask.
    # Typed pre-effect rejection preserves expiry/single-use and pending work.
    # Fixed HKCU Downloads read only adds exclusions for configured TEMP;
    # ambiguous/redirected protection and raw short aliases cannot authorize it.
    # No trusted SID, native import, deletion source or Windows setting added.
    # Optimization follow-through: one-run Recommended consent preserves saved
    # profiles; exact auth/claim/end receipts, CreateNew ownership, expiry and
    # current-scope checks. Exact reader rejects partial chains, preserving append
    # order; only held-open name/path-not-found proves an absent end marker.
    # Saved authority rejects unknown/corrupt history instead of falling back to
    # an older grant; only the same-directory live owned journal object is excluded
    # under its lock. No blanket empty-file/sharing-error tolerance.
    # Startup restore consumes identified applies, handles incomplete receipts
    # and reads bounded action records. No Run command/new native effect added.
    # Owner 08Dec selected file/folder effect; fixed Shell recycle, no permanent fallback.
    # Concrete ABI, held target, complete preview, quotas and account-race review: docs/STORAGE-DELETE-REVIEW.md.
    # 09Dec owner-scoped empty residue directories: existing NtCreateFile FILE_CREATE
    # supplies original owner/DACL only for a new held-relative directory; existing
    # class13 rejects nonempty folders atomically. ADS/reparse/changed IDs stay protected.
    # Journaled parent identity rebinding is limited to exact captured/restored folders.
    # No new imports, path deletion/overwrite, security repair or recursive removal.
    # Owner10Dec approves one additional System32 SetSecurityInfo import. It is called
    # only after exclusive FILE_CREATE for a new restored directory, fixed file-object/
    # DACL flags, captured bounded DACL, owner/group/SACL null, exact readback.
    # No existing-object ACL changes, fallback, privilege enablement or relaxed comparison.
    # 10Dec deep recovery fix: compact version2 map references exact verified receipt
    # ID+SHA256 and bounded current identity; preflight <=3000 chars before effects.
    # Legacy maps remain readable; no new import/quota increase or widened target.
    $cleanerPins = @{
        'src/Nexalyt.Desktop/StorageDelete.cs' = '2360D64440DE7C56C0AE5BE0FA2C72BACA8451120AA795C7EBB9397ECC360944'
        'src/Nexalyt.Desktop/StorageDeletionPolicy.cs' = '3EDEBF0AC068F575C914F91F36843526119E114898E097CB9306A2C930C9787D'
        'src/Nexalyt.Desktop/StorageShellRecycle.cs' = '855CC08A7A5602F5ED1307C0D28DC846CDC0E2D77AA99026A996A536ECABF20F'

        'src/Nexalyt.Desktop/CleanupSources.cs' = '9C291DAD96761DA629ABAA731433A557F0F3F1E92A64FC7285CD2F9BC892352B'
        'src/Nexalyt.Desktop/BrowserCleanupSources.cs' = '6E2D920AEB72A72FFA2B045CE14499AFD3CC0F36B02826342F91DBAFE80DF939'
        'src/Nexalyt.Desktop/UninstallFileRecovery.cs' = '1BEF8E8F1ECD1C01A3CB5790618EF5FDF9E4429AAC03F6F01249FD17F1FF422C'
        'src/Nexalyt.Desktop/AutoMaintenance.cs' = '1F0E407FD639C8DBE9D8725833413F1F605D89AB2EB6D9652B41669F9D25AD76'
        'src/Nexalyt.Desktop/CleanerFileAccess.cs' = 'CA35356CF3197A83874C4FB1FC83C67D16A1C92BD5D548E3FBF7CEA602ADB194'
        'src/Nexalyt.Desktop/MaintenanceJournal.cs' = 'E9F2AF60782048DC0A02B30769F7A72FFA3728C76F381AF7B2863BCC7FA6BCE8'
        'src/Nexalyt.Desktop/RecycleBinAccess.cs' = '6F84FDEA2476729EAD06966E3E391B9D1BDFC0D498263336D5304EEB0827517E'
        # Manual Temp only: batch intent hashes and outcome receipts. Held leaves and reviewed empty subfolders only, no recursive deletes.
        'src/Nexalyt.Desktop/SafeCleaner.cs' = '47AAB19976B0055B45D7CF3D2A334AD848E3BF3EDCAE6AB10004F689BC1FBD59'
    }
    if ($cleanerPins.ContainsKey($RelativePath)) {
        $canonical = $Content.Replace(([string][char]13 + [char]10), [string][char]10)
        $digest = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($canonical)))
        if ($digest -cne $cleanerPins[$RelativePath]) { throw 'Maintenance executor drift: review fixed scopes, held handles, consent, journal and cleanup.' }
        return
    }
    # Owner maintenance navigation: fixed Settings (including reviewed Recovery) or existing selected local folder; no commands/elevation or automatic recovery.
    if ($RelativePath -ceq 'src/Nexalyt.Desktop/WindowsMaintenanceTools.cs') {
        $navigationHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($Content.Replace(([string][char]13 + [char]10), [string][char]10))))
        if ($navigationHash -cne '1D0676A6E76D28218F44CE1CD49C3AF27EBF2AEB9E7F0DFA970B7FF9AE3C61F7') { throw 'Maintenance navigation drift: review fixed URI allowlist, consent and no elevation.' }
        return
    }
    # Phase 03 fixed local metadata reader; this source pin does not grant runtime permission.
    if ($RelativePath -ceq 'src/Nexalyt.Desktop/WindowsDiagnosticEvents.cs') {
        $eventHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($Content.Replace("`r`n","`n"))))
        if ($eventHash -cne '2BB6A3CF226217134A1A652D500A3AA64697B567375E6F058813E490D658F256') { throw 'Windows diagnostics source drift: review channels, fields, bounds and cancellation.' }
        return
    } elseif ($Content -match '\bEventLogReader\b|\bEventLogQuery\b|System\.Diagnostics\.Eventing\.Reader') {
        throw "Windows event access outside reviewed diagnostic source: $RelativePath"
    }
    # Optional CPU helper. One-way local pipe and exact launched process identity.
    if ($RelativePath -ceq 'src/Nexalyt.Desktop/IntelCpuLiveSession.cs') {
        $canonicalCpu = $Content.Replace(([string][char]13 + [char]10),[string][char]10)
        $cpuHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($canonicalCpu)))
        if ($cpuHash -cne 'E8B3076C7145627C2599EDDCD7D26AA298CF9C072D6CFE2B52D439320B6E77F9') { throw 'CPU helper transport source drift: review elevation, trust and cleanup.' }
        return
    }
    # Owner-approved Acer packet checks. Elevation only via the launch broker.
    if ($RelativePath -ceq 'src/Nexalyt.Desktop/AcerSensorSnapshot.cs') {
        $canonicalAcer = $Content.Replace("`r`n","`n")
        $acerHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($canonicalAcer)))
        if ($acerHash -cne '07ADB47E649C0E8DD53A1DD516A7E0C2742059A98202F9280573C6B4BD5F58CD') { throw 'Acer snapshot source drift: review selectors, trust and cleanup.' }
        return
    }
    # Read-only overview. Explicit benchmark capture additionally reads DriverVersion
    # beside DriverDesc under the same 32 validated local VIDEO entries. No write or device handle.
    $inventoryBoundary = 'src/Nexalyt.Desktop/WindowsOverviewInventory.cs'
    if ($RelativePath -ceq $inventoryBoundary) {
        $inventoryCanonical = $Content.Replace([string][char]13 + [char]10, [string][char]10)
        $inventoryHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($inventoryCanonical)))
        if ($inventoryHash -cne 'E09C241C07081434C7505D75B5E96781662C4BDBEBE2D0C9C985252E0FC3476B') {
            throw 'System inventory source drift: review local read-only fields, bounds and exact hash.'
        }
    } elseif ($Content -match '\bRegistry(Key|Hive|View|ValueOptions)\b|Microsoft\.Win32\.Registry|\bRegistry\.(LocalMachine|CurrentUser|SetValue|GetValue)') {
        throw "Forbidden system/dependency access: $RelativePath"
    }
    # Explicit card sensor profile only. The reader uses fixed local WMI and read-only PnP APIs.
    $environmentBoundary = 'src/Nexalyt.Modules.Telemetry/CardEnvironmentReader.cs'
    if ($RelativePath -ceq $environmentBoundary) {
        $environmentHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($Content.Replace("`r`n","`n"))))
        if ($environmentHash -cne '55B1DB171E1B7B24A10E4F1256E336FB52258EE35EDAB7C31ACEBF85C3832863') { throw 'Card environment source drift: review the read-only scope and exact hash.' }
        return
    }
    if ($RelativePath -cne 'src/Nexalyt.Modules.Telemetry/NativeGpuReader.cs' -and $Content -match '\bCardEnvironmentReader\b') {
        throw "Card environment sensor activation outside the owned worker: $RelativePath"
    }
    # rc.4: optional fixed gpu token only omits --no_track_gpu. Same PID, identity, input exclusion, pipe and stop checks.
    # Benchmark UAC relay: fixed executable, bounded input, authenticated local pipes and owned process cleanup.
    if ($RelativePath -ceq 'src/Nexalyt.Desktop/GamingEtwRelay.cpp') {
        $relayHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($Content.Replace("`r`n", "`n"))))
        if ($relayHash -cne '9B9EEA8035B97D66DF65AC324E8FE7DD3AE6D64A548876B8E006B46C2AAAFD7F') { throw 'Gaming relay source drift: review launch, trust and cleanup.' }
        return
    }
    # Phase 02 signed, fixed-version console. Same PID and arguments. Observe pipe faults and bound exit/drain waits.
    if ($RelativePath -ceq 'src/Nexalyt.Desktop/GamingCapture.cs') {
        $gamingSourceHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($Content.Replace([string][char]13 + [char]10, [string][char]10))))
        if ($gamingSourceHash -cne 'FCB13634FF5575DDCBAC3601EDDB7036E8183C898A236420A07864797FF8E5A6') { throw 'Gaming capture composition source drift: review binary, arguments, ownership and cleanup.' }
        return
    }
    $gamingDataSource = $RelativePath -cin @(
        'src/Nexalyt.Modules.Telemetry/GamingTraceReader.cs',
        'src/Nexalyt.Desktop/GamingLabView.xaml.cs',
        'src/Nexalyt.Desktop/GamingLabViewModel.cs'
    )
    # Owner10Dec requests a consented Services/Tasks adviser. Projection and UI are
    # exact reviewed: local read-only inventory, optional needs/basic machine data,
    # 12 rows/24KiB per batch, explicit full-scope send, no retry/tools/apply binding.
    # Strict JSON mapping, bounded RAM chat, paragraph reply, clarification scoped to one row, stale-row refusal.
    # 1.0.9: one previewed page by default, opt-in whole scope, partial resume with new consent.
    # Same fixed transport, 12 items, 24 KiB, no automatic retry. Aggregate validated rows locally. Offline counts and recovery guidance come from Nexalyt.
    # Final review: compact allowlisted fields, distinct unreadable rows, current-scope and preview checks.
    # No model command execution. Consent is per request scope, including partial continuation.
    $administrationAdvicePins = @{
        'src/Nexalyt.Desktop/AdministrationGemini.cs' = '8C23FBC08183B86E13699789DDC7E8142ACFFE88BD767EF64F861D326D33669A'
        'src/Nexalyt.Desktop/ServicesAutorunsView.Ai.cs' = '18FC3CA2E6FC14A3718DF3DA26A861BD44333D43046A2D585AFBD9B63D46E869'
        'tests/Nexalyt.Tests/AdministrationGeminiTests.cs' = '748676B369CE02B05882474F2C103CE996D27CCC6514DE2283AFA4F6A0203A73'
    }
    if ($administrationAdvicePins.ContainsKey($RelativePath)) {
        $canonical = $Content.Replace("`r`n", "`n")
        $digest = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($canonical)))
        if ($digest -cne $administrationAdvicePins[$RelativePath]) { throw 'Administration AI scope drift: review projected data, consent, batch bounds, fixed endpoint and absence of effects.' }
    }
    # Owner11Dec: optional latency-specific instruction +24KiB projected evidence cap, same transport; ADR0017.
    # Optional Gaming Lab/Diagnostics query: fixed Google endpoint, explicit send, bounded selected evidence; no disk or process access.
    $gamingGeminiSource = $RelativePath -ceq 'src/Nexalyt.Desktop/GamingDiagnosis.cs'
    if ($RelativePath -ceq 'src/Nexalyt.Desktop/GamingThermals.cs') {
        # Optional hardware series share the same explicit Gaming send as the main projection.
        # Outgoing labels are fixed keys or anonymous device ordinals, never source/device names.
        $thermalHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($Content.Replace("`r`n", "`n"))))
        if ($thermalHash -cne 'C2FD99B892030232078F2589EC37CF8E31421DD6C05A09B9E86B274B39AD9A9D') { throw 'Review Gaming thermal projection, freshness, device identity and privacy.' }
    }
    if ($gamingGeminiSource) {
        $geminiHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($Content.Replace([string][char]13 + [char]10, [string][char]10))))
        # Owner10Dec: same fixed Google host/headers/no redirects, 32KiB wire response and60s per request; administration schema4096tokens/16000chars only, existing chat defaults retained.
        # Owner12Dec: reuse shared numeric RAM/VRAM/clocks/I/O, four nearby points; transport byte-identical, explicit Send and bounds retained.
        # Review receipt: artifacts/gaming-lab-fixes-20261212/context-boundary-review.json; no actual Google request.
        # Approved analysis UI: current-event numeric focus, bounded before/inside/after windows and static local rule codes.
        # Transport class unchanged; no UI text, names, PIDs, paths, UTC, auto-send or collector added.
        # Review: artifacts/gaming-lab-fixes-20261212/analysis-source-review.json.
        # rc.12: explicit Gaming send only. Google v1beta streamGenerateContent SSE on the same allowlisted host.
        # 24 KiB evidence (optional previewed chip IDs & driver versions), 8 turns, 128 KiB wire, 60s. One retry only
        # for 500/502/503 before any answer, never quota, canceled, transport or partial response.
        # Gaming chat review after rc.15: answer-first instruction, anonymous counts from the selected
        # range, CPU window overlaps and per-adapter summaries. No process, service, path or adapter names.
        # rc.16 anonymous times, categories and counts only. Checked against cc4d2e3
        # from MaxQuestion to EOF: identical transport, limits and consent path.
        # Post rc.18: numeric thermal observations, anonymous adapter phases and fixed advice codes.
        # Transport from MaxQuestion through EOF unchanged. Existing 24 KiB gate and explicit Send retained.
        # 1.0.9 Services only: reviewed inventory moved to its own user part. The system prompt stays fixed.
        # Same header key, endpoint, quotas, response bounds and send controls. Offline transport tests.
        if ($geminiHash -cne 'A55364FCF4C3F1B6E88FB548976BDAD9609F792B0AEBA9B84410812631AAA8D2') { throw 'Gaming Gemini source drift: review explicit consent, outgoing data, endpoint and bounds.' }
    }
    if ((!$gamingGeminiSource -and $Content -match 'HttpClient') -or $Content -match 'LibreHardwareMonitor|ManagementObject' -or
        (!$gamingDataSource -and !$gamingGeminiSource -and $Content -match 'PresentMon') -or
        ($gamingDataSource -and $Content -match '\bProcess\s*\.\s*Start\s*\(|\bProcessStartInfo\b')) {
        throw "Forbidden system/dependency access: $RelativePath"
    }
    # Owner15Nov call_93219df9:expanded CODE/FIXTURE storage boundary only;not actual activation authority.
    $recordingSources = @{
        'src/Nexalyt.Modules.Telemetry/WindowsRecordingFileApi.cs' = '9FD9C7E97E3A05510B82F09D0B140096AAAC2FC858C755C2F36BC0289294DC53'
        'src/Nexalyt.Modules.Telemetry/RecordingFileBoundary.cs' = 'E1FFD5096A1070D1E1815FB9C85228E34A18D0E3859E95B54540486D7FB85EB5'
        'src/Nexalyt.Modules.Telemetry/RecordingArchive.cs' = '645DD398CDEE85DCEB7D663D7CCFBDC2DF8F77E363EFDCDC8C586E1B81339422'
        'src/Nexalyt.Modules.Telemetry/RecordingWriter.cs' = 'BA79B84F743D7282E10E36504CF8EB67F33BE9B8751074F2398F85C686187AC9'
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
    # Local fixed WMI queries for the uniquely mapped direct-attached Windows disk. Only the owned worker composes this source.
    $volumeHealthPath = 'src/Nexalyt.Modules.Telemetry/WindowsVolumeHealthReader.cs'
    if ($RelativePath -ceq $volumeHealthPath) {
        $volumeHealthHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($Content.Replace(([string][char]13 + [char]10), [string][char]10))))
        if ($volumeHealthHash -cne '05A7261B1C9D70BB09CCF03C97A2AFC5A2BD2B0CFC2C44B94C9A127534C5201D') { throw 'Windows volume health source drift: review local queries and exact hash.' }
    } elseif ($RelativePath -notin @('src/Nexalyt.CollectorHost/Program.cs','src/Nexalyt.Modules.Telemetry/WindowsObservationProvider.cs') -and
        $Content -match '\bWindowsVolumeHealthReader\b') {
        throw "Windows volume health activation outside the owned worker: $RelativePath"
    }
    # Owner28Nov Live timeout fix: bounded request-correlated fixed phase codes on existing stderr; no raw stderr retained.
    # Integrated storage snapshot is admitted on second ordinary sample; no added read/retry or deadline; no new binding.
    # ADR0015: owned-child lifecycle and profile admission. Battery kinds require the integrated read-only profile.
    # ADR0015: expose confirmed timeout retirement only. No change to process authority.
    $processBoundary = 'src/Nexalyt.Modules.Telemetry/IsolatedObservationProvider.cs'
    if ($RelativePath -ceq $processBoundary) {
        $processCanonical = $Content.Replace("`r`n", "`n")
        $processHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($processCanonical)))
        if ($processHash -cne '60A01FF92833D0072E49C2721843CD356B157202C43796182681A374C48F8E57') {
            throw 'Collector lifecycle source drift: review ADR0015, owned-child authority, tests and exact hash before changing this pin.'
        }
    } elseif ($RelativePath -cne 'src/Nexalyt.Modules.Telemetry/RecordingProcess.cs' -and $Content -match 'Process\.Start(?!Time\b)|\.Kill\s*\(') {
        throw "Forbidden system/dependency access: $RelativePath"
    }
    $workerBoundary = 'src/Nexalyt.Modules.Telemetry/CollectorWorker.cs'
    if ($RelativePath -ceq $workerBoundary) {
        $workerCanonical = $Content.Replace("`r`n", "`n")
        $workerHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($workerCanonical)))
        if ($workerHash -cne 'B5D3153BE098321D7E5FB659A34323566C113AA3A7FA5BFEA74CD897DF1A2FDA') {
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
        if ($hostHash -cne '2DB9DBFB1BED534281F00A56B5711FFC3A1246A35F8617257E9654A4373FA021') {
            throw 'Collector host source drift: review ADR0015, static composition and startup/security tests before changing this pin.'
        }
    }
    # Reviewed Intel UHD worker. Fixed System32 read-only IGCL calls and per-adapter LUID matching.
    $intelBoundary = 'src/Nexalyt.Modules.Telemetry/IntelUhdObservationProvider.cs'
    if ($RelativePath -ceq $intelBoundary) {
        $intelHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($Content.Replace("`r`n","`n"))))
        if ($intelHash -cne '6FE54F78C8BD06D0881D6CA2F5A577F246756CFE80AF633C99EB5AF51A6C5E46') { throw 'Intel UHD boundary source drift: review read-only ABI, bounds and exact hash.' }
        return
    }
    if ($RelativePath -cne $hostBoundary -and $Content -match '\bIntelUhdObservationProvider\b') { throw "Intel UHD activation outside reviewed host: $RelativePath" }
    # Owner-approved read-only Windows battery class. Keep these bindings in the isolated sensor worker.
    if ($RelativePath -ceq 'src/Nexalyt.Modules.Telemetry/WindowsBatteryReader.cs') {
        $batteryHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($Content.Replace(([string][char]13 + [char]10),[string][char]10))))
        if ($batteryHash -cne '021191419FED870FD7E064EDED866146BE93C1549F814DF36175F6E673D84C72') { throw 'Battery source drift: review device path, ABI, read IOCTLs and limits.' }
        return
    }
    if ($RelativePath -cne 'src/Nexalyt.Modules.Telemetry/NativeGpuReader.cs' -and $Content -match '\bWindowsBatteryReader\b') {
        throw "Battery activation outside reviewed worker: $RelativePath"
    }
    # Owner16Nov approved scoped current-machine source evaluation and dGPU wake;only explicit verified sensor profiles activate it.
    $sensorBoundary = 'src/Nexalyt.Modules.Telemetry/NativeGpuReader.cs'
    if ($RelativePath -ceq $sensorBoundary) {
        $sensorHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($Content.Replace("`r`n","`n"))))
        if ($sensorHash -cne '9D28C51D68C548233A5F8A16D99616DAEA0D20FF3EC223A22D49E5829ABCA309') { throw 'GPU source drift: review read-only ABI,bounds,cleanup,source trust and exact hash.' }
        return
    }
    if ($RelativePath -cne $hostBoundary -and $Content -match '\bWindowsNativeGpuApi\b') { throw "GPU sensor activation outside reviewed host: $RelativePath" }
    # Owner12Nov call_0cf8cef9: two fixed storage read bindings,CODE/FIXTURE only.
    $nvmeBoundary = 'src/Nexalyt.Modules.Telemetry/WindowsNvmeHealthReader.cs'
    if ($RelativePath -ceq $nvmeBoundary) {
        $nvmeCanonical = $Content.Replace("`r`n", "`n")
        $nvmeHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($nvmeCanonical)))
        if ($nvmeHash -cne '716188D08E1824C1FC23E47B7FF397A06B7909EEAF0C106244367369C76C16F1') { throw 'NVMe binding source drift: review ADR0011,fixed read query,ABI/fixtures and exact hash.' }
        return
    }
    if ($RelativePath -cne $hostBoundary -and $Content -match '\bWindowsNvmeApi\b') { throw "NVMe activation outside reviewed host is forbidden: $RelativePath" }
    # Owner2026-11-11: exactly9 imports and dormant host composition,code/fixture ONLY. No actual invocation.
    $pdhBoundary = 'src/Nexalyt.Modules.Telemetry/WindowsPdhApi.cs'
    if ($RelativePath -ceq $pdhBoundary) {
        $pdhCanonical = $Content.Replace("`r`n", "`n")
        $pdhHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($pdhCanonical)))
        if ($pdhHash -cne '8B23779B4E5A43557E6E78CA6B12C952CAF6150F120A8A61410E02654BFB823C') {
            throw 'PDH binding source drift: review ADR0011,approved imports,ABI/fixtures and exact hash before changing this pin.'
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
