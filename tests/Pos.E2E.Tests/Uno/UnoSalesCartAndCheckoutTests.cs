using NUnit.Framework;
using SQLite;

namespace Pos.E2E.Tests.Uno;

[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoSalesCartAndCheckoutTests
{
    private static readonly string[] SeededProductImages =
    [
        "phuc-long-milk-tea.jpg",
        "oolong-milk-tea.jpg",
        "chocolate-milk-tea.jpg",
        "black-milk-tea.jpg",
        "matcha-milk-tea.jpg",
        "jasmine-milk-tea.jpg",
        "longan-lotus-milk-tea.jpg",
        "oolong-jasmine-konjac-milk-tea.jpg"
    ];

    [Test]
    public async Task OrderScreen_DisplaysSeededProducts_AndAllEightProductAssetsExist()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.WaitForTextAsync("Trà Sữa Phúc Long");
        await app.Ui.WaitForTextAsync("Trà Ô Long Sữa");

        var productAssetsDir = Path.Combine(app.AssetsDirectory, "img", "products");
        foreach (var file in SeededProductImages)
        {
            var full = Path.Combine(productAssetsDir, file);
            Assert.That(File.Exists(full), Is.True, $"Missing product image asset: {full}");
            Assert.That(new FileInfo(full).Length, Is.GreaterThan(1024), $"Image asset appears empty/corrupted: {full}");
        }

        Assert.That(app.IsRunning, Is.True);
    }

    [Test]
    public async Task OrderScreen_SearchAndAddToCart_UpdatesTotals()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.WaitForTextAsync("Trà Sữa Phúc Long");
        await app.Ui.SetEditValueAsync(0, "Matcha");
        await app.Ui.AddSeededProductToCartAsync("Trà Sữa Matcha");

        var texts = await app.Ui.WaitForAnyTextAsync(["69.000", "69,000"]);
        Assert.That(texts.Any(t => t.Contains("Chạm vào một món bên trái", StringComparison.Ordinal)), Is.False);
    }

    [Test]
    public async Task OrderScreen_CartQuantityIncrementDecrementAndRemove_UpdatesCart()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.AddSeededProductToCartAsync("Trà Sữa Phúc Long");
        await app.Ui.WaitForAnyTextAsync(["60.000", "60,000"]);

        await app.Ui.ClickByTextAsync("+", exactMatch: true);
        await app.Ui.WaitForAnyTextAsync(["120.000", "120,000"]);

        await app.Ui.ClickByTextAsync("-", exactMatch: true);
        await app.Ui.WaitForAnyTextAsync(["60.000", "60,000"]);

        await app.Ui.ClickByTextAsync("Xóa", exactMatch: true);
        await app.Ui.WaitForTextAsync("Chạm vào một món bên trái để bắt đầu đơn hàng");
    }

    [Test]
    public async Task OrderScreen_ClearCart_RestoresEmptyState()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.AddSeededProductToCartAsync("Trà Sữa Phúc Long");
        await app.Ui.WaitForAnyTextAsync(["60.000", "60,000"]);

        // Remove line and verify cart returns to empty guidance state cleanly.
        await app.Ui.ClickByTextAsync("Xóa", exactMatch: true);
        await app.Ui.WaitForTextAsync("Chạm vào một món bên trái để bắt đầu đơn hàng");
    }

    [Test]
    public async Task OrderScreen_CheckoutCash_CompletesOrderAndPersistsInSqlite()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.AddSeededProductToCartAsync("Trà Sữa Phúc Long");
        await app.Ui.WaitForAnyTextAsync(["60.000", "60,000"]);

        await app.Ui.CompleteCashCheckoutExactAsync();

        var db = new SQLiteAsyncConnection(app.DatabasePath, SQLiteOpenFlags.ReadOnly);
        try
        {
            var count = await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM orders");
            Assert.That(count, Is.GreaterThanOrEqualTo(1), "Completed cash checkout should persist an order row in SQLite.");
        }
        finally
        {
            await db.CloseAsync();
        }
    }

    [Test]
    public async Task OrderScreen_CheckoutCashWithChange_CalculatesChangeDue()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.AddSeededProductToCartAsync("Trà Sữa Phúc Long");
        await app.Ui.WaitForAnyTextAsync(["60.000", "60,000"]);

        await app.Ui.ClickByTextAsync("Thanh toán", exactMatch: true);
        await app.Ui.WaitForTextAsync("Phương thức thanh toán");
        await app.Ui.ClickByTextAsync("100k", exactMatch: true);

        await app.Ui.WaitForAnyTextAsync(["35.200", "35,200"]);
        await app.Ui.ClickByTextAsync("Xác nhận thanh toán", exactMatch: true);
        await app.Ui.WaitForAnyTextAsync(["In lại", "Đơn hàng hiện tại"]);
    }

    [Test]
    public async Task OrderScreen_CheckoutPaymentMethodTabs_RenderAllSections()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.AddSeededProductToCartAsync("Trà Sữa Phúc Long");
        await app.Ui.ClickByTextAsync("Thanh toán", exactMatch: true);
        await app.Ui.WaitForTextAsync("Phương thức thanh toán");

        await app.Ui.WaitForTextAsync("Chi tiết đơn hàng");
        await app.Ui.WaitForTextAsync("Tiền thối lại");
        await app.Ui.ClickByTextAsync("Quay lại bán hàng");
        await app.Ui.WaitForTextAsync("Đơn hàng hiện tại");
    }
}
