using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("lan_session_qr_settlements")]
internal sealed class LanSessionQrSettlementRow
{
    [PrimaryKey] public string CommandId { get; set; } = "";
    [Indexed] public string CommandJson { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string ShiftId { get; set; } = "";
    public string OrderCode { get; set; } = "";
    public string SessionId { get; set; } = "";
    public string AttemptId { get; set; } = "";
    public string ProviderReference { get; set; } = "";
    public int SessionVersion { get; set; }
    public bool Committed { get; set; }
    public string Result { get; set; } = "";
}

/// <summary>
/// Settles the prepared session from the provider funding it holds. The prepared-settlement path cannot: it requires a
/// session with no lines, and a funded QR session carries the provider's line. So this path confirms the funding with
/// the provider itself - the Client asserts nothing about the money - applies the observation to the session and then
/// commits through the same atomic paid-order path the online and webhook flows use.
/// </summary>
public sealed partial class SqliteOrderStore : ILanSessionQrSettlementStore
{
    public async Task<LanSessionQrResult> SettleSessionQrAsync(LanSettleSessionQrCommand command, string actorId,
        string actorName, string shiftId, IPaymentProvider provider, CancellationToken cancellationToken = default)
    {
        var normalized = LanCreateSessionQrValidation.Normalize(command);
        if (normalized is null || !LanCreateSessionQrValidation.IsIdentity(actorId, shiftId) ||
            string.IsNullOrWhiteSpace(actorName) || actorName.Length > 256 || actorName.Any(char.IsControl) ||
            // Same rule as the create path: QR needs the PayOS adapter, an integrated terminal is whatever adapter the
            // Server configured for it and only ever passes its own.
            (normalized.Kind == LanSessionProviderKind.Qr
                ? !string.Equals(provider.Key, "PayOS", StringComparison.OrdinalIgnoreCase)
                : string.IsNullOrWhiteSpace(provider.Key)))
            return new(LanQrRecoveryOutcome.Conflict);
        var json = JsonSerializer.Serialize(normalized);
        await ReadyAsync();
        await _db.CreateTableAsync<LanSessionQrSettlementRow>();

        // 1. Persist the intent, prove it is the prepared session and read the attempt the provider must confirm.
        string? reference = null;
        string attemptId = "";
        PaymentSession? session = null;
        string orderCode = "";
        var prepared = false;
        var fundedAlready = false;
        await _db.RunInTransactionAsync(connection =>
        {
            var key = normalized.CommandId.ToString("D");
            var receipt = connection.Find<LanSessionQrSettlementRow>(key);
            if (receipt is not null)
            {
                // Replayed intent: report what was recorded before, and never ask the provider twice.
                prepared = receipt.ActorId == actorId && receipt.ShiftId == shiftId && receipt.CommandJson == json;
                if (prepared) { reference = receipt.ProviderReference; attemptId = receipt.AttemptId; orderCode = receipt.OrderCode; }
                return;
            }
            var row = connection.Find<OpenBillRow>(normalized.BillId);
            if (row is null) return;
            if (row.Revision != normalized.ExpectedBillRevision) { return; }
            if (connection.Find<OrderRow>(row.OrderCode) is not null) { return; }
            var sessionRow = connection.Table<PaymentSessionRow>().FirstOrDefault(item => item.OrderCode == row.OrderCode);
            if (sessionRow is null) { return; }
            if (sessionRow.Id != normalized.SessionId) { return; }
            PaymentSession? stored;
            try { stored = JsonSerializer.Deserialize<PaymentSession>(sessionRow.SessionJson); }
            catch (JsonException) { stored = null; }
            if (stored is null || stored.Id != sessionRow.Id || stored.OrderCode != row.OrderCode ||
                stored.Version != normalized.ExpectedSessionVersion || stored.CashierId != actorId ||
                stored.WorkSessionId != shiftId) { return; }
            // The provider must have a pending attempt to confirm; an empty session belongs to the tender path.
            var attempt = stored.Lines.SelectMany(line => line.Attempts)
                .FirstOrDefault(item => item.Status is PaymentAttemptStatus.Created or PaymentAttemptStatus.Pending);
            if (attempt is null)
            {
                // An integrated terminal can fund the session in the CREATE call, so there is nothing left to confirm:
                // only an already-funded session may settle this way, and its evidence is the succeeded attempt.
                var funded = stored.Lines.SelectMany(line => line.Attempts)
                    .FirstOrDefault(item => item.Status == PaymentAttemptStatus.Succeeded);
                if (funded is null) { return; }
                var expectedMethod = normalized.Kind == LanSessionProviderKind.Edc ? PaymentMethod.Card : PaymentMethod.QrTransfer;
                if (!stored.Lines.Any(line => line.Method == expectedMethod && line.Provider == provider.Key &&
                    line.Attempts.Any(item => item.Id == funded.Id))) return;
                // Live refresh funds ONLY the provider portion. Cash is added only by explicit settlement, with the
                // same exact-remaining/settings gates as the pending-provider settlement path below.
                if (normalized.IsSplit)
                {
                    PaymentSettings settings;
                    try
                    {
                        var raw = connection.Find<SettingRow>("payment-settings")?.TextValue;
                        settings = raw is null ? new PaymentSettings() : JsonSerializer.Deserialize<PaymentSettings>(raw)!;
                        settings.Validate();
                        if (stored.Remaining != normalized.CashAmount || !settings.CashEnabled ||
                            !settings.IsEnabled(PaymentMethod.Combined) || !settings.SplitCashQrEnabled) return;
                        stored = stored.AddSucceededCash(normalized.CashAmount, normalized.CashTendered, DateTimeOffset.Now);
                    }
                    catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException)
                    { return; }
                }
                if (stored.Status != PaymentSessionStatus.Paid) { return; }
                SaveSession(connection, stored, committingOrder: false);
                connection.Insert(new LanSessionQrSettlementRow
                {
                    CommandId = key, CommandJson = json, ActorId = actorId, ShiftId = shiftId, OrderCode = row.OrderCode,
                    SessionId = stored.Id, AttemptId = funded.Id, ProviderReference = funded.ProviderReference,
                    SessionVersion = stored.Version
                });
                prepared = true;
                fundedAlready = true;
                session = stored;
                attemptId = funded.Id;
                reference = funded.ProviderReference;
                orderCode = row.OrderCode;
                return;
            }
            connection.Insert(new LanSessionQrSettlementRow
            {
                CommandId = key, CommandJson = json, ActorId = actorId, ShiftId = shiftId, OrderCode = row.OrderCode,
                SessionId = stored.Id, AttemptId = attempt.Id, ProviderReference = attempt.ProviderReference,
                SessionVersion = stored.Version
            });
            prepared = true;
            session = stored;
            attemptId = attempt.Id;
            reference = attempt.ProviderReference;
            orderCode = row.OrderCode;
        });
        if (!prepared) return new(LanQrRecoveryOutcome.Conflict);
        if (session is null)
        {
            // A replayed intent: a settlement already committed answers from its receipt and never asks again.
            using var connection = new SQLiteConnection(_databasePath, SQLiteOpenFlags.ReadOnly);
            var receipt = connection.Find<LanSessionQrSettlementRow>(normalized.CommandId.ToString("D"));
            if (receipt is not null && receipt.Committed)
            {
                var sessionRow = connection.Table<PaymentSessionRow>().FirstOrDefault(item => item.Id == receipt.SessionId);
                PaymentSession? stored = null;
                if (sessionRow is not null)
                {
                    try { stored = JsonSerializer.Deserialize<PaymentSession>(sessionRow.SessionJson); }
                    catch (JsonException) { stored = null; }
                }
                return new(LanQrRecoveryOutcome.Recorded, stored);
            }
            if (receipt is not null)
            {
                reference = receipt.ProviderReference;
                attemptId = receipt.AttemptId;
                orderCode = receipt.OrderCode;
            }
        }
        if (string.IsNullOrWhiteSpace(reference) || string.IsNullOrWhiteSpace(attemptId))
            return new(LanQrRecoveryOutcome.Conflict);
        _ = attemptId;

