using System.Text;
using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

/// <summary>
/// Real-app (native WebView2) coverage for SPEC-vat-menu-management CAP-1/3/4/5/6: shop-wide VAT rate + pricing mode,
/// inclusive extraction (25.000 ₫ at 10% => VAT 2.273 ₫, total 25.000 ₫), hidden VAT row at 0%, field-local validation,
/// restart persistence and immutable snapshots of saved bills.
/// </summary>
[TestFixture]
public sealed class WebViewVatPolicyTests : WebViewFeatureFixture
{
    private const string Price = "25000";
    private const string SavedMessage = "Đã lưu chính sách VAT cho toàn cửa hàng.";

    private ILocator Cart => Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart" });
    private ILocator CartTotal => Cart.GetByText("Tổng", new() { Exact = true }).Locator("xpath=following-sibling::span");
    private ILocator CheckoutSummary => Page.Locator("aside[aria-label='Tóm tắt đơn hàng']");
    private ILocator CheckoutTotal => CheckoutSummary.GetByText("Tổng", new() { Exact = true }).Locator("xpath=following-sibling::span");
    private string DatabasePath => Path.Combine(App.DataDirectory, "pos.db3");
    private Task<VatPolicy> PolicyAsync() => new SqliteSettingsStore(DatabasePath).GetVatPolicyAsync();

    private ILocator ModeRadio(bool inclusive) => Page.Locator(inclusive ? "#vat-mode-inclusive" : "#vat-mode-exclusive");
    private async Task PickModeAsync(bool inclusive)
    {
        await Page.Locator(inclusive ? "label[for='vat-mode-inclusive']" : "label[for='vat-mode-exclusive']").ClickAsync();
        await Expect(ModeRadio(inclusive)).ToBeCheckedAsync();
    }

    private async Task OpenSettingsAsync()
    {
        await Navigate("/settings");
        await Expect(Page.Locator("#vat-rate")).ToBeVisibleAsync(new() { Timeout = 30_000 });
    }

    /// <summary>Saves the shop-wide policy through the Settings card; a mode change goes through the confirmation alert.</summary>
    private async Task SaveVatAsync(string rate, bool? inclusive = null)
    {
        await OpenSettingsAsync();
        var before = await PolicyAsync();
        await Page.Locator("#vat-rate").FillAsync(rate);
        var modeChanges = inclusive is { } wanted && (wanted ? VatPricingMode.TaxInclusive : VatPricingMode.TaxExclusive) != before.Mode;
        if (inclusive is { } mode) await PickModeAsync(mode);
        await Button("Lưu VAT").ClickAsync();
        if (modeChanges)
        {
            await Expect(Page.Locator("#vat-mode-confirm")).ToBeVisibleAsync();
            await Button(Page.Locator("#vat-mode-confirm"), "Xác nhận đổi").ClickAsync();
            await Expect(Page.Locator("#vat-mode-confirm")).ToHaveCountAsync(0);
        }
        else await Expect(Page.Locator("#vat-mode-confirm")).ToHaveCountAsync(0);
        await Expect(Page.Locator("p[role='status']").Filter(new() { HasText = SavedMessage })).ToBeVisibleAsync();
        // The status line of an earlier save can still be on screen (same-route navigation keeps the component), so
        // wait for the store itself to show the new revision before asserting it is exactly one higher.
        VatPolicy after = before;
        for (var attempt = 0; attempt < 50 && after.Revision == before.Revision; attempt++)
        {
            await Task.Delay(100);
            after = await PolicyAsync();
        }
        Assert.That(after.Revision, Is.EqualTo(before.Revision + 1), "A save writes exactly one new policy revision.");
    }

    private async Task CreateProductAtAsync(string price = Price)
    {
        await Navigate("/menu-management");
        await CreateProduct(price: price);
        await Navigate("/");
        await AwaitSalesAsync();
    }

    private async Task<string> PayExactAsync(string amount)
    {
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-", new() { Timeout = 15_000 });
        var code = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await Button(amount).First.ClickAsync();
        await Button("Xác nhận thanh toán").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync(new() { Timeout = 30_000 });
        return code;
    }

    private async Task<ILocator> OpenOrderDetailAsync(string code)
    {
        await Navigate("/orders");
        await Page.Locator($"button[data-target='order-{code}']").ClickAsync();
        var detail = Dialog("order-" + code);
        await Expect(detail).ToBeVisibleAsync();
        return detail;
    }

