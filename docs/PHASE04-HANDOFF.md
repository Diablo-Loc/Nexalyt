# Phase 04 — Safe System Maintenance v1

## Chủ sản phẩm chốt Làm mới Windows v1 — 28/11/2026

**Conditional Complete**, theo quyết định của chủ sản phẩm sau bản sửa Live
`bcea04c`. Đây là phần hoàn thiện sâu của Phase 04, không thay/move tag cũ và không
tạo tag mới. Các mục ghi In Progress/pending ở bên dưới là lịch sử tại thời điểm
đó; quyết định này cùng bằng chứng mới nhất là trạng thái hiện tại.

Phạm vi đã chốt: một nút mở xem trước phạm vi và xác nhận trước khi thay đổi;
tái sử dụng Smart Optimize/Auto Maintenance hiện có để kiểm tra, chọn việc phù
hợp, dọn Temp được phép, kiểm tra toàn vẹn và chỉ sửa khi có bằng chứng/phạm vi
được duyệt; tiến trình, hủy khi khả thi, kết quả từng phần, lịch sử bảo vệ theo
tài khoản và đối chiếu chỉ đọc sau khởi động. Không tự restart hay phát lại tác vụ.
Bin/NVIDIA/startup/tweaks/services/power không được ngầm thêm vào lượt tiêu chuẩn.

| Hạng mục | Bằng chứng được giữ | Giới hạn |
| --- | --- | --- |
| Một nút và kiểm tra Windows | EXE thật chạy ScanHealth + SFC /verifyonly; không phát hiện corruption, không gọi sửa | Chưa chứng minh sửa máy đang hỏng thật |
| Temp và kiểm chứng dung lượng | Lượt thật0ứng viên/0tệpxóa/0byte; fixture Temp lồng xóa đúng8192byte, giữ đối chứng | Không phải bằng chứng dọn Temp cũ của người dùng; phạm vi/quota vẫn giới hạn |
| Lịch sử và restart | Lượt chỉ kiểm tra riêng lưu Partial, restart thật, khôi phục việc đã làm/còn chờ; mở lại không tạo lượt trùng | Chưa kiểm chứng restart sau sửa thật, Fast Startup hoặc máy khác |
| Diagnostics và lựa chọn tác vụ | Dùng quy tắc/nguồn hiện có; fixture kiểm tra dữ liệu thiếu, đồng ý, lỗi và nhánh sửa có điều kiện | Không có bằng chứng sửa mọi nguyên nhân chậm/lag hoặc tăng FPS |
| Live mở lại | Hai lượt EXE cuối có dữ liệu, Pause exit0/cleanup hoàn tất; Release sạch/387kiểm thử liên quan pass | Chưa đủ chứng minh hết lỗi trên mọi driver hoặc chạy dài |

Temp tự động chỉ chọn .tmp/.temp đủ tuổi30ngày trong phạm vi đã duyệt, tối đa
4cấp thư mục con,5000mục/12giây kiểm kê,40tệp/256MiB mỗi lượt. Partial vẫn là
Partial; dung lượng quan sát và dung lượng xác minh xóa là hai số khác nhau.
Xóa vĩnh viễn không có Undo. Windows servicing không bị hủy cưỡng bức, không
hứa Undo và không báo đã sửa chỉ từ exit0. Công việc còn chờ chỉ được báo lại.

Không tuyên bố tương đương reset/cài mới, mọi lỗi đã hết hoặc máy nhanh hơn khi
chưa đo. Nhánh sửa corruption thật, nhiều Windows/ngôn ngữ/OEM, nguồn cảm biến,
độ bền/hiệu năng dài và lỗi hidden WPF history-grid giữ ở backlog; không phải
điều kiện để tiếp tục mở rộng v1 bằng lệnh sửa/xóa đại trà. Các lượt thử cũ bị lỗi
vẫn được giữ, không đổi thành pass. Bằng chứng cụ thể ở các mục ghi ngày bên dưới.

Lượt chốt này chỉ sửa tài liệu/roadmap, không chạy lại dọn, repair, benchmark hay
thay đổi Windows. Tiếp theo rà thiếu sót thực sự Phase 03; giữ UI và nguồn đã có.

## Live reopen correction — 2026-11-28

Investigation reproduced the original intermittent RequestExchange deadline,
total attempt4280.58ms, with a matching request marker at GpuSensors after base,
storage mapping/SMART and PDH. Total attempt includes startup; marker is not a
phase duration and does not identify a particular bad native call. No retained
CPU/resource guard failure. Two subsequent diagnostic-only openings passed;
they are not credited to a functional fix. A candidate moving topology and PDH
registration into factory startup instead failed StartupHandshake/exit22 at
2090.86ms. That candidate was removed, not retained or hidden.

The final narrow change distributes cold work over existing ordinary samples:
the integrated GPU composition defers the one-time storage health capture until
sequence1. Sequence0 still reads CPU/RAM/volume/display/PDH/GPU; storage health
is absent until acquired, never guessed. Mapping, SMART and original capture
timestamps stay inside the second normal read and unchanged protocol validation.
No extra read, retry, polling task, native binding or timeout/resource exemption.
Standalone Windows source behavior remains unchanged. Diagnostics retain only
one request-correlated fixed phase code from a bounded stderr parser, no raw log.

