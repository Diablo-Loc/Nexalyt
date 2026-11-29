# ADR0016 — portable product sensors and distribution correction

## Stable transport correction · 29/11/2026

A bounded installed-UI trace exposed asynchronous byte-at-a-time frame reading through
BufferedStream. Replace only framing with a 16KiB input buffer and the existing bounded
96KiB frame buffer. Fragmented UTF-8 and multiple frames per read are preserved exactly;
partial EOF, oversize and cancellation fail explicitly. The caller retains its whole-frame
8s deadline, mutual pipe identity, held deployment hashes, sequence/QPC/CPU/elevation and
freshness validation, sample publication and owned-process retirement. No source cadence,
native API, guard threshold, security permission or GPU mapping is changed. Tests cover
1/7/16384-byte fragmentation, coalescing, exact maximum/overflow/truncation, cancellation
with prefetched data and bounded underlying reads. This removes a concrete avoidable cost;
the original second-Windows CPU report contained no stacks, so it does not establish that
this method explains every reported CPU stop. Preserve that limitation in the handoff.

The reviewed canonical PortableSensorSession source SHA256 is
E26907FE913E03D22F2F490C4676D01CC6BAF1D766BB25DE689B4D475EE21F51.
The implementation authority is the owner's sensor/benchmark correction and explicit
Stable release direction. No driver install, raw sector access or protection bypass.

## Coverage hardening follow-up · 29/11/2026

Keep the pinned, unmodified LHM0.9.6 dependency and fixed hardware classes. Open the
empty Computer first, then enable CPU/GPU/storage/battery/motherboard/memory separately
on one background initialization task. No concurrent polling/Close against that task.
Discovery sends explicit empty Starting frames (actual process CPU/memory/QPC) each
second;30second total deadline contains stuck discovery through owned process exit.
The normal8second read deadline,192MiB helper/combined resource guards, mutual pipe
identity, catalog and retirement checks remain. After completion, fixed failed-group
codes make partial source failures visible without raw exceptions/identifiers in the
optional reviewed report. This is not a per-channel acquisition-time guarantee.

Polling omits values on failed Update, continues healthy subhardware and bounds depth,
device count and raw per-root quota before existing fair256-row normalization. Exact
long interface identities become SHA256-based device keys preserving their class;
overlong original channel IDs are omitted from RawId, not truncated into collisions.
No driver install, controller writes, unsafe bus probe, security/ACL bypass or guessed
CPU topology was added. Tests reference the actual helper through an assembly alias
and in-memory IHardware/ISensor implementations; no Computer/driver is opened there.

Overview standalone LHM GPU sources use only their exact device group. Their readings
are not fused with Windows/NVML names/ordinals, chart adapters or Gaming Lab evidence.
Native NVIDIA remains preferred. Extra GPU watts lack a verified board reference and
stay N/A. Some Intel engine loads/temperature, board fan/voltage and DIMM thermals may
remain unavailable; no invented values or universal hardware claim.

