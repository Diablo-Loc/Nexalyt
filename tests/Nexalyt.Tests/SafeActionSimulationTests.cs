using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexalyt.Contracts.Safety;

namespace Nexalyt.Tests;

[TestClass]
[TestCategory("Safety")]
public sealed class SafeActionSimulationTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;

    [TestMethod]
    public void DefaultPolicyDeniesWithoutCallingEffects()
    {
        var plan = Plan();
        var harness = new Simulation();
        harness.ArtifactReviewed = true;
        harness.AuthorityVerified = true;
        Assert.AreEqual(ActionStage.Denied, harness.Run(plan, Consent(plan)));
        Assert.AreEqual(0, harness.Effects);
    }

    [TestMethod]
    public void PreviewNeverCallsEffectsEvenWithConsent()
    {
        var plan = Plan();
        var harness = Approved();
        Assert.AreEqual(ActionStage.PreviewOnly, harness.Run(plan, Consent(plan), preview: true));
        Assert.AreEqual(0, harness.Effects);
    }

    [TestMethod]
    public void MissingExpiredOrUnverifiedConsentIsDenied()
    {
        var plan = Plan();
        var harness = Approved();
        Assert.AreEqual(ActionStage.Denied, harness.Run(plan, null));
        Assert.AreEqual(ActionStage.Denied, harness.Run(plan,
            new SafeActionConsent(plan.Fingerprint, "fixture-actor", Now)));
        harness.AuthorityVerified = false;
        Assert.AreEqual(ActionStage.Denied, harness.Run(plan, Consent(plan)));
        Assert.AreEqual(0, harness.Effects);
    }

    [TestMethod]
    public void ConsentCannotBeReplayedInSameSession()
    {
        var plan = Plan();
        var harness = Approved();
        Assert.AreEqual(ActionStage.Verified, harness.Run(plan, Consent(plan)));
        Assert.AreEqual(ActionStage.Denied, harness.Run(plan, Consent(plan)));
        Assert.AreEqual(1, harness.Effects);
    }

    [TestMethod]
    public void ChangedTargetArtifactOrSnapshotInvalidatesConsent()
    {
        var original = Plan();
        var consent = Consent(original);
        var harness = Approved();
        Assert.AreEqual(ActionStage.Denied, harness.Run(Plan(alias: "different-target"), consent));
        Assert.AreEqual(ActionStage.Denied, harness.Run(Plan(artifact: new string('B', 64)), consent));
        Assert.AreEqual(ActionStage.Denied, harness.Run(Plan(snapshot: new string('C', 64)), consent));
        Assert.AreEqual(0, harness.Effects);
    }

    [TestMethod]
    public void OperationNotInAllowlistIsDenied()
    {
        var plan = Plan(operation: SafeOperation.RequestOfficialUninstall);
        var harness = Approved();
        Assert.AreEqual(ActionStage.Denied, harness.Run(plan, Consent(plan)));
        Assert.AreEqual(0, harness.Effects);
    }

    [TestMethod]
    public void UnreviewedArtifactIsDeniedEvenWithVerifiedConsent()
    {
        var plan = Plan();
        var harness = Approved();
        harness.ArtifactReviewed = false;
        Assert.AreEqual(ActionStage.Denied, harness.Run(plan, Consent(plan)));
        Assert.AreEqual(0, harness.Effects);
    }

    [TestMethod]
    public void ConsentFingerprintBindsEveryPlanField()
    {
        var original = Plan();
        SafeActionPlan[] changed =
        [
            new(Guid.NewGuid(), original.Operation, original.TargetAlias, original.ArtifactDigest,
                original.TargetStateDigest, original.Impact, original.Rollback),
            new(original.Id, original.Operation, original.TargetAlias, original.ArtifactDigest,
                original.TargetStateDigest, ActionImpact.SystemConfiguration, original.Rollback),
            Plan(rollback: RollbackSupport.SupportedWithPreconditions),
            Plan(operation: SafeOperation.ApplyGamingProfile),
        ];
        Assert.IsTrue(changed.All(plan => plan.Fingerprint != original.Fingerprint));
    }

    [TestMethod]
    public void ApplicationHasNoExecutorImplementation()
    {
        var contracts = typeof(ISafeActionExecutor);
        var assemblies = new[] { contracts.Assembly, typeof(Nexalyt.Desktop.MainViewModel).Assembly,
            typeof(Nexalyt.Modules.Telemetry.SyntheticMeasurementProvider).Assembly,
            typeof(Nexalyt.Domain.Measurement).Assembly };
        Assert.IsFalse(assemblies.SelectMany(assembly => assembly.GetTypes())
            .Any(type => type.IsClass && !type.IsAbstract && contracts.IsAssignableFrom(type)));
    }

    [TestMethod]
    public void FailedPreconditionsDenyBeforeEffects()
    {
        var plan = Plan();
        var harness = Approved();
        harness.PreconditionsValid = false;
        Assert.AreEqual(ActionStage.Denied, harness.Run(plan, Consent(plan)));
        Assert.AreEqual(0, harness.Effects);
    }

    [TestMethod]
    public void JournalFailureBeforeStartIsFailClosed()
    {
        var plan = Plan();
        var harness = Approved();
        harness.FailJournalAt = ActionStage.Started;
        Assert.AreEqual(ActionStage.Failed, harness.Run(plan, Consent(plan)));
        Assert.AreEqual(0, harness.Effects);
    }

    [TestMethod]
    public void ValidatedAuthorizedAndStartedAreRecordedBeforeEffect()
    {
        var plan = Plan();
        var harness = Approved();
        Assert.AreEqual(ActionStage.Verified, harness.Run(plan, Consent(plan)));
        ActionStage[] expected = [ActionStage.Validated, ActionStage.Authorized, ActionStage.Started];
        CollectionAssert.AreEqual(expected, harness.JournalAtEffect);
        Assert.AreEqual(1, harness.Effects);
    }

    [TestMethod]
    public void PartialEffectOrFailedPostValidationRequiresRecovery()
    {
        var plan = Plan();
        var partial = Approved();
        partial.EffectFails = true;
        Assert.AreEqual(ActionStage.RecoveryRequired, partial.Run(plan, Consent(plan)));
        Assert.AreEqual(0, partial.Rollbacks);
        var invalidPost = Approved();
        invalidPost.PostconditionsValid = false;
        Assert.AreEqual(ActionStage.RecoveryRequired, invalidPost.Run(plan, Consent(plan)));
        Assert.AreEqual(0, invalidPost.Rollbacks);
    }

    [TestMethod]
    public void JournalFailureAfterEffectsCannotReportVerified()
    {
        var plan = Plan();
        var harness = Approved();
        harness.FailJournalAt = ActionStage.Verified;
        Assert.AreEqual(ActionStage.RecoveryRequired, harness.Run(plan, Consent(plan)));
        Assert.AreEqual(1, harness.Effects);
    }

    [TestMethod]
    public void RollbackNeedsSeparateAuthoritySupportAndVerifiedPreconditions()
    {
        var harness = Approved();
        Assert.IsFalse(harness.TryRollback(Plan(), explicitAuthority: true, recoveryPreconditions: true));
        var supported = Plan(rollback: RollbackSupport.SupportedWithPreconditions);
        Assert.IsFalse(harness.TryRollback(supported, explicitAuthority: true, recoveryPreconditions: true));
        harness.EffectFails = true;
        Assert.AreEqual(ActionStage.RecoveryRequired, harness.Run(supported, Consent(supported)));
        Assert.IsFalse(harness.TryRollback(supported, explicitAuthority: false, recoveryPreconditions: true));
        Assert.IsFalse(harness.TryRollback(supported, explicitAuthority: true, recoveryPreconditions: false));
        Assert.IsTrue(harness.TryRollback(supported, explicitAuthority: true, recoveryPreconditions: true));
        Assert.IsFalse(harness.TryRollback(supported, explicitAuthority: true, recoveryPreconditions: true));
        Assert.AreEqual(1, harness.Rollbacks);
    }

    [TestMethod]
    public void InvalidMetadataCannotBecomeAnActionPlan()
    {
        Assert.ThrowsExactly<ArgumentException>(() => Plan(alias: "a|shell command"));
        Assert.ThrowsExactly<ArgumentException>(() => Plan(artifact: "invalid"));
        Assert.ThrowsExactly<ArgumentException>(() => Plan(operation: (SafeOperation)999));
    }

    private static SafeActionPlan Plan(string alias = "fixture-target", string? artifact = null,
        string? snapshot = null, SafeOperation operation = SafeOperation.AssessWindowsIntegrity,
        RollbackSupport rollback = RollbackSupport.None)
    {
        return new SafeActionPlan(new Guid("00000000-0000-0000-0000-000000000001"), operation,
            alias, artifact ?? new string('A', 64), snapshot ?? new string('D', 64),
            ActionImpact.Observation, rollback);
    }

    private static SafeActionConsent Consent(SafeActionPlan plan) =>
        new(plan.Fingerprint, "fixture-actor", Now.AddMinutes(1));

    private static Simulation Approved()
    {
        var simulation = new Simulation { ArtifactReviewed = true, AuthorityVerified = true };
        simulation.Allowed.Add(SafeOperation.AssessWindowsIntegrity);
        return simulation;
    }

    // Test-only specification model: no real adapter, process, OS or file effects.
    private sealed class Simulation
    {
        private readonly HashSet<string> _consumed = new(StringComparer.Ordinal);
        private readonly HashSet<string> _rolledBack = new(StringComparer.Ordinal);
        private readonly List<ActionStage> _journal = [];

        public HashSet<SafeOperation> Allowed { get; } = [];

        public bool ArtifactReviewed { get; set; }

        public bool AuthorityVerified { get; set; }

        public bool PreconditionsValid { get; set; } = true;

        public bool PostconditionsValid { get; set; } = true;

        public bool EffectFails { get; set; }

        public ActionStage? FailJournalAt { get; set; }

        public int Effects { get; private set; }

        public int Rollbacks { get; private set; }

        public ActionStage[] JournalAtEffect { get; private set; } = [];

        public ActionStage Run(SafeActionPlan plan, SafeActionConsent? consent, bool preview = false)
        {
            if (preview)
            {
                return ActionStage.PreviewOnly;
            }

            if (!Allowed.Contains(plan.Operation) || !ArtifactReviewed || !AuthorityVerified ||
                consent is null || consent.ExpiresUtc <= Now || consent.PlanFingerprint != plan.Fingerprint ||
                _consumed.Contains(consent.PlanFingerprint) || !PreconditionsValid)
            {
                return ActionStage.Denied;
            }

            try
            {
                Append(ActionStage.Validated);
                Append(ActionStage.Authorized);
                Append(ActionStage.Started);
                _consumed.Add(consent.PlanFingerprint);
                JournalAtEffect = _journal.ToArray();
                Effects++;
                if (EffectFails || !PostconditionsValid)
                {
                    return ActionStage.RecoveryRequired;
                }

                Append(ActionStage.Verified);
                return ActionStage.Verified;
            }
            catch (InvalidOperationException)
            {
                return Effects > 0 ? ActionStage.RecoveryRequired : ActionStage.Failed;
            }
        }

        public bool TryRollback(SafeActionPlan plan, bool explicitAuthority, bool recoveryPreconditions)
        {
            if (!explicitAuthority || !recoveryPreconditions || !_consumed.Contains(plan.Fingerprint) ||
                _rolledBack.Contains(plan.Fingerprint) ||
                plan.Rollback != RollbackSupport.SupportedWithPreconditions)
            {
                return false;
            }

            Append(ActionStage.RollbackStarted);
            _rolledBack.Add(plan.Fingerprint);
            Rollbacks++;
            Append(ActionStage.RolledBack);
            return true;
        }

        private void Append(ActionStage stage)
        {
            if (FailJournalAt == stage)
            {
                throw new InvalidOperationException("Synthetic journal failure.");
            }

            _journal.Add(stage);
        }
    }
}
