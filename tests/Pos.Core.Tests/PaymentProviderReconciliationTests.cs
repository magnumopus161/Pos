using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class PaymentProviderReconciliationTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"pos-payment-recon-{Guid.NewGuid():N}.db3");
    private static readonly DateTimeOffset At = DateTimeOffset.Parse("2026-09-08T10:00:00+07:00");

    [Fact]
    public async Task Sepay_create_and_poll_only_succeeds_for_one_exact_verified_inbound_transaction()
    {
        var secrets = new DictionarySecrets(new() { ["TOKEN_REF"] = "top-secret-token", ["ACCOUNT_REF"] = "0123456789", ["WEBHOOK_REF"] = "webhook-secret" });
        var handler = new StubHandler(request =>
        {
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Equal("top-secret-token", request.Headers.Authorization?.Parameter);
            var q = QueryValue(request.RequestUri!, "q");
            return JsonResponse(new
            {
                status = "success",
                data = new[] { new { id = "provider-tx-1", transaction_date = At.ToString("O"), amount_in = 125000, transfer_type = "in", transaction_content = $"THANH TOAN {q}", bank_account_id = "bank-uuid-1", bank_brand_name = "VCB" } },
                meta = new { pagination = new { has_more = false } }
            });
        });
        var provider = new SePayPaymentProvider(Settings(), new HttpClient(handler), secrets, () => At);

        var created = await provider.CreateAsync(new("ORD-260908-001", 125_000m, "VND", "stable-key"));
        var result = await provider.GetStatusAsync(created.ProviderReference);

        Assert.Equal(PaymentAttemptStatus.Pending, created.Status);
        Assert.StartsWith("https://qr.sepay.vn/img?", created.QrPayload);
        Assert.DoesNotContain("0123456789", JsonSerializer.Serialize(created.SafeMetadata));
        Assert.Equal(PaymentAttemptStatus.Succeeded, result.Status);
        Assert.Equal(PaymentVerificationLevel.ProviderApi, result.Verification);
        Assert.Equal("provider-tx-1", result.ProviderTransactionId);
        Assert.Equal(125_000m, result.Amount);
    }

    [Fact]
    public async Task Sepay_timeout_or_duplicate_evidence_never_reports_success()
    {
        var secrets = Secrets();
        var unavailable = new SePayPaymentProvider(Settings(), new HttpClient(new StubHandler(_ => throw new HttpRequestException("token=must-not-leak"))), secrets, () => At);
        var unknown = await unavailable.GetStatusAsync("POSORD260908001ABCDEF12");
        Assert.Equal(PaymentAttemptStatus.Unknown, unknown.Status);
        Assert.Equal("PROVIDER_UNAVAILABLE", unknown.FailureCode);
        Assert.DoesNotContain("must-not-leak", unknown.FailureMessage);

        var duplicate = new SePayPaymentProvider(Settings(), new HttpClient(new StubHandler(request =>
        {
            var q = QueryValue(request.RequestUri!, "q");
            return JsonResponse(new
            {
                status = "success",
                data = new[]
                {
                    new { id = "tx-1", transaction_date = At.ToString("O"), amount_in = 100000, transfer_type = "in", transaction_content = q, bank_account_id = "bank-uuid-1" },
                    new { id = "tx-2", transaction_date = At.ToString("O"), amount_in = 100000, transfer_type = "in", transaction_content = q, bank_account_id = "bank-uuid-1" }
                },
                meta = new { pagination = new { has_more = false } }
            });
        })), secrets, () => At);
        var duplicated = await duplicate.GetStatusAsync("POSORD260908001ABCDEF12");
        Assert.Equal(PaymentAttemptStatus.Unknown, duplicated.Status);
        Assert.Equal("DUPLICATE_MATCH", duplicated.FailureCode);
    }

    [Fact]
    public async Task Sepay_callback_requires_fresh_valid_hmac_and_configured_inbound_account()
    {
        var provider = new SePayPaymentProvider(Settings(), new HttpClient(new StubHandler(_ => throw new NotSupportedException())), Secrets(), () => At);
        var raw = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            id = "callback-tx-1", transactionDate = At.ToString("O"), transferAmount = 100000,
            transferType = "in", content = "THANH TOAN POSORD260908001ABCDEF12", accountNumber = "0123456789", gateway = "VCB"
        }));
        var timestamp = At.ToUnixTimeSeconds();
        var signature = Sign("webhook-secret", timestamp, raw);

        var evidence = provider.VerifyAndParseCallback(new("SePay", timestamp, signature, raw));
        var replay = provider.VerifyAndParseCallback(new("SePay", timestamp, signature, raw));
        Assert.Equal(JsonSerializer.Serialize(evidence), JsonSerializer.Serialize(replay)); // stable transaction ID and evidence are the idempotency anchor
        Assert.Equal("callback-tx-1", evidence.TransactionId);
        Assert.Equal("POSORD260908001ABCDEF12", evidence.ReferenceToken);
        Assert.Equal("SignedWebhook", evidence.SafeMetadata["verification"]);
        Assert.Throws<UnauthorizedAccessException>(() => provider.VerifyAndParseCallback(new("SePay", timestamp, new string('0', 64), raw)));
        Assert.Throws<InvalidOperationException>(() => provider.VerifyAndParseCallback(new("SePay", timestamp - 301, signature, raw)));
        var malformed = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            id = "bad-time", transactionDate = "not-a-time", transferAmount = 100000,
            transferType = "in", content = "POSORD260908001ABCDEF12", accountNumber = "0123456789"
        }));
        Assert.Throws<JsonException>(() => provider.VerifyAndParseCallback(
            new("SePay", timestamp, Sign("webhook-secret", timestamp, malformed), malformed)));

        var cart = new Cart();
        cart.SetVatRate(0m);
        cart.Add(new Product("callback-product", "Trà", 100_000m, "Đồ uống"));
        var orderCode = "ORD-CALLBACK";
        var session = PaymentSession.Create(orderCode, cart.Total, "cashier", "Thu ngân", "shift", At, cart.PaymentSnapshotKey())
            .AddPendingProvider(PaymentMethod.QrTransfer, cart.Total, "SePay", "POSORD260908001ABCDEF12", "callback-key", At, At.AddMinutes(5));
        var orders = new SqliteOrderStore(_path);
        await orders.SavePaymentSessionAsync(session);
        var processor = new PaymentWebhookProcessor(new SqlitePaymentReconciliationStore(_path, () => At), new ConfiguredSettings(Settings()), new SourceRegistry(provider));
        var applied = await processor.ProcessAsync(new("SePay", timestamp, signature, raw));
        var replayed = await processor.ProcessAsync(new("SePay", timestamp, signature, raw));
        Assert.Equal(PaymentSessionStatus.Paid, applied!.Status);
        Assert.Equal(applied.Version, replayed!.Version);
        Assert.Equal(PaymentVerificationLevel.SignedWebhook, replayed.Lines.Single().Attempts.Single().Verification);
        var order = Order.FromPaymentSession(cart, orderCode, At.AddMinutes(1), replayed);
        await orders.SavePaidAsync(order, replayed);
        Assert.Single(await orders.ByDateAsync(DateOnly.FromDateTime(At.DateTime)));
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
            .AddPendingProvider(PaymentMethod.QrTransfer, cart.Total, "SePay", "REF-COMMIT", "key-commit", At, At.AddMinutes(5));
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
        var first = await firstStore.ReconcileAsync(DateOnly.FromDateTime(At.DateTime), "SePay", evidence);
        var repeated = await firstStore.ReconcileAsync(DateOnly.FromDateTime(At.DateTime), "SePay", evidence);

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
        var latest = await restarted.LatestAsync(DateOnly.FromDateTime(At.DateTime), "SePay");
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
            .AddPendingProvider(PaymentMethod.QrTransfer, 10_000m, "SePay", "REF-MIDNIGHT", "key-midnight", At, At.AddMinutes(5));
        await orders.SavePaymentSessionAsync(session);
        var store = new SqlitePaymentReconciliationStore(_path, () => At);
        var summary = await store.ReconcileAsync(DateOnly.FromDateTime(At.DateTime), "SePay", []);

        Assert.Contains(summary.Entries, item => item.OrderCode == "ORD-MIDNIGHT" && item.Status == PaymentReconciliationStatus.Missing);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.ReconcileAsync(
            DateOnly.FromDateTime(At.DateTime), "SePay", [Evidence("wrong-day", "REF", 10_000m) with { OccurredAt = At.AddDays(-1) }]));
    }

    [Fact]
    public async Task Signed_amount_mismatch_remains_durable_reconciliation_evidence()
    {
        var orders = new SqliteOrderStore(_path);
        await SaveAttempt(orders, "ORD-CALLBACK-MISMATCH", "POSCALLBACKMISMATCH12345678", 100_000m);
        var raw = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            id = "callback-mismatch", transactionDate = At.ToString("O"), transferAmount = 90_000,
            transferType = "in", content = "POSCALLBACKMISMATCH12345678", accountNumber = "0123456789"
        }));
        var timestamp = At.ToUnixTimeSeconds();
        var processor = new PaymentWebhookProcessor(new SqlitePaymentReconciliationStore(_path, () => At),
            new ConfiguredSettings(Settings()), new SourceRegistry(new SePayPaymentProvider(Settings(),
                new HttpClient(new StubHandler(_ => throw new NotSupportedException())), Secrets(), () => At)));

        await Assert.ThrowsAsync<InvalidOperationException>(() => processor.ProcessAsync(
            new("SePay", timestamp, Sign("webhook-secret", timestamp, raw), raw)));
        var summary = await new SqlitePaymentReconciliationStore(_path, () => At)
            .ReconcileAsync(DateOnly.FromDateTime(At.DateTime), "SePay", []);
        Assert.Contains(summary.Entries, item => item.Status == PaymentReconciliationStatus.AmountMismatch
            && item.ProviderTransactionIds.Contains("callback-mismatch"));
    }

    [Fact]
    public async Task Sepay_rejects_untrusted_configuration_and_bounds_generated_reference()
    {
        var store = new SqliteSettingsStore(_path);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SetPaymentSettingsAsync(
            Settings() with { ProviderApiBaseUrl = "https://attacker.example/api" }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SetPaymentSettingsAsync(
            Settings() with { ProviderApiTokenReference = "bad-reference" }));
        var provider = new SePayPaymentProvider(Settings(), new HttpClient(new StubHandler(_ => throw new NotSupportedException())), Secrets(), () => At);
        var created = await provider.CreateAsync(new(new string('Đ', 100) + new string('A', 100), 10_000m, "VND", "long-key"));
        Assert.InRange(created.ProviderReference.Length, 11, 64);
        Assert.Matches("^POS[A-Z0-9]{8,64}$", created.ProviderReference);
    }

    [Fact]
    public async Task Sepay_settings_persist_references_but_not_secret_values()
    {
        var store = new SqliteSettingsStore(_path);
        var settings = Settings();
        await store.SetPaymentSettingsAsync(settings);
        var loaded = await new SqliteSettingsStore(_path).GetPaymentSettingsAsync();

        Assert.Equal("TOKEN_REF", loaded.ProviderApiTokenReference);
        Assert.Equal("ACCOUNT_REF", loaded.ProviderMerchantAccountReference);
        await using var file = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var copy = new MemoryStream();
        await file.CopyToAsync(copy);
        var databaseText = Encoding.UTF8.GetString(copy.ToArray());
        Assert.DoesNotContain("top-secret-token", databaseText);
        Assert.DoesNotContain("webhook-secret", databaseText);
    }

    private static PaymentSettings Settings() => new(QrProvider: "SePay", ProviderApiBaseUrl: "https://userapi.sepay.vn",
        ProviderApiTokenReference: "TOKEN_REF", ProviderBankAccountId: "bank-uuid-1", ProviderMerchantAccountReference: "ACCOUNT_REF",
        ProviderBankCode: "VCB", ProviderWebhookSecretReference: "WEBHOOK_REF");
    private static DictionarySecrets Secrets() => new(new() { ["TOKEN_REF"] = "top-secret-token", ["ACCOUNT_REF"] = "0123456789", ["WEBHOOK_REF"] = "webhook-secret" });
    private static ProviderTransactionEvidence Evidence(string id, string reference, decimal amount) => new("SePay", id, At, amount, "VND", "in", reference, "bank-uuid-1");

    private static async Task SaveAttempt(SqliteOrderStore store, string orderCode, string reference, decimal amount)
    {
        var session = PaymentSession.Create(orderCode, amount, "cashier", "Thu ngân", "shift", At)
            .AddPendingProvider(PaymentMethod.QrTransfer, amount, "SePay", reference, $"key-{orderCode}", At, At.AddMinutes(5));
        await store.SavePaymentSessionAsync(session);
    }

    private static string Sign(string secret, long timestamp, byte[] raw)
    {
        var input = Encoding.UTF8.GetBytes($"{timestamp}.").Concat(raw).ToArray();
        return Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), input)).ToLowerInvariant();
    }

    private static string QueryValue(Uri uri, string key)
    {
        foreach (var pair in uri.Query.TrimStart('?').Split('&'))
        {
            var parts = pair.Split('=', 2);
            if (parts[0] == key) return Uri.UnescapeDataString(parts.Length == 2 ? parts[1] : "");
        }
        return "";
    }

    private static HttpResponseMessage JsonResponse(object value) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json")
    };

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        foreach (var file in Directory.GetFiles(Path.GetDirectoryName(_path)!, Path.GetFileName(_path) + "*"))
            try { File.Delete(file); } catch { }
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(respond(request));
    }

    private sealed class DictionarySecrets(Dictionary<string, string> values) : IPaymentSecretResolver
    {
        public string Resolve(string reference) => values.TryGetValue(reference, out var value) ? value : throw new InvalidOperationException();
    }

    private sealed class CountingSource : IPaymentProviderTransactionSource
    {
        public int Calls { get; private set; }
        public string Key => "SePay";
        public Task<IReadOnlyList<ProviderTransactionEvidence>> TransactionsAsync(DateOnly businessDate, CancellationToken cancellationToken = default) { Calls++; return Task.FromResult<IReadOnlyList<ProviderTransactionEvidence>>([]); }
        public ProviderTransactionEvidence VerifyAndParseCallback(PaymentWebhookEnvelope envelope) => throw new NotSupportedException();
    }

    private sealed class EvidenceSource(params ProviderTransactionEvidence[] evidence) : IPaymentProviderTransactionSource
    {
        public string Key => "SePay";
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
