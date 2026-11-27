# Safe Action Executor — design v0, Phase00 contracts only

Không có production executor/writer/broker trong Phase00. Contracts là dữ liệu và API design, không phải authorization boundary đã được chứng nhận. Simulation nằm trong test assembly, chỉ tăng counters và ghi journal trong memory. Không gọi OS, filesystem writer, uninstallers, SFC/DISM, services hoặc registry từ simulation.

## Trust và least privilege

Recommendation/UI chỉ đề xuất typed action plan. Allowlist kiểm soát operation/version, target class, reviewed artifact digest, risk, required privilege và rollback support; mặc định rỗng. Không nhận shell text, executable path tùy ý hoặc câu lệnh từ REA/AI/log/report. Unknown operation/target/authority -> Denied.

UI chạy asInvoker. Privileged effects nếu được phép ở phase sau nằm trong narrow broker riêng, exact signed artifact, authenticated IPC, target validation và timeout/replay defense. Broker cần ADR/security review trước code; không có service/task/elevation cài đặt trong Phase00. Không bypass Defender/HVCI/anti-cheat hoặc tự cài driver.

## Plan và consent

SafeActionPlan immutable: unique plan ID, typed operation/impact, redacted target alias, artifact digest, target/precondition snapshot digest, rollback capability. Fingerprint SHA256 trên canonical versioned fields; thay một field tạo fingerprint khác. Snapshot digest không thay thế đọc lại preconditions ngay trước effect.

Consent gắn exact plan fingerprint, actor và expiry. DTO consent tự tạo bởi code không chứng minh người dùng đã chấp thuận: production phải qua trusted approval authority xác minh actor/session/nonce/signature, one-time use, replay/expiry/artifact/target bindings. Mô phỏng có cờ authority stub riêng để test forged DTO bị từ chối. Không coi humanReview=pending/approved trong JSON là quyền runtime.

Preview tách khỏi Execute, không gọi handler mutation. Không tự consent nhiều action từ một lời đồng ý chung. Per-action preview phải mô tả scope, expected effect, risk, estimated disruption, rollback support và dữ liệu cần backup. Nếu target thay đổi sau preview, hết hạn plan/consent và yêu cầu plan mới.

## State và journal

Proposed -> PreviewOnly hoặc Validated -> Authorized -> Started -> Verified. Failure trước effect -> Denied/Failed không effects. Sau Started, timeout/crash/partial effect/post-check/journal failure -> RecoveryRequired, không giả Verified. Rollback là action riêng cần authority/preconditions/support; không tự lặp lại action có thể không idempotent.

Journal production phải append-only, versioned, sequence/plan fingerprint, UTC+monotonic correlation, sanitized reason/evidence codes, pre/post state references và chain/integrity policy. Ghi bền vững Validated/Authorized/Started trước effect; journal không ghi được thì fail closed. Mất journal sau effect không được báo thành công. Persistence, ACL/retention/encryption, cross-process serialization và tamper/replay defense chưa triển khai ở Phase00.

## Target và recovery

Future file actions cần canonical volume/target identity, handle-based validation, reparse/hardlink/race defense, allowlisted app-owned scope, preview, quota và quarantine khi có ý nghĩa. Duplicate scan không đồng nghĩa được xóa. Official uninstaller phải xác minh identity/publisher/arguments, không execute arbitrary registry command. Health repair/service/startup/profile operations cần action-specific ADR/pre/post checks và isolated crash/power-loss tests.

Rollback chỉ SupportedWithPreconditions khi có evidence về backup/restore API, target state và recovery tests. Unsupported rollback phải hiển thị rõ trước consent; không hứa restore point hoàn tác mọi thứ. RecoveryRequired giữ evidence và chờ quyết định được phép, không tự làm nhiều thay đổi để che thất bại.

## Phase00 verification và giới hạn

Contracts validate IDs/enums/hash/alias và bind fingerprint; simulation tests cover empty allowlist, authority/expiry/plan/artifact/snapshot mismatch, dry-run no effect, pre-check denial, journal-before-effect failure, effect/post-check failure, explicit conditional rollback. Không chứng minh native action safety, durable storage, IPC authentication hoặc power-loss recovery. G01/G03/G04 và human approval vẫn bắt buộc trước implementation/activation 04–05.

## Phase 04 initial navigation and inspection scope — 2026-11-26

The owner authorized starting Phase 04. The first increment adds bounded metadata inspection and four typed, fixed Windows Settings navigation targets (Storage, Installed Apps, Startup Apps, Troubleshoot). This is not an implementation of a filesystem/system mutating executor. There is no shell text, arbitrary URI/path, RunAs request, cleanup command, registry write or automatic OS configuration change.

The view shows the source scope and limitations and requires confirmation before opening a tool. Windows owns any subsequent action and its own confirmation. Nexalyt records only request dispatch and optional before/after available-space measurements; it cannot certify which files an external tool removed, prove attribution of free-space changes, or promise Undo. This navigation/measurement history is bounded RAM data in the existing History page, not a durable repair journal.

