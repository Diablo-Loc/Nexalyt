# Quality gates

Gates là điều kiện kỹ thuật và review; không là bằng chứng app hoàn hảo. CI không thể cấp quyền tác động OS. Không dùng boolean trong JSON để bỏ qua human sign-off. `config/module-gates.json` là ledger trạng thái khởi tạo, không runtime authorization.

| Gate | Điều kiện | Automated hiện tại | Human / external bắt buộc |
| --- | --- | --- | --- |
| G00 Foundation | Naming, architecture, syntax/links, pinned SDK/deps, locked restore, build/lint/tests | scripts/verify.ps1 | Review scope/ADR/safety, không tự ký thay owner |
| G01 Module contract | Requirements mapping, API semantics, capability/errors/cancel, boundary tests |01A-01C partial: supplied-reader/UI-model contract, cancel/fault/drain/context tests; hard native timeout/endurance and real UI not qualified | Module owner + reviewer, evidence rõ missing tests |
| G02 Measurement | Golden data, units/sentinels/reset/gaps, source parity, uncertainty |01A golden calculations +01B provenance/gap/clock fixtures; no real-source parity | Independent method review; không suy completeness |
| G03 Safety/security/legal | Threat model, privileges/native surface, licenses/transitives/provenance | Phase00 heuristics + NuGet audit | License/security reviewer; exact artifact check |
| G04 Lab compatibility | Explicit authorized machines/scenarios, overhead, suspend/resume, cleanup | Chưa triển khai | Người vận hành lab và reviewer ghi kết quả |
| G05 Product | Accessibility, UX, retention/migration/export privacy, 8h endurance | Chưa triển khai | Product/QA sign-off trên build candidate |
| G06 Release | No unresolved critical/high security issues, SBOM/notices/source obligations, signed artifact, rollback/support plan | CI không release | Owner/security/legal/QA phê duyệt đúng commit/artifact |

Mỗi module: G01 + G02 nếu có phép đo + G03 luôn cần; native/sensor/capture cần G04 trước activation. Chức năng persist/export cần privacy/migration tests trước khi dùng dữ liệu thật. Cả shell và synthetic module vẫn chờ human review dù tests pass.

## Branch/PR policy do owner bật trên GitHub

Protect main, require `Nexalyt CI / verify`, ít nhất một reviewer khác tác giả, dismiss stale approvals, giải quyết discussions và không force-push. Safety/native/interop/measurement/CI/dependency changes cần reviewer đúng chuyên môn. CODEOWNERS chỉ thêm sau khi biết handle thật; không để placeholder giả làm enforcement. Repo settings không được tự bật bằng file YAML. Phase 00 chưa có host GitHub nên trạng thái protection là pending.

## Nghiệm thu và bằng chứng

Không failing test/warning, không unexplained skipped test, không unreviewed dependency hoặc policy weakening. Test failure phải sửa nguyên nhân; scanner regex có giới hạn và không chứng minh absence of risk. Mọi exception cần ADR với owner, lý do, risk, test và expiry; không exception cho lệnh thay đổi Windows trong Phase 00. Review độc lập do con người thực hiện; AI self-review chỉ là hỗ trợ.
