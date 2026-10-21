#requires -Version 7.2
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Get-NexalytRoot {
    $root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
    if (-not (Test-Path -LiteralPath (Join-Path $root 'Nexalyt.slnx'))) { throw 'Not a Nexalyt checkout.' }
    return $root
}

function Get-NexalytSourceFiles {
    param([Parameter(Mandatory)][string]$Root)
    $skip = @('.git','.packages','.dotnet-home','.nuget-http','.tmp','artifacts','bin','obj','TestResults','.vs','.idea')
    $queue = [Collections.Generic.Queue[string]]::new()
    $queue.Enqueue($Root)
    while ($queue.Count -gt 0) {
        foreach ($item in Get-ChildItem -LiteralPath $queue.Dequeue() -Force) {
            if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw "Reparse point is not allowed: $($item.FullName)" }
            if ($item.PSIsContainer) {
                if ($item.Name -notin $skip) { $queue.Enqueue($item.FullName) }
            } elseif ($item.Name -ne '.git') { $item }
        }
    }
}

function Assert-NexalytWritePath {
    param([Parameter(Mandatory)][string]$Root, [Parameter(Mandatory)][string]$Path)
    $absolute = [IO.Path]::GetFullPath($Path)
    $prefix = $Root.TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    if (-not $absolute.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { throw "Write escaped checkout: $absolute" }
    $current = $absolute
    while ($current -and $current.Length -ge $Root.Length) {
        if (Test-Path -LiteralPath $current) {
            if (((Get-Item -LiteralPath $current -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw "Reparse point is not allowed: $current" }
        }
        $current = [IO.Path]::GetDirectoryName($current)
    }
    return $absolute
}

function Invoke-NexalytDotnet {
    param([Parameter(Mandatory)][string[]]$Arguments)
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed ($LASTEXITCODE): $($Arguments -join ' ')" }
}

function Invoke-NexalytEnvironment {
    param([Parameter(Mandatory)][scriptblock]$Action)
    $root = Get-NexalytRoot
    $settings = @{
        DOTNET_CLI_HOME = (Join-Path $root '.dotnet-home')
        NUGET_PACKAGES = (Join-Path $root '.packages')
        NUGET_HTTP_CACHE_PATH = (Join-Path $root '.nuget-http')
        TEMP = (Join-Path $root '.tmp')
        TMP = (Join-Path $root '.tmp')
        DOTNET_CLI_TELEMETRY_OPTOUT = '1'
        TESTINGPLATFORM_TELEMETRY_OPTOUT = '1'
        DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
        DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
        DOTNET_NOLOGO = '1'
        DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
    }
    $previous = @{}
    Push-Location -LiteralPath $root
    try {
        foreach ($key in $settings.Keys) {
            $previous[$key] = [Environment]::GetEnvironmentVariable($key, 'Process')
            if ($key -in @('DOTNET_CLI_HOME','NUGET_PACKAGES','NUGET_HTTP_CACHE_PATH','TEMP','TMP')) {
                $target = Assert-NexalytWritePath -Root $root -Path $settings[$key]
                [void][IO.Directory]::CreateDirectory($target)
            }
            [Environment]::SetEnvironmentVariable($key, $settings[$key], 'Process')
        }
        & $Action
    } finally {
        foreach ($key in $previous.Keys) {
            # PowerShell coerces a plain null to an empty string for this .NET API.
            $restoreValue = if ($null -eq $previous[$key]) { [NullString]::Value } else { $previous[$key] }
            [Environment]::SetEnvironmentVariable($key, $restoreValue, 'Process')
        }
        Pop-Location
    }
}
