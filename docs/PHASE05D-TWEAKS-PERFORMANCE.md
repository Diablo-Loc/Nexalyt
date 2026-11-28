# Phase 05D — Tweaks & Performance

**Owner acceptance update — 2026-11-28:** Phase 05 v1 is Conditional Complete in
its supported scope. See [handoff and limits](PHASE05-HANDOFF.md). Pending/open
statements in the dated increment history below are retained as historical context;
this decision supersedes the overall phase status, not its evidence limits.

Updated 2026-11-28. 05D v1 is Conditional Complete within the supported library,
preview, consent, apply/readback and conditional recovery scope; Phase 05 stays open.

## Functional scope

The approved Advanced Optimization page contains Windows Tweaks and Power/CPU.
Per-app GPU opens a compact dialog. Verification links existing Hardware Monitor
and Gaming Lab; duplicated live telemetry was removed from this page. No
replacement engine, collector, driver or paid dependency.

Forty fixed HKCU/HKLM DWORD/discrete numeric REG_SZ preferences are grouped and searchable. Each shows its
stored value/absence, risk, reference, impact, verification guidance and Registry
target. Groups cover Game Mode/capture flags, Store background activity, Explorer
extensions, taskbar alignment/Task View, scrollbars, app/system appearance, Start
suggestions/recent documents and AutoPlay. No preset silently selects them all.
A selected preference requires preview/confirmation. Absent values differ from
zero; absent keys, unsupported types and inadmissible writers remain readonly.
Windows 11-only choices are gated. No production Registry key/tree deletion.

Restoring configuration does not undo every side effect: disabling recent-document
suggestions may let Windows remove its recent lists. The entry warns that restoring
the flag cannot recreate those lists. Capture flags are separate, not proof that
all recording is disabled. Store restrictions do not control all desktop apps.

Power Plan exposes existing plans and ten AC plus ten DC parameters: CPU maximum/minimum,
Boost, display/sleep timeout, USB suspend, PCIe link saving, disk idle timeout,
CPU energy preference and cooling policy. Only the selected AC/DC channel changes;
the other channel is preserved. Later sections distinguish actual effect evidence
from readback/fixture-only qualifications.
CPU min/max constraints are checked before writes and recovery. Hidden settings
use bounded powercfg /qh inspection, never Registry visibility changes. Expert
choices explain tradeoffs; USB suspend should normally retain the Windows setting.
Existing-plan activation has a separate preview. No invented High Performance
plan, automatic UAC, arbitrary executable or shell. Protected System32 powercfg
has fixed arguments, serialized commands, output/time/drain bounds and held-child
cleanup only. Unconfirmed cleanup blocks further commands.

Effects require the existing trusted maintenance journal: account-protected durable
original-state records before effects, readback, state-matched restore and retained
partial/unverified evidence. An originally absent value is restored by removing
only that named value. No ACL repair or overwriting changed state. Same-account
concurrent editing is not made atomic. History/recovery stays in the existing area.

RAM/CPU/GPU uses existing live readings and links Hardware Monitor/Gaming Lab.
No standby-list flush, cosmetic free-RAM operation, forced process priorities,
GPU clock/voltage/driver change or automatic before/after experiment is added.
Smart Optimize coordination belongs to 05E.

## Actual Release evidence

Local evidence: artifacts/phase05d-library-20261127/.

- The owner opened the installed Release through Explorer and confirmed the exact
  owned-trial scope. In **14.345876 seconds**, production write/recovery methods
  applied/restored all **16** preferences on fresh GUID fixture keys and all **6**
  AC settings on a real owned inactive power-plan clone. Default DPAPI journal
  receipts were reopened after writes. Both original presence and absence were
  exercised and unrelated controls were preserved.
- AC/DC returned to original values; active Balanced never changed. Independent
  whole-plan /qh output matched the pre-trial snapshot before the exact inactive
  clone was removed. Registry fixtures were removed after complete restoration.
  See release-explorer-trial.json and independent-cleanup-proof.json.
- Initial normal UI inspection exposed a real selection loop: rebuilding the
  filtered array on every notification reset two-way selection and exhausted the
  stack. Cached filtered rows and unchanged-selection guards fix it. A real bound
  WPF DataGrid regression covers selection, unrelated notifications and filtering.
