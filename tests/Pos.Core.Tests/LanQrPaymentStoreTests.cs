using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.Core.Tests;

public sealed class LanQrPaymentStoreTests
{
    [Fact]
    public async Task Preparation_persists_exact_pending_receipt_before_provider_and_restart_replays_without_new_attempt()
    {
        var (path, command) = await FixtureAsync();
        var store = new SqliteOrderStore(path);
        var result = await store.PrepareQrAsync(command, "cashier", "Cashier", "shift");
        Assert.Equal(LanQrPreparationOutcome.Prepared, result.Outcome);
        Assert.Equal(command.ExpectedBillRevision + 1, result.BillRevision);
        var prepared = Assert.IsType<LanQrPaymentPreparation>(result.Preparation);
        Assert.Equal(21600m, prepared.Request.Amount);
        Assert.Equal(0m, prepared.Session.PaidAmount);
        var persisted = await store.FindPaymentSessionAsync(prepared.Session.OrderCode);
        Assert.Equal(prepared.Session.Id, persisted!.Id);
        Assert.Equal(prepared.AttemptId, persisted.Lines.Single().Attempts.Single().Id);
        var restart = new SqliteOrderStore(path);
        var replay = await restart.PrepareQrAsync(command, "cashier", "Cashier", "shift");
        Assert.Equal(LanQrPreparationOutcome.Replayed, replay.Outcome);
        Assert.Equal(prepared.AttemptId, replay.Preparation!.AttemptId);
        Assert.Equal(prepared.QueryReference, replay.Preparation.QueryReference);
        Assert.Equal(prepared.Request, replay.Preparation.Request);
        Assert.Null(await restart.FindQrPreparationAsync(command, "other", "shift"));
        Assert.Null(await restart.FindQrPreparationAsync(command, "cashier", "other"));
        Assert.Null(await restart.FindQrPreparationAsync(command with { ExpectedBillRevision = 999 }, "cashier", "shift"));
        Assert.Equal(LanQrPreparationOutcome.ChangedIntent, (await restart.PrepareQrAsync(command with { ExpectedBillRevision = 999 }, "cashier", "Cashier", "shift")).Outcome);
        Assert.Equal(OpenBillState.PaymentInProgress, (await new SqliteOpenBillStore(path).FindAsync(command.BillId))!.State);
        Assert.Empty(await new SqliteCashLedgerStore(path).BySessionAsync("shift"));
        var db = new SQLiteAsyncConnection(path);
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM orders"));
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM lan_qr_preparation_commands"));
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM lan_workspace_events WHERE Kind='payment.qr.prepared'"));
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM payment_sessions"));
        // Settings changes cannot erase already-persisted unknown provider intent.
        await new SqliteSettingsStore(path).SetPaymentSettingsAsync(new PaymentSettings());
        Assert.Equal(LanQrPreparationOutcome.Replayed, (await restart.PrepareQrAsync(command, "cashier", "Cashier", "shift")).Outcome);
    }

    [Fact]
    public async Task Two_distinct_intents_have_one_pending_session_one_conflict_and_no_loser_receipt()
    {
        var (path, command) = await FixtureAsync();
        var second = command with { CommandId = Guid.NewGuid() };
        var firstStore = new SqliteOrderStore(path);
        var secondStore = new SqliteOrderStore(path);
        var results = await Task.WhenAll(firstStore.PrepareQrAsync(command, "cashier", "Cashier", "shift"),
            secondStore.PrepareQrAsync(second, "cashier", "Cashier", "shift"));
        var winnerIndex = Array.FindIndex(results, item => item.Outcome == LanQrPreparationOutcome.Prepared);
        Assert.True(winnerIndex >= 0);
        Assert.Single(results, item => item.Outcome == LanQrPreparationOutcome.Conflict);
        Assert.Equal(command.ExpectedBillRevision + 1, results[1 - winnerIndex].BillRevision);
        Assert.Null(await firstStore.FindQrPreparationAsync(winnerIndex == 0 ? second : command, "cashier", "shift"));
        var db = new SQLiteAsyncConnection(path);
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM payment_sessions"));
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM lan_qr_preparation_commands"));
    }

