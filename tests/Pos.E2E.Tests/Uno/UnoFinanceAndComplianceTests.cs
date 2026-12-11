using NUnit.Framework;

namespace Pos.E2E.Tests.Uno;

[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoFinanceAndComplianceTests
{
    [Test]
    public async Task FinancialCorrections_RendersQueueAndPaidOrders()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Hủy / hoàn tiền", "Lịch sử hủy / hoàn tiền");
    }

    [Test]
    public async Task PaymentReconciliation_RendersReconciliationView()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Đối soát thanh toán", "Đối soát thanh toán");
    }

    [Test]
    public async Task EInvoiceOperations_RendersInvoiceQueue()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Hóa đơn điện tử", "Đơn và HĐĐT");
        await app.Ui.WaitForTextAsync("Hóa đơn sai sót từ hủy / hoàn tiền");
    }

    [Test]
    public async Task Settings_VatPolicySection_RendersCleanly()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Cài đặt", "Chính sách thuế VAT toàn cửa hàng");
    }
}
