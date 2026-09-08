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
    string? ApprovedBy = null);

public sealed record ReleaseCandidateEvidence(
    string Commit,
    DateTimeOffset EvaluatedAt,
    int MaximumEvidenceAgeHours,
    bool CleanWorktree,
    int OpenSeverityOneOrTwoIssues,
    IReadOnlyList<ReleaseEvidenceItem> Evidence);

public sealed record ReleaseGateDecision(
    bool IsGo,
    string Status,
    IReadOnlyList<string> Blockers);

public static class ReleaseGateEvaluator
{
    public static readonly IReadOnlyList<string> RequiredEvidenceNames =
    [
        "release-build",
        "core-tests",
        "app-tests",
        "migration-restore-tests",
        "webview-tests",
        "keyboard-page-quality",
        "dependency-audit",
        "security-review",
        "rollback-rehearsal",
        "native-windows-dpi",
        "physical-hardware",
        "p0-prerequisites",
        "known-issues-triage",
        "release-approval"
    ];

    public static ReleaseGateDecision Evaluate(ReleaseCandidateEvidence candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var blockers = new List<string>();

        if (string.IsNullOrWhiteSpace(candidate.Commit))
            blockers.Add("Candidate commit is missing.");
        if (!candidate.CleanWorktree)
            blockers.Add("Candidate worktree is not clean.");
        if (candidate.MaximumEvidenceAgeHours <= 0)
            blockers.Add("Maximum evidence age must be greater than zero.");
        if (candidate.OpenSeverityOneOrTwoIssues > 0)
            blockers.Add($"{candidate.OpenSeverityOneOrTwoIssues} open severity-1/2 issue(s) remain.");

        var evidence = candidate.Evidence ?? [];
        foreach (var duplicate in evidence.GroupBy(item => item.Name, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1))
            blockers.Add($"Evidence '{duplicate.Key}' is duplicated.");

        var byName = evidence
            .GroupBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        foreach (var requiredName in RequiredEvidenceNames)
        {
            if (!byName.TryGetValue(requiredName, out var item))
            {
                blockers.Add($"Required evidence '{requiredName}' is missing.");
                continue;
            }

            ValidateItem(candidate, item, blockers);
        }

        return new ReleaseGateDecision(blockers.Count == 0, blockers.Count == 0 ? "Go" : "No-Go", blockers);
    }

    private static void ValidateItem(ReleaseCandidateEvidence candidate, ReleaseEvidenceItem item, List<string> blockers)
    {
        if (item.Status != ReleaseEvidenceStatus.Passed)
            blockers.Add($"Evidence '{item.Name}' has status {item.Status}.");

        if (item.RecordedAt is null)
            blockers.Add($"Evidence '{item.Name}' has no timestamp.");
        else if (candidate.MaximumEvidenceAgeHours > 0 &&
                 candidate.EvaluatedAt - item.RecordedAt.Value > TimeSpan.FromHours(candidate.MaximumEvidenceAgeHours))
            blockers.Add($"Evidence '{item.Name}' is stale.");
        else if (item.RecordedAt > candidate.EvaluatedAt.AddMinutes(5))
            blockers.Add($"Evidence '{item.Name}' has a future timestamp.");

        if (string.IsNullOrWhiteSpace(item.Artifact))
            blockers.Add($"Evidence '{item.Name}' has no artifact reference.");

        if (item.Kind == ReleaseEvidenceKind.AutomatedTests &&
            (item.Total <= 0 || item.Failed != 0 || item.Skipped != 0 || item.Passed != item.Total))
            blockers.Add($"Test evidence '{item.Name}' must contain at least one test with all tests passed and zero skipped.");

        if (item.Kind == ReleaseEvidenceKind.SecurityScan && item.VulnerabilityCount != 0)
            blockers.Add($"Security evidence '{item.Name}' reports {item.VulnerabilityCount} vulnerability/vulnerabilities.");

        if (item.Kind == ReleaseEvidenceKind.ManualApproval && string.IsNullOrWhiteSpace(item.ApprovedBy))
            blockers.Add($"Manual evidence '{item.Name}' is unsigned.");
    }
}
