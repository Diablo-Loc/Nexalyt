# Nexalyt 1.0.0 Stable — release handoff

## Published · 29/11/2026,17:30ICT

Owner approved immediate public publication after the complete draft and limitations
were presented. [Nexalyt1.0.0](https://github.com/Diablo-Loc/Nexalyt-Releases/releases/tag/v1.0.0)
is Latest, not Draft or Pre-release. Release ID462262388. Only installer, SHA256SUMS.txt
and RELEASE_NOTES.md were uploaded; no source/history push or source remote. GitHub's
two automatic source archives contain the distribution repository's own contents.

Public API and actual download verification passed for all three assets: exact local
bytes/SHA256 and GitHub digests match. Evidence is github-public-verification.json in
artifacts/phase07-stable-review. Normal installed1.0.0 About check confirms no newer
Stable in the official channel; this verifies the real public lookup on the same version,
not an executed upgrade from an older RC after publication. RC-to-Stable ordering and
notification behavior have the retained regression evidence. The app was closed normally
with no owned processes remaining. No Windows repair or user-data deletion was executed.

Installer:59,879,153bytes;SHA256
3098D1683EE4F18E92C810BF63B728674D504349CC9545DD4E91B967CF1C81E2.
Payload source4a5c408/localv1.0.0. Preserved phase tags; later commits document release.
Remaining limits are disclosed publicly, including unsigned Setup, optional sensor
coverage, manually run updates and no second-Windows retest of the original CPU incident.
Historical local/draft/account-pending sections below do not override public status.

## Current release · 29/11/2026

Local final deliverable: `artifacts/Nexalyt-1.0.0-Stable/` contains only
`Nexalyt-1.0.0-win-x64-setup.exe`, `SHA256SUMS.txt` and `RELEASE_NOTES.md`.
Setup59,879,153bytes; SHA256
`3098D1683EE4F18E92C810BF63B728674D504349CC9545DD4E91B967CF1C81E2`.
Build source is4a5c408301aedd0441f222c42b910c754e9a95c2. Exact installer successfully
upgraded the RC.8 installation:518payload hashes verified, preferences/support journal
preserved, no driver preparation/restart. Normal Explorer EXE1.0.0 shows current CPU,
GPU and both DIMM temperatures, two GPU choices, NVMe data, three Deep Storage drives
and a successful read-only Cleaner inventory. Pause and normal close leave no owned
app/worker/sensor processes. No new Defender1127 SensorHost event; CFA remains enabled.
Evidence is in artifacts/phase07-stable-review. No real cleanup or servicing performed.

Publication is authorized by the owner but still requires GitHub authentication. Upload
only those three distribution files to Nexalyt-Releases, create `v1.0.0` (Latest, not
Pre-release), then verify public assets/download hash and update lookup. No source remote,
source push or public availability is implied by this local acceptance.

The owner authorizes final Stable distribution, ending the RC sequence. Product version
is 1.0.0; Windows file build is 1.0.0.9 to preserve upgrade ordering over RC.8. The installer
is rebuilt from committed source, not a renamed candidate. Exact installer hash, installed
manifest/data-preservation results and release assets are recorded after packaging below.

The last transport correction removes per-byte asynchronous reads without changing sensor
samples, source timestamps, identity validation, frame limits, deadlines or resource guards.
Release safe suite1239/1239 passed, zero skips inside the authorized filter; the one
real Power Plan mutation test is excluded.361-file source and27 packaging checks passed.
An aggregate WPF fixture deadlock was corrected by pumping bounded teardown continuations
and isolating shared WPF state; it was not ignored or given a longer hang timeout.
The installed preceding build completed the owned one-minute benchmark and remained Live;
no new CFA sector-access block occurred with Windows protection enabled. This is local
evidence. Original second-OS CPU logs had no stacks; cross-hardware certainty is not claimed.

V1 updates notify and open the official installer page. No unattended updater, automatic
Windows repair, universal sensor coverage or FPS improvement is promised. Setup is unsigned;
SHA256 verifies byte integrity, not publisher identity. User support sends only after preview
and consent, with ZIP export as fallback. No source remote or source push is performed.

**All RC sections below are retained historical records.**

## Unreleased RC.8 review

Current integration build is1.0.0-rc.8, **not Stable yet**. Cleanup candidate retention,
single-click selection/preview, safe-close and drive enumeration fixes reuse existing
executors. Update notifications reuse the reviewed GitHub lookup: opt-out setting,
startup deferral,12h attempt throttle, no log upload, no downloader/background installer.
Only a Stable product Release with its uploaded exact-name installer and SHA256SUMS
can raise a new-version action. Tag-only/draft/pre-release/foreign assets are rejected.
The public repository exists; its latest-Stable API currently returns404. A future
public update roundtrip remains dependent on publishing a qualified Stable release.

### Git and future releases — separate source from distribution

The source checkout already has Git history and phase tags. Do not run `git init`
again, reset history, or add the public distribution repository as its remote. This
checkout currently has no remote; GitHub CLI is not installed/authenticated. If backing
up source, first confirm **Diablo-Loc/Nexalyt is Private**, then add that source repository
as `origin` and push only when the owner authorizes it. Repository visibility is never
changed by the application or packaging scripts.

After verifying the source repository is Private, the owner can run from the source
checkout (these are instructions, not commands executed by this review):

```powershell
git remote add origin https://github.com/Diablo-Loc/Nexalyt.git
git remote -v
git push -u origin HEAD
```

Keep `Nexalyt-Releases` out of this remote list. If `origin` already exists, inspect
its destination before making any change; do not blindly replace it. Do not push all
tags or create a product Stable tag until the corresponding release is qualified.

Users do not need Git, a GitHub account or a remote to receive update notifications.
The installed app queries `Diablo-Loc/Nexalyt-Releases` through the public GitHub API.
For each future version, update the three version fields in Directory.Build.props,
build/test and commit the verified source, then run the existing package-release script.
Keep packaging inputs (PresentMon and official sensor prerequisite) at their reviewed
versions/hashes. Test that exact installer; never rename an old RC installer to Stable.

On [Nexalyt-Releases](https://github.com/Diablo-Loc/Nexalyt-Releases/releases), create
a **draft** product Release such as`v1.0.1`, attach only
`Nexalyt-1.0.1-win-x64-setup.exe`, `SHA256SUMS.txt` and the reviewed release notes.
No source checkout or source-history push is needed to upload release assets. Upload
all assets before publishing, leave Pre-release off for Stable and mark the intended
Stable as Latest. Phase tags and RC releases are not product Stable updates. GitHub's
automatically generated Source archives contain the distribution repository's own
contents, which must remain distribution-only. Verify visibility/files before publishing.

After publication, download the installer back, compare its SHA256 with the locally
qualified artifact and test an older installed Nexalyt: About → Check for updates must
show the new version/notes and open the exact official Release page. Close Nexalyt and
run the new installer; configuration, history and account data should be preserved.
No automatic installation/rollback daemon or publisher signing certificate is supplied
by this v1 path. SHA256 detects changed bytes; it is not a publisher signature.

References: [GitHub release management](https://docs.github.com/en/repositories/releasing-projects-on-github/managing-releases-in-a-repository),
[latest Release API](https://docs.github.com/en/rest/releases/releases#get-the-latest-release),
[generated source archives](https://docs.github.com/en/repositories/releasing-projects-on-github/about-releases).

The second-Windows RC.7 benchmark report contains a later UI-process CPU guard stop
(207s). Startup qualification alone was insufficient; keep this release blocker open
until a concrete workload correction and appropriate validation exist. No guard limit
is raised. Separately, Defender event1127 confirms SensorHost raw-disk access was
blocked. LHM Storage/SMART initialization has been removed and rejected at the helper
source boundary. Windows storage/NVMe read-only queries remain. Do not instruct users
to allow protected sector access or disable CFA. Confirm the new installed helper
produces no new1127 event before recommending another pilot installer.

Additional corrections preserve responsive safe-close waiting during maintenance and
restore drive-list initialization if Deep Storage was first opened while another
operation was busy. Focused Release fixtures70/70 pass; the installed EXE and new
installer have not yet been qualified. No release is published or tagged.

## RC.7 — measured UI startup compilation correction

Matched local comparison isolates background UI tier promotion: identical cfbb0cd
binaries/workers/framework/renderer with only Nexalyt.runtimeconfig policy differing.
Paired14second process observations inside16second traces:2125msUI CPU with default
tiering versus375msoff; System.Windows JIT completions4048versus50. Real Live and
portable sensors remain active. The result does not claim hardware-wide CPU savings;
the diagnostic capture itself adds overhead and the second OS supplied no stacks.
Keep the affected Windows pilot as the next acceptance step, with its existing guard
fully active. Detailed failed/successful historical evidence is retained, not replaced.

UI project now sets TieredCompilation=false; helpers retain their default policy.
ReadyToRun framework code and normal JIT stay enabled. No fixed machine ID, CPU
affinity, power-plan change, startup grace period or guard relaxation is used.
Generated runtimeconfig is tested and checked before packaging. RC.7 also includes
the typed History cell and nested SelectionChanged corrections from cfbb0cd.
Version1.0.0-rc.7/file1.0.0.7, same pinned runtime10.0.15/dependency versions.

Reference: Microsoft documents [tiered compilation](https://learn.microsoft.com/en-us/dotnet/core/runtime-config/compilation)
and the [runtime design and background compiler startup tradeoff](https://github.com/dotnet/runtime/blob/main/docs/design/features/tiered-compilation.md).
No new SDK, profiling dependency or tracing provider is included in the product.

Before creating the candidate: Release0warnings/0errors;122focused and1226safe full
regressions passed;361-file preflight and27source-packaging fixtures passed. The
real Power Plan mutation test stays outside the authorized filter. Ordinary
installed startup/cleanup will be verified after the complete RC.7 installer upgrade.

Completed installed check: sourcee7d497babfaa42a8c5114f790fa9c085c84f4cda,
518matching payload hashes, preferences/support journal retained, LocalUiReview
absent, no driver install/reboot. Ordinary unprofiled60.34sCPU observation has
UI average0.334%whole-system capacity (UI only), final UI private92.36MiB; first
interval2.016%then0.857%and0.389%, so the unchanged three-high-interval guard stays
effective. GUI Live exceeded150s; recorded21frames, reviewed actual nonblank
UTC/value/quality cells and exported/app-verified233925bytes. Closed normally,
then no app/collector/sensor processes remained. No online submission or force kill.

Local handoff: artifacts/phase07-rc7-final contains the installer, SHA256SUMS.txt and
RELEASE_NOTES.md. Installer59,884,560bytes; SHA256
308BEE8AB8D6D72336342F9DEFBE343858386DBDC8A2E920CE9ECAC5624D6347.
Retest initial Live for2–3minutes on the affected Windows first; this is a candidate
with a measured local cause/correction, not proof that every cause on that OS or
every hardware combination is resolved. No publication/push/product tag.

## Release hold after RC.6 external pilot

Do not publish/distribute the RC.6 handoff as an accepted release. The owner's
second-Windows log confirms CpuBudgetExceeded after three intervals exceeding the
unchanged2%whole-system CPU budget (20logical processors). UI CPU alone exceeds the
limit before portable sensor startup;137.53MiBcombined private memory does not
trigger the350MiBlimit. The original baseline and first worker CPU are not wrongly
charged. The delivered Sentry screenshot shows the same explicit cause; receiving
the report works, but that is not evidence that Live works correctly.

Source corrections remove whole-shell localization/navigation work caused by
nested selection events, using WPF OriginalSource, and preserve typed/formatted
historical values through localization. These are actual defects, with routed-event
and typed-cell regressions. They do not establish that all second-Windows CPU load
is explained. The local15second process sample overlaps accessibility inspection
and is not an unattended CPU baseline. No guard relaxation or machine-specific
hardware fallback is accepted. No replacement installer or Stable qualification is
claimed. Installed RC.6 remains unchanged; retain failed pilot artifacts and resolve
the external CPU stop before resuming release handoff.

Source validation: Release0warnings/0errors; safe regression1225/1225passed,
localization/navigation8/8passed,361-file source preflight passed. These checks do
not replace unattended validation on the affected Windows. No installer/version/tag
change or additional online report was made in this source correction.

## RC.6 targeted cross-Windows diagnostic candidate

The owner's second-Windows RC.4 ResourceGuard stop is not established as fixed.
Original data lacks the exact trigger, and current-host observations did not
reproduce it. A final bounded review of resource deltas, startup, support capture and
session admission found no justified reason to alter thresholds or system settings.
No speculative performance/renderer/driver change was made.

An initially suspected report-latch bug is not reachable through the supported
same-window guard flow: safety failure refuses session renewal, unlike operator
Pause. The speculative change was reverted. The regression now exercises actual
supported behavior in two fresh in-memory windows, memory then CPU failure, without
hardware or external submission. Early fixture failures/timeouts are preserved in
artifacts/phase07-rc6-review, not counted as passes; the final focused39cases passed.

RC.6 incorporates corrected two-adapter selection, aligned RAM/retained Celsius
units, and frozen bounded guard snapshots in the reviewed incident log. It does
not reconstruct the missing RC.4 numbers or promise all sensors on every device.
Retest the initial Live workflow on the second Windows first. If it stops, the
normal error prompt prepares the actual filtered log; explicit Send or ZIP export
is enough, with no need to find the old Guard failure panel. The user must review
and consent to any network report. Do not upload an entire source tree or driver dump.
Only proceed to broad product acceptance after resolving/qualifying that pilot stop.

RC.6 gates: Release build warnings0/errors0, full safe suite1222/1222 (no skips;
real Power Plan mutation trial outside the authorized filter), focused39/39,
source/manifest preflight361. Guard calculations and the speculative report-latch
change have no production diff in this milestone. The new regression proves existing
guard admission/reporting behavior, not a causal fix for the second Windows.

Handoff: artifacts/phase07-rc6-final contains only the setup, SHA256SUMS.txt and
RELEASE_NOTES.md with the targeted retest instructions. Clean source
7c66fcf91e3c249d4f122d038b2b074f79b714d8; setup59,862,899bytes,
SHA25692F288F4E32C81FB94A787F243BBD91777AE2EE7641681F638A58C08DA244EA6.
Actual installer upgrade verified518payload hashes, preserved preference/support
journal bytes, and removed the local-only UI review patch descriptor by installing
the complete official candidate manifest. Sensor driver task deselected, no reboot.
Installed app/EXE/worker/helper metadataRC.6/file1.0.0.6. GUI displayed two adapters,
CPU/DIMM/NVIDIA measurements after startup and Live beyond100seconds on this23H2 host.
No new online report or Windows repair was performed. This is short local smoke
evidence; the original second-Windows stop is still an unresolved external qualification.

## RC.5 candidate01 withdrawn after owner review

Do not distribute artifacts/phase07-rc5-candidate-01/installer. The owner found a
real product error missed by initial review: NVML, LHM and Windows entries numbered
as four GPUs on a two-adapter system. RAM module readings were also too closely
packed. Existing source-isolation tests proved no cross-source borrowing, not a
correct physical-adapter picker. They are not evidence that this UX was correct.

Correction uses HomeGpuChoices as a presentation projection of Windows adapter rows;
the existing complete source list/Hardware readings are preserved. Only a unique
matching OS LUID allows NVIDIA readings to represent that Windows adapter. No match
by names, vendor, ordinal or configured machine count. Without a Windows inventory,
single-API NVML devices or startup metadata remain a clearly bounded fallback;
portable devices without verified identity are not counted as extra Home adapters.
Independent fixtures cover duplicate providers, identical GPU models with distinct
LUIDs, and refusal to borrow same-name native readings without identity.

Intel presentation formerly counted all LUID-bearing rows, which omitted legitimate
IGCL values when NVIDIA/Windows source identities were also present. It now requires
one integrated Windows adapter, while the original provider/device alias, exact LUID
and freshness checks still apply. No new topology, helper, collector, API, driver or
privilege behavior is introduced. Reviewed pure-presentation Sources.cs canonical
pin:015F198B248637FE0DF0CAA96E6D3EEEB4DE309BA4BCF0D9BF063C5F07C82D8A.

The RAM row uses equally sized module cells next to speed; supplied0/1/2/4module
fixtures verify actual two-module centers/baseline against the CPU cells. WPF layout
fixtures run serially because shared XAML/resource caches cannot be parsed in
parallel STA cases reliably; failed parallel attempts are retained, not marked pass.
The original second-Windows ResourceGuard incident remains unresolved separately.

Correction gates: focused GPU/layout/typed bindings53passed, then Release build
warnings0/errors0 and safe suite1221passed (no skips, explicit real Power Plan trial
excluded). Local UI review will update only the installed app binaries with exact
hashes and backups; it is not a rebuilt/distributable installer. The candidate01
installer remains withdrawn. Old setup hashes/evidence are retained as history.

Local review source6496dda replaced exactly five UI app/core binaries after verified
backups; all518installed manifest hashes verified, worker/helper unchanged. Actual
EXE showed exactly two choices (RTX4060 and Intel UHD), valid selected NVIDIA
temperature/power, and evenly spaced real DIMM readings. This is not a new installer.
The real review also caught DIMM's missing Celsius suffix after display localization:
the card now uses bound numeric and literal-unit inlines, preserving both. Final
18real-XAML/binding fixtures verify rendered units after localization plus positions;
the full1221safe suite preceded that small inline-only correction.

Final local review0f69844: five app binaries updated with a new verified backup,
all518installed hashes checked again; no new installer. Actual populated RAM shows
Celsius units and equal spacing; Home still has exactly two devices after portable
sensor startup. Switching to Intel shows its Windows load without borrowing native
NVIDIA or unmapped LHM clock/thermal/power; switching back restores measured NVIDIA
readings. Intel's missing channels and the second-Windows stop remain explicit limits.
App left open for owner review; no report sent or Windows configuration changed.

## RC.4 pilot failure and RC.5 diagnostics/Home correction — 29/11/2026

Owner-supplied Nexalyt-report-20261129-120844.zip was read in place, not executed or
uploaded. Its report id b936864955144b9586ad8963f97f11aa matches the supplied Dashboard
screenshot: online delivery worked. Its frozen cause is ResourceGuard/worker Publish;
Sensors NotStarted is the last recorded state before the stop, not proof of sensor
hardware incompatibility. CPU/RAM/disk samples were visible before the stop. Exact
guard type and measurements were absent in RC.4; the actual second-Windows failure
remains unresolved, not reclassified as a harmless N/A or declared fixed.

RC.5 adds at most four existing resource-guard points (per-role cumulative CPU and
private bytes, interval/CPU coverage, logical processor count and unchanged limits)
only after a guard failure. Invalid samples themselves are omitted. The model keeps
an immutable snapshot, not worker/process/budget objects. Support projection accepts
fixed codes and finite nonnegative numbers only; logs remain bounded and diagnostic
consent is still required. Guard limits, rendering policy, native sources, permissions,
timeouts, online consent, quotas and receipt verification are unchanged.

Controlled stops now send a message with the actual guard code and a distinct
fingerprint; they no longer manufacture an exception named NotRecorded. Actual
exceptions retain the filtered stack behavior. Reviewed canonical SentryReportClient
pin is E7B70758D2DB7891D92DFC7CE0E7C3743EF2253CB0D55B04900D675A76327470;
the change is confined to envelope message/exception presentation and grouping.
No new endpoint, credential, native API, telemetry collection or transport behavior.

The three Home sensor cards use equal columns and shared reading baselines. Hero,
device/capacity and supplementary readings occupy aligned rows; source tooltips,
N/A semantics, DIMM item data and GPU source selection remain real. The fragment
fixture loads actual XAML at narrow/wide widths without starting hardware. An initial
whole-Window fixture timed out on startup/close behavior; that attempt is retained
and replaced by the isolated real-XAML layout fixture, not counted as a pass.

Artifacts: artifacts/phase07-rc4-pilot-fix. Existing installed RC.4 read-only trials
on23H2 showed valid sensors and no stop during brief start/economy/standard checks.
External process reference samples omit inaccessible elevated SensorHost resources,
so they are not a complete guard-total or an overhead/compatibility qualification.
The user's app performance setting was restored to Economy and app closed normally.
No new report was sent, Windows setting changed, driver installed or guard relaxed.
RC.5 is a diagnostic/polish candidate; it is not evidence that build26300 now works.

Verification: Release build warnings0/errors0; safe suite1215/1215 passed, no skips
(only ExplicitOwnedInactivePlanRoundtrip was outside the authorized filter).
Source/manifest preflight361, locked restore and packaging regression27 passed.
The earlier full run's single failed typed CPU tooltip binding was corrected to
the existing CPU thermal/power source hint; its failed TRX is retained. No tests
were weakened, guard changed or success invented to close the second-Windows issue.

Final card/binding/support checks37/37 passed after the GPU header alignment change.
Clean source1508aa787e5f0c9fc06eb23956aceb4758d4b0bb was packaged as
artifacts/phase07-rc5-candidate-01/installer/Nexalyt-1.0.0-rc.5-win-x64-setup.exe,
59,875,503bytes, SHA256
2D142E97809AFDD172A65766A4CF23AB0BA312EF0787F89DBD05B374935C4F0D.
Actual setup verified518installed hashes and byte-preserved preferences/support
journal; sensor driver task deselected, no restart or forced termination. Installed
RC.5 opened with the new equal card layout; initial unavailable CPU/RAM thermal
readings populated after sensor startup, while Live continued beyond30s. Initial
NVIDIA readings included temperature/power; a later selected Intel LHM source
correctly retained unavailable temperature/power. These are short current-host
observations, not a fix confirmation for the second Windows. The app is left open
for the owner to inspect; no support report was sent during this check.

## Final RC.4 deliverable and normal-account qualification — 29/11/2026

Use only artifacts/phase07-rc4-final/Nexalyt-1.0.0-rc.4-win-x64-setup.exe.
SHA256 18150A4A50B9002467C6A4A12A77E26884C9B42AEE56172C85032374F010C0D9;
59,867,446bytes. Source8f73211aa01c16e27d6b368bd9434cb322a80d9a, clean product
build; UI/EXE/DLL/worker/helper1.0.0-rc.4 and file1.0.0.4, private runtime10.0.15.
Installed518manifest hashes verified; preferences/support journal unchanged through
setup, driver task deselected, no forced termination/Windows modification/restart.
Earlier RC.4 candidate01/02 are superseded, retained as evidence, not pilot inputs.

The full safe Release suite1209passed; after the inline/localization correction,
related41passed. Source361/preflight, locked restore, boundary42, packaging27 pass.
One explicit real inactive-plan mutation test remains outside this authorized run.
Actual RC.4: recording8frames exported88,474bytes and reopened8verified frames;
Live remained separate. Actual ZIP export contains only the synthetic description
manifest, no environment/events/incident/attachment. Codec/writer unchanged between
that RC.4 smoke and the final label-only revision. Economy setting retained, VI/EN
switch exercised and Vietnamese restored, Pause confirmed helper exit, Resume read
again. Final installed Home displays measured disk read/write summaries; normal
Explorer launch also read CPU/RAM/GPU and available CPU/DIMM/GPU/NVMe temperatures.
Point samples are not an overhead, endurance or hardware compatibility certification.

Exactly one additional owner-approved description-only report sent from final EXE:
NX-RC4-RECEIPT-20261129, remote accepted ID b149efd1b9274dbea5ae435d2afd81b6.
Authenticated Dashboard trace shows that exact ID and release1.0.0-rc.4. No extra
network report was sent while investigating local state; no log/image/environment
or real failure supplied. Same-launch-context close/reopen retained this receipt.

The apparent Explorer/tool discrepancy is RESOLVED as a qualification-context issue:
Codex-launched processes inherit MSIX AppData redirection. The new receipt exists in
the parent's package LocalCache/Local/Nexalyt.Preferences; normal Explorer uses the
real user AppData and retains the original3994598f16924300975fd0279fd7366a receipt.
The Windows behavior is documented at
https://learn.microsoft.com/en-us/windows/msix/desktop/desktop-to-uwp-behind-the-scenes.
No hard-coded Codex detection, data merging, ACL change, breakaway/bypass or reset was
added to the product. Don't compare the two backing stores as if a receipt vanished.

To qualify the real user store, the owner opened an isolated read-only controller
from Explorer. It saved bounded before/after snapshots outside AppData, verified
installed UI hashes, launched the normal EXE and awaited normal close. Result
artifacts/phase07-rc4-review/normal-support-roundtrip-result.json is Completed:
accepted receipt unchanged, before/after states closed, new opened12:00:05.640 and
closed12:00:53.560 local events persisted. Before/after hashes differ because of
those legitimate lifecycle entries. No extra network send or forced process exit.
This closes the earlier local retention qualification gap for the observed normal
account and tested release; it does not certify other filesystems/accounts/devices.

Pilot folder includes installer, SHA256SUMS, release notes, build info, test results
and README; no source/Git history/private snapshots. Owner now tests a second Windows11
x64 machine without developer tools before authorizing Stable. Unsigned publisher
warnings, firmware/driver-specific unsupported sensors and broad endurance/DPI/
hardware-rendering coverage remain disclosed. No Stable tag, push or publication.

## RC.4 pre-pilot hardening — 29/11/2026

Release scope remains a Windows11x64 owner pilot before Stable. No publication,
push, product tag, Windows repair/cleanup/tuning or driver upgrade in this review.
Version1.0.0-rc.4 / file1.0.0.4 is derived from Directory.Build.props in app, EXEs
and installer; bundled runtime/worker/helper/icon and the reviewed reporting endpoint
remain present. Public support remains nexalyt.support@gmail.com.

Implemented: preserve invalid/newer/conflicting support journals without erasing
receipts/quotas; reopen and byte-check committed journal writes; compact persisted
delivery history; fixed privacy-projected Live/disk failure codes. Disk missing rows
are explicit null/unavailable or invalid, measured0 stays0, and only measured rows
give a measured source quality. No new hardware reader/API or guard relaxation.
Recording dialogs have independent state and Documents defaults; touched replay
status strings are localized without rewriting historical files or native output.

The shell reference Get-Counter could read both aggregate physical disk rates on
this host. That is a different context, not proof of matching app readings or a
hardware portability qualification. Exact current EXE/installer observations and
SHA follow below when available. Earlier synthetic Dashboard event remains verified;
new fixture receipts are not claimed as real online delivery.

Actual candidate01 revealed a display defect: the reviewed, reopened8-frame recording
contains measured aggregate disk values (including0read and2417315.8712916B/s write),
and the prepared local log records both disk channels Measured, but Home's Run-based
summary stayed N/A. UiText wrapped the parent TextBlock.Text, replacing its authored
Run bindings with the initial aggregate text. Corrected by preserving inline trees and
localizing direct runs; dynamic values stay bound through VI/EN changes. No sensor,
sampling, native API, timing or guard change is needed for this defect. Candidate01
is superseded; use the final candidate named in the actual handoff below.

RC.4 code checks: focused136passed; final safe Release suite1209passed/0failed/0skipped
(one explicit real inactive Power Plan mutation test is outside this run). Locked
restore, source361/preflight, tooling/native-boundary42 and packaging27 pass. Initial
compile/test failures and corrected evidence remain in artifacts/phase07-rc4-review;
no failed test was removed, no native source pin or timeout was relaxed.

## RC.3 support and cross-machine review — 29/11/2026

Public contact is nexalyt.support@gmail.com throughout About, Support, installer and
redistribution/license notices. Product version advances to1.0.0-rc.3 / file1.0.0.3;
never replace an existing rc.1/rc.2 installer with different bytes under the same name.
Older candidates and results below remain historical, not current release approval.

An eligible nonfatal incident opens the existing reviewed-report UI with its category,
safe exception type/HResult/own method symbols, failure-time source-state snapshot and
an in-memory filtered Nexalyt-error.log already attached. One explicit Send action;
no picker or description required. Details, edit, ZIP, Later and Don't send remain.
Fatal errors are retained and invited on next launch; the app never resumes an unsafe
fatal path. Notifications wait while inactive/minimized/benchmarking/maintenance/recording;
three different invitations per launch maximum, deduplicated locally. There is no
automatic upload, raw exception message, dump, screenshot, device/process inventory,
account path or API key. Current environment metadata is distinguished from the frozen
failure log. Existing20s transport, five-attempt/day quota, durable reservation and
matching remote-receipt requirement remain. No SDK tracing/profiling or new backend.

One previously installed synthetic report is independently visible in the Dashboard
(3994598f16924300975fd0279fd7366a, one120-byte owned attachment); transport is unchanged.
This revision does not send another report merely to exercise cosmetic states. Earlier
normal-launch local receipt-retention qualification gap remains explicitly carried.

Sensor corrections: independent portable NVIDIA sources remain selectable even when
one NVML device exists; no vendor/name/ordinal join. Missing, invalid and unverified
power readings have distinct fixed reasons. Acer/HM770-only placeholder rows no longer
appear without their qualified legacy source. Generic missing board rows yield to real
same-group readings. Default hardware discovery remains the isolated multi-vendor source;
the model-specific Intel/Acer trial helpers are not activated by ordinary product launch.
No new native import, dependency, driver install, topology expansion or relaxed guard.

Upstream review: [CapFrameX sensor lifecycle](https://github.com/CXWorld/CapFrameX/blob/master/source/CapFrameX.Sensor/SensorService.cs),
[LHM0.9.6 AMD GPU channels](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/v0.9.6/LibreHardwareMonitorLib/Hardware/Gpu/AmdGpu.cs),
[AMD CPU channels](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/v0.9.6/LibreHardwareMonitorLib/Hardware/Cpu/Amd17Cpu.cs),
[HWiNFO coverage](https://www.hwinfo.com/about-software/) and
[HWMonitor coverage](https://www.cpuid.com/softwares/hwmonitor.html).
These inform discovery/update/identity and capability semantics; proprietary programs
are not bundled/copied and no new upstream code is imported. Physical multi-vendor
coverage, motherboard/EC/SMBus/DIMM availability and calibration require another PC.
Some channels legitimately remain unavailable, especially without the consented sensor
component/UAC, vendor support or a verified power reference. No universal-sensor claim.

Release sequence agreed with the owner:
1. Finish this signed-hash/catalogued unsigned RC and its local smoke check.
2. Owner installs the exact RC on another Windows11 x64 PC without development tools;
   inspect Live/sensors, Gaming, Diagnostics, Maintenance/Optimization previews, Settings,
   recording, consented reporting and normal close/uninstall. No destructive test needed.
3. Fix observed defects only; record resource use and unsupported/missing channels.
4. After owner acceptance, change all product/file/installer versions to1.0.0 and build
   a **new** Stable installer; recheck those exact bytes.
5. Only after explicit approval, release v1.0.0 with installer, SHA256SUMS and notes to
   Diablo-Loc/Nexalyt-Releases, not marked prerelease. Never push source there.
6. Download publicly published bytes, verify hashes and confirm official stable lookup.
No product tag, push, repository visibility change or publication is authorized here.

Local safe regression suite:1205passed,0failed,0skipped. The one existing explicit
inactive Power Plan roundtrip is outside this run because it needs a separately owned
plan/system-change scope; it is not deleted or reported as passed. Initial review's
9failures/1inconclusive are retained in initial-full-review.trx; fixes preserve tests
while making localized selectors and exact fixture allocation match current behavior.
The220-read worker case now drains its bounded test stderr and confirms normal exit;
production deadlines/worker code remain unchanged. Source preflight361files and27
packaging regressions pass. This is code/fixture coverage, not a second physical PC,
new sensor-driver install, induced fatal crash or another real online submission.

## Portable coverage hardening installed — 29/11/2026

Latest owner-review installer: artifacts/phase07-sensor-coverage-candidate-02/installer/Nexalyt-1.0.0-rc.2-win-x64-setup.exe.
Sourcebdf4eaa064b8c98429474fe533841480bff066d5, unsigned,59,845,251bytes,
SHA256 E1957EF18C5BD747219D2D24C8A02373FB16A6721369BA20EC404E63A785E1BB.
This supersedes earlier local sensor candidates. Both actual installers verify518
installed payload hashes and preserved account preferences; sensor-driver task was
explicitly deselected. No driver update, Windows configuration change or restart.

Reuses pinned LHM0.9.6 without source modifications/new production imports. Independent
group startup, empty Starting progress with30second total discovery bound, per-device
raw quota, sibling fault isolation and exact hashing of long interface identifiers
repair concrete portability issues. Existing signed-library/canonical deployment,
same-user peer authentication,8second packet/4second display freshness, resource and
owned-process retirement guards remain. See ADR0016 for boundaries and primary sources.
Source6758461 covers discovery/identity; actual inspection found Intel D3D engine and
shared-memory channel names were not projected, corrected inbdf4eaa. Standalone LHM
GPU choices never borrow readings from another source/adapter or enter game evidence
by name/index; original NVIDIA source remains preferred. UI layout/capture unchanged.

Actual installed EXE on this Intel13500HX/RTX4060 Windows11 laptop read CPU package
58°C/17.7W/4.679GHz, DIMM source labels0/2 at52.3/52°C, NVIDIA52°C/20.9W and NVMe46.85°C
at observed instants. These are source-reported samples, not calibrated accuracy or
performance proof. Intel standalone source now shows3.2% highest D3D engine load,
600MHz and0.4/15.9GiB shared usage/maximum. Intel temperature/power remain N/A; no
other GPU temperature is substituted. DIMM labels are not verified physical slots.
Final Pause clears current readings and both helpers exit; Resume starts fresh
readings. Normal Close of the prior candidate left0related processes. Final candidate
was left for the owner after manual input; no repeated final Close is claimed.

Real reviewed support preview7b0d47c175ac4feeaae3976925d9fe3c records193numeric readings,
Elevated=true, Partial, Memory=ReadingsAvailable, GpuTemperature=Measured and no failed
startup groups. Partial remains honest because some channels lack valid readings/
references. Latest ZIP save was not completed: the automation could not reliably
address the native save dialog, then reported manual user input and yielded control.
No latest export or email receipt is claimed. Earlier actual ZIP export remains
separate evidence; export backend/privacy regressions pass and no automatic send was
added. No private paths, device IDs or raw errors are included in the new fixed group
metadata. User-selected images still require personal review.

Release builds with0warnings/errors; final related suite84pass/0failed/0skip. Earlier
41/83-case runs overlap and are not added as unique tests. In-memory IHardware/ISensor
fixtures exercise actual traversal and group failure continuation without native
hardware access. Doctor/repository/current357-file source preflight/diff checks pass.
The command verify-source-archive with its default historical Phase00 ZIP predictably
failed entry-count comparison against today's source; the old ZIP was preserved and
no claim of verifying it or all repository gates is made. Previously recorded broad
formatter debt remains; unrelated formatting was not changed.

Original Intel image, install logs/receipts, TRX and actual-final-result.json are in
artifacts/phase07-sensor-coverage-20261129. Current support is still a one-machine
qualified Windows11x64 pilot. Physical AMD/other boards/SLI/PCI-domain mapping, fresh
driver installation, driver-denial/blocked firmware, sleep/resume and long duration
remain unverified. Windows disk I/O, some fan/voltage/iGPU/DRAM channels remain N/A;
unavailable does not mean unsupported or zero. Upstream per-channel caching prevents
independent acquisition-time proof for every channel. No universal-hardware guarantee.
Install the complete setup on another machine; copying only ui omits protected helper
and runtime components. For a remaining gap, review/export a support ZIP and attach
Hardware Monitor screenshots manually. No product tag, remote, push or public release.

## GPU/RAM follow-up — 29/11/2026

Latest local installer: artifacts/phase07-gpu-ram-candidate-05/installer/Nexalyt-1.0.0-rc.2-win-x64-setup.exe,
source7a3b601, SHA256 AD6CDB9AB823F1E89A1DFAE8680387A1C90A504FC75DF3B56243696B9EDBE2E4.
All518 installed hashes and preserved preferences verified; sensor-driver task deselected,
no driver installation/update or restart. This supersedes the earlier sensor candidates
for local owner review, not a public-release approval.

Actual Home now displays CPU package temperature/power/core clock, NVIDIA temperature
50–54°C in the observed samples and two RAM-module temperatures around55–57°C. The GPU
fix preserves its verified PCI/LUID through the shared counter contract instead of joining
the independent LHM GPU by name. Public NVAPI uses signed per-machine admitted bytes;
undocumented private thermal layouts stay inside their prior qualified scope. RAM uses
existing LHM/SMBus discovery and only the real DIMM channel0, not SPD thresholds.
Gaming's verified-adapter projection reuses NVAPI core temperature. No PresentMon or
capture change, new benchmark or hardware-control operation.

An extra LHM GPU wattage peak590W lacked board-limit evidence. That optional wattage
is now withheld with a reason; the original checked NVML power source stays available.
Unused library history is cleared; Nexalyt's existing bounded statistics/chart are reused.
Pause retires both helpers and clears current CPU/GPU/RAM values. Resume obtains fresh
GPU and two-module RAM readings again. Screenshot: artifacts/phase07-gpu-ram-20261129/candidate05-home.jpg.
Relevant suite165 passed/0 skipped;28 native/Overview tests pass after the added regression
(overlapping suites). Previous failures and intermediate candidates remain in that root.

Limits remain explicit: actual testing is one Intel/NVIDIA laptop, not physical AMD,
multiple GPUs, all motherboard/SPD layouts or independent calibrated accuracy. Some
firmware/driver channels, iGPU temperature, fan/voltage or Windows disk-I/O counters can
still be unavailable; this work does not force-read protected controllers or declare those
components unsupported merely from N/A. Source-level caching/error reporting remains
dependent on the upstream library; a fresh helper packet is not independent proof of
every upstream channel's acquisition time. Existing source freshness/identity/resource
guards remain, with no widened thresholds. Driver preparation on a fresh machine, other
hardware, sleep/resume/endurance and formatter debt still need their recorded qualification.
No tag/push/publication or automatic report transmission.

## Distribution hold — 29/11/2026

The owner reports absent sensor coverage on another computer and missing app icon.
rc.1 is withdrawn from release consideration: laboratory-specific GPU DLL hashes
and omitted advanced sensor prerequisites make the earlier basic-mode Live evidence
insufficient. Preserve its historical receipts; do not publish it as a complete RC.
The rc.2 correction is described in [ADR0016](adr/0016-portable-product-sensors.md).
Actual full installed sensor/permissions/cleanup/report checks must be recorded before
new readiness language. Broad multi-machine support is not established by fixtures.

### rc.2 installed correction — 29/11/2026

Source8396470/candidate05 installs all518 verified payload files and preserves account
preferences; driver task was explicitly deselected and no restart was requested.
The ordinary EXE automatically started the isolated helper. Actual support export
records176 non-null sensor readings, Elevated=true and Partial, with basic Live active.
Home displayed CPU70°C/31.8W in an observed sample; these are changing source readings,
not temperature accuracy certification. The earlier duplicate-ID rejection is fixed
without relaxing the receiver. Pause removed current sensor values and both collector
and sensor helper exited; no process-name kill was used. Original failed candidates,
the transient diagnostic UI delta and installer rollback remain evidence, not passes.

The actual report0753cb82e6fc4aa9b769fa7fc87e2e4b was exported and verified as ZIP;
metadata contains source states rather than raw paths/accounts/keys. Windows accepted
the mailto request and displayed its app chooser. There is no configured email client
or actual delivery receipt: users must choose their mail app, attach the ZIP and send.
No email was sent by this trial. Artifact root: artifacts/phase07-portable-sensors-20261128.

Follow-up fixes label Partial explicitly, include Intel hybrid P-Core/E-Core clock
names and clear a prior sensor error when a new valid frame arrives.33 affected tests
pass,0 skipped after the original79-test sensor/Diagnostics suite. These follow-ups
are included in source01287c2/candidate06. Its installed518-file catalog and preferences
verify; actual Home shows hybrid core clock, CPU temperature and package power, and
Hardware Monitor labels Partial. Normal Close removes UI and both helpers. No driver
task or Windows restart was run. Original EXE Home image and extracted native icon are
in the artifact root. Setup SHA256:
86A0576E80712EB1E232EA88A430B40E568A39B46DAC9DA3797F2A7E005ADCD2.

Doctor/repository checks and focused tests pass. The repository-wide formatting check
does not pass: it reports whitespace/import/newline issues across older modules and
new sensor files. No automatic broad reformat or source-pin bypass was performed.
This style debt is separate from the successful warning-free Release/package builds;
do not describe all automated gates as passing.

Remaining qualification: another physical computer with its own Windows/vendor driver,
fresh consented PawnIO installation, UAC-decline behavior on a configuration that actually
prompts, motherboard/SPD/fan coverage, long runs and suspend/resume. Some selected-GPU
temperatures and module-RAM temperatures remain unavailable here. External-library GPU
rows stay separate unless adapter identity is proven; no name/index matching fills N/A.
No all-hardware or calibrated-sensor-accuracy claim, driver-security bypass, email receipt,
signing or release approval is implied. Candidate06 is an unsigned owner-review/pilot
installer, not permission to publish.

Phase06 accepted at9a172c0; closure3b4f348 tagged phase06-product-experience-v1-conditional-complete. Phase07 is active, no product release tag or public upload.

## Distribution

Windows11 x64, pinned private Microsoft runtime10.0.15. Run the setup EXE, grant Windows installer consent, then launch the normal shortcut as a standard user. The disclosed optional sensor component prepares official PawnIO; ordinary app launch automatically requests elevation only for its isolated read-only sensor helper. Declining leaves basic monitoring available. Upgrade by running newer setup after closing the app. Inno keeps the stable application identity; uninstall removes only installed files, retains all account-local data, exports and the shared sensor driver. No broad purge, force-stop, reboot or system optimization is performed. Downgrade is blocked. Existing experimental hardware renderer remains unqualified; normal software rendering and Economy presentation are retained.

## Build and publish later

1. Change product Version/FileVersion/InformationalVersion together in Directory.Build.props; update release notes. Keep phase tags separate.
2. Build/test and commit reviewed source. Keep the Git tree clean. Run scripts/package-release.ps1 -OutputDirectory artifacts/release-UNIQUE -GamingSourceDirectory PATH-TO-REVIEWED-GAMING-PAYLOAD -PawnIOInstaller PATH-TO-OFFICIAL-2.2.0-INSTALLER. The script publishes app/worker/sensor apphosts with AppRelative runtime search, verifies complete helper catalogs, bundles the selected Microsoft runtime, reviewed Gaming helper, unchanged official signed PawnIO installer and notices, and compiles Inno Setup. Source and credentials are excluded. Toolchain/runtime/build inputs must be obtained explicitly; the script does not install them. Windows/NVIDIA system DLLs are verified on the target computer, never copied or pinned to the developer machine.
3. Verify the resulting setup, package-manifest and SHA256SUMS; keep the old installer for recovery. A successful setup is not proof of every Windows servicing/driver feature.
4. Only with owner approval, create a release in https://github.com/Diablo-Loc/Nexalyt-Releases using a product tag such as v1.0.0. Upload ONLY setup EXE, SHA256SUMS and release notes. Do not add that repository as a remote to this source checkout, push this history, or upload source archives, artifacts folders, logs, credentials or user recordings. RC tags use v1.0.0-rc.1 and must be marked prerelease.
5. The v1 in-app check queries only the latest stable product release; drafts, phase tags, malformed responses and foreign pages are rejected. It never downloads/executes installers. RC discovery is manual on the official releases page. Upgrade uses the official setup after closing all app tasks. No guaranteed automatic rollback or email-receipt service is claimed.

## Support

About shows developer Nguyễn Đăk Lộc and nexalyt.support@gmail.com. Support reuses the Phase06
reviewed/redacted package and ZIP export. The current consented Sentry connection is
described below; earlier email-only validation remains historical evidence. No report
is uploaded automatically. Users need Nexalyt and Internet, not an email client or
Sentry account. Images remain user-selected originals and need privacy review.

## Validation

Build/installed-trial evidence is recorded after the actual run under artifacts/phase07-release-20261128. Initial restricted-context DPAPI failure is retained; normal-context focused Release suite170 passed/0failed/0skipped. A local owned installer identity is used for install/upgrade/uninstall trials, leaving the main deployment and real user data unchanged. Public service availability and email delivery require an actual published release/user send; local fixtures are not external-service proof.

## Current limits

Unsigned RC and owner release review pending. No universal hardware/DPI/accessibility/endurance guarantee; Windows23H2 compatibility evidence is not vendor-supported OS qualification. Optional Intel/DIMM driver/module prerequisites are not redistributed or installed, and unavailable sensors remain N/A. No measured performance increase is promised. Broad installation on clean supported Windows, long-game and other-machine tests remain external qualification; no artificial faults or destructive maintenance are used to pass tests.

References: [Microsoft deployment](https://learn.microsoft.com/en-us/dotnet/core/deploying/), [AppRelative host configuration](https://learn.microsoft.com/en-us/dotnet/core/project-sdk/msbuild-props#apphostdotnetsearch), [Inno running-app checks](https://jrsoftware.org/ishelp/topic_setup_appmutex.htm), [GitHub releases](https://docs.github.com/en/repositories/releasing-projects-on-github/about-releases).

## Actual RC qualification — 28/11/2026

- Owned Inno identity, separate Program Files target: baseline0.2.0.2 fresh installation, upgrade to1.0.0.1, all501 payload file hashes matched; unknown fixture file and existing account preferences preserved. Downgrade rejected (exit7). Actual uninstall removed UI/worker; fresh candidate installation after removal again matched501 files; final uninstall removed its private runtime and retained the unknown control. Original primary14-file Nexalyt deployment remained byte-identical during these trials. No process was force-terminated, no Windows servicing/cleanup/tweaks or driver install was run.
- Active-UI gate: rebuilt setup with suppressible busy notification rejected actual running-app mutex (exit1), all501 hashes unchanged and Live uninterrupted. This avoids unattended scripted MsgBox blocking while retaining the normal-user explanation.
- The noncanonical trial root initially failed the unchanged deployment trust check because it inherited a TrustedInstaller writer which is admitted only at the canonical product location. Only that newly created fixture root was tightened; original Windows/main/user-data ACLs were unchanged. First ACL conversion retained the writer and is not successful qualification; the corrected SDDL-specific fixture receipt verifies its removal and all payload hashes unchanged. No production path/ACL guard was relaxed.
- Actual ordinary Explorer launch then reached Live with CPU/RAM/GPU/process/chart and honest thermal/power N/A. Both UI and worker hostfxr/coreclr modules came from the installed private10.0.15 runtime. An18.07-second interval observed UI0.156% + worker0.0476% of20 logical processors, end private91.13+32.40MiB. This is short-run observation, not app-off overhead or low-end/endurance proof. Live remained active through About/support/update review; Pause then normal Close left no UI or worker process.
- Installed About showed1.0.0-rc.1, free features, developer/email, purpose/limits and actual release controls. Manual update lookup returned the honest no-official-release-available state (no stable release is published), not an up-to-date claim. No download/installation was initiated by the check.
- Actual support ZIP exported/verified with local ReportId and Version1.0.0-rc.1, one report.json, no optional environment/events/attachments. Opening email reached Windows' mailto app picker; it was dismissed without choosing/changing defaults or sending mail. Email delivery is not qualified or falsely acknowledged. ZIP and original About screenshot are in artifacts/phase07-release-20261128.
- Independent JavaScript arithmetic on3000 original frames from the verified existing Honkai archive matched production FPS60.3598089255,1%Low43.4380460524,P9921.2251ms and summed intervals49.7019466s; selected1500-frame range likewise matched FPS60.3595038608,1%Low43.1000671499,P9921.3222ms,24.8510989s. Range selection uses original sample times12.5497861–37.3826334s; interval-sum duration is not mislabeled wall-clock span. Scope is exact retained frames/range, not full long-stream histogram accuracy, a new live capture or a performance improvement claim.

## Final local delivery and shell branding

The final owner clarification is implemented at source0ca756128b3b9cdb2aa7b8e588d97116065bf7ba: original header logo/name size retained and vertically centered, only the top System Performance Suite descriptor removed; no top version badge. Original footer identity, actual1.0.0-rc.1 and descriptor restored. No backend or task behavior changed.

Final owner-review installer: artifacts/phase07-rc1-review/installer/Nexalyt-1.0.0-rc.1-win-x64-setup.exe. SHA256 A0FFD2FA9B1B73DEB5B45C0975DEA334CD0607D49EE04C23F9F6DD25CBC7E6C4. This supersedes earlier candidate/final/delivery/ready package folders. The manifest records clean source,501 payload files and private10.0.15 runtime. RELEASE-NOTES.md, SHA256SUMS.txt and RELEASE-RECEIPT.json accompany the package.

The exact final installer updated the canonical installed Nexalyt through ordinary safe setup:501 hashes verified, account preference hash preserved, no reboot. Explorer shortcut launched the actual installed EXE with the existing read-only basic/software-render profile; header/footer visually confirmed, Live CPU/RAM/GPU/process/chart active and unavailable thermal/power values stayed N/A. Original screenshot final-approved-branding.jpg and review-product-install-result.json are retained under artifacts/phase07-release-20261128. Final related version/branding suite122 passed,0failed,0skipped; earlier functional suite170 passed is a separate overlapping selection, not292 unique tests. Cosmetic clarification was subsequently built/published cleanly and inspected on EXE; no repetitive broad tests or destructive trials.

Local RC is ready for owner installer/UI review and a clean supported-Windows11 pilot within the limits above. No official/public release, upload, product tag, source remote or push was performed. Phase01–06 tags are preserved. Updating runtime and releasing later remains an explicit owner-controlled setup publication, not a background self-updater.

## Consented Sentry reporting — 29/11/2026

The owner supplied the public DSN for project `dotnet-wpf` (project4512512712638544,
EU ingestion) in organization `nexalyt-j1`. Distribution.json contains that public
routing key, never an administrator/auth token. No source is sent. Project/organization
names may change independently of the numeric project ID.

### User experience and privacy

The compact support composer uses the existing page with three exclusive states:
compose, review, result. No duplicate editor/preview or raw JSON wall. The header and
footer remain fixed; only the body scrolls. Technical preview uses readable labels
and the exact frozen technical values under a collapsed section. Provider branding
is internal; the user sees Report sent, failure/unknown reasons, and a copyable receipt.
Uncertain delivery is still never mislabeled success or definitive rejection. On
acceptance, the form and obsolete consent prompt disappear. New report resets the
draft; ZIP export keeps a local copy. A saved incident can be unlinked without losing
the user's description. Vietnamese/English strings follow the app language.

The optional attachment picker now prepares and preselects a minimal Nexalyt log in
the account-local preferences/SupportLogs directory. It reuses the reviewed technical
projection, excludes user descriptions/exception messages/credentials/paths, and does
not upload anything. Users may open that file or browse to an image/other log. One
snapshot is reused per draft; immutable CreateNew files, a writer lease and redirected
path checks protect existing files. Bounded32 logs/512KiB; never auto-delete user files.
If preparation fails or reaches its bound, description-only sending, technical metadata
and ZIP remain usable. No second collector/logging engine or automatic screenshot.
The owner retained separate channels: Nexalyt-Releases for public installers; Nexalyt
is the intended source repository, recommended Private. No remote/push/visibility change.

- Report manually from Support: choose problem or feedback, describe, optionally
  attach images/UTF-8 logs, review the exact package, then explicitly Send. Editing
  invalidates the preview and disables Send. ZIP export remains available without
  Internet or email software. The old mail-launch action is replaced by direct Send.
- Fatal managed UI/AppDomain errors and selected recoverable product failures record
  a minimal incident in the existing account-local support session file. Native fatal
  termination, power loss or termination without a managed handler may leave only an
  interrupted-session marker: this is not mislabeled as a proven app crash.
- A small Review / Later / Don't send invitation is shown only when the window is
  active and no recording, maintenance or benchmark is active. At most one invitation
  per app window; Later delays one day; refusal is persisted. Nothing is sent by this
  dialog. A crash does not continue execution in an unsafe state or send on exit.
- No automatic screenshots, dumps, process list, serials, username, source paths,
  exception messages, API keys or command arguments. Optional technical data consists
  of version, language/profile, Windows/runtime/architecture, fixed source-state codes,
  up to32 fixed local event codes, and an incident type/HResult/up to6 in-app method
  symbols. The metadata checkbox controls its inclusion. Original error text stays out.
- Text credentials and Windows paths are filtered by the existing projection. This is
  not a universal DLP guarantee: users must inspect descriptions, logs and selected
  original images (including any image metadata). Nothing scans unrelated files.
- The provider necessarily sees the connection IP. No IP/user identity is explicitly
  inserted in the envelope. The owner should review Sentry project data scrubbing,
  retention and IP storage preferences. No settings are changed silently by Nexalyt.

### Transport, receipts and limits

Sentry .NET WPF7.1.0 supports a custom native feedback UI, anonymous feedback and
attachments. Inspection of its CaptureFeedback/CaptureEvent implementation shows
that its returned ID indicates a queued envelope, not remote acknowledgement.
Nexalyt therefore uses a small original implementation of Sentry's documented envelope
protocol with the existing reviewed package, without initializing the SDK or adding
its native/integration dependencies. This preserves precise consent and receipt
semantics; no upstream implementation was copied. The protocol is reviewed and tested
locally. Maintain it against future provider changes.

One `event` for a problem OR one `feedback` item for a suggestion, with selected
attachments in that same envelope and explicit UTF-8 byte lengths. No continuous
tracing/profiling/replay, auto breadcrumbs, cookies, account credentials, hidden queue
or automatic retry. Only the validated official HTTPS EU DSN endpoint is used, with
normal certificate validation and no redirects. Same global quota applies to both kinds.

Send reserves an account-local receipt slot durably before network access. At most
one in-flight request, five attempts per rolling24h, minimum60seconds between attempts,
20second total deadline, bounded16MiB request/4KiB response. Honor applicable Sentry
rate limits/Retry-After. Limits and dedup receipts survive restart in the existing
support-session marker (schema2 reads schema1). Same reviewed content reuses its event
ID; accepted content is not sent again. Timeout/cancel/offline/unknown results never
claim acceptance. Explicit manual retries use the same ID, but ultimate remote
deduplication is provider-controlled. Manual draft attachments are retained in memory
while the page exists; export ZIP before closing if a durable copy is needed.

Only a successful HTTP response containing the exact remote matching nonempty ID is
reported as Sentry acceptance. A locally generated ID, queue completion, empty200,
wrong ID, quota header or uncertain response cannot produce success. Acceptance is
not a promise that every attachment passed provider filters or that a developer read
the report. Ingestion can accept before downstream filtering; Dashboard verification
of the owned live trial is recorded separately. Unknown delivery is never auto-retried.

Free-tier limits, connectivity, provider filters/retention and unsupported hard crashes
remain real limits. No claim to capture every possible Windows/app failure. Logs are
bounded (8 incident groups,32 receipts,64KiB marker); same-account compromise is outside
the storage trust boundary. No file dump or unbounded background instrumentation.

References: [WPF feedback](https://docs.sentry.io/platforms/dotnet/guides/wpf/user-feedback/),
[SDK7.1.0 queue semantics](https://github.com/getsentry/sentry-dotnet/blob/7.1.0/src/Sentry/SentryClient.cs),
[envelopes](https://develop.sentry.dev/sdk/foundations/envelopes/),
[feedback and same-envelope attachments](https://develop.sentry.dev/sdk/telemetry/feedbacks/),
[free-plan quotas](https://sentry.io/pricing/).

### Actual owned report — 29/11/2026

Installed sourceeef412b89d69ad787ae1ef043b9663e8d58bb557 through its full setup:
518 payload hashes verified, preferences preserved, sensor-driver task deselected,
no Windows configuration change or restart. Live and existing CPU/DIMM/NVIDIA sensor
readings were observed after startup. A transient second window was closed normally.

Exactly one explicitly reviewed report was sent from the installed EXE. Synthetic
description NX-SENTRY-20261129-01 and a120-byte owned log only; Environment, Events
and Incident were null, no real machine inventory, user file or image attached.
Remote acknowledgement matched3994598f16924300975fd0279fd7366a. The authenticated
Dashboard showed DOTNET-WPF-1, one event, the same full event ID and exact synthetic
description in reviewed_report, release1.0.0-rc.2, originmanual, kindproblem, and
attachment-01.log120.0B. [Owned Dashboard issue](https://nexalyt-j1.sentry.io/issues/164450618/?project=4512512712638544).
No sample event, second live report or email/notification send was used.

The provider added approximate IP-derived geography despite the client not specifying
a user/IP field. The connection-IP disclosure is retained. Owner-controlled project
IP/geolocation/scrubbing/retention settings should be reviewed before public release;
they were not changed automatically. No tracing integration was enabled by the app;
the service may generate its own event trace context.

Durable quota/dedup/reopen is fixture-qualified. Initial shell readback of the expected
account marker exposed an older schema1 file. The later canonical profile contains
schema2 and preserves opened/closed/opened state across the latest update, but the
earlier trial's delivery entry was not recovered there. Normal-launch receipt retention
therefore remains an explicit qualification gap; remote receipt and Dashboard evidence
are independent and verified. No storage guard, account permission or ACL was relaxed. Current GUI
ZIP export was not completed after manual user input; owned ZIP integrity fixtures and
earlier actual export evidence remain separate. User Feedback envelopes/images and
crash/reopen paths are fixture/protocol-qualified, not additional live submissions or
a deliberately induced product crash. Final user-requested UI revision is qualified
separately from this earlier transport trial. No push/tag/public release.

### Final requested support UX — installed candidate04

Source6a616b1be171a17a672485b0ddadc0986981c07e,43 focused Release tests passed with
no skips; build warnings0/errors0 and361-file repository/source preflight passed.
WPF fixtures cover review invalidation, small-window action visibility, exclusive
success/unknown/error states, no success for an empty receipt, new-draft reset and
bounded local log preparation. Transport fixtures remain separate from live evidence.

On actual candidate03, a single compact form fit the existing small app window without
the prior duplicate preview/editor/JSON or large send card. The file picker opened
preferences/SupportLogs and preselected a generated1082-byte Nexalyt log; selecting it
immediately showed filtered technical text. It was removed from the draft and never
sent. This is a local generated snapshot, not a fabricated Windows error or crash.
The final candidate04 only clarifies that the metadata checkbox controls additional
technical data: selected files may themselves contain diagnostics. No misleading
claim that attachments contain no environment data when that checkbox is off.

Final setup artifacts/phase07-sentry-candidate-04/installer/Nexalyt-1.0.0-rc.2-win-x64-setup.exe,
SHA256 FCD78663432C47E548D651A35E4AADE3E3404D766FF72B64873E43724ECE0C96,
59,868,770bytes. Full518-file installation verified; product preferences and the
support journal remained byte-identical through setup. Driver task deselected, no
Windows configuration change, restart or forced process termination. App reopened.
The owner was using an unrelated window, so further input/ZIP export was not attempted.
No additional online report was sent to exercise cosmetic states or consume quota.
