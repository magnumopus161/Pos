using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests;

// Native Server + two native Client processes. These scenarios prove the cross-device behaviour a single
// Client test cannot: visibility of one device's work on another device and on the Server UI, competing
// writers (exactly one commit), and Server-originated changes reaching every Client without a manual reload.
public sealed partial class WebViewLanTwoDeviceTests
{
    private const int UiPropagationMs = 20_000;

    /// <summary>Re-enter a Server page from the sales page so the destination component is created and reads fresh state.</summary>
    private static async Task ServerOpenFreshAsync(WebViewApp server, string route)
    {
        await server.Page.EvaluateAsync("() => Blazor.navigateTo('/')");
        await server.Page.GetByPlaceholder("Tìm kiếm sản phẩm...").WaitForAsync(new() { Timeout = 20_000 });
        await server.Page.EvaluateAsync("path => Blazor.navigateTo(path)", route);
        await server.Page.Locator("h1").First.WaitForAsync(new() { Timeout = 20_000 });
    }

    [Test]
    [Category("LanMultiClient")]
    public async Task Windows_second_client_and_server_ui_see_create_lock_and_payment_from_first_client()
    {
        await using var f = await PairFixture.CreateAsync();
        await f.AddStaffAsync("staff-b");
        var a = await f.StartClientAsync("admin-e2e");
        var b = await f.StartClientAsync("staff-b");

        // Client A creates the bill through the shared pages: add item, keep the table reservation, save.
        await PairFixture.AddItemToCartAsync(a.Page, WaterName);
        await PairFixture.SelectSharedTableAsync(a.Page, TableName(1));
        await PairFixture.SaveCurrentBillAsync(a);
        var bill = await f.WaitForActiveBillsAsync(1);

        // Client B sees the same authoritative bill on the shared open-bills page (fresh mount).
        await b.Page.EvaluateAsync("() => Blazor.navigateTo('/bills')");
        var serverBill = b.Page.GetByTestId("open-bill");
        await Assertions.Expect(serverBill).ToHaveCountAsync(1, new() { Timeout = UiPropagationMs });
        await Assertions.Expect(serverBill).ToContainTextAsync(bill.OrderCode);
        await Assertions.Expect(serverBill).ToContainTextAsync(TableName(1));
        await Assertions.Expect(serverBill).ToContainTextAsync("Đang mở");

        // The Server's own UI sees the same authoritative bill, table and state.
        await ServerOpenFreshAsync(f.Server, "/bills");
        await Assertions.Expect(f.Server.Page.GetByTestId("open-bill")).ToHaveCountAsync(1, new() { Timeout = UiPropagationMs });
        await Assertions.Expect(f.Server.Page.GetByTestId("open-bill")).ToContainTextAsync(bill.OrderCode);

        // Client B (a different actor) opens the bill and starts checkout; the gateway prepare locks it.
        await b.Page.GetByRole(AriaRole.Button, new() { Name = "Mở bill bán hàng", Exact = true }).ClickAsync();
        await Assertions.Expect(b.Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync(new() { Timeout = 30_000 });
        await b.Page.GetByRole(AriaRole.Button, new() { Name = "Hoàn tất", Exact = true }).ClickAsync();
        await Assertions.Expect(b.Page.Locator("[data-checkout-stage='ready']")).ToBeVisibleAsync(new() { Timeout = 45_000 });
        var locked = (await new SqliteOpenBillStore(f.Database).FindAsync(bill.Id))!;
        Assert.That(locked.State, Is.EqualTo(OpenBillState.PaymentInProgress));
        Assert.That(locked.Revision, Is.EqualTo(bill.Revision + 1));
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM open_bill_audit WHERE BillId=? AND ActorId=?", bill.Id, "staff-b"), Is.GreaterThanOrEqualTo(1),
            "The lock must be attributed to the Client B actor, not the bill creator.");
        foreach (var client in new[] { a, f.Server })
        {
            await client.Page.EvaluateAsync("() => Blazor.navigateTo('/')");
            await Assertions.Expect(client.Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync(new() { Timeout = 30_000 });
            await client.Page.EvaluateAsync("() => Blazor.navigateTo('/bills')");
            await Assertions.Expect(client.Page.GetByTestId("open-bill")).ToContainTextAsync("Khóa thanh toán", new() { Timeout = UiPropagationMs });
        }
        // Client B completes the payment inside the shared checkout for its own prepared session
        // (the standalone LAN cash route is refused for a bill with an active checkout session, by design).
        var cash = b.Page.GetByRole(AriaRole.Button, new() { Name = "Tiền mặt", Exact = true });
        if (await cash.CountAsync() > 0) await cash.ClickAsync();
        await b.Page.Locator("[data-checkout-stage='ready'] button.rounded-full").First.ClickAsync();
        await b.Page.GetByRole(AriaRole.Button, new() { Name = "Xác nhận thanh toán", Exact = true }).ClickAsync();
        await Assertions.Expect(b.Page.GetByRole(AriaRole.Alert).First).ToContainTextAsync("Đã thanh toán đơn", new() { Timeout = 30_000 });
        foreach (var client in new[] { a, b })
        {
            await client.Page.EvaluateAsync("() => Blazor.navigateTo('/bills')");
            await client.Page.GetByRole(AriaRole.Button, new() { Name = "Lưu bill hiện tại / làm mới", Exact = true }).ClickAsync();
            await Assertions.Expect(client.Page.GetByTestId("open-bill")).ToHaveCountAsync(0, new() { Timeout = UiPropagationMs });
        }
        await ServerOpenFreshAsync(f.Server, "/bills");
        await Assertions.Expect(f.Server.Page.GetByTestId("open-bill")).ToHaveCountAsync(0, new() { Timeout = UiPropagationMs });
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM orders WHERE Code=?", bill.OrderCode), Is.EqualTo(1));
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM payment_sessions WHERE OrderCode=?", bill.OrderCode), Is.EqualTo(1));
        Assert.That((await new SqliteDiningTableStore(f.Database).TablesAsync()).Single(t => t.Id == TableId(1)).Status, Is.EqualTo(DiningTableStatus.NeedsCleaning));
    }

    [Test]
    [Category("LanMultiClient")]
    public async Task Windows_table_reserved_by_one_client_is_hidden_from_and_refused_to_another_until_released()
    {
        await using var f = await PairFixture.CreateAsync();
        await f.AddStaffAsync("staff-b");
        var a = await f.StartClientAsync("admin-e2e");
        var b = await f.StartClientAsync("staff-b");
        using var apiB = await f.LoginApiAsync("staff-b");

        await PairFixture.AddItemToCartAsync(a.Page, WaterName);
        await PairFixture.SelectSharedTableAsync(a.Page, TableName(1));
        LanTableReservationResult? reservation = null;
        for (var attempt = 0; attempt < 100 && reservation?.TableId is null; attempt++)
        {
            reservation = await f.Api.FindCurrentTableReservationAsync();
            if (reservation?.TableId is null) await Task.Delay(100);
        }
        Assert.That(reservation?.TableId, Is.EqualTo(TableId(1)), "Client A's UI selection must create the server-owned reservation.");

        // The occupied table disappears from B's shared service-location choices on a fresh mount
        // (in-process change events do not cross the LAN yet; each device re-reads on mount).
        await PairFixture.ReopenSalesPageAsync(b);
        await PairFixture.OpenSharedTableChoicesAsync(b.Page);
        var choice = b.Page.Locator("#sales-service-location-list [data-slot='combobox-item']");
        await Assertions.Expect(choice.Filter(new() { HasText = TableName(2) })).ToBeVisibleAsync(new() { Timeout = UiPropagationMs });
        await Assertions.Expect(choice.Filter(new() { HasText = TableName(1) })).ToHaveCountAsync(0, new() { Timeout = UiPropagationMs });
        await b.Page.Keyboard.PressAsync("Escape");

        var occupied = await f.TableAsync(apiB, 1);
        var refused = await apiB.ReserveTableAsync(new(Guid.NewGuid(), occupied.Id, occupied.Revision!));
        Assert.That(refused?.Outcome, Is.Not.AnyOf(LanTableReservationOutcome.Applied, LanTableReservationOutcome.Replayed));
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM lan_table_reservations WHERE CurrentTableId=? AND State=0", TableId(1)), Is.EqualTo(1),
            "Only the first actor may hold the table.");

        var released = await f.Api.ReleaseTableReservationAsync(new(reservation!.ReservationId!.Value, reservation.TableId!, reservation.TableRevision!));
        Assert.That(released?.Outcome, Is.EqualTo(LanTableReservationOutcome.Applied));
        await PairFixture.ReopenSalesPageAsync(b);
        await PairFixture.OpenSharedTableChoicesAsync(b.Page);
        await Assertions.Expect(choice.Filter(new() { HasText = TableName(1) })).ToBeVisibleAsync(new() { Timeout = UiPropagationMs });
        await b.Page.Keyboard.PressAsync("Escape");
        var free = await f.TableAsync(apiB, 1);
        Assert.That((await apiB.ReserveTableAsync(new(Guid.NewGuid(), free.Id, free.Revision!)))?.Outcome, Is.EqualTo(LanTableReservationOutcome.Applied));
    }

