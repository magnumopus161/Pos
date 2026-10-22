namespace Pos.Core;

public sealed class AuthorizedCustomerStore(ICustomerStore inner, AuthSession auth, ISubscriptionWriteAccess? subscription = null) : ICustomerStore
{
    public async Task<IReadOnlyList<Customer>> AllAsync(CancellationToken cancellationToken = default)
    {
        Require(PosPermission.CustomersManage);
        if (subscription is not null) await subscription.RequireAsync(SubscriptionModules.CustomerProfiles, cancellationToken);
        return await inner.AllAsync(cancellationToken);
    }

    public async Task<Customer?> FindByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        RequireAny(PosPermission.CustomersLookup, PosPermission.CustomersManage);
        if (subscription is not null) await subscription.RequireAsync(SubscriptionModules.CustomerProfiles, cancellationToken);
        return await inner.FindByIdAsync(id, cancellationToken);
    }

    public async Task<IReadOnlyList<Customer>> SearchAsync(string normalizedPhoneOrNameFragment, int limit = 5, CancellationToken cancellationToken = default)
    {
        RequireAny(PosPermission.CustomersLookup, PosPermission.CustomersManage);
        if (subscription is not null) await subscription.RequireAsync(SubscriptionModules.CustomerProfiles, cancellationToken);
        return await inner.SearchAsync(normalizedPhoneOrNameFragment, limit, cancellationToken);
    }

    public async Task<IReadOnlyList<Customer>> SearchByPhoneAsync(string normalizedFragment, int limit = 5, CancellationToken cancellationToken = default)
    {
        RequireAny(PosPermission.CustomersLookup, PosPermission.CustomersManage);
        if (subscription is not null) await subscription.RequireAsync(SubscriptionModules.CustomerProfiles, cancellationToken);
        return await inner.SearchByPhoneAsync(normalizedFragment, limit, cancellationToken);
    }

    public async Task SaveAsync(Customer customer, CancellationToken cancellationToken = default)
    {
        if (!auth.HasPermission(PosPermission.CustomersManage) && !auth.HasPermission(PosPermission.CustomersLookup))
            throw new UnauthorizedAccessException();
        if (subscription is not null) await subscription.RequireAsync(SubscriptionModules.CustomerProfiles, cancellationToken);
        if (auth.HasPermission(PosPermission.CustomersManage))
        {
            await inner.SaveAsync(customer, cancellationToken);
            return;
        }
        Require(PosPermission.CustomersLookup);
        if (await inner.FindByIdAsync(customer.Id, cancellationToken) is not null)
            throw new UnauthorizedAccessException("Quyền tra cứu chỉ được tạo nhanh khách mới, không được sửa hồ sơ hiện có.");
        await inner.SaveAsync(customer, cancellationToken);
    }

    public async Task ArchiveAsync(string id, CancellationToken cancellationToken = default)
    {
        Require(PosPermission.CustomersManage);
        if (subscription is not null) await subscription.RequireAsync(SubscriptionModules.CustomerProfiles, cancellationToken);
        await inner.ArchiveAsync(id, cancellationToken);
    }

    private void RequireAny(params PosPermission[] permissions)
    {
        if (!permissions.Any(auth.HasPermission)) throw new UnauthorizedAccessException("Tài khoản không có quyền truy cập dữ liệu khách hàng.");
    }

    private void Require(PosPermission permission)
    {
        if (!auth.HasPermission(permission)) throw new UnauthorizedAccessException("Tài khoản không có quyền quản lý dữ liệu khách hàng.");
    }
}

public sealed class AuthorizedKitchenTicketStore(IKitchenTicketStore inner, AuthSession auth, ISubscriptionWriteAccess? subscription = null) : IKitchenTicketStore
{
    public Task<IReadOnlyList<KitchenStation>> StationsAsync(bool includeArchived = false)
    {
        RequireAny(PosPermission.SalesAccess, PosPermission.KitchenManage);
        return inner.StationsAsync(includeArchived);
    }

    public Task SaveStationAsync(KitchenStation station)
    {
        Require(PosPermission.KitchenManage);
        return WriteAsync(() => inner.SaveStationAsync(station));
    }

