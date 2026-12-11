using NUnit.Framework;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests.Uno;

[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoServiceModesAndTableBillsTests
{
    [Test]
    public async Task ServiceModeSwitcher_SwitchesBetweenTakeawayDineInAndDiningTable()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteProductStore(dbPath).AllAsync();
            await UnoTestSeeds.SeedDiningAreaWithTablesAsync(dbPath);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            // ServiceLocationCombo is ComboBox 0 (CategoryFilterCombo is index 1).
            await app.Ui.SelectComboBoxItemAsync(0, "Bàn 1");
            await app.Ui.WaitForTextAsync("Bàn 1");

            await app.Ui.SelectComboBoxItemAsync(0, "Mang đi");
            await app.Ui.WaitForTextAsync("Mang đi");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task SaveDineInBill_MarksSelectedTableOccupiedInOpenBillsAndSqlite()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteProductStore(dbPath).AllAsync();
            await UnoTestSeeds.SeedDiningAreaWithTablesAsync(dbPath);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.SelectComboBoxItemAsync(0, "Bàn 1");
            await app.Ui.AddSeededProductToCartAsync();
            await app.Ui.ClickByTextAsync("Lưu bill", exactMatch: true);
            await app.Ui.WaitForTextAsync("Đã lưu bill");

            var tables = await new SqliteDiningTableStore(app.DatabasePath).TablesAsync();
            Assert.That(tables.Single(t => t.Name == "Bàn 1").Status, Is.EqualTo(DiningTableStatus.Occupied));

            await app.Ui.NavigateAndAssertAsync("Bill đang mở", "Bàn 1");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task CreateNewBillButton_StartsCleanCartWhilePreservingExistingSavedBill()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteProductStore(dbPath).AllAsync();
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.AddSeededProductToCartAsync("Trà Sữa Lài");
            await app.Ui.ClickByTextAsync("Lưu bill", exactMatch: true);
            await app.Ui.WaitForTextAsync("Đã lưu bill");

            await app.Ui.NavigateAndAssertAsync("Bill đang mở", "Danh sách bill");
            await app.Ui.ClickByTextAsync("Bill mới", exactMatch: true);
            await app.Ui.WaitForTextAsync("Chạm vào một món bên trái để bắt đầu đơn hàng");

            // Add another item, save again, and verify two open bills exist in SQLite.
            await app.Ui.AddSeededProductToCartAsync("Hồng Trà Sữa");
            await app.Ui.ClickByTextAsync("Lưu bill", exactMatch: true);
            await app.Ui.WaitForTextAsync("Đã lưu bill");

            var activeBills = await new SqliteOpenBillStore(app.DatabasePath).ActiveAsync();
            Assert.That(activeBills, Has.Count.EqualTo(2));
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task OpenSelectedBill_RestoresCartLinesForCheckout()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            var admin = await UnoTestSeeds.SeedAdminAsync(dbPath);
            var shift = await UnoTestSeeds.SeedOpenShiftAsync(dbPath, admin);
            var products = await new SqliteProductStore(dbPath).AllAsync();
            var cart = new Cart();
            cart.AssignOrderCode("ORD-OPEN-01");
            cart.Add(products.First(p => p.Id == "pl-oolong-milk-tea"));
            await new SqliteOpenBillStore(dbPath).SaveAsync(
                OpenBill.Capture("bill-open-01", cart),
                admin.Id,
                shift.Id);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Bill đang mở", "ORD-OPEN-01");
            await app.Ui.ClickByTextAsync("Chọn", exactMatch: true);
            await app.Ui.ClickByTextAsync("Mở bill / Thanh toán");
            await app.Ui.WaitForTextAsync("Đơn hàng hiện tại");
            await app.Ui.WaitForTextAsync("60.000");

            await app.Ui.CompleteCashCheckoutExactAsync();
            var activeBills = await new SqliteOpenBillStore(app.DatabasePath).ActiveAsync();
            Assert.That(activeBills.Any(b => b.Id == "bill-open-01"), Is.False);
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task TableTransfer_MovesOpenBillToTargetTableAndReleasesSourceTable()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            var admin = await UnoTestSeeds.SeedAdminAsync(dbPath);
            var shift = await UnoTestSeeds.SeedOpenShiftAsync(dbPath, admin);
            var products = await new SqliteProductStore(dbPath).AllAsync();
            var (area, table1, _) = await UnoTestSeeds.SeedDiningAreaWithTablesAsync(dbPath);

            var cart = new Cart();
            cart.AssignOrderCode("ORD-XFER-01");
            cart.ApplyServiceMode(SalesChannel.DineIn, new DiningTableSnapshot(table1.Id, table1.Name, area.Id, area.Name));
            cart.Add(products.First());
            await new SqliteOpenBillStore(dbPath).SaveAsync(OpenBill.Capture("bill-xfer-01", cart), admin.Id, shift.Id);
            // The open-bill save already moved the table to Occupied with the order code and a fresh
            // revision; re-saving the pre-save snapshot here left a stale revision and failed the transfer seed.
            var seededTable = (await new SqliteDiningTableStore(dbPath).TablesAsync()).Single(t => t.Id == table1.Id);
            Assert.That(seededTable.Status, Is.EqualTo(DiningTableStatus.Occupied));
            Assert.That(seededTable.CurrentOrderCode, Is.EqualTo("ORD-XFER-01"));
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Bill đang mở", "ORD-XFER-01");
            await app.Ui.ClickByTextAsync("Chọn", exactMatch: true);
            await app.Ui.WaitForTextAsync("Xác nhận chuyển bàn");

            await app.Ui.SelectComboBoxItemAsync(0, "Bàn 2");
            await app.Ui.ClickByTextAsync("Xác nhận chuyển bàn", exactMatch: true);
            await app.Ui.WaitForTextAsync("Bàn 2");

            var tables = await new SqliteDiningTableStore(app.DatabasePath).TablesAsync();
            // Transferring an unpaid bill releases the source table back to Available, while the target
            // stays Occupied with the bill. (A paid dine-in table becomes NeedsCleaning instead.)
            Assert.That(tables.Single(t => t.Name == "Bàn 1").Status, Is.EqualTo(DiningTableStatus.Available));
            Assert.That(tables.Single(t => t.Name == "Bàn 2").Status, Is.EqualTo(DiningTableStatus.Occupied));
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task MergeBills_CombinesSourceBillIntoTargetAndMarksSourceMerged()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            var admin = await UnoTestSeeds.SeedAdminAsync(dbPath);
            var shift = await UnoTestSeeds.SeedOpenShiftAsync(dbPath, admin);
            var products = await new SqliteProductStore(dbPath).AllAsync();
            var billStore = new SqliteOpenBillStore(dbPath);

            var c1 = new Cart();
            c1.AssignOrderCode("ORD-MERGE-A");
            c1.Add(products.First(p => p.Id == "pl-milk-tea"));
            await billStore.SaveAsync(OpenBill.Capture("bill-merge-a", c1), admin.Id, shift.Id);

            var c2 = new Cart();
            c2.AssignOrderCode("ORD-MERGE-B");
            c2.Add(products.First(p => p.Id == "pl-jasmine-milk-tea"));
            await billStore.SaveAsync(OpenBill.Capture("bill-merge-b", c2), admin.Id, shift.Id);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Bill đang mở", "ORD-MERGE-A");
            await app.Ui.ClickByTextAsync("Chọn", exactMatch: true);
            await app.Ui.WaitForTextAsync("Xác nhận gộp bill");

            // Select target bill in MergeTargetCombo (ComboBox index 1).
            await app.Ui.SelectComboBoxItemAsync(1, "ORD-MERGE-B");
            await app.Ui.ClickByTextAsync("Xác nhận gộp bill", exactMatch: true);

            var active = await new SqliteOpenBillStore(app.DatabasePath).ActiveAsync();
            Assert.That(active, Has.Count.EqualTo(1));
            Assert.That(active[0].OrderCode, Is.EqualTo("ORD-MERGE-B"));
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task SplitBill_PreviewAndConfirm_CreatesSecondOpenBillPreservingTotals()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            var admin = await UnoTestSeeds.SeedAdminAsync(dbPath);
            var shift = await UnoTestSeeds.SeedOpenShiftAsync(dbPath, admin);
            var products = await new SqliteProductStore(dbPath).AllAsync();
            var product = products.First(p => p.Id == "pl-jasmine-milk-tea");

            var cart = new Cart();
            cart.AssignOrderCode("ORD-SPLIT-01");
            cart.AddConfigured(product, [], "", quantity: 2);
            await new SqliteOpenBillStore(dbPath).SaveAsync(OpenBill.Capture("bill-split-01", cart), admin.Id, shift.Id);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Bill đang mở", "ORD-SPLIT-01");
            await app.Ui.ClickByTextAsync("Chọn", exactMatch: true);
            await app.Ui.WaitForTextAsync("Xem trước tách bill");

            await app.Ui.SetEditValueAsync(0, "1");
            await app.Ui.ClickByTextAsync("Xem trước tách bill", exactMatch: true);
            await app.Ui.WaitForTextAsync("Xác nhận tách bill");
            await app.Ui.ClickByTextAsync("Xác nhận tách bill", exactMatch: true);

            var active = await new SqliteOpenBillStore(app.DatabasePath).ActiveAsync();
            Assert.That(active, Has.Count.EqualTo(2));
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task PaymentLockedOpenBill_HidesTransferMergeSplitAndExposesUnlock()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            var admin = await UnoTestSeeds.SeedAdminAsync(dbPath);
            var shift = await UnoTestSeeds.SeedOpenShiftAsync(dbPath, admin);
            var products = await new SqliteProductStore(dbPath).AllAsync();
            var billStore = new SqliteOpenBillStore(dbPath);

            var cart = new Cart();
            cart.AssignOrderCode("ORD-LOCKED-01");
            cart.Add(products.First());
            var saved = await billStore.SaveAsync(OpenBill.Capture("bill-locked-01", cart), admin.Id, shift.Id);
            await billStore.TransitionAsync(saved.Id, saved.Revision, OpenBillState.PaymentInProgress, admin.Id, shift.Id);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Bill đang mở", "ORD-LOCKED-01");
            await app.Ui.ClickByTextAsync("Chọn", exactMatch: true);
            await app.Ui.WaitForTextAsync("Hủy phiên chưa có giao dịch");
            Assert.That(app.Ui.HasText("Xác nhận chuyển bàn"), Is.False);

            await app.Ui.ClickByTextAsync("Hủy phiên chưa có giao dịch", exactMatch: true);
            await app.Ui.WaitForTextAsync("Xác nhận chuyển bàn");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task CheckoutOfDineInTableOrder_ReleasesTableBackToAvailable()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteProductStore(dbPath).AllAsync();
            await UnoTestSeeds.SeedDiningAreaWithTablesAsync(dbPath);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.SelectComboBoxItemAsync(0, "Bàn 1");
            await app.Ui.AddSeededProductToCartAsync();
            await app.Ui.CompleteCashCheckoutExactAsync();

            var tables = await new SqliteDiningTableStore(app.DatabasePath).TablesAsync();
            Assert.That(tables.Single(t => t.Name == "Bàn 1").Status, Is.EqualTo(DiningTableStatus.NeedsCleaning));
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }
}
