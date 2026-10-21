# Kiến trúc Nexalyt

Modular monolith: một desktop process, static composition, module boundaries kiểm tra được. Không tạo microservice, plugin loader hoặc privileged broker trong Phase 00.

```text
Nexalyt.Desktop (assembly Nexalyt, executable Nexalyt.exe)
  -> Nexalyt.Modules.Telemetry
      -> Nexalyt.Contracts
          -> Nexalyt.Domain
```

Mũi tên là ProjectReference trực tiếp; transitive type visibility vẫn tuân theo quyền sở hữu. Domain không tham chiếu app/Windows/UI. Desktop là composition root, được tạo provider cụ thể; ViewModel nhận interface. View chỉ lifecycle/binding. Contracts chứa DTO/interfaces thuần, không gọi hệ điều hành. Telemetry hiện chỉ chứa synthetic provider.

| Module tương lai | Sở hữu | Giao tiếp / hạn chế |
| --- | --- | --- |
| Inventory | Device/OS capabilities, redacted identity | Typed contracts, không serial mặc định |
| Telemetry | Scheduling, quality envelope, sample stream | Bounded channels; cancel/timeout; không I/O trên UI thread |
| Sensors | LHM adapter và capability | Optional; exact version; tách lỗi/rủi ro khỏi domain |
| Performance | PresentMon sessions, frame schema | Lifecycle riêng, chỉ stop session do app tạo |
| Diagnostics | Rules + evidence, confidence vocabulary | Consume contracts, không tự thao tác OS |
| Storage/Reporting | Schema, migrations, retention, export | Không dùng chung bảng tùy tiện giữa module |
| Recommendations | Advisory suggestions | Không có executor thực thi action |

Chưa tạo empty project cho các module này: đây là ownership map, không là tính năng đã hoàn tất. Thêm module phải qua ADR, cập nhật graph allowlist và architecture tests. Không tham chiếu module triển khai khác; phối hợp ở composition root bằng interface/DTO. Shared kernel phải nhỏ, version được contracts nếu persist/export.

## Runtime tương lai

Explicit session lifecycle Created -> Starting -> Running -> Stopping -> Completed/Failed/Cancelled. Provider trả capability và lỗi có kiểu; không giả success. Cancel và dispose phải có timeout; driver/native hang có thể cần process isolation theo ADR, cancellation token không thể bảo đảm ngắt native call. Bounded queues drop policy và lost-count hiển thị cho báo cáo. Dispatcher cập nhật UI theo batch, không mỗi sensor tick.

## Offline data

Phase 00 không ghi app data. Thiết kế Phase 04 đề xuất local store per-user dưới LocalAppData/Nexalyt, schema version, migration backup và atomic writes. Chọn SQLite hay định dạng khác phải qua ADR và test migration/quota/corruption trước khi thêm package. Retention và giới hạn storage nằm trong DATA-POLICY.md. Không cloud sync, analytics hoặc updater trong shell.

## Dependency enforcement

Repository check xác minh ProjectReference allowlist và không package ứng dụng ở Phase 00; tests kiểm tra assembly references cốt lõi. Đây là lớp hỗ trợ review, không là sandbox bảo mật hay chứng minh không thể có mã nguy hiểm. Human review toàn bộ source/scripts/CI vẫn bắt buộc.
