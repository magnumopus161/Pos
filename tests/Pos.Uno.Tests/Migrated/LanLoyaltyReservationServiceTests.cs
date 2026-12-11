using System.Text.Json;
using Pos.Uno.Presentation;
using Pos.Uno.Services;
using Pos.Core;
using Pos.Data;

namespace Pos.Uno.Tests.Migrated;

public sealed class LanLoyaltyReservationServiceTests
{
    private sealed record Fixture(string Path, string CustomerId, string OrderCode, string BillId, int Revision,
        UserAccount Owner, SqliteOpenBillStore Bills, SqliteLoyaltyLedger Ledger, AuthSession Session,
        LanLoyaltyReservationService Service, LanRemoteServiceDispatcher Dispatcher);

    private sealed class TestInvoker(LanRemoteServiceDispatcher dispatcher, PosRequestActor actor) : ILanServiceInvoker
    {
        public async Task<JsonElement?> InvokeServiceAsync(LanServiceCall call, CancellationToken cancellationToken = default)
        {
            var wire = JsonSerializer.Deserialize<LanServiceCall>(JsonSerializer.Serialize(call, LanRemoteServiceJson.Options), LanRemoteServiceJson.Options)!;
            var result = await dispatcher.DispatchAsync(wire, actor, cancellationToken);
            if (result.Status != LanServiceDispatchStatus.Ok)
                throw result.Status == LanServiceDispatchStatus.Forbidden
                    ? new UnauthorizedAccessException("forbidden")
                    : new NotSupportedException(result.Status.ToString());
            var reply = JsonSerializer.Deserialize<LanServiceReply>(JsonSerializer.Serialize(result.Reply, LanRemoteServiceJson.Options), LanRemoteServiceJson.Options)!;
            if (reply.Fault is { } fault) throw LanRemoteServiceFaults.ToException(fault);
            return reply.Value;
        }
    }

    private static WorkSession Shift(string id, UserAccount user, DateTimeOffset now) => new(id, user.Id, user.DisplayName,
        user.Role, DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, now);