All durable-journal, handle/identity/reparse/hardlink/race, target validation, consent and recovery requirements above continue to apply before introducing direct cleanup, uninstall, startup modification or repair. No HR12 condition is waived. Windows Refresh reuses the same inspection snapshot and guided cleanup flow, without a second scanner/executor.

## Phase 04 selected maintenance executor — 2026-11-27

The owner authorizes previewed selected account-Temp cleanup, optional NVIDIA DXCache/GLCache, durable maintenance history and optional Recycle Bin. No blanket cleanup, privilege or OS tuning authority is inferred. The current implementation uses immutable in-process plans, unique one-use IDs/fingerprints and a five-minute consent window; only the owner's modal confirmation dispatches deletion. A serialized journal record or AI response cannot authorize an action.

File cleanup is fixed-source and normal-account NTFS only, with held handle-relative ancestors/leaves, no-follow/type/tag/file-ID/metadata/security checks and exclusive DELETE-without-write-data leaf access. Existing recording/native-sensor boundaries remain unchanged. Nonselected/changed/in-use/untrusted/unsupported files are retained. Counts distinguish confirmed absent names/logical bytes/allocation from noisy volume available-space deltas. Permanent deletion is not undoable.

The journal is DPAPI CurrentUser, per-operation CreateNew/append/Flush(true), sequence/previous-record hash, bounded and cross-process serialized. Failure before effect denies deletion; uncertain effects or a poisoned journal stop the batch and retain review-required state. It does not certify immunity to same-account/Admin compromise, rollback or power-loss endurance. Recovery is inspection, not automatic retry.

Separately approved journal-only compatibility uses case-insensitive one-component opens with FILE_OPEN_REPARSE_POINT and rejects reparse tags/attributes before proceeding. It never requests DELETE and cannot open cleanup leaves. Cleanup continues using OBJ_DONT_REPARSE. The approved readonly probe and owner approval preceded this change; the rejected global weakening was not applied. A constrained launch can be rejected by the strict security checks while ordinary Windows launch works; do not fix this by silently broadening trusted writers/ACLs or elevating the app.

Recycle Bin uses SHQueryRecycleBinW/SHEmptyRecycleBinW on one explicitly selected fixed drive for the current Windows user, retains the Windows confirmation and journals before the call. Its scope is the whole selected-drive bin at Windows confirmation time; changing counters invalidate the initial preview and no per-file or exact physical-reclamation claim is made. Real nonempty-bin deletion is not yet qualified. Official references: https://learn.microsoft.com/windows/win32/api/winternl/nf-winternl-ntcreatefile and https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shemptyrecyclebinw .

### Optional cleaner follow-up — 2026-11-27

Shader cleanup is deliberately conservative: production roots stay fixed; only observed driver filename/layout patterns qualify. Internal fixture root callbacks do not add a user-configurable source. Every selected leaf still passes the same held-root/file identity, metadata, trust and consent checks at execution. Unknown layouts and game caches are not cleanup targets. Rebuilding deleted driver shaders can temporarily cause stutter.

Recycle Bin outcome verification distinguishes unchanged cancellation, partial change, unchanged failure and unavailable/invalid post-query. Uncertain verification is RecoveryRequired; never infer zero items or exact recovered disk bytes. Windows confirmation remains enabled. Simulated Shell tests do not qualify real nonempty-bin emptying. This increment only queried the actual C: bin once (2 items); it did not empty any real bin or delete real NVIDIA cache. Those actions require separate active user confirmation in the product. Synthetic shader fixtures used actual native file deletion only within newly owned independent test directories.

## Phase 04 Windows Repair and Startup/App Manager — 2026-11-27

Repair is an explicitly selected action, not an automatic optimization. Five fixed operations are implemented: DISM /Online /Cleanup-Image /CheckHealth, /ScanHealth, /RestoreHealth (English output) and SFC /verifyonly or /scannow. Inspection does not request file repair but Windows may still update its own logs/state. RestoreHealth may obtain repair content from Windows Update; Nexalyt never resets/configures Update or networks. No offline image, arbitrary executable/arguments, source path, script, driver, forced reboot or automatic retry is accepted.

The UI stays standard-user. After modal scope confirmation, a separate invocation of the installed Nexalyt EXE requests UAC. Its helper entry bypasses App startup/collectors entirely. Deployment must be the fixed Program Files package, without reparse components or untrusted writers. The standard-user server pipe is CurrentUserOnly and verifies the client PID against the exact launched helper before sending the one enum task. The elevated client intentionally does not use CurrentUserOnly: its owner-token check is incompatible with a normal-user server under UAC. Random channel naming and the parent-side same-account ACL/PID check remain. Connection/handshake are bounded; output is a 48,000-character rolling tail with at most two progress messages per second and bounded pipe-write waiting. No polling collector is added.

