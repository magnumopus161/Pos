namespace Pos.Core;

/// <summary>Capabilities reported by the configured checkout adapter; local extraction is not a remote authorization contract.</summary>
public sealed record CheckoutCapabilities(PaymentSettings Settings, bool QrAvailable, bool IntegratedEdcAvailable,
    bool SplitFeatureEnabled);

public sealed record CheckoutOpenResult(string OrderCode, PaymentSession Session, CheckoutCapabilities Capabilities,
    bool Recovered, string? RecoveryMessage);

/// <summary>The stored session after one provider/deposit operation, plus transient UI hints.</summary>
public sealed record CheckoutSessionUpdate(PaymentSession Session, string? Status, string? TransientQrPayload = null);

public enum CheckoutTender { Cash, Qr, Card, Split }

/// <summary>Caller-supplied intent only. The adapter validates allocations against its stored session, never a caller-supplied total.</summary>
public sealed record CheckoutConfirmRequest(string OrderCode, CheckoutTender Tender, decimal Tendered,
    decimal CashAllocation, decimal SplitTendered, string Reference, string Note, bool ConfirmIndependentEdc = false);

/// <summary>The paid order is committed. <see cref="Warning"/> never means the payment failed.</summary>
public sealed record CheckoutPaid(string OrderCode, PaymentSession Session, bool TableNeedsReconciliation, string? Warning);

public sealed record CheckoutReceiptResult(bool Succeeded, string? Warning, string? PrintStatus, string? InvoiceStatus,
    bool PrintStatusIsAdditive, bool CanLeaveAutomatically);

/// <summary>A failed operation that may still have changed the persisted session (for example a lost provider reply).</summary>
public sealed class CheckoutOperationException(string message, PaymentSession? session = null, Exception? inner = null)
    : Exception(message, inner)
{
    public PaymentSession? Session { get; } = session;
}

/// <summary>
/// Intermediate shared-page checkout boundary. The local adapter executes in-process stores/providers;
/// this interface is not an authoritative remote endpoint. A future remote adapter must independently
/// validate actor/shift, catalogue pricing, ownership, CAS and exact durable command receipts.
/// Local replay protection is instance-scoped, not durable exactly-once delivery across restart.
/// </summary>
public interface ICheckoutGateway
{
    /// <summary>Finds/recovers/creates the session for the current cart and holds coupons and the table.</summary>
    Task<CheckoutOpenResult> OpenAsync(Cart cart, CancellationToken cancellationToken = default);

    Task<CheckoutSessionUpdate> ApplyDepositAsync(Cart cart, string orderCode, CancellationToken cancellationToken = default);
    Task<CheckoutSessionUpdate> CreateQrAsync(Cart cart, string orderCode, decimal amount, CancellationToken cancellationToken = default);
    Task<CheckoutSessionUpdate> CreateEdcAsync(Cart cart, string orderCode, CancellationToken cancellationToken = default);
    Task<CheckoutSessionUpdate> CheckProviderAsync(Cart cart, string orderCode, CancellationToken cancellationToken = default);

    /// <summary>Records the tender and commits the paid order, table and drawer effects. Exact request/cart replay is instance-scoped; changed replay is rejected.</summary>
    Task<CheckoutPaid> CommitAsync(Cart cart, CheckoutConfirmRequest request, CancellationToken cancellationToken = default);

    /// <summary>Prints the bill / completes invoicing for an already committed order. Never takes money; repeat printing/completion follows the configured service, not an exactly-once guarantee.</summary>
    Task<CheckoutReceiptResult> CompleteAsync(string orderCode, CancellationToken cancellationToken = default);

    /// <summary>Releases coupon holds taken by <see cref="OpenAsync"/> without touching the bill.</summary>
    Task ReleaseHoldsAsync(string? orderCode, CancellationToken cancellationToken = default);

    /// <summary>Back to sales: releases holds and reopens a bill locked for payment.</summary>
    Task ReleaseAsync(Cart cart, string? orderCode, CancellationToken cancellationToken = default);
}
