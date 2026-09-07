namespace Pos.Core;

public sealed record FeatureToggleSettings(
    bool InventoryEnabled = false,
    bool RecipeEnabled = false,
    bool PurchasingEnabled = false,
    bool StockAlertsEnabled = false,
    bool HardBlockOutOfStock = false,
    bool AllowNegativeStock = false)
{
    public FeatureToggleSettings Validate() => this;
}

public enum IngredientStatus { Active, Inactive }
public enum InventoryMovementType { Receive, Issue, Adjust, Count, Sale, Reversal }
public enum RecipeTargetType { Product, OptionValue }
public enum ProductStockState { NotTracked, Available, LowStock, OutOfStock }

public sealed record Ingredient(
    string Id,
    string Name,
    string Unit,
    string Group,
    decimal MinimumStock,
    IngredientStatus Status = IngredientStatus.Active,
    DateTimeOffset CreatedAt = default,
    DateTimeOffset UpdatedAt = default);

public sealed record Supplier(
    string Id,
    string Name,
    string Phone = "",
    string Email = "",
    string Address = "",
    string Note = "",
    bool IsActive = true,
    DateTimeOffset CreatedAt = default,
    DateTimeOffset UpdatedAt = default);

public sealed record InventoryMovement(
    string Id,
    string IngredientId,
    InventoryMovementType Type,
    decimal QuantityDelta,
    decimal UnitCost,
    string Reason,
    string? ReferenceId,
    string? SupplierId,
    string ActorId,
    string? WorkSessionId,
    string IdempotencyKey,
    DateTimeOffset CreatedAt);

public sealed record RecipeItem(
    string Id,
    RecipeTargetType TargetType,
    string TargetId,
    string IngredientId,
    decimal Quantity);

public sealed record IngredientStock(Ingredient Ingredient, decimal OnHand, decimal AverageCost, bool IsLowStock);
public sealed record ProductAvailability(string ProductId, ProductStockState State, string Message);
public sealed record GrossMarginSummary(decimal Revenue, decimal CostOfGoods, decimal GrossProfit, bool IsReliable = true, string ReliabilityMessage = "")
{
    public decimal MarginPercent => Revenue == 0m ? 0m : decimal.Round(GrossProfit / Revenue * 100m, 2);
}

