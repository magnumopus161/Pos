using System.Net;
using System.Net.Sockets;
using Pos.Uno.Presentation;
using Pos.Uno.Services;
using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.Uno.Tests.Migrated;

/// <summary>
/// Real pinned-HTTPS coverage of the four Client methods (PrepareCheckoutAsync, FindCheckoutPreparationReceiptAsync,
/// SettlePreparedCheckoutAsync, FindPreparedCheckoutSettlementAsync) against the real LanServerHost and SQLite stores,
/// plus the shared-checkout gateway driven end to end over that same transport.
/// </summary>
public sealed class LanPinnedClientCheckoutSessionTests
{
    // ---------------------------------------------------------------- prepare

    [Fact]
    public async Task Prepare_and_exact_receipt_round_trip_with_a_typed_safe_projection()
    {
        using var f = await Fixture.CreateAsync();
        using var client = await f.LoginAsync();
        var command = f.PrepareCommand();

        Assert.Null(await client.FindCheckoutPreparationReceiptAsync(command)); // 404: unresolved, never inferred
        Assert.Equal(0, f.Rows("payment_sessions"));

        var applied = await client.PrepareCheckoutAsync(command);
        Assert.NotNull(applied);
        Assert.Equal(LanCheckoutPreparationOutcome.Applied, applied.Outcome);
        Assert.Equal((f.BillId, f.OrderCode, f.Revision + 1), (applied.BillId, applied.OrderCode, applied.BillRevision));
        Assert.Equal(PaymentSessionStatus.AwaitingPayment, applied.Session!.Status);
        Assert.Equal(1, applied.Session.Version);
        Assert.Equal(0m, applied.Session.Paid);
        Assert.Equal(applied.Session.Total, applied.Session.Remaining);
        Assert.True(applied.Capabilities!.CashEnabled);
        Assert.Equal(EdcMode.Independent, applied.Capabilities.CardMode);
        // The 200 response advertises the operations the Server can ACTUALLY perform right now: cash follows the
        // settings and completion is always possible, while QR/terminal stay absent because this fixture mounts no
        // provider adapter. The immutable receipt below deliberately keeps the configuration-only projection.
        Assert.True(applied.Capabilities.CanAdvanceCash);
        Assert.Equal(applied.Capabilities.CardEnabled, applied.Capabilities.CanAdvanceCard);
        Assert.False(applied.Capabilities.CanCreateQr);
        Assert.True(applied.Capabilities.CanComplete);
        Assert.Equal(OpenBillState.PaymentInProgress, (await f.Store.FindAsync(f.BillId))!.State);

        var replay = applied with { Outcome = LanCheckoutPreparationOutcome.Replayed };
        // Both HTTP answers are stamped with the Server's LIVE operations (the stored receipt itself stays the
        // configuration-only projection with every Can* false, which the prepare store asserts on replay), so a
        // Client reconciling after a restart learns what it can do now, exactly as on the first call.
        Assert.Equal(replay, await client.FindCheckoutPreparationReceiptAsync(command));
        Assert.Equal(replay, await client.PrepareCheckoutAsync(command));
        Assert.Equal(1, f.Rows("payment_sessions"));

        // Same command ID with another payload is a typed 409; its receipt stays unresolved (null), never inferred.
        var changed = command with { ExpectedBillRevision = command.ExpectedBillRevision + 1 };
        Assert.Equal(LanCheckoutPreparationOutcome.ChangedIntent, (await client.PrepareCheckoutAsync(changed))?.Outcome);
        Assert.Null(await client.FindCheckoutPreparationReceiptAsync(changed));
    }

