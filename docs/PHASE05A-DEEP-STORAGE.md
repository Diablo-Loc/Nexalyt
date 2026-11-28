# Phase 05A — Deep Storage Analyzer

**Owner acceptance update — 2026-11-28:** Phase 05 v1 is Conditional Complete in
its supported scope. See [handoff and limits](PHASE05-HANDOFF.md). Pending/open
statements in the dated increment history below are retained as historical context;
this decision supersedes the overall phase status, not its evidence limits.

Supported v1 function delivered; overall Phase 05 owner acceptance is pending (final review 2026-11-28). Initial evidence below dates from 2026-11-27. Based on Phase 04 tag `phase04-safe-maintenance-v1-conditional-complete`; no existing tag is moved. Owner explicitly selected a separate main/sidebar item **Tối ưu chuyên sâu** next to **Dọn dẹp & Tối ưu**. The existing four approved maintenance pages and disabled original fifth tab are preserved. No Phase 05 completion/tag or push. Current cross-module scope: [functional review](PHASE05-FUNCTIONAL-REVIEW.md).

## User workflow

Open Tối ưu chuyên sâu → Deep Storage. Select one or more fixed/removable local drives, choose 3/10/30 minutes, then Phân tích ổ đã chọn; alternatively choose a folder. Analysis only reads filesystem metadata and reports observed logical bytes, timestamp, skipped regions and completion/partial/cancelled state. Stop is cooperative. Nothing is deleted by analysis.

The two rankings retain at most 200 files and 200 directories, ordered by observed logical size. Filter the retained rows by path/category; switch to folder totals. Folder rows overlap by ancestry: do not sum them. Skips/early stops are reflected in partial folder evidence. Hard links can be counted under multiple names and sparse/compressed logical bytes differ from allocation.

Recommended and Safe identify supported older account Temp candidates; they are not proof that an app no longer needs a file. Review can be personal/game data, not trash. Protected includes known Windows/app roots, system/link/offline/encrypted/read-only data, ambiguous short aliases, application executables/libraries, Nexalyt and selected sensitive source/config folders. Folders and Protected are not selectable for deletion.

Select only recognized files → preview → explicit permanent-delete confirmation. Up to 40 files, no recursive directory deletion or Undo promise. Uses existing SafeCleaner preview/execution, exclusive held handles, account/NTFS/ACL/link/identity/attribute/time/length checks, expiry/single-use plan, cancellation, partial/uncertain effects and protected MaintenanceJournal. Rechecks all targets after preview. Multiple-volume plans report no aggregate free-space delta from a single volume. Deep-selected plans do not grant Auto Maintenance permission; its existing narrow Temp policy is unchanged.

## Implementation and bounds

- DeepStorage.cs: iterative depth-first directory enumerators, 128-depth limit, 10-million-entry hard cap, selected wall-time budget; at most 128 active frames, top 200 + 200 rows and 32 gap examples. Does not retain a full filesystem tree or sort every file. Yields every 256 entries and throttles progress to twice per second. Ranking excludes discarded records from repeated classification/allocation.
- DeepStorageViewModel.cs: same maintenance busy/cancellation/close lifecycle; generation-fenced UI progress, bounded filters, selected preview and shared history. Inspection summaries remain bounded RAM history; effect records are durable protected history.
- DeepStorageView.xaml(.cs): real scope controls, rankings, reasons/details, folder picker and explicit preview dialog; main navigation uses the existing shell. Later tool groups are not fake active tabs.
- SafeCleaner.cs: a Deep Storage selected-file source policy is added to the existing executor. Native declarations and CleanerFileAccess are unchanged; source pin updated after review, not disabled. No new package/license/driver or privileged API.

Traversal skips detected reparse/offline entries and linked ancestors at scope admission, but metadata can change concurrently; this is not an atomic snapshot or a claim to defeat every same-account replacement race during read-only inspection. Each filesystem read may delay cooperative cancellation; close retains the existing five-second pending-work guard rather than force terminating filesystem work. Deletion remains the stricter held-handle boundary. Scan supports local volume metadata where readable; direct deletion requires normal-account local fixed NTFS and trusted ancestors. Rejected targets remain untouched, not auto-elevated.

## Verified evidence and limits

Release build: zero warnings/errors. Related suite plus dashboard/navigation regressions on the correct development build: 53 passed, 0 failed/skipped. An initial broad attempt used the installed-product assembly with development-only history expectations and was stopped; that attempt is not a passing regression result. Tests check bounded rankings/sums, cancellation, partial budget, missing/overlapping scopes, page realization, classification, changed/protected targets, one-use plan and selected synthetic 32 KiB deletion with unchanged control file and durable journal.

Actual Release EXE opened from Explorer. First UI attempt found a static-resource startup crash; repaired with local button/deferred shared resources and verified page construction plus a new real run. Actual owned folder contained four files / 10,486,823 bytes; completed analysis left all file hashes unchanged. A real C: metadata run was cancelled after 8.2 seconds, retaining 125,010 observed files, about 121.8 GiB logical bytes and 26 skipped items/regions. This was intentionally incomplete and is not an all-drive measurement or performance claim. File/folder modes and normal Close were exercised. No existing user file was deleted; native deletion evidence is isolated test data only.

Artifacts: `artifacts/phase05a-deep-storage-20261127/`. Final installed UI assembly SHA-256: `6FD2EECC72718241FF4CE207EBA3DDCC2DE9BD06114CD9086A256D4E94FEB4FA`. Saved screenshots show the functional build before the final scrollbar skin adjustment. The final installed EXE was reopened, but the computer-use tool could not read its foreground window, so no final skin screenshot or new interaction is claimed. CPU/RAM budget, full multi-drive completion, long runs, all filesystems/hardware and DPI compatibility are not certified. The new UI/source allocation bounds do not prove total application memory or overhead. Existing Phase 01–04 conditions remain open.

API references (no external source code copied): [DirectoryInfo.EnumerateFileSystemInfos](https://learn.microsoft.com/en-us/dotnet/api/system.io.directoryinfo.enumeratefilesysteminfos?view=net-10.0), [EnumerationOptions](https://learn.microsoft.com/en-us/dotnet/api/system.io.enumerationoptions?view=net-10.0), [FileAttributes](https://learn.microsoft.com/en-us/dotnet/api/system.io.fileattributes?view=net-10.0). Their documented enumeration/access and offline/reparse attributes inform this managed reader. No commercial SDK or paid dependency.

Next owner-directed increment: 05B Advanced Uninstaller. Services/Autoruns, tweaks/performance and expanded Smart Optimize remain 05C–05E, not delivered by 05A.
