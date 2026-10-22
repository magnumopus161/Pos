using System.Net;
using System.Net.Http.Json;
using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.E2E.Tests;

public sealed partial class WebViewLanTwoDeviceTests
{
    [TestCase(false)]
    [TestCase(true)]
    [Category("LanSharedBillSave")]
    public async Task Windows_shared_Client_save_reprices_stale_cart_or_refuses_unavailable_product(bool unavailable)
    {
        await using var f = await DraftNativeFixture.CreateAsync();
        var products = new SqliteProductStore(f.Database);
        var product = new Product("shared-save-tea", "Shared save tea", 20_000m, "Draft drinks", categoryId: "draft-category");
        await products.SaveAsync(product);
        var page = f.Client.Page;
        await page.EvaluateAsync("() => Blazor.navigateTo('/bills')");
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Bill đang mở", Exact = true }).First).ToBeVisibleAsync();
        await page.EvaluateAsync("() => Blazor.navigateTo('/')");
        await page.GetByPlaceholder("Tìm kiếm sản phẩm...").FillAsync(product.Name);
        var tile = page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = product.Name });
        var add = page.Locator("dialog#product-configurator").GetByRole(AriaRole.Button, new() { Name = "Thêm vào giỏ", Exact = true });
        var cancel = page.Locator("dialog#product-configurator").GetByRole(AriaRole.Button, new() { Name = "Hủy", Exact = true });
        var opened = false;
        for (var attempt = 0; attempt < 5 && !opened; attempt++)
        {
            await tile.ClickAsync();
            try
            {
                await page.WaitForFunctionAsync("name => (document.querySelector('dialog#product-configurator')?.innerText || '').includes(name)",
                    product.Name, new() { Timeout = 5_000 });
                opened = true;
            }
            catch (TimeoutException) { if (await cancel.IsVisibleAsync()) await cancel.ClickAsync(); }
        }
        Assert.That(opened, Is.True);
        await Assertions.Expect(add).ToBeEnabledAsync(new() { Timeout = 30_000 });
        await add.ClickAsync();
        await Assertions.Expect(page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart", Exact = true })).ToContainTextAsync(product.Name);
        // Change only Server storage after the operator has a provisional cart. Generic SaveAsync would trust 20k.
        await products.SaveAsync(product with { Price = 30_000m, IsAvailable = !unavailable });
        await new SqliteSettingsStore(f.Database).SetVatRateAsync(.10m);
        await page.EvaluateAsync("() => Blazor.navigateTo('/bills')");
        await Assertions.Expect(page.GetByRole(AriaRole.Button, new() { Name = "Lưu bill hiện tại / làm mới", Exact = true })).ToBeEnabledAsync(new() { Timeout = 30_000 });
        var bills = new SqliteOpenBillStore(f.Database);
        var saved = await bills.ActiveAsync();
        if (unavailable)
        {
            Assert.That(saved, Is.Empty, "Unavailable catalogue rows must not be persisted from the provisional cart.");
            await Assertions.Expect(page.Locator("main")).ToContainTextAsync("Máy chủ từ chối");
        }
        else
        {
            Assert.That(saved, Has.Count.EqualTo(1));
            var bill = saved.Single();
            Assert.That(bill.RestoreCart().Total, Is.EqualTo(33_000m));
            Assert.That(bill.RestoreCart().Lines.Single().UnitPrice, Is.EqualTo(30_000m));
            using (var db = new SQLiteConnection(f.Database, SQLiteOpenFlags.ReadOnly))
            {
                Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM lan_draft_bill_commands WHERE BillId=?", bill.Id), Is.EqualTo(1));
                Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM open_bill_audit WHERE BillId=? AND Revision=1", bill.Id), Is.EqualTo(1));
            }
            var counts = f.Counts();
            await page.GetByRole(AriaRole.Button, new() { Name = "Lưu bill hiện tại / làm mới", Exact = true }).ClickAsync();
            await Assertions.Expect(page.Locator("main")).ToContainTextAsync("Đã lưu bill");
            Assert.That(f.Counts(), Is.EqualTo(counts), "Unchanged save must not create another command/bill.");
            await f.RestartBothAsync();
            Assert.That((await bills.FindAsync(bill.Id))!.RestoreCart().Total, Is.EqualTo(33_000m));
            Assert.That(f.Counts(), Is.EqualTo(counts));
        }
        Assert.That(File.Exists(Path.Combine(f.Client.DataDirectory, "pos.db3")), Is.False);
        await f.Client.CaptureAsync(unavailable ? "shared-save-unavailable" : "shared-save-server-priced");
    }

    [TestCase(true)]
    [TestCase(false)]
    [Category("LanSharedBillSave")]
    public async Task Windows_draft_discount_is_server_priced_and_without_DiscountApply_writes_nothing(bool allowed)
    {
        // Native roles + pinned transport: the shared-page DI/provisional amount assertion lives in
        // LanSharedBillSaveCompositionTests because the shared page has no manual-discount affordance yet.
        await using var f = await DraftNativeFixture.CreateAsync();
        var intent = (await f.IntentAsync(false)) with
        {
            Discounts = [new(LanDraftDiscountKind.ManualPercentage, 10m, "Synthetic discount")]
        };
        if (!allowed)
        {
            var users = new SqliteUserStore(f.Database);
            var now = DateTimeOffset.UtcNow;
            var role = new RoleRecord("save-no-discount", "Save no discount", "SAVE NO DISCOUNT", "Synthetic", true,
                new HashSet<PosPermission> { PosPermission.SalesAccess }, now, now);
            Assert.That((await ((IRoleStore)users).SaveManagedAsync(role, f.Actor.UserId, PermissionClaimCatalog.EveryPermission,
                confirmAccessReduction: true)).Success, Is.True);
            Assert.That((await users.SaveManagedAsync(new UserAccount("save-no-discount", "save-no-discount", "SAVE-NO-DISCOUNT", "Limited",
                role.Id, role.Name, true, new Pbkdf2PasswordHasher().Hash("E2e-secure-123!"), role.Claims, true, now, now),
                f.Actor.UserId, PermissionClaimCatalog.EveryPermission)).Success, Is.True);
            await new SqliteWorkSessionStore(f.Database).SaveAsync(QrShift("save-no-discount-shift", "save-no-discount", UserRole.Cashier));
            await f.LoginRawAsync("save-no-discount");
        }
        var before = f.Counts();
        using var response = await f.Raw.PostAsJsonAsync(DraftRoute, intent);
        Assert.That(response.StatusCode, Is.EqualTo(allowed ? HttpStatusCode.OK : HttpStatusCode.BadRequest));
        if (allowed)
        {
            var receipt = await response.Content.ReadFromJsonAsync<LanDraftBillResult>();
            Assert.That(receipt!.Total, Is.EqualTo(48_600m)); // 50k - 5k, then Server VAT 8%
            var cart = (await new SqliteOpenBillStore(f.Database).FindAsync(receipt.BillId!))!.RestoreCart();
            Assert.That(cart.Adjustments.Single().Amount, Is.EqualTo(5_000m));
            var committed = f.Counts();
            Assert.That((await f.Api.SaveDraftBillAsync(intent))!.Outcome, Is.EqualTo(LanDraftBillOutcome.Replayed));
            Assert.That(f.Counts(), Is.EqualTo(committed));
        }
        else Assert.That(f.Counts(), Is.EqualTo(before));
    }
}
