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
