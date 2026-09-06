namespace Pos.Core;

public sealed class AuthorizedCategoryStore(ICategoryStore inner, AuthSession auth) : ICategoryStore
{
    public Task<IReadOnlyList<Category>> AllAsync()
    {
        if (!auth.HasPermission(PosPermission.CatalogManage) && !auth.HasPermission(PosPermission.SalesAccess))
            throw new UnauthorizedAccessException();
        return inner.AllAsync();
    }

    public Task SaveAsync(Category category)
    {
        RequireCatalogManage();
        return inner.SaveAsync(category);
    }

    public Task ArchiveAsync(string id)
    {
        RequireCatalogManage();
        return inner.ArchiveAsync(id);
    }

    private void RequireCatalogManage()
    {
        if (!auth.HasPermission(PosPermission.CatalogManage)) throw new UnauthorizedAccessException();
    }
}

public sealed class AuthorizedOptionGroupStore(IOptionGroupStore inner, AuthSession auth) : IOptionGroupStore
{
    public Task<IReadOnlyList<MenuOptionGroup>> AllAsync()
    {
        if (!auth.HasPermission(PosPermission.CatalogManage) && !auth.HasPermission(PosPermission.SalesAccess))
            throw new UnauthorizedAccessException();
        return inner.AllAsync();
    }

    public Task SaveAsync(MenuOptionGroup group)
    {
        RequireCatalogManage();
        return inner.SaveAsync(group);
    }

    public Task ArchiveAsync(string id)
    {
        RequireCatalogManage();
        return inner.ArchiveAsync(id);
    }

    private void RequireCatalogManage()
    {
        if (!auth.HasPermission(PosPermission.CatalogManage)) throw new UnauthorizedAccessException();
    }
}

public sealed class AuthorizedProductOptionAssignmentStore(IProductOptionAssignmentStore inner, AuthSession auth) : IProductOptionAssignmentStore
{
    public Task<IReadOnlyList<ProductOptionAssignment>> AllAsync()
    {
        if (!auth.HasPermission(PosPermission.CatalogManage) && !auth.HasPermission(PosPermission.SalesAccess))
            throw new UnauthorizedAccessException();
        return inner.AllAsync();
    }

    public Task<IReadOnlyList<ProductOptionAssignment>> ByProductAsync(string productId)
    {
        if (!auth.HasPermission(PosPermission.CatalogManage) && !auth.HasPermission(PosPermission.SalesAccess))
            throw new UnauthorizedAccessException();
        return inner.ByProductAsync(productId);
    }

    public Task SaveForProductAsync(string productId, IReadOnlyList<ProductOptionAssignment> assignments)
    {
        if (!auth.HasPermission(PosPermission.CatalogManage)) throw new UnauthorizedAccessException();
        return inner.SaveForProductAsync(productId, assignments);
    }
}

public sealed class AuthorizedComboStore(IComboStore inner, AuthSession auth) : IComboStore
{
    public Task<IReadOnlyList<ComboProduct>> AllAsync()
    {
        Require(PosPermission.CatalogManage);
        return inner.AllAsync();
    }

    public Task<IReadOnlyList<ComboProduct>> SellableAsync()
    {
        Require(PosPermission.SalesAccess);
        return inner.SellableAsync();
    }

