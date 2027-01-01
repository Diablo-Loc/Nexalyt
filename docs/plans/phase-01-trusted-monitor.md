# Phase01 - Trusted Hardware Monitor delivery

## Maintenance regression reference for 1.0.9

The [private maintenance trial](maintenance-in-app-20261203.md) observed both
Live collector processes during refresh and their exit on app shutdown. This
does not qualify new sensors, establish long-run resource use or change the
hardware acceptance status.

The post-rc.2 review exercised Windows refresh and assistant error handling
offline. It changed no collector, sampling interval, resource budget or Live
recovery policy. The installed rc.2 recorded a normal close on 2027-01-01.

## Grouped sensor table · compact follow-up

Keep the existing physical device boundaries. Compact mode prioritizes a measured
channel for each role per source device, and includes explicit pins. Keep each
reading on a fixed row with one plot. Expose source and time as accessibility
help without expanding a row or showing a hover panel. Retain available clocks,
power, hotspot, memory temperatures, fans and disk rates in compact. No cross-GPU
deduplication by model or index. Searching bypasses compact mode. Full view groups
core and logical thread rows under CPU. Keep search and close controls free of
hover tips, with accessible names and Ctrl+F. Changes are presentation-only.

Compact headers switch between the primary rows (including pins) and every
row for that device. CPU includes its core and logical thread branches.
Hide the arrow when there is nothing more to show. Selecting Compact again
resets the expanded devices. Search and the full table retain their own state.

Keep thermal channels separate by source. Board and LPC temperatures are
eligible independently of vendor wording. Retain ACPI zone names and exclude
programmed DIMM thresholds from primary temperatures. Device icons belong on
top-level headers, and the star is the only action on individual readings.

## Hardware Monitor table · UI only

Create the view on first selection. Refresh from the existing visible-page projection.
Keep source, device, metric and unit distinct. Plot raw numeric samples at their
timestamps (receipt time for Intel CPU and SPD), with a 60 s / 128-point bound
per channel. Break on unavailable readings or gaps over five seconds. Drop plots
when the tab closes. Preserve filter choices and pins for this window only.
Offscreen WPF fixtures cover layout and scrolling. Real mouse, high-DPI transitions
and sustained Live resource cost with this layout remain unverified.

## Gaming Lab thermal projection

Reuse existing Live samples only while capturing a benchmark. The 1.5 s freshness
window for auxiliary samples applies on the capture clock, with one consumption per
source timestamp. The Acer PCH snapshot stays one-shot. Portable explicitly named PCH
channels can form a time series. No new helper, driver, native call, polling or limit
override. Unknown GPU identity retains device-specific samples without identifying a
renderer. Temperature maxima and clock changes are context, not hardware limit flags.
Old archives remain readable and cannot supply missing channels retroactively.

## NVIDIA readout qualification for rc.18 · 29 December 2026

Owner approved local read-only measurements, the required NVML bindings,
and updating the private test installation. The scope proposal follows.
System32 nvml.dll and nvidia-smi were signature and hash checked. The
public NVIDIA nvidia-settings header nvml.h used for ABI review had SHA-256
511C746EDAB90132529904E1674EAAA399094C34941B32886E0712BB018B6E98.
No new driver, service, collector, writes to devices, or changes to the UI.

On a hybrid laptop with NVIDIA 621.01, the first driver read after idle
often returned a successful stale value, even using the high precision
temperature field. Some power readings exceeded the validated board limit.
A temperature read followed by a 32 ms pause did not resolve it. A clock
query with no pause failed in 7 of 8 pairs. A discarded clock query followed
by a 35 ms delay matched temperature at the reference precision and clock
in 8/8 pairs. The worker waits once across devices and honors cancellation.
Power remains the guarded NVML power usage reading. Do not equate separate
samples with different averaging periods or claim exact instantaneous parity.

Use existing read-only nvmlDeviceGetFieldValues for field 308, scope 0,
double in Celsius, valid timestamp up to two seconds old. Retain the original
integer and mapped core fallback when unsupported. One additional System32
Cdecl import, nvmlDeviceGetMemoryInfo_v2, uses a versioned 40-byte x64
structure with four unsigned 64-bit values. The header describes inclusive
usage but the installed driver reported exclusive usage. Require conservation
of capacity under one of these conventions before reporting active bytes.
Do not alter saved reports. Older drivers missing v2 retain legacy reported
usage which may include reservations. No reserved value assumed. No change
to handle lifetime or library trust. Exact source pin and ABI allowlist
reviewed together. 130 focused Release tests passed including existing guard
checks, ABI size, a stale field, invalid arithmetic and both VRAM conventions.

## NVIDIA accuracy and Live retention proposal · 29 December 2026

Observed on the preceding installed run: NVML legacy fields differed from
nvidia-smi. Compare paired samples on one verified local adapter at a time.
Use a separate local, standard-user, bounded, read-only diagnostic probe,
pinned Windows System32 NVIDIA libraries and signed nvidia-smi. Compare
the existing NVML temperature, clock, memory and power calls against
nvmlDeviceGetTemperatureV, nvmlDeviceGetMemoryInfo_v2 and fixed NVML
field values for GPU temperature, graphics clock and board power
(instantaneous and average), where supported. No driver install, fan or
power writes, settings, gaming, load generation or network reporting.
Only adopt verified bindings needed by the existing reviewed worker,
keeping per-field validation, API return codes, device identity, cleanup,
fallback for older drivers and the exact-source guard. Recheck installed
app with a private integrated build under the existing installer and Live
guards. Use user-driven tab changes, read process counters and bounded
local numerical evidence. No UI changes, publication or Windows changes.

## Hardware Monitor · visibility, measurement and WPF isolation · 29 December 2026

### Runtime boundary

The installed Windows x64 build was 1.0.7-rc.17 (8fdfa3f), verified against
533 payload files. These readings predate the source changes here and in
e35f9d1. The owner changed tabs manually. No concurrent benchmark, driver
installation, stress workload, power change or UI automation was requested.

Live is shared. On normal launch, the basic worker and the optional sensor
helper can run before the first visit to Hardware Monitor. Overview, recording,
Gaming Lab and diagnostics can need their readings. Closing the tab must not
restart them or drop the shared history. Reading a discrete GPU may wake it.
These measurements do not establish battery drain or GPU residency.

Hardware Monitor builds rows and statistics when visible. Retiring the tab now
drops the complete block cache, the visible groups and the advanced dictionary
capacity. On reentry the standard window comes from shared Live history and the
advanced statistics start over. A block has 20 immutable frames. Reuse requires
every frame reference in order. The current history cap is 300. A changed frame,
a partial prefix after eviction, or an incomplete tail cannot reuse an invalid
aggregate. Preserve source, device, quality, min/max and count-weighted averages.
No polling, history or actor added outside the tab. Repeated empty stop reports
do not invalidate the GPU choices again. Per-processor names are lazy. Stable
row layouts reuse category objects. The portable view-model integrity pin
covers only the reviewed empty-state notification change.

### Resource observations

Local evidence in artifacts/hw-live-ordinary-01/usage.csv. Input is elapsed
seconds, per-process cumulative CPU time normalized over 20 logical processors
and private bytes, sampled approximately once per second. The observer tracked
two Nexalyt processes, CollectorHost and SensorHost. The first collector sample
was at 5.08 s, the first SensorHost sample at 14.22 s. Transition intervals are
excluded. The following times are relative to the first observed process.

| View | Seconds | Combined CPU | Main CPU | Mean private MiB, combined |
| --- | --- | --- | --- | --- |
| Overview | 30–105 | 0.301% | 0.138% | 238.7 |
| Hardware Monitor | 130–235 | 0.371% | 0.303% | 263.05 |
| Overview again | 270–307 | 0.148% | 0.099% | 275.9 |

All four exited on ordinary close, zero remaining at 315.24 s. The original
process IDs were stable across views. The final interval retained more private
memory as the Live window filled. A single pass cannot attribute that increase
to the tab or rule out long-run growth. Private bytes are not resident RAM.
Power transitions remain simulated. Existing policy retires the session on
suspend/resume and requires a fresh launch.

### Paired readings

Separate installed software-rendered evidence profile with NVIDIA enabled,
without the portable helper. Operator pause, 20 samples, 20 history frames,
worker and application exited 0, no pending cleanup. Local evidence in
artifacts/hw-live-review-01. One captured snapshot, not a continuous trace.
The Windows and NVIDIA observation envelope was 15:33:00.675–15:33:01.220 UTC.
The app timestamps were 15:33:00.715 for RAM and 15:33:01.113 for GPU.

* Windows visible memory matched at 31.72643 GiB. Available RAM differed
  by 17.94 MiB. The Windows drive capacity matched at 475.66015 GiB.
* RTX 4060 Laptop with driver 621.01. Total 8,188 MiB and utilization 0%
  agreed. NVML v1 reported 232 MiB used. The reference reported 0 MiB of
  active contexts and a later explicit query gave 232 MiB reserved. These
  scopes must stay distinct. Never subtract a machine-specific constant.
* NVIDIA core temperature 65 vs 50.98 °C, graphics clock 2,250 vs 1,335 MHz
  and power 1.20 vs 15.47 W were not validated. The independent NVAPI hotspot
  read 59.41 °C. A separate reference query returned average 1.00 vs instant
  17.99 W with default power.draw 17.99 W. Repeat under matching sampling
  modes on a second driver. This observation does not prove the reason for
  the earlier differences. No correction factor or invented fallback.
* The startup NVMe snapshot at 15:32:54.977 UTC reported 51.85 °C, 100%
  spare, 2% used endurance, zero critical warning and media errors. Windows
  denied the independent reliability counter on the uniquely matched drive.
  No elevation. Battery 80% at capture and 79% in a later Windows query are
  separate observations. CPU temperature and power lack a paired reference.

### Isolated statistics check

Local harness in artifacts/hw-history-cost-01 used the production statistics
implementation with 48 supplied metrics per frame and a sliding 300-frame
window. All 121 windows matched the complete scan for membership, extrema
and mixed quality, with mean differences below 1e-9. Four alternating Release
runs of 120 updates each measured 804–828 µs and 9,632 allocated bytes per
full scan vs 91–116 µs and 1,249 bytes per rolling update. This measures the
algorithm only. Recheck the integrated application on a future private build.

### Storage binding fixture

The earlier inactive host recorded only the active fixture. It used FakeApi
and no physical NVMe reads. Its timer started after Close and ran on the same
dispatcher, so a blocked load, layout or close could bypass the timeout.
The replacement runs one STA dispatcher for load through disposal, awaits
Closed without pushing a nested frame, and monitors the stage independently
from the test thread with a 15 s deadline. Both widths, automation name,
all eight cards, original timestamp, hidden window, five-second Closed check
and thread termination remain checked. This removes a confirmed watchdog
blind spot. There was no historical stack dump to prove which call blocked.

Real AMD CPUs, Radeon, Arc, additional board controllers, multiple sockets,
sleeping discrete GPUs, SATA and sustained multi-cycle memory checks remain
outside this machine's evidence. Use the existing matrix below before making
a hardware-wide accuracy claim.

## Hardware Monitor backend · Windows 11 x64 · 29 December 2026

This revision supersedes the 64-logical-processor PDH limit below. It uses
the existing queries and transport. No new Windows source, native binding,
package, privileged command, polling loop, service or driver. The portable
view-model pin was reviewed for package attribution only. The installed
rc.17 is unchanged.

| Channel | Implemented | Supplied evidence and limits |
| --- | --- | --- |
| Processor Information | Preserve group and processor index for up to 128 logical processors. A duplicate invalidates that channel. Oversized sets are omitted as a unit. | 64, 65, 96, 128 and 129 logical processors, invalid then recovered input. This does not expand vendor-specific clock or thermal APIs. |
| Disk and ACPI | Up to 16 physical disk rates per direction and 16 ACPI zones. Ambiguous zone values become unavailable while other zones survive. | 16 and 17 devices, duplicate temperature path. No change to SMART, firmware or disk identity mapping. |
| GPU | Preserve valid adapter memory when other counters are missing. Above 96 process identities keep processing engine totals without reporting a subset of PIDs. Match Windows and NVML only by unique shared LUID. | 97 simulated GPU processes, two identical cards in reversed order, no identity, integrated reading expiring without a Live update. No inference of physical identity from vendor or name. |
| Portable | Select devices fairly and rank package readings before per-core detail. Check power provenance at reception. A second socket with missing power disqualifies a machine-wide package value. | 600 core readings plus CPU package, DIMM and Radeon fixtures. Duplicate identities, contradictory statuses and unverified GPU wattage rejected. |

The counter limit remains 256 per snapshot. When the merge exceeds this limit,
discard the entire process-detail channel if that suffices. Otherwise omit CPU
detail or both as necessary. The bounded 128 KiB collector message, 64 KiB
history frame, 96 KiB portable frame and Resource Guard remain in effect.
Round-trip tests cover complete and limited channels and removal of process
details before history retention. These are ceilings, not simultaneous guarantees.

### Offline cost comparison

A Release harness compared the previous and revised normalization routines
in the same process. Each of four alternating pairs used 120 iterations per
implementation after warmup, tiering disabled. Identical synthetic per-core
temperatures produced identical ordered channel IDs. Median managed allocation
per call dropped from 133,960 to 87,408 bytes for 96 inputs, and from 813,512
to 342,472 bytes for 600 inputs. The larger case emits 256 readings.
Only emitted channels are hashed. This isolates normalization work and says
nothing about sensor access latency, total Live CPU, private memory or battery
cost. No stress test or hardware access was performed for these measurements.

### Test isolation

The first full run passed 2,031 of 2,033 ordinary tests. Two Intel worker
fixtures returned no first sample around 2.32 s, before the second-read fault
or hang could be injected. Both had passed in the focused set. The TRX logs
show overlapping test activity but did not record the initial exit cause.
Treat contention as likely, not proven. Apply the existing non-parallel
policy to the entire deadline-sensitive fixture class. Keep the two-second
deadline, check the initial sample and terminal cause, and include worker
failure details in the assertion. The isolated Intel and PDH subset then
passed 12 of 12. The tests still exercise concurrent standard reads during
the optional source fault. No production timeout or worker behavior changed.

The next suite run stopped under the 45 s inactivity guard after 1,814 passes.
The open test was the hidden WPF storage binding fixture
CompiledStoragePanelBindsRealCardsAndOriginalTimestampWithoutShowingWindow.
It passed in 62 ms in the first run and 559 ms in the subsequent combined
Intel/NVMe run (60 of 60 passed). The sequence file does not establish the
cause of the stall. No change to the storage test, watchdog, WPF lifecycle
or NVMe provider was made on this evidence. Keep the incident open for
reproduction with a dispatcher trace if it recurs.

### Hardware qualification still open

Compare synchronized sources on Intel and AMD systems, discrete and hybrid
graphics including Arc and Radeon, more than 64 logical processors, and a
multi-drive rig. Check missing permissions, driver absence, sleep and resume,
manual stop, collector cleanup and sustained resource cost. Preserve existing
access constraints. No native runtime or release acceptance is implied.

## Hardware Monitor review · 29 December 2026

Target Windows 11 x64. Keep one Live pipeline and the existing optional
SensorHost. No new hardware calls, polling, privileges or driver dependencies.
The only revised portable-source pin covers the view model. The four-second
freshness limit and acquisition protocol are unchanged.

Three supplied-data regressions reproduced on the previous code. A lost source
could leave a temperature displayed until unrelated Live history advanced.
Redisplaying a sample could bias the mean. Matching names obscured which
package or DIMM produced a reading and a valid RAM temperature could appear
beside a contradictory unavailable row. The table now invalidates on loss,
uses the source counter for sample identity across refreshes and reconnects,
and labels logical device indices without asserting physical slots. Advanced
statistics restart when reopening the tab. Live rows use the existing history.

| Area | Coverage and remaining qualification |
| --- | --- |
| CPU | PDH per-processor detail is bounded at 64 logical processors. Check larger systems for an explicit limit. Compare supported Intel and AMD package readings with a reference on the same interval. |
| GPU | Verify iGPU-only, sleeping dGPU, Intel Arc, Radeon and multiple identical adapters. Separate adapters and distinguish missing readings from measured zero. |
| RAM, fans, board and battery | Depend on firmware, sensor support and permissions. Check missing modules, absent battery, denied elevation and unavailable drivers. Overview shows up to eight unambiguous DIMM readings. |
| Storage | Live activity and point-in-time health have different timestamps. Check NVMe, SATA, multiple drives and unavailable SMART independently. |
| Cost and recovery | Portable frames have limits of 256 readings and 96 KiB. Advanced statistics have 320 keys. Check partial frames, long Live runs, sleep/resume, repeated tab changes and cleanup on real hardware. |

The regression tests use supplied readings. They establish display behavior.
Physical accuracy, idle cost and coverage across the matrix still need hardware
comparisons. Keep the installed rc.17 separate from these source changes.

## Gaming Lab attribution audit after rc.15

Covered offline: scope-limited recurrence, missing intervals, adjacent time
windows, partial CPU overlaps, anonymous adapter metrics and claim checks.
Keep the current limits and explicit opt-in for machine configuration.
An owner-approved online replay used anonymous measurements only. Treat
answers as advisory. Check time units and distinguish observed recurrence
from predictions. Never promote a system-wide read peak to game asset I/O.

Open work in priority order:
- Mark host provenance, stale log reads and clock uncertainty before interpreting
  local Windows events alongside imported sessions. Keep names and paths local.
- Show sampled process groups at the selected event separately from the last
  sample. Keep coverage, PID lifetime and shared-service ambiguity explicit.
- Future opt-in captures need timed disk requests and latency, process lifetime,
  service mappings, task start/stop and focus changes. Avoid attributing shared
  host activity to one service or deriving network latency from frame times.
- Evaluate synchronized DPC/ISR, page faults and display events with a bounded
  shared tracing design. Preserve mutual exclusion until overhead, timing,
  lost events, cancellation and cleanup are verified on real hardware.

## Gaming Lab A/B usability · 1.0.7-rc.15

Exercise both destinations, same-file refresh, opposite-file rejection,
failed reads and the fifth import with a pinned session. Reverse the pair
and verify selected ranges, delta signs, per-minute stutter and color.
Keep mixed tracking neutral and prevent ranking mismatched runs. Review
compact and wide WPF layouts, including clustered spikes. Offline rendering
does not exercise native dialogs or measure display refresh.

## Gaming Lab session review · 1.0.7-rc.14

Keep the frame stream, selected event, chat scope and displayed pair consistent
when replacing either session. Validate value-equal events, stale selector
callbacks, independent ranges, clearing A, empty scopes and unsupported ranking.
Keep the detail rows unloaded when collapsed. Use supplied recordings for WPF
layout and raw metric checks. No new capture, driver or cloud authorization.

## Gaming Lab capture profile · 1.0.7-rc.13

Keep the display map read scoped to benchmark start and preserve ambiguous driver
versions as unknown. Validate saved profiles and compare matching GPU models.
Verify legacy files without backfilling the current machine. Share selected
configuration fields only by explicit per-question opt-in. Test contradictory
answers and temporary outages offline. For driver attribution, repeat the same
scene, capture mode and game settings with each driver. A single run per mode
can describe the readings but cannot isolate the driver effect.

## Gaming Lab comparison and chat · 1.0.7-rc.12

Private verification. Reuse recorded monitor samples, no new polling, elevation
or driver detection. Keep frame, scope and device attribution boundaries and
separate drafts by both recordings. Interactive Google requests remain bounded
and cancelable. Verify with offline transport cases, archive round trips, saved
A/B playback and the owner-approved single-frame chat. Treat one pair as
descriptive, especially across tracking modes. Testing different real drivers
and physical display cadence remains outside this check. Roll back to rc.11
with the original archives. No change to monitor acceptance gates.

## Live retirement and long-session regression · 1.0.7-rc.3

Keep canceled sensor sessions owned until retirement completes. A UI wait
deadline can expire independently of retirement. Unconfirmed helper exits
continue to block restart and close. Exercise late completion and rolling
guard limits with supplied samples. Synthetic duration does not qualify
physical endurance, sleep/wake or cross-machine compatibility.

## Live during maintenance · 2026-12-12

Coalesce overview invalidations, prevent concurrent freshness ticks, and back
off optional UI presentation at 75% of the existing CPU budget until usage
falls below 50% of that budget. Measurements, guard thresholds and failure
reporting stay in place. The fixture covers threshold transitions. A paced
Temp fixture is not a live sensor trial. Earlier CPU guard incidents do not
identify the cause of a reported 1.0.1 crash.

Installed 1.0.2-rc.1 (41cdb77) ran two short sessions with read-only maintenance
scans. The first included pause, confirmed worker disappearance, resume and new
sensor readings. The second included a 2 GiB temporary file with delete-on-close.
Both UI processes exited normally with code 0 and no remaining Nexalyt process.
External two-second samples observed peak private memory of 259 and 252.6 MiB
and peak CPU of 2.362% and 1.559% respectively. Startup and resumed workers
have partial intervals. These samples are not internal guard readings or
endurance evidence. No new support incident or application error was observed.
The earlier crash report remains unreproduced. No real cleanup was authorized.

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
See [ADR0017](../adr/0017-isolated-windows-latency.md) for source/identity/protocol/guard review.


## Windows diagnostics and isolated latency source · 10/12/2026

Owner approved the separate ETW collector CODE/FIXTURE scope in the latest reply.
Implemented Chẩn đoán Windows: Windows/app findings, category/search and evidence;
Độ trễ hệ thống: explicit30-second owned-helper workflow, DPC/ISR by driver/CPU,
hard faults by process instance, partial/loss/unknown reporting. Game frame/spike
analysis and optional selected-spike Windows event context are in Gaming Lab.

[ADR0017](../adr/0017-isolated-windows-latency.md) records the exact dependency,
three native declarations, session ownership, deployment/pipe protocol, limits,
resource guard, cleanup behavior and semantics. TraceEvent reader only; native
owned-session controller avoids upstream global profiling resets. No LatencyMon
binary/driver or interrupt-to-process emulation. No automatic tuning or AI upload.

Owner follow-up: this page starts analysis/log reads/measurement only through
explicit buttons. Opening/loading/switching tabs stays inactive with Chưa kiểm tra;
no constructor/Loaded auto-analysis or auto trace. Small viewports scroll instead
of clipping results. Supplied UI fixtures exercise317/480/700px heights.

Current implementation remains CODE/FIXTURE, not actual ETW or installed acceptance.
Verification: full safe1740/1740, website21, packaging27; final focused36/36 after
invalid-clock rejection correction, build0warnings/errors. Source preflight482.
Evidence: artifacts/diagnostics-upgrade-20261210/latency-result.json.
Installedrc.36 is unchanged; real trace/UAC/accuracy/resources/cleanup across Windows
versions and monitors require separately authorized qualification.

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


## Optimization follow-through · 2026-12-06

The owner-authorized maintenance work now preserves saved settings during a
suggested run, reviews drafts, separates run results, fixes Startup recovery and
simplifies in-frame configuration UI. Current receipts, tests and remaining real
interaction/effect limits are in [PROJECT_STATUS](../../PROJECT_STATUS.md) and the
[maintenance plan](maintenance-in-app-20261203.md). This does not renew sensor,
benchmark, Windows mutation, deployment or release qualification.

## Cleanup effectiveness follow-through · 2026-12-05

The owner's re-audit found and corrected an ordinary-file read-only ACL false
positive, unnecessarily small shader inventory and pre-effect queue reporting.
Configured TEMP protection also covers registered relocated Downloads. Scope,
owned-fixture evidence and retained limits are in [current status](../../PROJECT_STATUS.md)
and the [maintenance plan](maintenance-in-app-20261203.md). No renewed sensor,
installed-cleanup or release qualification follows from this work.

## Cleanup UI follow-through · 2026-12-05

The owner's later Computer Use approval allowed a non-destructive direct review
of Cleanup in the current development build. Read-only scan, review/exclusions,
consent/cancel and normal close were inspected; no real deletion or servicing.
This does not revise monitor accuracy/endurance or product-install acceptance.
Current scope, retained-file guard explanations and evidence are in
[PROJECT_STATUS](../../PROJECT_STATUS.md).

## Maintenance follow-through · 2026-12-05

The separately authorized cleanup implementation now has bounded deeper manual
scanning, reviewed additional sources and truthful cumulative results. Scope and
1,325 headless safe-test evidence are recorded in [current status](../../PROJECT_STATUS.md)
and the [maintenance plan](maintenance-in-app-20261203.md). These fixtures do not
renew collector/runtime authority or qualify hardware accuracy, endurance or
installed cleanup. No app launch, real cleanup, Windows change, push or release.

## Owner acceptance — 2026-11-28

Owner accepted functional source 2a68e7a as Phase 01 v1 Conditional Complete. New annotated tag phase01-trusted-monitor-v1-conditional-complete marks the documentation-only completion; the old RC tag remains unchanged. Scope, evidence and limitations: [PHASE01-HANDOFF](../PHASE01-HANDOFF.md). No new test/native run or support claim at closure. Per subsequent owner steering, remaining secondary UI polish precedes Phase 06 execution. No push.


## Current owner depth delivery — 2026-11-28

Implemented the four latest owner-reviewed priorities without changing old milestones: exact game PID/birth priority within128 CPU reads, rotating bounded background coverage and retained baselines; source read windows and pipe-receipt timing (explicitly not native Intel/DIMM acquisition); PCI/logical OS LUID/DXCore qualified GPU mapping; adjacent resource CPU intervals with partial coverage/lower bounds and unchanged guard thresholds.242 focused tests pass; actual Explorer Release Live/Pause/Close normal, worker exit0. Full latest receipts/limits/readiness are in PROJECT_STATUS and artifacts/phase01-depth-20261128. No automatic Phase01 closure/tag or push. The older plan below remains historical evidence, not a renewed acceptance checklist.


2026-11-20 sensor follow-through. The November 16 run exposed the PDH warm-up provenance rejection. The corrected sensor profile reached Live, displayed NVMe health and GPU/disk fields, recorded and replayed 19 RAM samples, and stopped its worker and UI normally. Device-reported zero temperatures and a 590.006 W power outlier are addressed by per-field validation. Current source, qualification and remaining gates are in [PROJECT_STATUS](../../PROJECT_STATUS.md). Find receipts in artifacts/hardware-recording-closeout-20261116-01.

## Actual integrated source-rich delivery — 16Nov2026

Ownercall_27d1325d2ab94133b298ff0b306b20cc approved ONE source401991d all-sources batch,nowUSED1/1. Schema2 isolated-store helper saved/verified/reopened/deleted ONLY2newSYNTHETIC frames5085bytes with supplied counters/inventory/health;normal kernel0/notforced. Actual UI autoLive,independentRAM+file31frames140939bytes/SavedVerified,Stop keptLive,completion fix observed,app list/reopen31VerifiedInMemory frames,CPU/RAM/counter choice,timeline/chart and Delete warning thenNo observed. Pause:retiredTrue/cleanupFalse/exit0;separate heldUIkernel0/notforced551.893s and windowgone.21artifacthashes/original labrootSDDL unchanged,manifest retired,file retained. No NVMe/AppData/olddata/ACL/Windows change. Optional diagnostics off;normalresources/GC/accuracy/dGPU/8h/servicedWindows and fullHR12 remain unqualified. Receipt artifacts/phase01-product-completion-20261116-01/actual-result.json. All runtime grants consumed,no retry/new activation orPhase01/02 acceptance.

Actual Dashboard file review:31validated frames. CPU min0.538048/max4.40835/samplemean1.98955%;RAM available min21.1415/max21.1876/samplemean21.1746GiB. These are observations,not accuracy/reference proof. Keyboard metric selection showed reportedGPUmemory3/sharedusage262144B across31samples,not physical GPU identity. Timeline moved31/31 at07:15:14.767UTC to1/31 at07:14:44.373UTC;historical chart visibly rendered. Exact-file warning opened;No chosen,real file retained. New helper only used supplied health;no NVMe query.

Sparse UI-only sampled private maximum273891328B(261.20MiB),resident354897920B(338.46MiB),handles640;last cumulativeUI CPU21687.5ms at540002.0974ms includes startup/CUA. These are not simultaneous UI+workers peaks,normalCPU/GC/allocation/leak or endurance proof. No retained resource guard failure observed. Optional RAM diagnostics were not enabled;worker totals/GC unavailable. CUA off-viewport source-expander clicks were rejected;context-grid/health visual inspection is unverified. Screenshot-coordinateNo closed modal after indexedNo/Escape did not. Source-rich helper verification and real counter replay are separate evidence.

Remaining B:qualified physical mapping,installedVRAM,thermals/clocks/power/active-sleep sources. E:accuracy/reference,normalresources/GC/handles,sleep-wake,dGPU,8h and servicedWindows/M03 evidence. HR12Open under accepted account-bound residual;Commercial independentHUMANG03Pending. F portable14file build remains inactive,unsigned,not installer/finalacceptance. No100percentPhase01 orPhase02 claim. Next delivery must address a missing source or external qualification,not replay this consumed workflow. Frozen review/controller and prior failures remain immutable.

## Consolidated Phase01 product work — 16Nov2026

Owner requested remainingPhase01 work grouped in one delivery. Implemented source-rich history/recording/replay using existing snapshots:closedSchema2/Policy1+Schema1reader,privacy-projected inventory,counter units/quality/time/null,original startup health,source correlation and byte/count bounds. Shared300frames/8MiB RAM capture and64KiBframe,32/2MiB queue,8MiBfile/500MiBroot limits remain. Rejected history admission now aborts incomplete file;no false complete truncated session. No new native import/collector/package or OS/data effects.

Existing Dashboard now selects PDH instance charts with source gaps and same-frame context/health review. Projection caches bounded336choices/300frames and released on clear/view change;no extra polling. Targeted183product cases and focused context/legacy/bounds/replay checks PASS. First full891run caught3UI regressions:typed checker did not know the new counter grid,missing Once tab scope,and RAM-only history wording. All3fixed with targetedgreen,not test suppression. ShownMSTestfixture timed out75s with unreliable white/other-window capture;standalone normalApplication fixture exited0 but ComputerUse reported foregroundprocess error before reliable visual evidence. Retained failures;visual resultInconclusive,not hardware/real-current UI PASS. No further capture loop.

Bounded primary-source review:DXGI QueryVideoMemoryInfo is per-process usage/budget,not adapter-wide usage or installedVRAM;GetDesc can report dedicated memory but new native scope/power/mapping still needs review. STORAGE_DEVICE_DESCRIPTOR BusType is a possible capability prerequisite before another NVMe probe;current ERROR_INVALID_FUNCTION1 does not identify the actual bus/device support. LibreHardwareMonitor has MPL/additional component/admin-sensor obligations;no version selected,dependency or driver installed. See implementation-review.json links. No unchanged N/A rerun or automatic hardware-source expansion.

Final complete891/891,0failed/skipped,Release0warnings/errors,format/config/YAML-TOML/lockedrestore-audit/secrets/source201/nativeguard38/lifecycle8/packaging27 PASS. Evidence integrated-verify-02.log/full-891-passed.trx;portable freeze follows checkpoint. Actual acceptance blockers remain:current integrated file UI/source qualification,missing reviewed hardware sources/mapping,accuracy/normalresources/8h/dGPU/servicedWindows(M03),applicable HR12 and owneracceptance.600reads/600seconds stays;cannot prove8h with a short Preview. All9groups/Phase00–06 preserved,Commercial humanG03 separate,noPhase02/merge/push. Evidence artifacts/phase01-product-completion-20261116-01.
## Integrated runtime follow-through — 16Nov2026

Ownercall_253af7b7 USED1/1,source3f08da9,frozen review3E74CB04…CB58663D/packetF1F408BA…FB23DF1B. Actual namespace helper:held root/parent move denial and after-release same-object controls,128ms/normal kernel0/notforced. Production storage role:2SYNTHETIC frames2258bytes saved/flushed/verified/reopened/exact-selected-deleted,ack2/uncommitted0/CleanupPendingfalse,1923ms/normal kernel0/notforced. Only new approved objects affected;no repeated link/ACL/NVMe probes. Private three-principal DACL applied at creation of two fresh roots only;original labrootSDDL and21artifacthashes unchanged.

Actual WPF:autoLive common metrics,RAM+file capture23frames/52724bytes;backend SavedVerified/ack23/unack0. Real defect:Summary/library bindings remained Finishing because FinishFileCaptureAsync notified before its own _fileDrain Task completed. Optional inspection stopped;Pause observed normal collector exit and refreshed stale summary;AltF4 then held UIkernel0/notforced201.085s;manifest retired. File retained. UI list/replay/delete-dialog not performed;controller lifecycle PASS is not the whole workflow PASS.

Root fix:separate UI-owned finalization flag from the Task retained for draining;publish flagfalse before notifying bound properties. No timer/polling/worker/native changes. Correct initial/root-dependent recording availability and no-save labels. Observer regression red(syncPASS/asyncFAIL)→green;new targeted8/8. First attempted Dispatcher-bound test harness timed out30s and is retained as failed test-development evidence,not a product I-O hang;final test uses existing UI context and observes real PropertyChanged values,without extra harness. Complete post-fix gates880/880,0failed/skipped;Release0warnings/errors,format/config/YAML-TOML/lockedrestore-audit/secrets/source198/nativeguard38/lifecycle8/packaging27 PASS. Complete-verify.log/full-880-passed.trx retained.

Resources:UI private209.90MiB at30s/220.68MiB60s beforeComputerUse;390.625ms UI CPU delta over30.039s(not normalized to machine capacity). Whole sampled UI maximum246.53MiB,not actual peak or worker/GC/no-leak proof. dGPU/accuracy/8h/servicedWindows remainunverified. Receipt artifacts/phase01-runtime-followthrough-20261116-01/actual-result.json and wrapper-lifecycle.json. HR12/M03Open;no native rerun,noPhase01/PrivateBeta acceptance,noPhase02/merge/push.

## Consolidated functional implementation — 15Nov2026

Owner requests one integrated Phase01 delivery. Latest call_93219df9 explicitly approves CODE/FIXTURE for separate owned storage role and exact consented file-disposition13. Implemented one UI:RAM8session library sharing300frames/8MiB;optional file Start/Stop independent ofLive;list/read-only playback/validated prefix;quota500MiB including partials,retention preview and selected-delete confirmation. New storage parent/worker/backend/protocol and UI are statically composed/dormant by default. No new project/package/import(21total),Admin,OS change or actual new file/native invocation. No rejection/unknown-tail capture is published as complete. Original readonly collector untouched;new memory/disk profile avoids NVMe without a new hypothesis.

Focused production-backend workflow uses RAM/nonowned handles;harmless owned worker fixtures coverack/timeout/EOF/cancel/late-start/close-hang and resourceguard,UI injection covers independentLive/RAM/file paths and stale delete consent. New actual defaultinactive EXE opens;Live and Sessions,file controls disabled without approvedroot,maximized layout and normalAltF4/windowdisappearance observed. No kernel exitcode/DPI/hardware/performance inferred from this CUA observation. Final integrated877/877,0failed/skipped;Release0warnings/errors;format/config/lockedrestore-audit/secrets/source198/nativeguard38/lifecycle8/packaging27 PASS. Finalreceipt integrated-verify-06.log;earlier lint/heuristic/friend-baseline failures and focused reds preserved in artifacts/phase01-integrated-completion-20261115-01.

Remaining:actual whole app/storage role/delete/root qualification;sidecar recording,unqualified sensor capabilities/physicalmapping,normalresource/accuracy/dGPU/sleep/8h andservicedWindows/M03;finalpackage/owneracceptance. HR12 account-bound residual unchanged,original literalaliasfailure retained. HumanCommercialG03Pending,not developmentveto. Prepare one frozen combined runtime packet;all oldactualgrants consumed,no retry/reactivation or Phase02 inferred.


## Actual consolidated streaming + PDH result — 15Nov2026

Ownercall_cebd085e8888406d9528dd7d10184b7c USED1/1;source5f1a3cc,packet41E6A1F1EBC25BA2DB4D72EE4578E926C7D201D4DE926AF7653B2CDABA232A2B. Streaming helper:2SYNTHETIC CPU/RAM frames,2258bytes,SavedVerified/readVerifiedInMemory,flush acknowledgement2,duplicateIdempotent,uncommitted0,PendingDrainfalse;219.1135ms,private sampled12283904bytes,CPU62.5ms. PDH helper:first12unavailableWarmup,then12Measured values covering diskread/write+dedicated/sharedGPUmemory;entire engine channel omittedPdhGpuEngineLimit.2430.3896ms,private sampled12742656bytes,CPU78.125ms. Both normal kernel exit0/no forced termination;7runtime hashes unchanged;one new synthetic final retained,no deletion or ACL/Windows change. Preflight21trustedpaths/8Microsoft signatures,ordinary x64 localNTFS.

Receipt artifacts/stream-recording-pdh-20261115-01/actual-result.json SHA256102E4C0FF5824BBF341200EA2451F79B0F69F11D0A086EE6149C6A5ADE9D9B1E. Clear new evidence for bounded production writer and PDH capacity isolation;not another unchanged N/A trial. No physicalmapping/accuracy/normal UI resources/GC/dGPU/endurance/powerloss/fullHR12/M03 orPhase01 acceptance. App writer remains unregistered;recording UI still RAM only. Hard storage I-O containment,retention/deletion/recovery/file-playback workflow and sidecar catalogs remain before app activation;GPUengine/NVMe/other sensor capability and E/F evidence remain. No unconsumed grant or Phase02 authority.


## Integrated backend follow-through — 15Nov2026

Ownercall_636594cac48441a7bc386cbcfd8591bd approved one d04d24c batch,nowUSED1/1. Actual archive:2SYNTHETIC frames/2252bytes,Flush(true),same-handle exact digest/parser verification,nonreplacement rename,read/list and duplicateConflict,PendingDrainfalse;284.2209ms/private sampled14508032bytes/CPU78.125ms,normal held kernel exit0. PDH:2captures,0readings,all5channelsPdhCounterLimit;1362.0599ms/private sampled12369920bytes/CPU46.875ms,normal kernel0.7deployed hashes unchanged;one synthetic final retained. Receipt artifacts/archive-pdh-runtime-20261115-01/actual-result.json. These are helper snapshots,not Dashboard/accuracy/performance/endurance/dGPU/power-loss PASS.

New root-cause fix reserves256counter capacity for independent disk/memory sources;oversubscribed GPU engine channel is removed entirely and explicitly unavailable(PdhGpuEngineLimit),not partially aggregated. No API/bound increase;removal failure remains owned whole-query fault. Focused and complete pre-streaming gates838/838 PASS. New source has not run native.

New dormant per-frame writer implements closed privacy projection,32outstanding/2MiB accounted admission,duplicate/conflict/replay/source checks,300frames/5source-minute/8MiB file and500MiB root caps,Data+Commit flush-before-ack,drain/abort ownership,End/hash/parser verification and nonreplacement publication. Reuses archive I-O/inventory/codec,one owned non-UI thread,no polling/new dependency.66focused recording tests pass,including blocked flush/overflow/faults/concurrency/late-start cancellation and validated incomplete prefix. Final integrated854/854,0failed/skipped;Release0warnings/errors,format/config/lockedrestore-audit/source187/secrets/nativeguard34/lifecycle8/packaging27 PASS. Evidence writer-verify-final-01.log/writer-final-854.trx in artifacts/phase01-integrated-finish-20261115-01. Actual streaming,app recording/file playback,deletion/retention UX/all-profile sidecars and hard I-O containment remain incomplete. RevisedHR12/M03Open;all native/file grants consumed. Next required evidence must use one concrete finite consolidated scope,not replay consumed controllers. No Phase01/02 acceptance or merge/push.


## Held-link failure, owner security decision and bounded backend — 2026-11-15

Ownercall_445c93468d304c2c8e2c7d555955f40f approved source0eb410d/frozen5-case packet9D7C5932…3520298D. Actual first held-link attack SUCCEEDED while helper held original share0. Controller correctly stopped HeldMutationUnexpectedlySucceeded before held-leaf/parent/content/PDH;approved termination of exact held helper,kernel confirmed. Partial/alias0bytes retained,7runtime hashes/3canary paths unchanged,no content or PDH calls,grant1/1USED. Actual-result-final.json in artifacts/phase01-integrated-finish-20261115-01. This is a disproved safety assumption,not a timeout/controller defect;do not repeat it unchanged or claim a new metadata poll prevents races.

Ownercall_153cbea6893a457f921302e8b959c610 approves account-bound model/residual exactly in hr12-security-decision.json SHA256F352BDA89444A9D6102B1320A9DD89AAB3AED9B4A68053FE4195ED6EE1A17A08. ADR0014/threat model/safety synchronized;old literal claim remains failed historical evidence,revised HR12 not yet PASS. Only CODE/FIXTURE backend,new runtime/real-data/AppData/app activation not granted. No dependency/import/driver/Admin/OS change. AGENTS now retains current instructions and points to preserved history instead of contradicting current evidence.

Implemented dormant RecordingArchive save/list/read:300frame/8MiB codec-file bound,500MiB root budget including incomplete/corrupt data,1024direct entries,one dedicated non-UI operation/queue0,global root-identity mutex for cooperating instances,closed privacy projection before file creation. Inventory ambiguity/collision/quota refuse before new content;new unique partial,no truncate/delete/overwrite. Verify held identity/ACL/link before/after content,Flush(true),byte-exact same-handle readback and codec verification precede nonreplacement publication. Read preserves sealed-partial/incomplete/corrupt distinctions. Borrowed nonowning stream handles keep boundary ownership;cancel/dispose wait for actual drain,not a fabricated hard timeout. Mutex/I-O/hangs/native content/normalresources remain unqualified. This saves bounded captured sessions;it is NOT continuous per-frame disk Recording,full retention/deletion UI or full milestoneC.

Verified Release0warnings/errors,837/8370skips,archive+boundary74/74,format/config/lockedrestore-audit/source185/secrets/nativeguard32/packaging27PASS. Fault cases coverpartial write,flush,readback,rename,detected alias,corrupt store,partial/final quota,inventory1024/duplicate/unknown,conflict,cancel/busy/pending drain. All new tests use injected MemoryStreams and nonowned synthetic handles;real adapter/native calls not executed. FullTRX full-837.trx and verify-archive-final.log preserved;archive-code-review.json pins policy/backend and confirms unchanged21imports. G03 human Commercial/M03/endurance/B/E/F/fullPhase01 remainOpen. No changed product target is silently counted complete.


## Actual namespace evidence and PDH root-cause fix — 2026-11-15

Final verification after the fixture scheduling correction:189/189related,full822/8220skips,Release0warnings/errors,format/config/lockedrestore-audit/source183/secrets/nativeguard30/packaging27 PASS. FinalTRX `full-822-final.trx` and `verify-delivery-final.log` retained in current artifacts;earlierfailed822-suite and red PDH reproduction preserved. No further native run or recording activation.

Fresh owner call_919c5007633f4a52b8cbc1f40bf08e23 approved review7CF36A4E…43079D11: exact one synthetic lab-root reader ACE removal plus remaining8helpers using the same frozen3c1bb0c/seven binaries. Saved before-SDDL/CreateNew, compare-and-set and planned-after check succeeded; prepared controller verified12predicted inherited ACL hashes and known inventory, without recreating links/canaries/copying binaries. Eight helpers all kernel exit0/no force. Cases baseline/hardlink Links2/junction/collision NTSTATUSC0000035/badACL/held-root rename refusal with successful unheld positive-control rename passed;all observed handles closed. Durations85.5826–215.7969ms.4canary paths/7hashes unchanged,no delete/outside ACL change;fixture control-a renamed to control-b as scoped. Original setup failure/controller preserved;both grants USED1/1. Receipt actual-result-v2-final.json SHA256850EF6A65F3A4A82A88B8A9B7AE8BF3F8472388F50C1F0BE3EA7DAA0ABF4EC8D in current delivery artifacts. Sparse helper resource0fields mean not sampled,not zero usage;PDH sampled9.18MiB/31.25msCPU,not WPF/performance/endurance/dGPU proof.

PDH exact observed failure across5channels is PdhMachinePathUnqualified: returned fullpath machine-less while separately bounded valid machine metadata is present. Managed compatibility fix now permits that shape for compiled-local template provenance only; it never sends a machine-qualified Expand/Add path,still rejects foreign/unanchored/extended prefix or invalid machine/instance metadata. This is a specific acceptance expansion justified by observed behavior,not the earlier diagnostics-only preservation claim. Official member NULL expectation and local-path documentation are distinguished in ADR0011. Before fix3reproduction cases failed;after97PDH fixtures PASS,including all remote guards. Changed-source native execution remains unapproved/unverified. NVMe actual open succeeded/query failed ERROR_INVALID_FUNCTION1;no decoded health. API/device/driver/request compatibility beneath that error is not proven;do not guess PhysicalDrive0 is NVMe/C: or silently switch property/clearRAE/elevate/retry. Reviewed future read-only source selection needs a concrete new hypothesis before any other probe.

HR12 only the finite observed namespace cases now have evidence;concurrent hardlink/leaf substitution,parent races,content I-O/flush/fault/crash/durability and fullbackend/quota/retention/recovery remain. No writer/AppData or Phase02. The first changed-source full regression had2timeouts (820/822),preserved full-822-failed.trx: a blocking fake read scheduled to the shared pool could not reach its entry barrier within2s,and a managed UI fixture pump using Task.Run blocked pool capacity needed by3s stop continuations. Replaced those deliberately blocking fixtures with bounded dedicated LongRunning task threads,kept all assertions/timeouts/parallelism and production scheduling unchanged. Final results are recorded above;this is harness robustness,not a hardware-performance fix. Pool starvation is consistent with the failure/source pattern,not an OS-trace-proven attribution.


## Namespace/sensor batch stopped before native execution — 2026-11-15

Owner call_8105684e approved source3c1bb0c/packetD9A8C08CEE127E72CAB1B18195D2C037035B4449D1F5C9024C0E9E12637540CF. Read-only preflight7artifacts/21trustedpaths/8signatures passed. ONEattempt created exact synthetic lab, copied7verified binaries, hardlink/junction targeting its own sentinel, collision canary and one deliberately untrusted file ACE. Controller then failed NegativeAclFixtureMissing: my bug used GetAccessRules(false,true), selecting inherited ACEs while the deliberately added rule was explicit. Stopped before every helper;0PDH/NVMe/file-bridge calls. No retry. Real read-only ACL comparison finds0old-filter/1correct-filter; independent in-memory FileSecurity reproduces it. This is controller correction evidence, not a filesystem-boundary result.

Postflight read-only checks: all7deployed hashes and4canary paths unchanged; fixtures retained, no deletion or outside-ACL change requested. `artifacts/hardware-recording-delivery-20261115-01/actual-result-final.json` records FAIL/setup, not PASS. A prepared-only controller proposal removes all copying/link/ACL setup and fixes explicit-ACE filtering, but has NOT run native. Its actual read-only preflight is BLOCKED by an explicit lab-root other-account SID suffix1003 ReadAndExecute+Synchronize ACE inherited by children. Rechecked under the actual ordinary owner token; owner matches. This conflicts with recording private-root read-access policy. Its origin/timing is unproven; do not attribute it to Windows/Codex or remove it implicitly. Existing granted negative ACE was on a different NEW leaf only and does not authorize root ACL repair. `prepared-private-root-blocker.json` preserves the concrete observation. No new approval request for another unchanged trial; resolve this trust condition before presenting a runtime-ready packet. Original frozen controller/packet/failure remain untouched; all grants consumed, HR12/M03 Open, file backend/Phase01 unfinished. Source Release820/820 verification remains valid; no production source changed after3c1bb0c.


## Hardware + recording blocker delivery — 2026-11-15

Owner requests both large blocks in one delivery. Managed PDH metadata errors now distinguish empty/invalid machine name from unqualified full path, preserving every previous rejection rule. NVMe retains open/query stage and fixed OS error instead of conflating1/50/87/access/unknown; cards explain failure without claiming unhealthy/unsupported hardware, and bounded historical details retain these codes after Stop. No native request, import, wrapper, source factory, dependency, sampling or permission change. Exact NVMe diagnostic-only pin and comparison evidence are in ADR0011 and `artifacts/hardware-recording-delivery-20261115-01/sensor-code-review.json`. No actual new native call; existing N/A root cause remains unproven until the precise branch is observed.

Recording work is a concrete inert qualification helper/controller in the same artifact directory, reusing the unchanged approved five-binding file boundary. Eight finite proposed cases: trusted-root baseline, hardlink rejection with observed Links=2, junction rejection, CreateNew collision without truncation, one deliberately untrusted ACL on a NEW synthetic file, held-root rename refusal with unheld positive control, one PDH setup/capture/close and one NVMe slot0 query. The latter two record fixed reasons without UI Automation or another long Dashboard trial. This is not a writer, recording activation, race/crash/durability proof or HR12 PASS. Default `Plan` / helper `--describe` are inert; active modes require a fresh specific owner grant and matching frozen packet. No lab fixtures/link/ACL/native mode was executed. Maximum proposed batch180s,8 owned helpers sequentially,15s/helper +5s cleanup,192MiB private/3000ms CPU per helper; first unexpected failure stops with files preserved/no retry, exact held helper termination only, no discovery/PID/tree kill. Canary bytes and binary hashes must match afterward; nothing is deleted. All link targets and the one negative file ACL stay within the new exact synthetic lab root; existing directories/data/security remain unchanged.

Actual engineering verification: Release0warnings/errors; focused142/142; full820/820 with0skips; format/config/locked restore-audit/source183/secrets/nativeguard30/packaging27 PASS. Fresh full TRX copied to the delivery artifacts. Helper Release0warnings/errors; actual `--describe` exits0 and invalid flag exits2, both NativeInvoked=false. Controller AST parses; these checks do not certify active controller/native behavior. HR12/M03 remain Open, human G03 Commercial unsigned, Phase01 not accepted. Thermal/clocks/power still have no qualified safe source; no LibreHardwareMonitor package/driver installed, no generic sensor source silently selected.


## Actual consolidated UI/RAM partial delivery; deadline failure - 2026-11-15

Owner call_04538f4808bf485e88b2ac48775fdcaa approved ONE frozen65f705b nativeattempt. BoundonlyExpectedApprovalReference,reversebyteequality/14hashes/freshreadonlypreflightPASS. Quietfirstobservation124.6694224s afterUIlaunch,LiveReady/10Measuredcommoncards/0Syntheticobserved. InitialclockmarkerincorrectlyreparsedPowerShellDateTimeaslocal(-7h issue); preservedbeforecorrectedmarkerreadrawJSONISOZbeforeANYCUA. Thisguarantees>70swithoutagentCUA,notexternalUIAabsence. NoCPUguardstopreproducedbeforefirstobservation;differentbuild/UI/backgrounddoesnot establishrootcausefix.

ActualRAMStart/Stop retained43frames,LiveReadyafterStop;CPUstatisticsmin0.850077/max3.23326/samplemean1.59879%,43/43numeric. Timelinepicked3/43 at08:27:40.229UTC. ActualPause transitionedStopped andUIreportedCollectorstoppednormally/processexitconfirmed,independentofUIexit. Explicitlegacyretired/cleanuptuple,RAMmetricchange/sameframecardexpansionnotcaptured. LastretainedPDHschema1/sequence176/sourceUnavailable/0entries/PdhMachineMetadataInvalid at08:28:26.7647245UTC. NVMeexpanderfirstclickoffviewportwasrejected;afterCtrl-End,thecontrollerdeadlineexpiredbeforethedetailcouldberead. NoNVMeexactcauseclaim.

Operator(me)overran240sdeadline;approvedcontrollerterminatedONLYhelddirectUI,ExitCode-1/kernelconfirmed/UiKilledTrue at240201.8734ms. ThereforeFAIL/Inconclusive,no retry,no normalCloseclaim. Quiet124.67s/capture43/Pauseafterseq176exceededintended70s/5-10frames/60-120sampleworkflowtargetsbutnothard600reads/600s orRAM300frames/8MiB/5minlimits. Postflight14hashes/21trustedpaths/9Microsoftsignaturesunchanged,active manifest uniquely retired,0returnedtargetwindows. SparseUIprivatepeak230.68MiB/resident307.67MiB;notworker/GC/endurance/dGPU/normalresourceproof. Actualreceipt artifacts/phase01-integrated-followthrough-20261115-01/actual-result-final.json <16KiB;priorreview/controller/clockerror/profiledata preserved.

Concreteverificationbug:rawcontrollerreturnedexit0evenwhileitsJSONexplicitlysaidforcedFAIL. FrozenusedcontrollerisNOTedited. Addedreadonlyscripts/check-lab-lifecycle.ps1 torejectforced/unknownkernel/nonzeroUIexit/activemanifest/sourceconflict/type/duplicate/timestampviolations. RawUTCZisparsedexplicitlywithoutPowerShellautomaticdates;bounded64KiBJSONreads/noexternalpathfollowingfromJSON/noUI/native calls. Normaloutputexplicitlymeanswrapperonly,WorkerEvidenceRequiredSeparately=True,HardwareQualified=False,Phase01Accepted=False. ActualfailedreceiptisrejectedLabUiForcedExit/nonzero. Eightcontrolledreceiptregressionsruninexistingcheck-tooling/CI. Thisenforcesexistingforcedexitgate,notanewproductfeature/waiver. Sourceallowlist183,imports21unchanged;App/measurement/nativebindings/dependenciesunchanged. FullRelease0warnings/errors/814tests0skips,format/config/audit/secrets/nativeguard30/packaging27PASS;focusedfinal8toolingcasesPASSafterUTC/PS7.2compatreadreview. Noanothernative/filetrial,Phase02,merge/push orPhase01acceptance.


## One bounded resource attribution pass and concrete next gate - 2026-11-15

Production source unchanged. Rebuilt the existing ignored supplied-data profile fixture against current integrated WPF;ONEfreshprocess each live/peers,20s/20acceptedframes after300framewarmup,7Syntheticmetrics/8displayrecords,no nativecollector. Live allocated12,250,448B(process)/5,410,432B(UI),CPU734.375ms/20249.77ms;peers12,725,944B/5,684,776B,CPU437.5ms/20248.10ms. GC1/1/1each;heap delta -63,104/+387,968B,private/residentdecreased overthese shortintervals. P95inputqueue0.9349/0.6425ms,max4.6744/1.4824ms,Sendoperations0. This doesnot provea resourcebudget/no leak/endurance/dGPU oractualnative pass. Peer queries targetthehistory-gridcomponent whileLive selected;theyareNOT externalCUA/fullwindow. Instrumentationallocates too;allocationtickspertypeare sampling estimates,not exactaccounting. ExternalUIAuncontrolled. ThereforeactualCPUguard/26.56GBattribution INCONCLUSIVE;no demonstratedproductionhotspot,no guessedoptimization/guardrelaxation/no nextprofilingloop.

Concrete next evidence is ONE native review packet reusing existing65f705b/14frozenartifacts and currentretainedNVMe diagnostic/UI. Proposedfirst70s afterlaunch hasNOagentComputerUse/otherUIAattachment; afterquietperiod, inspectguard/sourcefixedreasons and(ifReady)RAMStart5-10frames/Stop/CPU-RAMtimeline/Pause/ownedworkerproof/Close. NativeAPIs/profile/bounds unchanged:combined-hardware-preview-v1,ordinarytoken,current23H2,onePhysicalDrive0 access0/RAE1query,PDHGPU/disk,600readsOR600s,controller240s,baseline10/bootstrap10/read2/idle10/cleanup5,350MiB/CPU2percentx3. Firstfault/no retry;onlyhelddirectUIcontingency,unconfirmedworker/forcedexitFAIL-Inconclusive. No writer/filelab/AppData/Admin/ACL/Windows/Phase02. Quiet-run results cannot eliminate externalUIA/startup/provider/OS causes or closefullaccuracy/endurance.

Packet artifacts/phase01-integrated-followthrough-20261115-01/runtime-packet.json SHA2569501DD084C7FA6225A4F376273765F482F47B6D0B503D959E688DE207AD55474;owner-review.json SHA256CAE4CDAF4A7ABB7C48FB05CAC9103745B5D8363C6018AD2B352F349E48D27B39. ControllerASTparsePASS,unboundPENDING_OWNER_DECISION;actualreadonlypreflight14hashes/4ancestors/6runtime+2storage+1PDHMicrosoft signaturesPASS,targetabsent,no privatefile/UI/nativecreated. ComputerUseinventoryconnectionchecked. Everyoldgrant remainsconsumed. Scopeapprovalmust precedeexecution;singleliteralbinding/byteequality/hashreceipt asreviewed,no repeatedapproval for unchangedmetadata. Prior814/814engineering evidence retained,not a newlyrunfullsuite. HR12/M03/B/E/F/humanCommercialG03/fullPhase01remainOpen;finite completionbacklog is in PROJECT_STATUS,not anotherADR/design document.


## Consolidated application delivery - 2026-11-14

Portable source checkpoint65f705b131142e040cf8fbb41ea5441a374b7a32 rebuiltRelease0warnings/errors and packaged once at artifacts/Nexalyt-Phase01-Combined-20261114-01. Independent14hash/byte/file-set checksPASS;14runtimefiles+README/review,noactivationmanifest. NormalinactiveUIclose observed,0returnedtargetwindows;noheldUIkernelExitCodecaptured. Package receipt delivery-package-result.json. Defaultinactivepackage is a concrete integrated artifact,not qualifiedLive/F/Phase01acceptance. NoZIP/nativeactivation/privateLabmutation ornewtrial.

Owner requests one integrated Phase01 delivery. Existing functions now share4sections: Live(default),History/Recording,Hardware,Details. Toolbar keeps Pause and all RAM actions visible; each section scrolls independently. Start RAM recording navigates to session review,Stop leavesLive independent; no new poll/provider/native/worker/storage path. Hardware exposes11 fixed coverage entries including unqualified GPU/disk/NVMe and N/A thermal/clocks/power/VRAM/power-state sources,not a hardware-support verdict. Source schema/history/ring/queue/Preview limits/architecture/roadmap unchanged.

Final full814/8140skipped,Release0warnings/errors,format/config/lockedrestore-audit/source182/secrets/nativeguard30/packaging27 PASS. One new compiled/control scenario uses6supplied frames,real WPFStart/Stop recording handlers,3retained frames,metric/timeline/review and4sections at560/960 widths with no additional provider reads. Actual defaultinactive EXE opened,Live/History/Hardware/Details inspected; fixed tabs/actions remain visible,no collector was enabled; normalClose. Not new native monitoring/accuracy/DPI/endurance evidence. Receipt artifacts/phase01-combined-qualification-20261114-01/delivery-result.json;delivery-final-814.trx/delivery-verify-09.log.

Preserved failures: navigation02/03/04hung before monitoring because initial tab selection assertion preceded WPF selection and failure cleanup lacked Dispatcher drain. Set SelectedIndex0 and correct fixtureClose; subsequent05passed. Full06caught instance-binding analyzer,07rejected untyped coverage DataTemplate,08caught old scroll scenario no longer overflowing. Fixed instanceautoproperty/typed template and exercise expanded Hardware overflow; additionally assert allRAMbuttons inbounds. Visual review also fixed initial global-scroll navigation loss and clippedRAMbuttons. No test removal/suppression/skip, native retry or user-data deletion.

Fixture baseline and final30-frame profiles are recorded; new normalLive only lays out selected view, while the peer scenario intentionally switchesLive/history eachframe. Those are different visual workloads from the old whole-page view,not a controlled before/after CPU comparison; no real CPU/GC/RSS improvement or fix of the actual16s CPUguard is claimed. CPU attribution remainsInconclusive. PDH actualPdhMachineMetadataInvalid still lacks raw shape proof; official Microsoft counter-info/counter-path/AddEnglish contracts were checked without a justified validator relaxation. No speculative native change or unsupported-hardware conclusion. NVMe exactcause remains unobserved. Namespace primitive success doesnot closeHR12/filebackend; M03/humanG03/E/F and owneracceptance remain. NoPhase01PASS orPhase02.


## Combined Preview stopped by resource guard; diagnostic loss fixed - 2026-11-14

Owner call_719bcdfb7ddc43bd9f93282cbdbe3cd3 granted ONE combined runtime attempt. Bound only ExpectedApprovalReference; before6E7D8ED1...143A6EAC/after0EF0A3D5...E575B120, reversible byte equality checked. Frozen b29b3c3/14artifacts and exact packetE7DBEEBF...22BA50 passed fresh standard-token preflight. One UI reached Ready with10common Measured cards,0Synthetic observed; rolling history6frames/5numericCPU (min1.86335,max3.53635,samplemean2.67573%). At16.12s the unchanged CPU guard stopped Live:2.9859%,2.1002%,2.0189% effective-capacity intervals,20logical processors. Last guard UIprivate171.49MiB/worker16.70MiB; paired observed workerCPU31.25ms/interval forlast2points. UIA/startup/rendering not separated; no demonstrated allocation hotspot,GC,no-leak,normal performance or dGPU verdict. No guard relaxation/profiling/native retry.

New actual PDH fixed reason PdhMachineMetadataInvalid narrows the old generic failure to machine metadata/path validation. It does not identify which metadata shape failed, prove OS unsupportedness or authorize relaxing local-only binding. NVMe exact reason was not observed before safety stop cleared startup cards. This is an evidence-loss defect, not a demonstrated storage API failure cause. RAM Start/Stop and selected timeline/same-frame scenario NOT executed on this source; old4ed8204 evidence stays separate. Read-only inspection after stop, then normal Close; no restart or collector retry.

Worker observed retired=True/cleanup pending=False/exit0. Separately, held UI kernel exit0/not killed at62076.7096ms,0returned targetwindows. Postflight14hashes/21trusted paths/6runtime+2storage+1PDH Microsoft signatures unchanged,active manifest retired uniquely,noACL change. Wrapper sparse40.22s UIprivate226.92MiB/resident302.62MiB includes UIA/post-stop;not normalLive performance. Receipt artifacts/phase01-combined-qualification-20261114-01/result-final.json (bounded<16KiB); original review/claim/hash/controller/kernel/postflight preserved. Grant USED1/1; candidate inactive. Functional combined qualification INCOMPLETE; no Phase01/Beta PASS.

Production follow-through reuses MainViewModel and existing storage Advanced Details: one fixed-code/count/source-quality/UTC summary survives Stop/fault without retaining source values/aliases/path/exception. Unknown reasons are replaced by UnrecognizedReason; no extra polling/native/API/dependency/fileoutput. Current storage cards still clear; retained text is explicitly historical/not current/not saved, cleared for renewed session/disposal. This cannot recover the already-lost actual NVMe reason. Final40/40focused/full813/8130skipped,Release0warnings/errors,format/config/lockedrestore-audit/source182/secrets/nativeguard30/packaging27 PASS. Engineering receipt artifacts/phase01-combined-qualification-20261114-01/engineering-result.json; actual receiptSHA2568D40C5A0A40AF0499BD080EC08CC793037EFD39E5816A3E0985F1B0039564539. Native pins/factories/dependencies unchanged. No new runtime was executed for this correction. HR12/M03 Open,human G03 Commercial Pending; no Phase02.


## Real namespace blocker resolved; qualification remains - 2026-11-14

Approved call_ba8dd69e source b29b3c3 actual NTFS smoke PASS:CreateNew empty partial,one NtSetInformationFile10 nonreplacing rename,same-source/final-name identity/security check,readonly metadata recovery and disposal. Helper124.1444ms,kernel exit0,not killed;post7hashes/13trusted paths/7Microsoft signatures unchanged,one0-byte final file preserved in Nexalyt-FileLab-20261114-01/data. No payload read/written,IsValidRecording=false;no writer/AppData/ACL/OS/old-data/collector effect. Grant USED1/1,no retry. Receipt artifacts/nt-rename-lab-20261114-01/result-final.json SHA256F4DA7E072DC8981447B636C7BCF7B5DCF32362458D0774433FED8578A3D7FE49. Short process missed periodic resource sampling:zero counters are not no-work or performance proof. Old Win3287 failures stay failures; this demonstrates a usable native contract alternative,not the exact rejected Win32 member or all-build compatibility. HR12 remains Open for real reparse/hardlink/parent races/negative ACL and data-content/durability/I-O fault cases;namespace success doesnot grant file backend activation.

Latest portable b29 package14hashes rechecked,actual inactive Dark startup/normal Close with0returned windows,clear unactivated-build guidance,no nonexistent collector debug line,no saved/synthetic hardware. UI kernel exitcode notcaptured,so notclaimed. Current runtime review artifacts/phase01-combined-qualification-20261114-01/owner-review.json SHA256CC34E41AB119BD068662C3BB3DC3190FD1DD45CDB83B03A9A14A084A653D2748;packetE7DBEEBF8CBBCB09305BEC03FFAEE9FDE96DDC447D6E1427AA4BA9072122BA50. Reuses existing14b29artifacts;no anotherbuild/candidate. Read-only preflight14hashes/4ancestors/9Microsoft signatures/fresh target PASS;unbound controller rejects NT-file-only grant. No hardware deployment/manifest/collector started. Owner decision pending for ONE combined actual chart/RAM timeline+first precise PDH/NVMe reason observation;old generic receipt cannot identify its validator branch. A short focused primary-doc review found no justified PDH validation relaxation;verdictJSON retained instead of repeatingresearch/tests. M03/B/E/F/humanCommercialG03 and full Phase01 acceptance remain separate.

## Approved rename correction and portable follow-through - 2026-11-14

Owner14Nov `call_ba8dd69eaf61490082fd3ff09b16933e` approves replacement of the one rename binding by System32/ntdll NtSetInformationFile, fixed FileRenameInformation10, exact canonical-LF source6F90946474627AAED3091C09D1D031750A3928A5BACB969ACFBA42BF2DCD8747 (five file/21 total imports unchanged). CODE/FIXTURE plus ONE conditional empty-file lab at C:\Users\DIABLO\Nexalyt-FileLab-20261114-01 after gates/checkpoint/7frozen helper hashes and actual standard-token ACL/reparse/signature preflight. Bounds15s/128MiB/2000msCPU/5scleanup, only exact created held helper may be terminated, no PID/name/tree kill, no retry. No links/races/ACL/crash/sleep, content writer, disk recording/AppData, hardware collector/GPU/reference, Admin or OS/old-data modification. Namespace verification is not content/durability/HR12 PASS. Conditional lab tied to exact reviewed source/build provenance, not repeated approval for metadata-only artifact hash changes. Current state: code applied and74 focused checks pass; full gates/runtime pending.

Actual buffer follow-through e70c4f2: aligned102-byte Win32 SetFileInformationByHandle still Rename87/PublicationUncertain,103.77ms/kernel exit1/no kill; root02 contains one0-byte .partial, no payload/ACL/old-data/OS effects. Root01/evidence preserved. Receipt artifacts/host-file-padding-20261113-01/result-final.json SHA256CD800BECA3E3DC3DE682307B0238A3463E4D22ABE2B5B26456ABD8CE6E822494. This disproves padding alone as a fix, not a proven general Win32 incompatibility or unsupported-Windows verdict. Native alternative preserves held roots, same-object/final-name validation and no-replacement; no absolute path/CWD fallback. Microsoft documents [NtSetInformationFile10](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/ntifs/nf-ntifs-ntsetinformationfile), DELETE access and user-mode Ntdll entry; actual qualified behavior still pending.

Portable packaging e70c4f2 now PASS actual14 allowed artifacts/1,006,400bytes +README/review, independently hashed, no activation manifest. Fixed real PowerShell singleton-array unwrapping bug, which failed before output creation; script/source/30boundary/27packaging checks passed. CI package step remains no-upload/no-launch. `artifacts/Nexalyt-Phase01-Preview-20261113-01` is unsigned inactive development, not usable Live/Beta/F acceptance. New actual EXE opens Dark/N-A, maximize and Alt+M/End selector work; normal Close and0windows/0exact collector processes observed (no retained UI kernel exitcode). Three4s inactive points159.16MiBprivate/222.86MiBresident; no CPU counter increment at its resolution, NOT zero work/no-leak/endurance/dGPU/normal Live PASS. Resident200MiB target unmet. New UI code clarifies known unactivated path failure and hides nonexistent collector metadata; strict trust/activation checks unchanged.

Focused74/74 on approved NT source including signature/return/error privacy and terminal32/STATUS_PENDING/INVALID_PARAMETER/ACCESS_DENIED; no imported method called. First apply guard caught raw CRLF versus canonical-LF checksum; no native source was applied then; focused-01 verifies OLD binding only and is not NT evidence. Verified exact canonical6F909... before applying; raw proposal/review untouched. Final full verify809/8090skipped,Release0warnings/errors,format/config/source182/secrets/nativeguard30/packaging27 PASS. Receipt `artifacts/phase01-product-finish-20261113-01/nt-engineering-result.json` SHA256`32889C2954429F07655DDFC28A3AE28CFDED66B62A29AD7EF013247ECADB3683`. Actual conditional NT lab follows, not another unchanged Win32 retry. HR12/M03 and all B/E/F obligations remain; no disk writer/factory/collector/Phase02 activation.

## Product follow-through across A-F - 2026-11-13

Owner reiterates full Phase01 delivery, not a stop at each small checkpoint. Delivered actual UI operations: timeline/keyboard slider and source-table selection, source session+sequence pin across metric switches, chart cursor and all numeric capabilities from the selected frame. Follow latest moves the cursor without stealing table focus; eviction clears selected values rather than silently substituting another frame. Reuses existing bounded frames and one shared typed MetricCard template for Live/review, no extra polling/native/dependency/data source. Scalar selection + one <=64-card projection; expired frame references cleared. Recording300frames/8MiB/5-source-minutes and all worker/Preview limits unchanged; GPU/storage sidecars and disk writer are not added.

Focused29/29 passed after fixing two selection/template regressions without weakening tests. Shown clearly marked SUPPLIED DATA/NOT HARDWARE check1/1: capture retained13, Live35 then44/51 after Stop Recording, timeline sample3/13 selected and cursor matched source time; normal Alt+F4,0fixture windows. Off-screen expander input rejected by Computer Use; same-frame card appearance was not visually certified. Existing compiled control tests verify its items/bindings; source0/missing/metric-switch/301-frame eviction and stopped RAM review are covered. Prior red/failure TRXs preserved, not counted as PASS.

Recording fix from new official-source evidence: conservative x64 rename buffer sizeof24+payload, replacing20+payload+2; exact details in ADR0014,60/60 scoped fake/ABI cases green, old allocator fails strengthened layout case. Native canonicalLF pin50350CABE2A5C3FDA15CE7DB524B2D23664131FE5F4D7F968163B79E2E694A05; no import/flag/access/factory change. No corrected native trial yet; error87 cause/resolution remains unproven and HR12 Open.

Added scripts/package-preview.ps1 for a reproducible portable development folder: clean checkpoint + exact build revision,14 allowlisted runtime artifacts held/hashed, pinned10.0.14/no rollforward, CreateNew output and no recursive copy. Outside-artifacts/existing-target/dirty-source checks reject3/3 without output effects. No preview.json/lab.json, process launch, install, secrets/PDB/test/recording or overwrite. Inactive folder is NOT usable Live qualification or full F acceptance. Final verify806/8060skipped,Release0warnings/errors,format/config/lockedrestore-audit/nativeguard30/secrets/source182/packaging27 PASS. Source-gate test now verifies exactly one external theme plus both panels using the one typed card template; no assertion removed/suppression. CI runs inactive packaging after verify without uploading binaries. Actual package generation follows source checkpoint. Receipt `artifacts/phase01-product-finish-20261113-01/engineering-result.json` SHA256`EDF5ED471A66231AAA93A68D567138B46012E819737FA4895A8EFFA1CD646602`; final TRX and both failed full runs preserved. Source manifest adds only this script, no reordering.

Finite remaining acceptance scope (not an invented completion percentage):

| Milestone | Current result | Still required for full acceptance |
| --- | --- | --- |
| A | Common CPU/RAM/power/capacity/inventory previously actual; new RAM UI supplied-data verified | Current product artifact actual Live integration, deployment/cleanup evidence |
| B | PDH/NVMe decoders/adapters code; actual N/A remains | Precise actual source failure and supported sensor capability coverage incl temperature/clocks/power/VRAM; no fake unsupported verdict |
| C | RAM recording/review/timeline and numeric memory codec | HR12 actual/adversarial proof; file content/flush/publication/recovery/quota/retention/playback/consented deletion and sidecar coverage |
| D | Functional Modern Dark, reused typed cards, chart/timeline/accessibility labels | Actual DPI/keyboard/high-contrast/normal-use resource qualification |
| E | Regression and short supplied-data evidence | Source parity, GC/resources/no-leak, real sleep-wake/8h/dGPU and serviced Windows; no Beta/performance PASS |
| F | Inactive portable packaging command | Verified artifact, usable authorized Live delivery/support limits, no serious unresolved defect and final owner acceptance |

Do not silently treat the owner's whole-Phase01 goal as acceptance, an8h/new native/OS privilege grant, or permission to enter Phase02. Runtime decisions must be concrete and grouped, never another unchanged candidate/research loop. G03 HUMAN Commercial Pending is separate from safe engineering. Continue independent authorized work until only actual external/risk decisions remain.

## Current-host limited filesystem smoke - 2026-11-13

Latest direct owner instruction: use the current laptop safely without affecting other data/settings. Scope limited to one new private sibling of UserProfile,7 allowlisted helper artifacts and one empty generated file; no personal data, AppData, collectors, ACL repair, hardlinks/junctions/races, crash/suspend or OS configuration change. One attempt only,15s/128MiB private/2000ms CPU guard; only the exact held helper could be terminated. Target was absent, ordinary x64 token, source f301126. Microsoft runtime/System32 signatures and actual inherited owner/ACL/reparse paths passed preflight. Host23H2 remains Compatibility Development Lab, not M03 qualification.

Actual outcome FAIL: OpenRoot and empty CreatePartial reached RenameAndVerifyNamespace; SetFileInformationByHandle returned Win32 87, surfaced as PublicationUncertain/NativeStage Rename. The receipt does NOT identify the rejected parameter; do not blame OS, declare a proven ABI fix, weaken validation or rerun unchanged. Microsoft documents a relative name with RootDirectory and FileRenameInfo class3; documentation does not prove this call's correctness. No new import/fallback/absolute path is justified by87 alone.

Helper kernel exit1 confirmed, Forced=false, no guard fired,111.5689ms. Periodic resource sample missed this short process: zero recorded counters are NOT zero CPU/RAM or performance PASS. Postflight7artifact hashes/13trusted paths/7Microsoft signatures; one generated .partial, length0, not reparse; no deletion/ACL change. Preserve `C:\Users\DIABLO\Nexalyt-FileLab-20261113-01` (runner+data), including `5595c3356ea94892b19a45df80b4d946.nxlrec.partial`. No recording payload read/written, final rename/reopen/recovery NOT successful/reached; an empty file is not a valid session. No claim that OS/CLR creates no incidental caches/events.

Evidence: `artifacts/host-file-smoke-20261113-01/result-final.json` SHA256`9D230DA91A4A9B05FF2D535C6595CC907F931595DC885927C9141538A7ED4E5D`; original claim/preflight/helper/postflight/controller review/packet preserved and hashed there. Supervisor default is read-only; claim prevents another attempt. Application factory/source pins/import21 unchanged, no UI/native collector launched, no system security/settings changed. Earlier805-case Release verification remains prior code/fixture evidence, not this smoke's result. Source unchanged; only documentation/source checks need rerunning for this record.

Latest owner designates the current laptop, limited to safe synthetic fixtures with no other changes. One bounded nonadversarial host smoke is now USED1/1: root acquisition and empty CreateNew passed far enough to reach Rename; SetFileInformationByHandle returned Win32 87, PublicationUncertain. Helper exit1 was kernel-confirmed without termination; preserve the zero-byte .partial, no retry or ACL repair. Diagnose only evidence-backed parameter/ABI issues in code/fixtures; the exact cause of87 is not yet established. No fallback to absolute-path publication or weaker containment. HR12 remains Open: metadata-only final reopen/recovery, hostile links/races, content/flush/durability and OS-fault qualification were NOT reached/proven. Current-host designation does not authorize adversarial link/ACL/crash tests or disk-recording activation; isolate those risks before any later runtime. Continue independent A-F features; no new collector grant, AppData, Admin, OS change, Phase02, merge/push or human G03 sign-off.

Earlier code/fixture sections below describe the pre-smoke checkpoint and are superseded by this result for runtime status only; all safety/product requirements remain.

## Dormant handle-boundary delivery - 2026-11-13

Owner `call_f9f181d2c386493d9cd6de7d259c82a8` approved the exact five-binding CODE/FIXTURE scope. Implemented dormant `RecordingFileBoundary` + `WindowsRecordingFileApi` in Telemetry: held root/ancestor chain, same-handle identity/type/reparse/link/owner-DACL checks, bounded exclusive generated partial/recovery handles, nonreplacing rename plus final-name metadata identity verification. No file data reader/writer, app registration or actual imported-method invocation. Current declarations21, original16 unchanged. Native/policy source pins are `042454062267595C474DCDFE2DF6B3801CA471A082AE4F12769A8CA7C8D8382A` / `71932E0C74B9B27DFE850C334F3276E80FF8295B52427248F6A4943DF7EF47A2`; other source references to the dormant boundary are denied by tooling. Limits:32 ancestors/2 data handles including publication inspection/64KiB security buffer, no queue, immediate Busy for concurrency/reentrancy; failed or cancelled new objects are never deleted/truncated. Uncertain rename is terminal/no retry; late cancellation reports the verified effect without rollback or a durability claim. Fixed stage/numeric NTSTATUS-or-Win32 cause is retained without raw exception/path/SID/identity logging. Unicode parent components stay literal; invalid UTF16/control/DOS/traversal names fail before any API. The leaf remains generated GUID only.

Final Release0warnings/errors,805/8050skipped,format/config/lockedrestore-audit/source181/secrets/nativeguard30negative/packaging27 PASS. New file fixtures use synthetic nonowned SafeFileHandle integers and in-memory namespace/security models; ABI/buffer helpers never call the5 imports. Actual filesystem/root-substitution/hardlink/share/ACL/rename behavior, OS handles/performance, content flush/readback/durability, I/O hangs and HR12/M03 remain unproven. Receipt `artifacts/recording-handle-boundary-20261113-01/result-final.json` SHA256`2FCE417DFC9E0F6187BA4BBEFD8A07DDF6373B191FB23363C8BE466213BF5FF2` (6707bytes). Earlier compile/focused/intermediate receipts are preserved; no failure suppressed or used as a PASS.

NEXT: Continue ALL Phase01 A-F; CODE/FIXTURE permission for these5 bindings is already granted and does not need repeating. Owner reply `call_fdd1a791057044deb5916c67d77e1c33` confirms a separate lab exists and will be designated. Await its guest identity, Windows edition/version, localNTFS/snapshot and access details; do not guess a target, install/start a VM or run the bridge. Once identified, prepare ONE concrete scoped disposable-lab runtime decision using the current pinned code and existing ADR0014 scenarios, including exclusive-data/metadata-only-reopen, no-reparse/hardlink/parent-race, collision, denied security and cleanup/sentinel checks. No actual file operation/native method is authorized yet. HR12 stays Open and blocks file backend/recording disk; namespace verification is not content verification or Completed. Continue meaningful independent Phase01 work where possible, without unchanged HR12 research or N/A/hardware trial loops. B sensor availability/accuracy, C sidecar/file lifecycle/quota/retention/recovery, E qualification/resources and F package/owner acceptance remain. No AppData/real-data export, collector restart, Admin/ACL/Windows change, Phase02, merge/push or G03human sign-off is inferred.

## Whole-Phase01 delivery continuation - 2026-11-13

Owner delegates implementation across ALL A-F. Stop per tiny checkpoint is superseded; safety/actual permissions/acceptance and all9 groups/Phase00-06 are unchanged. The next risk decision is grouped below; Commercial G03 is not used to stop safe development.

Delivered in the existing modules/screens: internal ADR0014 numeric recording codec, bounded memory-only format validation/privacy projection, partial-tail recovery classification, caller-stream ownership and no hidden work; cached RAM-session duration/UTC/quality/gap summary; lightweight Dark selector using standard WPF selection/keyboard/automation behavior and semantic contrast palette. No app codec/file activation, native API/import/pin/host/worker/App startup change, dependency or Windows effect. GPU/health sidecar recording and file lifecycle/quota/retention remain incomplete; this numeric slice is not full C.

Final verify: Release0warnings/errors;749/749,0skipped;format/config/nativeboundary/source178/secrets/packaging27 PASS. Initial focused codec32/32; after3additional cases, final suite includes35codec cases. UI37/37. Final supplied-data shown window: correct UTF8, Dark selector, Session details shows monotonic duration/sourceUTC/explicit Synthetic counts; Stop retained12frames while Live27, normal Close and0windows. This is NOT hardware verification. First shown check1/1/37s exposed an actual mojibake regression from my accidental default cp1252 read; restored original UTF8 by reversing that single decode, checked against HEAD, strengthened branding assertion and verified final UI. Initial CS1620 formatting-expression build failure was fixed; all evidence preserved.

AGENTS/README now describe active rules/features instead of repeating many historical NEXT/trial statements. Original handover, roadmap, safety policies, native pins, old Git history and evidence remain intact. No quality/scope downgrade. DefaultWPFcache/HR12/M03/resources/accuracy/endurance/dGPU and independentHUMANCommercialG03 remain Open/Pending. No new normal-use resource measurement or leak claim.

Receipt: `artifacts/phase01-delivery-20261113-01/result.json` SHA256`BC07CFB81552873F2598337F1AC75E13EF5F8BE3153D4B12B8156CA479EA1F2D` (5452bytes), including exact source/evidence hashes. Latest actualnative flow stays4ed8204; grantcall_8cf38eeb isconsumed. No newcandidate,activation,collector orsourceZIP.

NEXT: Finish ALL Phase01 A-F under owner engineering delegation; keep one finite backlog, continue independent work instead of stopping per checkpoint. Next security boundary: proposed HR12 CODE/FIXTURE permission at `artifacts/phase01-delivery-20261113-01/hr12-code-authority-review.json` SHA256`8BEF1BC3B84DCE552C35A10AD221E05F05761D357E973E0EE24E17B66DE49BB6`:5 private System32 bindings for held-root relative creation, same-handle identity/link/ACL checks and nonreplacing publication. Native guard stays16 imports; bridge is NOT implemented/approved/invoked. If approved, implement this candidate with ABI/ownership/fault fixtures and existing codec, without actual file operations or app activation; no new design loop. Actual HR12 and M03 need a separately authorized disposable serviced Windows11x64/localNTFS lab; current host is not that environment. B still needs a single justified approved hardware qualification to observe the already-added fixed source reason codes; no unchanged N/A trial or fake unsupported verdict. D functional Dark/session details delivered; E accuracy/resources/sleep-wake/endurance/dGPU/supported-client and F usable package/owner acceptance remain. No native grant is renewed by Continue or whole-phase delegation. No Admin/OS/ACL/AppData/diskrecording/Phase02/merge/push authority is inferred.

## Actual Chart/RAM common-source Preview - 2026-11-13

13 Nov Chart/RAM Preview completed on source `4ed8204`. Owner approval `call_8cf38eeb06c247fea11b2b12522487cf` is USED 1/1. AutoLive produced 10 measured common cards, zero synthetic cards. Start/Stop RAM capture retained 21 frames; Live progressed independently through 52 to 66 frames. CPU/RAM selection, source UTC chart axes, units and Min/Max/sample mean were observed in the real UI. Pause retained history and confirmed worker retired=True, cleanup pending=False, exit=0. Normal Alt+F4 closed the owned UI: kernel exit=0, killed=False, 111559.2712ms, no matching windows. All 14 postflight hashes and 6 runtime signatures match; no ACL/Windows changes. The active manifest was preserved uniquely as `preview.used-chart-ram-20261113-01.json`; no `preview.json` remains. No retry/restart/reactivation is authorized. Receipt `artifacts/chart-ram-preview-20261113-01/attempt-01-actual-summary.json`, SHA256 `17D5BE040A075A80F41E4D483B5C424A28F4AE18B8D080ADB565E2B362A063F5`, 3971 bytes.

This is scoped functional evidence, NOT Phase01/accuracy/performance/endurance/release acceptance. PDH/NVMe/GPU counters stayed OFF; Clear was not clicked and remains compiled-fixture evidence. Five sparse UI-only resource points sampled max private 257.152344MiB and resident 337.347656MiB; last sampled CPU8125ms at100199.7243ms. These include startup/Live/UI Automation/post-Pause and omit worker/GC: no leak or normal-use performance conclusion. The resident200MiB target was not met at sampled points. Optional diagnostics stayed OFF; no retained resource guard failure. HR12/M03, supported-client/accuracy/resources/sleep-wake/endurance/dGPU qualification and independent human G03 Commercial remain Open/Pending; default WPF cache issue remains Open.

NEXT: Continue independent milestone C within the existing ADR0014/HISTORY-RECORDING contracts: implement and verify the bounded managed recording format/privacy projection using memory streams only, if required by that existing contract. Reuse the delivered RAM session/history/UI; no file backend, AppData/export, new abstraction/dependency/native API or repeat HR12 research. Do not reopen unchanged GPU/SSD N/A trials or prepare another identical Preview packet. All native runtime grants are consumed; no collector restart, longer run, filesystem bridge or Phase02 without its required approval. Keep safe feature-branch checkpoints, no merge/push; owner retains final Phase01 acceptance.

## Live/History chart and RAM Preview flow - 2026-11-13

13 Nov Live/History chart+RAMflow delivered:oneUIcontrolreusesexistingboundedHistoryReadings,UTC/sourcecaptureaxis,units,Min/Max/Avg(samplemean),realzero andexplicitNA/gaps;noextra polling/timer/collector/dependency. Stablefriendlymetricchoices;actualcompiledWindowStart/StopRAM/review/select/clearwhileLivecontinues. Recording canstartonlyinsidealready-runningapprovedLive,notlaunchprovider;300frames/8MiBaccounted/5sourceminutes/closeclear/no-overwrite gates unchanged. DarkchartnearLivecontrols,exactsampletableexpandable;weakcollectionhandlersdetachonUnloaded.16nativeimports/pins/Appstartup/host/workerunchanged.

Full714/7140skipped,Release0warnings/errors,verify/format/config/boundary/source176/packaging27 PASS. Pixelgap/zero/time/extremerangetests andcompiledcontrolflows verified. ExplicitSynthetic NOT HARDWARE shownUI:27RAMframesretainedwhileLive56->69,CPU/RAMselectionworks;first75sfixturedeadlinelimitcausedautoClose(FAIL/Partial,preserved). Separatevisibility/normalClosecheckPASS1/1/28s,UTCaxisandgapvisible,windows0. Noactualcollector/newprivatePreview/nativehardwareevidence. Receipt artifacts/live-history-chart-20261113-01/result.json SHA256D30A1D2D8B171EF0C6F5B49F9A3BD4D32D22629E6ACBD91AA4A81CEE68834D88. DefaultWPFcachefault/remnantaccuracy/performance/GC/dGPU/endurance/M03/HR12/G03HUMANgatesOpen.

Implementation usesexistingWPF[StreamGeometry](https://learn.microsoft.com/en-us/dotnet/api/system.windows.media.streamgeometry?view=windowsdesktop-10.0) and[weak collection notifications](https://learn.microsoft.com/en-us/dotnet/api/system.collections.specialized.collectionchangedeventmanager?view=windowsdesktop-10.0),notanexternalchartlibrary. OnlydisplayexistingDTOs;actualperformance/heap/no-leak/endurance notprovedbyboundedarrays orpixeltests. Syntheticvisiblefixtureflag/providerexistsONLY inTests,neverproductionassembly/profile/CLI. DefaultCIalwaysrunsactualcompiledcontrolassertionsnonshown;optionalcontrolledshownbranchisexplicitlyNOT HARDWARE andbounded75s. Firstshownrecordflowcaptured27whileLiveadvanced56to69,firstClosemissedfixturedeadline;failurepreserved. Separate28scheckshowedUTCaxis/NA gapandnormalmanualClose,1/1PASS/windows0. No newnative collector orprivatecandidate.

Prepare ONE consolidated common-source Chart/RAM Private Preview review from this verified source using existing controller scaffolding;CPU/RAM,power/battery,C:capacity,displayinventory only,PDH/NVMe/GPUcounters OFF. Freeze14 reviewedartifacts once forsourceidentity;do not repeatunchangedtests/research. Runtime remainsdisabled untilfresh exactownerpermission. Proposedfunctionalcheck:AutoLiveCPU/RAM charts,Start/StopRAMcapture independentofLive,CPU/RAMselection/retainedhistory,Pause/workerexit/Close;clear isalreadycompiledfixtureverified,not a requiredcomputer-use data deletion. Preservebootstrap10s/read2s/idle10s/cleanup5s/600reads-600s/resourceguards andoneattempt/no retry. GPU/SSD sourcesstayunqualified,HR12blocksfiles;no newnativeAPI/Admin/OS/ACL/AppData/diskrecording/Phase02/merge/push. AfterthisfunctionalPreview,continueclosedmanagedcodec/privacyprojection inmemorystreams underADR0014,notafilebackendfacade.

## Independent RAM session and Dark delivery - 2026-11-13

13 Nov owner direction supersedes the old next-hardware-packet loop: no new native run or unchanged N-A retry. Use existing evidence,fix only proven mismatches,continue Recording/HR12 andModernDark independently. Existing source-verdict inartifacts/ram-session-dark-20261113-01:actualPDHreason is ourinitializationpathvalidator/retiredquery state,not anOSstatus;whichof5sitesunknown. ActualNVMe oldmappercollapsed1/50/87 atopen/query;exactcode/stagecannotberecovered. No evidence justifieschangingtheAPI,looseningpathchecks,clearingRAE,elevatingorcallingotherdevices. No hardwareunsupported/Phase01PASS claim.

Delivered bounded RAM numeric session capture/review/clear andModernDark theme. Start/StopRecording isRAMonly andindependentofLive;300frames/8MiBaccounted/5sourceminutes,stopatlimitwithoutdroppingcapturedframes,oneunclearedsession,noqueue/file/extrathread/timer. GenerationfencesinflightStart/Stop,sourcegaps/provenancepreserved;Stop/faultendscapture,Closedisposeclearsreferences. Existinghistoryselector/table reused,shorterviewtailbugfixed. Twoindependentstoreshavecombined600references/16MiBaccountedpayloadupperbounds,not aprocessheapguarantee. NumericcapturedoesnotincludetheGPU/healthsidecars orreplace durableRecording/playback/recovery/retention/HR12.

Full703/7030skipped,Release0warnings/errors/verify/format/config/boundary/source174/packaging27 PASS;aftervisualMetriclabelfix,targeted13/13WPF/configpassed. Process-onlyIntermediateOutputPath isolation retained,defaultWPFcacheissueOpen. One defaultinactive/N-A Darkwindowopenedandnormalclosed(UIkernelExit0/windows0),noPreviewmanifest/collector. RAMcapturewasmanagedfixtureverified,not anewhardwareLive trial. HighcontrastpaletteandownedsubscriptioncleanupcheckedwithoutchangingWindowssettings. ActualnewCPU/RAM/GC/dGPU/endurancecosts unmeasured. Metadata-onlypublicAPIprobe10.0.14stilldoesnotestablishHR12;filebackendBLOCKED,no bridge. Receipt artifacts/ram-session-dark-20261113-01/result.json SHA256B6132E6E6889F93CF01FA48D09A53F7B18F9EBA83805920930919E28A8709AA2. Failuresandabortedevidencepreserved,notcountedasPASS.

Technical decision, not an invented root cause: `PdhCounterPathInvalid` comes from the existing initialization validators;failure retires the query and later snapshots retain N-A/zero entries. It does not tell which validator/input shape failed. `NvmeQueryUnavailable` in actualf3a581c merged native errors1/50/87 at bothopen/query,so neither exactcode norstage can be recovered. See artifacts/ram-session-dark-20261113-01/source-verdict.json for falsifiable alternatives and conditions. [Microsoft PDH procedure](https://learn.microsoft.com/en-us/windows/win32/api/pdh/nf-pdh-pdhaddenglishcounterw) matches AddEnglish/GetCounterInfo/localized expansion/Add. [Microsoft NVMe guidance](https://learn.microsoft.com/en-us/windows/win32/fileio/working-with-nvme-devices) supports controller-scoped adapterprotocol queries with512-byte log length. This is API-contract support,not proof actualdriver/RAE/access works. Do not change property49 to50,clearRAE,try otherdevices,adddependencies orrelaxpath checks without a demonstrated mismatch. KeepoptionalvaluesN-A andqualificationOpen;not permanentunsupportedhardware. No newB packet/lab/testwithout a concrete newhypothesis+criterion;doC/Dworkinstead.

Remaining finite C/D work:closed privacy projection/codec inMemoryStream orfaultingstream under existingADR0014,then lightweight boundedhistorychart/finalusability. Filesystemidentitybridge+isolatedadversariallab remainsaseparatepermission/evidence boundary,not solved by RAMcapture ormanagedAPIreflection. No empty writerfacade orplaceholderbackend. Actualexpenditure/accuracy/endurance andM03/G03gates remainseparate. No Phase02.

Continue independent Milestones C/D: implement the existing ADR0014 closed managed recording codec/privacy projection with in-memory/faulting streams, then a lightweight history chart using the existing bounded frames. No file backend/facade/AppData or filesystem bridge before HR12 authority/evidence. Keep GPU/SSD sources unqualified; do not create another N-A packet/test/Preview without a new falsifiable site/native-code or documented contract hypothesis and criterion. Existing5f77ad6 fixed reasons can be observed only in a separately approved future functional Preview,not an automatic standalone retry. Preserve the proven f3a581c common flow and all A-F/nine modules/Phase00-06. Native scopes are USED;no new collector/API/deployment/reactivation/Admin/OS/ACL/recording-file/Phase02/merge/push authority. HR12/M03 Open,G03 HUMAN Commercial Pending;no release/accuracy/performance/endurance PASS.

## Actual bootstrap-fix Preview and focused follow-through - 2026-11-13

13 Nov actual consolidated Preview COMPLETE, owner call_4b1f3d27128d4fa8af98354c5355c8c1 USED1/1, source f3a581c. AutoLive reached Ready,10 common numeric cards Measured,Intel UHD/RTX4060 display descriptions,Pause at91 RAMframes;worker retired=True/cleanup pending=False/exit0. Normal UI kernel exit0,UiKilledFalse,159015.2311ms,targetwindows0. Optional PDH empty/PdhCounterPathInvalid and8 NVMe N-A/NvmeQueryUnavailable => hardware PARTIAL,not qualification PASS. Newcandidate Hardware-PrivatePreview-20261113-02 inactive;preview.used-bootstrap-20261113-01.json SHA2567255C0D49283E4824CE05AB706A3B1D4864AE8CB93A071E5DC0B8D9EDBA56469 preserved,no preview.json. Pre14hashes/23trustedpaths andpost14hashes/21paths plus6runtime/PDH/2storage signatures unchanged;no ACL/Windows mutation. Actualsummary artifacts/bootstrap-preview-20261113-01/attempt-01-actual-summary.json SHA2561F19E426674031631F1CE58D9EC7587C56BA29AF9D5DAC8720A59DAF9FDD09B5;summary+bounded UI observations7779bytes.

13 Nov follow-through CODE/FIXTURE only:actual generic failure codes cannot identify the PDH validator site or NVMe1/50/87. Replaced only5 PDH rejection literals with fixed site codes andadded contract allowlist entries;split existingNVMe1/50/87 map into fixed Win32 reasons. No validation/API/query/timeout/cleanup/composition change or rawpath/name logging. NVMe API class unchanged;canonicalLF source pin now808D4C0FFA029CA93FA38E1B6A74CAE3D92098EF8BB384B2AC878CD37B2B3F4E. Red33cases/16expected failures thenfull695/6950skipped,Release0warnings/errors,verify/format/config/boundary/packaging27/source174 PASS. Receipt artifacts/source-failure-detail-20261113-01/result.json SHA25613B13148D6D47D4C9B8B5C3623FE621234536ADF36EB86FCA1B6D44D922F58EC. No second UI/native attempt,newcandidate orruntimegrant. DefaultWPFcache fault Open;process-only intermediate isolation retained.

Resources:6sparseUI-only samples,maxprivate269.058594MiB/resident340.625MiB,lastCPU17484.375ms at130112.1063ms. UIA/startup/live/postPause included;notnormal-use CPU/GC/no-leak/endurance/dGPU proof.200MiB residenttarget notmet atsampledpoints. ActualNVMe failure may be1/50/87 inoldmap;whichcode andopen/querystage unknown. No driver-retention/access/accuracy conclusion. UI text can spanrefreshframes,not an atomicreferencecapture.

Focus Milestone B GPU/SSD acquisition using the new fixed error diagnostics; actual PDH rejection site and NVMe native code remain unknown. Prepare at most ONE consolidated hardware Preview decision using the existing scaffold/current reviewed source if new runtime evidence is needed; no duplicate research/unchanged suites/candidates. Do not relax path/query validation or increase time/resource budgets speculatively. Owner call_4b1f3d27128d4fa8af98354c5355c8c1 is USED1/1; no deployment/reactivation/collector/native authority remains from this attempt. New code is fixture-verified only. Preserve common AutoLive, independent Recording controls, 300-frame bounded RAM history, all A-F/nine modules and Phase00-06. HR12/M03 stay Open; G03 independent HUMAN Commercial Pending. No Admin/ACL/Windows change/recording/AppData/Phase02/merge/push.

## Bootstrap-fix consolidated Preview readiness - 2026-11-13

13 Nov consolidated bootstrap-fix Preview PREPARED ONLY from f3a581c. One revision-alignment Release build0warnings/errors;14hashes/8versions verified. Changed controller fixture:14copies/16leases,2launchownership/5ownedUI mocks,13unbound denials/defaultdenial andmanifest containment/preservation pass with MOCKED ACL only. Read-only preflight4ancestorpaths/6runtime+PDH+2storage signatures passed;targetabsent. ComputerUse connected/noinput/no launch. Runtimepacket D3F40802E58AA72DDFF4D2C16480E04E61713CB9C881CA6A16708E665369301E;exactCRLF controller FBCBBB5867501D73D3079702D67E021FC9E9DB485A1DA587A6273A3F972D1D83. Not actualdeployment/control/hardware proof;no new permissions/gates changed.

Owner decision packet: `artifacts/bootstrap-preview-20261113-01/owner-review.json` SHA256 `F4DF731249FF973E47A8046C5EADD2AAB08236FE78835B66B508E809D0146401`. Frozen source `f3a581cce068a3d1a620aca2d5ef045353fef556`, new proposed EXE `C:\Users\DIABLO\Nexalyt-PrivateLab\Hardware-PrivatePreview-20261113-02\ui\Nexalyt.exe`. No approval bound;no actualprivate staging/manifest/collector/UI. Existing one-shot scaffolding reused;no new ADR,source,dependency orfull-suite rerun. Native sources/slot0/RAE1/power/access risks unchanged andunverified.

Await ONE owner runtime decision for artifacts/bootstrap-preview-20261113-01/owner-review.json SHA256F4DF731249FF973E47A8046C5EADD2AAB08236FE78835B66B508E809D0146401. Sourcef3a581c;14hashes/8versions frozen,read-only environment/trust/signatures andcontrollerfixtures passed;no privatecandidate/UI/native execution. Proposed new Hardware-PrivatePreview-20261113-02 uses explicitbootstrap10s thenread2s,existing combined-hardware profile/NVMeSlot0,oneattempt600reads/600s,controller240s with unchanged guards andexact-ownedUI contingency. CODE/FIXTURE call_1750e653 is not runtimeapproval;actual call_467a9881 USED1/1. After a matching fresh approval recheck readiness,bind ONLY ExpectedApprovalReference with allotherbytes preserved,runonce,report actualdata/retainedfailure/cleanup;no retry/restart/ACLrepair/OSchange/recording/AppData/Phase02. HR12/M03 Open,G03 HUMANCommercial Pending. Do not rebuild/repeat unchanged suites orcreate anotherproposal unless concrete evidence changes.

13 Nov bootstrap policy CODE/FIXTURE delivered under owner call_1750e65374984f0e9b6b01ba78be0c78;proposal9FA92CD6/patch9DC605B7 approval iscomplete,not runtimepermission. ExplicitPrivatePreview bootstrap10s coversverification/process/CLR/nonce-ready;aftervalidatedready,token andabsoluteelapsed checks precede resetting theSAMECTS/timer for2s reads. Legacy/nullopt-in remainsoldsharedtimeout;laterreads neverreapplybootstrap. One nullableTimeSpan field,internal existing-parent phase method for meaningful cancellation/late-timer tests,no newframework/thread/queue/dependency/persistence. Childfactory/read2s,idle10s/cleanup5s/EOF500ms/session600reads-600s/resourceceilings andStop/Kill/cleanup functionbodies unchanged. Parent exactLF pinF7C4BFB43A1D54BABFB44BEA36E9BB8B51BBF9F4EAEA1D8A5593B9FAC974D141;all16 bindingfiles/child/host pins unchanged.

Focused11/11 andfull690/6900skipped,Release0warnings/errors,26native-boundary/27packaging/format/YAML-TOML/lockedrestore-audit/secrets/source174 PASS. Newfixtures prove3spre-workerbootstrap+1.2sread/secondread/normalownedexit0 with opt-in,legacy2s orexplicit1s rejectslowready,callerCancel/Stop afterownedlaunch confirmsretirement/cleanup,untrusted5s datareply cannot borrowbootstrap10s againstparent2s;pastmonotonicstart withunexpiredCTS exercisesabsoluteexpiry beforedelayedcallback,andcancelledtoken/invalid0-negative-10s+1tick cannotrevive/launch. Y:/Z: are test-only suppliedprofiles,no actualvolume/collector/native calls. Extracted phase method preserves approvedinline semantics;CancellationToken islast peranalyzer. This is not realcold-start/hardware/resource/endurance qualification.

Build limits preserved:defaultbuild-01 caught CA1068/fixed;defaultbuild-02 hit existingWPFCS2001 missingMainWindow.g.cs/GeneratedInternalTypeHelper.g.cs. Used isolatedrelativeIntermediateOutputPath=obj/bootstrap-budget-20261113-01/ perproject/process,not deletion/config/SDK change;firstisolatedbuild caught two test-call closingparentheses/fixed. Isolatedbuild02 andfullverify passed. DefaultWPFcache rootcause stillOpen;do not call it repaired orhide failedlogs. Receipt artifacts/bootstrap-budget-development-20261113-01/result.json SHA2562A1AFBCC224A76D57BB59144E633A6D78CB11A333FA96CAA1927DD3938E72A09;verified-690.trx,verify-isolated-intermediate-01.log,focused-01.trx. Actual call_467a9881/source2f3b359 remainsUSED1/1/failedStartupHandshake0frames;no newtrial/candidate/manifest orproof10s resolves it. HR12/M03/G03HUMAN andfullB/E/F remainOpen.

NEXT: Prepare ONE consolidated Preview readiness/delivery proposal from the verified bootstrap policy using existing scaffolding. Freeze reviewed runtime artifacts once when needed for source-revision identity;do not repeat unchanged suites/research/candidates. New runtime scope must explicitly include bootstrap10s/read2s andactual reviewed artifacts;CODE/FIXTURE call_1750e653 is NOT runtime permission. All oldnative scopes/candidates remainconsumed/inactive. No actualcollector/GPU/storage/private deployment/reactivation/Admin/Windows/recording/AppData/Phase02 without new appropriate approval. KeepG03Commercial separate andHR12/M03 Open. If WPFgenerated-cache failure recurs,use the documented process-only generated-output isolation,preserve evidence,no clean/delete/speculative root-fix loop.

13 Nov actual consolidated hardware attempt FAILED functional acceptance before first frame. Owner call_467a9881 USED1/1,source2f3b359. Preparing→selfStopped/0history;retained StartupHandshake/DeadlineExceeded,totalattempt2560.45ms,cleanupFalse/workerexit-1. Optionaldiagnostics enabled afterStop supplied Context fromretainedprovider state,not retroactiveevents. NormalAlt+F4/heldUIkernelExit0/UiKilledFalse235979.1563ms/targetwindows0;no retry. Pre14hash/23paths/6runtime+PDH+2storage signatures,post14hash/21paths/signatures unchanged;active manifest uniquely preserved,no preview.json. actual-summary SHA2565436A583A0CB6E1B0045E030F23F6989EF8EEA6B8DD1112FDD3928DAAE5F0612 and753-byte rawRAMdiagnostics,total2960bytes under artifacts/hardware-preview-20261113-01. Parent had not sent a measurement request according to retainedstage/sourceflow;no native-call trace orphase-only timing. Do not attribute toNVMe/PDH orclaim measuredzero calls.8UI-onlypoints maxsampleprivate239.871MiB/resident309.730MiB;no resource/leak/endurance/wake qualification. Source initialization/startup cause remainsOpen.

Follow-through fixes TWO observed productissues without newnative risk:retained stage/cause/totalattempt duration visible inexisting AdvancedDetails evenwithdiagnosticsOff,reusing the allowlisted privacy formatter;notice now describes selectedcounter/health sources anddistinguishesGPUmemoryusage frominstalledcapacity. No newstatebuffer/log/timer/abstraction/package,diskwrite/import/pin/timeout/workerchange. Release0warnings/errors,focused49/490skipped/lint/config/native16/source174 PASS. Source2f3b359 full673/673/26boundary/27packaging retained,not repeated forUI-onlydelta. Receipt post-attempt-ui-result.json SHA256564CB54D76B120BD2A0527EF4A018E42E186242B8BB05FBFE016BBEA98308842. The UI fix is NOT a startup/rootcause fix or a shown/hardware verification.

Targeted engineering recommendation,NOTapplied:parent currently starts one2s token before artifact verification/process creation/CLR/startup echo. Propose explicitPrivatePreview bootstrap budget<=10s,then fresh2s measurement deadline;legacy/nullopt-in remains current sharedtimeout. Absoluteelapsed/token checks preventlate/cancelledstartup revival. Childfactory/read2s,idle10s/cleanup5s/EOF500ms/session600reads-600s/CPU-RAMguards/ownership unchanged. Concrete uncompiled bootstrap-budget.proposed.diff SHA2569DC605B7C91A749A7805352E2D023A0EB4A9A43D395E8732A11FD4DA1E72BF8A andbootstrap-budget-review.json SHA2569FA92CD6048F72B97672F0DE3BD4AC01984ADEDC4EF6B92FE7C438F9B6C1F4D6. Initialdraft's implicitrearm/defaultsemantics were corrected beforeapproval;draftpreserved. No promise10s fixes native startup. Tests ifapproved:controlledpre-worker suppliedbootstrapdelay,late/cancelledready cannot revive,measurement/getter2s,ownedcleanup/lifecycle regressions,finitebounds/defaultcompatibility. Changing approvedstartup2s needsoneowner CODE/FIXTURE decision;no actualruntime retry included.

NEXT: Await ONE owner CODE/FIXTURE decision on bootstrap-budget-review.json SHA2569FA92CD6048F72B97672F0DE3BD4AC01984ADEDC4EF6B92FE7C438F9B6C1F4D6 under artifacts/hardware-preview-20261113-01. Reviewable bootstrap-budget.proposed.diff SHA2569DC605B7C91A749A7805352E2D023A0EB4A9A43D395E8732A11FD4DA1E72BF8A is NOT applied/compiled. Proposes explicit PrivatePreview bootstrap<=10s then fresh2s reads,default shared deadlines unchanged;child factory/read2s,idle10s/cleanup5s/EOF500ms/whole-session/resource guards unchanged. If approved,implement with delayed-start/cancel/late-response/read-hang fixtures,exact parent-pin review,Release/regression andstatus. Do not rerun/activate the consumed candidate or create another native packet while this decision is pending. If declined,retain current2s policy andcontinue independent Phase01 work. No new native/OS/Admin/recording/Phase02 permission.

13 Nov ONE combined hardware runtime proposal prepared from unchanged2f3b359 source. artifacts/hardware-preview-20261113-01/owner-review.json SHA256483247C956BA132362A4024B5936BC0D7BA28E6784ED4BED2FAD4D0669FBC838;packetF70D1263ABD5F66B23FCCE97D8AC57CFA34AB64628E5D4C7980D8C9E2BDE3C50/exact controller19ED560C49C3040CF61F61053E69754E7102971CC5DA0F14503AACBBD43FD139. One necessary source-revision metadata build succeeded0warnings/errors;14 SHA/8 managed revisions match,previous673-test receipt source hashes unchanged. No repeated logic suite/new production work. Read-only environment/ancestor/runtime/storage-library preflight andComputerUse connection pass;target absent. Controller helpers exercised only under repo-temp mockedACL/mockUI;11 denial cases/defaultinert pass. No private creation/activation/actualAPI ornew runtime permission. Source/quality/resource/gates remain asbelow.

Full runtime scope/risks/DoD are in the existing supported-environment plan entry “Consolidated hardware Preview — 2026-11-13” andpacket;do not duplicate another plan/ADR. PhysicalDrive0 is an explicit proposed one-query target,not discovery/C:mapping;RAE1 honoring andordinaryaccess/power remainUnknown. Proposed one combined UI/600reads-600s app/240s controller/Pause60-120/old guards andownedUI-only contingency. Native approval Pending,not a hardware/B/Phase01 acceptance.

NEXT: Await ONE exact owner runtime decision for artifacts/hardware-preview-20261113-01/owner-review.json SHA256483247C956BA132362A4024B5936BC0D7BA28E6784ED4BED2FAD4D0669FBC838. Preparation complete;do not rebuild/retest unchanged code or repeat this packet/research. If approved,recheck Computer Use connection and full read-only preflight,bind only ExpectedApprovalReference to that fresh actual reply with all other BYTES unchanged,record bound hash,then ONE attempt per packet. No prior/code-only approval reuse. If declined/deferred,keep runtime disabled andcontinue independent Phase01 work;no invented hardware evidence orPhase02.

12 Nov grouped NVMe/GPU-memory CODE/FIXTURE delivery COMPLETE under owner call_0cf8cef9. Reused decoder/catalog/cards and existing owned worker;one fixed selected-slot reader,strict once-only startup sidecar,original provenance,8 cached health cards in separate panel andtwo new dormant explicit profiles. GPU memory only hardware opt-in;four old profiles/defaults and containment/resource limits retained. No new thread/timer/queue/package/disk recording or actual new API call.16 imports/174 source paths. Native API/scope/retention/rights/identity/power risks and exact pins are in ADR0011/0015,not a new design document.

Final verify-implementation-02:673/6730 skipped,Release0 warnings/errors,26 native rejections/27 packaging,format/YAML-TOML/locked restore-audit/secrets/source174 PASS. Test mapping:compiled request/descriptor bounds+ABI,denied/mid-read/cancel/concurrent handle closure/buffer clearing/no retry;one snapshot across21 source reads/same card instances/no health insertion into numeric history;strict corruption/opt-out rejection;owned once-only IPC/getter-hang/normal exit;both new profiles carry explicit slot7 and hardware memory rows via supplied child;compiled nonshown panel at560/960 widths. Combined10 numeric+256 counter+8 inventory+8 health payload71893 bytes under128KiB;health<=8KiB. These are payload/retention bounds and component behavior,NOT measured heap/GC/CPU/endurance/no-wake/hardware accuracy. Receipt artifacts/nvme-native-boundary-review-20261112-01/implementation-result.json SHA2564E26E2DB91DFE67A57891CCE7DF51D24BA5E98A60C243DA5672AD4D9AAA13D26;full-implementation-02-passed.trx.

Failures preserved:build01 caught fixture-disposal/helper-visibility errors,build02 caught constant-assertion/fake-handle ownership analyzer issues;fixed without suppressing analyzers. First full671/673 failed two existing single-template checks after a duplicate storage template was introduced. Production now binds the existing MetricCard template/container style;old tests unchanged and all673 pass. No claim these fixes resolve earlier WPF CS2001/BG1002/startup/performance issues. All actual-runtime approvals remain consumed;HR12/M03 Open,G03 independent HUMAN Commercial Pending,B/E/F incomplete.

NEXT: Prepare ONE consolidated Preview readiness/delivery proposal from the verified code using existing scaffolding;no unchanged rebuild/profile/lab loop. Record explicit selected NVMe slot,ordinary-token limits,unproven client/provider retention and power risks before asking for any new runtime scope. Code approval is complete,do not request it again. If prerequisites remain unresolved,report the precise gap and continue independent Phase01 work instead of repeating the same research. No actual API/native trial,private deployment,manifest activation,Admin,recording/AppData,Windows change orPhase02 is authorized.

12 Nov NVMe health and historical statistics delivered, CODE/FIXTURE. Added one pure512-byte decoder/immutable scalar snapshot and reused8 MetricObservations through existing IPC codec, bounded RAM history and actual compiled cards. Temperature/spare/endurance/warnings/lifetime counts have shared unit/range admission. Raw UInt128 counters remain intact; unrepresentable counts and saturated endurance are explicit N/A. Endurance can exceed100;no Healthy/remaining-life/failure-date inference. Critical-warning bits0..4 described;bits5..7 remain uninterpreted until controller capabilities/revision are known. No native acquisition/file import/physical SSD or C: mapping claimed; SATA/vendor/other fields remain unimplemented,not declared unsupported.

Current history adds cached Min/Max/unweighted sample mean on existing<=300 rows, preserving real0, excluding missing values, refusing mixed Measured/Synthetic and status/bitmask aggregation. Selection/reset/retention follow existing history and quality is not rewritten. Source values retained;no timer/query/queue/retained snapshot list. Statistics TextBlock exposes actual text to accessibility rather than a static name. Both additions reuse existing MVVM/cards/XAML;no library/project/provider framework or background task.

Verification: verify-02 full638/6380 skipped,Release0 warnings/errors,23 native-boundary/27 packaging,format/config/locked restore-audit/secrets/source171 PASS. After full suite, final small UI/copy changes removed the static accessible name and made revision-dependent warning bits explicitly unknown;normal Release build06 and focused-04-final19/19 passed including direct TextBlock peer-name assertion. No redundant full suite after this narrow delta. Evidence artifacts/nvme-health-development-20261112-01/result.json SHA2564351D583F686C1BABA80E304D3F3906755AB53BE3A7D2F5B6E18E7C3E188DB49,verified-tests-02.trx,focused-04-final.trx.171 source paths add only decoder/test files;no dependency/import/pin/host/profile or runtime-authority change.

Failures preserved: initial normal and later serial builds hit WPF BG1002 missing BAML;normal builds04/05/06 pass,root cause Open. The trial -m:1 build-script change was removed after serial also failed;no mitigation claimed. Initial focused run aborted after15 completed tests at the legacy history-control fixture;its Single-TextBlock assumption was invalid after adding a second summary. Selection now uses actual binding paths;targeted/full suites pass,no general STA-hang cure claimed. Native lexical guard also matched unsafe inside unpublished metric/label strings. Initial rename was rejected by automatic approval review;read-only pinned-SDK Roslyn subsequently proved zero UnsafeKeyword/ExternKeyword and parse errors. Reconsidered data-only terminology change to unclean.shutdowns passed with the original guard unchanged. Exact before/after hash receipt and parser proof preserve the first failed probe/wrapper assertion limits;no keyword encoding/guard exception or native execution. All14 imports/host/worker/parent pins unchanged. Hardware accuracy/overhead/endurance/no-wake unmeasured,HR12/M03 Open,G03 independent HUMAN Commercial Pending;not full B/Phase01 acceptance.

NEXT: Prepare ONE concrete CODE/FIXTURE boundary proposal for the missing read-only NVMe acquisition, reusing the decoder and owned worker. Specify exact Windows API/imports, selected-device identity, minimum rights, response validation, cadence/power effects, failures and reviewable source before requesting one new-risk decision. Native imports/host registration/real execution remain unapproved. Include the pending GPU-memory composition delta where appropriate instead of per-metric EXEs/approvals; do not repeat decoder/history tests or similar labs while unchanged. No Phase02.

Reference feature selection12Nov: [HWiNFO official overview](https://www.hwinfo.com/about-software/) emphasizes sensor monitoring and reporting; [CrystalDiskInfo official description](https://crystalmark.info/en/software/crystaldiskinfo/crystaldiskinfo-general-information/) includes health, temperature and power-on counters. Adopt relevant read-only measurement/history behavior in existing B scope; no upstream package/code copied, firmware/tuning/self-tests or later-phase feature activation. Added selected-history Min/Max/sample mean to current Dashboard as a usable improvement from existing RAM data, not another collector. Preserve all9 modules/A-F/Phase00-06.

12 Nov Mốc B GPU adapter-memory usage delivered CODE/FIXTURE. Existing9 PDH bindings now support dedicated/shared byte-usage channels through an internal explicit mode; existing host/profile selections and native/containment pins remain unchanged, so real Preview does NOT yet select this mode. Reused immutable snapshot/IPC and actual compiled WPF counter panel; MiB display retains original bytes/UTC/quality/reason. Missing/invalid is N/A, real0 stays0. Opaque dedicated/shared aliases pair only identical source instance names, not inventory/physical identity. No VRAM capacity/percentage, process budget, Active/Idle, SSD-health or no-wake claim. No new abstraction/project/package/import/source file, actual collector/UI/native lab, private deployment, recording/AppData/Admin/Windows change.

Reader limits remain256 query counters including template/one256KiB scratch/queue0; memory aliases<=8, overflow retires query with fixed reason. Byte values finite/nonnegative/integral<=2^53-1, raw64 counter type only; default modes never add memory counters. Focused126/126 and FINAL normal verify-01:620/620,0 skipped,Release0 warnings/errors,23 native-boundary/27 packaging,format/YAML-TOML/locked restore-audit/secrets/source169 PASS. Tests cover reversed localized enumeration pairing, default parity,0/N-A/type/range/cancellation/owned cleanup/overflow,300 supplied reads without growing query, IPC exact bytes and nonshown compiled WPF rendering/Stop. Structural bounds are not measured hardware CPU/RSS/GC/endurance proof. Initial build-01 failed known intermittent WPF CS2001 generated-source absence; serial build-02 then final NORMAL verify passed without workaround/suppression, root cause Open. Receipt artifacts/gpu-memory-development-20261112-01/result.json SHA2568B49AA20148137B1DA6C108662F6F8086C7CC050CF47142646178D660D6B1065 and preserved verified-tests-01.trx;no full B/Phase01 acceptance.

NEXT: Mốc B: implement the NVMe health/temperature payload decoder against published Microsoft structures using supplied bounded buffers, then connect through existing measurement contracts where appropriate. No device read, file import, new native binding/host activation or dependency in that step. Keep SATA/other-device support distinct from unimplemented NVMe access. The GPU memory mode is code-ready but still needs reviewed dormant composition before any future approved combined Preview; no per-reading EXE or repeated unchanged lab. Preserve all B scope and HR12/M03/G03; no Phase02.

Previous actual Mốc A run (not the new memory mode):

12 Nov common Mốc A Preview executed once under owner reply call_077b5e3e121243fdbf7e7b567da5f6dc, now USED1/1. Production 29f8844d3963002d5a05f553bf686ed39cb7dff1; profile combined-preview-v1, PDH/GPU counters OFF. Actual deployment used 14 reviewed files/CreateNew, ordinary token, no ACL repair. Exact one-literal binding and byte identity verified; bound controller 84F602BBFB87EE7FA5631FF78275007D21CACC3419D322CF24ADF3ED04275E76. Preflight 14 hashes/23 paths/6 runtime plus dormant PDH signature checks passed.

One UI auto-Live reached Ready: 10 Measured numeric cards for CPU/RAM, battery/AC and C: capacity/available space, plus Intel UHD and NVIDIA RTX4060 reported-description groups. GPU activity remains Unknown and sensors N/A; names do not prove physical identity/count. One Alt+P settled asynchronously from Ready/98 snapshots to Stopped/99 retained RAM snapshots, within the approved 60-120 target. Recording stayed disabled and separate from Live. Observed lifecycle label: "Collector stopped normally; process exit confirmed." Frozen MainViewModel.CollectorLifecycleStatus and its actual XAML binding establish that this label requires CleanupPending=false and LastExitCode=0; worker evidence is separate from UI exit. Raw Advanced Details fields/retired value and guard-failure context were NOT captured before Close; do not mark those inspections complete.

Normal Alt+F4 closed the held UI with kernel exit0 at235668.454ms, UiKilled=false; exact target windows0. No retry/restart. Postflight14 hashes/21 paths/runtime signatures unchanged, active manifest absent and preserved as preview.used-common-20261112-01.json with SHA2566CF48A17E1FACAD91B780B16D95E86220F2B40D98833A8F1BACEC18FB945FBFF. No recording/AppData, new API/reference, GPU counters, Admin, ACL/Windows change or Phase02. A pre-binding documentation lookup referenced a removed plugin version; current docs were read before the first binding/claim/deployment/native operation. prep-tool-warning.json preserves this tooling warning; it was not an application failure or a second operational attempt.

Scoped common Preview functional flow PASS for this run only; owner acceptance Pending, not full Mốc A qualification/Beta/Phase01 PASS. Eight sparse UI-only points: largest sampled private250.176MiB/resident330.285MiB; last sampled cumulative UI CPU26640.625ms at190134.409ms. Includes startup/Live/UIA/post-Pause and excludes worker/combined/GC; not maxima, normal-use CPU, allocation attribution or leak/endurance proof. Existing CPU guard failures, 26.56GB attribution and PDH hardware recovery remain unresolved; no budget increase or cause claim. Summary+diagnostics 5631bytes in artifacts/common-preview-20261112-01, summary SHA256532D733AA3E3D0B0559EC33A58CC4CEC3D99318F6299BD75028A40F574200003, diagnostics SHA25603AE3EFF190300910AB838DC531D8AAAEB46726192410DC832E622EB9A879DFD. Existing605/605 code gates retained; this delivery changes evidence/docs only.

NEXT: Continue Mốc B safe code/fixtures toward GPU/VRAM and storage sensors, reusing the existing PDH backend and Dashboard. Preserve the full B scope and distinguish unimplemented sources from unsupported hardware. No new native import/source activation, real API execution or private deployment without applicable approval. Do not repeat this common Preview, unchanged profiling/build/tests or another candidate merely to improve a report. HR12/M03 remain Open, G03 independent HUMAN Commercial review Pending; no Phase02.

12 Nov MốcA resource-guard error context delivered CODE/FIXTURE. Existing guard measurements now produce one historical fault-only string<=1536characters from<=4existing points:elapsed/interval,UI/workerCPU cumulative+paired deltas,guardCPU%,privateMiB,processor count andunchanged2%/3interval/350MiB limits. Missing/lagging worker coverage isexplicit,N/A neverzero;no UIA/real-performance attribution claim. Normal Preview guidance distinguishes Nexalyt CPU/private-memory stops. Existing collapsed diagnostics includes readonly/no-undo context;optional32event/5min/16KiB log remainsOFF bydefault andseparate. No newcollector,poll,API,thread,storage,profile/native activation orbudget increase.

VM retains only first string,not budget/list/provider;deferred existing diagnostic notification,observer failure cannot block Stop. Survives Pause/Stop;clears before new preparation/session,actualClosed orsuccessfulDispose,late capture fenced byshutdown. Invalid samples do notinventvalues;numeric-bound overflow has explicit reason-only fallback. Focused78/78,FINALverify-02 605/6050skipped/Release0warnings-errors/23boundary/27packaging/format/config/secrets/source169 PASS. Two newbehavioral cases,existing guard/Preview fixtures strengthened. Controlled numericexample1476characters;not a benchmark. Diff-review Unicode I/O regression was restored againstHEAD before finalverify;earlier log kept/superseded. Evidence artifacts/guard-failure-context-20261112-01/result.json 78EB18EFC729468787419AC0C43A09B6974F88A12F1B34D0CA847EAD15E8FFB4. ActualCpuBudgetExceeded cause,PDHhardware recovery/qualification remainOpen;no new native/UI/private deployment this delivery. All A-F scope retained.

Next finite safe outcome: Prepare ONE usable MốcA common Preview with existing combined-preview-v1:CPU/RAM,battery/AC,C:capacity anddisplay inventory,NO optional PDH/GPUcounters. Bundle delivered PDHcode(dormant)/guardcontext,not per-metric EXEs. After source checkpoint do only necessary frozen provenance build/14hash-version/trusted-path/controller review,not another fullsuite for unchanged logic. Existing603/605 code proof isnot native authority;actual execution needs ONE fresh exact owner decision when concrete. Use sparse observation/verified Alt+P,keep600reads/600s/read2s/idle10s/cleanup5s/2%3interval/350MiB andallcleanupprivacygates. Actual CPU attribution/normal-use sustained behavior remain unverified;MốcA notclosed. HR12/M03 Open,G03 HUMAN Commercial Pending,no Phase02.

12 Nov owner explicitly defined Phase01 delivery A-F;canonical6-row DoD/backlog is in existing Phase01 plan. All9 modules/Phase00-06 retained,autoLive andseparate RecordingStart/Stop preserved. MốcA does NOT require optional PDH rates;track that work in B andprioritize useful common Preview/CPUbudget blocker. B unsupportedhardware vs unimplementedsource stays distinct;no N/A-based scope deletion.

Completed one focused PDH path compatibility fix,CODE/FIXTURE only. Documented qualified metadata from fixed LOCAL AddEnglish handle is decoded at bounded x64 offsets40/48,samebuffer. Matching machine component is only an ephemeral metadata anchor,NEVER an API endpoint:all AddEnglish/Expand/Add paths remain machine-less/local. Missing/contradictory/unanchored/foreign/prefix-extension/bad-pointer/control cases fail closed;old remote tests retained. No hostname lookup/newAPI/import/pin/host/worker/parent/dependency/queue/storage/activation/CPUguard change. Red3/3fail beforefix;focused77/77,then final603/6030skipped/Release0warnings-errors/23boundary/27packaging/format/config/secrets/source169 PASS. Evidence artifacts/pdh-path-conformance-20261112-01/result.json B5D2B3E7DBF3B8E06DCD44984123506260CB88A1E072C63B020DAFD7C7CC3F75. Actual priorPdhCounterPathInvalid exactbranch/recovery NOT proven by fixtures;CpuBudgetExceeded remains unresolved,HR12/M03 Open,G03 HUMAN Commercial Pending,no Phase02. No native/private deployment/UI run or newlab packet this delivery.

Next finite safe outcome: Prioritize MốcA common usable Preview,not optional PDH(MốcB). One finite CODE/FIXTURE delivery:make the actual CPUbudget stop actionable using existing guard measurements andexisting AdvancedDetails/RAM diagnostics(bounded terminal context,UI/worker availability/interval/value/limit),no newcollector,polling,disklog,framework orbudget increase. Use existing injected resource fixtures andfix only proven logic defects;do not repeat profiling/native/packet loops. Common profile can use already-supported CPU/RAM,battery,C:capacity/display inventory without optional PDH;retain PDH/sensors in B,not delete them. Follow canonical A-F table;runtime changes still require fresh exact approval when reviewable,no Phase02.

## Owner delivery milestones A-F (confirmed 12 Nov 2026)

These are the owner's fixed Phase01 acceptance outcomes,not a replacement for the nine-module Phase00-06 roadmap. Follow A -> F,with safety/accuracy/regression/resource evidence throughout. Finish safe independent work while blocked gates remain explicit;no checkpoint-per-metric or repeated unchanged lab. The owner accepts Phase01 before Phase02. This definition supersedes earlier inferred/ambiguous A-F labels.

| Milestone | Required delivery and completion evidence | Current state |
| --- | --- | --- |
| A - Common real Preview | One app with auto-Live CPU/RAM,battery,logical drive/SSD capacity and reported GPU inventory;launch/Pause/Close,owned cleanup,deployment and approved APIs verified. Live start is automatic;Recording Start/Stop is separate. Useful operation within declared finite Preview limits and explicit errors. | Bounded common functional flow verified on12Nov:10 Measured cards, GPU-description groups, manual Pause/99 retained RAM frames, worker-normal-exit label and normal held UI exit0. Owner acceptance Pending; resource/accuracy/reliability qualification remains Open. Raw Advanced Details inspection incomplete; optional PDH belongs to B. Not100% qualification or physical SSD identity. |
| B - Hardware Monitor | GPU/VRAM,SSD health,temperature,clock,power and iGPU/dGPU activity by safe supported hardware/API capability;missing/unavailable has an accurate reason. | Incomplete. GPU memory backend and8-metric NVMe decoder/contract/UI are supplied-data verified;selected RAM history has min/max/sample mean. GPU memory remains dormant and actual NVMe acquisition is unimplemented. GPU mapping/VRAM capacity/SSD health/thermal/clock/power/activity still need sources and real qualification;N/A cannot close this scope. |
| C - Recording/history | Resolve HR12;explicit Start/Stop Recording,persist/reopen sessions,quota/retention,partial/corrupt-file recovery and data protection. Live continues when recording stops. | RAM history implemented;disk recording/playback blocked by HR12,not permission to drop scope. |
| D - Modern Dark Dashboard | Premium clear lightweight WPF/MVVM UI,smooth charts,Advanced Details,basic DPI/accessibility;measure resource impact. | Current functional UI is temporary. Reuse engine/semantic resources;no repeated redesign/heavy library without need. |
| E - Phase01 qualification | Declared measurement budgets;accuracy,CPU/RAM/resource leaks,startup/cleanup,sleep/wake,endurance,dGPU wake and supported-Windows matrix evidence. | Open. Evidence accumulates continuously;fixtures are not hardware proof;owner need not watch8h. HR12/M03 and release-level G03 retain their proper scope. |
| F - Handover/closure | Usable EXE/installer,instructions/support limits,no critical unresolved defects,all Phase01 conditions satisfied and direct owner acceptance. | Not ready. No automatic merge/push/release or Phase02. |

11 Nov exact owner call_41336e136ab046b6a3d09656bd84a555 USED1/1,sourcee8d2ddd. Reused14 binaries/pending/priorused unchanged;exact one-assignment binding25F28CE94554A970AEADE043081849BB9AA76FDC657AAE7966D9438631BF712B. Actual preflight14hashes/24paths/6runtime+pdh PASS. One automatic Live session STOPPED after6 retained frames because CpuBudgetExceeded BEFORE any manual Pause. No retry/restart;resourceguard unchanged. CPU history had1warmup N-A+5Measured;other current values not individually captured.

Real retained counter metadata now identifies PdhCounterPathInvalid(sequence5,0entries,Unavailable,firstreadingreasonNotProvided). This code has3throw sites;actual exact branch/path and underlying cause remain unverified,raw paths not exported. Post-stop optional RAM Context independently confirms workerExit0/CleanupPendingFalse/retiredTrue;normal Alt+F4 held UI kernel exit0 at115765.9164ms,UiKilledFalse,finalwindows0. Post14hashes/21paths/signatures unchanged;new preview.used-pdh-reason-20261111-01.json C70B77E2...4595B5F,old manifests unchanged,no activepreview.json. Five sparse UI points selected private245.043MiB/resident322.2539MiB,lastCPU7656.25ms at100051.1488ms;includes post-stop UIA,no fullmax/worker/GC/normal-use/no-leak/no-wake/endurance PASS. Diagnostic+scoped cleanup goal achieved,overall Partial and monitoring/resource qualification NOT PASS. Summary 8F21EEC456BF956DF214EA433FEEE15904A0572DD6DFE58076B6C7F447FDB436,combined export4566bytes in artifacts/pdh-reason-inspection-20261111-01. No source/build/newAPI/GPU/recording/AppData/Admin/ACL/Windows change/Phase02. HR12/M03 Open,G03 HUMAN Commercial Pending.

Next finite safe outcome: One focused Phase01 managed CODE/FIXTURE pass on the three PdhCounterPathInvalid branches(localized template,expanded path,instance shape),using this new actual diagnostic evidence. Compare official API path semantics and existing FakeApi cases;fix only a demonstrable mismatch. Do not infer which branch fired from one shared code,log raw paths,relax remote-query/locality/native pins orraise CPUbudget. CpuBudgetExceeded remains a real qualification failure with attribution unknown,not permission for another profiling loop. Keep scope finite;no new native packet/trial/rebuild while unchanged,no Phase02.

Earlier pending/prepared statements are historical;this actual result supersedes them and grants no further native authority.

11 Nov minimal PDH-reason permission delta PREPARED ONLY. Reuse existing Combined-Delivery-PrivatePreview-20261111-01/sourcee8d2ddd and14frozen files,NO rebuild/newEXE/copy. Existing root is exactly ui/collector+pending+priorused manifest;controller now leases14hash/version-verified artifacts+2old manifests. After NEW approval only it creates preview.json with CreateNew,then preserves under unique pdh-reason used/failed name;old manifests/claims immutable. Launch/Wait/ownership/timeouts/resource guards and existing security/cleanup helpers byte-equivalent to prior controller. Template hard-disabled/unbound.

Current read-only preflight14hashes/8managed versions/23trusted paths/6runtime+pdh signatures PASS;no activation/private write/UI/native. Reuse delta fixture in repo temp under explicitly MOCKED ACL:16prior/17active leases,CreateNew collision and unconfirmed exit rejected,old manifests unchanged,newterminal preserved,8bad candidates and8unbound references denied/default+conflict denied. No unchanged full build/test;frozen592/592/23boundary/27packaging/source169 proof retained. artifacts/pdh-reason-inspection-20261111-01:owner-review D058B978C13A2EDA60D407C1B6F06BF406E24163A410061C3C7CFC8F416232C2;packet 020738F6B8F3C51C8C0D3FCDDD85A66A9B5F5C4C577A0BD66B1258E7BAEE9DDA;template DCF5AE49D41793FBEF7B1661F9440DF9B2E85D31DE7CF22D425106ADE55F5D28. HR12/M03 Open,G03 HUMAN Commercial Pending;actualreason/nativecleanup/startup/resources/26.56GB/endurance unqualified.

Next finite safe outcome: Await ONE exact owner decision for pdh-reason-inspection-20261111-01/owner-review.json SHA256D058B978C13A2EDA60D407C1B6F06BF406E24163A410061C3C7CFC8F416232C2. Preparation complete;do not create another packet,rebuild or repeat fixtures while unchanged. On approval only:verify Computer Use connection,bind ONLY ExpectedApprovalReference to the fresh reply and record exact byte diff/hash,then one existing-candidate activation/UI session per packet. Prior call_21adc remainsUSED;no native run without new decision. Pause via verified Alt+P or screenshot-backed input,then inspect retained counter source reason and opt-in bounded RAM diagnostics context for worker exit/CleanupPending,normal Close. N/A is Partial,unknown reason/worker exit Inconclusive;no Phase02.

11 Nov Computer Use input workflow VERIFIED on existing supplied-data WPF fixture,not native qualification. Screenshot+text snapshot before indexed Pause click=>Stopped22 samples;existing Alt+P after text snapshot=>Stopped16. Both stable>=1200ms,monitoring Task completed,normal Alt+F4/kernel exit0,deadline fallbackFalse,remaining fixturewindows0. Reused SuppliedProvider +frozen compiled MainWindow through direct DLL references;fixture-only Pause visibility override,PrivatePreview staysFalse/Synthetic labels preserved. No production patch/native source/worker/profiler or new package.

Evidence artifacts/input-geometry-fixture-20261111-01:build0warnings/errors,pointer-01.jsonl,keyboard-01.jsonl,result.json E82EB7A721023412A8F5F01A9328EBEC867B33ECDDFE8AC8EFC9D176776CC510. All14 frozen production hashes unchanged;existing592/592 code gates retained,no duplicate full build/test. Earlier native text-only click failed geometry;controlled screenshot-backed workflow now succeeds,not proof of a WPF/PDH application defect. Actuale8d2ddd/call_21adc remains USED1/1/Partial;diskN-A reason and independent native worker exit UNVERIFIED. No further native permission inferred.

Next finite safe outcome: Prepare only the minimal runtime permission delta to inspect PDH source reason and native worker cleanup using the existing frozen e8d2ddd/14hashes and now-verified input procedure. Reuse current candidate/binaries where deployment trust and activation rules permit;no unchanged rebuild,extra sensor,profiling or new framework. Preserve consumed claim/manifests;any existing-candidate activation/controller change must be concrete,reviewed and receive ONE fresh exact owner decision before execution. Use screenshot-backed pointer input or existing Alt+P,Pause first then inspect retained source details. No native run on Continue alone;call_21adc USED1/1,HR12/M03 Open,G03 HUMAN Commercial Pending,no Phase02.

11 Nov approved combined attempt call_21adc297e4084a5594d99f9889b3314c is now USED1/1,sourcee8d2ddd. Exact one-assignment binding verified;bound controller4C6A912192A4D71A2256FDBA1A02D663F36A35CF8969140F4155AA0BF0CB2AE1. Actual14hashes/23trusted paths/6runtime+pdh signatures passed. One UI auto-Live Ready showed10 Measured cards after CPU warmup and2 reported-description groups Intel UHD/NVIDIA RTX4060,Activity Unknown/sensorsN-A;not physicalGPU count. Disk source remained N/A;reason NOT observed. Last text capture14 recent snapshots;final accepted count unknown.

First failure was Computer Use Pause input:coordinate input geometry is unavailable after a text-only snapshot,not a demonstrated application/hardware error. No Pause retry;reobserved exact window with screenshot then Alt+F4 once for cleanup. Held UI kernel exit0 at52603.3033ms,UiKilledFalse and final target windows0;worker exit/CleanupPending independently UNVERIFIED,so planned Pause/root-reason/cleanup flow NOT PASS,overall Partial/Inconclusive. Postflight14hashes/21paths/6runtime+pdh unchanged;preview.used-combined-delivery-20261111-01.json C70B77E2...4595B5F,no preview.json. Three sparse UI points selected private235.3945MiB/resident312.5977MiB,CPU8906.25ms at40093.1532ms;includes UIA,not full maxima/normal-use/worker/GC/endurance proof. Summary3938bytes SHA256C0403B27D725F7DDDD2FD52C58F0E9ACBCF981A24779AD3578DC4696BB5E997B and wrapper evidence in artifacts/combined-delivery-preview-20261111-01. Frozen592/592/code gates unchanged;no rebuild,new API,GPU counters/reference/recording/AppData/Admin/ACL/Windows change/restart/Phase02. All open gates retained.

Next finite safe outcome: Resolve the demonstrated Computer Use input blocker using the EXISTING supplied-data WPF fixture only. Check screenshot-backed input geometry and the existing Pause access key/normal Close;no native collector or activation. Reuse current fixtures/controls,do not add a UIA framework or patch production without a reproduced application defect. Do not prepare another native packet/rebuild/retry while unchanged. Native scope call_21adc is USED1/1;HR12/M03 Open,G03 independent HUMAN Commercial Pending,no Phase02.

Earlier pending/prepared statements below are historical;this actual result supersedes them and grants no further native authority.

11 Nov ONE consolidated material-change Preview is PREPARED,NOT approved/deployed/executed. Frozen production e8d2dddc4eaa295bccb248c76e301d60e857cd7c includes retained PDH root diagnostics,bounded sizing/cancellation fixes and exact-name GPU grouping. Rebuilt ONCE to align all8 managed ProductVersion values with this source,not a docs-only rebuild. Frozen verify592/5920skipped/Release0warnings-errors/23boundary/27packaging/format/config/secrets/source169 PASS first attempt. No production edit in this preparation. Evidence artifacts/combined-delivery-preview-20261111-01;runtime-packet.json F08BF5B3D1E0BBC14FFC7C14BB5984F0AC586A9B05A00E185B5D9660098A507F;hard-disabled controller 6A44AC9E3B4D70E938794CCDF94A484703784A14C07D379EDC5FCADF27D2205B;owner-review.json E5CD922621BF7B68C47BD535D4B6F34682CC582442D7A88EC862C5972BC4D549.

Read-only preflight14hashes/4existing ancestor paths/6runtime plus PDH signatures passed;new target absent. Real deployment paths and Computer Use target control NOT verified. Extracted controller fixture stages14 files/16 leases in repository temp under explicitly MOCKED ACL,tests write exclusion/normal and failed-launch manifest preservation/2 launch states/5 owned-UI cleanup mocks/7 unbound denials/default denial. No actual process/native call/private creation/ACL change. Reviewed observation captures compact live grouping/rates BEFORE Pause;only retained counter metadata/worker cleanup after Pause because current groups clear by design. Runtime remains one exploratory attempt:600reads/600s,controller180s,ordinary rights,current disk-only APIs/timeouts/guards,Pause target5..29,no retry/restart,GPU countersOFF. Disk-N/A with exact reason is diagnostic Partial,not PDH qualification PASS. HR12/M03 Open,G03 independent HUMAN Commercial Pending,startup/26.56GB/accuracy/resources/endurance gates unchanged.

Next finite safe outcome: Await one exact owner decision for combined-delivery-preview-20261111-01/owner-review.json (E5CD922621BF7B68C47BD535D4B6F34682CC582442D7A88EC862C5972BC4D549). No actual approval is bound. Before any approved execution recheck Computer Use availability,clean source/artifact/runtime/ancestor preflight and absent target. If approved,bind ONLY ExpectedApprovalReference to that fresh reply,record one-literal diff/hash,then ONE attempt per packet;do not change other bytes or reuse prior scopes. No new packet/rebuild/SDK research/profiling while unchanged. If declined/unavailable,keep runtime disabled and report this real limitation;no invented progress or Phase02.

Earlier dated receipts below are historical;the latest outcome and PROJECT_STATUS govern continuation.

11 Nov GPU display presentation delivered, CODE/FIXTURE only. Exact ordinal-name groups reduce repeated description cards without claiming physical identity/count; all original bounded records, aliases and per-record flags remain in collapsed Advanced Details. Activity stays Unknown and utilization/VRAM/temperature N/A. Reuse existing MVVM/theme, at most8 retained records; groups are created only on inventory replacement, not numeric frames. Stop and presentation-observer failure clear both grouped/raw views. No native source/host/worker/parent/API pin, schema, dependency or activation change.

Evidence artifacts/gpu-description-groups-20261111-01: focused28/28 and final verify592/592,zero skipped,Release0 warnings/errors,23 native-boundary/27 packaging,format/config/secrets/source169 PASS. Supplied8-record/2-description rendering at480px and expanded bindings checked;20 numeric frames retain the same group/raw references and9 fixture enumeration calls. This is nonshown supplied-data evidence,not real GPU mapping/DPI/performance/no-wake proof. Initial focused build caught an invalid XAML StringFormat and was corrected before green tests;failure log preserved. No shown UI/native/private deployment/recording/AppData/Windows change. Actual608f614 diskN-A still Partial/cause unknown;runtime scopesUSED,HR12/M03 Open,G03 independent HUMAN Commercial Pending,26.56GB Inconclusive.

Next finite safe outcome: Prepare ONE consolidated Preview review using the existing frozen-candidate/controller scaffolding to deliver the retained counter-failure diagnostics, bounded PDH sizing/cancellation fixes and grouped display UI together. CODE/FIXTURE preparation only; no private deployment/activation/native execution before a new exact owner runtime approval. Reuse the disk-only PDH profile and current APIs/limits; GPU counters remain OFF. Preserve consumed slots and do not rebuild unchanged candidates or reopen SDK/profiling research. The runtime objective is disk values OR an inspectable retained source reason after Pause, plus grouped UI; actual N/A cause remains unknown. No Phase02.

11 Nov focused PDH initialization SDK review completed with two evidenced fixes,CODE/FIXTURE only. [PdhGetCounterInfoW](https://learn.microsoft.com/en-us/windows/win32/api/pdh/nf-pdh-pdhgetcounterinfow) and [PdhExpandWildCardPathW](https://learn.microsoft.com/en-us/windows/win32/api/pdh/nf-pdh-pdhexpandwildcardpathw) document INVALID_ARGUMENT on some undersized nonzero fills;the old reader handled only MORE_DATA. Two supplied sizing cases reproduced failure before the patch. A fresh zero-size probe may now use ONLY the already-existing second attempt,and only a larger in-budget requirement permits a replacement fill after INVALID_ARGUMENT. Failed-fill returned sizes are ignored. Six adversarial cases reject unchanged requirements,oversize and repeated invalid-argument with bounded calls/one query close. Scratch remains one256KiB array;byte and UTF16-character units stay separate. This is internal bounded buffer negotiation,not a retry of a retired/native lab session.

Review also found that cancellation during a size probe still allowed a data fill. Two added cases in the existing cancellation test reproduced this (5cases total:3passed/2failed). Token is now checked immediately after each zero-size probe,before fill;no instance counter add/collection/partial snapshot follows cancellation,while owned cleanup remains. Existing query-retirement/root-reason/projection/transport cases retained. No changes to private System32 bindings/signatures/native source pins,API selection,counter limits,strict local/remote rejection,nonce/worker ownership,read2s/idle10s/cleanup5s,source schema,dependency or application activation. Official [SDK status constants](https://raw.githubusercontent.com/microsoft/win32metadata/main/generation/WinSDK/RecompiledIdlHeaders/um/PdhMsg.h),[SDK header](https://raw.githubusercontent.com/microsoft/win32metadata/main/generation/WinSDK/RecompiledIdlHeaders/um/Pdh.h),[counter-info layout](https://learn.microsoft.com/en-us/windows/win32/api/pdh/ns-pdh-pdh_counter_info_w) and [path syntax](https://learn.microsoft.com/en-us/windows/win32/perfctrs/specifying-a-counter-path) informed review only;no upstream implementation/library copied. X64 pointer offset40/DataBuffer104,bounded pointer-to-offset decoding and documented English wildcard localization sequence remain consistent with the reviewed header. This does not certify actual marshalling/provider availability.

Verification artifacts/pdh-sdk-review-20261111-01: sizing-red.trx2/2failed;sizing-green.trx121/121 before final cancellation fix;cancellation-red-02.trx3/5passed and2new failures. Initial cancellation-red.trx filter matched0,explicitly excluded from proof. Final verify-01.log +verified-tests-01.trx588/5880skipped,Release0warnings/errors,23native-boundary/27packaging,formatter/YAML-TOML/locked restore-audit/secrets/source169 PASS. sdk-review-result.json6E2E66F8...EAB99122 records finite review scope/primary links. No shown UI/collector/native call,private copy/activation,recording/AppData/OS change or new runtime grant. Actual608f614 disk-N-A cause remains unknown;do not claim these fixes solved it. HR12/M03 Open,G03 independent HUMAN Pending,intermittent startup/26.56GB/endurance/power/accuracy remain open,no Phase02.

Next finite safe outcome: Independent Phase01 System Overview/GPU presentation CODE/FIXTURE:group repeated reported display descriptions for a clearer overview while retaining all original bounded display records in Advanced Details. Groups are descriptions,NOT physical GPU identities/counts;keep Activity Unknown and sensors N/A unless supported by measured evidence. Reuse existing MVVM/theme/contracts,no new API/dependency/collector/physical mapping,shown UI or native trial. Do not reopen the completed PDH SDK review without new evidence;do not enter Phase02.

11 Nov counter-diagnostic delivery (CODE/FIXTURE): fixed two demonstrated information-loss paths,not the unproven cause of real PDH unavailability. PdhReader stores only the first fixed fatal code;retired snapshots carry it instead of overwriting with PdhSessionRetired,and the global fault outranks per-channel missing-capability reasons. Capture consumes immutable snapshot data only;read/dispose admission,query ownership/no retry and all native bindings remain unchanged. Normal successful disposal without a source fault still reports PdhSessionRetired.

CounterDetails reuses the existing collapsed Advanced Details binding. Current metadata includes source quality,entry/available/N-A counts,allowlisted source/first-invalid-or-missing reason and source clocks;values/aliases/private text are omitted. On clear it keeps one bounded historical metadata string,explicitly not live or a saved session. Stop still clears current rows and full accepted snapshot references. Error/expiry events retain a fixed private-safe event code;rejected source metadata is excluded;accepted recovery/new session clears old diagnostic. Formatter cap768 characters,total display <1024 characters;no process-memory/endurance claim,new thread/queue/I-O/source file/package/abstraction or protocol change.

Validation: five managed root-fault cases cover missing-GPU masking,access/initialization/collection failure and repeated retired reads without reopening/recollecting/reclosing. Four UI-model cases cover empty/no-reason/unavailable/partial data through Stop,repeated Stop,value/alias exclusion and bounds;new-session fixture checks reset BEFORE the next read completes. Existing rejection/recovery/getter/expiry/late-publication/render cases retained/strengthened. Focused90/90 passed;review then moved root-code priority inside the guarded snapshot and full verify-01 passed578/5780skipped,Release0warnings/errors,23 boundary,27 packaging,formatter/YAML-TOML/locked restore-audit/secrets/source169. Evidence artifacts/counter-diagnostics-20261111-01/verify-01.log and verified-tests-01.trx. Native binding/host/worker/parent exact pins and configurations unchanged. No hardware/UI launch,private copy/activation,recording/AppData/Windows change or fresh native authority. Prior actual608f614 Partial evidence remains historical;this does not prove the disk source is fixed. HR12/M03 Open,G03 HUMAN Pending,26.56GB Inconclusive,no Phase02.

Next finite safe outcome: One focused Phase01 CODE/FIXTURE review of existing PDH initialization against official Microsoft API/SDK semantics (counter localization,local path validation,buffer sizes). Use managed FakeApi fixtures and fix only a demonstrated mismatch;do not infer the actual machine failure cause from N/A. If no concrete mismatch is found,retain the gate and continue independent Phase01 work instead of repeating design/lab/packet loops. No new API/import/dependency/native execution or Phase02.

11 Nov actual RAM/disk attempt call_8a6f8abe68e440cc94857a28a4f30cba completed/USED1/1. Bound template changed exactly one approval assignment (bound SHA25641D4793804398D8797ADFB0E4CDB6B44A5295B74D455076C0380E83374EB1219);ASCII metadata succeeded. One standard-token source608f614 private UI auto-Live reached Ready with10 Measured numeric cards after CPU warmup. UIA observed RAM total31.73/available15.19/used16.54GiB,CPU1.98%,battery80/charging/AC connected,C:capacity475.66/caller-available167.55GiB;rounded UI observations,not independent accuracy parity or atomic whole-Dashboard capture. Disk source reported no current values;no read/write rate or raw PDH reason/status captured,so disk acceptance NOT met. Display inventory included repeated Intel/NVIDIA desktop records,not proof of8 physical devices;activity Unknown/sensorsN-A.

Pause was observed Stopped with53 retained numeric RAM-history frames and disabled Recording. It exceeded the intended5..29 stop target while remaining within approved600read/600s/180s controller bounds;no restart. Persistent top label reported normal collector process exit;reviewed binding means LastExitCode0 and CleanupPendingFalse,parent evidence independent of UI exit (raw worker fields were not exported). Normal Alt+F4 then held UI kernel exit0 at132629.3282ms,UiKilledFalse,and no target windows. Postflight14 hashes/21 trusted paths/6runtime+pdh signatures unchanged;preflight23paths. Active manifest preserved as preview.used-ram-disk-20261111-01.json SHA256B7EA1E6C058807927F66FA293752AEA9756054B25C73A4364AB055EBC8ACE785,no preview.json. No retry,forced UI termination,ACL/Admin/Windows/GPU counter/reference/recording/AppData change. Overall PARTIAL:Live/normal Pause/Close functionally verified for this run,disk unavailable;not Beta/Phase01/accuracy/resource/power/endurance acceptance. Six sparse held-UI points:selected private peak241.957MiB,resident321.625MiB,last cumulativeUI CPU12625ms at130233ms;worker/GC/full max/normal-use overhead not captured. Do not infer no leak or no dGPU wake;26.56GB remains Inconclusive. Bounded actual summary4336bytes E891F4969847A0BC5DA81FD07D50FD651B3B168DFEEADDD7B2EF06EE2789840E in artifacts/ram-disk-preview-20261111-01/attempt-02-actual-summary.json,plus wrapper preflight/ownership/exit/postflight.

NEXT safe outcome:Phase01 CODE/FIXTURE only,make unavailable/empty performance-counter reasons inspectable and retain a bounded sanitized terminal explanation in Advanced Details after Pause. Reuse existing code;no full retained source-value snapshot,new abstraction/polling,raw PDH paths/PIDs or new API. Fix PDH behavior only with concrete evidence;do not infer cause from N/A or immediately propose another similar native lab. Existing runtime permissions are USED;fresh materially justified runtime needs owner decision. HR12/M03 Open,G03 independent HUMAN Commercial Pending,no Phase02.

11 Nov approved attempt call_9c7591dd0fc240e38b52d33506c3c249 STOPPED/USED at first failure before controller invocation. Exact one-literal binding and UTF8 receipt were successfully written, then the outer Python command printed Vietnamese JSON with ensure_ascii=False to a cp1252 console and failed. PowerShell exited before calling the controller: no attempt claim, private candidate, UI or collector/native calls. This is an implementation-command output bug,not a Nexalyt/native failure. Preserve owner-approved-binding.json,run-approved-preview.ps1 and attempt-01-actual-wrapper-failure.json;the marker prevents reusing the consumed slot. Do not invoke that bound controller.

Verified correction without runtime: ensure_ascii=True output is ASCII and round-trips the Vietnamese receipt;bound SHA and exact one-assignment diff match. No codepage/Windows change,rebuild or repeated hardware test. Fresh proposal new-attempt-review.json SHA2563DD8D25D64A6F60C9F632C44CA892B12BE074E9226B239321863AF9896618553 retains source608f614/all14 hashes/target/API/profile/rights/bounds/privacy/owned-UI contingency unchanged. New hard-disabled template run-preview-attempt-02.ps1 SHA2563693796F4E259EB9B21EE2044705BECCA81C9E1F5FDC67900A6C0F24F293D12B differs from original ONLY in evidence-slot prefix attempt-01- ->attempt-02-,not execution policy. Guard-prefix test rejects unbound execution. A NEW exact owner decision is required before binding/invoking this new slot;zero actual launches does not waive first-failure/no-retry. HR12/M03 Open,G03 HUMAN Commercial Pending,no Phase02.

11 Nov consolidated RAM/disk Preview preparation (no runtime authority): frozen production source 608f6145fd8966a3a146a43b2c51fbddc7351fe6, all 14 artifacts checked and eight managed ProductVersion values match it. Existing ram-disk-preview-20261111-01 holds runtime-packet.json SHA256 D779B262B3226ED6C81EBFF9387B86AD0B798687C0A8DB22A21E7CF725B305CB, proposed manifest B7EA1E6C058807927F66FA293752AEA9756054B25C73A4364AB055EBC8ACE785 and hard-disabled run-preview.ps1 template F2BA022EF4C59AC9D77BE0C35C73C1F8224F6810367FB1CC9BC5E013755A9C8C. No private candidate, activation or UI/native run. Proposed target is Nexalyt-PrivateLab/RAM-Disk-PrivatePreview-20261111-01. Default/any unbound execution is rejected before actions; do not bypass this lock or reuse consumed approvals.

Frozen first full suite 567/568 failed restart RequestExchange at5014.893ms/exit-1. Same binary focused7/7 and full568/568 plus27 packaging passed without another build; Release zero warnings/errors, prior23 boundary/format/config/secrets/source169 passed. Failure preserved, startup still Open. Controller fixture copies14 files in repo temp under explicitly MOCKED ACL,holds16 read leases,rejects writes,tests successful/failed launch flags and five owned-UI cleanup mocks. Manifest preservation covers normal exit/failed launch and rejects unconfirmed exit,collision and traversal. Initial mock assertion needed PowerShell exception unwrapping; no actual UI/process was created. New controller sets uiStarted immediately on successful Start;old consumed controller is preserved. It cannot run until an actual new owner reply is mechanically bound to ONLY the ExpectedApprovalReference assignment; marker comparison and all other bytes stay unchanged. Any such binding, resulting hash and exact scope must be recorded after approval,not self-issued. Packet requests this narrow binding and one attempt,not a reusable grant. Preflight-only is allowed/read-only;new-path trust/control remain pending. HR12/M03 Open,G03 independent HUMAN Commercial Pending,26.56GB Inconclusive. No repeated unchanged candidate/build/lab/profiling loop or Phase02.

11 Nov System Overview/RAM detail delivery: implemented total/available/used physical RAM cards and selectable volatile history in the explicit combined profile. Ten numeric observations share the original source path; the three additions use one existing memory snapshot, with the same UTC/capture window/sequence and per-reading quality. CPU/RAM legacy remains two observations; default battery/power/volume provider catalogs retain previous behavior. The RAM extension changes no native boundary; the separately evidenced worker publication race and its exact pin update are described below. No new source file, abstraction, package, API/import, native binding/host/parent pin, thread, queue, native execution, shown UI, private deployment/activation, disk recording/AppData or Windows modification.

Requirement evidence: domain golden values, actual zero, bad snapshots and UInt64 subtraction-before-rounding; provider one-read/timing/provenance, immutable old frame, missing/invalid/access-denied/recovery/cancellation; existing verified fake-child bootstrap covers all four profiles and transported GiB timestamps. Existing compiled nonshown WPF cases now cover ten cards, history selector and independent Recording/Live/Pause; steady publication regression retains every sample. New 600-read supplied-data check exercises ten-metric history within unchanged frame/payload limits. Initial focused run: 94/95 passed; legacy CPU/RAM fake-child startup exceeded its existing five-second deadline. Retain ram-focused-01.trx and build/focused log; no relaxed timeout, removed assertion, skip or claimed startup fix. Initial full verify-01: 565/566 passed; normal startup/no-read EOF unexpectedly exited21. Two controlled held-Flush tests reproduced publication-before-idle on startup and read (red 0/2). Fixed only worker phase handling under the same watchdog/read deadline; output-blocked EOF now expires22, active provider EOF still21, queued work fenced. Reviewed worker pin/behavior in ADR0015; other native/host/parent pins unchanged. Containment green 70/70; Final verify-02: Release zero warnings/errors; 568/568 tests, zero skipped; 23 native-boundary checks, 27 packaging checks, formatter, YAML/TOML, locked restore/audit, secrets and 169-file source-manifest preflight all passed. Evidence: artifacts/ram-details-20261111-01/verify-02.log and verify-02-tests.trx. The 600-read fixture retained 300 frames / 1,283,600 payload bytes, largest frame 4,295 bytes. Nonshown compiled renders at logical widths 560/960 were visually reviewed; ten cards fit without horizontal overflow. This is supplied-data/layout evidence, not a displayed native Preview, physical DPI, heap, normal-use performance or endurance result. Actual hardware evidence remains the prior c2b16a1 PARTIAL/INCONCLUSIVE trial, not this fixture work. HR12/M03 Open; G03 independent HUMAN Commercial review Pending; 26.56GB attribution Inconclusive; no Phase02.

11Nov safe Dashboard usability CODE/FIXTURE delivery after owner resume. Same temporary WPF/MVVM/theme/engine:top Pause/Stop strip stays in viewport while content scrolls(PrivatePreview/legacy visibility and enabled bindings retained). Basic counter values/units/quality are directly visible ahead of overview/inventory;unmapped/initial-instance-only scope notice stays visible,source clock/schema and selected-row raw metadata remain in collapsed Advanced Details. No physical device/SSD/Active/Idle inference. Stable bounded readonly256 rows/virtualization/same ItemsSource retained;empty grid collapses. Counter status no longer equates receipt with usable data:explicit warmup,available-count/N-A-count and empty/all-unavailable states,preserving0 vsN-A andSynthetic labels. New pure lifecycle label/raw detail use existing parent fields only(no process poll/I-O/new timer):active session is not a claim the process is still alive,cleanup pending/unknown/nonzero cannot get a normal-exit label,confirmed exit0 is visible without enabling optional diagnostics. Opt-in RAM diagnostics/Recording/Live separation/600read600s/2s10s5s/quotas unchanged. No new abstraction,source file,dependency,import,worker/host/native pin,shownWindow/ComputerUse/native run,private copy/manifest,clipboard/disk recording/AppData or Windows mutation.

Verification artifacts/monitor-usability-20261111-01:finalverify-01 Release0 warnings/errors,555/5550 skipped,23boundary/27packaging/formatter/YAML-TOML/locked restore-audit/secrets/source169 PASS.3 compiled nonshown logical viewport tests560x360/960x760/private+legacy prove stop bounds unchanged after content scroll,raw details collapsed and bound counter rows outside the expander;not desktop input,real monitor DPI/resource/hardware proof. Availability cases cover measured0/partial/all-unavailable/empty/warmup;owned fake child covers never-started/active/normalexit0/unexpected17. Existing steady notifications,stale/replay/cancel/late-result tests retained. Initialfocused01 had legacy fixture5s first-read timeout and new STA-context test teardown hang;phase trace reached close-complete,using explicit bounded dispatcher frame fixed the fixture(3/3 sticky-dispatcher-04 then full555). No product shutdown change,assertion removal,skip or collector timeout relaxation;all failed TRXs/trace evidence preserved,intermittent startup remainsOpen. No new allocation profiling or perf/no-leak/no-wake/accuracy/endurance claim. Latest actualc2b16a1 attempt remainsPARTIAL/INCONCLUSIVE with missing measured disk values/workerexit,all execution scopes consumed;C: candidate remains preserved/inactive. HR12/M03 Open,G03 independent HUMAN Commercial Pending,26.56GB Inconclusive,no Phase02.

Next finite safe outcome:System Overview/RAM capacity/used/available from the existing validated physical-memory read for the explicit combined profile,reusing contracts/cards/history and preserving legacy/default behavior. Code/fixtures only,no new native API/binding/collector invocation/dependency;no redesigned UI or separate native candidate per metric.

11Nov actual second native attempt call_030286a98f544633a48b3c529b3bc598 USED1/1:one exactc2b16a1 ordinary-token UI autoLive,preflight14 hashes/23paths/6runtime+pdh signatures pass. Observed Ready/7 Measured CPU/RAM,battery/power/C:space,70 retained RAM snapshots,recording disabled and additional counter sidecar admitted. Disk rate values/quality NOT inspected:offscreen Advanced Details click failed geometry. Alt+p result unverified;Alt+F4 followed heldUI normal kernel exit0 at110.566s,UiKilledFalse. Abort marker was late,no forced termination. Workerexit/CleanupPending NOT observed;UI kernel0 alone is not worker proof. Later ComputerUse reported owner physicalEscape;all further UI tools stopped,no retry. Overall PARTIAL/INCONCLUSIVE,not app/PDH failure attribution or MốcB/Beta/Phase01 PASS. Summary<=16KiB and bounded wrapper metadata in artifacts/combined-pdh-preview-20261111-01 prefixattempt-02-.5 sparse UI points selected private peak232.703MiB,resident312.059MiB;no worker/GC/accuracy/performance/no-wake/endurance qualification or new allocation profile. Postflight14 hashes/21paths/6runtime+pdh signatures unchanged,active manifest uniquely preserved as preview.used-20261111-01.json hashFAC48A1C...ABEC982,no preview.json. No GPU counter,recording/AppData,Admin/ACL/Windows changes,merge/push or Phase02. Both one-attempt scopes consumed. Preserve sourcec2b16a1/546tests/23boundary/27packaging;no unchanged rebuild. Stop at owner Escape;future safe independent work only after resume,new native execution needs separate exact authority. HR12/M03 Open,G03 HUMAN Pending,intermittent startup/26.56GB and qualification gaps remain open.

11Nov actual runtime authorization call_aea866...ended at first PREFLIGHT failure:controller variable shadowing in Common.Invoke caused ApprovedScopeMismatch before claim/private copy/activation/Process.Start. Candidate absent,UI/worker not created,PDH calls0;not an app/native failure. Original failure/source preserved,no retry. Controller corrected with task-specific root/target names;complete real read-only preflight validates correctC: target/14hashes/4 existing paths/6runtime+pdh signatures/manifest. Contained repo-temp exact-staging fixture verifies14copies/inventory/16leases/write denial with explicitly mocked ACL(no private candidate/app/native process);5 termination mocks and default/consumed-approval denials pass. Production sourcec2b16a1/frozen14 unchanged;retain546/546/Release0 warnings-errors/23boundary/27packaging/source169,not a reason to rebuild. Fresh one-attempt proposal12D6FE1A...4EEDC93 +inert controller69E89B60...73ECD26 keeps identical original scope and requires NEW owner decision because prior first-failure/no-retry attempt ended1/1;0 launches does not grant silent retries. No hardware verification/resource/no-wake/startup-fix claim. HR12/M03 Open,G03 HUMAN Pending,26.56GB Inconclusive,no Phase02. Details/evidence in existing supported-environment plan and artifacts/combined-pdh-preview-20261111-01.

11Nov exact disk-PDH runtime packet PREPARED,not approved/executed:disk-preview-runtime-review.json SHA256BE21AEC6...58C16383 in existing combined-pdh-preview-20261111-01 evidence. Actual metadata inspection found old29b22ff product revision on verified working-tree binaries;one justified sourcec2b16a1 freeze rebuild corrected UI/host/all managed revisions and14 hashes. Old composition result remains historical. Read-only current environment/root4paths/6runtime+pdh signatures and ComputerUse inventory checked;new private target absent,actual target control/new-path trust pending. Initial frozen full suite544/546 failed startup5s and null Stop task in restart test. Improved ONLY tests:fixed stage/cause/readMs evidence,assert nonnull Stop/reset per session/3-frame history;no production change,timeout increase,test removal or skip. Targeted2/2(firstRead226ms),final frozen-runtime-verify-02/full546/5460 skipped/Release0 warnings-errors/23 boundary/27 packaging/source169/config/format/secrets PASS;failed evidence preserved. A green repeat does NOT fix/root-cause intermittent startup;keep it Open and disclose in exploratory native decision. Packet proposes ONE common Preview with PDH disk read/write ONLY,GPU counters OFF while power Unknown;existing display/WPF may still wake dGPU. Includes exact14 hashes/proposed manifest,target,CreateNew-only deployment,strict preflight/bounds/normal-stop criteria and NEW narrow held-UI180s emergency contingency for owner decision,not assumed. See existing supported-environment plan for full concrete scope. No C: private writes/activation/UI or collector/native run,recording/OS changes. No further unchanged build/profile/packet loop while decision pending. HR12/M03 Open,G03 HUMAN Pending,26.56GB Inconclusive;no Beta/Phase01 acceptance or Phase02.

11Nov Mốc B dormant PDH composition delivered after owner CODE/FIXTURE approval(call_31bec4246f3f4e6aabb78195d94d9220,packetB5571472...10D1B9D). Existing numeric provider+one internal injected PdhObservationProvider share owner/session/sequence/frequency;pure sidecar getter,optional N-A,serialized read/dispose and explicit failed-close state. Exactly2 finite combined profiles select disk-only or GPU+disk;default/legacy never create PDH. Disk-only FakeApi evidence shows0 GPU channel calls;does not certify existing display inventory/WPF power behavior. Host factory remains static/nonce-gated/dormant,App/parent require exact matching trusted profile and opt-in;no arbitrary DLL/command/provider selection. Normal factory-result disposal runs serially under existing watchdog,RunAsync remains caller-owned;throw/hang close exits23/22,PDH parent cannot call nonzero normal exit a successful graceful close even when actual process cleanup is confirmed.14 native imports/native binding pins/friend list/dependencies/privileges/budgets unchanged;3 lifecycle/host pins intentionally reviewed in ADR0015. Temporary Advanced Details discloses initial-instance-only enumeration:late game/hotplug/physical GPU/SSD mapping/VRAM/health/thermal are not solved. Counter history/recording stay unfinished and separate from numeric RAM history/Live.

Actual verification:composition-focused-01.trx120/120 and composition-verify-01.log+composition-full-tests.trx546/5460 skipped,Release0 warnings/errors,format/YAML-TOML/locked restore-audit/secrets/source169,23 boundary+27 packaging PASS. Reader/wrapper tests inject FakeApi only;actual child profile/IPC/disposal tests use public Synthetic contracts,not actual PdhReader/native calls in child. Includes no-read/after-read EOF cleanup exactly once,caller ownership,dispose throw/hang,cancel/concurrent read-dispose/warmup/redaction/units/failed close and opt-in rejection;existing regressions retained,no suppression/deadline relaxation. artifacts/combined-pdh-preview-20261111-01/composition-result.json SHA256BAA7B9BC2E5829CB0E1F13CA05B98A101539E0C8EF19AABA2BB5672008C4A63F records one common14-artifact build-output hash review(shared3 assemblies match),NOT private deployment/trust/runtime signatures/launch readiness. No native/PDH/API trial,private copy/active manifest,shown UI,recording/AppData,Admin/ACL/Windows changes or Phase02. Resource bounds are structural,not measured native CPU/RSS/GC/latency/no-wake/accuracy/endurance;26.56GB cause stays Inconclusive,no new profiling. HR12/M03 Open,G03 independent HUMAN Commercial Pending;Mốc B/fullPhase01 NOT accepted. Next:freeze this same source/build and prepare ONE concrete combined deployment/runtime packet,no unchanged rebuild/per-metric EXE/composition-approval loop. GPU counters remain OFF with Unknown power evidence;separate owner approval before any private deployment/activation/native execution.

11Nov combined PDH Preview preparation:ONE concrete composition approval packet is ready at artifacts/combined-pdh-preview-20261111-01/composition-review.json SHA256B5571472EECFC43215C10CC32FED9DD26E6C50B1D690A29242D143C4210D1B9D,based on unchanged production1e9fe55. It identifies actual normal-query disposal and all-channel GPU-selection prerequisites,2 finite dormant profiles,7 production touchpoints plus exact source-guard/test changes,privacy/capability limits and nine real baseline source hashes. Details/references in existing ADR0011;do not duplicate a plan or regenerate the packet while waiting. Registration is explicitly outside the existing code/fixture approval,so owner decision is required ONLY for the new dormant composition/factory+cleanup/channel gates;not another review of delivered bindings/IPC/Dashboard. No real PDH call,new candidate/deployment/activation/reference/recording/Windows change or new test run. Retained532/532/Release0 warnings-errors/21 boundary/27 packaging evidence still applies to source1e9fe55;document/source/packet consistency checked separately. After approval,implement the whole composition+fault fixtures in one delivery. Exact native runtime approval comes after gates/build hashes exist;GPU real queries stay OFF without suitable separately permitted power evidence. Initial-instance-only enumeration,physical GPU/SSD mapping/VRAM/health/thermal,accuracy/resources/endurance/26.56GB attribution remain unfinished;HR12/M03 Open,G03 HUMAN Pending,no Phase02.

Mốc B bounded counter IPC2026-11-11 delivered CODE/FIXTURES. Supplied snapshot now traverses actual fake child ->existing CollectorWorker ->private stdio ->IsolatedObservationProvider ->MainViewModel/256 bounded current-only rows. Normal/default CPU/RAM reply omits the new null field;protocol1 envelope/depth16/128KiB/64 numeric bounds unchanged. Strict older readers reject a non-null new field,so no universal mixed-version compatibility claim. Sidecar schema1/count checked before DTO construction;constructors retain strict redacted aliases,units,provenance and safe reasons. Writer checks numeric owner;parent independently rejects unsolicited/wrong owner/session/sequence/frequency/future/stale/replayed captures. Atomic publication uses original caller cancellation fence. One current immutable snapshot plus only2 scalar high-water values;no new thread,queue,polling,process authority or timeout. Missing sidecar clears current rows but keeps replay high-water;Stop/cancel/retirement/error clears all counter state. Blocked getter exits22 under existing child watchdog before any partial numeric frame is published. Ordinary N/A readings are not protocol failures. Current native deployment/profile explicitly refuses counter opt-in;no real provider/factory/registration/host activation changed. Exactly2 lifecycle source pins reviewed/updated in ADR0015;all14 import bindings/native pins and CollectorHost Program unchanged. Counter rows remain outside numeric history/recording;physical GPU/disk identity,VRAM/health/thermal/activity mapping are NOT implemented by this transport.

Evidence artifacts/counter-transport-20261111-01:transport-focused-02.trx22/22;fullverify-02.log +full-tests-observed.trx532/5320 skipped;Release0 warnings/errors,21 boundary rejection regressions,27 packaging,secrets/source168/locked restore-audit/formatter/YAML-TOML PASS. verify01 stopped at fixture import ordering;formatter corrected it without suppression,the failed log remains. Tests include256-reading framed roundtrip+actual owned-child Dashboard delivery/stable rows,legacy opt-out,missing-return,untrusted owner/timeline/schema/private aliases/unknown/duplicate fields,replay across missing gap,native-deployment opt-in rejection,blocked getter and cancellation after publication with actual owned-exit cleanup. No displayed desktop window or real PDH/collector API,new dependency,recording/AppData,Admin/ACL/Windows change. Bounds are retention/transport limits,NOT measured CPU/RSS/GC/no-wake/endurance/accuracy guarantees. No new performance run or speculative optimization;26.56GB cause remains Inconclusive. HR12/M03 Open,G03 Commercial HUMAN Pending;Mốc B/fullPhase01 not accepted,no Phase02. CPU/RAM's last real1896bbe Preview/evidence and consumed1/1 authority unchanged.

Next usable outcome: ONE combined PDH Preview composition/review packet reusing the delivered backend,IPC and Dashboard,not another isolated EXE per metric. Specify exactly GPU engine-instance utilization and physical-disk read/write rates by capability,unmapped/N-A otherwise;no physicalGPU/SSD-health/thermal claims or wake-free assertion. Registration/real calls remain outside current approval:prepare the concrete permission delta before changing the native composition or running it. Preserve finite Preview,owner-approval and all applicable safety gates;no unchanged profiling/lab repetition.

Mốc B counter projection2026-11-11 delivered CODE/FIXTURES:bounded immutable PerformanceCounterSnapshot contract(session/provider/sequence/capture/frequency/UTC/source quality),opaque alias/unit/reason validation and defensive copy with count read ONCE. PdhReader.Capture bridges existing injected read to this redacted contract;no native factory/registration/IPC change. MainViewModel reads the optional snapshot on its existing worker,requires numeric-frame owner/session/sequence/frequency and current monotonic/UTC boundaries,retains high-water against replay,and rejects Synthetic in PrivatePreview. Optional-source/getter/validation/presentation errors clear only counters,leaving healthy CPU/RAM Live. Cancel/Stop/Close/expiry fence or clear rows;high-water snapshot releases on session stop/renew. Current-only rows remain outside RAM numeric history/recording;those integrations stay in Phase01 scope. Temporary WPF panel defaults to unavailable;unattributed counters/metadata are under collapsed Advanced Details with explicit Synthetic/N-A/Unknown scope. Raw B/s stays exact while display uses MiB/s,preserving positive<0.01 and actual0. No name matching,physical GPU mapping,Active/Idle inference,VRAM/SSD health/temperature claim. Stable read-only observable projection kept same ItemsSource through30 updates,0 collection resets/0 ItemsSource notifications/1 unchanged-source-status transition;no new timer or profiling round. Actual compiled nonshown Window fixture verifies three supplied rows,collapsed default,virtualization,worker getter,Stop clearing;not desktop/hardware/DPI/performance acceptance. Full verify-02 PASS:510/5100 skipped,Release0 warnings/errors,format/YAML-TOML/locked restore-audit/secrets/source167,21 boundary+27 packaging. Focused68/68 passed;fullverify01's2 old Single-DataGrid assertions corrected to named history and checks on BOTH grids,no suppression/removal. Raw logs/TRXs in artifacts/counter-projection-20261111-01. All14 native imports/exact pins,host/worker/parent/protocol unchanged;no PDH/collector call,registration/deployment,Admin,new dependency,recording/AppData/Windows change or Phase02. Physical-device attribution and isolated IPC transport for the new snapshot remain UNIMPLEMENTED/unverified;existing runtime providers do not expose the optional interface. NEXT:carry the bounded snapshot through existing IPC/owned-worker path using ONLY supplied-data fixture,opt-in validation and legacy compatibility;keep native source unregistered and old actual Preview permission consumed. HR12/M03 Open,G03 Commercial HUMAN Pending,26.56GB attribution Inconclusive.

PDH CODE/FIXTURE delivered2026-11-11 under exact owner packet approval. Dormant WindowsPdhApi contains9 private System32 imports/canonical pin99647A3B8431321E230A1289AD0FEFA03720DA0AD920663F4FB05C25B13804A8;existing5 imports and host/parent/worker source pins unchanged. Internal PdhReader uses injected IPdhApi,no actual native constructor/invocation/factory/registration. It implements English wildcard localization,strict x64 pointer-as-offset/MULTI_SZ/UTF16 validation,256 total query counters including temporary localization handle,32 disk-instance aliases,one reusable256KiB native scratch array/queue0,one sizing restart maximum,1s rate warmup/5s gap re-warmup,monotonic reset retirement,per-call+CStatus/type/finite/range checks,real zero preservation,missing/invalid N/A,no counter/session auto-recovery. Cancel/fault releases owned query when confirmed;failed close preserves CleanupPending and counter ownership,no implicit retry;Read/Dispose overlap rejects without closing an in-use handle. Pdh outputs describe unattributed engine-counter instances and reported PhysicalDisk byte rates only:zero physical-GPU aliases,no aggregation/device guessing/SSD identity or health. Raw paths/PIDs/instance strings are not in returned samples/reports;sample time/unit/source/quality/reason retained. Runtime no-wake/availability/identity/accuracy/real memory/latency remain unverified. No new package/tool/driver/privilege/recording/Windows change or Phase02. Full verify-02 PASS:Release0 warnings/errors,490/4900 skipped,format/YAML-TOML/locked restore-audit/secrets/source164,21 boundary rejection regressions and27 packaging checks. Initial CA1068/CA1861 and old5-import assertion failures were corrected without suppression;failed focused TRX and verify-01 transcript preserved. Evidence artifacts/pdh-development-20261111-01/verify-02.log and verified-tests.trx. Narrow Telemetry friend list now EXACT CollectorHost+Nexalyt.Tests for internal fake/ABI tests,no public native factory. This is an adapter code/fixture completion,NOT Mốc B/Phase01/hardware PASS. NEXT:source identity/privacy and Dashboard projection via supplied-data within Phase01,keeping PDH native unregistered;only prepare one combined Preview packet when actual source semantics/deployment/runtime permissions are ready. Mốc A allocations26.56GB Inconclusive,HR12/M03 Open,G03 Commercial HUMAN Pending.

Targeted allocation attribution2026-11-10 COMPLETE;INCONCLUSIVE for actual26.56GB cause. ONE supplied-data pass reused the existing Smoke fixture with7 Synthetic metrics,8 supplied display records,300-row RAM history,accelerated300-frame warmup then20s measured per fresh process. Conditions:nonshown layout,shown static(no source frames),shown Live1Hz,shown Live+one bounded in-process history-peer traversal/sec;no Computer Use queries/external attach/native collector,accessibility retained. Current PrivatePreview correctly rejected Synthetic in initial harness;fixture corrected to existing supplied-data composition,never weakened production guard. Earlier stale App-resource loader mistake and all failed evidence preserved. Successful4/4 exited0,history300/cards7/rows300;Release0 warnings/errors,normal locked restore and existing component regression2/2 pass.

| Condition | Allocation MB/20s | GC0/1/2 delta | Private MiB start->end | Input-probe p95/max ms |
| --- | --- | --- | --- | --- |
| Nonshown Live | 11.928 | 1/1/0 | 73.750->71.777 | 0.713/0.942 |
| Shown static | 0.629 | 0/0/0 | 248.375->225.641 | 0.628/0.710 |
| Shown Live | 19.033 | 2/1/1 | 243.090->227.281 | 0.642/5.910 |
| Shown Live+peers | 20.353 | 2/1/1 | 241.773->226.172 | 0.634/6.476 |

Direct peer-query block allocated1,137,352 bytes;not all UIA overhead. Selected shown heap ended12.38..19.96MiB,resident289.13..290.66MiB,handles changed by7..13. No forced GC,complete render/input measurement or no-leak/endurance inference. All measured conditions captured0 Send operations;they do not reproduce the earlier external ElementProxy/ElementUtil pressure. External clients/workload remain unidentified/uncontrolled;cannot attribute26.56GB solely to app or UIA. Runtime EventListener/latency probes/sample serialization also add fixture overhead;allocation-type ticks are sampled/bounded,not exact per-type totals. One20s run per condition,no statistical significance or native-run equivalence. No production hotspot established,so NO speculative production patch,before/after improvement claim or additional profiling round. Existing26.56GB/12.94GB/35.10GB evidence remains Open. Evidence artifacts/allocation-attribution-20261110-01/{profile-analysis.json,*-03.json,component-regression.trx};source unchanged. NEXT:Mốc B implementation under existing native/dependency permissions;not another allocation lab.

Latest owner uses Mốc A for CPU/RAM Preview(existing MVP-1 DoD) and Mốc B for GPU/SSD/sensors(existing MVP-2);assessment below uses those existing criteria,not a new A-F scope or invented C-F definitions. Full Phase01 and owner acceptance remain separate.

Fixed-worker actual2026-11-10 supersedes prepared/pending wording:owner reply call_80aee211efb74bfc81b8eda83e64689a approved exact1896bbe packet,now USED1/1. One UI auto-Live reached Ready with7 real Measured numeric cards after CPU warmup,battery/power/C: space and Intel UHD/NVIDIA RTX4060 display records(activity Unknown,sensorsN-A). More than200 history snapshots at midpoint;automatic Preview sample/time-limit stop retained297 RAM snapshots(total collected not exported). Recording remained disabled,no automatic restart. RAM diagnostics reported workerExit0/CleanupPendingFalse;normal Close confirmed held UI kernel exit0 then no target window. No UI kill/retry/ACL/Windows change,new API,reference,GPU sensor,recording/AppData or Phase02. Activation preserved as preview.used-20261110-02.json with4908FF9566D5DACD4D0C7610D68BFB86A54186BD2CF0E54CA98D80EFCBC2DBB5,no preview.json. Postflight14 hashes/23 trust paths/6 runtime signatures unchanged. Evidence artifacts/startup-scheduling-20261110-01:actual-run-summary.json,actual-diagnostics.json(combined7460 bytes),owned-preview-ui-exit-01.json,actual-postflight.json. Scoped functional startup/Live/limit/history/cleanup/close checks PASS on this run only;not Beta/Phase01/reliability/accuracy/performance/endurance acceptance. Selected UI private236.105..272.039MiB,worker10.125..17.0625MiB,largest sampled combined285.6249MiB,UI resident309.141..346.934MiB,effective intervalCPU0.155482..1.24014%;not complete maxima/mean/p95. Last cumulative UI allocation26,564,966,416 bytes,GC2157/1224/32;selected heap11,800,888..25,906,048 bytes/handles610..627. Allocation churn remains significant/unattributed,not proven retained-memory leak or solely UIA;resident200MiB target not met at sampled points. Sparse planned observation phases do not control other UIA clients. Thread/native startup now has one functional real success,not proof of sole previous failure cause or coldProcessStart reliability. NEXT:safe supplied-data Dashboard/history allocation work using existing fixture,only change a reproduced hotspot;preserve accessibility,finite limits and no new native trial. HR12/M03 Open,G03 Commercial HUMAN Pending,no Phase02.

Startup scheduling2026-11-10 VERIFIED CODE/FIXTURES:isolated child with ThreadPool max1 reproduces old handshake starvation before factory;baseline2/2 fail(EOF/no factory marker),installed10.0.14 confirms stdin ReadAsync declared by System.IO.Stream. Microsoft ConsoleStream/Stream source in ADR0015 explains fallback scheduling;this is independently exercised on installed runtime,not inferred native trace. Fix uses exactly1 dedicated background input thread per child,synchronous1024-byte startup/request framing sharing the SAME JSON/schema/duplicate validation;factory/provider remain on pool,watchdog remains independent. Normal input/watchdog joins and hung-factory EOF handling verified;queue1/deadlines/native imports/protocol bytes/dependencies unchanged. Tests restrict pool only inside test executable,not testhost/app/Windows. Worker source pin intentionally670BF27B107672DC2E7668DB912ADFC38858FC907DA07287A17D3330679A93A8;others unchanged. Actual evidence artifacts/startup-scheduling-20261110-01:pool-baseline.trx red2/2,pool-fixed.trx green2/2,startup-containment-fixed.trx70/70,fullverify-01 Release0 warnings/errors442/4420 skipped,27 packaging/19 policy/format/config/locked restore-audit/secrets/source161 PASS. Six additional invalid-wire child cases cover0/1025 length,duplicates/unknown properties,truncated header/body,before factory/Ready. Existing200-read fixture observed27.9ms/31.2msCPU/private9,412,608->11,165,696 bytes/handles256->259 then confirmed exit;short supplied-data diagnostic only,not no-leak/heap/endurance/native budget PASS. Actuale4c910d2034.36ms failure and separate coldProcessStart delay are not conclusively attributed/resolved;extra thread stack/real resources require lab. NEXT:one fixed-code candidate for exact owner decision;no runtime execution/deployment by this implementation,no timeout relaxation. HR12/M03 Open,G03 Commercial HUMAN Pending,no Phase02.

Actual trial/fix2026-11-10:e4c910d ONE runtime approval(reply call_de4df1623c89454ba6f2e0851a581a36) USED1/1 UI/auto-Live attempt;preflight23 paths/14 hashes/6 signatures passed. UI observed Stopped/0 history/7 N-A/no inventory;late opt-in RAM context exposes StartupHandshake/DeadlineExceeded/2034.36ms/workerExit-1/cleanupFalse. API-call count UNKNOWN;zero accepted frames does not prove no native work. Normal Close confirmed by retained UI kernel handle(exit0),then target-window absence. No UI kill/retry/ACL edits. Session activation preserved with sameFAFD93EF... hash as preview.failed-startup-20261110-01.json;no active preview.json;postflight23-path trust/14 hashes/6 signatures pass. Evidence artifacts/qualification-20261110-01/actual-run-summary.json,actual-failure-diagnostics.txt(750 bytes),owned-preview-ui-exit-01.json,actual-postflight.json. Functional trial FAIL,not resource/endurance/accuracy/no-wake acceptance.

Concrete posttrial code fix:RunDevelopmentTrialCoreAsync used MonitoringFaulted as stop reason,overwriting the original allowlisted read cause on cards. Now stop uses captured source reason only for that generic report category;independent resource/safety failures retain their causes,legacy FailureCode/ReadFailureReason schema and cleanup gates unchanged. Strengthened two existing fixtures(no new test cases):actual owned hanging fixture checks retained CollectorReadTimedOut/deadline guidance;compiled nonshown Preview read-fault/resource-fault checks original reasons. Baseline red TRX preserves reproduced private overwrite AND an unrelated cold fixture timeout at ProcessStart before its expectedRequestExchange stage;do not attribute that to this UI bug. Fixed6/6 focused and full normal fault-cause-verify-02 PASS434/4340 skipped,Release0 warnings/errors,27 packaging/19 native-policy/format/config/locked restore-audit/secrets/source161. All native pins/dependencies/timeouts unchanged;no live rerun/deployment. Startup root cause remains OPEN despite later fixture passes. NEXT:bounded source/fixture startup scheduling investigation with actionable evidence only,no speculative timeout relaxation or unchanged native/candidate loop. HR12/M03 Open,G03 Commercial HUMAN Pending,no Phase02.

Qualification/preparation2026-11-10 COMPLETE (AUTOMATED only):found existing Microsoft Store PowerShell7.6.9 through unsandboxed Get-Command;earlier sandbox-only missing-tool diagnosis was incomplete. No install,PATH/policy/OS changes. Full normal verify PASS on sourcee4c910d9dad75993bfb4ac8b009e145b245fafbb:Release0 warnings/errors,434/4340 skipped,27 packaging,19 native-policy negatives,format/config/YAML-TOML/locked restore-audit/secrets/exact161-source manifest. Evidence artifacts/qualification-20261110-01/verify-01.log and verified-tests.trx. Reused old preparation-only script with exact commit/TRX/target substitutions;both binary ProductVersions match frozen source. NEW private System-Overview-PrivatePreview-20261110-01 contains7 UI+7 collector files and preview.pending.json only;full owner/ancestor/writer/reparse policy22 paths,14 copied hashes and6 exact runtime signatures pass. No ACL edits,old candidate overwrite/delete,App/native run or activation. Review combined-preview-review.json SHA2568D167BBA5DD762698BDD608C8855EAA55519D5CBC65F25EE0C45CB300910C901,pending manifestFAFD93EF7D43231F4E560B82320268568F443300EE45D0D1A16BF9E7E8B29C80. Next is one exact owner run decision per current supported-environment packet,using owned Process handle/leases rather than CUA launch alone. Native accuracy/resources/endurance/no-wake remain unqualified;old6a9f744 approval used1/1,HR12/M03 Open,G03 Commercial HUMAN Pending,no Phase02. No unchanged rebuild or extra candidate for subsequent docs-only edits.

Approved narrow ACL remediation2026-11-10 COMPLETE:owner approved the exact2 explicit Allow Modify+Synchronize ACE removals on candidate6a9f744 root only. All22 snapshot paths and14 hashes/manifest matched before change;CreateNew backup acl-before-approved-change.json saved before one Set-Acl on the root. Root equals approved proposedSddl. Initial postcheck failed because its expected descendant rules omitted sandbox ReadAndExecute inherited from the unchanged lab root;Windows correctly restored that existing permission after the merged Modify ACEs were removed. The failed result is preserved;corrected read-only verification of all21 candidate entries+4 ancestors passes,without a second ACL write. DIABLO/SYSTEM/Administrators and all other approved rights remain;14 files and preserved manifest unchanged,no active preview.json,no launch/native call. Evidence artifacts/startup-guidance-20261110-01/acl-approved-change-result.json(initial checker failure) and acl-approved-readonly-postcheck.json(final). No production code change or unchanged build/test rerun needed for this scoped OS-permission transaction. This approval is consumed for the exact repair,not recurring ACL changes or a native retry;source startup guidance3ff14fe remains undeployed. HR12/M03 Open,G03 Commercial HUMAN Pending,no Phase02.

2026-11-10 correction and startup delivery:the owner-approved6a9f744 ONE launch on09Nov displayed Live unavailable/N/A/0 history before collector admission. It is FAILED_PREFLIGHT,not native success;no retry authority. CUA later found no target window;kernel exit/normal Close unverified. Activation preserved as preview.failed-preflight-20261109.json(hash2CDA4887B97303546250F0B4FF646EF5B9D06177326BC70DFBADDDB26AE76301);no active preview.json. Earlier READY_FOR_OWNER_REVIEW_ONLY/milestoneA wording below was premature:hash/owner/reparse review omitted full ancestor and writer-ACL enforcement. Read-only10Nov review mirrors DevelopmentLab.CheckPath on22 paths:2 explicit candidate-root Allow Modify+Synchronize ACEs generate36 direct/inherited policy violations;checked ancestors otherwise pass that predicate. Root-only removal proposal/before SDDL in artifacts/startup-guidance-20261110-01/acl-review.json,NOT applied/authorized;no general effective-access/atomic-identity guarantee. No lab/ACL/OS/native changes today.

Implemented startup outcome:App maps caught deployment failure to bounded fixed code/guidance before binding the unavailable Preview. Existing Advanced Details shows code;main guidance describes missing/access/owner/writer/link/integrity/layout/manifest/context failure or generic fallback. No raw exception/path/account/inner exception retention,no extra log/store/dependency/interface/timer,auto-fix/elevation/retry or native pin change. One privacy/failure matrix test plus strengthened existing compiled nonshown unavailable-Preview binding/zero-read/Close fixture;initial CA2201 test-construction failures fixed without suppressions. Locked restore/Release0 warnings/errors,focused2/2 and full434/4340 skipped PASS;TRXs in artifacts/startup-guidance-20261110-01. PowerShell7 unavailable,so fullverify/packaging scripts NOT rerun;do not install tools or bypass policy. This is code/fixture delivery,not hardware/PrivateBeta/Phase01 acceptance. Next lab decision is concrete ACL delta;no repeated candidate/build/native run. A-F labels/DoD were not found in repository or resubmitted text;retain original Phase01 scope and do not invent milestone completion. HR12/M03 Open,G03 Commercial HUMAN Pending,no Phase02.

Steady Live publication2026-11-05 VERIFIED(CODE/FIXTURES only):after first accepted sample,successful monitoring reads retain Ready;numeric/history/quality publication still happens per frame. Lifecycle/readiness notifications remain on start,guard,terminal and manual-refresh paths;legacy lab counter Status still updates each sample;Private Preview emits Preparing->Live guidance once. Deterministic30-frame7-metric steady measurement window(after sample1 event,before sample30 stop):State events87->0,Private Status116->0,Start/Stop readiness232->0,guidance145->1;legacy Status116->29/guidance145->0,all30 sample events/history sequences0..29 retained. Initial red baseline preserved in artifacts/live-publication-20261105-01/publication-baseline.trx;before/after parsed from actual TRX in publication-comparison.json. Held-read cases confirm display expiry while next read waits,immutable source quality,late-cancel/fault rejection and history retention. Existing compiled WPF history/selection/accessibility-peer test now listens to MonitoringSamples,the actual per-frame signal,instead of redundant State broadcasts;no checks removed. Final verify-01 Release0 warnings/errors,433/4330 skipped,27 packaging,19 boundary negatives,format/config/secrets/source161 PASS. No source sampling/cadence/timeout,worker/native pin/dependency/UIA/accessibility change,new timer/interface or mutable-card redesign. Both frozen deployments/pending+used manifests/trust/runtime matched read-only;no active manifest/native replay/deployment/OS change. Reduced redundant publication is proven;12.94GB/35.10GB allocation causes/normal-use performance/endurance remain UNPROVEN. NEXT:bounded compiled-fixture inspection of remaining card/control lifetime,retain details/selection and refactor only with evidence of unnecessary churn;no unchanged native/profiling/design loop. HR12/M03 Open,G03 HUMAN Pending,no Phase02.

Stable ItemsSource amendment2026-11-09 VERIFIED(CODE/FIXTURES only):the private card collection remains the single window-scoped ItemsSource;accepted Live samples replace items by index and WPF receives those item changes without a second Cards property publication. Release focused tests pass for legacy and Private Preview:30 sample events/30 history frames,States0,readiness0,Cards0;legacy Status29 and Private guidance1 remain. Evidence is in artifacts/live-card-lifetime-20261109-01/cards-notification-comparison.json and focused-steady-cards.trx. Manual refresh,terminal/error paths and accessibility bindings remain covered;no collection/card redesign,provider/native/dependency/cadence/budget change. This removes one proven binding announcement source only;it does not explain cumulative allocation or establish no-leak/performance/endurance/native qualification. NEXT:use the bounded full verify as the checkpoint gate,then move to the next Phase01 product slice without another unchanged lifetime/profile loop. HR12/M03 Open,G03 HUMAN Pending,no Phase02.

Candidate build review2026-11-09 CODE/DEPLOYMENT ARTIFACT ONLY:source checkpoint6a9f744 published framework-dependent for the existing net10.0-windows/.NET10.0.14 RollForward Disable composition into artifacts/preview-candidate-6a9f744. UI and collector each contain exactly7 reviewed files;candidate-review.json records lengths/hashes and explicitly marks activation DISARMED with no preview.json. The D:\ checkout artifact path is not an approved execution root;no private ACL/reparse/runtime preflight,manifest,App/native launch or new authority was created. This mốc proves reproducible build output only. NEXT:read-only trust/runtime preflight for a separate private staging path,then one exact combined Preview packet if all prerequisites pass;do not run this artifact or infer native/accuracy/performance acceptance. HR12/M03 Open,G03 HUMAN Pending,no Phase02.

Private staging preflight2026-11-09 CODE/DEPLOYMENT REVIEW ONLY:the14 files from6a9f744 are copied to C:\Users\DIABLO\Nexalyt-PrivateLab\System-Overview-PrivatePreview-20261109-01 under the owner-controlled local path. Hashes match candidate-review.json,all checked paths have no reparse attribute,owner is DIABLO,UI/collector runtimeconfig files pin .NET10.0.14 with RollForward Disable,and no preview.json activation file exists. Evidence is staging-review.json,preflight-acl.json and preflight-result.json in that private directory. This is READY_FOR_OWNER_REVIEW_ONLY,not a native run or accuracy/performance proof. NEXT:one concrete combined Preview approval request;scope remains standard user,CPU/RAM+power+selected C: space+display inventory,<=600 reads/600s,2s/10s/5s,guarded Stop/Close,RAM-only diagnostics,no recording/GPU sensors/Admin/Windows changes. HR12/M03 Open,G03 HUMAN Pending,no Phase02.

Combined REAL trial2026-11-05 COMPLETE/scoped functional checks PASS:owner approveded7107b once;201 frames/7 Measured numeric cards+Intel UHD/NVIDIA RTX4060 inventory,Pause/worker exit0/cleanupFalse,normal Close/UI kernel exit0/absent target window. Permission CONSUMED1/1,no replay. Final23 paths/14 hashes/pending+used manifests/6 runtime signatures and old14+manifest unchanged;activation disarmed by preserving session-owned manifest under used name. No code/SDK/dependency/Windows/ACL change;prior429/429 source-UI evidence not rerun/relabelled as native accuracy proof. Raw/summary evidence artifacts/computer-use-recovery-20261105-01/run-summary-01.json(5843 bytes,manual screenshot observations,not raw sensor trace). Sparse ownCPU0.12812..0.736927%,largest sampled combined private280.4261MiB,UI cumulative~12.94GB/heap last~22.46MB;performance Inconclusive,not no-leak/endurance/dGPU wake. Older35.10GB/UIA source-client ambiguity preserved. NEXT:focused managed review of actual steady Live publication/Refreshing->Ready/card replacement fan-out;measure/fix only demonstrated unnecessary work with supplied readers,keep accessibility;do not repeat unchanged hardware/profile/design loops. HR12/M03 Open,G03 HUMAN Pending,no Phase02.

Computer Use recovery2026-11-05:real inventory,own Calculator activation/screenshot/key4 and normal Close/absence passed;AX text null,so use screenshots/coordinates and do not claim full accessibility-path recovery. No Nexalyt/native collector run. Frozen ed7107b14 artifacts+pending manifest/22 trust paths/6 Microsoft runtime signatures reverified;old CPU/RAM14+manifest unchanged,current standard-user23H2/22631.6199. Evidence artifacts/computer-use-recovery-20261105-01. No code/dependency/Windows/config/ACL/helper changes or repeated full gates;429/429 source UI evidence remains prior verified. NEXT:exact ONE combined runtime approval per existing packet;candidate stays pending and UI43aa5ba is not redeployed. HR12/M03 Open,G03 HUMAN Pending,no Phase02.

Owner clarification2026-11-04 IMPLEMENTED: TEMPORARY functional UI,not visual polish. Existing system-color/native-control styles now live in one window-scoped Themes/Dashboard.xaml;7 Live cards precede inventory in two columns,long labels/values wrap,history/GPU/Advanced Details and lifecycle/Recording controls remain. Measurement/ViewModel/provider/worker/native/dependency code unchanged;no custom dark templates,animation,new timer or UI framework. Modern Dark remains a future product target,not current priority. Final verify-02 Release0 warnings/errors,429/4290 skipped,27 packaging,19 policy negatives,format/config/secrets/source161 PASS. Two compiled NONSHOWN supplied-reader layout cases at560/960 verify all7 card bounds/bindings,collapsed details,RAM history,virtualization and recording disabled;renders visually inspected. Tests follow the separated resource dictionary while preserving system-color/accessibility/lifecycle gates;initial stale-location failures and draft evidence retained in artifacts/dashboard-theme-20261104-01. Initial transparent-background export corrected in the test renderer,not a shipped theme workaround. No actual App/collector/physical DPI/Narrator/power/endurance/resource qualification. Both frozen deployments(28 files),both manifests/original ZIP unchanged;ed7107b candidate remains INACTIVE. NEXT:restore runtime test access then exact ONE combined owner-approved Preview run;no further cosmetic UI work or candidate regeneration. HR12/M03 Open,G03 HUMAN Pending,no Phase02.


Combined Preview preparation2026-11-04: frozen code ed7107b copied to one NEW private deployment,14 artifacts and pending manifest/22 trusted paths/6 runtime signatures rechecked. No active manifest,App/native call,ACL edit or prior Preview overwrite;old14+manifest unchanged.427/427 tests and Release evidence are reused from unchanged production code,not rerun for docs-only preparation. Read-only check script Count enumeration bug fixed before successful postflight;failed log retained. Exact scope/risks and requested ONE execution are in the [combined packet](../SUPPORTED-ENVIRONMENT-TEST-PLAN.md#combined-preview-2026-11-04). Actual execution remains unapproved;no Beta/performance/no-wake/HR12/M03/G03 PASS. Runtime preflight blocker:Computer Use package imports but list_windows fails native pipe unavailable/os error2 BEFORE any new Nexalyt launch. No native approval requested/run or helper/config change. NEXT:safe existing Dashboard presentation/ModernDark readiness through nonshown fixtures;keep candidate frozen and restore connectivity before exact runtime decision.

Combined Preview readiness2026-11-04 (CODE/FIXTURES complete): immutable explicit CollectorProfile shared by manifest,parent,guarded host factory and UI;legacy/default CPU/RAM preserved. Combined requires canonical drive root,exact7 numeric capabilities and inventory opt-in;unknown/mismatched profiles fail closed. Only finite validated profile/root values pass the scrubbed child environment;no arbitrary arguments/commands. Existing process ownership,watchdog,timeout,cleanup,power/resource gates unchanged. No combined activation manifest/deployment,App/native/drive/GPU invocation or previous private EXE overwrite. Supplied-reader bootstrap verifies2/7 metrics,session/sequence,cached inventory and confirmed exit;compiled nonshown Window verifies Auto-Live,7 cards/2 adapters,RAM history,Recording separation,Pause/Close and no restart. Final combined-verify-01:Release0 warnings/errors,427/4270 skipped,27 packaging,19 exact policy negatives,format/config/secrets/source160 PASS;12 focused cases included. Raw TRX/source-pin review and failed build logs retained in artifacts/combined-preview-readiness-20261104-01. Initial missing WPF generated-source CS2001 remains unexplained (subsequent builds passed);missing test import fixed. No real-source accuracy/performance/no-wake/physical SSD/GPU sensor evidence. NEXT:one combined candidate/deployment trust/execution packet;native execution still requires exact owner approval. HR12/M03 Open,G03 HUMAN Pending,no Phase02.

GPU binding delivery2026-11-04 (Verified compile-only/fixtures; NOT activated): owner explicitly approved the single EnumDisplayDevicesW System32 import CODE/FIXTURES only;no actual GPU call/activation. Move reviewed source proposal4B945E41... into internal sealed WindowsDisplayAdapterReader,extract only pure byte-to-description projection for deterministic ABI tests. Add exact-file hash guard and precise fifth-import ABI/layout checks,keep old4 imports/pins/host/parent/worker unchanged. Replace duplicated proposed-layout test structs with reflection over compiled production type;exercise projection with supplied bytes and reject index>8 BEFORE native entry. No dependency,public concrete reader/factory,unsafe/native allocation,App/host registration,DXGI/NVAPI/VRAM/Admin or standalone Preview/lab. Full Release/gates/diff/checkpoint required;native call behavior/no-wake/performance remain unverified and need ONE future combined Preview execution packet.

Actual binding evidence artifacts/gpu-inventory-development-20261104-01: binding-focused-01 build caught CA1512 explicit-throw idiom,fixed with equivalent ThrowIfGreaterThan;binding-focused-02 caught CA1855 test Fill(0),fixed with Clear;no suppression/gate downgrade. FINAL binding-verify-03/binding-verified-final-03.trx Release0 warnings/errors,415/4150 failed/skipped,27 packaging/19 policy negatives/format/locked restore/audit/YAML-TOML/source-secrets/159-file manifest PASS. Test total intentionally unchanged:remove one duplicate proposed-layout test and its copied structs,replace with one stronger case using compiled production struct/projection. Exact private5-import/signature/System32/LastError checks retain original4 coverage;actual840-byte type/offsets,Unicode/NUL/empty/128-word unterminated strings/flags/ignored canaries validated using managed bytes. New negatives reject drift in binding file and Desktop activation/reference. Canonical LF pin AF5403AD7821EA37B800226B956486DB9EABEC765714E0197EEAED4189E2B364;old4 source pins unchanged. No real Read/PInvoke/constructor invocation,source registration,App/native/drive/GPU launch,private overwrite,extra EXE,dependency,source ZIP or lab. Native-call marshalling/actual discovery/no-wake/overhead remain UNVERIFIED.

Next safe outcome:prepare common Preview composition/deployment readiness in CODE/FIXTURES for CPU/RAM,battery,logical-drive space and display inventory,with capability gaps declared and all runtime execution still gated. Do not turn this code-only approval into automatic native/App activation. Actual use needs ONE precise combined Preview packet;keep600 reads/600s/current timeouts/resource/power/cleanup/no restart. Physical SSD health andGPU activity/VRAM/temperature remain incomplete;HR12/M03/startup/WPF CS2001 Open,G03 HUMAN Pending,no Phase02.


GPU inventory delivery2026-11-04 (Verified code/fixtures; actual binding pending code-boundary decision): bounded session display-adapter inventory,not GPU utilization/power state. Microsoft EnumDisplayDevicesW reports session display adapters;desktop attachment/primary/mirroring flags do not establish integrated/discrete role or Active/Idle. QueryVideoMemoryInfo is per-process,not total-machine VRAM usage. Implement typed bounded metadata ->existing owned worker/IPC ->Dashboard with supplied-reader fixtures first;no new native declaration/execution,device/context creation,dependency,driver or GPU query. Actual EnumDisplayDevicesW binding requires a separately reviewed narrow source-boundary exception before adding a fifth import. No-wake behavior remains unverified. Keep numeric history schema and legacy reply bytes when no metadata,explicit parent opt-in for the new metadata field,one metadata snapshot per segment,max8 entries/128-char names,session/source/clock fencing and cleanup. Native host composition remains CPU/RAM-only;no Preview/lab per reading. Acceptance: projection/limits/privacy/null-vs-empty,wire/ownership/fault/cancel and actual supplied-data UI bindings,full Release/gates,then checkpoint plus concrete code-only API proposal. HR12/M03 Open,G03 HUMAN Pending,no Phase02.

Actual evidence artifacts/gpu-inventory-development-20261104-01: focused-01 build caught CA1822 on constant-only DTO accessors;fixed with immutable instance backing,not suppressions. focused-02 Release0 warnings/errors11/11;focused-03 +gpu-focused-03.trx14/14 focused PASS. FINAL gpu-verify-04/gpu-verified-final-04.trx Release0 warnings/errors,415/4150 failed/skipped (402 retained +13 new),27 packaging/17 policy negatives/format/locked restore/audit/YAML-TOML/source-secrets/158-source manifest PASS. Projection retains both supplied attached/unattached adapters with independent Unknown activity/role,N/A sensors;max8 entries/9 calls,unavailable vs absence,redaction,immutable copies,cancel/clock/invalid inputs covered. Legacy wire omits metadata;forged schema/API/activity rejected;parent opt-in and source-session fencing checked. Actual supplied-reader child ->7 numeric cards+2 inventory entries ->compiled production-XAML bindings/named peers,second numeric read keeps same snapshot/card references,Stop clears bound UI/metadata+kernel exit0. GPU-hang supplied reader exits22 via child250ms watchdog before parent5s;not actual API/driver containment. Managed proposed DISPLAY_DEVICEW layout840/offsets verified without adding/calling the import. Observer failures are flushed on existing UI tick,outside lifecycle,disable inventory presentation for that model without preventing numeric Stop;no new timer/queue/task.

Resources:at most one immutable inventory per segment,eight128-char descriptions+bounded cards,one optional message within existing128KiB reply,metadata never copied into300-frame history or diagnostics. Runtime allocation/CPU/RAM/dGPU wake/native accuracy/real hotplug are UNMEASURED,not performance/no-leak PASS. New contracts/capture/presentation/test files4;numeric schema/history/legacy2/3/5/7 profiles retained,no dependencies/projects/EXEs/new API imports. Worker and parent pins change ONLY for bounded metadata and original-token commit fence;native-reader984B... and native-host07287... remain unchanged. No actual new App/native/GPU/drive run/private deployment/ZIP/candidate/lab.

Next concrete decision:code-only addition of one System32 EnumDisplayDevicesW binding per ADR0011,not GPU execution. Exact uncompiled proposal artifact WindowsDisplayAdapterReader.cs.proposed SHA256 4B945E41B028015334BBFF433E2E8EE33B3F01C1F29EE6EA0F31952DDDB7A611;gpu-binding-code-review.json scopes it. Current import guard/ABI tests still allow only4;do not add fifth import before owner approval. After a code decision,implement/verify the dormant binding,then continue one combined Preview with reviewed capability gaps;actual execution needs ONE combined packet rather than per-reading labs. Physical SSD identity/health,GPU activity/VRAM/temperature and full qualification remain unfinished. HR12/M03/startup/WPF CS2001 Open,G03 HUMAN Pending,no Phase02.


Storage delivery2026-11-04 (Verified code/fixtures; no actual drive read): one explicitly selected,reported-fixed logical-drive namespace,reported capacity and caller-available space in GiB. Built-in DriveInfo only;no new P/Invoke/dependency/project,drive enumeration,files/labels/serials,SMART/repair/admin or activation. Volumes are not physical SSD identity/health;quota and separately acquired values are explicit limitations. Optional typed reader plugs into existing observation capture/worker/IPC/history;legacy2/3/5 profiles remain unchanged. Two new readings share one acquired snapshot/window/UTC and fail N/A together on read errors. Tests use supplied readers only,plus existing owned fixture worker;actual DriveInfo reader is never invoked. Keep600-read/600s preview ceilings and2s/10s/5s guards,no private deployment/new EXE/lab. Acceptance: golden/range/error/cancel/no-background and combined7-metric worker/history/cleanup tests,then full Release/verify/diff. Source-only rollback;physical SSD capability and GPU remain unfinished,HR12/M03 Open,G03 HUMAN Pending,no Phase02.

Actual evidence artifacts/storage-development-20261104-01: storage-focused-01 Release0 warnings/errors,17/17 focused cases PASS. FINAL storage-verify-02/storage-verified-final-02.trx Release0 warnings/errors,402/4020 failed/skipped (387 retained +15 cases),27 packaging/17 boundary negatives/format/locked restore/audit/YAML-TOML/source-secrets/154-path manifest PASS. One new reviewed source file VolumeSpaceReader contains only the typed snapshot/seam and dormant .NET wrapper;all4 native pins/dependencies/projects/host source unchanged. Cases cover signed/zero/Int64 bounds/GiB rounding,once-only capture and shared timing,unready/IO/access failure preserving RAM+power,late cancellation discarding all7/resetting CPU,negative GiB rejected by history+UI,root/UNC/device/ADS/trailing-space syntax rejection BEFORE I-O,and pure constructor normalization (no Read invocation). Actual supplied-data child IPC ->7 Dashboard cards ->two history frames ->kernel exit0/cleanup confirmed. Separate supplied volume-hang exits by child's250ms watchdog22 before parent5s timeout,no partial7-value frame or native API;this is fixture containment,not real driver/kernel-hang proof. Fixture numeric data labeled Synthetic;no fake production provider.

Limits retained:one selected logical-drive namespace,no enumeration/serial/label/path export or disk writes,queue1 and existing300-frame/8MiB/5min RAM bounds,finite Preview600 reads/600s,no auto restart. Optional extra values incur bounded allocations;real I-O latency/resource/device wake/quotas/mapping/removal/supported-client behavior are unmeasured. No actual volume/native/App launch,private EXE overwrite,ZIP or new lab. Physical SSD identity/SMART/health remain unfinished,not implied by capacity. Next is GPU inventory/activity source work within Phase01 code/fixtures,with any genuinely new interop/source-boundary authority reviewed explicitly;no actual GPU query or waking dGPU inferred. Continue toward ONE combined Preview/execution packet,not per-reading EXEs/labs. HR12/M03/startup cause/WPF CS2001 Open,G03 HUMAN Pending,no Phase02.


Combined Preview delivery2026-11-04 (owner approved): integrate battery/SSD/GPU into ONE future Nexalyt Preview and one reviewed execution packet, not separate user EXEs/labs per reading. Hardware capabilities ship only when reviewed; unsupported/unproven sources remain explicitly N/A, never fabricated or used to wake a sleeping dGPU. This is development sequencing, not permission to execute new collectors, weaken isolation or remove finite session/resource bounds. No unchanged candidate/ZIP/lab loop.

Battery/power delivery (Verified code/fixtures; no native activation): extend existing supplied-reader provider with an explicit dormant five-metric CPU/RAM/power catalog. Preserve legacy two/three-metric profiles and native host CPU/RAM-only startup. One GetSystemPowerStatus snapshot supplies battery percentage/AC connection/charging, with identical provenance/timing; no repeated power reads. bool-unit values are exactly0/1 or missing. Pure sentinel/flag calculation tests, mixed-status/provenance/cancel tests, existing fixture-worker IPC/history/cleanup roundtrip and Release/full gates precede checkpoint. Native source change is only forwarding existing ACLineStatus byte; review/pin in ADR0011, no new imports/privileges/dependencies. No real native/power/GPU/SSD run, persistent output or private EXE update. Rollback source-only; HR12/M03 Open,G03 HUMAN Pending,no Phase02.

Actual evidence artifacts/combined-preview-development-20261104-01: power-focused-01 Release0 warnings/errors,24/24 focused tests; power-verify-02 +power-verified-final-02.trx pass387/387 total0 failed/skipped (369 retained +18 new cases),27 packaging/17 boundary negatives/format/locked restore/audit/YAML-TOML/source-secrets/153-path manifest PASS. Golden cases preserve real0 vs255Unknown,absent/reserved flags,AC independent of charging/percentage. Three source calls yield5 observations; matched power windows/UTC/identity tested,permission failure preserves RAM,cancel during battery discards whole frame/resets CPU. Corrupted bool -1/0.5/2 rejected by BOTH history and Dashboard. Existing fixture EXE adds supplied-reader mode; actual owned-worker IPC ->Dashboard5 cards ->two history frames ->confirmed Stop/kernel exit0,all actual numeric fixture values labeled Synthetic. No fake provider in production. Existing CPU/RAM-only profile never invokes battery and all old regression cases retained. Resource retention/queue/history limits unchanged,no new sampler/task/EXE/project/package;5 values per frame may add bounded allocation and actual combined-profile overhead/dGPU/endurance remain UNMEASURED. No source ZIP/candidate/deployment/new lab. Current host remains CPU/RAM-only;the native reader pin changes only for forwarding the already-declared AC byte,not new imports. Next outcome: SSD/storage overview code/fixtures with honest logical-volume vs physical-SSD capability labels,then GPU;prepare one combined Preview only after sufficient reviewed sources,one concrete execution approval packet rather than per-reading labs. Internal owned worker executable remains required for isolation;only one user-facing Nexalyt Preview.


System Overview runtime-metadata delivery2026-11-04 (Verified code/fixtures; live startup untested): immutable five-field startup snapshot via built-in RuntimeInformation/Environment APIs, captured once off UI in App and injected into MainViewModel. Display opaque OS text, underlying OS/app architecture, runtime and process CPU availability; not hardware topology/physical cores or a supported-Windows verdict. No sensors/new native imports/dependencies/worker profile, no recording/file logs or private deployment overwrite. Reuse current WPF semantic styles; provenance/scope/status/UTC in Advanced Details, field failures N/A with bounded text. Acceptance: getter-count/immutability/fault/privacy/limit tests and actual XAML binding with supplied inputs, then full Release/verify/diff/manifest review. Tests do not call Capture or launch App/native; no hardware/UI/performance qualification inferred. Rollback is a reviewed source revert. Hardware inventory/sensors/ModernDark/recording/qualification remain in the existing backlog; HR12/M03 Open, G03 HUMAN Pending, no Phase02.

Primary API review: Microsoft [OSDescription](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.interopservices.runtimeinformation.osdescription?view=net-10.0) specifies opaque presentation text, not a parseable support/version contract; [OSArchitecture](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.interopservices.runtimeinformation.osarchitecture?view=net-10.0) is runtime-reported underlying architecture; [ProcessorCount](https://learn.microsoft.com/en-us/dotnet/api/system.environment.processorcount?view=net-10.0) reflects process affinity/quota and is fixed at runtime startup. [ProcessArchitecture](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.interopservices.runtimeinformation.processarchitecture?view=net-10.0) and [FrameworkDescription](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.interopservices.runtimeinformation.frameworkdescription?view=net-10.0) describe the app/runtime, not installed hardware. These are .NET built-in APIs, no upstream code/binary copied or license/dependency change. Main overview shows only OS/OS architecture; app architecture/runtime/process CPU budget plus per-field source/status/scope/UTC remain collapsed in Advanced Details. Not CPU model/installed RAM/GPU/SSD inventory. Bounded retention by construction: one immutable five-entry snapshot (values<=256 UTF-16 code units) plus a two-entry reference projection; no timer/task retained, disk/network output, device identifiers, getters on refresh or diagnostic export. This is not measured total heap/startup latency or a no-leak claim.

Actual evidence: artifacts/cpu-ram-preview-20261103-01/overview-verify-01.log caught two CA1861 test-array analyzer errors, fixed using static readonly arrays without suppression. overview-verify-02.log/overview-failed-02.trx retained368/369: binding validator rejected previously unknown/untyped Overview templates. Added explicit template DataType + exact validator mapping, not bypass; focused-03 Release0 warnings/errors and9/9 tests0 skipped pass. Covers once-only supplied getters, immutable/projection identity, exact256/257 limits, null/empty/control/bidi/unpaired surrogate, field-failure isolation/negative CPU count, sanitized N/A and real production XAML labels/values/Advanced Details with no Window.Show. No production Capture/App startup/native collector invoked by these tests. Full overview-verify-04 and FINAL overview-verify-05 pass369/369 tests0 failed/skipped, Release0 warnings/errors, format/locked restore/audit/YAML-TOML/source-secrets/tooling17/packaging27 PASS. Final review applies the existing card pattern of explicit label-based automation names to Overview containers; actual peer name asserted in the same fixture, no disabled accessibility or new profile.153 exact reviewed source paths;all4 native pins/dependencies unchanged. No source ZIP/private deployment/native run or real performance/compatibility acceptance. Current source checkpoint is independent of frozen11e8407. Next concrete outcome: battery/power read-only capability in code/fixtures using existing measurement/worker boundaries; actual activation remains separately gated. Optional persistent diagnostics remains unfinished; HR12/M03 Open and G03 HUMAN Pending.


Authorized by owner2026-10-21 after Conditional PASS of Phase00/cf87a32. Phase01 in progress, not complete. M03 remains Medium/Open. Product scope/all9 groups and Phase00-06 order stay intact. No Phase02 or native/system execution is authorized by this plan.

## Incremental acceptance

Lightweight diagnostics2026-11-03 - RAM REPORT CODE/COMPILED-FIXTURES VERIFIED;disk logging incomplete. Add opt-in,default-off RAM diagnostics to existing Advanced Details:32 lifecycle/context/fault entries,5min monotonic retention,16KiB UTF8 report;resource projections at most once/30s from existing guard,no extra collector/timer/background task. Report includes allowlisted failure stage/cause/numeric native code,nullable cleanup/exit and own-process CPU/private/resident/heap/allocation/GC/handles only. No sensor trace,personal paths/names/PID/session IDs/raw exceptions,automatic clipboard/network/file/AppData write. Read-only selectable report supports manual copy;disable clears app-owned diagnostics. Clock reset expires incomparable timing;diagnostic observer failure disables diagnostics without blocking Live cleanup. Disk/crash-persistent logging remains unimplemented and retained in backlog,not declared complete or used to block independent Phase01 work. Reuse lifecycle tests plus buffer privacy/bounds/throttle/clock cases;no dependency/project/native pin change. Two intentional source-manifest additions(151 files). Final diagnostics-verify-04:Release0 warnings/errors,361/3610 skipped,27 packaging/format/locked restore/audit/YAML/TOML/source/secrets/tooling17 boundary checks PASS. Six new meaningful buffer tests cover privacy/nullable exits,1000-entry overflow/exact300s expiry,30s throttle,clock reset/frequency changes,extreme numeric/fixed fault details and failing diagnostic observer. Existing five compiled Preview lifecycle cases now exercise the actual checkbox binding/read-only report,guard/read failures and Close;report notifications flush only on the existing UI tick so observers cannot reenter lifecycle critical points. Resource projection accepts only newly admitted guard points. No extra native run,shown UI or real heap/overhead measurement;16KiB is report size,not a total managed-heap bound. Disk/crash-persistent logging and opt-in startup-before-Window coverage remain open;manual copies are outside app ownership. Existing11e8407 private EXE remains frozen;no deployment overwrite/new native run. Earlier approved Preview Window is no longer present;last known72 frames,terminal count/worker exit unknown,not a600-frame/cleanup PASS.

Actual Preview handover2026-11-03: Owner2026-11-03 approved exact11e8407 Preview and explicitly asked agent to open it. One direct no-argument launch now CONSUMED1/1;existing UI remains running/approved,do not relaunch or create a batch. Renewed14 hashes/manifest,22 trust paths,6 Microsoft runtime signatures,standard token/current23H2 checked;no ACL edit. Actual Computer Use observed auto-Live Ready/both CPU and RAM Measured/20 retained snapshots at15:00:18 UTC(22:00:18 Asia/Saigon),no Start click,Recording disabled. No disk telemetry/logging/new collector/GPU/Admin/OS change. App still owns finite600-read/600s run;Pause/Close allowed on this existing Window. Stop/cleanup/endurance/performance of this run not yet verified. Only launch metadata/evidence of observation retained,not sensor trace. Existing HR12/M03/startup cause Open,G03 HUMAN Pending;no Phase02. Metadata:artifacts/cpu-ram-preview-20261103-01/approved-preview-launch-01.json and owned-preview-ui-01.json.

CPU/RAM Private Preview implementation2026-11-03 - CODE/FIXTURES VERIFIED,not hardware-qualified. Owner explicitly changes product operation: Observe ->Diagnose ->Recommend ->Apply only by consent ->Verify remains the full product;new Live/Recording UX is additive,not a roadmap replacement. No-argument launch selects adjacent parent preview.json inside the existing trusted private deployment root;same14-file hash/ACL/reparse/unelevated checks,static CPU/RAM isolated host,no arbitrary plugin/path picker. Missing/invalid/untrusted deployment opens explicit unavailable/N/A without a collector. Legacy --cpu-ram-lab composition remains separate/compatible.

After Loaded/power protection,verified Preview owns one guarded automatic Live run:existing10s resource preparation,<=600 reads or600s,2s read/10s idle/5s cleanup,350MiB private/CPU aborts and bounded RAM history. No restart/budget reset in the Preview Window. Dedicated Pause Live drains/retains history;Close cancels preparation/reads and waits for owned cleanup. Recording controls are separate,disabled and explicitly say nothing is saved;no disk backend,stdout lab trace or duplicate600-frame diagnostic list. Synthetic observations are rejected before Preview history/display admission. Test-only supplied providers remain in tests. Final verify-12:Release0 warnings/errors,355/355 tests0 skipped,27 packaging regressions,format/locked restore/audit/YAML/TOML/source149/secret/tooling17 boundary checks PASS. No new project/dependency/native pin. Regression exposed a real late-publication race:CancelAsync may defer linked-token callbacks;commit now fences original request token/shutdown. Pause/Close request model Stop BEFORE awaiting guard cancellation,preventing another admitted sample while guard callbacks drain. Existing uncooperative-source test and new compiled Preview tests retain exact no-late/cleanup/recording-independent assertions. No native/UI/hardware launch or normal-use performance acceptance inferred.

Evidence artifacts/cpu-ram-preview-20261103-01:initial analyzer errors corrected without suppression;initial nonshown unavailable-Window async STA fixture reached Closed but runner hung,changed to synchronous STA with bounded DispatcherFrame/confirmed Closed. Other async Close cases explicitly await Closed. Full-08 retained355-case TRX with2 old600-frame fixture10s envelope timeouts;unscaled fake1s/3s delays now use asynchronous zero-due callbacks instead of assuming600 nominal2ms OS timers fit10s. Scaled Window guards keep timing ratios;all600-frame assertions and10s/45s envelopes remain. This made the cancellation races reproducible;full09/10 preserve those failures and full11 an obsolete exact-source-text assertion,now strengthened to assert Close fencing order. Final full12 passes,no tests skipped/dropped. Source rollback only;no actual private disk recording/AppData/admin/OS change. Prepared code11e840700e5f09644a9f8a4ef321f8dd5b94c038 rebuilt from commit(Release0 warnings/errors) at C:/Users/DIABLO/Nexalyt-PrivateLab/CPU-RAM-PrivatePreview-20261103-01/ui/Nexalyt.exe;NO launch.14 file hashes/22 owner-ACL-reparse paths/6 unchanged Microsoft runtime signatures verified,no ACL edit. Manifest SHA256 A8B5E48B23EE366F9AB3E7C33E15F081D47FC1F08BE1FC38DC0F10D265AF977B;full handover hashes in artifacts/cpu-ram-preview-20261103-01/preview-review.json (SHA256 EFB294D0566C1B1E6DE9128E075A3623E72E42977D36D11F0A95C8FE524139BC). Prepared only for a separate exact owner execution decision,no additional automated batch/controller or identical rebuild for docs-only changes. HR12/M03/startup cause/WPF CS2001 remain Open,G03 HUMAN Pending;Phase02 unauthorized.

Consolidated CPU/RAM actual outcome2026-11-03 — PARTIAL EVIDENCE,WHOLE BATCH FAIL/incomplete. Owner explicitly approved exact8f976c27de35685929660041dd50b3eb148b856b/controllerD88DB7FE6D844E6B61192017F60F3609D64F750EA02FC415D10083095E11135A on current23H2;authority now CONSUMED1/1 UI launch,2 actual Start actions,611 frames. Session1 actual Computer Use Start/Stop16 frames/ManualStopVerified=true/history16. Session2 explicit fresh Start after prior confirmed cleanup,595 frames until600s limit/MvpFlowPassed=true/history298=bound rows. Distinct source sessions,one null CPU warmup each,1220 Measured observations/0 Synthetic;both worker kernel exits0/CleanupPending=false/null read diagnostics. Card container titles now observed in real UI. The prior2s first-read fault did not reproduce;cause remains Open.

After session2 report the agent missed the120s next-Start window during context compaction;controller recorded ControllerDeadlineExceeded and terminated ONLY its retained UI Process (kernel exit-1) under the approved contingency. Session3 was never marked/started;normal final Close and post-long restart remain unverified. No collector fault was reported in the two completed sessions. Both completed worker exits were reported before emergency UI termination;no separate post-emergency worker observation. Whole BatchFlowPassed=false is preserved,not excused or promoted to PASS. No replacement/retry or native authority remains.

Long-session resource evidence305 points:effective CPU mean~0.46249%,interval p95~0.93047%/max1.40146%;UI baseline-end to final plus worker last-live cumulative,worker tail excluded. Peak recorded combined private263.848MiB;resident sum367.918MiB/p95 sum356.75MiB can double-count shared pages. UI allocated35,102,598,208 bytes over~610s,GC0/1/2 +2854/+1650/+40;heap6,718,136 ->10,652,520 and handles603 ->602. Allocation is cumulative churn,not retained RAM or proof of a leak. UIA request workload remains uncontrolled;performance acceptance Inconclusive,not a quiet baseline/no-leak/8h/dGPU claim. No thresholds or accessibility changed.

Nine raw files copied without overwrite and SHA256-verified in artifacts/cpu-ram-qualification-20261103-01/executed-batch-01;owner-approval.json/execution-analysis-01.json/ui-observation-01.json/postflight-01.json beside them. Postflight14 hashes/26 paths/6 installed Microsoft signatures unchanged;Computer Use returned0 exact candidate UI Windows. No reference/GPU/recording/AppData/Admin/ACL/Windows change. Code remains frozen8f976c2:retain fresh346/346+27 packaging/23 harness/Release0 warnings-errors evidence;this results-only checkpoint passed doctor/repository149-file manifest+content/secrets/tooling17 boundary regressions/git diff checks,not a new full build. Frozen candidate TRX was re-read:346 total/executed/passed,0 failed/skipped;original archive SHA256 and protected main/audit refs unchanged. HR12/M03/startup/WPF CS2001 Open,G03 HUMAN Pending,Private Beta/Phase01 not accepted. Preparation paragraphs below are historical for this consumed batch.

Consolidated CPU/RAM qualification preparation2026-11-03 — READY FOR OWNER DECISION,NOT RUN. Froze8f976c27de35685929660041dd50b3eb148b856b in a new private qualification-candidate-20261103-01;no production code change in this slice.149-file ZIP0E920325FB4581DF13CCD88F5B6F7048F50464CD078C04C646A5F96BBF819C80 independently compared by bytes;fresh Release0 warnings/errors,346/3460 skipped,27 packaging/config/secrets/format/tooling PASS.14 deployed hashes/6 Microsoft signatures rechecked;preparation24 ACL paths/default held-file preflight26 paths,standard token/current approved23H2/fixed NTFS,no ACL edit. Older candidates/source evidence/main/audit preserved.

Reused3-session controller now validates null failure diagnostics on healthy reports and explicitly marks performance Inconclusive unless UI workload controlled.23 supplied-data/owned-CLI fixtures +syntax/default preflight PASS,no UI/native/reference run/trial directory. ControllerD88DB7FE6D844E6B61192017F60F3609D64F750EA02FC415D10083095E11135A/helper5D736BBA074FEF71A7BE86F85586B13DFF262EC7BD6BCD99413B64B2E2F8F00A. Existing [consolidated packet](../SUPPORTED-ENVIRONMENT-TEST-PLAN.md#consolidated-cpuram-qualification--2026-11-03) combines Stop,long retention and explicit restart under unchanged2s/10s/5s/resource gates;1800 conservative reads/900s outer,first-fault abort,no retry. No fresh reference source/API added.6 measurement-path files canonical SHA256/byte continuity to historical7c56b0c are recorded in artifacts/cpu-ram-qualification-20261103-01/lab-review.json;no new parity claim. Earlier UIA attribution/startup/HR12/M03 and human G03 findings remain unchanged. Preparation does not close long-run/accuracy/performance/Beta/fullPhase01 gates or grant native authority.

Allocation investigation/accessibility delivery2026-11-03 — scoped work COMPLETE,performance gate OPEN. Reused the compiled DashboardHistory profile:3 fresh process pairs/30 supplied frames produce median UI8,312,056 bytes(no peer queries) vs8,939,856(current history peer queries),with1,209,432 directly measured peer-query bytes/3605 visits;selection and0 collection resets retained. These nonshown accelerated cases do not explain the observed real-desktop1.1266GB or qualify hardware performance. Initial whole cached root query dereferenced a detached ItemAutomationPeer in GetNameCore; preserved failing TRXs/source,then corrected the measurement to current history peers,not a product exception suppression. Original30-frame assertions/10s envelope preserved.

Reused DesktopSmoke as an ignored supplied-data diagnostic derivative,not a shipping option/project/CI shown-UI test. It shows explicit SUPPLIED DATA/NO COLLECTOR title,Synthetic source quality,one30-frame real-cadence run/50s guard and normal owned app shutdown;never starts native host/SystemEvents or WindowsSystemReader. WPF/CLR still use native UI/runtime libraries;raw NativeExecuted=false means no native collector,not zero native code. Real rendered compiled Window reproduced UI550,584,496/process1,831,302,456 allocated bytes in29.409s without active harness peer queries. Fixture-only removal of cards gives1,314,406,840 bytes,removal of grid binding691,333,080;not valid product optimizations/permission to remove features. Reparented-content baseline1,732,640,976 vs fixture root-peer-null2,041,201,120 did not remove pressure;never ship that accessibility-disable control. Those comparisons are diagnostic and environment-sensitive,not an isolated no-client baseline. Cross-assembly derived-Window XAML load failed before showing;ignored fixture composition corrected without production change.

Bounded in-process CLR allocation ticks highlight DispatcherOperation/callback/EventHandler/ExecutionContext/timers rather than measurement records;[Microsoft GC allocation events](https://learn.microsoft.com/en-us/dotnet/fundamentals/diagnostics/runtime-garbage-collection-events) are sampled estimates,not exact bytes by type. Own Dispatcher hooks(max16 stacks/6000 characters,no file paths) record1,179,293 Send operations/29.3s;repeated Send samples show ElementUtil.Invoke/ElementProxy.Navigate/GetRuntimeId/ProviderOptions/FragmentRoot. [WPF ElementUtil source](https://github.com/dotnet/wpf/blob/main/src/Microsoft.DotNet.Wpf/src/PresentationCore/MS/internal/Automation/ElementUtil.cs) explains the provider-to-Dispatcher bridge;this is not independent review or exact runtime-source-version certification. UIA provider request pressure is observed;client/producer PID is UNKNOWN and no process is blamed/stopped. This does not prove the sole cause of prior native-lab allocation or1108 first-read failure. No external attach/ETW session,dump,tool install,settings/ACL/security change,GPU/native collector/recording/AppData or retry of exhausted lab authority. Profiler remains fixture-only/bounded;diagnostic CA1859 fixed with concrete return type,not analyzer suppression.

One concrete user-facing defect from actual prior UIA output was corrected: card item containers announced Nexalyt.Desktop.MetricCard. Five XAML lines now bind ContentPresenter AutomationProperties.Name to metric title;all quality/value/source details remain intact and accessibility stays enabled. Existing compiled profile verifies actual container peer names through30 replacements plus current history traversal;typed binding validator resolves this container context as MetricCard. No new abstraction/file/dependency/project/native pin or performance-gain claim. Final normal verify-final-20.log/fresh verified-final-20.trx:Release0 warnings/errors,346/3460 skipped,27 packaging +format/locked restore/audit/YAML/TOML/source/name/secrets/tooling/17 boundary regressions PASS. Source inventory149 and main/audit/original source archive preserved. Evidence artifacts/dashboard-allocation-20261103-01 (raw/failed logs/TRX,harness source,profile-analysis.json). Actual hardware evidence remains frozen0efcc75;new accessibility binding is component-verified,not hardware requalified. Next consolidate remaining functional/accuracy/long-run qualification;declare/control UIA workload before performance acceptance,do not repeat unchanged profiles or disable accessibility merely to pass. HR12/M03/startup/WPF CS2001 Open,G03 HUMAN Pending,no Phase02.

Actual first-read diagnostic lab2026-11-03 — SCOPED FUNCTIONAL PASS,NOT Beta/performance acceptance. Owner explicitly approved exact0efcc75/controller54E89B6; permission CONSUMED1/1 UI launch/actual Start. Renewed26-path/14 held hashes/6 runtime signatures/standard token/current approved23H2 preflight passed. Computer Use observed exact candidate Window Idle0/N/A,clicked Start,observed real CPU/RAM both Measured,clicked Stop at20 frames. Report39 Measured+1 null CPU warmup,0 Synthetic,ManualStopVerified=true,20 history frames/bound rows,worker exit0/CleanupPending=false; subsequent screenshot/UIA Stopped20/history retained/Start disabled. Agent normal Close,held UI kernel exit0,controller Completed1/ValidatedFrames20/BatchFlowPassed=true,no faults,final0 target Windows. No emergency/retry/reference/GPU/recording/AppData/Admin/ACL/Windows change.14 posthashes and trust/runtime checks unchanged. Report MvpFlowPassed=false is the old30-frame automatic predicate,not the accepted5..29 manual Stop test. Null failure diagnostics mean the previous1108 startup failure did NOT reproduce,not that its cause is fixed or reliability established.

Actual own-resource evidence16 points: baseline-end10.0829015s to final30.1898749s gives20.1069734s/UI3937.5CPU-ms+worker last-live203.125ms/20 effective LP ->1.029648997% effective-capacity mean;max sampled interval1.51181947%,no3 intervals>2%. Recorded combined private peak245.828125MiB,UI private233.71484375MiB,UI working309.4609375MiB/resident-sum344.0703125MiB(shared pages may double-count). UI approximate allocation delta1,126,581,176 bytes over~30s,gen0/1/2 deltas92/16/2;heap13,704,360 ->5,674,808 bytes;handles575 ->622. Active UIA snapshots/cold/short duration confound attribution; worker CPU tail/heap/GC are unobserved. Neither declining heap nor process exit proves no leak; no forced GC/performance relaxation. Steady<=1%/resident p95<=200MiB/endurance/dGPU/input-p95/accuracy/compatibility remain unqualified. Safe next work is one focused supplied-data profile of actual Dashboard/history presentation/allocation,using existing harness to isolate app vs UIA cost before any targeted optimization; no new live batch inferred.

Evidence artifacts/first-read-diagnostic-20261103-01: owner-approval.json,executed-single-01 (7 exact raw files+SHA index),ui-observation-01.json,execution-analysis-01.json,postflight-only-01.json. Fresh private345/345+27 packaging/Release0 warnings/errors/19 harness fixtures remain valid for EXACT0efcc75;no production/test/dependency/source-pin changes after freeze in this preparation/execution slice. Latest changes only existing AGENTS/PROJECT_STATUS/plan/lab packet; source/name/secrets/link/diff checks repeated,not another unchanged build/ZIP. Previous1108 FAIL/raw evidence preserved. HR12/M03/startup root cause/WPF CS2001 Open,G03 HUMAN Commercial Release Pending. Scoped20-frame success is not extended-session/restart/Private Beta acceptance or Phase02 permission.

First-read diagnostic deployment preparation2026-11-03 — READY FOR OWNER DECISION, NOT RUN. Froze exact0efcc751361020a26dbd6bf7fc220ac49cae8be8 in a new private diagnostic-candidate-20261103-01; no shipping code/manifest/dependency change in this slice.149-file ZIP03C00E02F63250F5AAFD6D12748E97E7D658EA59ECBE7555AFD67689F4C59471,all entries compared to extracted source. Fresh private verify345/345 tests0 skipped,Release0 warnings/errors,27 packaging/config/secrets/format/tooling PASS. Fixture startup208.4ms is not a native reliability result.14 exact deployed hashes and6 Microsoft runtime signatures rechecked; preparation24 ACL paths/default held-file preflight26 paths,standard token,approved current23H2,fixed NTFS,no ACL edit. All older candidates/source archives preserved.

Reduced the existing reviewed harness to ONE UI/ONE session with the existing legacy30-read/100s profile,not3-session/endurance acceptance. Unchanged2s/10s/5s,10s baseline/115s guard/resource aborts; agent Stop5..29,normal Close,180s outer bound. First fault preserves bounded new stage/cause/read-duration/UI-reason data and aborts; only exact held UI emergency termination is proposed,no retry or worker-exit fabrication. Continuous capture one256KiB report/8KiB stderr; helper unchanged. Controller54E89B6F5F65CCBD5851C631F73B43F2C7873FF3660FE7125741C8269AA711B8/helper5D736BBA074FEF71A7BE86F85586B13DFF262EC7BD6BCD99413B64B2E2F8F00A,syntax/default preflight and19 meaningful reused/narrowed fixtures PASS; no Nexalyt UI/native/reference execution or trial directory. Evidence artifacts/first-read-diagnostic-20261103-01 (review/checksums,fresh TRX/log,19-case harness/default preflight). Existing [single diagnostic packet](../SUPPORTED-ENVIRONMENT-TEST-PLAN.md#first-read-diagnostic-candidate--2026-11-03) is concrete for separate approval; Continue alone does not grant it. No new document/framework/test suite/product feature or Phase02. HR12/M03/startup cause Open/G03 HUMAN Pending. Do not rebuild these frozen artifacts for later docs-only checkpoints or repeat native attempts without a new owner decision.

Approved extended batch execution2026-11-03 — FAIL, authority consumed1/1 UI launch. Computer Use recovered after desktop app launch/editor reload; renewed exact1108ad6/controller-v3 preflight passed (14 hashes,26 paths,6 runtime signatures,standard token,current approved23H2). One exact returned candidate Window observed inactive/N/A; actual Start clicked after session1 marker. After10s resource baseline, first read failed: MonitoringFaulted,0 accepted frames/history/measured values,worker report CleanupPending=false/LastExitCode=-1. Actual native API-call count is unknown;0 accepted frames is not proof of zero native execution. Controller rejected session evidence and ended only its held UI (exit-1) under approved contingency; sessions2-3/manual Stop/long run/restart NOT performed, no retry. Worker cleanup/exit was reported before UI termination; no independent post-emergency worker observation, so keep that contingency limitation.14 posthashes and read-only trust/runtime preflight unchanged. No reference/GPU/recording/AppData/Admin/ACL/Windows change. Eight partial baseline/failure resource points,all worker resources null, cannot establish monitoring/performance/endurance/dGPU. The last report point is ~2s after baseline; consistent with a deadline but not root-cause evidence. Startup cause remains Open. Exact seven raw files+hash index under artifacts/extended-qualification-20261103-01/executed-batch-01; execution-analysis-01.json records actual approval consumption separately from static pending labels in the unchanged historical controller output. Historical611 Start/Stop evidence does not qualify this revision.

Targeted follow-through — verified code/fixtures only: the failure report discarded the specific UI reason and transport stage. Existing provider now retains just one thread-safe tuple of fixed stage/cause,monotonic read duration captured BEFORE cleanup,optional numeric Win32 code; no messages/paths/stderr/growing history. Stages: artifact verification,process start,startup handshake,request exchange,reply validation. Existing lab report includes it and the original allowlisted UI reason before Stop replaces cards. No change to sampling/timeouts/admission/termination/cleanup/publication/default startup/native APIs. Managed lifecycle pin intentionally reviewed/updated to58C0EA600F7F9FC7AFE87368C43E1A27D010D306625F90747455E24140D28B3D; other3 original native/worker/host pins unchanged,ADR0015 records the scope. Existing tampered-deployment/success/hung-child tests strengthened;2 focused cases verify rejected-handshake diagnosis survives cleanup and actual compiled nonshown WPF report retains2s fixture timeout stage/reason,no path or successful samples/restart. Fixture clocks/resources/readiness are supplied,no Window.Show/SystemEvents/native reader. Release0 warnings/errors,345/345 tests0 skipped,27 packaging and formatter/locked restore/audit/YAML/TOML/secrets/source/tooling/17 boundary checks PASS. Evidence fault-diagnostics-verify-01.log and fault-diagnostics-verified-01.trx.149 files/dependencies/project graph unchanged;original source ZIP/main/audit hashes preserved. Changed files: AGENTS/PROJECT_STATUS,existing plan/lab packet/ADR0015,IsolatedObservationProvider/MainWindow,NativeBoundary pin and3 existing test files. No source ZIP requested/generated. Root cause is NOT fixed or backfilled into old evidence. No new native run authorized; a subsequent live diagnostic trial requires an exact reviewed new candidate and separate narrow approval, not automatic repetition or Phase02.

Candidate/harness preparation2026-11-03 (ready for owner's scoped Development Lab decision, NOT run): frozen1108ad60907e2eaf761f6f105256e5bedbe90005 at C:/Users/DIABLO/Nexalyt-PrivateLab/extended-candidate-20261103-02 includes68804bd production unchanged plus one source-portability fix. First688 snapshot failed before build because a Markdown link targeted ignored artifacts; replaced only that link with an inline evidence path, checker unchanged, failed snapshot/log preserved. Fresh corrected private snapshot149 files: Release0 warnings/errors,343/343 tests0 skipped,27 packaging/format/config/secrets/tooling PASS. All149 ZIP entries verified by length/hash;14 deployed hashes rechecked. Source ZIP D48A3884FDB3CBD2BD197D952E33AEFC0648D22A936BC4430D037E827B901809.26-path preflight +6 Microsoft runtime signatures passed, no UI/native/reference/ACL change. New fresh fixture startup219.0ms; original5s cause remains Open, not a native2s reliability PASS.

Prepared bounded controller/C# capture (ignored lab artifacts, not shipping source/framework) passes21 fixtures:7 byte/UTF8/quota/truncated/I/O cases,12 report-validator cases, real owned CLI >1.2MB dual-pipe drainage/exit0 and exact-held blocked CLI termination/confirmed exit. Buffer retains at most3 immutable1MiB report lines + one readiness line/8KiB total stderr; keeps draining after quota, no repeatedly copied large snapshot. In-memory expanded historical-data fixture also calls the frozen production SerializeReport with600 copies of its largest recorded frame,330 points and maximum-width added GC integers:930108 bytes <=1048448,118340 spare. This is a representative payload-size check, NOT600 new hardware samples/exhaustive schema proof/endurance/GC qualification. Raw result only records size/FixtureOnly/NativeExecuted=false, not a fake hardware session.

Existing [current packet](../SUPPORTED-ENVIRONMENT-TEST-PLAN.md#extended-cpuram-candidate--2026-11-03) contains exact14 hashes/controller identity, one proposed3-session batch (hard<=1800 reads,900s total; valid-flow target<=658 frames), fixed resource assessment and a NEW narrow exact-held-UI emergency termination contingency needing separate owner approval. Default controller preflight was the only native-candidate mode executed; CLI fixtures launch no Nexalyt. Startup disposition retains a fail-closed reliability risk: existing actual uncooperative-child timeout/cleanup + no-retry/N/A tests pass, unchanged4 native pins, abort first fault/no replacement; not a root-cause fix or Beta clearance. Evidence artifacts/extended-qualification-20261103-01 (private logs/TRX, lab-review-v3.json, preflight-only-final-11.log, harness-fixture-final-10.log, report-capacity-fixture.json). No production/test/dependency/config/native-pin change in this slice; current docs/status/AGENTS record readiness without rebuilding frozen binaries. HR12/M03 Open/G03 HUMAN Commercial Release Pending. Next only after explicit approval: run that exact batch via Computer Use and assess actual evidence; no automatic retries/Phase02.

Bounded-session delivery2026-11-03 (owner-approved code/fixtures; no native run): private manifest ExtendedSessions=true now selects600 accepted frames OR600s sampling,10s baseline/615s guard,330 resource points/600 CPU-RAM summaries/1MiB framed report. Default inactive and absent/false profile remain legacy30/100/115/60/256KiB.2s reads/10s idle/5s cleanup and350MiB/>2%-for3-interval aborts unchanged. Explicit Start again creates a fresh dormant provider only after old disposal/worker exit/pipe/artifact cleanup; static App callback, no framework/plugin. Prior-source identity is fenced, history/replay/warmup reset at Start, stopped history stays until then. Power/fault/resource/unconfirmed cleanup/Close cannot restart. Cancelled baseline retires its unused provider, drains the owned guard before a new Start. History remains<=300/5min/8MiB, stable UI projections retained.

Resource reports now include UI heap/approximate allocated bytes/gen0–2 counts and nullable UI scheduling-delay diagnostics without forced GC; worker heap/GC and actual p95/endurance remain unmeasured. JSON serialization runs off Dispatcher in a fixed byte buffer and rejects overflow before output, with quota space reserved for framing. Guard/report/source arrays are per-session and replaced, no accumulating completed-session list.47 focused cases and full343/343 passed0 skipped; Release0 warnings/errors, formatter/locked restore/audit/config/secrets/17 boundary/27 packaging checks PASS (extended-verify-14 and final follow-up). Includes actual test-only child exit/restart and nonshown compiled WPF controls; no shown UI/native run. extended-focused-09 failed a10s fixture envelope while redundantly running600 frames twice; revised to retain a full600 boundary followed by5 fresh-session frames, unchanged timeout/retention/restart assertions. extended-build-07 namespace/CA1068 and11 type-pattern errors were corrected, no suppression or deadline change; failed artifacts retained. This is code/fixture evidence, NOT a real10min/CPU/RAM/heap/GC/leak/dGPU measurement. Original cold fixture timeout and WPF CS2001 causes remain Open. Next: freeze this resulting candidate and bounded continuous-drain harness, disposition specific startup evidence, then a single separate exact-candidate native approval; no further implementation approval loop for this already-approved scope.

Final evidence: extended-verify-final-15.log/extended-verified-final-15.trx,343/343/0 skipped, normal Release0 warnings/errors,27 packaging PASS. Compiled two-session report assertions require samples1..5, two values per sample and a fresh GUID throughout each report; preparation cannot leak a preceding session's stopped counter/data. Native renewal conservatively needs confirmed exit0 (or a retired never-started provider with no resources); nonzero/unconfirmed exits retain the restart block. R06 maps to bounds/cancel/late-result/worker/renewal/report regressions; R07 source/accuracy qualification remains hardware-pending. Changed files: src/Nexalyt.Desktop/{App.xaml.cs,DevelopmentLab.cs,MainViewModel.cs,MainWindow.xaml.cs}, tests/Nexalyt.Tests/MonitoringSessionTests.cs, AGENTS.md, PROJECT_STATUS.md, this plan, docs/SUPPORTED-ENVIRONMENT-TEST-PLAN.md and ADR0012. All149 source paths/4 native pins/dependencies/architecture/roadmap retained; original archive checksum unchanged.

Qualification preparation2026-11-03 (Verified preparation; native NOT READY): frozen optimized production644aac1 staged once at C:/Users/DIABLO/Nexalyt-PrivateLab/optimized-candidate-20261103-01,149 source files/archive SHA2562AC9CDB000731BF46FB9F67C23508BAADF85573573A3C2E1444ED9BE21D9F7C3,14 reviewed binaries,24 ACL paths/6 Microsoft runtime signatures. No shortcut/UI/native/reference/recording/ACL change. Initial private Release0 warnings/errors but suite324/325: one5s CollectorReadTimedOut in CompleteDeploymentHandshakeRoundtripLocksArtifactsUntilConfirmedStop; failed log/TRX preserved. Focused26/26 and one diagnostic full325/325 then passed;27 packaging checks and exact149 source length/hash comparison passed. Candidate-review.json explicitly retains initial failure and NOT READY status; neither rerun establishes cause or qualifies production's2s budget. No overlapping test appears in the initial failed interval, but process scheduling/filter/runtime cause is unknown; do not blame antivirus/SDK or raise deadlines speculatively.

Only code change: add bounded timing/failure diagnostics to that EXISTING25-read fixture test (completed reads, current-attempt duration including cleanup, first/max completed duration, retired/cleanup/nullable exit). Assertions/5s deadline unchanged; no new test, production edit or source-pin update. Repository doctor/full verify after this change: Release0 warnings/errors,325/325 passed0 skipped,27 packaging checks/format/config/secrets/tooling PASS; first/max read476.9ms in this supplied-data run, not a native startup guarantee. Evidence artifacts/optimized-qualification-20261103-01, including original private-failed-01.trx, focused-startup-02.trx, full-diagnostic-03.trx, repository-verified-04.trx and logs. Frozen644 candidate does not include later test/status edits; raw snapshot/build outputs remain immutable. Earlier WPF CS2001 cause also remains Open; today's fresh private/default repository builds passed without workaround, not a root-cause fix.

The [consolidated packet](../SUPPORTED-ENVIRONMENT-TEST-PLAN.md#optimized-cpuram-qualification-packet--2026-11-03) replaces pending short-trial proposals. Owner subsequently approved the opt-in10min/600-frame + fresh-session restart CODE/FIXTURE scope, now implemented above. Future maximum3-session/658-frame native lab is NOT approved/executed; no another unchanged short trial. Product scope/architecture/all9 modules/Phase00–06 remain intact. HR12/M03 Open, G03 HUMAN Pending, performance/endurance/compatibility/Beta not accepted.

Current Dashboard efficiency slice (Verified component/code; real optimized-runtime qualification pending): the same compiled nonshown Window/30 supplied frames/accelerated timers was measured in3 fresh test processes before and3 after. Before UI allocation median100,970,824 bytes, after8,265,024 bytes (-91.8144%); diagnostic elapsed median1171.28 ->402.13ms, NOT actual source cadence/CPU/UI-p95 proof. History collection resets30 ->0; card resets32 ->0; selection was retained BOTH before/after (no invented selection-loss defect). Actual rows are generated/measured/arranged, no Window.Show/SystemEvents/native reader. Process-wide allocated-byte counters are also preserved. Cumulative managed allocations are NOT retained heap/RSS/private bytes or a memory-leak result. Evidence artifacts/dashboard-efficiency-20261102-01/profile-comparison.json and profile-before-02/03/04, profile-after-06/08/09 TRXs; the initial baseline was diagnostic-only before adding zero-reset regression assertions.

Implementation: MainViewModel keeps one read-only observable UI projection per cards/history, replaces immutable cards by index, trims evicted history prefixes before appending new immutable observations. Same300-frame/8MiB accounting/5-minute source-age ring, queue0/worker ownership/cancel/power/30-sample lab bounds; no backend/native source/pin/dependency/project/manifest change. UI views are live/UI-affine, module snapshots remain immutable; existing ADR0012 clarifies that ownership. History cells show up to2 decimals and UTC seconds/milliseconds, preserve null as N/A and zero as0, with raw value/full UTC in collapsed Advanced Details. Test R04 exercises actual production column bindings with67.123456789 ->67.12 while raw stays exact, UTC-offset normalization/milliseconds/null/zero. R06/retention regression checks stable readonly binding/selection,301 accepted frames with1 prefix removal/301 adds/0 resets and no transient >300 items. Existing lifecycle/fault/source/expiry/metric-switch/byte rejection tests retained. No test threshold on nondeterministic allocation/time figures.

Final normal verify-final-11: Release0 warnings/errors,325/325 tests0 failed/skipped (324 retained +1 combined profile/behavior regression),42 focused passed, formatter/locked restore/audit/YAML/TOML/source/name/secrets/scripts/17 boundary and27 packaging regressions PASS;149 source files unchanged in inventory. No full delivery ZIP/private deployment/shown UI/new native or hardware measurement. build-before-01 again failed CS2001 missing WPF generated files; fresh serial build-before-02 succeeded before any profiling, then normal builds/full verification passed. Root cause remains Open, no SDK/config/clean/delete/suppression workaround committed. build-after-05 CA1859 fixed by narrowing private card-array helpers, not disabling analyzer. verify-10 failed one old exact-XAML-binding assertion after formatting changed; updated to stronger per-column checks preserving N/A/virtualization, final11 passes; all failed logs/TRX retained. Source-only rollback; no architecture/product scope/Windows/recording/Phase02 change. Existing611a62f real lab remains frozen; current actual CPU/RAM/heap/GC/endurance/dGPU/DPI/compatibility and human G03 still unqualified/Open/Pending. Next is one consolidated qualification packet/candidate review, not another unchanged profiling/short-native loop; production sample/time caps remain unchanged until separately approved.

Latest real manual lab2026-11-02 (scoped functional PASS; owner Beta acceptance pending): owner approved ONE611a62f session, now consumed1/1. Exactly one private UI launch after renewed standard-token/14 held hashes/manifest/6 runtime hashes+signatures/24 path ACL checks; no ACL repair, reference or retry. Computer Use targeted the exact returned candidate Window before Start. Actual Start displayed cancellable resource-baseline guidance, then live CPU/RAM; agent clicked actual Stop at20 frames. Report ManualStopVerified=true,39 Measured+1 null CPU warmup,0 Synthetic,20 retained frames/bound rows, worker exit0/CleanupPending false. Stable subsequent UIA/screenshot confirmed Stopped20/Start+Stop disabled, RAM history selection works, Window/history persist; normal maximize inspected layout, then agent explicitly closed via UI. Deferred Close completed, actual held UI kernel exit0, final Computer Use inventory0 target Windows. MvpFlowPassed=false is the fixed30-frame auto-run predicate, intentionally not met by approved early Stop20; do not relabel it. This finally supplies actual visible/button-Stop/Close evidence without requiring owner attention. Earlier7c session2 cause remains unknown; no retrospective causal claim.

Own resources from16 guard points,20 effective logical processors:10s pre-read baseline ~0.10886% capacity-normalized; following20.096s measured window ~1.27124% (UI5015.625 CPU-ms+worker last-live93.75ms). One interval peaked2.68081%, never3 consecutive >2%; peak combined private265.66016MiB <350 guard, summed resident367.04688MiB may double-count shared pages, UI resident peak331.78516MiB. These include active UIA/screenshots/cold activity, omit unobserved worker/cleanup tails and are NOT steady/endurance/heap/GC/leak or p95 UI latency measurements. REQUIREMENTS' proposed <=1%/steady<=200MiB targets are NOT established (observed short mean/UI resident exceed those numbers); ROADMAP's ~350MiB overall RAM target also NOT established. Do not conflate private-byte guard PASS with working-set budget acceptance. No fresh independent source comparison, passive dGPU evidence, real power/supported-client/long-run proof. Keep HR12/M03 Open/G03 HUMAN Pending; not Private Beta/Phase01 Done/Phase02.

Evidence artifacts/manual-guard-20261102-01/single-approved: preserved preflight/claim/owned-UI/raw stdout/empty stderr/controller result/analysis/postflight, plus own UI excerpt and Close evidence beside it. Raw diagnostics30440 bytes/no overflow; controller SHA2567087E8A955A68204F2EFEE7382FDD815C513D8F77F2C0D946197E3711E224183; no reference/native restart or unrelated process discovery/termination. All14 artifact hashes unchanged after trial; original private611 source/deployment remains frozen. No production code changed this turn, so retained exact324/324+27 packaging/fresh private Release evidence; results-only source/tooling/diff checks suffice. Scope/risks remain in existing lab packet. Newly observed finite UI polish: history numeric cells show excessive decimal precision and Source UTC cells hide seconds while row UIA has full source time; fix presentation with original values retained later. Next safe work is bounded supplied-data profiling of Dashboard/history to locate allocation/render costs, then simple observed formatting fixes, not speculative architecture or a new native run.

Previous manual-guard code delivery (fixture evidence below; latest real lab result above): manual Start now enters the SAME development-trial guard as automated mode. Idle manual Window has no resource sampler/collector. Explicit Start arms one owned task/CTS, disables duplicate Start and takes a cancellable10s baseline (five2s intervals) BEFORE source admission. Stop remains enabled during preparation; Stop/Close cancel and drain the guard and existing monitoring task. Power/Loaded readiness precedes admission. Successful readiness invokes the actual compiled Start handler; manual Stop/30-frame completion retain Window/history, automated mode alone closes. No automatic replacement/retry or new live authority.

One concrete nested resource-budget calculator replaces duplicated inline arithmetic; no new file/interface/service/dependency. Desktop grants test-only internal visibility for supplied resource/visibility/clock seams; production constructor always uses its own Process off Dispatcher, actual Window visibility and System time. CPU guard remains >2% effective capacity for3 consecutive intervals, private UI+last-live worker bytes >350MiB; reject invalid/reset counters/clock and protect sum overflow. At most60 resource points/30 observation frames;115s guard deadline is checked during baseline as well as monitoring, existing100s sampling/2s read/10s idle/5s cleanup unchanged. Cancel losing interval timers; unsubscribe observer/dispose CTS on completion. Report keeps old flat resource fields, nullable missing worker/exit, fixed reasons and last-live CPU coverage caveat. Resource failures are visible on Dashboard and cannot be erased by the in-flight read's cancellation reason or a subsequent Stop. ManualStopVerified requires actual Stop after5..29 frames, both measured metrics/retained rows and native cleanup/exit0; a plain fixture cannot self-certify it.

Evidence artifacts/manual-guard-20261102-01: final normal verify-final-08.log/TRX Release0 warnings/errors,324/324 tests0 failed/skipped (308 retained +16 guard cases), full formatter/locked restore/audit/YAML/TOML/source/secrets/scripts and27 packaging PASS. Guard tests cover exact CPU threshold/reset/worker contribution, private bound/overflow, invalid/absent samples, point cap, compiled Start/5-frame Stop/30-frame completion, pending resource-read Stop/Close, uncooperative source abort/late-result rejection including simultaneous operator Stop, and pre-admission read/memory/deadline failure. Final review also moved report output off Dispatcher and catches a disconnected/closed diagnostic sink without retry or an async-void UI crash; a fault-injected writer verifies one attempt and preservation of the original guard cause. Windows are NOT shown; visibility/resource/measurement/accelerated time are supplied test fixtures, no SystemEvents registration or native reader. Initial build-01 CA1001 corrected by letting the async task own/dispose its CTS; no suppression. focused-03 aborted on unpumped WPF Dispatcher, NOT PASS; harness now pumps it. focused-04 found fixture interval scaling/Close completion gaps plus a real overwritten guard-cause bug; fixed, focused-05 passed27, verify-06 passed322, verify-07 adds pre-read deadline coverage/passes323; final-08 also verifies disconnected report output/passes324. Preserve all failed evidence. No build CS2001 observed this turn; earlier root cause remains unproven.149 source files/native pins unchanged; no AppData/ACL/Windows/GPU/reference run. Heap/GC/endurance/dGPU/real interaction and HR12/M03/human G03 remain unqualified/Open/Pending. Rollback source-only; no Phase02.

Prepared exact code611a62fd50aed3134511e5712892d259ba9aa120 at C:/Users/DIABLO/Nexalyt-PrivateLab/manual-guard-candidate-20261102-01, separate from all earlier candidates. Fresh private149-file archive/locked restore/full verify also passed324/324+27 packaging, Release0 warnings/errors. Source ZIP SHA256F202AB75104968E09EA630F32D2BA73344A973994E1CEBCF906DAD100CF66E72; UI7/host7 hashes match outputs/version metadata.25 owner/ACL paths and6 Microsoft runtime signatures verified, no ACL edit. AutomatedTrial=false/manual guard enabled; local shortcut prepared ONLY, no UI/native/reference launch. Existing supported-environment packet now proposes ONE new manual session with agent-operated Stop, conditional on visible/targetable owned Window and fresh trust preflight. This is not a new run authorization or Private Beta acceptance. Evidence candidate-review.json/private-verify.log/private-verified-tests.trx/environment-preparation.json in artifacts/manual-guard-20261102-01.

Current readiness delivery (Verified automated; real setup still unqualified): Start now waits for successful power-notification registration for isolated monitoring, refuses an already-retired transport and explains preparation rather than falsely saying monitoring is active. Window confirms readiness only after subscription succeeds. Expected retirement races are handled both between handler check/model Start and between Start/first-read admission; cleanup remains terminal/no replacement. Monitor publishes its owned task before initial callbacks and puts notifications inside cleanup try/finally, so immediate Close and a throwing notification cannot strand the session/CTS. No new interface/service/native API/source-pin change. This is an independently identified bug, NOT a proven cause of legacy session2.

Five focused regressions cover waiting/confirmation/no revival after retirement; simulated power and plain retirement at first-read admission; immediate Close before provider call; initial notification failure followed by successful cleanup. Existing compiled nonshown WPF controls still pass. Tests never subscribe to SystemEvents, Show a Window or instantiate a native reader; no added app dependency/abstraction. Focused-fresh17/17 passed with TRX explicitly confirming new method names. Full normal verify Release0 warnings/errors,308/308 tests0 failed/skipped, formatter/locked restore/audit/YAML/TOML/source/secrets and27 packaging PASS. Evidence artifacts/mvp1-readiness-20261102-01. Initial build again failed CS2001 for generated WPF sources; an accidentally subsequent no-build12-case run used stale binaries and is INVALID evidence. Fresh serial build succeeded, then normal full verify succeeded; concurrency/root cause is NOT established and no permanent build/SDK workaround applied. Preserve logs; do not claim reliable-first-build issue resolved.

Candidate preparation completed from code65f58fb3222fbb3b9fcc555de5f569b562174b60 at C:/Users/DIABLO/Nexalyt-PrivateLab/readiness-candidate-20261102-01. Git archive matches149 reviewed file entries; extracted source bytes independently match archive. Source ZIP SHA256847F038696474E9141E3261BCF4009BED08C75A25DDE96F7A18F8803A98F33FD. Fresh private locked restore/build/full verify passed308/308+27 packaging,0 warnings/errors, without the earlier generated-source failure; this single success does not establish that failure's root cause/resolution. Deployment contains only UI7/host7 files, exact commit version metadata/runtime10.0.14/RollForward Disable; hashes match build outputs.25 ancestor/file ACL paths and6 installed Microsoft runtime signatures checked, unelevated local fixed NTFS, no ACL edit; harmless read-only sandbox ACE retained. Original candidate/window untouched. candidate-review.json/private-verify.log/private-verified-tests.trx in artifacts/mvp1-readiness-20261102-01.

Manual lab-local shortcut and AutomatedTrial=false manifest are inert/prepared ONLY: explicit Start, retained window/history after Stop, no automatic launch.30-frame/100s session/2s read/10s idle/5s cleanup remain; manual mode does NOT run the automated-trial own-resource sampler/guards, so any new approval must include its measurement/abort procedure. No new collector/reference/UI run or performance result. A one-off preparation script initially combined filenames into one string and failed before copying any deployment file; corrected the expression, preserved source/logs and resumed after checking completed private verify/source integrity, without deleting/overwriting old data or repeating the tests. New exact candidate/manual packet is in the existing supported-environment plan.2/2 prior trials remain consumed. Human/live setup, original session2 cause, foreground Start/Stop, longer resource/stability and compatibility acceptance stay pending. Rollback source-only; no Phase02.

Current safe delivery (Verified automated, not hardware/human acceptance): history UIA names now use inbox DataGrid.RowStyle/MultiBinding to announce source time/value/quality/N/A instead of raw record metadata. Existing row-peer test exercises the actual production XAML with both0/Synthetic and null/Unavailable; provider/session internals stay in Advanced Details. Initial lab cards now prompt Start Monitoring; default inactive Refresh behavior preserved. Typed binding validation now covers element-form bindings as well as markup extensions. No new app abstraction/dependency/file/project/native API.

Two nonshown STA integration cases instantiate the compiled MainWindow, invoke its actual Start/Stop routed button handlers, check enabled states, bind30 retained history rows on bounded completion or cancel an active supplied read, then execute deferred Close and confirm history cleared. No Window.Show, OS input/power subscription/native reader or synthetic app composition. This closes a concrete control-wiring gap while human/live/DPI/endurance gates stay open/deferred. WPF's [item-peer source](https://github.com/dotnet/wpf/blob/main/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Automation/Peers/ItemAutomationPeer.cs) explains the fallback to record ToString; original bindings use framework APIs only, no upstream implementation copied.

Evidence artifacts/mvp1-ui-fixtures-20261102-01: initial build found misplaced test using directives, corrected without suppression (build/build-02.log). Focused24/24 passed; normal full verify Release0 warnings/errors,303/303 tests0 skipped/failed, formatter/locked restore/audit/YAML/TOML/script/source/secrets checks and27 packaging PASS. Source149 unchanged. No new resource/heap/hardware measurement, no interaction with owner's existing private7c56b0c window/binaries. Rollback source-only. No native/reference trial/ACL/OS edit/Phase02;2/2 permission remains consumed. Human final acceptance is deferred, not self-signed. Remaining CPU/RAM acceptance groups: real interactive readiness/Start/Stop; longer-session resource/stability/graphics-wake; declared compatibility/Beta packaging/owner acceptance. Do not add speculative optimization or expand current version scope while those remain.

2026-11-02 approved CPU/RAM batch follow-through (Partial; planned acceptance NOT achieved):2/2 sessions consumed, no additional live/reference authority. Session1 code7c56b0c produced30 real frames/30 history rows/59 Measured+CPU warmup, actual worker/UI/reference exit0. Limited reference agreement passes predeclared screen: CPU mean difference0.03653 percentage points/27s common; RAM28 eligible pairs/max difference0.20439 points/max skew0.484s. Own short-run idle0.0156%/monitor0.2364%, private253.44MiB/resident-sum352.22MiB; no overall350MiB/foreground/dGPU/endurance claim. Session2 exited UI/reference0 with LabStoppedOnFault/CleanupPending false but legacy report lacks samples/worker exit/resources; comparison and runtime cause remain unknown. No Stop button/human live UI proof. Existing native/source/import pins unchanged.

Resolved concrete development blocker: failures previously discarded all partial diagnostics. Existing RunDevelopmentTrialAsync now emits fixed phase/failure codes, before-start visibility/button/state, explicit start-request flag, nullable worker exit and original bounded observations/resources on both success and failure, without exception/path strings. One local report writer replaces duplicate paths, no new abstraction/dependency/file/API or activation. Release0 warnings/errors,301/301 tests, formatter/locked restore/audit/YAML/TOML/source/secrets checks and27 packaging PASS (diagnostic-fix-verify.log/TRX). Do not apply7c56b0c hardware results to this newer code. No rerun solely for diagnostics.

Actual UX finding: owner may be doing other tasks, so timed automatic window/close is unsuitable for review. Computer Use found no live lab target; after batch, default inactive/no-args app is targetable with real UIA bindings (N/A, Start/Stop disabled), left open. Activation blocked by user-input guard; no forced focus or claimed rendering PASS. UIA history row names also expose domain-record ToString metadata; retain as a concrete normal UX/accessibility follow-up, not a new architecture project. Prepared inert manual interactive-preview (.lnk +same14 binaries/manual manifest), no auto collection or post-Stop close, not launched/new live scope pending. Root read-only ACE false-positive was corrected ONLY in transient launcher: preserve Read/Execute, deny any untrusted writer/owner, snapshot/monitor initial ACL; no new ACL delta. Evidence/version caveats and next manual lab basis in existing supported-environment plan. HR12/M03 Open; G03 human Pending; no Beta/Phase01 Done/Phase02.

Current version: CPU/RAM Monitor — Private Beta consideration (In progress, NOT Beta-ready). Product Owner freezes goals/accepts outcomes/approves new risks; Codex is Engineering Lead and primary implementer. Preserve all9 modules/Phase00–06/WPF-MVVM/Modern Dark/compatibility/safety. No new architecture/dependency or further native authority. Keep tested7c56b0c/ff74491 results distinct from later fixture-only diagnostics. Rollback is source-only. Do not stop for approval after individual safe code changes.

| Mốc A / existing CPU-RAM Preview criterion | Status and evidence |
| --- | --- |
| Open ->automatic real CPU/RAM Live,quality/provenance/errors-N/A | Scoped functional PASS:1896bbe actual auto-Live/7 Measured numeric cards after CPU warmup,Ready at startup/midpoint. No synthetic in production;error/timeout code fixtures retained. One success is not general startup reliability |
| Live separate from Recording;bounded history | PASS within current Preview:Recording unavailable/disabled,Live independent,RAM<=300 frames/5min/8MiB,actual limit retained297 snapshots. Disk recording remains HR12 blocked,not silently omitted or claimed saved |
| Pause/Stop/Close,timeout/cancel/owned cleanup | Real historical Pause evidence retained;latest auto-limit ->worker exit0/cleanupFalse ->normal held UI kernel exit0.442-case suite includes timeout/cancel/parent-loss/power-signal fixtures. Legacy explicit post-long-session restart is still unverified;Preview never restarts automatically. Actual sleep/wake,all cold starts and8h endurance remain unqualified |
| CPU/RAM accuracy/source comparison | PARTIAL:golden/calculation/envelope tests and historical limited aligned reference screen exist;not fresh current-candidate parity/all hardware acceptance |
| Resource budget/responsive UI | INCONCLUSIVE/NOT accepted:actual26.56GB cumulative allocation unexplained and sampled resident>200MiB target. Targeted fixture4 conditions did not reproduce GB churn;short input probes p95<1ms do not establish full real UI p95/no-leak/endurance/dGPU wake |
| Trusted deployment/tested Windows scope | Scoped lab trust PASS:14 hashes/23 paths/6 signatures postflight;activation preserved/disarmed,authority USED1/1.23H2 remains out-of-servicing,M03 Medium/Open;no all-Windows compatibility claim |
| Product acceptance/closure | Owner acceptance Pending;Mốc A functional delivery has evidence but NOT100% acceptance/Private Beta. G03 Commercial HUMAN separate/Pending. Do not waive these criteria to start independent Mốc B work |

Finite remaining Mốc A acceptance:legacy explicit post-long-session restart,normal-use resources/UIA attribution and budget,declared current-build parity/compatibility,owner product acceptance;real power/dGPU/endurance evidence as required by delivery level. No unchanged profiling/native loop;the targeted allocation pass ends here with Inconclusive. Latest runtime authority is consumed. Continue Mốc B safe code/fixtures after the applicable new native-boundary approval,while preserving A blockers and all Phase01 scope.

Full Phase01 is larger than this CPU/RAM version: roadmap MVP-2 GPU/SSD/temperature/power sources still need reviewed implementation/activation;MVP-3 lightweight Modern Dark foundation remains later work;MVP-4 parity/performance/endurance/power/DPI/Windows coverage remains partial.01E2 recording stays blocked by HR12 off this version's critical path. These requirements are retained,not removed to declare Phase01 Done. No Phase02 or unsupported completion date.

2026-11-02 session implementation (Verified fixtures; NOT hardware acceptance): monitoring exposes one Stop path; disabled Cancel Refresh cannot compete, and programmatic CancelRefresh also stops the whole monitoring session. ClearHistory rejects between samples as well as during reads. Guidance distinguishes active, stopping, failed, limit-complete and inspectable retained history. Tests exercise both Stop/Cancel entry points during a held delay and both Stop/Close during a supplied source ignoring cancellation; they release the gate in finally, assert no early completion/late publication/restart, preserve history on Stop and clear on Close. No new file/dependency/native pin/import, speculative performance rewrite or architecture change.

Observed verification: initial default build failed CS2001 for3 missing WPF generated sources; retained build.log. A targeted Desktop diagnostic build then passed, followed by normal full verify: Release0 warnings/errors,301/301 tests with0 skipped/failed, formatter, locked restore/audit, YAML/TOML/script/source/name/secrets checks and27 packaging regressions. Root cause of transient generated-file failure is NOT established; no clean/delete/SDK/config/analyzer workaround applied. Logs: artifacts/mvp1-session-follow-through-20261102-01/{build.log,desktop-diagnostic.log,format.log,verify.log}. Source inventory149 unchanged. No UI/native trial or new runtime resource measurement in this run.

Private candidate follow-through: source7c56b0c, fresh private verify again301/301 +27 packaging/Release0 warnings/errors, exact149 source files (ZIP also contains20 directory entries). Separate UI7/collector7 inventories, hashes/runtime pins/signatures and proposed reference-script hash in candidate-review.json. Runtimeconfig preflight handles UI frameworks array and host singular framework. Native/UI/reference not run. Two lab-root Modify ACEs were rejected, narrowly removed after owner approval/SDDL backup, then observed reintroduced after sandboxed shell operations; preserve deny-by-default and use approved exact just-in-time ACL check/restoration before any future authorized execution, not configuration bypass or repeated new-root churn. Current candidate is conditional on that preflight, not broadly trusted. Existing [lab packet](../SUPPORTED-ENVIRONMENT-TEST-PLAN.md#01c8-single-conditional-cpuram-native-lab-packet) contains one proposed2-session Stop/accuracy/resource batch and source-backed reference scope; approval pending. Beta review still lacks its real comparison/button-Stop/longer-session/compatibility evidence. No new metric/module or release claim.

01C7 active plan (2026-11-02, automated managed slice verified, native/OS/human gates pending): worker-side EOF/parent-loss + independent deadline, fail-closed power-event retirement/session fence and process/simulated power tests delivered below. Owner prioritizes these before a safe native host; no native collector/OS transition/Phase02 execution. Reuse ADR0015/fixture/suites, no new package/framework. Native-host startup/deployment/security and actual power/lab qualification remain. Preserve f75bf34; safe feature checkpoint only after verification.

01C6 active plan (2026-11-02): owner approved owned unprivileged process containment + fake-worker integration tests, and SDK10.0.403 pin already installed. Deliver bounded private IPC, owned timeout/cancel/stop/confirmed cleanup, no replacement/late publication, retired-session guidance and minimal CPU/RAM/GPU lab packet (ADR0015). Default app remains inactive; native-host wiring, parent-death/suspend/native/lab qualification still pending. Human review required before live activation; no Phase02. Results below distinguish real fake-child process evidence from hardware evidence.

01C5 active plan (Verified automated/basic inactive UI slice; human/full gates pending): owner sets premium lightweight Modern Dark Dashboard as FINAL direction, not today's redesign. Delivered metadata disclosure/friendly status/small existing App resource dictionary using inbox WPF. Quality/fault/history-loss warnings remain visible and full provenance stays in Advanced Details.237/237 tests/full verify/shown inactive bindings pass below; safe checkpoint only, no heavy package/controller/native/persistence/HR12 loop/Phase02. Existing monitoring lab/containment gates remain.

01C4 active plan (Verified automated/basic shown-UI slice; human/full gates pending): implementation,235-case regression/full verify and actual shown inactive App smoke complete. Owner permits startup/shutdown/basic UI/resources after source/asInvoker/no-I/O review. Concrete drain cleanup and DPI/focus/Tab fixes only, no native/persistence gate waiver. Computer Use pipe unavailable after retry/reset; app-owned renders are not desktop screenshots or real monitor-DPI/endurance evidence. Preserve artifacts/checkpoint, no new architecture/design or HR12 loop.

Active01C3 plan (2026-10-22, Verified automated slice; human review pending): actionable refresh/error/retry guidance and bounded quality counts derived from existing state/cards, no second state store, polling or auto retry. Real WPF-panel fault/cancel/drain/recovery/stale tests passed using supplied providers, alongside full verify below. Existing tests/ADR0012 reused; no new framework/dependency/document or persistence. Feature-branch checkpoint only, no merge/push; full Window/accessibility/native/lab/heap/endurance remain Open. Rollback is source-only.

Current authority2026-10-22: one focused HR12 review, then independent Phase01 Product Delivery; do not let blocked01E2 halt all01. Milestone01C2 connects bounded volatile RAM history to Dashboard (metric selection/source-quality rows/clear), tests the supplied Windows-reader pipeline without native calls, and creates a safe feature-branch checkpoint after verify. No dependency, AppData, native/collector/OS activation or Phase02; no merge/push. Earlier authority/delivery sections are historical, not current stop-all instructions.

| Slice | Deliverable | Gate / current boundary |
| --- | --- | --- |
| 01A | Pure CPU utilization, physical RAM usage and battery remaining calculations; inactive monitor shell; demo code moved to test-only assembly | R04/R07: implemented; automated verification below; human review pending, no OS collector calls |
| 01B | Versioned observations/capabilities and CPU/RAM/battery pull adapter implemented; four compile-only Windows imports | Fake/reflection checks pass below; operation-count/admission bounded, not native hard timeout. Independent API/security review, worker lifecycle and lab evidence pending before activation |
| 01C | Typed inactive dashboard, owned one-shot worker/cancel/drain, provenance and display-stale handling implemented | Managed MVVM/fault/context and source checks below; actual UI/accessibility/endurance/native parity and hard timeout containment remain OPEN |
| 01D | Optional CPU/GPU/VRAM/SSD temperature/clock/power capabilities | Exact upstream artifact/version/license/native/driver review; no automatic installs or security bypass |
| 01E |01E1 standalone bounded RAM history implemented/tests below; persistent recording still Proposed, compatibility pending | RAM owner review/endurance pending;01E2 needs separate approval, storage/privacy/migration tests, supported-client M03 and per-adapter/owner acceptance |

## 01A implementation and independent fixtures

No new dependency or project. Domain calculates supplied counters only; it does not label a result Measured/Synthetic or claim its source has been verified.01B below implements the supplied-reader adapter; no live collector or scheduler is active. Pairing must stay in one session/device/scope and segment at gaps/resume.

- CPU: kernel includes idle; total delta=kernel+user, busy=total-idle. Golden delta70/200/100 gives busy230 of total300. Reject reset, impossible idle/kernel relationship and ambiguous processor group scope; zero counter progress is Unavailable, real idle is0%. Subtract unsigned counters before decimal calculation to preserve small deltas/avoid sum overflow.
- RAM: physical used percentage from total/available bytes; reject zero total/available>total before unsigned subtraction. Do not call this commit charge or a leak finding.
- Battery: flags255 means unknown,128 means no battery; percentage255 is unknown,0 is a real value,101-254 invalid. Reserved flag bits are rejected; no health/lifetime estimate or power-setting change.
- App: InactiveMeasurementProvider returns three null/Unavailable readings with LiveAdapterNotActivated. ViewModel displays N/A/quality/reason. Synthetic provider is moved intact to test fixtures, excluded from app assemblies; old synthetic-label tests retained plus a new real assembly boundary test.

Primary semantics reviewed2026-10-21: [CPU](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-getsystemtimes), [RAM](https://learn.microsoft.com/en-us/windows/win32/api/sysinfoapi/nf-sysinfoapi-globalmemorystatusex), [power](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-getsystempowerstatus), [battery fields](https://learn.microsoft.com/en-us/windows/win32/api/winbase/ns-winbase-system_power_status). Sources inform the formulas, not proof of actual hardware behavior. None of these measurement/collector APIs was called by this increment.

## Verification and evidence

Observed2026-10-21: SDK10.0.402, PowerShell7.6.7. First iteration: Release0 warnings/errors,63/63 tests,27 packaging cases and source/lint checks passed, including a fresh extraction at a shorter path. Final fixture-assembly split adds one boundary test; final totals are recorded after rerun below. Real new production logic is tested against golden data, not a second fake executor. No new dependency/project, native call, app UI launch or system change. Granted project access/standard escalated build execution was used, not a Windows policy/CLM change or bypass.

Final01A verification: Release/lint/source/tooling checks PASS,0 build warnings/errors;64/64 tests,0 skipped/failed (41 retained cases +19 calculation cases +3 inactive-monitor cases +1 synthetic-exclusion assembly case). All27 packaging regressions PASS. Source fixture moved with only namespace adjustment, not discarded; real app assemblies exclude it. No claim of UI/hardware/runtime-API verification follows from these checks.

Evidence: artifacts/phase01a-20261021-01 and final packaging/receipt beside Nexalyt-Phase01A-Source-R2.zip. Earlier Source.zip/logs are intermediate and preserved. Archive verification records exact manifest entries/hashes; receipts remain outside source to avoid circular hashes. Current changes are on feature/phase-01-trusted-monitor from cf87a32, uncommitted; audit/main and original archives preserved. Native/hardware, UI launch, source parity, M03 evidence, performance/endurance, all-vendor sensors and recording remain unrun/unimplemented. Unit tests do not prove hardware accuracy. The first deep-path clean restore failed on a NuGet temporary file; a fresh shorter-path extraction passed. No Windows setting/cache deletion was used; exact root cause is unproven. A post-packaging operator quoting error was corrected by separate checks, not by changing repo gates; failed logs retained.

Rollback is source-level on this feature branch; no host settings/data changed. The recorded next01B task is implemented below; no commit/push/merge or Phase02 inferred.

## 01B implementation and review boundary

See [ADR0011](../adr/0011-compile-only-windows-observation-boundary.md) for primary Microsoft references, ABI, source-hash exception, clock/cancel semantics and remaining native/hang gates. No app/test dependency or project added. Contracts add a versioned immutable in-memory envelope/capability interface alongside the unchanged legacy provider. Telemetry adds exactly three sequential typed reads, no queue/retry/thread: CPU utilization, physical RAM percentage, battery remaining. Per-metric failure stays unavailable/invalid, never zero or demo fallback. App composition remains inactive; real reader is internal/unregistered and cannot be referenced elsewhere in app source under the new guard.

Requirement/test mapping: R04 ->14 MetricObservation cases plus supplied-reader provenance/time/zero tests; R06 -> fake cancel/discard/overlap/fault/gap/clock tests, partial only (no native hang/lifecycle proof); R07 -> golden reader values plus3 reflection-only import/layout/seam tests. The original64 cases are retained. Eight source-policy rejection fixtures assert reasons and reject import/activation/source drift/writer attempts;27 packaging regressions remain unchanged. No API calls/UI launch or fresh dependency install.

Observed final code verify2026-10-21: Release0 warnings/errors,105/105 tests (64 retained +14 envelope +24 supplied-reader +3 native-metadata),0 failed/skipped;8 native-policy rejection cases;27 packaging cases; locked restore/lint/YAML/TOML/script/source checks PASS;123 manifest files. Initial analyzer/compiler failures were corrected (instance schema property, generic static factories, concrete read-only collection, ambiguous target-typed constructor, test constants/ValueTask consumption); warnings-as-errors was not weakened. Logs under artifacts/phase01b-20261021-01; first CA1822 failure is also in the tool transcript. Patch-context errors made no file changes. Final packaging and clean-extraction evidence is recorded in the artifact delivery receipt; receipts/checksums stay outside source to avoid circular hashes. No CI runner/human/native/lab evidence is implied.

The next01C task recorded at01B delivery is implemented below. Native/UI/lab/dependency gates, M03 and full Phase01 acceptance remain open; no permission for sensor integration or Phase02 follows.

## 01C implementation and partial evidence

Implement typed immutable metric cards, source/quality/reason/timing presentation and one-shot refresh lifecycle in the existing ViewModel. Snapshot/validate at most64 capabilities/readings off the UI thread. Keep exactly one owned worker; cancellation clears current values and discards late results; stop drains rather than abandoning the worker. No polling queue, fake production values or new dependency. Add monotonic display freshness expiration; it is a display TTL, not proof of source freshness. Preserve legacy provider tests by extending inactive/test fixtures with the typed contract; do not delete earlier assertions.

Tests: fake provider/gates only for source presentation, partial/mismatched/replayed batches, cancellation/faults, overlap, worker/continuation context, stale display and drain of an uncooperative fake. Inspect XAML bindings/resources/access labels without creating a Window/Dispatcher. Actual UI accessibility/DPI/screen-reader, native parity, suspend/resume, hard hang containment and endurance remain external gates. Native binding source/hash, runtime safety flags and module reviews stay unchanged. No UI launch, Windows operation, commit/push/merge or Phase02.

See [ADR0012](../adr/0012-inactive-dashboard-worker-lifecycle.md) for ownership, UI affinity, fixed fault codes, string/count bounds, session high-water mark, receipt-relative TTL and hard-timeout limitations. Existing105 cases retained with the same prior assertions;39 Dashboard cases plus1 managed context/worker case and2 XAML/source cases initially passed147/147. Three oversized/range cases then bring the verified suite to150/150,0 failed/skipped. Release0 warnings/errors; locked restore, lint, source/secrets preflight, YAML/TOML, PowerShell/tooling/native guard and27 packaging cases PASS. Logs: artifacts/phase01c-20261021-01. First build failures (missing System.IO import and concrete collection return types) were corrected, not suppressed. Final fake worker-context case additionally blocks before returning to prove the managed UI pump can proceed; final rerun/packaging evidence belongs in its artifact receipt.

Only3 new source-manifest files: MetricCard, DashboardTests and ADR0012. No extra provider/lifecycle service framework or duplicate UI state store; ReadingsText derives from cards. Inactive/fixture providers extend the typed contract without removing old interfaces/tests. Native file/pin and dependencies unchanged. Deferred Close avoids synchronous reentrancy; this is source-reviewed/compiled, NOT tested Window behavior. M03, native containment, real UI/suspend/endurance/human review remain OPEN; R06 and full01C/Phase01 are not declared PASS.

Next authorized file-only development:01E bounded history/recording design and privacy/retention/migration ADR/acceptance plan, no package, app-data write or native access.01D sensors remain in scope but blocked at exact artifact/license/driver review and explicit approval; no skipped delivery claim. External01C gates stay open while pure design proceeds. No hardware qualification, persistence implementation,01D install/integration, Windows provisioning/update, commit/push/merge or Phase02 inferred.

## 01E design-only delivery - Proposed / review pending

The01C next design task is now documented by [ADR0013](../adr/0013-bounded-history-recording-design.md) and [HISTORY-RECORDING](../HISTORY-RECORDING.md). Two new documents only: alternatives/authority/primary sources in the ADR; bounded frame/privacy/loss/commit/retention/quota/migration/restore semantics and HR01-HR20 planned acceptance cases in the spec. Existing policies/links/status/manifest are synchronised; no source/test/script/CI/package/lock changes. Existing app stays inactive. All9 groups and00-06 roadmap retained. RAM history is volatile, not a durable recorder or Safe Action audit/recovery guarantee.

R04/R06/R11/R18: each future HR case states fault/fixture and required observable outcome. They are not executable tests or proof of durability. Proposed frame64KiB, ring300 frames/8MiB/5min, writer32 frames/2MiB require review/encoding/heap measurements. Baseline raw7d/aggregates30d/500MiB retained; no quota/retention implemented. SQLite is a research candidate only, exact artifact/version/native/license/security/encryption decisions pending. Microsoft/SQLite official sources were read; no example install/API/SQL command executed.

Verify existing150-case suite and source/config/lint/packaging once for this documents/manifest delivery; do not invent new feature tests or repeat native/M03 checks. Exact run/archive/source-byte-diff evidence is in artifacts/phase01e-design-20261021-01/DELIVERY-RECEIPT.md after verification. Source ZIP may include existing01A-01C code but not recordings/reports/keys or this external receipt. Human design review and all native/UI/lab/storage gates remain open; whole01E/Phase01 is NOT complete.

At the design checkpoint, stop for owner approval. The owner subsequently explicitly approved RAM-only01E1; implementation/evidence below supersedes the pending RAM authority, not the remaining storage/native/UI gates. A later disk backend still needs exact dependency/native/license/config review and separate authority. No phase change, OS update, REA/install, commit/push/merge/release permitted.

## 01E1 standalone RAM history delivery

Owner authorization2026-10-21: production in-memory buffer + unit tests only; no dependency, disk recording, UI/provider integration, collector/native call or Windows change. Implemented in existing Telemetry, unchanged project graph/runtime composition. No generic storage/queue/interface framework or new source documentation file. Independent human review remains pending; AI source review is not that sign-off.

Production changes: HistoryFrame snapshots/sorts immutable observations, validates the entire declared catalog/frame identity/metadata/percent range, computes canonical UTF8 byte charge internally with bounded counting scratch, and rejects oversize input whole. InMemoryHistoryBuffer preallocates a fixed ring, binds one source/clock/catalog, returns Busy immediately on contention, and enforces300 frames/8MiB accounted payload/5min monotonic age (tighter-only configuration). Whole-frame oldest eviction, explicit snapshot-time expiry, duplicate/conflict/replay, separate bounded counters and reset Generation are implemented. Eviction/reset null old references; no old frame hidden in metadata, no background worker or pending queue. Counters fail closed before mutation on saturation. Snapshots are immutable caller-owned views, not commits/current readings; callers retaining snapshots are outside the ring budget. No interpolation, derived health claim, persistence/privacy projection or actual-heap/latency guarantee.

Requirement/test mapping: R04/R11 -> HR01, in-memory HR02, HR03-HR05 (source/null/zero/quality/catalog/UTC, independent JSON counts including escaping,64KiB +/-1,64/65 metrics, default/tighter byte/count/age limits and whole-frame wrap/eviction). Partial R06/HR07/HR08 -> separate source/admission/eviction counters, overflow fault injection, precancel, deterministic Busy-before-release,3000 bounded concurrent calls with coherent snapshots, immutable views, weak-reference collectibility after eviction/expiry/reset. Partial HR18 -> raw historical source quality/gaps only, no graph. Imported schema, durable queue/commit/crash/privacy/migration/restore, real UI/native/suspend/endurance and supported-client tests remain unimplemented/unrun; full01E/Phase01 not PASS.

Observed locally: Release0 warnings/errors;222/222 MSTest cases passed,0 failed/skipped (150 retained +72 new RAM behavior/edge cases). Full verify includes locked restore/NuGet audit, format verification, source/secret preflight, YAML/TOML, PowerShell/tooling,8 native-boundary policy regressions and27 packaging regressions. Logs under artifacts/phase01e1-20261021-01; final packaging/clean-source verification logs are recorded there after the final rerun. First test iteration had4 failed sizing fixtures (not enough padding for64KiB); fixture corrected without relaxing production bounds. Source review added exact signed-zero conflict and Unicode expansion regressions. First ad-hoc checkpoint comparison omitted the ZIP's Nexalyt/ root and failed; corrected comparison preserved all128 previous files, with14 changed +3 added/0 removed. Failed logs retained; no evidence discarded or gates lowered.

Files relative to the verified01E-Design checkpoint (not cumulative Phase01 Git diff): added src/Nexalyt.Modules.Telemetry/HistoryFrame.cs, src/Nexalyt.Modules.Telemetry/InMemoryHistoryBuffer.cs, tests/Nexalyt.Tests/InMemoryHistoryBufferTests.cs. Updated AGENTS.md, PROJECT_STATUS.md, README.md, config/module-gates.json, config/source-archive-manifest.json, docs/ARCHITECTURE.md, docs/DATA-POLICY.md, docs/HISTORY-RECORDING.md, docs/SAFETY.md, docs/TESTING.md, docs/THREAT-MODEL.md, docs/adr/README.md, docs/adr/0013-bounded-history-recording-design.md and this plan. Manifest131 exact source files. Existing source/tests, native pin, scripts/CI, packages/locks, product roadmap/9 groups, safety baseline and Git refs remain unchanged from that checkpoint. Existing cumulative uncommitted work/archives preserved; no stage/commit/merge/push.

Conclusion: automated RAM slice checks PASS;01E1 implementation delivered for owner/code review, not release or whole-module certification. No blocker for this pure-code slice. M03 remains Medium/Open on the same unsupported23H2 host; no authorized serviced-client lab appeared. R06 hard native containment, actual heap/GC/UI/8h endurance and independent human review remain OPEN. Rollback is source-only, no OS/data restoration needed. Stop here: await acceptance and explicit01E2 scope approval; do not implement01E2 or Phase02 on a short continuation.

## 01E2 managed-file proposal and checkpoint

Owner2026-10-22 granted Conditional Technical PASS01E1 and requested checkpoint/01E2 recording. Repository review found HISTORY-RECORDING had no separately defined01E2/backend/format; ADR0004/0013 required a storage decision first. This was reported before implementation. Owner then chose: pure.NET files, no new dependency, design approval BEFORE code. [Proposed ADR0014](../adr/0014-managed-recording-file-proposal.md) is the required specific storage ADR, not an extra framework or implementation approval. It covers closed privacy projection/framing, queue/worker/acknowledgement, quota/retention, failed-write/read-only recovery, concurrency/access/containment, independent/fault/real-file tests and remaining activation gates. Recording scope is not silently replaced by RAM/UI work.

Checkpoint96cf2ada9f8e4c42b9fe0cdae67a31c19c2b9c51 on feature/phase-01-trusted-monitor contains the previously uncommitted01A-01C/design/01E1 snapshot (60 changed paths), exact source matching the verified131-entry01E1 ZIP before staging. All manifest paths plus the known fixture move were reviewed/staged explicitly; no artifacts/secrets or unrelated path added. Fresh preflight: Release0 warnings/errors,222/222 tests,0 failed/skipped, lint/config/source/secret/tooling/native checks and27 packaging regressions PASS. Existing ZIP SHA256 F31632D87AD4DBA97FCA653367B193F990F3EC7D28436751479ED5253333B8DC preserved; no new delivery ZIP. Main4529dee/auditcf87a32 unchanged, no merge/push, clean working tree immediately after the checkpoint. Logs: artifacts/phase01e2-20261022-01/checkpoint-preflight.log and checkpoint-commit.log.

Current delivery changes only documentation/status and exact source manifest: AGENTS.md, PROJECT_STATUS.md, README.md, docs/HISTORY-RECORDING.md, docs/SAFETY.md, ADR0013, new Proposed ADR0014, ADR index, this plan and config/source-archive-manifest.json. No production/test/project/lock/script/CI/native pin or safety-baseline change after checkpoint. Final132-source-file proposal verify: Release0 warnings/errors, existing222/222 tests passed,0 skipped/failed; locked restore/audit, lint/config/source/secret checks,8 native-policy and27 packaging regressions PASS. Log: artifacts/phase01e2-20261022-01/design-verify.log; subsequent wording-only quota/start-failure clarification and evidence update receive repository/tooling/diff preflight, not invented new backend tests. No proposed backend tests are claimed added/run, no file-backed recording experiment or AppData access, and no hardware/native/UI/OS mutation. No subsequent commit inferred.

Stop for owner design approval/revision. In addition to that approval boundary, HR12 trusted-root/handle/race containment is technically unresolved; a managed filename/marker/sharing check alone cannot close it. Do not lower this gate to finish a writer. Actual denied-ACL/race/power-loss/storage-hang, heap/GC/UI/endurance, human review and serviced-client M03 remain Open; recording/whole01E/Phase01 not PASS. Pure design requires no source/OS rollback: preserve checkpoint and inspect/revise the uncommitted proposal. After design approval, follow its ordered codec/privacy, bounded lifecycle/quota/retention and containment-gated file tests; no dependency/native activation, real data or Phase02.

## 01E2 conditional design refinement and HR12 review

Owner conditionally approved ADR0014's direction and explicitly required design refinement first, then persistence only if safety/design conditions satisfied. Updated ADR0014 in place, no new source document/framework: unique CreateNew.partial, PreallocationSize0/no implicit deletion, verified End+same-handle readback, containment-gated non-overwrite final publication, distinct SealedUnpublished/PublicationUncertain states, preservation/charging on failure, bounded restart.partial inventory/read-only recovery, quota/retention and fault/collision/crash test obligations. No substitution with an unrelated RAM/UI feature or claim backend implemented.

HR12 diligence: read exact upstream10.0.13 FileStreamHelpers/SafeFileHandle.Windows/FileSystem.Windows plus official open/move/handle-attributes/path/link documentation, linked in ADR0014. Found preallocation may delete a newly created file on selected errors, so design forbids it; normal quota reservation is not physical preallocation. Public File.OpenHandle/Move are path based; handle attributes do not expose identity/link count. The runtime accepts an unnamed backup/restore bit, so do not claim directory handles are universally impossible. No proven supported no-follow/root-relative/same-object publication sequence was established. No internal reflection invocation, numeric flag trick, P/Invoke/dependency or native guard exception used.

Artifact-only diagnostic artifacts/phase01e2-hr12-20261022-01/ApiSurface was built/run against exact installed.NET10.0.13 with no PackageReference/app assembly reference. It enumerates public APIs/options only, invokes no File/Directory operation and opens no file handle. api-surface.log records actual output. This is not a source-manifest addition, backend test, attack reproduction, heap/endurance measurement or universal impossibility proof. No recording/sentinel/race/ACL experiment was run, because required containment is unmet.

Conclusion: condition not met;01E2 file-backed backend BLOCKED/NOT IMPLEMENTED. Safe failure means stop, not a production facade that always refuses, stub writer or fake-only PASS. Full implementation/fault/restart/quota/disk-full/finalization/concurrency/resource/permissions/power-cut tests remain unrun. Existing222 tests only cover delivered foundation/RAM/managed UI-model/native-metadata boundaries, not persistence. M03 remains Medium/Open and R06/actual heap/GC/UI/endurance/human gates Open. No cleanup, source ZIP regeneration, commit/merge/push, AppData/real data/UI/collector/native/hardware stress/Windows changes.

Changes this review: existing AGENTS/PROJECT_STATUS/README/HISTORY-RECORDING/SAFETY/ADR0013/ADR index/this plan plus the already-untracked ADR0014; exact source manifest remains132 files from the previous proposal. Production/tests/scripts/CI/locks/native pin/safety baseline unchanged since96cf2ad. Actual final verify: Release0 warnings/errors,222/222 existing tests passed,0 failed/skipped; locked restore/audit, lint, YAML/TOML, source/secret/tooling,8 native-policy and27 packaging regressions PASS. Evidence: artifacts/phase01e2-hr12-20261022-01/verify.log and api-surface.log. This results-only sentence update receives repository/diff preflight; no new backend tests, filesystem safety or memory/endurance PASS claimed.

Next scope requiring direction: establish a documented supported built-in containment strategy, or explicitly authorize DESIGN/REVIEW only of a minimal file-identity/handle-based boundary and disposable lab evidence plan. Do not install/implement/run that bridge or provision/change Windows without separate applicable approval. No repeat general ADR approval is requested and a short continuation cannot waive HR12. Preserve the conditional approval and unresolved gates rather than declare01E2/Phase01 PASS.

## 01C2 Dashboard volatile history delivery

Latest owner Product Delivery authorization permits one focused HR12 review, then independent Phase01 functionality and safe checkpoint rather than another design/approval loop. Focused review is finished: ADR0014 records the candidate handle-relative open, same-handle identity/link checks, no-replace handle publication and exact disposable-lab prerequisites from Microsoft primary references. No native surface/code/pin change or execution, no verified HR12 proof; park01E2 only. Do not rerun unchanged research or let it halt Dashboard delivery.

Implemented: MainViewModel reuses existing HistoryFrame/InMemoryHistoryBuffer, prepares/account-validates frames off UI on its owned worker, and admits/snapshots after the cancellation boundary without waiting or I/O. One bounded retained snapshot + selected-metric reference list, no unbounded view-model list/service/worker. Read-only fixed-height virtualizing WPF history table has metric selection, null=N/A, original quality/reason/source/version/API/scope/session/capture/discard metadata, explicit not-live/not-saved label and budget/eviction status. Clipboard/export disabled. Clear RAM cannot race active refresh, does not erase current cards/source high-water mark; stop releases owned history/source refs. Display-stale never rewrites source history. Frame rejection reports history status without invalidating otherwise-valid current cards.

Limits:300 frames/8MiB ACCOUNTED payload/5-minute SOURCE-frame watermark remain enforced by existing production ring, plus bounded UI snapshot/row references/current source frame. No total-process heap/GC/endurance claim. Source and display clocks can have unrelated epochs/frequencies: no subtraction/join, idle display timer never creates a sample or expires ring from an unproven clock. New accepted source frames advance history age, visibly stated. Default runtime remains inactive; adapter composition/real collectors/native source hash/safety flags unchanged. No polling, persistence, dependency, app-data write or Windows effects.

Actual code verification: Release0 warnings/errors,232/232 MSTest cases passed,0 failed/skipped (222 retained +10 integration cases). New cases test real model/buffer and production WindowsObservationProvider with supplied CPU/RAM/battery readers: CPU warmup then golden76.666...%, physical RAM75%, genuine battery0, provenance; not actual API parity. Other cases cover nullable/source quality, stale separation, clear/replay rejection,300-frame wrap, source-time expiry independent of display epoch, oversized history input, uncooperative canceled read/clear admission and terminal stop. One STA test loads the real history XAML fragment as WPF controls, pumps Dispatcher DataBind and verifies ItemsSource/selection/clear; compiled Window event connectors are removed only from the in-memory test fragment. No Window/Show/App startup run or real keyboard/DPI/Narrator/Closing qualification implied.

Initial failures preserved under artifacts/phase01c2-20261022-01: the new button lacked the existing leading access-key convention, using directives were accidentally appended below the test namespace, and the first WPF harness did not pump Dispatcher DataBind. Corrected UI/source/harness, kept assertions and gates; no failing test suppressed. Final full verify/source/secret/regression evidence is in verify.log after execution; no new delivery ZIP required. Actual full UI/lab/native containment/source parity/suspend/heap/GC/8h endurance and independent review remain Open; M03 Medium/Open. No hardware stress/collector/native/driver/Registry/Services/Windows changes.

Source changes: MainViewModel/MainWindow XAML/code-behind, new DashboardHistoryTests and existing ConfigurationValidationTests (typed nested binding/element-name/history-control checks, reuse root finder), source manifest133 files/module ledger and existing status/README/safety/history/architecture/ADR0012/ADR0014/plan. Also preserve/checkpoint the earlier uncommitted01E2 design documents; do not discard unrelated user/artifact data. No new app abstraction/project/package/lock/CI/script. Safe feature-branch checkpoint after verification includes these reviewed changes; main/audit/96cf2ad and archives preserved, no merge/push. Exact commit in artifacts/phase01c2-20261022-01/checkpoint.log and git log -1. Rollback is source-only, RAM clear/closing is not OS rollback.

Milestone outcome: independently usable/locally verified volatile-history Dashboard, not live hardware activation, persistence or full Phase01 PASS. Resume independent Dashboard lifecycle/error/retry/accessibility delivery on short continuation; no further HR12 loop without new evidence or explicit relevant scope. Phase02 unauthorized. Stop after this evidenced milestone/report, not because HR12 blocks all Phase01.

## 01C3 Dashboard refresh guidance delivery

Scope: continue authorized independent Phase01 Product Delivery, no HR12 research loop. MainViewModel derives quality counts and fixed user guidance from existing bounded cards/state, no retained messages/result store or new abstraction. Distinguish accepted snapshot from actual Measured/Synthetic/Unavailable/Invalid/Stale values; inactive source stays N/A and Refresh cannot activate it. Read/contract/cancellation-callback faults have actionable sanitized explanations. Retry is manual and disabled while the owned attempt/callbacks drain. Display-clock expiry updates guidance/counts without polling or rewriting historical source quality; failure/cancel preserves prior RAM history. No new project/dependency/import/worker/persistence or real Window/Show execution.

Requirement mapping: R04/R07 -> mixed quality genuine0/N/A counts, inactive-source explanations, immutable source/history separation; R06 -> extend existing fault/contract/callback/cancel/drain/stop tests with user guidance, sanitized private error text and explicit recovery. One new mixed-quality model test and one STA test bind the real refresh-panel XAML fragment with inbox WPF, remove only compiled Click connectors in memory, pump DataBind and assert control-enabled/text updates through fault, pending cancel, drain, manual recovery, display expiry and terminal stop. Existing tests/assertions/gates retained; no test-count inflation by duplicating fixture engines or raising bounds. Full Window lifecycle/keyboard/Narrator/DPI are NOT established by component bindings.

Observed final: doctor PASS (M03 warning retained), Release0 warnings/errors;234/234 tests passed,0 failed/skipped (232 retained +2 new). Full verify PASS: locked restore/audit, format/lint, YAML/TOML, source/name/secret/content checks for133 exact files, PowerShell/tooling/environment restoration,8 native-boundary policy cases and27 packaging regressions. Logs artifacts/phase01c3-20261022-01/build-tests-01.log and verify.log. Final results-only documentation edits receive repository/diff preflight; no new runtime claim. AI diff review retains all gates; independent human review pending. No delivery ZIP requested/created or fresh full-source extraction claimed. Historical01E1 ZIP retained with matching SHA256 F31632D87AD4DBA97FCA653367B193F990F3EC7D28436751479ED5253333B8DC; not compared to the changed manifest. Exact source manifest remains133 files, no additions/removals; config/scripts/dependency/native source/pin/safety flags unchanged. Safe reviewed checkpoint ID/status in artifacts/phase01c3-20261022-01/checkpoint.log and git log -1, main/audit/prior checkpoints preserved; no merge/push.

Changed files: AGENTS.md, PROJECT_STATUS.md, README.md, docs/adr/0012-inactive-dashboard-worker-lifecycle.md, this existing plan, src/Nexalyt.Desktop/MainViewModel.cs, MainWindow.xaml, tests/Nexalyt.Tests/DashboardTests.cs and DashboardHistoryTests.cs. Rollback is source-only. M03 Medium/Open, HR12/01E2 blocked only, hard native containment, real heap/GC/8h endurance, full UI/serviced-client lab and independent human review remain Open. No module/release/whole Phase01 PASS, merge/push or Phase02. Next continuation reviews a concrete independent Window-lifecycle/accessibility gap without fabricating progress or executing a shown app/native source.

## 01C4 Inactive Window startup and lifecycle delivery

Latest owner authorization permits shown WPF inactive/N/A after startup/asInvoker/no application-I/O review; no collector/native-reader/recording/admin/OS changes. Inspected App.xaml/OnStartup, Desktop source/composition, inactive provider, manifest and source/native preflight: only inactive constructor, one bounded refresh worker, display-only timer/RAM buffer; no application file/network/settings writer or real reader registration. TEMP/TMP/CLI caches scoped through Common.ps1, diagnostic output only under artifacts/phase01c4-20261022-01. WPF/CLR/Windows may manage OS/framework caches: no OS-wide filesystem capture or claim that the OS makes zero writes. No new dependency, installation, raw UIA/SendInput/native surface, configuration-unlock flag or architecture. All133 source manifest paths retained.

Concrete R06 defect reproduced: final State notification throwing after worker/callback completion left a prior StopAsync waiting forever. lifecycle-repro.log contains the expected2s timeout. MainViewModel now guarantees cleanup/signal in nested finally, propagates the original observer failure, still retains ownership until worker/callback drain. One meaningful regression added to existing DashboardTests; existing ConfigurationValidationTests gains manifest/focus/layout/grid-Tab assertions, no duplicate suite/framework or skip. R04/R07/UI: explicit PerMonitorV2/asInvoker manifest, UseLayoutRounding, initial Refresh focus and one Tab entry to read-only history grid; no OS display-setting write. ADR0012 includes primary Microsoft references and limits.

Computer Use discovery failed with `native pipe is unavailable ... system cannot find the file specified (os error2)` on initial call, retry and reset/reinitialize attempt. No helper install, MCP config edit, terminal-via-UI or raw UIA fallback. Controlled app-owned diagnostic source/project retained under artifacts/phase01c4-20261022-01/Smoke, NOT a shipping project/flag or default CI shown-UI test. It runs actual App.InitializeComponent/OnStartup/Run, inactive MainWindow.Show and compiled handlers within its own WPF process; no external desktop input or screenshot capture. Its managed `.Close()` exercises actual Closing/Stop/Yield/Close/Closed and OnMainWindowClose process exit, not kill/abandonment. It does not certify a separate executable's entry point or physical keyboard/Narrator interaction.

Observed final app-owned smoke: wpf-smoke-03.log, Release diagnostic0 warnings/errors, Window IsLoaded/IsVisible true,3 null/Unavailable/LiveAdapterNotActivated cards, initial keyboard focus on Refresh, ten explicit refreshes each exactly one frame, selector and Clear handlers work; idle produced no sample, Dispatcher73 pulses in8.09s; repeated Close -> Closed confirms Stopped/history0; app.Run exit0, DataBinding trace errors0. Host Window DPI120x120 (125%). Default960x760 and minimum560x360 DIP wrapping/vertical-scroll checks pass. Content-layout multipliers1.5/2 are relative stress simulations, NOT actual150/200% monitor DPI. WPF-owned PNGs render-03 reviewed: title/reasons/controls wrap, history horizontal scroll and bottom/footer remain reachable. These are content renders, NOT desktop screenshots, contrast/occlusion/chrome/physical-input certification. Earlier render-01 transparent backdrop and render-02 transformed-root capture clipped the test PNG, not a reproduced application layout bug; harness capture corrected, logs/images preserved. First smoke returned0 but post-close async assertion did not run; explicit Closed/Exit checks added before claiming shutdown verification.

Basic diagnostic resource samples after rendering:8.09s, working set325-353MB(decimal), private266-292MB, managed13.50-13.59MB, handles483-484, CPU796.88ms accumulated (render/test-host work included), Dispatcher remained active. NOT the normal Nexalyt executable baseline, total-RAM budget, heap/GC/leak or8h endurance PASS.

Separate real Release Nexalyt.exe launch: executable-launch.log, PID23824/session1 at observation, exact product Window title discovered in808.83ms,8.13s sample always Responding=True, working236.96-237.33MB(decimal, about226MiB), private179.67-185.21MB,475 handles/19 threads,125ms additional CPU total. Startup latency includes polling/host scheduling, not a benchmark. Standard Start-Process Normal (owner explicitly requests visible UI), no RunAs/build/restore/live adapter; inherited checkout-scoped TEMP/TMP. stdout/stderr logs retained; normal executable left open for owner visual inspection, NOT automatically closed or killed. Owned App Close/Exit verified above; separate executable shutdown/desktop appearance/physical input NOT claimed observed. Close normally before rebuilding; on continuation recheck running process identity, never act on a stale PID. An8s stable sample is not a leak/performance-grade/endurance result.

Final checks: doctor/source preflight PASS, Release0 warnings/errors;235/235 tests,0 failed/skipped (234 retained +1 demonstrated lifecycle regression). Full verify PASS (verify.log): locked restore/audit, format/lint/YAML/TOML/source/name/secret/content/script/tooling checks for133 exact files,8 native-boundary regressions and27 packaging regressions. Final results-only documentation update receives source/diff preflight. No fresh delivery ZIP/extraction claimed.11 reviewed changed files: src/Nexalyt.Desktop/MainViewModel.cs, MainWindow.xaml, app.manifest; tests/Nexalyt.Tests/DashboardTests.cs, ConfigurationValidationTests.cs; AGENTS.md, PROJECT_STATUS.md, README.md, docs/SAFETY.md, docs/adr/0012-inactive-dashboard-worker-lifecycle.md and this plan. No source-file count/package/lock/CI/script/native pin/safety-flag/product-scope change. Safe feature-branch checkpoint ID/clean status in artifacts/phase01c4-20261022-01/checkpoint.log and git log -1; main/audit/previous refs preserved, no merge/push. Rollback is source-only, no OS/data recovery needed. M03 Medium/Open; HR12/01E2 blocked only; native hang containment/parity, true mixed-monitor DPI/physical keyboard/UIA/Narrator/high contrast, supported-client lab, heap/GC/endurance and independent review remain Open. Phase01 incomplete, no Phase02/release. Obtain human UI/lab evidence or address a genuinely new defect; no repeated smoke/research/paperwork for unchanged blockers.

## 01C5 Progressive disclosure delivery

Owner clarifies premium lightweight Modern Dark as final UI, current shell functional only; WPF/MVVM, no heavy package/full redesign. Implemented and automated/basic inactive verified, NOT full product qualification: fixed safe StatusText (numeric quality takes precedence over opaque provider reason); visible quality/N/A/fault and history loss/admission warnings; raw current metadata/monitor counts/history quota under collapsed Advanced Details; history uses4 basic columns plus one selected-row technical template, not a second grid/collection. Centralize system-color semantic brushes/button/card/expander styles in existing App.xaml. No monitoring calculations/provider/native pin/history bounds/AppData/recording/architecture changes or new app abstraction. Removed only our newly-created experimental Foundation.xaml when consolidating resources; no baseline/user file removed. Exact source manifest remains133 paths.

Build investigation evidence under artifacts/phase01c5-20261022-01: earlier CS2001 generated-file failures, diagnostic logs/temporary project, one nonrepeatable artifact-path success, serialization/inline/output-layout trials retained as intermediate evidence, NOT a proven SDK root cause/remedy. Original generated src/Nexalyt.Desktop/obj was moved intact to preserved-desktop-obj after validating exact checkout-contained paths, not deleted. Global output-layout and Desktop legacy temporary-assembly experiments were reverted. format-11 diagnostics exposed unresolved external MetricObservation DataType in design-time XAML; selected-row details are an explicitly assigned template, so remove its redundant type hint/namespace instead of adding references/config workarounds. Reflection still validates every binding against MetricObservation; current-card DataType unchanged. See Microsoft [RowDetailsTemplate inline example](https://learn.microsoft.com/en-us/dotnet/api/system.windows.controls.datagrid.rowdetailstemplate?view=windowsdesktop-10.0). desktop-default-12 and verify-19 use default SDK/configuration successfully. No csproj/props/lock/manifest/script/CI/native-pin diff.

Fixture investigation: move inactive model load before new card-template WPF initialization; focused-card test passes in build-focused-08. Full parallel suite still hung (full-tests-10), no fresh passing TRX claimed. Owner explicitly approved exact old PID20372, then separately PID18904 plus session-only runner timeout. Both were revalidated by exact checkout testhost path/start time before stopping; approved-testhost-stop-16 records the latter. Earlier runner Ctrl-C alone left DLL locks. No other process termination or standing process-control permission. All3 real WPF control fixtures now DoNotParallelize because they share in-process WPF markup/resource infrastructure; other tests retain parallelism and all assertions. sta-tests-17 passes3/3; full-tests-18 passes237/237 with owner-approved30s diagnostic hang timeout/dump type none (timeout never fired); normal verify-19 also passes without special timeout. Exact former deadlock internals are unproven. No test skipped/removed, permanent kill/timeout script or gate weakening.

Shown inactive evidence: reuse app-owned diagnostic under artifacts/phase01c4-20261022-01/Smoke, updated only as an artifact for01C5; no shipping project/framework/UI automation fallback. Startup remains inactive/asInvoker/no app writer/no native-reader registration. wpf-smoke-14 passes actual App/Window Show/Loaded, initial Refresh focus, all technical expanders initially collapsed, current reason/source/timing intact and selected-row12-field details bound; ten explicit refreshes append one frame each without activation, selector/Clear work, idle never samples, repeated normal Close -> Stopped/history0/Exit0. DataBinding errors0. Earlier smoke-13 assertion counted the Expander's header TextBlock alongside12 data fields; corrected harness to inspect actual content, not removed fields. No app binding failure observed. Content renders at960x760/min560x360 DIP and relative1.5/2 layout stress reviewed: wrapping/scrolling and controls reachable. Host120DPI; NOT desktop screenshots/real mixed-monitor DPI, keyboard/UIA/Narrator/high-contrast certification.

Basic diagnostic resources after expanded-details/render work:8.10s, working300.21-345.50MB(decimal), private239.44-284.02MB, managed15.02-15.12MB, handles493-497,73 Dispatcher pulses,937.5ms accumulated CPU including harness/render work. These exceed the proposed200MiB working-set target in this diagnostic; NOT normal executable baseline, target attainment, leak/heap/GC/endurance or product-performance PASS. No performance claim inferred.

Final automated checks: verify-19 PASS, Release0 warnings/errors;237/237 tests,0 failed/skipped (235 retained +1 reason/quality model regression +1 actual card-template binding regression). Existing configuration/history tests additionally validate all technical paths/collapse, four overview columns/single selected row, system-color semantic resources and visible history warnings. YAML/TOML, lint/format, locked restore/audit, source/name/secret/content/script/tooling checks pass for133 exact files;8 native-boundary regressions and27 packaging regressions pass. Heuristic secrets scan is not an absence guarantee. Historical Phase01E1 ZIP SHA256 remains F31632D87AD4DBA97FCA653367B193F990F3EC7D28436751479ED5253333B8DC; no fresh ZIP/extraction requested or claimed.

Reviewed13 changed files: AGENTS.md, PROJECT_STATUS.md, README.md, docs/SETUP-WINDOWS.md, docs/adr/0012-inactive-dashboard-worker-lifecycle.md, this plan; src/Nexalyt.Desktop/{App.xaml,MainWindow.xaml,MainViewModel.cs,MetricCard.cs}; tests/Nexalyt.Tests/{ConfigurationValidationTests.cs,DashboardHistoryTests.cs,DashboardTests.cs}. No new source file, dependency/abstraction, native activation, product/roadmap/safety gate change. Full diff/secret/source preflight repeated after results-only docs. Safe feature-branch checkpoint recorded in checkpoint.log/git log; previous2e744d1/main4529dee/auditcf87a32 and archives preserved, no merge/push. Rollback is source-only; no OS/user-data recovery needed.01C5 automated/basic inactive slice PASS, human/full gates pending. M03 Medium/Open, HR12/01E2 blocked only, native hard-hang/parity/supported-client lab, full accessibility/real DPI/high contrast and heap/GC/endurance remain Open. Human visual review and authorized supported-client/native-lifecycle review precede real monitoring; no repeated unchanged smoke/research loop, full redesign or Phase02.

## 01C6 Owned worker containment delivery

Owner2026-11-02 explicitly approves ADR0015 implementation and execution of owned supplied-data fixture workers; ONLY that exact Process instance can be ended on timeout/cancel/fault/stop. No process tree/name/PID-based killer, service/driver/admin, third-party dependency or native collector. Existing four-import WindowsSystemReader source and hash B3F9EB416B3EDE9BC448CD9C9E38509BC26AA86222E7BD3EF3A01F7593383760 unchanged; Desktop still composes inactive provider, no native host factory/executable/flag added. All9 modules/Phase00-06 product scope stays unchanged; no Phase02.

Production changes: two focused Telemetry types, CollectorProtocol + IsolatedObservationProvider, reuse existing contracts/HistoryFrame validation instead of new provider framework. One lazy child/one immediate admitted read, queue0/no replacement or retry; (0,30s] per-read budget,5s cleanup,500ms normal EOF grace, private inherited stdio (1KiB request/128KiB reply/depth16/64 observations), bounded strings/catalog/hash input, indexed defensive catalog copy, stderr discarded with4KiB scratch. Fixed schemas/correlation/session/source/version/frequency/sequence/capture/discard guards prevent late/replayed/mixed publication. Constructor does not launch; precancel does not consume session. Actual held Process/handle + exit acknowledgement and pipe-task observation required before disposal/cleanup success. Failure retains ownership and terminal status. No total worker RSS/CPU cap, hostile-code sandbox, atomic deployment identity or absolute OS wall-clock guarantee claimed.

Desktop integration: disable Refresh after transport retirement; fixed deadline/retired/cleanup-unconfirmed reasons, preserve/allow Clear RAM history while idle, no fabricated values/raw exceptions. Stop owns transport cleanup even if idle; Window refuses final close on reported I/O cleanup failure. App composition/theme/startup/native activation unchanged. Successful real child-stop tests are not OS-denied termination or full Window failure-path evidence.

Test fixture is a separate tests/Nexalyt.CollectorFixture console project with no native reader invocation/imports, file writer/network/descendants. Not referenced in shipping code or linked into test/app assemblies (ReferenceOutputAssembly=false; own reviewed Copy target).21 new cases exercise actual child roundtrip/null/zero/stderr flooding/exit/hang, timeout vs cancelled, Stop idempotence/overlap/pre-cancel, Dashboard drain/retired retry/history, artifact mismatch/bounds/indexed catalog, length-before-allocation, forged read-only schema/provider, duplicate fields and replay.237 prior cases retained. Thread-safe state and strict source pin supplement tests, not native/sandbox certification.

Environment/evidence in artifacts/phase01c6-20261102-01: initial doctor correctly blocked missing pinned10.0.402 (build-01). Machine now has only SDK10.0.403/runtime10.0.14; owner approved pin change after official security release metadata2026-10-25 + local Microsoft Valid signature review. No SDK/runtime/Windows install/update by this work. Same PackageReference versions/transitive third-party hashes; new fixture lock is project-only; existing test lock adds explicit Desktop project dependency edges only. First build CA2012 assertion issues fixed, no analyzer suppressed. focused-03:16/20 pass,4 fail under20 parallel child startups; preserve failure evidence. Nonparallel fixture integration load + timeout handshake (first known-good reply then same child hangs) makes actual termination test meaningful; focused-04 passes20/20, added Dashboard timeout case brings21. No skipped/deleted tests or expanded production deadline to hide failures.

verify-06 passed258/258 then final review improved indexed input bounds/owned-transport stop/UI state. verify-07/format-diagnostic-08/format-release-09/debug-reference-check-10 exposed repeated missing transitive Contracts/Domain in WPF temporary/design-time compilation despite successful Release. Declare Desktop's existing compile dependencies directly, update strict inward-reference allowlist/graph (no legacy WPF switch, diagnostic exclusion or policy bypass). references-11 build/lint and verify-12 pass. Final code verify-14 results recorded below. clean-build-13 separately copied/hash-checked140 exact source paths into artifacts/phase01c6-clean/Nexalyt (no bin/obj/generated cache), shared only reviewed NuGet cache, and passed locked restore/fresh Release0 warnings/errors + full formatter. Fresh snapshot precedes results-only doc updates; no delivery ZIP/extraction claimed.

Minimal lab packet appended to existing SUPPORTED-ENVIRONMENT-TEST-PLAN: serviced physical Windows11 x64, standard-user CPU GetSystemTimes/group count + physical RAM GlobalMemoryStatusEx first; optional battery only explicitly included. At most30 requested1s samples, reviewed2s deadline/5s cleanup, no stress/recording/AppData/admin/security change; semantics-aware parity, stop/reopen/new session/resources and redacted evidence. GPU: PDH/WDDM per-engine candidate ONLY, not implemented/approved; Task Manager is not identical CPU ground truth, DXGI process memory budget is not system VRAM. No live trial requested yet: native host/whole deployment, parent-death/suspend containment and independent native/security review are outstanding. Present one exact collector/machine/artifact/privilege/risk packet once these gates are met, not repeated design/approval loops.

Final verify-14: Release0 warnings/errors;258/258 passed,0 failed/skipped (237 retained +21 isolation/IPC/Dashboard cases), full formatter/locked restore/audit/YAML/TOML/source/name/secrets/script checks for140 exact source paths,11 boundary-policy regressions (8 retained +3 lifecycle negatives),27 packaging regressions PASS. Fresh source build/lint also PASS as above. No fresh shown-WPF smoke or native/API/lab/heap/endurance test in this slice. Final source/diff/ref/archive/no-leftover-worker preflight recorded beside checkpoint.log; no new ZIP required.

Remaining R06 gates: parent-crash/orphan and descendants (not implemented), OS termination denial/kernel/driver hangs (not verified), suspend/resume/new sessions, process RSS/CPU budget/heap/GC/8h endurance, independent source/ABI/security review, native parity/supported-client lab. Fake timeout proves actual owned-child exit on tested host, NOT complete hard-native containment or general machine safety. M03 stays Medium/Open; HR12/01E2 Open/blocked only, no repeated HR12 work. Next authorized slice is managed worker-side lifecycle/parent-loss coverage under ADR0015 using supplied data first. Native-host wiring must respect independent deployment/native/security review and source pins; do not infer native execution authority or move Phase02.

## MVP-1 delivery under owner strategy2026-11-02 (Development Lab flow verified)

Owner approved one conditional Development Lab, not just another review: current23H2 may be used with disclosed support status; G03 independent human Pending is Commercial Release obligation rather than a lab veto. Retain all safety bounds and4-import pin. Deliver explicit Start/real CPU-RAM/quality/provenance/RAM history/Stop, one session<=30 frames with2s/10s/5s bounds, minimized throttling/no retry, resource evidence. Build/deploy ONLY from a verified private local profile workspace/ACL, not broad-ACL D: artifacts. No security/ACL/OS/AppData/recording/GPU collector/benchmark changes. Test fixtures first then exactly one approved shown functional trial if technical preflight passes. Unverified budgets (<1% idle/~1–2% basic CPU/~350MiB total RAM) remain targets; real parity/no-dGPU-wake/endurance/release/HR12/M03 tracked separately. Update existing ADRs/specs/status, no new design framework. Rollback is reviewed source revert/leave new lab artifacts inert; never delete user/untracked data or merge/push. Earlier preflight blockers below remain historical evidence, not a veto overriding this decision.

Delivered code c8ecea3/ff74491: explicit private --cpu-ram-lab composition, pure default inactive, Start/Stop controls, sequential one-session30-frame loop,1s interval/3s minimized,100s absolute cancellation, no overlapping refresh/retry/restart. Retain accepted RAM history after Stop; clear on close/power. Current readings remain stable during healthy polling rather than flicker N/A; failures clear/retain explicit reason. DevelopmentLab checks unelevated x64/local fixed profile path, reparse/owners/write ACLs through ancestors, exact7 UI +7 worker files/hashes, held read leases, runtime10.0.14 pinned for both. No app PackageReference. Own-worker resource metadata runs on the existing read worker outside admission lock and becomes N/A after exit. Smoke is development-only, invokes the real Start button/visible Window, produces bounded diagnostics to stdout, reports MVP flow separately from unverified gates. RAM/history stays volatile; scoped lab stdout evidence is not a recording backend.

Verification: initial build caught/fixed CA1068 and nullable owner handling, no suppression. focused-02:78/78. verify-04 hung at WPF panel; runner cancelled, only identity-checked own orphaned testhost18404 terminated under prior narrow testhost permission. diagnostic-06 timeout/no-dump retained268 passed/aborted sequence: existing UI test used button index0, which now pointed at disabled Start rather than Refresh. Fixed exact control selection/cleared all bindings, retained inactive Start assertion and all tests. Added no-dump45s VSTest hang guard to prevent silent indefinite runs, not hide failures. verify-07 passes297/297 (292 retained +5 session cases), Release0 warnings/errors, full formatter/locked restore/audit/YAML/TOML/source/secrets/17 boundary/27 packaging checks. Later small UI safety/owner/runtime-pin changes were verified again from the final PRIVATE snapshot:297/297 +27 packaging, Release0 warnings/errors. Source inventory149; no new dependency or native import, original4-import B3F9... source unchanged.

Private trust: initial C:/Users/DIABLO/Nexalyt-Lab root inherited safe ACLs but the file-editing tool subsequently introduced additional writer ACEs; preflight rejected it, no execution or ACL repair. Requested separate filesystem access and used shell-only C:/Users/DIABLO/Nexalyt-PrivateLab. No file-editor writes/security changes there. Exported exact149-file Git source commitff74491300eb77c46792e28446950d3b790d930f (source ZIP SHA25618F1EDD19BA1312B3BBE79AD3A72ACDC8ACE1F05A6D040A3AB406B1C7704C610) to new private workspace, fresh private locked NuGet cache/restore/build/tests, embedded SourceRevisionId, copied exact7+7 files and rehashed. Final preflight checks23 ancestor/file owner/ACL paths, no untrusted writer/reparse/extra file, local fixed NTFS/unelevated, runtime/hostfxr/hostpolicy/coreclr/wpfgfx/PresentationNative Microsoft signatures Valid. Both runtimeconfigs10.0.14/RollForward Disable. Exact hashes in technical-preflight.json/lab.json, no auto-trust of D: artifacts. No old/untracked data deleted or OS updated.

Exactly ONE native trial completed from that private deployment; an earlier PowerShell parser error occurred before command execution/claim creation and did not launch anything. The corrected launcher created one-trial.claim, retained all14 hashes/read leases, started/held exactly its own GUI process, drained stdout/stderr, waited actual exit. Evidence: C:/Users/DIABLO/Nexalyt-PrivateLab/mvp1-20261102-01/{private-build.log,technical-preflight.json,technical-preflight.log,lab-stdout.jsonl,lab-stderr.txt,summary.json}; copies under artifacts/mvp1-20261102-01. UI reported LabReady before native start, shown Window,30 accepted samples/30 history frames/30 bound DataGrid rows, provider windows-system/v1/one session,59 Measured values +1 CpuWarmupRequired N/A, zero Synthetic. Last system CPU0.67114%, physical memory used61.66787% are observations, NOT Nexalyt overhead/parity proof. Worker exit0/CleanupPending false, UI exit0/stderr empty, no Nexalyt/host process remains. This verifies actual CPU/RAM → MVVM/quality/provenance/history → bounded automatic Stop; manual Stop during a native read was NOT exercised (fixture cancellation/cleanup covered), nor pixel/keyboard/DPI/accessibility QA.

Observed41.75s incl10s visible idle on20 effective logical processors: own idle CPU~0.0312%; monitoring~0.7115% capacity-normalized approximation, UI CPU4296.875ms +worker last-live218.75ms (unobserved shutdown tail not included). Peak simultaneous private bytes260.45MiB (UI peak254.02/worker peak12.79 at possibly different times); summed resident peak357.95MiB can double-count shared pages. Therefore do NOT claim the~350MiB overall-RAM target achieved. UI/worker sampled max handles585/262; actual handles/child exit confirmed by lifecycle, no leak/endurance proof. dGPU wake NotTested_NoPassiveEvidence; no GPU query/tool/render-policy change. Source parity/GPU/power/gaming comparisons/8h/endurance/sleep-resume remain future evidence. G03 human Commercial Release Pending; M03/HR12 Open; no Private Beta/commercial/Phase01 Done or Phase02 claim.

Next direct delivery: optimize dominant UI/history update/allocation cost and session UX using fixtures, preserve this real-data pipeline and exact trial evidence. The current one-trial authority is CONSUMED; do not repeat native on Continue. More native trials need a new explicit scope; do not treat a documentation checkpoint as permission or rebuild/relabel the tested artifacts. Default double-click launch remains inactive; development composition requires its validated private manifest. All9 modules/Phase00–06 retained, no automatic optimizer.

## G03 current-machine preflight

Owner continues from01C9 and selected the current machine. No independent HUMAN reviewer/verdict was supplied. This is new ENVIRONMENT evidence, not another code/design review: code/binaries stay at5b537d09867948ca053cc9d023a1e3a726798016; all7 candidate hashes still match. Earlier292/292 tests/27 packaging results remain evidence from01C9, not rerun or relabeled as new tests.

Read-only checks2026-11-02: CoreSingleLanguage(Home)23H2,22631.6199,Client,x64; current tool token admin role disabled; C:/D: Fixed NTFS. Microsoft [release health](https://learn.microsoft.com/en-us/windows/release-health/status-windows-11-23h2) confirms Home/Pro23H2 ended updates2025-11-11. Current chosen target does not meet the approved serviced Windows11 client condition; M03 remains Medium/Open, no automatic OS update/downgraded gate.

Deployment trust also not satisfied: artifact/repository ancestry on D: has AuthenticatedUsers Modify (inherited at repo/artifacts); artifact parent has no deny ACE. Three other writer ACEs were redacted/not attributed. This is static ACL evidence, not a full effective-access model or proof of an exploit. Do not promote D: build outputs to an approved private runtime path. Existing C:/Users/DIABLO ancestor has no additional direct writer ACE outside current user/SYSTEM/Administrators in the checked set; proposed C:/Users/DIABLO/Nexalyt-Lab/5b537d0/collector is NOT created, staged or approved. No ACL/security/Registry/Windows setting was changed. Read-only OS metadata access is not a hardware collector.

Evidence saved under ignored artifacts/g03-preflight-20261102-01: current-machine.json and read-only-preflight.log (redacted identity, no serial/process/user inventory). Existing lab packet now specifies own-UI/worker CPU-ms, resident/private bytes/handles and passive dGPU observation, including WPF inactive baseline; no diagnostic collector/UI/native/GPU/recording run. No source/dependency/safety-policy change and no new abstraction/test. Documentation-only checkpoint preserves the exact01C9 binary candidate; source/repository/link/content/diff checks suffice here, no rebuild/new binary/ZIP is needed.

Conclusion: code/fixture review evidence retained, G03 independent sign-off PENDING, selected machine/private-deployment lab gate BLOCKED. Do not ask for native execution approval as though ready. Need an independent human decision and an explicitly resolved supported/private environment before lab composition/real Dashboard data. Selecting the current machine does not waive those conditions. No forced update/ACL fix, HR12/M03 closure, repeated review loop or Phase02.

## 01C9 Focused host security and cleanup review

Owner accepts01C8 code/fixture scope and authorizes this focused review/fix/checkpoint, NOT native execution/admin/GPU/Windows changes/Phase02. Status: code/fixture review complete; independent HUMAN G03/lab qualification remains pending. No new plan/framework/package/native import or product scope. Updated existing ADR0015 and lab packet;147 source files unchanged in inventory. Rollback via reviewed revert, never reset/delete unrelated data.

| Review surface | Result and boundary |
| --- | --- |
| Startup | Static CPU/RAM factory only after bounded provider/version/nonce Startup; guards already active before factory. No native calls in default Desktop/tests. Argument/redirection/missing marker rejection remains source-pinned. Runtime/bootstrap before Main still depends on parent/OS. Nonce is correlation, not authentication or human approval |
| File identity/deployment | Seven exact reviewed hashes + held read handles, size/inventory/reparse preflight retained. Added pure pre-I/O UNC/device-prefix/ADS/trailing-dot/space rejection to both constructors,6 new negative cases. Private LOCAL FIXED-VOLUME deployment with no untrusted writers remains an explicit precondition, not an enforced ACL/file-ID/mapped-drive guarantee. Controlled hardlink probe blocked alias writes while held, succeeded after disposal; Directory.Move of ancestor was denied on this NTFS development host. No atomic identity/security sandbox/HR12 PASS inferred |
| DLL/runtime loading | Reviewed static host/assembly graph, hashed app/deps/runtimeconfig, no dynamic plugin/loading code, no inherited profiler/startup/probing overrides, no caller args/PATH lookup. Existing4 private kernel32 imports use System32; CPU/RAM profile calls only group count/system times/physical memory, skips battery/GPU. PE is Amd64 console/asInvoker, not WPF. Framework10.0.14/RollForward Disable; installed dotnet/hostfxr/hostpolicy/coreclr signatures Valid/Microsoft. Runtime and OS remain trusted external dependencies; no automatic attestation/install/update or signed release claim |
| Process ownership | Same Process/SafeHandle retained from our own launch; no name/PID rediscovery/tree kill/replacement. AsInvoker inherits parent token, so lab parent MUST be standard/unelevated. Existing one-read/queue0 parent, bounded child inbox, deadline/EOF/idle fences unchanged. No privileged token reduction/Job/descendant guarantee |
| Cleanup/EXE lock | Found two real defects: accessed stdio not automatically closed by Process.Dispose; .NET exit-code fast path could finish our async wait before kernel termination. Fixed all3 stdio disposals and bounded kernel-signal wait on existing non-UI worker, same monotonic5s budget including500ms normal grace. Restored immediate EXE write probe after failed startup and asserted all real file/process/stdio handles closed. No sleep/retry/forced GC, no updater/delete/Windows repair. Known reproducer fixed; external OS/filter locks/kernel denial remain possible |

Causal evidence (artifacts/phase01c9-20261102-01): cleanup-before-01 built Release clean then failed BOTH focused regressions on old production code: accessed-stdio handle closure and immediate EXE write after exit23/Stop. cleanup-after-02 added explicit3-pipe disposal: handle test passed, EXE test still failed, so pipe leakage alone was NOT sufficient explanation. Runtime10.0.14 source shows exit-code acceptance before signal; cleanup-signal-03 adds actual bounded WaitForExit signal check and BOTH pass, without retry/delay/GC. This supersedes prior01C8 unknown-lock conclusion for this controlled fault. Keep all failed TRXs as evidence, do not assign blame to Defender/Windows or claim universal lock freedom. Raw fixture cleanup now also confirms signal/disposes its accessed pipes.

Identity evidence: initial identity-04 PowerShell Move-Item probe partially created a fresh scratch destination before failure; it supplies NO rename/identity conclusion. Corrected identity-05 uses Directory.Move and succeeds as an overall probe: write through hardlink denied while held, ancestor rename denied, alias write-open succeeds after guard disposal. Only newly created .tmp TXT dummy/link data was touched; preserved, never executed. No arbitrary/user directory move, ACL/Registry/security change or recording identity API. This narrow observation does not remove trusted-directory preconditions or close HR12/M03.

verify-06 full gates PASS:292/292 tests,0 failed/skipped (286 retained/strengthened +6 path cases); Release0 warnings/errors; full formatter, locked restore/audit, YAML/TOML, repository/name/secrets/manifest/scripts,17 source-policy +27 packaging regressions. Native reader source/hash B3F9EB416B3EDE9BC448CD9C9E38509BC26AA86222E7BD3EF3A01F7593383760 unchanged; only parent lifecycle source pin intentionally updated under ADR0015. No new dependency/project/config activation, delivery ZIP, shown UI, real power/native/GPU/heap/endurance trial. Full source/diff/ref/archive/worker preflight and exact reviewed paths in local logs. Post-checkpoint verification/build evidence and final7 hashes are recorded separately: commit metadata can change binaries, so do not use earlier dirty/pre-checkpoint hashes as the final candidate.

artifact-review-07 reads PE/metadata/config and hashes7 files without executing host; runtime signatures Valid/Microsoft. Own host remains an unsigned development build, not commercial distribution. No self-signed HUMAN review: assistant review assists G03; independent human sign-off/source review and a named serviced Windows11 x64 machine remain missing. Candidate is technically ready for that review and ONE separately approved CPU/RAM lab packet already specified: unelevated parent, trusted exact7 files/runtime, <=30 explicit1s requests,2s startup/read,10s idle,5s cleanup, Stop/abort on faults/unconfirmed exit/abnormal resources/dGPU wake. Actual no-dGPU-wake/native parity/real-power/OS-denial/kernel fault/heap-GC/endurance remain unverified. HR12/M03 Open; Phase02 not authorized. Do not reopen the resolved cleanup/design loop if only external review/machine/approval remains unavailable.

## 01C8 Native host startup and deployment delivery

Owner accepts01C7 and authorizes native-host development/review + fixture execution, NOT real native collection/admin/Windows changes. Preserve inactive Desktop, existing four-import source pin, HR12/M03 Open and Phase01 scope. Status: scoped implementation/fixture verification complete; native qualification BLOCKED on external review/machine/approval. Extend existing ADR0015/architecture graph rather than add another design framework. Rollback is a reviewed revert of this checkpoint, never reset/overwrite user files.

Delivery/requirement mapping:

| Requirement | Implementation/evidence |
| --- | --- |
| Actual read-only host, no fake production | New Nexalyt.CollectorHost console/asInvoker; narrow internal friend grant; static CPU/RAM-only factory after validated Startup. Shared managed ProviderId/CpuMemoryCapabilities, includeBattery=false skips battery entirely while preserving existing three-metric provider tests. No WPF/GPU/third-party package/driver/recording; original four System32-only imports and B3F9EB416B3EDE9BC448CD9C9E38509BC26AA86222E7BD3EF3A01F7593383760 pin unchanged. Desktop composition unchanged |
| Startup/fault/UI containment | Parent verifies artifacts/starts/exchanges off UI, nonce-correlated bounded Startup/Ready, child EOF receiver/watchdog BEFORE factory,2s startup/read (including initial parent verification),10s idle exit24, existing500ms grace/5s cleanup. One child/read, bounded inbox1/IPC; no polling/restart/synthetic fallback. Wrong nonce/source, missing startup/EOF, throw/hung factory and active EOF verified with fixture only; existing Dashboard timeout/cancel/power regression retained |
| Deployment/security | CollectorDeployment copies exactly7 distinct reviewed hashes, private directory ONLY7 allowlisted files, no extra runtimeconfig.dev/local hostfxr/PDB/subdirectory, each1..16MiB. Reparse/hash preflight and all7 FileShare.Read guards retained through confirmed exit/pipe drain; real SafeFileHandles observed closed after Stop. Missing/tampered/empty/oversize/unexpected input/colliding manifest/EXE-only native downgrade/source mismatch tests. Scrub inherited runtime/profiler/probing/credential environment including DOTNET_ROOT. No atomic path identity/hostile-user sandbox/signing claim |
| Resources/no unwanted GPU wake | No worker at construction/default startup, no native sampling without request, actual idle fixture exits24 and normal Stop confirms0; existing parent-loss/deadline tests retained. One bounded stdio pump/watchdog/last frame, no accumulating stderr/queue.220 sequential supplied reads + own child diagnostic, not native leak/endurance proof. Native host has no GPU query dependency by source/PE metadata; physical Advanced Optimus no-wake NOT tested |

No new external dependency or SDK/runtime install. New host lock contains project edges only; existing PackageReferences/locks unchanged in Git. Solution/strict graph/source pins/manifest updated intentionally:147 exact source files,17 policy negatives (14 retained +3 host negatives), no source/executable activation flag. Host runtimeconfig requires Microsoft.NETCore.App10.0.14/RollForward Disable, x64 console PE manifest asInvoker/uiAccess=false. Artifact-review-07 reads PE/metadata/config and hashes7 built files WITHOUT loading/running host. Managed host assembly references: System.Runtime, System.Console, Nexalyt.Contracts, Nexalyt.Modules.Telemetry. For lab, copy ONLY7 reviewed files into a new trusted directory; raw build output includes PDBs and is intentionally rejected by full-deployment preflight.

Actual verification artifacts/phase01c8-20261102-01: build-01 caught CA1861 in test assertion (fixed without suppression); focused-02 passed72/72. verify-04:281/282, verify-05:285/286 and startup-diagnostic-06:19/20 expose immediate EXE write-open denial after rejected startup/exit23, including after Stop and permissive sharing; all failed TRXs retained. Later scratch probes succeeded, but lock owner/root cause is NOT established (do not attribute to Defender or claim fixed). Refine resource test to actual contractual ownership: assert all7 held SafeFileHandles closed after normal Stop, write/delete denial during session, all7 normal-stop write probes, failed-startup non-image JSON guard release, actual exit/pipe cleanup. Immediate abnormal-exit image-file reuse is explicitly Open/unqualified, not a promised updater/delete feature; no owned lock leak is inferred away by a retry/sleep/skip. Existing fault/retirement/exit tests preserved; no gate severity lowered.

startup-08 passes20/20 deployment/startup cases. FINAL verify-09 passes286/286 total (264 retained +20 startup/deployment cases +CPU/RAM profile +friend-boundary),0 failed/skipped; Release0 warnings/errors; full formatter/locked restore/audit/YAML/TOML/source/name/secrets/script checks;17 source-policy regressions +27 packaging regressions PASS. No new full source ZIP/extraction requested or claimed. Final results-only docs receive source/diff/manifest preflight; full reviewed paths/checkpoint/ref/archive/no-leftover-worker evidence in preflight/checkpoint logs.

verify-09 fixture diagnostic after20 warmup reads then200 sequential supplied reads:25.7ms elapsed, OS CPU counter reported0.0ms at its resolution (NOT zero CPU work), private bytes8,876,032 ->10,764,288 and handles249 ->252 before final Stop/exit0. This is short startup/allocation data, not stable-state memory/GC/leak proof, WPF resources, native overhead or8h endurance. Resource bounds are retention/IPC/queue bounds, not OS total RSS/CPU caps. No hardware sensor/GPU discovery, real native host, shown UI, real SystemEvents/suspend or AppData recording was run.

Remaining gates: independent HUMAN interop/security/deployment review (implementer's review is not independent acceptance), named serviced Windows11 x64 lab/M03, trusted private path/runtime assurance/atomic identity limitations, abnormal-exit image write-unlock qualification, real power/Modern Standby, native parity and no-dGPU-wake, denied OS termination/kernel hangs, heap/GC/endurance. HR12/01E2 remains recording-only Open/blocked, no repeat HR12 research. Scoped01C8 compile/fixture delivery PASS; live/native/commercial readiness PARTIAL/BLOCKED, no Phase02. The existing supported-environment plan now contains ONE conditional lab packet: standard user, exact CPU group/time +physical RAM APIs only, <=30 requests1s apart,2s reads/10s idle/5s cleanup, operator Stop and redacted resource/semantic/no-wake criteria. Review/machine prerequisites are not supplied, so no native execution approval is requested or inferred yet.

## 01C7 Managed parent-loss and power fencing delivery

Owner asks to prioritize parent-loss/suspend then safe native-host readiness, with code/tests/checkpoint but no actual collectors/admin/Windows changes/Phase02. Implement one child-only CollectorWorker in Telemetry (141 source manifest paths, no new project/package/lock/SDK/native import), document in existing ADR0015. Source guard pins both parent transport and self-exiting worker; Desktop references/calls to CollectorWorker and self-termination elsewhere are rejected. Original WindowsSystemReader stays unchanged/hash B3F9EB416B3EDE9BC448CD9C9E38509BC26AA86222E7BD3EF3A01F7593383760; app remains inactive, no native factory/host executable/activation flag.

Worker: one independent stdin reader, one sequential consumer with capacity1 TryWrite inbox, one dedicated background monotonic watchdog checking25ms; no per-request watchdog/Thread construction or unbounded queue. Bounded indexed observation snapshot/validated wire output. EOF and work admission synchronize: no queued work starts after EOF wins; an active provider cannot hold the child alive after parent loss. Child self-exit21 for active EOF,22 deadline,23 protocol/overflow; pre-publication deadline check. Normal idle EOF completes; fatal paths intentionally skip finally and therefore must never host persistent/user-data/OS writers. Parent transport retains exit/pipe acknowledgement before cleanup success. Stop drain timeout now becomes explicit CollectorCleanupUnconfirmed I/O failure rather than an uncaught timeout/false success; retained ownership/no replacement unchanged. Universal OS/kernel/startup termination is NOT proven.

Power: conditionally subscribe to existing-framework SystemEvents BEFORE any isolated first read, never in default inactive composition. Registration failure stops without sampling, no admin fallback. Suspend/Resume synchronously retire transport/set one-way fence before at most1 Dispatcher completion; StatusChange ignored. Guard Refresh admission/queued result publication, clear current/history on stop, require new authorized session (no CPU baseline reuse/auto resume). Handle event retirement racing between UI readiness and load; stop freshness timer and detach static event on Closing/Closed. Actual callback delivery, initialization failure and real sleep/Modern Standby ordering remain lab/UI gates; injected signals/source checks are not a real suspend test.

Tests reuse existing console fixture and managed UI context (one before-dispatch hook, no extra framework):6 new cases, all258 earlier cases retained. Repeated25 actual managed-worker reads confirm one coherent source/sequence and cleanup. A synchronous blocked provider triggers the child's own250ms watchdog before parent5s timeout. Actual fixture supervisor creates exactly1 known child then exits itself without Dispose; blocked child exits21, distinguished from deadline22/failsafe99 and observed through an identity-checked held Process handle, no PID/tree kill. Fixture-only30s self-exit limits failed harness cleanup; no production descendants allowed. Two injected power cases cover idle/admitted read and duplicate transitions; the queued-UI-result case fences a completed source result before history/display publication. Existing inactive test confirms no power subscription/retirement; existing source test checks conditional registration/detach/modes/retire-before-dispatch. These do not execute the OS event or any hardware collector.

Evidence artifacts/phase01c7-20261102-01: build-01 Release0 warnings/errors; focused-02 passes26/26 (21 prior isolation cases +5 initial new ones). verify-03 passes263/263. Added meaningful queued-publication race coverage and final UI readiness/timer review; verify-04/05/07 and FINAL verify-08 pass264/264,0 failed/skipped, Release0 warnings/errors, locked restore/audit/full formatter/YAML/TOML/source/name/secrets/content/script checks (141 files),14 boundary regressions (11 retained +3 self-exit/Desktop negatives),27 packaging regressions PASS. No suppressions/skips/gate downgrade. No new ZIP/clean extraction or shown-UI/actual power subscription/native/lab/heap/endurance run claimed. Final results-only docs receive source/diff preflight. Full reviewed file list/checkpoint/clean Git/ref/old archive proof is retained in preflight/checkpoint logs; all previous/main/audit refs preserved, no merge/push or user-data deletion. Final review locks readiness at the atomic power fence and retains one confirmed LastExitCode scalar; watchdog/supervisor tests assert22/31 so bootstrap/protocol crashes cannot count as containment success.

Conclusion: managed parent-loss/deadline and simulated power/publication-fence slice PASS; full R06/native/suspend compatibility remains PARTIAL. No native-host wiring performed because ADR0015 still requires independent interop/security/deployment and startup review, plus authorized supported-client lab. Next is exact trusted native-host startup/deployment readiness review, not repeating managed/HR12 research or treating CI as human approval. M03 Medium/Open; HR12/01E2 Open/blocked only; real power/Modern Standby, startup before RunAsync, retained foreign handles/production descendants, OS denial/kernel/driver hang, RSS/CPU/heap/GC/endurance, independent reviews/native parity remain open. Present a single exact collector/machine/artifact/privilege/risk packet when ready; no Phase02.

## Overview System Information — 2026-11-21

The inactive Release UI displayed all five rows on the current machine before Live startup. Windows and CPU use local inventory. Display descriptions use a bounded local video map. CPU topology and installed memory use only validated SMBIOS cache fields. The boot volume uses fixed local DriveInfo. WPF waits up to two seconds for this one startup task, then shows the existing runtime fallback. The cache is best effort and unknown fields stay unavailable. The source guard pins the one read-only inventory file. Existing native imports and activation gates are unchanged. No physical disk, VRAM, GPU activity, or release qualification follows from this observation.

The details follow-through (`artifacts/Nexalyt-System-Details-Release-20261121`) separates Windows, CPU, display adapters, installed memory and the Windows volume from collector diagnostics. Only the existing fixed volume reader adds file system and startup free space. Page navigation consumes the startup snapshot and has no read path of its own. Storage shown here describes the logical volume.

The Overview CPU/RAM/GPU update (`artifacts/Nexalyt-Overview-Hardware-Cards-20261121`) reuses the same one-time firmware inventory and existing admitted sample. Fixtures exercised 0% and a second NVML device, separate DXCore role/memory, anonymous PDH isolation, missing fields and Stop clearing current values. No new native sensor activation, imports, polling, persistence or device mapping. CPU Live frequency, package temperature/power, individual RAM temperatures and physical correlation across GPU sources remain open.

## Read-only hardware-card follow-through — 2026-11-21

The approved hardware-cards-preview-v1 has the existing common core and a read-only card sidecar without PDH or physical storage health. The new Windows clock is a reported clock across logical processors and not effective frequency. Adapter names are read from the same handle as sensor values and omitted from recordings. DXCore optional iGPU running time is shown as busiest-engine load only for a complete, bounded, single-physical-adapter sample. Missing, reset and out-of-interval engines remain unavailable. DXCore shared memory usage is resident bytes. The one authorized current-machine run recorded eight real frames in artifacts/card-sensors-qualification-20261121/actual.json and confirmed worker exit. The DXCore iGPU branch had no matching device during this run. No 8-hour, latest supported Windows, no-wake or sensor reference qualification follows.

## Exact adapter power and optional thermal source — 2026-11-21

The worker binds PnP power solely through the DXCore adapter LUID, its display interface and the local PCI devnode. It shows the last Windows D-state and keeps NVML sensor identities independent. The optional local WMI bridge restricts reads to package temperature, package power and exact DIMM temperature channels, with duplicate/validity checks and stable DIMM aliases. No post-run native retry. Qualification artifacts/full-cards-qualification-20261121 includes the eight actual rows and PnP enumeration. LHM >=0.9.5 removed WMI. A current supported thermal publisher or separately evaluated sensor library/driver path remains a dependency for real CPU/RAM thermal values; no legacy version is recommended.

## Advanced Uninstaller UI follow-through · 08/12/2026

Owner-approved wizard/list changes preserve Live/collector APIs, lifecycle and resource guards. No new collector, hardware source, native declaration or Windows tweak. Own-app fixture and UI checks are recorded in docs/STATUS.md and artifacts/uninstaller-revo-ui-20261208; they do not qualify hardware accuracy, long-session resources or Phase01 acceptance.

## Uninstaller presentation cleanup · 08/12/2026

Friendly current-user Store names and bounded manifest PNG decoration do not change Live/sensor sources, collector APIs or resource guards. Package identity/flags and cleanup guards remain separate. Full safe 1628 pass plus final related 37 pass; read-only Store display/icon evidence in artifacts/uninstaller-display-20261208. No Windows change or real app removal; not hardware/endurance qualification.
## Review scope for optional Acer board temperatures and launch audio

The previous portable transition (71098e2) disabled the one-shot reader. Local qualification files in PCH-HM770-ReadOnly-20261122-01 match the two SHA-256 pins in AcerSensorSnapshot.cs. Proposed local-only test uses those exact two files in the installed, administrator-protected pch directory beside ui. No public redistribution, driver install, new native binding or widening of device identity. Explicit Hardware Monitor request only, standard parent, same-user UAC, existing fixed shell, Acer PHN16-71 WMI and existing running verified PawnIO + 8086:7A0C + subsystem + location + route + three valid samples. Keep timestamped readings distinct from continuous System, PCH and ACPI data. No automatic retry.

Owner approved local installation of the pinned pair and manual read. For USB DAC playback, separate optional process enumeration from sensor discovery and support manual Live startup. No audio capture, new trace source or Windows changes. No attribution without matching observations.

## Product stability review after rc.26

The owner requested adaptive resource limits, bounded Live recovery, fewer modal warnings and cross-machine compatibility. Use existing measurements only. Keep finite lab deadlines and budgets unchanged. For continuous installed monitoring use 2–6% capacity (up to 12% of one logical processor on small systems), three consecutive intervals, and a 350–448 MiB private cap scaled by known RAM. Shed presentation and optional work earlier. Keep CPU and memory accounting for all active sources. Allow up to four seconds for product overview responses, within the existing five-second freshness check. Keep bootstrap, cleanup, EOF and trust checks.

Recovery creates a fresh read-only session only after confirmed retirement. No restart of recording, benchmark, hardware load, maintenance or elevated UI. Suspend fences reads first. Declining elevation leaves basic Live. Existing privileged commands, same-account requirement and driver restrictions remain. Preserve reports locally. Only a current fatal event can interrupt the user. Qualify using supplied observations, synthetic lifecycle transitions and ReleaseReview. No publication or real sleep, load, repair or driver installation.

### rc.28 board recovery after the rc.27 trial

On one installed rc.27 system, real sleep and wake preserved the UI and broker, retired both collectors and resumed active Live with fresh collectors. The resource samples under artifacts/stability-rc27 are short observations. The initial 128 s stable window averaged 0.229% of machine CPU and 231.8 MiB private memory. A separate 75.9 s window with the board reader averaged 0.170% and 250.9 MiB. Different runs cannot isolate marginal cost. The optional reader disappeared during the second launch and delivered measured PCH and external temperatures on the third. Its original exit cause is unknown.

Keep the failure reason for the current visit even when the measurement ages out. Only leaving and revisiting the page clears the failure. A pending, cancelled, failed or unconfirmed owner still blocks replacement. The ten-second minimum since confirmed retirement applies across visits. No change to native paths, checks, read frequency, consent or other collectors. Test the gate with supplied task states. No forced hardware error on the machine.

### rc.27 recovery and compatibility

The product guard checks combined process cost. CPU pressure at 1.5% slows presentation, with recovery below 1%. Memory enters conservation at five sixths of the cap and exits below three quarters. Optional process scans and the board reader yield first. The ordinary interval can move from one to two seconds. Recording and game capture retain their sampling cadence. Unknown RAM keeps the 350 MiB limit. A high CPU interval still counts toward a hard stop even with partial helper coverage. A missing helper never contributes a fabricated reading.

Normal wake can resume a previously active product session after confirmed clean retirement. Never resume a paused session, cancelled operation or recording. A collector timeout offers manual renewal only after a confirmed terminal timeout with a drained owner. Never restart an unconfirmed child. A missing optional NVIDIA library cannot enter the signature manifest. Held digest mismatches still fail. A disconnected elevated launcher cannot receive a child receipt request intended for a different launcher. No background consent refresh.

Game relay setup has a ten-second parent budget and accepts Stop during the handshake. Latency startup has fifteen seconds including process startup. Child identity, stop, measurement and cleanup checks remain in force. Existing maintenance observation deadlines stay independent of the Windows work itself. Explicitly distinguish trial replay from measurements on other hardware.

## Single monitoring consent · owner-approved local RC

rc.25 uses three elevation entry points (administration broker, portable sensor host, Acer snapshot). The one-shot PCH reader waits between three register samples and has its own process exit watchdog. It must never be run on the UI or inside the broker. Proposal for explicit new approval: use only the existing same-user broker started with Windows consent. Permit fixed, verified installed sensor commands only. No arbitrary command, arguments, script or path supplied by the caller. Retain identity, hash, parent, endpoint, exit, duration and resource guards. Declining consent leaves basic Live, without an automatic elevation retry.

For the local Acer preview only, reuse the pinned WMI channels and HM770 module through an isolated reader. Request readings at most every 10 seconds only while Hardware Monitor is visible with Live active. Stop on leaving, pause, sleep or close. Expire old readings on all paths, no restart storm, no interference with unrelated sensors or servicing. No driver installation, new device commands, public packaging of the two private files or change to Windows settings. Validate denied/expired broker, missing sources, cancellation, UI stop and the installed preview separately.

The owner approved implementation and local trial. rc.26 pins the broker, fixed sensor deployment, reader, host entry point and packet checks. The existing same-account broker independently checks installed ACLs and embedded SHA-256 values before launching a fixed sensor mode. The host checks the parent and pipe peer. Its board mode is RC-only and checks the original Acer protocol, driver, PCI ID, location and five hashes. No new native import. The pinned module can exit its caller, so it runs in a separate SensorHost only while requested. One-second resource heartbeats are distinct from readings. Allow at least ten seconds between starts, also after retirement. Discard snapshots at sixteen seconds, or immediately on stopping. Never elevate again for sensors if consent is absent or expired.

## 1.0.8 · opt-in elevated Acer monitoring in release builds

The owner requested release-mode support, a local installed RC and no publication.
The previous private PchTrial.dll is not used, loaded or shipped. Its source used a
one-shot process exit timer. An unsuccessful PCH result also terminated the board
loop and cancelled the UI session. These are verified failure paths, not proof of
the original rc.27 exit reason. The isolated host now owns its handles and deadline.

Eligibility is staged. The standard product launch uses the existing SMBIOS
Compass_RTX hint. Only a visible, active, idle Hardware Monitor page can request the
existing broker's fixed board mode with elevated sensor consent. The host checks
Acer PHN16-71, WMI protocol, selectors and capabilities. PCH additionally requires
the exact HM770 PCI identity, location, driver/catalog/library hashes, the running
driver under Windows DriverStore and the known module hash. No alternate register,
driver install, power operation, fallback sensor label, or user-supplied library path.
The 2.2.0 API is limited to open, load, execute (identity and read_raw) and close.
No arbitrary request is forwarded over IPC. No registration or sensor request on
machines without the board hint. Other devices keep the ordinary portable path.

Keep the 96 MiB budget, 12 s read watchdog, 10 s poll interval and 16 s sample expiry.
A bad channel does not invalidate other firmware rows. Trust errors disable the PCH
channel for the process. Transient I/O uses bounded in-process backoff. An unexpected
exit after valid data permits at most one restart per visit, following confirmed exit
and full cooldown. Resource, identity and packet rejections are not retried this way.
Pause, hide, leave, benchmark, maintenance, sleep and close still retire the child.

### Packaging evidence

Supply the following external inputs in one directory using -PawnIOModulesDirectory.
Do not commit device logs, executables or the archives to the source tree.

- release.zip from https://github.com/namazso/PawnIO.Modules/releases/download/0.2.12/release_0_2_12.zip
- upstream.zip from https://codeload.github.com/namazso/PawnIO.Modules/zip/40a95f0c812b09f78e05b2d5aa4614cbcef67b0a

Verify both archive hashes and the signed module digest in package-release.ps1.
The original standalone IntelPCHThermal module is LGPL-2.1-or-later. The installer
includes its matching source, includes, build workflow and COPYING under
notices/PawnIO.Modules. It does not ship the upstream RPM toolchain. A changed
archive must be audited before any hash update. The official separate PawnIO
installer and its terms are unchanged. Reference the upstream integration guide
https://github.com/namazso/PawnIO.Modules/wiki/Using-PawnIO-Modules and
https://www.gnu.org/licenses/old-licenses/lgpl-2.1.html.
