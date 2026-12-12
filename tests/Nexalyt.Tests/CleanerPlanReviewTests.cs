using System.IO;
using System.Reflection;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class CleanerPlanReviewTests
{
    private static readonly string[] ExpectedSkipped = ["already-skipped.tmp: supplied reason", "two.tmp: giữ lại theo lựa chọn"];
    private static CleanerTarget Target(string name, ulong identity) => new("Supplied fixture group", name, "supplied-root-identity",
        new CleanerFileAccess.Facts(1, identity, 0, 20, 4096, 100, 101, 0x20, 1, false, false));

    [TestMethod]
    public void NarrowedReviewPreservesExactFactsAgeAndAuthorityAndRetiresTheOriginal()
    {
        var originalTargets = new[] { Target("one.tmp", 1), Target("two.tmp", 2), Target("three.tmp", 3) };
        var original = new CleanerPlan(originalTargets, ["already-skipped.tmp: supplied reason"], true, "supplied-authority", true, true);
        var fingerprint = original.Fingerprint;
        var selected = new HashSet<int> { 0, 2 };
        var narrowed = original.KeepTargets(selected);
        selected.Add(1); // Mutating a UI selection after review cannot widen the plan.

        CollectionAssert.AreEqual(new[] { originalTargets[0], originalTargets[2] }, narrowed.Targets.ToArray());
        Assert.AreSame(originalTargets[0], narrowed.Targets[0]); Assert.AreSame(originalTargets[2].Facts, narrowed.Targets[1].Facts);
        Assert.AreEqual(original.At, narrowed.At); Assert.AreEqual(original.Authority, narrowed.Authority);
        Assert.AreEqual(original.Shader, narrowed.Shader); Assert.AreEqual(original.RecoverFiles, narrowed.RecoverFiles); Assert.AreEqual(original.ManualTemp, narrowed.ManualTemp);
        Assert.AreNotEqual(original.Id, narrowed.Id); Assert.AreNotEqual(fingerprint, narrowed.Fingerprint);
        Assert.AreEqual(1, original.Used); Assert.AreEqual(0, narrowed.Used);
        CollectionAssert.AreEqual(ExpectedSkipped, narrowed.Skipped.ToArray());
        Assert.ThrowsExactly<IOException>(() => original.KeepTargets(new HashSet<int> { 1 }));
        var narrower = narrowed.KeepTargets(new HashSet<int> { 1 });
        Assert.AreSame(originalTargets[2], narrower.Targets[0]); Assert.AreEqual(original.At, narrower.At);
        Assert.HasCount(3, narrower.Skipped);
        Assert.ThrowsExactly<IOException>(() => narrower.KeepTargets(new HashSet<int> { 1 }));
    }

    [TestMethod]
    public void EmptyOutOfRangeAndUsedReviewsCannotCreateApproval()
    {
        var plan = new CleanerPlan([Target("one.tmp", 1)], [], false);
        foreach (var indexes in new[] { new HashSet<int>(), new HashSet<int> { -1 }, new HashSet<int> { 1 } })
        { Assert.ThrowsExactly<IOException>(() => plan.KeepTargets(indexes)); }
        Assert.AreEqual(0, plan.Used, "An invalid selection must not silently consume an otherwise usable review.");
        plan.Used = 1;
        Assert.ThrowsExactly<IOException>(() => plan.KeepTargets(new HashSet<int> { 0 }));
        var oversized = new CleanerPlan(Enumerable.Range(0, 41).Select(index => Target(index + ".tmp", (ulong)index)).ToArray(), [], false);
        Assert.ThrowsExactly<IOException>(() => oversized.KeepTargets(new HashSet<int> { 0 }));
    }

    [TestMethod]
    public void ReviewCannotRefreshExpiredOrFutureApprovalTime()
    {
        var timestamp = typeof(CleanerPlan).GetProperty(nameof(CleanerPlan.At), BindingFlags.Instance | BindingFlags.NonPublic)!;
        foreach (var at in new[] { DateTimeOffset.UtcNow.AddMinutes(-6), DateTimeOffset.UtcNow.AddMinutes(1) })
        {
            var plan = new CleanerPlan([Target("one.tmp", 1)], [], false);
            timestamp.SetValue(plan, at); // Supplied stale clock fixture; never invokes the cleaner.
            Assert.ThrowsExactly<IOException>(() => plan.KeepTargets(new HashSet<int> { 0 }));
            Assert.AreEqual(at, plan.At); Assert.AreEqual(0, plan.Used);
        }
    }
}
