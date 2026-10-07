using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("reservations")]
internal sealed class ReservationRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public int Kind { get; set; }
    [Indexed] public string StartsAt { get; set; } = "";
    [Indexed] public string StartsDate { get; set; } = "";
    public string EndsAt { get; set; } = "";
    public int PartySize { get; set; }
    [Indexed] public string CustomerName { get; set; } = "";
    [Indexed] public string NormalizedPhone { get; set; } = "";
    public int Source { get; set; }
    [Indexed] public int Status { get; set; }
    public string Note { get; set; } = "";
    [Indexed] public string? AreaId { get; set; }
    public string? AreaName { get; set; }
    [Indexed] public string? TableId { get; set; }
    public string? TableName { get; set; }
    [Indexed] public string? CustomerId { get; set; }
    [Indexed] public string? OpenBillId { get; set; }
    [Indexed] public string? OrderCode { get; set; }
    public string CreatedAt { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
}

[Table("reservation_audit_events")]
internal sealed class ReservationAuditRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string ReservationId { get; set; } = "";
    [Indexed] public int Action { get; set; }
    [Indexed] public string OccurredAt { get; set; } = "";
    [Indexed] public string ActorId { get; set; } = "";
    public string Details { get; set; } = "";
    public string? Reason { get; set; }
}

[Table("reservation_deposit_ledger")]
internal sealed class ReservationDepositRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string ReservationId { get; set; } = "";
    [Indexed] public int Type { get; set; }
    public decimal Amount { get; set; }
    public int Method { get; set; }
    [Indexed] public string OccurredAt { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string ActorName { get; set; } = "";
    [Indexed] public string WorkSessionId { get; set; } = "";
    [Indexed(Unique = true)] public string IdempotencyKey { get; set; } = "";
    public string Reference { get; set; } = "";
    public string Reason { get; set; } = "";
    [Indexed] public string? OrderCode { get; set; }
}