Final Release UI SHA256:
28343E9E4C5F14AADAFBAB3E36C84F4A381E8512D60B34EE7B0329FE819BD885.
Installed UI/worker artifacts and all7 collector catalog files matched build.
Release0warnings/errors; repository preflight311files;387focused tests passed,
0failed/0skipped in native-fixture-capable context. Restricted-context prior run
375pass/12journal failures is retained in worker-staggered.trx, not relabeled.
The old hidden WPF history-grid test is outside this suite and remains backlog.

Final actual Explorer-opened EXE windows1377350 and786922 both showed Live
CPU/RAM/GPU, disk rates/process rows and real mapped NVMe health. First observed
at13seconds; second at14seconds, then inspected saved maintenance report and
paused. No timeout/resource guard observed in these short intervals. Pause:
retired=True/cleanup pending=False/exit0. Both apps closed normally; no app or
collector process remained. Saved post-restart status already-checked and
Partial/0files/0MiB/0configuration effects/pending coverage restored unchanged.
Latest journal remained09:22:26Z; name/length/write metadata unchanged, no byte
hash parity claim from restricted reader. No maintenance replay, cleanup, DISM,
SFC, Windows configuration change or new reboot. Actual restart evidence from
the previous entry remains intact. Receipt:artifacts/live-worker-read-20261128.

This fixes the demonstrated cold-work composition and passes this short reopen
trial. It does not prove that every native call will finish on every driver or
that arbitrary load/endurance is qualified. A future timeout still stops Live
and reports its last correlated stage; no automatic retry. Tags retained; no
push/new tag/phase closure.

**Conditional Complete · 27/11/2026 · Asia/Saigon.** Owner accepted the four WPF page designs and authorized this scoped development handoff. UI commit: `4cad91c`. This is not Commercial Release or universal Windows/repair qualification.

## Delivered scope

- **Làm mới Windows:** one Start, saved scope, four real steps/results, safe cooperative cancellation and existing durable History. Default inspection-only. Explicit optional grant covers top-level account Temp `.tmp/.temp` unchanged for at least 30 days, at most 40 files / 256 MiB per run. No automatic Bin, NVIDIA, Repair or Startup under that grant.
- **Dọn dẹp hệ thống:** bounded metadata inspection, selectable real file table, one-use preview/confirmation and guarded exact-file execution. Separate NVIDIA driver-cache action and per-volume/account Recycle Bin inventory/emptying. Observed footprint is not reclaimed space; age does not prove safety. No game cache or arbitrary user-directory cleanup.
- **Ứng dụng & Khởi động:** supported Run/Startup sources and Win32 installed-app inventory. Only recognized HKCU Run approval state can be toggled after consent; unsupported/system/security entries stay read-only or open Windows Settings. Restoration requires matching original/current state. Uninstall belongs to Windows; no UninstallString execution or app-folder deletion.
- **Sửa chữa Windows:** five fixed System32 DISM/SFC choices, check versus repair warning, explicit confirmation and isolated UAC helper, original output/result/restart requirement. No automatic repair, arbitrary command, forced servicing termination, Windows reset or automatic reboot.
- Shared **Lịch sử & Ghi lại** remains the single history area. Permanent deletion/repair has no promised Undo. Existing five tabs/shell/theme/navigation retained; Advanced Optimization remains disabled for Phase 05.

## Final evidence

Installed Release assembly SHA-256: `DE61D8F424B49BDDBA25DCFFE96B6757BA62DD14E2C0CB5483869DFB50CE6EBC`; collector/GPU catalogs unchanged. Release build: zero warnings/errors. Existing related regression: 32 passed, 0 failed/skipped. Repository/source-manifest preflight: 263 files, including this handoff document. Tests involving effects use isolated fixture data and do not certify deletion/repair of existing user data.

Final short real review: Auto used the saved no-delete profile, observed 1,386 files, returned Partial, deleted zero and persisted a result that was read back through History. Cleaner displayed real bounded metadata (568.38 MiB observed), Partial coverage and the original controls. Recycle query returned two items / 313 MiB on C:, never emptied. App inventory loaded seven startup entries and 354 Win32 applications. Repair stayed idle with actual “Chưa chạy công cụ Windows.” output. App closed normally; UI/collector/relay processes were absent afterwards. Earlier actual CheckHealth and isolated cleanup/restore evidence remain separate from this final UI review.

Evidence directory: `artifacts/phase04-final-closure-20261127/`. Four original images are under `screenshots/`; actual-final-review.json and phase04-final-related.trx distinguish observed versus fixture results. Source references and unmodified reference images remain in `artifacts/phase04-ui-reference/`.

## Conditions carried forward

- Real destructive use on existing Temp/Bin/NVIDIA data, deeper DISM/SFC repair and verification, startup re-logon/reboot were not performed to manufacture acceptance evidence.
- Source/driver/cache naming, supported HKCU approval formats, NTFS/trust requirements, bounded scanner and journal quotas constrain coverage. Partial/unavailable/failed/unverified are real states, not success.
- Broad Windows/filesystem/hardware/DPI/accessibility, long-run stability and CPU/RAM budgets are unqualified. Inherited monitoring guard/timeouts and Phase 01–03 release conditions remain open.
- Saved Temp consent does not grant other task classes. Extending automation requires explicit task-specific consent and the same existing pipeline; no second engine.