    private async Task<string> ReadReceiptAsync(string code)
    {
        var folder = Path.Combine(App.DataDirectory, "receipts");
        string[] files = [];
        for (var attempt = 0; attempt < 100 && files.Length == 0; attempt++)
        {
            files = Directory.Exists(folder) ? Directory.GetFiles(folder, code + "-*.txt") : [];
            if (files.Length == 0) await Task.Delay(100);
        }
        Assert.That(files, Is.Not.Empty, $"No receipt preview for {code} under {folder}.");
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(1258).GetString(await File.ReadAllBytesAsync(files.OrderBy(path => path, StringComparer.Ordinal).First()))
            .Normalize(NormalizationForm.FormC);
    }

    private async Task<Order> PaidOrderAsync(string code) =>
        (await new SqliteOrderStore(DatabasePath).ByDateAsync(DateOnly.FromDateTime(DateTime.Today))).Single(order => order.Code == code);

    // ---- 1. Exclusive default -------------------------------------------------------------------------------

    [Test]
    public async Task Exclusive_is_the_default_and_25000_at_10_percent_totals_27500_with_a_vat_row()
    {
        await Start("open-shift", "/settings");
        await Expect(Page.Locator("#vat-rate")).ToHaveValueAsync("8");
        await Expect(ModeRadio(inclusive: false)).ToBeCheckedAsync();
        await Expect(ModeRadio(inclusive: true)).Not.ToBeCheckedAsync();
        Assert.That((await PolicyAsync()).Mode, Is.EqualTo(VatPricingMode.TaxExclusive));

        await SaveVatAsync("10"); // Mode unchanged => no confirmation alert.
        Assert.That(await PolicyAsync(), Has.Property(nameof(VatPolicy.Rate)).EqualTo(0.10m).And.Property(nameof(VatPolicy.Mode)).EqualTo(VatPricingMode.TaxExclusive));
        await Expect(Page.Locator("#vat-mode-example")).ToContainTextAsync("cộng VAT " + Money.Format(2_500m));
        await Expect(Page.Locator("#vat-mode-example")).ToContainTextAsync("khách trả " + Money.Format(27_500m));

        await CreateProductAtAsync();
        await AddToCart();
        await Expect(Cart.Locator("[data-vat-row]")).ToHaveCountAsync(1);
        await Expect(Cart.Locator("[data-vat-row]")).ToContainTextAsync("Thuế (VAT 10%)");
        await Expect(Cart.Locator("[data-vat-row]")).ToContainTextAsync(Money.Format(2_500m));
        await Expect(CartTotal).ToHaveTextAsync(Money.Format(27_500m));

        await Button("Hoàn tất").ClickAsync();
        await Expect(CheckoutSummary.Locator("[data-vat-row]")).ToContainTextAsync("VAT 10%");
        await Expect(CheckoutSummary.Locator("[data-vat-row]")).Not.ToContainTextAsync("Đã gồm");
        await Expect(CheckoutSummary.Locator("[data-vat-row]")).ToContainTextAsync(Money.Format(2_500m));
        await Expect(CheckoutTotal).ToHaveTextAsync(Money.Format(27_500m));
        var code = await PayExactAsync(Money.Format(27_500m));
        var order = await PaidOrderAsync(code);
        Assert.Multiple(() =>
        {
            Assert.That(order.Total, Is.EqualTo(27_500m));
            Assert.That(order.Tax, Is.EqualTo(2_500m));
            Assert.That(order.VatRate, Is.EqualTo(0.10m));
            Assert.That(order.VatMode, Is.EqualTo(VatPricingMode.TaxExclusive));
        });
    }

    // ---- 2. Switch to inclusive, confirmation, restart, checkout/order detail/receipt ----------------------------

