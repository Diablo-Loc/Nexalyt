# Phase 05 — functional-depth review (2026-11-28)

**Current status: Phase 05 v1 — Conditional Complete, owner accepted 2026-11-28.**
See [completion handoff and carried limits](PHASE05-HANDOFF.md). Dated increment
sections below preserve their original evidence, including earlier pending/in-progress
status; this owner decision supersedes those statuses without rewriting the results.
No push; existing Phase 01–04 tags unchanged. Next work returns to Phase 04 depth.

| Module | Working scope retained | Important limits / next functional work |
| --- | --- | --- |
| Deep Storage | Bounded metadata traversal of selected local drives/folders, large-file/folder rankings, partial/cancel states, selected-file preview and shared held-handle cleaner | Top 200 files/folders retained; displayed tree is that sample, not an exhaustive tree. Folder/protected deletion stays disabled as owner accepted. No whole-volume snapshot/resource guarantee. |
| Advanced Uninstaller | Before/after evidence, selected backed-up file residue, correlated HKCU/HKLM values, authenticated existing UAC and conditional recovery | Windows/vendor handles uninstall. No universal Revo parity, COM/shared subtree deletion or arbitrary app-data guessing. New protected checkpoint resumes across close within the original 30 minutes; renewed checks still required. |
| Services & Autoruns | Local service inventory/configuration/Start/Stop, dependency and trigger checks, saved selected Balanced/Gaming plans; supported HKCU Run and current-user least-privilege task enable/restore | Critical/system/security/unknown/high-privilege/shared targets remain readonly. Not all autorun mechanisms are editable. No universal service-disable list. |
| Windows Tweaks | 40 fixed HKCU/HKLM preferences, explicit per-setting targets, DWORD/discrete numeric REG_SZ, preview/consent, original state, conflict detection/readback/conditional recovery | Not arbitrary Registry editing. Unknown type/value/build/ACL or missing key is readonly. Runtime/logon effect and policy overrides are separate from stored-value verification. Two explicit machine settings are supported; broad policy packs remain absent. |
| RAM / CPU / GPU | Existing Sensor Engine / Hardware Monitor and Gaming Lab; CPU/power settings; per-app Windows GPU preference with preview/original/restore. Actual owned D3D11 probe switched Intel UHD -> RTX 4060 -> Intel UHD | No RAM-cache purge, overclock/undervolt, timer driver, vendor driver tuning or measured FPS promise. Default-adapter probe evidence is not all-game/API compatibility. |
| Power Plan | Existing plan switch and 10 AC and 10 DC parameters, source read, typed ranges, min/max constraints, original AC/DC/config fingerprints and exact conditional recovery | The selected AC/DC channel changes while the other is preserved. OEM/Power Mode/firmware can override effect. New four parameters have real read evidence; no real mutation/effect qualification this increment. |
| Gaming Optimization | Existing per-option Game Mode/capture preferences, selected power plan and user-built service profile; existing benchmark comparison | No universal FPS preset or automatic game intervention. Larger game-specific profiles are not present. |
| Smart Optimize | Existing Windows Refresh saved profiles, opt-in Temp/Game Mode and separately confirmed existing plan/service profile, shared progress/history/cancel/results | Does not implicitly grant new catalog tweaks, residue, Bin/cache, Repair, startup or GPU changes. Expert is explicit selected scope, not a blanket optimization script. |

## Implemented in this increment

- 16 -> 38 preferences: privacy/advertising/speech/typing, Explorer hidden files
  and start page, UI/taskbar/notifications, Snap, menu/keyboard repeat settings.
- Selection labels express actual meanings (e.g. Hidden=1/2, HideFileExt=0/1,
  dark/light and left/center); indices are mapped to catalog values. No unsupported
  existing value is silently coerced into the allowed range. REG_SZ originals
  preserve exact spelling as well as type, including leading zeros. External edits,
  wrong kind, unknown target and wrong value name are refused. Legacy binary
  receipt serialization stays compatible, including its original Display strings.
- Each selected preference opens its fixed Windows Settings URI. No URI/script is
  accepted from user data. The product Verification panel now reads current state
  and explains how to compare the selected function; it no longer proposes the old
  developer CPU 100->50 trial. Historical supplied-data proposal helper/test is
  retained for prior evidence, with no runtime caller.
- Power options add PCIe link saving, disk idle timeout, CPU energy preference and
  cooling policy. Existing protected powercfg process/arguments/timeouts and AC
  writer are reused; DC, helpers and privileges are unchanged. Receipt validation
  also rejects an out-of-range original AC value before any restore.
- Uninstaller checkpoints use the existing DPAPI CurrentUser hash-chained journal:
  at most 200 file samples, 512 registry observations and 128 KiB serialized metadata,
  <=82 bounded URL-safe encoded segments. Generation is ordered under the existing
  journal lock. Missing/mixed parts, wrong hash/schema/scope, duplicate indices,
  incomplete newest generation or age >30 minutes cannot resume an older authority.
  The sample is not an application backup or permission to delete. Reopen performs
  the same registration/overlap/file/registry checks; verified residue transitions
  update the checkpoint. Existing file/value backups and recovery are unchanged.

