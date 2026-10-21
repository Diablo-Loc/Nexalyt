# Dependency management

SDK: exact 10.0.402, rollForward disable, preview false. Baseline metadata [S01] tại SOURCES.md. Không tự dùng SDK mới nhất trên máy. Patch update qua PR: metadata/provenance + security advisories + build/test + lock review; pin không phải lý do giữ bản có lỗ hổng.

Ứng dụng Phase 00 không có third-party PackageReference; test framework nằm trong Directory.Packages.props. NuGet.Config clear inherited feeds, chỉ nuget.org với mapping. Dependency lock có transitive graph/content hashes. Restore mặc định locked; không dùng ignore-failed-sources hoặc tắt audit để build xanh.

Quy trình cập nhật khi người dùng cho phép:

```powershell
pwsh -NoProfile -File ./scripts/restore.ps1 -UpdateLock
pwsh -NoProfile -File ./scripts/verify.ps1
```

Trước lệnh đầu, sửa version có chủ ý trong global.json hoặc Directory.Packages.props, xem release/advisory/license từng gói, review diff packages.lock.json và chạy lại toàn bộ gates liên quan. Không commit .packages cache. Nếu NuGet feed/audit mất mạng, ghi trạng thái chưa kiểm tra, không báo pass giả.

Production offline-first nghĩa là app không cần server; **không** nghĩa là checkout mới có thể restore không mạng. Build offline cần đúng SDK/targeting packs/package cache đã được owner chuẩn bị và xác minh, cùng lock files. Không phát triển dependency mirror hoặc tự phân phối gói mà chưa review license.

Test adapter kéo theo Microsoft.Testing.Extensions.Telemetry và Microsoft.ApplicationInsights; đây là test-only, không phải dependency app. Scripts đặt DOTNET_CLI_TELEMETRY_OPTOUT=1 và TESTINGPLATFORM_TELEMETRY_OPTOUT=1 trong process rồi khôi phục môi trường cũ; không chỉnh privacy setting của Windows. Theo [tài liệu telemetry Microsoft](https://learn.microsoft.com/en-us/dotnet/core/testing/microsoft-testing-platform-telemetry), opt-out áp dụng cho testing platform. Không tuyên bố đã thực hiện packet-capture chứng minh zero outbound traffic.

CI actions pin SHA đã đối chiếu qua GitHub API ngày 2026-10-21. Dependabot đề xuất updates, không auto-merge. Hosted runner image được GitHub servicing; không pin được toàn bộ OS image bit-for-bit bằng `windows-2025`. Deterministic compilation không đồng nghĩa source ZIP hoặc environment tái lập tuyệt đối.
