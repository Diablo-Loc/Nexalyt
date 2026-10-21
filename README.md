# Nexalyt — System Performance Suite

Windows 11 x64 · C# 14 / .NET 10 LTS · WPF / MVVM · modular monolith · offline-first.

**Phase01 Trusted Hardware Monitor is in progress**, after owner Conditional PASS of Phase00/cf87a32.01A: pure CPU/RAM/battery calculations/inactive WPF shell.01B: versioned observations and Windows read adapter tested with fake APIs; native bindings are compile-only, not activated. Default app shows N/A with an explicit reason, never demo values. No live monitoring, diagnosis, storage, benchmark or optimizer is enabled. This is not a commercial release or evidence of FPS/lifetime improvement.

## Bắt đầu trên Windows

01C now has typed CPU/RAM/battery cards showing N/A/quality/reason and source metadata, explicit refresh/cancel and display-only stale expiration. The production default is still inactive. Managed fixture/source checks are not live UI, native accuracy or supported-Windows evidence; hard native hang containment remains an activation blocker (ADR0012).

Current scope/next step: [PROJECT_STATUS](PROJECT_STATUS.md), [Phase01 delivery](docs/plans/phase-01-trusted-monitor.md), [acceptance ADR](docs/adr/0010-phase01-delivery-boundary.md), [M03 ledger](docs/audit/PHASE00-FINDINGS.md). All [9 groups](docs/PRODUCT-MODULES.md) remain in scope; no Windows mutation. REA remains an [inactive optional candidate](docs/RESEARCH-TOOLS.md).

Owner-approved01E1 adds a standalone bounded RAM history buffer and production-behavior unit tests, not connected to UI/live providers. See [history/recording](docs/HISTORY-RECORDING.md) and [ADR0013](docs/adr/0013-bounded-history-recording-design.md) for implemented RAM acceptance versus future recording gates. No persistent queue, disk recording, database, migration or new dependency;01E2/02 remain unauthorized and native/UI/lab gates open.

Đọc [SETUP-WINDOWS](docs/SETUP-WINDOWS.md), [STATUS](docs/STATUS.md), [SAFETY](docs/SAFETY.md), [QUALITY-GATES](docs/QUALITY-GATES.md), rồi [CODEX-HANDOFF](docs/CODEX-HANDOFF.md).

Tại project root `Nexalyt`, PowerShell 7, tài khoản thường:

```powershell
pwsh -NoProfile -File ./scripts/doctor.ps1
pwsh -NoProfile -File ./scripts/verify.ps1
```

First restore needs approved NuGet access. Scripts write build/cache/results only in checkout; no tool installation or Windows changes. No UI is launched automatically. Manual shell launch, if the user chooses, now shows inactive N/A readings:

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
