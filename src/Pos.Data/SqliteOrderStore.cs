using System.Text.Json;
using Pos.Core;
using Polly;
using Polly.Retry;
using SQLite;

namespace Pos.Data;

/// <summary>One row of the orders table. Only exists on this layer - Pos.Core knows nothing about SQLite.</summary>
[Table("orders")]
internal sealed class OrderRow
{
    [PrimaryKey] public string Code { get; set; } = "";

    /// <summary>ISO-8601 with an offset. The string sorts, and it keeps the time zone unlike DateTime.</summary>
    [Indexed] public string PlacedAt { get; set; } = "";

    /// <summary>Date filter key, kept separate so SQL never has to compare date strings.</summary>
    [Indexed] public string PlacedDate { get; set; } = "";

    public string ItemsJson { get; set; } = "[]";

    public decimal Subtotal { get; set; }
    public decimal DiscountTotal { get; set; }
    public decimal NetSubtotal { get; set; }
    public decimal VatRate { get; set; } = Vat.DefaultRate;
    /// <summary>0 = TaxExclusive (legacy default), 1 = TaxInclusive.</summary>
    public int VatMode { get; set; }
    public long VatPolicyRevision { get; set; }
    public decimal Tax { get; set; }
    public decimal Total { get; set; }
    public string AdjustmentsJson { get; set; } = "[]";
    [Indexed] public string CustomerId { get; set; } = "";
    public string CustomerSnapshotJson { get; set; } = "";
    public string DiningTableSnapshotJson { get; set; } = "";
    public int SalesChannel { get; set; }
    public string BranchId { get; set; } = "*";
    public decimal ServiceChargeTotal { get; set; }
    public decimal TaxableServiceChargeTotal { get; set; }
    public string ServiceChargesJson { get; set; } = "[]";
    public string PricingCalculationOrder { get; set; } = "";
    public string ReservationSnapshotJson { get; set; } = "";
    public int Source { get; set; }
    [Indexed] public string OnlineChannelCode { get; set; } = "";
    [Indexed] public string ExternalOrderId { get; set; } = "";

    public int Method { get; set; }
    public decimal Tendered { get; set; }
    public decimal Change { get; set; }
    public int Status { get; set; }
    public string PaymentsJson { get; set; } = "[]";

    public string Customer { get; set; } = "";
    public string Note { get; set; } = "";
    [Indexed] public string? CashierId { get; set; }
    public string CashierName { get; set; } = "";
    [Indexed] public string? WorkSessionId { get; set; }
    public string? RoleId { get; set; }
    public string RoleName { get; set; } = "";
}

[Table("payment_sessions")]
internal sealed class PaymentSessionRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed(Unique = true)] public string OrderCode { get; set; } = "";
    [Indexed] public int Status { get; set; }
    public string SessionJson { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
}

[Table("payment_attempt_index")]
internal sealed class PaymentAttemptIndexRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed(Unique = true)] public string IdempotencyKey { get; set; } = "";
    [Indexed(Unique = true)] public string? ProviderTransactionId { get; set; }
    [Indexed("IX_payment_attempt_provider_reference", 1)] public string Provider { get; set; } = "";
    [Indexed("IX_payment_attempt_provider_reference", 2)] public string ProviderReference { get; set; } = "";
    [Indexed] public string SessionId { get; set; } = "";
}

[Table("lan_cash_payment_commands")]
internal sealed class LanCashPaymentRow
{
    [PrimaryKey] public string CommandId { get; set; } = "";
    public string CommandJson { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string ShiftId { get; set; } = "";
    public string OrderCode { get; set; } = "";
    public string PaymentSessionId { get; set; } = "";
    public string BillId { get; set; } = "";
    public int ExpectedBillRevision { get; set; }
    public int ResultBillRevision { get; set; }
    public string TableId { get; set; } = "";
    public string ResultTableRevision { get; set; } = "";
    public decimal Total { get; set; }
    public decimal Tendered { get; set; }
    public decimal Change { get; set; }
    public string PaidAt { get; set; } = "";
}

public sealed partial class SqliteOrderStore : IOrderStore, ILanCashPaymentStore, ILanCheckoutPaymentStore, ILanQrPaymentStore
{
    private readonly string _databasePath;
    private readonly SQLiteAsyncConnection _db;
    private readonly SemaphoreSlim _codeLock = new(1, 1);
    private readonly IOrderCommitFaultInjector? _faultInjector;
    private readonly Func<Task<LicenseStatus>>? _licenseStatus;
    private readonly ResiliencePipeline _commitPipeline;

    public SqliteOrderStore(string databasePath, IOrderCommitFaultInjector? faultInjector = null, Func<Task<LicenseStatus>>? licenseStatus = null)
    {
        _databasePath = databasePath;
        _faultInjector = faultInjector;
        _licenseStatus = licenseStatus;
        _db = new SQLiteAsyncConnection(databasePath,
            SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);
        _commitPipeline = new ResiliencePipelineBuilder()
            .AddRetry(new RetryStrategyOptions
            {
                ShouldHandle = new PredicateBuilder()
                    .Handle<TransientOrderCommitException>()
                    .Handle<SQLiteException>(IsTransientSqlite),
                MaxRetryAttempts = 2,
                Delay = TimeSpan.FromMilliseconds(40),
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true
            })
            .Build();
    }

