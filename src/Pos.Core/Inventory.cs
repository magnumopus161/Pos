namespace Pos.Core;

public sealed record FeatureToggleSettings(
    bool InventoryEnabled = false,
    bool RecipeEnabled = false,
    bool PurchasingEnabled = false,
    bool StockAlertsEnabled = false,
    bool HardBlockOutOfStock = false,
    bool AllowNegativeStock = false,
    bool CustomersEnabled = true,
    bool ReservationsEnabled = true,
    bool SelfOrderEnabled = true,
    bool OnlineOrdersEnabled = true,
    bool ReportsEnabled = true,
    bool CashLedgerEnabled = true,
    bool ShiftsEnabled = true,
    bool WorkforceEnabled = true,
    bool FinancialCorrectionsEnabled = true,
    bool PaymentReconciliationEnabled = true,
    bool EInvoicesEnabled = true,
    bool PromotionsEnabled = true,
    bool PricingEnabled = true,
    bool DiningEnabled = true,
    bool BranchReportsEnabled = true,
    bool HardwareSupportEnabled = true,
    bool DataProtectionEnabled = true,
    bool DataOnboardingEnabled = true,
    bool SupportEnabled = true)
{
    public FeatureToggleSettings Validate()
    {
        var requiresInventory = RecipeEnabled || PurchasingEnabled || StockAlertsEnabled || HardBlockOutOfStock || AllowNegativeStock;
        var inventoryEnabled = InventoryEnabled || requiresInventory;
        var recipeEnabled = inventoryEnabled && RecipeEnabled;
        var purchasingEnabled = inventoryEnabled && PurchasingEnabled;
        var stockAlertsEnabled = inventoryEnabled && recipeEnabled && StockAlertsEnabled;
        var hardBlockOutOfStock = stockAlertsEnabled && HardBlockOutOfStock;
        var allowNegativeStock = inventoryEnabled && AllowNegativeStock;
        return this with
        {
            InventoryEnabled = inventoryEnabled,
            RecipeEnabled = recipeEnabled,
            PurchasingEnabled = purchasingEnabled,
            StockAlertsEnabled = stockAlertsEnabled,
            HardBlockOutOfStock = hardBlockOutOfStock,
            AllowNegativeStock = allowNegativeStock,
        };
    }
}

public enum IngredientStatus { Active, Inactive }
public enum InventoryMovementType { Receive, Issue, Adjust, Count, Sale, Reversal }
public enum RecipeTargetType { Product, OptionValue, ProductVariant }
public enum ProductStockState { NotTracked, Available, LowStock, OutOfStock }

public sealed record InventoryOverrideSnapshot(
    string Id, string ProductId, int Quantity, string Reason,
    string RequesterId, string RequesterName, string ApproverId, string ApproverName,
    DateTimeOffset CreatedAt);

public static class InventorySaleApproval
{
    public static void RequireForShortage(Order order, IReadOnlyList<InventoryMovement> pending,
        Func<string, decimal> onHand)
    {
        foreach (var group in pending.GroupBy(movement => movement.IngredientId))
        {
            if (onHand(group.Key) + group.Sum(movement => movement.QuantityDelta) >= 0m) continue;
            for (var index = 0; index < order.Items.Count; index++)
            {
                var prefix = $"stock-sale:{order.Code}:line:{index}:";
                if (!group.Any(movement => movement.IdempotencyKey.StartsWith(prefix, StringComparison.Ordinal))) continue;
                var line = order.Items[index];
                var approval = line.InventoryOverride;
                if (approval is null || approval.ProductId != line.ProductId || approval.Quantity < line.Quantity
                    || string.IsNullOrWhiteSpace(approval.Reason) || string.IsNullOrWhiteSpace(approval.ApproverId)
                    || string.IsNullOrWhiteSpace(approval.RequesterId)
                    || !string.Equals(approval.RequesterId, order.CashierId, StringComparison.Ordinal))
                    throw new InvalidOperationException("Tồn kho đã thay đổi; cần quản lý duyệt lại bán vượt tồn trước khi thanh toán.");
            }
        }
    }
}

public sealed record IngredientGroup(string Id, string Name, int SortOrder = 0, bool IsArchived = false, DateTimeOffset CreatedAt = default, DateTimeOffset UpdatedAt = default);

public sealed record Ingredient(
    string Id,
    string Name,
    string Unit,
    string Group,
    decimal MinimumStock,
    IngredientStatus Status = IngredientStatus.Active,
    DateTimeOffset CreatedAt = default,
    DateTimeOffset UpdatedAt = default,
    string GroupId = "");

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

public static class RecipeCalculator
{
    private const string ProductVariantSeparator = "::";

    public static string ProductVariantTargetId(string productId, string optionValueId) => $"{productId}{ProductVariantSeparator}{optionValueId}";