Phase 01–03 tags are preserved. No push. Phase 05 has not started; RAM optimization, tweaks, services and power plans remain deferred until separately scoped by the owner.

## Follow-up direction — 2026-11-28

The owner subsequently accepted Phase05 Advanced Optimization v1 Conditional
Complete and directed the next development work back to Phase04 depth. The
Phase04 tag and original handoff/evidence above remain unchanged. Reuse shared
Cleaner/Repair/Startup/history and Windows Refresh/Smart Optimize rather than
creating duplicate tools. Initial follow-up is read-only/owned-fixture gap review;
real cleanup/repair/system changes still need scoped consent. Current roadmap:
[ROADMAP](ROADMAP.md); Phase05 checkpoint: [handoff](PHASE05-HANDOFF.md).

## Maintenance depth increment — 2026-11-28 (In Progress)

Owner returned from the frozen Phase05 v1 tag to improve actual Cleaner, Repair
and Startup/App workflows. The Phase04 and Phase05 v1 tags remain unchanged;
this increment does not re-close either phase or start another optimizer engine.
Windows Refresh / Auto Maintenance is explicitly deferred: its XAML section was
compared byte-for-byte after line-ending normalization and remains unchanged;
no Auto Maintenance scope/profile/executor was changed. The obsolete disabled
Phase05 tab was removed from Maintenance only; four functional tabs remain.

- Cleaner adds an explicit manual **Temp mở rộng** action, reusing DeepStorage's
  existing traversal and SafeCleaner's existing held-handle preview/execution.
  Fixed account Temp root only, old .tmp/.temp/.cache files from7days, nested
  directories admitted without a new recursive deleter. Read budget5,000entries/
  12seconds, largest200 retained by the shared reader, at most40 candidates shown.
  Old-file bytes refer only to that retained sample; gaps/sampling are Partial.
  Nothing auto-selected/deleted; existing identity/ACL/link/attribute/time checks,
  explicit preview/confirmation, single-use plan and durable history stay intact.
  No Auto Maintenance, NVIDIA, Bin, Downloads or arbitrary folder authority added.
  Existing Deep Storage is also reachable directly for broader manual analysis.
- Startup/App page now opens the existing Services/Autoruns startup section and
  Advanced Uninstaller, preserving their current checks, confirmation and recovery.
  It does not execute uninstall, services, tasks or startup writes on navigation.
  Real review found and fixed programmatic sidebar selection and unrelated drive
  loading competing with the destination inventory; drives now load only when the
  storage tool is active, including later navigation back to that tool.
- Repair result interpretation now checks tool/task-specific evidence: cross-tool
  clean phrases cannot report success; missing source0x800f081f, pending repair,
  SFC unable-to-perform and repairable/nonrepairable store states have explicit
  next-step guidance. Reported repairs remain Partial pending a new check and
  symptom verification. Unknown/localized output stays Unverified; raw output and
  actual exit/restart state stay available. UI adds one bounded guidance block.
- Repair UAC helper now validates installed parent image, PID/start/session and
  pipe server PID using the existing reviewed import before reading a fixed task.
  Old unauthenticated helper arguments are rejected. Fixed DISM/SFC allowlist,
  per-task confirmation, no forced servicing kill and no automatic repair/restart
  are retained. No new native import, package or collector.

Qualification: product Release builds zero warnings/errors;29focused tests passed
on the final build. An owned seven-level Temp fixture was scanned without changes,
then exactly one selected32KiB old cache was deleted by the real shared executor;
recent temp and control content stayed intact, durable history verified. Outside-
Temp scope rejected. Repair used supplied output only, including cross-task/source/
SFC failure cases and rejected legacy helper args. No DISM/SFC was run on Windows.

Actual Release UI: only four Maintenance tabs, Temp expanded read-only observation
3,472files/1.34GiB logical, three retained old candidates31.11MiB, Partial disclosed,
none selected/deleted. Final navigation showed seven startup items immediately in
existing Autoruns with correct sidebar selection and303Win32 registrations in the
existing Uninstaller. Repair opened idle with guidance and original controls.
Tool-context journal refusal remained enforced; it was not bypassed for deletion.
Normal Close was used; unrelated Windows/user data/configuration stayed untouched.

Final installed DLL SHA-256:
863357890A9C5C5CF23E49436E6660CFBA36A6754F41513B2C0B5B2A827D8E6F.
Evidence: artifacts/phase04-depth-20261128 (related-final.trx and install receipts).
Limits: full supported Windows/locale servicing matrix, actual refreshed Repair
helper handshake/CheckHealth/UAC, real repair efficacy and real-data deletion have
NOT been qualified by these fixtures/read-only UI checks. Next useful check is
one separately scoped CheckHealth-only run through the authenticated helper; real
repair or deletion still needs explicit consent. Broader cache/source and app
coverage needs evidence, not expanded automatic grants. Refresh stays deferred.

## CheckHealth helper qualification and Cleaner/Startup review — 2026-11-28

