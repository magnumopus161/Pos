using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("open_bills")]
internal sealed class OpenBillRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed(Unique = true)] public string OrderCode { get; set; } = "";
    public string CartJson { get; set; } = "";
    public int Revision { get; set; }
    public int State { get; set; }
}

[Table("open_bill_audit")]
internal sealed class OpenBillAuditRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string BillId { get; set; } = "";
    public int Revision { get; set; }
    public int State { get; set; }
    public string ActorId { get; set; } = "";
    public string? WorkSessionId { get; set; }
    public string OccurredAt { get; set; } = "";
}

[Table("lan_bill_quantity_commands")]
internal sealed class LanBillQuantityRow
{
    [PrimaryKey] public string CommandId { get; set; } = "";
    public string BillId { get; set; } = "";
    public int ExpectedRevision { get; set; }
    public string ProductId { get; set; } = "";
    public int Delta { get; set; }
    public int ResultRevision { get; set; }
    public string ActorId { get; set; } = "";
    public string ShiftId { get; set; } = "";
}

[Table("lan_bill_line_note_commands")]
internal sealed class LanBillLineNoteRow
{
    [PrimaryKey] public string CommandId { get; set; } = "";
    public string CommandJson { get; set; } = "";
    public string BillId { get; set; } = "";
    public int ResultRevision { get; set; }
    public string ActorId { get; set; } = "";
    public string ShiftId { get; set; } = "";
}

[Table("lan_bill_line_options_commands")]
internal sealed class LanBillLineOptionsRow
{
    [PrimaryKey] public string CommandId { get; set; } = "";
    public string CommandJson { get; set; } = "";
    public string BillId { get; set; } = "";
    public int ResultRevision { get; set; }
    public string ActorId { get; set; } = "";
    public string ShiftId { get; set; } = "";
}

[Table("lan_bill_line_removal_commands")]
internal sealed class LanBillLineRemovalRow
{
    [PrimaryKey] public string CommandId { get; set; } = "";
    public string CommandJson { get; set; } = "";
    public string BillId { get; set; } = "";
    public int ResultRevision { get; set; }
    public string ActorId { get; set; } = "";
    public string ShiftId { get; set; } = "";
}

[Table("lan_bill_line_addition_commands")]
internal sealed class LanBillLineAdditionRow
{
    [PrimaryKey] public string CommandId { get; set; } = "";
    public string CommandJson { get; set; } = "";
    public int ResultRevision { get; set; }
    public string ActorId { get; set; } = "";
    public string ShiftId { get; set; } = "";
}

[Table("lan_bill_lock_commands")]
internal sealed class LanBillLockRow
{
    [PrimaryKey] public string CommandId { get; set; } = "";
    public string BillId { get; set; } = "";
    public int ExpectedRevision { get; set; }
    public int ResultRevision { get; set; }
    public string ActorId { get; set; } = "";
    public string ShiftId { get; set; } = "";
}

[Table("lan_release_payment_commands")]
internal sealed class LanReleasePaymentRow
{
    [PrimaryKey] public string CommandId { get; set; } = "";
    public string CommandJson { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string ShiftId { get; set; } = "";
    public string BillId { get; set; } = "";
    public int ExpectedBillRevision { get; set; }
    public int ResultBillRevision { get; set; }
    public string TableId { get; set; } = "";
    public string ExpectedTableRevision { get; set; } = "";
    public string ResultTableRevision { get; set; } = "";
    public string ReleasedAt { get; set; } = "";
}

[Table("lan_plain_bill_create_commands")]
internal sealed class LanPlainBillCreateRow
{
    [PrimaryKey] public string CommandId { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string ShiftId { get; set; } = "";
    public string TableId { get; set; } = "";
    public string ExpectedTableRevision { get; set; } = "";
    public string ReservationId { get; set; } = "";
    public string LinesJson { get; set; } = "";
    public string BillId { get; set; } = "";
    public string OrderCode { get; set; } = "";
    public int ResultRevision { get; set; }
}

/// <summary>Authoritative open-bill storage, checkout preparation, and LAN workspace command receipts.</summary>
public sealed partial class SqliteOpenBillStore(string databasePath, Func<Task<LicenseStatus>>? licenseStatus = null) : IOpenBillStore, ILanBillLockStore, ILanBillEditStore, ILanPlainBillCreateStore, ILanReleasePaymentStore, ILanBillLineOptionsStore, ILanBillLineRemovalStore, ILanBillLineAdditionStore
{
    private readonly Func<Task<LicenseStatus>>? _licenseStatus = licenseStatus;
    private readonly SQLiteAsyncConnection _db = new(databasePath,
        SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);

    private async Task ReadyAsync()
    {
        await _db.CreateTableAsync<OpenBillRow>();
        await _db.CreateTableAsync<OpenBillAuditRow>();
        await SqliteLanBillEventJournal.PrepareAsync(_db);
        await SqliteLanWorkspaceStore.PrepareAsync(_db);
        await _db.CreateTableAsync<PaymentSessionRow>();
        await _db.CreateTableAsync<OrderRow>();
        await _db.CreateTableAsync<DiningTableRow>();
        await SqliteDiningTableStore.PrepareReservationColumnsAsync(_db);
        await _db.CreateTableAsync<DiningAreaRow>();
        await _db.CreateTableAsync<DiningTableAuditEventRow>();
        await _db.CreateTableAsync<KitchenTicketRow>();
        await _db.CreateTableAsync<KitchenBillBaselineRow>();
    }

    public async Task<LanBillEditResult> ChangeQuantityAsync(LanChangeBillQuantityCommand command, string actorId, string shiftId)
    {
        if (command.CommandId == Guid.Empty || string.IsNullOrWhiteSpace(command.BillId) ||
            command.BillId.Length > 128 || string.IsNullOrWhiteSpace(command.ProductId) ||
            command.ProductId.Length > 128 || command.ExpectedRevision < 1 ||
            command.Delta is < -100 or > 100 or 0 ||
            string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId))
            return new(LanBillEditOutcome.Invalid);
        await ReadyAsync();
        await _db.CreateTableAsync<LanBillQuantityRow>();
        await _db.CreateTableAsync<ProductOptionAssignmentRow>();
        var result = new LanBillEditResult(LanBillEditOutcome.Conflict);
        await _db.RunInTransactionAsync(connection =>
        {
            var key = command.CommandId.ToString("D");
            var receipt = connection.Find<LanBillQuantityRow>(key);
            if (receipt is not null)
            {
                result = receipt.BillId == command.BillId && receipt.ExpectedRevision == command.ExpectedRevision &&
                    receipt.ProductId == command.ProductId && receipt.Delta == command.Delta &&
                    receipt.ActorId == actorId && receipt.ShiftId == shiftId
                    ? new(LanBillEditOutcome.Replayed, receipt.ResultRevision) : new(LanBillEditOutcome.Invalid);
                return;
            }
            var row = connection.Find<OpenBillRow>(command.BillId);
            if (row is null) { result = new(LanBillEditOutcome.Missing); return; }
            // A conflict must carry the authoritative revision so the client can reconcile explicitly
            // instead of guessing or silently overwriting the winning write.
            if (row.Revision != command.ExpectedRevision || row.State != (int)OpenBillState.Open ||
                connection.Find<OrderRow>(row.OrderCode) is not null ||
                connection.Table<PaymentSessionRow>().Any(payment => payment.OrderCode == row.OrderCode))
            { result = new(LanBillEditOutcome.Conflict, row.Revision); return; }
            var bill = FromRow(row);
            var cart = bill.RestoreCart();
            if (!TableStillOwned(connection, cart.DiningTable, row.OrderCode))
            { result = new(LanBillEditOutcome.Conflict, row.Revision); return; }
            // No remote manipulation of promotions, customer discounts, kitchen work, inventory overrides
            // or configured options until those workflows have authoritative server-side handlers.
            if (cart.Adjustments.Count != 0 || cart.AppliedPrices.Count != 0 ||
                cart.AppliedServiceCharges.Count != 0 || cart.PriceOverrides.Count != 0)
            { result = new(LanBillEditOutcome.Conflict, row.Revision); return; }
            var matching = cart.Lines.Where(line => line.Product.Id == command.ProductId).ToArray();
            if (matching.Length != 1) { result = new(LanBillEditOutcome.Conflict, row.Revision); return; }
            var line = matching[0];
            if (line.SelectedOptions.Count != 0 || line.IsCombo || line.InventoryOverride is not null ||
                line.OverrideUnitPrice is not null || line.ScheduledUnitPrice is not null ||
                line.PreparationStatus != PreparationLineStatus.New ||
                !string.IsNullOrEmpty(line.Note) || command.Delta > 0 &&
                (line.Quantity > 100 - command.Delta ||
                 connection.Find<ProductRow>(command.ProductId) is not { IsAvailable: true, IsArchived: false } product ||
                 product.Price != line.Product.Price ||
                 connection.Table<ProductOptionAssignmentRow>().Any(option => option.ProductId == command.ProductId)))
            { result = new(LanBillEditOutcome.Conflict, row.Revision); return; }
            // Capture rejects an empty cart. Treat removing its last unit as a
            // conflict rather than throwing after the remote command was accepted.
            if (line.Quantity + command.Delta < 0 ||
                line.Quantity + command.Delta == 0 && cart.Lines.Count == 1)
            { result = new(LanBillEditOutcome.Conflict, row.Revision); return; }
            cart.Change(line, command.Delta);
            var updated = OpenBill.Capture(row.Id, cart, row.Revision + 1);
            // Cart mutation must not detach the bill's table, identity or change financial context.
            if (updated.OrderCode != row.OrderCode || updated.State != OpenBillState.Open)
            { result = new(LanBillEditOutcome.Conflict, row.Revision); return; }
            connection.Update(ToRow(updated));
            WriteAudit(connection, updated, actorId, shiftId, "quantity");
            connection.Insert(new LanBillQuantityRow { CommandId = key, BillId = command.BillId,
                ExpectedRevision = command.ExpectedRevision, ProductId = command.ProductId,
                Delta = command.Delta, ResultRevision = updated.Revision, ActorId = actorId, ShiftId = shiftId });
            result = new(LanBillEditOutcome.Applied, updated.Revision);
        });
        return result;
    }