    [Fact]
    public async Task Prepare_server_rejections_are_typed_and_malformed_commands_never_leave_the_client()
    {
        using var f = await Fixture.CreateAsync();
        using var client = await f.LoginAsync();
        var command = f.PrepareCommand();

        Assert.Equal(LanCheckoutPreparationOutcome.Missing,
            (await client.PrepareCheckoutAsync(command with { CommandId = Guid.NewGuid(), BillId = "no-such-bill" }))?.Outcome);
        Assert.Equal(LanCheckoutPreparationOutcome.Conflict,
            (await client.PrepareCheckoutAsync(command with { CommandId = Guid.NewGuid(), ExpectedBillRevision = f.Revision + 5 }))?.Outcome);
        foreach (var malformed in new[]
        {
            command with { CommandId = Guid.Empty }, command with { BillId = "" }, command with { BillId = " x" },
            command with { ExpectedBillRevision = 0 }, command with { ExpectedTableId = "t" }, // table id without revision
        })
        {
            Assert.Null(await client.PrepareCheckoutAsync(malformed));
            Assert.Null(await client.FindCheckoutPreparationReceiptAsync(malformed));
        }
        Assert.Equal(0, f.Rows("payment_sessions"));
        Assert.Equal(OpenBillState.Open, (await f.Store.FindAsync(f.BillId))!.State);

        using (var db = new SQLiteConnection(f.Database))
            db.Execute("INSERT OR REPLACE INTO settings(Key,TextValue) VALUES('payment-settings',?)", "broken-secret-settings");
        var invalid = await client.PrepareCheckoutAsync(command with { CommandId = Guid.NewGuid() });
        Assert.Equal(LanCheckoutPreparationOutcome.Invalid, invalid?.Outcome);
        Assert.Null(invalid!.Session);
        Assert.Null(invalid.Capabilities);
        Assert.Equal(0, f.Rows("payment_sessions"));
    }

    // ---------------------------------------------------------------- settle

    [Fact]
    public async Task Settle_cash_with_change_over_pinned_https_settles_the_stored_session_and_receipt_replays_it()
    {
        using var f = await Fixture.CreateAsync();
        using var client = await f.LoginAsync();
        var prepared = (await client.PrepareCheckoutAsync(f.PrepareCommand()))!;
        var total = prepared.Session!.Total;
        var command = f.SettleCommand(prepared, new(total, total + 30_000m, 0m, null)) with { Note = "ghi chú" };

        Assert.Null(await client.FindPreparedCheckoutSettlementAsync(command)); // unresolved before settling
        var applied = await client.SettlePreparedCheckoutAsync(command);
        Assert.NotNull(applied);
        Assert.Equal(LanCashPaymentOutcome.Applied, applied.Outcome);
        Assert.Equal((total, total + 30_000m, 30_000m), (applied.Total, applied.Tendered, applied.Change));
        Assert.Equal(prepared.Session.Id, applied.PaymentSessionId);
        Assert.Equal(prepared.OrderCode, applied.OrderCode);
        Assert.Equal(prepared.BillRevision + 1, applied.BillRevision);
        Assert.Equal(1, f.Rows("orders"));
        Assert.Equal(OpenBillState.Paid, (await f.Store.FindAsync(f.BillId))!.State);
        Assert.Equal(PaymentSessionStatus.Paid, (await f.Orders.FindPaymentSessionAsync(applied.OrderCode!))!.Status);

        var replayed = applied with { Outcome = LanCashPaymentOutcome.Replayed };
        Assert.Equal(replayed, await client.FindPreparedCheckoutSettlementAsync(command));
        Assert.Equal(replayed, await client.SettlePreparedCheckoutAsync(command));
        Assert.Equal(1, f.Rows("orders"));
    }

    [Fact]
    public async Task Settle_split_cash_and_independent_edc_over_pinned_https()
    {
        using var f = await Fixture.CreateAsync();
        using var client = await f.LoginAsync();
        var prepared = (await client.PrepareCheckoutAsync(f.PrepareCommand()))!;
        var total = prepared.Session!.Total;
        var command = f.SettleCommand(prepared, new(8_000m, 10_000m, total - 8_000m, "EDC-777"), confirmed: true);
        var applied = await client.SettlePreparedCheckoutAsync(command);
        Assert.Equal(LanCashPaymentOutcome.Applied, applied?.Outcome);
        Assert.Equal((total, 10_000m, 2_000m), (applied!.Total, applied.Tendered, applied.Change));
        var session = (await f.Orders.FindPaymentSessionAsync(applied.OrderCode!))!;
        Assert.Contains(session.Lines, line => line.Method == PaymentMethod.Cash && line.Amount == 8_000m);
        Assert.Contains(session.Lines, line => line.Method == PaymentMethod.Card && line.Reference == "EDC-777");
        Assert.Equal(applied with { Outcome = LanCashPaymentOutcome.Replayed }, await client.FindPreparedCheckoutSettlementAsync(command));
    }