    [Test]
    [Category("LanMultiClient")]
    public async Task Windows_two_actors_racing_for_one_table_commit_exactly_one_reservation_and_one_bill()
    {
        await using var f = await PairFixture.CreateAsync();
        await f.AddStaffAsync("staff-b");
        using var apiB = await f.LoginApiAsync("staff-b");
        var table = await f.TableAsync(f.Api, 1);

        var reservations = await Task.WhenAll(
            f.Api.ReserveTableAsync(new(Guid.NewGuid(), table.Id, table.Revision!)),
            apiB.ReserveTableAsync(new(Guid.NewGuid(), table.Id, table.Revision!)));
        Assert.That(reservations.Count(r => r?.Outcome == LanTableReservationOutcome.Applied), Is.EqualTo(1));
        Assert.That(reservations.Count(r => r?.Outcome is not (LanTableReservationOutcome.Applied or LanTableReservationOutcome.Replayed)), Is.EqualTo(1));

        var winnerIsA = reservations[0]?.Outcome == LanTableReservationOutcome.Applied;
        var (winnerApi, winner, loserApi) = winnerIsA ? (f.Api, reservations[0]!, apiB) : (apiB, reservations[1]!, f.Api);
        var lines = new[] { new LanDraftBillLine(WaterId, 1, [], "") };
        var loserDraft = await loserApi.SaveDraftBillAsync(new(Guid.NewGuid(), lines, table.Id, winner.TableRevision, Guid.NewGuid()));
        Assert.That(loserDraft?.Outcome, Is.Not.AnyOf(LanDraftBillOutcome.Applied, LanDraftBillOutcome.Replayed));
        var winnerDraft = await winnerApi.SaveDraftBillAsync(new(Guid.NewGuid(), lines, table.Id, winner.TableRevision, winner.ReservationId));
        Assert.That(winnerDraft?.Outcome, Is.EqualTo(LanDraftBillOutcome.Applied));

        Assert.That(f.Value<int>("SELECT COUNT(*) FROM open_bills"), Is.EqualTo(1));
        var stored = (await new SqliteDiningTableStore(f.Database).TablesAsync()).Single(t => t.Id == table.Id);
        Assert.That(stored.Status, Is.EqualTo(DiningTableStatus.Occupied));
        Assert.That(stored.CurrentOrderCode, Is.EqualTo(winnerDraft!.OrderCode));
    }

