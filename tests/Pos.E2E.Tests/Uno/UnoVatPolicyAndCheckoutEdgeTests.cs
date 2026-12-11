using NUnit.Framework;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests.Uno;

[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoVatPolicyAndCheckoutEdgeTests
{
    [Test]
    public async Task TaxExclusiveVat8Percent_AddsVatOnTopAndPersistsToOrder()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteProductStore(dbPath).AllAsync();
            await new SqliteSettingsStore(dbPath).SetVatPolicyAsync(0.08m, VatPricingMode.TaxExclusive);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            // Trà Sữa Lài base price = 55.000 đ + 8% = 59.400 đ (4.400 đ VAT)
            await app.Ui.AddSeededProductToCartAsync("Trà Sữa Lài");
            await app.Ui.WaitForTextAsync("4.400");
            await app.Ui.WaitForTextAsync("59.400");

            await app.Ui.CompleteCashCheckoutExactAsync();
            var orders = await new SqliteOrderStore(app.DatabasePath).ByDateAsync(DateOnly.FromDateTime(DateTime.Now));
            Assert.That(orders, Has.Count.EqualTo(1));
            Assert.That(orders[0].VatMode, Is.EqualTo(VatPricingMode.TaxExclusive));
            Assert.That(orders[0].Tax, Is.EqualTo(4_400m));
            Assert.That(orders[0].Total, Is.EqualTo(59_400m));
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task TaxInclusiveVat10Percent_ExtractsTaxWithoutIncreasingTotal()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteProductStore(dbPath).AllAsync();
            await new SqliteSettingsStore(dbPath).SetVatPolicyAsync(0.10m, VatPricingMode.TaxInclusive);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            // 55.000 đ VAT-inclusive 10% => VAT = round(55000 * 10 / 110) = 5.000 đ, Total = 55.000 đ
            await app.Ui.AddSeededProductToCartAsync("Trà Sữa Lài");
            await app.Ui.WaitForTextAsync("5.000");
            await app.Ui.WaitForTextAsync("55.000");

            await app.Ui.CompleteCashCheckoutExactAsync();
            var orders = await new SqliteOrderStore(app.DatabasePath).ByDateAsync(DateOnly.FromDateTime(DateTime.Now));
            Assert.That(orders, Has.Count.EqualTo(1));
            Assert.That(orders[0].VatMode, Is.EqualTo(VatPricingMode.TaxInclusive));
            Assert.That(orders[0].Tax, Is.EqualTo(5_000m));
            Assert.That(orders[0].Total, Is.EqualTo(55_000m));
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task ZeroPercentVat_HidesTransactionalVatRowAndChargesExactSubtotal()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteProductStore(dbPath).AllAsync();
            await new SqliteSettingsStore(dbPath).SetVatPolicyAsync(0m, VatPricingMode.TaxExclusive);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.AddSeededProductToCartAsync("Trà Sữa Lài");
            await app.Ui.WaitForTextAsync("55.000");
            Assert.That(app.Ui.HasText("VAT ("), Is.False);

            await app.Ui.CompleteCashCheckoutExactAsync();
            var orders = await new SqliteOrderStore(app.DatabasePath).ByDateAsync(DateOnly.FromDateTime(DateTime.Now));
            Assert.That(orders[0].Tax, Is.EqualTo(0m));
            Assert.That(orders[0].Total, Is.EqualTo(55_000m));
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task Settings_ChangeVatRateAndMode_ShowsConfirmationAndPersistsAcrossRestart()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Cài đặt", "Chính sách thuế VAT toàn cửa hàng");

        // Rate change first: no confirmation is required while the pricing mode is unchanged.
        var edits = app.Ui.GetEdits();
        await app.Ui.SetEditValueAsync(edits.Count - 1, "8");

        // Now switch the pricing mode, which is a money-side change and must be confirmed.
        await app.Ui.SetComboBoxSelectionAsync(0, "Giá đã bao gồm VAT");
        await app.Ui.ClickByTextAsync("Lưu VAT", exactMatch: true);
        await app.Ui.WaitForTextAsync("Xác nhận đổi cách tính");
        await app.Ui.ClickByTextAsync("Xác nhận đổi cách tính", exactMatch: true);
        await app.Ui.WaitForTextAsync("Đã lưu chính sách VAT");

        var saved = await new SqliteSettingsStore(app.DatabasePath).GetVatPolicyAsync();
        Assert.That(saved.Rate, Is.EqualTo(0.08m));
        Assert.That(saved.Mode, Is.EqualTo(VatPricingMode.TaxInclusive));

        await using var restarted = await app.RestartAsync();
        await restarted.Ui.LoginAsync("admin", "123456");
        await restarted.Ui.OpenShiftIfPromptedAsync();

        var reloaded = await new SqliteSettingsStore(restarted.DatabasePath).GetVatPolicyAsync();
        Assert.That(reloaded.Rate, Is.EqualTo(0.08m));
        Assert.That(reloaded.Mode, Is.EqualTo(VatPricingMode.TaxInclusive));
    }

    [Test]
    public async Task Checkout_QuickCashAndKeypad_ComputeExactChangeDue()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteProductStore(dbPath).AllAsync();
            await new SqliteSettingsStore(dbPath).SetVatPolicyAsync(0m, VatPricingMode.TaxExclusive);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.AddSeededProductToCartAsync("Trà Sữa Phúc Long");
            await app.Ui.ClickByTextAsync("Thanh toán", exactMatch: true);
            await app.Ui.WaitForTextAsync("Xác nhận thanh toán");

            await app.Ui.ClickByTextAsync("100k", exactMatch: true);
            await app.Ui.WaitForTextAsync("40.000");

            await app.Ui.ClickByTextAsync("Xác nhận thanh toán", exactMatch: true);
            await app.Ui.WaitForAnyTextAsync(["In lại", "Đơn hàng hiện tại"]);

            var orders = await new SqliteOrderStore(app.DatabasePath).ByDateAsync(DateOnly.FromDateTime(DateTime.Now));
            Assert.That(orders[0].Tendered, Is.EqualTo(100_000m));
            Assert.That(orders[0].Change, Is.EqualTo(40_000m));
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task Checkout_InsufficientCash_BlocksPaymentCompletion()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteProductStore(dbPath).AllAsync();
            await new SqliteSettingsStore(dbPath).SetVatPolicyAsync(0m, VatPricingMode.TaxExclusive);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            // 60.000 đ item < 50k quick amount
            await app.Ui.AddSeededProductToCartAsync("Trà Sữa Phúc Long");
            await app.Ui.ClickByTextAsync("Thanh toán", exactMatch: true);
            await app.Ui.WaitForTextAsync("Xác nhận thanh toán");

            await app.Ui.ClickByTextAsync("50k", exactMatch: true);
            await app.Ui.WaitForTextAsync("Nhập đủ tiền khách đưa");

            var orders = await new SqliteOrderStore(app.DatabasePath).ByDateAsync(DateOnly.FromDateTime(DateTime.Now));
            Assert.That(orders, Is.Empty);
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task Checkout_OrderNoteModal_PersistsNoteOntoCompletedOrder()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.AddSeededProductToCartAsync();
        await app.Ui.ClickByTextAsync("Thanh toán", exactMatch: true);
        await app.Ui.WaitForTextAsync("Xác nhận thanh toán");

        await app.Ui.ClickByTextAsync("Ghi chú đơn", exactMatch: true);
        await app.Ui.WaitForTextAsync("Lưu ghi chú");
        var edits = app.Ui.GetEdits();
        await app.Ui.SetEditValueAsync(edits.Count - 1, "Giao quầy số 2");
        await app.Ui.ClickByTextAsync("Lưu ghi chú", exactMatch: true);
        await app.Ui.WaitForTextAsync("Giao quầy số 2");

        await app.Ui.ClickByTextAsync("Vừa đủ", exactMatch: true);
        await app.Ui.ClickByTextAsync("Xác nhận thanh toán", exactMatch: true);
        await app.Ui.WaitForAnyTextAsync(["In lại", "Đơn hàng hiện tại"]);

        var orders = await new SqliteOrderStore(app.DatabasePath).ByDateAsync(DateOnly.FromDateTime(DateTime.Now));
        Assert.That(orders, Has.Count.EqualTo(1));
        Assert.That(orders[0].Note, Does.Contain("Giao quầy số 2"));
    }

    [Test]
    public async Task Checkout_ManualCardPayment_RequiresReferenceAndConfirmationCheckbox()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteProductStore(dbPath).AllAsync();
            await new SqliteSettingsStore(dbPath).SetVatPolicyAsync(0m, VatPricingMode.TaxExclusive);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.AddSeededProductToCartAsync("Trà Sữa Lài");
            await app.Ui.ClickByTextAsync("Thanh toán", exactMatch: true);
            await app.Ui.WaitForTextAsync("Xác nhận thanh toán");

            await app.Ui.ClickByTextAsync("Thẻ", exactMatch: true);
            if (!app.Ui.HasText("Mã duyệt / tham chiếu"))
            {
                // First tap can land while the method list is still realising on a fresh checkout page.
                await Task.Delay(400);
                await app.Ui.ClickByTextAsync("Thẻ", exactMatch: true);
            }
            await app.Ui.WaitForTextAsync("Mã duyệt / tham chiếu");

            var cardEdits = app.Ui.GetEdits();
            await app.Ui.SetEditValueAsync(cardEdits.Count - 1, "AUTH-998877");
            await app.Ui.ClickByTextAsync("Thiết bị/ứng dụng đã báo giao dịch thành công");
            await app.Ui.ClickByTextAsync("Xác nhận thanh toán", exactMatch: true);
            await app.Ui.WaitForAnyTextAsync(["In lại", "Đơn hàng hiện tại"]);

            var orders = await new SqliteOrderStore(app.DatabasePath).ByDateAsync(DateOnly.FromDateTime(DateTime.Now));
            Assert.That(orders, Has.Count.EqualTo(1));
            Assert.That(orders[0].Method, Is.EqualTo(PaymentMethod.Card));
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task Checkout_ReturnToSales_PreservesCartWithoutPersistingOrder()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.AddSeededProductToCartAsync("Trà Sữa Phúc Long");
        await app.Ui.ClickByTextAsync("Thanh toán", exactMatch: true);
        await app.Ui.WaitForTextAsync("Quay lại bán hàng");

        await app.Ui.ReturnToSalesFromCheckoutAsync();
        await app.Ui.WaitForTextAsync("Trà Sữa Phúc Long");

        var orders = await new SqliteOrderStore(app.DatabasePath).ByDateAsync(DateOnly.FromDateTime(DateTime.Now));
        Assert.That(orders, Is.Empty);
    }
}
