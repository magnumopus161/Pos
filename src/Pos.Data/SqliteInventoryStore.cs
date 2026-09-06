using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("ingredients")]
internal sealed class IngredientRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string Name { get; set; } = "";
    public string Unit { get; set; } = "";
    [Indexed] public string Group { get; set; } = "";
    public decimal MinimumStock { get; set; }
    [Indexed] public int Status { get; set; }
    public string CreatedAt { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
}

[Table("suppliers")]
internal sealed class SupplierRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public string Address { get; set; } = "";
    public string Note { get; set; } = "";
    [Indexed] public bool IsActive { get; set; } = true;
    public string CreatedAt { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
}

[Table("inventory_movements")]
internal sealed class InventoryMovementRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string IngredientId { get; set; } = "";
    [Indexed] public int Type { get; set; }
    public decimal QuantityDelta { get; set; }
    public decimal UnitCost { get; set; }
    public string Reason { get; set; } = "";
    [Indexed] public string? ReferenceId { get; set; }
    [Indexed] public string? SupplierId { get; set; }
    [Indexed] public string ActorId { get; set; } = "";
    [Indexed] public string? WorkSessionId { get; set; }
    [Indexed(Unique = true)] public string IdempotencyKey { get; set; } = "";
    [Indexed] public string CreatedAt { get; set; } = "";
}

[Table("recipe_items")]
internal sealed class RecipeItemRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public int TargetType { get; set; }
    [Indexed] public string TargetId { get; set; } = "";
    [Indexed] public string IngredientId { get; set; } = "";
    public decimal Quantity { get; set; }
}

