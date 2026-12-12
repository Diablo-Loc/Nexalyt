# Nexalyt 1.0.1 — release preparation and operator guide

Date: 12/12/2026. Source and binary distribution remain separate. This document
records the owner-requested audit/fixes and one integrated installer; it does not
claim all-machine, all-feature or independent human qualification.

## Supported scope and machine-specific review

Windows11 x64 is the release target. Use a Microsoft-supported Windows release;
the developer's23H2 machine supplies compatibility evidence only. ARM64,Windows10,
all motherboard firmware/drivers,physical mixed-DPI and long endurance are not
qualified by one local test run. No automatic security bypass or vendor-driver
installation is used to obtain more telemetry.

| Area | Review/result |
| --- | --- |
| Startup, basic CPU/RAM, hardware groups | Dynamic Windows inventory, environment-derived paths, isolated collectors and per-source fallback. No developer account/path is required. |
| AMD/Intel/NVIDIA sensors | Portable sensor host initializes CPU/GPU/memory groups separately. NVML/NVAPI are optional signed System32 sources. Missing vendor sources do not imply failed hardware. No NVIDIA binaries or this machine's driver hashes are shipped. |
| Advanced Intel/DDR5/Acer | Exact qualified CPU/topology/board gates intentionally remain. The fixed Acer PHN16/DriverStore research adapter is not enabled by normal startup. These are optional research modules, not prerequisites for general monitoring. Do not broaden a register/SMBus gate without new qualification. |
| Thermal protection |88°C default CPU workload guard;95°C only for the reviewed junction100°C profile. This is an admission policy,not a claimed universal CPU failure temperature. Keep fresh correct-device thermal and emergency/watchdog guards. |
| Drives | General inventory uses actual volumes; NVMe health follows mapped device identity. Fixed disk number0 is not assumed. Storage workload now refuses missing/invalid selection instead of silently using C:. Non-storage plan metadata uses the real Windows root. |
| Gaming | Existing collector reused; capture/save/import/range/retention protections and approved analysis UI preserved. Source-scoped GPU identity,units,gaps/nulls retained. Deferred GL-F01–06 remain documented. |
| Diagnostics | On-demand logs/ETW/workloads; no automatic stress. CPU/RAM/GPU/VRAM require fresh compatible sensors. Direct storage benchmark currently requires mapped NVMe; SATA/HDD full benchmark is not implemented. |
| Maintenance/Advanced | Guarded preview/consent/journal/recovery paths remain. No real cleanup,uninstall,tweak,service/task or repair is run for this release audit. Store removal still has no signed-owned-MSIX actual qualification. |
| Windows/native deployment | Fixed product-relative helper/catalog paths and Windows/ProgramFiles paths are intentional trust boundaries. Model-specific helpers do not generalize by removing guards. |
| Internal qualification commands | Stable product startup rejects developer trial commands before creating effects. Normal authenticated helper routes are preserved. |
| Privacy/distribution | No user settings,journals,logs,benchmarks,dumps,credentials,debug symbols,SDK or developer artifacts in payload. Installer notices updated for already-public source,without relicensing. |

Audit included source path/model searches,review of startup/source fallback and
helper/catalog/installer composition,full safe Release tests,dependency audit and
package validation. This is source-based coverage,not a claim every mutating
feature was exercised on arbitrary hardware. No new dependency/native binding,
collector or UI redesign is introduced in release hardening.

## Changes in this release

- Gaming Lab: reliable archive validation,explicit unsaved-session retention,
  range boundary handling,existing hardware-context preservation,approved
  Analysis & Solutions page and selected-event Gemini. Measurement layout remains
  unchanged except Đo hiệu năng / Benchmark label.
- Windows Diagnostics: integrated event/latency diagnosis,reports,guarded on-demand
  hardware tests; corrected GPU workload/Live contention/storage dispatch with
  bounded actual evidence recorded in DIAGNOSTICS-DEPTH.md.
- Advanced Optimization: integrated Deep Storage,post-uninstall residue review,
  guarded service/task management and preserved original WinUtil with embedding
  fixes. Qualification limits remain in the module handoffs.
- Release hardening: developer trials blocked in Stable; exact Intel SKU check;
  no implicit C: workload target; coherent version1.0.1/file1.0.1.48 and notices.

## Build and review

Run from the reviewed source checkout with the pinned SDK/tools already installed:

```powershell
./scripts/verify.ps1 -ReleaseReview
./scripts/package-release.ps1 `
  -OutputDirectory artifacts/release-1.0.1-package `
  -GamingSourceDirectory 'C:\Program Files\Nexalyt\ui\gaming' `
  -PawnIOInstaller 'C:\Program Files\Nexalyt\prerequisites\PawnIO_setup.exe'