    public Task ArchiveStationAsync(string stationId)
    {
        Require(PosPermission.KitchenManage);
        return WriteAsync(() => inner.ArchiveStationAsync(stationId));
    }

    public Task SaveTicketAsync(KitchenTicket ticket)
    {
        RequireAny(PosPermission.SalesAccess, PosPermission.KitchenManage);
        return WriteAsync(() => inner.SaveTicketAsync(ticket with { ActorId = auth.User!.Id, WorkSessionId = auth.WorkSession?.Id }));
    }

    public Task SaveTicketsAsync(IReadOnlyList<KitchenTicket> tickets)
    {
        RequireAny(PosPermission.SalesAccess, PosPermission.KitchenManage);
        return WriteAsync(() => inner.SaveTicketsAsync([.. tickets.Select(ticket => ticket with
        { ActorId = auth.User!.Id, WorkSessionId = auth.WorkSession?.Id })]));
    }

    public Task SetLineProgressAsync(string ticketId, string lineId, PreparationLineStatus status, string actorId, string? workSessionId = null)
    {
        RequireAny(PosPermission.SalesAccess, PosPermission.KitchenManage);
        return WriteAsync(() => inner.SetLineProgressAsync(ticketId, lineId, status, auth.User!.Id, auth.WorkSession?.Id));
    }

    public Task<IReadOnlyList<KitchenLineProgress>> ProgressAsync(string ticketId)
    {
        RequireAny(PosPermission.SalesAccess, PosPermission.KitchenManage);
        return inner.ProgressAsync(ticketId);
    }

    public Task<IReadOnlyList<KitchenTicket>> TicketsByOrderAsync(string orderCode)
    {
        RequireAny(PosPermission.SalesAccess, PosPermission.KitchenManage);
        return inner.TicketsByOrderAsync(orderCode);
    }

    public Task<IReadOnlyList<KitchenTicket>> RecentTicketsAsync(int limit = 100)
    {
        RequireAny(PosPermission.SalesAccess, PosPermission.KitchenManage);
        return inner.RecentTicketsAsync(limit);
    }

    private async Task WriteAsync(Func<Task> operation)
    {
        if (subscription is not null) await subscription.RequireAsync(LicenseModules.Kitchen);
        await operation();
    }

    private void RequireAny(params PosPermission[] permissions)
    {
        if (!permissions.Any(auth.HasPermission)) throw new UnauthorizedAccessException();
    }

    private void Require(PosPermission permission)
    {
        if (!auth.HasPermission(permission)) throw new UnauthorizedAccessException();
    }
}

public sealed class AuthorizedDiningTableStore(IDiningTableStore inner, AuthSession auth, ISubscriptionWriteAccess? subscription = null) : IDiningTableStore
{
    public Task<IReadOnlyList<DiningArea>> AreasAsync(bool includeArchived = false)
    {
        RequireAny(PosPermission.SalesAccess, PosPermission.DiningManage);
        return inner.AreasAsync(includeArchived);
    }

    public Task<IReadOnlyList<DiningTable>> TablesAsync(bool includeArchived = false)
    {
        RequireAny(PosPermission.SalesAccess, PosPermission.DiningManage);
        return inner.TablesAsync(includeArchived);
    }

    public Task SaveAreaAsync(DiningArea area)
    {
        Require(PosPermission.DiningManage);
        return WriteAsync(() => inner.SaveAreaAsync(area));
    }

    public Task ArchiveAreaAsync(string areaId)
    {
        Require(PosPermission.DiningManage);
        return WriteAsync(() => inner.ArchiveAreaAsync(areaId));
    }

    public Task RestoreAreaAsync(string areaId)
    {
        Require(PosPermission.DiningManage);
        return WriteAsync(() => inner.RestoreAreaAsync(areaId));
    }

    public Task DeleteAreaAsync(string areaId)
    {
        Require(PosPermission.DiningManage);
        return WriteAsync(() => inner.DeleteAreaAsync(areaId));
    }

    public Task SaveTableAsync(DiningTable table)
    {
        Require(PosPermission.DiningManage);
        return WriteAsync(() => inner.SaveTableAsync(table));
    }

    public Task ArchiveTableAsync(string tableId)
    {
        Require(PosPermission.DiningManage);
        return WriteAsync(() => inner.ArchiveTableAsync(tableId));
    }

