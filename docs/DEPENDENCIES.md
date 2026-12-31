# Dependency management

2026-12-10: owner-approved isolated latency helper uses TraceEvent4.0.2 only, with
exact effective graph/content hashes in its lock. Desktop has no TraceEvent
reference. Optional native/symbol/relogger package assets are excluded from the
product catalog; reader-only integration and fixed native session ABI are in
[ADR0017](adr/0017-isolated-windows-latency.md). Advisory lookup on nuget.org found
no vulnerable packages in the effective helper graph (point-in-time, not a security
guarantee). Evidence: artifacts/diagnostics-upgrade-20261210/latency-advisories-1.log.
No real-source activation or redistribution/legal acceptance is implied.

2026-11-20: The checkout now pins SDK 10.0.404 and runtime 10.0.15, with roll-forward still disabled. This uses the existing signed Microsoft x64 installation and keeps the package locks. Microsoft documents the [November 10 security servicing release](https://github.com/dotnet/core/blob/main/release-notes/10.0/10.0.15/10.0.15.md).

Owner-approved2026-11-02 SDK update: historical exact10.0.403/runtime10.0.14, rollForward disable/preview false. Microsoft [release metadata](https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json) and [release notes](https://github.com/dotnet/core/blob/main/release-notes/10.0/10.0.14/10.0.14.md) identify the2026-10-25 security patch. Local SDK .version identifies win-x64/10.0.403; dotnet.exe Authenticode Valid/Microsoft. Existing installation used; no installer/SDK/runtime/OS update executed by this work. Same built-in API/license boundary, no new package/version/transitives; new fixture lock records project refs only. Full new-patch gate results in Phase01 plan. Older baseline evidence stays historical; future updates still need provenance/advisory/lock/build/test review.

01E research only: [Proposed ADR0013](adr/0013-bounded-history-recording-design.md) compares RAM, framed files and Microsoft.Data.Sqlite. No exact package/bundle/engine selected, downloaded or licensed for adoption; no app/test dependency/lock/source-guard change. Before any addition present the exact native/transitive graph, provenance/hash/license/advisory/Windows support and configuration diff, then wait for approval. Do not execute install/SQL/encryption commands from documentation examples; current gates remain.

SDK: exact 10.0.404, rollForward disable, preview false. Baseline metadata [S01] tại SOURCES.md. Không tự dùng SDK mới nhất trên máy. Patch update qua PR: metadata/provenance + security advisories + build/test + lock review; pin không phải lý do giữ bản có lỗ hổng.

Ứng dụng Phase 00 không có third-party PackageReference; test framework nằm trong Directory.Packages.props. NuGet.Config clear inherited feeds, chỉ nuget.org với mapping. Dependency lock có transitive graph/content hashes. Restore mặc định locked; không dùng ignore-failed-sources hoặc tắt audit để build xanh.

Remediation L01: test-only YamlDotNet 18.1.2 (MIT, source commit 96e95091cd4f554fe0e6b5adfdd78032aed87272) và Tomlyn 0.19.0 (BSD-2-Clause, ee3e3ca5b1f016b0db21ceb74d6c85d28a08ca16). Bản 1.0.7-rc.3 nâng thư viện kiểm thử YAML theo [GHSA-r5w3-c3gf-w53h](https://github.com/advisories/GHSA-r5w3-c3gf-w53h). Đã kiểm tra nuspec trên NuGet. YamlDotNet net10.0 và Tomlyn net8.0 không khai báo phụ thuộc bổ sung. PrivateAssets=all trong test project; app graph không đổi. Syntax parsers dùng cho controlled repository fixtures, không parse report người dùng hoặc deserialize arbitrary object. Phiên bản pin được chọn có chủ ý, không tuyên bố latest; update qua quy trình review/audit. Xem SOURCES.md và THIRD-PARTY-NOTICES.md.

Quy trình cập nhật khi người dùng cho phép:

```powershell
pwsh -NoProfile -File ./scripts/restore.ps1 -UpdateLock
pwsh -NoProfile -File ./scripts/verify.ps1
```

Trước lệnh đầu, sửa version có chủ ý trong global.json hoặc Directory.Packages.props, xem release/advisory/license từng gói, review diff packages.lock.json và chạy lại toàn bộ gates liên quan. Không commit .packages cache. Nếu NuGet feed/audit mất mạng, ghi trạng thái chưa kiểm tra, không báo pass giả.

Production offline-first nghĩa là app không cần server; **không** nghĩa là checkout mới có thể restore không mạng. Build offline cần đúng SDK/targeting packs/package cache đã được owner chuẩn bị và xác minh, cùng lock files. Không phát triển dependency mirror hoặc tự phân phối gói mà chưa review license.

Test adapter kéo theo Microsoft.Testing.Extensions.Telemetry và Microsoft.ApplicationInsights; đây là test-only, không phải dependency app. Scripts đặt DOTNET_CLI_TELEMETRY_OPTOUT=1 và TESTINGPLATFORM_TELEMETRY_OPTOUT=1 trong process rồi khôi phục môi trường cũ; không chỉnh privacy setting của Windows. Theo [tài liệu telemetry Microsoft](https://learn.microsoft.com/en-us/dotnet/core/testing/microsoft-testing-platform-telemetry), opt-out áp dụng cho testing platform. Không tuyên bố đã thực hiện packet-capture chứng minh zero outbound traffic.

CI actions pin SHA đã đối chiếu qua GitHub API ngày 2026-10-21. Dependabot đề xuất updates, không auto-merge. Hosted runner image được GitHub servicing; không pin được toàn bộ OS image bit-for-bit bằng `windows-2025`. Deterministic compilation không đồng nghĩa source ZIP hoặc environment tái lập tuyệt đối.
