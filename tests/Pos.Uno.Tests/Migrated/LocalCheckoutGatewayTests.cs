using Pos.Uno.Presentation;
using Pos.Uno.Services;
using Pos.Core;

namespace Pos.Uno.Tests.Migrated;

public sealed class LocalCheckoutGatewayTests
{
    private static Cart Cart(decimal price = 35_000m)
    {
        var cart = new Cart();
        cart.Add(new Product("coffee", "Cà phê sữa", price, "Cà phê"));
        return cart;
    }

    private sealed class Fixture
    {
        public SessionOrderStore Orders { get; } = new();
        public PrinterFake Printer { get; } = new();
        public SettingsFake Settings { get; } = new();
        public FakeQrProvider Qr { get; } = new();
        public FakeSession Session { get; } = new();
        public TableStore Tables { get; } = new();
        public UnoLocalCheckoutGateway Gateway { get; }

        public Fixture(bool qr = false)
        {
            Settings.Payment = new PaymentSettings(QrEnabled: qr);
            var services = new TestServices(Printer, qr ? new LocalPaymentProviderRegistry(_ => Qr) : new LocalPaymentProviderRegistry(), Tables);
            Gateway = new UnoLocalCheckoutGateway(Orders, Settings, Session, services);
        }
    }

    [Fact]
    public async Task Open_creates_the_session_from_the_cart_and_a_cash_commit_pays_exactly_once()
    {
        var fixture = new Fixture();
        var cart = Cart();
        var opened = await fixture.Gateway.OpenAsync(cart);

        Assert.False(opened.Recovered);
        Assert.Equal("ORD-NEXT", opened.OrderCode);
        Assert.Equal(cart.Total, opened.Session.Total);
        Assert.False(opened.Capabilities.QrAvailable);

        var request = new CheckoutConfirmRequest(opened.OrderCode, CheckoutTender.Cash, cart.Total + 5_000m, 0m, 0m, "", " ghi chú ");
        var paid = await fixture.Gateway.CommitAsync(cart, request);
        var again = await fixture.Gateway.CommitAsync(cart, request);

        var saved = Assert.Single(fixture.Orders.Paid);
        Assert.Equal(paid.OrderCode, saved.Code);
        Assert.Equal("ghi chú", saved.Note);
        Assert.Equal(PaymentSessionStatus.Paid, paid.Session.Status);
        Assert.Equal(again.OrderCode, paid.OrderCode);
        Assert.Single(fixture.Orders.Paid);
    }

    [Fact]
    public async Task Underpayment_is_refused_and_nothing_is_saved()
    {
        var fixture = new Fixture();
        var cart = Cart();
        var opened = await fixture.Gateway.OpenAsync(cart);

        await Assert.ThrowsAnyAsync<Exception>(() => fixture.Gateway.CommitAsync(cart,
            new(opened.OrderCode, CheckoutTender.Cash, cart.Total - 1_000m, 0m, 0m, "", "")));
        Assert.Empty(fixture.Orders.Paid);
    }

    [Fact]
    public async Task Open_recovers_the_same_session_only_while_the_cart_snapshot_is_unchanged()
    {
        var fixture = new Fixture();
        var cart = Cart();
        var first = await fixture.Gateway.OpenAsync(cart);
        var second = await fixture.Gateway.OpenAsync(cart);

        Assert.True(second.Recovered);
        Assert.Equal(first.Session.Id, second.Session.Id);
        Assert.Contains("khôi phục", second.RecoveryMessage);

        cart.Add(new Product("tea", "Trà", 20_000m, "Trà"));
        var changed = await fixture.Gateway.OpenAsync(cart);
        Assert.False(changed.Recovered);
        Assert.NotEqual(first.Session.Id, changed.Session.Id);
    }

    [Fact]
    public async Task Qr_is_created_by_the_gateway_verified_by_status_and_only_then_can_commit()
    {
        var fixture = new Fixture(qr: true);
        var cart = Cart();
        var opened = await fixture.Gateway.OpenAsync(cart);
        Assert.True(opened.Capabilities.QrAvailable);

        var created = await fixture.Gateway.CreateQrAsync(cart, opened.OrderCode, opened.Session.Remaining);
        Assert.Equal("qr-payload", created.TransientQrPayload);
        var line = Assert.Single(created.Session.Lines);
        Assert.Equal(PaymentLineStatus.Pending, line.Status);

        // Not verified yet: the tender is refused.
        await Assert.ThrowsAnyAsync<Exception>(() => fixture.Gateway.CommitAsync(cart,
            new(opened.OrderCode, CheckoutTender.Qr, 0m, 0m, 0m, "", "")));
        Assert.Empty(fixture.Orders.Paid);

        fixture.Qr.Next = PaymentAttemptStatus.Succeeded;
        var verified = await fixture.Gateway.CheckProviderAsync(cart, opened.OrderCode);
        Assert.Equal(PaymentSessionStatus.Paid, verified.Session.Status);

        var paid = await fixture.Gateway.CommitAsync(cart, new(opened.OrderCode, CheckoutTender.Qr, 0m, 0m, 0m, "", ""));
        Assert.Equal(PaymentSessionStatus.Paid, paid.Session.Status);
        Assert.Single(fixture.Orders.Paid);
        Assert.Single(fixture.Qr.Created);
    }

