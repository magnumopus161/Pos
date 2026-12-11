using System.Collections.Immutable;
using System.Globalization;
using Pos.Core;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record MenuChoiceItem(string Id, string Label);

public sealed partial record MenuProductRow(
    string Id,
    string Name,
    string CategoryId,
    string CategoryName,
    decimal Price,
    string PriceFormatted,
    bool IsAvailable,
    bool IsArchived,
    string StatusLabel,
    string OptionGroupsSummary,
    Product Product,
    string? ImageUri = null);

public sealed partial record MenuCategoryRow(
    string Id,
    string Name,
    bool IsActive,
    bool IsArchived,
    string StatusLabel,
    int ProductCount,
    Category Category);

public sealed partial record MenuOptionGroupRow(
    string Id,
    string Label,
    string Summary,
    string ValuesSummary,
    bool IsAvailable,
    bool IsArchived,
    int SortOrder,
    MenuOptionGroup Group);

public sealed partial record MenuComboRow(
    string Id,
    string Name,
    string PriceFormatted,
    string SlotsSummary,
    string StatusLabel,
    bool IsAvailable,
    bool IsArchived,
    ComboProduct Combo);

[ReactiveBindable]
public sealed partial class MenuManagementModel
{
    public const int SectionProducts = 0;
    public const int SectionCategories = 1;
    public const int SectionOptions = 2;
    public const int SectionCombos = 3;
    public const int PageSize = 12;

    private readonly IProductStore _products;
    private readonly ICategoryStore _categories;
    private readonly IOptionGroupStore _optionGroups;
    private readonly IProductOptionAssignmentStore _assignments;
    private readonly IComboStore _combos;
    private readonly CatalogAdministration _catalogAdmin;

    private IReadOnlyList<Product> _rawProducts = [];
    private IReadOnlyList<Category> _rawCategories = [];
    private IReadOnlyList<MenuOptionGroup> _rawOptionGroups = [];
    private IReadOnlyList<ProductOptionAssignment> _rawAssignments = [];
    private IReadOnlyList<ComboProduct> _rawCombos = [];

    private int _section = SectionProducts;
    private string _search = string.Empty;
    private string _categoryFilter = "all";
    private string _statusFilter = "all";
    private int _page = 1;

    public MenuManagementModel(
        IProductStore products,
        ICategoryStore categories,
        IOptionGroupStore optionGroups,
        IProductOptionAssignmentStore assignments,
        IComboStore combos,
        CatalogAdministration catalogAdmin)
    {
        _products = products ?? throw new ArgumentNullException(nameof(products));
        _categories = categories ?? throw new ArgumentNullException(nameof(categories));
        _optionGroups = optionGroups ?? throw new ArgumentNullException(nameof(optionGroups));
        _assignments = assignments ?? throw new ArgumentNullException(nameof(assignments));
        _combos = combos ?? throw new ArgumentNullException(nameof(combos));
        _catalogAdmin = catalogAdmin ?? throw new ArgumentNullException(nameof(catalogAdmin));
    }

    public IState<int> ActiveSection => State.Value(this, () => SectionProducts);
    public IState<bool> ShowProductsSection => State.Value(this, () => true);
    public IState<bool> ShowCategoriesSection => State.Value(this, () => false);
    public IState<bool> ShowOptionsSection => State.Value(this, () => false);
    public IState<bool> ShowCombosSection => State.Value(this, () => false);

    public IState<string> SearchQuery => State.Value(this, () => string.Empty);
    public IState<string> CategoryFilter => State.Value(this, () => "all");
    public IState<string> StatusFilter => State.Value(this, () => "all");

    public IState<bool> IsLoading => State.Value(this, () => true);
    public IState<bool> HasProducts => State.Value(this, () => false);
    public IState<bool> HasCategories => State.Value(this, () => false);
    public IState<bool> HasOptionGroups => State.Value(this, () => false);
    public IState<bool> HasCombos => State.Value(this, () => false);
    public IState<int> FilteredProductCount => State.Value(this, () => 0);
    public IState<int> CurrentPage => State.Value(this, () => 1);
    public IState<int> TotalPages => State.Value(this, () => 1);
    public IState<bool> CanGoPrevious => State.Value(this, () => false);
    public IState<bool> CanGoNext => State.Value(this, () => false);

