# Phase 06 — Product Experience & Reliability
Date: 28/11/2026. **Phase 06 v1 — Conditional Complete**, accepted by the owner at functional commit `9a172c0`. Phase 01–05 milestone objects are preserved. No push.

## Delivered scope

| Group | Working behavior | Existing components reused |
| --- | --- | --- |
| 06A | Return from Gemini Settings to the actual caller; retained Gaming/Diagnostics session and chat context; diagnosis-to-Hardware/Storage navigation only where a finding supports it; header opens active work or retained Live failure; first-use guide in About; window/unsaved-data behavior. | MainWindow navigation and retained module pages, shared maintenance progress/history, existing benchmark handoff. No second task center. |
| 06B | Account-local saved Vietnamese/English selection, standard/economy/custom display interval, compact navigation, close/minimize confirmation, remembered dimensions, recording defaults and validated local benchmark folder; existing protected Gemini key/model settings. | Existing chart/render visibility controls, sensor pages, bounded diagnostics and DPAPI Gemini preferences. |
| 06C | Overview “System recording”: start, stop without stopping Live, review on existing History charts/timeline, explicit verified .nxlrec export and reopen. Existing automatic protected-store workflow remains separate and visibly unavailable when no root is admitted. | Existing sensor frames, RAM session library, privacy projection, recording codec/schema/checksum and history playback. No new collector or benchmark. |
| 06D | Bounded local lifecycle marker and fixed event codes, previous unclean-exit disclosure, retained fatal marker, explicit Live-stop reason; manual feedback description, selected attachment preview, redacted text, reviewed ZIP export and hash verification. | Existing Reports navigation, diagnostics and original maintenance/recovery journal. No network sender, credentials or online backend. |

Economy presents charts/sensor-page summaries less often (3 seconds; custom 1–5), and suppresses chart work for hidden/minimized views. All accepted source frames, source timestamps, benchmark intervals, guard thresholds and Windows power settings are unchanged. These are real presentation changes, **not a claimed universal CPU/RAM saving percentage**.

Localization is display-only: raw Windows tool output, identifiers, file contents, original historical evidence and user/Gemini message bodies remain original. Main navigation, Settings, reporting, recording actions and the catalogued Local Diagnosis narratives have bilingual display. Some legacy technical/provider text and style-owned status labels still retain their source language; this is not an exhaustive translation of every Expert/native string. Unknown evidence is not rewritten to make it appear localized or healthier.

## Data and privacy

- Preferences and the small lifecycle marker: account-local Nexalyt.Preferences. Gemini secrets stay in the existing CurrentUser-protected store, never this JSON, support metadata or recordings.
- System export: explicit new local .nxlrec destination, existing format, up to 300 frames / 8 MiB. Full verification before “saved”; no overwrite or automatic removal of failed partials. Does not promise resumable recording or arbitrary legacy profile support.
- Support: schema 1 report.json plus aliased attachments; description up to 4,000 characters, maximum five files / 5 MiB each / 15 MiB total. UTF-8 text logs up to 16,000 characters are filtered. Optional OS/runtime/fixed-code metadata is unchecked by default. No automatic process list, memory dump, raw exception, API key or account/path inventory.
- Selected original PNG/JPEG images are not OCR-redacted. Users must visually review private information; binary image content can still contain metadata. An unpreviewable image is disclosed, not claimed sanitized.
- Explicitly exporting a ZIP does not send it anywhere. There is no fake “sent” state. No app changes are replayed after abnormal exit.
- An unclean marker can mean crash, forced termination or power loss. A second simultaneous instance without the writer lease is not automatically called a crash. Marker-write failures do not block manual reporting.
- These ordinary account-local files do not promise protection against another process already controlling the same Windows account. Existing stronger maintenance/recovery guards were not relaxed.

## Verification and retained failures

Release Desktop and CollectorHost builds completed with zero warnings/errors. Focused final integration suite: **244 passed, 0 failed, 0 skipped** (Product Experience/Reliability, recording codec, Diagnostics, Live chart, Gaming trace/archive, monitoring lifecycle, native boundary and Maintenance). Repository/doctor/diff checks are recorded alongside the artifacts.

