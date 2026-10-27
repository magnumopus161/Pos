using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
using Pos.Tests;

namespace Pos.E2E.Tests;

// Session / authorisation / availability lifecycle between a native Server and native Client(s):
// what a Client may open, what happens when the Server revokes, stops, restarts or is not the pinned one.
public sealed partial class WebViewLanTwoDeviceTests
{
    private static readonly string[] BusinessGetRoutes =
    [
        "api/v1/license", "api/v2/workspace/snapshot", "api/v1/catalog", "api/v1/tables", "api/v1/menu",
        "api/v1/bills/active", "api/v1/bills/events/snapshot", "api/v1/tables/reservations/current"
    ];

    private static readonly string[] BusinessPostRoutes =
    [
        "api/v2/workspace/events", "api/v1/bills/detail", "api/v1/bills/events", "api/v1/tables/reservations",
        "api/v1/tables/reservations/move", "api/v1/tables/reservations/release", "api/v1/tables/reservations/receipt",
        "api/v1/bills/draft", "api/v1/bills/draft/receipt", "api/v1/bills/plain", "api/v1/bills/plain/receipt",
        "api/v1/bills/quantity", "api/v1/bills/quantity/receipt", "api/v1/bills/line-note", "api/v1/bills/line-note/receipt",
        "api/v1/bills/line-options", "api/v1/bills/line-options/receipt", "api/v1/bills/add-line", "api/v1/bills/add-line/receipt",
        "api/v1/bills/split", "api/v1/bills/split/receipt", "api/v1/bills/merge", "api/v1/bills/merge/receipt",
        "api/v1/bills/transfer", "api/v1/bills/transfer/receipt", "api/v1/bills/void-final-line", "api/v1/bills/void-final-line/receipt",
        "api/v1/bills/remove-line", "api/v1/bills/remove-line/receipt", "api/v1/bills/lock", "api/v1/bills/lock/receipt",
        "api/v1/bills/release-payment", "api/v1/bills/release-payment/receipt", "api/v1/payments/cash", "api/v1/payments/cash/receipt",
        "api/v1/payments/checkout", "api/v1/payments/checkout/receipt", "api/v1/tables/mark-clean", "api/v1/tables/mark-clean/receipt",
        // The shared remote service layer: every page contract the Client uses crosses this route.
        "api/v1/services"
    ];

    private static async Task<HttpStatusCode> StatusAsync(HttpClient raw, string route)
    {
        var isPost = BusinessPostRoutes.Contains(route);
        using var response = isPost ? await raw.PostAsJsonAsync(route, new { }) : await raw.GetAsync(route);
        return response.StatusCode;
    }

