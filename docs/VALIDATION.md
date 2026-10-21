# Validation evidence

Current development is Phase01 after owner Conditional PASS of00; see [Phase01 evidence](plans/phase-01-trusted-monitor.md) and [ADR0010](adr/0010-phase01-delivery-boundary.md). The numerical results below remain historical Phase00 evidence, not results for new code.

Historical initial-starter evidence below (18 tests/83 files) is preserved for provenance, not current remediation totals or supported-OS certification. Current evidence/disposition is in [remediation report](audit/PHASE00-REMEDIATION.md) and [PROJECT_STATUS](../PROJECT_STATUS.md). Original audit M03 remains Medium/Open pending serviced Windows11 client verification.

Observed on 2026-10-21 (Asia/Saigon), project root `D:\HocTap\18_NEXALYT\Nexalyt`. SDK 10.0.402 x64, .NET runtime/Desktop runtime 10.0.13, PowerShell 7.6.5. No pre-existing source was present in the selected parent directory.

| Check | Observed result |
| --- | --- |
| Initial brand audit | Empty target baseline; no implementation removed/replaced |
| `scripts/restore.ps1 -UpdateLock` | Passed; generated 5 packages.lock.json; 12 resolved test packages |
| `scripts/verify.ps1` | Passed: repository/tooling checks, locked restore, Release build, format verify, MSTest |
| Release build | 5 projects, 0 compiler/analyzer warnings, 0 errors |
| Unit/architecture/MVVM tests | 18 passed, 0 failed, 0 skipped; fresh TRX checked |
| Naming/source audit | 83 source/config/docs/lock files; no previous-brand occurrence, project/namespace/assembly/manifest contract checked |
| Main output identity | Nexalyt.dll assembly name Nexalyt; Nexalyt.exe PE machine 0x8664 (x64); executable not launched |
| YAML/TOML supplemental parse | Passed with existing Python/PyYAML/tomllib; read-only CI permissions, full SHA pins, no pull_request_target, sandbox/approval/network config |
| Dependency license metadata | 12 resolved packages declare MIT in official NuGet .nuspec; see THIRD-PARTY-NOTICES.md; no sensor/capture dependency added |
| Tooling fault checks | Passed: reject outside write path, propagate action error, restore process variables and directory on failure; no outside test file written |

Initial iterations found analyzer configuration issues and a PowerShell/.NET null-to-empty-string restoration edge case. They were corrected in source/config; a tooling regression check now covers restoration. No safety gate was removed to pass. The VSTest logger may warn when replacing its own previous TRX output; this is not a build warning or a skipped test.

## Checks not performed / pending

GitHub workflow execution and repository protection settings, UI launch/smoke/accessibility, actual sensor/API/ETW capture, performance/overhead/endurance, all hardware compatibility, security pentest, legal/trademark clearance, human module review and release approval. No claim of product certification, hardware accuracy, FPS improvement or lifetime improvement follows from scaffold checks.

No driver/service/task/certificate installation, registry/power/security/boot change, process optimization, cleanup, stress test or collector execution was performed. Build/cache/temp/TRX writes remained in the checkout; scripts use process-only environment settings and restore them.

## Packaging

`scripts/package-source.ps1` verifies before creating a source-only ZIP. The final archive's SHA256 and exact entry/hash inspection are recorded in the delivery receipt beside the ZIP, outside the archive to avoid a self-referential hash. Archive inspection is a packaging check, not a new module/release approval.
