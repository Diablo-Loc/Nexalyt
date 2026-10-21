# Trạng thái Nexalyt

Baseline lập ngày 2026-10-21. Phạm vi được phép: Phase 00. Kết quả thực thi cập nhật tại VALIDATION.md; không suy diễn từ sự tồn tại của file.

| Thành phần | Trạng thái | Chứng cứ / giới hạn |
| --- | --- | --- |
| Kiến trúc, repo, ADR, policies | Đã soạn | Cần chủ dự án review nội dung |
| WPF/MVVM shell | Scaffold | Binding + lifecycle; chưa chứng nhận UX/accessibility |
| Measurement / synthetic provider | Scaffold | Test invariants, cancellation, nhãn synthetic |
| Tooling / CI | Có cấu hình | Local evidence tại VALIDATION; GitHub CI chưa chạy trước khi upload |
| Windows inventory / CPU / RAM / battery | Chưa triển khai | Microsoft API mới là lựa chọn thiết kế |
| LHM sensors / PresentMon / ETW | Chưa tích hợp | Không có DLL/EXE/driver hoặc collector tương ứng |
| Local storage, export / import | Chưa triển khai | Cần schema/migration/privacy tests |
| Diagnostics / recommendation | Chưa triển khai | Không có kết luận chẩn đoán từ số liệu mẫu |
| Remediation / auto optimization | Không triển khai | Không được mở bằng config hoặc CI xanh |
| API / AI | Đề xuất sau Phase 06 | Không dependency/network route |

Không có dữ liệu chứng minh Nexalyt giúp máy nhanh hơn, tăng FPS, giảm lỗi, giảm nhiệt hoặc kéo dài tuổi thọ. Mục tiêu chất lượng trong tài liệu là tiêu chí thử nghiệm tương lai, không phải số đo hiện tại. Mọi module cần human review và test đúng phạm vi.

Tham chiếu hội thoại cũ chỉ trả về nội dung người dùng và các placeholder cho câu trả lời trợ lý. Vì không truy xuất được bản roadmap cũ đầy đủ, ROADMAP.md hợp nhất các yêu cầu hiện có thành 00–06; chưa thể chứng nhận tương đương từng dòng với tài liệu cũ chưa được cung cấp. Không có mã nguồn cũ bị xóa hay viết lại do đổi tên.
