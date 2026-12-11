using System.Collections.Immutable;
using System.Globalization;
using Pos.Core;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record InventoryChoiceItem(string Id, string Label);

public sealed partial record InventoryGroupRow(
    string Id,
    string Name,
    int SortOrder,
    bool IsArchived,
    int IngredientCount,
    bool CanMoveUp,
    bool CanMoveDown,
    string StatusLabel,
    IngredientGroup Group);

public sealed partial record InventoryIngredientRow(
    string Id,
    string Name,
    string Unit,
    string GroupName,
    string GroupId,
    decimal OnHand,
    string OnHandFormatted,
    string MinimumFormatted,
    string AverageCostFormatted,
    bool IsLowStock,
    bool IsInactive,
    string StatusLabel,
    Ingredient Ingredient);

public sealed partial record InventoryMovementRow(
    string Id,
    string IngredientName,
    string TypeLabel,
    string QuantityDeltaFormatted,
    string UnitCostFormatted,
    string Reason,
    string ReferenceDisplay,
    string SupplierName,
    string CreatedAtFormatted);

public sealed partial record InventorySupplierRow(
    string Id,
    string Name,
    string Phone,
    string Email,
    string Address,
    string Note,
    bool IsActive,
    string StatusLabel,
    Supplier Supplier);

public sealed partial record InventoryRecipeDraftRow(
    string IngredientId,
    string IngredientName,
    string Unit,
    decimal Quantity,
    string QuantityFormatted);

public sealed partial record InventoryRecipeSavedRow(
    string Id,
    string IngredientId,
    string IngredientName,
    string Unit,
    decimal Quantity,
    string QuantityFormatted,
    RecipeItem Recipe);

public sealed partial record InventoryRecipeGroupRow(
    string Key,
    RecipeTargetType TargetType,
    string TargetId,
    string TargetTypeLabel,
    string Label,
    string IngredientsSummary,
    IImmutableList<RecipeItem> Items);

public sealed partial record InventoryAvailabilityRow(
    string ProductId,
    string ProductName,
    ProductStockState State,
    string StateLabel,
    string Message);

[ReactiveBindable]
public sealed partial class InventoryManagementModel
{
    public const int SectionIngredients = 0;
    public const int SectionMovements = 1;
    public const int SectionPurchasing = 2;
    public const int SectionRecipes = 3;
    public const int SectionSuppliers = 4;
    public const int SectionGroups = 5;
    public const int SectionMargin = 6;
    public const int PageSize = 12;

    private readonly IInventoryStore _inventory;
    private readonly IProductStore _products;
    private readonly IOptionGroupStore _optionGroups;
    private readonly IProductOptionAssignmentStore _assignments;
    private readonly IOrderStore _orders;
    private readonly ISettingsStore _settings;
    private readonly IPosSession _auth;

    private FeatureToggleSettings _features = new();
    private IReadOnlyList<Product> _rawProducts = [];
    private IReadOnlyList<MenuOptionGroup> _rawOptionGroups = [];
    private IReadOnlyList<ProductOptionAssignment> _rawAssignments = [];
    private IReadOnlyList<IngredientGroup> _rawGroups = [];
    private IReadOnlyList<Ingredient> _rawAllIngredients = [];
    private IReadOnlyList<Ingredient> _rawActiveIngredients = [];
    private IReadOnlyList<IngredientStock> _rawStock = [];
    private IReadOnlyList<InventoryMovement> _rawMovements = [];
    private IReadOnlyList<Supplier> _rawSuppliers = [];
    private IReadOnlyList<RecipeItem> _rawRecipes = [];
    private IReadOnlyList<ProductAvailability> _rawAvailability = [];

    private readonly List<InventoryRecipeDraftRow> _recipeDrafts = [];
    private string _editingGroupId = string.Empty;
    private string _editingIngredientId = string.Empty;
    private string _editingSupplierId = string.Empty;
    private string _editingRecipeId = string.Empty;
    private string _movementIdempotencyKey = Guid.NewGuid().ToString("N");
    private string _purchaseIdempotencyKey = Guid.NewGuid().ToString("N");

    private int _section = SectionIngredients;
    private string _ingredientSearch = string.Empty;
    private string _ingredientGroupFilter = "all";
    private string _ingredientStatusFilter = "active";
    private int _ingredientPage = 1;

    private string _movementSearch = string.Empty;
    private string _movementTypeFilter = "all";
    private string _movementIngredientFilter = string.Empty;
    private int _movementPage = 1;

    private string _supplierSearch = string.Empty;
    private string _supplierStatusFilter = "all";
    private int _supplierPage = 1;

    private string _recipeSearch = string.Empty;
    private string _recipeTypeFilter = "all";
    private string _recipeIngredientFilter = string.Empty;
    private int _recipePage = 1;

    public InventoryManagementModel(
        IInventoryStore inventory,
        IProductStore products,
        IOptionGroupStore optionGroups,
        IProductOptionAssignmentStore assignments,
        IOrderStore orders,
        ISettingsStore settings,
        IPosSession auth)
    {
        _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
        _products = products ?? throw new ArgumentNullException(nameof(products));
        _optionGroups = optionGroups ?? throw new ArgumentNullException(nameof(optionGroups));
        _assignments = assignments ?? throw new ArgumentNullException(nameof(assignments));
        _orders = orders ?? throw new ArgumentNullException(nameof(orders));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _auth = auth ?? throw new ArgumentNullException(nameof(auth));
    }

    public IState<bool> IsBusy => State<bool>.Value(this, () => false);
    public IState<bool> InventoryEnabled => State<bool>.Value(this, () => true);
    public IState<int> SelectedSection => State<int>.Value(this, () => SectionIngredients);
    public IState<string> FeedbackMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> FeedbackIsError => State<bool>.Value(this, () => false);

    // Summary counters
    public IState<int> ActiveIngredientCount => State<int>.Value(this, () => 0);
    public IState<int> LowStockCount => State<int>.Value(this, () => 0);
    public IState<int> ActiveSupplierCount => State<int>.Value(this, () => 0);
    public IState<int> RecipeGroupCount => State<int>.Value(this, () => 0);

    // Lists & Choices
    [Value] public IState<IImmutableList<InventoryGroupRow>> Groups => State.Value(this, () => (IImmutableList<InventoryGroupRow>)ImmutableList<InventoryGroupRow>.Empty);
    [Value] public IState<IImmutableList<InventoryChoiceItem>> ActiveGroupChoices => State.Value(this, () => (IImmutableList<InventoryChoiceItem>)ImmutableList<InventoryChoiceItem>.Empty);
    [Value] public IState<IImmutableList<InventoryChoiceItem>> FilterGroupChoices => State.Value(this, () => (IImmutableList<InventoryChoiceItem>)ImmutableList<InventoryChoiceItem>.Empty);
    [Value] public IState<IImmutableList<InventoryIngredientRow>> Ingredients => State.Value(this, () => (IImmutableList<InventoryIngredientRow>)ImmutableList<InventoryIngredientRow>.Empty);
    [Value] public IState<IImmutableList<InventoryChoiceItem>> ActiveIngredientChoices => State.Value(this, () => (IImmutableList<InventoryChoiceItem>)ImmutableList<InventoryChoiceItem>.Empty);
    [Value] public IState<IImmutableList<InventoryChoiceItem>> AllIngredientChoices => State.Value(this, () => (IImmutableList<InventoryChoiceItem>)ImmutableList<InventoryChoiceItem>.Empty);
    [Value] public IState<IImmutableList<InventoryMovementRow>> Movements => State.Value(this, () => (IImmutableList<InventoryMovementRow>)ImmutableList<InventoryMovementRow>.Empty);
    [Value] public IState<IImmutableList<InventoryMovementRow>> RecentPurchases => State.Value(this, () => (IImmutableList<InventoryMovementRow>)ImmutableList<InventoryMovementRow>.Empty);
    [Value] public IState<IImmutableList<InventorySupplierRow>> Suppliers => State.Value(this, () => (IImmutableList<InventorySupplierRow>)ImmutableList<InventorySupplierRow>.Empty);
    [Value] public IState<IImmutableList<InventoryChoiceItem>> ActiveSupplierChoices => State.Value(this, () => (IImmutableList<InventoryChoiceItem>)ImmutableList<InventoryChoiceItem>.Empty);
    [Value] public IState<IImmutableList<InventoryChoiceItem>> RecipeProductChoices => State.Value(this, () => (IImmutableList<InventoryChoiceItem>)ImmutableList<InventoryChoiceItem>.Empty);
    [Value] public IState<IImmutableList<InventoryChoiceItem>> RecipeVariantChoices => State.Value(this, () => (IImmutableList<InventoryChoiceItem>)ImmutableList<InventoryChoiceItem>.Empty);
    [Value] public IState<IImmutableList<InventoryRecipeDraftRow>> RecipeDrafts => State.Value(this, () => (IImmutableList<InventoryRecipeDraftRow>)ImmutableList<InventoryRecipeDraftRow>.Empty);
    [Value] public IState<IImmutableList<InventoryRecipeSavedRow>> SelectedSavedRecipes => State.Value(this, () => (IImmutableList<InventoryRecipeSavedRow>)ImmutableList<InventoryRecipeSavedRow>.Empty);
    [Value] public IState<IImmutableList<InventoryRecipeGroupRow>> RecipeGroups => State.Value(this, () => (IImmutableList<InventoryRecipeGroupRow>)ImmutableList<InventoryRecipeGroupRow>.Empty);
    [Value] public IState<IImmutableList<InventoryAvailabilityRow>> Availability => State.Value(this, () => (IImmutableList<InventoryAvailabilityRow>)ImmutableList<InventoryAvailabilityRow>.Empty);