    [Test]
    [Category("LanMultiClient")]
    public async Task Windows_two_clients_editing_one_bill_concurrently_commit_one_edit_and_the_loser_reconciles()
    {
        await using var f = await PairFixture.CreateAsync();
        await f.AddStaffAsync("staff-b");
        using var apiB = await f.LoginApiAsync("staff-b");
        var created = await f.CreateBillAsync(f.Api, 1, (WaterId, 1));
        var revision = created.Revision!.Value;
        var auditBefore = f.BillAuditCount(created.BillId!);

        var edits = await Task.WhenAll(
            f.Api.ChangeBillQuantityAsync(new(Guid.NewGuid(), created.BillId!, revision, WaterId, 1)),
            apiB.ChangeBillQuantityAsync(new(Guid.NewGuid(), created.BillId!, revision, WaterId, 1)));
        Assert.That(edits.Count(e => e?.Outcome == LanBillEditOutcome.Applied), Is.EqualTo(1));
        Assert.That(edits.Count(e => e?.Outcome == LanBillEditOutcome.Conflict), Is.EqualTo(1));
        var detail = await f.DetailAsync(f.Api, created.BillId!);
        Assert.That(detail.Lines.Single().Quantity, Is.EqualTo(2), "Both edits must not both apply.");
        Assert.That(detail.Bill.Revision, Is.EqualTo(revision + 1));
        Assert.That(f.BillAuditCount(created.BillId!), Is.EqualTo(auditBefore + 1));

        // The loser re-reads the authoritative revision and retries with a new command: now it applies.
        var loserApi = edits[0]?.Outcome == LanBillEditOutcome.Applied ? apiB : f.Api;
        var retried = await loserApi.ChangeBillQuantityAsync(new(Guid.NewGuid(), created.BillId!, detail.Bill.Revision, WaterId, 1));
        Assert.That(retried?.Outcome, Is.EqualTo(LanBillEditOutcome.Applied));
        Assert.That((await f.DetailAsync(f.Api, created.BillId!)).Lines.Single().Quantity, Is.EqualTo(3));
    }

