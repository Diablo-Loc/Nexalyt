# Nexalyt — System Performance Suite

Windows 11 x64 · C# 14 / .NET 10 LTS · WPF / MVVM · modular monolith · offline-first.

Đây là **Phase 00: nền tảng phát triển**, chưa phải sản phẩm thương mại hoàn chỉnh. Có shell WPF, dữ liệu synthetic, hợp đồng measurement, kiểm tra kiến trúc/an toàn, lint/build/test và CI. Chưa có collector thật, chẩn đoán, storage, benchmark hay tối ưu. Không có bằng chứng tăng FPS, giảm stutter hoặc kéo dài tuổi thọ.

## Bắt đầu trên Windows

Hiện tại: Phase00 remediation, chờ nghiệm thu. Xem [PROJECT_STATUS](PROJECT_STATUS.md), [finding ledger](docs/audit/PHASE00-FINDINGS.md), [official handover](docs/OFFICIAL-HANDOVER.md) và [9 nhóm sản phẩm](docs/PRODUCT-MODULES.md). Chỉ thêm thiết kế/contracts/mô phỏng Safe Action, không sửa Windows. REA là [ứng viên tùy chọn chưa cài](docs/RESEARCH-TOOLS.md).

Đọc [SETUP-WINDOWS](docs/SETUP-WINDOWS.md), [STATUS](docs/STATUS.md), [SAFETY](docs/SAFETY.md), [QUALITY-GATES](docs/QUALITY-GATES.md), rồi [CODEX-HANDOFF](docs/CODEX-HANDOFF.md).

Tại project root `Nexalyt`, PowerShell 7, tài khoản thường:

```powershell
pwsh -NoProfile -File ./scripts/doctor.ps1
pwsh -NoProfile -File ./scripts/verify.ps1
```

Lần restore đầu cần NuGet.org. Script chỉ ghi build/cache/results trong checkout, không tự cài công cụ hoặc sửa Windows. Không chạy shell đồ họa tự động. Có thể mở mẫu synthetic thủ công sau build:

```powershell
dotnet run --project ./src/Nexalyt.Desktop --configuration Release --no-build --no-restore
```

## Tài liệu

| Nội dung | Điểm vào |
| --- | --- |
| Yêu cầu và lộ trình 00–06 | [REQUIREMENTS](docs/REQUIREMENTS.md), [ROADMAP](docs/ROADMAP.md) |
| Kiến trúc và quyết định | [ARCHITECTURE](docs/ARCHITECTURE.md), [ADR](docs/adr/README.md) |
| Phép đo và compatibility | [MEASUREMENT-SPECS](docs/MEASUREMENT-SPECS.md), [COMPATIBILITY](docs/COMPATIBILITY.md) |
| Safety và security | [SAFETY](docs/SAFETY.md), [SECURITY](SECURITY.md), [THREAT-MODEL](docs/THREAT-MODEL.md) |
| Gates và testing | [QUALITY-GATES](docs/QUALITY-GATES.md), [TESTING](docs/TESTING.md) |
| Nguồn và giấy phép | [SOURCES](docs/SOURCES.md), [THIRD-PARTY-NOTICES](THIRD-PARTY-NOTICES.md), [DEPENDENCIES](docs/DEPENDENCIES.md) |
| Kết quả kiểm tra | [VALIDATION](docs/VALIDATION.md), [NAME-AUDIT](docs/NAME-AUDIT.md) |

Mỗi module cần human review và các test tương ứng trước khi kích hoạt. CI xanh không tự cho phép sang phase tiếp theo. Tài liệu tiếng Việt; identifier và thông điệp tooling dùng tiếng Anh. Chức năng API/AI chỉ là đề xuất sau Phase 06.
