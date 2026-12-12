using System.Text.Json;

namespace Pos.Core;

public sealed partial class LanSalesBillWorkspace
{
    private static string Json<T>(T value) => JsonSerializer.Serialize(value);

    private async Task<OpenBill> SaveTrackedAsync(string actor, string shift, string originalKey)
    {
        var loaded = editIntents is null ? new LanBillEditIntentLoadResult(LanBillEditIntentLoadStatus.None)
            : await editIntents.LoadPendingBillEditAsync().ConfigureAwait(false);
        RequireUnchanged(actor, shift, originalKey);
        if (loaded.Status is not (LanBillEditIntentLoadStatus.None or LanBillEditIntentLoadStatus.Restored))
            throw new InvalidOperationException(loaded.RecoveryMessage ?? "Yêu cầu sửa bill bị chặn; giữ nguyên để đối soát.");
        var snapshot = await client.SalesBillSnapshotAsync(cart.OpenBillId!).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Không thể tải bill hiện tại từ máy chủ.");
        var tracked = snapshot.RestoreBill();
        RequireUnchanged(actor, shift, originalKey);
        if (loaded.Intent is null && tracked.Revision == cart.OpenBillRevision &&
            tracked.RestoreCart().PaymentSnapshotKey() == originalKey)
        {
            cart.TrackBill(tracked);
            return tracked;
        }
        RequireSupported(cart);
        if (cart.IsEmpty || cart.Adjustments.Count != 0 || cart.Reservation is not null || editIntents is null)
            // TODO(lan-parity): Client-side gap, tracked in docs/testing/LAN-SHARED-UI-PARITY.md
            throw new NotSupportedException("Chưa hỗ trợ lưu sửa bill rỗng/giảm giá/đặt bàn này. Không bỏ dữ liệu.");
        LanBillEditIntent intent;
        LanBillEditResult? receipt;
        if (loaded.Intent is { } pending)
        {
            if (pending.BillId != cart.OpenBillId)
                throw new InvalidOperationException("Yêu cầu sửa đang chờ thuộc bill khác. Không ghi đè.");
            intent = pending;
            // Recovery never POSTs. Verify the whole desired cart against the authoritative result below.
            receipt = await InvokeEditAsync(intent, lookup: true).ConfigureAwait(false);
        }
        else
        {
            if (tracked.Revision != cart.OpenBillRevision || tracked.State != OpenBillState.Open)
                throw new InvalidOperationException("Bill đã thay đổi hoặc đang thanh toán. Tải lại trước khi sửa.");
            intent = CreateEdit(tracked);
            await editIntents.SavePendingBillEditAsync(intent).ConfigureAwait(false);
            RequireUnchanged(actor, shift, originalKey);
            await RequireExactEditAsync(intent).ConfigureAwait(false);
            receipt = await InvokeEditAsync(intent, lookup: true).ConfigureAwait(false);
            RequireUnchanged(actor, shift, originalKey);
            await RequireExactEditAsync(intent).ConfigureAwait(false);
            receipt ??= await InvokeEditAsync(intent, lookup: false).ConfigureAwait(false);
        }
        RequireUnchanged(actor, shift, originalKey);
        await RequireExactEditAsync(intent).ConfigureAwait(false);
        if (receipt is not { Outcome: LanBillEditOutcome.Applied or LanBillEditOutcome.Replayed, Revision: > 0 })
            throw new InvalidOperationException("Chưa xác nhận được yêu cầu sửa bill. Giữ nguyên để đối soát; không tạo yêu cầu mới.");
        var authoritative = await client.SalesBillSnapshotAsync(intent.BillId!).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Chưa tải được bill đã sửa. Giữ nguyên yêu cầu.");
        var saved = authoritative.RestoreBill();
        RequireUnchanged(actor, shift, originalKey);
        await RequireExactEditAsync(intent).ConfigureAwait(false);
        var restored = saved.RestoreCart();
        if (saved.Id != cart.OpenBillId || saved.Revision != receipt.Revision || saved.State != OpenBillState.Open ||
            restored.OrderCode != cart.OrderCode || !SameContext(cart, restored) || Json(Lines(cart)) != Json(Lines(restored)))
            throw new InvalidOperationException("Bill đã sửa không khớp giỏ hiện tại. Giữ yêu cầu để đối soát.");
        cart.LoadBill(saved);
        RequireUnchanged(actor, shift, restored.PaymentSnapshotKey());
        await RequireExactEditAsync(intent).ConfigureAwait(false);
        RequireUnchanged(actor, shift, restored.PaymentSnapshotKey());
        await editIntents.ClearPendingBillEditAsync(intent.CommandId).ConfigureAwait(false);
        if ((await editIntents.LoadPendingBillEditAsync().ConfigureAwait(false)).Status != LanBillEditIntentLoadStatus.None)
            throw new InvalidOperationException("Đã tải bill nhưng chưa xác nhận được phục hồi. Không tạo yêu cầu mới.");
        return saved;
    }

    private async Task RequireExactEditAsync(LanBillEditIntent intent)
    {
        var loaded = await editIntents!.LoadPendingBillEditAsync().ConfigureAwait(false);
        if (loaded.Status != LanBillEditIntentLoadStatus.Restored || Json(loaded.Intent) != Json(intent))
            throw new InvalidOperationException("Yêu cầu sửa đã thay đổi. Không gửi hoặc xóa yêu cầu khác.");
    }

    private static bool SameContext(Cart left, Cart right) =>
        left.DiningTable == right.DiningTable && left.Reservation == right.Reservation &&
        left.CustomerSnapshot == right.CustomerSnapshot && left.Source == right.Source &&
        left.SalesChannel == right.SalesChannel && left.BranchId == right.BranchId &&
        Json(DiscountIntents(left)) == Json(DiscountIntents(right));

