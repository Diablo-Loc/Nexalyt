# Testing strategy

01C7 adds six cases on the existing isolated suite:25 sequential managed-worker requests/cleanup, independent child deadline with synchronous blocked provider, actual fixture-parent exit -> blocked-child EOF exit21, idle/admitted-read power stop, and an already-queued UI result fenced before publication. Reuse the existing managed UI pump with a before-dispatch hook; no new test framework or real OS transition. Existing inactive/source lifecycle assertions verify no power listener by default and guarded subscription/detach; these do not certify actual event delivery. Retain all258 prior cases. Native/suspend/endurance/kernel/security/deployment qualification is separate.

01C6/ADR0015 adds real owned-child integration tests using tests/Nexalyt.CollectorFixture ONLY. Standard verify now launches/ends these supplied-data children under owner approval, not hardware collectors. No native reader, imports, disk/AppData writer or descendants in the fixture. Process tests are nonparallel to bound child load; explicit same-instance overlap/cancel/stop races remain tested. Serialization/framing/replay/forged schema/null/zero checks and actual child exit/pipe drain supplement, not replace,237 retained cases. Successful fake-worker termination is not parent-crash/kernel-hang/suspend/native/lab/endurance qualification. Exact totals are in the delivery plan.

Phase01A adds pure CPU/RAM/battery golden/edge calculations and inactive/N/A tests.01B adds observation invariants, supplied-reader golden/fault/cancel/gap/reset/scope/clock/overlap tests and reflection-only native ABI checks. Existing64 cases remain. Standard verify runs all suites and the exact compile-only native source boundary (ADR0011), not a blanket ban on declaration. Eight policy rejection fixtures supplement the unchanged packaging regressions. No native method/real-reader instance, UI or API parity is executed; results remain distinct from hardware qualification. Worker/native-hang containment and suspend/resume notification are not implemented by these tests.

## Phase01C supplied-data checks

01C adds DashboardTests: typed provenance/quality/null-vs-zero, display TTL with fake monotonic time, contract/range/metadata bounds, replay/reidentification, mutable-list snapshot, sanitized faults, cancellation callbacks, duplicate admission, late-result discard and terminal drain of an uncooperative fake. A managed SynchronizationContext pump checks off-UI provider execution and return of notifications; no WPF Window/Dispatcher is created. Two Configuration cases inspect XAML property bindings/resources/access labels/handler metadata and inactive composition; source checks are not UI execution or accessibility certification. Existing105 cases/semantics are retained; two old ViewModel tests now dispose the model and use the extended typed fixtures.

## Phase01E1 RAM acceptance / future recording

Owner-approved01E1 tests real HistoryFrame/InMemoryHistoryBuffer code, not a fake ring: quality/null/zero, defensive copy/catalog/provenance/range bounds, independently encoded JSON byte counts/64KiB boundaries, default/tighter frame/byte/monotonic-age limits, complete-frame eviction, duplicate/conflict/replay, explicit reset, nonwaiting contention, concurrent producers/readers/resetters, precancellation and checked-counter fault injection. Weak references test that removed frame/measurement objects can be collected; bounded stress is not an8h heap/UI endurance measurement. Existing150 cases retained. [HR acceptance mapping](HISTORY-RECORDING.md) separates RAM evidence from future queue/privacy/quota/migration/crash/path/restore tests. No new test dependency, UI, collector or native execution; no claim of durability/encryption/secure erasure/real filesystem safety.

## Phase 00 thực thi

`scripts/verify.ps1` chạy doctor -> repository check -> tooling checks -> locked restore -> Release build -> format verify -> full MSTest (bao gồm Configuration) -> packaging regressions. Không chạy lại nhóm Configuration trong cùng lượt verify. validate-config.ps1 là entry point riêng để chẩn đoán; lint vẫn kiểm tra repository khi gọi độc lập. TRX ở artifacts/test-results; script xác minh TRX mới và tất cả pass. Không launch UI, đọc sensor/Windows inventory, ETW hoặc sửa app/OS data. Build/cache/generated fixtures chỉ ở checkout; ViewModel dùng provider synthetic.

