# Testing strategy

## Phase 00 thực thi

`scripts/verify.ps1` chạy doctor -> repository check -> tooling checks -> locked restore -> Release build -> format verify -> MSTest. TRX ở artifacts/test-results; script xác minh TRX mới có ít nhất một test và tất cả pass. Tooling checks kiểm tra containment guard, error propagation và khôi phục process environment/current directory cả khi lỗi. Không launch UI, không đọc sensor/Windows inventory, không ETW, không ghi app data. WPF chỉ compile; ViewModel test dùng provider synthetic.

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
