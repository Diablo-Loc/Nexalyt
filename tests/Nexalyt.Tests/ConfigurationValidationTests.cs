using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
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

    private static string FindRoot()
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

    [GeneratedRegex(@"^[A-Za-z0-9_.-]+/[A-Za-z0-9_./-]+@[0-9a-f]{40}$")]
    private static partial Regex PinnedAction();
}
