using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class CatalogCategoryTests
{
    [Fact]
    public async Task Sqlite_combo_store_persists_slots_and_filters_sellable_combos()
    {
        var path = Path.Combine(Path.GetTempPath(), "pos-combos-" + Guid.NewGuid().ToString("N") + ".db3");
        var store = new SqliteComboStore(path);
        await store.SaveAsync(new ComboProduct("combo", "Combo trà chiều", 80_000m, 0, true, false,
        [
            new ComboSlot("drink", "Đồ uống", 2, 0, ["tea", "coffee"], ["tea-cat", "coffee-cat"], true, true, 5_000m, true),
            new ComboSlot("cake", "Bánh", 1, 1, ["cake"], [], false)
        ]));
        await store.SaveAsync(new ComboProduct("old", "Combo cũ", 60_000m, 1, false, true,
        [
            new ComboSlot("old-slot", "Món", 1, 0, ["old"])
        ]));

        var all = await store.AllAsync();
        var sellable = await store.SellableAsync();

        Assert.Equal(2, all.Count);
        var combo = Assert.Single(sellable);
        Assert.Equal("Combo trà chiều", combo.Name);
        Assert.Equal(2, combo.Slots.Count);
        Assert.Equal(2, combo.Slots[0].RequiredQuantity);
        Assert.Equal(["tea-cat", "coffee-cat"], combo.Slots[0].EligibleCategoryIds);
        Assert.Equal(["tea", "coffee"], combo.Slots[0].EligibleProductIds);
        Assert.True(combo.Slots[0].AllowProductSurcharge);
        Assert.Equal(5_000m, combo.Slots[0].ProductSurcharge);
        Assert.True(combo.Slots[0].AllowOptionSurcharges);
        Assert.False(combo.Slots[1].AllowProductOptions);
        await store.DeleteAsync("old");
        Assert.Single(await store.AllAsync());
    }

    [Fact]
    public async Task Archiving_option_group_detaches_product_assignments_and_delete_restores_cyclic_flow()
    {
        var categoryStore = new MemoryCategoryStore();
        var optionStore = new MemoryOptionGroupStore();
        var assignments = new MemoryProductOptionAssignmentStore(
            new ProductOptionAssignment("product-1", "topping", 0, true),
            new ProductOptionAssignment("product-1", "size", 1, false));
        var admin = new CatalogAdministration(categoryStore, optionStore, assignments);

        var group = new MenuOptionGroup("topping", "Topping", OptionSelectionMode.Multiple, 0, 3, 0, true, false,
        [
            new MenuOptionValue("t1", "Trân châu", 5_000m, 0),
            new MenuOptionValue("t2", "Bánh plan", 8_000m, 1),
        ]);
        await optionStore.SaveAsync(group);

        // Archive -> the assignment is detached from the product and the group disappears from the assignable list.
        await admin.ArchiveOptionGroupAsync("topping");
        var archived = Assert.Single(await optionStore.AllAsync());
        Assert.True(archived.IsArchived);
        Assert.DoesNotContain(await assignments.AllAsync(), item => item.OptionGroupId == "topping");

        // Restore: reopens the group and its values, and must not reuse a name of an active group.
        await optionStore.SaveAsync(new MenuOptionGroup("other", "Topping", OptionSelectionMode.Single, 1, 1, 0, true, false,
            [new MenuOptionValue("x", "Xiên", 0, 0)]));
        Assert.False((await admin.RestoreOptionGroupAsync("topping")).Success);

        var restore = await admin.RestoreOptionGroupAsync("topping");
        Assert.False(restore.Success); // same name as an active group -> blocked
        await optionStore.DeleteAsync("other");
        Assert.True((await admin.RestoreOptionGroupAsync("topping")).Success);
        var restored = await optionStore.AllAsync();
        var restoredGroup = Assert.Single(restored.Where(item => item.Id == "topping"));
        Assert.False(restoredGroup.IsArchived);
        Assert.True(restoredGroup.IsAvailable);
        Assert.All(restoredGroup.Values, value => Assert.False(value.IsArchived));

        // Delete only applies to an archived group.
        Assert.False((await admin.DeleteOptionGroupAsync("topping")).Success);
        await admin.ArchiveOptionGroupAsync("topping");
        Assert.True((await admin.DeleteOptionGroupAsync("topping")).Success);
        Assert.DoesNotContain(await optionStore.AllAsync(), item => item.Id == "topping");
    }

    [Fact]
    public async Task Combo_restore_and_delete_require_archived_state_and_unique_name()
    {
        var categoryStore = new MemoryCategoryStore();
        var comboStore = new MemoryComboStore();
        var admin = new CatalogAdministration(categoryStore, combos: comboStore);
        await admin.SaveComboAsync(new ComboProduct("combo-1", "Combo trà chiều", 80_000m, 0, true, false,
        [
            new ComboSlot("drink", "Đồ uống", 1, 0, ["tea"]),
        ]));

        Assert.True((await admin.RestoreComboAsync("combo-1")).Success); // đang hoạt động: no-op Ok
        Assert.False((await admin.DeleteComboAsync("combo-1")).Success);
        await admin.ArchiveComboAsync("combo-1");

        Assert.True((await admin.RestoreComboAsync("combo-1")).Success);
        var restored = Assert.Single(await comboStore.AllAsync());
        Assert.False(restored.IsArchived);
        Assert.True(restored.IsAvailable);

        await admin.ArchiveComboAsync("combo-1");
        Assert.True((await admin.DeleteComboAsync("combo-1")).Success);
        Assert.Empty(await comboStore.AllAsync());
    }

    [Fact]
    public async Task Product_restore_and_delete_require_archived_state_and_category_delete_is_guarded()
    {
        var categoryStore = new MemoryCategoryStore(new Category("cat-1", "Đồ uống", true, false));
        var productStore = new MemoryProductStore(new Product("p-1", "Cà phê sữa", 35_000m, "Đồ uống", null, true, false, "cat-1"));
        var admin = new CatalogAdministration(categoryStore, products: productStore);

        // Deleting a category that still has products is blocked.
        Assert.False((await admin.DeleteCategoryAsync("cat-1")).Success);

        // A product can only be deleted/restored once it is archived.
        Assert.False((await admin.DeleteProductAsync("p-1")).Success);
        Assert.True((await admin.RestoreProductAsync("p-1")).Success); // still active: no-op Ok
        await productStore.ArchiveAsync("p-1");

        Assert.True((await admin.RestoreProductAsync("p-1")).Success);
        var restored = Assert.Single(await productStore.AllAsync());
        Assert.False(restored.IsArchived);
        Assert.True(restored.IsAvailable);

        await productStore.ArchiveAsync("p-1");
        Assert.True((await admin.DeleteProductAsync("p-1")).Success);
        Assert.Empty(await productStore.AllAsync());

        // Once the referencing products are gone, the archived category can be deleted.
        await categoryStore.ArchiveAsync("cat-1");
        Assert.True((await admin.DeleteCategoryAsync("cat-1")).Success);
        Assert.Empty(await categoryStore.AllAsync());
    }

    [Fact]
    public async Task Option_group_administration_saves_generic_group_values_and_rejects_invalid_rules()
    {
        var categoryStore = new MemoryCategoryStore();
        var optionStore = new MemoryOptionGroupStore();
        var admin = new CatalogAdministration(categoryStore, optionStore);

        var invalidMinimum = new MenuOptionGroup("", "Topping", OptionSelectionMode.Multiple, 2, 3, 0, true, false,
        [
            new MenuOptionValue("", "Trân châu", 5_000m, 0),
        ]);
        Assert.False((await admin.SaveOptionGroupAsync(invalidMinimum)).Success);

        var valid = new MenuOptionGroup("", "  Topping thêm  ", OptionSelectionMode.Multiple, 0, 3, 0, true, false,
        [
            new MenuOptionValue("", " Trân  châu ", 5_000m, 0),
            new MenuOptionValue("", "Ít ngọt", -2_000m, 1, false),
        ]);

        Assert.True((await admin.SaveOptionGroupAsync(valid)).Success);
        var saved = Assert.Single(await optionStore.AllAsync());
        Assert.Equal("Topping thêm", saved.Label);
        Assert.Equal(OptionSelectionMode.Multiple, saved.Mode);
        Assert.Equal(0, saved.MinSelections);
        Assert.Equal(3, saved.MaxSelections);
        Assert.Contains(saved.Values, value => value.Label == "Trân châu" && value.PriceAdjustment == 5_000m);
        Assert.Contains(saved.Values, value => value.Label == "Ít ngọt" && value.PriceAdjustment == -2_000m && !value.IsAvailable);
        Assert.True((await admin.SaveOptionGroupAsync(valid with { Id = saved.Id, Values = [.. saved.Values, saved.Values[0] with { Id = "other" }] })).Success == false);
    }

    [Theory]
    [InlineData(0, 9, 1, 1)]
    [InlineData(3, 0, 1, 1)]
    public async Task Single_select_group_normalizes_required_state_and_maximum(int inputMin, int inputMax, int expectedMin, int expectedMax)
    {
        var optionStore = new MemoryOptionGroupStore();
        var admin = new CatalogAdministration(new MemoryCategoryStore(), optionStore);
        var group = new MenuOptionGroup("", "Size", OptionSelectionMode.Single, inputMin, inputMax, 0, true, false,
            [new MenuOptionValue("", "M", 0m, 0)]);

        var result = await admin.SaveOptionGroupAsync(group);

        Assert.True(result.Success, result.Error);
        var saved = Assert.Single(await optionStore.AllAsync());
        Assert.Equal(expectedMin, saved.MinSelections);
        Assert.Equal(expectedMax, saved.MaxSelections);
    }

    [Fact]
    public async Task Category_administration_creates_renames_toggles_archives_and_sorts_by_vietnamese_name()
    {
        var store = new MemoryCategoryStore();
        var admin = new CatalogAdministration(store);

        Assert.True((await admin.SaveCategoryAsync(null, "  Trà   sữa  ", true)).Success);
        var category = Assert.Single(await store.AllAsync());
        Assert.Equal("Trà sữa", category.Name);
        Assert.True(category.IsActive);

        Assert.False((await admin.SaveCategoryAsync(null, "trà sữa", true)).Success);
        Assert.True((await admin.SaveCategoryAsync(null, "Cà phê", true)).Success);
        Assert.Equal(["Cà phê", "Trà sữa"], (await store.AllAsync()).Select(item => item.Name).ToList());

        Assert.True((await admin.SaveCategoryAsync(category.Id, "Bánh ngọt", false)).Success);
        category = (await store.AllAsync()).Single(item => item.Id == category.Id);
        Assert.Equal("Bánh ngọt", category.Name);
        Assert.False(category.IsActive);
        Assert.Equal(["Bánh ngọt", "Cà phê"], (await store.AllAsync()).Select(item => item.Name).ToList());

        await admin.ArchiveCategoryAsync(category.Id);
        Assert.Contains(await store.AllAsync(), item => item.Id == category.Id && item.IsArchived && !item.IsActive);

        var restored = await admin.RestoreCategoryAsync(category.Id);
        Assert.True(restored.Success, restored.Error);
        Assert.Contains(await store.AllAsync(), item => item.Id == category.Id && !item.IsArchived && item.IsActive);

        await admin.ArchiveCategoryAsync(category.Id);

        // Ten cua muc da luu tru van duoc giu cho: khong the tao danh muc trung ten.
        var archivedDuplicate = await admin.SaveCategoryAsync(null, "bánh ngọt", true);
        Assert.False(archivedDuplicate.Success);
        Assert.Contains("đã lưu trữ", archivedDuplicate.Error);
        Assert.Single(await store.AllAsync(), item => item.Name == "Bánh ngọt");

        var restoredAgain = await admin.RestoreCategoryAsync(category.Id);
        Assert.True(restoredAgain.Success, restoredAgain.Error);
        Assert.Contains(await store.AllAsync(), item => item.Id == category.Id && !item.IsArchived);
    }

    [Fact]
    public async Task Product_option_assignment_validation_rejects_duplicate_and_impossible_required_groups()
    {
        var categoryStore = new MemoryCategoryStore();
        var optionStore = new MemoryOptionGroupStore(
            new MenuOptionGroup("ok", "Size", OptionSelectionMode.Single, 1, 1, 0, true, false, [new MenuOptionValue("m", "M", 0, 0)]),
            new MenuOptionGroup("impossible", "Topping", OptionSelectionMode.Multiple, 2, 3, 1, true, false, [new MenuOptionValue("pearl", "Trân châu", 5_000, 0, false)]));
        var assignmentStore = new MemoryProductOptionAssignmentStore();
        var admin = new CatalogAdministration(categoryStore, optionStore, assignmentStore);

        Assert.False((await admin.SaveProductOptionAssignmentsAsync("product", [
            new ProductOptionAssignment("product", "ok", 0),
            new ProductOptionAssignment("product", "ok", 1),
        ])).Success);

        var impossible = await admin.SaveProductOptionAssignmentsAsync("product", [new ProductOptionAssignment("product", "impossible", 0, true)]);
        Assert.False(impossible.Success);

        var valid = await admin.SaveProductOptionAssignmentsAsync("product", [new ProductOptionAssignment("product", "ok", 9, true)]);
        Assert.True(valid.Success);
        var saved = Assert.Single(await assignmentStore.ByProductAsync("product"));
        Assert.Equal("ok", saved.OptionGroupId);
        Assert.Equal(0, saved.SortOrder);
        Assert.True(saved.IsRequired);

        var disablingLastValue = await admin.SaveOptionGroupAsync((await optionStore.AllAsync()).Single(group => group.Id == "ok") with
        {
            MinSelections = 0,
            Values = [new MenuOptionValue("m", "M", 0, 0, IsAvailable: false)]
        });
        Assert.False(disablingLastValue.Success);
        Assert.Contains("gán bắt buộc", disablingLastValue.Error);
    }

    [Fact]
    public async Task Duplicate_product_names_are_rejected_including_archived_ones()
    {
        var productStore = new MemoryProductStore(
            new Product("p-1", "Cà phê sữa", 35_000m, "Đồ uống", null, true, false, "cat-1"),
            new Product("p-2", "Trà đào", 40_000m, "Đồ uống", null, true, true, "cat-1"));
        var admin = new CatalogAdministration(new MemoryCategoryStore(), products: productStore);

        var duplicateActive = await admin.SaveProductAsync(new Product("", "cà   phê sữa", 30_000m, "Đồ uống", null, true, false, "cat-1"));
        Assert.False(duplicateActive.Success);
        Assert.Contains("Tên món đã tồn tại", duplicateActive.Error);

        var duplicateArchived = await admin.SaveProductAsync(new Product("", "Trà đào", 30_000m, "Đồ uống", null, true, false, "cat-1"));
        Assert.False(duplicateArchived.Success);
        Assert.Contains("đã lưu trữ", duplicateArchived.Error);

        var renamedSelf = await admin.SaveProductAsync(new Product("p-1", "Cà phê sữa", 36_000m, "Đồ uống", null, true, false, "cat-1"));
        Assert.True(renamedSelf.Success, renamedSelf.Error);

        // Legacy data may already contain an active/archived conflict; restore must fail closed.
        await productStore.SaveAsync(new Product("p-3", "Trà đào", 42_000m, "Đồ uống", null, true, false, "cat-1"));
        var restoreConflict = await admin.RestoreProductAsync("p-2");
        Assert.False(restoreConflict.Success);
        Assert.Contains("cùng tên", restoreConflict.Error);
        await productStore.DeleteAsync("p-3");

        var created = await admin.SaveProductAsync(new Product("", "Bạc xỉu", 32_000m, "Đồ uống", null, true, false, "cat-1"));
        Assert.True(created.Success, created.Error);
        Assert.Contains(await productStore.AllAsync(), item => item.Name == "Bạc xỉu");
    }

    [Fact]
    public async Task Duplicate_combo_names_are_rejected_including_archived_ones()
    {
        var comboStore = new MemoryComboStore(
            new ComboProduct("c-1", "Combo trà chiều", 99_000m, 0, true, false,
                [new ComboSlot("s-1", "Đồ uống", 1, 0, ["p-1"], [])]),
            new ComboProduct("c-2", "Combo tối", 79_000m, 1, true, true,
                [new ComboSlot("s-2", "Đồ uống", 1, 0, ["p-1"], [])]));
        var admin = new CatalogAdministration(new MemoryCategoryStore(), combos: comboStore);

        var duplicateActive = await admin.SaveComboAsync(new ComboProduct("", "combo trà chiều", 90_000m, 0, true, false,
            [new ComboSlot("s-3", "Đồ uống", 1, 0, ["p-1"], [])]));
        Assert.False(duplicateActive.Success);
        Assert.Contains("Combo đã tồn tại", duplicateActive.Error);

        var duplicateArchived = await admin.SaveComboAsync(new ComboProduct("", "combo tối", 90_000m, 2, true, false,
            [new ComboSlot("s-4", "Đồ uống", 1, 0, ["p-1"], [])]));
        Assert.False(duplicateArchived.Success);
        Assert.Contains("đã lưu trữ", duplicateArchived.Error);
    }

    [Fact]
    public async Task Duplicate_option_group_names_are_rejected_including_archived_ones()
    {
        var optionStore = new MemoryOptionGroupStore(
            new MenuOptionGroup("g-1", "Size", OptionSelectionMode.Single, 1, 1, 0, true, true, [new MenuOptionValue("m", "M", 0, 0)]),
            new MenuOptionGroup("g-2", "Topping", OptionSelectionMode.Single, 1, 1, 1, true, false, [new MenuOptionValue("pearl", "Trân châu", 5_000, 0)]));
        var admin = new CatalogAdministration(new MemoryCategoryStore(), optionStore);

        var duplicateActive = await admin.SaveOptionGroupAsync(new MenuOptionGroup("", "topping", OptionSelectionMode.Single, 1, 1, 1, true, false, [new MenuOptionValue("jelly", "Thạch", 5_000, 0)]));
        Assert.False(duplicateActive.Success);
        Assert.Contains("Nhóm tùy chọn đã tồn tại", duplicateActive.Error);

        var duplicateArchived = await admin.SaveOptionGroupAsync(new MenuOptionGroup("", "Size", OptionSelectionMode.Single, 1, 1, 0, true, false, [new MenuOptionValue("l", "L", 5_000, 0)]));
        Assert.False(duplicateArchived.Success);
        Assert.Contains("đã lưu trữ", duplicateArchived.Error);
    }

    [Fact]
    public async Task Apply_option_groups_to_many_products_adds_each_group_once_and_skips_archived_products()
    {
        var optionStore = new MemoryOptionGroupStore(
            new MenuOptionGroup("size", "Size", OptionSelectionMode.Single, 1, 1, 0, true, false, [new MenuOptionValue("m", "M", 0, 0)]),
            new MenuOptionGroup("topping", "Topping", OptionSelectionMode.Multiple, 1, 2, 1, true, false, [new MenuOptionValue("pearl", "Trân châu", 5_000, 0)]));
        var assignmentStore = new MemoryProductOptionAssignmentStore(
            new ProductOptionAssignment("p-1", "size", 0));
        var productStore = new MemoryProductStore(
            new Product("p-1", "Cà phê sữa", 35_000m, "Đồ uống", null, true, false, "cat-1"),
            new Product("p-2", "Trà sữa", 40_000m, "Đồ uống", null, true, false, "cat-1"),
            new Product("p-3", "Cà phê tắt", 30_000m, "Đồ uống", null, false, true, "cat-1"));
        var admin = new CatalogAdministration(new MemoryCategoryStore(), optionStore, assignmentStore, combos: null, products: productStore);

        var result = await admin.ApplyOptionGroupsToProductsAsync(
            ["p-1", "p-2", "p-3"],
            ["size", "topping"],
            new Dictionary<string, bool> { ["size"] = false, ["topping"] = true });
        Assert.True(result.Success);

        var p1 = await assignmentStore.ByProductAsync("p-1");
        Assert.Equal(2, p1.Count);
        Assert.Contains(p1, item => item.OptionGroupId == "size" && !item.IsRequired); // assignment cũ giữ nguyên
        Assert.Contains(p1, item => item.OptionGroupId == "topping" && item.IsRequired);
        Assert.Equal(1, p1.Single(item => item.OptionGroupId == "topping").SortOrder);

        var p2 = await assignmentStore.ByProductAsync("p-2");
        Assert.Equal(2, p2.Count);
        Assert.Contains(p2, item => item.OptionGroupId == "size" && !item.IsRequired);
        Assert.Contains(p2, item => item.OptionGroupId == "topping" && item.IsRequired);

        Assert.Empty(await assignmentStore.ByProductAsync("p-3"));

        var again = await admin.ApplyOptionGroupsToProductsAsync(["p-1"], ["size", "topping"]);
        Assert.True(again.Success);
        Assert.Equal(2, (await assignmentStore.ByProductAsync("p-1")).Count);
    }

    [Fact]
    public async Task Option_group_defaults_are_optional_and_validate_mode_and_maximum()
    {
        var store = new MemoryOptionGroupStore();
        var admin = new CatalogAdministration(new MemoryCategoryStore(), store);
        var single = new MenuOptionGroup("single", "Size", OptionSelectionMode.Single, 1, 1, 0, Values:
        [
            new MenuOptionValue("m", "M", 0, 0, IsDefault: true),
            new MenuOptionValue("l", "L", 5_000, 1, IsDefault: true)
        ]);
        var invalidSingle = await admin.SaveOptionGroupAsync(single);
        Assert.False(invalidSingle.Success);
        Assert.Contains("tối đa một", invalidSingle.Error);

        var multiple = single with { Id = "multiple", Label = "Topping", Mode = OptionSelectionMode.Multiple, MinSelections = 0, MaxSelections = 1 };
        var invalidMultiple = await admin.SaveOptionGroupAsync(multiple);
        Assert.False(invalidMultiple.Success);
        Assert.Contains("không được vượt quá", invalidMultiple.Error);

        var valid = await admin.SaveOptionGroupAsync(multiple with { Values = [multiple.Values[0], multiple.Values[1] with { IsDefault = false }] });
        Assert.True(valid.Success, valid.Error);
        Assert.True(Assert.Single((await store.AllAsync()).Single().Values, value => value.IsDefault).IsDefault);
    }

    [Fact]
    public async Task Remove_option_groups_from_products_only_removes_selected_groups_and_validates_input()
    {
        var optionStore = new MemoryOptionGroupStore(
            new MenuOptionGroup("size", "Size", OptionSelectionMode.Single, 1, 1, 0, true, false, [new MenuOptionValue("m", "M", 0, 0)]),
            new MenuOptionGroup("topping", "Topping", OptionSelectionMode.Multiple, 1, 2, 1, true, false, [new MenuOptionValue("pearl", "Trân châu", 5_000, 0)]));
        var assignmentStore = new MemoryProductOptionAssignmentStore(
            new ProductOptionAssignment("p-1", "size", 0),
            new ProductOptionAssignment("p-1", "topping", 1),
            new ProductOptionAssignment("p-2", "size", 0));
        var admin = new CatalogAdministration(new MemoryCategoryStore(), optionStore, assignmentStore);

        var result = await admin.RemoveOptionGroupsFromProductsAsync(["p-1", "p-2"], ["topping"]);
        Assert.True(result.Success);

        var p1 = await assignmentStore.ByProductAsync("p-1");
        var assignment = Assert.Single(p1);
        Assert.Equal("size", assignment.OptionGroupId);
        Assert.Equal(0, assignment.SortOrder);

        var p2 = Assert.Single(await assignmentStore.ByProductAsync("p-2"));
        Assert.Equal("size", p2.OptionGroupId);

        Assert.False((await admin.RemoveOptionGroupsFromProductsAsync([], ["topping"])).Success);
        Assert.False((await admin.RemoveOptionGroupsFromProductsAsync(["p-1"], [])).Success);
    }

    [Fact]
    public async Task Apply_option_groups_rejects_empty_selection_and_invalid_or_archived_groups()
    {
        var optionStore = new MemoryOptionGroupStore(
            new MenuOptionGroup("size", "Size", OptionSelectionMode.Single, 1, 1, 0, true, false, [new MenuOptionValue("m", "M", 0, 0)]),
            new MenuOptionGroup("gone", "Size cũ", OptionSelectionMode.Single, 1, 1, 1, false, true, [new MenuOptionValue("c", "C", 0, 0)]));
        var assignmentStore = new MemoryProductOptionAssignmentStore();
        var productStore = new MemoryProductStore(new Product("p-1", "Cà phê sữa", 35_000m, "Đồ uống", null, true, false, "cat-1"));
        var admin = new CatalogAdministration(new MemoryCategoryStore(), optionStore, assignmentStore, combos: null, products: productStore);

        Assert.False((await admin.ApplyOptionGroupsToProductsAsync(["p-1"], [])).Success);
        Assert.False((await admin.ApplyOptionGroupsToProductsAsync([], ["size"])).Success);

        var archivedGroup = await admin.ApplyOptionGroupsToProductsAsync(["p-1"], ["gone"]);
        Assert.False(archivedGroup.Success);
        Assert.Contains("không hợp lệ", archivedGroup.Error);
        Assert.Empty(await assignmentStore.ByProductAsync("p-1"));
    }

    [Fact]
    public async Task Sqlite_product_option_assignment_store_replaces_assignments_in_order()
    {
        var path = Path.Combine(Path.GetTempPath(), "pos-assignments-" + Guid.NewGuid().ToString("N") + ".db3");
        var store = new SqliteProductOptionAssignmentStore(path);
        await store.SaveForProductAsync("product", [
            new ProductOptionAssignment("product", "size", 1, true),
            new ProductOptionAssignment("product", "topping", 0),
        ]);
        await store.SaveForProductAsync("product", [new ProductOptionAssignment("product", "ice", 0)]);

        var saved = await new SqliteProductOptionAssignmentStore(path).ByProductAsync("product");

        var assignment = Assert.Single(saved);
        Assert.Equal("ice", assignment.OptionGroupId);
        Assert.Equal(0, assignment.SortOrder);
        Assert.False(assignment.IsRequired);
    }

    [Fact]
    public async Task Sqlite_option_group_store_persists_group_rules_and_signed_value_adjustments()
    {
        var path = Path.Combine(Path.GetTempPath(), "pos-options-" + Guid.NewGuid().ToString("N") + ".db3");
        var store = new SqliteOptionGroupStore(path);
        await store.SaveAsync(new MenuOptionGroup("group", "Độ đá", OptionSelectionMode.Single, 1, 1, 0, true, false,
        [
            new MenuOptionValue("normal", "Đá bình thường", 0m, 0, IsDefault: true),
            new MenuOptionValue("less", "Ít đá", -1_000m, 1),
        ]));

        var saved = Assert.Single(await new SqliteOptionGroupStore(path).AllAsync());

        Assert.Equal("Độ đá", saved.Label);
        Assert.Equal(OptionSelectionMode.Single, saved.Mode);
        Assert.Equal(1, saved.MinSelections);
        Assert.Equal(1, saved.MaxSelections);
        Assert.Contains(saved.Values, value => value.Id == "less" && value.PriceAdjustment == -1_000m);
        Assert.Contains(saved.Values, value => value.Id == "normal" && value.IsDefault);
    }

    [Fact]
    public async Task Sqlite_category_store_ignores_legacy_order_and_returns_vietnamese_alphabetical_names()
    {
        var path = Path.Combine(Path.GetTempPath(), "pos-category-order-" + Guid.NewGuid().ToString("N") + ".db3");
        var store = new SqliteCategoryStore(path);
        await store.SaveAsync(new Category("tea", "Trà"));
        await store.SaveAsync(new Category("coffee", "Cà phê"));
        await store.SaveAsync(new Category("cake", "Bánh"));

        var names = (await new SqliteCategoryStore(path).AllAsync()).Select(category => category.Name).ToList();

        Assert.Equal(["Bánh", "Cà phê", "Trà"], names);
    }

    [Fact]
    public async Task Sqlite_store_migrates_legacy_product_category_strings_to_stable_category_ids()
    {
        var path = Path.Combine(Path.GetTempPath(), "pos-category-" + Guid.NewGuid().ToString("N") + ".db3");
        var products = new SqliteProductStore(path);
        await products.SaveAsync(new Product("legacy", "Trà đào", 35_000m, " Trà  "));

        var categories = await new SqliteCategoryStore(path).AllAsync();
        var category = Assert.Single(categories, item => Category.NormalizeName(item.Name) == Category.NormalizeName("Trà"));
        var saved = (await new SqliteProductStore(path).AllAsync()).Single(product => product.Id == "legacy");

        Assert.Equal(category.Id, saved.CategoryId);
        Assert.Equal(category.Name, saved.Category);
    }

    private sealed class MemoryCategoryStore(params Category[] seed) : ICategoryStore
    {
        private readonly List<Category> _values = [.. seed];
        public Task<IReadOnlyList<Category>> AllAsync() => Task.FromResult<IReadOnlyList<Category>>([.. Category.OrderAlphabetically(_values)]);
        public Task SaveAsync(Category category)
        {
            _values.RemoveAll(item => item.Id == category.Id);
            _values.Add(category);
            return Task.CompletedTask;
        }
        public Task ArchiveAsync(string id)
        {
            var index = _values.FindIndex(item => item.Id == id);
            if (index >= 0) _values[index] = _values[index] with { IsArchived = true, IsActive = false };
            return Task.CompletedTask;
        }
        public Task DeleteAsync(string id)
        {
            _values.RemoveAll(item => item.Id == id);
            return Task.CompletedTask;
        }
    }

    private sealed class MemoryOptionGroupStore(params MenuOptionGroup[] groups) : IOptionGroupStore
    {
        private readonly List<MenuOptionGroup> _values = [.. groups];
        public Task<IReadOnlyList<MenuOptionGroup>> AllAsync() => Task.FromResult<IReadOnlyList<MenuOptionGroup>>(_values.OrderBy(item => item.SortOrder).ToList());
        public Task SaveAsync(MenuOptionGroup group)
        {
            var value = string.IsNullOrWhiteSpace(group.Id) ? group with { Id = Guid.NewGuid().ToString("N") } : group;
            _values.RemoveAll(item => item.Id == value.Id);
            _values.Add(value);
            return Task.CompletedTask;
        }
        public Task ArchiveAsync(string id)
        {
            var index = _values.FindIndex(item => item.Id == id);
            if (index >= 0) _values[index] = _values[index] with { IsArchived = true, IsAvailable = false };
            return Task.CompletedTask;
        }
        public Task DeleteAsync(string id)
        {
            _values.RemoveAll(item => item.Id == id);
            return Task.CompletedTask;
        }
    }

    private sealed class MemoryComboStore(params ComboProduct[] seed) : IComboStore
    {
        private readonly List<ComboProduct> _values = [.. seed];
        public Task<IReadOnlyList<ComboProduct>> AllAsync() => Task.FromResult<IReadOnlyList<ComboProduct>>(_values.OrderBy(item => item.SortOrder).ToList());
        public Task<IReadOnlyList<ComboProduct>> SellableAsync() => Task.FromResult<IReadOnlyList<ComboProduct>>(_values.Where(item => item.IsAvailable && !item.IsArchived).ToList());
        public Task SaveAsync(ComboProduct combo)
        {
            _values.RemoveAll(item => item.Id == combo.Id);
            _values.Add(combo);
            return Task.CompletedTask;
        }
        public Task ArchiveAsync(string id)
        {
            var index = _values.FindIndex(item => item.Id == id);
            if (index >= 0) _values[index] = _values[index] with { IsArchived = true, IsAvailable = false };
            return Task.CompletedTask;
        }
        public Task DeleteAsync(string id)
        {
            _values.RemoveAll(item => item.Id == id);
            return Task.CompletedTask;
        }
    }

    private sealed class MemoryProductStore(params Product[] seed) : IProductStore
    {
        private readonly List<Product> _values = [.. seed];
        public Task<IReadOnlyList<Product>> AllAsync() => Task.FromResult<IReadOnlyList<Product>>([.. _values]);
        public Task<IReadOnlyList<Product>> SellableAsync() => Task.FromResult<IReadOnlyList<Product>>(_values.Where(item => item.IsAvailable && !item.IsArchived).ToList());
        public Task SaveAsync(Product product)
        {
            _values.RemoveAll(item => item.Id == product.Id);
            _values.Add(product);
            return Task.CompletedTask;
        }
        public Task ArchiveAsync(string id)
        {
            var index = _values.FindIndex(item => item.Id == id);
            if (index >= 0) _values[index] = _values[index] with { IsArchived = true, IsAvailable = false };
            return Task.CompletedTask;
        }
        public Task DeleteAsync(string id)
        {
            _values.RemoveAll(item => item.Id == id);
            return Task.CompletedTask;
        }
    }

    private sealed class MemoryProductOptionAssignmentStore(params ProductOptionAssignment[] assignments) : IProductOptionAssignmentStore
    {
        private readonly List<ProductOptionAssignment> _values = [.. assignments];
        public Task<IReadOnlyList<ProductOptionAssignment>> AllAsync() => Task.FromResult<IReadOnlyList<ProductOptionAssignment>>(_values.OrderBy(item => item.ProductId).ThenBy(item => item.SortOrder).ToList());
        public Task<IReadOnlyList<ProductOptionAssignment>> ByProductAsync(string productId) => Task.FromResult<IReadOnlyList<ProductOptionAssignment>>(_values.Where(item => item.ProductId == productId).OrderBy(item => item.SortOrder).ToList());
        public Task SaveForProductAsync(string productId, IReadOnlyList<ProductOptionAssignment> assignments)
        {
            _values.RemoveAll(item => item.ProductId == productId);
            _values.AddRange(assignments.Select((assignment, index) => assignment with { ProductId = productId, SortOrder = index }));
            return Task.CompletedTask;
        }
    }
}