Actual installed EXE, ordinary Explorer context:
- Settings English + Economy saved and survived close/reopen; Vietnamese reapplied successfully. Dark selectors, selected-mode labels and sticky Save were inspected.
- A real 23-source-sample recording was stopped independently of Live, exported/verified and reopened on the new EXE as VerifiedInMemory, 23 snapshots, with the original final UTC 2026-11-28 13:38:16.101.
- A clearly labelled owned test report with a 46-byte self-created UTF-8 log was previewed and exported as actual-support-report.zip. Independent inspection found report.json and attachment-01.log with matching length/hash; optional Environment/Events were null. No third-party submission or user-file cleanup.
- Persistent old maintenance history was readable. No Cleaner, Repair, service, tweak, startup or Windows action was executed for Phase 06 qualification.

Original failures remain under artifacts/phase06-product-experience-20261128: an async WPF fixture hang, a cross-thread active-task event, a Loaded-only localization gap and a template-before-binding gap. Corrected dispatcher/event timing and real visual-tree tests passed; no guard/test was removed to get a pass.

A development shortcut using explicit --overview-live **without** the ordinary software-render path reached the unchanged private-memory guard after about225 seconds: UI323.10 MiB + worker29.73 MiB; CPU1.205% and 0/3 CPU violations. Worker retired=True, cleanup pending=False, exit0. This was a real memory stop, not a CPU-stop diagnosis or universal memory-leak attribution. Normal product launch already selects software rendering on this qualified laptop. Final short verification uses that same renderer via --overview-live --software-render, without starting optional privileged sensors. The hardware-render development path is not qualified for release on this machine.

Final software-render EXE pass retained Live throughout navigation and existing-archive/report workflows. A read-only point observation was UI111.50 MiB + worker30.23 MiB =141.73 MiB private; cumulative process CPU was7.6875s/2.875s respectively (not an interval CPU percentage or app-off overhead claim). Diagnostics opened the real BH3-manual-live.nxbench with4,725 frame intervals /74 sensor samples /35 process samples, then handed that same session directly to Gaming Lab without another file dialog or starting capture. Missing qualified GPU data stayed N/A. Pause reported retired=True, cleanup pending=False, exit0 and no retained guard failure; ordinary Close left zero UI/collector processes. All9 deployed artifacts and all7 embedded collector-catalog entries independently matched. Short observations never establish endurance, all-machine performance, 15–60-minute game stability, or complete sensor availability.


## UI consistency pass — 28/11/2026, awaiting owner review

- Fixed the reproduced top-navigation defect: one bounded horizontal strip; Advanced tools stay inline only in the sidebar and open as an outside-click-dismissed flyout at the top. Keyboard Escape is supported in flyouts. Original four tool destinations and backend pages are retained.
- Settings now has General, Display, Recording/data, Privacy and Gemini categories; one persistent draft, visible Save/Apply and direct Gemini routing without losing caller context. No new OS setting or permissions action.
- Reports is renamed Support & Feedback with a conversation icon. The form focuses on description; attachments and raw package details are optional, and the reviewed export action stays visible. No online sender was added.
- History & Recordings separates system playback from maintenance history. Long journal evidence is preserved in a selected-entry expander rather than expanding every table row. Existing recording/import/export, original journal and recovery limits remain unchanged.
- About shows the actual informational build version and three genuine starting points. Header activity replaces the misleading empty notification bell with real status/history/support destinations.
- Shared secondary cards, spacing and cyan/violet accents; themed horizontal/vertical scrolling and expandable details. A clipped Deep Storage empty-description line now wraps. Approved main module layouts and system/capture logic were preserved.

Final focused Release suite: **131 passed / 0 failed / 0 skipped** (UI, reliability, Live trend and monitoring lifecycle). The unchanged contrast fixture caught a scoped brush conflict and a translated DisplayMemberPath; both were fixed in production UI, with assertions retained. Initial failures are kept under artifacts/phase06-ui-unification-20261128. After the final checkbox/evidence presentation adjustment, the six directly affected UI/contrast fixtures were rerun and passed. Product Release build has zero warnings/errors. Actual Explorer-launched EXE was inspected at approximately1400x888 and1000x710, including top flyout, Settings, support, original maintenance history and About; no system-changing task was run. Final delivery verification and hash receipts are in that artifact folder. This is not exhaustive screen-reader/DPI/platform qualification or owner visual acceptance.

