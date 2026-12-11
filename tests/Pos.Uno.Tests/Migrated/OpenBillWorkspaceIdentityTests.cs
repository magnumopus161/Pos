using Pos.Core;

namespace Pos.Uno.Tests.Migrated;

/// <summary>
/// A save that began for one actor may finish after that actor logged out. The finished bill belongs to the
/// actor who started it, but it must never be attached to the cart the next actor is working with.
/// </summary>
public sealed class OpenBillWorkspaceIdentityTests
{
    [Fact]
    public async Task Save_finishing_after_logout_and_a_new_actor_never_attaches_the_old_bill_to_the_new_cart()
    {
        var h = Harness.Create();
        h.Cart.Add(new Product("tea", "Trà", 35_000m, "Nước"));
        h.Bills.SaveGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = h.Bills.SaveGate;
        var saving = h.Workspace.SaveCurrentAsync();
        Assert.True(await h.Bills.SaveStarted.Task.WaitAsync(TimeSpan.FromSeconds(5)));

        // Logout.razor order: clear the cart, then the session; a different actor signs in and starts a new bill.
        h.Cart.Clear();
        h.Auth.Logout();
        h.CurrentUserId = "bob";
        h.Cart.Add(new Product("coffee", "Cà phê", 40_000m, "Nước"));
        h.Cart.AssignOrderCode("ORD-BOB");
        gate.SetResult(new OpenBill("ORD-ALICE", "ORD-ALICE", "{}", 1));
        await saving;

        Assert.Null(h.Cart.OpenBillId);
        Assert.Equal(0, h.Cart.OpenBillRevision);
        Assert.False(h.Cart.IsPaymentLocked);
        Assert.Equal("Cà phê", Assert.Single(h.Cart.Lines).Product.Name);
        Assert.Equal("ORD-BOB", h.Cart.OrderCode);
    }

    [Fact]
    public async Task Save_that_finishes_for_the_unchanged_cart_still_tracks_the_bill()
    {
        var h = Harness.Create();
        h.Cart.Add(new Product("tea", "Trà", 35_000m, "Nước"));
        h.Bills.SaveGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = h.Bills.SaveGate;
        var saving = h.Workspace.SaveCurrentAsync();
        Assert.True(await h.Bills.SaveStarted.Task.WaitAsync(TimeSpan.FromSeconds(5)));

        gate.SetResult(new OpenBill("ORD-ALICE", "ORD-ALICE", "{}", 1));
        var saved = await saving;

        Assert.Equal("ORD-ALICE", saved?.Id);
        Assert.Equal("ORD-ALICE", h.Cart.OpenBillId);
        Assert.Equal(1, h.Cart.OpenBillRevision);
    }

    private sealed class Harness
    {
        public required Cart Cart { get; init; }
        public required Bills Bills { get; init; }
        public required OpenBillWorkspace Workspace { get; init; }
        public required AuthSession Auth { get; init; }
        public string CurrentUserId { get; set; } = "alice";

        public static Harness Create()
        {
            var cart = new Cart();
            var bills = new Bills();
            var auth = new AuthSession(new NoUsers(), new NoShifts(), new NoHasher());
            return new Harness { Cart = cart, Bills = bills, Auth = auth, Workspace = new OpenBillWorkspace(cart, bills, new Orders()) };
        }
    }

    private sealed class Bills : IOpenBillStore
    {
        public TaskCompletionSource<OpenBill>? SaveGate { get; set; }
        public TaskCompletionSource<bool> SaveStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<OpenBill?> FindAsync(string id) => Task.FromResult<OpenBill?>(null);
        public Task<IReadOnlyList<OpenBill>> ActiveAsync() => Task.FromResult<IReadOnlyList<OpenBill>>([]);
        public Task<OpenBill> SaveAsync(OpenBill bill, string actorId, string? workSessionId = null)
        {
            SaveStarted.TrySetResult(true);
            return SaveGate is { } gate ? gate.Task : Task.FromResult(bill);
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
        public Task<string> NextCodeAsync() => Task.FromResult("ORD-ALICE" + (_next++ == 0 ? "" : "-" + _next));
        public Task SaveAsync(Order order) => Task.CompletedTask;
        public Task<IReadOnlyList<Order>> ByDateAsync(DateOnly date) => Task.FromResult<IReadOnlyList<Order>>([]);
        public Task<int> CountByDateAsync(DateOnly date) => Task.FromResult(0);
    }

    private sealed class NoUsers : IUserStore
    {
        public Task<int> CountAsync() => Task.FromResult(0);
        public Task<IReadOnlyList<UserAccount>> AllAsync() => Task.FromResult<IReadOnlyList<UserAccount>>([]);
        public Task<UserAccount?> FindByUsernameAsync(string normalizedUsername) => Task.FromResult<UserAccount?>(null);
        public Task<bool> TryCreateFirstAsync(UserAccount user) => Task.FromResult(false);
        public Task SaveAsync(UserAccount user) => Task.CompletedTask;
    }

    private sealed class NoShifts : IWorkSessionStore { public Task SaveAsync(WorkSession session) => Task.CompletedTask; }

    private sealed class NoHasher : IPasswordHasher
    {
        public string Hash(string password) => password;
        public bool Verify(string password, string encodedHash) => true;
        public bool NeedsRehash(string encodedHash) => false;
    }
}