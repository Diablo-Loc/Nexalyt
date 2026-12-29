# Gaming Lab event correlation

Opt-in for a benchmark only. No tracing at startup, on tab navigation or for old
files. No injection, stack walking, raw paths, window titles or driver install.
Keep independent Diagnostics locked out while benchmarking. Use installed,
catalog-verified LatencyHost via its authenticated owner-only channel. An
explicit command requests a bounded kernel session, at most 300 seconds.
Keep normal session flags unchanged. Add DiskIO and DiskIOInit only for this
mode. Join initiation to completion by request identity within this trace.
Keep timestamps in QPC. Retain bounded peaks and disclose missing coverage.
Never infer causation from overlap. Never stop a foreign session.

Read-only foreground PID (GetForegroundWindow, GetWindowThreadProcessId)
and local SCM enumeration (OpenSCManagerW, EnumServicesStatusExW,
CloseServiceHandle) use fixed System32 imports, no service control.
A shared PID does not imply a specific service was active. Task Scheduler
events are optional, read locally with time and count bounds, never enable
a channel. No configuration change. No test starts ETW or requests UAC.
Persist bounded local evidence only on explicit benchmark save. Send Gemini
numeric aggregates and categories only when asked. No names, PIDs, paths,
absolute times or raw events. Preserve setup and helper trust checks.

## Evidence limits

- Anchor TraceEvent relative milliseconds to the initial QPC of a valid
  interrupt plus its elapsed time. Align with PresentMon on the same QPC
  clock. Ignore unanchored events. Reject traces reporting lost events,
  lost buffers, discontinuous clocks or unconfirmed session cleanup.
- Disk requests use the [initiation](https://learn.microsoft.com/en-us/windows/win32/etw/diskio-typegroup2)
  and [completion](https://learn.microsoft.com/en-us/windows/win32/etw/diskio-typegroup1)
  records. Match request pointer, operation type and a surviving process
  instance. Never expose the request pointer or read file names.
- Retain a peak per 100 ms per category, at least 0.1 ms for interrupts,
  1 ms for other sources. Retain up to 480 events across categories.
  Aggregation is limited to 4,096 buckets and 4,096 outstanding requests.
  Existing 96 KiB protocol limit still applies. Peak selection is lossy.
  No hit establishes neither absence nor causality. Adjacent frames use
  half-open intervals and a shared operation counts as one observed peak.
- Foreground is sampled at approximately 125 ms. Never infer a specific key.
  Local SCM status is sampled approximately every 3 seconds. A mapping
  requires matching service lists and process creation time on both sides.
  Only the first three names of a shared host are displayed. A service
  association describes the host, not the service issuing the request.
- Task Scheduler start and finish observations depend on an already enabled
  local Operational log. The UTC conversion includes the benchmark timing
  uncertainty. Stop at 96 entries or a one-second reading budget between reads.
- Resource guard includes UI and helper CPU and memory in the existing
  latency budget. Game and relay are separate. Independent Diagnostics cannot
  start during capture. No automatic collection on opening an archive.
  Old sessions, unsupported sources and cancelled consent do not acquire
  synthetic data. Session files with tracing can contain sensitive local names.

## Private qualification

Measure one minute with tracing, then repeat the same scene without tracing
to assess overhead. Include a deliberate window switch and a manual stop.
Inspect captured peaks, timestamps, process attribution, stop status, loss
and any gaps. Check save/reopen, no stale panel, no leftover helper/ETW
session, Live continuity and CPU/memory before, during and after. For driver
or I/O attribution, cross-check retained event intervals with an independent
reference recording before claiming hardware qualification.