public interface IInventoryStore
{
    Task<IReadOnlyList<Ingredient>> IngredientsAsync(bool includeInactive = false, CancellationToken cancellationToken = default);
    Task SaveIngredientAsync(Ingredient ingredient, CancellationToken cancellationToken = default);
    Task ArchiveIngredientAsync(string id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Supplier>> SuppliersAsync(bool includeInactive = false, CancellationToken cancellationToken = default);
    Task SaveSupplierAsync(Supplier supplier, CancellationToken cancellationToken = default);
    Task ArchiveSupplierAsync(string id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RecipeItem>> RecipesAsync(RecipeTargetType? targetType = null, string? targetId = null, CancellationToken cancellationToken = default);
    Task SaveRecipeAsync(RecipeItem item, CancellationToken cancellationToken = default);
    Task DeleteRecipeAsync(string id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<InventoryMovement>> MovementsAsync(string? ingredientId = null, int limit = 100, CancellationToken cancellationToken = default);
    Task<InventoryMovement> AddMovementAsync(InventoryMovement movement, bool allowNegativeStock = false, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<IngredientStock>> StockAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ProductAvailability>> AvailabilityAsync(IReadOnlyList<Product> products, CancellationToken cancellationToken = default);
    Task RecordSaleAsync(Order order, FeatureToggleSettings settings, CancellationToken cancellationToken = default);
    Task ReverseSaleAsync(string orderCode, string reason, string actorId, string? workSessionId = null, CancellationToken cancellationToken = default);
    Task<GrossMarginSummary> GrossMarginAsync(IReadOnlyList<Order> orders, CancellationToken cancellationToken = default);
}

public sealed class InMemoryInventoryStore : IInventoryStore
{
    private readonly List<Ingredient> _ingredients = [];
    private readonly List<Supplier> _suppliers = [];
    private readonly List<RecipeItem> _recipes = [];
    private readonly List<InventoryMovement> _movements = [];

    public Task<IReadOnlyList<Ingredient>> IngredientsAsync(bool includeInactive = false, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Ingredient>>([.. _ingredients.Where(i => includeInactive || i.Status == IngredientStatus.Active).OrderBy(i => i.Name)]);
    public Task SaveIngredientAsync(Ingredient ingredient, CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.Now;
        var clean = ingredient with { Id = string.IsNullOrWhiteSpace(ingredient.Id) ? Guid.NewGuid().ToString("N") : ingredient.Id, Name = Clean(ingredient.Name), Unit = Clean(ingredient.Unit), Group = Clean(ingredient.Group), CreatedAt = ingredient.CreatedAt == default ? now : ingredient.CreatedAt, UpdatedAt = now };
        if (string.IsNullOrWhiteSpace(clean.Name) || string.IsNullOrWhiteSpace(clean.Unit)) throw new InvalidOperationException("Nhập tên nguyên liệu và đơn vị tính.");
        if (clean.MinimumStock < 0) throw new InvalidOperationException("Tồn tối thiểu không được âm.");
        var index = _ingredients.FindIndex(i => i.Id == clean.Id);
        if (index >= 0) _ingredients[index] = clean; else _ingredients.Add(clean);
        return Task.CompletedTask;
    }
    public Task ArchiveIngredientAsync(string id, CancellationToken cancellationToken = default) { var i = _ingredients.FindIndex(x => x.Id == id); if (i >= 0) _ingredients[i] = _ingredients[i] with { Status = IngredientStatus.Inactive, UpdatedAt = DateTimeOffset.Now }; return Task.CompletedTask; }
    public Task<IReadOnlyList<Supplier>> SuppliersAsync(bool includeInactive = false, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<Supplier>>([.. _suppliers.Where(s => includeInactive || s.IsActive).OrderBy(s => s.Name)]);
    public Task SaveSupplierAsync(Supplier supplier, CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.Now;
        var clean = supplier with { Id = string.IsNullOrWhiteSpace(supplier.Id) ? Guid.NewGuid().ToString("N") : supplier.Id, Name = Clean(supplier.Name), CreatedAt = supplier.CreatedAt == default ? now : supplier.CreatedAt, UpdatedAt = now };
        if (string.IsNullOrWhiteSpace(clean.Name)) throw new InvalidOperationException("Nhập tên nhà cung cấp.");
        var index = _suppliers.FindIndex(s => s.Id == clean.Id); if (index >= 0) _suppliers[index] = clean; else _suppliers.Add(clean);
        return Task.CompletedTask;
    }
    public Task ArchiveSupplierAsync(string id, CancellationToken cancellationToken = default)
    {
        if (_movements.Any(m => m.SupplierId == id)) { var i = _suppliers.FindIndex(s => s.Id == id); if (i >= 0) _suppliers[i] = _suppliers[i] with { IsActive = false, UpdatedAt = DateTimeOffset.Now }; return Task.CompletedTask; }
        _suppliers.RemoveAll(s => s.Id == id); return Task.CompletedTask;
    }
    public Task<IReadOnlyList<RecipeItem>> RecipesAsync(RecipeTargetType? targetType = null, string? targetId = null, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<RecipeItem>>([.. _recipes.Where(r => (!targetType.HasValue || r.TargetType == targetType) && (string.IsNullOrWhiteSpace(targetId) || r.TargetId == targetId))]);
    public Task SaveRecipeAsync(RecipeItem item, CancellationToken cancellationToken = default)
    {
        if (item.Quantity <= 0) throw new InvalidOperationException("Định lượng công thức phải lớn hơn 0.");
        var clean = item with { Id = string.IsNullOrWhiteSpace(item.Id) ? Guid.NewGuid().ToString("N") : item.Id };
        var index = _recipes.FindIndex(r => r.Id == clean.Id); if (index >= 0) _recipes[index] = clean; else _recipes.Add(clean); return Task.CompletedTask;
    }
    public Task DeleteRecipeAsync(string id, CancellationToken cancellationToken = default) { _recipes.RemoveAll(r => r.Id == id); return Task.CompletedTask; }
    public Task<IReadOnlyList<InventoryMovement>> MovementsAsync(string? ingredientId = null, int limit = 100, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<InventoryMovement>>([.. _movements.Where(m => ingredientId is null || m.IngredientId == ingredientId).OrderByDescending(m => m.CreatedAt).Take(Math.Clamp(limit, 1, 500))]);
    public Task<InventoryMovement> AddMovementAsync(InventoryMovement movement, bool allowNegativeStock = false, CancellationToken cancellationToken = default)
    {
        if (_movements.FirstOrDefault(m => m.IdempotencyKey == movement.IdempotencyKey) is { } existing) return Task.FromResult(existing);
        if (!allowNegativeStock && OnHand(movement.IngredientId) + movement.QuantityDelta < 0) throw new InvalidOperationException("Tồn kho không đủ.");
        var stored = movement with { Id = string.IsNullOrWhiteSpace(movement.Id) ? Guid.NewGuid().ToString("N") : movement.Id, CreatedAt = movement.CreatedAt == default ? DateTimeOffset.Now : movement.CreatedAt };
        _movements.Add(stored); return Task.FromResult(stored);
    }
    public Task<IReadOnlyList<IngredientStock>> StockAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<IngredientStock>>(BuildStock());
    public Task<IReadOnlyList<ProductAvailability>> AvailabilityAsync(IReadOnlyList<Product> products, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ProductAvailability>>(BuildAvailability(products));
    public async Task RecordSaleAsync(Order order, FeatureToggleSettings settings, CancellationToken cancellationToken = default)
    {
        if (!settings.InventoryEnabled || !settings.RecipeEnabled || order.Status != OrderStatus.Paid) return;
        for (var lineIndex = 0; lineIndex < order.Items.Count; lineIndex++)
        {
            var line = order.Items[lineIndex];
            foreach (var recipe in _recipes.Where(r => r.TargetType == RecipeTargetType.Product && r.TargetId == line.ProductId))
                await AddMovementAsync(new InventoryMovement("", recipe.IngredientId, InventoryMovementType.Sale, -recipe.Quantity * line.Quantity, AverageCost(recipe.IngredientId), $"Bán {line.Name}", order.Code, null, order.CashierId ?? "system", order.WorkSessionId, $"stock-sale:{order.Code}:line:{lineIndex}:{line.ProductId}:{recipe.IngredientId}", DateTimeOffset.Now), settings.AllowNegativeStock, cancellationToken);
            foreach (var option in line.Options)
            foreach (var recipe in _recipes.Where(r => r.TargetType == RecipeTargetType.OptionValue && r.TargetId == option.ValueId))
                await AddMovementAsync(new InventoryMovement("", recipe.IngredientId, InventoryMovementType.Sale, -recipe.Quantity * line.Quantity, AverageCost(recipe.IngredientId), $"Bán tùy chọn {option.ValueLabel}", order.Code, null, order.CashierId ?? "system", order.WorkSessionId, $"stock-sale:{order.Code}:line:{lineIndex}:option:{option.ValueId}:{recipe.IngredientId}", DateTimeOffset.Now), settings.AllowNegativeStock, cancellationToken);
        }
    }
    public async Task ReverseSaleAsync(string orderCode, string reason, string actorId, string? workSessionId = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("Nhập lý do đảo kho.");
        var sales = _movements.Where(m => m.ReferenceId == orderCode && m.Type == InventoryMovementType.Sale).ToList();
        if (sales.Count == 0) throw new InvalidOperationException("Đơn hàng không có movement bán cần đảo.");
        foreach (var sale in sales)
            await AddMovementAsync(new InventoryMovement("", sale.IngredientId, InventoryMovementType.Reversal, -sale.QuantityDelta, sale.UnitCost, reason.Trim(), orderCode, null, actorId, workSessionId, $"stock-reversal:{orderCode}:{sale.Id}", DateTimeOffset.Now), true, cancellationToken);
    }

    public Task<GrossMarginSummary> GrossMarginAsync(IReadOnlyList<Order> orders, CancellationToken cancellationToken = default)
    {
        var refs = orders.Select(o => o.Code).ToHashSet(StringComparer.Ordinal);
        var cost = _movements.Where(m => refs.Contains(m.ReferenceId ?? "") && m.Type is InventoryMovementType.Sale or InventoryMovementType.Reversal).Sum(m => -m.QuantityDelta * m.UnitCost);
        var paid = orders.Where(o => o.Status == OrderStatus.Paid).ToList();
        var revenue = paid.Sum(o => o.NetSalesSubtotal);
        var reliable = paid.All(order => _movements.Any(movement => movement.ReferenceId == order.Code && movement.Type == InventoryMovementType.Sale))
            && _movements.Where(movement => refs.Contains(movement.ReferenceId ?? "") && movement.Type == InventoryMovementType.Sale).All(movement => movement.UnitCost > 0m);
        return Task.FromResult(new GrossMarginSummary(revenue, cost, revenue - cost, reliable, reliable ? "" : "Thiếu snapshot công thức hoặc đơn giá nguyên liệu."));
    }
    private decimal OnHand(string id) => _movements.Where(m => m.IngredientId == id).Sum(m => m.QuantityDelta);
    private IReadOnlyList<IngredientStock> BuildStock() => [.. _ingredients.Select(i => new IngredientStock(i, OnHand(i.Id), AverageCost(i.Id), OnHand(i.Id) <= i.MinimumStock))];
    private IReadOnlyList<ProductAvailability> BuildAvailability(IReadOnlyList<Product> products)
    {
        var stock = BuildStock().ToDictionary(s => s.Ingredient.Id);
        return [.. products.Select(p => Availability(p, stock))];
    }
    private ProductAvailability Availability(Product p, Dictionary<string, IngredientStock> stock)
    {
        var recipes = _recipes.Where(r => r.TargetType == RecipeTargetType.Product && r.TargetId == p.Id).ToList();
        if (recipes.Count == 0) return new(p.Id, ProductStockState.NotTracked, "Chưa gắn công thức");
        if (recipes.Any(r => !stock.TryGetValue(r.IngredientId, out var ingredient) || ingredient.OnHand < r.Quantity)) return new(p.Id, ProductStockState.OutOfStock, "Hết món");
        if (recipes.Any(r => stock.GetValueOrDefault(r.IngredientId)?.IsLowStock == true)) return new(p.Id, ProductStockState.LowStock, "Sắp hết");
        return new(p.Id, ProductStockState.Available, "Đủ hàng");
    }
    private decimal AverageCost(string id)
    {
        decimal quantity = 0m, average = 0m;
        foreach (var movement in _movements.Where(m => m.IngredientId == id).OrderBy(m => m.CreatedAt))
        {
            if (movement.QuantityDelta > 0m && movement.UnitCost > 0m)
            {
                var nextQuantity = quantity + movement.QuantityDelta;
                average = nextQuantity <= 0m ? movement.UnitCost : ((Math.Max(quantity, 0m) * average) + (movement.QuantityDelta * movement.UnitCost)) / nextQuantity;
                quantity = nextQuantity;
            }
            else quantity += movement.QuantityDelta;
        }
        return decimal.Round(average, 2);
    }
    private static string Clean(string value) => string.Join(' ', (value ?? string.Empty).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
