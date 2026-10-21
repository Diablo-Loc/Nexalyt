namespace Nexalyt.Contracts.Safety;

public sealed record SafeActionConsent
{
    public SafeActionConsent(string planFingerprint, string actorId, DateTimeOffset expiresUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actorId);
        PlanFingerprint = SafeActionPlan.NormalizeDigest(planFingerprint);
        ActorId = actorId;
        ExpiresUtc = expiresUtc.ToUniversalTime();
    }

    public string PlanFingerprint { get; }

    public string ActorId { get; }

    public DateTimeOffset ExpiresUtc { get; }
}

public enum ActionStage
{
    Proposed,
    PreviewOnly,
    Denied,
    Validated,
    Authorized,
    Started,
    Verified,
    Failed,
    RecoveryRequired,
    RollbackStarted,
    RolledBack,
}

public sealed record ActionJournalRecord(Guid PlanId, string PlanFingerprint,
    ActionStage Stage, DateTimeOffset TimestampUtc, string EvidenceCode);

public sealed record SafeActionResult(ActionStage Stage, string ReasonCode);

public interface IActionJournal
{
    ValueTask AppendAsync(ActionJournalRecord record, CancellationToken cancellationToken);
}

// Future implementation requires a separate authorization authority and reviewed adapters.
// Phase 00 has no implementation of this interface in any application project.
public interface ISafeActionExecutor
{
    ValueTask<SafeActionResult> PreviewAsync(SafeActionPlan plan, CancellationToken cancellationToken);

    ValueTask<SafeActionResult> ExecuteAsync(SafeActionPlan plan, SafeActionConsent consent,
        CancellationToken cancellationToken);
}
