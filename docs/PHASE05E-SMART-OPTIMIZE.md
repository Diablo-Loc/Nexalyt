# Phase 05E — Smart Optimize v1 functional handoff

**Owner acceptance update — 2026-11-28:** Phase 05 v1 is Conditional Complete in
its supported scope. See [handoff and limits](PHASE05-HANDOFF.md). Pending/open
statements in the dated increment history below are retained as historical context;
this decision supersedes the overall phase status, not its evidence limits.

Updated 2026-11-28. Functional delivery and owner-approved UI are in final review.
Earlier polish instructions below are historical and superseded by the accepted
UI section. Phase 05 is not tagged, pushed or finally accepted by this handoff.
05D v1 is Conditional Complete at d210b53; CPU effect research is closed for v1.

## One existing workflow

Smart Optimize extends Windows Refresh / Auto Maintenance. It retains the same
page, four progress slots, scanner, Cleaner, task executors, protected maintenance
journal and History/recovery area. No second optimizer, collector or history store.

| Profile | Supported intent | Default authority |
| --- | --- | --- |
| Chỉ kiểm tra | Read supported Temp metadata and show results | No deletion or configuration changes |
| Cân bằng | Optional bounded Temp maintenance | Temp requires explicit selection and saved scope |
| Gaming | Optional Temp, Game Mode, selected existing plan and saved service profile | Each task opt-in; selecting profile alone grants nothing |
| Expert | Same explicit task selection with existing advanced tools | No blanket service/tweak list or additional privileges |

Profiles describe user-selected scope, not precomputed performance improvements.
Gaming/Expert are not fabricated universal tweak packs. Other manual 05A–05D tools
stay available; Deep Storage, uninstaller residue, Bin/cache, Repair and Startup
are not silently added to automatic authority. No cosmetic RAM purge is introduced.

## Actual task paths and consent

- Temp reuses the exact Phase 04 preview/executor and fixed authority revision:
  top-level account Temp .tmp/.temp, unchanged at least30days, at most40files/256MiB.
  Permanent deletion has no Undo; original safe-file/handle/junction/identity checks
  are unchanged. Saving a profile does not grant tasks that were not selected.
- Game Mode is the fixed game-mode catalog flag target1 only. Its explicit saved
  opt-in permits later runs; already-set values are not rewritten. Existing writer
  admission, original-state journal, readback and conditional recovery are reused.
  A saved flag is not proof of Game Mode affecting a particular game or FPS.
- Power Plan uses an existing selected GUID. Only switching plans is orchestrated;
  CPU min/max/Boost/DC settings are not rewritten. A needed switch requires a fresh
  preview and explicit per-run confirmation; the original active plan is journaled
  and recoverable through the existing tool. Already-active plans are not reactivated.
- Services use exactly the user's existing Cân bằng/Gaming service list, with fresh
  definition/dependency checks and settings-generation comparisons. No service is
  automatically added. Preview/confirmation and the existing per-operation UAC
  helper remain; rejection/cancellation stops further work. Original state and
  recovery stay in the existing service receipts. No services were changed on the
  owner's machine to qualify this integration.

Preview failure for an optional source is disclosed as skipped/unavailable; other
allowed work can continue and overall results stay partial where appropriate.
Missing or mismatched approval is rejected before Cleaner starts. Cancellation is
honored before the next task, never by forcibly killing a servicing operation.
Completed effects are not automatically rolled back or represented as atomic;
History retains actual originals and supports only each task's existing recovery.
An unverified effect is not downgraded to an ordinary successful partial result.

Version1 saved scopes remain readable. Version2 binds the selected profile/tasks,
revision and monotonically ordered configuration generation. No older grant is
silently expanded. Selecting another profile makes a draft and disables Start until
Save; selecting read-only clears mutable task selections. Unsupported future scope
versions fail closed. Rollback to an older binary may require saving a compatible
scope again; old clients must not reuse a rejected configuration.

## Measurements and truthful results

Result includes elapsed wall time, verified deleted/logical/allocation bytes,
verified configuration-operation count, skip/failure/unverified state and observed
Windows-volume free space before/after. A free-space change includes other programs;
it is never reported as entirely reclaimed by Nexalyt or as CPU/FPS improvement.
Missing/changed-volume observations remain unavailable, not zero or an estimate.
Long parent summaries disclose truncation; individual task receipts retain evidence.

## Finite qualification

- Release build passed with zero warnings/errors. Related regressions:30passed,
  one optional explicitly owned inactive-plan test skipped without its setup.
