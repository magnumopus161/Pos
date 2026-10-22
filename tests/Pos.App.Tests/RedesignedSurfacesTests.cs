using Bunit;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Pos.App.Components;
using Pos.App.Components.Pages;
using Pos.Core;

namespace Pos.App.Tests;

public sealed class HardwareSupportPageTests : BunitContext
{
    [Fact]
    public void Probe_result_is_rendered_with_correlation_id_and_retry_remains_available()
    {
        var service = new HardwareSupportServiceFake();
        Services.AddSingleton<IHardwareSupportService>(service);
        var cut = Render<HardwareSupport>();

        cut.FindAll("button").Single(button => button.TextContent.Contains("In thử hóa đơn")).Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Máy in hóa đơn đã nhận bản in kiểm tra", cut.Markup);
            Assert.Contains("corr-test-01", cut.Markup);
            Assert.False(cut.FindAll("button").Single(button => button.TextContent.Contains("In thử hóa đơn")).HasAttribute("disabled"));
        });
        Assert.Equal(1, service.ReceiptCalls);
    }

    private sealed class HardwareSupportServiceFake : IHardwareSupportService
    {
        private readonly HardwareProbeResult _result = new(HardwareProbeKind.ReceiptPrinter, HardwareProbeStatus.Succeeded,
            "Máy in hóa đơn đã nhận bản in kiểm tra.", "corr-test-01", DateTimeOffset.Now, 2);
        public int ReceiptCalls { get; private set; }
        public Task<HardwareProbeResult> TestReceiptPrinterAsync(CancellationToken cancellationToken = default) { ReceiptCalls++; return Task.FromResult(_result); }
        public Task<HardwareProbeResult> TestLabelPrinterAsync(CancellationToken cancellationToken = default) => Task.FromResult(_result with { Kind = HardwareProbeKind.LabelPrinter });
        public Task<HardwareProbeResult> TestCashDrawerAsync(CancellationToken cancellationToken = default) => Task.FromResult(_result with { Kind = HardwareProbeKind.CashDrawer });
        public Task<HardwareProbeResult> TestNetworkEndpointAsync(NetworkEndpoint endpoint, CancellationToken cancellationToken = default) => Task.FromResult(_result with { Kind = HardwareProbeKind.NetworkEndpoint });
        public Task<IReadOnlyList<HardwareProbeResult>> RecentResultsAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<HardwareProbeResult>>(ReceiptCalls == 0 ? [] : [_result]);
        public Task<DiagnosticBundle> ExportDiagnosticsAsync(CancellationToken cancellationToken = default) => Task.FromResult(new DiagnosticBundle("test.zip", []));
    }
}

public sealed class PromotionManagementTests : BunitContext
{
    public PromotionManagementTests() => JSInterop.SetupVoid("pos.closeDialog", _ => true).SetVoidResult();

    [Fact]
    public void Promotion_page_creates_and_toggles_rules()
    {
        var store = new PromotionStoreFake();
        Services.AddSingleton<IPromotionStore>(store);
        Services.AddSingleton<ICouponStore>(new InMemoryCouponStore());
        var cut = Render<PromotionManagement>();

        Assert.Contains("Chưa có promotion nào", cut.Markup);
        Assert.DoesNotContain("promotion-label", cut.Markup);
        cut.FindAll("button").Single(button => button.TextContent.Contains("Thêm promotion")).Click();
        Assert.Contains("promotion-label", cut.Markup);
        cut.Find("#promotion-label").Change("Happy hour sáng");
        cut.Find("#promotion-value").Change("15");
        cut.Find("#promotion-minimum").Change("50000");
        cut.Find("#promotion-priority").Change("5");
        cut.FindAll("button").Single(button => button.TextContent.Contains("Lưu promotion")).Click();

        var rule = Assert.Single(store.Rules);
        Assert.Equal("Happy hour sáng", rule.Label);
        Assert.Equal(PriceAdjustmentKind.Percentage, rule.Kind);
        Assert.Equal(50_000m, rule.MinimumSpend);
        Assert.Contains("Đã lưu promotion Happy hour sáng", cut.Markup);

        cut.FindAll("button").Single(button => button.TextContent.Trim() == "Tắt").Click();
        Assert.False(store.Rules.Single().IsActive);
        Assert.Equal(2, store.Rules.Single().Version);
    }

    [Fact]
    public async Task Promotion_page_creates_coupon_for_live_checkout()
    {
        var coupons = new InMemoryCouponStore();
        Services.AddSingleton<IPromotionStore>(new PromotionStoreFake());
        Services.AddSingleton<ICouponStore>(coupons);
        var cut = Render<PromotionManagement>();

        Assert.DoesNotContain("coupon-admin-code", cut.Markup);
        cut.FindAll("button").Single(button => button.TextContent.Contains("Thêm coupon")).Click();
        Assert.Contains("coupon-admin-code", cut.Markup);
        cut.Find("#coupon-admin-code").Change("LIVE10");
        cut.Find("#coupon-admin-label").Change("Giảm tại quầy");
        cut.FindAll("button").Single(button => button.TextContent.Contains("Lưu coupon")).Click();

        var coupon = Assert.Single(await coupons.AllAsync());
        Assert.Equal("LIVE10", coupon.Code);
        Assert.Contains("Đã lưu coupon LIVE10", cut.Markup);
    }
}

public sealed class MenuManagementTests : BunitContext
{
    public MenuManagementTests()
    {
        JSInterop.SetupVoid("pos.closeDialog", _ => true).SetVoidResult();
        JSInterop.SetupVoid("toast.success", _ => true).SetVoidResult();
        JSInterop.SetupVoid("toast.error", _ => true).SetVoidResult();
    }

    [Fact]
    public void Filters_by_status_and_category_and_can_reset_an_empty_result()
    {
        var store = new ProductStoreFake(
            new Product("coffee", "Cà phê sữa", 35_000m, "Cà phê", categoryId: "coffee-cat"),
            new Product("tea", "Trà lài", 30_000m, "Trà", isAvailable: false, categoryId: "tea-cat"),
            new Product("cake", "Tiramisu", 55_000m, "Bánh", isAvailable: false, isArchived: true, categoryId: "cake-cat"));
        RegisterCatalogServices(store,
            new Category("coffee-cat", "Cà phê"),
            new Category("tea-cat", "Trà"),
            new Category("cake-cat", "Bánh"));

        var cut = Render<MenuManagement>();

        var categoryOptions = cut.FindAll("#menu-category-filter-list [data-slot='combobox-item']")
            .Skip(1)
            .Select(option => option.TextContent.Trim())
            .ToList();
        Assert.Equal(["Bánh", "Cà phê", "Trà"], categoryOptions);
        Assert.Empty(cut.FindAll("#category-order"));
        Assert.DoesNotContain("Đưa danh mục lên", cut.Markup);
        Assert.DoesNotContain("Đưa danh mục xuống", cut.Markup);

        cut.Find("select[aria-label='Lọc theo trạng thái']").Change("archived");
        Assert.Contains("Tiramisu", cut.Markup);
        Assert.DoesNotContain("Cà phê sữa", cut.Markup);

        cut.Find("#menu-category-filter-list [data-value='coffee-cat']").Click();
        Assert.Contains("Không tìm thấy món", cut.Markup);

        cut.FindAll("button").Single(button => button.TextContent.Contains("Xóa bộ lọc")).Click();
        Assert.Contains("Cà phê sữa", cut.Markup);
        Assert.Contains("Trà lài", cut.Markup);
        Assert.Contains("Tiramisu", cut.Markup);
    }

    [Fact]
    public void Editor_dialog_uses_the_product_form_and_image_preview_controls()
    {
        var store = new ProductStoreFake(new Product("existing", "Americano", 35_000m, "Cà phê", "coffee.svg", categoryId: "coffee-cat"));
        RegisterCatalogServices(store, new Category("coffee-cat", "Cà phê"));
        var cut = Render<MenuManagement>();

        cut.Find("button[aria-label='Sửa món Americano']").Click();

        Assert.Contains("Chỉnh sửa món", cut.Markup);
        Assert.Contains("Nhập thông tin món và trạng thái phục vụ tại quầy.", cut.Markup);
        Assert.Contains("Hình ảnh món", cut.Markup);
        Assert.Equal("compact", cut.Find("[data-purpose='product-editor-dialog']").GetAttribute("data-density"));
        Assert.Equal("Hình ảnh Americano", cut.Find("img[alt='Hình ảnh Americano']").GetAttribute("alt"));

        cut.Find("button[aria-label='Xóa ảnh món']").Click();
        Assert.Empty(cut.FindAll("img[alt='Hình ảnh Americano']"));

        cut.FindComponent<InputFile>().UploadFiles(
            InputFileContent.CreateFromBinary([1, 2, 3], "americano.png", null, "image/png"));
        cut.WaitForAssertion(() => Assert.StartsWith("data:image/png;base64,", cut.Find("img[alt='Hình ảnh Americano']").GetAttribute("src")));
        Assert.DoesNotContain("americano.png", cut.Markup);
    }

    [Fact]
    public void Archived_option_group_shows_restore_and_delete_and_stays_out_of_product_assignment()
    {
        var productStore = new ProductStoreFake(new Product("coffee", "Cà phê", 35_000m, "Cà phê", categoryId: "coffee-cat"));
        var categoryStore = new CategoryStoreFake(new Category("coffee-cat", "Cà phê"));
        var optionStore = new OptionGroupStoreFake(
            new MenuOptionGroup("archived-size", "Size", OptionSelectionMode.Single, 1, 1, 0, false, true,
            [
                new MenuOptionValue("s1", "L", 0, 0),
            ]),
            new MenuOptionGroup("topping", "Topping", OptionSelectionMode.Multiple, 0, 3, 1, true, false,
            [
                new MenuOptionValue("t1", "Trân châu", 5_000m, 0),
            ]));
        var assignmentStore = new ProductOptionAssignmentStoreFake();
        var comboStore = new ComboStoreFake();
        Services.AddSingleton<IProductStore>(productStore);
        Services.AddSingleton<ICategoryStore>(categoryStore);
        Services.AddSingleton<IOptionGroupStore>(optionStore);
        Services.AddSingleton<IProductOptionAssignmentStore>(assignmentStore);
        Services.AddSingleton<IComboStore>(comboStore);
        Services.AddSingleton(new CatalogAdministration(categoryStore, optionStore, assignmentStore, comboStore, productStore));
        var cut = Render<MenuManagement>();

        // Nhóm đã lưu trữ hiển thị Khôi phục + Xóa và trạng thái.
        Assert.Single(cut.FindAll("button[aria-label='Khôi phục nhóm tùy chọn Size']"));
        Assert.Single(cut.FindAll("button[aria-label='Xóa nhóm tùy chọn Size']"));
        Assert.Empty(cut.FindAll("button[aria-label='Khôi phục nhóm tùy chọn Topping']"));

        // Nhóm đã lưu không xuất hiện trong danh sách để thêm vào món.
        cut.Find("button[aria-label='Sửa món Cà phê']").Click();
        var items = cut.FindAll("#product-option-group-list [data-slot='combobox-item']");
        Assert.DoesNotContain(items, item => item.TextContent.Contains("Size"));
        Assert.Contains(items, item => item.TextContent.Contains("Topping"));
    }

