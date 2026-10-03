using System.Security.Cryptography;
using System.Text;
using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("lan_workspace_event_epoch")]
internal sealed class LanWorkspaceEventEpochRow
{
    [PrimaryKey] public int Id { get; set; }
    public string Epoch { get; set; } = "";
}

[Table("lan_workspace_events")]
internal sealed class LanWorkspaceEventRow
{
    [PrimaryKey, AutoIncrement] public long Sequence { get; set; }
    [Indexed] public string Domain { get; set; } = "";
    [Indexed] public string EntityId { get; set; } = "";
    public string Revision { get; set; } = "";
    [Indexed] public string Kind { get; set; } = "";
    [Indexed] public string OccurredAt { get; set; } = "";
}

/// <summary>
/// Authoritative LAN v2 workspace projection. Snapshot reads use one SQLite transaction and
/// the journal rows are refetch hints only; clients must refetch entities or take a full snapshot.
/// </summary>
public sealed class SqliteLanWorkspaceStore(string databasePath) : ILanWorkspaceSnapshotStore, ILanWorkspaceEventJournal
{
    private readonly SQLiteAsyncConnection _db = new(databasePath,
        SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);

    internal static async Task PrepareAsync(SQLiteAsyncConnection db)
    {
        await db.CreateTableAsync<LanWorkspaceEventEpochRow>();
        await db.CreateTableAsync<LanWorkspaceEventRow>();
        await db.CreateTableAsync<ProductRow>();
        await db.CreateTableAsync<OptionGroupRow>();
        await db.CreateTableAsync<OptionValueRow>();
        await db.CreateTableAsync<ProductOptionAssignmentRow>();
        await db.CreateTableAsync<CategoryRow>();
        await db.CreateTableAsync<DiningAreaRow>();
        await db.CreateTableAsync<DiningTableRow>();
        await db.CreateTableAsync<OpenBillRow>();
        await db.CreateTableAsync<PaymentSessionRow>();
    }

    internal static void Append(SQLiteConnection db, string domain, string entityId, string revision, string kind)
    {
        if (string.IsNullOrWhiteSpace(domain) || string.IsNullOrWhiteSpace(entityId) || string.IsNullOrWhiteSpace(kind))
            throw new InvalidOperationException("Workspace journal event is incomplete.");
        if (db.Find<LanWorkspaceEventEpochRow>(1) is null)
            db.Insert(new LanWorkspaceEventEpochRow { Id = 1, Epoch = Guid.NewGuid().ToString("N") });
        db.Insert(new LanWorkspaceEventRow
        {
            Domain = domain.Trim(),
            EntityId = entityId.Trim(),
            Revision = revision?.Trim() ?? "",
            Kind = kind.Trim(),
            OccurredAt = DateTimeOffset.UtcNow.ToString("O")
        });
    }

