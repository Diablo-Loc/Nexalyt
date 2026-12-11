#requires -Version 7.2
[CmdletBinding()]
param()
. (Join-Path $PSScriptRoot 'Common.ps1')
$root = Get-NexalytRoot
$keys = @('DOTNET_CLI_HOME','NUGET_PACKAGES','NUGET_HTTP_CACHE_PATH','TEMP','TMP','DOTNET_CLI_TELEMETRY_OPTOUT','TESTINGPLATFORM_TELEMETRY_OPTOUT')
$original = @{}
foreach ($key in $keys) { $original[$key] = [Environment]::GetEnvironmentVariable($key, 'Process') }
$originalLocation = (Get-Location).Path
Invoke-NexalytEnvironment {
    if ($env:DOTNET_CLI_TELEMETRY_OPTOUT -ne '1' -or $env:TESTINGPLATFORM_TELEMETRY_OPTOUT -ne '1') { throw 'Telemetry process opt-out was not applied.' }
    $null = Assert-NexalytWritePath -Root (Get-NexalytRoot) -Path $env:TEMP
}
try {
    Invoke-NexalytEnvironment { throw 'Nexalyt expected test failure' }
    throw 'Expected action failure did not propagate.'
} catch {
    if ($_.Exception.Message -ne 'Nexalyt expected test failure') { throw }
}
foreach ($key in $keys) {
    $actual = [Environment]::GetEnvironmentVariable($key, 'Process')
    if (-not [object]::Equals($original[$key], $actual)) { throw "Process environment was not restored: $key" }
}
if ((Get-Location).Path -ne $originalLocation) { throw 'Working directory was not restored.' }
$outside = [IO.Path]::GetFullPath((Join-Path $root '../Nexalyt-outside-probe'))
try {
    $null = Assert-NexalytWritePath -Root $root -Path $outside
    throw 'Containment guard accepted an outside path.'
} catch {
    if ($_.Exception.Message -notlike 'Write escaped checkout:*') { throw }
}
Write-Output 'Nexalyt tooling checks passed: path rejection, error propagation, process environment and directory restoration.'
. (Join-Path $PSScriptRoot 'NativeBoundary.ps1')
$cases = @(
    @{ Path = 'src/Nexalyt.Desktop/App.xaml.cs'; Text = 'new WindowsNativeGpuApi(true)'; Reason = 'GPU sensor activation outside reviewed host:*' }
    @{ Path = 'src/Nexalyt.Modules.Telemetry/NativeGpuReader.cs'; Text = 'DllImport("unreviewed.dll")'; Reason = 'GPU source drift:*' }
    @{ Path = 'src/Other.cs'; Text = 'DllImport("arbitrary.dll")'; Reason = 'Native access/activation outside compile-only boundary:*' }
    @{ Path = 'src/Other.cs'; Text = 'LibraryImport("arbitrary.dll")'; Reason = 'Native access/activation outside compile-only boundary:*' }
    @{ Path = 'src/Other.cs'; Text = 'NativeLibrary.Load("arbitrary.dll")'; Reason = 'Native access/activation outside compile-only boundary:*' }
    @{ Path = 'src/Other.cs'; Text = 'unsafe delegate* unmanaged<void> pointer'; Reason = 'Native access/activation outside compile-only boundary:*' }
    @{ Path = 'src/Nexalyt.Desktop/App.xaml.cs'; Text = 'new WindowsSystemReader()'; Reason = 'Native access/activation outside compile-only boundary:*' }
    @{ Path = 'src/Nexalyt.Modules.Telemetry/WindowsSystemReader.cs'; Text = 'DllImport("unreviewed.dll")'; Reason = 'Native boundary source drift:*' }
    @{ Path = 'src/Nexalyt.Modules.Telemetry/WindowsSystemReader.cs'; Text = 'Microsoft.Win32.Registry.SetValue()'; Reason = 'Forbidden system/dependency access:*' }
    @{ Path = 'src/Nexalyt.Desktop/WindowsOverviewInventory.cs'; Text = 'RegistryKey.OpenBaseKey(RegistryHive.LocalMachine)'; Reason = 'System inventory source drift:*' }
    @{ Path = 'src/Nexalyt.Desktop/Other.cs'; Text = 'RegistryKey.OpenBaseKey(RegistryHive.LocalMachine)'; Reason = 'Forbidden system/dependency access:*' }
    @{ Path = 'src/Nexalyt.Modules.Telemetry/WindowsDisplayAdapterReader.cs'; Text = 'DllImport("unreviewed.dll")'; Reason = 'GPU binding source drift:*' }
    @{ Path = 'src/Nexalyt.Desktop/App.xaml.cs'; Text = 'new WindowsDisplayAdapterReader()'; Reason = 'Native access/activation outside compile-only boundary:*' }
    @{ Path = 'src/Nexalyt.Modules.Telemetry/WindowsPdhApi.cs'; Text = 'DllImport("unreviewed.dll")'; Reason = 'PDH binding source drift:*' }
    @{ Path = 'src/Nexalyt.Desktop/App.xaml.cs'; Text = 'new WindowsPdhApi()'; Reason = 'PDH activation outside reviewed host is forbidden:*' }
    @{ Path = 'src/Other.cs'; Text = 'new WindowsPdhApi()'; Reason = 'PDH activation outside reviewed host is forbidden:*' }
    @{ Path = 'src/Nexalyt.CollectorHost/Program.cs'; Text = 'new WindowsPdhApi()'; Reason = 'Collector host source drift:*' }
    @{ Path = 'src/Nexalyt.Modules.Telemetry/WindowsNvmeHealthReader.cs'; Text = 'DllImport("unreviewed.dll")'; Reason = 'NVMe binding source drift:*' }
    @{ Path = 'src/Nexalyt.Desktop/App.xaml.cs'; Text = 'new WindowsNvmeApi()'; Reason = 'NVMe activation outside reviewed host is forbidden:*' }
    @{ Path = 'src/Other.cs'; Text = 'new WindowsNvmeApi()'; Reason = 'NVMe activation outside reviewed host is forbidden:*' }
    @{ Path = 'src/Nexalyt.Modules.Telemetry/WindowsRecordingFileApi.cs'; Text = 'DllImport("unreviewed.dll")'; Reason = 'Recording file boundary source drift:*' }
    @{ Path = 'src/Nexalyt.Modules.Telemetry/RecordingFileBoundary.cs'; Text = 'class PolicyChangedWithoutReview {}'; Reason = 'Recording file boundary source drift:*' }
    @{ Path = 'src/Nexalyt.Modules.Telemetry/RecordingArchive.cs'; Text = 'class StorageChangedWithoutReview {}'; Reason = 'Recording file boundary source drift:*' }
    @{ Path = 'src/Nexalyt.Desktop/App.xaml.cs'; Text = 'new RecordingArchive(files, root, io)'; Reason = 'Recording file activation outside approved dormant boundary is forbidden:*' }
    @{ Path = 'src/Nexalyt.Modules.Telemetry/RecordingWriter.cs'; Text = 'class WriterChangedWithoutReview {}'; Reason = 'Recording file boundary source drift:*' }
    @{ Path = 'src/Nexalyt.Desktop/App.xaml.cs'; Text = 'new RecordingWriter(files, io, root, profile, frame, id, consent)'; Reason = 'Recording file activation outside approved dormant boundary is forbidden:*' }
    @{ Path = 'src/Nexalyt.Desktop/App.xaml.cs'; Text = 'new WindowsRecordingFileApi(user)'; Reason = 'Recording file activation outside approved dormant boundary is forbidden:*' }
    @{ Path = 'src/Other.cs'; Text = 'RecordingFileBoundary.Open(api, root)'; Reason = 'Recording file activation outside approved dormant boundary is forbidden:*' }
    @{ Path = 'src/Nexalyt.Modules.Telemetry/RecordingProcess.cs'; Text = 'class ChangedStorageProcess {}'; Reason = 'Recording file boundary source drift:*' }
    @{ Path = 'src/Nexalyt.Modules.Telemetry/RecordingWorker.cs'; Text = 'Environment.Exit(1)'; Reason = 'Recording file boundary source drift:*' }
    @{ Path = 'src/Nexalyt.Desktop/App.xaml.cs'; Text = 'RecordingWorker.RunHost(factory, input, output, nonce)'; Reason = 'Recording file activation outside approved dormant boundary is forbidden:*' }
    @{ Path = 'src/Other.cs'; Text = 'new RecordingStoreBackend(files, io, root)'; Reason = 'Recording file activation outside approved dormant boundary is forbidden:*' }
    @{ Path = 'src/Other.cs'; Text = 'Process.Start("command")'; Reason = 'Forbidden system/dependency access:*' }
    @{ Path = 'src/Other.cs'; Text = 'process.Kill()'; Reason = 'Forbidden system/dependency access:*' }
    @{ Path = 'src/Nexalyt.Modules.Telemetry/IsolatedObservationProvider.cs'; Text = 'Process.Start("arbitrary.exe")'; Reason = 'Collector lifecycle source drift:*' }
    @{ Path = 'src/Nexalyt.Modules.Telemetry/IsolatedObservationProvider.cs'; Text = 'Microsoft.Win32.Registry.SetValue()'; Reason = 'Forbidden system/dependency access:*' }
    @{ Path = 'src/Other.cs'; Text = 'Environment.Exit(1)'; Reason = 'Worker-only termination outside child boundary:*' }
    @{ Path = 'src/Nexalyt.Modules.Telemetry/CollectorWorker.cs'; Text = 'Environment.Exit(1)'; Reason = 'Collector worker source drift:*' }
    @{ Path = 'src/Nexalyt.Desktop/App.xaml.cs'; Text = 'CollectorWorker.RunAsync()'; Reason = 'Worker execution/reference in Desktop is forbidden:*' }
    @{ Path = 'src/Nexalyt.CollectorHost/Program.cs'; Text = 'new WindowsSystemReader()'; Reason = 'Collector host source drift:*' }
    @{ Path = 'src/Nexalyt.CollectorHost/Program.cs'; Text = 'Process.Start("other.exe")'; Reason = 'Forbidden system/dependency access:*' }
    @{ Path = 'src/Nexalyt.CollectorHost/Program.cs'; Text = 'Environment.Exit(1)'; Reason = 'Worker-only termination outside child boundary:*' }
)
# App now has a reviewed exact source pin because it dispatches the owned hardware
# worker before UI/Live. Malicious App fragments must fail that stronger admission
# before reaching the former generic constructor checks; do not weaken the pin.
foreach ($case in $cases | Where-Object { $_.Path -ceq 'src/Nexalyt.Desktop/App.xaml.cs' }) {
    $case.Reason = 'Diagnostics workload/inspection drift:*'
}
$cases += @(
    @{ Path = 'src/Nexalyt.Desktop/HardwareGpu.cs'; Text = 'DllImport("foreign.dll")'; Reason = 'Diagnostics workload/inspection drift:*' }
    @{ Path = 'src/Nexalyt.Desktop/HardwareTestSession.cs'; Text = 'Process.GetProcessesByName("foreign")[0].Kill()'; Reason = 'Diagnostics workload/inspection drift:*' }
    @{ Path = 'src/Nexalyt.Desktop/HardwareDiagnostics.cs'; Text = 'File.WriteAllText("existing", "overwrite")'; Reason = 'Diagnostics workload/inspection drift:*' }
    @{ Path = 'src/Nexalyt.Desktop/DiagnosticsInspection.cs'; Text = 'Process.Start("arbitrary")'; Reason = 'Diagnostics workload/inspection drift:*' }
)
foreach ($case in $cases) {
    try {
        Assert-NexalytNativeSource -RelativePath $case.Path -Content $case.Text
        throw 'Native policy accepted a forbidden fixture.'
    } catch {
        if ($_.Exception.Message -notlike $case.Reason) { throw }
    }
}
Assert-NexalytNativeSource -RelativePath 'src/Ordinary.cs' -Content 'namespace Nexalyt; public class Ordinary {}'
Write-Output "Boundary policy regressions passed: $($cases.Count) exact rejection reasons plus ordinary-source acceptance; no native API invoked."

