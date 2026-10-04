namespace Pos.Core;

public sealed class OpenBillWorkspace(Cart cart, IOpenBillStore bills, IOrderStore orders) : ISalesBillWorkspace
{
    // /bills reloads by saving this singleton cart and is not cancelled when the cashier navigates away; Checkout
    // and other callers save the same cart. Overlapping revision-0 writes would reject one with a stale-bill conflict,
    // so every save of the shared cart is serialized and re-reads the bill the previous caller committed.
    private readonly SemaphoreSlim _saveGate = new(1, 1);

    public async Task<OpenBill?> SaveCurrentAsync()
    {
        await _saveGate.WaitAsync();
        try { return await SaveCurrentCoreAsync(); }
        finally { _saveGate.Release(); }
    }

    private async Task<OpenBill?> SaveCurrentCoreAsync()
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
        var captured = OpenBill.Capture(cart.OpenBillId ?? cart.OrderCode!, cart, cart.OpenBillRevision);
        // Any mutation while the write is in flight (a logout clears the cart, the next actor fills it) means
        // the cart no longer is the one that was saved. The bill stays committed for the actor who started
        // it, but it must not be tracked by whatever the cart has become.
        var cartChanged = false;
        void OnCartChanged() => cartChanged = true;
        cart.Changed += OnCartChanged;
        OpenBill saved;
        try { saved = await bills.SaveAsync(captured, "session"); }
        finally { cart.Changed -= OnCartChanged; }
        if (!cartChanged) cart.TrackBill(saved);
        return saved;
    }
}