    [Fact]
    public void Archived_option_group_delete_requires_confirmation_and_removes_it()
    {
        var optionStore = new OptionGroupStoreFake(
            new MenuOptionGroup("archived-size", "Size", OptionSelectionMode.Single, 1, 1, 0, false, true,
            [
                new MenuOptionValue("s1", "L", 0, 0),
            ]));
        Services.AddSingleton<IProductStore>(new ProductStoreFake());
        Services.AddSingleton<ICategoryStore>(new CategoryStoreFake());
        Services.AddSingleton<IOptionGroupStore>(optionStore);
        Services.AddSingleton<IProductOptionAssignmentStore>(new ProductOptionAssignmentStoreFake());
        Services.AddSingleton<IComboStore>(new ComboStoreFake());
        Services.AddSingleton(new CatalogAdministration(
            new CategoryStoreFake(), optionStore, new ProductOptionAssignmentStoreFake(),
            new ComboStoreFake(), new ProductStoreFake()));
        var cut = Render<MenuManagement>();

        cut.Find("button[aria-label='Xóa nhóm tùy chọn Size']").Click();
        Assert.Contains("Xóa nhóm tùy chọn?", cut.Markup);
        cut.FindAll("button").Single(button => button.TextContent.Trim() == "Xóa nhóm").Click();
        cut.WaitForAssertion(() => Assert.Empty(optionStore.Groups));
        Assert.Contains(JSInterop.Invocations, invocation => invocation.Identifier == "pos.closeDialog"
            && Equals(invocation.Arguments[0], "menu-option-group-delete"));
    }

    [Fact]
    public void Archived_combo_restores_and_product_restores_from_archived_status()
    {
        var productStore = new ProductStoreFake(
            new Product("coffee", "Cà phê", 35_000m, "Cà phê", isAvailable: true, isArchived: false, categoryId: "coffee-cat"),
            new Product("tea", "Trà lài", 30_000m, "Trà", isAvailable: false, isArchived: true, categoryId: "tea-cat"));
        var categoryStore = new CategoryStoreFake(new Category("coffee-cat", "Cà phê"), new Category("tea-cat", "Trà"));
        var comboStore = new ComboStoreFake(
            new ComboProduct("combo-old", "Combo cũ", 120_000m, 0, false, true,
            [
                new ComboSlot("drink", "Đồ uống", 1, 1, ["coffee"], ["coffee-cat"], true), // ctor: productSurcharge
            ]));
        Services.AddSingleton<IProductStore>(productStore);
        Services.AddSingleton<ICategoryStore>(categoryStore);
        Services.AddSingleton<IOptionGroupStore>(new OptionGroupStoreFake());
        Services.AddSingleton<IProductOptionAssignmentStore>(new ProductOptionAssignmentStoreFake());
        Services.AddSingleton<IComboStore>(comboStore);
        Services.AddSingleton(new CatalogAdministration(categoryStore, new OptionGroupStoreFake(),
            new ProductOptionAssignmentStoreFake(), comboStore, productStore));
        var cut = Render<MenuManagement>();

        // Combo đã lưu trữ: có nút Khôi phục.
        Assert.Single(cut.FindAll("button[aria-label='Khôi phục combo Combo cũ']"));
        cut.Find("button[aria-label='Khôi phục combo Combo cũ']").Click();
        cut.WaitForAssertion(() => Assert.True(comboStore.Combos.Single().IsAvailable));

        // Món đã lưu trữ: lọc theo trạng thái rồi nhấn Khôi phục.
        cut.Find("select[aria-label='Lọc theo trạng thái']").Change("archived");
        Assert.Contains("Khôi phục món Trà lài", cut.Markup);
        cut.FindAll("button[aria-label='Khôi phục món Trà lài']").Single().Click();
        cut.WaitForAssertion(() => Assert.False(productStore.Products.Single(product => product.Id == "tea").IsArchived));
    }

    [Fact]
    public void Single_option_group_hides_redundant_rules_and_saves_fixed_cardinality()
    {
        var productStore = new ProductStoreFake(new Product("coffee", "Cà phê", 35_000m, "Cà phê", categoryId: "coffee-cat"));
        var categoryStore = new CategoryStoreFake(new Category("coffee-cat", "Cà phê"));
        var optionStore = new OptionGroupStoreFake();
        var assignmentStore = new ProductOptionAssignmentStoreFake();
        var comboStore = new ComboStoreFake();
        Services.AddSingleton<IProductStore>(productStore);
        Services.AddSingleton<ICategoryStore>(categoryStore);
        Services.AddSingleton<IOptionGroupStore>(optionStore);
        Services.AddSingleton<IProductOptionAssignmentStore>(assignmentStore);
        Services.AddSingleton<IComboStore>(comboStore);
        Services.AddSingleton(new CatalogAdministration(categoryStore, optionStore, assignmentStore, comboStore, productStore));
        var cut = Render<MenuManagement>();

        cut.FindAll("button").Single(button => button.TextContent.Contains("Nhóm tùy chọn")).Click();
        Assert.Empty(cut.FindAll("#option-group-min"));
        Assert.Empty(cut.FindAll("#option-group-max"));
        Assert.Empty(cut.FindAll("#option-group-required"));
        Assert.Contains("Tính bắt buộc được đặt khi gán nhóm vào món", cut.Markup);

        cut.Find("#option-group-label").Change("Size");
        cut.FindAll("input[placeholder='Ví dụ: L']").Single().Change("L");
        cut.FindAll("button").Single(button => button.TextContent.Trim() == "Lưu nhóm").Click();

        var group = Assert.Single(optionStore.Groups);
        Assert.Equal("Size", group.Label);
        Assert.Equal(OptionSelectionMode.Single, group.Mode);
        Assert.Equal(1, group.MinSelections);
        Assert.Equal(1, group.MaxSelections);
        Assert.Contains(group.Values, value => value.Label == "L");
    }

    [Fact]
    public void Multiple_option_group_exposes_minimum_and_maximum_inputs()
    {
        RegisterCatalogServices(new ProductStoreFake(), new Category("tea-cat", "Trà"));
        var cut = Render<MenuManagement>();

        cut.FindAll("button").Single(button => button.TextContent.Contains("Nhóm tùy chọn")).Click();
        cut.Find("#option-mode-multiple").Change(true);

        Assert.Equal("Tối thiểu khi bắt buộc", cut.Find("label[for='option-group-min']").TextContent.Trim());
        Assert.NotNull(cut.Find("#option-group-max"));
        Assert.Empty(cut.FindAll("#option-group-required"));
    }

    [Fact]
    public void Product_validation_marks_each_invalid_control_and_places_its_error_inside_the_field()
    {
        RegisterCatalogServices(new ProductStoreFake(), new Category("tea-cat", "Trà"));
        var cut = Render<MenuManagement>();

        cut.Find("button[data-target='menu-product-editor']").Click();
        cut.Find("[data-purpose='product-editor-dialog']").QuerySelectorAll("button").Single(button => button.TextContent.Trim() == "Thêm món").Click();

        AssertInvalidField(cut.Find("#product-name"), "Nhập tên món.");
        AssertInvalidField(cut.Find("#product-price"), "Nhập giá bán hợp lệ");
        var categoryTrigger = cut.Find("button[aria-label='Chọn danh mục món']");
        AssertInvalidField(categoryTrigger, "Chọn một danh mục đang dùng.");
        Assert.DoesNotContain("Nhập tên, chọn danh mục", cut.Markup);
    }

    [Fact]
    public void Selected_product_category_updates_Blazor_state_and_saves_without_category_error()
    {
        var productStore = new ProductStoreFake();
        RegisterCatalogServices(productStore, new Category("tea-cat", "Trà"));
        var cut = Render<MenuManagement>();

        cut.Find("button[data-target='menu-product-editor']").Click();
        cut.Find("#product-name").Change("Trà đào");
        cut.Find("#product-price").Change("35000");
        cut.Find("#product-category-list [data-slot='combobox-item'][data-value='tea-cat']").Click();
        cut.Find("[data-purpose='product-editor-dialog']").QuerySelectorAll("button").Single(button => button.TextContent.Trim() == "Thêm món").Click();

        var product = Assert.Single(productStore.Products);
        Assert.Equal("tea-cat", product.CategoryId);
        Assert.DoesNotContain("Chọn một danh mục đang dùng.", cut.Markup);
    }

    [Fact]
    public void Option_value_validation_is_rendered_below_the_specific_invalid_inputs()
    {
        RegisterCatalogServices(new ProductStoreFake(), new Category("tea-cat", "Trà"));
        var cut = Render<MenuManagement>();

        cut.FindAll("button").Single(button => button.TextContent.Contains("Nhóm tùy chọn")).Click();
        // Group ordering now uses reorder controls rather than a numeric editor. Validate the
        // editable Multiple selection bound instead of a removed control.
        cut.Find("#option-mode-multiple").Change(true);
        cut.Find("#option-group-max").Change("không-hợp-lệ");
        cut.FindAll("input[placeholder='Ví dụ: L']").Single().Change("");
        cut.Find("input[id^='option-value-price-']").Change("abc");
        cut.FindAll("button").Single(button => button.TextContent.Trim() == "Lưu nhóm").Click();

        AssertInvalidField(cut.Find("#option-group-label"), "Nhập tên nhóm tùy chọn.");
        AssertInvalidField(cut.Find("#option-group-max"), "Nhập số lựa chọn tối đa hợp lệ.");
        AssertInvalidField(cut.Find("input[id^='option-value-label-']"), "Nhập tên giá trị tùy chọn.");
        AssertInvalidField(cut.Find("input[id^='option-value-price-']"), "Nhập mức điều chỉnh giá hợp lệ.");
    }