    [Fact]
    public async Task Settle_rejections_are_typed_changed_intent_is_unresolved_and_malformed_commands_never_leave_the_client()
    {
        using var f = await Fixture.CreateAsync();
        using var client = await f.LoginAsync();
        var prepared = (await client.PrepareCheckoutAsync(f.PrepareCommand()))!;
        var total = prepared.Session!.Total;
        var good = f.SettleCommand(prepared, new(total, total, 0m, null));

        var staleVersion = await client.SettlePreparedCheckoutAsync(
            good with { CommandId = Guid.NewGuid(), ExpectedSessionVersion = 2 });
        Assert.Equal(LanCashPaymentOutcome.Conflict, staleVersion?.Outcome);
        Assert.Null(staleVersion!.BillId);
        Assert.Null(staleVersion.BillRevision);

        var wrongSession = await client.SettlePreparedCheckoutAsync(
            good with { CommandId = Guid.NewGuid(), SessionId = Guid.NewGuid().ToString("N") });
        Assert.Equal(LanCashPaymentOutcome.Conflict, wrongSession?.Outcome);
        Assert.Null(wrongSession!.BillId);
        Assert.Null(wrongSession.BillRevision);
        Assert.Equal(LanCashPaymentOutcome.Missing,
            (await client.SettlePreparedCheckoutAsync(good with { CommandId = Guid.NewGuid(), BillId = "no-such-bill" }))?.Outcome);
        Assert.Equal(LanCashPaymentOutcome.Invalid, // valid shape, but not an exact allocation of the stored total
            (await client.SettlePreparedCheckoutAsync(good with { CommandId = Guid.NewGuid(), Tender = new(total - 1m, total, 0m, null) }))?.Outcome);
        foreach (var malformed in new[]
        {
            good with { CommandId = Guid.Empty }, good with { SessionId = "not-a-session" },
            good with { ExpectedSessionVersion = 0 }, good with { Tender = new(0m, 0m, total, "EDC") }, // card without confirmation
            good with { ConfirmedIndependentEdc = true }, good with { Note = new string('n', 501) }
        })
        {
            Assert.Null(await client.SettlePreparedCheckoutAsync(malformed));
            Assert.Null(await client.FindPreparedCheckoutSettlementAsync(malformed));
        }
        Assert.Equal(0, f.Rows("orders"));
        Assert.Equal(OpenBillState.PaymentInProgress, (await f.Store.FindAsync(f.BillId))!.State);

        Assert.Equal(LanCashPaymentOutcome.Applied, (await client.SettlePreparedCheckoutAsync(good))?.Outcome);
        var changed = good with { Tender = good.Tender with { CashTendered = total + 1m } };
        Assert.Equal(LanCashPaymentOutcome.ChangedIntent, (await client.SettlePreparedCheckoutAsync(changed))?.Outcome);
        Assert.Null(await client.FindPreparedCheckoutSettlementAsync(changed));
        // A different command for the already settled session is a stale conflict, never a second payment.
        Assert.Equal(LanCashPaymentOutcome.Conflict, (await client.SettlePreparedCheckoutAsync(good with { CommandId = Guid.NewGuid() }))?.Outcome);
        Assert.Equal(1, f.Rows("orders"));
    }

    // ---------------------------------------------------------------- auth / outage

    [Fact]
    public async Task Live_revocation_401_clears_only_the_bearer_for_all_four_methods()
    {
        using var f = await Fixture.CreateAsync();
        using var client = await f.LoginAsync();
        var prepared = (await client.PrepareCheckoutAsync(f.PrepareCommand()))!;
        var settle = f.SettleCommand(prepared, new(prepared.Session!.Total, prepared.Session.Total, 0m, null));
        var unauthorized = 0;
        client.Unauthorized += () => unauthorized++;

        await f.Users.SaveAsync((await ((IUserStore)f.Users).FindByIdAsync("admin"))! with { IsActive = false });
        Assert.Null(await client.PrepareCheckoutAsync(f.PrepareCommand()));
        Assert.Equal(1, unauthorized);
        Assert.Null(await client.FindCheckoutPreparationReceiptAsync(f.PrepareCommand()));
        Assert.Null(await client.SettlePreparedCheckoutAsync(settle));
        Assert.Null(await client.FindPreparedCheckoutSettlementAsync(settle));
        Assert.Null(await client.SessionAsync());
        Assert.Equal(1, unauthorized); // fired once for the bearer; later calls send nothing
        Assert.Equal(0, f.Rows("orders"));
    }

