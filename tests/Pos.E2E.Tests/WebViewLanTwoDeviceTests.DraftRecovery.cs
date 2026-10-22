using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Data;

namespace Pos.E2E.Tests;

public sealed partial class WebViewLanTwoDeviceTests
{
    [Test]
    [Category("LanDraftBillUiRecovery")]
    public async Task Windows_client_retries_committed_shared_draft_after_lost_reply_without_duplicate()
    {
        await using var f = await PairFixture.CreateAsync(
            extraServerArguments: ["--e2e-lan-drop-first-draft-response"]);
        var client = await f.StartClientAsync(login: true);
        try
        {
            await PairFixture.AddItemToCartAsync(client.Page, WaterName);

            // Navigating to Bills saves the cart through the real shared Client UI. The Server commits, then
            // holds only that first reply; the Client must keep its durable intent and show an unknown outcome.
            await client.Page.EvaluateAsync("() => Blazor.navigateTo('/bills')");
            await Assertions.Expect(client.Page.Locator("main"))
                .ToContainTextAsync("Chưa rõ kết quả lưu bill", new() { Timeout = 30_000 });

            var bills = new SqliteOpenBillStore(f.Database);
            var firstCommit = (await bills.ActiveAsync()).Single();
            Assert.That(f.Value<int>("SELECT COUNT(*) FROM lan_draft_bill_commands WHERE BillId=?", firstCommit.Id), Is.EqualTo(1));
            Assert.That(f.BillAuditCount(firstCommit.Id), Is.EqualTo(1));

            // Retrying the same shared-page action must resolve through the Server receipt lookup, hydrate the
            // committed bill and clear the pending intent; it must not create a second command or audit row.
            var save = client.Page.GetByRole(AriaRole.Button,
                new() { Name = "Lưu bill hiện tại / làm mới", Exact = true });
            await Assertions.Expect(save).ToBeEnabledAsync(new() { Timeout = 20_000 });
            await save.ClickAsync();
            await Assertions.Expect(client.Page.Locator("main"))
                .ToContainTextAsync("Đã lưu bill", new() { Timeout = 30_000 });

            var finalBills = await bills.ActiveAsync();
            Assert.That(finalBills, Has.Count.EqualTo(1));
            Assert.That(finalBills.Single().Id, Is.EqualTo(firstCommit.Id));
            Assert.That(f.Value<int>("SELECT COUNT(*) FROM lan_draft_bill_commands WHERE BillId=?", firstCommit.Id), Is.EqualTo(1));
            Assert.That(f.BillAuditCount(firstCommit.Id), Is.EqualTo(1));
            Assert.That(await client.Page.Locator("#blazor-error-ui").IsVisibleAsync(), Is.False);
            Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False);
        }
        catch
        {
            await client.CaptureAsync("draft-unknown-response-recovery-failure");
            throw;
        }
    }
}
