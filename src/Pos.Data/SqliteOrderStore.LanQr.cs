using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("lan_qr_preparation_commands")]
internal sealed class LanQrPreparationRow
{
    [PrimaryKey] public string CommandId { get; set; } = "";
    public string CommandJson { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string ShiftId { get; set; } = "";
    public string BillId { get; set; } = "";
    public int ResultBillRevision { get; set; }
    public string PreparationJson { get; set; } = "";
}

[Table("lan_qr_settlement_commands")]
internal sealed class LanQrSettlementRow
{
    [PrimaryKey] public string CommandId { get; set; } = "";
    public string ResultJson { get; set; } = "";
}

public sealed partial class SqliteOrderStore
{
    // No provider call is allowed here. Persist queryable PayOS intent before external POST.
    public async Task<LanQrPreparationResult> PrepareQrAsync(LanCreateQrPaymentCommand command,
        string actorId, string actorName, string shiftId)
    {
        if (!ValidQrCommand(command, actorId, shiftId)) return new(LanQrPreparationOutcome.Invalid);
        await ReadyAsync();
        await _db.CreateTableAsync<LanQrPreparationRow>();
        var settings = await new SqliteSettingsStore(_databasePath).GetPaymentSettingsAsync();
        var qrAvailable = settings.QrEnabled;
        try { settings.Validate(); }
        catch (InvalidOperationException) { qrAvailable = false; }
        var result = new LanQrPreparationResult(LanQrPreparationOutcome.Conflict);
        await _commitPipeline.ExecuteAsync(async _ =>
        {
            _faultInjector?.ThrowIfRequested(OrderCommitFaultPoint.BeforeTransaction);
            await _db.RunInTransactionAsync(connection =>
            {
                var key = command.CommandId.ToString("D");
                var commandJson = JsonSerializer.Serialize(command);
                var previous = connection.Find<LanQrPreparationRow>(key);
                if (previous is not null)
                {
                    result = MatchesQr(previous, commandJson, actorId, shiftId)
                        ? QrResult(previous) : new(LanQrPreparationOutcome.ChangedIntent);
                    return;
                }
                // UUIDs cannot be replayed across cash/EDC and QR receipt types.
                if (connection.Find<LanCashPaymentRow>(key) is not null)
                { result = new(LanQrPreparationOutcome.ChangedIntent); return; }
                if (!qrAvailable) { result = new(LanQrPreparationOutcome.Unavailable); return; }
                var row = connection.Find<OpenBillRow>(command.BillId);
                if (row is null) { result = new(LanQrPreparationOutcome.Missing); return; }
                if (row.Revision != command.ExpectedBillRevision || row.State != (int)OpenBillState.PaymentInProgress
                    || connection.Find<OrderRow>(row.OrderCode) is not null
                    || connection.Table<PaymentSessionRow>().Any(item => item.OrderCode == row.OrderCode))
                { result = new(LanQrPreparationOutcome.Conflict, row.Id, row.Revision); return; }
                var cart = SqliteOpenBillStore.FromRow(row).RestoreCart();
                if (!CashBillIsSupported(connection, cart, row.OrderCode))
                { result = new(LanQrPreparationOutcome.Conflict, row.Id, row.Revision); return; }
                var now = DateTimeOffset.Now;
                var session = PaymentSession.Create(row.OrderCode, cart.Total, actorId, actorName, shiftId,
                    now, cart.PaymentSnapshotKey());
                var prepared = LanPayOsPaymentPreparation.Prepare(command, session, actorId, shiftId, now);
                SaveSession(connection, prepared.Session, committingOrder: false);
                row.Revision = checked(row.Revision + 1);
                connection.Update(row);
                SqliteOpenBillStore.WriteAudit(connection, SqliteOpenBillStore.FromRow(row), actorId, shiftId, "qr.prepare");
                SqliteLanWorkspaceStore.Append(connection, "payment", prepared.Session.Id,
                    prepared.Session.Version.ToString(System.Globalization.CultureInfo.InvariantCulture), "payment.qr.prepared");
                var receipt = new LanQrPreparationRow
                {
                    CommandId = key, CommandJson = commandJson, ActorId = actorId, ShiftId = shiftId,
                    BillId = row.Id, ResultBillRevision = row.Revision,
                    PreparationJson = JsonSerializer.Serialize(prepared)
                };
                connection.Insert(receipt);
                result = QrResult(receipt) with { Outcome = LanQrPreparationOutcome.Prepared };
                _faultInjector?.ThrowIfRequested(OrderCommitFaultPoint.WithinTransaction);
            });
            _faultInjector?.ThrowIfRequested(OrderCommitFaultPoint.AfterCommit);
        });
        return result;
    }

