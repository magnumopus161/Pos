using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.E2E.Tests;

// Shared harness for the Server <-> Client INTERACTION scenarios (multi-client visibility, concurrency,
// session lifecycle, bill-operation contracts). One fixture owns one native LanServer process and any
// number of native LanClient processes, each with an isolated data directory and WebView2 profile.
//
// Known harness limit: MAUI SecureStorage is per OS user, so concurrent Client processes on one PC share
// the durable LAN intent slots. Scenarios that run two Client UIs therefore do not leave payment/edit
// intents unresolved on a Client; those commands are driven through separate pinned API sessions.
public sealed partial class WebViewLanTwoDeviceTests
{
    private const string Pw = "E2e-secure-123!";
    private const string WaterId = "lan-water", WaterName = "Lan water E2E";
    private const string CoffeeId = "lan-coffee", CoffeeName = "Lan coffee E2E";
    private const string TeaId = "lan-tea", TeaName = "Lan tea E2E";
    private const string SizeGroupId = "lan-size", LargeId = "lan-large", SmallId = "lan-small";
    private static string TableId(int n) => "lan-t" + n;
    private static string TableName(int n) => "Lan table " + n;

    private sealed class PairFixture : IAsyncDisposable
    {
        private readonly List<WebViewApp> _clients = [];
        private readonly List<IDisposable> _disposables = [];
        private string[] _serverArguments = [];

        public required WebViewApp Server { get; init; }
        public required string ClientExe { get; init; }
        public required int Port { get; init; }
        public required string Pin { get; init; }
        public LanPinnedClient Api { get; private set; } = null!;
        public HttpClient Raw { get; private set; } = null!;
        public LanSessionSnapshot Actor { get; private set; } = null!;
        public IReadOnlyList<WebViewApp> Clients => _clients;
        public string Database => Path.Combine(Server.DataDirectory, "pos.db3");
        public Uri Origin => new($"https://127.0.0.1:{Port}/");

        public static async Task<PairFixture> CreateAsync(IReadOnlyDictionary<string, string>? serverEnvironment = null,
            IReadOnlyList<string>? extraServerArguments = null)
        {
            var serverExe = Environment.GetEnvironmentVariable("POS_E2E_LAN_SERVER_APP_PATH");
            var clientExe = Environment.GetEnvironmentVariable("POS_E2E_LAN_CLIENT_APP_PATH");
            if (string.IsNullOrWhiteSpace(serverExe) || !File.Exists(serverExe) ||
                string.IsNullOrWhiteSpace(clientExe) || !File.Exists(clientExe))
                Assert.Ignore("Set POS_E2E_LAN_SERVER_APP_PATH/POS_E2E_LAN_CLIENT_APP_PATH to fresh immutable role builds and POS_RUN_WEBVIEW_E2E=1.");
            var port = FreePort();
            string[] arguments = ["--lan-listen=127.0.0.1", $"--lan-port={port}", .. extraServerArguments ?? []];
            var server = await WebViewApp.StartAsync("open-shift", "/", childEnvironment: serverEnvironment,
                childArguments: arguments, executablePath: serverExe);
            PairFixture? fixture = null;
            try
            {
                await server.Page.GetByPlaceholder("Tìm kiếm sản phẩm...").WaitForAsync(new() { Timeout = 30_000 });
                var database = Path.Combine(server.DataDirectory, "pos.db3");
                await SeedWithFirstRunRetryAsync(database);
                var pin = await CertificatePinAsync(port);
                fixture = new PairFixture { Server = server, ClientExe = clientExe, Port = port, Pin = pin, _serverArguments = arguments };
                fixture.Api = fixture.Track(new LanPinnedClient(fixture.Origin, pin));
                Assert.That(await fixture.Api.LoginAsync("admin-e2e", Pw), Is.True);
                fixture.Actor = (await fixture.Api.SessionAsync())!;
                Assert.That(fixture.Actor.WorkSessionId, Is.Not.Empty);
                fixture.Raw = fixture.NewRaw();
                await fixture.LoginRawAsync(fixture.Raw, "admin-e2e");
                return fixture;
            }
            catch
            {
                await CaptureAsync(server, "lan-pair-setup-failure");
                if (fixture is not null) await fixture.DisposeAsync(); else await server.DisposeAsync();
                throw;
            }
        }

