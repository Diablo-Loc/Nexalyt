using System.IO;
using Nexalyt.Desktop;

namespace Nexalyt.Tests;

[TestClass]
public sealed class BrowserCleanupSourcesTests
{
    private const string ChromeHttp = "BrowserCache|Chrome|Default|Http";
    private const string ChromeJs = "BrowserCache|Chrome|Profile 1|Js";
    private const string EdgeWasm = "BrowserCache|Edge|Profile 2|Wasm";
    private static readonly string[] KnownProfiles = ["Default", "Profile 1"];
    private static readonly string[] MixedProfiles = ["Default", "Profile 2", "Custom profile", "..\\Default", "System Profile", "Guest Profile", "Profile -1"];
    private static readonly string[] NormalUserDataDirectories = ["Default", "Profile 1", "Crashpad", "ShaderCache", "System Profile", "Guest Profile", "BrowserMetrics", "component_crx_cache", "Custom profile"];
    private static readonly string[] InvalidProfileDirectories = ["Profile ", "Profile -1", "Profile 1 extra", "profile 1", "Profile 12345678901", "..\\Default"];
    private static readonly string[] InvalidIds = ["", "BrowserCache|Firefox|Default|Http", "BrowserCache|Chrome|..|Http", "BrowserCache|Chrome|Profile ../1|Http", "BrowserCache|Chrome|Profile -1|Http",
        "BrowserCache|Chrome|Profile 1\\..\\Default|Http", "BrowserCache|Chrome|Default|Cookies", "BrowserCache|Chrome|Default|Http|extra", "BrowserCache|Chrome|Default|http", "BrowserCache|Edge|Default\n|Http"];
    private static readonly string[] HttpFiles = ["index", "data_0", "data_1", "data_2", "data_3", "f_123abc", "0123456789abcdef_0", "0123456789abcdef_1", "0123456789abcdef_s", "index-dir\\the-real-index", "index-dir\\temp-index"];
    private static readonly string[] SimpleFiles = ["index", "0123456789abcdef_0", "0123456789abcdef_1", "0123456789abcdef_s", "index-dir\\the-real-index", "index-dir\\temp-index"];
    private static readonly string[] NonCacheFiles = ["", "Cookies", "History", "Login Data", "Bookmarks", "Preferences", "data_4", "f_12345", "f_123abc-more", "0123456789abcdef_2", "cache.db", "cache.db-wal", "pc\\cache", "sub\\index", "index-dir\\Cookies", "..\\index", "index-dir\\..\\History", "index:stream", "index/other", "index\n"];