    // Licence enforcement removed (owner decision 2026-10-26): a closed shift is the only live 403 here.
    [Theory]
    [InlineData("shift")]
    public async Task Live_403_keeps_the_bearer_and_the_caller_intent_and_changes_nothing(string denial)
    {
        using var f = await Fixture.CreateAsync();
        using var client = await f.LoginAsync();
        var unauthorized = 0;
        client.Unauthorized += () => unauthorized++;
        var prepareCommand = f.PrepareCommand();
        if (denial == "shift") await f.Shifts.MarkClosedAsync("shift", DateTimeOffset.UtcNow, "admin");

        Assert.Null(await client.PrepareCheckoutAsync(prepareCommand));
        Assert.Null(await client.FindCheckoutPreparationReceiptAsync(prepareCommand));
        var fake = new LanSettlePreparedCheckoutCommand(Guid.NewGuid(), f.BillId, f.Revision + 1, Guid.NewGuid().ToString("N"), 1,
            new(21_600m, 21_600m, 0m, null));
        Assert.Null(await client.SettlePreparedCheckoutAsync(fake));
        Assert.Null(await client.FindPreparedCheckoutSettlementAsync(fake));
        Assert.Equal(0, unauthorized);
        Assert.Equal(0, f.Rows("payment_sessions"));
        Assert.Equal(OpenBillState.Open, (await f.Store.FindAsync(f.BillId))!.State);
        if (denial == "shift")
        {
            // Reopen the same test session row so the existing bearer remains valid. SaveAsync is insert-only;
            // inserting the same primary key would test SQLite uniqueness, not recovery after a 403.
            using var db = new SQLiteConnection(f.Database);
            db.Execute("UPDATE work_sessions SET Status = ?, ClosedAt = NULL, ClosedByUserId = '' WHERE Id = ?",
                (int)WorkSessionStatus.Open, "shift");
        }
        // The very same command ID then proceeds on the same bearer.
        Assert.Equal(LanCheckoutPreparationOutcome.Applied, (await client.PrepareCheckoutAsync(prepareCommand))?.Outcome);
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("sales")]
    public async Task Licence_state_never_denies_prepare_or_settle_over_pinned_https(string licence)
    {
        using var f = await Fixture.CreateAsync();
        using var client = await f.LoginAsync();
        var unauthorized = 0;
        client.Unauthorized += () => unauthorized++;
        if (licence == "expired") f.License.Status = f.License.Status with { State = LicenseState.Expired };
        if (licence == "sales") f.License.Status = f.License.Status with
        {
            LicensedModules = [LicenseModules.Tables], LastPaidOrderReference = "test-subscription", Perpetual = false
        };
        var prepareCommand = f.PrepareCommand();
        var prepared = await client.PrepareCheckoutAsync(prepareCommand);
        Assert.Equal(LanCheckoutPreparationOutcome.Applied, prepared?.Outcome);
        Assert.Equal(LanCheckoutPreparationOutcome.Replayed, (await client.FindCheckoutPreparationReceiptAsync(prepareCommand))?.Outcome);
        var settle = f.SettleCommand(prepared!, new(prepared!.Session!.Total, prepared.Session.Total, 0m, null));
        Assert.Equal(LanCashPaymentOutcome.Applied, (await client.SettlePreparedCheckoutAsync(settle))?.Outcome);
        Assert.Equal(1, f.Rows("orders"));
        Assert.Equal(0, unauthorized);
        Assert.Equal("admin", (await client.SessionAsync())?.UserId);
    }