    public IState<string> ErrorMessage => State.Value(this, () => string.Empty);
    public IState<string> StatusMessage => State.Value(this, () => string.Empty);

    [Value]
    public IState<IImmutableList<MenuChoiceItem>> CategoryFilterChoices => State.Value(this, () => (IImmutableList<MenuChoiceItem>)ImmutableList.Create(new MenuChoiceItem("all", "Tất cả danh mục")));

    [Value]
    public IState<IImmutableList<MenuChoiceItem>> ActiveCategoryChoices => State.Value(this, () => (IImmutableList<MenuChoiceItem>)ImmutableList<MenuChoiceItem>.Empty);

    [Value]
    public IState<IImmutableList<MenuProductRow>> PagedProducts => State.Value(this, () => (IImmutableList<MenuProductRow>)ImmutableList<MenuProductRow>.Empty);

    [Value]
    public IState<IImmutableList<MenuCategoryRow>> Categories => State.Value(this, () => (IImmutableList<MenuCategoryRow>)ImmutableList<MenuCategoryRow>.Empty);

    [Value]
    public IState<IImmutableList<MenuOptionGroupRow>> OptionGroups => State.Value(this, () => (IImmutableList<MenuOptionGroupRow>)ImmutableList<MenuOptionGroupRow>.Empty);

    [Value]
    public IState<IImmutableList<MenuComboRow>> Combos => State.Value(this, () => (IImmutableList<MenuComboRow>)ImmutableList<MenuComboRow>.Empty);

    public ValueTask InitializeAsync(CancellationToken ct = default) => ReloadAsync(ct);