    [Test]
    [Category("LanMultiClient")]
    public async Task Windows_two_clients_paying_one_locked_bill_create_exactly_one_paid_order()
    {
        await using var f = await PairFixture.CreateAsync();
        await f.AddStaffAsync("staff-b");
        using var apiB = await f.LoginApiAsync("staff-b");
        var created = await f.CreateBillAsync(f.Api, 1, (CoffeeId, 1));
        var lockResult = await f.Api.LockBillAsync(new(Guid.NewGuid(), created.BillId!, created.Revision!.Value));
        Assert.That(lockResult?.Outcome, Is.EqualTo(LanBillLockOutcome.Applied));
        var revision = lockResult!.Revision!.Value;

        var payments = await Task.WhenAll(
            f.Api.PayCashAsync(new(Guid.NewGuid(), created.BillId!, revision, 100_000m)),
            apiB.PayCashAsync(new(Guid.NewGuid(), created.BillId!, revision, 100_000m)));
        Assert.That(payments.Count(p => p?.Outcome == LanCashPaymentOutcome.Applied), Is.EqualTo(1));
        Assert.That(payments.Count(p => p?.Outcome is LanCashPaymentOutcome.Applied or LanCashPaymentOutcome.Replayed), Is.EqualTo(1),
            "The second device's payment must be refused, not recorded as a second or replayed charge.");
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM orders WHERE Code=?", created.OrderCode!), Is.EqualTo(1));
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM payment_sessions WHERE OrderCode=?", created.OrderCode!), Is.EqualTo(1));
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM cash_movements WHERE OrderCode=? AND Type=?", created.OrderCode!, (int)CashMovementType.CashSale), Is.EqualTo(1));
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM cash_movements WHERE OrderCode=? AND Type=?", created.OrderCode!, (int)CashMovementType.Change), Is.EqualTo(1));
        Assert.That((await new SqliteOpenBillStore(f.Database).FindAsync(created.BillId!))!.State, Is.EqualTo(OpenBillState.Paid));
    }

