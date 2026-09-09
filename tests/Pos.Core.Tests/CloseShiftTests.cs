using Pos.Core;

namespace Pos.Core.Tests;

public sealed class CloseShiftTests
{
    [Fact]
    public async Task Draft_calculates_revenue_by_current_work_session_and_payment_method()
    {
        var ctx = await TestContext.CreateAsync();
        ctx.Orders.Add(PaidOrder("ORD-CASH", ctx.Session, PaymentMethod.Cash, 120_000m, tendered: 200_000m, change: 80_000m));
        ctx.Orders.Add(PaidOrder("ORD-QR", ctx.Session, PaymentMethod.QrTransfer, 80_000m, reference: "QR123"));
        ctx.Orders.Add(PaidOrder("ORD-OTHER", ctx.Session with { Id = "other-session" }, PaymentMethod.Cash, 999_000m));
        ctx.Orders.Add(PaidOrder("ORD-CANCEL", ctx.Session, PaymentMethod.Cash, 50_000m) with { Status = OrderStatus.Cancelled });

        var draft = await ctx.Service.DraftCurrentAsync();

        Assert.Equal(2, draft.PaidOrderCount);
        Assert.Equal(200_000m, draft.NetRevenue);
        Assert.Equal(120_000m, draft.PaymentTotals.Cash);
        Assert.Equal(80_000m, draft.PaymentTotals.QrTransfer);
        Assert.Equal(620_000, draft.SystemCash);
        Assert.Equal(1, draft.CancelledOrderCount);
        Assert.DoesNotContain(draft.Lines, line => line.OrderCode == "ORD-OTHER");
    }

    [Fact]
    public async Task Close_requires_note_when_actual_cash_differs()
    {
        var ctx = await TestContext.CreateAsync();
        ctx.Orders.Add(PaidOrder("ORD-CASH", ctx.Session, PaymentMethod.Cash, 100_000m));
        var draft = await ctx.Service.DraftCurrentAsync();

        var result = await ctx.Service.CloseCurrentAsync(draft.SystemCash - 1_000, "", draft.CalculatedAt);

        Assert.False(result.Success);
        Assert.Contains("ghi chú", result.Error);
        Assert.Null(ctx.Store.SavedReport);
        Assert.NotNull(ctx.Auth.WorkSession);
    }

    [Fact]
    public async Task Close_saves_immutable_report_and_clears_current_shift()
    {
        var ctx = await TestContext.CreateAsync();
        ctx.Orders.Add(PaidOrder("ORD-CASH", ctx.Session, PaymentMethod.Cash, 100_000m));
        var draft = await ctx.Service.DraftCurrentAsync();

        var result = await ctx.Service.CloseCurrentAsync(draft.SystemCash, "", draft.CalculatedAt);

        Assert.True(result.Success);
        Assert.NotNull(result.Report);
        Assert.Equal(600_000, result.Report!.SystemCash);
        Assert.Equal(ctx.Session.ShiftTemplateId, result.Report.ShiftTemplateId);
        Assert.Equal(ctx.Session.ShiftDisplayName, result.Report.ShiftDisplayName);
        Assert.Equal(ctx.Session.ShiftStartsAt, result.Report.ShiftStartsAt);
        Assert.Equal(WorkSessionStatus.Closed, ctx.Store.SavedSession!.Status);
        Assert.Null(ctx.Auth.WorkSession);
    }

    [Fact]
    public async Task Store_close_is_idempotent_for_same_work_session()
    {
        var ctx = await TestContext.CreateAsync();
        var draft = await ctx.Service.DraftCurrentAsync();

        var first = await ctx.Service.CloseCurrentAsync(draft.SystemCash, "", draft.CalculatedAt);
        var duplicate = await ctx.Store.SaveClosedAsync(first.Report! with { Id = "duplicate" });

        Assert.True(first.Success);
        Assert.Equal(first.Report!.Id, duplicate.Id);
        Assert.Equal(1, ctx.Store.SaveCount);
    }

    [Fact]
    public void Payment_session_rejects_closed_work_session()
    {
        var session = new WorkSession("shift", "cashier", "Cashier", UserRole.Cashier, new DateOnly(2026, 9, 5), WorkShift.Morning, 0, DateTimeOffset.Now)
            with { Status = WorkSessionStatus.Closed };
        var cashier = new UserAccount("cashier", "cashier", "CASHIER", "Cashier", UserRole.Cashier, "hash", AccessPolicy.CashierDefaults, true, DateTimeOffset.Now, DateTimeOffset.Now);
        var payment = PaymentSession.Create("ORD-CLOSED", 10_000m, cashier, session).AddSucceededCash(10_000m, 10_000m, DateTimeOffset.Now);

        var ex = Assert.Throws<InvalidOperationException>(() => payment.EnsurePayableBy(cashier, session));
        Assert.Contains("Ca đã kết", ex.Message);
    }

