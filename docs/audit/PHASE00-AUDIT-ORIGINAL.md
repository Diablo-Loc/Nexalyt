# Nexalyt — Phase 00 audit

Ngày 2026-10-21, Asia/Saigon. Root: D:\HocTap\18_NEXALYT\Nexalyt.

## Kết luận: FAIL theo Official Project Handover

Build/test nền tảng qua, ZIP/source gốc nguyên vẹn. Tuy nhiên roadmap/phạm vi chưa đúng bản bàn giao, thiếu kiến trúc Safe Action Executor, và đã tái hiện một lỗi packaging. Chưa đủ điều kiện phê duyệt Phase 00 hoặc bắt đầu Phase 01.

Phân loại: 0 Critical được phát hiện, 2 High, 3 Medium, 1 Low còn mở. Đây là mức ảnh hưởng đối với nghiệm thu, không phải CVSS. Không phát hiện Critical không chứng minh không có lỗ hổng.

## 1. Tình trạng thực tế

83 source/config/docs/lock files vẫn khớp hash từng entry trong ZIP gốc sau audit. Solution có 5 projects: Domain, Contracts, Telemetry, Desktop, Tests. App là WPF/MVVM shell asInvoker với synthetic provider có nhãn rõ. Chưa có live collection, benchmark, diagnostics, maintenance hoặc optimizer.

Không có .git; git rev-parse trả exit 128. Chưa có branch/commit/diff baseline hoặc GitHub workflow run/protection evidence. SDK 10.0.402; .NET/WindowsDesktop runtime 10.0.13; PowerShell 7.6.5. Host x64, build 22631, EditionID CoreSingleLanguage, DisplayVersion 23H2.

ZIP gốc: artifacts/Nexalyt-Phase00-Starter.zip, 71,183 bytes, 83 entries.

SHA256: 089B93343E478E0C9863658651C5B9FD00A4479056DC98FD96F174DF1F8B1F5B.

Đã kiểm tra count, duplicate/traversal entry, hash từng file, hidden configs và source drift. ZIP gốc không có app binaries/cache hoặc khóa thật được phát hiện; không suy ra script luôn loại được mọi secret trong tương lai.

## 2. Findings

### H01 — High: requirements/roadmap lệch bản bàn giao

Bằng chứng: docs/ROADMAP.md:8 đặt 01 Read-only baseline; dòng 9 đặt Hardware observability ở 02; dòng 10 đặt Performance sessions ở 03; dòng 11 đặt Diagnostics/reporting ở 04. Handover yêu cầu 01 Trusted Hardware Monitor, 02 Gaming Performance Lab, 03 System Diagnostics & Evidence Engine, 04 Safe System Maintenance. Requirements/ownership map chưa có Safe Cleaner, App & Startup Manager và Windows Health & Repair đầy đủ; optimization chỉ advisory.

Agent đi theo repo có thể sai thứ tự và bỏ phạm vi bắt buộc. Đây là gap thiết kế Phase 00, không là yêu cầu triển khai tính năng hệ thống ngay bây giờ. Đề xuất đồng bộ requirements, roadmap, ownership, gates và handoff, có traceability đủ 9 nhóm. Giữ nguyên cấm thực thi/triển khai system mutation trong Phase 00.

### H02 — High: thiếu Safe Action Executor design và đang loại khỏi 00–06

Bằng chứng: docs/SAFETY.md:25 nói không có executor trong baseline 00–06; docs/ARCHITECTURE.md:22 chỉ có Recommendations không executor; module-gates.json để remediation deferred. Handover yêu cầu executor và History & Recovery cho maintenance/optimization sau này.

Chưa có hợp đồng consent, immutable action plan, preconditions, privileges, journal, idempotency, post-validation, partial failure và rollback khả thi. Đề xuất thêm ADR/spec, chưa thêm writer/service: phân loại read-only/app-owned/OS-changing/forbidden; default deny; typed actions thay arbitrary shell; consent gắn target/action/artifact; journal và recovery state machine. Tests tương lai dùng fake writers để kiểm tra dry-run không gọi writer. Không code executor trong audit/Phase 00.

### M01 — Medium: thiếu Git baseline và feature branch

Không có .git, git rev-parse exit 128. Chưa thể cung cấp commit identity hoặc sửa trên branch theo handover. Đề xuất xác lập baseline từ 83 file đã kiểm tra rồi tạo audit/phase-00-foundation-fixes trước sửa source/config/docs. Không tự tạo danh tính committer. Audit này không Git init/commit/push/merge/reset/clean.

### M02 — Medium: ZIP packager có thể đóng gói nhầm file khóa

scripts/package-source.ps1:12 lấy mọi file từ source enumeration; dòng 13 chỉ chặn một số extension/.env; dòng 15 đưa file còn lại vào ZIP. Trên bản sao trong artifacts, thêm synthetic-signing.key chứa marker vô hại: verify pass, ZIP mới chứa file. Không dùng khóa thật hoặc sửa source gốc.

