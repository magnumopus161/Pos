using System.Globalization;
using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("lan_draft_bill_commands")]
internal sealed class LanDraftBillCommandRow
{
    [PrimaryKey] public string CommandId { get; set; } = "";
    public string CommandJson { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string ShiftId { get; set; } = "";
    public string BillId { get; set; } = "";
    public string OrderCode { get; set; } = "";
    public int Revision { get; set; }
    public decimal Total { get; set; }
    public decimal VatRate { get; set; }
    public int VatMode { get; set; }
    public long VatPolicyRevision { get; set; }
    public string ServiceMode { get; set; } = "";
}

public sealed partial class SqliteOpenBillStore : ILanDraftBillStore
{
    public async Task<LanDraftBillResult> SaveDraftBillAsync(LanSaveDraftBillCommand command, string actorId, string shiftId,
        bool promotionsAllowed = true, bool loyaltyAllowed = false)
    {
        if (!LanDraftBillValidation.IsValid(command) || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId))
            return new(LanDraftBillOutcome.Invalid);
        // Freeze the input before awaits; no caller-owned mutable lists may change the persisted intent.
        var json = JsonSerializer.Serialize(command);
        command = JsonSerializer.Deserialize<LanSaveDraftBillCommand>(json)!;
        if (!LanDraftBillValidation.IsValid(command)) return new(LanDraftBillOutcome.Invalid);
        await ReadyAsync();
        await _db.CreateTableAsync<ProductRow>();
        await _db.CreateTableAsync<CategoryRow>();
        await _db.CreateTableAsync<ProductOptionAssignmentRow>();
        await _db.CreateTableAsync<OptionGroupRow>();
        await _db.CreateTableAsync<OptionValueRow>();
        await _db.CreateTableAsync<SettingRow>();
        await _db.CreateTableAsync<LanTableReservationRow>();
        await _db.CreateTableAsync<ReservationRow>();
        await _db.CreateTableAsync<ReservationDepositRow>();
        await _db.CreateTableAsync<CustomerRow>();
        await _db.CreateTableAsync<CouponRow>();
        await _db.CreateTableAsync<CouponReservationRow>();
        await _db.CreateTableAsync<CouponConsumptionRow>();
        await _db.CreateTableAsync<CouponReversalRow>();
        await _db.CreateTableAsync<PromotionRuleRow>();
        await _db.CreateTableAsync<LoyaltyLedgerEntryRow>();
        await _db.CreateTableAsync<DiscountAuditEventRow>();
        await _db.CreateTableAsync<LanDraftBillCommandRow>();
        // Permission-bearing calculations use the actor's real Server account; caller-supplied approval claims are never read.
        var actorAccount = await ((IUserStore)new SqliteUserStore(databasePath)).FindByIdAsync(actorId);
        if ((command.Discounts is { Count: > 0 } || command.LoyaltyPoints is not null) && actorAccount is null)
            return new(LanDraftBillOutcome.Invalid);
        var result = new LanDraftBillResult(LanDraftBillOutcome.Conflict);
        await _db.RunInTransactionAsync(connection =>
        {
            var receipt = connection.Find<LanDraftBillCommandRow>(command.CommandId.ToString("D"));
            if (receipt is not null)
            {
                result = receipt.ActorId == actorId && receipt.ShiftId == shiftId && receipt.CommandJson == json
                    ? DraftReceipt(receipt) : new(LanDraftBillOutcome.Invalid);
                return;
            }
            if (!promotionsAllowed && command.CouponId is not null)
            { result = new(LanDraftBillOutcome.Invalid); return; }
            DiningTableRow? table = null;
            DiningAreaRow? area = null;
            LanTableReservationRow? reservation = null;
            ReservationRow? booking = null;
            if (command.TableId is not null)
            {
                table = connection.Find<DiningTableRow>(command.TableId);
                var reservationKey = command.ReservationId!.Value.ToString("D");
                reservation = connection.Find<LanTableReservationRow>(reservationKey);
                if (table is null || table.IsArchived || table.Status != (int)DiningTableStatus.Occupied ||
                    table.UpdatedAt != command.ExpectedTableRevision) return;
                area = connection.Find<DiningAreaRow>(table.AreaId);
                if (area is null || area.IsArchived) return;
                if (reservation is not null)
                {
                    if (!string.IsNullOrEmpty(table.CurrentOrderCode) || table.ReservationId != reservationKey ||
                        table.ReservationActorId != actorId || table.ReservationShiftId != shiftId ||
                        reservation is not { State: 0 } || reservation.ActorId != actorId ||
                        reservation.ShiftId != shiftId || reservation.CurrentTableId != table.Id) return;
                }
                else
                {
                    // A booking seated by the shared reservations page: no LAN table reservation exists, the table
                    // already carries that booking's order code, and the command's reservation id IS the booking, so
                    // ownership is provable without a new column. A booking-bearing cart without that proof is refused.
                    // Bookings are stored with their id in "N" form while LAN reservations use "D", so both are looked up.
                    booking = connection.Find<ReservationRow>(reservationKey) ??
                        connection.Find<ReservationRow>(command.ReservationId.Value.ToString("N"));
                    if (booking is null) return;
                    if (booking.Status != (int)ReservationStatus.Seated ||
                        booking.TableId != table.Id || string.IsNullOrWhiteSpace(booking.OrderCode) ||
                        booking.OrderCode != table.CurrentOrderCode || !string.IsNullOrEmpty(table.ReservationId)) return;
                }
            }
            // Published pricing and automatic promotions are recomputed from current Server rules. Inventory is a
            // payment-time concern; malformed policy settings fail closed, while drafts never consume stock.
            if (HasInvalidInventorySettings(connection)) { result = new(LanDraftBillOutcome.Invalid); return; }
            var cart = new Cart();
            VatPolicy vatPolicy;
            try { vatPolicy = SqliteSettingsStore.ReadVatPolicy(connection).Validate(); }
            catch (Exception exception) when (exception is InvalidDataException or ArgumentException or InvalidOperationException)
            { result = new(LanDraftBillOutcome.Invalid); return; } // Malformed policy fails closed; never assume a formula.
            var vat = vatPolicy.Rate;
            // A displayed revision that is no longer current is refused, never silently repriced. Nothing is persisted,
            // so the Client may discard this intent, review the refreshed quote and submit a NEW intent.
            if (command.VatPolicyRevision is { } displayed && displayed != vatPolicy.Revision)
            {
                result = new(LanDraftBillOutcome.VatPolicyChanged, VatRate: vatPolicy.Rate, VatMode: vatPolicy.Mode,
                    VatPolicyRevision: vatPolicy.Revision);
                return;
            }
            cart.SetVatPolicy(vatPolicy);
            // Explicit bounded token wins; a missing token is legacy inference (table ⇒ dine-in, no table ⇒ takeaway).
            // "dinein" without a table is unassigned dine-in ("Tại chỗ"): priced as dine-in, zero table writes.
            cart.SetSalesChannel(command.ServiceMode == LanServiceModeTokens.DineIn || table is not null
                ? SalesChannel.DineIn : SalesChannel.Takeaway);
            try
            {
                var (priceBooks, serviceCharges) = CurrentServerPricingRules(connection);
                cart.ConfigurePricing(priceBooks, serviceCharges);
            }
            catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException or NullReferenceException)
            { result = new(LanDraftBillOutcome.Invalid); return; }
            var groups = connection.Table<OptionGroupRow>().ToList().Select(group => new MenuOptionGroup(
                group.Id, group.Label, Enum.TryParse<OptionSelectionMode>(group.Mode, out var mode) ? mode : (OptionSelectionMode)(-1),
                group.MinSelections, group.MaxSelections, group.SortOrder, group.IsAvailable, group.IsArchived,
                connection.Table<OptionValueRow>().Where(value => value.GroupId == group.Id).ToList()
                    .Select(value => new MenuOptionValue(value.Id, value.Label, value.PriceAdjustment, value.SortOrder,
                        value.IsAvailable, value.IsArchived, value.IsDefault)).ToArray())).ToArray();
            foreach (var line in command.Lines)
            {
                var product = connection.Find<ProductRow>(line.ProductId);
                if (product is null || product.IsArchived || !product.IsAvailable || product.Price < 0 ||
                    product.CategoryId is { Length: > 0 } categoryId &&
                    connection.Find<CategoryRow>(categoryId) is not { IsActive: true, IsArchived: false })
                { result = new(LanDraftBillOutcome.Invalid); return; }
                var assignments = connection.Table<ProductOptionAssignmentRow>().Where(value => value.ProductId == product.Id)
                    .ToList().Select(value => new ProductOptionAssignment(value.ProductId, value.OptionGroupId, value.SortOrder, value.IsRequired)).ToArray();
                var selections = line.Selections.Select(selection => new LanBillOptionSelection(selection.GroupId, selection.ValueId)).ToArray();
                var selected = LanBillOptionSelectionResolver.Resolve(product.Id, assignments, groups, selections);
                if (selected is null || product.Price + selected.Sum(option => option.PriceAdjustment) < 0)
                { result = new(LanDraftBillOutcome.Invalid); return; }
                cart.AddConfigured(new Product(product.Id, product.Name, product.Price, product.Category, product.Image,
                    product.IsAvailable, product.IsArchived, product.CategoryId), selected, line.Note, line.Quantity);
                if (cart.Lines.Any(item => item.Quantity > 100)) { result = new(LanDraftBillOutcome.Invalid); return; }
            }
            if (command.CustomerId is { } customerId)
            {
                if (actorAccount is null ||
                    !actorAccount.Permissions.Contains(PosPermission.CustomersLookup) &&
                    !actorAccount.Permissions.Contains(PosPermission.CustomersManage))
                { result = new(LanDraftBillOutcome.Invalid); return; }
                var customer = connection.Find<CustomerRow>(customerId);
                if (customer is null || customer.Status != (int)CustomerStatus.Active ||
                    string.IsNullOrWhiteSpace(customer.DisplayName) || string.IsNullOrWhiteSpace(customer.NormalizedPhone))
                { result = new(LanDraftBillOutcome.Invalid); return; }
                cart.AttachCustomer(new Customer(customer.Id, customer.NormalizedPhone, customer.DisplayName,
                    customer.TierName, CustomerStatus.Active).ToSnapshot());
            }
            // A seated booking already owns its code. Otherwise, an optional requested code must still equal the current
            // Server issuer's next value; this lets a Client bind a loyalty reservation without trusting its own code claim.
            if (booking is not null && command.RequestedOrderCode is not null && command.RequestedOrderCode != booking.OrderCode)
            { result = new(LanDraftBillOutcome.Invalid); return; }
            var code = booking?.OrderCode ?? command.RequestedOrderCode ?? "LAN-" + Guid.NewGuid().ToString("N").ToUpperInvariant();
            if (connection.Find<OrderRow>(code) is not null ||
                connection.Table<PaymentSessionRow>().Any(item => item.OrderCode == code) ||
                connection.Table<OpenBillRow>().Any(item => item.OrderCode == code)) return;
            if (booking is null && command.RequestedOrderCode is not null &&
                !string.Equals(command.RequestedOrderCode, CurrentServerNextOrderCode(connection), StringComparison.Ordinal))
            { result = new(LanDraftBillOutcome.Invalid); return; }
            cart.AssignOrderCode(code);
            if (table is not null) cart.AttachDiningTable(new(table.Id, table.Name, area!.Id, area.Name));
            if (booking is not null)
                cart.AttachReservation(new(booking.Id, booking.CustomerName, CustomerPrivacy.MaskPhone(booking.NormalizedPhone),
                    table!.Id, table.Name, area!.Id, area.Name, SqliteReservationStore.DepositBalance(connection, booking.Id)));

            // Automatic promotions are evaluated with the same canonical engine as the shared OrderScreen, but against
            // Server pricing and live Server rules. The Client's adjustment amounts are never used.
            var now = DateTimeOffset.UtcNow;
            var promotionRules = promotionsAllowed ? CurrentServerPromotions(connection) : [];
            if (promotionRules.Length > 0)
            {
                if (actorAccount is null) { result = new(LanDraftBillOutcome.Invalid); return; }
                try
                {
                    var promotions = PromotionEvaluationService.Evaluate(cart, actorAccount, now, promotionRules).Applied;
                    cart.ReplaceAdjustments(PriceAdjustmentSource.Promotion, promotions);
                }
                catch (Exception exception) when (exception is UnauthorizedAccessException or ArgumentException or InvalidOperationException or FormatException)
                { result = new(LanDraftBillOutcome.Invalid); return; }
            }

            if (command.CouponId is { } couponId)
            {
                try
                {
                    var coupon = CurrentServerCoupon(connection, couponId);
                    if (coupon is null) { result = new(LanDraftBillOutcome.Invalid); return; }
                    if (!coupon.Combinable) cart.RemoveAdjustments(PriceAdjustmentSource.Promotion);
                    cart.ApplyAdjustment(DiscountCalculator.Coupon(cart, coupon, now));
                }
                catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or FormatException or OverflowException)
                { result = new(LanDraftBillOutcome.Invalid); return; }
            }