    [Fact]
    public async Task A_provider_failure_before_any_line_exists_leaves_the_session_free_for_another_attempt()
    {
        var fixture = new Fixture(qr: true);
        var cart = Cart();
        var opened = await fixture.Gateway.OpenAsync(cart);
        fixture.Qr.FailCreate = true;

        var failure = await Assert.ThrowsAsync<CheckoutOperationException>(() =>
            fixture.Gateway.CreateQrAsync(cart, opened.OrderCode, opened.Session.Remaining));
        Assert.NotNull(failure.Session);
        Assert.Empty(failure.Session!.Lines);
        Assert.DoesNotContain("Chưa rõ PayOS", failure.Message);
    }

    [Fact]
    public async Task Releasing_holds_without_any_hold_is_a_safe_no_op()
    {
        var fixture = new Fixture();
        await fixture.Gateway.OpenAsync(Cart());
        await fixture.Gateway.ReleaseHoldsAsync(null);
        await fixture.Gateway.ReleaseAsync(Cart(), null);
    }

    [Fact]
    public async Task Complete_prints_the_committed_order_and_never_takes_money()
    {
        var fixture = new Fixture();
        var cart = Cart();
        var opened = await fixture.Gateway.OpenAsync(cart);
        await fixture.Gateway.CommitAsync(cart, new(opened.OrderCode, CheckoutTender.Cash, cart.Total, 0m, 0m, "", ""));

        var receipt = await fixture.Gateway.CompleteAsync(opened.OrderCode);
        Assert.True(receipt.Succeeded);
        Assert.Equal(1, fixture.Printer.CallCount);
        Assert.Single(fixture.Orders.Paid);

        fixture.Printer.Failure = new IOException("no paper");
        var failed = await fixture.Gateway.CompleteAsync(opened.OrderCode);
        Assert.False(failed.Succeeded);
        Assert.Contains("không in được", failed.Warning);
        Assert.Single(fixture.Orders.Paid);

        var unknown = await fixture.Gateway.CompleteAsync("ORD-UNKNOWN");
        Assert.False(unknown.Succeeded);
    }

