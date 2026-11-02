# Nexalyt — current progress

Updated 2026-11-02 (Asia/Saigon). This is the single operational progress record; detailed evidence belongs in the linked report.

| Field | Current state |
| --- | --- |
| Authorized phase/task |Phase01 Product Delivery: owner approved ADR0015 owned unprivileged worker containment + fake-worker tests/owned-child termination, SDK pin10.0.403 already installed, safe checkpoints. Default inactive WPF permission retained. No native collector/admin/Windows changes/merge/push/Phase02 |
| Phase00 acceptance | Owner Conditional PASS at checkpoint cf87a3236270d266e536c2657f8e1101b5ee97ee; not unconditional technical PASS |
| Phase01 |01C7 managed worker-side parent EOF/deadline + simulated power-session fencing verified.264/264 tests/full verify PASS, Release0 warnings/errors. Conditional power-hook wiring compiled/source-checked, actual OS subscription/suspend/native collection NOT run. Native host/GPU/live monitoring/recording remain unwired; full R06/human/lab qualification pending |
| Branch/baseline | feature/phase-01-trusted-monitor from cf87a32; audit branch and main4529dee preserved |
| Checkpoint |01C7 safe feature-branch checkpoint after final preflight (exact ID: git log -1; artifacts/phase01c7-20261102-01/checkpoint.log). Priorf75bf34/5cf8119/main/audit/archives preserved; no merge/push |
| Findings | H01/H02/M01/M02/L01 technically remediated, human review pending; M03 Medium/Open |
| Blocker |Managed-loop parent loss and injected power fencing now have evidence, NOT a blanket native/suspend PASS. Startup before worker guard, whole-host artifact integrity, real SystemEvents/Modern Standby/sleep ordering, OS termination denial/kernel hangs and independent native/security + supported-client lab remain open. GPU unimplemented. M03 Medium/Open; HR12 blocks recording only; heap/GC/endurance/accessibility remain Open |
| Next authorized step |Native-host readiness review: exact trusted deployment/startup boundary + independent interop/security review under ADR0015 before wiring a live host; retain source pins/default inactive. Do not repeat unchanged parent-loss/HR12 research or tests. If independent review/lab evidence is unavailable, report that specific gate instead of inventing native activation. Once ready, present ONE exact CPU/RAM collector/machine/artifact/privilege/risk packet; no native run/admin/OS changes/Phase02 inferred |
| Windows coverage goal | Broad compatibility desired; supported product target remains serviced Windows11 x64 until an explicit matrix/ADR and tests justify expansion |
| Latest report | [01C7 delivery/results](docs/plans/phase-01-trusted-monitor.md#01c7-managed-parent-loss-and-power-fencing-delivery); [containment ADR](docs/adr/0015-owned-collector-process-containment.md); [minimal lab](docs/SUPPORTED-ENVIRONMENT-TEST-PLAN.md); [M03 ledger](docs/audit/PHASE00-FINDINGS.md) |
| UI direction | Final target: premium lightweight Modern Dark Dashboard. Current functional shell is NOT final; no heavy UI framework/full redesign now. Preserve WPF/MVVM and quality/safety warnings; technical metadata belongs in Advanced Details |

On "Tiếp tục", resume the next authorized Phase01 development slice. Do not repeatedly rebuild unchanged source solely for M03. Stop at native/lab/dependency or later-phase authority boundaries; Phase02 remains unauthorized. Conditional acceptance does not close M03 or waive existing safety/quality gates.

Runtime is inactive/asInvoker: default readings are null/Unavailable, not fabricated demo numbers. The historical safety-baseline.json stays locked with every live/admin/mutation/network flag false. Safe Action remains contracts/model only. REA and all nine module activation gates remain pending. No OS mutation or personal-data cleanup.
