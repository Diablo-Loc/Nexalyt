# Threat model v0 — design, chưa pentest

Remediation extends this baseline with [Safe Action design](SAFE-ACTION-EXECUTOR.md) and [research policy](RESEARCH-TOOLS.md); it does not authorize live actions. Future threats include forged/stale/replayed consent, artifact/target substitution, confused deputy/elevation, partial action and journal loss. Required controls: empty default allowlist, trusted approval authority, immutable fingerprint, narrow least-privilege broker if later approved, durable pre-effect journal, immediate pre/post checks, no automatic retry and explicit conditional rollback. Phase00 simulation covers logical failure paths only, not IPC/storage/OS security. Research artifacts are untrusted and must not become code/commands or leak proprietary content; no REA installation or config change is approved.

Tài sản: dữ liệu cá nhân trong report, tính toàn vẹn hệ điều hành, app/data local, dependency integrity và measurement correctness. Trust boundaries: UI -> module; process -> OS/provider/driver; file import -> parser; NuGet/actions -> build runner; app data -> export -> người nhận. Phase 00 chỉ synthetic và development dependencies.

| Threat | Kiểm soát yêu cầu | Verification |
| --- | --- | --- |
| Report/log chứa prompt injection hoặc command | Chỉ dữ liệu; không shell/eval/dynamic assembly loading | Malicious fixtures, source review |
| Path traversal/symlink trong import/export/archive | Canonical path, containment, reject reparse/absolute traversal, quota | Traversal + junction tests trước implementation |
| CSV formula injection / HTML injection | Safe text encoding, formula neutralization, no active content | Export/import corpus ở Phase 04 |
| Driver vulnerable hoặc dependency bị thay | Exact artifact/version/hash, signature/provenance and driver review, fail closed | Review từng release; không security bypass |
| Native hang/crash, flood events | Bounded buffering, timeouts, cleanup; process isolation ADR khi cần | Fault injection, event loss, crash recovery |
| Privilege escalation | asInvoker, no broker hiện tại; nếu cần sau này narrow allowlist + authenticated IPC | Security review trước viết broker |
| Sensitive report exfiltration | No app network; preview/redaction/explicit export, no auto upload | Offline run, file inspection, consent tests |
| Dependency/CI compromise | SHA-pinned actions, no write token, no untrusted PR privileged execution, locked NuGet | CI inspection, audit, provenance |
| Incorrect health claim | Versioned metrics/rules, evidence and limitations, no missing->zero | Golden tests, independent validation |

Residual risks: heuristic source scanning không phát hiện mọi mã độc; dependency signatures không chứng minh không có lỗ hổng; sensor labels/firmware có thể sai; ETW có thể mất events; anti-cheat có thể chặn capture; một sample không chứng minh nhân quả. Không có claimed security certification.

01E threats/acceptance in [HISTORY-RECORDING](HISTORY-RECORDING.md): stale/replayed/mixed frames; suppressed queue loss; misleading commit acknowledgement; PII in free-text reasons; DB/WAL/scratch/backup quota overshoot; deletion from forged ownership/path races/clock jumps; schema downgrade and failed migration/restore.01E1 implements bounded immutable RAM admission, single-segment validation, whole-frame eviction and explicit loss counters/nonwaiting contention; tests exercise production code. Caller-owned input/snapshots and accounting bytes are not a total process-heap bound. No persistent queue/store/redaction/authentication/encryption/secure-erasure mitigation is implemented; future storage still needs exact artifact/security/privacy/ownership approval and tests.

## Recording account boundary — owner decision2026-11-15

ADR0014 records explicit ownercall_153cbea6 approval after an actual share0-held hardlink succeeded. Current-user-equivalent namespace mutation is a disclosed residual risk;the original no-concurrent-alias claim failed and is not relabelled PASS. Nexalyt must not direct writes to old/unproven objects,overwrite/truncate them,follow reparse points or delete implicitly. Checked identity/ACL/link observations detect changes but cannot exclude aliases created between checks. Trusting the account is not protection after that account is compromised. Dormant storage code/fixtures do not authorize activation or prove crash/power-loss durability.
