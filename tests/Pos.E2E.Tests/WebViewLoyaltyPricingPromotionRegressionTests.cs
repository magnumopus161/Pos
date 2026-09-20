using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

/// <summary>
/// Đợt 4: US-07 (lưu + validation loyalty), US-24 (dialog phụ thu),
/// US-27 (coupon ngắn), US-23 (tên đặt bàn trống), US-32 (trùng tên món).
/// Trước đây chỉ manual PASS. DB/profile/WebView2 riêng.
/// </summary>
[TestFixture, NonParallelizable, Category("WebView"), Category("Functional")]
public sealed class WebViewLoyaltyPricingPromotionRegressionTests : WebViewFeatureFixture
{
    [Test]
    public async Task Loyalty_policy_save_persists_and_invalid_boundaries_are_rejected()
    {
        // US07-01 + US07-09: lưu cấu hình hợp lệ rồi thử ngưỡng 0.
        await Start(route: "/settings");
        await EnableFeature("Bật module khách hàng (US-6)");
        await Button("Lưu tính năng").ClickAsync();
        await DismissToasts();

        await Page.Locator("#loyalty-basis").SelectOptionAsync("ItemCount");
        await Page.Locator("#loyalty-item-points").FillAsync("7");
        await Page.Locator("#loyalty-value").FillAsync("1000");
        await Page.Locator("#loyalty-min").FillAsync("7");
        await Page.Locator("#loyalty-step").FillAsync("2");
        await Page.Locator("#loyalty-tier-period").FillAsync("90");
        await Button("Lưu loyalty").ClickAsync();
        await Expect(Page.GetByText("Đã lưu cấu hình loyalty.", new() { Exact = false })).ToBeVisibleAsync();
        await Page.ReloadAsync();
        await Expect(Page.Locator("#loyalty-min")).ToHaveValueAsync("7");

        // US07-09: từng boundary bị chặn và policy hợp lệ trước đó không bị ghi đè một phần.
        var invalidCases = new[]
        {
            (Id: "#loyalty-item-points", Invalid: "-1", Saved: "7", Error: "Điểm mỗi món không được âm."),
            (Id: "#loyalty-value", Invalid: "0", Saved: "1000", Error: "Giá trị đổi điểm phải lớn hơn 0."),
            (Id: "#loyalty-min", Invalid: "0", Saved: "7", Error: "Điểm đổi tối thiểu phải từ 1."),
            (Id: "#loyalty-step", Invalid: "0", Saved: "2", Error: "Bước đổi điểm phải từ 1."),
            (Id: "#loyalty-tier-period", Invalid: "0", Saved: "90", Error: "Kỳ xét hạng phải từ 1 đến 3660 ngày.")
        };
        foreach (var item in invalidCases)
        {
            await Page.Locator(item.Id).FillAsync(item.Invalid);
            await Button("Lưu loyalty").ClickAsync();
            await Expect(Page.GetByText(item.Error, new() { Exact = false })).ToBeVisibleAsync();
            await Page.ReloadAsync();
            await Expect(Page.Locator(item.Id)).ToHaveValueAsync(item.Saved);
        }
    }