Owner explicitly authorized CheckHealth only. Installed Release DLL remains
863357890A9C5C5CF23E49436E6660CFBA36A6754F41513B2C0B5B2A827D8E6F.
Opened the installed EXE through Explorer, selected CheckHealth, accepted the
in-app scope, and the separate UAC helper connected and executed the fixed
System32 DISM /Online /Cleanup-Image /CheckHealth /English task. No ScanHealth,
RestoreHealth, SFC or additional repair was requested. Journal operation
c7846abb86ac47848cbe69c325907a40 records Authorized -> Started -> Completed,
exit0, Restart=False and the original output: No component store corruption
detected. DISM version10.0.22621.2792, image10.0.22631.6199. Product History read
the saved result. Parent receives Completed only after helper exit0; independent
process inventory found only the main Nexalyt UI and no DISM/helper process.
This qualifies this installed helper happy path, not every UAC/fault/Windows case.
CheckHealth reads a cached corruption state; it does not certify overall health.

Actual Cleaner extended-Temp read-only review:3,469files,1.31GiB observed,
31.11MiB retained old candidates, Partial disclosed; none selected or deleted.
Startup/App read7startup entries and354Win32 registrations, retaining read-only
restrictions for unsupported/protected sources. Shared Autoruns navigation loaded
7entries and selected the correct sidebar/subsection without an unrelated scan.
29related tests pass with no failures/skips (checkhealth-cleaner-startup.trx):
the shared executor deleted only one new32KiB old nested cache fixture, preserved
recent/control files and verified history; isolated synthetic Registry startup
approval disable/restore preserved exact original bytes and Run command and
rejected stale command/unsupported kind/failed journal. No existing startup/app,
service/task, Windows configuration or real user file was changed by these checks.

No code change or new build was needed: qualification used the previously built,
installed Release. Windows Refresh remains untouched. Actual repair efficacy,
UAC refusal/disconnect/timeout and broader Windows/locale/source compatibility
remain open. Existing Phase01–05 tags retained; no new tag/push or phase closure.

## Focused maintenance gaps — 2026-11-28

Owner requested remaining functional gaps without a new engine or UI redesign;
Refresh stays deferred. Shared DeepStorage now accepts an optional retained-file
predicate: all observed file/byte/directory totals remain unchanged; default
Phase05 traversal/ranking is unchanged. Manual expanded Temp retains old supported
Temp candidates before top200 ranking, so hundreds of larger unrelated files no
longer hide a small eligible cache. Existing bounds, classification, top40 display,
Partial/sample disclosure and held-file SafeCleaner execution remain unchanged.
No extra root, automatic deletion, native import or deletion mechanism added.

Maintenance Apps passes the selected Win32 EntryId to the existing Uninstaller.
Selection is exact per hive/view/registration, never a display-name match. Search
is cleared for that navigation, lazy read applies the requested selection, and a
missing match is reported instead of selecting another app. Navigation does not
create a baseline, launch uninstall, scan residues or change startup. All existing
consent/recovery logic remains in Phase05 components. Layout/style stays intact;
only the existing app table receives SelectedItem binding.

Repair now classifies common access/elevation, servicing-busy, source-download/
policy and missing component-package failures with bounded next-step guidance.
Known errors override clean/generic success text, even with exit0. It never resets
Update/network/ACL/security or automatically retries/repairs. Fixed commands,
separate confirmation/UAC, original output and recovery limitations unchanged.
Only result interpretation changed; the helper protocol is unchanged from the
previous real CheckHealth-qualified source. New error cases use supplied output,
not induced real Windows corruption or servicing changes.

Product Release build: zero warnings/errors.45focused tests passed, no skips,
including DeepStorage/SafeCleaner/Uninstaller/file recovery/Startup/AutoMaintenance
regressions. New owned fixture:201unrelated files plus one small old cache;
all202counted, all201bytes observed and the small cache retained unselected.
Exact duplicate-name app-registration matching and missing targets verified.
Existing owned32KiB cleanup and isolated Registry startup exact restore rechecked.
Source preflight311files and diff whitespace check pass. Prerequisite check passes;
not a full release/platform certification. No full-suite claim for this increment.

Installed DLL SHA256:
69F9875E5AC4586514F55D0234FE33C56BA56569B51C18FDEA371453561CA2FA.
Update checked prior/source/installed hashes, saved a backup, and used user UAC.
Actual Release opened through Explorer: Maintenance read7startup entries and354
Win32 registrations; selecting an application and opening shared Uninstaller
preserved its exact registration and displayed its details. No uninstall/baseline/
residue operation was invoked. Shared Uninstaller displayed301real registrations
in its supported source inventory; this is not a coverage-equivalent count of the
Maintenance display. No real file deletion/startup/service/config change or Windows
servicing was performed in this increment. Evidence:depth-gaps.trx and
install-gaps-result.txt in artifacts/phase04-depth-20261128.

Remaining limits: bounded scans, unsupported app/autorun types and source access,
real repair efficacy, UAC failure/timeout/disconnect and platform/locale coverage.
No arbitrary cache cleanup, recursive deletion or blanket Revo/Undo/repair claim.
These limits do not authorize real-data/configuration tests. Refresh unchanged;
Phase01–05 tags preserved, no new phase closure/tag or push.