    [Test]
    public async Task Inclusive_mode_needs_confirmation_persists_across_restart_and_extracts_2273_from_25000()
    {
        await Start("open-shift", "/settings");
        await SaveVatAsync("10");
        await CreateProductAtAsync(); // The catalogue number 25.000 is never converted by a mode change.
        var exclusive = await PolicyAsync();

        // Choosing the inclusive mode only updates the worked example until the administrator confirms.
        await OpenSettingsAsync();
        await PickModeAsync(inclusive: true);
        await Expect(Page.Locator("#vat-mode-example")).ToContainTextAsync("khách trả " + Money.Format(25_000m));
        await Expect(Page.Locator("#vat-mode-example")).ToContainTextAsync("VAT " + Money.Format(2_273m));
        await Expect(Page.Locator("#vat-mode-example")).ToContainTextAsync("giá chưa thuế " + Money.Format(22_727m));

        // Hủy keeps the old mode and nothing is saved.
        await Button("Lưu VAT").ClickAsync();
        var confirm = Page.Locator("#vat-mode-confirm");
        await Expect(confirm).ToBeVisibleAsync();
        await Expect(Button(confirm, "Xác nhận đổi")).ToBeVisibleAsync();
        await Expect(Button(confirm, "Hủy")).ToBeVisibleAsync();
        Assert.That(await PolicyAsync(), Is.EqualTo(exclusive), "The confirmation alert alone must not save anything.");
        await Button(confirm, "Hủy").ClickAsync();
        await Expect(confirm).ToHaveCountAsync(0);
        await Expect(ModeRadio(inclusive: false)).ToBeCheckedAsync();
        Assert.That(await PolicyAsync(), Is.EqualTo(exclusive), "Hủy must keep the saved policy untouched.");
        await Navigate("/orders");
        await OpenSettingsAsync();
        await Expect(ModeRadio(inclusive: false)).ToBeCheckedAsync();
        await Expect(Page.Locator("#vat-rate")).ToHaveValueAsync("10");

        // Xác nhận đổi saves rate + mode + revision in one write.
        await PickModeAsync(inclusive: true);
        await Button("Lưu VAT").ClickAsync();
        await Button(confirm, "Xác nhận đổi").ClickAsync();
        await Expect(Page.Locator("p[role='status']").Filter(new() { HasText = SavedMessage })).ToBeVisibleAsync();
        var inclusive = await PolicyAsync();
        Assert.Multiple(() =>
        {
            Assert.That(inclusive.Mode, Is.EqualTo(VatPricingMode.TaxInclusive));
            Assert.That(inclusive.Rate, Is.EqualTo(0.10m));
            Assert.That(inclusive.Revision, Is.EqualTo(exclusive.Revision + 1));
        });

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await OpenSettingsAsync();
        await Expect(ModeRadio(inclusive: true)).ToBeCheckedAsync();
        await Expect(Page.Locator("#vat-rate")).ToHaveValueAsync("10");
        Assert.That(await PolicyAsync(), Is.EqualTo(inclusive), "Restart preserves rate, mode and revision.");

        await Navigate("/");
        await AwaitSalesAsync();
        await AddToCart();
        await Expect(Cart.Locator("[data-vat-row]")).ToHaveCountAsync(1);
        await Expect(Cart.Locator("[data-vat-row]")).ToContainTextAsync("Đã gồm VAT 10%");
        await Expect(Cart.Locator("[data-vat-row]")).ToContainTextAsync(Money.Format(2_273m));
        await Expect(CartTotal).ToHaveTextAsync(Money.Format(25_000m));

        await Button("Hoàn tất").ClickAsync();
        await Expect(CheckoutSummary.Locator("[data-vat-row]")).ToContainTextAsync("Đã gồm VAT 10%");
        await Expect(CheckoutSummary.Locator("[data-vat-row]")).ToContainTextAsync(Money.Format(2_273m));
        await Expect(CheckoutTotal).ToHaveTextAsync(Money.Format(25_000m));
        var code = await PayExactAsync(Money.Format(25_000m));

        var order = await PaidOrderAsync(code);
        Assert.Multiple(() =>
        {
            Assert.That(order.Total, Is.EqualTo(25_000m));
            Assert.That(order.Tax, Is.EqualTo(2_273m));
            Assert.That(order.VatMode, Is.EqualTo(VatPricingMode.TaxInclusive));
            Assert.That(order.VatRate, Is.EqualTo(0.10m));
        });

        var detail = await OpenOrderDetailAsync(code);
        var totals = detail.GetByRole(AriaRole.Region, new() { Name = "Tổng tiền hóa đơn" });
        await Expect(totals.Locator("[data-vat-row]")).ToContainTextAsync("Đã gồm VAT 10%");
        await Expect(totals.Locator("[data-vat-row]")).ToContainTextAsync(Money.Format(2_273m));
        await Expect(totals).ToContainTextAsync(Money.Format(25_000m));

        var receipt = await ReadReceiptAsync(code);
        Assert.That(receipt, Does.Contain("Đã gồm VAT 10%"));
        Assert.That(receipt, Does.Match(@"Đã gồm VAT 10%\s+2\.273"));
        Assert.That(receipt, Does.Match(@"TỔNG CỘNG\s+25\.000"));
        Assert.That(receipt, Does.Not.Contain("Thuế VAT"));
    }