    [Fact]
    public async Task Actor_switch_during_open_settings_read_is_refused_before_session_save()
    {
        var fixture = new Fixture();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<PaymentSettings>(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Settings.ReadPayment = () => { entered.SetResult(); return release.Task; };
        var opening = fixture.Gateway.OpenAsync(Cart());
        await entered.Task;
        fixture.Session.User = fixture.Session.User! with { Id = "other" };
        release.SetResult(fixture.Settings.Payment);
        await Assert.ThrowsAsync<InvalidOperationException>(() => opening);
        Assert.Null(await fixture.Orders.FindPaymentSessionAsync("ORD-NEXT"));
    }

    [Fact]
    public async Task Actor_switch_after_open_refuses_commit_and_provider_mutation()
    {
        var fixture = new Fixture(qr: true);
        var cart = Cart();
        var opened = await fixture.Gateway.OpenAsync(cart);
        fixture.Session.User = fixture.Session.User! with { Id = "other" };
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Gateway.CommitAsync(cart,
            new(opened.OrderCode, CheckoutTender.Cash, cart.Total, 0, 0, "", "")));
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Gateway.CreateQrAsync(cart, opened.OrderCode, cart.Total));
        Assert.Empty(fixture.Qr.Created);
        Assert.Empty(fixture.Orders.Paid);
    }

    [Fact]
    public async Task Concurrent_identical_commit_waits_for_first_save_and_returns_original_result()
    {
        var fixture = new Fixture();
        var cart = Cart();
        var opened = await fixture.Gateway.OpenAsync(cart);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Orders.BeforePaidSave = () => { entered.SetResult(); return release.Task; };
        var request = new CheckoutConfirmRequest(opened.OrderCode, CheckoutTender.Cash, cart.Total, 0, 0, "", "");
        var first = fixture.Gateway.CommitAsync(cart, request);
        await entered.Task;
        var second = fixture.Gateway.CommitAsync(cart, request);
        Assert.False(second.IsCompleted);
        release.SetResult();
        var results = await Task.WhenAll(first, second);
        Assert.Same(results[0], results[1]);
        Assert.Single(fixture.Orders.Paid);
    }

    [Fact]
    public async Task Changed_request_or_cart_replay_is_rejected()
    {
        var fixture = new Fixture();
        var cart = Cart();
        var opened = await fixture.Gateway.OpenAsync(cart);
        var request = new CheckoutConfirmRequest(opened.OrderCode, CheckoutTender.Cash, cart.Total, 0, 0, "", "");
        await fixture.Gateway.CommitAsync(cart, request);
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Gateway.CommitAsync(cart, request with { Note = "changed" }));
        cart.Add(new Product("tea", "Tea", 1_000m, "Tea"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Gateway.CommitAsync(cart, request));
        Assert.Single(fixture.Orders.Paid);
    }

    [Fact]
    public async Task Pending_QR_persisted_outside_gateway_is_read_fresh_and_never_reposted()
    {
        var fixture = new Fixture(qr: true);
        var cart = Cart();
        var opened = await fixture.Gateway.OpenAsync(cart);
        var pending = opened.Session.AddPendingProvider(PaymentMethod.QrTransfer, cart.Total, "PayOS", "existing", "intent", DateTimeOffset.Now);
        await fixture.Orders.SavePaymentSessionAsync(pending);
        var failure = await Assert.ThrowsAsync<CheckoutOperationException>(() => fixture.Gateway.CreateQrAsync(cart, opened.OrderCode, cart.Total));
        Assert.Equal(pending.Id, failure.Session!.Id);
        Assert.Single(failure.Session.Lines);
        Assert.Empty(fixture.Qr.Created);
    }

    [Theory]
    [InlineData(CheckoutTender.Cash)]
    [InlineData(CheckoutTender.Card)]
    public async Task Disabled_tender_is_refused(CheckoutTender tender)
    {
        var fixture = new Fixture();
        var cart = Cart();
        var opened = await fixture.Gateway.OpenAsync(cart);
        fixture.Settings.Payment = new PaymentSettings(CashEnabled: false, CardEnabled: false, QrEnabled: true);
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Gateway.CommitAsync(cart,
            new(opened.OrderCode, tender, cart.Total, 0, 0, "approved", "")));
        Assert.Empty(fixture.Orders.Paid);
    }

    [Fact]
    public async Task Actor_switch_during_print_does_not_return_completion_to_the_new_actor()
    {
        var fixture = new Fixture();
        var cart = Cart();
        var opened = await fixture.Gateway.OpenAsync(cart);
        await fixture.Gateway.CommitAsync(cart, new(opened.OrderCode, CheckoutTender.Cash, cart.Total, 0, 0, "", ""));
        fixture.Printer.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var completion = fixture.Gateway.CompleteAsync(opened.OrderCode);
        await fixture.Printer.Started.Task;
        fixture.Session.User = fixture.Session.User! with { Id = "other" };
        fixture.Printer.Gate.SetResult();
        await Assert.ThrowsAsync<InvalidOperationException>(() => completion);
        Assert.Single(fixture.Orders.Paid);
    }

    [Fact]
    public async Task Post_commit_table_warning_is_preserved_on_exact_replay()
    {
        var fixture = new Fixture();
        var cart = Cart();
        cart.AttachDiningTable(new("table", "Table", "area", "Area"));
        var opened = await fixture.Gateway.OpenAsync(cart);
        fixture.Tables.FailCleanup = true;
        var request = new CheckoutConfirmRequest(opened.OrderCode, CheckoutTender.Cash, cart.Total, 0, 0, "", "");
        var first = await fixture.Gateway.CommitAsync(cart, request);
        var replay = await fixture.Gateway.CommitAsync(cart, request);
        Assert.True(first.TableNeedsReconciliation);
        Assert.NotNull(first.Warning);
        Assert.Same(first, replay);
        Assert.Single(fixture.Orders.Paid);
    }

    [Fact]
    public async Task Qr_amount_above_remaining_is_rejected_without_post()
    {
        var fixture = new Fixture(qr: true);
        var cart = Cart();
        var opened = await fixture.Gateway.OpenAsync(cart);
        await Assert.ThrowsAsync<CheckoutOperationException>(() => fixture.Gateway.CreateQrAsync(cart, opened.OrderCode, cart.Total + 1m));
        Assert.Empty(fixture.Qr.Created);
    }

    [Fact]
    public async Task Independent_card_requires_explicit_confirmation_and_reference()
    {
        var fixture = new Fixture();
        var cart = Cart();
        var opened = await fixture.Gateway.OpenAsync(cart);
        var request = new CheckoutConfirmRequest(opened.OrderCode, CheckoutTender.Card, 0, 0, 0, "approved", "");
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Gateway.CommitAsync(cart, request));
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Gateway.CommitAsync(cart, request with { ConfirmIndependentEdc = true, Reference = "" }));
        await fixture.Gateway.CommitAsync(cart, request with { ConfirmIndependentEdc = true });
        Assert.Single(fixture.Orders.Paid);
    }

    [Fact]
    public async Task Qr_cancellation_reports_the_persisted_session_in_operation_exception()
    {
        var fixture = new Fixture(qr: true);
        var cart = Cart();
        var opened = await fixture.Gateway.OpenAsync(cart);
        fixture.Qr.CancelCreate = true;
        var failure = await Assert.ThrowsAsync<CheckoutOperationException>(() => fixture.Gateway.CreateQrAsync(cart, opened.OrderCode, cart.Total));
        Assert.IsAssignableFrom<OperationCanceledException>(failure.InnerException);
        Assert.Same(await fixture.Orders.FindPaymentSessionAsync(opened.OrderCode), failure.Session);
    }

    private sealed class TableStore : IDiningTableStore
    {
        private DiningTable _table = new("table", "area", "Table", DiningTableStatus.Occupied, UpdatedAt: DateTimeOffset.UtcNow);
        public bool FailCleanup { get; set; }
        public Task<IReadOnlyList<DiningTable>> TablesAsync(bool includeArchived = false) => Task.FromResult<IReadOnlyList<DiningTable>>([_table]);
        public Task SetTableStatusAsync(string tableId, DiningTableStatus status, string? currentOrderCode = null, DateTimeOffset? expectedRevision = null)
        {
            if (FailCleanup && status == DiningTableStatus.NeedsCleaning) throw new IOException("table update failed");
            _table = _table with { Status = status, CurrentOrderCode = currentOrderCode, UpdatedAt = DateTimeOffset.UtcNow };
            return Task.CompletedTask;
        }
        public Task<IReadOnlyList<DiningArea>> AreasAsync(bool includeArchived = false) => throw new NotSupportedException();
        public Task SaveAreaAsync(DiningArea area) => throw new NotSupportedException();
        public Task ArchiveAreaAsync(string areaId) => throw new NotSupportedException();
        public Task RestoreAreaAsync(string areaId) => throw new NotSupportedException();
        public Task DeleteAreaAsync(string areaId) => throw new NotSupportedException();
        public Task SaveTableAsync(DiningTable table) => throw new NotSupportedException();
        public Task ArchiveTableAsync(string tableId) => throw new NotSupportedException();
        public Task RestoreTableAsync(string tableId) => throw new NotSupportedException();
        public Task DeleteTableAsync(string tableId) => throw new NotSupportedException();
        public Task TransferTableAsync(string sourceTableId, string targetTableId, string? currentOrderCode, string actorId, string? workSessionId = null) => throw new NotSupportedException();
        public Task SwitchUncommittedCartTableAsync(string sourceTableId, DateTimeOffset sourceRevision, string targetTableId, DateTimeOffset targetRevision) => throw new NotSupportedException();
        public Task<IReadOnlyList<DiningTableAuditEvent>> AuditEventsAsync(int limit = 100) => throw new NotSupportedException();
    }

    private sealed class SessionOrderStore : IOrderStore
    {
        private readonly Dictionary<string, PaymentSession> _sessions = [];
        public List<Order> Paid { get; } = [];
        public Task<string> NextCodeAsync() => Task.FromResult("ORD-NEXT");
        public Task SaveAsync(Order order) { Paid.Add(order); return Task.CompletedTask; }
        public Task SavePaymentSessionAsync(PaymentSession session) { _sessions[session.OrderCode] = session; return Task.CompletedTask; }
        public Task<PaymentSession?> FindPaymentSessionAsync(string orderCode) => Task.FromResult(_sessions.GetValueOrDefault(orderCode));
        public Task<PaymentSession?> FindOpenPaymentSessionAsync(string cashierId, string workSessionId) =>
            Task.FromResult(_sessions.Values.FirstOrDefault(s => s.CashierId == cashierId && s.WorkSessionId == workSessionId && s.Status != PaymentSessionStatus.Paid));
        public Func<Task>? BeforePaidSave { get; set; }
        public async Task SavePaidAsync(Order order, PaymentSession session)
        {
            if (BeforePaidSave is not null) await BeforePaidSave();
            _sessions[session.OrderCode] = session; await SaveAsync(order);
        }
        public Task<IReadOnlyList<Order>> ByDateAsync(DateOnly date) => Task.FromResult<IReadOnlyList<Order>>(Paid);
        public Task<int> CountByDateAsync(DateOnly date) => Task.FromResult(Paid.Count);
    }

    private sealed class SettingsFake : ISettingsStore
    {
        public PaymentSettings Payment { get; set; } = new();
        public Task<decimal> GetVatRateAsync() => Task.FromResult(0.08m);
        public Task SetVatRateAsync(decimal rate) => Task.CompletedTask;
        public Task<FeatureToggleSettings> GetFeatureToggleSettingsAsync() => Task.FromResult(new FeatureToggleSettings());
        public Func<Task<PaymentSettings>>? ReadPayment { get; set; }
        public Task<PaymentSettings> GetPaymentSettingsAsync() => ReadPayment?.Invoke() ?? Task.FromResult(Payment);
    }

    private sealed class FakeQrProvider : IPaymentProvider
    {
        public string Key => "PayOS";
        public List<PaymentProviderRequest> Created { get; } = [];
        public bool FailCreate { get; set; }
        public bool CancelCreate { get; set; }
        public PaymentAttemptStatus Next { get; set; } = PaymentAttemptStatus.Pending;

        public Task<PaymentProviderResult> CreateAsync(PaymentProviderRequest request, CancellationToken cancellationToken = default)
        {
            if (CancelCreate) throw new OperationCanceledException(cancellationToken);
            if (FailCreate) throw new HttpRequestException("provider down");
            Created.Add(request);
            return Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Pending, "ref-1", QrPayload: "qr-payload",
                ExpiresAt: DateTimeOffset.Now.AddMinutes(10)));
        }

        public Task<PaymentProviderResult> GetStatusAsync(string providerReference, CancellationToken cancellationToken = default) =>
            Task.FromResult(new PaymentProviderResult(Next, providerReference, ProviderTransactionId: "tx-1", Amount: Created.LastOrDefault()?.Amount,
                Verification: PaymentVerificationLevel.SignedWebhook));

        public Task<PaymentProviderResult> CancelAsync(string providerReference, CancellationToken cancellationToken = default) =>
            Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Cancelled, providerReference));
    }

    private sealed class TestServices(IReceiptPrinter printer, IPaymentProviderRegistry registry, IDiningTableStore tables) : IServiceProvider
    {
        public object? GetService(Type serviceType) =>
            serviceType == typeof(IReceiptPrinter) ? printer :
            serviceType == typeof(IPaymentProviderRegistry) ? registry :
            serviceType == typeof(IDiningTableStore) ? tables : null;
    }

    private sealed class FakeSession : IPosSession
    {
        public UserAccount? User { get; set; } = new UserAccount("cashier", "cashier", "CASHIER", "Cashier", UserRole.Administrator,
            "hash", PermissionClaimCatalog.EveryPermission, true, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        public WorkSession? WorkSession { get; set; } = new WorkSession("shift", "cashier", "Cashier", UserRole.Administrator,
            DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, DateTimeOffset.UtcNow);
        public bool IsAuthenticated => User is not null;
        public bool HasOpenShift => WorkSession is not null;
        public string HomePath => "/";
        public event Action? Changed { add { } remove { } }
        public Task<bool> NeedsSetupAsync() => Task.FromResult(false);
        public Task<(bool Success, string? Error)> SetupAdministratorAsync(string displayName, string username, string password) => throw new NotSupportedException();
        public Task<(bool Success, string? Error)> LoginAsync(string username, string password) => throw new NotSupportedException();
        public Task<(bool Success, string? Error)> OpenShiftAsync(WorkShift shift, long openingCash, DateOnly? businessDate = null) => throw new NotSupportedException();
        public Task<(bool Success, string? Error)> OpenShiftAsync(WorkShiftTemplate template, long openingCash, DateOnly? businessDate = null) => throw new NotSupportedException();
        public bool HasPermission(PosPermission permission) => true;
        public void RememberRequestedPath(string path) { }
        public string TakeDestination() => "/";
        public void Logout() { }
        public Task RefreshAsync() => Task.CompletedTask;
    }
}