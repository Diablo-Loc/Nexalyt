# Phase 05 — Advanced Optimization v1

**Conditional Complete · 28/11/2026 · Asia/Saigon.** The owner accepted the
supported v1 scope and recorded conditions, authorized a local completion tag,
and directed the next work back to Phase 04. This is not universal Expert/Revo
parity, proof of acceleration, or Commercial Release acceptance.

Tag: `phase05-advanced-optimization-v1-conditional-complete` at the completion
documentation commit. Verified functional source: `28acb26`; this handoff changes
documentation only. Existing Phase 01–04 tags are preserved. No push.

## Delivered supported scope

- **Deep Storage:** bounded read-only local drive/folder analysis, ranked observed
  files/folders, classification and gaps/cancel/partial results; selected supported
  files use the shared preview/confirmation/held-handle Cleaner. Protected entries
  and folders remain readonly. No large-folder-equals-trash assumption.
- **Advanced Uninstaller:** Windows/vendor uninstall first, bounded before/after
  evidence, selected file residue and correlated HKCU/HKLM values; encrypted backup
  and state-matched recovery. Before-uninstall checkpoints survive reopening within
  30 minutes. No arbitrary UninstallString or app-folder removal.
- **Services & Autoruns:** inventory, selected service startup configuration and
  Start/Stop with dependency/trigger checks, user-curated Balanced/Gaming profiles,
  supported HKCU Run and current-user task enable/recovery. No universal disable list.
- **Tweaks / Power / GPU:** 40 fixed HKCU/HKLM preferences, existing plans and ten
  AC plus ten DC parameters, per-exe Windows GPU preference; preview, explicit
  consent, exact original state, conflict checks and conditional restoration.
  Expert access does not bypass missing rights, unsupported values or trust guards.
- **Smart Optimize:** extends the existing Windows Refresh page with saved explicit
  profiles, shared progress/history and supported opt-in Temp/Game Mode/plan/service
  actions. No second engine or implicit authority for all advanced tools.
- **History:** one account-protected durable maintenance journal and existing History
  area. Fixed direct sidebar History failing to load after restart. Restoration is
  only promised for actions that actually retain a supported original/backup.

## Evidence at handoff

- Approved WPF UI retained. Final installed/build DLL SHA-256:
  `DDFF0E5CB42427F3F865C672D16E3971B43B0FB7622BCBB0257C6A38BD03112B`.
- Product Release build: zero warnings/errors. Correct development-test-build full
  regression: 1,123/1,123 pass, no skips. After the local History fix: 49 focused
  tests pass plus actual Explorer-context UI recheck. Earlier product-build legacy
  hidden-history assertion failures are retained and explained; full verify/lint
  is not claimed because repository-wide historical formatting debt remains.
  Optional owned inactive-plan mutation was excluded without its setup.
- Real final UI read applications/services/startup/tasks/tweaks/AC/DC. Read-only
  Smart Optimize reported Partial honestly, deleted nothing, changed no config and
  persisted its result. Direct sidebar History after reopening loaded earlier
  apply/recovery records and that result; saved read-only scope remained unchanged.
- Actual owned app/file/Registry/service/task trials and current fixtures exercised
  apply, persisted receipts, recovery, conflicts and retained controls. Final owned
  HKLM/GPU trials restored state, removed own keys/values and confirmed helper exit0.
  Final close left no Nexalyt/helper/probe process.
- Separately owner-approved real effect trial showed Intel UHD -> RTX 4060 -> Intel
  UHD for an owned default-adapter D3D11 probe. Real LongPathsEnabled 1 -> 0 -> 1
  changed the same owned 370-character path from readable -> blocked -> readable.
  Original DWORD1 restored; Fast Startup unchanged. The raw trial's error3 versus
  expected error206 classification failure is retained; recovery still completed,
  independent read-only follow-up confirmed behavior, and the classifier was fixed.
  No repeat configuration change or FPS benefit was needed/claimed.

Detailed evidence: [functional review](PHASE05-FUNCTIONAL-REVIEW.md), module
05A–05E documents, and local artifacts under `artifacts/phase05-v1-final-review-20261128`
and `artifacts/phase05-real-gpu-hklm-20261128`.

## Conditions carried forward

1. **UAC faults:** actual refusal/disconnect/timeout remains unqualified. Both owner
   attempts intended for refusal selected Yes and completed; they cannot be counted
   as refusal evidence. Cancellation handling is present, but no fabricated pass.
2. **Compatibility/effect:** new DC parameter effects, Fast Startup boot behavior,
   broad Windows/OEM/driver/game/filesystem coverage and cached/explicit-adapter app
   behavior remain unproven. Stored-state verification is not an FPS/speed claim.
3. **Storage/uninstall scope:** rankings retain at most 200 files/200 folders, not
   an exhaustive tree/snapshot. Uninstall checkpoints are bounded samples, not app
   backups; Store/vendor/COM/shared ownership coverage is incomplete. Streamed file
   backups count encrypted overhead against a 4 GiB store/plan quota and require
   free-space reserve. Recovery does not recreate removed parents, original ACLs/
   file IDs or reinstall an application; conflicts/unsupported targets are refused.
4. **Restricted targets:** system/security/unknown/high-privilege/shared services,
   unsupported autorun mechanisms and broad policy/vendor tuning packs remain
   readonly/absent. No RAM purge, OC/undervolt, driver/timer tweak or blanket presets.