    public async Task<LanWorkspaceSnapshot> CaptureAsync(LanActor actor, LanWorkspaceCapabilities capabilities,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(capabilities);
        cancellationToken.ThrowIfCancellationRequested();
        await PrepareAsync(_db).ConfigureAwait(false);

        LanWorkspaceSnapshot? snapshot = null;
        await _db.RunInTransactionAsync(connection =>
        {
            var epoch = connection.Find<LanWorkspaceEventEpochRow>(1)?.Epoch;
            var high = connection.ExecuteScalar<long>("SELECT COALESCE(MAX(Sequence), 0) FROM lan_workspace_events");
            var captured = DateTimeOffset.UtcNow;

            var categories = connection.Table<CategoryRow>().Where(row => row.IsActive && !row.IsArchived)
                .ToList().ToDictionary(row => row.Id, StringComparer.Ordinal);
            var menuItems = connection.Table<ProductRow>()
                .Where(row => row.IsAvailable && !row.IsArchived)
                .ToList()
                .Where(row => string.IsNullOrWhiteSpace(row.CategoryId) ||
                    categories.ContainsKey(row.CategoryId!))
                .OrderBy(row => row.Category, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(row => new LanMenuItem(row.Id, row.Name, row.Price,
                    row.CategoryId is { Length: > 0 } id && categories.TryGetValue(id, out var category)
                        ? category.Name : row.Category,
                    row.CategoryId))
                .ToArray();
            // Include assigned inactive groups/values so the editor can detect unavailable selections,
            // never silently discard a required group. All rows share the workspace transaction.
            var productIds = menuItems.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
            var assignments = connection.Table<ProductOptionAssignmentRow>().ToList()
                .Where(row => productIds.Contains(row.ProductId))
                .OrderBy(row => row.ProductId, StringComparer.Ordinal).ThenBy(row => row.SortOrder)
                .ThenBy(row => row.OptionGroupId, StringComparer.Ordinal)
                .Select(row => new ProductOptionAssignment(row.ProductId, row.OptionGroupId, row.SortOrder, row.IsRequired))
                .ToArray();
            var assignedIds = assignments.Select(row => row.OptionGroupId).ToHashSet(StringComparer.Ordinal);
            var values = connection.Table<OptionValueRow>().ToList();
            var groups = connection.Table<OptionGroupRow>().ToList().Where(row => assignedIds.Contains(row.Id))
                .OrderBy(row => row.SortOrder).ThenBy(row => row.Id, StringComparer.Ordinal)
                .Select(row => new MenuOptionGroup(row.Id, row.Label,
                    Enum.TryParse<OptionSelectionMode>(row.Mode, out var mode) ? mode : (OptionSelectionMode)(-1),
                    row.MinSelections, row.MaxSelections, row.SortOrder, row.IsAvailable, row.IsArchived,
                    values.Where(value => value.GroupId == row.Id).OrderBy(value => value.SortOrder)
                        .ThenBy(value => value.Id, StringComparer.Ordinal)
                        .Select(value => new MenuOptionValue(value.Id, value.Label, value.PriceAdjustment,
                            value.SortOrder, value.IsAvailable, value.IsArchived, value.IsDefault)).ToArray()))
                .ToArray();
            var menuRevision = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
                System.Text.Json.JsonSerializer.Serialize(new { Items = menuItems, Groups = groups, Assignments = assignments }))));

            var areas = connection.Table<DiningAreaRow>().Where(row => !row.IsArchived)
                .OrderBy(row => row.SortOrder).ThenBy(row => row.Name).ToList();
            var areaIds = areas.Select(row => row.Id).ToHashSet(StringComparer.Ordinal);
            var tables = connection.Table<DiningTableRow>().Where(row => !row.IsArchived)
                .ToList().Where(row => areaIds.Contains(row.AreaId))
                .OrderBy(row => row.SortOrder).ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(row => new LanTableSummary(row.Id, row.AreaId, row.Name, (DiningTableStatus)row.Status,
                    row.Seats, row.UpdatedAt ?? ""))
                .ToArray();

            var activeRows = connection.Table<OpenBillRow>()
                .Where(row => row.State == (int)OpenBillState.Open || row.State == (int)OpenBillState.PaymentInProgress)
                .OrderBy(row => row.OrderCode).ToList();
            var bills = activeRows.Select(row => ToBillDetail(row)).ToArray();

            var tombstoneRows = connection.Table<OpenBillRow>()
                .Where(row => row.State != (int)OpenBillState.Open && row.State != (int)OpenBillState.PaymentInProgress)
                .OrderByDescending(row => row.Revision).Take(64).ToList();
            var paymentSessions = connection.Table<PaymentSessionRow>().ToList()
                .GroupBy(row => row.OrderCode).ToDictionary(group => group.Key, group => group.First().Id,
                    StringComparer.Ordinal);
            var tombstones = tombstoneRows.Select(row =>
            {
                var cart = SqliteOpenBillStore.FromRow(row).RestoreCart();
                var tableId = cart.DiningTable?.TableId;
                var tableRevision = tableId is null ? null : connection.Find<DiningTableRow>(tableId)?.UpdatedAt;
                paymentSessions.TryGetValue(row.OrderCode, out var sessionId);
                return new LanWorkspaceTombstone(row.Id, row.OrderCode, row.Revision, (OpenBillState)row.State,
                    tableId, tableRevision, sessionId);
            }).ToArray();

            snapshot = new LanWorkspaceSnapshot(LanProtocol.Version, 1, epoch, high, captured, capabilities,
                new LanMenuSnapshot(menuItems, menuRevision, groups, assignments),
                new LanTablesSnapshot(areas.Select(row => new LanAreaSummary(row.Id, row.Name, row.SortOrder)).ToArray(), tables),
                bills, tombstones);
        }).ConfigureAwait(false);
        return snapshot!;
    }

    public async Task<LanWorkspaceEventPage> ReadAsync(string? epoch, long afterSequence, int limit = 64,
        CancellationToken cancellationToken = default)
    {
        if (afterSequence < 0 || limit is < 1 or > 64 || epoch is { Length: > 64 })
            throw new ArgumentOutOfRangeException(nameof(afterSequence), "Invalid workspace cursor or page size.");
        cancellationToken.ThrowIfCancellationRequested();
        await PrepareAsync(_db).ConfigureAwait(false);
        LanWorkspaceEventPage result = new(null, 0, false, []);
        await _db.RunInTransactionAsync(connection =>
        {
            var identity = connection.Find<LanWorkspaceEventEpochRow>(1);
            if (identity is null)
            {
                result = new(null, 0, epoch is not null || afterSequence != 0, []);
                return;
            }
            var high = connection.ExecuteScalar<long>("SELECT COALESCE(MAX(Sequence), 0) FROM lan_workspace_events");
            if ((epoch is not null && !string.Equals(epoch, identity.Epoch, StringComparison.Ordinal)) ||
                (epoch is null && afterSequence != 0) || afterSequence > high)
            {
                result = new(identity.Epoch, high, true, []);
                return;
            }
            var rows = connection.Table<LanWorkspaceEventRow>().Where(row => row.Sequence > afterSequence)
                .OrderBy(row => row.Sequence).Take(limit).ToList();
            result = new(identity.Epoch, high, false, rows.Select(row => new LanWorkspaceEvent(row.Sequence,
                row.Domain, row.EntityId, row.Revision, row.Kind,
                DateTimeOffset.TryParse(row.OccurredAt, out var occurred) ? occurred : DateTimeOffset.MinValue)).ToArray());
        }).ConfigureAwait(false);
        return result;
    }

    private static LanWorkspaceBillDetail ToBillDetail(OpenBillRow row)
    {
        var bill = SqliteOpenBillStore.FromRow(row);
        var cart = bill.RestoreCart();
        var summary = new LanWorkspaceBillSummary(row.Id, row.OrderCode, row.Revision, (OpenBillState)row.State,
            cart.DiningTable?.TableId, cart.DiningTable?.TableName);
        var lines = LanBillLine.FromCart(cart);
        return new LanWorkspaceBillDetail(summary, lines, cart.Subtotal, cart.Tax, cart.Total);
    }
}
