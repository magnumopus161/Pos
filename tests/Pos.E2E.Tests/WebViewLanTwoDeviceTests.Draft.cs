using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
using Pos.Tests;
using SQLite;

namespace Pos.E2E.Tests;

// Native Server + native Client protocol-boundary coverage. Shared OrderScreen/OpenBills UI flows for supported
// pricing/discounts and fail-closed combo/override/kitchen/inventory contexts live in the sibling `*Ui` partials.
// This fixture still does not establish Checkout UI parity or recovery of a Client draft whose POST reply was unobserved.
public sealed partial class WebViewLanTwoDeviceTests
{
    private const string DraftRoute = "api/v1/bills/draft";
    private const string DraftReceiptRoute = DraftRoute + "/receipt";

    [TestCase(false)]
    [TestCase(true)]
    [Category("LanDraftBill")]
    public async Task Windows_draft_authoritative_options_notes_VAT_apply_replay_and_restart(bool dineIn)
    {
        await using var f = await DraftNativeFixture.CreateAsync();
        var intent = await f.IntentAsync(dineIn);
        Assert.That(await f.Api.FindDraftBillReceiptAsync(intent), Is.Null);
        var applied = await f.Api.SaveDraftBillAsync(intent);
        Assert.That(applied?.Outcome, Is.EqualTo(LanDraftBillOutcome.Applied));
        await f.AssertCommittedAsync(intent, applied!);
        var before = f.Counts();
        Assert.That((await f.Api.SaveDraftBillAsync(intent))?.Outcome, Is.EqualTo(LanDraftBillOutcome.Replayed));
        Assert.That(f.Counts(), Is.EqualTo(before));
        await f.RestartBothAsync();
        var receipt = await f.Api.FindDraftBillReceiptAsync(intent);
        Assert.That(receipt?.Outcome, Is.EqualTo(LanDraftBillOutcome.Replayed));
        Assert.That(receipt?.BillId, Is.EqualTo(applied!.BillId));
        await f.AssertCommittedAsync(intent, receipt!);
        Assert.That(f.Counts(), Is.EqualTo(before));
    }

    [Test]
    [Category("LanDraftBill")]
    public async Task Windows_invalid_discount_after_loyalty_intent_leaves_no_server_reservation_or_bill()
    {
        await using var f = await DraftNativeFixture.CreateAsync();
        const string customerId = "e2e-loyalty-rollback";
        var now = DateTimeOffset.UtcNow;
        var code = await new SqliteOrderStore(f.Database).NextCodeAsync();
        var actor = (await ((IUserStore)new SqliteUserStore(f.Database)).FindByIdAsync(f.Actor.UserId))!;
        await new SqliteCustomerStore(f.Database).SaveAsync(new Customer(customerId, "0912345678", "Rollback member", "Silver"));
        await new SqliteSettingsStore(f.Database).SetLoyaltyPolicyAsync(new LoyaltyPolicy(RedemptionVndPerPoint: 1_000m));
        var ledger = new SqliteLoyaltyLedger(f.Database);
        await ledger.AdjustAsync(customerId, 100, "E2E seed", actor, f.Actor.WorkSessionId!, "e2e-loyalty-rollback-seed", now);
        var intent = (await f.IntentAsync(false)) with
        {
            RequestedOrderCode = code, CustomerId = customerId, LoyaltyPoints = 5,
            Discounts = [new(LanDraftDiscountKind.ManualFixed, 100_000m, "Too large")]
        };

        var rejected = await f.Api.SaveDraftBillAsync(intent);

        Assert.That(rejected?.Outcome, Is.EqualTo(LanDraftBillOutcome.Invalid));
        Assert.That(await new SqliteOpenBillStore(f.Database).ActiveAsync(), Is.Empty);
        Assert.That((await ledger.EntriesAsync(customerId)).Any(entry => entry.Type == LoyaltyLedgerEntryType.Reserve), Is.False);
        Assert.That(await ledger.AvailablePointsAsync(customerId), Is.EqualTo(100));
    }

