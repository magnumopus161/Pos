using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class CrashRecoveryTests
{
    [Fact]
    public async Task Login_recovers_open_shift_and_autosaved_cart_is_scoped_to_that_shift()
    {
        var root = Path.Combine(Path.GetTempPath(), "pos-recovery-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "pos.db3");
        try
        {
            var users = new SqliteUserStore(path);
            var shifts = new SqliteWorkSessionStore(path);
            var auth = new AuthSession(users, shifts, new Pbkdf2PasswordHasher());
            Assert.True((await auth.SetupAdministratorAsync("Quản trị", "admin", "secure-password")).Success);
            Assert.True((await auth.LoginAsync("admin", "secure-password")).Success);
            Assert.True((await auth.OpenShiftAsync(WorkShift.Morning, 500_000)).Success);
            var shiftId = auth.WorkSession!.Id;
            var cart = new Cart();
            using (var autosave = new CartRecoveryCoordinator(cart, auth, new SqliteCartRecoveryStore(path)))
            {
                cart.Add(new Product("tea", "Trà", 35_000m, "Nước"));
                await Task.Delay(500);
            }

            var restartedAuth = new AuthSession(new SqliteUserStore(path), new SqliteWorkSessionStore(path), new Pbkdf2PasswordHasher());
            Assert.True((await restartedAuth.LoginAsync("admin", "secure-password")).Success);
            Assert.Equal(shiftId, restartedAuth.WorkSession?.Id);
            var recovered = new Cart();
            using var recovery = new CartRecoveryCoordinator(recovered, restartedAuth, new SqliteCartRecoveryStore(path));
            await recovery.RecoverAsync();

            Assert.True(recovery.HasRecoveredDraft);
            Assert.Equal("Trà", Assert.Single(recovered.Lines).Product.Name);
            await recovery.DiscardRecoveredDraftAsync();
            Assert.True(recovered.IsEmpty);
            Assert.Null(await new SqliteCartRecoveryStore(path).FindAsync(shiftId, restartedAuth.User!.Id));
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    [Theory]
    [InlineData(OrderCommitFaultPoint.BeforeTransaction)]
    [InlineData(OrderCommitFaultPoint.WithinTransaction)]
    [InlineData(OrderCommitFaultPoint.AfterCommit)]
    public async Task Restart_at_each_commit_fault_point_never_duplicates_order_payment_or_cash(OrderCommitFaultPoint point)
    {
        var path = Path.Combine(Path.GetTempPath(), "pos-commit-fault-" + Guid.NewGuid().ToString("N") + ".db3");
        try
        {
            var (order, session) = PaidOrder("ORD-FAULT", "shift-fault");
            var failing = new SqliteOrderStore(path, new OneShotFault(point, new SimulatedCrashException()));
            await Assert.ThrowsAnyAsync<Exception>(() => failing.SavePaidAsync(order, session));

            var restarted = new SqliteOrderStore(path);
            await restarted.SavePaidAsync(order, session);
            await restarted.SavePaidAsync(order, session);

            Assert.Single(await restarted.ByDateAsync(DateOnly.FromDateTime(order.PlacedAt.LocalDateTime)));
            var storedSession = await restarted.FindPaymentSessionAsync(order.Code);
            Assert.NotNull(storedSession);
            Assert.Equal(session.Id, storedSession.Id);
            Assert.Equal(session.Status, storedSession.Status);
            Assert.Equal(session.PaidAmount, storedSession.PaidAmount);
            var cash = await new SqliteCashLedgerStore(path).BySessionAsync("shift-fault");
            Assert.Single(cash, item => item.Type == CashMovementType.CashSale);
        }
        finally { try { File.Delete(path); } catch { } }
    }

    [Fact]
    public async Task Polly_retries_transient_lost_ack_and_idempotent_commit_returns_one_result()
    {
        var path = Path.Combine(Path.GetTempPath(), "pos-polly-retry-" + Guid.NewGuid().ToString("N") + ".db3");
        try
        {
            var (order, session) = PaidOrder("ORD-POLLY", "shift-polly");
            var fault = new OneShotFault(OrderCommitFaultPoint.AfterCommit,
                new TransientOrderCommitException("Simulated lost commit acknowledgement."));
            var store = new SqliteOrderStore(path, fault);

            await store.SavePaidAsync(order, session);

            Assert.Equal(2, fault.AfterCommitCalls);
            Assert.Single(await store.ByDateAsync(DateOnly.FromDateTime(order.PlacedAt.LocalDateTime)));
            Assert.Single(await new SqliteCashLedgerStore(path).BySessionAsync("shift-polly"),
                item => item.Type == CashMovementType.CashSale);
        }
        finally { try { File.Delete(path); } catch { } }
    }

    [Fact]
    public void Interrupted_pending_provider_attempt_becomes_unknown_and_cannot_create_a_second_attempt()
    {
        var now = DateTimeOffset.Now;
        var session = PaymentSession.Create("ORD-UNKNOWN", 50_000m, "cashier", "Thu ngân", "shift", now)
            .AddPendingProvider(PaymentMethod.QrTransfer, 50_000m, "VietQR", "REF", "idem-qr", now);

        var recovered = session.RecoverAfterInterruption(now.AddSeconds(1));

        Assert.Equal(PaymentAttemptStatus.Unknown, Assert.Single(Assert.Single(recovered.Lines).Attempts).Status);
        Assert.Equal(PaymentLineStatus.Unknown, Assert.Single(recovered.Lines).Status);
        Assert.Throws<InvalidOperationException>(() => recovered.AddPendingProvider(
            PaymentMethod.QrTransfer, 50_000m, "VietQR", "REF-2", "idem-qr-2", now.AddSeconds(2)));
    }

    private static (Order Order, PaymentSession Session) PaidOrder(string code, string shiftId)
    {
        var now = DateTimeOffset.Now;
        var cart = new Cart();
        cart.Add(new Product("coffee", "Cà phê", 50_000m, "Nước"));
        var session = PaymentSession.Create(code, cart.Total, "cashier", "Thu ngân", shiftId, now, cart.PaymentSnapshotKey())
            .AddSucceededCash(cart.Total, cart.Total, now);
        return (Order.FromPaymentSession(cart, code, now, session), session);
    }

    private sealed class OneShotFault(OrderCommitFaultPoint point, Exception exception) : IOrderCommitFaultInjector
    {
        private bool _thrown;
        public int AfterCommitCalls { get; private set; }
        public void ThrowIfRequested(OrderCommitFaultPoint current)
        {
            if (current == OrderCommitFaultPoint.AfterCommit) AfterCommitCalls++;
            if (!_thrown && current == point) { _thrown = true; throw exception; }
        }
    }

    private sealed class SimulatedCrashException : Exception;
}
