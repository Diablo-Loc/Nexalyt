# Automatic updates from 1.0.4

The first install is manual. The old 1.0.3 notification client cannot be retrofitted remotely. A normal launch checks the fixed GitHub Stable endpoint before starting Live or any job. Disable automatic updates in Settings. About retains manual checking and a link to the official releases. A failed or deferred installation has a 12-hour cooldown. A rolled-back version is excluded from subsequent automatic attempts. No resident service, scheduled task or separate telemetry is required.

## Trust and installation

- Standard account startup only. The GitHub metadata lookup has a three-second launch budget. The executable and ticket paths are derived from an exact stable tag. Only the GitHub release asset host can be followed, for one HTTPS redirect. Missing tickets leave the official manual route available.
- The separate Nexalyt.update ticket binds channel, version, installer SHA-256, package-manifest SHA-256 and length under RSA-3072/SHA-256. The verification key is built into both programs. SHA256SUMS alone cannot authorize execution. The ticket is limited to 1 KiB and the installer to 256 MiB. Downloads are cancellable with a five-minute deadline.
- The independent versioned update host uses the Windows .NET Framework so Setup can replace the private .NET runtime. The standard process waits for the initiating UI to exit normally. Only the fixed Program Files helper requests elevation. It accepts a signed ticket and a random identifier, copies the bytes to a fresh protected file and checks the digest again there. No remote command, arbitrary path, driver install, process termination or reboot. Declining UAC leaves the old version installed.
- Setup keeps one recovery installer per installed revision. The host checks the old manifest, file inventory and recovery hash before any change. A successful update requires the signed manifest, every listed byte count and SHA-256, the matching setup cache and a standard-user runtime/WPF probe before normal relaunch. A failed transaction runs the cached original installer in the approved location using the broker's temporary recovery marker, then checks the previous manifest again. Normal downgrade protection remains. No rollback of user files or profile schema. Do not migrate data irreversibly before the probe.
- Abrupt power loss, a locked installation, broken storage, a nonstandard installation, an administrator under another account or damage to recovery files can require manual installation. The probe is not a guarantee against later application crashes. The host does not force-stop Setup or any other user session. Manual upgrades may retain additional recovery copies until uninstall.

## Private qualification on Windows 11 x64

The isolated installer test used a separate AppId, per-user folders, a throwaway RSA key and a loopback TLS feed. The test build redirected transport, disabled optional elevation for hardware sensors and closed its window after a short Live interval. It used the actual download, ticket, elevation, installer, probe and recovery logic. Keep that transport and the test key out of production.

- Bad ticket signature stopped before the installer request. A changed byte failed the signed digest check. Both left revision 61 intact with no staged installer.
- A valid test ticket bound to a deliberately incorrect manifest triggered rollback after setup. Revision 61 was restored and relaunched with receipt 10. The subsequent metadata check did not download the rejected version again.
- A valid update from 1.0.4-rc.2 to 1.0.4 relaunched revision 62 with receipt 0. Each of the four cases ended with 532 matching inventory hashes, unchanged normalized preferences, six Live samples and a clean session with zero incidents. A separate test covers round-tripping unknown settings after rollback.
- These checks cover one host and a private channel. They do not qualify a power cut, process termination during setup, failure of the restore installer, alternate administrator accounts or delivery from the public CDN. A failed recovery still requires manual installation.

## Release operator

Use a new monotonically increasing FileVersion for each build. Package a reviewed clean stable commit with scripts/package-release.ps1. Verify the setup SHA-256 independently and run scripts/sign-update.ps1 with -OutputDirectory and -ExpectedSetupSHA256 on the signing account. It refuses RC and trial builds. The signing key is the current user's non-exportable Windows CNG key Nexalyt.Update.Stable.RSA.1. Protect the profile and rotate through a signed release before retiring this key. Loss of the key requires manual bootstrap. This ticket does not provide Windows Authenticode publisher trust.

For a separately authorized release, stage the unchanged installer, SHA256SUMS.txt, Nexalyt.update and release notes together before promoting vX.Y.Z to Latest. Never publish trial inputs or signing credentials. Test with the isolated OwnedTrial installer identity and an independent test key. Do not use the release key for failure injection.