    public static bool TryParseProductVariantTargetId(string targetId, out string productId, out string optionValueId)
    {
        var parts = targetId.Split(ProductVariantSeparator, 2, StringSplitOptions.None);
        if (parts.Length == 2 && parts[0].Length > 0 && parts[1].Length > 0)
        {
            productId = parts[0];
            optionValueId = parts[1];
            return true;
        }

        productId = "";
        optionValueId = "";
        return false;
    }

    public static IReadOnlyList<RecipeItem> ForOrderLine(IReadOnlyList<RecipeItem> recipes, OrderItem line) =>
        ForSelection(recipes, line.ProductId, line.Options.Select(option => option.ValueId));

    public static IReadOnlyList<RecipeItem> ForComboComponent(IReadOnlyList<RecipeItem> recipes, OrderItemComboComponent component) =>
        ForSelection(recipes, component.ProductId, component.Options.Select(option => option.ValueId));

    public static IReadOnlyList<RecipeItem> ForCartSelection(IReadOnlyList<RecipeItem> recipes, string productId, IReadOnlyList<CartSelectedOption> options) =>
        ForSelection(recipes, productId, options.Select(option => option.ValueId));

    private static IReadOnlyList<RecipeItem> ForSelection(IReadOnlyList<RecipeItem> recipes, string productId, IEnumerable<string> selectedOptionValueIds)
    {
        var selectedVariantTargets = selectedOptionValueIds
            .Select(optionValueId => ProductVariantTargetId(productId, optionValueId))
            .ToHashSet(StringComparer.Ordinal);
        var variantRecipes = recipes
            .Where(recipe => recipe.TargetType == RecipeTargetType.ProductVariant && selectedVariantTargets.Contains(recipe.TargetId))
            .ToList();
        return variantRecipes.Count > 0
            ? variantRecipes
            : [.. recipes.Where(recipe => recipe.TargetType == RecipeTargetType.Product && recipe.TargetId == productId)];
    }
}

public sealed record GrossMarginSummary(decimal Revenue, decimal CostOfGoods, decimal GrossProfit, bool IsReliable = true, string ReliabilityMessage = "")
{
    public decimal MarginPercent => Revenue == 0m ? 0m : decimal.Round(GrossProfit / Revenue * 100m, 2);
}

