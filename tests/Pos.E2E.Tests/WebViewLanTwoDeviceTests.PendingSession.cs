using System.Globalization;
using System.Text.Json;
using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests;

public sealed partial class WebViewLanTwoDeviceTests
{
    [TestCase(false)]
    [TestCase(true)]
    [Category("LanPendingSession")]
    public async Task Windows_unknown_cash_survives_logout_and_only_original_actor_recovers_exact_receipt(bool switchActor)
    {
        // Both seams are needed: the settle reply is withheld AND the follow-up receipt lookup is withheld, because
        // the shared gateway recovers a lost reply from that lookup by itself.
        await using var f = await PairFixture.CreateAsync(extraServerArguments:
        [
            "--e2e-lan-drop-first-settle-reply-after-commit",
            "--e2e-lan-drop-first-settle-receipt-response"
        ]);
        await f.AddStaffAsync("pending-a");
        await f.AddStaffAsync("pending-b");
        var client = await f.StartClientAsync("pending-a");
        var original = await f.LoginApiAsync("pending-a");
        var created = await f.CreateBillAsync(original, 1, (CoffeeId, 1));
        Assert.That(created.BillId, Is.Not.Null.And.Not.Empty);
        var saved = (await new SqliteOpenBillStore(f.Database).ActiveAsync()).Single();
        Assert.That(saved.State, Is.EqualTo(OpenBillState.Open), "The shared checkout locks the bill itself.");

        // Tender through the shared checkout. The Server commits, but neither the reply nor the receipt arrives.
        const decimal amount = 100_000m;
        await OpenBillCheckoutAsync(client, saved.OrderCode);
        await TenderCashAsync(client, amount);
        await Assertions.Expect(client.Page.Locator("#checkout-unknown-outcome"))
            .ToBeVisibleAsync(new() { Timeout = 120_000 });
        var order = await WaitForPreparedSettlementCommitAsync(f.Database, saved.OrderCode);
        Assert.That(await client.Page.GetByText($"Đã thanh toán đơn {order.Code}", new() { Exact = false }).CountAsync(), Is.Zero,
            "The Server committed, but the reply was withheld: the page must not claim success.");
        var exactJson = f.Value<string>(
            "SELECT CommandJson FROM lan_cash_payment_commands WHERE CommandJson LIKE 'prepared-settle.v1:%' AND ActorId='pending-a'");
        Assert.That(exactJson, Is.Not.Null.And.Not.Empty);
        var stored = JsonSerializer.Deserialize<LanSettlePreparedCheckoutCommand>(
            exactJson!.Substring("prepared-settle.v1:".Length), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.That(stored, Is.Not.Null);
        Assert.That(f.Value<string>("SELECT ActorId FROM lan_cash_payment_commands WHERE CommandId=?", stored.CommandId.ToString()),
            Is.EqualTo("pending-a"));

        await LogoutPendingClientAsync(client);
        await PairFixture.LoginClientUiAsync(client, switchActor ? "pending-b" : "pending-a");

        if (switchActor)
        {
            // The other actor owns no unresolved payment: no reconcile affordance and no leaked result.
            var other = await f.LoginApiAsync("pending-b");
            Assert.That(await other.FindPreparedCheckoutSettlementAsync(stored), Is.Null,
                "Another actor cannot read the old actor's receipt.");
            await Assertions.Expect(client.Page.Locator("#sales-unknown-payment")).ToHaveCountAsync(0, new() { Timeout = 20_000 });
            Assert.That(await client.Page.GetByText($"Đã thanh toán đơn {order.Code}", new() { Exact = false }).CountAsync(), Is.Zero);
            await LogoutPendingClientAsync(client);
            await PairFixture.LoginClientUiAsync(client, "pending-a");
        }

        // The original actor can still reconcile the exact durable intent: logout did not erase it.
        var banner = client.Page.Locator("#sales-unknown-payment");
        await banner.WaitForAsync(new() { Timeout = 30_000 });
        await client.Page.Locator("#sales-check-unknown-payment").ClickAsync();
        var notice = client.Page.Locator("#sales-paid-notice");
        await notice.WaitForAsync(new() { Timeout = UiPropagationMs });
        Assert.That(await notice.InnerTextAsync(), Does.Contain(order.Code));
        await Assertions.Expect(banner).ToHaveCountAsync(0, new() { Timeout = 10_000 });
        // Nothing was charged twice and the receipt is still the immutable one.
        Assert.That(f.Value<string>(
            "SELECT CommandJson FROM lan_cash_payment_commands WHERE CommandJson LIKE 'prepared-settle.v1:%' AND ActorId='pending-a'"),
            Is.EqualTo(exactJson));
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM lan_cash_payment_commands WHERE CommandJson LIKE 'prepared-settle.v1:%'"), Is.EqualTo(1));
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM orders WHERE Code=?", order.Code), Is.EqualTo(1));
        Assert.That(f.Value<int>("SELECT Status FROM dining_tables WHERE Id=?", TableId(1)), Is.EqualTo((int)DiningTableStatus.NeedsCleaning));

        // Acknowledged: the affordance does not come back for the rightful actor.
        await LogoutPendingClientAsync(client);
        await PairFixture.LoginClientUiAsync(client, "pending-a");
        await Assertions.Expect(client.Page.Locator("#sales-unknown-payment")).ToHaveCountAsync(0, new() { Timeout = 20_000 });
        Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False);
        Assert.That(await client.Page.Locator("#blazor-error-ui").IsVisibleAsync(), Is.False);
    }

