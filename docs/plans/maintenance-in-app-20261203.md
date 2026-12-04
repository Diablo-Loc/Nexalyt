# In-app maintenance implementation · 2026-12-03

Owner approves the reviewed four-tab prototype for real WPF implementation on
`feature/nexalyt-maintenance-ux`. Keep the shell, existing histories, Auto
Maintenance, Repair helpers, Startup/Autoruns and Uninstaller. No push, release,
real cleanup, servicing, settings or security changes in this development run.

## Work and verification

1. Group selection with no preselection, scoped recycle drive, explicit eligibility
   independent of unknown bytes, single immutable preview/confirmation and results.
2. Manual Temp broadens file types/age only for an explicitly selected fixed Temp
   scope. Reuse bounded inspection and held-file SafeCleaner; preserve legacy
   40-file plans and automatic old-Temp policy. Bound the manual inventory/plan,
   reject reparse/foreign roots/changed files and do not claim complete cleanup.
3. In-app Windows component analysis/cleanup and Delivery Optimization use fixed
   supported commands through the existing authenticated/elevated Repair helper.
   No arbitrary scripts/arguments, registry cleanup flags, ResetBase, direct
   SoftwareDistribution/DataStore/Installer/WinSxS deletion, service stops or
   forced servicing termination. Unknown size stays unknown. Recheck eligibility
   before effect; reject unsupported/busy/unverified states.
4. Simplify the four existing tabs; show active work across tabs, scoped UAC
   cancellation, partial results, startup restore and check/repair/recheck.
   Keep uninstaller/refresh routing and original task cancellation/lifetime rules.
5. Fixture tests: non-old/non-tmp manual candidates, protected/changed/locked files,
   bounds, expiry, cancellation, no implicit automatic grant; supplied command
   output, command allowlists, unsupported/busy states and WPF group bindings.
   Build Release, run focused tests then ReleaseReview, inspect inactive EXE.

## Evidence limits

Fixtures and supplied outputs do not establish real servicing efficacy, UAC,
vendor module compatibility or complete Temp clearance. Product 1.0.0 and tags
remain immutable. Report concrete missing support rather than simulate success.

## Completed evidence

ReleaseReview: 1,247 safe tests and 27 packaging fixtures passed. Post-polish
Release build and 42 affected UI/maintenance tests passed, including authored
label translation without rewriting filenames. Earlier focused run: 53 passed.
393-file repository/manifest preflight passed. Actual inactive EXE: four tabs,
readable state/size text, checkbox-to-detail synchronization, expand/collapse and
normal close inspected; no real servicing, UAC, deletion or Windows change.
Windows Temp remains limited to current-account accessible eligible files; no
elevation fallback. Manual inventories retain directory/depth/time/count bounds.
The account-bound journal remains blocked in the Codex-launched development
context; guards were not relaxed. Supplied outputs are not actual servicing proof.

## Owner refinement · 04/12/2026

Fit all four sections without page/list/detail scrolling, preserve full data via
viewport pages and exact-source copy, keep task actions visible, paginate settings
and confirmation inside the frame. Cover small/busy states and contain rows within
their viewport rather than hiding scrollbars over clipped data. Report per-group
confirmed effects, retained files, unstarted work and unverified system results.
Keep draft settings until explicit save; no automatic Windows/app changes.

Final 04Dec evidence: 1,262 safe tests + website/27 packaging fixtures passed;
final frame/accessibility and startup-classification checks passed 79 affected tests/source preflight.
Actual inactive EXE fixed frame, source reader and accessible controls inspected.
Real servicing, cleanup, settings changes and reporting were not invoked.
Startup report classification also preserves PreviewNotActivated and the generic
DeploymentVerificationFailed code through the fixed privacy allowlist. Current
EXE metadata confirms a development build; this does not diagnose a historical
installed-product failure from the generic report alone. Activation is unchanged.
The 30 focused support/report reliability tests passed locally without sending.
