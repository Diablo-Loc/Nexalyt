# Nexalyt release readiness — Phase 07, chưa phát hành

## Current boundary — 28/11/2026

Phase06 v1 is owner-accepted Conditional Complete at9a172c0 and tagged by documentation closure3b4f348. Phase07 has an unsigned local1.0.0-rc.1 installer, private runtime, official-release page checks and user-sent support email; see [RC handoff](PHASE07-RELEASE.md) for exact owned installation/upgrade/uninstall, Live, data, privacy and independent benchmark evidence. No public source remote/push/upload or product release tag.

Owner direction chooses free/manual release distribution and email instead of a paid certificate, autonomous updater or hosted reporting backend. Do not treat the absence of paid infrastructure as a fabricated service or a universal product guarantee. Remaining public-release decisions: owner approves exact installer/hash, clean supported Windows11/other-machine pilot, notices/legal/security review as applicable, disclosed unsigned Windows trust/reputation behavior and optional sensor compatibility. Experimental hardware-render launch and long endurance remain unqualified; use the existing software-render product entry point.

## Historical initial integration review (superseded by owner Phase06/07 split)

### Original order — 28/11/2026

Phase 01–05 are Conditional Complete within recorded scopes, not Nexalyt 1.0 release qualification. Owner authorized Phase 06 direction, then requested secondary UI polish first. This was the original proposal; its release tasks now belong to Phase07. This review reads existing code/docs/receipts; no new install/uninstall, system change, long test or module feature.

| Order | Practical work | Source finding / gap |
| --- | --- | --- |
| 06A — Installable Release | One complete install/update/uninstall path, matching worker/catalog and required optional capture/sensor helpers; prerequisites/notices; fresh install/update/rollback/uninstall preserving user data. | package-preview.ps1 validates 14 core files and optional capture files but is not a complete installer. Exact .NET 10.0.15 / rollForward Disable is required; current version is 0.2.0-preview.2. Recent stale worker files correctly blocked Live: eliminate mixed manual copies without relaxing trust/source pins. |
| 06B — Permissions and data | Normal Explorer/shortcut standard-user run, scoped UAC/cancel/fault/exit, module handoff, benchmark save/open, protected Gemini preferences, history/recovery and pending post-restart verification. | Existing executors/history/DPAPI retained. Keep UntrustedWriter explicit, no ACL/security relaxation. Actual UAC refusal/disconnect/timeout, disk-full/corruption/migration and preserve/remove app-data choices need targeted evidence. Never automatically replay a system-changing action. |
| 06C — Daily use | Representative navigation/Live/capture/save/reopen/Pause/Close and helper cleanup on one candidate; owner 15–60-minute game run plus targeted resume/platform cases; fix demonstrated resource issues. | Existing 19.2-second 0.553% capacity CPU / 151.11 MiB private is not endurance/overhead/all-machine proof. Board/driver digests and Intel topology limit sensors. No repeated stress/benchmarks for attractive results. |
| 06D — Reviewable 1.0 | Reconcile help/version/scope, reproducible package/hashes, SBOM/notices, signing, privacy/recovery limits and short report; owner approval of exact artifact. | License/legal owner/EULA/signing/support decisions remain open. No fabricated human approval, auto-publication/push or universal hardware-support claim. |

For Phase07, reuse existing packaging/trust code and module architecture. Fix actual blockers, keep future features in backlog rather than starting large new groups.

## Secondary UI review before 06A

Source audit located older mixed-language Settings/About in MainWindow.xaml, GeminiSettingsView, combined History/Recording/Maintenance recovery, Reports and programmatic dialogs. Review shared styles, scrolling/small windows, keyboard/focus and honest loading/empty/error states. Preserve approved Gaming Lab, Diagnostics, Maintenance and Expert layouts; do not invent reporting capabilities or a second navigation system.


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