    [Fact]
    public async Task Missing_store_501_and_outage_503_are_unknown_and_the_same_command_proceeds_after_recovery()
    {
        using (var absent = await Fixture.CreateAsync(stores: false))
        {
            using var client = await absent.LoginAsync();
            var command = absent.PrepareCommand();
            Assert.Null(await client.PrepareCheckoutAsync(command));
            Assert.Null(await client.FindCheckoutPreparationReceiptAsync(command));
            var settle = new LanSettlePreparedCheckoutCommand(Guid.NewGuid(), absent.BillId, 2, Guid.NewGuid().ToString("N"), 1, new(21_600m, 21_600m, 0m, null));
            Assert.Null(await client.SettlePreparedCheckoutAsync(settle));
            Assert.Null(await client.FindPreparedCheckoutSettlementAsync(settle));
            Assert.Equal("admin", (await client.SessionAsync())?.UserId);
        }

        using var f = await Fixture.CreateAsync();
        using var live = await f.LoginAsync();
        var prepare = f.PrepareCommand();
        f.Stores!.PrepareMode = StoreMode.Outage;
        f.Stores.ReceiptsDown = true;
        Assert.Null(await live.PrepareCheckoutAsync(prepare));
        Assert.Null(await live.FindCheckoutPreparationReceiptAsync(prepare));
        Assert.Equal(0, f.Rows("payment_sessions"));
        f.Stores.PrepareMode = StoreMode.Normal;
        f.Stores.ReceiptsDown = false;
        var prepared = await live.PrepareCheckoutAsync(prepare);
        Assert.Equal(LanCheckoutPreparationOutcome.Applied, prepared?.Outcome);

        var settle2 = f.SettleCommand(prepared!, new(prepared!.Session!.Total, prepared.Session.Total, 0m, null));
        f.Stores.SettleMode = StoreMode.Outage;
        Assert.Null(await live.SettlePreparedCheckoutAsync(settle2));
        Assert.Equal(0, f.Rows("orders"));
        f.Stores.SettleMode = StoreMode.Normal;
        Assert.Equal(LanCashPaymentOutcome.Applied, (await live.SettlePreparedCheckoutAsync(settle2))?.Outcome);
    }

    [Fact]
    public async Task Committed_but_lost_replies_are_Unknown_and_recovered_only_by_exact_receipt()
    {
        using var f = await Fixture.CreateAsync();
        using var client = await f.LoginAsync();
        var prepare = f.PrepareCommand();
        f.Stores!.PrepareMode = StoreMode.CommitThenFail;
        Assert.Null(await client.PrepareCheckoutAsync(prepare)); // 503 although the store really committed
        Assert.Equal(1, f.Rows("payment_sessions"));
        f.Stores.ReceiptsDown = true;
        Assert.Null(await client.FindCheckoutPreparationReceiptAsync(prepare)); // still Unknown, never inferred
        f.Stores.ReceiptsDown = false;
        var receipt = await client.FindCheckoutPreparationReceiptAsync(prepare);
        Assert.Equal(LanCheckoutPreparationOutcome.Replayed, receipt?.Outcome);
        Assert.Equal(f.Revision + 1, receipt!.BillRevision);

        var settle = f.SettleCommand(receipt, new(receipt.Session!.Total, receipt.Session.Total + 4_000m, 0m, null));
        f.Stores.SettleMode = StoreMode.CommitThenFail;
        Assert.Null(await client.SettlePreparedCheckoutAsync(settle));
        Assert.Equal(1, f.Rows("orders"));
        f.Stores.ReceiptsDown = true;
        Assert.Null(await client.FindPreparedCheckoutSettlementAsync(settle));
        f.Stores.ReceiptsDown = false;
        var paid = await client.FindPreparedCheckoutSettlementAsync(settle);
        Assert.Equal(LanCashPaymentOutcome.Replayed, paid?.Outcome);
        Assert.Equal(4_000m, paid!.Change);
        // A receipt for a different intent stays unresolved.
        Assert.Null(await client.FindPreparedCheckoutSettlementAsync(settle with { CommandId = Guid.NewGuid() }));
        Assert.Equal(1, f.Rows("orders"));
    }

    // ---------------------------------------------------------------- gateway over the real transport

    [Fact]
    public async Task Gateway_over_pinned_https_opens_commits_cash_with_change_and_completes_honestly()
    {
        using var f = await Fixture.CreateAsync();
        using var run = await f.NewRunAsync();
        var opened = await run.Gateway.OpenAsync(run.Cart);

        Assert.Equal(f.OrderCode, opened.OrderCode);
        Assert.Equal(PaymentSessionStatus.AwaitingPayment, opened.Session.Status);
        Assert.Equal(run.Cart.Total, opened.Session.Total);
        Assert.Empty(opened.Session.Lines);
        Assert.False(opened.Capabilities.QrAvailable);
        Assert.Equal(f.Revision + 1, run.Cart.OpenBillRevision);
        Assert.True(run.Cart.IsPaymentLocked);
        Assert.Equal(OpenBillState.PaymentInProgress, (await f.Store.FindAsync(f.BillId))!.State);
        Assert.Equal(opened.Session.Id, (await f.Orders.FindPaymentSessionAsync(f.OrderCode))!.Id);
        Assert.True(run.Storage.Values.ContainsKey(ConfiguredLanClient.CheckoutPrepareIntentKey));

        var paid = await run.Gateway.CommitAsync(run.Cart,
            new(opened.OrderCode, CheckoutTender.Cash, run.Cart.Total + 30_000m, 0m, 0m, "", ""));
        Assert.Equal(f.OrderCode, paid.OrderCode);
        Assert.Equal(PaymentSessionStatus.Paid, paid.Session.Status);
        Assert.Equal(1, f.Rows("orders"));
        Assert.Equal(OpenBillState.Paid, (await f.Store.FindAsync(f.BillId))!.State);
        Assert.Empty(run.Storage.Values);

        var receipt = await run.Gateway.CompleteAsync(paid.OrderCode);
        Assert.False(receipt.Succeeded);
        Assert.Equal(1, f.Rows("orders"));
    }

