# In-app maintenance implementation · 2026-12-03

## Final 1.0.9 source review after rc.2

The last fixes use supplied inputs. They are newer than the installed rc.2.
The helper now preserves a restart discovered between tools, including after a
failed check. If an inconclusive localized DISM result coincides with a busy
installer or unreadable servicing state before SFC, the receipt records both
outcomes. Selected DNS and policy reads can continue. The hold cannot enable
a repair or component cleanup. A missing or inaccessible component report is
recorded without fabricating an exit code. The existing single retry for a busy
read-only check also works with a lone update coordinator. No new retry for
writes, lost authority, cancellation or missing journals was introduced.

The Services advisor puts projected data in a user message and keeps the
instruction separate. Preview and submission share the prepared request.
The default page still contains at most 12 items. Full scope and continuation
need explicit consent. Repeated notes share an index and absent fields are
omitted. Dependency counts remain exact when long name lists are shortened.
Unreachable tasks have no invented enabled state or successful exit. The
client assembles changes from validated rows, checks the current inventory
and rejects unsupported performance claims and unsafe instructions.

Windows recorded a quota-related InvalidDataException from the Services
send handler on 1.0.8. A full-suite regression test also caught a missing
stale-data notice in the revised Task Scheduler error path. Both selectors
now explain when old rows are view-only. The eligibility checks remain intact.

With a fixed synthetic set of 520 items, the offline transport interrupted
request 16 with HTTP 429. It retained 180 results and resumed 340 items with
fresh consent. The 44 completed request bodies totaled 468,833 bytes against
933,685 on the installed rc.2. This measures serialized request sizes only.
No additional Google calls, Windows servicing or new installed build were
used to validate these edits. Commercial packaging and hosted CI are separate.

## Windows refresh and Services advisor · 1.0.9 local trial

The helper distinguishes an isolated update coordinator from a busy installer.
Read-only scans may proceed with that coordinator alone. Before attempting a
repair the helper checks again for servicing activity, pending restart and access
failure. Each independent action keeps its own prerequisites. The app does not
stop Windows workers or repeat ambiguous writes.

### Observed on one Windows 11 x64 installation

The owner launched one run on installed 1.0.9-rc.1. Receipts, process lifetimes
and servicing logs covered about 318 seconds. An existing TiWorker exited
after about 36 seconds. The read-only scan started within the next second.
The later servicing worker took about 122 seconds to exit after analysis.

| Tool | Observed result |
| --- | --- |
| DISM /ScanHealth | Exit 0, store passed the scan |
| SFC /verifyonly | Exit 0, protected files passed |
| DISM /AnalyzeComponentStore | Exit 0, no cleanup recommended |
| ipconfig /flushdns | Exit 0, cache flush completed |
| WSReset | Exit 0 and a Store process opened. A Store download remains untested |
| gpresult /scope user /r | Exit 0 with output. No policy changes or export of its contents |

No corruption or cleanup recommendation triggered a repair or component removal.
Both old-Temp groups ran. They removed zero entries, retained one item, skipped
three access-denied entries or branches and excluded 710 recent files plus one
older file of another type. These are distinct counters, not a combined file
total. The settings file matched its pre-trial hash after restoration. Full Temp,
Recycle Bin, network resets, policy changes, other high-impact options and
reboot were outside the live scope.

### Advisor evidence and follow-up

Two owner-approved API requests used artificial service records. One received
a temporary availability error. The second recommended preserving sync with
a dependent backup service and avoided attributing FPS loss to an inventory.
It also invented a recovery button. rc.2 gives recovery instructions locally,
keeps the verified status of protected items and labels local observations when
the API is unavailable. Changes after those two calls were checked offline.

In a local HTTP simulation the sixteenth request returned 429. The first
180 results remained available. Explicit continuation processed 340 unique
remaining items. Cancellation and absent consent issued no request. Default
review covers one page of up to 12 items. Whole inventory review is opt-in.
Advice cannot apply changes. No actual 520-item inventory was sent.

Reopening the original receipt through the rc.2 view model kept the follow-up
partial, displayed the Store recheck and access count and offered no retry for
successful steps. This was a replay. No second servicing run was requested.

## Full Temp and Windows directory rules · 2026-12-13

- In an owner-initiated full run on installed rc.5, 12 terminal batch
  receipts confirmed 191 account entries and 6 Windows entries removed,
  54,816,765 logical bytes in total. All six new fixture files disappeared.
  The exclusive file was intact before its test handle closed. Two user
  branches denied access. Four empty Windows fixture directories remained.
- The directories inherited a built-in Users container-only grant for
  creating children, traversal and synchronization (0x100026). On rc.6
  the elevated Windows Temp folder path checks the held root's owner
  and matching rule, inheritance, caller ownership and exact rights.
  No exception for files, other owners, ACL changes, delete-child,
  explicit grants, arbitrary roots, uninstall or journal paths.
  The kernel must still confirm emptiness. No permissions are changed.
- Full Temp with only protected files reports partial coverage. The
  focused Release suite passed 158 tests including the ACL matrix and
  protected-only scan case.

### Private rc.6 installed verification · 2026-12-13

- Build 1.0.3.58 from 44bc7c1 passed 1,862 safe tests, three recovery
  scale cases and 27 packaging checks. The test changing a power plan
  is outside this gate. All 531 installed payload entries matched the
  manifest both before and after the run.
- The owner explicitly chose full Temp on both installed builds. On
  rc.6 Windows logged ScanHealth at 09:49:47, SFC completion and DISM
  analysis at 09:51:18 and analysis completion at 09:51:29. The servicing
  worker exited before the DNS handoff. No repair or restart was needed.
- The final receipt at 09:53:33 recorded 8 account and 11 system
  removals. Ten batch receipts confirmed 19 removals, 25 skipped
  after admission and zero unknown dispositions. Other skips occurred
  before admission. Both new three-file test trees and all four old
  Windows Temp fixture directories were absent. The exclusively held
  Windows Temp witness retained its byte until its own handle closed.
- Both scans reported partial coverage. There were 44 account entries
  held, two access-denied branches and 10 Windows entries held. A later
  metadata sample found 121,025,155 bytes locked and 240,351 bytes in
  eight files with different ownership in account Temp. No forced
  closure or ACL edits. Files may be recreated during maintenance.
- The UI responded throughout sampled intervals. Live workers remained
  present. The servicing child exited. This is one host and one language
  environment. Stable packaging, CI and public release remain separate.

## Private rc.5 · 2026-12-13

- The installed rc.4 run passed both integrity tools. The two worker
  shutdown waits dominated wall time. The account inventory excluded
  127 recent files. Standard permissions could not enumerate Windows Temp.
- The fixed Windows Temp helper accepts two mode bytes only, after peer
  verification. No path, command line or account Temp scope crosses this
  boundary. One run uses the same account's administration session.
  Keep exclusive handles, root and file identity, ACL, link and journal
  checks. Do not change permissions. Never silently widen the default.
- Only report-only component analysis may chain with a single worker
  observed to have started within the clean integrity interval. Reject
  other servicing signals. Recheck before changes and wait for handoff.
- 156 focused Release tests passed. Fixtures cover old and new workers,
  blocked transitions, both Temp scopes, 128 files with one held open,
  a mixed-source admin rejection, measured remaining bytes and report
  replay. Repairs count distinct integrity groups only after rechecking.
  Separate physical machines, alternate hosts, privileged real deletion
  and public release remain outside these fixture results.

### Installed qualification of 254019a · 2026-12-13

- Safe ReleaseReview passed 1,860 regular tests, 3 recovery scale tests
  and 27 packaging checks. Real power plan mutation was excluded.
  Private setup exited 0 without restart. All 531 manifest entries matched.
- Owner started one default run. Windows logged scan start at 09:28:09,
  SFC verification through 09:29:40 and report-only analysis at 09:29:41.
  Analysis finished at 09:29:51. The worker exited before DNS completed
  at 09:31:54. All four commands returned 0. Both integrity checks passed
  and component cleanup was not recommended. No repairs or restart.
- Receipt chain verified through 09:31:56. Account Temp had 132 recent
  files and 2 access denials. Windows Temp had 6 recent files and one
  older file outside the default types, with zero scan skips. Observed
  sizes before and after were unchanged. Partial coverage, zero deletions.
  Live processes remained present and the servicing helper exited.
  No live full Temp deletion, deliberate corruption or multi-host trial.

## Servicing handoff and Temp scope · 2026-12-13

- A user-initiated rc.3 run passed ScanHealth and VerifyFiles. The worker
  remained for 122 seconds after SFC, beyond the former 60-second wait.
  A later metadata inventory found only recent files. The original aggregate
  could not distinguish age from other reasons, so it cannot identify
  individual historical exclusions.
