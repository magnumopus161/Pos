using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("lan_session_qr_commands")]
internal sealed class LanSessionQrRow
{
    [PrimaryKey] public string CommandId { get; set; } = "";
    public string CommandJson { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string ShiftId { get; set; } = "";
    public string OrderCode { get; set; } = "";
    public string SessionId { get; set; } = "";
    public string ProviderKey { get; set; } = "";
    public string IdempotencyKey { get; set; } = "";
    public decimal Amount { get; set; }
    public string ProviderReference { get; set; } = "";
    public string Payload { get; set; } = "";
    public int SessionVersion { get; set; }
    public int Kind { get; set; }
}

/// <summary>
/// The Server half of the session QR: it persists the intent - with the QR amount DERIVED from its own stored
/// session - before any provider request, records what the provider answered under a session version CAS, and keeps an
/// exact receipt so a retry queries the same reference instead of issuing a second QR.
/// </summary>
public sealed partial class SqliteOrderStore : ILanSessionQrStore
{
    public async Task<LanSessionQrPreparation> PrepareSessionQrAsync(LanCreateSessionQrCommand command, string actorId,
        string actorName, string shiftId, string providerKey, CancellationToken cancellationToken = default)
    {
        var normalized = LanCreateSessionQrValidation.Normalize(command);
        if (normalized is null || !LanCreateSessionQrValidation.IsIdentity(actorId, shiftId) ||
            string.IsNullOrWhiteSpace(actorName) || actorName.Length > 256 || actorName.Any(char.IsControl) ||
            // A QR transfer must be a PayOS adapter; an integrated terminal is whatever adapter the Server configured
            // for it, so any non-empty key is accepted there (the route only ever passes the Server's own provider).
            (normalized.Kind == LanSessionProviderKind.Qr
                ? !string.Equals(providerKey, "PayOS", StringComparison.OrdinalIgnoreCase)
                : string.IsNullOrWhiteSpace(providerKey)))
            return new(LanSessionQrOutcome.Invalid);
        var json = JsonSerializer.Serialize(normalized);
        await ReadyAsync();
        await _db.CreateTableAsync<LanSessionQrRow>();
        await _db.CreateTableAsync<PaymentSessionRow>();
        var result = new LanSessionQrPreparation(LanSessionQrOutcome.Conflict);
        await _db.RunInTransactionAsync(connection =>
        {
            var key = normalized.CommandId.ToString("D");
            var previous = connection.Find<LanSessionQrRow>(key);
            if (previous is not null)
            {
                // The immutable exact receipt wins: the service answers a replay from the receipt lookup below.
                result = previous.ActorId == actorId && previous.ShiftId == shiftId && previous.CommandJson == json
                    ? new(LanSessionQrOutcome.Replayed, null, null, previous.IdempotencyKey, previous.ProviderReference)
                    : new(LanSessionQrOutcome.ChangedIntent);
                return;
            }
            var row = connection.Find<OpenBillRow>(normalized.BillId);
            if (row is null) { result = new(LanSessionQrOutcome.Missing); return; }
            if (row.Revision != normalized.ExpectedBillRevision || row.State != (int)OpenBillState.PaymentInProgress ||
                connection.Find<OrderRow>(row.OrderCode) is not null)
            { result = SessionQrConflict(); return; }
            var sessionRow = connection.Table<PaymentSessionRow>().FirstOrDefault(item => item.OrderCode == row.OrderCode);
            if (sessionRow is null || sessionRow.Id != normalized.SessionId) { result = SessionQrConflict(); return; }
            PaymentSession? stored;
            try { stored = JsonSerializer.Deserialize<PaymentSession>(sessionRow.SessionJson); }
            catch (JsonException) { stored = null; }
            // A QR is requested on the session the Server prepared, before any tender exists on it.
            if (stored is null || stored.Id != sessionRow.Id || stored.OrderCode != row.OrderCode ||
                stored.Version != normalized.ExpectedSessionVersion || stored.CashierId != actorId ||
                stored.WorkSessionId != shiftId || stored.Status != PaymentSessionStatus.AwaitingPayment ||
                stored.Lines.Count != 0)
            { result = SessionQrConflict(); return; }

            PaymentSettings payment;
            try
            {
                var raw = connection.Find<SettingRow>("payment-settings")?.TextValue;
                payment = raw is null ? new PaymentSettings()
                    : JsonSerializer.Deserialize<PaymentSettings>(raw) ?? throw new InvalidOperationException("Invalid payment settings.");
                payment.Validate();
            }
            catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException)
            { result = new(LanSessionQrOutcome.Invalid); return; }
            // The Server's own settings decide which provider kind is even usable: a QR transfer needs QrEnabled, an
            // integrated terminal needs CardEnabled with the integrated mode. An EDC request carries no cash part.
            if (normalized.Kind == LanSessionProviderKind.Qr)
            {
                if (!payment.QrEnabled) { result = new(LanSessionQrOutcome.Invalid); return; }
            }
            else if (!payment.CardEnabled || payment.CardMode != EdcMode.Integrated || normalized.CashPart > 0m)
            { result = new(LanSessionQrOutcome.Invalid); return; }
            if (normalized.CashPart > stored.Remaining) { result = new(LanSessionQrOutcome.Invalid); return; }
            // Split (cash + provider) needs the Server's own setting to allow it; a pure provider payment does not.
            if (normalized.CashPart > 0m && (!payment.IsEnabled(PaymentMethod.Combined) || !payment.SplitCashQrEnabled))
            { result = new(LanSessionQrOutcome.Invalid); return; }
            var qrAmount = stored.Remaining - normalized.CashPart;
            if (qrAmount <= 0m) { result = new(LanSessionQrOutcome.Invalid); return; }

            var idempotencyKey = normalized.Kind == LanSessionProviderKind.Qr
                ? $"{stored.Id}:qr:{stored.Version}:{normalized.CashPart}"
                : $"{stored.Id}:edc:{stored.Version}:{qrAmount}";
            var request = new PaymentProviderRequest(row.OrderCode, qrAmount, "VND", idempotencyKey);
            connection.Insert(new LanSessionQrRow
            {
                CommandId = key, CommandJson = json, ActorId = actorId, ShiftId = shiftId, OrderCode = row.OrderCode,
                SessionId = stored.Id, ProviderKey = providerKey, IdempotencyKey = idempotencyKey, Amount = qrAmount,
                SessionVersion = stored.Version, Kind = (int)normalized.Kind
            });
            result = new(LanSessionQrOutcome.Prepared, stored, request, idempotencyKey, null);
        });
        return result;
    }

