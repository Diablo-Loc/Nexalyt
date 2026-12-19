using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Markup;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
[DoNotParallelize]
public sealed class WinUtilEmbeddingTests
{
    private static string DirectoryPath => Path.Combine(ConfigurationValidationTests.FindRoot(), "src", "Nexalyt.Desktop", "ThirdParty", "WinUtil");

    [TestMethod]
    public void SessionStatusRejectsForeignLogPathsAndOversizedOrMalformedFrames()
    {
        static byte[] Bytes(string text) => System.Text.Encoding.UTF8.GetBytes(text);
        var state = WinUtilLaunchTransport.DecodeStatus(Bytes("""{"Version":1,"ActiveJob":"Owned job","Queued":2,"LogName":"winutil_owned.log"}"""));
        Assert.AreEqual("Owned job", state.ActiveJob); Assert.AreEqual(2, state.Queued);
        StringAssert.Contains(WinUtilEmbeddedView.DescribeSession(state), "Owned job");
        StringAssert.Contains(WinUtilEmbeddedView.DescribeSession(state), "2");
        foreach (var name in new[] { "../winutil_other.log", @"C:\winutil_other.log", "winutil_other.log:stream", "other.log", @"folder\winutil_other.log" })
        {
            var bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(state with { LogName = name });
            Assert.Throws<InvalidDataException>(() => WinUtilLaunchTransport.DecodeStatus(bytes));
        }
        Assert.Throws<InvalidDataException>(() => WinUtilLaunchTransport.DecodeStatus(new byte[4097]));
        Assert.Throws<InvalidDataException>(() => WinUtilLaunchTransport.DecodeStatus(Bytes("{}")));
        Assert.Throws<InvalidDataException>(() => WinUtilLaunchTransport.DecodeStatus(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(state with { Queued = -1 })));
    }

    [TestMethod]
    public void SessionLogReadsOnlyNamedSessionAndItsBoundedUtf8Tail()
    {
        var root = SafeCleanerTests.CreateFixture();
        try
        {
            File.WriteAllText(Path.Combine(root, "winutil_other.log"), "OTHER SESSION MUST NOT APPEAR");
            var path = Path.Combine(root, "winutil_owned.log");
            File.WriteAllText(path, "old prefix\n" + new string('x', 400000) + "\nKết thúc phiên thử riêng\n", System.Text.Encoding.UTF8);
            var result = WinUtilEmbeddedView.ReadSessionLog(root, "winutil_owned.log");
            StringAssert.Contains(result, "Kết thúc phiên thử riêng");
            Assert.IsFalse(result.Contains("OTHER SESSION", StringComparison.Ordinal));
            Assert.IsFalse(result.Contains("old prefix", StringComparison.Ordinal));
            Assert.IsTrue(result.Length < 132000);
            var missing = WinUtilEmbeddedView.ReadSessionLog(root, null);
            Assert.IsFalse(missing.Contains("OTHER SESSION", StringComparison.Ordinal));
            Assert.Throws<FileNotFoundException>(() => WinUtilEmbeddedView.ReadSessionLog(root, "winutil_missing.log"));
        }
        finally { SafeCleanerTests.RemoveFixture(root); }
    }

