#ifndef Payload
 #error Payload is required
#endif
#ifndef Output
 #error Output is required
#endif
#ifndef ProductVersion
 #define ProductVersion "1.0.0"
#endif
#ifndef FileVersion
 #define FileVersion "1.0.0.9"
#endif
#ifdef OwnedTrial
 #define ProductId "Nexalyt.OwnedInstallerTrial"
 #define ProductName "Nexalyt Installer Trial"
 #define ProductFolder "Nexalyt Installer Trial"
#else
 #define ProductId "Nexalyt.SystemPerformanceSuite"
 #define ProductName "Nexalyt"
 #define ProductFolder "Nexalyt"
#endif

[Setup]
AppId={#ProductId}
AppName={#ProductName}
AppVersion={#ProductVersion}
AppVerName={#ProductName} {#ProductVersion}
AppPublisher=Nguyễn Đăk Lộc
AppSupportURL=mailto:nexalyt.support@gmail.com
VersionInfoVersion={#FileVersion}
DefaultDirName={autopf}\{#ProductFolder}
DisableDirPage=yes
DefaultGroupName={#ProductName}
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.22000
OutputDir={#Output}
OutputBaseFilename=Nexalyt-{#ProductVersion}-win-x64-setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\src\Nexalyt.Desktop\Assets\Nexalyt.ico
UninstallDisplayIcon={app}\ui\Nexalyt.exe
UninstallFilesDir={app}\uninstall
AppMutex=Global\Nexalyt.Install.Active
CloseApplications=no
RestartApplications=no
RestartIfNeededByRun=no
AllowCancelDuringInstall=no
SetupLogging=yes
LicenseFile=TERMS.txt
InfoBeforeFile=INSTALL-NOTES.txt

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked
Name: "sensors"; Description: "Prepare automatic hardware sensors (official PawnIO driver; administrator access)"; GroupDescription: "Hardware monitoring:";

[Files]
Source: "{#Payload}\*"; Excludes: "\updates\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#Payload}\updates\{#FileVersion}\Nexalyt.Update.exe"; DestDir: "{app}\updates\{#FileVersion}"; Flags: ignoreversion onlyifdoesntexist
Source: "{srcexe}"; DestDir: "{app}\updates\{#FileVersion}"; DestName: "restore.exe"; Flags: external ignoreversion onlyifdoesntexist; Check: CacheSetup; AfterInstall: CacheDigest

[UninstallDelete]
Type: files; Name: "{app}\updates\{#FileVersion}\restore.exe.sha256"

[Icons]
Name: "{group}\{#ProductName}"; Filename: "{app}\ui\Nexalyt.exe"; WorkingDir: "{app}\ui"
Name: "{autodesktop}\{#ProductName}"; Filename: "{app}\ui\Nexalyt.exe"; WorkingDir: "{app}\ui"; Tasks: desktopicon

[Run]
Filename: "{app}\ui\Nexalyt.exe"; Description: "Open {#ProductName}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[Code]
function RecoveryPath: String;
begin
  Result := ExpandConstant('{app}\updates\{#FileVersion}\restore.exe');
end;

function CacheSetup: Boolean;
begin
  Result := CompareText(ExpandConstant('{srcexe}'), RecoveryPath) <> 0;
end;

procedure CacheDigest;
var
  Digest: String;
begin
  Digest := GetSHA256OfFile(RecoveryPath);
  if (Digest <> GetSHA256OfFile(ExpandConstant('{srcexe}'))) or
     not SaveStringToFile(RecoveryPath + '.sha256', AnsiString(Digest), False) then
    RaiseException('Nexalyt recovery copy failed verification.');
end;

function IsRecovery: Boolean;
var
  Digest: AnsiString;
  I: Integer;
  Requested: Boolean;
begin
  Requested := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), '/NXRECOVER') = 0 then Requested := True;
  Result := Requested and (CompareText(ExpandConstant('{app}'), ExpandConstant('{autopf}\{#ProductFolder}')) = 0)
    and (CompareText(ExpandConstant('{srcexe}'), RecoveryPath) = 0)
    and FileExists(ExpandConstant('{app}\updates\{#FileVersion}\recover.once'))
    and LoadStringFromFile(RecoveryPath + '.sha256', Digest)
    and (CompareText(String(Digest), GetSHA256OfFile(RecoveryPath)) = 0);
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  SensorExit: Integer;
begin
  if (CurStep = ssPostInstall) and WizardIsTaskSelected('sensors') then begin
    if not Exec(ExpandConstant('{app}\ui\Nexalyt.exe'), '--install-sensor-component', '', SW_HIDE, ewWaitUntilTerminated, SensorExit) then
      SensorExit := -1;
    Log(Format('Sensor component preparation exit: %d', [SensorExit]));
    if SensorExit = 3010 then
      SuppressibleMsgBox('The hardware sensor component requests a restart. Save your work and restart Windows when ready. Setup will not restart automatically.', mbInformation, MB_OK, IDOK)
    else if SensorExit <> 0 then
      SuppressibleMsgBox('Nexalyt was installed, but hardware sensor preparation did not complete. Basic monitoring is available; low-level sensors may be unavailable. Re-run Setup with the sensor component selected when you are ready. No Windows security settings were changed.', mbError, MB_OK, IDOK);
  end;
end;

function InitializeSetup(): Boolean;
begin
  Result := not CheckForMutexes('Global\Nexalyt.Install.Active');
  if not Result then SuppressibleMsgBox('Close Nexalyt normally before installing. Finish or cancel active work in the app first. Setup will not terminate tasks.', mbError, MB_OK, IDOK);
end;

function InitializeUninstall(): Boolean;
begin
  Result := not CheckForMutexes('Global\Nexalyt.Install.Active');
  if not Result then SuppressibleMsgBox('Close Nexalyt normally before uninstalling. Active work will not be terminated.', mbError, MB_OK, IDOK);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  InstalledVersion, CandidateVersion: Int64;
begin
  Result := '';
  if GetPackedVersion(ExpandConstant('{app}\ui\Nexalyt.exe'), InstalledVersion) and StrToVersion('{#FileVersion}', CandidateVersion) then
    if (ComparePackedVersion(InstalledVersion, CandidateVersion) > 0) and not IsRecovery then
      Result := 'A newer Nexalyt is installed. Downgrade is blocked to protect data compatibility.';
  if CheckForMutexes('Global\Nexalyt.Install.Active') then
    Result := 'Nexalyt is running. Close the app normally and retry.';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if (CurUninstallStep = usUninstall) and CheckForMutexes('Global\Nexalyt.Install.Active') then
    RaiseException('Nexalyt started during uninstall. Close it and retry. No tasks will be terminated.');
end;

// Remove only the generated recovery digest. No Registry cleanup, user-data removal, forced close or reboot.
// Inno removes only its installed files; unknown files and all account data are retained.