Design references: [Microsoft navigation guidance](https://learn.microsoft.com/en-us/windows/apps/design/controls/navigationview), [app settings guidance](https://learn.microsoft.com/en-us/windows/apps/design/app-settings/guidelines-for-app-settings) and [WPF UI](https://github.com/lepoco/wpfui). Used as interaction/design references only; no external library or repository code was copied or added.


## Final Overview / Home polish — 28/11/2026, awaiting owner review

- Replaced duplicate quick history with one contextual guidance area. It reuses current source readings and the existing Diagnostics rules; neutral SYS-EVIDENCE is not a warning. No health score, new source, Event Log read, scan or automatic repair is introduced. Fault, paused, missing, recording and unsaved-recording states have distinct destinations. Existing source thresholds, guards, capture and adapter mapping are unchanged.
- Working Home destinations: Diagnostics, Gaming Lab, Hardware Monitor, Safe Cleaner and existing recording History/export. Opening them does not start capture, clean or repair. Space evidence can open the existing read-only Deep Storage tool without bypassing mutation guards.
- Kept CPU/RAM/GPU, Live chart, original process data and source limitations. Scaled KPI values now fit smaller windows. Recording options open in a bounded dismissible popup without shrinking the page. Existing overview fit/downscaling remains; this is not new DPI/platform qualification.
- At the owner's request, the system information card shows all five original groups: Windows, CPU, GPU inventory, RAM and physical Windows disk. Original bindings and source-limit hints are retained, with a genuine full-details destination.

Verification: Desktop Product Release and CollectorHost Release built with zero warnings/errors. Relevant suite132 passed, zero failed/skipped; seven affected Home/UI/contrast cases rerun after visual fixes and again after full inventory restoration, all passed. Repository preflight passes332 source files; diff check clean. Nine installed UI/collector artifacts independently match current Release sources. Initial visual/state issues were corrected, not hidden by relaxing guards or assertions.

Actual installed Explorer-launched EXE using the existing software renderer: CPU/RAM/GPU/process/chart Live, honest missing-source N/A, large and approximately1000px window, contextual navigation and dismissible recording options inspected. An actual system recording held144 samples over about2:26; Stop left Live running, Home directed to existing History and all144 samples exported and verified in actual-home-144.nxlrec (1,358,090 bytes). No Windows configuration, cleanup, repair or game capture was run. Final full-inventory Home screenshot: artifacts/phase06-home-polish-20261128/01-home-live.jpg; original screenshot, no mock data. Recording and build/deployment receipts remain in that ignored artifact folder.

Limits: this short run qualifies the observed machine and basic Live/software-render path only; optional privileged thermal/power sources remained N/A. It does not prove endurance, all hardware, full accessibility/DPI coverage or a healthy Windows installation. Phase06 remains pending owner acceptance; no phase tag or push.

## Phase 07 connection points

Installer/update/signing and online support were deliberately not implemented here.

1. Package the existing complete hash-bound UI/worker/helper set; preserve data and original-state recovery during install/update/uninstall. Use the supported product entry point, not an experimental hardware-render shortcut.
2. Extend the existing manual support package into an explicit-consent sender, with a real destination, receipt, size/rate bounds and privacy policy. Reuse schema/hash verification; do not embed a server secret or silently upload old logs.
3. Keep the preferences schema/version, .nxlrec and .nxbench compatibility, existing protected keys and maintenance journals during migration.
4. Release signing, updater trust/rollback, platform/DPI/accessibility and long-game compatibility remain Phase 07 qualification/owner decisions. Do not label this handoff Nexalyt 1.0 release approval.

## Owner acceptance — 28/11/2026

Owner accepted Phase06 at9a172c0. Closure is documentation-only, tagged phase06-product-experience-v1-conditional-complete. All scope/verification/limitations above remain binding; this does not certify Nexalyt1.0 or qualify every renderer/hardware. Preserve all previous phase tags; no push. Phase07 now handles the free installer/distribution, manual consented support channel, simple official-release checks and finite release-candidate qualification. Later owner direction permits unsigned RC delivery with honest Windows trust warnings; no paid certificate, hosting or automatic updater is required.
