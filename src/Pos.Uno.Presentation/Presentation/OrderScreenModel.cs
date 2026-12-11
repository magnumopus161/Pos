using System.Collections.Immutable;
using Pos.Core;
using Pos.Uno.Services;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record CategoryFilterItem(string Id, string Label);

public sealed partial record ProductTileItem(
    Product Product,
    string Id,
    string Name,
    string Category,
    string PriceFormatted,
    bool IsDisabled,
    bool HasOptions,
    string? ImageUri = null);

public sealed partial record ServiceLocationItem(
    string Key,
    string Label,
    SalesChannel Channel,
    DiningTable? Table = null,
    DiningArea? Area = null);

public sealed partial record ProductOptionGroupPrompt(
    MenuOptionGroup Group,
    IReadOnlyList<MenuOptionValue> Choices);

[ReactiveBindable]
public sealed partial class OrderScreenModel : IDisposable
{
    public const string AllCategoriesId = "all";
    public const string TakeawayLocationKey = "takeaway";
    public const string DineInLocationKey = "dinein";
    public const string DeliveryLocationKey = "delivery";

    private readonly CartMvuxBridge _cartBridge;
    private readonly IProductStore _products;
    private readonly ICategoryStore _categories;
    private readonly IOptionGroupStore _optionGroups;
    private readonly IProductOptionAssignmentStore _optionAssignments;
    private readonly ISettingsStore _settings;
    private readonly IDiningTableStore? _diningTables;
    private readonly ITableReservationClient? _tableReservations;
    private readonly ISalesOrderCodeIssuer? _orderCodes;
    private readonly ISalesBillWorkspace? _billWorkspace;
    private readonly NavigationCoordinator? _navigation;

    private IReadOnlyList<Product> _allProducts = [];
    private IReadOnlyList<MenuOptionGroup> _allOptionGroups = [];
    private IReadOnlyList<ProductOptionAssignment> _allAssignments = [];
    private IReadOnlyList<DiningArea> _diningAreas = [];
    private IReadOnlyList<DiningTable> _allTables = [];
    private FeatureToggleSettings _features = new();
    private bool? _hasTables;
    private string _searchQuery = string.Empty;
    private string _selectedCategoryId = AllCategoriesId;

    public OrderScreenModel(
        CartMvuxBridge cartBridge,
        IProductStore products,
        ICategoryStore categories,
        IOptionGroupStore optionGroups,
        IProductOptionAssignmentStore optionAssignments,
        ISettingsStore settings,
        IDiningTableStore? diningTables = null,
        ITableReservationClient? tableReservations = null,
        ISalesOrderCodeIssuer? orderCodes = null,
        ISalesBillWorkspace? billWorkspace = null,
        NavigationCoordinator? navigation = null)
    {
        _cartBridge = cartBridge ?? throw new ArgumentNullException(nameof(cartBridge));
        _products = products ?? throw new ArgumentNullException(nameof(products));
        _categories = categories ?? throw new ArgumentNullException(nameof(categories));
        _optionGroups = optionGroups ?? throw new ArgumentNullException(nameof(optionGroups));
        _optionAssignments = optionAssignments ?? throw new ArgumentNullException(nameof(optionAssignments));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _diningTables = diningTables;
        _tableReservations = tableReservations;
        _orderCodes = orderCodes;
        _billWorkspace = billWorkspace;
        _navigation = navigation;

        _cartBridge.SnapshotChanged += OnCartSnapshotChanged;
    }

    public IState<string> SearchQuery => State.Value(this, () => string.Empty);
    public IState<string> SelectedCategoryId => State.Value(this, () => AllCategoriesId);
    public IState<int> CatalogVersion => State.Value(this, () => 0);
    [Value]
    public IState<IImmutableList<ProductTileItem>> VisibleProducts => State.Value(this, () => (IImmutableList<ProductTileItem>)ImmutableList<ProductTileItem>.Empty);
    public IState<bool> HasNoVisibleProducts => State.Value(this, () => false);
    [Value]
    public IState<CartSnapshot> Cart => State.Value(this, () => _cartBridge.Current);
    [Value]
    public IState<IImmutableList<CategoryFilterItem>> Categories => State.Value(this, () => (IImmutableList<CategoryFilterItem>)ImmutableList.Create(new CategoryFilterItem(AllCategoriesId, "Tất cả")));
    [Value]
    public IState<IImmutableList<ServiceLocationItem>> ServiceLocations => State.Value(this, () => (IImmutableList<ServiceLocationItem>)ImmutableList<ServiceLocationItem>.Empty);
    public IState<string> SelectedServiceLocationKey => State.Value(this, () => ServiceLocationKeyFromCart(_cartBridge.Current));
    public IState<bool> ServiceModeReady => State.Value(this, () => false);
    public IState<bool> IsLoading => State.Value(this, () => true);
    public IState<string?> ErrorMessage => State.Value(this, () => (string?)null);
    public IState<string?> StatusMessage => State.Value(this, () => (string?)null);