        // 2. The PROVIDER is the authority on whether the money arrived; the Client's word counts for nothing. A session
        // the terminal already funded in the create call needs no second confirmation, only the commit.
        if (fundedAlready)
            return await CommitFundedSessionAsync(normalized, orderCode, session!).ConfigureAwait(false);
        PaymentProviderResult observation;
        try { observation = await provider.GetStatusAsync(reference, cancellationToken).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        { return new(LanQrRecoveryOutcome.Unknown); }
        catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException
            or UnauthorizedAccessException or InvalidOperationException)
        { return new(LanQrRecoveryOutcome.Unknown); }

        // 3. Apply the observation to the stored session, guarded by the version CAS.
        PaymentSession? paid = null;
        await _db.RunInTransactionAsync(connection =>
        {
            var row = connection.Find<LanSessionQrSettlementRow>(normalized.CommandId.ToString("D"));
            if (row is null || row.ActorId != actorId || row.ShiftId != shiftId || row.CommandJson != json) return;
            var sessionRow = connection.Table<PaymentSessionRow>().FirstOrDefault(item => item.Id == row.SessionId);
            if (sessionRow is null) return;
            PaymentSession? stored;
            try { stored = JsonSerializer.Deserialize<PaymentSession>(sessionRow.SessionJson); }
            catch (JsonException) { stored = null; }
            if (stored is null || stored.Id != row.SessionId || stored.Version != row.SessionVersion) return;
            PaymentSession updated;
            try { updated = stored.ApplyProviderResult(row.AttemptId, observation, DateTimeOffset.Now); }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
            { row.Result = "rejected: " + exception.Message; connection.Update(row); return; }
            // Split: the cash part is added here, and only when it is exactly what the funded QR leaves to pay. The
            // Server decides that from its own session - the Client's figures are an intent, never a claim.
            if (normalized.IsSplit)
            {
                var settings = connection.Find<SettingRow>("payment-settings")?.TextValue;
                PaymentSettings payment;
                try
                {
                    payment = settings is null ? new PaymentSettings()
                        : JsonSerializer.Deserialize<PaymentSettings>(settings) ?? throw new InvalidOperationException("Invalid payment settings.");
                    payment.Validate();
                }
                catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException)
                { row.Result = "rejected: invalid payment settings"; connection.Update(row); return; }
                if (updated.Remaining != normalized.CashAmount || !payment.CashEnabled ||
                    !payment.IsEnabled(PaymentMethod.Combined) || !payment.SplitCashQrEnabled)
                { row.Result = "rejected: cash part does not fit the funded QR"; connection.Update(row); return; }
                try { updated = updated.AddSucceededCash(normalized.CashAmount, normalized.CashTendered, DateTimeOffset.Now); }
                catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
                { row.Result = "rejected: " + exception.Message; connection.Update(row); return; }
            }
            SaveSession(connection, updated, committingOrder: false);
            row.SessionVersion = updated.Version;
            row.Result = updated.Status.ToString();
            connection.Update(row);
            paid = updated;
        });
        if (paid is null) return new(LanQrRecoveryOutcome.Conflict);
        if (paid.Status != PaymentSessionStatus.Paid)
            // Not funded yet: the intent stays, so a later check can confirm it without a second request.
            return new(LanQrRecoveryOutcome.Unknown, paid);

