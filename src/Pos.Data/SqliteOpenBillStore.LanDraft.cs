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
}

public sealed partial class SqliteOpenBillStore : ILanDraftBillStore
{
    public async Task<LanDraftBillResult> SaveDraftBillAsync(LanSaveDraftBillCommand command, string actorId, string shiftId)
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
        await _db.CreateTableAsync<LanDraftBillCommandRow>();
        // A requested discount needs the actor's REAL permissions, so they are read from this Server's own user store
        // before the transaction; a missing or inactive account fails closed instead of discounting on trust.
        var actorAccount = command.Discounts is { Count: > 0 }
            ? await ((IUserStore)new SqliteUserStore(databasePath)).FindByIdAsync(actorId)
            : null;
        if (command.Discounts is { Count: > 0 } && actorAccount is null) return new(LanDraftBillOutcome.Invalid);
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
            // This first tranche supports base prices + assigned options + VAT only. Do not silently
            // bypass contextual pricing, automatic promotions or inventory sale policy in configured shops.
            if (DraftHasUnsupportedPolicy(connection)) { result = new(LanDraftBillOutcome.Invalid); return; }
            var cart = new Cart();
            var vat = connection.Find<SettingRow>("vat-rate")?.DecimalValue ?? Vat.DefaultRate;
            if (vat is < 0 or > 1) { result = new(LanDraftBillOutcome.Invalid); return; }
            cart.SetVatRate(vat);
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
                var selected = LanBillOptionSelectionResolver.Resolve(product.Id, assignments, groups, line.Selections);
                if (selected is null || product.Price + selected.Sum(option => option.PriceAdjustment) < 0)
                { result = new(LanDraftBillOutcome.Invalid); return; }
                cart.AddConfigured(new Product(product.Id, product.Name, product.Price, product.Category, product.Image,
                    product.IsAvailable, product.IsArchived, product.CategoryId), selected, line.Note, line.Quantity);
                if (cart.Lines.Any(item => item.Quantity > 100)) { result = new(LanDraftBillOutcome.Invalid); return; }
            }
            // Allocate only after all policy/catalogue checks; allocation, bill and receipt share the transaction.
            // A discount is recomputed by the SERVER with its own calculator, its own policy and the actor's real
            // permissions read from this Server's user store - the Client sends intent and never an amount.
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
                    catch (Exception exception) when (exception is UnauthorizedAccessException or ArgumentException
                        or InvalidOperationException)
                    { result = new(LanDraftBillOutcome.Invalid); return; }
                }
            }
            // A seated booking already owns its order code: the table, the booking and the bill must agree, so the bill
            // adopts it instead of minting a second one, and only when nothing else has claimed it.
            var code = booking?.OrderCode ?? "LAN-" + Guid.NewGuid().ToString("N").ToUpperInvariant();
            if (booking is not null &&
                (connection.Find<OrderRow>(code) is not null || connection.Table<PaymentSessionRow>().Any(item => item.OrderCode == code)))
                return;
            cart.AssignOrderCode(code);
            if (table is not null) cart.AttachDiningTable(new(table.Id, table.Name, area!.Id, area.Name));
            if (booking is not null)
                // The booking is carried on the bill so the checkout can apply its deposit; the phone stays masked and
                // the balance is read inside this same transaction.
                cart.AttachReservation(new(booking.Id, booking.CustomerName, CustomerPrivacy.MaskPhone(booking.NormalizedPhone),
                    table!.Id, table.Name, area!.Id, area.Name, SqliteReservationStore.DepositBalance(connection, booking.Id)));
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
            connection.Insert(ToRow(bill));
            WriteAudit(connection, bill, actorId, shiftId, "draft_created");
            SqliteLanWorkspaceStore.Append(connection, "bill", bill.Id, bill.Revision.ToString(CultureInfo.InvariantCulture), "bill.refetch");
            connection.Insert(new LanDraftBillCommandRow { CommandId = command.CommandId.ToString("D"), CommandJson = json,
                ActorId = actorId, ShiftId = shiftId, BillId = bill.Id, OrderCode = code, Revision = bill.Revision,
                Total = cart.Total, VatRate = vat });
            result = new(LanDraftBillOutcome.Applied, bill.Id, code, bill.Revision, cart.Total, vat);
        });
        return result;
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

    internal static bool DraftHasUnsupportedPolicy(SQLiteConnection connection)
    {
        bool Exists(string table) => connection.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=?", table) != 0;
        if (Exists("pricing_rules") && connection.ExecuteScalar<int>("SELECT COUNT(*) FROM pricing_rules WHERE Status=?", (int)PricingRuleStatus.Published) != 0) return true;
        if (Exists("promotion_rules") && connection.ExecuteScalar<int>("SELECT COUNT(*) FROM promotion_rules WHERE IsActive=1") != 0) return true;
        var json = connection.Find<SettingRow>("feature-toggles")?.StringValue;
        if (string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            var features = JsonSerializer.Deserialize<FeatureToggleSettings>(json);
            return features is null || features.InventoryEnabled || features.RecipeEnabled || features.HardBlockOutOfStock;
        }
        catch (JsonException) { return true; }
    }

    private static LanDraftBillResult DraftReceipt(LanDraftBillCommandRow row) =>
        new(LanDraftBillOutcome.Replayed, row.BillId, row.OrderCode, row.Revision, row.Total, row.VatRate);
}
