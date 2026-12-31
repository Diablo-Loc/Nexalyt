using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace Nexalyt.Desktop;

// Public routing information only. No tokens, account credentials or adjacent mutable feed.
internal sealed record DistributionContact(string Publisher, string Repository, string Email)
{
    public string? SentryDsn { get; init; }
    internal bool HasRepository => Regex.IsMatch(Repository, @"^[A-Za-z0-9][A-Za-z0-9-]{0,38}/[A-Za-z0-9][A-Za-z0-9._-]{0,99}$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
    internal bool HasEmail => Regex.IsMatch(Email, @"^[A-Za-z0-9._+\-]{1,64}@[A-Za-z0-9.\-]{1,190}\.[A-Za-z]{2,24}$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
    internal Uri? Releases => HasRepository ? new("https://github.com/" + Repository + "/releases") : null;
    internal Uri? Mail => HasEmail ? new("mailto:" + Email + "?subject=" + Uri.EscapeDataString("Nexalyt support")) : null;
}
internal sealed record ProductRelease(string Version, string Notes, Uri Page, bool SignedAssetListed = false);
internal static class ReleaseDistribution
{
    internal static ProductRelease? LatestKnown { get; private set; }
    internal static bool ShouldCheckAutomatically(ProductPreferences preferences, DateTimeOffset now) =>
        preferences.CheckUpdatesAutomatically && (preferences.LastUpdateAttemptUtc is not { } last ||
            now - last >= TimeSpan.FromHours(12) || last - now > TimeSpan.FromMinutes(5));
    internal static DistributionContact Contact { get; } = LoadContact();
    internal static string CurrentVersion => System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(App).Assembly)?.InformationalVersion.Split('+')[0] ?? "0.0.0";
    private static DistributionContact LoadContact()
    {
        using var file = typeof(App).Assembly.GetManifestResourceStream("Nexalyt.Distribution.json");
        return file is null ? new("Nexalyt", "", "") : JsonSerializer.Deserialize<DistributionContact>(file) ?? new("Nexalyt", "", "");
    }
    internal static (Version Core, int? Rc)? ParseVersion(string value)
    {
        var match = Regex.Match(value, @"\Av?([0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5})(?:-rc\.([0-9]{1,5}))?\z", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
        if (!match.Success || !Version.TryParse(match.Groups[1].Value, out var core)) { return null; }
        return (core, match.Groups[2].Success ? int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) : null);
    }
    internal static bool IsNewer(string candidate, string current)
    {
        var a = ParseVersion(candidate) ?? throw new InvalidDataException("ProductVersionInvalid");
        var b = ParseVersion(current) ?? throw new InvalidDataException("ProductVersionInvalid");
        return a.Core != b.Core ? a.Core > b.Core : a.Rc is null ? b.Rc is not null : b.Rc is not null && a.Rc > b.Rc;
    }
    internal static ProductRelease ParseRelease(ReadOnlySpan<byte> bytes, DistributionContact contact)
    {
        if (!contact.HasRepository || bytes.Length is < 2 or > 262144) { throw new InvalidDataException("ReleaseResponseRejected"); }
        using var json = JsonDocument.Parse(bytes.ToArray()); var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("tag_name", out var tagValue) || tagValue.ValueKind != JsonValueKind.String ||
            !root.TryGetProperty("draft", out var draft) || draft.ValueKind != JsonValueKind.False ||
            !root.TryGetProperty("prerelease", out var prerelease) || prerelease.ValueKind != JsonValueKind.False ||
            !root.TryGetProperty("html_url", out var page) || page.ValueKind != JsonValueKind.String)
        { throw new InvalidDataException("NotOfficialStableProductRelease"); }
        var tag = tagValue.GetString() ?? "";
        if (ParseVersion(tag) is not { Rc: null } stable || stable.Core.ToString() != tag.TrimStart('v')) { throw new InvalidDataException("NotOfficialStableProductRelease"); }
        var expected = new Uri(contact.Releases!.AbsoluteUri + "/tag/" + tag);
        if (page.GetString() != expected.AbsoluteUri) { throw new InvalidDataException("ForeignReleasePage"); }
        // A published tag without its uploaded installer/checksum is not a usable
        // update. Manual links stay usable for releases without a detached ticket.
        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array || assets.GetArrayLength() > 32)
        { throw new InvalidDataException("ReleaseAssetsIncomplete"); }
        bool HasAsset(string name) => assets.EnumerateArray().Any(asset => asset.ValueKind == JsonValueKind.Object &&
            asset.TryGetProperty("name", out var file) && file.ValueKind == JsonValueKind.String && file.GetString() == name &&
            asset.TryGetProperty("state", out var state) && state.ValueKind == JsonValueKind.String && state.GetString() == "uploaded" &&
            asset.TryGetProperty("size", out var size) && size.ValueKind == JsonValueKind.Number && size.TryGetInt64(out var bytes) && bytes is > 0 and <= 2147483648 &&
            asset.TryGetProperty("browser_download_url", out var download) && download.ValueKind == JsonValueKind.String &&
            download.GetString() == "https://github.com/" + contact.Repository + "/releases/download/" + tag + "/" + name);
        if (!HasAsset("Nexalyt-" + tag.TrimStart('v') + "-win-x64-setup.exe") || !HasAsset("SHA256SUMS.txt"))
        { throw new InvalidDataException("ReleaseAssetsIncomplete"); }
        if (root.TryGetProperty("body", out var body) && body.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
        { throw new InvalidDataException("ReleaseNotesInvalid"); }
        var notes = body.ValueKind == JsonValueKind.String ? body.GetString() ?? "" : "";
        notes = new string(notes.Take(2400).Where(c => !char.IsControl(c) || c is '\n' or '\r' or '\t').ToArray());
        return new(tag.TrimStart('v'), notes, expected, tag.StartsWith('v') && HasAsset("Nexalyt.update"));
    }
    internal static async Task<ProductRelease?> CheckAsync(DistributionContact contact, CancellationToken token)
    {
        if (!contact.HasRepository) { throw new InvalidOperationException("OfficialReleaseChannelNotConfigured"); }
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(8)); token = deadline.Token;
        using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 262144 };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Nexalyt/" + CurrentVersion);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        using var response = await client.GetAsync(new Uri("https://api.github.com/repos/" + contact.Repository + "/releases/latest"), HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound) { LatestKnown = null; return null; }
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is > 262144) { throw new InvalidDataException("ReleaseResponseLimit"); }
        using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var output = new MemoryStream(); var buffer = new byte[4096];
        while (true)
        {
            var read = await input.ReadAsync(buffer, token).ConfigureAwait(false); if (read == 0) { break; }
            if (output.Length + read > 262144) { throw new InvalidDataException("ReleaseResponseLimit"); }
            output.Write(buffer, 0, read);
        }
        var release = ParseRelease(output.ToArray(), contact);
        LatestKnown = release;
        return release;
    }
    internal static void Open(Uri uri)
    {
        if (uri != Contact.Mail && uri != Contact.Releases && (Contact.Releases is null || uri.Scheme != "https" || uri.Host != "github.com" || !uri.AbsoluteUri.StartsWith(Contact.Releases.AbsoluteUri + "/tag/", StringComparison.Ordinal)))
        { throw new InvalidOperationException("UntrustedDistributionLink"); }
        _ = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    }
}
