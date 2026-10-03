using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class LanQrProviderFaultTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Provider_signature_or_configuration_fault_preserves_original_preparation_and_query_retry(
        bool recovery, bool signature)
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-qr-provider-fault-{Guid.NewGuid():N}.db");
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new("area", "Test"));
        await tables.SaveTableAsync(new("table", "area", "Test"));
        await new SqliteProductStore(path).SaveAsync(new("tea", "Tea", 20000m, "Tea"));
        var revision = (await tables.TablesAsync()).Single().UpdatedAt!.Value.ToString("O");
        var bills = new SqliteOpenBillStore(path);
        var created = await bills.CreatePlainBillAsync(new(Guid.NewGuid(), "table", revision, [new("tea", 1)]), "cashier", "shift");
        var locked = await bills.LockAsync(new(Guid.NewGuid(), created.BillId!, created.Revision!.Value), "cashier", "shift");
        await new SqliteSettingsStore(path).SetPaymentSettingsAsync(new(QrEnabled: true,
            ProviderBankAccountId: "synthetic-client", ProviderApiTokenReference: PayOsCredentialReferences.ApiKey,
            ProviderMerchantAccountReference: PayOsCredentialReferences.ChecksumKey));
        var intent = new LanCreateQrPaymentCommand(Guid.NewGuid(), created.BillId!, locked.Revision!.Value);
        var orders = new SqliteOrderStore(path);
        var provider = new FaultProvider(signature);
        var creator = new LanQrPaymentCreation(orders, orders, provider);
        if (recovery) await orders.PrepareQrAsync(intent, "cashier", "Cashier", "shift");
        var result = recovery
            ? await new LanQrPaymentRecovery(orders, orders, provider).RecoverAsync(intent, "cashier", "shift")
            : await creator.CreateAsync(intent, "cashier", "Cashier", "shift");
        Assert.Equal(LanQrRecoveryOutcome.Unknown, result.Outcome);
        Assert.Null(result.Session);
        var receipt = (await orders.FindQrPreparationAsync(intent, "cashier", "shift"))!;
        Assert.NotNull(receipt.Preparation);
        Assert.Null(await orders.FindQrSettlementAsync(intent, "cashier", "shift"));
        Assert.Empty(await orders.ByDateAsync(DateOnly.FromDateTime(DateTime.Today)));
        Assert.Equal(OpenBillState.PaymentInProgress, (await bills.FindAsync(intent.BillId))!.State);
        provider.Throw = false;
        // Replay creation is always query-only, even after signature/configuration rejection.
        var retry = await creator.CreateAsync(intent, "cashier", "Cashier", "shift");
        Assert.Equal(LanQrRecoveryOutcome.Recorded, retry.Outcome);
        Assert.Equal(recovery ? 0 : 1, provider.Creates);
        Assert.All(provider.References, reference => Assert.Equal(receipt.Preparation!.QueryReference, reference));
        Assert.Empty(await orders.ByDateAsync(DateOnly.FromDateTime(DateTime.Today)));
        Assert.Null(await orders.FindQrSettlementAsync(intent, "cashier", "shift"));
    }

    [Fact]
    public async Task Recovery_caller_cancellation_propagates_before_any_store_access()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var path = Path.Combine(Path.GetTempPath(), $"lan-qr-cancel-{Guid.NewGuid():N}.db");
        var orders = new SqliteOrderStore(path);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new LanQrPaymentRecovery(orders, orders, new FaultProvider(true))
            .RecoverAsync(new(Guid.NewGuid(), "bill", 1), "cashier", "shift", cancellation.Token));
    }

    private sealed class FaultProvider(bool signature) : IPaymentProvider
    {
        public string Key => "PayOS";
        public bool Throw { get; set; } = true;
        public int Creates { get; private set; }
        public List<string> References { get; } = [];
        private PaymentProviderResult Result()
        {
            if (Throw) throw signature ? new UnauthorizedAccessException("synthetic invalid provider signature")
                : new InvalidOperationException("synthetic provider configuration rejection");
            return new(PaymentAttemptStatus.Pending, "link", Amount: 21600m, Verification: PaymentVerificationLevel.ProviderApi);
        }
        public Task<PaymentProviderResult> CreateAsync(PaymentProviderRequest request, CancellationToken cancellationToken = default)
        { Creates++; return Task.FromResult(Result()); }
        public Task<PaymentProviderResult> GetStatusAsync(string reference, CancellationToken cancellationToken = default)
        { References.Add(reference); return Task.FromResult(Result()); }
        public Task<PaymentProviderResult> CancelAsync(string reference, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Never cancel during unknown recovery");
    }
}
