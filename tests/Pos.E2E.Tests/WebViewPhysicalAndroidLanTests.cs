using System.Text.RegularExpressions;
using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;

namespace Pos.E2E.Tests;

[TestFixture]
[NonParallelizable]
[Category("WebView")]
[Category("PhysicalAndroid")]
[Category("LanPhysicalAndroid")]
public sealed class WebViewPhysicalAndroidLanTests
{
    public static IEnumerable<TestCaseData> Devices() => PhysicalAndroidApp.RequestedSerials.Select((serial, index) =>
        new TestCaseData(serial).SetName("{m}_device" + (index + 1))); // No serials in TRX test names.

    [TestCaseSource(nameof(Devices))]
    public async Task Pair_login_cash_restart_and_server_outage_recovery(string serial)
    {
        await using var f = await PhysicalAndroidLanFixture.CreateAsync();
        var client = await f.AddClientAsync(serial);
        await f.PairAsync(client);
        await PhysicalAndroidLanFixture.LoginAsync(client, password: "invalid-synthetic-password", expectSuccess: false);
        await Assertions.Expect(client.Page.Locator("#username")).ToBeVisibleAsync();
        Assert.That(f.Count("orders"), Is.Zero);
        await PhysicalAndroidLanFixture.LoginAsync(client);
        var code = await PhysicalAndroidLanFixture.SellCashAsync(client);
        await f.AssertCashAsync(code);
        await client.CaptureAsync("cash-paid");
        await AssertHealthyAsync(client);

        // SecureStorage enrollment survives: actual force-stop + fresh MAUI process, NO reset/install.
        await client.RestartAsync();
        await client.Page.Locator("#username").WaitForAsync();
        await Assertions.Expect(client.Page.Locator("#lan-discover")).ToHaveCountAsync(0);
        await PhysicalAndroidLanFixture.LoginAsync(client);
        await f.AssertCashAsync(code); // Durable effects did not multiply across relogin.

        // Real transport failure: stop the owned Windows process, not mock routes or OS WiFi/firewall.
        await f.StopServerAsync();
        await client.Page.EvaluateAsync("() => Blazor.navigateTo('/bills')");
        // Without the Server the device must FAIL CLOSED. Two outcomes are correct and both were observed on the real
        // vivo V2134: the bills shell renders its own load error, or the session/permissions cannot be refreshed at
        // all and the router lands on the access-denied page ("Không có quyền truy cập"). Asserting only the bills
        // heading encoded an assumption the product never made. What must never happen - a locally invented bill,
        // sale or database - is asserted immediately below.
        var settled = false;
        for (var attempt = 0; attempt < 120 && !settled; attempt++)
        {
            settled = client.Page.Url.Contains("/access-denied", StringComparison.Ordinal)
                || await client.Page.GetByRole(AriaRole.Heading, new() { Name = "Bill đang mở", Exact = true }).CountAsync() > 0;
            if (!settled) await Task.Delay(500);
        }
        Assert.That(settled, Is.True, $"the device must settle into an explicit blocked state without the Server; url={client.Page.Url}");
        await client.Page.EvaluateAsync("() => Blazor.navigateTo('/')");
        // Same fail-closed rule on the sales route: an explicit sales error, or the access-denied page.
        var blocked = false;
        for (var attempt = 0; attempt < 180 && !blocked; attempt++)
        {
            blocked = client.Page.Url.Contains("/access-denied", StringComparison.Ordinal)
                || await client.Page.Locator("#sales-load-error, #license-sale-blocked").CountAsync() > 0;
            if (!blocked) await Task.Delay(500);
        }
        Assert.That(blocked, Is.True, $"the sales route must refuse to work without the Server; url={client.Page.Url}");
        Assert.That(f.Count("orders"), Is.EqualTo(1), "No local/offline sale may be silently committed.");
        await client.AssertNoLocalDatabaseAsync();
        await client.CaptureAsync("server-unavailable");
        await f.RecoverServerAsync();
        // Existing pin must remain trusted after Server restart; enrollment is not repeated.
        await client.RestartAsync();
        await Assertions.Expect(client.Page.Locator("#lan-discover")).ToHaveCountAsync(0);
        await PhysicalAndroidLanFixture.LoginAsync(client);
        var recoveredCode = await PhysicalAndroidLanFixture.SellCashAsync(client);
        Assert.That(recoveredCode, Is.Not.EqualTo(code));
        await f.AssertCashAsync(code); await f.AssertCashAsync(recoveredCode);
        Assert.That(f.Count("orders"), Is.EqualTo(2));
        await AssertHealthyAsync(client);
        await client.CaptureAsync("reconnected-cash-paid");
    }

