# Nexalyt handoff

Open D:\HocTap\18_NEXALYT\Nexalyt. Read [AGENTS](../AGENTS.md), [PROJECT_STATUS](../PROJECT_STATUS.md), [source of truth](SOURCE-OF-TRUTH.md), [finding ledger](audit/PHASE00-FINDINGS.md), SAFETY and QUALITY-GATES. Do not infer authority from a passing build, historical prompt or repository config. Existing project sandbox/network/trust settings remain unchanged; no global settings or full-access grant is requested.

## Short prompt

```text
Tiếp tục Nexalyt theo AGENTS.md và PROJECT_STATUS.md.
```

That resumes only the next task already authorized there. If M03 evidence/environment is still unavailable, report the blocker briefly; do not regenerate docs/rebuild unchanged source repeatedly. Phase00 acceptance and Phase01 authorization are separate decisions. Record explicit owner acceptance/authorization before changing phase; do not treat this template as either.

## Verification and evidence

Use [SETUP-WINDOWS](SETUP-WINDOWS.md) commands: doctor then verify; package with a new archive name and inspect hash/manifest. Restore needs approved NuGet access. Only repository build/test artifacts are written; no tool installation, OS update, security bypass or native execution. All nine product groups and Phase00–06 remain in ROADMAP/PRODUCT-MODULES; REA remains gated by RESEARCH-TOOLS.

After an authorized task, report scope/commit, changed files/requirement IDs, actual commands/results, unrun tests, security/license implications, blocker and next authorized step. Update PROJECT_STATUS without copying the report into it. Independent human review is not replaced by AI self-review. No merge/push/release unless explicitly approved.

When a later phase is explicitly authorized, first plan requirement/test mapping, API semantics, capability/errors/cancellation, fake fixtures, privacy/budgets and lab boundary in docs/plans using PLANS.md. Any real hardware/native or system-changing run requires specific authority and relevant gates; "Tiếp tục" does not enlarge it.
