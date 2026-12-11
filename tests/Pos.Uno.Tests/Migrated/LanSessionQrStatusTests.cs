using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.Uno.Tests.Migrated;

public sealed class LanSessionQrStatusTests
{
    private sealed class Provider(string key = "PayOS") : IPaymentProvider
    {
        public string Key => key;
        public int Creates, Queries;
        public decimal Amount;
        public bool Unavailable;
        public string Reference = "REF";
        public PaymentAttemptStatus Status = PaymentAttemptStatus.Succeeded;
        public PaymentVerificationLevel Verification = PaymentVerificationLevel.ProviderApi;
        public Func<Task>? DuringQuery;
        public Task<PaymentProviderResult> CreateAsync(PaymentProviderRequest request, CancellationToken cancellationToken = default)
        {
            Creates++; Amount = request.Amount;
            return Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Pending, "REF", QrPayload: "qr"));
        }
        public async Task<PaymentProviderResult> GetStatusAsync(string reference, CancellationToken cancellationToken = default)
        {
            Queries++;
            if (Unavailable) throw new HttpRequestException("unavailable");
            if (DuringQuery is not null) await DuringQuery();
            return new(Status, Reference, "TXN", Amount: Amount, Verification: Verification);
        }
        public Task<PaymentProviderResult> CancelAsync(string reference, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Status must never cancel");
    }

    private sealed record Fixture(string Path, SqliteOrderStore Store, Provider Provider,
        LanSessionQrCreation Service, LanSessionQrStatusCommand Command, LanCreateSessionQrCommand Create) : IDisposable
    {
        public void Dispose() { try { File.Delete(Path); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        public static async Task<Fixture> New(decimal cash = 0m, LanSessionProviderKind kind = LanSessionProviderKind.Qr)
        {
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"qr-status-{Guid.NewGuid():N}.db");
            await new SqliteProductStore(path).SaveAsync(new Product("tea", "Tea", 20_000m, "Drinks"));
            await new SqliteSettingsStore(path).SetPaymentSettingsAsync(new PaymentSettings(QrEnabled: true,
                CardEnabled: true, CardMode: EdcMode.Integrated, SplitCashQrEnabled: true,
                ProviderBankAccountId: "fixture", ProviderApiTokenReference: PayOsCredentialReferences.ApiKey,
                ProviderMerchantAccountReference: PayOsCredentialReferences.ChecksumKey));
            var bills = new SqliteOpenBillStore(path);
            var draft = await bills.SaveDraftBillAsync(new(Guid.NewGuid(), [new("tea", 1, [], "")]), "actor", "shift");
            var prepared = await bills.PrepareCheckoutAsync(new(Guid.NewGuid(), draft.BillId!, draft.Revision!.Value),
                "actor", "Actor", "shift");
            var create = new LanCreateSessionQrCommand(Guid.NewGuid(), prepared.BillId!, prepared.BillRevision!.Value,
                prepared.Session!.Id, prepared.Session.Version, cash, kind);
            var store = new SqliteOrderStore(path);
            var provider = new Provider(kind == LanSessionProviderKind.Edc ? "Terminal" : "PayOS");
            var service = new LanSessionQrCreation(store, kind == LanSessionProviderKind.Qr ? provider : null,
                kind == LanSessionProviderKind.Edc ? provider : null);
            var created = await service.CreateAsync(create, "actor", "Actor", "shift");
            Assert.Equal(LanQrRecoveryOutcome.Recorded, created.Outcome);
            return new(path, store, provider, service, new(Guid.NewGuid(), create.BillId, create.ExpectedBillRevision,
                create.SessionId, created.Session!.Version, kind), create);
        }
        public int Count(string table)
        {
            using var connection = new SQLiteConnection(Path);
            return connection.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=?", table) == 0
                ? 0 : connection.ExecuteScalar<int>($"SELECT COUNT(*) FROM {table}");
        }
        public void NoCommit()
        {
            Assert.Equal(0, Count("orders")); Assert.Equal(0, Count("cash_movements"));
            using var connection = new SQLiteConnection(Path);
            Assert.Equal((int)OpenBillState.PaymentInProgress, connection.ExecuteScalar<int>("SELECT State FROM open_bills LIMIT 1"));
        }
    }

    [Theory]
    [InlineData(0, LanSessionProviderKind.Qr)]
    [InlineData(10000, LanSessionProviderKind.Qr)]
    [InlineData(0, LanSessionProviderKind.Edc)]
    public async Task Refresh_funds_only_provider_portion_and_exact_receipts_replay_across_restart_without_queries(
        int cash, LanSessionProviderKind kind)
    {
        using var f = await Fixture.New(cash, kind);
        var result = await f.Service.RefreshAsync(f.Command, "actor", "shift");
        Assert.Equal(LanQrRecoveryOutcome.Recorded, result.Outcome);
        Assert.Equal(cash == 0 ? PaymentSessionStatus.Paid : PaymentSessionStatus.PartiallyPaid, result.Session!.Status);
        Assert.Equal(cash, result.Session.Remaining);
        Assert.DoesNotContain(result.Session.Lines, line => line.Method == PaymentMethod.Cash);
        f.NoCommit();
        var restarted = new SqliteOrderStore(f.Path);
        Assert.NotNull(await restarted.FindSessionQrStatusAsync(f.Command, "actor", "shift"));
        Assert.Null(await restarted.FindSessionQrStatusAsync(f.Command, "other", "shift"));
        Assert.Null(await restarted.FindSessionQrStatusAsync(f.Command with { ExpectedSessionVersion = 999 }, "actor", "shift"));
        Assert.Equal(LanQrRecoveryOutcome.Recorded,
            (await restarted.RefreshSessionQrAsync(f.Command, "actor", "shift", f.Provider)).Outcome);
        Assert.Equal(1, f.Provider.Queries); Assert.Equal(1, f.Provider.Creates);
        // A newly requested observation of final funding is read-only too.
        var next = f.Command with { CommandId = Guid.NewGuid(), ExpectedSessionVersion = result.Session.Version };
        Assert.Equal(LanQrRecoveryOutcome.Recorded, (await f.Service.RefreshAsync(next, "actor", "shift")).Outcome);
        Assert.Equal(1, f.Provider.Queries); f.NoCommit();
        if (cash > 0)
        {
            var settled = await f.Store.SettleSessionQrAsync(new(Guid.NewGuid(), next.BillId, next.ExpectedBillRevision,
                next.SessionId, next.ExpectedSessionVersion, cash, cash), "actor", "Actor", "shift", f.Provider);
            Assert.Equal(LanQrRecoveryOutcome.Recorded, settled.Outcome);
            Assert.Equal(1, f.Count("orders"));
        }
    }

    [Fact]
    public async Task Invalid_identity_kind_bill_and_CAS_never_query_provider()
    {
        using var f = await Fixture.New();
        foreach (var command in new[]
        {
            f.Command with { CommandId = Guid.Empty }, f.Command with { SessionId = "bad" },
            f.Command with { Kind = (LanSessionProviderKind)99 }, f.Command with { BillId = "other" },
            f.Command with { ExpectedBillRevision = f.Command.ExpectedBillRevision + 1 },
            f.Command with { ExpectedSessionVersion = f.Command.ExpectedSessionVersion + 1 },
            f.Command with { Kind = LanSessionProviderKind.Edc }
        }) Assert.Equal(LanQrRecoveryOutcome.Conflict,
            (await f.Store.RefreshSessionQrAsync(command, "actor", "shift", f.Provider)).Outcome);
        Assert.Equal(LanQrRecoveryOutcome.Conflict, (await f.Service.RefreshAsync(f.Command, "other", "shift")).Outcome);
        Assert.Equal(LanQrRecoveryOutcome.Conflict, (await f.Service.RefreshAsync(f.Command, "actor", "other")).Outcome);
        Assert.Equal(0, f.Provider.Queries); f.NoCommit();
    }

    [Theory]
    [InlineData("reference")]
    [InlineData("amount")]
    [InlineData("unverified")]
    public async Task Untrusted_provider_evidence_is_not_funding(string fault)
    {
        using var f = await Fixture.New();
        if (fault == "reference") f.Provider.Reference = "wrong";
        if (fault == "amount") f.Provider.Amount++;
        if (fault == "unverified") f.Provider.Verification = PaymentVerificationLevel.Unverified;
        Assert.Equal(LanQrRecoveryOutcome.Conflict, (await f.Service.RefreshAsync(f.Command, "actor", "shift")).Outcome);
        Assert.Null(await f.Service.FindStatusAsync(f.Command, "actor", "shift"));
        Assert.Equal(PaymentSessionStatus.AwaitingPayment, (await f.Store.FindPaymentSessionAsync(
            (await f.Service.FindAsync(f.Create, "actor", "shift"))!.Session!.OrderCode))!.Status);
        f.NoCommit();
    }

    [Fact]
    public async Task Outage_is_unknown_keeps_intent_and_same_command_retry_observes_without_create()
    {
        using var f = await Fixture.New();
        f.Provider.Unavailable = true;
        Assert.Equal(LanQrRecoveryOutcome.Unknown, (await f.Service.RefreshAsync(f.Command, "actor", "shift")).Outcome);
        Assert.Null(await f.Service.FindStatusAsync(f.Command, "actor", "shift"));
        Assert.NotNull(await f.Service.FindAsync(f.Create, "actor", "shift"));
        f.Provider.Unavailable = false;
        Assert.Equal(LanQrRecoveryOutcome.Recorded, (await f.Service.RefreshAsync(f.Command, "actor", "shift")).Outcome);
        Assert.Equal(1, f.Provider.Creates); f.NoCommit();
    }

    [Fact]
    public async Task CAS_changed_during_provider_query_does_not_apply_stale_observation()
    {
        using var f = await Fixture.New();
        f.Provider.DuringQuery = async () =>
        {
            var current = (await f.Service.FindAsync(f.Create, "actor", "shift"))!.Session!;
            var attempt = current.Lines.Single().Attempts.Single();
            var concurrent = current.ApplyProviderResult(attempt.Id,
                new(PaymentAttemptStatus.Pending, attempt.ProviderReference), DateTimeOffset.Now);
            await f.Store.SavePaymentSessionAsync(concurrent);
        };
        Assert.Equal(LanQrRecoveryOutcome.Conflict, (await f.Service.RefreshAsync(f.Command, "actor", "shift")).Outcome);
        Assert.Null(await f.Service.FindStatusAsync(f.Command, "actor", "shift")); f.NoCommit();
    }
}