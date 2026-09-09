using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class EInvoiceOperationsStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "pos-einvoice-ops-" + Guid.NewGuid().ToString("N"));
    private readonly string _database;

    public EInvoiceOperationsStoreTests()
    {
        Directory.CreateDirectory(_directory);
        _database = Path.Combine(_directory, "test.db3");
    }

    [Fact]
    public async Task Reconciliation_and_financial_correction_queue_survive_restart()
    {
        var order = SampleOrder();
        await new SqliteOrderStore(_database).SaveAsync(order);
        var invoices = new SqliteReceiptInvoiceStore(_database);
        var settings = ReceiptInvoiceSettings.Default;
        await invoices.SaveSnapshotAsync(ReceiptSnapshot.FromOrder(order, settings));
        var request = await invoices.GetOrCreateInvoiceRequestAsync(order.Code, $"einvoice:{order.Code}:v1", new BuyerInfo("Khách mua"));
        request = await invoices.UpdateInvoiceRequestAsync(request with { State = EInvoiceState.Issued, ProviderTrackingCode = "tracking-original" });
        await invoices.SaveInvoiceRecordAsync(new EInvoiceRecord(request.Id, "reference-original", "000001", "1", "C26TSE", DateTimeOffset.Now));
        var correction = new FinancialCorrection("refund-1", order.Code, FinancialCorrectionType.PartialRefund, 10_000m,
            PaymentMethod.Cash, [new FinancialCorrectionLine(0, order.Items[0].ProductId, order.Items[0].Name, 1, 10_000m)],
            "Khách trả món", "admin", "Quản trị", "shift-1", DateTimeOffset.Now, IdempotencyKey: "refund:key");
        var saved = await new SqliteFinancialCorrectionStore(_database).ApplyAsync(correction, order);

        var firstStore = new SqliteEInvoiceOperationsStore(_database);
        var rows = await firstStore.ReconciliationAsync(DateOnly.FromDateTime(DateTime.Today), DateOnly.FromDateTime(DateTime.Today));
        var work = Assert.Single(await firstStore.CorrectionsAsync());
        work = await firstStore.SaveCorrectionAsync(work with
        {
            Kind = EInvoiceCorrectionKind.Adjustment,
            State = EInvoiceCorrectionState.Submitting,
            ProviderTrackingCode = "tracking-correction",
            UpdatedAt = DateTimeOffset.Now
        });

        var restarted = new SqliteEInvoiceOperationsStore(_database);
        var restored = Assert.Single(await restarted.CorrectionsAsync());
        Assert.True(saved.RequiresInvoiceCorrection);
        Assert.Equal(EInvoiceState.Issued, Assert.Single(rows).State);
        Assert.Equal(1, rows[0].OpenCorrections);
        Assert.Equal(10_000m, restored.Amount);
        Assert.Equal("Khách mua", restored.Buyer.Name);
        Assert.Equal(EInvoiceCorrectionKind.Adjustment, restored.Kind);
        Assert.Equal("tracking-correction", restored.ProviderTrackingCode);
    }

    public void Dispose()
    {
        try { Directory.Delete(_directory, true); } catch (IOException) { }
    }

    private static Order SampleOrder()
    {
        var cart = new Cart();
        cart.Add(new Product("coffee", "Cà phê", 35_000m, "Cà phê"));
        return Order.From(cart, "ORD-EINV-1", DateTimeOffset.Now, PaymentMethod.Cash, 40_000m) with
        {
            CashierId = "admin", CashierName = "Quản trị", WorkSessionId = "shift-1"
        };
    }
}