## Evidence

- Release builds: zero warnings/errors. Broad related regression before checkpoint:
  1,113 passed. After checkpoint: 1,115 passed, no failed/skipped cases. The optional
  explicitly owned inactive-plan test was excluded because no trial plan was created;
  a related run explicitly reports that test skipped, not qualified. Final bounded
  encoding/200-sample, navigation and type-safety suite: 5/5 passed; final filter/binding suite: 3/3 passed.
- Actual read-only control using the built product assembly: 38 preferences read,
  35 writer-admitted by current guard; Background Apps, Aero Peek and Search stay
  readonly. All 10 power options returned AC/DC. Active plan unchanged. 1.53 seconds
  for the combined control, not an app CPU/RAM/endurance qualification.
- Owned-only tests exercise present/absent/string/DWORD originals and recovery,
  exact string spelling, wrong-type/value/name/external-edit refusals, persisted
  reload, changed-file refusal, expiration and interrupted-generation refusal.
  No real user application was installed/uninstalled/cleaned or configuration changed.
- The restricted first test launch failed Registry/journal admission; normal-account
  execution outside that restricted launch passed. No ACL/guard was weakened.
- Artifacts: artifacts/phase05-functional-depth-20261128. Upstream download and
  preliminary controller build failures are retained; they are not passing evidence.

## Source decisions

WinUtil reference pinned to 70c23c80641d7370532af2f619b2842658600842 (MIT).
Catalog registry facts were selected individually; executable scripts, default
reset values and bundled destructive/privacy/service packs were not imported.
MIT notice is retained in docs/SOURCES.md. optimizerDuck README/license were
consulted for scope; GPLv3 implementation code was not integrated. Microsoft
Power Policy/PerfEnergyPreference/StorNVMe/SystemParametersInfo documentation
supports the relevant ranges and cautions. No new external runtime component.

Keep Phase 05 untagged. Broad HKLM policy controls, per-app GPU controls, wider
vendor/app/task coverage and effects on other Windows/OEM builds are genuine
remaining scope/qualification, not hidden behind a claim of universal completion.

Final functional fixes observed in installed WPF: 38 rows and the selected
keyboard-repeat value/type-specific description render correctly. Review found
an existing search-placeholder notification defect; fixed property notifications
and accent-insensitive Vietnamese/name/ID/path matching. No new page/layout was
introduced. The existing Deep Storage Open Folder action was routed through the
common navigation helper: local-source validation, protected fixed Windows
Explorer path/lease, one argument and no shell/elevation. Folder navigation rejects
missing, UNC and ambiguous short sources in fixtures without launching Explorer.
The final source preflight retains exact reviewed pins, not a broad exemption.

Oversized continuation metadata is reduced within the same sample bounds, with exact retained file/Registry counts in the saved and current scope note; it does not silently claim a full snapshot or block the ordinary RAM comparison merely for size. Reopened items outside that retained sample remain unsupported. A 200-file/large-Registry Unicode fixture verified this bounded case. The final checkpoint-delivered suite rechecks both persistence cases after this refinement.

Delivered Release UI DLL SHA-256: 839ED5D590A918889D644BC4B1156556553C629232AE21AD7BF352677E8AEA4D. Installed file matched after backup/replacement; telemetry/collector files were preserved. The last WPF filter observation preceded only checkpoint sample-size reporting refinements, whose exact-source owned tests passed.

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

Final installed Release DLL SHA-256:
45ED77410FA469283F291941851741514133FDAEDE02C894FCB66504053A17B5.
Actual EXE review showed 40 catalog choices and the GPU modal; selector text and
scrollbar now use the existing dark theme resources. No app was selected/applied.
This Codex-launched context refused protected history access; the guard was kept
and the modal reported the limitation. Owner-Explorer writer context and the new
HKLM UAC handshake/exit remain to be qualified; no real change was attempted.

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

## GPU/HKLM actual effect result — 2026-11-28

Owner-approved finite trial now demonstrates physical adapter selection for an
owned default-adapter D3D11 probe: default/Power Saving Intel UHD, High Performance
RTX 4060 Laptop GPU, restored default Intel UHD. GPU original absence and other
preferences verified. Real LongPathsEnabled 1 -> 0 -> 1 changed the same owned
370-character path from readable -> refused (error 3) -> readable. Exact original
DWORD 1 restored, both production journal operations Completed, no helper/probe
remaining; Fast Startup unchanged. Raw trial initially marked Unverified because
its classifier expected error 206; recovery succeeded and an independent read-only
post-restoration probe completed the evidence. Raw result retained, classifier
fixed/tested; no second configuration change was run. Release build clean, 15/15
focused tests; final installed DLL hash
4573CBAFF1952A80DFE75E687AC60B014A560B35D62631D794CFFF9E851A4994.
See docs/PHASE05D-TWEAKS-PERFORMANCE.md and evidence in
artifacts/phase05-real-gpu-hklm-20261128. This qualifies the stated probe/Win32
behavior, not all games, Fast Startup or an FPS benefit. Phase 05 stays In Progress;
no tag/push, existing UI and Phase 01-04 tags preserved.