    public async Task<LanQrObservationResult> ApplySessionQrProviderResultAsync(LanCreateSessionQrCommand command,
        int expectedSessionVersion, PaymentProviderResult observation, string actorId, string shiftId,
        CancellationToken cancellationToken = default)
    {
        var normalized = LanCreateSessionQrValidation.Normalize(command);
        if (normalized is null || !LanCreateSessionQrValidation.IsIdentity(actorId, shiftId) || observation is null)
            return new(LanQrObservationOutcome.Invalid);
        await ReadyAsync();
        var result = new LanQrObservationResult(LanQrObservationOutcome.Conflict);
        await _db.RunInTransactionAsync(connection =>
        {
            var receipt = connection.Find<LanSessionQrRow>(normalized.CommandId.ToString("D"));
            if (receipt is null) { result = new(LanQrObservationOutcome.Missing); return; }
            if (receipt.ActorId != actorId || receipt.ShiftId != shiftId ||
                receipt.CommandJson != JsonSerializer.Serialize(normalized))
            { result = new(LanQrObservationOutcome.Conflict); return; }
            var sessionRow = connection.Table<PaymentSessionRow>().FirstOrDefault(item => item.Id == receipt.SessionId);
            if (sessionRow is null) { result = new(LanQrObservationOutcome.Missing); return; }
            PaymentSession? stored;
            try { stored = JsonSerializer.Deserialize<PaymentSession>(sessionRow.SessionJson); }
            catch (JsonException) { stored = null; }
            // The provider answer is recorded on the very version the intent was prepared against.
            if (stored is null || stored.Id != receipt.SessionId || stored.Version != expectedSessionVersion ||
                stored.Version != receipt.SessionVersion)
            { result = new(LanQrObservationOutcome.Conflict); return; }
            PaymentSession updated;
            var method = receipt.Kind == (int)LanSessionProviderKind.Edc ? PaymentMethod.Card : PaymentMethod.QrTransfer;
            try
            {
                updated = stored.AddPendingProvider(method, receipt.Amount, receipt.ProviderKey,
                    observation.ProviderReference, receipt.IdempotencyKey, DateTimeOffset.Now, observation.ExpiresAt,
                    observation.QrPayload, observation.SafeMetadata);
            }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or ArgumentOutOfRangeException)
            { result = new(LanQrObservationOutcome.Conflict); return; }
            // An integrated terminal can answer with a terminal state straight away, and the session must reflect it now
            // rather than only when somebody asks again. A QR provider normally answers Pending, so this changes nothing.
            if (observation.Status is PaymentAttemptStatus.Succeeded or PaymentAttemptStatus.Failed
                or PaymentAttemptStatus.Cancelled or PaymentAttemptStatus.Expired)
            {
                try { updated = updated.ApplyProviderResult(updated.Lines[^1].Attempts[^1].Id, observation, DateTimeOffset.Now); }
                catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
                { result = new(LanQrObservationOutcome.Conflict); return; }
            }
            SaveSession(connection, updated, committingOrder: false);
            receipt.ProviderReference = observation.ProviderReference;
            receipt.Payload = observation.QrPayload;
            connection.Update(receipt);
            result = new(LanQrObservationOutcome.Recorded, updated);
        });
        return result;
    }

    /// <summary>Read-only exact receipt lookup: no repair, no provider call, no storage initialisation.</summary>
    public Task<LanSessionQrResult?> FindSessionQrAsync(LanCreateSessionQrCommand command, string actorId, string shiftId,
        CancellationToken cancellationToken = default)
    {
        var normalized = LanCreateSessionQrValidation.Normalize(command);
        if (normalized is null || !LanCreateSessionQrValidation.IsIdentity(actorId, shiftId) || !File.Exists(_databasePath))
            return Task.FromResult<LanSessionQrResult?>(null);
        using var connection = new SQLiteConnection(_databasePath, SQLiteOpenFlags.ReadOnly);
        if (connection.ExecuteScalar<int>(
            "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='lan_session_qr_commands'") == 0)
            return Task.FromResult<LanSessionQrResult?>(null);
        var receipt = connection.Find<LanSessionQrRow>(normalized.CommandId.ToString("D"));
        if (receipt is null || receipt.ActorId != actorId || receipt.ShiftId != shiftId ||
            receipt.CommandJson != JsonSerializer.Serialize(normalized)) return Task.FromResult<LanSessionQrResult?>(null);
        // A persisted intent whose provider answer never arrived is UNRESOLVED, not a recorded QR: reporting it as
        // recorded would hand the operator a receipt for something that may never have been created.
        if (string.IsNullOrWhiteSpace(receipt.ProviderReference)) return Task.FromResult<LanSessionQrResult?>(null);
        var sessionRow = connection.Table<PaymentSessionRow>().FirstOrDefault(item => item.Id == receipt.SessionId);
        PaymentSession? session = null;
        if (sessionRow is not null)
        {
            try { session = JsonSerializer.Deserialize<PaymentSession>(sessionRow.SessionJson); }
            catch (JsonException) { session = null; }
        }
        return Task.FromResult<LanSessionQrResult?>(new(LanQrRecoveryOutcome.Recorded, session, receipt.Payload));
    }

    private static LanSessionQrPreparation SessionQrConflict() => new(LanSessionQrOutcome.Conflict);
}
