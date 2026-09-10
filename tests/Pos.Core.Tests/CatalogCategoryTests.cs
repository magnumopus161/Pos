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
        Assert.True((await admin.SaveCategoryAsync(null, "Bánh ngọt", true)).Success);
        var conflict = await admin.RestoreCategoryAsync(category.Id);
        Assert.False(conflict.Success);
        Assert.Contains("cùng tên", conflict.Error);
        Assert.Contains(await store.AllAsync(), item => item.Id == category.Id && item.IsArchived);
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
            new MenuOptionValue("normal", "Đá bình thường", 0m, 0),
            new MenuOptionValue("less", "Ít đá", -1_000m, 1),
        ]));

        var saved = Assert.Single(await new SqliteOptionGroupStore(path).AllAsync());

        Assert.Equal("Độ đá", saved.Label);
        Assert.Equal(OptionSelectionMode.Single, saved.Mode);
        Assert.Equal(1, saved.MinSelections);
        Assert.Equal(1, saved.MaxSelections);
        Assert.Contains(saved.Values, value => value.Id == "less" && value.PriceAdjustment == -1_000m);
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

    private sealed class MemoryCategoryStore : ICategoryStore
    {
        private readonly List<Category> _values = [];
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
