using Pos.Core;
using Polly;
using Polly.Retry;
using SQLite;

namespace Pos.Data;

[Table("cart_recovery_drafts")]
internal sealed class CartRecoveryDraftRow
{
    [PrimaryKey] public string WorkSessionId { get; set; } = "";
    [Indexed] public string UserId { get; set; } = "";
    public string SnapshotJson { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
    [Indexed] public string ExpiresAt { get; set; } = "";
}

public sealed class SqliteCartRecoveryStore : ICartRecoveryStore, IDisposable
{
    private readonly SQLiteAsyncConnection _db;
    private readonly SQLiteConnection _sync;
    private bool _ready;
    private bool _syncReady;
    private readonly ResiliencePipeline _syncPipeline;

    public SqliteCartRecoveryStore(string databasePath)
    {
        _db = SqliteSettingsStore.CreateConnection(databasePath);
        _sync = new SQLiteConnection(databasePath,
            SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);
        _syncPipeline = new ResiliencePipelineBuilder()
            .AddRetry(new RetryStrategyOptions
            {
                ShouldHandle = new PredicateBuilder().Handle<SQLiteException>(exception =>
                    exception.Message.Contains("busy", StringComparison.OrdinalIgnoreCase)
                    || exception.Message.Contains("locked", StringComparison.OrdinalIgnoreCase)),
                MaxRetryAttempts = 3,
                Delay = TimeSpan.FromMilliseconds(20),
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true
            }).Build();
    }

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<CartRecoveryDraftRow>();
        _ready = true;
    }

    private void SyncReady()
    {
        if (_syncReady) return;
        _sync.CreateTable<CartRecoveryDraftRow>();
        _syncReady = true;
    }

    public void SaveImmediate(CartRecoveryDraft draft)
    {
        _syncPipeline.Execute(() => { SyncReady(); _sync.InsertOrReplace(ToRow(draft)); });
    }

    public void DeleteImmediate(string workSessionId)
    {
        _syncPipeline.Execute(() => { SyncReady(); _sync.Delete<CartRecoveryDraftRow>(workSessionId); });
    }

    public async Task SaveAsync(CartRecoveryDraft draft, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await ReadyAsync();
        await _db.InsertOrReplaceAsync(ToRow(draft));
    }

    public async Task<CartRecoveryDraft?> FindAsync(string workSessionId, string userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await ReadyAsync();
        var row = await _db.FindAsync<CartRecoveryDraftRow>(workSessionId);
        return row is null || row.UserId != userId ? null : new CartRecoveryDraft(row.WorkSessionId, row.UserId,
            row.SnapshotJson, DateTimeOffset.Parse(row.UpdatedAt), DateTimeOffset.Parse(row.ExpiresAt));
    }

    public async Task DeleteAsync(string workSessionId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await ReadyAsync();
        await _db.DeleteAsync<CartRecoveryDraftRow>(workSessionId);
    }

    public async Task DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await ReadyAsync();
        await _db.ExecuteAsync("DELETE FROM cart_recovery_drafts WHERE ExpiresAt <= ?", now.ToString("O"));
    }

    private static CartRecoveryDraftRow ToRow(CartRecoveryDraft draft) => new()
    {
        WorkSessionId = draft.WorkSessionId,
        UserId = draft.UserId,
        SnapshotJson = draft.SnapshotJson,
        UpdatedAt = draft.UpdatedAt.ToString("O"),
        ExpiresAt = draft.ExpiresAt.ToString("O")
    };

    public void Dispose() => _sync.Dispose();
}
