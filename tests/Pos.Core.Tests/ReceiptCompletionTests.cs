using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class ReceiptCompletionTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pos-receipts-" + Guid.NewGuid().ToString("N"));
    private readonly SqliteReceiptInvoiceStore _completionStore;
    private readonly SqliteSettingsStore _settingsStore;

    public ReceiptCompletionTests()
    {
        Directory.CreateDirectory(_dir);
        var db = Path.Combine(_dir, "test.db3");
        _completionStore = new SqliteReceiptInvoiceStore(db);
        _settingsStore = new SqliteSettingsStore(db);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task Completion_is_idempotent_for_auto_print_and_mandatory_invoice()
    {
        await _settingsStore.SetReceiptInvoiceSettingsAsync(ReceiptInvoiceSettings.Default with
        {
            Printer = new PrinterProfile(AutoPrint: true),
            Invoice = new EInvoiceConfiguration(Mode: EInvoiceMode.Mandatory, SandboxHealthy: true)
        });
        var service = NewService(new FilePreviewReceiptPrinter(Path.Combine(_dir, "out"), "Beans & Bills"));
        var order = SampleOrder("ORD-IDEMPOTENT");

        var first = await service.CompleteAfterPaymentAsync(order);
        var second = await service.CompleteAfterPaymentAsync(order);

        Assert.Equal(first.PrintJob!.Id, second.PrintJob!.Id);
        Assert.Equal(first.InvoiceRequest!.Id, second.InvoiceRequest!.Id);
        Assert.Equal(PrintJobState.Printed, second.PrintJob.State);
        Assert.Equal(EInvoiceState.Issued, second.InvoiceRequest.State);
    }

    [Fact]
    public async Task Optional_invoice_decline_creates_no_invoice_request()
    {
        await _settingsStore.SetReceiptInvoiceSettingsAsync(ReceiptInvoiceSettings.Default with
        {
            Invoice = new EInvoiceConfiguration(Mode: EInvoiceMode.Optional, SandboxHealthy: true)
        });
        var service = NewService(new FilePreviewReceiptPrinter(Path.Combine(_dir, "out"), "Beans & Bills"));
        var order = SampleOrder("ORD-DECLINE");

        var result = await service.CompleteAfterPaymentAsync(order, new BuyerInfo(Declined: true));

        Assert.Null(result.InvoiceRequest);
        Assert.Equal("HĐĐT chưa yêu cầu", result.InvoiceStatus);
    }

    [Fact]
    public async Task Printer_failure_keeps_paid_order_status_visible_and_records_failed_job()
    {
        var service = NewService(new ThrowingPrinter());
        var order = SampleOrder("ORD-PRINT-FAIL");

        var result = await service.CompleteAfterPaymentAsync(order);

        Assert.Equal(OrderStatus.Paid, result.Order.Status);
        Assert.Equal(PrintJobState.Failed, result.PrintJob!.State);
        Assert.Contains("In lỗi", result.PrintStatus);
    }

    [Fact]
    public async Task Reprint_uses_saved_snapshot_and_marks_receipt_as_reprint()
    {
        await _settingsStore.SetReceiptInvoiceSettingsAsync(ReceiptInvoiceSettings.Default with { Seller = new SellerSnapshot("Old Shop") });
        var printer = new FilePreviewReceiptPrinter(Path.Combine(_dir, "out"), "Beans & Bills");
        var service = NewService(printer, authenticated: true);
        var order = SampleOrder("ORD-REPRINT");
        await service.CompleteAfterPaymentAsync(order);
        await _settingsStore.SetReceiptInvoiceSettingsAsync(ReceiptInvoiceSettings.Default with { Seller = new SellerSnapshot("New Shop") });

        var result = await service.ReprintAsync(order, "actor", "session");
        var snapshot = await _completionStore.GetSnapshotAsync(order.Code);

        Assert.Equal(PrintJobReason.Reprint, result.PrintJob!.Reason);
        Assert.Equal("Old Shop", snapshot!.Seller.DisplayName);
        var reprintText = Receipt.Render(snapshot, isReprint: true, reprintCount: 1);
        Assert.Contains("BẢN IN LẠI", reprintText);
        Assert.DoesNotContain("New Shop", reprintText);
    }

    [Fact]
    public async Task Manual_reprint_requires_permission()
    {
        var service = NewService(new FilePreviewReceiptPrinter(Path.Combine(_dir, "out"), "Beans & Bills"), authenticated: false);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ReprintAsync(SampleOrder("ORD-NO-PERM"), "actor", "session"));
    }

    private ReceiptCompletionService NewService(IReceiptPrinter printer, bool authenticated = false)
    {
        var userStore = new MemoryUserStore();
        var auth = new AuthSession(userStore, new MemoryWorkSessionStore(), new PlainHasher());
        if (authenticated)
        {
            auth.SetupAdministratorAsync("Admin User", "adminuser", "StrongPass!1").GetAwaiter().GetResult();
            auth.LoginAsync("adminuser", "StrongPass!1").GetAwaiter().GetResult();
            auth.OpenShiftAsync(WorkShift.Morning, 0).GetAwaiter().GetResult();
        }
        return new ReceiptCompletionService(_completionStore, _settingsStore, printer, new SandboxEInvoiceProvider(), auth);
    }

    private static Order SampleOrder(string code)
    {
        var cart = new Cart();
        cart.Add(new Product("Cà Phê Sữa Đá", 35_000m, "Cà phê"));
        return Order.From(cart, code, new DateTimeOffset(2026, 9, 5, 9, 0, 0, TimeSpan.FromHours(7)), PaymentMethod.Cash, 50_000m);
    }

    private sealed class ThrowingPrinter : IReceiptPrinter
    {
        public Task PrintAsync(Order order) => throw new InvalidOperationException("hết giấy");
    }

    private sealed class MemoryWorkSessionStore : IWorkSessionStore
    {
        public Task SaveAsync(WorkSession session) => Task.CompletedTask;
    }

    private sealed class PlainHasher : IPasswordHasher
    {
        public string Hash(string password) => password;
        public bool Verify(string password, string encodedHash) => password == encodedHash;
        public bool NeedsRehash(string encodedHash) => false;
    }

    private sealed class MemoryUserStore : IUserStore
    {
        private UserAccount? _user;
        public Task<int> CountAsync() => Task.FromResult(_user is null ? 0 : 1);
        public Task<IReadOnlyList<UserAccount>> AllAsync() => Task.FromResult<IReadOnlyList<UserAccount>>(_user is null ? [] : [_user]);
        public Task<UserAccount?> FindByUsernameAsync(string normalizedUsername) => Task.FromResult(_user?.NormalizedUsername == normalizedUsername ? _user : null);
        public Task<bool> TryCreateFirstAsync(UserAccount user) { if (_user is not null) return Task.FromResult(false); _user = user; return Task.FromResult(true); }
        public Task SaveAsync(UserAccount user) { _user = user; return Task.CompletedTask; }
    }
}
