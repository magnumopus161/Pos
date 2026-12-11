using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("ingredient_groups")]
internal sealed class IngredientGroupRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed(Unique = true)] public string NormalizedName { get; set; } = "";
    public string Name { get; set; } = "";
    public int SortOrder { get; set; }
    [Indexed] public bool IsArchived { get; set; }
    public string CreatedAt { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
}

[Table("ingredients")]
internal sealed class IngredientRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string Name { get; set; } = "";
    public string Unit { get; set; } = "";
    [Indexed] public string Group { get; set; } = "";
    [Indexed] public string GroupId { get; set; } = "";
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

[Table("inventory_sale_snapshots")]
internal sealed class InventorySaleSnapshotRow
{
    [PrimaryKey] public string OrderCode { get; set; } = "";
    public string MovementsJson { get; set; } = "[]";
    public string CreatedAt { get; set; } = "";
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
        await _db.CreateTableAsync<IngredientGroupRow>();
        await _db.CreateTableAsync<IngredientRow>();
        await _db.CreateTableAsync<SupplierRow>();
        await MigrateIngredientGroupsAsync();
        await _db.CreateTableAsync<InventoryMovementRow>();
        await _db.CreateTableAsync<InventorySaleSnapshotRow>();
        await _db.CreateTableAsync<RecipeItemRow>();
        _ready = true;
    }

    internal Task ReadyForSharedTransactionAsync() => ReadyAsync();

    private async Task MigrateIngredientGroupsAsync()
    {
        var ingredients = await _db.Table<IngredientRow>().ToListAsync();
        var groups = await _db.Table<IngredientGroupRow>().ToListAsync();
        if (groups.Count == 0 && ingredients.Count == 0)
        {
            var defaultGroup = new IngredientGroupRow { Id = Guid.NewGuid().ToString("N"), Name = "Chung", NormalizedName = NormalizeGroupName("Chung"), SortOrder = 0, CreatedAt = DateTimeOffset.Now.ToString("O"), UpdatedAt = DateTimeOffset.Now.ToString("O") };
            await _db.InsertAsync(defaultGroup); groups.Add(defaultGroup);
        }
        foreach (var row in ingredients.Where(row => string.IsNullOrWhiteSpace(row.GroupId)))
        {
            var name = string.IsNullOrWhiteSpace(row.Group) ? "Chung" : row.Group.Trim();
            var normalized = NormalizeGroupName(name);
            var group = groups.FirstOrDefault(item => item.NormalizedName == normalized);
            if (group is null)
            {
                group = new IngredientGroupRow { Id = Guid.NewGuid().ToString("N"), Name = name, NormalizedName = normalized, SortOrder = groups.Count, CreatedAt = DateTimeOffset.Now.ToString("O"), UpdatedAt = DateTimeOffset.Now.ToString("O") };
                await _db.InsertAsync(group); groups.Add(group);
            }
            row.GroupId = group.Id; row.Group = group.Name; await _db.UpdateAsync(row);
        }
    }

    public async Task<IReadOnlyList<IngredientGroup>> IngredientGroupsAsync(bool includeArchived = false, CancellationToken cancellationToken = default)
    {
        await ReadyAsync(); var rows = await _db.Table<IngredientGroupRow>().ToListAsync();
        return [.. rows.Where(row => includeArchived || !row.IsArchived).OrderBy(row => row.SortOrder).ThenBy(row => row.Name).Select(ToIngredientGroup)];
    }

    public async Task SaveIngredientGroupAsync(IngredientGroup group, CancellationToken cancellationToken = default)
    {
        await ReadyAsync(); var now = DateTimeOffset.Now; var name = group.Name.Trim();
        if (name.Length == 0) throw new InvalidOperationException("Nhập tên nhóm nguyên liệu.");
        var normalized = NormalizeGroupName(name);
        if ((await _db.Table<IngredientGroupRow>().ToListAsync()).Any(row => row.Id != group.Id && row.NormalizedName == normalized)) throw new InvalidOperationException("Tên nhóm nguyên liệu đã tồn tại.");
        var stored = group with { Id = string.IsNullOrWhiteSpace(group.Id) ? Guid.NewGuid().ToString("N") : group.Id, Name = name, CreatedAt = group.CreatedAt == default ? now : group.CreatedAt, UpdatedAt = now };
        await _db.InsertOrReplaceAsync(ToRow(stored));
    }
    public async Task ArchiveIngredientGroupAsync(string id, CancellationToken cancellationToken = default) { await ReadyAsync(); var row = await _db.FindAsync<IngredientGroupRow>(id); if (row is null) return; row.IsArchived = true; row.UpdatedAt = DateTimeOffset.Now.ToString("O"); await _db.UpdateAsync(row); }
    public async Task RestoreIngredientGroupAsync(string id, CancellationToken cancellationToken = default) { await ReadyAsync(); var row = await _db.FindAsync<IngredientGroupRow>(id); if (row is null) return; row.IsArchived = false; row.UpdatedAt = DateTimeOffset.Now.ToString("O"); await _db.UpdateAsync(row); }
    public async Task DeleteIngredientGroupAsync(string id, CancellationToken cancellationToken = default)
    {
        await ReadyAsync(); var group = await _db.FindAsync<IngredientGroupRow>(id); if (group is null) return;
        if (!group.IsArchived) throw new InvalidOperationException("Chỉ xóa được nhóm đã lưu trữ.");
        if ((await _db.Table<IngredientRow>().Where(row => row.GroupId == id).CountAsync()) > 0) throw new InvalidOperationException("Không thể xóa nhóm đang có nguyên liệu.");
        await _db.DeleteAsync(group);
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
        var group = string.IsNullOrWhiteSpace(stored.GroupId) ? null : await _db.FindAsync<IngredientGroupRow>(stored.GroupId);
        if (group is null && !string.IsNullOrWhiteSpace(stored.Group))
        {
            var normalized = NormalizeGroupName(stored.Group);
            group = (await _db.Table<IngredientGroupRow>().ToListAsync()).FirstOrDefault(row => row.NormalizedName == normalized);
            if (group is null)
            {
                group = new IngredientGroupRow { Id = Guid.NewGuid().ToString("N"), Name = stored.Group.Trim(), NormalizedName = normalized, SortOrder = await _db.Table<IngredientGroupRow>().CountAsync(), CreatedAt = now.ToString("O"), UpdatedAt = now.ToString("O") };
                await _db.InsertAsync(group);
            }
        }
        if (group is null || group.IsArchived) throw new InvalidOperationException("Chọn nhóm nguyên liệu đang hoạt động.");
        stored = stored with { Group = group.Name, GroupId = group.Id };
        await _db.InsertOrReplaceAsync(ToRow(stored));
    }

    public async Task ArchiveIngredientAsync(string id, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<IngredientRow>(id); if (row is null) return;
        row.Status = (int)IngredientStatus.Inactive; row.UpdatedAt = DateTimeOffset.Now.ToString("O"); await _db.UpdateAsync(row);
    }

    public async Task RestoreIngredientAsync(string id, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<IngredientRow>(id); if (row is null) return;
        row.Status = (int)IngredientStatus.Active; row.UpdatedAt = DateTimeOffset.Now.ToString("O"); await _db.UpdateAsync(row);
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
        var row = await _db.FindAsync<SupplierRow>(id); if (row is null) return;
        row.IsActive = false; row.UpdatedAt = DateTimeOffset.Now.ToString("O"); await _db.UpdateAsync(row);
    }

    public async Task RestoreSupplierAsync(string id, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<SupplierRow>(id); if (row is null) return;
        row.IsActive = true; row.UpdatedAt = DateTimeOffset.Now.ToString("O"); await _db.UpdateAsync(row);
    }

    public async Task<IReadOnlyList<RecipeItem>> RecipesAsync(RecipeTargetType? targetType = null, string? targetId = null, CancellationToken cancellationToken = default)
    {
        await ReadyAsync(); var rows = await _db.Table<RecipeItemRow>().ToListAsync();
        return [.. rows.Select(ToRecipe).Where(r => (!targetType.HasValue || r.TargetType == targetType) && (string.IsNullOrWhiteSpace(targetId) || r.TargetId == targetId))];
    }

    public async Task SaveRecipeAsync(RecipeItem item, CancellationToken cancellationToken = default)
    {
        await ReadyAsync(); if (item.Quantity <= 0) throw new InvalidOperationException("Định lượng công thức phải lớn hơn 0.");
        var duplicate = (await _db.Table<RecipeItemRow>().ToListAsync()).Any(recipe => recipe.Id != item.Id && recipe.TargetType == (int)item.TargetType && recipe.TargetId == item.TargetId && recipe.IngredientId == item.IngredientId);
        if (duplicate) throw new InvalidOperationException("Công thức này đã có nguyên liệu đã chọn.");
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
        var movements = (await _db.Table<InventoryMovementRow>().ToListAsync()).Select(ToMovement).ToList();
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
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection => RecordSale(connection, order, settings));
    }

    internal static void RecordSale(SQLiteConnection connection, Order order, FeatureToggleSettings settings)
    {
        if (!settings.InventoryEnabled || !settings.RecipeEnabled || order.Status != OrderStatus.Paid) return;
        var existing = connection.Table<InventoryMovementRow>().ToList();
        var keys = existing.Select(row => row.IdempotencyKey).ToHashSet(StringComparer.Ordinal);
        var stock = existing.Select(ToMovement).GroupBy(m => m.IngredientId).ToDictionary(
            group => group.Key,
            group => new { OnHand = group.Sum(m => m.QuantityDelta), AverageCost = AverageCost(group.Key, group.ToList()) });
        var activeIngredients = connection.Table<IngredientRow>().ToList()
            .ToDictionary(row => row.Id, row => row.Status == (int)IngredientStatus.Active, StringComparer.Ordinal);
        var snapshot = connection.Find<InventorySaleSnapshotRow>(order.Code);
        var pending = snapshot is null ? BuildSnapshot() : JsonSerializer.Deserialize<List<InventoryMovement>>(snapshot.MovementsJson) ?? [];

        if (snapshot is null)
        {
            if (settings.AllowNegativeStock)
                InventorySaleApproval.RequireForShortage(order, pending, ingredientId => stock.GetValueOrDefault(ingredientId)?.OnHand ?? 0m);
            else
            {
                foreach (var deduction in pending.GroupBy(m => m.IngredientId))
                {
                    var onHand = stock.GetValueOrDefault(deduction.Key)?.OnHand ?? 0m;
                    if (onHand + deduction.Sum(m => m.QuantityDelta) < 0m) throw new InvalidOperationException("Tồn kho không đủ.");
                }
            }
            connection.Insert(new InventorySaleSnapshotRow { OrderCode = order.Code, MovementsJson = JsonSerializer.Serialize(pending), CreatedAt = DateTimeOffset.Now.ToString("O") });
        }
        foreach (var movement in pending.Where(movement => !keys.Contains(movement.IdempotencyKey))) connection.Insert(ToRow(movement));

        List<InventoryMovement> BuildSnapshot()
        {
            var recipes = connection.Table<RecipeItemRow>().ToList().Select(ToRecipe).ToList();
            var result = new List<InventoryMovement>();
            for (var lineIndex = 0; lineIndex < order.Items.Count; lineIndex++)
            {
                var line = order.Items[lineIndex];
                if (line.IsCombo)
                {
                    for (var componentIndex = 0; componentIndex < line.ComboComponents.Count; componentIndex++)
                    {
                        var component = line.ComboComponents[componentIndex];
                        foreach (var recipe in RecipeCalculator.ForComboComponent(recipes, component))
                            AddPending(recipe, -recipe.Quantity * line.Quantity, $"Bán {line.Name} · {component.ProductName}",
                                $"line:{lineIndex}:combo:{componentIndex}:{component.ProductId}:{recipe.TargetType}:{recipe.TargetId}", line.InventoryOverride, result);
                    }
                    continue;
                }

                foreach (var recipe in RecipeCalculator.ForOrderLine(recipes, line))
                    AddPending(recipe, -recipe.Quantity * line.Quantity, $"Bán {line.Name}", $"line:{lineIndex}:{line.ProductId}:{recipe.TargetType}:{recipe.TargetId}", line.InventoryOverride, result);
            }
            return result;
        }

        void AddPending(RecipeItem recipe, decimal quantity, string reason, string keyPart,
            InventoryOverrideSnapshot? inventoryOverride, List<InventoryMovement> target)
        {
            if (!activeIngredients.GetValueOrDefault(recipe.IngredientId))
                throw new InvalidOperationException("Công thức có nguyên liệu không còn hoạt động.");
            var key = $"stock-sale:{order.Code}:{keyPart}:{recipe.IngredientId}";
            var unitCost = stock.GetValueOrDefault(recipe.IngredientId)?.AverageCost ?? 0m;
            var auditedReason = inventoryOverride is null
                ? reason
                : $"{reason} · Bán vượt tồn {inventoryOverride.Id} · duyệt bởi {inventoryOverride.ApproverName}";
            target.Add(new InventoryMovement(Guid.NewGuid().ToString("N"), recipe.IngredientId, InventoryMovementType.Sale,
                quantity, unitCost, auditedReason, order.Code, null, order.CashierId ?? "system", order.WorkSessionId, key, DateTimeOffset.Now));
        }
    }

    public async Task ReverseSaleAsync(string orderCode, string reason, string actorId, string? workSessionId = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("Nhập lý do đảo kho.");
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            var sales = connection.Table<InventoryMovementRow>().Where(row => row.ReferenceId == orderCode && row.Type == (int)InventoryMovementType.Sale).ToList();
            if (sales.Count == 0) throw new InvalidOperationException("Đơn hàng không có movement bán cần đảo.");
            foreach (var saleRow in sales)
            {
                var sale = ToMovement(saleRow);
                var key = $"stock-reversal:{orderCode}:{sale.Id}";
                if (connection.Table<InventoryMovementRow>().Any(row => row.IdempotencyKey == key)) continue;
                connection.Insert(ToRow(new InventoryMovement(Guid.NewGuid().ToString("N"), sale.IngredientId, InventoryMovementType.Reversal,
                    -sale.QuantityDelta, sale.UnitCost, reason.Trim(), orderCode, null, actorId, workSessionId, key, DateTimeOffset.Now)));
            }
        });
    }

    public async Task<GrossMarginSummary> GrossMarginAsync(IReadOnlyList<Order> orders, CancellationToken cancellationToken = default)
    {
        var refs = orders.Select(o => o.Code).ToHashSet(StringComparer.Ordinal);
        await ReadyAsync();
        var movements = (await _db.Table<InventoryMovementRow>().ToListAsync()).Select(ToMovement);
        var cost = movements.Where(m => refs.Contains(m.ReferenceId ?? "") && m.Type is InventoryMovementType.Sale or InventoryMovementType.Reversal).Sum(m => -m.QuantityDelta * m.UnitCost);
        var paid = orders.Where(o => o.Status == OrderStatus.Paid).ToList();
        var revenue = paid.Sum(o => o.NetSalesExcludingVat); // VAT included in the price is not revenue
        var snapshots = (await _db.Table<InventorySaleSnapshotRow>().ToListAsync()).Where(row => refs.Contains(row.OrderCode)).ToDictionary(row => row.OrderCode);
        var movementList = movements.ToList();
        var saleMovements = movementList.Where(m => refs.Contains(m.ReferenceId ?? "") && m.Type == InventoryMovementType.Sale).ToList();
        var reliable = paid.All(order => snapshots.TryGetValue(order.Code, out var snapshot) && snapshot.MovementsJson != "[]")
            && saleMovements.All(sale => sale.UnitCost > 0m || movementList.Any(movement =>
                movement.IngredientId == sale.IngredientId && movement.Type == InventoryMovementType.Receive
                && movement.CreatedAt <= sale.CreatedAt));
        return new(revenue, cost, revenue - cost, reliable, reliable ? "" : "Thiếu snapshot công thức hoặc đơn giá nguyên liệu.");
    }

    private static ProductAvailability Availability(Product product, IReadOnlyList<RecipeItem> recipes, Dictionary<string, IngredientStock> stock)
    {
        var items = recipes.Where(r => r.TargetType == RecipeTargetType.Product && r.TargetId == product.Id).ToList();
        if (items.Count == 0) return new(product.Id, ProductStockState.NotTracked, "Chưa gắn công thức");
        if (items.Any(r => !stock.TryGetValue(r.IngredientId, out var ingredient) || ingredient.OnHand < r.Quantity)) return new(product.Id, ProductStockState.OutOfStock, "Hết món");
        if (items.Any(r => stock.GetValueOrDefault(r.IngredientId)?.IsLowStock == true)) return new(product.Id, ProductStockState.LowStock, "Sắp hết");
        return new(product.Id, ProductStockState.Available, "Đủ hàng");
    }
    private static decimal AverageCost(string id, IReadOnlyList<InventoryMovement> movements)
    {
        decimal quantity = 0m, average = 0m;
        foreach (var movement in movements.Where(m => m.IngredientId == id).OrderBy(m => m.CreatedAt))
        {
            if (movement.QuantityDelta > 0m && (movement.UnitCost > 0m || movement.Type == InventoryMovementType.Receive))
            {
                var nextQuantity = quantity + movement.QuantityDelta;
                average = nextQuantity <= 0m ? movement.UnitCost : ((Math.Max(quantity, 0m) * average) + (movement.QuantityDelta * movement.UnitCost)) / nextQuantity;
                quantity = nextQuantity;
            }
            else quantity += movement.QuantityDelta;
        }
        return decimal.Round(average, 2);
    }
    private static IngredientGroupRow ToRow(IngredientGroup g) => new() { Id = g.Id, Name = g.Name, NormalizedName = NormalizeGroupName(g.Name), SortOrder = g.SortOrder, IsArchived = g.IsArchived, CreatedAt = g.CreatedAt.ToString("O"), UpdatedAt = g.UpdatedAt.ToString("O") };
    private static IngredientGroup ToIngredientGroup(IngredientGroupRow r) => new(r.Id, r.Name, r.SortOrder, r.IsArchived, DateTimeOffset.Parse(r.CreatedAt), DateTimeOffset.Parse(r.UpdatedAt));
    private static string NormalizeGroupName(string value) => string.Join(' ', value.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
    private static IngredientRow ToRow(Ingredient i) => new() { Id = i.Id, Name = i.Name, Unit = i.Unit, Group = i.Group, GroupId = i.GroupId, MinimumStock = i.MinimumStock, Status = (int)i.Status, CreatedAt = i.CreatedAt.ToString("O"), UpdatedAt = i.UpdatedAt.ToString("O") };
    private static Ingredient ToIngredient(IngredientRow r) => new(r.Id, r.Name, r.Unit, r.Group, r.MinimumStock, (IngredientStatus)r.Status, DateTimeOffset.Parse(r.CreatedAt), DateTimeOffset.Parse(r.UpdatedAt), r.GroupId);
    private static SupplierRow ToRow(Supplier s) => new() { Id = s.Id, Name = s.Name, Phone = s.Phone, Email = s.Email, Address = s.Address, Note = s.Note, IsActive = s.IsActive, CreatedAt = s.CreatedAt.ToString("O"), UpdatedAt = s.UpdatedAt.ToString("O") };
    private static Supplier ToSupplier(SupplierRow r) => new(r.Id, r.Name, r.Phone, r.Email, r.Address, r.Note, r.IsActive, DateTimeOffset.Parse(r.CreatedAt), DateTimeOffset.Parse(r.UpdatedAt));
    private static RecipeItemRow ToRow(RecipeItem i) => new() { Id = i.Id, TargetType = (int)i.TargetType, TargetId = i.TargetId, IngredientId = i.IngredientId, Quantity = i.Quantity };
    private static RecipeItem ToRecipe(RecipeItemRow r) => new(r.Id, (RecipeTargetType)r.TargetType, r.TargetId, r.IngredientId, r.Quantity);
    private static InventoryMovementRow ToRow(InventoryMovement m) => new() { Id = m.Id, IngredientId = m.IngredientId, Type = (int)m.Type, QuantityDelta = m.QuantityDelta, UnitCost = m.UnitCost, Reason = m.Reason, ReferenceId = m.ReferenceId, SupplierId = m.SupplierId, ActorId = m.ActorId, WorkSessionId = m.WorkSessionId, IdempotencyKey = m.IdempotencyKey, CreatedAt = m.CreatedAt.ToString("O") };
    private static InventoryMovement ToMovement(InventoryMovementRow r) => new(r.Id, r.IngredientId, (InventoryMovementType)r.Type, r.QuantityDelta, r.UnitCost, r.Reason, r.ReferenceId, r.SupplierId, r.ActorId, r.WorkSessionId, r.IdempotencyKey, DateTimeOffset.Parse(r.CreatedAt));
}
