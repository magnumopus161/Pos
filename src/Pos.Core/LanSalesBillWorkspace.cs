using System.Text.Json;

namespace Pos.Core;

/// <summary>Remote implementation of the common bill-save boundary. Only the bounded new-draft
/// tranche is implemented: other workflows remain explicit failures, never local bill authority.</summary>
public sealed class LanSalesBillWorkspace(Cart cart, ILanBusinessClient client,
    ILanDraftBillIntentStore intents, LanDraftBillWorkflow workflow, IPosSession session) : ISalesBillWorkspace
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
                if (cart.IsEmpty) return null;
                if (cart.OpenBillId is not null)
                {
                    var snapshot = await client.SalesBillSnapshotAsync(cart.OpenBillId).ConfigureAwait(false)
                        ?? throw new InvalidOperationException("Không thể tải bill hiện tại từ máy chủ.");
                    var tracked = snapshot.RestoreBill();
                    RequireUnchanged(actor.Id, shift.Id, originalKey);
                    if (tracked.Revision != cart.OpenBillRevision || tracked.RestoreCart().PaymentSnapshotKey() != originalKey)
                        throw new InvalidOperationException("Bill/giỏ đã thay đổi. Hợp đồng lưu sửa toàn giỏ chưa hoàn tất; không ghi đè.");
                    cart.TrackBill(tracked);
                    return tracked;
                }
                RequireSupported(cart);
                Guid? reservationId = null;
                string? tableRevision = null;
                if (cart.DiningTable is { } table)
                {
                    // A cart seated by the shared reservations page carries THE BOOKING and no LAN table reservation;
                    // the Server accepts that booking as the table's owner (it must be Seated on this very table with
                    // the same order code), so the booking id is what the draft command must carry.
                    if (cart.Reservation is { Id: { } bookingId } && Guid.TryParseExact(bookingId, "N", out var booking) &&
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
                    DiscountIntents(cart));
                result = await workflow.SaveAsync(command).ConfigureAwait(false);
            }
            if (result.State != LanDraftBillWorkflowState.Committed || result.Receipt is not { } receipt)
                throw new InvalidOperationException(result.Message ?? "Chưa rõ kết quả lưu bill. Giữ nguyên yêu cầu.");
            var authoritative = await client.SalesBillSnapshotAsync(receipt.BillId!).ConfigureAwait(false)
                ?? throw new InvalidOperationException("Bill đã có biên nhận nhưng chưa tải được dữ liệu. Giữ yêu cầu để phục hồi.");
            var saved = authoritative.RestoreBill();
            RequireUnchanged(actor.Id, shift.Id, originalKey);
            if (saved.Id != receipt.BillId || saved.OrderCode != receipt.OrderCode || saved.Revision != receipt.Revision ||
                authoritative.Total != receipt.Total || authoritative.VatRate != receipt.VatRate || !Matches(saved.RestoreCart(), command))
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
            line.SelectedOptions.Select(option => new LanBillOptionSelection(option.GroupId, option.ValueId)).ToArray(), line.Note)).ToArray();
    /// <summary>
    /// The cart's manual discounts as INTENT only. The Client displays a provisional amount while the operator works,
    /// but it never proves a price: the Server recomputes every one of them on save. A discount from a source the
    /// protocol cannot express yet (coupon, promotion, loyalty) is refused rather than silently dropped.
    /// </summary>
    private static IReadOnlyList<LanDraftDiscount>? DiscountIntents(Cart draft)
    {
        if (draft.Adjustments.Count == 0) return null;
        var intents = new List<LanDraftDiscount>(draft.Adjustments.Count);
        foreach (var adjustment in draft.Adjustments)
        {
            if (adjustment.Source != PriceAdjustmentSource.Manual)
                throw new NotSupportedException("Giảm giá từ coupon/khuyến mãi/chương trình chưa được gửi lên máy chủ. Không lưu sai dữ liệu.");
            intents.Add(new(adjustment.Kind switch
            {
                PriceAdjustmentKind.Percentage => LanDraftDiscountKind.ManualPercentage,
                PriceAdjustmentKind.FixedAmount => LanDraftDiscountKind.ManualFixed,
                _ => throw new NotSupportedException("Loại giảm giá này chưa được gửi lên máy chủ.")
            }, adjustment.RequestedValue, adjustment.Reason));
        }
        return intents;
    }

    private static bool Matches(Cart draft, LanSaveDraftBillCommand command)
    {
        try { RequireSupported(draft); }
        catch (NotSupportedException) { return false; }
        if (draft.DiningTable?.TableId != command.TableId) return false;
        if (JsonSerializer.Serialize(Lines(draft)) != JsonSerializer.Serialize(command.Lines)) return false;
        try { return JsonSerializer.Serialize(DiscountIntents(draft)) == JsonSerializer.Serialize(command.Discounts); }
        catch (NotSupportedException) { return false; }
    }
    private static void RequireSupported(Cart draft)
    {
        // A booking (the check-in that seated the table) IS supported: the Server carries it onto the bill. Manual
        // discounts are supported too, as intents the Server recomputes. A customer record is still refused, because
        // the draft protocol does not transport it yet, so a booking that also has a linked customer cannot be billed
        // from a Client until that widening lands.
        if (draft.CustomerSnapshot is not null ||
            draft.AppliedPrices.Count != 0 || draft.AppliedServiceCharges.Count != 0 || draft.Source != OrderSource.Counter ||
            draft.SalesChannel is not (SalesChannel.Takeaway or SalesChannel.DineIn) ||
            draft.Lines.Any(line => line.IsCombo || line.OverrideUnitPrice is not null || line.ScheduledUnitPrice is not null ||
                line.PriceOverride is not null || line.InventoryOverride is not null || line.PreparationStatus != PreparationLineStatus.New))
            throw new NotSupportedException("Hợp đồng lưu giỏ với combo/khách hàng/điều chỉnh/chính sách tương ứng chưa hoàn tất. Không lưu sai dữ liệu.");
        _ = DiscountIntents(draft); // refuses a source the protocol cannot express
    }
}
