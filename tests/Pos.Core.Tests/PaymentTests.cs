using Pos.Core;

namespace Pos.Core.Tests;

public class PaymentTests
{
    [Fact]
    public void Wallet_method_is_removed_without_renumbering_persisted_methods()
    {
        Assert.DoesNotContain("EWallet", Enum.GetNames<PaymentMethod>());
        Assert.Equal(0, (int)PaymentMethod.Cash);
        Assert.Equal(1, (int)PaymentMethod.Card);
        Assert.Equal(2, (int)PaymentMethod.QrTransfer);
        Assert.Equal(4, (int)PaymentMethod.Combined);
        Assert.Equal(5, (int)PaymentMethod.DepositCredit);
        Assert.Equal(6, (int)PaymentMethod.ExternalOnline);
    }

    [Fact]
    public void Legacy_wallet_numeric_value_is_read_as_qr_transfer()
    {
        const string json = """{"Id":"legacy","Method":3,"Amount":10000,"Tendered":0,"Change":0,"Status":1,"ConfirmationSource":1,"ConfirmedAt":"2026-09-20T00:00:00+07:00","ConfirmedBy":"cashier"}""";
        var line = System.Text.Json.JsonSerializer.Deserialize<PaymentLine>(json);

        Assert.NotNull(line);
        Assert.Equal(PaymentMethod.QrTransfer, line.Method);
    }

    [Theory]
    [InlineData(200_000, 118_800, 81_200)]  // đưa dư
    [InlineData(118_800, 118_800, 0)]       // đưa đúng
    [InlineData(100_000, 118_800, 0)]       // đưa thiếu -> không bao giờ trả số âm
    [InlineData(0, 118_800, 0)]
    public void ChangeDue_never_goes_negative(decimal tendered, decimal total, decimal expected) =>
        Assert.Equal(expected, Payment.ChangeDue(tendered, total));

    [Theory]
    [InlineData(118_800, 118_800, true)]
    [InlineData(118_799, 118_800, false)]
    [InlineData(500_000, 118_800, true)]
    public void IsSettled_requires_covering_the_total(decimal tendered, decimal total, bool expected) =>
        Assert.Equal(expected, Payment.IsSettled(tendered, total));

    [Fact]
    public void SuggestTendered_leads_with_the_exact_amount()
    {
        var s = Payment.SuggestTendered(118_800m);
        Assert.Equal(118_800m, s[0]);
    }

    [Fact]
    public void SuggestTendered_offers_ascending_round_notes_above_the_total()
    {
        var s = Payment.SuggestTendered(118_800m);

        Assert.All(s, v => Assert.True(v >= 118_800m));
        Assert.Equal(s.OrderBy(v => v), s);
        Assert.Equal(s.Distinct(), s);
        // 120k (multiple of 10k) and 140k (multiple of 20k) are both above the total and must be offered.
        Assert.Contains(120_000m, s);
    }

    [Fact]
    public void SuggestTendered_returns_nothing_for_an_empty_bill() =>
        Assert.Empty(Payment.SuggestTendered(0m));

    [Fact]
    public void Cash_payment_snapshots_amount_tendered_and_change()
    {
        var at = DateTimeOffset.Parse("2026-09-05T10:00:00+07:00");
        var paid = PaymentSession.Create("ORD-1", 145_000m, "cashier", "Thu ngân", "shift", at)
            .AddSucceededCash(145_000m, 200_000m, at);

        var line = Assert.Single(paid.Lines);
        Assert.Equal(PaymentSessionStatus.Paid, paid.Status);
        Assert.Equal(145_000m, line.Amount);
        Assert.Equal(200_000m, line.Tendered);
        Assert.Equal(55_000m, line.Change);
    }

    [Fact]
    public void Split_cash_and_qr_only_completes_at_the_exact_total()
    {
        var at = DateTimeOffset.Parse("2026-09-05T10:00:00+07:00");
        var pending = PaymentSession.Create("ORD-2", 145_000m, "cashier", "Thu ngân", "shift", at)
            .AddPendingProvider(PaymentMethod.QrTransfer, 100_000m, "PayOS", "QR-REF", "stable-key", at);
        var attempt = pending.Lines.Single().Attempts.Single();
        var qrPaid = pending.ApplyProviderResult(attempt.Id,
            new(PaymentAttemptStatus.Succeeded, "QR-REF", "PAYOS-TX", Amount: 100_000m,
                Verification: PaymentVerificationLevel.ProviderApi), at.AddSeconds(1));
        Assert.Equal(PaymentSessionStatus.PartiallyPaid, qrPaid.Status);
        Assert.Equal(45_000m, qrPaid.Remaining);

        var paid = qrPaid.AddSucceededCash(45_000m, 50_000m, at.AddSeconds(2));
        Assert.Equal(PaymentSessionStatus.Paid, paid.Status);
        Assert.Equal(145_000m, paid.PaidAmount);
        Assert.Equal(5_000m, paid.Lines.Single(line => line.IsCash).Change);
        Assert.Equal(PaymentConfirmationSource.Provider, paid.Lines.Single(line => line.Method == PaymentMethod.QrTransfer).ConfirmationSource);
    }

