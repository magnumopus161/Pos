namespace Pos.Core;

public sealed class AuthorizedOpenBillStore(IOpenBillStore inner, AuthSession auth) : IOpenBillStore
{
    private string Actor()
    {
        if (!auth.HasPermission(PosPermission.SalesAccess) || auth.User is null) throw new UnauthorizedAccessException();
        return auth.User.Id;
    }
    public Task<OpenBill?> FindAsync(string id) { Actor(); return inner.FindAsync(id); }
    public Task<IReadOnlyList<OpenBill>> ActiveAsync() { Actor(); return inner.ActiveAsync(); }
    public Task<IReadOnlyList<OpenBillAudit>> AuditAsync(string id) { Actor(); return inner.AuditAsync(id); }
    public Task<OpenBill> SaveAsync(OpenBill bill, string actorId, string? workSessionId = null) => inner.SaveAsync(bill, Actor(), auth.WorkSession?.Id);
    public Task<OpenBill> TransitionAsync(string id, int expectedRevision, OpenBillState state, string actorId, string? workSessionId = null)
    {
        Actor();
        // Paid/payment-unlock/merge states are controlled by their transactional workflows, never generic UI transitions.
        if (state != OpenBillState.Voided) throw new UnauthorizedAccessException();
        return inner.TransitionAsync(id, expectedRevision, state, Actor(), auth.WorkSession?.Id);
    }
    public Task<OpenBill> MergeAsync(BillRevision target, IReadOnlyList<BillRevision> sources, string actorId, string? workSessionId = null) =>
        inner.MergeAsync(target, sources, Actor(), auth.WorkSession?.Id);
    public Task<BillSplitResult> SplitAsync(BillRevision source, IReadOnlyDictionary<int, int> quantities, string actorId, string? workSessionId = null) =>
        inner.SplitAsync(source, quantities, Actor(), auth.WorkSession?.Id);
    public Task<OpenBill> TransferAsync(BillRevision source, string targetTableId, string actorId, string? workSessionId = null) =>
        inner.TransferAsync(source, targetTableId, Actor(), auth.WorkSession?.Id);
    public Task<OpenBill> ReleasePaymentAsync(BillRevision bill, string actorId, string? workSessionId = null) =>
        inner.ReleasePaymentAsync(bill, Actor(), auth.WorkSession?.Id);
}
