using System.Text.Json.Serialization;

namespace Pos.Core;

/// <summary>Draft-only option IDs; unknown JSON members are rejected.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LanDraftBillOptionSelection(string GroupId, string ValueId);

/// <summary>IDs and customer-entered notes only. No price, tax, total, actor, paid flag or CartJson; unknown JSON members are rejected.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LanDraftBillLine(string ProductId, int Quantity,
    IReadOnlyList<LanDraftBillOptionSelection> Selections, string Note = "", string? ComboId = null);

/// <summary>
/// A discount the operator asked for, as INTENT only: no amount, label, allocation or approver identity travels. The
/// Server recomputes the money with its own calculator, against its own policy and the authorized actor, and the bill
/// it returns is the quotation — the Client never proves a price.
/// </summary>
public enum LanDraftDiscountKind { ManualPercentage, ManualFixed }

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LanDraftDiscount(LanDraftDiscountKind Kind, decimal Value, string Reason);

/// <summary>Creates a NEW bill. Table-bound drafts must prove their existing actor/shift-owned reservation.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LanSaveDraftBillCommand(Guid CommandId, IReadOnlyList<LanDraftBillLine> Lines,
    string? TableId = null, string? ExpectedTableRevision = null, Guid? ReservationId = null,
    IReadOnlyList<LanDraftDiscount>? Discounts = null, string? RequestedOrderCode = null,
    string? CustomerId = null, string? CouponId = null, int? LoyaltyPoints = null,
    // The VAT policy revision the Client displayed. Omitted (null) only for pre-upgrade commands so stored CommandJson
    // receipts still replay byte-for-byte. A present revision that is no longer current is rejected as VatPolicyChanged.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? VatPolicyRevision = null,
    // Bounded service-mode token ("takeaway" | "dinein"). Omitted when null: a missing token always means legacy
    // (takeaway without a table, dine-in with a table), so pre-upgrade receipts keep replaying.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ServiceMode = null);

/// <summary>Bounded LAN wire tokens for the service mode. No Vietnamese text and no enum integers on the wire.</summary>
public static class LanServiceModeTokens
{
    public const string Takeaway = "takeaway";
    public const string DineIn = "dinein";
    public static bool IsKnown(string? token) => token is Takeaway or DineIn;
}

// Values are appended only: existing numeric values must keep their meaning for stored receipts.
public enum LanDraftBillOutcome { Applied, Replayed, Conflict, Invalid, VatPolicyChanged }

/// <summary>Total is a server quotation, not payment proof. Missing lookup remains unknown.</summary>
public sealed record LanDraftBillResult(LanDraftBillOutcome Outcome, string? BillId = null,
    string? OrderCode = null, int? Revision = null, decimal? Total = null, decimal? VatRate = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] VatPricingMode? VatMode = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? VatPolicyRevision = null,
    // Authoritative service-mode echo so a Client detects divergence instead of assuming agreement.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ServiceMode = null);

/// <summary>Host freshly authorizes actor, open shift, Sales and (for dine-in) Tables. New customer attachments also require CustomersLookup/CustomersManage and CustomerProfiles; coupon and loyalty intents require their modules. The Server creates loyalty holds atomically with accepted drafts; omitted entitlement arguments fail closed for loyalty. Exact actor/shift receipts remain replayable after entitlement changes.</summary>
public interface ILanDraftBillStore
{
    Task<LanDraftBillResult> SaveDraftBillAsync(LanSaveDraftBillCommand command, string actorId, string shiftId,
        bool promotionsAllowed = true, bool loyaltyAllowed = false);
    Task<LanDraftBillResult?> FindDraftBillReceiptAsync(LanSaveDraftBillCommand command, string actorId, string shiftId);
}

public static class LanDraftBillValidation
{
    public static bool IsValid(LanSaveDraftBillCommand? command)
    {
        if (command is null || command.CommandId == Guid.Empty || command.Lines is null or { Count: < 1 or > 32 }) return false;
        bool Id(string? value) => value is { Length: > 0 and <= 128 } && !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl);
        if (command.TableId is null)
        {
            if (command.ExpectedTableRevision is not null || command.ReservationId is not null) return false;
        }
        else if (!Id(command.TableId) || command.ExpectedTableRevision is not { Length: > 0 and <= 64 } ||
            command.ExpectedTableRevision.Any(char.IsControl) || command.ReservationId is null || command.ReservationId == Guid.Empty) return false;
        if (command.RequestedOrderCode is { } orderCode && (!Id(orderCode) || orderCode.Length > 64)) return false;
        if (command.CustomerId is { } customerId && !Id(customerId)) return false;
        if (command.CouponId is { } couponId && !Id(couponId)) return false;
        if (command.LoyaltyPoints is { } points && (points is < 1 or > 1_000_000 ||
            command.CustomerId is null || command.RequestedOrderCode is null)) return false;
        // Null = a pre-upgrade command (accepted, priced under the Server's current policy). A present revision is >= 0.
        if (command.VatPolicyRevision is < 0) return false;
        // Unknown token or a table combined with takeaway fails closed. A missing token is always legacy.
        if (command.ServiceMode is { } mode && (!LanServiceModeTokens.IsKnown(mode) ||
            (mode == LanServiceModeTokens.Takeaway && command.TableId is not null))) return false;
        return command.Lines.All(line => line is not null && Id(line.ProductId) && line.Quantity is >= 1 and <= 100 &&
            // Combo component choices and override approvals remain separate Server-authoritative intents.
            line.ComboId is null && line.Note is { Length: <= 500 } &&
            !line.Note.Any(character => char.IsControl(character) && character is not '\n' and not '\r' and not '\t') &&
            line.Selections is { Count: <= 64 } && line.Selections.All(selection => selection is not null && Id(selection.GroupId) && Id(selection.ValueId)) &&
            line.Selections.Distinct().Count() == line.Selections.Count) && ValidDiscounts(command.Discounts);
    }

    /// <summary>
    /// Discount intents are bounded and never carry money: a percentage is 0-100 with two decimals, a fixed amount is a
    /// positive VND figure, the reason is required text, and at most two may be requested. Whether they are allowed at
    /// all, and how much they are worth, is the Server's decision.
    /// </summary>
    private static bool ValidDiscounts(IReadOnlyList<LanDraftDiscount>? discounts)
    {
        if (discounts is null) return true;
        if (discounts.Count is < 1 or > 2) return false;
        return discounts.All(discount => discount is not null && discount.Kind switch
        {
            LanDraftDiscountKind.ManualPercentage => discount.Value > 0m && discount.Value <= 100m &&
                discount.Value == decimal.Round(discount.Value, 2),
            LanDraftDiscountKind.ManualFixed => discount.Value > 0m && discount.Value <= 1_000_000_000m &&
                discount.Value == decimal.Round(discount.Value, 0),
            _ => false
        } && discount.Reason is { Length: >= 3 and <= 200 } && discount.Reason == discount.Reason.Trim() &&
            !discount.Reason.Any(char.IsControl));
    }
}