    [STATestMethod]
    public void RestoredShellSeparatesFooterFromNavigationAndKeepsWinUtilHeaderCompact()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var resources = (ResourceDictionary)Application.LoadComponent(new Uri("/Nexalyt;component/Themes/Dashboard.xaml", UriKind.Relative));
        var tabs = new System.Windows.Controls.TabControl { Style = (Style)resources["Nexalyt.Navigation"] };
        tabs.Resources.MergedDictionaries.Add(resources);
        for (var index = 0; index < 16; index++)
        {
            tabs.Items.Add(new System.Windows.Controls.TabItem { Header = "Fixture navigation " + index,
                Style = (Style)resources["Nexalyt.NavigationTab"], Content = new System.Windows.Controls.Grid() });
        }
        using var model = new MaintenanceViewModel();
        var view = new DeepStorageView(model);
        view.ShowTool(3);
        foreach (var frame in new[] { new Size(560, 420), new Size(900, 600), new Size(1200, 720), new Size(1920, 1080) })
        {
            tabs.Measure(frame); tabs.Arrange(new Rect(frame)); tabs.UpdateLayout();
            var navigation = (System.Windows.Controls.ScrollViewer)tabs.Template.FindName("NavigationScroll", tabs);
            var footer = (FrameworkElement)tabs.Template.FindName("NavigationDecor", tabs);
            var navEnd = navigation.TranslatePoint(new Point(0, navigation.ActualHeight), tabs).Y;
            var footerStart = footer.TranslatePoint(new Point(), tabs).Y;
            Assert.IsTrue(navEnd <= footerStart + 1, "Footer must have its own layout row, never paint behind menu entries.");
            Assert.IsTrue(navigation.ViewportHeight > 0);
            view.Measure(frame); view.Arrange(new Rect(frame)); view.UpdateLayout();
            var host = (FrameworkElement)view.FindName("TuningHost");
            Assert.IsTrue(host.TranslatePoint(new Point(), view).Y <= 75, "WinUtil must not lose a second header row to duplicate maintenance links.");
        }
        Assert.IsFalse(model.IsWorking, "This fixture never shows a Window, starts WinUtil or requests UAC.");
    }

    [TestMethod]
    public void CompiledAdapterRetainsTheEntirePinnedUpstreamAfterRemovingOnlyEmbeddingPatches()
    {
        var upstream = File.ReadAllText(Path.Combine(DirectoryPath, "winutil.upstream.ps1")).Replace("\r\n", "\n");
        var hosted = File.ReadAllText(Path.Combine(DirectoryPath, "winutil.nexalyt.ps1")).Replace("\r\n", "\n");
        WinUtilEmbeddedView.VerifyScript(Path.Combine(DirectoryPath, "winutil.nexalyt.ps1"));
        var adapter = File.ReadAllText(Path.Combine(DirectoryPath, "embedding.ps1")).Replace("\r\n", "\n");
        hosted = hosted.Replace(adapter, "", StringComparison.Ordinal)
            .Replace("\n$sync.NexalytControlPipe = $global:NexalytControlPipe", "", StringComparison.Ordinal)
            .Replace("\n$sync.NexalytStatusPipe = $global:NexalytStatusPipe", "", StringComparison.Ordinal)
            .Replace("    [int]$NexalytParentId,\n    [long]$NexalytParentTicks,\n    [long]$NexalytParentHandle,\n    [ValidateRange(0,5)][int]$NexalytSection = 0,\n", "", StringComparison.Ordinal)
            .Replace("\n$sync.NexalytHost = @{ Id = $NexalytParentId; Ticks = $NexalytParentTicks; Handle = $NexalytParentHandle; Section = $NexalytSection; Language = $global:NexalytUiLanguage }", "", StringComparison.Ordinal)
            .Replace("    Initialize-NexalytEmbedding\n", "", StringComparison.Ordinal)
            .Replace("    Initialize-NexalytUiThread\n", "", StringComparison.Ordinal)
            .Replace("    [xml]$XAML = ConvertTo-NexalytWinUtilXaml $inputXML -Language $sync.NexalytHost.Language", "    [xml]$XAML = $inputXML", StringComparison.Ordinal)
            .Replace("        Invoke-NexalytDragMove", "        $sync[\"Form\"].DragMove()", StringComparison.Ordinal);
        Assert.AreEqual(upstream, hosted, "Every original UI, function, catalog, preset and asset must remain intact.");
    }

    [TestMethod]
    public void HostLaunchPassesOnlyTheFixedUiScriptAndWindowIdentityWithoutSelectingOperations()
    {
        var loader = WinUtilLaunchTransport.Loader(Guid.NewGuid().ToString("N"), WinUtilEmbeddedView.ScriptHash, 123, 456, 789, 4);
        var start = WinUtilLaunchTransport.StartInfo(loader);
        Assert.AreEqual("runas", start.Verb);
        Assert.IsTrue(start.UseShellExecute);
        Assert.AreEqual("-EncodedCommand", start.ArgumentList[2]);
        Assert.AreEqual(loader, System.Text.Encoding.Unicode.GetString(Convert.FromBase64String(start.ArgumentList[3])));
        StringAssert.Contains(loader, "-NexalytSection 4");
        Assert.IsFalse(loader.Contains("Program Files", StringComparison.Ordinal));
        Assert.Throws<ArgumentException>(() => WinUtilLaunchTransport.Loader("invalid", WinUtilEmbeddedView.ScriptHash, 123, 456, 789, 0));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task PrivatePipeExecutesOnlyMatchingHarmlessPayloadWithoutUac(bool tamper)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes("param($NexalytParentId,$NexalytParentTicks,$NexalytParentHandle,$NexalytSection)\n$enabled=$true; if(-not [AppContext]::TryGetSwitch('Switch.System.Windows.DoNotScaleForDpiChanges',[ref]$enabled) -or $enabled){throw 'DPI switch not configured'}\nWrite-Output ('FIXTURE-SECTION-'+$NexalytSection)");
        var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        if (tamper) { bytes[^1] ^= 1; }
        using var parent = System.Diagnostics.Process.GetCurrentProcess();
        var name = Guid.NewGuid().ToString("N");
        using var pipe = WinUtilLaunchTransport.CreatePipe(name);
        var loader = WinUtilLaunchTransport.Loader(name, digest, 123, parent.Id, parent.StartTime.ToUniversalTime().Ticks, 5);
        using var child = System.Diagnostics.Process.Start(WinUtilLaunchTransport.StartInfo(loader, elevated: false))!;
        var output = child.StandardOutput.ReadToEndAsync();
        var error = child.StandardError.ReadToEndAsync();
        await WinUtilLaunchTransport.SendAsync(pipe, child, bytes);
        await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(35));
        if (tamper)
        {
            Assert.AreNotEqual(0, child.ExitCode);
            Assert.IsFalse((await output).Contains("FIXTURE-SECTION-", StringComparison.Ordinal));
            StringAssert.Contains(await error, "integrity validation failed");
        }
        else
        {
            Assert.AreEqual(0, child.ExitCode, await error);
            StringAssert.Contains(await output, "FIXTURE-SECTION-5");
        }
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public async Task PrivatePipeCarriesOnlyIdleCloseRequestAndAcknowledgement(bool stopTasks, bool accepted)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes("param($NexalytParentId,$NexalytParentTicks,$NexalytParentHandle,$NexalytSection)\n" +
            "$request=$global:NexalytControlPipe.ReadByte(); if($request -ne " + (stopTasks ? "2" : "1") + "){throw 'Unexpected command'}; " +
            "$global:NexalytControlPipe.WriteByte(" + (accepted ? "1" : "0") + "); $global:NexalytControlPipe.Flush()");
        var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        using var parent = System.Diagnostics.Process.GetCurrentProcess();
        var name = Guid.NewGuid().ToString("N");
        using var pipe = WinUtilLaunchTransport.CreatePipe(name);
        var loader = WinUtilLaunchTransport.Loader(name, digest, 123, parent.Id, parent.StartTime.ToUniversalTime().Ticks, 0);
        using var child = System.Diagnostics.Process.Start(WinUtilLaunchTransport.StartInfo(loader, elevated: false))!;
        var output = child.StandardOutput.ReadToEndAsync();
        var error = child.StandardError.ReadToEndAsync();
        await WinUtilLaunchTransport.SendAsync(pipe, child, bytes);
        Assert.AreEqual(accepted ? 1 : 0, await WinUtilLaunchTransport.RequestCloseAsync(pipe, stopTasks, CancellationToken.None));
        await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual(0, child.ExitCode, await error);
        await output;
    }

    [TestMethod]
    public async Task CancellingWaitCannotConsumeTheNextStopChoicesAcknowledgement()
    {
        var payload = "param($NexalytParentId,$NexalytParentTicks,$NexalytParentHandle,$NexalytSection)\n" +
            "$p=$global:NexalytControlPipe; if($p.ReadByte() -ne 1){throw 'First must wait'}; " +
            "Start-Sleep -Milliseconds 250; $p.WriteByte(0); $p.Flush(); " +
            "if($p.ReadByte() -ne 2){throw 'Second must stop'}; $p.WriteByte(1); $p.Flush()";
        var bytes = System.Text.Encoding.UTF8.GetBytes(payload);
        var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        var name = Guid.NewGuid().ToString("N");
        using var pipe = WinUtilLaunchTransport.CreatePipe(name);
        var loader = WinUtilLaunchTransport.Loader(name, digest, 123, self.Id, self.StartTime.ToUniversalTime().Ticks, 0);
        using var child = System.Diagnostics.Process.Start(WinUtilLaunchTransport.StartInfo(loader, elevated: false))!;
        var output = child.StandardOutput.ReadToEndAsync(); var errors = child.StandardError.ReadToEndAsync();
        await WinUtilLaunchTransport.SendAsync(pipe, child, bytes);
        using var cancel = new CancellationTokenSource(50);
        Assert.AreEqual(-1, await WinUtilLaunchTransport.RequestCloseAsync(pipe, false, cancel.Token));
        Assert.AreEqual(1, await WinUtilLaunchTransport.RequestCloseAsync(pipe, true, CancellationToken.None));
        await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual(0, child.ExitCode, await errors); await output;
    }

    [TestMethod]
    public async Task CancelledStatusWaitDrainsItsFrameBeforeTheNextCloseReply()
    {
        var payload = """
            param($NexalytParentId,$NexalytParentTicks,$NexalytParentHandle,$NexalytSection)
            $p=$global:NexalytStatusPipe
            if($p.ReadByte() -ne 3){throw 'Status expected'}
            Start-Sleep -Milliseconds 250
            $b=[Text.Encoding]::UTF8.GetBytes('{"Version":1,"ActiveJob":"owned","Queued":1,"LogName":"winutil_owned.log"}')
            $n=[BitConverter]::GetBytes([int]$b.Length);$p.Write($n,0,4);$p.Write($b,0,$b.Length);$p.Flush()
            $p=$global:NexalytControlPipe
            if($p.ReadByte() -ne 2){throw 'Stop expected'}
            $p.WriteByte(1);$p.Flush()
            """;
        var bytes = System.Text.Encoding.UTF8.GetBytes(payload);
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        var name = Guid.NewGuid().ToString("N"); using var pipe = WinUtilLaunchTransport.CreatePipe(name); using var statusPipe = WinUtilLaunchTransport.CreateStatusPipe(name);
        var loader = WinUtilLaunchTransport.Loader(name, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)), 123, self.Id, self.StartTime.ToUniversalTime().Ticks, 0, statusChannel: true);
        using var child = System.Diagnostics.Process.Start(WinUtilLaunchTransport.StartInfo(loader, elevated: false))!;
        var output = child.StandardOutput.ReadToEndAsync(); var errors = child.StandardError.ReadToEndAsync();
        await WinUtilLaunchTransport.SendAsync(pipe, child, bytes);
        Assert.IsTrue(await WinUtilLaunchTransport.ConnectStatusAsync(statusPipe, child));
        using var cancel = new CancellationTokenSource(50);
        Assert.IsNull(await WinUtilLaunchTransport.ReadStatusAsync(statusPipe, cancel.Token));
        Assert.AreEqual(1, await WinUtilLaunchTransport.RequestCloseAsync(pipe, true, CancellationToken.None));
        await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual(0, child.ExitCode, await errors); await output;
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task StatusTimeoutDoesNotDisableEitherControlCloseChoice(bool stopTasks)
    {
        var payload = """
            param($NexalytParentId,$NexalytParentTicks,$NexalytParentHandle,$NexalytSection)
            $s=$global:NexalytStatusPipe;$p=$global:NexalytControlPipe
            if($s.ReadByte() -ne 3){throw 'Status expected'}
            # Deliberately never reply on the optional status stream.
            $request=$p.ReadByte()
            if($request -notin @(1,2)){throw 'Close expected independently'}
            $p.WriteByte(1);$p.Flush()
            """;
        await ExerciseStatusFaultAsync(payload, stopTasks);
    }

    [TestMethod]
    [DataRow("oversized")]
    [DataRow("truncated")]
    [DataRow("invalid-json")]
    [DataRow("invalid-schema")]
    public async Task BrokenStatusFramesCannotPoisonControlAcknowledgements(string fault)
    {
        var payload = """
            param($NexalytParentId,$NexalytParentTicks,$NexalytParentHandle,$NexalytSection)
            $s=$global:NexalytStatusPipe;$p=$global:NexalytControlPipe
            if($s.ReadByte() -ne 3){throw 'Status expected'}
            FAULT
            if($p.ReadByte() -ne 2){throw 'Stop expected'}
            $p.WriteByte(1);$p.Flush()
            """;
        payload = payload.Replace("FAULT", fault switch
        {
            "oversized" => "$b=[BitConverter]::GetBytes([int]4097);$s.Write($b,0,4);$s.Flush()",
            "truncated" => "$b=[BitConverter]::GetBytes([int]12);$s.Write($b,0,4);$s.WriteByte(123);$s.Flush();$s.Dispose()",
            "invalid-schema" => "$b=[BitConverter]::GetBytes([int]2);$s.Write($b,0,4);$s.WriteByte(123);$s.WriteByte(125);$s.Flush()",
            _ => "$b=[BitConverter]::GetBytes([int]2);$s.Write($b,0,4);$s.WriteByte(120);$s.WriteByte(120);$s.Flush()"
        }, StringComparison.Ordinal);
        await ExerciseStatusFaultAsync(payload, true);
    }

    private static async Task ExerciseStatusFaultAsync(string payload, bool stopTasks)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(payload);
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        var name = Guid.NewGuid().ToString("N");
        using var pipe = WinUtilLaunchTransport.CreatePipe(name); using var statusPipe = WinUtilLaunchTransport.CreateStatusPipe(name);
        var loader = WinUtilLaunchTransport.Loader(name, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)), 123, self.Id, self.StartTime.ToUniversalTime().Ticks, 0, statusChannel: true);
        using var child = System.Diagnostics.Process.Start(WinUtilLaunchTransport.StartInfo(loader, elevated: false))!;
        var output = child.StandardOutput.ReadToEndAsync(); var error = child.StandardError.ReadToEndAsync();
        await WinUtilLaunchTransport.SendAsync(pipe, child, bytes);
        Assert.IsTrue(await WinUtilLaunchTransport.ConnectStatusAsync(statusPipe, child));
        Assert.IsNull(await WinUtilLaunchTransport.ReadStatusAsync(statusPipe, CancellationToken.None));
        Assert.AreEqual(1, await WinUtilLaunchTransport.RequestCloseAsync(pipe, stopTasks, CancellationToken.None));
        // Accepted close is sticky: no second command may be sent while the child exits.
        Assert.AreEqual(1, await WinUtilLaunchTransport.RequestCloseAsync(pipe, !stopTasks, CancellationToken.None));
        await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual(0, child.ExitCode, await error); await output;
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task CloseReplyArrivingAfterUiDeadlineIsDrainedAndCanStillClose(bool firstAccepted)
    {
        var payload = """
            param($NexalytParentId,$NexalytParentTicks,$NexalytParentHandle,$NexalytSection)
            $p=$global:NexalytControlPipe
            if($p.ReadByte() -ne 1){throw 'Wait expected'}
            Start-Sleep -Milliseconds 5500
            $p.WriteByte(ACCEPTED);$p.Flush()
            NEXT
            """;
        payload = payload.Replace("ACCEPTED", firstAccepted ? "1" : "0", StringComparison.Ordinal)
            .Replace("NEXT", firstAccepted ? "Start-Sleep -Milliseconds 1000" : "if($p.ReadByte() -ne 2){throw 'Stop must follow declined wait'};$p.WriteByte(1);$p.Flush()", StringComparison.Ordinal);
        var bytes = System.Text.Encoding.UTF8.GetBytes(payload);
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        var name = Guid.NewGuid().ToString("N"); using var pipe = WinUtilLaunchTransport.CreatePipe(name);
        var loader = WinUtilLaunchTransport.Loader(name, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)), 123, self.Id, self.StartTime.ToUniversalTime().Ticks, 0);
        using var child = System.Diagnostics.Process.Start(WinUtilLaunchTransport.StartInfo(loader, elevated: false))!;
        var output = child.StandardOutput.ReadToEndAsync(); var error = child.StandardError.ReadToEndAsync();
        await WinUtilLaunchTransport.SendAsync(pipe, child, bytes);
        Assert.AreEqual(-1, await WinUtilLaunchTransport.RequestCloseAsync(pipe, false, CancellationToken.None));
        Assert.AreEqual(1, await WinUtilLaunchTransport.RequestCloseAsync(pipe, true, CancellationToken.None));
        Assert.AreEqual(1, await WinUtilLaunchTransport.RequestCloseAsync(pipe, false, CancellationToken.None));
        await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.AreEqual(0, child.ExitCode, await error); await output;
    }

    [STATestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void BothCloseChoicesReachTheSeparateUiRunspaceAndActuallyCloseTheParent(bool stopTasks)
    {
        using var context = new ProductExperienceTests.FixtureDispatcherContext();
        var upstream = File.ReadAllText(Path.Combine(DirectoryPath, "winutil.upstream.ps1"));
        var stateFunction = Regex.Match(upstream, @"^function New-WinUtilSessionState \{[\s\S]*?^\}", RegexOptions.Multiline);
        Assert.IsTrue(stateFunction.Success);
        static string Quote(string value) => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";
        var adapter = File.ReadAllText(Path.Combine(DirectoryPath, "embedding.ps1"));
        var payload = "param($NexalytParentId,$NexalytParentTicks,$NexalytParentHandle,$NexalytSection)\n" +
            ". ([scriptblock]::Create(" + Quote(adapter) + "))\n" +
            ". ([scriptblock]::Create(" + Quote(stateFunction.Value) + "))\n" + """
            $ErrorActionPreference='Stop'
            $sync=[hashtable]::Synchronized(@{ ActiveJob='supplied work'; JobQueue=[Collections.Queue]::new(); Closed=$false; StopCalled=$false })
            $sync.NexalytControlPipe=$global:NexalytControlPipe
            $sync.NexalytStatusPipe=$global:NexalytStatusPipe
            $sync.MainThread=[Threading.Thread]::CurrentThread.ManagedThreadId
            function Stop-WinUtilQueuedWork { $sync.StopCalled=$true; $sync.JobQueue.Clear() }
            $ui=[runspacefactory]::CreateRunspace((New-WinUtilSessionState))
            $ui.ApartmentState='STA'; $ui.ThreadOptions='ReuseThread'; $ui.Open()
            $shell=[powershell]::Create(); $shell.Runspace=$ui
            [void]$shell.AddScript({
                $ErrorActionPreference='Stop'
                if ($global:NexalytControlPipe) { throw 'Fixture must cross the real runspace boundary.' }
                if ([Threading.Thread]::CurrentThread.ManagedThreadId -eq $sync.MainThread) { throw 'UI must be on a separate thread.' }
                Add-Type -AssemblyName PresentationFramework
                $sync.Form=[pscustomobject]@{ IsVisible=$true }
                $sync.Form | Add-Member ScriptMethod Close { $this.IsVisible=$false; $sync.Closed=$true }
                $sync.Clock=[Diagnostics.Stopwatch]::StartNew()
                $sync.Frame=[Windows.Threading.DispatcherFrame]::new()
                $timer=[Windows.Threading.DispatcherTimer]::new()
                $timer.Interval=[TimeSpan]::FromMilliseconds(25)
                $timer.Add_Tick({
                    try {
                        Receive-NexalytCloseRequest
                        Receive-NexalytStatusRequest
                        if ($sync.Clock.ElapsedMilliseconds -gt 700) { $sync.ActiveJob=$null }
                        if ($sync.Closed -or $sync.Clock.Elapsed.TotalSeconds -gt 8) { $sync.Frame.Continue=$false }
                    } catch { $sync.UiError=$_.ToString(); $sync.Frame.Continue=$false }
                })
                $timer.Start()
                try { [Windows.Threading.Dispatcher]::PushFrame($sync.Frame) } finally { $timer.Stop() }
                if ($sync.UiError -or -not $sync.Closed) { throw ('Close did not reach UI: '+$sync.UiError) }
            })
            try {
                $handle=$shell.BeginInvoke(); $shell.EndInvoke($handle) | Out-Null
                if ($shell.HadErrors) { throw ($shell.Streams.Error | Out-String) }
                Start-Sleep -Milliseconds 250
                Write-Output ('SEPARATE-UI-CLOSED;STOP='+$sync.StopCalled)
            } finally { $shell.Dispose(); $ui.Dispose() }
            """;
        var bytes = System.Text.Encoding.UTF8.GetBytes(payload);
        var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        var name = Guid.NewGuid().ToString("N");
        using var pipe = WinUtilLaunchTransport.CreatePipe(name);
        using var statusPipe = WinUtilLaunchTransport.CreateStatusPipe(name);
        var loader = WinUtilLaunchTransport.Loader(name, digest, 123, self.Id, self.StartTime.ToUniversalTime().Ticks, 0, statusChannel: true);
        using var child = System.Diagnostics.Process.Start(WinUtilLaunchTransport.StartInfo(loader, elevated: false))!;
        var output = child.StandardOutput.ReadToEndAsync();
        var errors = child.StandardError.ReadToEndAsync();
        var main = new MainViewModel(new Nexalyt.Modules.Telemetry.InactiveMeasurementProvider(TimeProvider.System));
        var window = new MainWindow(main);
        var model = (MaintenanceViewModel)window.MaintenanceState;
        var preferenceProperty = typeof(AppPreferences).GetProperty("Current", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var previous = AppPreferences.Current;
        var enabled = typeof(MainWindow).GetField("_experienceEnabled", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        preferenceProperty.SetValue(null, previous with { MinimizeOnClose = true, RememberWindow = false });
        enabled.SetValue(window, true); // Close policy only; no app activation, settings write or update check.
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => { Assert.IsTrue(child.HasExited, "Parent cannot close before its child exits."); closed.TrySetResult(); };
        var run = model.RunEmbeddedWinUtilAsync(async () =>
        {
            await WinUtilLaunchTransport.SendAsync(pipe, child, bytes);
            Assert.IsTrue(await WinUtilLaunchTransport.ConnectStatusAsync(statusPipe, child));
            var state = await WinUtilLaunchTransport.ReadStatusAsync(statusPipe, CancellationToken.None);
            Assert.IsNotNull(state); Assert.AreEqual(1, state.Version); Assert.AreEqual("", state.LogName);
            model.WinUtilCloseRequest = (stop, token) => WinUtilLaunchTransport.RequestCloseAsync(pipe, stop, token);
            try { await child.WaitForExitAsync(); }
            finally { model.WinUtilCloseRequest = null; }
        });
        try
        {
            var closing = window.RequestMaintenanceCloseAsync(stopTasks);
            ProductExperienceTests.PumpFixtureTask(Task.WhenAll(run, closing), TimeSpan.FromSeconds(15));
            ProductExperienceTests.PumpFixtureTask(closed.Task);
            Assert.AreEqual(0, child.ExitCode, errors.GetAwaiter().GetResult());
            StringAssert.Contains(output.GetAwaiter().GetResult(), "SEPARATE-UI-CLOSED;STOP=" + stopTasks);
            Assert.IsFalse(window.IsVisible);
        }
        finally
        {
            window.CancelMaintenanceClose();
            ProductExperienceTests.PumpFixtureTask(run, TimeSpan.FromSeconds(15));
            enabled.SetValue(window, false);
            if (!closed.Task.IsCompleted) { window.Close(); }
            preferenceProperty.SetValue(null, previous);
            ProductExperienceTests.PumpFixtureTask(main.DisposeAsync().AsTask());
        }
    }

    [STATestMethod]
    [DataRow("vi")]
    [DataRow("en")]
    public void WorkspaceStartsWithCompactLoadingInsteadOfSixLaunchCards(string language)
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var previous = UiText.Instance.Language;
        UiText.SetLanguage(language);
        try
        {
            using var model = new MaintenanceViewModel();
            var view = new WinUtilEmbeddedView(model);
            foreach (var size in new[] { new Size(950, 650), new Size(700, 600), new Size(500, 850), new Size(320, 240) })
            {
                view.Measure(size); view.Arrange(new Rect(size)); view.UpdateLayout();
                foreach (var element in Elements(view).OfType<FrameworkElement>()) { UiText.Localize(element); }
                view.UpdateLayout();
                var buttons = FindButtons(view).ToArray();
                Assert.HasCount(2, buttons); // Retry plus the persistent in-app scope/log action.
                Assert.IsNotNull(buttons[0].Style);
                Assert.AreEqual(Visibility.Collapsed, buttons[0].Visibility);
                Assert.HasCount(1, Elements(view).OfType<System.Windows.Shapes.Path>().ToArray());
                Assert.IsFalse(view.AdmitAutomaticOpen(visible: false, hasOwner: true));
                Assert.IsFalse(view.AdmitAutomaticOpen(visible: true, hasOwner: false));
            }
            Assert.IsFalse(model.IsWorking, "Offscreen rendering must never start PowerShell or UAC.");
            Assert.IsTrue(Elements(view).OfType<System.Windows.Controls.TextBlock>().Any(text => text.Text == (language == "en" ? "Opening WinUtil…" : "Đang mở WinUtil…")));
            Assert.IsTrue(view.AdmitAutomaticOpen(visible: true, hasOwner: true));
            Assert.IsFalse(view.AdmitAutomaticOpen(visible: true, hasOwner: true), "No automatic re-prompt after cancellation, close, or tab revisit.");
        }
        finally { UiText.SetLanguage(previous); }
    }

    [TestMethod]
    public async Task OriginalInnerUiRetainsOperationalControlsAndFitsAllSixTabsAtScaledViewports()
    {
        var root = ConfigurationValidationTests.FindRoot();
        static string Quote(string value) => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";
        var fixture = Path.Combine(root, "tests", "Nexalyt.Tests", "WinUtilPresentationFixture.ps1");
        var command = "& ([scriptblock]::Create([IO.File]::ReadAllText(" + Quote(fixture) + "))) -Adapter " +
            Quote(Path.Combine(DirectoryPath, "embedding.ps1")) + " -Upstream " + Quote(Path.Combine(DirectoryPath, "winutil.upstream.ps1")) +
            " -Output " + Quote(Path.Combine(root, "artifacts", "winutil-interior-ui"));
        var start = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in new[] { "-NoProfile", "-STA", "-EncodedCommand", Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(command)) })
        { start.ArgumentList.Add(argument); }
        using var child = System.Diagnostics.Process.Start(start)!;
        var output = child.StandardOutput.ReadToEndAsync();
        var error = child.StandardError.ReadToEndAsync();
        await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(35));
        Assert.AreEqual(0, child.ExitCode, await error);
        StringAssert.Contains(await output, "PRESENTATION-FIXTURE-OK 336");
    }

    private static IEnumerable<DependencyObject> Elements(DependencyObject root)
    {
        yield return root;
        for (var index = 0; index < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); index++)
        { foreach (var child in Elements(System.Windows.Media.VisualTreeHelper.GetChild(root, index))) { yield return child; } }
    }

    private static IEnumerable<System.Windows.Controls.Button> FindButtons(DependencyObject root)
    {
        if (root is System.Windows.Controls.Button button) { yield return button; yield break; }
        for (var index = 0; index < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); index++)
        {
            foreach (var child in FindButtons(System.Windows.Media.VisualTreeHelper.GetChild(root, index))) { yield return child; }
        }
    }

    [STATestMethod]
    public void AllSixOriginalTabSurfacesParseWithoutShowingAWindowOrExecutingPowerShell()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var script = File.ReadAllText(Path.Combine(DirectoryPath, "winutil.upstream.ps1"));
        var match = Regex.Match(script, "(?ms)^\\$inputXML = @'\\r?\\n(.*?)^'@");
        Assert.IsTrue(match.Success);
        var window = (Window)XamlReader.Parse(match.Groups[1].Value);
        foreach (var name in new[] { "WPFTab1", "WPFTab2", "WPFTab3", "WPFTab4", "WPFTab5", "WPFTab6" })
        { Assert.IsNotNull(window.FindName(name), name); }
        Assert.IsFalse(window.IsLoaded);
        Assert.IsFalse(window.IsVisible);
        window.Close();
    }

    [STATestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OwnedHiddenWindowsAttachAndResizeWithoutRunningWinUtilOrRequestingUac(bool perMonitor)
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var previousDpi = perMonitor ? SetThreadDpiAwarenessContext(-4) : 0;
        if (perMonitor) { Assert.AreNotEqual(0, previousDpi); }
        try
        {
        var parameters = new System.Windows.Interop.HwndSourceParameters("Nexalyt owned hidden embedding fixture")
        { Width = 1000, Height = 700, PositionX = perMonitor ? -1400 : 380, PositionY = perMonitor ? 90 : -200, WindowStyle = 0 };
        using var parentWindow = new System.Windows.Interop.HwndSource(parameters);
        using var host = new WinUtilWindowHost { Visibility = Visibility.Hidden, Width = 240, Height = 160,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(73, 41, 0, 0) };
        var surface = new System.Windows.Controls.Grid();
        surface.Children.Add(host);
        void ArrangeSurface()
        {
            surface.Measure(new Size(1000, 700)); surface.Arrange(new Rect(0, 0, 1000, 700)); surface.UpdateLayout();
            // The top-level HWND remains hidden. After the observer marks the WPF
            // host visible, synchronize its layout to the actual child HWND.
            if (host.IsVisible) { host.UpdateWindowPos(); }
        }
        parentWindow.RootVisual = surface;
        ArrangeSurface();
        Assert.AreNotEqual(0, host.Handle);
        using var parentProcess = System.Diagnostics.Process.GetCurrentProcess();
        var fixture = Path.Combine(ConfigurationValidationTests.FindRoot(), "tests", "Nexalyt.Tests", "WinUtilEmbeddingFixture.ps1");
        var start = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"))
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in new[] { "-NoProfile", "-STA", "-ExecutionPolicy", "Bypass", "-File", fixture, "-Adapter", Path.Combine(DirectoryPath, "embedding.ps1"),
            "-ParentId", parentProcess.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "-ParentTicks", parentProcess.StartTime.ToUniversalTime().Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "-ParentHandle", host.Handle.ToInt64().ToString(System.Globalization.CultureInfo.InvariantCulture) })
        { start.ArgumentList.Add(argument); }
        start.ArgumentList.Add("-RejectAttach");
        using (var rejected = System.Diagnostics.Process.Start(start)!)
        {
            var rejectionOutput = rejected.StandardOutput.ReadToEndAsync();
            var rejectionError = rejected.StandardError.ReadToEndAsync();
            // The dispatcher pump has its own timeout; explicitly budget for cold
            // PowerShell and WPF startup on hosted Windows, without relaxing assertions.
            ProductExperienceTests.PumpFixtureTask(rejected.WaitForExitAsync(), TimeSpan.FromSeconds(15));
            Assert.AreEqual(0, rejected.ExitCode, rejectionError.GetAwaiter().GetResult());
            StringAssert.Contains(rejectionOutput.GetAwaiter().GetResult(), "REJECTED-BEFORE-SHOW");
        }
        start.ArgumentList.RemoveAt(start.ArgumentList.Count - 1);
        // Coordinate the owned windows without assuming their dispatcher timers run in lockstep.
        var eventPrefix = $@"Local\Nexalyt.EmbeddingFixture.{Guid.NewGuid():N}";
        using var advance = new EventWaitHandle(false, EventResetMode.AutoReset, eventPrefix + ".Advance");
        using var settled = new EventWaitHandle(false, EventResetMode.AutoReset, eventPrefix + ".Settled");
        using var closed = new EventWaitHandle(false, EventResetMode.ManualReset, eventPrefix + ".Closed");
        using var observedDrain = new EventWaitHandle(false, EventResetMode.AutoReset, eventPrefix + ".ObservedDrain");
        start.ArgumentList.Add("-GeometryEventPrefix");
        start.ArgumentList.Add(eventPrefix);
        using var child = System.Diagnostics.Process.Start(start)!;
        var output = child.StandardOutput.ReadToEndAsync();
        var error = child.StandardError.ReadToEndAsync();
        using var model = new MaintenanceViewModel();
        var view = new WinUtilEmbeddedView(model);
        var observed = view.ObserveSessionAsync(child, host);
        var drained = false;
        var attached = false;
        var retained = false;
        var resizeStage = 0;
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        timer.Tick += (_, _) =>
        {
            // Only acknowledge the actual status after ShowDialog returns, never a transient detach.
            if (!drained && closed.WaitOne(0) && !child.HasExited &&
                !host.ContainsChildFrom(child.Id) && view.SessionStatus.Contains("còn tác vụ", StringComparison.Ordinal))
            {
                drained = true;
                observedDrain.Set();
            }
            if (!attached && host.IsVisible && host.ContainsChildFrom(child.Id))
            {
                attached = true;
                var handle = host.Handle;
                parentWindow.RootVisual = null;
                parentWindow.RootVisual = surface;
                ArrangeSurface();
                retained = handle == host.Handle && host.ContainsChildFrom(child.Id);
                advance.Set();
                return;
            }
            if (!attached || resizeStage == 2 || !settled.WaitOne(0)) { return; }
            host.Width = resizeStage == 0 ? 420 : 180;
            host.Height = resizeStage == 0 ? 260 : 120;
            ArrangeSurface();
            resizeStage++;
            advance.Set();
        };
        timer.Start();
        try { ProductExperienceTests.PumpFixtureTask(observed.WaitAsync(TimeSpan.FromSeconds(25)), TimeSpan.FromSeconds(26)); }
        finally { timer.Stop(); }
        Assert.AreEqual(0, child.ExitCode, error.GetAwaiter().GetResult());
        Assert.IsTrue(drained, "Closing the child window must show remaining-work status until process exit.");
        Assert.IsTrue(attached, "The owned child must attach to the real HwndHost.");
        Assert.IsTrue(retained, "Removing and restoring the visual must retain the host and child.");
        Assert.AreEqual(2, resizeStage, "Owned host must grow and shrink before geometry verification.");
        StringAssert.Contains(output.GetAwaiter().GetResult(), "EMBEDDED-FIXTURE-OK");
        }
        finally
        {
            if (perMonitor) { Assert.AreNotEqual(0, SetThreadDpiAwarenessContext(previousDpi), "Restore only this fixture thread's prior context."); }
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetThreadDpiAwarenessContext(nint context);
    [TestMethod]
    public async Task AdministrationWorkKeepsNexalytBusyUntilTheEmbeddedProcessFinishes()
    {
        using var model = new MaintenanceViewModel();
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = model.RunEmbeddedWinUtilAsync(() => done.Task);
        Assert.IsTrue(model.IsWorking);
        Assert.IsTrue(model.EmbeddedWinUtilOpen);
        Assert.IsFalse(model.CanManage);
        model.WinUtilCloseRequest = (_, _) => Task.FromResult(0);
        using var cancel = new CancellationTokenSource(50);
        await Assert.ThrowsAsync<OperationCanceledException>(() => model.CloseEmbeddedWinUtilAsync(false, cancel.Token));
        Assert.IsTrue(model.IsWorking, "A refused idle-close request must keep ownership of the running process.");
        var stopRequested = false;
        model.WinUtilCloseRequest = (stop, _) => { stopRequested = stop; return Task.FromResult(1); };
        Assert.IsTrue(await model.CloseEmbeddedWinUtilAsync(true, CancellationToken.None));
        Assert.IsTrue(stopRequested);
        Assert.IsTrue(model.IsWorking, "An accepted close still waits for normal process exit.");
        done.SetResult();
        await run;
        Assert.IsFalse(model.IsWorking);
        Assert.IsFalse(model.EmbeddedWinUtilOpen);
        Assert.IsTrue(model.CanManage);
    }
}
