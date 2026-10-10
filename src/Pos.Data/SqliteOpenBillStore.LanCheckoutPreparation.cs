using System.Globalization;
using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("lan_checkout_preparation_commands")]
internal sealed class LanCheckoutPreparationRow
{
    [PrimaryKey] public string CommandId { get; set; } = "";
    public string CommandJson { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string ShiftId { get; set; } = "";
    public string ResultJson { get; set; } = "";
}

public sealed partial class SqliteOpenBillStore : ILanCheckoutPreparationStore
{
    public async Task<LanCheckoutPreparationResult> PrepareCheckoutAsync(LanPrepareCheckoutCommand command,
        string actorId, string actorName, string shiftId)
    {
        if (!LanCheckoutPreparationValidation.IsValid(command) || !PreparationIdentity(actorId, shiftId) ||
            string.IsNullOrWhiteSpace(actorName) || actorName.Length > 256 || actorName.Any(char.IsControl))
            return new(LanCheckoutPreparationOutcome.Invalid);
        var json = JsonSerializer.Serialize(command);
        await ReadyAsync();
        await _db.CreateTableAsync<SettingRow>();
        await _db.CreateTableAsync<CouponRow>();
        await _db.CreateTableAsync<CouponReservationRow>();
        await _db.CreateTableAsync<CouponConsumptionRow>();
        await _db.CreateTableAsync<CouponReversalRow>();
        await _db.CreateTableAsync<PromotionRuleRow>();
        await _db.CreateTableAsync<LoyaltyLedgerEntryRow>();
        await _db.CreateTableAsync<DiscountAuditEventRow>();
        await _db.CreateTableAsync<LanCheckoutPreparationRow>();
        var users = (await ((IUserStore)new SqliteUserStore(databasePath)).AllAsync())
            .ToDictionary(user => user.Id, StringComparer.Ordinal);
        bool inventoryLicensed, promotionsLicensed;
        try
        {
            var license = _licenseStatus is null ? null : await _licenseStatus();
            inventoryLicensed = license is null || SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Inventory);
            promotionsLicensed = license is null || SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Promotions);
        }
        catch { return new(LanCheckoutPreparationOutcome.Invalid); }
        var configuredFeatures = await new SqliteSettingsStore(databasePath).GetFeatureToggleSettingsAsync();
        if (inventoryLicensed && configuredFeatures.InventoryEnabled && configuredFeatures.RecipeEnabled)
            await new SqliteInventoryStore(databasePath).ReadyForSharedTransactionAsync();
        var result = new LanCheckoutPreparationResult(LanCheckoutPreparationOutcome.Conflict);
        await _db.RunInTransactionAsync(connection =>
        {
            // Immutable exact receipt wins over current bill/table/session state, including after release.
            var receipt = connection.Find<LanCheckoutPreparationRow>(command.CommandId.ToString("D"));
            if (receipt is not null)
            {
                result = receipt.ActorId == actorId && receipt.ShiftId == shiftId && receipt.CommandJson == json
                    ? PreparationReceipt(receipt, command) : new(LanCheckoutPreparationOutcome.ChangedIntent);
                return;
            }
            var row = connection.Find<OpenBillRow>(command.BillId);
            if (row is null) { result = new(LanCheckoutPreparationOutcome.Missing); return; }
            if (row.Revision != command.ExpectedBillRevision || row.State != (int)OpenBillState.Open ||
                connection.Find<OrderRow>(row.OrderCode) is not null ||
                connection.Table<PaymentSessionRow>().Any(payment => payment.OrderCode == row.OrderCode)) return;

            var bill = FromRow(row);
            var cart = bill.RestoreCart();
            DiningTableRow? table = null;
            if (cart.DiningTable is null)
            {
                if (command.ExpectedTableId is not null || command.ExpectedTableRevision is not null) return;
            }
            else
            {
                if (command.ExpectedTableId != cart.DiningTable.TableId ||
                    !TableStillOwned(connection, cart.DiningTable, row.OrderCode)) return;
                table = connection.Find<DiningTableRow>(cart.DiningTable.TableId);
                if (table is null || table.UpdatedAt != command.ExpectedTableRevision) return;
                // A booking rides with the bill. Creating the bill consumes the booking and clears the table's
                // reservation columns (three separate flows enforce that), so ownership is proven by the booking row
                // itself: same actor and shift, still active or already consumed, and pointing at this very table.
                // A booking-bearing cart is refused whenever that proof is missing. The booking lives in the bookings
                // table (a LAN table reservation is a different record), its id may be spelled with or without dashes,
                // and the bookings table records neither the acting user nor the shift. The ownership proof is instead
                // the order code: seating a booking writes that Server-generated code onto the booking and onto the
                // table, the draft bill adopts it, so a booking that names this very bill cannot be invented.
                if (cart.Reservation is { } held && Guid.TryParse(held.Id, out var heldBookingId))
                {
                    var booking = connection.Find<ReservationRow>(heldBookingId.ToString("D")) ??
                        connection.Find<ReservationRow>(heldBookingId.ToString("N"));
                    if (booking is null || booking.Status != (int)ReservationStatus.Seated ||
                        booking.TableId != table.Id || string.IsNullOrWhiteSpace(booking.OrderCode) ||
                        booking.OrderCode != row.OrderCode) return;
                }
            }
            // A booking without a table has no ownership proof on the Server, so it is not preparable.
            if (cart.Reservation is not null && cart.DiningTable is null) return;

            // Saved Server draft prices/options/notes and supported discounts are authoritative. Re-run their current
            // Server rules and the canonical inventory sale policy before opening payment; no stock is deducted here.
            // Coupon reservations are new promotional effects, so they require the current module. An exact existing
            // preparation receipt already returned above, and its settled reservation remains compensatable.
            if (!promotionsLicensed && cart.Adjustments.Any(adjustment => adjustment.Source == PriceAdjustmentSource.Coupon))
            { result = new(LanCheckoutPreparationOutcome.Invalid); return; }
            var snapshot = LanSalesBillSnapshot.FromBill(bill);
            if (snapshot is null || !ServerPricingMatchesStored(connection, cart) || cart.PriceOverrides.Count != 0 ||
                !ServerDiscountsMatchStored(connection, cart, users, DateTimeOffset.UtcNow, promotionsLicensed) ||
                !InventorySaleCanPrepare(connection, cart, row.OrderCode, users.GetValueOrDefault(actorId), inventoryLicensed))
            { result = new(LanCheckoutPreparationOutcome.Invalid); return; }
            PaymentSettings settings;
            try
            {
                snapshot.RestoreBill(); // bounded lines/options/notes and recomputed total must agree
                var raw = connection.Find<SettingRow>("payment-settings")?.TextValue;
                settings = raw is null ? new PaymentSettings() :
                    JsonSerializer.Deserialize<PaymentSettings>(raw) ?? throw new InvalidOperationException("Invalid payment settings.");
                if (!Enum.IsDefined(settings.CardMode)) throw new InvalidOperationException("Invalid card mode.");
                settings.Validate(); // do not use the public settings reader's legacy provider normalization
                PaymentRules.RequireVnd(cart.Total, nameof(cart.Total), positive: true);
            }
            catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException)
            { result = new(LanCheckoutPreparationOutcome.Invalid); return; }

            var session = PaymentSession.Create(row.OrderCode, cart.Total, actorId, actorName, shiftId,
                snapshotKey: cart.PaymentSnapshotKey());
            if (!ReserveLanCouponForSession(connection, cart, session, actorId, shiftId, users.GetValueOrDefault(actorId), DateTimeOffset.UtcNow))
            { result = new(LanCheckoutPreparationOutcome.Invalid); return; }
            // SaveSession advances the bill exactly once and writes its audit + bill journal.
            SqliteOrderStore.SaveSession(connection, session, committingOrder: false);
            var locked = connection.Find<OpenBillRow>(row.Id)!;
            if (table is not null)
            {
                table.Status = (int)DiningTableStatus.AwaitingPayment;
                table.UpdatedAt = SqliteDiningTableStore.NextRevision(table.UpdatedAt).ToString("O");
                connection.Update(table);
                SqliteLanWorkspaceStore.Append(connection, "table", table.Id, table.UpdatedAt, "table.status_changed");
            }
            SqliteLanWorkspaceStore.Append(connection, "bill", row.Id,
                locked.Revision.ToString(CultureInfo.InvariantCulture), "bill.refetch");
            result = new(LanCheckoutPreparationOutcome.Applied, row.Id, row.OrderCode, locked.Revision,
                table?.Id, table?.UpdatedAt,
                new(session.Id, session.Version, session.Status, session.Total, session.PaidAmount, session.Remaining),
                new(settings.CashEnabled, settings.CardEnabled, settings.QrEnabled,
                    settings.SplitCashQrEnabled, settings.CardMode));
            connection.Insert(new LanCheckoutPreparationRow { CommandId = command.CommandId.ToString("D"),
                CommandJson = json, ActorId = actorId, ShiftId = shiftId, ResultJson = JsonSerializer.Serialize(result) });
        });
        return result;
    }

    public Task<LanCheckoutPreparationResult?> FindCheckoutPreparationReceiptAsync(LanPrepareCheckoutCommand command,
        string actorId, string shiftId)
    {
        if (!LanCheckoutPreparationValidation.IsValid(command) || !PreparationIdentity(actorId, shiftId) ||
            !File.Exists(databasePath)) return Task.FromResult<LanCheckoutPreparationResult?>(null);
        using var connection = new SQLiteConnection(databasePath, SQLiteOpenFlags.ReadOnly);
        if (connection.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='lan_checkout_preparation_commands'") == 0)
            return Task.FromResult<LanCheckoutPreparationResult?>(null);
        var receipt = connection.Find<LanCheckoutPreparationRow>(command.CommandId.ToString("D"));
        return Task.FromResult(receipt is not null && receipt.ActorId == actorId && receipt.ShiftId == shiftId &&
            receipt.CommandJson == JsonSerializer.Serialize(command) ? PreparationReceipt(receipt, command) : null);
    }

    private static bool ReserveLanCouponForSession(SQLiteConnection connection, Cart cart, PaymentSession session,
        string actorId, string shiftId, UserAccount? actor, DateTimeOffset now)
    {
        var adjustments = cart.Adjustments.Where(adjustment => adjustment.Source == PriceAdjustmentSource.Coupon).ToArray();
        if (adjustments.Length == 0) return true;
        if (adjustments.Length != 1 || string.IsNullOrWhiteSpace(adjustments[0].RuleId)) return false;
        var adjustment = adjustments[0];
        try
        {
            var coupon = CurrentServerCoupon(connection, adjustment.RuleId!);
            if (coupon is null || coupon.Version != adjustment.RuleVersion || !coupon.IsActive ||
                now < coupon.StartsAt || now > coupon.EndsAt) return false;
            var reservations = connection.Table<CouponReservationRow>().Where(row => row.CouponId == coupon.Id).ToList();
            var sameSession = reservations.FirstOrDefault(row => row.OrderCode == session.OrderCode && row.PaymentSessionId == session.Id);
            if (sameSession is not null)
                return sameSession.Status == (int)CouponReservationStatus.Reserved && DateTimeOffset.Parse(sameSession.ExpiresAt) > now &&
                    sameSession.CouponVersion == coupon.Version;
            if (reservations.Any(row => row.OrderCode == session.OrderCode && row.PaymentSessionId == session.Id)) return false;

            var reversed = connection.Table<CouponReversalRow>().ToList().Select(row => row.ConsumptionId).ToHashSet(StringComparer.Ordinal);
            var consumed = connection.Table<CouponConsumptionRow>().Where(row => row.CouponId == coupon.Id).ToList()
                .Count(row => !reversed.Contains(row.Id));
            var activeReservations = reservations.Count(row => row.Status == (int)CouponReservationStatus.Reserved &&
                DateTimeOffset.Parse(row.ExpiresAt) > now);
            if (coupon.UsageLimit > 0 && consumed + activeReservations >= coupon.UsageLimit) return false;

            var reservationId = Guid.NewGuid().ToString("N");
            var idempotencyKey = $"lan-coupon-reserve:{session.Id}";
            connection.Insert(new CouponReservationRow
            {
                Id = reservationId,
                CouponId = coupon.Id,
                CouponVersion = coupon.Version,
                NormalizedCode = coupon.NormalizedCode,
                OrderCode = session.OrderCode,
                PaymentSessionId = session.Id,
                CustomerId = cart.CustomerSnapshot?.Id,
                CashierId = actorId,
                WorkSessionId = shiftId,
                IdempotencyKey = idempotencyKey,
                ReservedAt = now.ToString("O"),
                ExpiresAt = now.AddMinutes(15).ToString("O"),
                Status = (int)CouponReservationStatus.Reserved,
            });
            var auditId = $"{idempotencyKey}:audit";
            if (connection.Find<DiscountAuditEventRow>(auditId) is null)
                connection.Insert(new DiscountAuditEventRow
                {
                    Id = auditId,
                    Action = "CouponReserve",
                    QuoteKey = cart.PaymentSnapshotKey(),
                    ActorId = actorId,
                    ActorRoleId = actor?.RoleId ?? "",
                    WorkSessionId = shiftId,
                    Timestamp = now.ToString("O"),
                    Reason = "Reserve coupon khi chuẩn bị thanh toán",
                    OrderCode = session.OrderCode,
                    Source = (int)PriceAdjustmentSource.Coupon,
                    RuleId = coupon.Id,
                    RuleVersion = coupon.Version,
                    BeforeAmount = cart.Subtotal,
                    AfterAmount = cart.Total,
                    SafeReference = adjustment.CouponCodeMasked ?? "***",
                });
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or FormatException or OverflowException)
        { return false; }
    }

    private static bool PreparationIdentity(string actorId, string shiftId) =>
        !string.IsNullOrWhiteSpace(actorId) && !string.IsNullOrWhiteSpace(shiftId) &&
        actorId.Length <= 128 && shiftId.Length <= 128 && actorId == actorId.Trim() && shiftId == shiftId.Trim() &&
        !actorId.Any(char.IsControl) && !shiftId.Any(char.IsControl);

    private static LanCheckoutPreparationResult PreparationReceipt(LanCheckoutPreparationRow receipt,
        LanPrepareCheckoutCommand command)
    {
        var result = JsonSerializer.Deserialize<LanCheckoutPreparationResult>(receipt.ResultJson)
            ?? throw new InvalidOperationException("Invalid checkout preparation receipt.");
        if (result.Outcome != LanCheckoutPreparationOutcome.Applied || result.BillId != command.BillId ||
            (long?)result.BillRevision != (long)command.ExpectedBillRevision + 1 ||
            string.IsNullOrWhiteSpace(result.OrderCode) || result.OrderCode.Length > 128 || result.OrderCode.Any(char.IsControl) ||
            result.TableId != command.ExpectedTableId ||
            (result.TableId is null ? result.TableRevision is not null : string.IsNullOrWhiteSpace(result.TableRevision)) ||
            result.Session is not { Version: 1, Status: PaymentSessionStatus.AwaitingPayment, Paid: 0 } session ||
            !Guid.TryParseExact(session.Id, "N", out var id) || id == Guid.Empty ||
            session.Total <= 0 || decimal.Truncate(session.Total) != session.Total || session.Remaining != session.Total ||
            result.Capabilities is not { CanAdvanceCash: false, CanAdvanceCard: false, CanCreateQr: false, CanComplete: false } capabilities ||
            !Enum.IsDefined(capabilities.CardMode))
            throw new InvalidOperationException("Invalid checkout preparation receipt projection.");
        return result with { Outcome = LanCheckoutPreparationOutcome.Replayed };
    }
}