    private bool _ready;

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<OrderRow>();
        await EnsureColumnAsync("orders", "DiningTableSnapshotJson", "TEXT NOT NULL DEFAULT ''");
        await EnsureColumnAsync("orders", "ReservationSnapshotJson", "TEXT NOT NULL DEFAULT ''");
        await EnsureColumnAsync("orders", "CustomerId", "TEXT NOT NULL DEFAULT ''");
        await EnsureColumnAsync("orders", "SalesChannel", "INTEGER NOT NULL DEFAULT 0");
        await EnsureColumnAsync("orders", "BranchId", "TEXT NOT NULL DEFAULT '*'");
        await EnsureColumnAsync("orders", "ServiceChargeTotal", "DECIMAL NOT NULL DEFAULT 0");
        await EnsureColumnAsync("orders", "TaxableServiceChargeTotal", "DECIMAL NOT NULL DEFAULT 0");
        await EnsureColumnAsync("orders", "ServiceChargesJson", "TEXT NOT NULL DEFAULT '[]'");
        await EnsureColumnAsync("orders", "PricingCalculationOrder", "TEXT NOT NULL DEFAULT ''");
        await EnsureColumnAsync("orders", "Source", "INTEGER NOT NULL DEFAULT 0");
        await EnsureColumnAsync("orders", "OnlineChannelCode", "TEXT NOT NULL DEFAULT ''");
        await EnsureColumnAsync("orders", "ExternalOrderId", "TEXT NOT NULL DEFAULT ''");
        // VAT policy snapshot (2026-10-26): legacy rows read as TaxExclusive / revision 0, totals unchanged.
        await EnsureColumnAsync("orders", "VatMode", "INTEGER NOT NULL DEFAULT 0");
        await EnsureColumnAsync("orders", "VatPolicyRevision", "INTEGER NOT NULL DEFAULT 0");
        await _db.ExecuteAsync("CREATE INDEX IF NOT EXISTS IX_orders_CustomerId ON orders (CustomerId)");
        await _db.ExecuteAsync("CREATE INDEX IF NOT EXISTS IX_orders_OnlineChannelCode ON orders (OnlineChannelCode)");
        await _db.CreateTableAsync<PaymentSessionRow>();
        await _db.CreateTableAsync<OpenBillRow>();
        await _db.CreateTableAsync<OpenBillAuditRow>();
        await SqliteLanBillEventJournal.PrepareAsync(_db);
        await _db.CreateTableAsync<PaymentAttemptIndexRow>();
        await BackfillPaymentAttemptProviderIndexAsync();
        await _db.CreateTableAsync<ProductOptionAssignmentRow>();
        await _db.CreateTableAsync<CategoryRow>();
        await _db.CreateTableAsync<CouponRow>();
        await _db.CreateTableAsync<CouponReservationRow>();
        await _db.CreateTableAsync<CouponConsumptionRow>();
        await _db.CreateTableAsync<CouponReversalRow>();
        await _db.CreateTableAsync<PromotionRuleRow>();
        await _db.CreateTableAsync<LoyaltyLedgerEntryRow>();
        await _db.CreateTableAsync<DiscountAuditEventRow>();
        await _db.CreateTableAsync<PricingAuditRow>();
        await SqliteCashLedgerStore.EnsureSchemaAsync(_db);
        await SqliteReservationStore.EnsureSchemaAsync(_db);
        await _db.CreateTableAsync<LanCashPaymentRow>();
        _ready = true;
    }

    /// <summary>
    /// Order code per day: ORD-260829-001. The counter restarts at 1 every day so staff
    /// can read the order number within a shift without looking anything up.
    /// </summary>
    public async Task<string> NextCodeAsync()
    {
        await ReadyAsync();
        await _codeLock.WaitAsync();
        try
        {
            var today = DateOnly.FromDateTime(DateTime.Now);
            var key = today.ToString("yyMMdd");
            var prefix = $"ORD-{key}-";
            var placedDate = today.ToString("yyyy-MM-dd");
            var orderCodes = (await _db.Table<OrderRow>().Where(row => row.PlacedDate == placedDate).ToListAsync()).Select(row => row.Code);
            var sessionCodes = (await _db.Table<PaymentSessionRow>().ToListAsync()).Select(row => row.OrderCode);
            var billCodes = (await _db.Table<OpenBillRow>().ToListAsync()).Select(row => row.OrderCode);
            var reservationCodes = (await _db.Table<ReservationRow>().Where(row => row.OrderCode != null).ToListAsync()).Select(row => row.OrderCode!);
            var last = orderCodes.Concat(sessionCodes).Concat(billCodes).Concat(reservationCodes)
                .Where(code => code.StartsWith(prefix, StringComparison.Ordinal))
                .Select(code => int.TryParse(code[prefix.Length..], out var sequence) ? sequence : 0)
                .DefaultIfEmpty(0).Max();
            return $"{prefix}{last + 1:D3}";
        }
        finally
        {
            _codeLock.Release();
        }
    }

    public async Task SaveAsync(Order order)
    {
        await ReadyAsync();
        await _db.InsertAsync(ToRow(order));
    }