- The corrected EXE was reopened from Explorer: 16 rows loaded, Game Mode selected,
  preview enabled and exact scope displayed. **No** left AutoGameModeEnabled
  absent, independently verified. Real Balanced CPU Boost read **AC 2 / DC 2**.
  The app closed normally; no UI, collector or powercfg remained.
- Focused checks: 19 passed, 1 optional owned-power test skipped without its explicit
  setup. The actual EXE owned trial is separate evidence from that skipped test.
  Release build and repository/source-boundary checks passed.

Mutation-trial UI DLL:
A61F33988BBA96A4F982D59E597A8A4ECF41FDC4BB1B8E7A332B567DCF6521EF.
Corrected normal-UI review DLL:
B572DF2C480E1A5CC2E0E83AB5A034F34F84B358E9CC2E18A0FBE081C684C355.
Subsequent metadata-only reference corrections do not change write/recovery methods;
final installed UI DLL: 8E0A281B989F8AE76A7C9E70D8C0951C0AA9EB447C08FC182D812C9B9B9BE20E. Telemetry and collector were not replaced.

## Verified limits and remaining qualification

BackgroundAccessApplications exists and GlobalUserDisabled is absent on this laptop.
Its owner and ACE parsing are valid, but an effective full-write ACE for built-in
SID S-1-5-32-581 is outside the admitted writer set. That preference stays readonly;
no ACL is changed/bypassed. Fifteen other rows passed current-machine admission.
This is a verified safety limit, not evidence that Windows lacks the setting.

Owned-key tests prove the pipeline, not Windows consuming every preference or any
speed/FPS gain. Real user preferences and the active policy were deliberately not
changed. Active-plan activation, real policy/UX effects, other Windows/OEM builds,
endurance and before/after performance remain unqualified. Larger Expert coverage
outside this fixed library is not implemented just because reference tools contain
it. No Phase 05 tag or push.

## Reference and license decisions