    [Fact]
    public void Allocation_rejects_fractional_vnd_and_overpayment()
    {
        var session = PaymentSession.Create("ORD-3", 100_000m, "cashier", "Thu ngân", "shift");
        Assert.Throws<ArgumentOutOfRangeException>(() => session.AddSucceededCash(10_000.5m, 20_000m, DateTimeOffset.Now));
        Assert.Throws<InvalidOperationException>(() => session.AddSucceededCash(100_001m, 100_001m, DateTimeOffset.Now));
    }

    [Fact]
    public void Provider_success_is_idempotent_and_terminal_state_cannot_regress()
    {
        var at = DateTimeOffset.Parse("2026-09-05T10:00:00+07:00");
        var pending = PaymentSession.Create("ORD-QR", 100_000m, "cashier", "Thu ngân", "shift", at)
            .AddPendingProvider(PaymentMethod.QrTransfer, 100_000m, "PayOS", "QR-REF", "stable-key", at, at.AddMinutes(5));
        var attempt = Assert.Single(Assert.Single(pending.Lines).Attempts);
        Assert.Equal(PaymentSessionStatus.AwaitingPayment, pending.Status);

        var result = new PaymentProviderResult(PaymentAttemptStatus.Succeeded, "QR-REF", "BANK-TXN-1", Amount: 100_000m, Verification: PaymentVerificationLevel.ProviderApi);
        var paid = pending.ApplyProviderResult(attempt.Id, result, at.AddSeconds(10));
        var repeated = paid.ApplyProviderResult(attempt.Id, result, at.AddSeconds(20));

        Assert.Same(paid, repeated);
        Assert.Equal(PaymentSessionStatus.Paid, paid.Status);
        Assert.Equal(PaymentConfirmationSource.Provider, paid.Lines[0].ConfirmationSource);
        Assert.Throws<InvalidOperationException>(() => paid.ApplyProviderResult(attempt.Id,
            new PaymentProviderResult(PaymentAttemptStatus.Pending, "QR-REF", "BANK-TXN-1"), at.AddSeconds(30)));
    }

    [Theory]
    [InlineData("Thủ công")]
    [InlineData("VietQR")]
    [InlineData("SePay")]
    public void Unsupported_qr_provider_is_rejected(string provider)
    {
        var settings = new PaymentSettings(QrEnabled: true, SplitCashQrEnabled: false, QrProvider: provider);
        var error = Assert.Throws<InvalidOperationException>(settings.Validate);
        Assert.Contains("chỉ hỗ trợ QR PayOS", error.Message);
    }

    [Fact]
    public void Payos_attempt_cannot_be_confirmed_manually()
    {
        var at = DateTimeOffset.Parse("2026-09-05T10:00:00+07:00");
        var pending = PaymentSession.Create("ORD-QR", 100_000m, "cashier", "Thu ngân", "shift", at)
            .AddPendingProvider(PaymentMethod.QrTransfer, 100_000m, "PayOS", "QR-REF", "stable-key", at, at.AddMinutes(5));
        var attempt = pending.Lines[0].Attempts[0];

        var error = Assert.Throws<InvalidOperationException>(() =>
            pending.ConfirmAttemptManually(attempt.Id, "BANK-TXN-1", at.AddSeconds(30)));

        Assert.Contains("chỉ được xác nhận", error.Message);
        Assert.Equal(PaymentSessionStatus.AwaitingPayment, pending.Status);
    }

    [Fact]
    public void Split_payment_can_complete_cash_plus_existing_qr_attempt()
    {
        var at = DateTimeOffset.Parse("2026-09-05T10:00:00+07:00");
        var pending = PaymentSession.Create("ORD-SPLIT", 145_000m, "cashier", "Thu ngân", "shift", at)
            .AddPendingProvider(PaymentMethod.QrTransfer, 100_000m, "PayOS", "QR-REF", "qr-key", at, at.AddMinutes(5));
        var attempt = pending.Lines.Single().Attempts.Single();
        var qrPaid = pending.ApplyProviderResult(attempt.Id,
            new(PaymentAttemptStatus.Succeeded, "QR-REF", "PAYOS-TX", Amount: 100_000m,
                Verification: PaymentVerificationLevel.ProviderApi), at.AddSeconds(10));

        var paid = qrPaid.AddSucceededCash(45_000m, 50_000m, at.AddSeconds(30));

        Assert.Equal(PaymentSessionStatus.Paid, paid.Status);
        Assert.Equal(145_000m, paid.PaidAmount);
        Assert.Equal(2, paid.Lines.Count);
        Assert.Equal(100_000m, paid.Lines.Single(line => line.Method == PaymentMethod.QrTransfer).Amount);
        Assert.Equal(PaymentConfirmationSource.Provider, paid.Lines.Single(line => line.Method == PaymentMethod.QrTransfer).ConfirmationSource);
    }

