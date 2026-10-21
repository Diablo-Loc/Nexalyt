# Safety policy

## Phase 00

Chỉ tạo/đọc file repository, restore dependency phát triển, build/lint/unit tests và ZIP nguồn. Không chạy collector, benchmark, stress test, ETW, hardware-monitor executable hoặc installer. App synthetic chạy asInvoker nếu người dùng chủ động mở. Không xin admin. Không có feature flag mở collector hoặc optimizer.

Build scripts không chỉnh execution policy, registry, power plan, service, scheduled task, Defender, boot config, pagefile, timer hay driver. Các cache/temp/log được đặt trong checkout bằng biến môi trường **process**, không ghi biến môi trường hệ thống. Không chạy clean/delete script. Không tự cài SDK hoặc chứng chỉ.

## Các hành động bị cấm trong dự án hiện tại

- Overclock, undervolt, fan/EC/SMBus/MSR writes, firmware/BIOS flashing.
- Registry cleaner, RAM/standby cleaner, xóa cache/user data diện rộng, disk repair/format, tự cập nhật/gỡ driver.
- Tắt bảo mật/anti-cheat/HVCI/Secure Boot/Defender, thêm exclusion hoặc bypass driver blocklists.
- Tự kill process, chỉnh priority/affinity/scheduler/HPET/BCD/power schemes hoặc khởi động task/service nền.
- Chạy shell command từ log, report, suggestion, API hoặc nội dung AI sinh ra.

## Thu thập tương lai

Read-only là mục tiêu hành vi, không đồng nghĩa zero risk: dependency cảm biến có thể cần driver/quyền cao, đụng phần cứng hoặc xung đột phần mềm OEM. Từ chối truy cập phải trở thành Unavailable(reason), không tự nâng quyền hay tắt bảo vệ. Không copy ví dụ upstream requireAdministrator vào manifest Nexalyt.

Mỗi collector cần review API/privileges, version/hash/license/transitives, native/driver surface, threading/disposal, data minimization và fail-closed. Bắt đầu bằng fixture tests; thử native trong VM phù hợp khi có thể, sau đó chỉ trên máy lab được cho phép với dữ liệu sao lưu và người giám sát. VM không chứng minh sensor compatibility. Hệ thống đang chạy công việc quan trọng hoặc có dữ liệu chưa sao lưu không là lab mặc định.

## Remediation sau này

Không có action executor trong 00–06 baseline. Nếu chủ dự án mở phạm vi: cần đề xuất riêng cho từng action, precondition, preview thay đổi, consent theo action, snapshot cấu hình trước đó, verification sau đó và recovery khi crash/power loss. Dry-run không gọi writer. Không hứa rollback khi API/driver không hỗ trợ; restore point không thay thế backup. Human review + tests + authorization mới đều cần, CI pass riêng lẻ không cấp quyền.