public interface IInventoryStore
{
    Task<IReadOnlyList<IngredientGroup>> IngredientGroupsAsync(bool includeArchived = false, CancellationToken cancellationToken = default);
    Task SaveIngredientGroupAsync(IngredientGroup group, CancellationToken cancellationToken = default);
    Task ArchiveIngredientGroupAsync(string id, CancellationToken cancellationToken = default);
    Task RestoreIngredientGroupAsync(string id, CancellationToken cancellationToken = default);
    Task DeleteIngredientGroupAsync(string id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Ingredient>> IngredientsAsync(bool includeInactive = false, CancellationToken cancellationToken = default);
    Task SaveIngredientAsync(Ingredient ingredient, CancellationToken cancellationToken = default);
    Task ArchiveIngredientAsync(string id, CancellationToken cancellationToken = default);
    Task RestoreIngredientAsync(string id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Supplier>> SuppliersAsync(bool includeInactive = false, CancellationToken cancellationToken = default);
    Task SaveSupplierAsync(Supplier supplier, CancellationToken cancellationToken = default);
    Task ArchiveSupplierAsync(string id, CancellationToken cancellationToken = default);
    Task RestoreSupplierAsync(string id, CancellationToken cancellationToken = default);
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
    private readonly List<IngredientGroup> _ingredientGroups = [new("ingredient-group-default", "Chung")];
    private readonly List<Ingredient> _ingredients = [];
    private readonly List<Supplier> _suppliers = [];
    private readonly List<RecipeItem> _recipes = [];
    private readonly List<InventoryMovement> _movements = [];
    private readonly Dictionary<string, IReadOnlyList<InventoryMovement>> _saleSnapshots = new(StringComparer.Ordinal);

    public Task<IReadOnlyList<IngredientGroup>> IngredientGroupsAsync(bool includeArchived = false, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<IngredientGroup>>([.. _ingredientGroups.Where(g => includeArchived || !g.IsArchived).OrderBy(g => g.SortOrder).ThenBy(g => g.Name)]);
    public Task SaveIngredientGroupAsync(IngredientGroup group, CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.Now;
        var clean = group with { Id = string.IsNullOrWhiteSpace(group.Id) ? Guid.NewGuid().ToString("N") : group.Id, Name = Clean(group.Name), CreatedAt = group.CreatedAt == default ? now : group.CreatedAt, UpdatedAt = now };
        if (string.IsNullOrWhiteSpace(clean.Name)) throw new InvalidOperationException("Nhập tên nhóm nguyên liệu.");
        if (_ingredientGroups.Any(g => g.Id != clean.Id && string.Equals(Clean(g.Name), clean.Name, StringComparison.CurrentCultureIgnoreCase))) throw new InvalidOperationException("Tên nhóm nguyên liệu đã tồn tại.");
        var index = _ingredientGroups.FindIndex(g => g.Id == clean.Id); if (index >= 0) _ingredientGroups[index] = clean; else _ingredientGroups.Add(clean);
        return Task.CompletedTask;
    }
    public Task ArchiveIngredientGroupAsync(string id, CancellationToken cancellationToken = default) { var i = _ingredientGroups.FindIndex(g => g.Id == id); if (i >= 0) _ingredientGroups[i] = _ingredientGroups[i] with { IsArchived = true, UpdatedAt = DateTimeOffset.Now }; return Task.CompletedTask; }
    public Task RestoreIngredientGroupAsync(string id, CancellationToken cancellationToken = default) { var i = _ingredientGroups.FindIndex(g => g.Id == id); if (i >= 0) _ingredientGroups[i] = _ingredientGroups[i] with { IsArchived = false, UpdatedAt = DateTimeOffset.Now }; return Task.CompletedTask; }
    public Task DeleteIngredientGroupAsync(string id, CancellationToken cancellationToken = default)
    {
        if (_ingredients.Any(x => x.GroupId == id)) throw new InvalidOperationException("Không thể xóa nhóm đang có nguyên liệu.");
        var group = _ingredientGroups.FirstOrDefault(g => g.Id == id);
        if (group is not null && !group.IsArchived) throw new InvalidOperationException("Chỉ xóa được nhóm đã lưu trữ.");
        _ingredientGroups.RemoveAll(g => g.Id == id); return Task.CompletedTask;
    }
    public Task<IReadOnlyList<Ingredient>> IngredientsAsync(bool includeInactive = false, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Ingredient>>([.. _ingredients.Where(i => includeInactive || i.Status == IngredientStatus.Active).OrderBy(i => i.Name)]);
    public Task SaveIngredientAsync(Ingredient ingredient, CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.Now;
        var clean = ingredient with { Id = string.IsNullOrWhiteSpace(ingredient.Id) ? Guid.NewGuid().ToString("N") : ingredient.Id, Name = Clean(ingredient.Name), Unit = Clean(ingredient.Unit), Group = Clean(ingredient.Group), CreatedAt = ingredient.CreatedAt == default ? now : ingredient.CreatedAt, UpdatedAt = now };
        var group = _ingredientGroups.FirstOrDefault(g => g.Id == clean.GroupId) ?? _ingredientGroups.FirstOrDefault(g => string.Equals(g.Name, clean.Group, StringComparison.CurrentCultureIgnoreCase)) ?? (clean.Group.Length == 0 ? _ingredientGroups.FirstOrDefault(g => !g.IsArchived) : null);
        if (group is null && clean.Group.Length > 0) { group = new IngredientGroup(Guid.NewGuid().ToString("N"), clean.Group, _ingredientGroups.Count); _ingredientGroups.Add(group); }
        if (group is null || group.IsArchived) throw new InvalidOperationException("Chọn nhóm nguyên liệu đang hoạt động.");
        clean = clean with { Group = group.Name, GroupId = group.Id };
        if (string.IsNullOrWhiteSpace(clean.Name) || string.IsNullOrWhiteSpace(clean.Unit)) throw new InvalidOperationException("Nhập tên nguyên liệu và đơn vị tính.");
        if (clean.MinimumStock < 0) throw new InvalidOperationException("Tồn tối thiểu không được âm.");
        var index = _ingredients.FindIndex(i => i.Id == clean.Id);
        if (index >= 0) _ingredients[index] = clean; else _ingredients.Add(clean);
        return Task.CompletedTask;
    }
    public Task ArchiveIngredientAsync(string id, CancellationToken cancellationToken = default) { var i = _ingredients.FindIndex(x => x.Id == id); if (i >= 0) _ingredients[i] = _ingredients[i] with { Status = IngredientStatus.Inactive, UpdatedAt = DateTimeOffset.Now }; return Task.CompletedTask; }
    public Task RestoreIngredientAsync(string id, CancellationToken cancellationToken = default) { var i = _ingredients.FindIndex(x => x.Id == id); if (i >= 0) _ingredients[i] = _ingredients[i] with { Status = IngredientStatus.Active, UpdatedAt = DateTimeOffset.Now }; return Task.CompletedTask; }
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
        var i = _suppliers.FindIndex(s => s.Id == id);
        if (i >= 0) _suppliers[i] = _suppliers[i] with { IsActive = false, UpdatedAt = DateTimeOffset.Now };
        return Task.CompletedTask;
    }
    public Task RestoreSupplierAsync(string id, CancellationToken cancellationToken = default) { var i = _suppliers.FindIndex(x => x.Id == id); if (i >= 0) _suppliers[i] = _suppliers[i] with { IsActive = true, UpdatedAt = DateTimeOffset.Now }; return Task.CompletedTask; }
    public Task<IReadOnlyList<RecipeItem>> RecipesAsync(RecipeTargetType? targetType = null, string? targetId = null, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<RecipeItem>>([.. _recipes.Where(r => (!targetType.HasValue || r.TargetType == targetType) && (string.IsNullOrWhiteSpace(targetId) || r.TargetId == targetId))]);
    public Task SaveRecipeAsync(RecipeItem item, CancellationToken cancellationToken = default)
    {
        if (item.Quantity <= 0) throw new InvalidOperationException("Định lượng công thức phải lớn hơn 0.");
        if (_recipes.Any(recipe => recipe.Id != item.Id && recipe.TargetType == item.TargetType && recipe.TargetId == item.TargetId && recipe.IngredientId == item.IngredientId))
            throw new InvalidOperationException("Công thức này đã có nguyên liệu đã chọn.");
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
        if (!_saleSnapshots.TryGetValue(order.Code, out var pending))
        {
            var built = new List<InventoryMovement>();
            for (var lineIndex = 0; lineIndex < order.Items.Count; lineIndex++)
            {
                var line = order.Items[lineIndex];
                if (line.IsCombo)
                {
                    for (var componentIndex = 0; componentIndex < line.ComboComponents.Count; componentIndex++)
                    {
                        var component = line.ComboComponents[componentIndex];
                        foreach (var recipe in RecipeCalculator.ForComboComponent(_recipes, component))
                            AddPending(recipe, line, $"Bán {line.Name} · {component.ProductName}",
                                $"line:{lineIndex}:combo:{componentIndex}:{component.ProductId}:{recipe.TargetType}:{recipe.TargetId}");
                    }
                    continue;
                }

                foreach (var recipe in RecipeCalculator.ForOrderLine(_recipes, line))
                    AddPending(recipe, line, $"Bán {line.Name}", $"line:{lineIndex}:{line.ProductId}:{recipe.TargetType}:{recipe.TargetId}");
            }

            if (settings.AllowNegativeStock) InventorySaleApproval.RequireForShortage(order, built, OnHand);
            else if (built.GroupBy(movement => movement.IngredientId)
                .Any(group => OnHand(group.Key) + group.Sum(movement => movement.QuantityDelta) < 0m))
                throw new InvalidOperationException("Tồn kho không đủ.");
            pending = built;
            _saleSnapshots[order.Code] = pending;

            void AddPending(RecipeItem recipe, OrderItem line, string reason, string keyPart)
            {
                var ingredient = _ingredients.FirstOrDefault(item => item.Id == recipe.IngredientId);
                if (ingredient?.Status != IngredientStatus.Active) throw new InvalidOperationException("Công thức có nguyên liệu không còn hoạt động.");
                var auditedReason = line.InventoryOverride is null
                    ? reason
                    : $"{reason} · Bán vượt tồn {line.InventoryOverride.Id} · duyệt bởi {line.InventoryOverride.ApproverName}";
                built.Add(new InventoryMovement(Guid.NewGuid().ToString("N"), recipe.IngredientId, InventoryMovementType.Sale,
                    -recipe.Quantity * line.Quantity, AverageCost(recipe.IngredientId), auditedReason, order.Code, null,
                    order.CashierId ?? "system", order.WorkSessionId, $"stock-sale:{order.Code}:{keyPart}:{recipe.IngredientId}", DateTimeOffset.Now));
            }
        }

        foreach (var movement in pending)
            await AddMovementAsync(movement, settings.AllowNegativeStock, cancellationToken);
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
        var revenue = paid.Sum(o => o.NetSalesExcludingVat); // VAT included in the price is not revenue
        var sales = _movements.Where(movement => refs.Contains(movement.ReferenceId ?? "") && movement.Type == InventoryMovementType.Sale).ToList();
        var reliable = paid.All(order => sales.Any(movement => movement.ReferenceId == order.Code))
            && sales.All(CostIsKnown);
        return Task.FromResult(new GrossMarginSummary(revenue, cost, revenue - cost, reliable, reliable ? "" : "Thiếu snapshot công thức hoặc đơn giá nguyên liệu."));

        bool CostIsKnown(InventoryMovement sale) => sale.UnitCost > 0m || _movements.Any(movement =>
            movement.IngredientId == sale.IngredientId && movement.Type == InventoryMovementType.Receive
            && movement.CreatedAt <= sale.CreatedAt);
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
    private static string Clean(string value) => string.Join(' ', (value ?? string.Empty).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
