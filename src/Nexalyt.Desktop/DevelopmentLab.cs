using System.Globalization;
using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Nexalyt.Modules.Telemetry;

namespace Nexalyt.Desktop;

// Explicit development composition only. This validates technical trust, not Commercial Release G03 acceptance.
public sealed class DevelopmentLab : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new() { UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow };
    private readonly List<FileStream> _held = [];
    public sealed record Manifest(Dictionary<string, string> Ui, Dictionary<string, string> Collector, bool AutomatedTrial, bool ExtendedSessions = false,
        string? MonitoringProfile = null, string? VolumeRoot = null, int? NvmeSlot = null, bool EnableRecording = false,
        Dictionary<string, string>? SensorLibraries = null, bool AllowGpuWake = false);
    public Nexalyt.Modules.Telemetry.CollectorDeployment Deployment { get; private set; } = null!;
    public string? RecordingRoot { get; private set; }
    public CollectorDeployment? IntelUhdDeployment { get; private set; }
    public bool AutomatedTrial { get; private set; }
    public bool IsPrivatePreview { get; private set; }
    public bool ExtendedSessions { get; private set; }
    public Nexalyt.Modules.Telemetry.CollectorProfile Profile { get; private set; } = Nexalyt.Modules.Telemetry.CollectorProfile.CpuRam;

    // Fixed copy only: never retain exception messages, paths, identities or inner exceptions.
    internal static (string Code, string Guidance) DescribeStartupFailure(Exception error) => error switch
    {
        InvalidDataException { Message: "LabPathOutsidePrivateRoot" } => ("PreviewNotActivated", "This development package has no activated Live session. Open a verified development deployment to monitor hardware; no collector has started."),
        FileNotFoundException or DirectoryNotFoundException => ("DeploymentMissing", "Application files or the required deployment data are missing. Use a complete reviewed deployment."),
        UnauthorizedAccessException or System.Security.SecurityException => ("DeploymentAccessDenied", "Application files could not be checked with normal permissions. Request deployment review; do not run as Administrator."),
        InvalidDataException { Message: "LabUntrustedWriterAcl" } => ("UntrustedWriterPermissions", "Installation permissions allow an untrusted account to change the deployment. Request permission review; do not change Windows security settings."),
        InvalidDataException { Message: "LabUntrustedOwner" } => ("UntrustedDeploymentOwner", "Installation ownership could not be trusted. Use a complete verified installation."),
        InvalidDataException { Message: "LabReparsePath" } => ("DeploymentLinkRejected", "The installation contains a linked path. Use a reviewed local deployment without linked paths."),
        InvalidDataException { Message: "LabArtifactMismatch" } => ("DeploymentIntegrityMismatch", "Application files do not match the reviewed checksums. Request a verified build; do not bypass the integrity check."),
        InvalidDataException { Message: "LabRequiresUnelevatedWindowsX64" } => ("UnsupportedLaunchContext", "Nexalyt requires Windows x64 and normal user permissions. Do not run as Administrator."),
        InvalidDataException { Message: "LabDeploymentIncomplete" or "LabUnexpectedDeploymentEntry" or "LabUiDeploymentMismatch" or "LabDeploymentLayoutInvalid" } => ("DeploymentLayoutInvalid", "Application files are incomplete or in an unexpected layout. Use the complete reviewed package."),
        JsonException or FormatException => ("DeploymentManifestInvalid", "Deployment activation data is invalid. Request deployment review; do not edit it to bypass checks."),
        _ => ("DeploymentVerificationFailed", "Application safety checks could not finish. Request deployment review; no automatic retry or elevation."),
    };

    private const string ProductCatalog = "Nexalyt.ProductCollector.sha256";
    private const string ProductGpuCatalog = "Nexalyt.ProductGpu.sha256";

    internal static bool IsProductBuild => typeof(DevelopmentLab).Assembly
        .GetManifestResourceInfo(ProductCatalog) is not null;

    // The release build hashes the fixed worker artifacts and embeds the catalog in the desktop assembly.
    // The product never accepts a collector path, profile, or hash from a file next to the application.
    internal static DevelopmentLab OpenProduct(bool useNvidiaSensors, bool useCpuClockProbe, bool integratedOverview, bool useIntelUhd = false, bool allowStandardFallback = false)
    {
        var lab = new DevelopmentLab();
        try
        {
            var user = GetStandardUser();
            using var catalog = typeof(DevelopmentLab).Assembly.GetManifestResourceStream(ProductCatalog)
                ?? throw new InvalidDataException("ProductCollectorCatalogMissing");
            using var reader = new StreamReader(catalog);
            var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
            while (reader.ReadLine() is { } line)
            {
                var split = line.IndexOf('|');
                if (hashes.Count >= 7 || split <= 0 || line.Length - split != 65 ||
                    !hashes.TryAdd(line[..split], line[(split + 1)..]))
                {
                    throw new InvalidDataException("ProductCollectorCatalogInvalid");
                }
            }

            var ui = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
            var root = Path.GetDirectoryName(ui) ?? throw new InvalidDataException("LabDeploymentLayoutInvalid");
            if (Path.GetFileName(ui) != "ui" || new DriveInfo(Path.GetPathRoot(root)!).DriveType != DriveType.Fixed)
            {
                throw new InvalidDataException("LabDeploymentLayoutInvalid");
            }
            CheckPath(ui, root, user);
            var collector = Path.Combine(root, "collector");
            CheckPath(collector, root, user);
            lab.VerifyFiles(collector, "Nexalyt.CollectorHost", hashes, root, user);
            var libraries = useCpuClockProbe && !integratedOverview ? null : ReadProductGpuCatalog();
            if (libraries is not null)
            {
                if (!MatchesProductGpuLibrary("dxcore.dll", libraries["dxcore.dll"], root, user) ||
                    !MatchesProductGpuLibrary("powrprof.dll", libraries["powrprof.dll"], root, user))
                {
                    libraries = null;
                }
                else if (!useNvidiaSensors || !MatchesProductGpuLibrary("nvml.dll", libraries["nvml.dll"], root, user))
                {
                    libraries.Remove("nvml.dll");
                }
            }
            lab.Deployment = new(Path.Combine(collector, "Nexalyt.CollectorHost.exe"), hashes, libraries);
            if (useIntelUhd) { lab.IntelUhdDeployment = new(lab.Deployment.Executable, hashes); }
            if (integratedOverview && !allowStandardFallback && (libraries is null || useNvidiaSensors && !libraries.ContainsKey("nvml.dll")))
            { throw new InvalidDataException("OverviewReviewedLibrariesUnavailable"); }
            var profile = integratedOverview && libraries is not null
                ? (useCpuClockProbe ? CollectorProfile.IntegratedOverviewClockName : CollectorProfile.IntegratedOverviewName)
                : useCpuClockProbe ? CollectorProfile.OverviewCpuClockProbeName
                : libraries is null ? CollectorProfile.OverviewName
                : Nexalyt.Modules.Telemetry.CollectorProfile.CardsStorageName;
            lab.Profile = Nexalyt.Modules.Telemetry.CollectorProfile.Parse(profile, Path.GetPathRoot(Environment.SystemDirectory));
            lab.IsPrivatePreview = true;
            lab.ExtendedSessions = true;
            return lab;
        }
        catch { lab.Dispose(); throw; }
    }

    private static bool MatchesProductGpuLibrary(string name, string hash, string root, SecurityIdentifier user)
    {
        try
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), name);
            CheckPath(path, root, user);
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return file.Length is >= 1 and <= 64 * 1024 * 1024 &&
                CryptographicOperations.FixedTimeEquals(SHA256.HashData(file), Convert.FromHexString(hash));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException or InvalidDataException)
        {
            // The fixed Windows-only Overview still runs. The unchecked optional libraries are not given to the worker.
            return false;
        }
    }

    private static Dictionary<string, string>? ReadProductGpuCatalog()
    {
        using var catalog = typeof(DevelopmentLab).Assembly.GetManifestResourceStream(ProductGpuCatalog);
        if (catalog is null) { return null; }

        using var reader = new StreamReader(catalog);
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            var split = line.IndexOf('|');
            if (split <= 0 || line.Length - split != 65 ||
                line[..split] is not ("dxcore.dll" or "powrprof.dll" or "nvml.dll") ||
                !hashes.TryAdd(line[..split], line[(split + 1)..]))
            {
                throw new InvalidDataException("ProductGpuCatalogInvalid");
            }
        }
        return hashes.Count == 3 ? hashes : throw new InvalidDataException("ProductGpuCatalogIncomplete");
    }

    internal static FileStream OpenGamingCaptureBinary(string ui, string binary, string expectedHash, long expectedLength)
    {
        var root = Path.GetDirectoryName(ui) ?? throw new InvalidDataException("LabDeploymentLayoutInvalid");
        if (Path.GetFileName(ui) != "ui" || new DriveInfo(Path.GetPathRoot(root)!).DriveType != DriveType.Fixed)
        { throw new InvalidDataException("Gaming Lab yêu cầu bản triển khai riêng trên ổ cố định."); }

        CheckPath(binary, root, GetStandardUser());
        var lease = File.Open(binary, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (lease.Length != expectedLength ||
                !CryptographicOperations.FixedTimeEquals(SHA256.HashData(lease), Convert.FromHexString(expectedHash)))
            { throw new InvalidDataException("Trình thu khung hình không khớp bản đã kiểm tra."); }
            return lease;
        }
        catch { lease.Dispose(); throw; }
    }

    private static SecurityIdentifier GetStandardUser()
    {
        using var identity = WindowsIdentity.GetCurrent();
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess || identity.User is not { } user ||
            new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
        {
            throw new InvalidDataException("LabRequiresUnelevatedWindowsX64");
        }
        return user;
    }

    public static DevelopmentLab Open(string manifestPath, bool privatePreview = false)
    {
        var lab = new DevelopmentLab();
        try
        {
            var user = GetStandardUser();
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Nexalyt-PrivateLab");
            var path = Path.GetFullPath(manifestPath);
            if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                !Path.IsPathFullyQualified(manifestPath) || Path.GetFileName(path) != (privatePreview ? "preview.json" : "lab.json"))
            {
                throw new InvalidDataException("LabPathOutsidePrivateRoot");
            }
            if (new DriveInfo(Path.GetPathRoot(root)!).DriveType != DriveType.Fixed)
            {
                throw new InvalidDataException("LabRequiresLocalFixedVolume");
            }
            var parent = Path.GetDirectoryName(path)!;
            CheckPath(path, root, user);
            var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            lab._held.Add(file);
            if (file.Length is < 1 or > 16 * 1024) { throw new InvalidDataException("LabManifestBounds"); }
            var manifest = JsonSerializer.Deserialize<Manifest>(file, JsonOptions) ?? throw new InvalidDataException("LabManifestInvalid");
            if (privatePreview && (manifest.AutomatedTrial || !manifest.ExtendedSessions))
            {
                throw new InvalidDataException("PreviewRequiresBoundedManualProfile");
            }
            lab.Profile = Nexalyt.Modules.Telemetry.CollectorProfile.Parse(manifest.MonitoringProfile, manifest.VolumeRoot, manifest.NvmeSlot);
            if (lab.Profile.IsCombined && (!privatePreview || manifest.AutomatedTrial || !manifest.ExtendedSessions))
            { throw new InvalidDataException("CombinedRequiresPrivatePreview"); }
            lab.IsPrivatePreview = privatePreview;
            var ui = Path.Combine(parent, "ui");
            var collector = Path.Combine(parent, "collector");
            if (!Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar).Equals(ui, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("LabUiDeploymentMismatch");
            }
            lab.VerifyFiles(ui, "Nexalyt", manifest.Ui, root, user);
            lab.VerifyFiles(collector, "Nexalyt.CollectorHost", manifest.Collector, root, user);
            if (lab.Profile.IncludesNativeGpu)
            {
                if (!manifest.AllowGpuWake || manifest.SensorLibraries is null ||
                    manifest.SensorLibraries.Count is < 1 or > 5 || !manifest.SensorLibraries.ContainsKey("dxcore.dll") ||
                    manifest.SensorLibraries.ContainsKey("powrprof.dll") != lab.Profile.IncludesCardSensors ||
                    manifest.SensorLibraries.ContainsKey("cfgmgr32.dll") != lab.Profile.IncludesEnvironmentSensors ||
                    manifest.SensorLibraries.ContainsKey("user32.dll") != lab.Profile.IncludesEnvironmentSensors ||
                    manifest.SensorLibraries.Keys.Any(name => name is not ("dxcore.dll" or "nvml.dll" or "powrprof.dll" or "cfgmgr32.dll" or "user32.dll")))
                { throw new InvalidDataException("GpuSourceConsentRequired"); }
                foreach (var name in manifest.SensorLibraries.Keys)
                { CheckPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), name), root, user); }
            }
            else if (manifest.AllowGpuWake || manifest.SensorLibraries is not null)
            { throw new InvalidDataException("GpuSourceProfileMismatch"); }
            lab.Deployment = new(Path.Combine(collector, "Nexalyt.CollectorHost.exe"), manifest.Collector, manifest.SensorLibraries);
            if (manifest.EnableRecording)
            {
                if (!privatePreview || manifest.AutomatedTrial || !manifest.ExtendedSessions) { throw new InvalidDataException("RecordingRequiresPrivatePreview"); }
                var recordingRoot = Path.Combine(parent, "recordings");
                if (!Directory.Exists(recordingRoot) || new DriveInfo(Path.GetPathRoot(recordingRoot)!).DriveFormat != "NTFS")
                { throw new InvalidDataException("RecordingRootUnavailable"); }
                CheckPath(recordingRoot, root, user, privateData: true); lab.RecordingRoot = recordingRoot;
            }
            lab.AutomatedTrial = manifest.AutomatedTrial;
            lab.ExtendedSessions = manifest.ExtendedSessions;
            return lab;
        }
        catch { lab.Dispose(); throw; }
    }

    private void VerifyFiles(string directory, string stem, Dictionary<string, string> hashes, string root, SecurityIdentifier user)
    {
        string[] names = [stem + ".exe", stem + ".dll", stem + ".deps.json", stem + ".runtimeconfig.json",
            "Nexalyt.Contracts.dll", "Nexalyt.Domain.dll", "Nexalyt.Modules.Telemetry.dll"];
        if (hashes is null || hashes.Count != names.Length) { throw new InvalidDataException("LabDeploymentIncomplete"); }
        var count = 0;
        foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
        {
            if (++count > names.Length || !names.Contains(Path.GetFileName(entry), StringComparer.Ordinal) || Directory.Exists(entry))
            {
                throw new InvalidDataException("LabUnexpectedDeploymentEntry");
            }
        }
        if (count != names.Length) { throw new InvalidDataException("LabDeploymentIncomplete"); }
        foreach (var name in names)
        {
            var path = Path.Combine(directory, name);
            CheckPath(path, root, user);
            var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            _held.Add(file);
            if (!hashes.TryGetValue(name, out var hash) || hash is null || hash.Length != 64 || file.Length is < 1 or > 16 * 1024 * 1024 ||
                !CryptographicOperations.FixedTimeEquals(SHA256.HashData(file), Convert.FromHexString(hash)))
            {
                throw new InvalidDataException("LabArtifactMismatch");
            }
        }
    }

    private static void CheckPath(string path, string root, SecurityIdentifier user, bool privateData = false)
    {
        // Program Files deployments may inherit TrustedInstaller access from Windows.
        var installedProduct = !privateData && root.Equals(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Nexalyt"), StringComparison.OrdinalIgnoreCase);
        for (var current = path; current is not null; current = Path.GetDirectoryName(current))
        {
            var isDirectory = Directory.Exists(current);
            var item = isDirectory ? (FileSystemInfo)new DirectoryInfo(current) : new FileInfo(current);
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0) { throw new InvalidDataException("LabReparsePath"); }
            FileSystemSecurity acl = isDirectory ? new DirectoryInfo(current).GetAccessControl() : new FileInfo(current).GetAccessControl();
            var withinRoot = current.Equals(root, StringComparison.OrdinalIgnoreCase) ||
                current.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            if (acl.GetOwner(typeof(SecurityIdentifier)) is not SecurityIdentifier owner || !Trusted(owner, user, installedProduct || !withinRoot))
            {
                throw new InvalidDataException("LabUntrustedOwner");
            }
            var forbidden = FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles |
                FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;
            if (withinRoot || !isDirectory) { forbidden |= FileSystemRights.Write; }
            if (privateData && current.Equals(path, StringComparison.OrdinalIgnoreCase)) { forbidden |= FileSystemRights.ReadData; }
            foreach (FileSystemAccessRule rule in acl.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                if (rule.AccessControlType != AccessControlType.Allow || (rule.PropagationFlags & PropagationFlags.InheritOnly) != 0 ||
                    (rule.FileSystemRights & forbidden) == 0) { continue; }
                var sid = (SecurityIdentifier)rule.IdentityReference;
                if (!Trusted(sid, user, installedProduct || !withinRoot))
                {
                    throw new InvalidDataException("LabUntrustedWriterAcl");
                }
            }
        }
    }

    private static bool Trusted(SecurityIdentifier sid, SecurityIdentifier user, bool trustInstaller) =>
        sid == user || sid.IsWellKnown(WellKnownSidType.LocalSystemSid) || sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) ||
        (trustInstaller && sid.Value == "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464");

    public void Dispose()
    {
        foreach (var file in _held) { file.Dispose(); }
        _held.Clear();
    }

    internal sealed record ProcessResources(double CpuMs, long WorkingSet, long PrivateBytes, int Handles,
        long? ManagedHeapBytes = null, long? AllocatedBytes = null, int? Gen0 = null, int? Gen1 = null, int? Gen2 = null,
        long? DispatchReadyTimestamp = null);
    internal sealed record ResourcePoint(double ElapsedMs, ProcessResources Ui, ProcessResources? Worker,
        double? EffectiveCapacityCpuPercent, double? UiDispatchDelayMs,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] ProcessResources? StorageWorker = null,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] ProcessResources? CpuHelper = null,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] ProcessResources? GpuHelper = null,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] ProcessResources? DimmHelper = null)
    {
        public double? ObservedCapacityCpuPercent { get; init; }
        public bool CpuCoveragePartial { get; init; }
    }

    // Development evidence/abort policy, not an OS quota or a hostile-process sandbox.
    internal static string SerializeReport(object report, int maximumBytes)
    {
        if (maximumBytes is < 1 or > 1024 * 1024) { throw new ArgumentOutOfRangeException(nameof(maximumBytes)); }
        var buffer = new byte[maximumBytes];
        using var stream = new MemoryStream(buffer, writable: true); // Fixed capacity: cannot grow on oversized input.
        stream.SetLength(0);
        JsonSerializer.Serialize(stream, report);
        return System.Text.Encoding.UTF8.GetString(buffer, 0, checked((int)stream.Position));
    }

    internal sealed class ResourceBudget(int processors, bool extendedSessions = false, bool rolling = false)
    {
        internal const int MaximumPoints = 60;
        internal const int ExtendedMaximumPoints = 330;
        internal const long MaximumPrivateBytes = 350L * 1024 * 1024;
        internal const double MaximumCpuPercent = 2;
        internal const int MaximumHighCpuIntervals = 3;
        internal const int MaximumFailureDetailsCharacters = 1536;
        private readonly List<ResourcePoint> _points = new(!rolling && extendedSessions ? ExtendedMaximumPoints : MaximumPoints);
        private double _previousWorkerCpu, _previousStorageCpu, _previousCpuHelperCpu, _previousGpuHelperCpu, _previousDimmHelperCpu;
        private int _highCpuIntervals;
        private readonly bool[] _seenCpu = new bool[5];
        internal IReadOnlyList<ResourcePoint> Points => _points;
        internal string? FailureCode { get; private set; }

        internal void Add(double elapsedMs, ProcessResources ui, ProcessResources? worker, double? uiDispatchDelayMs = null, ProcessResources? storageWorker = null, ProcessResources? cpuHelper = null, ProcessResources? gpuHelper = null, ProcessResources? dimmHelper = null)
        {
            if (FailureCode is not null) { return; }
            var previous = _points.Count == 0 ? null : _points[^1];
            if (processors <= 0 || !double.IsFinite(elapsedMs) || elapsedMs < 0 ||
                (previous is not null && (elapsedMs <= previous.ElapsedMs || ui.CpuMs < previous.Ui.CpuMs)) ||
                (uiDispatchDelayMs is { } delay && (!double.IsFinite(delay) || delay < 0)) ||
                !Valid(ui) || (worker is not null && (!Valid(worker) || worker.CpuMs < _previousWorkerCpu)) ||
                (storageWorker is not null && (!Valid(storageWorker) || storageWorker.CpuMs < _previousStorageCpu)) ||
                (cpuHelper is not null && (!Valid(cpuHelper) || cpuHelper.CpuMs < _previousCpuHelperCpu)) ||
                (gpuHelper is not null && (!Valid(gpuHelper) || gpuHelper.CpuMs < _previousGpuHelperCpu)) ||
                (dimmHelper is not null && (!Valid(dimmHelper) || dimmHelper.CpuMs < _previousDimmHelperCpu)))
            {
                FailureCode = "InvalidResourceSample";
                return;
            }
            // Only adjacent pairs belong to this interval. First appearance/reappearance is a baseline,
            // never a lifetime CPU total divided by the latest (shorter) interval.
            var partial = false;
            double Delta(ProcessResources? current, ProcessResources? old, int component)
            {
                if (current is null) { if (_seenCpu[component]) { partial = true; } return 0; }
                _seenCpu[component] = true;
                if (old is null) { partial = true; return 0; }
                return current.CpuMs - old.CpuMs;
            }
            var delta = ui.CpuMs - (previous?.Ui.CpuMs ?? ui.CpuMs) +
                Delta(worker, previous?.Worker, 0) + Delta(storageWorker, previous?.StorageWorker, 1) +
                Delta(cpuHelper, previous?.CpuHelper, 2) + Delta(gpuHelper, previous?.GpuHelper, 3) +
                Delta(dimmHelper, previous?.DimmHelper, 4);
            var observedPercent = previous is null ? (double?)null : 100 * delta / ((elapsedMs - previous.ElapsedMs) * processors);
            if (observedPercent is { } value && !double.IsFinite(value)) { FailureCode = "InvalidResourceSample"; return; }
            _previousWorkerCpu = worker?.CpuMs ?? _previousWorkerCpu;
            _previousStorageCpu = storageWorker?.CpuMs ?? _previousStorageCpu;
            _previousCpuHelperCpu = cpuHelper?.CpuMs ?? _previousCpuHelperCpu;
            _previousGpuHelperCpu = gpuHelper?.CpuMs ?? _previousGpuHelperCpu;
            _previousDimmHelperCpu = dimmHelper?.CpuMs ?? _previousDimmHelperCpu;
            // Measured lower bounds still stop excessive CPU; incomplete coverage cannot masquerade as 0% total.
            _highCpuIntervals = observedPercent > MaximumCpuPercent ? _highCpuIntervals + 1 : 0;
            if (rolling && _points.Count == MaximumPoints) { _points.RemoveAt(0); }
            _points.Add(new(elapsedMs, ui, worker, partial ? null : observedPercent, uiDispatchDelayMs, storageWorker, cpuHelper, gpuHelper, dimmHelper)
            { ObservedCapacityCpuPercent = observedPercent, CpuCoveragePartial = partial });
            if (ui.PrivateBytes > MaximumPrivateBytes || (worker?.PrivateBytes ?? 0) > MaximumPrivateBytes - ui.PrivateBytes ||
                (storageWorker?.PrivateBytes ?? 0) > MaximumPrivateBytes - ui.PrivateBytes - (worker?.PrivateBytes ?? 0) ||
                (cpuHelper?.PrivateBytes ?? 0) > MaximumPrivateBytes - ui.PrivateBytes - (worker?.PrivateBytes ?? 0) - (storageWorker?.PrivateBytes ?? 0) ||
                (gpuHelper?.PrivateBytes ?? 0) > MaximumPrivateBytes - ui.PrivateBytes - (worker?.PrivateBytes ?? 0) - (storageWorker?.PrivateBytes ?? 0) - (cpuHelper?.PrivateBytes ?? 0) ||
                (dimmHelper?.PrivateBytes ?? 0) > MaximumPrivateBytes - ui.PrivateBytes - (worker?.PrivateBytes ?? 0) - (storageWorker?.PrivateBytes ?? 0) - (cpuHelper?.PrivateBytes ?? 0) - (gpuHelper?.PrivateBytes ?? 0))
            {
                FailureCode = "PrivateMemoryBudgetExceeded";
            }
            else if (_highCpuIntervals >= MaximumHighCpuIntervals) { FailureCode = "CpuBudgetExceeded"; }
            else if (!rolling && _points.Count == (extendedSessions ? ExtendedMaximumPoints : MaximumPoints)) { FailureCode = "ResourcePointBoundExceeded"; }
        }

        // Built only after a fault. Never retain the budget/list/worker object in the ViewModel.
        internal string? DescribeFailure()
        {
            if (FailureCode is null) { return null; }
            if (FailureCode == "InvalidResourceSample")
            { return "Historical resource guard decision: InvalidResourceSample. No valid triggering interval was retained; no values are inferred."; }
            var text = new StringBuilder(MaximumFailureDetailsCharacters);
            text.Append("Historical resource guard decision: ").Append(FailureCode).Append(". Not current sensor readings or a saved session.\n")
                .Append("CPU limit=").Append(Number(MaximumCpuPercent)).Append("% effective capacity; consecutive intervals=")
                .Append(_highCpuIntervals).Append('/').Append(MaximumHighCpuIntervals).Append("; logical processors=").Append(processors)
                .Append("; private limitMiB=").Append(Number(MaximumPrivateBytes / 1048576d)).Append(".\n")
                .Append("Last up to4 existing guard points. CPU times are cumulative; guard% includes observed worker deltas. Paired worker delta is N/A when either adjacent sample is missing;missing/lagging samples and unobserved tail limit attribution;N/A is not zero. UIA/other work is not separated.\n");
            for (var i = Math.Max(0, _points.Count - 4); i < _points.Count; i++)
            {
                var point = _points[i];
                var previous = i > 0 ? _points[i - 1] : null;
                text.Append("tMs=").Append(Number(point.ElapsedMs)).Append("; dtMs=").Append(Number(previous is null ? null : point.ElapsedMs - previous.ElapsedMs))
                    .Append("; uiCpuMs=").Append(Number(point.Ui.CpuMs)).Append("; uiDeltaMs=").Append(Number(previous is null ? null : point.Ui.CpuMs - previous.Ui.CpuMs))
                    .Append("; workerCpuMs=").Append(Number(point.Worker?.CpuMs))
                    .Append("; pairedWorkerDeltaMs=").Append(Number(point.Worker is null || previous?.Worker is null ? null : point.Worker.CpuMs - previous.Worker.CpuMs))
                    .Append("; guardCpuPct=").Append(Number(point.ObservedCapacityCpuPercent)).Append(point.CpuCoveragePartial ? " (lower bound; incomplete pairs)" : "")
                    .Append("; uiPrivateMiB=").Append(Number(point.Ui.PrivateBytes / 1048576d))
                    .Append("; workerPrivateMiB=").Append(Number(point.Worker?.PrivateBytes / 1048576d));
                if (point.StorageWorker is { } storage) { text.Append("; storageCpuMs=").Append(Number(storage.CpuMs)).Append("; storagePrivateMiB=").Append(Number(storage.PrivateBytes / 1048576d)); }
                text.Append('\n');
            }
            return text.Length <= MaximumFailureDetailsCharacters ? text.ToString() :
                "Historical resource guard decision: " + FailureCode + ". Numeric context exceeded its bound and was not retained.";
        }
        private static string Number(double? value) => value?.ToString("G17", CultureInfo.InvariantCulture) ?? "N/A";

        private static bool Valid(ProcessResources value) => double.IsFinite(value.CpuMs) && value.CpuMs >= 0 &&
            value.WorkingSet >= 0 && value.PrivateBytes >= 0 && value.Handles >= 0 &&
            value.ManagedHeapBytes is not < 0 && value.AllocatedBytes is not < 0 &&
            value.Gen0 is not < 0 && value.Gen1 is not < 0 && value.Gen2 is not < 0;
    }
}
