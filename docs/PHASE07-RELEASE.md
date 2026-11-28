# Nexalyt1.0 Release Candidate — local handoff

Phase06 accepted at9a172c0; closure3b4f348 tagged phase06-product-experience-v1-conditional-complete. Phase07 is active, no product release tag or public upload.

## Distribution

Windows11 x64, pinned private Microsoft runtime10.0.15. Run the setup EXE, grant Windows installer consent, then launch the normal shortcut as a standard user. Upgrade by running the newer setup after closing the app. Inno keeps the stable application identity; uninstall removes only installed files, retains all account-local data and exports. No broad purge, force-stop, reboot, driver or system optimization is performed. Downgrade is blocked. Existing experimental hardware renderer remains unqualified; normal software rendering and Economy presentation are retained.

## Build and publish later

1. Change product Version/FileVersion/InformationalVersion together in Directory.Build.props; update release notes. Keep phase tags separate.
2. Build/test and commit reviewed source. Keep the Git tree clean. Run scripts/package-release.ps1 -OutputDirectory artifacts/release-UNIQUE. The script publishes both apphosts with AppRelative runtime search, verifies the seven-file worker catalog, bundles the selected Microsoft runtime and reviewed Gaming helper, and compiles Inno Setup. Source and credentials are excluded. The toolchain/runtime must be installed explicitly; the script does not install them. Optional GpuCatalog must be a reviewed build input, not a downloaded/mutable feed.
3. Verify the resulting setup, package-manifest and SHA256SUMS; keep the old installer for recovery. A successful setup is not proof of every Windows servicing/driver feature.
4. Only with owner approval, create a release in https://github.com/Diablo-Loc/Nexalyt-Releases using a product tag such as v1.0.0. Upload ONLY setup EXE, SHA256SUMS and release notes. Do not add that repository as a remote to this source checkout, push this history, or upload source archives, artifacts folders, logs, credentials or user recordings. RC tags use v1.0.0-rc.1 and must be marked prerelease.
5. The v1 in-app check queries only the latest stable product release; drafts, phase tags, malformed responses and foreign pages are rejected. It never downloads/executes installers. RC discovery is manual on the official releases page. Upgrade uses the official setup after closing all app tasks. No guaranteed automatic rollback or email-receipt service is claimed.

## Support

About shows developer Nguyễn Đăk Lộc and ndakloc@gmail.com. Support form reuses the Phase06 reviewed/redacted ZIP, adds a local report identifier and exact product version. Export then open email; users attach and send the ZIP themselves. Opening email is not delivery confirmation. No report is uploaded in the background, no online login/backend/token is embedded. Images remain original and need visual privacy review.

## Validation

Build/installed-trial evidence is recorded after the actual run under artifacts/phase07-release-20261128. Initial restricted-context DPAPI failure is retained; normal-context focused Release suite170 passed/0failed/0skipped. A local owned installer identity is used for install/upgrade/uninstall trials, leaving the main deployment and real user data unchanged. Public service availability and email delivery require an actual published release/user send; local fixtures are not external-service proof.

## Current limits

Unsigned RC and owner release review pending. No universal hardware/DPI/accessibility/endurance guarantee; Windows23H2 compatibility evidence is not vendor-supported OS qualification. Optional Intel/DIMM driver/module prerequisites are not redistributed or installed, and unavailable sensors remain N/A. No measured performance increase is promised. Broad installation on clean supported Windows, long-game and other-machine tests remain external qualification; no artificial faults or destructive maintenance are used to pass tests.

References: [Microsoft deployment](https://learn.microsoft.com/en-us/dotnet/core/deploying/), [AppRelative host configuration](https://learn.microsoft.com/en-us/dotnet/core/project-sdk/msbuild-props#apphostdotnetsearch), [Inno running-app checks](https://jrsoftware.org/ishelp/topic_setup_appmutex.htm), [GitHub releases](https://docs.github.com/en/repositories/releasing-projects-on-github/about-releases).
