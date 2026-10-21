# NEXALYT — OFFICIAL PROJECT HANDOVER

## 1. Vai trò và mục tiêu

Bạn được giao tiếp quản toàn bộ quá trình phát triển **Nexalyt — System Performance Suite**, từ Phase 00 đến Phase 06.

Hãy làm việc với tiêu chuẩn của một nhóm kỹ thuật phần mềm thương mại, bao gồm:

- Software Architecture
- Windows Systems Engineering
- Performance Engineering
- Security Engineering
- Quality Assurance
- Release Engineering

Codex là coding agent chính của repository. Ưu tiên một agent thực hiện tuần tự, tránh nhiều agent đồng thời chỉnh sửa cùng mã nguồn.

**Repository:**
`D:\HocTap\18_NEXALYT\Nexalyt`

**Nền tảng:** Windows 11 x64, C#/.NET 10 LTS, WPF/MVVM, Modular Monolith, offline-first.

**Mục tiêu:** Phát triển ứng dụng Windows toàn diện để giám sát phần cứng, phân tích hiệu năng, chẩn đoán lỗi, đo FPS/stutter, bảo trì và tối ưu Windows một cách có căn cứ, an toàn và có thể kiểm chứng.

Chất lượng, tính chính xác, bảo mật và khả năng bảo trì quan trọng hơn tốc độ hoàn thành.

## 2. Source of Truth

Trước khi thực hiện bất kỳ thay đổi nào:

1. Đọc toàn bộ AGENTS.md.
2. Đọc README, requirements, architecture, roadmap, ADRs, safety/security policies, measurement specifications, testing strategy và quality gates.
3. Kiểm tra trạng thái Git, cấu trúc solution, project references, scripts, CI và tests.
4. Đối chiếu tài liệu với yêu cầu sản phẩm trong phần tiếp theo.
5. Không tự giả định rằng nội dung repository đã đầy đủ hoặc đúng chỉ vì Work báo tạo thành công.

Nếu phát hiện tài liệu thiếu, mâu thuẫn hoặc sai kỹ thuật, hãy báo cáo và đề xuất sửa có kiểm soát.

## 3. Phạm vi sản phẩm bắt buộc

Nexalyt gồm 9 nhóm chức năng:

1. **System Overview:** Phần cứng, hệ điều hành, driver, cấu hình và trạng thái hệ thống.
2. **Hardware Monitor:** Telemetry CPU, GPU, RAM, VRAM, SSD, nhiệt độ, điện năng, clocks, lịch sử và recording.
3. **Gaming & Benchmark Lab:** FPS, frametime, 1% low, stutter analysis, driver comparison, benchmark sessions.
4. **Diagnostics Center:** Event Logs, BSOD, Windows errors, bottlenecks và phân tích nguyên nhân bằng bằng chứng.
5. **Safe Cleaner:** Quét file tạm, dung lượng, cache phù hợp, file trùng và quản lý xóa an toàn.
6. **App & Startup Manager:** Installed applications, official uninstallers, startup analysis và quản lý ứng dụng nền.
7. **Windows Health & Repair:** System integrity, SFC/DISM, Defender, update diagnostics và storage health.
8. **Safe Optimization Lab:** CPU/GPU/RAM/SSD optimization, Gaming Profiles, services analysis và đo hiệu quả trước–sau.
9. **History & Recovery:** Snapshots, audit logs, change history, rollback khi khả thi và xuất báo cáo.

Hệ thống phải có Measurement Engine, Hardware Abstraction Layer, Evidence-Based Diagnostics, Safe Action Executor và Quality Gates.

Không triển khai API/AI bên ngoài trong phiên bản chính. Chỉ thiết kế khả năng mở rộng trong tương lai nếu không gây phức tạp không cần thiết.

## 4. Nhiệm vụ đầu tiên: Audit Phase 00

**Chưa bắt đầu Phase 01.**

Thực hiện kiểm toán toàn bộ repository:

- Kiểm tra sự đầy đủ và nhất quán của 83 file được báo cáo.
- Xác minh AGENTS.md, ADRs, architecture, roadmap, yêu cầu và tài liệu kỹ thuật.
- Kiểm tra solution, cấu hình .NET/WPF, build và dependency management.
- Tự thực hiện lại Release build, tests, lint và script validations.
- Kiểm tra CI và khả năng tái lập build trên môi trường Windows phù hợp.
- Kiểm tra dependency licensing, supply-chain risks và chính sách bảo mật.
- Xác minh ZIP/checksum nếu còn trong repository.
- Rà soát scripts nhằm phát hiện thao tác có thể ảnh hưởng Windows, dữ liệu, Registry, Services, drivers hoặc các phân vùng.
- Kiểm tra các tiêu chí an toàn có được thực thi trong thiết kế và tests, không chỉ được nhắc tới trong tài liệu.
- Đánh giá tính khả thi của từng phase và những phụ thuộc kỹ thuật còn thiếu.