## Windows Refresh integrity maintenance — 2026-11-28

The two owner-supplied BAT files were read as references only, never executed.
Fix_Optimize_Windows.bat SHA25600A8E073A824076F5C32E74DE99651C5AB42D5DE371B274C11719ECE4BA46807;
Clean_Win.bat SHA2567FA999B14E18E0412E695D6B9E8D0E0308285F7D8376FBEDDF44FEA4442C49E2.
Selected DISM/SFC mechanisms reuse WindowsRepair, plus the existing SafeCleaner,
profiles/progress/history from Phase05 Smart Optimize. No second engine or copied
BAT runner. Excluded blanket service stop/start, TCP/IP/Winsock reset, gpupdate,
WMIC health claims, Recent deletion, forced all-volume Recycle Bin, Store reset,
Installer/PatchCache deletion, SoftwareDistribution deletion and component cleanup.
These are not universal performance fixes; Update/deep cleanup is outside this
increment. Existing manual Bin/NVIDIA/DeepStorage/Uninstaller tools stay separate.

AutoScope schema3 adds explicit CheckWindows/RepairDetected flags; v1/v2 load
without gaining permissions. Defaults false. Selecting inspection-only clears
repair permission; enabling repair implies checking and a non-inspection profile.
Existing DPAPI journal/generation persistence reused. Per-run preview/confirmation
is mandatory when Windows checking is selected, before any cleaning/config action.
Preview discloses fixed commands, conditional system changes, source download,
UAC per tool, no Undo, safe cancellation between tools and no automatic restart.
Nothing invokes repair merely by opening the page, choosing a profile or saving.

Existing four-step flow now optionally calls CheckHealth then SFC /verifyonly.
Only an explicitly selected/per-run confirmed repair scope AND measured repairable
component-store evidence can invoke RestoreHealth, followed by ScanHealth.
SFC-reported integrity violation can invoke /scannow, then /verifyonly again.
No loops/retries, arbitrary source/arguments, service/network/security changes or
forced servicing kill. Unknown/cancelled/failed output stops the sequence. Restart
request stops before the next tool and gives Partial/manual-restart guidance.
Scope is reloaded before each tool. Per-task WindowsRepair history retains actual
output/exit/restart; the existing Auto Maintenance journal records final aggregate.
Repair attempts are not counted as verified configuration improvements or FPS gains.

The two controls are in one compact expander on the current Refresh page; existing
layout/sidebar/profiles remain. Temp automatic scope remains root .tmp/.temp from
30days,40files/256MiB, explicit saved authority; this increment does not silently
expand deletion to nested Temp, Windows/system caches or user folders. No claim
that a reboot will make Windows equivalent to a clean install or fix every fault.

Product Release build zero warnings/errors.26focused tests pass: existing owned
Temp/tweak recovery/profile/history/cancellation plus supplied DISM/SFC sequence,
no corruption -> no repair, exact positive repair evidence, post-repair recheck,
no repair without permission, no task without per-run confirmation, cancellation
between tasks and restart/UAC-denial results stopping subsequent work. UAC-denial
here is simulated output, not a real Windows denial qualification. No DISM/SFC,
real-data deletion, config change or restart was performed for this increment.
Source preflight311files and prerequisites pass. Existing native source pin updated
only for reviewed fixed-task coordinator; no new native import/dependency.
Installed DLLCC65901E5A6A5D619249AF292ABBB7C9F760C80448A94688509CFC2E1FC10FB2,
checked source/prior/installed hashes with backup and user UAC. Evidence:
artifacts/phase04-refresh-20261128/refresh-integrity.trx and install-refresh-result.txt.
Prior real helper CheckHealth evidence is historical; the new integrated servicing
sequence, actual repair efficacy, restart continuation and wider Windows/locale
coverage remain unqualified. No new phase closure/tag/push; old tags preserved.
Actual updated Release UI was opened through Explorer: existing Refresh page and compact integrity expander displayed correctly, both new permissions unchecked. No scope was saved and Start was not invoked; app left open for owner review.

## One-button default Refresh — 2026-11-28

The main Refresh CTA now needs no profile/configuration save. It shows one fixed
per-run scope review, defaults to No, and only after Yes saves the standard bounded
Temp+integrity/conditional-repair scope in the existing protected profile journal.
It replaces the current auto profile with this reviewed standard scope; no Game
Mode/Power Plan/service/autorun/uninstall/Bin/Update action is included. The existing
Smart Optimize executor, authority revision, per-task helper, verification and
history remain responsible for execution. Unknown/corrupt scope/history still
fails closed; no alternate store or bypass. The original editable custom profile
controls remain in a collapsed Expert expander, with explicit Save custom/Run
custom actions; the main CTA always means standard maintenance, not hidden tweaks.

The one-button path retains an explicit scope review and native Windows UAC;
removing all consent cannot be reconciled with safe deletion/servicing. No guarantee
of preserving every application's use of old Temp files, zero bugs, reset-equivalent
cleanliness or measured performance improvement is made. Personal folders/apps
remain outside the cleanup scope. Existing Temp limits and actual Repair evidence
requirements are not relaxed by the simplified UI. No restart is automatic.

