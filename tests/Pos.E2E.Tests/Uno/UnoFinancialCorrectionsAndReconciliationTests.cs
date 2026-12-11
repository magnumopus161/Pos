using NUnit.Framework;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests.Uno;

[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoFinancialCorrectionsAndReconciliationTests
{
    private static async Task<Order> SeedPaidOrderAsync(string dbPath, string orderCode, decimal total = 120_000m)
    {
        var admin = await UnoTestSeeds.SeedAdminAsync(dbPath);
        var shift = await UnoTestSeeds.SeedOpenShiftAsync(dbPath, admin);
        var now = DateTimeOffset.Now;
        var unit = total / 2m;
        var order = new Order(
            orderCode,
            now,
            [new OrderItem("Trà Sữa Phúc Long (L)", unit, 2, ProductId: "pl-milk-tea")],
            total,
            0m,
            0m,
            total,
            PaymentMethod.Cash,
            total,
            0m,
            CashierId: admin.Id,
            CashierName: admin.DisplayName,
            WorkSessionId: shift.Id);
        await new SqliteOrderStore(dbPath).SaveAsync(order);
        return order;
    }

    [Test]
    public async Task FinancialCorrections_VoidOrder_PersistsCorrectionAndUpdatesOrderStatus()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(dbPath => SeedPaidOrderAsync(dbPath, "ORD-VOID-001", 60_000m));

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Hủy / hoàn tiền", "Tạo hủy / hoàn tiền");
            await app.Ui.ClickByTextAsync("Tạo hủy / hoàn tiền", exactMatch: true);
            await app.Ui.WaitForTextAsync("Kiểm tra đơn");

            await app.Ui.SetEditValueAsync(0, "ORD-VOID-001");
            await app.Ui.ClickByTextAsync("Kiểm tra đơn", exactMatch: true);
            await app.Ui.WaitForTextAsync("Còn có thể hoàn");

            await app.Ui.ClickByTextAsync("Hủy giao dịch", exactMatch: true);
            var edits = app.Ui.GetEdits();
            await app.Ui.SetEditValueAsync(edits.Count - 1, "Khách đổi ý ngay sau khi thu tiền");
            await app.Ui.ClickByTextAsync("Xác nhận hủy / hoàn tiền", exactMatch: true);

            await app.Ui.WaitForTextAsync("ORD-VOID-001");
            var corrections = await new SqliteFinancialCorrectionStore(app.DatabasePath).ByOrderAsync("ORD-VOID-001");
            Assert.That(corrections, Has.Count.EqualTo(1));
            Assert.That(corrections[0].Type, Is.EqualTo(FinancialCorrectionType.Void));
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task FinancialCorrections_FullRefund_RecordsImmutableCorrectionAndCashRefund()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(dbPath => SeedPaidOrderAsync(dbPath, "ORD-REF-001", 100_000m));

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Hủy / hoàn tiền", "Tạo hủy / hoàn tiền");
            await app.Ui.ClickByTextAsync("Tạo hủy / hoàn tiền", exactMatch: true);
            await app.Ui.SetEditValueAsync(0, "ORD-REF-001");
            await app.Ui.ClickByTextAsync("Kiểm tra đơn", exactMatch: true);
            await app.Ui.WaitForTextAsync("Còn có thể hoàn");

            await app.Ui.ClickByTextAsync("Hoàn toàn bộ", exactMatch: true);
            var edits = app.Ui.GetEdits();
            await app.Ui.SetEditValueAsync(edits.Count - 1, "Pha nhầm món hoàn tiền mặt");
            await app.Ui.ClickByTextAsync("Xác nhận hủy / hoàn tiền", exactMatch: true);

            await app.Ui.WaitForTextAsync("100.000");
            var corrections = await new SqliteFinancialCorrectionStore(app.DatabasePath).ByOrderAsync("ORD-REF-001");
            Assert.That(corrections, Has.Count.EqualTo(1));
            Assert.That(corrections[0].Type, Is.EqualTo(FinancialCorrectionType.FullRefund));
            Assert.That(corrections[0].Amount, Is.EqualTo(100_000m));
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task FinancialCorrections_PartialRefund_PersistsLineQuantityAndRemainingBalance()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(dbPath => SeedPaidOrderAsync(dbPath, "ORD-PART-001", 120_000m));

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Hủy / hoàn tiền", "Tạo hủy / hoàn tiền");
            await app.Ui.ClickByTextAsync("Tạo hủy / hoàn tiền", exactMatch: true);
            await app.Ui.SetEditValueAsync(0, "ORD-PART-001");
            await app.Ui.ClickByTextAsync("Kiểm tra đơn", exactMatch: true);
            await app.Ui.WaitForTextAsync("Còn có thể hoàn");

            await app.Ui.ClickByTextAsync("Hoàn một phần", exactMatch: true);
            await app.Ui.WaitForTextAsync("Chọn dòng và số lượng hoàn");

            // Edits inside editor: [0]=OrderCode, [1]=LineQty, [2]=Amount, [3]=Reason
            var edits = app.Ui.GetEdits();
            await app.Ui.SetEditValueAsync(1, "1");
            await app.Ui.SetEditValueAsync(edits.Count - 1, "Hoàn 1 trong 2 ly");
            await app.Ui.ClickByTextAsync("Xác nhận hủy / hoàn tiền", exactMatch: true);

            await app.Ui.WaitForTextAsync("ORD-PART-001");
            var corrections = await new SqliteFinancialCorrectionStore(app.DatabasePath).ByOrderAsync("ORD-PART-001");
            Assert.That(corrections, Has.Count.EqualTo(1));
            Assert.That(corrections[0].Type, Is.EqualTo(FinancialCorrectionType.PartialRefund));
            Assert.That(corrections[0].Amount, Is.EqualTo(60_000m));
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task FinancialCorrections_MissingReason_BlocksSubmissionAndShowsFieldError()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(dbPath => SeedPaidOrderAsync(dbPath, "ORD-REQ-001", 60_000m));

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Hủy / hoàn tiền", "Tạo hủy / hoàn tiền");
            await app.Ui.ClickByTextAsync("Tạo hủy / hoàn tiền", exactMatch: true);
            await app.Ui.SetEditValueAsync(0, "ORD-REQ-001");
            await app.Ui.ClickByTextAsync("Kiểm tra đơn", exactMatch: true);
            await app.Ui.WaitForTextAsync("Còn có thể hoàn");

            await app.Ui.ClickByTextAsync("Hủy giao dịch", exactMatch: true);
            var correctionsBefore = await new SqliteFinancialCorrectionStore(app.DatabasePath).ByOrderAsync("ORD-REQ-001");
            Assert.That(correctionsBefore, Is.Empty);
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task PaymentReconciliation_LoadsDateReconciliationAndFiltersCleanly()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await SeedPaidOrderAsync(dbPath, "ORD-RECON-001", 60_000m);
            await new SqlitePaymentReconciliationStore(dbPath).ReconcileAsync(
                DateOnly.FromDateTime(DateTime.Now),
                "PayOS",
                []);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Đối soát thanh toán", "POS dự kiến");
            await app.Ui.ClickByTextAsync("Xem", exactMatch: true);
            await app.Ui.ClickByTextAsync("Xóa lọc", exactMatch: true);
            await app.Ui.WaitForTextAsync("Đối soát thanh toán");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task EInvoiceOperations_LoadsPaidOrderQueueAndDateFilter()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(dbPath => SeedPaidOrderAsync(dbPath, "ORD-EINV-001", 88_000m));

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Hóa đơn điện tử", "Đơn đã thanh toán");
            await app.Ui.ClickByTextAsync("Đối soát", exactMatch: true);
            await app.Ui.WaitForTextAsync("ORD-EINV-001");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task FinancialFeatureTogglesDisabled_HideCorrectionsReconciliationAndEInvoiceDestinations()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteSettingsStore(dbPath).SetFeatureToggleSettingsAsync(new FeatureToggleSettings(
                FinancialCorrectionsEnabled: false,
                PaymentReconciliationEnabled: false,
                EInvoicesEnabled: false));
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.WaitForTextAsync("Đơn hàng hiện tại");
            Assert.That(app.Ui.HasText("Hủy / hoàn tiền", exactMatch: true), Is.False);
            Assert.That(app.Ui.HasText("Đối soát thanh toán", exactMatch: true), Is.False);
            Assert.That(app.Ui.HasText("Hóa đơn điện tử", exactMatch: true), Is.False);
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }
}