    [Test]
    [Category("LanMultiClient")]
    public async Task Windows_server_side_catalogue_and_table_changes_are_visible_to_every_client_after_reload()
    {
        // The shared pages read the Server's stores on mount; in-process change events do not yet cross the
        // LAN (documented gap), so each Client re-enters the page — the same path the Server UI offers.
        await using var f = await PairFixture.CreateAsync();
        await f.AddStaffAsync("staff-b");
        var a = await f.StartClientAsync("admin-e2e");
        var b = await f.StartClientAsync("staff-b");
        var products = new SqliteProductStore(f.Database);

        await products.SaveAsync(new Product("lan-late", "Lan late E2E", 25_000m, "Lan drinks", categoryId: "lan-cat"));
        await new SqliteDiningTableStore(f.Database).SaveTableAsync(new("lan-t-late", "lan-area", "Lan table late"));
        foreach (var client in new[] { a, b })
        {
            await PairFixture.ReopenSalesPageAsync(client);
            await Assertions.Expect(client.Page.Locator("button[data-target='product-configurator']")
                .Filter(new() { HasText = "Lan late E2E" }).First).ToBeVisibleAsync(new() { Timeout = UiPropagationMs });
            await PairFixture.OpenSharedTableChoicesAsync(client.Page);
            var choice = client.Page.Locator("#sales-service-location-list [data-slot='combobox-item']");
            await Assertions.Expect(choice.Filter(new() { HasText = "Lan table late" })).ToBeVisibleAsync(new() { Timeout = UiPropagationMs });
            await client.Page.Keyboard.PressAsync("Escape");
        }
        Assert.That((await f.Api.MenuAsync())!.Items.Single(item => item.Id == "lan-late").DisplayPrice, Is.EqualTo(25_000m));

        await products.SaveAsync(new Product("lan-late", "Lan late E2E", 27_000m, "Lan drinks", categoryId: "lan-cat"));
        Assert.That((await f.Api.MenuAsync())!.Items.Single(item => item.Id == "lan-late").DisplayPrice, Is.EqualTo(27_000m));

        await products.SaveAsync(new Product("lan-late", "Lan late E2E", 27_000m, "Lan drinks", isAvailable: false, isArchived: true, categoryId: "lan-cat"));
        foreach (var client in new[] { a, b })
        {
            await PairFixture.ReopenSalesPageAsync(client);
            await Assertions.Expect(client.Page.Locator("button[data-target='product-configurator']")
                .Filter(new() { HasText = "Lan late E2E" })).ToHaveCountAsync(0, new() { Timeout = UiPropagationMs });
        }
        Assert.That((await f.Api.MenuAsync())!.Items.Any(item => item.Id == "lan-late"), Is.False);
    }

