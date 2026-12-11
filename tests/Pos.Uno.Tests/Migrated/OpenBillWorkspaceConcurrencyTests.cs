using Pos.Core;

namespace Pos.Uno.Tests.Migrated;

/// <summary>
/// /bills reloads by saving the singleton cart and is not cancelled when the cashier switches back to Sales;
/// Checkout then saves the same cart. Two overlapping saves of a revision-0 draft must not race each other.
/// </summary>
public sealed class OpenBillWorkspaceConcurrencyTests
{
    [Fact]
    public async Task Overlapping_saves_of_one_cart_are_serialized_and_write_the_draft_once()
    {
        var cart = new Cart();
        cart.Add(new Product("tea", "Trà", 35_000m, "Nước"));
        var bills = new Bills();
        var workspace = new OpenBillWorkspace(cart, bills, new Orders());

        var first = workspace.SaveCurrentAsync();
        Assert.True(await bills.FirstSaveStarted.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        var second = workspace.SaveCurrentAsync();
        await Task.Delay(150); // Give an unserialized implementation time to reach its own write.

        Assert.Equal(1, bills.SaveCalls);
        bills.ReleaseFirstSave();
        var results = await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(1, bills.SaveCalls);
        Assert.All(results, bill => Assert.Equal(1, bill?.Revision));
        Assert.Equal(1, cart.OpenBillRevision);
        Assert.NotNull(cart.OpenBillId);
    }

    [Fact]
    public async Task A_failed_save_releases_the_gate_for_the_next_caller()
    {
        var cart = new Cart();
        cart.Add(new Product("tea", "Trà", 35_000m, "Nước"));
        var bills = new Bills { FailNext = true };
        var workspace = new OpenBillWorkspace(cart, bills, new Orders());

        await Assert.ThrowsAsync<InvalidOperationException>(workspace.SaveCurrentAsync);
        var saved = await workspace.SaveCurrentAsync().WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(1, saved?.Revision);
        Assert.Equal(2, bills.SaveCalls);
    }

    private sealed class Bills : IOpenBillStore
    {
        private readonly Dictionary<string, OpenBill> _stored = [];
        private readonly TaskCompletionSource _releaseFirst = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _saveCalls;
        public bool FailNext { get; set; }
        public int SaveCalls => Volatile.Read(ref _saveCalls);
        public TaskCompletionSource<bool> FirstSaveStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void ReleaseFirstSave() => _releaseFirst.TrySetResult();
        public Task<OpenBill?> FindAsync(string id) { lock (_stored) return Task.FromResult(_stored.GetValueOrDefault(id)); }
        public Task<IReadOnlyList<OpenBill>> ActiveAsync() => Task.FromResult<IReadOnlyList<OpenBill>>([]);
        public async Task<OpenBill> SaveAsync(OpenBill bill, string actorId, string? workSessionId = null)
        {
            var call = Interlocked.Increment(ref _saveCalls);
            if (FailNext) { FailNext = false; throw new InvalidOperationException("Disk unavailable."); }
            if (call == 1 && !FirstSaveStarted.Task.IsCompleted)
            {
                FirstSaveStarted.TrySetResult(true);
                await _releaseFirst.Task;
            }
            lock (_stored)
            {
                var existingRevision = _stored.TryGetValue(bill.Id, out var existing) ? existing.Revision : 0;
                // Mirrors the SQLite optimistic-concurrency rule: a stale writer is rejected.
                if (existingRevision != bill.Revision) throw new InvalidOperationException("Bill đã thay đổi hoặc bị khóa thanh toán. Hãy tải lại.");
                var saved = bill with { Revision = bill.Revision + 1 };
                _stored[bill.Id] = saved;
                return saved;
            }
        }
        public Task<OpenBill> TransitionAsync(string id, int expectedRevision, OpenBillState state, string actorId, string? workSessionId = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<OpenBillAudit>> AuditAsync(string id) => Task.FromResult<IReadOnlyList<OpenBillAudit>>([]);
        public Task<OpenBill> MergeAsync(BillRevision target, IReadOnlyList<BillRevision> sources, string actorId, string? workSessionId = null) => throw new NotSupportedException();
        public Task<BillSplitResult> SplitAsync(BillRevision source, IReadOnlyDictionary<int, int> quantities, string actorId, string? workSessionId = null) => throw new NotSupportedException();
        public Task<OpenBill> TransferAsync(BillRevision source, string targetTableId, string actorId, string? workSessionId = null) => throw new NotSupportedException();
        public Task<OpenBill> ReleasePaymentAsync(BillRevision bill, string actorId, string? workSessionId = null) => throw new NotSupportedException();
    }

    private sealed class Orders : IOrderStore
    {
        private int _next;
        public Task<string> NextCodeAsync() => Task.FromResult("ORD-" + Interlocked.Increment(ref _next));
        public Task SaveAsync(Order order) => Task.CompletedTask;
        public Task<IReadOnlyList<Order>> ByDateAsync(DateOnly date) => Task.FromResult<IReadOnlyList<Order>>([]);
        public Task<int> CountByDateAsync(DateOnly date) => Task.FromResult(0);
    }
}