    private static void AssertInvalidField(AngleSharp.Dom.IElement control, string errorText)
    {
        Assert.Equal("true", control.GetAttribute("aria-invalid"));
        var field = control.Closest("[data-slot='field']");
        Assert.NotNull(field);
        Assert.Equal("true", field!.GetAttribute("data-invalid"));
        Assert.Contains(errorText, field.TextContent);
        Assert.NotNull(field.QuerySelector("[data-slot='field-error']"));
    }

    [Fact]
    public void Catalog_editors_use_dialogs_library_radios_and_searchable_multi_comboboxes()
    {
        var productStore = new ProductStoreFake(new Product("tea", "Trà sữa", 45_000m, "Trà", categoryId: "tea-cat"));
        RegisterCatalogServices(productStore, new Category("tea-cat", "Trà"));
        var cut = Render<MenuManagement>();

        var editorDialogs = new[]
        {
            cut.Find("[data-purpose='category-editor-dialog']"),
            cut.Find("[data-purpose='option-group-editor-dialog']"),
            cut.Find("[data-purpose='combo-editor-dialog']"),
            cut.Find("[data-purpose='product-editor-dialog']")
        };
        Assert.All(editorDialogs, dialog =>
        {
            Assert.Contains("bg-card", dialog.ClassList);
            Assert.Contains("rounded-xl", dialog.ClassList);
            Assert.Contains("shadow-none", dialog.ClassList);
        });
        Assert.Equal(2, cut.FindAll("[data-slot='radio-group-item']").Count);

        cut.FindAll("button").Single(button => button.TextContent.Trim() == "Combo").Click();
        Assert.NotEmpty(cut.FindAll("[data-slot='combobox'][data-multiple='true']"));
        Assert.NotNull(cut.Find("input[placeholder='Tìm danh mục…']"));
        Assert.NotNull(cut.Find("input[placeholder='Tìm món…']"));
    }

    [Fact]
    public void Newly_created_option_group_is_immediately_assignable_to_a_product()
    {
        var productStore = new ProductStoreFake();
        RegisterCatalogServices(productStore, new Category("tea-cat", "Trà"));
        var cut = Render<MenuManagement>();

        cut.FindAll("button").Single(button => button.TextContent.Contains("Nhóm tùy chọn")).Click();
        cut.Find("#option-group-label").Change("Độ ngọt");
        cut.FindAll("input[placeholder='Ví dụ: L']").Single().Change("100%");
        cut.FindAll("button").Single(button => button.TextContent.Trim() == "Lưu nhóm").Click();

        cut.Find("button[data-target='menu-product-editor']").Click();
        Assert.Equal("Độ ngọt", cut.Find("#product-option-group-list [data-slot='combobox-item']").TextContent.Trim());
    }

    [Fact]
    public void Product_editor_assigns_reorders_and_requires_option_groups()
    {
        var productStore = new ProductStoreFake(new Product("milk-tea", "Trà sữa", 55_000m, "Trà sữa", categoryId: "tea-cat"));
        var categoryStore = new CategoryStoreFake(new Category("tea-cat", "Trà sữa"));
        var optionStore = new OptionGroupStoreFake(
            new MenuOptionGroup("size", "Size", OptionSelectionMode.Single, 1, 1, 0, true, false, [new MenuOptionValue("m", "M", 0, 0)]),
            new MenuOptionGroup("topping", "Topping", OptionSelectionMode.Multiple, 0, 3, 1, true, false, [new MenuOptionValue("pearl", "Trân châu", 5_000, 0)]));
        var assignmentStore = new ProductOptionAssignmentStoreFake();
        var comboStore = new ComboStoreFake();
        Services.AddSingleton<IProductStore>(productStore);
        Services.AddSingleton<ICategoryStore>(categoryStore);
        Services.AddSingleton<IOptionGroupStore>(optionStore);
        Services.AddSingleton<IProductOptionAssignmentStore>(assignmentStore);
        Services.AddSingleton<IComboStore>(comboStore);
        Services.AddSingleton(new CatalogAdministration(categoryStore, optionStore, assignmentStore, comboStore, productStore));
        var cut = Render<MenuManagement>();

        cut.Find("button[aria-label='Sửa món Trà sữa']").Click();
        cut.Find("[data-slot='combobox-item'][data-value='size']").Click();
        cut.Find("[data-slot='combobox-item'][data-value='topping']").Click();
        Assert.DoesNotContain(cut.FindAll("button"), button => button.TextContent.Contains("Gán nhóm"));
        cut.FindAll("button[aria-label='Đưa nhóm lên']").Last().Click();
        cut.Find("[aria-label='Bắt buộc Topping']").Change(true);
        cut.FindAll("button").Single(button => button.TextContent.Contains("Lưu món")).Click();

        var assignments = assignmentStore.Assignments.Where(assignment => assignment.ProductId == "milk-tea").OrderBy(assignment => assignment.SortOrder).ToList();
        Assert.Equal(["topping", "size"], assignments.Select(assignment => assignment.OptionGroupId).ToList());
        Assert.True(assignments[0].IsRequired);
    }

    [Fact]
    public void Product_editor_hides_assigned_option_groups_until_removed()
    {
        var productStore = new ProductStoreFake(new Product("milk-tea", "Trà sữa", 55_000m, "Trà sữa", categoryId: "tea-cat"));
        var categoryStore = new CategoryStoreFake(new Category("tea-cat", "Trà sữa"));
        var optionStore = new OptionGroupStoreFake(
            new MenuOptionGroup("size", "Size", OptionSelectionMode.Single, 1, 1, 0, true, false, [new MenuOptionValue("m", "M", 0, 0)]));
        var assignmentStore = new ProductOptionAssignmentStoreFake();
        var comboStore = new ComboStoreFake();
        Services.AddSingleton<IProductStore>(productStore);
        Services.AddSingleton<ICategoryStore>(categoryStore);
        Services.AddSingleton<IOptionGroupStore>(optionStore);
        Services.AddSingleton<IProductOptionAssignmentStore>(assignmentStore);
        Services.AddSingleton<IComboStore>(comboStore);
        Services.AddSingleton(new CatalogAdministration(categoryStore, optionStore, assignmentStore, comboStore, productStore));
        var cut = Render<MenuManagement>();

        cut.Find("button[aria-label='Sửa món Trà sữa']").Click();
        cut.Find("[data-slot='combobox-item'][data-value='size']").Click();
        Assert.DoesNotContain(cut.FindAll("[data-slot='combobox-item']"), item => item.GetAttribute("data-value") == "size");
        cut.FindAll("button").Single(button => button.TextContent.Trim() == "Gỡ").Click();
        Assert.Single(cut.FindAll("[data-slot='combobox-item'][data-value='size']"));
    }

    [Fact]
    public void Bulk_option_dialog_applies_groups_to_many_products_and_can_remove_them()
    {
        var productStore = new ProductStoreFake(
            new Product("milk-tea", "Trà sữa", 55_000m, "Trà sữa", categoryId: "tea-cat"),
            new Product("coffee", "Cà phê", 30_000m, "Cà phê", categoryId: "coffee-cat"));
        var categoryStore = new CategoryStoreFake(new Category("tea-cat", "Trà sữa"), new Category("coffee-cat", "Cà phê"));
        var optionStore = new OptionGroupStoreFake(
            new MenuOptionGroup("size", "Size", OptionSelectionMode.Single, 1, 1, 0, true, false, [new MenuOptionValue("m", "M", 0, 0)]),
            new MenuOptionGroup("topping", "Topping", OptionSelectionMode.Multiple, 1, 2, 1, true, false, [new MenuOptionValue("pearl", "Trân châu", 5_000, 0)]),
            new MenuOptionGroup("gone", "Size cũ", OptionSelectionMode.Single, 1, 1, 2, false, true, [new MenuOptionValue("c", "C", 0, 0)]));
        var assignmentStore = new ProductOptionAssignmentStoreFake(new ProductOptionAssignment("coffee", "size", 0));
        var comboStore = new ComboStoreFake();
        Services.AddSingleton<IProductStore>(productStore);
        Services.AddSingleton<ICategoryStore>(categoryStore);
        Services.AddSingleton<IOptionGroupStore>(optionStore);
        Services.AddSingleton<IProductOptionAssignmentStore>(assignmentStore);
        Services.AddSingleton<IComboStore>(comboStore);
        Services.AddSingleton(new CatalogAdministration(categoryStore, optionStore, assignmentStore, comboStore, productStore));
        var cut = Render<MenuManagement>();

        cut.FindAll("button").Single(button => button.TextContent.Contains("Áp tùy chọn hàng loạt")).Click();

        Assert.DoesNotContain("Size cũ", cut.Find("#menu-bulk-options").TextContent);

        cut.Find("#bulk-option-group-list [data-slot='combobox-item'][data-value='size']").Click();
        cut.Find("#bulk-option-group-list [data-slot='combobox-item'][data-value='topping']").Click();
        Assert.Contains("Tùy chọn", cut.Find("[data-purpose='bulk-option-requirement']").TextContent);
        cut.Find("#bulk-required-topping").Change(true);
        cut.Find("#bulk-product-list [data-slot='combobox-item'][data-value='milk-tea']").Click();
        cut.Find("#bulk-product-list [data-slot='combobox-item'][data-value='coffee']").Click();

        cut.FindAll("button").Single(button => button.TextContent.Contains("Thêm tùy chọn")).Click();

        var milkTea = assignmentStore.Assignments.Where(assignment => assignment.ProductId == "milk-tea").OrderBy(assignment => assignment.SortOrder).ToList();
        Assert.Equal(["size", "topping"], milkTea.Select(assignment => assignment.OptionGroupId).ToList());
        Assert.False(milkTea.Single(assignment => assignment.OptionGroupId == "size").IsRequired);
        Assert.True(milkTea.Single(assignment => assignment.OptionGroupId == "topping").IsRequired);
        var coffee = assignmentStore.Assignments.Where(assignment => assignment.ProductId == "coffee").OrderBy(assignment => assignment.SortOrder).ToList();
        Assert.Equal(["size", "topping"], coffee.Select(assignment => assignment.OptionGroupId).ToList());
        Assert.False(coffee.Single(assignment => assignment.OptionGroupId == "size").IsRequired); // assignment cũ giữ nguyên
        Assert.True(coffee.Single(assignment => assignment.OptionGroupId == "topping").IsRequired);

        cut.FindAll("button").Single(button => button.TextContent.Contains("Áp tùy chọn hàng loạt")).Click();
        cut.Find("#bulk-mode-remove").Change(true);
        cut.Find("#bulk-option-group-list [data-slot='combobox-item'][data-value='size']").Click();
        cut.Find("#bulk-product-list [data-slot='combobox-item'][data-value='coffee']").Click();
        cut.FindAll("button").Single(button => button.TextContent.Contains("Gỡ tùy chọn")).Click();

        var coffeeAfter = assignmentStore.Assignments.Where(assignment => assignment.ProductId == "coffee").ToList();
        Assert.Equal(["topping"], coffeeAfter.Select(assignment => assignment.OptionGroupId).ToList());
        Assert.Equal(2, assignmentStore.Assignments.Count(assignment => assignment.ProductId == "milk-tea"));
    }