- Refresh polls at two-second intervals only during a run. Allow up to
  five minutes at each TiWorker gate. Other busy signals retain their
  60-second budget. Restart, disconnect and cancellation preempt waiting.
  CPU usage, PID and elapsed time never prove readiness. Windows controls
  the lifetime of its workers. Later phases recheck their own guards.
- The default filter keeps its seven-day and extension checks. Full Temp
  includes eligible files of any age and type, then empty child directories.
  Both controls share the same explicit one-run setting. New summaries
  separate age, other types and unread entries from retained candidates.
  Historical reports keep their recorded counts. No filenames are added.
- Supplied timings cover 122 seconds before analysis, component cleanup
  and handoff, busy timeouts and restart. Separate account and system
  Temp fixtures exercise 128 files each, one locked, with receipt replay.
  Automated ReleaseReview passed 1,857 regular tests, 3 recovery scale
  tests and 27 packaging checks. The real power plan test is excluded.
- This build still needs a user-initiated live run. No servicing, real
  cleanup, service stops, network resets, installer cache removal or
  reboot was performed to qualify these changes.

## Cleanup queue reconciliation · 2026-12-13

- Return the validated Shell post-read after the terminal journal append.
  The selected drive, native confirmation and pre-effect checks stay intact.
  The result is for display only. Unknown space stays unknown. End-of-run
  processing clears stale bin and system selections even on interruption.
  Component and delivery analysis must be renewed before another cleanup.
- Isolated tests cover completed, partial, cancelled, failed and invalid
  post-reads plus a mixed queue with interrupted and unstarted tasks.
  ReleaseReview passed 1,849 regular and 3 recovery-scale tests plus
  27 packaging checks. The safe scope excludes the live power plan test.
- Still open for separately approved testing on disposable Windows data
  are real Shell emptying, live servicing and restart, network changes
  and startup changes. No real user data cleanup or Windows repair in this
  qualification. Check visual timing and DPI interactively on the test build.

## Refresh Windows · layered progress and estimates · 2026-12-13

- Native WPF vectors use transform clocks with a requested 30 fps ceiling.
  Hide, unload, minimize and the modal overlays release running clocks.
  Economy, system reduced motion and high contrast keep static indicators.
  The progression is bound to the runner, never to the illustration.
- Four integrity records remain authoritative. Selected tools and cleanup
  get their own presentation row. Stop remains cooperative, with no new
  cancellation authority. Only a verified outcome receives a green badge.
- Per-tool extrapolation requires three advancing observations covering at
  least five seconds and two percentage points. Suppress stale estimates,
  reset on regressions or tool changes, and clear when stopping. A full-run
  forecast can use an earlier successful run of comparable scope. It is
  withdrawn for new repair or component cleanup. Reopened records identify
  the action categories but do not describe exact file counts in advance.
  Full Temp, repair sources and verification-only runs do not use this hint.
- RefreshBatch gained a read-only timing lookup using existing exact journal
  readers. It uses only operation times for the estimate and cannot grant
  privileges, change completion or initiate a retry. Re-reviewed the file
  digest for this change. All existing command/IPC and write guards remain.
- Supplied runners and offscreen WPF captures exercise real presentation
  code without any actual Windows servicing. A physical display, UAC,
  real command timing and perceived smoothness still require user review.

## Refresh Windows · 2026-12-13 · private trial

- Recheck servicing contention for up to a minute. Keep restart, identity,
  free-space, held-file, scope, cancellation, IPC and encrypted journal guards.
  A failed handoff never authorizes independent cleanup. Only the narrow
  account actions can proceed after specific non-mutating check failures.
- Keep conditional DISM/SFC repair and verification. Project only selected
  error markers from bounded recent CBS/DISM tails when readable. Context
  includes space, gateway/DNS presence, service state and Windows Update
  events. These observations cannot establish connectivity or root cause.
- Scope adds aged thumbnail and DirectX caches, archived account WER
  reports, crash dumps and separate other fixed-volume recycle bins. All
  Temp still requires explicit selection. Never follow a shortcut or
  reparse point, or elevate account deletion. Retain inaccessible items.
- Update recovery requires the latest matching download error within seven
  days, service and installer checks. Start stopped eligible BITS and
  wuauserv only, check Delivery Optimization, clear eligible cache and
  search again. No forced service stop, install or store directory removal.
- Online scan replaces read-only CHKDSK if selected. A separate scheduling
  request additionally requires the scan result, fixed NTFS system volume,
  dirty bit and default BootExecute. Never issue a restart. Network resets,
  policy changes, Store and history actions remain explicit choices.
- Show live steps, delayed-output warning and bounded evidence. Request
  stop after 90 minutes, allowing the current servicing tool to exit safely.
  This is not a hard termination deadline. Independent tools may ask for UAC.
  Fixture coverage includes nested owned files, held items, interrupted
  work, partial results, scope validation, reboot paths and UI state.
  Real servicing, actual file cleanup outside fixtures, UAC and interactive
  display remain unverified. No installed or published build changed.

## Manual Temp review and refresh handoff · 2026-12-12

- Stable 1.0.2 honors TEMP explicitly even when TMP differs. Manual review
  admits hidden and NTFS-compressed regular files. Only within the held
  default account Temp path, a user-owned target can inherit the exact
  Modify + Synchronize grant of a specific account SID on that trusted root.
  Unmatched or explicit extra writers still block deletion. No such exception
  applies to private journals, backups, scheduled cleanup or Windows Temp.
- Manual account Temp, eligible configured TEMP and Windows Temp collect successive
  bounded reads. Show cumulative observed bytes separately from current choices.
  A partial inventory is marked. At page boundaries stop for review after 60 s
  (120 s with Live pacing), over 94,000 candidates, 6 million name characters or
  200,000 observed files. Continue is explicit. Automatic cleanup is unchanged.
- The review starts with eligible items selected and can only narrow them.
  Recheck acquired identities, attributes, access and file metadata. Remove
  reviewed files first, then reviewed subdirectories in postorder with the
  existing empty-directory disposition. Never delete the root or traverse
  links. A new child prevents removal. Do not count directory bytes as file content.
- Keep the 40-target limit and five-minute expiry. For manual Temp only, pack up
  to 16 batches per journal with a flushed ordered SHA-256 intent per batch,
  then a disposition for each entry. Rejected or busy targets can be skipped.
  Stop on unverified effects, missing durable records or expired authority.
  This is permanent removal, with no restore or implicit retries.
- The verified Windows Refresh helper must open the journal as administrator.
  The UI and user-only follow-up retain their standard role. Report connection
  timeout separately from user cancellation and clear transient prompts.
  No new native imports, host changes, real servicing or automatic privilege grants.

## Maintenance UI · approved spectrum accents · 07/12/2026

Owner approved the segmented navigation mockup and then the static spectrum edge
treatment. A shared maintenance resource dictionary now defines dark blue surfaces,
readable text, secondary/primary buttons, hover/pressed/keyboard focus states and
the seven-stop decorative border. All three sections use the same navigation,
spacing and control language. Apps mode and selected cards use the same accents;
Windows Refresh no longer uses a separate solid-purple action style. No added
animation, timer, package or new executable/Windows capability. Semantic result,
failure and safety colors remain separate.

Navigation has equal clickable segments with icons and localized labels; small
windows retain the compact selector. Section icons use stable item indices so
localization cannot replace their identity. Compact margins/title/history/notice
padding preserve room for content, including the busy state. Legacy maintenance
results now derive page capacity from the viewport, not the height of the current
page; the prior feedback could skip a step after the style/spacing change.

Build06/07: zero warnings/errors. Focus04: 77/77 related layout, Windows Refresh
view, inventory, icon-crash, uninstall and startup fixtures pass. Localized05
rechecks the strengthened navigation fixture after explicitly applying shell
localization to the offscreen tree: translated labels, distinct icons, text fit,
selection and all three sections at narrow/boundary/wide sizes. Six supplied-data
WPF PNGs rendered offscreen and VI/EN examples inspected. No Window.Show, desktop
capture, Computer Use, real inventory invocation or actual maintenance task.
Repository: 434 files; tooling: 42 boundary/8 lifecycle fixtures; doctor passed.
Earlier focus01/02/03 exposed compact overflow and legacy page-size feedback;
these were corrected rather than suppressing or skipping checks.

This is UI/code/fixture validation, not real Windows mutation or release acceptance.
Icon failure isolation from c90ffd9 is retained. No source reset, deployment guard
change, installer, merge, push or release. Manual-review build:
src/Nexalyt.Desktop/bin/MaintenanceSpectrumReview/Release/net10.0-windows/Nexalyt.exe.
A separately named review copy under artifacts/review is verified against the
tested Desktop DLL and every source output file before handoff.


