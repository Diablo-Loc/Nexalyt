# ADR 0017 — Isolated Windows latency observation

Date: 2026-12-10. Status: owner-approved CODE/FIXTURE implementation; real ETW/UAC/installed qualification pending.

## Decision and authority

Owner approved a separate Microsoft TraceEvent-based ETW collector for DPC/ISR,
driver association and hard page fault observation, with supplied-data checks only.
This supersedes the baseline prohibition only for the concrete source below. It
is not permission to run a trace, install a driver or change Windows configuration.
Game frame diagnosis and selected-spike Windows event correlation live in Gaming
Lab. The Windows diagnostics page owns system/application events and latency.

Nexalyt.LatencyHost references Contracts only, with exact TraceEvent4.0.2. Desktop
links the fixed deployment verifier, not the helper assembly or its dependencies.
The ordinary UI stays asInvoker. The latency helper disables .NET startup hooks
in its runtime configuration; the protected app-relative runtime remains pinned. An explicit Measure action pauses and drains
Nexalyt Live/sensor helpers before requesting same-account UAC for one fixed,
installed helper. No automatic measurement, analysis, log read, restart or resume. Opening/loading
the diagnostics page or changing tabs leaves it in Chưa kiểm tra until an explicit
action; repeat analysis of existing data is also a separate button. Busy maintenance,
recording or game capture blocks admission. No Google request or AI data expansion.

## Dependency and native review

TraceEvent4.0.2 from nuget.org declares MIT. SHA512 in the committed lock is
HW3sc0BS/snPlvvdtXWu7YloANo1dXbTb0vOqDXKvmCl7Xg1fGwEtKIjSKfE56PG+GvMD1Mvy2v+DjTMauKwwQ==.
The effective net10 lock additionally contains Microsoft.Diagnostics.NETCore.Client
0.2.661903, Microsoft.Extensions.Logging.Abstractions8.0.3,
Microsoft.Extensions.DependencyInjection.Abstractions8.0.2 and
System.Reflection.TypeExtensions4.7.0 (Microsoft MIT components). Framework
provided dependencies remain on the pinned10.0.15 runtime; no SDK/runtime update.
TraceEvent's FastSerialization assembly shares its package provenance/license.

The package includes KernelTraceControl/msdia native DLLs and Dia2/TraceRelogger
COM interop assets. Build/buildTransitive imports are excluded; distribution uses
an exact eleven-file managed helper catalog and excludes all those optional
native/interop assets. No symbols, symbol server, relogger, stacks or dumps.
No proprietary Resplendence LatencyMon executable/driver is embedded.

Upstream TraceEventSession.Stop resets global CPU sampling and heap tracing
settings, so its controller is deliberately NOT used. Three new fixed x64
System32 declarations are reviewed in LatencySessionLease: StartTraceW,
ControlTraceW, GetNamedPipeServerProcessId. Start/query/stop take only a unique
Nexalyt-Latency nonce name and the held returned native session handle. No
NT Kernel Logger takeover, attach, stop-by-name fallback, global sampling change,
foreign process/session termination or device/registry/service configuration.
The120-byte x64 EVENT_TRACE_PROPERTIES layout and fixed offsets are fixture-tested.
Wnode.Guid is the unique nonce GUID, never SystemTraceControlGuid, as required
for a private SYSTEM_LOGGER_MODE session.
Windows10build19041+ and at most256 logical processors are admitted initially.

