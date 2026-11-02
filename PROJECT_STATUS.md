# Nexalyt — current progress

Updated 2026-11-02 (Asia/Saigon). This is the single operational progress record; detailed evidence belongs in the linked report.

| Field | Current state |
| --- | --- |
| Authorized phase/task |Phase01 from01C9: focused independent G03/environment readiness; owner selected CURRENT machine for proposed lab. Read-only OS/token/ACL/hash preflight only this slice. SDK pin10.0.403 retained. No real collector/GPU/recording/admin/Windows or ACL changes/merge/push/Phase02 |
| Phase00 acceptance | Owner Conditional PASS at checkpoint cf87a3236270d266e536c2657f8e1101b5ee97ee; not unconditional technical PASS |
| Phase01 |01C9 focused code/security review complete: fixed early exit-code acceptance and accessed-stdio handle leak; original immediate fault-exit EXE write probe restored/PASS.292/292 tests/full verify PASS, Release0 warnings/errors. PE/runtime signatures reviewed, owned-scratch hardlink/rename probes recorded. Desktop inactive; native host/API/real power NOT run. Human/lab/R06 qualification PARTIAL |
| Branch/baseline | feature/phase-01-trusted-monitor from cf87a32; audit branch and main4529dee preserved |
| Checkpoint |CODE/BINARY candidate remains01C9 at5b537d09867948ca053cc9d023a1e3a726798016, current7 hashes in artifacts/phase01c9-20261102-01/candidate-review.json. Latest preflight checkpoint is DOCS ONLY (git log -1); no rebuild/binary replacement. Prior refs/archives preserved; no merge/push. Evidence: artifacts/g03-preflight-20261102-01 |
| Findings | H01/H02/M01/M02/L01 technically remediated, human review pending; M03 Medium/Open |
| Selected environment |Current machine: CoreSingleLanguage/Home23H2,22631.6199,x64; tool token admin role=False; C:/D: Fixed NTFS. Home23H2 is out of servicing. D:/HocTap/.../Nexalyt/artifacts has inherited AuthenticatedUsers Modify, no deny ACE; NOT approved private deployment. No OS update/ACL edit/directory staging performed |
| Blocker |G03 NOT signed: independent HUMAN reviewer/verdict not supplied. Selected machine does not meet serviced-client gate; D: candidate path fails private-deployment precondition. File identity/ACL/OS-denied cleanup/native parity/no-dGPU-wake/heap/endurance remain unqualified. Prior cleanup/EXE defect fixed in01C9. M03 Medium/Open; HR12 recording-only Open |
| Next authorized step |Obtain independent HUMAN G03 decision for exact5b537d0 candidate and resolve supported environment/private deployment through an explicit owner decision; selecting this machine is NOT a waiver or native-run approval. Keep existing <=30-sample packet conditional/BLOCKED; no updater/ACL fixer/new review or build loop. Dashboard live composition waits prerequisites/approval; default inactive, no Phase02 |
| Windows coverage goal | Broad compatibility desired; supported product target remains serviced Windows11 x64 until an explicit matrix/ADR and tests justify expansion |
| Latest report | [Current-machine G03 preflight](docs/plans/phase-01-trusted-monitor.md#g03-current-machine-preflight); [01C9 code review](docs/plans/phase-01-trusted-monitor.md#01c9-focused-host-security-and-cleanup-review); [conditional lab packet](docs/SUPPORTED-ENVIRONMENT-TEST-PLAN.md#01c8-single-conditional-cpuram-native-lab-packet); [M03 ledger](docs/audit/PHASE00-FINDINGS.md) |
| UI direction | Final target: premium lightweight Modern Dark Dashboard. Current functional shell is NOT final; no heavy UI framework/full redesign now. Preserve WPF/MVVM and quality/safety warnings; technical metadata belongs in Advanced Details |

On "Tiếp tục", resume the next authorized Phase01 development slice. Do not repeatedly rebuild unchanged source solely for M03. Stop at native/lab/dependency or later-phase authority boundaries; Phase02 remains unauthorized. Conditional acceptance does not close M03 or waive existing safety/quality gates.

Runtime is inactive/asInvoker: default readings are null/Unavailable, not fabricated demo numbers. The historical safety-baseline.json stays locked with every live/admin/mutation/network flag false. Safe Action remains contracts/model only. REA and all nine module activation gates remain pending. No OS mutation or personal-data cleanup.
