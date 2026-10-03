namespace Pos.Core;

public sealed class OpenBillWorkspace(Cart cart, IOpenBillStore bills, IOrderStore orders) : ISalesBillWorkspace
{
    public async Task<OpenBill?> SaveCurrentAsync()
    {
        if (cart.IsEmpty) return null;
        var trackedId = cart.OpenBillId ?? cart.OrderCode;
        var tracked = trackedId is null ? null : await bills.FindAsync(trackedId);
        if (cart.OrderCode is not null && await orders.FindPaymentSessionAsync(cart.OrderCode) is not null)
        {
            if (tracked is null) throw new InvalidOperationException("Phiên thanh toán không còn bill nguồn để đối soát.");
            cart.TrackBill(tracked);
            return tracked;
        }
        if (tracked is not null && cart.OpenBillId is null) cart.TrackBill(tracked);
        if (cart.OpenBillId is not null)
        {
            var existing = tracked ?? throw new InvalidOperationException("Không tìm thấy bill hiện tại.");
            if (existing.State == OpenBillState.PaymentInProgress)
            {
                // Checkout owns the only route that can create this lock. Do not attempt a draft write while it exists.
                cart.TrackBill(existing);
                return existing;
            }
            if (cart.IsPaymentLocked)
                throw new InvalidOperationException("Trạng thái bill thanh toán đã thay đổi. Hãy tải lại.");
            if (existing.RestoreCart().PaymentSnapshotKey() == cart.PaymentSnapshotKey())
            {
                cart.TrackBill(existing);
                return existing;
            }
            if (existing.Revision != cart.OpenBillRevision) throw new InvalidOperationException("Bill đã thay đổi. Mở lại bill trước khi tiếp tục.");
            BillOperations.RequireOpen(existing);
        }
        if (string.IsNullOrWhiteSpace(cart.OrderCode)) cart.AssignOrderCode(await orders.NextCodeAsync());
        var saved = await bills.SaveAsync(OpenBill.Capture(cart.OpenBillId ?? cart.OrderCode!, cart, cart.OpenBillRevision), "session");
        cart.TrackBill(saved);
        return saved;
    }
}
