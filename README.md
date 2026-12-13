<div align="center">
  <img src="website/brand.svg" width="76" height="76" alt="Nexalyt logo">
  <h1>Nexalyt</h1>
  <p><strong>System Performance Suite</strong></p>
  <p>Understand your PC. Make the next decision with evidence.</p>
  <p>Hiểu máy. Chọn đúng việc. Miễn phí toàn bộ tính năng.</p>
  <p><a href="https://github.com/Diablo-Loc/Nexalyt-Releases/releases/latest">Download for Windows</a> · <a href="https://diablo-loc.github.io/Nexalyt/">Website</a> · <a href="#getting-started">Getting started</a> · <a href="#support">Support</a></p>
  <p><img alt="Windows 11 x64" src="https://img.shields.io/badge/Windows_11-x64-4aa8ed?style=flat-square"> <img alt="Version 1.0.0" src="https://img.shields.io/badge/Release-1.0.0-54dce8?style=flat-square"> <img alt="All features free" src="https://img.shields.io/badge/All_features-free-a399ff?style=flat-square"> <img alt="C# and WPF" src="https://img.shields.io/badge/C%23-WPF-8f7ddd?style=flat-square"></p>
</div>

[Tiếng Việt](README.vi.md) · [English website](https://diablo-loc.github.io/Nexalyt/en.html) · [Video & user guide](https://diablo-loc.github.io/Nexalyt/guide-en.html)

Nexalyt is a native Windows application for system monitoring, gameplay analysis, diagnostics and controlled maintenance. It connects observations to evidence and relevant tools while keeping the user in control of system-changing actions.

**All available features are free. No Premium tier or mandatory account.** Core monitoring and local analysis work offline. Online support, release checks and optional Gemini requests have their own network paths.

![Nexalyt 1.0.0 Overview on the development machine; private process list omitted](website/media/overview.webp)

*Actual 1.0.0 application. Example readings from the captured machine, not expected readings for your PC. The website includes a silent 2:22 walkthrough with Vietnamese/English captions and a tool-by-tool guide.*

## Download

Use the **[official Releases repository](https://github.com/Diablo-Loc/Nexalyt-Releases/releases/latest)** for installers. This repository contains the application source; GitHub's automatic source ZIP is **not an installer**.

| File | Purpose |
| --- | --- |
| [Nexalyt 1.0.0 installer](https://github.com/Diablo-Loc/Nexalyt-Releases/releases/download/v1.0.0/Nexalyt-1.0.0-win-x64-setup.exe) | Complete Windows x64 setup, including the pinned runtime, worker and helpers |
| [SHA256SUMS.txt](https://github.com/Diablo-Loc/Nexalyt-Releases/releases/download/v1.0.0/SHA256SUMS.txt) | Verify the downloaded installer bytes |
| [Release notes](https://github.com/Diablo-Loc/Nexalyt-Releases/releases/tag/v1.0.0) | Changes, verification scope and known limitations |

The installer is currently **unsigned**. SHA256 verifies integrity, not publisher identity. Do not disable Windows protection to install Nexalyt or obtain additional sensor readings.

## What you can do

| Area | What it provides |
| --- | --- |
| **Overview & Hardware Monitor** | CPU/RAM/GPU, supported hardware sensors, source quality, Live charts and system recordings |
| **Gaming Lab** | PresentMon/ETW capture, frametime, FPS, 1% Low/P99, spike context, session/range comparison and saved benchmarks |
| **Diagnostics** | Local evidence-based investigation, selected Windows events, links to the same Gaming Lab session and optional Gemini assistance |
| **Maintenance** | Previewed cleanup, official Windows Repair checks/repairs, app/startup management and controlled Windows Refresh |
| **Advanced Optimization** | Deep Storage, Advanced Uninstaller, Services/Autoruns, tweaks, per-app GPU preferences and Power Plans |
| **History & Support** | System recordings, maintenance/recovery records and reviewed, consent-based reports with ZIP fallback |

**Observe → understand → preview → confirm → verify.** A large folder is not automatically junk. A nearby event is not automatically a cause. A better KPI is not automatically a proven performance improvement.

## Getting started

1. Use a supported **Windows 11 x64** release. Download the installer and compare its SHA256 with the published checksum.
2. Close Nexalyt before installing or upgrading. Review the optional hardware-monitoring component in Setup; it prepares the official PawnIO prerequisite when selected and consented.
3. Launch Nexalyt normally. The main UI stays unelevated; Windows may ask for UAC for a separate sensor helper or explicitly requested privileged action.
4. Let sources initialize. Start with Overview, then use Hardware Monitor for provenance, Gaming Lab for gameplay, or Diagnostics for investigation.
5. Read the scope before cleanup or configuration changes. Save important data first.

**Languages:** Tiếng Việt / English. **Economy mode:** reduces presentation work without changing source timestamps, benchmark calculations or guard thresholds.

### Updates and uninstall

Starting with the 1.0.4 installer, Nexalyt checks Stable at launch and installs authenticated updates before starting any work, then reopens. Windows may request administrator approval. Disable in **Settings** or check manually in **About**. Older clients need one manual upgrade. See [recovery and limits](docs/AUTOMATIC-UPDATES.md).

Close the app and run the newer official installer. Settings, history and exported files are retained. Uninstall through **Windows Settings → Apps**; account-local data and exported files are kept. Active Windows servicing is not force-killed to close the app.

## Trust, privacy and limits

- Missing, rejected and stale data are distinct from zero. Sensor availability depends on hardware, drivers, permissions and verified source identity. Not every sensor exists on every PC.
- GPU evidence is not joined across different adapters. Missing GPU Busy/Wait is not replaced with another GPU's load. Approximate percentiles are labelled.
- System changes require scoped confirmation. Recovery is offered where supported; permanent deletion and some repairs have no Undo.
- App errors are retained locally. Crash reporting is offered on the next launch when possible. Reports are reviewed and sent only with consent; optional attachments may contain private information, so inspect them first. ZIP export remains available.
- No health score, universal repair promise or unmeasured FPS claim. Windows protection and resource guards remain enabled.
- Software rendering is the default. Broad multi-hardware, mixed-DPI and long-session validation remains limited. The previously reported second-Windows CPU guard incident has **not been retested on that same Windows installation**.

See [release notes](https://github.com/Diablo-Loc/Nexalyt-Releases/releases/tag/v1.0.0), [data policy](docs/DATA-POLICY.md) and [security policy](SECURITY.md).

## Build from source

This is the source repository, not a portable download. Use the SDK pinned in [global.json](global.json), PowerShell 7 and an ordinary Windows account. Clone into a folder named `Nexalyt`.

```powershell
git clone https://github.com/Diablo-Loc/Nexalyt.git
cd Nexalyt
pwsh -File ./scripts/doctor.ps1
pwsh -File ./scripts/verify.ps1 -ReleaseReview
```

`ReleaseReview` performs the explicitly documented safe Release checks and excludes the named real Power Plan mutation test. The default `verify.ps1` also runs the legacy formatting gate and the unrestricted suite; it is not a promise that hardware/system-change tests are appropriate on your PC. No test result grants permission to modify Windows.

Ordinary development builds default to inactive/N/A; the distributed product uses a verified, complete deployment catalog. Do not copy machine-specific lab manifests or relax trust checks to activate it. See [Windows setup](docs/SETUP-WINDOWS.md), [architecture](docs/ARCHITECTURE.md), [release handoff](docs/PHASE07-RELEASE.md) and [Git/release workflow](docs/GIT-WORKFLOW.md).

## Support

**Developer:** Nguyễn Đăk Lộc · **Email:** [nexalyt.support@gmail.com](mailto:nexalyt.support@gmail.com)

- In-app: **Hỗ trợ & Góp ý / Support & Feedback**, then review and send, or export a ZIP.
- Public bugs and suggestions: [GitHub Issues](https://github.com/Diablo-Loc/Nexalyt/issues).
- Security issues and sensitive reports: email privately; follow [SECURITY.md](SECURITY.md).

Include the version, expected/actual result and minimal reproduction. Never post API keys, unfiltered logs, crash dumps or personal screenshots publicly. Support is best-effort; no response-time SLA is promised.

## Project and licensing

C# / .NET 10 LTS / WPF / MVVM. Domain and contracts are separated from telemetry modules and desktop composition. Collection and privileged tasks use isolated, verified helpers.

The owner authorized public source publication on 29 November 2026. **Source visibility is not an MIT/Apache license grant.** Existing free-use terms and reserved source rights remain in effect unless the owner adopts another license. Read [LICENSE-DECISION.md](LICENSE-DECISION.md), [installer terms](installer/TERMS.txt) and [third-party notices](THIRD-PARTY-NOTICES.md). Third-party components retain their own licenses.

[Contributing](CONTRIBUTING.md) · [Current engineering status](PROJECT_STATUS.md) · [Roadmap](docs/ROADMAP.md) · [Architecture decisions](docs/adr/README.md)
