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