public sealed class SqliteReservationStore(string databasePath) : IReservationStore
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private bool _ready;

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await EnsureSchemaAsync(_db);
        _ready = true;
    }

    internal static async Task EnsureSchemaAsync(SQLiteAsyncConnection db)
    {
        await db.CreateTableAsync<ReservationRow>();
        await db.CreateTableAsync<ReservationAuditRow>();
        await db.CreateTableAsync<ReservationDepositRow>();
        await SqliteCashLedgerStore.EnsureSchemaAsync(db);
    }

    public async Task<IReadOnlyList<ReservationListItem>> TimelineAsync(DateOnly date, string search = "", CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var dateKey = date.ToString("yyyy-MM-dd");
        var rows = await _db.Table<ReservationRow>().Where(x => x.StartsDate == dateKey).OrderBy(x => x.StartsAt).ToListAsync();
        var deposits = await _db.Table<ReservationDepositRow>().ToListAsync();
        var term = search.Trim();
        var phoneTerm = new string(term.Where(char.IsDigit).ToArray());
        return rows.Where(x => term.Length == 0
                || x.CustomerName.Contains(term, StringComparison.CurrentCultureIgnoreCase)
                || phoneTerm.Length >= 3 && x.NormalizedPhone.Contains(phoneTerm, StringComparison.Ordinal)
                || (x.TableName?.Contains(term, StringComparison.CurrentCultureIgnoreCase) ?? false))
            .Select(row => ToListItem(row, deposits.Where(x => x.ReservationId == row.Id).Sum(Delta)))
            .ToArray();
    }

    public async Task<Reservation?> FindAsync(string id, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<ReservationRow>(id);
        return row is null ? null : FromRow(row);
    }

    public async Task<Reservation> SaveAsync(Reservation reservation, string actorId, bool allowConflictOverride, string overrideReason, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var value = Reservation.Normalize(reservation);
        await _db.RunInTransactionAsync(connection =>
        {
            var conflicts = ActiveConflicts(connection, value);
            if (conflicts.Count > 0 && !allowConflictOverride)
                throw new InvalidOperationException($"Bàn đã có booking chồng giờ: {string.Join(", ", conflicts.Select(x => x.CustomerName))}.");
            if (conflicts.Count > 0 && string.IsNullOrWhiteSpace(overrideReason))
                throw new InvalidOperationException("Lý do ghi đè xung đột là bắt buộc.");
            var previous = connection.Find<ReservationRow>(value.Id);
            var exists = previous is not null;
            if (previous is not null)
                value = value with
                {
                    Kind = (ReservationKind)previous.Kind,
                    Status = (ReservationStatus)previous.Status,
                    OpenBillId = previous.OpenBillId,
                    OrderCode = previous.OrderCode,
                    CreatedAt = DateTimeOffset.Parse(previous.CreatedAt)
                };
            connection.InsertOrReplace(ToRow(value));
            connection.Insert(ToRow(new ReservationAuditEvent(Guid.NewGuid().ToString("N"), value.Id,
                exists ? ReservationAuditAction.Updated : ReservationAuditAction.Created, DateTimeOffset.Now, actorId,
                $"{value.Kind}; {value.Status}; {value.StartsAt:O}-{value.EndsAt:O}; bàn {value.TableName ?? "chưa gán"}")));
            if (conflicts.Count > 0)
                connection.Insert(ToRow(new ReservationAuditEvent(Guid.NewGuid().ToString("N"), value.Id,
                    ReservationAuditAction.ConflictOverridden, DateTimeOffset.Now, actorId,
                    $"Ghi đè {conflicts.Count} booking: {string.Join(",", conflicts.Select(x => x.Id))}", overrideReason.Trim())));
        });
        return value;
    }

    public async Task<Reservation> TransitionAsync(ReservationTransitionCommand command, string actorId, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        Reservation? updated = null;
        await _db.RunInTransactionAsync(connection =>
        {
            var row = connection.Find<ReservationRow>(command.ReservationId) ?? throw new InvalidOperationException("Không tìm thấy booking.");
            var current = FromRow(row);
            if (!ReservationTransitions.CanTransition(current.Status, command.Status))
                throw new InvalidOperationException($"Không thể chuyển booking từ {current.Status} sang {command.Status}.");
            var tableId = Clean(command.TableId) ?? current.TableId;
            var tableName = Clean(command.TableName) ?? current.TableName;
            var areaId = Clean(command.AreaId) ?? current.AreaId;
            var areaName = Clean(command.AreaName) ?? current.AreaName;
            if (command.Status == ReservationStatus.Seated)
            {
                if (tableId is null) throw new InvalidOperationException("Phải chọn bàn trước khi xếp khách.");
                var table = connection.Find<DiningTableRow>(tableId) ?? throw new InvalidOperationException("Không tìm thấy bàn.");
                if (table.IsArchived || (DiningTableStatus)table.Status is not DiningTableStatus.Available)
                    throw new InvalidOperationException("Bàn không còn trống.");
                table.Status = (int)DiningTableStatus.Occupied;
                table.CurrentOrderCode = Clean(command.OrderCode);
                table.UpdatedAt = DateTimeOffset.Now.ToString("O");
                connection.Update(table);
            }
            updated = current with
            {
                Status = command.Status, TableId = tableId, TableName = tableName, AreaId = areaId, AreaName = areaName,
                OpenBillId = Clean(command.OpenBillId) ?? current.OpenBillId,
                OrderCode = Clean(command.OrderCode) ?? current.OrderCode, UpdatedAt = DateTimeOffset.Now
            };
            connection.Update(ToRow(updated));
            connection.Insert(ToRow(new ReservationAuditEvent(Guid.NewGuid().ToString("N"), current.Id,
                command.Status == ReservationStatus.Seated ? ReservationAuditAction.Seated : ReservationAuditAction.StatusChanged,
                DateTimeOffset.Now, actorId, $"{current.Status} -> {command.Status}", Clean(command.Reason))));
        });
        return updated!;
    }

    public async Task<IReadOnlyList<ReservationAuditEvent>> AuditAsync(string reservationId, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var rows = await _db.Table<ReservationAuditRow>().Where(x => x.ReservationId == reservationId).OrderByDescending(x => x.OccurredAt).ToListAsync();
        return rows.Select(FromRow).ToArray();
    }

    public async Task<IReadOnlyList<DepositLedgerEntry>> DepositsAsync(string reservationId, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var rows = await _db.Table<ReservationDepositRow>().Where(x => x.ReservationId == reservationId).OrderBy(x => x.OccurredAt).ToListAsync();
        return rows.Select(FromRow).ToArray();
    }

    public async Task<decimal> DepositBalanceAsync(string reservationId, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var rows = await _db.Table<ReservationDepositRow>().Where(x => x.ReservationId == reservationId).ToListAsync();
        return rows.Sum(Delta);
    }

    /// <summary>
    /// The same balance for callers that already hold a transaction (a bill save must freeze the booking and its
    /// balance in one commit, so it cannot await another store's connection).
    /// </summary>
    internal static decimal DepositBalance(SQLiteConnection connection, string reservationId) =>
        connection.Table<ReservationDepositRow>().Where(x => x.ReservationId == reservationId).ToList().Sum(Delta);

    public async Task<DepositLedgerEntry> RecordDepositAsync(DepositEntryType type, DepositCommand command, string actorId,
        string actorName, string workSessionId, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        DepositLedgerEntry? result = null;
        await _db.RunInTransactionAsync(connection =>
        {
            var key = command.IdempotencyKey.Trim();
            var existing = connection.Table<ReservationDepositRow>().FirstOrDefault(x => x.IdempotencyKey == key);
            if (existing is not null)
            {
                if (existing.ReservationId != command.ReservationId || existing.Type != (int)type
                    || existing.Amount != command.Amount || existing.Method != (int)command.Method
                    || existing.Reference != command.Reference.Trim() || existing.Reason != command.Reason.Trim())
                    throw new InvalidOperationException("Mã chống tạo trùng đã được dùng cho một nghiệp vụ tiền cọc khác.");
                result = FromRow(existing);
                return;
            }
            if (connection.Find<ReservationRow>(command.ReservationId) is null) throw new InvalidOperationException("Không tìm thấy booking.");
            var entries = connection.Table<ReservationDepositRow>().Where(x => x.ReservationId == command.ReservationId).ToList();
            var balance = entries.Sum(Delta);
            if (type != DepositEntryType.Received && command.Amount > balance)
                throw new InvalidOperationException("Số tiền xử lý vượt quá tiền cọc khả dụng.");
            var now = DateTimeOffset.Now;
            result = new DepositLedgerEntry(Guid.NewGuid().ToString("N"), command.ReservationId, type, command.Amount,
                command.Method, now, actorId, actorName, workSessionId, command.IdempotencyKey.Trim(),
                command.Reference.Trim(), command.Reason.Trim());
            connection.Insert(ToRow(result));
            var action = type switch
            {
                DepositEntryType.Received => ReservationAuditAction.DepositReceived,
                DepositEntryType.Refunded => ReservationAuditAction.DepositRefunded,
                DepositEntryType.Forfeited => ReservationAuditAction.DepositForfeited,
                _ => ReservationAuditAction.DepositApplied
            };
            connection.Insert(ToRow(new ReservationAuditEvent(Guid.NewGuid().ToString("N"), command.ReservationId,
                action, now, actorId, $"{command.Amount:0} VND; {command.Method}; {command.Reference}", command.Reason.Trim())));
            if (command.Method == DepositTenderMethod.Cash && type is DepositEntryType.Received or DepositEntryType.Refunded)
            {
                var cashType = type == DepositEntryType.Received ? CashMovementType.CustomerDeposit : CashMovementType.CustomerDepositRefund;
                connection.Insert(SqliteCashLedgerStore.ToRow(new CashMovement(Guid.NewGuid().ToString("N"), cashType,
                    command.Amount, "Tiền cọc booking", command.Reason.Trim(), actorId, actorName, workSessionId, now,
                    IdempotencyKey: $"cash:{command.IdempotencyKey.Trim()}")));
            }
        });
        return result!;
    }

    internal static void ApplyDeposits(SQLiteConnection connection, Order order, PaymentSession session, DateTimeOffset now)
    {
        var applications = session.Lines.Where(x => x.Status == PaymentLineStatus.Succeeded && x.Method == PaymentMethod.DepositCredit).ToArray();
        if (applications.Length == 0) return;
        if (applications.Length != 1 || order.ReservationSnapshot is null)
            throw new InvalidOperationException("Đơn hàng và tiền cọc booking không khớp.");
        foreach (var line in applications)
        {
            var reservationId = line.Reference.Trim();
            if (!string.Equals(order.ReservationSnapshot.Id, reservationId, StringComparison.Ordinal))
                throw new InvalidOperationException("Tiền cọc không thuộc booking của đơn hàng.");
            if (reservationId.Length == 0) throw new InvalidOperationException("Khoản tiền cọc thiếu mã booking.");
            var key = $"deposit-apply:{order.Code}:{reservationId}";
            var existing = connection.Table<ReservationDepositRow>().FirstOrDefault(x => x.IdempotencyKey == key);
            if (existing is not null)
            {
                if (existing.Amount != line.Amount) throw new InvalidOperationException("Khoản tiền cọc đã áp dụng với số tiền khác.");
                continue;
            }
            var reservation = connection.Find<ReservationRow>(reservationId) ?? throw new InvalidOperationException("Không tìm thấy booking của tiền cọc.");
            var balance = connection.Table<ReservationDepositRow>().Where(x => x.ReservationId == reservationId).ToList().Sum(Delta);
            if (line.Amount <= 0 || line.Amount > balance) throw new InvalidOperationException("Tiền cọc khả dụng không đủ.");
            var entry = new DepositLedgerEntry(Guid.NewGuid().ToString("N"), reservationId, DepositEntryType.Applied,
                line.Amount, DepositTenderMethod.DepositBalance, now, session.CashierId, session.CashierName, session.WorkSessionId,
                key, order.Code, "Áp dụng vào đơn hàng", order.Code);
            connection.Insert(ToRow(entry));
            reservation.OrderCode = order.Code;
            reservation.UpdatedAt = now.ToString("O");
            connection.Update(reservation);
            connection.Insert(ToRow(new ReservationAuditEvent(Guid.NewGuid().ToString("N"), reservationId,
                ReservationAuditAction.DepositApplied, now, session.CashierId, $"{line.Amount:0} VND -> {order.Code}")));
        }
    }

    private static List<ReservationRow> ActiveConflicts(SQLiteConnection connection, Reservation value)
    {
        if (value.TableId is null || value.Status is ReservationStatus.Completed or ReservationStatus.Cancelled or ReservationStatus.NoShow) return [];
        var candidates = connection.Table<ReservationRow>().Where(x => x.TableId == value.TableId && x.Id != value.Id).ToList();
        return candidates.Where(x => (ReservationStatus)x.Status is not (ReservationStatus.Completed or ReservationStatus.Cancelled or ReservationStatus.NoShow)
                && value.StartsAt < DateTimeOffset.Parse(x.EndsAt) && DateTimeOffset.Parse(x.StartsAt) < value.EndsAt)
            .ToList();
    }

    private static decimal Delta(ReservationDepositRow row) => row.Type == (int)DepositEntryType.Received ? row.Amount : -row.Amount;
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static ReservationListItem ToListItem(ReservationRow row, decimal balance) => new(row.Id, (ReservationKind)row.Kind,
        DateTimeOffset.Parse(row.StartsAt), DateTimeOffset.Parse(row.EndsAt), row.PartySize, row.CustomerName,
        CustomerPrivacy.MaskPhone(row.NormalizedPhone), (ReservationSource)row.Source, (ReservationStatus)row.Status,
        row.Note, row.AreaName, row.TableName, balance, row.OpenBillId, row.OrderCode);
    private static Reservation FromRow(ReservationRow row) => new(row.Id, (ReservationKind)row.Kind, DateTimeOffset.Parse(row.StartsAt),
        DateTimeOffset.Parse(row.EndsAt), row.PartySize, row.CustomerName, row.NormalizedPhone, (ReservationSource)row.Source,
        (ReservationStatus)row.Status, row.Note, row.AreaId, row.AreaName, row.TableId, row.TableName, row.CustomerId,
        row.OpenBillId, row.OrderCode, DateTimeOffset.Parse(row.CreatedAt), DateTimeOffset.Parse(row.UpdatedAt));
    private static ReservationAuditEvent FromRow(ReservationAuditRow row) => new(row.Id, row.ReservationId,
        (ReservationAuditAction)row.Action, DateTimeOffset.Parse(row.OccurredAt), row.ActorId, row.Details, row.Reason);
    private static DepositLedgerEntry FromRow(ReservationDepositRow row) => new(row.Id, row.ReservationId,
        (DepositEntryType)row.Type, row.Amount, row.Method == 3 ? DepositTenderMethod.BankTransfer : (DepositTenderMethod)row.Method, DateTimeOffset.Parse(row.OccurredAt),
        row.ActorId, row.ActorName, row.WorkSessionId, row.IdempotencyKey, row.Reference, row.Reason, row.OrderCode);
    private static ReservationRow ToRow(Reservation x) => new()
    {
        Id = x.Id, Kind = (int)x.Kind, StartsAt = x.StartsAt.ToString("O"), StartsDate = DateOnly.FromDateTime(x.StartsAt.LocalDateTime).ToString("yyyy-MM-dd"),
        EndsAt = x.EndsAt.ToString("O"), PartySize = x.PartySize, CustomerName = x.CustomerName, NormalizedPhone = x.Phone,
        Source = (int)x.Source, Status = (int)x.Status, Note = x.Note, AreaId = x.AreaId, AreaName = x.AreaName,
        TableId = x.TableId, TableName = x.TableName, CustomerId = x.CustomerId, OpenBillId = x.OpenBillId,
        OrderCode = x.OrderCode, CreatedAt = (x.CreatedAt ?? DateTimeOffset.Now).ToString("O"), UpdatedAt = (x.UpdatedAt ?? DateTimeOffset.Now).ToString("O")
    };
    private static ReservationAuditRow ToRow(ReservationAuditEvent x) => new()
    { Id = x.Id, ReservationId = x.ReservationId, Action = (int)x.Action, OccurredAt = x.OccurredAt.ToString("O"), ActorId = x.ActorId, Details = x.Details, Reason = x.Reason };
    private static ReservationDepositRow ToRow(DepositLedgerEntry x) => new()
    { Id = x.Id, ReservationId = x.ReservationId, Type = (int)x.Type, Amount = x.Amount, Method = (int)x.Method,
        OccurredAt = x.OccurredAt.ToString("O"), ActorId = x.ActorId, ActorName = x.ActorName, WorkSessionId = x.WorkSessionId,
        IdempotencyKey = x.IdempotencyKey, Reference = x.Reference, Reason = x.Reason, OrderCode = x.OrderCode };
}