    public Task SaveAsync(ComboProduct combo)
    {
        Require(PosPermission.CatalogManage);
        return inner.SaveAsync(combo);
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

    public Task<PaymentSettings> GetPaymentSettingsAsync()
    {
        if (!auth.HasPermission(PosPermission.SalesCheckout) && !auth.HasPermission(PosPermission.SettingsManage))
            throw new UnauthorizedAccessException();
        return inner.GetPaymentSettingsAsync();
    }

    public Task SetPaymentSettingsAsync(PaymentSettings settings)
    {
        if (!auth.HasPermission(PosPermission.SettingsManage)) throw new UnauthorizedAccessException();
        return inner.SetPaymentSettingsAsync(settings);
    }

    public Task<ReceiptInvoiceSettings> GetReceiptInvoiceSettingsAsync()
    {
        if (!auth.HasPermission(PosPermission.SalesAccess) && !auth.HasPermission(PosPermission.SettingsManage))
            throw new UnauthorizedAccessException();
        return inner.GetReceiptInvoiceSettingsAsync();
    }

    public Task SetReceiptInvoiceSettingsAsync(ReceiptInvoiceSettings settings)
    {
        if (!auth.HasPermission(PosPermission.SettingsManage)) throw new UnauthorizedAccessException();
        return inner.SetReceiptInvoiceSettingsAsync(settings);
    }

    public Task<IReadOnlyList<WorkShiftTemplate>> GetWorkShiftTemplatesAsync()
    {
        if (!auth.HasPermission(PosPermission.SalesAccess) && !auth.HasPermission(PosPermission.SettingsManage))
            throw new UnauthorizedAccessException();
        return inner.GetWorkShiftTemplatesAsync();
    }

    public Task SetWorkShiftTemplatesAsync(IReadOnlyList<WorkShiftTemplate> templates)
    {
        if (!auth.HasPermission(PosPermission.SettingsManage)) throw new UnauthorizedAccessException();
        return inner.SetWorkShiftTemplatesAsync(templates);
    }
}

public sealed class AuthorizedWorkSessionReportStore(IWorkSessionReportStore inner, AuthSession auth) : IWorkSessionReportStore
{
    public Task<IReadOnlyList<WorkSessionReport>> ByBusinessDateAsync(DateOnly businessDate)
    {
        if (!auth.HasPermission(PosPermission.ReportsHistory))
            throw new UnauthorizedAccessException();
        return inner.ByBusinessDateAsync(businessDate);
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
        RequireCurrentOrder(order);
        return inner.SaveAsync(order);
    }

    public Task SavePaymentSessionAsync(PaymentSession session)
    {
        RequireCurrentSession(session);
        return inner.SavePaymentSessionAsync(session);
    }

    public Task<PaymentSession?> FindPaymentSessionAsync(string orderCode)
    {
        Require(PosPermission.SalesCheckout);
        return inner.FindPaymentSessionAsync(orderCode);
    }

    public Task<PaymentSession?> FindOpenPaymentSessionAsync(string cashierId, string workSessionId)
    {
        Require(PosPermission.SalesCheckout);
        if (auth.User?.Id != cashierId || auth.WorkSession?.Id != workSessionId)
            throw new UnauthorizedAccessException("Không được truy cập phiên thanh toán của ca khác.");
        return inner.FindOpenPaymentSessionAsync(cashierId, workSessionId);
    }

    public Task SavePaidAsync(Order order, PaymentSession session)
    {
        RequireCurrentOrder(order);
        RequireCurrentSession(session);
        session.EnsurePayableBy(auth.User, auth.WorkSession);
        return inner.SavePaidAsync(order, session);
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

    private void RequireCurrentOrder(Order order)
    {
        Require(PosPermission.SalesCheckout);
        if (auth.User is null || auth.WorkSession is null || order.CashierId != auth.User.Id || order.WorkSessionId != auth.WorkSession.Id)
            throw new UnauthorizedAccessException("Đơn hàng không thuộc phiên làm việc hiện tại.");
    }

    private void RequireCurrentSession(PaymentSession session)
    {
        Require(PosPermission.SalesCheckout);
        if (auth.User is null || auth.WorkSession is null || session.CashierId != auth.User.Id || session.WorkSessionId != auth.WorkSession.Id)
            throw new UnauthorizedAccessException("Phiên thanh toán không thuộc ca làm việc hiện tại.");
    }

    private void Require(PosPermission permission)
    {
        if (!auth.HasPermission(permission)) throw new UnauthorizedAccessException();
    }
}
