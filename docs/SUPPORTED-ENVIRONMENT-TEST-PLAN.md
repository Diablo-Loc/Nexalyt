# M03 — supported client verification plan

Status: waiting for owner-provided, authorized environment. No host provisioning or update authorized. Finding severity remains Medium. Local automated passes cannot close it.

1. Owner chọn Windows 11 x64 client đang được Microsoft servicing ở đúng ngày test; ghi edition, DisplayVersion, build/UBR và patch date bằng kiểm tra read-only. Đối chiếu lifecycle edition cụ thể và .NET 10 supported OS trong COMPATIBILITY.md. Ví dụ Home/Pro 25H2 chỉ là ứng viên, phải xác minh lại; không mặc định 23H2/24H2 đủ điều kiện.
2. Dùng máy lab/VM được phép với tài khoản thường; giữ security controls hiện hữu, không tắt Defender/HVCI/Secure Boot. Không yêu cầu admin cho Nexalyt. VM đủ kiểm tra foundation, không chứng minh sensors/timing/GPU laptop.
3. Xác minh SHA256 archive và commit/baseline reference; giải nén vào thư mục riêng tên Nexalyt. Chuẩn bị SDK 10.0.402 x64 và PowerShell 7.2+ theo chính sách của chủ môi trường. Repo không cài/update tool hay OS tự động.
4. Chạy doctor.ps1 rồi verify.ps1 từ project root. Ghi transcript, Release warnings/errors, full-suite TRX có cả Configuration/Safety, 27 packaging regressions, locked restore và repository/script checks. Nếu cần TRX riêng, chạy validate-config.ps1 sau build; không phải gate bị bỏ khi suite đã bao gồm nhóm này. Chạy advisory query như trong báo cáo. Ghi provenance/environment/date, không đưa username/serial/raw trace vào source archive.
5. Chạy package-source.ps1 với ArchiveName riêng chưa tồn tại, rồi verify-source-archive.ps1 cùng tên. So sánh exact entry list/hash với manifest và kiểm tra không có artifact, binary, credentials. Giữ evidence ngoài source manifest.
6. UI smoke/accessibility chỉ chạy sau authorization riêng; không cần UI để đóng foundation build/test aspect. Hardware/live modules không nằm trong phép thử này.
7. Reviewer độc lập đánh giá evidence, xác nhận không có Windows mutation, chỉ sau đó đề nghị đóng M03 và owner nghiệm thu Phase00. Không coi GitHub workflow đã cấu hình là một run thực tế. Không chuyển Phase01 bằng kế hoạch này.

Commands dùng cùng repo scripts trong SETUP-WINDOWS.md; không có lệnh Registry write, Services, repair, driver, firmware hoặc optimization. Nếu chưa có environment, ghi Blocked (evidence unavailable), không hạ severity/đổi target để PASS.