    // ---- 3. Rate 0% in both modes --------------------------------------------------------------------------------

    [TestCase(false)]
    [TestCase(true)]
    public async Task Zero_rate_hides_the_vat_row_on_every_transactional_surface_but_keeps_the_policy(bool inclusive)
    {
        await Start("open-shift", "/settings");
        await SaveVatAsync("0", inclusive);
        await CreateProductAtAsync();
        await AddToCart();
        await Expect(CartTotal).ToHaveTextAsync(Money.Format(25_000m));
        await Expect(Cart.Locator("[data-vat-row]")).ToHaveCountAsync(0);
        await Expect(Cart.GetByText("VAT")).ToHaveCountAsync(0);

        await Button("Hoàn tất").ClickAsync();
        await Expect(CheckoutTotal).ToHaveTextAsync(Money.Format(25_000m));
        await Expect(Page.Locator("[data-vat-row]")).ToHaveCountAsync(0);
        await Expect(CheckoutSummary.GetByText("VAT")).ToHaveCountAsync(0);
        var code = await PayExactAsync(Money.Format(25_000m));

        var detail = await OpenOrderDetailAsync(code);
        var totals = detail.GetByRole(AriaRole.Region, new() { Name = "Tổng tiền hóa đơn" });
        await Expect(totals).ToContainTextAsync(Money.Format(25_000m));
        await Expect(detail.Locator("[data-vat-row]")).ToHaveCountAsync(0);
        await Expect(totals.GetByText("VAT")).ToHaveCountAsync(0);

        var receipt = await ReadReceiptAsync(code);
        Assert.That(receipt, Does.Not.Contain("VAT"));
        Assert.That(receipt, Does.Match(@"TỔNG CỘNG\s+25\.000"));

        // Presentation only: the snapshot and the Settings configuration keep the rate and the selected mode.
        var order = await PaidOrderAsync(code);
        Assert.Multiple(() =>
        {
            Assert.That(order.Total, Is.EqualTo(25_000m));
            Assert.That(order.Tax, Is.EqualTo(0m));
            Assert.That(order.VatRate, Is.EqualTo(0m));
            Assert.That(order.VatMode, Is.EqualTo(inclusive ? VatPricingMode.TaxInclusive : VatPricingMode.TaxExclusive));
        });
        await OpenSettingsAsync();
        await Expect(Page.Locator("#vat-rate")).ToHaveValueAsync("0");
        await Expect(ModeRadio(inclusive)).ToBeCheckedAsync();
    }

    // ---- 4. Validation ------------------------------------------------------------------------------------------

