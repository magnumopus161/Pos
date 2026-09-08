using Pos.Core;

namespace Pos.Core.Tests;

public sealed class ReleaseQualityTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 7, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Complete_current_signed_evidence_is_go()
    {
        var decision = ReleaseGateEvaluator.Evaluate(Candidate(CompleteEvidence()));

        Assert.True(decision.IsGo);
        Assert.Equal("Go", decision.Status);
        Assert.Empty(decision.Blockers);
    }

    [Theory]
    [InlineData(ReleaseEvidenceStatus.Failed)]
    [InlineData(ReleaseEvidenceStatus.Skipped)]
    [InlineData(ReleaseEvidenceStatus.Missing)]
    public void Nonpassing_test_evidence_is_no_go(ReleaseEvidenceStatus status)
    {
        var evidence = Replace("webview-tests", item => item with { Status = status });

        var decision = ReleaseGateEvaluator.Evaluate(Candidate(evidence));

        Assert.False(decision.IsGo);
        Assert.Contains(decision.Blockers, blocker => blocker.Contains("webview-tests") && blocker.Contains(status.ToString()));
    }

    [Fact]
    public void Zero_skipped_failed_or_inconsistent_test_counts_are_no_go()
    {
        var evidence = Replace("core-tests", item => item with { Total = 2, Passed = 1, Skipped = 1 });

        var decision = ReleaseGateEvaluator.Evaluate(Candidate(evidence));

        Assert.Contains(decision.Blockers, blocker => blocker.Contains("core-tests") && blocker.Contains("zero skipped"));
    }

    [Fact]
    public void Missing_stale_unsigned_and_vulnerable_evidence_are_all_reported()
    {
        var evidence = CompleteEvidence().Where(item => item.Name != "physical-hardware").ToList();
        evidence = evidence.Select(item => item.Name switch
        {
            "rollback-rehearsal" => item with { RecordedAt = Now.AddHours(-25) },
            "security-review" => item with { ApprovedBy = null },
            "dependency-audit" => item with { VulnerabilityCount = 2 },
            _ => item
        }).ToList();

        var decision = ReleaseGateEvaluator.Evaluate(Candidate(evidence));

        Assert.False(decision.IsGo);
        Assert.Contains(decision.Blockers, blocker => blocker.Contains("physical-hardware") && blocker.Contains("missing"));
        Assert.Contains(decision.Blockers, blocker => blocker.Contains("rollback-rehearsal") && blocker.Contains("stale"));
        Assert.Contains(decision.Blockers, blocker => blocker.Contains("security-review") && blocker.Contains("unsigned"));
        Assert.Contains(decision.Blockers, blocker => blocker.Contains("dependency-audit") && blocker.Contains("2 vulnerability"));
    }

    [Fact]
    public void Dirty_candidate_and_open_critical_issues_are_no_go()
    {
        var decision = ReleaseGateEvaluator.Evaluate(Candidate(CompleteEvidence()) with
        {
            CleanWorktree = false,
            OpenSeverityOneOrTwoIssues = 1
        });

        Assert.Contains(decision.Blockers, blocker => blocker.Contains("not clean"));
        Assert.Contains(decision.Blockers, blocker => blocker.Contains("severity-1/2"));
    }

    [Fact]
    public void Duplicate_evidence_is_no_go()
    {
        var evidence = CompleteEvidence();
        evidence.Add(evidence[0]);

        var decision = ReleaseGateEvaluator.Evaluate(Candidate(evidence));

        Assert.Contains(decision.Blockers, blocker => blocker.Contains("duplicated"));
    }

    private static ReleaseCandidateEvidence Candidate(IReadOnlyList<ReleaseEvidenceItem> evidence) =>
        new("0123456789abcdef", Now, 24, true, 0, evidence);

    private static List<ReleaseEvidenceItem> Replace(string name, Func<ReleaseEvidenceItem, ReleaseEvidenceItem> replace) =>
        CompleteEvidence().Select(item => item.Name == name ? replace(item) : item).ToList();

    private static List<ReleaseEvidenceItem> CompleteEvidence() =>
        ReleaseGateEvaluator.RequiredEvidenceNames.Select(name =>
        {
            var kind = name switch
            {
                "core-tests" or "app-tests" or "migration-restore-tests" or "webview-tests" or "keyboard-page-quality" => ReleaseEvidenceKind.AutomatedTests,
                "dependency-audit" => ReleaseEvidenceKind.SecurityScan,
                "security-review" or "rollback-rehearsal" or "native-windows-dpi" or "physical-hardware" or "known-issues-triage" or "release-approval" => ReleaseEvidenceKind.ManualApproval,
                "p0-prerequisites" => ReleaseEvidenceKind.Prerequisite,
                _ => ReleaseEvidenceKind.Build
            };
            var tests = kind == ReleaseEvidenceKind.AutomatedTests;
            var manual = kind == ReleaseEvidenceKind.ManualApproval;
            return new ReleaseEvidenceItem(name, kind, ReleaseEvidenceStatus.Passed, Now.AddHours(-1), $"artifacts/{name}",
                Total: tests ? 1 : 0, Passed: tests ? 1 : 0, ApprovedBy: manual ? "independent-reviewer" : null);
        }).ToList();
}
