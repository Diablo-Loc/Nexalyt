# Nguồn chính thức — baseline 2026-10-21

Các nguồn sau được đối chiếu khi tạo nền tảng. Branch `main/master` có thể đổi; trước integration phải pin exact release/commit/artifact và review lại. Không có LHM/PresentMon binary hay source copy trong starter. Các thiết kế riêng của Nexalyt là quyết định kỹ thuật, không là bảo đảm của upstream.

| ID | Nguồn | Áp dụng |
| --- | --- | --- |
| S01 | [.NET support](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core), [10.0 release metadata](https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/10.0/releases.json), [supported OS](https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md), [WPF](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/overview/) | .NET 10 LTS, SDK 10.0.404 baseline; servicing updates vẫn cần. WPF là Windows UI. |
| S02 | [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), [LICENSE](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/master/LICENSE), [third-party notices](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/master/THIRD-PARTY-NOTICES.txt), [Mozilla MPL FAQ](https://www.mozilla.org/en-US/MPL/2.0/FAQ/) | Optional sensors; MPL-2.0 và các license thành phần; một số sensor cần quyền quản trị. Không áp dụng ví dụ yêu cầu admin vào shell. |
| S03 | [PresentMon](https://github.com/GameTechDev/PresentMon), [console docs](https://github.com/GameTechDev/PresentMon/blob/main/README-ConsoleApplication.md), [LICENSE](https://github.com/GameTechDev/PresentMon/blob/main/LICENSE.txt), [THIRD_PARTY](https://github.com/GameTechDev/PresentMon/blob/main/THIRD_PARTY.txt) | MIT phần core, third-party riêng; capture/schema/version và HAGS timing limitations. |
| S04 | [High resolution timestamps](https://learn.microsoft.com/en-us/windows/win32/sysinfo/acquiring-high-resolution-time-stamps) | Stopwatch/QPC cho interval, UTC riêng cho timestamp/report. |
| S05 | [GetSystemTimes](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-getsystemtimes) | Kernel gồm idle; processor-group scope trên máy >64 logical CPUs. |
| S06 | [GlobalMemoryStatusEx](https://learn.microsoft.com/en-us/windows/win32/api/sysinfoapi/nf-sysinfoapi-globalmemorystatusex) | Physical/virtual memory snapshot volatile. |
| S07 | [GetSystemPowerStatus](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-getsystempowerstatus) | AC/battery/power status, không thay cho battery wear API. |
| S08 | [ETW model](https://learn.microsoft.com/en-us/windows/win32/etw/about-event-tracing) | Session controller/provider/consumer và event/buffer loss. |
| S09 | [NuGet locking](https://learn.microsoft.com/en-us/nuget/consume-packages/package-references-in-project-files#locking-dependencies), [NuGet auditing](https://learn.microsoft.com/en-us/nuget/concepts/auditing-packages), [MSTest overview](https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-mstest-intro) | Exact graph, locked restore, audit and framework. |
| S10 | [AGENTS.md](https://learn.chatgpt.com/docs/agent-configuration/agents-md), [config reference](https://learn.chatgpt.com/docs/config-file/config-reference) | Repo guidance và project trust/sandbox/approval config; guidance không là security sandbox. |
| S11 | [checkout](https://github.com/actions/checkout), [setup-dotnet](https://github.com/actions/setup-dotnet), [upload-artifact](https://github.com/actions/upload-artifact), [GitHub .NET CI](https://docs.github.com/en/actions/use-cases-and-examples/building-and-testing/building-and-testing-net) | Actions pin commit, contents read, setup SDK theo global.json, upload synthetic TRX only. |

Test package versions xác minh từ official NuGet flat-container feed: Microsoft.NET.Test.Sdk 18.11.0, MSTest.TestFramework 4.5.1, MSTest.TestAdapter 4.5.1. Dependency graph thực tế và content hashes nằm trong packages.lock.json. Các package cũ xuất hiện trong quá trình nghiên cứu không được thêm vào repo.

Không có khẳng định pháp lý về tên thương hiệu Nexalyt: chưa tra cứu trademark/domain/company name. Owner cần clearance trước phát hành thương mại. Nguồn license và risk review không thay cho kiểm tra artifact phân phối thực tế.

## Remediation sources checked 2026-10-21

- [YamlDotNet 16.3.0](https://www.nuget.org/packages/YamlDotNet/16.3.0), [upstream MIT license at package commit](https://github.com/aaubry/YamlDotNet/blob/ae480660f4fb26f3eb0b41c1d1fcf21c0e9d9e73/LICENSE.txt): exact restored nuspec confirms MIT/no extra selected asset dependencies.
- [Tomlyn 0.19.0](https://www.nuget.org/packages/Tomlyn/0.19.0), [upstream license at package commit](https://github.com/xoofx/Tomlyn/blob/ee3e3ca5b1f016b0db21ceb74d6c85d28a08ca16/license.txt): exact nuspec confirms BSD-2-Clause/no extra selected asset dependencies. Used only for TOML validation in tests, not app runtime.
- [Microsoft Windows 11 Home/Pro lifecycle](https://learn.microsoft.com/en-us/lifecycle/products/windows-11-home-and-pro): Home 23H2 no longer serviced at audit date. Edition-specific eligibility and real supported-client evidence remain distinct from compilation.

REA identity/distribution/version not verified or selected. No assertion about its license, Windows support, dependency safety or compatibility is made. The policy requires checking these before proposing installation/use and waiting for approval.

## Phase 05 functional-depth references — 2026-11-28

- WinUtil configuration reference pinned to [70c23c80641d7370532af2f619b2842658600842](https://github.com/ChrisTitusTech/winutil/blob/70c23c80641d7370532af2f619b2842658600842/config/tweaks.json). Selected fixed Registry preferences adapted to Nexalyt's typed, opt-in, original-state writer; no upstream script runtime or universal preset.
- [optimizerDuck license](https://github.com/itsfatduck/optimizerDuck/blob/master/LICENSE): GPLv3. Scope/README reference only; no implementation code integrated.
- [PerfEnergyPreference](https://learn.microsoft.com/en-us/windows-hardware/customize/power-settings/options-for-perf-state-engine-perfenergypreference), [StorNVMe / PCIe ASPM](https://learn.microsoft.com/en-us/windows-hardware/design/component-guidelines/power-management-for-storage-hardware-devices-nvme), [Power Policy Settings](https://learn.microsoft.com/en-us/windows/win32/power/power-policy-settings), [SystemParametersInfoW keyboard/menu parameters](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-systemparametersinfow). Stored preferences and source readback do not prove runtime/driver/performance effects; no SPI setter is added.

WinUtil notice (retained for the selected configuration reference):

MIT License

Copyright (c) 2022 CT Tech Group LLC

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

HKLM/GPU references: [Win32 long paths](https://learn.microsoft.com/en-us/windows/win32/fileio/maximum-file-path-limitation), [Microsoft HORM Fast Startup flag](https://learn.microsoft.com/en-us/windows/configuration/unified-write-filter/hibernate-once-resume-many-horm), [Windows Graphics preferences](https://devblogs.microsoft.com/directx/navigating-the-redesigned-graphics-settings-page/). The per-user Registry representation is not a published stable setter contract; Nexalyt rejects unknown formats and offers Windows Settings. No vendor code/API or new native import is included.

- Real-effect owned probe (2026-11-28): original Nexalyt trial code built with the installed Microsoft C++/Windows SDK; no external repository code copied. API contracts: https://learn.microsoft.com/en-us/windows/win32/api/d3d11/nf-d3d11-d3d11createdevice and https://learn.microsoft.com/en-us/windows/win32/api/dxgi/nf-dxgi-idxgidevice-getadapter . Long-path opt-in/process cache: https://learn.microsoft.com/en-us/windows/win32/fileio/maximum-file-path-limitation . These contracts guide the probe; physical selection and error 3 are actual local observations, not guarantees inferred from documentation.

- Phase04 depth (2026-11-28): Repair task/evidence separation and next-step guidance reference Microsoft https://learn.microsoft.com/en-us/windows-hardware/manufacture/desktop/repair-a-windows-image?view=windows-11 , https://support.microsoft.com/en-us/windows/experience/backup-recovery/use-the-system-file-checker-tool-to-repair-missing-or-corrupted-system-files and https://learn.microsoft.com/en-us/troubleshoot/windows-server/installing-updates-features-roles/fix-windows-update-errors . No remote scripts/code/dependency copied; recognition is deliberately limited and cannot establish whole-system health or repair efficacy. Existing DeepStorage/SafeCleaner and advanced app/autorun executors are reused.

- Phase04 Refresh (2026-11-28): official DISM/SFC sequence and scope from https://support.microsoft.com/en-us/windows/experience/backup-recovery/use-the-system-file-checker-tool-to-repair-missing-or-corrupted-system-files ; cleanup scope from https://support.microsoft.com/en-us/windows/experience/storage-filemanagement/free-up-drive-space-in-windows . Owner BAT references read only and not copied/executed. Network resets, service stops, Update/Installer deletion and blanket health/performance claims excluded. No external code/package added.

- Phase04 post-restart marker (2026-11-28): Microsoft documents System Kernel-General event12 as an OS startup marker: https://learn.microsoft.com/en-us/troubleshoot/windows-server/performance/troubleshoot-unexpected-reboots-system-event-logs . Nexalyt queries only the exact provider/ID timestamp; missing/ambiguous metadata cannot confirm reboot or repair efficacy. No external code copied.