    [TestCase("10,555", "VAT chỉ có tối đa 2 chữ số thập phân.")]
    [TestCase("10.555", "VAT chỉ có tối đa 2 chữ số thập phân.")]
    [TestCase("10,5.5", "Chỉ dùng một dấu thập phân")]
    [TestCase("abc", "Mức VAT chỉ gồm chữ số và một dấu thập phân.")]
    [TestCase("101", "VAT phải nằm trong khoảng từ 0 đến 100%.")]
    [TestCase("-1", "Mức VAT chỉ gồm chữ số và một dấu thập phân.")]
    [TestCase("", "Nhập mức VAT từ 0 đến 100%.")]
    public async Task Invalid_rate_shows_a_field_local_error_and_saves_nothing(string value, string expectedError)
    {
        await Start("open-shift", "/settings");
        await Expect(Page.Locator("#vat-rate")).ToHaveValueAsync("8");
        var before = await PolicyAsync();

        await Page.Locator("#vat-rate").FillAsync(value);
        await Button("Lưu VAT").ClickAsync();

        var error = Page.Locator("#vat-rate-error");
        await Expect(error).ToBeVisibleAsync();
        await Expect(error).ToContainTextAsync(expectedError);
        await Expect(Page.Locator("#vat-rate")).ToHaveAttributeAsync("aria-invalid", "true");
        await Expect(Page.Locator("#vat-rate")).ToHaveAttributeAsync("aria-describedby", "vat-rate-error");
        await Expect(error).ToHaveAttributeAsync("role", "alert");
        // Field-local: the error sits in the same Field as the input, directly below it, and no success message appears.
        await Expect(Page.Locator("[data-slot='field']").Filter(new() { Has = Page.Locator("#vat-rate") }).Locator("#vat-rate-error")).ToHaveCountAsync(1);
        await Expect(Page.Locator("p[role='status']").Filter(new() { HasText = SavedMessage })).ToHaveCountAsync(0);
        await Expect(Page.Locator("#vat-mode-confirm")).ToHaveCountAsync(0);
        Assert.That(await PolicyAsync(), Is.EqualTo(before), "A rejected rate must not write any policy.");

        await Navigate("/orders");
        await OpenSettingsAsync();
        await Expect(Page.Locator("#vat-rate")).ToHaveValueAsync("8");
        await Expect(Page.Locator("#vat-rate-error")).ToHaveCountAsync(0);
    }

    [Test]
    public async Task Invalid_rate_with_a_mode_change_neither_asks_for_confirmation_nor_saves_the_mode()
    {
        await Start("open-shift", "/settings");
        var before = await PolicyAsync();
        await Page.Locator("#vat-rate").FillAsync("100,5");
        await PickModeAsync(inclusive: true);
        await Button("Lưu VAT").ClickAsync();
        await Expect(Page.Locator("#vat-rate-error")).ToContainTextAsync("VAT phải nằm trong khoảng từ 0 đến 100%.");
        await Expect(Page.Locator("#vat-mode-confirm")).ToHaveCountAsync(0);
        Assert.That(await PolicyAsync(), Is.EqualTo(before));
        await Navigate("/orders");
        await OpenSettingsAsync();
        await Expect(ModeRadio(inclusive: false)).ToBeCheckedAsync();
        await Expect(Page.Locator("#vat-rate")).ToHaveValueAsync("8");
    }

    [Test]
    public async Task Decimal_comma_and_dot_are_accepted_and_the_vi_vn_value_survives_restart()
    {
        await Start("open-shift", "/settings");
        await SaveVatAsync("10,25");
        Assert.That((await PolicyAsync()).Rate, Is.EqualTo(0.1025m));
        await OpenSettingsAsync();
        await Expect(Page.Locator("#vat-rate")).ToHaveValueAsync("10,25");

        await SaveVatAsync("10.5");
        Assert.That((await PolicyAsync()).Rate, Is.EqualTo(0.105m));
        await Navigate("/orders"); // Re-enter Settings so the saved value is re-read and formatted for vi-VN.
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Đơn hàng", Exact = true })).ToBeVisibleAsync();
        await OpenSettingsAsync();
        await Expect(Page.Locator("#vat-rate")).ToHaveValueAsync("10,5");

        await SaveVatAsync("10,25");
        await CreateProductAtAsync();
        await AddToCart();
        // 25.000 × 10,25% = 2.562,5 ₫ rounds half away from zero once on the order base.
        await Expect(Cart.Locator("[data-vat-row]")).ToContainTextAsync("Thuế (VAT 10.25%)"); // Vat.Label formats with the invariant culture
        await Expect(Cart.Locator("[data-vat-row]")).ToContainTextAsync(Money.Format(2_563m));
        await Expect(CartTotal).ToHaveTextAsync(Money.Format(27_563m));

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await OpenSettingsAsync();
        await Expect(Page.Locator("#vat-rate")).ToHaveValueAsync("10,25");
        Assert.That((await PolicyAsync()).Rate, Is.EqualTo(0.1025m));
    }

    // ---- 5. A saved bill keeps the policy it captured ------------------------------------------------------------

