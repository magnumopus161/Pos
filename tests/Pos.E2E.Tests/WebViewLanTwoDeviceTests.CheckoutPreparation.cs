using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.E2E.Tests;

// Feature-level native Server + Client boundary, NOT shared Checkout UI parity or settlement.
// Raw uses DraftNativeFixture's certificate pin and fresh bearer; no Client API adapter is needed.
public sealed partial class WebViewLanTwoDeviceTests
{
    private const string PreparationRoute = "api/v1/payments/session/prepare";
    private const string PreparationReceiptRoute = PreparationRoute + "/receipt";
    private static readonly JsonSerializerOptions PreparationJson = new(JsonSerializerDefaults.Web);

    [TestCase(false)]
    [TestCase(true)]
    [Category("LanCheckoutPreparation")]
    public async Task Windows_checkout_preparation_authoritative_draft_locks_replays_and_restarts(bool dineIn)
    {
        await using var f = await DraftNativeFixture.CreateAsync();
        var command = await PreparationIntentAsync(f, dineIn);
        var before = PreparationState(f);
        using (var receipt = await f.Raw.PostAsJsonAsync(PreparationReceiptRoute, command))
            Assert.That(receipt.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(PreparationState(f), Is.EqualTo(before));
        Assert.That(PreparationLedgerExists(f), Is.False, "Lookup must not initialize the lazy preparation ledger.");

        var applied = await PreparationResultAsync(f, PreparationRoute, command);
        Assert.That(applied.Outcome, Is.EqualTo(LanCheckoutPreparationOutcome.Applied));
        await AssertPreparedAsync(f, command, applied);
        var committed = PreparationState(f);
        var replay = applied with { Outcome = LanCheckoutPreparationOutcome.Replayed };
        Assert.That(await PreparationResultAsync(f, PreparationRoute, command), Is.EqualTo(replay));
        Assert.That(PreparationState(f), Is.EqualTo(committed));

        // Current configuration is not an authority to rewrite the immutable receipt.
        using (var db = new SQLiteConnection(f.Database))
            db.Execute("INSERT OR REPLACE INTO settings(Key,TextValue) VALUES('payment-settings',?)",
                JsonSerializer.Serialize(new PaymentSettings(CashEnabled: false, CardEnabled: true)));
        await f.RestartBothAsync();
        Assert.That(await PreparationResultAsync(f, PreparationReceiptRoute, command), Is.EqualTo(replay));
        Assert.That(await PreparationResultAsync(f, PreparationRoute, command), Is.EqualTo(replay));
        await AssertPreparedAsync(f, command, replay);
        Assert.That(PreparationState(f), Is.EqualTo(committed));
    }

    [Test]
    [Category("LanCheckoutPreparation")]
    public async Task Windows_coupon_reservation_is_consumed_by_settlement_and_receipt_replays_after_restart()
    {
        await using var f = await DraftNativeFixture.CreateAsync();
        var now = DateTimeOffset.UtcNow;
        await new SqliteCouponStore(f.Database).SaveAsync(new Coupon("e2e-coupon", "SAVE20", "Coupon 20%",
            PriceAdjustmentKind.Percentage, 20m, now.AddHours(-1), now.AddHours(1), IsActive: true, UsageLimit: 1));
        var intent = (await f.IntentAsync(false)) with { CouponId = "e2e-coupon" };
        var saved = (await f.Api.SaveDraftBillAsync(intent))!;
        Assert.That(saved.Outcome, Is.EqualTo(LanDraftBillOutcome.Applied));
        Assert.That(saved.Total, Is.EqualTo(43_200m));
        var bill = (await new SqliteOpenBillStore(f.Database).FindAsync(saved.BillId!))!;
        var prepare = new LanPrepareCheckoutCommand(Guid.NewGuid(), bill.Id, bill.Revision);
        var prepared = await PreparationResultAsync(f, PreparationRoute, prepare);
        Assert.That(prepared.Outcome, Is.EqualTo(LanCheckoutPreparationOutcome.Applied));
        using (var db = new SQLiteConnection(f.Database, SQLiteOpenFlags.ReadOnly))
        {
            Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM coupon_reservations WHERE PaymentSessionId=? AND Status=?",
                prepared.Session!.Id, (int)CouponReservationStatus.Reserved), Is.EqualTo(1));
            Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM discount_audit_events WHERE Action='CouponReserve'"), Is.EqualTo(1));
        }
        var session = prepared.Session!;
        var settle = new LanSettlePreparedCheckoutCommand(Guid.NewGuid(), bill.Id, prepared.BillRevision!.Value,
            session.Id, session.Version, new(session.Total, session.Total, 0m, null));
        var settled = await f.Api.SettlePreparedCheckoutAsync(settle);
        Assert.That(settled?.Outcome, Is.EqualTo(LanCashPaymentOutcome.Applied));
        using (var db = new SQLiteConnection(f.Database, SQLiteOpenFlags.ReadOnly))
        {
            Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM coupon_consumptions WHERE OrderCode=?", settled!.OrderCode), Is.EqualTo(1));
            Assert.That(db.ExecuteScalar<int>("SELECT Status FROM coupon_reservations WHERE PaymentSessionId=?", session.Id),
                Is.EqualTo((int)CouponReservationStatus.Consumed));
            Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM discount_audit_events WHERE Action='CouponConsume'"), Is.EqualTo(1));
        }
        await f.RestartBothAsync();
        Assert.That((await f.Api.FindPreparedCheckoutSettlementAsync(settle))?.Outcome, Is.EqualTo(LanCashPaymentOutcome.Replayed));
    }

    [Test]
    [Category("LanCheckoutPreparation")]
    public async Task Windows_coupon_reservation_requires_current_promotions_module_but_exact_receipts_replay()
    {
        using var signer = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        await using var f = await DraftNativeFixture.CreateAsync(new Dictionary<string, string>
        { ["POS_LICENSE_PUBLIC_KEY_PEM"] = signer.ExportSubjectPublicKeyInfoPem() });
        var now = DateTimeOffset.UtcNow;
        var coupons = new SqliteCouponStore(f.Database);
        await coupons.SaveAsync(new Coupon("licensed-coupon", "LICENSED", "Licensed coupon",
            PriceAdjustmentKind.Percentage, 10m, now.AddHours(-1), now.AddHours(1), IsActive: true));
        await coupons.SaveAsync(new Coupon("denied-coupon", "DENIED", "Denied coupon",
            PriceAdjustmentKind.Percentage, 10m, now.AddHours(-1), now.AddHours(1), IsActive: true));

        var licensedDraft = await f.Api.SaveDraftBillAsync((await f.IntentAsync(false)) with { CouponId = "licensed-coupon" });
        var deniedDraft = await f.Api.SaveDraftBillAsync((await f.IntentAsync(false)) with { CouponId = "denied-coupon" });
        Assert.That(licensedDraft?.Outcome, Is.EqualTo(LanDraftBillOutcome.Applied));
        Assert.That(deniedDraft?.Outcome, Is.EqualTo(LanDraftBillOutcome.Applied));
        var licensedBill = (await new SqliteOpenBillStore(f.Database).FindAsync(licensedDraft!.BillId!))!;
        var deniedBill = (await new SqliteOpenBillStore(f.Database).FindAsync(deniedDraft!.BillId!))!;
        var licensedPrepare = new LanPrepareCheckoutCommand(Guid.NewGuid(), licensedBill.Id, licensedBill.Revision);
        var deniedPrepare = new LanPrepareCheckoutCommand(Guid.NewGuid(), deniedBill.Id, deniedBill.Revision);
        var prepared = await PreparationResultAsync(f, PreparationRoute, licensedPrepare);
        Assert.That(prepared.Outcome, Is.EqualTo(LanCheckoutPreparationOutcome.Applied));
        Assert.That(prepared.Session, Is.Not.Null);

        var entitlement = new LicenseEntitlement("draft-coupon-prepare-module", "Sales and tables",
            now.AddDays(-1), now.AddDays(30), 14,
            Modules: [LicenseModules.Sales, LicenseModules.Tables, LicenseModules.Reports],
            LastPaidOrderReference: "SYNTHETIC-COUPON-PREPARE");
        await f.ImportLicenseAsync(entitlement, signer, "draft-coupon-prepare-module");

        var beforeReplay = PreparationState(f);
        var replay = await PreparationResultAsync(f, PreparationRoute, licensedPrepare);
        Assert.That(replay.Outcome, Is.EqualTo(LanCheckoutPreparationOutcome.Replayed));
        Assert.That(replay.Session?.Id, Is.EqualTo(prepared.Session!.Id));
        Assert.That(PreparationState(f), Is.EqualTo(beforeReplay));

        var beforeDenied = PreparationState(f);
        var denied = await PreparationResultAsync(f, PreparationRoute, deniedPrepare, HttpStatusCode.BadRequest);
        Assert.That(denied.Outcome, Is.EqualTo(LanCheckoutPreparationOutcome.Invalid));
        Assert.That(PreparationState(f), Is.EqualTo(beforeDenied));
        using (var db = new SQLiteConnection(f.Database, SQLiteOpenFlags.ReadOnly))
        {
            Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM coupon_reservations"), Is.EqualTo(1));
            Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM payment_sessions"), Is.EqualTo(1));
        }

        // Existing funded checkout remains settleable after Promotions expires; only new reservations are denied.
        var session = prepared.Session!;
        var settle = new LanSettlePreparedCheckoutCommand(Guid.NewGuid(), licensedBill.Id, prepared.BillRevision!.Value,
            session.Id, session.Version, new(session.Total, session.Total, 0m, null));
        var settled = await f.Api.SettlePreparedCheckoutAsync(settle);
        Assert.That(settled?.Outcome, Is.EqualTo(LanCashPaymentOutcome.Applied));
        using var afterSettlement = new SQLiteConnection(f.Database, SQLiteOpenFlags.ReadOnly);
        Assert.That(afterSettlement.ExecuteScalar<int>("SELECT COUNT(*) FROM coupon_consumptions WHERE OrderCode=?", settled!.OrderCode), Is.EqualTo(1));
        Assert.That(afterSettlement.ExecuteScalar<int>("SELECT Status FROM coupon_reservations WHERE PaymentSessionId=?", session.Id),
            Is.EqualTo((int)CouponReservationStatus.Consumed));
    }

    [Test]
    [Category("LanCheckoutPreparation")]
    public async Task Windows_loyalty_redemption_is_reserved_atomically_by_server_and_commits_once()
    {
        using var signer = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        await using var f = await DraftNativeFixture.CreateAsync(new Dictionary<string, string>
            { ["POS_LICENSE_PUBLIC_KEY_PEM"] = signer.ExportSubjectPublicKeyInfoPem() });
        const string customerId = "e2e-member";
        var now = DateTimeOffset.UtcNow;
        var code = await new SqliteOrderStore(f.Database).NextCodeAsync();
        var actor = (await ((IUserStore)new SqliteUserStore(f.Database)).FindByIdAsync(f.Actor.UserId))!;
        await new SqliteCustomerStore(f.Database).SaveAsync(new Customer(customerId, "0912345678", "LAN Loyalty", "Silver"));
        var policy = new LoyaltyPolicy(RedemptionVndPerPoint: 1_000m);
        await new SqliteSettingsStore(f.Database).SetLoyaltyPolicyAsync(policy);
        var ledger = new SqliteLoyaltyLedger(f.Database);
        await ledger.AdjustAsync(customerId, 100, "E2E seed", actor, f.Actor.WorkSessionId!, "e2e-loyalty-seed", now);
        var intent = (await f.IntentAsync(false)) with { RequestedOrderCode = code, CustomerId = customerId, LoyaltyPoints = 5 };

        var saved = (await f.Api.SaveDraftBillAsync(intent))!;

        Assert.That(saved.Outcome, Is.EqualTo(LanDraftBillOutcome.Applied));
        Assert.That(saved.OrderCode, Is.EqualTo(code));
        Assert.That(saved.Total, Is.EqualTo(48_600m));
        var bill = (await new SqliteOpenBillStore(f.Database).FindAsync(saved.BillId!))!;
        Assert.That(bill.RestoreCart().CustomerSnapshot?.Id, Is.EqualTo(customerId));
        Assert.That(bill.RestoreCart().Adjustments.Single().Amount, Is.EqualTo(5_000m));
        var draftReservations = (await ledger.EntriesAsync(customerId)).Where(entry => entry.Type == LoyaltyLedgerEntryType.Reserve).ToArray();
        Assert.That(draftReservations, Has.Length.EqualTo(1));
        var draftReservation = draftReservations[0];
        Assert.That(draftReservation.OrderId, Is.EqualTo(code));
        Assert.That(draftReservation.ActorId, Is.EqualTo(f.Actor.UserId));
        Assert.That(draftReservation.WorkSessionId, Is.EqualTo(f.Actor.WorkSessionId));
        var prepare = new LanPrepareCheckoutCommand(Guid.NewGuid(), bill.Id, bill.Revision);
        var prepared = await PreparationResultAsync(f, PreparationRoute, prepare);
        Assert.That(prepared.Outcome, Is.EqualTo(LanCheckoutPreparationOutcome.Applied));
        var noLoyalty = new LicenseEntitlement("draft-loyalty-settlement-module", "Sales without loyalty",
            now.AddDays(-1), now.AddDays(30), 14,
            Modules: [LicenseModules.Sales, LicenseModules.Tables, LicenseModules.Reports],
            LastPaidOrderReference: "SYNTHETIC-LOYALTY-SETTLEMENT");
        await f.ImportLicenseAsync(noLoyalty, signer, "draft-loyalty-settlement-module");
        var session = prepared.Session!;
        var settle = new LanSettlePreparedCheckoutCommand(Guid.NewGuid(), bill.Id, prepared.BillRevision!.Value,
            session.Id, session.Version, new(session.Total, session.Total, 0m, null));
        var settled = await f.Api.SettlePreparedCheckoutAsync(settle);
        Assert.That(settled?.Outcome, Is.EqualTo(LanCashPaymentOutcome.Applied));
        using (var db = new SQLiteConnection(f.Database, SQLiteOpenFlags.ReadOnly))
        {
            Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM loyalty_ledger_entries WHERE OrderId=? AND Type=?",
                code, (int)LoyaltyLedgerEntryType.Redeem), Is.EqualTo(1));
            Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM loyalty_ledger_entries WHERE OrderId=? AND Type=?",
                code, (int)LoyaltyLedgerEntryType.Earn), Is.EqualTo(0)); // new earning is not entitled after module removal
            Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM discount_audit_events WHERE Action IN ('LoyaltyApply','LoyaltyRedeem')"), Is.EqualTo(2));
        }
        await f.RestartBothAsync();
        Assert.That((await f.Api.FindPreparedCheckoutSettlementAsync(settle))?.Outcome, Is.EqualTo(LanCashPaymentOutcome.Replayed));
    }

    [Test]
    [Category("LanCheckoutPreparation")]
    public async Task Windows_inventory_shortage_refuses_preparation_without_payment_state()
    {
        await using var f = await DraftNativeFixture.CreateAsync();
        var inventory = new SqliteInventoryStore(f.Database);
        await inventory.SaveIngredientAsync(new Ingredient("e2e-flour", "Flour", "g", "Dry", 0m));
        await inventory.SaveRecipeAsync(new RecipeItem("e2e-tea-recipe", RecipeTargetType.Product, "draft-tea", "e2e-flour", 1m));
        await new SqliteSettingsStore(f.Database).SetFeatureToggleSettingsAsync(
            new FeatureToggleSettings(InventoryEnabled: true, RecipeEnabled: true));
        var draft = await f.IntentAsync(false);
        var saved = (await f.Api.SaveDraftBillAsync(draft))!;
        Assert.That(saved.Outcome, Is.EqualTo(LanDraftBillOutcome.Applied));
        var bill = (await new SqliteOpenBillStore(f.Database).FindAsync(saved.BillId!))!;
        var prepare = new LanPrepareCheckoutCommand(Guid.NewGuid(), bill.Id, bill.Revision);
        var before = PreparationState(f);

        using var response = await f.Raw.PostAsJsonAsync(PreparationRoute, prepare);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(PreparationState(f), Is.EqualTo(before));
        Assert.That((await new SqliteOpenBillStore(f.Database).FindAsync(bill.Id))!.State, Is.EqualTo(OpenBillState.Open));
        Assert.That((await inventory.StockAsync()).Single(x => x.Ingredient.Id == "e2e-flour").OnHand, Is.Zero);
    }

    [Test]
    [Category("LanCheckoutPreparation")]
    public async Task Windows_inventory_preflight_does_not_deduct_until_settlement_and_replay_does_not_deduct_twice()
    {
        await using var f = await DraftNativeFixture.CreateAsync();
        var inventory = new SqliteInventoryStore(f.Database);
        await inventory.SaveIngredientAsync(new Ingredient("e2e-flour", "Flour", "g", "Dry", 0m));
        await inventory.SaveRecipeAsync(new RecipeItem("e2e-tea-recipe", RecipeTargetType.Product, "draft-tea", "e2e-flour", 1m));
        await inventory.AddMovementAsync(new InventoryMovement("e2e-seed", "e2e-flour", InventoryMovementType.Receive,
            10m, 100m, "E2E seed", null, null, f.Actor.UserId, f.Actor.WorkSessionId, "e2e-seed-stock", DateTimeOffset.UtcNow));
        await new SqliteSettingsStore(f.Database).SetFeatureToggleSettingsAsync(
            new FeatureToggleSettings(InventoryEnabled: true, RecipeEnabled: true));
        var draft = await f.IntentAsync(false);
        var saved = (await f.Api.SaveDraftBillAsync(draft))!;
        Assert.That(saved.Outcome, Is.EqualTo(LanDraftBillOutcome.Applied));
        var bill = (await new SqliteOpenBillStore(f.Database).FindAsync(saved.BillId!))!;
        var prepare = new LanPrepareCheckoutCommand(Guid.NewGuid(), bill.Id, bill.Revision);
        var prepared = await PreparationResultAsync(f, PreparationRoute, prepare);
        Assert.That(prepared.Outcome, Is.EqualTo(LanCheckoutPreparationOutcome.Applied));
        Assert.That((await inventory.StockAsync()).Single(x => x.Ingredient.Id == "e2e-flour").OnHand, Is.EqualTo(10m));

        var session = prepared.Session!;
        var settle = new LanSettlePreparedCheckoutCommand(Guid.NewGuid(), bill.Id, prepared.BillRevision!.Value,
            session.Id, session.Version, new(session.Total, session.Total, 0m, null));
        var settled = await f.Api.SettlePreparedCheckoutAsync(settle);
        Assert.That(settled?.Outcome, Is.EqualTo(LanCashPaymentOutcome.Applied));
        Assert.That((await inventory.StockAsync()).Single(x => x.Ingredient.Id == "e2e-flour").OnHand, Is.EqualTo(8m));
        Assert.That((await inventory.MovementsAsync("e2e-flour")).Count(x => x.Type == InventoryMovementType.Sale), Is.EqualTo(1));
        await f.RestartBothAsync();
        Assert.That((await f.Api.FindPreparedCheckoutSettlementAsync(settle))?.Outcome, Is.EqualTo(LanCashPaymentOutcome.Replayed));
        Assert.That((await inventory.StockAsync()).Single(x => x.Ingredient.Id == "e2e-flour").OnHand, Is.EqualTo(8m));
        Assert.That((await inventory.MovementsAsync("e2e-flour")).Count(x => x.Type == InventoryMovementType.Sale), Is.EqualTo(1));
    }

    [Test]
    [Category("LanCheckoutPreparation")]
    public async Task Windows_checkout_preparation_discarded_response_recovers_exact_receipt_after_both_restarts()
    {
        await using var f = await DraftNativeFixture.CreateAsync();
        var command = await PreparationIntentAsync(f, true); // freeze this entire command, including UUID
        // Deliberately discard the body after observing HTTP 200. This is NOT an actual network drop,
        // timeout, lost-response fault injection, or durable Client UI intent-store coverage.
        using (var response = await f.Raw.PostAsJsonAsync(PreparationRoute, command))
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var committed = PreparationState(f);
        await f.RestartBothAsync();
        var recovered = await PreparationResultAsync(f, PreparationReceiptRoute, command);
        Assert.That(recovered.Outcome, Is.EqualTo(LanCheckoutPreparationOutcome.Replayed));
        await AssertPreparedAsync(f, command, recovered);
        Assert.That(PreparationState(f), Is.EqualTo(committed));
        Assert.That(await PreparationResultAsync(f, PreparationRoute, command), Is.EqualTo(recovered));
        Assert.That(PreparationState(f), Is.EqualTo(committed));
    }

    [Test]
    [Category("LanCheckoutPreparation")]
    public async Task Windows_checkout_preparation_invalid_bounds_and_body_never_mutate_or_initialize_receipt()
    {
        await using var f = await DraftNativeFixture.CreateAsync();
        var command = await PreparationIntentAsync(f, false);
        var before = PreparationState(f);
        foreach (var route in new[] { PreparationRoute, PreparationReceiptRoute })
        {
            foreach (var invalid in new[]
            {
                command with { CommandId = Guid.Empty }, command with { BillId = "" },
                command with { BillId = " bill" }, command with { BillId = "bill\u0001" },
                command with { BillId = new string('b', 129) }, command with { ExpectedBillRevision = 0 },
                command with { ExpectedBillRevision = -1 }, command with { ExpectedBillRevision = int.MaxValue },
                command with { ExpectedTableId = "draft-table" }, command with { ExpectedTableRevision = "revision" },
                command with { ExpectedTableId = "draft-table", ExpectedTableRevision = " " },
                command with { ExpectedTableId = "draft-table", ExpectedTableRevision = new string('r', 129) }
            })
            {
                using var response = await f.Raw.PostAsJsonAsync(route, invalid);
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            }
            foreach (var body in new[] { "null", "{", "[]", "{}", "{\"commandId\":\"not-a-guid\"}", JsonSerializer.Serialize(command).PadRight(4097) })
            {
                using var response = await f.Raw.PostAsync(route, new StringContent(body, Encoding.UTF8, "application/json"));
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            }
        }
        Assert.That(PreparationState(f), Is.EqualTo(before));
        Assert.That(PreparationLedgerExists(f), Is.False);
        var maximum = command with { BillId = new string('b', 128), ExpectedBillRevision = int.MaxValue - 1,
            ExpectedTableId = new string('t', 128), ExpectedTableRevision = new string('r', 128) };
        using (var response = await f.Raw.PostAsJsonAsync(PreparationRoute, maximum))
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(PreparationState(f), Is.EqualTo(before));
        using (var response = await f.Raw.PostAsync(PreparationRoute,
            new StringContent(JsonSerializer.Serialize(command).PadRight(4096), Encoding.UTF8, "application/json")))
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    [Category("LanCheckoutPreparation")]
    public async Task Windows_checkout_preparation_changed_same_UUID_never_replaces_original_receipt()
    {
        await using var f = await DraftNativeFixture.CreateAsync();
        var command = await PreparationIntentAsync(f, false);
        var applied = await PreparationResultAsync(f, PreparationRoute, command);
        var before = PreparationState(f);
        var changed = command with { ExpectedBillRevision = command.ExpectedBillRevision + 1 };
        var conflict = await PreparationResultAsync(f, PreparationRoute, changed, HttpStatusCode.Conflict);
        Assert.That(conflict.Outcome, Is.EqualTo(LanCheckoutPreparationOutcome.ChangedIntent));
        using (var response = await f.Raw.PostAsJsonAsync(PreparationReceiptRoute, changed))
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await PreparationResultAsync(f, PreparationReceiptRoute, command),
            Is.EqualTo(applied with { Outcome = LanCheckoutPreparationOutcome.Replayed }));
        Assert.That(PreparationState(f), Is.EqualTo(before));
    }

    [TestCase("anonymous")]
    [TestCase("permission")]
    [TestCase("shift")]
    [Category("LanCheckoutPreparation")]
    public async Task Windows_checkout_preparation_and_receipt_require_fresh_authorization(string denial)
    {
        await using var f = await DraftNativeFixture.CreateAsync();
        var command = await PreparationIntentAsync(f, false);
        var applied = await PreparationResultAsync(f, PreparationRoute, command);
        if (denial == "anonymous") f.Raw.DefaultRequestHeaders.Authorization = null;
        if (denial == "permission") await f.LoginWithoutSalesAsync();
        if (denial == "shift") await new SqliteWorkSessionStore(f.Database)
            .MarkClosedAsync(f.Actor.WorkSessionId!, DateTimeOffset.UtcNow, f.Actor.UserId);
        // Snapshot AFTER switching the actor. Creating the denied staff member legitimately records that shift's own
        // opening-cash row; the assertion below is about the two denied requests, which must change nothing.
        var before = PreparationState(f);
        foreach (var route in new[] { PreparationRoute, PreparationReceiptRoute })
        {
            using var response = await f.Raw.PostAsJsonAsync(route, command);
            Assert.That(response.StatusCode, Is.EqualTo(denial == "shift" ? HttpStatusCode.Forbidden : HttpStatusCode.Unauthorized));
        }
        Assert.That(PreparationState(f), Is.EqualTo(before), MovementDiagnostics(f));
        await AssertPreparedAsync(f, command, applied);
    }

    /// <summary>Names every drawer movement so a state difference can be attributed instead of guessed at.</summary>
    private static string MovementDiagnostics(DraftNativeFixture f)
    {
        using var db = new SQLiteConnection(f.Database, SQLiteOpenFlags.ReadOnly);
        if (!PreparationTableExists(db, "cash_movements")) return "cash_movements: absent";
        var rows = db.Query<CashMovementDiagnostic>(
            "SELECT Type, Amount, OrderCode, ActorId, WorkSessionId, IdempotencyKey FROM cash_movements ORDER BY CreatedAt");
        return "cash_movements: " + string.Join(" | ", rows.Select(row =>
            $"type={row.Type} amount={row.Amount} order={row.OrderCode ?? "-"} actor={row.ActorId} shift={row.WorkSessionId} key={row.IdempotencyKey ?? "-"}"));
    }

    private sealed class CashMovementDiagnostic
    {
        public int Type { get; set; }
        public decimal Amount { get; set; }
        public string? OrderCode { get; set; }
        public string ActorId { get; set; } = "";
        public string WorkSessionId { get; set; } = "";
        public string? IdempotencyKey { get; set; }
    }

    [Test]
    [Category("LanCheckoutPreparation")]
    public async Task Windows_checkout_preparation_stale_bill_and_table_CAS_preserve_open_draft()
    {
        await using var f = await DraftNativeFixture.CreateAsync();
        var command = await PreparationIntentAsync(f, true);
        var before = PreparationState(f);
        foreach (var stale in new[] { command with { ExpectedBillRevision = command.ExpectedBillRevision + 1 },
            command with { ExpectedTableRevision = "stale-table-revision" } })
        {
            Assert.That((await PreparationResultAsync(f, PreparationRoute, stale, HttpStatusCode.Conflict)).Outcome,
                Is.EqualTo(LanCheckoutPreparationOutcome.Conflict));
            using var receipt = await f.Raw.PostAsJsonAsync(PreparationReceiptRoute, stale);
            Assert.That(receipt.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(PreparationState(f), Is.EqualTo(before));
        }
        var bill = (await new SqliteOpenBillStore(f.Database).FindAsync(command.BillId))!;
        Assert.That(bill.State, Is.EqualTo(OpenBillState.Open));
        Assert.That((await new SqliteDiningTableStore(f.Database).TablesAsync()).Single(t => t.Id == command.ExpectedTableId).Status,
            Is.EqualTo(DiningTableStatus.Occupied));
        await AssertPreparedAsync(f, command, await PreparationResultAsync(f, PreparationRoute, command));
    }

    [TestCase(false)]
    [TestCase(true)]
    [Category("LanCheckoutPreparation")]
    public async Task Windows_checkout_preparation_concurrent_same_or_competing_commands_commit_once(bool compete)
    {
        await using var f = await DraftNativeFixture.CreateAsync();
        var command = await PreparationIntentAsync(f, true);
        var other = compete ? command with { CommandId = Guid.NewGuid() } : command;
        // Which of two overlapping requests wins is not defined, so only the outcome contract is asserted when they
        // compete; an exact replay (same command) must answer OK for both.
        var expectedStatus = compete ? (HttpStatusCode?)null : HttpStatusCode.OK;
        // Independent HTTP requests overlap against the real native Server's transaction boundary.
        var results = await Task.WhenAll(
            PreparationResultAsync(f, PreparationRoute, command, expectedStatus),
            PreparationResultAsync(f, PreparationRoute, other, expectedStatus));
        Assert.That(results.Count(r => r.Outcome == LanCheckoutPreparationOutcome.Applied), Is.EqualTo(1));
        Assert.That(results.Count(r => r.Outcome == (compete ? LanCheckoutPreparationOutcome.Conflict : LanCheckoutPreparationOutcome.Replayed)), Is.EqualTo(1));
        var winner = results.Single(r => r.Outcome == LanCheckoutPreparationOutcome.Applied);
        var winningCommand = results[0].Outcome == LanCheckoutPreparationOutcome.Applied ? command : other;
        await AssertPreparedAsync(f, winningCommand, winner);
        var before = PreparationState(f);
        Assert.That(await PreparationResultAsync(f, PreparationReceiptRoute, winningCommand),
            Is.EqualTo(winner with { Outcome = LanCheckoutPreparationOutcome.Replayed }));
        if (compete)
        {
            using var missing = await f.Raw.PostAsJsonAsync(PreparationReceiptRoute,
                winningCommand.CommandId == command.CommandId ? other : command);
            Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        }
        Assert.That(PreparationState(f), Is.EqualTo(before));
    }

    [Test]
    [Category("LanCheckoutPreparation")]
    public async Task Windows_checkout_preparation_safe_capabilities_no_secrets_and_old_tender_cannot_settle()
    {
        await using var f = await DraftNativeFixture.CreateAsync();
        var command = await PreparationIntentAsync(f, false);
        using (var db = new SQLiteConnection(f.Database))
            db.Execute("INSERT OR REPLACE INTO settings(Key,TextValue) VALUES('payment-settings',?)",
                JsonSerializer.Serialize(new PaymentSettings(ProviderApiTokenReference: "synthetic-private-token",
                    QrMerchantAccount: "synthetic-private-account", ProviderWebhookSecretReference: "synthetic-private-webhook")));
        using var response = await f.Raw.PostAsJsonAsync(PreparationRoute, new
        {
            command.CommandId, command.BillId, command.ExpectedBillRevision,
            total = 1, actorId = "spoof-actor", shiftId = "spoof-shift",
            paymentSettings = new { apiKey = "spoof-secret" }, session = new { paid = 54000 }
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var body = await response.Content.ReadAsStringAsync();
        foreach (var forbidden in new[] { "synthetic-private", "spoof-", "provider", "apiKey", "paymentSettings", "cashierId", "workSessionId", "attempts", "lines" })
            Assert.That(body, Does.Not.Contain(forbidden).IgnoreCase);
        var prepared = JsonSerializer.Deserialize<LanCheckoutPreparationResult>(body, PreparationJson)!;
        Assert.That(prepared.Capabilities!.CashEnabled, Is.True);
        Assert.That(prepared.Capabilities.CardEnabled, Is.True);
        Assert.That(prepared.Capabilities.QrEnabled, Is.False);
        Assert.That(prepared.Capabilities.SplitCashQrEnabled, Is.False);
        await AssertPreparedAsync(f, command, prepared);
        var before = PreparationState(f);
        var cash = await f.Api.PayCashAsync(new(Guid.NewGuid(), command.BillId, prepared.BillRevision!.Value, 54000m));
        Assert.That(cash?.Outcome, Is.EqualTo(LanCashPaymentOutcome.Conflict));
        // The legacy route is the independent-EDC/cash split path: it requires a card allocation and the explicit
        // operator confirmation. Such a tender must still refuse a session the shared checkout already prepared.
        var tenderCommand = new LanCheckoutPaymentCommand(Guid.NewGuid(), command.BillId, prepared.BillRevision.Value,
            new LanCheckoutTender(0m, 0m, 54000m, "EDC-REF-1"), ConfirmedIndependentEdc: true);
        using (var tenderResponse = await f.Raw.PostAsJsonAsync("/api/v1/payments/checkout", tenderCommand))
        {
            var tenderBody = await tenderResponse.Content.ReadAsStringAsync();
            Assert.That(tenderResponse.StatusCode, Is.EqualTo(HttpStatusCode.Conflict), $"legacy tender answered {tenderResponse.StatusCode}: {tenderBody}");
            Assert.That(JsonSerializer.Deserialize<LanCashPaymentResult>(tenderBody, PreparationJson)!.Outcome,
                Is.EqualTo(LanCashPaymentOutcome.Conflict));
        }
        // A tender with no card allocation and no confirmation is malformed for this route: refused as invalid,
        // never treated as a settlement attempt.
        using (var malformed = await f.Raw.PostAsJsonAsync("/api/v1/payments/checkout",
            tenderCommand with { CommandId = Guid.NewGuid(), ConfirmedIndependentEdc = false }))
            Assert.That(malformed.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(PreparationState(f), Is.EqualTo(before));
        await AssertPreparedAsync(f, command, prepared);
    }

    private static async Task<LanPrepareCheckoutCommand> PreparationIntentAsync(DraftNativeFixture f, bool dineIn)
    {
        var draft = await f.IntentAsync(dineIn);
        var saved = (await f.Api.SaveDraftBillAsync(draft))!;
        Assert.That(saved.Outcome, Is.EqualTo(LanDraftBillOutcome.Applied));
        await f.AssertCommittedAsync(draft, saved);
        var table = dineIn ? (await f.Api.TablesAsync())!.Tables.Single(t => t.Id == draft.TableId) : null;
        return new(Guid.NewGuid(), saved.BillId!, saved.Revision!.Value, table?.Id, table?.Revision);
    }

    private static async Task<LanCheckoutPreparationResult> PreparationResultAsync(DraftNativeFixture f,
        string route, LanPrepareCheckoutCommand command, HttpStatusCode? expected = HttpStatusCode.OK)
    {
        using var response = await f.Raw.PostAsJsonAsync(route, command);
        if (expected is not null) Assert.That(response.StatusCode, Is.EqualTo(expected.Value));
        else Assert.That(response.StatusCode, Is.AnyOf(HttpStatusCode.OK, HttpStatusCode.Conflict));
        return (await response.Content.ReadFromJsonAsync<LanCheckoutPreparationResult>(PreparationJson))!;
    }

    private static bool PreparationLedgerExists(DraftNativeFixture f)
    {
        using var db = new SQLiteConnection(f.Database, SQLiteOpenFlags.ReadOnly);
        return PreparationTableExists(db, "lan_checkout_preparation_commands");
    }

    private static bool PreparationTableExists(SQLiteConnection db, string table) =>
        db.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=?", table) != 0;

    private static string PreparationState(DraftNativeFixture f)
    {
        using var db = new SQLiteConnection(f.Database, SQLiteOpenFlags.ReadOnly);
        // Hardcoded table allowlist; lazy absent ledgers safely count as zero, never create them.
        var counts = new[] { "open_bills", "open_bill_audit", "lan_bill_events", "lan_workspace_events",
            "lan_draft_bill_commands", "lan_checkout_preparation_commands", "lan_cash_payment_commands",
            "orders", "payment_sessions", "payment_attempt_index", "cash_movements" }
            .Select(t => t + ":" + (PreparationTableExists(db, t) ? db.ExecuteScalar<int>($"SELECT COUNT(*) FROM {t}") : 0));
        var sessions = PreparationTableExists(db, "payment_sessions")
            ? db.ExecuteScalar<string>("SELECT group_concat(SessionJson,'|') FROM (SELECT SessionJson FROM payment_sessions ORDER BY Id)") : "";
        var bills = db.ExecuteScalar<string>("SELECT group_concat(State || ':' || Revision,'|') FROM (SELECT State,Revision FROM open_bills ORDER BY Id)");
        var tables = db.ExecuteScalar<string>("SELECT group_concat(Status || ':' || UpdatedAt || ':' || coalesce(CurrentOrderCode,''),'|') FROM (SELECT Status,UpdatedAt,CurrentOrderCode FROM dining_tables ORDER BY Id)");
        return string.Join(",", counts) + ";" + sessions + ";" + bills + ";" + tables;
    }

    private static async Task AssertPreparedAsync(DraftNativeFixture f, LanPrepareCheckoutCommand command,
        LanCheckoutPreparationResult result)
    {
        Assert.That(result.BillId, Is.EqualTo(command.BillId));
        Assert.That(result.BillRevision, Is.EqualTo(command.ExpectedBillRevision + 1));
        Assert.That(result.TableId, Is.EqualTo(command.ExpectedTableId));
        Assert.That(result.Session, Is.Not.Null);
        Assert.That(result.Session!.Version, Is.EqualTo(1));
        Assert.That(result.Session.Status, Is.EqualTo(PaymentSessionStatus.AwaitingPayment));
        Assert.That(result.Session.Total, Is.EqualTo(54000m));
        Assert.That(result.Session.Paid, Is.Zero);
        Assert.That(result.Session.Remaining, Is.EqualTo(54000m));
        Assert.That(result.Capabilities, Is.Not.Null);
        // The live 200 response advertises the operations the Server can ACTUALLY perform right now: cash follows
        // the shop settings and completion is always possible, while QR stays absent because this fixture mounts no
        // provider adapter. Only the immutable stored receipt keeps the configuration-only projection with every
        // Can* false (asserted on the receipt lookup paths).
        Assert.That(result.Capabilities!.CanAdvanceCash, Is.True);
        Assert.That(result.Capabilities.CanAdvanceCard, Is.EqualTo(result.Capabilities.CardEnabled));
        Assert.That(result.Capabilities.CanCreateQr, Is.False);
        Assert.That(result.Capabilities.CanComplete, Is.True);
        var bill = (await new SqliteOpenBillStore(f.Database).FindAsync(command.BillId))!;
        Assert.That(bill.State, Is.EqualTo(OpenBillState.PaymentInProgress));
        Assert.That(bill.Revision, Is.EqualTo(result.BillRevision));
        Assert.That(bill.OrderCode, Is.EqualTo(result.OrderCode));
        var cart = bill.RestoreCart();
        Assert.That(cart.Total, Is.EqualTo(54000m));
        Assert.That(cart.VatRate, Is.EqualTo(0.08m));
        Assert.That(cart.Lines.Single().UnitPrice, Is.EqualTo(25000m));
        Assert.That(cart.Lines.Single().Quantity, Is.EqualTo(2));
        Assert.That(cart.Lines.Single().Note, Is.EqualTo("ít đá • E2E"));
        Assert.That(cart.Lines.Single().SelectedOptions.Count, Is.EqualTo(1));
        using var db = new SQLiteConnection(f.Database, SQLiteOpenFlags.ReadOnly);
        Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM lan_checkout_preparation_commands WHERE CommandId=? AND ActorId=? AND ShiftId=?",
            command.CommandId.ToString("D"), f.Actor.UserId, f.Actor.WorkSessionId!), Is.EqualTo(1));
        Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM lan_checkout_preparation_commands"), Is.EqualTo(1));
        Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM payment_sessions WHERE Id=? AND OrderCode=?", result.Session.Id, result.OrderCode!), Is.EqualTo(1));
        Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM payment_sessions"), Is.EqualTo(1));
        Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM orders"), Is.Zero);
        Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM open_bill_audit WHERE BillId=? AND ActorId=? AND WorkSessionId=?",
            bill.Id, f.Actor.UserId, f.Actor.WorkSessionId!), Is.EqualTo(2));
        if (command.ExpectedTableId is not null)
        {
            var table = (await new SqliteDiningTableStore(f.Database).TablesAsync()).Single(t => t.Id == command.ExpectedTableId);
            Assert.That(table.Status, Is.EqualTo(DiningTableStatus.AwaitingPayment));
            Assert.That(table.CurrentOrderCode, Is.EqualTo(bill.OrderCode));
            Assert.That(table.UpdatedAt!.Value.ToString("O"), Is.EqualTo(result.TableRevision));
            Assert.That(result.TableRevision, Is.Not.EqualTo(command.ExpectedTableRevision));
        }
        Assert.That(File.Exists(Path.Combine(f.Client.DataDirectory, "pos.db3")), Is.False);
    }
}