    [Fact]
    public void Combo_editor_shows_field_local_errors_instead_of_one_message_at_the_bottom()
    {
        var productStore = new ProductStoreFake();
        var categoryStore = new CategoryStoreFake(new Category("coffee-cat", "Cà phê"));
        var optionStore = new OptionGroupStoreFake();
        var assignmentStore = new ProductOptionAssignmentStoreFake();
        var comboStore = new ComboStoreFake();
        Services.AddSingleton<IProductStore>(productStore);
        Services.AddSingleton<ICategoryStore>(categoryStore);
        Services.AddSingleton<IOptionGroupStore>(optionStore);
        Services.AddSingleton<IProductOptionAssignmentStore>(assignmentStore);
        Services.AddSingleton<IComboStore>(comboStore);
        Services.AddSingleton(new CatalogAdministration(categoryStore, optionStore, assignmentStore, comboStore, productStore));
        var cut = Render<MenuManagement>();

        cut.FindAll("button").Single(button => button.TextContent.Trim() == "Combo").Click();
        cut.FindAll("button").Single(button => button.TextContent.Contains("Lưu combo")).Click();

        var comboDialog = cut.Find("[data-purpose='combo-editor-dialog']");
        var nameField = comboDialog.QuerySelectorAll("[data-slot='field']").Where(field => field.QuerySelector("#combo-name") is not null).First();
        Assert.Contains("Nhập tên combo.", nameField.TextContent);
        var labelField = comboDialog.QuerySelectorAll("[data-slot='field']").Where(field => field.QuerySelector("input[id^='combo-slot-label-']") is not null).First();
        Assert.Contains("Nhập tên slot.", labelField.TextContent);
        Assert.Contains("Chọn ít nhất một món hoặc danh mục.", comboDialog.TextContent);

        comboDialog.QuerySelectorAll("input[id^='combo-slot-label-']")[0].Change("Đồ uống");
        comboDialog.QuerySelectorAll("input[id^='combo-slot-quantity-']")[0].Change("0");
        cut.FindAll("button").Single(button => button.TextContent.Contains("Lưu combo")).Click();

        var quantityField = comboDialog.QuerySelectorAll("[data-slot='field']").Where(field => field.QuerySelector("input[id^='combo-slot-quantity-']") is not null).First();
        Assert.Contains("Số lượng phải lớn hơn 0.", quantityField.TextContent);
        Assert.DoesNotContain("Nhập tên, giá và thứ tự combo hợp lệ.", cut.Markup);
        Assert.Empty(comboStore.Combos);
    }

    [Fact]
    public void Duplicate_category_product_and_combo_names_are_rejected_at_their_fields()
    {
        var productStore = new ProductStoreFake(new Product("coffee", "Cà phê", 35_000m, "Cà phê", categoryId: "coffee-cat"));
        var categoryStore = new CategoryStoreFake(new Category("coffee-cat", "Cà phê"));
        var optionStore = new OptionGroupStoreFake();
        var assignmentStore = new ProductOptionAssignmentStoreFake();
        var comboStore = new ComboStoreFake(new ComboProduct("combo-old", "Combo cũ", 120_000m, 0, true, false,
            [new ComboSlot("drink", "Đồ uống", 1, 0, ["coffee"], [])]));
        Services.AddSingleton<IProductStore>(productStore);
        Services.AddSingleton<ICategoryStore>(categoryStore);
        Services.AddSingleton<IOptionGroupStore>(optionStore);
        Services.AddSingleton<IProductOptionAssignmentStore>(assignmentStore);
        Services.AddSingleton<IComboStore>(comboStore);
        Services.AddSingleton(new CatalogAdministration(categoryStore, optionStore, assignmentStore, comboStore, productStore));
        var cut = Render<MenuManagement>();

        cut.FindAll("button").Single(button => button.TextContent.Trim() == "Danh mục").Click();
        cut.Find("#category-name").Change("cà phê");
        cut.FindAll("button").Single(button => button.TextContent.Contains("Lưu danh mục")).Click();
        var categoryField = cut.FindAll("[data-slot='field']").First(field => field.QuerySelector("#category-name") is not null);
        Assert.Contains("Danh mục đã tồn tại.", categoryField.TextContent);
        Assert.Single(categoryStore.Categories);

        cut.Find("button[data-target='menu-product-editor']").Click();
        cut.Find("#product-name").Change("cà  phê");
        cut.Find("#product-price").Change("35000");
        cut.Find("#product-category-list [data-slot='combobox-item'][data-value='coffee-cat']").Click();
        cut.FindAll("button").Single(button => button.TextContent.Contains("Thêm món") && button.GetAttribute("data-target") is null).Click();
        var productDialog = cut.Find("[data-purpose='product-editor-dialog']");
        var productNameField = productDialog.QuerySelectorAll("[data-slot='field']").Where(field => field.QuerySelector("#product-name") is not null).First();
        Assert.Contains("Tên món đã tồn tại.", productNameField.TextContent);
        Assert.Single(productStore.Products);
        Assert.Empty(assignmentStore.Assignments);

        cut.FindAll("button").Single(button => button.TextContent.Trim() == "Combo").Click();
        cut.Find("#combo-name").Change("combo cũ");
        cut.FindAll("input[id^='combo-slot-label-']")[0].Change("Đồ uống");
        cut.Find("[id^='combo-product-list-'] [data-slot='combobox-item'][data-value='coffee']").Click();
        cut.FindAll("button").Single(button => button.TextContent.Contains("Lưu combo")).Click();
        var comboDialog = cut.Find("[data-purpose='combo-editor-dialog']");
        var comboNameField = comboDialog.QuerySelectorAll("[data-slot='field']").Where(field => field.QuerySelector("#combo-name") is not null).First();
        Assert.Contains("Combo đã tồn tại.", comboNameField.TextContent);
        Assert.Single(comboStore.Combos);
    }

    [Fact]
    public void Archived_category_remains_visible_and_can_be_restored()
    {
        var productStore = new ProductStoreFake();
        var categoryStore = new CategoryStoreFake(new Category("tea-cat", "Trà sữa"));
        var optionStore = new OptionGroupStoreFake();
        var assignmentStore = new ProductOptionAssignmentStoreFake();
        var comboStore = new ComboStoreFake();
        Services.AddSingleton<IProductStore>(productStore);
        Services.AddSingleton<ICategoryStore>(categoryStore);
        Services.AddSingleton<IOptionGroupStore>(optionStore);
        Services.AddSingleton<IProductOptionAssignmentStore>(assignmentStore);
        Services.AddSingleton<IComboStore>(comboStore);
        Services.AddSingleton(new CatalogAdministration(categoryStore, optionStore, assignmentStore, comboStore, productStore));
        var cut = Render<MenuManagement>();

        cut.Find("button[aria-label='Lưu trữ danh mục Trà sữa']").Click();
        Assert.Contains("Trà sữa", cut.Markup);
        Assert.Contains("Đã lưu trữ", cut.Markup);
        cut.Find("button[aria-label='Khôi phục danh mục Trà sữa']").Click();

        Assert.Contains(categoryStore.Categories, category => category.Id == "tea-cat" && category.IsActive && !category.IsArchived);
        Assert.NotEmpty(cut.FindAll("button[aria-label='Lưu trữ danh mục Trà sữa']"));
    }

    [Fact]
    public void Add_edit_and_archive_keep_the_management_store_semantics()
    {
        var existing = new Product("existing", "Món cũ", 20_000m, "Cà phê", categoryId: "coffee-cat");
        var store = new ProductStoreFake(existing);
        RegisterCatalogServices(store, new Category("coffee-cat", "Cà phê"), new Category("tea-cat", "Trà"));
        var cut = Render<MenuManagement>();

        cut.FindAll("button").First(button => button.TextContent.Contains("Thêm món")).Click();
        var editorButtons = cut.Find("[data-purpose='product-editor-dialog']").QuerySelectorAll("button");
        var cancelButton = editorButtons.Single(button => button.TextContent.Trim() == "Hủy");
        var addButton = editorButtons.Single(button => button.TextContent.Trim() == "Thêm món");
        Assert.Null(cancelButton.GetAttribute("style"));
        Assert.Null(addButton.GetAttribute("style"));
        Assert.Contains("h-8", cancelButton.ClassList);
        Assert.Contains("h-8", addButton.ClassList);
        cut.Find("#product-name").Change("  Món mới  ");
        cut.Find("#product-price").Change("42000");
        cut.FindAll("#product-category-list [data-slot='combobox-item']").Single(item => item.TextContent.Trim() == "Trà").Click();
        addButton.Click();

        Assert.Contains(store.Products, product => product.Name == "Món mới" && product.Price == 42_000m && product.Category == "Trà" && product.CategoryId == "tea-cat");

        cut.Find("button[aria-label='Sửa món Món cũ']").Click();
        Assert.Contains("Chỉnh sửa món", cut.Markup);
        Assert.Equal("Món cũ", cut.Find("#product-name").GetAttribute("value"));
        cut.Find("#product-name").Change("Món đã sửa");
        cut.FindAll("button").Single(button => button.TextContent.Contains("Lưu món")).Click();
        Assert.Contains(store.Products, product => product.Id == existing.Id && product.Name == "Món đã sửa");

        cut.Find("button[aria-label='Lưu trữ món Món đã sửa']").Click();
        Assert.Contains(store.Products, product => product.IsArchived && !product.IsAvailable);
    }

    private void RegisterCatalogServices(ProductStoreFake productStore, params Category[] categories)
    {
        var categoryStore = new CategoryStoreFake(categories);
        var optionStore = new OptionGroupStoreFake();
        var assignmentStore = new ProductOptionAssignmentStoreFake();
        var comboStore = new ComboStoreFake();
        Services.AddSingleton<IProductStore>(productStore);
        Services.AddSingleton<ICategoryStore>(categoryStore);
        Services.AddSingleton<IOptionGroupStore>(optionStore);
        Services.AddSingleton<IProductOptionAssignmentStore>(assignmentStore);
        Services.AddSingleton<IComboStore>(comboStore);
        Services.AddSingleton(new CatalogAdministration(categoryStore, optionStore, assignmentStore, comboStore, productStore));
    }
}