SafeActionSimulationTests là executable specification model: empty allowlist được thử khi các điều kiện khác hợp lệ, journal snapshot kiểm tra đúng thứ tự trước effect, rollback cần action đã start và không replay; các failure/consent/preview paths vẫn giữ. Test model không chứng minh authorization/durable journal/IPC/rollback của production. Các tests fingerprint/metadata/no-app-executor kiểm tra code/assemblies thực, có mục đích khác model. Contracts nhỏ được giữ cho R19; không thêm executor/factory/broker abstraction.

ConfigurationValidationTests dùng YamlDotNet16.3.0 (MIT) và Tomlyn0.19.0 (BSD-2-Clause), đọc đúng YAML/TOML trong manifest thay vì mọi file. Parse/golden negative fixtures, duyệt YAML nodes cho CI SHA/permissions cả job scope và inline/flow `uses`, Codex sandbox/no MCP activation và đủ9 groups. Không thay GitHub schema validator hay managed policy enforcement. Packages test-only, no app dependency; không thêm framework/tool mới.

test-packaging.ps1 tạo dữ liệu giả và chạy 27 regression checks (blocked extensions/names, recognizable secret content, traversal/duplicate/missing path, source drift, overwrite guard, exact positive archive). Không dùng khóa thật; fixtures được giữ trong artifacts. Exact manifest + strict UTF8/text type/content scan/snapshot + archive entry/hash verification là defense-in-depth, không chứng minh phát hiện mọi secret. Owner review mọi file manifest vẫn bắt buộc. M03 supported-client run chưa có; xem SUPPORTED-ENVIRONMENT-TEST-PLAN.md.

Tests hiện tại: null khác zero, finite number, invalid quality/value/reason combination, UTC normalization; provider nhãn synthetic + deterministic fake time + cancellation; MVVM property notification; domain/module assembly boundaries. Repository check thêm ProjectReference allowlist, no app packages, naming, manifest asInvoker, baseline capabilities, JSON/XML/PowerShell syntax và local Markdown links.

## Sau Phase 00 — cần triển khai theo phase được phép

| Loại | Nội dung tối thiểu |
| --- | --- |
| Unit/property | Delta arithmetic, overflow/reset, percentiles, null/sentinels/ranges, rule counterexamples |
| Contract/golden | Exact provider schema/version, ETW drop/gap/capture termination, metric units/identity |
| Integration | Documented API interop layouts/bitness/errors, local database migrations/quotas/corruption |
| Safety | No writer calls in dry-run, permission denial, HVCI blocked provider, no elevation fallback |
| Fault injection | Hung provider, native crash, target exit, sleep/resume, disk full, malformed/truncated import |
| Privacy/security | Path traversal/reparse, CSV/HTML payload, redaction, no secrets/network by default |
| UI/accessibility | Keyboard/focus, screen reader, high contrast, DPI 100–200%, localization, resize |
| Performance/endurance | Defined machine/workload, app-off/on repeated runs, queue drops, leak/resource lifecycle |
| Hardware lab | Compatibility matrix exact configuration; fail/partial as first-class results |

Không benchmark hoặc stress host đang làm việc để tạo “evidence”. Native/hardware integration tests chỉ được opt-in trên lab do người dùng cho phép. Default unit suite phải luôn chạy với synthetic fixtures.

Chưa cấu hình thu thập coverage hoặc threshold; Microsoft.CodeCoverage có trong dependency graph của test SDK nhưng không được bật bởi scripts. Trước Phase 01 chọn coverage workflow và ngưỡng có ý nghĩa cho domain/rules; review cả failure paths, không dựa riêng vào % coverage. Negative/edge-case tests quan trọng hơn test chỉ lặp lại implementation. CI green không thay cho independent measurement validation.