## Icon crash correction · 07/12/2026

Owner screenshots show a real crash in Apps/Startup. Read-only Windows Application
event (.NET Runtime, 07Dec 09:02:39 local) identifies InvalidDataException:
IconDirectoryExpected, through ApplicationIcons.Read, ReadAppIconAsync and the
async Loaded handler. InvalidDataException was absent from the optional-icon
catch filter; previous parser-only tests expected it to throw and did not cover
the public read/await boundary. The earlier 55 fixtures were not proof of this
runtime path.

A copy of the owned built apphost with its icon-group type removed reproduces the
same exception before the fix (apps-iconfix-red02). Optional-icon parsing and
expected codec failures now resolve to null at the reader and worker boundary,
preserving the global fatal-error policy and resource-exhaustion behavior. No
global unhandled exception suppression or Windows protection change.

Real images no longer have random colored tiles behind them; missing icons use
a neutral outlined application glyph, not a letter or invented vendor logo.
Frame choice prefers a suitable larger frame to downsample, keeps DIB bit depth
instead of forcing 32-bit, avoids decoder upscaling of small sources, and uses
high-quality WPF image scaling. Registered-path and file/resource/cache budgets
remain unchanged. Missing metadata and unsupported shortcut icons still fall
back; no folder scan, Shell/code loading, new import, dependency or web lookup.

Build03 passes with zero warnings/errors; focus02 passes 58/58. New checks cover
the public malformed-PE and malformed-ICO read through await, expected codec
failures through the actual view worker, subsequent successful read, fatal
resource-exhaustion propagation, frame selection, 24-bit preservation, small-icon
sizing and the neutral fallback at tested VI/EN geometries. Supplied-data WPF PNG
inspected offscreen. Repository 433 files; tooling 42 boundary/8 lifecycle checks.
The first focus01 used stale test output after a failed compile; excluded from
qualification. Only build03/focus02 are the current fix evidence.

No Computer Use, UI launch, user app/icon inventory probe, real uninstall/startup/
cleanup/Windows change, packaging, push or release. Real interactive qualification
of the corrected build remains for the owner. New manual-review executable:
src/Nexalyt.Desktop/bin/AppsIconFixReview/Release/net10.0-windows/Nexalyt.exe.
Use this path, not the superseded AppsIconsReview output.


## App cards · centered navigation and real icons · 07/12/2026

Pagination now has an independent centered previous/current/next group above the
selected-target action strip, with status left and visible range right. One-page
navigation stays hidden while reserving geometry; unselected actions are hidden
and the action strip has stable minimum height. Narrow layouts omit range text.
Subtle surface shading and five stable, muted monogram accents retain the shell.

Visible cards asynchronously read their registered DisplayIcon or startup EXE
resources as decoration only. Managed PE/ICO parsing never executes or loads the
application, follows shortcuts, searches folders or fetches network images.
Fixed local non-reparse/offline paths only; file <=512MiB, resource <=4MiB,
image <=512KiB/256px and frozen decoded thumbnail <=48px. Two shared readers,
twelve pending requests per view and ninety-six cached outcomes. Paging/unloading
retires queued generation; an already started bounded read may finish without
updating a retired card. Missing/blocked/malformed/over-budget icons keep a
monogram; icon/publisher metadata is never action or trust evidence.

Flow audit: stale/failed inventory revokes changing actions; visible selection
routes the exact registration into the existing in-app uninstall workspace.
Protected checkpoint, explicit preview/consent, TTL/one-shot/hash/registration
checks, installed normal-UI admission and post-uninstall verification remain.
Vendor uninstall can open its own UI/UAC; exit zero is not proof of full removal.
Inventory is desktop registrations, not complete Store/portable coverage.
Only supported recognized startup states can change/restore; other sources remain
read-only. Development preview cannot bypass protected installed-deployment guards.

Build05: zero warnings/errors. Focus02: 55/55 icon, geometry VI/EN, inventory,
uninstall and startup fixtures pass. The first run exposed three fixture
expectation mistakes (resource leaf offset, canonical Windows test path, old
solid-brush assertion); corrected, with production parser guards retained.
Owned ICO and built apphost are read as bytes only, never launched. Offscreen
supplied-data PNG inspected; no Computer Use, real inventory invocation, actual
uninstall/startup/Windows changes, installer, push or release. This is scoped
code/fixture validation, not real end-to-end Windows qualification.
Repository checks: 433 files; tooling: 42 boundary/8 lifecycle fixtures; doctor OK.
Manual-review EXE: src/Nexalyt.Desktop/bin/AppsIconsReview/Release/net10.0-windows/Nexalyt.exe.
Existing installed/running binaries remain unchanged.


## App-card status and entry refresh correction · 07/12/2026

The owner screenshot exposed empty startup badges and inflated short pages. The
nested ContentControl bound to the entire StartupItem was localized as string
content; its nested State binding then lost the structured item. Startup cards
now bind state directly in their own template. Regression checks localize visible
cards in VI/EN and assert on/off/unknown labels and missing-publisher fallback.
Cards are 128 DIP (66 compact) and page height follows the actual visible row count,
so fewer items do not stretch to fill unused space. Version footer is explicit.

Refresh is an accessible icon button. The clipped 48DIP ComboBox is replaced by a
three-dot button with localized in-app advanced-tool menu. No tools are removed.
Loaded/visible section entry, parent-tab return and mode switches request fresh
read-only inventory. Queued notifications and manual refresh share one task; an
entry blocked by another maintenance job waits until available while still visible.
Leaving the tab clears that waiting intent. No hidden polling or automatic retry
after a failed read; existing partial/stale data and action guards remain intact.

No Computer Use, application launch, real inventory invocation, startup/uninstall/
cleanup/Windows change, installer, push or release was performed by the agent.
Fixtures supply readers explicitly; the inspected WPF PNG is rendered offscreen,
not a desktop capture. Artifact receipts: apps-autoscan-build05 (zero warnings/
errors), apps-autoscan-focus04 (45/45), apps-autoscan-final05 (3/3 affected flows
after final refresh coalescing), apps-autoscan-repository/tooling (430 source files,
42 boundary and 8 lifecycle fixtures). This is scoped validation, not a new full
release/runtime qualification. Manual review build:
`src/Nexalyt.Desktop/bin/AppsAutoScanReview/Release/net10.0-windows/Nexalyt.exe`.
Existing running/installed binaries are unchanged.


## Apps & Startup · approved sample C card grid · 07/12/2026

Owner selects mockup C and explicitly forbids Computer Use. The actual tab now
uses selectable app/startup cards, a top search/sort row and a fixed selected-item
action strip below. It defaults to desktop apps. Grid adapts to 1/2/3 columns and
finite pages; compact startup cards retain state text. Global name/publisher or
state/version sorting and search run before paging. Filtering/paging away from a
selection clears that selection and disables its action. Registration sources,
partial-source markers, consent, stale-data and reversible startup guards remain.
No sidebar inspector or hidden legacy table drives this UI.

Cards show registered name/publisher/version or observed startup state. The image
mockup's guessed app sizes/installed-proof badges are not adopted. Icons are safe
name monograms; no vendor EXE is loaded/executed for its icon, no new dependency,
native import, file probe or network call. Supported removal still goes through
Nexalyt's existing exact-target review and explicit consent; vendor wizard/UAC can
remain separate. No actual removal/startup/cleanup/Windows change or app launch.

Release build03: zero warnings/errors. Relevant layout/reader/options/uninstall
admission fixtures 43/43 passed (VI/EN, 425x317,493x317,680x480,1100x700, empty/busy,
filter/sort/paging, selection and frame bounds). Offscreen WPF PNG inspection used
supplied data only: artifacts/apps-grid-c-ui/f444b50b18384f2882ef647cc9846f5d.png.
No Window.Show, desktop screenshot/input or Computer Use was used for that image.
Repository/source manifest 430, tooling 42 boundary + 8 lifecycle checks passed.
Earlier draft/migration failures are retained under artifacts/apps-layout-* and
apps-grid-c-build01.log. This is targeted validation, not a new whole-app runtime
or release qualification. Existing nine product areas/outer shell remain unchanged.

New manual-review EXE:
`src/Nexalyt.Desktop/bin/AppsGridCReview/Release/net10.0-windows/Nexalyt.exe`.
Previously opened/installed binaries are not overwritten. No installer/push/release.


## Startup incident classification and preview reminders · 07/12/2026

