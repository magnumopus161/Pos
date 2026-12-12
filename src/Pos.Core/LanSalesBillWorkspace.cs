using System.Text.Json;

namespace Pos.Core;

/// <summary>Server-authoritative shared bill saves. Bounded drafts and single-line edits carry
/// intent only; unsupported workflows fail explicitly, never fall back to generic bill persistence.</summary>
public sealed partial class LanSalesBillWorkspace(Cart cart, ILanBusinessClient client,
    ILanDraftBillIntentStore intents, LanDraftBillWorkflow workflow, IPosSession session,
    ILanBillEditIntentStore? editIntents = null) : ISalesBillWorkspace
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<OpenBill?> SaveCurrentAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            await session.RefreshAsync().ConfigureAwait(false);
            if (!session.IsAuthenticated || !session.HasOpenShift || !session.HasPermission(PosPermission.SalesAccess) ||
                session.User is not { } actor || session.WorkSession is not { } shift)
                throw new UnauthorizedAccessException("Cần đăng nhập và ca đang mở để lưu bill.");
            var originalKey = cart.PaymentSnapshotKey();
            var loaded = await intents.LoadPendingDraftBillAsync(actor.Id, shift.Id).ConfigureAwait(false);
            if (loaded.Status is not LanDraftBillIntentLoadStatus.None and not LanDraftBillIntentLoadStatus.Restored)
                throw new InvalidOperationException(loaded.RecoveryMessage ?? "Yêu cầu lưu bill đang bị chặn; giữ nguyên để đối soát.");
            LanDraftBillWorkflowResult result;
            LanSaveDraftBillCommand command;
            if (loaded.Command is { } pending)
            {
                command = pending;
                if (!cart.IsEmpty && !Matches(cart, pending))
                    throw new InvalidOperationException("Giỏ hiện tại khác yêu cầu chưa rõ kết quả. Không ghi đè hoặc tạo bill mới.");
                result = await workflow.RecoverAsync().ConfigureAwait(false); // Recovery is lookup ONLY.
            }
            else
            {
                if (cart.OpenBillId is not null)
                    return await SaveTrackedAsync(actor.Id, shift.Id, originalKey).ConfigureAwait(false);
                if (editIntents is not null && (await editIntents.LoadPendingBillEditAsync().ConfigureAwait(false)).Status != LanBillEditIntentLoadStatus.None)
                    throw new InvalidOperationException("Có yêu cầu sửa bill đang chờ đối soát. Không tạo bill mới.");
                if (cart.IsEmpty) return null;
                RequireSupported(cart);
                Guid? reservationId = null;
                string? tableRevision = null;
                if (cart.DiningTable is { } table)
                {
                    // A cart seated by the shared reservations page carries THE BOOKING and no LAN table reservation;
                    // the Server accepts that booking as the table's owner (it must be Seated on this very table with
                    // the same order code), so the booking id is what the draft command must carry.
                    if (cart.Reservation is { Id: { } bookingId } && Guid.TryParse(bookingId, out var booking) &&
                        booking != Guid.Empty)
                    {
                        var snapshot = await client.TablesAsync().ConfigureAwait(false);
                        var row = snapshot?.Tables.FirstOrDefault(candidate => candidate.Id == table.TableId);
                        if (row?.Revision is not { Length: > 0 } tableCurrentRevision)
                            throw new InvalidOperationException("Không tải được bàn từ máy chủ. Tải lại trước khi lưu bill.");
                        reservationId = booking;
                        tableRevision = tableCurrentRevision;
                    }
                    else
                    {
                        var reservation = await client.FindCurrentTableReservationAsync().ConfigureAwait(false);
                        if (reservation is not { Outcome: LanTableReservationOutcome.Applied or LanTableReservationOutcome.Replayed,
                            ReservationId: { } reservedId, TableRevision.Length: > 0 } ||
                            reservation.TableId != table.TableId || reservedId == Guid.Empty)
                            throw new InvalidOperationException("Không có quyền giữ bàn của tài khoản/ca hiện tại.");
                        reservationId = reservation.ReservationId;
                        tableRevision = reservation.TableRevision;
                    }
                }
                RequireUnchanged(actor.Id, shift.Id, originalKey);
                command = new(Guid.NewGuid(), Lines(cart), cart.DiningTable?.TableId, tableRevision, reservationId,
                    DiscountIntents(cart), cart.OrderCode, cart.CustomerSnapshot?.Id, CouponIntent(cart), LoyaltyPointsIntent(cart),
                    // Always send the displayed revision (0 included) so even the owner's FIRST VAT change is detected.
                    cart.VatPolicyRevision, ServiceModeToken(cart));
                result = await workflow.SaveAsync(command).ConfigureAwait(false);
                if (result is { State: LanDraftBillWorkflowState.PolicyChanged, Receipt: { VatRate: { } rate, VatMode: { } mode, VatPolicyRevision: { } revision } })
                {
                    // Show the refreshed authoritative totals; the operator reviews and saves again with a new intent.
                    cart.SetVatPolicy(new VatPolicy(rate, mode, revision));
                    throw new InvalidOperationException(result.Message);
                }
            }
            if (result.State != LanDraftBillWorkflowState.Committed || result.Receipt is not { } receipt)
                throw new InvalidOperationException(result.Message ?? "Chưa rõ kết quả lưu bill. Giữ nguyên yêu cầu.");
            var authoritative = await client.SalesBillSnapshotAsync(receipt.BillId!).ConfigureAwait(false)
                ?? throw new InvalidOperationException("Bill đã có biên nhận nhưng chưa tải được dữ liệu. Giữ yêu cầu để phục hồi.");
            var saved = authoritative.RestoreBill();
            RequireUnchanged(actor.Id, shift.Id, originalKey);
            if (saved.Id != receipt.BillId || saved.OrderCode != receipt.OrderCode || saved.Revision != receipt.Revision ||
                authoritative.Total != receipt.Total || authoritative.VatRate != receipt.VatRate ||
                receipt.ServiceMode != command.ServiceMode || !Matches(saved.RestoreCart(), command))
                throw new InvalidOperationException("Bill đã thay đổi hoặc dữ liệu không khớp biên nhận. Giữ nguyên yêu cầu để đối soát.");
            cart.LoadBill(saved); // Use only authoritative hydrated prices, labels and VAT, not the caller's draft.
            if (!await workflow.AcknowledgeCommittedAsync(command.CommandId).ConfigureAwait(false))
                throw new InvalidOperationException("Đã tải bill nhưng chưa xác nhận được trạng thái phục hồi. Không tạo bill mới.");
            return saved;
        }
        finally { _gate.Release(); }
    }

    private void RequireUnchanged(string actor, string shift, string key)
    {
        if (!session.IsAuthenticated || !session.HasOpenShift || !session.HasPermission(PosPermission.SalesAccess) ||
            session.User?.Id != actor || session.WorkSession?.Id != shift || cart.PaymentSnapshotKey() != key)
            throw new InvalidOperationException("Tài khoản/ca hoặc giỏ đã thay đổi trong khi lưu. Giữ nguyên yêu cầu.");
    }
    private static IReadOnlyList<LanDraftBillLine> Lines(Cart draft) => draft.Lines.Select(line =>
        new LanDraftBillLine(line.Product.Id, line.Quantity,
            line.SelectedOptions.Select(option => new LanDraftBillOptionSelection(option.GroupId, option.ValueId)).ToArray(), line.Note)).ToArray();
    /// <summary>Manual discounts travel as intent only; automatic promotions are recomputed by the Server.</summary>
    private static IReadOnlyList<LanDraftDiscount>? DiscountIntents(Cart draft)
    {
        var intents = new List<LanDraftDiscount>();
        foreach (var adjustment in draft.Adjustments)
        {
            if (adjustment.Source is PriceAdjustmentSource.Promotion or PriceAdjustmentSource.Coupon or PriceAdjustmentSource.Loyalty)
                continue; // These sources have dedicated IDs/points and are independently recomputed/validated.
            if (adjustment.Source != PriceAdjustmentSource.Manual)
                // TODO(lan-parity): Client-side gap, tracked in docs/testing/LAN-SHARED-UI-PARITY.md
                throw new NotSupportedException("Nguồn giảm giá chưa được hỗ trợ. Không lưu sai dữ liệu.");
            intents.Add(new(adjustment.Kind switch
            {
                PriceAdjustmentKind.Percentage => LanDraftDiscountKind.ManualPercentage,
                PriceAdjustmentKind.FixedAmount => LanDraftDiscountKind.ManualFixed,
                // TODO(lan-parity): Client-side gap, tracked in docs/testing/LAN-SHARED-UI-PARITY.md
                _ => throw new NotSupportedException("Loại giảm giá này chưa được gửi lên máy chủ.")
            }, adjustment.RequestedValue, adjustment.Reason));
        }
        return intents.Count == 0 ? null : intents;
    }

    private static string? CouponIntent(Cart draft)
    {
        var coupons = draft.Adjustments.Where(adjustment => adjustment.Source == PriceAdjustmentSource.Coupon).ToArray();
        if (coupons.Length == 0) return null;
        if (coupons.Length != 1 || string.IsNullOrWhiteSpace(coupons[0].RuleId) || coupons[0].RuleVersion < 1)
            // TODO(lan-parity): Client-side gap, tracked in docs/testing/LAN-SHARED-UI-PARITY.md
            throw new NotSupportedException("Coupon thiếu mã rule hợp lệ. Không lưu sai dữ liệu.");
        return coupons[0].RuleId;
    }

    private static int? LoyaltyPointsIntent(Cart draft)
    {
        var redemptions = draft.Adjustments.Where(adjustment => adjustment.Source == PriceAdjustmentSource.Loyalty).ToArray();
        if (redemptions.Length == 0) return null;
        if (redemptions.Length != 1 || redemptions[0].Kind != PriceAdjustmentKind.Points ||
            redemptions[0].RequestedValue is < 1m or > 1_000_000m || decimal.Truncate(redemptions[0].RequestedValue) != redemptions[0].RequestedValue ||
            draft.CustomerSnapshot?.Id != redemptions[0].Reason)
            // TODO(lan-parity): Client-side gap, tracked in docs/testing/LAN-SHARED-UI-PARITY.md
            throw new NotSupportedException("Đổi điểm thiếu khách hàng hoặc số điểm hợp lệ. Không lưu sai dữ liệu.");
        return (int)redemptions[0].RequestedValue;
    }

    private static bool Matches(Cart draft, LanSaveDraftBillCommand command)
    {
        try { RequireSupported(draft); }
        catch (NotSupportedException) { return false; }
        if (draft.DiningTable?.TableId != command.TableId) return false;
        if (ServiceModeToken(draft) != command.ServiceMode) return false;
        if (draft.Reservation is { } booking && (!Guid.TryParse(booking.Id, out var bookingId) || bookingId != command.ReservationId))
            return false;
        if (JsonSerializer.Serialize(Lines(draft)) != JsonSerializer.Serialize(command.Lines)) return false;
        if (draft.CustomerSnapshot?.Id != command.CustomerId ||
            (command.RequestedOrderCode is not null && draft.OrderCode != command.RequestedOrderCode)) return false;
        try
        {
            return JsonSerializer.Serialize(DiscountIntents(draft)) == JsonSerializer.Serialize(command.Discounts) &&
                CouponIntent(draft) == command.CouponId && LoyaltyPointsIntent(draft) == command.LoyaltyPoints;
        }
        catch (NotSupportedException) { return false; }
    }
    /// <summary>
    /// Bounded service-mode token, sent only when it differs from the legacy inference (table ⇒ dine-in,
    /// no table ⇒ takeaway). Unassigned dine-in ("Tại chỗ") is the only such state, so legacy-equivalent intents keep
    /// their pre-upgrade JSON and stored receipts keep replaying.
    /// </summary>
    internal static string? ServiceModeToken(Cart draft) =>
        draft.SalesChannel == SalesChannel.DineIn && draft.DiningTable is null ? LanServiceModeTokens.DineIn : null;

    private static void RequireSupported(Cart draft)
    {
        // Applied prices/service charges are provisional and recomputed by the Server; customer, coupon, promotion and
        // loyalty carry only identifiers/points. Combo, override and kitchen writes still need dedicated safe intents.
        if ((draft.Reservation is not null && (draft.DiningTable is null ||
                draft.Reservation.TableId != draft.DiningTable.TableId ||
                !Guid.TryParse(draft.Reservation.Id, out var bookingId) || bookingId == Guid.Empty)) ||
            draft.Lines.Any(line => line.IsCombo || line.OverrideUnitPrice is not null ||
                line.PriceOverride is not null || line.InventoryOverride is not null || line.PreparationStatus != PreparationLineStatus.New))
            // TODO(lan-parity): Client-side gap, tracked in docs/testing/LAN-SHARED-UI-PARITY.md
            throw new NotSupportedException("Luồng combo, override và bếp chưa hỗ trợ trên LAN. Không lưu sai dữ liệu.");
        _ = DiscountIntents(draft);
        _ = CouponIntent(draft);
        _ = LoyaltyPointsIntent(draft);
    }
}
