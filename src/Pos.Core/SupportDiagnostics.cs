namespace Pos.Core;

public enum HardwareTestKind { ReceiptPrinter, LabelPrinter, CashDrawer, NetworkEndpoint }
public enum HardwareTestState { Running, Passed, Failed, Unknown }

public sealed record HardwareTestResult(
    string CorrelationId,
    HardwareTestKind Kind,
    HardwareTestState State,
    string Message,
    int Attempts,
    DateTimeOffset StartedAt,
    DateTimeOffset CompletedAt);

public sealed record SupportBundleResult(string Path, string FileName, long Size, DateTimeOffset CreatedAt);

public interface ISupportEventLog
{
    Task WriteAsync(string correlationId, string eventName, string state, string safeMessage, CancellationToken cancellationToken = default);
    Task<string> ReadRedactedAsync(CancellationToken cancellationToken = default);
}

public interface ISupportDiagnosticsService
{
    Task<HardwareTestResult> TestReceiptPrinterAsync(CancellationToken cancellationToken = default);
    Task<HardwareTestResult> TestLabelPrinterAsync(CancellationToken cancellationToken = default);
    Task<HardwareTestResult> TestCashDrawerAsync(CancellationToken cancellationToken = default);
    Task<HardwareTestResult> TestNetworkEndpointAsync(string endpoint, CancellationToken cancellationToken = default);
    Task<SupportBundleResult> ExportBundleAsync(CancellationToken cancellationToken = default);
}

public sealed record ReleaseGateEvidence(
    int SeverityOneOpen,
    int SeverityTwoOpen,
    int FunctionalFailed,
    int FunctionalSkipped,
    bool MigrationRestorePassed,
    bool SecurityReviewApproved,
    bool RollbackRehearsalPassed,
    bool WindowsSmokeApproved,
    bool HardwareApproved,
    bool DependenciesReady);

public sealed record ReleaseReadinessDecision(bool CanRelease, IReadOnlyList<string> Blockers)
{
    public static ReleaseReadinessDecision Evaluate(ReleaseGateEvidence evidence)
    {
        var blockers = new List<string>();
        if (evidence.SeverityOneOpen > 0 || evidence.SeverityTwoOpen > 0) blockers.Add("Còn lỗi severity-1/2 chưa đóng.");
        if (evidence.FunctionalFailed > 0) blockers.Add("Release suite còn test thất bại.");
        if (evidence.FunctionalSkipped > 0) blockers.Add("Release suite còn test bị skip; skip không được tính là pass.");
        if (!evidence.MigrationRestorePassed) blockers.Add("Chưa có bằng chứng migration/restore đạt.");
        if (!evidence.SecurityReviewApproved) blockers.Add("Security review chưa được phê duyệt.");
        if (!evidence.RollbackRehearsalPassed) blockers.Add("Chưa diễn tập rollback đạt yêu cầu.");
        if (!evidence.WindowsSmokeApproved) blockers.Add("Chưa ký duyệt smoke test Windows production-like.");
        if (!evidence.HardwareApproved) blockers.Add("Chưa nghiệm thu thiết bị thật theo compatibility matrix.");
        if (!evidence.DependenciesReady) blockers.Add("Các P0-GATE phụ thuộc chưa hoàn tất.");
        return new(blockers.Count == 0, blockers);
    }
}