    [TestMethod]
    public void IdentifiersResolveOnlyFixedCurrentAccountBrowserCacheRoots()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Assert.AreEqual(Path.Combine(local, "Google", "Chrome", "User Data", "Default", "Cache", "Cache_Data"), BrowserCleanupSources.Root(ChromeHttp));
        Assert.AreEqual(Path.Combine(local, "Google", "Chrome", "User Data", "Profile 1", "Code Cache", "js"), BrowserCleanupSources.Root(ChromeJs));
        Assert.AreEqual(Path.Combine(local, "Microsoft", "Edge", "User Data", "Profile 2", "Code Cache", "wasm"), BrowserCleanupSources.Root(EdgeWasm));
        foreach (var id in InvalidIds) { Assert.IsFalse(BrowserCleanupSources.IsGroup(id)); Assert.ThrowsExactly<IOException>(() => BrowserCleanupSources.Root(id)); }
        StringAssert.Contains(BrowserCleanupSources.Label(ChromeJs, false), "Chrome · Profile 1");
    }

    [TestMethod]
    public void DiscoveryUsesOnlyChromeAndEdgeAndDoesNotFollowForeignOrCustomProfiles()
    {
        var roots = new List<string>();
        var found = BrowserCleanupSources.Discover(root => { roots.Add(root); return KnownProfiles; });
        Assert.HasCount(2, roots); Assert.IsTrue(roots[0].EndsWith(@"Google\Chrome\User Data", StringComparison.Ordinal));
        Assert.IsTrue(roots[1].EndsWith(@"Microsoft\Edge\User Data", StringComparison.Ordinal));
        Assert.HasCount(12, found.Groups); Assert.IsFalse(found.Partial); Assert.IsTrue(found.Groups.All(BrowserCleanupSources.IsGroup));
        var mixed = BrowserCleanupSources.Discover(_ => MixedProfiles);
        Assert.IsTrue(mixed.Partial); Assert.HasCount(12, mixed.Groups);
        var foreign = BrowserCleanupSources.Discover(root => [Path.Combine(root, "Default"), Path.Combine(Path.GetPathRoot(root)!, "Foreign", "Default")]);
        Assert.IsTrue(foreign.Partial); Assert.HasCount(6, foreign.Groups);
    }

    [TestMethod]
    public void DiscoveryBoundsProfilesAndEnumerationAndPreservesPartialFailures()
    {
        var many = BrowserCleanupSources.Discover(_ => Enumerable.Range(0, 40).Select(index => "Profile " + index));
        Assert.IsTrue(many.Partial); Assert.HasCount(32 * 3 * 2, many.Groups);
        var reads = 0;
        IEnumerable<string> Unbounded(string _)
        { while (true) { reads++; yield return "Default"; } }
        var bounded = BrowserCleanupSources.Discover(Unbounded);
        Assert.IsTrue(bounded.Partial); Assert.HasCount(6, bounded.Groups); Assert.AreEqual(514, reads);
        var denied = BrowserCleanupSources.Discover(_ => throw new UnauthorizedAccessException("supplied private failure"));
        Assert.IsTrue(denied.Partial); Assert.IsEmpty(denied.Groups);
        var absent = BrowserCleanupSources.Discover(_ => throw new DirectoryNotFoundException("supplied absent browser"));
        Assert.IsFalse(absent.Partial); Assert.IsEmpty(absent.Groups);
    }

    [TestMethod]
    public void DiscoveryIgnoresIntentionalOutOfScopeMetadataWithoutClaimingAMissingProfile()
    {
        var normal = BrowserCleanupSources.Discover(_ => NormalUserDataDirectories);
        Assert.IsFalse(normal.Partial); Assert.HasCount(12, normal.Groups);
        Assert.IsTrue(normal.Groups.All(id => id.Contains("|Default|", StringComparison.Ordinal) || id.Contains("|Profile 1|", StringComparison.Ordinal)));
        foreach (var invalid in InvalidProfileDirectories)
        {
            var malformed = BrowserCleanupSources.Discover(_ => ["Default", invalid]);
            Assert.IsTrue(malformed.Partial, invalid); Assert.HasCount(6, malformed.Groups);
        }
    }

    [TestMethod]
    public void EligibilityKeepsUnknownProfileDataAndAcceptsOnlyOldRecognizedCacheFiles()
    {
        var now = DateTimeOffset.UtcNow; var old = now.AddDays(-8);
        foreach (var file in HttpFiles) { StringAssert.StartsWith(BrowserCleanupSources.Eligibility(ChromeHttp, file, old, now), "Có thể"); }
        foreach (var file in SimpleFiles)
        { StringAssert.StartsWith(BrowserCleanupSources.Eligibility(ChromeJs, file, old, now), "Có thể"); StringAssert.StartsWith(BrowserCleanupSources.Eligibility(EdgeWasm, file, old, now), "Có thể"); }
        foreach (var file in NonCacheFiles) { Assert.IsFalse(BrowserCleanupSources.Eligibility(ChromeHttp, file, old, now).StartsWith("Có thể", StringComparison.Ordinal), file); }
        Assert.IsFalse(BrowserCleanupSources.Eligibility(ChromeJs, "data_0", old, now).StartsWith("Có thể", StringComparison.Ordinal));
        Assert.IsFalse(BrowserCleanupSources.Eligibility(ChromeHttp, "index", now, now).StartsWith("Có thể", StringComparison.Ordinal));
        Assert.IsFalse(BrowserCleanupSources.Eligibility(ChromeHttp, "index", now.AddMinutes(1), now).StartsWith("Có thể", StringComparison.Ordinal));
        Assert.IsFalse(BrowserCleanupSources.Eligibility("unknown", "index", old, now).StartsWith("Có thể", StringComparison.Ordinal));
    }

    [TestMethod]
    public void BrowserGuardQueriesOnlyFixedDistinctProcessNamesAndFailsClosed()
    {
        var queried = new List<string>();
        BrowserCleanupSources.AssertBrowserClosed([ChromeHttp, ChromeJs, EdgeWasm], name => { queried.Add(name); return false; });
        Assert.HasCount(2, queried); Assert.AreEqual("chrome", queried[0]); Assert.AreEqual("msedge", queried[1]);
        var busy = Assert.ThrowsExactly<IOException>(() => BrowserCleanupSources.AssertBrowserClosed([ChromeHttp], name => name == "chrome"));
        StringAssert.Contains(busy.Message, "BrowserCacheBrowserRunning");
        Assert.ThrowsExactly<IOException>(() => BrowserCleanupSources.AssertBrowserClosed([EdgeWasm], _ => throw new UnauthorizedAccessException("supplied failure")));
        queried.Clear();
        Assert.ThrowsExactly<IOException>(() => BrowserCleanupSources.AssertBrowserClosed([ChromeHttp, "BrowserCache|Other|Default|Http"], name => { queried.Add(name); return false; }));
        Assert.IsEmpty(queried, "An invalid scope must be rejected before any process query.");
        BrowserCleanupSources.AssertBrowserClosed([], _ => throw new AssertFailedException("Empty scope must not query a process."));
    }
}
