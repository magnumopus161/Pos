using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.E2E.Tests;

/// <summary>One real Windows LanServer, isolated server store and any number of independent physical clients.</summary>
public sealed class PhysicalAndroidLanFixture : IAsyncDisposable
{
    public const string Password = "E2e-secure-123!"; // Disposable synthetic account only.
    public const string ProductName = "Physical LAN water E2E";
    private readonly List<PhysicalAndroidApp> _clients = [];
    private string[] _serverArguments = [];
    private bool _serverStopped;
    public WebViewApp Server { get; private set; } = null!;
    public string Database => Path.Combine(Server.DataDirectory, "pos.db3");
    public Uri Origin { get; private set; } = null!;
    public int Port { get; private set; }
    public bool UsbTransport { get; private set; }

    public static async Task<PhysicalAndroidLanFixture> CreateAsync()
    {
        if (Environment.GetEnvironmentVariable("POS_RUN_WEBVIEW_E2E") != "1") Assert.Ignore("Set POS_RUN_WEBVIEW_E2E=1.");
        var executable = Environment.GetEnvironmentVariable("POS_E2E_LAN_SERVER_APP_PATH");
        if (string.IsNullOrWhiteSpace(executable) || !File.Exists(executable)) Assert.Fail("Provide fresh Windows LanServer POS_E2E_LAN_SERVER_APP_PATH.");
        var transport = Environment.GetEnvironmentVariable("POS_E2E_ANDROID_TRANSPORT") ?? "wifi";
        if (transport is not "wifi" and not "usb-reverse") throw new ArgumentException("Transport must be wifi or usb-reverse.");
        var address = transport == "usb-reverse" ? "127.0.0.1" : Environment.GetEnvironmentVariable("POS_E2E_ANDROID_SERVER_ADDRESS");
        if (!IPAddress.TryParse(address, out var parsed) || parsed.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork ||
            (transport == "wifi" && (IPAddress.IsLoopback(parsed) || parsed.Equals(IPAddress.Any))))
            throw new ArgumentException("WiFi requires POS_E2E_ANDROID_SERVER_ADDRESS = host's actual LAN IPv4, not loopback/wildcard.");
        var f = new PhysicalAndroidLanFixture { Port = PhysicalAndroidApp.FreePort(), UsbTransport = transport == "usb-reverse" };
        f.Origin = new Uri($"https://{address}:{f.Port}/");
        f._serverArguments = [$"--lan-listen={address}", $"--lan-port={f.Port}"];
        try
        {
            f.Server = await WebViewApp.StartAsync("open-shift", childArguments: f._serverArguments, executablePath: executable);
            await f.Server.Page.GetByPlaceholder("Tìm kiếm sản phẩm...").WaitForAsync(new() { Timeout = 60_000 });
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    await new SqliteCategoryStore(f.Database).SaveAsync(new Category("physical-lan-cat", "Physical LAN"));
                    await new SqliteProductStore(f.Database).SaveAsync(new Product("physical-lan-water", ProductName, 10_000m, "Physical LAN", categoryId: "physical-lan-cat"));
                    await new SqliteSettingsStore(f.Database).SetVatRateAsync(0.08m);
                    break;
                }
                catch (SQLiteException error) when (attempt < 4 && (error.Result is SQLite3.Result.Busy or SQLite3.Result.Locked ||
                    error.Message.Contains("UNIQUE constraint failed", StringComparison.Ordinal))) { await Task.Delay(500); }
            }
            return f;
        }
        catch { await f.DisposeAsync(); throw; }
    }

    public async Task<PhysicalAndroidApp> AddClientAsync(string serial)
    {
        var client = await PhysicalAndroidApp.StartAsync(serial); _clients.Add(client);
        if (UsbTransport) await client.AdbAsync("reverse", $"tcp:{Port}", $"tcp:{Port}");
        await File.WriteAllTextAsync(Path.Combine(client.EvidenceDirectory, "transport.txt"),
            UsbTransport ? "USB transport via adb reverse; NOT physical WiFi proof.\n" : "WiFi LAN endpoint; no adb reverse configured by harness. Verify WLAN/interface independently.\n");
        if (!UsbTransport)
        {
            var reverse = await client.AdbAsync("reverse", "--list");
            Assert.That(reverse.Contains($"tcp:{Port}", StringComparison.Ordinal), Is.False, "WiFi evidence must not silently use existing adb reverse.");
            var route = await client.AdbAsync("shell", "ip", "route", "get", Origin.Host);
            var wlan = Regex.Match(route, @"\bdev\s+(wlan[A-Za-z0-9_-]*|wifi[A-Za-z0-9_-]*)\b");
            Assert.That(wlan.Success, Is.True, "Physical WiFi acceptance requires Android route to Server over a WLAN interface (not mobile data/USB).");
            await File.AppendAllTextAsync(Path.Combine(client.EvidenceDirectory, "transport.txt"), "android-interface=" + wlan.Groups[1].Value + "\n");
        }
        // install -r preserves SecureStorage. Re-pair through the explicit login action, never pm clear/uninstall.
        if (await client.Page.Locator("#lan-discover").CountAsync() == 0)
        {
            // The previous scenario leaves the Android soft keyboard open over the login form, which resizes the
            // WebView and makes the repair trigger never "stable" for a click. Clear focus first.
            await client.BlurAsync();
            await client.Page.EvaluateAsync("() => Blazor.navigateTo('/login')");
            var repair = client.Page.Locator("#lan-repair-trigger");
            await repair.WaitForAsync(new() { Timeout = 45_000 });
            await client.BlurAsync();
            await repair.ScrollIntoViewIfNeededAsync();
            await repair.ClickAsync(new() { Timeout = 45_000 });
            await client.Page.Locator("#lan-repair-confirm").ClickAsync(new() { Timeout = 45_000 });
        }
        await client.Page.Locator("#lan-discover").WaitForAsync();
        return client;
    }

    public async Task SelectServerAsync(PhysicalAndroidApp client)
    {
        if (UsbTransport)
        {
            // UDP discovery cannot traverse adb reverse. The retained endpoint fallback selects the owned loopback
            // Server for this explicitly-labelled USB transport; no pairing secret is entered or displayed.
            await client.Page.Locator("#lan-server-endpoint").FillAsync(Origin.AbsoluteUri);
            await client.Page.Locator("#lan-server-endpoint").BlurAsync();
        }
        else
        {
            var candidate = client.Page.Locator("[data-testid='lan-server-candidate']")
                .Filter(new() { HasText = Origin.Host }).First;
            string state = "not-captured";
            try
            {
                // Real Wi-Fi broadcast delivery is lossy (measured 40-100% per search depending on conditions), so an
                // operator presses "search" again. Do the same, bounded, instead of betting on one 3 s search.
                // The page also searches on load, so a candidate may already be present before the first click.
                var found = false;
                for (var attempt = 0; attempt < 8 && !found; attempt++)
                {
                    var search = client.Page.Locator("#lan-discover");
                    await Assertions.Expect(search).ToBeEnabledAsync(new() { Timeout = 20_000 });
                    if (attempt > 0 || await candidate.CountAsync() == 0) await search.ClickAsync();
                    try
                    {
                        await Assertions.Expect(candidate).ToBeEnabledAsync(new() { Timeout = 6_000 });
                        found = true;
                    }
                    catch (PlaywrightException) { /* no reply in this search; search again */ }
                }
                if (!found)
                {
                    state = await DescribeConnectPageAsync(client);
                    throw new TimeoutException("No discovery search found the expected Server.");
                }
                await candidate.ClickAsync();
                await Assertions.Expect(candidate).ToHaveAttributeAsync("aria-pressed", "true");
            }
            catch (Exception error) when (error is TimeoutException or PlaywrightException)
            {
                if (state == "not-captured") state = await DescribeConnectPageAsync(client);
                // Locator call logs include the actual private host address. Keep this diagnostic redacted
                // rather than attaching the original exception or claiming an undiscovered Server is safe.
                var detail = error.Message.Replace(Origin.Host, "[host]", StringComparison.Ordinal);
                detail = System.Text.RegularExpressions.Regex.Replace(detail, @"\b\d{1,3}(\.\d{1,3}){3}\b", "[ip]");
                throw new TimeoutException($"Physical WLAN discovery did not select the expected Server ({error.GetType().Name}); {state}. Detail (addresses redacted): {detail[..Math.Min(detail.Length, 500)]}");
            }
        }
        await Assertions.Expect(client.Page.Locator("#lan-server-endpoint")).ToHaveValueAsync(Origin.AbsoluteUri);
        await Assertions.Expect(client.Page.Locator("#lan-pairing-one-tap")).ToBeEnabledAsync();
    }

    /// <summary>Booleans and counts only (no addresses) describing the Connect page when selection failed.</summary>
    private static async Task<string> DescribeConnectPageAsync(PhysicalAndroidApp client)
    {
        try
        {
            return await client.Page.EvaluateAsync<string>("""
                () => {
                    const q = s => document.querySelector(s);
                    const candidates = [...document.querySelectorAll("[data-testid='lan-server-candidate']")];
                    return `page-state: path=${location.pathname}; discoverDisabled=${!!q('#lan-discover')?.disabled}; ` +
                        `candidates=${candidates.length}; candidatesDisabled=${candidates.filter(c => c.disabled).length}; ` +
                        `pairingWaiting=${!!q('#lan-pairing-waiting')}; hasAlert=${!!q('[role=alert]')}; ` +
                        `blazorError=${getComputedStyle(q('#blazor-error-ui') || document.body).display !== 'none' && !!q('#blazor-error-ui')}`;
                }
                """);
        }
        catch (PlaywrightException) { return "page-state: unavailable"; }
    }

    public async Task RequestPairAsync(PhysicalAndroidApp client)
    {
        await SelectServerAsync(client);
        await client.Page.Locator("#lan-pairing-one-tap").ClickAsync();
        await Server.Page.Locator("#lan-pairing-request").WaitForAsync(new() { Timeout = 60_000 });
    }
    public async Task PairAsync(PhysicalAndroidApp client)
    {
        await RequestPairAsync(client);
        await Server.Page.Locator("#lan-pairing-approve").ClickAsync();
        await client.Page.Locator("#username").WaitForAsync(new() { Timeout = 60_000 });
        await client.AssertNoLocalDatabaseAsync();
    }
    public static async Task LoginAsync(PhysicalAndroidApp client, string username = "admin-e2e", string password = Password, bool expectSuccess = true, bool waitForResult = true)
    {
        await client.Page.Locator("#username").FillAsync(username);
        await client.Page.Locator("#username").BlurAsync();
        await client.Page.Locator("#password").FillAsync(password);
        await client.Page.Locator("#password").BlurAsync();
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Đăng nhập", Exact = true }).ClickAsync();
        if (!waitForResult) return;
        if (expectSuccess) await client.Page.GetByPlaceholder("Tìm kiếm sản phẩm...").WaitForAsync(new() { Timeout = 60_000 });
        else await Assertions.Expect(client.Page.GetByRole(AriaRole.Alert).First).ToBeVisibleAsync();
    }
    public static async Task AddProductAsync(PhysicalAndroidApp client)
    {
        var page = client.Page;
        await page.GetByPlaceholder("Tìm kiếm sản phẩm...").FillAsync(ProductName);
        await page.GetByPlaceholder("Tìm kiếm sản phẩm...").BlurAsync();
        var tile = page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = ProductName });
        for (var attempt = 0; ; attempt++)
        {
            await tile.ClickAsync();
            try
            {
                await page.WaitForFunctionAsync("name => (document.querySelector('dialog#product-configurator')?.innerText || '').includes(name)",
                    ProductName, new() { Timeout = 5_000 }); break;
            }
            catch (TimeoutException) when (attempt < 4)
            {
                var cancel = page.Locator("dialog#product-configurator").GetByRole(AriaRole.Button, new() { Name = "Hủy", Exact = true });
                if (await cancel.IsVisibleAsync()) await cancel.ClickAsync();
            }
        }
        var add = page.Locator("dialog#product-configurator").GetByRole(AriaRole.Button, new() { Name = "Thêm vào giỏ", Exact = true });
        await Assertions.Expect(add).ToBeEnabledAsync(new() { Timeout = 30_000 }); await add.ClickAsync();
        await Assertions.Expect(page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart", Exact = true })).ToContainTextAsync(ProductName);
    }
    public static async Task<string> SellCashAsync(PhysicalAndroidApp client, bool checkBoundary = true)
    {
        await AddProductAsync(client);
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Hoàn tất", Exact = true }).ClickAsync();
        try { await client.Page.Locator("[data-checkout-stage='ready']").WaitForAsync(new() { Timeout = 60_000 }); }
        catch (TimeoutException)
        {
            // Operator-facing Vietnamese copy and booleans only; no addresses or credentials.
            var state = await client.Page.EvaluateAsync<string>("""
                () => {
                    const alerts = [...document.querySelectorAll('[role=alert]')].map(e => e.innerText.trim().slice(0, 160));
                    const stage = document.querySelector('[data-checkout-stage]')?.getAttribute('data-checkout-stage');
                    return `path=${location.pathname}; stage=${stage ?? 'none'}; alerts=${JSON.stringify(alerts)}; ` +
                        `saleBlocked=${!!document.querySelector('#license-sale-blocked')}; loadError=${!!document.querySelector('#sales-load-error')}`;
                }
                """);
            var safe = System.Text.RegularExpressions.Regex.Replace(state, @"\b\d{1,3}(\.\d{1,3}){3}\b", "[ip]");
            throw new TimeoutException("Checkout never became ready after Hoàn tất: " + safe);
        }
        // The Android Client is a LAN Client: the Server issues its bill code as LAN-... (the Server's own local
        // save issues ORD-...). Wait for either server-issued code, never for a client-invented one.
        await Assertions.Expect(client.Page.Locator("header p"))
            .ToContainTextAsync(new System.Text.RegularExpressions.Regex("(?:ORD|LAN)-[0-9A-Z]"));
        var code = (await client.Page.Locator("header p").InnerTextAsync()).Trim();
        var cash = client.Page.GetByRole(AriaRole.Button, new() { Name = "Tiền mặt", Exact = true });
        if (await cash.CountAsync() > 0) await cash.ClickAsync();
        var confirm = client.Page.GetByRole(AriaRole.Button, new() { Name = "Xác nhận thanh toán", Exact = true });
        if (checkBoundary) await Assertions.Expect(confirm).ToBeDisabledAsync(); // Zero tender cannot settle.
        await client.Page.Locator("[data-checkout-stage='ready'] button.rounded-full").First.ClickAsync();
        await confirm.ClickAsync();
        await Assertions.Expect(client.Page.GetByRole(AriaRole.Alert).First).ToContainTextAsync("Đã thanh toán đơn", new() { Timeout = 60_000 });
        return code;
    }

    public async Task AssertCashAsync(string code)
    {
        Order? order = null;
        await PhysicalAndroidApp.EventuallyAsync(async () =>
        {
            order = (await new SqliteOrderStore(Database).ByDateAsync(DateOnly.FromDateTime(DateTime.Now))).SingleOrDefault(x => x.Code == code);
            return order is not null;
        }, "authoritative cash order");
        Assert.Multiple(() =>
        {
            Assert.That(order!.Status, Is.EqualTo(OrderStatus.Paid)); Assert.That(order.Method, Is.EqualTo(PaymentMethod.Cash));
            Assert.That(order.Total, Is.EqualTo(10_800m)); Assert.That(order.Tendered, Is.EqualTo(order.Total)); Assert.That(order.Change, Is.Zero);
            Assert.That(order.Payments.Count(x => x.Method == PaymentMethod.Cash), Is.EqualTo(1));
            Assert.That(Value<int>("SELECT COUNT(*) FROM orders WHERE Code=?", code), Is.EqualTo(1));
            Assert.That(Value<int>("SELECT COUNT(*) FROM payment_sessions WHERE OrderCode=? AND Status=?", code, (int)PaymentSessionStatus.Paid), Is.EqualTo(1));
            Assert.That(Value<int>("SELECT COUNT(*) FROM open_bills WHERE OrderCode=? AND State=?", code, (int)OpenBillState.Paid), Is.EqualTo(1));
            Assert.That(Value<int>("SELECT COUNT(*) FROM open_bill_audit WHERE BillId IN (SELECT Id FROM open_bills WHERE OrderCode=?)", code), Is.GreaterThan(0), "Server bill lifecycle retains downstream audit history.");
            Assert.That(Value<int>("SELECT COUNT(*) FROM cash_movements WHERE OrderCode=? AND Type=?", code, (int)CashMovementType.CashSale), Is.EqualTo(1));
            Assert.That(Value<int>("SELECT COUNT(*) FROM cash_movements WHERE OrderCode=? AND Type=?", code, (int)CashMovementType.Change), Is.Zero);
            Assert.That(Value<int>("SELECT COUNT(*) FROM lan_cash_payment_commands WHERE OrderCode=? AND CommandJson LIKE '%prepared-settle.v1:%'", code), Is.EqualTo(1));
        });
        foreach (var client in _clients) await client.AssertNoLocalDatabaseAsync();
    }
    public T Value<T>(string sql, params object[] args)
    {
        using var db = new SQLiteConnection(Database, SQLiteOpenFlags.ReadOnly | SQLiteOpenFlags.SharedCache); return db.ExecuteScalar<T>(sql, args);
    }

    /// <summary>Counts rows in a LAZY table without creating it. The production stores create each ledger on first
    /// use, so a freshly bootstrapped Server legitimately has no `orders` table yet and a direct query throws
    /// "no such table" - an absent ledger safely counts as zero, never as a failure to read the database.</summary>
    public int Count(string table, string? where = null, params object[] args)
    {
        using var db = new SQLiteConnection(Database, SQLiteOpenFlags.ReadOnly | SQLiteOpenFlags.SharedCache);
        if (db.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=?", table) == 0) return 0;
        return db.ExecuteScalar<int>("SELECT COUNT(*) FROM " + table + (where is null ? "" : " WHERE " + where), args);
    }
    public async Task AddActorAsync(string username, params PosPermission[] permissions)
    {
        var users = new SqliteUserStore(Database); var now = DateTimeOffset.Now;
        // The authorization actor of a managed save is a USER ID, never the username: passing the literal "admin-e2e"
        // here made every synthetic role/user save fail as unauthorized, which is what blocked the permission-denial
        // scenario. Resolve the administrator the bootstrap seeded instead of guessing its id.
        var actorId = Value<string>("SELECT Id FROM users WHERE NormalizedUsername='ADMIN-E2E'")
            ?? Value<string>("SELECT Id FROM users ORDER BY CreatedAt LIMIT 1");
        Assert.That(actorId, Is.Not.Null.And.Not.Empty, "the seeded administrator must exist before adding a synthetic actor");
        var role = new RoleRecord(username + "-role", username, username.ToUpperInvariant(), "Synthetic physical E2E", true,
            new HashSet<PosPermission>(permissions), now, now);
        // The running Server process owns this SQLite file, so a direct synthetic write can lose the race with its
        // writers and come back Busy/Locked. The fixture's own bootstrap seeding retries for the same reason.
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                Assert.That((await ((IRoleStore)users).SaveManagedAsync(role, actorId!, PermissionClaimCatalog.EveryPermission, confirmAccessReduction: true)).Success, Is.True);
                Assert.That((await users.SaveManagedAsync(new UserAccount(username, username, username.ToUpperInvariant(), username,
                    role.Id, role.Name, true, new Pbkdf2PasswordHasher().Hash(Password), role.Claims, true, now, now),
                    actorId!, PermissionClaimCatalog.EveryPermission)).Success, Is.True);
                break;
            }
            catch (SQLiteException error) when (attempt < 9 && (error.Result is SQLite3.Result.Busy or SQLite3.Result.Locked))
            {
                await Task.Delay(500);
            }
        }
        await new SqliteWorkSessionStore(Database).SaveAsync(new WorkSession(username + "-shift", username, username, UserRole.Cashier,
            DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0L, now));
    }
    public async Task StopServerAsync() { await Server.StopForRecoveryAsync(); _serverStopped = true; }
    public async Task RecoverServerAsync()
    {
        await Server.RestartAsync(childArguments: [.. _serverArguments, "--e2e-bootstrap", "--e2e-mode=authenticated"]);
        _serverStopped = false;
        await Server.Page.GetByPlaceholder("Tìm kiếm sản phẩm...").WaitForAsync(new() { Timeout = 60_000 });
    }
    public async ValueTask DisposeAsync()
    {
        var failures = new List<Exception>();
        foreach (var client in _clients)
        {
            try { if (UsbTransport) await client.AdbAsync("reverse", "--remove", $"tcp:{Port}"); }
            catch (Exception error) { failures.Add(error); }
            try { await client.DisposeAsync(); }
            catch (Exception error) { failures.Add(error); }
        }
        if (Server is not null)
        {
            try
            {
                if (!_serverStopped)
                {
                    var evidence = Path.Combine(Server.ArtifactDirectory, "physical-lan-server-final.png");
                    Directory.CreateDirectory(Server.ArtifactDirectory);
                    await Server.Page.ScreenshotAsync(new() { Path = evidence, FullPage = true,
                        Mask = [Server.Page.Locator("input, textarea, #lan-pairing-request, #lan-pairing-request-name")] });
                    TestContext.AddTestAttachment(evidence);
                }
            }
            catch (Exception error) { TestContext.Progress.WriteLine("Server evidence unavailable: " + error.GetType().Name); }
            try { await Server.DisposeAsync(); }
            catch (Exception error) { failures.Add(error); }
        }
        if (failures.Count > 0) throw new AggregateException("Physical fixture cleanup failed; verify dedicated processes/forwards only.", failures);
    }
}