    [Fact]
    public void Confirming_split_with_stale_qr_amount_would_overpay_and_is_rejected()
    {
        var at = DateTimeOffset.Parse("2026-09-05T10:00:00+07:00");
        var pending = PaymentSession.Create("ORD-SPLIT", 145_000m, "cashier", "Thu ngân", "shift", at)
            .AddPendingProvider(PaymentMethod.QrTransfer, 100_000m, "PayOS", "QR-REF", "qr-key", at);
        var attempt = pending.Lines.Single().Attempts.Single();

        var withCash = pending.AddSucceededCash(50_000m, 50_000m, at.AddSeconds(10));

        Assert.Throws<InvalidOperationException>(() => withCash.ConfirmAttemptManually(attempt.Id, "BANK-TXN-1", at.AddSeconds(30)));
    }

    [Fact]
    public void Unknown_provider_attempt_can_be_resolved_using_the_same_reference()
    {
        var at = DateTimeOffset.Parse("2026-09-05T10:00:00+07:00");
        var pending = PaymentSession.Create("ORD-UNKNOWN", 100_000m, "cashier", "Thu ngân", "shift", at)
            .AddPendingProvider(PaymentMethod.Card, 100_000m, "EDC", "EDC-REF", "edc-key", at);
        var attemptId = pending.Lines[0].Attempts[0].Id;
        var unknown = pending.ApplyProviderResult(attemptId,
            new PaymentProviderResult(PaymentAttemptStatus.Unknown, "EDC-REF"), at.AddSeconds(10));
        var paid = unknown.ApplyProviderResult(attemptId,
            new PaymentProviderResult(PaymentAttemptStatus.Succeeded, "EDC-REF", "EDC-TXN", Amount: 100_000m, Verification: PaymentVerificationLevel.ProviderApi), at.AddSeconds(20));

        Assert.Equal(PaymentLineStatus.Unknown, unknown.Lines[0].Status);
        Assert.Equal(PaymentSessionStatus.Paid, paid.Status);
    }

    [Fact]
    public void Provider_success_requires_verified_amount_and_unique_transaction_reference()
    {
        var at = DateTimeOffset.Parse("2026-09-05T10:00:00+07:00");
        var pending = PaymentSession.Create("ORD-VERIFY", 100_000m, "cashier", "Thu ngân", "shift", at)
            .AddPendingProvider(PaymentMethod.Card, 100_000m, "EDC", "EDC-REF", "key", at);
        var attemptId = pending.Lines[0].Attempts[0].Id;

        Assert.Throws<InvalidOperationException>(() => pending.ApplyProviderResult(attemptId,
            new PaymentProviderResult(PaymentAttemptStatus.Succeeded, "EDC-REF", "TXN"), at.AddSeconds(1)));
        Assert.Throws<InvalidOperationException>(() => pending.ApplyProviderResult(attemptId,
            new PaymentProviderResult(PaymentAttemptStatus.Succeeded, "EDC-REF", Amount: 100_000m), at.AddSeconds(2)));
    }

    [Fact]
    public void Provider_amount_mismatch_never_completes_payment()
    {
        var at = DateTimeOffset.Parse("2026-09-05T10:00:00+07:00");
        var pending = PaymentSession.Create("ORD-MISMATCH", 100_000m, "cashier", "Thu ngân", "shift", at)
            .AddPendingProvider(PaymentMethod.QrTransfer, 100_000m, "PayOS", "QR-REF", "key", at);
        var attemptId = pending.Lines[0].Attempts[0].Id;

        Assert.Throws<InvalidOperationException>(() => pending.ApplyProviderResult(attemptId,
            new PaymentProviderResult(PaymentAttemptStatus.Succeeded, "QR-REF", "TXN", Amount: 99_000m, Verification: PaymentVerificationLevel.ProviderApi), at.AddSeconds(5)));
        Assert.Equal(PaymentSessionStatus.AwaitingPayment, pending.Status);
    }

