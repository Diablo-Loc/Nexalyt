# Optional development research tools

Thứ tự nghiên cứu: tài liệu kỹ thuật chính thức -> mã nguồn được công bố hợp lệ -> phân tích thông thường/thử nghiệm độc lập -> chỉ đề xuất công cụ bổ sung khi vẫn thiếu bằng chứng cho cơ chế quan trọng. Mỗi đề xuất phải ghi câu hỏi, evidence hiện có, khoảng trống và giá trị mong đợi.

## REA — Reverse Engineer Anything

Trạng thái: documented optional candidate, chưa cài/kích hoạt/sử dụng, chưa chọn distribution URL hoặc version; không suy đoán project identity chỉ từ tên. Hoàn tất audit/remediation Phase00 và trình owner trước khi cân nhắc đề xuất. REA không là dependency, MCP server, Codex hook, CI step hay production feature của Nexalyt.

Trước bất kỳ install/use: xác minh exact project/version/commit, nguồn chính thức và artifact hashes/signatures, license và quyền phân tích, direct/transitive dependencies/native tools, Windows support/resources/privileges/network behavior, các thay đổi MCP/Codex configuration cần thiết, phạm vi file/process truy cập, rủi ro và cách gỡ/khôi phục cấu hình. Trình plan + config diff cụ thể và chờ phê duyệt rõ ràng; không chạy bootstrap script để tìm hiểu nó sẽ làm gì.

Chỉ phân tích phần mềm/artifact được phép theo owner authorization và license/terms phù hợp, trong môi trường phát triển cách ly. Không bypass protection/access controls, lấy secrets hoặc copy proprietary source/components vào Nexalyt. Không cho REA quyền tác động máy thật hoặc auto-execute findings.

Mỗi phát hiện lưu provenance (tool/version/settings/target hash/method/uncertainty), đối chiếu official technical docs, legal source hoặc independent controlled experiment. Output REA chỉ là hypothesis tới khi được corroborate; không dùng để tuyên bố causal diagnosis hay cải thiện hiệu năng chưa đo.

REA chỉ phục vụ nghiên cứu development. Production integration hoặc phân phối kèm cần nhu cầu/ADR/license/security review và approval riêng; không được đưa vào app chỉ vì đã có trên máy dev. Việc thêm candidate này không thay đổi stack, architecture, roadmap, safety hoặc quality gates.