```

The two input paths above are operator packaging inputs,not runtime requirements
on recipients' machines. Their bytes are checked against fixed reviewed hashes;
the installer ships the exact required runtime,helpers and notices. Packaging
does not install PawnIO or change Windows. Do not use OwnedTrial for the public
installer. Do not overwrite existing output; prepare a new path if rebuilding.

## Release setup

Distribution repository: https://github.com/Diablo-Loc/Nexalyt-Releases .
Source repository: https://github.com/Diablo-Loc/Nexalyt . Do not send source
history/private artifacts to the distribution repository or force-push main.

Prepare release tag `v1.0.1`,title `Nexalyt 1.0.1`,with the supplied release notes.
Upload only `Nexalyt-1.0.1-win-x64-setup.exe`,`SHA256SUMS.txt` and
`RELEASE_NOTES.md`. Keep1.0.0 and its assets immutable. A Draft remains invisible
to normal update lookup. Do not mark a Draft as already available publicly.

Before Publish,verify the displayed asset names/sizes/hash and read the disclosed
unsigned and hardware limits. On publication use Stable (not Pre-release) and
Latest;the app's existing feed rejects drafts,prereleases,foreign download URLs
and incomplete/misnamed asset sets. Confirm public download SHA256 afterward.
No autonomous update installer is added.

## Installation instructions for users

1. Save work and close Nexalyt normally.
2. Download Setup and SHA256SUMS from the official release. Verify the checksum:

   ```powershell
   Get-FileHash -Algorithm SHA256 .\Nexalyt-1.0.1-win-x64-setup.exe
   ```

3. Run Setup. It is unsigned; SHA256 verifies integrity,not publisher reputation.
   Do not disable Windows protection or ignore a malware warning. Installation
   requires administrator confirmation; normal app use does not.
4. Review the optional sensor component. Leave it unchecked if you do not allow
   official PawnIO driver preparation. Basic monitoring still works; some sensors
   may not be provided on the device. Setup does not restart Windows automatically.
5. Open Nexalyt normally. Settings,history,recovery records and exported files
   are retained during upgrade; no cleanup/tweak/stress is started by Setup.

Uninstall through Windows Settings → Apps → Nexalyt. Account-local data/exported
files are intentionally retained; shared sensor drivers are not uninstalled by
Nexalyt. Downgrades are blocked when Windows file build would move backward.

## Evidence and remaining limits

Private evidence directory: artifacts/release-1.0.1-review. Public notes contain
only reviewed aggregate results and limits,not local machine identifiers or traces.
Source tests cannot replace
clean-Windows/second-machine pilot,mixed-DPI,endurance,independent security/legal
review or a signed installer. These objective gates remain disclosed.

### Integrated delivery results · 12/12/2026

The following is the first Draft's evidence, superseded before publication by
file build1.0.1.49 after hosted CI found a compact-list layout issue and a timing-
dependent owned CPU test. Production CPU rejection/guards are unchanged; the
probe is serialized with a100ms sampling interval. Compact frames hide duplicate
list counts so a full data row remains. Original installer/checksum remain private
evidence; final public bytes and qualification are recorded separately below.

- Build source: `7dff1ddbf4f5fc7a6fc59ff1a96ea0d9dd5b91f4`.
  Later documentation commits do not change the packaged payload.
- Safe Release: **1,828/1,828 passed**, zero failed/skipped; 27 packaging checks;
  zero build warnings/errors. The existing real Power Plan mutation test is
  deliberately outside the safe suite. No test result certifies every machine.
- Dependency advisory query: nine projects, no vulnerable packages reported at
  query time. This does not replace a security review.
- Setup: `Nexalyt-1.0.1-win-x64-setup.exe`, 61,471,530 bytes, unsigned.
  SHA256: `521275493D8590FD0686EB83D5DB4104879C24A186D5C92B3B8264F5B3DCFE86`.
  All 531 payload entries and the installed manifest match; no user/test artifacts
  are included. File version is `1.0.1.48`.
- Actual upgrade from installed rc.47 completed with exit code 0. All 485 existing
  app-data files checked across the upgrade retained their hashes. Optional sensor
  preparation was off, no restart requested, and Setup did not auto-launch app.
- Installed UI smoke: normal launch, pause Live, Hardware Monitor, Gaming Lab,
  Windows Diagnostics, Maintenance, Advanced Optimization landing and About
  opened; About shows 1.0.1. Read-only navigation only; no workloads, cleanup,
  uninstall, repair, Google submission or Windows configuration change.
- Normal X close removed the window; both observed Nexalyt processes exited and
  final inventory found no remaining Nexalyt processes. No forced termination.
  Exit codes were unavailable to this observer; do not substitute a claimed 0.
- Initial install harness failed before creating a log while holding a read lease
  on Setup; unchanged bytes passed after that lease was removed. Exact causality
  was not proved. A restricted-context post-check could not read private app data;
  the same account's ordinary context rechecked all 485 hashes with terminating
  errors and no ACL changes. Both failed receipts remain private evidence.
- [Draft release](https://github.com/Diablo-Loc/Nexalyt-Releases/releases/tag/untagged-ad1f05380495fe5c947e)
  contains exactly Setup, SHA256SUMS.txt and RELEASE_NOTES.md; GitHub sizes/digests
  match local files. Draft is private to repository collaborators and not offered
  by the public updater. Existing public 1.0.0 remains unchanged.
- Source delivery branch: `release/1.0.1` in Diablo-Loc/Nexalyt. Use the pull request
  for review; no force-push, automatic main merge or existing tag movement.

Ready for owner review and a limited Windows 11 x64 pilot with the disclosed
limits. Broad hardware compatibility and independent Commercial acceptance remain
unqualified; do not advertise universal support or completed advanced follow-ups.

### Final publication steps

1. Review the source pull request and the Draft's three asset names and checksum.
2. In Nexalyt-Releases, edit this Draft. Keep tag `v1.0.1`, title `Nexalyt 1.0.1`,
   Pre-release off and Latest on; publish when the owner accepts this build.
3. Download the public Setup, verify the SHA256 above, then confirm the app's
   **Giới thiệu → Kiểm tra bản mới** sees it from a previous stable version.
4. Update the website's version/checksum links only after the public download
   exists. Preserve the old release/assets and the source/binary repository split.

Recommended public description is the supplied RELEASE_NOTES.md asset; it already
includes changes, installation steps, optional sensors and remaining limits.
