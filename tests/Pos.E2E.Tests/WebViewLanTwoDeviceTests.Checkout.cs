using System.Globalization;
using System.Text.Json;
using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests;

public sealed partial class WebViewLanTwoDeviceTests
{
    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public async Task Windows_checkout_edc_and_split_commit_once_and_restart_recovers(bool split, bool loseResponse)
    {
        var serverExe = Environment.GetEnvironmentVariable("POS_E2E_LAN_SERVER_APP_PATH");
        var clientExe = Environment.GetEnvironmentVariable("POS_E2E_LAN_CLIENT_APP_PATH");
        if (!File.Exists(serverExe) || !File.Exists(clientExe))
            Assert.Ignore("Set POS_E2E_LAN_SERVER_APP_PATH and POS_E2E_LAN_CLIENT_APP_PATH to fresh role builds.");
        var port = FreePort();
        await using var server = await WebViewApp.StartAsync("open-shift", "/", childArguments:
            ["--lan-listen=127.0.0.1", $"--lan-port={port}",
                loseResponse ? "--e2e-lan-drop-first-checkout-response" : "--e2e-no-checkout-fault"], executablePath: serverExe);
        await server.Page.GetByPlaceholder("Tìm kiếm sản phẩm...").WaitForAsync(new() { Timeout = 30000 });
        var database = Path.Combine(server.DataDirectory, "pos.db3");
        var tables = new SqliteDiningTableStore(database);
        await tables.SaveAreaAsync(new("checkout-area", "Checkout area"));
        await tables.SaveTableAsync(new("checkout-table", "checkout-area", "Checkout table"));
        var pin = await CertificatePinAsync(port);
        var args = new[] { $"--lan-server=https://127.0.0.1:{port}", $"--lan-cert-sha256={pin}" };
        await using var client = await WebViewApp.StartAsync(childArguments:
            [.. args, "--e2e-reset-lan-checkout-intent", "--e2e-reset-lan-cash-intent", "--e2e-reset-lan-bill-edit-intent"], executablePath: clientExe);
        await LoginLanClientAsync(client);
        await client.Page.GetByRole(AriaRole.Button, new() { NameRegex = new("^Thêm ") }).First.ClickAsync();
        await client.Page.Locator("#lan-client-table").ClickAsync();
        await client.Page.GetByRole(AriaRole.Option, new() { Name = "Checkout table", Exact = true }).ClickAsync();
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Gửi đơn", Exact = true }).ClickAsync();
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Khóa", Exact = true }).ClickAsync();
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "EDC / chia tiền", Exact = true }).ClickAsync();
        var bills = new SqliteOpenBillStore(database);
        var locked = (await bills.ActiveAsync()).Single();
        Assert.That(locked.Revision, Is.EqualTo(2));
        var total = await WaitForPositiveMoneyAsync(client.Page.Locator("#lan-checkout-editor strong").First);
        var cash = split ? 10000m : 0m;
        var tendered = split ? 15000m : 0m;
        await CheckoutFillAsync(client.Page, "#lan-checkout-cash", cash.ToString(CultureInfo.InvariantCulture));
        await CheckoutFillAsync(client.Page, "#lan-checkout-tendered", tendered.ToString(CultureInfo.InvariantCulture));
        await CheckoutFillAsync(client.Page, "#lan-checkout-reference", "EDC-E2E-SYNTHETIC");
        await client.Page.Locator("#lan-checkout-confirmed").CheckAsync();
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Ghi nhận thanh toán EDC/chia tiền", Exact = true }).ClickAsync();
        var committed = false;
        for (var attempt = 0; attempt < 300; attempt++)
        {
            if ((await bills.FindAsync(locked.Id))?.State == OpenBillState.Paid) { committed = true; break; }
            await Task.Delay(100);
        }
        Assert.That(committed, Is.True, await client.Page.EvaluateAsync<string>("() => document.body.innerText"));
        if (loseResponse)
        {
            Assert.That(await client.Page.GetByText("Đã thanh toán", new() { Exact = false }).CountAsync(), Is.Zero);
            await client.RestartAsync(childArguments: args);
            await LoginLanClientAsync(client);
            await client.Page.GetByRole(AriaRole.Button, new() { Name = "Kiểm tra thanh toán EDC/chia tiền", Exact = true }).ClickAsync();
        }
        await client.Page.GetByText($"Đã thanh toán {locked.OrderCode}", new() { Exact = false }).WaitForAsync(new() { Timeout = 20000 });
        // Success dialog must be dismissed before testing restart; no second charge action.
        var orders = new SqliteOrderStore(database);
        var order = await WaitForOrderAsync(database, locked.OrderCode, TimeSpan.FromSeconds(10));
        Assert.That(order, Is.Not.Null);
        Assert.That(order!.Total, Is.EqualTo(total));
        Assert.That(order.Payments.Single(p => p.Method == PaymentMethod.Card).Amount, Is.EqualTo(total - cash));
        Assert.That(order.Payments.Where(p => p.Method == PaymentMethod.Cash).Sum(p => p.Amount), Is.EqualTo(cash));
        var session = await orders.FindPaymentSessionAsync(order.Code);
        Assert.That(session!.Status, Is.EqualTo(PaymentSessionStatus.Paid));
        Assert.That(session.Lines.Single(p => p.Method == PaymentMethod.Card).Amount, Is.EqualTo(total - cash));
        Assert.That(Scalar<int>(database, "SELECT COUNT(*) FROM lan_cash_payment_commands WHERE CommandJson LIKE 'checkout.v1:%'"), Is.EqualTo(1));
        Assert.That(Scalar<int>(database, "SELECT COUNT(*) FROM orders WHERE Code = ?", order.Code), Is.EqualTo(1));
        Assert.That(Scalar<int>(database, "SELECT COUNT(*) FROM payment_sessions WHERE OrderCode = ?", order.Code), Is.EqualTo(1));
        Assert.That(Scalar<int>(database, "SELECT COUNT(*) FROM cash_movements WHERE OrderCode = ? AND Type = ?", order.Code, (int)CashMovementType.CashSale), Is.EqualTo(split ? 1 : 0));
        if (split)
            Assert.That(Scalar<decimal>(database, "SELECT SUM(Amount) FROM cash_movements WHERE OrderCode = ? AND Type = ?", order.Code, (int)CashMovementType.CashSale), Is.EqualTo(tendered));
        Assert.That(Scalar<int>(database, "SELECT COUNT(*) FROM cash_movements WHERE OrderCode = ? AND Type = ?", order.Code, (int)CashMovementType.Change), Is.EqualTo(split ? 1 : 0));
        Assert.That((await tables.TablesAsync()).Single().Status, Is.EqualTo(DiningTableStatus.NeedsCleaning));
        Assert.That((await bills.FindAsync(locked.Id))!.Revision, Is.EqualTo(3));
        var command = JsonSerializer.Deserialize<LanCheckoutPaymentCommand>(Scalar<string>(database,
            "SELECT CommandJson FROM lan_cash_payment_commands")["checkout.v1:".Length..], new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        using var api = new LanPinnedClient(new Uri($"https://127.0.0.1:{port}"), pin);
        Assert.That(await api.LoginAsync("admin-e2e", "E2e-secure-123!"), Is.True);
        Assert.That((await api.PayCheckoutAsync(command))!.Outcome, Is.EqualTo(LanCashPaymentOutcome.Replayed));
        await client.RestartAsync(childArguments: args);
        await LoginLanClientAsync(client);
        await Assertions.Expect(client.Page.GetByRole(AriaRole.Button, new() { Name = "Kiểm tra thanh toán EDC/chia tiền", Exact = true })).ToHaveCountAsync(0);
        Assert.That(await client.Page.Locator("#blazor-error-ui").IsVisibleAsync(), Is.False);
        Assert.That(Scalar<int>(database, "SELECT COUNT(*) FROM lan_cash_payment_commands WHERE CommandJson LIKE 'checkout.v1:%'"), Is.EqualTo(1));
        Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False);
    }

    private static async Task CheckoutFillAsync(IPage page, string selector, string value)
    {
        var input = page.Locator(selector);
        await input.FillAsync(value);
        await input.EvaluateAsync("(e, v) => { e.value = v; e.dispatchEvent(new Event('input', { bubbles: true })); e.dispatchEvent(new Event('change', { bubbles: true })); }", value);
        await input.BlurAsync();
    }
}