    public Task RestoreTableAsync(string tableId)
    {
        Require(PosPermission.DiningManage);
        return WriteAsync(() => inner.RestoreTableAsync(tableId));
    }

    public Task DeleteTableAsync(string tableId)
    {
        Require(PosPermission.DiningManage);
        return WriteAsync(() => inner.DeleteTableAsync(tableId));
    }

    public Task SetTableStatusAsync(string tableId, DiningTableStatus status, string? currentOrderCode = null, DateTimeOffset? expectedRevision = null)
    {
        RequireAny(PosPermission.SalesAccess, PosPermission.SalesCheckout, PosPermission.DiningManage);
        return WriteAsync(() => inner.SetTableStatusAsync(tableId, status, currentOrderCode, expectedRevision));
    }

    public Task TransferTableAsync(string sourceTableId, string targetTableId, string? currentOrderCode, string actorId, string? workSessionId = null)
    {
        RequireAny(PosPermission.SalesAccess, PosPermission.DiningManage);
        return WriteAsync(() => inner.TransferTableAsync(sourceTableId, targetTableId, currentOrderCode, actorId, workSessionId));
    }

    public Task SwitchUncommittedCartTableAsync(string sourceTableId, DateTimeOffset sourceRevision, string targetTableId, DateTimeOffset targetRevision)
    {
        Require(PosPermission.SalesAccess);
        return WriteAsync(() => inner.SwitchUncommittedCartTableAsync(sourceTableId, sourceRevision, targetTableId, targetRevision));
    }

    public Task<IReadOnlyList<DiningTableAuditEvent>> AuditEventsAsync(int limit = 100)
    {
        Require(PosPermission.DiningManage);
        return inner.AuditEventsAsync(limit);
    }

    private async Task WriteAsync(Func<Task> operation)
    {
        if (subscription is not null) await subscription.RequireAsync(LicenseModules.Tables);
        await operation();
    }

    private void RequireAny(params PosPermission[] permissions)
    {
        if (!permissions.Any(auth.HasPermission)) throw new UnauthorizedAccessException();
    }

