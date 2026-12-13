using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Desktop;
using Tomlyn;
using Tomlyn.Model;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Nexalyt.Tests;

[TestClass]
[TestCategory("Configuration")]
public sealed partial class ConfigurationValidationTests
{
    [TestMethod]
    public void EveryRepositoryYamlAndTomlFileParses()
    {
        var root = FindRoot();
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "config/source-archive-manifest.json")));
        var count = 0;
        foreach (var entry in manifest.RootElement.GetProperty("files").EnumerateArray())
        {
            var relative = entry.GetString()!;
            var extension = Path.GetExtension(relative);
            if (extension is not ".yml" and not ".yaml" and not ".toml")
            {
                continue;
            }

            var text = File.ReadAllText(Path.Combine(root, relative));
            switch (extension)
            {
                case ".yml":
                case ".yaml":
                    ValidateYaml(text);
                    count++;
                    break;
                case ".toml":
                    Assert.IsFalse(Toml.Parse(text).HasErrors, relative);
                    count++;
                    break;
            }
        }

        Assert.IsTrue(count >= 2, "Expected workflow YAML and Codex TOML validation.");
    }

    [TestMethod]
    public void MalformedAndDuplicateYamlAreRejected()
    {
        Assert.Throws<YamlException>(() => ValidateYaml("jobs: [unterminated"));
        Assert.Throws<YamlException>(() => ValidateYaml("name: a\nname: b\n"));
        Assert.Throws<InvalidDataException>(() => ValidateYaml("---\na: b\n---\nc: d\n"));
    }

    [TestMethod]
    public void MalformedAndDuplicateTomlAreRejected()
    {
        Assert.IsTrue(Toml.Parse("value = [").HasErrors);
        Assert.IsTrue(Toml.Parse("value = 1\nvalue = 2\n").HasErrors);
    }

    [TestMethod]
    public void WorkflowKeepsReadOnlyPermissionsAndPinnedActions()
    {
        var text = File.ReadAllText(Path.Combine(FindRoot(), ".github/workflows/ci.yml"));
        var mapping = ValidateYaml(text);
        Assert.IsTrue(ValidateWorkflowPolicy(mapping) >= 3);
        StringAssert.Contains(text, "./scripts/verify.ps1");
    }

    [TestMethod]
    public void InlineFlowAndJobOverridesCannotBypassWorkflowPolicy()
    {
        const string root = "permissions: {contents: read}\n";
        Assert.ThrowsExactly<InvalidDataException>(() => ValidateWorkflowPolicy(ValidateYaml(
            root + "jobs:\n  build:\n    steps:\n      - uses: actions/checkout@main\n")));
        Assert.ThrowsExactly<InvalidDataException>(() => ValidateWorkflowPolicy(ValidateYaml(
            root + "jobs: {build: {steps: [{uses: actions/checkout@main}]}}\n")));
        Assert.ThrowsExactly<InvalidDataException>(() => ValidateWorkflowPolicy(ValidateYaml(
            root + "jobs: {build: {permissions: {contents: write}}}\n")));
        Assert.ThrowsExactly<InvalidDataException>(() => ValidateWorkflowPolicy(ValidateYaml(
            root + "on: {pull_request_target: {}}\n")));
    }

    [TestMethod]
    public void CodexAndResearchConfigurationCannotActivateRea()
    {
        var root = FindRoot();
        var config = Toml.ToModel(File.ReadAllText(Path.Combine(root, ".codex/config.toml")));
        Assert.AreEqual("on-request", config["approval_policy"]);
        Assert.AreEqual("workspace-write", config["sandbox_mode"]);
        Assert.AreEqual(false, ((TomlTable)config["sandbox_workspace_write"])["network_access"]);
        Assert.IsFalse(config.ContainsKey("mcp_servers"));
        using var research = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "config/research-tools.json")));
        var tool = research.RootElement.GetProperty("tools")[0];
        Assert.IsFalse(tool.GetProperty("activationApproved").GetBoolean());
        Assert.IsFalse(tool.GetProperty("productionDependency").GetBoolean());
    }

    [TestMethod]
    public void ModuleLedgerPreservesNineCanonicalProductGroups()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(FindRoot(), "config/module-gates.json")));
        Assert.IsFalse(ledger.RootElement.GetProperty("runtimeAuthorization").GetBoolean());
        var modules = ledger.RootElement.GetProperty("modules").EnumerateArray().ToArray();
        Assert.AreEqual(9, modules.Length);
        string[] expected = ["system-overview", "hardware-monitor", "gaming-benchmark", "diagnostics",
            "safe-cleaner", "app-startup", "windows-health-repair", "safe-optimization", "history-recovery"];
        CollectionAssert.AreEquivalent(expected, modules.Select(m => m.GetProperty("id").GetString()).ToArray());
        Assert.IsTrue(modules.All(m => m.GetProperty("humanReview").GetString() == "pending"));
    }

    private static YamlMappingNode ValidateYaml(string text)
    {
        // Syntax/node parsing only: no arbitrary object deserialization or external resources.
        var yaml = new YamlStream();
        using var reader = new StringReader(text);
        yaml.Load(reader);
        if (yaml.Documents.Count != 1 || yaml.Documents[0].RootNode is not YamlMappingNode mapping)
        {
            throw new InvalidDataException("Configuration must be one YAML mapping document.");
        }

        return mapping;
    }

    private static int ValidateWorkflowPolicy(YamlMappingNode root)
    {
        if (!root.Children.ContainsKey(new YamlScalarNode("permissions")))
        {
            throw new InvalidDataException("Explicit read-only CI permissions required.");
        }

        var pending = new Stack<YamlNode>();
        var visited = new HashSet<YamlNode>(ReferenceEqualityComparer.Instance);
        pending.Push(root);
        var actions = 0;
        while (pending.TryPop(out var node))
        {
            if (!visited.Add(node))
            {
                continue;
            }

            if (node is YamlScalarNode { Value: "pull_request_target" })
            {
                throw new InvalidDataException("Untrusted CI trigger.");
            }

            if (node is YamlMappingNode mapping)
            {
                foreach (var pair in mapping.Children)
                {
                    var key = (pair.Key as YamlScalarNode)?.Value;
                    if (key == "pull_request_target" ||
                        (key == "uses" && (pair.Value is not YamlScalarNode action ||
                            !PinnedAction().IsMatch(action.Value ?? string.Empty))))
                    {
                        throw new InvalidDataException("Untrusted CI trigger or unpinned action.");
                    }

                    if (key == "uses")
                    {
                        actions++;
                    }

                    if (key == "permissions" && (pair.Value is not YamlMappingNode permissions ||
                        permissions.Children.Any(permission =>
                            (permission.Key as YamlScalarNode)?.Value != "contents" ||
                            (permission.Value as YamlScalarNode)?.Value != "read")))
                    {
                        throw new InvalidDataException("Unexpected CI permissions at workflow or job scope.");
                    }

                    pending.Push(pair.Value);
                }
            }
            else if (node is YamlSequenceNode sequence)
            {
                foreach (var child in sequence.Children)
                {
                    pending.Push(child);
                }
            }
        }

        return actions;
    }

    internal static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Nexalyt.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Nexalyt repository root not found.");
    }

    [TestMethod]
    public void DashboardXamlBindingsResolveToTypedViewModelAndCardsWithoutUiLaunch()
    {
        var document = XDocument.Load(Path.Combine(FindRoot(), "src/Nexalyt.Desktop/MainWindow.xaml"));
        var count = 0;
        foreach (var element in document.Descendants())
        {
            var properties = element.Attributes().Where(attribute => attribute.Value.StartsWith("{Binding ", StringComparison.Ordinal))
                .Where(attribute => !attribute.Value.Contains("RelativeSource=", StringComparison.Ordinal) &&
                    !attribute.Value.StartsWith("{Binding Source=", StringComparison.Ordinal))
                .Select(attribute => attribute.Value[9..^1].Split(',').Select(option => option.Trim())
                    .FirstOrDefault(option => option.StartsWith("ElementName=", StringComparison.Ordinal))
                    ?? attribute.Value[9..^1].Split(',')[0]).ToList();
            if (element.Name.LocalName == "Binding" && element.Attribute("Path") is { } path) { properties.Add(path.Value); }
            foreach (var property in properties)
            {
                if (property.StartsWith("StringFormat=", StringComparison.Ordinal)) { continue; }
                if (property.StartsWith("ElementName=", StringComparison.Ordinal))
                {
                    XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
                    Assert.IsTrue(document.Descendants().Any(target => target.Attribute(xaml + "Name")?.Value == property[12..]));
                    count++;
                    continue;
                }
                var ownerTemplate = element.AncestorsAndSelf().FirstOrDefault(parent => parent.Name.LocalName == "DataTemplate" &&
                    (parent.Attribute("DataType") is not null || parent.Parent?.Name.LocalName == "DataGrid.RowDetailsTemplate"));
                XNamespace names = "http://schemas.microsoft.com/winfx/2006/xaml";
                var counterGrid = element.Ancestors().Any(parent => parent.Name.LocalName == "DataGrid" &&
                    parent.Attribute(names + "Name")?.Value is "PerformanceCounterGrid" or "HistoryCounterGrid");
                var maintenanceGrid = element.Ancestors().Any(parent => parent.Name.LocalName == "DataGrid" &&
                    parent.Attribute(names + "Name")?.Value == "MaintenanceHistoryGrid");
                var type = maintenanceGrid && element.Name.LocalName == "DataGridTextColumn" ? typeof(MaintenanceHistoryEntry)
                    : counterGrid && (element.Name.LocalName == "DataGridTextColumn" ||
                    element.Ancestors().Any(parent => parent.Name.LocalName == "DataGrid.RowStyle")) ? typeof(PerformanceCounterRow)
                    : element.Name.LocalName == "DataGridTextColumn" || element.Ancestors().Any(parent => parent.Name.LocalName == "DataGrid.RowStyle")
                    ? typeof(Nexalyt.Contracts.MetricObservation)
                    : element.Ancestors().Any(parent => parent.Name.LocalName == "ItemsControl.ItemContainerStyle" &&
                        parent.Parent?.Attribute("ItemsSource")?.Value == "{Binding Cards}")
                        ? typeof(MetricCard)
                    : element.Ancestors().Any(parent => parent.Name.LocalName == "ItemsControl.ItemContainerStyle" &&
                        parent.Parent?.Attribute("ItemsSource")?.Value is "{Binding Overview.PlatformEntries}" or "{Binding Overview.Entries}" or "{Binding HardwareCoverage}")
                        ? typeof(SystemOverviewEntry)
                    : element.Ancestors().Any(parent => parent.Name.LocalName == "ItemsControl.ItemContainerStyle" &&
                        parent.Parent?.Attribute("ItemsSource")?.Value == "{Binding Records}")
                        ? typeof(GpuAdapterCard)
                    : element.Ancestors().Any(parent => parent.Name.LocalName == "ItemsControl.ItemContainerStyle" &&
                        parent.Parent?.Attribute("ItemsSource")?.Value == "{Binding GpuDescriptionGroups}")
                        ? typeof(GpuDescriptionGroup)
                    : ownerTemplate?.Attribute("DataType")?.Value switch
                    {
                        "{x:Type local:MainViewModel+OverviewGpuChoice}" => typeof(MainViewModel.OverviewGpuChoice),
                        "{x:Type local:MainViewModel+OverviewDimmReading}" => typeof(MainViewModel.OverviewDimmReading),
                        "{x:Type local:RamRecordingSession}" => typeof(RamRecordingSession),
                        "{x:Type local:MetricCard}" => typeof(MetricCard),
                        "{x:Type local:SystemOverviewEntry}" => typeof(SystemOverviewEntry),
                        "{x:Type local:GpuAdapterCard}" => typeof(GpuAdapterCard),
                        "{x:Type local:GpuDescriptionGroup}" => typeof(GpuDescriptionGroup),
                        "{x:Type local:PerformanceCounterRow}" => typeof(PerformanceCounterRow),
                        "{x:Type local:ProcessResourceDisplay}" => typeof(ProcessResourceDisplay),
                        "{x:Type local:SensorDisplayGroup}" => typeof(SensorDisplayGroup),
                        "{x:Type local:SensorCategoryDisplay}" => typeof(SensorCategoryDisplay),
                        "{x:Type local:SensorRowDisplay}" => typeof(SensorRowDisplay),
                        null when ownerTemplate?.Parent?.Name.LocalName == "DataGrid.RowDetailsTemplate" => typeof(Nexalyt.Contracts.MetricObservation),
                        null when ownerTemplate is null => typeof(MainViewModel),
                        _ => throw new InvalidDataException("Unexpected untyped template"),
                    };
                foreach (var part in property.Split('.'))
                {
                    var info = type.GetProperty(part) ?? (type.IsInterface
                        ? type.GetInterfaces().Select(parent => parent.GetProperty(part)).FirstOrDefault(item => item is not null)
                        : null);
                    Assert.IsNotNull(info, type.Name + "." + part);
                    type = info.PropertyType;
                }
                count++;
            }
        }

        Assert.IsTrue(count >= 13);
        var template = document.Descendants().Single(element => element.Name.LocalName == "DataTemplate" &&
            element.Attribute("DataType")?.Value == "{x:Type local:MetricCard}");
        Assert.AreEqual("{x:Type local:MetricCard}", template.Attribute("DataType")!.Value);
        var history = document.Descendants().Single(element => element.Name.LocalName == "DataGrid" &&
            element.Attributes().Any(attribute => attribute.Name.LocalName == "Name" && attribute.Value == "HistoryGrid"));
        foreach (var grid in document.Descendants().Where(element => element.Name.LocalName == "DataGrid"))
        {
            Assert.AreEqual("True", grid.Attribute("IsReadOnly")!.Value);
            Assert.AreEqual("True", grid.Attribute("EnableRowVirtualization")!.Value);
            Assert.AreEqual("True", grid.Attribute("EnableColumnVirtualization")!.Value);
            Assert.AreEqual("Recycling", grid.Attribute("VirtualizingPanel.VirtualizationMode")!.Value);
        }
        Assert.AreEqual("True", history.Attribute("IsReadOnly")!.Value);
        Assert.AreEqual("True", history.Attribute("EnableRowVirtualization")!.Value);
        Assert.AreEqual("Recycling", history.Attribute("VirtualizingPanel.VirtualizationMode")!.Value);
        Assert.AreEqual("False", history.Attribute("CanUserSortColumns")!.Value);
        var valueColumn = history.Descendants().Single(element => element.Name.LocalName == "DataGridTextColumn" && element.Attribute("Binding")?.Value.StartsWith("{Binding Measurement.Value,", StringComparison.Ordinal) == true);
        Assert.AreEqual("{Binding Measurement.Value, TargetNullValue=N/A, StringFormat={}{0:0.##}}", valueColumn.Attribute("Binding")!.Value);
        var timeColumn = history.Descendants().Single(element => element.Name.LocalName == "DataGridTextColumn" && element.Attribute("Binding")?.Value.StartsWith("{Binding Measurement.TimestampUtc,", StringComparison.Ordinal) == true);
        Assert.AreEqual("{Binding Measurement.TimestampUtc, StringFormat='{}{0:yyyy-MM-dd HH:mm:ss.fff} UTC'}", timeColumn.Attribute("Binding")!.Value);
        Assert.AreEqual("Single", history.Attribute("SelectionMode")!.Value);
        Assert.AreEqual("VisibleWhenSelected", history.Attribute("RowDetailsVisibilityMode")!.Value);
        Assert.AreEqual(4, history.Descendants().Count(element => element.Name.LocalName == "DataGridTextColumn"));
        foreach (var path in TechnicalBindings)
        {
            var fields = document.Descendants().Where(element => element.Attribute("Text")?.Value.StartsWith(
                "{Binding " + path, StringComparison.Ordinal) == true).ToArray();
            Assert.IsTrue(fields.Length > 0, path);
            Assert.IsTrue(fields.All(field => field.Ancestors().Any(parent => parent.Name.LocalName == "Expander" &&
                (parent.Attribute("Header")?.Value.StartsWith("Advanced Details", StringComparison.Ordinal) == true ||
                    path == "HistorySummary" && parent.Attribute("Header")?.Value == "Giới hạn lịch sử") &&
                parent.Attribute("IsExpanded")?.Value == "False")), path);
        }
    }

    [TestMethod]
    public void DashboardKeepsSemanticThemeAccessibleActionsAndInactiveComposition()
    {
        var root = FindRoot();
        var document = XDocument.Load(Path.Combine(root, "src/Nexalyt.Desktop/MainWindow.xaml"));
        Assert.AreEqual("{DynamicResource Nexalyt.Dashboard}", document.Root!.Attribute("Style")!.Value);
        var themeSource = document.Root.Element(document.Root.Name.Namespace + "Window.Resources")!
            .Element(document.Root.Name.Namespace + "ResourceDictionary")!
            .Element(document.Root.Name.Namespace + "ResourceDictionary.MergedDictionaries")!
            .Elements().Single().Attribute("Source")!.Value;
        Assert.AreEqual("Themes/Dashboard.xaml", themeSource);
        XNamespace names = "http://schemas.microsoft.com/winfx/2006/xaml";
        var sharedCard = document.Descendants().Single(element => element.Attribute(names + "Key")?.Value == "Nexalyt.MetricCardTemplate");
        Assert.AreEqual("{x:Type local:MetricCard}", sharedCard.Attribute("DataType")!.Value);
        foreach (var controlName in new[] { "MetricCards", "HistorySampleCards" })
        {
            var control = document.Descendants().Single(element => element.Attribute(names + "Name")?.Value == controlName);
            Assert.AreEqual("{StaticResource Nexalyt.MetricCardTemplate}", control.Attribute("ItemTemplate")!.Value);
        }
        var theme = XDocument.Load(Path.Combine(root, "src/Nexalyt.Desktop", themeSource));
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var windowStyle = theme.Descendants().Single(element => element.Attribute(xaml + "Key")?.Value == "Nexalyt.Dashboard");
        Assert.AreEqual("{DynamicResource Nexalyt.SurfaceBrush}", windowStyle.Elements().Single(element => element.Attribute("Property")?.Value == "Background").Attribute("Value")!.Value);
        Assert.AreEqual("{DynamicResource Nexalyt.TextBrush}", windowStyle.Elements().Single(element => element.Attribute("Property")?.Value == "Foreground").Attribute("Value")!.Value);
        foreach (var key in new[] { "Surface", "Text", "Panel", "Border", "Accent" })
        { Assert.IsNotNull(theme.Descendants().Single(element => element.Attribute(xaml + "Key")?.Value == "Nexalyt." + key + "Brush")); }
        Assert.IsFalse(theme.Descendants().Any(element => element.Name.LocalName is "Storyboard" or "DropShadowEffect" or "BlurEffect"));
        Assert.AreEqual("True", document.Root.Attribute("UseLayoutRounding")!.Value);
        Assert.AreEqual("{Binding ElementName=DashboardTabs}", document.Root.Attribute("FocusManager.FocusedElement")!.Value);
        var monitoringDetails = document.Descendants().Single(element => element.Attribute(xaml + "Name")?.Value == "RefreshPanel");
        Assert.IsTrue(monitoringDetails.Ancestors().Any(element => element.Attribute(xaml + "Name")?.Value == "DetailsTab"));
        Assert.IsFalse(document.Descendants().Any(element => element.Attribute(xaml + "Name")?.Value == "MonitorStatusDetails"));
        foreach (var grid in document.Descendants().Where(element => element.Name.LocalName == "DataGrid"))
        { Assert.AreEqual("Once", grid.Attribute("KeyboardNavigation.TabNavigation")!.Value); }
        var manifest = XDocument.Load(Path.Combine(root, "src/Nexalyt.Desktop/app.manifest"));
        XNamespace settings = "http://schemas.microsoft.com/SMI/2016/WindowsSettings";
        Assert.AreEqual("PerMonitorV2", manifest.Descendants(settings + "dpiAwareness").Single().Value);
        XNamespace presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var buttons = document.Descendants(presentation + "Button").ToArray();
        foreach (var required in new[] { "StartRecordingButton", "StopRecordingButton", "ClearRecordingButton", "RefreshFilesButton", "OpenFileButton", "DeleteFileButton" })
        { Assert.IsTrue(buttons.Any(button => button.Attribute(xaml + "Name")?.Value == required)); }
        foreach (var button in buttons)
        {
            var content = button.Attribute("Content")?.Value;
            // Localized text and icon-only named actions need an accessible name,
            // not an English underscore mnemonic embedded in every label.
            // The session row's displayed label supplies the accessible name for that exact recording.
            Assert.IsTrue(content == "{Binding Label}" && button.Attribute("Click")?.Value == "OnShowRamSession" ||
                !string.IsNullOrWhiteSpace(button.Attribute("AutomationProperties.Name")?.Value) || !string.IsNullOrWhiteSpace(content));
            if (button.Attribute("Click") is { } click)
            {
                Assert.IsNotNull(typeof(MainWindow).GetMethod(click.Value,
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic));
            }
            else
            {
                Assert.IsTrue(button.Attribute(xaml + "Name")!.Value is "StartRecordingButton" or "StopRecordingButton");
                Assert.IsTrue(button.Attribute("IsEnabled")!.Value is "{Binding CanStartRecording}" or "{Binding CanStopRecording}");
            }
        }

        var composition = File.ReadAllText(Path.Combine(root, "src/Nexalyt.Desktop/App.xaml.cs"));
        StringAssert.Contains(composition, "new InactiveMeasurementProvider(");
        Assert.IsFalse(composition.Contains("new WindowsObservationProvider(", StringComparison.Ordinal));
        var lifecycle = File.ReadAllText(Path.Combine(root, "src/Nexalyt.Desktop/MainWindow.xaml.cs"));
        var closing = lifecycle[lifecycle.IndexOf("private async void OnClosing", StringComparison.Ordinal)..];
        StringAssert.Contains(closing, "var stop = _viewModel.StopAsync();");
        StringAssert.Contains(closing, "await DrainForCloseAsync(stop, trialCancel, maintenanceStop, cpuStop,");
        StringAssert.Contains(closing, "_cancelDevelopmentTrial?.Invoke()");
        StringAssert.Contains(closing, "gamingStop, diagnosticsStop, StopOptionalGpuAsync(), acerStop,");
        Assert.IsTrue(closing.IndexOf("var stop = _viewModel.StopAsync();", StringComparison.Ordinal) <
            closing.IndexOf("_cancelDevelopmentTrial?.Invoke()", StringComparison.Ordinal), "Close must fence Live before invoking guard cancellation.");
        Assert.IsTrue(closing.IndexOf("var stop = _viewModel.StopAsync();", StringComparison.Ordinal) <
            closing.IndexOf("_maintenance.StopForCloseAsync();", StringComparison.Ordinal), "Close must fence Live before maintenance drain can yield.");
        StringAssert.Contains(lifecycle, "await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Background);");
        StringAssert.Contains(lifecycle, "if (_viewModel.RequiresPowerNotifications)");
        StringAssert.Contains(lifecycle, "SystemEvents.PowerModeChanged += OnPowerModeChanged;");
        StringAssert.Contains(lifecycle, "SystemEvents.PowerModeChanged -= OnPowerModeChanged;");
        Assert.IsTrue(lifecycle.IndexOf("SystemEvents.PowerModeChanged += OnPowerModeChanged;", StringComparison.Ordinal) <
            lifecycle.IndexOf("_viewModel.ConfirmPowerNotificationsReady();", StringComparison.Ordinal));
        var powerStart = lifecycle.IndexOf("private void OnPowerModeChanged", StringComparison.Ordinal);
        var powerEnd = lifecycle.IndexOf("private void DetachPowerEvents", StringComparison.Ordinal);
        Assert.IsTrue(powerStart >= 0 && powerEnd > powerStart);
        var powerHandler = lifecycle[powerStart..powerEnd];
        StringAssert.Contains(powerHandler, "PowerModes.Suspend or PowerModes.Resume");
        var retire = powerHandler.IndexOf("_viewModel.RetireForPowerTransition();", StringComparison.Ordinal);
        var dispatch = powerHandler.IndexOf("Dispatcher.InvokeAsync", StringComparison.Ordinal);
        Assert.IsTrue(retire >= 0 && retire < dispatch);
    }

    [TestMethod]
    public void ProductOverviewAcceptsExplicitIntelAndNvidiaOptionsTogether()
    {
        Assert.IsTrue(App.SupportsIntelCpu("13th Gen Intel(R) Core(TM) i5-13500HX"));
        Assert.IsTrue(App.SupportsAcerDimm("Acer Compass_RTX"));
        Assert.IsFalse(App.SupportsIntelCpu("AMD Ryzen 7"));
        Assert.IsFalse(App.SupportsAcerDimm("Unknown DDR5 board"));
        Assert.IsFalse(App.SupportsIntelCpu(null));
        Assert.IsFalse(App.SupportsAcerDimm(null));
        Assert.HasCount(0, App.ResolveStartupArgs([], product: false));
        var startup = App.ResolveStartupArgs([], product: true);
        Assert.AreEqual("--dimm-sensors", startup[^1]);
        var (args, cpu, uhd) = App.SplitIntelOptions(startup[..^1]);
        Assert.HasCount(2, args);
        Assert.AreEqual("--overview-live", args[0]);
        Assert.AreEqual("--nvidia-sensors", args[1]);
        Assert.IsTrue(cpu && uhd);

        string[] invalid = ["--overview-live", "--intel-cpu-sensors", "--unknown"];
        var (unchanged, invalidCpu, invalidUhd) = App.SplitIntelOptions(invalid);
        Assert.AreSame(invalid, unchanged);
        Assert.IsFalse(invalidCpu || invalidUhd);
    }

    [GeneratedRegex(@"^[A-Za-z0-9_.-]+/[A-Za-z0-9_./-]+@[0-9a-f]{40}$")]
    private static partial Regex PinnedAction();

    private static readonly string[] TechnicalBindings = ["Reason", "SourceDetails", "TimingDetails", "ReadingSummary", "HistorySummary",
        "Measurement.Reason", "ProviderId", "ProviderVersion", "Capability.Api", "Capability.Scope", "DeviceAlias", "SessionId",
        "Sequence", "CaptureStarted", "CaptureCompleted", "TimestampFrequency", "DiscardedReadCount"];
}
