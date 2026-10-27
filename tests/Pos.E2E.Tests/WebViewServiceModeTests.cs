using System.Text;
using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

/// <summary>
/// Real-app (native WebView2) coverage for SPEC-service-mode-unassigned-dinein: `Tại chỗ` (SalesChannel.DineIn without a
/// table) as a first-class service mode, the new-cart default, two-phase transitions, kitchen/cup-label/bill/receipt
/// labels and the pricing-management channel naming.
/// </summary>
[TestFixture]
public sealed class WebViewServiceModeTests : WebViewFeatureFixture
{
    private const string DropWarning = "Đổi hình thức phục vụ đã bỏ";
    private const string TableOption = "Sảnh E2E · Bàn E2E 1 · Trống";

    private ILocator Cart => Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart" });
    private ILocator CartHeader => Cart.Locator("[data-slot='card-header']");
    private ILocator CartTotal => Cart.GetByText("Tổng", new() { Exact = true }).Locator("xpath=following-sibling::span");
    private ILocator Lines => Cart.Locator("[data-slot='item']");
    private ILocator CheckoutHeader => Page.Locator("header").Filter(new() { Has = Page.GetByRole(AriaRole.Heading, new() { Name = "Thanh toán", Exact = true }) });
    private ILocator ModeControl => Page.Locator("#sales-service-location");
    private string DatabasePath => Path.Combine(App.DataDirectory, "pos.db3");
    private SqliteDiningTableStore TableStore => new(DatabasePath);

    private async Task StartSalesAsync()
    {
        await Start();
        await CreateProduct();
        await Navigate("/");
        await AwaitSalesAsync();
    }

    private async Task StartSalesWithOneTableAsync()
    {
        await Start("open-shift", "/tables");
        await CreateAreaAndTable("Sảnh E2E", "Bàn E2E 1");
        await Navigate("/menu-management");
        await CreateProduct();
        await Navigate("/");
        await AwaitSalesAsync();
    }

    private async Task CreateAreaAndTable(string areaName, string tableName)
    {
        await Page.Locator("#new-area-name").FillAsync(areaName);
        await Button("Thêm khu vực").ClickAsync();
        await Expect(Page.GetByLabel("Tên khu vực").First).ToHaveValueAsync(areaName);
        await ChooseCombobox("new-table-area", areaName);
        await Page.Locator("#new-table-name").FillAsync(tableName);
        await Button("Thêm bàn").ClickAsync();
        await Expect(Page.GetByLabel("Tên bàn").Last).ToHaveValueAsync(tableName);
    }

    private async Task ExpectModeAsync(string expected, params string[] absent)
    {
        await Expect(CartHeader).ToContainTextAsync(expected);
        await Expect(ModeControl).ToContainTextAsync(expected);
        foreach (var other in absent)
        {
            await Expect(CartHeader).Not.ToContainTextAsync(other);
            await Expect(ModeControl).Not.ToContainTextAsync(other);
        }
    }