Log packaging-probe.log kết thúc: SYNTHETIC .key FILE INCLUDED BY PACKAGER: True.

Đề xuất source manifest/allowlist có review, từ chối file lạ và key/credential/data; preflight toàn bộ danh sách trước mở archive. Regression tests giả cho .key/.pem/.snk/report/database và .git dạng file của worktree. Giữ refusal-to-overwrite và path/reparse guards; không dựa riêng vào .gitignore/denylist ngắn.

### M03 — Medium: thiếu bằng chứng trên Windows 11 còn servicing

Host báo CoreSingleLanguage/Home Single Language 23H2, build 22631. Home 23H2 đã ngoài support trước ngày audit theo Microsoft lifecycle và .NET10 supported OS. Build chạy được không chứng minh support eligibility. Doctor đã nói không chứng nhận lifecycle; đây là verification gap, không là bằng chứng app hỏng hoặc máy bị xâm phạm.

Đề xuất chạy lại trên Windows 11 x64 được servicing, ghi edition/build/patch và bổ sung hosted CI. CI Windows Server không thay thế kiểm thử UI/hardware Windows 11. Không cập nhật/thay đổi Windows thật trong audit. Nguồn chính thức ở mục 8.

### L01 — Low: YAML/TOML validation chưa nằm trong verify chuẩn

check-repository.ps1 parse JSON/XML/PowerShell, chưa parse YAML/TOML; lint thêm dotnet format. Audit parse bằng Python/PyYAML/tomllib sẵn có và hiện đều hợp lệ. Đề xuất validator nhẹ, pinned/reviewed nếu thêm dependency, hoặc công bố rõ phạm vi checks. Không cần một framework lớn cho vài config files.

## 3. Kết quả build/test/lint

| Phép kiểm | Quan sát |
| --- | --- |
| scripts/verify.ps1 trên root | PASS: repository/tooling checks, locked restore, Release build, format verify, MSTest |
| ZIP giải nén mới, không bin/obj/cache ban đầu | PASS: build 0 warnings, 0 errors; 18/18 tests, 0 skipped |
| Fresh TRX checks | PASS, xác nhận có test thực thi và tất cả pass |
| dotnet restore Nexalyt.slnx --locked-mode --force --no-http-cache | PASS, lock/source không đổi |
| dotnet list Nexalyt.slnx package --vulnerable --include-transitive --format json --no-restore | nuget.org không trả advisory cho graph đã khóa tại thời điểm audit |
| YAML/TOML, CI permissions/SHA pins | Parse và assertions bổ sung PASS |
| GitHub API action commit/action.yml | 3 commit pin tồn tại; checkout/upload node20, setup-dotnet node24 |
| Output | Assembly Nexalyt; Nexalyt.exe PE x64 0x8664; không launch executable |
| ZIP/source sau audit | 83/83 file unchanged; checksum gốc khớp |

Clean-source verification chứng minh restore/build/test từ archive trên cùng host/toolchain; chưa chứng minh bit-for-bit output, independent supported OS hoặc GitHub execution. Không có UI/hardware/stress/benchmark test.

Evidence folder: D:\HocTap\18_NEXALYT\Nexalyt\artifacts\audit-phase00-20261021-01.

Logs: local-verification.log, clean-verification.log, dependency-audit.log, ci-config-review.log, integrity-and-safety.log, packaging-probe.log. Clean-room sau khi verification được dùng tiếp cho probe; ZIP 84-file bên trong clean-room là artifact thử lỗi, không là ZIP bàn giao gốc.

## 4. Safety controls thực tế

Đã test: null/finite/quality/reason/UTC invariants; synthetic label; pre-cancelled request; MVVM notification; assembly/project boundaries; no app packages; asInvoker; baseline flags; ngoài-root write-path rejection; process environment/current directory restoration khi lỗi; fresh TRX.

Chưa chứng minh: in-flight native cancellation, timeout/isolation, privileged IPC, packet-level zero egress, production exclusion của synthetic composition, action dry-run/consent/rollback, file-deletion race safety, driver compatibility, hardware accuracy hoặc causal diagnosis. Reflection method-name test và regex scan không chứng minh code hoàn toàn không thể mutation.

Manual review source/scripts không thấy lệnh registry/service/driver/boot/security/partition mutation/cleaning được gọi. Chỉ đọc tối thiểu OS edition/version/build từ Registry, không ghi Registry. Chỉ build/cache/temp/log writes trong checkout. Không SFC/DISM, Defender/Update changes, cài driver/service/task, tuning, stress, hardware monitoring hoặc mở app UI.

## 5. License và supply chain