    [Test]
    [Category("LanDraftBill")]
    public async Task Windows_draft_recomputes_published_price_book_and_service_charge_on_server()
    {
        await using var f = await DraftNativeFixture.CreateAsync();
        var now = DateTimeOffset.UtcNow;
        var actor = (await ((IUserStore)new SqliteUserStore(f.Database)).FindByIdAsync(f.Actor.UserId))!;
        var pricing = new SqlitePricingStore(f.Database);
        var book = new PriceBook("draft-book", "DRAFTBOOK", "Draft E2E price book", [SalesChannel.Takeaway],
            [new ProductPrice("draft-tea", 22_000m)], now.AddDays(-1), now.AddDays(1), TimeZoneInfo.Local.Id,
            Enum.GetValues<DayOfWeek>(), new(0, 0), new(23, 59), 10, Status: PricingRuleStatus.Draft);
        await pricing.SavePriceBookAsync(book, actor, "E2E create");
        await pricing.SavePriceBookAsync(book with { Status = PricingRuleStatus.Published }, actor, "E2E publish");
        var charge = new ServiceChargeRule("draft-charge", "DRAFTSERVICE", "Draft E2E service charge",
            [SalesChannel.Takeaway], ServiceChargeKind.FixedAmount, 1_000m, ServiceChargeVatTreatment.Taxable,
            now.AddDays(-1), now.AddDays(1), TimeZoneInfo.Local.Id, Enum.GetValues<DayOfWeek>(),
            new(0, 0), new(23, 59), Status: PricingRuleStatus.Draft);
        await pricing.SaveServiceChargeAsync(charge, actor, "E2E create");
        await pricing.SaveServiceChargeAsync(charge with { Status = PricingRuleStatus.Published }, actor, "E2E publish");
        var intent = await f.IntentAsync(false);

        var applied = await f.Api.SaveDraftBillAsync(intent);

        Assert.That(applied?.Outcome, Is.EqualTo(LanDraftBillOutcome.Applied));
        Assert.That(applied!.Total, Is.EqualTo(59_400m));
        var cart = (await new SqliteOpenBillStore(f.Database).FindAsync(applied.BillId!))!.RestoreCart();
        Assert.That(cart.SalesChannel, Is.EqualTo(SalesChannel.Takeaway));
        Assert.That(cart.AppliedPrices.Single().AppliedUnitPrice, Is.EqualTo(22_000m));
        Assert.That(cart.Lines.Single().UnitPrice, Is.EqualTo(27_000m));
        Assert.That(cart.AppliedServiceCharges.Single().Amount, Is.EqualTo(1_000m));
        Assert.That(cart.Tax, Is.EqualTo(4_400m));
    }

    [Test]
    [Category("LanDraftBill")]
    public async Task Windows_draft_recomputes_promotion_and_coupon_stack_and_survives_restart()
    {
        await using var f = await DraftNativeFixture.CreateAsync();
        var now = DateTimeOffset.UtcNow;
        await new SqlitePromotionStore(f.Database).SaveAsync(new PromotionRule("draft-promo", "Launch promotion",
            PriceAdjustmentKind.Percentage, 10m, now.AddHours(-1), now.AddHours(1), IsActive: true));
        await new SqliteCouponStore(f.Database).SaveAsync(new Coupon("draft-coupon", "SAVE20", "Coupon 20%",
            PriceAdjustmentKind.Percentage, 20m, now.AddHours(-1), now.AddHours(1), IsActive: true,
            UsageLimit: 1, Combinable: false));
        var intent = (await f.IntentAsync(false)) with { CouponId = "draft-coupon" };

        var applied = await f.Api.SaveDraftBillAsync(intent);

        Assert.That(applied?.Outcome, Is.EqualTo(LanDraftBillOutcome.Applied));
        Assert.That(applied!.Total, Is.EqualTo(43_200m)); // 50,000 - coupon 20% (10,000), then 8% VAT.
        var bill = (await new SqliteOpenBillStore(f.Database).FindAsync(applied.BillId!))!;
        var cart = bill.RestoreCart();
        Assert.That(cart.Adjustments, Has.Count.EqualTo(1));
        Assert.That(cart.Adjustments.Single().Source, Is.EqualTo(PriceAdjustmentSource.Coupon));
        Assert.That(cart.Adjustments.Single().RuleId, Is.EqualTo("draft-coupon"));
        Assert.That(cart.Adjustments.Single().Amount, Is.EqualTo(10_000m));
        using (var db = new SQLiteConnection(f.Database, SQLiteOpenFlags.ReadOnly))
        {
            Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM discount_audit_events WHERE Action='CouponApply'"), Is.EqualTo(1));
            Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM discount_audit_events WHERE Action='PromotionApply'"), Is.Zero);
        }
        var committed = f.Counts();
        Assert.That((await f.Api.SaveDraftBillAsync(intent))?.Outcome, Is.EqualTo(LanDraftBillOutcome.Replayed));
        Assert.That(f.Counts(), Is.EqualTo(committed));
        await f.RestartBothAsync();
        Assert.That((await f.Api.FindDraftBillReceiptAsync(intent))?.Outcome, Is.EqualTo(LanDraftBillOutcome.Replayed));
        Assert.That(f.Counts(), Is.EqualTo(committed));
    }

