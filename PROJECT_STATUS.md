# Nexalyt — current progress

Updated 2026-11-02 (Asia/Saigon). This is the single operational progress record; detailed evidence belongs in the linked report.

| Field | Current state |
| --- | --- |
| Authorized phase/task |Phase01 Product Delivery: owner accepts01C8 code/fixture scope, authorizes focused host security/identity/cleanup review + fixture fixes/checkpoint. SDK pin10.0.403 retained. No real native collector/GPU/admin/Windows changes/merge/push/Phase02 |
| Phase00 acceptance | Owner Conditional PASS at checkpoint cf87a3236270d266e536c2657f8e1101b5ee97ee; not unconditional technical PASS |
| Phase01 |01C9 focused code/security review complete: fixed early exit-code acceptance and accessed-stdio handle leak; original immediate fault-exit EXE write probe restored/PASS.292/292 tests/full verify PASS, Release0 warnings/errors. PE/runtime signatures reviewed, owned-scratch hardlink/rename probes recorded. Desktop inactive; native host/API/real power NOT run. Human/lab/R06 qualification PARTIAL |
| Branch/baseline | feature/phase-01-trusted-monitor from cf87a32; audit branch and main4529dee preserved |
| Checkpoint |01C9 safe feature-branch checkpoint after final preflight (exact ID: git log -1; artifacts/phase01c9-20261102-01/checkpoint.log). Prior055eb97/58ab27a/f75bf34/main/audit/archives preserved; no merge/push. Exact post-checkpoint artifact hashes/results belong in that evidence directory, not an adjacent auto-trusted runtime manifest |
| Findings | H01/H02/M01/M02/L01 technically remediated, human review pending; M03 Medium/Open |
| Blocker |Prior reproducible cleanup/EXE-lock defect resolved for tested fixture; external OS/filter locks are not universally excluded. Independent HUMAN G03 sign-off and named serviced Windows11 x64 lab remain missing. Trusted private local fixed-volume deployment/OS/runtime preconditions remain; no atomic identity/ACL enforcement/hostile-user sandbox guarantee. Real power/no-dGPU-wake/native parity, OS denial/kernel hangs, heap/GC/endurance/accessibility Open. M03 Medium/Open; HR12 blocks recording only |
| Next authorized step |Code/fixture candidate ready for independent HUMAN G03 review and ONE separately approved <=30-sample CPU/RAM lab on a named supported target using current post-checkpoint7 hashes. Prepare supervised live composition only after those prerequisites/owner approval; do not run native now. Keep default inactive/source pins. No repeated cleanup/HR12/design/rebuild loop if external prerequisites remain unavailable; report that gate briefly, no Phase02 |
| Windows coverage goal | Broad compatibility desired; supported product target remains serviced Windows11 x64 until an explicit matrix/ADR and tests justify expansion |
| Latest report | [01C9 review/results](docs/plans/phase-01-trusted-monitor.md#01c9-focused-host-security-and-cleanup-review); [containment ADR](docs/adr/0015-owned-collector-process-containment.md); [conditional lab packet](docs/SUPPORTED-ENVIRONMENT-TEST-PLAN.md#01c8-single-conditional-cpuram-native-lab-packet); [M03 ledger](docs/audit/PHASE00-FINDINGS.md) |
| UI direction | Final target: premium lightweight Modern Dark Dashboard. Current functional shell is NOT final; no heavy UI framework/full redesign now. Preserve WPF/MVVM and quality/safety warnings; technical metadata belongs in Advanced Details |

On "Tiếp tục", resume the next authorized Phase01 development slice. Do not repeatedly rebuild unchanged source solely for M03. Stop at native/lab/dependency or later-phase authority boundaries; Phase02 remains unauthorized. Conditional acceptance does not close M03 or waive existing safety/quality gates.

Runtime is inactive/asInvoker: default readings are null/Unavailable, not fabricated demo numbers. The historical safety-baseline.json stays locked with every live/admin/mutation/network flag false. Safe Action remains contracts/model only. REA and all nine module activation gates remain pending. No OS mutation or personal-data cleanup.
