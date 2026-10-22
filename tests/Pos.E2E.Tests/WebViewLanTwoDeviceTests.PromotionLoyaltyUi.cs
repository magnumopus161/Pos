using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
using Pos.Tests;
using SQLite;

namespace Pos.E2E.Tests;

public sealed partial class WebViewLanTwoDeviceTests
{
    [Test]
    [Category("LanCouponLoyaltyUi")]
    public async Task Windows_client_shared_page_applies_server_priced_promotion_coupon_and_loyalty_draft_then_recovers_after_restart()
    {
        await using var f = await PairFixture.CreateAsync();
        var now = DateTimeOffset.UtcNow;
        const string customerId = "lan-ui-loyalty-customer";
        const string customerPhone = "0905550123";
        const string customerName = "LAN UI member";
        const string couponId = "lan-ui-loyalty-coupon";
        const string couponCode = "LANUI5";
        await new SqliteCustomerStore(f.Database).SaveAsync(new Customer(customerId, customerPhone, customerName, "Silver"));
        await new SqliteLoyaltyLedger(f.Database).AddEntryAsync(new LoyaltyLedgerEntry(
            "lan-ui-loyalty-seed", customerId, "LAN-UI-SEED", LoyaltyLedgerEntryType.Earn, 100, 0m,
            "lan-ui-loyalty-seed", "system", "lan-ui-seed-shift", "Synthetic E2E points", now.AddMinutes(-10)));
        await new SqliteSettingsStore(f.Database).SetLoyaltyPolicyAsync(new LoyaltyPolicy(
            RedemptionVndPerPoint: 1_000m, MinimumRedemptionPoints: 1, RedemptionStepPoints: 1, MaximumRedemptionPoints: 10));
        await new SqlitePromotionStore(f.Database).SaveAsync(new PromotionRule(
            "lan-ui-promotion", "LAN UI automatic", PriceAdjustmentKind.Percentage, 10m,
            now.AddDays(-1), now.AddDays(1), true, 0m, "lan-ui-promo-group", true, 10));
        await new SqliteCouponStore(f.Database).SaveAsync(new Coupon(
            couponId, couponCode, "LAN UI fixed coupon", PriceAdjustmentKind.FixedAmount, 5_000m,
            now.AddDays(-1), now.AddDays(1), true, 0m, 1, 0, true));

        var client = await f.StartClientAsync();
        try
        {
            await PairFixture.AddItemToCartAsync(client.Page, CoffeeName);
            var cart = client.Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart", Exact = true });
            await Assertions.Expect(cart).ToContainTextAsync(CoffeeName);
            await AttachLanCustomerAsync(client.Page, customerPhone, customerName);

            await client.Page.Locator("button[data-target='discounts-promotions']").ClickAsync();
            var discounts = client.Page.Locator("dialog#discounts-promotions");
            await Assertions.Expect(discounts.GetByText("LAN UI automatic", new() { Exact = true }))
                .ToBeVisibleAsync(new() { Timeout = 20_000 });

            await discounts.Locator("#coupon-code").FillAsync("MISSING");
            await discounts.GetByRole(AriaRole.Button, new() { Name = "Áp dụng", Exact = true }).First.ClickAsync();
            await Assertions.Expect(discounts.GetByRole(AriaRole.Alert)).ToContainTextAsync("không tồn tại");

            await discounts.Locator("#coupon-code").FillAsync(couponCode.ToLowerInvariant());
            await discounts.GetByRole(AriaRole.Button, new() { Name = "Áp dụng", Exact = true }).First.ClickAsync();
            await Assertions.Expect(discounts.GetByText("hợp lệ", new() { Exact = false })).ToBeVisibleAsync();

            var points = discounts.Locator("#loyalty-points");
            await Assertions.Expect(points).ToBeEnabledAsync();
            await SetImmediateNumberAsync(points, "11");
            var redeem = discounts.GetByRole(AriaRole.Button, new() { Name = "Đổi điểm", Exact = true });
            await Assertions.Expect(discounts).ToContainTextAsync("LAN không hỗ trợ vượt giới hạn policy");
            await Assertions.Expect(redeem).ToBeDisabledAsync();
            await SetImmediateNumberAsync(points, "5");
            await Assertions.Expect(redeem).ToBeEnabledAsync();
            await redeem.ClickAsync();
            await Assertions.Expect(cart).ToContainTextAsync("Dùng điểm");
            await discounts.GetByRole(AriaRole.Button, new() { Name = "Đóng", Exact = true }).ClickAsync();

            await PairFixture.SaveCurrentBillAsync(client);
            var bills = new SqliteOpenBillStore(f.Database);
            var active = await bills.ActiveAsync();
            Assert.That(active, Has.Count.EqualTo(1));
            var bill = active.Single();
            var saved = bill.RestoreCart();
            Assert.That(saved.CustomerSnapshot?.Id, Is.EqualTo(customerId));
            Assert.That(saved.CustomerSnapshot?.MaskedPhone, Is.Not.EqualTo(customerPhone));
            Assert.That(saved.Lines.Single().UnitPrice, Is.EqualTo(30_000m));
            Assert.That(saved.Adjustments.Single(item => item.Source == PriceAdjustmentSource.Promotion).Amount, Is.EqualTo(3_000m));
            Assert.That(saved.Adjustments.Single(item => item.Source == PriceAdjustmentSource.Coupon).RuleId, Is.EqualTo(couponId));
            Assert.That(saved.Adjustments.Single(item => item.Source == PriceAdjustmentSource.Coupon).Amount, Is.EqualTo(5_000m));
            Assert.That(saved.Adjustments.Single(item => item.Source == PriceAdjustmentSource.Loyalty).Amount, Is.EqualTo(5_000m));
            Assert.That(saved.Total, Is.EqualTo(18_360m));
            Assert.That((await new SqliteCouponStore(f.Database).AllAsync()).Single(item => item.Id == couponId).Used, Is.Zero,
                "A draft validates the coupon but does not reserve or consume it before checkout preparation.");
            var entries = await new SqliteLoyaltyLedger(f.Database).EntriesAsync(customerId);
            Assert.That(entries.Count(item => item.Type == LoyaltyLedgerEntryType.Reserve && item.Points == -5), Is.EqualTo(1));
            Assert.That(entries.Any(item => item.Type == LoyaltyLedgerEntryType.Redeem), Is.False,
                "The Server reserves loyalty atomically with the draft; redemption is settled only after payment.");
            using (var db = new SQLiteConnection(f.Database, SQLiteOpenFlags.ReadOnly))
            {
                Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM lan_draft_bill_commands WHERE BillId=?", bill.Id), Is.EqualTo(1));
                Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM open_bill_audit WHERE BillId=? AND Revision=1", bill.Id), Is.EqualTo(1));
            }

            await f.RestartServerAsync();
            await f.RestartClientForRecoveryAsync(client, "admin-e2e");
            Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False,
                "A Client must recover the authoritative bill without a local business database.");
            await client.Page.EvaluateAsync("() => Blazor.navigateTo('/bills')");
            var recoveredBill = client.Page.GetByTestId("open-bill").Filter(new() { HasText = bill.OrderCode });
            await Assertions.Expect(recoveredBill).ToBeVisibleAsync(new() { Timeout = 30_000 });
            var persisted = (await bills.FindAsync(bill.Id))!.RestoreCart();
            Assert.That(persisted.Total, Is.EqualTo(saved.Total));
            Assert.That((await new SqliteLoyaltyLedger(f.Database).EntriesAsync(customerId))
                .Count(item => item.Type == LoyaltyLedgerEntryType.Reserve && item.Points == -5), Is.EqualTo(1));
            await Assertions.Expect(client.Page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
        }
        catch
        {
            await client.CaptureAsync("lan-coupon-loyalty-ui-failure");
            throw;
        }
    }