Reference review: [CapFrameX sensor service](https://github.com/CXWorld/CapFrameX/blob/master/source/CapFrameX.Sensor/SensorService.cs)
also enables existing LHM groups after Open; implementation here is original scoped
isolation, not imported CapFrameX code. [Pinned Computer implementation](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/3d331e3370efb858411f19511373eff65a218701/LibreHardwareMonitorLib/Hardware/Computer.cs)
and IntelIntegratedGpu identifiers justify the lifecycle/identity corrections.
[HWiNFO license](https://www.hwinfo.com/files/license.pdf) requires explicit permission
for bundling; [HWMonitor](https://www.cpuid.com/softwares/hwmonitor.html) describes its
own chip-specific coverage. Neither proprietary application/SDK is bundled or copied.

Owner direction28Nov2026 authorizes repairing the sensor package for other computers,
preserving guards, including required components and a real app icon, and verifying
the installed product. This is implementation authority, not universal compatibility,
driver-install approval on the owner's current Windows, public release or legal sign-off.

The rc.1 package depended on laboratory-specific Windows/NVIDIA DLL hashes and omitted
optional CPU/DIMM helper prerequisites. Its final basic-mode launch did not qualify
advanced sensors. rc.1 is held from distribution; prior receipts remain historical.

## Owner automatic-start clarification29Nov2026 (supersedes manual activation below)

Sensors must start automatically on ordinary app launch, with no separate enable or
component-install controls in Hardware Monitor. The integrated Setup hardware-monitoring
component is selected by default and explicitly disclosed on the component/notes pages;
the user can decline it. Only that consented Setup role can invoke the exact official
PawnIO installer with documented -install -silent arguments, retaining its exit/restart
code and never forcing a reboot. Existing2.2.0/newer component registrations are retained.
No driver install/upgrade is run on the owner's current Windows without concrete scope
approval. Test controllers must deselect sensors until such approval is granted.

The ordinary UI automatically launches the separately catalogued elevated sensor host;
Windows UAC remains mandatory when required, and cancellation leaves basic Live active.
No task scheduler/UAC bypass, background Windows service or elevated main UI is added.
CapFrameX's inspected upstream uses requireAdministrator for its main app and a
custom LHM/PawnIO layer. Nexalyt adopts automatic sensor initialization without copying
its driver replacement/legacy-service removal logic. References:
[CapFrameX manifest](https://github.com/CXWorld/CapFrameX/blob/master/source/CapFrameX/app.manifest),
[sensor composition](https://github.com/CXWorld/CapFrameX/blob/master/source/CapFrameX.Sensor/SensorService.cs),
[official driver switches](https://github.com/microsoft/winget-pkgs/blob/master/manifests/n/namazso/PawnIO/2.2.0/namazso.PawnIO.installer.yaml).

The pipe server retains CurrentUserOnly ACL. The client uses kernel server-PID/path
authentication rather than token-owner equality: elevated and medium-integrity tokens
can have different owner SIDs. No data/hardware read occurs before mutual peer checks.
Library-open errors are transmitted only as bounded exception-type identifiers, never
raw messages, paths or sensor data marked successful. NVML admission additionally
accepts a valid Microsoft WHQL catalog signature only with signed NVIDIA company metadata.
Setup failure/rollback and each actual sensor failure remain in artifact evidence.

## Boundaries

- The original seven-file CPU/RAM/Windows worker remains isolated and unchanged.
- System32 dxcore/powrprof/NVML are admitted per installed machine: protected paths,
  owner/writer/reparse checks, held read-only files, Windows Authenticode Valid status
  and exact Microsoft/NVIDIA publisher, then matching actual SHA256. Fixed noninteractive
  Windows PowerShell verifies only those three names,8s/1024-character bound. Failure
  excludes optional libraries and never bypasses trust. No machine hashes are shipped.
- A separate Nexalyt.SensorHost contains unmodified LibreHardwareMonitorLib0.9.6 and
  locked transitive dependencies. No third-party sensor library loads into the UI or
  original worker. Product builds embed an exact complete helper-file catalog; UI holds
  and verifies each file/path before launch. No arbitrary dependency probing/subfolders.
- CPU/GPU/storage/battery reads use detected hardware, not a model/board whitelist or
  fixed core count. The automatic elevated helper additionally enables motherboard
  and memory access through the installed component; UI remains ordinary-user.
  It never sets fan, clock, voltage, power-plan or security controls. Network,
  external controllers and PSU polling are excluded. Existing sources retain their
  responsibilities. Upstream low-level hardware access remains a compatibility
  risk; do not claim every sensor exists or safe operation on every topology.
- New helper uses exactly two kernel32 imports: process-local SetDefaultDllDirectories
  (APPLICATION_DIR|SYSTEM32 only; no current-directory/PATH probing), and GetNamedPipeServerProcessId with
  SafePipeHandle/out uint and BOOL marshalling. UI reuses existing peer-client PID API.
  Current-user-only GUID pipe and mutual process/path checks, bounded JSON96KiB,
  maximum256 sensors, finite units/ranges, exact sequence/source QPC/CPU monotonicity,
  4s presentation freshness,8s frame timeout,192MiB helper ceiling. Source sample time
  never comes from UI receipt. Original combined350MiB/CPU/cleanup guards remain;
  helper resources join the existing optional-CPU resource slot, not a second guard.
  Sensor statistics reuse the existing implementation, bounded to256 new plus64 prior keys.
- Close/Pause/power transitions cancel the pipe and await owned process exit. Only
  the exact held sensor helper may be terminated after5s, then kernel exit checked;
  forced/unconfirmed cleanup is an error and unconfirmed cleanup blocks reuse/Close.
  No process-name/tree killing, automatic retry or cleanup success based on UI exit.
- GPU rows from the external library keep their device/source identity separately;
  no name/index heuristic attaches them to a Gaming adapter or overwrites LUID-mapped
  existing GPU samples. CPU package selection rejects multiple physical CPUs/ambiguous
  package/core rails. Missing/zero/stale remain distinct. No benchmark/capture changes.
- Official PawnIO2.2.0 installer is redistributed unchanged, SHA256
  1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032,
  Authenticode namazso.eu verified. Only the explicitly disclosed selected Setup task
  may invoke its documented silent install; the normal app never installs a driver.
  Never change its ACL, silently restart, force-kill it or uninstall a shared driver.
- Support exports optional fixed deployment/source states, counts and elevation with
  existing reviewed metadata; no raw exceptions, paths, credentials, serials or PIDs.
  ZIP/export/mailto is not an email delivery receipt. No online backend is fabricated.
- Original seven-size32-bit alpha Nexalyt N icon is generated from repo-native drawing
  primitives; EXE/WPF/Setup use the same asset. Exact ICO asset is source-policy admitted,
  not a general exemption for binaries.

## Dependency provenance and terms

LibreHardwareMonitorLib0.9.6 official NuGet repository commit
3d331e3370efb858411f19511373eff65a218701, MPL2.0, unmodified. New host references
that package only; all resolved dependencies and hashes are in packages.lock.json.
BlackSharp.Core1.0.7, DiskInfoToolkit1.1.2 and RAMSPDToolkit-NDD1.4.2 are MPL2.0;
HidSharp2.6.4 is Apache2.0; Mono.Posix.NETStandard1.0.0 uses the official Mono
license linked by its package; Microsoft packages use their packaged MIT notices.
Retain exact upstream licenses/copyright and source-availability links in installer
notices. PawnIO official binary installer redistribution is permitted under its
official binary terms; do not relicense it as GPL-source edition or copy driver files.

Sources: [LHM0.9.6](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/tree/3d331e3370efb858411f19511373eff65a218701),
[NuGet](https://www.nuget.org/packages/LibreHardwareMonitorLib/0.9.6),
[PawnIO2.2.0](https://github.com/namazso/PawnIO.Setup/releases/tag/2.2.0),
[PawnIO terms distinction](https://github.com/namazso/PawnIO.Modules/wiki/Using-PawnIO-Modules).

Fixtures establish framing/admission/selection semantics. Actual installer, normal
and consented elevated sensor runs, cleanup, report export and another physical
machine must be reported individually; none follows merely from successful build.

## Actual frame correction29Nov2026

Installed candidate04 reached the automatic host but rejected a frame. A scoped UI-only
diagnostic delta identified DuplicateIdentity, preserving the receiver guard. Upstream
IDs can collide across differently named sensor channels. The host now derives a stable
SHA256 identity from device/upstream-ID/kind/name and retains the original ID as provenance.
Exact duplicate readings collapse with Partial; conflicting same-identity values are
omitted, never averaged or chosen arbitrarily. Invalid numeric readings become missing;
Control channels remain excluded. Device round-robin,256-channel/96KiB limits and strict
receiver identity/range/timing checks remain. Units cover all read-only upstream kinds,
including signed voltage/current rails. CPU package selection understands upstream Intel
and AMD names, rejects ambiguous/multiple packages and attributes the actual source in
Diagnostics rather than labelling every CPU temperature Intel DTS.

79 focused managed tests pass,0 skipped, including normalization, signed-library trust,
AMD fixtures, stale/invalid data, Diagnostics and support privacy. This is not installed
sensor success: candidate04 and its diagnostic delta remain failed evidence. The corrected
full installer must be verified separately; no driver was installed/upgraded by these trials.

## GPU/RAM portability follow-up29Nov2026

The owner requests completing missing GPU/RAM sources. Add only fixed System32 nvapi64.dll
to the existing signature/held-byte admission (NVIDIA direct or valid Microsoft WHQL with
NVIDIA company metadata), then propagate its exact run digest through the cleared owned
worker environment. CollectorDeployment holds and verifies it for the worker lifetime;
the reader independently verifies matching bytes before resolving the existing imports.
No new P/Invoke or DLL search directory, mutable sidecar or machine-specific digest for
the public portable path. Collector library allowlist grows from5 to6 exact fixed names.

Public NvAPI_GPU_GetThermalSettings V2 reuses the existing68-byte/3-sensor layout and
finite range/target validation. Match NVML/NVAPI by domain0 plus exact PCI bus/slot,
packed device/vendor and subsystem; reject zero/ambiguous/mismatched handles, never join
by name/index. Each admitted NVIDIA adapter keeps its own paired initialize/unload
reference and LUID; domains not represented by NVAPI's existing binding remain excluded.
Private hotspot/voltage layouts remain restricted to the historical qualified hardware
and digest; the general path never widens undocumented calls to other boards.

RAM already uses LHM's bundled RAMSPDToolkit/PawnIO detection. Reuse its actual DIMM
temperature channel0 in the existing Home module-temperature list, excluding SPD thermal
limits/resolution and ambiguous modules. Fixed memory state codes distinguish startup,
bus unavailable, bus-without-module, module-without-temperature and valid readings.
They disclose inability to read, not absence of a physical sensor. No additional raw
SMBus scan, EEPROM write, WMI collector, port probing or machine-specific fallback is
introduced. Per-module timing/thermal behavior remains dependent on the upstream source;
fixture projection is not physical DIMM qualification. Fixed states may be included in
the already optional reviewed support metadata, without bus addresses or serials.

References: [NVIDIA public API header](https://github.com/NVIDIA/nvapi/blob/main/nvapi.h),
[frozen LHM memory implementation](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/tree/3d331e3370efb858411f19511373eff65a218701/LibreHardwareMonitorLib/Hardware/Memory),
[frozen toolkit bus detection](https://github.com/Blacktempel/RAMSPDToolkit/blob/3b47b960e0830fef344624ad5e389675d5f0a1ce/RAMSPDToolkit/I2CSMBus/SMBusManager.cs).

Installed GPU/RAM candidate01/source21cb8a4 verifies518 files and retained preferences;
driver task deselected. Actual Home shows DIMM #0 and #2 temperatures56.3/55.8°C;
the source labels are not verified physical slots. Separate LHM GPU rows show core55°C,
hotspot64.34°C and junction76°C. Home's original GPU thermal source is still unavailable,
so no cross-source name join is used to hide that gap. These observed samples are not
calibrated accuracy proof, AMD/multi-GPU qualification or universal hardware support.

An observed590W peak in the extra LHM GPU power source lacks board-limit verification.
The follow-up omits that extra wattage with GpuPowerReferenceUnavailable rather than
certifying it with a generic3000W envelope. The original board-limit-checked NVML power
source remains in use. Clear the library's unused day-long history after each poll;
Nexalyt's bounded chart/statistics retain their existing responsibilities. Fixed optional
support codes distinguish public-NVAPI integrity, initialization, PCI mapping and read
failure; no raw hardware identifiers or native error text enter reports.55 focused
tests pass after this follow-up. The next full installed package must verify these changes.

### Adapter-qualified temperature contract correction

The public thermal request now initializes capacity3 as in the pinned working LHM
implementation. A second concrete integration defect rejected NvidiaNvapiCoreTemperature
when it carried a validated nonzero AdapterLuid: that existing kind was absent from the
contract's exact LUID-kind allowlist. Add only that kind, preserving nonzero and all other
identity/range checks. A supplied native-reader regression retains55°C with its LUID;
another regression carries it through the actual Overview ViewModel when no NVML
temperature row exists. Gaming's existing verified-adapter projection accepts the same
NVAPI reading; no new sample, capture setting or cross-adapter join is added.

Candidate05/source7a3b601 is installed with all518 hashes and preferences verified,
SHA256 AD6CDB9AB823F1E89A1DFAE8680387A1C90A504FC75DF3B56243696B9EDBE2E4.
Actual Home shows CPU temperature/power/core clock, GPU temperature50–54°C and two
module RAM temperatures around55–57°C in the observed short run. Extra LHM GPU power
is withheld without a verified board limit; original checked NVML power remains.
Pause confirmed both helpers gone and current CPU/GPU/RAM temperatures cleared;
Resume starts a fresh source session. These are current-machine readings, not calibrated
accuracy, other-machine or long-run qualification. Original failing candidates retained.

The relevant165-test suite and28-test native/Overview follow-up pass,0 skipped (overlap,
not193 unique tests). An expanded run initially found3 outdated History UI-test casts;
those tests now target the existing named HistoryScroll instead of assuming the approved
History layout is a root ScrollViewer. No UI redesign or assertion removal. Fixed GPU
failure reasons are admitted through the shared counter contract; a regression ensures
they cannot discard unrelated good readings. Existing formatter debt remains unclosed.