    public async Task<LanChangeBillQuantityReceipt?> FindQuantityReceiptAsync(Guid commandId, string actorId, string shiftId)
    {
        if (commandId == Guid.Empty || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId)) return null;
        await ReadyAsync();
        await _db.CreateTableAsync<LanBillQuantityRow>();
        var row = await _db.FindAsync<LanBillQuantityRow>(commandId.ToString("D"));
        return row is not null && row.ActorId == actorId && row.ShiftId == shiftId
            ? new(new(commandId, row.BillId, row.ExpectedRevision, row.ProductId, row.Delta), row.ResultRevision) : null;
    }

    public async Task<LanBillEditResult> ChangeLineNoteAsync(LanChangeBillLineNoteCommand command, string actorId, string shiftId)
    {
        if (!IsValidNoteCommand(command) || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId))
            return new(LanBillEditOutcome.Invalid);
        await ReadyAsync();
        await _db.CreateTableAsync<LanBillLineNoteRow>();
        var commandJson = System.Text.Json.JsonSerializer.Serialize(command);
        var result = new LanBillEditResult(LanBillEditOutcome.Conflict);
        await _db.RunInTransactionAsync(connection =>
        {
            var key = command.CommandId.ToString("D");
            var receipt = connection.Find<LanBillLineNoteRow>(key);
            if (receipt is not null)
            {
                result = receipt.ActorId == actorId && receipt.ShiftId == shiftId && receipt.CommandJson == commandJson
                    ? new(LanBillEditOutcome.Replayed, receipt.ResultRevision)
                    : new(LanBillEditOutcome.Invalid);
                return;
            }

            var row = connection.Find<OpenBillRow>(command.BillId);
            if (row is null) { result = new(LanBillEditOutcome.Missing); return; }
            if (row.Revision != command.ExpectedRevision || row.State != (int)OpenBillState.Open ||
                connection.Find<OrderRow>(row.OrderCode) is not null ||
                connection.Table<PaymentSessionRow>().Any(payment => payment.OrderCode == row.OrderCode))
            { result = new(LanBillEditOutcome.Conflict, row.Revision); return; }

            var bill = FromRow(row);
            var cart = bill.RestoreCart();
            if (cart.DiningTable is null || !TableStillOwned(connection, cart.DiningTable, row.OrderCode) ||
                cart.Adjustments.Count != 0 || cart.AppliedPrices.Count != 0 ||
                cart.AppliedServiceCharges.Count != 0 || cart.PriceOverrides.Count != 0 ||
                command.LineIndex >= cart.Lines.Count)
            { result = new(LanBillEditOutcome.Conflict, row.Revision); return; }

            var line = cart.Lines[command.LineIndex];
            var normalizedNote = NormalizeNoteValue(command.Note);
            if (!string.Equals(LanBillLine.Fingerprint(line), command.ExpectedLineFingerprint, StringComparison.Ordinal) ||
                !IsLanLineNoteSafe(line) || UnsafeNoteMergeTarget(cart, line, normalizedNote) is not null)
            { result = new(LanBillEditOutcome.Conflict, row.Revision); return; }

            cart.SetNote(line, normalizedNote);
            var updated = OpenBill.Capture(row.Id, cart, row.Revision + 1);
            if (updated.OrderCode != row.OrderCode || updated.State != OpenBillState.Open)
            { result = new(LanBillEditOutcome.Conflict, row.Revision); return; }
            connection.Update(ToRow(updated));
            WriteAudit(connection, updated, actorId, shiftId, "note_changed");
            SqliteLanWorkspaceStore.Append(connection, "bill", updated.Id,
                updated.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture), "bill.refetch");
            connection.Insert(new LanBillLineNoteRow
            {
                CommandId = key,
                CommandJson = commandJson,
                BillId = command.BillId,
                ResultRevision = updated.Revision,
                ActorId = actorId,
                ShiftId = shiftId
            });
            result = new(LanBillEditOutcome.Applied, updated.Revision);
        });
        return result;
    }

    public async Task<LanChangeBillLineNoteReceipt?> FindLineNoteReceiptAsync(
        LanChangeBillLineNoteCommand command, string actorId, string shiftId)
    {
        if (!IsValidNoteCommand(command) || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId)) return null;
        await ReadyAsync();
        await _db.CreateTableAsync<LanBillLineNoteRow>();
        var row = await _db.FindAsync<LanBillLineNoteRow>(command.CommandId.ToString("D"));
        var commandJson = System.Text.Json.JsonSerializer.Serialize(command);
        return row is not null && row.ActorId == actorId && row.ShiftId == shiftId && row.CommandJson == commandJson
            ? new(command, row.ResultRevision)
            : null;
    }

    public async Task<LanBillEditResult> ChangeLineOptionsAsync(LanChangeBillLineOptionsCommand command, string actorId, string shiftId)
    {
        if (!IsValidOptionsCommand(command) || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId))
            return new(LanBillEditOutcome.Invalid);
        await ReadyAsync();
        await _db.CreateTableAsync<LanBillLineOptionsRow>();
        await _db.CreateTableAsync<ProductRow>();
        await _db.CreateTableAsync<ProductOptionAssignmentRow>();
        await _db.CreateTableAsync<OptionGroupRow>();
        await _db.CreateTableAsync<OptionValueRow>();
        var commandJson = System.Text.Json.JsonSerializer.Serialize(command);
        var result = new LanBillEditResult(LanBillEditOutcome.Conflict);
        await _db.RunInTransactionAsync(connection =>
        {
            var key = command.CommandId.ToString("D");
            var receipt = connection.Find<LanBillLineOptionsRow>(key);
            if (receipt is not null)
            {
                result = receipt.ActorId == actorId && receipt.ShiftId == shiftId && receipt.CommandJson == commandJson
                    ? new(LanBillEditOutcome.Replayed, receipt.ResultRevision)
                    : new(LanBillEditOutcome.Invalid);
                return;
            }

            var row = connection.Find<OpenBillRow>(command.BillId);
            if (row is null) { result = new(LanBillEditOutcome.Missing); return; }
            if (row.Revision != command.ExpectedRevision || row.State != (int)OpenBillState.Open ||
                connection.Find<OrderRow>(row.OrderCode) is not null ||
                connection.Table<PaymentSessionRow>().Any(payment => payment.OrderCode == row.OrderCode))
            { result = new(LanBillEditOutcome.Conflict, row.Revision); return; }

            var bill = FromRow(row);
            var cart = bill.RestoreCart();
            if (cart.DiningTable is null || !TableStillOwned(connection, cart.DiningTable, row.OrderCode) ||
                cart.Adjustments.Count != 0 || cart.AppliedPrices.Count != 0 ||
                cart.AppliedServiceCharges.Count != 0 || cart.PriceOverrides.Count != 0 ||
                command.LineIndex >= cart.Lines.Count)
            { result = new(LanBillEditOutcome.Conflict, row.Revision); return; }

            var line = cart.Lines[command.LineIndex];
            if (!string.Equals(LanBillLine.Fingerprint(line), command.ExpectedLineFingerprint, StringComparison.Ordinal) ||
                !IsLanLineNoteSafe(line) ||
                connection.Find<ProductRow>(line.Product.Id) is not { IsAvailable: true, IsArchived: false } product ||
                product.Price != line.Product.Price)
            { result = new(LanBillEditOutcome.Conflict, row.Revision); return; }
            var assignments = connection.Table<ProductOptionAssignmentRow>().Where(value => value.ProductId == line.Product.Id)
                .ToList().Select(value => new ProductOptionAssignment(value.ProductId, value.OptionGroupId, value.SortOrder, value.IsRequired)).ToArray();
            var groups = connection.Table<OptionGroupRow>().ToList().Select(group => new MenuOptionGroup(
                group.Id, group.Label, Enum.TryParse<OptionSelectionMode>(group.Mode, out var mode) ? mode : (OptionSelectionMode)(-1),
                group.MinSelections, group.MaxSelections, group.SortOrder, group.IsAvailable, group.IsArchived,
                connection.Table<OptionValueRow>().Where(value => value.GroupId == group.Id).ToList()
                    .Select(value => new MenuOptionValue(value.Id, value.Label, value.PriceAdjustment, value.SortOrder,
                        value.IsAvailable, value.IsArchived, value.IsDefault)).ToArray())).ToArray();
            var options = LanBillOptionSelectionResolver.Resolve(line.Product.Id, assignments, groups, command.Selections);
            if (options is null || line.Product.Price + options.Sum(option => option.PriceAdjustment) < 0 ||
                !cart.ReplaceLineOptions(line, options))
            { result = new(LanBillEditOutcome.Conflict, row.Revision); return; }

            var updated = OpenBill.Capture(row.Id, cart, row.Revision + 1);
            if (updated.OrderCode != row.OrderCode || updated.State != OpenBillState.Open)
            { result = new(LanBillEditOutcome.Conflict, row.Revision); return; }
            connection.Update(ToRow(updated));
            WriteAudit(connection, updated, actorId, shiftId, "options_changed");
            SqliteLanWorkspaceStore.Append(connection, "bill", updated.Id,
                updated.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture), "bill.refetch");
            connection.Insert(new LanBillLineOptionsRow
            {
                CommandId = key,
                CommandJson = commandJson,
                BillId = command.BillId,
                ResultRevision = updated.Revision,
                ActorId = actorId,
                ShiftId = shiftId
            });
            result = new(LanBillEditOutcome.Applied, updated.Revision);
        });
        return result;
    }

    public async Task<LanChangeBillLineOptionsReceipt?> FindLineOptionsReceiptAsync(
        LanChangeBillLineOptionsCommand command, string actorId, string shiftId)
    {
        if (!IsValidOptionsCommand(command) || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId)) return null;
        await ReadyAsync();
        await _db.CreateTableAsync<LanBillLineOptionsRow>();
        var row = await _db.FindAsync<LanBillLineOptionsRow>(command.CommandId.ToString("D"));
        var commandJson = System.Text.Json.JsonSerializer.Serialize(command);
        return row is not null && row.ActorId == actorId && row.ShiftId == shiftId && row.CommandJson == commandJson
            ? new(command, row.ResultRevision)
            : null;
    }

    public async Task<LanBillEditResult> AddLineAsync(LanAddBillLineCommand command, string actorId, string shiftId)
    {
        if (!IsValidAddition(command) || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId))
            return new(LanBillEditOutcome.Invalid);
        await ReadyAsync();
        await _db.CreateTableAsync<LanBillLineAdditionRow>();
        await _db.CreateTableAsync<ProductRow>();
        await _db.CreateTableAsync<CategoryRow>();
        await _db.CreateTableAsync<ProductOptionAssignmentRow>();
        await _db.CreateTableAsync<OptionGroupRow>();
        await _db.CreateTableAsync<OptionValueRow>();
        var json = System.Text.Json.JsonSerializer.Serialize(command);
        var result = new LanBillEditResult(LanBillEditOutcome.Conflict);
        await _db.RunInTransactionAsync(connection =>
        {
            var key = command.CommandId.ToString("D");
            var receipt = connection.Find<LanBillLineAdditionRow>(key);
            if (receipt is not null)
            {
                result = receipt.ActorId == actorId && receipt.ShiftId == shiftId && receipt.CommandJson == json
                    ? new(LanBillEditOutcome.Replayed, receipt.ResultRevision) : new(LanBillEditOutcome.Invalid);
                return;
            }
            var row = connection.Find<OpenBillRow>(command.BillId);
            if (row is null) { result = new(LanBillEditOutcome.Missing); return; }
            result = new(LanBillEditOutcome.Conflict, row.Revision);
            if (row.Revision != command.ExpectedRevision || row.State != (int)OpenBillState.Open ||
                connection.Find<OrderRow>(row.OrderCode) is not null ||
                connection.Table<PaymentSessionRow>().Any(payment => payment.OrderCode == row.OrderCode)) return;
            var cart = FromRow(row).RestoreCart();
            if (cart.DiningTable is null || !TableStillOwned(connection, cart.DiningTable, row.OrderCode) ||
                cart.Adjustments.Count != 0 || cart.AppliedPrices.Count != 0 ||
                cart.AppliedServiceCharges.Count != 0 || cart.PriceOverrides.Count != 0 ||
                cart.Lines.Count >= 256 || cart.Lines.Any(line => !IsLanLineNoteSafe(line))) return;
            if (connection.Find<ProductRow>(command.ProductId) is not { IsAvailable: true, IsArchived: false } product ||
                product.Price < 0 || product.CategoryId is { Length: > 0 } categoryId &&
                connection.Find<CategoryRow>(categoryId) is not { IsActive: true, IsArchived: false }) return;
            var assignments = connection.Table<ProductOptionAssignmentRow>().Where(value => value.ProductId == product.Id)
                .ToList().Select(value => new ProductOptionAssignment(value.ProductId, value.OptionGroupId, value.SortOrder, value.IsRequired)).ToArray();
            var groups = connection.Table<OptionGroupRow>().ToList().Select(group => new MenuOptionGroup(
                group.Id, group.Label, Enum.TryParse<OptionSelectionMode>(group.Mode, out var mode) ? mode : (OptionSelectionMode)(-1),
                group.MinSelections, group.MaxSelections, group.SortOrder, group.IsAvailable, group.IsArchived,
                connection.Table<OptionValueRow>().Where(value => value.GroupId == group.Id).ToList()
                    .Select(value => new MenuOptionValue(value.Id, value.Label, value.PriceAdjustment, value.SortOrder,
                        value.IsAvailable, value.IsArchived, value.IsDefault)).ToArray())).ToArray();
            var options = LanBillOptionSelectionResolver.Resolve(product.Id, assignments, groups, command.Selections);
            if (options is null || product.Price + options.Sum(option => option.PriceAdjustment) < 0) return;
            // AddConfigured may merge an identical line. Guard merged quantities and price drift too.
            if (cart.Lines.Any(line => line.Product.Id == product.Id && line.Product.Price != product.Price)) return;
            cart.AddConfigured(new Product(product.Id, product.Name, product.Price, product.Category), options,
                command.Note.Trim(), command.Quantity);
            if (cart.Lines.Any(line => line.Quantity > 100)) return;
            var updated = OpenBill.Capture(row.Id, cart, checked(row.Revision + 1));
            if (updated.OrderCode != row.OrderCode || updated.State != OpenBillState.Open) return;
            connection.Update(ToRow(updated));
            WriteAudit(connection, updated, actorId, shiftId, "line_added");
            SqliteLanWorkspaceStore.Append(connection, "bill", updated.Id,
                updated.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture), "bill.refetch");
            connection.Insert(new LanBillLineAdditionRow { CommandId = key, CommandJson = json,
                ResultRevision = updated.Revision, ActorId = actorId, ShiftId = shiftId });
            result = new(LanBillEditOutcome.Applied, updated.Revision);
        });
        return result;
    }

    public async Task<LanAddBillLineReceipt?> FindAddLineReceiptAsync(LanAddBillLineCommand command, string actorId, string shiftId)
    {
        if (!IsValidAddition(command) || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId)) return null;
        await ReadyAsync();
        await _db.CreateTableAsync<LanBillLineAdditionRow>();
        var row = await _db.FindAsync<LanBillLineAdditionRow>(command.CommandId.ToString("D"));
        return row is not null && row.ActorId == actorId && row.ShiftId == shiftId &&
            row.CommandJson == System.Text.Json.JsonSerializer.Serialize(command) ? new(command, row.ResultRevision) : null;
    }

    private static bool IsValidAddition(LanAddBillLineCommand command) => command.CommandId != Guid.Empty &&
        !string.IsNullOrWhiteSpace(command.BillId) && command.BillId.Length <= 128 && command.ExpectedRevision >= 1 &&
        !string.IsNullOrWhiteSpace(command.ProductId) && command.ProductId.Length <= 128 && command.Quantity is >= 1 and <= 100 &&
        command.Note is not null && command.Note.Length <= 500 && command.Selections is not null && command.Selections.Count <= 64 &&
        command.Selections.All(selection => selection is not null && !string.IsNullOrWhiteSpace(selection.GroupId) &&
            selection.GroupId.Length <= 128 && !string.IsNullOrWhiteSpace(selection.ValueId) && selection.ValueId.Length <= 128) &&
        command.Selections.Distinct().Count() == command.Selections.Count;

    public async Task<LanBillEditResult> RemoveLineAsync(LanRemoveBillLineCommand command, string actorId, string shiftId)
    {
        if (!IsValidRemoval(command) || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId))
            return new(LanBillEditOutcome.Invalid);
        await ReadyAsync();
        await _db.CreateTableAsync<LanBillLineRemovalRow>();
        var json = System.Text.Json.JsonSerializer.Serialize(command);
        var result = new LanBillEditResult(LanBillEditOutcome.Conflict);
        await _db.RunInTransactionAsync(connection =>
        {
            var key = command.CommandId.ToString("D");
            var receipt = connection.Find<LanBillLineRemovalRow>(key);
            if (receipt is not null)
            {
                result = receipt.ActorId == actorId && receipt.ShiftId == shiftId && receipt.CommandJson == json
                    ? new(LanBillEditOutcome.Replayed, receipt.ResultRevision) : new(LanBillEditOutcome.Invalid);
                return;
            }
            var row = connection.Find<OpenBillRow>(command.BillId);
            if (row is null) { result = new(LanBillEditOutcome.Missing); return; }
            result = new(LanBillEditOutcome.Conflict, row.Revision);
            if (row.Revision != command.ExpectedRevision || row.State != (int)OpenBillState.Open ||
                connection.Find<OrderRow>(row.OrderCode) is not null ||
                connection.Table<PaymentSessionRow>().Any(payment => payment.OrderCode == row.OrderCode)) return;
            var cart = FromRow(row).RestoreCart();
            if (cart.DiningTable is null || !TableStillOwned(connection, cart.DiningTable, row.OrderCode) ||
                cart.Adjustments.Count != 0 || cart.AppliedPrices.Count != 0 ||
                cart.AppliedServiceCharges.Count != 0 || cart.PriceOverrides.Count != 0 ||
                cart.Lines.Count <= 1 || command.LineIndex >= cart.Lines.Count) return;
            var line = cart.Lines[command.LineIndex];
            if (!IsLanLineNoteSafe(line) ||
                !string.Equals(LanBillLine.Fingerprint(line), command.ExpectedLineFingerprint, StringComparison.Ordinal)) return;
            cart.Change(line, -line.Quantity);
            var updated = OpenBill.Capture(row.Id, cart, checked(row.Revision + 1));
            if (updated.OrderCode != row.OrderCode || updated.State != OpenBillState.Open) return;
            connection.Update(ToRow(updated));
            WriteAudit(connection, updated, actorId, shiftId, "line_removed");
            SqliteLanWorkspaceStore.Append(connection, "bill", updated.Id,
                updated.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture), "bill.refetch");
            connection.Insert(new LanBillLineRemovalRow { CommandId = key, CommandJson = json,
                BillId = row.Id, ResultRevision = updated.Revision, ActorId = actorId, ShiftId = shiftId });
            result = new(LanBillEditOutcome.Applied, updated.Revision);
        });
        return result;
    }

    public async Task<LanRemoveBillLineReceipt?> FindRemoveLineReceiptAsync(
        LanRemoveBillLineCommand command, string actorId, string shiftId)
    {
        if (!IsValidRemoval(command) || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId)) return null;
        await ReadyAsync();
        await _db.CreateTableAsync<LanBillLineRemovalRow>();
        var receipt = await _db.FindAsync<LanBillLineRemovalRow>(command.CommandId.ToString("D"));
        return receipt is not null && receipt.ActorId == actorId && receipt.ShiftId == shiftId &&
            receipt.CommandJson == System.Text.Json.JsonSerializer.Serialize(command)
            ? new(command, receipt.ResultRevision) : null;
    }

    private static bool IsValidRemoval(LanRemoveBillLineCommand command) =>
        command.CommandId != Guid.Empty && !string.IsNullOrWhiteSpace(command.BillId) && command.BillId.Length <= 128 &&
        command.ExpectedRevision >= 1 && command.LineIndex is >= 0 and <= 255 &&
        command.ExpectedLineFingerprint is { Length: 64 } && command.ExpectedLineFingerprint.All(Uri.IsHexDigit);

    private static bool IsValidOptionsCommand(LanChangeBillLineOptionsCommand command) =>
        command.CommandId != Guid.Empty && !string.IsNullOrWhiteSpace(command.BillId) && command.BillId.Length <= 128 &&
        command.ExpectedRevision >= 1 && command.LineIndex is >= 0 and <= 255 &&
        command.ExpectedLineFingerprint is { Length: 64 } && command.ExpectedLineFingerprint.All(Uri.IsHexDigit) &&
        command.Selections is { Count: <= 64 } && command.Selections.All(selection => selection is not null &&
            !string.IsNullOrWhiteSpace(selection.GroupId) && selection.GroupId.Length <= 128 &&
            !string.IsNullOrWhiteSpace(selection.ValueId) && selection.ValueId.Length <= 128);

    private static bool IsValidNoteCommand(LanChangeBillLineNoteCommand command) =>
        command.CommandId != Guid.Empty && !string.IsNullOrWhiteSpace(command.BillId) && command.BillId.Length <= 128 &&
        command.ExpectedRevision >= 1 && command.LineIndex is >= 0 and <= 255 &&
        !string.IsNullOrWhiteSpace(command.ExpectedLineFingerprint) && command.ExpectedLineFingerprint.Length == 64 &&
        command.ExpectedLineFingerprint.All(Uri.IsHexDigit) && command.Note is not { Length: > 500 };

    private static string NormalizeNoteValue(string? note) =>
        string.Join(' ', (note ?? string.Empty).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static bool IsLanLineNoteSafe(CartLine line) =>
        !line.IsCombo && line.InventoryOverride is null && line.OverrideUnitPrice is null &&
        line.ScheduledUnitPrice is null && line.PriceOverride is null &&
        line.PreparationStatus == PreparationLineStatus.New;

    private static CartLine? UnsafeNoteMergeTarget(Cart cart, CartLine line, string normalizedNote) =>
        cart.Lines.FirstOrDefault(candidate => !ReferenceEquals(candidate, line) &&
            candidate.InventoryOverride is null && line.InventoryOverride is null &&
            candidate.Product.Id == line.Product.Id &&
            string.Equals(candidate.Note, normalizedNote, StringComparison.Ordinal) &&
            SameLanOptions(candidate.SelectedOptions, line.SelectedOptions) &&
            !IsLanLineNoteSafe(candidate));

    private static bool SameLanOptions(IReadOnlyList<CartSelectedOption> left, IReadOnlyList<CartSelectedOption> right) =>
        left.Count == right.Count &&
        left.OrderBy(option => option.GroupId, StringComparer.Ordinal).ThenBy(option => option.ValueId, StringComparer.Ordinal)
            .Zip(right.OrderBy(option => option.GroupId, StringComparer.Ordinal).ThenBy(option => option.ValueId, StringComparer.Ordinal))
            .All(pair => pair.First.GroupId == pair.Second.GroupId && pair.First.ValueId == pair.Second.ValueId);

    public async Task<LanLockBillResult> LockAsync(LanLockBillCommand command, string actorId, string shiftId)
    {
        if (command.CommandId == Guid.Empty || string.IsNullOrWhiteSpace(command.BillId) ||
            command.BillId.Length > 128 || command.ExpectedRevision < 1 ||
            string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId))
            return new(LanBillLockOutcome.Invalid);
        await ReadyAsync();
        await _db.CreateTableAsync<LanBillLockRow>();
        var result = new LanLockBillResult(LanBillLockOutcome.Conflict);
        await _db.RunInTransactionAsync(connection =>
        {
            var key = command.CommandId.ToString("D");
            var receipt = connection.Find<LanBillLockRow>(key);
            if (receipt is not null)
            {
                result = receipt.BillId == command.BillId && receipt.ExpectedRevision == command.ExpectedRevision &&
                    receipt.ActorId == actorId && receipt.ShiftId == shiftId
                    ? new(LanBillLockOutcome.Replayed, receipt.ResultRevision)
                    : new(LanBillLockOutcome.Invalid);
                return;
            }
            var bill = connection.Find<OpenBillRow>(command.BillId);
            if (bill is null) { result = new(LanBillLockOutcome.Missing); return; }
            if (bill.Revision != command.ExpectedRevision || bill.State != (int)OpenBillState.Open ||
                connection.Find<OrderRow>(bill.OrderCode) is not null ||
                connection.Table<PaymentSessionRow>().Any(row => row.OrderCode == bill.OrderCode) ||
                !TableStillOwned(connection, FromRow(bill).RestoreCart().DiningTable, bill.OrderCode))
            { result = new(LanBillLockOutcome.Conflict, bill.Revision); return; }
            bill.State = (int)OpenBillState.PaymentInProgress;
            bill.Revision = checked(bill.Revision + 1);
            connection.Update(bill);
            WriteAudit(connection, FromRow(bill), actorId, shiftId, "lock");
            connection.Insert(new LanBillLockRow { CommandId = key, BillId = command.BillId,
                ExpectedRevision = command.ExpectedRevision, ResultRevision = bill.Revision,
                ActorId = actorId, ShiftId = shiftId });
            result = new(LanBillLockOutcome.Applied, bill.Revision);
        });
        return result;
    }

    public async Task<LanLockBillReceipt?> FindCommittedAsync(Guid commandId, string actorId, string shiftId)
    {
        if (commandId == Guid.Empty || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId)) return null;
        await ReadyAsync();
        await _db.CreateTableAsync<LanBillLockRow>();
        var row = await _db.FindAsync<LanBillLockRow>(commandId.ToString("D"));
        return row is not null && row.ActorId == actorId && row.ShiftId == shiftId
            ? new(new(commandId, row.BillId, row.ExpectedRevision), row.ResultRevision) : null;
    }

    public async Task<LanReleasePaymentResult> ReleasePaymentAsync(LanReleasePaymentCommand command, string actorId, string shiftId)
    {
        var normalized = NormalizeReleaseCommand(command);
        if (normalized is null || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId))
            return new(LanReleasePaymentOutcome.Invalid);
        await ReadyAsync();
        await _db.CreateTableAsync<LanReleasePaymentRow>();
        await _db.CreateTableAsync<CouponReservationRow>();
        await _db.CreateTableAsync<DiscountAuditEventRow>();
        var result = new LanReleasePaymentResult(LanReleasePaymentOutcome.Conflict);
        await _db.RunInTransactionAsync(connection =>
        {
            var key = normalized.CommandId.ToString("D");
            var commandJson = System.Text.Json.JsonSerializer.Serialize(normalized);
            var existing = connection.Find<LanReleasePaymentRow>(key);
            if (existing is not null)
            {
                result = existing.ActorId == actorId && existing.ShiftId == shiftId && existing.CommandJson == commandJson
                    ? ToReleaseResult(existing, LanReleasePaymentOutcome.Replayed)
                    : new(LanReleasePaymentOutcome.ChangedIntent);
                return;
            }

            var row = connection.Find<OpenBillRow>(normalized.BillId);
            if (row is null) { result = new(LanReleasePaymentOutcome.Missing); return; }
            if (row.Revision != normalized.ExpectedBillRevision || row.State != (int)OpenBillState.PaymentInProgress)
            { result = CurrentReleaseState(connection, row, LanReleasePaymentOutcome.Conflict); return; }
            if (connection.Find<OrderRow>(row.OrderCode) is not null)
            { result = CurrentReleaseState(connection, row, LanReleasePaymentOutcome.Conflict); return; }

            var bill = FromRow(row);
            var table = bill.RestoreCart().DiningTable;
            DiningTableRow? tableRow = null;
            if (table is null)
            {
                if (normalized.ExpectedTableId is not null || normalized.ExpectedTableRevision is not null)
                { result = CurrentReleaseState(connection, row, LanReleasePaymentOutcome.Conflict); return; }
            }
            else
            {
                if (normalized.ExpectedTableId != table.TableId || string.IsNullOrWhiteSpace(normalized.ExpectedTableRevision))
                { result = CurrentReleaseState(connection, row, LanReleasePaymentOutcome.Conflict); return; }
                tableRow = connection.Find<DiningTableRow>(table.TableId);
                var area = tableRow is null ? null : connection.Find<DiningAreaRow>(tableRow.AreaId);
                if (tableRow is null || tableRow.IsArchived || area is null || area.IsArchived ||
                    tableRow.CurrentOrderCode != row.OrderCode ||
                    tableRow.Status is not ((int)DiningTableStatus.Occupied or (int)DiningTableStatus.AwaitingPayment) ||
                    !string.Equals(tableRow.UpdatedAt, normalized.ExpectedTableRevision, StringComparison.Ordinal))
                { result = CurrentReleaseState(connection, row, LanReleasePaymentOutcome.Conflict); return; }
            }

            var payment = connection.Table<PaymentSessionRow>().FirstOrDefault(item => item.OrderCode == row.OrderCode);
            var releasedAt = DateTimeOffset.UtcNow;
            if (payment is not null)
            {
                var session = System.Text.Json.JsonSerializer.Deserialize<PaymentSession>(payment.SessionJson);
                if (session is null || session.Lines.Count != 0)
                { result = CurrentReleaseState(connection, row, LanReleasePaymentOutcome.Conflict); return; }
                foreach (var reservation in connection.Table<CouponReservationRow>()
                    .Where(item => item.PaymentSessionId == session.Id && item.Status == (int)CouponReservationStatus.Reserved).ToList())
                {
                    reservation.Status = (int)(DateTimeOffset.Parse(reservation.ExpiresAt) <= releasedAt
                        ? CouponReservationStatus.Expired : CouponReservationStatus.Released);
                    connection.Update(reservation);
                    var auditId = $"lan-coupon-release:{session.Id}";
                    if (connection.Find<DiscountAuditEventRow>(auditId) is null)
                        connection.Insert(new DiscountAuditEventRow
                        {
                            Id = auditId,
                            Action = "CouponRelease",
                            QuoteKey = session.SnapshotKey,
                            ActorId = actorId,
                            WorkSessionId = shiftId,
                            Timestamp = releasedAt.ToString("O"),
                            Reason = "Release coupon khi hủy thanh toán",
                            OrderCode = row.OrderCode,
                            Source = (int)PriceAdjustmentSource.Coupon,
                            RuleId = reservation.CouponId,
                            RuleVersion = reservation.CouponVersion,
                            SafeReference = reservation.NormalizedCode.Length <= 4 ? "****" :
                                $"{reservation.NormalizedCode[..2]}***{reservation.NormalizedCode[^2..]}",
                        });
                }
                connection.Delete(payment);
            }

            row.State = (int)OpenBillState.Open;
            row.Revision = checked(row.Revision + 1);
            connection.Update(row);
            string? resultTableRevision = null;
            if (tableRow is not null)
            {
                tableRow.Status = (int)DiningTableStatus.Occupied;
                tableRow.UpdatedAt = SqliteDiningTableStore.NextRevision(tableRow.UpdatedAt).ToString("O");
                connection.Update(tableRow);
                resultTableRevision = tableRow.UpdatedAt;
                SqliteLanWorkspaceStore.Append(connection, "table", tableRow.Id, tableRow.UpdatedAt, "table.status_changed");
            }
            WriteAudit(connection, FromRow(row), actorId, shiftId, "release-payment");
            SqliteLanWorkspaceStore.Append(connection, "bill", row.Id, row.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture), "bill.refetch");
            var receipt = new LanReleasePaymentRow
            {
                CommandId = key,
                CommandJson = commandJson,
                ActorId = actorId,
                ShiftId = shiftId,
                BillId = row.Id,
                ExpectedBillRevision = normalized.ExpectedBillRevision,
                ResultBillRevision = row.Revision,
                TableId = table?.TableId ?? "",
                ExpectedTableRevision = normalized.ExpectedTableRevision ?? "",
                ResultTableRevision = resultTableRevision ?? "",
                ReleasedAt = releasedAt.ToString("O")
            };
            connection.Insert(receipt);
            result = ToReleaseResult(receipt, LanReleasePaymentOutcome.Applied);
        });
        return result;
    }

    public async Task<LanReleasePaymentReceipt?> FindReleasePaymentReceiptAsync(LanReleasePaymentCommand command, string actorId, string shiftId)
    {
        var normalized = NormalizeReleaseCommand(command);
        if (normalized is null || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId)) return null;
        await ReadyAsync();
        await _db.CreateTableAsync<LanReleasePaymentRow>();
        var row = await _db.FindAsync<LanReleasePaymentRow>(normalized.CommandId.ToString("D"));
        return row is not null && row.ActorId == actorId && row.ShiftId == shiftId &&
            row.CommandJson == System.Text.Json.JsonSerializer.Serialize(normalized)
            ? ToReleaseReceipt(row, normalized) : null;
    }

    private static LanReleasePaymentCommand? NormalizeReleaseCommand(LanReleasePaymentCommand command)
    {
        var billId = command.BillId?.Trim();
        var tableId = string.IsNullOrWhiteSpace(command.ExpectedTableId) ? null : command.ExpectedTableId.Trim();
        var tableRevision = string.IsNullOrWhiteSpace(command.ExpectedTableRevision) ? null : command.ExpectedTableRevision.Trim();
        if (command.CommandId == Guid.Empty || string.IsNullOrWhiteSpace(billId) || billId.Length > 128 ||
            command.ExpectedBillRevision < 1 || (tableId is null) != (tableRevision is null) ||
            tableId?.Length > 128 || tableRevision?.Length > 64) return null;
        return command with { BillId = billId, ExpectedTableId = tableId, ExpectedTableRevision = tableRevision };
    }

    private static LanReleasePaymentResult ToReleaseResult(LanReleasePaymentRow row, LanReleasePaymentOutcome outcome) => new(
        outcome, row.BillId, row.ResultBillRevision, OpenBillState.Open,
        string.IsNullOrEmpty(row.TableId) ? null : row.TableId,
        string.IsNullOrEmpty(row.ResultTableRevision) ? null : row.ResultTableRevision,
        string.IsNullOrEmpty(row.TableId) ? null : DiningTableStatus.Occupied);

    private static LanReleasePaymentReceipt ToReleaseReceipt(LanReleasePaymentRow row, LanReleasePaymentCommand command) => new(
        command, row.ActorId, row.ShiftId, row.BillId, row.ExpectedBillRevision, row.ResultBillRevision,
        string.IsNullOrEmpty(row.TableId) ? null : row.TableId,
        string.IsNullOrEmpty(row.ExpectedTableRevision) ? null : row.ExpectedTableRevision,
        string.IsNullOrEmpty(row.ResultTableRevision) ? null : row.ResultTableRevision,
        DateTimeOffset.Parse(row.ReleasedAt, System.Globalization.CultureInfo.InvariantCulture));

    private static LanReleasePaymentResult CurrentReleaseState(SQLiteConnection connection, OpenBillRow row, LanReleasePaymentOutcome outcome)
    {
        string? tableId = null;
        string? tableRevision = null;
        DiningTableStatus? tableStatus = null;
        var table = FromRow(row).RestoreCart().DiningTable;
        if (table is not null && connection.Find<DiningTableRow>(table.TableId) is { } tableRow &&
            tableRow.CurrentOrderCode == row.OrderCode && !tableRow.IsArchived &&
            connection.Find<DiningAreaRow>(tableRow.AreaId) is { IsArchived: false })
        {
            tableId = tableRow.Id;
            tableRevision = tableRow.UpdatedAt;
            tableStatus = (DiningTableStatus)tableRow.Status;
        }
        return new(outcome, row.Id, row.Revision, (OpenBillState)row.State, tableId, tableRevision, tableStatus);
    }

    public async Task<OpenBill?> FindAsync(string id)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<OpenBillRow>(id);
        return row is null ? null : FromRow(row);
    }

    public async Task<IReadOnlyList<OpenBill>> ActiveAsync()
    {
        await ReadyAsync();
        var rows = await _db.Table<OpenBillRow>().Where(row => row.State == (int)OpenBillState.Open
            || row.State == (int)OpenBillState.PaymentInProgress).OrderBy(row => row.OrderCode).ToListAsync();
        return rows.Select(FromRow).ToArray();
    }

    // Atomic, intentionally restricted first bill: do not expose arbitrary CartJson over LAN.
    // Host must authenticate actor, open shift, Sales/Tables entitlement on *every* request,
    // including replay, before calling this store. This method is not mounted by MAUI.
    public async Task<LanCreateBillResult> CreatePlainBillAsync(
        LanCreatePlainBillCommand command, string actorId, string shiftId)
    {
        if (command.CommandId == Guid.Empty || string.IsNullOrWhiteSpace(actorId) ||
            string.IsNullOrWhiteSpace(shiftId) || string.IsNullOrWhiteSpace(command.TableId) ||
            command.TableId.Length > 128 || string.IsNullOrWhiteSpace(command.ExpectedTableRevision) ||
            command.ExpectedTableRevision.Length > 64 || command.Lines is null or { Count: < 1 or > 32 } ||
            command.Lines.Any(line => line is null || string.IsNullOrWhiteSpace(line.ProductId) ||
                line.ProductId.Length > 128 || line.Quantity is < 1 or > 100) ||
            command.Lines.Select(line => line.ProductId).Distinct(StringComparer.Ordinal).Count() != command.Lines.Count)
            return new(LanCreateBillOutcome.Invalid);
        await ReadyAsync();
        await _db.CreateTableAsync<ProductRow>();
        await _db.CreateTableAsync<CategoryRow>();
        await _db.CreateTableAsync<ProductOptionAssignmentRow>();
        await _db.CreateTableAsync<SettingRow>(); // The VAT policy is read in the creation transaction.
        await _db.CreateTableAsync<LanPlainBillCreateRow>();
        await _db.CreateTableAsync<LanTableReservationRow>();
        try { await _db.ExecuteAsync("ALTER TABLE lan_plain_bill_create_commands ADD COLUMN ReservationId TEXT"); }
        catch (SQLiteException ex) when (ex.Message.Contains("duplicate column", StringComparison.OrdinalIgnoreCase)) { }
        var linesJson = System.Text.Json.JsonSerializer.Serialize(command.Lines);
        var reservationId = command.ReservationId?.ToString("D") ?? "";
        var result = new LanCreateBillResult(LanCreateBillOutcome.Conflict);
        await _db.RunInTransactionAsync(connection =>
        {
            var receipt = connection.Find<LanPlainBillCreateRow>(command.CommandId.ToString("D"));
            if (receipt is not null)
            {
                result = receipt.ActorId == actorId && receipt.ShiftId == shiftId &&
                    receipt.TableId == command.TableId && receipt.ReservationId == reservationId &&
                    receipt.ExpectedTableRevision == command.ExpectedTableRevision && receipt.LinesJson == linesJson
                    ? new(LanCreateBillOutcome.Replayed, receipt.BillId, receipt.OrderCode, receipt.ResultRevision)
                    : new(LanCreateBillOutcome.Invalid);
                return;
            }
            var table = connection.Find<DiningTableRow>(command.TableId);
            var reservation = command.ReservationId is { } requestedReservation
                ? connection.Find<LanTableReservationRow>(requestedReservation.ToString("D")) : null;
            var ownsReservation = command.ReservationId is { } reservationIdValue &&
                table is not null && table.ReservationId == reservationIdValue.ToString("D") &&
                table.ReservationActorId == actorId && table.ReservationShiftId == shiftId &&
                reservation is { State: 0 } && reservation.ActorId == actorId && reservation.ShiftId == shiftId &&
                reservation.CurrentTableId == table.Id;
            if (table is null || table.IsArchived ||
                (command.ReservationId is null
                    ? table.Status != (int)DiningTableStatus.Available || !string.IsNullOrWhiteSpace(table.ReservationId)
                    : table.Status != (int)DiningTableStatus.Occupied || !ownsReservation) ||
                !string.IsNullOrEmpty(table.CurrentOrderCode) ||
                table.UpdatedAt != command.ExpectedTableRevision) return;
            var area = connection.Find<DiningAreaRow>(table.AreaId);
            if (area is null || area.IsArchived) return;
            var cart = new Cart();
            // The plain-bill intent carries no price, so the Server captures its CURRENT whole VAT policy (rate + mode +
            // revision) like the draft path; a malformed policy fails closed (no bill is created).
            try { cart.SetVatPolicy(SqliteSettingsStore.ReadVatPolicy(connection).Validate()); }
            catch (Exception policyError) when (policyError is InvalidDataException or ArgumentException or InvalidOperationException) { return; }
            var orderCode = "LAN-" + Guid.NewGuid().ToString("N").ToUpperInvariant();
            cart.AssignOrderCode(orderCode);
            cart.AttachDiningTable(new(table.Id, table.Name, area.Id, area.Name));
            foreach (var line in command.Lines)
            {
                var product = connection.Find<ProductRow>(line.ProductId);
                if (product is null || product.IsArchived || !product.IsAvailable || product.Price < 0 ||
                    // Plain commands cannot supply configured options or determine whether
                    // a disabled/archived category is sellable. Fail closed rather than
                    // silently skipping required modifiers or selling a hidden product.
                    connection.Table<ProductOptionAssignmentRow>().Any(option => option.ProductId == line.ProductId) ||
                    product.CategoryId is { Length: > 0 } categoryId &&
                    connection.Find<CategoryRow>(categoryId) is not { IsActive: true, IsArchived: false })
                    return;
                cart.AddConfigured(new Product(product.Id, product.Name, product.Price, product.Category),
                    [], quantity: line.Quantity);
            }
            var billId = Guid.NewGuid().ToString("N");
            var bill = OpenBill.Capture(billId, cart, 1);
            // The table and bill become visible together; no unowned Occupied/no-code gap.
            table.Status = (int)DiningTableStatus.Occupied;
            table.CurrentOrderCode = orderCode;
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
            connection.Insert(ToRow(bill));
            WriteAudit(connection, bill, actorId, shiftId, "created");
            connection.Insert(new LanPlainBillCreateRow {
                CommandId = command.CommandId.ToString("D"), ActorId = actorId, ShiftId = shiftId,
                TableId = command.TableId, ExpectedTableRevision = command.ExpectedTableRevision,
                ReservationId = reservationId, LinesJson = linesJson, BillId = billId, OrderCode = orderCode, ResultRevision = bill.Revision
            });
            result = new(LanCreateBillOutcome.Applied, billId, orderCode, bill.Revision);
        });
        return result;
    }

    // A missing receipt means "unknown" after a lost response, not permission to
    // create a different intent. The host must reauthorize before even this lookup.
    public async Task<LanCreateBillResult?> FindCommittedPlainBillAsync(
        LanCreatePlainBillCommand command, string actorId, string shiftId)
    {
        if (command.CommandId == Guid.Empty || string.IsNullOrWhiteSpace(actorId) ||
            string.IsNullOrWhiteSpace(shiftId) || command.Lines is null) return null;
        await ReadyAsync();
        await _db.CreateTableAsync<LanPlainBillCreateRow>();
        try { await _db.ExecuteAsync("ALTER TABLE lan_plain_bill_create_commands ADD COLUMN ReservationId TEXT"); }
        catch (SQLiteException ex) when (ex.Message.Contains("duplicate column", StringComparison.OrdinalIgnoreCase)) { }
        var row = await _db.FindAsync<LanPlainBillCreateRow>(command.CommandId.ToString("D"));
        return row is not null && row.ActorId == actorId && row.ShiftId == shiftId &&
            row.TableId == command.TableId && row.ReservationId == (command.ReservationId?.ToString("D") ?? "") &&
            row.ExpectedTableRevision == command.ExpectedTableRevision &&
            row.LinesJson == System.Text.Json.JsonSerializer.Serialize(command.Lines)
            ? new(LanCreateBillOutcome.Replayed, row.BillId, row.OrderCode, row.ResultRevision) : null;
    }

    public async Task<OpenBill> SaveAsync(OpenBill bill, string actorId, string? workSessionId = null)
    {
        RequireActor(actorId);
        if (string.IsNullOrWhiteSpace(bill.Id) || string.IsNullOrWhiteSpace(bill.OrderCode) || bill.State != OpenBillState.Open)
            throw new InvalidOperationException("Chỉ lưu bill đang mở có mã hợp lệ.");
        _ = bill.RestoreCart();
        await ReadyAsync();
        var saved = bill with { Revision = checked(bill.Revision + 1) };
        await _db.RunInTransactionAsync(connection =>
        {
            GuardFinancial(connection, bill.OrderCode);
            var existing = connection.Find<OpenBillRow>(bill.Id);
            if (existing is null)
            {
                if (bill.Revision != 0) throw Conflict();
                connection.Insert(ToRow(saved));
            }
            else
            {
                if (existing.Revision != bill.Revision || existing.State != (int)OpenBillState.Open
                    || existing.OrderCode != bill.OrderCode) throw Conflict();
                var priorTable = FromRow(existing).RestoreCart().DiningTable;
                if (!TableStillOwned(connection, priorTable, existing.OrderCode)) throw Conflict();
                connection.Update(ToRow(saved));
            }
            SyncTable(connection, existing is null ? null : FromRow(existing).RestoreCart().DiningTable,
                saved.RestoreCart().DiningTable, saved.OrderCode);
            WriteAudit(connection, saved, actorId, workSessionId);
        });
        return saved;
    }

    public async Task<OpenBill> TransitionAsync(string id, int expectedRevision, OpenBillState state, string actorId, string? workSessionId = null)
    {
        RequireActor(actorId);
        await ReadyAsync();
        OpenBill? saved = null;
        await _db.RunInTransactionAsync(connection =>
        {
            var row = connection.Find<OpenBillRow>(id) ?? throw Conflict();
            var current = (OpenBillState)row.State;
            if (row.Revision != expectedRevision || !Allowed(current, state)) throw Conflict();
            saved = FromRow(row) with { State = state, Revision = checked(row.Revision + 1) };
            connection.Update(ToRow(saved));
            WriteAudit(connection, saved, actorId, workSessionId);
        });
        return saved!;
    }

    public async Task<IReadOnlyList<OpenBillAudit>> AuditAsync(string id)
    {
        await ReadyAsync();
        var rows = await _db.Table<OpenBillAuditRow>().Where(row => row.BillId == id).OrderBy(row => row.Revision).ToListAsync();
        return rows.Select(row => new OpenBillAudit(row.Id, row.BillId, row.Revision, (OpenBillState)row.State,
            row.ActorId, row.WorkSessionId, DateTimeOffset.Parse(row.OccurredAt))).ToArray();
    }

    public async Task<OpenBill> MergeAsync(BillRevision target, IReadOnlyList<BillRevision> sources, string actorId, string? workSessionId = null)
    {
        RequireActor(actorId);
        await ReadyAsync();
        OpenBill? result = null;
        await _db.RunInTransactionAsync(connection =>
        {
            var destination = Editable(connection, target);
            var originals = sources.Select(source => Editable(connection, source)).ToArray();
            result = BillOperations.Merge(destination, originals) with { Revision = destination.Revision + 1 };
            KitchenBillRouting.Merge(connection, result, originals, actorId, workSessionId);
            foreach (var original in originals)
            {
                var closed = original with { State = OpenBillState.Merged, Revision = original.Revision + 1 };
                connection.Update(ToRow(closed));
                SyncTable(connection, original.RestoreCart().DiningTable, null, original.OrderCode);
                WriteAudit(connection, closed, actorId, workSessionId);
                WriteOperation(connection, DiningTableAuditAction.Merged, original, result, actorId, workSessionId);
            }
            connection.Update(ToRow(result));
            WriteAudit(connection, result, actorId, workSessionId);
        });
        return result!;
    }

    public async Task<BillSplitResult> SplitAsync(BillRevision source, IReadOnlyDictionary<int, int> quantities, string actorId, string? workSessionId = null)
    {
        RequireActor(actorId);
        await ReadyAsync();
        BillSplitResult? result = null;
        await _db.RunInTransactionAsync(connection =>
        {
            var original = Editable(connection, source);
            var split = BillOperations.Split(original, quantities, "BILL-" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant());
            result = new(split.Source with { Revision = original.Revision + 1 }, split.Target with { Revision = 1 });
            KitchenBillRouting.Split(connection, original, result.Target, actorId, workSessionId);
            connection.Update(ToRow(result.Source));
            connection.Insert(ToRow(result.Target));
            WriteAudit(connection, result.Source, actorId, workSessionId);
            WriteAudit(connection, result.Target, actorId, workSessionId);
            WriteOperation(connection, DiningTableAuditAction.Split, original, result.Target, actorId, workSessionId);
        });
        return result!;
    }

    public async Task<OpenBill> TransferAsync(BillRevision source, string targetTableId, string actorId, string? workSessionId = null)
    {
        RequireActor(actorId);
        await ReadyAsync();
        OpenBill? result = null;
        await _db.RunInTransactionAsync(connection =>
        {
            var original = Editable(connection, source);
            var cart = original.RestoreCart();
            var previous = cart.DiningTable;
            if (previous?.TableId == targetTableId) throw new InvalidOperationException("Bàn nguồn và đích phải khác nhau.");
            var table = connection.Find<DiningTableRow>(targetTableId) ?? throw new InvalidOperationException("Không tìm thấy bàn.");
            var area = connection.Find<DiningAreaRow>(table.AreaId) ?? throw new InvalidOperationException("Không tìm thấy khu vực.");
            if (table.IsArchived || area.IsArchived || table.Status != (int)DiningTableStatus.Available)
                throw new InvalidOperationException("Bàn đích phải trống; chọn Gộp bill để chuyển sang bàn đang phục vụ.");
            cart.AttachDiningTable(new(table.Id, table.Name, area.Id, area.Name));
            result = OpenBill.Capture(original.Id, cart, original.Revision + 1);
            SyncTable(connection, previous, cart.DiningTable, original.OrderCode);
            connection.Update(ToRow(result));
            WriteAudit(connection, result, actorId, workSessionId);
            WriteOperation(connection, DiningTableAuditAction.Transferred, original, result, actorId, workSessionId);
            KitchenBillRouting.Notice(connection, original, result, actorId, workSessionId, "CHUYỂN BÀN · không làm lại món");
        });
        return result!;
    }

    public async Task<OpenBill> ReleasePaymentAsync(BillRevision bill, string actorId, string? workSessionId = null)
    {
        RequireActor(actorId);
        await ReadyAsync();
        OpenBill? result = null;
        await _db.RunInTransactionAsync(connection =>
        {
            var row = connection.Find<OpenBillRow>(bill.Id) ?? throw Conflict();
            if (row.Revision != bill.Revision || row.State != (int)OpenBillState.PaymentInProgress
                || connection.Find<OrderRow>(row.OrderCode) is not null) throw Conflict();
            var payment = connection.Table<PaymentSessionRow>().FirstOrDefault(item => item.OrderCode == row.OrderCode);
            if (payment is not null)
            {
                var session = System.Text.Json.JsonSerializer.Deserialize<PaymentSession>(payment.SessionJson) ?? throw Conflict();
                if (session.Lines.Count != 0) throw new InvalidOperationException("Phiên có payment attempt. Phải đối soát trước khi sửa bill.");
                connection.Delete(payment);
            }
            result = FromRow(row) with { State = OpenBillState.Open, Revision = checked(row.Revision + 1) };
            var table = result.RestoreCart().DiningTable;
            if (table is not null)
            {
                var tableRow = connection.Find<DiningTableRow>(table.TableId) ?? throw Conflict();
                // The bill's revision is not the table's revision. Re-check table ownership
                // within this transaction before unlocking, and roll back session deletion
                // if another writer moved/disabled/settled the table meanwhile.
                var area = connection.Find<DiningAreaRow>(tableRow.AreaId);
                if (tableRow.IsArchived || area is null || area.IsArchived ||
                    tableRow.CurrentOrderCode != row.OrderCode ||
                    tableRow.Status is not ((int)DiningTableStatus.Occupied or (int)DiningTableStatus.AwaitingPayment))
                    throw Conflict();
                tableRow.Status = (int)DiningTableStatus.Occupied;
                tableRow.UpdatedAt = SqliteDiningTableStore.NextRevision(tableRow.UpdatedAt).ToString("O");
                connection.Update(tableRow);
                SqliteLanWorkspaceStore.Append(connection, "table", tableRow.Id, tableRow.UpdatedAt, "table.status_changed");
            }
            connection.Update(ToRow(result));
            WriteAudit(connection, result, actorId, workSessionId);
        });
        return result!;
    }

    internal static bool TableStillOwned(SQLiteConnection connection, DiningTableSnapshot? table, string code)
    {
        if (table is null) return true;
        var row = connection.Find<DiningTableRow>(table.TableId);
        if (row is null || row.IsArchived || row.Status != (int)DiningTableStatus.Occupied ||
            row.CurrentOrderCode != code) return false;
        var area = connection.Find<DiningAreaRow>(row.AreaId);
        return area is not null && !area.IsArchived && area.Id == table.AreaId;
    }

    private static OpenBill Editable(SQLiteConnection connection, BillRevision expected)
    {
        var row = connection.Find<OpenBillRow>(expected.Id) ?? throw Conflict();
        if (row.Revision != expected.Revision || row.State != (int)OpenBillState.Open) throw Conflict();
        GuardFinancial(connection, row.OrderCode);
        var bill = FromRow(row);
        if (!TableStillOwned(connection, bill.RestoreCart().DiningTable, row.OrderCode)) throw Conflict();
        return bill;
    }

    internal static void GuardFinancial(SQLiteConnection connection, string code)
    {
        if (connection.Find<OrderRow>(code) is not null
            || connection.Table<PaymentSessionRow>().Any(row => row.OrderCode == code)) throw Conflict();
    }

    internal static void SyncTable(SQLiteConnection connection, DiningTableSnapshot? previous, DiningTableSnapshot? next, string code)
    {
        if (next is not null)
        {
            var table = connection.Find<DiningTableRow>(next.TableId) ?? throw new InvalidOperationException("Không tìm thấy bàn.");
            var area = connection.Find<DiningAreaRow>(table.AreaId);
            var reservation = Guid.TryParse(next.ReservationId, out var reservationId)
                ? connection.Find<LanTableReservationRow>(reservationId.ToString("D")) : null;
            var ownsReservation = reservation is { State: 0 } && reservation.CurrentTableId == table.Id &&
                table.ReservationId == reservation.ReservationId && table.ReservationActorId == reservation.ActorId &&
                table.ReservationShiftId == reservation.ShiftId && table.Status == (int)DiningTableStatus.Occupied &&
                string.IsNullOrWhiteSpace(table.CurrentOrderCode);
            var alreadyOwnsBill = table.Status == (int)DiningTableStatus.Occupied && table.CurrentOrderCode == code;
            var availableWithoutReservation = table.Status == (int)DiningTableStatus.Available &&
                string.IsNullOrWhiteSpace(table.CurrentOrderCode) && string.IsNullOrWhiteSpace(table.ReservationId);
            if (table.IsArchived || area is null || area.IsArchived ||
                !(ownsReservation || alreadyOwnsBill || availableWithoutReservation))
                throw new InvalidOperationException("Bàn đã có bill khác, thiếu quyền giữ bàn hoặc không phục vụ.");
            table.Status = (int)DiningTableStatus.Occupied;
            table.CurrentOrderCode = code;
            table.ReservationId = null;
            table.ReservationActorId = null;
            table.ReservationShiftId = null;
            table.UpdatedAt = SqliteDiningTableStore.NextRevision(table.UpdatedAt).ToString("O");
            connection.Update(table);
            if (ownsReservation)
            {
                reservation!.State = 2;
                reservation.ResultRevision = table.UpdatedAt;
                connection.Update(reservation);
            }
            SqliteLanWorkspaceStore.Append(connection, "table", table.Id, table.UpdatedAt, "table.status_changed");
        }
        if (previous is not null && previous.TableId != next?.TableId)
        {
            var table = connection.Find<DiningTableRow>(previous.TableId) ?? throw Conflict();
            // Never silently leave a bill attached to a different order's table (or
            // release a disabled/settled table) while committing the new bill location.
            if (table.IsArchived || table.CurrentOrderCode != code ||
                table.Status != (int)DiningTableStatus.Occupied)
                throw Conflict();
            table.Status = (int)DiningTableStatus.Available;
            table.CurrentOrderCode = null;
            table.UpdatedAt = SqliteDiningTableStore.NextRevision(table.UpdatedAt).ToString("O");
            connection.Update(table);
            SqliteLanWorkspaceStore.Append(connection, "table", table.Id, table.UpdatedAt, "table.status_changed");
        }
    }

    private static void WriteOperation(SQLiteConnection connection, DiningTableAuditAction action, OpenBill source, OpenBill target, string actor, string? shift)
    {
        var before = source.RestoreCart();
        var after = target.RestoreCart();
        connection.Insert(new DiningTableAuditEventRow { Id = Guid.NewGuid().ToString("N"), Action = (int)action,
            OccurredAt = DateTimeOffset.UtcNow.ToString("O"), ActorId = actor, WorkSessionId = shift,
            SourceTableId = before.DiningTable?.TableId, SourceOrderCode = source.OrderCode,
            TargetTableId = after.DiningTable?.TableId, TargetOrderCode = target.OrderCode,
            Details = System.Text.Json.JsonSerializer.Serialize(new { Source = source.CartJson, Target = target.CartJson }) });
    }

    private static bool Allowed(OpenBillState from, OpenBillState to) => (from, to) switch
    {
        (OpenBillState.Open, OpenBillState.PaymentInProgress or OpenBillState.Voided) => true,
        (OpenBillState.PaymentInProgress, OpenBillState.Open or OpenBillState.Paid) => true,
        _ => false
    };
    private static InvalidOperationException Conflict() => new("Bill đã thay đổi hoặc bị khóa thanh toán. Hãy tải lại.");
    private static void RequireActor(string actor)
    {
        if (string.IsNullOrWhiteSpace(actor)) throw new UnauthorizedAccessException("Thiếu người thực hiện.");
    }
    internal static OpenBill FromRow(OpenBillRow row) => new(row.Id, row.OrderCode, row.CartJson, row.Revision, (OpenBillState)row.State);
    internal static OpenBillRow ToRow(OpenBill bill) => new() { Id = bill.Id, OrderCode = bill.OrderCode,
        CartJson = bill.CartJson, Revision = bill.Revision, State = (int)bill.State };
    internal static void WriteAudit(SQLiteConnection connection, OpenBill bill, string actor, string? shift,
        string? eventKind = null)
    {
        connection.Insert(new OpenBillAuditRow { Id = Guid.NewGuid().ToString("N"), BillId = bill.Id,
            Revision = bill.Revision, State = (int)bill.State, ActorId = actor.Trim(), WorkSessionId = shift,
            OccurredAt = DateTimeOffset.UtcNow.ToString("O") });
        // All open-bill writers (including waiter and payment settlement) use this audit
        // boundary. A failed journal append must roll the business write and audit back.
        SqliteLanBillEventJournal.Append(connection, bill.Id, bill.Revision,
            eventKind ?? bill.State.ToString().ToLowerInvariant());
    }
}