    public async Task<LanQrPreparationResult?> FindQrPreparationAsync(LanCreateQrPaymentCommand command,
        string actorId, string shiftId)
    {
        if (!ValidQrCommand(command, actorId, shiftId)) return null;
        // Receipt queries do not initialize a ledger or prove absence of a provider transaction.
        if (await _db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='lan_qr_preparation_commands'") == 0)
            return null;
        var receipt = await _db.FindAsync<LanQrPreparationRow>(command.CommandId.ToString("D"));
        return receipt is not null && MatchesQr(receipt, JsonSerializer.Serialize(command), actorId, shiftId)
            ? QrResult(receipt) : null;
    }

    public async Task<LanCashPaymentResult?> FindQrSettlementAsync(LanCreateQrPaymentCommand command,
        string actorId, string shiftId)
    {
        // The settlement row is keyed only by UUID. Its preparation receipt must first
        // authorize the exact original payload, actor and shift, just as settlement replay does.
        var preparation = await FindQrPreparationAsync(command, actorId, shiftId);
        if (preparation?.Preparation is null) return null;
        // Never initialize payment tables or derive settlement from a funded session.
        if (await _db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='lan_qr_settlement_commands'") == 0)
            return null;
        var receipt = await _db.FindAsync<LanQrSettlementRow>(command.CommandId.ToString("D"));
        if (receipt is null) return null;
        var result = ReadQrSettlementResult(receipt.ResultJson, command, preparation);
        return result is null ? null : result with { Outcome = LanCashPaymentOutcome.Replayed };
    }

    public async Task<LanQrObservationResult> ApplyQrProviderResultAsync(LanCreateQrPaymentCommand command,
        int expectedSessionVersion, PaymentProviderResult result, string actorId, string shiftId)
    {
        if (!ValidQrCommand(command, actorId, shiftId) || result is null || expectedSessionVersion < 1
            || !Enum.IsDefined(result.Status) || !Enum.IsDefined(result.Verification)
            || string.IsNullOrWhiteSpace(result.ProviderReference) || result.ProviderReference.Length > 128
            || result.ProviderReference.Any(char.IsControl)
            || result.Status == PaymentAttemptStatus.Succeeded
                && result.Verification is not (PaymentVerificationLevel.ProviderApi or PaymentVerificationLevel.SignedWebhook))
            return new(LanQrObservationOutcome.Invalid);
        var receipt = await FindQrPreparationAsync(command, actorId, shiftId);
        if (receipt?.Preparation is not { } preparation) return new(LanQrObservationOutcome.Missing);
        var outcome = new LanQrObservationResult(LanQrObservationOutcome.Conflict);
        await _db.RunInTransactionAsync(connection =>
        {
            var row = connection.Find<PaymentSessionRow>(preparation.Session.Id);
            if (row is null) { outcome = new(LanQrObservationOutcome.Missing); return; }
            var session = JsonSerializer.Deserialize<PaymentSession>(row.SessionJson)
                ?? throw new InvalidOperationException("Không đọc được phiên QR đã lưu.");
            if (session.CashierId != actorId || session.WorkSessionId != shiftId)
            { outcome = new(LanQrObservationOutcome.Missing); return; }
            if (session.Version != expectedSessionVersion)
            { outcome = new(LanQrObservationOutcome.Conflict, session); return; }
            var attempt = session.Lines.SelectMany(line => line.Attempts)
                .SingleOrDefault(item => item.Id == preparation.AttemptId);
            if (attempt is null) { outcome = new(LanQrObservationOutcome.Missing); return; }
            // Validate evidence before domain terminal replay shortcut: a replay must
            // not accept a different reference, amount or currency as verified proof.
            var line = session.Lines.Single(item => item.Attempts.Any(a => a.Id == attempt.Id));
            if (attempt.SafeMetadata.GetValueOrDefault("creationIntent") != "payos-order-code"
                    && result.ProviderReference != attempt.ProviderReference
                || result.Amount.HasValue && result.Amount.Value != line.Amount
                || !string.Equals(result.Currency, "VND", StringComparison.OrdinalIgnoreCase)
                || result.Status == PaymentAttemptStatus.Succeeded
                    && (!result.Amount.HasValue || string.IsNullOrWhiteSpace(result.ProviderTransactionId)))
            { outcome = new(LanQrObservationOutcome.Invalid); return; }
            PaymentSession updated;
            var now = DateTimeOffset.Now;
            try
            {
                // Only the server adapter may supply this reference after querying the
                // persisted PayOS order code. Once bound, normal exact-reference checks apply.
                updated = attempt.SafeMetadata.GetValueOrDefault("creationIntent") == "payos-order-code"
                    ? session.BindProviderReference(attempt.Id, result.ProviderReference, now) : session;
                updated = updated.ApplyProviderResult(attempt.Id, result, now);
            }
            catch (InvalidOperationException) { outcome = new(LanQrObservationOutcome.Invalid); return; }
            catch (ArgumentException) { outcome = new(LanQrObservationOutcome.Invalid); return; }
            if (updated != session)
            {
                SaveSession(connection, updated, committingOrder: false);
                SqliteLanWorkspaceStore.Append(connection, "payment", updated.Id,
                    updated.Version.ToString(System.Globalization.CultureInfo.InvariantCulture), "payment.qr.observed");
                _faultInjector?.ThrowIfRequested(OrderCommitFaultPoint.WithinTransaction);
            }
            outcome = new(LanQrObservationOutcome.Recorded, updated);
        });
        return outcome;
    }

    public async Task<LanCashPaymentResult> SettleQrAsync(LanCreateQrPaymentCommand command, string actorId, string shiftId)
    {
        if (!ValidQrCommand(command, actorId, shiftId)) return new(LanCashPaymentOutcome.Invalid);
        var preparationReceipt = await FindQrPreparationAsync(command, actorId, shiftId);
        if (preparationReceipt?.Preparation is not { } prepared) return new(LanCashPaymentOutcome.Missing);
        await ReadyAsync();
        await _db.CreateTableAsync<LanQrSettlementRow>();
        var settings = new SqliteSettingsStore(_databasePath);
        var loyaltyPolicy = await settings.GetLoyaltyPolicyAsync();
        var toggles = await settings.GetFeatureToggleSettingsAsync();
        LicenseStatus? license = null; // Licence enforcement removed: never read distribution state on the money path.
        var allowLoyalty = license is null || SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Loyalty);
        if (license is not null && !SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Inventory))
            toggles = toggles with { InventoryEnabled = false, RecipeEnabled = false };
        if (toggles.InventoryEnabled && toggles.RecipeEnabled)
            await new SqliteInventoryStore(_databasePath).ReadyForSharedTransactionAsync();
        var result = new LanCashPaymentResult(LanCashPaymentOutcome.Conflict);
        await _commitPipeline.ExecuteAsync(async _ =>
        {
            _faultInjector?.ThrowIfRequested(OrderCommitFaultPoint.BeforeTransaction);
            await _db.RunInTransactionAsync(connection =>
            {
                var prior = connection.Find<LanQrSettlementRow>(command.CommandId.ToString("D"));
                if (prior is not null)
                {
                    var committed = ReadQrSettlementResult(prior.ResultJson, command, preparationReceipt);
                    result = committed is null ? new(LanCashPaymentOutcome.Conflict)
                        : committed with { Outcome = LanCashPaymentOutcome.Replayed };
                    return;
                }
                var bill = connection.Find<OpenBillRow>(command.BillId);
                var paymentRow = connection.Find<PaymentSessionRow>(prepared.Session.Id);
                if (bill is null || paymentRow is null) { result = new(LanCashPaymentOutcome.Missing); return; }
                var session = JsonSerializer.Deserialize<PaymentSession>(paymentRow.SessionJson)!;
                var cart = SqliteOpenBillStore.FromRow(bill).RestoreCart();
                if (bill.State != (int)OpenBillState.PaymentInProgress || bill.Revision != preparationReceipt.BillRevision
                    || session.Status != PaymentSessionStatus.Paid || session.CashierId != actorId || session.WorkSessionId != shiftId
                    || session.SnapshotKey != cart.PaymentSnapshotKey() || session.Total != cart.Total
                    || session.Lines.Count != 1 || session.Lines.Single().ConfirmationSource != PaymentConfirmationSource.Provider
                    || session.Lines.Single().Attempts.All(a => a.Id != prepared.AttemptId || a.Status != PaymentAttemptStatus.Succeeded)
                    || !CashBillIsSupported(connection, cart, bill.OrderCode))
                { result = new(LanCashPaymentOutcome.Conflict, BillId: bill.Id, BillRevision: bill.Revision); return; }
                var now = DateTimeOffset.Now;
                var order = Order.FromPaymentSession(cart, bill.OrderCode, now, session, "", "");
                if (connection.Find<OrderRow>(bill.OrderCode) is not null)
                { result = new(LanCashPaymentOutcome.Conflict); return; }
                connection.Insert(ToRow(order));
                SaveSession(connection, session, committingOrder: true);
                FinalizeDiscountSideEffects(connection, order, session, now, loyaltyPolicy, allowLoyalty);
                RecordManagerOverrides(connection, order, now);
                SqliteReservationStore.ApplyDeposits(connection, order, session, now);
                SqliteCashLedgerStore.RecordPayment(connection, order);
                SqliteInventoryStore.RecordSale(connection, order, toggles);
                var tableRevision = SettleTableAfterLanCash(connection, cart.DiningTable, bill.OrderCode, actorId, shiftId, now);
                result = new(LanCashPaymentOutcome.Applied, bill.OrderCode, session.Id, bill.Id, bill.Revision + 1,
                    cart.DiningTable?.TableId, tableRevision, cart.Total, 0m, 0m, now);
                connection.Insert(new LanQrSettlementRow { CommandId = command.CommandId.ToString("D"), ResultJson = JsonSerializer.Serialize(result) });
                SqliteLanWorkspaceStore.Append(connection, "payment", session.Id, session.Version.ToString(), "payment.qr.settled");
                _faultInjector?.ThrowIfRequested(OrderCommitFaultPoint.WithinTransaction);
            });
            _faultInjector?.ThrowIfRequested(OrderCommitFaultPoint.AfterCommit);
        });
        return result;
    }