        /// <summary>
        /// The Server process seeds its first-run catalogue rows lazily (find-then-insert) when its own product
        /// store is first used. A test store opened at the same moment may insert the same first-run row and lose
        /// with a UNIQUE conflict, or meet the app's write lock (Busy); that harness race is retried (seeding is
        /// idempotent upserts), never treated as a product failure.
        /// </summary>
        private static async Task SeedWithFirstRunRetryAsync(string database)
        {
            for (var attempt = 1; ; attempt++)
            {
                try { await SeedAsync(database); return; }
                catch (SQLiteException error) when (attempt < 5 && (error.Message.Contains("UNIQUE constraint failed", StringComparison.Ordinal) ||
                    error.Result is SQLite3.Result.Busy or SQLite3.Result.Locked))
                {
                    TestContext.Progress.WriteLine($"First-run catalogue seed race, retry {attempt}: {error.Message}");
                    await Task.Delay(500);
                }
            }
        }

        private static async Task SeedAsync(string database)
        {
            await new SqliteCategoryStore(database).SaveAsync(new Category("lan-cat", "Lan drinks"));
            var products = new SqliteProductStore(database);
            await products.SaveAsync(new Product(WaterId, WaterName, 10_000m, "Lan drinks", categoryId: "lan-cat"));
            await products.SaveAsync(new Product(CoffeeId, CoffeeName, 30_000m, "Lan drinks", categoryId: "lan-cat"));
            await products.SaveAsync(new Product(TeaId, TeaName, 20_000m, "Lan drinks", categoryId: "lan-cat"));
            await new SqliteOptionGroupStore(database).SaveAsync(new MenuOptionGroup(SizeGroupId, "Size", OptionSelectionMode.Single, 1, 1, 0,
                Values: [new MenuOptionValue(LargeId, "Large", 5_000m, 0), new MenuOptionValue(SmallId, "Small", 0m, 1)]));
            await new SqliteProductOptionAssignmentStore(database).SaveForProductAsync(TeaId, [new(TeaId, SizeGroupId, 0, true)]);
            await new SqliteSettingsStore(database).SetVatRateAsync(0.08m);
            var tables = new SqliteDiningTableStore(database);
            await tables.SaveAreaAsync(new("lan-area", "Lan area"));
            // Table saves are CAS-guarded; after a retried partial seed the rows already carry a revision,
            // so only create the tables that are not present yet (seeding stays idempotent).
            var existing = (await tables.TablesAsync()).Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
            for (var n = 1; n <= 5; n++)
                if (!existing.Contains(TableId(n)))
                    await tables.SaveTableAsync(new(TableId(n), "lan-area", TableName(n)));
        }

        public T Track<T>(T disposable) where T : IDisposable { _disposables.Add(disposable); return disposable; }

        public HttpClient NewRaw() => Track(new HttpClient(new HttpClientHandler
        {
            UseProxy = false, AllowAutoRedirect = false,
            ServerCertificateCustomValidationCallback = (_, certificate, _, _) => certificate is not null &&
                CryptographicOperations.FixedTimeEquals(SHA256.HashData(certificate.RawData), Convert.FromHexString(Pin))
        }) { BaseAddress = Origin, Timeout = TimeSpan.FromSeconds(20) });

        public async Task LoginRawAsync(HttpClient raw, string username, string password = Pw)
        {
            raw.DefaultRequestHeaders.Authorization = null;
            using var response = await raw.PostAsJsonAsync("api/v1/login", new { username, password });
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            using var login = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            raw.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.RootElement.GetProperty("token").GetString());
        }

        public async Task<LanPinnedClient> LoginApiAsync(string username, string password = Pw)
        {
            var api = Track(new LanPinnedClient(Origin, Pin));
            Assert.That(await api.LoginAsync(username, password), Is.True, $"{username} must log in over pinned HTTPS.");
            return api;
        }

