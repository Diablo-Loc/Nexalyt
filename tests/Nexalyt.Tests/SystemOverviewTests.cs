using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Desktop;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Tests;

[TestClass]
public sealed class SystemOverviewTests
{
    private static readonly string[] ExpectedValues = ["Windows fixture 99.1", "Arm64", "X64", ".NET fixture", "2"];
    private static readonly string[] PartialValues = ["N/A", "N/A", "X64", "N/A", "N/A"];
    private static readonly DateTimeOffset CaptureTime = new(2026, 11, 4, 7, 0, 0, TimeSpan.FromHours(7));

    [TestMethod]
    public void SnapshotReadsEachSuppliedFieldOnceWithoutParsingOrPolling()
    {
        var calls = 0;
        var overview = SystemOverview.Read(() => { calls++; return " Windows fixture 99.1 "; },
            () => { calls++; return "Arm64"; }, () => { calls++; return "X64"; },
            () => { calls++; return ".NET fixture"; }, () => { calls++; return 2; }, CaptureTime);
        Assert.AreEqual(CaptureTime.ToUniversalTime(), overview.CapturedAtUtc);
        CollectionAssert.AreEqual(ExpectedValues, overview.Entries.Select(entry => entry.Value).ToArray());
        Assert.IsTrue(overview.Entries.All(entry => entry.Status == "Reported"));
        for (var i = 0; i < 1000; i++) { Assert.HasCount(5, overview.Entries); }
        Assert.AreEqual(5, calls);
        Assert.AreSame(overview.Entries[0], overview.PlatformEntries[0]);
        Assert.AreSame(overview.Entries[1], overview.PlatformEntries[1]);
        var boundary = SystemOverview.Read(() => new string('x', 256), () => "X64", () => "X64", () => ".NET", () => -1, CaptureTime);
        Assert.AreEqual(256, boundary.Entries[0].Value.Length);
        Assert.AreEqual("N/A", boundary.Entries[^1].Value);
        StringAssert.Contains(overview.Notice, "not physical cores");
        StringAssert.Contains(overview.Entries[^1].Scope, "affinity and CPU quotas");
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<SystemOverviewEntry>)overview.Entries).Clear());
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    public void MissingAndUnsafeMetadataRemainUnavailableWhileOtherFieldsSurvive(int scenario)
    {
        string? input = scenario switch { 0 => null, 1 => "", 2 => " ", 3 => "bad\nline", 4 => "bad\u202Etext", _ => "bad\uD800text" };
        var overview = SystemOverview.Read(() => input, () => throw new UnauthorizedAccessException("private-path"),
            () => "X64", () => new string('x', 257), () => 0, CaptureTime);
        CollectionAssert.AreEqual(PartialValues, overview.Entries.Select(entry => entry.Value).ToArray());
        Assert.AreEqual("Reported", overview.Entries[2].Status);
        Assert.IsTrue(overview.Entries.Where((_, i) => i != 2).All(entry => entry.Status == "Unavailable"));
        Assert.IsFalse(string.Join("", overview.Entries).Contains("private-path", StringComparison.Ordinal));
        Assert.IsTrue(overview.Entries.All(entry => entry.Value.Length <= 256));
    }

    [STATestMethod]
    public void ActualOverviewMarkupShowsSuppliedMetadataAndDefaultIsUnavailableWithoutCapture()
    {
        // No Window.Show, hardware reader, live API, power listener or startup routine is invoked.
        var root = XElement.Load(System.IO.Path.Combine(FindRoot(), "src/Nexalyt.Desktop/MainWindow.xaml"));
        XNamespace wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var fragment = root.Descendants(wpf + "GroupBox").Single(element => (string?)element.Attribute(x + "Name") == "SystemOverviewPanel");
        fragment.SetAttributeValue(XNamespace.Xmlns + "x", x.NamespaceName);
        fragment.SetAttributeValue(XNamespace.Xmlns + "local", "clr-namespace:Nexalyt.Desktop;assembly=Nexalyt");
        var view = (GroupBox)XamlReader.Parse(fragment.ToString());
        var overview = SystemOverview.Read(() => "Fixture Windows", () => "X64", () => "X64", () => ".NET fixture", () => 8, CaptureTime);
        var model = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System), systemOverview: overview);
        var missingModel = new MainViewModel(new InactiveMeasurementProvider(TimeProvider.System));
        try
        {
            view.DataContext = model;
            view.Measure(new Size(480, 2000)); view.Arrange(new Rect(0, 0, 480, 2000)); view.UpdateLayout();
            var panel = (StackPanel)view.Content;
            var items = (ItemsControl)panel.Children[0];
            Assert.HasCount(overview.Entries.Count, items.Items);
            var presenter = (ContentPresenter)items.ItemContainerGenerator.ContainerFromIndex(0);
            presenter.ApplyTemplate();
            Assert.AreEqual("Operating system", new System.Windows.Automation.Peers.FrameworkElementAutomationPeer(presenter).GetName());
            var row = (WrapPanel)System.Windows.Media.VisualTreeHelper.GetChild(presenter, 0);
            Assert.AreEqual("Operating system: ", ((TextBlock)row.Children[0]).Text);
            Assert.AreEqual("Fixture Windows", ((TextBlock)row.Children[1]).Text);
            var details = (Expander)panel.Children[1]; Assert.IsFalse(details.IsExpanded);
            Assert.IsTrue(model.Cards.All(card => card.ValueText == "N/A"));
            Assert.IsFalse(model.CanStartMonitoring);
            Assert.IsFalse(model.DiagnosticsEnabled);
            view.DataContext = missingModel;
            Assert.IsTrue(((MainViewModel)view.DataContext).Overview.Entries.All(entry => entry.Status == "Unavailable" && entry.Value == "N/A"));
            Assert.IsNull(((MainViewModel)view.DataContext).Overview.CapturedAtUtc);
        }
        finally { view.DataContext = null; model.DisposeAsync().AsTask().GetAwaiter().GetResult(); missingModel.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
    }

    private static string FindRoot()
    {
        var directory = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !System.IO.File.Exists(System.IO.Path.Combine(directory.FullName, "Nexalyt.slnx"))) { directory = directory.Parent; }
        return directory?.FullName ?? throw new InvalidOperationException("Repository root missing");
    }
}
