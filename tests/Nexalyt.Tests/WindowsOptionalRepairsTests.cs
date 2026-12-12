using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
[DoNotParallelize]
public sealed class WindowsOptionalRepairsTests
{
    [TestMethod]
    public void OptionalToolsUseOnlyFixedArgumentsAndNeverEnterTheOneButtonModes()
    {
        Assert.HasCount(3, WindowsOptionalRepairs.Choices);
        var dns = WindowsRepair.Command(WindowsRepairTask.FlushDns);
        Assert.AreEqual("ipconfig.exe", dns.File); Assert.HasCount(1, dns.Arguments); Assert.AreEqual("/flushdns", dns.Arguments[0]);
        var store = WindowsRepair.Command(WindowsRepairTask.ResetStoreCache);
        Assert.AreEqual("WSReset.exe", store.File); Assert.HasCount(0, store.Arguments);
        var policy = WindowsRepair.Command(WindowsRepairTask.UserPolicyReport);
        Assert.AreEqual("gpresult.exe", policy.File); Assert.AreEqual("/scope user /r", string.Join(' ', policy.Arguments));
        foreach (var choice in WindowsOptionalRepairs.Choices)
        {
            Assert.IsTrue(WindowsOptionalRepairs.IsTask(choice.Task));
            Assert.IsFalse(WindowsRefresh.AllowsTask(false, true, choice.Task));
            Assert.IsFalse(WindowsRefresh.AllowsTask(true, true, choice.Task));
            Assert.IsFalse(WindowsCleanupTasks.IsTask(choice.Task));
        }
        Assert.IsTrue(WindowsOptionalRepairs.StandardUser(WindowsRepairTask.ResetStoreCache));
        Assert.IsTrue(WindowsOptionalRepairs.StandardUser(WindowsRepairTask.UserPolicyReport));
        Assert.IsFalse(WindowsOptionalRepairs.StandardUser(WindowsRepairTask.FlushDns));
    }

    [TestMethod]
    public void ToolExitDoesNotClaimInternetStoreOrPoliciesHaveBeenFixed()
    {
        Assert.AreEqual("Partial", WindowsRepair.Interpret(WindowsRepairTask.FlushDns, 0, "Successfully flushed the DNS Resolver Cache.").State);
        Assert.AreEqual("Unverified", WindowsRepair.Interpret(WindowsRepairTask.FlushDns, 0, "Unknown localized message").State);
        Assert.AreEqual("Partial", WindowsRepair.Interpret(WindowsRepairTask.ResetStoreCache, 0, "").State);
        Assert.AreEqual("Unverified", WindowsRepair.Interpret(WindowsRepairTask.UserPolicyReport, 0, "").State);
        foreach (var choice in WindowsOptionalRepairs.Choices)
        {
            Assert.AreEqual("Failed", WindowsRepair.Interpret(choice.Task, 5, "Supplied access denied").State);
            Assert.IsFalse(WindowsRepair.Interpret(choice.Task, 0, "supplied").Restart);
        }
        const string secret = "SUPPLIED-PRIVATE-DOMAIN\\USER — policy and group names";
        var report = WindowsRepair.Interpret(WindowsRepairTask.UserPolicyReport, 0, secret);
        Assert.AreEqual(secret, report.Output);
        Assert.IsFalse(WindowsOptionalRepairs.JournalEvidence(report).Contains(secret, StringComparison.Ordinal));
        StringAssert.Contains(report.NextStep, "không tự xóa Group Policy");
    }

    [TestMethod]
    public void OptionalNamesAndConsentDescriptionsHaveEnglishCopy()
    {
        var language = UiText.Instance.Language;
        try
        {
            UiText.SetLanguage("en");
            foreach (var choice in WindowsOptionalRepairs.Choices)
            {
                Assert.AreNotEqual(choice.Name, UiText.Translate(choice.Name));
                Assert.AreNotEqual(choice.Description, UiText.Translate(choice.Description));
            }
        }
        finally { UiText.SetLanguage(language); }
    }
}