The durable account journal is flushed before the helper receives the task. Once servicing starts, Nexalyt waits for its exact child and drains output; it does not kill DISM/SFC on close/disconnection or pretend that Cancel safely rolls back servicing. The UI blocks clean close while its operation is active. A disconnected helper finishes the selected tool then exits; no restart/retry. This is intentionally not a hard execution timeout or guaranteed immediate cancellation. No Undo is offered. RestoreHealth/SFC repair success text is reported as Windows-reported repair pending a separate verification, not proof the original symptom is solved. Unknown/localized output remains unverified even on exit 0. Tool-reported restart requests are displayed without restarting Windows. Only the bounded output tail/reason is in the encrypted journal; the full DISM/CBS logs remain Windows-owned.

Startup inventory reads fixed HKCU/HKLM Run registry views and the two Startup folders. Win32 app inventory reads fixed Uninstall metadata; it never executes UninstallString or scans/deletes application directories. Missing access and unknown states are explicit; this is not coverage of Store StartupTask, tasks or services. App removal is delegated to the existing fixed Windows Installed Apps settings target.

Direct startup changes are limited to existing HKCU Run entries with recognized StartupApproved\Run 12-byte 02/03 states on the 64-bit view. This is a Windows implementation detail, NOT a documented cross-version startup API contract; unrecognized/missing states and other sources remain read-only with Windows Settings fallback. Known security/system names, Windows paths, Microsoft/unknown publishers are refused. Publisher labels come from executable version metadata, not certificate verification; the user must not approve a security/essential component. No generic startup auto-optimization is enabled. Registry writes are normal-user, single selected REG_BINARY state values only: never create/delete Run commands, keys, shortcuts, tasks or services.

Before/after state bytes and command fingerprint are recorded in the existing DPAPI journal. Restore requires a matching completed protected receipt, current command and current state; writes are flushed and read back. Concurrent changes or missing history deny restoration; no silent overwrites/retries. Equivalent-account actors can still race registry writes; this is not a transactional/CAS security guarantee. Fixtures mutate only a freshly randomized Software\Nexalyt.Tests\Startup-* namespace and clean up only that owned fixture. They do not qualify actual logon behavior or app-specific startup side effects.

Windows Refresh remains the one future automatic-maintenance entry point. Repair task enums/results and existing cleaner/startup actions are reusable there; no second engine, new sidebar/tab, automatic repair/startup change or Phase 05 tweak was introduced in this increment. Saved automatic profiles/orchestration remain future work after these tools are qualified.

Primary references: [Microsoft DISM repair](https://learn.microsoft.com/en-us/windows-hardware/manufacture/desktop/repair-a-windows-image?view=windows-11), [Microsoft SFC](https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/sfc), [Microsoft Run/RunOnce](https://learn.microsoft.com/en-us/windows/win32/setupapi/run-and-runonce-registry-keys). These document the Windows tools/Run sources, not the private StartupApproved format.

## Saved-scope Auto Maintenance — 2026-11-27

The owner authorizes a persistent, explicit class-level grant for the fixed narrow Auto Temp scope; exact per-file modal consent is not required once that scope has been saved through the inline UI. Initial configuration remains inspection-only. This does not grant Bin/cache/Repair/startup or Phase 05 effects. Automatic grants are versioned and never inferred from prior manual actions, AI, a loaded trace, a journal result or the Start button alone.

Configuration is a DPAPI-protected typed scope record in the existing maintenance journal. Generation allocation is serialized under the global journal lock; newest-generation interrupted/unknown scope denies old authority. A subsequent explicit save can recover a valid interrupted generation. Scope/version/revision changes are rechecked before planning and inside the Cleaner-held journal lock; another configuration writer cannot interleave an accepted grant during effects. Same-account/Admin compromise and OS clock/file races outside the existing account boundary are not certified away.

Auto coordinates existing inspection/preview/execution, without another delete routine. Top-level account Temp only; .tmp/.temp with LastWrite at least 30 days; at most 40 files and 256 MiB, same exclusive handles/identity/type/trust/link guards. Age alone is not proof of disposability; the UI obtains explicit scope consent and explains permanent deletion/no Undo. Unknown/in-use/changed files stay. No automatic elevation, native import, whole-bin/cache cleanup or system tuning.

Cancellation is cooperative; it cannot undo already completed filesystem effects. Cleaner journals before each effect, then Auto writes a separate run summary after the exclusive Cleaner journal lock is released. Missing summary verification is reported as review-required; per-file records remain the recovery source. A crash can leave Cleaner evidence without an Auto summary, and never schedules an automatic retry. Existing journal quotas fail closed. Ordinary scope history is readable; ReadAction preserves raw typed evidence for authority checks. Qualification deleted only synthetic files in fresh owned roots; actual EXE use was read-only/no grant and removed zero real files.