    // Paging texts
    public IState<string> IngredientCountSummary => State<string>.Value(this, () => "0 nguyên liệu");
    public IState<string> IngredientPageText => State<string>.Value(this, () => "1 / 1");
    public IState<bool> CanIngredientPrev => State<bool>.Value(this, () => false);
    public IState<bool> CanIngredientNext => State<bool>.Value(this, () => false);

    public IState<string> MovementCountSummary => State<string>.Value(this, () => "0 phiếu");
    public IState<string> MovementPageText => State<string>.Value(this, () => "1 / 1");
    public IState<bool> CanMovementPrev => State<bool>.Value(this, () => false);
    public IState<bool> CanMovementNext => State<bool>.Value(this, () => false);

    public IState<string> SupplierCountSummary => State<string>.Value(this, () => "0 nhà cung cấp");
    public IState<string> SupplierPageText => State<string>.Value(this, () => "1 / 1");
    public IState<bool> CanSupplierPrev => State<bool>.Value(this, () => false);
    public IState<bool> CanSupplierNext => State<bool>.Value(this, () => false);

    public IState<string> RecipeCountSummary => State<string>.Value(this, () => "0 công thức");
    public IState<string> RecipePageText => State<string>.Value(this, () => "1 / 1");
    public IState<bool> CanRecipePrev => State<bool>.Value(this, () => false);
    public IState<bool> CanRecipeNext => State<bool>.Value(this, () => false);

    // Group editor
    public IState<string> GroupNameInput => State<string>.Value(this, () => string.Empty);
    public IState<bool> IsEditingGroup => State<bool>.Value(this, () => false);
    public IState<string> GroupSaveButtonText => State<string>.Value(this, () => "Tạo nhóm");

    // Ingredient editor
    public IState<string> IngredientNameInput => State<string>.Value(this, () => string.Empty);
    public IState<string> IngredientUnitInput => State<string>.Value(this, () => "ml");
    public IState<string> IngredientGroupInput => State<string>.Value(this, () => string.Empty);
    public IState<string> IngredientMinInput => State<string>.Value(this, () => "0");
    public IState<bool> IsEditingIngredient => State<bool>.Value(this, () => false);
    public IState<string> IngredientSaveButtonText => State<string>.Value(this, () => "Tạo nguyên liệu");

    // Movement editor
    public IState<string> MovementTypeInput => State<string>.Value(this, () => nameof(InventoryMovementType.Issue));
    public IState<string> MovementIngredientInput => State<string>.Value(this, () => string.Empty);
    public IState<string> MovementQuantityInput => State<string>.Value(this, () => "0");
    public IState<string> MovementReasonInput => State<string>.Value(this, () => string.Empty);
    public IState<string> MovementIngredientError => State<string>.Value(this, () => string.Empty);
    public IState<string> MovementQuantityError => State<string>.Value(this, () => string.Empty);
    public IState<string> MovementReasonError => State<string>.Value(this, () => string.Empty);

    // Purchasing editor
    public IState<string> PurchaseSupplierInput => State<string>.Value(this, () => string.Empty);
    public IState<string> PurchaseIngredientInput => State<string>.Value(this, () => string.Empty);
    public IState<string> PurchaseQuantityInput => State<string>.Value(this, () => "0");
    public IState<string> PurchaseUnitCostInput => State<string>.Value(this, () => "0");
    public IState<string> PurchaseReferenceDisplay => State<string>.Value(this, () => NewPurchaseReference());
    public IState<string> PurchaseTotalFormatted => State<string>.Value(this, () => Money.Format(0m));
    public IState<string> PurchaseSupplierError => State<string>.Value(this, () => string.Empty);
    public IState<string> PurchaseIngredientError => State<string>.Value(this, () => string.Empty);
    public IState<string> PurchaseQuantityError => State<string>.Value(this, () => string.Empty);
    public IState<string> PurchaseUnitCostError => State<string>.Value(this, () => string.Empty);

    // Recipe editor
    public IState<string> RecipeTargetTypeInput => State<string>.Value(this, () => nameof(RecipeTargetType.Product));
    public IState<bool> IsVariantRecipe => State<bool>.Value(this, () => false);
    public IState<string> RecipeProductInput => State<string>.Value(this, () => string.Empty);
    public IState<string> RecipeVariantValueInput => State<string>.Value(this, () => string.Empty);
    public IState<string> RecipeIngredientInput => State<string>.Value(this, () => string.Empty);
    public IState<string> RecipeQuantityInput => State<string>.Value(this, () => "0");
    public IState<bool> IsEditingRecipeLine => State<bool>.Value(this, () => false);
    public IState<string> RecipeTargetError => State<string>.Value(this, () => string.Empty);
    public IState<string> RecipeVariantError => State<string>.Value(this, () => string.Empty);
    public IState<string> RecipeIngredientError => State<string>.Value(this, () => string.Empty);
    public IState<string> RecipeQuantityError => State<string>.Value(this, () => string.Empty);
    public IState<string> SelectedRecipeTargetLabel => State<string>.Value(this, () => "Chưa chọn món");

    // Supplier editor
    public IState<string> SupplierNameInput => State<string>.Value(this, () => string.Empty);
    public IState<string> SupplierPhoneInput => State<string>.Value(this, () => string.Empty);
    public IState<string> SupplierEmailInput => State<string>.Value(this, () => string.Empty);
    public IState<string> SupplierAddressInput => State<string>.Value(this, () => string.Empty);
    public IState<string> SupplierNoteInput => State<string>.Value(this, () => string.Empty);
    public IState<bool> IsEditingSupplier => State<bool>.Value(this, () => false);
    public IState<string> SupplierSaveButtonText => State<string>.Value(this, () => "Thêm nhà cung cấp");