    public IListFeed<ProductTileItem> FilteredProducts => Feed
        .Combine(SearchQuery, SelectedCategoryId, CatalogVersion)
        .Select(tuple => FilterProducts(tuple.Item1, tuple.Item2))
        .AsListFeed();

    public async ValueTask InitializeAsync(CancellationToken ct = default)
    {
        if (_allProducts.Count == 0)
        {
            await IsLoading.SetAsync(true, ct);
        }
        await ErrorMessage.UpdateAsync(_ => null, ct);
        try
        {
            _features = await _settings.GetFeatureToggleSettingsAsync();
            var vatPolicy = await _settings.GetVatPolicyAsync();
            if (_cartBridge.Cart.IsEmpty && _cartBridge.Cart.OpenBillId is null)
            {
                _cartBridge.SetVatPolicy(vatPolicy);
            }

            if (string.IsNullOrWhiteSpace(_cartBridge.Cart.OrderCode) && _orderCodes is not null)
            {
                _cartBridge.Cart.AssignOrderCode(await _orderCodes.NextCodeAsync());
            }

            _allProducts = await _products.AllAsync();
            var categories = await _categories.AllAsync();
            _allOptionGroups = await _optionGroups.AllAsync();
            _allAssignments = await _optionAssignments.AllAsync();

            var filterList = new List<CategoryFilterItem> { new(AllCategoriesId, "Tất cả") };
            filterList.AddRange(categories.Where(c => c.IsActive && !c.IsArchived).Select(c => new CategoryFilterItem(c.Id, c.Name)));
            await Categories.UpdateAsync(_ => filterList.ToImmutableList(), ct);

            await ReloadDiningTablesAsync(ct);
            _cartBridge.DefaultForNewCart(_hasTables);
            await ServiceModeReady.SetAsync(true, ct);
            await SelectedServiceLocationKey.SetAsync(ServiceLocationKeyFromCart(_cartBridge.Current), ct);
            await Cart.UpdateAsync(_ => _cartBridge.Refresh(), ct);

            var version = await CatalogVersion.Value(ct);
            await CatalogVersion.SetAsync(version + 1, ct);
            await IsLoading.SetAsync(false, ct);
            await PublishVisibleProductsAsync(ct);
        }
        catch (Exception ex)
        {
            _hasTables = null;
            await ServiceModeReady.SetAsync(true, ct);
            await ErrorMessage.SetAsync(ex.Message, ct);
        }
        finally
        {
            await IsLoading.SetAsync(false, ct);
        }
    }

    public async ValueTask SetSearchQueryAsync(string query, CancellationToken ct = default)
    {
        var normalized = query ?? string.Empty;
        if (string.Equals(_searchQuery, normalized, StringComparison.Ordinal)) return;
        _searchQuery = normalized;
        await SearchQuery.SetAsync(_searchQuery, ct);
        await PublishVisibleProductsAsync(ct);
    }

    public async ValueTask SetSelectedCategoryIdAsync(string? categoryId, CancellationToken ct = default)
    {
        var normalized = string.IsNullOrWhiteSpace(categoryId) ? AllCategoriesId : categoryId;
        if (string.Equals(_selectedCategoryId, normalized, StringComparison.Ordinal)) return;
        _selectedCategoryId = normalized;
        await SelectedCategoryId.SetAsync(_selectedCategoryId, ct);
        await PublishVisibleProductsAsync(ct);
    }

    private async Task PublishVisibleProductsAsync(CancellationToken ct)
    {
        var items = FilterProducts(_searchQuery, _selectedCategoryId);
        await VisibleProducts.UpdateAsync(_ => items, ct);
        await HasNoVisibleProducts.SetAsync(items.Count == 0, ct);
    }