public sealed class OrderScreenConfiguratorTests : BunitContext
{
    public OrderScreenConfiguratorTests()
    {
        Services.AddSingleton<IOrderStore>(new OrderStoreFake());
        Services.AddSingleton<ISalesOrderCodeIssuer>(new OrderStoreCodeIssuer(new OrderStoreFake()));
        JSInterop.SetupVoid("pos.closeDialog", _ => true);
        JSInterop.SetupVoid("toast.warning", _ => true);
    }

    [Fact]
    public void Configurable_product_enforces_required_choice_and_adds_adjusted_line()
    {
        var cart = new Cart();
        var product = new Product("tea", "Trà sữa", 50_000m, "Trà sữa");
        Services.AddSingleton(cart);
        Services.AddSingleton<IProductStore>(new ProductStoreFake(product));
        Services.AddSingleton<ISettingsStore>(new SettingsStoreFake());
        Services.AddSingleton<ICategoryStore>(new CategoryStoreFake(new Category("tea-cat", "Trà sữa")));
        Services.AddSingleton<IOptionGroupStore>(new OptionGroupStoreFake(
            new MenuOptionGroup("size", "Size", OptionSelectionMode.Single, 1, 1, 0, true, false, [
                new MenuOptionValue("m", "M", 0, 0),
                new MenuOptionValue("l", "L", 10_000m, 1),
            ])));
        Services.AddSingleton<IProductOptionAssignmentStore>(new ProductOptionAssignmentStoreFake(
            new ProductOptionAssignment("tea", "size", 0, true)));
        Services.AddSingleton<IComboStore>(new ComboStoreFake());

        var cut = Render<OrderScreen>();
        cut.FindAll("button").Single(button => button.TextContent.Contains("Trà sữa") && button.TextContent.Contains("50.000")).Click();

        Assert.Contains("Bắt buộc chọn 1 lựa chọn", cut.Markup);
        Assert.Empty(cart.Lines);

        cut.FindAll("button").Single(button => button.TextContent.Contains("L") && button.TextContent.Contains("10.000")).Click();
        cut.Find("#config-note").Change(" không dùng sữa đặc ");
        Assert.Contains(Money.Format(60_000m), cut.Markup);
        cut.FindAll("button").Single(button => button.TextContent.Contains("Thêm vào giỏ")).Click();

        var line = Assert.Single(cart.Lines);
        Assert.Equal(60_000m, line.UnitPrice);
        Assert.Equal("L", Assert.Single(line.SelectedOptions).ValueLabel);
        Assert.Equal("không dùng sữa đặc", line.Note);
    }

    [Fact]
    public async Task Insufficient_recipe_stock_blocks_add_to_cart_without_override_even_when_negative_stock_is_enabled()
    {
        var cart = new Cart();
        var product = new Product("tea", "Trà sữa", 50_000m, "Trà sữa");
        var inventory = new InMemoryInventoryStore();
        await inventory.SaveIngredientAsync(new Ingredient("milk", "Sữa", "ml", "", 0m, IngredientStatus.Active));
        await inventory.SaveRecipeAsync(new RecipeItem("recipe", RecipeTargetType.Product, product.Id, "milk", 40m));

        Services.AddSingleton(cart);
        Services.AddSingleton<IInventoryStore>(inventory);
        Services.AddSingleton<IProductStore>(new ProductStoreFake(product));
        Services.AddSingleton<ISettingsStore>(new SettingsStoreFake
        {
            Features = new FeatureToggleSettings(InventoryEnabled: true, RecipeEnabled: true, HardBlockOutOfStock: false, AllowNegativeStock: true)
        });
        Services.AddSingleton<ICategoryStore>(new CategoryStoreFake());
        Services.AddSingleton<IOptionGroupStore>(new OptionGroupStoreFake());
        Services.AddSingleton<IProductOptionAssignmentStore>(new ProductOptionAssignmentStoreFake());
        Services.AddSingleton<IComboStore>(new ComboStoreFake());

        var cut = Render<OrderScreen>();
        cut.FindAll("button").Single(button => button.TextContent.Contains("Trà sữa") && button.TextContent.Contains("50.000")).Click();
        await cut.FindAll("button").Single(button => button.TextContent.Contains("Thêm vào giỏ")).ClickAsync(new MouseEventArgs());

        cut.WaitForAssertion(() => Assert.Contains("Không đủ tồn kho để thêm vào giỏ: Sữa: cần 40 ml, hiện có 0 ml.", cut.Markup));
        Assert.Empty(cart.Lines);
    }

    [Fact]
    public void Long_product_and_combo_names_are_clamped_to_two_lines()
    {
        var product = new Product("long", "Trà sữa ô long kem cheese trân châu đường đen đặc biệt", 55_000m, "Trà");
        var combo = new ComboProduct("long-combo", "Combo buổi chiều dành cho cả gia đình", 120_000m, 0,
            Slots: [new ComboSlot("drink", "Nước", 1, 0, EligibleProductIds: [product.Id])]);
        Services.AddSingleton(new Cart());
        Services.AddSingleton<IProductStore>(new ProductStoreFake(product));
        Services.AddSingleton<ISettingsStore>(new SettingsStoreFake());
        Services.AddSingleton<ICategoryStore>(new CategoryStoreFake());
        Services.AddSingleton<IOptionGroupStore>(new OptionGroupStoreFake());
        Services.AddSingleton<IProductOptionAssignmentStore>(new ProductOptionAssignmentStoreFake());
        Services.AddSingleton<IComboStore>(new ComboStoreFake(combo));

        var cut = Render<OrderScreen>();
        var titles = cut.FindAll("h3");
        Assert.All(titles, title => Assert.Contains("line-clamp-2", title.ClassList));
        Assert.All(titles, title => Assert.Contains("min-h-10", title.ClassList));
        Assert.All(titles, title => Assert.Contains("whitespace-normal", title.ClassList));
        Assert.All(titles, title => Assert.Contains("overflow-hidden", title.ClassList));
    }

    [Fact]
    public void Combo_configurator_completes_repeated_slots_applies_surcharges_and_quantity()
    {
        var cart = new Cart();
        var tea = new Product("tea", "Trà", 30_000m, "Đồ uống", categoryId: "drink-cat");
        var combo = new ComboProduct("family", "Combo gia đình", 100_000m, 0, Slots:
        [
            new ComboSlot("drink", "Đồ uống", 2, 0, EligibleCategoryIds: ["drink-cat"],
                AllowProductOptions: true, AllowProductSurcharge: true, ProductSurcharge: 5_000m, AllowOptionSurcharges: true)
        ]);
        Services.AddSingleton(cart);
        Services.AddSingleton<IProductStore>(new ProductStoreFake(tea));
        Services.AddSingleton<ISettingsStore>(new SettingsStoreFake());
        Services.AddSingleton<ICategoryStore>(new CategoryStoreFake(new Category("drink-cat", "Đồ uống")));
        Services.AddSingleton<IOptionGroupStore>(new OptionGroupStoreFake(
            new MenuOptionGroup("size", "Size", OptionSelectionMode.Single, 1, 1, 0, true, false,
                [new MenuOptionValue("l", "L", 10_000m, 0)])));
        Services.AddSingleton<IProductOptionAssignmentStore>(new ProductOptionAssignmentStoreFake(
            new ProductOptionAssignment("tea", "size", 0, true)));
        Services.AddSingleton<IComboStore>(new ComboStoreFake(combo));

        var cut = Render<OrderScreen>();
        cut.FindAll("button").Single(button => button.TextContent.Contains("Combo gia đình")).Click();
        Assert.Contains("Đồ uống #1", cut.Markup);
        Assert.Contains("Đồ uống #2", cut.Markup);

        cut.Find("button[data-combo-slot='drink:0'][data-product-id='tea']").Click();
        cut.Find("button[data-combo-slot='drink:1'][data-product-id='tea']").Click();
        cut.Find("button[data-combo-slot='drink:0'][data-option-value-id='l']").Click();
        cut.Find("button[data-combo-slot='drink:1'][data-option-value-id='l']").Click();
        cut.Find("button[aria-label='Tăng số lượng combo']").Click();
        cut.FindAll("button").Single(button => button.TextContent.Contains("Thêm combo")).Click();

        var line = Assert.Single(cart.Lines);
        Assert.Equal(2, line.Quantity);
        Assert.Equal(2, line.ComboComponents.Count);
        Assert.Equal(130_000m, line.UnitPrice);
        Assert.Equal(260_000m, line.LineTotal);
    }

    [Fact]
    public async Task Customer_lookup_dialog_attaches_masked_member_to_cart()
    {
        var cart = new Cart();
        Services.AddSingleton(cart);
        Services.AddSingleton<IProductStore>(new ProductStoreFake());
        Services.AddSingleton<ISettingsStore>(new SettingsStoreFake());
        Services.AddSingleton<ICategoryStore>(new CategoryStoreFake());
        Services.AddSingleton<IOptionGroupStore>(new OptionGroupStoreFake());
        Services.AddSingleton<IProductOptionAssignmentStore>(new ProductOptionAssignmentStoreFake());
        Services.AddSingleton<IComboStore>(new ComboStoreFake());
        Services.AddSingleton<ICustomerStore>(new InMemoryCustomerStore([
            new Customer("c1", CustomerPrivacy.NormalizePhone("0912345678"), "An Nguyễn", "Gold")
        ]));
        Services.AddSingleton<ICustomerTierStore>(new InMemoryCustomerTierStore());
        Services.AddSingleton<ILoyaltyBalanceReader>(new LoyaltyLedger([
            new LoyaltyLedgerEntry("e1", "c1", "OLD", LoyaltyLedgerEntryType.Earn, 42, 0m, "earn", "system", "shift", "test", DateTimeOffset.Now)
        ]));
        Services.AddSingleton<CustomerLookupService>();
        var users = new CustomerLookupUserStore();
        var auth = new AuthSession(users, new WorkSessionStoreFake(), new PasswordHasherFake());
        await auth.SetupAdministratorAsync("Quản lý", "admin", "StrongPass!1");
        await auth.LoginAsync("admin", "StrongPass!1");
        Services.AddSingleton(auth);
        Services.AddSingleton<IPosSession>(auth);

        var cut = Render<OrderScreen>();
        cut.Find("#customer-phone-search").Input("5678");
        Assert.DoesNotContain(cut.FindAll("button"), button => button.TextContent.Trim() == "Tìm");
        cut.WaitForAssertion(() => Assert.Contains("***678", cut.Markup), TimeSpan.FromSeconds(2));
        Assert.Contains("42 điểm", cut.Markup);
        cut.FindAll("button").Single(button => button.TextContent.Trim() == "Gắn").Click();

        // Attach awaits the lookup service; wait for the asynchronous handler instead of racing it under load.
        cut.WaitForAssertion(() => Assert.NotNull(cart.CustomerSnapshot), TimeSpan.FromSeconds(5));
        Assert.Equal("An Nguyễn", cart.CustomerSnapshot!.DisplayName);
    }

