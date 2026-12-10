# Third-party inventory and license review status

The optional sensor Preview calls installed Windows DXCore and NVIDIA NVML libraries from System32. The Preview verifies the reviewed hashes and uses the user's existing driver installation. Packages do not copy or redistribute those DLLs. NVIDIA runtime support and final redistribution/release review remain separate. See the [NVIDIA NVML reference](https://docs.nvidia.com/deploy/nvml-api/latest/index.html).

Phase 00 source archive không chứa SDK, NuGet binaries, sensor driver hoặc PresentMon executable. Restore tải test/build dependencies từ NuGet. Metadata/lock files không là legal clearance cho sản phẩm.

| Component | Tình trạng | License / hành động cần làm |
| --- | --- | --- |
| .NET / WPF runtime and SDK | Toolchain/framework; không đóng gói binary trong ZIP nguồn | [.NET licensing](https://github.com/dotnet/core/blob/main/LICENSE.TXT); xem license/notices của distribution Microsoft thực tế nếu ship runtime |
| Microsoft.NET.Test.Sdk, MSTest | Development only, exact versions trong Directory.Packages.props | Microsoft open-source test components; kiểm tra .nuspec/license từng package + transitives khi release tooling; không ship vào app |
| LibreHardwareMonitor | Planned, chưa chọn version/artifact, chưa tích hợp | [MPL-2.0](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/master/LICENSE); [notices](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/master/THIRD-PARTY-NOTICES.txt) còn có các component license khác, gồm PawnIO.Modules/LGPL-2.1. Rà soát đúng artifact, không kết luận toàn bộ chỉ MPL. |
| PresentMon | Planned, chưa chọn artifact, chưa tích hợp | [MIT](https://github.com/GameTechDev/PresentMon/blob/main/LICENSE.txt); giữ copyright/permission notices khi phân phối phần thuộc license. [THIRD_PARTY](https://github.com/GameTechDev/PresentMon/blob/main/THIRD_PARTY.txt) phụ thuộc edition/artifact. |
| Microsoft Windows APIs | Planned, chỉ tham khảo hợp đồng | Calling documented APIs không cấp quyền sao chép DLL/driver/SDK binaries; kiểm tra redistribution terms khi đóng gói. |
| GitHub Actions | CI infrastructure, SHA pinned | Upstream licenses không tự cấp license cho ứng dụng Nexalyt |

MPL có nghĩa vụ đối với Covered Software, source availability và notices khi phân phối; file-level copyleft không mặc nhiên yêu cầu mở toàn bộ ứng dụng riêng. Phải review ranh giới modified files/larger work và license của dependencies. LGPL thành phần native/driver có nghĩa vụ riêng cần counsel/reviewer xác nhận theo cách liên kết/phân phối. Không né nghĩa vụ chỉ bằng cách tách DLL.

Trước sensor/capture integration: ghi release/commit, URL chính thức, SHA256, signature nếu có, component/transitive list, license expression, notices, source/source-offer obligations, modified files, native/driver content, vulnerability status, reviewer và redistribution decision. Gate chưa đóng thì không bundle/activate.

Nguồn và ngày đối chiếu: [docs/SOURCES.md](docs/SOURCES.md). App license decision: [LICENSE-DECISION.md](LICENSE-DECISION.md).

## Test dependency graph đã restore

Metadata .nuspec trong cache NuGet chính thức đã được đọc ngày 2026-10-21; các package sau khai báo license expression MIT. Chỉ graph resolved trong lock được liệt kê, không bundle binary vào source ZIP. Đây là inventory, chưa phải SBOM release.

| Package | Version |
| --- | --- |
| Microsoft.NET.Test.Sdk | 18.11.0 |
| MSTest.TestFramework | 4.5.1 |
| MSTest.TestAdapter | 4.5.1 |
| MSTest.Analyzers | 4.5.1 |
| Microsoft.TestPlatform.ObjectModel | 18.11.0 |
| Microsoft.TestPlatform.TestHost | 18.11.0 |
| Microsoft.CodeCoverage | 18.11.0 |
| Microsoft.Testing.Platform | 2.5.1 |
| Microsoft.Testing.Platform.MSBuild | 2.5.1 |
| Microsoft.Testing.Extensions.Telemetry | 2.5.1 |
| Microsoft.Testing.Extensions.TrxReport.Abstractions | 2.5.1 |
| Microsoft.ApplicationInsights | 2.23.0 |

## Remediation configuration parsers (test-only)

Downloaded exact .nuspec files were checked on 2026-10-21: [YamlDotNet 16.3.0](https://www.nuget.org/packages/YamlDotNet/16.3.0), MIT; [Tomlyn 0.19.0](https://www.nuget.org/packages/Tomlyn/0.19.0), BSD-2-Clause. Neither selected net8.0 asset adds a dependency. These two are not covered by the preceding all-MIT table claim and are not shipped in Nexalyt app/source ZIP binaries. If redistributing development tooling binaries, retain exact upstream copyright/license/notices, including BSD conditions. Source commits and content hashes are recorded in dependency documentation/lock. Legal release clearance remains separate.

REA is not installed, selected, downloaded or distributed; identity/version/license remain unverified, not a cleared dependency. See docs/RESEARCH-TOOLS.md before proposing any use.

## WinUtil configuration reference (Phase 05)

Selected Registry preference facts were referenced from ChrisTitusTech/winutil,
commit 70c23c80641d7370532af2f619b2842658600842, under MIT. Nexalyt uses its own
typed writers and recovery; it does not bundle or execute WinUtil scripts.
Copyright (c) 2022 CT Tech Group LLC. The full MIT notice is retained in
[docs/SOURCES.md](docs/SOURCES.md). optimizerDuck GPLv3 implementation code was
not integrated; its public README/license were used only to compare scope.

## Phase07 binary distribution

### rc.2 portable-sensor correction

The rc.1 distribution is held: its optional sensor deployment did not provide portable CPU/thermal coverage. rc.2 adds an isolated Nexalyt.SensorHost with unmodified LibreHardwareMonitorLib0.9.6 and locked dependencies; exact terms and corresponding upstream-source links are in [sensor notices](installer/SENSOR-NOTICES.md), also installed under notices/. The official signed PawnIO2.2.0 installer is included unchanged for explicit user-controlled installation; it is never installed automatically or removed as a shared driver. This supersedes the rc.1 "no sensor component redistributed" description below. No library/driver is copied from the owner's existing installation.

The installer bundles Microsoft .NET runtime10.0.15 (NETCore + WindowsDesktop + host/fxr), including the actual Microsoft LICENSE.txt and ThirdPartyNotices.txt under runtime/. The SDK, test packages, ASP.NET runtime and machine Windows/NVIDIA DLLs are not shipped. Runtime security patches require a rebuilt Nexalyt installer; the private runtime is not serviced by a machine-wide .NET update.

PresentMon2.6.0 x64 is shipped unchanged with its exact LICENSE.txt and THIRD_PARTY.txt under ui/gaming/. SHA256 B2A706BC6AD475749E3B7E3409263AA1E6906D45BDCF993F6DBC0F660188F1AF. The Nexalyt ETW relay is the existing reviewed application helper. No LHM/PawnIO driver, IntelMSR/Smbus module or external optimization script is redistributed by this RC; qualified optional sensors require their separately reviewed pre-existing prerequisites. No driver is installed or removed.

Installer compiled with the existing official Inno Setup6, Jordan Russell / Martijn Laan, https://jrsoftware.org/. Inno permits commercial and free distribution under its bundled license. No Inno implementation source was copied or modified. The installer retains its upstream notices.

## Chris Titus Tech WinUtil 26.11.13

WinUtil is copyright (c) 2022 CT Tech Group LLC and contributors, MIT licensed.
Source: https://github.com/ChrisTitusTech/winutil/releases/tag/26.11.13
The complete MIT notice is shipped at ui/ThirdParty/WinUtil/LICENSE.
Nexalyt adds an embedding adapter; WinUtil's functions, catalogs and assets remain
from the pinned upstream release. Nexalyt is an independent integration.
Third-party packages downloaded by WinUtil retain their respective licenses.

## Microsoft TraceEvent latency helper · 2026-12-10

Microsoft.Diagnostics.Tracing.TraceEvent4.0.2 and its FastSerialization component,
Microsoft.Diagnostics.NETCore.Client0.2.661903,
Microsoft.Extensions.Logging.Abstractions8.0.3,
Microsoft.Extensions.DependencyInjection.Abstractions8.0.2,
System.Reflection.TypeExtensions4.7.0: Microsoft/.NET Foundation and contributors,
MIT. Exact packages/hashes are in the latency helper lock; framework-provided
assemblies use the already pinned Microsoft runtime notices. The source/product
license of Nexalyt is unchanged. LatencyMon is not bundled.

Upstream: [TraceEvent](https://github.com/microsoft/perfview/tree/v4.0.2),
[Microsoft diagnostics](https://github.com/dotnet/diagnostics),
[Microsoft runtime components](https://github.com/dotnet/runtime).
Optional KernelTraceControl, msdia, Dia2 and TraceRelogger binaries are not in the
latency product catalog. See [ADR0017](docs/adr/0017-isolated-windows-latency.md).

The MIT License (MIT)

Copyright (c) .NET Foundation and Contributors
Copyright (c) Microsoft Corporation.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
