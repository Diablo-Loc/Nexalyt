# Nexalyt handoff

## Current handoff — 2026-11-28

Phase 01 v1 accepted at functional source 2a68e7a; annotated completion tag phase01-trusted-monitor-v1-conditional-complete, historical tags preserved. [PHASE01-HANDOFF](PHASE01-HANDOFF.md) and PROJECT_STATUS govern current scope. Next: remaining secondary UI polish before Phase 06 execution; preserve approved primary views/backend/capture. Phase 06 integration/release plan is queued in RELEASE-CHECKLIST.md. Earlier Phase 01-only authorization below is historical, not current restriction or permission for Windows changes. No push.


Open D:\HocTap\18_NEXALYT\Nexalyt. Read [AGENTS](../AGENTS.md), [PROJECT_STATUS](../PROJECT_STATUS.md), [source of truth](SOURCE-OF-TRUTH.md), [finding ledger](audit/PHASE00-FINDINGS.md), SAFETY and QUALITY-GATES. Do not infer authority from a passing build, historical prompt or repository config. Existing project sandbox/network/trust settings remain unchanged; no global settings or full-access grant is requested.

## Short prompt

```text
Tiếp tục Nexalyt theo AGENTS.md và PROJECT_STATUS.md.
```

That resumes only the next task already authorized there. Owner has granted Conditional PASS of00 and separately authorized01; see ADR0010. M03 still blocks qualification/native activation, not pure-code development. Continue the recorded Phase01 delivery slice; do not treat this template as permission for lab/OS calls, new dependencies or Phase02. Do not repeatedly rebuild unchanged source solely for an unchanged M03 blocker.

## Verification and evidence

Use [SETUP-WINDOWS](SETUP-WINDOWS.md) commands: doctor then verify; package with a new archive name and inspect hash/manifest. Restore needs approved NuGet access. Only repository build/test artifacts are written; no tool installation, OS update, security bypass or native execution. All nine product groups and Phase00–06 remain in ROADMAP/PRODUCT-MODULES; REA remains gated by RESEARCH-TOOLS.

After an authorized task, report scope/commit, changed files/requirement IDs, actual commands/results, unrun tests, security/license implications, blocker and next authorized step. Update PROJECT_STATUS without copying the report into it. Independent human review is not replaced by AI self-review. No merge/push/release unless explicitly approved.

When a later phase is explicitly authorized, first plan requirement/test mapping, API semantics, capability/errors/cancellation, fake fixtures, privacy/budgets and lab boundary in docs/plans using PLANS.md. Any real hardware/native or system-changing run requires specific authority and relevant gates; "Tiếp tục" does not enlarge it.
