using System.Collections.Immutable;
using Pos.Core;
using Pos.Uno.Services;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record OrderCardItem(
    string Code,
    string PlacedAtText,
    string CashierLabel,
    string StatusLabel,
    bool IsPaid,
    bool IsCancelled,
    bool IsRefunded,
    bool IsHighTotal,
    int ItemCount,
    string TotalFormatted,
    Order Order);

[ReactiveBindable]
public sealed partial class OrdersModel
{
    public const int PageSize = 8;
    public const int FilterAll = 0;
    public const int FilterPaid = 1;
    public const int FilterOther = 2;

    private readonly IOrderStore _store;
    private readonly NavigationCoordinator? _navigation;
    private IReadOnlyList<Order> _orders = [];
    private int _page = 1;
    private int _filter = FilterAll;

    public OrdersModel(IOrderStore store, NavigationCoordinator? navigation = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _navigation = navigation;
    }

    public IState<string> SearchQuery => State.Value(this, () => string.Empty);
    public IState<int> FilterIndex => State.Value(this, () => FilterAll);
    public IState<bool> IsLoading => State.Value(this, () => true);
    public IState<bool> HasOrders => State.Value(this, () => false);
    public IState<bool> HasFilteredOrders => State.Value(this, () => false);
    public IState<string> ErrorMessage => State.Value(this, () => string.Empty);
    public IState<int> TotalCount => State.Value(this, () => 0);
    public IState<int> PaidCount => State.Value(this, () => 0);
    public IState<int> OtherCount => State.Value(this, () => 0);
    public IState<int> FilteredCount => State.Value(this, () => 0);
    public IState<int> PagedCount => State.Value(this, () => 0);
    public IState<int> CurrentPage => State.Value(this, () => 1);
    public IState<int> TotalPages => State.Value(this, () => 1);
    public IState<bool> CanGoPrevious => State.Value(this, () => false);
    public IState<bool> CanGoNext => State.Value(this, () => false);

    [Value]
    public IState<IImmutableList<OrderCardItem>> PagedOrders => State.Value(this, () => (IImmutableList<OrderCardItem>)ImmutableList<OrderCardItem>.Empty);

    public async ValueTask InitializeAsync(CancellationToken ct = default)
        => await ReloadAsync(ct);

    public async ValueTask ReloadAsync(CancellationToken ct = default)
    {
        await IsLoading.SetAsync(true, ct);
        await ErrorMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            _orders = await _store.ByDateAsync(DateOnly.FromDateTime(DateTime.Now));
            await UpdateProjectionAsync(ct);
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

    public async ValueTask SetFilterAsync(int filterIndex, CancellationToken ct = default)
    {
        _filter = filterIndex is FilterPaid or FilterOther ? filterIndex : FilterAll;
        _page = 1;
        await FilterIndex.SetAsync(_filter, ct);
        await UpdateProjectionAsync(ct);
    }

    public async ValueTask SetSearchQueryAsync(string query, CancellationToken ct = default)
    {
        _page = 1;
        await SearchQuery.UpdateAsync(_ => query, ct);
        await UpdateProjectionAsync(ct);
    }

    public async ValueTask ClearFiltersAsync(CancellationToken ct = default)
    {
        _filter = FilterAll;
        _page = 1;
        await FilterIndex.SetAsync(FilterAll, ct);
        await SearchQuery.UpdateAsync(_ => string.Empty, ct);
        await UpdateProjectionAsync(ct);
    }

    public async ValueTask PreviousPageAsync(CancellationToken ct = default)
    {
        _page = Math.Max(1, _page - 1);
        await UpdateProjectionAsync(ct);
    }

    public async ValueTask NextPageAsync(CancellationToken ct = default)
    {
        _page++;
        await UpdateProjectionAsync(ct);
    }

    public async ValueTask GoToSalesAsync(CancellationToken ct = default)
    {
        if (_navigation is not null)
            await _navigation.ResolveAndNavigateAsync("/");
    }

    private static string SummarizeItems(Order order)
    {
        if (order.Items.Count == 0) return "Không có món";
        var names = order.Items
            .Select(item => string.IsNullOrWhiteSpace(item.Name) ? "Món" : item.Name.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var headline = string.Join(", ", names.Take(2));
        if (names.Count > 2) headline += $" +{names.Count - 2}";
        var totalQuantity = order.Items.Sum(item => item.Quantity);
        return totalQuantity > names.Count ? $"{headline} · {totalQuantity} món" : headline;
    }

    private async ValueTask UpdateProjectionAsync(CancellationToken ct)
    {
        var query = (await SearchQuery.Value(ct) ?? string.Empty).Trim();
        var totalCount = _orders.Count;
        var paidCount = _orders.Count(o => o.Status == OrderStatus.Paid);
        var otherCount = totalCount - paidCount;

        var filtered = _orders
            .Where(o => _filter switch
            {
                FilterPaid => o.Status == OrderStatus.Paid,
                FilterOther => o.Status != OrderStatus.Paid,
                _ => true
            })
            .Where(o => query.Length == 0
                || o.Code.Contains(query, StringComparison.OrdinalIgnoreCase)
                || o.CashierName.Contains(query, StringComparison.OrdinalIgnoreCase)
                || o.Customer.Contains(query, StringComparison.OrdinalIgnoreCase)
                || o.Items.Any(i => i.Name.Contains(query, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        var totalPages = Math.Max(1, (int)Math.Ceiling(filtered.Count / (double)PageSize));
        _page = Math.Clamp(_page, 1, totalPages);

        var pageItems = filtered
            .Skip((_page - 1) * PageSize)
            .Take(PageSize)
            .Select(o => new OrderCardItem(
                o.Code,
                o.PlacedAt.ToString("HH:mm"),
                string.IsNullOrWhiteSpace(o.CashierName) ? "Dữ liệu cũ" : o.CashierName,
                o.Status switch
                {
                    OrderStatus.Cancelled => "Đã hủy",
                    OrderStatus.Refunded => "Đã hoàn tiền",
                    _ => "Đã thanh toán"
                },
                o.Status == OrderStatus.Paid,
                o.Status == OrderStatus.Cancelled,
                o.Status == OrderStatus.Refunded,
                o.Total >= 1_000_000m,
                o.ItemCount,
                Money.Format(o.Total),
                o))
            .ToImmutableList();

        await HasOrders.SetAsync(totalCount > 0, ct);
        await HasFilteredOrders.SetAsync(filtered.Count > 0, ct);
        await TotalCount.SetAsync(totalCount, ct);
        await PaidCount.SetAsync(paidCount, ct);
        await OtherCount.SetAsync(otherCount, ct);
        await FilteredCount.SetAsync(filtered.Count, ct);
        await PagedCount.SetAsync(pageItems.Count, ct);
        await CurrentPage.SetAsync(_page, ct);
        await TotalPages.SetAsync(totalPages, ct);
        await CanGoPrevious.SetAsync(_page > 1, ct);
        await CanGoNext.SetAsync(_page < totalPages, ct);
        await PagedOrders.UpdateAsync(_ => pageItems, ct);
    }
}