- [WinUtil configuration](https://github.com/ChrisTitusTech/winutil/blob/main/config/tweaks.json)
  was read as data, never executed. Its [MIT license](https://github.com/ChrisTitusTech/winutil/blob/main/LICENSE)
  permits reuse with notice obligations. This implementation uses independently
  written C#/Vietnamese descriptions and configuration facts, not its scripts.
- [optimizerDuck](https://github.com/itsfatduck/optimizerDuck) informed category/risk
  organization. Its [GPLv3 license](https://github.com/itsfatduck/optimizerDuck/blob/master/LICENSE)
  is not assumed compatible with copying into a closed product. No code, binaries
  or assets are embedded from it.
- [Common Windows preferences](https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-common)
  and [Windows 11 preferences](https://learn.microsoft.com/en-us/windows/apps/develop/settings/settings-windows-11)
  document status locations, not guaranteed immediate effects of direct writes.
- [Overwolf capture-state API](https://dev.overwolf.com/ow-electron/reference/Overwolf-electron-APIs/recorder/interfaces/XboxDVRInfo/)
  distinguishes capture flags; no Overwolf library is used.
- [Powercfg](https://learn.microsoft.com/en-us/windows-hardware/design/device-experiences/powercfg-command-line-options),
  [CPU minimum](https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/options-for-perf-state-engine-minperformance),
  [Boost policy](https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/options-for-perf-state-engine-perfboostmode),
  [Boost enumeration](https://learn.microsoft.com/en-us/dotnet/api/microsoft.windows.eventtracing.power.processorperformanceboostmode?view=trace-processor-dotnet-1.0)
  and [USB suspend](https://learn.microsoft.com/en-us/windows-hardware/drivers/usbcon/usb-selective-suspend)
  inform the catalog and tradeoffs; hardware behavior varies.

Defender/Update/BitLocker removal, blanket service disabling, network resets,
timer/BCD/kernel tweaks, driver changes and forced memory cleaning are not imported.
Existing Cleaner, Repair and Services tools are reused rather than duplicated.
No external optimizer was installed/executed, no dependency was redistributed and
no new paid SDK or royalty was introduced.

## Background Apps and effect verification preparation — 2026-11-27

Read admission now differs from write admission. InspectCore may read the binary
value/absence despite a writer-admission failure, but returns an empty identity:
it cannot form a valid write or recovery receipt. ChangeCore still uses strict
ReadCore and unchanged owner/writer checks. No SID was admitted, no Registry rights
were added and no ACL was changed. The new Readable property is ignored in JSON,
retaining the existing receipt evidence representation.

The installed Release now shows 16 readable preferences and 15 preview-admitted
preferences on this laptop. Background Apps accurately shows absence of the global
flag, the readonly write block and the reason. A contextual button opens only the
existing Windows Installed Apps page. Its instructions explain the supported
per-app path and that changes made outside Nexalyt are not automatically journaled
or undoable by Nexalyt. Microsoft documents the supported per-app controls here:
[Windows background apps](https://support.microsoft.com/en-us/windows/privacy/windows-background-apps-and-your-privacy).
No Windows Settings changes were made during this review.

A collapsed verification-preparation section reads existing sources and produces a
specific proposal without applying, saving an authorization, changing a profile or
creating a second execution engine. On the real EXE it proposed Transparency 1→0
and active Balanced CPU maximum AC 100→99%, with DC 100% and minimum AC 5% held.
Every actual trial must be separately approved; originals must be freshly checked
and journaled before any effect. The preparation snapshot is not execution consent
or a substitute backup. It distinguishes stored configuration from effective UX/
power-policy behavior, and calls out possible same-plan reactivation as a separate
part of the future approved scope. Nothing was applied in this turn.

Evidence: artifacts/phase05d-background-20261127/ includes original screenshots,
UI text and VERIFICATION_PLAN.md. Installed UI DLL SHA-256:
8514DF6AF72B8EE91E5FCAC9095C81BA087CF6B0B51E1F2EAE288E6EE1BF0A5F.
Focused checks passed 20 tests; one optional owned-plan trial was skipped without
explicit setup. The new owned-key check proves visible readonly values/absence
cannot authorize apply or recovery and preserves the test value; no ACL change is
used even in that fixture. The real short EXE review performed reads/preparation
only. Independent readback retained missing GlobalUserDisabled, Transparency 1 and
active Balanced. UI/collector/powercfg all exited. Effect verification remains
pending owner approval; 05D is not closed.

## Owner-approved real preference and active-plan trials — 2026-11-27

The owner approved two separate reversible trials on the Explorer-launched normal
Release EXE. Each used the production preview, confirmation, durable original
receipt, apply/readback and recovery flow. No additional trial remains authorized.

- Transparency: actual DWORD 1 -> 0 -> 1. Journal Completed timestamps in
  Asia/Saigon were 23:33:44 and 23:34:41 (about 57 seconds). Independent reads
  confirmed both changed and restored values. Start was observed over the same
  background, but no clear visual difference was established. No Explorer restart,
  logout or additional preference-broadcast API was used. This qualifies stored
  preference/recovery, not its visible effect on this Windows build.
- Balanced CPU maximum AC: 100 -> 99 -> 100 percent, with explicit same-plan
  reactivation selected for apply and restore. Journal Completed timestamps were
  23:36:14 and 23:37:15 (about 61 seconds). ReactivatedSamePlan entries precede
  both completions. Independent powercfg readback confirmed AC 99 and DC 100
  during the trial. Final complete /qh output exactly matched its baseline;
  active Balanced GUID, DC, CPU minimum, Boost and other queried settings were
  retained. This does not prove an effective clock, power, temperature or FPS
  change: no controlled workload or sufficient comparable CPU sensor samples
  were captured. No performance improvement is claimed.

The optional same-plan reactivation defaults off, is explicit in both confirmation
paths and is restricted to the already-active plan. A full /qh signature masks
only the selected AC value; unrelated queried changes block the operation. It
uses the existing fixed System32 powercfg runner and journal, without a new API,
helper, driver, ACL change or general-purpose command path. Legacy receipts omit
this optional flag and retain their serialization when false.

Final independent readback at 23:37:38 confirmed Transparency 1, unchanged
Personalize ACL, unchanged active plan and an exact whole-plan query match.
Nexalyt, collector and powercfg were no longer running after normal close.
The interaction exceeded the proposed three-minute combined window: first apply
Completed to final restore Completed spanned about 3m31s, including the gap between
trials. UI handling also exceeded the earlier five-minute session target. The
values were restored and no trial was repeated; timing is not recorded as passed.

Release build passed with zero warnings/errors. Focused checks passed five tests;
one optional owned inactive-plan test was skipped without setup. Signature tests
retain DC/unrelated settings while masking only the selected AC field. Repository
and source-boundary checks passed. Evidence is local under
artifacts/phase05d-effects-20261127/ (snapshots, production journal audit, logs and
final UI screenshot). Installed UI DLL SHA-256:
1C1C5EA470635FC8650BF7873CC3755EEFE7B10848C73AE4DAA720BF219EAA3B.
Telemetry/collector were not replaced. Background Apps and its ACL remain untouched.

05D remains In Progress: actual configuration/recovery is verified for these two
items, while effective UX/performance behavior, other preferences and broader
hardware/Windows qualification remain open. No Phase 05 tag or push.

## Real effect observations — 2026-11-28

Two new separately approved trials used the already installed Release engine
SHA-256 1C1C5EA470635FC8650BF7873CC3755EEFE7B10848C73AE4DAA720BF219EAA3B.
A finite local controller calls the existing internal preview/change/recovery
methods; it is retained only as development evidence, not shipped or added as an
execution engine. No production writer, native API, dependency or privilege changed.
The preparation view now proposes observable Explorer extensions and a CPU50
A/B/A trial instead of reusing consumed Transparency/CPU99 grants. Its test rejects
absent original preferences, existing lower CPU caps and minimums above50.
Local Release build and focused preparation check passed; deployment of that
proposal-only UI update is not represented as an installed-build trial.

### Explorer effect: supported-scope pass

Original HideFileExt DWORD0 was saved to the protected production journal before
0->1; a fresh Explorer window's actual accessibility Name changed from
Nexalyt-effect-check.txt to Nexalyt-effect-check. After immediate restore0, a fresh
window's Name and foreground screenshot showed Nexalyt-effect-check.txt again.
Only the self-created harmless text file was observed. Content/associations were
not changed. No notification API, Explorer restart, logout or elevation was used.
The controller completed in30.76seconds; applied state lasted about17seconds.

The first launch from Codex was blocked by UntrustedWriter before mutation; an
independent read still showed0. Failed evidence was retained. Opening the controller
directly in Explorer admitted the existing journal checks; no guard/ACL was relaxed.
The changed-state screenshot captured the foreground controller-folder window,
not the queried Explorer-only target: it is NOT visual proof of the changed name.
The separate actual accessibility tree supplies that changed-state evidence.
The restored screenshot correctly captures the foreground owned folder.

### Power effect: response observed, workload attribution inconclusive

Balanced maximum CPU AC100->50->100; the same active plan was reactivated in both
directions, with protected original receipt/readback. Three one-thread in-memory
calculation phases lasted15seconds each. No affinity/priority change, game capture,
all-core stress or extra sensor/helper/driver was used. Complete trial54.51seconds;
apply Completed07:59:15, restore Completed07:59:34 Asia/Saigon. Each trial was within
its approved three-minute budget, and Explorer was restored before CPU started.

| Observation | A1 original100 | B limit50 | A2 restored100 |
| --- | ---: | ---: | ---: |
| Calculation batches/second | 1868.59 | 749.13 | 798.44 |
| Process CPU seconds in15seconds | 8.9375 | 6.140625 | 5.515625 |
| PDH reported frequency median MHz | 1996 | 1826 | 1978 |
| PDH relative processor performance median percent | 86.02 | 63.08 | 90.40 |
| Valid in-phase PDH samples | 15 | 15 | 9 |

Counter samples are joined by UTC event timestamps; the collector's displayed
phase label is not used to assign samples. PDH shows a fall and recovery consistent
with policy response, beyond stored-value readback. These aggregate Windows
counters are not per-worker effective clocks, temperature or package power.
The workload did NOT return near its baseline after recovery; CPU scheduling,
background load, JIT/runtime or core placement were not isolated. Therefore its
throughput difference is inconclusive, not a causal performance/FPS/saving result.
No additional trial was run to force a desirable outcome. CPU affinity or a new
controlled workload/sensor setup would need a new explicit scope if pursued.

### Recovery and limits

Independent final complete active-plan /qh matched the entire original query;
active Balanced GUID, DC, minimum, Boost and other queried parameters were retained.
HideFileExt returned0; all other Explorer Advanced values and its ACL matched their
baseline hashes/SDDL. Both production journal apply/restore pairs are Completed;
both power directions contain ReactivatedSamePlan. Controller process exited.
This does not prove every Windows runtime/overlay state or every catalog entry.

Evidence: artifacts/phase05d-real-effects-20261128/ contains originals, final
readback, bounded controller source/binary, blocked-launch evidence, events,
PDH samples, journal audit and screenshots/actual accessibility text. No private
contents were read or sent. 05D remains In Progress: Explorer behavior qualifies on
this laptop, CPU policy has observed counter response with inconclusive task effect,
and broader preference/hardware/performance qualification stays open. No tag/push.

## Owner-authorized conditional closure — 2026-11-28

One final review of the retained controller, raw measurements and production
journals found no demonstrated apply/recovery defect. Every phase used a separate
Task.Run without actual-core/thread residency records; PDH was aggregate CPU data.
The observation does not establish whether scheduling/core placement, concurrent
load or runtime compilation caused A2 drift. The runtime configuration did not
freeze tiered compilation; this is a potential confounder, not a proven root cause.
No new benchmark, system change, affinity change or sensor activation was performed
for this final review. Failed workload attribution is retained as a measurement
limit rather than treated as a Windows restoration failure.

With owner agreement, 05D v1 is Conditional Complete: the fixed supported catalog,
preview/consent, trusted history, original-state storage, conflict-checked writes,
Power Plan activation and conditional recovery work within the documented scope.
Actual Explorer behavior and exact actual Power Plan recovery have finite evidence.
Observed CPU clock response is not reliable proof of workload/FPS/power improvement;
that is not a requirement for the functional Power Plan editor. Other hardware,
Windows/OEM builds and broader preference effects remain unqualified. Background
Apps remains read-only where the writer guard rejects it. RAM/CPU/GPU inspection
adds no forced memory purge or unsupported hardware tuning.

Historical In Progress entries above retain their date-specific context. Carry
these limits into 05E; do not reopen CPU research merely to force matching scores.
No Phase 05 closure/tag/push. Phase 01–04 tags remain unchanged.


## Functional-depth increment — 2026-11-28

Catalog expanded to 38 fixed typed HKCU preferences and 10 AC power parameters. Explicit labels/target choices, exact original REG_SZ recovery and fixed Settings navigation replace binary-only assumptions. Existing native/ACL/UAC/receipt boundaries remain; no actual Windows setting was changed in this increment. See PHASE05-FUNCTIONAL-REVIEW.md for tested scope, real read evidence, sources and remaining HKLM/GPU/DC limitations. Phase 05 stays In Progress; no tag/push.

## Phase 05 follow-up: DC channel, 2026-11-28

The fixed Power Plan editor now exposes 10 AC and 10 DC choices using the same
GUIDs and executor. Receipt SettingId determines the source; no new receipt fields
or change to legacy AC fingerprints. DC masks only DC in fingerprints and full-plan
verification, preserves AC, validates the selected channel and its CPU min/max,
uses fixed /setdcvalueindex and restores the original selected value. Preview and
restore confirmations identify the source. No automatic profile adds DC permission.
Release build passed; 10 tuning tests passed, including supplied DC parser/masking,
untouched-AC checks and invalid-target rejection. No actual plan was changed or
owned plan created. Runtime DC apply/restore remains unqualified.

HKLM tweaks and per-application GPU editing are NOT implemented by this DC
increment. They remain active follow-up scope; Phase 05 stays In Progress, no tag/push.

## HKLM and per-application GPU increment — 2026-11-28

Implemented supported function; Phase 05 remains In Progress, no tag/push.
- HKLM: fixed LongPathsEnabled and HiberbootEnabled entries in the approved tweak
  table. Both are explicit Expert choices, not default presets. Existing keys only,
  protected machine ancestors and the same strict snapshot/value checks. Optional
  installed UAC helper authenticates parent PID/start/session/image and pipe peer,
  accepts only fixed catalog IDs, prepares without writing, waits for durable
  original/Started + COMMIT, then verifies value and exit; parent reads back again.
  Cancellation/timeout/error is not Completed. No arbitrary path, command, key
  creation/deletion, ACL/Defender/service change or automatic reboot.
- GPU: one compact existing-page entry for choosing a local .exe and Windows
  default/power-saving/high-performance preference. Normal user only, no driver
  tuning/injection/application execution. Known per-user string format only; edits
  just the exact GpuPreference field and preserves other fields/order, including
  similarly named fields. Duplicate/unknown GPU tokens/types/formats are refused.
  Preview/confirmation, protected journal, exact original string/absence restore,
  executable SHA-256 and configuration conflict/readback checks are implemented.
  No key creation; Windows Graphics Settings is the supported fallback. Changes
  made manually there are external/unverified, not covered by Nexalyt Undo.
- Bounds: 256 MiB executable hash budget, 1,024 values/key, 2,048-char known string
  and 2,800-char receipt. No always-on polling. Unknown/changed/untrusted targets
  remain untouched. Registry compare/read/write is not an atomic CAS against other
  programs; same-account/admin interference remains outside a zero-race guarantee.
- Test scope: GPU value create/change/exact restore/conflict/app-change cases use
  a newly created HKCU fixture and a fake .exe byte file (never executed). Existing
  catalog roundtrip includes machine definitions on an owned HKCU fixture; it is
  NOT actual HKLM/UAC qualification. No real Windows preference/app/driver changed.
  UAC helper handshake/refusal/cleanup and real GPU selection effect still require
  a separately scoped owned-HKLM/real-app trial. No actual helper exit is claimed.
- Release builds passed, zero warnings/errors. Broad regression: 1,121 passed after
  extending the fixed URI test for Graphics Settings. Final targeted suite: 14
  passed after the exact-field preservation/bounds fix. Earlier URI test failure
  retained. One optional owned Power Plan test excluded without its setup.
- New GPU schema is a compatibility implementation, not a published stable setter
  API. Opening another app's exe only hashes/inspects it; GPU effectiveness must be
  checked after user restarts that app. No FPS, power-saving or hardware assignment
  claim follows from Registry readback alone.
Evidence: artifacts/phase05-machine-gpu-20261128. Existing UI stays; one local GPU
entry/dialog added. Source pins/manifest reviewed; no new native import/dependency.

## Owned HKLM/UAC and per-app GPU qualification — 2026-11-28

Owner authorized owned targets only; real Windows/app preferences stayed out of
scope. Installed Release DLL SHA-256:
51E7B1C1399F49AFA543736415D4FD000A19FD42E515CBF9F2AFF64959B0C479.

- Added explicit `--owned-machine-gpu-trial <GUID>` role, before normal UI/Live.
  It requires in-app confirmation and owner UAC, uses the same installed machine
  helper peer/account/PID/start/session/image authentication and ChangeCore, but
  only a fixed generated HKLM Software leaf. No arbitrary elevated path/command,
  ACL modification, production tweak key, power setting or driver operation.
  Original/control snapshots precede COMMIT; parent independently checks applied
  and restored states before permitting cleanup. Failures preserve evidence;
  matching self-applied state is restored in the helper finally block. It never
  blindly overwrites an external edit. Cleanup is nonrecursive on the owned leaf.
- First Explorer attempt stopped at JournalPlanInvalid before helper/GPU work.
  Fixed the trial fingerprint to the required 64-character hash. Failed report
  retained; next attempt used a new GUID (no reuse of the failed folder).
- Owner launched corrected Release via Explorer. Actual HKLM helper/UAC PASSED:
  generated LongPathsEnabled test value 0 -> 1 -> 0, exact original read back by
  parent and child, Keep control unchanged, own leaf removed. Held helper kernel
  exit code 0. Independent ordinary-user host readback confirms key absent and
  no Nexalyt process remains. Real LongPathsEnabled/HiberbootEnabled not changed.
- Actual production UserGpuPreferences writer PASSED for a copied Nexalyt.exe
  only, never executed: power-saving (1) and high-performance (2), persisted
  receipt reopened, original absence restored after each; all other preference
  names/types/values fingerprinted unchanged. Independent host readback confirms
  copied-exe value absent. Copy/source hashes match; executable retained with the
  local trial report for evidence. This is stronger than the previous fixture
  key test, but proves preference handling, not physical GPU or FPS effects.
- Build zero warnings/errors; final focused tests 14/14, no skips. Includes fixed
  trial leaf and rejected request guards without invoking Registry/UAC. Initial
  restricted-process fixture failures (access denied) retained; host-user rerun
  passed. Preflight 309 source files. No new dependency/native import, UI redesign
  or change to normal startup. Existing tags unchanged; Phase 05 stays In Progress.
- Limits: production Windows tweak locations/effect and per-game physical GPU
  assignment remain untested because they require separately scoped real changes.
  New helper UAC-refusal/disconnect/timeout paths were reviewed, not induced in this
  successful runtime. No blanket fault/compatibility qualification or speed claim.

Evidence: artifacts/phase05-owned-machine-gpu-20261128, corrected trial
`d964d79423af4bd08c5b681ab4453168`; independent-host-readback.json and
trial-id-v2-result.json. The earlier restricted readback had null GPU visibility;
use the separately retained host-user readback for actual HKCU verification.

## Real GPU adapter and HKLM effect qualification — 2026-11-28

Owner explicitly approved two separate finite effects, with saved originals and
immediate restoration: GPU preference on an owned probe and real LongPathsEnabled
1 -> 0 -> 1. No Fast Startup/game/driver/service/power/security change or reboot.

Implementation uses the existing product GPU writer, protected journal and typed
HKLM helper. The explicit pre-UI development role is
`--real-gpu-hklm-effect-trial <GUID> <probe>`, with an in-app scope confirmation.
Only an exact SHA-256-pinned locally built native probe is accepted/copied into a
new private account-owned folder; bytes are held read-only throughout the trial.
Each observation launches a fresh standard-user process. It creates a default
hardware D3D11 device (no explicit adapter, selection export, shader/render load)
and reads the actually selected DXGI adapter, or opens an existing owned marker
with plain CreateFileW and a longPathAware manifest. No extended path prefix.
The probe has no Registry writer/network/game operation. On timeout only that held
owned read-only probe may be ended; no UI/servicing/game process is targeted.
No new product dependency/collector/native import; probe source/manifest/build
artifacts are retained under artifacts/phase05-real-gpu-hklm-20261128.

Actual Explorer-launched Release results on this hybrid laptop:

| Observation | Actual result |
| --- | --- |
| GPU original Windows default | Intel UHD Graphics, vendor 8086, device 468b |
| GPU power-saving, preference 1 | Intel UHD Graphics, same LUID |
| GPU high-performance, preference 2 | NVIDIA RTX 4060 Laptop GPU, vendor 10de, device 28e0, different LUID |
| GPU restored original/default | Intel UHD Graphics, original LUID |
| LongPaths original DWORD 1 | Read the owned 370-character path, marker N verified |
| LongPaths temporary DWORD 0 | Same probe/path refused, Win32 error 3 |
| LongPaths restored DWORD 1 | Same probe/path readable again, marker N verified |

GPU original absence was restored after each setting; other preferences' exact
names/types/values fingerprint stayed unchanged. Independent host-user readback
confirms the owned value absent. Both actual HKLM production operations have
Authorized/Started/Completed entries with saved original 1 and matching key
identity. Independent final readback is DWORD 1; Fast Startup stayed DWORD 1.
Parent verified both helper success exits; independent final process inventory
shows no Nexalyt/helper/probe remaining. No other Windows setting was changed by
the trial. The private fixture/marker/probe and protected receipts are retained.

The raw runner result is deliberately retained as Unverified: it initially only
accepted long-path error 206, while this machine returned error 3. Recovery still
ran successfully in finally. A separately authorized read-only continuation used
the exact same hash-pinned probe after restoration and read the marker successfully.
There was NO second configuration-toggle trial. The final classifier accepts error
3 only in the disabled middle observation bracketed by successful enabled reads;
it rejects unrelated access errors and missing marker validation. A focused test
covers those cases. Raw output was not rewritten as a successful runner result;
qualified-evidence.json links the observations and independent readback honestly.

Release used for actual writes: DLL SHA-256
4B6441F38FB195DA96DB4DAC2A8B41E3497690ADC914D262CA83CE7A0462561E.
Final built/installed classifier-fix Release SHA-256:
4573CBAFF1952A80DFE75E687AC60B014A560B35D62631D794CFFF9E851A4994.
Native probe SHA-256:
E9822B55285BE393B0B805322B7AC64BB2D66437229D3FD2C00CF98E15F059A1.
Build zero warnings/errors; final focused suite 15/15, no skips; source preflight
310 files. Only the already-approved two actual effects were exercised.

Limits: proves GPU selection for this default-adapter D3D11 probe on this laptop,
not every game/API/driver or applications that choose an explicit adapter. Proves
Long Paths behavior for this fresh opt-in Win32 process, not every application or
cached existing process. Fast Startup boot effect, refusal/disconnect/timeouts and
performance/FPS/power improvements remain unqualified. No extra real mutation or
benchmark is required to repeat these positive results. Phase 05 remains open.
