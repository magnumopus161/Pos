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
        var commandId = Guid.NewGuid();
        await using var f = await PairFixture.CreateAsync(extraServerArguments:
        [
            $"--e2e-lan-drop-cash-response-command={commandId}",
            "--e2e-lan-drop-cash-response-delay-ms=300000"
        ]);
        await f.AddStaffAsync("pending-a");
        await f.AddStaffAsync("pending-b");
        var client = await f.StartClientAsync("pending-a", extraArguments:
            [$"--e2e-lan-cash-command-id={commandId}"]);
        var original = await f.LoginApiAsync("pending-a");
        var created = await f.CreateBillAsync(original, 1, (CoffeeId, 1));
        var lockResult = await original.LockBillAsync(new(Guid.NewGuid(), created.BillId!, created.Revision!.Value));
        Assert.That(lockResult?.Outcome, Is.EqualTo(LanBillLockOutcome.Applied));
        var locked = (await new SqliteOpenBillStore(f.Database).ActiveAsync()).Single();
        var tendered = client.Page.Locator($"#lan-cash-tendered-{locked.Id}");
        await tendered.WaitForAsync(new() { Timeout = UiPropagationMs });
        const decimal amount = 100_000m;
        await tendered.FillAsync(amount.ToString("0", CultureInfo.InvariantCulture));
        await tendered.BlurAsync();
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Thu tiền mặt", Exact = true }).ClickAsync();
        var order = await WaitForCashCommitAsync(f.Database, locked.OrderCode, commandId);
        Assert.That(await client.Page.GetByText($"Đã thanh toán {order.Code}", new() { Exact = false }).CountAsync(), Is.Zero,
            "Server committed, but the original POST response must still be withheld.");
        var exactJson = f.Value<string>("SELECT CommandJson FROM lan_cash_payment_commands WHERE CommandId=?", commandId.ToString());
        var intent = JsonSerializer.Deserialize<LanCashPaymentCommand>(exactJson, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.That(intent.CommandId, Is.EqualTo(commandId));
        Assert.That(intent.Tendered, Is.EqualTo(amount));
        AssertIdempotentCashState(f.Database, order.Code, commandId);

        await LogoutPendingClientAsync(client);
        await PairFixture.LoginClientUiAsync(client, switchActor ? "pending-b" : "pending-a");
        var recovery = client.Page.GetByRole(AriaRole.Button, new() { Name = "Kiểm tra kết quả thanh toán", Exact = true }).Last;
        await recovery.WaitForAsync(new() { Timeout = 20_000 });
        if (switchActor)
        {
            var other = await f.LoginApiAsync("pending-b");
            Assert.That(await other.FindCommittedCashPaymentAsync(intent), Is.Null, "Another actor cannot read the old actor's receipt.");
            await recovery.ClickAsync();
            // Use the recovery-card control: unlike the duplicate alert action, it is disabled
            // while the receipt lookup is in flight. Wait for its outcome, not a still-enabled
            // duplicate button or a five-second default while native HTTPS is still awaiting.
            await Assertions.Expect(client.Page.GetByText("Kết quả thanh toán chưa rõ.", new() { Exact = false }).First)
                .ToBeVisibleAsync(new() { Timeout = UiPropagationMs });
            await Assertions.Expect(recovery).ToBeEnabledAsync();
            Assert.That(await client.Page.GetByText($"Đã thanh toán {order.Code}", new() { Exact = false }).CountAsync(), Is.Zero);
            AssertIdempotentCashState(f.Database, order.Code, commandId);
            await LogoutPendingClientAsync(client);
            await PairFixture.LoginClientUiAsync(client, "pending-a");
            await recovery.WaitForAsync(new() { Timeout = 20_000 });
        }

        // The original actor can still reconcile the exact durable intent: logout did not erase it.
        await recovery.ClickAsync();
        var paid = client.Page.GetByText($"Đã thanh toán {order.Code}", new() { Exact = false }).First;
        await paid.WaitForAsync(new() { Timeout = 20_000 });
        var text = await paid.InnerTextAsync();
        Assert.That(ParseMoneyBetween(text, "tổng", "khách đưa"), Is.EqualTo(order.Total));
        Assert.That(ParseMoneyBetween(text, "khách đưa", "trả lại"), Is.EqualTo(amount));
        Assert.That(ParseMoneyAfter(text, "trả lại"), Is.EqualTo(amount - order.Total));
        AssertIdempotentCashState(f.Database, order.Code, commandId);
        Assert.That(f.Value<string>("SELECT CommandJson FROM lan_cash_payment_commands WHERE CommandId=?", commandId.ToString()), Is.EqualTo(exactJson));
        Assert.That(f.Value<string>("SELECT ActorId FROM lan_cash_payment_commands WHERE CommandId=?", commandId.ToString()), Is.EqualTo("pending-a"));
        Assert.That(f.Value<string>("SELECT ShiftId FROM lan_cash_payment_commands WHERE CommandId=?", commandId.ToString()), Is.EqualTo("pending-a-shift"));
        Assert.That(f.Value<int>("SELECT Status FROM dining_tables WHERE Id=?", TableId(1)), Is.EqualTo((int)DiningTableStatus.NeedsCleaning));

        // Receipt acknowledgement clears recovery only after the rightful actor observed the result.
        await LogoutPendingClientAsync(client);
        await PairFixture.LoginClientUiAsync(client, "pending-a");
        await Assertions.Expect(recovery).ToHaveCountAsync(0);
        AssertIdempotentCashState(f.Database, order.Code, commandId);
        Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False);
        Assert.That(await client.Page.Locator("#blazor-error-ui").IsVisibleAsync(), Is.False);
    }

    private static async Task LogoutPendingClientAsync(WebViewApp client)
    {
        await client.Page.EvaluateAsync("() => Blazor.navigateTo('/logout')");
        await client.Page.Locator("#password").WaitForAsync(new() { Timeout = 30_000 });
        Assert.That(await client.Page.Locator("[data-lan-client-sales]").CountAsync(), Is.Zero);
    }
}