## Final v1 review — 2026-11-28 (owner acceptance pending)

The owner requested a bounded final review, not another feature expansion. All
Phase 01–04 tags and approved UI are preserved. No real Windows configuration or
existing app/service/task was changed in this review. Do not mark Phase 05 closed
or create its tag until the owner accepts the supported v1 scope and limits.

- Exact-build Release UI read 301 Win32 app registrations, 316 services plus 13
  metadata gaps, seven startup items, 176 tasks, 40 preferences (37 writer-admitted)
  and the existing Balanced plan. Selected CPU maximum returned AC100/DC100 without
  applying. Empty/unsupported selections kept mutation controls disabled.
- Smart Optimize reopened its saved read-only scope: Temp unchecked, advanced task
  authority absent. One actual read-only run observed 1,622 Temp entries, reported
  Partial for bounded/gapped inspection, zero deletion/configuration effects, and
  persisted its result. The ~-0.02 MiB volume-space observation was explicitly not
  attributed to cleanup. No profile was saved or mutable task enabled.
- Maintenance History from the existing page displayed persisted GPU apply/restore
  receipts and the new Auto Maintenance Partial result. Reopening directly into
  sidebar History exposed a real lazy-load defect: maintenance history was only
  fetched after visiting maintenance tools. Fixed selection handling to read the
  existing journal on History entry and avoid duplicate load on ordinary tool
  navigation. No journal/ACL/store/schema rewrite or relaxation of the reader.
- The final tool-launched EXE verified that direct History now attempts loading and
  displays the explicit guard refusal for an untrusted launch context instead of
  an unexplained empty table. Explorer-context positive recheck is recorded below.
- Owner twice accepted UAC while the requested trial intended refusal. Both actual
  owned-only trials Completed: HKLM test 0->1->0 with control unchanged, generated
  key removed and held helper exit0; GPU copied-exe values applied/restored with
  durable receipts reopened and other preferences unchanged. Independent host-user
  readback confirms both owned keys and values absent. This is positive UAC and
  recovery evidence; it is NOT actual UAC-refusal evidence. No third repetition.
- The owned-trial reporter now maps an actual 1223 refusal to Cancelled and reopens
  protected cancellation history, verifying no owned key was created and skipping
  GPU. This branch is implemented/reviewed but was not reached by those two runs.
  Production refusal handling already returns Cancelled; no false passing claim.
- Full current regression on the correct development test build: 1,123/1,123 passed,
  zero failed/skipped. Initial product-build run retained: 1,120 passed/3 legacy
  history assertions failed because they assume hidden history projection remains
  active. Five related cases passed with the correct test build; the correct full
  suite then passed. No assertion removed or production projection weakened.
  One optional owned inactive Power Plan trial was excluded without its setup;
  neither this exclusion nor fixtures qualify new real AC/DC mutations.
- After the local sidebar-history fix: final product Release build zero warnings/
  errors; 49 focused maintenance/storage/uninstall/file-recovery/tuning/GPU tests
  passed. New tests use only owned data; conflict/new-content/corrupt-backup/wrong-
  kind/readonly/expired-checkpoint cases remain covered. Full suite predates only
  this local navigation fix, whose actual render/error routing was checked.
- Build/deployed DLL SHA-256:
  DDFF0E5CB42427F3F865C672D16E3971B43B0FB7622BCBB0257C6A38BD03112B.
  Telemetry/collector files were not replaced. Source-manifest preflight passed;
  repository-wide legacy formatting debt means full verify.ps1 is not claimed.

Remaining qualifications are explicit: physical UAC decline/disconnect/timeout,
new DC parameter effects, Fast Startup boot behavior, broad vendor/game/OEM/Windows
coverage, long-duration/resource budgeting, whole-volume exhaustive storage and
universal uninstall/autorun coverage. They do not become invented performance
claims or silently enabled broad tweaks. Supported-scope v1 is presented for owner
Conditional Complete approval, not universal Expert/Revo feature parity.

Evidence: artifacts/phase05-v1-final-review-20261128. Initial misleadingly named
actual-uac-cancel.json is retained unchanged and duplicated with the accurate
actual-owned-roundtrip.json name; it contains Completed, never a refusal result.

Final Explorer-context observation on the history-fix Release: the owner opened
EXE directly, and selecting sidebar History before visiting any maintenance page
loaded the existing GPU apply/restore, owned HKLM Completed and Auto Maintenance
Partial records. This confirms persistence and fixes the missing-load behavior.
Opening Maintenance then showed the same read-only saved scope, Temp unchecked;
no mutable permission was saved. Closed normally after this review. The earlier
Codex-context guard refusal is preserved as a distinct tested limitation, not
misreported as lost data. Actual UAC refusal remains unqualified because both
owner-operated attempts selected Yes. No further trials are required for this
bounded handoff; the owner can accept this explicit condition or request a later
manual refusal check. Phase 05 has not been marked Conditional Complete by code.