- Owned-data integration saved/reloaded a Gaming scope, applied the existing
  Game Mode writer only to a fresh test key, reopened its durable recovery receipt,
  restored original0 and retained its control value. Owned Temp deletion, revoked
  grants, cancellation, partial/unavailable cases and missing-confirmation rejection
  are covered; no real user preference/service/plan was changed in these checks.
- Normal Explorer-launched Release UI performed a real read-only run:1605files
  observed,0deleted,0configuration changes,0MiB observed free-space difference,
 0.22seconds reported processing time. It correctly reported Partial for limited
  inspection and persisted its summary. No permission was saved during UI review.
- UI review showed all four profiles. Choosing Gaming alone produced an unsaved
  draft with Start disabled and advanced task checkboxes unselected. Normal close
  left no Nexalyt/collector process. The short development-path UI review did not
  qualify Live telemetry or privileged helper execution from that path.
- The installed DLL was updated after owner UAC and independently hash-verified:
  F59E026A17C78A2C69C58C126683B7BEC2B634F14B1393E2C20C1F02D7318AC0.
  The installer made a backup and preserved protected paths. Telemetry DLL stayed
  36EA995FF4E013B1FD34DDD3D50799AE1F8FB9C1891A50D7CBBFCCE8F16E5092;
  collector files were not replaced. Windows PowerShell5.1 Restricted did not run
  the first update; existing signed PowerShell7/RemoteSigned completed it without
  changing either execution policy or Windows security settings.

Local artifacts: artifacts/phase05e-smart-20261128/ contains actual UI screenshots,
accessibility text, installed-hash receipt and the exact reviewed update script.
Existing 05C/05D helper qualification remains applicable; no additional real-service
or real-plan mutation is inferred from unit fixtures or this read-only UI run.

## Next owner-directed step

Polish UI/UX across Phase05 once, especially the expanded scope panel, whitespace,
readability and results hierarchy; preserve bindings, consent and task behavior.
Then perform one short integrated functional review and seek v1 acceptance before
any Phase05 tag. CPU speed claims, broader Windows/OEM/game compatibility, endurance
and unsupported future tuning belong to the backlog rather than blocking the
supported v1 functions. No push.

## Owner-review UI polish — 2026-11-28

Phase05's Advanced Optimization view now uses a scoped navy/cyan/violet resource
dictionary, wrapping tool navigation, consistent buttons/search/table/selection
styles and accurate empty-list instructions. Storage retains a full-width ranked
list; app/service/tweak tools use a responsive list-and-detail workspace, stacking
on narrow windows. Advanced definitions, service profiles and recovery are grouped
in expanders. CPU/RAM/GPU readings are grouped into real-data cards. The header
opens the existing Windows Refresh page; it does not create another optimizer.

All existing task bindings, Can* checks, selection bindings and event handlers were
retained. Changes to code-behind only arrange presentation or navigate to existing
pages. No ViewModel, executor, permissions, data contracts or system-tuning logic
changed. The new theme is scoped to the Phase05 view; approved Phase01–04 styling
is preserved. The source manifest explicitly includes the new resource dictionary.

Release build: zero warnings/errors. Only build/source/binding-preservation checks
were performed. Per owner request, no Computer Use, functional trial, benchmark or
destructive test followed this polish. Runtime appearance and the final integrated
review wait for owner UI approval. No Phase05 closure/tag/push.

Installed UI DLL SHA-256:
B60C92A65312F0EBAC5174D0CC4A1E688ADB298A8E8CD5778B535446305A4774.
Local before-source copies and reviewed update receipt are retained in
artifacts/phase05-ui-polish-20261128/.

## Owner-approved Phase 05 UI — 2026-11-28

Owner accepted the four tool workspaces and requested functional-depth work next.
The approved sidebar expands the tools in the existing main group. Storage keeps
bounded observed-data charts, selection rules and a large list in one viewport;
folders/protected entries remain read-only. Uninstaller and Services use a list
and resizable detail pane, lazy inventory, scoped state colors and inner scrolling.
Tuning retains Windows preferences and Power/CPU only; duplicated live telemetry
was removed. Existing Hardware Monitor/Gaming Lab navigation is under Verification.
No executor, confirmation or system authority is broadened by these UI changes.
The installed Release opened all tuning sections with real read-only data; final
removal of duplicated telemetry built with zero warnings/errors and was observed.
UI review is not qualification of real system mutations. No phase tag/push.