        /// <summary>Adds an Administrator with its own open shift (one reservation/session slot per actor and shift).</summary>
        public async Task<string> AddStaffAsync(string username, bool openShift = true)
        {
            var users = new SqliteUserStore(Database);
            var now = DateTimeOffset.Now;
            Assert.That((await users.SaveManagedAsync(new UserAccount(username, username, username.ToUpperInvariant(), "Staff " + username,
                UserRole.Administrator, new Pbkdf2PasswordHasher().Hash(Pw), PermissionClaimCatalog.EveryPermission, true, now, now),
                Actor.UserId, PermissionClaimCatalog.EveryPermission)).Success, Is.True);
            if (openShift)
                await new SqliteWorkSessionStore(Database).SaveAsync(QrShift(username + "-shift", username, UserRole.Administrator));
            return username;
        }

        public async Task DeactivateUserAsync(string username)
        {
            var users = new SqliteUserStore(Database);
            await users.SaveAsync((await ((IUserStore)users).FindByIdAsync(username))! with { IsActive = false });
        }

        public async Task RemoveAllPermissionsFromRoleAsync(string username)
        {
            var users = new SqliteUserStore(Database);
            var role = new RoleRecord(username + "-role", username + " role", (username + " role").ToUpperInvariant(), "synthetic E2E", true,
                new HashSet<PosPermission>(), DateTimeOffset.Now, DateTimeOffset.Now);
            Assert.That((await ((IRoleStore)users).SaveManagedAsync(role, Actor.UserId, PermissionClaimCatalog.EveryPermission, confirmAccessReduction: true)).Success, Is.True);
        }

        /// <summary>Adds a user whose role holds only the given permissions, with an open shift.</summary>
        public async Task<string> AddLimitedStaffAsync(string username, params PosPermission[] permissions)
        {
            var users = new SqliteUserStore(Database);
            var now = DateTimeOffset.Now;
            var role = new RoleRecord(username + "-role", username + " role", (username + " role").ToUpperInvariant(), "synthetic E2E", true,
                new HashSet<PosPermission>(permissions), now, now);
            Assert.That((await ((IRoleStore)users).SaveManagedAsync(role, Actor.UserId, PermissionClaimCatalog.EveryPermission, confirmAccessReduction: true)).Success, Is.True);
            Assert.That((await users.SaveManagedAsync(new UserAccount(username, username, username.ToUpperInvariant(), "Limited " + username,
                role.Id, role.Name, true, new Pbkdf2PasswordHasher().Hash(Pw), role.Claims, true, now, now),
                Actor.UserId, PermissionClaimCatalog.EveryPermission)).Success, Is.True);
            await new SqliteWorkSessionStore(Database).SaveAsync(QrShift(username + "-shift", username, UserRole.Cashier));
            return username;
        }

