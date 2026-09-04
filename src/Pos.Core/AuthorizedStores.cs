namespace Pos.Core;

public sealed class AuthorizedProductStore(IProductStore inner, AuthSession auth) : IProductStore
{
    public Task<IReadOnlyList<Product>> AllAsync()
    {
        Require(PosPermission.CatalogManage);
        return inner.AllAsync();
    }

    public Task<IReadOnlyList<Product>> SellableAsync()
    {
        Require(PosPermission.SalesAccess);
        return inner.SellableAsync();
    }

    public Task SaveAsync(Product product)
    {
        Require(PosPermission.CatalogManage);
        return inner.SaveAsync(product);
    }

    public Task ArchiveAsync(string id)
    {
        Require(PosPermission.CatalogManage);
        return inner.ArchiveAsync(id);
    }

    private void Require(PosPermission permission)
    {
        if (!auth.HasPermission(permission)) throw new UnauthorizedAccessException();
    }
}

public sealed class AuthorizedSettingsStore(ISettingsStore inner, AuthSession auth) : ISettingsStore
{
    public Task<decimal> GetVatRateAsync()
    {
        if (!auth.HasPermission(PosPermission.SalesAccess) && !auth.HasPermission(PosPermission.SettingsManage))
            throw new UnauthorizedAccessException();
        return inner.GetVatRateAsync();
    }

    public Task SetVatRateAsync(decimal rate)
    {
        if (!auth.HasPermission(PosPermission.SettingsManage)) throw new UnauthorizedAccessException();
        return inner.SetVatRateAsync(rate);
    }
}

public sealed class AuthorizedOrderStore(IOrderStore inner, AuthSession auth) : IOrderStore
{
    public Task<string> NextCodeAsync()
    {
        Require(PosPermission.SalesCheckout);
        return inner.NextCodeAsync();
    }

    public Task SaveAsync(Order order)
    {
        Require(PosPermission.SalesCheckout);
        if (auth.User is null || auth.WorkSession is null || order.CashierId != auth.User.Id || order.WorkSessionId != auth.WorkSession.Id)
            throw new UnauthorizedAccessException("Đơn hàng không thuộc phiên làm việc hiện tại.");
        return inner.SaveAsync(order);
    }

    public Task<IReadOnlyList<Order>> ByDateAsync(DateOnly date)
    {
        if (!auth.HasPermission(PosPermission.ReportsOrders) && !auth.HasPermission(PosPermission.ReportsHistory))
            throw new UnauthorizedAccessException();
        return inner.ByDateAsync(date);
    }

    public Task<int> CountByDateAsync(DateOnly date)
    {
        Require(PosPermission.ReportsOrders);
        return inner.CountByDateAsync(date);
    }

    private void Require(PosPermission permission)
    {
        if (!auth.HasPermission(permission)) throw new UnauthorizedAccessException();
    }
}