    internal IReadOnlyList<ProductOptionGroupPrompt> GetOptionPromptsForProduct(string productId)
    {
        var groupIds = _allAssignments
            .Where(a => a.ProductId == productId)
            .OrderBy(a => a.SortOrder)
            .Select(a => a.OptionGroupId)
            .ToHashSet(StringComparer.Ordinal);

        return _allOptionGroups
            .Where(g => g.IsAvailable && !g.IsArchived && groupIds.Contains(g.Id))
            .OrderBy(g => g.SortOrder)
            .Select(g => new ProductOptionGroupPrompt(
                g,
                g.Values.Where(v => v.IsAvailable && !v.IsArchived).OrderBy(v => v.SortOrder).ToList()))
            .Where(p => p.Choices.Count > 0)
            .ToList();
    }

    internal async ValueTask AddDirectProductAsync(Product product, CancellationToken ct = default)
    {
        _cartBridge.AddProduct(product);
        await StatusMessage.UpdateAsync(_ => null, ct);
    }

    internal async ValueTask AddConfiguredProductAsync(
        Product product,
        IReadOnlyList<CartSelectedOption> options,
        string note,
        int quantity,
        CancellationToken ct = default)
    {
        _cartBridge.AddConfigured(product, options, note, quantity);
        await StatusMessage.UpdateAsync(_ => null, ct);
    }

    public ValueTask IncrementLineAsync(int index, CancellationToken ct = default)
    {
        _cartBridge.IncrementLine(index);
        return ValueTask.CompletedTask;
    }

    public ValueTask DecrementLineAsync(int index, CancellationToken ct = default)
    {
        _cartBridge.DecrementLine(index);
        return ValueTask.CompletedTask;
    }

    public ValueTask RemoveLineAsync(int index, CancellationToken ct = default)
    {
        _cartBridge.RemoveLine(index);
        return ValueTask.CompletedTask;
    }

    public async ValueTask ClearCartAsync(CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(_cartBridge.Cart.DiningTable?.TableId))
        {
            await TryReleaseCurrentTableAsync();
        }

