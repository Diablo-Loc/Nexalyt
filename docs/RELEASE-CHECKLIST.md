# Phase 06 release readiness — chưa hoàn tất

Đây là điều kiện tương lai, không là lệnh phát hành. Chỉ source starter được bàn giao Phase 00.

- Requirements traceability, test reports, no unexplained skipped/failing tests, independent module reviews.
- Measurement methods/uncertainty và supported/partial/unsupported hardware rõ ràng, không quảng cáo kết quả chưa đo.
- G00–G06 evidence đúng commit/build; không unresolved critical/high security issue.
- SBOM đủ direct/transitive/native/driver/runtime, license notices/source obligations đóng, app license/EULA/privacy/trademark owner quyết định.
- Standard-user install/run/uninstall trên lab, signed artifacts và timestamp/integrity verification, không bundled vulnerable driver hoặc security bypass.
- Installer/update mechanism có threat model, rollback/recovery và failure rehearsal; không tự cài/chạy trong Phase 00.
- Storage migration, backup/corruption/disk-full, retention/redaction/export consent đã test.
- Keyboard/screen-reader/high-contrast/DPI/localization/UX và endurance/overhead đạt ngưỡng đã đo.
- Support lifecycle, security contact/private reporting và incident response có owner thực tế.
- Release authorization của chủ dự án cho exact artifact; không auto publish từ CI.
