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
                await SeedAsync(database);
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
            for (var n = 1; n <= 5; n++) await tables.SaveTableAsync(new(TableId(n), "lan-area", TableName(n)));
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

        public async Task<WebViewApp> StartClientAsync(string username = "admin-e2e", string? pin = null, bool login = true)
        {
            var client = await WebViewApp.StartAsync(childArguments:
            [
                $"--lan-server={Origin}", $"--lan-cert-sha256={pin ?? Pin}",
                "--e2e-reset-lan-cash-intent", "--e2e-reset-lan-checkout-intent", "--e2e-reset-lan-bill-edit-intent"
            ], executablePath: ClientExe);
            _clients.Add(client);
            if (login) await LoginClientUiAsync(client, username);
            Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False, "A LAN Client must never create a local authority database.");
            return client;
        }

        public static async Task SubmitLoginAsync(WebViewApp client, string username, string password)
        {
            await client.Page.GetByLabel("Tên đăng nhập").FillAsync(username);
            await client.Page.Locator("#password").FillAsync(password);
            await client.Page.GetByRole(AriaRole.Button, new() { Name = "Đăng nhập" }).ClickAsync();
        }

        public static async Task LoginClientUiAsync(WebViewApp client, string username)
        {
            if (await client.Page.Locator("[data-lan-client-sales]").CountAsync() == 0)
            {
                if (await client.Page.GetByLabel("Tên đăng nhập").CountAsync() > 0) await SubmitLoginAsync(client, username, Pw);
            }
            try { await client.Page.Locator("[data-lan-client-sales]").WaitForAsync(new() { Timeout = 30_000 }); }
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

        public T Value<T>(string sql, params object[] args) => Scalar<T>(Database, sql, args);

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
