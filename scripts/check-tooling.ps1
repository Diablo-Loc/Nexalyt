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
    @{ Path = 'src/Other.cs'; Text = 'DllImport("arbitrary.dll")'; Reason = 'Native access/activation outside compile-only boundary:*' }
    @{ Path = 'src/Other.cs'; Text = 'LibraryImport("arbitrary.dll")'; Reason = 'Native access/activation outside compile-only boundary:*' }
    @{ Path = 'src/Other.cs'; Text = 'NativeLibrary.Load("arbitrary.dll")'; Reason = 'Native access/activation outside compile-only boundary:*' }
    @{ Path = 'src/Other.cs'; Text = 'unsafe delegate* unmanaged<void> pointer'; Reason = 'Native access/activation outside compile-only boundary:*' }
    @{ Path = 'src/Nexalyt.Desktop/App.xaml.cs'; Text = 'new WindowsSystemReader()'; Reason = 'Native access/activation outside compile-only boundary:*' }
    @{ Path = 'src/Nexalyt.Modules.Telemetry/WindowsSystemReader.cs'; Text = 'DllImport("unreviewed.dll")'; Reason = 'Native boundary source drift:*' }
    @{ Path = 'src/Nexalyt.Modules.Telemetry/WindowsSystemReader.cs'; Text = 'Microsoft.Win32.Registry.SetValue()'; Reason = 'Forbidden system/dependency access:*' }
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
    @{ Path = 'src/Nexalyt.Desktop/App.xaml.cs'; Text = 'new WindowsRecordingFileApi(user)'; Reason = 'Recording file activation outside approved dormant boundary is forbidden:*' }
    @{ Path = 'src/Other.cs'; Text = 'RecordingFileBoundary.Open(api, root)'; Reason = 'Recording file activation outside approved dormant boundary is forbidden:*' }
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