public sealed class SqliteInventoryStore(string databasePath) : IInventoryStore
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private bool _ready;

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<IngredientRow>();
        await _db.CreateTableAsync<SupplierRow>();
        await _db.CreateTableAsync<InventoryMovementRow>();
        await _db.CreateTableAsync<RecipeItemRow>();
        _ready = true;
    }

    public async Task<IReadOnlyList<Ingredient>> IngredientsAsync(bool includeInactive = false, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var rows = await _db.Table<IngredientRow>().ToListAsync();
        return [.. rows.Select(ToIngredient).Where(i => includeInactive || i.Status == IngredientStatus.Active).OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    public async Task SaveIngredientAsync(Ingredient ingredient, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var now = DateTimeOffset.Now;
        var stored = ingredient with { Id = string.IsNullOrWhiteSpace(ingredient.Id) ? Guid.NewGuid().ToString("N") : ingredient.Id, CreatedAt = ingredient.CreatedAt == default ? now : ingredient.CreatedAt, UpdatedAt = now };
        if (string.IsNullOrWhiteSpace(stored.Name) || string.IsNullOrWhiteSpace(stored.Unit)) throw new InvalidOperationException("Nhập tên nguyên liệu và đơn vị tính.");
        if (stored.MinimumStock < 0) throw new InvalidOperationException("Tồn tối thiểu không được âm.");
        await _db.InsertOrReplaceAsync(ToRow(stored));
    }

    public async Task ArchiveIngredientAsync(string id, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<IngredientRow>(id); if (row is null) return;
        row.Status = (int)IngredientStatus.Inactive; row.UpdatedAt = DateTimeOffset.Now.ToString("O"); await _db.UpdateAsync(row);
    }

    public async Task<IReadOnlyList<Supplier>> SuppliersAsync(bool includeInactive = false, CancellationToken cancellationToken = default)
    {
        await ReadyAsync(); var rows = await _db.Table<SupplierRow>().ToListAsync();
        return [.. rows.Select(ToSupplier).Where(s => includeInactive || s.IsActive).OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    public async Task SaveSupplierAsync(Supplier supplier, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var now = DateTimeOffset.Now;
        var stored = supplier with { Id = string.IsNullOrWhiteSpace(supplier.Id) ? Guid.NewGuid().ToString("N") : supplier.Id, CreatedAt = supplier.CreatedAt == default ? now : supplier.CreatedAt, UpdatedAt = now };
        if (string.IsNullOrWhiteSpace(stored.Name)) throw new InvalidOperationException("Nhập tên nhà cung cấp.");
        await _db.InsertOrReplaceAsync(ToRow(stored));
    }

    public async Task ArchiveSupplierAsync(string id, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        if (await _db.Table<InventoryMovementRow>().Where(m => m.SupplierId == id).CountAsync() > 0)
        {
            var row = await _db.FindAsync<SupplierRow>(id); if (row is not null) { row.IsActive = false; row.UpdatedAt = DateTimeOffset.Now.ToString("O"); await _db.UpdateAsync(row); }
            return;
        }
        await _db.DeleteAsync<SupplierRow>(id);
    }

    public async Task<IReadOnlyList<RecipeItem>> RecipesAsync(RecipeTargetType? targetType = null, string? targetId = null, CancellationToken cancellationToken = default)
    {
        await ReadyAsync(); var rows = await _db.Table<RecipeItemRow>().ToListAsync();
        return [.. rows.Select(ToRecipe).Where(r => (!targetType.HasValue || r.TargetType == targetType) && (string.IsNullOrWhiteSpace(targetId) || r.TargetId == targetId))];
    }

    public async Task SaveRecipeAsync(RecipeItem item, CancellationToken cancellationToken = default)
    {
        await ReadyAsync(); if (item.Quantity <= 0) throw new InvalidOperationException("Định lượng công thức phải lớn hơn 0.");
        await _db.InsertOrReplaceAsync(ToRow(item with { Id = string.IsNullOrWhiteSpace(item.Id) ? Guid.NewGuid().ToString("N") : item.Id }));
    }

    public async Task DeleteRecipeAsync(string id, CancellationToken cancellationToken = default) { await ReadyAsync(); await _db.DeleteAsync<RecipeItemRow>(id); }

    public async Task<IReadOnlyList<InventoryMovement>> MovementsAsync(string? ingredientId = null, int limit = 100, CancellationToken cancellationToken = default)
    {
        await ReadyAsync(); var rows = await _db.Table<InventoryMovementRow>().OrderByDescending(r => r.CreatedAt).ToListAsync();
        return [.. rows.Where(r => ingredientId is null || r.IngredientId == ingredientId).Take(Math.Clamp(limit, 1, 500)).Select(ToMovement)];
    }

    public async Task<InventoryMovement> AddMovementAsync(InventoryMovement movement, bool allowNegativeStock = false, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        InventoryMovement? saved = null;
        await _db.RunInTransactionAsync(connection =>
        {
            saved = connection.Table<InventoryMovementRow>().FirstOrDefault(r => r.IdempotencyKey == movement.IdempotencyKey)?.Let(ToMovement);
            if (saved is not null) return;
            var onHand = connection.Table<InventoryMovementRow>().Where(r => r.IngredientId == movement.IngredientId).ToList().Sum(r => r.QuantityDelta);
            if (!allowNegativeStock && onHand + movement.QuantityDelta < 0) throw new InvalidOperationException("Tồn kho không đủ.");
            saved = movement with { Id = string.IsNullOrWhiteSpace(movement.Id) ? Guid.NewGuid().ToString("N") : movement.Id, CreatedAt = movement.CreatedAt == default ? DateTimeOffset.Now : movement.CreatedAt };
            connection.Insert(ToRow(saved));
        });
        return saved!;
    }

    public async Task<IReadOnlyList<IngredientStock>> StockAsync(CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var ingredients = await IngredientsAsync(true, cancellationToken);
        var movements = await MovementsAsync(limit: 500, cancellationToken: cancellationToken);
        return [.. ingredients.Select(i => new IngredientStock(i, movements.Where(m => m.IngredientId == i.Id).Sum(m => m.QuantityDelta), AverageCost(i.Id, movements), movements.Where(m => m.IngredientId == i.Id).Sum(m => m.QuantityDelta) <= i.MinimumStock))];
    }

    public async Task<IReadOnlyList<ProductAvailability>> AvailabilityAsync(IReadOnlyList<Product> products, CancellationToken cancellationToken = default)
    {
        var recipes = await RecipesAsync(cancellationToken: cancellationToken);
        var stock = (await StockAsync(cancellationToken)).ToDictionary(s => s.Ingredient.Id);
        return [.. products.Select(p => Availability(p, recipes, stock))];
    }

    public async Task RecordSaleAsync(Order order, FeatureToggleSettings settings, CancellationToken cancellationToken = default)
    {
        if (!settings.InventoryEnabled || !settings.RecipeEnabled || order.Status != OrderStatus.Paid) return;
        var recipes = await RecipesAsync(cancellationToken: cancellationToken);
        var stock = (await StockAsync(cancellationToken)).ToDictionary(s => s.Ingredient.Id);
        foreach (var line in order.Items)
        {
            foreach (var recipe in recipes.Where(r => r.TargetType == RecipeTargetType.Product && r.TargetId == line.ProductId))
            {
                var unitCost = stock.GetValueOrDefault(recipe.IngredientId)?.AverageCost ?? 0m;
                await AddMovementAsync(new InventoryMovement("", recipe.IngredientId, InventoryMovementType.Sale, -recipe.Quantity * line.Quantity, unitCost, $"Bán {line.Name}", order.Code, null, order.CashierId ?? "system", order.WorkSessionId, $"stock-sale:{order.Code}:{line.ProductId}:{recipe.IngredientId}", DateTimeOffset.Now), settings.AllowNegativeStock, cancellationToken);
            }
            foreach (var option in line.Options)
            foreach (var recipe in recipes.Where(r => r.TargetType == RecipeTargetType.OptionValue && r.TargetId == option.ValueId))
            {
                var unitCost = stock.GetValueOrDefault(recipe.IngredientId)?.AverageCost ?? 0m;
                await AddMovementAsync(new InventoryMovement("", recipe.IngredientId, InventoryMovementType.Sale, -recipe.Quantity * line.Quantity, unitCost, $"Bán tùy chọn {option.ValueLabel}", order.Code, null, order.CashierId ?? "system", order.WorkSessionId, $"stock-sale:{order.Code}:option:{option.ValueId}:{recipe.IngredientId}", DateTimeOffset.Now), settings.AllowNegativeStock, cancellationToken);
            }
        }
    }

    public async Task<GrossMarginSummary> GrossMarginAsync(IReadOnlyList<Order> orders, CancellationToken cancellationToken = default)
    {
        var refs = orders.Select(o => o.Code).ToHashSet(StringComparer.Ordinal);
        var movements = await MovementsAsync(limit: 500, cancellationToken: cancellationToken);
        var cost = movements.Where(m => refs.Contains(m.ReferenceId ?? "") && m.QuantityDelta < 0).Sum(m => -m.QuantityDelta * m.UnitCost);
        var revenue = orders.Where(o => o.Status == OrderStatus.Paid).Sum(o => o.NetSalesSubtotal);
        return new(revenue, cost, revenue - cost);
    }

    private static ProductAvailability Availability(Product product, IReadOnlyList<RecipeItem> recipes, Dictionary<string, IngredientStock> stock)
    {
        var items = recipes.Where(r => r.TargetType == RecipeTargetType.Product && r.TargetId == product.Id).ToList();
        if (items.Count == 0) return new(product.Id, ProductStockState.NotTracked, "Chưa gắn công thức");
        if (items.Any(r => stock.GetValueOrDefault(r.IngredientId)?.OnHand < r.Quantity)) return new(product.Id, ProductStockState.OutOfStock, "Hết món");
        if (items.Any(r => stock.GetValueOrDefault(r.IngredientId)?.IsLowStock == true)) return new(product.Id, ProductStockState.LowStock, "Sắp hết");
        return new(product.Id, ProductStockState.Available, "Đủ hàng");
    }
    private static decimal AverageCost(string id, IReadOnlyList<InventoryMovement> movements) { var receipts = movements.Where(m => m.IngredientId == id && m.QuantityDelta > 0 && m.UnitCost > 0).ToList(); var qty = receipts.Sum(m => m.QuantityDelta); return qty == 0 ? 0 : decimal.Round(receipts.Sum(m => m.QuantityDelta * m.UnitCost) / qty, 2); }
    private static IngredientRow ToRow(Ingredient i) => new() { Id = i.Id, Name = i.Name, Unit = i.Unit, Group = i.Group, MinimumStock = i.MinimumStock, Status = (int)i.Status, CreatedAt = i.CreatedAt.ToString("O"), UpdatedAt = i.UpdatedAt.ToString("O") };
    private static Ingredient ToIngredient(IngredientRow r) => new(r.Id, r.Name, r.Unit, r.Group, r.MinimumStock, (IngredientStatus)r.Status, DateTimeOffset.Parse(r.CreatedAt), DateTimeOffset.Parse(r.UpdatedAt));
    private static SupplierRow ToRow(Supplier s) => new() { Id = s.Id, Name = s.Name, Phone = s.Phone, Email = s.Email, Address = s.Address, Note = s.Note, IsActive = s.IsActive, CreatedAt = s.CreatedAt.ToString("O"), UpdatedAt = s.UpdatedAt.ToString("O") };
    private static Supplier ToSupplier(SupplierRow r) => new(r.Id, r.Name, r.Phone, r.Email, r.Address, r.Note, r.IsActive, DateTimeOffset.Parse(r.CreatedAt), DateTimeOffset.Parse(r.UpdatedAt));
    private static RecipeItemRow ToRow(RecipeItem i) => new() { Id = i.Id, TargetType = (int)i.TargetType, TargetId = i.TargetId, IngredientId = i.IngredientId, Quantity = i.Quantity };
    private static RecipeItem ToRecipe(RecipeItemRow r) => new(r.Id, (RecipeTargetType)r.TargetType, r.TargetId, r.IngredientId, r.Quantity);
    private static InventoryMovementRow ToRow(InventoryMovement m) => new() { Id = m.Id, IngredientId = m.IngredientId, Type = (int)m.Type, QuantityDelta = m.QuantityDelta, UnitCost = m.UnitCost, Reason = m.Reason, ReferenceId = m.ReferenceId, SupplierId = m.SupplierId, ActorId = m.ActorId, WorkSessionId = m.WorkSessionId, IdempotencyKey = m.IdempotencyKey, CreatedAt = m.CreatedAt.ToString("O") };
    private static InventoryMovement ToMovement(InventoryMovementRow r) => new(r.Id, r.IngredientId, (InventoryMovementType)r.Type, r.QuantityDelta, r.UnitCost, r.Reason, r.ReferenceId, r.SupplierId, r.ActorId, r.WorkSessionId, r.IdempotencyKey, DateTimeOffset.Parse(r.CreatedAt));
}