Không sửa Windows thật trong quá trình audit.

Nếu phát hiện lỗi repository, chỉ sửa trong phạm vi dự án trên nhánh riêng sau khi xác minh nguyên nhân. Không xóa hoặc ghi đè file ngoài phạm vi.

## 5. Nguyên tắc an toàn tuyệt đối

- Mặc định hoạt động read-only.
- Không thay đổi Registry, Windows Services, driver, bootloader, firmware, security settings hoặc dữ liệu cá nhân khi chưa được người dùng phê duyệt rõ ràng.
- Không tự động ép xung, undervolt, tắt Defender hoặc Windows Update.
- Không viết hoặc cài kernel driver tùy ý.
- Không triển khai các tweak Windows không có bằng chứng.
- Không dùng các lệnh dọn dẹp Git có thể xóa dữ liệu chưa được kiểm tra.
- Không chạy stress test nặng hoặc thay đổi phần cứng trên máy thật nếu chưa được cho phép.
- Tách privileged operations khỏi ứng dụng thông thường.
- Mọi thao tác thay đổi hệ thống phải có preconditions, validation, audit log và rollback khi thực sự khả thi.
- Không tuyên bố restore point có thể hoàn tác mọi hành động.

Các tính năng rủi ro cao phải được kiểm thử trên môi trường cách ly trước khi được cân nhắc chạy trên máy thật.

## 6. Độ chính xác và độ tin cậy

Không được tạo số liệu phần cứng giả trong ứng dụng production.

Mỗi measurement phải có source, timestamp, unit, device identity, sampling semantics và validity status.

Không được suy luận nguyên nhân lỗi nếu chỉ có dấu hiệu tương quan.

Nếu thiếu dữ liệu, phải trả về Unsupported, Unknown hoặc Insufficient Evidence.

Nghiên cứu API chính thức của Microsoft, Intel, NVIDIA, AMD và các dự án như LibreHardwareMonitor, PresentMon, CapFrameX theo giấy phép hợp lệ.

Phân biệt rõ việc đọc cảm biến, thu thập frametime, đo công suất và suy luận hiệu năng.

Mọi benchmark phải có phương pháp đo nhất quán, điều kiện so sánh rõ ràng và khả năng tái lập.

## 7. Quy tắc kỹ thuật và Git

- Giữ kiến trúc modular, có thể thay đổi adapter mà không phải viết lại toàn bộ ứng dụng.
- Không tự ý thay công nghệ cốt lõi nếu chưa có lý do và ADR.
- Không over-engineer, không tạo module hoặc dependency vô ích.
- Không xóa tests để làm pipeline xanh.
- Không chèn mock telemetry vào production.
- Không tự ý thay đổi nhiều module ngoài phạm vi công việc.
- Mỗi thay đổi có tests, tài liệu và review tương ứng.
- Sử dụng feature branch, commit có ý nghĩa và xem xét Git diff.
- Không force push, reset phá dữ liệu, xóa file chưa theo dõi hoặc merge vào main nếu chưa được phê duyệt.
- Không tuyên bố đạt chất lượng thương mại chỉ dựa trên build thành công.

## 8. Lộ trình bắt buộc

Thực hiện theo thứ tự:

- Phase 00: Foundation & Safety Architecture.
- Phase 01: Trusted Hardware Monitor.
- Phase 02: Gaming Performance Lab.
- Phase 03: System Diagnostics & Evidence Engine.
- Phase 04: Safe System Maintenance.
- Phase 05: Evidence-Based Optimization.
- Phase 06: Compatibility, Hardening & Release.

Có thể lập kế hoạch toàn bộ dự án ngay từ đầu, nhưng chỉ triển khai theo từng phase với Quality Gate riêng.

Không tự chuyển phase nếu còn blocker nghiêm trọng hoặc tiêu chí nghiệm thu chưa đạt.

## 9. Yêu cầu báo cáo

Sau khi audit Phase 00, cung cấp:

1. Tình trạng thực tế của repository.
2. Những vấn đề phát hiện, phân loại Critical/High/Medium/Low.
3. Các thay đổi đã thực hiện, nếu có.
4. Kết quả build/test/lint thực tế với bằng chứng.
5. Kiểm tra an toàn và tương thích.
6. Danh sách yêu cầu hoặc thành phần còn thiếu.
7. Kết luận PASS/CONDITIONAL PASS/FAIL của Phase 00.
8. Đề xuất kế hoạch chi tiết Phase 01 và điều kiện nghiệm thu.

Không tự khẳng định PASS nếu chưa có đủ bằng chứng.

**Bắt đầu bằng việc audit Phase 00. Sau đó báo cáo kết quả để tôi phê duyệt trước khi bước vào Phase 01.**

Đây là dự án phần mềm hệ thống nghiêm túc, không phải prototype dùng thử. Mọi quyết định cần phục vụ mục tiêu phát triển ổn định, an toàn, hiệu quả và có thể bảo trì lâu dài.
