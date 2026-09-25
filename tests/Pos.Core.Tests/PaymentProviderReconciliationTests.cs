using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class PaymentProviderReconciliationTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"pos-payment-recon-{Guid.NewGuid():N}.db3");
    private static readonly DateTimeOffset At = DateTimeOffset.Parse("2026-09-08T10:00:00+07:00");

    [Fact]
    public async Task Payos_creation_intent_survives_restart_and_binds_only_one_verified_reference()
    {
        var store = new SqliteOrderStore(_path);
        var key = "session:qr:0:2160";
        var orderCode = PayOsPaymentProvider.CreateOrderCode(key).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var session = PaymentSession.Create("ORD-INTENT", 2160m, "cashier", "Thu ngân", "shift", At)
            .AddPendingProvider(PaymentMethod.QrTransfer, 2160m, "PayOS", orderCode, key, At,
                safeMetadata: new Dictionary<string, string> { ["creationIntent"] = "payos-order-code" });
        await store.SavePaymentSessionAsync(session);
        var restored = (await new SqliteOrderStore(_path).FindPaymentSessionAsync("ORD-INTENT"))!;
        var attempt = Assert.Single(Assert.Single(restored.Lines).Attempts);
        Assert.Equal(orderCode, attempt.ProviderReference);
        Assert.Throws<InvalidOperationException>(() => restored.AddPendingProvider(PaymentMethod.QrTransfer, 2160m,
            "PayOS", "SECOND", "second-key", At.AddSeconds(1)));
        var bound = restored.BindProviderReference(attempt.Id, "PAYOS-LINK", At.AddSeconds(2));
        Assert.Equal("PAYOS-LINK", Assert.Single(bound.Lines).Reference);
        Assert.Throws<InvalidOperationException>(() => bound.BindProviderReference(attempt.Id, "OTHER", At.AddSeconds(3)));
        await store.SavePaymentSessionAsync(bound);
        Assert.Equal("PAYOS-LINK", Assert.Single((await store.FindPaymentSessionAsync("ORD-INTENT"))!.Lines).Reference);
    }

    [Fact]
    public async Task Provider_verified_paid_session_can_be_persisted_before_atomic_order_commit()
    {
        var cart = new Cart();
        cart.Add(new Product("product", "Cà phê", 100_000m, "Đồ uống"));
        cart.AssignOrderCode("ORD-PROVIDER-COMMIT");
        var openBills = new SqliteOpenBillStore(_path);
        var captured = OpenBill.Capture("ORD-PROVIDER-COMMIT", cart);
        await openBills.SaveAsync(captured, "cashier", "shift");
        var session = PaymentSession.Create("ORD-PROVIDER-COMMIT", cart.Total, "cashier", "Thu ngân", "shift", At, cart.PaymentSnapshotKey())
            .AddPendingProvider(PaymentMethod.QrTransfer, cart.Total, "PayOS", "REF-COMMIT", "key-commit", At, At.AddMinutes(5));
        var attempt = session.Lines.Single().Attempts.Single();
        session = session.ApplyProviderResult(attempt.Id,
            new(PaymentAttemptStatus.Succeeded, "REF-COMMIT", "TX-COMMIT", Amount: cart.Total, Verification: PaymentVerificationLevel.ProviderApi), At.AddMinutes(1));
        var store = new SqliteOrderStore(_path);
        await store.SavePaymentSessionAsync(session);
        Assert.Equal(OpenBillState.PaymentInProgress, (await openBills.FindAsync(captured.Id))!.State);

        var order = Order.FromPaymentSession(cart, "ORD-PROVIDER-COMMIT", At.AddMinutes(1), session);
        await store.SavePaidAsync(order, session);

        Assert.Equal(OrderStatus.Paid, Assert.Single(await store.ByDateAsync(DateOnly.FromDateTime(At.DateTime))).Status);
        Assert.Equal(OpenBillState.Paid, (await openBills.FindAsync(captured.Id))!.State);
    }

    [Fact]
    public async Task Reconciliation_classifies_all_edges_idempotently_and_persists_reasoned_resolution()
    {
        var orders = new SqliteOrderStore(_path);
        await SaveAttempt(orders, "ORD-MATCH", "REF-MATCH", 100_000m);
        await SaveAttempt(orders, "ORD-MISSING", "REF-MISSING", 110_000m);
        await SaveAttempt(orders, "ORD-AMOUNT", "REF-AMOUNT", 120_000m);
        await SaveAttempt(orders, "ORD-DUP", "REF-DUP", 130_000m);
        var evidence = new[]
        {
            Evidence("tx-match", "REF-MATCH", 100_000m),
            Evidence("tx-amount", "REF-AMOUNT", 119_000m),
            Evidence("tx-dup-1", "REF-DUP", 130_000m),
            Evidence("tx-dup-2", "REF-DUP", 130_000m),
            Evidence("tx-unexpected", "REF-OTHER", 50_000m)
        };
        var firstStore = new SqlitePaymentReconciliationStore(_path, () => At.AddHours(1));
        var first = await firstStore.ReconcileAsync(DateOnly.FromDateTime(At.DateTime), "PayOS", evidence);
        var repeated = await firstStore.ReconcileAsync(DateOnly.FromDateTime(At.DateTime), "PayOS", evidence);

        Assert.Equal(first.RunId, repeated.RunId);
        Assert.Contains(first.Entries, x => x.Status == PaymentReconciliationStatus.Matched);
        Assert.Contains(first.Entries, x => x.Status == PaymentReconciliationStatus.Missing);
        Assert.Contains(first.Entries, x => x.Status == PaymentReconciliationStatus.AmountMismatch);
        Assert.Contains(first.Entries, x => x.Status == PaymentReconciliationStatus.Duplicate);
        Assert.Contains(first.Entries, x => x.Status == PaymentReconciliationStatus.Unexpected);
        Assert.Equal(529_000m, first.ProviderTotal);
        await Assert.ThrowsAsync<InvalidOperationException>(() => firstStore.ResolveAsync(
            first.Entries.Single(x => x.Status == PaymentReconciliationStatus.Matched).Id,
            PaymentReconciliationResolution.Investigated, "Không được xử lý dòng khớp", "accountant"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => firstStore.ResolveAsync(
            first.Entries.Single(x => x.Status == PaymentReconciliationStatus.Missing).Id,
            (PaymentReconciliationResolution)999, "Giá trị enum không hợp lệ", "accountant"));

        var missing = first.Entries.Single(x => x.Status == PaymentReconciliationStatus.Missing);
        await firstStore.ResolveAsync(missing.Id, PaymentReconciliationResolution.Investigated, "Đã kiểm tra sao kê ngân hàng", "accountant");
        var restarted = new SqlitePaymentReconciliationStore(_path, () => At.AddHours(2));
        var latest = await restarted.LatestAsync(DateOnly.FromDateTime(At.DateTime), "PayOS");
        var resolved = Assert.Single(latest!.Entries, x => x.Id == missing.Id);
        Assert.Equal(PaymentReconciliationResolution.Investigated, resolved.Resolution);
        Assert.Equal("accountant", resolved.ResolvedBy);
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.ResolveAsync(missing.Id, PaymentReconciliationResolution.Investigated, "x", "accountant"));
    }

    [Fact]
    public async Task Reconciliation_service_denies_unauthorized_access_before_provider_io()
    {
        var auth = new AuthSession(new SqliteUserStore(_path), new SqliteWorkSessionStore(_path), new Pbkdf2PasswordHasher());
        var source = new CountingSource();
        var service = new PaymentReconciliationService(new SqlitePaymentReconciliationStore(_path), new DefaultSettings(), new SourceRegistry(source), auth);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.RefreshAsync(DateOnly.FromDateTime(At.DateTime)));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.LatestAsync(DateOnly.FromDateTime(At.DateTime)));
        Assert.Equal(0, source.Calls);
    }

    [Fact]
    public async Task Reconciliation_service_rejects_evidence_from_a_different_account()
    {
        var auth = new AuthSession(new SqliteUserStore(_path), new SqliteWorkSessionStore(_path), new Pbkdf2PasswordHasher());
        Assert.True((await auth.SetupAdministratorAsync("Quản trị", "admin", "StrongPass!1")).Success);
        Assert.True((await auth.LoginAsync("admin", "StrongPass!1")).Success);
        var source = new EvidenceSource(Evidence("wrong-account-tx", "REF", 10_000m) with { AccountId = "other-account" });
        var service = new PaymentReconciliationService(new SqlitePaymentReconciliationStore(_path), new ConfiguredSettings(Settings()), new SourceRegistry(source), auth);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.RefreshAsync(DateOnly.FromDateTime(At.DateTime)));
    }

    [Fact]
    public async Task View_only_reconciliation_user_cannot_resolve_discrepancies()
    {
        var identities = new SqliteUserStore(_path);
        var passwords = new Pbkdf2PasswordHasher();
        var auth = new AuthSession(identities, new SqliteWorkSessionStore(_path), passwords);
        Assert.True((await auth.SetupAdministratorAsync("Quản trị", "admin", "StrongPass!1")).Success);
        Assert.True((await auth.LoginAsync("admin", "StrongPass!1")).Success);
        var roles = new RoleAdministration(identities, auth);
        Assert.True((await roles.SaveAsync(null, "Kế toán xem", "Chỉ xem đối soát", true,
            new HashSet<PosPermission> { PosPermission.PaymentReconciliationView })).Success);
        var role = Assert.Single(await roles.AllAsync(), item => item.Name == "Kế toán xem");
        var users = new UserAdministration(identities, identities, passwords, auth);
        Assert.True((await users.SaveAsync(null, "Kế toán", "accountant", "StrongPass!2", role.Id, true)).Success);
        auth.Logout();
        Assert.True((await auth.LoginAsync("accountant", "StrongPass!2")).Success);
        var service = new PaymentReconciliationService(new SqlitePaymentReconciliationStore(_path),
            new ConfiguredSettings(Settings()), new SourceRegistry(new CountingSource()), auth);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ResolveAsync(
            "does-not-matter", PaymentReconciliationResolution.Investigated, "Không được phép"));
    }

    [Fact]
    public async Task Reconciliation_uses_attempt_date_and_rejects_provider_evidence_outside_selected_day()
    {
        var orders = new SqliteOrderStore(_path);
        var session = PaymentSession.Create("ORD-MIDNIGHT", 10_000m, "cashier", "Thu ngân", "shift", At.AddDays(-1))
            .AddPendingProvider(PaymentMethod.QrTransfer, 10_000m, "PayOS", "REF-MIDNIGHT", "key-midnight", At, At.AddMinutes(5));
        await orders.SavePaymentSessionAsync(session);
        var store = new SqlitePaymentReconciliationStore(_path, () => At);
        var summary = await store.ReconcileAsync(DateOnly.FromDateTime(At.DateTime), "PayOS", []);

        Assert.Contains(summary.Entries, item => item.OrderCode == "ORD-MIDNIGHT" && item.Status == PaymentReconciliationStatus.Missing);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.ReconcileAsync(
            DateOnly.FromDateTime(At.DateTime), "PayOS", [Evidence("wrong-day", "REF", 10_000m) with { OccurredAt = At.AddDays(-1) }]));
    }

    private static PaymentSettings Settings() => new(QrProvider: "PayOS", ProviderApiBaseUrl: "https://api-merchant.payos.vn",
        ProviderApiTokenReference: PayOsCredentialReferences.ApiKey, ProviderBankAccountId: "client-id", ProviderMerchantAccountReference: PayOsCredentialReferences.ChecksumKey);
    private static ProviderTransactionEvidence Evidence(string id, string reference, decimal amount) => new("PayOS", id, At, amount, "VND", "in", reference, "client-id");

    private static async Task SaveAttempt(SqliteOrderStore store, string orderCode, string reference, decimal amount)
    {
        var session = PaymentSession.Create(orderCode, amount, "cashier", "Thu ngân", "shift", At)
            .AddPendingProvider(PaymentMethod.QrTransfer, amount, "PayOS", reference, $"key-{orderCode}", At, At.AddMinutes(5));
        await store.SavePaymentSessionAsync(session);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        foreach (var file in Directory.GetFiles(Path.GetDirectoryName(_path)!, Path.GetFileName(_path) + "*"))
            try { File.Delete(file); } catch { }
    }

    private sealed class CountingSource : IPaymentProviderTransactionSource
    {
        public int Calls { get; private set; }
        public string Key => "PayOS";
        public Task<IReadOnlyList<ProviderTransactionEvidence>> TransactionsAsync(DateOnly businessDate, CancellationToken cancellationToken = default) { Calls++; return Task.FromResult<IReadOnlyList<ProviderTransactionEvidence>>([]); }
        public ProviderTransactionEvidence VerifyAndParseCallback(PaymentWebhookEnvelope envelope) => throw new NotSupportedException();
    }

    private sealed class EvidenceSource(params ProviderTransactionEvidence[] evidence) : IPaymentProviderTransactionSource
    {
        public string Key => "PayOS";
        public Task<IReadOnlyList<ProviderTransactionEvidence>> TransactionsAsync(DateOnly businessDate, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ProviderTransactionEvidence>>(evidence);
        public ProviderTransactionEvidence VerifyAndParseCallback(PaymentWebhookEnvelope envelope) => throw new NotSupportedException();
    }

    private sealed class SourceRegistry(IPaymentProviderTransactionSource source) : IPaymentProviderRegistry
    {
        public IPaymentProvider? ResolveQr(PaymentSettings settings) => null;
        public IPaymentProvider? ResolveEdc(PaymentSettings settings) => null;
        public IPaymentProviderTransactionSource? ResolveReconciliation(PaymentSettings settings) => source;
    }

    private sealed class DefaultSettings : ISettingsStore
    {
        public Task<decimal> GetVatRateAsync() => Task.FromResult(0m);
        public Task SetVatRateAsync(decimal rate) => Task.CompletedTask;
    }

    private sealed class ConfiguredSettings(PaymentSettings payment) : ISettingsStore
    {
        public Task<decimal> GetVatRateAsync() => Task.FromResult(0m);
        public Task SetVatRateAsync(decimal rate) => Task.CompletedTask;
        public Task<PaymentSettings> GetPaymentSettingsAsync() => Task.FromResult(payment);
    }
}
