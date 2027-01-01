# Nexalyt — current progress

## 1.0.9 Windows x64 release build

The stable build is 1.0.9.99 from 6329acb. The release package contains 543
verified entries. The local ReleaseReview passed 2,116 regular tests, 3
recovery scale cases and 27 packaging checks. The signed update ticket binds
the installer, manifest, version and length. Setup has no Authenticode signature.
See [the release](https://github.com/Diablo-Loc/Nexalyt-Releases/releases/tag/v1.0.9)
for the download and upgrade instructions.

## 1.0.9 source verification after the private trial

The changes after rc.2 retain independent checks across servicing conflicts
and isolate Services advisor failures. The focused Release suite passed 289
cases, including localized status, restart handoff, exact consent, quota,
cancellation, stale inventory, invalid replies and in-memory WPF layouts. The installed rc.2
and the source build were compared through an offline HTTP handler using
520 synthetic records. See [scope and evidence](docs/plans/maintenance-in-app-20261203.md).
The final local ReleaseReview passed 2,116 regular tests, 3 recovery scale
tests and 27 packaging regression checks. The real power plan mutation was
excluded. This check preceded stable packaging and used the installed rc.2 as a reference.

## 1.0.9 private maintenance and service advisor trial

On one Windows 11 x64 installation, the in-place rc.1 upgrade matched all 543
payload entries. One user-started refresh completed its six fixed tools. Both
integrity checks passed, component cleanup was unnecessary and WSReset opened
Store. The cleanup record distinguishes access failures from exclusions.
The initial settings were restored byte for byte. No reboot or public release.

rc.2 changes how the results are explained and how the service advisor handles
unavailable responses. The Windows command paths are unchanged from rc.1.
The rc.2 view model reopened the real receipt, retained the Store check and
reported the three access exclusions. An offline replay of quota exhaustion
after 15 of 44 batches retained 180 reviewed rows and resumed the remaining
340 only with consent. See [maintenance evidence](docs/plans/maintenance-in-app-20261203.md)
for the live scope, offline replay and outstanding checks.

## Product stability · local rc.28

Installed rc.27 on one Windows x64 machine. Three launches closed normally. Real S3 sleep (29.27 s) retired both collectors and active Live resumed with fresh collectors. Pause, resume and close also retired their children. The second launch lost the optional board source. On the third launch PCH and the external sensor were both measured. The initial source error was not captured. The desktop could disable further attempts for the whole process after one error. rc.28 scopes a failed read to the current Hardware Monitor visit, retaining the exit, cooldown, identity and resource checks. No new source or privilege.

## Product stability · local rc.27 (before installation)

Ordinary Live reduces work before a bounded hardware-aware stop. A clean wake can start a fresh guarded session for previously running Live. Paused Live stays paused. A confirmed read timeout allows manual recovery in the same window. Unknown exits, integrity failures and unconfirmed cleanup do not qualify. Startup guidance, support journal lease conflicts, crash prompts, broker lifetime and optional libraries are separated from basic monitoring. Game setup observes Stop while connecting. Diagnostic startup has additional time for cold launch. Measurements, privileged commands and cleanup still require their original checks.

ReleaseReview passed 2,073 ordinary and 3 scale recovery tests, 27 packaging cases and website checks. No real power plan mutation. Two short rc.26 resource traces replayed at six logical CPU counts and five RAM inputs completed all 60 combinations. The old policy stopped the two traces at 6.13 s and 20.30 s when normalized to two threads. These are policy simulations only. No physical sleep, elevated launch, hardware qualification, Windows maintenance or installation on rc.27. Verify real wake, sustained workload on small systems, mixed GPU drivers, consent expiry, journal writes on the previously affected account and USB DAC playback separately. No publication.

## Hardware Monitor · local rc.26

Reuse launch consent for verified sensors. The approved Acer preview reads only with Live and the visible monitor, at most every ten seconds. The two local companions remain outside distribution. Other machines retain ordinary sensors. The UI clears readings on stop, including a simulated power transition that left stale rows on rc.25. No public release or driver update.

Build 16dc08a passed ReleaseReview (2,064 normal + 3 recovery tests, 27 packaging cases). The real power plan mutation is excluded by design. The local setup matched 532 payload files plus manifest. Both separately held PCH files retained their expected hashes. On the supported Acer the owner confirmed a single launch prompt, both temperatures and changing timestamps. Across 25 samples over 24.35 s the five processes averaged 0.257% machine CPU and 237.30 MiB private bytes combined, including 0.03% and 17.17 MiB for the board reader. Returning to Overview retired that process. The same four remaining processes averaged 0.192% and 237.02 MiB over 12.21 s, Live remained active. Short windows only. Absent consent and cancellation are fixture-tested. A real declined or expired session, long duration, USB DAC playback and other machines remain unqualified.

## Hardware Monitor · private rc.25

The owner approved the two previously qualified Acer files for local use only.
The normal RC launch offers a manual reading on matching Compass_RTX hardware
with both companions installed. The original snapshot boundary still validates
the host, model, firmware, driver, PCI device and samples. It never runs on launch.
Readings are timestamped, expire within five minutes and clear on Live stop.
Firmware System, PCH, Acer external channel 2 and ACPI are distinct.
The two private files are outside the installer and are not licensed for release
by this change. No new driver, import or firmware command. The App.xaml.cs pin
change covers only the RC availability guard.

The optional first process scan waits during sensor discovery, up to sample
12, except during game capture. Automatic Live remains the default and can
be disabled for the next launch in General. Focused Release checks passed
336/336 plus 27 packaging regressions. Real readings and the USB DAC playback
symptom require separate observation. No audio recording or Windows change.

## Hardware Monitor · private rc.24

Device headers retain their icons. Nested headers and sensor values omit
decorative icons. Compact places board readings after CPU and keeps distinct
firmware zones, LPC, board, battery, CCD and GPU temperature channels. Real
earlier Windows samples include ACPI _TZ.TZ01, which has no proven mapping
to System or PCH. No change to acquisition, permissions or the disabled Acer
snapshot. Release tests passed 333/333 plus 27 packaging checks.

## Hardware Monitor · rc.22 review and private rc.23

rc.22 installed and verified (532 entries plus manifest). Operator confirmed
smooth group toggles, scrolling, switching tabs, compact reset and uninterrupted
Live. Seconds 16–61, four processes on 20 logical CPUs, mean CPU 0.33% and
peak private memory 249.3 MiB. This is a short observation, not frame timing.
rc.23 removes per-reading expansion and the duplicate plot after operator
review. Section expansion, inline statistics and pinning stay available.

## Hardware Monitor · after private rc.21

Compact now expands per device and returns to primary rows, including pins.
Release HardwareMonitorTests covered 320/720/1100 px, independent expansion,
search, reset and a 160-core fixture during updates. Reviewed WPF renders with
supplied samples. Installed rc.21 does not contain these changes.

Kept the existing table and filters. Removed the three remaining hover tips
and the footer hint. Release HardwareMonitorTests passed 9/9 with supplied data,
including accessible search and close controls. Source only, rc.21 unchanged.

## Hardware Monitor · compact details after private rc.20

rc.20 installed and verified 533/533 files. Four processes during the operator
review of compact/full and CPU expansion. Over seconds 56–81, average CPU across
20 logical processors was 0.486% and private memory averaged 248 MiB. These are
process samples, not frame timing. The operator flagged hover clutter and missing
primary readings. rc.21 moves details to explicit row selection and includes
available power, clocks, cooling, distinct GPU temperatures, DIMMs and drive I/O.
No new collection or change to the monitoring guard.

## Hardware Monitor · compact default after private rc.19

Private rc.19 (ac4d31b) upgraded in place with 533/533 files checked. The operator
reported smooth scrolling and switching but too much information. Four processes
were present before and after tab switches and exited on ordinary close. Local
usage.csv windows (seconds from startup) on 20 logical CPUs, private memory sum:

| Approximate activity | Seconds | Mean CPU | Mean MiB |
| --- | --- | --- | --- |
| Overview | 35–130 | 0.202% | 237.1 |
| Monitor | 151–169 | 0.199% | 250.1 |
| User interaction window | 173–199 | 0.233% | 252.6 |
| Returned | 206–227 | 0.221% | 248.3 |

Intervals are based on user confirmations, not input traces or frame timings.
rc.20 defaults to primary readings and pinned rows. All exposes every channel,
including CPU branches. A search in compact mode looks across all sensors.
No new data sources, no release publication.

## Hardware Monitor · grouped sensor table

The selected first layout uses a fixed header, virtualized rows, session-only pins,
device and temperature filters, accent-insensitive search and per-channel 60 s plots.
Supplied WPF fixtures covered 308 readings at 320, 690 and 1024 DIP, scroll during
updates and return from Settings. No new acquisition, install or on-device performance
qualification. Existing rc.18 monitoring measurements predate this UI.

## Gaming Lab · thermal evidence after rc.18

Source and offline fixtures for archive, charts, A/B and anonymized Gemini context.
The optional channels include GPU hotspot, memory junction, memory temperature,
memory clock, fan, hottest CPU core, PCH, board, VRM, RAM, drives, ACPI and battery.
Availability depends on existing validated providers. No new trace or API call.
Test on a fresh installed benchmark before claiming hardware coverage. GPU and CPU
thermal/power limit flags are not available from the current Gaming Lab sources.

ReleaseReview passed 2,043 ordinary and 3 recovery tests, 27 packaging checks,
zero build warnings/errors. Five new fixtures cover independent thermal channels,
archive validation, capture gaps, per-device ordering and warm-window comparison.
Read-only replay via the Release archive reader and the local Gemini projection
preserved 60.36 FPS in all three existing BH3 sessions (34.81, 60.18 and 60.16 s).
No hotspot or VRAM temperatures were inferred for those files. Live thermal
coverage, UI rendering and Gemini responses remain unverified on this revision.

## Hardware Monitor · private rc.18 verified · 29/12/2026

Installed 1.0.7.88 from cea07a6, verified 533/533 payload files. ReleaseReview
passed 2,038 ordinary and 3 recovery tests plus 27 packaging checks. Clean
build. No UI, driver, guard or public release changes. See the Phase 01 plan
for the NVIDIA ABI review and limits.

Installed paired snapshot at 16:00:22 UTC matched nvidia-smi on temperature
(50.32 °C), graphics clock (1,335 MHz), active VRAM (0 MiB) and total VRAM
(8,188 MiB). 232 MiB were reserved. Power was 16.248 vs 20.87 W in the same
query interval. The two readers sample independently. Exact power parity is
open. Operator stop and close completed, 26 samples, worker and UI exit 0.

Ordinary Live ran for 1,037.9 s with four stable process IDs. No forced GC
in the app. Owner requested ending observation while the app stayed open.
Combined CPU normalized over 20 logical processors, combined private MiB.
Windows exclude transitions. Local artifacts/hw-live-ordinary-02/usage.csv.

| View | Seconds | CPU | Mean MiB |
| --- | --- | --- | --- |
| Overview | 240–315 | 0.132% | 237.71 |
| Hardware Monitor | 390–517 | 0.384% | 263.65 |
| Overview | 560–668 | 0.177% | 269.99 |
| Monitor after repeated switches | 770–920 | 0.461% | 272.64 |
| Final Overview | 960–1037 | 0.193% | 271.40 |

Peak observed 285.64 MiB from seconds 20–1037. Memory dropped during the
second visible interval and ended above the initial baseline. Separate
supplied-data view-model harness released 34,800/34,800 weak targets across
600 visibility cycles after explicit GC in that harness only. This does not
rule out long-term WPF retention. Other GPU vendors, full-load accuracy and
physical sleep/resume remain separate qualification items.

## Hardware Monitor · Live cost and visibility after e35f9d1 · 29/12/2026

Hardware Monitor now retains its rolling summaries only while visible.
Unchanged layouts reuse row bindings, stopped sensors avoid redundant
notifications and logical processor names are formatted on demand.
Shared Live sources remain available to other consumers. No layout,
runtime permissions, source API, driver, guard or installer changes.

The storage binding test now uses one WPF dispatcher with a separate
stage-aware timeout. The former dispatcher timer could not observe
hangs on its own thread. The original blocked call is unknown. The
fixture passed in 73 ms in the full suite. ReleaseReview built with
zero warnings/errors, passed 2,036 ordinary tests, 3 recovery tests
and 27 packaging checks. The safe scope excludes real power plan
mutation and does not run lint. Power transitions were simulated.

Installed rc.17 recorded 0.30%, 0.37%, 0.15% combined CPU before,
during and after the tab visit. All four processes exited. Private
bytes were still above the starting level on return. These observations
predate the code changes. See docs/plans/phase-01-trusted-monitor.md
for paired readings, algorithm measurements, the NVIDIA discrepancies,
denied independent NVMe check and remaining hardware qualification.
No new build installed or published.

## Hardware Monitor · backend after 6b1a7fc · 29/12/2026

Windows 11 x64. Extended grouped PDH processor detail to 128 logical
processors, 16 physical disks and 16 thermal zones with bounded channel
fallback. Kept adapter readings independent of process overflow, joined
GPU sources only by unique LUID, expired stale Intel measurements and
hardened portable package selection. No new APIs, driver, collector, UI
layout or runtime guard changes. No installer update or publication.

Final ReleaseReview passed 2,033 ordinary and 3 recovery tests, 27 packaging
checks, build with zero warnings and errors. Safe scope excludes real power
plan mutation and skips lint. Intel worker fixtures now run isolated with
stricter terminal assertions. One earlier 45 s inactivity abort with the
hidden NVMe binding test active remains unexplained. It passed in 130 ms
on the final unchanged rerun. See docs/plans/phase-01-trusted-monitor.md
for the evidence, synthetic cost comparison and open real-device matrix.

## Hardware Monitor · display corrections after rc.17 · 29/12/2026

The table drops disconnected readings, counts a portable sample once across
refreshes and reconnects, resets advanced statistics on reentry and identifies
multiple CPU packages and DIMMs. The subtitle explains the statistics window.
No new collectors or privileges. Three regressions reproduced before the fix.
ReleaseReview passed with 2,015 ordinary tests, 3 recovery tests, 27 packaging
checks and a clean Release build. The safe suite excludes the real power plan
mutation and skips lint. No new installation or hardware measurement.
See docs/plans/phase-01-trusted-monitor.md for hardware qualification limits.

## Gaming Lab · rc.17 accepted for the tested scope · 29/12/2026

The owner closed Gaming Lab after two timed runs and one manual stop on
the installed 8fdfa3f build. The owner also confirmed normal launch without
the previous interruption prompt. Reopening the three recordings and
recomputing average FPS, 1% low and P99 covered 9,317 frame intervals.
See docs/plans/gaming-event-correlation.md for results and open limits.
Hardware Monitor is the next review. No publication or tag change.

## 1.0.7-rc.17 · Startup support journal · private build 87

An observed rc.16 startup dialog reported a missing prior close with no
recorded exception. The cause of the missing close is unknown. Such markers
remain in Support without interrupting startup. Keep recorded faults, crashes
and Live failures eligible for prompts. Track the prior build when known,
separate detection time from fault evidence and preserve clean exits across
late delivery callbacks. The only App.xaml.cs change records a clean exit
before journal disposal. Removing that line reproduces the prior source pin.
No change to collector permissions, benchmark behavior or support transport.
Private ReleaseReview passed 2,012 regular cases, 3 recovery-scale cases,
27 packaging checks and website checks. Excludes power-plan mutation and
lint. Replayed isolated journal fixtures against installed rc.16 and the
rc.17 Release assembly. Normal interactive launch remains a user check.

## 1.0.7-rc.16 · Gaming Lab investigation · private build 86

Enable Truy vết lượt tới in the duration popup, then start the benchmark.
Off by default and reset on use. The optional authenticated latency helper
starts before frame capture and may require a separate UAC approval. Its
300-second budget includes startup. Frame measurement remains independent
of missing or interrupted trace evidence. No Windows configuration, service
or anti-cheat changes. No new startup task. See docs/plans/gaming-event-correlation.md.

The local drill-down covers retained request durations, hard faults, DPC/ISR
peaks, foreground samples, SCM associations, nearby scheduled task events
and sampled CPU windows. Names are local to the app and saved benchmark.
Only bounded numerical and categorical projections accompany a chat request.
Replayed six old recordings, 100 A/B projections and a synthetic overlay
offline. Old recordings have no retroactive trace events. Real-game adapter
coverage, privilege prompts, stop/close and cost of simultaneous capture
remain open on the installed build. No live model evaluation of new fields.
ReleaseReview passed 2,010 standard and 3 recovery-scale tests, 27 packaging
regressions and website checks. Excludes explicit power-plan mutation and lint.

## Gaming Lab chat review after rc.15 · source only

Gaming chat now prioritizes the player's question and whole-scope recurrence
over the default selected event. Removed mandatory external-tool advice.
Derive long-frame counts from complete measured intervals, including selected
ranges. Keep CPU windows crossing the event separate from in-frame samples.
Summarize adapters independently by anonymous ID and align window boundaries.
No new sensors, background work, raw identifiers, logs or transport changes.

Offline review covered 115 Gaming Lab tests and 100 projections across six
saved recordings, including A/B and optional configuration. Largest tested
evidence was 13,379 bytes against 24 KiB. The native boundary source pin was
reviewed against 7d93094. The safe Release review passed 2,008 tests before
the final prompt refinements. The 115 Gaming Lab tests passed again afterward.

Owner-approved checks used the Gaming Lab API with an anonymous session
summary and the player's question, without chat history or machine details.
Early replies over-attributed the stall and confused seconds with minutes.
Added checks for those errors. The last reply correctly distinguished one
long interruption from six shorter frames and avoided attributing a cause.
It still predicted future stutters too strongly. A single session cannot
predict recurrence or identify per-process disk activity. No installer or release.

## 1.0.7-rc.15 · Gaming Lab file selection and comparison · private build 85

Both Gaming Lab tabs share a file picker for A and B. Opening or reloading
one side preserves the other. A failed read leaves the previous pair intact.
Swapping sides keeps each stream and range with its session. File imports
retain the four-session limit and the existing consent for unsaved eviction.

Signed changes describe A minus B. Green favors A and red favors B on key
performance readings. Lower P99 and fewer stutters are improvements. Show
rates for unequal periods and keep the stricter ranking eligibility check.
Avoid overlapping labels while retaining all plotted stutter markers.

Offline WPF review used saved recordings including the full and manual-stop
pair. Verified both directions, file reload, range changes and folder refresh.
Different durations and a menu or window switch preclude a driver verdict.
No new capture, external chat request or public release.

## 1.0.7-rc.14 · Gaming Lab session review · private build 84

Session, stream and range changes publish one coherent comparison. Clear the
reference with the primary session. Rebind a value-equal spike to the active
recording. Cache the KPI rows until the pair or range changes and materialize
the expanded table only while it is open. Group hardware by scope and adapter.
Emphasize key readings only for eligible comparisons. Removed unused analysis
properties. Capture, driver access and Google transport remain unchanged.

Offline checks used three existing recordings. Recalculating FPS, 1% Low, P99
and stutter counts from 14,022 retained intervals matched the displayed metrics.
Checked selection, range reset, chat focus and the comparison layout in inactive
WPF at widths 685 and 1190. The reference switch probe observed one pair update
instead of six and one KPI table update instead of four. Thread allocations
fell from about 801 to 398 KiB per switch in that probe. This does not measure
display refresh, in-game overhead or long-session behavior. Prior online Gemini
and controlled cross-driver qualification items remain open. No public release.

## 1.0.7-rc.13 · Gaming Lab capture profile · private build 83

New game captures reuse the Overview inventory and read display driver versions
once at start. Benchmarks retain that snapshot on save and reopen. Older files
keep their historical labels. A model match alone cannot identify the renderer.
The optional chat attachment previews selected configuration fields for one send.

Checked two saved sessions, both driver versions from a read-only host inventory
and an in-memory archive round trip. A real anonymous A/B answer reversed the
1% Low winner. Local calculations now supply direction for each comparable KPI.
Offline replay detected that contradiction. The approved follow-up returned busy.
A simulated pair of 503s showed the local comparison after one automatic retry.
Online answer quality after the change and a controlled game test across driver
versions remain unverified. No public release.

## 1.0.7-rc.12 · Gaming Lab comparison and chat · private build 82

Gaming chat streams replies on an explicit send. The same message can retry once
for HTTP 500/502/503 before an answer, respecting cancellation and the shared
deadline. No automatic retry after quota, timeout, disconnect or an interrupted
answer. Simplified composer, settings and in-thread evidence. The single-frame
projection distinguishes elapsed CPU time from utilization, system I/O from game
I/O and sample coverage from continuous observation.

Analysis now compares A (viewed) and B (reference) separately for FPS and pacing.
Expand the readings for scoped frame statistics, mean bucket times, hardware,
process samples and per-model GPU context. No new collector. Different capture
modes remain descriptive. Driver versions are optional numeric user labels,
persisted on explicit save as a new archive. Never infer a past driver from
the current PC. Numeric A/B summaries accompany an explicit question on a
valid pair. Local names, paths, version labels and Windows log detail stay out
of the automatic projection. User-entered questions can contain personal text.

Checked saved-session replay, split scopes, thread switching, two settings widths,
HTTP error fixtures, cancellation, label round-trip and one consented live Gemini
chat on anonymous measurements. Replayed that response after correcting a false
warning on an explicitly negated CPU-overload claim. The A/B projection was
verified offline. Safe Release review passed 1,999 regular and 3 recovery-scale
cases plus 27 packaging checks. No driver changes, physical refresh-rate proof
or public release.

## 1.0.7-rc.11 · Gaming Lab chat · private build 81

Widen the floating analysis thread, prioritize selectable answers and keep
the composer visible. Opening and coarse wheel motion are short and respect
Windows animation preferences. No idle rendering loop. Enter sends, Shift+Enter
inserts a line break. Preserve drafts and isolate history by selected scope.

Remove the fixed answer outline, word target and forced minimal thinking
for gaming. The selected evidence includes before/during/after summaries
of complete frame intervals, temperature, disk throughput and anonymous
CPU windows. No background sends. On explicit submission, up to eight
complete prior exchanges (24 Ki characters) in the same scope accompany
the question and the bounded 24 KiB evidence. Keep other assistants separate.
Show conflicting timing claims with a measured correction and exclude those
replies from follow-up prompts.

Release build and 137 focused tests passed. Two authorized live Gemini
calls on one saved event reproduced a suppressed answer and then an
overconfident diagnosis. The final local comparison and instruction
refinements were checked offline using the retained measurements and
response, including two WPF sizes and chat context switching. No 120 Hz
hardware qualification or guarantee of model accuracy. Private build only.

## 1.0.7-rc.10 · Gaming Lab · private build 80

Show descriptive differences for same-game sessions with different GPU
timing settings. Keep overlays and performance verdicts off in that case.
Use stutters per minute when usable durations differ by over 10%.
Serialize WPF fixtures loading the same shared BAML resource across
STA threads after reproducing a PackagePart stream race in the tests.
Preserve reference spikes when reducing charts, separate GPU series and
exclude the measured game from background rows, including older archives.
Keep eight recent chat contexts. Reuse the same spike projection for the
selected evidence and the session statistics.

Release build and 134 focused tests passed. Replayed two local archives,
40 retained event selections, range changes, two widths, chat switching
and 56 process snapshots. Tested the configured Gemini model with user
consent and anonymized evidence from one session. An early reply overstated
causality and another misquoted CPU Busy. Show measured timings locally,
reject conflicting labelled timings and keep rejected replies out of the
next prompt. The final response matched the selected frame and suggested
a same-scene replay. Generated advice still needs human review. No
comparison archive, chat transcripts or personal files committed.
Private test only. No public release.

## 1.0.7-rc.9 · Gaming Lab · private build 79

Reproduced an empty WPF selection with 20 retained events when switching
recordings in installed rc.8. Synchronize the list with its current item,
reuse the event list within an analysis scope and hide empty cards for
quiet ranges. Keep assistant drafts bound to their session, stream and
event. The optional selected evidence uses numeric readings at the
nearest sensor instant, without device names or keys. No Google call.

Release build and repository checks passed, 128 focused tests passed.
Replayed two game archives through the WPF control in memory and checked
all 40 event selections against local evidence, advice, verification
and assistant scope. Exercised session switches, a five-event range,
a quiet range and reset. Rendered the result panels at two widths.
No changes to the measurement tab, capture, or public release.

## 1.0.7-rc.8 · Gaming Lab · private build 78

Verified two real one-minute game recordings from installed rc.7. GPU
timing on captured 3,449 pairs. Off captured none. Both devices reported
load at 56/56 and 55/56 instants. Capture helpers exited after each run.
Keep device values separate in the summary, event windows and details.
Count each measured instant once for coverage, including local Gemini
context. No capture, default setting, measurement UI or network changes.

ReleaseReview passed 1,983 safe tests, 3 recovery tests and 27 packaging
checks. After the last per-event wording fix, reran repository checks,
Release build, 126 focused tests, both archives and 40 retained events.
See [Gaming Lab](docs/GAMING-LAB-AUDIT.md) for resource measurements and
limits. No external AI call, public release or general FPS impact claim.

## 1.0.7-rc.7 · Gaming Lab · private offline candidate · build 77

Keep per-device samples when multiple 3D adapters are verified. Prevent
mixed means, sparse-window thermal correlations and cross-event chat history.
Bound reader shutdown, reject out-of-range archive time, use half-open
selections and refine percentiles from complete retained intervals. Show
0.1% Low only with at least 10,000 retained intervals.

ReleaseReview passed 1,982 safe tests, three recovery scale tests and 27
packaging checks. Replayed one previously saved game and the reference
files locally. See [Gaming Lab](docs/GAMING-LAB-AUDIT.md) for measured
costs and limitations. No live capture, install, external AI request or
public release. Hybrid coverage on a new capture and in-game A/B are open.

## 1.0.7-rc.6 · private Gaming Lab candidate · build 76

Retain overlapping long stalls in the selected range and show the effective
interval. Align relative imports with frame starts. Reject copy-only and
ambiguous GPU mappings. Do not compare incompatible tracking modes. Keep
unsaved sessions protected during admission, exit and maintenance restart.

ReleaseReview passed 1,969 safe tests, three recovery scale tests and
27 packaging checks. Release built with zero warnings or errors.
The focused suite passed 217 tests. A read-only replay of the archived game
run retained all 10,411 timing pairs. An interior selection picked the
4.4-second interruption. The subsequent range excluded it from local and
outgoing evidence. No network request, driver changes or new capture.
See [Gaming Lab](docs/GAMING-LAB-AUDIT.md) for limits and follow-up.

## 1.0.7-rc.5 · private Gaming Lab candidate · build 75

New and pre-option profiles request GPU timing only on benchmark start.
Explicit light mode is preserved. Hybrid GPU summaries suppress sparse or
mixed adapter means. Multi-second stalls keep their full statistical weight
and get separate advice and system read context, including in the bounded
local Gemini payload. Mismatched capture modes cannot rank or overlay runs.

Replayed a user-initiated game session from build 74 locally, without a new
capture or external transmission. All intervals matched their frame timeline
and the selected range excluded the earlier long stall. The archive retains
aggregate coverage and up to 20 detailed spikes, not independent raw GPU
truth. Additional devices and paired performance trials are still open.
ReleaseReview passed 1,961 safe tests, three recovery scale tests and
27 packaging checks. No public release.

## 1.0.7-rc.4 · private Gaming Lab candidate · build 74

Optional PresentMon GPU tracking is off by default. The benchmark layout
is unchanged. Analysis now plots GPU Busy and Wait alongside frametime,
retains paired sample coverage and separates single-frame observations
from sustained drops. Mixed tracking modes prompt a matched rerun. See
[Gaming Lab](docs/GAMING-LAB-AUDIT.md) for relay build and trial steps.

ReleaseReview passed 1,959 safe tests, three recovery scale tests and
27 packaging checks. Offline replay matched 196 intervals with identical
FPS/P99 in both modes. Checked 482 paired timings over 17 reference streams.
Live game compatibility, UAC and overhead still need a user-initiated run.
No public release.

Installed build 74 from 7565105 locally. All 532 files and recovery setup
verified. Two window fixtures now opt out of saving bounds to the user
profile. The fixture change is test-only. All 99 focused tests passed with
installed assemblies. All four checked preference files matched the original
digests after restoring the default field written during the first run.

## 1.0.7-rc.3 · private stability candidate · build 73

Manual Windows tools report timeout without replay. Independent read-only
cleanup eligibility checks can continue after a failed source, but cancellation,
pending recovery and restart still stop the queue. Temp and cache retention
reports distinguish observed locks, denied access and nonempty folders.
No new cleanup target or authority. Late Live helper retirement can clear
a wait deadline, never an unconfirmed exit. Preserve the rolling resource
limits. Reject malformed Gemini catalogs and release notes before UI use.

ReleaseReview passed 1,953 safe cases, 3 recovery-scale cases and 27 packaging
checks. Patched the test-only YAML dependency (ADR0009). No real cleanup,
Windows repair, new network consent, rollback fault injection or publication.
Eight-hour guard inputs are supplied samples. Real endurance, sleep/wake,
multi-machine and supported OS qualification remain open. No retroactive
attribution of retained files from older receipts.

## 1.0.7-rc.2 · local Windows Refresh follow-up · build 72

Installed rc.1 matched all 532 files. The selected run on Windows 11 completed
DISM/SFC, WMI, DNS and policy reporting. No cleanup action was blocked.
WSReset failed to start with Win32 740. The user phase continued. A missing
WER archive was incorrectly counted as an incomplete scan. rc.2 delegates the
fixed WSReset launch to Windows from the same standard UI and distinguishes
missing optional roots from unreadable ones. No automatic rerun or restart.

## 1.0.7-rc.1 · local Windows Refresh fix · build 71

The 1.0.6 report showed successful integrity checks, DNS and a policy read.
Store was deferred for servicing. Six cleanup entries were blocked again
on retry. The old journal did not identify the worker. No process identity
can be inferred from that run.

The local candidate separates per-user actions from component servicing,
rechecks protected work with a shared bounded grace period and keeps fixed
hold codes in its receipts. WMI verification is read-only. The restart action
is offered only for a fresh terminal result. It requires explicit confirmation
and successful application shutdown preparation. The fixed local command
does not force-close applications. No reboot, real file deletion or servicing
operation is part of the fixture qualification. Public 1.0.6 remains unchanged.

## 1.0.6 · private release candidate · build 70

The installed rc.5 (build 69) completed a default Windows Refresh on one Windows 11
machine. DISM ScanHealth, SFC verification, component analysis, WMI verification
and DNS flush returned zero. Windows did not request repair, component cleanup
or a restart. Both Temp roots were scanned. No eligible files were deleted.
Two user Temp entries or branches were inaccessible. This run did not exercise
repair of actual corruption, optional destructive actions or a reboot.

Build 70 separates skipped scan entries, exclusions and retained files in the
results. An earlier build's deferred interruption report remains in Support
without reopening a startup dialog. These changes have automated coverage.
The installed run above predates these presentation fixes. Hosted CI, final
installer qualification and public release remain separate steps.

## 1.0.4 · private stable candidate · 2026-12-13

File revision 62 is held for review. Public downloads remain on 1.0.3. See
[qualification and rollback limits](docs/AUTOMATIC-UPDATES.md). Launch no longer opens a
support session before the installer handoff. Update attempts are kept separate from
preferences. A rollback notice takes priority over a new-version prompt. The helper
checks recovery permissions again and probes the restored app before reporting success.

## 1.0.4-rc.1 · private automatic update candidate · 2026-12-13

The public 1.0.3 release is unchanged. See [startup, trust and recovery](docs/AUTOMATIC-UPDATES.md).
The installed isolated trial used a temporary public key, local asset responses, a separate
Inno AppId and an isolated preference directory. The update host now holds the original
process handle before acknowledging handoff. A deliberately wrong post-install manifest
digest resulted in rollback (10) and relaunch, then a correct ticket upgraded the test from
file revision 60 to 61 (0) with a runtime/WPF probe and relaunch. Both inventories matched
532/532 with the same control hashes and navigation preference. The trial entry point exited
after relaunch to avoid Live and real user sessions. It did not use a live GitHub 1.0.4 release.
The installed trial was removed, preserving its pre-existing control file.

## Nexalyt 1.0.3 · Windows 11 x64 · 2026-12-13

Stable packaging uses file revision 59 on top of the installed rc.6
qualification. See [maintenance verification and limitations](docs/plans/maintenance-in-app-20261203.md).
The download pages pin the public installer and its checksum separately
from the payload source commit.

## Refresh Windows · private 1.0.3-rc.6 · 2026-12-13

Full Temp on installed rc.5 removed 197 entries. It retained an owned empty
directory tree under Windows Temp. The fix checks the exact inherited
child-creation rule only for owned directories under that fixed source.
Installed rc.6 cleared both new test trees and the four previously
retained directories. Locked and protected entries were kept. The
[qualification record](docs/plans/maintenance-in-app-20261203.md)
distinguishes confirmed removals from partial coverage. No public release.

## Refresh Windows · private 1.0.3-rc.5 · 2026-12-13

The verified same-account helper now handles the fixed Windows Temp root.
User Temp remains under the user's own token. Details separate policy,
access, locks and measured bytes from confirmed removals. The report-only
component analysis can follow clean integrity checks before the worker
exits. All cleanup still requires its own admission checks.
[Scope and verification](docs/plans/maintenance-in-app-20261203.md). No public release.

## Refresh Windows · private 1.0.3-rc.4 · 2026-12-13

Refresh now waits for the servicing worker to exit between Windows checks
and before handing off to the selected tools. Explicit full Temp cleanup
is available beside Run for one invocation. New receipts show exclusions
separately from retained items. [Maintenance evidence and remaining checks](docs/plans/maintenance-in-app-20261203.md).
No public release.

## Maintenance cleanup · private 1.0.3-rc.3 · 2026-12-13

The cleanup queue now retires reviewed Windows groups and shows the
validated Recycle Bin remainder, including partial and cancelled outcomes.
A successful Windows step and reclaimed disk space have separate evidence.
The [maintenance plan](docs/plans/maintenance-in-app-20261203.md) records
the local checks and outstanding live qualification. No public release.

## Refresh Windows · private 1.0.3-rc.2 · 2026-12-13

The maintenance view now presents a layered vector scan and a per-tool
progress bar. The fifth presentation row separates extra tasks from the
four integrity steps. Estimates identify the current step or an approximate
full run based on comparable local history. The app stores no new telemetry.
No automatic Windows actions, installer launch or publication. See
[the maintenance plan](docs/plans/maintenance-in-app-20261203.md) for the
evidence and remaining machine checks. Release review passed 1,848 regular
and 3 recovery tests, with 27 packaging regressions. The explicit real
power plan mutation was excluded. Offscreen captures used fixture input.

## Refresh Windows · private 1.0.3-rc.1 · 2026-12-13

This entry supersedes the 12 December scope table below. One explicit run
uses the protected DISM, SFC and component workflow, DNS flush and aged Temp
in the verified account and Windows locations. Additional scope stays off by
default. Elevated tools can require individual Windows approvals. A blocked
preflight does not silently convert the next repair to verification only.

Added before/after checks, optional cache and report cleanup, conditional
Update recovery, online NTFS scan, explicit dirty-volume scheduling and
additional fixed-drive bins. The activity view distinguishes the current
tool, delayed output, omitted tasks, partial results and restart requests.
The stop request is cooperative between tools. See
[the maintenance plan](docs/plans/maintenance-in-app-20261203.md) for the
exact prerequisites. Private package only. No live Windows servicing, real
cleanup, restart, interactive UAC, installation or publication in this review.

Safe Release review passed 1,845 regular and 3 recovery cases plus 27
packaging checks. After gating agent creation on Update event evidence
and service status, Release rebuilt cleanly and all 142 targeted tests
passed. The fixed scripts were parsed without executing them.

## Windows Refresh integration · 2026-12-12 · local development only

One explicit run starts the existing authenticated Windows integrity workflow.
The UI does not require a separate administrator button. Windows confirmation
can still appear. A restart required at preflight keeps the next explicit run
in maintenance mode. A restart after an attempted repair retains verification
only. Neither case schedules a reboot or an automatic retry.

| Requested script action | Nexalyt behavior |
| --- | --- |
| SFC, DISM restore, component store analysis and cleanup | Check with DISM and SFC. Repair on evidence, recheck, clean replaced components when recommended and verify again. No duplicate component cleanup. |
| DNS | Selected by default. Flush through the existing authenticated helper. |
| Account TEMP and Windows Temp | Default selects .tmp, .temp and .cache at least seven days old. All Temp includes recent files, other types and empty descendants in verified locations. Held identity checks and journal limits still apply. No elevated file deletion. |
| Recent | Separate opt-in for direct .lnk files only. No traversal of shortcut targets or removal of Jump Lists. Start recommendations can remain. |
| Recycle Bin | Separate opt-in on the Windows volume, Windows confirmation and requery. |
| Store | Optional WSReset for the current user. No install flag. |
| Windows Update downloads and services | Optional supported Delivery Optimization cache cleanup. No direct removal of SoftwareDistribution Download or DataStore, no stop/start of Windows Update, BITS, CryptSvc or Windows Installer. |
| Windows Installer patch cache | Preserved. No recursive deletion of installer data. |
| Disk status and CHKDSK | Reuse available Hardware Monitor snapshot. Optional read-only CHKDSK on the Windows volume. No automatic scheduling of /f. |
| Group Policy | Separate opt-in for the applied-policy report and for gpupdate /force. No forced logoff or reboot. |
| Winsock and TCP/IP | Independent opt-ins, after other tasks. Review connectivity and IP settings after restart. |

The UI shows the active tool and elapsed time, and reports tool progress only
when the captured output includes a percentage. Stop does not terminate an
active Windows servicing process. The local phase requires verified integrity
and a resolved component check. It uses separate encrypted pending and result
records. Reopening a record never grants permission to run its actions.

Qualification uses isolated files, fixed command assertions, supplied tool
results and offscreen WPF layouts. Real system repair, policy, network,
Store, disk, service, update and Recycle Bin effects remain unqualified.
No installer, release tag or installed application change in this branch.

## 1.0.2 stable build · 2026-12-12

Manual Temp now resolves the TEMP variable ahead of the Windows process
fallback. A live inherited-permissions fixture with the Release DLL accepted
three owned files, deleted the ordinary and hidden files, skipped the open
file, and removed the reviewed folder once empty. No Windows settings or
existing files were changed. See the maintenance plan for the ACL scope.

## Maintenance hotfix · 2026-12-12 · installed 1.0.2-rc.1

Manual Temp cleanup now collects multiple bounded inventory pages for a single review,
including new files and empty subfolders. See the maintenance plan for limits and
the failure cases covered by private fixtures. The Windows Refresh helper uses
the administrator role for its protected journal and the UI awaits the broker's
exit receipt. Live reduces optional presentation work under CPU pressure.
Local qualification of commit 41cdb77 (build 1.0.2.51) passed 1,830 tests
and three recovery-scale tests in the safe Release scope plus 27 package checks.
The installed manifest matched all 531 entries after testing. The upgrade
preserved 486 previously inventoried app data files. Six focused tests ran
against installed assemblies. A separate test using those assemblies with
33,322 private files totaling 2 GiB in logical length and 280 folders verified
the observed and candidate bytes, deletion of 33,320 files and 278 folders,
and retention of locked, changed and newly created files. This tested the
cleanup engine, not a click authorizing deletion on the owner's computer.

An independent account inventory matched 17 readable files (3.82 MiB).
With one additional temporary 2 GiB test file, the installed UI showed
at least 2 GiB. Nine account subdirectories and Windows Temp were inaccessible
to the standard file role. The app reported incomplete coverage. The fixed
RC-only Refresh handshake proved administrator journal creation, readback
and exit, without starting servicing. Two short Live sessions closed normally.
See the Phase01 plan. Keep real repair qualification on disposable Windows,
extended Live use and crash investigation open. No published version or tag changed.

## Publication gate correction ·12/12/2026

Owner approves PR9merge and publicLatest1.0.1 while preserving1.0.0. Initial hosted
CI1826/1828 exposed a quantized back-to-back owned CPU probe and a compact service
list that lost its full row under runner theme metrics. Isolate the owned probe
from parallel fixture load and give it100ms; production CPU validity remains
unchanged. Hide redundant list counts only in short frames to reserve data rows;
actions/guards/virtualization unchanged. File build advances to1.0.1.49. Prior
1.0.1.48 Draft package/evidence retained privately; not a public release. Rebuild
one final1.0.1 payload after this correction; do not publish the superseded Draft
bytes. See release guide for final checksum and public verification results.

## 1.0.1 packaged and installed · 12/12/2026

Build source7dff1dd, stable1.0.1/file1.0.1.48. Safe Release1828/1828 passed,
27packaging checks,0build warnings/errors; nine-project advisory query reported
no vulnerable packages. Setup61,471,530bytes, SHA256
521275493D8590FD0686EB83D5DB4104879C24A186D5C92B3B8264F5B3DCFE86.
531payload/installed entries match. Actual upgrade exit0,485prior app-data files
unchanged,optional sensors off,no restart. Installed read-only navigation across
main modules and About1.0.1 passed; Live paused,normal X close,observed UI/helper
exited and no remaining Nexalyt process,no force. Observer exit codes unavailable.
Failed first harness/restricted reads retained; corrected account-context check
passed without ACL changes. Not a clean-Windows or second-machine pilot.
GitHub Draftv1.0.1 has exactly Setup/checksum/notes with matching remote digests;
not public,1.0.0 unchanged. Source branch release/1.0.1 is for reviewed delivery.
See [release guide and publication steps](docs/RELEASE-1.0.1.md).

## 1.0.1 integrated release preparation · 12/12/2026

Owner requests an app-wide portability/release audit,fixes,installer,Git push
and release setup. Target1.0.1/file1.0.1.48;1.0.0 public assets remain immutable.
Reviewed source for personal account/path/model assumptions,source fallback,
on-demand workloads,helper trust,installer inventory and privacy. Fixed Stable
developer-trial admission,exact Intel SKU matching and implicit C:workload target.
Kept model-specific low-level sensor and thermal guards; no generic sensor promise,
new collector/native binding,dependency or real Windows mutation. Notices now
reflect already-public source without changing reserved source licensing.

Release guide: [RELEASE-1.0.1.md](docs/RELEASE-1.0.1.md). Evidence and exact gate/
installer/push/draft results are recorded under artifacts/release-1.0.1-review.
This is preparation for a reviewable Draft release,not a claim of universal or
independent Commercial qualification. Clean-Windows/second-machine,mixed-DPI,
long endurance,signing and module-specific deferred checks stay disclosed.

## Gaming Lab installed UI qualification · 12/12/2026

Installed local rc.47/source ea74708;531/531manifest hashes match before and after
the bounded UI trial. Only9UI files+manifest replaced,protected backup retained;
collector,sensors,latency and gaming engines unchanged. Supplied archive with
1319intervals,3spikes and44hardware points opened through the actual installed UI.
Mocs6/12.5/17s,15–20srange/whole-session reset,clock channel,Gemini open/close and
scope-local draft separation verified. Owner assisted native file-picker entry
and confirmed Return to measurement+normalClose. UI11332/helper17124 gone;
no known Nexalyt processes/windows remain,no forced stop. No game capture,Google
send,Windows configuration or real-data deletion. Physical compact-window drag
was blocked by computer-use input guard; do not claim new compact/mixed-DPI proof.
Prior supplied WPF320/720/1200DIP and safe Release1826/1826 remain applicable.
Recommend closing this approved UI/core correction batch and moving on; GL-F01–06
retain their documented advanced/multi-machine qualification limits.
Evidence: artifacts/gaming-analysis-installed-check-20261212.
No new RC number,push/tag or public release.

## Gaming Lab approved analysis UI integration · 12/12/2026

Implemented the approved Analysis & Solutions layout, adaptive evidence/solution
panels, aligned retained-data charts and floating optional Gemini. Measurement UI
is unchanged except the owner-requested label **Đo hiệu năng / Benchmark**.
Offline analysis now combines12evidence-gated rule groups and reversible
experiments; no universal-machine coverage or80percent accuracy claim. Gemini
receives current-event numeric focus and scoped before/inside/after statistics,
with separate bounded conversations and cancellation on changing scope/closing.
Same fixed transport, explicit Send, source privacy and resource guards; no new
collector/timer/native source or background engine. Actual absent readings remain
null, displayed as Không có số đo rather than fabricated zeros or generic warnings.

Final safe Release1826/1826passed,0failed/0skipped,27packaging checks,
0build warnings/errors. Evidence:
artifacts/gaming-lab-fixes-20261212/analysis-release-final.log and docs/STATUS.md.
Source/boundary review:
artifacts/gaming-lab-fixes-20261212/analysis-source-review.json.
Supplied WPF renders cover320/720/1200DIP, not physical mixed-DPI or live-game
qualification. Installed rc.47 remains unchanged; no new RC,installer,Google
request,Windows mutation,real-data deletion,tag,push or public release.
GL-F01–06 remain scoped follow-ups; selected-event context of GL-F06 is now done.
See [implementation, rule coverage and limits](docs/GAMING-LAB-AUDIT.md).

## Gaming Lab data fixes · 12/12/2026

Archive/retention/range corrections implemented and supplied-data verified; safe
Release1819/1819,27packaging,0build warnings/errors. Shared Intel GPU samples now
retain exact-LUID/fresh data, and existing hardware numeric evidence survives
archive/analysis/context with reported/effective clocks distinguished. No new
collector/polling; no throttle flag invented; Google transport/explicit Send
unchanged with reviewed source pin. All XAML and frozen measurement-tab hash
unchanged. Analysis & Solutions mockup awaits owner approval. Installed rc.47 not
replaced; no new RC,real capture,stress,Windows change or Google send. See
[results and hardware coverage](docs/GAMING-LAB-AUDIT.md).


Gaming Lab latest owner direction · 12/12/2026: preserve the measurement-tab UI;
only Analysis & Solutions may change after its own mockup approval. Core archive/
retention/range fixes remain first; difficult deep tracking/indexed long-session/
causal-source/multi-run/live-qualification/advanced-Gemini work is recorded as
GL-F01–06 for later. Existing Gemini transport is reused, not rebuilt. No product
code/install/native activity in this scope-recording follow-up. See the latest
section of [Gaming Lab audit](docs/GAMING-LAB-AUDIT.md).


## Gaming Lab audit · 12/12/2026

Owner accepted the bounded Diagnostics handover and its deferred checks, then
requested a Gaming Lab functionality audit before any UI implementation. Readonly
source/fixture audit complete:49/49existing tests pass, but owned offline probes
reproduce valid-trace save rejection from floating-point bucket bounds, inconsistent
archive acceptance and unsaved RAM-session eviction. No actual capture/Google/
Windows changes; installed rc.47/source b848c45 unchanged. Gaming Lab is not newly
closed. [Findings GL-01–08 and proposed order](docs/GAMING-LAB-AUDIT.md).
UI alternatives are mockups only; await owner selection before XAML changes.


Diagnostics follow-up · 12/12/2026: recommend closing the current correction batch
and moving to another area. Keep DX-F01–08 open with prerequisites, evidence and
acceptance criteria in [the follow-up register](docs/DIAGNOSTICS-DEPTH.md#theo-dõi-sau-bàn-giao-diagnostics).
Installed rc.47/source b848c45 remains unchanged. This is a technical handover
recommendation, not universal qualification or public release acceptance.


## Chẩn đoán Windows · integrated rc.47 handover · 12/12/2026

The CPU Live interruption, weak GPU compute load and incorrectly dispatched storage
benchmark have actual corrected evidence. CPU20threads100percent30s: mean95.6percent
system load,peak92C,0errors,Live preserved. GPU25/50/100percent30s: mean22.3/44.4/84.0
percent actual load,peak77C,0errors. RAM1/4GiB full allocation verified,0errors.
Direct-I/O2GiB:2658.1MiB/s write,3435.5MiB/s read,19709QD1IOPS,0errors,peak53.85C.
Active Stop and closing hardware-test window both cancelled/cleaned normally;
whole app closed normally after tests,all held helpers gone,within600s.

Final narrow follow-up clears old latency conclusion/timeline/selection on opening
a report without latency and uses an honest assessment timestamp. Workload/native
sources unchanged. Final safe Release1813/1813 passed,0failed/0skipped,27packaging checks,
0build warnings/errors. Local deployment receipt: artifacts/diagnostics-installed-rc47-handover-20261212;
installed source b848c453e5bdf9164ff5cb2cd251f7c2a017fda9 verified531/531hashes,
0mismatches,0installed processes and0workload directories; update normal exit0,protected backup retained. No public release/push,real-data deletion or Windows changes.

This is a bounded integrated review candidate, not100percent universal qualification.
Full VRAM lacks required memory thermal; synchronized LatencyMon parity,mixed-DPI,
long endurance/all hardware,actual integrity servicing and full crash debugger
remain unqualified. Same-ETL WPA valid DPC/ISR peaks qualified; no scaling-to-match.
See [full coverage, actual evidence and limits](docs/DIAGNOSTICS-DEPTH.md).


## Diagnostics deep stress v2 — approved qualification pending · 2026-12-11

Multicore CPU,batched GPU compute,selected VRAM,segmented large RAM and direct-I/O
storage engine integrated. No startup/page/report engine activation. Existing Live
telemetry reused; dedicated workload guard/cleanup retained. Safe Release1808/1808
and27packaging checks passed; final narrow UI/status follow-up19/19,build0warnings.
Owner approved one finite ramp batch; real load/idle-cost outcomes are not yet PASS.
No public release. See [scope and guards](docs/DIAGNOSTICS-DEPTH.md).


## Chẩn đoán Windows — qualification follow-up · 2026-12-11

Current installed candidate: **rc.45 / 9b15e89**,531/531hashes verified.
Final UI smoke normal exit0/no helpers; actual workload evidence is rc.44 with
unchanged workload code. No public release. Full details in the qualification record.

Installed rc.44/source7dbedeb actual CPU10s/10%/1thread,RAM16MiB10s,disk16MiB
new-file readback all Completed,0mismatches; RAM stop while active Cancelled,
cleanup confirmed/no forced worker stop. Saved report checksum verified. UI normal
exit0,no helpers remaining. Workloads unchanged by follow-up UI fixes.

Same private ETL with Microsoft WPA Exporter identified an absent InitialTimeQPC=0
DPC incorrectly decoded as time since trace start. Corrected valid peaks213.5µsDPC/
100.3µsISR agree with WPA; rejected event retained as InvalidEvents=1,Complete=false.
No scale/drop-class/BIOS correction. Original failed realtime probe retained;
comparison is offline same-ETL, not a successful live/replay parity claim.
High RAM/disk thermal,fullVRAM/endurance and synchronized LatencyMon remain open.
See [qualification and boundaries](docs/DIAGNOSTICS-DEPTH.md) for exact scope and evidence.
Focused45/45 and full safe Release1805/1805 passed,0failed/0skipped;
27packaging checks,build0warnings/errors.
No real-data deletion,Windows changes,high-load trial,Google send or public release.


## Chẩn đoán Windows mở rộng — integrated review candidate · 2026-12-11

Integrated evidence/report and guarded hardware-test implementation is available in
local rc.44, not publicly released.
Final installed source7dbedebbf1656259b0b47249f9e5cef0b4e1fe1f verified11Dec2026:
531/531manifest entries match,0installed processes remaining,protected backup retained.
No fresh UI/load trial after the narrow report/projection correction; earlier actual
GPU/UI evidence belongs to source91729d4 and is not restamped as final-build proof. See [coverage and limits](docs/DIAGNOSTICS-DEPTH.md).
Final full safe Release gate1802/1802 passed,0failed/0skipped;27packaging
regressions passed. Final imported-report update fix then passed64/64 related
Diagnostics/hardware/CounterPanel tests; Release build0warnings/errors.
Actual ordinary-user Windows read5.22s,285events,6/8channels complete; Reliability/
SMART unavailable, explicitly disclosed. Corrected installed dialog theme/footer
observed. GPU10percent10s compute/readback completed13.3s,8,650,752verified bytes,
0mismatches; this is not full VRAM or maximum GPU stress. UI normal kernel exit0,
no installed helpers remaining. User interruption/manual ETW extended final UI
case368.75s; not reference calibration evidence. No high load/Google/Windows change.
CPU was84C so CPU/RAM actual trials were not forced. High RAM/disk heat tests stay
blocked without proven all-DIMM/fresh mapped drive thermal monitoring. Actual
workload emergency stop, disk, CPU/RAM, full GPU/VRAM, long endurance and same-window
WPA/LatencyMon qualification remain open. Kernel dump handling is metadata plus
WinDbg text import, not an embedded kernel debugger. Do not call the expanded
hardware stress/benchmark objective100percent complete or long-term stable.

## Chẩn đoán Windows — rc.43 functional closeout · 2026-12-11

Installed1.0.1-rc.43 sourcee8443b7825f1583971a87909b14ce3bf8382f726 verified:
protected updaterCompleted,0manifest hash mismatches,backup retained. No source
measurement/transport/native binding/guard changes; no forced termination or Windows
settings change. Focused84/84 and full safe1788/1788 passed,0failed/0skipped;
27packaging regressions passed. Initial failure log proving InvalidDataException
escaped the UI result boundary preserved; corrected catch and rerun both recorded.

F1 reproduced in rc42 audit is resolved by coherent new-attempt admission clearing
report/derived conclusions/selected interval/assistant context. New integrated
fixtures exercise five failure types, close while preparation is pending, retained
work ownership and a later accepted fresh report. Visible overview presentation
expiry is refreshed every30s without acquisition; expired repair action falls
through to explicit recheck. Timer stops on hidden/unloaded/disposed page.

Functional implementation can move to another branch of work after owner review.
This is NOT a100percent long-term/all-machine or LatencyMon-equivalence claim.
Same-window reference comparison, realGoogle response, mixed-monitorDPI and long
endurance/multi-machine remain open qualification, not hidden PASS. Existing
native OS-call/trace-stop hang may keep cleanup pending; ownership/guard is retained,
not bypassed with kill/foreign-session control. Log scan covers reviewed categories,
not exhaustive Windows or dump/root-cause diagnosis. Optional post-measurement log
button and persisted two-report comparison deferred; no feature expansion in fix.

This fix was verified with inactive supplied-data WPF/HTTP fixtures and installed
hashes; no new actual ETW/Google/computer-use session was run. Earlier actual rc42
measurement/normal-exit evidence remains separately scoped. Private evidence and
full TRX:artifacts/diagnostics-final-fix-20261211;protected deployment plan/receipt:
artifacts/diagnostics-installed-rc43-20261211. Original rc42 failed audit preserved.


## Diagnostics final result-state fix · 2026-12-11

Owner requested completing audit fixes and reassessing closeout. A new measurement
now clears the VM report, conclusion, selection/timeline and assistant projection
at the same admission boundary as view metrics/plot. Failure/cancel cannot resurrect
old guidance. InvalidDataException is explicitly handled by the UI result boundary;
new integration regression found this previously escaping path. Tests cover busy,
UACcancel, missing helper, malformed report, canceled preparation, close/drain fence
and subsequent accepted report, all fixture-only. Focused84/84 passed; failed first
fixture log retained. No ETW math/API/session/resource/cleanup guard change.

Presentation-only30s visible-page expiry refresh performs no acquisition/network;
hides expired repair action and updates chat context. Clicking an expired action
falls through to an explicit read instead of swallowing the click. Timer stops on
hide/unload/dispose. Logs still run only on owner click, trace on explicit Measure.
Full safe1788/1788 passed; rc.43 protected installation pending. Remaining exact-reference,
realGoogle,mixedDPI,endurance and native-call-hang qualifications remain explicit;
no new feature/driver/source or false100percent guarantee.


## Diagnostics rc.42 audit — NOT CLOSED · 2026-12-11

Owner requested a final source/backend/UI audit before moving on. Installed rc.42
ccf16ab reverified0hash mismatch; original focused82/82 passed again. A NEW isolated
integrated repro fails1/1: successful report then failed remeasurement clears view
numbers/plot while VM retains old report and re-shows old conclusion after busy=false.
Existing standalone-view failure test missed the VM integration. F1/P2 must be fixed
before closeout; no production fix or installed update performed in audit. Temporary
repro source restored byte-for-byte, failure/TRX preserved, original tests rebuilt.

Residuals: LatencyMon same-window calibration, real Gemini response, mixed-monitor
DPI and multi-machine/endurance remain unqualified. Native cleanup deliberately
retains ownership through Stop/drain/kernel-exit waits; cannot promise finite close
when an OS call hangs. Filtered four-channel logs are not an all-Windows exhaustive
scan. Optional improvements: deliberate post-measurement log correlation, report
save/comparison and presentation freshness; no guard bypass or automatic Apply.
Private full checklist/repro: artifacts/diagnostics-final-audit-rc42-20261211-01/AUDIT.md.


## Installed latency results closeout · 2026-12-11

Protected rc.42 source ccf16ab8bdade6c8b210edd5be6959b29e260373 installed with
zero manifest hash mismatches; collector/sensors/runtime unchanged, protected backup
retained. Full safe1786/1786, focused82/82 passed; no skipped cases. Native boundary
Gemini source pin explicitly reviewed for this owner-approved optional latency scope.

Actual standalone30.5/30s completed: DPC25876/max410.80us; ISR17983/max122.20us;
faults5; loss/buffer/invalid/unmapped/unknownfault0. ISR50:15855/max100.10us;
ISR67:2128/max122.20us. Both classes retained without scaling/filtering. Result,
real plot and selected17:22:52-53 interval observed; floating latency chat opens with
correct context/suggestions. No Google Send/model reload, no Windows settings/data
mutation. Actual normal UI close135.8s from launch, held UI kernel exit0; broker,
collector, sensor and latency helper kernel exits observed without force (elevated
exit codes inaccessible, not assumed0); fresh noNexalyt-role check, rspLLLStopped/Manual.

Exact LatencyMon same-window numerical calibration remains unqualified. Current
evidence identifies Nexalyt type50 contribution and rules out unclaimed-handler
filter as explanation; reference internals/unequal edges do not justify declaring
all numbers equivalent. Earlier failed timing/undefined receipts preserved. No
additional reference loop imposed on owner. Actual mixed-monitor DPI and real
Google response remain untested. This closes implementation/installed standalone
smoke verification, not all-platform or LatencyMon-equivalence acceptance.
Private evidence: artifacts/diagnostics-isr-comparison-20261211/rc42-final.json.


## ISR scope evidence and compact latency results · 2026-12-11

rc.41/5294206 protected install: real120.7/120s, no loss/invalid/unmapped events,
ISR84128 = opcode50/v2/claimed1:83602(max492.20us) +67/v2/claimed1:526(max20.20us).
Wdf01000 mapped ISR526. Global DPC192788/max603.80us, hard faults4012.
Reference owner301s/allCPUs: ISR460/max197.034970us(Wdf), DPC168488/max622.505952us
(ACPI), faults3605. Earlier35s reference displayed603.505952us(dxgkrnl).
The global Nexalyt ISR peak is confirmed in type50, not67; unclaimed-handler
hypothesis disproved(allReturnValue1). Pinned Microsoft parser registers both50/67
as ISR; published Windows MOF calls50 ISR-MSI. Reference behavior is compatible
with67-only ISR reporting. Do not filter50, scale durations, or declare exact
parity from unequal windows(reference started about2s later and continued longer).
Private raw receipts/limits: artifacts/diagnostics-isr-comparison-20261211/actual-classification.json.
The additional30s UI report was not recovered; observer expired/recovery evidence
and undefined UI receipt retained. Normal cleanup completed about605.5s after UI
launch, beyond600s trial target: timing qualification FAIL, never retroactively
passed. No capture/resource limit increased, no force or Windows/driver/settings
mutation. Reference closed normally and rspLLL returnedStopped/Manual.

Compact result UI now emphasizes a qualified local conclusion, safe first test,
verification/navigation and observed time plot. Plot uses real bin offsets/gaps
and auto-labelled us scale, not a health/FPS score. Source/detail panes collapsed;
all driver/process/CPU tables retained with separate nullable DPC/ISR maxima;
legacy per-row separate peaks remain unknown rather than invented. Overall ISR
still includes MSI. Counts/timings/guard/session/source APIs unchanged.

Optional floating Gemini now has its own bounded RAM-only latency conversation,
reviewable numeric/driver context without PID/creation identity/nonce/path, selected
time range and source-quality flags. New-chat clears only that scope. Same fixed
Google transport/no tools/no automatic request; only explicit Send transmits.
Prompt separates50/67 and rejects peak=culprit, health/FPS/input-latency inferences.
Focused82/82 and full safe1786/1786 checks passed; supplied-data render reviewed at740/425px. Final protected rc.42 deployment pending; no new native parity claim.



## ISR classification investigation · 2026-12-11

Owner requested explaining the LatencyMon ISR disagreement, fixing only a proven
Nexalyt defect, no forced matching, guard/Windows unchanged. The existing ISR
callback now records aggregate opcode/version/ReturnValue classes, maximum16rows,
in the same schema3 report. Older reports default to unknown/no classification.
Every valid ISR handler still contributes to the original global/module/CPU/bin
counts and QPC elapsed timing, including unclaimed handlers. ReturnValue is the
documented Boolean interrupt-claimed flag; it is NOT a filter. Unknown classes
still count and stop at the fixed classification bound with Limited/partial.
Wire96KiB/event1M/map4096/time/resource/session/trust guards stay unchanged.
No raw event retention, address/path export, new API/provider/import/dependency,
foreign trace control, clock multiplier or reference settings change.
Primary semantics: https://learn.microsoft.com/en-us/windows/win32/etw/isr
Old/new exact kernel-reader pin and scope: artifacts/diagnostics-isr-comparison-20261211/boundary-isr-review.json.
Focused42/42 and full safe1780/1780 supplied-data tests passed; installed comparison pending.
This adds evidence to determine the cause, not a premature correction or parity claim.


## rc.40 installed postflight · 2026-12-11

Local rc.40+58c6e255958dddc481b4c445d8872ee8e0c21a46 installed from the clean,
safe1778/1778-tested checkpoint. Protected updater completed21fixed files with
backup; installed manifest hash mismatches0. No Nexalyt/helper/LatencyMon process
remains. Reference rspLLL isStopped/Manual. Evidence:
artifacts/diagnostics-installed-rc40-20261211/local-update-result.json and
installed-postflight.json. Native backend/guards unchanged from rc.39 real2/5min,
operator-stop and active-close trials; rc.40 fixes stale Coverage display only.
No new native trial is inferred from deployment. Numerical LatencyMon agreement
remains unresolved and real mixed-DPI migration unavailable. NOT final acceptance
of latency accuracy or the whole Diagnostics tab. Next priority: event/opcode-level
comparison to explain the ISR discrepancy, without speculative scale/filter fixes.


## Installed long/stop/active-close qualification; reference disagreement · 2026-12-11

Correct rc.39, source2cb108f, installed with protected backup/hash-checked manifest.
Safe full gate1777/1777 passed before actual tests. Real120.4/120s and300.5/300s
captures completed with no lost events/buffers, no invalid/unmapped routines.
5min:277437DPC/187120ISR/116hard faults, peakDPC1288.00us/ISR114.60us,10s bins.
Own held helpers exited after each report. Operator Stop at6.8/300s returned
Cancelled/partial and the helper exited. No guard was loosened.

Final independent active-close case: UI7108/broker16864/helper14340 were held by
a read-only observer before confirmation. Helper started09:32:59.651Z; owner chose
StopAndClose while active; all three kernel exits observed09:34:04.220Z and fresh
inventory empty. No forced termination. External exit-code properties unavailable,
not fabricated as0. Earlier observer expiry/empty follow-up remain preserved;
the final independently observed case supplies the missing active-close evidence.

5min observed average CPU: UI0.387%, helper0.022% of20logical processors; peak
private UI94.73MiB/helper34.39MiB. UI resize/control inspection was part of this
interval, not a stationary idle benchmark. 2min UI/helper peaks103.74/35.04MiB.
Actual125%DPI max/restore and roughly1400/1000/850px windows inspected: controls
reachable, cards wrap, narrow content scrolls. Inactive100/125/150/200% renders
also passed; one-display machine cannot qualify mixed-DPI monitor migration.

LatencyMon7.31 stopped report supplied by owner:303s/all20CPUs, DPC177124,
ISR1095, hard faults627, DPCmax563.514137us(dxgkrnl), ISRmax184.994048us(Wdf01000).
Overlapping Nexalyt120.4s: DPC160616/ISR69184/faults273, max443.10/431.30us.
Numerical parity NOT QUALIFIED: containing but unequal windows do not explain
the lower reference ISR maximum/count. All CPUs confirmed. Reference reports
WMI250/registry2688MHz with frequency warning; causality not established. Reviewed
TraceEvent4.0.2 converts QPC elapsed end-start to ms, then Nexalyt to us; ISR hooks
opcodes67/50. No arbitrary multiplier/filter/threshold introduced to force agreement.
Per-opcode/event-level comparison is still required to isolate the discrepancy;
aggregate reports do not identify which consumer excludes/reclassifies events.
Do not claim equivalent input/interrupt-to-process latency, audio/FPS verdict or
whole-tab final acceptance. Reference closed normally; rspLLL returnedStopped/Manual,
signed installed driver hash unchanged; no service stop/security/BIOS/OS/DPI change.

UI follow-up clears previous Coverage numbers when starting a new measurement,
including failed preparation. Prior conclusion keeps its existing explicit
"previous result" caption. Focused regression1/1 and full safe1778/1778 passed,
0fail/skip; native collector/protocol/controller/guards unchanged. rc.40 local
UI update preparation follows this source checkpoint, not yet installed here.
Private evidence: artifacts/diagnostics-installed-rc39-20261211/actual-result.json,
reference-comparison.json and preserved process/UI text; full-coverage-fix.trx.


## Bounded long latency capture and reference plan · 2026-12-11

Owner requested remaining reference/long/close/DPI work and separately approved
using the existing signed LatencyMon7.31 driver, without installing/updating it or
changing Windows settings. One display/same scaling is available; real mixed-DPI
monitor migration remains unavailable rather than changing host DPI.

Implemented fixed30s/2min/5min presets through an authenticated five-byte start
command and schema3 result. Existing1/2 reports stay constrained30s. Completion
and read timeout follow selected preset; wrong-duration responses rejected.
Timeline1/4/10s buckets preserve all accepted global counts and maxima. Long CPU
data keeps representative actual averaging windows in later buckets, within the
same128-row budget. No resource/event/wire/map/trace-buffer guard was increased.
No new native import/source/dependency or foreign session control. Exact review
and old/new pins: artifacts/diagnostics-long-reference-20261211/boundary-duration-review.json.
Focused52/52 passed; the earlier DPI fixture failure is retained in long-focused-2.trx
(fixture selected the newly added duration control rather than time control;
fixed selector targeting, no assertion removed). Full gate and installed long/
reference/combined-close evidence pending at this source checkpoint.

Reference already installed: C:/Program Files/LatencyMon/LatMon.exe7.31,
SHA256104E9667F88EDBD42944D1C9F5AC33E6BEF3700BDE2A780E905262E1506398FB.
Installed system rspLLL64.sys hash matches signed package driver
CD01F94745EA919F33AB4CC52B0B272D63E7F9A404597B18F7774A0E81F6E0FC.
Driver was Stopped/Manual before reference launch, Running afterward; reference UI
is still idle before explicit Start. No driver installation/security bypass.
Plan: one bounded overlapping reference trial, compare only DPC/ISR execution,
driver/count/fault observations in the admitted intervals; record unequal window
edges, startup effects and observer overhead. Interrupt-to-user-process is a
different driver-assisted test and is not inferred from ETW execution times.
No synthetic equality or universal audio/FPS verdict. Then bounded5min/cancel/
close cases with unchanged guards and ordinary cleanup, preserving partial runs.

## Post-owner close check and measurement limits · 2026-12-11

Owner reported choosing StopAndClose. Fresh process inventory is empty for all
Nexalyt roles; no UI/broker/Live/sensor/latency helper remains. No forced termination.
The previous held observer ended before this owner action (its false exit flags
are preserved, not overwritten). Current absence confirms no remaining process,
not an independently observed exit code or foreign ETW/session inventory.
Active-capture StopAndClose is still not qualified: that capture had already
completed before modal confirmation. Operator Stop and ordinary Close have
separate real evidence. Do not label the combination passed by inference.

Current ETW is useful DPC/ISR execution, module/CPU attribution, hard-fault count
and bounded CPU/timeline observation. Valid protocol, units/calculation fixtures,
zero loss in a finite installed run are not independent accuracy calibration.
It does not implement interrupt-to-user-process dispatch latency or LatencyMon
parity. Reference: https://www.resplendence.com/latencymon_interrupt2process
and https://www.resplendence.com/latencymon (reviewed2026-12-11). No third-party
measurement tool or driver was installed/run. Remaining qualification: independent
measurement comparison, longer intermittent-issue coverage with unchanged guards,
active-capture combined close, actual mixed-DPI monitor transition, endurance and
broader Windows/machine compatibility. Functional read-only diagnostics candidate
is usable; final equivalence to LatencyMon/full product acceptance is not claimed.
Evidence: artifacts/diagnostics-installed-rc38-20261211/post-owner-close.json
and actual-result-after-owner-close.json; installed code remains486bc3a/rc.38.

## Installed rc.38 measurement / UI checks · 2026-12-11

Installed1.0.1-rc.38 is code486bc3a; all installed manifest entries match.
Full real ETW:30.5s, DPC222.10us/20,976, ISR98.00us/16,112,8hard faults;
0lost events/buffers/unmapped routines/unknown faults/invalid events. Returned
through production nonce/peer/report validation with SessionStopped and zero
helper exit required before presentation. Separate Stop:14.5s partial result,
helper kernel exit observed. Live/sensors drained before ETW; no automatic resume.
External500ms observer retained process objects and observed helper/UI exits.
During the full helper interval, UI+broker+helper averageCPU0.440%, peak sampled
combined private143.30MiB, helper28.13MiB. Across three rc.38 captures average
CPU0.383–0.440%, peak private151.08MiB, largest short CPU sample2.087%; no
resource-limit result. These are finite samples, not endurance or accuracy parity.
Elevated path/exit-code fields were inaccessible externally; no values invented.
Dark controls, actual timeline selection/readout update and populated driver
table verified. Current-screen maximized/restored and prior rc.37 narrow view
observed;100/125/150/200% supplied-data rendering passed, not actual mixed-DPI
monitor migration. First rc.38 UI+broker exited normally, no process killed.
Active-capture StopAndClose remains pending manual qualification: automation
activates the parent rather than controlling its modal. User has been asked to
select StopAndClose; these unsuccessful automation steps remain inconclusive.
Evidence: artifacts/diagnostics-installed-rc38-20261211. No repairs, tweaks,
Windows display/security changes, driver installation, global ETW stop or upload.

## Installed Windows diagnostics qualification · 2026-12-11

Owner authorized updating the installed app and real ETW/resource/stop/close/DPI
checks, without Windows repairs/tweaks. rc.37 (efe50dd) was installed with held
candidate hashes, baseline comparison and a protected rollback copy. It added
the missing fixed eleven-file latency payload; collector/sensors/runtime unchanged.
Real full capture returned a validated 30.3s report (DPC263.70us, ISR87.80us,
12hard faults). Stop returned a 17.0s partial report. Own helper completed before
the close-dialog confirmation; normal UI exit and absence of Nexalyt processes
observed, no kill. Cancellation during close is still pending qualification.
External observer path access to elevated helpers was partial, not a resource PASS;
raw failures retained. Current-screen maximized/restored/narrow layout observed.
White default latency selector/disabled-button surfaces were found and fixed using
scoped product templates. Added 100/125/150/200% supplied-data DPI render coverage;
this is not actual monitor migration. Updated installed presentation and remaining
resource/close evidence will be qualified in rc.38, not inferred from rc.37.
Source gates: focused29/29, full safe ReleaseReview1772/1772 (0failed/skipped),
0build warnings/errors, website21, packaging27, source inventory488.
Evidence: artifacts/diagnostics-installed-rc37-20261211. No user data deletion,
Windows settings change, global ETW cleanup, driver installation or Google request.

## Windows diagnostics final source audit · 2026-12-11

Owner requested another complete UI/backend/workflow review and fixing useful
gaps rather than adding speculative features. Fixed:
- Valid nonzero selected Kernel-Power41 BugcheckCode now preserves Stop-error
  evidence and raises attention appropriately; zero/malformed codes do not.
- WHEA17/19 corrected warnings remain visible for follow-up without being
  automatically graded like uncorrected/fatal records. Recent crash/storage
  evidence still retains higher priority. No cause or device fault is inferred.
- Primary Windows-repair navigation requires a valid read window and an
  applicable event in the last24h. Historical records remain accessible.
- Empty filtered lists expose a clear-filter action instead of silently hiding
  findings. Two-way WPF collection resets cannot discard finding/time selection.
- Ordinary status updates no longer recreate result collections. Assistant
  context is refreshed on read completion, without Google calls/context expansion.
- Advice and assessment explanations now match the actual controls/rules.

Interpretation references: [Microsoft Event41 guidance](https://learn.microsoft.com/en-us/troubleshoot/windows-client/performance/event-id-41-restart),
[WHEA processing](https://learn.microsoft.com/en-us/windows-hardware/drivers/whea/error-processing),
[Microsoft-hosted WHEA19 event example](https://learn.microsoft.com/en-us/answers/questions/3300056/whea-logger-event-19-a-corrected-hardware-error-ha).
These are local interpretation changes; no new reader, field, channel, dependency,
native source pin, privilege, Windows change or external request was introduced.

Focused final79/79 and build0warnings/0errors. Evidence:
artifacts/diagnostics-final-audit-20261211. The failing selection-reset regression
is retained in focused.trx; its cause was fixed, not removed or weakened.
Final ReleaseReview 1771/1771, zero failed/skipped; build0warnings/0errors,
website21, packaging27 and exact source/preflight488 passed.
Actual installed update, ETW/UAC/source parity, overhead/cleanup and mixed-DPI
qualification remain as recorded in the preceding section. This audit does not
convert those pending checks into passes or add an overall machine-health score.
Recommendation: qualify the installed workflow before further feature expansion.

## Windows diagnostics compact arc UI · 2026-12-11 · source implemented

Owner selected the compact visual mockup and requested the real WPF page,
evidence-derived assessment and fewer unnecessary missing-source states.
Implemented the responsive arc, conditional primary action, recheck, expandable
detection/advice/technical evidence, retained assistant and all latency tables.
Motion runs only during the explicit log read or result transition, respects
Windows animation settings, and stops when hidden/unloaded/disposed. No idle timer.

Windows conclusions now use completed, fresh System/Application metadata queries
independently of Live, CPU/RAM and the optional 30-second latency measurement.
Green means no supported issue in that query window, not full machine health,
hardware strength, malware-free status, clean storage or guaranteed smoothness.
Missing/clipped optional operational channels retain their own typed coverage and
do not erase completed core results. Missing core data, failed refresh and stale
windows are not green. Positive historical findings survive with their timestamps.
Unavailable optional resource values are not replaced with synthetic numbers.

The primary repair recommendation appears only for applicable Windows findings,
opens Maintenance.ShowSection(0) -> RefreshHost/Sections[2], and never starts repair.
Recheck retains evidence and restores the scan action. Application/hardware-only
findings keep their appropriate tools. Navigation clears a prior manual-tools
overlay. Changing the next 1/7/30-day query does not relabel the preceding result.

Bounded backend retained: four fixed channels, 500 records/channel, 8-second log
budget, selected metadata/provider/ID filters; separate owned 30-second ETW helper,
validated timeline/CPU windows and temporal correlation. No universal latency
threshold, causal inference, all-Windows scan claim or relaxed resource guard.
Reader change only adds per-channel completion/invalid-metadata accounting; exact
review and updated canonical-LF source pins are in ADR0017.

Evidence: artifacts/diagnostics-ui-20261211. Focused final 75/75, no skipped cases;
inactive supplied-data WPF content and render checks at 360/640/1200 logical pixels.
First complete ReleaseReview 1765/1765, website21, packaging27, source allowlist488.
Final complete ReleaseReview: 1767/1767, zero failed/skipped; build zero warnings/errors,
website21, packaging27 and source/preflight488 passed after the final navigation/range fixes.
A focused BAML NameScope cache race was retained in focused-final.trx; new WPF
fixtures now run nonparallel like the existing UI fixture classes. No assertion,
warning, safety guard or failing case was removed to obtain a pass.

No installed update, actual ETW/CPU-process/event-log acquisition, UAC, computer use,
Google request, user-data cleanup or Windows configuration change performed.
Real installed capture, source parity, resource overhead, lifecycle/cleanup,
multiple monitors/DPI and other Windows configurations remain qualification work.
No merge, push, product-release replacement or full product acceptance.

## Diagnostics depth backend · 2026-12-11 · UI selection pending

Owner requested completion of local conclusions, shared-time correlation, wider
Windows logs and in-app tool routes. Implemented and safe-tested; actual UI layout
and styles stay byte-identical to the preceding checkpoint until mockup selection.
Three chat-only alternatives: Điều tra, Gọn, Theo thời gian. Mock data is labelled;
local selection/state/actions were checked without browser or native app access.
The new conclusion/timeline view-model properties await the chosen UI bindings.

Added Schema2 bounded one-second DPC/ISR/hard-fault timeline and process CPU average
windows. Separate CPU sampling uses PID+creation identity and repeated identity
validation, max512 observations/cooperative200ms admission budget, two-second
schedule, top8 retained rows per interval and explicit partial coverage. At most
one read task; ETW stop/resource monitoring does not wait for a Windows process
query. Own-session stop precedes pending CPU task drain and confirmed helper exit.
UTC discontinuities disable UTC linking; CPU averages retain their real windows.
No universal latency threshold, inferred instantaneous CPU or blame from timing.

Four fixed log channels: System/Application/TaskScheduler Operational/UpdateClient
Operational. Presets1/7/30days, max500 per channel, existing8second budget; no
Security log, arbitrary query, enable/clear/elevation or raw payload. Added service,
task, DNS and update groups with provider/channel checks. Display subject is a leaf;
opaque full-name grouping separates equal task leaves without retaining raw paths.

Local conclusions provide meaning/evidence/next step/verification/limits. Actions
navigate to existing Overview/Hardware/Windows tools/Services-Tasks/app management;
no automatic repair, disable, uninstall or policy change. Keep detailed monitoring
in Overview/Hardware, repairs in Maintenance, administration in Advanced and game
frame diagnosis in Gaming Lab. Do not add duplicate managers or a health/FPS score.

Verification: full safe1758/1758, zero failed/skipped, build0warnings/errors,
website21, packaging27, source preflight486. Safe gate explicitly excludes real
Power Plan mutation and discloses formatting debt. Earlier failures/lock collision
remain in artifacts/diagnostics-depth-20261211; final sequential gate and fresh TRX
are verify-final.log/full-final.trx, scope in result.json. No testhost was killed.

Installedrc.36 unchanged. No real ETW/CPU/log read, UAC trial, CUA, Windows change,
user-data deletion or application cloud request. Real installed source accuracy,
resource usage, stop/parent-death/power behavior and DPI/layout remain unqualified.
This closes the backend code/fixture increment, not full real-world acceptance.
See [ADR0017](docs/adr/0017-isolated-windows-latency.md) for source/identity/protocol/guard review.


## Windows diagnostics and latency · 10–11/12/2026 · code/fixture only

Owner approved a separate TraceEvent ETW helper, explicitly not real measurement.
The later instruction requires this page to start analysis/log reads/measurement
only from explicit buttons. Implemented Chẩn đoán Windows with a Chưa kiểm tra
landing, Windows/app findings, category/search, evidence and specific in-app tool
destinations. Constructor, Loaded and tab switches do not analyze, read logs,
request UAC or start ETW. Reopening this page does not auto-refresh results.

Độ trễ hệ thống has an explicit30-second action, same-account UAC helper transport,
DPC/ISR driver/CPU aggregates and hard faults by separate process instances.
Pause/stop/drain, close/power cancellation, lost events/buffers, resource limits,
unknown attribution and bounded partial reports are implemented. There is no
proprietary LatencyMon binary/driver, interrupt-to-process emulation, automatic
Windows optimization or automatic Google upload. Game frame diagnosis remains
in Gaming Lab, with selected-spike Windows event correlation moved there.

See [ADR0017](docs/adr/0017-isolated-windows-latency.md) for the exact source/native/dependency review and limitations.
Source checks admit exactly482 files. TraceEvent4.0.2 and effective transitives are
locked; advisory lookup found no known vulnerable packages at lookup time. The
helper publish was checked for its eleven managed product catalog files, pinned
runtime and disabled .NET startup hooks. Optional native/symbol/COM interop assets
are excluded by the product catalog. This was publish inspection, not execution.

Evidence: artifacts/diagnostics-upgrade-20261210 (earlier failed build logs retained;
latency-focused-2.trx, latency-verify-3.log, latency-publish-check.json and dependency
advisory log). Safe verification explicitly excludes the real Power Plan mutation
fixture; formatting debt is disclosed by ReleaseReview. Final full safe gate:1740/1740, zero failed/skipped; website21 and packaging27.
After the final invalid-clock rejection correction, build remained warning/error
free and targeted diagnostics/latency tests passed36/36. Exact logs/TRX and scope
are retained in latency-result.json; no native measurement is implied.

Installedrc.36 remains unchanged. No real ETW trace, Event Viewer read, UAC trial,
computer use, driver install, Windows change, user-data deletion or application cloud/API request
was performed in this implementation turn. Native startup/stop/parent-death,
accuracy/resources, installed UI and monitor/DPI compatibility remain unqualified.
This is an implemented source/UI milestone, not LatencyMon parity, final system
health acceptance or permission to activate the new source. Advanced Optimization
v1 acceptance and its deferred checklist remain unchanged. No merge/push/release.


## Diagnostics & Recommendations: correctness foundation · 10/12/2026

Advanced Optimization v1 is owner-accepted at7425edf with its explicit deferred
qualification checklist retained below. Work continues separately on
feature/nexalyt-diagnostics-recommendations; no merge/push. Installedrc.36 unchanged.

Fixed demonstrated diagnostics inconsistencies: terminal/paused Live measurements
are excluded from current CPU/RAM/thermal findings and readiness while historical
Windows events and labelled startup health snapshots remain usable. CPU/RAM actions
now open Overview, disk-space opens in-app disk analysis, thermal/health opens
Hardware Monitor; destination-specific labels replace generic grey actions. Disk
advice no longer hands off to Windows Settings. Current crash/storage/hardware and
health evidence sorts before lower-priority load findings, without claiming cause.
System/game selection survives evidence refresh by rule/title; counts distinguish
signs from source limitations and the no-evidence notice. Pending reads disable
conflicting analysis/navigation; dispose is idempotent and late log completion
cannot publish. Missing Gaming Lab context explicitly retains the displayed
session. Vietnamese heading and list scrolling corrected; no substantial redesign.

Fresh focused36/36 and full safe1725/1725 passed, zero failed/skipped, build0warnings/
errors, website21/packaging27, source469/native boundaries passed. The safe suite
explicitly excludes the existing real Power Plan mutation case. Initial test build
failure from modifying immutable measurement properties is preserved; test setup
was corrected without relaxing domain validation. Evidence:
artifacts/diagnostics-upgrade-20261210/result.json, focused-1.trx, full-1.trx/log,
and build-1/2.log. No new dependencies/imports/privilege/source acquisition, actual
Windows mutation, user-data deletion, real event-log read, Google send or CUA.

Diagnostics is NOT closed as a whole. UI review still finds fixed220/270summary
columns and300sidebar, a dominant gauge and coverage percentage, and separate
analysis/log actions that need a clearer compact workflow. Prepare a reviewable UI
proposal before substantial redesign; keep existing sources/actions and distinguish
source completeness from machine health. Installed/all-DPI interaction and live
Google requests remain separate qualification, not inferred from supplied fixtures.

## Owner closed Advanced Optimization v1 · 10/12/2026

Owner accepts the four-tab v1 closeout and requests moving to Diagnostics &
Recommendations. Preserve checkpoint41dc72a and installedrc.36; no merge/push.
Deferred verification checklist (not silently treated as passed):
- [ ] Signed owned Store package removal on an installed build; no developer-mode
      change or trusted-certificate installation without separate approval.
- [ ] Owned service SCM Start/Stop/Restart/delayed-start/Pause/Continue/restore,
      UAC cancellation and helper-exit verification on the installed build.
- [ ] Explicitly consented live Gemini authentication/quota/network/error behavior.
- [ ] Physical DPI/monitor/Windows-version matrix and sustained-use qualification.
Task Run/Stop/Register/Delete/XML/ACL, service account/failure-action/trigger/ACL/
remote editing, verified signers and per-service resource attribution remain
possible future enhancements, not unfinished promises of the accepted v1.
Next scope: audit and repair Diagnostics & Recommendations, preserving guards;
no real Windows mutation, app uninstall, user-data deletion or Google send.

## Advanced Optimization: final four-tab v1 audit · 10/12/2026

Owner requested final source/function/backend/UI/UX review before moving on. Reviewed
all four production tab mappings and mutation/preview/confirmation/readback/recovery
paths. No new blocking defect found in this review. Fresh focused217/217 passed,
zero failed/skipped, covering Storage, uninstall launch/Store/evidence/recovery,
Services/Tasks and WinUtil. Prior whole safe gate1720/1720 remains applicable;
its explicit real Power Plan mutation exclusion is unchanged. No implementation
change, CUA, real app uninstall, user-data deletion, Windows mutation or Google send.
Installedrc.36/source31504160da561e981c1d41e04ca88165e34618b1 independently matches
all520 manifest hashes. Evidence artifacts/advanced-final-review-20261210/audit.json
and focused.trx; preserve earlier failed receipts and scoped successful trials.

All four tabs have real production actions, not presentation-only: Storage selected
file/folder preview/Recycle/permanent effects; Win32/MSI interactive vendor and
current-user Store removal plus evidence-bound post-uninstall Registry/file/empty-
directory cleanup/restore; eligible third-party service configuration/runtime and
task Enabled/restore; complete pinned original WinUtil actions through its host.
Uninstaller wizard uses bulk batch paths, not the legacy40-file single-plan helper.
Tree/filter/map/result synchronization, stale-state rejection, row virtualization,
responsive layouts and consent/confirmation boundaries remain covered by fixtures.
Startup remains in Maintenance; no duplicate startup inventory restored here.

Close the supported-v1 implementation scope and move to another area; this is not
100percent Windows/runtime/commercial acceptance. Remaining qualification backlog:
signed Store fixture removal (owner-deferred), installed real SCM runtime/delay/
pause/resume/restore and UAC edge cases, live Google auth/quota/network behavior,
physical all-DPI/OS/endurance. Task Run/Stop/Register/Delete/XML/ACL and advanced
service account/failure-actions/trigger/ACL/remote editing are outside current v1.
No guarantee of whole-Registry/all-app residue ownership or measured FPS/RAM gains;
local recommendation coverage and scan/backup quotas stay explicit. Optional future
signer verification and per-service resource attribution do not block this v1.
Git checkpoint records audit only; no branch merge/push/release or feature addition.

## WinUtil installed rc.36: UI and normal-close qualification · 10/12/2026

Owner approved updating the installed build and GUI-only WinUtil navigation/close;
no actual tweak/install/uninstall/Windows mutation. Installed1.0.1-rc.36 is clean
source31504160da561e981c1d41e04ca88165e34618b1. All520 manifest file hashes match;
UI-only10-file replacement has rollback backups; collector/sensor payloads unchanged.
Original WinUtil26.11.13 and all original actions remain unchanged.

Actual installed UI reached loading then ready; Install observed, owner switched
Tweaks and Updates and both were visually confirmed. Automation input could not
drive the elevated surface, so manual navigation was used, without Run/Apply.
Owner closed the outer Nexalyt window with Wait; exact tracked UI/admin/WinUtil
processes14888/18680/16744 all exited and no Nexalyt/WinUtil windows remained.
No forced termination, real app uninstall, user-data deletion or Windows action.
Live was paused before the WinUtil inspection. Other three surfaces and a full
real resize/DPI matrix were not individually qualified this session; prior harmless
336offscreen combinations remain fixture evidence, not actual machine coverage.

Prior safe gate1720/1720, focused29/29, website21 and packaging27 remain applicable;
no source implementation changed during installation qualification. No blocking
integration defect reproduced. Close WinUtil v1 embedding work and proceed to
another area; this is not a claim that every original Windows operation is safe or
executed on this machine. Evidence artifacts/winutil-installed-rc36-20261210,
including actual-result.json and protected installed update backup. No merge/push.

## WinUtil close/status isolation: final code and fixture review · 10/12/2026

Owner authorizes the remaining WinUtil timeout/close fix and branch review, keeping
original WinUtil, no Computer Use or actual Windows mutation. Original26.11.13 is
still byte-identical E9D05A59D564B4FBB61FCFA1A594504A0F81E8D27C787119E72A99B57DDBE66D.
Generated hosted SHA256015D0625D25F7E1984A44D4F730CD9467EDE11723152C469F3CC4B7B7942DCC8.
No original install/uninstall/tweak/config/update/ISO/AppX/Undo logic changed, no
feature/handler removed. Earlier original-operation semantics and runtime caveats
remain; preserve the distinction between source/fixture proof and Windows effects.

Fixed demonstrated embedding defect: optional status timeout retired the shared
close pipe. Status now uses its own fixed-suffix pipe, CurrentUserOnly/same nonce/
exact held child PID verified with existing peer checker. Optional connect5s,
frame2..4096bytes/read5s; timeout/EOF/JSON/schema/length fault retires status only.
Control carries fixed close1/2 only, serviced before status. No new native import,
package, dependency, privilege route, process termination or action dispatch.
Initial oversized-status fixture exposed InvalidDataException escaping the old
catch category; explicitly handled, with schema regression added. Failed receipt
preserved; no failed test removed or bypassed.

Control UI waits remain5s/cancellable, but do not cancel the sole admitted one-byte
reply drain. Only one command remains in flight; repeated requests reuse it,
without an unbounded queued-exchange chain. A declined old Wait is drained before
a new Stop is admitted. Accepted close is sticky so a subsequent click cannot send
a duplicate while the process drains. True broken control/invalid ack still fails
closed; parent retains the exact process until normal exit. No false job-success,
forced kill, blanket timeout relaxation or abandonment. UAC/error footer text also
matches the visible startup result. A permanently unresponsive external operation
still cannot be promised instantaneous safe termination.

Final branch review: six original surfaces/catalogs/functions/handlers remain;
VI/EN navigation, readable scrolling at small sizes, stacked update cards, palette
choice, exact-session bounded log tail and reparse guards remain. Existing shell
wait/stop/keep-open flow retains Live/recording/benchmark/maintenance safeguards.
Read-only status cannot admit a mutation or change CanManage. No fresh UI redesign,
new optimization feature or changes to original security/Windows controls.

Focused29/29 passed: real5s optional timeout for both close modes; invalid/truncated/
oversized/schema frames; >5s close reply accepted/declined; cancel/delayed replies;
separate supplied UI runspace parent-close with child-exit assertion; upstream
whole-blob preservation; exact log tail; hidden native embedding and336offscreen
viewport/tab combinations. All children/payloads/data are owned and harmless;
no UAC/real WinUtil action/data deletion. Complete safe gate1720/1720 passed,
zero skipped/failed, zero build warnings/errors; website21, packaging27 and exact
469source manifest/pins passed. Final diff check clean. No remaining blocking
defect identified in the reviewed embedding/fixture scope; WinUtil v1 code work
may close and move to another area, retaining the installed/runtime caveat below.
Installed build remains rc.35, unchanged. Actual updated installed/elevated WinUtil
appearance, external installers and Windows effects are not newly qualified.
Evidence artifacts/winutil-close-fix-20261210. No merge/push.

## WinUtil embedding/presentation update: supplied-fixture scope · 10/12/2026

Owner explicitly retains the pinned original WinUtil and authorizes embedding/UI
repairs only; upstream logic may change only for a demonstrated defect. No Computer
Use, actual elevated WinUtil, real tweak/install/uninstall/ISO/AppX operation,
Windows setting or user-data change in this increment. Installed rc.35 is unchanged.

Upstream26.11.13 remains byte-identical:
E9D05A59D564B4FBB61FCFA1A594504A0F81E8D27C787119E72A99B57DDBE66D.
All207original functions, catalogs and handlers retained; generated hosted script
1220CEC52B1A7817D57C59D6D09C6D1901F9E1B2000B3702F868978DCB39FAA4.
Reversible embedding-patch test proves the original entire blob remains intact.
No changes to original AppX, update reset, USB, third-party download or Undo logic;
those audit findings remain original semantics/unqualified effects, not silently
"fixed", locked or claimed safely reversible by the host.

Existing current-user owned pipe gains fixed command3 for read-only session/job/
queue/log-basename status (2..4096byte frame, schema1,5s timeout). It shares the same
serialized acknowledgement ownership with close commands1/2; cancelled waits drain
their admitted reply before any next close. No host script/action dispatch and no
new native imports/dependencies/process-kill/Windows privilege route. Startup over
30s gets a clear slow-start message, stopped spinner and no duplicate launch; a
failed handshake retains ownership while the exact child exits, without abandoning
or forcibly terminating it. This does not promise a hard deadline for an unresponsive
real elevated process. Original wait/stop modes and maintenance exclusion retained.

Footer reports actual idle/job/queue rather than implying the entire open session
is running a tweak. Log viewer uses only this session's validated basename; no
newest-file guess or old-session fallback. Snapshot is bounded256KiB/128Kcharacters,
shows tail, validates reparse ancestry and preserves UTF-8. No upload/export added.
Dialog fits work area. Original Undo/default limitations remain visible in scope.

Presentation keeps native DPI sizing and readable authored text/hit targets rather
than globally shrinking the entire canvas. Scrollbars provide access below minimum
size; update profiles stack below1050DIP. Duplicate child minimize/maximize controls
collapsed (same actions remain in Nexalyt shell); workspace Close retained and
named. Added explicit Nexalyt palette choice alongside original Auto/Dark/Light;
OS auto theme does not override it until the user chooses Auto. VI/EN host choice
translates navigation/main static labels only; package IDs, commands, user/catalog
values and technical descriptions remain original. UTF-8 BOM corrects PowerShell5.1
adapter-file parsing; initial failed fixtures retained.

Focused21/21 passed after encoding correction, including actual supplied pipe/
separate UI runspace, both close modes, cancellation/status reply ordering, exact
session log tail, upstream preservation and336offscreen viewport/tab combinations.
Full safe gate1712/1712 passed (no skips), zero build warnings/errors;
website21, packaging27 and exact469source preflight passed. Final diff check clean.
Optional standalone VI-only rerender via Windows PowerShell -File was denied by
its execution policy; receipt retained, policy not changed or bypassed. The passed
suite still checks VI named labels and336offscreen viewport/tab combinations via
its existing supplied-state runner. No standalone VI render success is claimed.
Evidence artifacts/winutil-layer-fix-20261210.
No installed-build appearance or real WinUtil operation claim; no merge/push.

## rc.35 installed closeout: Live and real task operations qualified · 10/12/2026

Installed1.0.1-rc.35 from clean59ad72b859ccb336bab4d622998a1f59b91b5b60;
all520manifest hashes verified. UI SHA256
32D6C4B95445E34EC3CA74E70B5EFA875DFA8E975B4639F0145C9D5ACA5EB720.
Exact17UI/collector/manifest update; backup update-backups/live-tasks-fix-20261210/rc35.
Sensors/runtime/driver unchanged; no real user data or Windows setting changed.

Owned fresh83aedfe5143248df9bec5203eaf4a440 trial actually completed (exit0):
ordinary User with unquoted executable and administrative Builtin Users Group
with quoted executable disabled and recovered via production ViewModel/executor/
journal. Definitions unchanged, no task ever run, disabled decoy unchanged. After
exact original raw XML/Enabled/probe hash checks, only3owned tasks and their empty
unique scheduler folder removed. Probe/manifests and failed earlier attempts kept;
no existing ACL repaired. Read-only full real inventory before/after:176/176,
zero definition or Enabled changes. CLI and broker/helpers exited normally.

Actual UI continued8 ->57 ->121 ->176 tasks,0unread, complete. Eligible filter
returned5rows (three Google user tasks, NVIDIA App SelfUpdate and OEM Software
Update Application); selection and filter survived continuation. NVIDIA selection
showed enabled Tắt tác vụ… and Cần quản trị, without pressing apply. Windows/
security/unknown metadata/unsupported principal or state remain guarded; this is
an evidence-based filter, not a blanket unlock or automatic optimization advice.

Actual rc.35 Live stayed measured for00:02:41 with CPU/RAM/disk and later CPU/RAM
sensors. No deadline interruption reproduced. Pause switched to Đã tạm dừng and
all measurement helpers absent; normal X then left no installed process. No forced
kill, restart loop, synthetic production values, relaxed deadlines/CPU/RAM guards,
Google or report transmission. This is finite current-machine qualification,
not universal timing/root-cause proof,8h endurance or commercial release sign-off.

Core full safe gate1709/1709 passed, zero warnings/skips, website21/packaging27.
A subsequent fixture-only quoted-command isolation assertion was rebuilt and14task
tests passed; source469/pins preflight passed. Source checkpoints15efe09/59ad72b,
no merge/push. Evidence artifacts/live-tasks-fix-20261210/rc35/qualification-result.json.
The requested Live + third-party task functional fixes can close in this qualified
v1 scope; retained guards and broader release/endurance obligations remain explicit.

## rc.34 real Live and owned-task evidence; quoted-path follow-up · 10/12/2026

Installed rc.34 from15efe091c39314d03cd8d2005e8a28a3ce7150ed, all520hashes verified;
UI7CF53D5681BAE1198149E008EDC29E1C3ABF87BBA2347BA3EAD2A7D2B9BFC04A.
Exact17UI/collector/manifest update; sensors/runtime/driver unchanged, backup kept.
Owned User and administrative Builtin Users Group tasks actually disabled and
restored through production ViewModel/executor/journal/recovery on the installed
build, process exit0. Both XML definitions unchanged, never run, disabled decoy
unchanged. No triggers, demand start false. After same-manifest hash/state checks,
only3owned tasks and their unique empty scheduler folder removed; protected probe
and manifest preserved. Earlier setup failures (missing-folder exception mapping)
retained; no existing directory ACL repaired or existing task overwritten.

Actual normal Live reached00:01:16 with CPU/RAM/disk and later CPU/RAM sensor
readings, without the rc.33 timeout. Pause removed collector/sensor helpers; UI
then closed normally, no installed process remaining. Finite success only, not
proof of root cause/all hardware/endurance. Same deadlines and resource guards.

Actual task UI revealed a second blocker after GroupId support: already quoted
Exec.Command was quoted again for publisher/path parsing. Follow-up normalizes
exactly one quote pair, rejects malformed/interior quotes, controls, arguments,
UNC/relative/non-exe paths; same method used by administrative trusted-path checks.
Raw XML hash unchanged. New installed qualification will exercise quoted Group
and unquoted User commands. Do not close Tasks based only on owned unquoted proof.
Evidence artifacts/live-tasks-fix-20261210. Core follow-up full safe gate1709/1709,
website21/packaging27 passed, zero warnings. Later fixture-only exact quoted-command
assertion rebuilt and14task tests passed; source/pins/469manifest preflight passed.
rc.35 installed quoted/unquoted roundtrip and actual eligible UI remain pending.

## Live / third-party task fix: automated gate passed, installed qualification next · 10/12/2026

Owner explicitly scopes Live repair plus real operations on separately owned tasks;
Windows/security guards stay. Builtin Users GroupId S-1-5-32-545 is now eligible
only through the administrative route, with exact definition, trusted executable
ancestors and owner/writer DACL checks. Everyone/Authenticated Users/custom groups,
Windows/Microsoft/security and unsupported/running tasks remain guarded.

Live prepares the bounded fixed JSON metadata graph inside existing bootstrap
budgets, before measurement exchange. Full-wire/decode failure stages are separated.
No synthetic production data, retries, deadline/resource relaxation, new imports,
packages or native sources. rc.33 timeout root cause remains unproven until the
new installed UI AND collector qualify; do not infer runtime success from fixtures.

112 focused tests and complete safe gate1708/1708 passed (no skips), zero warnings;
website21 and packaging27 passed. Explicit real Power Plan test remains excluded
by the disclosed safe scope. Source manifest469 unchanged. Exact reviewed boundary
pins updated; evidence artifacts/live-tasks-fix-20261210. Existing rc.33 UI closed
normally by X; no installed process remains, no force kill. Next: clean checkpoint,
rc.34 UI/collector catalog update, normal Live observation, owned user/admin task
disable/recovery with inert no-trigger/no-demand-start fixture and unchanged decoy.
No actual user task, Windows setting, Google/report transmission or real data change.

## rc.33 installed observation: closeout remains conditional · 10/12/2026

Installed1.0.1-rc.33 from clean7428382adefc42351453015600ab44bcc14c4ca3;
all520manifest hashes verified. UI SHA256
61ABBF8C334B691225AE9CA98B62462EF3327E533C2E3639070DF94C19C79A1A.
Exact10UI/manifest update, backup under Program Files/Nexalyt/update-backups/
services-audit-rc33-20261210; collectors/sensors/runtime/driver unchanged. Previous
rc.32 closed normally by its X, process exit confirmed, no forced kill.

Actual opening found a new Live interruption BEFORE entering Services:
RequestExchange / DeadlineExceeded / WorkerStage Publish, Sensors NotStarted,
ResourceGuard null, no deployment-failure code. Root cause not established; not
attributed to the services changes or claimed fixed. Error report inspected
locally and declined without sending, sanitized incident retained under
artifacts/services-audit-rc33-20261210/live-incident.json. No Live restart/retry,
deadline/guard relaxation or module mutation performed. This runtime finding
prevents unconditional app closeout despite1706passing automated tests.

Services UI still operated:329read +13unread rows; selected existing ACC Service
only, observed enabled Stop/Restart and absent unsupported Pause/Continue. Window
maximized using its own UI after the report dialog. Tasks continuation actually
progressed8 ->57 ->121 ->176, completed with0unread rows and disabled Continue.
Crucially, the real eligible filter returned0tasks. Existing action/account/path/
state guards therefore leave this machine's Tasks view read-only; fixture support
is not evidence that actual useful third-party targets are enabled. Review and
classify these exclusions before a scoped eligibility expansion and installed
owned-task qualification; do not blanket-unlock Windows/security tasks.

Left rc.33 open on Services with ACC selected and Live failure banner visible.
Zero service/task operations and zero Google/report submission. Full current
feature map, fixes, evidence and honest limitations are in
artifacts/services-final-audit-20261210/audit.json. Priority: investigate Live
failure, then useful target-specific task eligibility plus owned runtime matrix;
verified signer/resource attribution is subsequent depth. UI/code fixture work
can be accepted separately; no100percent/unconditional functional closeout.


## Services & Tasks final audit and clearer controls · 10/12/2026

Owner requested fixing confusing Stop/Pause controls and auditing the complete
Services & Tasks source/backend/UI, with an honest closeout recommendation.
Primary actions remain Start/Stop/Restart. Pause/Continue are now conditional on
accepted control support and applicable current state, named processing pause/
resume, and never shown together. Removed the generic footer; unchanged startup
preview has a specific hint. Narrow-frame menus follow the same visibility rule.

Additional audit fixes: stopped filter no longer includes paused/pending services;
separate paused/pending filters added. Fresh inventory resets the chosen startup
mode to the newly read configuration. Restore confirmation names the actual
runtime/configuration target. Null/malformed profile fields fail with a controlled
validation error. The existing10000-target Gemini boundary now stops full
inventory growth and capture before sending, preserving read results and the
option to filter/select a smaller scope. No new native import, dependency or
system-mutation scope. Private service/task arrays follow analyzer guidance.

Qualification: Release build0warnings/errors, focused62/62, full1706/1706,
website21 and packaging27 passed. Source/archive boundary remains exact469files.
Original build-analyzer failure and evidence preserved under
artifacts/services-final-audit-20261210 (audit.json, focused-1.trx, full.trx,
full-gate.log). Rendered approved-theme supplied10000-row layouts inspected at
425x317 and1100x700; fixture checks also cover680x480/1440x900 and virtualization.

Closeout: code and supplied-fixture functionality verified; not100percent real
Windows/runtime/performance qualification. Windows/security/driver/shared-process
guards remain. Paused service must Continue before Stop/Restart; running/pending
task mutation remains guarded. Tasks support selected Enabled toggle/restore,
not Run/Stop/Register/Delete or XML editing. Profiles are explicit user recipes
max12, not universal optimization presets; delayed BOOL differences use the
individual service preview. Account/password/failure-actions/ACL/trigger editing
and remote administration are outside current scope. Publisher metadata is not
verified Authenticode, and there is no measured per-service resource attribution.

Priority follow-up: exact installed-build owned service/task qualification for
start/stop/restart/delay/pause/resume/restore,UAC cancellation/helper exit; then
verified executable signer/identity and evidence-based resource attribution with
before/after measurement. No FPS/RAM guarantee, blanket disable list or AI auto
apply. Real Google auth/quota/error handling, all-DPI/endurance and serviced-Windows
compatibility remain unqualified. No service/task Windows change or Google
request performed by this audit. Installed update/observation recorded separately.


## Installed Services chat and controls · rc.32 · 10/12/2026

Installed1.0.1-rc.32 from clean source541ed4ff1e3c467c30b3c70f1b2b34bac862bf92.
UI SHA2565BEECAA65E50886CFBA0B2EC53A49CDF5558D47D36C910222900D8FCD3039BA5;
all520 manifest files verified. Exact10-entry UI/manifest update completed,
backup C:/Program Files/Nexalyt/update-backups/services-chat-rc32-20261210.
Collector/sensors/runtime/driver payloads unchanged. Previous rc.31 window was
minimized, restored and closed normally using its own X; process exit confirmed,
no forced kill. Update result/plan/installed verification are preserved under
artifacts/services-chat-rc32-20261210.

Actual installed UI opened through official Computer Use: Services & Tasks
loaded329services plus13 unread rows. Selected one existing application service
only; Running showed enabled Stop/Restart and unsupported Pause/Continue stayed
disabled. Opened startup dropdown and observed all4choices, then Escape without
changing selection or applying. Opened new Gemini chat, observed welcome bubbles,
3issue-first suggestions, collapsed context, persistent composer and unchecked
Google consent. Context518targets/44batches; zero Send/Apply/Start/Stop/Restart
invocations. Left this installed window open on Services & Tasks with Gemini for
owner review. No service/task/Windows settings change or Google request occurred.
Observed UI/enabled state is not a native service-write qualification.


## Windows service controls completion · 10/12/2026

Owner requested completing the service controls after the chat refinement. Added
four startup choices including delayed automatic. Start-type and delayed BOOL
writes are separate durable receipts, each revalidated/read back; partial plans
stop and retain recovery evidence. New fixed System32 ChangeServiceConfig2W
level3/4-byte BOOL binding is reviewed under artifacts/services-controls-20261210/
boundary-review.md. No runtime mutation was invoked during this work.

Start/Stop remain guarded. Pause/Continue use advertised SCM control support;
Restart is a same-service Stop/Start plan with independent verified steps. No
forced termination/cascade. Completed restart is not presented as reversible work;
a partial stop retains state recovery. Matching full configuration and target
state remain required. Exact refresh keeps the target visible if the active
filter no longer matches after a state transition. Small frames expose the
runtime actions through a compact menu; wide frames show the extra controls.
Protected/unread/stale targets remain guarded with visible reasons/tooltips.

Profiles retain their original start-type/Stop schema. A delayed-flag difference
must use the individual service preview; it is not silently discarded when
adding a profile entry. Account/password, failure actions, ACL, trigger editing,
service creation/deletion and shared/system protected services are not added.
This is the ordinary supported service-control surface, not full services.msc
configuration parity. Google was not contacted and Windows service/task settings
were not changed. Verification: full ReleaseReview gate1701/1701 passed, website21 and packaging27.
Final follow-up added explicit partial-plan outcome text and an injectable
same-production coordinator fixture; final Release build0warnings/errors and
focused40/40 passed (no failed/skipped tests). Full evidence before that local
follow-up: full-filter-fix.trx; final coordinator/UI/backend checks:
focused-final.trx, all under artifacts/services-controls-20261210. No real new
service-control invocation or installed-build mutation trial is claimed.


## Conversational Services & Tasks adviser · 10/12/2026

Owner requested a real chat presentation, issue-first question suggestions,
readable answers and optimization-oriented help. The flyout now uses a bounded
RAM-only message timeline, separate user/assistant bubbles, persistent composer,
Enter/Shift+Enter, explicit Stop, new conversation and collapsed context controls.
Suggestions are ordered: investigate slowdown, assess unnecessary background work,
then understand consequences for the selected item. Suggestions fill the draft,
never send automatically. No hardcoded assumption about VPN/Docker usage.

Structured response adds a1000-character reply with paragraph support. It remains
strictly parsed alongside exact review/id and guarded per-item advice. Prompt
prioritizes reducing unnecessary background CPU/RAM and gameplay interference,
asks needs before changes, describes verification/recovery and never invents
measured savings/FPS. Up to3 distinct batch replies are presented; full validated
item results remain in each answer's own expandable, virtualized card. Earlier
cards retain their data; actions only select the current original app row or
focus the reply composer. Unknown/stale/protected guard rules remain unchanged.

Timeline retains at most24 messages/24000 displayed text characters; outgoing
context retains at most4 shortened turns220characters each plus the latest draft,
inside the1000-character projected-needs bound. The user explicitly sends new
chat text; consent is retained during the same open/scope session and revoked on
close, context/scope/inventory changes. A follow-up target must belong to the
currently approved scope; changing scope clears the pending clarification.
No history file, new endpoint/tools/executor, network retry or native API added.

Supplied tests exercise paragraphs, invalid controls/length, independent old
answer cards, timeline cap, visible composer and response rendering at small/
large frames. A real WPF binding error on read-only Run.Text advice properties
was reproduced by expanded-card rendering and fixed using explicit OneWay.
Focused91/91 and full1697/1697 tests passed;0 failed/skipped,21 website and27 packaging checks passed. Evidence is retained under artifacts/services-chat-20261210.
Actual Google/model-quality and service/task mutation qualification is not claimed.
Installed rc.31 remains the prior UI until a separately verified local update.

## Installed rc.31 opened for owner review · 10/12/2026

Local UI update completed normally (exit0), with all520 installed manifest file
hashes independently verified. Installed1.0.1-rc.31/source9a811451e0f801b804f9b49e2b1a02749f6d40ce;
UI DLL SHA2560F9376E236869D16A1FBD634A87FD45998EEEB2C94A86E7913680B48FBE37DDF.
Backup: C:\Program Files\Nexalyt\update-backups\services-gemini-rc31-20261210.
Existing collector/sensor/runtime/driver payloads are unchanged. No process was
forced closed. Preparation/publish/update/hash and full1696/1696 test evidence is
under artifacts/services-gemini-rc31-20261210.

Launched exactly C:\Program Files\Nexalyt\ui\Nexalyt.exe and used native UI only
to open Expert Optimization -> Services & Tasks -> Gemini. Observed maximized
rc.31, a populated342-row service inventory (329 services/13 unread-source rows),
and the right floating adviser with518 loaded service/task targets. Google
consent remained unchecked; no Analyze/Send/Apply/Start/Stop/toggle action was
pressed. No Gemini model-list request or machine-data request was submitted.
Read-only inventory and ordinary product Live were active; this is UI/list-read
proof only, not real service/task write or model-accuracy qualification. The app
is intentionally left open on this screen for the owner.

## Compact Services & Tasks adviser UI / rc.31 preparation · 10/12/2026

Owner explicitly requested updating the actual installed application and opening
Services & Tasks with the Gemini flyout, with no Google data submission or real
Windows maintenance/configuration changes. UI-only refinement shortens labels,
removes repeated introductions, uses Segoe UI12 with a17-point assistant heading,
a solid teal primary action and existing dark surfaces. Consent still names
Google, item count and request count; viewing every technical batch is optional,
not a forced attestation. Model/scope/data remain collapsed and send/stop stay
visible independently of the scrolling content. Existing table/detail layout
and every backend/policy boundary are retained.

Focused90/90 and full1696/1696 tests passed, build0 warnings/errors;21 website and27 packaging checks passed. Gate and installed update
results are recorded under artifacts/services-gemini-rc31-20261210; installation
is not claimed complete by this preparation entry. Candidate is versioned rc.31,
from a clean checkpoint, embeds the exact existing installed collector/sensor
catalogs, and replaces only the9 allowlisted UI files plus package manifest.
The update validates baseline and candidate hashes, protected destination paths,
no running installed processes, retains a unique rollback backup and verifies
every installed hash. No helper/runtime/driver/Windows setting update is intended.

## Services & Tasks Gemini adviser · 10/12/2026

Owner requested a professional needs-aware adviser, then clarified that the main
tab UX must remain simple and Gemini must use an in-app floating panel like the
other assistants. Existing table/detail layout is retained, with one Gemini
entry. The430-DIP panel overlays the right side; no external window, modal
workflow or separate administration screen. Advanced scope/model/data preview
and optional needs are collapsed. Send/Stop/Close stay outside the content
scroll area. Supplied offscreen WPF tests cover425x317,680x480,1100x700 frames
and96/144/192-DPI rasterization; this is not real monitor/DPI/Computer Use proof.

Read-only full inventory follows both existing service/task continuation cursors,
with explicit partial/gap status, cancellation, stalled-cursor rejection and a
256-page development bound. Existing 8-second cooperative page budgets remain;
synchronous Windows calls are not hard-cancellable. No service/task is created,
run, stopped or reconfigured by opening the adviser. If a key is missing, opening
shows the existing settings route and does not run a new inventory or network call.

After consent, projected inventory is sent to the existing fixed Google
GenerateContent endpoint.12 rows/24KiB per request; whole approved scope is
processed sequentially, without automatic retry. UI discloses count/request
count and possible API quota/cost. Each request retains60s and32KiB wire-response
bounds; structured administration output has4096-token/16000-character caps.
Existing Gaming/Diagnostics defaults remain. No SDK/dependency/native import,
web grounding, tools, arbitrary endpoint or command channel was added.

Projection includes names, service publisher metadata (explicitly not a verified
signature), status/mode, trigger summary/counts, up to16 named dependency and
reverse-dependency relationships with full counts, local policy and optional
user needs. Optional basic machine context is only Windows version, architecture
and logical CPU count. No raw executable/arguments/principal/SID/task XML/journal,
per-process data or keys in the request body. Pattern/user-name redaction reduces
accidental disclosure but is not a guarantee against secrets in arbitrary names
or free text; the exact projected payload is viewable before sending.

AI JSON is validated independently of the remote schema: review/id/cardinality,
no duplicate/unknown fields or items, finite enums/length, and local protected
boundaries. Unsupported changes become keep/unknown. AI has no operation receipt
or executor access; selecting a result only selects the original current row,
without choosing a new startup mode. Actual actions keep preview, confirmation,
journal, UAC and exact-state guards. Changed/stale inventory cannot authorize an
action from a result. Local advice remains independent of Gemini and usable offline.

If needs are unknown, Gemini may ask one short item-specific question. A pending
question forces unknown advice; a labelled Send reply click sends only that one
projected target plus the answer, not the entire prior inventory. It cannot grant
an exception to guards. If later batches fail/cancel, already validated results
are retained; continuing requires new consent and sends only remaining targets.
No unseen continuation or automatic retry is performed. Conversations/results
stay in this view's RAM, not an added transcript store.

Focused tests90/90 passed,0 failed/skipped; build0 warnings/errors. Evidence:
artifacts/services-tasks-gemini-20261210. Full ReleaseReview gate passed1696/1696 tests,0 failed/skipped;21 website checks and27 packaging checks also passed.
No actual key read/exposure, Google request with machine data, Computer Use,
installed app update, UAC or Windows mutation trial was performed by this work.
The adviser does not measure per-service CPU/RAM, prove lag causality or guarantee
safe/performance-optimal recommendations. Model accuracy and the revised installed
helper/runtime paths still need real scoped qualification. Delayed-auto config,
protected Windows/security/driver/shared-process and unsupported task actions
retain their existing boundaries; this is not a100% runtime/product acceptance.

Google API reference consulted10Dec:
https://aistudio.google.com/api-reference/generate-content
https://aistudio.google.com/docs/structured-output

## Services & Tasks backend follow-through · 10/12/2026

Owner accepted the refined UI and requested deeper backend work with guards,
local recommendations first, no Computer Use, Gemini or real Windows changes.
UI/XAML is unchanged. Installed rc.30 is unchanged; this turn qualifies source
and supplied state/private journal fixtures, not an installed UAC/SCM trial.

Service Apply now shares its real executor checks with supplied-state tests:
match the preview, check prerequisites, match again immediately before the
existing native write, wait for the bounded runtime transition and verify the
actual post-state. Configuration and Start/Stop roundtrips preserve their
different recovery semantics. This reduces a stale-configuration window; it
is not an atomic compare-and-swap against other Windows administrators.

After individual service/task operations, read back that exact identity and
replace its row while retaining previously loaded pages and the continuation
cursor. Update selection/startup mode from the actual row. A failed/wrong-ID
readback revokes stale actions instead of silently returning to the first page.
Cancelled page readers cannot publish late results as fresh.

Restore enablement now uses the executor's exact receipt/configuration/definition,
privilege and expected post-state checks. Recovery catalogs use the strict full
recovery journal reader; incomplete/corrupt history never grants a fallback.
Ordinary task writes use the same journaled executor in production and fixtures.
Pre-write rejection is Failed; an uncertain started/committed operation remains
RecoveryRequired. Helper cancellation/rejection identifies the correct action,
and an error after COMMIT is never mislabeled as a harmless cancelled UAC.
Typed receipts reject missing metadata; invalid task cursors are rejected before
opening Scheduler. Existing helper peer/installed-file/ACL/path/readback/exit
checks and native declarations are retained.

Focused evidence:43/43 tests passed,0 failed/skipped; build0 warnings/errors.
Full ReleaseReview gate passed1685/1685 tests,0 failed/skipped,21 website checks and27 packaging checks; evidence in artifacts/services-tasks-backend-20261210.
Initial analyzer/test expectation failures remain preserved there. No services
or tasks were created, registered, started, stopped or reconfigured on Windows.

Supported production paths remain selected eligible third-party service
Automatic/Manual/Disabled, Start/Stop, task Enabled toggle, journaled restore and
explicit user-curated service profiles. Delayed-auto configuration, protected
Windows/security/driver/shared-process services and unsupported task identities
retain the documented boundaries. Task Run/Delete/Register/XML/ACL edits are
not implemented; no broad automatic disable list or performance claim is made.
Actual execution of the revised installed helper/UAC paths remains unqualified
under this turn's no-Windows-mutation restriction. Do not call the whole tab
100% runtime-accepted based on supplied fixtures.

## Approved refined Services & Tasks UI · 10/12/2026

Owner selected the existing left-list/right-detail layout, refined styling and
clear local-advice colors, responsive sizing and smooth large inventories. This
turn changes source/UI and supplied fixtures only: no Computer Use, real SCM/task
configuration, actual Windows settings, AI/network or native binding changes.
Installed rc.30 remains unchanged; no local app update/activation was requested.

Implemented both service/task table toolbars with180ms search binding delay,
existing local filters, icon refresh and continuation. System identity sits below
the display name; publisher/mode columns adapt to available width. Advice uses
explicit labels plus vivid blue/amber/rose/purple/slate with a reason tooltip, not color
alone or an automatic apply entitlement. Selected detail and row advice use the
same local needs setting. Removed oversized decorative icon, redundant action
badge and repeated policy messages; commands stay guarded and are not replaced
by Windows Settings/Services/Scheduler navigation.

Table keeps row+column virtualization, recycling and finite scroll viewports.
Wide frames retain the resizable side pane; narrow frames stack it below. At the
shortest frame, the detail becomes a title/action strip; startup-mode selection
opens an in-app popup and still uses the original preview/confirmation executor.
Both root/table size notifications update columns, including divider changes.
Status text does not wrap into the bottom action row. Popup sizes are bounded by
the view; help/advanced details remain expandable. Unknown/protected targets stay
blocked by existing models/executors; presentation never grants authority.

Owned supplied fixtures exercise10000 services and10000 tasks at425x317,680x480,
1100x700,1440x900. Tests require at least one complete data row, fewer than100
realized row containers, list/detail non-overlap, action bounds inside each frame,
filter results and guarded local advice. Off-screen WPF PNGs are preserved under
artifacts/services-ui-refined-20261210/render-*; large/small/service/task renders
were inspected without computer use. Initial layout test passed weak geometry
but render exposed a starved list; strengthened full-row check failed and is
preserved. Final compact strip fixes this rather than relaxing the assertion.
Final focused35/35 passed with the actual automatic root/table resize events; no manual layout-helper call in the test. Final exact-source Safe ReleaseReview PASSED1677/1677, zero failed/skipped, build0 warnings/errors,21website and27packaging checks. Fresh full-final.trx/full-final-gate.log and focused-color-final.trx are preserved.
No interactive/multi-monitor/all-DPI or actual
UAC/service/task mutation qualification is inferred from off-screen rendering.

UI structure can be considered settled after the exact-source final gate, so
further work can focus on backend breadth and actual installed helper qualification.
This is not a100-percent tab/backend/Revo-style or universal safe-disable claim;
Gemini remains deferred and delayed-start configuration has its documented guard.

## Services & Tasks backend upgrade; UI proposal pending · 10/12/2026

Owner scope: implement the seven audit groups in code/supplied fixtures, local
recommendations first, Gemini later, and obtain UI approval before changing the
product layout. No Computer Use, actual SCM/task/Windows writes, app installation,
new native import, network request or real-item trial in this turn. Installed
rc.30/source27bb0ff remains unchanged; these backend changes are not installed yet.

Implemented resumable local service/task inventory with explicit gaps, deduplicated
page merges and fresh-state revocation on failed reads. Per-batch service1500/task1000
and8s cooperative budgets stay; Task folder fanout now resumes before overflowing
its32-frame/131072-character cursor rather than dropping folders. Task depth guard
is64 with explicit deeper-branch gap, not an unlimited/atomic snapshot guarantee.
Windows native/COM calls remain synchronous;8s is not a hard kernel-call deadline.
Valid service names now include spaces/Unicode while rejecting separators/control
characters. Profile preview reads the selected names/direct dependents rather than
assuming they occur in the first inventory page. Unsaved profile drafts survive
refresh, and filters/search clear hidden selection without changing Windows.

Configure-only service matching/readback no longer requires an unchanged runtime
Running/Stopped state. Exact startup configuration/fingerprint still must match;
Start/Stop still checks exact state/dependency order and never cascades or kills.
Delayed services now permit supported runtime control; changing their delayed
startup configuration remains explicitly unsupported pending a matching restore
path. Selecting a service starts the mode selector at the actual current mode.

Existing authenticated service helper now accepts exactly one typed service OR
administrative task receipt, same-account/installed hash/pipe peer/COMMIT/exit and
independent readback. Third-party current-user HighestAvailable and SYSTEM
ServiceAccount task eligibility is explicit; other accounts, Microsoft/security,
unknown actions/metadata remain protected. Administrative tasks require trusted
owner/DACL and protected non-reparse executable ancestors. The only task write is
Enabled; no task Run/Stop/Register/Delete, XML, trigger, principal or ACL mutation.
Ordinary tasks retain their original role. No new native declaration or broker
mode is introduced. New helper runtime is CODE + supplied-fixture verified only,
not actual UAC/high-task qualification on this installed build.

Local advice separates ability from recommendation, with a reason/risk/color and
no performance score/FPS/CPU saving promise. Default is keep/unknown; dependency,
trigger and incomplete sources explain why. A small reviewed conditional catalog
only offers Manual for GoogleUpdater/MozillaMaintenance when the operator explicitly
chooses manual application updates, preserving security-update impact warnings.
Metadata is labelled not signature-verified. This is not a broad safe-disable list
or cryptographic publisher verification. Gemini is not connected to this module.

UI appearance XAML remains unchanged. Only code-behind failed-load retry logic is
corrected. A separate two-layout interactive proposal awaits owner selection:
list/detail or detail inside selected row, colored advice + clear scope, adaptive
layout and local preview/confirmation illustration. New continuation/filter/advice
properties await approved UI wiring; do not report every new control as delivered.

Focused33/33 passes, zero skipped, final Release build0 warnings/errors. Tests use
owned filesystem/journal data and fake Scheduler objects/booleans only, covering
12-level traversal,45 child folders, continuation without duplicates, stale-action
refusal, configuration/runtime separation, typed helper-scope refusal, task DACL
and exact-definition/race/readback rules. Original build/test/DPAPI-context and
label/selection failures are preserved under artifacts/services-tasks-audit-20261210.
Final Safe ReleaseReview PASSED1675/1675, zero failed/skipped; build0 warnings/errors;21website and27packaging checks passed. Exact evidence: full-final.trx and full-final-gate.log. UI approval/wiring and real administrative task qualification remain open, not tab-wide100-percent acceptance.

## Deep-directory recovery fix qualified on installed rc.30 · 10/12/2026

F1 is fixed and the scoped installed qualification PASSED. Installed version is
1.0.1-rc.30/source27bb0fff9e20e1c40cb69068eb2ad51f7cc78178, UI DLL SHA256
531E31AC7994A576FBD612C2E63E171B2B78590B0D97185D55789DDD8CB7858E.
The protected package manifest and every installed file hash were independently
verified. The UI layout and production recovery logic are unchanged from the
1663/1663 full Safe ReleaseReview gate; the final fixture-only bootstrap/exit
adjustment rebuilt0 warnings/errors, passed79 relevant tests and source/tooling
checks. Original failed tooling/bootstrap attempts are preserved, not relabelled.

The actual installed preview/batch/ordinary-admin recovery ran against fixed fresh
GUID6d62d67f2a9b4dd186157243c33cbb39 only: two10-level trees, two selected payloads,
two retained controls. Old embedded mapping would have required3444 characters
(exceeds3000). Exactly2 files and20 empty directories were removed after backup;
22 receipts restored parent-before-child with exact ACL readback and matching
payload/control hashes. Both scope roots stayed. No pending receipt for this trial.
Independent post-exit readback found exactly10 restored directories/two files per
root, correct contents, own registration absent and zero installed processes.
Held trial process8712 exited0 normally; no forced termination or Live activation.

UI now starts the app list at the top, with the single local recovery action in
the search toolbar, smaller wizard gaps and compact selected-app details. Rendered
425/680/1100 widths were inspected; no claim of interactive/all-DPI qualification.

Evidence: artifacts/uninstaller-deep-map-fix-20261210/fixture-correction/
qualification.json, installed-trial-result.json, installed-trial-exit.json,
focused-temp-root.trx and original full-final.trx in the parent artifact folder.
No real application/data was removed, no existing directory ACL repaired, no
Windows setting changed. Only fixed own fixture registration/trees and the
hash-verified local app installation were touched; backups and failed trials stay.

Recommendation: close this supported-v1 recovery/UI repair and continue to the next
module. Do not call it100-percent/all-app/Revo parity: actual signed Store removal
remains explicitly owner-deferred. Some preserved synthetic AppData roots were
refused by the unchanged no-reparse guard; no bypass or compatibility guarantee
was inferred. Read-only comparison on rc.30 opened both previous owned MSI AppData
roots and current deep Temp/ProgramData roots; this is not a blanket AppData block.

## Deep directory mapping quota fix and compact uninstaller UI · 10/12/2026

F1 implementation: new version2 mapping stores receipt ID, SHA256 of the complete
verified receipt evidence, and the bounded new directory identity. It no longer
embeds the full original receipt. Admission validates worst-case mapping size
before deletion; restore checks the exact prospective parent-prefix size before
creating a directory. Existing3000-character journal limit,2800-character receipt
limit,1900-character identity limit, private history/ACL/handle/backup guards stay.
Legacy full-receipt maps remain readable. Unknown schema, wrong receipt ID/hash or
malformed mapping is rejected as an IOException before a file destination is
created; no unrelated current state is adopted.

New fixtures cover accepted old receipt/oversized old map versus bounded compact
map, actual10-level directory/file cleanup and restoration, legacy map readback,
wrong ID/hash and malformed schema refusal. Focused136/136 passed after updating
the UI label expectation; the initial label failure is preserved. Final complete
ReleaseReview passed1663/1663, zero failed/skipped, build0 warnings/errors,
21website and27packaging checks. Rendered425/680/1100 widths checked; compact
selected name remains visible and the top list has no reserved blank row.
Installed trial results follow under artifacts/uninstaller-deep-map-fix-20261210.

UI only: remove the standalone top recovery row, place its action in the search
bar, reduce wizard padding/header gaps and hide empty launch text. Compact selected
app details omit the large decorative icon/hint so the selected name remains visible.
Lists/trees keep the available space, paging and existing operations; no new user
feature, dependency or native import is introduced.

Installed fixture mode is fixed to GUID f2c9f167034c48fa9cafcf6687d0b438, two private
roots and two10-level trees, two selected file payloads and two retained controls.
It captures an exact fresh owned HKCU registration then removes only that fixture
key after baseline capture; no vendor/real application uninstaller or Live runs.
The mode calls the real installed preview/batch/ordinary-admin recovery executors.
Registry/source scope is explicitly hash-pinned; no arbitrary path/command input.
Store actual servicing remains owner-deferred; no100-percent/all-app guarantee or
full Revo parity is implied by source or fixture verification.


Installed rc.29 initial trial did NOT pass: its new ordinary fixture root was
rejected by RecoveryDirectory/TargetUnavailable before any deletion or registration.
Raw result is retained. Corrected only the fixture bootstrap to the existing
private DirectoryInfo.Create(acl) pattern and own Temp root (like existing tests), leaving all
production recovery guards untouched. A fresh fixed GUID6d62d67f2a9b4dd186157243c33cbb39
keeps the failed fixture/output separate; failed trial now also exits7.
Final corrected installed trial results remain pending; do not close yet.

## Final uninstaller review — additional recovery limit found · 10/12/2026

Conclusion supersedes the earlier supported-scope closeout recommendation: do not
close yet until F1 is corrected and requalified. Installed rc.28/source3e84666 DLL
hash still matches the qualified artifact. Fresh focused130/130 passed, zero skipped;
prior full1657/1657 and owned installed MSI/2-file/4-directory recovery remain valid
finite evidence, not coverage of every deeper directory shape. Current WPF fixture
renders and bounds were reviewed; no computer use or new real uninstall occurred.

F1/P1: Validate admits a directory receipt up to2800 serialized evidence characters,
but RestoreDirectory embeds that whole receipt plus a new full directory identity
in a journal entry limited to3000. An accepted receipt can therefore create its
new recovery directory and then fail to publish the mapping. The new directory is
retained; no overwrite/adoption is allowed, so later child/file recovery is blocked.
Supplied identity metadata against installed DLL reproduced accepted2351-character
receipt /3129-character mapping /JournalEntryLimit at depth9. This is a bounded
serialization proof, not a new native deep-directory deletion or real-data effect.
Earlier native-directory probe attempts failed opening their fresh fixture roots;
those logs are preserved and not counted as an effect/roundtrip reproduction.

Fix next: verify complete restore-mapping representability before any deletion,
use a compact/versioned exact-receipt-bound mapping if needed, retain existing
journal/identity/ACL guards and add deep parent/child/file roundtrip regressions.
Then requalify the installed build before final closure. Evidence:
artifacts/uninstaller-final-review-20261210/audit.json and map-quota-probe-4.log.

Store actual removal remains explicitly deferred by owner. UI/UX useful refinements
include batch restore for many receipts and clearer compact-frame full-path access;
they do not justify broad guessed ownership, removing guards or claiming all-app
Revo parity. Current iteration changed audit/docs only, not product source or install.

## Installed rc.28 owned qualification — supported uninstall scope verified · 10/12/2026

Installed1.0.1-rc.28 from source3e846666cc283ffc7b6f86fc793bc36754995817,
DLL SHA256 A9063EDD577DB685901AE452C989D1B0DE02B977CE080FD60A779908E4173423.
All10 replacement entries independently match the reviewed update plan. The owner
confirmed the fresh owned MSI removal dialog. Production launch removed only MSI
{91AC3065-A15C-4CA8-B030-12AE3208B344}; all four uninstall Registry views and its
installed payload were independently checked absent after the trial.

The installed model preview and batch executor deleted exactly2 selected owned
files and4 empty ancestor directories. Both unselected controls stayed intact.
All6 file/directory receipts restored parent-before-child using ordinary and
administrative production helpers; file hashes match originals, captured directory
owner/DACL/control flags read back exactly before mapping, and no pending receipt
for the fresh fixture remained. Independent post-run content/hash checks confirm
both restored payloads and controls.0 installed processes remain; no process was
killed. No Live/hardware measurement, real app removal, real-data deletion, existing
object ACL repair or Windows setting change was performed. No computer use needed.

Final source gate1657/1657 passed, zero failed/skipped, build0warnings/0errors,
21 website assets and27 packaging checks. Source import review/owner approval,
failed initial test setup, full TRX, MSI logs, installed update/rollback backup and
actual result are preserved under artifacts/uninstaller-new-directory-acl-20261210.

Ready to close the supported Win32/MSI selected-residue workflow (including empty
selected-file ancestors, scoped Registry values, backups and conditional restore).
This is not a claim of all-app/Revo parity or complete removal of every residue:
Store actual removal remains explicitly deferred until a trusted signed owned
package is available; no install tracing/general COM/service/task residue deletion,
no inferred cleanup of empty siblings without selected baseline-backed files, no
app reinstall/absolute rollback guarantee. Wider product/HR12/release gates remain
separate. Earlier failed fixture receipts/partial directories are retained unchanged,
not silently repaired or deleted. No merge, push or release acceptance is implied.

## Owner-approved new-directory ACL recovery · 10/12/2026

Owner explicitly approved the previously recorded SetSecurityInfo proposal only for
new restoration directories, never existing-object ACL repair. CleanerFileAccess
now requests WRITE_DAC only on the exclusive FILE_CREATE handle; a name collision
fails before any ACL call. One private System32 advapi32 import uses SE_FILE_OBJECT,
DACL_SECURITY_INFORMATION and the captured protected/unprotected flag, with bounded
captured DACL and null owner/group/SACL pointers. No privilege adjustment, new
external dependency, pathname ACL fallback or relaxed equality check was added.
Owner and every ACE/control flag must read back exactly before a restore mapping
is published. Existing directories and their parents are not security targets.

New owned regression reproduces DACL_AUTO_INHERITED, verifies exact recovery,
unchanged parent security and occupied-directory refusal/content preservation.
Focused3/3 passed; initial fixture setup mistakenly requested SACL persistence and
was corrected to Access-only, with failed evidence retained. Cleaner import shape
is now6 private fixed-System32 imports; source pins were reviewed deliberately.

Final ReleaseReview passed1657/1657, zero failed/skipped; build zero warnings/errors,21 website assets and27 packaging regressions. Installed runtime qualification follows separately.

Fresh installed qualification uses a new isolated MSI GUID and fixture roots
(d0df68451bfb4c52b23cc4e885f4d31e), preserving the old partial recovery and receipts.
Store removal remains explicitly deferred by the owner. Full gate/installed rc.28
results will be recorded in artifacts/uninstaller-new-directory-acl-20261210;
prepared/source-only evidence is not a runtime recovery PASS or full Revo parity.

## Installed rc.27 qualification — blocked at inherited directory recovery · 09/12/2026

Actual installed source0fee7343ddbd8200c9e27f8141ebc94e34a1114a,
DLL SHA256 AAC5492B40E9C43865E7A56FCC257B64BCEA0D30BD9F6E5FA635CF8BA98DD4A6.
The owner confirmed the owned MSI dialog again. Production launch verified exact
MSI registration/payload absence; the actual batch deleted exactly2 owned files
and4 empty ancestor directories. Both unselected control hashes remain unchanged.
No real application/user data or Windows settings were changed by the trial.

Administrative directory recovery progressed; ordinary inherited-directory recovery
stopped at DirectoryRecoverySecurityChanged. Read-only comparison shows identical
owner and every ACE/access/inheritance flag, but missing DACL_AUTO_INHERITED on the
newly created directory. The marker is meaningful for automatic propagation, so do
not simply ignore the mismatch. A bounded owned scratch probe confirmed that
requesting AUTO_INHERIT_REQ at NtCreateFile creation does not restore that marker.
The probe was removed by exact held empty-directory deletion; existing ACLs stayed.

The two encrypted file backups and directory receipts remain intact. A partial
new ordinary fixture directory is retained, never adopted or overwritten. General
empty-directory recovery is NOT qualified; do not close the tab/branch on this
candidate. Full source automated gate1656/1656 is separate from this failed runtime.

A concrete proposal for one System32 SetSecurityInfo import, restricted to the
exclusive handle of a newly created restoration directory with captured DACL and
exact readback, awaits owner decision. No new import or existing-object ACL repair
has been implemented/run. Evidence/proposal and failed trial are preserved under
artifacts/uninstaller-folders-preview-fix-20261209. Store removal remains deferred
by the owner because a trusted signed owned package is unavailable. No computer
use, force kill, merge, push or release occurred.

## Installed preview admission correction · 09/12/2026

The rc.26 installed owned MSI trial verified the interactive Windows Installer
command, exact registration absence and MSI payload removal. It then stopped at
batch preview without deleting residues. Read-only diagnosis against the installed
DLL admitted both exact fixture files, all6 directory candidates, recovery catalog
and capacity separately, reproducing the failure only through the real model.
The model kept its exclusive baseline lookup alive while directory preview tried
to open a second lookup. Its validation lease is now disposed before that pass.

The administrative request authorization record is also closed before entering
the helper, so strict recovery catalog validation never encounters that caller's
live exclusive writer. Consent completion describes authorization only; helper
results are recorded independently after peer/digest/exit verification. No active
journal is silently ignored and no history-integrity guard is weakened.

Final correction gate passed1656/1656, zero failed/skipped; build zero warnings/errors,21 website assets and27 packaging checks passed.

Two new owned regressions passed2/2: the actual model batch preview with encrypted
before/after indexes and explicit private fixture roots; and complete recovery
catalog validation immediately after durable administrative consent/result logs.
The final full gate and rc.27 installed requalification are recorded under
artifacts/uninstaller-folders-preview-fix-20261209. rc.26 failed trial evidence is
preserved under artifacts/uninstaller-folders-installed-20261209; it is not a pass
for residue deletion/recovery. Store runtime removal remains owner-deferred.

## Empty residue directory recovery — increment 3 · 09/12/2026

Source now previews the ancestors of explicitly selected, baseline-matched files,
including the exact application/data scope root. It captures held directory IDs,
owner/DACL and parent identities. Only unchanged, supported local NTFS directories
may be marked for nonrecursive deletion; the filesystem refuses nonempty folders.
Alternate streams, reparse points, changed IDs, global Temp and shared/security
branches remain protected. Unselected empty siblings are never adopted.

The confirmation lists directory count/paths before effects. Work proceeds deepest
first in <=40-directory batches, with separate ordinary/admin admission and existing
private journal limits. Version3 directory receipts are distinct from file backups;
older file receipt serialization remains unchanged. Recovery creates a new exact
child under held, verified ancestors with its captured owner/DACL, never overwrites
an existing node, and records the new directory identity. File restore accepts a
changed parent only through that exact verified directory-recovery mapping. Restore
parents before children/files; this does not reinstall the application or preserve
every NTFS metadata feature. Failures retain receipts/partial evidence.

The installed-product trial is fixed to one owned MSI GUID and two exact fixture
roots with known content/control hashes. It uses the real launch/analysis/batch,
privilege broker and recovery executors, never a general trial command. No Live or
hardware collector is started. Store runtime qualification is explicitly deferred
by the owner because no already trusted signed test package is available; do not
change developer/security policy or trust certificates to bypass that requirement.

Source verification: final ReleaseReview passed1654/1654, zero failed/skipped,
zero build warnings/errors,21 website assets and27 packaging checks. Six added
cases cover nested/root directory recovery, occupied/changed/nonempty/cancelled
targets, ADS refusal, shared-scope exclusion and42 directories across two bounded
journals. The initial gate preserved two worker lifecycle timing failures; those
actual-subprocess cases now run nonparallel with unchanged deadlines/assertions.
An additional failed guard fixture used the repo-owned Temp path (correctly
protected); its positive supplied path was corrected and all evidence preserved.
This is not installed-runtime proof; the owned MSI/admin trial follows separately.

Qualification is in progress; final results and installed source identity belong in
artifacts/uninstaller-folders-installed-20261209. Do not close the tab on prepared
trial code or supplied fixtures alone. Directories with no selected baseline-backed
file ancestry are not inferred as application-owned; broad install tracing, COM,
service/task residue deletion and all-app Revo parity remain outside this scope.

## Uninstaller discovery and navigation — increment 2 · 09/12/2026

Read-only Registry discovery now retains its queue between short pages, uses all
8 levels already allowed by policy and reports progress/incomplete coverage.
Production bounds remain explicit:448 candidates plus gaps,100000 visited keys or
30 seconds between pages. Protected branches remain excluded. Cleanup reobserves
the exact baseline leaf, never adopts newly discovered targets.

Post-uninstall files now support whole-index search, eligible/protected/selected
filters, cached ordinal paging and page jump; only100 rows populate each page.
Cancelled/superseded queries cannot publish stale results. Select All and branch
selection intersect the active filter across all matching pages. Hidden earlier
selections remain selected and are disclosed before cleanup; Clear clears all.
Tree collapse/focus and same-page scroll survive selection refresh. Compact frames
use a filter popup and preserve the tree/actions.

Focused121/121 passed, zero skipped. Fixtures cover8321 supplied Registry nodes /
8192 candidates (queue mechanics, not a wider production cap), exact owned-HKCU
reobservation,5002 encrypted file rows,251-row query/page/tree state and WPF frames.
Full-gate results are recorded in artifacts/uninstaller-discovery-query-20261209.
No computer use, real app uninstall, user-data cleanup, Windows setting change,
installer update, push or release. Installed product remains rc.25.

Final ReleaseReview recheck passed1648/1648, zero failed/skipped; build zero
warnings/errors,21 website assets and27 packaging regressions passed. Initial
full execution had two known worker lifecycle timing failures (1646/1648); both
passed isolated2/2, then the unchanged full gate passed. Failed/recheck evidence
is preserved. ExplicitOwnedInactivePlanRoundtrip remains outside Safe scope.

U4 is improved within bounded supported Registry discovery; U6 navigation is
implemented. U5 broader ownership/empty-folder cleanup and U7 fresh installed
MSI/Store/admin trials remain open. Not ready for Revo-equivalent closure.

## Uninstaller recovery corrections — increment 1 · 09/12/2026

Owner authorized incremental remediation of the deep closeout audit. U1-U3 are
corrected in source: a dedicated verified recovery reader retains receipt states
instead of all per-file effect rows, preserving whole-chain validation, private
roots,1000-file/32MiB journal bounds and the generic8192-record checkpoint limit.
Recovery catalogs have a separate32768-row ceiling and reject incomplete/corrupt
chains instead of returning a partial catalog. File restore markers use the same
complete reader. Registry recovery now loads independently of the100-row display
History; unreadable catalogs show an error rather than no-backups success.

Administrative batch results preserve preview skips and reasons. The coordinator
stops on Cancelled/Blocked or inconsistent totals. Full-selection backup capacity
is checked before confirmation and repeated before each execution chunk; existing
per-file backup verification,4GiB quota,256MiB reserve and conditional restore stay.
A read-only post-clean rescan preserves actual effect outcomes separately and never
automatically selects/deletes newly eligible residue. Initial inventory loading no
longer presents an empty-match message. No new imports, dependency or source file.

Focused95/95 passed, including2800 distinct recovery receipts across8540 journal
records, generic reader refusal at its old bound, corruption refusal, a Registry
receipt older than105 unrelated entries, restore exclusion, quota admission,
administrative skip accounting and stopped multi-chunk execution. Existing owned
81/241-file deletion/content-restore cases passed again. This is not2800 actual
file deletions. Full ReleaseReview recheck passed1643/1643, zero failed/skipped,
build zero warnings/errors,21 website assets and27 packaging regressions. Initial
full gate had the same two pre-existing worker lifecycle failures; both passed
isolated2/2, then the unchanged complete gate passed. Preserve all failed/recheck
receipts. The real Power Plan mutation case is explicitly outside Safe scope.

No computer use, real app uninstall, real-data cleanup, Windows setting change,
installer update, push or release in this increment. Installed product remains
rc.25; source fixes are not claimed as installed-runtime qualification. Evidence:
artifacts/uninstaller-recovery-fixes-20261209. U4 resumable/deeper Registry discovery,
U5 broader ownership evidence/empty-folder cleanup, U6 residue search/filter and
persistent tree navigation, U7 fresh installed MSI/Store/admin trials remain open.
Do not close the branch or claim Revo-equivalent completeness yet.

## Uninstaller deep closeout audit · 09/12/2026

Conclusion: NOT ready to close against the requested Revo-like thorough-cleanup
objective. Product rc.25 remains source 3c6297273ef678ee9bac31430bc5bb8e0c3dd146;
this pass audits rather than changes the cleanup engine. Fresh full Safe execution
passed 1638/1638, zero failed/skipped, after an initial restricted-context run was
interrupted for denied fixture Registry/DPAPI access. That failed log is preserved.
The explicit real Power Plan mutation case is outside this safe scope, not silently
skipped. Doctor and reviewed 466-source/native preflight passed.

Blocking recovery findings: (U1) owned 69-journal/8349-record metadata probe
reproduced JournalRecordReadQuota at8192; bulk payload capacity16384 therefore does
not imply complete recovery enumeration. Probe fixtures were removed; no app file
was deleted. (U2) Registry recoveries derive from the truncated100-row display
History, so older pending receipts disappear from the UI. Both need dedicated,
complete verified recovery enumeration, separate from recent history.

Other source findings: (U3) administrative execution drops preview-skipped rows
from returned totals; batch orchestration ignores Cancelled/Blocked terminal states
unless failure/journal rejection is also reported. (U4) Registry scan is globally
6000keys/3s/200candidates, depth4, no continuation, path-valued supported leaves only.
(U5) selected app data roots remain explicit; empty directories/Registry parent keys
are retained, no general ownership trace discovery, and no final automatic read-only
rescan after file cleanup to offer newly eligible Registry residues. These are real
differences from the requested product objective, not proof of complete cleanup.

(U6) UI inventory briefly reports no matches while still loading; residue navigation
is100files/page with no search/filter/jump and re-creates expanded folder nodes;
fixed-width popup/coverage text and older folders-view-only wording need alignment.
Installed read-only trial resumed5010files/51pages with87Registry coverage gaps;
single-file selection survived moving to page2, then all were deselected. Live paused.
(U7) no fresh installed MSI/Store uninstall or elevated file cleanup was performed;
safe fixtures are not evidence for these host paths. No real application uninstalled,
real user data cleaned, Windows setting changed, push, merge or release.

Evidence and prioritized recommendations: artifacts/uninstaller-closeout-audit-20261209/audit.json,
full-safe-account.trx, journal-scale-probe.json. Fix U1-U3 before closing current v1;
resolve the agreed ownership/coverage/final-verification scope before claiming
Revo-like thoroughness. Preserve protections rather than broad delete-by-name rules.

## Revo-style residue workspace · 09/12/2026

Owner approved the five UI fixes and folder/key selection flow from supplied Revo
screenshots. Implemented an in-app post-uninstall workspace: preserved vendor
outcome, explicit scan, Registry tree then paged file/folder tree, selected path,
Select All/Deselect All, grouped selection, separate confirmation and actual-result
screen. Small frames retain at least 50px of tree area. Vector file/folder icons
avoid missing symbol fonts. Expiry is refreshed each second, disables admission,
and provides Quet lai feedback in workspace and confirmation. No Revo code,
binary, SDK, new dependency or native binding was added.

Global file selection uses a bitset plus immutable selected ordinal snapshots over
the authenticated disk index; it does not materialize every row into the WPF tree.
The tree realizes <=100 files/page, grouped into folder paths; branch selection
applies to all eligible descendants in the observed index, not just the page.
Execution keeps existing <=40-file journal/held-file/backup batches, rechecks source
absence/exclusivity between batches, binds every target back to selected metadata,
and stops on cancellation, missing backup or uncertain result. Store namespace
backup capacity is now 16,384 entries; existing 4GiB byte quota/256MiB free reserve,
no permanent-delete fallback and conditional recovery remain. Private app binaries
can be selected after verified uninstall/before-after evidence, without weakening
system/driver/secret/reparse/shared-root protections. Selecting folders selects
eligible files within them: empty directories and Registry parent keys are retained.

Registry Select All/branch selection still targets exact eligible values; each is
freshly checked, backed up and checkpointed, with verified same-key transitions.
AppData/ProgramData exact-name candidates are offered before uninstall and require
explicit owner selection; matching names alone never grant cleanup authority.
Previously selected data scopes are scanned alongside InstallLocation. This is not
universal trace discovery, all-user Store removal or a guarantee of Revo parity.
Windows-managed Store package files remain under Appx control, never raw cleanup.

Initial focused suite: 80/80 passed, including real owned 81- and 241-file cleanup
in bounded batches, original-content restoration, protected control preservation,
5002-file global selection, cancellation and UI rendering at425/680/1100 widths.
Final backend/UI source passed 1638/1638 Safe cases, zero failed/skipped, with
build zero warnings/errors, 466-source/native preflight and website/packaging gates.
The first full run had two existing worker lifecycle timing failures; the same two
passed isolated (2/2) and the complete unchanged suite passed on recheck. Failed
and recheck receipts are retained, not suppressed. Installed rc.25 from source
3c6297273ef678ee9bac31430bc5bb8e0c3dd146; all 520 manifest files match. Installed
UI resumed the existing Owned Trial checkpoint and scanned 5,010 files. Empty
Registry coverage was explicit; Select All selected 5,009 eligible files across
51 pages. The 12.1MiB confirmation was opened then cancelled; all were deselected.
Independent readback retained 5,010 files and the original 76B owned-residue.dat
(SHA256 9218FDDA571D42E717DDA8E21E2AFF21564BB68480FD3DE027B7BD0564B01E92).
No new vendor uninstall or UI cleanup was executed in this installed pass. Support
prompts belonged to earlier versions (through rc.16), not new rc.25 faults. App
left open on the trial residue tree with Live paused. Evidence:
artifacts/uninstaller-revo-workspace-20261209. No real application
uninstalled or Windows setting changed. Local feature checkpoint; no push/tag/release.

## Uninstaller closeout audit · 08/12/2026

Status: NOT closed. Installed rc.24 exact-owned Win32 trial used fresh ID
82a6356744e945dcbfcad38fe1f626d1. UI recorded 5,009 initial files, reviewed the
exact SHA256/registered command, launched the owned vendor EXE and verified the
single HKCU registration absent. Vendor receipt records zero user files removed.
Fresh post-uninstall scan observed 5,010 files over 51 pages; one selected owned
residue survived changing pages. UI cancellation preserved its original SHA256.
No real app uninstalled; Store/MSI host removals are not qualified by this trial.

Audit reproduced StoreCheckpointScopeRejected with friendly Store presentation.
Fixed only checkpoint comparison of display Name/Publisher; canonical package,
family entry ID, version, location and flags remain exact. Regression roundtrips
friendly metadata and rejects altered ID/version/location. Full safe ReleaseReview
1630/1630 passed, zero skipped/failed; build zero warnings/errors. Initial focused
72/72 passed. Fix is source-verified, not yet installed; owner still has rc.24.

Open UI issues observed: app-list reload overwrites vendor outcome with inventory
counts; empty Registry stage lacks visible coverage/empty explanation; long full
paths hide residue filenames; shared cleanup confirmation still uses MidnightBlue
and Deep Storage terminology; five-minute evidence expiry can leave a visually
enabled button silently returning with no in-wizard refresh instruction. Keep
existing expiry/ownership/backup guards, fix feedback rather than bypass admission.
Explicit AppData/ProgramData scope, no raw WindowsApps cleanup, selected file-only
cleanup (up to 40), one Registry value per confirmation and conditional restore are
current supported boundaries, not universal Revo parity or complete-trace removal.
Evidence: artifacts/uninstaller-final-audit-20261208. After action-time approval,
the installed UI backed up and deleted exactly owned-residue.dat (76 bytes),
reported one deletion/zero errors, and kept SHA256 of all 5,008 other original
fixture files unchanged. History restored the exact file; content SHA256 matched
the original. Actual UI launcher/scan/paging/preview/cancel/delete/result/history/
restore passed for this Win32 fixture. Other Store/MSI and Registry UI mutation
paths remain fixture/source verified, not host-removal qualified. Left rc.24 open
on the normal app list, Live paused for this isolated check.

## Full Win32 residue evidence · 08/12/2026

Owner authorizes backend full-file evidence, private fixtures only; no UI redesign,
real application uninstallation, user-data deletion, Windows changes or deployment.
Replaced the largest4,096 Win32 sample with an encrypted disk-backed complete observed
file inventory before and after uninstall. Existing scanner streams every file into
AES-GCM authenticated metadata rows; fixed on-disk hash chains/ordinal offsets keep
path inventories out of RAM. Raw UTF-16 name units preserved. Private held-relative
CreateNew NTFS metadata uses existing Cleaner APIs and current-user/SYSTEM/Admin ACLs;
no native declarations/dependencies added, old permissions never repaired. Checkpoint
v2 binds index IDs, key, counts, source coverage and both digests inside existing DPAPI
journal. Restart verifies the newest complete index; missing/corrupt evidence rejects,
never silently falls back. Legacy v1 sampled checkpoints remain readable and labelled.
Scans continue traversal across cooperative30min/10million-entry slices until complete
or cancellation; disk quota512MiB/index,2GiB/store,4096 metadata-file store entries and
64MiB initial/32MiB ongoing free reserve remain safety bounds, not a largest-file cut.
Quota/write/cancel failures preserve uncommitted metadata and cannot seal as complete.
Permission/link/offline/depth/path gaps are explicit partial coverage, never 'all clean'.
Existing file safeguards/registry checks/40-file consent and backup budget unchanged.
Selected administrator requests carry only matched selected facts, not a whole index.
Existing grid consumes lazy IList with128-row cache and <=40 retained selections;
initial view realization stays lazy and preserves existing WPF sorting/filter/group capabilities.
Explicit WPF sorting can materialize its view; UI sorting optimization is outside this backend phase.
Successful current-instance transient result indexes retire on replacement/close via exact held
private leaves plus digest/default-stream checks; persisted baselines, failures, altered metadata
and application files are retained. No layout/style
changes. Existing status/coverage text now describes complete observed files accurately.
Focused67 cases passed (final targeted slice), including5,002 real owned fixture files,
smallest/zero-byte residue, restart, changed/new files, corruption/missing newest index,
selection retention, unchanged WPF capabilities, quota/cancel, raw UTF-16 and exact transient
retirement/corruption preservation. Final safe ReleaseReview1621/1621,0failed/0skipped;
build0warnings/errors,3m7s tests;465-source preflight,42boundary+ordinary,8lifecycle,
21website assets,27packaging passed. Installed rc.22 unchanged; no real application
uninstallation, user-data deletion or Windows setting change. No universal Revo parity, atomic filesystem snapshot or '100% clean' claim.
Evidence:artifacts/uninstaller-full-index-20261208-01/full-index-complete-focused.trx,
full-index-final-safe-1621.trx and verification.json; prior gate evidence retained.

## Current-user Store uninstaller implementation · 08/12/2026

Owner selected Win32/MSI plus Microsoft Store, backend before UI; Revo's public
manual is a workflow reference only. New Store adapter is CODE/FIXTURE, not a real
host removal qualification: fixed protected System32 Windows PowerShell 5.1/Appx
module; no profile, policy bypass, remote script or user-interpolated command.
Bounded JSON stdin/stdout, nonce/SID, required metadata/flags, current standard user
only; bundle preferred per family, exact full-name/version/flags rechecked inside
the operation. Family identity survives updates. One fresh one-use confirmation;
no all-user/provisioned removal, forced app shutdown, system/shared package removal,
WindowsApps/Registry deletion, automatic retry/restart or application Undo promise.
Inventory has a 30s whole exchange deadline and bounded drains. Only its exact held
read-only child may be retired; servicing removal is never killed and is awaited.
Unconfirmed cleanup retains ownership and blocks further exchanges. Existing private
journal/checkpoint is reused. Store and Win32 source gaps stay distinct and do not
masquerade as empty successful inventories or unnecessarily disable the other type.
Store results distinguish verified current-user registration absence from external
residue/other accounts; MSI 0/1602/1605/1618/1641/3010 interpretation is source-specific,
never applied to arbitrary vendor EXE codes. No UI layout/style redesign.
Focused 28 supplied cases passed, including real fixed PowerShell workflow against a
process-local mock Appx module (the sole system-module import is replaced and asserted
before running), no host Appx invocation/removal. Required source flags, ambiguity,
protected/changed package, bundle selection, removal/no-change, Store/Win32 coverage
isolation, preview timeout/process failure recovery and no raw package cleanup covered.
Final safe ReleaseReview1610/1610,0failed/0skipped; build0warnings/errors,2m37s tests;
463 source preflight,42 boundary+ordinary,8 lifecycle,21 website assets,27 packaging passed. Existing
Win32 4,096-file sampled residue evidence remains a known gap; full persisted indexing
is NOT implemented or claimed. Installed rc.22 unchanged; no real app removed, user
data deleted, Windows setting changed, deployment, merge or publication.
Evidence: artifacts/uninstaller-backend-v2-20261208-01/store-final-focused.trx and
store-final-full-1610-pass.trx. Prior1608 evidence retained separately.

## Uninstaller backend foundation and next scope · 08/12/2026

Owner now prioritizes backend/business behavior before UI redesign and explicitly
includes Win32/MSI plus Microsoft Store. Revo public workflow is a behavioral
reference only; no proprietary code/assets. Store support and full residue indexing
are pending implementation; the existing Win32 sample limits are not full coverage.
Foundation fixes implemented: recheck close/benchmark admission before/after residue
preview and after confirmation; apply the same interaction gate to restoration and
Registry confirmations. Backup-list read errors now show unknown/unreadable status
instead of implying no backups, including handled security errors; next refresh can
recover. No layout/style redesign. Supplied seven-case regression passed; same-host
safe ReleaseReview1588/1588,0failed/0skipped, build0warnings/errors,3m10s. New tests use
supplied plans/effect callbacks, not real uninstall/deletion/Registry mutation.
Installed rc.22 unchanged. Evidence:artifacts/uninstaller-backend-v2-20261208-01.


## Live close lifecycle and WPF fixture closeout · 08/12/2026

Resolved the prior combined-host failures. WPF fixture continuations now run on
an explicitly pumped/restored dispatcher for Dashboard markup, decoded NVMe and
the close-lifecycle fixture; assertions retained, no hang timeout increase. Live
stop/admission is fenced before maintenance/optional drains can yield. Pending
close pauses non-recording Live and its guard while preserving owned work/history;
Keep open remains available. Wait preserves active recording/benchmark hardware
streams; Stop-and-close requests a safe stop. Startup admission waits for the close
decision; terminal close cancels/observes its guard and owned stop. Close is not
misreported as Stop-button runtime qualification. Failed cleanup keeps UI ownership.

Final safe ReleaseReview:1581/1581 passed,0failed/0skipped, compiler0warnings/errors,
3m12s test duration. Same-host full run; not substituted by isolated groups. Includes
new preparing-with-drain, preparing-while-waiting and benchmark/Keep-open cases.
Prior1580/1580 broad pass and all earlier failed/interrupted evidence retained.
Static lifecycle contract now checks the stop fence before cancellation invocation
and maintenance drain. Website/packaging27/source461/boundary42/lifecycle8 checks
passed (website asset inventory21). Real Power Plan mutation remains explicitly
outside the safe gate, not silently skipped. No guard/import/dependency changes.

Installed rc.22 local update completed: kernel exit0,10replacement hashes and
all520package assets verified; rollback backup retained, no process killed.
Version1.0.1-rc.22+9138ca4331a7951b3c4d4c01609fca83542f8a1d;
UI SHA256 0232C0E46900614826D390F547D61229D56D1243D890381EF31F0887E98F1160.
Collector/sensors/gaming relay unchanged and matched the candidate catalogs.
Normal installed product launched for owner review; this is not a Computer Use,
C: scan, real deletion, repair/tweak or native endurance qualification.
No real user deletion or Windows setting changes. Evidence:
artifacts/live-close-wpf-rc22-20261208-01, including full-1581-pass.trx,
installer-kernel-exit.json and installed-verification.json.


## Storage preview ownership, map navigation and delete outcome · 08/12/2026

Implemented all three owner-requested Storage fixes. Preview/execute now own a
separate operation flag; filters cannot replace their cancel source or busy task.
Query controls are temporarily disabled during those operations, and setters plus
the query entry point reject overlapping edits. Cancel still targets the preview.
Map focus now locates the exact file's globally sorted page using bounded heaps,
keeps filters/order, scrolls to its row without checking it for deletion, and
supports Previous/Next after a jump. No whole-index path list or page-walking loop.
After execution (including kept/error outcomes), visible checks, rows/map and focus
are discarded; result details remain, stale view asks for rescan and another effect
is blocked until a fresh scan. Recycle/permanent modes and kept/error state are
explicit. Guards/deletion admission/native imports are unchanged.

Final current-build focused45/45 passed, zero skips; owned fixtures cover preview
cancel/filter overlap, four global sort orders and page boundaries, actual list
focus, owned permanent folder deletion, changed-folder retention and rescan. The
unselected sentinel is preserved. Doctor/build/repository/source/boundary/lifecycle,
website and packaging checks passed; build0warnings/errors.

WHOLE-BUILD CLOSEOUT IS NOT GREEN: first safe ReleaseReview run aborted after1150
passes at DashboardHistoryTests.RealMetricCardTemplateKeepsQualityVisibleAndTechnicalDetailsCollapsed.
Second aborted after1411passes/1failure: close-preparing expected0 provider calls,
observed1, then inactivity at NvmeHealthTests.DecodedHealthRoundtripsExistingIpcAndReachesCompiledCardsAndRamHistory.
Dashboard group18/18 and close/NVMe group22/22 pass in separate hosts. Combined-host
instability/root cause remains unresolved; isolated passes do not erase either
failure. No tests removed, skipped, weakened or timeouts raised. No third full retry.
Evidence: artifacts/storage-closeout-fixes-20261208-01/REPORT.md and retained TRX/
sequences. Earlier closeout audit finding is resolved by code/fixtures, not a claim
of a clean whole-build gate. Installed rc.21 remains unchanged; no app launch,
computer use, real user deletion, Windows setting/tweak or release in this turn.


## Storage closeout audit · 08/12/2026

NOT READY to close: existing safe ReleaseReview gate passed1569/1569, zero
skipped/warnings/errors, then a new owned-fixture regression reproduced filter
refresh replacing an active delete preview cancellation source. Current augmented
suite therefore has a known failing regression; no product/binary update made.
No deletion execution or Windows settings changes in this audit. Preview succeeded
and all1000 owned fixture files remained before scoped fixture cleanup. Shared
busy/cancel ownership needs correction; no wrong deletion/crash demonstrated.
Source review also found stale displayed selection/results after deletion and map
focus outside the current list page. Evidence and exact qualification limits:
artifacts/storage-closeout-audit-20261208-01/AUDIT.md and retained pass/fail TRX.


## Storage assessment glyph fix and stronger role colors · 08/12/2026

Owner rc.20 screenshots expose a File View template bug: Geometry-valued icon
converter was bound to TextBlock.Text with Segoe Fluent Icons. Its serialized path
rendered as missing-glyph boxes and displaced the real label. Replace it with a
fixed-size vector Path and a separate Segoe UI label/grid column. Both tree/file
badges use green(Recommended),blue(Safe),amber(Review),violet(Protected), subtle
background/border, a color rail and semibold labels; width148. Role-colored map
and legend use the same hue meanings. Categories, eligibility, filters and delete
executors are unchanged; Temp remains a candidate, not a guarantee of junk.
New supplied-data WPF test instantiates the real File View template for all four
categories, asserts one geometry Path/readable Vietnamese/font/reason tooltip and
bounds, and captures a PNG. Focused30/30 passed; no real scan/deletion/Windows
settings. UI-only scope: the prior1568 full core gate is a baseline, not a new full
run for this render-only fix. Fresh rc.21 publish/local update pending.


Installed rc.21 local update completed, kernel installer exit0; all ten target
hashes verified with rollback backup retained, no processes killed/settings changed.
Version1.0.1-rc.21+403d2039081c045e6b4b32302455a66cf0708194;
UI DLL SHA256 D9A09ED30D943FDF67A43B32D65F594CD4103F098B926192738EA9E49363E7AB.
Normal official app opened, rc.21 footer observed, Storage chooser left open for
owner review. Four-group supplied-data capture was visually inspected: vector
icons and Vietnamese labels readable, distinct green/blue/amber/violet badges.
No C: rescan, delete or Windows repair run in this UI-only iteration. Focused30/30,
0warnings/errors; prior full core gate remains the baseline, not rerun here.
Evidence:artifacts/storage-badges-rc21-20261208-01/.
## Installed rc.20 storage filter verification · 08/12/2026

Current installed UI:1.0.1-rc.20+9178b7d0c45489b3e4924c89e5c7b4cf5031eb41.
Nexalyt.dll SHA256:6D5C6FEF06CB1B4EDF21581F6D24B50D875F7CB41FA07B578DA8F239255FBBB1.
Scoped ten-file update completed with backup/no killed processes/no settings changes.
Owned installed fixture AllConfirmed=true: mode switch, empty Temp table/map, Review
filter, select/preview/cancel, exact file permanent deletion, folder Recycle identity
and permanent folder removal;451 unselected hashes preserved. Captures1280/960/720.
Read-only installed C:927595files,329903195222logical bytes,81.18s including four
filters. Enumeration ended (More=false), but Partial=true/357skipped regions remains
explicit: no all-access/full-MFT/every-volume-content claim. Map6693cells.
Measured filters:Recommended5files/0.934s,Safe4/1.264s,Review716055/6.596s cold,
Protected211531/1.435s warm. Counts and map bytes partition observed files/bytes.
Policy evaluations1886/0/925709/0 respectively; metadata cache is not deletion
permission. Datasets differ from rc.18/19, so these are finite observations, not a
controlled benchmark speedup ratio. UI-only guard null, peak CPU1.2514%, peak private
273498112bytes. This component trial did not include Live/sensor helpers. All trial
processes exited normally(kernel0); no real user data deleted/settings changed.
Normal official app then opened, footer rc.20 verified, Live visible at5seconds,
and Storage pre-scan chooser left open for owner review. That is not combined Live
plus scan qualification/endurance. Full gate1568/1568/0skipped and packaging27 passed.

Remaining: category/search filtering intentionally uses flat file results plus
filtered map; returning to Tree clears file filters. Map retains4096 largest exact
files plus explicit extension aggregates; tree/search can browse indexed metadata,
not every file is a separately rendered root-map tile. No MFT reader, no complete
WizTree parity, no physical mixed-monitor/DPI/endurance qualification. New rows are
labelled Tự xem xét, not already selected or guaranteed junk; checkboxes determine
delete preview targets. Guard, normal-account deletion admission and confirmations
remain. No merge/push/release. Receipts:artifacts/storage-parent-memo-rc20-20261208-01/.

Earlier rc.18/19 records below are preserved intermediate evidence.

## Storage filters, mode switching and map synchronization · 08/12/2026

Owner screenshots demonstrate stale unfiltered rows during a long metadata
query, a disabled preview without an actionable reason, mismatched focused vs
checked entries, and inconsistent assessment styling between tree/file views.
The fix clears old table/map data immediately on query start, never falls back
to a retained scan sample for empty indexed results, applies classification and
search to map bytes too, and reports matching count/bytes. Query-time policy
roots are snapshotted only for metadata classification; execution still validates
fresh roots, exact identities/attributes/ACLs and confirmed selection. Native
policy pin review is documented in docs/STORAGE-DELETE-REVIEW.md.
Tree mode clears file filters; category/search use file mode. Pending queries
explicitly disallow preview at the model boundary, with disabled-button guidance.
Map click focuses rather than secretly adding deletion checkmarks. Footer shows
focused path or explicit checked count. Matching rows scroll into view; map hover
shows actual path/size, extension-specific colors and byte legends replace the
mostly generic color legend. File rows and tree share assessment colors/icons.
Wildcard basename/full-path matching supports * and ?; no regex/MFT/parity claim.
Full safe gate passed 1566/1566 (0 skipped), packaging 27/27; final focused
storage tests 27/27 passed after the pending-tree visibility adjustment. Fresh
installed effect/filter qualification is pending.


Installed rc.18 fixture AllConfirmed=true; 451 unselected hashes preserved.
Read-only C: qualification recorded 610,813 files, 256,668,179,261 logical bytes,
partial=true,271 skipped,More=true after the 3-minute scan budget. Four categories
matched (Recommended5/Safe4/Review590488/Protected20316), map bytes were filtered.
Cold classification38.59s/Safe24.64s/Review32.48s/Protected4.47s was judged too slow;
rc.18 is not the final closeout. UI-only guard null, peak2.155% in a finite interval
(not three consecutive highs), private268562432 bytes. No data deleted/settings changed.
Follow-up caches read-only labels by immutable index record, capped4MiB, invalidated
on root signature changes, a10-minute TTL or a pending Temp age threshold; appended
records start unknown. Preview/execution never consult this cache. Query progress
reports read/total/matching counts at most every500ms. New fixtures assert cache
reuse, append and expiration. Fresh gate/installed rc.19 verification pending.

Core gate passed1567/1567,0skipped,0build warnings/errors,packaging27/27.
After the final UI-name/drive-selection ordering and branch/query busy-state
adjustments, focused29/29 passed on final source. Drive loading now publishes
ready state before list notification; ItemsSource is updated before SelectedItem.
The WPF drive-loading fixture uses the dispatcher context matching the app.
Span containment preserves the old expression (cross-product test); Temp filters
skip impossible non-Temp candidates before policy classification. Scope/identity/
ACL/consent/native executors are unchanged. Filter/cache/progress source is ready
for fresh installed rc.19 qualification; no efficacy/parity/endurance claim yet.

Installed rc.19 passed the owned fixture (all451 unselected hashes preserved).
Read-only C:896709files,326331360597logical bytes,partial=true,356skipped,More=true.
UI-only guard null; peak3.138% in a finite interval (not3consecutive high intervals),
private265183232bytes. Temp4.229s/Safe3.551s; coldReview46.943s/894833evaluations;
warmProtected5.595s/0evaluations. These datasets differ from rc.18; not a controlled
speedup ratio. ColdReview latency is still judged unacceptable, so rc.19 is not
claimed final. Further query-only parent memo keeps4096/4MiB recent parent results,
validates each leaf spelling/attributes/exact critical root, and falls back to the
full rule for ambiguous/volume-root/Temp cases. Full-vs-fast category cross-product
plus5000-parent eviction tests passed in focused29/29. No preview/executor reads
this memo. Full gate and installed rc.20 qualification pending.

Parent memo source gate passed1568/1568,0skipped,0warnings/errors;27packaging checks
passed. Exact source/policy/native checks passed. rc.20 fresh installed qualification
is pending; all code changes are now frozen for that verification.
## Detailed map, pre-scan chooser and CPU work reduction · 08/12/2026

Installed rc.17 qualification (08/12/2026): official UI file version
1.0.1-rc.17+6e3d3aecf6f8f40e5319d4c3b9135e50487012a7; Nexalyt.dll SHA256
4FEDDC0C024F23BA312F7A7EBA69C35490F5C9BB72E39410CD4B11CC963FF1D1.
Scoped ten-file update completed, backup retained; no process killed/settings changed.
Owned installed fixture receipt AllConfirmed=true: select/preview/cancel, exact file
permanent delete, folder Recycle identity and permanent folder removal; all 451
unselected hashes preserved. Layout captures at 1280x800, 960x650 and 720x600 retained.
Read-only installed C: trial completed normally in 74.24s: 918,252 files,
329,502,815,879 logical bytes, 6,694 map cells. Partial=true with 357 skipped regions;
not an all-access/MFT/complete-volume claim. UI-only 2s sampling peak CPU 1.049%,
peak private 241,500,160 bytes, resource guard null. This trial did not start Live or
sensors and cannot establish combined-process performance. Ordinary installed
product was separately opened, its existing Live/sensor flow started normally,
and C: scanned read-only (918,255 observed files); Users/account branches expanded.
Overview still displayed Live and current sensor values at 00:02:40, then returned
to Storage for owner review. No recurrence was observed during this finite run.
External 65-point/130s observation captured UI + CollectorHost only (elevated
SensorHost was not included): peak 1.7135%, mean 0.5050%, peak private 196,980,736
bytes across those two processes. These are NOT combined sensor/admin figures.
Internal unchanged resource guard remained active; no endurance/universal fix claim.
Receipts: artifacts/storage-map-detail-rc17-20261208-01/.

The owner rejected rc.16's coarse immediate-child map and empty pre-scan view,
and supplied a CpuBudgetExceeded incident (three adjacent intervals above 2%,
UI-process CPU dominant; no memory-budget failure). Current changes retain the
2-percent/three-interval/350-MiB guards and the existing deletion boundary.

A bounded descendant-file map now groups unshown files by extension with exact
observed-byte accounting. Group tiles cannot authorize deletion. One retained
WPF drawing replaces thousands of interactive/styled elements; hit testing and
keyboard selection use that same geometry. The pre-scan state offers only source
selection, Scan and folder choice, switching to results afterward; assessment
badges distinguish protected entries, Temp candidates and user choice.

Session-only directory checkpoints and a bounded last-page/map cache avoid
unrelated full-index reads. Non-contiguous append invalidates the range shortcut.
Only retained file rows receive deletion-policy assessment; scan/query work yields
against measured CPU of the current process rather than arbitrary I/O waiting.
Guard-triggered cancellation is reported as ResourceGuard, not a reader failure.

Verification so far: focused 31/31 and ReleaseReview 1564/1564, no skips;
repository/tooling/native-boundary/website and packaging 27 passed, zero build
warnings/errors. New regressions verify two branch records instead of >3000,
cache invalidation, a >200-cell descendant map with exact area/bytes, landing
accessibility and existing selected-file/folder consent behavior. Installed
captures, own-process CPU observation and combined Live qualification remain
pending for the new build; do not claim the supplied incident is fully resolved.


## Direct-action tree · installed rc.16 qualification · 08/12/2026

Installed 1.0.1-rc.16+f60a629d62242a40072d248d6d3e3a055cdc31d2;
UI DLL SHA256 B043D3136EACBD9AD4323647F00C0BEA76B3964F76FA630D18E71DBFEC0E76F4.
The manifest/source revision and informational version agree; rc.15's stale
informational suffix was corrected without changing the selected-delete boundary.
Both update backups and earlier qualification/draft evidence are retained.

Fresh installed fixture 6053890b47954beb874e95133903a8e0 completed AllConfirmed=true,
normal process exit 0: 451 direct children across pages, full folder totals,
actual view/model/executor preview cancellation, exact selected-file permanent
delete, full nested-folder default Shell recycle with identity proof, and explicit
permanent folder deletion including an empty child. All 451 unselected original
hashes survived. No real user file or Windows setting was changed. Every installed
UI inventory hash matches the manifest; no qualification UI process remains.

Actual installed component captures/layout checks passed 1280x800, 960x650 and
720x600. The separate final 30-case regression covers 440x320 through 1280x800,
125/150-percent layout transforms, 24 nested levels and complete cancelled folder
previews. The earlier complete ReleaseReview passed 1562/1562, zero skips, plus
27 packaging checks; final responsive refinements then passed the focused suite.
These are finite component/fixture observations, not physical mixed-monitor DPI,
full-device coverage, MFT parity, universal performance or owner visual acceptance.
Source effects/consent/journal protections remain unchanged.

Evidence: artifacts/storage-tree-ui-rc16-20261208-01/qualification-summary.json,
installed-trial-result.json, owned-trial-exit.json and owned-layout-1280/960/720.png.
Full/focused TRX evidence and the localization failure preceding its fix remain
under artifacts/storage-tree-ui-rc15-20261208-01. Owner UI review is still pending.


## Map above the direct-action tree · 08/12/2026

Implemented the owner-approved map-above/tree-below layout. The lazy tree remains
one direct file/folder selection surface, with expandable/paged branches, exact
paths, observed sizes, parent-relative shares and an optional deletion-assessment
column. Type/size/assessment map colors do not change deletion eligibility.
Map clicks synchronize exact-path selection with the tree; selecting a parent
highlights its represented descendants. Selected byte summaries collapse nested
roots so parent/child selection does not double-count. Sorting invalidates cached
branches. Deep indentation is capped visually; full paths remain available.

Narrow workspaces move the same filter/color controls into options; short frames
collapse the secondary map to retain the tree and consent action. Existing all-file
search/paging, scan stop/continue, full subtree admission, recycle-by-default,
explicit permanent deletion, single-use consent and protected journaling remain.
A separate localization timeout found by the full gate now preserves original
text instead of terminating the UI. No time/resource/security guard was relaxed.

Verification: 29 focused storage cases passed under the Windows account after
sandbox DPAPI was unavailable; full ReleaseReview then passed 1562/1562 with no
skips and packaging 27. Final responsive follow-up passed 30 focused cases,
including 440x320 through 1280x800, 125/150-percent layout transforms, 24 nested
levels, whole-folder preview cancellation and map color semantics. Transformed
layout is not physical mixed-monitor DPI proof. A concurrent build was blocked by
the existing testhost; it was rerun sequentially without terminating any process.

Candidate rc.15 installed qualification is being prepared with a fresh uniquely
named owned fixture; installed/effect/visual acceptance is still pending here.
No real user data or Windows settings changed. Existing coverage/index/depth/
permission bounds remain explicit; no MFT/WizTree feature-parity claim.


## Disk workspace · installed rc.14 verified scope · 08/12/2026

Installed 1.0.1-rc.14, functional source 14911d5a530d1ebe9b9041723306c64ff9e70317,
DLL SHA256 19691ACF4FC480586D8B803E6F694E4D840300D2FEAF06F3CABE1169E74D7EC0.
The owner's rejection of rc.10 remains valid; this is a rebuilt workspace, not
a retroactive UI acceptance. Layout references are the official WizTree and
WinDirStat tree/map interaction descriptions; no upstream implementation copied.

Read-only C: qualification on this exact installed DLL produced 916362 files,
329424580208 observed logical bytes (306.8 GiB), 133 live result updates and
a rendered expanded tree plus map. Elapsed 91.24 seconds is one finite run, not
a performance guarantee. Traversal has no continuation left; 357 skipped
items/regions make coverage explicitly partial. Permission/link/offline gaps
are not counted as fully scanned, and logical bytes are not reclaimable space.
No real user file was deleted or Windows setting changed.

The fresh installed owned trial completed AllConfirmed=true and held-process
exit 0: full-index navigation/paging, correct folder totals, cancellation, exact
selected-file deletion, complete subtree preview, default Shell recycling with
identity proof and separately explicit permanent folder deletion. All 451
unselected original hashes survived. Source regressions: 163 related passed;
62 final focused passed, no skips. Doctor, 461-source repository/manifest,
tooling and 27 packaging checks passed; builds have zero warnings/errors.

Actual normal-shell UI in rc.12 exercised the native folder picker, selected
folder preview and file-only preview, and cancelled both; the owned file hash
remained unchanged. That observation found stale checkbox display after clear
and tiny sizes rounding to zero. Follow-up fixes forward entry notifications
to actual WPF checkbox bindings (regression-tested), detach unloaded tree
subscriptions, retain exact sub-KiB bytes, expose/copy full preview paths, and
remove stale progress hints. rc.14 repeats installed fixture and C: checks.

Scope map is independent of list pages. The lazy tree opens in place, releases
collapsed branches and keeps selected paths. Large preview uses virtualized
rows. Prefix/UTF-8 session indexing preserves exact UTF-16 names, including
unpaired-surrogate fallback; no per-file end-seek/length probes. A bounded live
root summary appears during scan. Stop and index quota retain readable results;
every deletion still requires complete fresh target admission and consent.

Receipts/captures: artifacts/storage-workspace-rc14-20261208-01/qualification-summary.json,
installed-trial-result.json and read-c-result.json/png. Earlier rc.11-13 evidence
is retained separately. All new qualification UI/helper processes exited.
The one old invisible UI PID14536 was force-stopped only after separate owner
consent; its collector19812 exited normally 0, receipt under rc.11.

Limits remain explicit: ordinary account, local fixed NTFS deletion, 40 selected
roots, complete inspection bounded to 100000 entries/64 MiB/depth128/two minutes
per root, 512 MiB session index, 10000 expanded tree nodes with collapse/reload.
The map groups the largest immediate children plus explicit smaller remainder;
it does not render a million native file rectangles or implement MFT scanning.
System/security roots and unsafe linked/changed targets stay protected. No ACL
repair, implicit privilege escalation, atomic-snapshot/rollback guarantee,
full-device coverage, commercial sign-off or 100-percent perfection claim.
Owner visual acceptance remains pending.


## Disk workspace revision after owner rejection · 08/12/2026

The owner rejected rc.10 usability; its finite owned deletion receipts remain
historical, not UI acceptance. Current work replaces drill-only browsing with
a lazy inline tree and a side-by-side scope map independent of list pagination.
Compact prefix/UTF-8 session metadata removes repeated directory text and
per-record length/seek calls. Bounded live root summaries populate during scan;
stop/quota retain readable results, with full fresh deletion admission unchanged.
System C: scanning is a read-only qualification scope; deletion remains owned
fixtures only. No 100-percent/commercial completion claim is made.


## Disk browser and selected deletion · verified installed rc.10 · 08/12/2026

Installed 1.0.1-rc.10, functional source e4298b0c7bf3b590c6cad510d3d1511f765a7bc1,
DLL SHA256 B246BA1F86FB84DC699E9480C92031BB886EAC2B04EB9C7CC3AB28F2F86CF0EE.
Fresh installed qualification AllConfirmed=true; held trial process exited 0.
Full-index browsing reached 451 unique direct children and correct nested totals
(452 files/4502 logical bytes). Actual view/model/executor cancellation preserved
the selected file; confirmed selected-file permanent deletion, complete nested
folder preview/default Shell recycling with identity proof, and separately
explicit permanent folder deletion (including an empty child) all passed.
All 451 unselected original file hashes and retained directories were preserved.
No real user data, ACLs or Windows settings were changed.

Installed page captures at 1280x800 and 960x650 verified map presence and filter
non-overlap; a visual follow-up fixed category/order overlap and missing local
selector styling found in rc.9. The normal installed shell opened the correct
page; all controls fit the observed workspace, normal close left no Nexalyt
processes/helpers. Default Live was paused before inspecting the page.
No delete effect was triggered through Computer Use.

Related regression suite: 161 passed; final focused storage/layout suite: 45
passed, zero skipped. Build zero warnings/errors; doctor, source/repository,
tooling and packaging 27 passed. Receipts and layout captures:
artifacts/storage-browser-rc10-20261208-01/qualification-summary.json and
installed-trial-result.json. rc.9 evidence is retained separately, not rewritten.

Product behavior: files and whole folders are selectable; unknown data stays
Review, Temp recommendation levels require existing evidence. One Xóa… route
shows the full subtree and lets the user choose Recycle (default) or explicit
Permanent. No silent permanent fallback. Subtree digest/identity recheck,
single-use five-minute consent, private journal and stop-on-conflict remain.
The map shows observed logical sizes for this page plus an explicit remainder;
it is not an NTFS MFT reader or proof that all disk space is accounted for.

Limits: 40 selected roots, 100000 entries/64 MiB accounted metadata/depth128/two
minutes per inspected subtree; fixed local NTFS, ordinary account permissions.
Inaccessible/unsupported/linked targets report a reason without ACL repair or
implicit privilege escalation. Recycling does not immediately free disk space.
A failure during permanent folder removal can leave a partially processed
subtree; no automatic rollback is claimed. Same-account races and full
compatibility/endurance/commercial acceptance remain outside this finite proof.
Review: docs/STORAGE-DELETE-REVIEW.md.


## Disk browser and selected-folder deletion · implementation 08/12/2026

Approved compact browser/treemap is implemented. Full-index folder navigation,
proportional map with explicit out-of-page remainder, persistent selected roots,
Temp candidate filters and a single preview/confirmation route replace the old
read-only-folder/sample presentation. Complete subtree metadata admission permits
ordinary files/folders while protecting actual system/security roots. Default
Shell recycling has a callback veto against permanent fallback; permanent mode
is separately explicit. Complete digest recheck, five-minute single-use consent,
held identities, cancellation and private operation journal remain mandatory.

Build has zero warnings/errors; related regression suite passed 161 cases.
Doctor, repository/source-manifest, tooling and 27 packaging checks passed.
Fresh installed qualification is still pending at this checkpoint; installed
product remains rc.8 until the scoped candidate update. No real user data or
Windows setting was changed. Native/effect review: docs/STORAGE-DELETE-REVIEW.md.
Ordinary account access failures and unsupported filesystems are reported rather
than bypassed; this is not an atomic filesystem snapshot or commercial sign-off.


## Advanced depth verified local candidate · 08/12/2026

Installed 1.0.1-rc.8, functional source 7c23c601e9fc00f2ddc0faae5e6cf6805d83048b,
DLL SHA256 CEF6411CC270C80C6A870E27ED2F445CB059F0DB2DD95CE34E1E58B98027DC6A.
The fresh owned installed trial completed with AllConfirmed=true and a confirmed
held-process exit code 0. The exact DLL ran the registered fake uninstaller,
reloaded its before-uninstall checkpoint, verified registration absence, backed
up/deleted/restored ordinary residue, and previewed/deleted/restored one protected
ProgramData data file through the existing same-account broker. Content hashes
matched after restore. Storage reached 4,501 unique files through all indexed
pages, found the tiny selected file through global search, deleted exactly that
one owned byte through preview/execution and retired the consumed result.

Independent postcheck matched all 4,506 other initial owned file hashes, the
protected ProgramData hash and absent fake registration. No installed Nexalyt or
owned helper process remained. No real app was uninstalled, no user data was
deleted, no Windows setting/tweak was applied. Fresh trial folders, backups and
receipts remain as evidence; no broad cleanup or ACL repair was performed.

Relevant regression selection: 122/122 passed; final compact UI/copy follow-up:
28/28 passed. Builds had zero warnings/errors. Doctor, repository/tooling and
27 packaging regressions passed. CUA observed storage/uninstaller layout,
expanded data scope and normal close; final rc.8 storage options/folder picker
opened and cancelled normally. Entering the native picker path could not be
automated (element unavailable in cached app state), so that full click-through
is not claimed. The same exact installed model/executor fixture is confirmed.

Supported functional v1 scope is ready for owner review, not universal disk/app
coverage or proof of performance gains. The previous section explains access,
512 MiB index, scan budgets and 4,096-file uninstall-evidence limitations.
Other services/tasks/WinUtil functions retain their earlier finite qualification;
this increment did not apply real host service/task changes or WinUtil tweaks.
Receipts: artifacts/advanced-depth-rc8-20261208-01/qualification-summary.json
and installed-trial-result.json. Prior rc.7 trial remains separately preserved.
No merge/push/tag/public release.

## Advanced depth candidate · 08/12/2026

Current owner scope: full observed-file search, explicit application-data scopes,
and selected administrative residue operations. Storage now writes session-only
metadata into a private DeleteOnClose index (512 MiB maximum), searches/sorts all
indexed files and pages 200 rows at a time. Continuation advances the filesystem
cursor; search does not reread source files. Traversal time/depth/entry/access gaps
remain explicit. A disk/index write failure stops admission rather than silently
losing observed records. Folder totals are observed logical metadata, not unique
physical allocation or a promise of full disk coverage.

Before uninstall, users may explicitly add up to eight non-overlapping private
application folders under Local/Roaming AppData or ProgramData. Shared/system and
credential roots remain excluded. No publisher/name heuristic establishes ownership;
the user confirms the scope. Before/after unchanged metadata and fresh registration
absence are required. Checkpoints preserve the scopes; new/modified/unobserved files
remain unselected. The 4,096-file evidence sample and 2 MiB checkpoint are still
bounded and must not be described as exhaustive application residue coverage.

Selected supported residue files can request the existing same-account broker for
preview/delete/restore when DELETE access requires elevation. A new fixed helper
uses the existing peer PID/start/session/install checks, bounded framing, scoped
40-file plans, held identity/ACL/reparse/stream checks, encrypted streaming backups,
journal and CreateNew hash-verified restore. Default cleanup/journal access still
requires a normal token. No new native import, dependency, ACL repair, recursive
folder deletion, arbitrary command or automatic Windows tweak was introduced.
Shared readers remain rejected for private backup reads; restored ordinary targets
may have read sharing while retaining trusted-writer checks. The unchanged existing
service-test source pin was synchronized with its baseline canonical content.

Build: zero warnings/errors. Relevant regression selection: 122 passed, no skips;
doctor, repository/tooling and 27 packaging checks passed. Installed rc.7 isolated
qualification remains pending; this candidate is not yet accepted or released.

## Advanced tools completion candidate · 07/12/2026

Owner approved a fresh private maintenance journal while preserving the old
store. The actual UI created Nexalyt.Maintenance.Recovered; the old 171 children
and their permissions were not changed or imported as recovery authority.
The journal blocker is cleared for the new store, not repaired retroactively.

Storage now reads additional bounded groups (20 × 200 retained files); each group
re-reads current metadata, is not a snapshot and must not be summed with earlier
group totals. A failed new scan cannot re-authorize or describe stale results as
success. Uninstall before/after observation now uses 3 minutes / 200,000 entries /
4,096 retained files with progress and cancellation. Private multipart checkpoints
retain up to 2 MiB and reject incomplete latest generations rather than falling
back to older deletion evidence. Generic journal history remains newest-first.

Small-window storage gives results priority over secondary charts. Uninstaller
columns adapt while details retain full metadata. Actual 1153×733 UI inspection
confirmed accessible results/actions and normal close. Shared HKCU uninstall
view is read once; HKLM 32/64 remains separate. The actual inventory now shows
366 Win32 rows rather than duplicate shared HKCU entries. Individual supported
service changes no longer require the Expert profile; all existing policy,
identity, dependency, confirmation, journal and UAC guards remain. WinUtil keeps
all upstream functions, fits its authored canvas to the finite viewport, retains
inner scrolling and exposes its own scope/log/Undo limitations.

Final code: focused07 61/61, focused10 22/22; broad11 in two fresh processes passed
18 + 1,517 = 1,535 tests, with zero failed/skipped within the explicitly safe
selection. Excludes the real power-plan mutation and six outside-scope WPF cases;
not an all-tests claim. Doctor, repository (451 files), tooling/native boundary
and 27 packaging regressions pass. No new native binding/dependency or guard
bypass. Earlier failed focused runs are retained and not reported as passes.

Not yet a full runtime sign-off: protected installed UI still needs the reviewed
candidate update, backup and hash verification. Fresh owned service/task and fake
uninstaller fixtures are prepared but have not run. Existing Windows services,
tasks, apps and user files were not changed; no WinUtil tweak executed. No merge,
push or release. Concrete review, receipts and bounded runtime plan:
artifacts/advanced-completion-20261207-01/REVIEW.md.


## Corrected cross-runspace close lifecycle · 07/12/2026

Owner reports that a7092e4 still cannot close even with Stop selected. Its prior
single-runspace fixtures and passing broad suite did not qualify the actual
embedded close route. This entry supersedes that close qualification.

Confirmed defect: upstream New-WinUtilSessionState exports the shared sync table
and fixed variables into a separate STA UI runspace, not arbitrary main-runspace
globals. Receive-NexalytCloseRequest therefore never saw the loader's global
control pipe. Generation now stores that exact authenticated stream in sync
before session-state construction; only the UI timer consumes it. Original
upstream functions, operational controls and job shutdown semantics are retained.

A pending approved close now bypasses MinimizeOnClose on its terminal retry.
Explicit Exit intent survives the async wait and is cleared by Keep open.
Per-pipe one-byte exchanges stay serialized until their own acknowledgement,
even when the caller cancels its wait; a late reply cannot become the next Stop
choice's acknowledgement. Failed channels are not reused. The caption identifies
maintenance, measurements, sensors, recording or helper shutdown phases.
No native binding, process-tree kill, Windows operation or guard bypass added.

New regression fixtures execute the pinned upstream session-state builder and
the real adapter inside a separate STA runspace in an owned normal-token child.
They assert that the main-runspace global is absent from that UI, simulate work,
run Wait and Stop, then assert child normal exit before the actual MainWindow
Closed event with MinimizeOnClose enabled. Another real private-pipe fixture
cancels Wait, receives its delayed reply, then confirms the following Stop reply.
No upstream executor, visible window, UAC, collector or Windows change runs.
Build03 has zero warnings/errors; regression02 passed 3/3 and focused03 passed
23/23. Source/tooling/packaging checks pass. Actual interactive Nexalyt/UAC and
Windows-mutating close behavior remain untested; fixtures are not proof for all
Windows workloads. Review folder: artifacts/review/Nexalyt-Close-Fix-20261207.

Final03 broad safe coverage passed in two fresh testhost processes: 18/18
DashboardHistory cases plus 1511/1511 remaining cases (1529 total), no failed or
skipped tests. Logs: artifacts/close-runspace-dashboard03.log and
artifacts/close-runspace-remainder03.log. The delivered 13 output files match
the tested build; Desktop DLL SHA256:
A8D373038E38A92DF6D94F6F7B1BF769997717E727F6386A3DBA92FADD40BFF0.

## Advanced navigation and close choices · 07/12/2026

Advanced subnavigation now uses plain labels, muted selection and a thin active
marker; all four destinations remain available. The previous close hang came
from treating an idle embedded WinUtil session as maintenance work while never
requesting its window to close.

The existing private, current-user, child-PID-attested payload pipe now stays
open for two fixed lifecycle bytes: close when idle, or explicitly stop work and
close. No script, executable or arguments are accepted on this channel. Busy,
unknown replies, disconnects and acknowledgement timeouts cannot authorize
abandoning a child. Nexalyt still awaits its actual normal process exit.

When work or unsaved recordings exist, a themed combo dialog defaults to Wait.
Wait leaves scans/recordings running and closes after they finish. Stop and close
cancels cancellable maintenance between steps and uses upstream WinUtil's own
stop-queue/ForceClose workflow; its main thread owns worker-pool shutdown.
Keep open cancels the pending wait. Already-applied changes are not rolled back.
This is not an unconditional force-kill: servicing and installers that cannot
stop must finish safely. The dialog states this limitation explicitly.

Release build has zero warnings/errors. Focused final03: 20/20 passed, including
unshown dialog selection, cancellation, real private-pipe harmless payloads,
supplied idle/active/queued/refused close states, retained process ownership,
full upstream parity and 336 presentation combinations. An initial offscreen
fixture incorrectly assigned an unshown Window owner; it now builds an unowned
dialog without displaying a real window. Repository/tooling/packaging checks
pass. No computer use, actual UAC/WinUtil launch, Windows mutation, merge, push
or release occurred. Actual elevated embedding and Windows effects remain
unqualified. Review output is artifacts/review/Nexalyt-Close-Options-20261207-03;
13 copied output files match the tested build, including the Desktop DLL.
Closing also cancels cleanup-preview preparation in Wait mode, so it cannot
return a fresh approval to a closing window. Ordinary scans/recordings retain
Wait semantics. The hidden WinUtil fixture now pumps within its already-declared
25-second observation bound (26-second outer pump), rather than the unrelated
3-second default; production deadlines are unchanged. Earlier mixed-run hang
and preview/fixture failures are preserved in artifacts/close-ui-full-final.log
and artifacts/close-ui-final-remainder.log, not presented as passing evidence.

Final03 safe broad coverage: 18/18 DashboardHistory cases and 1508/1508
remaining cases passed in separate fresh testhost processes (1526 total). This
is split-process coverage, not a claimed all-in-one-process pass. Final logs:
artifacts/close-ui-final03-dashboard.log and artifacts/close-ui-final03-remainder.log.

## Compact window polish and maximized startup · 07/12/2026

Owner approves opening maximized by default while preserving a usable restored
window. App startup now sets MainWindow.WindowState to Maximized; saved dimensions
still serve the Restore size. This is normal maximization, not F11 fullscreen,
and does not change the display configuration. Constructor-only/offscreen tests
still create unshown normal windows; no startup/UAC trial is performed here.

WinUtil buttons now use content-driven height plus a 32-DIP minimum so local
Padding=10 on update-profile actions cannot clip their text. Tiny clear/icon
controls retain usable width. The outer viewport uses an orientation-aware
12-DIP scrollbar with a nonzero thumb instead of the upstream rotated fixed-width
track. Switching the actual main WinUtil tab resets the outer scroll to Home;
bubbled selection events inside a page do not reset its scroll. Original
operational controls, functions, catalogs, presets and handlers remain intact.

The Nexalyt navigation footer now owns a separate 64-DIP row instead of painting
behind scrolling menu entries. WinUtil hides duplicate maintenance/history hero
shortcuts to retain content height at narrow widths; those destinations remain
in the main navigation. Activity status in the caption sizes to its text instead
of squeezing a label into an icon-sized button. Other page workflows and guards
are unchanged.

Build03: zero warnings/errors. The strengthened supplied-data presentation fixture
passes 336 viewport/tab combinations and now checks visible scroll thumbs and
vertical bounds of all presented button labels, including the authored Updates
and ISO surfaces. The unshown restored-shell fixture checks footer/menu separation
and compact WinUtil header at 560x420, 900x600, 1200x720 and 1920x1080. Its first
attempt exposed test-only relative resource URI initialization; Application.LoadComponent
fixed the fixture and its isolated check passes. Focus02 passed the other 11 cases;
final safe broad results are recorded below.

Final safe broad Build03: 1521/1521 passed in
artifacts/test-results/winutil-compact-full03.trx, with the same explicit
exclusions for real Power Plan mutation and six visible-window methods (one
has two data rows). This includes the restored-shell case and all WinUtil
cases. No tests were silently skipped and no Windows executors were admitted.
The new review directory has 13 files verified against the tested output. All fixture windows are unshown or
owned hidden native parents; no Computer Use, UAC, real WinUtil operations, Windows
settings change, merge, push or publication. Interactive elevated resize/multi-
monitor qualification remains outstanding.


## WinUtil child origin and screen coverage correction · 07/12/2026

The owner screenshot exposed a gap in the prior qualification: size and DPI
matching did not prove that the child stayed at parent-client origin 0,0.
The old resize cache ignored position-only changes, applied native geometry
before WPF setters, retained centered startup placement and retained upstream
DragMove on embedded content. A white captioned STATIC host then exposed the
misplaced child and clipped the opposite edges.

The adapter now disables centered startup, sets WPF geometry first and native
geometry last, and checks the actual child rectangle mapped into its verified
parent client space even when dimensions stay unchanged. Two read-only bindings
are added in the pinned adapter: GetWindowRect and MapWindowPoints, operating on
owned child/parent HWNDs with parent PID and relationship checks. Loaded, size,
location and DPI changes request coalesced correction; the existing timer remains
a fallback. Embedded DragMove is suppressed while popup handling and standalone
fallback dragging are retained. The generator now uses seven inverse-verified
anchors, preserving the complete original source apart from scoped UI adapters.
The host is a caption-free clipped black rectangle, not a white text control.

When the viewport cannot fit the upstream authored 800x600 minimum canvas, a
finite inner ScrollViewer retains access to controls. It does not enlarge the
native child beyond its host. No machine-specific scale/resolution is hardcoded.
The existing body lists keep their bounded viewport layout and scrolling.

Before-fix owned fixtures: 0/2 passed after injecting a position-only 121,87 drift;
artifacts/test-results/winutil-position-reproduced.trx records the origin/edge
failure. After correction both passed. Final Build03: zero warnings/errors;
11/11 related cases passed in winutil-geometry-final03.trx, including negative
screen coordinates, an inset host, visual detach/restore, grow/shrink, drift after
show and matching default/Per-Monitor V2 contexts. The presentation fixture checks
336 combinations: eight physical frame shapes (800x600 through 4K, ultrawide and
portrait), seven scales 100-300%, six tabs; scroll access is asserted for short
and narrow frames. Mock drag checks preserve the standalone-only behavior.

The fixture source/XAML/theme data are supplied; no upstream executor, inventory,
UAC or real Windows task runs. Actual elevated multi-monitor movement, mixed DPI
hardware and popups still need interactive owner qualification. The earlier broad
1519/1519 result belongs to its prior snapshot; this change uses the complete
relevant module gate. Original upstream hash remains unchanged. No Computer Use,
Windows settings change, merge, push or release publication occurred.

Geometry semantics follow [MoveWindow](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-movewindow)
and [MapWindowPoints](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-mapwindowpoints).


## Direct embedded WinUtil workspace and DPI · 07/12/2026

Owner requests the full inner WinUtil UI to match Nexalyt, without the six-card
launcher, with automatic tab entry/loading feedback. The workspace now makes
one automatic launch attempt when actually visible inside a Window. UAC remains
required; cancellation, child exit and tab revisits do not cause a prompt loop.
An explicit Reopen button handles later attempts. The spinner stops when hidden,
unloaded or ready, and appears while initialization/remaining work is pending.
No UAC or actual upstream Windows executor is run by these development checks.

The adapter transforms only presentation: all original operational control names
are retained, navigation wraps on its own row, search/actions use a separate row,
and AppX has a direct sixth toggle using the existing upstream tab dispatcher.
Rounded button templates, keyboard focus, selected cards, panel surfaces, combo
boxes and Segoe UI headers share Nexalyt's palette. Original function bodies,
catalogs, preset keys and handlers remain upstream. Six inverse generator patches
recover the entire pinned original text. Template-internal paint element names
are intentionally replaced; they are not operational controls.

DPI correction matches the dedicated child UI thread to the verified parent HWND
before constructing the WPF Window, and rejects unequal contexts before SetParent.
Only four DPI-context bindings are added in the pinned PowerShell adapter:
GetWindowDpiAwarenessContext, GetThreadDpiAwarenessContext,
SetThreadDpiAwarenessContext, AreDpiAwarenessContextsEqual. They concern only owned
UI HWNDs/the child UI thread. No display scaling, registry, compatibility flags
or Windows configuration is modified. WindowChrome is removed from the hosted
client. Native pixels size the HWND; TransformFromDevice converts to WPF DIPs.
Initial size is set before showing, then the existing bounded timer tracks size.
Reference: https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setparent

Build02: zero warnings/errors. Focus02: 10/10 passed, including 24 supplied-data
viewports (six original surfaces at 100/125/150/200% equivalent available space),
operational-name retention, unclipped toolbar labels, private-pipe tamper rejection,
one-shot automatic admission and owned hidden-window attachment/current-DPI size
agreement. The presentation fixture reads only XAML/theme JSON and supplies dummy
cards; it never loads upstream executors or inventories. These are simulated
scaled viewports, not real monitor switching. Actual elevated cross-integrity,
multi-monitor DPI/input/popups and Windows operations remain unqualified. Full
safe regression outcome is recorded below.

Final evidence: safe broad Build02 run passed 1519/1519 in
artifacts/test-results/winutil-interior-full02.trx. Its exclusions remain the
real Power Plan mutation and the six visible-window methods documented in the
previous section; no actual WinUtil Windows operations were admitted.
Build03 adds early child-process WPF DPI-switch initialization before upstream
resources can cache it, and a matching harmless-loader assertion. It also adds
an owned hidden parent in Per-Monitor V2, using a fixture-only
SetThreadDpiAwarenessContext call with finally-restoration of that thread's
original context. Final03 passes 11/11 related cases, including both native
parent contexts. Build03 has zero warnings/errors. No screen scaling or other
Windows setting was modified. Source preflight: 451 files; tooling: 42 boundary
and 8 lifecycle checks; packaging: 27 fixtures. No Computer Use, UAC trial,
actual Windows tweak, merge, push or publication occurred.


## WinUtil UI and verified memory launch · 07/12/2026

The old development-copy launcher rejected WinUtil with a Windows Repair
Program Files requirement. That gate was inappropriate for this route and is
replaced by a bounded verified-memory launch: read at most 2 MiB, validate the
compiled SHA256, send the captured bytes over a random CurrentUserOnly pipe to
the exact owned child PID, validate SHA256 again in the fixed elevated loader,
then parse and run. No mutable script path is executed with elevation. UAC is
still explicit and same-account; different-account credentials are not supported
by the private pipe. No machine execution-policy setting is changed.

The native entry view exposes all six sections with Nexalyt maintenance surfaces,
icons, focus/hover states and short descriptions. The original embedded WinUtil
gets Nexalyt UI brush resources and Segoe UI, preserving semantic error/progress
colors. Section selection navigates only; no preset/config/apply request is
passed. Original controls/catalogs/actions stay upstream, including upstream
English labels and logging/recovery behavior. This is theming and hosting, not
a rewrite of every upstream workflow into Nexalyt controls.

Build03 has zero warnings/errors. Focus02 passed 8/8 before final loader-exit and
fixture assertions; the final safe suite/result is recorded below. The private
pipe fixtures execute only a harmless supplied script without UAC, including
hash mismatch rejection. The hidden embedding fixture uses only the adapter,
checks section 6 navigation and Nexalyt colors, and retains normal-exit handling.
Repository preflight: 450 source files; tooling: 42 boundary/8 lifecycle checks;
packaging: 27 fixture checks. Windows PowerShell 5.1 parses the full generated
payload without executing it. Original source hash remains unchanged; the
four-anchor inverse test still compares the entire upstream text.

Final verification: Build04 zero warnings/errors. Safe broad Build03 run:
1516/1517 passed, one owned collector restart fixture timed out at its existing
5-second read deadline. An isolated rerun on Build04 plus all final WinUtil tests
passed 10/10 (9 WinUtil cases + that restart case), without extending deadlines
or modifying the collector. This does not erase the broad-run timeout evidence.
The broad run explicitly excluded the real Power Plan mutation and six visible-
window methods (one has two data rows) to honor no desktop interaction. Offscreen
VI/EN picker PNGs are retained at artifacts/winutil-ui/native-picker-{vi,en}.png.
Actual UAC/elevated WinUtil startup, cross-integrity DPI/input behavior and real
Windows operations remain untested. No Computer Use, actual WinUtil actions,
Windows changes, merge, push or publication occurred. Earlier protected-file
launch design below is superseded by this section; historical evidence remains.


## Full pinned WinUtil embedding · 07/12/2026

Owner requests the whole WinUtil interface inside Nexalyt, including all upstream
tools. The advanced configuration route now opens the embedded WinUtil workspace.
Legacy Nexalyt tuning recovery stays reachable through its existing history route.

Pinned upstream release 26.11.13, SHA256
E9D05A59D564B4FBB61FCFA1A594504A0F81E8D27C787119E72A99B57DDBE66D.
The original source and MIT notice are retained. scripts/sync-winutil.ps1 generates
the derivative from four checked anchors. Reversing those four modifications
recovers the entire upstream text exactly. AST inspection retains 207 original
functions and 164 authored named controls; all six original tab surfaces parse.
Dynamically generated catalogs, presets, UI builders and embedded assets remain
within that byte/text parity assertion, not inferred from the named-control count.

Runtime design: fixed protected installed script, integrity check, explicit UAC,
a dedicated Windows PowerShell 5.1 process and a WPF HwndHost. The child checks
parent PID/start time/session and window owner before attaching itself. The
adapter resizes the embedded UI, maps minimize/maximize to the Nexalyt window,
and keeps WinUtil's normal job-aware close behavior. Nexalyt tracks the process
through normal exit and shows remaining-work status after its window closes.
No preset/config action is passed by the launcher. Window hosting is the only
adapter change; upstream Windows actions retain upstream behavior and logging.
Those actions do not acquire the guarantees of Nexalyt's old tuning executors.

Evidence: Release build11 has zero warnings/errors. The broad safe regression
on build09 passes 1514/1514 cases in winutil-embed-full-final.trx. A subsequent
presentation refinement for post-window job drain passes all five related cases
on build11 in winutil-embed-delivery.trx, including invalid-parent rejection
before any child window is shown. The real-power-plan test and six
visible-window methods remain explicitly excluded. The new owned hidden fixture
uses a normal-user child, never loads WinUtil itself, and verifies parentage,
size, detach/reattach and process-drain status. Complete payload parses with
Windows PowerShell 5.1.22621.6133. Packaging fixtures pass 27/27.

Limits: elevated cross-integrity embedding, real WinUtil startup/network/provider
behavior, keyboard/DPI/sleep/close qualification and each real Windows action
remain unqualified. No Computer Use, actual UAC, installer execution, real
WinUtil actions, merge, push or publication occurred. Opening the administration
workspace requires the existing protected Program Files installation. The review
output is a development copy and cannot activate that installed path. This is
a source/fixture checkpoint, not release or 100-percent runtime acceptance.

## Advanced optimization usability corrections · 07/12/2026

Retained-file filters now use the scan's file list independently of the 4096-node
tree limit. Charts retain their children during search; selection distinguishes
Temp candidates from manually selected user files. Scope/deletion guards stay in
the existing executors. Background-app editing no longer links to uninstall.
Post-uninstall review names the tracked app; Registry preview requires exactly
one eligible selection. Busy first-load views retry inventory admission when idle.
The shared refresh shortcut now names its Windows Refresh destination.

advanced-ux-build05: zero warnings/errors. advanced-ux02: 59/59 related cases,
zero failed/skipped. Includes supplied scan beyond tree limit and stable charts
and selection. The real power-plan case is explicitly excluded. Initial test
expected sorted files in input order; corrected to match by path. Runtime UI,
real uninstall, services/tasks and Windows changes were not exercised.

## Maintenance handoff to advanced optimization · 07/12/2026

Closing the scope panel during navigation now restores the underlying workspace
when returning from the main refresh page; returning through Details keeps that
overlay interactive until dismissed. The safe regression suite passed 1506/1506
on 13df8a0. The final Release build passed 77/77 affected cases including both
navigation paths. Installed Product UAC and real servicing qualification remain open.

## Windows Refresh activity display · 07/12/2026

The activity header follows the reported step. An arc marks the running row and
stops at completion. Reduced motion and economy mode retain the static indicator.
Hidden, minimized or covered views stop their visual clocks. Release build04
passed with zero warnings/errors. All 75 selected refresh/maintenance cases
passed in refresh-motion03.trx, including the offscreen motion lifecycle.
Feature development is frozen for review. Installed Product UAC, machine startup
apply/restore and real servicing qualification below remain open.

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

The supplied legacy startup fingerprint exactly matches the former generic key
`startup-error|NotRecorded|||1.0.0`. Different deployment causes were merged and
repeats retained the first empty snapshot. The UI-only build also reported its
expected PreviewNotActivated state as an error. Fixed: no false preview capture;
context-aware automatic reminders retain manual legacy history; real errors use
separate fixed causes and fresh failed snapshots while preserving user choices.
No inference about all 22 historical causes, journal rewrite, guard relaxation,
collector activation, Computer Use, send, Windows change, installer or publication.
Details and receipts: [maintenance plan](docs/plans/maintenance-in-app-20261203.md).
Corrected UI review EXE is under `bin/StartupIncidentReview/Release/net10.0-windows`
in the Desktop project; previously opened/installed builds are not overwritten.
Build03 and 27 focused support/privacy/classification tests passed; repository 430,
tooling 42 boundary + 8 lifecycle checks passed. Full safe validation is recorded
in artifacts/startup-incident-safe03.log; the initial 45s streaming-fixture abort
is retained in startup-incident-safe02.log and is not counted as a full pass.

Final full safe suite (build03): 1479/1479 passed, zero failures/skips; actual power-plan mutation test explicitly excluded. The 65 MiB streaming fixture passed with the test-only 120s allowance. Receipt: artifacts/startup-incident-safe03.log. No Computer Use, real journal edit or outgoing report.

## Apps & Startup UI and direct in-app actions · 06/12/2026

The owner-requested Apps & Startup polish uses independently authored Fluent-inspired
scoped rows/cells/headers, readable contrast and selection, semantic startup badges,
name/publisher rows, compact geometry, search and global sort before bounded paging.
The loaded read-only list was inspected (8 startup / 384 registration entries);
the old native white-row defect no longer appeared. Owner explicitly declined a
final interactive UI pass; subsequent final alignment/consent is fixture-tested.

App removal now has a Nexalyt review/confirmation flow for supported registered
interactive MSI/vendor EXEs, with exact selection, fresh metadata/command/hash,
short-lived one-use review, normal UI, protected installed deployment and flushed
journal before launch. No Windows Settings handoff or automatic cleanup. Vendor
wizard/UAC can still open separately; it is not embedded. Exit 0 does not establish
removal: finish all vendor windows, then explicitly check after uninstalling.
Unsupported/protected registrations remain blocked; no universal Store/portable
coverage or vendor-uninstall Undo is claimed. Existing startup guards remain;
advanced startup and background-app shortcuts now return to Nexalyt inventories.

No actual uninstall/startup change, cleanup, Windows repair/protection change,
installer update, push or release. Evidence and preserved intermediate failures:
artifacts/apps-visual-*. See the current entry in
[maintenance plan](docs/plans/maintenance-in-app-20261203.md) for trust and runtime limits.


Validation: Release build07 has zero warnings/errors; build06 safe suite 1477/1477 passed
(no skips; ExplicitOwnedInactivePlanRoundtrip explicitly excluded). New tests
cover unthemed row contrast/selection, compact geometry, paged consent and exact
selection/journal admission; launch tests use supplied registrations only, never
Process.Start. Repository/source-manifest 430, tooling 42 boundary + 8 lifecycle,
and 27 packaging regressions passed. The initial geometry and pin-edit failures
remain in artifacts; they were corrected and the affected checks rerun. Final
preview error handling also catches unsupported-path/cryptographic failures;
focused validation after that defensive catch passed 31/31 (apps-visual-focus07).

## System maintenance / Apps and Startup review · 06/12/2026

Owner moves focus to the remaining Apps & Startup tab and asks for a more accurate
parent name. The shell, body heading and History entry now say System maintenance
(Bảo trì hệ thống); internal routes and the three existing sections are preserved.
No released installer/site payload is changed. Apps has two actual inventory modes
and a separate Tools menu for the existing advanced startup/removal surfaces.
Search, global column sorting and viewport paging remain in-frame. Sort occurs
before paging; hidden modes/tabs do not filter/sort inventory on unrelated progress.
Publisher is available in the wide installed-app table and source details remain
available at all sizes. Compact busy views omit the duplicate status line so the
global active-operation bar and at least one app row fit without scrolling.

Basic app inventory now preserves distinct registration sources instead of merging
same-name/version/publisher entries. Identified unavailable-source rows are counted
as source warnings, not applications, and do not enter selectable rows. Counts are
not proof of exhaustive enumeration: the existing bounded Run/Startup-folder and
Win32 uninstall-key readers do not cover every task, service or Store package.
Fresh/stale/loading states are visible. A failed reload preserves prior rows as
evidence but clears selection and revokes change/removal handoff until a fresh
snapshot succeeds. The selected removal target must be a real entry still in the
current snapshot. Filtering/paging away clears the actionable selection.

Startup confirmation now checks benchmark/close/busy admission before and after
review, and passes the exact reviewed row to the model. A changed selection cannot
silently become the applied target. Unknown/protected/machine/folder startup items
retain the existing read-only rules; original command/state revalidation and
account-protected recovery are unchanged. Journal availability changes also notify
startup availability/hints. Unverified effects require reload rather than leaving
the same action enabled. Existing executors/native APIs/source pins and effect
scopes are unchanged; no bulk disable, auto uninstall, settings tweak, dependency,
shell command, permission repair, Windows repair or measurement claim is added.

Release build05 passes with zero warnings/errors. Affected focused02 passed
93/93; the final safe suite passed 1,469/1,469 with zero failures/skips, explicitly
excluding the real power-plan mutation case. Tests cover two same-name app sources,
unavailable-source counts, stale evidence after failed reload, concurrency, exact
reviewed target, global sorting across pages, selection cleared by filtering, and
VI/EN offscreen bounds down to 425x317 including busy state. The first focused
run's real compact/busy row overflow remains in its failed artifact; omitting the
duplicate compact status line fixes it without removing the case. The initial
test-source compilation error is also retained. Source preflight covers 427 files;
tooling passes 42 rejection cases and 8 lifecycle receipts, and packaging fixtures
pass 27 checks. Logs: artifacts/apps-maintenance-build-05.log,
apps-maintenance-focused-02.log, apps-maintenance-safe-01.log and matching TRX.
No interactive installed-app run or native efficacy/performance claim is inferred
from these supplied-data and owned-fixture tests. No Computer Use was needed.

Supplied inventory/read-failure/concurrency/selection tests and offscreen VI/EN
frame tests cover the update. No installed application has been removed and no
real Windows StartupApproved, Run command or system setting has been changed.
Artifacts remain local; no merge, push, installer or release is requested here.

## One-button selected troubleshooting plan · 06/12/2026

Owner approves one Check and maintain action with a small in-frame Scope selector.
Windows integrity/conditional repair/eligible component maintenance remains the
default. DNS cache refresh, Store cache processing and a current-user policy report
are explicitly selected symptoms/tools for this run only; selecting or leaving
Scope starts nothing. All selections are consumed at admission, not saved as a
future grant. Restart verification and source repair keep their narrower scopes
and never replay selected tools. Manual tools remain available under Details.

New exact helper request 245 carries a three-bit reviewed selection mask. Legacy
requests 240–244 retain their old authority. The held authenticated helper runs
Windows first, then selected DNS only after verified maintenance and fresh
restart/busy/parent/cancellation checks. No arbitrary command, network setting,
TCP/IP/Winsock reset, gpupdate or policy mutation is accepted. Store and policy
tools run after helper exit, under the original unelevated user, within a fresh
protected follow-through journal and the same maintenance busy/close lifecycle.
They reuse fixed trusted System32 commands, not scripts or another account's UAC
identity. No additional native import or dependency is introduced.

Core success is saved as nonterminal while selected tools remain pending. Typed
per-tool checkpoints precede effects, and cancellation drains an active tool before
preventing later ones. Restart, busy, disconnected, failed, skipped, unknown and
functional verification states stay explicit. Interrupted selected work reopens
unverified rather than inheriting Windows integrity success. A follow-through
journal references exactly one same-plan core journal for its bounded tool log;
old receipts remain readable. Store process exit stays NeedsCheck; policy text is
Read, not a policy-health or repair result. DNS completion certifies cache refresh
only, not restored Internet access. Policy text is capped at 8,000 characters with
a visible truncation note, kept in current RAM results and excluded from JSON,
history and automatic reports. Only fixed task/state/exit metadata is persisted.

Verification: Release build06 has zero warnings/errors. Safe suite02 passed
1,463/1,463, zero skips; the real power-plan mutation test was explicitly excluded,
not executed. After correcting an observed stale accessibility name on Scope,
final focused02 passed 135/135, zero skips, including VI/EN frame bounds down to
425x210, one-run immutable selections, narrower restart verification, failures,
cancellation/drain, exact tasks and durable/private follow-through. Preflight
covers 426 source files; tooling checks pass 42 boundary rejection reasons and
8 lifecycle receipts, and source-packaging fixtures pass 27 cases. Evidence is
artifacts/windows-refresh-plan-build-06.log, windows-refresh-plan-safe-02.log,
windows-refresh-plan-focused-02.log and matching TRX files under test-results.
Safe suite01's one failed stale 3-vs-4 read-only-tool expectation is retained;
the fixed expectation includes the new policy report and still requires every
choice to be nonmutating. No test or failing case was removed.

Interactive review observed Scope open, one checkbox selection, Windows + 1
updating without execution, Back and normal window close. Final build06 is open
in Refresh / Scope with all added choices unselected; the primary action was
never clicked. The existing tool-launch context still reports unavailable prior
maintenance history/configuration; its guard was not weakened or bypassed. This
is UI navigation evidence, not qualification of real repair or historical data.

Release review output uses BaseOutputPath=bin/RefreshPlanReview/ because a prior
tool-launched process without a targetable window holds the ordinary build DLLs.
No process was force-closed and no Windows protection/ACL was changed to release
that lock. The initial locked-output build and the subsequent analyzer finding are
retained in artifacts/windows-refresh-plan-build-01/02.log; reviewed builds use
the isolated output, not a hidden replacement of the installed product. This task
does not package, push, merge or change the immutable 1.0.0 release payload.

All effect sequencing tests use supplied results; protected history tests use
owned synthetic journals. No Windows servicing, real DNS flush, Store reset,
policy query, user-data cleanup or Windows setting mutation has been executed.
Actual installed UAC/servicing/Store behavior, output language/encoding coverage,
hardware compatibility and real repair efficacy remain unqualified.

## Unified Refresh tools and reviewed BAT additions · 06/12/2026

Owner approves merging Windows Repair into Refresh and considering useful steps
from both supplied BAT files. Maintenance now has three visible/body sections:
Cleanup, Apps & Startup, Refresh Windows. Details is available before any run and
contains the manual Tools entry. The existing per-task chooser/result/consent and
saved-profile access moved into a bounded overlay under Refresh. Legacy repair
deep links open that overlay, not a fourth tab. Saved-profile access, back/Escape,
focus restoration and result paging are retained. Selecting/synchronizing the
Refresh section no longer replaces a requested saved-profile view.

Three explicitly selected tools supplement the unchanged automatic action:
fixed ipconfig /flushdns uses the existing authenticated UAC helper; fixed
WSReset.exe without arguments and gpresult /scope user /r run unelevated for the
account running Nexalyt. The elevated helper rejects the latter two, preventing
another administrator's Store cache or policy scope from being used. Package and
System32 tool protections remain. Store reset may open Store/use the Internet;
the visible review explains that effect. Policy report contents may contain account,
domain and group identifiers; they remain in the current RAM result, while the
protected journal stores only authored summary/exit/next-step text, not raw output.
No automatic transmission was added. Manual runs recheck global maintenance,
benchmark/close admission and the fixed catalogue after their review completes.

No optional tool is accepted by any one-button maintenance/verification mode.
DNS output needs recognized success to report a completed cache operation, and
still requires the failing website to be retested. Store exit is not proof Store
works. Policy output is not proof policies are healthy or repaired. Unknown output,
failed commands and functional verification remain explicit. VI/EN names, effect
descriptions and result copy are authored. The core five DISM/SFC choices and their
numeric identifiers remain; three optional tasks append to the manual catalogue.

BAT review excludes blind TCP/IP/Winsock/service/policy resets, gpupdate /force,
wsreset -i, direct Installer/PatchCache/SoftwareDistribution deletion, Recent history
clearing, automatic recycle-bin emptying and hardcoded C: disk repair. Supported
component cleanup is already in the main action; Temp and file cleanup retain
the existing preview workflow. These exclusions preserve user configuration/data
rather than treating a BAT's unconditional completion text as verification.

Release build passes with zero warnings/errors. Affected supplied-result,
owned-journal and offscreen scope passes 123/123, zero skips, including all three
sections, manual overlay, saved-profile paging, task isolation, result privacy and
VI/EN copy. Source preflight covers 424 files. Evidence is
artifacts/windows-unified-tools-build-02.log and
artifacts/windows-unified-tools-focused-02.log with matching test-results TRX.
The first focused run's four failures are retained: two stale section/URI
expectations, a real medium-width Refresh overflow and a real saved-route selection
feedback defect. The responsive spacing and section-sync fixes pass the same
scope without removing cases. No real DNS flush, Store reset, policy query,
Windows servicing/cleanup or user setting/security change ran. Installed-tool
behavior, language/encoding coverage, actual resource cost and repair efficacy
remain unqualified. No installer, push or release was created.

## Broader one-button Windows maintenance · 06/12/2026

Owner requests safe BAT-inspired maintenance depth while keeping one primary
action and all existing guards. The main action is now Check and maintain. Its
visible scope authorizes conditional Windows repair and eligible replaced-component
cleanup, with download/removal/no-Undo implications. No scheduled/background run
was added. The source-specific action retains its narrower prior repair consent.

New fixed authenticated helper requests 243 and 244 distinguish full maintenance
from verification-only. Preflight reuses the existing CBS/Windows Update restart
keys and named servicing/installer process checks, now returning typed restart/busy
states. Pending restart or an active Windows servicing task stops before tools.
After verified integrity, AnalyzeComponentStore must positively recommend cleanup
with exit zero before the existing fixed StartComponentCleanup can run. Servicing
state is rechecked before cleanup. Afterwards the recommendation is read again,
followed by ScanHealth and SFC verification. No automatic repair loop is introduced
by a failed final recheck. Healthy Windows with no recommendation uses three checks;
the full worst case is bounded at 11 tools. Verification-only uses only ScanHealth,
SFC verification and component analysis, never cleanup/repair. Active tools drain
on cancellation/disconnect; subsequent tools are prevented.

The protected receipt adds a bounded typed maintenance result without changing the
legacy four-row format. Integrity success is kept nonterminal until the authorized
maintenance follow-through finishes. Declined UAC, busy, restart, skipped, failed
analysis, interrupted cleanup and unverified outcomes remain distinct. Legacy
repair/source requests and old receipts remain readable and never acquire cleanup
authority. Tool logs accept at most 11 fixed-task entries and allocate bounded
tails within the existing 16K details limit. No fake reclaimed-byte or speed-gain
figure is produced. Fresh results and VI/EN frame bounds cover both successful and
incomplete maintenance, down to 425x210, without changing the visual design.

The reusable Windows servicing-state reader preserves the old cleanup guard's
behavior. No import, dependency, new native command, direct WinSxS/cache deletion,
ResetBase, network reset, service start/stop, policy application, security change,
forced process termination or reboot was added. TCP/IP/service/policy BAT effects
remain outside the automatic scope because their changes need a specific problem
and separate review/consent. WMIC and hardcoded C: CHKDSK were not copied. General
Temp/browser/cache cleanup remains in the existing previewed Cleanup workflow.

Release build has zero warnings/errors. Focused maintenance/repair/source,
protected owned-journal and offscreen UI scope passed 75/75 with zero skips.
Tests cover the 11-tool bound, readonly mode, restart/busy preflight and transitions,
pre-effect persistence failure, active-cleanup cancellation, remaining cleanup
recommendations, failed final integrity, bounded history and all five VI/EN frame
sizes. Explicit per-mode task allowlists reject unrelated cleanup tasks; a saved
integrity-success/maintenance-pending receipt reopens as unverified rather than
reviving an older success. Evidence is artifacts/windows-maintenance-build-04.log
and artifacts/windows-maintenance-focused-03.log with matching test-results TRX.
Earlier 68/74-case focused runs also passed; no failure or test was hidden.
No real Windows servicing/cleanup/settings/security change or performance trial
was run. Installed/UAC/reboot/disconnect behavior and actual CPU/RAM/I/O/efficacy
remain unqualified. Stable 1.0.0 payload, installer and public releases are unchanged.

## Repair source fallback and actionable conclusions · 06/12/2026

Owner approves the two follow-ups while preserving the one-primary-button goal.
An optional Repair source action appears only in Details after a failed/partial
run. The user chooses sources/install.wim on Microsoft installation media mounted
as a read-only CD/DVD volume and explicitly confirms provenance and repair scope.
Nexalyt checks compatibility only; it does not authenticate the WIM publisher.
Standalone/mutable/network/device paths, alternate streams, ESD and custom layouts
are unsupported. No media mounting, downloading, extracting or source writes occur.

The authenticated existing helper accepts fixed request 242 with at most 512 bytes
of shape-checked parameters. It holds the WIM read-only without write/delete sharing,
rejects reparse paths and bounds size at 20 GiB. Fixed English DISM Get-ImageInfo
queries select an edition automatically from at most 16 unique image indices;
there is no machine-specific index or drive. Architecture, edition, exact OS build,
source revision at least the host UBR, and every installed UI language must match.
Unknown/failed/ambiguous metadata and incompatible media stop before online repair.
Language evidence comes only from the unique Languages block. Image description
text cannot supply a missing language. Metadata is not represented as an online
Windows integrity check or as proof that repair occurred.

At most 17 read-only metadata queries precede the existing at-most-six-call core.
Cancellation/disconnect is checked between them; an active tool drains normally.
Only a validated held source can add the fixed WIM Source and LimitAccess arguments
to RestoreHealth, and only the existing successful repairable-corruption evidence
can admit that repair. DISM/SFC verification, protected journal, global busy/close
and benchmark guards remain. Compatibility/index evidence is retained for the
exact operation. Read-only metadata calls do not mount/apply/export an image.
No native import, dependency, registry write, policy/network/service reset, forced
termination or reboot was added. The host version/edition/language registry reads
and fixed source command builders have an exact reviewed boundary pin.

Completed results explain the Windows integrity scope separately from remaining
slowness. Fresh low-space evidence directs to Cleanup; CPU/RAM and collected log
findings direct to existing in-app diagnostics/observation. Load after DISM/SFC is
qualified, missing samples stay unknown, and RAM use alone does not recommend
changing startup. The Next step action only navigates after fresh admission; it
does not scan, delete or change settings. Normal use retains one primary action.
VI/EN source selection remains inside the same frame down to 425x210.

Release build has zero warnings/errors; focused supplied-source/owned-journal,
logic, navigation and offscreen UI tests pass 60/60 with zero skips. Source
preflight covers 420 files. Logs are artifacts/windows-refresh-source-build-05.log,
artifacts/windows-refresh-source-focused-03.log and matching test-results TRX.
The build-01 analyzer failure and focused-01 shared WPF package race are retained;
the test class now serializes shared WPF/language fixtures. No test was removed.
Actual ISO/media inspection, Windows repair/UAC/cancellation/restart and repair
efficacy still need qualification on an installed test build. Stable 1.0.0 payload,
installer and releases are unchanged; no Windows mutation or real cleanup ran.

## Windows Refresh safe follow-up and BAT comparison · 06/12/2026

Owner requests one primary action for deeper safe Windows recovery and an honest
comparison with the supplied Fix_Optimize_Windows.bat. The fixed repair action now
has a separate authenticated verification-only request (241), limited to ScanHealth
and SFC verification. A saved restart-required result selects this mode on the next
explicit run. This does not prove the user has physically restarted and never
replays a repair grant. Source-unavailable, nonrepairable and known residual
corruption evidence can suggest deeper recovery; denial, busy, unknown output and
cancellation cannot. DISM source errors also match exact signed exit codes when
printed output is absent or localized.

Deep recovery is an in-frame VI/EN review followed by explicitly confirmed fixed
Recovery Settings navigation. It identifies the Windows 11 Windows Update repair
reinstall option and its preservation, Internet, power and restart requirements.
Opening the page is recorded only as a request, never installation success. Back
preserves the result. Check again prepares a fresh normal run without starting
tools; the primary button requires a new press. No Reset-this-PC automation,
silent reinstall, arbitrary source/image selection or automatic reboot was added.

Exact protected per-operation tool details retain exit code, restart state,
summary, next step and a bounded raw output tail. At most six tool-log entries
are accepted, each at most 2,800 characters, with a 16K details limit. Interrupted
or unreadable newer evidence cannot revive an older success. Optional before/after
context uses only existing fresh measured CPU/RAM/monitored-volume samples and
diagnostic events. It starts no collector and preserves source times and missing
coverage. Context failures cannot block or replace the repair result. A change
between two snapshots is not a performance benchmark or proof of a faster PC.

The BAT runs SFC before DISM, stops/starts four services without restoring original
states, resets TCP/IP and Winsock, flushes DNS, runs component cleanup/analysis,
uses WMIC, optionally invokes hardcoded C: CHKDSK and reapplies Group Policy. It
prints several unconditional success messages. MSI repair is commented out and
ResetBase is absent. Nexalyt improves conditional repair, DISM-before-SFC ordering,
verification, durable results and follow-up. The BAT covers more unrelated effects;
this action does not copy them. Component cleanup remains a separate explicitly
confirmed Cleanup task. Neither code review nor supplied tests establishes that
Nexalyt removes every cause of lag or reproduces a clean/reset Windows installation.

Final Release build has zero warnings/errors. Focused supplied-output, protected
owned-journal, integration and offscreen UI scope passed 51/51 with zero skips.
Deep review/actions fit VI/EN at five viewports down to 425x210 without invoking
repair or Settings. Source preflight covers 418 files; 42 boundary regressions
and eight lifecycle cases pass. Logs are artifacts/windows-refresh-followup-build-05.log,
artifacts/windows-refresh-followup-focused-03.log and matching test-results TRX.
The initial locale-format build failure and generic no-evidence-context assertion
failure remain in build-01 and focused-01; both are corrected. No full suite was
repeated for this bounded follow-up. Actual installed servicing/UAC/disconnect,
physical reboot, repair reinstall, efficacy and second-machine behavior remain
unqualified. No real Windows setting, security control or user data was changed;
Stable 1.0.0 payload, installer, source remotes and public releases are unchanged.

## Windows Refresh visual revision · 06/12/2026

Owner requests a brighter, coherent UI and quick build/open review, without another
test-suite run. The initial pale/white proposal was rejected for mismatching the
application. Refresh now retains bounded centered content and the repair-window
illustration while using Nexalyt's blue-gray surfaces, text colors and shared
primary-action brush. Status, focus and detail colors follow the same dark context.
The data-template foreground assertion tracks the palette. This increment uses
build/visual review only. The existing repair flow is unchanged.

## Windows Refresh implementation · 06/12/2026

The owner approved the two-column one-button Windows Refresh design and its real
implementation. The fourth maintenance tab is now Làm mới Windows / Refresh Windows.
The left action authorizes only the fixed Windows integrity check, conditional
DISM/SFC repairs and verification for that run. Download/no-Undo implications are
visible with the action. Four live activity rows, elapsed time, bounded in-frame
details, compact paging and active-only scan motion replace the former default
profile workflow. Existing saved maintenance remains reachable from the manual
repair section. No cleanup, startup, services, network or power changes are part
of the new action.

One existing authenticated UAC helper owns the sequence and protected journal lock.
It checkpoints before each tool and independently saves terminal evidence after
UI disconnect. Only successful typed corruption evidence admits repair. Every
repaired component is rechecked, at most six fixed tool calls occur, and healthy
systems need only the initial two checks. Cancellation, disconnect or parent loss
blocks subsequent tools while active servicing drains. Pending reboot is a distinct
result. Reopening displays saved historical evidence, including interrupted and
unverified states, without replaying effects. Installed package, System32 tool,
peer, ACL and journal validation remain. The native import catalogue is unchanged.

The new run participates in the existing global maintenance busy/close lifecycle.
Benchmark startup and capture block Refresh, and maintenance blocks a new benchmark.
VI/EN app copy is authored. Unknown SFC output, including unqualified non-English
Windows output, remains Unverified and cannot authorize repair or report health.
Current validation uses supplied tool output and owned synthetic journals, not
actual DISM/SFC, UAC, physical reboot, repair efficacy or a second Windows machine.
The installed Stable payload, version and release artifacts are unchanged.

Release build passed with zero warnings/errors. Final headless gate passed
1,401/1,401 selected tests, zero selected failures/skips, the 416-file source
preflight, 42 boundary regressions, eight lifecycle receipt cases, website checks
and 27 packaging fixtures. Focused post-fix validation passed 46/46. Logs and TRX
are artifacts/windows-refresh-build-08.log,
artifacts/windows-refresh-focused-04.log and
artifacts/windows-refresh-headless-gate-02.log, with matching test-results TRX.
VI/EN ready/repaired/compact WPF renders are under artifacts/windows-refresh-preview.
Viewport assertions cover the actual maintenance host and standalone sizes down
to 425×210. Hidden-tab language refresh and data-template foreground are covered.

The original tool-context DPAPI failures, interrupted-receipt reopen failure and
smallest busy-frame overflow are retained in focused-01/02 and headless-gate-01
logs. The reopen reader now accepts only the exact verified journal presentation
wrapper and keeps interruption unverified; the busy frame spacing is corrected.
The final scope excludes the real Power Plan mutation and six visible-window
methods (seven cases). Installed UAC/servicing, physical reboot and broad Windows
language/hardware coverage remain unqualified. No installer or release was built.

## Optimization functional and UX follow-through · 06/12/2026

Owner authorizes the audited Optimization fixes and simpler UI, preserving guards,
with no Computer Use, real Windows-setting changes or new tweaks. Work remains on
the existing maintenance feature branch. Installed Stable payload, version,
installer, source remotes and public releases are unchanged.

The Optimization tab now distinguishes Suggested maintenance, Run saved and
Customize. Suggested runs preserve both saved preferences and the unsaved draft.
They use a fixed explicitly confirmed one-run scope, separate protected authority,
deterministic CreateNew claim and terminal receipt. Exact-operation reading
verifies the whole file/chain/action in append order; only held-open missing-name
status proves an absent terminal file. Partial/corrupt/locked receipts cannot
grant authority. Claim reuse/parallel use, changed saved scope and expired Temp
authority stop further effects. Five-minute admission/Temp checks do not forcibly
interrupt already-started Windows servicing; subsequent tasks still recheck scope
and use their existing confirmations/UAC. No imports, trusted SIDs, command
catalogue, deletion catalogue or native flags were added.

Final review reproduced an additional authority defect: a wholly unreadable newer
profile could be omitted and restore an older Temp grant. Empty, unreadable and
corrupt-tail revocations now reject authority. Only the same-directory live owned
journal object can exclude its own in-progress file under the global lock; unknown
other files still block. This preserves valid saves and actual owned fixture
cleanup, including interrupted Authorized-only configuration recovery. The original
failing test is retained in optimization-scope-red.log/TRX; 35 affected cases then
passed in optimization-scope-green.log/TRX. No old journal was changed or removed.

Draft review lists the actual unsaved choices before saving. Save and Run remain
separate. Preparation and each new run clear previous details and completed steps;
results are typed by run. Temp, configuration and Windows have distinct entries
in six paged steps. Current status is always visible. Basic configuration skips
inapplicable advanced pages; original profile identifiers remain compatible.
Recovery navigation points at the actual recovery controls, with original logs
kept separate from authored VI/EN copy. Overlay focus returns to its opener with
a visible fallback. Direct focus/UAC/servicing efficacy are not claimed by fixtures.

Startup applies now have operation IDs. Restore records retain the original
receipt and consume that apply; they cannot become inverse restore authority.
Matching incomplete records can recover, external changes still conflict, and
bounded action-specific records remove dependence on the 100-row history page.
Identified restores are independent of wall-clock rollback. Legacy inverse
receipts remain supported conservatively; ambiguous matches are not guessed.

Configuration/performance keeps the existing 40 Windows preferences, 20 AC/DC
settings and per-app GPU route. Windows, Power and Restore have compact in-frame
pages; long details/consent are paged. Power input follows the selected range,
clears stale targets and only offers same-plan reactivation in the valid mode.
Errors are actionable rather than raw codes. Authored catalogue names/impacts and
power descriptions are translated; actual plan names, paths and raw records stay
unchanged. Existing original-state, conflict, readback, journal and OS-protection
guards remain. No FPS/CPU/RAM improvement is inferred from writing a setting.
The Restore section distinguishes unread, verified-empty and failed reads. Its
dark-theme hint inherits the readable text style; offscreen tests enforce text
contrast as well as frame geometry.

Final validation passed 1,383/1,383 in
artifacts/optimization-fix-headless-gate-03.log and
artifacts/test-results/optimization-fix-headless-03.trx, including all 86 directly
affected Optimization cases. No selected test failed or was skipped. Release build
has zero warnings/errors; source preflight covers 409 files, with 42 boundary
regressions, eight lifecycle receipt cases, website checks and 27 packaging
fixtures. Earlier analyzer/binding/geometry failures are retained in
optimization-fix-build-01/02, focused-01/02 and layout-03 logs/TRX; they were fixed,
not suppressed. Layout cases cover 425×317 through 1100×700, VI/EN, all preferences,
filtering, overlays, cancellation, text contrast and changed-language consent.
Offscreen PNGs in artifacts/optimization-offscreen-preview-20261206-02 (main) and
optimization-offscreen-preview-20261206-03 (final tuning) use unhosted supplied
controls; they are not live app screenshots or installed-build acceptance. No real
user data was cleaned; Registry roundtrips use fresh owned fixture keys. The real
Power Plan test and six visible-window methods (seven cases) are explicitly
excluded. Interactive focus, UAC, actual Windows effects and second-machine
behavior still require their own permitted checks. No product installer was built
or replaced and no merge, push or release was performed.

## Cleanup effectiveness re-audit · 05/12/2026

Reopened Cleanup on the owner's request to distinguish useful cleaning from
unnecessary blocking. Found and reproduced a real ACL false positive before
changing production: two owned fixture files shared only for Read/ReadAndExecute
were rejected as untrusted writers (0 targets instead of 2). The old private-data
mask had also been used for ordinary cleanup targets. Cleanup now rejects every
mutation right while permitting pure readers; journal, lock and recovery data keep
their existing confidentiality mask. Owner trust, standard token, held paths,
exclusive deletion, identity/time/size/link/attribute checks remain unchanged.

Recognized NVIDIA inventory now accepts up to 5,000 candidates per bounded part,
instead of imposing the 40-file journal limit on the whole inventory. Owned
83-file fixtures pass through one part and three separately verified journals.
The 5,000-entry/256-directory/12-second scan limits, shader layouts/24-hour age,
four-level shader depth and 40-file deletion plans remain. Optional browser,
shader and dump roots never observed and absent are distinct from denied or
disappearing sources; actual gaps still stay incomplete.

Each nonempty queued plan is checked again before starting. Typed pre-effect
expiry/single-use rejection keeps untouched work pending, rather than inventing
uncertain effects. It requires a full rescan and fresh review; there is no renewal
or automatic retry. Retained-only batches do not expire deletion authority because
they request no deletion; the overall confirmation and every real target batch
still expire. Pending candidate counts include preview-rejected candidates and
are labelled as needing review, not all described as approved targets.

Configured TEMP additionally excludes registered relocated Downloads. One fixed
read-only HKCU value only adds exclusions; missing/ambiguous protection blocks
that extra TEMP source, not ordinary account/Windows Temp. Raw short aliases are
rejected before normalization, and the drive-root containment case is covered.
No new deletion category, native import, trusted SID, permission repair, service
change or security exemption was added. New registry/protection tests use supplied
values and metadata callbacks, never the host's registry or personal folders.

Release build passed with zero warnings/errors; focused validation passed 168/168.
The final explicitly headless safe gate passed 1,351/1,351, 408-file source
preflight, 42 boundary rejection regressions, eight lifecycle receipt cases,
website checks and 27 packaging fixtures. The real Power Plan mutation and the
six named visible-window methods (seven cases) remain outside this filter, not
silently passed. Final broad evidence is artifacts/cleanup-efficacy-headless-gate-02.log
and artifacts/test-results/cleanup-efficacy-headless-02.trx.
Evidence: artifacts/cleanup-permission-red.log, cleanup-efficacy-build-02.log and
cleanup-efficacy-focused-02.log with matching TRX. The first broad run retained its
1 obsolete exact-exception expectation failure (1,349/1,350 passed); that assertion
now checks the specific single-use rejection. No failing evidence was replaced.
This turn does not claim a fresh interactive UI review, real-data deletion,
servicing efficacy, installed-build acceptance or second-machine qualification.
No product package, push or publication was requested or performed.

## Cleanup v1 direct UI closeout · 05/12/2026

Owner now permits Computer Use to decide whether Cleanup can be frozen before
work moves to another area. Reviewed the current development build through normal
Explorer launch, using real metadata for read-only scan/preview and cancelling
before deletion. The installed older app selected by the initial generic launcher
was closed normally and was not used as current-build evidence. The development
build stays inactive for hardware monitoring; no product installer was replaced.

Direct interaction checked VI/EN, normal/maximized frames, source paging, read-only
scan, file review, exclusions, page changes, captured locations, final consent,
cancel and normal close. A 40-file shader preview became 39 after one exclusion;
the count survived paging. The final delete button stayed disabled without the
consent checkbox; execution was not requested. Vietnamese was restored afterwards.
The latest layout displays all eight groups when the frame has room, and uses
pages in smaller frames. File sizes now have readable contrast on the dark list.

Also corrected stale no-target feedback after changing the chosen group, the
missing English Results label and deletion wording in an all-retained preview.
Retained-file diagnostics now distinguish opening the source from opening the
file, using exact authored reason codes without raw exception text. The observed
Temp sample was retained for an untrusted additional writer on the files, not
claimed to be locked or disposable. The normal Explorer context read the journal;
the tool-launched context had been rejected. No ACL, trusted SID, native import,
file guard, Windows protection or servicing command was changed.

The reviewed desktop DLL SHA256 is
81FF02055731E2880666A2C5D0BF8C93CFC7AB8475D6E8242A9353BD06E267F9.
The post-review build preserved that payload. Automatic closeout validation passed:
98/98 focused tests, then 1,330/1,330 explicitly headless safe tests, zero-warning
Release build, 408-file source preflight, website checks and 27 packaging fixtures.
The real Power Plan mutation and six visible-window methods (seven cases) stayed
outside the broad test filter; direct UI checks above are recorded separately.
Evidence: artifacts/cleanup-ui-closeout-build-01.log,
cleanup-ui-closeout-focused.log, cleanup-ui-closeout-gate-02.log and matching TRX.
The first broad run retained its one obsolete six-row expectation failure;
the updated test checks all supported groups in the roomy fixture. No failing
evidence was overwritten. Real user-data deletion, servicing/UAC efficacy and
second-machine acceptance are separate from this non-destructive UI review.
Cleanup v1 implementation and this scoped UI review can now be frozen while work
moves to the next area; reopen for demonstrated defects rather than new sources.
No push, product package, installer replacement or publication in this closeout.

## Deeper cleanup and truthful completion · 05/12/2026

Owner requests maximum supported cleanup coverage while preserving safety,
with no Computer Use, real user-data cleanup, Windows change, push or release.
The existing WPF cleanup workflow remains scan, choose, file review, consent,
results. Eight groups use viewport pagination; technical details remain in the
paged reader, with source locations captured in the final confirmation.

Explicit manual cleanup now reaches 64 subdirectory levels within the existing
1,500-character relative-name bound. Held-file opening uses the same deliberate
65-component bound only for validated manual sources. Automatic cleanup and
legacy inspection retain their four-level rules. Each part still observes at
most 5,000 entries, 256 directory openings and 12 seconds; each immutable plan
and journal remains at most 40 files. Cumulative coverage retains scalar counts,
not an unbounded target list. Continuing does not authorize deletion or reselect
files. Cancellation returns the observed bounded prefix, retires its cursor and
marks the unread tail unverified; a new scan is required to revisit that tail.

Added recognized configured TEMP locations, deduplicated against existing Temp
trees (including numeric session subdirectories), and two optional groups:
recognized Chrome/Edge HTTP and JavaScript/WebAssembly cache at least seven days
old in standard Default/Profile N locations, and direct supported crash dumps
at least 30 days old. Ages are product retention policies, not proof that a file
is disposable. Every group starts unselected. Browser preview and each execution
batch fail closed if the fixed browser process state is busy or unavailable.
No process is closed; cookies, credentials, history, bookmarks, site storage and
offline content are outside these cache scopes. Unknown layouts/custom browser
or dump locations remain untouched. Configured TEMP also requires recognition,
source-location review and the same held-root protections; its environment
setting does not prove that all its contents are unwanted.

Coverage separates observed metadata, policy candidates, confirmed deletions,
retained files, errors/unverified work, approved pending work and candidates not
requested. Unread branches are not counted as remaining junk files. Last-run
Windows failures remain visible even after file scanning; stopped batches and
pending work cannot appear complete. A source initialization failure has unknown
size. Fixed source scopes, exclusive handles, ACL/identity/reparse/lock checks,
single-use consent, expiry and durable receipts remain in force. Four executor/
catalog pins were deliberately reviewed; no new native import or dependency.
No direct deletion of Windows Update download trees, WinSxS, Windows.old or the
general DirectX cache was added; fixed supported servicing stays unchanged.

Verification: zero-warning Release build, 93/93 focused cleanup/reader/layout/
guard tests, then 1,325/1,325 headless safe tests; website, 408-file reviewed source
preflight, 42 boundary rejection fixtures, eight lifecycle checks and 27 packaging
fixtures passed. The full run explicitly excludes the real Power Plan mutation
and six methods that show windows (seven cases), matching the owner's active use
of the computer. No product package was created. Evidence is retained in
artifacts/cleanup-depth-build-05.log, cleanup-depth-focused-02.log,
cleanup-depth-headless-gate.log and corresponding test-results TRX files.
The initial focused log/TRX is preserved: its owned ACL fixture attempted to
persist unnecessary security sections, and a receipt assertion expected forward
order from the newest-first history reader. Both fixture defects were corrected;
no privilege escalation or production guard relaxation was introduced.
Earlier evidence below is historical. Actual installed cleanup efficacy/UAC and
visible interaction remain unqualified under the owner's no-runtime/no-Computer-Use
scope. This qualifies the implementation/fixture scope, not a claim that all
unrecognized files on a machine are junk or that the whole machine is clean.

## Cleanup corrections and continuation · 04/12/2026

Owner authorized the six cleanup-review fixes, scan continuation and usable
preview/results in the Cleanup tab only. No Computer Use, application launch,
real user-data cleanup, Windows action, push, package or publication in this run.

Manual Temp and recognized shader sources now retain bounded DFS scan cursors.
Each part keeps the existing entry/directory/time/depth limits; Next resumes past
retained files and empty directories rather than restarting the same prefix.
Only the current part's candidates are retained. Continuing explicitly replaces
that list, invalidates previews and does not select/delete new targets. Scope
reset/disposal closes cursors; cancellation does not create cleanup authority.

The frame now shows expiry/errors and the next action, separates fresh scan state
from earlier results, and keeps the inspected group on the visible page. A paged,
searchable in-frame file review can retain individual files before final consent.
Narrowing a plan preserves its original age, target facts, bounds and authority;
it consumes the original plan. Final consent names the immutable system tasks.
Results show verified/kept/error counts immediately, with unknown Windows effects
kept distinct. Typed VI/EN display is measured before pagination; Copy and source
receipts retain original names/output. Delivery capability no longer claims that
cache candidates or reclaimable bytes were verified.

The SafeCleaner pin was deliberately updated for the narrow-plan method and copy
only; native bindings, file identity/permission/lock/journal/expiry checks and
system cleanup commands are preserved. Tests use owned synthetic files and
unshown WPF controls. Actual cleanup efficacy/UAC on installed Windows remains
unqualified. The final implementation passed a zero-warning Release build,
1,283 headless safe tests, website checks, the 400-file source preflight and 27
packaging fixtures. This scope deliberately excludes the real Power Plan mutation
and six named methods that show windows (seven cases); those methods were not
silently marked passed. The final 75/75 focused tests also passed, including
removing an owned earlier part and then continuing enumeration, with another
zero-warning build and the 400-file preflight. Evidence:
artifacts/cleanup-implementation-headless.log, cleanup-implementation-final.log
and matching TRX; the initial one-assertion failure is preserved in
the attempt1 log/TRX (an excluded filename is intentionally present in kept-item
records, not in the deletion list). No product package was built.

## Maintenance frame and workflow review · 04/12/2026

Owner requires the four Maintenance sections to fit the viewport without page,
list or reader scrolling. Local branch remains `feature/nexalyt-maintenance-ux`;
no real cleanup, repair, settings change, publish or push is authorized here.

Replaced outer scroll views and expanding details with height-based group/app/
step pages and an in-frame paged reader/confirmation. Actions stay fixed; small
frames use a section picker. Preferences use six bounded pages, preserving drafts
until explicit Save/Run. Search reaches applications without many page clicks.
The original engines, startup restore, repair tools and expert/history routes
remain. Existing native Windows/UAC confirmations and all guards remain unchanged.

Review fixed preview cancellation through the actual close-request path. Results
now aggregate file effects by group, preserve each receipt and distinguish pending
work from started-but-unverified work and system tasks without verified bytes.
Last completed results are preserved while the next operation runs.

New geometry fixtures cover 425x317, 493x317, 680x480 and 1100x700 DIP content areas,
busy/idle, every tab, row containment, all configuration pages, Unicode text,
search/paging and selection preservation. Text is paginated using actual wrapped
TextBlock measurement. A synthetic 900-combining-mark cluster stalled WPF shaping;
clusters above 64 UTF-16 units now use explicit display escapes only, with original
text retained for copy and every action identifier unchanged. Ordinary Vietnamese,
emoji and paths retain their text. Temporary diagnostic callbacks were removed.

ReleaseReview passed 1,262/1,262 safe tests, website checks and 27 packaging
fixtures. Final frame/accessibility and startup-classification fixes passed 79 affected
tests and the 395-file source preflight; final Release build has zero warnings
or errors. Actual inactive EXE shows the fixed frame and in-frame reader without
scrollbars; Quét/groups/actions are exposed to accessibility tools after retaining
the selected-content template part. The reader was opened/closed normally, with
no cleanup, repair, settings save or support send. Development startup previously
reported DeploymentVerificationFailed; Live/Sensors remain inactive and no trust/
ACL/security check was bypassed. Real system cleanup/UAC remains unqualified.

Startup report review found a separate diagnostic classification bug: the fixed
PreviewNotActivated code was replaced with DeploymentVerificationFailed, and the
generic code was dropped by the later report projection. Both now pass the same
fixed allowlist; unknown input still cannot export exception text. The currently
inspected DLL is a development build without a product collector catalog, so its
inactive startup is expected outside the private development deployment. The
owner's historical generic report alone cannot diagnose an installed product.
The final 30 local support/report reliability tests also passed; no report sent.
Evidence: artifacts/maintenance-frame-verify.log, maintenance-frame-final.log,
maintenance-startup-report.log
and matching TRX files. No merge, push, tag or distribution package.

## In-app maintenance implementation · 03/12/2026

Local branch `feature/nexalyt-maintenance-ux` implements the approved four-tab
prototype in WPF, retaining the shell, existing engines, histories and expert
routes. Cleanup has six unselected groups, source-specific details, a Recycle Bin
volume selector, fixed footer, immutable preview and explicit confirmation.
Candidate bytes are an upper bound; unknown bytes never become zero or imply
eligibility. Partial sources remain marked partial.

Manual account/accessible Windows Temp includes recent/non-tmp files within the
inspected fixed roots: at most 5,000 entries, 256 directories, four sublevels and
12 seconds per source. One UI approval contains bounded 40-file held-handle plans,
each with its own unchanged bounded journal. Changed/locked/untrusted/protected
files and directories remain; automatic old-Temp authority is unchanged.
System component and unpinned Delivery Optimization cleanup use fixed supported
commands inside the authenticated installed Repair helper, with UAC, analysis
recheck, pending servicing/restart blocks and honest unverified-byte results.
No direct WinSxS/DataStore/SoftwareDistribution/Installer deletion, ResetBase,
pinned-cache removal, forced servicing termination or security changes.

Cross-tab active work supports stop between steps. Repair keeps three read-only
checks up front, evidence-based repair and manual tools behind an expander.
Startup restore, installed-app handoff and existing Refresh customization remain.
VI/EN copy and keyboard focus/selection are maintained. New helper/cleaner hashes
and the exact source manifest were deliberately reviewed; no native imports added.

Current evidence: zero-warning Release build and 53/53 focused tests on owned
synthetic files/supplied outputs; all four actual inactive development EXE tabs
were opened, then the EXE closed normally. ReleaseReview passed 1,247/1,247 safe tests and 27 packaging fixtures.
The final accessibility/localization polish was then rebuilt and passed 42
affected UI/maintenance tests plus the 393-file source/repository preflight.
Actual final UI confirmed readable state/size text, expanding details and matching
checkbox/detail selection; the earlier four-tab navigation/normal close also passed. Initial restricted-context fixture execution
could not use Windows profile encryption; rerun in the normal account context
passed without changing guards or ACLs. The inactive development context still
cannot validate its real maintenance journal, so live cleanup/servicing/UAC
qualification is not claimed. No real deletion, Windows change, support send,
merge, push, tag or package. Published Stable 1.0.0 stays immutable.
Evidence: `artifacts/maintenance-final-focused.log`, focused TRX and
`artifacts/maintenance-repository-check.log`,
`artifacts/maintenance-implementation-verify.log` and
`artifacts/maintenance-ui-final.log`.

## Public website/source handoff and final UX review · 29/11/2026

Published source/history at https://github.com/Diablo-Loc/Nexalyt with the original
GitHub initial commit retained by merge, no force-push. Local main tracks origin/main.
All nine pre-existing local tags, including Phase01–06 and productv1.0.0, were pushed
unchanged to the source repository. Installers/update feed remain separate at
Nexalyt-Releases; the1.0.0 payload and its published SHA256 are unchanged.

Website is live at https://diablo-loc.github.io/Nexalyt/ with English at en.html;
guide.html / guide-en.html cover14 task areas, privacy is bilingual. GitHub Pages
uses gh-pages/root and HTTPS; website deploymentfe6a956 succeeded. All six pages,
scripts/styles and both caption files returned200. Downloaded public tutorial hash
matches the local reviewed video:7348A98A682E55A0CD104356A60ED980272301399E70AEECD8824E0DB3757BE9.
GitHub About now has the correct source description, website and Windows/WPF/gaming
topics. No app/source history was pushed to the distribution repository.

Actual Chrome review covered desktop/full frame, responsive400px, VI/EN navigation,
Vietnamese captions and public English video/captions/seek to gameplay. Final polish
shortens the English hero, removes decorative microcopy, moves technical detail to
the guide and makes chapter selection bring the video into view. Video is silent
annotated real EXE stills, not a continuous narrated recording or completed repair.
No testimonials, health score, universal sensor support or performance claim added.

Hosted CI initially ran elevated and correctly hit standard-account guards. The
owner explicitly approved a temporary standard account only on disposable GitHub
Windows runners. scripts/test-hosted-ci.ps1 refuses ordinary local environments
before mutation (verified), validates the real token and its registered profile,
changes only the CI checkout grant, and removes its account/restores the grant after
the child exits. Production guards are untouched. Hosted outcome remains separate
from the1239/1239 local safe-suite result; inspect the actual Actions run rather
than treating source publication as green CI. Evidence: artifacts/source-publication.

## Public source, bilingual website and user guide · 29/11/2026

The owner explicitly authorizes publication of source/history at Diablo-Loc/Nexalyt,
superseding earlier private-source/no-push directions for this scope. Distribution
stays at Nexalyt-Releases. Neither public visibility nor this website changes the
reserved source license. Existing phase tags and product v1.0.0 remain immutable;
the published installer/source4a5c408 is unchanged by documentation and CI work.

Prepared complete VI/EN home, privacy and tool-by-tool guide, official version/hash
downloads and support contacts. A142-second silent H.264 tutorial uses full-screen
actual1.0.0 stills, explicitly labeled as annotated stills, with VI/EN captions and
eleven chapter controls. Private process names are omitted; no cleanup/repair,
uninstall, configuration change, benchmark or support submission was performed to
stage this documentation. Video is1,559,991bytes, not an external embed or tracker.

Release build succeeded with0warnings/errors. One WPF fixture had no dispatcher
context while Loaded began asynchronous metadata work; corrected that fixture,
without changing production code. Three focused close/context tests and the full
safe suite1239/1239 passed, zero skips in the selected scope. The real Power Plan
mutation case is explicitly excluded. Packaging27/27 and boundary42/lifecycle8
checks pass. Source CI retains its inactive portable package check; the packaging
script now accepts a stable version only in inactive mode, never a Stable Product
package. Legacy formatting debt is disclosed in the separate ReleaseReview gate.

Publication and hosted verification are recorded after actual GitHub results below;
preparing files alone does not establish live hosting or green hosted CI.

## Nexalyt 1.0.0 — publicly released · 29/11/2026

Owner explicitly approved publishing immediately after reviewing the complete draft
and its disclosed second-Windows CPU retest limitation. Published at17:30ICT as Latest:
https://github.com/Diablo-Loc/Nexalyt-Releases/releases/tag/v1.0.0
GitHub release462262388, draft=false/prerelease=false. Only the three distribution
assets were uploaded; GitHub additionally generates archives of the distribution
repository itself. No source remote, source/history push or phase-tag replacement.

Unauthenticated latest-release API resolvesv1.0.0. All three official public assets
were independently downloaded and matched local sizes/SHA256 and GitHub digests.
Installer59,879,153bytes, SHA256
3098D1683EE4F18E92C810BF63B728674D504349CC9545DD4E91B967CF1C81E2.
Evidence: artifacts/phase07-stable-review/github-public-verification.json. The installed
1.0.0 EXE was opened normally from Explorer; About's real online check returned
"Không có bản ổn định mới hơn trong kênh chính thức." Ordinary close left zero owned
app/collector/sensor processes. No extra benchmark, repair, cleanup or report submission.

The published payload is source4a5c408, local product tagv1.0.0; later commits record
handoff only. Prior phase tags remain. Source working tree is clean. Optional sensors,
unsigned setup, manual installer updates and the original second-Windows CPU retest
remain honestly documented limits; public publication is not universal qualification.
The local/draft/authentication-pending entries below are retained historical evidence.

## Nexalyt 1.0.0 Stable — installed artifact accepted locally · 29/11/2026

Final source4a5c408301aedd0441f222c42b910c754e9a95c2 was packaged into
Nexalyt-1.0.0-win-x64-setup.exe (59,879,153bytes), SHA256
3098D1683EE4F18E92C810BF63B728674D504349CC9545DD4E91B967CF1C81E2.
Exact Setup upgraded the installed RC.8 successfully:518 file hashes match, both
protected account settings/support records remain unchanged, no sensor-driver task
or restart. Normal Explorer launch shows1.0.0, CPU70°C, both DIMM52.3/52.5°C,
NVIDIA52°C and exactly two GPU choices; Windows NVMe remains available. Cleaner
read-only inventory observed2144files and eligible Temp rows; no file was deleted.
Deep Storage shows three detected drives. Live/Pause/ordinary close succeeded and
zero app/collector/sensor processes remained. No new1127 SensorHost sector block;
CFA remains enabled. These are local observations, not sensor calibration.

Artifact acceptance: artifacts/phase07-stable-review/stable-installed-acceptance.json
and stable-install-result.json; authorized safe-suite1239/1239, packaging27/27.
Final distribution set is artifacts/Nexalyt-1.0.0-Stable (installer, SHA256SUMS and
release notes only). GitHub publication requires the owner's account authentication;
no public release, source push or source remote is claimed. The installed manual
update check truthfully reports that no official release is available before publishing.
The post-publication download/hash/feed verification remains the final distribution step.

Owner explicitly ends the RC sequence and authorizes a qualified 1.0.0 Stable release.
Product/InformationalVersion is 1.0.0; Windows FileVersion is 1.0.0.9 (monotonic build
revision, so Setup can upgrade RC.8 without weakening downgrade protection). The source
checkout has no remote; only distribution files may go to Diablo-Loc/Nexalyt-Releases.
Existing phase tags and private source history remain unchanged.

Latest correction replaces asynchronous per-byte sensor framing with bounded block
reads, retaining all protocol, source-time, identity, timeout, guard and cleanup checks.
26 focused transport/update tests passed before the version change. Stable Release
safe suite1239/1239 passed with zero skips; the real Power Plan mutation test remains
excluded explicitly. WPF fixture teardown now pumps its dispatcher under a bounded
deadline instead of blocking UI continuations; no product assertion/timeout is removed.
361-file source preflight and 27 packaging regressions passed. Exact final installer
acceptance is recorded in the final handoff when complete.

The preceding installed source c4a3118 completed a real 60s PresentMon capture of the
owned moving-square target with normal user UAC consent, 9819 valid frame intervals,
42 context samples and zero reported pre-stop ETW loss. Live stayed active after capture;
the session was saved/verified. During the 300s sampled workload (including the capture),
UI average was 0.148% of 20-processor capacity, peak 2.248%, with only one consecutive
interval above 2%. Helper coverage in that external observation was incomplete, so this
is not a reconstruction of the combined guard. No new Defender1127 sector block appeared
through 09:46:56Z with CFA still enabled. Ordinary close retired app/collector/sensor.

This is local workload evidence, not proof of every hardware/Windows combination or a
method-level diagnosis of the original second-OS failure. Guard limits stay unchanged;
there is no universal sensor or FPS-improvement claim. Hardware rendering, long sessions,
mixed-DPI and all optional sensors are not broadly qualified. Unsigned setup and manually
confirmed installer updates remain disclosed v1 limitations. No real Windows repair,
user cleanup, power/registry/service change or driver install was used in this review.

**The entries below are historical evidence, not the current release direction.**

## Unreleased RC.8 corrections — qualification in progress

The owner's follow-up authorizes finishing the real benchmark CPU issue, cleanup UX
and convenient update notification before considering1.0.0 Stable. Current code is
still1.0.0-rc.8/file1.0.0.8 for local integration review, not a Stable re-label.
Release lookup now supports an opt-out startup check after20s, deferred while
maintenance/capture runs, with a persisted12hour attempt throttle. A small available
version action opens About and the official GitHub download page; it never downloads
or executes an update. Stable tag/repository, uploaded installer and SHA256SUMS routing,
response bounds, deadline, offline/404 behavior and version ordering are validated.
An incomplete/tag-only Release cannot be advertised as a usable update. The actual
public repository API returns200 and latest Stable returns404 on29November; no public
Stable/update acceptance is invented. No Git remote or GitHub CLI is configured here.

Cleaner now retains eligible old temporary-file candidates ahead of larger recent or
unsupported files, without changing eligibility/deletion scope. A single-click checkbox,
selected count/size and visible preview/cleanup action replace the hidden selection
workflow; browsing stays usable if the journal locks deletion. Shader cache still has
separate confirmation. An owned91-file fixture retains the one-byte old Temp file,
deletes only that explicitly previewed file and preserves90 control files/journal.
No user cleanup, repair or Windows setting is executed by the integration review.

Release safe suite1234/1234 passed, zero skips (the separately named real Power Plan
roundtrip was excluded by filter). Source/manifest preflight361files and packaging
regressions27/27 passed. The first aggregate run exposed an unnecessary blocking close
dialog during read-only post-restart follow-up; this was corrected, not excluded or
given a longer timeout. Pending maintenance close now waits without that extra modal,
and unsaved-data confirmation is re-evaluated before terminal shutdown. The WPF fixture
now explicitly supplies/pumps the UI dispatcher context instead of relying on MSTest's
STA await context. The final compact cleanup table/shared scrollbar and update/close
layout check passed40/40 focused Release fixtures after that suite. No installed-EXE
or real benchmark result is claimed here.

Bounded read-only UI probes opened an existing4725-frame session and a labelled
10800-frame/20-spike synthetic session. Neither reproduced the later sustained CPU
increase. The existing process backend read198processes/128CPU pairs in6.7–44.4ms
wall time on this host; this is local evidence, not a cross-OS result. No speculative
collector-cadence, PresentMon, metric or guard change was made. The benchmark CPU
blocker below remains until the relevant installed-workload observation is assessed.

The RC.7 pilot log `2559dcef52fc49928744f31073e4048d` reports a **later** CPU
guard stop at 207s during the owner's Gaming Lab workflow. Three consecutive
intervals are 3.628%, 3.251%, 2.715% of 20-processor capacity. UI-process CPU
dominates; worker/sensor CPU and combined private memory do not explain this
stop. This does not invalidate the separately measured startup tiering correction,
but that startup observation did not qualify benchmark workloads. The specific
method is not identified by this log. Keep the 2%/three-interval/350MiB guard;
do not describe RC.7 as ready for Stable or claim this later stop fixed yet.

Windows Defender event 1127 was independently observed for SensorHost and
`\Device\Harddisk0\DR0`, including the owner's 15:39 local event. This is a
blocked sector-access request, not evidence of a completed disk write or malware.
SensorHost no longer enables LHM Storage/SMART; its enable boundary rejects
Storage and unreviewed groups before their delegates run. CPU/GPU/SMBus sources
are retained. The existing Windows storage/NVMe collector keeps its zero-access
device query; no allowlist, Defender/CFA setting, driver or ACL change is made.
Additional LHM SMART readings are no longer supplied. Installed-binary confirmation
with no new SensorHost CFA event is still pending; do not reuse prior sensor-only
smoke success as evidence that CFA was unaffected.

Maintenance close previously cancelled the terminal lifetime and stopped parts of
Live before discovering that Windows servicing still ran. Close now requests stop
between steps and waits responsively **before** terminal teardown. The user may keep
the app open. DISM/SFC is never force-killed; no repair is run by this review.
Deep Storage now retries its first drive enumeration after shared maintenance becomes
idle, wraps drive cards, exposes refresh, and selects the discovered Windows volume
for read-only analysis. Delete selections remain empty. 70 focused Release fixture
tests pass, including source exclusion, pending-close cancellation/drain and storage
opened while busy. These fixtures do not establish real servicing cancellation,
second-Windows benchmark stability or cross-hardware sensor coverage.

## RC.7 UI startup CPU correction — local matched cause verified, pilot retest pending

Continued bounded investigation isolated background .NET tier promotion in the UI
as a substantial startup CPU source. The framework runtime files are complete and
already ReadyToRun; no missing-runtime or vendor-driver explanation was assumed.
Two matched observations use identical cfbb0cd UI/core binaries, collector, sensor
host, framework, software renderer and workload; only the UI runtimeconfig tiering
property changes. Both keep the existing2%/3interval CPU and350MiBprivate guard.
The16second EventPipe captures have a14second paired CPU observation span:
default tiering adds2125msUI CPU versus375mswith UI tiering off. WPF namespace JIT
completions are4048versus50 (MS.Internal1060versus4); this is a measured compilation
work source, not inferred from total machine CPU or an allocation counter.
Both runs start Live and the sensor/collector processes; fewer readings or stopped
collection did not produce the lower CPU. The no-tier trial displayed measured
CPU/RAM/DIMM/NVIDIA data and two GPU choices. Raw evidence and exact reversible
file plans are retained in artifacts/phase07-cpu-investigation. Profiling adds work;
this is a finite causal comparison, not a general82%performance improvement claim.

Production correction sets TieredCompilation=false in Nexalyt.Desktop only. The
framework ReadyToRun/JIT remains available; sensor/capture/collector runtime policies,
sampling timestamps, permissions, source identity, rendering mode and guard thresholds
do not change. Packaging now refuses a UI runtimeconfig missing this policy. Actual
generated UI/sensor runtimeconfigs are checked by regression. This is per-application
configuration, not a Windows environment/power/security change or hardware model rule.
cfbb0cd historical typed-cell and nested-navigation fixes are included. Source/EXE/
installer metadata advances to1.0.0-rc.7; dependency versions remain unchanged.

The second-Windows RC.6 log has no call stacks; it cannot prove the same method-level
attribution there. RC.7 remains a candidate for that pilot, not Stable qualification
or a guarantee of all hardware/Windows versions. RC.6 remains failed pilot evidence.
No external report submission, public release, tag or push authorized by this check.

Prepackaging verification: Release0warnings/0errors; focused122/122passed and safe
full suite1226/1226passed with no skips inside those filters (real Power Plan
mutation remains excluded);361-file repository preflight and 27packaging safety
fixtures passed. The regression reads the actual generated runtimeconfigs, not a
hand-authored mock. Installer and ordinary unprofiled installed smoke are next.

Final local RC.7 acceptance: exact setup from sourcee7d497b upgraded the main install;
518payload hashes match, preferences/support journal unchanged, no sensor-driver task
or reboot. The full manifest replaces the temporary comparison marker; DirtySource
false and LocalUiReview absent. UI/EXE1.0.0-rc.7/file1.0.0.7. Unprofiled60.34second
ordinary startup observation gives UI average0.334%whole-system capacity and final
UI private92.36MiB. First UI interval2.016%, then0.857%and0.389%; no sustained-three
threshold relaxation or ignored startup interval. This is UI-only sampled CPU, not
combined application CPU or long-duration qualification. GUI Live explicitly passed
150seconds, with measured CPU/RAM/DIMM/NVIDIA values and two adapter choices. RAM
recording21frames stopped/reviewed/exported and app-verified233925bytes; actual UTC,
numeric and Measured quality table cells are present. Normal Alt+F4 closure completed;
no Nexalyt UI/collector/sensor-helper processes remained, no forced termination.

Handoff artifacts/phase07-rc7-final: installer59,884,560bytes, SHA256SUMS.txt and
Vietnamese RELEASE_NOTES.md. SetupSHA256:
308BEE8AB8D6D72336342F9DEFBE343858386DBDC8A2E920CE9ECAC5624D6347.
No additional report was uploaded, no Windows repair/cleaning/configuration change,
public release, push or tag. The affected second-Windows pilot remains required
before Stable approval; no identical method-level cause on that OS is asserted.

## RC.6 second-Windows pilot FAILED — release on hold

Owner-supplied RC.6 incident log now establishes CpuBudgetExceeded, not a missing
sensor driver or private-memory stop. With20logical processors, three consecutive
intervals report3.29918%,2.45427% (partial worker coverage),3.96356% observed CPU.
UI-process CPU alone exceeds2% in all three; combined final private memory is
137.53MiB, below350MiB. The first UI CPU total is a baseline, and the first worker
appearance is also correctly excluded from interval CPU. Portable sensors have
not started at the stop. Missing temperatures afterward are not proof of hardware
incompatibility. The displayed97NVMe unclean shutdowns is a lifetime counter, not
evidence that Nexalyt caused97crashes or that Windows currently needs repair.

Two actual WPF defects corrected in source: nested selector/table SelectionChanged
must be filtered by OriginalSource (WPF can adjust Source to the ancestor selector),
otherwise Live selections schedule a complete shell localization walk and execute
tab-navigation side effects. Localization also lost child Binding.StringFormat and
returned typed enums/dates directly to string properties, producing blank historical
UTC/quality cells and missing display formatting. The wrapper now retains authored
format/culture and updates numeric, null/N/A, enum and UTC text correctly. No new
collector, threshold, interval, rendering policy, driver, privilege or upload change.

The corrected routing is a demonstrated unnecessary-work defect, NOT a proven
exclusive explanation of the second-Windows CPU load. A15second local CPU sample
was perturbed by accessibility inspection and cannot qualify unattended CPU on the
other Windows. No further benchmark loop or hardware-setting change was attempted.
Guard arithmetic is replayed from the supplied numeric evidence in a regression.
Keep RC.6 artifacts as failed pilot evidence; do not distribute them as Stable.
No replacement installer is claimed ready until the CPU-stop qualification is met.
The installed RC.6 binary has not been replaced by these source corrections.

Validation: Release build0warnings/0errors; safe suite1225/1225passed (the real
Power Plan mutation remains excluded), focused localization/navigation8/8passed,
repository/source preflight361files. The initial routed-event regression exposed
why filtering Source is insufficient; its failed result is retained alongside the
corrected OriginalSource pass in artifacts/phase07-cpu-investigation. No new online
submission. Local installed RC.6 observation closed normally and no Nexalyt UI,
collector or sensor-helper process remained. No installer, product version bump,
tag, push, publication or Windows configuration change in this correction.

## RC.6 instrumented pilot candidate — second-Windows stop still unresolved

Bounded audit found no evidence sufficient to identify the original RC.4 guard
trigger. No CPU/memory threshold, rendering policy, collector timing, privilege or
Windows setting was changed to make that failure disappear. The proposed concern
about a per-window report latch was rejected after checking admission: guard-stopped
sessions cannot resume in the same window; a normal operator pause is a different
path. The speculative latch change was reverted, not presented as a product fix.

An added supplied-source WPF regression verifies actual memory/CPU guard stops,
retained structured cause, refusal to resume, and a fresh window's own report context.
It uses no native collector or network delivery. RC.6 packages the already verified
GPU/RAM and bounded support-evidence corrections into one version-consistent installer.
It is for a targeted second-Windows diagnosis, not a claim that the original stop is
fixed or that Stable release is approved. RC.5 candidate01 stays withdrawn.

Release build warnings0/errors0, safe suite1222passed and focused39passed. No skipped
cases inside those filters; the explicit real Power Plan mutation remains excluded.
No production guard/startup/renderer change was invented to explain missing evidence.

Local RC.6 setup source7c66fcf is available in artifacts/phase07-rc6-final with
SHA256SUMS and Vietnamese retest/release notes. Installer59,862,899bytes; SHA256
92F288F4E32C81FB94A787F243BBD91777AE2EE7641681F638A58C08DA244EA6.
Actual upgrade verified518files and preserved preferences/support journal, no driver
installation or restart. Installed EXE showsRC.6, exactly two GPU choices and measured
CPU/DIMM/NVIDIA values after initialization; Live exceeded100s on this23H2 host.
That observation does not qualify build26300 or establish that the pilot stop is fixed.

## Owner rejected RC.5 Home picker/layout — correction in local review

The owner correctly identified four numbered sensor sources being presented as
four GPUs on a two-adapter machine, and uneven RAM reading spacing. Candidate01
installer below is WITHDRAWN from distribution; earlier automated passes and the
first visual inspection did not establish correct product semantics.

The Home picker now projects Windows adapters separately from the complete sensor
source list. An NVIDIA source replaces a Windows readout only for a unique matching
OS LUID; equal names/indexes never identify a device. Unmapped portable sources stay
visible in Hardware Monitor but are not counted as additional Home GPUs. Same-model
devices remain separate. Intel display eligibility now examines integrated Windows
adapter rows instead of counting every source carrying any LUID; existing exact
helper observation identity/freshness checks remain unchanged.

RAM module readings occupy the same column centers/baseline as CPU supplementary
readings, with one-module centering and internal scrolling for additional modules.
Real-XAML fixtures cover0/1/2/4readings and narrow/wide widths, including actual
populated-item positions. No new installer is to be handed out before local review.

Local review code6496dda/0f69844 is installed with verified backups of five UI
binaries; all518installed hashes match. Actual EXE now keeps exactly two choices
after LHM starts, and both selections work. DIMM values retain°C and align with the
CPU/GPU reading columns. NVIDIA load/clock/temperature/power were observed; Intel
Windows load was observed, but clock/thermal/power remained unavailable on that
source. Unmapped LHM values are not borrowed to fill those gaps. Full1221safe tests
and final18layout/unit/binding tests passed. App left open; installer remains withdrawn,
no new setup/push/tag. Second-Windows ResourceGuard cause remains unresolved.

## RC.4 second-Windows pilot failure / RC.5 correction — 29/11/2026

The owner's report b936864955144b9586ad8963f97f11aa records ResourceGuard at
2026-11-29T05:08:31Z, about10.6s after opening on Windows build26300. The screenshot
shows earlier valid CPU/RAM/disk samples, then an interrupted Live session. RC.4
omitted the exact guard code and trigger numbers, so neither CPU, memory nor invalid
resource sampling can be identified as the cause. This pilot has NOT passed and
Stable release remains blocked on that reproducible product failure.

RC.5 preserves the existing guard and adds a frozen, bounded four-point numeric
snapshot to consented support diagnostics, distinct guard grouping and an accurate
controlled-stop message instead of a fabricated NotRecorded exception/empty stack.
No paths, process IDs, raw exception messages, dumps or automatic upload are added.
CPU/RAM/GPU Home cards now share header, hero, context and reading rows; long device
names have a full tooltip, DIMM readings remain individually accessible and the
existing GPU selector/data bindings remain in place. No collector/backend rewrite.

The current23H2 host did not reproduce the stop in the short economy/standard
read-only observations. That does not qualify the second Windows or establish the
root cause. RC.4 originals and failed fixture attempts are retained; see
docs/PHASE07-RELEASE.md. No push/publication/tag or Windows repair/configuration change.

RC.5 source1508aa7: Release1215safe tests and final37related tests passed. Local
installer artifacts/phase07-rc5-candidate-01/installer/Nexalyt-1.0.0-rc.5-win-x64-setup.exe
SHA2562D142E97809AFDD172A65766A4CF23AB0BA312EF0787F89DBD05B374935C4F0D;
518installed hashes verified, preferences/journal preserved. New card alignment and
real CPU/RAM/GPU readings observed on the installed EXE; app left open for review.
The second-Windows Live failure is still unresolved; this is not Stable readiness.

## RC.4 ready for the owner's second-PC pilot — 29/11/2026

Final installer artifacts/phase07-rc4-final/Nexalyt-1.0.0-rc.4-win-x64-setup.exe;
source8f73211, SHA25618150A4A50B9002467C6A4A12A77E26884C9B42AEE56172C85032374F010C0D9.
Real installation verifies518files and preserves preferences/journal. App/EXE/helper
metadata matchesRC.4/file1.0.0.4. Full safe1209tests and final related41tests pass;
source361, lock, boundary42 and packaging27 pass. Home I/O dynamic binding defect
fixed and observed on installed EXE. Actual recording8samples export/reopen, ZIP,
Economy, VI/EN, Pause/helper exit/Resume and normal close qualified in short trials.

One newly approved minimal report is acknowledged remotely and visible on Dashboard:
b149efd1b9274dbea5ae435d2afd81b6, correctRC.4 release. It survives same-context reopen.
The apparent discrepancy with Explorer is resolved: the tool-launched process writes
to inherited MSIX package LocalCache, while Explorer uses real user AppData. Both
stores retain their own accepted receipts. A separate owner-opened Explorer controller
proved the normal-store receipt unchanged across launch/close with new lifecycle
events persisted. No app data loss was demonstrated; no merge/reset/ACL/guard change.
See docs/PHASE07-RELEASE.md and normal-support-roundtrip-result.json for exact evidence.

Ready for owner pilot, not Stable approval. Remaining limits are second-PC/hardware
qualification, unsigned publisher warnings, unsupported sensor channels and broad
endurance/DPI/rendering compatibility. No push/publication/product tag. Existing
Phase01–06 tags preserved; no additional product feature scope opened.

## RC.4 pre-pilot hardening — 29/11/2026

Actual candidate01 caught a real Home I/O display defect: measured disk data was
present in the exported recording/local log, while localization froze Run-based
summary text at N/A. The inline-preservation fix retains the existing bindings and
formatting across VI/EN changes. Candidate01 is superseded, not a pilot deliverable.

Owner requested the fixable release priorities before the second-Windows pilot.
Product version is1.0.0-rc.4, EXE/file version1.0.0.4; no Stable tag/publication.
Support journals now preserve malformed/newer/conflicting files instead of resetting
receipts and quotas. Atomic writes are reopened and byte-verified; a collapsed delivery
history exposes persisted acceptance/unknown/rejection without provider branding.
No automatic send/retry or change to the reviewed HTTPS sender/consent/quota policy.

Existing worker failure stages and disk-counter quality/status codes are projected into
filtered optional diagnostics, with fixed allowlists and no raw paths/messages.
Missing disk rates now retain their exact bounded native status; zero remains measured,
invalid values remain null, and missing-only snapshots are unavailable. This improves
diagnosis, not a claim that every hardware sensor can be supported. No added collector,
native API, polling cadence, topology permission or guard relaxation.

Recording open/save and support attachment/ZIP dialogs have separate Windows dialog
identities; recording/ZIP default to Documents rather than an unrelated remembered
log folder. Recording replay/outcome localization is completed for the touched flow.
Evidence and final installer results follow in docs/PHASE07-RELEASE.md. Earlier receipt
retention and actual export gaps are not retroactively marked passed by fixtures.

Remaining release boundary: owner pilot on a second Windows11x64 PC without developer
tools, unsigned publisher warnings, firmware/driver-specific unsupported sensors,
unqualified long endurance/hardware rendering configurations. Do not promise universal
sensor availability, proven performance gains, or publication before owner approval.

## RC.3 support and portable-sensor final review — 29/11/2026

Current implementation advances to1.0.0-rc.3 and public contact
nexalyt.support@gmail.com. Nonfatal errors prepare the existing support UI with a safe
failure snapshot and filtered log ready for one consented Send; crash invitation remains
next-launch. No automatic transfer, raw messages/paths/keys or new reporting engine.
Independent portable NVIDIA devices no longer disappear when one native NVML source
exists; unavailable/rejected/power-unverified channels are distinguished, unsupported
Acer/HM770 placeholders removed from generic machines. No guard/driver/topology change.
History counter accessibility bindings corrected to real Unit/Quality properties.

Full initial review retained in artifacts/phase07-rc3-review/initial-full-review.trx.
Failures were traced to that binding defect, stale English-label/disclosure assumptions,
fixture journal allocation outside its cleanup allowlist, obsolete generic chipset
expectation and an undrained diagnostic stderr pipe in the220-read worker fixture.
Corrections keep source values, deadlines, ownership and cleanup guards intact. Final
safe-suite/installer/actual results are recorded in the Phase07 handoff as available;
the real Power Plan mutation test is not authorized or run in this review.

Final safe suite1205passed/0failed/0skipped; one explicit real inactive-plan test is
outside this run, not removed or marked passed. Source361/preflight and 27packaging
regressions pass. Initial failed evidence is preserved; production worker/deadlines
remain unchanged. Final support-only check follows the modal localization hook.

Earlier actual server/Dashboard receipt remains valid; this revision sends no additional
report. Earlier normal-launch local receipt-retention gap and other-hardware qualification
remain disclosed. Follow the owner's second-PC pilot before Stable1.0.0; preserve older
tags, no push/publication/product tag. See docs/PHASE07-RELEASE.md for the exact sequence.

## Consented online support and final composer — 29/11/2026

Exactly one owned synthetic problem report plus120-byte log sent from the installed
EXE; remote receipt3994598f16924300975fd0279fd7366a matched authenticated Dashboard
DOTNET-WPF-1 and its attachment. No real machine metadata or image sent. Later UI
revisions did not send more reports. Provider branding/JSON removed from consumer UI;
compose/review/result are exclusive, header/footer fixed, errors/unknown delivery honest,
copyable receipt on acceptance. Optional file picker prepares and preselects a minimal
local log; actual1082-byte snapshot selected/previewed and removed from the draft,
never uploaded. Description-only reports remain supported. Vietnamese/English retained.

Final unsigned setup source6a616b1be171a17a672485b0ddadc0986981c07e:
artifacts/phase07-sentry-candidate-04/installer/Nexalyt-1.0.0-rc.2-win-x64-setup.exe.
SHA256 FCD78663432C47E548D651A35E4AADE3E3404D766FF72B64873E43724ECE0C96,
59,868,770bytes. Installed518 hashes verified, preferences/support journal preserved,
no driver task/Windows configuration change/restart. Release/related43 tests pass,
repository/source preflight pass. UI reviewed on EXE; final app reopened for owner.

Schema2 opened/closed/opened state survives the latest close/upgrade/reopen. Earlier
trial's remote receipt is verified, but its local delivery entry was not recovered in
the subsequently inspected canonical profile; full normal-launch receipt retention
remains an explicit qualification gap, not silently marked passed. Quota/dedup/reopen
are fixture-qualified. Latest GUI ZIP export not completed after manual user input;
ZIP integrity fixtures/earlier actual exports remain separate. No induced app crash,
second live submission, full-machine sensor certification, tag, push or public release.
See docs/PHASE07-RELEASE.md for evidence, free-tier/privacy and remaining limits.

## Portable coverage actual Release handoff — 29/11/2026

Installed full sourcebdf4eaa candidate02 verifies518files/preferences, no driver or
Windows change/restart. Actual CPU/DIMM/NVIDIA/NVMe readings and standalone Intel
3.2%/600MHz/0.4of15.9GiB shared memory observed. Intel temperature/power and some I/O/
firmware channels remain unavailable. Final Pause retires both helpers/clears values;
Resume reads again. Related84tests pass/0skip, Release clean. Reviewed support preview
records193numeric readings, Partial/Elevated/MemoryAvailable/GpuMeasured/no group
startup errors. Latest ZIP save is unverified after save-dialog automation issues and
manual user input; no email sent. Earlier export evidence remains separate. Latest
installer/evidence/limits are in docs/PHASE07-RELEASE.md; one-machine pilot only, not
all-hardware certification. No new tag, push or release; existing tags preserved.

## Portable sensor coverage hardening — 29/11/2026

The existing LHM0.9.6 helper now initializes enabled hardware groups independently,
reports fixed failed-group codes and emits empty Starting frames during bounded
discovery (30seconds total). Normal8second packet/freshness/resource/cleanup guards
remain. Failed parent/child polling does not suppress healthy siblings; raw sampling
is shared across devices before the existing256-row packet limit. Long Intel/D3D
interface identifiers receive exact digest identities instead of truncation/rejection.
No driver/library upgrade or new import. Overview can select standalone LHM GPU
temperature/clock/load/memory sources, including AMD/Intel, without joining by name
or index to Windows/NVML/game adapters. Unverified extra power remains unavailable.
83 focused regressions pass/0skip on supplied hardware and actual traversal fixtures;
this does not establish physical multi-vendor coverage. Existing UI/capture and tags
remain. Installer evidence/limits belong in docs/PHASE07-RELEASE.md. No push/release.

## GPU/RAM actual-data follow-up — 29/11/2026

Source7a3b601 fixes PCI-matched portable NVAPI admission, thermal request capacity,
the contract rejecting NVAPI temperature with a valid adapter LUID, and Overview/Gaming
projection of that existing kind. DIMM temperatures now reuse actual LHM channel0;
thresholds/ambiguous modules are excluded and memory source states are available in
reviewed optional support metadata. No new capture/benchmark/control or driver change.

Installed candidate05 in artifacts/phase07-gpu-ram-candidate-05 verifies518 files and
preserved preferences. Actual Home GPU50–54°C, two RAM modules roughly55–57°C plus
CPU temperature/power/clock observed; Pause clears them and both helpers exit, Resume
reads them again. Extra GPU wattage without a verified board limit is omitted; original
checked NVML power remains.165 related tests and28 native/Overview follow-up cases pass
(overlap,0skip). Details/limits in docs/PHASE07-RELEASE.md and ADR0016. One-machine
qualification only; other hardware/calibration/firmware channels and some Windows I/O
N/A remain unverified. Source caching semantics are upstream-dependent. No universal
sensor promise, new phase tag, push or release approval; earlier candidates are historical.

## Phase07 rc.1 distribution held; portable-sensor correction in progress — 29/11/2026

Owner reports absent sensors on another computer and missing app icon. The prior rc.1 basic-mode launch did not qualify advanced sensors; readiness wording below is superseded. Do not publish rc.1. Implementing rc.2 with per-machine signed System32 GPU-library admission, isolated multi-vendor portable sensor helper/dependencies, explicit official sensor-driver installation/elevated read consent, original multi-size app/setup icon and optional support source-state diagnostics. Original core worker, identity/freshness/resource/cleanup guards and Phase01–06 tags remain. No universal-hardware claim, driver change on the owner machine, public release, tag or push follows from fixture/build success. Actual installed qualification remains pending. See ADR0016 and existing Phase07 handoff.

Installed candidate05/source8396470 now provides real automatic sensor frames after correcting observed duplicate upstream IDs. Actual reviewed report records176 readings/Elevated=true/Partial; CPU temperature and power appear on Home. All518 installed hashes and preferences match; driver task deselected. Pause clears readings and both helpers exit. Actual ZIP export verified; mailto reaches Windows app chooser, not a delivery receipt.79 managed tests plus33 follow-up cases pass/0skip. Hybrid clock naming/Partial wording follow-ups await final full installer. Other physical computers, fresh driver installation and broad board/SPD/AMD compatibility remain unverified; no universal sensor claim. rc.1 remains held and candidate05 is intermediate evidence.

Final local candidate06/source01287c2 contains those follow-ups: all518 installed hashes/preferences verified, actual hybrid core clock/CPU temperature/package power and Partial status observed. Normal Close leaves no UI/collector/sensor helper. Native icon extracted from installed EXE verified visually. Setup SHA25686A0576E80712EB1E232EA88A430B40E568A39B46DAC9DA3797F2A7E005ADCD2; artifacts/phase07-rc2-sensors-candidate-06. No driver task/restart/Windows configuration change. This is an unsigned pilot candidate; other-machine/fresh-driver/UAC-decline/board-SPD/GPU-temperature/endurance limits remain. Doctor/repository/focused tests and Release build pass; repository-wide formatter reports outstanding style issues and is not marked pass. Details in Phase07 handoff. No new tag/remote/push/publish.

## Phase07 local RC — 28/11/2026

Phase06 closed at documentation3b4f348, tag phase06-product-experience-v1-conditional-complete; functional baseline9a172c0. Phase07 product checkpoint7d139fe adds free1.0.0-rc.1 installer/private runtime, same original executors, official public distribution-only release lookup, manual support email and honest About scope. Owned install/upgrade/downgrade/busy/uninstall/fresh-RC checks passed;501 payload hashes, account preferences/control preservation and main14-file unchanged. Ordinary RC Live/private-runtime, support ZIP/update status/Pause/Close verified; independent existing Honkai frame/range KPIs match. Exact details, retained failures and supported-scope limits in [Phase07 handoff](docs/PHASE07-RELEASE.md). Final owner branding source0ca7561 is packaged in artifacts/phase07-rc1-review and installed:501 hashes match, preferences retained, Explorer Live and requested header/footer visually verified. Local RC is ready for owner review/pilot; unsigned and supported-clean-machine/other-hardware/endurance limits remain disclosed. No public release, product tag, remote setup or push.

## Phase06 accepted; Phase07 active — 28/11/2026

Owner accepted Phase06 v1 Conditional Complete at9a172c0; documentation closure preserves all recorded limits and older tags. Phase07 targets a free installable1.0 RC, complete runtime/helper packaging, safe upgrade/uninstall, existing manual support export plus real contact, and official-release notification/download. No public source, push, online deployment or product release/tag without owner approval. No new paid infrastructure or large updater framework.


## Final Home polish — owner review pending · 28/11/2026

Overview now keeps full Windows/CPU/GPU/RAM/disk information, original Live/process/chart data and recording, replacing duplicate quick history with evidence-aware guidance and real tool destinations. Recording options stay in a compact popup. No health score, collector, scan, system change or capture change. Product Release clean;132 relevant tests pass and seven affected cases rerun after final visual/inventory fixes. Actual EXE:144-sample recording stopped independently, exported and verified; Home navigation and honest N/A checked. Final image and receipts: artifacts/phase06-home-polish-20261128. Existing small-window fit retained; current-machine short run only. See [Phase06 handoff](docs/PHASE06-PRODUCT-EXPERIENCE.md). Phase06 not tagged/closed; no push.


## Secondary UI consistency — owner review pending · 28/11/2026

Fixed top navigation expanding the Advanced sidebar menu into the page; unified Settings categories, History/Recordings, Support/Feedback and About/activity affordances. Shared dark scrolling/expanders, preserved bindings and genuine destinations. Final related131 tests pass/0skip, Product Release clean; original EXE inspected at large/smaller window sizes, no Windows cleanup/repair/tweak execution. Visual acceptance remains with the owner; no phase tag/push. Details and references in [Phase06 handoff](docs/PHASE06-PRODUCT-EXPERIENCE.md).

## Phase 06 implementation delivered — 28/11/2026

06A–06D Product Experience & Reliability are implemented for owner review: contextual navigation, useful persisted bilingual Settings and economy presentation, verified system-recording export/reopen, and local reviewed support ZIP/lifecycle feedback. Release Desktop/CollectorHost build clean; final relevant suite244 passed/0 skipped; actual23-sample recording reopened, owned report ZIP verified, real Honkai Diagnostics→Gaming Lab handoff and Pause/Close cleanup passed. No Windows cleanup/repair/configuration change was used for qualification.

See [Phase 06 handoff](docs/PHASE06-PRODUCT-EXPERIENCE.md) for supported scope, retained failures and actual limits. Some legacy technical/style-owned strings remain in the source language; experimental hardware-render startup reached the unchanged memory guard and is not qualified on this laptop. Normal software-render path passed the final short run. Endurance/other hardware remain unqualified. This is implementation delivery, **not owner acceptance, a Phase 06 tag or Nexalyt1.0 release approval**. All older tags remain unchanged; no push.

Phase07 exclusively covers installer/uninstaller, trusted auto-update/signing, online feedback and final release. No online sender or installer was fabricated in Phase06. Earlier queued Phase06/release-plan wording below is historical and superseded.

## Owner acceptance and next work — 28/11/2026

The owner formally accepted Phase 01 v1 **Conditional Complete** at functional commit 2a68e7a. The documentation-only completion is tagged phase01-trusted-monitor-v1-conditional-complete; all historical tags remain unchanged. Supported scope, real evidence and carried conditions are recorded in [PHASE01-HANDOFF](docs/PHASE01-HANDOFF.md). No new source, hardware qualification, test run or release claim is implied by closure. No push.

**Updated direction:** secondary UI and Phase06 implementation have now been delivered for review in the section above. Preserve the approved main screens and existing backend/capture.

**Release boundary:** install/update/uninstall, signing and online support are Phase07 under the latest owner direction. They remain open and do not imply Nexalyt1.0 readiness. See docs/RELEASE-CHECKLIST.md.


## Phase 01 depth handoff — 28/11/2026

Four reviewed priorities implemented: game process priority/coverage, source sample timing, qualified GPU adapter identity, and resource-guard interval arithmetic. UI layout, PresentMon capture, existing thresholds/deadlines, Intel topology and historical tags preserved. No Windows configuration changes.

Final relevant Release suite: 242 passed, 0 skipped (65 source/format/archive cases rerun after final evidence wording), including an actual read-only self-process sample pair (exact birth identity, source windows and bounded CPU reads). Desktop and CollectorHost Release builds have 0 warnings/errors; repository/doctor/diff checks pass. Existing DIMM helper transport also records pipe receipt before dispatch and rejects delayed data; it still does not expose native acquisition time. CPU windows are visible in existing technical hints/evidence without a layout change.

Installed Release smoke: original partial deployment was rejected by the unchanged integrity guard; all seven embedded worker artifacts subsequently verified against their installed hashes. Corrected normal Explorer launch reached Live with CPU/RAM/GPU/disk/process data. Observed 204/204 process metadata attempts and bounded128 CPU attempts; access-denied/exit/rotation coverage remained partial, not 0. Read-only 19.205-second resource window: UI0.537% +worker0.016%=0.553% total logical CPU capacity; combined private151.11MiB. These are short-run observations, not app-off overhead or long-run guarantees. Pause confirmed worker retired=True, cleanup pending=False, exit code0 and no retained guard fault. Normal Close left neither app nor collector running. Receipts and initial failures retained under artifacts/phase01-depth-20261128.

Ready for owner review of Phase01 v1 Conditional Complete within this scope, not automatically closed/tagged. Remaining: 15–60-minute real-game qualification, long sleep/resume/endurance and other Windows/hardware/drivers; inaccessible processes and bounded rotating CPU coverage; original acquisition timestamps missing in Intel/DIMM protocol; current qualified NVIDIA PCI/digest only (new logical-LUID path validated by ABI/wire fixtures and Live stability, not a new game/driver qualification); absent GPU Busy/Wait and unavailable sensor fields remain N/A. Historical Honkai stop cause remains unproven. No new native source/collector, new tag or push.


## Phase 01 depth — resource guard arithmetic · 28/11/2026

Fixed cumulative CPU being charged to a shorter interval on first helper appearance/reappearance. CPU guard now uses adjacent observed pairs only; incomplete coverage is explicit, a missing total stays null, and a measured lower bound can still trigger the unchanged 2% x3 threshold. Private350MiB, deadlines, cleanup and no-auto-restart unchanged. No evidence ties this arithmetic defect to the historical Honkai stop, and no unmeasured UI hotspot was assumed. Desktop Release clean; combined relevant suite241 passed/0 skipped. Initial full monitoring run exposed an existing fixture expecting hidden deferred history to bind immediately; fixture now explicitly requests history presentation and retains its data assertion. No production history/UI change.

## Phase 01 depth — GPU adapter identity · 28/11/2026

The existing qualified NVIDIA path now uses PCI-verified physical handle -> NVAPI logical GPU OS LUID -> unique valid DXCore adapter. Discrete DXCore roles and corresponding NVIDIA scalar metadata preserve that LUID on the worker wire; no name join. Unsupported/ambiguous/removed/linked adapters remain unjoined. Gaming accepts matching sensor identity and no longer lets unrelated Overview alias changes invalidate qualified game samples. Existing privacy projection still strips raw native identity from generic recordings. No Intel topology, native import, driver digest, helper privilege, collector or PresentMon configuration expansion. Desktop and CollectorHost Release builds clean; 86 focused fixtures passed, 0 skipped, including x64 ABI568-byte offsets, wire survival and foreign-power rejection. Real installed-driver path still pending the final brief Release check. Full provenance in ADR0011.

## Phase 01 depth — process coverage and source time · 28/11/2026

Implemented on the existing Live path: exact game PID/start-time priority independent of RAM rank, bounded rotating CPU reads (128), retained compatible baselines, explicit unavailable/partial coverage, source read windows and CPU interval metadata. Overview still shows five RAM groups; Gaming retains up to 18 relevant rows. Intel frames are stamped at validated local-pipe receipt before dispatch, not at UI delivery; this is explicitly not native acquisition time. Late frames are expired, not restamped. Existing Intel topology/helper binaries and capture arguments unchanged. Legacy archives remain readable; unknown process windows cannot establish timed CPU trends. Release build: 0 warnings/errors; 124 focused tests passed, 0 skipped. Initial restricted-context DPAPI failure retained in artifacts/phase01-depth-20261128, rerun in normal account context passed. Phase 01 remains pending owner handoff; no tag/push.

## Gaming Lab depth — three-part delivery · 28/11/2026

Delivered on the approved UI/capture baseline, with no new collector, dependency,
PresentMon argument, automatic Windows action or phase-tag change:

- Same-snapshot process/start identity and adapter join gates GPU evidence. Windows
  per-adapter load/memory is selected by that identity; cross-source thermal/power/
  clock needs matching LUID, never a display name or unique NVIDIA guess. Unknown
  or multiple adapters stay unavailable. Old archives retain original stored GPU
  evidence, including on re-export, while the qualified view/inference excludes
  unverified GPU fields. GPU Busy/Wait stays missing when absent; sensor load is
  never substituted. NVML without a proven adapter join is deliberately not used
  as game-GPU thermal/power evidence. Existing raw monitoring sources are unchanged.
- Local spike evidence now separates bounded before/inside/after windows with
  original timestamps/counts and existing CPU/GPU/RAM/VRAM/thermal/power/clock/I/O/
  process context. No interpolation into millisecond spikes. Sparse/gapped data
  cannot establish a trend. Repeated observations support qualified leads, not
  thread/device/thermal/paging/SSD culprit claims. Pacing and sustained FPS-drop
  episodes reuse the existing Local list with their own evidence/action/retest.
- Two independent gameplay selections reuse the current range backend; controls
  sit in the existing session popup's expander. Both selections apply atomically,
  reset independently or together, and preserve full source sessions. Charts align
  range starts and show original reference times; sensor gaps are not shifted away.
  Both min/max envelopes preserve reference peaks. Missing tail quantiles show N/A,
  never zero. Positive loss suppresses comparison; unknown loss/conditions, small
  samples, duration mismatch (>10%, a disclosed comparison heuristic) and approximate
  statistics remain visible. A same-scene checkbox is only the user's declaration,
  not measured scene identity. Deltas are descriptive, without effectiveness colors;
  one pair never establishes a repeatable gain.

Verification: product Release0warnings/errors; final77focused tests pass/0skip
(Diagnostics, trace/archive, shared history and native-boundary tests), preflight
311source files and diff checks pass. Earlier part1/part2 tests58/61pass. The first
render regression fixture lacked an interval count and failed; the original TRX
is retained, the fixture was corrected without lowering the peak assertion, and
all64Gaming/Diagnostics cases then passed before the final77-case run. No full-suite,
long-run, capture-overhead or universal source qualification is claimed.

Actual Release EXE: opened historical Honkai194201 (3508intervals,58.58FPS,
P9922.8ms,425.28ms spike/CPU Busy424.47ms; no sensors) and201353
(3619intervals,60.36FPS,P9921.09ms,56sensor/22process samples,no spike).
5–25s versus10–30s yielded1207/1190intervals and60.36/59.14FPS;
unknown equivalent conditions remained explicit; reset restored full metrics.
This first workspace UI check exposed the reference min/max-envelope defect,
which was fixed and independently render-tested. Final installed DLL hash:
EF213BB66844EECDAE66DAD6DF7261255F652C4DF351D26CDCA609BCD4AE4B9C.
The guarded one-DLL update has a backup/hash receipt. Windows PowerShell produced
no receipt/change; the existing PowerShell7 updater completed/exit0. The installed
EXE at48569499… reopened201353 with original KPIs, missing/unverified GPU status and qualified
no-spike guidance. Live reached8s, was Paused before archive review, retired=True,
cleanup pending=False,exit0; normal Close left no app/collector/capture processes.
A last UI-only correction synchronizes Diagnosis range inputs with the chosen
comparison and prevents a conditions checkbox from resetting draft inputs. Final
77-case final-reviewed.trx passes; the new hash is installed with a separate
backup/receipt. That last field-sync revision was not separately reopened.
No new game capture, maintenance, Windows configuration change or Gemini Send.

Limits: adapter unknown means unavailable, not unsupported/idle; old files cannot
retroactively gain source identity. Same-name processes are groups, not confirmed
same PID. Five-second context and simple thresholds are disclosed heuristics, not
causal proofs. At most20detailed spikes/three pacing/three drop episodes are kept;
long-range buckets may omit percentiles and reduce time resolution. Game scenes,
settings, GPU timing, throttling/paging and repeated gains cannot be invented.
Owner15–60min/high-FPS endurance, multi-game/hardware/Windows qualification and
precise capture FPS impact remain open. Existing hidden WPF history-grid backlog
is separate from the passed focused suite. No fresh real-key Gemini request.

Result: all three requested depth functions are delivered in the supported v1
scope; recommend retaining Gaming Lab Conditional Complete and returning to the
Phase01 gap review after owner handoff. Existing Phase01–05 tags stay frozen;
no push. Details/receipts:artifacts/phase02-depth-20261128.


## Gaming Lab depth — part 2 · 28/11/2026

Local Diagnosis now separates five-second before/after windows from the actual
spike/episode interval, with original sample times, counts, CPU/GPU/RAM/VRAM,
thermal/power/clock and system I/O context. Sparse/gapped windows cannot establish
a trend; no inside sample means no sensor claim about a millisecond spike.
Supported leads use repeated valid observations, same-adapter keys and explicit
CPU/memory/I/O/clock caveats. Process name-group changes require complete paired
CPU samples, not a PID/culprit claim. Pacing and sustained drops now have selectable
Local evidence/actions/retest in the existing list; no UI redesign or new source.
Archive context rejects invalid sensor values and unordered/duplicate timestamps.
Release clean;61 relevant tests pass, including sparse/gap/foreign-GPU protection
and episodes without isolated spikes. Evidence:artifacts/phase02-depth-20261128/part2.trx.
Part3 remains active; no capture/Windows setting changes, tag or push.

## Gaming Lab depth — part 1 · 28/11/2026

Game GPU samples now require a same-snapshot process identity/adapter join. Windows
load and dedicated-memory fields use that adapter only; cross-source thermal,
power and clock values require matching LUID, never a name/unique-NVIDIA guess.
Multiple/unknown adapters stay unavailable. Legacy archives remain readable and
raw bytes are unchanged; unverified GPU fields are not used in the replay view or
Local/AI inference. No source, collector, capture argument or Google transport change.
Comparison approximation no longer hides missing/positive loss warnings.
Release:0warnings/errors;58 relevant Diagnostics/trace/archive tests pass, including
hybrid mismatches and old archive attribution. Evidence:artifacts/phase02-depth-20261128/part1.trx.
Parts2(context) and3(range comparison) are next; existing tags preserved, no push.

## Phase 03 — nâng chiều sâu bằng chứng và liên kết Gaming Lab · 28/11/2026

Đã triển khai ba thiếu sót đã rà, trên hai tab/UI và nguồn hiện có:

- Nhóm sự kiện theo kênh/nguồn/ID/app/module/mã; tên nhóm phân biệt được các crash
  khác nhau của cùng app. Tần suất chỉ tính phần log đã đọc; loại bản ghi tương lai
  hoặc ngoài cửa sổ, hiện giới hạn nguồn và mốc đọc. Kết quả/độ phủ hệ thống là ảnh
  chụp tại lúc phân tích, không tự biến đổi theo thời gian khi chưa phân tích lại.
- Đối chiếu Windows quanh spike/khoảng chơi có UTC: trùng tên game, ứng dụng khác,
  thiếu định danh và sự kiện hệ thống chưa ánh xạ thiết bị được ghi riêng. Có module/
  mã khi nguồn cung cấp; trùng tên không chứng minh cùng PID, gần giờ không chứng
  minh nguyên nhân. Phần cửa sổ tìm kiếm vượt biên log được báo thiếu bao phủ.
- Dùng lại hướng đo kiểm chứng riêng của từng spike (CPU xử lý/chờ, GPU, RAM),
  nghi vấn dễ hiểu và chi tiết kỹ thuật có sẵn. Dữ liệu mất/chạm giới hạn không
  được coi là kết quả đầy đủ. Có nhận định nhiệt đáng theo dõi từ mẫu hợp lệ còn
  mới và cảnh báo sức khỏe ổ từ ảnh chụp đã có, không tự lấy thêm nguồn.
- Nút Mở phân tích trong Diagnostics chuyển cùng đối tượng phiên/luồng sang
  Benchmark & Analysis, giữ khoảng đã chọn và phiên gốc để trở về toàn phiên;
  không đọc lại file hoặc capture mới, không thay phiên đang thu/xử lý.

Release sạch; 57kiểm thử Diagnostics/trace/archive liên quan pass, preflight311files.
EXE thật đọc log thường:11nhóm, gồm python.exe khác module; một nhóm pyside6 có
17lần/3trong24giờ và mã0xC0000005. Đây là lỗi lịch sử được quan sát, không phải lỗi
do thử gây ra. Honkai cũ có425.28ms/3508khoảng/thiếu cảm biến cho hướng kiểm chứng
theo CPU Busy và chuyển thẳng Gaming Lab. Bản cuối mở phiên không spike với
3619khoảng/56mẫu cảm biến/22mẫu tiến trình và chuyển nguyên kết quả60.36FPS/
P99 21.09ms. Range/handoff và sự kiện trùng/khác game có bằng chứng fixture; không
gọi đó là một crash thực được xác nhận gây spike. Hai lượt Live ngắn không dừng
bởi guard; Pause exit0/cleanup hoàn tất, đóng thường. Nhật ký bảo trì không đổi.

Giới hạn: tên file app không phải định danh tiến trình đầy đủ; log chọn lọc không
chứng minh mọi lỗi đã được phủ. CPU90/GPU85°C chỉ là mốc gợi ý theo dõi được công
bố, không phải giới hạn thiết bị hoặc bằng chứng throttling. Không phân tích dump,
ánh xạ log tới GPU/ổ vật lý, kiểm tra RAM lỗi, mọi driver/mạng hay tự sửa Windows.
Nguồn thiếu/không hỗ trợ vẫn được giữ; chưa có bảo đảm đa máy/chạy dài hay độ đúng
mọi chẩn đoán. Không gửi Gemini hoặc chạy bảo trì/capture mới trong lượt thực tế.
API/key/endpoint/giới hạn gửi giữ nguyên; pin được rà cho phần Local đã đổi.
Bằng chứng:artifacts/phase03-depth-20261128; DLL cuối
0DCF4FCF2821897BD37FD8B502797CB81DB542C401404EDC12BA0AD5A667F538.
Giữ quyết định Làm mới Windows và toàn bộ tag Phase01–05; không tag mới/push.

## Quyết định hiện tại — Làm mới Windows v1 Conditional Complete · 28/11/2026

Chủ sản phẩm đã duyệt chốt phần Làm mới Windows v1 sau bản sửa Live `bcea04c`.
Đây là chốt bổ sung trong Phase 04; giữ nguyên mốc/tag Phase 01–05, không tạo tag
mới hoặc push. Luồng một nút dùng chung Auto Maintenance/Smart Optimize, Cleaner,
Repair, Diagnostics, Deep Storage và lịch sử; giữ UI đã duyệt. Không có engine mới.

Đã kiểm chứng thực tế: lượt bảo trì được duyệt chạy ScanHealth và SFC /verifyonly,
đều không phát hiện hỏng; không gọi sửa chữa, không có ứng viên Temp nên xóa0tệp/
thu hồi0byte. Lượt chỉ kiểm tra riêng lưu kết quả, qua restart thật và mở lại giữ
Partial/công việc còn chờ, không phát lại thao tác. Live sau sửa chạy được qua hai
lượt mở/mở lại ngắn; Pause xác nhận exit0/cleanup hoàn tất. Release sạch,
387kiểm thử liên quan pass. Xóa Temp lồng thư mục và nhánh lỗi/đồng ý/sửa chữa có
bằng chứng fixture; không chuyển thành tuyên bố đã dọn dữ liệu thật hoặc sửa
Windows hỏng thành công. Bằng chứng chi tiết trong docs/PHASE04-HANDOFF.md.

Giới hạn giữ nguyên: Temp chọn lọc và có quota; chưa kiểm chứng nhánh sửa corruption
thật hoặc restart sau sửa thật, Fast Startup/đa máy/độ bền dài; chưa chứng minh
tăng hiệu năng hoặc tương đương cài mới. Không hứa sửa mọi lỗi, Undo xóa vĩnh viễn
hay tự chạy lại việc còn chờ. Live chưa có bảo đảm mọi driver; lỗi WPF history-grid
ẩn đã ghi nhận trước đây vẫn ở backlog riêng. Không thêm lệnh sửa/xóa đại trà.

Bước đang làm tiếp: rà chiều sâu Phase 03 trên hai tab Diagnostics và nguồn hiện
có, ưu tiên thiếu sót làm sai hoặc giảm giá trị kết luận. Chưa mở nguồn mới,
không tự sửa Windows, chưa chốt bổ sung Phase 03/Phase 06.

## Latest correction — Live first-read workload · 2026-11-28

The owner-requested Live reopen investigation reproduced RequestExchange timeout
with the last request-correlated worker marker at GpuSensors, after base/storage/
PDH work. This identifies the late section, not a proven bad GPU/driver call or
CPU guard failure. The integrated first sample combined cold GPU/PDH work with
one-time storage topology/SMART acquisition. The final fix admits that storage
snapshot on the second ordinary sample; until then health remains absent. Actual
capture timestamps, sequence, one-attempt semantics and publication validation
are retained. No extra request, retry, background poller or increased guard.

Release builds clean; 387 relevant tests pass in the normal native-fixture
context. A restricted-context attempt failed 12 journal cases and is retained
separately; it is not a pass. Final installed Release was opened via Explorer,
closed normally and reopened: Live CPU/RAM/GPU, disk rates, processes and NVMe
health were present; Pause confirmed retired=True/cleanup pending=False/exit=0.
The saved real post-restart Partial report restored, with no new maintenance
journal records. No cleanup, repair or Windows setting change. Short one-machine
evidence does not establish universal startup/driver reliability. The separate
pre-existing hidden WPF history-grid failure remains outside this focused suite.
Details: docs/PHASE04-HANDOFF.md and artifacts/live-worker-read-20261128/RESULT.md.
Existing tags and post-restart logic retained; no push or new phase closure.


**Current milestone — 2026-11-28:** Phase 01–05 v1 tags remain unchanged and Conditional Complete within their documented scopes. The owner additionally accepted Windows Refresh v1 after the scoped maintenance-depth work and Live fix `bcea04c`, with real inspection/restart evidence and explicit repair/deletion/compatibility limits. Active work now returns to a focused Phase 03 Diagnostics gap review on the existing branch. No new tag or push. Dated entries below preserve historical evidence; see the current owner decision above and docs/PHASE04-HANDOFF.md.

Updated 2026-11-26 (Asia/Saigon). Phase 00 remains Conditional PASS. Phase 01 remains Conditional Complete. Phase 02 — Gaming Lab v1 is closed as Conditional Complete after owner UI acceptance and the focused Release review below. This is not 100% qualification, Private Beta PASS or Commercial Release. Phase 03 — System Diagnostics & Evidence Engine is Conditional Complete on feature/phase-03-diagnostics; Phase 02 closure remains unchanged. The nine product groups and Phase 00–06 roadmap remain intact. Dated entries below preserve historical evidence.

| Milestone | Current deliverable and evidence | Acceptance gap |
| --- | --- | --- |
| A — Common Preview | The previous common Preview auto-started Live, saved and replayed 31 real frames, kept Live running after Stop Recording, and closed the worker and UI normally. | The November 20 integrated Preview reached Live, recorded 19 RAM frames, and closed normally after Pause. |
| B — Hardware | The explicit sensor Preview connects DXCore adapter type and reported capacity, NVIDIA framebuffer usage, temperature, clocks, power and utilization, PDH disk rates, and one device-scoped NVMe health snapshot. The source probes read an RTX 4060 Laptop GPU at 49 °C, 1,335 MHz core, 8,001 MHz memory, about 16 W and 232 MiB used framebuffer. PhysicalDrive0 reported NVMe and about 47.85 °C with 2% endurance used. | CPU package temperature, clocks and power lack an enabled source. GPU active/sleep and cross-source physical identity remain unknown. The integrated run displayed 16 GPU/PDH rows and the NVMe health snapshot. NVIDIA also returned suspect 0 °C and a power spike of 590.006 W. The sensor quality filter marks these as N/A when they fail validation. |
| C — Recording | RAM remains independent of Live. Optional file recording has save, list, replay, retention preview and confirmed deletion of the exact selected file. Controlled NTFS trials rejected pre-existing links, junctions, collisions and an untrusted file ACL, and denied moving held root/parent directories. New tests on real synthetic files preserved torn and sealed unpublished partials, rejected corruption, refused stale selection, and deleted only the exact new synthetic file. Entry admission now stops at 1,024 files. | HR12 remains Open for release and use beyond the tested private NTFS workflow. The owner-approved account boundary accepts residual alias creation by another process running as the same account. No claim of physical power-loss durability or arbitrary storage compatibility. |
| D — Modern Dark | The same WPF Dashboard offers Live, Sessions and History, Hardware and Details, with metric charts, timeline, unit, Min/Max/Avg and N/A gaps. The previous common Preview rendered chart/replay. | Complete DPI and accessibility qualification. |
| E — Qualification | Functional lab evidence is finite and specific to current Windows 11 Home Single Language 23H2 / 22631.6199. | Accuracy/reference, normal CPU/RAM/GC and handles, sleep/wake and 8-hour endurance, and M03 compatibility on serviced Windows remain open. G03 independent human Commercial review remains pending. |
| F — Handoff | Source and checksums can be packaged as an inactive development build. | The Product Owner closed the development milestone. Installer/release packaging and support qualification remain open. |

The sensor profile requires explicit GPU wake consent and verified installed System32 libraries. Legacy profiles do not enable it. Monitoring retains the 600-read or 600-second bound, the 10-second parent bootstrap, 2-second factory/read, 10-second idle, 5-second cleanup and existing resource guards. There is no automatic restart. CPU temperatures and GPU sleep status are shown as unavailable or unknown rather than inferred. No driver, package, service or system configuration change is required by this source path.

Recording schema 3 preserves source-specific GPU metrics, timestamps, quality, and null/zero distinction. It reads schemas 1 and 2 without rewriting. No raw hardware identity, device description, counter path or process ID is recorded. Quotas remain 300 frames and 8 MiB shared for up to 8 RAM sessions, 64 KiB per encoded frame, 32 pending frames and 2 MiB per queue, 8 MiB per file, and 500 MiB and 1,024 entries per root. Retention eligibility never triggers automatic deletion.

The November 16 integrated sensor run stopped before the first sample. The worker returned 23 and the UI closed normally. A regression reproduced the merge failure where the unavailable PDH warm-up marked valid GPU measurements unavailable. The fix preserves each reading's value and quality, selects compatible snapshot quality and rejects unrelated session/timeline data.

On November 20 the fixed candidate displayed current GPU capacity, framebuffer use, core/memory clocks and disk rates. Stop Recording left Live Ready. Replay selected NVIDIA power from the 19 recorded RAM frames. Pause confirmed normal worker exit and the separate held UI exited with code 0. Peak sampled UI private memory was 246.8 MiB, peak working set 323.3 MiB, and cumulative UI CPU 9.31 seconds over 113 seconds including startup and Computer Use. These are UI-only samples. No release performance threshold is evaluated by this run.

A second focused runtime check confirmed that the sensor filter reported the invalid NVIDIA temperature as N/A and continued to report power around 21 W, memory and clocks. Its worker exited with -1 after Pause canceled an in-flight request. Cleanup was confirmed and the UI exited normally. The final managed fix discards an already-admitted response after cancellation and gives it up to 500 ms to drain within the existing cleanup budget before closing stdin. A real fixture child now exits normally in this case. The final cancellation change has automated evidence and is not counted as a new physical hardware run.

Final verification: Release with zero warnings or errors, 912/912 tests, locked restore, repository/secrets/configuration, lint, native boundary, lifecycle and 27 packaging regressions. See integrated-verify-pause.log and full-912-passed.trx in the receipt directory. The portable development package destination is artifacts/Nexalyt-Phase01-Sensors-20261120 and has no activation manifest.

The active SDK/runtime pins are 10.0.404/10.0.15 with roll-forward disabled. The build uses the existing Microsoft installation. Prior authorized attempts and their evidence are retained. Source evaluation on this machine and waking the dGPU were explicitly authorized. Driver installation, administrator execution remain outside this scope. This handoff does not start Phase 02 implementation.

Receipts are under `artifacts/hardware-recording-closeout-20261116-01`. The previous common Preview receipts remain in `artifacts/phase01-product-completion-20261116-01`.

## Overview delivery — 2026-11-21

Portable build 0.1.0-preview.9 adds Windows PDH process GPU engine load and physical disk read/write throughput to Overview. The process table displays the highest measured engine load among matched group members. Process identities never enter history or recording. The chart uses total disk throughput and retains the existing cadence and ring buffer. The product falls back to the Windows-only Overview when its optional NVIDIA libraries are absent or differ from the reviewed digests. Existing adapter-specific telemetry stays on the reviewed profile. Hardware Monitor and the other pages are outside this delivery.

The 0.1.0-preview.8 runtime exposed a Live stop when the first total-disk reading reached the history catalog. That catalog expected a numbered disk instance and threw on the aggregate alias. The new build handles the aggregate with its own projection. The .8 receipt preserves normal worker and UI exit and sampled memory, but is not successful Live evidence. CPU package temperature/power and DIMM temperatures still depend on a trustworthy source on the specific machine. A missing counter row is distinct from measured zero. Windows Storage health is a status for a uniquely mapped NVMe disk, with no inferred wear percentage. Phase 01, HR12/M03 and public-release qualification remain as recorded below.

The .9 package was built from bfc5fea and checked against all 14 binary hashes. Release build, verification and 932/932 tests passed. On the current Windows 11 23H2 laptop, Live displayed CPU/RAM, NVIDIA RTX 4060 utilization/VRAM/clock/temperature/power, changing disk read/write rates, measured process GPU values and mapped Windows-volume health. Stop Recording retained 13 RAM samples and left Live running. Both the worker and UI exited normally. A 49.386-second interacted run sampled 332.19 MiB combined private bytes and 443.75 MiB summed working sets. The private-memory target remains unmet. The trial does not qualify other drivers, sustained overhead or public release. See the .9 screenshot, runtime receipt and package checksum in artifacts.

## Overview follow-through

Build 0.1.0-preview.10 exposes live battery/AC with a separate no-battery state and retains DXCore on approved library pairs even when the optional NVML digest is unavailable. Windows Storage now reports the health status of a uniquely mapped direct-attached ATA, SATA, SAS or NVMe Windows disk. Virtual, pooled, RAID, unknown or ambiguous mappings do not assert physical health. Previous Windows/NVMe session archives remain readable. See Microsoft MSFT_Partition.DiskNumber and MSFT_Disk.Number, BusType and HealthStatus.

The hidden History tab no longer rebuilds its presentation for every Live sample. The same bounded archive snapshots feed the Overview chart and Recording, and opening History refreshes its complete current projection. Budget, endurance, disk recording authority and the separate Windows/service-matrix and human release gates are unchanged.

Actual .10 evidence (source 85712b5): release build clean, 933/933 tests and 27 packaging regressions. The x64 package contains 14 verified artifacts. Current-laptop UI showed battery 100% and connected AC; Windows CIM reported 100% and AC. Windows CIM confirmed partition C: on disk 0, NVMe, HealthStatus 0. The Overview displayed the corresponding healthy status and continued Live after stopping an 8-frame RAM session. Quick History opened those same eight frames with numeric CPU samples and the historical cursor at 8/8. UI and worker both exited normally. The 51.963-second interacted run measured 337.11 MiB peak combined private bytes, 295.53 MiB peak UI and 45.49 MiB peak worker private bytes sampled separately, 446.89 MiB peak summed working set, and 0.561 percent mean effective CPU capacity across 51 intervals with both processes active. These data do not establish a RAM improvement or long-running qualification. Receipts, screenshots and ZIP checksum are in artifacts. Windows 11 Home 23H2, single current NVMe, and missing CPU/DIMM sources do not close the supported Windows, alternative hardware, sensor accuracy or endurance gates.

Build 0.1.0-preview.11 adds a Windows PDH fallback for GPU usage and dedicated/shared memory in Overview. It only associates samples with an enumerated DXCore adapter by exact Windows LUID, after the driver identifies a single physical adapter. It rejects duplicate identities and ambiguous/invalid sampled engine rows. NVIDIA adapter-specific values continue to use NVML. The mapping is worker-only and no raw LUID is exported or recorded. The change adds no native import or driver.

On this laptop .11 showed the registered Intel UHD name but no DXCore adapter telemetry. The .12 Overview requests the published DXCore Direct3D 12 graphics attribute first, with one Direct3D 11 fallback on an empty or rejected enumeration. It reports PDH physical-index-0 counters only for matching LUIDs on older drivers without a physical-count query, and still declines adapters reporting multiple physical devices. No names are used to join measurements.

Actual .12 run (source 0139533): Intel UHD and RTX 4060 appeared as two independent choices. Selecting Intel UHD showed busiest-engine load changing from 57.56% to 51.60% and shared memory about 0.9/15.9 GiB. The NVIDIA card retained its own NVML utilization, temperature, memory, clock and power readings. The launch closed with UI and worker exit 0. Release build and 934/934 tests passed. An interacted 33.746-second run peaked at 326.66 MiB of combined private bytes, above the target, with 0.912% mean CPU across 27 active intervals. Current-machine checks of LibreHardwareMonitor and OpenHardwareMonitor WMI namespaces reported invalid namespace, and no CPU package temperature/power or per-DIMM thermal source was added. Intel UHD clock/temperature/power remain unavailable. This evidence qualifies the two cards' shown data within this short run only.

## Integrated Hardware Monitor release candidate

The portable 0.1.0-rc.1 candidate adds the existing mapped GPU and aggregate disk readings to Hardware Monitor, with source identity, units and a reason for unavailable/invalid samples. Process-level readings stay in Overview and are excluded from saved histories. The existing guarded NVML path requires explicit launch with --nvidia-sensors. A normal launch retains reviewed Windows counters and does not initialize NVML. The change avoids duplicate GUI projections for mapped GPU rows and skips recording projection work when recording is idle. The existing data bounds and disk recording authorization are unchanged.

The RC artifact source is 59d5e0c. Release build completed with no warnings or errors, and 934/934 regression tests and 27 packaging checks passed after updating test assertions for the localized status text. No product binary source changed after packaging. In the 111.954-second actual default-mode session on Windows 11 Home 23H2 x64, the Dashboard showed real system configuration, CPU/RAM, disk I/O, process CPU/RAM/GPU and Windows-reported disk health. Hardware Monitor exposed native-source adapter and aggregate disk rows, with a reading of 0.33 MiB/s read and 0.07 MiB/s write. Start/Stop left Live running and Quick History replayed 13/13 numeric CPU samples from the captured RAM session. Advanced Details returned live resource samples. UI and the held worker both exited 0. A separate 20.896-second run of the exact RC with --nvidia-sensors showed RTX 4060 at 52 °C and 2.1 W. UI and worker again exited 0. This is functionality evidence, not a dGPU wake or comparable performance measurement.

External sampling recorded RC peaks of 338.45 MiB combined private bytes and 459.92 MiB summed working sets, with 304.43 MiB peak UI private and 34.48 MiB peak worker private sampled separately. Mean CPU capacity was 0.633% across 130 active intervals. Three in-process diagnostic points covered elapsed 24.159–84.470 seconds. Managed allocations grew from 473,621,680 to 3,006,706,160 bytes (40.05 MiB/s), and sampled UI managed heap ranged 14.56–18.11 MiB. These points include recording, tab changes and Computer Use, and cannot establish a steady-state allocation rate or leak. The separate .12 baseline on the same machine, window and external sampler had only nine active intervals before stopping, with 2.527% mean CPU, 330.95 MiB peak combined private bytes, and 440.15 MiB summed working sets. Different source modes, activity and durations prevent a controlled performance comparison. Memory remains above budget, the UI accounts for most private bytes, and underlying attribution requires further measurement before a RAM improvement can be claimed.

Remaining mandatory work includes the memory budget, quiet allocation and responsiveness evidence, longer lifecycle/endurance and supported Windows matrix (M03), dGPU-wake evidence, independent commercial review (G03) and disk recording qualification (HR12). CPU package thermals/power and per-DIMM temperatures have no verified source on the current machine. Some iGPU telemetry and device-specific SMART/NVMe attributes remain outside the qualified sources. The local unsigned RC does not satisfy commercial release acceptance.

## Shared Sensor Engine follow-through

Version 0.1.0-rc.4 adds the local Windows PDH Processor Information % Processor Time wildcard to the same isolated read. Processor group and logical index are retained; aggregate, malformed, duplicate and over-limit cases are handled without inventing physical core identity. The channel uses the same 256 KiB reuse buffer and a 64 logical-processor ceiling. The Windows-reported clock remains distinct from actual/effective frequency.

The grouped Hardware Monitor uses the same validated, bounded Live history as Overview and Recording. Sensor statistics use retained, valid numeric samples of the same metric and source-local device; unavailable values and categorical states do not enter the calculation. The screen computes its projection only while selected. There is no separate polling or historical sensor cache. Recording filtering keeps CPU and DIMM supplemental values with their selected groups.

CPU package/core thermals and power, effective clock and DIMM thermals still lack a verified public source on this machine. LibreHardwareMonitor's Intel package path uses privileged MSR access and no compatible local WMI endpoint was found. HWiNFO shared memory is an optional third-party dependency with licensing and redistribution implications and is not integrated. The documented Windows MSFT_Disk-to-reliability-counter association remains a separate read-only candidate for mapped temperature/wear. Existing Windows health is a status, and previous raw NVMe readings do not prove a match to the system volume. Battery wear/power and optional Intel temperature/clock are not enabled. No new driver, elevation or external tool is part of this build.

Observed on the existing Windows 11 x64 laptop in the single authorized 0.1.0-rc.4 run (8d445e5): Overview and chart displayed real CPU/RAM, graphics, I/O and pin/AC. Hardware Monitor showed measured logical entries including 0:0, 0:1, 0:10 and 0:19 with current and retained statistics changing at successive UTC samples. Expanding Intel UHD kept the CPU group open and showed the existing mapped Windows PDH load/shared-memory readings and DXCore capacity/type on the same adapter group. No NVML activation or recording was needed for this run. UI and worker both exited 0. It ran for 48.687 seconds, with 1.061% average CPU across 47 active intervals, 349.35 MiB peak combined private bytes and 472.00 MiB peak sum of working sets. Release build and 939/939 tests passed, with 27 packaging regressions. The 14-file RC was hash verified. The updated RC does not meet the 200 MiB target. This interacted run does not establish a quiet comparable baseline, independent value parity, allocation improvements or long-run qualification. HR12/M03/G03 remain open.

## CPU and mapped storage sensor follow-through — 2026-11-21

- A standard-account Windows PDH probe returned 160 valid readings per channel across 8 samples from 20 logical processors. Processor Frequency reported 1,500–2,500 MHz (four distinct values). % Processor Performance reported 32.1–157.69% of nominal. Neither probe establishes actual/effective frequency. The isolated `--cpu-clock-probe` profile keeps the Windows-reported maximum and relative performance separate from utilization and effective clock. The new profile remains off by default and has not run on hardware through Nexalyt.
- Windows Storage CIM confirmed C: maps to disk 0, NVMe model WD PC SN810 SDCQNRY-512G-1014, 512,110,190,592 bytes physical capacity. The reliability association returned zero rows. Windows returned general status independently. Overview now accepts the physical model and capacity from the existing partition/disk query and excludes them from recorded sessions. The new Overview binding was checked with a fixture. Thermal/SMART/wear remain unqualified for C:. A future candidate should prove one volume disk extent and verify the same physical handle/device before any retained-event NVMe health read. Do not borrow earlier slot-only health data.
- No local verified source for CPU effective frequency, CPU package/core temperature, CPU package power, or DIMM temperatures. Intel MSR/RAPL and DIMM SPD/SMBus access need separately reviewed privilege/driver and distribution terms. For Intel UHD, prefer DXCore capability checks for temperature and engine frequency where supported before considering an opt-in Intel IGCL path. Require adapter identity and actual supported fields. No new GPU runtime or source activation occurred.
- The same Release supplied-chart test rendered 200 updates with 300 retained frames. Managed allocation dropped from 106,320 to 87,120 bytes/update (18.1%) after removing an iterator allocation. Single-run timing was 0.731 vs 0.781 ms/update. History frames reuse already immutable readings when adding source metadata. No end-to-end working-set, private-memory, responsiveness or GC improvement is established. RC.4 reached 349.35 MiB combined private bytes, with the UI accounting for most of it. The 200 MiB target remains open.
- Hardware Monitor layout and RC.4 distribution were left in place. The code checkpoint adds no dependency or native import. Runtime verification of the new app paths, M03, HR12, G03 and Phase 01 acceptance evidence remain open.


## Overview CPU, mapped NVMe and UI resource follow-through — 2026-11-21

- Overview separates the maximum Windows-reported frequency in GHz from relative processor performance in percent of nominal. The explicit PDH mode can show more than 100% without changing CPU utilization or inferring effective clock. Fixtures check expiry and the 157.69% case. The extra PDH counters remain off by default. A matched on/off run of the same Windows-only EXE profile is still needed before a default decision.
- The owner approved one unelevated mapped SMART trial. The isolated Release collector acquired and held the Windows volume and physical disk handles, checked a single extent and the disk identity again after one RAE=1 SMART request, and returned the measured WD PC SN810 (512,110,190,592 bytes). SMART: 49.85 °C, 2% rated endurance used, 100% spare, warning mask 0, zero media errors. Runner elapsed 846 ms including setup and stop, worker exit 0, cleanup pending false, sampled worker private 12.58 MiB/working set 40.98 MiB. The controller claims this single attempt; no retry. Receipt: `artifacts/mapped-nvme-qualification-20261121/actual.json`. An independent accuracy comparison and proof that the driver honors RAE remain open.
- The mapped probe acquires no GPU inventory or PDH counters. No disk scan, guessed index or elevation. Cases for disk numbers 1 and 9, a multi-extent volume and a remap during the read passed with supplied replies. The Overview shows SMART as a startup result for the mapped Windows disk. Other volumes may be on different SSDs or share a disk. This profile reads only the Windows volume and never assigns one disk's result to another volume. Physical model metadata is removed from recorded frames.
- WPF chart allocation fell from 87,120 to 82,069 bytes/redraw (5.8%) in the same 300-frame render test after reusing the time-axis caption drawing and clip. In matched supplied-data WPF runs of about 20 seconds, UI allocation per accepted frame was 252.6 vs 252.5 KiB (20 vs 19 frames), final private 276.20 vs 274.70 MiB and final working set 344.34 vs 336.24 MiB. Initial private stayed near 304 MiB and no measured-window GC occurred in either run. The WPF test had no worker. The final resident difference in one pair does not prove a retained-memory improvement or budget compliance.
- The actual inactive Release desktop EXE opened in 2.16s and exited normally with code 0. At first window detection it used 215.34 MiB private and 264.00 MiB working set. This supports continuing UI attribution and does not measure Live cost. Focused WPF and full Release gates cover the managed changes. No candidate version change or distribution. Phase 01 remains Conditional Complete and HR12/M03/G03 remain open.

## Integrated System Overview live acceptance evidence — 2026-11-21

- One trusted local x64 Release EXE (SHA256 EE37648317147DA72BEC7C19DDE11A8C1EF5B7D2E70FAF8FC315514DAB9C764A) ran the new explicit integrated Overview profile. CPU/RAM, Intel UHD and NVIDIA adapter-specific data, mapped NVMe SMART, system inventory, disk activity, battery/AC, the live chart, five process groups and status all populated. NVIDIA vendor readings remain an explicit launch choice. No sensor API, import, dependency, privilege, driver or Hardware Monitor page was added.
- In variant B, button actions captured 17 RAM samples. Stop Recording kept Live active and History replayed 17/17 numeric CPU samples. Pause confirmed normal worker exit and exposed Resume. The new guarded worker delivered 30 samples while the RAM session remained in the library. Close exited both EXEs with code 0. The earlier startup attempt failed before worker launch on the combined-profile renewal guard. The constructor gate now permits a renewal factory only for the integrated Overview profile. A and B ran the corrected same EXE.
- Same-build 24.16/24.11-second quiet comparison, 13 paired points each. Extra CPU PDH off/on: combined CPU 0.275%/0.424% of logical capacity, P95 summed working set 440.67/442.19 MiB, P95 private bytes 328.62/336.46 MiB. Shared resident pages may be counted twice. UI averaged 354.31/353.44 MiB working set and 277.72/282.99 MiB private; worker averaged 81.60/81.84 MiB working set and 43.99/45.55 MiB private. Pre-worker UI averaged 256.52/261.58 MiB working set; UI managed heap during Live averaged 13.48/15.30 MiB. UI is the main source of the miss. This comparison cannot isolate which UI components retain the balance. No unmeasured optimization or 200 MiB PASS is claimed. B independently emitted relative processor performance and a PDH-reported clock; the short comparison and prior Windows values do not prove reference parity. Extra counters remain off in the handoff.
- The handoff uses the tested private deployment under `Nexalyt-PrivateLab/Overview-Integrated-Live-20261121` with launchers for Windows-only GPU sources or explicit NVIDIA telemetry. Exact hashes, JSONL, comparison and four screenshots are in `artifacts/overview-integrated-20261121-live`. RAM recordings are volatile. Optional CPU temperature/power, effective clock, Intel thermal/power/clock and DIMM temperatures can remain N/A. No new RC, disk recording, Phase 02 or Hardware Monitor expansion. Phase 01 remains Conditional Complete. Performance acceptance, M03, HR12 and G03 remain open.

## System Overview acceptance remains pending — 2026-11-21

The Product Owner reviewed the Live screenshots and has not accepted System Overview. The previous Release receipts confirm clean worker exits on Pause and after Resume/Close (exit 0, no pending cleanup). The active-worker diagnostic was expected while Live. The Dashboard now shows a banner during stop or on a real cleanup/worker fault and keeps technical lifecycle fields under Advanced Details. Chart axes and Min/Avg/Max use larger text. RAM available and installed module count now appear on the RAM card from existing data.

CPU use, topology, and Windows-reported frequency were measured. PDH relative performance remains optional. The approved sources do not supply verified CPU effective clock, CPU package/core thermal or power, or per-DIMM thermal data on this laptop. Previous native/Live readings and local external-source availability checks do not establish physical sensor absence. These are outstanding sensor deliverables, and the UI explicitly marks missing readings. No new source or privilege was activated by the presentation change.

## Sensor reference and WPF memory attribution — 2026-11-21

One authorized HWiNFO 8.44-5935 Sensors-only reference session on the Acer Predator PHN16-71 / Intel Core i5-13500HX showed numeric CPU package and per-core DTS readings for both P-cores and E-cores, CPU Package Power (10.429 W in the first captured view), and Average Effective Clock (130.7 MHz in that view). Individual P-core/E-core effective clocks and both DDR5 DIMM temperatures were not verified. The last capture was near 02:02. Graceful close could not be confirmed at the 180-second limit for the elevated process, and the process was observed beyond the deadline. A later read-only process check no longer found HWiNFO64. Driver unload was not verified. Shared Memory was disabled for the reference. HWiNFO remains reference-only.

Independent source proposal: evaluate CPU-only read access for Intel DTS, RAPL energy deltas and per-logical-processor APERF with elapsed-time normalization. Keep ordinary clock, relative performance and idle-inclusive effective clock distinct. Use an optional isolated helper with fixed read operations and bounded IPC if a trusted, licensable provider is approved. DIMM temperature needs separate module capability and safe bus access verification. No helper or driver was implemented or approved by this reference run.

The Release EXE with Live off and a fixed six-second settle was run twice per rendering mode. Default working set was 269.75–285.27 MiB and private bytes 222.73–235.86 MiB. The opt-in WPF software path measured 127.43–127.63 MiB working set and 76.46–76.66 MiB private bytes. All four exited normally. The controlled window harness also reproduced the difference with about 10.4 MiB of managed heap in both modes. Raw evidence is in artifacts/overview-memory-attribution-20261121. The software option leaves the product default unchanged pending matched Live UI+worker CPU, memory and responsiveness measurements. The 200 MiB Live budget remains open. No new RC or Hardware Monitor scope.

## Advanced Sensors decision and Live render comparison — 2026-11-21

Product policy: the Standard Sensor Engine remains the default and uses the existing Windows/vendor sources. Added providers must be compatible with commercial distribution at zero SDK, licence and royalty cost. HWiNFO is reference-only. Paid HWiNFO/CPUID SDKs are outside the product plan. Use the same validated observation pipeline for Overview and Hardware Monitor. A disabled, unavailable or failing advanced source leaves Standard active and preserves source, device, unit, freshness and quality metadata.

A same-EXE Release comparison was staged from ae415fa, with the same standard-token integrated profile and unchanged budgets for both variants. The comparison disabled NVML and optional CPU PDH counters. Variant A (WPF default) opened and exited normally (UI 0, no external force), but the worker reported CollectorReadTimedOut before the first Live sample (worker -1, cleanup pending false). Variant B was not run after the failure. Live CPU, UI+worker working set/private bytes, allocation, dispatcher responsiveness and dGPU state are inconclusive. The previous inactive result remains valid for its scope. Default rendering and the 200 MiB Live target are unchanged. Review and raw evidence are in artifacts/overview-render-ab-20261121.

Candidate: use LibreHardwareMonitor 0.9.6 source as a reference for Intel DTS and RAPL, with a narrow optional Intel CPU helper if approved. Its Raptor Lake path implements package/core temperature and package power. Its clock is a ratio-based reading and can fall back to TSC frequency, so it does not qualify as effective clock. PawnIO.Modules 0.2.12 IntelMSR allows APERF/MPERF reads in source. Effective clock remains its own acceptance item with elapsed-time normalization, stable processor identity, reset/idle handling and i5-13500HX reference comparison. No DIMM, EC, SMBus, GPU or general-purpose register interfaces in the helper scope. IPC exposes fixed sensor snapshots only. The app stays on the standard token. Helper faults/timeouts keep Standard available. Process isolation cannot fix faults in a kernel driver.

The official PawnIO Setup 2.2.0 file was inspected without execution. SHA-256 matches the release listing, with valid Authenticode for namazso.eu (certificate F380DCC9F706E2756A5047B832FFE719E1BC35F5). Installer identity is separate from the signed driver/catalog/module and from redistribution clearance. The official INF restricts the device to SYSTEM/Administrators, and IntelMSR also contains a write handler. Keep the original ACL and never expose the raw device or execution interface through the helper. Compatibility on supported Windows 11 x64 with Secure Boot, Memory Integrity and the vulnerable driver blocklist unchanged remains unverified.

Distribution review before packaging: preserve notices and provide the MPL-2.0 covered source (including modifications) for any LHM files shipped. PawnIO driver is GPL-2.0-or-later with an exception for independently licensed clients over the device IO control interface. The exception excludes programs using the Pawn interface and requires applicable GPL source obligations. IntelMSR module source is LGPL-2.1-or-later. Prefer unchanged official artifacts and retain exact corresponding sources, notices and license texts under their terms. Separately verify the signed installer redistribution terms, driver/catalog signature, module provenance and dependency notices. No bundling or production integration approved by this review. The next decision is a dormant, CPU-only helper prototype with fixture data only. Driver installation/loading, elevation and hardware runtime need their own authorization.

## Intel Advanced fixture and matched Live A/B — 2026-11-21

Owner authorized the Intel CPU Advanced helper contract and fixture runtime only. A separate owned test executable uses the existing bounded collector IPC and an explicit synthetic source marker. CPU package/core DTS use degrees Celsius, package power uses watts, and logical-processor effective clock uses MHz with an elapsed interval. Clock warmup stays unavailable. The dormant lifecycle coordinator defaults off, rejects a forged Measured reply and retires only its worker on hanging or failed reads. Explicit Pause confirms cleanup and Resume opens a new session. Fixture regressions kept Standard reads available during advanced failure. Desktop does not compose the fixture or forward its data into Dashboard/history. No driver, privilege, MSR read or release dependency was introduced. Release verify passed 949/949 tests and 27 packaging regressions.

Same-EXE Release Live rerun from 4be0d40 used the integrated Standard profile, with NVML and the extra CPU counters off and the same 60-second window in each mode. Both returned 48 Live samples and exited UI/worker 0 with pending cleanup false. The earlier first-read timeout did not recur, so its root cause remains unresolved. This build adds phase/cause/elapsed diagnostics to the opt-in overview receipt. The deadline and guards are unchanged. The raw evidence and verified 14-file checksums are in artifacts/overview-render-ab-followup-20261121. The matched 20–50s interval had 15 readings per arm. Default / software: effective-capacity CPU 0.483% / 0.551%, combined working set P95 435.609 / 229.488 MiB, combined private bytes P95 318.660 / 123.949 MiB, UI allocation 23.524 / 23.489 MiB/s, and UI dispatcher delay P95 0.275 / 1.144 ms. Summed working sets can count shared pages twice. Dispatcher delay is a proxy, not input or rendering smoothness. No passive dGPU power-state readings were present. Keep the default unchanged and the 200 MiB Live requirement open.

Proposed next privilege decision, after a reviewed executable and signature/trust packet: one up-to-60s run, at most 30 snapshots, on a supported Windows 11 x64 test environment with rollback available and a previously approved official signed PawnIO installation. Use an individually approved elevated CPU-only helper and a standard-token Nexalyt UI. Capture package/core DTS, package RAPL and per-logical-processor elapsed-window effective clock, with fixed read operations, existing deadline/cleanup limits, and a clean parent-loss check. No GPU, EC, SMBus, register writes or security-policy/driver-ACL changes. Compare same sensor definitions across separate runs if authorized. Kernel faults remain outside user-mode containment. This proposal does not grant driver installation, elevation, real hardware execution or product distribution.

## System Overview sensor completion scope — 2026-11-21

Maintain the CPU, DDR5 and Intel UHD cards only. The existing Windows/PDH CPU clock remains explicitly Windows-reported and distinct from effective clock. The DDR5 card no longer fabricates one thermal row per installed module. It shows up to two valid readings on the current two-DIMM layout, keeps the original sensor alias and does not identify the alias as a physical slot. The Intel iGPU prefers its own shared-memory counter even when the maximum shared amount is missing and a firmware-reported dedicated allocation is present. NVIDIA and SSD sources are unaffected. This change adds no real new samples.

CPU: earlier HWiNFO evidence confirms Intel package/core temperature, package power and average effective clock. The next reader would extend the existing optional helper with fixed DTS, RAPL and APERF elapsed-interval access on Intel CPU only. IntelMSR 0.2.12 and PawnIO 2.2.0 are candidates. Keep the default device ACL and the Nexalyt UI at normal user privilege. Signed setup verification is recorded in the previous entry. Individual signed driver/catalog and module, exact reviewed helper and explicit install/elevation/runtime permission are still required for a bounded lab run. Report Windows-reported, directly measured and effective-clock semantics separately. Read-only local inspection found a pre-existing demand-start PawnIO kernel service in STOPPED state, registered to a portable package under the account Downloads folder. The driver file is Authenticode Valid (Microsoft Windows Hardware Compatibility Publisher), SHA-256 E19F274B9F3C917445BFF19A80BBE2EE34A54995E62BE50073122B20D86AF900, but has no FileVersion and has not been matched to the reviewed official 2.2.0 driver/catalog. The official installer inventory entry was absent. Do not start, replace or adopt that registration in the proposed run. No service or driver state changed.

Intel UHD: prior local Live evidence confirms adapter-scoped busiest-engine utilization and shared memory. For additional readings propose one normal-user read-only probe in the existing isolated collector, up to 8 snapshots or 30 seconds. Reuse the integrated adapter identity and first check DXCore state support for AdapterTemperatureCelsius (6) and AdapterEngineFrequencyHertz (9, identified graphics engine only). If needed, use the existing System32 ControlLib.dll 1.0.134 for Intel IGCL, restricted to ctlInit, ctlEnumerateDevices, ctlGetDeviceProperties, ctlPowerTelemetryGet and ctlClose. Match the Intel iGPU by exact Windows adapter ID before telemetry, never by name or ordinal. In IGCL accept supported fields only and derive average GPU watts from the GPU-domain energy/time delta; no CPU-package power substitution. Unsupported, no match and temporary read failure are distinct outcomes. Current ControlLib.dll is Authenticode Valid (Microsoft Windows Hardware Compatibility Publisher), SHA-256 BA498D9978F1ECF99838FC56C7421A22FC77DB61F3DBB9A1BB0C8BEB8A49A276. No new API was invoked. Do not ship the driver DLL, update drivers, use setters, change GPU power policy or query the NVIDIA adapter as part of this probe.

DDR5: Windows inventory provides module identity and locator but no live DIMM temperature. SPD hub thermal capability is optional and the upstream RAMSPDToolkit path uses a privileged controller. Require per-module SPD identity to match a unique firmware locator locally, no serials in output, with proved controller/slot topology. The laptop's sensor availability and safe bus path are unverified. Do not scan EC/SMBus or infer DIMM sensor absence. Keep unavailable until an independently reviewed DDR5-only read plan exists. No HWiNFO or new Live run, A/B, RC or Hardware Monitor expansion for these presentation changes.

## Intel UHD real sensor delivery — 2026-11-21

A bounded normal-user probe matched one exact Intel iGPU Windows LUID between DXCore and IGCL. The installed signed ControlLib 1.0.134 reported 600–750 MHz and energy/time deltas of 8.31–15.15 W across 7 intervals. DXCore indicated no temperature/frequency query support on this driver and IGCL reported temperature unsupported in all eight successful calls. This proves a limitation of the tested APIs on this installation, not absence of physical sensors. Source and raw output are in artifacts/sensor-native-qualification-20261121.

Release source 98135df runs Intel UHD optional via --overview-live --intel-uhd-sensors. It uses a second owned worker with separate lifecycle and resource checks. The signed System32 loader is hash-pinned for this locally qualified build. Standard collection is independent and the adapter remains opt-in. Windows LUID correlation stays in memory and is stripped from saved counter context. On the current laptop, the checked Release EXE recorded 27 Standard samples while the Intel UHD card displayed 600 MHz, 11.1 W and N/A with IntelTelemetryUnsupported. The UI, Standard worker and Intel worker exited 0 and had no pending cleanup. The test used the optional software-render flag for headroom, without an A/B benchmark or a default change. Power is the average derived from the IGCL GPU energy domain across two samples; independent instrument accuracy is unverified. Scope does not include a public release or Hardware Monitor changes.

PawnIO 2.2.0 was unpacked as data from the exact official installer. The official x64 .sys and .inf both passed kernel /kp catalog verification and separate Windows build 22631 catalog checks. The Microsoft-signed catalog covers both. The verified .sys hash starts FCA6E7D5. The laptop's existing stopped service points to a different portable binary, E19F274B. A clean install or in-place upgrade cannot be assumed to preserve that shared registration. The service was not started, replaced or removed, and the installer did not run. CPU package/core temperature, package power and effective frequency therefore remain blocked from Nexalyt hardware validation. The official 0.2.12 module archive and IntelMSR payload were hash checked as data, with no module load. The vendor distinguishes the proprietary official binary from the GPL source and permits redistribution of the installer, not blanket redistribution of extracted binaries.

Windows inventory returned Crucial CT16G48C40S5.C8A1 in Controller0-ChannelA-DIMM0 and CT16G48C40S5.M8A1 in Controller1-ChannelA-DIMM0. These identities are independent of the physical sensor capability. No verified temperature endpoint and no safe controller-to-module thermal transaction were established, so DDR5 temperature remains unavailable. No EC or SMBus scan occurred.

## CPU card follow-through — 2026-11-21

Overview uses the existing CPU model, physical core/logical thread topology, total utilization and clock with its Windows source label. The card additionally shows the highest load among valid measured logical-processor PDH samples when present; no new poll and no inferred effective clock. Package/core DTS, package watts and effective clock are still pending real measurement admission.

A bounded standalone read-only CPU qualification helper was implemented in artifacts/cpu-card-qualification-20261121 using the verified official PawnIO declarations and fixed Intel DTS, RAPL and APERF/MPERF inputs for the i5-13500HX. It checks the official driver path and binary, administrator token, running service, exact library/module hashes, processor topology, sample bounds and cleanup before or during applicable execution. It accepts no arbitrary hardware command and does not manage the service. The compiled final helper was executed in preflight-only mode. It returned PawnIoOfficialServicePathRequired (exit 12, hardwareAccess=false) against the existing portable service. The library was not opened, module was not loaded and no MSR read or UAC occurred. This helper is for qualification only and does not feed the product UI. Its hardware-reading path and results remain unverified.

A real CPU run requires a safe resolution of the existing PawnIO service conflict or a compatible physical lab with the independently verified official installation. The current ImagePath belongs to the directory of CapFrameX Portable 1.8.6.2. Replacing it can affect sensor collection in that separate application and requires an explicit migration decision. The driver and CapFrameX configuration were preserved.

## Official PawnIO and CPU hardware qualification — 2026-11-21

The owner approved replacing the existing shared PawnIO driver registration. The old CapFrameX portable service configuration, registry export, security descriptor and binary hash were captured before setup. The exact Microsoft-catalog-verified official PawnIO 2.2.0 installer completed with exit 0 and no requested reboot. Windows now reports the official x64 driver under DriverStore, SHA-256 FCA6E7D58B0CF38DBB913A2B9E532F48629145D395F454B16A9F58E97B8D3940, and the PawnIO service Running. The CapFrameX executable and portable driver file hashes are unchanged. The shared registration did change and this exact CapFrameX version has not been runtime tested against it.

The pinned read-only CPU qualifier ran elevated from its protected Program Files directory. It collected 8 valid package temperatures, 112 core temperatures (14 physical cores x 8), 7 valid power intervals (9.023–13.277 W), and 140 valid effective-clock values (20 logical processors x 7 intervals). The first power and effective-clock sample correctly needs a baseline and has no numeric value. The final package was 47 C, cores 39–44 C and package power 9.032 W. The helper and its controller returned 0 without forced shutdown and no helper remained running. Nexalyt Desktop was not elevated and was not run for this qualification.

Evidence is in artifacts/pawnio-22631-migration-20261121, especially before.json, after.json and cpu-qualification.json (SHA-256 BC563040F2E870AF44694F2586BEA3FAF70053301A2BBF30285BFCD425CBD817). The old portable path is no longer the hardware lab blocker. The qualifier is not a live product source. The pending deliverables are authenticated user-mode transport from an isolated optional helper to the normal-token dashboard, source/interval preservation and failure fallback, and an independent matched-laptop comparison plus Live and cleanup verification. CapFrameX sensor/capture equivalence and longer-duration qualification remain unverified.

## CPU card Live integration — 2026-11-21

Local Release fbb09b7 added an explicit --overview-live --intel-cpu-sensors launch option. The ordinary desktop remains on the standard token. The exact protected helper is individually elevated through Windows UAC. The desktop accepts bounded, topology-validated frames only from the launched process over a random same-user, one-way local pipe. Closing the pipe fences presentation and the helper stops on loss of its output or by watchdog. The locally built helper source is under artifacts/cpu-card-qualification-20261121. It is not bundled in the normal product or a public release.

The real Release run on i5-13500HX rendered Package Temperature 50 C, Package Power 11.4 W and an average effective frequency of 91.9 MHz on the CPU card. The final accepted frame contained valid temperatures for 14 physical cores (available through the thermal tooltip) and effective frequency for 20 logical processors. The existing Windows-reported clock is retained and identified separately. The controlled opt-in helper completed the 8-frame window and no helper process remained after the app closed. Standard acquired 25 samples, with UI and Standard worker both exit 0 and no pending cleanup. The app and helper binaries matched the reviewed hashes. Release automation passed 949/949 and all packaging regressions. Raw evidence is under artifacts/overview-intel-cpu-live-20261121.

This is a one-shot 8-sample Live qualification. The CPU values expire after 3 seconds without a new frame. No continuous-session qualification, interrupted Pause/Resume hardware run, synchronized independent sensor cross-check, or CapFrameX post-install verification was completed. Intel CPU sensors remain opt-in and scoped to this validated local hardware/driver/helper configuration. There was no additional driver installation, security change or CapFrameX modification.

## Phase 01 closed for development — 2026-11-20

**Development status: Conditional Complete.** The Product Owner explicitly ended Phase 01 development after reviewing the open qualification items. The handoff is the bounded Development Preview. Qualification findings below carry forward to the release backlog. Prior passes, partials and failures retain their evidence and scope.

| Gate | Result | Evidence or remaining action |
| --- | --- | --- |
| A — Live and lifecycle | Pass for bounded current-machine workflow | The final sensor build plus diagnostic-only change reached Ready, remained Live through 142 seconds without agent UI interaction, then stopped during an in-flight exchange. The worker reported exit 0 with cleanup confirmed. The separately held UI also exited with code 0. |
| B — Hardware and accuracy | Partial | CPU/RAM previously passed a short current-machine reference screen: 27 seconds of CPU overlap with 0.037 percentage points mean difference and 28 RAM pairs with 0.204 percentage points maximum difference. The CPU reader, timing calculation and physical RAM percentage math were reviewed against that build. This does not qualify fresh all-source parity, CPU package sensors or GPU sleep state. The newer GPU/NVMe sources have functional and N/A evidence. |
| C — Recording and HR12 | Pass for tested private NTFS operations; HR12 open for release | New synthetic files exercised fault preservation, validation and exact deletion. The previous app saved and replayed real files, and the new codec preserves sensor context in fixtures. Recordings stay opt-in. Deployment on a serviced client and the full release storage review remain. The approved equal-account alias risk is explicit. |
| D — Dashboard | Pass for the observed standard-scale workflow; partial qualification | Live, source rows, metric selection, a chart and recorded timeline observed. Cross-DPI, keyboard and accessibility qualification still needs the serviced test environment. |
| E — Resource, endurance and M03 | CPU short screen pass; working set above target; remainder open | Three eligible points over 60.315 s gave UI+collector CPU 0.333% of capacity, resident sum 364.9–376.2 MiB versus 200 MiB, private sum 264.2–274.0 MiB and UI managed allocations 26.38 MiB/s. Resident sum can double count shared pages. The UI alone was above 200 MiB. Managed heap stayed 10.6–17.9 MiB in this interval; this does not establish absence of leaks. Dispatcher samples are not input/render p95. Do not infer 8 hours, system suspend/resume or dGPU sleep behavior from this run. |
| F — Handoff | Inactive Preview available | The handoff package is artifacts/Nexalyt-Phase01-Qualification-20261120 from build checkpoint 0f5b35b, with 14 checksummed artifacts. The owner accepts the Modern Dark UI foundation before any Phase 02 implementation. Commercial signing/security review is separate. |

The release backlog starts with profiling the measured memory and allocation overhead on the reference build and verifying the budget in quiet measurements. Run the serviced x64 Windows 11 suite and physical hardware parity/sleep/wake on their applicable environments. Use an explicitly scoped endurance run with preserved watchdog, resource aborts and private storage opt-in. The existing Preview stops at 600 reads or 600 seconds. There is no equivalent eight-hour receipt from combining short runs. The present Windows 11 Home 23H2 is out of Microsoft servicing, so repeat runs on this machine cannot close M03. See the [Microsoft lifecycle table](https://learn.microsoft.com/en-us/lifecycle/products/windows-11-home-and-pro).

The quiet-run summary and separate controller receipts are under `artifacts/hardware-recording-closeout-20261116-01` with prefix `sensors-closeout-resources-20261120`. Prior reference results are in `artifacts/mvp1-session-follow-through-20261102-01/session-1-analysis-v2.json`.

## Modern Dark UI foundation

The independent UI preview is packaged at `artifacts/Nexalyt-ModernDark-20261120`. The previous bounded Preview is preserved. Overview, History & Recording, Hardware, Advanced Details and Settings share one WPF navigation shell. Navigation moves to the top at narrow widths or when selected in Settings. Overview expands a CPU chart from existing rolling history. History still supports metric selection, comparison and session replay. Technical details are disclosed on demand. Settings are in memory. The UI package is inactive by default.

The bounded comparison uses the same machine, runtime and window size. It compares ten one-second points after five seconds of settling with Live off and no UI automation or interaction during sampling. The old UI used 208.8–210.0 MiB working set and 156.1–156.4 MiB private commit. See `artifacts/modern-dark-20261120/ui-resource-comparison.json` for the new package and raw points. Working set includes resident shared pages. Private commit includes paged-out memory. Shared residency cannot be computed by subtracting these metrics. The 200 MiB active budget is unchanged and remains unqualified. Gaming Lab runtime qualification remains on hold.

The owner reviews this UI foundation before Phase 02. The Phase 01 accuracy, resource, endurance, sleep/wake, M03, HR12 and release review entries remain open. Revisit Phase 01 for serious defects, direct dependencies or scheduled qualification.

## Reference dashboard design

The Product Owner approved the navy dashboard reference as the UI direction for Nexalyt. New pages use the shared typography, navy panels, blue/violet/cyan roles, accessible navigation and focus treatment in `src/Nexalyt.Desktop/Themes/Dashboard.xaml`. Layout uses a three-column reading surface on wide windows, with sidebar, primary trends and right information rail. On narrow windows the shell keeps the global Stop controls available. The Overview uses a fixed card arrangement that scales to the available area without scrolling.

The reference-based WPF Preview is packaged at `artifacts/Nexalyt-ReferenceUI-Review-20261120`. It shows source-bound CPU/RAM/GPU/volume highlights, a rolling selectable trend with statistics, source and guard status, system information, explicit Recording actions and RAM session navigation. Full metric cards render in Hardware Monitor. The current Overview combines the Live trend and recent statistics in one card, using the existing 300-frame, 8 MiB, five-minute RAM ring. Select one, three or five minutes (default), and toggle CPU, RAM, GPU 1 (the discrete source) and disk I/O. The compact Overview includes a five-row process-layout sample marked as under development, with N/A usage values. Disk throughput uses a separate MB/s axis. History retains per-source GPU/disk trends, file and RAM session replay, and existing storage controls. Reports summarize the current History selection. Gaming Lab, Diagnostics & Recommendations, and Cleanup & Optimization are marked Coming soon. There is no process-usage surface in Phase 01.

The current chart UI review package is at `artifacts/Nexalyt-Live-Trend-20261120-Release`. The inactive WPF window opened and changing the range changed its time axis. Release, lint, all 917 tests and 27 packaging regressions passed. The five-series WPF fixture averaged 0.601 ms and 106,293 managed bytes per redraw over 200 updates at 300 retained frames. A five-second inactive observation measured about 202.3 MiB private commit and 265.6 MiB working set. These measurements cover the renderer fixture and inactive UI only. Live resource qualification remains open.

The window review build is at `artifacts/Nexalyt-Window-Fit-20261120`. Standard maximize respects the window work area and F11 toggles full-screen. On the current machine the inactive UI showed all overview cards in both modes and F11 restored the maximized layout. The normal startup size is capped to the available work area. Narrow widths reflow the dashboard vertically. Mixed-DPI and separate display verification remain open.

The Recording and Quick History review build is at `artifacts/Nexalyt-Recording-Cards-20261120`. It shows the three latest RAM sessions and in-memory options for duration, metric groups, Recording-only sample spacing, RAM quota and the existing disk opt-in. The hard quotas, automatic stop and disk format remain in force. Release and 28 focused tests passed. The inactive window and settings panel opened on the current machine. The fixtures exercised selected metrics, interval, time limit and filtered file encoding without activating disk recording or hardware in this build.

The no-scroll Overview review build is at `artifacts/Nexalyt-Overview-NoScroll-20261121`. Quick History shows up to three entries according to the card height. The inactive window showed all cards in the default, reduced and maximized layouts with Recording settings expanded.

The package opens inactive by default. A separately authorized trusted Preview retains automatic Live startup, with existing resource limits. No new source or dependency is needed. Automatic Live and recording remain separate. Live RAM, full accessibility and multi-monitor DPI qualification, M03, HR12, sensor accuracy, sleep/wake and endurance stay open. Phase 01 remains Conditional Complete. Phase 02 awaits the owner.

## System Information card

The Release build at `artifacts/Nexalyt-System-Inventory-20261121` was opened on the current machine with Live inactive. The Overview showed Windows 11 Home Single Language 23H2 (22631.6199), Core i5-13500HX (14 cores, 20 threads), Intel UHD Graphics and GeForce RTX 4060 Laptop GPU, 32 GiB installed DDR5 at 4800 MT/s, and the capacity of the Windows volume C:. The screenshot is in the same build folder. Release built without warnings or errors. The full gate passed 922 tests, 42 source-boundary cases and 27 packaging regressions.

Inventory is a local read-only startup snapshot. The validated firmware-cache format is best effort. The card identifies Windows' logical volume and the mapped display descriptions. Physical SSD identity and per-adapter VRAM still lack a verified association in this snapshot. Sensor accuracy, resources, endurance, sleep/wake, M03 and HR12 remain open.

The System Information card now opens a dedicated five-section details page with a top-right return action. Both views reuse one startup snapshot. The details show every reported adapter description, distinct CPU and RAM fields, and the Windows logical volume capacity, file system and free space at startup. The current machine reported C: as NTFS, 475.66 GiB total and about 159 GiB free. The owner review build is at `artifacts/Nexalyt-System-Details-Release-20261121`.

The CPU/RAM/GPU Overview cards are in `artifacts/Nexalyt-Overview-Hardware-Cards-20261121`. CPU displays the firmware-reported boot clock alongside the existing Live CPU utilization. RAM displays the configured transfer rate and installed size independently of Live usage. The GPU picker displays startup adapter descriptions without assigning readings to those names, and keeps NVML and DXCore choices separate in the trusted Preview. Type is available only where DXCore reports it. Zero use never implies sleep, and no Windows drive-letter/physical health mapping was added. Latest user review is UI; current native measurements and cross-source device identity are not qualified by these tests.

## CPU/RAM/GPU card qualification — 2026-11-21

The owner-approved one-time standard-token worker session returned eight frames and exited normally (exit 0, cleanup confirmed, peak worker private memory 36.84 MiB). All eight showed Windows-reported CPU clock 2500 MHz and current RAM utilization/used/total. NVML named the RTX 4060 Laptop GPU on the same handle as its utilization (0% during the run), memory, temperature (47 °C), clock and power (1.81–2.82 W). DXCore reported a discrete RTX 4060 but no Intel adapter in this session. Intel UHD remains available in startup inventory without Live values. Names from separate APIs do not merge identities. iGPU Live capability, dGPU power state, CPU package thermal/power and DIMM temperature remain open. The inactive UI review Release is artifacts/Nexalyt-Overview-Card-Sensors-20261121.

## Device power and optional thermal source — 2026-11-21

The expanded read-only card profile ran eight standard-token samples, exited 0 and confirmed worker cleanup. Peak worker private memory was 39.18 MiB. Windows PnP lists the Intel UHD and RTX 4060 as present and OK. The DXCore graphics list exposed only RTX 4060 in this session. Its exact LUID/device-interface/devnode path reported D0 in all eight samples, while NVML utilization on its separately named RTX 4060 entry was 0%. Windows reports the most recent D-state, with no D3hot/cold distinction. The local WMI source returned unavailable. Upstream LibreHardwareMonitor removed the WMI publisher in 0.9.5 (issue #2143); the opt-in reader is legacy-compatible only, and no downgrade, installation, driver load or privileged sensor activation was performed. CPU package and DIMM measurement on this machine still lack a current supported publisher. The inactive Release is artifacts/Nexalyt-Overview-ExtendedSensors-20261121.

## Portable Preview 0.1.0-preview.1

The Overview now shows a real, on-demand Windows process snapshot ordered by working set. It reads up to 1,024 process entries off the UI thread, retains at most five rows and disposes the enumerated process objects. The timestamp describes the snapshot. It does not collect per-process CPU/GPU, paths or command lines and does not poll. Other existing cards, chart bounds and separate Live and RAM recording controls carry forward.

Release, lint, 926 regression tests, 42 source-boundary cases, eight lifecycle receipt checks and 27 packaging checks passed. The versioned x64 package records 14 artifact hashes and starts inactive unless separately prepared as a trusted private Preview. Portable UI, deployment and resource evidence are kept under artifacts/preview-delivery-20261121. Earlier sensor and recording receipts describe their own bounded builds. HR12, M03, sensor accuracy, the active resource budget, endurance and sleep/wake remain open. Phase 01 remains Conditional Complete and Phase 02 has not started.

## Hardware Monitor product candidate 0.1.0-preview.2

The packaged desktop has a separate product startup path with its seven collector hashes embedded at build time. It starts the existing bounded combined read-only profile from a trusted local extraction with no lab manifest or command argument. The package compares the embedded catalog with the final worker files before copying. CPU/RAM, battery/AC, capacity of the Windows logical volume and display inventory are in scope. Independent RAM recording/history are retained. No product storage writer, PDH, NVML or NVMe probe is enabled. Inactive and authorized lab builds are still available independently.

The candidate preserves the finite Preview cutoffs and resource guard. It needs actual startup/Live/RAM playback/cleanup validation against the exact packaged artifact. Phase 01 stays Conditional Complete. HR12, M03, Live performance, endorsement and public signing/release gates remain open. No Phase 02 work.

## Live Dashboard follow-up 0.1.0-preview.3

The product Overview samples up to five processes by resident RAM every two seconds while visible and Live. CPU is the change in processor time for the same PID and start time divided by elapsed monotonic time and logical CPU capacity. Missing or unreadable CPU remains N/A. Per-process GPU is N/A until a correctly attributed source is qualified. The chart accepts DXCore load only for a source-local adapter explicitly reported as discrete in that frame. The static MB/s axis caption and the GPU power-state line on the Overview are removed. Counter units remain in tooltips. CPU and RAM still use the existing hardware sampling cycle. No new native source, disk recording or extension of the existing session limits was enabled.

Release build, lint, 927 regression tests and 27 packaging regressions passed. Live performance, HR12, M03 and public release qualification remain open.

## Overview measurement labels and grouped processes 0.1.0-preview.4

The Overview ranks the top five groups of equal executable names by summed per-process working set. The working set includes shared pages, so sums can count those pages more than once. This is an executable-name grouping rather than a Task Manager app tree or the Task Manager Processes memory column. CPU adds only measured deltas from unchanged PID/start-time pairs in each group, with a lower-bound display and sample-count tooltip for partial coverage. Up to 1,024 process rows and 128 CPU reads per two-second snapshot. No paths, identities or persistence were added.

The status card now distinguishes disabled GPU/SSD sources from a source that has no sample, and shows CPU package temperature when the selected profile has a valid sample. The product profile continues to omit GPU per process, GPU sensor polling and physical disk health. The Windows wildcard-array PDH approach is a candidate for addressable process/GPU metrics, not a qualified product source. Phase 01, HR12, M03 and public release statuses are unchanged.

## Product package with reviewed GPU libraries 0.1.0-preview.5

The repeated on-machine CPU/RAM check of the prior packaged worker found 16.32 seconds of CPU overlap, mean busy-time difference 0.0105 percentage points, 17 matched RAM samples with 0.0300 points maximum error, and an exact total of 31.7264 GiB. Worker exit 0 and cleanup confirmed. See artifacts/Nexalyt-Overview-Accuracy-20261121-summary.json. This result does not qualify xung, GPU, temperatures, product resource budgets or public release.

The optional product hardware build embeds the three signed, previously reviewed System32 library digests for DXCore, NVML and processor power information. The normal product keeps the CPU/RAM profile. The tagged hardware build can start the existing isolated read-only Cards profile from the trusted package without a runtime manifest. It adds no native import or dependency, does not ship driver DLLs, and deliberately excludes the unproductive legacy CPU/DIMM thermal publisher, PDH and NVMe. Driver or Windows DLL changes require a new reviewed catalog. A live run of this exact composition, thermal/physical-storage coverage, sustained resources, signing and independent public release gates are separate.

## Overview GPU picker and mapped Windows NVMe health 0.1.0-preview.6

The Overview collapses a unique duplicate DXCore/NVML label for a model classified as discrete, with NVML used for the visible reading. Multiple identical models remain selectable when the match is ambiguous. All DXCore and NVML observations remain separate in Hardware and Advanced Details. The RTX product includes a fixed startup Windows Storage query for a single NVMe disk mapped to the system volume and shows the enumerated health code with source and timestamp. The Windows reference on the current machine returned C: to Disk 0, BusType 17 and Healthy (0). No SSD lifetime or SMART reading is inferred.

The current machine exposes 401 valid GPU engine rows and 19 process identifiers through Windows PDH, above the existing reader's 256 counter ceiling. That confirms a source and the bounded-reader blocker for per-process GPU, not product integration. The selected standard account's Process V2 private-working-set probe did not return a sample. ACPI exposed a generic thermal zone only; CPU package and DIMM source attribution remains Open. HR12, M03, normal Live performance, endurance and commercial review/signing remain unchanged.

## Continuous Intel CPU monitoring

The bounded Live session reads Intel CPU Package/Core Temperature, Package Power and Effective Clock once per second through the opt-in PawnIO helper for the qualified Core i5-13500HX. Standard Monitoring remains under the normal Windows account. CPU sampling stops at 600 reads or 600 seconds, on Pause/Close, or when the existing resource guard trips. Resume requires an explicit action and Windows elevation consent for the new helper. The CPU card keeps the model and readings. Core/thread topology remains in System Information.

Local Release run at d66c377 completed 33 advanced samples before Pause and 26 after Resume. Package temperature, power and effective clock updated in the live card. The two Standard workers exited with code 0 and both advanced helper exits were confirmed. The app exited with code 0 after Close. The helper sampled about 5.7 MiB private memory. Evidence: artifacts/overview-intel-cpu-session-20261121/overview-A.jsonl and exit-A.json. The follow-up binds only the model name and displays live CPU-wide average effective frequency in the primary clock slot. Live Windows frequency is an explicitly labeled fallback. The helper requests a hidden console while keeping Windows elevation consent. CPU card functional validation is complete for this laptop and bounded profile. Cross-machine support, synchronized reference accuracy and endurance remain open.

## Ordinary Live and Intel Overview

The product Live path keeps one Standard worker until Pause/Close or a safety stop. Development, manifest-bound Previews and the existing evidence test path retain their finite session budgets. The Live chart keeps at most 300 frames, five source minutes and 8 MiB of accounted payload. The resource guard retains the last 60 samples in normal operation and includes both optional Intel workers in its combined limit. Recording limits remain separate. Advanced CPU remains off by default. Ordinary Live selects a separately provisioned hash-pinned CPU helper with one UAC consent at session start and per-read watchdogs. Tests retain the prior bounded helper.

The combined Intel launch uses the existing DXCore/IGCL LUID match. The installed ControlLib already yielded iGPU clock and GPU-domain watts. Its temperature field reports unsupported on this driver. The two DDR5 modules are identified by firmware inventory, without a verified channel from either physical module to a temperature reading. No DIMM temperature is attributed by order, and no SMBus/EC probe was added. The RAM card keeps utilization, used/total and speed. The 200 MiB release memory target, long endurance and public hardware support remain open.

The packaged 2c7ffd6 app ran the ordinary combined Intel path on this laptop. CPU and Intel UHD values updated together, Pause retired all three workers, and the UI closed with code 0 without force. A spot check recorded 154.34 MiB combined private memory and 303.03 MiB summed working sets (shared pages may be counted more than once). The short real run leaves sustained resources unqualified. A managed regression crossed 625 virtual seconds/reads and retained the last 300 chart frames. The bounded automated mode remained covered by the existing tests. See artifacts/overview-continuous-20261121/runtime-result.json.

### RAM card temperature rows

The Overview now lists every valid measured DIMM channel within the sensor contract's 16-channel bound. It preserves each source identifier and excludes invalid, stale or missing values. This identifier does not claim a physical slot. A short scroll area handles larger lists without moving the bus speed row below the card. If no temperatures are available, the card shows a single N/A above the bus speed. The current standard product profile has no verified in-use DIMM temperature source. Windows inventory identifies the known laptop's two modules but does not provide temperatures. LibreHardwareMonitor uses optional SPD thermal capability; a dedicated, separately reviewed source and a unique module-to-firmware-slot match are still needed before enabling DDR5 telemetry. No SMBus/EC access was added.

DDR5 qualification on the Acer host: the installed FA613C4A helper and SmbusI801 module match the artifacts in runtime-validated/attempt-1.json. That receipt records exit 35 after 208 ms in the sample. The installed source reaches exit 35 only after reading back the original SPD page. No module was matched and no temperature was emitted. The following one-shot review attempt stopped before SMBus because the destination helper already existed with a different hash. Both receipts are under artifacts/ddr5-spd-qualification-20261121. Preserve the original files. Do not repeat the rejected page-select path or weaken write protection. A new path would need an independently validated slot-to-SPD-endpoint map and a temperature-only read that does not change the SPD page.

The approved temperature-only snapshot resolved the read blocker on the Acer laptop. SPD endpoint 0x50 reported 49.25 C and 0x52 reported 49.75 C in 237 ms. The helper and elevated launcher exited normally, no page selection was requested, and the existing driver and SMBus module were retained. See artifacts/ddr5-spd-qualification-20261121/temperature-only/actual-result.json. These are two distinct live sensors at capture time. They are not mapped to either firmware slot. The single-sample grant was consumed. Dashboard integration requires a verified slot mapping or a Product Owner decision to label each module by SPD endpoint, followed by explicit authority for bounded validation of Live polling.

Optional DDR5 Live is connected in the managed Overview via --overview-live --dimm-sensors. Product Owner accepted source-endpoint labels; the card shows SPD 0xNN and discloses that physical slots are unverified. The opt-in helper is hash-pinned, starts once per session, discovers eligible endpoints once per session, polls only temperature at three-second rest intervals without writing SPD page or EEPROM registers, and contributes to the combined resource guard. Cancellation/expiry clears the values. Qualification of the earlier one-shot confirmed both endpoints, not continuous polling. The new elevated helper needs approved trusted deployment and a bounded integrated run before Live is hardware-qualified. Source and binary evidence are under artifacts/ddr5-spd-qualification-20261121/live.

The approved 2026-11-22 integrated Live check of 6ac8d61 displayed SPD 0x50 at 43 C and SPD 0x52 at 42 C on the Compass_RTX qualified laptop (Acer Predator PHN16-71). The 4800 MT/s row followed both readings. Pause removed both values, and the controller closed its owned window normally at the deadline. UI exit was 0 after 29.096 seconds, with no remaining DIMM or standard collector worker. The pre-existing installed helper matched the approved hash and was reused. Physical slots and long-term resource budgets are unqualified. This one-shot grant was consumed. See artifacts/ddr5-spd-qualification-20261121/live/live-ui-result.json and live-wrapper-result.json.

System Overview Live chart update (2026-11-22): the default is 1 minute, with 3- and 5-minute views over the same 300-frame history. The hover layer aligns the nearest frame, local timestamp, series values and color markers without rebuilding the plot on pointer movement. Disk read/write use a separate MB/s scale and prefer the Windows physical-disk total when available. A warmed Release WPF test with the same source snapshots measured 0.234–0.251 ms and about 42 KB allocated per update at 1 minute, versus 0.701–0.742 ms and about 82 KB at 5 minutes. This is chart update evidence only.

System Overview closeout review (2026-11-22): the status card keeps its compact source and Live indicators. The top-bar bell opens the existing Advanced Details page, which retains collector guidance, lifecycle diagnostics, and development controls. The Overview's implemented scope includes system inventory, CPU/RAM and selected GPU cards, disk throughput, top process groups, Live trend and independent RAM recording/replay. Prior on-device traces validate advanced CPU, two SPD temperature endpoints, Intel UHD clock/power and mapped Windows NVMe health under their individual profiles. DIMM slot mapping, Intel UHD temperature on the current driver, process GPU availability on all drivers, and full multi-drive health coverage are still limited. Alerts report measurement/source status. Disk recording remains gated by HR12. The 200 MiB working-set target, sustained resource use, sleep/wake, endurance, applicable sensor accuracy, M03 and G03 remain open. The Product Owner accepted this Overview scope for handoff on 2026-11-22. The existing limitations and release gates remain open.

The local Overview handoff uses the reviewed product collector with the existing opt-in sources. One explicit launch can select NVIDIA and Intel UHD together, with separate opt-ins and Windows consent for the installed Intel CPU and DDR5 helpers. Standard Live runs under the ordinary account. Product recording is RAM-only in this package. The Overview handoff is scoped to local acceptance. Commercial Release is tracked separately.

The product EXE now requests Advanced Live when opened with no arguments. The existing NVIDIA/Intel sources retain their deployment checks. Advanced CPU and DDR5 still use separate Windows consent with the installed hash-pinned helpers. The DIMM launch waits for the CPU helper's first frame or exit before prompting. Missing optional GPU libraries leave verified sources usable. Explicit development and evidence entry points retain their prior arguments and limits.

The no-argument product smoke run at b47959b showed CPU package readings, both SPD temperatures, RTX telemetry and disk data on the local laptop. Computer Use confirmed Live stopped at the private-memory guard before three minutes. The highest sampled aggregate before the stop was 349.1 MiB private and 480.2 MiB summed working sets, including possible shared pages. All four workers had exited at the end. The next build uses the previously exercised WPF software renderer on the default launch. Resource guards and explicit comparison modes remain intact.

The four Live chart legend choices now persist as one preference byte in Local AppData. The stored value contains no telemetry or recordings. Missing, invalid or inaccessible preferences use the normal visible defaults.

System Overview closeout: GPU 1 is selected at every fresh launch, including a one-adapter machine, and missing samples never switch the default to another GPU. Manual choices remain session-only. The Overview GPU card shows its memory icon and formatted value without a visible caption. The tooltip identifies the memory type, and source readings remain available to Hardware Monitor. Hardware Monitor is the next product area.

Hardware Monitor first dedicated UI pass: collapsible device groups, a compact current/minimum/maximum/average table, and per-row source, validity and UTC details. The page reuses existing Live frames and only rebuilds historical statistics when that history changes. Intel CPU package/core/logic, DDR5 SPD and exactly mapped Intel UHD readings use the existing workers and appear as current-only where they are absent from history. CapFrameX's public SensorService was used as a reference for separate acquisition and consumption; REA was unnecessary for this change. No change to launch, permissions or collector behavior.

Hardware Monitor now groups sensors by device and physical quantity, with semantic colors and a separate Details location for raw source diagnostics. Board identification uses existing cached SMBIOS type 2 (manufacturer/product only, present only when unambiguous). Managed Windows inventory reads startup Ethernet/Wi-Fi link metadata without IP/MAC capture or polling. Source coverage gaps for board sensors, CPU voltage, detailed GPU thermals/voltage/fans and battery voltage/capacity/wear are marked as unavailable. The inventory source pin was updated for these read-only projections. No sensor activation or new native binding was added.

Hardware Monitor replaces nested selecting grids with one vertical scrolling surface and aligned read-only rows. Stable sensor rows update in place when source topology is unchanged. Network inventory and its cards were removed. Separate PCH and ACPI thermal-zone groups report unavailable pending an attributable source. DIMM temperatures use only existing verified inputs (SPD endpoint labels are not physical slots). The NVIDIA rows use existing measurements; extended telemetry remains capability-dependent.

Hardware Monitor now keeps its page title and Live badge visible while the device list scrolls. Intel CPU package/core/logical, DDR5 SPD and uniquely mapped Intel UHD rows show min/max/average for valid samples displayed since opening the page. The optional statistics cache has a hard limit of 64 entries and clears on navigation. NVIDIA memory read/write activity uses the existing NVML utilization query and is separate from VRAM allocation. No extra sampling, native imports or dependencies. The Release UI was checked with the collector inactive, including scrolling to ACPI. Board/PCH/ACPI readings, advanced NVIDIA thermals/voltage/fans and battery capacity/wear remain unverified. This change does not close the remaining Phase 01 qualification gates.

Release package 0.1.0-rc.4 from 5ba2f61 (artifacts/Nexalyt-HardwareMonitor-Statistics-20261122) verified all 14 artifact digests. Full automated verification passed 959/959 tests and 27 packaging regressions. A bounded Live trial on Windows 11 x64 23H2 used software rendering, the standard CPU/RAM and NVIDIA profile, and the existing Intel UHD helper. Hardware Monitor scrolled with the title and badge visible. RTX 4060 reported 0% memory read/write activity while idle and separately displayed 232 MiB VRAM occupied. Intel UHD clock and power updated with populated min/max/average; temperature remained N/A. Pause took effect after 32 samples, the standard worker and UI exited 0, and no trial process remained. The final report did not retain the auxiliary worker exit code. The sampled peak was 177.4 MiB combined private bytes and 311.7 MiB summed working sets; the advanced CPU/DDR5 helpers were off, so this is not a full-Advanced performance or endurance result. During Pause the small badge briefly says Starting until cleanup completes; the startup/stop banner and final Paused state were visible. This evidence does not establish full Phase 01 or sensor accuracy.

Hardware Monitor adds firmware-named thermal zones from the existing PDH query and shows Stopping while Pause drains the worker. The owner authorized read-only Windows Battery Class and NVIDIA memory/driver-reported maximum fan RPM, with nine explicit System32 declarations. There are no new dependencies or changes to Windows. Windows battery and ACPI entries stay outside session recording selections. System32 ABI, source manifest, regression and packaging checks passed. The bounded live result is recorded separately.

The initial sensor package 02b9c0d stopped after four samples when a ten-second battery cache conflicted with the five-second IPC freshness rule. The fix in a673b82 preserves the source timestamp and refreshes within two seconds. Full verification passed 962/962 tests and 27 packaging checks. The portable package Nexalyt-HardwareMonitor-Verified-20261122 verified all fourteen digests. In the approved Windows and RTX-only Live run, Hardware Monitor displayed firmware zone _TZ.TZ01 (67.1 C in the receipt), 16.614 V, 90090 mWh design, 70501 mWh full, and 21.74 percent estimated battery wear. The capacity values matched the separate Windows WinRT BatteryReport probe. RTX 4060 memory temperature and fan RPM were unavailable through the current NVML driver on this laptop. After 58 samples Pause/Close left no worker pending, with UI and standard worker exit code 0. Sampled peak combined UI and worker memory was 147.7 MiB private bytes and 266.9 MiB summed working sets, with optional Intel UHD, CPU and DDR5 helpers off. Standalone PCH and board voltages/temperatures/fans, CPU/GPU voltage, and RTX hotspot retain unavailable states pending attributable supported sources. These results do not establish full sensor coverage, advanced-session overhead, endurance or release qualification.

Hardware Monitor adds bounded per-disk Windows PDH rates and a startup Windows MSFT_Disk health/capacity list, excluding those new entries from recording. On the local standard token Windows reported disks 0, 1 and 2; the Storage Reliability Counter provider denied access on all three. The existing device-identified Windows-volume NVMe SMART capture remains separate. The owner also authorized the signed System32 NVIDIA field 82 and Intel GPU-only temperature sensor APIs; both remain within the existing owned worker bounds. CPU voltage, physical DIMM slot identity, and OEM-specific board, PCH and fan channels still need independently verifiable sources. Qualification gates remain open pending applicable evidence.

The bounded Live run of 2bdc326 confirmed separate PDH read/write rates for all three disks, completed 58 samples and Pause/Close, and standard worker and UI both exited 0. Optional Intel UHD still returned IntelTelemetryUnsupported for temperature and the RTX field fallback still returned no supported value. The final receipt showed Intel UHD cleanup in progress at Pause; no matching process remained after Close. Sampled peaks were 182.3 MiB combined private bytes and 326.0 MiB summed working sets with CPU/DDR5 helpers off. The live run exposed a multi-row COM property access failure. Using SWbemPropertySet.Item fixed it and the compiled reader under the standard token returned all three health/capacity records. The managed wire test covers these optional rows and their exclusion from recording. The corrected EXE has not had a separate full hardware run. No real sleep/wake, eight-hour run, or supported-Windows validation was performed.

Hardware Monitor co-locates uniquely matching GPU display labels while leaving source aliases and statistics independent. Per-device disk groups combine PDH I/O, model and Windows health/capacity, with mapped SMART and volume rows placed on the Windows disk when its number is reported. The board group contains separately named PCH and ACPI readings. Battery and AC share one group. Release was built for owner visual review; full regression was deferred by owner request.

Hardware Monitor now hides SD/MMC and identified card readers. Other enumerated NVMe disks can supply the same eight SMART fields as the Windows NVMe through the existing read-only device-scoped log query, validated against their own disk number and descriptor model. The enumeration is bounded by the existing eight-disk inventory and a 750 ms supplemental admission budget within the existing worker deadline. Secondary SMART stays outside recording. Release and 57 targeted tests passed. PCH, VRAM and hotspot retain their existing evidence status; public CapFrameX source showed GPU model-specific NVAPI thermal channels that require a separate reviewed backend and cross-source identity qualification.

The approved one-shot standard-token worker run of d021eba verified both NVMe devices on the Acer host. KIOXIA EXCERIA PLUS G3 (disk 1) returned 46.85 C, 100 percent spare, 5 percent spare threshold, 2 percent rated endurance used, 0 critical warning bits, 5854 hours, 97 unsafe shutdowns and 0 media errors. WD PC SN810 (disk 0) retained its own complete eight readings. Disk 2 was identified as PCIE Card Reader and was not sent an NVMe request. Worker exited 0; cleanup confirmed. Runtime receipt: Nexalyt-PrivateLab/Nexalyt-HardwareMonitor-MultiNvme-20261122/nvme-evidence.json. Hardware Monitor presentation was not driven by Computer Use and no full regression was run in this iteration, as requested.

Hardware Monitor keeps recognized SD/MMC and card readers visible as separate storage devices. Each card uses its Windows disk number within the session, including when models are identical. Published per-disk I/O and inventory remain capped at eight disks and NVMe SMART requires a separately verified NVMe identity. Release build and five targeted single-/multi-disk, transport and identity tests passed. No interactive automation or new hardware run.

Hardware Monitor can now fall back to the standard whole-kelvin Windows thermal-zone counter when high precision is not available. No PCH attribution is inferred. Local Acer WMI class metadata exposed GetGamingSysInfo and GetGamingFanSpeed, both marked read/write with undocumented selector/result semantics; neither method was invoked. The installed NVIDIA System32 nvapi64.dll signature was valid; the proposed thermal-channel probe requires separate scoped execution consent. Release build and three targeted tests passed.

On November 22 a single approved standard-token probe used the validly signed System32 nvapi64.dll (SHA-256 24B2BD04AD44855A92F541B42970EEB345ECB9BB9A542C8201FAA3E165A0403A). It enumerated one NVIDIA GeForce RTX 4060 Laptop GPU, PCI 28E010DE/subsystem 170F1025/revision A1. Three samples at 13:14:08–13:14:11 Asia/Saigon reported 42 C GPU core through public NVAPI, 49.40625/49.65625/49.78125 C hotspot and 62 C memory junction each time through the fixed RTX 40 thermal channels described in CapFrameX's public source. All three calls and NVAPI shutdown returned 0, and the probe exited 0. The inspected script is retained in Nexalyt-PrivateLab/NVIDIA-Thermal-2eae1a046b69404da688751b599781f7/probe.ps1. This verifies the source on the current driver only. The application has not yet registered or run the new NVAPI backend.

For application integration, restrict the optional fallback to the reviewed GPU and DLL digest, verify a unique OS adapter identity against the existing physical-adapter inventory, and give NVAPI its own source tag for hotspot and memory junction. Keep NVML available if the fallback is ineligible or fails; run inside the existing GPU opt-in worker cadence and deadline with no new polling or driver. Requalify the fallback on driver changes.

The upstream Linux Acer WMI driver includes PHN16-71 in the Predator v4 family. Its hardware-monitor mapping identifies CPU, GPU and External Temperature 2, plus CPU/GPU fans. It does not identify External Temperature 2 as PCH. The Windows OEM method still needs protocol/instance validation before any invocation. The functional ACPI zone remains listed under its firmware name.

Hardware Monitor now publishes RTX hotspot and VRAM junction through the existing NVIDIA worker cadence. The optional path checks the signed driver's previously verified System32 DLL digest, retains a read lease, and requires one GPU from each library and matching PCI device, subsystem, bus and slot before admitting the RTX 4060 Laptop board. A failed or ineligible path leaves the existing NVML readings active. No driver, elevation, dependency or separate polling was added.

The revised worker returned three RTX hotspot values of 51.3125, 51.71875 and 52.0625 C and three VRAM junction values of 64 C through the ordinary collector IPC with the same NVML alias. It exited 0 without force. Evidence: Nexalyt-PrivateLab/Nexalyt-Thermals-Integrated-dfa7a4c5cbfc4133be81047c5fa1884c/thermal-evidence.json. The initial controller failed reading the startup response before requesting any sample, and its worker exited 21 without force. The successful trial exposed NVML core temperature returning invalid zero in all three frames. The final source falls back to the public NVAPI GPU-target core reading when NVML lacks a valid value. The public source previously read 42 C on this machine; the final fallback wiring passed managed checks and was not part of the three IPC samples. Release built without warnings or errors and 65 targeted GPU, ABI and recording tests passed. No interactive UI or endurance measurement was performed.

The scoped Acer/RTX evaluation on November 22 matched AcerGamingFunction class GUID 7A4DDFE7-5B5D-40B4-8595-4408E0CC7F56 and method ID 5 to the public Predator v4 protocol. The ordinary Windows account received AccessDenied when enumerating the active instance; no GetGamingSysInfo selector was submitted. PCH attribution, board external temperature and both Acer chassis fan readings remain open. On the verified RTX 4060 Laptop the NVIDIA rail read returned 665000 microvolts three times and public NVAPI tachometer returned NVAPI_NOT_SUPPORTED (-104) three times. The zero output from the failed tachometer calls is discarded. Both trial processes exited without being forced. Receipt: Nexalyt-PrivateLab/Acer-RTX-ReadOnly-cceeeb81776144778ee265aa5863fb81/result.json.

Hardware Monitor now projects the verified NVIDIA core rail at three decimals through the existing PCI- and DLL-gated worker, with the original sampling cadence and resource limits. Release build, 65 targeted tests and the tooling boundary checks passed. The direct native measurement is separate evidence from the packed desktop UI, which was not re-opened in this turn. Intel UHD temperature, firmware-slot mapping for SPD endpoints, and non-NVMe SMART qualification remain open. The local disk snapshot enumerates two NVMe devices and a card reader, with no identified SATA/HDD device to qualify.

The owner authorized controlled elevation for the Acer PHN16-71 diagnostic. The launcher kept the normal user token and ran a short, separate elevated reader through Windows UAC. It verified the same user SID, the OEM class GUID and method ID, and one active instance; the reader sent results through a user-only pipe. No sensor value was accepted. The first controller rejected the result envelope; the local class declares a Boolean ReturnType. The second controller could not extract a typed result from the Invoke-CimMethod projection. The direct typed local CIM invocation ended with Invalid parameter. All helpers returned exit 1 without forced termination. No firmware setter or Windows setting was invoked. Acer temperature/fans remain unavailable; PCH attribution remains unproven. The next investigation needs a verifiable Windows method invocation and response contract for the installed provider. Elevation alone did not qualify this sensor source.

A corrected elevated read-only Acer trial succeeded using Windows System.Management: build the input object from GetMethodParameters, set only gmInput, and read the provider-declared UInt64 gmOutput. The helper process closed with exit 0. Capability mask 551 (0x0227) enabled the three approved reads. The snapshot measured External Temperature 2 at 53 C, the CPU fan at 1729 RPM and the GPU fan at 1774 RPM. The Acer WMI GPU fan belongs to the laptop cooling system. No PCH attribution was established. The standard-user UI remains unchanged. A production sensor source still needs a trusted, purpose-built elevated helper, fixed selectors, authenticated bounded IPC, cancellation and separate Live validation. No background helper was installed or registered. Receipt: artifacts/acer-wmi-readonly-20261122/verified-result.json.

Hardware Monitor adds an explicit Acer PHN16-71 snapshot action in the Bo mạch chủ group. Only the verified Windows PowerShell digest can launch. The fixed in-assembly WMI query runs once under UAC with a 12-second measurement deadline, the same user SID, and a bounded peer-verified local pipe. No background polling or writes are enabled. The three results retain the measurement time and firmware capability state. External Temperature 2 remains separately named from the outstanding PCH row. Release and 29 targeted tests passed. The ordinary monitoring profile does not launch this helper.

The Acer PHN16-71 PCI inventory identified HM770 eSPI controller 8086:7A0C at 00:1F.0. The Acer SSDT (SHA-256 FFA5D007076B7F0B07ACC6C70FED178B35D0D4B4D1915CE9F3A74BB1B0A8C35E) names TPCH as Intel PCH FIVR Participant and gives it no _TMP. SEN2 through SEN5 are explicitly located near DDR, Type-C/keyboard skin, GPU power and GPU FBVDD power. Preserve the independent Acer External Temperature 2 and TZ01 names.

The owner-approved privileged PCH snapshot used existing running PawnIO 2.2.0 from the validated DriverStore path, valid driver/catalog signatures, and the official signed IntelPCHThermal module from PawnIO.Modules 0.2.12 (SHA-256 478500AE78AEBEF3AE7A0B5FE4848D2D5737E8F7C5D51200C284A61C21D7865D). The helper confirmed the exact device identity and modern PWRM route, then returned three raw 0x00000239 registers in 2241 ms. With valid bit 9 set and the low nine-bit signed Celsius field, each sample decodes to 57 C. Module handle close and helper exit returned 0. This was one read-only qualification, with no driver install or app activation. Continuous and other-chipset support remain unqualified. Receipt: Nexalyt-PrivateLab/PCH-HM770-ReadOnly-20261122-01/runtime-result.json. The published module is LGPL-2.1-or-later; production use needs a separate activation decision and distribution review. REA was unnecessary for this evidence since Intel documentation, tagged module source and the device-identified read were available.

Hardware Monitor exposes the qualified HM770 DTS in the existing one-click Acer snapshot via “Đọc cảm biến Acer và PCH”. The UI stays at standard rights. A single explicit UAC helper retains its original deadline and verifies the exact reviewed module, helper DLL, current driver/catalog/library hashes, and Acer PCI identity before reading. If the optional local pair is missing or trust fails, PCH reports the reason and the verified Acer readings remain available. Test fixtures distinguish decoded DTS, invalid bits and independent Acer temperature. The generic package still has 14 files. The local owner build adds the two separately pinned PCH files in a sibling directory. No installer, public redistribution or background PCH polling is qualified.

## Phase 01 local Release optimization and default sensor startup

The bounded, quiet Standard/Software comparison used the common 20–34 second active window (eight resource points per build). Peak aggregate working set was 237.08 → 224.73 MiB, peak aggregate private memory was 118.48 → 116.83 MiB, and interval-average effective CPU was 0.639% → 0.194%. Shared pages may be counted in more than one working set. This is one short comparison, with a separate target of 200 MiB and no endurance or gaming-overhead inference. Source receipts are quiet-standard-performance.json in the HM770-20261122-02 and Phase01-Final-20261122 package folders. Release at f122f0d passed 974 tests and 27 packaging regressions. Computer Use observed real Overview values, then the operator stopped the interaction before Recording/History/Pause-Resume could be exercised.

The local product launch without arguments now automatically requests the existing opt-in advanced sensors on supported hardware. Acer/PCH uses a single verified snapshot after the CPU and DDR5 startup prompts complete. Hardware Monitor no longer presents an Acer read button. A denied or failed elevation leaves the Standard collector active, and the Acer read is not re-requested on each sample or Pause/Resume. Its separate chip and chassis values retain their capture timestamp. This change uses the existing guarded helper and pinned local companion pair. It does not add register access or enable disk recording. Runtime and commercial qualification remain separate.

The first no-argument smoke of 371928d reached real Standard samples, then the existing CPU guard stopped Live during the initial interaction. Advanced Details recorded effective CPU of 2.015%, 2.674%, and 2.215% for three consecutive intervals, and the Standard worker was retired with cleanup pending false. The run did not reach a verified automatic Acer/PCH publication. The budget was unchanged. UI process exit was not confirmed by the controller deadline. No forced UI stop was used. Release build, 136 feature/lifecycle tests, and 14 package file plus two local PCH companion hashes verified. The staged Advanced Live package is a local development release and needs a quiet startup retest before claiming full runtime acceptance.

84feb27 staggers optional work after Standard Live publishes data. Process metrics, UHD, Intel CPU, DDR5 and the one-off Acer/PCH snapshot enter in that order. Shutdown still checks worker retirement, but a confirmed clean drain with a retained nonzero collector exit can no longer block the terminal window close. Resume restarts the freshness timer. Finite tests and the original safety thresholds retain the previous behavior.

The exact Release package opened in default Advanced Live twice on the Acer laptop and ran for 88 and 131 seconds. In the first run, normal Close completed in 1.18 seconds with exit 0 and no remaining collector or CPU/DDR5 helper. The second run verified changing values on Overview and Hardware Monitor, mouse scrolling, RAM recording (eight samples), History Replay (8/8), Live continuing after recording stopped, Pause retiring both collectors and both helpers, and Resume bringing the readers back. It ended with exit 0 and no identified collector or helper remaining. Both runs displayed real Intel DTS/RAPL and two DDR5 SPD temperatures. The first run also displayed NVIDIA and WD NVMe health data. Acer/PCH automatic dashboard publication was not verified during these two runs. These observations are short functional checks on one laptop.

In the integrated run, the UI and two collector hosts reached 339.55 MiB aggregate working set and 191.27 MiB private memory at the same sample (UI 191.92 MiB working set, workers 147.63 MiB combined), and averaged 0.303% effective CPU over the stable process interval from 65 to 77 seconds. The standard token could enumerate the elevated helpers but could not obtain their resource values, so these sums exclude them and the one-off OEM snapshot. Working set can double-count shared pages. This does not meet the 200 MiB working-set target and is separate from the earlier like-for-like Standard/Software comparison. Overall Advanced memory, allocation, dGPU wake, sleep/wake, endurance, compatibility M03, storage HR12 and independent commercial G03 remain open. Phase 01 remains Conditional Complete. Phase 02 remains unopened.

Release built with zero warnings or errors. 974 tests, lint, repository and source-manifest preflight, 42 boundary rejection cases, eight lifecycle receipt checks and 27 packaging regressions passed. The package and two runtime receipts are under artifacts/Nexalyt-Phase01-Closure-20261122. The private launch folder has 14 hashed artifacts plus the two pinned laptop-specific PCH companions; the app EXE SHA-256 is 56191DCD4EB3F6DA4BB4906989DABB0C6F5CAE1A64C80DE013B875066DFE4472. Advanced CPU/DDR5 still depend on the previously provisioned local signed-driver environment and individual UAC consent. Standard Live remains available when those sources are unavailable. The private deployment is for local use, with no public release claim.

### Product Live startup follow-up

17136b2 removes the fixed ten-second idle sampling wait from ordinary product Live. The first resource check, visible/ready and power fences still precede the first collector read, and ongoing CPU/private-memory thresholds and two-second guard checks remain in force. Finite Lab and evidence runs still take the original six baseline points over ten seconds. Numeric counter display text is formatted on demand, and Intel UHD samples refresh only the selected, mapped Intel card's affected fields. The acquisition profiles and field values are unchanged.

Two quiet, default Advanced Release sessions used the same laptop, process sampling and package checks without Computer Use during the measurements. The first collector was detected at 11.41 s on 84feb27 and 3.69 s on 17136b2, a 7.72 s difference at roughly 0.5 s sampling resolution. This is a process detection milestone, not the first value paint. The second collector appeared at 22.31 s and 14.06 s respectively. The second reader needs an active mapped adapter and actual Standard samples. Both windows closed normally with exit 0 and no tracked collector or Intel CPU/DDR5 helper remaining.

The common interval follows the second collector's appearance by 20–38 seconds and requires both auxiliary helper names present (nine samples per build). UI plus two verified collector processes averaged 0.300% → 0.174% normalized CPU. Peak aggregate working set was 324.09 → 330.83 MiB and peak private bytes were 181.88 → 182.50 MiB. At the latter working-set peak, the UI accounted for 183.79 MiB, the Standard collector 90.47 MiB and the Intel UHD collector 56.57 MiB. The workers were within 1 MiB of their earlier contributions at the earlier peak. Paired figures exclude the elevated CPU/DDR5 helpers and the one-off OEM snapshot. One later name-based spot check put the two elevated helpers together at about 14.7 MiB working set and 11.2 MiB private bytes. Working-set sums can count shared pages twice. No RAM improvement or whole-mode allocation, dGPU wake, sleep/wake or endurance conclusion follows from this pair. The 200 MiB target and all existing Phase 01 conditions remain open.

Release built with zero warnings or errors. All 977 automated tests, lint, 42 boundary rejection cases, eight lifecycle receipt checks and 27 packaging regressions passed. The Release package records 14 verified file hashes in artifacts/Nexalyt-Live-Startup-20261122/package-review.json and the local copy retains the two pinned PCH companions. Runtime receipts are quiet-startup-recheck-before.json in the Closure artifact directory and quiet-startup-recheck-after.json in the new package directory. Phase 01 remains Conditional Complete.

### Retained history memory follow-up

f5d1efa removes the duplicate serialized source buffer from retained history frames. Admission still charges the exact canonical JSON length, preserves all original frame/quota bounds and retains privacy-projected measurements. On duplicate detection the exact source payload is compared only after core observations match. Recording writes the same source shape directly, with no changed on-disk schema or activation policy.

The supplied-data comparison loaded the previous and current packaged assemblies in separate processes. For 300 retained frames with 96 counters each, managed heap delta after a test-harness GC was 11,000,224 → 7,449,968 bytes and allocated bytes were 27,074,256 → 15,770,208. Both builds charged exactly 3,822,528 bytes for the samples. The checked recording frame bytes matched SHA-256 across both builds. These are history measurements, not whole-app savings. Fixture report: artifacts/Nexalyt-History-Memory-20261122/history-heap-compare.json.

A process-only UI GC tuning comparison on the old Release kept the same default Advanced profiles. DOTNET_GCConserveMemory 0 → 6 yielded mean UI working set 164.46 → 165.42 MiB and mean private bytes 91.07 → 91.57 MiB in the short matched window. No production runtime tuning was adopted. Comparing the old default GC run with the new default GC Release in a common nine-point post-start window, UI and two collectors peaked at 319.09 → 317.62 MiB working set and 181.14 → 177.14 MiB private bytes. Normalized average CPU was 0.586% → 0.543%. Elevated helpers and the one-off OEM reader are outside these sums. These short readings show no established whole-app improvement, and the 200 MiB working-set target remains open.

The verified private package has 14 Release artifacts plus the unchanged two local PCH companions. The no-argument Advanced Live smoke ran about 70 seconds with normal exit 0 and no observed owned collectors or CPU/DDR5 helpers after close. The evidence is live-history-memory.json under artifacts/Nexalyt-History-Memory-20261122. Release build was warning-free. All 977 regression tests, lint, boundary/lifecycle tooling and 27 packaging regressions passed. Phase 01 remains Conditional Complete, with endurance, compatibility and release gates unchanged.

## Phase 01 frozen handoff — 2026-11-22

The owner directed closing Phase 01 and proceeding once the foundation passed final review. Freeze development at the annotated local tag phase01-conditional-complete-v0.1.0-rc.4. The reviewed executable is the unsigned local x64 0.1.0-rc.4 package built from f5d1efa3c5f5505735512c4cdd74c360e014c67f. The handoff commit changes only documentation after the packaged source. Both the review copy and deployed copy matched all 14 recorded sizes and SHA-256 digests. The executable SHA-256 is C4F8463F4DFDD38B306252CBCC8823A8AD890ADEAE588E1B7CDF947A36E7892A. Package manifest and trial receipts are under artifacts/Nexalyt-History-Memory-20261122.

On the exact local Release, default Advanced Live published real Overview and Hardware Monitor readings. RAM recording captured 8 samples, Stop left Live active, and History Replay opened all 8. Hardware Monitor listed Intel UHD, RTX 4060, WD SN810 and KIOXIA separately. One board snapshot showed PCH 61 °C and separate Acer fan readings. The NVIDIA card reported 0.2 / 8 GiB in a separate short readback. Pause stopped the workers and helpers, Resume restored Live, and both bounded checks exited normally with zero tracked collectors or Intel CPU/DDR5 helpers remaining. These results are specific to this Acer laptop and its already provisioned helpers.

Release built without warnings or errors. The packaged source passed 977 regression tests, lint, 42 native-boundary rejection checks, eight lifecycle receipt checks and 27 packaging checks. The RC stays local and unsigned, with disk recording unavailable in its default deployment. Stable CPU/RAM overhead during games, the 200 MiB working-set target, endurance, real sleep/wake, dGPU wake, broader source accuracy, DPI/accessibility, M03, HR12 and G03 remain open. Treat these as later qualification or release obligations. Keep the Phase 01 branch and tag frozen. Any required corrections go forward on an active branch and preserve the baseline.

Phase 02 starts on feature/phase-02-gaming-lab with offline PresentMon trace import and reproducible frame metrics under R09. No Phase 02 code is included at this handoff. Real capture, ETW, benchmarking and public distribution require their own scope and evidence. See docs/ROADMAP.md for the sequence and exit criteria.

### Gaming Lab portable Preview — 2026-11-22

0.2.0-preview.1 is built from 60990ea on feature/phase-02-gaming-lab. The Phase 01 tag and branch remain frozen. The portable x64 package has 17 reviewed artifacts, including the official Intel-signed PresentMon 2.6.0 standalone console (SHA-256 B2A706BC6AD475749E3B7E3409263AA1E6906D45BDCF993F6DBC0F660188F1AF), its MIT license and third-party notices. Source consulted: https://github.com/GameTechDev/PresentMon/tree/v2.6.0 and the public v2.6.0 Gold data. CapFrameX code was not reused. Package manifest and exact UI close receipt: artifacts/Nexalyt-GamingLab-20261122-02.

Gaming Lab imports local v2 CSV read-only, separates processes and swap chains, and keeps four sessions in RAM. Application intervals drive average FPS, p99 and 1% low (at least 1,000 intervals). It counts suspicious spikes, generated and non-displayed rows separately. Missing loss counters remain unknown. Comparison keeps the original stream and flags inadequate data. The live adapter uses a user-selected PID and process start time, a unique owned ETW session, bounded stdout and a 120-second/120,000-row cap. System CPU/RAM and unambiguous NVIDIA utilization summaries reuse existing Sensor Engine history; there is no extra hardware sampler or persistent capture.

The verified Intel console re-decoded the public Gold ETL to 357 rows and exit 0. Independent calculations matched the Release parser on three returned datasets. On the exact final EXE, importing PresentBench rendered 257 eligible intervals, 88.88 FPS and 12.09 ms p99. 1% low was correctly unavailable; the trace was too short. Two imports of the same trace showed 0 FPS and 0 ms p99 difference. The final UI trial lasted 105 seconds, exited 0 and left no observed sensor or PresentMon workers. An earlier file-dialog automation trial missed the controller exit deadline; the operator-facing dialog was subsequently closed and the final inline path workflow closed normally.

The machine's ordinary account received ETW ERROR_ACCESS_DENIED (console exit 6, zero rows) in the scoped desktop-compositor capability probe. The owner chose an already-authorized ETW account or machine for positive game capture. No UAC helper, group membership or Windows settings were changed. Positive Start/Stop, actual game accuracy, concurrent hardware correlation, ETW drop coverage and gaming overhead remain unqualified. Phase 02 is in development.

The full regression found a close-during-read race. d119d5b ensures terminal shutdown clears volatile history even if another drain requested preservation. The final portable package is artifacts/Nexalyt-GamingLab-20261122-03. The import/compare UI observation above refers to 60990ea; the subsequent implementation difference is the shutdown fix.

Final validation for the package from 324674b passed 983/983 Release tests with zero skipped. All 17 deployed hashes matched. The final EXE started its Standard sensor worker, closed normally with exit 0 and left zero workers. Gaming capture on an ETW-authorized account remains unverified.

### Gaming Lab analysis and diagnosis — 2026-11-23

The integrated 0.2.0-preview.2 adds Benchmark & Analysis and Diagnosis & AI Assistant. Capture is still explicit and bounded to 30, 60 or 120 seconds and 120,000 rows. Session analysis adds p50/p95, a frame inspector, paired 1% low comparison and up to 20 stutter positions. Local diagnosis distinguishes loss and inadequate evidence, and treats nearby load observations as hypotheses. Live capture can project the existing rolling history on the shared performance clock and retain bounded Process Monitor samples, Intel package readings when already active, and a capture end or power-transition notice. No new hardware collector, elevated benchmark helper, Windows event-log reader or session disk persistence is enabled. GPU context only uses an unambiguous NVIDIA source. Imported traces have no synchronized system samples.

The optional Gemini request sends aggregate metrics and the explicit question plus at most one previous turn to Google's fixed endpoint after Send. The key remains in the open application and is not stored. A live API response with a real key has not been tested.

The Release WPF smoke check imported the public Intel Gold trace and showed the selected dwm.exe stream (196 eligible intervals, 40.94 FPS, 285.91 ms p99 and five stutter candidates). Both tabs rendered on the desktop and the window closed. That check used the ordinary non-product Release EXE. Real game Start/Stop, in-game overhead, concurrent sensor correlation, ETW loss reporting and worker cleanup remain to be verified on a Windows account or machine already authorized for ETW. The capture permission, HR12, M03 and commercial gates are unchanged.

### Gaming Lab Benchmark & Analysis reference layout — 2026-11-23

The Release UI at `artifacts/gaming-lab-tab1-release-20261123` uses the owner's 1672 × 941 reference. The existing Gaming Lab pipeline feeds the four KPI cards, FPS/frametime chart, histogram, stutter list, bounded hardware and process projections, session comparison and data quality. F9 is wired to the existing Start/Stop actions while the benchmark tab is selected and Nexalyt has focus. The rendering caches chart geometry between data, view and size changes. No new capture or hardware source was introduced. The installed PresentMon binary in the review folder matches the existing SHA-256 pin. The exact Gemini request implementation was compared against HEAD before updating the enclosing source pin for local sensor display fields.

The Release EXE showed 196 eligible intervals, 40.94 FPS and 285.91 ms p99 for the first Intel Gold trace. Importing the second trace produced 21.48 FPS and a -19.46 FPS comparison. FPS mode, the histogram and no-scroll canvas were observed at logical capture sizes 1512 × 880, 1270 × 762 and maximized 1536 × 919. The host could not capture a 1672 × 941 logical window at its current desktop scaling. Other DPI settings and live ETW game capture with correlated hardware remain unverified. Imported traces expose unavailable fields explicitly. Release built cleanly, lint and 27 packaging checks passed, and all 984 regression tests passed from an isolated output directory using restored packages. The standard verification script stopped at user NuGet configuration access.

### Gaming Lab session controls and capture duration — 2026-11-23

The Release UI in `artifacts/gaming-lab-session-release-20261123` places benchmark management beside the target picker and shows the game GPU slot at the right. It imports from the Windows file picker, chooses the stream with the most eligible frames by default, prefers a matching application for session comparison, and exposes alternate streams only when needed. The EXE imported two Intel Gold traces, displayed the comparison, applied a 215-second custom duration and showed the no-scroll layout at 1512 × 880 and 1270 × 762.

The capture backend accepts 10–300 seconds and keeps the 120,000-row and four-session bounds. Reaching the row limit signals Stop and drains stdout without retaining or parsing additional rows. Forced or unconfirmed cleanup is not a successful capture. The capture command remains scoped to the selected PID and owned session. Live five-minute completion, manual Stop and overhead still require a Windows environment authorized for game capture.

The owner authorized work on HR12. The existing private handle-based archive currently accepts the hardware-history contract only. Gaming Lab still needs a typed, versioned frame archive through the owned storage worker, quota and corrupt/incomplete recovery behavior, and Windows containment verification before durable storage can be enabled. The UI states that benchmark sessions remain in RAM. A Release build and 990 regressions passed during the iteration.

### Gaming Lab long-session streaming and optional permission relay — 2026-11-23

The Release UI lists up to 500 CSV files from an explicitly selected local directory, opens an individual CSV on request and shows both actual file names during comparison. The default chooser attempts C:\Users\<user>\Documents\Nexalyt\Benchmarks and falls back to Documents with a status if creation fails. The current test host returned a path error when creating that folder. Release UI evidence shows seven CSVs, two imported Intel Gold sessions with -19.46 FPS difference and the 60-minute selection. No benchmark session content is written. Durable benchmark storage/HR12 remains open.

Capture accepts 10–3600 seconds through the fixed PresentMon v2 transport. There is no frame-count stop. The parser reuses a line buffer. Every eligible application frame contributes to count and compensated mean; each stream uses exact values up to 4096 intervals and fixed logarithmic count/sum buckets after that for p50/p95/p99 and the mean of the slowest ceil(1%) frames. Approximate values and comparisons are marked. The chart coalesces adjacent time buckets to at most 512, with interval statistics and up to 20 largest valid stutter candidates at their actual times. The existing sensor sample stream is projected once per second during capture, independent of eviction from the short Overview buffer. No extra hardware polling. The streaming reader test processed 160,001 input rows and a separate accumulator test covered 7,200,000 intervals over a virtual hour at 2000 FPS. The full regression passed 993 tests.

The owner approved one optional rights-only relay after an ETW denial and an explicit user action. The native x64 relay is built with MSVC 14.51.36231 and Windows SDK 10.0.26100.0 using /MT /guard:cf /Brepro and Windows system libraries only. The standard UI pins the relay and official console binaries, verifies installed ACLs and authenticates the launched pipe peer. The relay verifies the parent/target process identities, the installed paths and held directory/binary permissions, and the official console digest. It only invokes the fixed capture and owned-session stop commands; no disk trace, service or group modification. The UI reports a canceled UAC prompt and refuses to continue if cleanup is unconfirmed. Build and rejection of invalid arguments/unprotected paths were verified without elevation. The relay was not installed or invoked with UAC on this laptop. Actual game capture, stop through UAC, CPU/RAM overhead, event loss and 30–60-minute real sessions remain unqualified. Phase 02 stays open.

The local product bundle is at artifacts/Nexalyt-GamingLab-Long-20261123 with embedded collector artifact hashes and SHA256SUMS.txt. The observed inactive Release UI build is at artifacts/gaming-lab-long-release-20261123. The product bundle was not executed.

### Gaming Lab installed UAC capture and manual Stop — 2026-11-26

The normal-token Release ran from Program Files\Nexalyt after checking the installed package. The product path now accepts the Windows TrustedInstaller principal for this installation, and capture no longer requests a broad process handle just to verify the game identity. The first normal-token Start for Honkai Impact 3 was denied by ETW. The user separately confirmed UAC for the fixed PresentMon relay. The first relay attempt stopped early and left its uniquely named ETW session active. The operator confirmed that session from an elevated read-only query and recovered that exact session before retesting.

The fixed relay keeps periodic ETW status messages out of CSV stdout, asks only its owned PresentMon process to shut down, and verifies that its exact ETW session is absent before returning success. Forced shutdown cannot return success. In the second attempt, manual Stop after about 3 min 15 s completed and the owned relay and PresentMon PIDs were gone in three post-stop samples. No game process was terminated. The capture yielded 11,745 valid frame intervals in the Honkai lobby, 60.16 mean FPS, ~36.86 FPS 1% low, ~16.63 ms p50, ~18.63 ms p95, ~20.37 ms p99, and three candidate spikes. The UI showed insufficient counters to quantify ETW event loss. No trace was written, and results stayed in app memory.

Across 97 samples spanning 193.2 s with all four Nexalyt processes present, UI + hardware collector + relay + PresentMon averaged 0.071% of the 20-logical-processor capacity, 131.91 MiB private (136.38 peak), and 269.11 MiB summed working set (272.57 peak, may count shared pages more than once). Relay + PresentMon alone averaged 0.002% CPU, 7.54 MiB private, and 19.30 MiB summed working set. This was one lobby run in software-rendered standard-sensor mode. It does not qualify matched-scene FPS overhead, a full combat run, high-FPS or 30–60-minute hardware captures, other hosts, HR12, or Phase 02 acceptance. Evidence: artifacts/gaming-lab-installed-trust-20261126/honkai-resource-summary.json and Nexalyt-Honkai-GamingLab.jpg.

### Gaming Lab combat accuracy and Stop-time ETW audit — 2026-11-26

The live Honkai combat session retained 13,771 eligible intervals, 58.71 average FPS, ~14.13 FPS 1% Low, ~23.14 ms p99, and 13 candidates. The original individual frame sequence was not stored. All 13 candidate values were still available in Diagnosis. Twelve were between 7.2 and 16.5 seconds, and one was at 104.7 seconds. The candidates contributed 6,112.08 ms of the approximately 9,766 ms total of the 138 slowest intervals. The three largest (3,248.32, 989.90 and 575.53 ms) contributed 4,813.75 ms. P99 is the nearest-rank value at rank 13,634, while 1% Low is the reciprocal of the mean time of the 138 slowest intervals. Only the partly selected cutoff bucket can bias the tail mean. In this capture that bucket is [23, 23.25) ms, implying absolute mean-time error at most 0.25 ms and an exact 1% Low consistent with roughly 14.08–14.14 FPS including display rounding. The count and sizes of saved candidates do not depend on the quantile histogram. A synthetic combat-sized input checked the partial-bucket error against exact sorting. It was not a replay of raw combat data.

All 13 candidates had nearby session CPU/RAM samples. System CPU was 2.0–3.4% and RAM 42.1–43.4%. GPU and temperatures were unavailable at these times. The separate two-second host sampler permits approximate per-spike alignment for BH3 CPU and resident memory, with no per-thread or causal attribution. Diagnosis now explicitly identifies missing telemetry and shows the nearest existing in-app process sample within two seconds when available. The full row-level audit is at artifacts/gaming-lab-combat-audit-20261126/honkai-combat-spike-audit.json.

The signed PresentMon binary is unchanged. The optional relay reads its own Windows ETW session immediately before manually requesting Stop and returns the event and real-time buffer loss counters via the separate status channel only on clean shutdown. PresentMon's positive final loss warnings remain authoritative even if greater than the pre-Stop sample. Internal PresentMon overflow remains N/A without an explicit count. Windows reported zero in all 17 independent Events Lost samples of the previous combat run, with the final sample about 11 seconds before Stop. On the updated installed Release, a short Honkai run yielded 2,842 valid intervals, 60.36 FPS, 47.25 FPS 1% Low and 19.64 ms p99. Manual Stop presented the directly measured 0 events and 0 real-time buffers lost before Stop, and neither owned PID nor the exact counter instance remained afterward.

Two 24-second samples in one stationary scene on the updated build yielded 0.022% to 0.039% total CPU capacity, 123.29 to 138.16 MiB private memory and 240.78 to 274.79 MiB summed working set for the Nexalyt stack. Relay + PresentMon directly averaged 0.003% CPU and 7.39 MiB private. No independent baseline FPS or frametime was sampled with capture off, so these are resource costs and do not quantify capture's effect on FPS. Build Release, 18 focused tests and 27 packaging checks passed. Phase 02 remains open.

### Gaming Lab range analysis and shared sensor context — 2026-11-26

The previous Honkai run used the explicitly launched standard/software-render profile with the optional NVIDIA and Intel sensor helpers off. The previous Gaming Lab projection also selected NVML exclusively and ignored available CPU/GPU clock values. The updated projection reads the existing accepted Sensor Engine frame, chooses one consistent adapter (NVML, or a unique Windows discrete/single adapter with DXCore/PDH), and leaves GPU attribution to the game unavailable. Existing optional CPU measurements retain separate reported and effective clocks. Existing Intel iGPU sensor readings are used only with matching adapter identity and monotonic timestamps within 1.5 seconds. No new collector or polling was added.

The user can open Analysis from the chart and enter start/end seconds, then return to the full session. The same scope feeds KPIs, frame timeline, applicable histogram, hardware, process context, local diagnosis and the optional Gemini request. The original session remains in RAM. A shared maximum of 131,072 retained frame timestamps per capture supports frame-level range analysis while available. Beyond that, the user can select a range using complete time buckets for FPS, count and stutter totals, with unretained percentile and histogram detail indicated as unavailable. Frame capture and full-session metrics do not depend on that retention budget. Changing scope clears prior Gemini context and cancels a pending answer.

Release UI verification used the existing Intel Gold CSV. The full stream showed 196 intervals, 40.94 FPS and five stutter candidates. Selecting 0–2 seconds showed 67 intervals, 33.75 FPS and three candidates in Gaming Lab and Diagnosis. Resetting the selection restored the full-session diagnosis. A sensor-projection regression verifies the unique Windows discrete adapter and rejects ambiguous NVML. Release and 19 focused tests passed. The candidate package and SHA-256 manifest are in artifacts/gaming-lab-analysis-20261126. The installed machine-wide build was not replaced for this change. The new sensor projection has not yet been observed in a live combat capture, and no Gemini request was submitted.

### Gaming Lab frame timing and live diagnosis — 2026-11-26

The installed Release recorded about 58 seconds of Honkai Impact 3 gameplay: 3,297 valid intervals, 56.49 mean FPS, ~7.48 FPS 1% Low, ~23.52 ms P99, and 16 relative spike candidates, 15 at or above 50 ms. No sustained slowdown or uneven pacing episode met the configured criteria in this sample. Windows ETW reported zero lost events and zero lost real-time buffers before manual Stop. Relay and PresentMon exited. Internal PresentMon overflow is unreported.

All 16 candidates had a nearby shared sensor sample. The RTX 4060 averaged 35.3% device utilization, 63.9 °C, 25.2 W and 1479.9 MHz, with 0.9/8 GiB dedicated memory in use. At 8.0 s the 2061.22 ms interval included 2060.60 ms PresentMon CPU Busy. Nearby RTX utilization was 4%. At 10.0 s a 101.87 ms interval included 74.11 ms CPU Wait and a nearby system disk read rate of 53.9 MB/s. These mark leads for a repeat measurement, with no identification of a specific thread, storage operation or cause. Application timing from PresentMon and independent system sensor measurements remain distinct. CPU package temperature/power and effective clock were absent from this launch profile. GPU Busy/Wait were unavailable in the existing Live capture configuration.

Local Diagnosis and the optional Gemini evidence use the selected time range and the same bounded timeline. No Gemini request was sent. No matched-scene capture overhead measurement was made in this run. Screenshot: artifacts/gaming-lab-diagnosis-20261126/Nexalyt-Honkai-Diagnosis.jpg.

### Gaming Lab evidence and diagnosis review — 2026-11-26

Each live stutter now matches the existing hardware and process timestamps against the frame interval beginning at PresentMon CPUStartQPC. A sample inside the interval takes priority. Otherwise the closest sample within two seconds of either boundary is shown as before or after, with its offset. CPU Busy/Wait interpretation requires both fields to reconcile with the frame duration. A nearby process, whole-system I/O or sampled GPU load remains context and does not identify the cause. The app suggests rerunning the same sequence to compare cold versus already-loaded gameplay. Aggregate timing counts feed the optional Gemini summary. The reference CSV was opened in both tabs on the actual Release EXE. Diagnosis places local evidence and Gemini side by side.

The previous Honkai capture provided the 8–10 s measurements used for regression inputs. The frame-window association and updated presentation have not been rerun on a new live capture. No additional sensor or capture provider was activated. Previous matched-scene process resource measurements remain available, but game FPS was not independently measured with capture off. The FPS impact remains unverified.

Gemini live verification used the public Intel Gold reference CSV and the owner's in-app authorization key. The model and key validators initially rejected dotted identifiers locally. The corrected request authenticated and returned a partial 3.6 Flash answer; a subsequent user-authorized Flash-Lite request returned a complete three-sentence reply with the observed 40.94 FPS and five spikes, the missing evidence and a repeat measurement. The final build defaults to Flash-Lite, bounds thinking and output for the two verified model IDs, and rejects responses explicitly marked truncated. The successful live network request used the preceding build with Flash-Lite selected manually. No Honkai telemetry or raw trace was sent.

### Gaming Lab Release Honkai live synchronization and FPS spot check — 2026-11-26

The final product Release includes the existing verified collector and GPU catalogs. In a fixed Honkai lobby scene the NVIDIA overlay showed FPS N/A. The owner opened Afterburner/RTSS, and both overlays stayed in the same state during the comparison. Four RTSS readings with Nexalyt capture off and four with it on all showed 60 FPS. This short comparison cannot quantify small changes, combat overhead or sustained overhead.

Capture ended automatically at 60.2 s with 3,617 intervals, 60.36 mean FPS, 41.92 FPS 1% Low, P99 22.19 ms and zero spike candidates. The full session had 57 sensor samples and Diagnosis identified an uneven pacing segment at 22–24 s. Selecting 25–38 s retained 12 hardware samples and showed in-range BH3 process samples and NVML temperature, power, clock, VRAM and system I/O. There was no spike to independently verify per-spike association on this run. The relay and PresentMon exited, but automatic Stop did not expose enough ETW counters to verify zero loss. The temporary NVIDIA Overlay toggle was restored to Off and Nexalyt Live paused with Diagnosis left open. Evidence: artifacts/gaming-lab-diagnosis-review-20261126/product-ab/honkai-rtss-ab.json.

### Gaming Lab v1 timed ETW stop — 2026-11-26

The elevated relay now owns the duration deadline. PresentMon does not self-terminate on that deadline. The relay queries its unique ETW session, then requests shutdown, verifies process/session cleanup and reports counters only after a successful query and clean exit. Early child exit and failed queries retain unknown counters. Existing positive final loss warnings take precedence. Normal-token capture without the privileged relay retains PresentMon's own timer and unknown counters when the source does not report them.

The actual installed Release completed a 30-second Honkai run automatically with 1,805 intervals, 60.36 mean FPS, 46.34 FPS 1% Low, 20.54 ms P99, zero spikes and 28 shared sensor samples. UI showed the measured pre-Stop snapshot of zero lost events and zero lost real-time buffers. Internal PresentMon overflow remained N/A. The owned relay and PresentMon processes were absent after completion. Evidence: artifacts/gaming-lab-v1-autostop-20261126/actual-result.json. Focused Gaming tests passed 23/23, including absent/malformed snapshot handling. The full regression passed 1,001/1,001, packaging passed 27 checks, and Release native/managed builds passed.

Owner subsequently deferred Git tagging until Diagnosis UI refinement and acceptance. Gaming Lab v1 closure is pending that UI work. Existing long-session/high-FPS, cross-machine and precise overhead qualification remain open. No Commercial Release or final Phase 02 acceptance is asserted.

### Benchmark & Analysis interaction polish — 2026-11-26

Start and the in-page F9 action now share one guarded flow. Normal-token capture is attempted first. If ETW permission is missing and the installed relay is available, a consent dialog opens automatically. UAC starts only after Yes. The redundant separate permission button is removed. The UI process remains unelevated.

The resource section identifies the selected interval, valid sensor sample count and sample averages. CPU/GPU temperature and power have explicit labels. CPU and GPU temperature lines and captions use matching colors. Hover cards expose valid counts and min/mean/max; hover plots show original sample timestamps and readings. Missing measurements and gaps over three seconds break trend lines. Memory used/total aggregates require paired valid observations. Charts still reuse existing bounded session samples without polling.

The installed Release exercised the automatic permission prompt and a 30-second Honkai capture: 1,804 intervals, 60.36 FPS, 45.93 FPS 1% Low, P99 20.24 ms, no spikes, 28 sensor samples, measured pre-Stop ETW event/buffer loss 0/0 and clean relay/PresentMon exit. Final resource-label/no-permission text changes were built afterward. Release compiled without warnings; 34 relevant tests passed, including paired memory samples. Evidence is at artifacts/gaming-lab-benchmark-polish-20261126/actual-result.json. Refusal of UAC and the no-privilege ETW path were not independently rerun in this trial. No resource-overhead improvement is claimed. Tagging remains deferred pending Diagnosis UI acceptance.

## Gaming Lab benchmark save/reopen delivery — 2026-11-26

Benchmark & Analysis now offers optional save after normal Stop/timed completion and a Save Session action. The user chooses a new .nxbench file; default location is the actual Windows Documents/Nexalyt/Benchmarks folder, with a local-folder fallback if unavailable. It preserves bounded frame summaries, timeline, retained frame detail, approximation flags, sensor/process snapshots, timestamps and unknown ETW counters. This is an explicit immutable snapshot export, not continuous recording or closure of HR12. Existing files are never overwritten; failed partials remain separate. SHA-256 detects corruption, not malicious editing by an equivalent-account actor. Import rejects incompatible versions, checksum failures and out-of-bounds data. Export maximum is 64 MiB; capture does not stop on that limit and results remain in RAM if saving fails.

Manual Stop mode removes the 60-minute duration ceiling. Sensor snapshot retention remains bounded through progressive sampling; frame statistics continue consuming all received intervals. Fixed presets still cover 30 seconds through 60 minutes. This is implementation and short-run evidence, not endurance acceptance.

Actual Honkai lobby run: 78.493 s, 4,725 intervals, 60.359 FPS, approximately 42.955 FPS 1% Low, approximately 21.121 ms P99, 0 stutter candidates, 74 sensor and 35 process snapshots. Stop prompted for save. The 611,206-byte archive was saved, verified, reopened in the installed Release UI and compared with the in-RAM original: all four KPI deltas were zero. PresentMon and the owned relay exited. ETW before-Stop events/buffers lost were 0/0; internal overflow remains unknown. Final DLL D06C740E…B19E413 reopened the same real archive and exercised FPS/frametime switching, zoom, drag and full-session reset. A selection-update feedback bug was corrected so importing a session does not switch back to the prior selection. No tag or push.

Fifteen samples with the game foreground recorded per-process peak private memory: UI 101.35 MiB, collector 54.82 MiB, relay 1.47 MiB, PresentMon 5.95 MiB. Their summed peaks are 163.59 MiB, not a synchronized peak. A later visible replay snapshot was UI 108.83 MiB + collector 53.57 MiB private; working sets were 212.59 + 93.39 MiB and must not be confused with private bytes. These short samples do not establish long-run budget compliance, an allocation rate or comparable FPS overhead.

Release build clean; full regression 1008/1008 before final UI-only fixes, targeted Gaming regression 31/31 after save/callback changes, changed-file whitespace checks passed. Full verify stopped at access denied reading the user NuGet.Config; full lint also exposes existing whitespace findings outside the changed files. Neither full verify nor full lint is reported PASS. On this machine the default Documents folder creation was denied; explicit local save/reopen worked. No ACL/security repair was attempted. GPU sensor readings remain system-adapter measurements, not an asserted game-to-adapter mapping. Unknown internal PresentMon loss remains unknown. Owner long-run 15–60 minute checks and UI acceptance remain open; Phase 02 is not declared unconditionally complete. Runtime receipt: artifacts/gaming-lab-session-delivery-20261126/actual-result.json.

## Gaming Lab integrated Documents / GPU / ETW fixes — 2026-11-26

The installed Release now saves a new immutable benchmark archive to the real Documents/Nexalyt/Benchmarks directory. Defender event 1123 identified Controlled Folder Access as the prior denial. The owner separately approved allowing only C:/Program Files/Nexalyt/ui/Nexalyt.exe; that exact application path was added, with no Defender/CFA disable, helper allowlist, folder exclusion, ACL change or broader system change. This path rule permits that application under the account's normal access to protected folders, not only Documents.

PresentMon 2.6.0's official --track_etw_status option provides explicit ETW event/buffer loss and internal overflow observations. Its stdout status can precede or interrupt CSV header/rows. The bounded reader now separates those status records, rejoins interrupted CSV fragments, rejects incomplete fragments and preserves unknown versus observed zero. Both normal capture and the consented UAC relay use the same option. The product build also respects its explicitly supplied collector directory when embedding the seven-file digest catalog; it no longer silently pins an older default build. Exact collector-directory checks remain unchanged. Failed attempts and update backups are preserved outside the collector directory.

One targeted PDH probe found Honkai with positive 3D activity on both Intel and NVIDIA LUIDs. A unique-adapter assumption was therefore wrong on this hybrid laptop. The shared existing wildcard sample now associates the selected PID plus creation time with every valid active 3D adapter, maps LUIDs to DXCore aliases/names, retains a bounded list of at most eight and does not sum utilization or infer a primary renderer. Copy-only display activity does not replace an available 3D mapping. The same accepted live counter snapshot supplies attribution before privacy projection; raw process identifiers still do not enter monitor history. The benchmark archive retains the observed game adapter names. FPS trung bình and P99 Frametime KPI headings render fully in the installed UI.

Final integrated Honkai lobby capture: 60-second timed completion, 3,616 valid intervals, 60.36 average FPS, approximately 43.89 FPS 1% Low, approximately 21.02 ms P99, zero detected stutter candidates and 57 sensor snapshots. The UI displayed Intel(R) UHD Graphics + NVIDIA GeForce RTX 4060 Laptop GPU. The 697,457-byte BH3.exe_20261126_163202.nxbench archive was saved, checksum-verified, reopened through the installed Release UI and compared with the in-memory original: all KPI deltas zero; adapter names and ETW counts survived. Explicit pre-Stop status was 0 events lost, 0 buffers lost and 0 overflowed presents. Capture processes were absent afterward; Pause retired the collector and left the replay UI open. This is not a proof that the final unsampled tail can never lose events.

Eighteen synchronized samples spanning 34.55 seconds while Honkai was foreground measured peak combined private bytes 159.75 MiB and peak summed working sets 300.99 MiB. UI/collector private peaks were 97.30/55.12 MiB; relay/PresentMon 1.48/6.06 MiB. Mean effective total CPU capacity was approximately 0.041% across these four processes. This was --overview-live --software-render --nvidia-sensors, without Advanced CPU/UHD/DIMM helpers. It does not qualify the full Advanced Sensors budget, allocation rate, FPS impact, endurance or other hardware. An earlier foreground startup run hit the existing CPU safety guard; the guard was not relaxed.

Release builds have zero warnings/errors, full regression 1011/1011 passed with no skips, repository/native/source checks passed for 232 files, prerequisites and changed-file whitespace checks passed. Prior full-verify NuGet.Config access and unrelated full-lint findings remain reported rather than relabeled PASS. Receipts, exact deployment manifests, resource samples and the TRX are under artifacts/gaming-lab-final-fixes-20261126. Phase 02 remains pending UI acceptance and owner long-run checks; HR12/M03/G03 remain unchanged. No tag, merge or push. Diagnosis UI is the next requested work after Benchmark & Analysis acceptance.


## Gaming Lab — Diagnosis evidence and UI polish, 2026-11-26

Tab 2 keeps the existing two-column layout and capture/Tab 1 behavior. Selected spikes now show measured CPU Busy/Wait share and milliseconds, a plain-language interpretation, missing evidence, and a repeatable one-variable verification experiment. CPU Busy is not treated as system CPU utilization or proof of a weak CPU; CPU Wait and simultaneous system I/O do not establish an SSD cause. The selection is restored when WPF replaces the derived spike list. The frame evidence is displayed before the suggested experiment. No new collector or Phase 03 analysis was added.

Gemini reuses bounded per-spike timing and nearby numeric sensor evidence (up to four retained frames/samples), excluding process names, IDs, absolute timestamps and paths. Chat remains optional. The model picker sits beside Send, the API key is managed in Settings and protected with Windows DPAPI CurrentUser outside the repository. Model discovery uses the existing fixed Google API host and generateContent-capable chat models. No-key navigation retains the question draft. Model availability/quota and actual responses still require an explicitly configured key; stored key status is not a claim of successful authentication. Local does not require Google.

Observed on the Release EXE: the supplied Intel Gold PresentMon CSV selected dwm.exe with 196 intervals and five retained spikes. At 3.1 s, a 440.02 ms frame contains 417.98 ms CPU Busy (95%); the UI gives a qualified CPU-side interpretation and explicitly reports missing hardware/process evidence. This is a supplied trace, not a new game capture. The saved Honkai lobby archive BH3.exe_20261126_163202.nxbench reopens with 3,616 intervals, 57 sensor samples, process data and zero detected spikes; missing CPU temperature/power remain disclosed. No-spike copy does not assert that the machine or other gameplay is problem-free. The installed app was briefly opened in the existing Windows/NVIDIA profile, then Paused before reviewing archives; no benchmark capture was started.

Release build: zero warnings/errors. Targeted trace/archive tests: 34 passed. Full verification and live Gemini response status are recorded in artifacts/gaming-lab-diagnosis-polish-20261126. No Phase 02 closure, commit, tag or push has been made. UI acceptance and long-session qualification remain with the owner.

### Plain-language Diagnosis review — 2026-11-26
The owner requested novice-first presentation. Selected events now show a plain-language observation, qualified suspicion, first experiment and how to recognize improvement. Original Busy/Wait interpretation, sensor/process context and technical verification remain in a collapsed “Xem bằng chứng / Chi tiết kỹ thuật” section; missing evidence remains visible. No-spike guidance does not require knowledge of P99/ETW. Gemini's previous real no-spike response exposed a distinction between absent spike context and absent sensors; the final prompt and numeric evidence now make that distinction explicit and include valid whole-session thermal/power sample evidence. Final chat display removes raw bold/bullet Markdown markers. These final prompt changes have not received a second live API response yet.
The installed UI DLL was hash verified against product-simple-ux and opened normally, Live was Paused, and Tab 2 was left open on Intel Gold for owner review. Build zero warnings/errors; 34 targeted trace/archive tests passed. Previous complete regression passed 1,013 tests; full verify had formatting findings, including unchanged MainViewModel.Sources.cs, and was not declared PASS. No commit/tag/push. Screenshot and updater/hash receipts: artifacts/gaming-lab-diagnosis-polish-20261126.


## Phase 02 — Gaming Lab v1: Conditional Complete, 2026-11-26

Owner accepted the Tab 2 UI and authorized conditional closure, related commit and an annotated local tag, with no push. The delivered baseline includes real PresentMon/ETW game capture, optional consented UAC relay, manual/timed Stop with explicit pre-teardown loss status, bounded frame analysis and charts, selected intervals, comparison, .nxbench save/reopen, shared sensor/process context, independent Local Diagnosis and optional Gemini chat with account-protected settings. UI prioritizes a plain-language observation, qualified suspicion, a safe first experiment and how to judge improvement; raw timing/source evidence remains expandable. No architecture/capture/Tab 1 redesign is part of this closure.

Final focused Release review: expanded technical details on a retained Intel Gold spike and checked the original timing/context; reopened the real Honkai BH3.exe_20261126_163202.nxbench archive in the installed EXE (3,616 intervals, 60.36 FPS, 21.02 ms P99, 57 sensor samples and retained process context); no-spike guidance remained qualified. The saved DPAPI key and gemini-3.5-flash-lite model were used for actual requests. A real AI reply exposed ambiguous timing coverage/context labels: they are now explicitly coverage counts, not load or concurrency, and a computed sentence distinguishes no spike from missing hardware near existing spikes. Gemini remains an explanation aid, not an authoritative cause or automatic action. The final installed UI DLL SHA-256 is E16C82EB2FE9168744231B57727E57616EB8347750EC551121FDBB9938CD2F4A. The collector was Paused normally and no capture/collector processes remained during archive review.

Validation: final product Release build zero warnings/errors; 34 relevant trace/archive tests passed after the final evidence change; 235-file repository/source/native-boundary preflight and git diff checks passed. Earlier full regression passed 1,013 tests before the last presentation/evidence-only changes. Full verify is not claimed PASS: existing unrelated formatting findings and prior documented environment issues remain; no unrelated source was changed to hide them. Runtime, build, TRX, screenshot and exact deployment/hash receipts remain in artifacts/gaming-lab-diagnosis-polish-20261126 (excluded from source commit).

Open conditions (not deleted or declared passed): owner-run 15–60 minute/high-FPS endurance, stable RAM/CPU/allocation and game FPS overhead under equivalent conditions, other games/anti-cheat/HAGS/hybrid GPUs/Windows hardware matrix, exact sensor availability/freshness/accuracy per session, and event loss after the last observable pre-Stop snapshot. Unknown loss stays unknown. The observed archive lacks CPU temperature/power despite having GPU and process data; optional sensor availability is not inferred from a missing value. The 200 MiB target is not raised and the full Advanced Sensors profile has not been qualified by the prior standard-profile 159.75 MiB measurement. AI may misinterpret evidence; Local and raw data remain independently accessible. HR12, M03, G03 and Phase 01 release obligations remain open as previously recorded. No claim of 100% qualification, Private Beta PASS or Commercial Release.

Owner long-session check: start at 15 minutes, then 30/60 minutes in comparable scenes/settings. Record combined Nexalyt UI/collector/relay/PresentMon private bytes, working sets and CPU every five minutes, plus game FPS. Stop/timed completion must return responsive results, preserve full-session data and retire capture helpers. Save .nxbench, reopen and compare KPIs, ranges, sensor/process context and loss status. Report unbounded growth, freezes, worsening game behavior, unconfirmed cleanup, positive loss counts or unexplained gaps; do not treat unknown as zero.

Next: Phase 03 — System Diagnostics & Evidence Engine. Reuse the existing evidence/sensor/benchmark pipeline for a read-only, user-friendly investigation of Windows events/errors, crashes and system/storage state. Scope any new source or privileged access before execution; no auto-repair, driver changes or Windows configuration changes. No Phase 03 code is included in this milestone.

Final API outcome: the post-fix real-key Honkai request returned HTTP 503. The Release UI displayed the service error without a fabricated answer, re-enabled Send and retained working Local Diagnosis. An earlier real-key request succeeded; the last prompt/evidence change has not received a successful post-fix model answer. No automatic retry or model substitution was performed. This external availability limitation is carried into the Conditional Complete milestone.


## Post-milestone Gemini recovery fix — 2026-11-26

The owner reopened the optional chat reliability issue after the Gaming Lab v1 Conditional Complete tag. This patch does not move/rewrite that tag or change capture, Tab 1, sensor sources or release gates. Generation now has a 10-second connection budget and 60-second total deadline; catalog discovery retains its 20-second budget. The UI retains the question until a complete answer, blocks simultaneous sends/model changes, cancels through the request token, and restores editing/Send after failure or Stop. Same-question retries do not duplicate the user message. Drafts are scoped to the existing four RAM conversations; only complete replies update the previous answer sent as context.

MAX_TOKENS/CONTINUATION and the existing 4,000-character display limit preserve bounded partial text with an explicit incomplete label rather than silently truncating or discarding it. Blocked content, empty/malformed/unconfirmed answers, key/model errors, quota/rate limits, payment eligibility, service errors, disconnect and timeout remain distinct failures. Retry-After guidance is shown when supplied (bounded to one hour). No automatic resend, model switch, token-budget increase, continuation request or plaintext credential logging is performed. A canceled/timed-out request may already have been processed by Google; the UI says so.

Actual installed Release check: opened the real Honkai .nxbench, clicked Send then Stop; the request stopped waiting, the exact question remained editable, Send returned, and Local remained available. Manual resend produced only one user bubble. The service returned an error; the UI retained the question and correctly reported temporary service failure. This is real recovery evidence, not proof that Google is available or that every possible provider failure has been tested. Offline transport tests covered HTTP 400/401/403/404/408/429/500/503/504, Retry-After, timeout, cancellation, disconnect, blocked/empty/malformed or incomplete answers and character limits without sending data to Google. Focused GamingTraceTests: 31 passed. Product build clean; repository/source-boundary checks passed. Exact installed UI SHA-256: 248D8267FE68BFD8F2F3EF64AA60AA71EE61F88BB7E8B230A17EEDA954B20B43. Receipts and screenshot: artifacts/gemini-recovery-20261126.

Provider references checked: https://ai.google.dev/api/generate-content and https://ai.google.dev/gemini-api/docs/troubleshooting. Full regression result is preserved in the same receipt directory. Keys remain DPAPI CurrentUser and neither recordings nor Git contain them. Phase 02 stays Conditional Complete with all previous limits; this patch is a follow-up and does not imply 100% qualification or a public release.

Final recovery regression: 1,016/1,016 tests passed; zero skipped. No full-verify PASS or hardware/endurance qualification is inferred from this result.


## Phase 03 initial usable Diagnostics — 2026-11-26

Owner authorized Phase 03 implementation, preserving Phase 02 Conditional Complete. Development is on feature/phase-03-diagnostics, branched from the existing post-milestone Gemini fix; no tag was moved or created. The Diagnostics sidebar now opens two working WPF tabs: system diagnosis and game-performance investigation. Both use a common finding presentation (observation, qualified suspicion, first safe step, remeasurement, missing evidence and expandable technical details).

System diagnosis evaluates only already-collected, measured CPU/RAM/selected-volume values no more than 15 seconds old; synthetic, stale and future values are excluded. High instantaneous CPU/RAM or low available storage are advisory evidence, not proof of a bottleneck or failed component. Nothing is polled again just for Diagnostics. The current laptop snapshot did not meet these specific pressure thresholds and the UI correctly reported limited evidence, not a healthy-PC certification. A cached finding remains explicitly timestamped rather than represented as a new Live measurement.

Game investigation reuses GamingDiagnosis and GamingBenchmarkArchive. It can use the immutable session/range currently selected in Gaming Lab or read an existing .nxbench through the same validation/import code, without starting capture or a new sensor collector. The installed Release reopened BH3.exe_20261126_163202.nxbench: 3,616 intervals, 57 hardware samples and 28 process snapshots, with qualified no-spike guidance and expandable original evidence. Up to eight retained spikes are prioritized; full-session charts, range selection and all existing comparisons remain in Gaming Lab. This first increment does not infer wall-clock event/game correlation from an unverified timestamp mapping.

A fixed local Windows event adapter is implemented but has NOT been executed by the agent. The separate requested permission is still pending: one metadata-only read of System/Application, last seven days, at most 100 filtered records/channel, target eight seconds, 250 ms ReadEvent timeout, cancel/dispose, normal account, no Security log/message/EventData/dump/remote access and no Windows changes. Permission packet: artifacts/phase03-diagnostics-20261126/event-source-review.json. Event rules require the exact channel/provider/ID combination for unexpected restart, system crash report, application crash/hang, display recovery, WHEA and storage metadata. No event ID alone proves a cause. Assembly is already supplied by installed Microsoft WindowsDesktop; no new package, driver, native declaration or privilege was added. Exact source guard added; the permission packet's earlier source hash predates type-name/format-only corrections, with unchanged API scope/fields/bounds. Final compiled source digest is pinned in scripts/NativeBoundary.ps1. References: Microsoft EventLogReader.ReadEvent(TimeSpan) and CancelReading documentation.

The first UI opening exposed a static-resource dependency on a not-yet-attached MainWindow theme and terminated the UI. It was fixed with self-contained scoped control styles; a real STA WPF construction/layout regression passes. The corrected installed Release opened both pages, imported Honkai and expanded evidence successfully. Live was Paused after the short source snapshot; no collector/capture worker remained. No new Windows event call or real game capture was performed. Installed UI DLL SHA-256: D658EEF0DD7D5377BFF976AB04F0525BD29CD3EAFB999E435E66B964E2CE6D63. Screenshots/build/deployment/TRX are under artifacts/phase03-diagnostics-20261126.

Build zero warnings/errors; focused Diagnostics + Gaming trace/archive checks passed, including stale/synthetic exclusion, event identity/causal limits and WPF page construction. Full regression status is in the receipt directory. No Phase 03 completion, commit/tag/push or public-release claim. Remaining work includes the approved real event-source check, richer source-specific findings and validated time correlation, optional deeper crash/driver/network evidence under appropriate scope, broader diagnostic accuracy and resource qualification. No automatic repair or configuration changes are enabled.

Phase 03 first-increment regression completed: 1,020/1,020 tests passed, zero skipped. This does not count as real Event Log source evidence or Phase 03 acceptance.


## Phase 03 Windows event verification and temporal evidence — 2026-11-26

The owner authorized continued limited read-only Event Log verification on this laptop. Two short normal-account reads were performed through the installed Release UI. No UAC/elevation for log access, no Security log, rendered message, EventData, dump, remote machine, log clearing, system modification or network output was used. The first ID-only query hit 100 records/channel but retained only 16 recognized application events. This exposed provider/ID collision starvation. The corrected fixed-provider query uses structured XML with small Select expressions under Windows Event Log's XPath complexity limit, retains the same seven-day/100-per-channel/8-second target/250-ms read bounds, and preserves completed source results with explicit truncation/missing-channel flags.

Corrected real result: System 3, Application 16, neither cap reached. System contained one WER-SystemErrorReporting/1001 and two Kernel-Power/41 records. Around 23:22 local on 22 November, the restart and error-report timestamps were approximately 11 seconds apart. The UI describes that as temporal context, not proof of a cause, PSU failure, driver defect or failed component. Application contained 16 recognized crash/hang records across three days, two in the latest 24 hours. Only metadata was retained, so affected executable/module and exception details remain unknown. Absence of display/WHEA/storage matches is not a healthy-system claim.

System findings now show counts in the read subset, last-24-hour counts, recurrence days, last occurrence and nearby categories within two minutes, with plain-language actions and remeasurement. Game spike evidence can match recognized events in a ±2-second window plus declared clock-mapping uncertainty only when both a valid capture UTC anchor and an event coverage window exist. Missing channels, caps, uncovered time and delayed logging stay explicit; nearby records do not prove game identity, device identity or causation.

New captures optionally retain a local UTC/QPC anchor. Mapping is rejected when the initial callback is later than 0.5 seconds, the bracket is too wide, or start/end wall-clock consistency differs by over one second. Its conservative tolerance is stored; it is not externally synchronized UTC accuracy. Existing capture/native code is unchanged. Archive schema 2 adds these optional fields; schema 1 remains readable and is never assigned a guessed start time. Legacy Honkai was reopened in the final EXE with the same 3,616 intervals, 57 hardware and 28 process snapshots and an explicit missing-UTC finding. Schema 2 roundtrip, missing/late/clock-jump rejection and temporal-match limits have offline evidence only; no new real game benchmark was run to qualify the new anchor yet. Manual/long-session duration limits were not reduced.

A separate Live failure occurred on the final application launch: retained RequestExchange/DeadlineExceeded, 2,181.94 ms, worker exit -1, retired=True, cleanup pending=False. The owned collector was no longer present. No automatic restart or guard extension was performed; Event Log and archive diagnosis remained operational without fresh sensor data. This is not attributed to Event Log reading and remains an unresolved monitoring limitation requiring a focused hypothesis before another runtime trial. No stale reading was relabeled current.

Release build zero warnings/errors; 45 focused tests and 1,024 full regression tests passed, zero skipped. Source/native-boundary/manifest and diff checks passed. Structured-query reference: https://learn.microsoft.com/windows/win32/wes/consuming-events. Exact deployment/hash, before/after filter screenshots, legacy-clock UI, actual result and TRX are in artifacts/phase03-events-correlation-20261126. Phase 02 tag remains unchanged; Phase 03 remains in development, without a completion/tag/push claim. Next valuable work is a short real capture to validate the clock link and appropriately scoped selected crash fields to identify affected applications/drivers, without broad payload collection or automatic repair.


### Phase 03 selected event details and real UTC correlation — 26 November 2026

The current owner approved extracting useful selected fields from the already approved local logs. The fixed reader now selects only AppName, ModuleName, ExceptionCode and Kernel-Power BugcheckCode via EventLogPropertySelector. It does not render messages, dump XML, collect application paths, read Security or elevate. Names are basename-only, control characters and excessive lengths rejected; codes are normalized and bounded. Missing detail preserves the event metadata. Application errors are separated by case-insensitive executable identity and crash/hang ID, with frequency and recent UTC/local times; modules are reported locations, never declared culprits.

Actual standard-token Release results: System 3 and Application 16 selected records; python.exe 13 crashes (PySide/Shiboken modules, 0xC0000005), Nexalyt.exe 2 crashes (KERNELBASE.dll, 0xE0434352), AcerSysHardwareService.exe 1 crash. The historical 22 November Kernel-Power record reports bugcheck 0x000000C2; its proximity to WER is temporal context, not a driver/hardware diagnosis. Nexalyt's own historical faults are retained, not filtered out.

One real Honkai 60-second capture completed and saved/reopened BH3.exe_20261126_194201.nxbench (schema 2): 3508 intervals, 58.58 average FPS, 13.42 1% Low, 22.8ms P99, 16 candidates. UTC start 2026-11-26T12:41:00.8482915Z, declared mapping uncertainty 1.2501085s, duration 60.1650448s, mapping retained after reopen. Each displayed spike is matched against the bounded event window; no selected Windows event occurred nearby. No synthetic Windows event was created. This validates the internal clock/archive/no-match path, not external UTC accuracy or a positive real crash-to-stutter match. Whole/selected-period Windows context also exists for sessions without spikes. Older archives remain explicitly unmapped.

Monitoring limitation: Live stopped before capture at the unchanged CPU guard (three observed intervals 2.94%, 3.77%, 3.12%); owned worker retired, exit 0, cleanup pending false. Last cancelled exchange was 9.767ms. UI private 91.40MiB / worker private 46.09MiB at the guard point do not establish normal RAM/CPU budgets. There were zero concurrent hardware/process samples in this game session. The earlier 2181.94ms RequestExchange deadline remains unresolved: existing evidence has total attempt time only, not native-stage attribution; no timeout/guard expansion or restart was made. Capture helpers were absent after completion and the UI was closed normally. Regression ran concurrently and window focus changed: this run is not an overhead or representative gameplay benchmark; the spikes are not attributed to a device, driver or application.

Release build: zero warnings/errors; focused checks and full regression 1025/1025, no skips; repository/source preflight 241 files. Actual screenshots, deployment hashes and receipt: artifacts/phase03-event-details-20261126. Phase 03 remains in development, Phase 02 tag unchanged; no commit/tag/push in this work.


### Phase 03 focused performance and integrated flow check — 26 November 2026

No source, polling cadence, guard, worker protocol, native API or Phase 02 capture/formula change was made. A one-off development-only EventPipe probe, built from already cached Microsoft diagnostics packages under ignored artifacts, sampled only the owned Nexalyt UI process for 20 seconds and wrote local profiling evidence. It installs no tool/driver and is not a product dependency. The process CPU counters increased 3375ms over the nominal 20 seconds (about 0.84% of 20 logical processors including startup and profiler impact). The owned Standard worker remained running; no guard stop/timeout was reproduced. Managed stack samples contain substantial WPF Automation dispatch/waits. Those are wall-time samples and do not prove CPU attribution or that Automation caused the prior stop. No blanket UI/renderer/Windows Event Log blame is justified. Event Log reading was not initiated during startup or capture in this check.

A subsequent actual Honkai 60-second capture with sparse UI inspection retained 56 sensor snapshots and 25 process snapshots (BH3.exe_20261126_195550.nxbench; UTC start 12:54:50.6483757Z; 60.2390311s). Live continued until explicit Pause. The 65 one-second resource observations span capture preparation/capture: UI mean CPU 0.071%, Standard worker 0.036%, PresentMon about 0.0014% (normalized to 20 logical processors); coverage is shorter for capture helpers. Concurrent combined private peak across UI/worker/relay/PresentMon was 169.05MiB; summed working sets peaked at 314.06MiB and may double-count shared pages. This is not an apples-to-apples optimization result or long-term budget qualification. CPU temperature/package power/effective clock were not enabled in this scoped Standard run. Existing NVML GPU readings, RAM, I/O and process data were retained.

Capture quality limitation: 0 reported ETW events lost, 0 buffers lost, but 282 overflowed presents. The measured 57.76 average FPS, 10.24 1% Low, 21.76ms P99 and 3 candidates are partial-data results, not accuracy qualification or a normal gameplay baseline. Diagnosis on the final Release explicitly requests a reliable recapture before cause attribution, preserves the 56/25 snapshots through save/reopen, and shows no matching selected Windows event in the checked UTC range. No events were fabricated and no culprit inferred.

Product fixes are deliberately small: Diagnostics now gives a first-class missing-current-data finding after Live stops instead of letting historical/no-findings look healthy; its technical section retains the existing reason and cleanup evidence. Finding accessibility names/fallback ToString use the short title rather than stringify all technical evidence on every row; full evidence remains accessible in the selected details. The previous row could repeat 16000+ characters for one technical field; the bounded fallback is checked directly. This reduces redundant accessibility payload, not a claimed measured CPU improvement. No accessibility capability was disabled.

The final installed UI DLL SHA256 is 9761D2337F60D386343BEBF9861497046A92CE76BDE09487310CB0D3B8492458. Build succeeded without warnings/errors; the 8 focused Diagnostics checks passed; doctor, 241-file source/repository preflight and diff checks passed. The preceding full 1025-test regression remains the last full suite; it is not misreported as a full run after these small changes. Final EXE checks exercised normal Pause, both Diagnostics tabs, bounded real logs, technical expansion and reopen of the new archive. Normal Close was used, no process was forcibly terminated; UI/collector/relay/PresentMon were absent afterward (no separate OS exit-code receipt claimed).

The sporadic CPU guard stop and older 2181.94ms collector RequestExchange timeout remain open and were not reproduced in the controlled low-inspection run. The 2.18-second record is not a Windows Event Log timeout. Guard thresholds/timeouts remain unchanged. Do not loop on the same unproven hypothesis or claim the root issue fixed. Diagnostics v1's two scoped flows have practical value; a Conditional Complete handoff can be proposed with these limitations and pending owner review, while Phase 03 remains formally in development until accepted. No tag/commit/push or Phase 02 milestone change. Evidence: artifacts/phase03-live-cost-20261126.


### Phase 03 Diagnostics v1 conditional closure and present-overflow mitigation — 26 November 2026

The owner authorized a bounded final investigation, correction, short real game check, then commit/tag without push if no serious error remains in the two scoped Diagnostics flows. That conditional development handoff is applied; it does not claim all original Phase 03 diagnostic groups are implemented. The original Nexalyt goals and roadmap remain. No new source, framework, driver, security change, automatic repair or paid SDK was added.

The historical 282 count comes from Intel PresentMon 2.6.0 PMTraceConsumer's completed-present circular buffer overflow counter. It is separate from Windows ETW EventsLost and RealTimeBuffersLost. The consumer increments it when its completed ring is full and a completed entry is replaced (PresentData/PresentMonTraceConsumer.cpp, completed-present insertion). The consumer process filter still includes DWM; a single session-level count carries no affected-process, swapchain or precise interval identity. Therefore 282 is not proven to be 282 lost Honkai frames, and it cannot be localized or cleared retroactively. It describes observer data loss, not proof the game itself failed to render those frames. If selected-game observations were dropped, FPS/frametime/quantiles/stutter/context may be biased or incomplete, so the conservative known-loss and continuity/Diagnosis warnings remain. Zero kernel ETW counters do not cancel it.

Possible mechanisms are completed-ring/output-drain backpressure, high aggregate present rate (including compositor), or an older deferred/non-ready present blocking dequeue until the ring wraps/deferral expires. Neither the historical archive nor the session counter identifies which occurred; no unsupported game/CPU/GPU/SSD culprit is inferred. The Nexalyt parser already continuously consumes CSV off the Dispatcher; no evidence justified rewriting it. Intel's own console warning recommends increasing the fixed default 2048 present ring to 4096. Both standard and optional-UAC command paths now pass --set_circular_buffer_size 4096; no adaptive/unbounded buffer or API/provider expansion. The ring reference-table increase on x64 is approximately 64KiB for two shared-pointer rings; present payload/maps also cost memory and are not included in that calculation. The source-pinned relay was rebuilt, its exact binary hash updated in capture trust and packaging, and its privilege/ownership/cleanup code was otherwise unchanged. UI quality text now separates pre-Stop kernel ETW counts from whole-consumer overflow. A regression proves 282 overflow remains known/unlocated loss even with zero pre-Stop ETW events/buffers.

Official source references (version-matched):
- https://github.com/GameTechDev/PresentMon/blob/v2.6.0/PresentData/PresentMonTraceConsumer.cpp
- https://github.com/GameTechDev/PresentMon/blob/v2.6.0/PresentMon/MainThread.cpp

Final installed Release actual Honkai lobby run: BH3.exe_20261126_201353.nxbench, 60.2108354 seconds, UTC start 13:12:53.0308701Z, 3619 intervals, 60.36 average FPS, 43.8 1% Low, 21.09ms P99, zero stutter candidates. Both pre-Stop ETW counts and final PresentMon overflow were zero. The prior failed-quality archive stays unchanged. This single subsequent run demonstrates mitigation in the tested case, not causality or a guarantee across games/high FPS/long sessions. Live stayed active with the unchanged guard; 56 sensor snapshots and 22 process snapshots were retained, saved/verified and reused directly by Diagnostics. It correctly displayed no supported spike evidence without certifying the machine healthy. Advanced CPU/DIMM helpers were off for this scoped Standard trial; existing optional sensor limits remain.

The 70 resource samples span capture setup/capture/finish, with shorter 46-sample helper coverage. Mean normalized CPU (20 logical processors): UI 0.099%, Standard worker 0.019%; helpers were below the process CPU-counter resolution in these observations, not proven zero cost. Peak concurrent combined private bytes 156.62MiB; summed working set 298.54MiB may double-count shared pages. No apples-to-apples performance improvement, 200MiB universal PASS, long-run leak absence or gaming overhead guarantee is claimed. Pause showed worker retired=True, cleanup pending=False, exit code=0. Capture helpers had already exited; UI normal Close used without forced termination.

C++ helper and WPF Release builds succeeded without warnings/errors. Relevant regression 48/48 and full final regression 1027/1027 passed with no skips; source/repository preflight 241 files. Evidence, installed DLL/relay hashes, screenshots, resources and receipt are under artifacts/phase03-overflow-close-20261126. No unrelated source or secrets are included in the milestone commit; ignored profiling files/traces/screenshots/benchmarks are not committed.

Delivered v1 scope: system findings from fresh supported measurements and bounded selected System/Application event details, recurrence and safe evidence/action/verification; benchmark/current/archive investigation reusing Gaming Lab, checked optional UTC, range/spike context, quality-aware conclusions and missing-data guidance; expandable technical evidence and local-only operation. No automatic Windows/configuration changes. Deep dump/driver/network analysis, wider provider-specific payload decoding and the original unimplemented roadmap scope are retained for future work, not removed or marked done.

Conditions remaining: sporadic CPU guard stop and the older 2181.94ms collector RequestExchange timeout lack a proven root cause and did not recur in the two recent sparse-inspection runs. The latter was not a Windows Event Log timeout. Guard/timeouts remain unchanged. Event correlation has real no-match evidence, not a naturally occurring positive crash-causes-spike proof. Longer sessions, game/hardware/Windows compatibility, external clock/measurement accuracy, advanced helper resource budgets and Phase 01 HR12/M03/G03 qualifications remain open. This is Conditional Complete within v1 scope only; no Phase 04 implementation or push is authorized by this handoff.

## Diagnostics UI and scoped Gemini assistant — 2026-11-26

Phase 03 v1 remains Conditional Complete. The owner requested completion of a compact assistant on both Diagnostics tabs before the Phase 04 handoff. The two tabs now share one floating chat control, with separate RAM conversations and drafts. The selected finding/spike and data limits define the outgoing context; changing context does not silently reuse an answer as evidence for another issue.

The assistant reuses the existing fixed Google generateContent transport, protected CurrentUser Settings and API model catalog. System Diagnostics receives a separate read-only instruction scope; the default Gaming Lab scope and capture architecture remain unchanged. No automatic query is made by loading a finding. Only explicit Send transmits the previewed selected evidence and question. Model catalog refresh is separate. History is limited to 24 messages / 24,000 message characters per tab; only the last successful turn from the same evidence context is supplied as conversation context. History/drafts disappear on app close, never enter .nxbench, Git or diagnostic logs. The API key stays in existing DPAPI-protected Settings and the HTTP header.

Release checks: clean product build, 1,031 regression tests passed; focused scope/history/transport/layout checks and source-manifest preflight passed. Real-key model listing and answers were checked for a Windows WER finding and a real Honkai spike (425.28 ms at 29.7 s, no concurrent hardware/process samples). Answers explained the selected evidence and uncertainty. A real service-busy response preserved the question and did not retry automatically; switching to an API-listed Flash Lite model returned an answer. Timeout/cancellation/quota/truncated/malformed response paths retain the existing deterministic transport coverage. Live was paused after short UI checks; no new capture/collector/privilege/source was introduced.

UI refinements include compact fully rounded tabs, categorical status gauge, explicitly defined four-input availability percentage (not a health score), compact finding rows, dark scrollbars and overflow flow that does not crush the chart when technical evidence expands. The UI-only binding crash was corrected and the realized layout regression now checks the read-only progress value binding.

Evidence and installed-DLL hashes: artifacts/phase03-diagnostics-assistant-final-20261126. Existing Phase 02/03 tags stay fixed. No push, Phase 04 implementation or Windows modification. Full DPI/monitor compatibility, long sessions, intermittent prior collector/guard findings, hardware limits, HR12/M03/G03 and release conditions stay open. A paused UI snapshot around 96 MiB private / 187 MiB working set is a single UI observation, not a new combined Live performance pass.

Next: Phase 04 — Safe Maintenance, beginning with user-visible inspection and proposed actions; explicit consent before Apply and a verification outcome. Do not automatically apply AI suggestions.

## Owner acceptance of final chat polish / Phase 04 preparation — 2026-11-26

The owner accepted the compact chat UI and requested committing the remaining polish and closing Phase 03 as Conditional Complete. Final polish changes only the Diagnostics chat presentation: compact header/context, privacy/evidence under the information button, larger readable conversation area, unified composer/model/send layout, and quiet idle/success states while retaining actionable error/busy messages. No chat, capture or sensor capability was removed.

Verification for this exact polish: Release product build succeeded with zero warnings/errors; 18 focused Diagnostics/Gemini tests passed, repository/source preflight passed. The prior integrated assistant revision passed 1,031 full regression tests and real-key system/game checks. These are separate verification scopes. Installed final UI hashes and focused result: artifacts/phase03-chat-polish-20261126. Owner visual acceptance completes this UI review.

Phase 03 is closed conditionally for the v1 scope. Existing phase tags remain fixed; this acceptance is recorded by a new commit, with no push. All previously documented qualification limits remain, including long sessions/platform coverage, occasional collector/guard findings and Phase 01 release conditions. No new 100% accuracy, Private Beta or commercial claim.

Prepared Phase 04 order: begin with bounded, read-only inspection and understandable proposed maintenance actions; then App/Startup inventory, Windows health inspection and action history/recovery integration. Reuse the existing WPF shell, evidence, consent and verification patterns. Before any delete/uninstall/startup/repair operation, define the exact supported target, preview impact, obtain explicit action consent and verify the outcome; only promise reversal where the action actually supports it. No automatic AI actions, arbitrary commands, broad deletion or Windows/security changes are authorized by this preparation. No Phase 04 runtime change has been made.

## Phase 04 first integrated increment — 2026-11-26

Status: **In progress**, not Conditional Complete. Phase 01/02/03 tags and accepted functionality are preserved. No Phase 05 optimization, new sensor source or capture change.

- WPF maintenance page has the five owner-directed groups. Refresh reuses the same bounded inspection result and cleanup workflow; it is not a second engine. Read-only metadata scan covers account Temp, with optional NVIDIA DXCache/GLCache inspection. Limits: 5,000 entries and 256 directories per source, depth four, top 40 retained files, 12-second elapsed target checked between filesystem calls. OS I/O itself is not hard-interruptible. Reparse/offline/inaccessible paths are skipped and partial coverage is explicit.
- Guided Windows tools use four fixed Settings URIs, normal permissions and a separate confirmation. No arbitrary command, direct deletion, uninstall, startup registry edit, network reset, SFC/DISM or auto-elevation. External Windows actions are not reported as completed or undoable. The before/after free-space observation is not attributed to maintenance.
- Existing History & Recording shows maintenance entries, bounded to 50 in RAM. This is not the durable mutation journal/recovery required for a future direct executor; entries disappear at close.
- Both owner BAT references were read as reference only. Broad recursive deletes, Update/Installer cleanup, service stops, blanket network resets, scheduled disk repair/reboot and unconditional success messages were excluded. No third-party code/dependency was reused.
- Installed product Release was built with the verified installed collector catalog and existing GPU catalog, zero warnings/errors. An earlier development-mode DLL deployment rejected product startup arguments (exit 2); it was replaced with the correct product build, preserving the receipt and backups. Final update is recorded under artifacts/phase04-maintenance-product-20261126.
- Actual short normal-account EXE trial around 23:00–23:03 (Asia/Saigon): standard Live started, then Pause retired the monitoring session; maintenance scan observed 1,542 Temp files / 626.9 MiB, including 40.12 MiB unchanged for at least seven days, Windows available space 163.66 GiB. Coverage was partial. Confirmed Storage navigation opened System > Storage. No delete or settings change was performed. Re-measure observed 163.67 GiB (+6.07 MiB) and explicitly retained unknown external task outcome. All three entries appeared in shared History. Nexalyt closed normally and no UI/collector process remained.
- Screenshots: maintenance-shot.jpg and history-shot.jpg in the same artifact directory. Metadata-only fixture tests verify unchanged file content, bounded/partial/cancel behavior and fixed URI rejection; actual machine deletion/repair and performance improvement are not claimed.

Next: implement a narrowly scoped, previewed maintenance action with exact-target validation, explicit consent, verified outcome and durable history before enabling direct mutation. Recycle Bin/shader deletion and official repair execution remain unfinished Phase 04 work. No Undo promise for irrecoverable deletion. No tag or push for this increment.

Verification complete: product Release build 0 warnings/errors; corrected regression 1,034/1,034 passed (1m34s); focused maintenance/accessibility 4/4 passed; reviewed source-manifest/repository preflight 249 files passed; git diff --check passed. No new tag, push or Phase 04 closure.

## Phase 04 Safe Cleaner follow-up — 2026-11-26–27

Status: **In progress**. Selected cleanup and protected action history are implemented; Phase 04 is not closed. Phase 01/02/03 tags remain unchanged.

Delivered:
- WPF selection, readonly revalidation/preview, default-Cancel permanent-delete confirmation, cancellation and per-action outcome. At most 40 displayed selected files per operation; the scanner remains bounded. Temp accepts .tmp/.temp/.cache unchanged for at least seven days. NVIDIA DXCache/GLCache is opt-in, a separate confirmation, .bin/.toc/.cache aged at least 24 hours, with cold-shader/stutter warning. No game cache or personal folders are scanned/deleted.
- Cleanup is standard-token, fixed-local-NTFS-source only. Held volume/directory/leaf handles, exact file ID/volume/length/allocation/write/change/attribute comparison, no-follow reparse checks and restrictive leaf security checks precede deletion. The leaf is opened exclusively without write-data access. Hardlinks, readonly/system/sparse/compressed/encrypted/offline/reparse entries, changed/unavailable/in-use files are refused/skipped. Directories are not deleted by the product. Age/type alone never certifies safety. No permanent-delete Undo is offered.
- Each modifying action has a CreateNew, DPAPI CurrentUser protected, sequenced/hash-chained append-only journal, flushed before effects and after outcomes. Cross-process lock, normal-account/root/leaf security checks, 1 MiB/operation, 1,000 total directory entries/32 MiB storage bounds, and 100 recent displayed operations. No automatic audit pruning. Quota/trust/journal failure blocks effects; interrupted/corrupt records remain review-required, without automatic replay. Same-account/Admin compromise and physical power-loss endurance are not certified.
- Existing History & Recording displays persistent cleanup actions alongside transient scan/navigation entries. Pause/Close cancels cleanup and waits for active file work; a pending cleanup prevents a false normal-close claim. State/effect uncertainty stops subsequent cleanup and is never reported Completed.
- Separate Recycle Bin drive selection, readonly query and double-confirmed Windows Shell emptying are implemented. The native confirmation is retained; no manual traversal of $Recycle.Bin, no Admin. Before/after shell counters and errors remain explicit rather than invented zero/success.

Native scope: seven additional Desktop System32 imports. Cleanup keeps OBJ_DONT_REPARSE (0x1040). Owner-approved journal-only mode uses OBJ_CASE_INSENSITIVE + FILE_OPEN_REPARSE_POINT, one component at a time, with held-handle tag/identity/ACL checks; it cannot open cleanup leaves and never requests DELETE access. A specifically approved 5.36 ms readonly probe read the journal root and rejected the fixture junction (tag A0000003) without following it. The first broad flag-removal proposal was rejected and never applied. Production journal-only was separately approved before implementation. No driver, elevation, Windows security/service/Update/network/configuration change, paid dependency or external code reuse.

Actual evidence:
- Installed DLL 8BA07E779DEBE54BC884861E40756ADDF50B0508244D65BE35057AF855C6E7F5 was exercised using a finite fixture controller launched by the owner through Explorer, under the normal Windows account. It created and deleted exactly one 33,554,432-byte file through the product SafeCleaner, preserved the keep-file hash, reopened one protected journal from the DEFAULT %LocalAppData%/Nexalyt.Maintenance store and exited in about 50 ms. Logical/allocation bytes: 33,554,432. Observed net available-space change: +33,550,336 bytes. The delta is not universally attributable to the cleaner. No existing user Temp/cache/Recycle Bin data was deleted.
- The normal-account Release UI subsequently read and displayed this Completed action from disk. Scan/select/preview were also exercised: an existing Temp candidate was refused by safety checks, confirmation was disabled, Cancel preserved it, and rescan cleared selection. Recycle Bin C: returned a valid zero-items/zero-bytes snapshot; actual emptying on a nonempty bin and deletion of real NVIDIA cache remain unverified.
- The Codex-launched/restricted context rejected the default store's security metadata and correctly locked cleanup. The owner-launched ordinary app read the same default location successfully. No ACL repair, extra trusted SID or elevated app fallback was introduced. Normal launch through Explorer is the qualified context. Files created from the constrained context were not treated as ordinary-user deletion targets.
- Evidence: artifacts/phase04-safe-cleaner-20261126/normal-user-trial-result.json, journal-probe/result.json, and artifacts/phase04-safe-cleaner-delivery-20261126/history-normal.jpg. Earlier blocked attempts, aborted regression and receipts are retained. The STA composition issue was fixed by deferring history I/O until a real loaded window.
- Final reviewed source: Release build zero warnings/errors; 1,038/1,038 regression tests passed, including synthetic deletion/nonselection preservation, changed/locked/readonly/recent/untrusted leaves, replay/cancel/journal-before-effect failure/interrupted-history handling and compiled WPF. Repository/manifest count 254. No long-run, full filesystem/DPI matrix, real nonempty-bin deletion, real shader-cache deletion, performance gain or 200 MiB budget PASS claim. Final post-verification fault-path hardening is separately built/installed under artifacts/phase04-safe-cleaner-reviewed-20261127; the normal happy-path fixture receipt retains its original DLL hash above.

Next: owner review of this safe-cleaner increment, then controlled opt-in nonempty Recycle Bin/NVIDIA-cache usage and the remaining Phase 04 repair/startup work. No Phase 05 tweaks, Phase 04 tag/closure or push.

## Phase 04 — optional cleaner validation, 2026-11-27

Owner scope remains preview/explicit confirmation, normal account, no real-data removal during qualification. Phase 04 remains In Progress; Phase 01–03 tags are unchanged. No push/tag or Phase 05 work.

- NVIDIA driver-cache policy now recognizes the observed DXCache 16-hex .nvph/.bin/.toc leaves and GLCache 32-hex/16-hex/16-hex .bin/.toc layout. Only the fixed LocalAppData NVIDIA roots are exposed by the product. Unknown layouts, game caches, recent/changed/locked/untrusted files remain untouched. Preview warns of shader recompilation and temporary stutter; permanent deletion has no Undo.
- Independent owned shader fixtures exercised the real held-handle delete/journal path: three selected files, 1,056,768 logical bytes removed, unselected hash unchanged. The changed/locked case removed only one 4,096-byte fixture and returned Partial. Root substitution and plan replay were refused. These are synthetic cache files, NOT deletion of actual NVIDIA cache. Fixture roots/journals are disposable test data, never app history.
- Recycle Bin inventory and emptying have distinct labels. The selected-drive native call retains Windows confirmation. Cancellation without counter changes, partial effects, failure without changes, and missing/invalid post-read are distinguished; missing verification is RecoveryRequired, never a fabricated empty bin or recovered-byte claim. Journal precedes the call and persists the result; no automatic retry or Undo.
- Bin outcome tests used simulated Shell responses only. No isolated Windows Recycle Bin was available: actual installed-assembly qualification stopped at a single read-only C: snapshot, 2 items / 328,205,147 bytes. ZERO SHEmptyRecycleBin calls and ZERO real NVIDIA files deleted. Actual nonempty-bin removal and actual driver-cache removal remain unverified and require user-directed confirmation; no whole-drive/all-drive emptying was used as a test.
- Release build: 0 warnings/errors. Regression: 1,052/1,052 passed; source manifest: 255. Same seven maintenance native imports/masks, no new native entry point/driver/elevation. Production wrappers retain fixed roots/Shell APIs; internal callbacks exist only for isolated testing.
- Installed DLL SHA-256: C4B769D240B0C0686D5112A9F71D6A051DCE4A5E53F2B60303CB7AC0350E20F4. Deployment verified hashes; existing worker/GPU catalog components preserved. Evidence: artifacts/phase04-options-20261127/{regression.trx,readonly-result.json,deployment.json,update-result.txt}. No performance, endurance or broad filesystem-compatibility PASS claim.

Next: Windows Repair, then Startup/App Manager, retaining explicit preview/consent and truthful recovery limits. No deep RAM/service/tweak changes from Phase 05.

## Phase 04 — Windows Repair and Startup/App Manager, 2026-11-27

Phase 04 remains In Progress on feature/phase-04-safe-maintenance, continuing 650cdc0. The five groups and the accepted Phase 01–03 milestones are unchanged; no tag, push, Phase 05 tuning, new collector or orchestration framework.

Implemented:
- Repair has five fixed typed actions: DISM CheckHealth/ScanHealth/RestoreHealth and SFC verifyonly/scannow. Explicit check-versus-repair descriptions and confirmation, standard UI with a separate installed UAC helper, protected package/System32 checks, same-account server pipe plus exact child-PID authentication, durable pre-effect journal, bounded output/progress, actual tool status/error/restart request, no arbitrary command/source, forced reboot, silent retry or Undo. Unknown/localized success remains unverified; Windows-reported repair still requires a separate check/real symptom verification. Active servicing is not forcibly cancelled; app close waits safely.
- Startup/App Manager inventories supported Run views/Startup folders and Win32 app metadata. Actual WPF displayed 7 startup entries and 354 Win32 applications. Existing startup entries/app files were NOT modified. Direct normal-user changes only touch existing recognized HKCU 64-bit REG_BINARY StartupApproved Run state; no Run command/key/shortcut/service deletion or execution. Protected/system/unknown sources remain read-only with fixed Windows Settings fallback. Exact original bytes and command hash persist in the existing protected journal; restore requires current state/command still match. StartupApproved is a private Windows format, not an official cross-version API guarantee.
- Windows Refresh stays the shared future one-button entry. Existing action/result methods are integration points; saved automatic policy and common auto-run progress remain next work. No inert Smart Optimize button or duplicate engine was added.

Evidence and limits:
- A real installed Release WPF CheckHealth completed after owner-confirmed UAC: DISM 10.0.22621.2792, image 10.0.22631.6199, 'No component store corruption detected.' and 'The operation completed successfully.' Protected history was read back in the app with Completed, Exit=0, Restart=False. The helper and DISM were absent afterward, then the UI/collector closed normally. This quick stored-health check is NOT ScanHealth or proof the whole system is healthy.
- Earlier helper pipe failures were retained as review-required journal entries, not hidden. The one-byte enum handshake replaced the failing line protocol; error delivery and helper exit details were improved. The restricted Codex-launched app was denied by journal trust before tool execution; owner Explorer launch is the qualified normal context. No ACL/security weakening or automated UAC approval.
- The actual successful runtime DLL was 99F61D35B41C15B3B0232BA7C106525A3E7193B8FE56065BCCE0ADA1CEE06968. The delivered build adds only a startup REG_BINARY kind guard/test and whitespace cleanup afterward; its Repair behavior is unchanged. Delivery SHA is recorded below/in the artifact receipt.
- Startup disable/readback/restore was exercised through real registry APIs only in a newly randomized Software/Nexalyt.Tests/Startup-* namespace, with durable isolated journals. Original command/type and all 12 state bytes were preserved/restored. Changed targets, wrong value kind and journal-before-effect failure were refused. This is synthetic startup metadata, not a real existing app or a logon/reboot qualification.
- No RestoreHealth, SFC repair or long ScanHealth/verifyonly run was performed on the healthy machine to manufacture evidence. UAC refusal, non-English output, restart and corrupt-image branches have implementation/supplied-output checks, not all real runtime cases. Store StartupTask/tasks/services, missing/unknown approval formats and all Windows versions are not covered. Publisher version metadata is informative, not certificate attestation. No performance improvement, 200 MiB budget or endurance PASS is claimed.
- Release: 0 warnings/errors; broad regression 1,055/1,055 before the runtime handshake correction; final focused related suite 20/20 after the correction/metadata guard. Repository preflight: 259 source files. Evidence folder: artifacts/phase04-repair-startup-20261127 (repair-ui-result.json, startup-ui-result.json, regression.trx, delivered-focused.trx and deployment receipts). Failed attempts remain intact.

Next: qualify the remaining Repair operations when genuinely needed/user-selected, then implement the saved safe Auto Maintenance profile on Windows Refresh using these same actions and existing Cleaner; retain separate confirmation for high-risk operations. Phase 04 is not Conditional Complete.
Delivered DLL SHA-256: B5339B2CEB3CBE09037BDEE136CA4696612FAA71A400ECC2CDFA60B0ECC93EBE

## Phase 04 — Windows Refresh / Auto Maintenance, 2026-11-27

Continues 8a5b6b8 on feature/phase-04-safe-maintenance. Phase 04 remains In Progress. The five groups, accepted Diagnostics/Gaming Lab and Phase 01–03 tags stay intact. No push/tag, new collector/dependency, privileged automatic task, Phase 05 tweak or second cleaner/orchestration framework.

Implemented product flow:
- Windows Refresh is the only one-button Auto Maintenance entry. The existing five sections stay; cleanup-only toolbar/KPIs are hidden on Refresh. One primary Start, safe Stop, compact inline scope editor, four steps, plain result and expandable details. Save/start do not show a confirmation popup or navigate between tabs. Invalid scope/history is shown inline and mutations remain locked.
- Default scope is inspection only. Explicitly enabling and saving Temp permission authorizes only top-level account-Temp .tmp/.temp files with LastWrite at least 30 days old, maximum 40 files / 256 MiB per run. Age is not proof the application no longer needs a file: the inline editor explains permanent deletion/no Undo before the user saves the grant. No initial grant is inferred from earlier manual-cleanup consent or the general Start button.
- Existing MaintenanceInspection is shared, with an automatic candidate predicate so large unrelated caches do not crowd eligible files out of its bounded candidate list. Existing SafeCleaner preview/held-handle execution performs deletion; no pathname/recursive delete executor was added. Automatic scope and cumulative byte limit are checked again inside Cleaner. The exact saved revision is checked again while holding the existing global journal lock, before effects; changed/untrusted/locked files stay.
- Bin, NVIDIA cache, DISM/SFC and startup stay excluded from this automatic scope. Existing separate user-confirmed tools still work. No UAC, forced restart, game-cache cleanup, service/Defender/Update/network change or background scheduling is introduced by Auto Maintenance.
- Saved scope uses the existing DPAPI CurrentUser maintenance journal, not another settings/history system. An ordered persisted generation under the global lock selects the latest permission independently of wall clock. Interrupted configuration cannot silently fall back to an older deletion grant; explicit resave can supersede a valid interrupted generation. Unknown/corrupt scope fails closed. Ordinary history shows a readable scope description; typed policy reads retain protected original data.
- Scanner/plan limits and cancellation remain bounded. Stop is cooperative between filesystem operations; completed effects are retained in partial/cancelled reports. Per-file intent/result uses existing pre-effect Cleaner history; the run summary is written after Cleaner releases its journal lock. A failed summary is unverified, never success. Skipped/partial/failure/cancel states remain distinct; known deleted logical/allocation bytes are not presented as an attributed whole-volume free-space increase. Manual file selection is invalidated after Auto removes files.

Evidence:
- Actual installed WPF, opened normally through Explorer: saved AllowTemp=false (generation 1), pressed Start once, stayed on Refresh, no automatic popup or tab change. Observed 1,660 real Temp entries. Inspection honestly reported Partial (skips/bounds); cleanup skipped for lack of grant, deleted 0 files / 0 bytes. Protected configuration and Auto Maintenance Partial summary were read back in History. App/collector closed normally. The Codex-launched restricted context remained denied by the existing journal guard; no trust/ACL weakening was used.
- Deletion branch used only newly owned independent synthetic Temp data through the same pipeline and actual native held-file deletion: Completed removed 2 files / 1,056,768 logical bytes, kept recent/cache/unselected data. Changed-after-preview case removed only the other 8,192-byte file and returned Partial. Cancel-before-scan, scope revocation immediately before execution, no candidates, blocked journal, interrupted grant and candidate collection among larger unrelated files were checked. No real Temp/Bin/NVIDIA cache/user application was deleted or modified for testing.
- Release build: 0 warnings/errors. Broad regression: 1,063/1,063; final related suite: 29/29 after stage/history presentation refinements. Manifest/preflight: 262 source files. No long-run, reboot, filesystem/Windows/DPI matrix or CPU/RAM budget PASS claim. No performance gain is inferred from cleanup.
- Evidence: artifacts/phase04-auto-maintenance-20261127/{actual-ui-result.json,regression.trx,final-related.trx,delivered-deployment.json,delivered-update-result.txt,checksums.json}. Actual UI-tested DLL: 49E12DE535C5E1ADA455F68911E6DB8A1163B9C98E0839C3638F6CFF9FBC477A. Final build adds precise skipped/failure stage display, friendly profile-history text and stale manual-selection invalidation; scope and default read-only path are unchanged.

Limits/next: automatic maintenance currently covers inspection and this narrow optional Temp scope, not every Windows issue. Existing scan/journal quotas remain; unsupported locations are skipped and quota/trust errors stop safely. Actual deleting usage on existing user Temp is deliberately unqualified; only owned fixtures exercised effects. Review this increment, then qualify remaining Phase 04 tools when needed and extend the same saved-policy flow only with explicit task-specific consent. Smart Optimize RAM/tweaks/services/power remain Phase 05. Phase 04 is not Conditional Complete.
Delivered Auto Maintenance DLL SHA-256: 70D1355B91C922FFCF30E3EC838C00B780F8D33E86C3F2F927FBD3E53E3BFE73


## Phase 04 v1 — Conditional Complete · 2026-11-27

The owner accepted the four UI refinements and authorized conditional closure after the focused Release review. UI-only commit: `4cad91c`; maintenance action backends are unchanged from `af95067`. Five existing tabs and the original shell/navigation remain; Advanced Optimization stays disabled for Phase 05. No new history page, action engine, automatic risky task, health score or performance promise was added.

Final installed Release review (Asia/Saigon, approximately 13:29–13:31):

- Windows Refresh used the already saved inspection-only profile. It observed 1,386 Temp files, truthfully returned Partial and skipped deletion because no grant was present. Deleted 0 files / 0 bytes; the new protected result was reopened through the History button.
- Safe Cleaner read real metadata: 1,386 observed files, 568.38 MiB footprint, 6.57 MiB older than seven days and 163.89 GiB available. Partial scope is not a whole-machine total or reclaimed capacity. No file was selected/deleted. Recycle Bin query reported two items / 313 MiB on C:, without invoking Empty. NVIDIA deletion remains separately confirmed and not exercised on real cache.
- Startup/App Manager loaded seven startup entries and 354 Win32 applications. Earlier UI selection checks confirmed supported HKCU toggle availability versus unsupported read-only entries; this review made no startup or uninstall changes.
- Repair retained the five fixed DISM/SFC choices, contextual check/repair warning, original output, separate confirmation/UAC and no forced servicing cancel. Current output remained “Chưa chạy công cụ Windows.” Prior actual CheckHealth evidence remains valid; no deep check/repair was run solely for closure.
- The app closed normally; UI/collector/relay processes were absent afterwards. Existing inherited monitoring guard/timeouts and resource-budget limits are not claimed resolved by this review.
- Final Release build had zero warnings/errors. The related existing regression suite passed 32/32 (0 failed, 0 skipped); effects were exercised only on isolated fixture data. Repository/source-manifest preflight passed for 263 source files, including the new handoff document. No new performance or endurance PASS is implied.

Delivered assembly SHA-256: `DE61D8F424B49BDDBA25DCFFE96B6757BA62DD14E2C0CB5483869DFB50CE6EBC`. Collector/GPU catalogs were preserved. Evidence: `artifacts/phase04-final-closure-20261127/` (actual-final-review.json, phase04-final-related.trx, four original screenshots); earlier effect/CheckHealth/Startup fixture evidence remains in its original artifact directories. The original full UI reference bundle remains unchanged.

Open conditions: existing-user-data deletion qualification (Temp/Bin/NVIDIA), actual deeper DISM/SFC repair and post-repair verification, startup re-logon/reboot and broader source support, long-run/Windows/filesystem/DPI/accessibility/resource testing, journal/scanner quotas and normal-account trust restrictions. No blanket Undo: permanent deletion/repair cannot be promised reversible; startup restore requires the recorded exact state. These are disclosed conditions, not backend fixture results promoted to real-world qualification. Broader automation would require task-specific saved consent; v1 automatically covers only the narrow optional Temp scope. Phase 05 RAM/tweaks/services/power remain unimplemented and disabled. No push; existing Phase 01–03 tags retained.


## Phase 05A — Deep Storage Analyzer implementation · 2026-11-27

Owner placement decision: new main/sidebar item **Tối ưu chuyên sâu**, immediately after **Dọn dẹp & Tối ưu**. Existing Phase 04 UI, five tabs, Auto Maintenance grant and all previous tags are preserved. The new page shares the MaintenanceViewModel lifecycle, cancellation/busy gating, Safe Cleaner and History; it does not create a second cleanup or automatic optimization engine. Future Smart Optimize still extends the existing Refresh task flow, not another runner.

Implemented: select multiple local fixed/removable drives or one folder; metadata-only traversal; top 200 files and 200 directories; sortable sizes, category/path filtering and reasons; explicit source/time/coverage/partial/cancelled state. Default scan budget 3 minutes, choices 10/30 minutes; hard 10-million-entry/depth-128 guards and cooperative cancellation. Protected/link/offline/system paths are not selectable for deletion; directories are inspection-only. Review may be personal/game data and requires explicit selection/preview/permanent-delete confirmation. Recommended/Safe apply only to recognized older account Temp candidates, not an unconditional safety guarantee. Existing executor rechecks identity/ACL/attributes/length/times and single-use plan before effects; local fixed NTFS normal-account deletion only. No new native imports, driver, Admin scan or content read.

Evidence: Release build 0 warnings/errors; existing plus new related/dashboard/navigation tests 53/53 on the matching development build. Owned-fixture deletion removed only the selected synthetic 32 KiB file through the shared executor and protected journal; changed/protected files were preserved. EXE UI initially exposed a static WPF resource-load crash; fixed with deferred shared styles and a page-construction regression, then verified on actual EXE. Real UI selected the owned four-file fixture (10,486,823 logical bytes); hashes unchanged. A real C: read-only scan was cancelled after 8.2 seconds with 125,010 files / approximately 121.8 GiB observed and 26 skipped items/regions; not a complete C: inventory, freeable capacity or physical allocation. Folder ranking was checked; no real file was selected or deleted. Evidence under `artifacts/phase05a-deep-storage-20261127/`; unpolished intermediate screenshots are historical, final skin update is separately identified by install-final-result.txt.

Limits: this short review does not qualify full multi-drive completion, 30-minute runs, device/filesystem/DPI matrix or CPU/RAM budget. Logical sizes can double count hard links; parent/child directories overlap. No atomic read snapshot or race-free metadata claim; deletion retains held-handle checks. Only the largest retained rows are searchable/selectable, up to 40 files per plan; no recursive folder deletion, recycle recovery, content/duplicate scan, shared-component ownership inference or automatic Deep Storage deletion. Full diagnostics/service/tweak/uninstaller work remains 05B–05E, not counted delivered. Source API references and detailed scope are in the 05A note. Phase 05 remains In Progress, no tag/push.

## Phase 05B — evidence-led Uninstaller increment · 2026-11-27

Added a real Gỡ ứng dụng chuyên sâu tool next to Deep Storage within the separate advanced sidebar section. Reuses Win32 inventory, the existing fixed Installed Apps navigation, Deep Storage metadata scan, held-handle SafeCleaner and protected History. Tracks source registration/InstallLocation before removal and checks the exact original Uninstall key afterward; missing DisplayName/partial inventory is not proof of removal. No UninstallString, command injection, Win32_Product or arbitrary script execution.

Files/folders/Registry are separate. File candidates require observed unchanged metadata, absent original registration, non-overlapping supported inventory and explicit preview/confirmation; protected files and directories are not deleted. New Registry option is deliberately specific: one selected, unchanged HKCU App Paths default value, exact executable correlation plus before/after evidence and missing executable. Other values, keys/subtrees and HKLM are untouched. Original value/type and fingerprints are saved before effect in MaintenanceJournal; restore refuses changed state or an existing default. It does not claim broad Revo-equivalent residue coverage or universal Undo.

Verification: Release build 0 warnings/errors, 62 related regressions passed. Owned file and isolated HKCU GUID fixtures verify changed/overlapping/partial/cancelled/expired cases, exact default deletion, preserved named values, journal/readback and conditional restore. First real row selection exposed a binding recursion crash; repaired and rechecked on installed Release. Final actual flow loaded 381 source registrations, selected and snapshotted Android SDK Platform-Tools, then rechecked while still installed: 14 files / 17.05 MiB logical observed, 0 skipped; UI correctly reported still registered and disabled cleanup. No installed application, real App Paths entry or user file was removed. Normal Close left no Nexalyt/collector/relay process in subsequent enumeration. SHA-256 `3690D095BB7696599EE1401E59FDA07158DD2A0CDA693A75D1519C0FC8D9C217`. Evidence: `artifacts/phase05b-uninstaller-20261127/`; scope/remaining conditions: [PHASE05B-UNINSTALLER](docs/PHASE05B-UNINSTALLER.md).

Phase 05 remains In Progress. No real vendor uninstall/deep residue cleanup, full Registry coverage, MSI/Store/private app ownership, broader compatibility or CPU/RAM qualification is inferred. Existing Phase 01–04 tags unchanged; no Phase 05 tag/push. Continue 05B coverage if owner prioritizes it, then 05C–05E in the accepted order.

## Phase 05B — deep Registry / HKLM extension · 2026-11-27

Bounded HKCU/HKLM 32/64-bit discovery now retains exact InstallLocation references and separates coverage gaps from actual candidate values. A selected unchanged leaf value can pass preview/explicit confirmation, protected backup-before-commit, readback and conditional restore. Surviving or unreadable referenced paths, incomplete inventory, overlapping roots, changed state and system/shared scopes remain readonly. No name-based deletion, real-app subtree/ACL/service changes or automatic uninstall.

The normal UI uses a hidden, one-operation UAC helper for HKLM with protected installed executable, parent/client/server PID/session/account binding and fixed allowed fields. No arbitrary commands. Latest behavior-verified Release: E8D2A2C62D77729A0845E9E3FA7FBB2692675616D62452A7C008673AEFEEAF55. Actual owned-HKLM trial deleted/restored its exact value, preserved control, removed its own GUID leaf and confirmed helper exit 0 (409 ms transaction, not a general overhead claim). Real UI loaded 381 source registrations and found two HKLM Git references, with 85 separately disclosed coverage records; still-installed Git correctly stayed readonly. Normal Close left no app/collector/relay. No real app removal or residue mutation was performed. Related rebuilt suite 70 passed; source preflight 279 files. Broad verify stopped at formatting violations including unchanged files; no full-gate PASS is claimed. See PHASE05B-UNINSTALLER.md and artifacts/phase05b-hklm-20261127.

05B and Phase 05 remain In Progress: real vendor uninstall/cleanup, broad Registry/MSI/Store coverage and compatibility/resource qualification are not closed. No new tag or push; Phase 01–04 refs retained.

Final delivery hash: 5E0753E462ACE2F0D22AA729E2CB2717524EBC369357A7FC9C57784663A9CA62; exact-build owned HKLM transaction 372 ms, helper exit 0. Full-suite attempt 1,082/1,083, zero skipped: unchanged 05A Temp-classification test mismatches the runner Temp override; full verification remains non-PASS alongside unrelated formatting debt. No cleanup policy weakened. Details are in the 05B note.

## Phase 05B — selected-file recovery extension · 2026-11-27

Owner-approved protected file recovery is implemented on top of SafeCleaner: exclusive held source, preview match, named-stream refusal, DPAPI CurrentUser backup/readback before effect, existing journal receipts and CreateNew restore with parent identity/hash/no-overwrite checks. UI exposes file recovery choices alongside selected Registry recoveries. Unsupported sizes/streams/quota keep source files; no fallback to permanent deletion. Defaults for Phase 04 and Auto Maintenance remain unchanged. Supported bounds and conditional recovery limits are in PHASE05B-UNINSTALLER.md.

Release UI SHA-256 672DF6E6840694F582992EF4BB5397FAC23E98C7F911AF3313B2E43F4FA902A8. Normal Explorer installed the isolated NXU Trial App and the real UI read 383 source registrations, selected the trial and recorded its before-removal state. Actual uninstall/cleanup/restore is pending confirmation at the UI deletion step; no end-to-end success is claimed. Related owned tests plus full suite 1087/1087 passed, zero skipped; source preflight 281 files. No real user app changed. Phase 05B/05 remain In Progress; no new tag/push.

## Phase 05B — actual owned uninstall / cleanup / recovery verified · 2026-11-27

Real normal-user WPF flow on 672DF6E6840694F582992EF4BB5397FAC23E98C7F911AF3313B2E43F4FA902A8: self-authored NXU Trial App uninstalled through its own Explorer-launched uninstaller; Nexalyt recorded before/post state, previewed and backed up/deleted residue.bin, restored it, then individually deleted/restored the approved HKCU/HKLM Executable values (HKLM UAC helper). Independent normal-context report AllConfirmed=true: 8,192-byte original hash and last-write ticks restored, both registry values/control strings match, control.txt untouched, original payload/Uninstall registration absent. Normal Close followed by process inventory left no app/helper/collector/relay. Only owned trial data was changed; no real user app was operated on. The combined UI flow overran the five-minute trial budget (about seven minutes); recorded honestly, no endurance claim.

UI-only corrected recoverable-confirmation labels/dark selectors delivered as CF95C383BEEA46CF0D1D663A8093EB19D045B64A1C5BEDC3EBEEE729376DB8DA, Release zero warnings/errors. Backend suite 1087/1087, source preflight 281. Exact report/screenshots: artifacts/phase05b-owned-app-20261127/verified-end-state.json. 05B remains In Progress for declared broader coverage/recovery/compatibility limits; no closure/tag/push. See PHASE05B-UNINSTALLER.md.

## Phase 05B v1 — Conditional Complete within supported scope · 2026-11-27

Protected file recovery now uses authenticated DPAPI 1 MiB blocks and full verification before deletion; legacy backups still restore. Removed whole-file RAM/8 MiB and 64 MiB plan ceilings; explicit 4 GiB encrypted-store/plan budget, 200 entries and 256 MiB free reserve remain. No permanent-delete fallback, overwrite, silent backup purge or net-space promise. Registry same-leaf continuation accepts only exact verified Nexalyt transitions; multiple selected values restore newest first with unchanged controls. UI uses existing history/consent/UAC, no new engine/import/dependency.

Release DLL BBBED34DF614808B5EBD162DAC039743E00B9898AF7BF80E0846284CF1564BF1 was exercised on a fresh owned installed app: record → own external uninstall → preview/delete backed-up 65 MiB residue → restore through WPF. Independent normal-user verifier AllConfirmed=true, matching original hash/time, controls intact, payload/Uninstall entry absent and normal process cleanup. Actual UI took about six minutes, exceeding the five-minute test budget; not a performance qualification. Native owned-HKCU tests verify two values in one leaf and reverse-order recovery; earlier actual HKLM evidence retained, not mislabelled as this trial. Full suite 1090/1090, no skips; Release zero warnings/errors; source preflight 281 files. Artifacts and precise limitations: docs/PHASE05B-UNINSTALLER.md, artifacts/phase05b-streaming-20261127.

05B v1 Conditional Complete covers selected regular files and correlated selected Registry values, not universal Revo parity or arbitrary shared/COM/private settings deletion. Vendor/Store/MSI breadth, very large-file/quota/resource/endurance/Windows coverage and persisted pre-uninstall snapshots remain qualification limits. Phase 05 remains In Progress; no 05C implementation, new tag or push. Phase 01–04 tags unchanged.

## Phase 05C — Services & Autoruns first functional delivery · 2026-11-27

Local SCM service inspection, explicit selected start-type preview and state-matched recovery are implemented in the existing advanced tools area. Normal UI + hidden authenticated same-EXE UAC helper; one start-type field, protected targets/complex or running services readonly. No service start/stop/create/delete/driver/security executor. Original state and interrupted-operation recovery use the existing DPAPI MaintenanceJournal/History. Cân bằng/Gaming are advisory; Expert permits one eligible selected change, no bulk disable/FPS promise. Autoruns adds bounded RunOnce inspection to existing Run/Startup sources and reuses the qualified HKCU approval toggle/restore; other mutations remain readonly.

Actual user-Explorer-launched Release trial on 6FB2DBFABD852A484E20BA13CE26B1A00A6580FB06C36045822515B0D856BD83 changed only a fresh owned inert stopped service Manual→Disabled→Manual, same original configuration, State=Stopped, both helper exits/readbacks required. Report Completed (601 ms transaction, excludes startup; not a general overhead claim). Exact owned service removed after independent configuration verification; original app/services unchanged. The owner closed the UI before final deployment; no app/helper/collector/relay remained. Final installed/source Release F84EA58131B3C48189CB3BDF25A128732542C918EE62D96D7EC16BF4E56F382F adds only per-service readonly access-error isolation. Release zero warnings/errors; full suite 1096/1096 before that read-only catch adjustment, final related regressions 16/16; source/native preflight 289 files. Failure evidence retained, not full verify PASS.

05C remains In Progress: inner-page actual UI/inventory review was interrupted by user-input detection; a tool-context SCM read was denied and is not successful inventory evidence. Scheduled Tasks, broader safe autorun mutation, Start/Stop, complex service plans and executing profiles remain next work. No new tags/push or Phase 05 closure. Details and exact evidence: docs/PHASE05C-SERVICES-AUTORUNS.md and artifacts/phase05c-services-20261127.

## Phase 05C — verified runtime controls and Scheduled Tasks · 2026-11-27

Added confirmed per-service Start/Stop, direct dependency/dependent prechecks, unchanged trigger-definition verification and current-user least-privilege Scheduled Task Enabled toggle/recovery, using existing UAC/history. Exact installed Release `90EA0C7F0051DC10265C90B6F175C8D59F73E6C3EBDCBD33C3C5D69F1D9EED32` completed the owned A/B service and task trial; normal UI review read 318 services/13 gaps, 177 task definitions/0 gaps and 7 Autoruns entries. Actual cleanup independently confirms no owned service/task/helper remains. Failed root-path/XML-formatting checks were corrected and retained as failed evidence. No real user item was mutated.

05C remains In Progress overall: profile execution and broader unsupported autorun/service/task categories are not silently counted complete. Current-source Release build/preflight and final related regressions passed; full 1100-case suite preceded the final XML comparison fix, followed by exact-build real qualification. Review still displayed a Live worker-stop warning; current scope does not qualify or change Phase 01 Live. Existing Phase 01–04 tags preserved; no Phase 05 close/tag/push. See docs/PHASE05C-SERVICES-AUTORUNS.md and artifacts/phase05c-completion-20261127 for actual reports/screenshots and limits.

## Phase 05C v1 — Conditional Complete in supported scope · 2026-11-27

Balanced/Gaming now save explicit user-selected service plans, perform fresh previews, apply through existing per-operation UAC/history, report partial/cancelled/unverified outcomes and recover the latest pending run in reverse dependency order. Real owned A/B profile trial verified saved reload, startup-type recovery, ordered Stop/Start and unchanged trigger. Existing service/task/autorun safety limits remain visible; no automatic Windows-service disable list or performance promise.

The Live warning was reproduced at Pause (exit -1, no CPU-guard evidence), fixed by aligning parent normal-shutdown grace with the existing worker disposal deadline inside the unchanged 5-second cleanup budget, and verified on Explorer-launched Release: Pause exit0/cleanup confirmed, Resume Ready, ordinary Close and zero remaining related processes. Two owned services were restored then removed; user services/tasks were untouched. Exact hashes, test qualification boundaries, screenshots and RAM limits are in docs/PHASE05C-SERVICES-AUTORUNS.md and artifacts/phase05c-profiles-20261127. Phase 05 remains In Progress; 05D Tweaks & Performance is next. Phase 01–04 tags preserved; no new tag/push.

## Phase 05 — owner-approved UI and functional-depth increment, 2026-11-28

Phase 05 stays In Progress; no new phase tag, push or change to Phase 01–04 tags.
Owner accepted the UI; its scoped milestone is 5bdf5c0. This increment preserves
those workspaces and improves supported function instead of another redesign.

- Tuning expands from 16 to 38 fixed typed HKCU preferences and 6 to 10 AC power
  parameters. Explicit multi-value/string choices and exact original REG_SZ
  recovery replace binary-only assumptions. Fixed Settings navigation, truthful
  state labels and accent-insensitive search are functional, not mock toggles.
  The old developer CPU trial proposal no longer appears in product Verification.
- Uninstaller now persists bounded before-removal metadata via the existing
  DPAPI CurrentUser journal. Reopen within the same 30-minute lifetime does not
  grant new deletion authority. Changed/expired/mixed/incomplete metadata is
  rejected; large continuation samples are reduced with retained counts disclosed.
  Existing selected-file/Registry backups, HKLM helper and per-target guards remain.
- Deep Storage folder navigation now uses the common protected Explorer helper,
  local source validation and one argument without shell/elevation. No folder
  deletion, new collector, privileged helper, general script runtime or new engine.
- Release: zero warnings/errors. Broad regression 1,115/1,115 before final bounded
  encoding/navigation/filter refinements; final focused suites passed 5/5, 3/3
  and 2/2 for those changes. The optional owned-inactive-plan trial was not run
  without setup/consent; no new real Windows setting was changed.
- Actual read-only control read 38 preferences (35 writer-admitted; three remain
  readonly) and all 10 power options in 1.53 seconds; active plan unchanged.
  Installed WPF showed the real list, typed keyboard state and working unaccented
  Vietnamese search with its placeholder correctly hidden. Owned fixtures exercised
  writes/recovery and checkpoint reload; they do not prove every runtime effect.

Detailed module scope, sources/evidence and genuine gaps are in
[PHASE05-FUNCTIONAL-REVIEW](docs/PHASE05-FUNCTIONAL-REVIEW.md). Still absent rather
than labelled complete: broad HKLM policy tweaks, per-app GPU tuning and editable
DC power values. Broader vendor/app/autorun coverage and cross-Windows/OEM effects
remain conditional. No Phase 05 closure or transition to deepening Phase 04 yet.

Delivered Release UI DLL SHA-256: 839ED5D590A918889D644BC4B1156556553C629232AE21AD7BF352677E8AEA4D. Installed file matched after backup/replacement; telemetry/collector files were preserved. The last WPF filter observation preceded only checkpoint sample-size reporting refinements, whose exact-source owned tests passed.

## Phase 05 follow-up: DC channel, 2026-11-28

The fixed Power Plan editor now exposes 10 AC and 10 DC choices using the same
GUIDs and executor. Receipt SettingId determines the source; no new receipt fields
or change to legacy AC fingerprints. DC masks only DC in fingerprints and full-plan
verification, preserves AC, validates the selected channel and its CPU min/max,
uses fixed /setdcvalueindex and restores the original selected value. Preview and
restore confirmations identify the source. No automatic profile adds DC permission.
Release build passed; 10 tuning tests passed, including supplied DC parser/masking,
untouched-AC checks and invalid-target rejection. No actual plan was changed or
owned plan created. Runtime DC apply/restore remains unqualified.

HKLM tweaks and per-application GPU editing are NOT implemented by this DC
increment. They remain active follow-up scope; Phase 05 stays In Progress, no tag/push.

## HKLM and per-application GPU increment — 2026-11-28

Implemented supported function; Phase 05 remains In Progress, no tag/push.
- HKLM: fixed LongPathsEnabled and HiberbootEnabled entries in the approved tweak
  table. Both are explicit Expert choices, not default presets. Existing keys only,
  protected machine ancestors and the same strict snapshot/value checks. Optional
  installed UAC helper authenticates parent PID/start/session/image and pipe peer,
  accepts only fixed catalog IDs, prepares without writing, waits for durable
  original/Started + COMMIT, then verifies value and exit; parent reads back again.
  Cancellation/timeout/error is not Completed. No arbitrary path, command, key
  creation/deletion, ACL/Defender/service change or automatic reboot.
- GPU: one compact existing-page entry for choosing a local .exe and Windows
  default/power-saving/high-performance preference. Normal user only, no driver
  tuning/injection/application execution. Known per-user string format only; edits
  just the exact GpuPreference field and preserves other fields/order, including
  similarly named fields. Duplicate/unknown GPU tokens/types/formats are refused.
  Preview/confirmation, protected journal, exact original string/absence restore,
  executable SHA-256 and configuration conflict/readback checks are implemented.
  No key creation; Windows Graphics Settings is the supported fallback. Changes
  made manually there are external/unverified, not covered by Nexalyt Undo.
- Bounds: 256 MiB executable hash budget, 1,024 values/key, 2,048-char known string
  and 2,800-char receipt. No always-on polling. Unknown/changed/untrusted targets
  remain untouched. Registry compare/read/write is not an atomic CAS against other
  programs; same-account/admin interference remains outside a zero-race guarantee.
- Test scope: GPU value create/change/exact restore/conflict/app-change cases use
  a newly created HKCU fixture and a fake .exe byte file (never executed). Existing
  catalog roundtrip includes machine definitions on an owned HKCU fixture; it is
  NOT actual HKLM/UAC qualification. No real Windows preference/app/driver changed.
  UAC helper handshake/refusal/cleanup and real GPU selection effect still require
  a separately scoped owned-HKLM/real-app trial. No actual helper exit is claimed.
- Release builds passed, zero warnings/errors. Broad regression: 1,121 passed after
  extending the fixed URI test for Graphics Settings. Final targeted suite: 14
  passed after the exact-field preservation/bounds fix. Earlier URI test failure
  retained. One optional owned Power Plan test excluded without its setup.
- New GPU schema is a compatibility implementation, not a published stable setter
  API. Opening another app's exe only hashes/inspects it; GPU effectiveness must be
  checked after user restarts that app. No FPS, power-saving or hardware assignment
  claim follows from Registry readback alone.
Evidence: artifacts/phase05-machine-gpu-20261128. Existing UI stays; one local GPU
entry/dialog added. Source pins/manifest reviewed; no new native import/dependency.

## Owned HKLM/UAC and per-app GPU qualification — 2026-11-28

Owner authorized owned targets only; real Windows/app preferences stayed out of
scope. Installed Release DLL SHA-256:
51E7B1C1399F49AFA543736415D4FD000A19FD42E515CBF9F2AFF64959B0C479.

- Added explicit `--owned-machine-gpu-trial <GUID>` role, before normal UI/Live.
  It requires in-app confirmation and owner UAC, uses the same installed machine
  helper peer/account/PID/start/session/image authentication and ChangeCore, but
  only a fixed generated HKLM Software leaf. No arbitrary elevated path/command,
  ACL modification, production tweak key, power setting or driver operation.
  Original/control snapshots precede COMMIT; parent independently checks applied
  and restored states before permitting cleanup. Failures preserve evidence;
  matching self-applied state is restored in the helper finally block. It never
  blindly overwrites an external edit. Cleanup is nonrecursive on the owned leaf.
- First Explorer attempt stopped at JournalPlanInvalid before helper/GPU work.
  Fixed the trial fingerprint to the required 64-character hash. Failed report
  retained; next attempt used a new GUID (no reuse of the failed folder).
- Owner launched corrected Release via Explorer. Actual HKLM helper/UAC PASSED:
  generated LongPathsEnabled test value 0 -> 1 -> 0, exact original read back by
  parent and child, Keep control unchanged, own leaf removed. Held helper kernel
  exit code 0. Independent ordinary-user host readback confirms key absent and
  no Nexalyt process remains. Real LongPathsEnabled/HiberbootEnabled not changed.
- Actual production UserGpuPreferences writer PASSED for a copied Nexalyt.exe
  only, never executed: power-saving (1) and high-performance (2), persisted
  receipt reopened, original absence restored after each; all other preference
  names/types/values fingerprinted unchanged. Independent host readback confirms
  copied-exe value absent. Copy/source hashes match; executable retained with the
  local trial report for evidence. This is stronger than the previous fixture
  key test, but proves preference handling, not physical GPU or FPS effects.
- Build zero warnings/errors; final focused tests 14/14, no skips. Includes fixed
  trial leaf and rejected request guards without invoking Registry/UAC. Initial
  restricted-process fixture failures (access denied) retained; host-user rerun
  passed. Preflight 309 source files. No new dependency/native import, UI redesign
  or change to normal startup. Existing tags unchanged; Phase 05 stays In Progress.
- Limits: production Windows tweak locations/effect and per-game physical GPU
  assignment remain untested because they require separately scoped real changes.
  New helper UAC-refusal/disconnect/timeout paths were reviewed, not induced in this
  successful runtime. No blanket fault/compatibility qualification or speed claim.

Evidence: artifacts/phase05-owned-machine-gpu-20261128, corrected trial
`d964d79423af4bd08c5b681ab4453168`; independent-host-readback.json and
trial-id-v2-result.json. The earlier restricted readback had null GPU visibility;
use the separately retained host-user readback for actual HKCU verification.

## GPU/HKLM actual effect result — 2026-11-28

Owner-approved finite trial now demonstrates physical adapter selection for an
owned default-adapter D3D11 probe: default/Power Saving Intel UHD, High Performance
RTX 4060 Laptop GPU, restored default Intel UHD. GPU original absence and other
preferences verified. Real LongPathsEnabled 1 -> 0 -> 1 changed the same owned
370-character path from readable -> refused (error 3) -> readable. Exact original
DWORD 1 restored, both production journal operations Completed, no helper/probe
remaining; Fast Startup unchanged. Raw trial initially marked Unverified because
its classifier expected error 206; recovery succeeded and an independent read-only
post-restoration probe completed the evidence. Raw result retained, classifier
fixed/tested; no second configuration change was run. Release build clean, 15/15
focused tests; final installed DLL hash
4573CBAFF1952A80DFE75E687AC60B014A560B35D62631D794CFFF9E851A4994.
See docs/PHASE05D-TWEAKS-PERFORMANCE.md and evidence in
artifacts/phase05-real-gpu-hklm-20261128. This qualifies the stated probe/Win32
behavior, not all games, Fast Startup or an FPS benefit. Phase 05 stays In Progress;
no tag/push, existing UI and Phase 01-04 tags preserved.

## Phase 05 v1 final review — ready for owner decision (2026-11-28)

Approved UI and supported 05A–05E functions retained. Final review on installed
Release found and fixed direct sidebar History not loading durable maintenance
records after restart. The owner-Explorer launch then verified those records load
without first visiting maintenance; saved read-only scope/unchecked Temp persisted.
Read-only Smart Optimize run: 1,622 entries observed, Partial honestly disclosed,
zero deletion/configuration changes. Real inventories/AC/DC reads worked.

Two owned-only HKLM/GPU helper trials applied and restored originals, reopened
protected recovery history, retained control data, removed own keys/values and
confirmed helper exit0. Independent readback confirms cleanup. Both attempts
accepted UAC, so real UAC-decline/disconnect/timeout remain explicit unqualified
paths, not passing claims. No real Windows/app/service/task configuration changed
in this final review. Current LongPathsEnabled/Fast Startup stayed1.

Correct-build full regression 1,123/1,123 pass, zero skipped; initial product-build
three legacy hidden-history assertion failures retained and diagnosed, not removed.
After local History navigation fix: final product build clean and49 focused tests
pass; actual Explorer UI recheck completed. Optional inactive-plan mutation test
excluded without setup. No new real Power Plan or performance test.

Final installed DLL SHA-256:
DDFF0E5CB42427F3F865C672D16E3971B43B0FB7622BCBB0257C6A38BD03112B.
Current scope/conditions and evidence: docs/PHASE05-FUNCTIONAL-REVIEW.md and
artifacts/phase05-v1-final-review-20261128. Module summaries/README now distinguish
current scope from historical increments. Ready to present supported v1 for owner
Conditional Complete approval, not a100% universal optimization guarantee. Phase05
remains In Progress pending that decision; no tag/push, Phase01–04 tags unchanged.

## Owner acceptance — Phase 05 v1 Conditional Complete (2026-11-28)

The owner explicitly accepted the supported v1 scope, requested the completion tag
and preserved all existing tags/no push. Phase 05 v1 is now Conditional Complete;
this supersedes earlier pending/In Progress phase statuses, not evidence limits.
Canonical handoff: docs/PHASE05-HANDOFF.md. Functional source remains28acb26;
completion commit is documentation-only. Verified Release DLL SHA-256 remains
DDFF0E5CB42427F3F865C672D16E3971B43B0FB7622BCBB0257C6A38BD03112B.

Accepted conditions: actual UAC refusal/disconnect/timeout unqualified (both manual
attempts accepted); new DC effects and Fast Startup boot behavior untested; broad
Windows/OEM/game/driver/storage/ACL coverage and endurance/resource budgets open;
bounded storage/checkpoint/uninstall/autorun scopes; no universal Expert/Revo parity,
FPS gain, arbitrary tweaks or blanket Undo. Existing guards and per-action consent
remain mandatory. Historical failed evidence and correct-build test distinctions
remain intact. This is not Commercial Release acceptance.

Tag authorized: phase05-advanced-optimization-v1-conditional-complete at this
completion documentation commit. No Phase01–04 tag moved/deleted, no push.
Next active direction: return to Phase04 depth, preserving approved UI and shared
Cleaner/Repair/Startup/history/automation. Start by reviewing useful remaining
maintenance gaps with read-only/owned-fixture checks; no real destructive/repair/
system changes are authorized merely by closing Phase05. No Phase06 work starts.

## Phase04 maintenance depth resumed — 2026-11-28

In Progress beyond the frozen Phase04/05 v1 tags. Removed the obsolete disabled
Phase05 Maintenance tab (four remain); approved Refresh section/automation untouched.
Manual expanded Temp reuses DeepStorage traversal and SafeCleaner selected-file
execution, old supported Temp types only, explicit preview/confirmation and bounded
sample/Partial disclosure. Startup/App routes to existing Autoruns/Uninstaller,
with lazy-loading/sidebar fixes. Repair now has task-specific result/next-step
interpretation and parent/PID/session/pipe-server authenticated fixed-task helper.
No new native import/collector/second engine. UI changes are local controls only.

Release build clean,29focused tests pass; real owned-fixture32KiB deletion with
controls/history verified. Actual UI read-only expanded Temp and shared navigation
worked; no existing file/app/startup/service/configuration or Windows servicing
was changed. Real updated Repair helper/UAC and repair efficacy remain unqualified;
CheckHealth-only qualification is next, subject to the separately explained scope.
Refresh deepening remains deferred by owner. See docs/PHASE04-HANDOFF.md and
artifacts/phase04-depth-20261128. Final installed DLL hash
863357890A9C5C5CF23E49436E6660CFBA36A6754F41513B2C0B5B2A827D8E6F.
No new tag/push; existing tags must remain byte-identical.

## Phase04 CheckHealth qualification — 2026-11-28

Installed authenticated helper completed the explicitly authorized CheckHealth-only
run: DISM exit0, no recorded component-store corruption, Restart=False, saved
Completed history; helper/DISM exited normally. This is not an overall health
certificate or repair qualification. Cleaner read-only3,469files/1.31GiB Partial
with nothing selected/deleted; Startup7entries/354Win32 registrations and shared
Autoruns navigation verified.29related owned-fixture tests passed. No code change
or rebuild needed; Refresh deferred, existing tags preserved, no push. Details in
docs/PHASE04-HANDOFF.md and artifacts/phase04-depth-20261128.

## Phase04 remaining functional gaps fixed — 2026-11-28

Expanded manual Temp now filters supported old candidates before shared top200
retention while preserving full observed totals; unrelated large files no longer
hide a small eligible file. Apps navigation carries exact hive/view/EntryId to the
existing Uninstaller, without starting uninstall or residue work. Repair classifies
common access/busy/source/package failures with specific conservative next steps.
UI layout, Auto/Refresh, default Phase05 scans and fixed helper commands unchanged.
Product Release zero warnings/errors;45related owned-fixture/supplied-output tests
pass, source preflight311files passes. Installed DLL69F9875E5AC4586514F55D0234FE33C56BA56569B51C18FDEA371453561CA2FA;
real Explorer-launched app selection handoff verified read-only. No real data or
Windows configuration changed and no servicing run this increment. Existing scope/
platform/failure/recovery limits remain; details in docs/PHASE04-HANDOFF.md.
Refresh deferred; no new phase close/tag/push.

## Phase04 Windows Refresh extended — 2026-11-28

Smart Optimize now coordinates optional Windows integrity checks/conditional repair
through the existing fixed DISM/SFC helper. Schema3 saves explicit inspection/repair
scope, retaining old profiles without new grants; per-run confirmation precedes
all actions. Measured corruption plus explicit repair consent is required, followed
by recheck. Cancellation/restart prevents next task, no forced servicing kill or
automatic reboot. Existing Temp bounds and approved UI layout retained; one compact
options expander added. BAT files reviewed, never executed; no generic network/
Update/service/Installer/Recent cleanup imported.26focused tests pass on owned data
and supplied servicing output; product Release zero warnings/errors; source checks
pass. Installed DLLCC65901E5A6A5D619249AF292ABBB7C9F760C80448A94688509CFC2E1FC10FB2.
New integrated servicing/real repair/restart efficacy not runtime qualified; no
real cleanup/Windows changes performed. Not a reset-equivalent or universal fix.
See docs/PHASE04-HANDOFF.md; tags preserved, no phase close/new tag/push.

## Phase04 one-button Refresh UX — 2026-11-28

Main CTA now prepares standard Temp+Windows-integrity/conditional-repair maintenance
without configuration setup, requiring one explicit per-run scope acceptance before
saving authority/executing. Existing custom profiles are collapsed and have their
own explicit Run action; standard mode excludes power/services/autoruns/uninstall.
Existing Smart Optimize executor/history/helpers reused.27related tests pass on
owned files and supplied repair output; Release build clean and deployed. Real
integrated servicing not run; no reset-equivalent/zero-error/performance guarantee.
Tag baseline unchanged; no push/new tag. Details:docs/PHASE04-HANDOFF.md.

## Phase04 real one-button maintenance verified — 2026-11-28

Owner-approved installed Release ran fresh ScanHealth then SFC /verifyonly through
existing helpers in116.54s. Both exit0/no corruption; no repair or restart requested.
Temp observed1,646files Partial,0eligible automatic candidates,0deleted/0bytes
reclaimed; aggregate Partial correctly reflects incomplete inventory. Durable
profile/task/aggregate journals verified; helpers/DISM/SFC all exited normally.
Actual run used221F9205...; final display/report-only fixes bound DISM live output
and separate Windows completion from Temp Partial. Final installed hash
1755460E79FE493F45E4E6EA0EC41746BF3AAB65493CACF27287C317B1BA55BE.
Release clean,27focused tests pass. No repeated real servicing run or claimed
performance gain/reset equivalence; actual corruption repair remains unqualified.
See docs/PHASE04-HANDOFF.md; tags preserved, no push/new tag.

## Phase04 Diagnostics-aware and nested-Temp Refresh — 2026-11-28

Refresh now reuses existing Diagnostics rules/fresh metric cards and bounded event
reader/cache for advisory problem/evidence/action/retest guidance. Results/history
disclose missing data, and findings never grant extra change authority. Schema4
requires explicit new permission for nested Temp; old profiles stay narrow. Uses
DeepStorage traversal plus held SafeCleaner execution,40files/256MiB,30days,
4subdirectory levels,5,000entries/12seconds, honest retained-sample/Partial notes.
UI layout retained, one custom-scope checkbox. Release clean;46related tests pass,
including actual8192-byte owned nested-file deletion, controls preserved, prior
scope rejected and supplied crash diagnosis unable to invoke Windows repair.
Installed hash3E03BDAAD3D940F801FDEBCDEDC23C6F4BBB383D850F8F2813D7DBF702F4CDF0.
No new real maintenance run or existing-data/config change. Limits and evidence:
docs/PHASE04-HANDOFF.md. Tags unchanged; no push/new tag or phase closure.

## Phase04 post-restart follow-up implemented — 2026-11-28

Existing protected journal now saves a pre-effect checkpoint and final work/pending
summary. Opening the app restores latest tracked work and checks for a newer valid
Windows boot marker. Post-boot review is ordinary-user readonly space/Diagnostics,
filters pre-boot events and preserves missing-data limits; never replays cleanup,
repair/configuration or requests UAC. Pending DISM/SFC verification remains an
explicit user action. Interrupted/corrupt history stays uncertain. UI unchanged.
Release clean,47related owned/supplied-state tests pass; physical reboot/Fast Startup
and live post-boot integration not tested. Updated installed hash
BA8BF9875A271CF6EB04311EEE86BE79122DF826B96FFB4AB667D8D44D075C9C.
No real maintenance/configuration/reboot performed. See docs/PHASE04-HANDOFF.md;
old tags preserved, no push/new tag or phase closure.

## Phase04 actual reopening fixed; owner restart pending — 2026-11-28

Readonly actual run persisted correctly but exposed OnLoaded waiting for Live
lifetime before reading follow-up. Now starts the same owned Live task, reads
follow-up independently of its lifetime, then awaits Live; no new modifying path.
Real installed Release restored saved Partial/0files/0MiB/0configuration effects,
pending coverage and same-boot status while Live ran. No maintenance rerun; existing
receipts unchanged, normal close/worker cleanup verified. Profile stays readonly.
Installed hash528A7D2F82502B20ED72326944262DD5911AA632276FE039CBD01008B6FAAC67.
Build clean; preflight311pass;120related tests pass/1existing WPF grid case fails,
identically reproduced against prior installed DLL; failure retained in evidence.
Physical restart/new-boot recheck remains pending owner action. See Phase04 handoff.
Old tags preserved; no push/new tag/phase closure.

## Phase04 real restart follow-up verified; Live timeout observed — 2026-11-28

Owner Restart + actual installed EXE restored original readonly Partial/0files/
0MiB/0configuration effects/pending scope, recognized new startup and saved one
readonly report. Normal Close/Explorer reopen restored same report without another
recheck or maintenance run. No Windows repair/configuration or data cleanup done.
One-machine readonly-run evidence only; Fast Startup, post-repair/nonzero cleanup
and broad compatibility remain unqualified. Source5dc5fd1/installed hash unchanged.
Second reopening exposed Live worker RequestExchange DeadlineExceeded2663.27ms,
retired/cleanup complete, exit=-1; no retained CPU/resource-guard failure context.
Cause not established; not fixed or silently excluded. Restart follow-up passes
this trial, overall Live reliability still open. Full evidence/limits in Phase04
handoff and artifacts/phase04-real-restart-20261128/POST_RESTART_RESULT.md.
No source change/build/repeated tests/new tag/push or phase closure in this review.

## Advanced tools audit · 07/12/2026

Actual review of the current Advanced Optimization UI is not complete real-use
acceptance. Corrected selected-workspace accessibility, visible native journal
failure and action-state refresh, and clarified Temp chart attribution. Owned
scan/inventory and idle WinUtil opening/owner-assisted close have actual evidence;
native modifications and all WinUtil operations do not. Installed UI mismatch,
private-journal admission and compact layouts remain priorities. Safe selected
regression 1530 passed; see docs/STATUS.md and
artifacts/advanced-audit-20261207-01/AUDIT.md for exact scope and exclusions.
No Windows tweak, ACL repair, product replacement, merge, push or release.

## Advanced Optimization closeout fixes · 08/12/2026

Owner requests fixes for the five audit findings and qualification on the installed
product using isolated owned items. Storage now resumes a bounded traversal rather
than restarting the same prefix, clearly labels current-group search, and rejects
cleanup after cancellation. Uninstall comparison checkpoints remain readable after
30 minutes, with fresh five-minute post-uninstall review and per-file backup before
scoped data residue deletion. Generic Program Files cleanup stays protected.
Service Configure availability now reflects an actual mode difference independently
of Start/Stop. Legacy tuning recovery is hosted under Maintenance History, without
opening WinUtil. No native binding/dependency added. Focused tests 68/68 passed;
final source checks and installed owned-item qualification are in progress.
Evidence: artifacts/advanced-closeout-20261208-01. No release/tag/push.

## Advanced Uninstaller UI · 08/12/2026

Implemented the owner-approved list/inspector and post-uninstall wizard, without a
permanent residue tab. Global app search/sort runs off the UI with bounded pages;
authenticated file evidence is read by page on workers, never WPF-sorted. Registry
and file actions retain existing fresh proof/consent/backup guards; current-user
Store verification does not expose raw package deletion. Full safe gate 1625 passed;
final UI follow-up is recorded in docs/STATUS.md. The fresh self-authored vendor
trial removed its own GUID registration and one backed-up residue roundtrip, with
hash/control verified. Installed UI/launcher path is not qualified by that harness.
No real app, existing user data, Windows settings, tags or remote repository changed.
Evidence: artifacts/uninstaller-revo-ui-20261208; no universal Revo parity claim.

## Uninstaller display follow-up · 08/12/2026

Simplified the approved list UI, removed duplicated history/cross-module actions, and separated protected Store components from normal apps. Friendly Start names and bounded manifest PNG icons are presentation only; raw package guards remain unchanged. 35 focused tests passed; read-only actual metadata/icon verification decoded 35/35 removable Store app icons, with no removal request or Windows change. See docs/STATUS.md and artifacts/uninstaller-display-20261208 for final verification/deployment and limits.