    [Test]
    public async Task Loyalty_redemption_invalid_boundaries_stay_disabled_and_do_not_write_ledger()
    {
        // US07-10: chưa gắn khách, 0, âm, vượt điểm và sai bước đổi đều không redeem.
        await Start();
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var productName = $"Tra redemption {suffix}";
        await CreateProduct(productName, "20000");
        var customerId = $"customer-{suffix}";
        var phone = $"0913{Random.Shared.Next(100000, 999999)}";
        var databasePath = Path.Combine(App.DataDirectory, "pos.db3");
        await new SqliteCustomerStore(databasePath).SaveAsync(new Customer(customerId, phone, $"Khach redemption {suffix}", "Thành viên"));
        await new SqliteLoyaltyLedger(databasePath).AddEntryAsync(new LoyaltyLedgerEntry(
            $"seed-{suffix}", customerId, $"SEED-{suffix}", LoyaltyLedgerEntryType.Earn, 3, 0m,
            $"seed-{suffix}", "system", "seed-shift", "Seed 3 điểm", DateTimeOffset.Now));
        await new SqliteSettingsStore(databasePath).SetLoyaltyPolicyAsync(new LoyaltyPolicy(
            RedemptionVndPerPoint: 1_000m, MinimumRedemptionPoints: 2, RedemptionStepPoints: 2));

        await Navigate("/");
        await AddToCart(product: productName);
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Giảm giá & khuyến mãi" }).ClickAsync();
        var discounts = Dialog("discounts-promotions");
        await Expect(discounts.Locator("#loyalty-points")).ToBeDisabledAsync();
        await Expect(Button(discounts, "Đổi điểm")).ToBeDisabledAsync();
        await Button(discounts, "Đóng").ClickAsync();

        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Thành viên" }).ClickAsync();
        var customerDialog = Dialog("customer-lookup");
        await customerDialog.Locator("#customer-phone-search").FillAsync(phone);
        await Expect(customerDialog.GetByText("3 điểm", new() { Exact = false })).ToBeVisibleAsync();
        await Button(customerDialog, "Gắn").ClickAsync();
        await Button(customerDialog, "Đóng").ClickAsync();
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Giảm giá & khuyến mãi" }).ClickAsync();
        await Expect(discounts).ToContainTextAsync("Khả dụng: 3 điểm");

        foreach (var invalid in new[] { "0", "-1", "3", "4" })
        {
            await SetImmediateValue(discounts.Locator("#loyalty-points"), invalid);
            await Expect(Button(discounts, "Đổi điểm")).ToBeDisabledAsync();
        }
        await SetImmediateValue(discounts.Locator("#loyalty-points"), "2");
        await Expect(Button(discounts, "Đổi điểm")).ToBeEnabledAsync();
        Assert.That((await new SqliteLoyaltyLedger(databasePath).EntriesAsync(customerId)).Count, Is.EqualTo(1));
        await Expect(Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart", Exact = true })).Not.ToContainTextAsync("Dùng điểm");
    }

    [Test]
    public async Task Customer_tier_rename_migrates_assignment_blocks_delete_and_survives_restart()
    {
        // US07-14: catalog hạng là nguồn combobox; rename migrate khách; hạng đang dùng không được xóa.
        await Start(route: "/settings");
        await EnableFeature("Bật module khách hàng (US-6)");
        await Button("Lưu tính năng").ClickAsync();
        await DismissToasts();
        await Navigate("/customers");

        var suffix = Guid.NewGuid().ToString("N")[..6];
        var tierName = $"ZZ UAT {suffix}";
        var renamedTier = $"ZZ VIP {suffix}";
        var customerName = $"Khách tier {suffix}";
        var phone = $"0912{Random.Shared.Next(100000, 999999)}";

        await Page.Locator("#new-customer-tier-category").FillAsync(tierName);
        await Button("Thêm hạng").ClickAsync();
        var tierInput = Page.Locator("input[aria-label='Tên hạng thành viên']").Last;
        await Expect(tierInput).ToHaveValueAsync(tierName);

        await Page.Locator("#new-customer-name").FillAsync(customerName);
        await Page.Locator("#new-customer-phone").FillAsync(phone);
        await ChooseCombobox("new-customer-tier", tierName);
        await Button("Thêm khách").ClickAsync();
        await Expect(Page.GetByLabel("Tên khách hàng").First).ToHaveValueAsync(customerName);
        await Expect(Page.GetByLabel("Hạng khách hàng", new() { Exact = true }).First).ToContainTextAsync(tierName);

        tierInput = Page.Locator("input[aria-label='Tên hạng thành viên']").Last;
        await tierInput.FillAsync(renamedTier);
        await tierInput.Locator("xpath=..").GetByRole(AriaRole.Button, new() { Name = "Lưu", Exact = true }).ClickAsync();
        await Expect(Page.GetByLabel("Hạng khách hàng", new() { Exact = true }).First).ToContainTextAsync(renamedTier);
        await DismissToasts();

        tierInput = Page.Locator("input[aria-label='Tên hạng thành viên']").Last;
        await tierInput.Locator("xpath=..").GetByRole(AriaRole.Button, new() { Name = "Xóa", Exact = true }).ClickAsync();
        await Expect(Page.Locator(".toastify").First).ToContainTextAsync("Không thể xóa hạng đang được gán cho khách hàng.");
        await Expect(tierInput).ToHaveValueAsync(renamedTier);

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/customers");
        await Expect(Page.GetByLabel("Tên khách hàng").First).ToHaveValueAsync(customerName);
        await Expect(Page.GetByLabel("Hạng khách hàng", new() { Exact = true }).First).ToContainTextAsync(renamedTier);
    }

    [Test]
    public async Task Service_charge_editor_opens_with_expected_fields()
    {
        // US24-08 (partial): dialog phụ thu mở đúng với các field mã/giá trị/ngày.
        // Validation ngày đảo ngược "Hiệu lực từ phải nhỏ hơn hoặc bằng hiệu lực đến."
        // được phủ ở focused pricing run; đây là hồi quy chống mất dialog/field.
        await Start(route: "/pricing");
        await Button("Phụ thu").ClickAsync();
        await Expect(Page.GetByText("Thêm phụ thu", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.Locator("#charge-code")).ToBeVisibleAsync();
        await Expect(Page.Locator("#charge-value")).ToBeVisibleAsync();
        await Expect(Page.Locator("#charge-from")).ToBeVisibleAsync();
    }

    [Test]
    public async Task Coupon_short_code_is_rejected_field_local()
    {
        // US27-08 (manual core): mã coupon "AB" báo field-local, không tạo rule.
        await Start(route: "/promotions");
        await Button("Thêm coupon").ClickAsync();
        await Expect(Page.Locator("#coupon-admin-code")).ToBeVisibleAsync();
        await Page.Locator("#coupon-admin-code").FillAsync("AB");
        await Button("Lưu coupon").ClickAsync();
        await Expect(Page.GetByText("Mã coupon phải có ít nhất 3 ký tự.", new() { Exact = true })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Booking_empty_customer_name_is_rejected_field_local()
    {
        // US23-02: tên khách trống báo field-local, không tạo booking.
        await Start(route: "/reservations");
        await Button("Tạo booking").ClickAsync();
        await Expect(Page.Locator("#reservation-customer-name")).ToBeVisibleAsync();
        await Page.Locator("#reservation-customer-name").FillAsync("");
        await Button("Lưu booking").ClickAsync();
        await Expect(Page.GetByText("Tên khách phải từ 1 đến 120 ký tự.", new() { Exact = true })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Menu_duplicate_product_name_is_rejected()
    {
        // US32-02: trùng tên món báo lỗi, không tạo món thứ hai.
        await Start();
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var name = $"Món trùng REG {suffix}";
        await CreateProduct(name);
        await Expect(Button("Sửa món " + name)).ToBeVisibleAsync();

        await Page.Locator("button[data-target='menu-product-editor']:visible").First.ClickAsync();
        await Page.Locator("#product-name").FillAsync(name);
        await Page.Locator("#product-price").FillAsync("50000");
        await Page.GetByLabel("Chọn danh mục món", new() { Exact = true }).ClickAsync();
        await Page.Locator("#product-category-list [data-slot='combobox-item']").Filter(new() { HasText = "Trà E2E" }).ClickAsync();
        await Button(Dialog("menu-product-editor"), "Thêm món").ClickAsync();
        await Expect(Page.GetByText("Tên món đã tồn tại.", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Button("Sửa món " + name)).ToHaveCountAsync(1);
    }

    private static async Task SetImmediateValue(ILocator locator, string value)
    {
        await locator.FillAsync(value);
        await locator.EvaluateAsync("(el, next) => { el.value = next; el.dispatchEvent(new Event('input', { bubbles: true })); el.dispatchEvent(new Event('change', { bubbles: true })); }", value);
    }

    private async Task EnableFeature(string label)
    {
        var toggle = Page.Locator("[data-slot='field']").Filter(new() { HasText = label }).Locator("input[role='switch']");
        if (!await toggle.IsCheckedAsync()) await toggle.ClickAsync();
    }

    private async Task DismissToasts()
    {
        await Expect(Page.Locator(".toastify").First).ToBeVisibleAsync();
        await Page.EvaluateAsync("() => document.querySelectorAll('.toastify').forEach(toast => toast.remove())");
        await Expect(Page.Locator(".toastify")).ToHaveCountAsync(0);
    }
}
