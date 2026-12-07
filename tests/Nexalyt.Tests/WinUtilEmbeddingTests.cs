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
    private static readonly string[] ExpectedArguments = new[] { "-NoProfile", "-STA", "-ExecutionPolicy", "Bypass", "-File",
            @"C:\Program Files\Nexalyt\ui\ThirdParty\WinUtil\winutil.nexalyt.ps1", "-NexalytParentId", "456", "-NexalytParentTicks", "789", "-NexalytParentHandle", "123" };
    private static string DirectoryPath => Path.Combine(ConfigurationValidationTests.FindRoot(), "src", "Nexalyt.Desktop", "ThirdParty", "WinUtil");

    [TestMethod]
    public void CompiledAdapterRetainsTheEntirePinnedUpstreamAfterRemovingOnlyEmbeddingPatches()
    {
        var upstream = File.ReadAllText(Path.Combine(DirectoryPath, "winutil.upstream.ps1")).Replace("\r\n", "\n");
        var hosted = File.ReadAllText(Path.Combine(DirectoryPath, "winutil.nexalyt.ps1")).Replace("\r\n", "\n");
        WinUtilEmbeddedView.VerifyScript(Path.Combine(DirectoryPath, "winutil.nexalyt.ps1"));
        var adapter = File.ReadAllText(Path.Combine(DirectoryPath, "embedding.ps1")).Replace("\r\n", "\n");
        hosted = hosted.Replace(adapter, "", StringComparison.Ordinal)
            .Replace("    [int]$NexalytParentId,\n    [long]$NexalytParentTicks,\n    [long]$NexalytParentHandle,\n", "", StringComparison.Ordinal)
            .Replace("\n$sync.NexalytHost = @{ Id = $NexalytParentId; Ticks = $NexalytParentTicks; Handle = $NexalytParentHandle }", "", StringComparison.Ordinal)
            .Replace("    Initialize-NexalytEmbedding\n", "", StringComparison.Ordinal);
        Assert.AreEqual(upstream, hosted, "Every original UI, function, catalog, preset and asset must remain intact.");
    }

    [TestMethod]
    public void HostLaunchPassesOnlyTheFixedUiScriptAndWindowIdentityWithoutSelectingOperations()
    {
        var start = WinUtilEmbeddedView.StartInfo(@"C:\Program Files\Nexalyt\ui\ThirdParty\WinUtil\winutil.nexalyt.ps1", 123, 456, 789);
        Assert.AreEqual("runas", start.Verb);
        Assert.IsTrue(start.UseShellExecute);
        CollectionAssert.AreEqual(ExpectedArguments, start.ArgumentList.ToArray());
        Assert.Throws<ArgumentException>(() => WinUtilEmbeddedView.StartInfo("unused", 0, 456, 789));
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
    public void OwnedHiddenWindowsAttachAndResizeWithoutRunningWinUtilOrRequestingUac()
    {
        using var dispatcher = new ProductExperienceTests.FixtureDispatcherContext();
        var parameters = new System.Windows.Interop.HwndSourceParameters("Nexalyt owned hidden embedding fixture")
        { Width = 240, Height = 160, WindowStyle = 0 };
        using var parentWindow = new System.Windows.Interop.HwndSource(parameters);
        using var host = new WinUtilWindowHost { Visibility = Visibility.Hidden };
        parentWindow.RootVisual = host;
        host.Measure(new Size(240, 160));
        host.Arrange(new Rect(0, 0, 240, 160));
        host.UpdateLayout();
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
            ProductExperienceTests.PumpFixtureTask(rejected.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(25)));
            Assert.AreEqual(0, rejected.ExitCode, rejectionError.GetAwaiter().GetResult());
            StringAssert.Contains(rejectionOutput.GetAwaiter().GetResult(), "REJECTED-BEFORE-SHOW");
        }
        start.ArgumentList.RemoveAt(start.ArgumentList.Count - 1);
        using var child = System.Diagnostics.Process.Start(start)!;
        var output = child.StandardOutput.ReadToEndAsync();
        var error = child.StandardError.ReadToEndAsync();
        using var model = new MaintenanceViewModel();
        var view = new WinUtilEmbeddedView(model);
        var observed = view.ObserveSessionAsync(child, host);
        var drained = false;
        var attached = false;
        var retained = false;
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        timer.Tick += (_, _) =>
        {
            drained |= view.SessionStatus.Contains("còn tác vụ", StringComparison.Ordinal);
            if (attached || !host.ContainsChildFrom(child.Id)) { return; }
            attached = true;
            var handle = host.Handle;
            parentWindow.RootVisual = null;
            parentWindow.RootVisual = host;
            host.Measure(new Size(240, 160));
            host.Arrange(new Rect(0, 0, 240, 160));
            host.UpdateLayout();
            retained = handle == host.Handle && host.ContainsChildFrom(child.Id);
        };
        timer.Start();
        try { ProductExperienceTests.PumpFixtureTask(observed.WaitAsync(TimeSpan.FromSeconds(25))); }
        finally { timer.Stop(); }
        Assert.IsTrue(drained, "Closing the child window must show remaining-work status until process exit.");
        Assert.IsTrue(attached, "The owned child must attach to the real HwndHost.");
        Assert.IsTrue(retained, "Removing and restoring the visual must retain the host and child.");
        Assert.AreEqual(0, child.ExitCode, error.GetAwaiter().GetResult());
        StringAssert.Contains(output.GetAwaiter().GetResult(), "EMBEDDED-FIXTURE-OK");
    }
    [TestMethod]
    public async Task AdministrationWorkKeepsNexalytBusyUntilTheEmbeddedProcessFinishes()
    {
        using var model = new MaintenanceViewModel();
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = model.RunEmbeddedWinUtilAsync(() => done.Task);
        Assert.IsTrue(model.IsWorking);
        Assert.IsFalse(model.CanManage);
        done.SetResult();
        await run;
        Assert.IsFalse(model.IsWorking);
        Assert.IsTrue(model.CanManage);
    }
}
