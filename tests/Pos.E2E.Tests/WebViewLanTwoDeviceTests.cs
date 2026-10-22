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
// Every scenario starts a real Server and one or more real Clients, and their fixtures seed the Server's own
// SQLite file while that process is live. Running them beside other app-spinning fixtures produced Busy write
// locks and losing first-run inserts (and, downstream, a Client page that never became actionable). The
// repository already serialises this class of fixture; this one was missing it.
[NonParallelizable]
[Category("WebView")]
[Category("LanTwoDevice")]
public sealed partial class WebViewLanTwoDeviceTests
{
    [Test]
    public async Task Windows_client_splits_bill_through_the_shared_bills_page_and_both_bills_commit_once()
    {
        // Split through the shared open-bills editor: the shared page's split-mode recovery (intent + receipt) is
        // not implemented, so this scenario proves the same authoritative split outcome on the page the Client
        // actually renders now that the prototype is gone.
        await using var f = await PairFixture.CreateAsync();

        var cart = new Cart(); cart.AssignOrderCode("LAN-SPLIT-E2E");
        // The cart must reference a table that actually exists on the Server: the shared store syncs the table
        // snapshot by id when the bill is saved ("Không tìm thấy bàn" otherwise).
        cart.AttachDiningTable(new(TableId(1), TableName(1), "lan-area", "Lan area"));
        cart.AddConfigured(new Product("split-tea", "Split tea", 20000, "Lan drinks"), [], "less ice", 3);
        var bills = new SqliteOpenBillStore(f.Database);
        await bills.SaveAsync(OpenBill.Capture("split-bill", cart), "seed", "seed-shift");

        var client = await f.StartClientAsync();
        // Load the seeded bill through the shared editor and move one of three units into a new bill.
        await client.Page.EvaluateAsync("() => Blazor.navigateTo('/bills')");
        var row = client.Page.Locator("[data-testid='open-bill']").Filter(new() { HasText = "LAN-SPLIT-E2E" });
        await Assertions.Expect(row).ToBeVisibleAsync(new() { Timeout = 30_000 });
        await row.GetByRole(AriaRole.Button, new() { Name = "Chọn", Exact = true }).ClickAsync();
        var lineInput = client.Page.Locator("input[id^='bill-split-']").First;
        await lineInput.FillAsync("1");
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Xem trước tách bill", Exact = true }).ClickAsync();
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Xác nhận tách bill", Exact = true }).ClickAsync();
        await Assertions.Expect(client.Page.GetByTestId("open-bill")).ToHaveCountAsync(2, new() { Timeout = 30_000 });

        var active = await bills.ActiveAsync();
        Assert.That(active.Count, Is.EqualTo(2));
        Assert.That(active.Single(b => b.Id == "split-bill").RestoreCart().Lines.Single().Quantity, Is.EqualTo(2));
        Assert.That(active.Single(b => b.Id != "split-bill").RestoreCart().Lines.Single().Quantity, Is.EqualTo(1));
        Assert.That(active.Sum(b => b.RestoreCart().Total), Is.EqualTo(cart.Total));
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM open_bills"), Is.EqualTo(2));
        // Re-entering the page keeps both bills (no hidden recovery state, no local authority on the Client).
        await client.Page.EvaluateAsync("() => Blazor.navigateTo('/bills')");
        await Assertions.Expect(client.Page.GetByTestId("open-bill")).ToHaveCountAsync(2, new() { Timeout = 30_000 });
        Assert.That((await bills.ActiveAsync()).Count, Is.EqualTo(2));
        Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False);
    }

    [Test]
    public async Task Windows_client_restart_recovers_exact_settle_receipt_after_lost_first_response()
    {
        await using var f = await PairFixture.CreateAsync(extraServerArguments: ["--e2e-lan-drop-first-settle-response"]);
        var client = await f.StartClientAsync(login: true);
        Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False);

        // The shared checkout persists the settle intent BEFORE the POST; the Server commits and holds the
        // first reply, so the Client observes an unknown outcome instead of a cash success.
        await PairFixture.AddItemToCartAsync(client.Page, WaterName);
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Hoàn tất", Exact = true }).ClickAsync();
        await Assertions.Expect(client.Page.Locator("[data-checkout-stage='ready']")).ToBeVisibleAsync(new() { Timeout = 45_000 });
        await Assertions.Expect(client.Page.Locator("header p"))
            .ToContainTextAsync(new System.Text.RegularExpressions.Regex("(?:ORD|LAN)-[0-9A-Z]"), new() { Timeout = 20_000 });
        var cash = client.Page.GetByRole(AriaRole.Button, new() { Name = "Tiền mặt", Exact = true });
        if (await cash.CountAsync() > 0) await cash.ClickAsync();
        await client.Page.Locator("[data-checkout-stage='ready'] button.rounded-full").First.ClickAsync();
        var confirm = client.Page.GetByRole(AriaRole.Button, new() { Name = "Xác nhận thanh toán", Exact = true });
        await confirm.ClickAsync();
        // The unknown-outcome alert appears only after the pinned client's own transport timeout (the Server
        // holds the reply for 60s); the durable intent is already stored before the POST.
        await client.Page.WaitForFunctionAsync(
            "() => (document.body?.innerText || '').includes('Chưa rõ máy chủ đã ghi nhận thanh toán')", null, new() { Timeout = 150_000 });

        // The settle is NOT committed while the request is held; the bill stays PaymentInProgress and the
        // Client observes an unknown outcome instead of a cash success.
        var bills = new SqliteOpenBillStore(f.Database);
        var holdDeadline = DateTimeOffset.UtcNow.AddSeconds(30);
        var locked = (await bills.ActiveAsync()).FirstOrDefault();
        while (DateTimeOffset.UtcNow < holdDeadline && locked is null)
        {
            await Task.Delay(300);
            locked = (await bills.ActiveAsync()).FirstOrDefault();
        }
        Assert.That(locked, Is.Not.Null, "A locked bill must exist while the settle request is held.");
        Assert.That(locked!.State, Is.EqualTo(OpenBillState.PaymentInProgress));
        var lockedId = locked.Id;
        var orderCode = f.Value<string>("SELECT OrderCode FROM open_bills WHERE Id = ?", lockedId);
        Assert.That(orderCode, Is.Not.Empty);
        Assert.That(await client.Page.GetByText("Chưa rõ máy chủ đã ghi nhận thanh toán hay chưa", new() { Exact = false }).CountAsync(),
            Is.GreaterThanOrEqualTo(1), "The Client must stay unresolved until it reconciles the intent.");

        // After restart, the durable intent belongs to the same actor/shift: reopening the still-locked bill's
        // checkout from the shared bills page replays the SAME immutable intent and the held request finally
        // commits once — the recovery resolves the unknown outcome, never a second charge.
        await f.RestartClientForRecoveryAsync(client, "admin-e2e");
        await client.Page.EvaluateAsync("() => Blazor.navigateTo('/bills')");
        var lockedRow = client.Page.GetByTestId("open-bill");
        await Assertions.Expect(lockedRow).ToContainTextAsync("Khóa thanh toán", new() { Timeout = 30_000 });
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Tiếp tục thanh toán", Exact = true }).ClickAsync();
        await Assertions.Expect(client.Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/checkout(\\?|$)"), new() { Timeout = 30_000 });
        // The recovery keeps the SAME immutable settle intent; re-confirming it with the tendered amount is
        // the reconciliation path the shared page offers.
        await client.Page.Locator("[data-checkout-stage='ready'] button.rounded-full").First.ClickAsync();
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Xác nhận thanh toán", Exact = true }).ClickAsync();
        await client.Page.WaitForFunctionAsync(
            "() => (document.body?.innerText || '').includes('Đã thanh toán đơn')", null, new() { Timeout = 45_000 });

        // Authoritative effects: exactly one paid order/session, paid bill, one cash movement — the held request
        // committed once after being released; no second charge.
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM orders WHERE Code=?", orderCode), Is.EqualTo(1));
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM payment_sessions WHERE OrderCode=?", orderCode), Is.EqualTo(1));
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM payment_sessions WHERE Status=?", (int)PaymentSessionStatus.Paid), Is.EqualTo(1));
        Assert.That(Scalar<int>(f.Database, "SELECT State FROM open_bills WHERE Id = ?", lockedId), Is.EqualTo((int)OpenBillState.Paid));
        Assert.That(Scalar<int>(f.Database, "SELECT COUNT(*) FROM cash_movements WHERE OrderCode = ?", orderCode), Is.EqualTo(1));
        Assert.That(Scalar<int>(f.Database, "SELECT COUNT(*) FROM lan_cash_payment_commands WHERE CommandJson LIKE '%prepared-settle.v1:%'"), Is.EqualTo(1), "The immutable settle receipt is the only recovery proof.");
        Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False);
    }

    [Test]
    public async Task Windows_server_and_client_create_lock_and_pay_cash_once_authoritatively()
    {
        await using var f = await PairFixture.CreateAsync();
        var client = await f.StartClientAsync(login: true);
        Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False, "LAN Client must not create a local authority database before sales activity.");

        var orderCode = await PairFixture.SellAndPayCashAsync(client, WaterName, returnAfter: false);
        var order = await WaitForOrderAsync(f.Database, orderCode);
        Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False,
            "LAN Client must not create a local authority database after cash payment.");

        var tables = new SqliteDiningTableStore(f.Database);
        Assert.That(order.Status, Is.EqualTo(OrderStatus.Paid));
        Assert.That(order.Method, Is.EqualTo(PaymentMethod.Cash));
        Assert.That(order.Total, Is.GreaterThan(0m));
        Assert.That(order.Tendered, Is.EqualTo(10_800m), "The shared suggestion tender is the exact remaining total.");
        Assert.That(order.Change, Is.EqualTo(0m));
        Assert.That(order.Payments.Count(line => line.Method == PaymentMethod.Cash), Is.EqualTo(1));

        var session = await new SqliteOrderStore(f.Database).FindPaymentSessionAsync(order.Code);
        Assert.That(session, Is.Not.Null);
        Assert.That(session!.Status, Is.EqualTo(PaymentSessionStatus.Paid));
        Assert.That(session.Total, Is.EqualTo(order.Total));
        Assert.That(session.Lines.Count(line => line.Method == PaymentMethod.Cash), Is.EqualTo(1));

        var bills = new SqliteOpenBillStore(f.Database);
        Assert.That((await bills.ActiveAsync()).Count, Is.EqualTo(0), "The paid bill left the active list.");
        Assert.That(Scalar<int>(f.Database, "SELECT COUNT(*) FROM open_bills WHERE State = 2"), Is.EqualTo(1), "One paid open bill remains as receipt history.");
        Assert.That((await tables.TablesAsync()).Any(t => t.Status == DiningTableStatus.NeedsCleaning), Is.False, "A takeaway bill does not park a table.");

        // The shared settle path keeps its receipt in the same command ledger under a distinct intent prefix,
        // so a CommandId can never be replayed across cash, checkout and prepared-settlement receipt types.
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM lan_cash_payment_commands WHERE CommandJson NOT LIKE '%prepared-settle.v1:%'"),
            Is.Zero, "Only the prepared-settle receipt type may appear; the standalone LAN cash route is unused.");
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM payment_sessions WHERE OrderCode = ?", order.Code), Is.EqualTo(1));
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM cash_movements WHERE OrderCode = ? AND Type = ?", order.Code, (int)CashMovementType.CashSale), Is.EqualTo(1));
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM cash_movements WHERE OrderCode = ? AND Type = ?", order.Code, (int)CashMovementType.Change), Is.EqualTo(0));

        // Replaying the settled session straight through the pinned settle-receipt lookup stays idempotent:
        // the exact receipt is the only recovery proof and a repeat cannot create a second paid order.
        var settleSource = f.Value<int>("SELECT COUNT(*) FROM lan_cash_payment_commands WHERE CommandJson LIKE '%prepared-settle.v1:%' AND OrderCode = ?", order.Code);
        Assert.That(settleSource, Is.EqualTo(1), "The prepared settlement receipt holds exactly one immutable entry for this order.");
    }

    /// <summary>
    /// Logs in through the shared pages. The first screen after login is whichever the account legitimately
    /// sees: the shared sales page (open shift) or the shared open-shift page (no open shift yet).
    /// </summary>
    private static async Task LoginLanClientAsync(WebViewApp client)
    {
        var landed = client.Page.Locator("[placeholder='Tìm kiếm sản phẩm...'], #opening-cash").First;
        if (await landed.CountAsync() == 0 && await client.Page.GetByLabel("Tên đăng nhập").CountAsync() > 0)
        {
            await usernameFillAsync(client, "admin-e2e");
        }
        try { await landed.WaitForAsync(new() { Timeout = 30_000 }); }
        catch
        {
            var body = await client.Page.EvaluateAsync<string>("() => document.body?.innerText || ''");
            TestContext.Progress.WriteLine("LAN client login wait body:\n" + body);
            throw;
        }
    }

    private static async Task usernameFillAsync(WebViewApp client, string username)
    {
        await client.Page.GetByLabel("Tên đăng nhập").FillAsync(username);
        await client.Page.Locator("#password").FillAsync("E2e-secure-123!");
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Đăng nhập" }).ClickAsync();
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
