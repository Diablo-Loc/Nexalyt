#requires -Version 7.2
[CmdletBinding()]
param([switch]$StandardEntry)
. (Join-Path $PSScriptRoot 'Common.ps1')
# Owner-approved disposable GitHub runner fixture, never app/Setup/local verification.
if ($env:GITHUB_ACTIONS -cne 'true' -or $env:RUNNER_ENVIRONMENT -cne 'github-hosted' -or !$IsWindows) {
    throw 'This entry point is only for disposable GitHub-hosted Windows CI.'
}
$root = Get-NexalytRoot
$workspace = [IO.Path]::GetFullPath($env:GITHUB_WORKSPACE).TrimEnd('\') + '\'
if (!$root.StartsWith($workspace,[StringComparison]::OrdinalIgnoreCase)) { throw 'CI checkout is outside its workspace.' }
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$admin = [Security.Principal.WindowsPrincipal]::new($identity).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if ($StandardEntry) {
    # CreateProcessWithLogon can inherit USERNAME from the controller environment.
    # Check the actual Windows token identity, never that inherited string.
    $tokenAccount = ($identity.Name -split '\\')[-1]
    if ($admin -or $identity.IsSystem -or $tokenAccount -notmatch '^NxCi[0-9a-f]{8}$') { throw 'CI tests require the owned standard account.' }
    # Alternate credentials load HKCU but can still inherit the controller's
    # USERPROFILE/APPDATA strings. Derive process-only paths from this token's
    # registered profile; never grant the child access to runneradmin's profile.
    $profileKey = 'Registry::HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\' + $identity.User.Value
    $profile = [Environment]::ExpandEnvironmentVariables((Get-ItemPropertyValue -LiteralPath $profileKey -Name ProfileImagePath))
    if ([IO.Path]::GetFileName($profile) -ine $tokenAccount -or !(Test-Path -LiteralPath $profile -PathType Container)) { throw 'Owned CI user profile did not load.' }
    $env:USERNAME = $tokenAccount
    $env:USERPROFILE = $profile
    $env:APPDATA = Join-Path $profile 'AppData/Roaming'
    $env:LOCALAPPDATA = Join-Path $profile 'AppData/Local'
    $env:TEMP = Join-Path $env:LOCALAPPDATA 'Temp'
    $env:TMP = $env:TEMP
    [void][IO.Directory]::CreateDirectory($env:TEMP)
    Write-Output 'Running the complete safe suite with a standard Windows token; production guards are unchanged.'
    & (Join-Path $PSScriptRoot 'test.ps1') -Safe
    exit 0
}
if (!$admin) { throw 'Hosted CI controller must provision its own standard account.' }
$userName = 'NxCi' + [guid]::NewGuid().ToString('N').Substring(0,8)
$entropy = [Security.Cryptography.RandomNumberGenerator]::GetBytes(32)
$secure = ConvertTo-SecureString ('Nx!7'+[Convert]::ToHexString($entropy)) -AsPlainText -Force
$account = $null
$priorAcl = Get-Acl -LiteralPath $root
$process = $null
try {
    $account = New-LocalUser -Name $userName -Password $secure -Description 'Disposable Nexalyt CI test account' -AccountExpires ([DateTime]::Now.AddHours(2))
    $users = [Security.Principal.SecurityIdentifier]::new('S-1-5-32-545')
    Add-LocalGroupMember -SID $users -Member $account
    # Grant only the owned CI checkout, never an OS folder/security setting.
    $acl = Get-Acl -LiteralPath $root
    $rule = [Security.AccessControl.FileSystemAccessRule]::new($account.SID,[Security.AccessControl.FileSystemRights]::Modify,
        [Security.AccessControl.InheritanceFlags]'ContainerInherit,ObjectInherit',[Security.AccessControl.PropagationFlags]::None,[Security.AccessControl.AccessControlType]::Allow)
    $acl.AddAccessRule($rule)
    Set-Acl -LiteralPath $root -AclObject $acl
    $credential = [pscredential]::new(($env:COMPUTERNAME+'\'+$userName),$secure)
    $logs = Join-Path $root 'artifacts/ci-standard-token'
    [void][IO.Directory]::CreateDirectory($logs)
    $entry = Join-Path $PSScriptRoot 'test-hosted-ci.ps1'
    $launch = @{
        FilePath = (Get-Process -Id $PID).Path
        ArgumentList = @('-NoProfile','-File',('"'+$entry+'"'),'-StandardEntry')
        Credential = $credential
        LoadUserProfile = $true
        WorkingDirectory = $root
        WindowStyle = 'Hidden'
        PassThru = $true
        Wait = $true
        RedirectStandardOutput = (Join-Path $logs 'stdout.txt')
        RedirectStandardError = (Join-Path $logs 'stderr.txt')
    }
    $process = Start-Process @launch
    Get-Content -LiteralPath (Join-Path $logs 'stdout.txt')
    Get-Content -LiteralPath (Join-Path $logs 'stderr.txt')
    if ($process.ExitCode -ne 0) { throw 'Standard-token CI tests failed; inspect the retained test output.' }
} finally {
    # Wait completes before removing the exact account and restoring the checkout ACL.
    if ($null -eq $process -or $process.HasExited) {
        try { Set-Acl -LiteralPath $root -AclObject $priorAcl }
        finally { if ($account) { Remove-LocalUser -SID $account.SID } }
    }
    $secure.Dispose()
    [Array]::Clear($entropy)
}
