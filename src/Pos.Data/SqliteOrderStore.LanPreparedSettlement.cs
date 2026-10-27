using System.Globalization;
using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

/// <summary>
/// Settles a session created by <c>SqliteOpenBillStore.PrepareCheckoutAsync</c>. The existing PayCash/PayCheckout
/// path is deliberately untouched: it keeps rejecting every saved session. This path instead loads the stored session,
/// proves actor/shift/status/version/snapshot/total, applies the tender to THAT session and commits order, session,
/// bill, table, ledgers, audit/journal and the exact immutable receipt in one SQLite transaction.
/// The receipt reuses <c>lan_cash_payment_commands</c> (distinct "prepared-settle.v1:" intent prefix), so a CommandId
/// can never be replayed across cash, checkout and prepared-settlement receipt types.
/// </summary>
public sealed partial class SqliteOrderStore : ILanPreparedSettlementStore
{
    private const string PreparedSettleIntentPrefix = "prepared-settle.v1:";

    public async Task<LanCashPaymentResult> SettlePreparedCheckoutAsync(LanSettlePreparedCheckoutCommand command,
        string actorId, string shiftId)
    {
        var normalized = LanPreparedSettlementValidation.Normalize(command);
        if (normalized is null || !LanPreparedSettlementValidation.IsIdentity(actorId, shiftId))
            return new(LanCashPaymentOutcome.Invalid);
        await ReadyAsync();
        // Same lazy, idempotent catalogue/settings schema the draft/preparation stores rely on.
        await _db.CreateTableAsync<SettingRow>();
        await _db.CreateTableAsync<ProductRow>();
        await _db.CreateTableAsync<OptionGroupRow>();
        await _db.CreateTableAsync<OptionValueRow>();

        // Identical side-effect policy inputs to PayCheckoutCoreAsync.
        var settingsStore = new SqliteSettingsStore(_databasePath);
        var loyaltyPolicy = await settingsStore.GetLoyaltyPolicyAsync();
        var users = (await ((IUserStore)new SqliteUserStore(_databasePath)).AllAsync())
            .ToDictionary(user => user.Id, StringComparer.Ordinal);
        LicenseStatus? license = null; // Licence enforcement removed: never read distribution state on the money path.
        var inventoryLicensed = license is null || SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Inventory);
        var allowLoyaltyEarn = license is null || SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Loyalty);
        var promotionsLicensed = license is null || SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Promotions);
        // Prepare inventory schema from the pre-read snapshot. The authoritative enable/disable decision itself is
        // re-read inside the settlement transaction below and shared by preflight + stock recording. If an operator
        // enables inventory in the narrow gap before that transaction and schema was absent, preflight fails closed;
        // the next settlement attempt prepares the schema before accepting the sale.
        var configuredFeatures = await settingsStore.GetFeatureToggleSettingsAsync();
        if (inventoryLicensed && configuredFeatures.InventoryEnabled && configuredFeatures.RecipeEnabled)
            await new SqliteInventoryStore(_databasePath).ReadyForSharedTransactionAsync();

        var result = new LanCashPaymentResult(LanCashPaymentOutcome.Conflict);
        await _commitPipeline.ExecuteAsync(async _ =>
        {
            _faultInjector?.ThrowIfRequested(OrderCommitFaultPoint.BeforeTransaction);
            await _db.RunInTransactionAsync(connection =>
            {
                var key = normalized.CommandId.ToString("D");
                var commandJson = PreparedSettleCommandJson(normalized);

                // 1. Immutable exact receipt wins over every current state; changed intent is rejected before any CAS.
                var existingReceipt = connection.Find<LanCashPaymentRow>(key);
                if (existingReceipt is not null)
                {
                    result = existingReceipt.ActorId == actorId && existingReceipt.ShiftId == shiftId &&
                        existingReceipt.CommandJson == commandJson
                        ? ToCashResult(existingReceipt, LanCashPaymentOutcome.Replayed)
                        : new(LanCashPaymentOutcome.ChangedIntent);
                    return;
                }
                if (LedgerHasCommand(connection, "lan_qr_preparation_commands", key) ||
                    LedgerHasCommand(connection, "lan_checkout_preparation_commands", key))
                { result = new(LanCashPaymentOutcome.ChangedIntent); return; }

                // 2. Bill CAS: still the PaymentInProgress bill locked by preparation, at the observed revision.
                var row = connection.Find<OpenBillRow>(normalized.BillId);
                if (row is null) { result = new(LanCashPaymentOutcome.Missing); return; }
                if (row.Revision != normalized.ExpectedBillRevision || row.State != (int)OpenBillState.PaymentInProgress ||
                    connection.Find<OrderRow>(row.OrderCode) is not null)
                { result = PreparedConflict(); return; }

                // 3. Stored session CAS: this settles the authoritative stored session, never a new one.
                var sessionRow = connection.Table<PaymentSessionRow>().FirstOrDefault(item => item.OrderCode == row.OrderCode);
                if (sessionRow is null || sessionRow.Id != normalized.SessionId ||
                    sessionRow.Status != (int)PaymentSessionStatus.AwaitingPayment)
                { result = PreparedConflict(); return; }
                PaymentSession? stored;
                try { stored = JsonSerializer.Deserialize<PaymentSession>(sessionRow.SessionJson); }
                catch (JsonException) { stored = null; }
                if (stored is null || stored.Id != sessionRow.Id || stored.OrderCode != row.OrderCode ||
                    stored.Status != PaymentSessionStatus.AwaitingPayment || stored.Version != normalized.ExpectedSessionVersion ||
                    stored.CashierId != actorId || stored.WorkSessionId != shiftId || stored.Lines.Count != 0)
                { result = PreparedConflict(); return; }

                var bill = SqliteOpenBillStore.FromRow(row);
                var cart = bill.RestoreCart();
                if (string.IsNullOrEmpty(stored.SnapshotKey) || cart.PaymentSnapshotKey() != stored.SnapshotKey ||
                    cart.Total != stored.Total)
                { result = PreparedConflict(); return; }
                FeatureToggleSettings settlementFeatures;
                try
                {
                    settlementFeatures = SqliteOpenBillStore.CurrentServerFeatureToggles(connection);
                    if (!inventoryLicensed)
                        settlementFeatures = settlementFeatures with { InventoryEnabled = false, RecipeEnabled = false };
                }
                catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException)
                { result = new(LanCashPaymentOutcome.Invalid, BillId: row.Id, BillRevision: row.Revision); return; }
                if (!PreparedBillIsSupported(connection, bill, cart, row.OrderCode, users, actorId, inventoryLicensed,
                        promotionsLicensed, settlementFeatures))
                { result = PreparedConflict(); return; }

                // 4. Server payment settings are authoritative for which tender parts may be used. Fail closed.
                try
                {
                    var raw = connection.Find<SettingRow>("payment-settings")?.TextValue;
                    var settings = raw is null ? new PaymentSettings() :
                        JsonSerializer.Deserialize<PaymentSettings>(raw) ?? throw new InvalidOperationException("Invalid payment settings.");
                    if (!Enum.IsDefined(settings.CardMode)) throw new InvalidOperationException("Invalid card mode.");
                    settings.Validate();
                    if (normalized.Tender.CashAmount > 0m && !settings.CashEnabled ||
                        normalized.Tender.CardAmount > 0m && (!settings.CardEnabled || settings.CardMode != EdcMode.Independent))
                    { result = new(LanCashPaymentOutcome.Invalid, BillId: row.Id, BillRevision: row.Revision); return; }
                }
                catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException)
                { result = new(LanCashPaymentOutcome.Invalid, BillId: row.Id, BillRevision: row.Revision); return; }

                // 5. Tender mutates the stored session; the allocation must exactly equal the stored total.
                var paidAt = DateTimeOffset.Now;
                PaymentSession paid;
                Order order;
                try
                {
                    paid = LanPreparedTenderResolver.Apply(stored, normalized.Tender, paidAt);
                    order = Order.FromPaymentSession(cart, row.OrderCode, paidAt, paid,
                        normalized.CustomerName ?? "", normalized.Note ?? "");
                }
                catch (InvalidOperationException)
                { result = new(LanCashPaymentOutcome.Invalid, BillId: row.Id, BillRevision: row.Revision); return; }
                catch (ArgumentException)
                { result = new(LanCashPaymentOutcome.Invalid, BillId: row.Id, BillRevision: row.Revision); return; }

                // 6. Same atomic side effects as PayCheckoutCoreAsync.
                connection.Insert(ToRow(order));
                SaveSession(connection, paid, committingOrder: true); // bill -> Paid (+1 revision), audit, bill journal
                FinalizeDiscountSideEffects(connection, order, paid, paidAt, loyaltyPolicy, allowLoyaltyEarn);
                RecordManagerOverrides(connection, order, paidAt);
                SqliteReservationStore.ApplyDeposits(connection, order, paid, paidAt);
                SqliteCashLedgerStore.RecordPayment(connection, order);
                SqliteInventoryStore.RecordSale(connection, order, settlementFeatures);

                var paidBill = connection.Find<OpenBillRow>(row.Id) ?? throw new InvalidOperationException("Bill missing during payment commit.");
                if (paidBill.State != (int)OpenBillState.Paid || paidBill.Revision != row.Revision + 1)
                    throw new InvalidOperationException("Bill payment state was not committed atomically.");
                var tableRevision = SettleTableAfterLanCash(connection, cart.DiningTable, row.OrderCode, actorId, shiftId, paidAt);
                SqliteLanWorkspaceStore.Append(connection, "payment", paid.Id,
                    paid.Version.ToString(CultureInfo.InvariantCulture), "payment.checkout.applied");
                var receipt = new LanCashPaymentRow
                {
                    CommandId = key,
                    CommandJson = commandJson,
                    ActorId = actorId,
                    ShiftId = shiftId,
                    OrderCode = order.Code,
                    PaymentSessionId = paid.Id,
                    BillId = row.Id,
                    ExpectedBillRevision = normalized.ExpectedBillRevision,
                    ResultBillRevision = paidBill.Revision,
                    TableId = cart.DiningTable?.TableId ?? "",
                    ResultTableRevision = tableRevision ?? "",
                    Total = cart.Total,
                    Tendered = normalized.Tender.CashTendered,
                    Change = paid.Lines.Sum(line => line.Change),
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

    /// <summary>Read-only exact receipt lookup: no ReadyAsync, no table creation, no repair. Null = unresolved.</summary>
    public Task<LanCashPaymentResult?> FindPreparedCheckoutSettlementAsync(LanSettlePreparedCheckoutCommand command,
        string actorId, string shiftId)
    {
        var normalized = LanPreparedSettlementValidation.Normalize(command);
        if (normalized is null || !LanPreparedSettlementValidation.IsIdentity(actorId, shiftId) ||
            !File.Exists(_databasePath)) return Task.FromResult<LanCashPaymentResult?>(null);
        using var connection = new SQLiteConnection(_databasePath, SQLiteOpenFlags.ReadOnly);
        if (connection.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='lan_cash_payment_commands'") == 0)
            return Task.FromResult<LanCashPaymentResult?>(null);
        var row = connection.Find<LanCashPaymentRow>(normalized.CommandId.ToString("D"));
        return Task.FromResult(row is not null && row.ActorId == actorId && row.ShiftId == shiftId &&
            row.CommandJson == PreparedSettleCommandJson(normalized)
            ? ToCashResult(row, LanCashPaymentOutcome.Replayed) : null);
    }

    private static LanCashPaymentResult PreparedConflict() =>
        // Conflict is outcome-only on the Client protocol; do not disclose bill identity/revision for a stale intent.
        new(LanCashPaymentOutcome.Conflict);

    private static string PreparedSettleCommandJson(LanSettlePreparedCheckoutCommand command) =>
        PreparedSettleIntentPrefix + JsonSerializer.Serialize(command, LanCashJsonOptions);

    // Table names are compile-time constants; the lookup never creates the ledger.
    private static bool LedgerHasCommand(SQLiteConnection connection, string table, string commandId) =>
        connection.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=?", table) != 0 &&
        connection.ExecuteScalar<int>($"SELECT COUNT(*) FROM {table} WHERE CommandId=?", commandId) != 0;

    /// <summary>
    /// Settlement policy for a PREPARED saved draft. Discounts are rebuilt from current Server rules; coupon holds,
    /// loyalty reservations and inventory movements finalize atomically with the order. Combos, price overrides and
    /// kitchen preparation-state remain fail-closed until their dedicated protocols are implemented.
    /// </summary>
    private static bool PreparedBillIsSupported(SQLiteConnection connection, OpenBill bill, Cart cart, string orderCode,
        IReadOnlyDictionary<string, UserAccount> users, string actorId, bool inventoryLicensed, bool promotionsLicensed,
        FeatureToggleSettings settlementFeatures)
    {
        if (cart.Total <= 0 || cart.PriceOverrides.Count != 0) return false;
        if (!SqliteOpenBillStore.ServerPricingMatchesStored(connection, cart) ||
            !SqliteOpenBillStore.ServerDiscountsMatchStored(connection, cart, users, DateTimeOffset.UtcNow, promotionsLicensed) ||
            !SqliteOpenBillStore.InventorySaleCanPrepare(connection, cart, orderCode,
                users.GetValueOrDefault(actorId), inventoryLicensed, settlementFeatures)) return false;
        var snapshot = LanSalesBillSnapshot.FromBill(bill);
        if (snapshot is null) return false;
        try { snapshot.RestoreBill(); }
        catch (InvalidOperationException) { return false; }
        catch (ArgumentException) { return false; }
        if (!TableReadyForLanCash(connection, cart.DiningTable, orderCode, out _)) return false;

        var groups = connection.Table<OptionGroupRow>().ToList().Select(group => new MenuOptionGroup(
            group.Id, group.Label, Enum.TryParse<OptionSelectionMode>(group.Mode, out var mode) ? mode : (OptionSelectionMode)(-1),
            group.MinSelections, group.MaxSelections, group.SortOrder, group.IsAvailable, group.IsArchived,
            connection.Table<OptionValueRow>().Where(value => value.GroupId == group.Id).ToList()
                .Select(value => new MenuOptionValue(value.Id, value.Label, value.PriceAdjustment, value.SortOrder,
                    value.IsAvailable, value.IsArchived, value.IsDefault)).ToArray())).ToArray();
        foreach (var line in cart.Lines)
        {
            if (line.IsCombo || line.InventoryOverride is not null || line.OverrideUnitPrice is not null ||
                line.PriceOverride is not null || line.PreparationStatus != PreparationLineStatus.New) return false;
            if (connection.Find<ProductRow>(line.Product.Id) is not { IsAvailable: true, IsArchived: false } product ||
                product.Price != line.Product.Price) return false;
            if (!string.IsNullOrWhiteSpace(product.CategoryId) &&
                connection.Find<CategoryRow>(product.CategoryId) is not { IsActive: true, IsArchived: false }) return false;

            var assignments = connection.Table<ProductOptionAssignmentRow>().Where(option => option.ProductId == product.Id)
                .ToList().Select(option => new ProductOptionAssignment(option.ProductId, option.OptionGroupId,
                    option.SortOrder, option.IsRequired)).ToArray();
            var resolved = LanBillOptionSelectionResolver.Resolve(product.Id, assignments, groups,
                line.SelectedOptions.Select(option => new LanBillOptionSelection(option.GroupId, option.ValueId)).ToArray());
            if (resolved is null || !SameOptions(resolved, line.SelectedOptions)) return false;
        }
        return true;
    }

    private static bool SameOptions(IReadOnlyList<CartSelectedOption> live, IReadOnlyList<CartSelectedOption> saved)
    {
        if (live.Count != saved.Count) return false;
        var left = live.OrderBy(option => option.GroupId, StringComparer.Ordinal).ThenBy(option => option.ValueId, StringComparer.Ordinal).ToArray();
        var right = saved.OrderBy(option => option.GroupId, StringComparer.Ordinal).ThenBy(option => option.ValueId, StringComparer.Ordinal).ToArray();
        return left.Zip(right).All(pair => pair.First.GroupId == pair.Second.GroupId &&
            pair.First.ValueId == pair.Second.ValueId && pair.First.PriceAdjustment == pair.Second.PriceAdjustment);
    }
}
