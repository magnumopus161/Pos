using Pos.Core;
using SQLite;

namespace Pos.Data;

public sealed class SqliteCashDrawerEventStore
{
    private readonly SQLiteAsyncConnection _db;

    public SqliteCashDrawerEventStore(string databasePath) => _db = CreateConnection(databasePath);

    public async Task AppendAsync(CashDrawerEvent drawerEvent, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _db.CreateTableAsync<CashDrawerEventRow>();
        await _db.InsertAsync(ToRow(drawerEvent));
    }

    public async Task<IReadOnlyList<CashDrawerEvent>> ForWorkSessionAsync(string workSessionId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _db.CreateTableAsync<CashDrawerEventRow>();
        var rows = await _db.Table<CashDrawerEventRow>()
            .Where(row => row.WorkSessionId == workSessionId)
            .OrderByDescending(row => row.OccurredAt)
            .ToListAsync();
        return rows.Select(FromRow).ToArray();
    }

    private static SQLiteAsyncConnection CreateConnection(string databasePath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
        return new SQLiteAsyncConnection(databasePath,
            SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.FullMutex);
    }

    private static CashDrawerEventRow ToRow(CashDrawerEvent item) => new()
    {
        Id = item.Id,
        Reason = (int)item.Reason,
        OrderCode = item.OrderCode,
        ActorId = item.ActorId,
        WorkSessionId = item.WorkSessionId,
        OccurredAt = item.OccurredAt.ToString("O"),
        Success = item.Success,
        ResultCode = item.ResultCode,
        ResultMessage = item.ResultMessage
    };

    private static CashDrawerEvent FromRow(CashDrawerEventRow row) => new(row.Id, (CashDrawerReason)row.Reason,
        row.OrderCode, row.ActorId, row.WorkSessionId, DateTimeOffset.Parse(row.OccurredAt), row.Success,
        row.ResultCode, row.ResultMessage);

    private sealed class CashDrawerEventRow
    {
        [PrimaryKey] public string Id { get; set; } = "";
        [Indexed] public string WorkSessionId { get; set; } = "";
        [Indexed] public string OrderCode { get; set; } = "";
        public int Reason { get; set; }
        public string ActorId { get; set; } = "";
        [Indexed] public string OccurredAt { get; set; } = "";
        public bool Success { get; set; }
        public string ResultCode { get; set; } = "";
        public string ResultMessage { get; set; } = "";
    }
}

public sealed class AuthorizedCashDrawerEventStore(SqliteCashDrawerEventStore inner, AuthSession auth) : ICashDrawerEventStore
{
    public Task AppendAsync(CashDrawerEvent drawerEvent, CancellationToken cancellationToken = default)
    {
        if (auth.User?.Id != drawerEvent.ActorId || auth.WorkSession?.Id != drawerEvent.WorkSessionId)
            throw new UnauthorizedAccessException("Không được ghi sự kiện két cho người dùng hoặc ca khác.");
        return inner.AppendAsync(drawerEvent, cancellationToken);
    }

    public Task<IReadOnlyList<CashDrawerEvent>> ForWorkSessionAsync(string workSessionId, CancellationToken cancellationToken = default)
    {
        if (auth.WorkSession?.Id != workSessionId || !(auth.HasPermission(PosPermission.SettingsManage) || auth.HasPermission(PosPermission.CashDrawerOpen)))
            throw new UnauthorizedAccessException("Không được xem lịch sử két tiền của ca này.");
        return inner.ForWorkSessionAsync(workSessionId, cancellationToken);
    }
}