    [Fact]
    public async Task Discount_dialog_accepts_manager_approval_for_cashier_without_discount_claim()
    {
        var cart = new Cart();
        var product = new Product("coffee", "Cà phê", 100_000m, "Đồ uống");
        Services.AddSingleton(cart);
        Services.AddSingleton<IProductStore>(new ProductStoreFake(product));
        Services.AddSingleton<ISettingsStore>(new SettingsStoreFake());
        Services.AddSingleton<ICategoryStore>(new CategoryStoreFake());
        Services.AddSingleton<IOptionGroupStore>(new OptionGroupStoreFake());
        Services.AddSingleton<IProductOptionAssignmentStore>(new ProductOptionAssignmentStoreFake());
        Services.AddSingleton<IComboStore>(new ComboStoreFake());
        var users = new ApprovalUserStore([
            TestUserFactory.Create("cashier", "Thu ngân", new HashSet<PosPermission> { PosPermission.SalesAccess }),
            TestUserFactory.Create("manager", "Quản lý", new HashSet<PosPermission> { PosPermission.DiscountOverrideLimit })
        ]);
        var auth = new AuthSession(users, new WorkSessionStoreFake(), new PasswordHasherFake());
        Assert.True((await auth.LoginAsync("cashier", "StrongPass!1")).Success);
        Services.AddSingleton(auth);
        Services.AddSingleton<IPosSession>(auth);
        Services.AddSingleton<IManagerApprovalService>(new ManagerApprovalService(users, new PasswordHasherFake()));

        var cut = Render<OrderScreen>();
        await cut.InvokeAsync(() => cart.Add(product));
        cut.Find("#discount-amount").Change("10000");
        cut.Find("#discount-reason").Change("Khách VIP");
        cut.Find("#approval-username").Change("manager");
        cut.Find("#approval-password").Change("StrongPass!1");
        await cut.FindAll("#discounts-promotions button").Single(button => button.TextContent.Trim() == "Áp dụng"
            && button.GetAttribute("data-variant") == "default").ClickAsync(new());
        Assert.True(cart.Adjustments.Count > 0, cut.Find("[id='discounts-promotions']").TextContent);

        var adjustment = Assert.Single(cart.Adjustments);
        Assert.Equal(10_000m, cart.DiscountTotal);
        Assert.Equal("cashier", adjustment.ActorId);
        Assert.Equal("manager", adjustment.ApproverId);
    }

    [Fact]
    public void Cart_line_note_can_be_edited_without_affecting_other_lines()
    {
        var cart = new Cart();
        var product = new Product("tea", "Trà sữa", 50_000m, "Trà sữa");
        cart.AddConfigured(product, [new CartSelectedOption("size", "Size", "m", "M", 0)], "ít đá");
        cart.AddConfigured(product, [new CartSelectedOption("size", "Size", "l", "L", 10_000m)], "");
        Services.AddSingleton(cart);
        Services.AddSingleton<IProductStore>(new ProductStoreFake(product));
        Services.AddSingleton<ISettingsStore>(new SettingsStoreFake());
        Services.AddSingleton<ICategoryStore>(new CategoryStoreFake(new Category("tea-cat", "Trà sữa")));
        Services.AddSingleton<IOptionGroupStore>(new OptionGroupStoreFake());
        Services.AddSingleton<IProductOptionAssignmentStore>(new ProductOptionAssignmentStoreFake());
        Services.AddSingleton<IComboStore>(new ComboStoreFake());

        var cut = Render<OrderScreen>();
        cut.FindAll("button[aria-label='Sửa ghi chú Trà sữa']").First().Click();
        cut.Find("#line-note").Change("không dùng sữa đặc");
        cut.FindAll("button").Single(button => button.TextContent.Contains("Lưu ghi chú")).Click();

        Assert.Contains(cart.Lines, line => line.SelectedOptions.Single().ValueLabel == "M" && line.Note == "không dùng sữa đặc");
        Assert.Contains(cart.Lines, line => line.SelectedOptions.Single().ValueLabel == "L" && line.Note == "");
    }
}

public sealed class TransactionHistoryTests : BunitContext
{
    [Fact]
    public void Date_and_status_filters_use_non_overlapping_responsive_grid_and_filter_results()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var paid = HistoryOrder("PAID", today, OrderStatus.Paid);
        var cancelled = HistoryOrder("CANCELLED", today, OrderStatus.Cancelled);
        var yesterday = HistoryOrder("YESTERDAY", today.AddDays(-1), OrderStatus.Paid);
        Services.AddSingleton<IOrderStore>(new OrderStoreFake(paid, cancelled, yesterday));
        Services.AddSingleton<ISalesOrderCodeIssuer>(new OrderStoreCodeIssuer(new OrderStoreFake(paid, cancelled, yesterday)));
        Services.AddSingleton<IWorkSessionReportStore>(new WorkSessionReportStoreFake());
        Services.AddSingleton<IReceiptPrinter>(new PrinterFake());
        var cut = Render<TransactionHistory>();

        var filters = cut.Find("[data-purpose='history-filters']");
        Assert.Contains("xl:grid-cols-4", filters.ClassList);
        Assert.NotNull(filters.QuerySelector("[data-slot='button-group']"));
        cut.FindAll("[data-slot='combobox-item']").Single(item => item.TextContent.Trim() == "Đã hủy").Click();
        Assert.Contains("CANCELLED", cut.Markup);
        Assert.DoesNotContain("PAID", cut.Markup);

        cut.FindAll("[data-slot='combobox-item']").Single(item => item.TextContent.Trim() == "Tất cả giao dịch").Click();
        cut.Find("button[aria-label='Ngày trước']").Click();
        cut.WaitForAssertion(() => Assert.Contains("YESTERDAY", cut.Markup));
        Assert.DoesNotContain("CANCELLED", cut.Markup);
    }

    private static Order HistoryOrder(string code, DateOnly date, OrderStatus status) => new(
        code,
        new DateTimeOffset(date.ToDateTime(new TimeOnly(9, 0)), TimeZoneInfo.Local.GetUtcOffset(date.ToDateTime(new TimeOnly(9, 0)))),
        [new OrderItem("Trà", 30_000m, 1)], 30_000m, 0m, 0m, 30_000m,
        PaymentMethod.Cash, 30_000m, 0m, status, "Khách", "", CashierName: "Thu ngân");
}

public sealed class CheckoutTests : BunitContext
{
    [Fact]
    public async Task Back_to_sales_is_disabled_until_checkout_initialization_completes()
    {
        await RegisterCheckoutServices(CartWithCoffee(), new OrderStoreFake(), new PrinterFake());
        var workspace = new GatedCheckoutWorkspace();
        Services.AddSingleton<ISalesBillWorkspace>(workspace);
        var cut = Render<Checkout>();

        Assert.Equal("saving-bill", cut.Find("[data-checkout-stage]").GetAttribute("data-checkout-stage"));
        Assert.True(cut.Find("button[aria-label='Quay lại bán hàng']").HasAttribute("disabled"));

        workspace.Completion.SetResult(null);
        cut.WaitForAssertion(() =>
        {
            Assert.Equal("ready", cut.Find("[data-checkout-stage]").GetAttribute("data-checkout-stage"));
            Assert.False(cut.Find("button[aria-label='Quay lại bán hàng']").HasAttribute("disabled"));
        });
    }

    private sealed class GatedCheckoutWorkspace : ISalesBillWorkspace
    {
        public TaskCompletionSource<OpenBill?> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<OpenBill?> SaveCurrentAsync() => Completion.Task;
    }

    [Fact]
    public async Task Summary_displays_configured_options_and_per_item_note()
    {
        var cart = new Cart();
        var tea = new Product("tea", "Trà sữa", 50_000m, "Trà sữa");
        cart.AddConfigured(tea, [new CartSelectedOption("size", "Size", "l", "L", 10_000m)], "ít đá");
        await RegisterCheckoutServices(cart, new OrderStoreFake(), new PrinterFake());

        var cut = Render<Checkout>();

        Assert.Contains("L", cut.Markup);
        Assert.Contains("Ghi chú: ít đá", cut.Markup);
        Assert.Equal("ready", cut.Find("[data-checkout-stage]").GetAttribute("data-checkout-stage"));
    }

    [Fact]
    public async Task Cash_checkout_blocks_underpayment_and_shows_change_for_overpayment()
    {
        var cart = CartWithCoffee();
        await RegisterCheckoutServices(cart, new OrderStoreFake(), new PrinterFake());

        var cut = Render<Checkout>();
        var confirm = ConfirmButton(cut);
        Assert.True(confirm.HasAttribute("disabled"));
        Assert.Contains("Còn thiếu", cut.Markup);

        var suggestions = Payment.SuggestTendered(cart.Total);
        cut.FindAll("button").Single(button => button.TextContent.Trim() == Money.Format(suggestions[0])).Click();
        Assert.False(ConfirmButton(cut).HasAttribute("disabled"));

        cut.FindAll("button").Single(button => button.TextContent.Trim() == Money.Format(suggestions[1])).Click();
        Assert.Contains("Tiền thối", cut.Markup);
        Assert.Contains(Money.Amount(suggestions[1] - cart.Total), cut.Markup);
    }

    [Fact]
    public async Task Non_cash_checkout_persists_the_method_without_cash_tender()
    {
        var cart = CartWithCoffee();
        var orders = new OrderStoreFake();
        await RegisterCheckoutServices(cart, orders, new PrinterFake());
        var cut = Render<Checkout>();

        cut.FindAll("button").Single(button => button.TextContent.Trim() == "Thẻ").Click();
        Assert.True(ConfirmButton(cut).HasAttribute("disabled"));
        cut.Find("#payment-reference").Change("EDC-123");
        cut.Find("#payment-reference-confirmed").Change(true);
        Assert.False(ConfirmButton(cut).HasAttribute("disabled"));
        ConfirmButton(cut).Click();

        var saved = Assert.Single(orders.Saved);
        Assert.Equal(PaymentMethod.Card, saved.Method);
        Assert.Equal(0m, saved.Tendered);
        var payment = Assert.Single(saved.Payments);
        Assert.Equal(PaymentConfirmationSource.Manual, payment.ConfirmationSource);
        Assert.Equal("EDC-123", payment.Reference);
    }