5. **Resources/security context:** endurance, complete CPU/RAM budgets and a broad
   platform matrix are not qualified. Tool-launched contexts may be refused by the
   journal trust guard; normal Explorer launches were verified. No ACL/security
   relaxation was used to manufacture passing evidence. Concurrent external edits
   are detected where supported, not made globally atomic.
6. **Automation/Undo:** automatic scope remains explicitly selected and limited.
   Permanent deletion, vendor uninstall and Windows servicing have no blanket Undo;
   per-task partial/failed/unverified results are preserved.

These conditions are accepted v1 limits and backlog, not permission to weaken
guards or silently add system changes. New real effects still require owner scope.

## Next work: deepen Phase 04

Preserve its approved four maintenance pages and reuse existing executors/history.
Review actual Safe Cleaner/cache/Bin, Repair and Startup workflows and their known
limitations before selecting the next useful increment. Begin with read-only or
owned-fixture checks. Real deletion/repair/startup or other system changes need
their explicit scope/consent. Do not rebuild Smart Optimize/Uninstaller in parallel,
move existing tags, start Phase 06 or treat this handoff as release/push authority.

## Advanced depth candidate · 08/12/2026

Current owner scope: full observed-file search, explicit application-data scopes,
and selected administrative residue operations. Storage now writes session-only
metadata into a private DeleteOnClose index (512 MiB maximum), searches/sorts all
indexed files and pages 200 rows at a time. Continuation advances the filesystem
cursor; search does not reread source files. Traversal time/depth/entry/access gaps
remain explicit. A disk/index write failure stops admission rather than silently
losing observed records. Folder totals are observed logical metadata, not unique
physical allocation or a promise of full disk coverage.

Before uninstall, users may explicitly add up to eight non-overlapping private
application folders under Local/Roaming AppData or ProgramData. Shared/system and
credential roots remain excluded. No publisher/name heuristic establishes ownership;
the user confirms the scope. Before/after unchanged metadata and fresh registration
absence are required. Checkpoints preserve the scopes; new/modified/unobserved files
remain unselected. The 4,096-file evidence sample and 2 MiB checkpoint are still
bounded and must not be described as exhaustive application residue coverage.

Selected supported residue files can request the existing same-account broker for
preview/delete/restore when DELETE access requires elevation. A new fixed helper
uses the existing peer PID/start/session/install checks, bounded framing, scoped
40-file plans, held identity/ACL/reparse/stream checks, encrypted streaming backups,
journal and CreateNew hash-verified restore. Default cleanup/journal access still
requires a normal token. No new native import, dependency, ACL repair, recursive
folder deletion, arbitrary command or automatic Windows tweak was introduced.
Shared readers remain rejected for private backup reads; restored ordinary targets
may have read sharing while retaining trusted-writer checks. The unchanged existing
service-test source pin was synchronized with its baseline canonical content.

Build: zero warnings/errors. Relevant regression selection: 122 passed, no skips;
doctor, repository/tooling and 27 packaging checks passed. Installed rc.7 isolated
qualification remains pending; this candidate is not yet accepted or released.

## Advanced depth verified local candidate · 08/12/2026

Installed 1.0.1-rc.8, functional source 7c23c601e9fc00f2ddc0faae5e6cf6805d83048b,
DLL SHA256 CEF6411CC270C80C6A870E27ED2F445CB059F0DB2DD95CE34E1E58B98027DC6A.
The fresh owned installed trial completed with AllConfirmed=true and a confirmed
held-process exit code 0. The exact DLL ran the registered fake uninstaller,
reloaded its before-uninstall checkpoint, verified registration absence, backed
up/deleted/restored ordinary residue, and previewed/deleted/restored one protected
ProgramData data file through the existing same-account broker. Content hashes
matched after restore. Storage reached 4,501 unique files through all indexed
pages, found the tiny selected file through global search, deleted exactly that
one owned byte through preview/execution and retired the consumed result.

Independent postcheck matched all 4,506 other initial owned file hashes, the
protected ProgramData hash and absent fake registration. No installed Nexalyt or
owned helper process remained. No real app was uninstalled, no user data was
deleted, no Windows setting/tweak was applied. Fresh trial folders, backups and
receipts remain as evidence; no broad cleanup or ACL repair was performed.

Relevant regression selection: 122/122 passed; final compact UI/copy follow-up:
28/28 passed. Builds had zero warnings/errors. Doctor, repository/tooling and
27 packaging regressions passed. CUA observed storage/uninstaller layout,
expanded data scope and normal close; final rc.8 storage options/folder picker
opened and cancelled normally. Entering the native picker path could not be
automated (element unavailable in cached app state), so that full click-through
is not claimed. The same exact installed model/executor fixture is confirmed.

Supported functional v1 scope is ready for owner review, not universal disk/app
coverage or proof of performance gains. The previous section explains access,
512 MiB index, scan budgets and 4,096-file uninstall-evidence limitations.
Other services/tasks/WinUtil functions retain their earlier finite qualification;
this increment did not apply real host service/task changes or WinUtil tweaks.
Receipts: artifacts/advanced-depth-rc8-20261208-01/qualification-summary.json
and installed-trial-result.json. Prior rc.7 trial remains separately preserved.
No merge/push/tag/public release.
