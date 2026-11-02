# Nexalyt — current progress

Updated 2026-11-02 (Asia/Saigon). This is the single operational progress record; detailed evidence belongs in the linked report.

| Field | Current state |
| --- | --- |
| Authorized phase/task |Phase01 Product Delivery: owner approved ADR0015 owned unprivileged worker containment + fake-worker tests/owned-child termination, SDK pin10.0.403 already installed, safe checkpoints. Default inactive WPF permission retained. No native collector/admin/Windows changes/merge/push/Phase02 |
| Phase00 acceptance | Owner Conditional PASS at checkpoint cf87a3236270d266e536c2657f8e1101b5ee97ee; not unconditional technical PASS |
| Phase01 |01C6 owned-process transport + bounded IPC/deadline/cancel/confirmed cleanup and retired-session Dashboard behavior verified with supplied-data child processes.258/258 tests/full verify + fresh-source Release/lint PASS. Native host/GPU/live monitoring/recording still NOT implemented or activated; full R06/human/lab qualification pending |
| Branch/baseline | feature/phase-01-trusted-monitor from cf87a32; audit branch and main4529dee preserved |
| Checkpoint |01C6 safe feature-branch checkpoint after final preflight (exact ID: git log -1; artifacts/phase01c6-20261102-01/checkpoint.log). Prior5cf8119/main/audit/archives preserved; no merge/push |
| Findings | H01/H02/M01/M02/L01 technically remediated, human review pending; M03 Medium/Open |
| Blocker |Real monitoring remains gated by native-host/whole-deployment integrity, parent-crash/orphan and suspend lifecycle, OS termination-denial/kernel-hang evidence, independent interop/security review + supported-client native lab. GPU adapter unimplemented. M03 Medium/Open; HR12 blocks recording only. Full accessibility/DPI, heap/GC/endurance remain Open |
| Next authorized step |Continue managed worker-side lifecycle/parent-loss coverage under ADR0015 using supplied data first; do not restart design/HR12 loops. Native-host wiring must respect independent deployment/native/security gates and source pins; actual native execution needs ONE exact collector/machine/artifact/privilege/risk approval packet when ready. Minimal CPU/RAM/GPU lab sequence prepared, not run. No broad process kill, admin, Windows update/change or Phase02 |
| Windows coverage goal | Broad compatibility desired; supported product target remains serviced Windows11 x64 until an explicit matrix/ADR and tests justify expansion |
| Latest report | [01C6 delivery/results](docs/plans/phase-01-trusted-monitor.md#01c6-owned-worker-containment-delivery); [containment ADR](docs/adr/0015-owned-collector-process-containment.md); [minimal lab](docs/SUPPORTED-ENVIRONMENT-TEST-PLAN.md); [M03 ledger](docs/audit/PHASE00-FINDINGS.md) |
| UI direction | Final target: premium lightweight Modern Dark Dashboard. Current functional shell is NOT final; no heavy UI framework/full redesign now. Preserve WPF/MVVM and quality/safety warnings; technical metadata belongs in Advanced Details |

On "Tiếp tục", resume the next authorized Phase01 development slice. Do not repeatedly rebuild unchanged source solely for M03. Stop at native/lab/dependency or later-phase authority boundaries; Phase02 remains unauthorized. Conditional acceptance does not close M03 or waive existing safety/quality gates.

Runtime is inactive/asInvoker: default readings are null/Unavailable, not fabricated demo numbers. The historical safety-baseline.json stays locked with every live/admin/mutation/network flag false. Safe Action remains contracts/model only. REA and all nine module activation gates remain pending. No OS mutation or personal-data cleanup.