3 direct/12 resolved test packages khai báo MIT trong .nuspec; graph/content hashes nằm trong locks. SDK pin khớp metadata Microsoft hiện tại. Advisory scan không là chứng minh không có lỗ hổng hoặc review mọi dòng dependency.

Không tích hợp/chạy LHM, PresentMon hay CapFrameX. LHM có MPL và nghĩa vụ thành phần, gồm PawnIO.Modules/LGPL; PresentMon/CapFrameX có notices riêng. Phải review exact version/artifact/native/driver/transitives, không coi license core là blanket redistribution clearance. NVIDIA NVML và AMD ADLX chỉ được đọc tài liệu; không gọi hardware APIs.

CI contents:read, credentials không persist, không pull_request_target, full-SHA pins xác minh qua official API. GitHub protection, private reporting, SBOM, signing và app license/owner decision còn pending. Không thêm dependency hoặc cài công cụ trong audit.

## 6. Coverage 9 nhóm và khả thi các phase

| Nhóm | Hiện trạng / việc cần đưa vào kế hoạch |
| --- | --- |
| System Overview | Inventory planned; cần OS/device/driver identity và privacy |
| Hardware Monitor | Synthetic; chuyển sensor/telemetry về Trusted Hardware Monitor 01, cần HAL/capabilities/recording |
| Gaming & Benchmark Lab | Performance ở phase03 cũ; chuyển 02, thêm reproducible benchmark/driver comparison |
| Diagnostics Center | Reporting/rules ở04 cũ; chuyển03, Event Logs/BSOD/errors và evidence semantics |
| Safe Cleaner | Thiếu ownership/spec; 04, scan-first, target allowlist, reparse/race/quarantine design |
| App & Startup Manager | Thiếu ownership/spec; 04, official uninstallers/startup, không arbitrary process killer |
| Windows Health & Repair | Chưa có design; 03 assessment, 04 gated repair, không chạy trên host |
| Safe Optimization Lab | Advisory only; 05 cần controlled plans, default deny, before/after evidence và authority |
| History & Recovery | History/export đề xuất; thiếu journal/recovery schema, cross-cutting 01–05 |

Measurement Engine/HAL hiện mới có interface đọc tối thiểu; scheduler/device/capability/monotonic envelope chưa có. Không được dùng fixture thay dữ liệu thật khi phát triển production. Evidence Engine/Action Executor cần ownership/spec/test plan trước phase sử dụng.

00 khả thi nhưng phải khép findings. 01 khả thi theo adapter, không hứa mọi sensor/máy. 02 phụ thuộc schema/permission/anti-cheat/measurement validity. 03 cần Unknown/Insufficient Evidence thay causal claims không đủ dữ liệu. 04 rủi ro dữ liệu cao, cần isolated action tests và executor gate. 05 cần repeated trials và improvement vượt noise; không có tweak phổ quát. 06 phụ thuộc compatibility/endurance/accessibility/security/legal/release evidence thực tế.

## 7. Thay đổi và lộ trình khép audit

Không sửa 83 source/config/docs/lock files gốc, không Git init/commit/push/merge hoặc sửa Windows. Chỉ tạo evidence/log/clean-copy/fixture giả và báo cáo/kế hoạch trong artifacts. ZIP/checksum gốc giữ nguyên.

Đề xuất: (1) Git baseline; (2) feature branch; (3) đồng bộ product/roadmap và ADR superseding; (4) Safe Action/History/Evidence/HAL design, chưa code hệ thống; (5) packaging allowlist/regression tests; (6) config validation; (7) verification trên supported environment, Git diff và human review. Không xóa test hoặc giảm gates.

Phase 00 chỉ xét PASS khi High findings đã khép, packaging safety được sửa/test, baseline/review tồn tại và evidence môi trường phù hợp được bổ sung. PHASE01-PLAN-PROPOSED.md chỉ là kế hoạch; chưa có quyền triển khai hoặc chạy collector. Dừng để chủ dự án phê duyệt bước tiếp theo.

## 8. Nguồn chính thức đối chiếu trong audit

- .NET10 OS: https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md
- Windows lifecycle: https://learn.microsoft.com/en-us/lifecycle/products/windows-11-home-and-pro
- SDK release metadata: https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/10.0/releases.json
- NuGet audit: https://learn.microsoft.com/en-us/nuget/concepts/auditing-packages
- LHM notices: https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/master/THIRD-PARTY-NOTICES.txt
- PresentMon: https://github.com/GameTechDev/PresentMon/blob/main/LICENSE.txt
- CapFrameX: https://github.com/CXWorld/CapFrameX/blob/master/LICENSE
- NVIDIA NVML: https://docs.nvidia.com/deploy/nvml-api/latest/
- AMD ADLX: https://gpuopen.com/adlx/

Branch URLs có thể đổi. Đây là review thiết kế/inventory; không legal clearance hoặc chứng nhận mọi hardware.
