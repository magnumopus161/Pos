using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pos.Core;

public enum OpenBillState { Open, PaymentInProgress, Paid, Voided, Merged }

/// <summary>Serialized value snapshot: editing a restored cart never mutates the saved bill.</summary>
public sealed record OpenBill(string Id, string OrderCode, string CartJson, int Revision = 0,
    OpenBillState State = OpenBillState.Open)
{
    public static OpenBill Capture(string id, Cart cart, int revision = 0)
    {
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(cart.OrderCode))
            throw new InvalidOperationException("Bill cần ID và mã order.");
        if (cart.IsEmpty) throw new InvalidOperationException("Không lưu bill trống.");
        return new(id, cart.OrderCode, JsonSerializer.Serialize(new OpenBillCartSnapshot(
            cart.Lines, cart.Adjustments, cart.VatRate, cart.CustomerSnapshot, cart.DiningTable, cart.Reservation,
            cart.Source, cart.SalesChannel, cart.BranchId, cart.AppliedPrices, cart.AppliedServiceCharges,
            cart.VatMode, cart.VatPolicyRevision)), revision);
    }

    public Cart RestoreCart()
    {
        var snapshot = JsonSerializer.Deserialize<OpenBillCartSnapshot>(CartJson)
            ?? throw new InvalidOperationException("Snapshot bill không hợp lệ.");
        var cart = new Cart();
        cart.RestoreOpenBill(snapshot, OrderCode);
        return cart;
    }
}

public sealed record OpenBillCartSnapshot(IReadOnlyList<CartLine> Lines,
    IReadOnlyList<PriceAdjustment> Adjustments, decimal VatRate,
    CustomerSnapshot? Customer, DiningTableSnapshot? Table, ReservationSnapshot? Reservation = null,
    OrderSource Source = OrderSource.Counter, SalesChannel? SalesChannel = null, string BranchId = "*",
    IReadOnlyList<AppliedPriceRuleSnapshot>? AppliedPrices = null,
    IReadOnlyList<AppliedServiceChargeSnapshot>? AppliedServiceCharges = null,
    // Omitted at the legacy default so bills captured before the VAT policy upgrade serialize identically.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] VatPricingMode VatMode = VatPricingMode.TaxExclusive,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] long VatPolicyRevision = 0);

public sealed record OpenBillAudit(string Id, string BillId, int Revision, OpenBillState State,
    string ActorId, string? WorkSessionId, DateTimeOffset OccurredAt);

/// <summary>Optimistic revision checks prevent stale screens overwriting a payment-locked draft.</summary>
public interface IOpenBillStore
{
    Task<OpenBill?> FindAsync(string id);
    Task<IReadOnlyList<OpenBill>> ActiveAsync();
    Task<OpenBill> SaveAsync(OpenBill bill, string actorId, string? workSessionId = null);
    Task<OpenBill> TransitionAsync(string id, int expectedRevision, OpenBillState state, string actorId, string? workSessionId = null);
    Task<IReadOnlyList<OpenBillAudit>> AuditAsync(string id);
    Task<OpenBill> MergeAsync(BillRevision target, IReadOnlyList<BillRevision> sources, string actorId, string? workSessionId = null);
    Task<BillSplitResult> SplitAsync(BillRevision source, IReadOnlyDictionary<int, int> quantities, string actorId, string? workSessionId = null);
    Task<OpenBill> TransferAsync(BillRevision source, string targetTableId, string actorId, string? workSessionId = null);
    Task<OpenBill> ReleasePaymentAsync(BillRevision bill, string actorId, string? workSessionId = null);
}
