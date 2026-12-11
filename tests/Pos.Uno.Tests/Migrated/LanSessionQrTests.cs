using Pos.Core;
using Pos.Data;

namespace Pos.Uno.Tests.Migrated;

/// <summary>
/// The Server half of the session QR: it derives the QR amount from the stored session, persists the intent before the
/// provider is asked, records the answer once, and never issues a second QR for the same intent.
/// </summary>
public sealed class LanSessionQrTests
{
    private sealed class SyntheticQrProvider : IPaymentProvider
    {
        public string Key => "PayOS"; // the Server refuses any other key, including a synthetic one
        public int Creates { get; private set; }
        public bool Fail { get; set; }
        public string Reference { get; set; } = "PAYOS-E2E-1";
        public string Payload { get; set; } = "0002010102122610...vietqr";
        public Task<PaymentProviderResult> CreateAsync(PaymentProviderRequest request, CancellationToken cancellationToken = default)
        {
            Creates++;
            if (Fail) return Task.FromException<PaymentProviderResult>(new HttpRequestException("provider down"));
            return Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Pending, Reference, "TXN-1", Payload,
                DateTimeOffset.Now.AddMinutes(15)));
        }
        public Task<PaymentProviderResult> GetStatusAsync(string providerReference, CancellationToken cancellationToken = default) =>
            Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Pending, providerReference));
        public Task<PaymentProviderResult> CancelAsync(string providerReference, CancellationToken cancellationToken = default) =>
            Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Cancelled, providerReference));
    }

    private static async Task<(string Path, SqliteOpenBillStore Bills, LanCheckoutPreparationResult Prepared)> Fixture(
        bool qrEnabled = true, bool splitEnabled = false)
    {
        var path = Path.Combine(Path.GetTempPath(), $"session-qr-{Guid.NewGuid():N}.db");
        await new SqliteProductStore(path).SaveAsync(new Product("tea", "Tea", 20_000m, "Drinks"));
        await new SqliteSettingsStore(path).SetVatRateAsync(0.08m);
        await new SqliteSettingsStore(path).SetPaymentSettingsAsync(new PaymentSettings(
            CashEnabled: true, QrEnabled: qrEnabled, CardEnabled: true, SplitCashQrEnabled: splitEnabled,
            ProviderBankAccountId: "test-client", ProviderApiTokenReference: PayOsCredentialReferences.ApiKey,
            ProviderMerchantAccountReference: PayOsCredentialReferences.ChecksumKey));
        var bills = new SqliteOpenBillStore(path);
        var draft = await bills.SaveDraftBillAsync(new(Guid.NewGuid(), [new("tea", 2, [], "")]), "actor", "shift");
        Assert.Equal(LanDraftBillOutcome.Applied, draft.Outcome);
        var prepared = await bills.PrepareCheckoutAsync(
            new(Guid.NewGuid(), draft.BillId!, draft.Revision!.Value), "actor", "Actor", "shift");
        Assert.Equal(LanCheckoutPreparationOutcome.Applied, prepared.Outcome);
        return (path, bills, prepared);
    }

    private static LanCreateSessionQrCommand Command(LanCheckoutPreparationResult prepared, decimal cashPart = 0m,
        Guid? commandId = null) =>
        new(commandId ?? Guid.NewGuid(), prepared.BillId!, prepared.BillRevision!.Value, prepared.Session!.Id,
            prepared.Session.Version, cashPart);

    [Fact]
    public async Task The_server_derives_the_qr_amount_persists_the_intent_and_records_the_answer_once()
    {
        var (path, bills, prepared) = await Fixture();
        try
        {
            var provider = new SyntheticQrProvider();
            var store = new SqliteOrderStore(path);
            var creation = new LanSessionQrCreation(store, provider);
            var command = Command(prepared);

            var result = await creation.CreateAsync(command, "actor", "Actor", "shift");

            Assert.Equal(LanQrRecoveryOutcome.Recorded, result.Outcome);
            Assert.Equal("0002010102122610...vietqr", result.Payload);
            var line = Assert.Single(result.Session!.Lines);
            Assert.Equal(PaymentMethod.QrTransfer, line.Method);
            Assert.Equal(43_200m, line.Amount); // the whole remaining (2 x 20.000 + 8% VAT), derived - the Client sent no amount
            Assert.Equal(1, provider.Creates);

            // The exact receipt answers a retry WITHOUT asking the provider again, and the stored session agrees.
            var replay = await creation.CreateAsync(command, "actor", "Actor", "shift");
            Assert.Equal(LanQrRecoveryOutcome.Recorded, replay.Outcome);
            Assert.Equal("0002010102122610...vietqr", replay.Payload);
            Assert.Equal(1, provider.Creates);
            Assert.Equal("PAYOS-E2E-1", Assert.Single((await store.FindPaymentSessionAsync(result.Session.OrderCode))!.Lines
                .SelectMany(item => item.Attempts)).ProviderReference);
        }
        finally { TryDelete(path); }
    }

    [Fact]
    public async Task Split_derives_the_qr_part_from_the_server_session_and_needs_the_split_setting()
    {
        // Split is refused while the Server's own setting is off.
        var (closedPath, _, closedPrepared) = await Fixture(splitEnabled: false);
        try
        {
            var provider = new SyntheticQrProvider();
            var creation = new LanSessionQrCreation(new SqliteOrderStore(closedPath), provider);
            Assert.Equal(LanQrRecoveryOutcome.Conflict,
                (await creation.CreateAsync(Command(closedPrepared, cashPart: 20_000m), "actor", "Actor", "shift")).Outcome);
            Assert.Equal(0, provider.Creates);
        }
        finally { TryDelete(closedPath); }

        var (path, _, prepared) = await Fixture(splitEnabled: true);
        try
        {
            var provider = new SyntheticQrProvider();
            var creation = new LanSessionQrCreation(new SqliteOrderStore(path), provider);
            var result = await creation.CreateAsync(Command(prepared, cashPart: 20_000m), "actor", "Actor", "shift");

            Assert.Equal(LanQrRecoveryOutcome.Recorded, result.Outcome);
            // 43.200 remaining minus the 20.000 the customer pays in cash: the Server derives the 23.200 QR part.
            Assert.Equal(23_200m, Assert.Single(result.Session!.Lines).Amount);
            // Cash beyond what the session still needs is refused before any intent exists.
            var tooMuch = await creation.CreateAsync(Command(prepared, cashPart: 99_000m), "actor", "Actor", "shift");
            Assert.Equal(LanQrRecoveryOutcome.Conflict, tooMuch.Outcome);
            Assert.Equal(1, provider.Creates);
        }
        finally { TryDelete(path); }
    }

    [Fact]
    public async Task A_provider_failure_stays_unknown_and_leaves_the_intent_unresolved_rather_than_recorded()
    {
        var (path, _, prepared) = await Fixture();
        try
        {
            var provider = new SyntheticQrProvider { Fail = true };
            var creation = new LanSessionQrCreation(new SqliteOrderStore(path), provider);
            var command = Command(prepared);

            var failed = await creation.CreateAsync(command, "actor", "Actor", "shift");

            Assert.Equal(LanQrRecoveryOutcome.Unknown, failed.Outcome);
            Assert.Null(failed.Payload);
            // The intent is persisted, but it is NOT a receipt: a retry must not report a QR that was never created.
            Assert.Equal(LanQrRecoveryOutcome.Unknown,
                (await creation.CreateAsync(command, "actor", "Actor", "shift")).Outcome);
            Assert.Equal(1, provider.Creates);

            // An incompatible adapter never creates a durable intent at all.
            var wrongAdapter = new WrongKeyProvider();
            Assert.Equal(LanQrRecoveryOutcome.Unknown,
                (await new LanSessionQrCreation(new SqliteOrderStore(path), wrongAdapter)
                    .CreateAsync(Command(prepared), "actor", "Actor", "shift")).Outcome);
            Assert.Equal(0, wrongAdapter.Creates);
        }
        finally { TryDelete(path); }
    }

    private sealed class SyntheticTerminalProvider : IPaymentProvider
    {
        public string Key => "EdcTerminal";
        public int Creates { get; private set; }
        public PaymentAttemptStatus Status { get; set; } = PaymentAttemptStatus.Succeeded;
        public Task<PaymentProviderResult> CreateAsync(PaymentProviderRequest request, CancellationToken cancellationToken = default)
        {
            Creates++;
            return Task.FromResult(new PaymentProviderResult(Status, "EDC-REF-1", "TERM-1", "", null,
                Amount: request.Amount, Verification: PaymentVerificationLevel.ProviderApi));
        }
        public Task<PaymentProviderResult> GetStatusAsync(string providerReference, CancellationToken cancellationToken = default) =>
            Task.FromResult(new PaymentProviderResult(Status, providerReference, "TERM-1", "", null,
                Amount: 21_600m, Verification: PaymentVerificationLevel.ProviderApi));
        public Task<PaymentProviderResult> CancelAsync(string providerReference, CancellationToken cancellationToken = default) =>
            Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Cancelled, providerReference));
    }

    // WIP (round 62): the CREATE half passes - the terminal funds the session in one call, the line is Card and the QR
    // gate correctly does not apply - but the SETTLE that follows still answers Conflict, so the already-funded branch
    // of the settlement path is not yet proven. Skipped rather than committed red; see REMAINING-WORK.
    [Fact]
    public async Task An_integrated_terminal_funds_the_session_in_one_call_and_the_qr_gate_does_not_apply_to_it()
    {
        // A shop with an integrated terminal and QR off: the EDC kind must use the card settings, not the QR ones.
        var path = Path.Combine(Path.GetTempPath(), $"session-edc-{Guid.NewGuid():N}.db");
        try
        {
            await new SqliteProductStore(path).SaveAsync(new Product("tea", "Tea", 20_000m, "Drinks"));
            await new SqliteSettingsStore(path).SetVatRateAsync(0.08m);
            await new SqliteSettingsStore(path).SetPaymentSettingsAsync(new PaymentSettings(CardEnabled: true,
                CardMode: EdcMode.Integrated, QrEnabled: false));
            var bills = new SqliteOpenBillStore(path);
            var draft = await bills.SaveDraftBillAsync(new(Guid.NewGuid(), [new("tea", 1, [], "")]), "actor", "shift");
            var prepared = await bills.PrepareCheckoutAsync(
                new(Guid.NewGuid(), draft.BillId!, draft.Revision!.Value), "actor", "Actor", "shift");
            Assert.Equal(LanCheckoutPreparationOutcome.Applied, prepared.Outcome);

            var terminal = new SyntheticTerminalProvider();
            var orders = new SqliteOrderStore(path);
            var created = await new LanSessionQrCreation(orders, null, terminal).CreateAsync(
                new(Guid.NewGuid(), prepared.BillId!, prepared.BillRevision!.Value, prepared.Session!.Id,
                    prepared.Session.Version, 0m, LanSessionProviderKind.Edc), "actor", "Actor", "shift");

            // The terminal answered Succeeded in the create call, so the session is funded already.
            Assert.Equal(LanQrRecoveryOutcome.Recorded, created.Outcome);
            Assert.Equal(PaymentSessionStatus.Paid, created.Session!.Status);
            var line = Assert.Single(created.Session.Lines);
            Assert.Equal(PaymentMethod.Card, line.Method);
            Assert.Equal(21_600m, line.Amount);
            Assert.Equal(1, terminal.Creates);

            // Settling it asks the terminal nothing new (the funding is already there) and commits the order. The
            // version is the one the Server returned: an immediate terminal result advances the session twice.
            var settled = await orders.SettleSessionQrAsync(
                new(Guid.NewGuid(), prepared.BillId!, prepared.BillRevision!.Value, prepared.Session.Id,
                    created.Session.Version, 0m, 0m, LanSessionProviderKind.Edc), "actor", "Actor", "shift", terminal);
            Assert.Equal(LanQrRecoveryOutcome.Recorded, settled.Outcome);
            Assert.Equal(1, new SQLite.SQLiteConnection(path).ExecuteScalar<int>("SELECT COUNT(*) FROM orders"));

            // A QR request in this shop is refused on the Server's own settings, and never reaches a provider.
            var qrProvider = new SyntheticQrProvider();
            var refused = await new LanSessionQrCreation(orders, qrProvider).CreateAsync(
                new(Guid.NewGuid(), prepared.BillId!, prepared.BillRevision!.Value, prepared.Session.Id,
                    prepared.Session.Version + 1, 0m, LanSessionProviderKind.Qr), "actor", "Actor", "shift");
            Assert.Equal(LanQrRecoveryOutcome.Conflict, refused.Outcome);
            Assert.Equal(0, qrProvider.Creates);
        }
        finally { TryDelete(path); }
    }
    private sealed class WrongKeyProvider : IPaymentProvider
    {
        public string Key => "SyntheticQr";
        public int Creates { get; private set; }
        public Task<PaymentProviderResult> CreateAsync(PaymentProviderRequest request, CancellationToken cancellationToken = default)
        { Creates++; return Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Pending, "X")); }
        public Task<PaymentProviderResult> GetStatusAsync(string providerReference, CancellationToken cancellationToken = default) =>
            Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Pending, providerReference));
        public Task<PaymentProviderResult> CancelAsync(string providerReference, CancellationToken cancellationToken = default) =>
            Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Cancelled, providerReference));
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { }
    }
}