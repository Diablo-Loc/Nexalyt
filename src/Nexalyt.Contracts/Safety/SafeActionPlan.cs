using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Nexalyt.Contracts.Safety;

public enum SafeOperation
{
    ScanAppOwnedCache,
    RequestOfficialUninstall,
    AssessWindowsIntegrity,
    RepairWindowsImage,
    ApplyGamingProfile,
}

public enum ActionImpact
{
    Observation,
    AppOwnedData,
    SystemConfiguration,
}

public enum RollbackSupport
{
    None,
    SupportedWithPreconditions,
}

// Metadata only. Constructing a plan or a consent DTO grants no execution authority.
public sealed record SafeActionPlan
{
    public SafeActionPlan(Guid id, SafeOperation operation, string targetAlias,
        string artifactDigest, string targetStateDigest, ActionImpact impact, RollbackSupport rollback)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("A nonempty plan ID is required.", nameof(id));
        }

        if (!Enum.IsDefined(operation) || !Enum.IsDefined(impact) || !Enum.IsDefined(rollback))
        {
            throw new ArgumentException("Only known operation, impact and rollback identifiers are allowed.", nameof(operation));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(targetAlias);
        if (targetAlias.Length > 128 || targetAlias.Any(character =>
                !char.IsAsciiLetterOrDigit(character) && character is not '.' and not '_' and not '-'))
        {
            throw new ArgumentException("Use a redacted alias, never a command or raw path.", nameof(targetAlias));
        }

        Id = id;
        Operation = operation;
        TargetAlias = targetAlias;
        ArtifactDigest = NormalizeDigest(artifactDigest);
        TargetStateDigest = NormalizeDigest(targetStateDigest);
        Impact = impact;
        Rollback = rollback;
        string canonical = string.Create(CultureInfo.InvariantCulture,
            $"nexalyt-plan-v1|{Id:N}|{(int)Operation}|{TargetAlias}|{ArtifactDigest}|{TargetStateDigest}|{(int)Impact}|{(int)Rollback}");
        Fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    public Guid Id { get; }

    public SafeOperation Operation { get; }

    public string TargetAlias { get; }

    public string ArtifactDigest { get; }

    public string TargetStateDigest { get; }

    public ActionImpact Impact { get; }

    public RollbackSupport Rollback { get; }

    public string Fingerprint { get; }

    internal static string NormalizeDigest(string digest)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(digest);
        if (digest.Length != 64 || digest.Any(character => !char.IsAsciiHexDigit(character)))
        {
            throw new ArgumentException("A SHA256 hex digest is required.", nameof(digest));
        }

        return digest.ToUpperInvariant();
    }
}