    /// <summary>Names the context fields that differ, without their values: an operator/support reading this needs to
    /// know WHICH part of the bill is unsupported, and a bare "context" message made a real defect undiagnosable.</summary>
    private static string ContextDiff(Cart left, Cart right)
    {
        var fields = new List<string>(6);
        if (left.DiningTable != right.DiningTable) fields.Add("bàn");
        if (left.Reservation != right.Reservation) fields.Add("đặt bàn");
        if (left.CustomerSnapshot != right.CustomerSnapshot) fields.Add("khách hàng");
        if (left.Source != right.Source) fields.Add("nguồn đơn");
        if (left.SalesChannel != right.SalesChannel) fields.Add("kênh bán");
        if (left.BranchId != right.BranchId) fields.Add("chi nhánh");
        if (Json(DiscountIntents(left)) != Json(DiscountIntents(right))) fields.Add("giảm giá");
        return fields.Count == 0 ? "" : " Khác: " + string.Join(", ", fields) + ".";
    }

    private LanBillEditIntent CreateEdit(OpenBill bill)
    {
        var baseline = bill.RestoreCart();
        RequireSupported(baseline);
        if (!SameContext(cart, baseline) || baseline.Adjustments.Count != 0)
            // TODO(lan-parity): Client-side gap, tracked in docs/testing/LAN-SHARED-UI-PARITY.md
            throw new NotSupportedException("Chưa hỗ trợ sửa ngữ cảnh/giảm giá của bill. Không bỏ dữ liệu." + ContextDiff(cart, baseline));
        var before = Lines(baseline);
        var after = Lines(cart);
        var id = Guid.NewGuid();
        // One bounded command per save, not a partially applied sequence of edits.
        if (before.Count == after.Count)
        {
            var changed = Enumerable.Range(0, before.Count).Where(i => Json(before[i]) != Json(after[i])).ToArray();
            if (changed.Length == 1)
            {
                var i = changed[0]; var old = before[i]; var next = after[i];
                var fingerprint = LanBillLine.Fingerprint(baseline.Lines[i]);
                if (old.ProductId == next.ProductId && old.Quantity == next.Quantity && Json(old.Selections) == Json(next.Selections))
                    return LanBillEditIntent.ForLineNote(new(id, bill.Id, bill.Revision, i, fingerprint, next.Note));
                if (old.ProductId == next.ProductId && old.Quantity == next.Quantity && old.Note == next.Note)
                    return LanBillEditIntent.ForLineOptions(new(id, bill.Id, bill.Revision, i, fingerprint,
                        next.Selections.Select(selection => new LanBillOptionSelection(selection.GroupId, selection.ValueId)).ToArray()));
                if (old.ProductId == next.ProductId && old.Note == next.Note && Json(old.Selections) == Json(next.Selections) &&
                    before.Count(line => line.ProductId == old.ProductId) == 1 &&
                    LanBillLine.FromCart(baseline)[i].CanChangeQuantity)
                    return LanBillEditIntent.ForQuantity(new(id, bill.Id, bill.Revision, old.ProductId, next.Quantity - old.Quantity));
            }
        }
        if (after.Count == before.Count + 1 && Json(before) == Json(after.Take(before.Count).ToArray()))
        {
            var line = after[^1];
            return LanBillEditIntent.ForLineAddition(new(id, bill.Id, bill.Revision, line.ProductId, line.Quantity, line.Note,
                line.Selections.Select(selection => new LanBillOptionSelection(selection.GroupId, selection.ValueId)).ToArray()));
        }
        if (before.Count == after.Count + 1)
        {
            for (var i = 0; i < before.Count; i++)
                if (Json(before.Where((_, index) => index != i).ToArray()) == Json(after))
                    return LanBillEditIntent.ForLineRemoval(new(id, bill.Id, bill.Revision, i, LanBillLine.Fingerprint(baseline.Lines[i])));
        }
        // TODO(lan-parity): Client-side gap, tracked in docs/testing/LAN-SHARED-UI-PARITY.md
        throw new NotSupportedException("Chỉ hỗ trợ một thay đổi dòng mỗi lần lưu. Tải lại bill trước khi sửa; không ghi đè toàn giỏ.");
    }

    private Task<LanBillEditResult?> InvokeEditAsync(LanBillEditIntent intent, bool lookup) => intent.Kind switch
    {
        LanBillEditIntentKind.Quantity when intent.Quantity is { } c => lookup ? client.FindCommittedBillQuantityAsync(c) : client.ChangeBillQuantityAsync(c),
        LanBillEditIntentKind.LineNote when intent.LineNote is { } c => lookup ? client.FindCommittedBillLineNoteAsync(c) : client.ChangeBillLineNoteAsync(c),
        LanBillEditIntentKind.LineOptions when intent.LineOptions is { } c => lookup ? client.FindCommittedBillLineOptionsAsync(c) : client.ChangeBillLineOptionsAsync(c),
        LanBillEditIntentKind.LineAddition when intent.LineAddition is { } c => lookup ? client.FindCommittedBillLineAdditionAsync(c) : client.AddBillLineAsync(c),
        LanBillEditIntentKind.LineRemoval when intent.LineRemoval is { } c => lookup ? client.FindCommittedBillLineRemovalAsync(c) : client.RemoveBillLineAsync(c),
        // TODO(lan-parity): Client-side gap, tracked in docs/testing/LAN-SHARED-UI-PARITY.md
        _ => throw new NotSupportedException("Yêu cầu sửa này cần quy trình đối soát riêng. Không bỏ yêu cầu.")
    };
}
