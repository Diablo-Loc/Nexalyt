# Setup trên Windows

## Vị trí và prerequisites

Giữ project root tên `Nexalyt`; hiện tại: `D:\HocTap\18_NEXALYT\Nexalyt`. Đây là repo nguồn; parent folder do người dùng chọn không cần đổi tên. Dùng tài khoản thường, không Run as administrator.

Cần Windows 11 x64 còn được servicing, PowerShell 7.2+ và .NET **SDK 10.0.402 x64**. Git chỉ cần cho version control. WPF CLI build không cần cài Visual Studio. Nếu dùng IDE, chọn phiên bản hỗ trợ SDK đã pin theo tài liệu Microsoft.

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

Mở synthetic shell thủ công, nếu muốn xem UI:

```powershell
dotnet run --project ./src/Nexalyt.Desktop --configuration Release --no-build --no-restore
```

Số demo 12.5% là fixture, không CPU hiện tại. Output executable ở `src/Nexalyt.Desktop/bin/Release/net10.0-windows/Nexalyt.exe`; không installer, không startup task. Chưa có automated UI smoke/accessibility certification.

## ZIP nguồn

```powershell
pwsh -NoProfile -File ./scripts/package-source.ps1
```

Lệnh chạy verify trước khi tạo `artifacts/Nexalyt-Phase00-Starter.zip`, in SHA256, loại bin/obj/cache/secrets. Giữ file ẩn. Nếu ZIP đã tồn tại, script dừng để tránh ghi đè; người dùng lưu/đổi tên archive cũ rồi chạy lại. Không có script xóa đệ quy.

## Git và CI

Repository này chưa tự init/commit/push. Khi chủ dự án muốn quản lý Git, có thể tự chạy `git init -b main`, xem toàn bộ file và commit; đừng add cache/trace/secrets. Upload GitHub chỉ khi chủ dự án cho phép. Sau upload, chạy workflow Nexalyt CI; owner bật branch protection như QUALITY-GATES.md. Không có auto release/deploy/signing.