            LoyaltyLedgerEntryRow? loyaltyReservation = null;
            if (command.LoyaltyPoints is { } points)
            {
                if (!loyaltyAllowed || actorAccount is null || command.CustomerId is null || command.RequestedOrderCode is null ||
                    !actorAccount.Permissions.Contains(PosPermission.LoyaltyRedeem) || points < 1)
                { result = new(LanDraftBillOutcome.Invalid); return; }
                try
                {
                    var policyJson = connection.Find<SettingRow>("loyalty-policy")?.StringValue;
                    var policy = string.IsNullOrWhiteSpace(policyJson) ? new LoyaltyPolicy() :
                        (JsonSerializer.Deserialize<LoyaltyPolicy>(policyJson) ?? new LoyaltyPolicy()).Validate();
                    if (points < policy.MinimumRedemptionPoints || points % policy.RedemptionStepPoints != 0 ||
                        policy.MaximumRedemptionPoints > 0 && points > policy.MaximumRedemptionPoints)
                    { result = new(LanDraftBillOutcome.Invalid); return; } // LAN draft redemption has no manager override intent.
                    var ledgerRows = connection.Table<LoyaltyLedgerEntryRow>().Where(entry => entry.CustomerId == command.CustomerId).ToList();
                    if (ledgerRows.Sum(entry => entry.Points) < points)
                    { result = new(LanDraftBillOutcome.Invalid); return; }
                    var pendingForOrder = ledgerRows.Where(entry => entry.OrderId == code &&
                        entry.Type == (int)LoyaltyLedgerEntryType.Reserve &&
                        !ledgerRows.Any(terminal => terminal.ReservationId == entry.Id &&
                            (terminal.Type == (int)LoyaltyLedgerEntryType.Release || terminal.Type == (int)LoyaltyLedgerEntryType.Redeem))).ToArray();
                    if (pendingForOrder.Length != 0)
                    { result = new(LanDraftBillOutcome.Invalid); return; }
                    var adjustment = DiscountCalculator.LoyaltyRedemption(cart, points, policy, command.CustomerId, actorAccount);
                    loyaltyReservation = new LoyaltyLedgerEntryRow
                    {
                        Id = Guid.NewGuid().ToString("N"), CustomerId = command.CustomerId, OrderId = code,
                        Type = (int)LoyaltyLedgerEntryType.Reserve, Points = -points,
                        MonetaryValue = checked(points * policy.RedemptionVndPerPoint),
                        IdempotencyKey = $"lan-draft-loyalty:{command.CommandId:D}", ActorId = actorId,
                        WorkSessionId = shiftId, Reason = "Server giữ điểm cho bill LAN", CreatedAt = now.ToUniversalTime().ToString("O")
                    };
                    cart.ApplyAdjustment(adjustment);
                }
                catch (Exception exception) when (exception is UnauthorizedAccessException or ArgumentException or InvalidOperationException or JsonException or OverflowException)
                { result = new(LanDraftBillOutcome.Invalid); return; }
            }