        public async Task<WebViewApp> StartClientAsync(string username = "admin-e2e", string? pin = null, bool login = true,
            IReadOnlyList<string>? extraArguments = null)
        {
            var client = await WebViewApp.StartAsync(childArguments:
            [
                $"--lan-server={Origin}", $"--lan-cert-sha256={pin ?? Pin}",
                // MAUI SecureStorage is per OS user, so a scenario that saves a draft or opens a QR session leaves
                // a durable intent that the NEXT scenario's different server/certificate correctly rejects. Clear
                // every durable intent key here so each scenario starts from a clean device.
                "--e2e-reset-lan-cash-intent", "--e2e-reset-lan-checkout-intent", "--e2e-reset-lan-bill-edit-intent",
                "--e2e-reset-lan-draft-intent", "--e2e-reset-lan-qr-intent",
                .. extraArguments ?? []
            ], executablePath: ClientExe);
            _clients.Add(client);
            if (login) await LoginClientUiAsync(client, username);
            Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False, "A LAN Client must never create a local authority database.");
            return client;
        }

        // ---- Shared-page interaction helpers (the same UI on Server and Client) ----------------------------

        /// <summary>Adds one product through the shared sales page: search, configurator, add to cart.</summary>
        public static async Task AddItemToCartAsync(IPage page, string productName)
        {
            await page.GetByPlaceholder("Tìm kiếm sản phẩm...").FillAsync(productName);
            var tile = page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = productName });
            await Assertions.Expect(tile, $"shared product tile for {productName}").ToBeVisibleAsync(new() { Timeout = 20_000 });
            // A re-render can replace the tile between the actionability check and the click dispatch, so a
            // click can be lost (dialog never opens, or opens without BeginConfigure running). Mirror a human:
            // close a product-less dialog and click again.
            var cancel = page.Locator("dialog#product-configurator").GetByRole(AriaRole.Button, new() { Name = "Hủy" });
            for (var attempt = 0; ; attempt++)
            {
                await tile.ClickAsync();
                try
                {
                    await page.WaitForFunctionAsync(
                        "name => (document.querySelector('dialog#product-configurator')?.innerText || '').includes(name)", productName,
                        new() { Timeout = 5_000 });
                    break;
                }
                catch (TimeoutException) when (attempt < 4)
                {
                    if (await cancel.IsVisibleAsync()) await cancel.ClickAsync();
                    await Task.Delay(500);
                }
                catch (TimeoutException)
                {
                    var dialog = await page.EvaluateAsync<string>("() => (document.querySelector('dialog#product-configurator')?.innerText || '').slice(0, 200)");
                    Assert.Fail($"The configurator never opened for {productName}. Dialog={dialog}");
                }
            }
            var add = page.Locator("dialog#product-configurator").GetByRole(AriaRole.Button, new() { Name = "Thêm vào giỏ", Exact = true });
            await Assertions.Expect(add).ToBeEnabledAsync(new() { Timeout = 30_000 });
            await add.ClickAsync();
            await Assertions.Expect(page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart", Exact = true }))
                .ToContainTextAsync(productName, new() { Timeout = 20_000 });
            await page.GetByPlaceholder("Tìm kiếm sản phẩm...").FillAsync("");
        }

        /// <summary>Selects a dining table through the shared service-location combobox (creates the reservation).</summary>
        public static async Task SelectSharedTableAsync(IPage page, string tableName)
        {
            await page.Locator("#sales-service-location").ClickAsync();
            var option = page.Locator("#sales-service-location-list [data-slot='combobox-item']").Filter(new() { HasText = tableName });
            await Assertions.Expect(option, $"shared table option {tableName}").ToBeVisibleAsync(new() { Timeout = 20_000 });
            await option.ClickAsync();
        }

        /// <summary>Opens the shared table combobox without choosing (read-only visibility check).</summary>
        public static async Task OpenSharedTableChoicesAsync(IPage page)
        {
            // A page that is blocked (a modal still open, a surface painting over the header) leaves the trigger in
            // the DOM but never actionable, and Playwright's message alone cannot tell which. Capture what the
            // cashier would actually see before failing.
            try
            {
                await page.Locator("#sales-service-location").ClickAsync(new() { Timeout = 15_000 });
            }
            catch (TimeoutException)
            {
                var body = await page.EvaluateAsync<string>("() => (document.body?.innerText || '').replace(/\\s+/g, ' ').slice(0, 900)");
                var overlays = await page.EvaluateAsync<string>(
                    "() => [...document.querySelectorAll('dialog[open], [role=dialog], [data-state=open]')]" +
                    ".map(d => (d.id || d.className || 'overlay') + ':' + (d.innerText || '').replace(/\\s+/g, ' ').slice(0, 160)).join(' || ')");
                var trigger = await page.EvaluateAsync<string>(
                    "() => { const t = document.querySelector('#sales-service-location'); if (!t) return 'absent';" +
                    " const r = t.getBoundingClientRect(); const s = getComputedStyle(t);" +
                    " return `rect=${Math.round(r.x)},${Math.round(r.y)},${Math.round(r.width)}x${Math.round(r.height)} display=${s.display} visibility=${s.visibility} opacity=${s.opacity} disabled=${t.disabled}`; }");
                throw new TimeoutException(
                    $"shared service-location trigger never became actionable. {trigger} overlays=[{overlays}] body=[{body}]");
            }
            await page.Locator("#sales-service-location-list [data-slot='combobox-item']").First
                .WaitForAsync(new() { Timeout = 20_000 });
        }

        /// <summary>
        /// Saves the current cart as an open bill through the shared open-bills page — the same boundary the
        /// Server UI uses (<c>ISalesBillWorkspace.SaveCurrentAsync</c> over the remote store on a Client).
        /// </summary>
        public static async Task SaveCurrentBillAsync(WebViewApp app)
        {
            await app.Page.EvaluateAsync("() => Blazor.navigateTo('/bills')");
            var save = app.Page.GetByRole(AriaRole.Button, new() { Name = "Lưu bill hiện tại / làm mới", Exact = true });
            await Assertions.Expect(save).ToBeVisibleAsync(new() { Timeout = 30_000 });
            await save.ClickAsync();
            await Assertions.Expect(app.Page.GetByTestId("open-bill").First).ToBeVisibleAsync(new() { Timeout = 30_000 });
        }

        /// <summary>
        /// Pays the current cart in cash through the shared checkout: "Hoàn tất" → gateway prepare (locks the
        /// saved bill server-side) → cash tendered → confirm. Returns the committed order code. With
        /// <c>returnAfter=false</c> the post-payment navigation is skipped (the paid receipt surface is an
        /// accepted end state; the restarted-renderer navigation after payment is a separate UAT gap).
        /// </summary>
        public static async Task<string> PayCashThroughCheckoutAsync(WebViewApp app, decimal? tendered = null, bool returnAfter = true)
        {
            await app.Page.GetByRole(AriaRole.Button, new() { Name = "Hoàn tất", Exact = true }).ClickAsync();
            await Assertions.Expect(app.Page.Locator("[data-checkout-stage='ready']")).ToBeVisibleAsync(new() { Timeout = 45_000 });
            // The header shows the code the SERVER issued: the Server's own local save issues ORD-..., while a LAN
            // Client save adopts the Server's authoritative draft code LAN-.... Both are server-issued; this only
            // waits for a code to be present, and the exact code is read back below and verified against the store.
            await Assertions.Expect(app.Page.Locator("header p"))
                .ToContainTextAsync(new System.Text.RegularExpressions.Regex("(?:ORD|LAN)-[0-9A-Z]"), new() { Timeout = 20_000 });
            var cash = app.Page.GetByRole(AriaRole.Button, new() { Name = "Tiền mặt", Exact = true });
            if (await cash.CountAsync() > 0) await cash.ClickAsync();
            if (tendered is { } amount)
            {
                foreach (var digit in amount.ToString("0", System.Globalization.CultureInfo.InvariantCulture))
                    await app.Page.GetByRole(AriaRole.Button, new() { Name = digit.ToString(), Exact = true }).ClickAsync();
            }
            else
            {
                // Suggestion buttons are the rounded-full pills; the first one is the exact remaining total.
                await app.Page.Locator("[data-checkout-stage='ready'] button.rounded-full").First.ClickAsync();
            }
            await app.Page.GetByRole(AriaRole.Button, new() { Name = "Xác nhận thanh toán", Exact = true }).ClickAsync();
            // Without a physical printer the page may legitimately stay on the paid receipt surface.
            await Assertions.Expect(app.Page.GetByRole(AriaRole.Alert).First).ToContainTextAsync("Đã thanh toán đơn", new() { Timeout = 30_000 });
            var code = (await app.Page.Locator("header p").InnerTextAsync()).Trim();
            if (returnAfter)
            {
                var back = app.Page.GetByRole(AriaRole.Button, new() { Name = "Quay lại bán hàng", Exact = true });
                if (await back.CountAsync() > 0) await back.EvaluateAsync("button => button.click()");
                await Assertions.Expect(app.Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync(new() { Timeout = 30_000 });
            }
            return code;
        }

        /// <summary>Saves the current cart (if any) and pays it in cash through the shared pages.</summary>
        public static async Task<string> SellAndPayCashAsync(WebViewApp app, string productName, decimal? tendered = null, bool returnAfter = true)
        {
            await AddItemToCartAsync(app.Page, productName);
            return await PayCashThroughCheckoutAsync(app, tendered, returnAfter);
        }

        /// <summary>
        /// Remounts an app's shared sales page by leaving it first (navigating to the same URL does not
        /// recreate the component, so freshly committed Server state would be missed).
        /// </summary>
        public static async Task ReopenSalesPageAsync(WebViewApp app)
        {
            await app.Page.EvaluateAsync("() => Blazor.navigateTo('/bills')");
            await app.Page.GetByRole(AriaRole.Heading, new() { Name = "Bill đang mở", Exact = true }).First
                .WaitForAsync(new() { Timeout = 30_000 });
            await app.Page.EvaluateAsync("() => Blazor.navigateTo('/')");
            await app.Page.GetByPlaceholder("Tìm kiếm sản phẩm...").WaitForAsync(new() { Timeout = 30_000 });
        }

        /// <summary>
        /// Restarts a Client WITHOUT the test intent resets, so durable unknown-outcome intents survive the
        /// restart (reset args only ever apply to a client's initial start, never a recovery round).
        /// </summary>
        public async Task RestartClientForRecoveryAsync(WebViewApp client, string username, params string?[] extraArguments)
        {
            await client.RestartAsync(childArguments:
                [$"--lan-server={Origin}", $"--lan-cert-sha256={Pin}", .. extraArguments.Where(arg => arg is not null).Cast<string>()]);
            await PairFixture.LoginClientUiAsync(client, username);
        }

        public static async Task SubmitLoginAsync(WebViewApp client, string username, string password)
        {
            await client.Page.GetByLabel("Tên đăng nhập").FillAsync(username);
            await client.Page.Locator("#password").FillAsync(password);
            await client.Page.GetByRole(AriaRole.Button, new() { Name = "Đăng nhập" }).ClickAsync();
        }

        /// <summary>
        /// Logs in through the shared login page and waits for the same first screen the Server shows:
        /// the shared sales page (open shift) or the shared open-shift page.
        /// </summary>
        public static async Task LoginClientUiAsync(WebViewApp client, string username)
        {
            var landed = client.Page.Locator("[placeholder='Tìm kiếm sản phẩm...'], #opening-cash").First;
            if (await landed.CountAsync() == 0 && await client.Page.GetByLabel("Tên đăng nhập").CountAsync() > 0)
                await SubmitLoginAsync(client, username, Pw);
            try { await landed.WaitForAsync(new() { Timeout = 30_000 }); }
            catch
            {
                TestContext.Progress.WriteLine("LAN client login wait body:\n" + await client.Page.EvaluateAsync<string>("() => document.body?.innerText || ''"));
                throw;
            }
        }

        public async Task RestartServerAsync()
        {
            await Server.RestartAsync(childArguments: [.. _serverArguments, "--e2e-bootstrap", "--e2e-mode=authenticated"]);
            await Server.Page.GetByPlaceholder("Tìm kiếm sản phẩm...").WaitForAsync(new() { Timeout = 30_000 });
            Assert.That(await CertificatePinAsync(Port), Is.EqualTo(Pin), "Restart must preserve the enrolled server identity.");
            Assert.That(await Api.LoginAsync("admin-e2e", Pw), Is.True);
            await LoginRawAsync(Raw, "admin-e2e");
        }

        public async Task<LanDraftBillResult> CreateBillAsync(LanPinnedClient api, int? table, params (string Product, int Quantity)[] lines)
        {
            var draftLines = lines.Select(line => new LanDraftBillLine(line.Product, line.Quantity, [], "")).ToArray();
            var command = new LanSaveDraftBillCommand(Guid.NewGuid(), draftLines);
            if (table is { } number)
            {
                var snapshot = (await api.TablesAsync())!.Tables.Single(item => item.Id == TableId(number));
                var reservation = await api.ReserveTableAsync(new(Guid.NewGuid(), snapshot.Id, snapshot.Revision!));
                Assert.That(reservation?.Outcome, Is.EqualTo(LanTableReservationOutcome.Applied));
                command = command with { TableId = snapshot.Id, ExpectedTableRevision = reservation!.TableRevision, ReservationId = reservation.ReservationId };
            }
            var saved = await api.SaveDraftBillAsync(command);
            Assert.That(saved?.Outcome, Is.EqualTo(LanDraftBillOutcome.Applied));
            return saved!;
        }

        public async Task<LanBillDetail> DetailAsync(LanPinnedClient api, string billId)
        {
            var detail = await api.BillDetailAsync(billId);
            Assert.That(detail, Is.Not.Null, $"Bill {billId} must be readable.");
            return detail!;
        }

        public async Task<LanTableSummary> TableAsync(LanPinnedClient api, int number) =>
            (await api.TablesAsync())!.Tables.Single(item => item.Id == TableId(number));

        public async Task<OpenBill> WaitForActiveBillsAsync(int count)
        {
            var store = new SqliteOpenBillStore(Database);
            for (var attempt = 0; attempt < 300; attempt++)
            {
                var active = await store.ActiveAsync();
                if (active.Count == count) return active.OrderByDescending(item => item.Revision).First();
                await Task.Delay(100);
            }
            Assert.Fail($"Expected {count} active bill(s) on the Server.");
            return null!;
        }

        /// <summary>Waits for the active bill the Server persisted under this exact code. Prefer this over a bill
        /// COUNT when the assertion is about one specific bill: a count is satisfied by any new bill, so another
        /// bill created in the same fixture makes it pass with the wrong row.</summary>
        public async Task<OpenBill?> WaitForActiveBillAsync(string orderCode)
        {
            var store = new SqliteOpenBillStore(Database);
            for (var attempt = 0; attempt < 300; attempt++)
            {
                var match = (await store.ActiveAsync())
                    .FirstOrDefault(item => string.Equals(item.OrderCode, orderCode, StringComparison.Ordinal));
                if (match is not null) return match;
                await Task.Delay(100);
            }
            return null;
        }

        public T Value<T>(string sql, params object[] args) => Scalar<T>(Database, sql, args);

        /// <summary>Counts rows in a LAZY table without creating it: the production stores create each ledger on first
        /// use, so a fresh Server legitimately has no such table yet and a direct query throws "no such table". An
        /// absent ledger safely counts as zero, never as a failure to read the database.</summary>
        public int Count(string table, string? where = null, params object[] args)
        {
            using var db = new SQLiteConnection(Database, SQLiteOpenFlags.ReadOnly | SQLiteOpenFlags.SharedCache);
            if (db.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=?", table) == 0) return 0;
            return db.ExecuteScalar<int>("SELECT COUNT(*) FROM " + table + (where is null ? "" : " WHERE " + where), args);
        }

        public int BillAuditCount(string billId) => Value<int>("SELECT COUNT(*) FROM open_bill_audit WHERE BillId=?", billId);

        public int WorkspaceEventCount(string entityId) => Value<int>("SELECT COUNT(*) FROM lan_workspace_events WHERE EntityId=?", entityId);

        public string Counts() => string.Join(",", new[] { "open_bills", "open_bill_audit", "lan_workspace_events", "orders", "payment_sessions", "cash_movements" }
            .Select(table => table + ":" + SafeCount(table)));

        private int SafeCount(string table)
        {
            using var db = new SQLiteConnection(Database, SQLiteOpenFlags.ReadOnly);
            return db.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=?", table) == 0
                ? 0 : db.ExecuteScalar<int>($"SELECT COUNT(*) FROM {table}");
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                // NUnit may not publish an assertion's failed outcome until the async method's finally completes.
                // Capture every isolated synthetic fixture, not just Result.Status, so a failure during await using
                // cannot lose its native Client exception log (including overlapping route/shift checks).
                await CaptureAsync(Server, "lan-pair-final-server");
                for (var index = 0; index < _clients.Count; index++)
                    await CaptureAsync(_clients[index], $"lan-pair-final-client{index + 1}");
            }
            finally
            {
                foreach (var disposable in _disposables) disposable.Dispose();
                foreach (var client in _clients)
                    try { await client.DisposeAsync(); }
                    catch (Exception error) { TestContext.Progress.WriteLine($"Client cleanup: {error.GetType().Name}"); }
                try
                {
                    await Server.StopForRecoveryAsync();
                    await new SQLiteAsyncConnection(Database).CloseAsync();
                    await new SQLiteAsyncConnection(Database, SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache).CloseAsync();
                }
                finally { await Server.DisposeAsync(); }
            }
        }
    }

    private static async Task CaptureAsync(WebViewApp app, string stage)
    {
        try { await app.CaptureAsync(stage); }
        catch (Exception error) { TestContext.Progress.WriteLine($"{stage} capture unavailable: {error.GetType().Name}"); }
    }
}
