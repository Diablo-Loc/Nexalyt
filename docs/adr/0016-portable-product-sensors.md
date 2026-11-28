# ADR0016 — portable product sensors and distribution correction

Owner direction28Nov2026 authorizes repairing the sensor package for other computers,
preserving guards, including required components and a real app icon, and verifying
the installed product. This is implementation authority, not universal compatibility,
driver-install approval on the owner's current Windows, public release or legal sign-off.

The rc.1 package depended on laboratory-specific Windows/NVIDIA DLL hashes and omitted
optional CPU/DIMM helper prerequisites. Its final basic-mode launch did not qualify
advanced sensors. rc.1 is held from distribution; prior receipts remain historical.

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
- CPU/GPU reads use detected hardware, not a model/board whitelist or fixed core count.
  Normal helper does not elevate. Explicit consent may launch only this exact helper
  elevated for CPU/motherboard access; UI remains ordinary-user. It never sets fan,
  clock, voltage, power-plan or security controls. Storage/network/controllers/PSU and
  memory SPD scanning are not added to this helper profile. Existing sources retain
  their responsibilities. Upstream low-level hardware access remains a compatibility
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
  Authenticode namazso.eu verified. It opens only after explicit confirmation and UAC;
  its interactive installer controls installation/upgrade/restart. Never auto-install,
  change its ACL, silently restart, force-kill it or uninstall a shared driver.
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