    [TestCaseSource(nameof(Devices))]
    public async Task Discovery_selection_disabled_shop_operator_denial_and_retry(string serial)
    {
        await using var f = await PhysicalAndroidLanFixture.CreateAsync();
        var client = await f.AddClientAsync(serial);
        // Discovery (or the explicitly-labelled USB endpoint fallback) selects the Server before one-tap can run.
        await f.Server.Page.EvaluateAsync("() => Blazor.navigateTo('/settings')");
        await f.Server.Page.Locator("#lan-pairing-enabled").ClickAsync();
        await f.SelectServerAsync(client);
        await client.Page.Locator("#lan-pairing-one-tap").ClickAsync();
        await Assertions.Expect(client.Page.GetByRole(AriaRole.Alert)).ToContainTextAsync("chưa bật", new() { Timeout = 60_000 });
        await Assertions.Expect(f.Server.Page.Locator("#lan-pairing-request")).ToHaveCountAsync(0);

        await f.Server.Page.Locator("#lan-pairing-enabled").ClickAsync();
        await f.RequestPairAsync(client);
        // The one-tap action is never value-disabled; a live request is proven by the Server's own prompt.
        await f.Server.Page.Locator("#lan-pairing-request").WaitForAsync(new() { Timeout = 60_000 });
        await f.Server.Page.Locator("#lan-pairing-deny").ClickAsync();
        await Assertions.Expect(client.Page.GetByRole(AriaRole.Alert)).ToContainTextAsync("từ chối", new() { Timeout = 60_000 });
        await Assertions.Expect(client.Page.Locator("#username")).ToHaveCountAsync(0);

        await Task.Delay(3_100); // Respect the bounded pairing-request debounce.
        await f.PairAsync(client);
        await PhysicalAndroidLanFixture.LoginAsync(client);
        await client.AssertNoLocalDatabaseAsync();
        Assert.That(f.Count("orders"), Is.Zero);
        await AssertHealthyAsync(client);
        await client.CaptureAsync("pair-retry-success");
    }

    [TestCaseSource(nameof(Devices))]
    public async Task Permission_denial_cannot_write_orders_or_cash(string serial)
    {
        await using var f = await PhysicalAndroidLanFixture.CreateAsync();
        await f.AddActorAsync("physical-denied"); // Active user, open shift, empty custom permission role.
        var client = await f.AddClientAsync(serial);
        await f.PairAsync(client);
        await PhysicalAndroidLanFixture.LoginAsync(client, "physical-denied", waitForResult: false);
        // Login succeeds, then authorization is enforced on the operational route.
        await Assertions.Expect(client.Page).Not.ToHaveURLAsync(new Regex("/login(\\?|$)"), new() { Timeout = 60_000 });
        await client.Page.EvaluateAsync("() => Blazor.navigateTo('/')");
        await Assertions.Expect(client.Page).ToHaveURLAsync(new Regex("/access-denied(\\?|$)"), new() { Timeout = 60_000 });
        Assert.That(f.Count("orders"), Is.Zero);
        Assert.That(f.Count("cash_movements", "Type=?", (int)CashMovementType.CashSale), Is.Zero);
        await client.AssertNoLocalDatabaseAsync();
        await AssertHealthyAsync(client);
        await client.CaptureAsync("permission-denied");
    }

    [Test]
    [Category("PhysicalAndroidMultiDevice")]
    public async Task Multiple_physical_clients_commit_independently_and_server_UI_observes_each_once()
    {
        var serials = PhysicalAndroidApp.RequestedSerials;
        if (serials.Length < 2) Assert.Ignore("Multi-device acceptance requires >=2 explicit physical serials; a single vivo is not multi-device proof.");
        await using var f = await PhysicalAndroidLanFixture.CreateAsync();
        var clients = new List<(PhysicalAndroidApp App, string Actor)>();
        // Pair serially: one live approval slot belongs to the requesting device.
        for (var index = 0; index < serials.Length; index++)
        {
            var actor = index == 0 ? "admin-e2e" : "physical-actor-" + index;
            if (index > 0) await f.AddActorAsync(actor, PermissionClaimCatalog.EveryPermission.ToArray());
            var client = await f.AddClientAsync(serials[index]); await f.PairAsync(client);
            await PhysicalAndroidLanFixture.LoginAsync(client, actor); clients.Add((client, actor));
        }
        // Distinct devices/SecureStorage and actors/shifts permit genuinely overlapping UI checkouts.
        var codes = await Task.WhenAll(clients.Select(x => PhysicalAndroidLanFixture.SellCashAsync(x.App)));
        Assert.That(codes.Distinct().Count(), Is.EqualTo(clients.Count));
        foreach (var code in codes) await f.AssertCashAsync(code);
        Assert.That(f.Count("orders"), Is.EqualTo(clients.Count));
        await f.Server.Page.EvaluateAsync("() => Blazor.navigateTo('/history')");
        foreach (var code in codes) await Assertions.Expect(f.Server.Page.GetByText(code, new() { Exact = false }).First).ToBeVisibleAsync(new() { Timeout = 60_000 });
        foreach (var client in clients)
        {
            await client.App.RestartAsync(); await PhysicalAndroidLanFixture.LoginAsync(client.App, client.Actor);
            await AssertHealthyAsync(client.App);
        }
        foreach (var code in codes) await f.AssertCashAsync(code);
    }

    private static async Task AssertHealthyAsync(PhysicalAndroidApp app)
    {
        await Assertions.Expect(app.Page.Locator("#blazor-error-ui")).Not.ToBeVisibleAsync();
        app.AssertNoRendererErrors();
    }
}