    [Fact]
    public void Terminal_provider_attempt_does_not_count_toward_two_successful_allocation_limit()
    {
        var at = DateTimeOffset.Parse("2026-09-05T10:00:00+07:00");
        var cashier = new UserAccount("cashier", "cashier", "CASHIER", "Thu ngân", UserRole.Cashier, "hash", AccessPolicy.CashierDefaults, true, at, at);
        var shift = new WorkSession("shift", cashier.Id, cashier.DisplayName, cashier.Role, new DateOnly(2026, 9, 5), WorkShift.Morning, 0, at);
        var first = PaymentSession.Create("ORD-RETRY", 100_000m, cashier, shift, at)
            .AddPendingProvider(PaymentMethod.QrTransfer, 100_000m, "Provider", "REF-1", "key-1", at);
        var cancelled = first.ApplyProviderResult(first.Lines[0].Attempts[0].Id,
            new PaymentProviderResult(PaymentAttemptStatus.Cancelled, "REF-1"), at.AddSeconds(1));
        var retried = cancelled.AddPendingProvider(PaymentMethod.QrTransfer, 100_000m, "Provider", "REF-2", "key-2", at.AddSeconds(2));
        var paid = retried.ApplyProviderResult(retried.Lines[^1].Attempts[0].Id,
            new PaymentProviderResult(PaymentAttemptStatus.Succeeded, "REF-2", "TXN-2", Amount: 100_000m, Verification: PaymentVerificationLevel.ProviderApi), at.AddSeconds(3));

        paid.EnsurePayableBy(cashier, shift);
        Assert.Equal(2, paid.Lines.Count);
        Assert.Single(paid.Lines, line => line.Status == PaymentLineStatus.Succeeded);
    }

    [Fact]
    public async Task Cash_drawer_wrapper_audits_failed_device_result_without_changing_it()
    {
        var events = new MemoryDrawerEvents();
        var at = DateTimeOffset.Parse("2026-09-05T10:00:00+07:00");
        var drawer = new AuditedCashDrawer(new DisabledCashDrawer(), events, () => at);

        var result = await drawer.OpenAsync("ORD-1", "cashier", "shift", CashDrawerReason.Payment);

        Assert.False(result.Success);
        var recorded = Assert.Single(events.Items);
        Assert.Equal("ORD-1", recorded.OrderCode);
        Assert.Equal(CashDrawerReason.Payment, recorded.Reason);
        Assert.False(recorded.Success);
        Assert.Equal("NOT_CONFIGURED", recorded.ResultCode);
    }

    [Fact]
    public void Checkout_snapshot_changes_when_cart_configuration_changes()
    {
        var cart = new Cart();
        cart.AddConfigured(new Product("tea", "Trà sữa", 50_000m, "Trà"),
            [new CartSelectedOption("size", "Size", "m", "M", 0m)], "ít đá");
        var before = cart.PaymentSnapshotKey();

        cart.SetNote(cart.Lines[0], "không đá");

        Assert.NotEqual(before, cart.PaymentSnapshotKey());
    }

    private sealed class MemoryDrawerEvents : ICashDrawerEventStore
    {
        public List<CashDrawerEvent> Items { get; } = [];
        public Task AppendAsync(CashDrawerEvent drawerEvent, CancellationToken cancellationToken = default)
        {
            Items.Add(drawerEvent);
            return Task.CompletedTask;
        }
        public Task<IReadOnlyList<CashDrawerEvent>> ForWorkSessionAsync(string workSessionId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CashDrawerEvent>>(Items.Where(item => item.WorkSessionId == workSessionId).ToArray());
    }
}

public class CartTests
{
    private static readonly Product Coffee = new("Cà Phê Sữa Đá", 35_000m, "Cà phê");
    private static readonly Product Cake = new("Tiramisu", 55_000m, "Bánh ngọt");

    [Fact]
    public void Adding_the_same_product_twice_bumps_quantity_instead_of_duplicating()
    {
        var cart = new Cart();
        cart.Add(Coffee);
        cart.Add(Coffee);

        Assert.Single(cart.Lines);
        Assert.Equal(2, cart.Lines[0].Quantity);
        Assert.Equal(2, cart.ItemCount);
        Assert.Equal(70_000m, cart.Subtotal);
    }

    [Fact]
    public void Decrementing_to_zero_removes_the_line()
    {
        var cart = new Cart();
        cart.Add(Coffee);
        cart.Change(cart.Lines[0], -1);

        Assert.True(cart.IsEmpty);
    }

    [Fact]
    public void Totals_run_through_the_same_vat_rules_as_every_other_screen()
    {
        var cart = new Cart();
        cart.Add(Coffee);   // 35.000
        cart.Add(Cake);     // 55.000
        cart.Add(Cake);     // 55.000

        Assert.Equal(145_000m, cart.Subtotal);
        Assert.Equal(Vat.On(145_000m), cart.Tax);
        Assert.Equal(145_000m + Vat.On(145_000m), cart.Total);
    }
}