    [Test]
    [Category("LanCouponLoyaltyUi")]
    public async Task Windows_client_without_LoyaltyRedeem_hides_points_but_can_save_authorized_customer_draft()
    {
        await using var f = await PairFixture.CreateAsync();
        var now = DateTimeOffset.UtcNow;
        const string customerId = "lan-ui-no-redeem-customer";
        const string customerPhone = "0905550456";
        const string customerName = "LAN UI lookup only";
        await new SqliteCustomerStore(f.Database).SaveAsync(new Customer(customerId, customerPhone, customerName, "Silver"));
        await new SqliteLoyaltyLedger(f.Database).AddEntryAsync(new LoyaltyLedgerEntry(
            "lan-ui-no-redeem-seed", customerId, "LAN-UI-NO-REDEEM", LoyaltyLedgerEntryType.Earn, 100, 0m,
            "lan-ui-no-redeem-seed", "system", "lan-ui-seed-shift", "Synthetic E2E points", now.AddMinutes(-10)));
        var username = await f.AddLimitedStaffAsync("lan-ui-no-redeem", PosPermission.SalesAccess,
            PosPermission.CustomersLookup, PosPermission.DiscountApply);
        var client = await f.StartClientAsync(username);
        try
        {
            await PairFixture.AddItemToCartAsync(client.Page, CoffeeName);
            await AttachLanCustomerAsync(client.Page, customerPhone, customerName);
            await client.Page.Locator("button[data-target='discounts-promotions']").ClickAsync();
            var discounts = client.Page.Locator("dialog#discounts-promotions");
            Assert.That(await discounts.Locator("#loyalty-points").CountAsync(), Is.Zero,
                "The Client must not offer loyalty redemption without the Server-authorized LoyaltyRedeem permission.");
            await discounts.GetByRole(AriaRole.Button, new() { Name = "Đóng", Exact = true }).ClickAsync();

            await PairFixture.SaveCurrentBillAsync(client);
            var bill = (await new SqliteOpenBillStore(f.Database).ActiveAsync()).Single();
            var saved = bill.RestoreCart();
            Assert.That(saved.CustomerSnapshot?.Id, Is.EqualTo(customerId));
            Assert.That(saved.Adjustments.Any(item => item.Source == PriceAdjustmentSource.Loyalty), Is.False);
            Assert.That(saved.Total, Is.EqualTo(32_400m));
            Assert.That((await new SqliteLoyaltyLedger(f.Database).EntriesAsync(customerId))
                .Any(item => item.Type == LoyaltyLedgerEntryType.Reserve), Is.False);
            Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False);
            await Assertions.Expect(client.Page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
        }
        catch
        {
            await client.CaptureAsync("lan-loyalty-permission-ui-failure");
            throw;
        }
    }