            // Manual discount intent is recomputed by the Server with its own calculator and real actor permissions.
            if (command.Discounts is { Count: > 0 } requestedDiscounts)
            {
                if (actorAccount is null) { result = new(LanDraftBillOutcome.Invalid); return; }
                foreach (var discount in requestedDiscounts)
                {
                    try
                    {
                        var adjustment = discount.Kind switch
                        {
                            LanDraftDiscountKind.ManualPercentage => DiscountCalculator.ManualPercentage(cart,
                                discount.Value, discount.Reason, actorAccount),
                            LanDraftDiscountKind.ManualFixed => DiscountCalculator.ManualFixed(cart, discount.Value,
                                discount.Reason, actorAccount),
                            _ => throw new InvalidOperationException("Loại giảm giá chưa được hỗ trợ.")
                        };
                        cart.ApplyAdjustment(adjustment);
                    }
                    catch (Exception exception) when (exception is UnauthorizedAccessException or ArgumentException or InvalidOperationException)
                    { result = new(LanDraftBillOutcome.Invalid); return; }
                }
            }
            if (cart.Adjustments.Count > 8) { result = new(LanDraftBillOutcome.Invalid); return; }
            var bill = OpenBill.Capture(Guid.NewGuid().ToString("N"), cart, 1);
            if (table is not null)
            {
                table.CurrentOrderCode = code;
                table.ReservationId = null;
                table.ReservationActorId = null;
                table.ReservationShiftId = null;
                table.UpdatedAt = SqliteDiningTableStore.NextRevision(table.UpdatedAt).ToString("O");
                connection.Update(table);
                if (reservation is not null)
                {
                    reservation.State = 2;
                    reservation.ResultRevision = table.UpdatedAt;
                    connection.Update(reservation);
                }
                SqliteLanWorkspaceStore.Append(connection, "table", table.Id, table.UpdatedAt, "table.status_changed");
            }
            if (loyaltyReservation is not null)
                connection.Insert(loyaltyReservation); // Commit only after all ordinary validation has succeeded, in the bill/receipt transaction.
            connection.Insert(ToRow(bill));
            WriteAudit(connection, bill, actorId, shiftId, "draft_created");
            WriteDraftDiscountAudit(connection, cart, command.CommandId, actorId, shiftId, actorAccount, now);
            SqliteLanWorkspaceStore.Append(connection, "bill", bill.Id, bill.Revision.ToString(CultureInfo.InvariantCulture), "bill.refetch");
            connection.Insert(new LanDraftBillCommandRow { CommandId = command.CommandId.ToString("D"), CommandJson = json,
                ActorId = actorId, ShiftId = shiftId, BillId = bill.Id, OrderCode = code, Revision = bill.Revision,
                Total = cart.Total, VatRate = vat, VatMode = (int)vatPolicy.Mode, VatPolicyRevision = vatPolicy.Revision,
                ServiceMode = command.ServiceMode ?? "" });
            result = new(LanDraftBillOutcome.Applied, bill.Id, code, bill.Revision, cart.Total, vat,
                LegacyMode(vatPolicy.Mode, vatPolicy.Revision), LegacyRevision(vatPolicy.Mode, vatPolicy.Revision), command.ServiceMode);
        });
        return result;
    }

    /// <summary>Release one LAN loyalty hold only after the persisted bill no longer carries that discount (or is voided), and only when no payment can settle. Bill, payment and ledger checks/writes share one SQLite transaction.</summary>
    public async Task<LanLoyaltyReservationReleaseOutcome> ReleasePendingLoyaltyReservationAsync(string orderCode,
        string actorId, string? workSessionId, string reason, string idempotencyKey, bool managerRecovery = false)
    {
        if (string.IsNullOrWhiteSpace(orderCode) || orderCode.Length > 128 || orderCode.Any(char.IsControl) ||
            string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(reason) || reason.Length > 500 ||
            reason.Trim().Length < 3 || reason.Any(char.IsControl) || string.IsNullOrWhiteSpace(idempotencyKey) ||
            idempotencyKey.Length > 256 || idempotencyKey.Any(char.IsControl))
            return LanLoyaltyReservationReleaseOutcome.Blocked;
        await ReadyAsync();
        await _db.CreateTableAsync<PaymentSessionRow>();
        await _db.CreateTableAsync<LoyaltyLedgerEntryRow>();
        await _db.CreateTableAsync<OrderRow>();
        var outcome = LanLoyaltyReservationReleaseOutcome.Blocked;
        await _db.RunInTransactionAsync(connection =>
        {
            var prior = connection.Table<LoyaltyLedgerEntryRow>().FirstOrDefault(row => row.IdempotencyKey == idempotencyKey);
            if (prior is not null)
            {
                outcome = prior.Type == (int)LoyaltyLedgerEntryType.Release && prior.OrderId == orderCode
                    ? LanLoyaltyReservationReleaseOutcome.Released : LanLoyaltyReservationReleaseOutcome.Blocked;
                return;
            }
            var billRow = connection.Table<OpenBillRow>().FirstOrDefault(row => row.OrderCode == orderCode);
            if (billRow is null) { outcome = LanLoyaltyReservationReleaseOutcome.None; return; }
            if (connection.Table<OrderRow>().Any(row => row.Code == orderCode)) return;
            Cart billCart;
            try { billCart = FromRow(billRow).RestoreCart(); }
            catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException)
            { return; }
            var customerId = billCart.CustomerSnapshot?.Id;
            if (string.IsNullOrWhiteSpace(customerId)) { outcome = LanLoyaltyReservationReleaseOutcome.None; return; }
            var state = (OpenBillState)billRow.State;
            if (state is not (OpenBillState.Open or OpenBillState.Voided)) return;
            if (state == OpenBillState.Open && billCart.Adjustments.Any(adjustment => adjustment.Source == PriceAdjustmentSource.Loyalty)) return;
            var rows = connection.Table<LoyaltyLedgerEntryRow>().Where(row => row.CustomerId == customerId && row.OrderId == orderCode).ToList();
            var reservations = rows.Where(row => row.Type == (int)LoyaltyLedgerEntryType.Reserve).ToArray();
            var pending = reservations.Where(row =>
                !rows.Any(terminal => terminal.ReservationId == row.Id &&
                    (terminal.Type == (int)LoyaltyLedgerEntryType.Release || terminal.Type == (int)LoyaltyLedgerEntryType.Redeem))).ToArray();
            if (pending.Length == 0)
            {
                outcome = reservations.Any(row => rows.Any(terminal => terminal.ReservationId == row.Id &&
                    terminal.Type == (int)LoyaltyLedgerEntryType.Release))
                    ? LanLoyaltyReservationReleaseOutcome.AlreadyReleased : LanLoyaltyReservationReleaseOutcome.None;
                return;
            }
            if (pending.Length != 1) return;
            var reservation = pending[0];
            if (!managerRecovery && reservation.ActorId != actorId)
            { outcome = LanLoyaltyReservationReleaseOutcome.NotOwner; return; }
            var paymentRows = connection.Table<PaymentSessionRow>().Where(row => row.OrderCode == orderCode).ToList();
            foreach (var paymentRow in paymentRows)
            {
                if ((PaymentSessionStatus)paymentRow.Status != PaymentSessionStatus.Draft) return;
                try
                {
                    var payment = JsonSerializer.Deserialize<PaymentSession>(paymentRow.SessionJson);
                    if (payment is null || payment.Lines is null ||
                        payment.Lines.Any(line => line.Status is not (PaymentLineStatus.Failed or PaymentLineStatus.Cancelled or PaymentLineStatus.Expired))) return;
                }
                catch (JsonException) { return; }
            }
            connection.Insert(new LoyaltyLedgerEntryRow
            {
                Id = Guid.NewGuid().ToString("N"), CustomerId = customerId, OrderId = orderCode,
                Type = (int)LoyaltyLedgerEntryType.Release, ReservationId = reservation.Id,
                Points = -reservation.Points, MonetaryValue = 0m, IdempotencyKey = idempotencyKey,
                ActorId = actorId, WorkSessionId = workSessionId ?? string.Empty,
                Reason = reason.Trim(), CreatedAt = DateTimeOffset.UtcNow.ToString("O")
            });
            outcome = LanLoyaltyReservationReleaseOutcome.Released;
        });
        return outcome;
    }

    /// <summary>Read-only exact lookup. No ReadyAsync/table initialisation or repair; null is unknown, not rejection.</summary>
    public Task<LanDraftBillResult?> FindDraftBillReceiptAsync(LanSaveDraftBillCommand command, string actorId, string shiftId)
    {
        if (!LanDraftBillValidation.IsValid(command) || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId) ||
            !File.Exists(databasePath)) return Task.FromResult<LanDraftBillResult?>(null);
        using var connection = new SQLiteConnection(databasePath, SQLiteOpenFlags.ReadOnly);
        if (connection.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='lan_draft_bill_commands'") == 0)
            return Task.FromResult<LanDraftBillResult?>(null);
        var row = connection.Find<LanDraftBillCommandRow>(command.CommandId.ToString("D"));
        return Task.FromResult(row is not null && row.ActorId == actorId && row.ShiftId == shiftId &&
            row.CommandJson == JsonSerializer.Serialize(command) ? DraftReceipt(row) : null);
    }

    private static string CurrentServerNextOrderCode(SQLiteConnection connection)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var dateKey = today.ToString("yyMMdd", CultureInfo.InvariantCulture);
        var prefix = $"ORD-{dateKey}-";
        var placedDate = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var orderCodes = connection.Table<OrderRow>().ToList().Where(row => row.PlacedDate == placedDate).Select(row => row.Code);
        var sessionCodes = connection.Table<PaymentSessionRow>().ToList().Select(row => row.OrderCode);
        var billCodes = connection.Table<OpenBillRow>().ToList().Select(row => row.OrderCode);
        IEnumerable<string> reservationCodes = TableExists(connection, "reservations")
            ? connection.Table<ReservationRow>().ToList().Where(row => row.OrderCode is not null).Select(row => row.OrderCode!)
            : Array.Empty<string>();
        var last = orderCodes.Concat(sessionCodes).Concat(billCodes).Concat(reservationCodes)
            .Where(code => code.StartsWith(prefix, StringComparison.Ordinal))
            .Select(code => int.TryParse(code[prefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var sequence)
                ? sequence : 0)
            .DefaultIfEmpty(0).Max();
        return $"{prefix}{last + 1:D3}";
    }

    internal static FeatureToggleSettings CurrentServerFeatureToggles(SQLiteConnection connection)
    {
        var json = connection.Find<SettingRow>("feature-toggles")?.StringValue;
        if (string.IsNullOrWhiteSpace(json)) return new FeatureToggleSettings();
        return (JsonSerializer.Deserialize<FeatureToggleSettings>(json) ?? throw new InvalidOperationException("Invalid feature settings.")).Validate();
    }

    internal static bool HasInvalidInventorySettings(SQLiteConnection connection)
    {
        try { _ = CurrentServerFeatureToggles(connection); return false; }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException) { return true; }
    }

    /// <summary>Runs the canonical sale stock/approval policy inside a rolled-back savepoint before payment is opened.</summary>
    internal static bool InventorySaleCanPrepare(SQLiteConnection connection, Cart cart, string orderCode,
        UserAccount? actor, bool inventoryLicensed, FeatureToggleSettings? currentFeatures = null)
    {
        try
        {
            var features = currentFeatures ?? CurrentServerFeatureToggles(connection);
            if (!inventoryLicensed) features = features with { InventoryEnabled = false, RecipeEnabled = false };
            if (!features.InventoryEnabled || !features.RecipeEnabled) return true;
            if (actor is null || connection.Find<InventorySaleSnapshotRow>(orderCode) is not null) return false;
            var order = Order.From(cart, orderCode, DateTimeOffset.UtcNow, PaymentMethod.Cash, cart.Total,
                cart.CustomerSnapshot?.DisplayName ?? string.Empty, string.Empty, actor);
            const string savepoint = "lan_inventory_preflight";
            connection.Execute($"SAVEPOINT {savepoint}");
            try
            {
                SqliteInventoryStore.RecordSale(connection, order, features);
                return true;
            }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or SQLiteException or JsonException or FormatException or OverflowException)
            { return false; }
            finally
            {
                connection.Execute($"ROLLBACK TO {savepoint}");
                connection.Execute($"RELEASE {savepoint}");
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or SQLiteException or JsonException or FormatException or OverflowException)
        { return false; }
    }

    private static PromotionRule[] CurrentServerPromotions(SQLiteConnection connection)
    {
        if (!TableExists(connection, "promotion_rules")) return [];
        return connection.Table<PromotionRuleRow>().ToList().Select(row =>
            new PromotionRule(row.Id, row.Label, (PriceAdjustmentKind)row.Kind, row.Value,
                DateTimeOffset.Parse(row.StartsAt, CultureInfo.InvariantCulture), DateTimeOffset.Parse(row.EndsAt, CultureInfo.InvariantCulture),
                row.IsActive, row.MinimumSpend, row.StackingGroup, row.Combinable, row.Priority, row.Version)).ToArray();
    }

    private static Coupon? CurrentServerCoupon(SQLiteConnection connection, string id)
    {
        var row = connection.Find<CouponRow>(id);
        if (row is null || !Enum.IsDefined((PriceAdjustmentKind)row.Kind) || row.Version < 1) return null;
        var reversed = connection.Table<CouponReversalRow>().ToList().Select(item => item.ConsumptionId).ToHashSet(StringComparer.Ordinal);
        var used = connection.Table<CouponConsumptionRow>().Where(item => item.CouponId == id).ToList()
            .Count(item => !reversed.Contains(item.Id));
        return new Coupon(row.Id, row.Code, row.Label, (PriceAdjustmentKind)row.Kind, row.Value,
            DateTimeOffset.Parse(row.StartsAt, CultureInfo.InvariantCulture), DateTimeOffset.Parse(row.EndsAt, CultureInfo.InvariantCulture),
            row.IsActive, row.MinimumSpend, row.UsageLimit, used, row.Combinable, row.Version);
    }

    private static void WriteDraftDiscountAudit(SQLiteConnection connection, Cart cart, Guid commandId,
        string actorId, string shiftId, UserAccount? actor, DateTimeOffset now)
    {
        var remaining = cart.Subtotal;
        foreach (var (adjustment, index) in cart.Adjustments.Select((adjustment, index) => (adjustment, index)))
        {
            var action = adjustment.Source switch
            {
                PriceAdjustmentSource.Manual => "DiscountApply",
                PriceAdjustmentSource.Promotion => "PromotionApply",
                PriceAdjustmentSource.Coupon => "CouponApply",
                PriceAdjustmentSource.Loyalty => "LoyaltyApply",
                _ => "DiscountApply",
            };
            var id = $"lan-draft-discount:{commandId:D}:{index}";
            if (connection.Find<DiscountAuditEventRow>(id) is null)
                connection.Insert(new DiscountAuditEventRow
                {
                    Id = id,
                    Action = action,
                    QuoteKey = cart.PaymentSnapshotKey(),
                    ActorId = actorId,
                    ActorRoleId = actor?.RoleId ?? "",
                    WorkSessionId = shiftId,
                    Timestamp = now.ToString("O"),
                    Reason = adjustment.Reason,
                    OrderCode = cart.OrderCode,
                    ApproverId = adjustment.ApproverId,
                    Source = (int)adjustment.Source,
                    RuleId = adjustment.RuleId,
                    RuleVersion = adjustment.RuleVersion,
                    BeforeAmount = remaining,
                    AfterAmount = Math.Max(0m, remaining - adjustment.Amount),
                    SafeReference = adjustment.CouponCodeMasked ?? adjustment.Label,
                });
            remaining = Math.Max(0m, remaining - adjustment.Amount);
        }
    }

    /// <summary>Rebuilds every supported discount source from live Server policy and verifies the stored bill snapshot.</summary>
    internal static bool ServerDiscountsMatchStored(SQLiteConnection connection, Cart stored,
        IReadOnlyDictionary<string, UserAccount> users, DateTimeOffset now, bool promotionsAllowed = true)
    {
        try
        {
            if (stored.Adjustments.All(adjustment => adjustment.Source == PriceAdjustmentSource.Manual)) return true;
            if (stored.Adjustments.Any(adjustment => adjustment.Source is not (PriceAdjustmentSource.Manual or
                    PriceAdjustmentSource.Promotion or PriceAdjustmentSource.Coupon or PriceAdjustmentSource.Loyalty))) return false;
            var storedPromotions = stored.Adjustments.Where(adjustment => adjustment.Source == PriceAdjustmentSource.Promotion).ToArray();
            var storedCoupons = stored.Adjustments.Where(adjustment => adjustment.Source == PriceAdjustmentSource.Coupon).ToArray();
            var storedLoyalty = stored.Adjustments.Where(adjustment => adjustment.Source == PriceAdjustmentSource.Loyalty).ToArray();
            if (storedCoupons.Length > 1 || storedLoyalty.Length > 1) return false;
            var coupon = storedCoupons.Length == 0 ? null : CurrentServerCoupon(connection, storedCoupons[0].RuleId ?? "");
            if (storedCoupons.Length > 0 && (coupon is null || storedCoupons[0].RuleVersion != coupon.Version)) return false;

            var probe = new Cart();
            probe.RestoreRecoverySnapshot(stored.CaptureRecoverySnapshot());
            probe.ClearAdjustments();
            // A stored promotion was authorized when this immutable draft was created, so it can be
            // revalidated even after expiry. Without a stored promotion, an unentitled draft sees no rules.
            var rules = promotionsAllowed || storedPromotions.Length > 0 ? CurrentServerPromotions(connection) : [];
            IReadOnlyList<PriceAdjustment> expectedPromotions = [];
            if (rules.Length > 0)
            {
                var promotionActor = users.Values.FirstOrDefault(user => user.Permissions.Contains(PosPermission.SalesAccess));
                if (promotionActor is null) return false;
                expectedPromotions = PromotionEvaluationService.Evaluate(probe, promotionActor, now, rules).Applied;
            }
            if (coupon is { Combinable: false }) expectedPromotions = [];
            if (!SameAdjustmentSnapshot(storedPromotions, expectedPromotions)) return false;
            foreach (var adjustment in expectedPromotions) probe.ApplyAdjustment(adjustment);

            if (coupon is not null)
            {
                var expectedCoupon = DiscountCalculator.Coupon(probe, coupon, now);
                if (!SameAdjustmentSnapshot(storedCoupons, [expectedCoupon])) return false;
                probe.ApplyAdjustment(expectedCoupon);
            }

            if (storedLoyalty.Length == 1)
            {
                var actual = storedLoyalty[0];
                if (actual.ApproverId is not null || stored.CustomerSnapshot is null || actual.Reason != stored.CustomerSnapshot.Id ||
                    actual.Kind != PriceAdjustmentKind.Points || actual.RequestedValue is < 1m or > 1_000_000m ||
                    decimal.Truncate(actual.RequestedValue) != actual.RequestedValue || string.IsNullOrWhiteSpace(actual.ActorId)) return false;
                var points = (int)actual.RequestedValue;
                var ledger = connection.Table<LoyaltyLedgerEntryRow>().Where(entry => entry.CustomerId == stored.CustomerSnapshot.Id &&
                    entry.OrderId == stored.OrderCode).ToList();
                var reservations = ledger.Where(entry => entry.Type == (int)LoyaltyLedgerEntryType.Reserve && entry.Points == -points &&
                    entry.ActorId == actual.ActorId && !ledger.Any(terminal => terminal.ReservationId == entry.Id &&
                        (terminal.Type == (int)LoyaltyLedgerEntryType.Release || terminal.Type == (int)LoyaltyLedgerEntryType.Redeem))).ToArray();
                if (reservations.Length != 1 || !users.TryGetValue(actual.ActorId, out var loyaltyActor)) return false;
                var policyJson = connection.Find<SettingRow>("loyalty-policy")?.StringValue;
                var policy = string.IsNullOrWhiteSpace(policyJson) ? new LoyaltyPolicy() :
                    (JsonSerializer.Deserialize<LoyaltyPolicy>(policyJson) ?? new LoyaltyPolicy()).Validate();
                if (reservations[0].MonetaryValue != points * policy.RedemptionVndPerPoint) return false;
                var expectedLoyalty = DiscountCalculator.LoyaltyRedemption(probe, points, policy,
                    stored.CustomerSnapshot.Id, loyaltyActor);
                if (!SameAdjustmentSnapshot(storedLoyalty, [expectedLoyalty])) return false;
                probe.ApplyAdjustment(expectedLoyalty);
            }

            // Manual discounts were already authorized and computed by this Server when the bill was saved. Preserve
            // their original order and immutable money snapshot; applying them here proves the resulting total still fits.
            foreach (var manual in stored.Adjustments.Where(adjustment => adjustment.Source == PriceAdjustmentSource.Manual))
                probe.ApplyAdjustment(manual);
            return probe.PaymentSnapshotKey() == stored.PaymentSnapshotKey() && probe.Total == stored.Total;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or JsonException or FormatException or OverflowException)
        { return false; }
    }

    private static bool SameAdjustmentSnapshot(IReadOnlyList<PriceAdjustment> left, IReadOnlyList<PriceAdjustment> right)
    {
        static object[] Canonical(IEnumerable<PriceAdjustment> values) => values.Select(value => new
        {
            value.Source, value.Kind, value.Label, value.RequestedValue, value.Amount, value.Reason,
            value.ActorId, value.ApproverId, value.RuleId, value.RuleVersion, value.CouponCodeMasked,
            Allocations = value.Allocations.OrderBy(allocation => allocation.LineId, StringComparer.Ordinal)
                .Select(allocation => new { allocation.LineId, allocation.Amount, allocation.TaxableBaseEffect }).ToArray()
        }).Cast<object>().ToArray();
        return JsonSerializer.Serialize(Canonical(left)) == JsonSerializer.Serialize(Canonical(right));
    }

    private static (PriceBook[] PriceBooks, ServiceChargeRule[] ServiceCharges) CurrentServerPricingRules(SQLiteConnection connection)
    {
        if (!TableExists(connection, "pricing_rules")) return ([], []);
        var rows = connection.Table<PricingRuleRow>().ToList();
        var books = rows.Where(row => row.RuleType == "PriceBook").Select(row =>
            JsonSerializer.Deserialize<PriceBook>(row.RuleJson) ?? throw new InvalidOperationException("Invalid price book.")).ToArray();
        var charges = rows.Where(row => row.RuleType == "ServiceCharge").Select(row =>
            JsonSerializer.Deserialize<ServiceChargeRule>(row.RuleJson) ?? throw new InvalidOperationException("Invalid service-charge rule.")).ToArray();
        return (books, charges);
    }

    private static bool TableExists(SQLiteConnection connection, string table) =>
        connection.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=?", table) != 0;

    /// <summary>Proves a stored Server-priced bill still has exactly the prices the Server's CURRENT rules produce.
    /// This is intentionally run inside the same SQLite transaction that checks the bill/session CAS, so neither the
    /// bill nor its pricing rules can drift between proof and settlement.</summary>
    internal static bool ServerPricingMatchesStored(SQLiteConnection connection, Cart stored)
    {
        try
        {
            var books = TableExists(connection, "pricing_rules")
                ? connection.Table<PricingRuleRow>().Where(row => row.RuleType == "PriceBook").ToList()
                    .Select(row => JsonSerializer.Deserialize<PriceBook>(row.RuleJson) ?? throw new InvalidOperationException("Invalid price book."))
                    .ToArray()
                : [];
            var charges = TableExists(connection, "pricing_rules")
                ? connection.Table<PricingRuleRow>().Where(row => row.RuleType == "ServiceCharge").ToList()
                    .Select(row => JsonSerializer.Deserialize<ServiceChargeRule>(row.RuleJson) ?? throw new InvalidOperationException("Invalid service-charge rule."))
                    .ToArray()
                : [];
            var preview = PricingEngine.Evaluate(stored, books, charges, stored.SalesChannel, stored.BranchId,
                DateTimeOffset.UtcNow);
            static IEnumerable<AppliedPriceRuleSnapshot> CanonicalPrices(IEnumerable<AppliedPriceRuleSnapshot> values) =>
                values.Select(value => value with { EvaluatedAt = default })
                    .OrderBy(value => value.ProductId, StringComparer.Ordinal).ThenBy(value => value.RuleId, StringComparer.Ordinal);
            static IEnumerable<AppliedServiceChargeSnapshot> CanonicalCharges(IEnumerable<AppliedServiceChargeSnapshot> values) =>
                values.Select(value => value with { EvaluatedAt = default })
                    .OrderBy(value => value.RuleId, StringComparer.Ordinal);
            if (!CanonicalPrices(stored.AppliedPrices).SequenceEqual(CanonicalPrices(preview.Prices)) ||
                !CanonicalCharges(stored.AppliedServiceCharges).SequenceEqual(CanonicalCharges(preview.ServiceCharges)) ||
                preview.Total != stored.Total) return false;
            foreach (var line in stored.Lines)
            {
                var expected = preview.Prices.FirstOrDefault(price => price.ProductId == line.Product.Id)?.AppliedUnitPrice;
                if (line.ScheduledUnitPrice != expected) return false;
            }
            return true;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException)
        { return false; }
    }

    private static LanDraftBillResult DraftReceipt(LanDraftBillCommandRow row)
    {
        var mode = row.VatMode == (int)VatPricingMode.TaxInclusive ? VatPricingMode.TaxInclusive : VatPricingMode.TaxExclusive;
        return new(LanDraftBillOutcome.Replayed, row.BillId, row.OrderCode, row.Revision, row.Total, Vat.ValidateRate(row.VatRate),
            LegacyMode(mode, row.VatPolicyRevision), LegacyRevision(mode, row.VatPolicyRevision),
            string.IsNullOrEmpty(row.ServiceMode) ? null : row.ServiceMode);
    }

    // Legacy (exclusive, revision 0) results omit the new fields so pre-upgrade Clients see identical JSON.
    private static VatPricingMode? LegacyMode(VatPricingMode mode, long revision) =>
        mode == VatPricingMode.TaxExclusive && revision == 0 ? null : mode;
    private static long? LegacyRevision(VatPricingMode mode, long revision) =>
        mode == VatPricingMode.TaxExclusive && revision == 0 ? null : revision;
}