    [Test]
    public async Task Policy_change_does_not_reprice_a_saved_bill_but_applies_to_the_next_new_cart()
    {
        await Start("open-shift", "/settings");
        await SaveVatAsync("10");
        await CreateProductAtAsync();
        await AddToCart();
        await Expect(CartTotal).ToHaveTextAsync(Money.Format(27_500m));
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Bill đang mở" }).First.ClickAsync();
        await Expect(Page.GetByTestId("open-bill")).ToHaveCountAsync(1);
        await Expect(Page.GetByTestId("open-bill")).ToContainTextAsync(Money.Format(27_500m));

        await SaveVatAsync("10", inclusive: true); // The shop now enters prices with VAT included.
        Assert.That((await PolicyAsync()).Mode, Is.EqualTo(VatPricingMode.TaxInclusive));

        await Navigate("/bills");
        await Expect(Page.GetByTestId("open-bill")).ToHaveCountAsync(1);
        await Expect(Page.GetByTestId("open-bill")).ToContainTextAsync(Money.Format(27_500m));
        await Page.GetByTestId("open-bill").GetByRole(AriaRole.Button, new() { Name = "Chọn", Exact = true }).ClickAsync();
        await Expect(Page.GetByTestId("bill-editor")).ToContainTextAsync(Money.Format(27_500m));
        await Button("Mở bill bán hàng").ClickAsync();
        await AwaitSalesAsync();
        await Expect(CartTotal).ToHaveTextAsync(Money.Format(27_500m));
        await Expect(Cart.Locator("[data-vat-row]")).ToContainTextAsync("Thuế (VAT 10%)");
        await Expect(Cart.Locator("[data-vat-row]")).Not.ToContainTextAsync("Đã gồm");
        await Expect(Cart.Locator("[data-vat-row]")).ToContainTextAsync(Money.Format(2_500m));

        await Button("Hoàn tất").ClickAsync();
        await Expect(CheckoutSummary.Locator("[data-vat-row]")).ToContainTextAsync("VAT 10%");
        await Expect(CheckoutSummary.Locator("[data-vat-row]")).Not.ToContainTextAsync("Đã gồm");
        await Expect(CheckoutTotal).ToHaveTextAsync(Money.Format(27_500m));
        var code = await PayExactAsync(Money.Format(27_500m));
        var oldBill = await PaidOrderAsync(code);
        Assert.Multiple(() =>
        {
            Assert.That(oldBill.Total, Is.EqualTo(27_500m));
            Assert.That(oldBill.Tax, Is.EqualTo(2_500m));
            Assert.That(oldBill.VatMode, Is.EqualTo(VatPricingMode.TaxExclusive));
        });

        // The next brand-new cart uses the current inclusive policy.
        await AddToCart();
        await Expect(CartTotal).ToHaveTextAsync(Money.Format(25_000m));
        await Expect(Cart.Locator("[data-vat-row]")).ToContainTextAsync("Đã gồm VAT 10%");
        await Expect(Cart.Locator("[data-vat-row]")).ToContainTextAsync(Money.Format(2_273m));
    }

    [Test]
    public async Task Changing_the_policy_leaves_a_completed_order_detail_and_receipt_untouched()
    {
        await Start("open-shift", "/settings");
        await SaveVatAsync("10");
        await CreateProductAtAsync();
        await AddToCart();
        await Button("Hoàn tất").ClickAsync();
        var code = await PayExactAsync(Money.Format(27_500m));

        await SaveVatAsync("0", inclusive: true);
        var detail = await OpenOrderDetailAsync(code);
        var totals = detail.GetByRole(AriaRole.Region, new() { Name = "Tổng tiền hóa đơn" });
        await Expect(totals.Locator("[data-vat-row]")).ToContainTextAsync("Thuế (VAT 10%)");
        await Expect(totals.Locator("[data-vat-row]")).ToContainTextAsync(Money.Format(2_500m));
        await Expect(totals).ToContainTextAsync(Money.Format(27_500m));
        var order = await PaidOrderAsync(code);
        Assert.Multiple(() =>
        {
            Assert.That(order.VatRate, Is.EqualTo(0.10m));
            Assert.That(order.VatMode, Is.EqualTo(VatPricingMode.TaxExclusive));
            Assert.That(order.Total, Is.EqualTo(27_500m));
        });
        var receipt = await ReadReceiptAsync(code);
        Assert.That(receipt, Does.Match(@"Thuế VAT 10%\s+2\.500"));
        Assert.That(receipt, Does.Match(@"TỔNG CỘNG\s+27\.500"));
    }
}