    /// <summary>
    /// Loads the saved bill into the cart through the shared open-bills page and opens the shared checkout. The
    /// checkout locks the bill itself, so the harness must NOT lock it first: a bill already locked by this very
    /// client is refused with "Bill đang khóa thanh toán (có thể do máy khác hoặc phiên cũ)".
    /// </summary>
    private static async Task OpenBillCheckoutAsync(WebViewApp client, string orderCode)
    {
        await client.Page.EvaluateAsync("() => Blazor.navigateTo('/bills')");
        var row = client.Page.Locator("[data-testid='open-bill']").Filter(new() { HasText = orderCode }).First;
        await row.WaitForAsync(new() { Timeout = 30_000 });
        await row.GetByRole(AriaRole.Button, new() { Name = "Chọn", Exact = true }).ClickAsync();
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Mở bill bán hàng", Exact = true }).ClickAsync();
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Hoàn tất", Exact = true }).ClickAsync();
        try
        {
            await client.Page.Locator("[data-checkout-stage='ready']").WaitForAsync(new() { Timeout = 45_000 });
        }
        catch (TimeoutException)
        {
            var stage = await client.Page.EvaluateAsync<string>(
                "() => document.querySelector('[data-checkout-stage]')?.getAttribute('data-checkout-stage') || 'none'");
            var alerts = await client.Page.EvaluateAsync<string>(
                "() => [...document.querySelectorAll('[role=alert]')].map(a => a.innerText).join(' | ')");
            var body = await client.Page.EvaluateAsync<string>(
                "() => (document.body ? document.body.innerText : '').replace(/\\s+/g, ' ').slice(0, 300)");
            throw new TimeoutException(
                $"shared checkout never reached ready. url={client.Page.Url} stage={stage} alerts=[{alerts}] body={body}");
        }
    }

    /// <summary>Types the tendered amount on the shared checkout's keypad and confirms payment.</summary>
    private static async Task TenderCashAsync(WebViewApp client, decimal amount)
    {
        var cash = client.Page.GetByRole(AriaRole.Button, new() { Name = "Tiền mặt", Exact = true });
        if (await cash.CountAsync() > 0) await cash.ClickAsync();
        await Assertions.Expect(client.Page.Locator("[data-checkout-stage='ready']"))
            .ToBeVisibleAsync(new() { Timeout = 20_000 });
        foreach (var digit in amount.ToString("0", CultureInfo.InvariantCulture))
            await client.Page.GetByRole(AriaRole.Button, new() { Name = digit.ToString(), Exact = true }).First.ClickAsync();
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Xác nhận thanh toán", Exact = true }).ClickAsync();
    }

    /// <summary>Waits for the committed order and the exact prepared-settlement receipt the Server stored.</summary>
    private static async Task<Order> WaitForPreparedSettlementCommitAsync(string database, string orderCode)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(90);
        while (DateTimeOffset.UtcNow < deadline)
        {
            var orders = await new SqliteOrderStore(database).ByDateAsync(DateOnly.FromDateTime(DateTime.Today));
            var match = orders.SingleOrDefault(order => order.Code == orderCode);
            var receipt = Scalar<int>(database,
                "SELECT COUNT(*) FROM lan_cash_payment_commands WHERE CommandJson LIKE 'prepared-settle.v1:%' AND ActorId='pending-a'");
            if (match is not null && receipt == 1) return match;
            await Task.Delay(150);
        }
        Assert.Fail($"The shared checkout did not commit {orderCode} before the deadline.");
        throw new InvalidOperationException();
    }

    private static async Task LogoutPendingClientAsync(WebViewApp client)
    {
        await client.Page.EvaluateAsync("() => Blazor.navigateTo('/logout')");
        await client.Page.Locator("#password").WaitForAsync(new() { Timeout = 30_000 });
        Assert.That(await client.Page.Locator("[data-lan-client-sales]").CountAsync(), Is.Zero);
    }
}