    [Theory]
    [InlineData(PaymentAttemptStatus.Succeeded, 10000, false)]
    [InlineData(PaymentAttemptStatus.Succeeded, 9000, true)]
    [InlineData(PaymentAttemptStatus.Pending, 10000, true)]
    [InlineData(PaymentAttemptStatus.Unknown, 10000, true)]
    public async Task Split_confirm_requires_verified_provider_funding_and_exact_server_cash_remaining(
        PaymentAttemptStatus status, int allocation, bool disabled)
    {
        var cart = CartWithCoffee();
        await RegisterCheckoutServices(cart, new OrderStoreFake(), new PrinterFake());
        var now = DateTimeOffset.Now;
        var session = PaymentSession.Create("SPLIT", cart.Total, "actor", "Actor", "shift")
            .AddPendingProvider(PaymentMethod.QrTransfer, cart.Total - 10_000m, "fixture", "REF", "KEY", now);
        session = session.ApplyProviderResult(session.Lines.Single().Attempts.Single().Id,
            new(status, "REF", "TXN", Amount: cart.Total - 10_000m, Verification: PaymentVerificationLevel.ProviderApi), now);
        Services.AddSingleton<ICheckoutGateway>(new SplitGateway(session));
        var cut = Render<Checkout>();
        cut.WaitForAssertion(() => Assert.Equal("ready", cut.Find("[data-checkout-stage]").GetAttribute("data-checkout-stage")));
        cut.Find("#cash-allocation").Change(allocation.ToString());
        cut.Find("#split-tendered").Change("10000");
        Assert.Equal(disabled, ConfirmButton(cut).HasAttribute("disabled"));
        if (!disabled)
        {
            cut.Find("#cash-allocation").Change("9999");
            Assert.True(ConfirmButton(cut).HasAttribute("disabled"));
        }
    }