        // 4. The order itself, through the same atomic paid-order path the online and webhook flows use.
        return await CommitFundedSessionAsync(normalized, orderCode, paid).ConfigureAwait(false);
    }

    /// <summary>
    /// Commits a session the provider has already funded: one atomic paid-order write, then the receipt is marked so a
    /// replay answers from it without a second commit. A missing bill is unresolved, never a silent success.
    /// </summary>
    private async Task<LanSessionQrResult> CommitFundedSessionAsync(LanSettleSessionQrCommand command, string orderCode,
        PaymentSession funded)
    {
        if (funded.Status != PaymentSessionStatus.Paid) return new(LanQrRecoveryOutcome.Unknown, funded);
        var billRow = new SQLiteConnection(_databasePath).Find<OpenBillRow>(command.BillId);
        if (billRow is null) return new(LanQrRecoveryOutcome.Missing);
        var cart = SqliteOpenBillStore.FromRow(billRow).RestoreCart();
        var order = Order.FromPaymentSession(cart, orderCode, DateTimeOffset.Now, funded, "", "");
        await SavePaidAsync(order, funded).ConfigureAwait(false);
        await _db.RunInTransactionAsync(connection =>
        {
            var row = connection.Find<LanSessionQrSettlementRow>(command.CommandId.ToString("D"));
            if (row is null) return;
            row.Committed = true;
            connection.Update(row);
        });
        return new(LanQrRecoveryOutcome.Recorded, funded);
    }

    /// <summary>Read-only exact receipt lookup of the settlement: no provider call, no commit, no initialisation.</summary>
    public Task<LanSessionQrResult?> FindSessionQrSettlementAsync(LanSettleSessionQrCommand command, string actorId,
        string shiftId, CancellationToken cancellationToken = default)
    {
        var normalized = LanCreateSessionQrValidation.Normalize(command);
        if (normalized is null || !LanCreateSessionQrValidation.IsIdentity(actorId, shiftId) || !File.Exists(_databasePath))
            return Task.FromResult<LanSessionQrResult?>(null);
        using var connection = new SQLiteConnection(_databasePath, SQLiteOpenFlags.ReadOnly);
        if (connection.ExecuteScalar<int>(
            "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='lan_session_qr_settlements'") == 0)
            return Task.FromResult<LanSessionQrResult?>(null);
        var receipt = connection.Find<LanSessionQrSettlementRow>(normalized.CommandId.ToString("D"));
        if (receipt is null || receipt.ActorId != actorId || receipt.ShiftId != shiftId ||
            receipt.CommandJson != JsonSerializer.Serialize(normalized) || !receipt.Committed)
            return Task.FromResult<LanSessionQrResult?>(null);
        var sessionRow = connection.Table<PaymentSessionRow>().FirstOrDefault(item => item.Id == receipt.SessionId);
        PaymentSession? session = null;
        if (sessionRow is not null)
        {
            try { session = JsonSerializer.Deserialize<PaymentSession>(sessionRow.SessionJson); }
            catch (JsonException) { session = null; }
        }
        return Task.FromResult<LanSessionQrResult?>(new(LanQrRecoveryOutcome.Recorded, session));
    }
}