    [Theory]
    [InlineData(OrderCommitFaultPoint.BeforeTransaction)]
    [InlineData(OrderCommitFaultPoint.WithinTransaction)]
    [InlineData(OrderCommitFaultPoint.AfterCommit)]
    public async Task Fault_recovery_preserves_atomic_session_bill_receipt_and_event(OrderCommitFaultPoint point)
    {
        var (path, command) = await FixtureAsync();
        var store = new SqliteOrderStore(path, new Fault(point));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.PrepareQrAsync(command, "cashier", "Cashier", "shift"));
        var receipt = await new SqliteOrderStore(path).FindQrPreparationAsync(command, "cashier", "shift");
        var db = new SQLiteAsyncConnection(path);
        if (point != OrderCommitFaultPoint.AfterCommit)
        {
            Assert.Null(receipt);
            Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM payment_sessions"));
            Assert.Equal(command.ExpectedBillRevision, (await new SqliteOpenBillStore(path).FindAsync(command.BillId))!.Revision);
            Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM lan_workspace_events WHERE Kind='payment.qr.prepared'"));
        }
        else Assert.NotNull(receipt);
        var recovered = await new SqliteOrderStore(path).PrepareQrAsync(command, "cashier", "Cashier", "shift");
        Assert.Contains(recovered.Outcome, new[] { LanQrPreparationOutcome.Prepared, LanQrPreparationOutcome.Replayed });
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM payment_sessions"));
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM lan_qr_preparation_commands"));
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM lan_workspace_events WHERE Kind='payment.qr.prepared'"));
    }

    [Fact]
    public async Task Disabled_QR_or_stale_bill_never_prepares_session()
    {
        var (path, command) = await FixtureAsync();
        var store = new SqliteOrderStore(path);
        Assert.Equal(LanQrPreparationOutcome.Conflict, (await store.PrepareQrAsync(command with { ExpectedBillRevision = 1 }, "cashier", "Cashier", "shift")).Outcome);
        await new SqliteSettingsStore(path).SetPaymentSettingsAsync(new PaymentSettings());
        Assert.Equal(LanQrPreparationOutcome.Unavailable, (await store.PrepareQrAsync(command, "cashier", "Cashier", "shift")).Outcome);
        Assert.Null(await store.FindQrPreparationAsync(command, "cashier", "shift"));
    }

    [Fact]
    public async Task QR_and_cash_receipts_cannot_replay_same_UUID_as_different_payment_types()
    {
        var (path, command) = await FixtureAsync();
        var store = new SqliteOrderStore(path);
        Assert.Equal(LanQrPreparationOutcome.Prepared, (await store.PrepareQrAsync(command, "cashier", "Cashier", "shift")).Outcome);
        Assert.Equal(LanCashPaymentOutcome.ChangedIntent, (await store.PayCashAsync(new(command.CommandId, command.BillId, command.ExpectedBillRevision, 30000m), "cashier", "Cashier", "shift")).Outcome);
        var (otherPath, otherCommand) = await FixtureAsync();
        var other = new SqliteOrderStore(otherPath);
        Assert.Equal(LanCashPaymentOutcome.Applied, (await other.PayCashAsync(new(otherCommand.CommandId, otherCommand.BillId, otherCommand.ExpectedBillRevision, 30000m), "cashier", "Cashier", "shift")).Outcome);
        Assert.Equal(LanQrPreparationOutcome.ChangedIntent, (await other.PrepareQrAsync(otherCommand, "cashier", "Cashier", "shift")).Outcome);
    }

    [Fact]
    public async Task Verified_provider_observation_funds_session_but_never_confirms_order_or_table_locally()
    {
        var (path, command) = await FixtureAsync();
        var store = new SqliteOrderStore(path);
        var preparation = (await store.PrepareQrAsync(command, "cashier", "Cashier", "shift")).Preparation!;
        var proof = new PaymentProviderResult(PaymentAttemptStatus.Succeeded, "provider-link", "provider-tx",
            Amount: 21600m, Verification: PaymentVerificationLevel.ProviderApi);
        var result = await store.ApplyQrProviderResultAsync(command, preparation.Session.Version, proof, "cashier", "shift");
        Assert.Equal(LanQrObservationOutcome.Recorded, result.Outcome);
        Assert.Equal(PaymentSessionStatus.Paid, result.Session!.Status);
        Assert.Equal(PaymentConfirmationSource.Provider, result.Session.Lines.Single().ConfirmationSource);
        Assert.Equal("provider-link", result.Session.Lines.Single().Attempts.Single().ProviderReference);
        Assert.Equal(OpenBillState.PaymentInProgress, (await new SqliteOpenBillStore(path).FindAsync(command.BillId))!.State);
        Assert.NotEqual(DiningTableStatus.NeedsCleaning, (await new SqliteDiningTableStore(path).TablesAsync()).Single().Status);
        Assert.Empty(await new SqliteCashLedgerStore(path).BySessionAsync("shift"));
        var db = new SQLiteAsyncConnection(path);
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM orders"));
        var replay = await store.ApplyQrProviderResultAsync(command, result.Session.Version, proof, "cashier", "shift");
        Assert.Equal(LanQrObservationOutcome.Recorded, replay.Outcome);
        Assert.Equal(result.Session.Version, replay.Session!.Version);
        foreach (var changedProof in new[] { proof with { ProviderReference = "other-link" },
            proof with { Amount = 1m }, proof with { Currency = "USD" }, proof with { Amount = null } })
            Assert.Equal(LanQrObservationOutcome.Invalid,
                (await store.ApplyQrProviderResultAsync(command, result.Session.Version, changedProof, "cashier", "shift")).Outcome);
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM lan_workspace_events WHERE Kind='payment.qr.observed'"));
        Assert.Equal(LanQrObservationOutcome.Conflict, (await store.ApplyQrProviderResultAsync(command, preparation.Session.Version, proof, "cashier", "shift")).Outcome);
        Assert.Equal(LanQrObservationOutcome.Missing, (await store.ApplyQrProviderResultAsync(command, result.Session.Version, proof, "other", "shift")).Outcome);
    }

    [Fact]
    public async Task Invalid_provider_evidence_never_binds_reference_or_changes_pending_session()
    {
        var (path, command) = await FixtureAsync();
        var store = new SqliteOrderStore(path);
        var prepared = (await store.PrepareQrAsync(command, "cashier", "Cashier", "shift")).Preparation!;
        var valid = new PaymentProviderResult(PaymentAttemptStatus.Succeeded, "provider-link", "tx",
            Amount: 21600m, Verification: PaymentVerificationLevel.ProviderApi);
        foreach (var invalid in new[]
        {
            valid with { Verification = PaymentVerificationLevel.Unverified },
            valid with { Verification = (PaymentVerificationLevel)99 },
            valid with { Status = (PaymentAttemptStatus)99 },
            valid with { Amount = 1m }, valid with { Amount = null },
            valid with { Currency = "USD" }, valid with { ProviderTransactionId = "" },
            valid with { ProviderReference = "" }
        })
            Assert.Equal(LanQrObservationOutcome.Invalid, (await store.ApplyQrProviderResultAsync(command, prepared.Session.Version, invalid, "cashier", "shift")).Outcome);
        var session = (await store.FindPaymentSessionAsync(prepared.Session.OrderCode))!;
        Assert.Equal(prepared.Session.Version, session.Version);
        Assert.Equal(prepared.QueryReference, session.Lines.Single().Attempts.Single().ProviderReference);
        Assert.Equal(0m, session.PaidAmount);
    }

    [Fact]
    public async Task Observation_failure_rolls_back_binding_session_and_event_then_same_proof_recovers()
    {
        var (path, command) = await FixtureAsync();
        var prepared = (await new SqliteOrderStore(path).PrepareQrAsync(command, "cashier", "Cashier", "shift")).Preparation!;
        var proof = new PaymentProviderResult(PaymentAttemptStatus.Succeeded, "provider-link", "tx",
            Amount: 21600m, Verification: PaymentVerificationLevel.SignedWebhook);
        var faulty = new SqliteOrderStore(path, new Fault(OrderCommitFaultPoint.WithinTransaction));
        await Assert.ThrowsAsync<InvalidOperationException>(() => faulty.ApplyQrProviderResultAsync(command, prepared.Session.Version, proof, "cashier", "shift"));
        var restart = new SqliteOrderStore(path);
        var unchanged = (await restart.FindPaymentSessionAsync(prepared.Session.OrderCode))!;
        Assert.Equal(prepared.QueryReference, unchanged.Lines.Single().Attempts.Single().ProviderReference);
        Assert.Equal(0m, unchanged.PaidAmount);
        Assert.Equal(LanQrObservationOutcome.Recorded, (await restart.ApplyQrProviderResultAsync(command, unchanged.Version, proof, "cashier", "shift")).Outcome);
        Assert.Equal(1, await new SQLiteAsyncConnection(path).ExecuteScalarAsync<int>("SELECT COUNT(*) FROM lan_workspace_events WHERE Kind='payment.qr.observed'"));
    }

    [Fact]
    public async Task Recovery_queries_original_order_code_then_bound_reference_without_creating_another_QR()
    {
        var (path, command) = await FixtureAsync();
        var store = new SqliteOrderStore(path);
        var prepared = (await store.PrepareQrAsync(command, "cashier", "Cashier", "shift")).Preparation!;
        var provider = new RecoveryProvider();
        var recovery = new LanQrPaymentRecovery(store, store, provider);
        provider.Fail = true;
        Assert.Equal(LanQrRecoveryOutcome.Unknown, (await recovery.RecoverAsync(command, "cashier", "shift")).Outcome);
        Assert.Equal(prepared.QueryReference, provider.References.Single());
        provider.Fail = false;
        Assert.Equal(LanQrRecoveryOutcome.Recorded, (await recovery.RecoverAsync(command, "cashier", "shift")).Outcome);
        Assert.Equal(prepared.QueryReference, provider.References.Last());
        Assert.Equal(LanQrRecoveryOutcome.Recorded, (await recovery.RecoverAsync(command, "cashier", "shift")).Outcome);
        Assert.Equal("provider-link", provider.References.Last());
        var calls = provider.References.Count;
        Assert.Equal(LanQrRecoveryOutcome.Missing, (await recovery.RecoverAsync(command, "other", "shift")).Outcome);
        Assert.Equal(calls, provider.References.Count);
    }

    [Fact]
    public async Task Settlement_requires_verified_funding_and_commits_once_with_table_and_receipt()
    {
        var (path, command) = await FixtureAsync();
        var store = new SqliteOrderStore(path);
        var prepared = (await store.PrepareQrAsync(command, "cashier", "Cashier", "shift")).Preparation!;
        Assert.Equal(LanCashPaymentOutcome.Conflict, (await store.SettleQrAsync(command, "cashier", "shift")).Outcome);
        await store.ApplyQrProviderResultAsync(command, prepared.Session.Version,
            new(PaymentAttemptStatus.Succeeded, "link", "tx", Amount: 21600m, Verification: PaymentVerificationLevel.ProviderApi), "cashier", "shift");
        var paid = await store.SettleQrAsync(command, "cashier", "shift");
        Assert.Equal(LanCashPaymentOutcome.Applied, paid.Outcome);
        Assert.Equal(OpenBillState.Paid, (await new SqliteOpenBillStore(path).FindAsync(command.BillId))!.State);
        Assert.Equal(DiningTableStatus.NeedsCleaning, (await new SqliteDiningTableStore(path).TablesAsync()).Single().Status);
        Assert.Equal(LanCashPaymentOutcome.Replayed, (await new SqliteOrderStore(path).SettleQrAsync(command, "cashier", "shift")).Outcome);
        Assert.Equal(LanCashPaymentOutcome.Missing, (await store.SettleQrAsync(command, "other", "shift")).Outcome);
        var db = new SQLiteAsyncConnection(path);
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM orders"));
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM lan_qr_settlement_commands"));
        Assert.Empty(await new SqliteCashLedgerStore(path).BySessionAsync("shift"));
    }

    [Fact]
    public async Task Settlement_receipt_lookup_never_treats_preparation_or_funding_as_settlement()
    {
        var (path, command) = await FixtureAsync();
        var store = new SqliteOrderStore(path);
        var db = new SQLiteAsyncConnection(path);
        Assert.Null(await store.FindQrSettlementAsync(command, "cashier", "shift"));
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sqlite_master WHERE name IN ('lan_qr_preparation_commands', 'lan_qr_settlement_commands')"));
        var prepared = (await store.PrepareQrAsync(command, "cashier", "Cashier", "shift")).Preparation!;
        var beforeFunding = await ReceiptLookupCountsAsync(db);
        Assert.Null(await store.FindQrSettlementAsync(command, "cashier", "shift"));
        Assert.Equal(beforeFunding, await ReceiptLookupCountsAsync(db));
        await store.ApplyQrProviderResultAsync(command, prepared.Session.Version,
            new(PaymentAttemptStatus.Succeeded, "link", "tx", Amount: 21600m, Verification: PaymentVerificationLevel.ProviderApi), "cashier", "shift");
        var funded = await store.FindPaymentSessionAsync(prepared.Session.OrderCode);
        Assert.Equal(PaymentSessionStatus.Paid, funded!.Status);
        var beforeLookup = await ReceiptLookupCountsAsync(db);
        Assert.Null(await new SqliteOrderStore(path).FindQrSettlementAsync(command, "cashier", "shift"));
        Assert.Equal(beforeLookup, await ReceiptLookupCountsAsync(db));
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sqlite_master WHERE name='lan_qr_settlement_commands'"));
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM orders"));
        Assert.Equal(OpenBillState.PaymentInProgress, (await new SqliteOpenBillStore(path).FindAsync(command.BillId))!.State);
        Assert.Equal(DiningTableStatus.Occupied, (await new SqliteDiningTableStore(path).TablesAsync()).Single().Status);
        Assert.Empty(await new SqliteCashLedgerStore(path).BySessionAsync("shift"));
    }

    [Fact]
    public async Task Settlement_receipt_restart_lookup_requires_original_intent_actor_and_shift_without_writes()
    {
        var (path, command) = await FixtureAsync();
        var store = new SqliteOrderStore(path);
        var prepared = (await store.PrepareQrAsync(command, "cashier", "Cashier", "shift")).Preparation!;
        await store.ApplyQrProviderResultAsync(command, prepared.Session.Version,
            new(PaymentAttemptStatus.Succeeded, "link", "tx", Amount: 21600m, Verification: PaymentVerificationLevel.ProviderApi), "cashier", "shift");
        var settled = await store.SettleQrAsync(command, "cashier", "shift");
        Assert.Equal(LanCashPaymentOutcome.Applied, settled.Outcome);
        var db = new SQLiteAsyncConnection(path);
        var beforeLookup = await ReceiptLookupCountsAsync(db);
        var bill = (await new SqliteOpenBillStore(path).FindAsync(command.BillId))!;
        var table = (await new SqliteDiningTableStore(path).TablesAsync()).Single();
        var session = (await store.FindPaymentSessionAsync(prepared.Session.OrderCode))!;
        // Receipt recovery remains available with new QR creation disabled and no provider dependency.
        await new SqliteSettingsStore(path).SetPaymentSettingsAsync(new PaymentSettings());
        ILanQrPaymentStore restart = new SqliteOrderStore(path);
        for (var index = 0; index < 2; index++)
            Assert.Equal(settled with { Outcome = LanCashPaymentOutcome.Replayed },
                await restart.FindQrSettlementAsync(command, "cashier", "shift"));
        Assert.Null(await restart.FindQrSettlementAsync(command, "other", "shift"));
        Assert.Null(await restart.FindQrSettlementAsync(command, "cashier", "other"));
        Assert.Null(await restart.FindQrSettlementAsync(command with { BillId = "other" }, "cashier", "shift"));
        Assert.Null(await restart.FindQrSettlementAsync(command with { ExpectedBillRevision = command.ExpectedBillRevision + 1 }, "cashier", "shift"));
        Assert.Null(await restart.FindQrSettlementAsync(command with { CommandId = Guid.NewGuid() }, "cashier", "shift"));
        Assert.Null(await restart.FindQrSettlementAsync(command with { CommandId = Guid.Empty }, "cashier", "shift"));
        // The pre-existing mutating replay path must retain the same isolation protections.
        Assert.Equal(LanCashPaymentOutcome.Missing, (await restart.SettleQrAsync(command, "other", "shift")).Outcome);
        Assert.Equal(LanCashPaymentOutcome.Missing, (await restart.SettleQrAsync(command, "cashier", "other")).Outcome);
        Assert.Equal(LanCashPaymentOutcome.Missing, (await restart.SettleQrAsync(command with { ExpectedBillRevision = command.ExpectedBillRevision + 1 }, "cashier", "shift")).Outcome);
        Assert.Equal(beforeLookup, await ReceiptLookupCountsAsync(db));
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM orders"));
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM lan_qr_settlement_commands"));
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM lan_workspace_events WHERE Kind='payment.qr.settled'"));
        Assert.Equal(bill.Revision, (await new SqliteOpenBillStore(path).FindAsync(command.BillId))!.Revision);
        Assert.Equal(OpenBillState.Paid, bill.State);
        Assert.Equal(table.UpdatedAt, (await new SqliteDiningTableStore(path).TablesAsync()).Single().UpdatedAt);
        Assert.Equal(DiningTableStatus.NeedsCleaning, table.Status);
        Assert.Equal(session.Version, (await store.FindPaymentSessionAsync(prepared.Session.OrderCode))!.Version);
        Assert.Empty(await new SqliteCashLedgerStore(path).BySessionAsync("shift"));
    }

    [Theory]
    [InlineData("malformed")]
    [InlineData("null")]
    [InlineData("empty")]
    [InlineData("outcome")]
    [InlineData("bill")]
    [InlineData("session")]
    [InlineData("order")]
    [InlineData("total")]
    [InlineData("revision-null")]
    [InlineData("revision-stale")]
    public async Task Corrupt_settlement_receipt_never_becomes_lookup_or_replay_proof(string fault)
    {
        var (path, command) = await FixtureAsync();
        var store = new SqliteOrderStore(path);
        var preparedResult = await store.PrepareQrAsync(command, "cashier", "Cashier", "shift");
        var prepared = preparedResult.Preparation!;
        await store.ApplyQrProviderResultAsync(command, prepared.Session.Version,
            new(PaymentAttemptStatus.Succeeded, "link", "tx", Amount: 21600m, Verification: PaymentVerificationLevel.ProviderApi), "cashier", "shift");
        var settled = await store.SettleQrAsync(command, "cashier", "shift");
        Assert.Equal(LanCashPaymentOutcome.Applied, settled.Outcome);
        var corrupted = fault switch
        {
            "outcome" => settled with { Outcome = LanCashPaymentOutcome.Conflict },
            "bill" => settled with { BillId = "other" },
            "session" => settled with { PaymentSessionId = "other" },
            "order" => settled with { OrderCode = "other" },
            "total" => settled with { Total = settled.Total + 1m },
            "revision-null" => settled with { BillRevision = null },
            "revision-stale" => settled with { BillRevision = preparedResult.BillRevision },
            _ => settled
        };
        var json = fault switch
        {
            "malformed" => "{",
            "null" => "null",
            "empty" => "",
            _ => System.Text.Json.JsonSerializer.Serialize(corrupted)
        };
        var db = new SQLiteAsyncConnection(path);
        await db.ExecuteAsync("UPDATE lan_qr_settlement_commands SET ResultJson=? WHERE CommandId=?", json, command.CommandId.ToString("D"));
        var counts = await ReceiptLookupCountsAsync(db);
        var restart = new SqliteOrderStore(path);
        Assert.Null(await restart.FindQrSettlementAsync(command, "cashier", "shift"));
        Assert.Equal(LanCashPaymentOutcome.Conflict, (await restart.SettleQrAsync(command, "cashier", "shift")).Outcome);
        Assert.Equal(counts, await ReceiptLookupCountsAsync(db));
        Assert.Empty(await new SqliteCashLedgerStore(path).BySessionAsync("shift"));
        Assert.Equal(json, await db.ExecuteScalarAsync<string>("SELECT ResultJson FROM lan_qr_settlement_commands WHERE CommandId=?", command.CommandId.ToString("D")));
        // Test-only restoration: support must not auto-repair a corrupt production ledger.
        await db.ExecuteAsync("UPDATE lan_qr_settlement_commands SET ResultJson=? WHERE CommandId=?",
            System.Text.Json.JsonSerializer.Serialize(settled), command.CommandId.ToString("D"));
        Assert.Equal(settled with { Outcome = LanCashPaymentOutcome.Replayed }, await restart.FindQrSettlementAsync(command, "cashier", "shift"));
        Assert.Equal(counts, await ReceiptLookupCountsAsync(db));
    }

    private static async Task<string> ReceiptLookupCountsAsync(SQLiteAsyncConnection db) => string.Join(",", new[]
    {
        await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM orders"),
        await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM payment_sessions"),
        await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM open_bill_audit"),
        await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dining_table_audit_events"),
        await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM lan_workspace_events")
    });

    [Theory]
    [InlineData(OrderCommitFaultPoint.BeforeTransaction)]
    [InlineData(OrderCommitFaultPoint.WithinTransaction)]
    [InlineData(OrderCommitFaultPoint.AfterCommit)]
    public async Task Settlement_fault_restart_keeps_one_order_receipt_and_table_transition(OrderCommitFaultPoint point)
    {
        var (path, command) = await FixtureAsync();
        var store = new SqliteOrderStore(path);
        var prepared = (await store.PrepareQrAsync(command, "cashier", "Cashier", "shift")).Preparation!;
        await store.ApplyQrProviderResultAsync(command, prepared.Session.Version,
            new(PaymentAttemptStatus.Succeeded, "link", "tx", Amount: 21600m, Verification: PaymentVerificationLevel.ProviderApi), "cashier", "shift");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SqliteOrderStore(path, new Fault(point)).SettleQrAsync(command, "cashier", "shift"));
        var db = new SQLiteAsyncConnection(path);
        var committed = point == OrderCommitFaultPoint.AfterCommit;
        Assert.Equal(committed ? 1 : 0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM orders"));
        Assert.Equal(committed ? OpenBillState.Paid : OpenBillState.PaymentInProgress,
            (await new SqliteOpenBillStore(path).FindAsync(command.BillId))!.State);
        Assert.Equal(committed, (await new SqliteDiningTableStore(path).TablesAsync()).Single().Status == DiningTableStatus.NeedsCleaning);
        var recovered = await new SqliteOrderStore(path).SettleQrAsync(command, "cashier", "shift");
        Assert.Equal(committed ? LanCashPaymentOutcome.Replayed : LanCashPaymentOutcome.Applied, recovered.Outcome);
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM orders"));
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM lan_qr_settlement_commands"));
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM lan_workspace_events WHERE Kind='payment.qr.settled'"));
    }

    [Fact]
    public async Task Creation_lost_reply_restart_queries_original_reference_without_second_create()
    {
        var (path, command) = await FixtureAsync();
        var provider = new CreationProvider();
        var store = new SqliteOrderStore(path);
        var result = await new LanQrPaymentCreation(store, store, provider)
            .CreateAsync(command, "cashier", "Cashier", "shift");
        Assert.Equal(LanQrRecoveryOutcome.Unknown, result.Outcome);
        var receipt = (await store.FindQrPreparationAsync(command, "cashier", "shift"))!.Preparation!;
        Assert.Equal(receipt.Request, Assert.Single(provider.Requests));
        var restarted = new SqliteOrderStore(path);
        var recovered = await new LanQrPaymentCreation(restarted, restarted, provider)
            .CreateAsync(command, "cashier", "Cashier", "shift");
        Assert.Equal(LanQrRecoveryOutcome.Recorded, recovered.Outcome);
        Assert.Equal(receipt.QueryReference, Assert.Single(provider.References));
        Assert.Single(provider.Requests);
        Assert.Equal(21600m, recovered.Session!.PaidAmount);
        Assert.Equal(OpenBillState.PaymentInProgress, (await new SqliteOpenBillStore(path).FindAsync(command.BillId))!.State);
    }

    [Fact]
    public async Task Concurrent_creation_of_same_intent_calls_provider_create_once()
    {
        var (path, command) = await FixtureAsync();
        var provider = new CreationProvider();
        var first = new SqliteOrderStore(path);
        var second = new SqliteOrderStore(path);
        await Task.WhenAll(
            new LanQrPaymentCreation(first, first, provider).CreateAsync(command, "cashier", "Cashier", "shift"),
            new LanQrPaymentCreation(second, second, provider).CreateAsync(command, "cashier", "Cashier", "shift"));
        Assert.Single(provider.Requests);
        Assert.Single(provider.References);
    }

    [Fact]
    public async Task Successful_creation_records_provider_result_without_settling_order()
    {
        var (path, command) = await FixtureAsync();
        var store = new SqliteOrderStore(path);
        var provider = new CreationProvider { LoseReply = false };
        var result = await new LanQrPaymentCreation(store, store, provider)
            .CreateAsync(command, "cashier", "Cashier", "shift");
        Assert.Equal(LanQrRecoveryOutcome.Recorded, result.Outcome);
        Assert.Equal(21600m, result.Session!.PaidAmount);
        Assert.Single(provider.Requests);
        Assert.Empty(provider.References);
        var db = new SQLiteAsyncConnection(path);
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM orders"));
    }

    private sealed class CreationProvider : IPaymentProvider
    {
        public string Key => "PayOS";
        public bool LoseReply { get; init; } = true;
        public List<PaymentProviderRequest> Requests { get; } = [];
        public List<string> References { get; } = [];
        public Task<PaymentProviderResult> CreateAsync(PaymentProviderRequest request, CancellationToken cancellationToken = default)
        {
            lock (Requests) Requests.Add(request);
            if (LoseReply) throw new HttpRequestException("lost provider reply");
            return Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Succeeded, "link", "tx",
                Amount: 21600m, Verification: PaymentVerificationLevel.ProviderApi));
        }
        public Task<PaymentProviderResult> GetStatusAsync(string reference, CancellationToken cancellationToken = default)
        {
            lock (References) References.Add(reference);
            return Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Succeeded, "link", "tx",
                Amount: 21600m, Verification: PaymentVerificationLevel.ProviderApi));
        }
        public Task<PaymentProviderResult> CancelAsync(string reference, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Must not cancel unknown QR");
    }

    private sealed class RecoveryProvider : IPaymentProvider
    {
        public string Key => "PayOS";
        public bool Fail { get; set; }
        public List<string> References { get; } = [];
        public Task<PaymentProviderResult> CreateAsync(PaymentProviderRequest request, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Recovery must not create QR");
        public Task<PaymentProviderResult> CancelAsync(string reference, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Recovery must not cancel QR");
        public Task<PaymentProviderResult> GetStatusAsync(string reference, CancellationToken cancellationToken = default)
        {
            References.Add(reference);
            if (Fail) throw new HttpRequestException("lost provider reply");
            return Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Succeeded, "provider-link", "tx",
                Amount: 21600m, Verification: PaymentVerificationLevel.ProviderApi));
        }
    }

    private sealed class Fault(OrderCommitFaultPoint point) : IOrderCommitFaultInjector
    {
        public void ThrowIfRequested(OrderCommitFaultPoint current)
        { if (current == point) throw new InvalidOperationException("injected QR fault"); }
    }

    private static async Task<(string Path, LanCreateQrPaymentCommand Command)> FixtureAsync()
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"lan-qr-{Guid.NewGuid():N}.db");
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new DiningArea("area", "Sảnh"));
        await tables.SaveTableAsync(new DiningTable("table", "area", "Bàn 1"));
        await new SqliteProductStore(path).SaveAsync(new Product("tea", "Trà", 20000m, "Trà"));
        var revision = (await tables.TablesAsync()).Single().UpdatedAt!.Value.ToString("O");
        var bills = new SqliteOpenBillStore(path);
        var bill = await bills.CreatePlainBillAsync(new(Guid.NewGuid(), "table", revision, [new("tea", 1)]), "cashier", "shift");
        var locked = await bills.LockAsync(new(Guid.NewGuid(), bill.BillId!, bill.Revision!.Value), "cashier", "shift");
        await new SqliteSettingsStore(path).SetPaymentSettingsAsync(new PaymentSettings(QrEnabled: true,
            ProviderBankAccountId: "test-client", ProviderApiTokenReference: PayOsCredentialReferences.ApiKey,
            ProviderMerchantAccountReference: PayOsCredentialReferences.ChecksumKey));
        return (path, new(Guid.NewGuid(), bill.BillId!, locked.Revision!.Value));
    }
}