    private static async Task<Fixture> CreateAsync()
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-loyalty-reservation-{Guid.NewGuid():N}.db");
        var now = DateTimeOffset.UtcNow;
        const string customerId = "lan-member";
        await new SqliteProductStore(path).SaveAsync(new Product("tea", "Tea", 20_000m, "Drinks"));
        await new SqliteSettingsStore(path).SetVatRateAsync(0.08m);
        await new SqliteSettingsStore(path).SetLoyaltyPolicyAsync(new LoyaltyPolicy(RedemptionVndPerPoint: 1_000m));
        await new SqliteCustomerStore(path).SaveAsync(new Customer(customerId, "0912345678", "Member", "Silver"));
        var users = new SqliteUserStore(path);
        var hasher = new Pbkdf2PasswordHasher();
        var owner = new UserAccount("owner", "owner", "OWNER", "Owner", UserRole.Administrator,
            hasher.Hash("owner-password"), PermissionClaimCatalog.EveryPermission, true, now, now);
        Assert.True(await users.TryCreateFirstAsync(owner));
        var shift = Shift("owner-shift", owner, now);
        var orders = new SqliteOrderStore(path);
        var orderCode = await orders.NextCodeAsync();
        var ledger = new SqliteLoyaltyLedger(path);
        await ledger.AdjustAsync(customerId, 100, "Seed", owner, shift.Id, "seed-balance", now);
        var bills = new SqliteOpenBillStore(path);
        var saved = await bills.SaveDraftBillAsync(new LanSaveDraftBillCommand(Guid.NewGuid(), [new("tea", 2, [], "")],
            RequestedOrderCode: orderCode, CustomerId: customerId, LoyaltyPoints: 5), owner.Id, shift.Id, loyaltyAllowed: true);
        Assert.Equal(LanDraftBillOutcome.Applied, saved.Outcome);
        var bill = await bills.FindAsync(saved.BillId!);
        Assert.NotNull(bill);
        var session = new AuthSession(users, new SqliteWorkSessionStore(path), hasher);
        var service = new LanLoyaltyReservationService(session, bills);
        var dispatcher = new LanRemoteServiceDispatcher(type => type == typeof(ILanLoyaltyReservationService) ? service : null);
        return new(path, customerId, orderCode, bill!.Id, bill.Revision, owner, bills, ledger, session, service, dispatcher);
    }

    [Fact]
    public async Task Owner_can_release_exact_pending_hold_after_shift_rollover_and_release_is_idempotent()
    {
        var f = await CreateAsync();
        try
        {
            var voided = await f.Bills.TransitionAsync(f.BillId, f.Revision, OpenBillState.Voided, f.Owner.Id, "previous-shift");
            Assert.Equal(OpenBillState.Voided, voided.State);
            var actor = new PosRequestActor(f.Owner, null);
            var proxy = LanRemoteServiceProxy.Create<ILanLoyaltyReservationService>(new TestInvoker(f.Dispatcher, actor));
            var key = "owner-release:" + Guid.NewGuid().ToString("N");
            var before = DateTimeOffset.UtcNow;

            Assert.Equal(LanLoyaltyReservationReleaseOutcome.None,
                await proxy.ReleaseOwnPendingAsync(f.OrderCode + "-forged", key));
            Assert.Equal(LanLoyaltyReservationReleaseOutcome.Released,
                await proxy.ReleaseOwnPendingAsync(f.OrderCode, key));
            Assert.Equal(LanLoyaltyReservationReleaseOutcome.Released,
                await proxy.ReleaseOwnPendingAsync(f.OrderCode, key));

            var rows = await f.Ledger.EntriesAsync(f.CustomerId);
            var released = Assert.Single(rows, entry => entry.Type == LoyaltyLedgerEntryType.Release);
            Assert.Equal(f.Owner.Id, released.ActorId);
            Assert.Equal(string.Empty, released.WorkSessionId); // actual recovery session had no open shift
            Assert.Equal("Thu ngân hủy đổi điểm trước khi thanh toán", released.Reason);
            Assert.InRange(released.CreatedAt, before, DateTimeOffset.UtcNow);
            Assert.Equal(100, await f.Ledger.AvailablePointsAsync(f.CustomerId));
        }
        finally { TryDelete(f.Path); }
    }

    [Fact]
    public async Task A_different_cashier_cannot_release_the_bill_owners_hold()
    {
        var f = await CreateAsync();
        try
        {
            await f.Bills.TransitionAsync(f.BillId, f.Revision, OpenBillState.Voided, f.Owner.Id, "owner-shift");
            var now = DateTimeOffset.UtcNow;
            var other = new UserAccount("other-cashier", "other", "OTHER", "Other cashier", UserRole.Cashier,
                "server-hash", new HashSet<PosPermission> { PosPermission.SalesAccess, PosPermission.SalesCheckout }, true, now, now);
            var proxy = LanRemoteServiceProxy.Create<ILanLoyaltyReservationService>(
                new TestInvoker(f.Dispatcher, new PosRequestActor(other, null)));

            Assert.Equal(LanLoyaltyReservationReleaseOutcome.NotOwner,
                await proxy.ReleaseOwnPendingAsync(f.OrderCode, "other-release-1"));
            Assert.DoesNotContain(await f.Ledger.EntriesAsync(f.CustomerId), entry => entry.Type == LoyaltyLedgerEntryType.Release);
        }
        finally { TryDelete(f.Path); }
    }

    [Fact]
    public async Task Manager_recovery_is_separately_authorized_and_audits_the_recovering_actor_and_reason()
    {
        var f = await CreateAsync();
        try
        {
            var voided = await f.Bills.TransitionAsync(f.BillId, f.Revision, OpenBillState.Voided, f.Owner.Id, "owner-shift");
            Assert.Equal(OpenBillState.Voided, voided.State);
            var now = DateTimeOffset.UtcNow;
            var manager = new UserAccount("manager", "manager", "MANAGER", "Manager", UserRole.Cashier,
                "server-hash", new HashSet<PosPermission> { PosPermission.PromotionsManage }, true, now, now);
            var managerShift = Shift("manager-shift", manager, now);
            var actor = new PosRequestActor(manager, managerShift);
            var proxy = LanRemoteServiceProxy.Create<ILanLoyaltyReservationService>(new TestInvoker(f.Dispatcher, actor));
            var before = DateTimeOffset.UtcNow;

            Assert.Equal(LanLoyaltyReservationReleaseOutcome.Released,
                await proxy.RecoverPendingAsync(f.OrderCode, "Verified abandoned draft", "manager-recovery-1"));

            var released = Assert.Single(await f.Ledger.EntriesAsync(f.CustomerId), entry => entry.Type == LoyaltyLedgerEntryType.Release);
            Assert.Equal(manager.Id, released.ActorId);
            Assert.Equal(managerShift.Id, released.WorkSessionId);
            Assert.Equal("Verified abandoned draft", released.Reason);
            Assert.InRange(released.CreatedAt, before, DateTimeOffset.UtcNow);
        }
        finally { TryDelete(f.Path); }
    }

    [Fact]
    public async Task Release_is_blocked_while_open_bill_still_depends_on_the_loyalty_hold()
    {
        var f = await CreateAsync();
        try
        {
            var proxy = LanRemoteServiceProxy.Create<ILanLoyaltyReservationService>(
                new TestInvoker(f.Dispatcher, new PosRequestActor(f.Owner, Shift("owner-shift", f.Owner, DateTimeOffset.UtcNow))));
            Assert.Equal(LanLoyaltyReservationReleaseOutcome.Blocked,
                await proxy.ReleaseOwnPendingAsync(f.OrderCode, "release-open-loyalty-bill"));
            Assert.DoesNotContain(await f.Ledger.EntriesAsync(f.CustomerId), entry => entry.Type == LoyaltyLedgerEntryType.Release);

            // The hold still backs the persisted loyalty adjustment, so this bill remains payable.
            var prepared = await f.Bills.PrepareCheckoutAsync(new LanPrepareCheckoutCommand(Guid.NewGuid(), f.BillId, f.Revision),
                f.Owner.Id, f.Owner.DisplayName, "owner-shift");
            Assert.Equal(LanCheckoutPreparationOutcome.Applied, prepared.Outcome);
        }
        finally { TryDelete(f.Path); }
    }

    [Fact]
    public async Task Owner_release_is_blocked_atomically_while_checkout_payment_is_live()
    {
        var f = await CreateAsync();
        try
        {
            var preparation = await f.Bills.PrepareCheckoutAsync(new LanPrepareCheckoutCommand(Guid.NewGuid(), f.BillId, f.Revision),
                f.Owner.Id, f.Owner.DisplayName, "owner-shift");
            Assert.Equal(LanCheckoutPreparationOutcome.Applied, preparation.Outcome);
            var actor = new PosRequestActor(f.Owner, Shift("owner-shift", f.Owner, DateTimeOffset.UtcNow));
            var proxy = LanRemoteServiceProxy.Create<ILanLoyaltyReservationService>(new TestInvoker(f.Dispatcher, actor));

            Assert.Equal(LanLoyaltyReservationReleaseOutcome.Blocked,
                await proxy.ReleaseOwnPendingAsync(f.OrderCode, "release-during-payment"));
            var rows = await f.Ledger.EntriesAsync(f.CustomerId);
            Assert.Single(rows, entry => entry.Type == LoyaltyLedgerEntryType.Reserve);
            Assert.DoesNotContain(rows, entry => entry.Type == LoyaltyLedgerEntryType.Release);
        }
        finally { TryDelete(f.Path); }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch { }
        try { File.Delete(path + "-wal"); } catch { }
        try { File.Delete(path + "-shm"); } catch { }
    }
}