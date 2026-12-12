using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Nexalyt.Desktop;

internal sealed record StorePackage(string Name, string FullName, string Family, string Version, string Publisher,
    string Location, bool Framework, bool Resource, bool NonRemovable, bool Bundle, string Signature);

// Fixed, current-user Appx operations only. No provisioned/all-user removal, scripts from
// disk/network, package folder deletion, forced app shutdown, elevation or servicing retry.
internal static class UninstallStore
{
    internal sealed record Presentation(string Family, string DisplayName, string Publisher, string Logo, string AssetRoot = "");
    internal sealed record Reply(int Schema, string Nonce, string User, bool Complete, bool Removed, StorePackage[] Packages)
    { public Presentation[]? Presentations { get; init; } }
    private sealed record Request(int Schema, string Nonce, string User, string Operation, StorePackage? Package, bool IncludePresentation);
    private static readonly JsonSerializerOptions Json = new()
    {
        MaxDepth = 8, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true
    };
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static Process? _unconfirmed;
    internal static string Tool => Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
    internal static string Module => Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\Modules\Appx\Appx.psd1");
    private static string StartModule => Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\Modules\StartLayout\StartLayout.psd1");
    internal static bool IsStore(InstalledApplication app) => app.StoreInventoryGap || app.EntryId.StartsWith("Store|", StringComparison.Ordinal) || app.Store is not null;
    private static bool Text(string? value, int limit, bool empty = false) => value is not null && (empty || value.Length > 0) && value.Length <= limit && !value.Any(char.IsControl);
    internal static void Validate(StorePackage p)
    {
        if (!Text(p.Name, 256) || !Text(p.FullName, 512) || !Text(p.Family, 300) || !Text(p.Version, 80) ||
            !Text(p.Publisher, 2048) || !Text(p.Location, 1500, true) || !Text(p.Signature, 32) ||
            !Regex.IsMatch(p.Name, @"\A[A-Za-z0-9.-]+\z", RegexOptions.CultureInvariant) ||
            !Regex.IsMatch(p.FullName, @"\A[A-Za-z0-9._~-]+\z", RegexOptions.CultureInvariant) ||
            !Regex.IsMatch(p.Family, @"\A[A-Za-z0-9.-]+_[A-Za-z0-9]+\z", RegexOptions.CultureInvariant) ||
            !p.Family.StartsWith(p.Name + "_", StringComparison.OrdinalIgnoreCase) ||
            !p.FullName.StartsWith(p.Name + "_" + p.Version + "_", StringComparison.OrdinalIgnoreCase) ||
            !Version.TryParse(p.Version, out _) || p.Signature is not ("Store" or "System" or "Developer" or "Enterprise" or "None"))
        { throw new IOException("StorePackageMetadataInvalid"); }
    }
    internal static bool CanRemove(StorePackage p)
    {
        Validate(p);
        return !p.Framework && !p.Resource && !p.NonRemovable && p.Signature != "System" && !p.Name.Contains("Nexalyt", StringComparison.OrdinalIgnoreCase) &&
            !new[] { "Microsoft.WindowsStore", "Microsoft.DesktopAppInstaller", "Microsoft.SecHealthUI", "Microsoft.Windows.ShellExperienceHost", "Microsoft.Windows.StartMenuExperienceHost" }.Contains(p.Name, StringComparer.OrdinalIgnoreCase) &&
            !p.Location.Split('\\').Any(part => part.Equals("SystemApps", StringComparison.OrdinalIgnoreCase));
    }
    internal static InstalledApplication Application(StorePackage p)
    {
        Validate(p);
        return new(p.Name, p.Version, p.Publisher, "Microsoft Store · người dùng hiện tại")
        { EntryId = "Store|CurrentUser|" + p.Family, InstallLocation = p.Location, Store = p };
    }
    // Decoration is never part of package removal identity/flags. Keep raw package evidence intact.
    internal static InstalledApplication Decorate(StorePackage package, Presentation? presentation)
    {
        var tail = package.Name.Split('.').Last();
        var fallback = Guid.TryParse(package.Name, out _) ? "Thành phần Windows" : Regex.Replace(tail, "(?<=[a-z0-9])(?=[A-Z])", " ", RegexOptions.CultureInvariant);
        var app = Application(package) with { Name = fallback, Publisher = "Microsoft Store" };
        if (presentation is null || presentation.Family != package.Family) { return app; }
        string Friendly(string value, string fallback) => Text(value, 256) && !value.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase) ? value : fallback;
        var publisher = Friendly(presentation.Publisher, "Microsoft Store");
        if (publisher.StartsWith("CN=", StringComparison.OrdinalIgnoreCase)) { publisher = "Microsoft Store"; }
        var root = presentation.AssetRoot.Length > 0 ? presentation.AssetRoot : package.Location;
        return app with { Name = Friendly(presentation.DisplayName, app.Name), Publisher = publisher, DisplayIcon = LogoPath(root, presentation.Logo) ?? "", IconRoot = root };
    }
    internal static string? LogoPath(string root, string logo)
    {
        try
        {
            if (!Text(root, 1500) || !Text(logo, 512) || !Path.IsPathFullyQualified(root) || root.StartsWith(@"\\", StringComparison.Ordinal) || root[2..].Contains(':') || root == Path.GetPathRoot(root) ||
                Path.IsPathRooted(logo) || logo.Split(['\\', '/']).Any(part => part is ".." or ".") || logo.IndexOfAny([':', '%', '?', '*', '"']) >= 0 ||
                !Path.GetExtension(logo).Equals(".png", StringComparison.OrdinalIgnoreCase)) { return null; }
            var scope = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)); var path = Path.GetFullPath(Path.Combine(scope, logo));
            return path.Length <= 2048 && path.StartsWith(scope + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? path : null;
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException) { return null; }
    }
    internal static Reply Parse(string text, string nonce, string user, bool removal)
    {
        if (text.Length is 0 or > 4194304) { throw new IOException("StoreOutputLimit"); }
        Reply reply;
        try { reply = JsonSerializer.Deserialize<Reply>(text, Json) ?? throw new IOException("StoreReplyMissing"); }
        catch (JsonException error) { throw new IOException("StoreReplyInvalid", error); }
        if (reply.Schema != 1 || reply.Nonce != nonce || reply.User != user || !reply.Complete || reply.Packages is null || reply.Packages.Length > 4096 || !removal && reply.Removed)
        { throw new IOException("StoreReplyUnverified"); }
        foreach (var p in reply.Packages) { if (p is null) { throw new IOException("StorePackageMissing"); } Validate(p); }
        if (reply.Packages.Select(p => p.Family).Distinct(StringComparer.OrdinalIgnoreCase).Count() != reply.Packages.Length)
        { throw new IOException("StoreFamilyAmbiguous"); }
        return reply;
    }
    internal static async Task<IReadOnlyList<InstalledApplication>> InventoryAsync()
    {
        try
        {
            var reply = await ExchangeAsync(null, includePresentation: true).ConfigureAwait(false);
            var display = (reply.Presentations ?? []).Take(512).Where(p => p is not null).GroupBy(p => p.Family, StringComparer.Ordinal).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single(), StringComparer.Ordinal);
            return reply.Packages.Select(p => Decorate(p, display.GetValueOrDefault(p.Family))).ToArray();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or System.ComponentModel.Win32Exception or InvalidOperationException or TimeoutException)
        { return [new("Chưa đọc đủ ứng dụng Microsoft Store", "—", "—", "Microsoft Store · nguồn chưa xác minh") { StoreInventoryGap = true }]; }
    }
    internal static async Task<StorePackage> CurrentAsync(InstalledApplication app)
    {
        if (app.Store is not { } expected || app.EntryId != Application(expected).EntryId) { throw new IOException("StoreSelectionInvalid"); }
        var reply = await ExchangeAsync(null).ConfigureAwait(false);
        var current = reply.Packages.SingleOrDefault(p => p.Family.Equals(expected.Family, StringComparison.OrdinalIgnoreCase));
        if (current != expected || !CanRemove(current)) { throw new IOException("StoreSelectionChangedOrProtected"); }
        return current;
    }
    internal static async Task<bool> RemoveAsync(StorePackage package)
    {
        if (!CanRemove(package)) { throw new IOException("StoreProtectedPackage"); }
        var reply = await ExchangeAsync(package).ConfigureAwait(false);
        if (reply.Removed && reply.Packages.Any(p => p.Family.Equals(package.Family, StringComparison.OrdinalIgnoreCase))) { throw new IOException("StoreRemovalNotVerified"); }
        return reply.Removed;
    }
    private static async Task<string> DrainAsync(StreamReader reader, int limit)
    {
        var text = new StringBuilder(); var buffer = new char[4096]; var overflow = false;
        while (await reader.ReadAsync(buffer).ConfigureAwait(false) is var count && count > 0)
        {
            if (text.Length + count > limit) { overflow = true; }
            else if (!overflow) { text.Append(buffer, 0, count); }
        }
        return overflow ? throw new IOException("StoreOutputLimit") : text.ToString();
    }
    private static async Task<Reply> ExchangeAsync(StorePackage? remove, bool includePresentation = false)
    {
        if (!DevelopmentLab.IsProductBuild) { throw new IOException("StoreInstalledBuildRequired"); }
        WindowsRepair.AssertInstalled(Environment.ProcessPath ?? "");
        using var identity = WindowsIdentity.GetCurrent();
        if (identity.User is null || new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)) { throw new IOException("StoreCurrentNormalUserRequired"); }
        await Gate.WaitAsync().ConfigureAwait(false);
        Process? process = null; Task<string>? output = null, errors = null; Task? input = null;
        try
        {
            if (_unconfirmed is not null) { throw new IOException("StoreHelperCleanupUnconfirmed"); }
            foreach (var path in new[] { Tool, Module }.Concat(File.Exists(StartModule) ? [StartModule] : []))
            {
                for (var part = path; part is not null && part.Length > 3; part = Path.GetDirectoryName(part))
                {
                    if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0) { throw new IOException("StoreToolReparse"); }
                    WindowsRepair.ProtectedPath(part, Directory.Exists(part));
                }
            }
            using var tool = File.Open(Tool, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var module = File.Open(Module, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var startModule = File.Exists(StartModule) ? File.Open(StartModule, FileMode.Open, FileAccess.Read, FileShare.Read) : null;
            var nonce = Guid.NewGuid().ToString("N");
            var request = new Request(1, nonce, identity.User.Value, remove is null ? "List" : "Remove", remove, includePresentation);
            var start = new ProcessStartInfo(Tool)
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            start.Environment["PSModulePath"] = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\Modules");
            foreach (var arg in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(Script)) }) { start.ArgumentList.Add(arg); }
            process = Process.Start(start) ?? throw new IOException("StoreHelperStartFailed");
            output = DrainAsync(process.StandardOutput, 4194304); errors = DrainAsync(process.StandardError, 65536);
            async Task SendAsync()
            {
                await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request, Json)).ConfigureAwait(false);
                process.StandardInput.Close();
            }
            input = SendAsync();
            var exit = Task.WhenAll(input, process.WaitForExitAsync());
            if (remove is null) { await exit.WaitAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false); }
            else { await exit.ConfigureAwait(false); } // A servicing operation is never killed or automatically retried.
            await Task.WhenAll(output, errors).WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
            if (process.ExitCode != 0 || (await errors.ConfigureAwait(false)).Length != 0) { throw new IOException("StoreOperationUnverified"); }
            return Parse(await output.ConfigureAwait(false), nonce, identity.User.Value, remove is not null);
        }
        finally
        {
            try
            {
                if (process is not null)
                {
                    if (remove is not null) { await process.WaitForExitAsync().ConfigureAwait(false); }
                    // Only the exact created/held read-only inventory child can be retired on timeout.
                    if (!process.WaitForExit(0) && remove is null) { try { process.Kill(entireProcessTree: false); } catch (InvalidOperationException) when (process.WaitForExit(0)) { } }
                    if (!process.WaitForExit(2000)) { _unconfirmed = process; }
                    else
                    {
                        var drains = Task.WhenAll(output ?? Task.FromResult(""), errors ?? Task.FromResult(""), input ?? Task.CompletedTask);
                        try { await drains.WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false); } catch (Exception e) when (e is IOException || drains.IsCompleted && e is not OutOfMemoryException) { }
                        process.StandardOutput.Dispose(); process.StandardError.Dispose(); process.Dispose();
                    }
                }
            }
            catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException) { _unconfirmed = process; }
            finally { Gate.Release(); }
        }
    }
    // The operation/identity arrives as data on stdin, never interpolated into source.
    // A fresh exact metadata/flags check is repeated inside the same servicing process.
    internal const string Script = """
        $ErrorActionPreference = 'Stop'
        $ProgressPreference = 'SilentlyContinue'
        [Console]::InputEncoding = New-Object System.Text.UTF8Encoding($false)
        [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
        try {
            $request = [Console]::In.ReadLine() | ConvertFrom-Json
            $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
            $principal = New-Object Security.Principal.WindowsPrincipal($identity)
            if ($request.Schema -ne 1 -or $request.User -cne $identity.User.Value -or $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator) -or $request.Operation -notin @('List','Remove')) { throw 'Context' }
            $module = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\Modules\Appx\Appx.psd1'
            Import-Module -Name $module -ErrorAction Stop
            function Read-Packages {
                $all = @(Appx\Get-AppxPackage -PackageTypeFilter Main,Bundle -ErrorAction Stop | Select-Object -First 4097)
                $script:displayPackages = $all
                if ($all.Count -gt 4096) { throw 'InventoryLimit' }
                $result = @()
                foreach ($group in @($all | Group-Object PackageFamilyName)) {
                    $bundles = @($group.Group | Where-Object IsBundle)
                    $chosen = @($group.Group)
                    if ($bundles.Count -gt 0) { $chosen = $bundles }
                    if ($chosen.Count -ne 1) { throw 'AmbiguousFamily' }
                    $p = $chosen[0]
                    foreach ($flag in @('IsFramework','IsResourcePackage','NonRemovable','IsBundle')) {
                        if ($p.$flag -isnot [bool]) { throw 'MissingFlag' }
                    }
                    $result += [pscustomobject]@{ Name=[string]$p.Name; FullName=[string]$p.PackageFullName; Family=[string]$p.PackageFamilyName; Version=[string]$p.Version; Publisher=[string]$p.Publisher; Location=[string]$p.InstallLocation; Framework=[bool]$p.IsFramework; Resource=[bool]$p.IsResourcePackage; NonRemovable=[bool]$p.NonRemovable; Bundle=[bool]$p.IsBundle; Signature=[string]$p.SignatureKind }
                    if ($result.Count -gt 4096) { throw 'InventoryLimit' }
                }
                return $result
            }
            $packages = @(Read-Packages)
            $removed = $false
            if ($request.Operation -ceq 'Remove') {
                $expected = $request.Package
                $target = @($packages | Where-Object { $_.Family -ceq $expected.Family })
                if ($target.Count -ne 1) { throw 'Changed' }
                $target = $target[0]
                foreach ($field in @('Name','FullName','Family','Version','Publisher','Location','Framework','Resource','NonRemovable','Bundle','Signature')) {
                    if ($target.$field -cne $expected.$field) { throw 'Changed' }
                }
                $protected = @('Microsoft.WindowsStore','Microsoft.DesktopAppInstaller','Microsoft.SecHealthUI','Microsoft.Windows.ShellExperienceHost','Microsoft.Windows.StartMenuExperienceHost')
                if ($target.Framework -or $target.Resource -or $target.NonRemovable -or $target.Signature -ceq 'System' -or $target.Name -like '*Nexalyt*' -or $target.Name -in $protected -or ($target.Location -split '\\') -contains 'SystemApps') { throw 'Protected' }
                Appx\Remove-AppxPackage -Package $target.FullName -Confirm:$false -ErrorAction Stop
                $packages = @(Read-Packages)
                $removed = @($packages | Where-Object { $_.Family -ceq $expected.Family }).Count -eq 0
            }
            $presentations = @()
            if ($request.Operation -ceq 'List' -and $request.IncludePresentation -eq $true) {
                $starts = @()
                try {
                    $startModule = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\Modules\StartLayout\StartLayout.psd1'
                    Import-Module -Name $startModule -ErrorAction Stop
                    $starts = @(StartLayout\Get-StartApps -ErrorAction Stop | Select-Object -First 8192)
                } catch { $starts = @() }
                $budget = 0
                foreach ($p in $packages) {
                    if ($presentations.Count -ge 512 -or $budget -gt 250000) { break }
                    $display = ''; $publisher = ''; $logo = ''; $assetRoot = [string]$p.Location
                    try {
                        $assetPackage = @($script:displayPackages | Where-Object { $_.PackageFamilyName -ceq $p.Family -and !$_.IsBundle } | Select-Object -First 1)
                        $manifestPackage = $p.FullName
                        if ($assetPackage.Count -eq 1) { $manifestPackage = [string]$assetPackage[0].PackageFullName; $assetRoot = [string]$assetPackage[0].InstallLocation }
                        $manifest = Appx\Get-AppxPackageManifest -Package $manifestPackage -ErrorAction Stop
                        $visual = @($manifest.Package.Applications.Application | ForEach-Object { $_.VisualElements } | Where-Object { $_ }) | Select-Object -First 1
                        $display = [string]$manifest.Package.Properties.DisplayName
                        $publisher = [string]$manifest.Package.Properties.PublisherDisplayName
                        if ($visual) { $logo = [string]$visual.Square44x44Logo; if (!$logo) { $logo = [string]$visual.SmallLogo } }
                        if (!$logo) { $logo = [string]$manifest.Package.Properties.Logo }
                    } catch { }
                    $start = @($starts | Where-Object { ([string]$_.AppID).StartsWith($p.Family + '!', [StringComparison]::OrdinalIgnoreCase) } | Sort-Object Name | Select-Object -First 1)
                    if ($start.Count -eq 1) { $display = [string]$start[0].Name }
                    if ($display.Length -gt 256 -or $publisher.Length -gt 256 -or $logo.Length -gt 512 -or $assetRoot.Length -gt 1500) { continue }
                    $presentations += [pscustomobject]@{ Family=$p.Family; DisplayName=$display; Publisher=$publisher; Logo=$logo; AssetRoot=$assetRoot }
                    $budget += $p.Family.Length + $display.Length + $publisher.Length + $logo.Length + $assetRoot.Length + 100
                }
            }
            [Console]::Out.Write((@{ Schema=1; Nonce=[string]$request.Nonce; User=$identity.User.Value; Complete=$true; Removed=$removed; Packages=@($packages); Presentations=@($presentations) } | ConvertTo-Json -Depth 6 -Compress))
            exit 0
        } catch { [Console]::Error.Write('StoreOperationUnverified'); exit 1 }
        """;
}
