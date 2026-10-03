using System.Globalization;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.E2E.Tests;

[TestFixture]
[Category("WebView")]
[Category("LanTwoDevice")]
public sealed partial class WebViewLanTwoDeviceTests
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task Windows_client_splits_bill_and_restart_preserves_authoritative_two_bills(bool loseResponse)
    {
        var serverExecutable = Environment.GetEnvironmentVariable("POS_E2E_LAN_SERVER_APP_PATH");
        var clientExecutable = Environment.GetEnvironmentVariable("POS_E2E_LAN_CLIENT_APP_PATH");
        if (string.IsNullOrWhiteSpace(serverExecutable) || !File.Exists(serverExecutable) ||
            string.IsNullOrWhiteSpace(clientExecutable) || !File.Exists(clientExecutable))
            Assert.Ignore("Set POS_E2E_LAN_SERVER_APP_PATH and POS_E2E_LAN_CLIENT_APP_PATH to immutable role builds.");
        var port = FreePort();
        await using var server = await WebViewApp.StartAsync("open-shift", "/",
            childArguments: ["--lan-listen=127.0.0.1", $"--lan-port={port}",
                loseResponse ? "--e2e-lan-drop-first-split-response" : "--e2e-no-split-fault"], executablePath: serverExecutable);
        await server.Page.GetByPlaceholder("Tìm kiếm sản phẩm...").WaitForAsync(new() { Timeout = 30_000 });
        var database = Path.Combine(server.DataDirectory, "pos.db3");
        var tables = new SqliteDiningTableStore(database);
        await tables.SaveAreaAsync(new("split-area", "Split area"));
        await tables.SaveTableAsync(new("split-source", "split-area", "Split source"));
        await tables.SaveTableAsync(new("split-target", "split-area", "Split target"));
        var cart = new Cart(); cart.AssignOrderCode("LAN-SPLIT-E2E");
        cart.AttachDiningTable(new("split-source", "Split source", "split-area", "Split area"));
        cart.AddConfigured(new Product("split-tea", "Split tea", 20000, "Tea"), [], "less ice", 3);
        var bills = new SqliteOpenBillStore(database);
        await bills.SaveAsync(OpenBill.Capture("split-bill", cart), "seed", "seed-shift");
        var pin = await CertificatePinAsync(port);
        var recoveryArgs = new[] { $"--lan-server=https://127.0.0.1:{port}", $"--lan-cert-sha256={pin}" };
        await using var client = await WebViewApp.StartAsync(childArguments:
            [.. recoveryArgs, "--e2e-reset-lan-bill-edit-intent"], executablePath: clientExecutable);
        await LoginLanClientAsync(client);
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Tách đơn LAN-SPLIT-E2E", Exact = true }).ClickAsync();
        await client.Page.Locator("#lan-split-target").ClickAsync();
        await client.Page.GetByRole(AriaRole.Option, new() { Name = "Split target", Exact = true }).ClickAsync();
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Tăng số lượng tách Split tea", Exact = true }).ClickAsync();
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Xác nhận tách đơn", Exact = true }).ClickAsync();
        if (loseResponse)
        {
            // Observe commit directly, then kill client while POST is still awaiting its reply.
            var committed = false;
            for (var attempt = 0; attempt < 300; attempt++)
            {
                if ((await bills.ActiveAsync()).Count == 2) { committed = true; break; }
                await Task.Delay(100);
            }
            Assert.That(committed, Is.True, "Split must commit before restarting the client. " +
                await client.Page.EvaluateAsync<string>("() => document.body.innerText"));
            await client.RestartAsync(childArguments: recoveryArgs);
            await LoginLanClientAsync(client);
            await client.Page.GetByRole(AriaRole.Button, new() { Name = "Kiểm tra và thử lại sửa đơn", Exact = true }).ClickAsync();
        }
        await client.Page.GetByRole(AriaRole.Button, new() { NameRegex = new("^Tách đơn LAN-SPLIT-[0-9A-F]{32}$") }).WaitForAsync();
        await Assertions.Expect(client.Page.GetByRole(AriaRole.Button, new() { Name = "Kiểm tra và thử lại sửa đơn", Exact = true })).ToHaveCountAsync(0, new() { Timeout = 20_000 });
        var active = await bills.ActiveAsync();
        Assert.That(active.Count, Is.EqualTo(2));
        Assert.That(active.Single(b => b.Id == "split-bill").RestoreCart().Lines.Single().Quantity, Is.EqualTo(2));
        Assert.That(active.Single(b => b.Id != "split-bill").RestoreCart().Lines.Single().Quantity, Is.EqualTo(1));
        Assert.That(active.Sum(b => b.RestoreCart().Total), Is.EqualTo(cart.Total));
        using (var db = new SQLiteConnection(database))
            Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM lan_bill_split_commands"), Is.EqualTo(1));
        await client.RestartAsync(childArguments: recoveryArgs);
        await LoginLanClientAsync(client);
        await client.Page.GetByRole(AriaRole.Button, new() { NameRegex = new("^Tách đơn LAN-SPLIT-[0-9A-F]{32}$") }).WaitForAsync();
        Assert.That((await bills.ActiveAsync()).Count, Is.EqualTo(2));
        Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False);
    }

    [Test]
    public async Task Windows_client_restart_recovers_exact_cash_receipt_after_lost_first_response()
    {
        var serverExecutable = Environment.GetEnvironmentVariable("POS_E2E_LAN_SERVER_APP_PATH");
        var clientExecutable = Environment.GetEnvironmentVariable("POS_E2E_LAN_CLIENT_APP_PATH");
        if (string.IsNullOrWhiteSpace(serverExecutable) || !File.Exists(serverExecutable) ||
            string.IsNullOrWhiteSpace(clientExecutable) || !File.Exists(clientExecutable))
            Assert.Ignore("Set POS_E2E_LAN_SERVER_APP_PATH and POS_E2E_LAN_CLIENT_APP_PATH to immutable role builds.");

        var cashCommandId = Guid.NewGuid();
        var port = FreePort();
        await using var server = await WebViewApp.StartAsync("open-shift", "/",
            childArguments:
            [
                "--lan-listen=127.0.0.1",
                $"--lan-port={port}",
                $"--e2e-lan-drop-cash-response-command={cashCommandId}",
                "--e2e-lan-drop-cash-response-delay-ms=300000"
            ], executablePath: serverExecutable);
        await server.Page.GetByPlaceholder("Tìm kiếm sản phẩm...").WaitForAsync(new() { Timeout = 30_000 });

        var database = Path.Combine(server.DataDirectory, "pos.db3");
        var tables = new SqliteDiningTableStore(database);
        await tables.SaveAreaAsync(new DiningArea("lan-area", "Sảnh LAN"));
        await tables.SaveTableAsync(new DiningTable("lan-table", "lan-area", "Bàn LAN 1"));
        var pin = await CertificatePinAsync(port);
        var clientArgsWithReset = new[]
        {
            $"--lan-server=https://127.0.0.1:{port}",
            $"--lan-cert-sha256={pin}",
            "--e2e-reset-lan-cash-intent",
            $"--e2e-lan-cash-command-id={cashCommandId}"
        };
        var clientArgsRecovery = new[]
        {
            $"--lan-server=https://127.0.0.1:{port}",
            $"--lan-cert-sha256={pin}",
            $"--e2e-lan-cash-command-id={cashCommandId}"
        };

        await using var client = await WebViewApp.StartAsync(childArguments: clientArgsWithReset, executablePath: clientExecutable);
        await LoginLanClientAsync(client);
        Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False);

        await client.Page.GetByRole(AriaRole.Button, new() { NameRegex = new("^Thêm ") }).First.ClickAsync();
        await client.Page.Locator("#lan-client-table").ClickAsync();
        await client.Page.GetByRole(AriaRole.Option, new() { Name = "Bàn LAN 1" }).ClickAsync();
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Gửi đơn" }).ClickAsync();
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Khóa" }).WaitForAsync();
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Khóa" }).ClickAsync();
        await client.Page.GetByText("Đang thanh toán", new() { Exact = true }).Last.WaitForAsync();

        var bills = new SqliteOpenBillStore(database);
        var locked = (await bills.ActiveAsync()).Single();
        Assert.That(locked.State, Is.EqualTo(OpenBillState.PaymentInProgress));
        Assert.That(locked.Revision, Is.EqualTo(2));

        var totalLabel = client.Page.Locator("xpath=//*[normalize-space()='Tổng máy chủ']/following-sibling::*[1]").First;
        Assert.That(await WaitForPositiveMoneyAsync(totalLabel), Is.GreaterThan(0m));
        const decimal tenderedAmount = 100_000m;
        var tendered = client.Page.Locator($"#lan-cash-tendered-{locked.Id}");
        var tenderedText = tenderedAmount.ToString("0", CultureInfo.InvariantCulture);
        await tendered.FillAsync(tenderedText);
        await tendered.EvaluateAsync("(element, value) => { element.value = value; element.dispatchEvent(new Event('input', { bubbles: true })); element.dispatchEvent(new Event('change', { bubbles: true })); }", tenderedText);
        await ExpectInputValueAsync(tendered, tenderedText);
        await tendered.BlurAsync();
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Thu tiền mặt" }).ClickAsync();

        Order order;
        try
        {
            order = await WaitForCashCommitAsync(database, locked.OrderCode, cashCommandId);
        }
        catch
        {
            var failBody = await client.Page.EvaluateAsync<string>("() => document.body?.innerText || ''");
            TestContext.Progress.WriteLine("LAN lost-response page after failed commit wait:\n" + failBody);
            TestContext.Progress.WriteLine("lan_cash_payment_commands=" + SafeScalar<int>(database, "SELECT COUNT(*) FROM lan_cash_payment_commands"));
            TestContext.Progress.WriteLine("payment_sessions=" + SafeScalar<int>(database, "SELECT COUNT(*) FROM payment_sessions"));
            TestContext.Progress.WriteLine("orders=" + SafeScalar<int>(database, "SELECT COUNT(*) FROM orders"));
            throw;
        }
        Assert.That(await client.Page.GetByText("Đã thanh toán", new() { Exact = false }).CountAsync(), Is.EqualTo(0),
            "The client must still be unresolved before process restart; the first POST response is still hanging.");
        AssertAuthoritativeCashCommit(database, locked, order, cashCommandId, tenderedAmount);

        await client.RestartAsync(childArguments: clientArgsRecovery, executablePath: clientExecutable);
        await LoginLanClientAsync(client);
        await client.Page.Locator("[data-lan-client-sales]").WaitForAsync(new() { Timeout = 30_000 });
        Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False);
        var body = await client.Page.EvaluateAsync<string>("() => document.body?.innerText || ''");
        Assert.That(body, Does.Contain("chưa rõ sau khi khởi động lại"));
        Assert.That(body, Does.Contain("Không thu lại tiền"));
        var recoveryButton = client.Page.GetByRole(AriaRole.Button, new() { Name = "Kiểm tra kết quả thanh toán" }).First;
        await recoveryButton.WaitForAsync();
        await ExpectInputValueAsync(client.Page.Locator($"#lan-cash-tendered-{locked.Id}"), "100000");

        await recoveryButton.ClickAsync();
        await client.Page.GetByText($"Đã thanh toán {order.Code}", new() { Exact = false }).WaitForAsync(new() { Timeout = 15_000 });
        var paidText = await client.Page.GetByText($"Đã thanh toán {order.Code}", new() { Exact = false }).InnerTextAsync();
        Assert.That(ParseMoneyBetween(paidText, "tổng", "khách đưa"), Is.EqualTo(order.Total));
        Assert.That(ParseMoneyBetween(paidText, "khách đưa", "trả lại"), Is.EqualTo(tenderedAmount));
        Assert.That(ParseMoneyAfter(paidText, "trả lại"), Is.EqualTo(tenderedAmount - order.Total));
        AssertIdempotentCashState(database, order.Code, cashCommandId);

        await client.RestartAsync(childArguments: clientArgsRecovery, executablePath: clientExecutable);
        await LoginLanClientAsync(client);
        await client.Page.Locator("[data-lan-client-sales]").WaitForAsync(new() { Timeout = 30_000 });
        body = await client.Page.EvaluateAsync<string>("() => document.body?.innerText || ''");
        Assert.That(body, Does.Not.Contain("chưa rõ sau khi khởi động lại"));
        Assert.That(await client.Page.GetByRole(AriaRole.Button, new() { Name = "Kiểm tra kết quả thanh toán" }).CountAsync(), Is.EqualTo(0));
        Assert.That(body, Does.Not.Contain("liên hệ hỗ trợ"));
        Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False);
    }

    [Test]
    public async Task Windows_server_and_client_create_lock_and_pay_cash_once_authoritatively()
    {
        var serverExecutable = Environment.GetEnvironmentVariable("POS_E2E_LAN_SERVER_APP_PATH");
        var clientExecutable = Environment.GetEnvironmentVariable("POS_E2E_LAN_CLIENT_APP_PATH");
        if (string.IsNullOrWhiteSpace(serverExecutable) || !File.Exists(serverExecutable) ||
            string.IsNullOrWhiteSpace(clientExecutable) || !File.Exists(clientExecutable))
            Assert.Ignore("Set POS_E2E_LAN_SERVER_APP_PATH and POS_E2E_LAN_CLIENT_APP_PATH to immutable role builds.");

        var port = FreePort();
        await using var server = await WebViewApp.StartAsync("open-shift", "/",
            childArguments: [$"--lan-listen=127.0.0.1", $"--lan-port={port}"], executablePath: serverExecutable);
        await server.Page.GetByPlaceholder("Tìm kiếm sản phẩm...").WaitForAsync(new() { Timeout = 30_000 });

        var database = Path.Combine(server.DataDirectory, "pos.db3");
        var tables = new SqliteDiningTableStore(database);
        await tables.SaveAreaAsync(new DiningArea("lan-area", "Sảnh LAN"));
        await tables.SaveTableAsync(new DiningTable("lan-table", "lan-area", "Bàn LAN 1"));
        var pin = await CertificatePinAsync(port);

        await using var client = await WebViewApp.StartAsync(childArguments:
            [$"--lan-server=https://127.0.0.1:{port}", $"--lan-cert-sha256={pin}", "--e2e-reset-lan-cash-intent"], executablePath: clientExecutable);
        await client.Page.GetByLabel("Tên đăng nhập").FillAsync("admin-e2e");
        await client.Page.Locator("#password").FillAsync("E2e-secure-123!");
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Đăng nhập" }).ClickAsync();
        await client.Page.Locator("[data-lan-client-sales]").WaitForAsync(new() { Timeout = 30_000 });
        Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False,
            "LAN Client must not create a local authority database before sales activity.");

        await client.Page.GetByRole(AriaRole.Button, new() { NameRegex = new("^Thêm ") }).First.ClickAsync();
        await client.Page.Locator("#lan-client-table").ClickAsync();
        await client.Page.GetByRole(AriaRole.Option, new() { Name = "Bàn LAN 1" }).ClickAsync();
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Gửi đơn" }).ClickAsync();
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Khóa" }).WaitForAsync();
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Khóa" }).ClickAsync();
        await client.Page.GetByText("Đang thanh toán", new() { Exact = true }).Last.WaitForAsync();

        var bills = new SqliteOpenBillStore(database);
        var locked = (await bills.ActiveAsync()).Single();
        Assert.That(locked.State, Is.EqualTo(OpenBillState.PaymentInProgress));
        Assert.That(locked.Revision, Is.EqualTo(2));

        var totalLabel = client.Page.Locator("xpath=//*[normalize-space()='Tổng máy chủ']/following-sibling::*[1]").First;
        Assert.That(await WaitForPositiveMoneyAsync(totalLabel), Is.GreaterThan(0m));
        const decimal tenderedAmount = 100_000m;
        var tendered = client.Page.Locator($"#lan-cash-tendered-{locked.Id}");
        var tenderedText = tenderedAmount.ToString("0", CultureInfo.InvariantCulture);
        await tendered.FillAsync(tenderedText);
        await tendered.EvaluateAsync("(element, value) => { element.value = value; element.dispatchEvent(new Event('input', { bubbles: true })); element.dispatchEvent(new Event('change', { bubbles: true })); }", tenderedText);
        await tendered.BlurAsync();
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Thu tiền mặt" }).ClickAsync();

        Order order;
        try
        {
            order = await WaitForOrderAsync(database, locked.OrderCode);
        }
        catch
        {
            var body = await client.Page.EvaluateAsync<string>("() => document.body?.innerText || ''");
            TestContext.Progress.WriteLine("LAN cash page after failed payment:\n" + body);
            TestContext.Progress.WriteLine("lan_cash_payment_commands=" + SafeScalar<int>(database, "SELECT COUNT(*) FROM lan_cash_payment_commands"));
            TestContext.Progress.WriteLine("payment_sessions=" + SafeScalar<int>(database, "SELECT COUNT(*) FROM payment_sessions"));
            TestContext.Progress.WriteLine("orders=" + SafeScalar<int>(database, "SELECT COUNT(*) FROM orders"));
            throw;
        }
        await client.Page.GetByText("Đã thanh toán", new() { Exact = false }).WaitForAsync(new() { Timeout = 5_000 }).ContinueWith(_ => { });

        Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False,
            "LAN Client must not create a local authority database after cash payment.");
        Assert.That(order.Status, Is.EqualTo(OrderStatus.Paid));
        Assert.That(order.Method, Is.EqualTo(PaymentMethod.Cash));
        Assert.That(order.Total, Is.GreaterThan(0m));
        Assert.That(order.Tendered, Is.EqualTo(tenderedAmount));
        Assert.That(order.Change, Is.EqualTo(tenderedAmount - order.Total));
        Assert.That(order.Payments.Count(line => line.Method == PaymentMethod.Cash), Is.EqualTo(1));

        var session = await new SqliteOrderStore(database).FindPaymentSessionAsync(order.Code);
        Assert.That(session, Is.Not.Null);
        Assert.That(session!.Status, Is.EqualTo(PaymentSessionStatus.Paid));
        Assert.That(session.Total, Is.EqualTo(order.Total));
        Assert.That(session.Lines.Count(line => line.Method == PaymentMethod.Cash), Is.EqualTo(1));

        var paidBill = await bills.FindAsync(locked.Id);
        Assert.That(paidBill, Is.Not.Null);
        Assert.That(paidBill!.State, Is.EqualTo(OpenBillState.Paid));
        Assert.That(paidBill.Revision, Is.EqualTo(3));
        Assert.That((await tables.TablesAsync()).Single(table => table.Id == "lan-table").Status,
            Is.EqualTo(DiningTableStatus.NeedsCleaning));

        Assert.That(Scalar<int>(database, "SELECT COUNT(*) FROM lan_cash_payment_commands WHERE OrderCode = ?", order.Code), Is.EqualTo(1));
        Assert.That(Scalar<int>(database, "SELECT COUNT(*) FROM payment_sessions WHERE OrderCode = ?", order.Code), Is.EqualTo(1));
        Assert.That(Scalar<int>(database, "SELECT COUNT(*) FROM cash_movements WHERE OrderCode = ? AND Type = ?", order.Code, (int)CashMovementType.CashSale), Is.EqualTo(1));
        Assert.That(Scalar<int>(database, "SELECT COUNT(*) FROM cash_movements WHERE OrderCode = ? AND Type = ?", order.Code, (int)CashMovementType.Change), Is.EqualTo(1));

        var commandJson = Scalar<string>(database, "SELECT CommandJson FROM lan_cash_payment_commands WHERE OrderCode = ?", order.Code);
        var command = JsonSerializer.Deserialize<LanCashPaymentCommand>(commandJson, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        using var retry = new LanPinnedClient(new Uri($"https://127.0.0.1:{port}/"), pin);
        Assert.That(await retry.LoginAsync("admin-e2e", "E2e-secure-123!"), Is.True);
        var replay = await retry.PayCashAsync(command);
        Assert.That(replay?.Outcome, Is.EqualTo(LanCashPaymentOutcome.Replayed));
        Assert.That(Scalar<int>(database, "SELECT COUNT(*) FROM orders WHERE Code = ?", order.Code), Is.EqualTo(1));
        Assert.That(Scalar<int>(database, "SELECT COUNT(*) FROM payment_sessions WHERE OrderCode = ?", order.Code), Is.EqualTo(1));
        Assert.That(Scalar<int>(database, "SELECT COUNT(*) FROM lan_cash_payment_commands WHERE OrderCode = ?", order.Code), Is.EqualTo(1));
        Assert.That(Scalar<int>(database, "SELECT COUNT(*) FROM cash_movements WHERE OrderCode = ?", order.Code), Is.EqualTo(2));
    }

    private static async Task LoginLanClientAsync(WebViewApp client)
    {
        if (await client.Page.Locator("[data-lan-client-sales]").CountAsync() > 0) return;
        var username = client.Page.GetByLabel("Tên đăng nhập");
        if (await username.CountAsync() > 0)
        {
            await username.FillAsync("admin-e2e");
            await client.Page.Locator("#password").FillAsync("E2e-secure-123!");
            await client.Page.GetByRole(AriaRole.Button, new() { Name = "Đăng nhập" }).ClickAsync();
        }
        try
        {
            await client.Page.Locator("[data-lan-client-sales]").WaitForAsync(new() { Timeout = 30_000 });
        }
        catch
        {
            var body = await client.Page.EvaluateAsync<string>("() => document.body?.innerText || ''");
            TestContext.Progress.WriteLine("LAN client login wait body:\n" + body);
            throw;
        }
    }

    private static async Task<Order> WaitForCashCommitAsync(string database, string orderCode, Guid commandId)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(25);
        Exception? last = null;
        while (DateTimeOffset.UtcNow < deadline)
        {
            try
            {
                if (Scalar<int>(database, "SELECT COUNT(*) FROM lan_cash_payment_commands WHERE CommandId = ?", commandId.ToString()) == 1)
                    return await WaitForOrderAsync(database, orderCode, TimeSpan.FromMilliseconds(250));
            }
            catch (Exception ex) { last = ex; }
            await Task.Delay(100);
        }
        throw new TimeoutException($"LAN cash command {commandId} did not commit before the lost response restart.", last);
    }

    private static void AssertAuthoritativeCashCommit(string database, OpenBill locked, Order order, Guid commandId, decimal tenderedAmount)
    {
        Assert.That(Scalar<int>(database, "SELECT COUNT(*) FROM lan_cash_payment_commands WHERE CommandId = ?", commandId.ToString()), Is.EqualTo(1));
        var commandJson = Scalar<string>(database, "SELECT CommandJson FROM lan_cash_payment_commands WHERE CommandId = ?", commandId.ToString());
        var command = JsonSerializer.Deserialize<LanCashPaymentCommand>(commandJson, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.That(command.CommandId, Is.EqualTo(commandId));
        Assert.That(command.BillId, Is.EqualTo(locked.Id));
        Assert.That(command.ExpectedBillRevision, Is.EqualTo(locked.Revision));
        Assert.That(command.Tendered, Is.EqualTo(tenderedAmount));

        Assert.That(order.Code, Is.EqualTo(locked.OrderCode));
        Assert.That(order.Status, Is.EqualTo(OrderStatus.Paid));
        Assert.That(order.Method, Is.EqualTo(PaymentMethod.Cash));
        Assert.That(order.Tendered, Is.EqualTo(tenderedAmount));
        Assert.That(order.Change, Is.EqualTo(tenderedAmount - order.Total));
        Assert.That(order.Payments.Count(line => line.Method == PaymentMethod.Cash), Is.EqualTo(1));
        Assert.That(Scalar<int>(database, "SELECT COUNT(*) FROM payment_sessions WHERE OrderCode = ?", order.Code), Is.EqualTo(1));
        Assert.That(Scalar<int>(database, "SELECT Status FROM payment_sessions WHERE OrderCode = ?", order.Code), Is.EqualTo((int)PaymentSessionStatus.Paid));
        Assert.That(Scalar<int>(database, "SELECT State FROM open_bills WHERE Id = ?", locked.Id), Is.EqualTo((int)OpenBillState.Paid));
        Assert.That(Scalar<int>(database, "SELECT Revision FROM open_bills WHERE Id = ?", locked.Id), Is.EqualTo(3));
        Assert.That(Scalar<int>(database, "SELECT Status FROM dining_tables WHERE Id = ?", "lan-table"), Is.EqualTo((int)DiningTableStatus.NeedsCleaning));
        Assert.That(Scalar<int>(database, "SELECT COUNT(*) FROM cash_movements WHERE OrderCode = ? AND Type = ?", order.Code, (int)CashMovementType.CashSale), Is.EqualTo(1));
        Assert.That(Scalar<int>(database, "SELECT COUNT(*) FROM cash_movements WHERE OrderCode = ? AND Type = ?", order.Code, (int)CashMovementType.Change), Is.EqualTo(1));
    }

    private static void AssertIdempotentCashState(string database, string orderCode, Guid commandId)
    {
        Assert.That(Scalar<int>(database, "SELECT COUNT(*) FROM orders WHERE Code = ?", orderCode), Is.EqualTo(1));
        Assert.That(Scalar<int>(database, "SELECT COUNT(*) FROM payment_sessions WHERE OrderCode = ?", orderCode), Is.EqualTo(1));
        Assert.That(Scalar<int>(database, "SELECT COUNT(*) FROM lan_cash_payment_commands WHERE CommandId = ?", commandId.ToString()), Is.EqualTo(1));
        Assert.That(Scalar<int>(database, "SELECT COUNT(*) FROM lan_cash_payment_commands WHERE OrderCode = ?", orderCode), Is.EqualTo(1));
        Assert.That(Scalar<int>(database, "SELECT COUNT(*) FROM cash_movements WHERE OrderCode = ?", orderCode), Is.EqualTo(2));
        Assert.That(Scalar<int>(database, "SELECT COUNT(*) FROM cash_movements WHERE OrderCode = ? AND Type = ?", orderCode, (int)CashMovementType.CashSale), Is.EqualTo(1));
        Assert.That(Scalar<int>(database, "SELECT COUNT(*) FROM cash_movements WHERE OrderCode = ? AND Type = ?", orderCode, (int)CashMovementType.Change), Is.EqualTo(1));
    }

    private static async Task ExpectInputValueAsync(ILocator locator, string expected)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(10);
        string? last = null;
        while (DateTimeOffset.UtcNow < deadline)
        {
            last = await locator.InputValueAsync();
            if (last == expected) return;
            await Task.Delay(100);
        }
        Assert.Fail($"Expected input value {expected}, found {last}.");
    }

    private static decimal ParseMoneyBetween(string text, string label, string nextLabel)
    {
        var index = text.IndexOf(label, StringComparison.OrdinalIgnoreCase);
        if (index < 0) throw new FormatException($"Could not find label '{label}' in '{text}'.");
        var start = index + label.Length;
        var stop = text.IndexOf(nextLabel, start, StringComparison.OrdinalIgnoreCase);
        if (stop < 0) throw new FormatException($"Could not find label '{nextLabel}' in '{text}'.");
        return ParseMoney(text[start..stop]);
    }

    private static decimal ParseMoneyAfter(string text, string label)
    {
        var index = text.IndexOf(label, StringComparison.OrdinalIgnoreCase);
        if (index < 0) throw new FormatException($"Could not find label '{label}' in '{text}'.");
        return ParseMoney(text[(index + label.Length)..]);
    }

    private static Task<Order> WaitForOrderAsync(string database, string orderCode) =>
        WaitForOrderAsync(database, orderCode, TimeSpan.FromSeconds(30));

    private static async Task<Order> WaitForOrderAsync(string database, string orderCode, TimeSpan timeout)
    {
        var store = new SqliteOrderStore(database);
        var deadline = DateTimeOffset.UtcNow.Add(timeout);
        while (DateTimeOffset.UtcNow < deadline)
        {
            var order = (await store.ByDateAsync(DateOnly.FromDateTime(DateTime.Now)))
                .SingleOrDefault(item => item.Code == orderCode);
            if (order is not null) return order;
            await Task.Delay(200);
        }
        throw new TimeoutException("Paid order was not committed for " + orderCode);
    }

    private static async Task<decimal> WaitForPositiveMoneyAsync(ILocator locator)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        string last = "";
        while (DateTimeOffset.UtcNow < deadline)
        {
            last = await locator.InnerTextAsync();
            var value = ParseMoney(last);
            if (value > 0) return value;
            await Task.Delay(150);
        }
        throw new TimeoutException("Money text did not become positive: " + last);
    }

    private static decimal ParseMoney(string text)
    {
        var digits = new string(text.Where(char.IsDigit).ToArray());
        if (digits.Length == 0) throw new FormatException("Money text did not contain digits: " + text);
        return decimal.Parse(digits, CultureInfo.InvariantCulture);
    }

    private static T SafeScalar<T>(string database, string query, params object[] args)
    {
        try { return Scalar<T>(database, query, args); }
        catch { return default!; }
    }

    private static T Scalar<T>(string database, string query, params object[] args)
    {
        using var connection = new SQLiteConnection(database, SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.SharedCache);
        return connection.ExecuteScalar<T>(query, args);
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static async Task<string> CertificatePinAsync(int port)
    {
        X509Certificate2? peer = null;
        var deadline = DateTimeOffset.UtcNow.AddSeconds(20);
        while (DateTimeOffset.UtcNow < deadline)
        {
            try
            {
                using var tcp = new TcpClient();
                await tcp.ConnectAsync(IPAddress.Loopback, port);
                using var tls = new SslStream(tcp.GetStream(), false, (_, certificate, _, _) =>
                {
                    peer = certificate is null ? null : new X509Certificate2(certificate);
                    return true;
                });
                await tls.AuthenticateAsClientAsync("127.0.0.1");
                if (peer is not null) return Convert.ToHexString(SHA256.HashData(peer.RawData));
            }
            catch (Exception error) when (error is SocketException or IOException or AuthenticationException)
            {
                await Task.Delay(150);
            }
        }
        throw new TimeoutException("LAN Server TLS endpoint did not become ready.");
    }
}