Owner reports a legacy startup incident,
count 22, with no exception/frames/deployment cause, and requires no Computer Use.
The supplied fingerprint exactly matches SHA256 of the former generic key
`startup-error|NotRecorded|||1.0.0`. That key omitted deployment classification,
and repeat merging kept the first missing source snapshot. It cannot establish
which causes occurred across the 22 historical occurrences; original evidence is
not relabelled or deleted.

The plain UI-review executable is a non-product build outside the activated
private deployment. Its existing path guard classifies this as PreviewNotActivated;
Live stays disabled. The reporting producer previously captured this expected
inactive state as startup-error on every launch. It now retains the capability
state/guidance without creating an error. Automatic reminders for legacy unknown
or preview-only startup incidents are ineligible only in this intentionally
inactive preview context; manual history/report export remains available, and
classified real deployment failures remain eligible. MainWindow and the session
use the same reminder predicate (including already-shown IDs, defer and consent).

Real startup incident fingerprints include the fixed privacy-safe deployment
cause; repeats of that same cause freeze the latest failed snapshot at LastUtc
while preserving FirstUtc, count, identity, disposition/reminder and receipts.
Summaries now explain missing files, denied access, integrity/ownership/layout or
unsupported context. No raw exception messages, paths, stack dumps or new telemetry.
No guard relaxation, collector activation, actual AppData journal edit, Windows
change, application launch, Computer Use, send, packaging, push or release.

Corrected UI review build:
`src/Nexalyt.Desktop/bin/StartupIncidentReview/Release/net10.0-windows/Nexalyt.exe`.
Existing running/installed executables and released 1.0.0 payload are untouched.
Build03: zero warnings/errors. Focused classification/support/privacy tests 27/27;
repository/source manifest 430 and tooling 42 boundary + 8 lifecycle checks passed.
Full safe-suite retry: artifacts/startup-incident-safe03.log. The first full run
(startup-incident-safe02.log) aborted at the existing 65 MiB streaming recovery fixture
after 45s inactivity; 1030 completed tests passed, but that run is NOT a full pass.
The retry allows 120s test-host inactivity only; product guards are unchanged.
Fixture incident identifiers/timestamps are synthetic. The initial test
analyzer failure is preserved under artifacts/startup-incident-build01.log.

Final full safe suite (build03): 1479/1479 passed, zero failures/skips; actual power-plan mutation test explicitly excluded. The 65 MiB streaming fixture passed with the test-only 120s allowance. Receipt: artifacts/startup-incident-safe03.log. No Computer Use, real journal edit or outgoing report.

## Apps & Startup visual and direct-action implementation · 2026-12-06

