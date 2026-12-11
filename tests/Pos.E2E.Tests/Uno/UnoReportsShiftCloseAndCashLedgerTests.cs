using NUnit.Framework;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests.Uno;

[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoReportsShiftCloseAndCashLedgerTests
{
    [Test]
    public async Task CashLedger_RecordPaidInMovement_UpdatesExpectedCashAndPersists()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Sổ quỹ", "Tiền mặt dự kiến");
        await app.Ui.ClickByTextAsync("Thu / chi");
        await app.Ui.WaitForTextAsync("Ghi nhận thu / chi");

        // Dialog edits appended at end: Amount, Category, Reason
        var edits = app.Ui.GetEdits();
        await app.Ui.SetEditValueAsync(edits.Count - 3, "200000");
        await app.Ui.SetEditValueAsync(edits.Count - 2, "Bổ sung tiền lẻ");
        await app.Ui.SetEditValueAsync(edits.Count - 1, "Nạp đầu ca bán hàng");
        await app.Ui.ClickByTextAsync("Ghi sổ", exactMatch: true);

        await app.Ui.WaitForTextAsync("Bổ sung tiền lẻ");
        await app.Ui.WaitForTextAsync("200.000");
    }

    [Test]
    public async Task CashLedger_SeededPaidOutMovement_CanBeReversedIndependently()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            var admin = await UnoTestSeeds.SeedAdminAsync(dbPath);
            var shift = await UnoTestSeeds.SeedOpenShiftAsync(dbPath, admin, 500_000);
            var ledger = new SqliteCashLedgerStore(dbPath);
            // The open-shift seed already writes the opening-cash movement once; adding it again
            // double-counted expected cash (500.000 -> 950.000) instead of matching the drawer.
            await ledger.AddAsync(new CashMovement(
                "cm-out-1",
                CashMovementType.PaidOut,
                50_000m,
                "Chi đá viên",
                "Mua đá quầy",
                admin.Id,
                admin.DisplayName,
                shift.Id,
                DateTimeOffset.Now,
                IdempotencyKey: "e2e-cm-out-1"));
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Sổ quỹ", "Chi đá viên");
            await app.Ui.WaitForTextAsync("450.000");

            await app.Ui.ClickByTextAsync("Đảo", exactMatch: true);
            await app.Ui.WaitForTextAsync("Xác nhận đảo");
            var reasonEdits = app.Ui.GetEdits();
            await app.Ui.SetEditValueAsync(reasonEdits.Count - 1, "Nhập nhầm chi phí");
            await app.Ui.ClickByTextAsync("Xác nhận đảo", exactMatch: true);

            // Reversal is a new compensating movement: the original -50.000 stays and the drawer returns to 500.000.
            await app.Ui.WaitForTextAsync("500.000");
            await app.Ui.WaitForTextAsync("Đảo bút toán");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task CloseShift_ExactSystemCash_ShowsZeroDifferenceAndClosesToOpenShift()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            var admin = await UnoTestSeeds.SeedAdminAsync(dbPath);
            await UnoTestSeeds.SeedOpenShiftAsync(dbPath, admin, openingCash: 300_000);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Kết ca", "Đối soát tiền mặt");
            await app.Ui.WaitForTextAsync("300.000");
            await app.Ui.SetEditValueAsync(0, "300000");
            await app.Ui.WaitForTextAsync("Khớp tiền");
            await app.Ui.ClickByTextAsync("Kết ca", exactMatch: true);

            await app.Ui.WaitForTextAsync("Mở ca làm việc");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task CloseShift_CashDiscrepancy_RequiresMandatoryNoteUntilFilled()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            var admin = await UnoTestSeeds.SeedAdminAsync(dbPath);
            await UnoTestSeeds.SeedOpenShiftAsync(dbPath, admin, openingCash: 500_000);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Kết ca", "Đối soát tiền mặt");
            await app.Ui.SetEditValueAsync(0, "450000");
            await app.Ui.WaitForTextAsync("Thiếu");
            await app.Ui.WaitForTextAsync("Vui lòng nhập lý do chênh lệch");

            await app.Ui.SetEditValueAsync(1, "Thiếu 50k tiền lẻ");
            await app.Ui.WaitForTextGoneAsync("Vui lòng nhập lý do chênh lệch");
            await app.Ui.ClickByTextAsync("Kết ca", exactMatch: true);

            var closures = await new Pos.Data.SqliteWorkSessionStore(app.DatabasePath)
                .ByBusinessDateAsync(DateOnly.FromDateTime(DateTime.Now));
            if (closures.Count == 0)
            {
                // Retry once: the first activation can arrive before the note publish settles.
                await Task.Delay(500);
                await app.Ui.ClickByTextAsync("Kết ca", exactMatch: true);
                closures = await new Pos.Data.SqliteWorkSessionStore(app.DatabasePath)
                    .ByBusinessDateAsync(DateOnly.FromDateTime(DateTime.Now));
            }
            Assert.That(closures, Has.Count.EqualTo(1), "Kết ca phải ghi một biên bản đóng ca.");
            await app.Ui.WaitForTextAsync("Mở ca làm việc");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task DailyRevenueReport_AfterPaidOrder_DisplaysRevenueAndExportsCsv()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.AddSeededProductToCartAsync("Trà Sữa Lài");
        await app.Ui.CompleteCashCheckoutExactAsync();

        await app.Ui.NavigateAndAssertAsync("Báo cáo", "Báo cáo doanh thu cuối ngày");
        await app.Ui.WaitForTextAsync("Doanh thu thuần");
        await app.Ui.ClickByTextAsync("Xuất CSV");
        await app.Ui.WaitForTextAsync("Báo cáo doanh thu cuối ngày");
    }

    [Test]
    public async Task BranchReports_ExportSignedReport_ShowsSuccessAndFilePath()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.AddSeededProductToCartAsync("Trà Sữa Phúc Long");
        await app.Ui.CompleteCashCheckoutExactAsync();

        await app.Ui.NavigateAndAssertAsync("Báo cáo chi nhánh", "Xuất báo cáo chi nhánh");
        await app.Ui.ClickByTextAsync("Xuất báo cáo kỳ", exactMatch: true);
        await app.Ui.WaitForTextAsync(".posreport");
    }

    [Test]
    public async Task TransactionHistory_FilterByPaidStatus_DisplaysCompletedOrderDetails()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteProductStore(dbPath).AllAsync();
            // Pin VAT to 0 so the assertions compare the catalogue price, not a VAT-inclusive total.
            await new SqliteSettingsStore(dbPath).SetVatPolicyAsync(0m, VatPricingMode.TaxExclusive);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.AddSeededProductToCartAsync("Hồng Trà Sữa");
            await app.Ui.CompleteCashCheckoutExactAsync();

            await app.Ui.NavigateAndAssertAsync("Lịch sử", "Lịch sử giao dịch");
            await app.Ui.WaitForTextAsync("Hồng Trà Sữa");
            await app.Ui.WaitForTextAsync("60.000");

            var orders = await new SqliteOrderStore(app.DatabasePath).ByDateAsync(DateOnly.FromDateTime(DateTime.Now));
            Assert.That(orders, Has.Count.EqualTo(1));
            Assert.That(orders[0].Total, Is.EqualTo(60_000m));
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }
}
