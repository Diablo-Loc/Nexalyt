# Nexalyt security policy

Pre-release foundation; chưa có phiên bản được cam kết hỗ trợ thương mại. Không public exploit details, log nhạy cảm hoặc crash dump trong issue. Dùng private vulnerability reporting của GitHub khi owner đã bật; nếu chưa có, owner cần thiết lập kênh liên hệ bảo mật trước pilot. Không tự bịa email security.

Threat model: [docs/THREAT-MODEL.md](docs/THREAT-MODEL.md). Data policy: [docs/DATA-POLICY.md](docs/DATA-POLICY.md). Safety: [docs/SAFETY.md](docs/SAFETY.md).

Mọi report phải có version/commit, phạm vi, sanitized reproduction, impact, môi trường và known workarounds. Triage nghi ngờ driver/kernel hoặc data loss là high priority; owner phải xác nhận SLA thực tế trước release. Không có SLA đã ký ở Phase 00.

Dependency update qua PR review, NuGet audit all + locked restore, provenance/license review, tests. Không suppress vulnerability/advisory để xanh CI mà không có ADR/expiry/owner. Secrets không được commit; không chấp nhận signing key trong source. Phase 06 cần SBOM, signing policy, distribution integrity và response rehearsal. CI không có quyền release, không secrets cho PR không tin cậy và không pull_request_target.