Owner requests modern, consistent VI/EN UI and application/startup actions inside
Nexalyt. Reference-only research: [Fluent 2 Color](https://fluent2.microsoft.design/color) and the [MIT WPF UI repository](https://github.com/lepoco/wpfui);
independently authored scoped styles, no new package or copied controls/assets.
The app inventory now owns row/cell/header backgrounds and selection styles,
uses two-line name/publisher rows, compact rows at small heights, semantic startup
badges, mode choices, bounded viewport paging and global sorting. The prior real
white-row defect was observed and corrected; the loaded read-only inventory
showed 8 startup / 384 registration entries with readable rows. The owner then
explicitly declined another final interactive UI review. Final alignment/overlay
is checked by supplied-data geometry tests; it is not final visual acceptance.

Removal now previews the exact selected registration's supported interactive
MSI/vendor EXE within Nexalyt and requires explicit confirmation. Metadata,
registered command and executable hash are rechecked, review is short-lived and
single use, and the protected journal is flushed before launch. Execution requires
normal UI and an installed protected Nexalyt deployment. Fixed System32 MSI /x
uses the actual product GUID and /norestart; vendor EXEs use their registered
command, local non-reparse paths and supported app roots. No command interpreter,
QuietUninstallString, added quiet flags, automatic retry, Settings fallback,
forced vendor-process termination or automatic residue cleanup. New source is
exact-pinned; the production native import inventory is unchanged.

Trust/limits: registry metadata and the vendor binary are not proof of publisher
identity or safety after same-account compromise. The shown hash binds review to
launch; it is not Authenticode certification. A vendor's wizard/UAC can open its
own window and remove app data. The held process is awaited, but a vendor can
spawn a child; exit 0 is never reported as verified removal. The user must finish
all vendor windows and explicitly check after removal. No Undo of the vendor's
uninstall is promised. Unsupported/protected registrations stay blocked. Store /
portable inventories are not newly implemented. Existing selected residue backup,
restore, exact-registration and file guards remain intact.

The advanced startup shortcut and the background-app shortcut now navigate to
Nexalyt's own inventories. Recognized HKCU startup changes still use the existing
protected reversible executor; unknown/protected sources remain view-only.
No real uninstall/startup change, cleanup, repair, protection change, installer,
push or release is performed. Gate receipts are under artifacts/apps-visual-*.

Validation: Release build07 has zero warnings/errors; build06 safe suite 1477/1477 passed
(no skips; ExplicitOwnedInactivePlanRoundtrip explicitly excluded). New tests
cover unthemed row contrast/selection, compact geometry, paged consent and exact
selection/journal admission; launch tests use supplied registrations only, never
Process.Start. Repository/source-manifest 430, tooling 42 boundary + 8 lifecycle,
and 27 packaging regressions passed. The initial geometry and pin-edit failures
remain in artifacts; they were corrected and the affected checks rerun. Final
preview error handling also catches unsupported-path/cryptographic failures;
focused validation after that defensive catch passed 31/31 (apps-visual-focus07).

## Apps & Startup and parent naming · 2026-12-06

The owner-approved remaining-tab review renames the parent to Bảo trì hệ thống /
System maintenance while preserving existing routes and three body sections.
Apps now separates actual startup/desktop inventories from advanced-tool
navigation. Status, source warnings, search, sorting and paging are concise;
global sorting precedes paging and hidden inventories are not repeatedly sorted.
Source-specific app identities remain distinct. Unread sources are not apps or
proof of an empty inventory. Failed reloads retain view-only evidence, revoke
actions and require a fresh snapshot. Selected actions track visible rows.

Startup reviews bind to the exact reviewed row and recheck close/benchmark/busy
admission. Original backend state/command/protected-target/recovery guards remain.
No new tweak or actual user application/startup mutation is authorized for this
review. Reader coverage remains bounded desktop/Run/folder inventory rather than
every Windows package, task or service; no measured boot-time benefit is claimed.

Build05 is clean, focused02 passes 93 cases and final safe01 passes 1,469 cases
with no skips/failures (real power-plan mutation excluded). Source preflight covers
427 files; the compact/busy overflow's original failure is retained. Current
PROJECT_STATUS records evidence and distinguishes fixture/UI geometry proof from
real installed application/startup behavior.

## One-button selected follow-through · 2026-12-06

The owner-approved Scope overlay adds per-run DNS/Store/policy selections to the
existing Check and maintain action. Choosing scope executes nothing; Windows is
always included. Selected grants are not saved or replayed after restart. The new
exact request245 mask is distinct from legacy maintenance/verification/source
modes. Only DNS may follow verified Windows maintenance in the UAC helper. Store
and local user-policy reporting remain under the original standard-user token.

The complete operation keeps the maintenance busy/close guard until all selected
work drains. Durable nonterminal core receipts cover the hand-off to the fresh
standard-user journal; interrupted or unverified extras cannot look like overall
success. Restart/busy/cancellation/disconnect checks recur before each effect.
No forced stop, reset of network settings, policy application, settings change,
service reset, automatic retry, background schedule or new executable is added.

Store execution still requires functional retesting; a policy report is not a
policy diagnosis. Report contents remain RAM-only, bounded and explicitly marked
when truncated; fixed result metadata alone is durable. No real maintenance or
user-data cleanup is authorized for this UI/code review. The installed product
and public release remain unchanged.

Safe suite02 passed 1,463 cases (the real power-plan mutation case excluded), and
final focused02 passed 135 cases after the Scope accessibility-name correction.
Build06 has no warnings/errors; preflight covers 426 source files. Interactive
Scope/select/Back navigation did not execute tools. Prior history remains
unavailable in the tool-launch context; no guard is bypassed. Evidence and retained
failed attempts are recorded in the current PROJECT_STATUS entry.

## Unified manual tools under Refresh · 2026-12-06

The fourth Repair section is merged into Refresh. Three body/navigation sections
remain; the manual per-task UI and saved maintenance are reached through Refresh
Details / Tools in a bounded overlay. Legacy repair deep links are preserved.
Section synchronization avoids resetting saved-profile presentation, and narrow
Refresh layouts reduce spacing without clipping the scope/consent text. Existing
review paging, keyboard return and manual result access remain.

Two BAT-derived optional effects are implemented as explicit individual tasks:
ipconfig /flushdns through the existing UAC helper and WSReset.exe (no -i) in the
current unelevated account. Policy troubleshooting adds only a local current-user
gpresult /scope user /r report. Store/policy tools cannot run in the elevated
helper. Policy report raw text stays in RAM and is omitted from history. Neither
command exit nor a report is interpreted as functional repair success. Every
manual run rechecks admission after review. Default maintenance/verification
allowlists exclude all three tools. No new native import or dependency is added.

Read-only policy inspection is distinct from reapplying policy. Generic gpupdate,
network/service resets, Recent/Installer/Update-database deletion and automatic
recycle-bin emptying remain outside the one-button action. The scope choices
follow the documented behavior of
[ipconfig](https://learn.microsoft.com/en-gb/windows-server/administration/windows-commands/ipconfig),
[Store cache reset](https://support.microsoft.com/en-gb/accounts-billing/microsoft-store-doesn-t-open),
[policy reporting](https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/gpresult)
and [policy application](https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/gpupdate).
The Installer cache warning is documented by
[Microsoft](https://learn.microsoft.com/en-us/troubleshoot/windows-client/application-management/missing-windows-installer-cache).
The BAT files themselves are reference data and were never executed.

Affected supplied/owned/offscreen tests pass 123/123. Initial failures and their
corrections are retained in the existing artifact logs. Actual optional commands,
installed behavior, functional outcomes and language/encoding remain separate
qualifications. No Windows mutation, installer or publication occurred.

## Broader guarded maintenance · 2026-12-06

The main one-button consent now includes eligible replaced-component cleanup after
verified Windows integrity. Fixed requests 243/244 explicitly distinguish the full
run and readonly verification. Typed pending-restart/busy preflight reuses existing
registry/process sources. A positive zero-exit AnalyzeComponentStore recommendation
and another servicing-state check are required before StartComponentCleanup. The
recommendation and both Windows integrity sources are checked afterwards. The full
path is at most 11 tools, without a retry/repair loop; a healthy/no-cleanup path is
three checks. Readonly mode never repairs or deletes. Source repair retains its
separate existing scope rather than silently gaining cleanup authority.

Protected snapshots keep core integrity success nonterminal until follow-through
finishes. A bounded optional maintenance result preserves legacy receipts and the
four-row UI. Unknown, interrupted and partial maintenance cannot claim completion.
Tool evidence has 11-entry/16K display bounds; no reclaimed bytes or performance
gain is inferred. The main action's authored VI/EN copy includes cleanup effects
and absent Undo. All five tested viewports retain in-frame controls/results.

The BAT comparison adds the supported missing Windows component-maintenance step,
without blind service/network/policy changes, WMIC or hardcoded disk repair. Temp
and other file cleanup remain in their existing consented preview workflow. The
Microsoft behavior and TCP/IP configuration effects were checked against
[component cleanup guidance](https://learn.microsoft.com/en-us/windows-hardware/manufacture/desktop/clean-up-the-winsxs-folder?view=windows-11)
and [TCP/IP reset guidance](https://learn.microsoft.com/en-us/troubleshoot/windows-server/networking/reset-tcp-ip-net-shell).
Focused supplied/owned/offscreen validation passes 75/75. Explicit mode allowlists
and interrupted maintenance receipt recovery are included. Actual servicing, resource
cost, installed helper/UAC/reboot/disconnect and repair efficacy remain separate
qualification work. No package, push or release is part of this increment.

## Optional source fallback and next actions · 2026-12-06

Details after an incomplete run now offers explicit source repair using install.wim
on user-confirmed official read-only installation media. The existing authenticated
helper owns the held source, bounded metadata inspection and automatic compatible
edition selection. Up to 16 unique indices, same architecture/edition/build,
adequate source update level and all installed UI languages are required. Unknown
or incompatible sources stop before online repair. Metadata compatibility does
not authenticate publisher provenance. No automatic media download/mount, ESD,
standalone/network WIM, arbitrary command, registry mutation or reboot is supported.

Fixed request 242 carries at most 512 bytes; existing package/tool/peer/journal
guards apply. Source validation permits only fixed read-only Get-ImageInfo calls.
The existing core still requires measured repairable corruption before RestoreHealth
and rechecks after repair. The source variant uses fixed WIM Source/LimitAccess
arguments and cannot become a generic privileged command interface. Maximum total
is 17 metadata queries followed by at most six core calls, with admission checked
between queries and active-tool drain preserved. Source metadata is preserved as
compatibility evidence, separately from actual Windows tool outcomes.

Post-run copy separates verified Windows integrity from CPU/RAM/free-space/log
findings and absent coverage. The optional Next step action navigates to Cleanup
for fresh low-space evidence, otherwise existing Diagnostics. No cleanup or setting
change begins from that navigation. Standard use retains one primary button.
Focused validation passes 60 supplied/owned/offscreen cases; actual mounted-media,
installed helper, servicing and repair efficacy remain separate qualifications.

## Safe Refresh follow-up · 2026-12-06

The one-primary-button flow now distinguishes a fresh conditional repair from
explicit verification after a restart-required result. The latter has a separate
fixed helper request and cannot invoke repair tasks. Protected bounded tool logs
support exact-operation diagnosis. Optional already-collected Live context remains
advisory, cannot alter repair admission and cannot mask the actual repair result.

Known source/unrepairable/residual-corruption outcomes offer a paged recovery
review. The explicitly confirmed fixed Windows Recovery page handoff explains
the Windows Update repair reinstall that preserves apps/files/settings. Windows
still owns consent and the installation; Nexalyt records no recovery success from
opening Settings. Back preserves the prior result; Check again prepares fresh
ordinary consent without invoking tools. No broad network/service/policy reset,
disk repair, hardcoded drive, silent reinstall or reboot was added.

Supplied BAT inspection shows broader effects but no per-step verification and
several unconditional success messages. Nexalyt adds verification and controlled
follow-up, without claiming universal performance gains or full-reset equivalence.
The Microsoft repair order and reinstall behavior are documented in
[System File Checker guidance](https://support.microsoft.com/en-us/windows/experience/backup-recovery/use-the-system-file-checker-tool-to-repair-missing-or-corrupted-system-files)
and [current-version repair reinstall](https://support.microsoft.com/en-us/windows/deployment/install-upgrade/fix-issues-by-reinstalling-the-current-version-of-windows).
See PROJECT_STATUS for the 51-case focused gate, zero-warning build, bounds,
retained failures and actual-Windows qualification limits.

## Approved Windows Refresh implementation · 2026-12-06

The owner-approved one-button layout now replaces the default fourth tab. The
left action and active-only scan icon accompany four live step results on the
right. Compact frames use pages within the same viewport, including technical
details. VI/EN app copy explains conditional repair, possible Windows downloads
and absent Undo. Previous saved profiles remain available from manual repair.

The fixed sequence uses one authenticated existing UAC helper session and the
protected journal lock, with no additional command input, native imports or
dependencies. Initial DISM ScanHealth and SFC verification admit only measured,
successful repairable-corruption results. DISM repair is followed by ScanHealth;
SFC repair is followed by verification. Every transition persists a bounded
checkpoint before the next tool. Restart, unknown output, cancellation, failed
verification or unavailable history cannot claim full success. UI loss drains the
active tool and prevents subsequent work; helper evidence remains durable.
No Temp deletion or configuration profile is run by this action. The maintenance
busy/close path and both benchmark-start/capture admissions share the new state.

Actual installed UAC, servicing, disconnection, reboot and Windows-output-language
qualification remain distinct from the supplied-output/owned-fixture gate.
See the latest PROJECT_STATUS entry for exact evidence and exclusions.

## Optimization completion · 2026-12-06

The audited Optimization defects are addressed without new tweaks or real Windows
changes. Suggested one-run authority is separate from saved profiles and has an
exact protected receipt, sticky claim, scope checks, expiry and terminal revocation.
The exact journal reader rejects incomplete chains and preserves append order.
Saved authority also rejects unreadable/empty/corrupt-tail newer history instead
of reviving older Temp consent. Only the actual same-directory live owned writer
is excluded during its serialized operation; unrelated unknown files still block.
The defect was reproduced before correction; interrupted verified scope recovery,
successful own-writer saves and owned fixture cleanup remain covered.
Save reviews the actual draft; per-run results clear stale details and steps.
Six steps retain Temp/configuration/Windows separately. The tab exposes distinct
suggested, saved and custom actions with status always visible, applicable wizard
pages, localized consent and links to the actual recovery controls.

Startup recovery consumes its original operation, supports matching interrupted
effects, rejects conflicts and uses bounded specific records beyond the 100-row
history view. Legacy ambiguous inverses remain blocked. Power controls validate
the selected range/mode and preserve all executor guards. The performance workspace
uses in-frame paging and a separate Restore section; catalogue names/impacts are
localized while real names and logs remain raw. The catalogue and native surface
are unchanged. Verification remains setting readback, not proof of higher FPS.
Restore distinguishes unread, verified-empty and unavailable data; dark-text
contrast is checked alongside no-scroll frame geometry.

Final broad headless scope passed 1,383/1,383, including 86 affected Optimization
cases, with no selected failures/skips. Release build has zero warnings/errors;
409-file source preflight, 42 boundary regressions, eight lifecycle receipt cases,
website checks and 27 packaging fixtures also pass. Final log/TRX are
artifacts/optimization-fix-headless-gate-03.log and
artifacts/test-results/optimization-fix-headless-03.trx. Final offscreen tuning
views are under artifacts/optimization-offscreen-preview-20261206-03.
See [current status](../../PROJECT_STATUS.md) for final evidence and exclusions.
Headless/offscreen fixtures do not certify installed operation, actual setting
effects, interactive focus/UAC or second-machine behavior. No product package,
push or release is part of this work.

## Cleanup effectiveness follow-through · 2026-12-05

Owner reopened the freeze to check actual removability and unnecessary blocking.
The reproduced Read/RX ACL false positive is corrected using separate cleanup
mutation and private-data policies. Owned fixtures prove the positive delete and
receipt path; independent rights cases preserve rejection of all mutation bits,
untrusted owners and unsupported descriptors. Private journals/recovery reject
additional readers as before. No existing user ACL was changed.

Recognized shader inventory uses the existing 5,000-candidate part while keeping
40-file plans, fixed layouts, ages, depth and time/entry/directory limits. Missing
optional roots are not confused with denied or disappearing sources. Queue expiry
is checked per nonempty batch and typed pre-effect rejection reports untouched
work accurately; overall consent still expires and no timestamp is renewed.
Both review and execution ignore age only for batches requesting zero deletions.
Pending work requires a full rescan; Scan next remains the unread traversal tail.

Configured TEMP protection adds the registered Downloads location and rejects raw
short aliases before normalization. The fixed HKCU read adds only exclusions and
fails closed for the extra configured source; standard Temp stays independent.
References: [Microsoft file rights](https://learn.microsoft.com/en-us/windows/win32/fileio/file-access-rights-constants),
[generic rights](https://learn.microsoft.com/en-us/windows/win32/secauthz/generic-access-rights),
[Downloads registration](https://learn.microsoft.com/en-us/troubleshoot/windows-client/shell-experience/change-personal-folder-location-fails).
The registry is not a new deletion source and is never written by this change.

Focused validation: 168/168, final headless safe scope: 1,351/1,351, zero-warning
Release build, 408-file source preflight and 27 packaging fixtures. Real Power
Plan mutation and six named visible-window methods (seven cases) stay excluded.
Full evidence and the
retained red/initial broad-run failure are recorded in
[current status](../../PROJECT_STATUS.md). This turn uses owned/supplied fixtures,
not another real scan/deletion/servicing or UI session. Cleanup retains deliberate
unsupported-source and safety limits; it cannot certify every file called junk.

## Direct Cleanup UI review · 2026-12-05

Owner now permits Computer Use. The normal Explorer-launched current development
build was reviewed in VI/EN and normal/maximized frames. Read-only scan, 40-file
review, one exclusion retained across pages, final source-location/consent display,
cancel and normal close were observed. No final deletion or servicing approval.
The frame now uses room for all eight groups, file sizes have explicit readable
foreground, changing scope clears a stale no-target message, all-retained previews
do not request deletion, and Results has an English label. Fixed-code diagnostics
distinguish source/file validation failures without changing guard or trust.

The sampled Temp files failed the additional-writer check and were retained;
this is not evidence that they were locked or that every Temp file is disposable.
The tool context's journal admission failure was absent after normal Explorer
launch. No permission repair, trusted-SID exception, Windows protection change,
native import or product installer was introduced. The current status records
the reviewed payload hash and final validation; prior no-Computer-Use evidence
below remains historical. Installed servicing/deletion and second-machine tests
remain separate acceptance work.

Closeout passed: 98/98 focused tests and 1,330/1,330 headless safe tests, zero-warning
Release build, 408-file source preflight, website and 27 packaging fixtures. The
reviewed desktop hash was unchanged by the final build. The initial broad-run
failure expected six visible groups; the roomy fixture now requires every supported
group. Its failed log/TRX is retained separately from the passing -02 evidence.
Freeze Cleanup v1 at this scope; no new source catalogue expansion for this task.

## Supported depth expansion · 2026-12-05

The owner authorizes deeper safe cleanup in the existing tab, without Computer
Use or real data/Windows changes. This supersedes only the manual four-level
inventory/file-opening limit below: explicit manual sources now use 64 child
levels/65 held components, within the existing relative-name bound. Automatic
cleanup, 5,000-entry/256-directory/12-second parts, 40-file plans, identity/ACL/
link/lock/expiry/single-use and durable-journal guards remain. Bounded scalar
coverage distinguishes unrequested, pending, retained, failed and deleted work.
Stop returns the already observed prefix and marks the unread tail incomplete.

The eight paged groups include recognized configured TEMP (without overlapping
standard/session roots), standard-profile Chrome/Edge cache (recognized HTTP and
js/wasm formats, at least seven days old, browser closed before preview/batch),
and direct supported crash dumps (at least 30 days old). None starts selected.
These retention ages do not certify that files are no longer needed. Final
confirmation includes captured source locations; raw names/paths are preserved.
No credentials, cookies, history, offline site data, arbitrary browser profiles,
custom dump paths, service changes or direct protected Windows-tree deletion.
Actual installed efficacy and visible interaction are not claimed by fixtures.

The final implementation passed 93/93 focused tests and 1,325/1,325 explicitly
headless safe tests, a zero-warning Release build, 408-file source preflight,
website checks and 27 packaging fixtures. Real Power Plan mutation and the six
named visible-window methods (seven cases) remain excluded, not silently passed.
Retained evidence: artifacts/cleanup-depth-focused-02.log and
artifacts/cleanup-depth-headless-gate.log with matching TRX. No product package,
actual cleanup, UAC, source push or release was performed.

Reviewed platform references for these fixed scopes (no external code copied):
[Chromium user data directories](https://chromium.googlesource.com/chromium/src/+/refs/heads/main/docs/user_data_dir.md),
[Chromium disk cache](https://chromium.googlesource.com/chromium/src/+/main/net/disk_cache/disk_cache.cc),
[WER local dumps](https://learn.microsoft.com/en-us/windows/win32/wer/collecting-user-mode-dumps),
[DirectX diagnostic dumps](https://learn.microsoft.com/en-us/windows/pix/directx-dump-files/analyze-dump-files-in-pix).
The seven/thirty-day ages are Nexalyt retention decisions.

Owner approves the reviewed four-tab prototype for real WPF implementation on
`feature/nexalyt-maintenance-ux`. Keep the shell, existing histories, Auto
Maintenance, Repair helpers, Startup/Autoruns and Uninstaller. No push, release,
real cleanup, servicing, settings or security changes in this development run.

## Work and verification

1. Group selection with no preselection, scoped recycle drive, explicit eligibility
   independent of unknown bytes, single immutable preview/confirmation and results.
2. Manual Temp broadens file types/age only for an explicitly selected fixed Temp
   scope. Reuse bounded inspection and held-file SafeCleaner; preserve legacy
   40-file plans and automatic old-Temp policy. Bound the manual inventory/plan,
   reject reparse/foreign roots/changed files and do not claim complete cleanup.
3. In-app Windows component analysis/cleanup and Delivery Optimization use fixed
   supported commands through the existing authenticated/elevated Repair helper.
   No arbitrary scripts/arguments, registry cleanup flags, ResetBase, direct
   SoftwareDistribution/DataStore/Installer/WinSxS deletion, service stops or
   forced servicing termination. Unknown size stays unknown. Recheck eligibility
   before effect; reject unsupported/busy/unverified states.
4. Simplify the four existing tabs; show active work across tabs, scoped UAC
   cancellation, partial results, startup restore and check/repair/recheck.
   Keep uninstaller/refresh routing and original task cancellation/lifetime rules.
5. Fixture tests: non-old/non-tmp manual candidates, protected/changed/locked files,
   bounds, expiry, cancellation, no implicit automatic grant; supplied command
   output, command allowlists, unsupported/busy states and WPF group bindings.
   Build Release, run focused tests then ReleaseReview, inspect inactive EXE.

## Evidence limits

Fixtures and supplied outputs do not establish real servicing efficacy, UAC,
vendor module compatibility or complete Temp clearance. Product 1.0.0 and tags
remain immutable. Report concrete missing support rather than simulate success.

## Completed evidence

ReleaseReview: 1,247 safe tests and 27 packaging fixtures passed. Post-polish
Release build and 42 affected UI/maintenance tests passed, including authored
label translation without rewriting filenames. Earlier focused run: 53 passed.
393-file repository/manifest preflight passed. Actual inactive EXE: four tabs,
readable state/size text, checkbox-to-detail synchronization, expand/collapse and
normal close inspected; no real servicing, UAC, deletion or Windows change.
Windows Temp remains limited to current-account accessible eligible files; no
elevation fallback. Manual inventories retain directory/depth/time/count bounds.
The account-bound journal remains blocked in the Codex-launched development
context; guards were not relaxed. Supplied outputs are not actual servicing proof.

## Owner refinement · 04/12/2026

Fit all four sections without page/list/detail scrolling, preserve full data via
viewport pages and exact-source copy, keep task actions visible, paginate settings
and confirmation inside the frame. Cover small/busy states and contain rows within
their viewport rather than hiding scrollbars over clipped data. Report per-group
confirmed effects, retained files, unstarted work and unverified system results.
Keep draft settings until explicit save; no automatic Windows/app changes.

Final 04Dec evidence: 1,262 safe tests + website/27 packaging fixtures passed;
final frame/accessibility and startup-classification checks passed 79 affected tests/source preflight.
Actual inactive EXE fixed frame, source reader and accessible controls inspected.
Real servicing, cleanup, settings changes and reporting were not invoked.
Startup report classification also preserves PreviewNotActivated and the generic
DeploymentVerificationFailed code through the fixed privacy allowlist. Current
EXE metadata confirms a development build; this does not diagnose a historical
installed-product failure from the generic report alone. Activation is unchanged.
The 30 focused support/report reliability tests passed locally without sending.

## Cleanup-only corrections · 04/12/2026

Owner approves fixing all six audit findings plus bounded continuation and
per-file review/results, without Computer Use or real cleanup. DFS continuation
keeps at most five ancestor enumerators and one pending entry; each part remains
bounded to 5,000 entries/256 directories/12 seconds/four child levels. Shader
parts keep at most 40 candidates. Current candidates are replaced, not accumulated
without limit; new previews/consent are required. New scan resets continuation.

The visible feedback, inspected-page context, current-vs-last-result state,
English authored copy and Delivery capability wording were corrected. File
exclusions narrow existing immutable plans without renewing age or changing
identity/authority checks. Final confirmation lists exact system tasks and leaves
native Windows confirmation intact. Receipts preserve excluded names and unknown
effects; raw Copy is retained separately from translated display.

Owned-fixture coverage includes 310 retained directories, 5,007 retained files,
shader continuation, cancellation/disposal, subset expiry/single-use, pending and
withheld counts, language changes, overlay lifecycle and paged VI/EN geometry.
Installed cleanup/UAC remains unqualified; no real user-data or Windows effects.
The implementation passed 1,283 headless safe tests, website/source checks and 27
packaging fixtures. The real Power Plan mutation and six visible-window methods
(seven cases) are excluded to respect the owner's active use of the computer.
The first full run's kept-vs-deleted expectation failure is preserved in the
attempt1 evidence; the corrected test asserts the excluded name appears only in
kept records. A final focused run additionally checks continuation after removing
an earlier owned synthetic part: 75/75 passed with a zero-warning build and the
400-file preflight. No product installer or source distribution made.

## Startup separation and guarded source inventory · 07/12/2026

Owner narrows maintenance to Startup; installed applications/uninstall stay in
advanced tools. Advanced Services & Tasks has two sections, with legacy startup
routes redirected to maintenance. Shared spectrum navigation is retained. Startup
has 13 source filters, source labels, a coverage report, pagination and automatic
entry refresh; no duplicate application inventory is queried by this page.

StartupCatalog extends existing Run/RunOnce/Startup inventory with fixed readonly
Registry metadata for Explorer paths/policies, Winlogon, AppInit, IFEO, Active Setup,
BootExecute, AppCertDlls, LSA, Print Monitors and driver registrations. Added rows
cannot mutate Windows. Missing rights and bounds remain explicit gaps. Limits:
2048 rows plus gap, 128 names/children per source, bounded strings; the extension
stage checks an eight-second budget between probes, not a hard total OS deadline.
This is not full Sysinternals Autoruns parity or proof that a registration runs.

Failed/cancelled inventory refresh revokes selection, preview, apply and recovery
at UI and executor boundaries; retained old rows are explicitly readonly. Profile
apply/recovery also requires a fresh snapshot. Supported startup changes keep the
existing confirmation, journal, exact-target and verification restrictions.

Evidence: startup-only-build08.log has zero warnings/errors; focus02 passes all
95 relevant tests, none skipped. Repository04 checks 436 source files; tooling04
passes 42 boundary and eight lifecycle fixtures. VI/EN layouts rendered offscreen
using supplied data. No Computer Use, real inventory probe, Windows modification,
installer, merge, push or release. Actual user-system actions remain untested.

## Startup correction and proposed grouped UI · 07/12/2026

Owner requests startup bug fixes first, then a UI proposal before replacing the
actual view. StartupCatalog now exposes typed category/group/trigger metadata via
one compatibility adapter over existing source records. Existing UI filters use
exact category boundaries rather than arbitrary Contains/StartsWith checks;
unknown sources stay unclassified. No registry probes, mutation targets, native
bindings or permissions were added. Only the catalog presentation pin changed.

InvalidDataException from inventory now retains old rows readonly and revokes
selection/actions. Post-change reread also contains malformed data, argument and
cancellation failures, clears selection and requires a fresh read. Startup-only
reads forcibly discard installed-application rows even if supplied by a reader.
No claim that these code findings diagnose every reported real-machine failure.

Build01: zero warnings/errors. Focus01: 97/97 related tests pass, none skipped,
including exact-source false positives, distinct registrations, malformed data,
old-snapshot action gates and installed-row exclusion. Repository/tooling and
prerequisite checks recorded under artifacts/startup-grouping-*. No Computer Use,
real inventory invocation, startup mutation, installer, push or release.

The chat mockup proposes Logon / Run once / System components, dense rows, selected
item details and preview-before-confirmation. It uses supplied illustrative rows;
seven local interaction assertions and script syntax passed without a browser.
It has not been visually inspected or integrated into the WPF view. Existing WPF
UI remains until owner reviews the proposal. Full Autoruns parity is not claimed.

## Approved grouped Startup UI implemented · 07/12/2026

Owner approves the grouped mockup. The WPF maintenance page now defaults to Logon,
with Run once and System components as separate groups. System source filters are
only visible in System components; unknown sources remain a distinct filter there.
Wide views use three equal group choices; compact views use a synchronized selector.
Single-column rows show neutral/available icons, publisher, trigger and state;
compact rows retain state and selected-target details without scrolling. The same
existing guarded source catalog remains; no full Autoruns parity is claimed.

Paging is centered and derives capacity from the viewport, up to 18 compact rows.
Selection clears on group/source/page/filter changes when no longer visible.
Selected details distinguish source registration from current execution. Change
is labelled Preview; readonly entries omit mutation buttons, and recovery appears
only when a matching receipt exists. Existing consent, current-target, freshness,
journal, protected-item, close and benchmark guards remain. No executor/native
source, Windows target, package or privilege changes. Automatic visible-entry
inventory/coalescing is retained with no timer or hidden rescan on group changes.

Coverage keeps source gaps separate from normal rows and lists up to 64 source
warnings; selected-entry details no longer repeat the full coverage report.
Stale snapshots show a visible readonly warning. VI/EN labels and offscreen layouts
are checked at 425x317, 493x317, 680x480 and 1100x700. Rendered VI/EN wide PNGs were
inspected; the missed English read-only/count labels were corrected before handoff.

Evidence: startup-rows-build08.log has zero warnings/errors. focus02 passes 98/98,
none skipped, including source separation, compact pagination, stale revocation,
coverage, localization, icon-crash, startup recovery and related maintenance views.
Repository04 validates 436 source files; tooling03 passes 42 boundary and eight
lifecycle fixtures; prerequisite check passes. Earlier layout01 was interrupted
because a new test awaited a WPF continuation without pumping; it now uses the
existing bounded fixture dispatcher pump. Layout02's expected-two-rows assertion
was corrected to respect small-screen pagination. No failure was suppressed.

No Computer Use, visible app launch, real inventory probe, real startup/Windows
mutation, installer, merge, push or release. Fixture rendering is not qualification
of actual user-system mutations. A separate hash-verified review folder is created
from the tested StartupRowsReview output for the owner to open manually; Live is
not activated by this development build.

## Split administration session and functional Startup correction · 07/12/2026

Owner explicitly selects UAC-at-open for the administration component while UI,
Live, capture, recording, per-user cleanup and data remain under the original
standard token. This supersedes the earlier no-startup-UAC preference only for
this fixed same-account administration launcher, not the native/data guards.
The application manifest stays asInvoker; no SYSTEM/TrustedInstaller impersonation,
security-policy changes or whole-UI elevation were introduced.

AdministrationSession starts only from the verified protected Product installation.
A review/dev copy reports that requirement instead of bypassing it. Normal default
launch establishes the session before the main window is shown; cancellation leaves
the ordinary UI available. The maintenance header shows status/reconnect. Five
fixed helper modes only: repair/refresh, services/tasks, selected app Registry,
existing machine tweaks, selected machine Startup. Every helper keeps its original
PID/start/session/SID peer, preview/COMMIT, journal and readback protocol. Broker
passes no arbitrary executable, script, path, command or tool argument. Existing
helper launch sites use the broker when ready, or their explicit per-task UAC when
no session is available; an uncertain broker launch never retries via fallback.

Broker bounds: current-user-only 16KiB framed pipe, exact peer PID plus same-account
handshake, fixed installed executable/parent identity, unique request IDs, four
active children/128 launches/eight hours maximum, 30-minute idle maximum capped by
remaining lifetime. EOF stops admission; already-consented children finish naturally.
No force-kill, auto-reconnect, Windows changes or servicing occurs just by opening
it. Sensor-specific privilege/qualification paths are unchanged. Other-account UAC
credentials cannot become authority over the original user's data.

Startup now supports recognized existing HKLM Run and Run32 approval values through
its dedicated helper, alongside existing HKCU Run. Run32 approval is read/written
in the 64-bit StartupApproved/Run32 location; distinct HKLM registrations are not
collapsed. Helpers require known bytes, unchanged command/publisher, protected
Registry ancestors, normal-user durable journal, explicit prepare/COMMIT and exact
readback. No key/value creation/deletion, Run command changes, unknown-state guess,
RunOnce/Startup-folder/driver/security toggles. Receipts include source scope;
legacy HKCU receipts cannot authorize HKLM or the other Registry view.

UI labels now distinguish actionable, protected, unverified and unsupported sources,
show actionable counts and explain the selected reason. Results/cancellation and
unverified rereads remain visible instead of disappearing into the coverage tooltip.
The selected-action region reserves its height; page labels are assigned once;
authored headings are translated before assignment. The fixture repeatedly selects
last rows across VI/EN and compact/boundary/wide sizes, retaining the same selection,
ItemsSource, row container, page and icon generation through twelve presentation
cycles. This is evidence against the identified layout/container churn; real desktop
flicker and actual UAC/HKLM effects remain unqualified in this no-Computer-Use scope.

Evidence: admin-startup-build06.log: zero warnings/errors. related04: 192/192 related
cases pass, none skipped. Includes actual byte transition/readback/restore on a new
owned HKCU fixture (never actual HKLM/startup), wrong-scope recovery rejection,
unknown/protected target rejection, fixed-launch/replay/quota bounds, oversized wire
rejection, two-ended owned pipe PID checks and bidirectional framing without any
process launch/elevation, and UI stability/related maintenance regression tests.
ExplicitOwnedInactivePlanRoundtrip is excluded because it changes a real power plan.
Repository04: 439 files; tooling04/03: 42 boundary/eight lifecycle fixtures; doctor
passes. Initial focus01 exposed compact header overflow; corrected. related02's
new pipe fixture initially awaited flushing before starting its reader; corrected
to exercise concurrent peers without relaxing its three-second timeout. Evidence
is preserved. No Computer Use, real inventory probe, real UAC, install, real Windows
setting change, merge, push, release or overwrite of immutable 1.0.0 distribution.

Current limitation: end-to-end Product broker launch, consent cancellation, helper
completion and real HKLM startup effects still require a verified installed-build
qualification under separately permitted runtime scope. Do not label these fixture
results a completed administrator deployment qualification. The new review folder
contains the exact tested development output for manual UI/HKCU-scope review; it
does not activate the protected Product administration channel or Live.

## Whole maintenance audit and closeout limits · 07/12/2026

Scope: all three System Maintenance sections, including command admission, progress,
preview, results, journal/recovery and the split administrator session. No Computer
Use, app/window launch, real cleanup, Windows configuration changes, UAC trial,
installation, merge, push or release was performed in this audit.

Verification for this checkpoint: maintenance-audit-build03.log reports zero
warnings/errors. maintenance-audit-headless02.trx passes 1505/1505 cases, zero
failed/skipped in the selected safe suite. The explicitly excluded real-power-plan
case and six visible-window methods (seven cases) remain unrun, not counted as
passing. Headless chart visibility was forced off for this test process only.
maintenance-audit-repository03 checks 440 reviewed source files; tooling03 passes
42 boundary/eight lifecycle fixtures; doctor03 passes prerequisites only. The
packaging01 suite passes 27 packaging fixtures, not an actual installer release.
Earlier headless01 retained one obsolete advanced-tab expectation failure; that
fixture now asserts the correct detached legacy route and the final gate passes.
Corrections in this checkpoint:
- A disposed administrator process/pipe now reports unavailable instead of throwing
  when readiness is queried. The protected installed-Product requirement is intact.
- Null or oversized startup receipt scope is rejected before recovery lookup;
  recognized legacy HKCU receipts remain compatible, never machine authority.
- Repair and cleanup analysis ignore progress posted after their operation ends.
  Output from a former cleanup task cannot replace the following task's context.
- Per-run optional refresh choices are consumed before invoking the runner, including
  synchronous initialization failures. Such failures produce a visible result.
- Compact refresh progress keeps the visible step collection/containers when the
  rows have not changed. This addresses identified presentation churn, not a claim
  of visually qualified on-screen animation.
- Startup coverage includes journal/admin/read freshness and actionable/protected/
  unverified/unsupported counts. Administrator authority does not invent missing
  source-specific editors. An obsolete detached-view fixture was updated for the
  removed advanced Autoruns tab, retaining no-scan/no-launch assertions.

Implemented feature inventory:

| Section | Supported work | Material limits |
| --- | --- | --- |
| Cleanup | Eight groups: account Temp, permitted Windows Temp, selected-drive account Recycle Bin, NVIDIA DX/GL cache, superseded update components, unpinned Delivery Optimization cache, recognized Chrome/Edge HTTP/code cache, old account crash dumps. Scan/continue, select, preview, explicit confirmation, per-group result and history. | Locked/changed/unsafe files are retained; ordinary-user file access remains. Browser cache is age-gated at seven days, crash dumps at thirty days. Component/cache servicing requires confirmed eligibility. Recycle/cleanup/servicing are not whole-machine Undo operations. |
| Startup | Grouped Logon/RunOnce/System inventory, source filters, search/sort/paging/details, optional true icons; preview, consent, journal and exact readback/restore for recognized existing HKCU Run64 and HKLM Run64/Run32 approval states. | Protected/unverified entries cannot be toggled. Startup-folder and RunOnce editors are not implemented. Deep Explorer/Winlogon/AppInit/IFEO/Active Setup/BootExecute/AppCertDLLs/LSA/print/driver sources are inspection, not full Autoruns parity. |
| Refresh Windows | One-button servicing/reboot checks, DISM/SFC diagnosis and conditional repair, verification, conditional component cleanup; explicit per-run DNS cache/Store cache/policy report options; compatible install.wim source route, verification after reboot, history/details and safe between-tool stop. | No generic policy/network reset, ResetBase, forced servicing termination or automatic reboot. Policy work is a read report. Repair and deleting files cannot guarantee faster Windows or a reset-equivalent result. |

Closeout decision: feature scope can be frozen for qualification; this audit does
not establish final branch/merge/release or installed administrator acceptance.
Before closing: qualify the verified Product installation's UAC accept/cancel and
same-account helper completion; qualify supported startup apply/readback/restore;
exercise approved cleanup and servicing success/failure/reboot/stop/close paths in
an explicitly authorized disposable Windows environment; inspect the actual UI,
keyboard/accessibility and second-Windows compatibility. Fixture output is not
permission to perform those real effects on the owner's machine.

Potential later work, not silently included: reversible Startup-folder/RunOnce
management with source-specific review and recovery; additional well-defined cache
providers only after coverage, ownership and deletion rules are specified. No RAM
purge, blind security/policy edits, indiscriminate disk sweep or speculative tweaks.
