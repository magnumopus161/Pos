using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.Uno.Tests.Migrated;

/// <summary>
/// Settling the prepared session from the provider funding it holds: the PROVIDER is asked, never the Client, and the
/// order is committed only through the same atomic paid-order path the online flows use.
/// </summary>
public sealed class LanSessionQrSettlementTests
{
    private sealed class Provider : IPaymentProvider
    {
        public string Key => "PayOS";
        public PaymentAttemptStatus Status { get; set; } = PaymentAttemptStatus.Succeeded;
        /// <summary>The amount the provider confirms: it must match the payment line it funds, so a split sets it lower.</summary>
        public decimal Amount { get; set; } = 21_600m;
        public bool FailStatus { get; set; }
        public int Creates, StatusQueries;
        public Task<PaymentProviderResult> CreateAsync(PaymentProviderRequest request, CancellationToken cancellationToken = default)
        {
            Creates++;
            return Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Pending, "PAYOS-1", "TXN-1", "qr", 
                DateTimeOffset.Now.AddMinutes(15)));
        }
        public Task<PaymentProviderResult> GetStatusAsync(string providerReference, CancellationToken cancellationToken = default)
        {
            StatusQueries++;
            if (FailStatus) return Task.FromException<PaymentProviderResult>(new HttpRequestException("provider down"));
            // The domain refuses to fund on an unverified answer: the provider must bring evidence - a verification
            // level, the transaction id and the amount to reconcile against.
            return Task.FromResult(new PaymentProviderResult(Status, providerReference, "TXN-1", "qr", null,
                Amount: Amount, Verification: PaymentVerificationLevel.ProviderApi));
        }
        public Task<PaymentProviderResult> CancelAsync(string providerReference, CancellationToken cancellationToken = default) =>
            Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Cancelled, providerReference));
    }

    private static async Task<(string Path, SqliteOpenBillStore Bills, LanCheckoutPreparationResult Prepared)> Fixture(bool splitEnabled = false)
    {
        var path = Path.Combine(Path.GetTempPath(), $"session-qr-settle-{Guid.NewGuid():N}.db");
        await new SqliteProductStore(path).SaveAsync(new Product("tea", "Tea", 20_000m, "Drinks"));
        await new SqliteSettingsStore(path).SetVatRateAsync(0.08m);
        await new SqliteSettingsStore(path).SetPaymentSettingsAsync(new PaymentSettings(QrEnabled: true,
            SplitCashQrEnabled: splitEnabled,
            ProviderBankAccountId: "test-client", ProviderApiTokenReference: PayOsCredentialReferences.ApiKey,
            ProviderMerchantAccountReference: PayOsCredentialReferences.ChecksumKey));
        var bills = new SqliteOpenBillStore(path);
        var draft = await bills.SaveDraftBillAsync(new(Guid.NewGuid(), [new("tea", 1, [], "")]), "actor", "shift");
        Assert.Equal(LanDraftBillOutcome.Applied, draft.Outcome);
        var prepared = await bills.PrepareCheckoutAsync(
            new(Guid.NewGuid(), draft.BillId!, draft.Revision!.Value), "actor", "Actor", "shift");
        Assert.Equal(LanCheckoutPreparationOutcome.Applied, prepared.Outcome);
        return (path, bills, prepared);
    }

    private static LanSettleSessionQrCommand Settle(LanCheckoutPreparationResult prepared, Guid? commandId = null) =>
        new(commandId ?? Guid.NewGuid(), prepared.BillId!, prepared.BillRevision!.Value, prepared.Session!.Id,
            prepared.Session.Version + 1); // the QR attempt advanced the session version

    private static async Task<LanSessionQrResult> CreateQrAsync(string path, LanCheckoutPreparationResult prepared,
        Provider provider) =>
        await new LanSessionQrCreation(new SqliteOrderStore(path), provider).CreateAsync(
            new(Guid.NewGuid(), prepared.BillId!, prepared.BillRevision!.Value, prepared.Session!.Id,
                prepared.Session.Version, 0m), "actor", "Actor", "shift");

    [Fact]
    public async Task A_provider_funded_qr_session_commits_the_order_once_and_replays_from_its_receipt()
    {
        var (path, bills, prepared) = await Fixture();
        try
        {
            var provider = new Provider();
            var qr = await CreateQrAsync(path, prepared, provider);
            Assert.Equal(LanQrRecoveryOutcome.Recorded, qr.Outcome);
            var orders = new SqliteOrderStore(path);
            var command = Settle(prepared, Guid.NewGuid());

            var settled = await orders.SettleSessionQrAsync(command, "actor", "Actor", "shift", provider);

            Assert.True(settled.Outcome == LanQrRecoveryOutcome.Recorded,
                $"outcome={settled.Outcome} orders={Count(path, "orders")} attempts={Attempts(path)} session={SessionStatus(path)} billState={BillState(path)} queries={provider.StatusQueries} receipt={ReceiptResult(path)}");
            Assert.Equal(PaymentSessionStatus.Paid, settled.Session!.Status);
            // The order exists exactly once with the QR payment, and the bill is paid.
            Assert.Equal(1, Count(path, "orders"));
            var saved = (await new SqliteEInvoiceOperationsStore(path).FindOrderAsync(prepared.OrderCode!))!;
            Assert.Equal(PaymentMethod.QrTransfer, saved.Payments.Single().Method);
            Assert.Equal(21_600m, saved.Total);
            Assert.Equal((int)OpenBillState.Paid,
                new SQLiteConnection(path).ExecuteScalar<int>("SELECT State FROM open_bills LIMIT 1"));
            Assert.Equal(1, provider.StatusQueries);

            // Replaying the intent answers from the receipt: no second order, no second provider query.
            var replay = await orders.SettleSessionQrAsync(command, "actor", "Actor", "shift", provider);
            Assert.Equal(LanQrRecoveryOutcome.Recorded, replay.Outcome);
            Assert.Equal(1, provider.StatusQueries);
            Assert.Equal(1, Count(path, "orders"));
        }
        finally { TryDelete(path); }
    }

    [Fact]
    public async Task An_unfunded_or_unreachable_provider_commits_nothing_and_keeps_the_intent()
    {
        var (path, _, prepared) = await Fixture();
        try
        {
            var provider = new Provider();
            await CreateQrAsync(path, prepared, provider);
            var orders = new SqliteOrderStore(path);
            var command = Settle(prepared, Guid.NewGuid());

            // The provider has not received the money yet: nothing is committed, and the intent stays for a later check.
            provider.Status = PaymentAttemptStatus.Pending;
            var pending = await orders.SettleSessionQrAsync(command, "actor", "Actor", "shift", provider);
            Assert.Equal(LanQrRecoveryOutcome.Unknown, pending.Outcome);
            Assert.Equal(0, Count(path, "orders"));
            Assert.Equal(0, Count(path, "cash_movements"));

            // The provider is unreachable: still nothing, and still unresolved rather than successful.
            provider.FailStatus = true;
            var unreachable = await orders.SettleSessionQrAsync(command, "actor", "Actor", "shift", provider);
            Assert.Equal(LanQrRecoveryOutcome.Unknown, unreachable.Outcome);
            Assert.Equal(0, Count(path, "orders"));

            // Once the provider confirms, the SAME intent settles it.
            provider.FailStatus = false;
            provider.Status = PaymentAttemptStatus.Succeeded;
            Assert.Equal(LanQrRecoveryOutcome.Recorded,
                (await orders.SettleSessionQrAsync(command, "actor", "Actor", "shift", provider)).Outcome);
            Assert.Equal(1, Count(path, "orders"));
        }
        finally { TryDelete(path); }
    }

    [Fact]
    public async Task Settlement_refuses_a_malformed_intent_a_session_without_a_provider_attempt_and_a_wrong_adapter()
    {
        var (path, bills, prepared) = await Fixture();
        try
        {
            var provider = new Provider();
            var orders = new SqliteOrderStore(path);

            // Malformed intents and a wrong adapter never touch storage.
            Assert.Equal(LanQrRecoveryOutcome.Conflict,
                (await orders.SettleSessionQrAsync(Settle(prepared) with { SessionId = "nope" }, "actor", "Actor", "shift", provider)).Outcome);
            Assert.Equal(LanQrRecoveryOutcome.Conflict,
                (await orders.SettleSessionQrAsync(Settle(prepared), "actor", "Actor", "shift", new WrongAdapter())).Outcome);
            // A session with no provider attempt belongs to the tender path, not this one.
            Assert.Equal(LanQrRecoveryOutcome.Conflict,
                (await orders.SettleSessionQrAsync(Settle(prepared), "actor", "Actor", "shift", provider)).Outcome);
            Assert.Equal(0, Count(path, "orders"));
            Assert.Equal(0, provider.StatusQueries);
        }
        finally { TryDelete(path); }
    }

    [Fact]
    public async Task A_split_settles_the_funded_qr_together_with_the_cash_part_and_refuses_a_cash_part_that_does_not_fit()
    {
        var (path, _, prepared) = await Fixture(splitEnabled: true);
        try
        {
            // The provider must confirm exactly what the QR line funds: 11.600 here, not the whole 21.600 bill.
            var provider = new Provider { Amount = 11_600m };
            var orders = new SqliteOrderStore(path);
            // The cashier takes 10.000 in cash, so the QR covers the remaining 11.600.
            var qr = await new LanSessionQrCreation(orders, provider).CreateAsync(
                new(Guid.NewGuid(), prepared.BillId!, prepared.BillRevision!.Value, prepared.Session!.Id,
                    prepared.Session.Version, 10_000m), "actor", "Actor", "shift");
            Assert.Equal(LanQrRecoveryOutcome.Recorded, qr.Outcome);
            Assert.Equal(11_600m, Assert.Single(qr.Session!.Lines).Amount);

            var command = Settle(prepared) with { CashAmount = 10_000m, CashTendered = 20_000m };
            var settled = await orders.SettleSessionQrAsync(command, "actor", "Actor", "shift", provider);

            Assert.True(settled.Outcome == LanQrRecoveryOutcome.Recorded,
                $"outcome={settled.Outcome} receipt={ReceiptResult(path)} orders={Count(path, "orders")} attempts={Attempts(path)} session={SessionStatus(path)}");
            Assert.Equal(PaymentSessionStatus.Paid, settled.Session!.Status);
            // Both parts are on the session, and the order carries both payments.
            Assert.Equal(2, settled.Session.Lines.Count);
            Assert.Equal(11_600m, settled.Session.Lines.Single(line => line.Method == PaymentMethod.QrTransfer).Amount);
            Assert.Equal(10_000m, settled.Session.Lines.Single(line => line.Method == PaymentMethod.Cash).Amount);
            var saved = (await new SqliteEInvoiceOperationsStore(path).FindOrderAsync(prepared.OrderCode!))!;
            Assert.Equal(21_600m, saved.Total);
            Assert.Equal(10_000m, saved.Payments.Where(item => item.Method == PaymentMethod.Cash).Sum(item => item.Amount));
            // The money facts on the committed order: both parts, and no more. The ledger's per-type convention is
            // covered by the cash-ledger suites, so this scenario pins the split itself.
            Assert.Equal(21_600m, saved.Total);
            Assert.Equal(2, saved.Payments.Count);

            // A cash part that is not exactly what the funded QR leaves to pay is refused, and nothing commits.
            var other = await Fixture(splitEnabled: true);
            var otherProvider = new Provider();
            var otherOrders = new SqliteOrderStore(other.Path);
            await new LanSessionQrCreation(otherOrders, otherProvider).CreateAsync(
                new(Guid.NewGuid(), other.Prepared.BillId!, other.Prepared.BillRevision!.Value, other.Prepared.Session!.Id,
                    other.Prepared.Session.Version, 10_000m), "actor", "Actor", "shift");
            var wrong = Settle(other.Prepared) with { CashAmount = 5_000m, CashTendered = 5_000m };
            Assert.Equal(LanQrRecoveryOutcome.Conflict,
                (await otherOrders.SettleSessionQrAsync(wrong, "actor", "Actor", "shift", otherProvider)).Outcome);
            Assert.Equal(0, Count(other.Path, "orders"));
        }
        finally { TryDelete(path); }
    }
    private sealed class WrongAdapter : IPaymentProvider
    {
        public string Key => "SyntheticQr";
        public Task<PaymentProviderResult> CreateAsync(PaymentProviderRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Pending, "X"));
        public Task<PaymentProviderResult> GetStatusAsync(string providerReference, CancellationToken cancellationToken = default) =>
            Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Succeeded, providerReference));
        public Task<PaymentProviderResult> CancelAsync(string providerReference, CancellationToken cancellationToken = default) =>
            Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Cancelled, providerReference));
    }

    private static string ReceiptResult(string path)
    {
        var db = new SQLiteConnection(path);
        return db.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type=\u0027table\u0027 AND name=\u0027lan_session_qr_settlements\u0027") == 0
            ? "<no receipt table>"
            : (db.ExecuteScalar<string>("SELECT ifnull(Result,\u0027\u0027) FROM lan_session_qr_settlements LIMIT 1") ?? "<none>") + "/" + db.ExecuteScalar<int>("SELECT SessionVersion FROM lan_session_qr_settlements LIMIT 1");
    }
    private static string Attempts(string path)
    {
        var json = SessionJson(path);
        if (json is null) return "<no session>";
        var session = System.Text.Json.JsonSerializer.Deserialize<PaymentSession>(json,
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        return session is null ? "<unreadable>" : string.Join(",", session.Lines.SelectMany(line => line.Attempts).Select(item => $"{item.Status}:{item.ProviderReference}"));
    }
    private static string SessionStatus(string path) => SessionJson(path) is { } json
        ? System.Text.Json.JsonSerializer.Deserialize<PaymentSession>(json,
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!.Status.ToString()
        : "<none>";
    private static string? SessionJson(string path)
    {
        var db = new SQLiteConnection(path);
        return db.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type=\u0027table\u0027 AND name=\u0027payment_sessions\u0027") == 0
            ? null : db.ExecuteScalar<string>("SELECT SessionJson FROM payment_sessions LIMIT 1");
    }
    private static int BillState(string path) => new SQLiteConnection(path).ExecuteScalar<int>("SELECT State FROM open_bills LIMIT 1");
    private static decimal Sum(string path, string sql) => new SQLiteConnection(path).ExecuteScalar<decimal>(sql);
    private static int Count(string path, string table)
    {
        var db = new SQLiteConnection(path);
        return db.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name = ?", table) == 0
            ? 0 : db.ExecuteScalar<int>($"SELECT COUNT(*) FROM {table}");
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { }
    }
}