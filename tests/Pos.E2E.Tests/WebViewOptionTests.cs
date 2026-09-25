using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewOptionTests : WebViewFeatureFixture
{
    private ILocator Editor => Dialog("menu-option-group-editor");
    private async Task NewGroup()
    {
        await Page.Locator("[data-slot='collapsible-trigger']").Filter(new() { HasText = "Nhóm tùy chọn" }).ClickAsync();
        await Page.Locator("button[data-target='menu-option-group-editor']").First.ClickAsync();
        await Page.Locator("#option-group-label").FillAsync("Topping E2E");
        await Editor.Locator("input[id^='option-value-label-']").First.FillAsync("Trân châu");
        await Editor.Locator("input[id^='option-value-price-']").First.FillAsync("5000");
    }

    [TestCase("", "1", "1")]
    [TestCase("Topping E2E", "-1", "1")]
    [TestCase("Topping E2E", "2", "1")]
    [TestCase("Topping E2E", "1", "0")]
    [TestCase("Topping E2E", "1.5", "2")]
    public async Task Invalid_group_name_or_selection_bounds_do_not_save(string name, string min, string max)
    {
        await Start();
        await NewGroup();
        await Page.Locator("#option-group-label").FillAsync(name);
        await Page.Locator("#option-mode-multiple").CheckAsync();
        await Page.Locator("#option-group-min").FillAsync(min);
        await Page.Locator("#option-group-max").FillAsync(max);
        await Button(Editor, "Lưu nhóm").ClickAsync();
        await Expect(Editor.GetByRole(AriaRole.Alert).First).ToBeVisibleAsync();
        await Expect(Editor).ToBeVisibleAsync();
        await Button(Editor, "Hủy").ClickAsync();
        await Expect(Page.Locator("[data-slot='item-title']").Filter(new() { HasText = "Topping E2E" })).ToHaveCountAsync(0);
    }

    [TestCase("")][TestCase("Trân châu")]
    public async Task Blank_or_duplicate_option_value_is_rejected(string secondLabel)
    {
        await Start();
        await NewGroup();
        await Button(Editor, "Giá trị").ClickAsync();
        await Editor.Locator("input[id^='option-value-label-']").Nth(1).FillAsync(secondLabel);
        await Button(Editor, "Lưu nhóm").ClickAsync();
        await Expect(Editor.GetByRole(AriaRole.Alert).First).ToBeVisibleAsync();
        await Expect(Editor).ToBeVisibleAsync();
    }

    [TestCase(true)][TestCase(false)]
    public async Task Assignment_persists_and_required_selection_and_surcharge_affect_cart(bool required)
    {
        await Start();
        await CreateProduct();
        await NewGroup();
        await Button(Editor, "Lưu nhóm").ClickAsync();
        await Expect(Editor).ToBeHiddenAsync();
        await Button("Sửa món " + Product).ClickAsync();
        await Page.GetByLabel("Chọn nhóm tùy chọn để thêm vào món", new() { Exact = true }).ClickAsync();
        await Page.Locator("#product-option-group-list [data-slot='combobox-item']").Filter(new() { HasText = "Topping E2E" }).ClickAsync();
        await Page.GetByRole(AriaRole.Switch, new() { Name = "Bắt buộc Topping E2E", Exact = true }).SetCheckedAsync(required);
        await Button(Dialog("menu-product-editor"), "Lưu món").ClickAsync();
        await Expect(Dialog("menu-product-editor")).ToBeHiddenAsync();
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = Product }).ClickAsync();
        var config = Dialog("product-configurator");
        var add = Button(config, "Thêm vào giỏ");
        if (required) await Expect(add).ToBeDisabledAsync();
        else await Expect(add).ToBeEnabledAsync();
        await config.GetByRole(AriaRole.Button).Filter(new() { HasText = "Trân châu" }).ClickAsync();
        await Expect(add).ToBeEnabledAsync();
        await add.ClickAsync();
        await Expect(config).ToBeHiddenAsync();
        var cart = Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart" });
        await Expect(cart).ToContainTextAsync("Trân châu");
        await Expect(cart.GetByText("59.400 ₫", new() { Exact = true })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Bulk_option_dialog_applies_groups_to_many_products_and_can_remove_them()
    {
        await Start();
        await CreateProduct();
        await Page.Locator("button[data-target='menu-product-editor']:visible").First.ClickAsync();
        await Page.Locator("#product-name").FillAsync("Trà sữa E2E");
        await Page.Locator("#product-price").FillAsync("50000");
        await Page.GetByLabel("Chọn danh mục món", new() { Exact = true }).ClickAsync();
        await Page.Locator("#product-category-list [data-slot='combobox-item']").Filter(new() { HasText = "Trà E2E" }).ClickAsync();
        await Button(Dialog("menu-product-editor"), "Thêm món").ClickAsync();
        await Expect(Button("Sửa món Trà sữa E2E")).ToBeVisibleAsync();
        await NewGroup();
        await Button(Editor, "Lưu nhóm").ClickAsync();
        await Expect(Editor).ToBeHiddenAsync();

        var dialog = Dialog("menu-bulk-options");

        // Thiếu lựa chọn thì báo lỗi tại chỗ thay vì đóng dialog.
        await Page.Locator("button[data-target='menu-bulk-options']").First.ClickAsync();
        await Button(dialog, "Thêm tùy chọn").ClickAsync();
        await Expect(dialog.GetByRole(AriaRole.Alert).First).ToBeVisibleAsync();
        await Expect(dialog).ToBeVisibleAsync();

        await Page.GetByLabel("Chọn nhóm tùy chọn áp dụng", new() { Exact = true }).ClickAsync();
        await Page.Locator("#bulk-option-group-list [data-slot='combobox-item']").Filter(new() { HasText = "Topping E2E" }).ClickAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Expect(Page.Locator("#bulk-option-group-list").First).ToBeHiddenAsync();
        await Expect(Page.GetByLabel("Bắt buộc Topping E2E", new() { Exact = true })).ToBeVisibleAsync();
        await Page.GetByLabel("Bắt buộc Topping E2E", new() { Exact = true }).CheckAsync();

        await Page.GetByLabel("Chọn món áp dụng", new() { Exact = true }).ClickAsync();
        await Page.Locator("#bulk-product-list [data-slot='combobox-item']").Filter(new() { HasText = "Trà sữa E2E" }).ClickAsync();
        await Page.Locator("#bulk-product-list [data-slot='combobox-item']").Filter(new() { HasText = Product }).ClickAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Expect(Page.Locator("#bulk-option-group-list").First).ToBeHiddenAsync();

        await Button(dialog, "Thêm tùy chọn").ClickAsync();
        await Expect(dialog).ToBeHiddenAsync();

        var table = Page.Locator("table");
        await Expect(table.GetByText("Topping E2E", new() { Exact = true })).ToHaveCountAsync(2);

        // Trạng thái bắt buộc phải được lưu vào assignment của cả hai món.
        await Button("Sửa món " + Product).ClickAsync();
        await Expect(Dialog("menu-product-editor").GetByLabel("Bắt buộc Topping E2E")).ToBeCheckedAsync();
        await Button(Dialog("menu-product-editor"), "Hủy").ClickAsync();
        await Button("Sửa món Trà sữa E2E").ClickAsync();
        await Expect(Dialog("menu-product-editor").GetByLabel("Bắt buộc Topping E2E")).ToBeCheckedAsync();
        await Button(Dialog("menu-product-editor"), "Hủy").ClickAsync();

        // Lần 2: gỡ tùy chọn khỏi một món.
        await Page.Locator("button[data-target='menu-bulk-options']").First.ClickAsync();
        await Page.Locator("#bulk-mode-remove").CheckAsync();
        await Page.GetByLabel("Chọn nhóm tùy chọn áp dụng", new() { Exact = true }).ClickAsync();
        await Page.Locator("#bulk-option-group-list [data-slot='combobox-item']").Filter(new() { HasText = "Topping E2E" }).ClickAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Expect(Page.Locator("#bulk-option-group-list").First).ToBeHiddenAsync();
        await Page.GetByLabel("Chọn món áp dụng", new() { Exact = true }).ClickAsync();
        await Page.Locator("#bulk-product-list [data-slot='combobox-item']").Filter(new() { HasText = "Trà sữa E2E" }).ClickAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Expect(Page.Locator("#bulk-option-group-list").First).ToBeHiddenAsync();
        await Button(dialog, "Gỡ tùy chọn").ClickAsync();
        await Expect(dialog).ToBeHiddenAsync();
        await Expect(table.GetByText("Topping E2E", new() { Exact = true })).ToHaveCountAsync(1);
    }

    [Test]
    public async Task Duplicate_category_and_invalid_combo_errors_are_field_local()
    {
        await Start();
        await CreateProduct();

        await Button("Danh mục").ClickAsync();
        var categoryDialog = Dialog("menu-category-editor");
        await Page.Locator("#category-name").FillAsync("trà   e2e");
        await Button(categoryDialog, "Lưu danh mục").ClickAsync();
        await Expect(Page.Locator("#category-name")).ToHaveAttributeAsync("aria-invalid", "true");
        await Expect(categoryDialog.GetByRole(AriaRole.Alert).Filter(new() { HasText = "Danh mục đã tồn tại" })).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-slot='item-title']").Filter(new() { HasText = "Trà E2E" })).ToHaveCountAsync(1);
        await Button(categoryDialog, "Hủy").ClickAsync();

        await Page.Locator("[data-slot='collapsible-trigger']").Filter(new() { HasText = "Combo sản phẩm" }).ClickAsync();
        await Page.Locator("button[data-target='menu-combo-editor']:visible").First.ClickAsync();
        var comboDialog = Dialog("menu-combo-editor");
        await Button(comboDialog, "Lưu combo").ClickAsync();
        await Expect(Page.Locator("#combo-name")).ToHaveAttributeAsync("aria-invalid", "true");
        await Expect(comboDialog.Locator("input[id^='combo-slot-label-']").First).ToHaveAttributeAsync("aria-invalid", "true");
        await Expect(comboDialog.GetByRole(AriaRole.Alert).Filter(new() { HasText = "Chọn ít nhất một món hoặc danh mục" })).ToBeVisibleAsync();
        await Expect(comboDialog).ToBeVisibleAsync();
    }

    [Test]
    public async Task Cancel_conflict_and_retry_do_not_duplicate_and_new_group_is_immediately_assignable()
    {
        await Start();
        await CreateProduct();

        // Hủy không được tạo bản ghi dở dang.
        await NewGroup();
        await Button(Editor, "Hủy").ClickAsync();
        await Expect(Editor).ToBeHiddenAsync();
        var toppingItems = Page.Locator("[data-slot='item-title']").Filter(new() { HasText = "Topping E2E" });
        await Expect(toppingItems).ToHaveCountAsync(0);

        // Tạo lại thành công đúng một lần.
        var trigger = Page.Locator("button[data-target='menu-option-group-editor']:visible").First;
        await trigger.ClickAsync();
        await Page.Locator("#option-group-label").FillAsync("Topping E2E");
        await Editor.Locator("input[id^='option-value-label-']").First.FillAsync("Trân châu");
        await Editor.Locator("input[id^='option-value-price-']").First.FillAsync("5000");
        await Button(Editor, "Lưu nhóm").ClickAsync();
        await Expect(Editor).ToBeHiddenAsync();
        await Expect(toppingItems).ToHaveCountAsync(1);

        // Xung đột giữ dialog mở; sửa tên và retry tạo đúng một bản ghi mới.
        await trigger.ClickAsync();
        await Page.Locator("#option-group-label").FillAsync("topping e2e");
        await Editor.Locator("input[id^='option-value-label-']").First.FillAsync("Thạch");
        await Button(Editor, "Lưu nhóm").ClickAsync();
        await Expect(Page.Locator("#option-group-label")).ToHaveAttributeAsync("aria-invalid", "true");
        await Expect(Editor.GetByRole(AriaRole.Alert).Filter(new() { HasText = "đã tồn tại" })).ToBeVisibleAsync();
        await Expect(toppingItems).ToHaveCountAsync(1);

        await Page.Locator("#option-group-label").FillAsync("Size retry E2E");
        await Button(Editor, "Lưu nhóm").ClickAsync();
        await Expect(Editor).ToBeHiddenAsync();
        await Expect(Page.Locator("[data-slot='item-title']").Filter(new() { HasText = "Size retry E2E" })).ToHaveCountAsync(1);

        // Nhóm vừa tạo phải dùng được ngay trong editor món, không cần restart.
        await Button("Sửa món " + Product).ClickAsync();
        await Page.GetByLabel("Chọn nhóm tùy chọn để thêm vào món", new() { Exact = true }).ClickAsync();
        var newlyCreatedGroup = Page.Locator("#product-option-group-list [data-slot='combobox-item']")
            .Filter(new() { HasText = "Size retry E2E" });
        await Expect(newlyCreatedGroup).ToBeVisibleAsync();
        await newlyCreatedGroup.ClickAsync();
        await Button(Dialog("menu-product-editor"), "Lưu món").ClickAsync();
        await Expect(Dialog("menu-product-editor")).ToBeHiddenAsync();
        await Expect(Page.Locator("table").GetByText("Size retry E2E", new() { Exact = true })).ToHaveCountAsync(1);
    }

    [Test]
    public async Task Archived_option_group_restores_deletes_and_stays_out_of_product_assignment()
    {
        await Start();
        await CreateProduct();
        await NewGroup();
        await Button(Editor, "Lưu nhóm").ClickAsync();
        await Expect(Editor).ToBeHiddenAsync();

        var groupItem = Page.Locator("[data-slot='item']").Filter(new() { HasText = "Topping E2E" }).First;
        await Expect(Button(groupItem, "Lưu trữ")).ToBeVisibleAsync();
        await Button(groupItem, "Lưu trữ").ClickAsync();
        await Expect(groupItem).ToContainTextAsync("Đã lưu trữ");
        await Expect(Button(groupItem, "Khôi phục nhóm tùy chọn Topping E2E")).ToBeVisibleAsync();
        await Expect(Button(groupItem, "Xóa nhóm tùy chọn Topping E2E")).ToBeVisibleAsync();

        // Nhóm đã lưu trữ không xuất hiện trong danh sách để gán vào món.
        await Button("Sửa món " + Product).ClickAsync();
        await Expect(Page.GetByLabel("Chọn nhóm tùy chọn để thêm vào món", new() { Exact = true })).ToBeDisabledAsync();
        await Expect(Page.Locator("#product-option-group-list [data-slot='combobox-item']")).ToHaveCountAsync(0);
        await Dialog("menu-product-editor").Locator("[data-slot='dialog-close']").First.ClickAsync();
        await Expect(Dialog("menu-product-editor")).ToBeHiddenAsync();

        // Khôi phục.
        await Button(groupItem, "Khôi phục nhóm tùy chọn Topping E2E").ClickAsync();
        await Expect(Button(groupItem, "Lưu trữ")).ToBeVisibleAsync();
        await Expect(Button(groupItem, "Khôi phục nhóm tùy chọn Topping E2E")).ToHaveCountAsync(0);

        // Lưu trữ lại rồi Xóa với xác nhận.
        await Button(groupItem, "Lưu trữ").ClickAsync();
        await Button(groupItem, "Xóa nhóm tùy chọn Topping E2E").ClickAsync();
        var confirm = Page.Locator("[data-slot='alert-dialog']").Filter(new() { HasText = "Xóa nhóm tùy chọn?" });
        await Expect(confirm).ToBeVisibleAsync();
        await Button(confirm, "Xóa nhóm").ClickAsync();
        await Expect(confirm).ToBeHiddenAsync();
        await Expect(groupItem).ToHaveCountAsync(0);
    }

    [Test]
    public async Task Edited_option_values_reorder_enforce_active_minimum_and_multi_select_maximum_after_restart()
    {
        await Start();
        await CreateProduct();
        await NewGroup();
        await Page.Locator("#option-mode-multiple").CheckAsync();
        await Page.Locator("#option-group-min").FillAsync("2");
        await Page.Locator("#option-group-max").FillAsync("2");
        foreach (var (label, price) in new[] { ("Thạch", "3000"), ("Pudding", "4000"), ("Nha đam", "2000") })
        {
            var valueCount = await Editor.Locator("input[id^='option-value-label-']").CountAsync();
            await Button(Editor, "Giá trị").ClickAsync();
            await Expect(Editor.Locator("input[id^='option-value-label-']")).ToHaveCountAsync(valueCount + 1);
            await Editor.Locator("input[id^='option-value-label-']").Nth(valueCount).FillAsync(label);
            await Editor.Locator("input[id^='option-value-price-']").Nth(valueCount).FillAsync(price);
        }
        await Button(Editor, "Lưu nhóm").ClickAsync();
        await Expect(Editor).ToBeHiddenAsync();

        await Button("Sửa món " + Product).ClickAsync();
        await Page.GetByLabel("Chọn nhóm tùy chọn để thêm vào món", new() { Exact = true }).ClickAsync();
        await Page.Locator("#product-option-group-list [data-slot='combobox-item']").Filter(new() { HasText = "Topping E2E" }).ClickAsync();
        await Page.GetByRole(AriaRole.Switch, new() { Name = "Bắt buộc Topping E2E", Exact = true }).SetCheckedAsync(true);
        await Button(Dialog("menu-product-editor"), "Lưu món").ClickAsync();

        var groupItem = Page.Locator("[data-slot='item']").Filter(new() { HasText = "Topping E2E" }).First;
        await Button(groupItem, "Sửa").ClickAsync();
        await Page.Locator("#option-group-label").FillAsync("Topping sửa E2E");
        await Button(Editor, "Đưa giá trị Pudding lên").ClickAsync();

        var valueRows = Editor.Locator("[data-purpose='option-value-row']");
        foreach (var (index, label) in new[] { (0, "Trân châu"), (1, "Pudding"), (2, "Thạch"), (3, "Nha đam") })
            await Expect(valueRows.Nth(index).Locator("input[id^='option-value-label-']")).ToHaveValueAsync(label);
        foreach (var index in new[] { 0, 2, 3 })
            await valueRows.Nth(index).GetByRole(AriaRole.Switch).First.SetCheckedAsync(false);
        await Button(Editor, "Lưu nhóm").ClickAsync();
        await Expect(Editor.GetByRole(AriaRole.Alert).Filter(new() { HasText = "cần ít nhất một giá trị đang dùng" })).ToBeVisibleAsync();
        await Expect(Editor).ToBeVisibleAsync();

        foreach (var index in new[] { 2, 3 })
            await valueRows.Nth(index).GetByRole(AriaRole.Switch).First.SetCheckedAsync(true);
        await Button(Editor, "Lưu nhóm").ClickAsync();
        await Expect(Editor).ToBeHiddenAsync();

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = Product }).ClickAsync();
        var config = Dialog("product-configurator");
        await Expect(config.GetByText("Topping sửa E2E", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(config.GetByRole(AriaRole.Button).Filter(new() { HasText = "Trân châu" })).ToHaveCountAsync(0);
        var pudding = config.GetByRole(AriaRole.Button).Filter(new() { HasText = "Pudding" });
        var jelly = config.GetByRole(AriaRole.Button).Filter(new() { HasText = "Thạch" });
        var aloe = config.GetByRole(AriaRole.Button).Filter(new() { HasText = "Nha đam" });
        await Expect(pudding).ToBeVisibleAsync();
        await Expect(jelly).ToBeVisibleAsync();
        await Expect(aloe).ToBeVisibleAsync();
        await Expect(Button(config, "Thêm vào giỏ")).ToBeDisabledAsync();
        await pudding.ClickAsync();
        await jelly.ClickAsync();
        await Expect(Button(config, "Thêm vào giỏ")).ToBeEnabledAsync();
        await aloe.ClickAsync();
        await Expect(pudding).ToHaveAttributeAsync("aria-pressed", "false");
        await Expect(jelly).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(aloe).ToHaveAttributeAsync("aria-pressed", "true");
        await Button(config, "Thêm vào giỏ").ClickAsync();
        var cart = Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart" });
        await Expect(cart).ToContainTextAsync("Thạch");
        await Expect(cart).ToContainTextAsync("Nha đam");
        await Expect(cart).Not.ToContainTextAsync("Pudding");
    }

    [Test]
    public async Task Renamed_attached_category_archives_blocks_delete_and_restores_sales_visibility()
    {
        await Start();
        await CreateProduct();

        var categoryItem = Page.Locator("[data-slot='item']").Filter(new() { HasText = "Trà E2E" }).First;
        await Button(categoryItem, "Sửa").ClickAsync();
        await Page.Locator("#category-name").FillAsync("Trà đổi tên E2E");
        await Button(Dialog("menu-category-editor"), "Lưu danh mục").ClickAsync();
        await Expect(Dialog("menu-category-editor")).ToBeHiddenAsync();
        categoryItem = Page.Locator("[data-slot='item']").Filter(new() { HasText = "Trà đổi tên E2E" }).First;
        await Expect(categoryItem).ToBeVisibleAsync();
        await Expect(Page.Locator("table").GetByText("Trà đổi tên E2E", new() { Exact = true })).ToBeVisibleAsync();

        await Button("Lưu trữ danh mục Trà đổi tên E2E").ClickAsync();
        await Expect(categoryItem).ToContainTextAsync("Đã lưu trữ");
        await Button("Xóa danh mục Trà đổi tên E2E").ClickAsync();
        var confirmation = Page.Locator("[data-slot='alert-dialog']").Filter(new() { HasText = "Xóa danh mục?" });
        await Button(confirmation, "Xóa danh mục").ClickAsync();
        await Expect(confirmation).ToBeVisibleAsync();
        await Expect(Page.GetByText("Không thể xóa vì danh mục 'Trà đổi tên E2E' còn chứa món.", new() { Exact = true })).ToBeVisibleAsync();
        await Button(confirmation, "Hủy").ClickAsync();

        await Navigate("/");
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await Expect(Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = Product })).ToHaveCountAsync(0);
        await Navigate("/menu-management");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Quản lý món", Exact = true })).ToBeVisibleAsync();
        var restoreCategory = Button("Khôi phục danh mục Trà đổi tên E2E");
        if (!await restoreCategory.IsVisibleAsync())
            await Page.Locator("[data-purpose='catalog-collapsible-card']").Filter(new() { HasText = "Danh mục món" })
                .Locator("[data-slot='collapsible-trigger']").ClickAsync();
        await Expect(restoreCategory).ToBeVisibleAsync();
        await Page.WaitForTimeoutAsync(500);
        await Button("Khôi phục danh mục Trà đổi tên E2E").ClickAsync();
        await Navigate("/");
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await Expect(Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = Product })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Product_image_availability_and_invalid_fields_persist_through_restart()
    {
        await Start();
        await CreateProduct();
        await Button("Sửa món " + Product).ClickAsync();
        var editor = Dialog("menu-product-editor");

        await Page.Locator("#product-name").FillAsync("");
        await Page.Locator("#product-price").FillAsync("-1");
        await Button(editor, "Lưu món").ClickAsync();
        await Expect(Page.Locator("#product-name")).ToHaveAttributeAsync("aria-invalid", "true");
        await Expect(Page.Locator("#product-price")).ToHaveAttributeAsync("aria-invalid", "true");
        await Expect(editor).ToBeVisibleAsync();

        await Page.Locator("#product-name").FillAsync(Product);
        await Page.Locator("#product-price").FillAsync("50000");
        await Page.Locator("#product-image-input").SetInputFilesAsync(new FilePayload
        {
            Name = "not-an-image.txt",
            MimeType = "text/plain",
            Buffer = "not an image"u8.ToArray()
        });
        await Expect(Page.Locator("#product-image-input")).ToHaveAttributeAsync("aria-invalid", "true");
        await Expect(editor.GetByRole(AriaRole.Alert).Filter(new() { HasText = "Chỉ chấp nhận tệp hình ảnh." })).ToBeVisibleAsync();

        await Page.Locator("#product-image-input").SetInputFilesAsync(new FilePayload
        {
            Name = "product.png",
            MimeType = "image/png",
            Buffer = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=")
        });
        await Expect(editor.GetByRole(AriaRole.Img, new() { Name = "Hình ảnh " + Product })).ToBeVisibleAsync();
        await Page.GetByRole(AriaRole.Switch, new() { Name = "Trạng thái đang bán", Exact = true }).SetCheckedAsync(false);
        await Button(editor, "Lưu món").ClickAsync();
        await Expect(editor).ToBeHiddenAsync();

        await Navigate("/");
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await Expect(Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = Product })).ToHaveCountAsync(0);
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/menu-management");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Quản lý món", Exact = true })).ToBeVisibleAsync();
        await Button("Sửa món " + Product).ClickAsync();
        var restoredEditor = Dialog("menu-product-editor");
        await Expect(restoredEditor.GetByRole(AriaRole.Img, new() { Name = "Hình ảnh " + Product })).ToBeVisibleAsync();
        await Expect(Page.GetByRole(AriaRole.Switch, new() { Name = "Trạng thái đang bán", Exact = true })).Not.ToBeCheckedAsync();
        await Button(restoredEditor, "Xóa ảnh món").ClickAsync();
        await Page.GetByRole(AriaRole.Switch, new() { Name = "Trạng thái đang bán", Exact = true }).SetCheckedAsync(true);
        await Button(restoredEditor, "Lưu món").ClickAsync();
        await Navigate("/");
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await Expect(Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = Product })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Archived_category_has_delete_action_and_success_closes_confirmation()
    {
        await Start();
        await Page.GetByText("Danh mục món", new() { Exact = true }).ClickAsync();
        await Button("Danh mục").ClickAsync();
        await Page.Locator("#category-name").FillAsync("Danh mục xóa E2E");
        await Button(Dialog("menu-category-editor"), "Lưu danh mục").ClickAsync();

        await Button("Lưu trữ danh mục Danh mục xóa E2E").ClickAsync();
        await Button("Xóa danh mục Danh mục xóa E2E").ClickAsync();
        var confirm = Page.Locator("[data-slot='alert-dialog']").Filter(new() { HasText = "Xóa danh mục?" });
        await Expect(confirm).ToBeVisibleAsync();
        await Button(confirm, "Xóa danh mục").ClickAsync();
        await Expect(confirm).ToBeHiddenAsync();
        await Expect(Page.Locator("[data-slot='item-title']").Filter(new() { HasText = "Danh mục xóa E2E" })).ToHaveCountAsync(0);
    }

    [Test]
    public async Task Archived_product_restores_and_deletes_with_confirmation()
    {
        await Start();
        await CreateProduct();

        await Button("Lưu trữ món " + Product).ClickAsync();
        await Page.Locator("select[aria-label='Lọc theo trạng thái']").SelectOptionAsync("archived");

        // Khôi phục rồi về lọc "Tất cả trạng thái".
        await Expect(Button("Khôi phục món " + Product)).ToBeVisibleAsync();
        await Button("Khôi phục món " + Product).ClickAsync();
        await Page.Locator("select[aria-label='Lọc theo trạng thái']").SelectOptionAsync("all");
        await Expect(Button("Lưu trữ món " + Product)).ToBeVisibleAsync();

        // Lưu trữ lại rồi Xóa với xác nhận.
        await Button("Lưu trữ món " + Product).ClickAsync();
        await Expect(Button("Xóa món " + Product)).ToBeVisibleAsync();
        await Button("Xóa món " + Product).ClickAsync();
        var confirm = Page.Locator("[data-slot='alert-dialog']").Filter(new() { HasText = "Xóa món?" });
        await Expect(confirm).ToBeVisibleAsync();
        await Button(confirm, "Xóa món").ClickAsync();
        await Expect(confirm).ToBeHiddenAsync();
        await Expect(Button("Khôi phục món " + Product)).ToHaveCountAsync(0);
    }
}