    [Fact]
    public async Task Gateway_over_pinned_https_releases_the_prepared_session_and_unlocks_the_bill()
    {
        using var f = await Fixture.CreateAsync();
        using var run = await f.NewRunAsync();
        await run.Gateway.OpenAsync(run.Cart);
        await run.Gateway.ReleaseAsync(run.Cart, f.OrderCode);

        Assert.Equal(OpenBillState.Open, (await f.Store.FindAsync(f.BillId))!.State);
        Assert.Equal(0, f.Rows("payment_sessions"));
        Assert.False(run.Cart.IsPaymentLocked);
        Assert.Equal(f.Revision + 2, run.Cart.OpenBillRevision);
        Assert.Empty(run.Storage.Values);
        Assert.Null(run.Release.Pending);

        // The released bill can be prepared again with a brand-new command.
        var again = await run.Gateway.OpenAsync(run.Cart);
        Assert.Equal(PaymentSessionStatus.AwaitingPayment, again.Session.Status);
        Assert.Equal(2, f.Rows("lan_checkout_preparation_commands"));
    }

    [Fact]
    public async Task Gateway_over_pinned_https_403_during_hydration_keeps_the_intent_and_resumes_the_same_preparation()
    {
        using var f = await Fixture.CreateAsync();
        using var run = await f.NewRunAsync();
        // The Server commits the preparation, then the shift closes: the hydration read is a live 403.
        // (Licence enforcement was removed on 2026-10-26, so a closed shift is the remaining live 403.)
        f.Stores!.AfterPrepare = () => f.Shifts.MarkClosedAsync("shift", DateTimeOffset.UtcNow, "admin").GetAwaiter().GetResult();
        await Assert.ThrowsAsync<CheckoutOperationException>(() => run.Gateway.OpenAsync(run.Cart));
        Assert.Equal(1, f.Rows("lan_checkout_preparation_commands"));
        var storedId = run.StoredPrepareCommandId();
        Assert.False(run.Cart.IsPaymentLocked); // nothing was tracked from an unverified read

        f.Stores.AfterPrepare = null;
        // Reopen the same session row so the existing bearer remains valid (SaveAsync is insert-only).
        using (var db = new SQLiteConnection(f.Database))
            db.Execute("UPDATE work_sessions SET Status = ?, ClosedAt = NULL, ClosedByUserId = '' WHERE Id = ?",
                (int)WorkSessionStatus.Open, "shift");
        var resumed = await run.Gateway.OpenAsync(run.Cart);
        Assert.True(resumed.Recovered);
        Assert.Equal(storedId, run.StoredPrepareCommandId()); // same command, never a new UUID
        Assert.Equal(1, f.Rows("lan_checkout_preparation_commands"));
        Assert.Equal(1, f.Rows("payment_sessions"));
        Assert.True(run.Cart.IsPaymentLocked);
    }

    [Fact]
    public async Task Gateway_over_pinned_https_restart_replay_finds_a_lost_settle_reply_by_exact_receipt()
    {
        using var f = await Fixture.CreateAsync();
        using var run = await f.NewRunAsync();
        var opened = await run.Gateway.OpenAsync(run.Cart);
        f.Stores!.SettleMode = StoreMode.CommitThenFail;
        f.Stores.ReceiptsDown = true;
        await Assert.ThrowsAsync<CheckoutOperationException>(() => run.Gateway.CommitAsync(run.Cart,
            new(opened.OrderCode, CheckoutTender.Cash, run.Cart.Total + 4_000m, 0m, 0m, "", "")));
        Assert.Equal(1, f.Rows("orders")); // committed on the Server; the Client only lost the reply
        Assert.True(run.Storage.Values.ContainsKey(ConfiguredLanClient.CheckoutSettleIntentKey));

        f.Stores.SettleMode = StoreMode.Normal;
        f.Stores.ReceiptsDown = false;
        using var restarted = await f.NewRunAsync(run.Storage, run.Cart); // new process: same device storage
        var recovered = await Assert.ThrowsAsync<CheckoutOperationException>(() => restarted.Gateway.OpenAsync(restarted.Cart));
        Assert.Contains("đã được máy chủ xác nhận thanh toán", recovered.Message);
        Assert.Equal(PaymentSessionStatus.Paid, recovered.Session!.Status);
        Assert.Equal(1, f.Rows("orders")); // never taken a second time
        Assert.Equal(1, f.Rows("lan_cash_payment_commands"));
        Assert.Empty(run.Storage.Values);
    }