    [Test]
    [Category("LanCouponLoyaltyUi")]
    public async Task Windows_client_hides_unentitled_coupon_promotion_loyalty_ui_and_saves_full_price_draft()
    {
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        await using var f = await PairFixture.CreateAsync(new Dictionary<string, string>
        { ["POS_LICENSE_PUBLIC_KEY_PEM"] = signer.ExportSubjectPublicKeyInfoPem() });
        var now = DateTimeOffset.UtcNow;
        const string couponId = "lan-ui-unentitled-coupon";
        await new SqlitePromotionStore(f.Database).SaveAsync(new PromotionRule(
            "lan-ui-unentitled-promotion", "LAN UI disabled promotion", PriceAdjustmentKind.Percentage, 10m,
            now.AddDays(-1), now.AddDays(1), true, 0m, "lan-ui-unentitled-group", true, 10));
        await new SqliteCouponStore(f.Database).SaveAsync(new Coupon(
            couponId, "LANOFF10", "LAN UI disabled coupon", PriceAdjustmentKind.FixedAmount, 5_000m,
            now.AddDays(-1), now.AddDays(1), true, 0m, 1, 0, true));
        var entitlement = new LicenseEntitlement("lan-ui-sales-only", "Sales only", now.AddDays(-1), now.AddDays(30), 14,
            Modules: [LicenseModules.Sales, LicenseModules.Reports], LastPaidOrderReference: "SYNTHETIC-LAN-UI-SALES-ONLY");
        await ImportLanUiLicenseAsync(f, entitlement, signer, "lan-ui-sales-only");

        var client = await f.StartClientAsync();
        try
        {
            await PairFixture.AddItemToCartAsync(client.Page, CoffeeName);
            var cart = client.Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart", Exact = true });
            await Assertions.Expect(cart).Not.ToContainTextAsync("LAN UI disabled promotion");
            Assert.That(await client.Page.Locator("button[data-target='customer-lookup']").CountAsync(), Is.Zero,
                "Customer attachment requires the CustomerProfiles entitlement.");
            await client.Page.Locator("button[data-target='discounts-promotions']").ClickAsync();
            var discounts = client.Page.Locator("dialog#discounts-promotions");
            Assert.That(await discounts.Locator("#coupon-code").CountAsync(), Is.Zero,
                "The Client must hide coupons when Promotions is not entitled.");
            Assert.That(await discounts.Locator("#loyalty-points").CountAsync(), Is.Zero,
                "The Client must hide redemption when Loyalty is not entitled.");
            await discounts.GetByRole(AriaRole.Button, new() { Name = "Đóng", Exact = true }).ClickAsync();

            await PairFixture.SaveCurrentBillAsync(client);
            var saved = (await new SqliteOpenBillStore(f.Database).ActiveAsync()).Single().RestoreCart();
            Assert.That(saved.Adjustments, Is.Empty);
            Assert.That(saved.Total, Is.EqualTo(32_400m));
            Assert.That((await new SqliteCouponStore(f.Database).AllAsync()).Single(item => item.Id == couponId).Used, Is.Zero);
            await Assertions.Expect(client.Page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
        }
        catch
        {
            await client.CaptureAsync("lan-unentitled-promotion-ui-failure");
            throw;
        }
    }

    private static async Task AttachLanCustomerAsync(IPage page, string phone, string name)
    {
        await page.Locator("button[data-target='customer-lookup']").ClickAsync();
        var dialog = page.Locator("dialog#customer-lookup");
        await dialog.Locator("#customer-phone-search").FillAsync(phone);
        await Assertions.Expect(dialog.GetByText(name, new() { Exact = true })).ToBeVisibleAsync(new() { Timeout = 20_000 });
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Gắn", Exact = true }).ClickAsync();
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Đóng", Exact = true }).ClickAsync();
    }

    private static async Task SetImmediateNumberAsync(ILocator input, string value)
    {
        await input.FillAsync(value);
        await input.EvaluateAsync("(el, value) => { el.value = value; el.dispatchEvent(new Event('input', { bubbles: true })); el.dispatchEvent(new Event('change', { bubbles: true })); }", value);
    }

    private static async Task ImportLanUiLicenseAsync(PairFixture f, LicenseEntitlement entitlement, ECDsa signer, string fileName)
    {
        Directory.CreateDirectory(f.Server.ArtifactDirectory);
        var licensePath = Path.Combine(f.Server.ArtifactDirectory, fileName + ".bblicense");
        await File.WriteAllTextAsync(licensePath, JsonSerializer.Serialize(TestSignedEnvelopeSigner.Sign(entitlement, signer)));
        await f.Server.Page.EvaluateAsync("() => Blazor.navigateTo('/support')");
        await f.Server.Page.Locator("#distribution-status").WaitForAsync();
        await f.Server.Page.Locator("#distribution-license-file").SetInputFilesAsync(licensePath);
        var import = f.Server.Page.Locator("#distribution-import-license");
        await Assertions.Expect(import).ToBeEnabledAsync();
        await import.FocusAsync();
        await f.Server.Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(f.Server.Page.Locator("#distribution-status")).ToContainTextAsync("Hoạt động");
    }
}
