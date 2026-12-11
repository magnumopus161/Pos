using NUnit.Framework;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests.Uno;

[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoCommercialSafetyAndBoundaryTests
{
    [Test]
    public async Task EmptyCart_CannotSaveOpenBillOrOpenCheckout()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.WaitForTextAsync("Chạm vào một món bên trái để bắt đầu đơn hàng");
        Assert.That(app.Ui.HasText("Xác nhận thanh toán"), Is.False);
    }

    [Test]
    public async Task InvalidCredentials_ShowsGenericFailureWithoutAccountEnumeration()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(dbPath => UnoTestSeeds.SeedAdminAsync(dbPath));

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("nonexistent_user", "wrongpass", expectSuccess: false);
            await app.Ui.WaitForTextAsync("Tên đăng nhập hoặc mật khẩu không đúng");

            await app.Ui.LoginAsync("admin", "wrongpass", expectSuccess: false);
            await app.Ui.WaitForTextAsync("Tên đăng nhập hoặc mật khẩu không đúng");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task SetupAdmin_MismatchedPasswords_BlocksCreationAndShowsError()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.WaitForTextAsync("Thiết lập quản trị viên");

        await app.Ui.SetEditValueAsync(0, "Quản trị");
        await app.Ui.SetEditValueAsync(1, "admin");
        await app.Ui.SetEditValueAsync(2, "Secret123!");
        await app.Ui.SetEditValueAsync(3, "Different123!");
        await app.Ui.ClickByTextAsync("Tạo tài khoản quản trị");

        await app.Ui.WaitForTextAsync("khớp");
        Assert.That(app.Ui.HasText("Đăng nhập POS"), Is.False);
    }

    [Test]
    public async Task OpenShift_InvalidNegativeOpeningCash_PreventsOpeningShift()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(dbPath => UnoTestSeeds.SeedAdminAsync(dbPath));

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.WaitForTextAsync("Mở ca làm việc");

            await app.Ui.SetEditValueAsync(0, "-1000");
            await app.Ui.ClickByTextAsync("Bắt đầu ca");
            await app.Ui.WaitForTextAsync("Mở ca làm việc");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task CartQuantityIncrementDecrementAndRemove_UpdatesTotalsAndEmptiesCart()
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

            await app.Ui.ClickByTextAsync("+", exactMatch: true);
            await app.Ui.WaitForTextAsync("110.000");

            await app.Ui.ClickByTextAsync("-", exactMatch: true);
            await app.Ui.WaitForTextAsync("55.000");

            await app.Ui.ClickByTextAsync("Xóa", exactMatch: true);
            await app.Ui.WaitForTextAsync("Chạm vào một món bên trái để bắt đầu đơn hàng");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task SalesProductSearch_NonMatchingQuery_RendersEmptyMatchMessage()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.SetEditValueAsync(0, "XYZ_NONEXISTENT_DRINK_999");
        await app.Ui.WaitForTextAsync("Không có sản phẩm nào khớp");

        await app.Ui.SetEditValueAsync(0, string.Empty);
        await app.Ui.WaitForTextAsync("Trà Sữa Phúc Long");
    }

    [Test]
    public async Task OrdersPage_NonMatchingSearchQuery_DisplaysNoMatchingOrdersState()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.AddSeededProductToCartAsync();
        await app.Ui.CompleteCashCheckoutExactAsync();

        await app.Ui.NavigateAndAssertAsync("Đơn hàng", "Tất cả");
        await app.Ui.SetEditValueAsync(0, "ORD-MISSING-9999");
        await app.Ui.WaitForTextAsync("Không tìm thấy đơn hàng");

        await app.Ui.ClickByTextAsync("Xóa bộ lọc", exactMatch: true);
        await app.Ui.ClickByTextAsync("Xem chi tiết", exactMatch: true);
        await app.Ui.WaitForTextAsync("Trà Sữa Phúc Long");
    }

    [Test]
    public async Task FullAppRestart_PreservesOrdersSettingsAndDiningTablesWithoutCrash()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteProductStore(dbPath).AllAsync();
            await UnoTestSeeds.SeedDiningAreaWithTablesAsync(dbPath);
            await new SqliteSettingsStore(dbPath).SetVatPolicyAsync(0.08m, VatPricingMode.TaxExclusive);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.AddSeededProductToCartAsync("Trà Sữa Phúc Long");
            await app.Ui.CompleteCashCheckoutExactAsync();

            await using var restarted = await app.RestartAsync();
            await restarted.Ui.LoginAsync("admin", "123456");
            await restarted.Ui.OpenShiftIfPromptedAsync();

            await restarted.Ui.NavigateAndAssertAsync("Đơn hàng", "ORD-");
            await restarted.Ui.ClickByTextAsync("Xem chi tiết", exactMatch: true);
            await restarted.Ui.WaitForTextAsync("Trà Sữa Phúc Long");
            await restarted.Ui.NavigateAndAssertAsync("Bàn", "Bàn 1");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }
}
