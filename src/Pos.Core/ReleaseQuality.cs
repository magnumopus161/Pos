namespace Pos.Core;

public enum ReleaseEvidenceStatus
{
    Missing,
    Passed,
    Failed,
    Skipped
}

public enum ReleaseEvidenceKind
{
    Build,
    AutomatedTests,
    SecurityScan,
    ManualApproval,
    Prerequisite
}

public sealed record ReleaseEvidenceItem(
    string Name,
    ReleaseEvidenceKind Kind,
    ReleaseEvidenceStatus Status,
    DateTimeOffset? RecordedAt = null,
    string? Artifact = null,
    string? Details = null,
    int Total = 0,
    int Passed = 0,
    int Failed = 0,
    int Skipped = 0,
    int VulnerabilityCount = 0,
    string? ApprovedBy = null,
    string? CandidateCommit = null,
    string? ArtifactSha256 = null,
    string? ArtifactIntegrityError = null);

public sealed record ReleaseCandidateEvidence(
    string Commit,
    DateTimeOffset EvaluatedAt,
    int MaximumEvidenceAgeHours,
    bool CleanWorktree,
    int OpenSeverityOneOrTwoIssues,
    IReadOnlyList<ReleaseEvidenceItem> Evidence,
    int SchemaVersion = 1);

public sealed record ReleaseGateDecision(
    bool IsGo,
    string Status,
    IReadOnlyList<string> Blockers);

public static class ReleaseGateEvaluator
{
    public const int CurrentSchemaVersion = 1;

    public static readonly IReadOnlyDictionary<string, ReleaseEvidenceKind> RequiredEvidence =
        new Dictionary<string, ReleaseEvidenceKind>(StringComparer.OrdinalIgnoreCase)
        {
            ["release-build"] = ReleaseEvidenceKind.Build,
            ["signed-windows-package"] = ReleaseEvidenceKind.Build,
            ["signed-update-manifest"] = ReleaseEvidenceKind.Build,
            ["install-upgrade-retention"] = ReleaseEvidenceKind.AutomatedTests,
            ["core-tests"] = ReleaseEvidenceKind.AutomatedTests,
            ["app-tests"] = ReleaseEvidenceKind.AutomatedTests,
            ["migration-restore-tests"] = ReleaseEvidenceKind.AutomatedTests,
            ["webview-tests"] = ReleaseEvidenceKind.AutomatedTests,
            ["keyboard-page-quality"] = ReleaseEvidenceKind.AutomatedTests,
            ["documentation-gate"] = ReleaseEvidenceKind.AutomatedTests,
            ["documentation-dry-run"] = ReleaseEvidenceKind.ManualApproval,
            ["dependency-audit"] = ReleaseEvidenceKind.SecurityScan,
            ["security-review"] = ReleaseEvidenceKind.ManualApproval,
            ["rollback-rehearsal"] = ReleaseEvidenceKind.ManualApproval,
            ["native-windows-dpi"] = ReleaseEvidenceKind.ManualApproval,
            ["physical-hardware"] = ReleaseEvidenceKind.ManualApproval,
            ["p0-prerequisites"] = ReleaseEvidenceKind.Prerequisite,
            ["known-issues-triage"] = ReleaseEvidenceKind.ManualApproval,
            ["release-approval"] = ReleaseEvidenceKind.ManualApproval
        };

    public static IReadOnlyList<string> RequiredEvidenceNames => RequiredEvidence.Keys.ToArray();