    public async ValueTask ReloadAsync(CancellationToken ct = default)
    {
        await IsLoading.SetAsync(true, ct);
        await ErrorMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            _rawProducts = await _products.AllAsync();
            _rawCategories = await _categories.AllAsync();
            _rawOptionGroups = await _optionGroups.AllAsync();
            _rawAssignments = await _assignments.AllAsync();
            _rawCombos = await _combos.AllAsync();

            if (_categoryFilter != "all" && !_rawCategories.Any(c => !c.IsArchived && c.Id == _categoryFilter))
            {
                _categoryFilter = "all";
                await CategoryFilter.UpdateAsync(_ => "all", ct);
            }

            await PublishProjectionAsync(ct);
        }
        catch (Exception ex)
        {
            await ErrorMessage.UpdateAsync(_ => ex.Message, ct);
        }
        finally
        {
            await IsLoading.SetAsync(false, ct);
        }
    }

    public async ValueTask SetSectionAsync(int section, CancellationToken ct = default)
    {
        _section = section is SectionCategories or SectionOptions or SectionCombos ? section : SectionProducts;
        await ActiveSection.SetAsync(_section, ct);
        await ShowProductsSection.SetAsync(_section == SectionProducts, ct);
        await ShowCategoriesSection.SetAsync(_section == SectionCategories, ct);
        await ShowOptionsSection.SetAsync(_section == SectionOptions, ct);
        await ShowCombosSection.SetAsync(_section == SectionCombos, ct);
    }

    public async ValueTask SetSearchQueryAsync(string query, CancellationToken ct = default)
    {
        _search = query;
        _page = 1;
        await SearchQuery.UpdateAsync(_ => _search, ct);
        await PublishProjectionAsync(ct);
    }

    public async ValueTask SetCategoryFilterAsync(string categoryId, CancellationToken ct = default)
    {
        _categoryFilter = string.IsNullOrWhiteSpace(categoryId) ? "all" : categoryId;
        _page = 1;
        await CategoryFilter.UpdateAsync(_ => _categoryFilter, ct);
        await PublishProjectionAsync(ct);
    }

    public async ValueTask SetStatusFilterAsync(string status, CancellationToken ct = default)
    {
        _statusFilter = string.IsNullOrWhiteSpace(status) ? "all" : status;
        _page = 1;
        await StatusFilter.UpdateAsync(_ => _statusFilter, ct);
        await PublishProjectionAsync(ct);
    }

    public async ValueTask ClearFiltersAsync(CancellationToken ct = default)
    {
        _search = string.Empty;
        _categoryFilter = "all";
        _statusFilter = "all";
        _page = 1;
        await SearchQuery.UpdateAsync(_ => string.Empty, ct);
        await CategoryFilter.UpdateAsync(_ => "all", ct);
        await StatusFilter.UpdateAsync(_ => "all", ct);
        await PublishProjectionAsync(ct);
    }

    public async ValueTask PreviousPageAsync(CancellationToken ct = default)
    {
        _page = Math.Max(1, _page - 1);
        await PublishProjectionAsync(ct);
    }

    public async ValueTask NextPageAsync(CancellationToken ct = default)
    {
        _page++;
        await PublishProjectionAsync(ct);
    }

    public IReadOnlyList<MenuOptionGroup> GetAvailableOptionGroups()
        => _rawOptionGroups.Where(g => !g.IsArchived).OrderBy(g => g.SortOrder).ThenBy(g => g.Label).ToList();

    public IReadOnlyList<ProductOptionAssignment> GetAssignmentsForProduct(string productId)
        => _rawAssignments.Where(a => a.ProductId == productId).OrderBy(a => a.SortOrder).ToList();

    public IReadOnlyList<Product> GetActiveProducts()
        => _rawProducts.Where(p => !p.IsArchived).OrderBy(p => p.Name, Category.DisplayNameComparer).ToList();

    public IReadOnlyList<Category> GetActiveCategories()
        => _rawCategories.Where(c => !c.IsArchived && c.IsActive).OrderBy(c => c.Name, Category.DisplayNameComparer).ToList();

    public async ValueTask<CatalogResult> SaveProductAsync(
        string editingProductId,
        string name,
        string priceText,
        string categoryId,
        bool isAvailable,
        IReadOnlyList<ProductOptionAssignment> assignments,
        CancellationToken ct = default)
    {
        var category = _rawCategories.FirstOrDefault(c => !c.IsArchived && c.Id == categoryId);
        if (string.IsNullOrWhiteSpace(name))
            return CatalogResult.Fail("Nhập tên món.");
        if (!decimal.TryParse(priceText, NumberStyles.Number, CultureInfo.InvariantCulture, out var price) || price < 0m)
            return CatalogResult.Fail("Nhập giá bán hợp lệ, không nhỏ hơn 0.");
        if (category is null)
            return CatalogResult.Fail("Chọn một danh mục đang dùng.");

        var normalized = Category.NormalizeName(name);
        var duplicate = _rawProducts.FirstOrDefault(p => p.Id != editingProductId && Category.NormalizeName(p.Name) == normalized);
        if (duplicate is not null)
        {
            return CatalogResult.Fail(duplicate.IsArchived
                ? "Tên món đã tồn tại ở mục đã lưu trữ. Hãy khôi phục hoặc xóa món đó trước."
                : "Tên món đã tồn tại.");
        }

        var existing = string.IsNullOrWhiteSpace(editingProductId)
            ? null
            : _rawProducts.FirstOrDefault(p => p.Id == editingProductId);
        var productId = string.IsNullOrWhiteSpace(editingProductId) ? Guid.NewGuid().ToString("N") : editingProductId;

        var normalizedAssignments = assignments
            .Select((a, idx) => a with { ProductId = productId, SortOrder = idx })
            .ToList();
        var assignResult = await _catalogAdmin.SaveProductOptionAssignmentsAsync(productId, normalizedAssignments);
        if (!assignResult.Success)
            return assignResult;

        var product = new Product(
            productId,
            name.Trim(),
            price,
            category.Name,
            existing?.Image,
            isAvailable,
            existing?.IsArchived ?? false,
            category.Id);

        var saveResult = await _catalogAdmin.SaveProductAsync(product);
        if (!saveResult.Success)
            return saveResult;

        await ReloadAsync(ct);
        await StatusMessage.UpdateAsync(_ => existing is null ? $"Đã thêm món {product.Name}." : $"Đã cập nhật món {product.Name}.", ct);
        return CatalogResult.Ok;
    }

    public async ValueTask SetProductAvailableAsync(string productId, bool available, CancellationToken ct = default)
    {
        var product = _rawProducts.FirstOrDefault(p => p.Id == productId);
        if (product is null || product.IsArchived || product.IsAvailable == available) return;
        await RunActionAsync(async () =>
        {
            await _products.SaveAsync(product with { IsAvailable = available });
            return available ? $"Đã mở bán {product.Name}." : $"Đã tạm ngừng {product.Name}.";
        }, ct);
    }

    public ValueTask ArchiveProductAsync(string productId, CancellationToken ct = default)
        => RunActionAsync(async () =>
        {
            await _products.ArchiveAsync(productId);
            return "Đã lưu trữ món.";
        }, ct);

    public ValueTask RestoreProductAsync(string productId, CancellationToken ct = default)
        => RunCatalogResultActionAsync(() => _catalogAdmin.RestoreProductAsync(productId), "Đã khôi phục món.", ct);

    public ValueTask DeleteProductAsync(string productId, CancellationToken ct = default)
        => RunCatalogResultActionAsync(() => _catalogAdmin.DeleteProductAsync(productId), "Đã xóa món.", ct);

    public async ValueTask<CatalogResult> SaveCategoryAsync(string editingCategoryId, string name, bool isActive, CancellationToken ct = default)
    {
        var id = string.IsNullOrWhiteSpace(editingCategoryId) ? null : editingCategoryId;
        var result = await _catalogAdmin.SaveCategoryAsync(id, name, isActive);
        if (!result.Success) return result;
        await ReloadAsync(ct);
        await StatusMessage.UpdateAsync(_ => id is null ? "Đã thêm danh mục." : "Đã cập nhật danh mục.", ct);
        return CatalogResult.Ok;
    }

    public ValueTask ArchiveCategoryAsync(string categoryId, CancellationToken ct = default)
        => RunActionAsync(async () =>
        {
            await _catalogAdmin.ArchiveCategoryAsync(categoryId);
            return "Đã lưu trữ danh mục.";
        }, ct);

    public ValueTask RestoreCategoryAsync(string categoryId, CancellationToken ct = default)
        => RunCatalogResultActionAsync(() => _catalogAdmin.RestoreCategoryAsync(categoryId), "Đã khôi phục danh mục.", ct);

    public ValueTask DeleteCategoryAsync(string categoryId, CancellationToken ct = default)
        => RunCatalogResultActionAsync(() => _catalogAdmin.DeleteCategoryAsync(categoryId), "Đã xóa danh mục.", ct);

    public async ValueTask<CatalogResult> SaveOptionGroupAsync(MenuOptionGroup group, CancellationToken ct = default)
    {
        var result = await _catalogAdmin.SaveOptionGroupAsync(group);
        if (!result.Success) return result;
        await ReloadAsync(ct);
        await StatusMessage.UpdateAsync(_ => "Đã lưu nhóm tùy chọn.", ct);
        return CatalogResult.Ok;
    }

    public ValueTask ArchiveOptionGroupAsync(string groupId, CancellationToken ct = default)
        => RunActionAsync(async () =>
        {
            await _catalogAdmin.ArchiveOptionGroupAsync(groupId);
            return "Đã lưu trữ nhóm tùy chọn.";
        }, ct);

    public ValueTask RestoreOptionGroupAsync(string groupId, CancellationToken ct = default)
        => RunCatalogResultActionAsync(() => _catalogAdmin.RestoreOptionGroupAsync(groupId), "Đã khôi phục nhóm tùy chọn.", ct);

    public ValueTask DeleteOptionGroupAsync(string groupId, CancellationToken ct = default)
        => RunCatalogResultActionAsync(() => _catalogAdmin.DeleteOptionGroupAsync(groupId), "Đã xóa nhóm tùy chọn.", ct);

    public async ValueTask<CatalogResult> SaveComboAsync(ComboProduct combo, CancellationToken ct = default)
    {
        var result = await _catalogAdmin.SaveComboAsync(combo);
        if (!result.Success) return result;
        await ReloadAsync(ct);
        await StatusMessage.UpdateAsync(_ => "Đã lưu combo.", ct);
        return CatalogResult.Ok;
    }

    public async ValueTask ToggleComboAvailableAsync(string comboId, bool available, CancellationToken ct = default)
    {
        var combo = _rawCombos.FirstOrDefault(c => c.Id == comboId);
        if (combo is null || combo.IsArchived || combo.IsAvailable == available) return;
        await RunCatalogResultActionAsync(() => _catalogAdmin.SaveComboAsync(combo with { IsAvailable = available }), "Đã cập nhật trạng thái combo.", ct);
    }

    public ValueTask ArchiveComboAsync(string comboId, CancellationToken ct = default)
        => RunActionAsync(async () =>
        {
            await _catalogAdmin.ArchiveComboAsync(comboId);
            return "Đã lưu trữ combo.";
        }, ct);

    public ValueTask RestoreComboAsync(string comboId, CancellationToken ct = default)
        => RunCatalogResultActionAsync(() => _catalogAdmin.RestoreComboAsync(comboId), "Đã khôi phục combo.", ct);

    public ValueTask DeleteComboAsync(string comboId, CancellationToken ct = default)
        => RunCatalogResultActionAsync(() => _catalogAdmin.DeleteComboAsync(comboId), "Đã xóa combo.", ct);

    public async ValueTask<CatalogResult> ApplyBulkOptionsAsync(
        IReadOnlyCollection<string> productIds,
        IReadOnlyCollection<string> optionGroupIds,
        IReadOnlyDictionary<string, bool> requiredByGroup,
        bool remove,
        CancellationToken ct = default)
    {
        var result = remove
            ? await _catalogAdmin.RemoveOptionGroupsFromProductsAsync(productIds, optionGroupIds)
            : await _catalogAdmin.ApplyOptionGroupsToProductsAsync(productIds, optionGroupIds, requiredByGroup);
        if (!result.Success) return result;
        await ReloadAsync(ct);
        await StatusMessage.UpdateAsync(_ => remove
            ? $"Đã gỡ tùy chọn khỏi {productIds.Count} món."
            : $"Đã áp tùy chọn cho {productIds.Count} món.", ct);
        return CatalogResult.Ok;
    }

    private async ValueTask RunCatalogResultActionAsync(Func<Task<CatalogResult>> action, string successMessage, CancellationToken ct)
    {
        await ErrorMessage.UpdateAsync(_ => string.Empty, ct);
        await StatusMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var res = await action();
            if (!res.Success)
            {
                await ErrorMessage.UpdateAsync(_ => res.Error ?? "Thao tác thất bại.", ct);
                return;
            }
            await ReloadAsync(ct);
            await StatusMessage.UpdateAsync(_ => successMessage, ct);
        }
        catch (Exception ex)
        {
            await ErrorMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    private async ValueTask RunActionAsync(Func<Task<string>> action, CancellationToken ct)
    {
        await ErrorMessage.UpdateAsync(_ => string.Empty, ct);
        await StatusMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var msg = await action();
            await ReloadAsync(ct);
            await StatusMessage.UpdateAsync(_ => msg, ct);
        }
        catch (Exception ex)
        {
            await ErrorMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    private async ValueTask PublishProjectionAsync(CancellationToken ct)
    {
        var activeCategories = _rawCategories
            .Where(c => !c.IsArchived)
            .OrderBy(c => c.Name, Category.DisplayNameComparer)
            .ToList();

        var filterChoices = new[] { new MenuChoiceItem("all", "Tất cả danh mục") }
            .Concat(activeCategories.Select(c => new MenuChoiceItem(c.Id, c.Name)))
            .ToImmutableList();
        await CategoryFilterChoices.UpdateAsync(_ => filterChoices, ct);

        var editorCategoryChoices = activeCategories
            .Where(c => c.IsActive)
            .Select(c => new MenuChoiceItem(c.Id, c.Name))
            .ToImmutableList();
        await ActiveCategoryChoices.UpdateAsync(_ => editorCategoryChoices, ct);

        var filteredProducts = _rawProducts
            .Where(MatchesProduct)
            .OrderBy(p => p.IsArchived)
            .ThenBy(p => p.Name, Category.DisplayNameComparer)
            .ToList();

        var totalPages = Math.Max(1, (int)Math.Ceiling(filteredProducts.Count / (double)PageSize));
        _page = Math.Clamp(_page, 1, totalPages);

        var pagedProducts = filteredProducts
            .Skip((_page - 1) * PageSize)
            .Take(PageSize)
            .Select(p =>
            {
                var catName = _rawCategories.FirstOrDefault(c => c.Id == p.CategoryId)?.Name ?? p.Category;
                var catId = p.CategoryId ?? _rawCategories.FirstOrDefault(c => Category.NormalizeName(c.Name) == Category.NormalizeName(p.Category))?.Id ?? string.Empty;
                var assigned = _rawAssignments
                    .Where(a => a.ProductId == p.Id)
                    .OrderBy(a => a.SortOrder)
                    .Select(a => _rawOptionGroups.FirstOrDefault(g => g.Id == a.OptionGroupId)?.Label)
                    .Where(l => !string.IsNullOrWhiteSpace(l))
                    .ToList();
                var summary = assigned.Count == 0 ? "Không có tùy chọn" : string.Join(", ", assigned!);
                var status = p.IsArchived ? "Đã lưu trữ" : p.IsAvailable ? "Đang bán" : "Ngừng bán";
                return new MenuProductRow(p.Id, p.Name, catId, catName, p.Price, Money.Format(p.Price), p.IsAvailable, p.IsArchived, status, summary, p, ProductImageHelper.ResolveUri(p.Image));
            })
            .ToImmutableList();

        var categories = _rawCategories
            .OrderBy(c => c.IsArchived)
            .ThenBy(c => c.Name, Category.DisplayNameComparer)
            .Select(c => new MenuCategoryRow(
                c.Id,
                c.Name,
                c.IsActive,
                c.IsArchived,
                c.IsArchived ? "Đã lưu trữ" : c.IsActive ? "Đang dùng" : "Tạm ẩn",
                _rawProducts.Count(p => p.CategoryId == c.Id),
                c))
            .ToImmutableList();

        var optionGroups = _rawOptionGroups
            .OrderBy(g => g.IsArchived)
            .ThenBy(g => g.SortOrder)
            .ThenBy(g => g.Label)
            .Select(g =>
            {
                var rule = g.Mode == OptionSelectionMode.Single
                    ? "Chọn một"
                    : $"Chọn nhiều · tối thiểu {Math.Max(1, g.MinSelections)}, tối đa {g.MaxSelections}";
                var status = g.IsArchived ? "Đã lưu trữ" : g.IsAvailable ? "Đang dùng" : "Tạm tắt";
                var vals = string.Join(" · ", g.Values.Where(v => !v.IsArchived).OrderBy(v => v.SortOrder).Select(v =>
                    v.PriceAdjustment == 0m ? v.Label : $"{v.Label} (+{Money.Format(v.PriceAdjustment)})"));
                return new MenuOptionGroupRow(g.Id, g.Label, $"{rule} · {status}", vals, g.IsAvailable, g.IsArchived, g.SortOrder, g);
            })
            .ToImmutableList();

        var combos = _rawCombos
            .OrderBy(c => c.IsArchived)
            .ThenBy(c => c.SortOrder)
            .ThenBy(c => c.Name)
            .Select(c => new MenuComboRow(
                c.Id,
                c.Name,
                Money.Format(c.Price),
                $"{c.Slots.Count} slot: " + string.Join(" · ", c.Slots.OrderBy(s => s.SortOrder).Select(s => $"{s.Label} (×{s.RequiredQuantity})")),
                c.IsArchived ? "Đã lưu trữ" : c.IsAvailable ? "Đang bán" : "Ngừng bán",
                c.IsAvailable,
                c.IsArchived,
                c))
            .ToImmutableList();

        await HasProducts.SetAsync(filteredProducts.Count > 0, ct);
        await HasCategories.SetAsync(categories.Count > 0, ct);
        await HasOptionGroups.SetAsync(optionGroups.Count > 0, ct);
        await HasCombos.SetAsync(combos.Count > 0, ct);
        await FilteredProductCount.SetAsync(filteredProducts.Count, ct);
        await CurrentPage.SetAsync(_page, ct);
        await TotalPages.SetAsync(totalPages, ct);
        await CanGoPrevious.SetAsync(_page > 1, ct);
        await CanGoNext.SetAsync(_page < totalPages, ct);

        await PagedProducts.UpdateAsync(_ => pagedProducts, ct);
        await Categories.UpdateAsync(_ => categories, ct);
        await OptionGroups.UpdateAsync(_ => optionGroups, ct);
        await Combos.UpdateAsync(_ => combos, ct);
    }

    private bool MatchesProduct(Product product)
    {
        var q = _search.Trim();
        var catName = _rawCategories.FirstOrDefault(c => c.Id == product.CategoryId)?.Name ?? product.Category;
        var matchesSearch = q.Length == 0
            || product.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
            || catName.Contains(q, StringComparison.OrdinalIgnoreCase);
        var matchesCat = _categoryFilter == "all" || product.CategoryId == _categoryFilter;
        var matchesStatus = _statusFilter switch
        {
            "available" => product.IsAvailable && !product.IsArchived,
            "unavailable" => !product.IsAvailable && !product.IsArchived,
            "archived" => product.IsArchived,
            _ => true
        };
        return matchesSearch && matchesCat && matchesStatus;
    }
}