    private void Require(PosPermission permission)
    {
        if (!auth.HasPermission(permission)) throw new UnauthorizedAccessException();
    }
}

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

    public Task DeleteAsync(string id)
    {
        RequireCatalogManage();
        return inner.DeleteAsync(id);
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

    public Task DeleteAsync(string id)
    {
        RequireCatalogManage();
        return inner.DeleteAsync(id);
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

    public Task DeleteAsync(string id)
    {
        Require(PosPermission.CatalogManage);
        return inner.DeleteAsync(id);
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

    public Task DeleteAsync(string id)
    {
        Require(PosPermission.CatalogManage);
        return inner.DeleteAsync(id);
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

    public Task<LabelPrinterSettings> GetLabelPrinterSettingsAsync()
    {
        if (!auth.HasPermission(PosPermission.SalesAccess) && !auth.HasPermission(PosPermission.SettingsManage))
            throw new UnauthorizedAccessException();
        return inner.GetLabelPrinterSettingsAsync();
    }

    public Task SetLabelPrinterSettingsAsync(LabelPrinterSettings settings)
    {
        if (!auth.HasPermission(PosPermission.SettingsManage)) throw new UnauthorizedAccessException();
        return inner.SetLabelPrinterSettingsAsync(settings);
    }

    public Task<LoyaltyPolicy> GetLoyaltyPolicyAsync()
    {
        if (!auth.HasPermission(PosPermission.SalesAccess) && !auth.HasPermission(PosPermission.SettingsManage) && !auth.HasPermission(PosPermission.PromotionsManage))
            throw new UnauthorizedAccessException();
        return inner.GetLoyaltyPolicyAsync();
    }

    public Task SetLoyaltyPolicyAsync(LoyaltyPolicy policy)
    {
        if (!auth.HasPermission(PosPermission.PromotionsManage) && !auth.HasPermission(PosPermission.SettingsManage)) throw new UnauthorizedAccessException();
        return inner.SetLoyaltyPolicyAsync(policy);
    }

    public Task<FeatureToggleSettings> GetFeatureToggleSettingsAsync()
    {
        // Module visibility is not business data; every authenticated shell needs it so optional modules fail closed.
        if (auth.User is null) throw new UnauthorizedAccessException();
        return inner.GetFeatureToggleSettingsAsync();
    }

    public Task SetFeatureToggleSettingsAsync(FeatureToggleSettings settings)
    {
        if (!auth.HasPermission(PosPermission.SettingsManage)) throw new UnauthorizedAccessException();
        return inner.SetFeatureToggleSettingsAsync(settings);
    }

    public Task<SelfOrderLanSettings> GetSelfOrderLanSettingsAsync()
    {
        if (!auth.HasPermission(PosPermission.SettingsManage)) throw new UnauthorizedAccessException();
        return inner.GetSelfOrderLanSettingsAsync();
    }

    public Task SetSelfOrderLanSettingsAsync(SelfOrderLanSettings settings)
    {
        if (!auth.HasPermission(PosPermission.SettingsManage)) throw new UnauthorizedAccessException();
        return inner.SetSelfOrderLanSettingsAsync(settings);
    }

    public Task<CloudSyncSettings> GetCloudSyncSettingsAsync()
    {
        if (!auth.HasPermission(PosPermission.CloudSyncManage) && !auth.HasPermission(PosPermission.SettingsManage))
            throw new UnauthorizedAccessException();
        return inner.GetCloudSyncSettingsAsync();
    }

    public Task SetCloudSyncSettingsAsync(CloudSyncSettings settings)
    {
        if (!auth.HasPermission(PosPermission.CloudSyncManage) && !auth.HasPermission(PosPermission.SettingsManage))
            throw new UnauthorizedAccessException();
        return inner.SetCloudSyncSettingsAsync(settings);
    }

    public Task<LocalStoreIdentity> GetLocalStoreIdentityAsync()
    {
        if (!auth.HasPermission(PosPermission.SalesAccess) && !auth.HasPermission(PosPermission.SettingsManage))
            throw new UnauthorizedAccessException();
        return inner.GetLocalStoreIdentityAsync();
    }

    public Task SetLocalStoreIdentityAsync(LocalStoreIdentity identity)
    {
        if (!auth.HasPermission(PosPermission.SettingsManage)) throw new UnauthorizedAccessException();
        return inner.SetLocalStoreIdentityAsync(identity);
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

public sealed class AuthorizedInventoryStore(IInventoryStore inner, AuthSession auth, ISubscriptionWriteAccess? subscription = null) : IInventoryStore
{
    private async Task ManageAsync(Func<Task> action, CancellationToken cancellationToken)
    {
        RequireManage();
        if (subscription is not null) await subscription.RequireAsync(LicenseModules.Inventory, cancellationToken);
        await action();
    }
    private async Task<T> ManageAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken)
    {
        RequireManage();
        if (subscription is not null) await subscription.RequireAsync(LicenseModules.Inventory, cancellationToken);
        return await action();
    }
    private bool CanRead => auth.HasPermission(PosPermission.SettingsManage) || auth.HasPermission(PosPermission.CatalogManage) || auth.HasPermission(PosPermission.SalesAccess);
    private bool CanManage => auth.HasPermission(PosPermission.SettingsManage);
    private void RequireRead() { if (!CanRead) throw new UnauthorizedAccessException(); }
    private void RequireManage() { if (!CanManage) throw new UnauthorizedAccessException(); }
    public Task<IReadOnlyList<IngredientGroup>> IngredientGroupsAsync(bool includeArchived = false, CancellationToken cancellationToken = default) { RequireRead(); return inner.IngredientGroupsAsync(includeArchived, cancellationToken); }
    public Task SaveIngredientGroupAsync(IngredientGroup group, CancellationToken cancellationToken = default) => ManageAsync(() => inner.SaveIngredientGroupAsync(group, cancellationToken), cancellationToken);
    public Task ArchiveIngredientGroupAsync(string id, CancellationToken cancellationToken = default) => ManageAsync(() => inner.ArchiveIngredientGroupAsync(id, cancellationToken), cancellationToken);
    public Task RestoreIngredientGroupAsync(string id, CancellationToken cancellationToken = default) => ManageAsync(() => inner.RestoreIngredientGroupAsync(id, cancellationToken), cancellationToken);
    public Task DeleteIngredientGroupAsync(string id, CancellationToken cancellationToken = default) => ManageAsync(() => inner.DeleteIngredientGroupAsync(id, cancellationToken), cancellationToken);
    public Task<IReadOnlyList<Ingredient>> IngredientsAsync(bool includeInactive = false, CancellationToken cancellationToken = default) { RequireRead(); return inner.IngredientsAsync(includeInactive, cancellationToken); }
    public Task SaveIngredientAsync(Ingredient ingredient, CancellationToken cancellationToken = default) => ManageAsync(() => inner.SaveIngredientAsync(ingredient, cancellationToken), cancellationToken);
    public Task ArchiveIngredientAsync(string id, CancellationToken cancellationToken = default) => ManageAsync(() => inner.ArchiveIngredientAsync(id, cancellationToken), cancellationToken);
    public Task RestoreIngredientAsync(string id, CancellationToken cancellationToken = default) => ManageAsync(() => inner.RestoreIngredientAsync(id, cancellationToken), cancellationToken);
    public Task<IReadOnlyList<Supplier>> SuppliersAsync(bool includeInactive = false, CancellationToken cancellationToken = default) { RequireRead(); return inner.SuppliersAsync(includeInactive, cancellationToken); }
    public Task SaveSupplierAsync(Supplier supplier, CancellationToken cancellationToken = default) => ManageAsync(() => inner.SaveSupplierAsync(supplier, cancellationToken), cancellationToken);
    public Task ArchiveSupplierAsync(string id, CancellationToken cancellationToken = default) => ManageAsync(() => inner.ArchiveSupplierAsync(id, cancellationToken), cancellationToken);
    public Task RestoreSupplierAsync(string id, CancellationToken cancellationToken = default) => ManageAsync(() => inner.RestoreSupplierAsync(id, cancellationToken), cancellationToken);
    public Task<IReadOnlyList<RecipeItem>> RecipesAsync(RecipeTargetType? targetType = null, string? targetId = null, CancellationToken cancellationToken = default) { RequireRead(); return inner.RecipesAsync(targetType, targetId, cancellationToken); }
    public Task SaveRecipeAsync(RecipeItem item, CancellationToken cancellationToken = default) => ManageAsync(() => inner.SaveRecipeAsync(item, cancellationToken), cancellationToken);
    public Task DeleteRecipeAsync(string id, CancellationToken cancellationToken = default) => ManageAsync(() => inner.DeleteRecipeAsync(id, cancellationToken), cancellationToken);
    public Task<IReadOnlyList<InventoryMovement>> MovementsAsync(string? ingredientId = null, int limit = 100, CancellationToken cancellationToken = default) { RequireRead(); return inner.MovementsAsync(ingredientId, limit, cancellationToken); }
    public Task<InventoryMovement> AddMovementAsync(InventoryMovement movement, bool allowNegativeStock = false, CancellationToken cancellationToken = default) => ManageAsync(() => inner.AddMovementAsync(movement, allowNegativeStock, cancellationToken), cancellationToken);
    public Task<IReadOnlyList<IngredientStock>> StockAsync(CancellationToken cancellationToken = default) { RequireRead(); return inner.StockAsync(cancellationToken); }
    public Task<IReadOnlyList<ProductAvailability>> AvailabilityAsync(IReadOnlyList<Product> products, CancellationToken cancellationToken = default) { RequireRead(); return inner.AvailabilityAsync(products, cancellationToken); }
    public Task RecordSaleAsync(Order order, FeatureToggleSettings settings, CancellationToken cancellationToken = default) =>
        ManageAsync(() => inner.RecordSaleAsync(order, settings, cancellationToken), cancellationToken);
    public Task ReverseSaleAsync(string orderCode, string reason, string actorId, string? workSessionId = null, CancellationToken cancellationToken = default) =>
        ManageAsync(() => inner.ReverseSaleAsync(orderCode, reason, auth.User!.Id, auth.WorkSession?.Id, cancellationToken), cancellationToken);
    public Task<GrossMarginSummary> GrossMarginAsync(IReadOnlyList<Order> orders, CancellationToken cancellationToken = default) { RequireRead(); return inner.GrossMarginAsync(orders, cancellationToken); }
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

public sealed class AuthorizedOrderStore(IOrderStore inner, AuthSession auth, IDistributionService? distribution = null) : IOrderStore
{
    // Null is only for legacy isolated tests; production DI always supplies the local
    // signed-licence evaluator. Do not pass the auth-protected wrapper here.
    private async Task RequireSalesEntitlementAsync(PaymentSession? settlement = null, bool committing = false)
    {
        if (distribution is null) return;
        var status = (await distribution.GetStatusAsync()).License;
        if (SubscriptionAccess.AllowsExistingOrSubscription(status, LicenseModules.Sales)) return;
        // Money can arrive after a period ends. Permit ONLY reconciliation of a previously
        // persisted, full-amount, provider-verified PayOS intent; never open a new sale/link.
        if (settlement is not null && await CanFinishExistingPayOsAsync(status, settlement, committing)) return;
        throw new UnauthorizedAccessException("Gói thuê bao không cho phép bán hàng; giao dịch đã trả tiền cần đối soát theo cùng tham chiếu.");
    }

    private async Task<bool> CanFinishExistingPayOsAsync(LicenseStatus status, PaymentSession incoming, bool committing)
    {
        if (status.State != LicenseState.Expired || !SubscriptionAccess.RequiresModuleGate(status)
            || !status.LicensedModules.Contains(LicenseModules.Sales, StringComparer.OrdinalIgnoreCase)) return false;
        var persisted = await inner.FindPaymentSessionAsync(incoming.OrderCode);
        if (persisted is null || persisted.Id != incoming.Id || persisted.OrderCode != incoming.OrderCode
            || persisted.CashierId != incoming.CashierId || persisted.WorkSessionId != incoming.WorkSessionId
            || persisted.Total != incoming.Total || persisted.SnapshotKey != incoming.SnapshotKey
            || persisted.CreatedAt > status.ValidUntil || persisted.Lines.Count != 1 || incoming.Lines.Count != 1)
            return false;
        var oldLine = persisted.Lines[0];
        var line = incoming.Lines[0];
        if (oldLine.Id != line.Id || oldLine.Method != PaymentMethod.QrTransfer || line.Method != PaymentMethod.QrTransfer
            || oldLine.Amount != incoming.Total || line.Amount != incoming.Total
            || !string.Equals(oldLine.Provider, "PayOS", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(line.Provider, "PayOS", StringComparison.OrdinalIgnoreCase)
            || oldLine.Attempts.Count != 1 || line.Attempts.Count != 1) return false;
        var oldAttempt = oldLine.Attempts[0];
        var attempt = line.Attempts[0];
        if (oldAttempt.Id != attempt.Id || oldAttempt.IdempotencyKey != attempt.IdempotencyKey
            || !string.Equals(oldAttempt.Provider, "PayOS", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(attempt.Provider, "PayOS", StringComparison.OrdinalIgnoreCase)
            || oldAttempt.CreatedAt is not { } created || created > status.ValidUntil
            || string.IsNullOrWhiteSpace(oldAttempt.ProviderReference)
            || (oldAttempt.Status is not (PaymentAttemptStatus.Created or PaymentAttemptStatus.Pending or PaymentAttemptStatus.Unknown or PaymentAttemptStatus.Succeeded))) return false;
        // Rebinding a deterministic creation-intent order code to PayOS link ID is allowed.
        // No other provider reference replacement may pass this recovery path.
        if (oldAttempt.ProviderReference != attempt.ProviderReference
            && (oldAttempt.SafeMetadata.GetValueOrDefault("creationIntent") != "payos-order-code"
                || attempt.SafeMetadata.ContainsKey("creationIntent")
                || oldAttempt.Status == PaymentAttemptStatus.Succeeded
                || oldLine.Reference != oldAttempt.ProviderReference
                || !long.TryParse(oldAttempt.ProviderReference, out _)
                || string.IsNullOrWhiteSpace(attempt.ProviderReference))) return false;
        if (committing && (persisted.Status != PaymentSessionStatus.Paid || oldLine.Status != PaymentLineStatus.Succeeded
            || oldAttempt.Status != PaymentAttemptStatus.Succeeded || oldAttempt.Verification == PaymentVerificationLevel.Unverified
            || oldAttempt.ProviderTransactionId != attempt.ProviderTransactionId)) return false;
        if (incoming.Status == PaymentSessionStatus.Paid)
            return line.Status == PaymentLineStatus.Succeeded && attempt.Status == PaymentAttemptStatus.Succeeded
                && attempt.Verification != PaymentVerificationLevel.Unverified
                && !string.IsNullOrWhiteSpace(attempt.ProviderTransactionId)
                && incoming.PaidAmount == incoming.Total;
        return incoming.Status == PaymentSessionStatus.AwaitingPayment
            && line.Status is PaymentLineStatus.Pending or PaymentLineStatus.Unknown
            && attempt.Status is PaymentAttemptStatus.Created or PaymentAttemptStatus.Pending or PaymentAttemptStatus.Unknown;
    }

    public async Task<string> NextCodeAsync()
    {
        Require(PosPermission.SalesCheckout);
        await RequireSalesEntitlementAsync();
        return await inner.NextCodeAsync();
    }

    public async Task SaveAsync(Order order)
    {
        RequireCurrentOrder(order);
        await RequireSalesEntitlementAsync();
        await inner.SaveAsync(order);
    }

    public async Task SavePaymentSessionAsync(PaymentSession session)
    {
        RequireCurrentSession(session);
        await RequireSalesEntitlementAsync(session);
        await inner.SavePaymentSessionAsync(session);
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

    public async Task SavePaidAsync(Order order, PaymentSession session)
    {
        RequireCurrentOrder(order);
        RequireCurrentSession(session);
        session.EnsurePayableBy(auth.User, auth.WorkSession);
        if (session.Lines.Any(line => line.Method == PaymentMethod.DepositCredit)
            && !auth.HasPermission(PosPermission.ReservationsDeposits))
            throw new UnauthorizedAccessException("Tài khoản không có quyền áp dụng tiền cọc booking.");
        await RequireSalesEntitlementAsync(session, committing: true);
        await inner.SavePaidAsync(order, session);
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

    public Task<IReadOnlyList<Order>> ByCustomerAsync(string customerId, int limit = 25)
    {
        RequireCustomerHistoryAccess();
        return inner.ByCustomerAsync(customerId, limit);
    }

    public Task<CustomerPurchaseSummary> CustomerSummaryAsync(string customerId)
    {
        RequireCustomerHistoryAccess();
        return inner.CustomerSummaryAsync(customerId);
    }

    private void RequireCustomerHistoryAccess()
    {
        if (!auth.HasPermission(PosPermission.CustomersManage) && !auth.HasPermission(PosPermission.ReportsHistory))
            throw new UnauthorizedAccessException("Tài khoản không có quyền xem lịch sử mua của khách hàng.");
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

public sealed class AuthorizedHardwareSupportService(IHardwareSupportService inner, AuthSession auth) : IHardwareSupportService
{
    public Task<HardwareProbeResult> TestReceiptPrinterAsync(CancellationToken cancellationToken = default) =>
        Authorized(() => inner.TestReceiptPrinterAsync(cancellationToken));
    public Task<HardwareProbeResult> TestLabelPrinterAsync(CancellationToken cancellationToken = default) =>
        Authorized(() => inner.TestLabelPrinterAsync(cancellationToken));
    public Task<HardwareProbeResult> TestCashDrawerAsync(CancellationToken cancellationToken = default) =>
        Authorized(() => inner.TestCashDrawerAsync(cancellationToken));
    public Task<HardwareProbeResult> TestNetworkEndpointAsync(NetworkEndpoint endpoint, CancellationToken cancellationToken = default) =>
        Authorized(() => inner.TestNetworkEndpointAsync(endpoint, cancellationToken));
    public Task<IReadOnlyList<HardwareProbeResult>> RecentResultsAsync(CancellationToken cancellationToken = default) =>
        Authorized(() => inner.RecentResultsAsync(cancellationToken));
    public Task<DiagnosticBundle> ExportDiagnosticsAsync(CancellationToken cancellationToken = default) =>
        Authorized(() => inner.ExportDiagnosticsAsync(cancellationToken));

    private Task<T> Authorized<T>(Func<Task<T>> operation)
    {
        if (!auth.HasPermission(PosPermission.SettingsManage))
            throw new UnauthorizedAccessException("Tài khoản không có quyền kiểm tra thiết bị và xuất chẩn đoán.");
        return operation();
    }
}
