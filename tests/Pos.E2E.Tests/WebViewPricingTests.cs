using System.Text.RegularExpressions;
using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewPricingTests : WebViewFeatureFixture
{
    [Test]
    public async Task Published_price_book_and_service_charge_apply_and_survive_restart()
    {
        await Start();
        await CreateProduct(price: "50000");
        await Navigate("/pricing");

        await Button("Bảng giá").ClickAsync();
        var book = Dialog("price-book-editor");
        await Page.Locator("#pricing-book-code").FillAsync("TAKEAWAY-E2E");
        await Page.Locator("#pricing-book-name").FillAsync("Giá mang đi E2E");
        await ChooseCombobox("pricing-book-product", Product);
        await Page.Locator("#pricing-book-price").FillAsync("40000");
        await Button(book, "Thêm/cập nhật món").ClickAsync();
        await Expect(book).ToContainTextAsync(Product);
        await Expect(book).ToContainTextAsync("40.000 ₫");
        await Page.Locator("#pricing-book-reason").FillAsync("Kiểm thử US-24");
        await Button(book, "Xem xung đột").ClickAsync();
        await Button(book, "Phát hành").ClickAsync();
        await Expect(book).ToBeHiddenAsync();
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Giá mang đi E2E" })).ToContainTextAsync("Đã phát hành");

        await Button("Phụ thu").ClickAsync();
        var charge = Dialog("service-charge-editor");
        await Page.Locator("#charge-code").FillAsync("SERVICE-E2E");
        await Page.Locator("#charge-name").FillAsync("Phí phục vụ E2E");
        await Page.Locator("#charge-value").FillAsync("10");
        await Page.Locator("#charge-reason").FillAsync("Kiểm thử US-24");
        await Button(charge, "Xem xung đột").ClickAsync();
        await Button(charge, "Phát hành").ClickAsync();
        await Expect(charge).ToBeHiddenAsync();

        var chargeRow = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Phí phục vụ E2E" });
        await chargeRow.GetByRole(AriaRole.Button, new() { Name = "Sửa", Exact = true }).ClickAsync();
        await Expect(Page.Locator("#charge-value")).ToHaveValueAsync("10");
        await Button(charge, "Hủy").ClickAsync();
        await Button("Phụ thu").ClickAsync();
        await Expect(Page.Locator("#charge-value")).ToHaveValueAsync("5");
        await Expect(Page.Locator("#charge-branch")).ToHaveValueAsync("*");
        await Expect(Page.Locator("#charge-priority")).ToHaveValueAsync("0");
        await Button(charge, "Hủy").ClickAsync();

        await Navigate("/");
        await AddToCart();
        await Expect(Page.GetByText("Phụ thu · Phí phục vụ E2E", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.Locator("aside")).ToContainTextAsync("40.000 ₫");
        await Expect(Page.Locator("aside")).ToContainTextAsync("4.000 ₫");

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/pricing");
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Giá mang đi E2E" })).ToContainTextAsync("Đã phát hành");
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Phí phục vụ E2E" })).ToContainTextAsync("Đã phát hành");
    }

    [Test]
    public async Task Contextually_priced_new_bill_opens_checkout_and_cart_clear_starts_another_bill()
    {
        await Start();
        var product = "Trà bill snapshot E2E";
        await CreateProduct(product, price: "50000");
        await Navigate("/pricing");
        await PublishPriceBook("BILL-SNAPSHOT-E2E", "Giá bill snapshot E2E", "40000", "Kiểm thử snapshot bill", product);

        await Navigate("/");
        await AddToCart(product: product);
        await Expect(Page.Locator("aside")).ToContainTextAsync("40.000 ₫");
        await Button("Hoàn tất").ClickAsync();

        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Thanh toán", Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Không mở được thanh toán", new() { Exact = false })).ToHaveCountAsync(0);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Quay lại bán hàng", Exact = true }).ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Xóa toàn bộ giỏ hàng", Exact = true })).ToBeVisibleAsync();

        await Page.GetByRole(AriaRole.Button, new() { Name = "Xóa toàn bộ giỏ hàng", Exact = true }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/$"));
        await Expect(Page.GetByText("Chạm vào một món bên trái để bắt đầu đơn hàng.", new() { Exact = true })).ToBeVisibleAsync();

        await Navigate("/bills");
        await Expect(Page.GetByTestId("open-bill")).ToHaveCountAsync(1);
        await Expect(Page.GetByTestId("open-bill")).ToContainTextAsync("1 món");
    }

    [Test]
    public async Task Fixed_non_taxable_service_charge_stacks_with_percentage_and_empty_cart_has_no_fixed_charge()
    {
        await Start();
        await ObserveAsync("US24-06: tạo món niêm yết 50.000 ₫ và price book còn 40.000 ₫");
        var product = "Trà stack E2E";
        await CreateProduct(product, price: "50000");
        await Navigate("/pricing");
        await PublishPriceBook("STACK-BOOK-E2E", "Giá stack E2E", "40000", "Kiểm thử US-24 fixed charge", product);
        await ObserveAsync("Tạo phụ thu 10% taxable");
        await PublishServiceCharge("STACK-PERCENT-E2E", "Phí phần trăm E2E", "Percentage", "Taxable", "10", "service", "Kiểm thử US-24 percentage charge");
        await ObserveAsync("Tạo phụ thu cố định 5.000 ₫ non-taxable ở group packaging");
        await PublishServiceCharge("STACK-FIXED-E2E", "Bao bì E2E", "FixedAmount", "NonTaxable", "5000", "packaging", "Kiểm thử US-24 fixed charge");

        await ObserveAsync("Vào bán hàng: cart trống chưa có phụ thu cố định");
        await Navigate("/");
        var cart = Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart", Exact = true });
        await Expect(cart).Not.ToContainTextAsync("Bao bì E2E");
        await ObserveAsync("Thêm món: cart phải có giá 40.000 ₫, phụ thu 10% là 4.000 ₫ và phụ thu cố định 5.000 ₫");
        await AddToCart(product: product);
        await Expect(Page.GetByText("Phụ thu · Phí phần trăm E2E", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Phụ thu · Bao bì E2E", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(cart).ToContainTextAsync("40.000 ₫");
        await Expect(cart).ToContainTextAsync("4.000 ₫");
        await Expect(cart).ToContainTextAsync("5.000 ₫");
        await ObserveAsync("US24-06 đạt: fixed non-taxable stack với percentage và không sinh khi cart trống");
    }

    [Test]
    public async Task Override_price_recalculates_percentage_service_charge()
    {
        await Start();
        await ObserveAsync("US24-07: tạo món, price book 40.000 ₫ và phụ thu phần trăm 10%");
        var product = "Trà override E2E";
        await CreateProduct(product, price: "50000");
        await Navigate("/pricing");
        await PublishPriceBook("OVERRIDE-BOOK-E2E", "Giá override E2E", "40000", "Kiểm thử US-24 override", product);
        await PublishServiceCharge("OVERRIDE-SERVICE-E2E", "Phí override E2E", "Percentage", "Taxable", "10", "service", "Kiểm thử US-24 override service");

        await ObserveAsync("Thêm món vào cart: price book áp 40.000 ₫, service charge là 4.000 ₫");
        await Navigate("/");
        await AddToCart(product: product);
        var cart = Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart", Exact = true });
        await Expect(cart).ToContainTextAsync("40.000 ₫");
        await Expect(cart).ToContainTextAsync("4.000 ₫");
        await ObserveAsync("Override giá món xuống 30.000 ₫ có reason; phụ thu 10% phải tính lại thành 3.000 ₫");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Đổi giá " + product, Exact = true }).ClickAsync();
        var editor = Dialog("price-override-editor");
        await Page.Locator("#override-unit-price").FillAsync("30000");
        await Page.Locator("#override-reason").FillAsync("UAT US24 override");
        await Button(editor, "Xác nhận đổi giá").ClickAsync();
        await Expect(editor).ToBeHiddenAsync();
        await Expect(cart).ToContainTextAsync("30.000 ₫");
        await Expect(cart).ToContainTextAsync("3.000 ₫");
        await Expect(cart).Not.ToContainTextAsync("4.000 ₫");
        await ObserveAsync("US24-07 đạt: price book trước, override sau, phụ thu tính trên giá sau override; audit/payment snapshot covered by Permissioned_price_override_requires_reason_and_is_audited_after_payment");
    }

    [Test]
    public async Task Dine_in_only_price_rule_does_not_apply_to_takeaway_cart()
    {
        await Start();
        await ObserveAsync("Mở app và tạo món giá niêm yết 50.000 ₫");
        await CreateProduct(price: "50000");
        await ObserveAsync("Vào /pricing để tạo rule chỉ áp dụng Tại bàn");
        await Navigate("/pricing");

        await Button("Bảng giá").ClickAsync();
        var book = Dialog("price-book-editor");
        await ObserveAsync("Dialog bảng giá mở; tắt Mang đi/Giao hàng, chỉ giữ Tại bàn");
        await Page.Locator("#pricing-book-code").FillAsync("DINEIN-ONLY-E2E");
        await Page.Locator("#pricing-book-name").FillAsync("Giá chỉ tại bàn E2E");
        await book.GetByText("Mang đi", new() { Exact = true }).ClickAsync();
        await book.GetByText("Giao hàng", new() { Exact = true }).ClickAsync();
        await ChooseCombobox("pricing-book-product", Product);
        await Page.Locator("#pricing-book-price").FillAsync("30000");
        await Button(book, "Thêm/cập nhật món").ClickAsync();
        await Page.Locator("#pricing-book-reason").FillAsync("Kiểm thử US-24 disabled scope");
        await ObserveAsync("Preview và phát hành rule chỉ Tại bàn");
        await Button(book, "Xem xung đột").ClickAsync();
        await Button(book, "Phát hành").ClickAsync();
        await Expect(book).ToBeHiddenAsync();
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Giá chỉ tại bàn E2E" })).ToContainTextAsync("Đã phát hành");

        await ObserveAsync("Chuyển sang bán hàng Mang đi mặc định; rule Tại bàn không được áp dụng");
        await Navigate("/");
        await AddToCart();
        var cart = Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart", Exact = true });
        await Expect(cart).ToContainTextAsync("50.000 ₫");
        await Expect(cart).Not.ToContainTextAsync("30.000 ₫");
        await ObserveAsync("Cart giữ giá niêm yết 50.000 ₫, không dùng giá rule ngoài kênh");
    }

    [Test]
    public async Task Permissioned_price_override_requires_reason_and_is_audited_after_payment()
    {
        await Start();
        await CreateProduct(price: "50000");
        await Navigate("/");
        await AddToCart();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Đổi giá " + Product, Exact = true }).ClickAsync();
        var editor = Dialog("price-override-editor");
        await Page.Locator("#override-unit-price").FillAsync("30000");
        await Button(editor, "Xác nhận đổi giá").ClickAsync();
        await Expect(editor.GetByText("Lý do đổi giá là bắt buộc.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(editor.Locator("#override-reason")).ToHaveAttributeAsync("aria-invalid", "true");
        await Page.Locator("#override-reason").FillAsync("Khách hợp đồng E2E");
        await Button(editor, "Xác nhận đổi giá").ClickAsync();
        await Expect(editor).ToBeHiddenAsync();
        await Expect(Page.Locator("aside")).ToContainTextAsync("30.000 ₫");
        await Button("Hoàn tất").ClickAsync();
        var code = await PayCash();
        await Navigate("/pricing");
        await Expect(Page.GetByText("PriceOverride", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Page.GetByText(code, new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Khách hợp đồng E2E", new() { Exact = false })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Cashier_price_override_requires_one_time_manager_credentials_and_audits_both_actors()
    {
        const string cashier = "cashier-price-e2e";
        await Start();
        await CreateProduct(price: "50000");
        await Navigate("/users");
        await Button("Thêm tài khoản").ClickAsync();
        var userEditor = Dialog("user-editor-dialog");
        var inputs = userEditor.Locator("input:not([type='hidden'])");
        await inputs.Nth(0).FillAsync("Thu ngân duyệt giá E2E");
        await inputs.Nth(1).FillAsync(cashier);
        await inputs.Nth(2).FillAsync(Password);
        await inputs.Nth(3).FillAsync(Password);
        await userEditor.Locator("[data-slot='combobox-trigger']").ClickAsync();
        await Page.Locator("#user-role-list [data-slot='combobox-item']").Filter(new() { HasText = "Thu ngân" }).ClickAsync();
        await Button(userEditor, "Lưu tài khoản").ClickAsync();
        await Expect(userEditor).ToBeHiddenAsync();

        await Navigate("/logout");
        await Login(cashier);
        await OpenShift();
        await Navigate("/");
        await AddToCart();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Đổi giá " + Product, Exact = true }).ClickAsync();
        var editor = Dialog("price-override-editor");
        await Page.Locator("#override-unit-price").FillAsync("30000");
        await Page.Locator("#override-reason").FillAsync("Xử lý khiếu nại E2E");
        await Button(editor, "Xác nhận đổi giá").ClickAsync();
        await Expect(Page.GetByText("Nhập tài khoản và mật khẩu quản lý để duyệt đổi giá.", new() { Exact = true })).ToBeVisibleAsync();
        await Page.Locator("#override-approval-username").FillAsync("admin-e2e");
        await Page.Locator("#override-approval-password").FillAsync("sai-mat-khau");
        await Button(editor, "Xác nhận đổi giá").ClickAsync();
        await Expect(Page.GetByText(Pos.Core.ManagerApprovalService.GenericApprovalFailure, new() { Exact = true })).ToBeVisibleAsync();
        await Page.Locator("#override-approval-password").FillAsync(Password);
        await Button(editor, "Xác nhận đổi giá").ClickAsync();
        await Expect(editor).ToBeHiddenAsync();
        await Expect(Page.Locator("aside")).ToContainTextAsync("30.000 ₫");

        await Button("Hoàn tất").ClickAsync();
        var code = await PayCash();
        var database = Path.Combine(App.DataDirectory, "pos.db3");
        var audits = await new Pos.Data.SqlitePricingStore(database).AuditAsync();
        var audit = audits.Single(item => item.Action == "PriceOverride" && item.SafeSummary.Contains(code, StringComparison.Ordinal));
        var manager = await new Pos.Data.SqliteUserStore(database).FindByUsernameAsync("ADMIN-E2E");
        Assert.That(audit.ActorName, Is.EqualTo("Thu ngân duyệt giá E2E"));
        Assert.That(audit.SafeSummary, Does.Contain(manager!.Id));
        Assert.That(audit.Reason, Is.EqualTo("Xử lý khiếu nại E2E"));
    }

    private async Task PublishPriceBook(string code, string name, string price, string reason, string product = Product)
    {
        await Button("Bảng giá").ClickAsync();
        var book = Dialog("price-book-editor");
        await Page.Locator("#pricing-book-code").FillAsync(code);
        await Page.Locator("#pricing-book-name").FillAsync(name);
        await ChooseCombobox("pricing-book-product", product);
        await Page.Locator("#pricing-book-price").FillAsync(price);
        await Button(book, "Thêm/cập nhật món").ClickAsync();
        await Page.Locator("#pricing-book-reason").FillAsync(reason);
        await Button(book, "Xem xung đột").ClickAsync();
        await Button(book, "Phát hành").ClickAsync();
        await Expect(book).ToBeHiddenAsync();
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = name })).ToContainTextAsync("Đã phát hành");
    }

    private async Task PublishServiceCharge(string code, string name, string kind, string vat, string value, string group, string reason)
    {
        await Button("Phụ thu").ClickAsync();
        var charge = Dialog("service-charge-editor");
        await Page.Locator("#charge-code").FillAsync(code);
        await Page.Locator("#charge-name").FillAsync(name);
        await Page.Locator("#charge-kind").SelectOptionAsync(kind);
        await Page.Locator("#charge-vat").SelectOptionAsync(vat);
        await Page.Locator("#charge-value").FillAsync(value);
        await Page.Locator("#charge-group").FillAsync(group);
        await Page.Locator("#charge-reason").FillAsync(reason);
        await Button(charge, "Xem xung đột").ClickAsync();
        await Button(charge, "Phát hành").ClickAsync();
        await Expect(charge).ToBeHiddenAsync();
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = name })).ToContainTextAsync("Đã phát hành");
    }

    private static async Task ObserveAsync(string message)
    {
        TestContext.Progress.WriteLine("[observe] " + message);
        if (int.TryParse(Environment.GetEnvironmentVariable("POS_E2E_STEP_DELAY_MS"), out var delay) && delay > 0)
        {
            await Task.Delay(delay);
        }
    }

    [Test]
    public async Task Publish_requires_reason_fresh_preview_and_version_bump_for_published_rules()
    {
        await Start();
        await CreateProduct(price: "50000");
        await Navigate("/pricing");
        await Button("Bảng giá").ClickAsync();
        var editor = Dialog("price-book-editor");
        await Expect(Page.Locator("#pricing-book-start")).ToHaveAttributeAsync("data-slot", "input");
        await Expect(Page.Locator("#pricing-book-start")).ToHaveAttributeAsync("type", "time");
        await Expect(Page.Locator("#pricing-book-start")).ToHaveAttributeAsync("step", "60");
        await Expect(Page.Locator("#pricing-book-end")).ToHaveAttributeAsync("type", "time");
        await Expect(Page.Locator("#pricing-book-zone")).ToContainTextAsync("Máy · UTC");
        await Page.Locator("#pricing-book-code").FillAsync("RECOVERY-E2E");
        await Page.Locator("#pricing-book-name").FillAsync("Recovery E2E");
        await ChooseCombobox("pricing-book-product", Product);
        await Page.Locator("#pricing-book-price").FillAsync("42000");
        await Button(editor, "Thêm/cập nhật món").ClickAsync();
        await Page.Locator("#pricing-book-reason").FillAsync("Kiểm thử recovery US-24");
        await Button(editor, "Xem xung đột").ClickAsync();
        await Page.Locator("#pricing-book-priority").FillAsync("3");
        await Button(editor, "Phát hành").ClickAsync();
        await Expect(editor.GetByText("Dữ liệu đã thay đổi hoặc chưa preview", new() { Exact = false })).ToBeVisibleAsync();
        await Button(editor, "Xem xung đột").ClickAsync();
        await Button(editor, "Phát hành").ClickAsync();
        await Expect(editor).ToBeHiddenAsync();
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Recovery E2E" })).ToContainTextAsync("Đã phát hành");

        await Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Recovery E2E" })
            .GetByRole(AriaRole.Button, new() { Name = "Sửa", Exact = true }).ClickAsync();
        await Page.Locator("#pricing-book-name").FillAsync("Recovery E2E sửa cùng version");
        await Page.Locator("#pricing-book-reason").FillAsync("Thử sửa rule đã phát hành");
        await Button(editor, "Lưu nháp").ClickAsync();
        await Expect(editor.GetByText("Rule đã phát hành là bất biến", new() { Exact = false })).ToBeVisibleAsync();
        await Page.Locator("#pricing-book-version").FillAsync("2");
        await Button(editor, "Xem xung đột").ClickAsync();
        await Button(editor, "Phát hành").ClickAsync();
        await Expect(editor).ToBeHiddenAsync();
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Recovery E2E sửa cùng version" })).ToContainTextAsync("v2");
    }
}
