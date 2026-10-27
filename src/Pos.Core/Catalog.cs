using System.Globalization;

namespace Pos.Core;

public sealed record Category(
    string Id,
    string Name,
    bool IsActive = true,
    bool IsArchived = false)
{
    public static IComparer<string> DisplayNameComparer { get; } =
        StringComparer.Create(CultureInfo.GetCultureInfo("vi-VN"), ignoreCase: true);

    public string NormalizedName => NormalizeName(Name);

    public static string NormalizeName(string value) =>
        string.Join(' ', (value ?? string.Empty).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    public static IOrderedEnumerable<Category> OrderAlphabetically(IEnumerable<Category> categories) =>
        categories.OrderBy(category => category.Name.Trim(), DisplayNameComparer)
            .ThenBy(category => category.Id, StringComparer.Ordinal);
}

public enum OptionSelectionMode
{
    Single,
    Multiple,
}

public sealed record MenuOptionValue(
    string Id,
    string Label,
    decimal PriceAdjustment,
    int SortOrder,
    bool IsAvailable = true,
    bool IsArchived = false,
    bool IsDefault = false)
{
    public string NormalizedLabel => Category.NormalizeName(Label);
}

public sealed record MenuOptionGroup(
    string Id,
    string Label,
    OptionSelectionMode Mode,
    int MinSelections,
    int MaxSelections,
    int SortOrder,
    bool IsAvailable = true,
    bool IsArchived = false,
    IReadOnlyList<MenuOptionValue>? Values = null)
{
    public IReadOnlyList<MenuOptionValue> Values { get; init; } = Values ?? [];
    public string NormalizedLabel => Category.NormalizeName(Label);
}

public sealed record ProductOptionAssignment(
    string ProductId,
    string OptionGroupId,
    int SortOrder,
    bool IsRequired = false);

public sealed record ComboSlot(
    string Id,
    string Label,
    int RequiredQuantity,
    int SortOrder,
    IReadOnlyList<string>? EligibleProductIds = null,
    IReadOnlyList<string>? EligibleCategoryIds = null,
    bool AllowProductOptions = true,
    bool AllowProductSurcharge = false,
    decimal ProductSurcharge = 0m,
    bool AllowOptionSurcharges = false)
{
    public IReadOnlyList<string> EligibleProductIds { get; init; } = EligibleProductIds ?? [];
    public IReadOnlyList<string> EligibleCategoryIds { get; init; } = EligibleCategoryIds ?? [];
}

public sealed record ComboProduct(
    string Id,
    string Name,
    decimal Price,
    int SortOrder,
    bool IsAvailable = true,
    bool IsArchived = false,
    IReadOnlyList<ComboSlot>? Slots = null)
{
    public IReadOnlyList<ComboSlot> Slots { get; init; } = Slots ?? [];
    public string NormalizedName => Category.NormalizeName(Name);
}

public sealed record Product
{
    public Product(string name, decimal price, string category, string? image = null)
        : this(Guid.NewGuid().ToString("N"), name, price, category, image, true, false) { }

    [System.Text.Json.Serialization.JsonConstructor]
    public Product(
        string id,
        string name,
        decimal price,
        string category,
        string? image = null,
        bool isAvailable = true,
        bool isArchived = false,
        string? categoryId = null)
    {
        Id = id;
        Name = name;
        Price = price;
        Category = category;
        CategoryId = categoryId;
        Image = image;
        IsAvailable = isAvailable;
        IsArchived = isArchived;
    }

    public string Id { get; init; }
    public string Name { get; init; }
    public decimal Price { get; init; }
    public string Category { get; init; }
    public string? CategoryId { get; init; }
    public string? Image { get; init; }
    public bool IsAvailable { get; init; }
    public bool IsArchived { get; init; }
}

public sealed record CatalogResult(bool Success, string? Error = null)
{
    public static CatalogResult Ok { get; } = new(true);
    public static CatalogResult Fail(string error) => new(false, error);
}

public interface ICategoryStore
{
    Task<IReadOnlyList<Category>> AllAsync();
    Task SaveAsync(Category category);
    Task ArchiveAsync(string id);
    Task DeleteAsync(string id);
}

public interface IOptionGroupStore
{
    Task<IReadOnlyList<MenuOptionGroup>> AllAsync();
    Task SaveAsync(MenuOptionGroup group);
    Task ArchiveAsync(string id);
    Task DeleteAsync(string id);
}

public interface IProductOptionAssignmentStore
{
    Task<IReadOnlyList<ProductOptionAssignment>> AllAsync();
    Task<IReadOnlyList<ProductOptionAssignment>> ByProductAsync(string productId);
    Task SaveForProductAsync(string productId, IReadOnlyList<ProductOptionAssignment> assignments);
}

public interface IComboStore
{
    Task<IReadOnlyList<ComboProduct>> AllAsync();
    Task<IReadOnlyList<ComboProduct>> SellableAsync();
    Task SaveAsync(ComboProduct combo);
    Task ArchiveAsync(string id);
    Task DeleteAsync(string id);
}

public sealed class CatalogAdministration(
    ICategoryStore categories,
    IOptionGroupStore? optionGroups = null,
    IProductOptionAssignmentStore? productOptionAssignments = null,
    IComboStore? combos = null,
    IProductStore? products = null)
{
    public async Task<CatalogResult> SaveCategoryAsync(string? id, string name, bool isActive)
    {
        name = string.Join(' ', (name ?? string.Empty).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (string.IsNullOrWhiteSpace(name)) return CatalogResult.Fail("Nhập tên danh mục.");

        var all = await categories.AllAsync();
        var duplicate = all.FirstOrDefault(category => category.Id != id
            && Category.NormalizeName(category.Name) == Category.NormalizeName(name));
        if (duplicate is not null)
            return CatalogResult.Fail(duplicate.IsArchived
                ? "Tên danh mục đã tồn tại ở mục đã lưu trữ. Hãy khôi phục hoặc xóa mục đó trước."
                : "Danh mục đã tồn tại.");

        var existing = id is null ? null : all.FirstOrDefault(category => category.Id == id);
        await categories.SaveAsync(new Category(
            id ?? Guid.NewGuid().ToString("N"),
            name,
            isActive,
            existing?.IsArchived ?? false));
        return CatalogResult.Ok;
    }

    public Task ArchiveCategoryAsync(string id) => categories.ArchiveAsync(id);

    public async Task<CatalogResult> DeleteCategoryAsync(string id)
    {
        var all = await categories.AllAsync();
        var category = all.FirstOrDefault(item => item.Id == id);
        if (category is null) return CatalogResult.Fail("Không tìm thấy danh mục.");
        if (!category.IsArchived) return CatalogResult.Fail("Chỉ xóa được danh mục đã lưu trữ.");
        if (products is not null)
        {
            var catalogProducts = await products.AllAsync();
            if (catalogProducts.Any(item => item.CategoryId == id))
                return CatalogResult.Fail($"Không thể xóa vì danh mục '{category.Name}' còn chứa món.");
        }

        await categories.DeleteAsync(id);
        return CatalogResult.Ok;
    }

    public async Task<CatalogResult> RestoreCategoryAsync(string id)
    {
        var all = await categories.AllAsync();
        var category = all.FirstOrDefault(item => item.Id == id);
        if (category is null) return CatalogResult.Fail("Không tìm thấy danh mục để khôi phục.");
        if (!category.IsArchived) return CatalogResult.Ok;

        var duplicate = all.FirstOrDefault(item => !item.IsArchived
            && item.Id != id
            && Category.NormalizeName(item.Name) == Category.NormalizeName(category.Name));
        if (duplicate is not null) return CatalogResult.Fail("Không thể khôi phục vì đã có danh mục cùng tên.");

        await categories.SaveAsync(category with { IsArchived = false, IsActive = true });
        return CatalogResult.Ok;
    }

    public async Task<CatalogResult> SaveOptionGroupAsync(MenuOptionGroup group)
    {
        if (optionGroups is null) throw new InvalidOperationException("Option group store is not configured.");
        var normalizedLabel = CleanLabel(group.Label);
        if (string.IsNullOrWhiteSpace(normalizedLabel)) return CatalogResult.Fail("Nhập tên nhóm tùy chọn.");
        if (group.Mode == OptionSelectionMode.Single)
        {
            group = group with { MinSelections = 1, MaxSelections = 1 };
        }
        else
        {
            if (group.MinSelections < 0) return CatalogResult.Fail("Số lựa chọn tối thiểu không hợp lệ.");
            if (group.MaxSelections < 0) return CatalogResult.Fail("Số lựa chọn tối đa không hợp lệ.");
            if (group.MinSelections > group.MaxSelections) return CatalogResult.Fail("Tối thiểu không được lớn hơn tối đa.");
        }

        var existingGroups = await optionGroups.AllAsync();
        var duplicateGroup = existingGroups.FirstOrDefault(existing => existing.Id != group.Id && Category.NormalizeName(existing.Label) == Category.NormalizeName(normalizedLabel));
        if (duplicateGroup is not null)
            return CatalogResult.Fail(duplicateGroup.IsArchived
                ? "Tên nhóm tùy chọn đã tồn tại ở mục đã lưu trữ. Hãy khôi phục hoặc xóa mục đó trước."
                : "Nhóm tùy chọn đã tồn tại.");

        var cleanedValues = new List<MenuOptionValue>();
        foreach (var value in group.Values.Where(value => !value.IsArchived).OrderBy(value => value.SortOrder))
        {
            var label = CleanLabel(value.Label);
            if (string.IsNullOrWhiteSpace(label)) return CatalogResult.Fail("Nhập tên giá trị tùy chọn.");
            if (cleanedValues.Any(existing => Category.NormalizeName(existing.Label) == Category.NormalizeName(label)))
                return CatalogResult.Fail("Giá trị tùy chọn bị trùng.");
            cleanedValues.Add(value with { Id = string.IsNullOrWhiteSpace(value.Id) ? Guid.NewGuid().ToString("N") : value.Id, Label = label });
        }

        var activeValueCount = cleanedValues.Count(value => value.IsAvailable && !value.IsArchived);
        var defaultValueCount = cleanedValues.Count(value => value.IsAvailable && !value.IsArchived && value.IsDefault);
        if (group.Mode == OptionSelectionMode.Single && defaultValueCount > 1)
            return CatalogResult.Fail("Nhóm chọn một chỉ được có tối đa một giá trị mặc định.");
        if (defaultValueCount > group.MaxSelections)
            return CatalogResult.Fail("Số giá trị mặc định không được vượt quá số lựa chọn tối đa.");
        if (group.IsAvailable && !group.IsArchived && productOptionAssignments is not null && !string.IsNullOrWhiteSpace(group.Id))
        {
            var assignments = await productOptionAssignments.AllAsync();
            if (assignments.Any(assignment => assignment.OptionGroupId == group.Id && assignment.IsRequired) && activeValueCount < Math.Max(1, group.MinSelections))
                return CatalogResult.Fail("Nhóm đang được gán bắt buộc và cần ít nhất một giá trị đang dùng.");
        }
        if (group.IsAvailable && !group.IsArchived && group.MinSelections > activeValueCount)
            return CatalogResult.Fail("Không đủ giá trị đang dùng cho số lựa chọn tối thiểu.");

        await optionGroups.SaveAsync(group with
        {
            Id = string.IsNullOrWhiteSpace(group.Id) ? Guid.NewGuid().ToString("N") : group.Id,
            Label = normalizedLabel,
            Values = cleanedValues,
        });
        return CatalogResult.Ok;
    }

    public async Task<CatalogResult> ReorderOptionGroupsAsync(IReadOnlyList<string> orderedIds)
    {
        if (optionGroups is null) throw new InvalidOperationException("Option group store is not configured.");
        var all = await optionGroups.AllAsync();
        for (var index = 0; index < orderedIds.Count; index++)
        {
            var group = all.FirstOrDefault(item => item.Id == orderedIds[index]);
            if (group is null || group.IsArchived) return CatalogResult.Fail("Nhóm tùy chọn không hợp lệ.");
            await optionGroups.SaveAsync(group with { SortOrder = index });
        }
        return CatalogResult.Ok;
    }

    public async Task ArchiveOptionGroupAsync(string id)
    {
        if (optionGroups is null) throw new InvalidOperationException("Option group store is not configured.");
        await optionGroups.ArchiveAsync(id);
        await DetachOptionGroupAssignmentsAsync(id);
    }

    public async Task<CatalogResult> RestoreOptionGroupAsync(string id)
    {
        if (optionGroups is null) throw new InvalidOperationException("Option group store is not configured.");
        var all = await optionGroups.AllAsync();
        var group = all.FirstOrDefault(item => item.Id == id);
        if (group is null) return CatalogResult.Fail("Không tìm thấy nhóm tùy chọn để khôi phục.");
        if (!group.IsArchived) return CatalogResult.Ok;

        var duplicate = all.FirstOrDefault(item => !item.IsArchived
            && item.Id != id
            && Category.NormalizeName(item.Label) == Category.NormalizeName(group.Label));
        if (duplicate is not null) return CatalogResult.Fail("Không thể khôi phục vì đã có nhóm tùy chọn cùng tên.");

        await optionGroups.SaveAsync(group with
        {
            IsArchived = false,
            IsAvailable = true,
            Values = [.. group.Values.Select(value => value with { IsArchived = false, IsAvailable = true })],
        });
        return CatalogResult.Ok;
    }

    public async Task<CatalogResult> DeleteOptionGroupAsync(string id)
    {
        if (optionGroups is null) throw new InvalidOperationException("Option group store is not configured.");
        var all = await optionGroups.AllAsync();
        var group = all.FirstOrDefault(item => item.Id == id);
        if (group is null) return CatalogResult.Fail("Không tìm thấy nhóm tùy chọn.");
        if (!group.IsArchived) return CatalogResult.Fail("Chỉ xóa được nhóm tùy chọn đã lưu trữ.");

        await DetachOptionGroupAssignmentsAsync(id);
        await optionGroups.DeleteAsync(id);
        return CatalogResult.Ok;
    }

    private async Task DetachOptionGroupAssignmentsAsync(string id)
    {
        if (productOptionAssignments is null) return;
        var assignments = await productOptionAssignments.AllAsync();
        foreach (var productId in assignments.Where(item => item.OptionGroupId == id)
                     .Select(item => item.ProductId).Distinct(StringComparer.Ordinal))
        {
            var remaining = assignments
                .Where(item => item.ProductId == productId && item.OptionGroupId != id)
                .OrderBy(item => item.SortOrder)
                .ToList();
            for (var index = 0; index < remaining.Count; index++)
                remaining[index] = remaining[index] with { SortOrder = index };
            await productOptionAssignments.SaveForProductAsync(productId, remaining);
        }
    }

    public async Task<CatalogResult> SaveComboAsync(ComboProduct combo)
    {
        if (combos is null) throw new InvalidOperationException("Combo store is not configured.");
        var name = CleanLabel(combo.Name);
        if (string.IsNullOrWhiteSpace(name)) return CatalogResult.Fail("Nhập tên combo.");
        if (combo.Price < 0) return CatalogResult.Fail("Giá combo không được âm.");
        var slots = new List<ComboSlot>();
        foreach (var slot in combo.Slots.Where(slot => !string.IsNullOrWhiteSpace(slot.Label)).OrderBy(slot => slot.SortOrder))
        {
            if (slot.RequiredQuantity <= 0) return CatalogResult.Fail("Số lượng bắt buộc của slot phải lớn hơn 0.");
            if (slot.ProductSurcharge < 0) return CatalogResult.Fail($"Phụ thu món của slot '{slot.Label}' không được âm.");
            if (slot.EligibleProductIds.Count == 0 && slot.EligibleCategoryIds.Count == 0)
                return CatalogResult.Fail($"Slot '{slot.Label}' phải có món hoặc danh mục hợp lệ.");
            slots.Add(slot with
            {
                Id = string.IsNullOrWhiteSpace(slot.Id) ? Guid.NewGuid().ToString("N") : slot.Id,
                Label = CleanLabel(slot.Label),
                SortOrder = slots.Count,
                EligibleProductIds = slot.EligibleProductIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToList(),
                EligibleCategoryIds = slot.EligibleCategoryIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToList(),
            });
        }
        if (slots.Count == 0) return CatalogResult.Fail("Combo cần ít nhất một slot.");

        var all = await combos.AllAsync();
        var duplicateCombo = all.FirstOrDefault(existing => existing.Id != combo.Id && existing.NormalizedName == Category.NormalizeName(name));
        if (duplicateCombo is not null)
            return CatalogResult.Fail(duplicateCombo.IsArchived
                ? "Tên combo đã tồn tại ở mục đã lưu trữ. Hãy khôi phục hoặc xóa mục đó trước."
                : "Combo đã tồn tại.");

        await combos.SaveAsync(combo with
        {
            Id = string.IsNullOrWhiteSpace(combo.Id) ? Guid.NewGuid().ToString("N") : combo.Id,
            Name = name,
            Slots = slots,
        });
        return CatalogResult.Ok;
    }

    public Task ArchiveComboAsync(string id)
    {
        if (combos is null) throw new InvalidOperationException("Combo store is not configured.");
        return combos.ArchiveAsync(id);
    }

    public async Task<CatalogResult> RestoreComboAsync(string id)
    {
        if (combos is null) throw new InvalidOperationException("Combo store is not configured.");
        var all = await combos.AllAsync();
        var combo = all.FirstOrDefault(item => item.Id == id);
        if (combo is null) return CatalogResult.Fail("Không tìm thấy combo để khôi phục.");
        if (!combo.IsArchived) return CatalogResult.Ok;

        var duplicate = all.FirstOrDefault(item => !item.IsArchived
            && item.Id != id
            && item.NormalizedName == combo.NormalizedName);
        if (duplicate is not null) return CatalogResult.Fail("Không thể khôi phục vì đã có combo cùng tên.");

        await combos.SaveAsync(combo with { IsArchived = false, IsAvailable = true });
        return CatalogResult.Ok;
    }

    public async Task<CatalogResult> DeleteComboAsync(string id)
    {
        if (combos is null) throw new InvalidOperationException("Combo store is not configured.");
        var all = await combos.AllAsync();
        var combo = all.FirstOrDefault(item => item.Id == id);
        if (combo is null) return CatalogResult.Fail("Không tìm thấy combo.");
        if (!combo.IsArchived) return CatalogResult.Fail("Chỉ xóa được combo đã lưu trữ.");

        await combos.DeleteAsync(id);
        return CatalogResult.Ok;
    }

    public async Task<CatalogResult> RestoreProductAsync(string id)
    {
        if (products is null) throw new InvalidOperationException("Product store is not configured.");
        var all = await products.AllAsync();
        var product = all.FirstOrDefault(item => item.Id == id);
        if (product is null) return CatalogResult.Fail("Không tìm thấy món để khôi phục.");
        if (!product.IsArchived) return CatalogResult.Ok;

        var duplicate = all.FirstOrDefault(item => !item.IsArchived
            && item.Id != id
            && Category.NormalizeName(item.Name) == Category.NormalizeName(product.Name));
        if (duplicate is not null) return CatalogResult.Fail("Không thể khôi phục vì đã có món cùng tên.");

        await products.SaveAsync(product with { IsArchived = false, IsAvailable = true });
        return CatalogResult.Ok;
    }

    public async Task<CatalogResult> DeleteProductAsync(string id)
    {
        if (products is null) throw new InvalidOperationException("Product store is not configured.");
        var all = await products.AllAsync();
        var product = all.FirstOrDefault(item => item.Id == id);
        if (product is null) return CatalogResult.Fail("Không tìm thấy món.");
        if (!product.IsArchived) return CatalogResult.Fail("Chỉ xóa được món đã lưu trữ.");

        await products.DeleteAsync(id);
        return CatalogResult.Ok;
    }

    public async Task<CatalogResult> SaveProductAsync(Product product)
    {
        if (products is null) throw new InvalidOperationException("Product store is not configured.");
        var name = CleanLabel(product.Name);
        if (string.IsNullOrWhiteSpace(name)) return CatalogResult.Fail("Nhập tên món.");
        if (product.Price < 0) return CatalogResult.Fail("Giá bán không được âm.");
        if (string.IsNullOrWhiteSpace(product.Category)) return CatalogResult.Fail("Chọn danh mục cho món.");

        var all = await products.AllAsync();
        var normalized = Category.NormalizeName(name);
        var duplicate = all.FirstOrDefault(existing => existing.Id != product.Id
            && Category.NormalizeName(existing.Name) == normalized);
        if (duplicate is not null)
            return CatalogResult.Fail(duplicate.IsArchived
                ? "Tên món đã tồn tại ở mục đã lưu trữ. Hãy khôi phục hoặc xóa món đó trước."
                : "Tên món đã tồn tại.");

        await products.SaveAsync(product with
        {
            Id = string.IsNullOrWhiteSpace(product.Id) ? Guid.NewGuid().ToString("N") : product.Id,
            Name = name,
        });
        return CatalogResult.Ok;
    }

    public async Task<CatalogResult> SaveProductOptionAssignmentsAsync(string productId, IReadOnlyList<ProductOptionAssignment> assignments)
    {
        if (optionGroups is null) throw new InvalidOperationException("Option group store is not configured.");
        if (productOptionAssignments is null) throw new InvalidOperationException("Product option assignment store is not configured.");
        if (string.IsNullOrWhiteSpace(productId)) return CatalogResult.Fail("Món không hợp lệ.");
        if (assignments.GroupBy(assignment => assignment.OptionGroupId).Any(group => group.Count() > 1))
            return CatalogResult.Fail("Nhóm tùy chọn đã được gán cho món này.");

        var groups = await optionGroups.AllAsync();
        var normalized = new List<ProductOptionAssignment>();
        foreach (var assignment in assignments.OrderBy(assignment => assignment.SortOrder))
        {
            var group = groups.FirstOrDefault(item => item.Id == assignment.OptionGroupId && !item.IsArchived && item.IsAvailable);
            if (group is null) return CatalogResult.Fail("Nhóm tùy chọn không hợp lệ hoặc đã ngừng dùng.");

            var activeValueCount = group.Values.Count(value => !value.IsArchived && value.IsAvailable);
            var requiredMinimum = assignment.IsRequired ? Math.Max(1, group.MinSelections) : 0;
            if (group.MaxSelections < requiredMinimum || activeValueCount < requiredMinimum)
                return CatalogResult.Fail($"Nhóm '{group.Label}' không đủ giá trị đang dùng cho yêu cầu bắt buộc.");

            normalized.Add(assignment with { ProductId = productId, SortOrder = normalized.Count });
        }

        await productOptionAssignments.SaveForProductAsync(productId, normalized);
        return CatalogResult.Ok;
    }

    public async Task<CatalogResult> ApplyOptionGroupsToProductsAsync(
        IReadOnlyCollection<string> productIds,
        IReadOnlyCollection<string> optionGroupIds,
        IReadOnlyDictionary<string, bool>? requiredByOptionGroup = null)
    {
        if (optionGroups is null) throw new InvalidOperationException("Option group store is not configured.");
        if (productOptionAssignments is null) throw new InvalidOperationException("Product option assignment store is not configured.");
        if (products is null) throw new InvalidOperationException("Product store is not configured.");

        var productIdList = productIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToList();
        if (productIdList.Count == 0) return CatalogResult.Fail("Chọn ít nhất một món để áp dụng.");

        var groupIdList = optionGroupIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToList();
        if (groupIdList.Count == 0) return CatalogResult.Fail("Chọn ít nhất một nhóm tùy chọn.");

        var allGroups = await optionGroups.AllAsync();
        var validGroups = allGroups
            .Where(group => groupIdList.Contains(group.Id) && group.IsAvailable && !group.IsArchived)
            .OrderBy(group => group.SortOrder)
            .ThenBy(group => group.Label)
            .ToList();
        if (validGroups.Count == 0) return CatalogResult.Fail("Nhóm tùy chọn không hợp lệ hoặc đã ngừng dùng.");

        var allProducts = await products.AllAsync();
        var productIdsToApply = productIdList
            .Where(id => allProducts.Any(item => item.Id == id && !item.IsArchived))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (productIdsToApply.Count == 0) return CatalogResult.Fail("Không tìm thấy món hợp lệ để áp dụng.");

        foreach (var productId in productIdsToApply)
        {
            var existing = await productOptionAssignments.ByProductAsync(productId);
            var previous = existing.OrderBy(assignment => assignment.SortOrder).Select(assignment => assignment.OptionGroupId).ToHashSet(StringComparer.Ordinal);
            var nextOrder = existing.Count == 0 ? 0 : existing.Max(assignment => assignment.SortOrder) + 1;
            var merged = new List<ProductOptionAssignment>(existing.OrderBy(assignment => assignment.SortOrder));
            foreach (var group in validGroups)
            {
                if (previous.Contains(group.Id)) continue;
                var isRequired = requiredByOptionGroup?.GetValueOrDefault(group.Id) ?? false;
                merged.Add(new ProductOptionAssignment(productId, group.Id, nextOrder++, IsRequired: isRequired));
            }

            var normalized = new List<ProductOptionAssignment>();
            foreach (var assignment in merged.OrderBy(assignment => assignment.SortOrder))
                normalized.Add(assignment with { ProductId = productId, SortOrder = normalized.Count });
            await productOptionAssignments.SaveForProductAsync(productId, normalized);
        }
        return CatalogResult.Ok;
    }

    public async Task<CatalogResult> RemoveOptionGroupsFromProductsAsync(
        IReadOnlyCollection<string> productIds,
        IReadOnlyCollection<string> optionGroupIds)
    {
        if (productOptionAssignments is null) throw new InvalidOperationException("Product option assignment store is not configured.");

        var productIdList = productIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToList();
        if (productIdList.Count == 0) return CatalogResult.Fail("Chọn ít nhất một món.");

        var groupIdList = optionGroupIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToList();
        if (groupIdList.Count == 0) return CatalogResult.Fail("Chọn ít nhất một nhóm tùy chọn.");

        foreach (var productId in productIdList)
        {
            var existing = await productOptionAssignments.ByProductAsync(productId);
            var remaining = existing
                .Where(assignment => !groupIdList.Contains(assignment.OptionGroupId))
                .OrderBy(assignment => assignment.SortOrder)
                .ToList();
            if (remaining.Count != existing.Count)
            {
                var normalized = new List<ProductOptionAssignment>();
                foreach (var assignment in remaining)
                    normalized.Add(assignment with { ProductId = productId, SortOrder = normalized.Count });
                await productOptionAssignments.SaveForProductAsync(productId, normalized);
            }
        }
        return CatalogResult.Ok;
    }

    private static string CleanLabel(string? label) =>
        string.Join(' ', (label ?? string.Empty).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries));
}

public interface IProductStore
{
    Task<IReadOnlyList<Product>> AllAsync();
    Task<IReadOnlyList<Product>> SellableAsync();
    Task SaveAsync(Product product);
    Task ArchiveAsync(string id);
    Task DeleteAsync(string id);
}

public sealed record LocalStoreIdentity(
    string OrganizationId = "",
    string OrganizationName = "",
    string StoreId = "",
    string StoreCode = "",
    string StoreName = "",
    string DeviceId = "",
    string DeviceName = "",
    string LicenseId = "")
{
    public LocalStoreIdentity Validate()
    {
        static string Clean(string value) => string.Join(' ', (value ?? string.Empty).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        var normalized = this with
        {
            OrganizationId = OrganizationId.Trim(),
            OrganizationName = Clean(OrganizationName),
            StoreId = StoreId.Trim(),
            StoreCode = StoreCode.Trim(),
            StoreName = Clean(StoreName),
            DeviceId = DeviceId.Trim(),
            DeviceName = Clean(DeviceName),
            LicenseId = LicenseId.Trim(),
        };
        if (normalized.StoreCode.Length > 32) throw new InvalidOperationException("Mã chi nhánh tối đa 32 ký tự.");
        if (normalized.OrganizationName.Length > 120) throw new InvalidOperationException("Tên tổ chức tối đa 120 ký tự.");
        if (normalized.StoreName.Length > 120) throw new InvalidOperationException("Tên chi nhánh tối đa 120 ký tự.");
        if (normalized.DeviceName.Length > 80) throw new InvalidOperationException("Tên thiết bị tối đa 80 ký tự.");
        return normalized;
    }
}

public sealed record SelfOrderLanSettings(
    bool Enabled = false,
    int Port = 8787,
    string PublicUrl = "",
    bool WaiterEnabled = false)
{
    public SelfOrderLanSettings Validate()
    {
        var normalized = this with { PublicUrl = (PublicUrl ?? string.Empty).Trim().TrimEnd('/') };
        if (normalized.Port is < 1024 or > 65535) throw new InvalidOperationException("Port QR tự gọi món phải từ 1024 đến 65535.");
        if (!string.IsNullOrWhiteSpace(normalized.PublicUrl))
        {
            if (!Uri.TryCreate(normalized.PublicUrl, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                throw new InvalidOperationException("URL QR tự gọi món phải là địa chỉ HTTP/HTTPS hợp lệ.");
        }
        return normalized;
    }
}

public interface ISettingsStore
{
    Task<decimal> GetVatRateAsync();
    Task SetVatRateAsync(decimal rate);
    /// <summary>Whole VAT policy (rate + pricing mode + revision). Stores without mode support are legacy exclusive.</summary>
    async Task<VatPolicy> GetVatPolicyAsync() => VatPolicy.Legacy(await GetVatRateAsync());
    /// <summary>Atomically saves rate + mode and returns the new policy with a strictly increasing revision.</summary>
    async Task<VatPolicy> SetVatPolicyAsync(decimal rate, VatPricingMode mode)
    {
        if (mode != VatPricingMode.TaxExclusive)
            throw new NotSupportedException("Kho cài đặt này chưa hỗ trợ giá đã gồm VAT.");
        await SetVatRateAsync(rate);
        return VatPolicy.Legacy(rate);
    }
    Task<PaymentSettings> GetPaymentSettingsAsync() => Task.FromResult(new PaymentSettings());
    Task SetPaymentSettingsAsync(PaymentSettings settings) => Task.CompletedTask;
    Task<ReceiptInvoiceSettings> GetReceiptInvoiceSettingsAsync() => Task.FromResult(ReceiptInvoiceSettings.Default);
    Task SetReceiptInvoiceSettingsAsync(ReceiptInvoiceSettings settings) => Task.CompletedTask;
    Task<LabelPrinterSettings> GetLabelPrinterSettingsAsync() => Task.FromResult(new LabelPrinterSettings());
    Task SetLabelPrinterSettingsAsync(LabelPrinterSettings settings) => Task.CompletedTask;
    Task<LoyaltyPolicy> GetLoyaltyPolicyAsync() => Task.FromResult(new LoyaltyPolicy());
    Task SetLoyaltyPolicyAsync(LoyaltyPolicy policy) => Task.CompletedTask;
    Task<FeatureToggleSettings> GetFeatureToggleSettingsAsync() => Task.FromResult(new FeatureToggleSettings());
    Task SetFeatureToggleSettingsAsync(FeatureToggleSettings settings) => Task.CompletedTask;
    Task<SelfOrderLanSettings> GetSelfOrderLanSettingsAsync() => Task.FromResult(new SelfOrderLanSettings());
    Task SetSelfOrderLanSettingsAsync(SelfOrderLanSettings settings) => Task.CompletedTask;
    Task<CloudSyncSettings> GetCloudSyncSettingsAsync() => Task.FromResult(new CloudSyncSettings());
    Task SetCloudSyncSettingsAsync(CloudSyncSettings settings) => Task.CompletedTask;
    Task<LocalStoreIdentity> GetLocalStoreIdentityAsync() => Task.FromResult(new LocalStoreIdentity());
    Task SetLocalStoreIdentityAsync(LocalStoreIdentity identity) => Task.CompletedTask;
    Task<IReadOnlyList<WorkShiftTemplate>> GetWorkShiftTemplatesAsync() => Task.FromResult(WorkShiftTemplate.Defaults);
    Task SetWorkShiftTemplatesAsync(IReadOnlyList<WorkShiftTemplate> templates) => Task.CompletedTask;
}
