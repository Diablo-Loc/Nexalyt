# Nexalyt — current progress

Updated 2026-10-22 (Asia/Saigon). This is the single operational progress record; detailed evidence belongs in the linked report.

| Field | Current state |
| --- | --- |
| Authorized phase/task |Phase01 Product Delivery: owner now permits shown default inactive/N/A WPF after startup review, lifecycle/accessibility fixes and basic UI/resources; safe feature-branch checkpoints, no merge/push or Phase02 |
| Phase00 acceptance | Owner Conditional PASS at checkpoint cf87a3236270d266e536c2657f8e1101b5ee97ee; not unconditional technical PASS |
| Phase01 |01C4 delivered: drain fix + DPI/focus/Tab configuration;235/235 tests and full verify PASS. Shown App startup/handlers/layout/normal Close smoke exit0, binding errors0. Actual Nexalyt.exe opened/responsive and left open for owner inspection. Default inactive/N/A,01E2 NOT implemented; Phase01 incomplete |
| Branch/baseline | feature/phase-01-trusted-monitor from cf87a32; audit branch and main4529dee preserved |
| Checkpoint |01C4 delivery checkpoint is feature-branch HEAD after verification (exact ID: git log -1 and artifacts/phase01c4-20261022-01/checkpoint.log). Prior9841e9f/64ce972/96cf2ad/Phase00cf87a32/main4529dee preserved; no merge/push |
| Findings | H01/H02/M01/M02/L01 technically remediated, human review pending; M03 Medium/Open |
| Blocker |Desktop Computer Use native pipe unavailable after retry/reset; app-owned renders are not desktop screenshots. Human keyboard/Narrator/high-contrast/multi-monitor DPI, serviced-client M03, native containment/parity and heap/GC/endurance remain Open. HR12 blocks01E2 persistence ONLY, no repeated research |
| Next authorized step |Owner inspect/close the shown Dashboard normally before rebuilding (last observed PID23824; recheck, never assume PID identity or kill). Obtain human visual/keyboard/Narrator and supported-client/mixed-monitor evidence or fix a newly reproduced Dashboard defect. Do not repeat unchanged smoke/docs/tests for the missing UI pipe. Real monitoring needs explicit native/lab authority plus R06 containment/M03/source-parity review; recording remains HR12-blocked. No automatic activation, install, AppData, OS change or Phase02 |
| Windows coverage goal | Broad compatibility desired; supported product target remains serviced Windows11 x64 until an explicit matrix/ADR and tests justify expansion |
| Latest report | [01C4 delivery/results](docs/plans/phase-01-trusted-monitor.md#01c4-inactive-window-startup-and-lifecycle-delivery); [Dashboard integration](docs/adr/0012-inactive-dashboard-worker-lifecycle.md); [parked HR12 candidate/lab plan](docs/adr/0014-managed-recording-file-proposal.md); [M03 ledger](docs/audit/PHASE00-FINDINGS.md) |

On "Tiếp tục", resume the next authorized Phase01 development slice. Do not repeatedly rebuild unchanged source solely for M03. Stop at native/lab/dependency or later-phase authority boundaries; Phase02 remains unauthorized. Conditional acceptance does not close M03 or waive existing safety/quality gates.

Runtime is inactive/asInvoker: default readings are null/Unavailable, not fabricated demo numbers. The historical safety-baseline.json stays locked with every live/admin/mutation/network flag false. Safe Action remains contracts/model only. REA and all nine module activation gates remain pending. No OS mutation or personal-data cleanup.
