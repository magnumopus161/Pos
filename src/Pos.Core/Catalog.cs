namespace Pos.Core;

public sealed record Category(
    string Id,
    string Name,
    int SortOrder,
    bool IsActive = true,
    bool IsArchived = false)
{
    public string NormalizedName => NormalizeName(Name);

    public static string NormalizeName(string value) =>
        string.Join(' ', (value ?? string.Empty).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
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
    bool IsArchived = false)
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

public sealed record Product
{
    public Product(string name, decimal price, string category, string? image = null)
        : this(Guid.NewGuid().ToString("N"), name, price, category, image, true, false) { }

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
}

public interface IOptionGroupStore
{
    Task<IReadOnlyList<MenuOptionGroup>> AllAsync();
    Task SaveAsync(MenuOptionGroup group);
    Task ArchiveAsync(string id);
}

public interface IProductOptionAssignmentStore
{
    Task<IReadOnlyList<ProductOptionAssignment>> AllAsync();
    Task<IReadOnlyList<ProductOptionAssignment>> ByProductAsync(string productId);
    Task SaveForProductAsync(string productId, IReadOnlyList<ProductOptionAssignment> assignments);
}

public sealed class CatalogAdministration(
    ICategoryStore categories,
    IOptionGroupStore? optionGroups = null,
    IProductOptionAssignmentStore? productOptionAssignments = null)
{
    public async Task<CatalogResult> SaveCategoryAsync(string? id, string name, int sortOrder, bool isActive)
    {
        name = string.Join(' ', (name ?? string.Empty).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (string.IsNullOrWhiteSpace(name)) return CatalogResult.Fail("Nhập tên danh mục.");

        var all = await categories.AllAsync();
        var duplicate = all.FirstOrDefault(category => !category.IsArchived
            && category.Id != id
            && Category.NormalizeName(category.Name) == Category.NormalizeName(name));
        if (duplicate is not null) return CatalogResult.Fail("Danh mục đã tồn tại.");

        var existing = id is null ? null : all.FirstOrDefault(category => category.Id == id);
        await categories.SaveAsync(new Category(
            id ?? Guid.NewGuid().ToString("N"),
            name,
            sortOrder,
            isActive,
            existing?.IsArchived ?? false));
        return CatalogResult.Ok;
    }

    public async Task<CatalogResult> ReorderAsync(IReadOnlyList<string> orderedIds)
    {
        var all = await categories.AllAsync();
        for (var index = 0; index < orderedIds.Count; index++)
        {
            var category = all.FirstOrDefault(item => item.Id == orderedIds[index]);
            if (category is null || category.IsArchived) return CatalogResult.Fail("Danh mục không hợp lệ.");
            await categories.SaveAsync(category with { SortOrder = index });
        }
        return CatalogResult.Ok;
    }

    public Task ArchiveCategoryAsync(string id) => categories.ArchiveAsync(id);

    public async Task<CatalogResult> SaveOptionGroupAsync(MenuOptionGroup group)
    {
        if (optionGroups is null) throw new InvalidOperationException("Option group store is not configured.");
        var normalizedLabel = CleanLabel(group.Label);
        if (string.IsNullOrWhiteSpace(normalizedLabel)) return CatalogResult.Fail("Nhập tên nhóm tùy chọn.");
        if (group.MinSelections < 0) return CatalogResult.Fail("Số lựa chọn tối thiểu không hợp lệ.");
        if (group.MaxSelections < 0) return CatalogResult.Fail("Số lựa chọn tối đa không hợp lệ.");
        if (group.MinSelections > group.MaxSelections) return CatalogResult.Fail("Tối thiểu không được lớn hơn tối đa.");
        if (group.Mode == OptionSelectionMode.Single && group.MaxSelections > 1) return CatalogResult.Fail("Nhóm chọn một chỉ được chọn tối đa 1 giá trị.");

        var existingGroups = await optionGroups.AllAsync();
        if (existingGroups.Any(existing => !existing.IsArchived && existing.Id != group.Id && Category.NormalizeName(existing.Label) == Category.NormalizeName(normalizedLabel)))
            return CatalogResult.Fail("Nhóm tùy chọn đã tồn tại.");

        var cleanedValues = new List<MenuOptionValue>();
        foreach (var value in group.Values.Where(value => !value.IsArchived).OrderBy(value => value.SortOrder))
        {
            var label = CleanLabel(value.Label);
            if (string.IsNullOrWhiteSpace(label)) return CatalogResult.Fail("Nhập tên giá trị tùy chọn.");
            if (cleanedValues.Any(existing => Category.NormalizeName(existing.Label) == Category.NormalizeName(label)))
                return CatalogResult.Fail("Giá trị tùy chọn bị trùng.");
            cleanedValues.Add(value with { Id = string.IsNullOrWhiteSpace(value.Id) ? Guid.NewGuid().ToString("N") : value.Id, Label = label });
        }

        if (group.IsAvailable && !group.IsArchived && group.MinSelections > cleanedValues.Count(value => value.IsAvailable && !value.IsArchived))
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

    public Task ArchiveOptionGroupAsync(string id)
    {
        if (optionGroups is null) throw new InvalidOperationException("Option group store is not configured.");
        return optionGroups.ArchiveAsync(id);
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
            var requiredMinimum = assignment.IsRequired ? Math.Max(1, group.MinSelections) : group.MinSelections;
            if (group.MaxSelections < requiredMinimum || activeValueCount < requiredMinimum)
                return CatalogResult.Fail($"Nhóm '{group.Label}' không đủ giá trị đang dùng cho yêu cầu bắt buộc.");

            normalized.Add(assignment with { ProductId = productId, SortOrder = normalized.Count });
        }

        await productOptionAssignments.SaveForProductAsync(productId, normalized);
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
}

public interface ISettingsStore
{
    Task<decimal> GetVatRateAsync();
    Task SetVatRateAsync(decimal rate);
}