    // ---------------------------------------------------------------- fixture

    private static WorkSession NewShift(string id, string actor) => new(id, actor, actor, UserRole.Administrator,
        DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, DateTimeOffset.UtcNow);

    private enum StoreMode { Normal, Outage, CommitThenFail }

    private sealed class ToggleStores(SqliteOpenBillStore prepare, SqliteOrderStore settle) : ILanCheckoutPreparationStore, ILanPreparedSettlementStore
    {
        public StoreMode PrepareMode { get; set; }
        public StoreMode SettleMode { get; set; }
        public bool ReceiptsDown { get; set; }
        public Action? AfterPrepare { get; set; }

        public async Task<LanCheckoutPreparationResult> PrepareCheckoutAsync(LanPrepareCheckoutCommand command, string actorId, string actorName, string shiftId)
        {
            if (PrepareMode == StoreMode.Outage) throw new IOException("private store outage");
            var result = await prepare.PrepareCheckoutAsync(command, actorId, actorName, shiftId);
            AfterPrepare?.Invoke();
            if (PrepareMode == StoreMode.CommitThenFail) throw new IOException("private lost committed reply");
            return result;
        }

        public Task<LanCheckoutPreparationResult?> FindCheckoutPreparationReceiptAsync(LanPrepareCheckoutCommand command, string actorId, string shiftId) =>
            ReceiptsDown ? throw new IOException("private store outage") : prepare.FindCheckoutPreparationReceiptAsync(command, actorId, shiftId);

        public async Task<LanCashPaymentResult> SettlePreparedCheckoutAsync(LanSettlePreparedCheckoutCommand command, string actorId, string shiftId)
        {
            if (SettleMode == StoreMode.Outage) throw new IOException("private store outage");
            var result = await settle.SettlePreparedCheckoutAsync(command, actorId, shiftId);
            if (SettleMode == StoreMode.CommitThenFail) throw new IOException("private lost committed reply");
            return result;
        }

        public Task<LanCashPaymentResult?> FindPreparedCheckoutSettlementAsync(LanSettlePreparedCheckoutCommand command, string actorId, string shiftId) =>
            ReceiptsDown ? throw new IOException("private store outage") : settle.FindPreparedCheckoutSettlementAsync(command, actorId, shiftId);
    }

    private sealed class MutableLicense(LicenseStatus status) : ILicenseStatusSource
    {
        public LicenseStatus Status { get; set; } = status;
        public event Action? LicenseChanged { add { } remove { } }
        public Task<LicenseStatus> GetLicenseStatusAsync(CancellationToken cancellationToken = default) => Task.FromResult(Status);
    }

    private sealed class Run(ConfiguredLanClient client, LanClientPosSession session, CheckoutClientSecureStorage storage,
        FakeReleaseStore release, Cart cart, LanCheckoutGateway gateway) : IDisposable
    {
        public CheckoutClientSecureStorage Storage => storage;
        public FakeReleaseStore Release => release;
        public Cart Cart => cart;
        public LanCheckoutGateway Gateway => gateway;
        public Guid StoredPrepareCommandId()
        {
            using var json = System.Text.Json.JsonDocument.Parse(storage.Values[ConfiguredLanClient.CheckoutPrepareIntentKey]);
            return json.RootElement.GetProperty("command").GetProperty("commandId").GetGuid();
        }
        public void Dispose() { session.Dispose(); client.Dispose(); }
    }

