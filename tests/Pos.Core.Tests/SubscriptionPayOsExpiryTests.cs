using Pos.Core;
using Pos.Data;
using Xunit;

namespace Pos.Core.Tests;

public sealed class SubscriptionPayOsExpiryTests
{
    // Licence enforcement removed (owner decision 2026-10-26): loyalty earning and PayOS settlement are
    // no longer gated by tier or licence expiry. The expired-period PayOS recovery exception was deleted
    // because nothing is blocked any more; shift/session-integrity validation is unchanged.
    [Fact]
    public async Task Atomic_paid_order_awards_loyalty_on_every_tier()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-sub-earn-{Guid.NewGuid():N}.db3");
        try
        {
            var now = DateTimeOffset.Now;
            var license = new LicenseStatus(LicenseState.Active, now, now.AddDays(20), 20, "",
                LicensedModules: SubscriptionPlans.Lite.Modules, LastPaidOrderReference: "SUB-LITE");
            var orders = new SqliteOrderStore(path, licenseStatus: () => Task.FromResult(license));
            var customer = new CustomerSnapshot("customer-earn", "Khách", "***2345", "Thành viên");
            async Task SaveAsync(string code)
            {
                var cart = new Cart();
                cart.Add(new Product("coffee", "Cà phê", 20000m, "Đồ uống"));
                cart.AttachCustomer(customer);
                var session = PaymentSession.Create(code, cart.Total, "cashier", "Thu ngân", "shift", now, cart.PaymentSnapshotKey())
                    .AddSucceededCash(cart.Total, cart.Total, now);
                await orders.SavePaidAsync(Order.FromPaymentSession(cart, code, now, session), session);
            }
            await SaveAsync("ORD-LITE-EARNS");
            Assert.Single(await new SqliteLoyaltyLedger(path).EntriesAsync(customer.Id));
            license = license with { LicensedModules = SubscriptionPlans.ProFnb.Modules, LastPaidOrderReference = "SUB-PRO" };
            await SaveAsync("ORD-PRO-EARNS");
            Assert.Equal(2, (await new SqliteLoyaltyLedger(path).EntriesAsync(customer.Id)).Count);
            license = license with { State = LicenseState.Expired };
            await SaveAsync("ORD-EXPIRED-EARNS");
            Assert.Equal(3, (await new SqliteLoyaltyLedger(path).EntriesAsync(customer.Id)).Count);
        }
        finally { try { File.Delete(path); } catch { } }
    }

    [Fact]
    public async Task Expired_period_does_not_block_binding_a_payos_provider_link()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-sub-link-{Guid.NewGuid():N}.db3");
        try
        {
            var users = new SqliteUserStore(path);
            var auth = new AuthSession(users, new SqliteWorkSessionStore(path), new Pbkdf2PasswordHasher());
            Assert.True((await auth.SetupAdministratorAsync("Quản trị", "admin", "admin-password")).Success);
            Assert.True((await auth.LoginAsync("admin", "admin-password")).Success);
            Assert.True((await auth.OpenShiftAsync(WorkShift.Morning, 0)).Success);
            var now = DateTimeOffset.UtcNow;
            var deadline = now.AddMinutes(1);
            var distribution = new SwitchableDistributionService
            {
                StatusOverride = new LicenseStatus(LicenseState.Active, now, deadline, 0, "LIC",
                    LicensedModules: SubscriptionPlans.Mini.Modules, LastPaidOrderReference: "SUB")
            };
            var store = new AuthorizedOrderStore(new SqliteOrderStore(path), auth, distribution);
            var session = PaymentSession.Create("ORD-INTENT-EXPIRY", 2160m, auth.User!.Id, auth.User.DisplayName,
                auth.WorkSession!.Id, now).AddPendingProvider(PaymentMethod.QrTransfer, 2160m, "PayOS",
                    "12345678", "key", now,
                    safeMetadata: new Dictionary<string, string> { ["creationIntent"] = "payos-order-code" });
            await store.SavePaymentSessionAsync(session);
            distribution.StatusOverride = distribution.StatusOverride with { State = LicenseState.Expired };
            var attempt = Assert.Single(Assert.Single(session.Lines).Attempts);
            var bound = session.BindProviderReference(attempt.Id, "LINK-VERIFIED", now.AddSeconds(1));
            await store.SavePaymentSessionAsync(bound);
            Assert.Equal("LINK-VERIFIED", Assert.Single((await store.FindPaymentSessionAsync(session.OrderCode))!.Lines).Reference);
            distribution.StatusOverride = distribution.StatusOverride with { State = LicenseState.Invalid };
            await store.SavePaymentSessionAsync(bound); // Idempotent re-save is still accepted.
            Assert.Equal("LINK-VERIFIED", Assert.Single((await store.FindPaymentSessionAsync(session.OrderCode))!.Lines).Reference);
        }
        finally { try { File.Delete(path); } catch { } }
    }

    [Fact]
    public async Task Expired_period_does_not_block_new_sales_and_a_paid_payos_intent_settles_exactly_once()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-sub-payos-{Guid.NewGuid():N}.db3");
        try
        {
            var users = new SqliteUserStore(path);
            var auth = new AuthSession(users, new SqliteWorkSessionStore(path), new Pbkdf2PasswordHasher());
            Assert.True((await auth.SetupAdministratorAsync("Quản trị", "admin", "admin-password")).Success);
            Assert.True((await auth.LoginAsync("admin", "admin-password")).Success);
            Assert.True((await auth.OpenShiftAsync(WorkShift.Morning, 0)).Success);
            var at = DateTimeOffset.UtcNow.AddMinutes(-2);
            var deadline = at.AddMinutes(1);
            var distribution = new SwitchableDistributionService
            {
                StatusOverride = new LicenseStatus(LicenseState.Active, at, deadline, 0, "", "LIC-PAYOS",
                    LicensedModules: SubscriptionPlans.Mini.Modules, LastPaidOrderReference: "SUB-PAID")
            };
            var raw = new SqliteOrderStore(path);
            var orders = new AuthorizedOrderStore(raw, auth, distribution);
            var cart = new Cart();
            cart.Add(new Product("coffee", "Cà phê", 2160m, "Đồ uống"));
            var code = "ORD-EXPIRES-QR";
            cart.AssignOrderCode(code);
            var snapshot = cart.PaymentSnapshotKey();
            var session = PaymentSession.Create(code, cart.Total, auth.User!.Id, auth.User.DisplayName,
                auth.WorkSession!.Id, at, snapshot)
                .AddPendingProvider(PaymentMethod.QrTransfer, cart.Total, "PayOS", "LINK-1", "intent-key", at);
            await orders.SavePaymentSessionAsync(session);
            distribution.StatusOverride = distribution.StatusOverride with { State = LicenseState.Expired, CheckedAt = DateTimeOffset.UtcNow };
            // An expired paid period no longer blocks a new order code.
            Assert.False(string.IsNullOrWhiteSpace(await orders.NextCodeAsync()));
            var attempt = Assert.Single(Assert.Single(session.Lines).Attempts);
            var paid = session.ApplyProviderResult(attempt.Id,
                new PaymentProviderResult(PaymentAttemptStatus.Succeeded, "LINK-1", "TX-1", Amount: cart.Total,
                    Verification: PaymentVerificationLevel.ProviderApi), at.AddMinutes(2));
            var order = Order.FromPaymentSession(cart, code, at.AddMinutes(2), paid, cashier: auth.User, workSession: auth.WorkSession);
            await orders.SavePaymentSessionAsync(paid);
            await orders.SavePaidAsync(order, paid);
            await orders.SavePaidAsync(order, paid);
            Assert.Single(await raw.ByDateAsync(DateOnly.FromDateTime(at.DateTime)));
            distribution.StatusOverride = distribution.StatusOverride with { State = LicenseState.Invalid };
            await orders.SavePaidAsync(order, paid); // Replay stays idempotent and is never licence-blocked.
            Assert.Single(await raw.ByDateAsync(DateOnly.FromDateTime(at.DateTime)));
        }
        finally { try { File.Delete(path); } catch { } }
    }
}