Primary sources: [TraceEvent package](https://www.nuget.org/packages/Microsoft.Diagnostics.Tracing.TraceEvent/4.0.2),
[tagged controller source](https://github.com/microsoft/perfview/blob/v4.0.2/src/TraceEvent/TraceEventSession.cs),
[MIT license](https://github.com/microsoft/perfview/blob/v4.0.2/LICENSE.TXT),
[Windows DPC contract](https://learn.microsoft.com/en-us/windows/win32/etw/dpc),
[LatencyMon interrupt-to-process definition](https://www.resplendence.com/latencymon_interrupt2process).

## Session, transport and privacy

Protected Program Files root, ancestor owner/writer ACL/reparse validation,
protected manifest SHA256, held UI/helper payload streams and exact helper path.
The helper verifies parent PID/start time/path and named-pipe server PID. UI
verifies the held child PID on a current-user-only random nonce pipe. No arbitrary
commands or path arguments. The protocol permits start and cancel only. Reports
are length-framed96KiB/schema/nonce/count/name/finite-value validated, including
unknown-field rejection. Basenames/PIDs/counts/durations only; no file paths,
command lines, addresses, raw ETW payloads, persistent ETL or recording/export/API.

Kernel event flags are DPC/ISR/image/process/thread/hard faults only, plus
NO_SYSCONFIG to suppress unrelated system configuration rundown. Buffers64KiB,
initial64/max512 (4/32MiB); capture30seconds,1million accepted events,
4096 map/aggregate entries, output128 modules/128 process instances/256 CPUs.
Limits/truncation, invalid events, lost events/buffers and unknown attribution
remain visible. Guard observes held UI+helper CPU2percent over3half-second
intervals, helper private96MiB and combined350MiB. Other Nexalyt measurement
helpers must have confirmed cleanup before admission. This is a stop guard,
not proof of normal performance or complete system CPU accounting.

Cancellation after ready sends one byte and retains the partial result and cleanup
receipt. Timeout/disconnect closes only the owned pipe, which requests helper
retirement. Helper stops only its own session and drains the reader before exit;
UI retains helper/deployment ownership until normal exit. A capture clock outside
the40-second report envelope (e.g. a long suspended process) is rejected after
cleanup; duration is never clamped into a fabricated acceptable measurement. A failed stop is retried
only for that held session, with visible waiting, not a success/forced kill. There
is no claim that a native hang always finishes within a fixed deadline. Close,
power transition, malformed report, resource limit, event loss and PID reuse are
explicit cases. Real stop/drain/UAC/parent-death behavior remains unqualified.

## Measurement semantics and qualification

DPC/ISR milliseconds are converted to microseconds; module association needs a
currently loaded nonoverlapping kernel image range. Unload/reuse removes old
mapping. Hard faults require thread/process identity; reused PIDs receive separate
instances, exited process totals remain. Unmapped events stay unknown. Summed
execution may overlap/nest and is never CPU utilization. Hard page faults do not
mean defective RAM. DPC/ISR is NOT LatencyMon interrupt-to-process, input lag,
SMI/IPI/CPU-stall measurement or a universal FPS/audio suitability verdict.

Supplied-event, fake-native/session-ABI, bounded framed-stream and inactive WPF
fixtures qualify code paths only. No real source, Event Viewer read, UAC, CUA,
Windows mutation, driver install or Program Files update is performed in this
implementation turn. Installed real-source/resource/accuracy/multi-DPI tests need
separate explicit scope. Human redistribution/legal sign-off remains separate.

## Owner-approved depth extension · 2026-12-11 · CODE/FIXTURE

Owner requests human-readable conclusions, shared-time correlation, wider logs,
and in-app handling routes; actual UI redesign waits for mockup selection. This
extends the approved helper's managed read-only metadata scope, not real activation.
No dependency, project, native declaration, ETW keyword or privilege was added.

Schema2 retains at most40 one-second activity bins: DPC/ISR counts/maxima and a
representative peak driver, hard faults and the top observed PID/ETW instance.
CPU process activity is sampled separately every2seconds using managed Process
query APIs, max512 successful observations/cooperative200ms admission budget per sweep and at most8 retained
positive-CPU rows per interval/128 rows per report. PID+creation-time/name identity,
independent creation-time revalidation, monotonic deltas, capacity normalization,
missing/reset/gap checks and explicit partial ranking prevent cross-PID attribution.
Every enumerated Process is disposed, including unread ones. At most one CPU
read task is owned; it never blocks the ETW stop/resource-monitor loop. On close,
ETW stops first, then that task is drained before helper exit. An in-flight OS
query is not claimed hard-cancellable; late results are omitted and marked partial. No command line,
user/account/SID, executable path, memory content, domain/IP or process control.
The existing combined resource guard includes this helper's sampling cost. Actual
overhead/coverage remains unqualified; 'highest observed CPU' is not global blame.

Wire remains96KiB. Row truncation is explicit and does not alter global totals.
Schema1 remains aggregate-only; no invented timeline. Capture elapsed runs from
the pre-start anchor through confirmed own-session stop, excluding reader drain.
UTC/monotonic drift is checked repeatedly and at completion; detected clock jumps
suppress the UTC timeline. ETW/Windows clocks are not claimed calibrated. Nearby
logs in ±2seconds are contextual evidence, never proof of causality. Process CPU keeps its actual averaging window;
overlap is labelled, not presented as instantaneous per-second CPU. Retained
Live CPU/RAM is reused only when measured, valid and inside the same time bin;
Live stays paused during ETW and stale values are never treated as simultaneous.

Windows metadata channels now fixed to System, Application,
Microsoft-Windows-TaskScheduler/Operational and
Microsoft-Windows-WindowsUpdateClient/Operational. Additional groups: SCM failures,
DNS timeout1014, Update failure20 and Operational error-level Update events,
TaskScheduler101/103. Selected optional service/task subject is projected to a
bounded leaf hint and an opaque SHA256 grouping key of the full resource name;
raw paths are not retained. Equal leaves in different task folders are not merged.
The hint/key is never an executable or action target. Different subjects stay
separate groups; leaf hints are not sufficient identity for changing a task.
No Security channel, arbitrary XPath/channel, rendered messages, full payload,
dumps, URLs, commands or log enabling/clearing. Presets1/7/30days, max500 per
channel/2000 overall, existing8second deadline; disabled/missing/denied channels
remain partial, no elevation or retry fallback. One-row lookahead distinguishes
an exact-cap result from genuine truncation. Available presets are backend only
until the owner selects the UI; ordinary button keeps default7days.

Conclusion/action/timeline models use only admitted local evidence. They link to
existing Overview, Hardware, Windows tools, Services/Tasks and app management;
navigation never automatically performs the proposed operation. All existing
confirm/readback/recovery guards remain. CPU/RAM detailed monitoring, repair,
startup management and game frame diagnosis are not reimplemented here. Existing
XAML layout/styles are untouched pending owner choice; event-to-model plumbing
and action dispatch are backend changes only. No automatic AI upload/API call.
The existing optional chat still previews selected Windows finding metadata for
explicit consent; the new ETW/CPU/timeline report is not added to its context.

Source references: [scheduled task troubleshooting](https://learn.microsoft.com/en-us/troubleshoot/windows-server/system-management-components/troubleshoot-scheduled-tasks-not-running),
[Update troubleshooting](https://learn.microsoft.com/en-us/troubleshoot/windows-server/deployment/troubleshoot-windows-server-update-guidance),
[DNS timeout behavior](https://learn.microsoft.com/en-us/troubleshoot/windows-server/networking/dns-client-resolution-timeouts).
Real installed ETW/log/CPU observation and UI/DPI review remain separately pending.


## 2026-12-11 UI assessment and per-channel coverage review

Owner selected the compact arc UI and requested avoiding unnecessary source
dependencies. Windows event conclusions now stand independently of Live/CPU/RAM
and the optional latency session. Green means no supported issue in the completed,
fresh System/Application query window, never full machine health. Missing or
clipped optional operational channels remain separately reported; they do not
invalidate completed core channels. Missing core channels, failed refresh,
invalid/stale windows stay unknown. Positive recorded findings remain visible.

The fixed reader now returns four typed per-channel completion flags and marks
skipped invalid metadata incomplete. Reviewed source SHA256 changed from
0EC8E522B8258C81DADF7BDB80C4EBBBFBE0A8F43C9EBEE5F07937C8D030567C to 71398D900D167B1FB7075F3BEFA03EFD93CAE3B141DD572F5FB4FC50E741F939 (canonical LF).
Four channel names, selected fields, filters, 500/channel, 8s, ordinary token,
cancellation, no enable/clear/elevation/remote/payload access are unchanged.
Both boundary pins updated for this explicit status-accounting-only change.
Code/fixtures only; no actual Windows event read or ETW session is qualified here.

## 2026-12-11 installed read-only qualification scope

Owner explicitly authorized updating the actual install and real ETW/resource/
stop/close/DPI checks. This supersedes the earlier CODE/FIXTURE activation limit
only for these finite read-only trials. rc.37 and rc.38 produced full30s and
operator-cancelled reports with own-session stop validated before presentation.
Latest evidence and exact limits: PROJECT_STATUS and artifacts/diagnostics-installed-rc38-20261211.
No source binding, session controller, trust boundary or resource guard changed.
No driver installation, repairs/tweaks, Windows display setting change, foreign
trace manipulation or Google upload. Native collection accuracy parity, actual
mixed-DPI monitor migration and endurance remain separate qualification.

## 2026-12-11 bounded long-capture extension

Owner requested reference comparison, longer measurements and real stop/close/DPI,
with guards unchanged; separately allowed only the already installed signed
LatencyMon7.31/rspLLL driver for a local reference measurement. No driver update,
new installation, OS settings/security change or third-party redistribution.

The authenticated five-byte start command accepts only30/120/300seconds. Both
UI and helper validate these presets; the helper rejects invalid input before
trace start. Schema3 carries requested duration and1/4/10second bucket width;
legacy1/2 remain30seconds. Duration completion is relative to the selected preset,
not30seconds. Report length96KiB, event1M, maps4096, timeline40, CPU rows128,
resource500ms/CPU2%x3/private350MiB/helper96MiB and ETW4/32MiB buffers unchanged.
Read deadline is preset+15s, cancellation/EOF and retained own-session cleanup
unchanged. No added/repurposed native API, source registration or global control.

Long CPU presentation retains up to4 representative measured averaging windows
per time bucket, within128 rows, disclosing omitted samples. It does not average
those peaks over the bucket or infer a global culprit. Later samples can appear
throughout the selected interval. Selected-bin UTC/log correlation uses the real
bucket span. Peak DPC/ISR and global counts retain every accepted event regardless
of time-bucket grouping. Resource/event/loss guards can still end early with an
explicit partial result; no automatic restart or bound increase.

Exact old/new canonical source pins and review:
artifacts/diagnostics-long-reference-20261211/boundary-duration-review.json.
Source and fixture verification precede installed/native trials; reference
agreement, actual long runs and combined close are not inferred from fixtures.
The machine has one screen/same DPI, so actual mixed-DPI migration remains an
environment-dependent test; Windows display settings will not be changed.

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
Focused checks and supplied-data render review precede final full gate/deployment.

## Optional latency chat transport review · 2026-12-11

Owner explicitly requested the floating Gemini interpretation of latency reports.
This supersedes the original no-AI-expansion wording only for the projected
latency context and explicit Send flow above. Same fixed transport, no executable
tools/new host/effect/auto request. Additional24KiB evidence cap rejects before
HTTP. Exact old/new source pins, outgoing projection and unchanged bounds are in
artifacts/diagnostics-isr-comparison-20261211/gemini-latency-boundary-review.json.
The earlier gate correctly rejected unreviewed prompt-source drift; its log is
retained. No key readout or actual Google request is used for qualification.

## Owner-expanded Windows evidence and hardware diagnostics · 2026-12-11

The current owner explicitly authorizes user-initiated Windows evidence reads,
local report files, own isolated CPU/RAM/GPU/new-file disk tests, and safe bounded
actual qualification. Exact implementation/ABI/privacy/worker/thermal/budget and
limitations are recorded in [DIAGNOSTICS-DEPTH.md](../DIAGNOSTICS-DEPTH.md).
This expansion does not authorize automatic high load, missing-temperature
workarounds, servicing termination, Windows changes or public deployment. Existing
ETW measurement definitions and uncertainty remain; no event class is removed or
scaled to force LatencyMon agreement. New System32 imports are confined to the
owned D3D workload; fixed CIM child remains ordinary-user. Native source revisions
and original failed read receipts are preserved in the private depth audit.

## 11Dec2026 actual initial-QPC validation follow-up

Same-ETL Microsoft WPA comparison found one DPC completion with initial QPC0;
TraceEvent produced elapsed time since trace start. Validate positive first8-byte
QPC before decoding duration for all existing DPC and ISR subscriptions; count
invalid record,retain incomplete status,no timing normalization. No API/dependency,
privilege,session ownership,guard or stop/drain changes. NativeBoundary canonical
source pin changed only after this exact diff review; local old/new hash receipt
in diagnostics-qualification-20261211-01/interrupt-start-review.json. See
[actual comparison and limits](../DIAGNOSTICS-DEPTH.md).