Product Release zero warnings/errors;27focused tests pass, including new owned
one-button trial: declined scope creates no journal directory, accepted scope
roundtrips without manual setup, only the owned old Temp fixture is deleted,
control text stays intact, supplied healthy DISM/SFC results never invoke repair.
No real deletion/configuration/servicing run. Source preflight311files passes.
Installed DLL EF50ACC3D7D0309B24E7E4A62A8A8EB0608BBEE91B625BEC29738DAD3504FC79
with hash checks/backup and user UAC. Receipts in artifacts/phase04-refresh-20261128:
one-button.trx,install-one-button-result.txt. Real integrated servicing, Windows
UAC failure branches, repair efficacy and platform/endurance coverage remain open.
Existing tags preserved, no push/new phase closure/tag.
Actual updated Release opened through Explorer: compact default page displayed without setup controls; primary CTA showed the fixed scope review. Selected No, returned idle with no maintenance started; no UAC/helper/servicing or deletion was requested. App left open for owner review.

## Fresh-scan upgrade and real one-button qualification — 2026-11-28

Owner explicitly approved the standard real run and requested the fresh-check
upgrade before execution. Replaced initial cached CheckHealth with ScanHealth,
using the same existing fixed-task helper; repair still requires positive measured
corruption and explicit run consent. No additional delete/configuration scope,
service/network/Update reset or restart action. Recommended scope/preview now
names the fresh scan; tests cover healthy/repairable states and exact sequence.

Real Explorer-launched installed Release221F92052BDBBFBF76F3AB39365F8E865A6460E991139E9BB46CC0EA20CDC10B:
run from15:30:11 to15:32:08 +07:00, UI elapsed116.54seconds. Existing Temp scanner
observed1,646files, Partial due skipped/limits; zero eligible automatic candidates,
zero deleted/skipped-at-execution/failed files,0bytes reclaimed. ScanHealth exit0:
No component store corruption detected. SFC /verifyonly exit0: Windows Resource
Protection did not find any integrity violations. No RestoreHealth,/scannow,
restart or other configuration change occurred. Four new operation journals record
profile consent, each Windows task and Partial aggregate. Partial is the honest
Temp inventory coverage, not a Windows repair failure. Observed whole-volume free
space160.75GiB ->159.83GiB is unrelated aggregate activity, not cleaner reclamation.
No performance benefit or clean-install equivalence inferred. Independent process
inventory after completion: only main Nexalyt, no helper/DISM/DismHost/SFC. Normal
UI close followed; no forced process termination. Actual Windows changes were
limited to official tools' diagnostic logs and Nexalyt's approved profile/history.

The real run exposed accumulated DISM progress expanding a result card. Fixed the
presentation to retain only the latest nonempty bounded240-character live line;
original per-task output tail/result remains in the existing protected journal.
Step detail wraps with bounded height and tooltip; aggregate Temp Partial no longer
marks the successful Windows step Partial. Overall remains Partial. No additional
servicing run just to requalify these display changes. Final Release build clean,
27related tests pass, source preflight311files passes. Added assertion separating
partial inventory from completed Windows step. Final installed DLL:
1755460E79FE493F45E4E6EA0EC41746BF3AAB65493CACF27287C317B1BA55BE.
All updates checked source/prior/installed hashes and saved backups. Evidence in
artifacts/phase04-refresh-20261128:real-run-before.json,real-run-journal.json,
fresh-integrity.trx,fresh-report-final.trx and install receipts. Intermediate
A8884AC99E47757CBA39E3C0D946A71FBAE9A501854DACC689A3887CF73655A7 was the progress-only update.

Limits: actual corruption repair/recovery/reboot efficacy not exercised because
Windows scans found no corruption. Destructive branches retain owned-fixture proof,
not real-data cleanup qualification. Wide Windows/locale/OEM/hardware/source-access
and failure/disconnect/timeouts remain open. This proves a useful bounded real
maintenance run, not universal fixes or a reset-equivalent rejuvenation of an old
installation. Keep diagnostics for app/driver/hardware/resource causes outside
DISM/SFC; do not add blind tweaks/deletion to make a healthy scan report changes.
Old Phase01–05 tags unchanged; no new phase closure/tag/push.
Final installed Release was reopened through Explorer and History directly loaded the persisted Auto Maintenance Partial record. Historical evidence was not rewritten by the report fix. App left open at History for owner review.

## Diagnostics-aware Refresh and explicitly scoped nested Temp — 2026-11-28

Implemented owner priorities1/2 without a second diagnostic/scanner/deleter engine.
Before the existing Auto executor, Refresh reuses the current Diagnostics event
batch when fresh (5min), or the same bounded ordinary-user WindowsDiagnosticEvents
reader. It calls DiagnosticsAnalysis.System on current UI-thread metric cards;
existing rules discard non-measured/stale (>15s)/future readings. No new polling,
collector, hardware/driver source or elevation for diagnosis. Missing/blocked logs
remain disclosed. At most3 existing findings plus event coverage enter the report
and protected aggregate history, with uncertainty, safe first step, retest and
missing data. Findings are advisory only: CPU/RAM pressure or crash evidence never
creates authority to repair Windows, kill processes, uninstall, change startup,
services or power. No assumption of causal relation from proximity in time. Process
attribution/thermal causes are limited to what the existing Diagnostics rules can
establish; no new analysis subsystem or universal slowdown diagnosis claimed.