    private async Task ApplyPresetDiscountAsync(string preset = "Giảm 10%")
    {
        await Page.Locator("button[data-target='discounts-promotions']").ClickAsync();
        await Page.Locator("#discount-reason").FillAsync("Ưu đãi E2E");
        await Page.Locator("#discount-reason").BlurAsync();
        await Button(Dialog("discounts-promotions"), preset).ClickAsync();
        await Button(Dialog("discounts-promotions"), "Đóng").ClickAsync();
        await Expect(Dialog("discounts-promotions")).ToBeHiddenAsync();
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

    private async Task<Order> PaidOrderAsync(string code) =>
        (await new SqliteOrderStore(DatabasePath).ByDateAsync(DateOnly.FromDateTime(DateTime.Today))).Single(order => order.Code == code);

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

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, string because)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (await condition()) return;
            await Task.Delay(100);
        }
        Assert.Fail("Timed out waiting for: " + because);
    }

    private async Task ExpectTableAsync(DiningTableStatus status)
    {
        await WaitUntilAsync(async () => (await TableStore.TablesAsync()).Single().Status == status, "table status " + status);
        Assert.That((await TableStore.TablesAsync()).Single().Status, Is.EqualTo(status));
    }

    // ---- 6. Zero areas/tables ---------------------------------------------------------------------------------

    [Test]
    public async Task Fresh_profile_without_tables_defaults_to_dine_in_and_checks_out_without_touching_any_table()
    {
        await StartSalesAsync();
        await ExpectModeAsync("Tại chỗ", "Mang đi");

        // Both shapes are offered even with zero areas/tables; no table entry exists.
        await ModeControl.ClickAsync();
        var items = Page.Locator("#sales-service-location-list [data-slot='combobox-item']");
        await Expect(items).ToHaveCountAsync(2);
        await Expect(items.Filter(new() { HasText = "Mang đi" })).ToHaveCountAsync(1);
        await Expect(items.Filter(new() { HasText = "Tại chỗ" })).ToHaveCountAsync(1);
        await Page.Keyboard.PressAsync("Escape");

        await AddToCart();
        await Expect(CartTotal).ToHaveTextAsync(Money.Format(54_000m));
        await Button("Hoàn tất").ClickAsync();
        await Expect(CheckoutHeader).ToContainTextAsync("Tại chỗ");
        await Expect(CheckoutHeader).Not.ToContainTextAsync("Mang đi");
        var code = await PayExactAsync(Money.Format(54_000m));

        // The empty cart after checkout defaults to `Tại chỗ` again (catalogue still has no table).
        await ExpectModeAsync("Tại chỗ", "Mang đi");

        var order = await PaidOrderAsync(code);
        Assert.Multiple(() =>
        {
            Assert.That(order.Status, Is.EqualTo(OrderStatus.Paid));
            Assert.That(order.SalesChannel, Is.EqualTo(SalesChannel.DineIn));
            Assert.That(order.DiningTableSnapshot, Is.Null, "Unassigned dine-in carries no table snapshot.");
            Assert.That(order.Total, Is.EqualTo(54_000m));
        });
        var receipt = await ReadReceiptAsync(code);
        Assert.That(receipt, Does.Contain("Phục vụ: Tại chỗ"));
        Assert.That(receipt, Does.Not.Contain("Mang đi"));
        Assert.That(receipt, Does.Not.Contain("Bàn"));

        // The order dialog does not render the channel itself; it still shows the paid order for the dine-in sale.
        await Navigate("/orders");
        await Page.Locator($"button[data-target='order-{code}']").ClickAsync();
        await Expect(Dialog("order-" + code)).ToContainTextAsync(Money.Format(54_000m));
        await Page.Keyboard.PressAsync("Escape");

        // Zero table writes: no area/table was created and nothing appears on the tables page.
        Assert.That(await TableStore.AreasAsync(), Is.Empty);
        Assert.That(await TableStore.TablesAsync(), Is.Empty);
        await Navigate("/tables");
        await Expect(Page.Locator("#new-area-name")).ToBeVisibleAsync();
        await Expect(Page.GetByLabel("Tên bàn")).ToHaveCountAsync(0);
        await Expect(Page.GetByLabel("Tên khu vực")).ToHaveCountAsync(0);
    }

    [Test]
    public async Task Fresh_profile_without_tables_can_still_sell_takeaway_with_the_unchanged_receipt_layout()
    {
        await StartSalesAsync();
        await ExpectModeAsync("Tại chỗ");
        await ChooseCombobox("sales-service-location", "Mang đi");
        await ExpectModeAsync("Mang đi", "Tại chỗ");
        await AddToCart();
        await Button("Hoàn tất").ClickAsync();
        await Expect(CheckoutHeader).ToContainTextAsync("Mang đi");
        var code = await PayExactAsync(Money.Format(54_000m));

        var order = await PaidOrderAsync(code);
        Assert.Multiple(() =>
        {
            Assert.That(order.SalesChannel, Is.EqualTo(SalesChannel.Takeaway));
            Assert.That(order.DiningTableSnapshot, Is.Null);
        });
        var receipt = await ReadReceiptAsync(code);
        Assert.That(receipt, Does.Not.Contain("Phục vụ:"), "Takeaway receipts keep their existing layout.");
        Assert.That(await TableStore.TablesAsync(), Is.Empty);
    }

    // ---- 7. One table configured --------------------------------------------------------------------------------

    [Test]
    public async Task With_a_table_the_default_is_takeaway_and_dine_in_stays_offered()
    {
        await StartSalesWithOneTableAsync();
        await ExpectModeAsync("Mang đi", "Tại chỗ");

        await ModeControl.ClickAsync();
        var items = Page.Locator("#sales-service-location-list [data-slot='combobox-item']");
        await Expect(items).ToHaveCountAsync(3);
        await Expect(items.Filter(new() { HasText = "Mang đi" })).ToHaveCountAsync(1);
        await Expect(items.Filter(new() { HasText = "Tại chỗ" })).ToHaveCountAsync(1);
        await Expect(items.Filter(new() { HasText = TableOption })).ToHaveCountAsync(1);
        await Page.Keyboard.PressAsync("Escape");
    }

    [Test]
    public async Task Mode_switches_keep_lines_drop_adjustments_only_when_the_channel_changes_and_leaving_a_table_returns_to_dine_in()
    {
        await StartSalesWithOneTableAsync();
        await ExpectModeAsync("Mang đi", "Tại chỗ");
        await AddToCart();
        await ApplyPresetDiscountAsync();
        await Expect(CartTotal).ToHaveTextAsync(Money.Format(48_600m));
        var untouched = (await TableStore.TablesAsync()).Single();

        // Mang đi -> Tại chỗ changes the channel: lines survive, the manual discount is dropped and named in a warning.
        await ChooseCombobox("sales-service-location", "Tại chỗ");
        await ExpectModeAsync("Tại chỗ", "Mang đi");
        await Expect(Page.Locator(".toastify").Filter(new() { HasText = DropWarning })).ToBeVisibleAsync();
        await Expect(Lines).ToHaveCountAsync(1);
        await Expect(CartTotal).ToHaveTextAsync(Money.Format(54_000m));
        var afterUnassigned = (await TableStore.TablesAsync()).Single();
        Assert.Multiple(() =>
        {
            Assert.That(afterUnassigned.Status, Is.EqualTo(DiningTableStatus.Available));
            Assert.That(afterUnassigned.UpdatedAt, Is.EqualTo(untouched.UpdatedAt), "Tại chỗ performs zero table writes.");
            Assert.That(afterUnassigned.CurrentOrderCode, Is.Null.Or.Empty);
        });

        // Tại chỗ -> table keeps lines and (same channel) the discount.
        await ApplyPresetDiscountAsync();
        await Expect(CartTotal).ToHaveTextAsync(Money.Format(48_600m));
        await ChooseCombobox("sales-service-location", TableOption);
        await ExpectModeAsync("Bàn E2E 1", "Mang đi");
        await Expect(Lines).ToHaveCountAsync(1);
        await Expect(CartTotal).ToHaveTextAsync(Money.Format(48_600m));
        await ExpectTableAsync(DiningTableStatus.Occupied);
        await Expect(Page.Locator(".toastify").Filter(new() { HasText = DropWarning })).ToHaveCountAsync(0);

        // Leaving the table lands on `Tại chỗ` (never `Mang đi`), keeps the discount and frees the table.
        await ChooseCombobox("sales-service-location", "Tại chỗ");
        await ExpectModeAsync("Tại chỗ", "Mang đi", "Bàn E2E 1");
        await Expect(Lines).ToHaveCountAsync(1);
        await Expect(CartTotal).ToHaveTextAsync(Money.Format(48_600m));
        await ExpectTableAsync(DiningTableStatus.Available);
        Assert.That((await TableStore.TablesAsync()).Single().CurrentOrderCode, Is.Null.Or.Empty);
        await Expect(Page.Locator(".toastify").Filter(new() { HasText = DropWarning })).ToHaveCountAsync(0);
        await Expect(Cart.Locator("[data-slot='card-header']")).ToContainTextAsync("Tại chỗ");
    }

    [Test]
    public async Task Table_to_takeaway_releases_the_table_and_reports_the_dropped_discount()
    {
        await StartSalesWithOneTableAsync();
        await AddToCart();
        await ChooseCombobox("sales-service-location", TableOption);
        await ExpectModeAsync("Bàn E2E 1");
        await ExpectTableAsync(DiningTableStatus.Occupied);
        await ApplyPresetDiscountAsync();
        await Expect(CartTotal).ToHaveTextAsync(Money.Format(48_600m));

        await ChooseCombobox("sales-service-location", "Mang đi");
        await ExpectModeAsync("Mang đi", "Tại chỗ", "Bàn E2E 1");
        await Expect(Page.Locator(".toastify").Filter(new() { HasText = DropWarning })).ToBeVisibleAsync();
        await Expect(Lines).ToHaveCountAsync(1);
        await Expect(CartTotal).ToHaveTextAsync(Money.Format(54_000m));
        await ExpectTableAsync(DiningTableStatus.Available);
    }

    [Test]
    public async Task Table_service_checkout_stores_the_table_while_unassigned_dine_in_on_the_same_shop_stores_none()
    {
        await StartSalesWithOneTableAsync();
        await ChooseCombobox("sales-service-location", "Tại chỗ");
        await AddToCart();
        await Button("Hoàn tất").ClickAsync();
        var code = await PayExactAsync(Money.Format(54_000m));
        var order = await PaidOrderAsync(code);
        Assert.Multiple(() =>
        {
            Assert.That(order.SalesChannel, Is.EqualTo(SalesChannel.DineIn));
            Assert.That(order.DiningTableSnapshot, Is.Null);
        });
        Assert.That((await TableStore.TablesAsync()).Single(), Has.Property(nameof(DiningTable.Status)).EqualTo(DiningTableStatus.Available));
        Assert.That((await ReadReceiptAsync(code)), Does.Contain("Phục vụ: Tại chỗ"));
        // A new cart on a tabled shop goes back to the `Mang đi` default.
        await ExpectModeAsync("Mang đi", "Tại chỗ");
    }

    // ---- 8. Kitchen + cup label --------------------------------------------------------------------------------

    [Test]
    public async Task Kitchen_ticket_for_a_dine_in_cart_reads_Tai_cho_and_survives_restart()
    {
        await StartSalesAsync();
        await ExpectModeAsync("Tại chỗ");
        await AddToCart("ít đá");
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Gửi bar/bếp" }).ClickAsync();
        await Expect(Page.GetByText("Đã gửi 1 phiếu", new() { Exact = true })).ToBeVisibleAsync();

        await Navigate("/kitchen");
        var title = Page.Locator("[data-slot='card-title']").Filter(new() { HasText = "ORD-" });
        await Expect(title).ToHaveCountAsync(1);
        await Expect(title).ToContainTextAsync("Tại chỗ");
        await Expect(title).Not.ToContainTextAsync("Mang đi");

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/kitchen");
        await Expect(Page.Locator("[data-slot='card-title']").Filter(new() { HasText = "ORD-" })).ToContainTextAsync("Tại chỗ");
    }

    [Test]
    public async Task Kitchen_ticket_for_a_takeaway_cart_still_reads_Mang_di()
    {
        await StartSalesAsync();
        await ExpectModeAsync("Tại chỗ"); // Let the zero-table default settle before overriding it.
        await ChooseCombobox("sales-service-location", "Mang đi");
        await ExpectModeAsync("Mang đi", "Tại chỗ");
        await AddToCart();
        await ExpectModeAsync("Mang đi", "Tại chỗ");
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Gửi bar/bếp" }).ClickAsync();
        await Expect(Page.GetByText("Đã gửi 1 phiếu", new() { Exact = true })).ToBeVisibleAsync();
        await Navigate("/kitchen");
        await Expect(Page.Locator("[data-slot='card-title']").Filter(new() { HasText = "ORD-" })).ToContainTextAsync("Mang đi");
    }

    [Test]
    public async Task Cancelling_a_sent_dine_in_cart_keeps_the_mode_on_the_cancellation_ticket()
    {
        await StartSalesAsync();
        await AddToCart();
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Gửi bar/bếp" }).ClickAsync();
        await Expect(Page.GetByText("Đã gửi 1 phiếu", new() { Exact = true })).ToBeVisibleAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Xóa toàn bộ giỏ hàng", Exact = true }).ClickAsync();
        await Navigate("/kitchen");
        await Expect(Page.GetByText("HỦY MÓN", new() { Exact = true })).ToBeVisibleAsync();
        var titles = Page.Locator("[data-slot='card-title']").Filter(new() { HasText = "ORD-" });
        await Expect(titles).ToHaveCountAsync(2);
        for (var index = 0; index < 2; index++)
        {
            await Expect(titles.Nth(index)).ToContainTextAsync("Tại chỗ");
            await Expect(titles.Nth(index)).Not.ToContainTextAsync("Mang đi");
        }
    }

    [Test]
    public async Task Cup_label_for_a_dine_in_cart_prints_Ban_Tai_cho()
    {
        await StartSalesAsync();
        await Navigate("/settings");
        await Page.GetByText("Bật in tem ly").ClickAsync();
        await Page.Locator("#label-copies").FillAsync("1");
        await Button("Lưu máy in & HĐĐT").ClickAsync();
        await Expect(Page.GetByText("Đã lưu cấu hình in tem ly.")).ToBeVisibleAsync();

        await Navigate("/");
        await AwaitSalesAsync();
        await ExpectModeAsync("Tại chỗ");
        await AddToCart("50% đường");
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "In tem ly" }).ClickAsync();
        await Expect(Page.GetByText("Đã in 1 tem", new() { Exact = false })).ToBeVisibleAsync();

        var labelFolder = Path.Combine(App.DataDirectory, "labels");
        for (var attempt = 0; attempt < 50 && (!Directory.Exists(labelFolder) || Directory.GetFiles(labelFolder, "*.txt").Length == 0); attempt++)
            await Task.Delay(100);
        var preview = await File.ReadAllTextAsync(Directory.GetFiles(labelFolder, "*.txt").Single());
        Assert.That(preview, Does.Contain("TEM LY").And.Contain(Product).And.Contain("Bàn: Tại chỗ"));
        Assert.That(preview, Does.Not.Contain("Mang đi"));
    }

    // ---- 9. Open bills ------------------------------------------------------------------------------------------

    [Test]
    public async Task Saved_dine_in_bill_is_listed_as_Tai_cho_survives_restart_and_its_mode_cannot_be_changed_from_sales()
    {
        await StartSalesAsync();
        await AddToCart("bill tại chỗ");
        await ExpectModeAsync("Tại chỗ");
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Bill đang mở" }).First.ClickAsync();
        var bill = Page.GetByTestId("open-bill");
        await Expect(bill).ToHaveCountAsync(1);
        await Expect(bill).ToContainTextAsync("Tại chỗ");
        await Expect(bill).Not.ToContainTextAsync("Mang đi");
        await Expect(Page.GetByTestId("bill-editor")).ToContainTextAsync("Tại chỗ");

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/bills");
        await Expect(Page.GetByTestId("open-bill")).ToHaveCountAsync(1);
        await Expect(Page.GetByTestId("open-bill")).ToContainTextAsync("Tại chỗ");
        await Expect(Page.GetByTestId("open-bill")).Not.ToContainTextAsync("Mang đi");

        // Reopen the tracked bill on the sales screen: the control keeps showing the captured mode and a change navigates to /bills.
        await Page.GetByTestId("open-bill").GetByRole(AriaRole.Button, new() { Name = "Chọn", Exact = true }).ClickAsync();
        await Button("Mở bill bán hàng").ClickAsync();
        await AwaitSalesAsync();
        await ExpectModeAsync("Tại chỗ", "Mang đi");
        await ChooseCombobox("sales-service-location", "Mang đi");
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"/bills$"), new() { Timeout = 30_000 });
        await Expect(Page.GetByTestId("open-bill")).ToContainTextAsync("Tại chỗ");
        await Expect(Page.GetByTestId("open-bill")).Not.ToContainTextAsync("Mang đi");
    }

    [Test]
    public async Task Restored_dine_in_bill_is_checked_out_and_receipted_as_Tai_cho()
    {
        await StartSalesAsync();
        await AddToCart();
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Bill đang mở" }).First.ClickAsync();
        await Expect(Page.GetByTestId("open-bill")).ToHaveCountAsync(1);
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/bills");
        await Page.GetByTestId("open-bill").GetByRole(AriaRole.Button, new() { Name = "Chọn", Exact = true }).ClickAsync();
        await Button("Mở bill bán hàng").ClickAsync();
        await AwaitSalesAsync();
        await Button("Hoàn tất").ClickAsync();
        await Expect(CheckoutHeader).ToContainTextAsync("Tại chỗ");
        var code = await PayExactAsync(Money.Format(54_000m));
        var order = await PaidOrderAsync(code);
        Assert.Multiple(() =>
        {
            Assert.That(order.SalesChannel, Is.EqualTo(SalesChannel.DineIn));
            Assert.That(order.DiningTableSnapshot, Is.Null);
        });
        Assert.That(await ReadReceiptAsync(code), Does.Contain("Phục vụ: Tại chỗ"));
    }

    // ---- 10. Pricing management ---------------------------------------------------------------------------------

    [Test]
    public async Task Pricing_management_names_the_dine_in_channel_Tai_cho_never_Tai_ban()
    {
        await Start("open-shift", "/pricing");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Bảng giá & phụ thu", Exact = true })).ToBeVisibleAsync();

        await Button("Bảng giá").ClickAsync();
        var book = Dialog("price-book-editor");
        await Expect(book).ToBeVisibleAsync();
        await Expect(book.GetByText("Mang đi", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(book.GetByText("Tại chỗ", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(book.GetByText("Giao hàng", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(book.GetByText("Tại bàn")).ToHaveCountAsync(0);
        await Button(book, "Hủy").ClickAsync();
        await Expect(book).ToBeHiddenAsync();

        await Button("Phụ thu").ClickAsync();
        var charge = Dialog("service-charge-editor");
        await Expect(charge.GetByText("Tại chỗ", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(charge.GetByText("Tại bàn")).ToHaveCountAsync(0);
        await Page.Locator("#charge-code").FillAsync("SERVICE-E2E");
        await Page.Locator("#charge-name").FillAsync("Phí phục vụ E2E");
        await Page.Locator("#charge-value").FillAsync("10");
        await Page.Locator("#charge-reason").FillAsync("Kiểm thử tên kênh");
        await Button(charge, "Xem xung đột").ClickAsync();
        await Button(charge, "Phát hành").ClickAsync();
        await Expect(charge).ToBeHiddenAsync();

        var row = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Phí phục vụ E2E" });
        await Expect(row).ToContainTextAsync("Mang đi, Tại chỗ, Giao hàng");
        await Expect(Page.GetByText("Tại bàn")).ToHaveCountAsync(0);
    }

    [Test]
    public async Task Dine_in_only_service_charge_applies_to_Tai_cho_and_not_to_Mang_di_and_prices_once_per_switch()
    {
        await Start("open-shift", "/pricing");
        await Button("Phụ thu").ClickAsync();
        var charge = Dialog("service-charge-editor");
        await Page.Locator("#charge-code").FillAsync("DINEIN-E2E");
        await Page.Locator("#charge-name").FillAsync("Phí tại chỗ E2E");
        await Page.Locator("#charge-value").FillAsync("10");
        await charge.GetByText("Mang đi", new() { Exact = true }).ClickAsync();
        await charge.GetByText("Giao hàng", new() { Exact = true }).ClickAsync();
        await Page.Locator("#charge-reason").FillAsync("Chỉ áp dụng tại chỗ");
        await Button(charge, "Xem xung đột").ClickAsync();
        await Button(charge, "Phát hành").ClickAsync();
        await Expect(charge).ToBeHiddenAsync();
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Phí tại chỗ E2E" })).ToContainTextAsync("Tại chỗ");

        await Navigate("/menu-management");
        await CreateProduct();
        await Navigate("/");
        await AwaitSalesAsync();
        await ExpectModeAsync("Tại chỗ");
        await AddToCart();
        // 50.000 + 10% service charge = 55.000, + 8% VAT = 59.400.
        await Expect(Cart.GetByText("Phụ thu · Phí tại chỗ E2E", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(CartTotal).ToHaveTextAsync(Money.Format(59_400m));

        await ChooseCombobox("sales-service-location", "Mang đi");
        await ExpectModeAsync("Mang đi", "Tại chỗ");
        await Expect(Cart.GetByText("Phụ thu · Phí tại chỗ E2E", new() { Exact = true })).ToHaveCountAsync(0);
        await Expect(CartTotal).ToHaveTextAsync(Money.Format(54_000m));

        await ChooseCombobox("sales-service-location", "Tại chỗ");
        await ExpectModeAsync("Tại chỗ", "Mang đi");
        await Expect(Cart.GetByText("Phụ thu · Phí tại chỗ E2E", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(CartTotal).ToHaveTextAsync(Money.Format(59_400m));

        await Button("Hoàn tất").ClickAsync();
        var code = await PayExactAsync(Money.Format(59_400m));
        var order = await PaidOrderAsync(code);
        Assert.Multiple(() =>
        {
            Assert.That(order.SalesChannel, Is.EqualTo(SalesChannel.DineIn));
            Assert.That(order.Total, Is.EqualTo(59_400m));
            Assert.That(order.ServiceCharges, Has.Count.EqualTo(1));
        });
    }
}