    public static ReleaseGateDecision Evaluate(ReleaseCandidateEvidence candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var blockers = new List<string>();

        if (candidate.SchemaVersion != CurrentSchemaVersion)
            blockers.Add($"Evidence schema version {candidate.SchemaVersion} is unsupported; expected {CurrentSchemaVersion}.");
        if (!IsCommitHash(candidate.Commit))
            blockers.Add("Candidate commit must be a full 40- or 64-character hexadecimal hash.");
        if (!candidate.CleanWorktree)
            blockers.Add("Candidate worktree is not clean.");
        if (candidate.MaximumEvidenceAgeHours <= 0)
            blockers.Add("Maximum evidence age must be greater than zero.");
        if (candidate.OpenSeverityOneOrTwoIssues < 0)
            blockers.Add("Open severity-1/2 issue count cannot be negative.");
        else if (candidate.OpenSeverityOneOrTwoIssues > 0)
            blockers.Add($"{candidate.OpenSeverityOneOrTwoIssues} open severity-1/2 issue(s) remain.");

        var evidence = candidate.Evidence ?? [];
        foreach (var duplicate in evidence.GroupBy(item => item.Name, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1))
            blockers.Add($"Evidence '{duplicate.Key}' is duplicated.");

        var byName = evidence
            .GroupBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        foreach (var required in RequiredEvidence)
        {
            if (!byName.TryGetValue(required.Key, out var item))
            {
                blockers.Add($"Required evidence '{required.Key}' is missing.");
                continue;
            }

            ValidateItem(candidate, item, required.Value, blockers);
        }

        return new ReleaseGateDecision(blockers.Count == 0, blockers.Count == 0 ? "Go" : "No-Go", blockers);
    }

    private static void ValidateItem(
        ReleaseCandidateEvidence candidate,
        ReleaseEvidenceItem item,
        ReleaseEvidenceKind expectedKind,
        List<string> blockers)
    {
        if (item.Kind != expectedKind)
            blockers.Add($"Evidence '{item.Name}' has kind {item.Kind}; expected {expectedKind}.");
        if (item.Status != ReleaseEvidenceStatus.Passed)
            blockers.Add($"Evidence '{item.Name}' has status {item.Status}.");
        if (!string.Equals(item.CandidateCommit, candidate.Commit, StringComparison.OrdinalIgnoreCase))
            blockers.Add($"Evidence '{item.Name}' is not bound to candidate commit '{candidate.Commit}'.");

        if (item.RecordedAt is null)
            blockers.Add($"Evidence '{item.Name}' has no timestamp.");
        else if (candidate.MaximumEvidenceAgeHours > 0 &&
                 candidate.EvaluatedAt - item.RecordedAt.Value > TimeSpan.FromHours(candidate.MaximumEvidenceAgeHours))
            blockers.Add($"Evidence '{item.Name}' is stale.");
        else if (item.RecordedAt > candidate.EvaluatedAt.AddMinutes(5))
            blockers.Add($"Evidence '{item.Name}' has a future timestamp.");

        if (string.IsNullOrWhiteSpace(item.Artifact))
            blockers.Add($"Evidence '{item.Name}' has no artifact reference.");
        if (!IsSha256(item.ArtifactSha256))
            blockers.Add($"Evidence '{item.Name}' has no valid SHA-256 artifact digest.");
        if (!string.IsNullOrWhiteSpace(item.ArtifactIntegrityError))
            blockers.Add($"Evidence '{item.Name}' artifact integrity failed: {item.ArtifactIntegrityError}.");

        if (item.Total < 0 || item.Passed < 0 || item.Failed < 0 || item.Skipped < 0 || item.VulnerabilityCount < 0)
            blockers.Add($"Evidence '{item.Name}' contains a negative count.");

        if (expectedKind == ReleaseEvidenceKind.AutomatedTests &&
            (item.Total <= 0 || item.Failed != 0 || item.Skipped != 0 || item.Passed != item.Total))
            blockers.Add($"Test evidence '{item.Name}' must contain at least one test with all tests passed and zero skipped.");

        if (expectedKind == ReleaseEvidenceKind.SecurityScan && item.VulnerabilityCount != 0)
            blockers.Add($"Security evidence '{item.Name}' reports {item.VulnerabilityCount} vulnerability/vulnerabilities.");

        if (expectedKind == ReleaseEvidenceKind.ManualApproval && string.IsNullOrWhiteSpace(item.ApprovedBy))
            blockers.Add($"Manual evidence '{item.Name}' is unsigned.");
    }

    private static bool IsCommitHash(string? value) =>
        value is { Length: 40 or 64 } && value.All(Uri.IsHexDigit);

    private static bool IsSha256(string? value) =>
        value is { Length: 64 } && value.All(Uri.IsHexDigit);
}