    private static Order PaidOrder(string code, WorkSession session, PaymentMethod method, decimal amount, decimal tendered = 0m, decimal change = 0m, string reference = "") =>
        new(code, new DateTimeOffset(session.BusinessDate, new TimeOnly(9, 0), TimeSpan.FromHours(7)),
            [new OrderItem("Cà phê", amount, 1)], amount, 0m, 0m, amount, method, tendered, change,
            OrderStatus.Paid, CashierId: session.UserId, CashierName: session.DisplayName, WorkSessionId: session.Id,
            Payments: [new PaymentLine("pay-" + code, method, amount, tendered, change, PaymentLineStatus.Succeeded, PaymentConfirmationSource.Manual, DateTimeOffset.Now, session.UserId, Reference: reference)]);

    private sealed class TestContext
    {
        public required AuthSession Auth { get; init; }
        public required WorkSession Session { get; init; }
        public required MemoryOrderStore Orders { get; init; }
        public required MemoryCloseShiftStore Store { get; init; }
        public required CloseShiftService Service { get; init; }

        public static async Task<TestContext> CreateAsync()
        {
            var users = new MemoryUserStore();
            var sessions = new MemoryCloseShiftStore();
            var auth = new AuthSession(users, sessions, new PlainHasher());
            await auth.SetupAdministratorAsync("Admin User", "adminuser", "StrongPass!1");
            await auth.LoginAsync("adminuser", "StrongPass!1");
            await auth.OpenShiftAsync(WorkShift.Morning, 500_000);
            var orders = new MemoryOrderStore();
            return new TestContext
            {
                Auth = auth,
                Session = auth.WorkSession!,
                Orders = orders,
                Store = sessions,
                Service = new CloseShiftService(orders, sessions, sessions, auth)
            };
        }
    }

    private sealed class MemoryOrderStore : IOrderStore
    {
        private readonly List<Order> _orders = [];
        public void Add(Order order) => _orders.Add(order);
        public Task<string> NextCodeAsync() => Task.FromResult("ORD-001");
        public Task SaveAsync(Order order) { _orders.Add(order); return Task.CompletedTask; }
        public Task<IReadOnlyList<Order>> ByDateAsync(DateOnly date) => Task.FromResult<IReadOnlyList<Order>>(_orders.Where(order => DateOnly.FromDateTime(order.PlacedAt.LocalDateTime) == date).ToList());
        public Task<int> CountByDateAsync(DateOnly date) => Task.FromResult(_orders.Count);
    }

    private sealed class MemoryCloseShiftStore : IWorkSessionStore, ICloseShiftStore
    {
        public WorkSession? SavedSession { get; private set; }
        public CloseShiftReport? SavedReport { get; private set; }
        public int SaveCount { get; private set; }
        public Task SaveAsync(WorkSession session) { SavedSession = session; return Task.CompletedTask; }
        public Task<WorkSession?> FindAsync(string id) => Task.FromResult(SavedSession?.Id == id ? SavedSession : null);
        public Task MarkClosedAsync(string id, DateTimeOffset closedAt, string closedByUserId, CancellationToken cancellationToken = default)
        {
            if (SavedSession?.Id == id) SavedSession = SavedSession with { Status = WorkSessionStatus.Closed, ClosedAt = closedAt, ClosedByUserId = closedByUserId };
            return Task.CompletedTask;
        }
        public Task<CloseShiftReport?> FindBySessionAsync(string workSessionId, CancellationToken cancellationToken = default) => Task.FromResult(SavedReport?.WorkSessionId == workSessionId ? SavedReport : null);
        public Task<IReadOnlyList<CloseShiftReport>> ByBusinessDateAsync(DateOnly businessDate, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<CloseShiftReport>>(SavedReport is null || SavedReport.BusinessDate != businessDate ? [] : [SavedReport]);
        public Task<CloseShiftReport> SaveClosedAsync(CloseShiftReport report, CancellationToken cancellationToken = default)
        {
            if (SavedReport is not null) return Task.FromResult(SavedReport);
            SavedReport = report;
            SaveCount++;
            SavedSession = SavedSession! with { Status = WorkSessionStatus.Closed, ClosedAt = report.ClosedAt, ClosedByUserId = report.ClosedByUserId };
            return Task.FromResult(report);
        }
    }

    private sealed class PlainHasher : IPasswordHasher
    {
        public string Hash(string password) => password;
        public bool Verify(string password, string encodedHash) => password == encodedHash;
        public bool NeedsRehash(string encodedHash) => false;
    }

    private sealed class MemoryUserStore : IUserStore
    {
        private UserAccount? _user;
        public Task<int> CountAsync() => Task.FromResult(_user is null ? 0 : 1);
        public Task<IReadOnlyList<UserAccount>> AllAsync() => Task.FromResult<IReadOnlyList<UserAccount>>(_user is null ? [] : [_user]);
        public Task<UserAccount?> FindByUsernameAsync(string normalizedUsername) => Task.FromResult(_user?.NormalizedUsername == normalizedUsername ? _user : null);
        public Task<bool> TryCreateFirstAsync(UserAccount user) { if (_user is not null) return Task.FromResult(false); _user = user; return Task.FromResult(true); }
        public Task SaveAsync(UserAccount user) { _user = user; return Task.CompletedTask; }
    }
}
