namespace Pos.Core;

/// <summary>A durable snapshot of the one active terminal cart. Drafts expire after 24 hours.</summary>
public sealed record CartRecoveryDraft(
    string WorkSessionId,
    string UserId,
    string SnapshotJson,
    DateTimeOffset UpdatedAt,
    DateTimeOffset ExpiresAt);

public interface ICartRecoveryStore
{
    void SaveImmediate(CartRecoveryDraft draft);
    void DeleteImmediate(string workSessionId);
    Task SaveAsync(CartRecoveryDraft draft, CancellationToken cancellationToken = default);
    Task<CartRecoveryDraft?> FindAsync(string workSessionId, string userId, CancellationToken cancellationToken = default);
    Task DeleteAsync(string workSessionId, CancellationToken cancellationToken = default);
    Task DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken = default);
}

public sealed record CartRecoverySnapshot(
    IReadOnlyList<CartLine> Lines,
    IReadOnlyList<PriceAdjustment> Adjustments,
    decimal VatRate,
    CustomerSnapshot? Customer,
    DiningTableSnapshot? Table,
    string? OrderCode,
    string? OpenBillId,
    int OpenBillRevision,
    bool IsPaymentLocked,
    SalesChannel SalesChannel = SalesChannel.Takeaway,
    string BranchId = "*",
    IReadOnlyList<AppliedPriceRuleSnapshot>? AppliedPrices = null,
    IReadOnlyList<AppliedServiceChargeSnapshot>? AppliedServiceCharges = null,
    ReservationSnapshot? Reservation = null,
    OrderSource Source = OrderSource.Counter,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    VatPricingMode VatMode = VatPricingMode.TaxExclusive,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    long VatPolicyRevision = 0);

public enum OrderCommitFaultPoint { BeforeTransaction, WithinTransaction, AfterCommit }

/// <summary>Test-only hook used to prove transaction rollback and idempotent acknowledgement recovery.</summary>
public interface IOrderCommitFaultInjector
{
    void ThrowIfRequested(OrderCommitFaultPoint point);
}

public sealed class TransientOrderCommitException(string message) : IOException(message);
