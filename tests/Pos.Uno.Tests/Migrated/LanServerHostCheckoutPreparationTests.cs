using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Pos.Uno.Presentation;
using Pos.Uno.Services;
using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.Uno.Tests.Migrated;

public sealed class LanServerHostCheckoutPreparationTests
{
    private const string Route = "api/v1/payments/session/prepare";
    private const string Receipt = Route + "/receipt";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Theory]
    [InlineData("anonymous")]
    [InlineData("revoked")]
    [InlineData("inactive")]
    [InlineData("permission")]
    public async Task Fresh_bearer_permission_guards_cover_prepare_and_receipt(string denial)
    {
        using var f = await Fixture.CreateAsync();
        string? token = f.Token;
        if (denial == "anonymous") token = null;
        if (denial == "revoked") f.Registry.Revoke(token);
        if (denial == "inactive") await f.Users.SaveAsync((await ((IUserStore)f.Users).FindByIdAsync("admin"))! with { IsActive = false });
        if (denial == "permission") token = await f.LoginAsync("limited");
        foreach (var route in new[] { Route, Receipt })
            await f.AssertStatusAsync(route, f.Command, HttpStatusCode.Unauthorized, token);
        await f.AssertOpenAsync();
    }

    [Fact]
    public async Task Fresh_shift_fails_closed_even_for_takeaway()
    {
        using var f = await Fixture.CreateAsync();
        await f.Shifts.MarkClosedAsync("shift", DateTimeOffset.UtcNow, "admin");
        foreach (var route in new[] { Route, Receipt })
            await f.AssertStatusAsync(route, f.Command, HttpStatusCode.Forbidden, f.Token);
        await f.AssertOpenAsync();
    }

    // Licence enforcement removed (owner decision 2026-10-26): expired or tier-limited licences never deny
    // checkout preparation; the command applies once and its receipt replays it.
    [Theory]
    [InlineData("expired")]
    [InlineData("sales")]
    [InlineData("tables")]
    public async Task Licence_state_never_denies_prepare_or_receipt(string licence)
    {
        using var f = await Fixture.CreateAsync();
        if (licence == "expired") f.License.Status = f.License.Status with { State = LicenseState.Expired };
        if (licence is "sales" or "tables") f.License.Status = f.License.Status with
        {
            LicensedModules = licence == "sales" ? [LicenseModules.Tables] : [LicenseModules.Sales],
            LastPaidOrderReference = "test-subscription", Perpetual = false
        };
        var prepared = await f.ResultAsync(Route, f.Command);
        Assert.Equal(LanCheckoutPreparationOutcome.Applied, prepared.Outcome);
        Assert.Equal(LanCheckoutPreparationOutcome.Replayed, (await f.ResultAsync(Receipt, f.Command)).Outcome);
        Assert.Equal(OpenBillState.PaymentInProgress, (await f.Store.FindAsync(f.Command.BillId))!.State);
        using var db = new SQLiteConnection(f.Database);
        Assert.Equal(1, db.ExecuteScalar<int>("SELECT COUNT(*) FROM payment_sessions"));
    }

    [Theory]
    [InlineData("missing", HttpStatusCode.NotImplemented)]
    [InlineData("store", HttpStatusCode.ServiceUnavailable)]
    public async Task Optional_missing_and_outage_are_unresolved_and_retryable(string fault, HttpStatusCode expected)
    {
        using var f = await Fixture.CreateAsync(fault);
        foreach (var route in new[] { Route, Receipt })
        {
            using var response = await f.PostAsync(route, JsonContent.Create(f.Command), f.Token);
            Assert.Equal(expected, response.StatusCode);
            Assert.Equal("", await response.Content.ReadAsStringAsync());
        }
        await f.AssertOpenAsync();
        f.License.Throw = false;
        await f.RestartAsync();
        Assert.Equal(LanCheckoutPreparationOutcome.Applied, (await f.ResultAsync(Route, f.Command)).Outcome);
    }

    [Fact]
    public async Task A_licence_read_outage_no_longer_affects_checkout_preparation()
    {
        // Licence enforcement was removed: an unreadable licence/distribution state never fails or delays a request.
        using var f = await Fixture.CreateAsync("license");
        Assert.Equal(LanCheckoutPreparationOutcome.Applied, (await f.ResultAsync(Route, f.Command)).Outcome);
        Assert.Equal(LanCheckoutPreparationOutcome.Replayed, (await f.ResultAsync(Route, f.Command)).Outcome);
    }

    [Fact]
    public async Task Committed_but_unavailable_reply_recovers_by_exact_receipt_without_another_prepare()
    {
        using var f = await Fixture.CreateAsync("lost-reply");
        await f.AssertStatusAsync(Route, f.Command, HttpStatusCode.ServiceUnavailable, f.Token);
        Assert.Equal(OpenBillState.PaymentInProgress, (await f.Store.FindAsync(f.Command.BillId))!.State);
        await f.RestartAsync();
        var receipt = await f.ResultAsync(Receipt, f.Command);
        Assert.Equal(LanCheckoutPreparationOutcome.Replayed, receipt.Outcome);
        Assert.Equal(receipt, await f.ResultAsync(Route, f.Command));
        using var db = new SQLiteConnection(f.Database);
        Assert.Equal(1, db.ExecuteScalar<int>("SELECT COUNT(*) FROM lan_checkout_preparation_commands"));
        Assert.Equal(1, db.ExecuteScalar<int>("SELECT COUNT(*) FROM payment_sessions"));
        Assert.Equal(2, db.ExecuteScalar<int>("SELECT COUNT(*) FROM open_bill_audit"));
    }

    [Fact]
    public async Task Exact_restart_receipt_is_read_only_immutable_and_changed_intent_conflicts()
    {
        using var f = await Fixture.CreateAsync();
        await f.AssertStatusAsync(Receipt, f.Command, HttpStatusCode.NotFound, f.Token);
        await f.AssertOpenAsync();
        var prepared = await f.ResultAsync(Route, f.Command);
        Assert.Equal(LanCheckoutPreparationOutcome.Applied, prepared.Outcome);
        // The 200 response advertises the operations the Server can actually perform right now: cash follows the
        // settings and completion is always possible, while QR/terminal stay absent because this fixture mounts no
        // provider adapter. (The immutable receipt keeps the configuration-only projection with every Can* false.)
        var capabilities = prepared.Capabilities!;
        Assert.True(capabilities.CanAdvanceCash);
        Assert.Equal(capabilities.CardEnabled, capabilities.CanAdvanceCard);
        Assert.False(capabilities.CanCreateQr);
        Assert.True(capabilities.CanComplete);
        var replay = prepared with { Outcome = LanCheckoutPreparationOutcome.Replayed };
        Assert.Equal(replay, await f.ResultAsync(Route, f.Command));
        using var db = new SQLiteConnection(f.Database);
        var audit = db.ExecuteScalar<int>("SELECT COUNT(*) FROM open_bill_audit");
        var events = db.ExecuteScalar<int>("SELECT COUNT(*) FROM lan_workspace_events");
        Assert.Equal(1, db.ExecuteScalar<int>("SELECT COUNT(*) FROM payment_sessions"));
        Assert.Equal(1, db.ExecuteScalar<int>("SELECT COUNT(*) FROM lan_checkout_preparation_commands"));
        await f.Store.ReleasePaymentAsync(new LanReleasePaymentCommand(Guid.NewGuid(), f.Command.BillId, prepared.BillRevision!.Value, null, null), "admin", "shift");
        db.Execute("INSERT OR REPLACE INTO settings(Key,TextValue) VALUES('payment-settings',?)", "broken-secret-settings");
        audit = db.ExecuteScalar<int>("SELECT COUNT(*) FROM open_bill_audit");
        events = db.ExecuteScalar<int>("SELECT COUNT(*) FROM lan_workspace_events");
        await f.RestartAsync();
        Assert.Equal(replay, await f.ResultAsync(Receipt, f.Command));
        var changed = f.Command with { ExpectedBillRevision = f.Command.ExpectedBillRevision + 1 };
        var conflict = await f.ResultAsync(Route, changed, HttpStatusCode.Conflict);
        Assert.Equal(LanCheckoutPreparationOutcome.ChangedIntent, conflict.Outcome);
        await f.AssertStatusAsync(Receipt, changed, HttpStatusCode.NotFound, f.Token);
        var other = await f.LoginAsync("other");
        await f.AssertStatusAsync(Receipt, f.Command, HttpStatusCode.NotFound, other);
        await f.Shifts.MarkClosedAsync("shift", DateTimeOffset.UtcNow, "admin");
        await f.Shifts.SaveAsync(NewShift("replacement", "admin"));
        await f.AssertStatusAsync(Receipt, f.Command, HttpStatusCode.NotFound, f.Token);
        Assert.Equal(audit, db.ExecuteScalar<int>("SELECT COUNT(*) FROM open_bill_audit"));
        Assert.Equal(events, db.ExecuteScalar<int>("SELECT COUNT(*) FROM lan_workspace_events"));
    }

    [Fact]
    public async Task Invalid_boundaries_and_bounded_JSON_never_prepare_or_lookup_an_invalid_command()
    {
        using var f = await Fixture.CreateAsync();
        foreach (var route in new[] { Route, Receipt })
        {
            foreach (var invalid in new[]
            {
                f.Command with { CommandId = Guid.Empty }, f.Command with { BillId = "" },
                f.Command with { BillId = " bill" }, f.Command with { BillId = "bill\u0001" },
                f.Command with { BillId = new string('b', 129) }, f.Command with { ExpectedBillRevision = 0 },
                f.Command with { ExpectedBillRevision = -1 }, f.Command with { ExpectedBillRevision = int.MaxValue },
                f.Command with { ExpectedTableId = "table" }, f.Command with { ExpectedTableRevision = "revision" },
                f.Command with { ExpectedTableId = "table", ExpectedTableRevision = " " },
                f.Command with { ExpectedTableId = "table", ExpectedTableRevision = new string('r', 129) }
            }) await f.AssertStatusAsync(route, invalid, HttpStatusCode.BadRequest, f.Token);
            foreach (var body in new[] { "", "null", "{", "[]", "{}", "{\"commandId\":\"not-a-guid\"}", JsonSerializer.Serialize(f.Command).PadRight(4097) })
            {
                using var response = await f.PostAsync(route, new StringContent(body, Encoding.UTF8, "application/json"), f.Token);
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            }
        }
        await f.AssertOpenAsync();
        // Exactly 4096 bytes and maximum valid identifier lengths are accepted by the boundary.
        var maximum = f.Command with { BillId = new string('b', 128), ExpectedTableId = new string('t', 128), ExpectedTableRevision = new string('r', 128), ExpectedBillRevision = int.MaxValue - 1 };
        await f.AssertStatusAsync(Route, maximum, HttpStatusCode.NotFound, f.Token);
        using var exact = await f.PostAsync(Route, new StringContent(JsonSerializer.Serialize(f.Command).PadRight(4096), Encoding.UTF8, "application/json"), f.Token);
        Assert.Equal(HttpStatusCode.OK, exact.StatusCode);
    }

    [Fact]
    public async Task Concurrent_exact_requests_commit_once_and_payload_cannot_spoof_identity_or_prices()
    {
        using var f = await Fixture.CreateAsync();
        var results = await Task.WhenAll(f.ResultAsync(Route, f.Command), f.ResultAsync(Route, f.Command));
        Assert.Single(results, r => r.Outcome == LanCheckoutPreparationOutcome.Applied);
        Assert.Single(results, r => r.Outcome == LanCheckoutPreparationOutcome.Replayed);
        using var response = await f.PostAsync(Receipt, JsonContent.Create(new
        {
            f.Command.CommandId, f.Command.BillId, f.Command.ExpectedBillRevision,
            actorId = "other", actorName = "Spoof", shiftId = "other-shift", total = 1,
            paymentSettings = new { apiKey = "spoof-secret" }, session = new { total = 1 }
        }), f.Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        var receipt = JsonSerializer.Deserialize<LanCheckoutPreparationResult>(body, Json)!;
        Assert.Equal(results[0].Session, receipt.Session);
        foreach (var secret in new[] { "apiKey", "paymentSettings", "spoof-secret", "Spoof", "other-shift", "cashierId", "workSessionId", "attempts", "lines" })
            Assert.DoesNotContain(secret, body, StringComparison.OrdinalIgnoreCase);
        using var db = new SQLiteConnection(f.Database);
        Assert.Equal(1, db.ExecuteScalar<int>("SELECT COUNT(*) FROM lan_checkout_preparation_commands"));
        Assert.Equal(1, db.ExecuteScalar<int>("SELECT COUNT(*) FROM payment_sessions"));
        Assert.Equal(0, db.ExecuteScalar<int>("SELECT COUNT(*) FROM orders"));
    }

    private static WorkSession NewShift(string id, string actor) => new(id, actor, actor, UserRole.Administrator,
        DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, DateTimeOffset.UtcNow);

    private sealed class Fixture : IDisposable
    {
        public required string Root { get; init; }
        public required string Database { get; init; }
        public required SqliteUserStore Users { get; init; }
        public required SqliteWorkSessionStore Shifts { get; init; }
        public required SqliteOpenBillStore Store { get; init; }
        public required LanSessionRegistry Registry { get; init; }
        public required MutableLicense License { get; init; }
        public required LanPrepareCheckoutCommand Command { get; init; }
        public LanServerHost Host { get; private set; } = null!;
        public HttpClient Client { get; private set; } = null!;
        public string Token { get; private set; } = null!;

        public static async Task<Fixture> CreateAsync(string? fault = null)
        {
            var root = Path.Combine(Path.GetTempPath(), "pos-prepare-host-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            var database = Path.Combine(root, "pos.db3");
            var users = new SqliteUserStore(database);
            var shifts = new SqliteWorkSessionStore(database);
            var hasher = new Pbkdf2PasswordHasher();
            var now = DateTimeOffset.UtcNow;
            var claims = PermissionClaimCatalog.EveryPermission;
            Assert.True(await users.TryCreateFirstAsync(new UserAccount("admin", "admin", "ADMIN", "Admin",
                UserRole.Administrator, hasher.Hash("password"), claims, true, now, now)));
            var role = new RoleRecord("limited", "Limited", "LIMITED", "test", true,
                new HashSet<PosPermission> { PosPermission.SalesAccess }, now, now);
            Assert.True((await ((IRoleStore)users).SaveManagedAsync(role, "admin", claims, confirmAccessReduction: true)).Success);
            Assert.True((await users.SaveManagedAsync(new UserAccount("limited", "limited", "LIMITED", "Limited", role.Id, role.Name,
                true, hasher.Hash("password"), role.Claims, true, now, now), "admin", claims)).Success);
            Assert.True((await users.SaveManagedAsync(new UserAccount("other", "other", "OTHER", "Other", UserRole.Administrator,
                hasher.Hash("password"), claims, true, now, now), "admin", claims)).Success);
            foreach (var id in new[] { "admin", "limited", "other" })
                await shifts.SaveAsync(NewShift(id == "admin" ? "shift" : id + "-shift", id));
            await new SqliteProductStore(database).SaveAsync(new("tea", "Tea", 20000m, "Drinks"));
            var store = new SqliteOpenBillStore(database);
            var draft = await store.SaveDraftBillAsync(new(Guid.NewGuid(), [new("tea", 1, [], "")]), "admin", "shift");
            Assert.Equal(LanDraftBillOutcome.Applied, draft.Outcome);
            var f = new Fixture
            {
                Root = root, Database = database, Users = users, Shifts = shifts, Store = store,
                Registry = new(users, shifts, hasher),
                License = new(new(LicenseState.Active, now, now.AddDays(30), 30, "active", LicensedModules: [LicenseModules.Sales, LicenseModules.Tables])),
                Command = new(Guid.NewGuid(), draft.BillId!, draft.Revision!.Value)
            };
            await f.StartAsync(fault == "missing" ? null : fault == "store" ? new UnavailableStore() :
                fault == "lost-reply" ? new LostReplyStore(store) : store);
            f.License.Throw = fault == "license";
            return f;
        }

        private async Task StartAsync(ILanCheckoutPreparationStore? store)
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            Host = new(Registry, License, Root, ["--lan-listen=127.0.0.1", $"--lan-port={port}"], checkoutPreparation: store);
            await Host.StartAsync();
            var pin = Convert.FromHexString(Host.CertificateSha256!);
            Client = new(new HttpClientHandler
            {
                UseProxy = false, AllowAutoRedirect = false,
                ServerCertificateCustomValidationCallback = (_, cert, _, _) => cert is not null &&
                    CryptographicOperations.FixedTimeEquals(SHA256.HashData(cert.RawData), pin)
            }) { BaseAddress = Host.Origin, Timeout = TimeSpan.FromSeconds(15) };
            Token = await LoginAsync("admin");
        }

        public async Task RestartAsync()
        {
            var pin = Host.CertificateSha256;
            Client.Dispose();
            Host.Dispose();
            await StartAsync(new SqliteOpenBillStore(Database));
            Assert.Equal(pin, Host.CertificateSha256);
        }

        public async Task<string> LoginAsync(string actor)
        {
            using var response = await Client.PostAsJsonAsync("api/v1/login", new { username = actor, password = "password" });
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<LoginResponse>())!.Token;
        }

        public async Task<HttpResponseMessage> PostAsync(string route, HttpContent content, string? token)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, route) { Content = content };
            if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await Client.SendAsync(request);
        }

        public async Task AssertStatusAsync(string route, LanPrepareCheckoutCommand command, HttpStatusCode status, string? token)
        {
            using var response = await PostAsync(route, JsonContent.Create(command), token);
            Assert.Equal(status, response.StatusCode);
        }

        public async Task<LanCheckoutPreparationResult> ResultAsync(string route, LanPrepareCheckoutCommand command, HttpStatusCode status = HttpStatusCode.OK)
        {
            using var response = await PostAsync(route, JsonContent.Create(command), Token);
            Assert.Equal(status, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<LanCheckoutPreparationResult>(Json))!;
        }

        public async Task AssertOpenAsync()
        {
            Assert.Equal(OpenBillState.Open, (await Store.FindAsync(Command.BillId))!.State);
            Assert.Null(await Store.FindCheckoutPreparationReceiptAsync(Command, "admin", "shift"));
        }

        public void Dispose()
        {
            Client?.Dispose();
            Host?.Dispose();
            try { Directory.Delete(Root, true); } catch (IOException) { }
        }
    }

    private sealed record LoginResponse(string Token);
    private sealed class MutableLicense(LicenseStatus status) : ILicenseStatusSource
    {
        public LicenseStatus Status { get; set; } = status;
        public bool Throw { get; set; }
        public event Action? LicenseChanged { add { } remove { } }
        public Task<LicenseStatus> GetLicenseStatusAsync(CancellationToken cancellationToken = default) =>
            Throw ? throw new IOException("private licence outage") : Task.FromResult(Status);
    }
    private sealed class LostReplyStore(ILanCheckoutPreparationStore store) : ILanCheckoutPreparationStore
    {
        public async Task<LanCheckoutPreparationResult> PrepareCheckoutAsync(LanPrepareCheckoutCommand command, string actorId, string actorName, string shiftId)
        {
            await store.PrepareCheckoutAsync(command, actorId, actorName, shiftId);
            throw new IOException("private lost committed reply");
        }
        public Task<LanCheckoutPreparationResult?> FindCheckoutPreparationReceiptAsync(LanPrepareCheckoutCommand command, string actorId, string shiftId) =>
            store.FindCheckoutPreparationReceiptAsync(command, actorId, shiftId);
    }
    private sealed class UnavailableStore : ILanCheckoutPreparationStore
    {
        public Task<LanCheckoutPreparationResult> PrepareCheckoutAsync(LanPrepareCheckoutCommand command, string actorId, string actorName, string shiftId) => throw new IOException("private store outage");
        public Task<LanCheckoutPreparationResult?> FindCheckoutPreparationReceiptAsync(LanPrepareCheckoutCommand command, string actorId, string shiftId) => throw new IOException("private store outage");
    }
}