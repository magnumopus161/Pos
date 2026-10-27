using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewPromotionTests : WebViewFeatureFixture
{
    [Test]
    public async Task Promotion_create_edit_cancel_toggle_and_restart_preserve_one_rule()
    {
        await Start(route: "/promotions");
        await Button("Thêm promotion").ClickAsync();
        var editor = Dialog("promotion-editor");
        await Page.Locator("#promotion-label").FillAsync("Happy hour E2E");
        await Button(editor, "Lưu promotion").ClickAsync();
        await Expect(editor).ToBeHiddenAsync();
        var row = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Happy hour E2E" });
        await Expect(row).ToHaveCountAsync(1);
        await Button(row, "Sửa").ClickAsync();
        await Page.Locator("#promotion-label").FillAsync("Cancelled change");
        await Button(editor, "Hủy").ClickAsync();
        await Expect(row).ToHaveCountAsync(1);
        await Button(row, "Sửa").ClickAsync();
        await Expect(Page.Locator("#promotion-label")).ToHaveValueAsync("Happy hour E2E");
        await Page.Locator("#promotion-value").FillAsync("15");
        await Button(editor, "Lưu promotion").ClickAsync();
        await Expect(editor).ToBeHiddenAsync();
        await Expect(row).ToContainTextAsync("15%");
        await Button(row, "Tắt").ClickAsync();
        await Expect(row).ToContainTextAsync("Tạm tắt");
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/promotions");
        row = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Happy hour E2E" });
        await Expect(row).ToHaveCountAsync(1);
        await Expect(row).ToContainTextAsync("15%");
        await Expect(row).ToContainTextAsync("Tạm tắt");
        await Button(row, "Bật").ClickAsync();
        await Expect(row).ToContainTextAsync("Đang bật");
    }

    [Test]
    public async Task Live_cart_applies_promotion_and_coupon_reserves_releases_then_consumes_once()
    {
        await Start();
        await CreateProduct();
        await Navigate("/promotions");
        await Button("Thêm promotion").ClickAsync();
        await Page.Locator("#promotion-label").FillAsync("Tự động tại quầy");
        await Button(Dialog("promotion-editor"), "Lưu promotion").ClickAsync();
        await Expect(Dialog("promotion-editor")).ToBeHiddenAsync();

        await Button("Thêm coupon").ClickAsync();
        var couponEditor = Dialog("coupon-editor");
        await Page.Locator("#coupon-admin-code").FillAsync("LIVE10");
        await Page.Locator("#coupon-admin-label").FillAsync("Coupon live");
        await couponEditor.Locator("[data-slot='field']").Filter(new() { HasText = "Cho cộng dồn" }).GetByRole(AriaRole.Switch).ClickAsync();
        await Button(couponEditor, "Lưu coupon").ClickAsync();
        await Expect(couponEditor).ToBeHiddenAsync();

        await Navigate("/");
        await AddToCart();
        var discounts = Dialog("discounts-promotions");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Giảm giá & khuyến mãi", Exact = true }).ClickAsync();
        await Expect(discounts.GetByText("Tự động tại quầy", new() { Exact = true })).ToBeVisibleAsync();
        await Page.Locator("#coupon-code").FillAsync("INVALID");
        await discounts.GetByRole(AriaRole.Button, new() { Name = "Áp dụng", Exact = true }).First.ClickAsync();
        await Expect(discounts.GetByRole(AriaRole.Alert)).ToContainTextAsync("không tồn tại");
        await Page.Locator("#coupon-code").FillAsync("live-10");
        await discounts.GetByRole(AriaRole.Button, new() { Name = "Áp dụng", Exact = true }).First.ClickAsync();
        await Expect(discounts.GetByText("Coupon LI***10 hợp lệ", new() { Exact = false })).ToBeVisibleAsync();
        await Button(discounts, "Đóng").ClickAsync();

        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Thanh toán", Exact = true })).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-checkout-stage]")).ToHaveAttributeAsync("data-checkout-stage", "ready");
        await Button("Quay lại bán hàng").ClickAsync();
        await Button("Hoàn tất").ClickAsync();
        await PayCash();

        await Navigate("/promotions");
        var couponRow = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "LIVE10" });
        await Expect(couponRow).ToContainTextAsync("1 / ∞");
    }

    [Test]
    public async Task Loyalty_redeem_live_reserves_points_and_discounts_exact_amount_before_payment()
    {
        var data = await ArrangeLiveLoyaltyPromotionCartAsync("US2704", productPrice: "100000", couponValue: 10_000m, redeemPoints: 5);

        var cart = Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart", Exact = true });
        await Expect(cart).ToContainTextAsync("Tự động US2704");
        await Expect(cart).ToContainTextAsync("Coupon");
        await Expect(cart).ToContainTextAsync("Dùng điểm");
        await Expect(cart).ToContainTextAsync("10.000 ₫");
        await Expect(cart).ToContainTextAsync("5.000 ₫");
        await Expect(cart).ToContainTextAsync("81.540 ₫");

        var ledger = await LoyaltyEntriesAsync(data.CustomerId);
        Assert.That(ledger.Where(entry => entry.Type == LoyaltyLedgerEntryType.Reserve).Sum(entry => entry.Points), Is.EqualTo(-5));
        Assert.That(ledger.Any(entry => entry.Type == LoyaltyLedgerEntryType.Redeem), Is.False, "Redeem must not be committed before payment.");
        Assert.That(await new SqliteLoyaltyLedger(DatabasePath).AvailablePointsAsync(data.CustomerId), Is.EqualTo(95));
    }

    [Test]
    public async Task Coupon_and_loyalty_release_before_payment_allows_exact_reuse_without_paid_side_effects()
    {
        var data = await ArrangeLiveLoyaltyPromotionCartAsync("US2706", productPrice: "100000", couponValue: 10_000m, redeemPoints: 5);

        await Page.GetByLabel("Xóa toàn bộ giỏ hàng").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart", Exact = true })).ToContainTextAsync("Chạm vào một món");

        var afterCancelCoupons = await new SqliteCouponStore(DatabasePath).AllAsync();
        Assert.That(afterCancelCoupons.Single(coupon => coupon.Code == data.CouponCode).Used, Is.EqualTo(0), "Coupon must not be consumed by a cancelled pre-payment cart.");
        var afterCancelLedger = await LoyaltyEntriesAsync(data.CustomerId);
        Assert.That(afterCancelLedger.Where(entry => entry.Type == LoyaltyLedgerEntryType.Reserve).Sum(entry => entry.Points), Is.EqualTo(-5));
        Assert.That(afterCancelLedger.Where(entry => entry.Type == LoyaltyLedgerEntryType.Release).Sum(entry => entry.Points), Is.EqualTo(5));
        Assert.That(await new SqliteLoyaltyLedger(DatabasePath).AvailablePointsAsync(data.CustomerId), Is.EqualTo(100));

        await AddToCart(product: data.ProductName);
        await AttachCustomerAsync(data.CustomerPhone);
        await ApplyCouponAndRedeemAsync(data.CouponCode, 5);
        var cart = Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart", Exact = true });
        await Expect(cart).ToContainTextAsync("Dùng điểm");
        await Expect(cart).ToContainTextAsync("81.540 ₫");
        await Button("Hoàn tất").ClickAsync();
        await PayCash();

        var paidCoupons = await new SqliteCouponStore(DatabasePath).AllAsync();
        Assert.That(paidCoupons.Single(coupon => coupon.Code == data.CouponCode).Used, Is.EqualTo(1));
    }

    [Test]
    public async Task Paid_coupon_and_loyalty_refund_reverses_usage_once_with_exact_ledgers()
    {
        var data = await ArrangeLiveLoyaltyPromotionCartAsync("US2707", productPrice: "100000", couponValue: 10_000m, redeemPoints: 5);
        await Button("Hoàn tất").ClickAsync();
        var orderCode = await PayCash();

        var paidCoupons = await new SqliteCouponStore(DatabasePath).AllAsync();
        Assert.That(paidCoupons.Single(coupon => coupon.Code == data.CouponCode).Used, Is.EqualTo(1));
        var paidLedger = await LoyaltyEntriesAsync(data.CustomerId);
        Assert.That(paidLedger.Where(entry => entry.Type == LoyaltyLedgerEntryType.Reserve).Sum(entry => entry.Points), Is.EqualTo(-5));
        Assert.That(paidLedger.Count(entry => entry.Type == LoyaltyLedgerEntryType.Redeem), Is.EqualTo(1));

        await Navigate("/financial-corrections");
        await Page.Locator("button[data-target='financial-correction-editor']").ClickAsync();
        var dialog = Dialog("financial-correction-editor");
        await dialog.Locator("#correction-order-code").FillAsync(orderCode);
        await Button(dialog, "Kiểm tra đơn").ClickAsync();
        await Button(dialog, "Hoàn một phần").ClickAsync();
        await dialog.Locator("#refund-line-0").ClickAsync();
        await dialog.Locator("#correction-reason").FillAsync("US27 refund reversal E2E");
        await Button(dialog, "Xác nhận hủy / hoàn tiền").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Alert).Filter(new() { HasText = $"Đã ghi Hoàn một phần cho {orderCode}" })).ToBeVisibleAsync();

        var refundedCoupons = await new SqliteCouponStore(DatabasePath).AllAsync();
        Assert.That(refundedCoupons.Single(coupon => coupon.Code == data.CouponCode).Used, Is.EqualTo(0), "Coupon consumption must be reversed exactly once after refund.");
        var refundedLedger = await LoyaltyEntriesAsync(data.CustomerId);
        var reverseEntries = refundedLedger.Where(entry => entry.Type == LoyaltyLedgerEntryType.Reverse).ToArray();
        Assert.That(reverseEntries, Has.Length.EqualTo(2), "Refund reverses both the redeemed reservation and the earned points exactly once.");
        Assert.That(reverseEntries.Count(entry => entry.Points == 5), Is.EqualTo(1), "Redeemed points must be refunded exactly once.");
        Assert.That(reverseEntries.Count(entry => entry.Points == -755), Is.EqualTo(1), "Earned points from the refunded paid order must be clawed back exactly once.");
        Assert.That(await new SqliteLoyaltyLedger(DatabasePath).AvailablePointsAsync(data.CustomerId), Is.EqualTo(100));
    }

    [Test]
    public async Task Disabled_unavailable_and_stacking_rules_explain_exact_application()
    {
        await Start();
        var productName = "Trà stacking US2709";
        await CreateProduct(productName, "100000");
        var now = DateTimeOffset.Now;
        var store = new SqlitePromotionStore(DatabasePath);
        await store.SaveAsync(new PromotionRule("promo-us2709-10", "US2709-BILL10", PriceAdjustmentKind.Percentage, 10m, now.AddDays(-1), now.AddDays(1), true, 0m, "us27-stack", false, 10));
        await store.SaveAsync(new PromotionRule("promo-us2709-5", "US2709-BILL5", PriceAdjustmentKind.Percentage, 5m, now.AddDays(-1), now.AddDays(1), true, 0m, "us27-stack", false, 20));
        await store.SaveAsync(new PromotionRule("promo-us2709-off", "US2709-OFF", PriceAdjustmentKind.Percentage, 20m, now.AddDays(-1), now.AddDays(1), false, 0m, "us27-off", true, 30));
        await store.SaveAsync(new PromotionRule("promo-us2709-min", "US2709-MIN", PriceAdjustmentKind.Percentage, 50m, now.AddDays(-1), now.AddDays(1), true, 200_000m, "us27-min", true, 40));

        await Navigate("/");
        await AddToCart(product: productName);
        var cart = Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart", Exact = true });
        await Expect(cart).ToContainTextAsync("US2709-BILL10");
        await Expect(cart).ToContainTextAsync("10.000 ₫");
        await Expect(cart).ToContainTextAsync("97.200 ₫");
        await Expect(cart).Not.ToContainTextAsync("US2709-BILL5");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Giảm giá & khuyến mãi", Exact = true }).ClickAsync();
        var discounts = Dialog("discounts-promotions");
        await Expect(discounts.GetByText("Không được chọn trong nhóm us27-stack", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(discounts.GetByText("Đang tạm tắt", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(discounts.GetByText("Cần thêm 100.000 ₫", new() { Exact = false })).ToBeVisibleAsync();
        await Button(discounts, "Đóng").ClickAsync();

        await store.SaveAsync(new PromotionRule("promo-us2709-5", "US2709-BILL5", PriceAdjustmentKind.Percentage, 5m, now.AddDays(-1), now.AddDays(1), true, 0m, "us27-extra", false, 21));
        await Page.GetByLabel("Xóa toàn bộ giỏ hàng").ClickAsync();
        await AddToCart(product: productName);
        cart = Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart", Exact = true });
        await Expect(cart).ToContainTextAsync("US2709-BILL10");
        await Expect(cart).ToContainTextAsync("US2709-BILL5");
        await Expect(cart).ToContainTextAsync("91.800 ₫");
        await Expect(cart).Not.ToContainTextAsync("-0 ₫");
    }

    [Test]
    public async Task Promotion_invalid_values_stay_open_and_cancel_does_not_create_rule()
    {
        await Start(route: "/promotions");
        await Button("Thêm promotion").ClickAsync();
        var editor = Dialog("promotion-editor");
        await Button(editor, "Lưu promotion").ClickAsync();
        await Expect(editor.GetByRole(AriaRole.Alert)).ToContainTextAsync("Tên promotion là bắt buộc");
        await Page.Locator("#promotion-label").FillAsync("Invalid E2E");
        await Page.Locator("#promotion-value").FillAsync("101");
        await Button(editor, "Lưu promotion").ClickAsync();
        await Expect(editor.GetByRole(AriaRole.Alert)).ToContainTextAsync("100%");
        await Page.Locator("#promotion-value").FillAsync("10");
        await PickDate("promotion-start", DateOnly.FromDateTime(DateTime.Today.AddDays(8)));
        await Button(editor, "Lưu promotion").ClickAsync();
        await Expect(editor.GetByRole(AriaRole.Alert)).ToContainTextAsync("Thời gian");
        await Button(editor, "Hủy").ClickAsync();
        await Expect(editor).ToBeHiddenAsync();
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Invalid E2E" })).ToHaveCountAsync(0);

        await Button("Thêm coupon").ClickAsync();
        var couponEditor = Dialog("coupon-editor");
        await couponEditor.Locator("#coupon-admin-code").FillAsync("AB");
        await couponEditor.Locator("#coupon-admin-label").FillAsync("Coupon invalid E2E");
        await Button(couponEditor, "Lưu coupon").ClickAsync();
        var codeField = couponEditor.Locator("#coupon-admin-code").Locator("xpath=ancestor::*[@data-slot='field'][1]");
        await Expect(codeField).ToContainTextAsync("Mã coupon phải có ít nhất 3 ký tự.");
        await Expect(codeField.GetByRole(AriaRole.Alert)).ToContainTextAsync("Mã coupon phải có ít nhất 3 ký tự.");
        await Button(couponEditor, "Hủy").ClickAsync();
    }

    private string DatabasePath => Path.Combine(App.DataDirectory, "pos.db3");

    private async Task<LiveLoyaltyData> ArrangeLiveLoyaltyPromotionCartAsync(string suffix, string productPrice, decimal couponValue, int redeemPoints)
    {
        await Start();
        var productName = $"Trà promo {suffix}";
        await CreateProduct(productName, productPrice);
        var customerId = $"customer-{suffix.ToLowerInvariant()}";
        var phone = "090" + suffix[^4..] + "27";
        var couponCode = $"CP{suffix}";
        var now = DateTimeOffset.Now;
        await new SqliteCustomerStore(DatabasePath).SaveAsync(new Customer(customerId, phone, $"Khách {suffix}", "Thành viên"));
        await new SqliteLoyaltyLedger(DatabasePath).AddEntryAsync(new LoyaltyLedgerEntry(
            $"seed-{suffix}", customerId, $"SEED-{suffix}", LoyaltyLedgerEntryType.Earn, 100, 0m,
            $"seed-{suffix}", "system", "seed-shift", "Seed điểm E2E", now.AddMinutes(-10)));
        await new SqlitePromotionStore(DatabasePath).SaveAsync(new PromotionRule(
            $"promo-{suffix}", $"Tự động {suffix}", PriceAdjustmentKind.Percentage, 10m,
            now.AddDays(-1), now.AddDays(1), true, 0m, $"group-{suffix}", true, 10));
        await new SqliteCouponStore(DatabasePath).SaveAsync(new Coupon(
            $"coupon-{suffix}", couponCode, $"Coupon {suffix}", PriceAdjustmentKind.FixedAmount, couponValue,
            now.AddDays(-1), now.AddDays(1), true, 0m, 1, 0, true));

        await Navigate("/");
        await AddToCart(product: productName);
        await AttachCustomerAsync(phone);
        await ApplyCouponAndRedeemAsync(couponCode, redeemPoints);
        return new(customerId, phone, productName, couponCode);
    }

    private async Task AttachCustomerAsync(string phone)
    {
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Thành viên" }).ClickAsync();
        var dialog = Dialog("customer-lookup");
        await dialog.Locator("#customer-phone-search").FillAsync(phone);
        await Expect(dialog.GetByText("100 điểm", new() { Exact = false })).ToBeVisibleAsync();
        await Button(dialog, "Gắn").ClickAsync();
        await Button(dialog, "Đóng").ClickAsync();
    }

    private async Task ApplyCouponAndRedeemAsync(string couponCode, int points)
    {
        await Page.GetByRole(AriaRole.Button, new() { Name = "Giảm giá & khuyến mãi", Exact = true }).ClickAsync();
        var discounts = Dialog("discounts-promotions");
        await Expect(discounts.GetByText("Khả dụng: 100 điểm", new() { Exact = false })).ToBeVisibleAsync();
        await discounts.Locator("#coupon-code").FillAsync(couponCode.ToLowerInvariant());
        await discounts.GetByRole(AriaRole.Button, new() { Name = "Áp dụng", Exact = true }).First.ClickAsync();
        await Expect(discounts.GetByText("hợp lệ", new() { Exact = false })).ToBeVisibleAsync();
        var pointsText = points.ToString(System.Globalization.CultureInfo.InvariantCulture);
        await discounts.Locator("#loyalty-points").FillAsync(pointsText);
        await discounts.Locator("#loyalty-points").EvaluateAsync("(el, value) => { el.value = value; el.dispatchEvent(new Event('input', { bubbles: true })); el.dispatchEvent(new Event('change', { bubbles: true })); }", pointsText);
        var redeem = Button(discounts, "Đổi điểm");
        await Expect(redeem).ToBeEnabledAsync();
        await redeem.ClickAsync(new() { Force = true });
        await Expect(Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart", Exact = true })).ToContainTextAsync("Dùng điểm");
        await Button(discounts, "Đóng").ClickAsync();
    }

    private async Task<IReadOnlyList<LoyaltyLedgerEntry>> LoyaltyEntriesAsync(string customerId) =>
        await new SqliteLoyaltyLedger(DatabasePath).EntriesAsync(customerId);

    private sealed record LiveLoyaltyData(string CustomerId, string CustomerPhone, string ProductName, string CouponCode);
}