    [TestCase("wrong-password")]
    [TestCase("unknown-user")]
    [TestCase("inactive-user")]
    [TestCase("no-open-shift")]
    [Category("LanSession")]
    public async Task Windows_client_login_is_refused_without_a_session_for_invalid_accounts(string kind)
    {
        await using var f = await PairFixture.CreateAsync();
        await f.AddStaffAsync("staff-x", openShift: kind != "no-open-shift");
        if (kind == "inactive-user") await f.DeactivateUserAsync("staff-x");
        var client = await f.StartClientAsync(login: false);
        var (user, password) = kind switch
        {
            "wrong-password" => ("admin-e2e", "Wrong-password-1!"),
            "unknown-user" => ("nobody-e2e", Pw),
            _ => ("staff-x", Pw)
        };
        var before = f.Counts();
        await PairFixture.SubmitLoginAsync(client, user, password);
        if (kind == "no-open-shift")
        {
            // Same as the Server: valid credentials land on the shared open-shift page, not an error.
            await Assertions.Expect(client.Page.Locator("#opening-cash")).ToBeVisibleAsync(new() { Timeout = 20_000 });
        }
        else
        {
            await client.Page.WaitForFunctionAsync(
                "() => !!document.querySelector('[role=\"alert\"]') || location.href.includes('access-denied')", null, new() { Timeout = 20_000 });
        }
        Assert.That(await client.Page.GetByPlaceholder("Tìm kiếm sản phẩm...").CountAsync(), Is.Zero,
            "No shared sales workspace without an accepted session and open shift.");
        Assert.That(f.Counts(), Is.EqualTo(before));
        Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False);
        if (kind != "no-open-shift")
        {
            // The raw bearer path agrees with the UI: the credentials never yield a token.
            using var raw = f.NewRaw();
            using var response = await raw.PostAsJsonAsync("api/v1/login", new { username = user, password });
            Assert.That(response.StatusCode, Is.AnyOf(HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden));
        }
    }

    [TestCase("inactive")]
    [TestCase("permission")]
    [TestCase("shift")]
    [Category("LanSession")]
    public async Task Windows_server_side_revocation_ends_client_access_and_stale_ui_cannot_write(string cause)
    {
        await using var f = await PairFixture.CreateAsync();
        await f.AddLimitedStaffAsync("staff-l", PosPermission.SalesAccess, PosPermission.SalesCheckout);
        var client = await f.StartClientAsync("staff-l");
        using var raw = f.NewRaw();
        await f.LoginRawAsync(raw, "staff-l");
        foreach (var route in BusinessGetRoutes.Where(route => route != "api/v1/tables/reservations/current"))
            Assert.That(await StatusAsync(raw, route), Is.Not.AnyOf(HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden), $"{route} must work before revocation.");

        switch (cause)
        {
            case "inactive": await f.DeactivateUserAsync("staff-l"); break;
            case "permission": await f.RemoveAllPermissionsFromRoleAsync("staff-l"); break;
            default: await new SqliteWorkSessionStore(f.Database).MarkClosedAsync("staff-l-shift", DateTimeOffset.UtcNow, "staff-l"); break;
        }
        // /license only reports licence state for any valid bearer; it is not a permission- or shift-gated business route.
        // Routes needing a permission this limited role never held answer 401 before the shift check; the Sales routes
        // it did hold must answer exactly 403 when only the shift is gone.
        var salesRoutes = new[] { "api/v2/workspace/snapshot", "api/v1/catalog", "api/v1/bills/active", "api/v1/bills/draft", "api/v1/bills/lock" };
        foreach (var route in BusinessGetRoutes.Concat(BusinessPostRoutes).Where(route => route != "api/v1/license" || cause == "inactive"))
        {
            var status = await StatusAsync(raw, route);
            if (cause == "shift")
            {
                Assert.That(status, Is.AnyOf(HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized), $"{route} after shift closure");
                if (salesRoutes.Contains(route)) Assert.That(status, Is.EqualTo(HttpStatusCode.Forbidden), route);
            }
            else Assert.That(status, Is.EqualTo(HttpStatusCode.Unauthorized), $"{route} after {cause} revocation");
        }

        // A fresh mount of the shared sales page cannot write: for a still-valid bearer with a closed shift
        // admission already withholds the workspace (the shared open-shift page); for a revoked bearer it
        // goes to the login. In neither state can the page issue a Server write.
        var before = f.Counts();
        await client.Page.EvaluateAsync("() => Blazor.navigateTo('/')");
        if (cause == "shift")
        {
            await Assertions.Expect(client.Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/open-shift$"), new() { Timeout = 30_000 });
        }
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM open_bills"), Is.Zero);
        Assert.That(f.Counts(), Is.EqualTo(before));

        // Any navigation re-evaluates the session: identity is gone (401 → login), the role lost every
        // permission (the shared access-denied route, same as the Server UI), or the shift is closed
        // (the shared open-shift page).
        await client.Page.EvaluateAsync("() => Blazor.navigateTo('/access-denied')");
        await client.Page.EvaluateAsync("() => Blazor.navigateTo('/')");
        if (cause == "shift")
        {
            await Assertions.Expect(client.Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/open-shift$"), new() { Timeout = 20_000 });
        }
        else if (cause == "permission")
        {
            await Assertions.Expect(client.Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/access-denied$"), new() { Timeout = 20_000 });
        }
        else
        {
            await client.Page.Locator("#password").WaitForAsync(new() { Timeout = 20_000 });
        }
        Assert.That(await client.Page.GetByPlaceholder("Tìm kiếm sản phẩm...").CountAsync(), Is.Zero);
        Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False);
    }

    [Test]
    [Category("LanSession")]
    public async Task Windows_client_fails_closed_while_server_is_down_and_resumes_after_server_restart()
    {
        await using var f = await PairFixture.CreateAsync();
        var client = await f.StartClientAsync();
        await Assertions.Expect(client.Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();

        await f.Server.StopForRecoveryAsync();
        // A fresh mount reads the licence through the pinned connection; an unreachable server fails closed
        // into the shared access-denied route (a handled state), never an unhandled error or a local fallback.
        await client.Page.EvaluateAsync("() => Blazor.navigateTo('/bills')");
        await Assertions.Expect(client.Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/access-denied$"), new() { Timeout = 30_000 });
        Assert.That(await client.Page.Locator("#blazor-error-ui").IsVisibleAsync(), Is.False, "An unreachable Server is a handled state, not an unhandled exception.");
        Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False, "No local fallback database may appear while the Server is down.");

        await f.RestartServerAsync();
        // Sessions are in Server memory: the Client must authenticate again, never silently reuse a dead token.
        await client.Page.EvaluateAsync("() => Blazor.navigateTo('/logout')");
        await client.Page.Locator("#password").WaitForAsync(new() { Timeout = 20_000 });
        await PairFixture.LoginClientUiAsync(client, "admin-e2e");
        var orderCode = await PairFixture.SellAndPayCashAsync(client, WaterName, returnAfter: false);
        var order = await WaitForOrderAsync(f.Database, orderCode);
        Assert.That(order.Status, Is.EqualTo(OrderStatus.Paid));
        Assert.That(order.Method, Is.EqualTo(PaymentMethod.Cash));
        Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False);
    }

    [Test]
    [Category("LanSession")]
    public async Task Windows_client_enrolled_with_a_different_certificate_pin_never_authenticates()
    {
        await using var f = await PairFixture.CreateAsync();
        var client = await f.StartClientAsync(pin: string.Concat(Enumerable.Repeat("AB", 32)), login: false);
        var before = f.Counts();
        await PairFixture.SubmitLoginAsync(client, "admin-e2e", Pw);
        await Assertions.Expect(client.Page.GetByRole(AriaRole.Alert).First).ToBeVisibleAsync(new() { Timeout = 20_000 });
        Assert.That(await client.Page.GetByPlaceholder("Tìm kiếm sản phẩm...").CountAsync(), Is.Zero);
        Assert.That(f.Counts(), Is.EqualTo(before));
        Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False);
    }

    [Test]
    [Category("LanSession")]
    public async Task Windows_client_logout_requires_a_fresh_login_and_allows_a_different_staff_member()
    {
        await using var f = await PairFixture.CreateAsync();
        await f.AddStaffAsync("staff-b");
        var client = await f.StartClientAsync("admin-e2e");
        await client.Page.EvaluateAsync("() => Blazor.navigateTo('/logout')");
        await client.Page.Locator("#password").WaitForAsync(new() { Timeout = 20_000 });
        await client.Page.EvaluateAsync("() => Blazor.navigateTo('/')");
        await client.Page.Locator("#password").WaitForAsync(new() { Timeout = 20_000 });
        Assert.That(await client.Page.GetByPlaceholder("Tìm kiếm sản phẩm...").CountAsync(), Is.Zero,
            "A logged-out Client must not retain the shared sales workspace.");

        await PairFixture.LoginClientUiAsync(client, "staff-b");
        await PairFixture.AddItemToCartAsync(client.Page, WaterName);
        await PairFixture.SaveCurrentBillAsync(client);
        var bill = await f.WaitForActiveBillsAsync(1);
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM open_bill_audit WHERE BillId=? AND ActorId=?", bill.Id, "staff-b"), Is.GreaterThanOrEqualTo(1),
            "The post-logout write must be attributed to the new staff member.");
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM open_bill_audit WHERE BillId=? AND ActorId=?", bill.Id, "admin-e2e"), Is.Zero);
    }

    /// <summary>
    /// Measurement for the intermittent "There is no browser renderer with ID N" seen after a force-load
    /// logout/login (lan-interaction-final2.trx). It repeats A→B→A through the real UI and reports how many
    /// rounds completed, so a change to the navigation can be judged on rate rather than on one green run.
    /// Not part of the default LanSession set (slow); run with Category=LanSessionSoak.
    /// </summary>
    [Test]
    [Category("LanSessionSoak")]
    public async Task Windows_client_repeated_logout_and_actor_switch_keeps_the_renderer_healthy()
    {
        var rounds = int.TryParse(Environment.GetEnvironmentVariable("POS_E2E_SOAK_ROUNDS"), out var configured) && configured is > 0 and <= 50
            ? configured : 6;
        await using var f = await PairFixture.CreateAsync();
        await f.AddStaffAsync("staff-b");
        var client = await f.StartClientAsync("admin-e2e");
        var actors = new[] { "staff-b", "admin-e2e" };
        var completed = 0;
        try
        {
            for (var round = 1; round <= rounds; round++)
            {
                var next = actors[(round - 1) % 2];
                await client.Page.EvaluateAsync("() => Blazor.navigateTo('/logout')");
                await client.Page.Locator("#password").WaitForAsync(new() { Timeout = 30_000 });
                Assert.That(await client.Page.GetByPlaceholder("Tìm kiếm sản phẩm...").CountAsync(), Is.Zero,
                    $"Round {round}: logged-out Client kept the shared sales workspace.");
                await PairFixture.LoginClientUiAsync(client, next);
                Assert.That(await client.Page.Locator("#blazor-error-ui").IsVisibleAsync(), Is.False, $"Round {round}: Blazor error UI after login as {next}.");
                completed = round;
            }
        }
        finally
        {
            TestContext.Progress.WriteLine($"SOAK logout/login rounds completed {completed}/{rounds}");
            TestContext.AddTestAttachment(WriteSoakSummary(completed, rounds));
        }
        Assert.That(completed, Is.EqualTo(rounds));
        // A write after the final round is attributed to the actor who is signed in now.
        var finalActor = actors[(rounds - 1) % 2];
        await PairFixture.AddItemToCartAsync(client.Page, WaterName);
        await PairFixture.SaveCurrentBillAsync(client);
        var bill = await f.WaitForActiveBillsAsync(1);
        var finalAccount = await new SqliteUserStore(f.Database).FindByUsernameAsync(AccessPolicy.NormalizeUsername(finalActor));
        Assert.That(finalAccount, Is.Not.Null, "Resolve the expected actor's durable id, not its login name.");
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM open_bill_audit WHERE BillId=? AND ActorId=?", bill.Id, finalAccount!.Id), Is.GreaterThanOrEqualTo(1));
    }

    private static string WriteSoakSummary(int completed, int rounds)
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-soak-{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, $"logout/login rounds completed {completed}/{rounds}{Environment.NewLine}");
        return path;
    }

    [Test]
    [Category("LanSession")]
    public async Task Windows_every_business_route_rejects_anonymous_callers_and_health_stays_public()
    {
        await using var f = await PairFixture.CreateAsync();
        using var anonymous = f.NewRaw();
        var before = f.Counts();
        using (var health = await anonymous.GetAsync("api/v1/health")) Assert.That(health.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        foreach (var route in BusinessGetRoutes.Concat(BusinessPostRoutes))
            Assert.That(await StatusAsync(anonymous, route), Is.EqualTo(HttpStatusCode.Unauthorized), route);
        Assert.That(f.Counts(), Is.EqualTo(before));

        // A forged or truncated bearer is no better than none.
        anonymous.DefaultRequestHeaders.Authorization = new("Bearer", "not-a-real-token");
        foreach (var route in BusinessGetRoutes.Take(3).Concat(BusinessPostRoutes.Take(3)))
            Assert.That(await StatusAsync(anonymous, route), Is.EqualTo(HttpStatusCode.Unauthorized), route);
    }

    [Test]
    [Category("LanSession")]
    public async Task Windows_expired_licence_never_withholds_client_business_access_or_loses_server_data()
    {
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        await using var f = await PairFixture.CreateAsync(new Dictionary<string, string>
        { ["POS_LICENSE_PUBLIC_KEY_PEM"] = signer.ExportSubjectPublicKeyInfoPem() });
        var created = await f.CreateBillAsync(f.Api, 1, (WaterId, 1));
        var before = f.Counts();
        var now = DateTimeOffset.UtcNow;
        var entitlement = new LicenseEntitlement("lan-session-expired-e2e", "Standard", now.AddDays(-60), now.AddDays(-30), 14);
        Directory.CreateDirectory(f.Server.ArtifactDirectory);
        var licensePath = Path.Combine(f.Server.ArtifactDirectory, "synthetic-session-expired.bblicense");
        await File.WriteAllTextAsync(licensePath, JsonSerializer.Serialize(TestSignedEnvelopeSigner.Sign(entitlement, signer)));
        await f.Server.Page.EvaluateAsync("() => Blazor.navigateTo('/support')");
        await f.Server.Page.Locator("#distribution-status").WaitForAsync();
        await f.Server.Page.Locator("#distribution-license-file").SetInputFilesAsync(licensePath);
        var import = f.Server.Page.Locator("#distribution-import-license");
        await Assertions.Expect(import).ToBeEnabledAsync();
        await import.FocusAsync();
        await f.Server.Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(f.Server.Page.Locator("#distribution-status")).ToContainTextAsync("Hết hạn");

        // Licence enforcement removed (owner decision 2026-10-26): the expired licence is informational; the
        // LAN Client keeps business reads, and writes are only validated (an empty body is rejected, not 403).
        foreach (var route in new[] { "api/v2/workspace/snapshot", "api/v1/catalog", "api/v1/bills/active" })
            Assert.That(await StatusAsync(f.Raw, route), Is.EqualTo(HttpStatusCode.OK), route);
        foreach (var route in new[] { "api/v1/bills/draft", "api/v1/bills/lock", "api/v1/payments/cash" })
            Assert.That(await StatusAsync(f.Raw, route), Is.Not.AnyOf(HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized), route);
        Assert.That(f.Counts(), Is.EqualTo(before));
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM open_bills WHERE Id=?", created.BillId!), Is.EqualTo(1), "A licence change must never erase the saved bill.");
        Assert.That((await f.Api.SessionAsync())?.UserId, Is.EqualTo(f.Actor.UserId));
    }
}
