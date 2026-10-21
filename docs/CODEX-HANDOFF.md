# Bàn giao Codex

Mở đúng thư mục `D:\HocTap\18_NEXALYT\Nexalyt` làm project. AGENTS.md là hướng dẫn được Codex nhận theo directory scope [S10]; không cần tạo API key để phát triển scaffold. `.codex/config.toml` đặt workspace-write, on-request và network=false, chịu project trust/managed settings. Không tự sửa cấu hình toàn cục hoặc cấp full access. Restore cần cho phép kết nối NuGet theo chính sách của phiên làm việc.

## Thứ tự làm việc

1. Dùng prompt A kiểm toán Phase 00 và tái chạy kiểm tra. Review VALIDATION, ADR, REQUIREMENTS, ROADMAP, SAFETY và QUALITY-GATES; ghi rõ unknowns. Dừng tại báo cáo.
2. Chủ dự án/human reviewer xem findings, kiến trúc và policies. Xử lý gap Phase 00 bằng task riêng, không mở collector.
3. Chỉ khi chủ dự án cho phép Phase 01: dùng prompt B để tạo plan chi tiết và fake contracts/tests. Tách mọi lần chạy API/native trên máy thật thành task lab được phép rõ ràng. Sau mỗi module review/test rồi mới activation.
4. Tiếp tục 02 -> 03 -> 04 -> 05 -> 06 theo gates; không gửi một prompt “làm hết” cho agent tự cấp quyền. API/AI sau 06 cần scope/ADR mới.

## Prompt A — audit nền tảng

```text
Bạn đang làm Nexalyt (System Performance Suite). Chỉ audit Phase 00.
Đọc AGENTS.md và các tài liệu được dẫn; kiểm tra git/workspace status và giữ nguyên
mọi thay đổi có sẵn. Đối chiếu naming root/solution/namespaces/assemblies/executable,
ProjectReference, requirements 00–06, policies, licenses, CI và commands thực tế.
Chạy doctor.ps1 và verify.ps1; chỉ thao tác repo, không launch collector/app,
không thay đổi Windows, không cài tool. Không tự bắt đầu Phase 01.
Báo findings theo mức ảnh hưởng, evidence và lệnh/kết quả; phân biệt đã chạy,
chưa chạy, chưa triển khai và mục tiêu chưa kiểm chứng. Không sửa gate để xanh.
Đề xuất các sửa Phase 00 có phạm vi rõ; chưa tự commit/push/release.
```

## Prompt B — lập kế hoạch Phase 01 sau khi được phép

```text
Chủ dự án cho phép lập kế hoạch Phase 01 của Nexalyt, chưa cho phép chạy API
hoặc collector thật trên Windows. Đọc AGENTS.md, ROADMAP, REQUIREMENTS,
MEASUREMENT-SPECS, SAFETY, QUALITY-GATES và ADR. Tạo plan trong docs/plans
với requirement/test matrix, API semantics, capability/error/cancel contracts,
fake fixtures, privacy, budgets và lab authorization boundary.
Không thêm dependency, driver, ETW, writer hoặc optimizer. Không viết lại/bỏ
module do đổi thương hiệu. Nêu các quyết định cần human review trước triển khai.
Dừng sau plan và kiểm tra repository; không tự vượt phạm vi.
```

## Handoff evidence template

Scope/commit; files changed; requirement IDs; commands + exit/results; tests skipped/unrun; native/system operations (Phase00 phải none); security/license review; known limitations; exact next phase needing authority. Không gọi self-review AI là independent human approval.