    private sealed class Fixture : IDisposable
    {
        public required string Root { get; init; }
        public required string Database { get; init; }
        public required SqliteUserStore Users { get; init; }
        public required SqliteWorkSessionStore Shifts { get; init; }
        public required LanSessionRegistry Registry { get; init; }
        public required MutableLicense License { get; init; }
        public required SqliteOpenBillStore Store { get; init; }
        public required SqliteOrderStore Orders { get; init; }
        public required string BillId { get; init; }
        public required string OrderCode { get; init; }
        public required int Revision { get; init; }
        public ToggleStores? Stores { get; private set; }
        public LanServerHost Host { get; private set; } = null!;

        public static async Task<Fixture> CreateAsync(bool stores = true)
        {
            var root = Path.Combine(Path.GetTempPath(), "pos-pinned-checkout-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            var database = Path.Combine(root, "pos.db3");
            var users = new SqliteUserStore(database);
            var shifts = new SqliteWorkSessionStore(database);
            var hasher = new Pbkdf2PasswordHasher();
            var now = DateTimeOffset.UtcNow;
            var claims = PermissionClaimCatalog.EveryPermission;
            Assert.True(await users.TryCreateFirstAsync(new UserAccount("admin", "admin", "ADMIN", "Admin",
                UserRole.Administrator, hasher.Hash("password"), claims, true, now, now)));
            await shifts.SaveAsync(NewShift("shift", "admin"));
            await new SqliteProductStore(database).SaveAsync(new("tea", "Tea", 20000m, "Drinks"));
            var store = new SqliteOpenBillStore(database);
            var draft = await store.SaveDraftBillAsync(new(Guid.NewGuid(), [new("tea", 1, [], "")]), "admin", "shift");
            Assert.Equal(LanDraftBillOutcome.Applied, draft.Outcome);
            var orders = new SqliteOrderStore(database);
            var f = new Fixture
            {
                Root = root, Database = database, Users = users, Shifts = shifts, Registry = new(users, shifts, hasher),
                License = new(new(LicenseState.Active, now, now.AddDays(30), 30, "active", LicensedModules: [LicenseModules.Sales, LicenseModules.Tables])),
                Store = store, Orders = orders, BillId = draft.BillId!, OrderCode = draft.OrderCode!, Revision = draft.Revision!.Value
            };
            f.Stores = stores ? new ToggleStores(store, orders) : null;
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            f.Host = new(f.Registry, f.License, root, ["--lan-listen=127.0.0.1", $"--lan-port={port}"],
                openBills: store, releasePayments: store, checkoutPreparation: f.Stores, preparedSettlement: f.Stores);
            await f.Host.StartAsync();
            return f;
        }

        public async Task<LanPinnedClient> LoginAsync()
        {
            var client = new LanPinnedClient(Host.Origin, Host.CertificateSha256!);
            Assert.True(await client.LoginAsync("admin", "password"));
            return client;
        }

        public LanPrepareCheckoutCommand PrepareCommand() => new(PrepareId, BillId, Revision);
        private Guid PrepareId { get; } = Guid.NewGuid();

        public LanSettlePreparedCheckoutCommand SettleCommand(LanCheckoutPreparationResult prepared, LanCheckoutTender tender, bool confirmed = false) =>
            new(Guid.NewGuid(), BillId, prepared.BillRevision!.Value, prepared.Session!.Id, prepared.Session.Version, tender,
                ConfirmedIndependentEdc: confirmed);

        public async Task<Run> NewRunAsync(CheckoutClientSecureStorage? storage = null, Cart? existing = null)
        {
            storage ??= new CheckoutClientSecureStorage([]);
            var client = new ConfiguredLanClient(["app", $"--lan-server={Host.Origin}", $"--lan-cert-sha256={Host.CertificateSha256}"], storage);
            var session = new LanClientPosSession(client);
            Assert.True((await session.LoginAsync("admin", "password")).Success);
            var cart = existing;
            if (cart is null)
            {
                cart = new Cart();
                var snapshot = (await client.SalesBillSnapshotAsync(BillId))!;
                cart.LoadBill(snapshot.RestoreBill());
            }
            var release = new FakeReleaseStore([]);
            return new Run(client, session, storage, release, cart, new LanCheckoutGateway(client, client, client, release, session));
        }

        public int Rows(string table)
        {
            using var db = new SQLiteConnection(Database);
            return db.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=?", table) == 0
                ? 0 : db.ExecuteScalar<int>($"SELECT COUNT(*) FROM {table}");
        }

        public void Dispose()
        {
            Host?.Dispose();
            try { Directory.Delete(Root, true); } catch (IOException) { }
        }
    }
}