    private static LanCashPaymentResult? ReadQrSettlementResult(string json, LanCreateQrPaymentCommand command,
        LanQrPreparationResult preparation)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        LanCashPaymentResult? result;
        try { result = JsonSerializer.Deserialize<LanCashPaymentResult>(json); }
        catch (JsonException) { return null; }
        if (result is null || preparation.Preparation is not { } prepared
            || result.Outcome != LanCashPaymentOutcome.Applied || result.BillId != command.BillId
            || result.PaymentSessionId != prepared.Session.Id || result.OrderCode != prepared.Session.OrderCode
            || result.Total != prepared.Session.Total
            || result.BillRevision is not { } revision || preparation.BillRevision is not { } preparedRevision
            || revision <= preparedRevision) return null;
        return result;
    }

    private static bool ValidQrCommand(LanCreateQrPaymentCommand? command, string actorId, string shiftId) =>
        command is not null && command.CommandId != Guid.Empty && !string.IsNullOrWhiteSpace(command.BillId)
        && command.BillId.Length <= 128 && !command.BillId.Any(char.IsControl) && command.ExpectedBillRevision > 0
        && !string.IsNullOrWhiteSpace(actorId) && !string.IsNullOrWhiteSpace(shiftId);

    private static bool MatchesQr(LanQrPreparationRow row, string commandJson, string actorId, string shiftId) =>
        row.CommandJson == commandJson && row.ActorId == actorId && row.ShiftId == shiftId;

    private static LanQrPreparationResult QrResult(LanQrPreparationRow row) => new(
        LanQrPreparationOutcome.Replayed, row.BillId, row.ResultBillRevision,
        JsonSerializer.Deserialize<LanQrPaymentPreparation>(row.PreparationJson)
            ?? throw new InvalidOperationException("Không đọc được ý định QR đã lưu."));
}
