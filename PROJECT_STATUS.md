# Nexalyt — current progress

Updated 2026-11-02 (Asia/Saigon). This is the single operational progress record; detailed evidence belongs in the linked report.

| Field | Current state |
| --- | --- |
| Authorized phase/task |Owner strategy2026-11-02: Phase01 MVP-1 product delivery + ONE conditional current-machine CPU/RAM Development Lab after technical preflight, <=30/2s/10s/5s. G03 human is Commercial Release obligation/Pending, not blanket lab veto. No GPU/recording/admin/Windows/ACL edits/merge/push/Phase02 |
| Phase00 acceptance | Owner Conditional PASS at checkpoint cf87a3236270d266e536c2657f8e1101b5ee97ee; not unconditional technical PASS |
| Phase01 |01C9 focused code/security review complete: fixed early exit-code acceptance and accessed-stdio handle leak; original immediate fault-exit EXE write probe restored/PASS.292/292 tests/full verify PASS, Release0 warnings/errors. PE/runtime signatures reviewed, owned-scratch hardlink/rename probes recorded. Desktop inactive; native host/API/real power NOT run. Human/lab/R06 qualification PARTIAL |
| Branch/baseline | feature/phase-01-trusted-monitor from cf87a32; audit branch and main4529dee preserved |
| Checkpoint |CODE/BINARY candidate remains01C9 at5b537d09867948ca053cc9d023a1e3a726798016, current7 hashes in artifacts/phase01c9-20261102-01/candidate-review.json. Latest preflight checkpoint is DOCS ONLY (git log -1); no rebuild/binary replacement. Prior refs/archives preserved; no merge/push. Evidence: artifacts/g03-preflight-20261102-01 |
| Findings | H01/H02/M01/M02/L01 technically remediated, human review pending; M03 Medium/Open |
| Selected environment |Current machine: CoreSingleLanguage/Home23H2,22631.6199,x64; tool token admin role=False; C:/D: Fixed NTFS. Home23H2 is out of servicing. D:/HocTap/.../Nexalyt/artifacts has inherited AuthenticatedUsers Modify, no deny ACE; NOT approved private deployment. No OS update/ACL edit/directory staging performed |
| Blocker |Current23H2 servicing/G03 human Pending do NOT veto the newly approved Development Lab. Real trust/privilege/cleanup failures still block it. D: artifacts remain unsafe for execution; preparing private profile build/deployment with inherited verified ACLs. HR12/M03 Open; accuracy/no-dGPU-wake/endurance/release unqualified |
| Next authorized step |Implement/test Start/30-sample CPU-RAM/history/Stop, build from verified private source/dependencies, verify all files/ACLs/hashes, then execute exactly ONE approved shown Development Lab if preflight passes. Abort on risk; continue independent MVP delivery if blocked. No repeated review loop or Phase02 |
| Windows coverage goal | Windows10/11 x64 as runtime/APIs permit; separate technical capability/tested compatibility/vendor support. Current23H2 is a Compatibility Development Lab candidate; no forced OS update or blanket official-support claim |
| Latest report | [Current-machine G03 preflight](docs/plans/phase-01-trusted-monitor.md#g03-current-machine-preflight); [01C9 code review](docs/plans/phase-01-trusted-monitor.md#01c9-focused-host-security-and-cleanup-review); [conditional lab packet](docs/SUPPORTED-ENVIRONMENT-TEST-PLAN.md#01c8-single-conditional-cpuram-native-lab-packet); [M03 ledger](docs/audit/PHASE00-FINDINGS.md) |
| UI direction | Final target: premium lightweight Modern Dark Dashboard. Current functional shell is NOT final; no heavy UI framework/full redesign now. Preserve WPF/MVVM and quality/safety warnings; technical metadata belongs in Advanced Details |

On "Tiếp tục", resume the next authorized Phase01 development slice. Do not repeatedly rebuild unchanged source solely for M03. Stop at native/lab/dependency or later-phase authority boundaries; Phase02 remains unauthorized. Conditional acceptance does not close M03 or waive existing safety/quality gates.

Runtime is inactive/asInvoker: default readings are null/Unavailable, not fabricated demo numbers. The historical safety-baseline.json stays locked with every live/admin/mutation/network flag false. Safe Action remains contracts/model only. REA and all nine module activation gates remain pending. No OS mutation or personal-data cleanup.
