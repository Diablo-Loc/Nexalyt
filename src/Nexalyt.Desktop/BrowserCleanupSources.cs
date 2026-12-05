using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace Nexalyt.Desktop;

// Fixed, manually reviewed cache roots only. Browser databases, credentials, site
// storage, extensions, offline content and custom profile/cache locations are not sources.
internal static class BrowserCleanupSources
{
    internal sealed record Sources(IReadOnlyList<string> Groups, bool Partial);
    private sealed record Source(string Browser, string Profile, string Kind);
    private const int MaximumProfiles = 32;
    private const int MaximumDiscoveryEntries = 256;
    private static readonly string[] Browsers = ["Chrome", "Edge"];
    private static readonly string[] Kinds = ["Http", "Js", "Wasm"];
    private static bool ValidProfile(string profile) => profile == "Default" ||
        profile.StartsWith("Profile ", StringComparison.Ordinal) && profile.Length is > 8 and <= 18 && profile.AsSpan(8).ContainsAnyExceptInRange('0', '9') == false;
    private static Source? Parse(string id)
    {
        var parts = id.Split('|');
        return parts is ["BrowserCache", "Chrome" or "Edge", var profile, "Http" or "Js" or "Wasm"] && ValidProfile(profile)
            ? new(parts[1], profile, parts[3]) : null;
    }
    internal static bool IsGroup(string id) => Parse(id) is not null;
    private static Source Required(string id) => Parse(id) ?? throw new IOException("BrowserCacheSourceNotAllowed");
    private static string UserData(string browser)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!Path.IsPathFullyQualified(local)) { throw new IOException("BrowserCacheProfileUnavailable"); }
        return browser == "Chrome" ? Path.Combine(local, "Google", "Chrome", "User Data") : Path.Combine(local, "Microsoft", "Edge", "User Data");
    }
    internal static string Root(string id)
    {
        var source = Required(id); var profile = Path.Combine(UserData(source.Browser), source.Profile);
        return source.Kind switch
        {
            "Http" => Path.Combine(profile, "Cache", "Cache_Data"),
            "Js" => Path.Combine(profile, "Code Cache", "js"),
            "Wasm" => Path.Combine(profile, "Code Cache", "wasm"),
            _ => throw new IOException("BrowserCacheSourceNotAllowed")
        };
    }
    internal static string Label(string id, bool display)
    {
        var source = Required(id);
        var kind = source.Kind switch { "Http" => "HTTP", "Js" => "JavaScript", "Wasm" => "WebAssembly", _ => throw new IOException("BrowserCacheSourceNotAllowed") };
        const string template = "{0} · {1} · bộ đệm {2}";
        return string.Format(CultureInfo.CurrentCulture, display ? UiText.Translate(template) : template, source.Browser, source.Profile, kind);
    }
    internal static string Eligibility(string id, string relative, DateTimeOffset modified, DateTimeOffset now)
    {
        var source = Parse(id);
        if (source is null) { return "Nguồn cache trình duyệt không được hỗ trợ"; }
        var parts = relative.Split('\\');
        if (relative.Length > 1500 || parts.Length is < 1 or > 2 || parts.Any(part => !CleanerFileAccess.Component(part)))
        { return "Chưa nhận diện được tệp cache · giữ nguyên"; }
        static bool Hex(string text, int length) => text.Length == length && text.All(char.IsAsciiHexDigit);
        var name = parts[^1];
        var simpleEntry = name.Length == 18 && Hex(name[..16], 16) && name[16] == '_' && name[17] is '0' or '1' or 's';
        var known = parts.Length == 2 ? parts[0] == "index-dir" && name is "the-real-index" or "temp-index" :
            name == "index" || simpleEntry || source.Kind == "Http" &&
            (name is "data_0" or "data_1" or "data_2" or "data_3" || name.StartsWith("f_", StringComparison.Ordinal) && Hex(name[2..], 6));
        if (!known) { return "Chưa nhận diện được tệp cache · giữ nguyên"; }
        return modified > now.AddDays(-7) ? "Giữ cache thay đổi dưới 7 ngày" : "Có thể xem trước · cache trình duyệt từ 7 ngày";
    }
    // The injected enumerator is a fixture seam. It returns child names or full
    // immediate-child paths; no caller-supplied path becomes a cleanup root.
    internal static Sources Discover(Func<string, IEnumerable<string>>? enumerateProfiles = null)
    {
        enumerateProfiles ??= Directory.EnumerateDirectories;
        var groups = new List<string>(); var partial = false;
        foreach (var browser in Browsers)
        {
            string root;
            try { root = UserData(browser); }
            catch (IOException) { partial = true; continue; }
            var profiles = new HashSet<string>(StringComparer.Ordinal); var entries = 0;
            try
            {
                foreach (var observed in enumerateProfiles(root))
                {
                    if (++entries > MaximumDiscoveryEntries) { partial = true; break; }
                    string profile;
                    if (Path.IsPathFullyQualified(observed))
                    {
                        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(observed));
                        if (!string.Equals(Path.GetDirectoryName(path), root, StringComparison.OrdinalIgnoreCase)) { partial = true; continue; }
                        profile = Path.GetFileName(path);
                    }
                    else { profile = observed; }
                    if (ValidProfile(profile)) { profiles.Add(profile); }
                    else if (!CleanerFileAccess.Component(profile) || profile.StartsWith("Profile", StringComparison.OrdinalIgnoreCase))
                    { partial = true; }
                    // Metadata, guest/system profiles and custom-named profiles
                    // are intentionally outside the fixed Default/Profile N scope.
                }
            }
            catch (DirectoryNotFoundException) { /* A browser without a default profile is absent, not zero bytes of confirmed cache. */ }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or InvalidOperationException)
            { partial = true; }
            if (profiles.Count > MaximumProfiles) { partial = true; }
            foreach (var profile in profiles.OrderBy(profile => profile == "Default" ? 0 : 1).ThenBy(profile => profile, StringComparer.Ordinal).Take(MaximumProfiles))
            { foreach (var kind in Kinds) { groups.Add($"BrowserCache|{browser}|{profile}|{kind}"); } }
        }
        return new(Array.AsReadOnly(groups.ToArray()), partial);
    }
    internal static void AssertBrowserClosed(IEnumerable<string> ids, Func<string, bool>? isRunning = null)
    {
        // Validate the whole scope before querying. The callback never receives a
        // browser name, path or command supplied by a file or UI field.
        var browsers = ids.Select(id => Required(id).Browser).Distinct(StringComparer.Ordinal).ToArray();
        isRunning ??= Running;
        foreach (var browser in browsers)
        {
            bool running;
            try { running = isRunning(browser == "Chrome" ? "chrome" : "msedge"); }
            catch (Exception error) when (error is not OutOfMemoryException)
            { throw new IOException("BrowserCacheStateUnavailable", error); }
            if (running) { throw new IOException("BrowserCacheBrowserRunning:" + browser); }
        }
    }
    private static bool Running(string name)
    {
        var processes = Process.GetProcessesByName(name);
        try { return processes.Length > 0; }
        finally { foreach (var process in processes) { process.Dispose(); } }
    }
}