        _cartBridge.Clear();
        var policy = await _settings.GetVatPolicyAsync();
        _cartBridge.SetVatPolicy(policy);
        _cartBridge.DefaultForNewCart(_hasTables);
        await ReloadDiningTablesAsync(ct);
        await SelectedServiceLocationKey.SetAsync(ServiceLocationKeyFromCart(_cartBridge.Current), ct);
        await StatusMessage.UpdateAsync(_ => null, ct);
    }

    public async ValueTask SelectServiceLocationAsync(string key, CancellationToken ct = default)
    {
        if (string.Equals(ServiceLocationKeyFromCart(_cartBridge.Current), key, StringComparison.Ordinal))
            return;

        await ErrorMessage.UpdateAsync(_ => null, ct);
        try
        {
            if (string.Equals(key, TakeawayLocationKey, StringComparison.Ordinal))
            {
                await ApplyNonTableModeAsync(SalesChannel.Takeaway, ct);
                return;
            }

            if (string.Equals(key, DineInLocationKey, StringComparison.Ordinal))
            {
                await ApplyNonTableModeAsync(SalesChannel.DineIn, ct);
                return;
            }

            if (!key.StartsWith("table:", StringComparison.Ordinal)) return;
            var tableId = key["table:".Length..];
            var table = _allTables.FirstOrDefault(t => t.Id == tableId);
            var area = table is null ? null : _diningAreas.FirstOrDefault(a => a.Id == table.AreaId);
            if (table is null || area is null) return;

            await SelectDiningTableAsync(table, area, ct);
        }
        catch (Exception ex)
        {
            await ReloadDiningTablesAsync(ct);
            await SelectedServiceLocationKey.SetAsync(ServiceLocationKeyFromCart(_cartBridge.Current), ct);
            await ErrorMessage.SetAsync(ex.Message, ct);
        }
    }

    private async Task ApplyNonTableModeAsync(SalesChannel target, CancellationToken ct)
    {
        var previousTableId = _cartBridge.Cart.DiningTable?.TableId;
        if (!string.IsNullOrWhiteSpace(previousTableId))
        {
            await ReleaseCurrentTableOrThrowAsync();
        }

        var change = _cartBridge.ApplyServiceMode(target);
        if (change.DroppedAdjustments.Count > 0)
        {
            var dropped = string.Join(", ", change.DroppedAdjustments.Select(x => x.Label).Distinct());
            await StatusMessage.SetAsync($"Đổi hình thức phục vụ đã bỏ: {dropped}.", ct);
        }

        if (!string.IsNullOrWhiteSpace(previousTableId))
            await ReloadDiningTablesAsync(ct);

        await SelectedServiceLocationKey.SetAsync(ServiceLocationKeyFromCart(_cartBridge.Current), ct);
    }

    private async Task SelectDiningTableAsync(DiningTable table, DiningArea area, CancellationToken ct)
    {
        var cart = _cartBridge.Cart;
        if (cart.SalesChannel == SalesChannel.Delivery) return;
        if (table.Status == DiningTableStatus.Disabled) return;

        var previousTableId = cart.DiningTable?.TableId;
        if (previousTableId == table.Id) return;
        if (_tableReservations is null)
            throw new InvalidOperationException("Chưa cấu hình giữ bàn.");
        if (table.UpdatedAt is null || table.Status != DiningTableStatus.Available)
            throw new InvalidOperationException("Bàn đã thay đổi. Tải lại danh sách bàn.");

        LanTableReservationResult result;
        Guid reservationId;
        if (!string.IsNullOrWhiteSpace(previousTableId))
        {
            var source = _allTables.FirstOrDefault(t => t.Id == previousTableId);
            if (source?.UpdatedAt is null || !Guid.TryParse(cart.DiningTable?.ReservationId, out reservationId))
                throw new InvalidOperationException("Không xác định được quyền giữ bàn.");
            result = await _tableReservations.MoveAsync(new(
                reservationId,
                source.Id,
                source.UpdatedAt.Value.ToString("O"),
                table.Id,
                table.UpdatedAt.Value.ToString("O")));
        }
        else
        {
            reservationId = Guid.NewGuid();
            result = await _tableReservations.ReserveAsync(new(
                reservationId,
                table.Id,
                table.UpdatedAt.Value.ToString("O")));
        }

        if (result.Outcome is not (LanTableReservationOutcome.Applied or LanTableReservationOutcome.Replayed)
            || result.TableId != table.Id)
        {
            throw new InvalidOperationException("Bàn vừa được thiết bị khác chọn. Tải lại danh sách bàn.");
        }

        var change = _cartBridge.ApplyServiceMode(
            SalesChannel.DineIn,
            new DiningTableSnapshot(table.Id, table.Name, area.Id, area.Name, reservationId.ToString("D")));

        if (change.DroppedAdjustments.Count > 0)
        {
            var dropped = string.Join(", ", change.DroppedAdjustments.Select(x => x.Label).Distinct());
            await StatusMessage.SetAsync($"Đổi bàn đã bỏ: {dropped}.", ct);
        }

        await ReloadDiningTablesAsync(ct);
        await SelectedServiceLocationKey.SetAsync(ServiceLocationKeyFromCart(_cartBridge.Current), ct);
    }

    private async Task ReleaseCurrentTableOrThrowAsync()
    {
        var snapshot = _cartBridge.Cart.DiningTable;
        var table = snapshot is null ? null : _allTables.FirstOrDefault(t => t.Id == snapshot.TableId);
        if (_tableReservations is null || table?.UpdatedAt is null || !Guid.TryParse(snapshot?.ReservationId, out var reservationId))
            throw new InvalidOperationException("Không xác định được quyền giữ bàn.");
        var result = await _tableReservations.ReleaseAsync(new(reservationId, table.Id, table.UpdatedAt.Value.ToString("O")));
        if (result.Outcome is not (LanTableReservationOutcome.Applied or LanTableReservationOutcome.Replayed))
            throw new InvalidOperationException("Bàn đã thay đổi. Tải lại danh sách bàn.");
    }

    private async Task TryReleaseCurrentTableAsync()
    {
        try { await ReleaseCurrentTableOrThrowAsync(); }
        catch { /* Keep clear flow resilient when table store is unavailable */ }
    }

    private async Task ReloadDiningTablesAsync(CancellationToken ct)
    {
        if (_diningTables is null)
        {
            _diningAreas = [];
            _allTables = [];
            _hasTables = null;
        }
        else
        {
            _diningAreas = await _diningTables.AreasAsync();
            _allTables = await _diningTables.TablesAsync();
            _hasTables = _allTables.Any(t => !t.IsArchived);
        }

        var locations = new List<ServiceLocationItem>
        {
            new(TakeawayLocationKey, ServiceModes.TakeawayLabel, SalesChannel.Takeaway),
            new(DineInLocationKey, ServiceModes.DineInLabel, SalesChannel.DineIn)
        };

        if (_features.DiningEnabled)
        {
            foreach (var area in _diningAreas)
            {
                foreach (var table in _allTables.Where(t => t.AreaId == area.Id && !t.IsArchived))
                {
                    var isSelected = _cartBridge.Cart.DiningTable?.TableId == table.Id;
                    if (!isSelected && table.Status != DiningTableStatus.Available) continue;
                    locations.Add(new ServiceLocationItem(
                        $"table:{table.Id}",
                        $"{area.Name} · {table.Name}",
                        SalesChannel.DineIn,
                        table,
                        area));
                }
            }
        }

        await ServiceLocations.UpdateAsync(_ => locations.ToImmutableList(), ct);
    }

    private IImmutableList<ProductTileItem> FilterProducts(string? search, string? categoryId)
    {
        var query = (search ?? string.Empty).Trim();
        var categoryFilter = string.IsNullOrWhiteSpace(categoryId) ? AllCategoriesId : categoryId;

        return _allProducts
            .Where(p => !p.IsArchived && p.IsAvailable)
            .Where(p => categoryFilter == AllCategoriesId || string.Equals(p.CategoryId, categoryFilter, StringComparison.Ordinal) || string.Equals(p.Category, categoryFilter, StringComparison.OrdinalIgnoreCase))
            .Where(p => string.IsNullOrEmpty(query) || p.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || p.Category.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Select(p => new ProductTileItem(
                p,
                p.Id,
                p.Name,
                p.Category,
                Money.Format(p.Price),
                !p.IsAvailable,
                _allAssignments.Any(a => a.ProductId == p.Id),
                ProductImageHelper.ResolveUri(p.Image)))
            .ToImmutableList();
    }

    private static string ServiceLocationKeyFromCart(CartSnapshot snapshot)
    {
        if (!string.IsNullOrWhiteSpace(snapshot.DiningTableId))
            return $"table:{snapshot.DiningTableId}";
        return snapshot.SalesChannel switch
        {
            SalesChannel.DineIn => DineInLocationKey,
            SalesChannel.Delivery => DeliveryLocationKey,
            _ => TakeawayLocationKey
        };
    }

    private void OnCartSnapshotChanged(CartSnapshot snapshot)
    {
        _ = Cart.UpdateAsync(_ => snapshot);
        _ = SelectedServiceLocationKey.SetAsync(ServiceLocationKeyFromCart(snapshot));
    }

    public void Dispose()
    {
        _cartBridge.SnapshotChanged -= OnCartSnapshotChanged;
    }

    public async ValueTask SaveOpenBillAsync(CancellationToken ct = default)
    {
        await ErrorMessage.UpdateAsync(_ => null, ct);
        await StatusMessage.UpdateAsync(_ => null, ct);

        if (_cartBridge.Cart.IsEmpty)
        {
            await ErrorMessage.UpdateAsync(_ => "Giỏ hàng đang trống.", ct);
            return;
        }

        if (_billWorkspace is null)
        {
            await ErrorMessage.UpdateAsync(_ => "Chưa cấu hình quản lý bill đang mở.", ct);
            return;
        }

        try
        {
            var saved = await _billWorkspace.SaveCurrentAsync();
            _cartBridge.NotifyChanged();
            if (saved is not null)
                await StatusMessage.UpdateAsync(_ => $"Đã lưu bill {saved.OrderCode}.", ct);
        }
        catch (Exception ex)
        {
            await ErrorMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    public async ValueTask OpenCheckoutAsync(CancellationToken ct = default)
    {
        await ErrorMessage.UpdateAsync(_ => null, ct);
        if (_cartBridge.Cart.IsEmpty)
        {
            await ErrorMessage.UpdateAsync(_ => "Vui lòng chọn ít nhất một món trước khi thanh toán.", ct);
            return;
        }

        if (_navigation is not null)
        {
            await _navigation.NavigateToCheckoutAsync();
        }
    }
}