    [Test]
    [Category("LanDraftBill")]
    public async Task Windows_draft_accepts_current_server_code_and_rejects_forged_order_code()
    {
        await using var f = await DraftNativeFixture.CreateAsync();
        var issued = await new SqliteOrderStore(f.Database).NextCodeAsync();
        var valid = (await f.IntentAsync(false)) with { RequestedOrderCode = issued };
        var applied = await f.Api.SaveDraftBillAsync(valid);
        Assert.That(applied?.Outcome, Is.EqualTo(LanDraftBillOutcome.Applied));
        Assert.That(applied!.OrderCode, Is.EqualTo(issued));
        var before = f.Counts();
        var forged = (await f.IntentAsync(false)) with { RequestedOrderCode = issued + "-FORGED" };
        using var response = await f.Raw.PostAsJsonAsync(DraftRoute, forged);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await f.Api.FindDraftBillReceiptAsync(forged), Is.Null);
        Assert.That(f.Counts(), Is.EqualTo(before));
    }

    [Test]
    [Category("LanDraftBill")]
    public async Task Windows_draft_rejects_unknown_or_expired_coupon_without_persisting_a_bill()
    {
        await using var f = await DraftNativeFixture.CreateAsync();
        var now = DateTimeOffset.UtcNow;
        await new SqliteCouponStore(f.Database).SaveAsync(new Coupon("expired-coupon", "OLD10", "Expired coupon",
            PriceAdjustmentKind.Percentage, 10m, now.AddDays(-2), now.AddDays(-1), IsActive: true));
        var before = f.Counts();
        foreach (var couponId in new[] { "missing-coupon", "expired-coupon" })
        {
            var intent = (await f.IntentAsync(false)) with { CouponId = couponId };
            using var response = await f.Raw.PostAsJsonAsync(DraftRoute, intent);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(await f.Api.FindDraftBillReceiptAsync(intent), Is.Null);
            Assert.That(f.Counts(), Is.EqualTo(before));
        }
    }

    [Test]
    [Category("LanDraftBill")]
    public async Task Windows_draft_unobserved_reply_recovers_original_receipt_after_both_processes_restart()
    {
        await using var f = await DraftNativeFixture.CreateAsync();
        var intent = await f.IntentAsync(false);
        // No drop-response seam exists for this command. Deliberately discard the result body:
        // this covers recovery without an observed result, NOT an actual transport-drop fault.
        using (var response = await f.Raw.PostAsJsonAsync(DraftRoute, intent))
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var before = f.Counts();
        await f.RestartBothAsync();
        var receipt = await f.Api.FindDraftBillReceiptAsync(intent);
        Assert.That(receipt?.Outcome, Is.EqualTo(LanDraftBillOutcome.Replayed));
        await f.AssertCommittedAsync(intent, receipt!);
        Assert.That(f.Counts(), Is.EqualTo(before));
        Assert.That((await f.Api.SaveDraftBillAsync(intent))?.BillId, Is.EqualTo(receipt!.BillId));
        Assert.That(f.Counts(), Is.EqualTo(before));
    }

    [TestCase("options")]
    [TestCase("quantity")]
    [TestCase("note")]
    [TestCase("combo")]
    [Category("LanDraftBill")]
    public async Task Windows_draft_invalid_inputs_never_create_bill_or_receipt(string invalid)
    {
        await using var f = await DraftNativeFixture.CreateAsync();
        var intent = await f.IntentAsync(false);
        var line = intent.Lines.Single();
        intent = intent with { Lines = [invalid switch
        {
            "options" => line with { Selections = [new("draft-size", "nonexistent-value")] },
            "quantity" => line with { Quantity = 0 },
            "note" => line with { Note = new string('x', 501) },
            _ => line with { ComboId = "unsupported-combo" }
        }] };
        var before = f.Counts();
        using var response = await f.Raw.PostAsJsonAsync(DraftRoute, intent);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await f.Api.FindDraftBillReceiptAsync(intent), Is.Null);
        Assert.That(f.Counts(), Is.EqualTo(before));
    }

    [TestCase("command")]
    [TestCase("price-override")]
    [TestCase("inventory-override")]
    [TestCase("kitchen-sent")]
    [TestCase("discount")]
    [TestCase("selection")]
    [Category("LanDraftBill")]
    public async Task Windows_draft_rejects_unknown_authority_fields_without_bill_or_receipt(string shape)
    {
        await using var f = await DraftNativeFixture.CreateAsync();
        var intent = await f.IntentAsync(false);
        var payload = JsonNode.Parse(JsonSerializer.Serialize(intent, new JsonSerializerOptions(JsonSerializerDefaults.Web)))!.AsObject();
        switch (shape)
        {
            case "command": payload["total"] = 38_880m; break;
            case "price-override": payload["lines"]![0]!.AsObject()["overrideUnitPrice"] = 15_000m; break;
            case "inventory-override": payload["lines"]![0]!.AsObject()["inventoryOverride"] = new JsonObject
            {
                ["id"] = "forged-inventory-approval",
                ["productId"] = intent.Lines[0].ProductId,
                ["quantity"] = 1,
                ["reason"] = "Synthetic approved shortage",
                ["requesterId"] = "admin-e2e",
                ["approverId"] = "admin-e2e"
            }; break;
            case "kitchen-sent": payload["lines"]![0]!.AsObject()["preparationStatus"] = "Sent"; break;
            case "discount": payload["discounts"] = new JsonArray(new JsonObject
            {
                ["kind"] = (int)LanDraftDiscountKind.ManualPercentage,
                ["value"] = 10m,
                ["reason"] = "Khuyến mãi khai trương",
                ["approvedBy"] = "admin-e2e"
            }); break;
            case "selection": payload["lines"]![0]!["selections"]![0]!.AsObject()["price"] = 5_000m; break;
            default: throw new ArgumentOutOfRangeException(nameof(shape), shape, "Unknown draft authority case.");
        }
        var before = f.Counts();
        using var response = await f.Raw.PostAsync(DraftRoute,
            new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json"));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await f.Api.FindDraftBillReceiptAsync(intent), Is.Null);
        Assert.That(f.Counts(), Is.EqualTo(before));
    }

    [Test]
    [Category("LanDraftBill")]
    public async Task Windows_draft_changed_exact_intent_cannot_reuse_committed_command_id()
    {
        await using var f = await DraftNativeFixture.CreateAsync();
        var intent = await f.IntentAsync(false);
        var original = await f.Api.SaveDraftBillAsync(intent);
        Assert.That(original?.Outcome, Is.EqualTo(LanDraftBillOutcome.Applied));
        var before = f.Counts();
        var changed = intent with { Lines = [intent.Lines.Single() with { Note = "changed immutable intent" }] };
        using var rejected = await f.Raw.PostAsJsonAsync(DraftRoute, changed);
        Assert.That(rejected.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await f.Api.FindDraftBillReceiptAsync(changed), Is.Null);
        Assert.That((await f.Api.FindDraftBillReceiptAsync(intent))?.BillId, Is.EqualTo(original!.BillId));
        Assert.That(f.Counts(), Is.EqualTo(before));
    }

    [TestCase(false)]
    [TestCase(true)]
    [Category("LanDraftBill")]
    public async Task Windows_draft_concurrent_same_intent_or_competing_table_intents_commit_once(bool compete)
    {
        await using var f = await DraftNativeFixture.CreateAsync();
        var intent = await f.IntentAsync(compete);
        var other = compete ? intent with { CommandId = Guid.NewGuid() } : intent;
        using var second = new LanPinnedClient(f.Origin, f.Pin);
        Assert.That(await second.LoginAsync("admin-e2e", "E2e-secure-123!"), Is.True);
        var results = await Task.WhenAll(f.Api.SaveDraftBillAsync(intent), second.SaveDraftBillAsync(other));
        Assert.That(results.Count(result => result?.Outcome == LanDraftBillOutcome.Applied), Is.EqualTo(1));
        Assert.That(results.Count(result => result?.Outcome == (compete ? LanDraftBillOutcome.Conflict : LanDraftBillOutcome.Replayed)), Is.EqualTo(1));
        var winner = results.Single(result => result?.Outcome == LanDraftBillOutcome.Applied)!;
        await f.AssertCommittedAsync(compete && results[1]?.Outcome == LanDraftBillOutcome.Applied ? other : intent, winner);
        using var db = new SQLiteConnection(f.Database);
        Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM lan_draft_bill_commands"), Is.EqualTo(1));
    }

    [TestCase("anonymous")]
    [TestCase("revoked")]
    [TestCase("inactive")]
    [TestCase("permission")]
    [TestCase("shift")]
    [Category("LanDraftBill")]
    public async Task Windows_draft_and_receipt_recheck_actor_permission_and_open_shift(string denial)
    {
        await using var f = await DraftNativeFixture.CreateAsync();
        var intent = await f.IntentAsync(false);
        var before = f.Counts();
        if (denial == "anonymous") f.Raw.DefaultRequestHeaders.Authorization = null;
        if (denial == "revoked")
        {
            using var logout = await f.Raw.PostAsync("api/v1/logout", new StringContent("{}"));
            Assert.That(logout.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        }
        if (denial == "inactive")
        {
            var users = new SqliteUserStore(f.Database);
            await users.SaveAsync((await ((IUserStore)users).FindByIdAsync(f.Actor.UserId))! with { IsActive = false });
        }
        if (denial == "permission") await f.LoginWithoutSalesAsync();
        if (denial == "shift") await new SqliteWorkSessionStore(f.Database).MarkClosedAsync(f.Actor.WorkSessionId!, DateTimeOffset.UtcNow, f.Actor.UserId);
        foreach (var route in new[] { DraftRoute, DraftReceiptRoute })
        {
            using var response = await f.Raw.PostAsJsonAsync(route, intent);
            Assert.That(response.StatusCode, Is.EqualTo(denial == "shift" ? HttpStatusCode.Forbidden : HttpStatusCode.Unauthorized));
        }
        Assert.That(f.Counts(), Is.EqualTo(before));
    }

    [TestCase("expired")]
    [TestCase("sales")]
    [TestCase("tables")]
    [Category("LanDraftBill")]
    public async Task Windows_draft_signed_licence_denial_preserves_ledger_and_existing_receipt(string denial)
    {
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        await using var f = await DraftNativeFixture.CreateAsync(new Dictionary<string, string>
        { ["POS_LICENSE_PUBLIC_KEY_PEM"] = signer.ExportSubjectPublicKeyInfoPem() });
        var intent = await f.IntentAsync(denial == "tables");
        Assert.That((await f.Api.SaveDraftBillAsync(intent))?.Outcome, Is.EqualTo(LanDraftBillOutcome.Applied));
        var before = f.Counts();
        var now = DateTimeOffset.UtcNow;
        var entitlement = denial == "expired"
            ? new LicenseEntitlement("draft-expired-e2e", "Standard", now.AddDays(-60), now.AddDays(-30), 14)
            : new LicenseEntitlement("draft-module-e2e-" + denial, "Synthetic subscription", now.AddDays(-1), now.AddDays(30),
                Modules: denial == "sales" ? [LicenseModules.Tables, LicenseModules.Reports] : [LicenseModules.Sales, LicenseModules.Reports],
                LastPaidOrderReference: "SYNTHETIC-DRAFT-SUBSCRIPTION");
        Directory.CreateDirectory(f.Server.ArtifactDirectory);
        var licensePath = Path.Combine(f.Server.ArtifactDirectory, "synthetic-draft-" + denial + ".bblicense");
        await File.WriteAllTextAsync(licensePath, JsonSerializer.Serialize(TestSignedEnvelopeSigner.Sign(entitlement, signer)));
        await f.Server.Page.EvaluateAsync("() => Blazor.navigateTo('/support')");
        await f.Server.Page.Locator("#distribution-status").WaitForAsync();
        await f.Server.Page.Locator("#distribution-license-file").SetInputFilesAsync(licensePath);
        var import = f.Server.Page.Locator("#distribution-import-license");
        await Assertions.Expect(import).ToBeEnabledAsync();
        await import.FocusAsync();
        await f.Server.Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(f.Server.Page.Locator("#distribution-status")).ToContainTextAsync(denial == "expired" ? "Hết hạn" : "Hoạt động");
        foreach (var route in new[] { DraftRoute, DraftReceiptRoute })
        {
            using var response = await f.Raw.PostAsJsonAsync(route, intent);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        }
        Assert.That(f.Counts(), Is.EqualTo(before));
        // An authenticated denial is not permission to erase a committed receipt or create another ID.
        using var db = new SQLiteConnection(f.Database);
        Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM lan_draft_bill_commands WHERE CommandId=?", intent.CommandId.ToString("D")), Is.EqualTo(1));
    }

    [Test]
    [Category("LanDraftBill")]
    public async Task Windows_draft_gates_promotions_and_customer_attachment_on_current_entitlements()
    {
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        await using var f = await DraftNativeFixture.CreateAsync(new Dictionary<string, string>
        { ["POS_LICENSE_PUBLIC_KEY_PEM"] = signer.ExportSubjectPublicKeyInfoPem() });
        var now = DateTimeOffset.UtcNow;
        await new SqlitePromotionStore(f.Database).SaveAsync(new PromotionRule("draft-promo", "Launch promotion",
            PriceAdjustmentKind.Percentage, 10m, now.AddHours(-1), now.AddHours(1), IsActive: true));
        await new SqliteCouponStore(f.Database).SaveAsync(new Coupon("draft-coupon", "SAVE20", "Coupon 20%",
            PriceAdjustmentKind.Percentage, 20m, now.AddHours(-1), now.AddHours(1), IsActive: true));
        var customerId = "draft-known-customer";
        await new SqliteCustomerStore(f.Database).SaveAsync(new Customer(customerId, "0912345678", "Known member", "Silver"));
        var licensedCouponIntent = (await f.IntentAsync(false)) with { CouponId = "draft-coupon" };
        Assert.That((await f.Api.SaveDraftBillAsync(licensedCouponIntent))?.Outcome, Is.EqualTo(LanDraftBillOutcome.Applied));

        // Without CustomersLookup, the authenticated Client cannot attach an active customer by guessing its ID.
        var customerIntent = (await f.IntentAsync(false)) with { CustomerId = customerId };
        var before = f.Counts();
        await f.LoginWithoutCustomerLookupAsync();
        using (var denied = await f.Raw.PostAsJsonAsync(DraftRoute, customerIntent))
            Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(f.Counts(), Is.EqualTo(before));

        await f.LoginRawAsync();
        var entitlement = new LicenseEntitlement("draft-entitlement-denials", "Sales only", now.AddDays(-1), now.AddDays(30), 14,
            Modules: [LicenseModules.Sales, LicenseModules.Reports], LastPaidOrderReference: "SYNTHETIC-DRAFT-DENIALS");
        await f.ImportLicenseAsync(entitlement, signer, "draft-entitlement-denials");
        using (var denied = await f.Raw.PostAsJsonAsync(DraftRoute, customerIntent))
            Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden), "CustomerProfiles is required for a new customer attachment.");
        Assert.That(f.Counts(), Is.EqualTo(before));

        // Existing automatic rules are hidden from an unentitled draft, not silently applied from raw SQLite.
        var automaticIntent = await f.IntentAsync(false);
        var automatic = await f.Api.SaveDraftBillAsync(automaticIntent);
        Assert.That(automatic?.Outcome, Is.EqualTo(LanDraftBillOutcome.Applied));
        Assert.That(automatic!.Total, Is.EqualTo(54_000m));
        Assert.That((await new SqliteOpenBillStore(f.Database).FindAsync(automatic.BillId!))!.RestoreCart().Adjustments, Is.Empty);

        // An exact coupon receipt created while entitled remains replayable after the entitlement changes.
        var beforeReplay = f.Counts();
        Assert.That((await f.Api.SaveDraftBillAsync(licensedCouponIntent))?.Outcome, Is.EqualTo(LanDraftBillOutcome.Replayed));
        Assert.That(f.Counts(), Is.EqualTo(beforeReplay));

        // A fresh coupon intent is denied and cannot add a bill, receipt, or audit event.
        var beforeCouponDenial = f.Counts();
        using (var denied = await f.Raw.PostAsJsonAsync(DraftRoute,
            (await f.IntentAsync(false)) with { CouponId = "draft-coupon" }))
            Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(f.Counts(), Is.EqualTo(beforeCouponDenial));
    }

    private sealed class DraftNativeFixture : IAsyncDisposable
    {
        public required WebViewApp Server { get; init; }
        public required WebViewApp Client { get; init; }
        public required LanPinnedClient Api { get; init; }
        public required HttpClient Raw { get; init; }
        public required LanSessionSnapshot Actor { get; init; }
        public required int Port { get; init; }
        public required string Pin { get; init; }
        public string Database => Path.Combine(Server.DataDirectory, "pos.db3");
        public Uri Origin => new($"https://127.0.0.1:{Port}/");

        public static async Task<DraftNativeFixture> CreateAsync(IReadOnlyDictionary<string, string>? environment = null)
        {
            var serverExe = Environment.GetEnvironmentVariable("POS_E2E_LAN_SERVER_APP_PATH");
            var clientExe = Environment.GetEnvironmentVariable("POS_E2E_LAN_CLIENT_APP_PATH");
            if (!File.Exists(serverExe) || !File.Exists(clientExe))
                Assert.Ignore("Set POS_E2E_LAN_SERVER_APP_PATH/POS_E2E_LAN_CLIENT_APP_PATH to fresh immutable Debug role binaries and POS_RUN_WEBVIEW_E2E=1.");
            var port = FreePort();
            var server = await WebViewApp.StartAsync("open-shift", "/", childEnvironment: environment,
                childArguments: ["--lan-listen=127.0.0.1", $"--lan-port={port}"], executablePath: serverExe);
            WebViewApp? client = null;
            LanPinnedClient? api = null;
            HttpClient? raw = null;
            try
            {
                await server.Page.GetByPlaceholder("Tìm kiếm sản phẩm...").WaitForAsync(new() { Timeout = 30000 });
                var database = Path.Combine(server.DataDirectory, "pos.db3");
                // The Server seeds its own first-run rows lazily (find-then-insert) while this test store writes to
                // the same file, so a Busy write lock or a losing UNIQUE insert is a harness race, not a product
                // failure: retry, and skip rows that are already there.
                var categories = new SqliteCategoryStore(database);
                var products = new SqliteProductStore(database);
                var optionGroups = new SqliteOptionGroupStore(database);
                var assignments = new SqliteProductOptionAssignmentStore(database);
                var tables = new SqliteDiningTableStore(database);
                for (var attempt = 1; ; attempt++)
                {
                    try
                    {
                        if ((await categories.AllAsync()).All(category => category.Id != "draft-category"))
                            await categories.SaveAsync(new Category("draft-category", "Draft drinks"));
                        if ((await products.AllAsync()).All(product => product.Id != "draft-tea"))
                            await products.SaveAsync(new Product("draft-tea", "Draft E2E tea", 20000m, "Draft drinks", categoryId: "draft-category"));
                        if ((await optionGroups.AllAsync()).All(group => group.Id != "draft-size"))
                            await optionGroups.SaveAsync(new MenuOptionGroup("draft-size", "Size", OptionSelectionMode.Single, 1, 1, 0,
                                Values: [new MenuOptionValue("draft-large", "Large", 5000m, 0)]));
                        await assignments.SaveForProductAsync("draft-tea", [new("draft-tea", "draft-size", 0, true)]);
                        await new SqliteSettingsStore(database).SetVatRateAsync(0.08m);
                        if ((await tables.TablesAsync()).All(table => table.Id != "draft-table"))
                        {
                            await tables.SaveAreaAsync(new("draft-area", "Draft area"));
                            await tables.SaveTableAsync(new("draft-table", "draft-area", "Draft table"));
                        }
                        break;
                    }
                    catch (SQLiteException error) when (attempt < 6 &&
                        (error.Message.Contains("UNIQUE constraint failed", StringComparison.Ordinal) ||
                         error.Result is SQLite3.Result.Busy or SQLite3.Result.Locked))
                    {
                        await Task.Delay(250 * attempt);
                    }
                }
                var pin = await CertificatePinAsync(port);
                var origin = new Uri($"https://127.0.0.1:{port}/");
                client = await WebViewApp.StartAsync(childArguments: [$"--lan-server={origin}", $"--lan-cert-sha256={pin}",
                    "--e2e-reset-lan-cash-intent", "--e2e-reset-lan-checkout-intent", "--e2e-reset-lan-bill-edit-intent",
                    "--e2e-reset-lan-draft-intent", "--e2e-reset-lan-qr-intent"],
                    executablePath: clientExe);
                await LoginLanClientAsync(client);
                api = new(origin, pin);
                Assert.That(await api.LoginAsync("admin-e2e", "E2e-secure-123!"), Is.True);
                raw = new(new HttpClientHandler
                {
                    UseProxy = false, AllowAutoRedirect = false,
                    ServerCertificateCustomValidationCallback = (_, certificate, _, _) => certificate is not null &&
                        CryptographicOperations.FixedTimeEquals(SHA256.HashData(certificate.RawData), Convert.FromHexString(pin))
                }) { BaseAddress = origin, Timeout = TimeSpan.FromSeconds(20) };
                var fixture = new DraftNativeFixture { Server = server, Client = client, Api = api, Raw = raw,
                    Actor = (await api.SessionAsync())!, Port = port, Pin = pin };
                await fixture.LoginRawAsync();
                Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False);
                return fixture;
            }
            catch
            {
                var startupEvidence = Path.Combine(server.DataDirectory, "e2e-startup-failure.txt");
                if (File.Exists(startupEvidence))
                    TestContext.Progress.WriteLine("LAN Server startup evidence (redacted): " + File.ReadAllText(startupEvidence));
                foreach (var (app, role) in new[] { (server, "server"), (client, "client") })
                {
                    if (app is null) continue;
                    try { await app.CaptureAsync("draft-boundary-setup-failure-" + role); }
                    catch (Exception error) { TestContext.Progress.WriteLine($"Draft {role} setup capture: {error.GetType().Name}"); }
                }
                raw?.Dispose(); api?.Dispose();
                try { if (client is not null) await client.DisposeAsync(); }
                finally { await server.DisposeAsync(); }
                throw;
            }
        }

        public async Task<LanSaveDraftBillCommand> IntentAsync(bool dineIn)
        {
            var command = new LanSaveDraftBillCommand(Guid.NewGuid(), [new("draft-tea", 2, [new("draft-size", "draft-large")], "ít đá • E2E")]);
            if (!dineIn) return command;
            var table = (await Api.TablesAsync())!.Tables.Single(item => item.Id == "draft-table");
            var reservation = await Api.ReserveTableAsync(new(Guid.NewGuid(), table.Id, table.Revision!));
            Assert.That(reservation?.Outcome, Is.EqualTo(LanTableReservationOutcome.Applied));
            return command with { TableId = table.Id, ExpectedTableRevision = reservation!.TableRevision, ReservationId = reservation.ReservationId };
        }

        public async Task ImportLicenseAsync(LicenseEntitlement entitlement, ECDsa signer, string fileName)
        {
            Directory.CreateDirectory(Server.ArtifactDirectory);
            var licensePath = Path.Combine(Server.ArtifactDirectory, fileName + ".bblicense");
            await File.WriteAllTextAsync(licensePath, JsonSerializer.Serialize(TestSignedEnvelopeSigner.Sign(entitlement, signer)));
            await Server.Page.EvaluateAsync("() => Blazor.navigateTo('/support')");
            await Server.Page.Locator("#distribution-status").WaitForAsync();
            await Server.Page.Locator("#distribution-license-file").SetInputFilesAsync(licensePath);
            var import = Server.Page.Locator("#distribution-import-license");
            await Assertions.Expect(import).ToBeEnabledAsync();
            await import.FocusAsync();
            await Server.Page.Keyboard.PressAsync("Enter");
            await Assertions.Expect(Server.Page.Locator("#distribution-status")).ToContainTextAsync("Hoạt động");
        }

        public async Task LoginRawAsync(string username = "admin-e2e")
        {
            Raw.DefaultRequestHeaders.Authorization = null;
            using var response = await Raw.PostAsJsonAsync("api/v1/login", new { username, password = "E2e-secure-123!" });
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            using var login = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Raw.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.RootElement.GetProperty("token").GetString());
        }

        public async Task LoginWithoutSalesAsync()
        {
            var users = new SqliteUserStore(Database);
            var now = DateTimeOffset.UtcNow;
            var role = new RoleRecord("draft-no-sales", "Draft no sales", "DRAFT NO SALES", "Synthetic E2E", true,
                new HashSet<PosPermission>(), now, now);
            Assert.That((await ((IRoleStore)users).SaveManagedAsync(role, Actor.UserId, PermissionClaimCatalog.EveryPermission, confirmAccessReduction: true)).Success, Is.True);
            Assert.That((await users.SaveManagedAsync(new UserAccount("draft-denied", "draft-denied", "DRAFT-DENIED", "Draft denied",
                role.Id, role.Name, true, new Pbkdf2PasswordHasher().Hash("E2e-secure-123!"), role.Claims, true, now, now),
                Actor.UserId, PermissionClaimCatalog.EveryPermission)).Success, Is.True);
            await new SqliteWorkSessionStore(Database).SaveAsync(QrShift("draft-denied-shift", "draft-denied", UserRole.Cashier));
            await LoginRawAsync("draft-denied");
        }

        public async Task LoginWithoutCustomerLookupAsync()
        {
            var users = new SqliteUserStore(Database);
            var now = DateTimeOffset.UtcNow;
            var permissions = new HashSet<PosPermission> { PosPermission.SalesAccess };
            var role = new RoleRecord("draft-no-customer-lookup", "Draft no customer lookup", "DRAFT NO CUSTOMER LOOKUP",
                "Synthetic E2E", true, permissions, now, now);
            Assert.That((await ((IRoleStore)users).SaveManagedAsync(role, Actor.UserId,
                PermissionClaimCatalog.EveryPermission, confirmAccessReduction: true)).Success, Is.True);
            Assert.That((await users.SaveManagedAsync(new UserAccount("draft-no-customer-lookup", "draft-no-customer-lookup",
                "DRAFT-NO-CUSTOMER-LOOKUP", "Draft no customer lookup", role.Id, role.Name, true,
                new Pbkdf2PasswordHasher().Hash("E2e-secure-123!"), role.Claims, true, now, now), Actor.UserId,
                PermissionClaimCatalog.EveryPermission)).Success, Is.True);
            await new SqliteWorkSessionStore(Database).SaveAsync(QrShift("draft-no-customer-lookup-shift",
                "draft-no-customer-lookup", UserRole.Cashier));
            await LoginRawAsync("draft-no-customer-lookup");
        }

        public async Task RestartBothAsync()
        {
            await Server.RestartAsync(childArguments: ["--lan-listen=127.0.0.1", $"--lan-port={Port}", "--e2e-bootstrap", "--e2e-mode=authenticated"]);
            await Server.Page.GetByPlaceholder("Tìm kiếm sản phẩm...").WaitForAsync(new() { Timeout = 30000 });
            Assert.That(await CertificatePinAsync(Port), Is.EqualTo(Pin));
            await Client.RestartAsync(childArguments: [$"--lan-server={Origin}", $"--lan-cert-sha256={Pin}"]);
            await LoginLanClientAsync(Client);
            Assert.That(await Api.LoginAsync("admin-e2e", "E2e-secure-123!"), Is.True);
            Assert.That((await Api.SessionAsync())!.WorkSessionId, Is.EqualTo(Actor.WorkSessionId));
            await LoginRawAsync();
        }

        public string Counts()
        {
            using var db = new SQLiteConnection(Database, SQLiteOpenFlags.ReadOnly);
            return string.Join(",", new[] { "open_bills", "open_bill_audit", "lan_workspace_events", "lan_draft_bill_commands", "orders", "payment_sessions" }
                .Select(table => table + ":" + (db.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=?", table) == 0
                    ? 0 : db.ExecuteScalar<int>($"SELECT COUNT(*) FROM {table}"))));
        }

        public async Task AssertCommittedAsync(LanSaveDraftBillCommand intent, LanDraftBillResult result)
        {
            var bill = (await new SqliteOpenBillStore(Database).FindAsync(result.BillId!))!;
            var cart = bill.RestoreCart();
            Assert.That(bill.State, Is.EqualTo(OpenBillState.Open));
            Assert.That(bill.Revision, Is.EqualTo(1));
            Assert.That(cart.VatRate, Is.EqualTo(0.08m));
            Assert.That(cart.Total, Is.EqualTo(result.Total));
            Assert.That(cart.Total, Is.EqualTo(54000m));
            Assert.That(cart.Lines.Single().Quantity, Is.EqualTo(2));
            Assert.That(cart.Lines.Single().Note, Is.EqualTo(intent.Lines.Single().Note));
            Assert.That(cart.Lines.Single().UnitPrice, Is.EqualTo(25000m));
            Assert.That(cart.DiningTable?.TableId, Is.EqualTo(intent.TableId));
            using var db = new SQLiteConnection(Database, SQLiteOpenFlags.ReadOnly);
            Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM lan_draft_bill_commands WHERE CommandId=?", intent.CommandId.ToString("D")), Is.EqualTo(1));
            Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM open_bill_audit WHERE BillId=? AND ActorId=? AND WorkSessionId=?", bill.Id, Actor.UserId, Actor.WorkSessionId!), Is.EqualTo(1));
            Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM lan_workspace_events WHERE EntityId=? AND Kind='bill.refetch'", bill.Id), Is.GreaterThanOrEqualTo(1));
            if (intent.TableId is not null)
            {
                var table = (await new SqliteDiningTableStore(Database).TablesAsync()).Single(item => item.Id == intent.TableId);
                Assert.That(table.CurrentOrderCode, Is.EqualTo(bill.OrderCode));
                Assert.That(table.Status, Is.EqualTo(DiningTableStatus.Occupied));
                Assert.That(db.ExecuteScalar<int>("SELECT State FROM lan_table_reservations WHERE ReservationId=?", intent.ReservationId!.Value.ToString("D")), Is.EqualTo(2));
            }
            Assert.That(File.Exists(Path.Combine(Client.DataDirectory, "pos.db3")), Is.False);
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                if (TestContext.CurrentContext.Result.Outcome.Status == NUnit.Framework.Interfaces.TestStatus.Failed)
                    foreach (var (app, role) in new[] { (Server, "server"), (Client, "client") })
                        try { await app.CaptureAsync("draft-boundary-failure-" + role); }
                        catch (Exception error) { TestContext.Progress.WriteLine($"Draft {role} capture: {error.GetType().Name}"); }
            }
            finally
            {
                Raw.Dispose(); Api.Dispose();
                try { await Client.DisposeAsync(); }
                finally
                {
                    try
                    {
                        await Server.StopForRecoveryAsync();
                        await new SQLiteAsyncConnection(Database).CloseAsync();
                        await new SQLiteAsyncConnection(Database, SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache).CloseAsync();
                    }
                    finally { await Server.DisposeAsync(); }
                }
            }
        }
    }
}
