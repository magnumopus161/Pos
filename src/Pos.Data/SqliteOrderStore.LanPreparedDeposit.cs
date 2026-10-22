using System.Globalization;
using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

/// <summary>
/// Applies a booking deposit to the session the Server already prepared, following the prepared-settlement
/// pattern: the Server owns the available balance, the bill/session CAS and the ledger effect, and a durable
/// exact-intent receipt makes a replay return the same applied amount instead of applying it twice.
/// The deposit is a liability line only; <c>SqliteReservationStore.ApplyDeposits</c> still does the actual
/// deduction when the order is paid.
/// </summary>
public sealed partial class SqliteOrderStore : ILanPreparedDepositStore
{
    public async Task<LanApplyDepositResult> ApplyPreparedDepositAsync(LanApplyDepositCommand command,
        string actorId, string shiftId)
    {
        var normalized = LanPreparedDepositValidation.Normalize(command);
        if (normalized is null || !LanPreparedDepositValidation.IsIdentity(actorId, shiftId))
            return new(LanCashPaymentOutcome.Invalid, null, null, 0m, "Yêu cầu áp dụng tiền cọc không hợp lệ.");
        await ReadyAsync();
        await _db.CreateTableAsync<PaymentSessionRow>();
        await _db.CreateTableAsync<LanCashPaymentRow>();
        // The balance lives in another store's table, so it is read before the transaction; the CAS below decides.
        var available = await new SqliteReservationStore(_databasePath).DepositBalanceAsync(normalized.ReservationId);
        var result = new LanApplyDepositResult(LanCashPaymentOutcome.Conflict, null, null, 0m);
        await _commitPipeline.ExecuteAsync(async _ =>
        {
            _faultInjector?.ThrowIfRequested(OrderCommitFaultPoint.BeforeTransaction);
            await _db.RunInTransactionAsync(connection =>
            {
                var key = normalized.CommandId.ToString("D");
                var commandJson = PreparedDepositCommandJson(normalized);
                var previous = connection.Find<LanCashPaymentRow>(key);
                if (previous is not null)
                {
                    // Immutable exact receipt wins: same intent and identity replays, anything else is a changed intent.
                    result = previous.ActorId == actorId && previous.ShiftId == shiftId && previous.CommandJson == commandJson
                        ? ReplayDeposit(connection, previous)
                        : new(LanCashPaymentOutcome.ChangedIntent, null, null, 0m);
                    return;
                }
                // A CommandId is never replayable across receipt types.
                if (LedgerHasCommand(connection, "lan_qr_preparation_commands", key) ||
                    LedgerHasCommand(connection, "lan_checkout_preparation_commands", key))
                { result = new(LanCashPaymentOutcome.ChangedIntent, null, null, 0m); return; }

                var row = connection.Find<OpenBillRow>(normalized.BillId);
                if (row is null) { result = new(LanCashPaymentOutcome.Missing, null, null, 0m); return; }
                if (row.Revision != normalized.ExpectedBillRevision || row.State != (int)OpenBillState.PaymentInProgress ||
                    connection.Find<OrderRow>(row.OrderCode) is not null)
                { result = DepositConflict(); return; }

                var sessionRow = connection.Table<PaymentSessionRow>().FirstOrDefault(item => item.OrderCode == row.OrderCode);
                if (sessionRow is null || sessionRow.Id != normalized.SessionId ||
                    sessionRow.Status != (int)PaymentSessionStatus.AwaitingPayment)
                { result = DepositConflict(); return; }
                PaymentSession? stored;
                try { stored = JsonSerializer.Deserialize<PaymentSession>(sessionRow.SessionJson); }
                catch (JsonException) { stored = null; }
                if (stored is null || stored.Id != sessionRow.Id || stored.OrderCode != row.OrderCode ||
                    stored.Status != PaymentSessionStatus.AwaitingPayment || stored.Version != normalized.ExpectedSessionVersion ||
                    stored.CashierId != actorId || stored.WorkSessionId != shiftId ||
                    stored.Lines.Any(line => line.Method == PaymentMethod.DepositCredit))
                { result = DepositConflict(); return; }

                var cart = SqliteOpenBillStore.FromRow(row).RestoreCart();
                if (string.IsNullOrEmpty(stored.SnapshotKey) || cart.PaymentSnapshotKey() != stored.SnapshotKey ||
                    cart.Total != stored.Total)
                { result = DepositConflict(); return; }

                var amount = Math.Min(available, stored.Remaining);
                if (amount <= 0m)
                {
                    result = new(LanCashPaymentOutcome.Invalid, row.OrderCode, sessionRow.SessionJson, 0m,
                        "Booking không còn tiền cọc khả dụng.");
                    return;
                }
                PaymentSession updated;
                try { updated = stored.AddSucceededDeposit(normalized.ReservationId, amount, DateTimeOffset.Now); }
                catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
                {
                    result = new(LanCashPaymentOutcome.Invalid, row.OrderCode, sessionRow.SessionJson, 0m, exception.Message);
                    return;
                }

                SaveSession(connection, updated, committingOrder: false);
                connection.Insert(new LanCashPaymentRow
                {
                    CommandId = key,
                    CommandJson = commandJson,
                    ActorId = actorId,
                    ShiftId = shiftId,
                    OrderCode = row.OrderCode,
                    PaymentSessionId = updated.Id,
                    BillId = row.Id,
                    ExpectedBillRevision = normalized.ExpectedBillRevision,
                    ResultBillRevision = row.Revision,
                    TableId = cart.DiningTable?.TableId ?? "",
                    ResultTableRevision = "",
                    // The receipt records the applied amount in Tendered and never touches cash: the drawer is untouched.
                    Total = cart.Total,
                    Tendered = amount,
                    Change = 0m,
                    PaidAt = DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture)
                });
                result = new(LanCashPaymentOutcome.Applied, row.OrderCode,
                    JsonSerializer.Serialize(updated, LanCashJsonOptions), amount, null);
                _faultInjector?.ThrowIfRequested(OrderCommitFaultPoint.WithinTransaction);
            });
            _faultInjector?.ThrowIfRequested(OrderCommitFaultPoint.AfterCommit);
        });
        return result;
    }

    /// <summary>Read-only exact receipt lookup: no repair. Null = unresolved (missing, changed intent, other actor).</summary>
    public Task<LanApplyDepositResult?> FindPreparedDepositAsync(LanApplyDepositCommand command, string actorId, string shiftId)
    {
        var normalized = LanPreparedDepositValidation.Normalize(command);
        if (normalized is null || !LanPreparedDepositValidation.IsIdentity(actorId, shiftId) || !File.Exists(_databasePath))
            return Task.FromResult<LanApplyDepositResult?>(null);
        using var connection = new SQLiteConnection(_databasePath, SQLiteOpenFlags.ReadOnly);
        if (connection.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='lan_cash_payment_commands'") == 0)
            return Task.FromResult<LanApplyDepositResult?>(null);
        var row = connection.Find<LanCashPaymentRow>(normalized.CommandId.ToString("D"));
        return Task.FromResult(row is not null && row.ActorId == actorId && row.ShiftId == shiftId &&
            row.CommandJson == PreparedDepositCommandJson(normalized)
            ? ReplayDeposit(connection, row) : (LanApplyDepositResult?)null);
    }

    private static LanApplyDepositResult ReplayDeposit(SQLiteConnection connection, LanCashPaymentRow receipt)
    {
        var sessionRow = connection.Table<PaymentSessionRow>().FirstOrDefault(item => item.OrderCode == receipt.OrderCode);
        return new(LanCashPaymentOutcome.Replayed, receipt.OrderCode, sessionRow?.SessionJson, receipt.Tendered, null);
    }

    private static LanApplyDepositResult DepositConflict() =>
        // Outcome-only: a stale intent must not learn the bill identity or revision.
        new(LanCashPaymentOutcome.Conflict, null, null, 0m);

    private static string PreparedDepositCommandJson(LanApplyDepositCommand command) =>
        LanApplyDepositResult.IntentPrefix + JsonSerializer.Serialize(command, LanCashJsonOptions);
}
