using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Nexalyt.Desktop;

internal sealed record RepairSourceChoice(string Path, int Index);
internal sealed record RepairImageIdentity(Version Version, string Architecture, string Edition, IReadOnlyList<string> Languages);

// Explicit fallback only. No mounting, extracting, downloading, hive loading or source modification.
// A read-only installation medium is user-selected; compatibility does not authenticate its publisher.
internal static class WindowsRepairSource
{
    internal const byte Request = 242;
    internal static void ValidateChoice(RepairSourceChoice choice)
    {
        if (choice.Path is null || !Regex.IsMatch(choice.Path, @"\A[A-Za-z]:\\sources\\install\.wim\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)) || choice.Index is < 0 or > 64)
        { throw new IOException("RepairSourceLayoutRejected"); }
    }

    internal sealed class Lease : IDisposable
    {
        private readonly FileStream _file;
        internal RepairSourceChoice Choice { get; private set; }
        internal bool Validated { get; private set; }
        internal void Confirm(RepairImageIdentity host, RepairImageIdentity image, int index)
        { Match(host, image); if (index is < 1 or > 64) { throw new IOException("RepairSourceIndexRejected"); } Choice = Choice with { Index = index }; Validated = true; }
        internal Lease(RepairSourceChoice choice)
        {
            ValidateChoice(choice);
            var root = System.IO.Path.GetPathRoot(choice.Path)!;
            if (new DriveInfo(root).DriveType != DriveType.CDRom) { throw new IOException("RepairSourceRequiresReadOnlyMedia"); }
            for (var part = choice.Path; part is not null; part = System.IO.Path.GetDirectoryName(part))
            { if ((File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0) { throw new IOException("RepairSourceReparseRejected"); } }
            _file = new FileStream(choice.Path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (_file.Length is < 1024 or > 21474836480) { _file.Dispose(); throw new IOException("RepairSourceSizeRejected"); }
            Choice = choice;
        }
        public void Dispose() => _file.Dispose();
    }

    internal static string[] MetadataArguments(RepairSourceChoice choice)
    {
        ValidateChoice(choice);
        return choice.Index == 0 ? ["/English", "/Get-ImageInfo", "/ImageFile:" + choice.Path] :
            ["/English", "/Get-ImageInfo", "/ImageFile:" + choice.Path, "/Index:" + choice.Index.ToString(CultureInfo.InvariantCulture)];
    }
    internal static string[] RepairArguments(RepairSourceChoice choice)
    {
        ValidateChoice(choice);
        if (choice.Index == 0) { throw new IOException("RepairSourceIndexRejected"); }
        return ["/Online", "/Cleanup-Image", "/RestoreHealth", "/Source:WIM:" + choice.Path + ":" + choice.Index.ToString(CultureInfo.InvariantCulture), "/LimitAccess"];
    }
    internal static int[] Indices(string output, int exitCode)
    {
        if (exitCode != 0 || output.Length is 0 or > 48000) { throw new IOException("RepairSourceMetadataUnavailable"); }
        var values = Regex.Matches(output, @"(?im)^Index\s*:\s*([0-9]{1,2})\s*$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))
            .Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)).ToArray();
        if (values.Length is 0 or > 16 || values.Distinct().Count() != values.Length || values.Any(index => index is < 1 or > 64))
        { throw new IOException("RepairSourceIndexInventoryRejected"); }
        return values;
    }
    internal static async Task<(int Index, RepairImageIdentity Image)> FindCompatibleAsync(RepairImageIdentity host, IReadOnlyList<int> indices,
        Func<int, Task<RepairResult>> inspect, Func<bool> canContinue)
    {
        if (indices.Count is 0 or > 16 || indices.Distinct().Count() != indices.Count || indices.Any(index => index is < 1 or > 64))
        { throw new IOException("RepairSourceIndexInventoryRejected"); }
        var mismatch = "RepairSourceEditionMismatch";
        foreach (var index in indices)
        {
            if (!canContinue()) { throw new OperationCanceledException(); }
            var metadata = await inspect(index);
            if (!canContinue()) { throw new OperationCanceledException(); }
            var image = Parse(metadata.Output, metadata.ExitCode, index);
            if (!string.Equals(host.Edition, image.Edition, StringComparison.OrdinalIgnoreCase)) { continue; }
            try { Match(host, image); return (index, image); }
            catch (IOException error) { mismatch = error.Message; }
        }
        throw new IOException(mismatch);
    }

    internal static RepairImageIdentity Parse(string output, int exitCode, int index)
    {
        if (exitCode != 0 || output.Length is 0 or > 48000) { throw new IOException(FormattableString.Invariant($"RepairSourceMetadataUnavailable Exit={exitCode}")); }
        string Field(string name)
        {
            var matches = Regex.Matches(output, @"(?im)^\s*" + Regex.Escape(name) + @"\s*:\s*([^\r\n]+)$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
            return matches.Count == 1 ? matches[0].Groups[1].Value.Trim() : throw new IOException("RepairSourceMetadataAmbiguous");
        }
        if (!int.TryParse(Field("Index"), NumberStyles.None, CultureInfo.InvariantCulture, out var actual) || actual != index ||
            !Version.TryParse(Field("Version"), out var version) || version.Build < 0 || version.Revision < 0 ||
            !int.TryParse(Field("ServicePack Build"), NumberStyles.None, CultureInfo.InvariantCulture, out var revision) || revision < 0 ||
            !string.Equals(Field("Installation"), "Client", StringComparison.OrdinalIgnoreCase))
        { throw new IOException("RepairSourceMetadataRejected"); }
        var architecture = Field("Architecture").ToLowerInvariant(); var edition = Field("Edition");
        var headers = Regex.Matches(output, @"(?im)^[ \t]*Languages[ \t]*:[ \t]*", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        if (headers.Count != 1) { throw new IOException("RepairSourceMetadataAmbiguous"); }
        var parsedLanguages = new List<string>();
        foreach (var line in output[(headers[0].Index + headers[0].Length)..].Split('\n'))
        {
            var text = line.Trim();
            if (text.Length == 0) { if (parsedLanguages.Count == 0) { continue; } break; }
            var match = Regex.Match(text, @"\A([a-z]{2,3}(?:-[a-z0-9]{2,8})+)(?:[ \t]+\(Default\))?\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
            if (!match.Success) { break; }
            parsedLanguages.Add(match.Groups[1].Value);
            if (parsedLanguages.Count > 32) { throw new IOException("RepairSourceMetadataRejected"); }
        }
        var languages = parsedLanguages.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (languages.Length is 0 or > 32 || architecture is not ("x64" or "x86" or "arm64") || edition.Length is 0 or > 80)
        { throw new IOException("RepairSourceMetadataRejected"); }
        return new(new Version(version.Major, version.Minor, version.Build, Math.Max(version.Revision, revision)), architecture, edition, languages);
    }

    internal static RepairImageIdentity ReadHost()
    {
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var version = machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion") ?? throw new IOException("RepairHostVersionUnavailable");
        if (version.GetValue("InstallationType") is not string installation || installation != "Client" ||
            version.GetValue("EditionID") is not string edition || version.GetValue("CurrentBuildNumber") is not string buildText ||
            !int.TryParse(buildText, NumberStyles.None, CultureInfo.InvariantCulture, out var build) || version.GetValue("UBR") is not int revision || build <= 0 || revision < 0)
        { throw new IOException("RepairHostVersionUnavailable"); }
        using var mui = machine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\MUI\UILanguages") ?? throw new IOException("RepairHostLanguagesUnavailable");
        var languages = mui.GetSubKeyNames();
        if (languages.Length is 0 or > 32 || !languages.Contains(CultureInfo.InstalledUICulture.Name, StringComparer.OrdinalIgnoreCase))
        { throw new IOException("RepairHostLanguagesUnavailable"); }
        var os = Environment.OSVersion.Version;
        return new(new Version(os.Major, os.Minor, build, revision), RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant(), edition, languages);
    }
    internal static void Match(RepairImageIdentity host, RepairImageIdentity image)
    {
        if (host.Version.Major != image.Version.Major || host.Version.Minor != image.Version.Minor || host.Version.Build != image.Version.Build)
        { throw new IOException("RepairSourceBuildMismatch"); }
        if (image.Version.Revision < host.Version.Revision) { throw new IOException("RepairSourceOlderThanWindows"); }
        if (!string.Equals(host.Architecture, image.Architecture, StringComparison.OrdinalIgnoreCase)) { throw new IOException("RepairSourceArchitectureMismatch"); }
        if (!string.Equals(host.Edition, image.Edition, StringComparison.OrdinalIgnoreCase)) { throw new IOException("RepairSourceEditionMismatch"); }
        if (host.Languages.Count == 0 || host.Languages.Any(language => !image.Languages.Contains(language, StringComparer.OrdinalIgnoreCase)))
        { throw new IOException("RepairSourceLanguagesMismatch"); }
    }
}