# These are synthetic receipt files only. No UI, process, native API or private lab is run.
$labFixtureRoot = Assert-NexalytWritePath -Root $root -Path (Join-Path (Join-Path $root 'artifacts') ('lab-lifecycle-fixtures-' + [Guid]::NewGuid().ToString('N')))
$labCode = '0123456789012345678901234567890123456789'
$labCases = @(
    @{ Name = 'normal'; Reason = $null }
    @{ Name = 'forced'; Reason = 'LabUiForcedExit' }
    @{ Name = 'kernel'; Reason = 'LabUiKernelExitUnconfirmed' }
    @{ Name = 'active'; Reason = 'LabActivationStillPresent' }
    @{ Name = 'source'; Reason = 'LabSourceMismatch' }
    @{ Name = 'typed'; Reason = 'LabReceiptTypeInvalid' }
    @{ Name = 'duplicate'; Reason = 'LabReceiptDuplicateField' }
    @{ Name = 'dateoffset'; Reason = 'LabTimestampInvalid' }
)
foreach ($labCase in $labCases) {
    $labDirectory = Join-Path $labFixtureRoot $labCase.Name
    [void][IO.Directory]::CreateDirectory($labDirectory)
    $labOwned = [ordered]@{ Code = $labCode; OwnedKernelHandleRetained = $true; StartedUtc = '2026-11-15T00:01:02.1234567Z' }
    $labExit = [ordered]@{ Code = $labCode; KernelExitConfirmed = $true; ExitCode = 0; UiKilled = $false }
    $labPost = [ordered]@{ UiKernelExitConfirmed = $true; UiKilled = $false; ActiveManifestExists = $false; ArtifactsVerified = 14; AclChanged = $false }
    switch ($labCase.Name) {
        'forced' { $labExit.UiKilled = $true; $labExit.ExitCode = -1; $labPost.UiKilled = $true }
        'kernel' { $labExit.KernelExitConfirmed = $false }
        'active' { $labPost.ActiveManifestExists = $true }
        'source' { $labExit.Code = '1123456789012345678901234567890123456789' }
        'typed' { $labExit.UiKilled = 'false' }
        'dateoffset' { $labOwned.StartedUtc = '2026-11-15T00:01:02.1234567+07:00' }
    }
    $labExitText = $labExit | ConvertTo-Json
    if ($labCase.Name -eq 'duplicate') { $labExitText = $labExitText.TrimEnd().TrimEnd('}') + ',"UiKilled":false}' }
    [IO.File]::WriteAllText((Join-Path $labDirectory 'attempt-01-actual-owned-ui.json'), ($labOwned | ConvertTo-Json))
    [IO.File]::WriteAllText((Join-Path $labDirectory 'attempt-01-actual-owned-ui-exit.json'), $labExitText)
    [IO.File]::WriteAllText((Join-Path $labDirectory 'attempt-01-actual-postflight.json'), ($labPost | ConvertTo-Json))
    $labCaught = $false
    try {
        $labResult = & (Join-Path $PSScriptRoot 'check-lab-lifecycle.ps1') -EvidenceDirectory $labDirectory
        if ($null -ne $labCase.Reason) { throw 'LabLifecycleAcceptedInvalidReceipt' }
        if ($labResult.UiStartedUtc -cne '2026-11-15T00:01:02.1234567+00:00') { throw 'LabUtcTimestampChanged' }
        if (-not $labResult.WrapperLifecycleVerified -or $labResult.HardwareQualified -or $labResult.Phase01Accepted -or -not $labResult.WorkerEvidenceRequiredSeparately) { throw 'LabLifecycleOverclaimedQualification' }
    } catch {
        $labCaught = $true
        if ($null -eq $labCase.Reason -or $_.Exception.Message -cne $labCase.Reason) { throw }
    }
    if ($null -ne $labCase.Reason -and -not $labCaught) { throw 'LabLifecycleExpectedRejectionMissing' }
}
Write-Output "Lab lifecycle receipt checks passed: $($labCases.Count); no native execution or hardware qualification."
