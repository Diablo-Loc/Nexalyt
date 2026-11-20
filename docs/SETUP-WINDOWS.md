# Setup trên Windows

## Vị trí và prerequisites

Giữ project root tên `Nexalyt`; hiện tại: `D:\HocTap\18_NEXALYT\Nexalyt`. Đây là repo nguồn; parent folder do người dùng chọn không cần đổi tên. Dùng tài khoản thường, không Run as administrator.

Cần Windows 11 x64 còn được servicing, PowerShell 7.2+ và .NET **SDK 10.0.404 x64**. Git chỉ cần cho version control. WPF CLI build không cần cài Visual Studio. Nếu dùng IDE, chọn phiên bản hỗ trợ SDK đã pin theo tài liệu Microsoft.

Tải SDK thủ công từ [Microsoft .NET 10](https://dotnet.microsoft.com/en-us/download/dotnet/10.0); xác minh publisher/hash theo nguồn Microsoft. SDK khác version sẽ không được dùng tự động. Scripts không cài SDK, runtime, driver, service, certificate hoặc tool toàn cục. Xem DEPENDENCIES.md khi cập nhật patch.

Nếu giải nén ZIP, giữ cấu trúc `Nexalyt/` một cấp và file ẩn như .github/.codex/.editorconfig. Không chạy lệnh đổi ExecutionPolicy/Defender. Nếu Windows chặn script tải về, kiểm tra nguồn/nội dung và xử lý theo chính sách máy hoặc nhờ quản trị viên; bộ starter không có bypass script. Không tắt Controlled Folder Access để chạy dự án.

## Trình tự

Mở PowerShell 7 tại root:

```powershell
pwsh -NoProfile -File ./scripts/doctor.ps1
pwsh -NoProfile -File ./scripts/verify.ps1
```

Verify restore dependency test (cần NuGet.org), tạo cache/temp trong checkout, build Release, kiểm tra format/architecture/naming và chạy tests synthetic. Không mở cửa sổ app hoặc đo hệ thống. Kết quả TRX: `artifacts/test-results/Nexalyt.Tests.trx`.

Các bước riêng, khi cần điều tra lỗi:

```powershell
pwsh -NoProfile -File ./scripts/check-repository.ps1
pwsh -NoProfile -File ./scripts/restore.ps1
pwsh -NoProfile -File ./scripts/build.ps1
pwsh -NoProfile -File ./scripts/lint.ps1
pwsh -NoProfile -File ./scripts/test.ps1
```

Không gọi build/test no-restore trước restore thành công. Lint chỉ kiểm tra; nếu cần sửa formatting có chủ ý:

```powershell
dotnet format Nexalyt.slnx --no-restore
```

Mở inactive shell thủ công, chỉ khi người dùng chủ động chọn kiểm tra UI:

```powershell
dotnet run --project ./src/Nexalyt.Desktop --configuration Release --no-build --no-restore
```

Phase01C shows typed CPU/RAM/battery cards with inactive N/A, quality/friendly explanation and explicit refresh/cancel; technical metadata is under Advanced Details. Refresh uses the inactive provider only; timer never polls hardware. No fixture numbers, recording, optimizer or native activation. Release executable: `src/Nexalyt.Desktop/bin/Release/net10.0-windows/Nexalyt.exe`; no installer or startup task. Owner allows reviewed inactive UI smoke, not native activation or full UI/lab certification; hard native close/timeout containment remains pending (ADR0012).

## ZIP nguồn

ADR0015 integration tests now start/stop owned supplied-data console fixture processes (no UI/native/hardware); this is an explicit owner-approved exception to historical no-child-process tests, not a collector activation command. A source ZIP remains optional; no ZIP is required after each milestone.

For Phase01C review choose an unused archive name (increment suffix if present); preserve all previous archives. Example below is separate from the delivered Source archive:

```powershell
pwsh -NoProfile -File ./scripts/package-source.ps1 -ArchiveName Nexalyt-Phase01C-Review-20261021-01.zip
pwsh -NoProfile -File ./scripts/verify-source-archive.ps1 -ArchiveName Nexalyt-Phase01C-Review-20261021-01.zip
```

The default archive name below is retained for legacy Phase00 use; all scripts still refuse overwrite.

```powershell
pwsh -NoProfile -File ./scripts/package-source.ps1
```

Lệnh chạy verify trước khi tạo `artifacts/Nexalyt-Phase00-Remediated.zip`, in SHA256 và xác minh từng entry/hash với exact manifest `config/source-archive-manifest.json`. Bản Starter gốc không bị ghi đè. File ngoài allowlist, secret pattern hoặc loại nhạy cảm làm preflight thất bại trước tạo ZIP. Không có scanner bảo đảm mọi secret; review manifest/content vẫn bắt buộc. Khi thêm source phải cập nhật manifest có chủ ý. Không có script xóa đệ quy.

Kiểm tra lại archive:

```powershell
pwsh -NoProfile -File ./scripts/verify-source-archive.ps1
```

Nếu đã có ZIP, dùng `-ArchiveName Nexalyt-Phase00-Review2.zip` cho cả hai scripts; chỉ tên file ZIP, không path. Không xóa bản cũ tự động. Full suite và configuration TRX cùng nằm trong artifacts/test-results.

## Git và CI

Theo phê duyệt remediation, đã tạo baseline Git `4529dee` trên main và làm việc trên `audit/phase-00-remediation`; main giữ baseline. Không push/merge/release. ZIP nguồn không chứa .git, nên checkout giải nén mới cần chủ dự án review rồi tự quản lý version control riêng; không nhầm nó với repo đã có lịch sử. GitHub upload/protection/workflow run còn pending và cần authorization. Không có auto release/deploy/signing.

Máy local audit là Home 23H2 ngoài servicing; không tự cập nhật nó. Doctor không xác nhận lifecycle. Xem COMPATIBILITY.md và SUPPORTED-ENVIRONMENT-TEST-PLAN.md trước nghiệm thu; local build xanh không đóng M03.

## Gói EXE portable development

Sau khi verify đạt, checkpoint source và build Release đúng commit (working tree sạch), tạo gói mới bên trong artifacts:

```powershell
pwsh -NoProfile -File ./scripts/build.ps1
pwsh -NoProfile -File ./scripts/package-preview.ps1 -OutputDirectory artifacts/Nexalyt-Phase01-Development
```

Script chỉ copy14 runtime files theo allowlist với read leases/checksum, xác minh version commit và runtime10.0.15/rollForward Disable. Không copy đệ quy, secrets/PDB/test/recording, không ghi đè target cũ, không cài hay chạy app. Gói có `ui/Nexalyt.exe`, `collector/`, README và14 hashes/source trong package-review.json. Đây là bản unsigned development, INACTIVE/N/A vì không có preview.json/lab.json; không phải Private Beta hoặc bản Live đã được cấp quyền. Người dùng mở EXE quyền thường để xem UI; không sửa manifest/ACL hoặc chạy Admin để vượt gate. Native activation/trusted private deployment và các điều kiện nghiệm thu vẫn riêng; script không cấp quyền chạy collector hoặc ghi phiên xuống đĩa.