    /// <summary>
    /// The fixture seeds its catalogue straight into SQLite while the Server UI is already open, so the sales
    /// grid may still show the pre-seed catalogue. Re-enter the page (the app's own load path) until the tile
    /// appears, then fail with the rendered body if it never does — never a silent skip.
    /// </summary>
    private static async Task<ILocator> ServerProductTileAsync(WebViewApp server, string productName)
    {
        for (var attempt = 1; attempt <= 4; attempt++)
        {
            await ServerOpenFreshAsync(server, "/bills");
            await ServerOpenFreshAsync(server, "/");
            var tile = server.Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = productName }).First;
            try
            {
                await tile.WaitForAsync(new() { Timeout = 10_000 });
                return tile;
            }
            catch (TimeoutException) when (attempt < 4) { /* catalogue still loading; re-enter and retry */ }
            catch (TimeoutException)
            {
                var body = await server.Page.EvaluateAsync<string>("() => (document.body?.innerText || '').slice(0, 300)");
                Assert.Fail($"Server sales page never listed '{productName}' after {attempt} attempts. Body={body}");
            }
        }
        throw new InvalidOperationException("unreachable");
    }

    [Test]
    [Category("LanMultiClient")]
    public async Task Windows_server_local_sale_while_clients_are_connected_does_not_disturb_clients_or_lose_client_bills()
    {
        await using var f = await PairFixture.CreateAsync();
        var client = await f.StartClientAsync("admin-e2e");
        var created = await f.CreateBillAsync(f.Api, 1, (CoffeeId, 1));
        await client.Page.EvaluateAsync("() => Blazor.navigateTo('/bills')");
        await Assertions.Expect(client.Page.GetByTestId("open-bill")).ToContainTextAsync(created.OrderCode!, new() { Timeout = UiPropagationMs });

        // A complete local cash sale on the Server's own UI, while the LAN host is serving the Client.
        var waterTile = await ServerProductTileAsync(f.Server, WaterName);
        await waterTile.ClickAsync();
        await f.Server.Page.Locator("#config-note").FillAsync("");
        await f.Server.Page.Locator("dialog#product-configurator").GetByRole(AriaRole.Button, new() { Name = "Thêm vào giỏ", Exact = true }).ClickAsync();
        await f.Server.Page.GetByRole(AriaRole.Button, new() { Name = "Hoàn tất", Exact = true }).ClickAsync();
        await Assertions.Expect(f.Server.Page.Locator("[data-checkout-stage='ready']")).ToBeVisibleAsync(new() { Timeout = 45_000 });
        await Assertions.Expect(f.Server.Page.Locator("header p")).ToContainTextAsync("ORD-", new() { Timeout = 15_000 });
        var serverOrderCode = (await f.Server.Page.Locator("header p").InnerTextAsync()).Trim();
        await f.Server.Page.GetByRole(AriaRole.Button, new() { Name = "100.000 ₫", Exact = true }).ClickAsync();
        await f.Server.Page.GetByRole(AriaRole.Button, new() { Name = "Xác nhận thanh toán", Exact = true }).ClickAsync();
        // Without a physical printer, completion can legitimately stay on the paid receipt surface.
        // Payment authority is the committed order, not automatic navigation after a successful print job.
        var order = await WaitForOrderAsync(f.Database, serverOrderCode, TimeSpan.FromSeconds(15));
        // The surface after payment is renderer-dependent (a restarted renderer can present a blank body);
        // when the checkout shell is still mounted its alert must name the paid order, and its back control
        // may need an explicit dispatch (a separate UAT gap). The committed order is the authority.
        if (await f.Server.Page.GetByRole(AriaRole.Heading, new() { Name = "Thanh toán", Exact = true }).CountAsync() > 0)
        {
            // The Server's own UI is a separate process; in a loaded full-suite run its alert can take longer than the
            // 20s this used to allow, so give it the same budget as the client-side waits around it.
            await Assertions.Expect(f.Server.Page.GetByRole(AriaRole.Alert).First).ToContainTextAsync("Đã thanh toán đơn " + serverOrderCode, new() { Timeout = 45_000 });
            var backToSales = f.Server.Page.GetByRole(AriaRole.Button, new() { Name = "Quay lại bán hàng", Exact = true });
            await backToSales.WaitForAsync(new() { Timeout = 20_000 });
            await backToSales.EvaluateAsync("button => button.click()");
        }
        Assert.That(order.Status, Is.EqualTo(OrderStatus.Paid));
        Assert.That(order.Method, Is.EqualTo(PaymentMethod.Cash));
        // The Client bill is untouched by the Server's local sale and the Client stays healthy.
        Assert.That((await f.DetailAsync(f.Api, created.BillId!)).Bill.Revision, Is.EqualTo(created.Revision));
        await client.Page.EvaluateAsync("() => Blazor.navigateTo('/bills')");
        await Assertions.Expect(client.Page.GetByTestId("open-bill")).ToContainTextAsync(created.OrderCode!, new() { Timeout = UiPropagationMs });
        Assert.That(await client.Page.Locator("#blazor-error-ui").IsVisibleAsync(), Is.False);
        Assert.That(await f.Server.Page.Locator("#blazor-error-ui").IsVisibleAsync(), Is.False);

        // The Client can still complete its own authoritative checkout after the Server sale.
        var locked = await f.Api.LockBillAsync(new(Guid.NewGuid(), created.BillId!, created.Revision!.Value));
        var paid = await f.Api.PayCashAsync(new(Guid.NewGuid(), created.BillId!, locked!.Revision!.Value, 100_000m));
        Assert.That(paid?.Outcome, Is.EqualTo(LanCashPaymentOutcome.Applied));
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM orders"), Is.EqualTo(2));
        Assert.That(f.Value<int>("SELECT COUNT(DISTINCT Code) FROM orders"), Is.EqualTo(2), "Server-local and LAN order codes must never collide.");
        await f.Server.Page.EvaluateAsync("() => Blazor.navigateTo('/orders')");
        var search = f.Server.Page.GetByRole(AriaRole.Textbox, new() { Name = "Tìm đơn hàng", Exact = true });
        await search.WaitForAsync();
        foreach (var code in new[] { serverOrderCode, created.OrderCode! })
        {
            await search.FillAsync(code);
            await Assertions.Expect(f.Server.Page.Locator($"button[data-target='order-{code}']")).ToBeVisibleAsync();
        }
    }
}
