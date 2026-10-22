using System.Security.Cryptography;
using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests;

public sealed partial class WebViewLanTwoDeviceTests
{
    [TestCase("combo")]
    [TestCase("price-override")]
    [TestCase("inventory-override")]
    [TestCase("kitchen-sent")]
    [Category("LanUnsupportedDraftUi")]
    public async Task Windows_client_shared_sales_page_refuses_unsupported_draft_context_before_server_write(string context)
    {
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        await using var f = await PairFixture.CreateAsync(new Dictionary<string, string>
        { ["POS_LICENSE_PUBLIC_KEY_PEM"] = signer.ExportSubjectPublicKeyInfoPem() });
        var now = DateTimeOffset.UtcNow;
        var entitlement = new LicenseEntitlement("lan-unsupported-ui-" + context, "LAN feature E2E",
            now.AddDays(-1), now.AddDays(30), 14,
            Modules: [LicenseModules.Sales, LicenseModules.Backup, LicenseModules.Tables,
                LicenseModules.Kitchen, LicenseModules.Inventory, LicenseModules.Reports],
            LastPaidOrderReference: "SYNTHETIC-LAN-UNSUPPORTED-" + context.ToUpperInvariant());
        await ImportLanUiLicenseAsync(f, entitlement, signer, "unsupported-ui-" + context);

        switch (context)
        {
            case "combo":
                await new SqliteComboStore(f.Database).SaveAsync(new ComboProduct(
                    "lan-unsupported-combo", "LAN unsupported combo", 40_000m, 0,
                    Slots: [new ComboSlot("lan-unsupported-slot", "Đồ uống", 1, 0,
                        EligibleProductIds: [CoffeeId], AllowProductOptions: false)]));
                break;
            case "kitchen-sent":
                await new SqliteKitchenTicketStore(f.Database).SaveStationAsync(
                    KitchenStation.Create("LAN E2E bar", isDefault: true));
                break;
            case "inventory-override":
                await new SqliteInventoryStore(f.Database).SaveIngredientAsync(
                    new Ingredient("lan-ui-empty-flour", "LAN UI flour", "g", "Dry", 0m));
                await new SqliteInventoryStore(f.Database).SaveRecipeAsync(new RecipeItem(
                    "lan-ui-coffee-recipe", RecipeTargetType.Product, CoffeeId, "lan-ui-empty-flour", 1m));
                await new SqliteSettingsStore(f.Database).SetFeatureToggleSettingsAsync(new FeatureToggleSettings(
                    InventoryEnabled: true, RecipeEnabled: true, StockAlertsEnabled: true,
                    HardBlockOutOfStock: false, AllowNegativeStock: true));
                break;
        }

        var client = await f.StartClientAsync();
        try
        {
            switch (context)
            {
                case "combo":
                {
                    await client.Page.Locator("button[data-target='combo-configurator']")
                        .Filter(new() { HasText = "LAN unsupported combo" }).ClickAsync();
                    var combo = client.Page.Locator("dialog#combo-configurator");
                    await combo.Locator($"button[data-product-id='{CoffeeId}']").ClickAsync();
                    await combo.GetByRole(AriaRole.Button, new() { Name = "Thêm combo", Exact = true }).ClickAsync();
                    await Assertions.Expect(combo).ToBeHiddenAsync();
                    break;
                }
                case "price-override":
                {
                    await PairFixture.AddItemToCartAsync(client.Page, CoffeeName);
                    await client.Page.GetByRole(AriaRole.Button,
                        new() { Name = $"Đổi giá {CoffeeName}", Exact = true }).ClickAsync();
                    var editor = client.Page.Locator("dialog#price-override-editor");
                    await editor.Locator("#override-unit-price").FillAsync("15000");
                    await editor.Locator("#override-reason").FillAsync("Synthetic LAN override E2E");
                    await editor.GetByRole(AriaRole.Button, new() { Name = "Xác nhận đổi giá", Exact = true }).ClickAsync();
                    await Assertions.Expect(editor).ToBeHiddenAsync();
                    break;
                }
                case "inventory-override":
                {
                    await client.Page.GetByRole(AriaRole.Button).Filter(new() { HasText = CoffeeName }).First.ClickAsync();
                    var editor = client.Page.Locator("dialog#product-configurator");
                    var add = editor.GetByRole(AriaRole.Button, new() { Name = "Thêm vào giỏ", Exact = true });
                    await add.ClickAsync();
                    var reason = editor.Locator("#stock-product-reason");
                    await Assertions.Expect(reason).ToBeVisibleAsync();
                    await reason.FillAsync("Synthetic approved stock shortage");
                    await add.ClickAsync();
                    await Assertions.Expect(editor).ToBeHiddenAsync();
                    await Assertions.Expect(client.Page.GetByText("Đã duyệt vượt tồn", new() { Exact = true })).ToBeVisibleAsync();
                    break;
                }
                case "kitchen-sent":
                {
                    await PairFixture.AddItemToCartAsync(client.Page, CoffeeName);
                    var send = client.Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Gửi bar/bếp" });
                    await send.ClickAsync();
                    await Assertions.Expect(send).ToContainTextAsync("Đã gửi 1 phiếu");
                    var tickets = await new SqliteKitchenTicketStore(f.Database).RecentTicketsAsync();
                    Assert.That(tickets, Has.Count.EqualTo(1));
                    Assert.That(tickets.Single().Kind, Is.EqualTo(KitchenTicketKind.New));
                    Assert.That(tickets.Single().Lines.Single().Status, Is.EqualTo(PreparationLineStatus.Sent));
                    break;
                }
                default:
                    throw new ArgumentOutOfRangeException(nameof(context), context, "Unknown unsupported LAN draft test case.");
            }

            await AssertUnsupportedDraftRejectedAsync(f, client.Page);
            if (context == "inventory-override")
                Assert.That(await new SqliteInventoryStore(f.Database).MovementsAsync(), Is.Empty,
                    "An uncommitted Client stock override must not create inventory movements.");
            if (context == "kitchen-sent")
                Assert.That(await new SqliteKitchenTicketStore(f.Database).RecentTicketsAsync(), Has.Count.EqualTo(1),
                    "The draft refusal must not duplicate or erase the explicitly sent kitchen ticket.");
        }
        catch
        {
            await client.CaptureAsync("lan-unsupported-draft-ui-" + context + "-failure");
            throw;
        }
    }

    private static async Task AssertUnsupportedDraftRejectedAsync(PairFixture f, IPage page)
    {
        var before = f.Counts();
        await page.EvaluateAsync("() => Blazor.navigateTo('/bills')");
        var error = page.GetByRole(AriaRole.Alert).First;
        await Assertions.Expect(error).ToContainTextAsync(
            "Luồng combo, override và bếp chưa hỗ trợ trên LAN. Không lưu sai dữ liệu.", new() { Timeout = 30_000 });
        Assert.That(f.Counts(), Is.EqualTo(before), "Unsupported Client carts must be rejected before bill/command persistence.");
        Assert.That(await new SqliteOpenBillStore(f.Database).ActiveAsync(), Is.Empty);
        Assert.That(f.Count("lan_draft_bill_commands"), Is.Zero);
        await Assertions.Expect(page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
    }
}