    public async Task SavePaymentSessionAsync(PaymentSession session)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection => SaveSession(connection, session, committingOrder: false));
    }

    public async Task<PaymentSession?> FindPaymentSessionAsync(string orderCode)
    {
        await ReadyAsync();
        var row = await _db.Table<PaymentSessionRow>().Where(item => item.OrderCode == orderCode).FirstOrDefaultAsync();
        return row is null ? null : JsonSerializer.Deserialize<PaymentSession>(row.SessionJson);
    }

    public async Task<PaymentSession?> FindOpenPaymentSessionAsync(string cashierId, string workSessionId)
    {
        await ReadyAsync();
        var rows = await _db.Table<PaymentSessionRow>()
            .Where(row => row.Status != (int)PaymentSessionStatus.Paid)
            .OrderByDescending(row => row.UpdatedAt)
            .ToListAsync();
        return rows.Select(row => JsonSerializer.Deserialize<PaymentSession>(row.SessionJson))
            .FirstOrDefault(session => session is not null && session.CashierId == cashierId && session.WorkSessionId == workSessionId);
    }

    public async Task SavePaidAsync(Order order, PaymentSession session)
    {
        await ReadyAsync();
        if (session.Status != PaymentSessionStatus.Paid || session.OrderCode != order.Code || session.Total != order.Total)
            throw new InvalidOperationException("Phiên thanh toán chưa hoàn tất hoặc không khớp đơn hàng.");
        var now = DateTimeOffset.Now;
        var settingsStore = new SqliteSettingsStore(_databasePath);
        var loyaltyPolicy = await settingsStore.GetLoyaltyPolicyAsync();
        var featureToggles = await settingsStore.GetFeatureToggleSettingsAsync();
        LicenseStatus? license = null; // Licence enforcement removed: never read distribution state on the money path.
        var allowLoyaltyEarn = license is null || SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Loyalty);
        if (license is not null && !SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Inventory))
            featureToggles = featureToggles with { InventoryEnabled = false, RecipeEnabled = false };
        var inventory = new SqliteInventoryStore(_databasePath);
        if (featureToggles.InventoryEnabled && featureToggles.RecipeEnabled)
            await inventory.ReadyForSharedTransactionAsync();
        await _commitPipeline.ExecuteAsync(async cancellationToken =>
        {
            _faultInjector?.ThrowIfRequested(OrderCommitFaultPoint.BeforeTransaction);
            await _db.RunInTransactionAsync(connection =>
            {
                if (IsAlreadyCommitted(connection, order, session)) return;
                connection.Insert(ToRow(order));
                SaveSession(connection, session, committingOrder: true);
                FinalizeDiscountSideEffects(connection, order, session, now, loyaltyPolicy, allowLoyaltyEarn);
                RecordManagerOverrides(connection, order, now);
                SqliteReservationStore.ApplyDeposits(connection, order, session, now);
                SqliteCashLedgerStore.RecordPayment(connection, order);
                SqliteInventoryStore.RecordSale(connection, order, featureToggles);
                _faultInjector?.ThrowIfRequested(OrderCommitFaultPoint.WithinTransaction);
            });
            _faultInjector?.ThrowIfRequested(OrderCommitFaultPoint.AfterCommit);
        });
    }

    public Task<LanCashPaymentResult> PayCashAsync(LanCashPaymentCommand command, string actorId, string actorName, string shiftId)
    {
        return PayCheckoutCoreAsync(command, null, actorId, actorName, shiftId);
    }

    public Task<LanCashPaymentResult> PayCheckoutAsync(LanCheckoutPaymentCommand command,
        string actorId, string actorName, string shiftId)
    {
        var normalized = NormalizeCheckoutCommand(command);
        if (normalized is null) return Task.FromResult(new LanCashPaymentResult(LanCashPaymentOutcome.Invalid));
        return PayCheckoutCoreAsync(new(normalized.CommandId, normalized.BillId, normalized.ExpectedBillRevision,
            normalized.Tender.CashTendered, normalized.CustomerName, normalized.Note), normalized, actorId, actorName, shiftId);
    }

    private async Task<LanCashPaymentResult> PayCheckoutCoreAsync(LanCashPaymentCommand command,
        LanCheckoutPaymentCommand? checkout, string actorId, string actorName, string shiftId)
    {
        var normalized = NormalizeCashCommand(command);
        if (normalized is null || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId))
            return new(LanCashPaymentOutcome.Invalid);
        await ReadyAsync();
        var settingsStore = new SqliteSettingsStore(_databasePath);
        var loyaltyPolicy = await settingsStore.GetLoyaltyPolicyAsync();
        var featureToggles = await settingsStore.GetFeatureToggleSettingsAsync();
        LicenseStatus? license = null; // Licence enforcement removed: never read distribution state on the money path.
        var allowLoyaltyEarn = license is null || SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Loyalty);
        if (license is not null && !SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Inventory))
            featureToggles = featureToggles with { InventoryEnabled = false, RecipeEnabled = false };
        var inventory = new SqliteInventoryStore(_databasePath);
        if (featureToggles.InventoryEnabled && featureToggles.RecipeEnabled)
            await inventory.ReadyForSharedTransactionAsync();

        var result = new LanCashPaymentResult(LanCashPaymentOutcome.Conflict);
        await _commitPipeline.ExecuteAsync(async _ =>
        {
            _faultInjector?.ThrowIfRequested(OrderCommitFaultPoint.BeforeTransaction);
            await _db.RunInTransactionAsync(connection =>
            {
                var key = normalized.CommandId.ToString("D");
                var commandJson = checkout is null ? JsonSerializer.Serialize(normalized, LanCashJsonOptions)
                    : CheckoutCommandJson(checkout);
                var existingReceipt = connection.Find<LanCashPaymentRow>(key);
                if (existingReceipt is not null)
                {
                    result = existingReceipt.ActorId == actorId && existingReceipt.ShiftId == shiftId &&
                        existingReceipt.CommandJson == commandJson
                        ? ToCashResult(existingReceipt, LanCashPaymentOutcome.Replayed)
                        : new(LanCashPaymentOutcome.ChangedIntent);
                    return;
                }

                if (connection.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='lan_qr_preparation_commands'") != 0
                    && connection.Find<LanQrPreparationRow>(key) is not null)
                { result = new(LanCashPaymentOutcome.ChangedIntent); return; }

                var row = connection.Find<OpenBillRow>(normalized.BillId);
                if (row is null) { result = new(LanCashPaymentOutcome.Missing); return; }
                if (row.Revision != normalized.ExpectedBillRevision || row.State != (int)OpenBillState.PaymentInProgress)
                { result = new(LanCashPaymentOutcome.Conflict, BillId: row.Id, BillRevision: row.Revision); return; }
                if (connection.Find<OrderRow>(row.OrderCode) is not null ||
                    connection.Table<PaymentSessionRow>().Any(sessionRow => sessionRow.OrderCode == row.OrderCode))
                { result = new(LanCashPaymentOutcome.Conflict, BillId: row.Id, BillRevision: row.Revision); return; }

                var bill = SqliteOpenBillStore.FromRow(row);
                var cart = bill.RestoreCart();
                if (!CashBillIsSupported(connection, cart, row.OrderCode))
                { result = new(LanCashPaymentOutcome.Conflict, BillId: row.Id, BillRevision: row.Revision); return; }
                if (checkout is null && normalized.Tendered < cart.Total)
                { result = new(LanCashPaymentOutcome.Invalid, BillId: row.Id, BillRevision: row.Revision, Total: cart.Total, Tendered: normalized.Tendered); return; }

                var paidAt = DateTimeOffset.Now;
                PaymentSession session;
                try
                {
                    session = LanCheckoutTenderResolver.Resolve(
                        checkout?.Tender ?? new LanCheckoutTender(cart.Total, normalized.Tendered, 0m, null),
                        cart.Total, row.OrderCode, actorId, actorName, shiftId,
                        cart.PaymentSnapshotKey(), paidAt);
                }
                catch (InvalidOperationException)
                { result = new(LanCashPaymentOutcome.Invalid, BillId: row.Id, BillRevision: row.Revision); return; }
                catch (ArgumentException)
                { result = new(LanCashPaymentOutcome.Invalid, BillId: row.Id, BillRevision: row.Revision); return; }
                var order = Order.FromPaymentSession(cart, row.OrderCode, paidAt, session,
                    normalized.CustomerName ?? "", normalized.Note ?? "");
                if (IsAlreadyCommitted(connection, order, session))
                {
                    result = new(LanCashPaymentOutcome.Conflict, row.OrderCode, session.Id, row.Id, row.Revision,
                        cart.DiningTable?.TableId, null, cart.Total, normalized.Tendered, session.Lines.Sum(line => line.Change), paidAt);
                    return;
                }

                connection.Insert(ToRow(order));
                SaveSession(connection, session, committingOrder: true);
                FinalizeDiscountSideEffects(connection, order, session, paidAt, loyaltyPolicy, allowLoyaltyEarn);
                RecordManagerOverrides(connection, order, paidAt);
                SqliteReservationStore.ApplyDeposits(connection, order, session, paidAt);
                SqliteCashLedgerStore.RecordPayment(connection, order);
                SqliteInventoryStore.RecordSale(connection, order, featureToggles);

                var paidBill = connection.Find<OpenBillRow>(row.Id) ?? throw new InvalidOperationException("Bill missing during payment commit.");
                if (paidBill.State != (int)OpenBillState.Paid || paidBill.Revision != row.Revision + 1)
                    throw new InvalidOperationException("Bill payment state was not committed atomically.");
                var tableRevision = SettleTableAfterLanCash(connection, cart.DiningTable, row.OrderCode, actorId, shiftId, paidAt);
                SqliteLanWorkspaceStore.Append(connection, "payment", session.Id, session.Version.ToString(System.Globalization.CultureInfo.InvariantCulture), checkout is null ? "payment.cash.applied" : "payment.checkout.applied");
                var receipt = new LanCashPaymentRow
                {
                    CommandId = key,
                    CommandJson = commandJson,
                    ActorId = actorId,
                    ShiftId = shiftId,
                    OrderCode = order.Code,
                    PaymentSessionId = session.Id,
                    BillId = row.Id,
                    ExpectedBillRevision = normalized.ExpectedBillRevision,
                    ResultBillRevision = paidBill.Revision,
                    TableId = cart.DiningTable?.TableId ?? "",
                    ResultTableRevision = tableRevision ?? "",
                    Total = cart.Total,
                    Tendered = normalized.Tendered,
                    Change = session.Lines.Sum(line => line.Change),
                    PaidAt = paidAt.ToString("O")
                };
                connection.Insert(receipt);
                result = ToCashResult(receipt, LanCashPaymentOutcome.Applied);
                _faultInjector?.ThrowIfRequested(OrderCommitFaultPoint.WithinTransaction);
            });
            _faultInjector?.ThrowIfRequested(OrderCommitFaultPoint.AfterCommit);
        });
        return result;
    }

    public async Task<LanCashPaymentResult?> FindCashPaymentAsync(LanCashPaymentCommand command, string actorId, string shiftId)
    {
        var normalized = NormalizeCashCommand(command);
        if (normalized is null || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId)) return null;
        await ReadyAsync();
        var row = await _db.FindAsync<LanCashPaymentRow>(normalized.CommandId.ToString("D"));
        return row is not null && row.ActorId == actorId && row.ShiftId == shiftId &&
            row.CommandJson == JsonSerializer.Serialize(normalized, LanCashJsonOptions)
            ? ToCashResult(row, LanCashPaymentOutcome.Replayed) : null;
    }

    public async Task<IReadOnlyList<Order>> ByDateAsync(DateOnly date)
    {
        await ReadyAsync();
        var key = date.ToString("yyyy-MM-dd");
        var rows = await _db.Table<OrderRow>()
                            .Where(r => r.PlacedDate == key)
                            .OrderByDescending(r => r.PlacedAt)
                            .ToListAsync();
        return [.. rows.Select(FromRow)];
    }

    public async Task<int> CountByDateAsync(DateOnly date)
    {
        await ReadyAsync();
        var key = date.ToString("yyyy-MM-dd");
        return await _db.Table<OrderRow>().Where(r => r.PlacedDate == key).CountAsync();
    }

    public async Task<IReadOnlyList<Order>> ByCustomerAsync(string customerId, int limit = 25)
    {
        await ReadyAsync();
        if (string.IsNullOrWhiteSpace(customerId)) return [];
        var id = customerId.Trim();
        var take = Math.Clamp(limit, 1, 500);
        var indexed = await _db.Table<OrderRow>()
            .Where(row => row.CustomerId == id && row.Status == (int)OrderStatus.Paid)
            .OrderByDescending(row => row.PlacedAt).Take(take).ToListAsync();
        if (indexed.Count >= take) return indexed.Select(FromRow).ToArray();

        // Legacy paid rows predate CustomerId; preserve their immutable snapshot and match it in memory.
        var legacy = (await _db.Table<OrderRow>()
            .Where(row => row.Status == (int)OrderStatus.Paid)
            .OrderByDescending(row => row.PlacedAt).ToListAsync())
            .Where(row => string.IsNullOrWhiteSpace(row.CustomerId));
        return indexed.Concat(legacy.Where(row => SnapshotCustomerId(row.CustomerSnapshotJson) == id))
            .OrderByDescending(row => row.PlacedAt).Take(take).Select(FromRow).ToArray();
    }

    internal static bool IsAlreadyCommitted(SQLiteConnection connection, Order order, PaymentSession session)
    {
        var orderRow = connection.Find<OrderRow>(order.Code);
        var sessionRow = connection.Table<PaymentSessionRow>().FirstOrDefault(row => row.OrderCode == order.Code);
        if (orderRow is null)
        {
            if (sessionRow is null) return false;
            if (sessionRow.Id == session.Id && (sessionRow.Status != (int)PaymentSessionStatus.Paid
                || sessionRow.SessionJson == JsonSerializer.Serialize(session))) return false;
            throw new InvalidOperationException("Phiên thanh toán đã được commit với dữ liệu khác.");
        }
        orderRow.VatRate = StoredVatRate(orderRow);
        if (sessionRow is null || sessionRow.Id != session.Id
            || sessionRow.Status != (int)PaymentSessionStatus.Paid
            || sessionRow.SessionJson != JsonSerializer.Serialize(session)
            || JsonSerializer.Serialize(orderRow) != JsonSerializer.Serialize(ToRow(order)))
            throw new InvalidOperationException("Mã đơn đã được commit với dữ liệu khác.");
        return true;
    }

    private static bool IsTransientSqlite(SQLiteException exception) =>
        exception.Message.Contains("busy", StringComparison.OrdinalIgnoreCase)
        || exception.Message.Contains("locked", StringComparison.OrdinalIgnoreCase);

    private static string? SnapshotCustomerId(string json)
    {
        try { return string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<CustomerSnapshot>(json)?.Id; }
        catch (JsonException) { return null; }
    }

    public async Task<CustomerPurchaseSummary> CustomerSummaryAsync(string customerId)
    {
        await ReadyAsync();
        if (string.IsNullOrWhiteSpace(customerId))
            return new CustomerPurchaseSummary(customerId, 0, 0m, null);

        // Browsing is paged, but lifetime metrics must include every paid order.
        var rows = await _db.Table<OrderRow>().ToListAsync();
        var paid = rows.Select(FromRow)
            .Where(order => order.Status == OrderStatus.Paid && order.CustomerSnapshot?.Id == customerId)
            .ToList();
        return new CustomerPurchaseSummary(customerId, paid.Count, paid.Sum(order => order.Total),
            paid.OrderByDescending(order => order.PlacedAt).FirstOrDefault()?.PlacedAt);
    }

    internal static OrderRow ToRow(Order o) => new()
    {
        Code = o.Code,
        PlacedAt = o.PlacedAt.ToString("O"),
        PlacedDate = o.PlacedAt.ToString("yyyy-MM-dd"),
        ItemsJson = JsonSerializer.Serialize(o.Items),
        Subtotal = o.Subtotal,
        DiscountTotal = o.DiscountTotal,
        NetSubtotal = o.NetSalesSubtotal,
        VatRate = o.VatRate,
        VatMode = (int)o.VatMode,
        VatPolicyRevision = o.VatPolicyRevision,
        Tax = o.Tax,
        Total = o.Total,
        Method = (int)o.Method,
        Tendered = o.Tendered,
        Change = o.Change,
        Status = (int)o.Status,
        PaymentsJson = JsonSerializer.Serialize(o.Payments),
        AdjustmentsJson = JsonSerializer.Serialize(o.Adjustments),
        CustomerId = o.CustomerSnapshot?.Id ?? "",
        CustomerSnapshotJson = o.CustomerSnapshot is null ? "" : JsonSerializer.Serialize(o.CustomerSnapshot),
        DiningTableSnapshotJson = o.DiningTableSnapshot is null ? "" : JsonSerializer.Serialize(o.DiningTableSnapshot),
        SalesChannel = (int)o.SalesChannel,
        BranchId = o.BranchId,
        ServiceChargeTotal = o.ServiceChargeTotal,
        TaxableServiceChargeTotal = o.TaxableServiceChargeTotal,
        ServiceChargesJson = JsonSerializer.Serialize(o.ServiceCharges),
        PricingCalculationOrder = o.PricingCalculationOrder,
        ReservationSnapshotJson = o.ReservationSnapshot is null ? "" : JsonSerializer.Serialize(o.ReservationSnapshot),
        Source = (int)o.Source,
        OnlineChannelCode = o.OnlineChannelCode,
        ExternalOrderId = o.ExternalOrderId,
        Customer = o.Customer,
        Note = o.Note,
        CashierId = o.CashierId,
        CashierName = o.CashierName,
        WorkSessionId = o.WorkSessionId,
        RoleId = o.RoleId,
        RoleName = o.RoleName,
    };

    internal static Order FromRow(OrderRow r) => new(
        r.Code,
        DateTimeOffset.Parse(r.PlacedAt),
        JsonSerializer.Deserialize<List<OrderItem>>(r.ItemsJson) ?? [],
        r.Subtotal, StoredVatRate(r), r.Tax, r.Total,
        (PaymentMethod)r.Method, r.Tendered, r.Change,
        (OrderStatus)r.Status, r.Customer, r.Note,
        r.CashierId, r.CashierName, r.WorkSessionId, r.RoleId, r.RoleName,
        StoredPayments(r), r.DiscountTotal, r.NetSubtotal == 0m && r.DiscountTotal == 0m ? r.Subtotal : r.NetSubtotal,
        JsonSerializer.Deserialize<List<PriceAdjustment>>(r.AdjustmentsJson ?? "[]") ?? [],
        string.IsNullOrWhiteSpace(r.CustomerSnapshotJson) ? null : JsonSerializer.Deserialize<CustomerSnapshot>(r.CustomerSnapshotJson),
        string.IsNullOrWhiteSpace(r.DiningTableSnapshotJson) ? null : JsonSerializer.Deserialize<DiningTableSnapshot>(r.DiningTableSnapshotJson),
        (SalesChannel)r.SalesChannel, string.IsNullOrWhiteSpace(r.BranchId) ? "*" : r.BranchId,
        r.ServiceChargeTotal, r.TaxableServiceChargeTotal,
        JsonSerializer.Deserialize<List<AppliedServiceChargeSnapshot>>(r.ServiceChargesJson ?? "[]") ?? [],
        string.IsNullOrWhiteSpace(r.PricingCalculationOrder) ? "BasePrice -> ScheduledPrice -> Discount -> ServiceCharge -> VAT" : r.PricingCalculationOrder,
        string.IsNullOrWhiteSpace(r.ReservationSnapshotJson) ? null : JsonSerializer.Deserialize<ReservationSnapshot>(r.ReservationSnapshotJson),
        (OrderSource)r.Source, r.OnlineChannelCode ?? "", r.ExternalOrderId ?? "",
        r.VatMode == (int)Pos.Core.VatPricingMode.TaxInclusive ? Pos.Core.VatPricingMode.TaxInclusive : Pos.Core.VatPricingMode.TaxExclusive,
        Math.Max(0, r.VatPolicyRevision));

    private async Task EnsureColumnAsync(string table, string column, string definition)
    {
        try
        {
            await _db.ExecuteAsync($"ALTER TABLE {table} ADD COLUMN {column} {definition}");
        }
        catch (SQLiteException ex) when (ex.Message.Contains("duplicate column", StringComparison.OrdinalIgnoreCase))
        {
        }
    }

    private static IReadOnlyList<PaymentLine> StoredPayments(OrderRow row)
    {
        var stored = JsonSerializer.Deserialize<List<PaymentLine>>(row.PaymentsJson ?? "[]") ?? [];
        if (stored.Count > 0) return stored;
        return [new PaymentLine($"legacy-{row.Code}", (PaymentMethod)row.Method, row.Total,
            row.Tendered, row.Change, PaymentLineStatus.Succeeded,
            (PaymentMethod)row.Method == PaymentMethod.Cash ? PaymentConfirmationSource.Cash : PaymentConfirmationSource.Manual,
            DateTimeOffset.Parse(row.PlacedAt), row.CashierId ?? "legacy")];
    }

    internal static void RecordManagerOverrides(SQLiteConnection connection, Order order, DateTimeOffset now)
    {
        foreach (var item in order.Items.Where(x => x.PriceOverride is not null))
        {
            var priceOverride = item.PriceOverride!;
            var id = $"price-override:{priceOverride.Id}:{order.Code}";
            if (connection.Find<PricingAuditRow>(id) is not null) continue;
            var approval = string.IsNullOrWhiteSpace(priceOverride.ApprovedById)
                ? "quyền trực tiếp"
                : $"duyệt {priceOverride.ApprovedByName} ({priceOverride.ApprovedById})";
            connection.Insert(new PricingAuditRow
            {
                Id = id, Action = "PriceOverride", RuleType = "OrderLine", RuleId = item.ProductId,
                RuleVersion = 1, ActorId = priceOverride.ActorId, ActorName = priceOverride.ActorName,
                Timestamp = now.ToString("O"), Reason = priceOverride.Reason,
                SafeSummary = $"{order.Code} · {priceOverride.BeforeUnitPrice:0} -> {priceOverride.AfterUnitPrice:0} VND · {approval}"
            });
        }

        foreach (var item in order.Items.Where(x => x.InventoryOverride is not null))
        {
            var inventoryOverride = item.InventoryOverride!;
            var id = $"inventory-override:{inventoryOverride.Id}:{order.Code}";
            if (connection.Find<PricingAuditRow>(id) is not null) continue;
            connection.Insert(new PricingAuditRow
            {
                Id = id, Action = "InventoryOverride", RuleType = "OrderLine", RuleId = item.ProductId,
                RuleVersion = 1, ActorId = inventoryOverride.RequesterId, ActorName = inventoryOverride.RequesterName,
                Timestamp = now.ToString("O"), Reason = inventoryOverride.Reason,
                SafeSummary = $"{order.Code} · SL {item.Quantity}/{inventoryOverride.Quantity} · duyệt {inventoryOverride.ApproverName} ({inventoryOverride.ApproverId})"
            });
        }
    }

    internal static void FinalizeDiscountSideEffects(SQLiteConnection connection, Order order, PaymentSession session, DateTimeOffset now, LoyaltyPolicy loyaltyPolicy, bool allowLoyaltyEarn)
    {
        foreach (var adjustment in order.Adjustments.Where(item => item.Source == PriceAdjustmentSource.Coupon))
            ConsumeCouponReservation(connection, order, session, adjustment, now);

        var loyaltyAdjustments = order.Adjustments.Where(item => item.Source == PriceAdjustmentSource.Loyalty).ToList();
        if (loyaltyAdjustments.Count > 0 && order.CustomerSnapshot is null)
            throw new InvalidOperationException("Đơn dùng điểm phải có khách hàng thành viên.");
        foreach (var adjustment in loyaltyAdjustments)
            CommitLoyaltyRedemption(connection, order, adjustment, now);

        if (order.CustomerSnapshot is not null)
            if (allowLoyaltyEarn) EarnLoyaltyPoints(connection, order, now, loyaltyPolicy);
    }

    private static void ConsumeCouponReservation(SQLiteConnection connection, Order order, PaymentSession session, PriceAdjustment adjustment, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(adjustment.RuleId) || adjustment.RuleVersion <= 0)
            throw new InvalidOperationException("Coupon trên đơn thiếu thông tin reservation.");
        var reservationRow = connection.Table<CouponReservationRow>()
            .FirstOrDefault(row => row.OrderCode == order.Code
                && row.PaymentSessionId == session.Id
                && row.CouponId == adjustment.RuleId
                && row.CouponVersion == adjustment.RuleVersion)
            ?? throw new InvalidOperationException("Coupon chưa được reserve hoặc đã bị thay đổi trước khi thanh toán.");
        var idempotencyKey = $"coupon-consume:{order.Code}:{reservationRow.Id}";
        if (connection.Table<CouponConsumptionRow>().Any(row => row.IdempotencyKey == idempotencyKey)) return;
        if (reservationRow.Status != (int)CouponReservationStatus.Reserved)
            throw new InvalidOperationException("Reservation coupon không còn khả dụng.");
        if (DateTimeOffset.Parse(reservationRow.ExpiresAt) <= now)
            throw new InvalidOperationException("Reservation coupon đã hết hạn.");
        var coupon = connection.Find<CouponRow>(reservationRow.CouponId)
            ?? throw new InvalidOperationException("Không tìm thấy coupon.");
        if (!coupon.IsActive || coupon.Version != reservationRow.CouponVersion || now < DateTimeOffset.Parse(coupon.StartsAt) || now > DateTimeOffset.Parse(coupon.EndsAt))
            throw new InvalidOperationException("Coupon không còn hiệu lực.");
        var reversedConsumptionIds = connection.Table<CouponReversalRow>().ToList().Select(row => row.ConsumptionId).ToHashSet(StringComparer.Ordinal);
        var consumed = connection.Table<CouponConsumptionRow>().Where(row => row.CouponId == coupon.Id).ToList()
            .Count(row => !reversedConsumptionIds.Contains(row.Id));
        if (coupon.UsageLimit > 0 && consumed >= coupon.UsageLimit)
            throw new InvalidOperationException("Coupon đã hết lượt sử dụng.");
        connection.Insert(new CouponConsumptionRow
        {
            Id = Guid.NewGuid().ToString("N"),
            CouponId = reservationRow.CouponId,
            CouponVersion = reservationRow.CouponVersion,
            OrderCode = order.Code,
            ReservationId = reservationRow.Id,
            IdempotencyKey = idempotencyKey,
            ConsumedAt = now.ToString("O"),
        });
        reservationRow.Status = (int)CouponReservationStatus.Consumed;
        connection.Update(reservationRow);
        InsertDiscountAudit(connection, order, "CouponConsume", adjustment, now, adjustment.CouponCodeMasked ?? "***");
    }

    private static void CommitLoyaltyRedemption(SQLiteConnection connection, Order order, PriceAdjustment adjustment, DateTimeOffset now)
    {
        var customerId = order.CustomerSnapshot?.Id ?? adjustment.Reason;
        var reservations = connection.Table<LoyaltyLedgerEntryRow>()
            .Where(row => row.OrderId == order.Code && row.CustomerId == customerId && row.Type == (int)LoyaltyLedgerEntryType.Reserve)
            .ToList();
        var completed = connection.Table<LoyaltyLedgerEntryRow>()
            .Where(row => row.OrderId == order.Code && row.CustomerId == customerId
                && (row.Type == (int)LoyaltyLedgerEntryType.Release || row.Type == (int)LoyaltyLedgerEntryType.Redeem))
            .ToList();
        if (completed.Any(row => row.ReservationId is null))
            throw new InvalidOperationException("Lịch sử dùng điểm cần đối soát trước khi thanh toán.");
        reservations = reservations.Where(row => !completed.Any(terminal => terminal.ReservationId == row.Id)).ToList();
        if (reservations.Count == 0) throw new InvalidOperationException("Điểm dùng chưa được reserve trước khi thanh toán.");
        if (reservations.Sum(row => -row.Points) != adjustment.RequestedValue)
            throw new InvalidOperationException("Reservation điểm không khớp số điểm dùng.");
        if (reservations.Sum(row => row.MonetaryValue) < adjustment.Amount)
            throw new InvalidOperationException("Reservation điểm không khớp giá trị giảm giá.");
        foreach (var reservation in reservations)
        {
            var idempotencyKey = $"loyalty-commit:{order.Code}:{reservation.Id}";
            if (connection.Table<LoyaltyLedgerEntryRow>().Any(row => row.IdempotencyKey == idempotencyKey)) continue;
            connection.Insert(new LoyaltyLedgerEntryRow
            {
                Id = Guid.NewGuid().ToString("N"),
                CustomerId = reservation.CustomerId,
                OrderId = order.Code,
                Type = (int)LoyaltyLedgerEntryType.Redeem,
                ReservationId = reservation.Id,
                Points = 0,
                MonetaryValue = reservation.MonetaryValue,
                IdempotencyKey = idempotencyKey,
                ActorId = reservation.ActorId,
                WorkSessionId = reservation.WorkSessionId,
                Reason = "Commit dùng điểm sau thanh toán",
                CreatedAt = now.ToString("O"),
            });
        }
        InsertDiscountAudit(connection, order, "LoyaltyRedeem", adjustment, now, $"{adjustment.RequestedValue:0} điểm");
    }

    private static void EarnLoyaltyPoints(SQLiteConnection connection, Order order, DateTimeOffset now, LoyaltyPolicy loyaltyPolicy)
    {
        var customer = order.CustomerSnapshot!;
        var idempotencyKey = $"loyalty-earn:{order.Code}:{customer.Id}";
        if (connection.Table<LoyaltyLedgerEntryRow>().Any(row => row.IdempotencyKey == idempotencyKey)) return;
        var points = loyaltyPolicy.Validate().EarnPoints(order.NetSalesSubtotal, order.ItemCount);
        connection.Insert(new LoyaltyLedgerEntryRow
        {
            Id = Guid.NewGuid().ToString("N"),
            CustomerId = customer.Id,
            OrderId = order.Code,
            Type = (int)LoyaltyLedgerEntryType.Earn,
            Points = points,
            MonetaryValue = 0m,
            IdempotencyKey = idempotencyKey,
            ActorId = order.CashierId ?? "",
            WorkSessionId = order.WorkSessionId ?? "",
            Reason = "Tích điểm sau thanh toán",
            CreatedAt = now.ToString("O"),
        });
    }

    private static void InsertDiscountAudit(SQLiteConnection connection, Order order, string action, PriceAdjustment adjustment, DateTimeOffset now, string safeReference)
    {
        connection.Insert(new DiscountAuditEventRow
        {
            Id = Guid.NewGuid().ToString("N"),
            Action = action,
            QuoteKey = $"order:{order.Code}",
            ActorId = adjustment.ActorId ?? order.CashierId ?? "",
            ActorRoleId = order.RoleId ?? "",
            WorkSessionId = order.WorkSessionId ?? "",
            Timestamp = now.ToString("O"),
            Reason = adjustment.Reason,
            OrderCode = order.Code,
            ApproverId = adjustment.ApproverId,
            Source = (int)adjustment.Source,
            RuleId = adjustment.RuleId,
            RuleVersion = adjustment.RuleVersion,
            BeforeAmount = 0m,
            AfterAmount = adjustment.Amount,
            SafeReference = safeReference,
        });
    }

    private static readonly JsonSerializerOptions LanCashJsonOptions = new(JsonSerializerDefaults.Web);

    private static LanCashPaymentCommand? NormalizeCashCommand(LanCashPaymentCommand command)
    {
        if (command.CommandId == Guid.Empty || string.IsNullOrWhiteSpace(command.BillId) || command.BillId.Length > 128 ||
            command.ExpectedBillRevision < 1 || command.Tendered < 0 || command.Tendered > 1_000_000_000m ||
            decimal.Truncate(command.Tendered) != command.Tendered)
            return null;
        var customer = NormalizeOptionalText(command.CustomerName, 128);
        var note = NormalizeOptionalText(command.Note, 500);
        if (customer == InvalidText || note == InvalidText) return null;
        return command with { BillId = command.BillId.Trim(), CustomerName = customer, Note = note };
    }

    private static string CheckoutCommandJson(LanCheckoutPaymentCommand command) =>
        "checkout.v1:" + JsonSerializer.Serialize(command, LanCashJsonOptions);

    private static LanCheckoutPaymentCommand? NormalizeCheckoutCommand(LanCheckoutPaymentCommand command)
    {
        if (command is null || command.Tender is null || !command.ConfirmedIndependentEdc) return null;
        var tender = command.Tender;
        if (tender.CashAmount < 0 || tender.CardAmount <= 0 || tender.CashTendered < 0 ||
            tender.CashAmount > 1_000_000_000m || tender.CardAmount > 1_000_000_000m ||
            decimal.Truncate(tender.CashAmount) != tender.CashAmount || decimal.Truncate(tender.CardAmount) != tender.CardAmount)
            return null;
        var envelope = NormalizeCashCommand(new(command.CommandId, command.BillId,
            command.ExpectedBillRevision, tender.CashTendered, command.CustomerName, command.Note));
        var reference = NormalizeOptionalText(tender.CardReference, LanCheckoutTenderResolver.MaximumReferenceLength);
        if (envelope is null || reference is null || reference == InvalidText) return null;
        return command with { BillId = envelope.BillId, CustomerName = envelope.CustomerName, Note = envelope.Note,
            Tender = tender with { CardReference = reference } };
    }

    public async Task<LanCashPaymentResult?> FindCheckoutPaymentAsync(LanCheckoutPaymentCommand command,
        string actorId, string shiftId)
    {
        var normalized = NormalizeCheckoutCommand(command);
        if (normalized is null || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId)) return null;
        await ReadyAsync();
        var row = await _db.FindAsync<LanCashPaymentRow>(normalized.CommandId.ToString("D"));
        return row is not null && row.ActorId == actorId && row.ShiftId == shiftId &&
            row.CommandJson == CheckoutCommandJson(normalized)
            ? ToCashResult(row, LanCashPaymentOutcome.Replayed) : null;
    }

    private const string InvalidText = "\u0000INVALID";

    private static string? NormalizeOptionalText(string? value, int max)
    {
        if (value is null) return null;
        var trimmed = value.Trim();
        if (trimmed.Length == 0) return null;
        if (trimmed.Length > max || trimmed.Any(char.IsControl)) return InvalidText;
        return trimmed;
    }

    private static bool CashBillIsSupported(SQLiteConnection connection, Cart cart, string orderCode)
    {
        if (cart.Total <= 0 || cart.Adjustments.Count != 0 || cart.AppliedPrices.Count != 0 ||
            cart.AppliedServiceCharges.Count != 0 || cart.PriceOverrides.Count != 0)
            return false;
        if (!TableReadyForLanCash(connection, cart.DiningTable, orderCode, out _)) return false;
        foreach (var line in cart.Lines)
        {
            if (line.SelectedOptions.Count != 0 || line.IsCombo || line.InventoryOverride is not null ||
                line.OverrideUnitPrice is not null || line.ScheduledUnitPrice is not null ||
                line.PreparationStatus != PreparationLineStatus.New || !string.IsNullOrEmpty(line.Note))
                return false;
            if (connection.Find<ProductRow>(line.Product.Id) is not { IsAvailable: true, IsArchived: false } product ||
                product.Price != line.Product.Price ||
                connection.Table<ProductOptionAssignmentRow>().Any(option => option.ProductId == line.Product.Id))
                return false;
            if (!string.IsNullOrWhiteSpace(product.CategoryId))
            {
                var category = connection.Find<CategoryRow>(product.CategoryId);
                if (category is null || category.IsArchived) return false;
            }
        }
        return true;
    }

    private static bool TableReadyForLanCash(SQLiteConnection connection, DiningTableSnapshot? table, string orderCode,
        out DiningTableRow? tableRow)
    {
        tableRow = null;
        if (table is null) return true;
        tableRow = connection.Find<DiningTableRow>(table.TableId);
        if (tableRow is null || tableRow.IsArchived || tableRow.CurrentOrderCode != orderCode ||
            tableRow.Status is not ((int)DiningTableStatus.Occupied or (int)DiningTableStatus.AwaitingPayment))
            return false;
        var area = connection.Find<DiningAreaRow>(tableRow.AreaId);
        return area is not null && !area.IsArchived && area.Id == table.AreaId;
    }

    private static string? SettleTableAfterLanCash(SQLiteConnection connection, DiningTableSnapshot? table, string orderCode,
        string actorId, string shiftId, DateTimeOffset now)
    {
        if (table is null) return null;
        if (!TableReadyForLanCash(connection, table, orderCode, out var row) || row is null)
            throw new InvalidOperationException("Bàn đã đổi trạng thái trước khi thanh toán.");
        row.Status = (int)DiningTableStatus.NeedsCleaning;
        row.CurrentOrderCode = orderCode;
        row.UpdatedAt = SqliteDiningTableStore.NextRevision(row.UpdatedAt).ToString("O");
        connection.Update(row);
        SqliteLanWorkspaceStore.Append(connection, "table", row.Id, row.UpdatedAt, "table.status_changed");
        connection.Insert(new DiningTableAuditEventRow
        {
            Id = Guid.NewGuid().ToString("N"),
            Action = (int)DiningTableAuditAction.StatusChanged,
            OccurredAt = now.ToString("O"),
            ActorId = actorId,
            WorkSessionId = shiftId,
            SourceTableId = row.Id,
            SourceOrderCode = orderCode,
            TargetTableId = row.Id,
            TargetOrderCode = orderCode,
            Details = "LAN cash payment settled table to cleaning"
        });
        return row.UpdatedAt;
    }

    private static LanCashPaymentResult ToCashResult(LanCashPaymentRow row, LanCashPaymentOutcome outcome) => new(
        outcome,
        row.OrderCode,
        row.PaymentSessionId,
        row.BillId,
        row.ResultBillRevision,
        string.IsNullOrWhiteSpace(row.TableId) ? null : row.TableId,
        string.IsNullOrWhiteSpace(row.ResultTableRevision) ? null : row.ResultTableRevision,
        row.Total,
        row.Tendered,
        row.Change,
        DateTimeOffset.Parse(row.PaidAt));

    private async Task BackfillPaymentAttemptProviderIndexAsync()
    {
        var incomplete = await _db.Table<PaymentAttemptIndexRow>().Where(row => row.Provider == "").ToListAsync();
        if (incomplete.Count == 0) return;
        var attempts = (await _db.Table<PaymentSessionRow>().ToListAsync())
            .Select(row => JsonSerializer.Deserialize<PaymentSession>(row.SessionJson))
            .Where(session => session is not null)
            .Cast<PaymentSession>()
            .SelectMany(session => session.Lines.SelectMany(line => line.Attempts))
            .ToDictionary(attempt => attempt.Id);
        await _db.RunInTransactionAsync(connection =>
        {
            foreach (var row in incomplete)
                if (attempts.TryGetValue(row.Id, out var attempt))
                {
                    row.Provider = attempt.Provider;
                    row.ProviderReference = attempt.ProviderReference;
                    connection.Update(row);
                }
        });
    }

    internal static void SaveSession(SQLiteConnection connection, PaymentSession session, bool committingOrder)
    {
        var billRow = connection.Table<OpenBillRow>().FirstOrDefault(row => row.OrderCode == session.OrderCode);
        if (billRow is not null)
        {
            var bill = SqliteOpenBillStore.FromRow(billRow);
            var cart = bill.RestoreCart();
            if (bill.State is not (OpenBillState.Open or OpenBillState.PaymentInProgress)
                || cart.PaymentSnapshotKey() != session.SnapshotKey || cart.Total != session.Total)
                throw new InvalidOperationException("Bill đã thay đổi hoặc đóng. Không thể thanh toán snapshot cũ.");
            // Provider polling may fully fund the payment session before the paid order transaction starts.
            // Keep the bill locked until SavePaidAsync commits the order and all financial side effects atomically.
            var state = committingOrder && session.Status == PaymentSessionStatus.Paid
                ? OpenBillState.Paid
                : OpenBillState.PaymentInProgress;
            if (state != bill.State)
            {
                var locked = bill with { State = state, Revision = bill.Revision + 1 };
                connection.Update(SqliteOpenBillStore.ToRow(locked));
                SqliteOpenBillStore.WriteAudit(connection, locked, session.CashierId, session.WorkSessionId);
            }
        }
        var json = JsonSerializer.Serialize(session);
        var existingRow = connection.Table<PaymentSessionRow>().FirstOrDefault(row => row.Id == session.Id);
        if (existingRow is not null)
        {
            var existing = JsonSerializer.Deserialize<PaymentSession>(existingRow.SessionJson)
                ?? throw new InvalidOperationException("Không đọc được phiên thanh toán đã lưu.");
            if (existingRow.SessionJson == json) return;
            if (session.Version <= existing.Version)
                throw new InvalidOperationException("Phiên thanh toán đã được cập nhật bởi một thao tác khác.");
            if (existing.Status == PaymentSessionStatus.Paid)
                throw new InvalidOperationException("Phiên thanh toán đã hoàn tất và không thể thay đổi.");
        }

        foreach (var attempt in session.Lines.SelectMany(line => line.Attempts))
        {
            var transactionId = string.IsNullOrWhiteSpace(attempt.ProviderTransactionId) ? null : attempt.ProviderTransactionId;
            var duplicateKey = connection.Table<PaymentAttemptIndexRow>().FirstOrDefault(row => row.IdempotencyKey == attempt.IdempotencyKey && row.Id != attempt.Id);
            var duplicateTransaction = transactionId is null ? null : connection.Table<PaymentAttemptIndexRow>().FirstOrDefault(row => row.ProviderTransactionId == transactionId && row.Id != attempt.Id);
            if (duplicateKey is not null || duplicateTransaction is not null)
                throw new InvalidOperationException("Phát hiện payment attempt trùng idempotency key hoặc mã giao dịch provider.");

            connection.InsertOrReplace(new PaymentAttemptIndexRow
            {
                Id = attempt.Id,
                IdempotencyKey = attempt.IdempotencyKey,
                ProviderTransactionId = transactionId,
                Provider = attempt.Provider,
                ProviderReference = attempt.ProviderReference,
                SessionId = session.Id
            });
        }
        connection.InsertOrReplace(new PaymentSessionRow
        {
            Id = session.Id,
            OrderCode = session.OrderCode,
            Status = (int)session.Status,
            SessionJson = json,
            UpdatedAt = session.UpdatedAt.ToString("O")
        });
    }

    private static decimal StoredVatRate(OrderRow row) =>
        Vat.ValidateRate(row.VatRate == 0m && row.Tax > 0m && row.Subtotal > 0m
            ? row.Tax / row.Subtotal
            : row.VatRate);
}