AutoScope schema4 adds explicit NestedTemp consent. v1–3 load without granting it;
saving old custom scope remains narrow. Standard one-button preview now names up
to4subdirectory levels and saves that new scope only after explicit acceptance.
Existing custom UI gets one actual scope checkbox, layout unchanged. Shared
DeepStorage metadata traversal/ranking filters old supported .tmp/.temp by actual
size BEFORE top200 retention; full observed totals remain separate from retained
candidate bytes. Budget5,000entries/12seconds; at most40candidates/256MiB per run,
mtime>=30days. No .cache/vendor/system/Downloads/app-data expansion or recursive
folder delete. Over-depth/protected/linked/unsupported paths are not deletion
candidates; all held root/relative component/type/identity/ACL/link/mtime/size checks
and fail-closed history remain. SafeCleaner already supports held relative paths
up to5components; this increment reuses that boundary, not new native traversal.
Actual executor checks saved NestedTemp before any automatic nested target; prior
authority cannot remove one. No real deletion/repair run authorized or performed.

Product Release zero warnings/errors;46focused regressions passed including
Diagnostics/DeepStorage/Repair/Cleaner/Auto. New owned fixture: two-level old Temp,
recent Temp and personal-text control. Old authority rejected nested execution;
schema4 roundtripped, existing shared executor deleted only the owned8192-byte
old.tmp, kept recent/control contents and directory, verified durable history.
Traversal/depth/protected/outside-Temp rejection checked. Supplied crash finding
from the real DiagnosticsAnalysis rules reached result/history and did not invoke
any Repair task. This is fixture proof, not qualification of nested cleanup on
existing user Temp. Freshness/partial-source handling follows existing Diagnostics;
this new integrated live-source path has not been run against real maintenance.
Final TRX:artifacts/phase04-refresh-depth-20261128/release-final.trx.
Source preflight311files/prerequisite checks pass; no full-suite/platform claim.
Installed DLL3E03BDAAD3D940F801FDEBCDEDC23C6F4BBB383D850F8F2813D7DBF702F4CDF0,
checked prior/source/installed hashes, backup + user UAC. Old real-run evidence is
not relabeled as proof of the new authority/path. No real Windows configuration,
existing files/apps/startup/services or security settings changed. Tags retained,
no new phase closure/tag or push. Restart follow-up remains the next deferred item.
Actual final Release opened through Explorer and the existing Refresh page rendered normally. No Start confirmation accepted, no new profile saved or integrated maintenance invoked; app left open for owner review.

## Post-restart follow-up, no modifying replay — 2026-11-28

Before the first maintenance effect, a compact Prepared checkpoint is written to
the same account-protected MaintenanceJournal; final counts/status and remaining
checks are saved afterward. Failed checkpoint admission stops before effects.
Generations are serialized under the existing journal lock, independent of wall
clock ordering. GUID/phase/generation/size/count validation and immutable original
facts prevent a readonly recheck from rewriting what was done. Interrupted/missing
final checkpoint remains explicitly uncertain; historical per-task receipts remain
necessary. No second history store, Run entry, scheduled task or replayable command.
Latest tracked run is restored; older runs remain in existing History. Legacy runs
without these checkpoints are not silently migrated or relabeled qualified.

On ordinary EXE open, after existing monitoring bootstrap, the app reads its latest
checkpoint. A fixed ordinary-user System query reads at most one Kernel-General12
metadata record, with250ms read wait/2second cancellation, same reviewed Diagnostics
event source. Only provider/ID/time metadata, no payload, Security log or elevation.
A newer valid boot timestamp after the recorded run is required; merely reopening,
missing markers/future timestamps/clock ambiguity do not confirm restart. This
reports a Windows-recorded new startup, not proof of full reboot vs Fast Startup.

After an eligible new boot, only fixed Windows-volume free-space metadata and
existing bounded Diagnostics reader/rules are used. Old pre-boot crashes are
excluded from recurrence assessment; partial/missing source coverage is preserved.
No extra sensor polling, performance claim or causal inference from time proximity.
The readonly report is saved to the same history once per observed boot and loaded
on later opens. Pending Windows integrity checks stay pending: no automatic UAC,
DISM/SFC, cleanup, tweak, service/startup/power change or restart. User is directed
to existing Repair inspection controls and to retest their symptom. This does not
reverify each advanced setting receipt or prove all Windows/app problems resolved.
UI layout unchanged: existing status/report/details and history carry follow-up.

