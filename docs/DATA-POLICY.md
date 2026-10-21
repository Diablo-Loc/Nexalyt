# Data policy — design baseline

Safe Action audit metadata follows SAFE-ACTION-EXECUTOR.md: no raw target paths/credentials in plan aliases or logs; future journals require access control, integrity, retention and recovery review. Generated packaging regression markers are synthetic only. Research evidence stays outside source manifest unless authorized/redacted; no proprietary binaries/code, keys, reports or raw traces in distributed source ZIP.

Phase 00 chỉ fixture trong memory; scripts lưu build/cache/test output trong checkout. Không telemetry/network client, không persistent history của máy thật.

Thiết kế tương lai: local per-user, không cần tài khoản, không auto upload. Tránh serial/MAC/user name/full process paths/window titles/command lines. Session dùng ID ngẫu nhiên và PID + process-start-time khi cần chống PID reuse; chỉ lưu tên ứng dụng đã làm mờ khi có consent. Export cần preview, redaction và người dùng chọn đích. Raw ETL có thể chứa thông tin nhạy cảm: không export mặc định.

Đề xuất retention mặc định: sample thô tối đa 7 ngày, aggregates 30 ngày, quota tổng 500 MiB; session kết thúc có thể xóa sớm. Các số chưa triển khai; trước lần persistence đầu tiên (dự kiến Phase01 recording/history) phải xác nhận UX/storage ADR. Khi đầy đĩa: ngừng ghi và báo lỗi, không xóa file ngoài app-owned store. Deletion chỉ xóa artifact app-owned đã được chọn, kiểm tra canonical path/reparse. Không cam kết secure erasure trên SSD.

Mã hóa at rest cần threat model và lựa chọn DPAPI/per-user hay cơ chế tương đương bằng ADR, không tự tạo crypto. ACL per-user và backup/migration atomic vẫn cần dù có encryption. Reports/logs không credentials, token, hardware unique ID hoặc user paths. Không ghi raw data vào CI artifacts; chỉ synthetic test fixtures.
