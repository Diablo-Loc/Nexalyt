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