Product Release clean;47related tests pass. New owned-journal fixture tests prepare/
final/read/recheck roundtrip, interrupted run, same-boot reopen, missing/future boot,
new-startup simulation, immutable effect counts, bad payload fail-closed and History
rendering. Supplied old/new crash events prove pre-boot errors excluded and limits
preserved. Existing real owned-file/tweak/Startup recovery tests remain green.
No real reboot, maintenance, servicing or existing data/configuration change in
this increment. Boot/restart comparison was simulated; actual physical reboot,
Fast Startup/sleep and automatic live-source recheck remain unqualified. Fresh app
with no new checkpoint only reads legacy history; it cannot prove reboot follow-up.
Final installed DLLBA8BF9875A271CF6EB04311EEE86BE79122DF826B96FFB4AB667D8D44D075C9C.
Hash/backup/UAC update completed after owner closed old EXE (window activation
failed twice; no forced termination). Evidence:artifacts/phase04-followup-20261128/
followup-release.trx and install-result.txt. Source preflight311files and prerequisites
pass; not full-suite/platform certification. Existing tags retained; no push/tag or
phase closure. Native source pin reviewed only for fixed boot metadata read and
checkpoint/history changes; no new native import/dependency.
Final installed Release reopened through Explorer; actual Refresh page observed with unchanged layout, available Start and disabled Stop. No checkpoint from the new runtime path exists in the current user store, so opening stays idle; no maintenance or consent accepted. App left open on Refresh for owner review.

## Startup follow-up Live lifetime fix — 2026-11-28

Real readonly run on prior Release saved1672observed files/Partial,0deleted,
0bytes and0configuration effects at09:13:22Z. After normal close and Explorer
reopen, History retained Prepared/Final/aggregate, but Refresh showed defaults.
Cause: OnLoaded awaited the entire private-preview Live lifetime before invoking
CheckFollowupAsync. Existing fixture pass did not qualify this launch path.

Fix starts the existing owned monitoring task, awaits readonly follow-up, then
awaits that same monitoring task. Existing guard task/close/cancellation remain;
no separate collector, maintenance replay, UAC or change authority is added.
No XAML, persistence/schema or diagnosis/cleanup/repair change.

Product Release build0warnings/errors, source preflight311files pass. Related
AutoMaintenance/MonitoringSession suite120pass/1fail/0skip. The exact failed case
CompiledWpfControlsStartStopAndRetainHistoryWithoutShowingAWindow(True), expected
history grid30rows/actual0, also fails identically against unchanged prior installed
DLLBA8BF9875A271CF6EB04311EEE86BE79122DF826B96FFB4AB667D8D44D075C9C
in an isolated test-output copy. That case never shows/loads Window; this fix is
only OnLoaded. Failure is retained, not skipped or relabeled pass, and separate
from this successful real startup check. Evidence:startup-fix.trx and
old-release-history-baseline.trx under artifacts/phase04-real-restart-20261128.

Installed new DLL528A7D2F82502B20ED72326944262DD5911AA632276FE039CBD01008B6FAAC67
with exact prior/source/stage/installed hashes, backup and RunAs updater. Actual
Explorer launch/window1444240 showed Live running and Refresh restored the real
saved Partial/0files/0MiB/0configuration effects plus pending coverage. Status:
Chưa ghi nhận mốc khởi động mới sau lượt bảo trì · không chạy lại tác vụ.
Thus boot markers were available for same-boot comparison. No new maintenance
run or follow-up record was created; latest journal files remained at09:13:22Z.
No edits to existing receipts or original results. Only app DLL update and local
evidence writes; no Windows configuration, cleanup/repair or servicing execution.
Normal Close completed; Nexalyt/CollectorHost/ETW relay no longer present afterward.
App-local profile remains Chỉ kiểm tra with every modifying option off.

Pre-restart restoration now passes on real EXE. Owner may personally Restart,
then open installed EXE through Explorer. Physical reboot/new-boot recheck is still
pending; do not count this as that evidence or proof of repair/performance gains.
Tags retained; no new tag/phase closure/push. Unrelated WPF history test backlog kept.

## Actual owner restart follow-up — 2026-11-28

Installed528A7D2F82502B20ED72326944262DD5911AA632276FE039CBD01008B6FAAC67
on source5dc5fd1 was opened by owner after their real Windows Restart. Refresh
recognized new startup, restored original readonly run Partial/0files/0MiB/
0configuration effects and pending coverage, then saved one bounded readonly
Diagnostics/free-space report at09:22:26Z. No historical pre-boot crash asserted
as new recurrence, no all-fixed/causal performance claim, no maintenance replay.
History retained original aggregate/checkpoints and added only follow-up. Normal
Close removed app/worker; Explorer reopened once on same boot and restored saved
report/status already-checked without another follow-up. Journal name/size/write
metadata unchanged after reopen; direct hashing in restricted context denied,
no ACL change/bypass or byte-hash parity claim. Actual UI protected-reader records
were readable. Report/details left open for owner. No cleanup/DISM/SFC/system
configuration/UAC, source changes or repeated maintenance in this review.

Readonly-run restart tracking is qualified on this one real machine/run; not
nonzero cleanup/actual corruption repair, Fast Startup/sleep or general stability.
Additional issue at second reopen: Live worker retired=True/cleanup pending=False/
exit=-1, RequestExchange DeadlineExceeded, total attempt2663.27ms; no retained
resource-guard failure context. First post-boot opening had Live. Cause unknown;
do not attribute to CPU/native/UI/follow-up without evidence. No guard relaxation,
automatic retry or unrelated fix. Live startup reliability remains open separately.
Evidence:artifacts/phase04-real-restart-20261128/POST_RESTART_RESULT.md.
No new tag/push/phase closure; earlier WPF test failure remains recorded.