    // Gross Margin
    public IState<string> MarginFromInput => State<string>.Value(this, () => DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    public IState<string> MarginToInput => State<string>.Value(this, () => DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    public IState<string> MarginRevenueFormatted => State<string>.Value(this, () => Money.Format(0m));
    public IState<string> MarginCogsFormatted => State<string>.Value(this, () => Money.Format(0m));
    public IState<string> MarginProfitFormatted => State<string>.Value(this, () => Money.Format(0m));
    public IState<string> MarginPercentFormatted => State<string>.Value(this, () => "0%");
    public IState<bool> MarginIsReliable => State<bool>.Value(this, () => true);
    public IState<string> MarginReliabilityMessage => State<string>.Value(this, () => string.Empty);

    public async ValueTask InitializeAsync(CancellationToken ct = default)
    {
        await ReloadAsync(ct);
    }

    public async ValueTask SelectSectionAsync(int section, CancellationToken ct = default)
    {
        _section = Math.Clamp(section, SectionIngredients, SectionMargin);
        await SelectedSection.SetAsync(_section, ct);
    }

    public async ValueTask ReloadAsync(CancellationToken ct = default)
    {
        if (await IsBusy) return;
        await IsBusy.SetAsync(true, ct);
        try
        {
            _features = await _settings.GetFeatureToggleSettingsAsync().ConfigureAwait(false);
            await InventoryEnabled.SetAsync(_features.InventoryEnabled, ct);

            _rawProducts = await _products.SellableAsync().ConfigureAwait(false);
            _rawOptionGroups = await _optionGroups.AllAsync().ConfigureAwait(false);
            _rawAssignments = await _assignments.AllAsync().ConfigureAwait(false);
            _rawGroups = await _inventory.IngredientGroupsAsync(includeArchived: true, ct).ConfigureAwait(false);
            _rawAllIngredients = await _inventory.IngredientsAsync(includeInactive: true, ct).ConfigureAwait(false);
            _rawActiveIngredients = [.. _rawAllIngredients.Where(i => i.Status == IngredientStatus.Active)];
            _rawStock = await _inventory.StockAsync(ct).ConfigureAwait(false);
            _rawMovements = await _inventory.MovementsAsync(limit: 500, cancellationToken: ct).ConfigureAwait(false);
            _rawSuppliers = await _inventory.SuppliersAsync(includeInactive: true, ct).ConfigureAwait(false);
            _rawRecipes = await _inventory.RecipesAsync(cancellationToken: ct).ConfigureAwait(false);
            _rawAvailability = await _inventory.AvailabilityAsync(_rawProducts, ct).ConfigureAwait(false);

            await SyncDefaultSelectionsAsync(ct);
            await RefreshViewAsync(ct);
            await RefreshMarginCoreAsync(ct);
        }
        catch (Exception ex)
        {
            await SetFeedbackAsync(ex.Message, isError: true, ct);
        }
        finally
        {
            await IsBusy.SetAsync(false, ct);
        }
    }

    private async Task SyncDefaultSelectionsAsync(CancellationToken ct)
    {
        var activeGroupIds = _rawGroups.Where(g => !g.IsArchived).OrderBy(g => g.SortOrder).ThenBy(g => g.Name).Select(g => g.Id).ToList();
        var currentGroup = await IngredientGroupInput ?? string.Empty;
        if (!activeGroupIds.Contains(currentGroup, StringComparer.Ordinal))
            await IngredientGroupInput.UpdateAsync(_ => activeGroupIds.FirstOrDefault() ?? string.Empty, ct);

        var activeIngredientIds = _rawActiveIngredients.Select(i => i.Id).ToList();
        var currentMovIng = await MovementIngredientInput ?? string.Empty;
        if (!activeIngredientIds.Contains(currentMovIng, StringComparer.Ordinal))
            await MovementIngredientInput.UpdateAsync(_ => activeIngredientIds.FirstOrDefault() ?? string.Empty, ct);

        var currentPurIng = await PurchaseIngredientInput ?? string.Empty;
        if (!activeIngredientIds.Contains(currentPurIng, StringComparer.Ordinal))
            await PurchaseIngredientInput.UpdateAsync(_ => activeIngredientIds.FirstOrDefault() ?? string.Empty, ct);

        var currentRecIng = await RecipeIngredientInput ?? string.Empty;
        if (!activeIngredientIds.Contains(currentRecIng, StringComparer.Ordinal))
            await RecipeIngredientInput.UpdateAsync(_ => activeIngredientIds.FirstOrDefault() ?? string.Empty, ct);

        var activeSupplierIds = _rawSuppliers.Where(s => s.IsActive).Select(s => s.Id).ToList();
        var currentPurSup = await PurchaseSupplierInput ?? string.Empty;
        if (!activeSupplierIds.Contains(currentPurSup, StringComparer.Ordinal))
            await PurchaseSupplierInput.UpdateAsync(_ => activeSupplierIds.FirstOrDefault() ?? string.Empty, ct);

        var productIds = _rawProducts.Select(p => p.Id).ToList();
        var currentProd = await RecipeProductInput ?? string.Empty;
        if (!productIds.Contains(currentProd, StringComparer.Ordinal))
            await RecipeProductInput.UpdateAsync(_ => productIds.FirstOrDefault() ?? string.Empty, ct);

        await SyncVariantChoicesAsync(ct);
    }

    private async Task SyncVariantChoicesAsync(CancellationToken ct)
    {
        var productId = await RecipeProductInput ?? string.Empty;
        var targets = BuildVariantTargets(productId);
        await RecipeVariantChoices.UpdateAsync(_ => targets.ToImmutableList(), ct);
        var currentVar = await RecipeVariantValueInput ?? string.Empty;
        if (!targets.Any(t => t.Id == currentVar))
            await RecipeVariantValueInput.UpdateAsync(_ => targets.FirstOrDefault()?.Id ?? string.Empty, ct);
    }

    private IReadOnlyList<InventoryChoiceItem> BuildVariantTargets(string productId)
    {
        return
        [
            .. _rawAssignments
                .Where(a => a.ProductId == productId)
                .OrderBy(a => a.SortOrder)
                .SelectMany(a => _rawOptionGroups.Where(g => g.Id == a.OptionGroupId)
                    .SelectMany(g => g.Values.OrderBy(v => v.SortOrder)
                        .Select(v => new InventoryChoiceItem(v.Id, $"{g.Label}: {v.Label}"))))
        ];
    }

    private async Task RefreshViewAsync(CancellationToken ct)
    {
        var activeGroups = _rawGroups.Where(g => !g.IsArchived).OrderBy(g => g.SortOrder).ThenBy(g => g.Name).ToList();
        var orderedGroups = _rawGroups.OrderBy(g => g.SortOrder).ThenBy(g => g.Name).ToList();

        var groupRows = orderedGroups.Select(g =>
        {
            var activeIdx = activeGroups.FindIndex(a => a.Id == g.Id);
            var count = _rawAllIngredients.Count(i => i.GroupId == g.Id);
            return new InventoryGroupRow(
                g.Id,
                g.Name,
                g.SortOrder,
                g.IsArchived,
                count,
                !g.IsArchived && activeIdx > 0,
                !g.IsArchived && activeIdx >= 0 && activeIdx < activeGroups.Count - 1,
                g.IsArchived ? "Lưu trữ" : "Hoạt động",
                g);
        }).ToImmutableList();

        await Groups.UpdateAsync(_ => groupRows, ct);
        await ActiveGroupChoices.UpdateAsync(_ => activeGroups.Select(g => new InventoryChoiceItem(g.Id, g.Name)).ToImmutableList(), ct);
        await FilterGroupChoices.UpdateAsync(_ =>
            new[] { new InventoryChoiceItem("all", "Tất cả nhóm") }
                .Concat(orderedGroups.Select(g => new InventoryChoiceItem(g.Id, g.Name)))
                .ToImmutableList(), ct);

        await ActiveIngredientChoices.UpdateAsync(_ => _rawActiveIngredients.Select(i => new InventoryChoiceItem(i.Id, $"{i.Name} ({i.Unit})")).ToImmutableList(), ct);
        await AllIngredientChoices.UpdateAsync(_ =>
            new[] { new InventoryChoiceItem(string.Empty, "Tất cả nguyên liệu") }
                .Concat(_rawAllIngredients.Select(i => new InventoryChoiceItem(i.Id, i.Name)))
                .ToImmutableList(), ct);
        await ActiveSupplierChoices.UpdateAsync(_ => _rawSuppliers.Where(s => s.IsActive).Select(s => new InventoryChoiceItem(s.Id, s.Name)).ToImmutableList(), ct);
        await RecipeProductChoices.UpdateAsync(_ => _rawProducts.Select(p => new InventoryChoiceItem(p.Id, p.Name)).ToImmutableList(), ct);

        // Filtered ingredients
        var filteredIng = _rawStock.Where(row =>
            Matches(_ingredientSearch, row.Ingredient.Name, row.Ingredient.Group, row.Ingredient.Unit) &&
            (_ingredientGroupFilter == "all" || row.Ingredient.GroupId == _ingredientGroupFilter) &&
            (_ingredientStatusFilter switch
            {
                "active" => row.Ingredient.Status == IngredientStatus.Active,
                "inactive" => row.Ingredient.Status == IngredientStatus.Inactive,
                "low" => row.Ingredient.Status == IngredientStatus.Active && row.OnHand <= row.Ingredient.MinimumStock,
                _ => true
            })).ToList();

        var ingPages = Math.Max(1, (int)Math.Ceiling(filteredIng.Count / (double)PageSize));
        _ingredientPage = Math.Clamp(_ingredientPage, 1, ingPages);
        var pagedIng = filteredIng.Skip((_ingredientPage - 1) * PageSize).Take(PageSize)
            .Select(r => new InventoryIngredientRow(
                r.Ingredient.Id,
                r.Ingredient.Name,
                r.Ingredient.Unit,
                r.Ingredient.Group,
                r.Ingredient.GroupId,
                r.OnHand,
                $"{r.OnHand:0.##} {r.Ingredient.Unit}",
                $"Tối thiểu: {r.Ingredient.MinimumStock:0.##} {r.Ingredient.Unit}",
                $"Giá vốn TB: {Money.Format(r.AverageCost)}",
                r.IsLowStock,
                r.Ingredient.Status == IngredientStatus.Inactive,
                r.Ingredient.Status == IngredientStatus.Inactive ? "Ngừng dùng" : r.IsLowStock ? "Sắp hết" : "Đủ tồn",
                r.Ingredient))
            .ToImmutableList();

        await Ingredients.UpdateAsync(_ => pagedIng, ct);
        await IngredientCountSummary.UpdateAsync(_ => $"{filteredIng.Count} nguyên liệu phù hợp", ct);
        await IngredientPageText.UpdateAsync(_ => $"{_ingredientPage} / {ingPages}", ct);
        await CanIngredientPrev.SetAsync(_ingredientPage > 1, ct);
        await CanIngredientNext.SetAsync(_ingredientPage < ingPages, ct);

        // Filtered movements
        var filteredMov = _rawMovements.Where(item =>
            Matches(_movementSearch, item.Reason, item.ReferenceId, IngredientName(item.IngredientId)) &&
            (_movementTypeFilter == "all" || item.Type.ToString() == _movementTypeFilter) &&
            (_movementIngredientFilter.Length == 0 || item.IngredientId == _movementIngredientFilter)).ToList();

        var movPages = Math.Max(1, (int)Math.Ceiling(filteredMov.Count / (double)PageSize));
        _movementPage = Math.Clamp(_movementPage, 1, movPages);
        var pagedMov = filteredMov.Skip((_movementPage - 1) * PageSize).Take(PageSize).Select(ToMovementRow).ToImmutableList();
        await Movements.UpdateAsync(_ => pagedMov, ct);
        await MovementCountSummary.UpdateAsync(_ => $"{filteredMov.Count} phiếu kho", ct);
        await MovementPageText.UpdateAsync(_ => $"{_movementPage} / {movPages}", ct);
        await CanMovementPrev.SetAsync(_movementPage > 1, ct);
        await CanMovementNext.SetAsync(_movementPage < movPages, ct);

        var recentPurchases = _rawMovements.Where(m => m.Type == InventoryMovementType.Receive).Take(5).Select(ToMovementRow).ToImmutableList();
        await RecentPurchases.UpdateAsync(_ => recentPurchases, ct);

        // Filtered suppliers
        var filteredSup = _rawSuppliers.Where(item =>
            Matches(_supplierSearch, item.Name, item.Phone, item.Email) &&
            (_supplierStatusFilter == "all" || (_supplierStatusFilter == "active") == item.IsActive)).ToList();

        var supPages = Math.Max(1, (int)Math.Ceiling(filteredSup.Count / (double)PageSize));
        _supplierPage = Math.Clamp(_supplierPage, 1, supPages);
        var pagedSup = filteredSup.Skip((_supplierPage - 1) * PageSize).Take(PageSize)
            .Select(s => new InventorySupplierRow(s.Id, s.Name, s.Phone, s.Email, s.Address, s.Note, s.IsActive, s.IsActive ? "Hoạt động" : "Lưu trữ", s))
            .ToImmutableList();
        await Suppliers.UpdateAsync(_ => pagedSup, ct);
        await SupplierCountSummary.UpdateAsync(_ => $"{filteredSup.Count} nhà cung cấp", ct);
        await SupplierPageText.UpdateAsync(_ => $"{_supplierPage} / {supPages}", ct);
        await CanSupplierPrev.SetAsync(_supplierPage > 1, ct);
        await CanSupplierNext.SetAsync(_supplierPage < supPages, ct);

        // Recipes & selected target
        await RefreshRecipeTargetViewAsync(ct);

        var filteredRecipes = _rawRecipes
            .GroupBy(item => (item.TargetType, item.TargetId))
            .Select(group =>
            {
                var items = group.OrderBy(i => IngredientName(i.IngredientId)).ToImmutableList();
                var label = RecipeTargetName(group.First());
                var summary = string.Join(", ", items.Select(i => $"{IngredientName(i.IngredientId)} ({i.Quantity:0.##} {IngredientUnit(i.IngredientId)})"));
                var typeLabel = group.Key.TargetType == RecipeTargetType.ProductVariant ? "Biến thể" : "Món";
                return new InventoryRecipeGroupRow($"{group.Key.TargetType}:{group.Key.TargetId}", group.Key.TargetType, group.Key.TargetId, typeLabel, label, summary, items);
            })
            .Where(group =>
                Matches(_recipeSearch, group.Label, group.IngredientsSummary) &&
                (_recipeTypeFilter == "all" || group.TargetType.ToString() == _recipeTypeFilter) &&
                (_recipeIngredientFilter.Length == 0 || group.Items.Any(i => i.IngredientId == _recipeIngredientFilter)))
            .OrderBy(group => group.Label)
            .ToList();

        var recPages = Math.Max(1, (int)Math.Ceiling(filteredRecipes.Count / (double)PageSize));
        _recipePage = Math.Clamp(_recipePage, 1, recPages);
        await RecipeGroups.UpdateAsync(_ => filteredRecipes.Skip((_recipePage - 1) * PageSize).Take(PageSize).ToImmutableList(), ct);
        await RecipeCountSummary.UpdateAsync(_ => $"{filteredRecipes.Count} công thức", ct);
        await RecipePageText.UpdateAsync(_ => $"{_recipePage} / {recPages}", ct);
        await CanRecipePrev.SetAsync(_recipePage > 1, ct);
        await CanRecipeNext.SetAsync(_recipePage < recPages, ct);

        // Product availability
        var availRows = _rawAvailability.Select(a => new InventoryAvailabilityRow(
            a.ProductId,
            ProductName(a.ProductId),
            a.State,
            a.State switch
            {
                ProductStockState.OutOfStock => "Hết món",
                ProductStockState.LowStock => "Sắp hết",
                ProductStockState.Available => "Đủ hàng",
                _ => "Không theo dõi"
            },
            a.Message)).ToImmutableList();
        await Availability.UpdateAsync(_ => availRows, ct);

        // Header KPIs
        await ActiveIngredientCount.SetAsync(_rawActiveIngredients.Count, ct);
        await LowStockCount.SetAsync(_rawStock.Count(r => r.Ingredient.Status == IngredientStatus.Active && r.IsLowStock), ct);
        await ActiveSupplierCount.SetAsync(_rawSuppliers.Count(s => s.IsActive), ct);
        await RecipeGroupCount.SetAsync(filteredRecipes.Count, ct);
    }

    private async Task RefreshRecipeTargetViewAsync(CancellationToken ct)
    {
        var targetTypeText = await RecipeTargetTypeInput ?? nameof(RecipeTargetType.Product);
        var isVariant = targetTypeText == nameof(RecipeTargetType.ProductVariant);
        await IsVariantRecipe.SetAsync(isVariant, ct);

        var productId = await RecipeProductInput ?? string.Empty;
        var variantId = await RecipeVariantValueInput ?? string.Empty;
        var targetId = isVariant ? RecipeCalculator.ProductVariantTargetId(productId, variantId) : productId;

        var saved = _rawRecipes
            .Where(item => item.TargetType.ToString() == targetTypeText && item.TargetId == targetId)
            .OrderBy(item => IngredientName(item.IngredientId))
            .Select(item => new InventoryRecipeSavedRow(
                item.Id,
                item.IngredientId,
                IngredientName(item.IngredientId),
                IngredientUnit(item.IngredientId),
                item.Quantity,
                $"{item.Quantity:0.##} {IngredientUnit(item.IngredientId)}",
                item))
            .ToImmutableList();

        await SelectedSavedRecipes.UpdateAsync(_ => saved, ct);
        await RecipeDrafts.UpdateAsync(_ => _recipeDrafts.ToImmutableList(), ct);

        var targetLabel = isVariant
            ? $"{ProductName(productId)} · {BuildVariantTargets(productId).FirstOrDefault(t => t.Id == variantId)?.Label ?? "Chưa chọn biến thể"}"
            : ProductName(productId);
        await SelectedRecipeTargetLabel.UpdateAsync(_ => string.IsNullOrWhiteSpace(targetLabel) ? "Chưa chọn món" : targetLabel, ct);
    }

    // Filters
    public async ValueTask ApplyIngredientFiltersAsync(string search, string groupId, string status, CancellationToken ct = default)
    {
        _ingredientSearch = search ?? string.Empty;
        _ingredientGroupFilter = string.IsNullOrWhiteSpace(groupId) ? "all" : groupId;
        _ingredientStatusFilter = string.IsNullOrWhiteSpace(status) ? "active" : status;
        _ingredientPage = 1;
        await RefreshViewAsync(ct);
    }

    public async ValueTask ClearIngredientFiltersAsync(CancellationToken ct = default)
    {
        _ingredientSearch = string.Empty;
        _ingredientGroupFilter = "all";
        _ingredientStatusFilter = "active";
        _ingredientPage = 1;
        await RefreshViewAsync(ct);
    }

    public async ValueTask PreviousIngredientPageAsync(CancellationToken ct = default)
    {
        if (_ingredientPage > 1) { _ingredientPage--; await RefreshViewAsync(ct); }
    }

    public async ValueTask NextIngredientPageAsync(CancellationToken ct = default)
    {
        _ingredientPage++;
        await RefreshViewAsync(ct);
    }

    public async ValueTask ApplyMovementFiltersAsync(string search, string type, string ingredientId, CancellationToken ct = default)
    {
        _movementSearch = search ?? string.Empty;
        _movementTypeFilter = string.IsNullOrWhiteSpace(type) ? "all" : type;
        _movementIngredientFilter = ingredientId ?? string.Empty;
        _movementPage = 1;
        await RefreshViewAsync(ct);
    }

    public async ValueTask PreviousMovementPageAsync(CancellationToken ct = default)
    {
        if (_movementPage > 1) { _movementPage--; await RefreshViewAsync(ct); }
    }

    public async ValueTask NextMovementPageAsync(CancellationToken ct = default)
    {
        _movementPage++;
        await RefreshViewAsync(ct);
    }

    public async ValueTask ApplySupplierFiltersAsync(string search, string status, CancellationToken ct = default)
    {
        _supplierSearch = search ?? string.Empty;
        _supplierStatusFilter = string.IsNullOrWhiteSpace(status) ? "all" : status;
        _supplierPage = 1;
        await RefreshViewAsync(ct);
    }

    public async ValueTask PreviousSupplierPageAsync(CancellationToken ct = default)
    {
        if (_supplierPage > 1) { _supplierPage--; await RefreshViewAsync(ct); }
    }

    public async ValueTask NextSupplierPageAsync(CancellationToken ct = default)
    {
        _supplierPage++;
        await RefreshViewAsync(ct);
    }

    public async ValueTask ApplyRecipeFiltersAsync(string search, string type, string ingredientId, CancellationToken ct = default)
    {
        _recipeSearch = search ?? string.Empty;
        _recipeTypeFilter = string.IsNullOrWhiteSpace(type) ? "all" : type;
        _recipeIngredientFilter = ingredientId ?? string.Empty;
        _recipePage = 1;
        await RefreshViewAsync(ct);
    }

    // Ingredient Groups CRUD
    public async ValueTask EditGroupAsync(InventoryGroupRow row, CancellationToken ct = default)
    {
        _editingGroupId = row.Id;
        await GroupNameInput.UpdateAsync(_ => row.Name, ct);
        await IsEditingGroup.SetAsync(true, ct);
        await GroupSaveButtonText.UpdateAsync(_ => "Lưu nhóm", ct);
    }

    public async ValueTask ResetGroupEditorAsync(CancellationToken ct = default)
    {
        _editingGroupId = string.Empty;
        await GroupNameInput.UpdateAsync(_ => string.Empty, ct);
        await IsEditingGroup.SetAsync(false, ct);
        await GroupSaveButtonText.UpdateAsync(_ => "Tạo nhóm", ct);
    }

    public async ValueTask SaveGroupAsync(CancellationToken ct = default)
    {
        try
        {
            var name = (await GroupNameInput ?? string.Empty).Trim();
            var existing = _rawGroups.FirstOrDefault(g => g.Id == _editingGroupId);
            var activeCount = _rawGroups.Count(g => !g.IsArchived);
            var sortOrder = existing?.SortOrder ?? activeCount;
            await _inventory.SaveIngredientGroupAsync(
                new IngredientGroup(_editingGroupId, name, sortOrder, existing?.IsArchived ?? false, existing?.CreatedAt ?? default), ct)
                .ConfigureAwait(false);
            await ResetGroupEditorAsync(ct);
            await ReloadAsync(ct);
            await SetFeedbackAsync("Đã lưu nhóm nguyên liệu.", isError: false, ct);
        }
        catch (Exception ex)
        {
            await SetFeedbackAsync(ex.Message, isError: true, ct);
        }
    }

    public async ValueTask MoveGroupUpAsync(InventoryGroupRow row, CancellationToken ct = default)
        => await MoveGroupAsync(row.Id, -1, ct);

    public async ValueTask MoveGroupDownAsync(InventoryGroupRow row, CancellationToken ct = default)
        => await MoveGroupAsync(row.Id, 1, ct);

    private async Task MoveGroupAsync(string id, int delta, CancellationToken ct)
    {
        try
        {
            var ordered = _rawGroups.Where(g => !g.IsArchived).OrderBy(g => g.SortOrder).ThenBy(g => g.Name).ToList();
            var index = ordered.FindIndex(g => g.Id == id);
            var next = Math.Clamp(index + delta, 0, Math.Max(0, ordered.Count - 1));
            if (index < 0 || index == next) return;
            (ordered[index], ordered[next]) = (ordered[next], ordered[index]);
            for (var position = 0; position < ordered.Count; position++)
                await _inventory.SaveIngredientGroupAsync(ordered[position] with { SortOrder = position }, ct).ConfigureAwait(false);
            await ReloadAsync(ct);
            await SetFeedbackAsync("Đã cập nhật thứ tự nhóm nguyên liệu.", isError: false, ct);
        }
        catch (Exception ex)
        {
            await SetFeedbackAsync(ex.Message, isError: true, ct);
        }
    }

    public async ValueTask ArchiveGroupAsync(InventoryGroupRow row, CancellationToken ct = default)
    {
        try
        {
            await _inventory.ArchiveIngredientGroupAsync(row.Id, ct).ConfigureAwait(false);
            await ReloadAsync(ct);
            await SetFeedbackAsync("Đã lưu trữ nhóm nguyên liệu.", isError: false, ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    public async ValueTask RestoreGroupAsync(InventoryGroupRow row, CancellationToken ct = default)
    {
        try
        {
            await _inventory.RestoreIngredientGroupAsync(row.Id, ct).ConfigureAwait(false);
            await ReloadAsync(ct);
            await SetFeedbackAsync("Đã khôi phục nhóm nguyên liệu.", isError: false, ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    public async ValueTask DeleteGroupAsync(InventoryGroupRow row, CancellationToken ct = default)
    {
        try
        {
            await _inventory.DeleteIngredientGroupAsync(row.Id, ct).ConfigureAwait(false);
            await ReloadAsync(ct);
            await SetFeedbackAsync("Đã xóa nhóm nguyên liệu.", isError: false, ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    // Ingredients CRUD
    public async ValueTask EditIngredientAsync(InventoryIngredientRow row, CancellationToken ct = default)
    {
        _editingIngredientId = row.Id;
        await IngredientNameInput.UpdateAsync(_ => row.Name, ct);
        await IngredientUnitInput.UpdateAsync(_ => row.Unit, ct);
        await IngredientGroupInput.UpdateAsync(_ => row.GroupId, ct);
        await IngredientMinInput.UpdateAsync(_ => row.Ingredient.MinimumStock.ToString("0.##", CultureInfo.InvariantCulture), ct);
        await IsEditingIngredient.SetAsync(true, ct);
        await IngredientSaveButtonText.UpdateAsync(_ => "Lưu nguyên liệu", ct);
    }

    public async ValueTask ResetIngredientEditorAsync(CancellationToken ct = default)
    {
        _editingIngredientId = string.Empty;
        await IngredientNameInput.UpdateAsync(_ => string.Empty, ct);
        await IngredientUnitInput.UpdateAsync(_ => "ml", ct);
        await IngredientMinInput.UpdateAsync(_ => "0", ct);
        var defaultGroup = _rawGroups.Where(g => !g.IsArchived).OrderBy(g => g.SortOrder).ThenBy(g => g.Name).FirstOrDefault()?.Id ?? string.Empty;
        await IngredientGroupInput.UpdateAsync(_ => defaultGroup, ct);
        await IsEditingIngredient.SetAsync(false, ct);
        await IngredientSaveButtonText.UpdateAsync(_ => "Tạo nguyên liệu", ct);
    }

    public async ValueTask SaveIngredientAsync(CancellationToken ct = default)
    {
        try
        {
            var minText = await IngredientMinInput ?? "0";
            if (!decimal.TryParse(minText, CultureInfo.InvariantCulture, out var min) && !decimal.TryParse(minText, out min))
                throw new InvalidOperationException("Tồn tối thiểu không hợp lệ.");
            var name = await IngredientNameInput ?? string.Empty;
            var unit = await IngredientUnitInput ?? "ml";
            var groupId = await IngredientGroupInput ?? string.Empty;
            var existing = _rawAllIngredients.FirstOrDefault(i => i.Id == _editingIngredientId);
            var group = _rawGroups.FirstOrDefault(g => g.Id == groupId && !g.IsArchived)
                ?? _rawGroups.Where(g => !g.IsArchived).OrderBy(g => g.SortOrder).ThenBy(g => g.Name).FirstOrDefault()
                ?? throw new InvalidOperationException("Chọn nhóm nguyên liệu đang hoạt động.");

            await _inventory.SaveIngredientAsync(new Ingredient(
                _editingIngredientId,
                name,
                unit,
                group.Name,
                min,
                existing?.Status ?? IngredientStatus.Active,
                existing?.CreatedAt ?? default,
                existing?.UpdatedAt ?? default,
                group.Id), ct).ConfigureAwait(false);

            await ResetIngredientEditorAsync(ct);
            await ReloadAsync(ct);
            await SetFeedbackAsync("Đã lưu nguyên liệu.", isError: false, ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    public async ValueTask ArchiveIngredientAsync(InventoryIngredientRow row, CancellationToken ct = default)
    {
        try
        {
            await _inventory.ArchiveIngredientAsync(row.Id, ct).ConfigureAwait(false);
            await ReloadAsync(ct);
            await SetFeedbackAsync("Đã lưu trữ nguyên liệu.", isError: false, ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    public async ValueTask RestoreIngredientAsync(InventoryIngredientRow row, CancellationToken ct = default)
    {
        try
        {
            await _inventory.RestoreIngredientAsync(row.Id, ct).ConfigureAwait(false);
            await ReloadAsync(ct);
            await SetFeedbackAsync("Đã khôi phục nguyên liệu.", isError: false, ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    // Movements
    public async ValueTask SaveMovementAsync(CancellationToken ct = default)
    {
        await MovementIngredientError.UpdateAsync(_ => string.Empty, ct);
        await MovementQuantityError.UpdateAsync(_ => string.Empty, ct);
        await MovementReasonError.UpdateAsync(_ => string.Empty, ct);

        var ingredientId = await MovementIngredientInput ?? string.Empty;
        var typeText = await MovementTypeInput ?? nameof(InventoryMovementType.Issue);
        var qtyText = await MovementQuantityInput ?? string.Empty;
        var reason = (await MovementReasonInput ?? string.Empty).Trim();

        var hasError = false;
        if (!_rawActiveIngredients.Any(i => i.Id == ingredientId))
        {
            await MovementIngredientError.UpdateAsync(_ => "Chọn nguyên liệu.", ct);
            hasError = true;
        }
        if (!Enum.TryParse<InventoryMovementType>(typeText, out var type)
            || type is InventoryMovementType.Receive or InventoryMovementType.Sale or InventoryMovementType.Reversal)
        {
            await SetFeedbackAsync("Loại phiếu kho không hợp lệ.", isError: true, ct);
            return;
        }
        if ((!decimal.TryParse(qtyText, CultureInfo.InvariantCulture, out var entered) && !decimal.TryParse(qtyText, out entered))
            || (type != InventoryMovementType.Adjust && entered < 0m))
        {
            await MovementQuantityError.UpdateAsync(_ => "Nhập số lượng hợp lệ.", ct);
            hasError = true;
        }
        if (string.IsNullOrWhiteSpace(reason))
        {
            await MovementReasonError.UpdateAsync(_ => "Nhập lý do biến động kho.", ct);
            hasError = true;
        }
        if (hasError) return;

        try
        {
            var current = _rawStock.FirstOrDefault(r => r.Ingredient.Id == ingredientId)?.OnHand ?? 0m;
            var delta = type switch
            {
                InventoryMovementType.Issue => -entered,
                InventoryMovementType.Count => entered - current,
                _ => entered
            };
            await _inventory.AddMovementAsync(
                new InventoryMovement(
                    string.Empty,
                    ingredientId,
                    type,
                    delta,
                    0m,
                    reason,
                    Guid.NewGuid().ToString("N"),
                    null,
                    _auth.User?.Id ?? "system",
                    _auth.WorkSession?.Id,
                    _movementIdempotencyKey,
                    DateTimeOffset.Now),
                _features.AllowNegativeStock,
                ct).ConfigureAwait(false);

            _movementIdempotencyKey = Guid.NewGuid().ToString("N");
            await MovementQuantityInput.UpdateAsync(_ => "0", ct);
            await MovementReasonInput.UpdateAsync(_ => string.Empty, ct);
            await ReloadAsync(ct);
            await SetFeedbackAsync(type == InventoryMovementType.Count ? "Đã lưu phiếu kiểm kê và chênh lệch." : "Đã lưu phiếu kho.", isError: false, ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    // Purchasing
    public async ValueTask UpdatePurchaseTotalAsync(CancellationToken ct = default)
    {
        var qtyText = await PurchaseQuantityInput ?? "0";
        var costText = await PurchaseUnitCostInput ?? "0";
        var total = (decimal.TryParse(qtyText, CultureInfo.InvariantCulture, out var qty) || decimal.TryParse(qtyText, out qty))
            && (decimal.TryParse(costText, CultureInfo.InvariantCulture, out var cost) || decimal.TryParse(costText, out cost))
            ? Money.Format(qty * cost)
            : Money.Format(0m);
        await PurchaseTotalFormatted.UpdateAsync(_ => total, ct);
    }

    public async ValueTask ReceiveStockAsync(CancellationToken ct = default)
    {
        await PurchaseSupplierError.UpdateAsync(_ => string.Empty, ct);
        await PurchaseIngredientError.UpdateAsync(_ => string.Empty, ct);
        await PurchaseQuantityError.UpdateAsync(_ => string.Empty, ct);
        await PurchaseUnitCostError.UpdateAsync(_ => string.Empty, ct);

        var supplierId = await PurchaseSupplierInput ?? string.Empty;
        var ingredientId = await PurchaseIngredientInput ?? string.Empty;
        var qtyText = await PurchaseQuantityInput ?? string.Empty;
        var costText = await PurchaseUnitCostInput ?? string.Empty;
        var referenceId = await PurchaseReferenceDisplay ?? NewPurchaseReference();

        var hasError = false;
        if (!_rawSuppliers.Any(s => s.Id == supplierId && s.IsActive))
        {
            await PurchaseSupplierError.UpdateAsync(_ => "Chọn nhà cung cấp đang hoạt động.", ct);
            hasError = true;
        }
        if (!_rawActiveIngredients.Any(i => i.Id == ingredientId))
        {
            await PurchaseIngredientError.UpdateAsync(_ => "Chọn nguyên liệu.", ct);
            hasError = true;
        }
        if ((!decimal.TryParse(qtyText, CultureInfo.InvariantCulture, out var qty) && !decimal.TryParse(qtyText, out qty)) || qty <= 0m)
        {
            await PurchaseQuantityError.UpdateAsync(_ => "Nhập số lượng lớn hơn 0.", ct);
            hasError = true;
        }
        if ((!decimal.TryParse(costText, CultureInfo.InvariantCulture, out var cost) && !decimal.TryParse(costText, out cost)) || cost < 0m)
        {
            await PurchaseUnitCostError.UpdateAsync(_ => "Nhập đơn giá hợp lệ, không nhỏ hơn 0.", ct);
            hasError = true;
        }
        if (hasError) return;

        try
        {
            await _inventory.AddMovementAsync(
                new InventoryMovement(
                    string.Empty,
                    ingredientId,
                    InventoryMovementType.Receive,
                    qty,
                    cost,
                    "Phiếu nhập hàng",
                    referenceId,
                    supplierId,
                    _auth.User?.Id ?? "system",
                    _auth.WorkSession?.Id,
                    _purchaseIdempotencyKey,
                    DateTimeOffset.Now),
                _features.AllowNegativeStock,
                ct).ConfigureAwait(false);

            _purchaseIdempotencyKey = Guid.NewGuid().ToString("N");
            await PurchaseReferenceDisplay.UpdateAsync(_ => NewPurchaseReference(), ct);
            await PurchaseQuantityInput.UpdateAsync(_ => "0", ct);
            await PurchaseTotalFormatted.UpdateAsync(_ => Money.Format(0m), ct);
            await ReloadAsync(ct);
            await SetFeedbackAsync($"Đã nhập hàng và tăng tồn kho. Mã phiếu: {referenceId}.", isError: false, ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    // Suppliers CRUD
    public async ValueTask EditSupplierAsync(InventorySupplierRow row, CancellationToken ct = default)
    {
        _editingSupplierId = row.Id;
        await SupplierNameInput.UpdateAsync(_ => row.Name, ct);
        await SupplierPhoneInput.UpdateAsync(_ => row.Phone, ct);
        await SupplierEmailInput.UpdateAsync(_ => row.Email, ct);
        await SupplierAddressInput.UpdateAsync(_ => row.Address, ct);
        await SupplierNoteInput.UpdateAsync(_ => row.Note, ct);
        await IsEditingSupplier.SetAsync(true, ct);
        await SupplierSaveButtonText.UpdateAsync(_ => "Lưu nhà cung cấp", ct);
    }

    public async ValueTask ResetSupplierEditorAsync(CancellationToken ct = default)
    {
        _editingSupplierId = string.Empty;
        await SupplierNameInput.UpdateAsync(_ => string.Empty, ct);
        await SupplierPhoneInput.UpdateAsync(_ => string.Empty, ct);
        await SupplierEmailInput.UpdateAsync(_ => string.Empty, ct);
        await SupplierAddressInput.UpdateAsync(_ => string.Empty, ct);
        await SupplierNoteInput.UpdateAsync(_ => string.Empty, ct);
        await IsEditingSupplier.SetAsync(false, ct);
        await SupplierSaveButtonText.UpdateAsync(_ => "Thêm nhà cung cấp", ct);
    }

    public async ValueTask SaveSupplierAsync(CancellationToken ct = default)
    {
        try
        {
            var existing = _rawSuppliers.FirstOrDefault(s => s.Id == _editingSupplierId);
            await _inventory.SaveSupplierAsync(new Supplier(
                _editingSupplierId,
                await SupplierNameInput ?? string.Empty,
                await SupplierPhoneInput ?? string.Empty,
                await SupplierEmailInput ?? string.Empty,
                await SupplierAddressInput ?? string.Empty,
                await SupplierNoteInput ?? string.Empty,
                existing?.IsActive ?? true,
                existing?.CreatedAt ?? default), ct).ConfigureAwait(false);

            await ResetSupplierEditorAsync(ct);
            await ReloadAsync(ct);
            await SetFeedbackAsync("Đã lưu nhà cung cấp.", isError: false, ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    public async ValueTask ArchiveSupplierAsync(InventorySupplierRow row, CancellationToken ct = default)
    {
        try
        {
            await _inventory.ArchiveSupplierAsync(row.Id, ct).ConfigureAwait(false);
            await ReloadAsync(ct);
            await SetFeedbackAsync("Đã lưu trữ nhà cung cấp.", isError: false, ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    public async ValueTask RestoreSupplierAsync(InventorySupplierRow row, CancellationToken ct = default)
    {
        try
        {
            await _inventory.RestoreSupplierAsync(row.Id, ct).ConfigureAwait(false);
            await ReloadAsync(ct);
            await SetFeedbackAsync("Đã khôi phục nhà cung cấp.", isError: false, ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    // Recipes
    public async ValueTask SelectRecipeTargetAsync(string targetType, string productId, string variantValueId, CancellationToken ct = default)
    {
        _recipeDrafts.Clear();
        await CancelRecipeLineEditAsync(ct);
        await RecipeTargetTypeInput.UpdateAsync(_ => targetType, ct);
        await RecipeProductInput.UpdateAsync(_ => productId, ct);
        await SyncVariantChoicesAsync(ct);
        if (!string.IsNullOrEmpty(variantValueId))
            await RecipeVariantValueInput.UpdateAsync(_ => variantValueId, ct);
        await RefreshRecipeTargetViewAsync(ct);
    }

    public async ValueTask AddOrUpdateRecipeAsync(CancellationToken ct = default)
    {
        await RecipeTargetError.UpdateAsync(_ => string.Empty, ct);
        await RecipeVariantError.UpdateAsync(_ => string.Empty, ct);
        await RecipeIngredientError.UpdateAsync(_ => string.Empty, ct);
        await RecipeQuantityError.UpdateAsync(_ => string.Empty, ct);

        var targetTypeText = await RecipeTargetTypeInput ?? nameof(RecipeTargetType.Product);
        var productId = await RecipeProductInput ?? string.Empty;
        var variantId = await RecipeVariantValueInput ?? string.Empty;
        var ingredientId = await RecipeIngredientInput ?? string.Empty;
        var qtyText = await RecipeQuantityInput ?? string.Empty;
        var isVariant = targetTypeText == nameof(RecipeTargetType.ProductVariant);

        var hasError = false;
        if (productId.Length == 0)
        {
            await RecipeTargetError.UpdateAsync(_ => "Chọn món.", ct);
            hasError = true;
        }
        if (isVariant && variantId.Length == 0)
        {
            await RecipeVariantError.UpdateAsync(_ => "Chọn size/biến thể.", ct);
            hasError = true;
        }
        if (ingredientId.Length == 0)
        {
            await RecipeIngredientError.UpdateAsync(_ => "Chọn nguyên liệu.", ct);
            hasError = true;
        }
        if ((!decimal.TryParse(qtyText, CultureInfo.InvariantCulture, out var quantity) && !decimal.TryParse(qtyText, out quantity)) || quantity <= 0m)
        {
            await RecipeQuantityError.UpdateAsync(_ => "Nhập định lượng lớn hơn 0.", ct);
            hasError = true;
        }
        if (hasError) return;

        if (!Enum.TryParse<RecipeTargetType>(targetTypeText, out var targetType))
        {
            await RecipeTargetError.UpdateAsync(_ => "Loại công thức không hợp lệ.", ct);
            return;
        }

        var targetId = isVariant ? RecipeCalculator.ProductVariantTargetId(productId, variantId) : productId;

        if (_editingRecipeId.Length > 0)
        {
            try
            {
                await _inventory.SaveRecipeAsync(new RecipeItem(_editingRecipeId, targetType, targetId, ingredientId, quantity), ct).ConfigureAwait(false);
                await CancelRecipeLineEditAsync(ct);
                await ReloadAsync(ct);
                await SetFeedbackAsync("Đã cập nhật định lượng công thức.", isError: false, ct);
            }
            catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
            return;
        }

        if (_rawRecipes.Any(i => i.TargetType == targetType && i.TargetId == targetId && i.IngredientId == ingredientId)
            || _recipeDrafts.Any(i => i.IngredientId == ingredientId))
        {
            await RecipeIngredientError.UpdateAsync(_ => "Nguyên liệu này đã có trong công thức.", ct);
            return;
        }

        _recipeDrafts.Add(new InventoryRecipeDraftRow(
            ingredientId,
            IngredientName(ingredientId),
            IngredientUnit(ingredientId),
            quantity,
            $"{quantity:0.##} {IngredientUnit(ingredientId)}"));
        await RecipeQuantityInput.UpdateAsync(_ => "0", ct);
        await RefreshRecipeTargetViewAsync(ct);
    }

    public async ValueTask RemoveRecipeDraftAsync(InventoryRecipeDraftRow draft, CancellationToken ct = default)
    {
        _recipeDrafts.RemoveAll(i => i.IngredientId == draft.IngredientId);
        await RefreshRecipeTargetViewAsync(ct);
    }

    public async ValueTask SaveRecipeDraftsAsync(CancellationToken ct = default)
    {
        try
        {
            if (_recipeDrafts.Count == 0)
                throw new InvalidOperationException("Thêm ít nhất một nguyên liệu trước khi lưu công thức.");
            var targetTypeText = await RecipeTargetTypeInput ?? nameof(RecipeTargetType.Product);
            if (!Enum.TryParse<RecipeTargetType>(targetTypeText, out var targetType))
                throw new InvalidOperationException("Loại công thức không hợp lệ.");
            var productId = await RecipeProductInput ?? string.Empty;
            var variantId = await RecipeVariantValueInput ?? string.Empty;
            var targetId = targetType == RecipeTargetType.ProductVariant ? RecipeCalculator.ProductVariantTargetId(productId, variantId) : productId;

            foreach (var draft in _recipeDrafts)
                await _inventory.SaveRecipeAsync(new RecipeItem(string.Empty, targetType, targetId, draft.IngredientId, draft.Quantity), ct).ConfigureAwait(false);

            _recipeDrafts.Clear();
            await ReloadAsync(ct);
            await SetFeedbackAsync("Đã lưu toàn bộ công thức món/biến thể.", isError: false, ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    public async ValueTask BeginEditRecipeLineAsync(InventoryRecipeSavedRow row, CancellationToken ct = default)
    {
        _editingRecipeId = row.Id;
        await RecipeIngredientInput.UpdateAsync(_ => row.IngredientId, ct);
        await RecipeQuantityInput.UpdateAsync(_ => row.Quantity.ToString("0.##", CultureInfo.InvariantCulture), ct);
        await IsEditingRecipeLine.SetAsync(true, ct);
    }

    public async ValueTask CancelRecipeLineEditAsync(CancellationToken ct = default)
    {
        _editingRecipeId = string.Empty;
        await RecipeQuantityInput.UpdateAsync(_ => "0", ct);
        await IsEditingRecipeLine.SetAsync(false, ct);
    }

    public async ValueTask EditRecipeGroupAsync(InventoryRecipeGroupRow group, CancellationToken ct = default)
    {
        _recipeDrafts.Clear();
        await CancelRecipeLineEditAsync(ct);
        await RecipeTargetTypeInput.UpdateAsync(_ => group.TargetType.ToString(), ct);
        if (group.TargetType == RecipeTargetType.ProductVariant && RecipeCalculator.TryParseProductVariantTargetId(group.TargetId, out var productId, out var variantId))
        {
            await RecipeProductInput.UpdateAsync(_ => productId, ct);
            await SyncVariantChoicesAsync(ct);
            await RecipeVariantValueInput.UpdateAsync(_ => variantId, ct);
        }
        else
        {
            await RecipeProductInput.UpdateAsync(_ => group.TargetId, ct);
            await SyncVariantChoicesAsync(ct);
        }
        await RefreshRecipeTargetViewAsync(ct);
    }

    public async ValueTask DeleteRecipeLineAsync(InventoryRecipeSavedRow row, CancellationToken ct = default)
    {
        try
        {
            await _inventory.DeleteRecipeAsync(row.Id, ct).ConfigureAwait(false);
            await CancelRecipeLineEditAsync(ct);
            await ReloadAsync(ct);
            await SetFeedbackAsync("Đã xóa nguyên liệu khỏi công thức; lịch sử movement không thay đổi.", isError: false, ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    public async ValueTask DeleteRecipeGroupAsync(InventoryRecipeGroupRow group, CancellationToken ct = default)
    {
        try
        {
            foreach (var item in group.Items)
                await _inventory.DeleteRecipeAsync(item.Id, ct).ConfigureAwait(false);
            await CancelRecipeLineEditAsync(ct);
            await ReloadAsync(ct);
            await SetFeedbackAsync($"Đã xóa toàn bộ công thức {group.Label}; lịch sử movement không thay đổi.", isError: false, ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    // Gross margin
    public async ValueTask LoadMarginAsync(CancellationToken ct = default)
    {
        try
        {
            await RefreshMarginCoreAsync(ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    private async Task RefreshMarginCoreAsync(CancellationToken ct)
    {
        var fromText = await MarginFromInput ?? string.Empty;
        var toText = await MarginToInput ?? string.Empty;
        if (!DateOnly.TryParse(fromText, CultureInfo.InvariantCulture, out var from)
            || !DateOnly.TryParse(toText, CultureInfo.InvariantCulture, out var to)
            || to < from
            || to.DayNumber - from.DayNumber > 366)
        {
            await SetFeedbackAsync("Khoảng ngày giá vốn không hợp lệ hoặc vượt 366 ngày.", isError: true, ct);
            return;
        }

        var orders = new List<Order>();
        for (var day = from; day <= to; day = day.AddDays(1))
            orders.AddRange(await _orders.ByDateAsync(day).ConfigureAwait(false));

        var summary = await _inventory.GrossMarginAsync(orders, ct).ConfigureAwait(false);
        await MarginRevenueFormatted.UpdateAsync(_ => Money.Format(summary.Revenue), ct);
        await MarginCogsFormatted.UpdateAsync(_ => Money.Format(summary.CostOfGoods), ct);
        await MarginProfitFormatted.UpdateAsync(_ => Money.Format(summary.GrossProfit), ct);
        await MarginPercentFormatted.UpdateAsync(_ => $"{summary.MarginPercent:0.##}%", ct);
        await MarginIsReliable.SetAsync(summary.IsReliable, ct);
        await MarginReliabilityMessage.UpdateAsync(_ => summary.ReliabilityMessage, ct);
    }

    private InventoryMovementRow ToMovementRow(InventoryMovement movement) => new(
        movement.Id,
        IngredientName(movement.IngredientId),
        MovementLabel(movement.Type),
        $"{movement.QuantityDelta:+0.##;-0.##;0} {IngredientUnit(movement.IngredientId)}",
        Money.Format(movement.UnitCost),
        movement.Reason,
        string.IsNullOrWhiteSpace(movement.ReferenceId) ? movement.Id : movement.ReferenceId,
        SupplierName(movement.SupplierId),
        movement.CreatedAt.ToLocalTime().ToString("dd/MM HH:mm", CultureInfo.InvariantCulture));

    private string ProductName(string id) => _rawProducts.FirstOrDefault(p => p.Id == id)?.Name ?? id;
    private string IngredientName(string id) => _rawAllIngredients.FirstOrDefault(i => i.Id == id)?.Name ?? id;
    private string IngredientUnit(string id) => _rawAllIngredients.FirstOrDefault(i => i.Id == id)?.Unit ?? string.Empty;
    private string SupplierName(string? id) => _rawSuppliers.FirstOrDefault(s => s.Id == id)?.Name ?? (string.IsNullOrWhiteSpace(id) ? "—" : id);
    private string RecipeTargetName(RecipeItem item)
    {
        if (item.TargetType == RecipeTargetType.Product) return ProductName(item.TargetId);
        if (item.TargetType == RecipeTargetType.ProductVariant && RecipeCalculator.TryParseProductVariantTargetId(item.TargetId, out var productId, out var variantId))
        {
            var variant = _rawOptionGroups.SelectMany(g => g.Values.Select(v => new InventoryChoiceItem(v.Id, $"{g.Label}: {v.Label}")))
                .FirstOrDefault(v => v.Id == variantId)?.Label ?? variantId;
            return $"{ProductName(productId)} · {variant}";
        }
        return item.TargetId;
    }

    private static bool Matches(string search, params string?[] values) =>
        string.IsNullOrWhiteSpace(search) || values.Any(v => v?.Contains(search.Trim(), StringComparison.CurrentCultureIgnoreCase) == true);

    private static string MovementLabel(InventoryMovementType type) => type switch
    {
        InventoryMovementType.Receive => "Nhập",
        InventoryMovementType.Issue => "Xuất",
        InventoryMovementType.Adjust => "Điều chỉnh",
        InventoryMovementType.Count => "Kiểm kê",
        InventoryMovementType.Sale => "Bán",
        _ => "Đảo"
    };

    private static string NewPurchaseReference() => $"PN-{DateTimeOffset.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}";

    private async Task SetFeedbackAsync(string message, bool isError, CancellationToken ct)
    {
        await FeedbackIsError.SetAsync(isError, ct);
        await FeedbackMessage.UpdateAsync(_ => message, ct);
    }
}
