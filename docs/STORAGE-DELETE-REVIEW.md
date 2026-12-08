# Selected disk items: review and qualification

Owner scope, 08 December 2026: implement the approved disk browser/treemap and
explicit selected file/folder deletion; qualify on the installed build using
fresh owned fixtures only. No real user-data deletion or Windows tweak trial.

## Effect boundary

`StorageDeletionPolicy` applies only to the disk manager. The existing cleaner
and uninstall recovery policies remain unchanged. A normal executable or an
ordinary specific AppData/ProgramData folder is not automatically system trash
or automatically prohibited. Protected paths cover Windows, boot/recovery,
system-volume metadata, credential stores, account/shared roots and current
Nexalyt stores. System/reparse/offline/device targets are rejected. Unknown is
Review, never Safe. Existing Temp evidence supplies the two candidate levels.

Every selected root receives a complete metadata walk before consent, bounded
to 100,000 entries, 64 MiB accounted path metadata, depth 128 and two minutes.
Any inaccessible/unsafe descendant rejects the whole root. Duplicate roots and
children of selected folders are collapsed. No top-200 list authorizes a folder
effect. Reinspect the complete digest before starting; consent expires in five
minutes and is single-use. A private append-only journal precedes each effect.

`CleanerFileAccess.StorageNode` reuses relative NT opens, ACL/identity/tag/type
validation and held ancestors without SHARE_DELETE. Its exact target shares
read/write/delete so Shell can recycle it. Files with multiple hard links are
rejected. Permanent deletion uses the existing fixed class-13 held disposition,
children before parent. Directory length/allocation/timestamps necessarily
change as children disappear; volume/file identity, type, attributes, links and
parent chain still must match. New children prevent the final directory removal.
An error after starting may leave a partial subtree; report unverified/partial,
do not claim rollback, and do not automatically retry.

## Shell ABI and fallback rejection

`StorageShellRecycle` adds one fixed System32 `SHCreateItemFromParsingName`
binding. Fixed CLSID FileOperation and documented IFileOperation/IShellItem/
IFileOperationProgressSink vtable order; HRESULTs use PreserveSig, native BOOL
uses four-byte marshaling, Shell-allocated names use CoTaskMemFree. Owned RCWs
are released after the synchronous STA operation. No shell command, script,
copy/move/new/rename queue or arbitrary COM activation is exposed.

Flags require RECYCLEONDELETE, undo record, early failure/no error UI, no copy
hooks/connected elements and nuke warning. The sink vetoes deletion without
TSF_DELETE_RECYCLE_IF_POSSIBLE (0x80), cancelled work and unknown/changed paths.
No SHFileOperation/VB deletion fallback. A successful PerformOperations result
alone is insufficient: no aborted operation, successful root PostDelete,
non-null recycled item, Shell-returned same-volume $Recycle.Bin path with the
same file identity, and absent original are required. Never enumerate or empty
the user's bin. Unsupported recycling is a failure, not permanent deletion.

References: [flags](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ifileoperation-setoperationflags),
[pre-delete](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ifileoperationprogresssink-predeleteitem),
[post-delete](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ifileoperationprogresssink-postdeleteitem),
[transfer flags](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/ne-shobjidl_core-_transfer_source_flags).

## Limits and evidence

This is same-account maintenance, not isolation from a compromised equivalent
account. Preview is not a filesystem transaction. A same-account actor can race
between checks; Shell traverses a folder using paths. The full recheck, held
parent chain and callbacks reduce ordinary conflicts but do not guarantee an
atomic snapshot. Hard quotas may require selecting smaller subfolders. Logical
bytes are not a promise of free-space recovery; recycling retains data on disk.
The current executor uses the ordinary account, does not repair ACLs, and reports
actual access denial rather than pretending permission was granted.

Qualification results belong in the current candidate receipt and status files;
source review and unit fixtures alone do not establish installed/UI acceptance.

The follow-up executor pin changes only the human size label in the plan summary
(sub-KiB values retain exact bytes). Target admission, digest, consent lifetime,
native calls, operation flags and journal ordering are unchanged.

## 08Dec2026 filter-query policy optimization review

StorageDeletionPolicy query context snapshots existing well-known path roots per
read-only metadata query, with a per-volume root-array cache. It grants no delete
authority and is not passed to preview/execution. Regular calls still resolve
roots afresh. All protected paths, attributes, normal-path checks, component
validation and ancestor rules remain. Temp classification calls the original
classifier only for its possible admitted extension/Temp scope; all other
non-protected entries still classify as Review, not as safe junk. Tests compare
regular/context decisions across system, read-only, reparse and ordinary paths.
No new native call, file mutation, trusted writer, ACL change or source added.
The exact NativeBoundary policy pin is updated for this reviewed source change;
StorageDelete and Shell executor pins are unchanged.

The follow-up StorageScanIndex label cache is capped at4MiB, root/TTL/Temp-age invalidated, and never read by deletion preview/execution. It stores no identities, handles or consent. Index metadata labels do not authorize an effect. The effect executors/pins are unchanged.

Same/Within now compare spans to avoid constructing a root-plus-separator string for every path check. Prefix length plus the exact separator boundary preserves the former expression, including root equality/trailing separators/case behavior. A cross-product regression covers empty, drive, sibling-prefix, UNC, Unicode and trailing/duplicate separator inputs; no canonicalization or admission rule is relaxed. NativeBoundary pin reviewed for this exact source.

Query-only parent memo review (08Dec2026): metadata classifier caches the result
of the full parent rule for recent4096 parents/4MiB-accounted keys, using the exact
critical-root array already built by that rule. Each leaf still validates a single
normal component/spelling, checks its own blocked attributes and exact critical
path, and sends Temp candidates back through full classification. Volume-root
files, potential volume-file parents and unusual spellings use the full rule.
Parent memo/cache labels are never read by preview/execution. Cross-product
regression compares full/fast decisions for protected/profile/Temp/UNC/alias/dot
paths, ordinary and critical-looking leaf names, attributes and three ages;
5000-parent eviction is included. Volume-file name list is shared without changing
its boundary. Exact NativeBoundary pin reviewed; no executor/native import/ACL or
consent change. The query optimization is not new deletion permission.
