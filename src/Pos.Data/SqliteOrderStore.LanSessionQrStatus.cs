using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("lan_session_qr_status_commands")]
internal sealed class LanSessionQrStatusRow
{
    [PrimaryKey] public string CommandId { get; set; } = "";
    public string CommandJson { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string ShiftId { get; set; } = "";
    public string SessionJson { get; set; } = "";
    public string Payload { get; set; } = "";
}

/// <summary>Live observation only. Neither cash funding nor order/audit writes belong in this boundary.</summary>
public sealed partial class SqliteOrderStore : ILanSessionQrStatusStore
{
    public async Task<LanSessionQrResult> RefreshSessionQrAsync(LanSessionQrStatusCommand command, string actorId,
        string shiftId, IPaymentProvider provider, CancellationToken cancellationToken = default)
    {
        if (LanCreateSessionQrValidation.Normalize(command) is null ||
            !LanCreateSessionQrValidation.IsIdentity(actorId, shiftId)) return new(LanQrRecoveryOutcome.Conflict);
        cancellationToken.ThrowIfCancellationRequested();
        await ReadyAsync();
        await _db.CreateTableAsync<LanSessionQrStatusRow>();
        await _db.CreateTableAsync<LanSessionQrRow>();
        var json = JsonSerializer.Serialize(command);
        var key = command.CommandId.ToString("D");
        PaymentSession? session = null;
        PaymentAttempt? attempt = null;
        string payload = "";
        LanSessionQrResult? replay = null;
        var accepted = false;
        await _db.RunInTransactionAsync(connection =>
        {
            var receipt = connection.Find<LanSessionQrStatusRow>(key);
            if (receipt is not null)
            {
                if (receipt.ActorId != actorId || receipt.ShiftId != shiftId || receipt.CommandJson != json) return;
                replay = StatusReceipt(receipt);
                if (replay is not null) { accepted = true; return; }
            }
            session = BoundStatusSession(connection, command, actorId, shiftId, provider.Key);
            if (session is null) return;
            var method = command.Kind == LanSessionProviderKind.Edc ? PaymentMethod.Card : PaymentMethod.QrTransfer;
            var line = session.Lines.SingleOrDefault(item => item.Method == method && item.Provider == provider.Key);
            attempt = line?.Attempts.LastOrDefault();
            if (attempt is null || string.IsNullOrWhiteSpace(attempt.ProviderReference)) return;
            payload = connection.Table<LanSessionQrRow>().First(item => item.SessionId == command.SessionId &&
                item.ActorId == actorId && item.ShiftId == shiftId && item.Kind == (int)command.Kind).Payload;
            if (receipt is null) connection.Insert(new LanSessionQrStatusRow
            { CommandId = key, CommandJson = json, ActorId = actorId, ShiftId = shiftId });
            accepted = true;
        });
        if (!accepted) return new(LanQrRecoveryOutcome.Conflict);
        if (replay is not null) return replay;
        if (session is null || attempt is null) return new(LanQrRecoveryOutcome.Unknown);

        PaymentProviderResult? observation = null;
        // Already-final attempts are immutable. Returning them cannot charge or commit anything.
        if (attempt.Status is PaymentAttemptStatus.Created or PaymentAttemptStatus.Pending or PaymentAttemptStatus.Unknown)
        {
            try { observation = await provider.GetStatusAsync(attempt.ProviderReference, cancellationToken).ConfigureAwait(false); }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            { return new(LanQrRecoveryOutcome.Unknown); }
            catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException
                or UnauthorizedAccessException or InvalidOperationException)
            { return new(LanQrRecoveryOutcome.Unknown); }
            // Even pending observations must identify the exact provider request. Funding additionally needs verified
            // amount/transaction evidence; the domain validates currency and duplicate transaction ids.
            if (observation.ProviderReference != attempt.ProviderReference ||
                (observation.Amount.HasValue && observation.Amount != session.Lines.Single(
                    line => line.Attempts.Any(item => item.Id == attempt.Id)).Amount))
                return new(LanQrRecoveryOutcome.Conflict);
        }
        cancellationToken.ThrowIfCancellationRequested();
        var result = new LanSessionQrResult(LanQrRecoveryOutcome.Conflict);
        await _db.RunInTransactionAsync(connection =>
        {
            var receipt = connection.Find<LanSessionQrStatusRow>(key);
            if (receipt is null || receipt.ActorId != actorId || receipt.ShiftId != shiftId || receipt.CommandJson != json) return;
            var recorded = StatusReceipt(receipt);
            if (recorded is not null) { result = recorded; return; }
            var current = BoundStatusSession(connection, command, actorId, shiftId, provider.Key);
            if (current is null) return; // bill + session CAS repeated AFTER the network wait
            PaymentSession updated;
            try { updated = observation is null ? current : current.ApplyProviderResult(attempt.Id, observation, DateTimeOffset.Now); }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException) { return; }
            if (updated.Version != current.Version) SaveSession(connection, updated, committingOrder: false);
            receipt.SessionJson = JsonSerializer.Serialize(updated);
            receipt.Payload = payload;
            connection.Update(receipt);
            result = new(LanQrRecoveryOutcome.Recorded, updated, payload);
        });
        return result;
    }

    private static PaymentSession? BoundStatusSession(SQLiteConnection connection, LanSessionQrStatusCommand command,
        string actorId, string shiftId, string providerKey)
    {
        var bill = connection.Find<OpenBillRow>(command.BillId);
        if (bill is null || bill.Revision != command.ExpectedBillRevision ||
            bill.State != (int)OpenBillState.PaymentInProgress || connection.Find<OrderRow>(bill.OrderCode) is not null) return null;
        var bound = connection.Table<LanSessionQrRow>().FirstOrDefault(item => item.SessionId == command.SessionId &&
            item.ActorId == actorId && item.ShiftId == shiftId && item.Kind == (int)command.Kind && item.ProviderKey == providerKey);
        if (bound is null || bound.OrderCode != bill.OrderCode) return null;
        LanCreateSessionQrCommand? created;
        PaymentSession? session;
        try
        {
            created = JsonSerializer.Deserialize<LanCreateSessionQrCommand>(bound.CommandJson);
            var row = connection.Find<PaymentSessionRow>(command.SessionId);
            session = row is null ? null : JsonSerializer.Deserialize<PaymentSession>(row.SessionJson);
        }
        catch (JsonException) { return null; }
        var method = command.Kind == LanSessionProviderKind.Edc ? PaymentMethod.Card : PaymentMethod.QrTransfer;
        var line = session?.Lines.SingleOrDefault(item => item.Method == method && item.Provider == providerKey);
        return created?.BillId == command.BillId && created.ExpectedBillRevision == command.ExpectedBillRevision &&
            session?.Id == command.SessionId && session.OrderCode == bill.OrderCode && session.CashierId == actorId &&
            session.WorkSessionId == shiftId && session.Version == command.ExpectedSessionVersion &&
            line?.Amount == bound.Amount && line.Attempts.Count == 1 &&
            line.Attempts[0].ProviderReference == bound.ProviderReference &&
            line.Attempts[0].IdempotencyKey == bound.IdempotencyKey ? session : null;
    }

    private static LanSessionQrResult? StatusReceipt(LanSessionQrStatusRow receipt)
    {
        if (string.IsNullOrEmpty(receipt.SessionJson)) return null;
        try
        {
            var session = JsonSerializer.Deserialize<PaymentSession>(receipt.SessionJson);
            return session is null ? null : new(LanQrRecoveryOutcome.Recorded, session, receipt.Payload);
        }
        catch (JsonException) { return null; }
    }

    public Task<LanSessionQrResult?> FindSessionQrStatusAsync(LanSessionQrStatusCommand command, string actorId,
        string shiftId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (LanCreateSessionQrValidation.Normalize(command) is null ||
            !LanCreateSessionQrValidation.IsIdentity(actorId, shiftId) || !File.Exists(_databasePath))
            return Task.FromResult<LanSessionQrResult?>(null);
        using var connection = new SQLiteConnection(_databasePath, SQLiteOpenFlags.ReadOnly);
        if (connection.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='lan_session_qr_status_commands'") == 0)
            return Task.FromResult<LanSessionQrResult?>(null);
        var receipt = connection.Find<LanSessionQrStatusRow>(command.CommandId.ToString("D"));
        return Task.FromResult(receipt is not null && receipt.ActorId == actorId && receipt.ShiftId == shiftId &&
            receipt.CommandJson == JsonSerializer.Serialize(command) ? StatusReceipt(receipt) : null);
    }
}
