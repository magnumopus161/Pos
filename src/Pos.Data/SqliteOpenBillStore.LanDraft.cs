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
        await _db.CreateTableAsync<LanDraftBillCommandRow>();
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
            if (command.TableId is not null)
            {
                table = connection.Find<DiningTableRow>(command.TableId);
                reservation = connection.Find<LanTableReservationRow>(command.ReservationId!.Value.ToString("D"));
                if (table is null || table.IsArchived || table.Status != (int)DiningTableStatus.Occupied ||
                    !string.IsNullOrEmpty(table.CurrentOrderCode) || table.UpdatedAt != command.ExpectedTableRevision ||
                    table.ReservationId != command.ReservationId.Value.ToString("D") || table.ReservationActorId != actorId ||
                    table.ReservationShiftId != shiftId || reservation is not { State: 0 } || reservation.ActorId != actorId ||
                    reservation.ShiftId != shiftId || reservation.CurrentTableId != table.Id) return;
                area = connection.Find<DiningAreaRow>(table.AreaId);
                if (area is null || area.IsArchived) return;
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
            var code = "LAN-" + Guid.NewGuid().ToString("N").ToUpperInvariant();
            cart.AssignOrderCode(code);
            if (table is not null) cart.AttachDiningTable(new(table.Id, table.Name, area!.Id, area.Name));
            var bill = OpenBill.Capture(Guid.NewGuid().ToString("N"), cart, 1);
            if (table is not null)
            {
                table.CurrentOrderCode = code;
                table.ReservationId = null;
                table.ReservationActorId = null;
                table.ReservationShiftId = null;
                table.UpdatedAt = SqliteDiningTableStore.NextRevision(table.UpdatedAt).ToString("O");
                connection.Update(table);
                reservation!.State = 2;
                reservation.ResultRevision = table.UpdatedAt;
                connection.Update(reservation);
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
