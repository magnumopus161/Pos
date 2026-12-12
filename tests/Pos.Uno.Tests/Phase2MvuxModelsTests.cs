using Microsoft.Extensions.DependencyInjection;
using Pos.Core;
using Pos.Data;
using Pos.Uno.Presentation;
using Pos.Uno.Services;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Tests;

public sealed class Phase2MvuxModelsTests : IAsyncDisposable
{
    private readonly string _tempDir;
    private readonly ServiceProvider _services;

    public Phase2MvuxModelsTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "pos-uno-phase2-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        var collection = new ServiceCollection();
        collection.AddPosUnoServices(new PosUnoRuntimeOptions(
            DataDirectoryOverride: _tempDir,
            AcquireAuthorityLease: false,
            CommandLineArgs: []));
        _services = collection.BuildServiceProvider();
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync().ConfigureAwait(false);
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // Ignore locked SQLite cleanup race on Windows teardown.
        }
    }

    private async Task BootstrapAuthenticatedShiftAsync(long openingCash = 500_000)
    {
        var auth = _services.GetRequiredService<IPosSession>();
        await auth.SetupAdministratorAsync("Admin", "admin", "Pass@123");
        await auth.LoginAsync("admin", "Pass@123");
        await auth.OpenShiftAsync(WorkShift.Morning, openingCash);
    }

    [Fact]
    public async Task CheckoutModel_CashPayment_CommitsOrder_ClearsCart_AndPersists()
    {
        await BootstrapAuthenticatedShiftAsync();

        var categories = _services.GetRequiredService<SqliteCategoryStore>();
        var products = _services.GetRequiredService<SqliteProductStore>();
        var settings = _services.GetRequiredService<SqliteSettingsStore>();
        await settings.SetVatPolicyAsync(0m, VatPricingMode.TaxInclusive);
        await categories.SaveAsync(new Category("cat-1", "Cà phê"));
        var product = new Product("prod-1", "Cà phê sữa", 40_000m, "Cà phê", categoryId: "cat-1");
        await products.SaveAsync(product);

        var cartBridge = _services.GetRequiredService<CartMvuxBridge>();
        cartBridge.AddProduct(product);
        cartBridge.AddProduct(product);

        using var checkout = _services.GetRequiredService<CheckoutModel>();
        await checkout.InitializeAsync();

        var initialView = await checkout.View.Value();
        Assert.NotNull(initialView);
        Assert.True(initialView!.Initialized);
        Assert.Equal(80_000m, initialView.PaymentRemaining);
        Assert.False(initialView.CanConfirm);

        // Insufficient cash keeps confirm disabled
        await checkout.SetTenderedAmountAsync(50_000m);
        var partialView = await checkout.View.Value();
        Assert.False(partialView!.CashSettled);
        Assert.False(partialView.CanConfirm);

        // Sufficient cash enables confirm and computes change
        await checkout.SetTenderedAmountAsync(100_000m);
        var settledView = await checkout.View.Value();
        Assert.True(settledView!.CashSettled);
        Assert.Equal(20_000m, settledView.ChangeDue);
        Assert.True(settledView.CanConfirm);

        await checkout.ConfirmAsync();

        var paidView = await checkout.View.Value();
        Assert.True(paidView!.IsPaid);
        Assert.False(string.IsNullOrWhiteSpace(paidView.PaidOrderCode));
        Assert.True(cartBridge.Cart.IsEmpty);

        var ordersModel = _services.GetRequiredService<OrdersModel>();
        await ordersModel.InitializeAsync();
        Assert.Equal(1, await ordersModel.TotalCount.Value());
        Assert.Equal(1, await ordersModel.PaidCount.Value());
    }

    [Fact]
    public async Task OpenBillsModel_SavesCart_Splits_AndTransfersToAvailableTable()
    {
        await BootstrapAuthenticatedShiftAsync();

        var categories = _services.GetRequiredService<SqliteCategoryStore>();
        var products = _services.GetRequiredService<SqliteProductStore>();
        var tables = _services.GetRequiredService<SqliteDiningTableStore>();

        await categories.SaveAsync(new Category("cat-1", "Trà"));
        var p1 = new Product("prod-1", "Trà đào", 30_000m, "Trà", categoryId: "cat-1");
        var p2 = new Product("prod-2", "Bánh sừng bò", 25_000m, "Trà", categoryId: "cat-1");
        await products.SaveAsync(p1);
        await products.SaveAsync(p2);

        var area = DiningArea.Create("Tầng 1");
        await tables.SaveAreaAsync(area);
        var table = DiningTable.Create(area.Id, "Bàn 01", seats: 4);
        await tables.SaveTableAsync(table);

        var cartBridge = _services.GetRequiredService<CartMvuxBridge>();
        cartBridge.AddProduct(p1);
        cartBridge.AddProduct(p1);
        cartBridge.AddProduct(p2);

        using var openBills = _services.GetRequiredService<OpenBillsModel>();
        await openBills.InitializeAsync();

        var billsAfterLoad = await openBills.Bills.Value();
        Assert.NotNull(billsAfterLoad);
        Assert.Single(billsAfterLoad!);

        // Preview and perform split
        await openBills.UpdateSplitQuantityAsync(0, "1");
        await openBills.PreviewSplitAsync();
        Assert.True(await openBills.HasPreview.Value());

        await openBills.SplitAsync();
        var billsAfterSplit = await openBills.Bills.Value();
        Assert.Equal(2, billsAfterSplit!.Count);

        // Transfer selected bill to available dining table
        await openBills.SetTransferTableIdAsync(table.Id);
        await openBills.TransferAsync();
        Assert.Contains("Đã chuyển bàn", await openBills.StatusMessage.Value() ?? string.Empty);
    }

    [Fact]
    public async Task OrdersModel_And_TransactionHistoryModel_FilterSearch_AndExportCsv()
    {
        await BootstrapAuthenticatedShiftAsync();

        var auth = _services.GetRequiredService<IPosSession>();
        var orderStore = _services.GetRequiredService<IOrderStore>();

        var p1 = new Product("p-1", "Espresso", 35_000m, "Cà phê");
        var p2 = new Product("p-2", "Matcha Latte", 55_000m, "Trà");

        var c1 = new Cart();
        c1.Add(p1);
        var o1 = Order.From(c1, await orderStore.NextCodeAsync(), DateTimeOffset.Now, PaymentMethod.Cash, 50_000m,
            cashier: auth.User, workSession: auth.WorkSession);
        await orderStore.SaveAsync(o1);

        var c2 = new Cart();
        c2.Add(p2);
        var o2 = Order.From(c2, await orderStore.NextCodeAsync(), DateTimeOffset.Now, PaymentMethod.Card, 55_000m,
            cashier: auth.User, workSession: auth.WorkSession) with { Status = OrderStatus.Refunded };
        await orderStore.SaveAsync(o2);

        var ordersModel = _services.GetRequiredService<OrdersModel>();
        await ordersModel.InitializeAsync();
        Assert.Equal(2, await ordersModel.TotalCount.Value());
        Assert.Equal(1, await ordersModel.PaidCount.Value());
        Assert.Equal(1, await ordersModel.OtherCount.Value());

        await ordersModel.SetFilterAsync(OrdersModel.FilterOther);
        var otherOrders = await ordersModel.PagedOrders.Value();
        Assert.Single(otherOrders!);
        Assert.Equal(o2.Code, otherOrders![0].Code);

        await ordersModel.ClearFiltersAsync();
        await ordersModel.SetSearchQueryAsync("Espresso");
        var searchOrders = await ordersModel.PagedOrders.Value();
        Assert.Single(searchOrders!);
        Assert.Equal(o1.Code, searchOrders![0].Code);

        var history = _services.GetRequiredService<TransactionHistoryModel>();
        await history.InitializeAsync();
        Assert.Equal(2, await history.VisibleOrderCount.Value());

        await history.SetStatusFilterAsync("refunded");
        Assert.Equal(1, await history.VisibleOrderCount.Value());

        await history.ClearFiltersAsync();
        var csv = history.BuildOrdersCsvContent();
        Assert.Contains(o1.Code, csv);
        Assert.Contains(o2.Code, csv);
    }

    [Fact]
    public async Task CashLedgerModel_RecordsPaidIn_UpdatesSummary_AndReverses()
    {
        await BootstrapAuthenticatedShiftAsync(openingCash: 500_000);

        var ledger = _services.GetRequiredService<CashLedgerModel>();
        await ledger.InitializeAsync();

        Assert.Equal(Money.Format(500_000m), await ledger.OpeningCashFormatted.Value());
        Assert.Equal(Money.Format(500_000m), await ledger.ExpectedCashFormatted.Value());

        await ledger.SetMovementTypePaidInAsync(true);
        await ledger.UpdateMovementDraftAsync("100000", "Tiền lẻ", "Bổ sung quỹ đầu ca", string.Empty, string.Empty);
        await ledger.SaveMovementAsync();

        Assert.Equal(Money.Format(600_000m), await ledger.ExpectedCashFormatted.Value());
        var rows = await ledger.Rows.Value();
        var paidInRow = rows!.First(r => r.Movement.Type == CashMovementType.PaidIn);
        Assert.True(paidInRow.CanReverse);

        await ledger.BeginReverseAsync(paidInRow.Id);
        await ledger.UpdateReversalReasonAsync("Nhập nhầm số tiền");
        await ledger.ReverseAsync();

        Assert.Equal(Money.Format(500_000m), await ledger.ExpectedCashFormatted.Value());
        Assert.Contains("Thu vào", ledger.BuildCsvContent());
    }

    [Fact]
    public async Task CloseShiftModel_ValidatesDiscrepancyNote_ClosesShift_AndAppearsInHistory()
    {
        await BootstrapAuthenticatedShiftAsync(openingCash: 500_000);

        var auth = _services.GetRequiredService<IPosSession>();
        var closeShift = _services.GetRequiredService<CloseShiftModel>();
        await closeShift.InitializeAsync();

        Assert.True(await closeShift.HasDraft.Value());
        Assert.True(await closeShift.CanClose.Value());
        Assert.Equal("500000", await closeShift.ActualCashText.Value());

        // Invalid negative amount fails field validation
        await closeShift.UpdateActualCashTextAsync("-10");
        Assert.False(string.IsNullOrWhiteSpace(await closeShift.ActualCashError.Value()));
        Assert.False(await closeShift.CanClose.Value());

        // Discrepancy requires reason note
        await closeShift.UpdateActualCashTextAsync("480000");
        Assert.True(await closeShift.NeedsNote.Value());
        Assert.Equal("Thiếu", await closeShift.DifferenceLabel.Value());
        Assert.False(string.IsNullOrWhiteSpace(await closeShift.NoteError.Value()));
        Assert.False(await closeShift.CanClose.Value());

        await closeShift.UpdateNoteAsync("Thiếu 20k tiền lẻ");
        Assert.Equal(string.Empty, await closeShift.NoteError.Value());
        Assert.True(await closeShift.CanClose.Value());

        var draftCsv = closeShift.BuildDraftCsvContent();
        Assert.Contains("BÁO CÁO KẾT CA (NHÁP)", draftCsv);

        await closeShift.CloseShiftAsync();
        Assert.True(await closeShift.IsShiftClosed.Value());
        Assert.False(auth.HasOpenShift);

        var history = _services.GetRequiredService<TransactionHistoryModel>();
        await history.InitializeAsync();
        Assert.True(await history.HasShiftReports.Value());
    }
}