    private sealed class SplitGateway(PaymentSession session) : ICheckoutGateway
    {
        public Task<CheckoutOpenResult> OpenAsync(Cart cart, CancellationToken cancellationToken = default) =>
            Task.FromResult(new CheckoutOpenResult(session.OrderCode, session,
                new CheckoutCapabilities(new PaymentSettings(QrEnabled: true, SplitCashQrEnabled: true), true, false, true), true, null));
        public Task<CheckoutSessionUpdate> ApplyDepositAsync(Cart cart, string code, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CheckoutSessionUpdate> CreateQrAsync(Cart cart, string code, decimal amount, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CheckoutSessionUpdate> CreateEdcAsync(Cart cart, string code, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CheckoutSessionUpdate> CheckProviderAsync(Cart cart, string code, CancellationToken cancellationToken = default) => Task.FromResult(new CheckoutSessionUpdate(session, null));
        public Task<CheckoutPaid> CommitAsync(Cart cart, CheckoutConfirmRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<CheckoutReceiptResult> CompleteAsync(string code, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> HasUnknownPaymentAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);
        public Task<CheckoutPaid?> ReconcileUnknownPaymentAsync(CancellationToken cancellationToken = default) => Task.FromResult<CheckoutPaid?>(null);
        public Task ReleaseHoldsAsync(string? code, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task ReleaseAsync(Cart cart, string? code, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private static Cart CartWithCoffee()
    {
        var cart = new Cart();
        cart.Add(new Product("coffee", "Cà phê sữa", 35_000m, "Cà phê"));
        return cart;
    }

    private async Task RegisterCheckoutServices(Cart cart, OrderStoreFake orders, PrinterFake printer)
    {
        Services.AddSingleton(cart);
        Services.AddSingleton<IOrderStore>(orders);
        Services.AddSingleton<ISalesOrderCodeIssuer>(new OrderStoreCodeIssuer(orders));
        Services.AddSingleton<IProductStore>(new ProductStoreFake(cart.Lines.Select(line => line.Product).ToArray()));
        Services.AddSingleton<IOptionGroupStore>(new OptionGroupStoreFake());
        Services.AddSingleton<IProductOptionAssignmentStore>(new ProductOptionAssignmentStoreFake());
        Services.AddSingleton<IComboStore>(new ComboStoreFake());
        Services.AddSingleton<IReceiptPrinter>(printer);
        Services.AddSingleton<ICashDrawer>(new DisabledCashDrawer());
        Services.AddSingleton<ISettingsStore>(new SettingsStoreFake());
        var user = TestUserFactory.Create("checkout-cashier", "Thu ngân", new HashSet<PosPermission> { PosPermission.SalesCheckout });
        var auth = new AuthSession(new ApprovalUserStore([user]), new WorkSessionStoreFake(), new PasswordHasherFake());
        Assert.True((await auth.LoginAsync(user.Username, "StrongPass!1")).Success);
        Assert.True((await auth.OpenShiftAsync(WorkShift.Morning, 0)).Success);
        Services.AddSingleton(auth);
        Services.AddSingleton<IPosSession>(auth);
        Services.AddSingleton<ICheckoutGateway>(new LocalCheckoutGateway(orders, new SettingsStoreFake(), auth, Services));
    }

    private static AngleSharp.Dom.IElement ConfirmButton(IRenderedComponent<Checkout> cut) =>
        cut.FindAll("button").Single(button => button.TextContent.Contains("Xác nhận thanh toán"));
}

public sealed class OrderDetailDialogTests : BunitContext
{
    [Theory]
    [InlineData(OrderStatus.Paid, PaymentMethod.Cash, "Đã thanh toán", "Tiền mặt")]
    [InlineData(OrderStatus.Cancelled, PaymentMethod.Card, "Đã hủy", "Thẻ")]
    [InlineData(OrderStatus.Refunded, PaymentMethod.QrTransfer, "Đã hoàn tiền", "Chuyển khoản")]
    [InlineData(OrderStatus.Paid, PaymentMethod.ExternalOnline, "Đã thanh toán", "Thanh toán online")]
    public void Renders_persisted_snapshot_for_every_status_and_payment_type(
        OrderStatus status, PaymentMethod method, string statusLabel, string paymentLabel)
    {
        Services.AddSingleton<IReceiptPrinter>(new PrinterFake());
        var order = SampleOrder(status, method);

        var cut = Render<OrderDetailDialog>(parameters => parameters
            .Add(component => component.Id, "detail")
            .Add(component => component.Order, order));

        Assert.Contains(statusLabel, cut.Markup);
        Assert.Contains(paymentLabel, cut.Markup);
        Assert.Contains("Ghi chú: Ít đá", cut.Markup);
        Assert.Contains(Money.Format(order.Subtotal), cut.Markup);
        Assert.Contains(Money.Format(order.Tax), cut.Markup);
        Assert.Contains(Money.Format(order.Total), cut.Markup);
    }

    [Fact]
    public async Task Reprint_failure_stays_retryable_and_pending_print_disables_duplicate_clicks()
    {
        var printer = new PrinterFake { Failure = new IOException("offline") };
        Services.AddSingleton<IReceiptPrinter>(printer);
        var order = SampleOrder(OrderStatus.Paid, PaymentMethod.Cash);
        var cut = Render<OrderDetailDialog>(parameters => parameters
            .Add(component => component.Id, "detail")
            .Add(component => component.Order, order));

        cut.FindAll("button").Single(button => button.TextContent.Contains("In lại hóa đơn")).Click();
        Assert.Contains("offline", cut.Markup);

        printer.Failure = null;
        printer.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = cut.InvokeAsync(() => cut.FindAll("button").Single(button => button.TextContent.Contains("In lại hóa đơn")).ClickAsync(new MouseEventArgs()));
        await printer.Started.Task.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.True(cut.FindAll("button").Single(button => button.TextContent.Contains("Đang in")).HasAttribute("disabled"));
        Assert.Equal(2, printer.CallCount);

        printer.Gate.SetResult();
        await pending;
        Assert.Contains("Đã in lại hóa đơn", cut.Markup);
        Assert.Same(order, cut.Instance.Order);
    }

    private static Order SampleOrder(OrderStatus status, PaymentMethod method) => new(
        "ORD-TEST", new DateTimeOffset(2026, 9, 5, 9, 30, 0, TimeSpan.FromHours(7)),
        [new OrderItem("Cà phê sữa", 35_000m, 2, "Ít đá")],
        70_000m, 0.08m, 5_600m, 75_600m, method,
        method == PaymentMethod.Cash ? 100_000m : 0m,
        method == PaymentMethod.Cash ? 24_400m : 0m,
        status, "Khách thử", "Mang đi", CashierName: "Thu ngân A");
}

internal sealed class ProductStoreFake(params Product[] products) : IProductStore
{
    public List<Product> Products { get; } = [.. products];
    public Task<IReadOnlyList<Product>> AllAsync() => Task.FromResult<IReadOnlyList<Product>>([.. Products]);
    public Task<IReadOnlyList<Product>> SellableAsync() => Task.FromResult<IReadOnlyList<Product>>(Products.Where(product => product.IsAvailable && !product.IsArchived).ToList());
    public Task SaveAsync(Product product)
    {
        Products.RemoveAll(existing => existing.Id == product.Id);
        Products.Add(product);
        return Task.CompletedTask;
    }
    public Task ArchiveAsync(string id)
    {
        var index = Products.FindIndex(product => product.Id == id);
        Products[index] = Products[index] with { IsArchived = true, IsAvailable = false };
        return Task.CompletedTask;
    }
    public Task DeleteAsync(string id)
    {
        Products.RemoveAll(product => product.Id == id);
        return Task.CompletedTask;
    }
}

internal sealed class CategoryStoreFake(params Category[] categories) : ICategoryStore
{
    public List<Category> Categories { get; } = [.. categories];
    public Task<IReadOnlyList<Category>> AllAsync() => Task.FromResult<IReadOnlyList<Category>>([.. Category.OrderAlphabetically(Categories)]);
    public Task SaveAsync(Category category)
    {
        Categories.RemoveAll(existing => existing.Id == category.Id);
        Categories.Add(category);
        return Task.CompletedTask;
    }
    public Task ArchiveAsync(string id)
    {
        var index = Categories.FindIndex(category => category.Id == id);
        if (index >= 0) Categories[index] = Categories[index] with { IsArchived = true, IsActive = false };
        return Task.CompletedTask;
    }
    public Task DeleteAsync(string id)
    {
        Categories.RemoveAll(category => category.Id == id);
        return Task.CompletedTask;
    }
}

internal sealed class OptionGroupStoreFake(params MenuOptionGroup[] groups) : IOptionGroupStore
{
    public List<MenuOptionGroup> Groups { get; } = [.. groups];
    public Task<IReadOnlyList<MenuOptionGroup>> AllAsync() => Task.FromResult<IReadOnlyList<MenuOptionGroup>>(Groups.OrderBy(group => group.SortOrder).ToList());
    public Task SaveAsync(MenuOptionGroup group)
    {
        var saved = string.IsNullOrWhiteSpace(group.Id) ? group with { Id = Guid.NewGuid().ToString("N") } : group;
        Groups.RemoveAll(existing => existing.Id == saved.Id);
        Groups.Add(saved);
        return Task.CompletedTask;
    }
    public Task ArchiveAsync(string id)
    {
        var index = Groups.FindIndex(group => group.Id == id);
        if (index >= 0) Groups[index] = Groups[index] with { IsArchived = true, IsAvailable = false };
        return Task.CompletedTask;
    }
    public Task DeleteAsync(string id)
    {
        Groups.RemoveAll(group => group.Id == id);
        return Task.CompletedTask;
    }
}

internal sealed class PromotionStoreFake : IPromotionStore
{
    public List<PromotionRule> Rules { get; } = [];

    public Task<IReadOnlyList<PromotionRule>> ActiveAsync(DateTimeOffset now, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PromotionRule>>(Rules.Where(rule => rule.IsActive && now >= rule.StartsAt && now <= rule.EndsAt).ToList());

    public Task<IReadOnlyList<PromotionRule>> AllAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PromotionRule>>(Rules.OrderByDescending(rule => rule.IsActive).ThenByDescending(rule => rule.Priority).ThenBy(rule => rule.Label).ToList());

    public Task SaveAsync(PromotionRule rule, CancellationToken cancellationToken = default)
    {
        var index = Rules.FindIndex(item => item.Id == rule.Id);
        if (index >= 0) Rules[index] = rule;
        else Rules.Add(rule);
        return Task.CompletedTask;
    }
}

internal sealed class SettingsStoreFake : ISettingsStore
{
    public decimal Rate { get; set; } = Vat.DefaultRate;
    public FeatureToggleSettings Features { get; set; } = new();
    public Task<decimal> GetVatRateAsync() => Task.FromResult(Rate);
    public Task SetVatRateAsync(decimal rate)
    {
        Rate = rate;
        return Task.CompletedTask;
    }
    public Task<FeatureToggleSettings> GetFeatureToggleSettingsAsync() => Task.FromResult(Features);
    public Task SetFeatureToggleSettingsAsync(FeatureToggleSettings settings) { Features = settings; return Task.CompletedTask; }
}

internal sealed class ComboStoreFake(params ComboProduct[] combos) : IComboStore
{
    public List<ComboProduct> Combos { get; } = [.. combos];
    public Task<IReadOnlyList<ComboProduct>> AllAsync() => Task.FromResult<IReadOnlyList<ComboProduct>>(Combos.OrderBy(combo => combo.SortOrder).ToList());
    public Task<IReadOnlyList<ComboProduct>> SellableAsync() => Task.FromResult<IReadOnlyList<ComboProduct>>(Combos.Where(combo => combo.IsAvailable && !combo.IsArchived).OrderBy(combo => combo.SortOrder).ToList());
    public Task SaveAsync(ComboProduct combo)
    {
        var saved = string.IsNullOrWhiteSpace(combo.Id) ? combo with { Id = Guid.NewGuid().ToString("N") } : combo;
        Combos.RemoveAll(existing => existing.Id == saved.Id);
        Combos.Add(saved);
        return Task.CompletedTask;
    }
    public Task ArchiveAsync(string id)
    {
        var index = Combos.FindIndex(combo => combo.Id == id);
        if (index >= 0) Combos[index] = Combos[index] with { IsArchived = true, IsAvailable = false };
        return Task.CompletedTask;
    }
    public Task DeleteAsync(string id)
    {
        Combos.RemoveAll(combo => combo.Id == id);
        return Task.CompletedTask;
    }
}

internal sealed class ProductOptionAssignmentStoreFake(params ProductOptionAssignment[] assignments) : IProductOptionAssignmentStore
{
    public List<ProductOptionAssignment> Assignments { get; } = [.. assignments];
    public Task<IReadOnlyList<ProductOptionAssignment>> AllAsync() => Task.FromResult<IReadOnlyList<ProductOptionAssignment>>(Assignments.OrderBy(item => item.ProductId).ThenBy(item => item.SortOrder).ToList());
    public Task<IReadOnlyList<ProductOptionAssignment>> ByProductAsync(string productId) => Task.FromResult<IReadOnlyList<ProductOptionAssignment>>(Assignments.Where(item => item.ProductId == productId).OrderBy(item => item.SortOrder).ToList());
    public Task SaveForProductAsync(string productId, IReadOnlyList<ProductOptionAssignment> assignments)
    {
        Assignments.RemoveAll(item => item.ProductId == productId);
        Assignments.AddRange(assignments.Select((assignment, index) => assignment with { ProductId = productId, SortOrder = index }));
        return Task.CompletedTask;
    }
}

internal sealed class OrderStoreFake(params Order[] orders) : IOrderStore
{
    private readonly Dictionary<string, PaymentSession> _sessions = new(StringComparer.Ordinal);
    public Task SavePaymentSessionAsync(PaymentSession session)
    {
        _sessions[session.OrderCode] = session;
        return Task.CompletedTask;
    }
    public Task<PaymentSession?> FindPaymentSessionAsync(string orderCode) => Task.FromResult(_sessions.GetValueOrDefault(orderCode));
    public Task<PaymentSession?> FindOpenPaymentSessionAsync(string cashierId, string workSessionId) =>
        Task.FromResult(_sessions.Values.FirstOrDefault(session => session.CashierId == cashierId
            && session.WorkSessionId == workSessionId && session.Status != PaymentSessionStatus.Paid));
    public async Task SavePaidAsync(Order order, PaymentSession session)
    {
        await SavePaymentSessionAsync(session);
        await SaveAsync(order);
    }
    public List<Order> Saved { get; } = [.. orders];
    public Task<string> NextCodeAsync() => Task.FromResult("ORD-TEST");
    public Task SaveAsync(Order order) { Saved.Add(order); return Task.CompletedTask; }
    public Task<IReadOnlyList<Order>> ByDateAsync(DateOnly date) => Task.FromResult<IReadOnlyList<Order>>(Saved.Where(order => DateOnly.FromDateTime(order.PlacedAt.LocalDateTime) == date).ToList());
    public Task<int> CountByDateAsync(DateOnly date) => Task.FromResult(Saved.Count(order => DateOnly.FromDateTime(order.PlacedAt.LocalDateTime) == date));
}

internal sealed class WorkSessionReportStoreFake(params WorkSessionReport[] sessions) : IWorkSessionReportStore
{
    public Task<IReadOnlyList<WorkSessionReport>> ByBusinessDateAsync(DateOnly businessDate) =>
        Task.FromResult<IReadOnlyList<WorkSessionReport>>(sessions.Where(session => session.BusinessDate == businessDate).ToList());
}

internal sealed class PrinterFake : IReceiptPrinter
{
    public int CallCount { get; private set; }
    public Exception? Failure { get; set; }
    public TaskCompletionSource? Gate { get; set; }
    public TaskCompletionSource Started { get; private set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task PrintAsync(Order order)
    {
        CallCount++;
        Started.TrySetResult();
        if (Failure is not null) throw Failure;
        if (Gate is not null) await Gate.Task;
    }
}

internal sealed class UserStoreFake : IUserStore
{
    public Task<int> CountAsync() => Task.FromResult(0);
    public Task<IReadOnlyList<UserAccount>> AllAsync() => Task.FromResult<IReadOnlyList<UserAccount>>([]);
    public Task<UserAccount?> FindByUsernameAsync(string normalizedUsername) => Task.FromResult<UserAccount?>(null);
    public Task<bool> TryCreateFirstAsync(UserAccount user) => Task.FromResult(true);
    public Task SaveAsync(UserAccount user) => Task.CompletedTask;
}

internal static class TestUserFactory
{
    public static UserAccount Create(string id, string displayName, IReadOnlySet<PosPermission> permissions)
    {
        var now = DateTimeOffset.Now;
        return new UserAccount(id, id, id.ToUpperInvariant(), displayName, id == "manager" ? "manager" : "cashier",
            id == "manager" ? "Quản lý" : "Thu ngân", true, new PasswordHasherFake().Hash("StrongPass!1"),
            permissions, true, now, now);
    }
}

internal sealed class ApprovalUserStore(IEnumerable<UserAccount> users) : IUserStore
{
    private readonly List<UserAccount> _users = users.ToList();
    public Task<int> CountAsync() => Task.FromResult(_users.Count);
    public Task<IReadOnlyList<UserAccount>> AllAsync() => Task.FromResult<IReadOnlyList<UserAccount>>(_users);
    public Task<UserAccount?> FindByUsernameAsync(string normalizedUsername) =>
        Task.FromResult(_users.FirstOrDefault(user => user.NormalizedUsername == normalizedUsername));
    public Task<bool> TryCreateFirstAsync(UserAccount user) => Task.FromResult(false);
    public Task SaveAsync(UserAccount user) => Task.CompletedTask;
}

internal sealed class CustomerLookupUserStore : IUserStore
{
    private UserAccount? _user;
    public Task<int> CountAsync() => Task.FromResult(_user is null ? 0 : 1);
    public Task<IReadOnlyList<UserAccount>> AllAsync() => Task.FromResult<IReadOnlyList<UserAccount>>(_user is null ? [] : [_user]);
    public Task<UserAccount?> FindByUsernameAsync(string normalizedUsername) => Task.FromResult(_user?.NormalizedUsername == normalizedUsername ? _user : null);
    public Task<bool> TryCreateFirstAsync(UserAccount user)
    {
        if (_user is not null) return Task.FromResult(false);
        _user = user;
        return Task.FromResult(true);
    }
    public Task SaveAsync(UserAccount user)
    {
        _user = user;
        return Task.CompletedTask;
    }
}

internal sealed class WorkSessionStoreFake : IWorkSessionStore
{
    public Task SaveAsync(WorkSession session) => Task.CompletedTask;
}

internal sealed class PasswordHasherFake : IPasswordHasher
{
    public string Hash(string password) => password;
    public bool Verify(string password, string encodedHash) => password == encodedHash;
    public bool NeedsRehash(string encodedHash) => false;
}
