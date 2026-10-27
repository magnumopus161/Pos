using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Pos.App;
using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.App.Tests;

public sealed class LanApiTransportProbeTests
{
    [Fact]
    public void Pinned_client_unauthorized_response_clears_only_the_token_used_by_that_request()
    {
        using var client = new LanPinnedClient(new Uri("https://127.0.0.1:443/"), new string('0', 64));
        var tokenField = typeof(LanPinnedClient).GetField("_token",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var clear = typeof(LanPinnedClient).GetMethod("ClearTokenOnUnauthorized",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var stale = new string('a', 43);
        var current = new string('b', 43);
        tokenField.SetValue(client, stale);
        var events = 0;
        client.Unauthorized += () => events++;

        tokenField.SetValue(client, current);
        using var unauthorized = new HttpResponseMessage(HttpStatusCode.Unauthorized);
        clear.Invoke(client, [unauthorized, stale]);
        Assert.Equal(current, tokenField.GetValue(client));
        Assert.Equal(0, events);

        clear.Invoke(client, [unauthorized, current]);
        Assert.Null(tokenField.GetValue(client));
        Assert.Equal(1, events);
    }

    [Fact]
    public async Task Pinned_client_propagates_caller_cancellation_for_reads_session_license_and_writes()
    {
        using var client = new LanPinnedClient(new Uri("https://127.0.0.1:443/"), new string('0', 64));
        SetPinnedToken(client, new string('a', 43));
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        var token = canceled.Token;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.CreatePlainBillAsync(new LanCreatePlainBillCommand(Guid.NewGuid(), "table", "rev", [new("tea", 1)]), token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.FindCommittedBillQuantityAsync(new LanChangeBillQuantityCommand(Guid.NewGuid(), "bill", 1, "tea", 1), token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.ReadSessionAsync(token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.SessionAsync(token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.LicenseAsync(token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.TablesAsync(token));
    }

    [Fact]
    public async Task Pinned_client_transport_failure_remains_unknown_and_does_not_clear_bearer()
    {
        using var client = new LanPinnedClient(new Uri("https://127.0.0.1:1/"), new string('0', 64));
        var token = new string('b', 43);
        SetPinnedToken(client, token);

        Assert.False(await client.HealthAsync());
        Assert.Null(await client.CreatePlainBillAsync(new LanCreatePlainBillCommand(Guid.NewGuid(), "table", "rev", [new("tea", 1)])));
        Assert.Null(await client.FindCommittedPlainBillAsync(new LanCreatePlainBillCommand(Guid.NewGuid(), "table", "rev", [new("tea", 1)])));
        Assert.Equal(LanSessionReadStatus.Unavailable, (await client.ReadSessionAsync()).Status);
        Assert.Equal(token, GetPinnedToken(client));
    }

    [Fact]
    public async Task Pinned_client_logout_is_fail_safe_token_local_and_still_propagates_cancellation()
    {
        using var client = new LanPinnedClient(new Uri("https://127.0.0.1:1/"), new string('0', 64));
        var original = new string('c', 43);
        SetPinnedToken(client, original);
        await client.LogoutAsync();
        Assert.Null(GetPinnedToken(client));

        SetPinnedToken(client, original);
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.LogoutAsync(canceled.Token));
        Assert.Equal(original, GetPinnedToken(client));

        SetPinnedToken(client, original);
        var clear = typeof(LanPinnedClient).GetMethod("ClearTokenOnUnauthorized",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        SetPinnedToken(client, new string('d', 43));
        using var unauthorized = new HttpResponseMessage(HttpStatusCode.Unauthorized);
        clear.Invoke(client, [unauthorized, original]);
        Assert.Equal(new string('d', 43), GetPinnedToken(client));
    }

    [Fact]
    public async Task Https_loopback_login_checks_current_actor_shift_permission_and_revocation()
    {
        var path = Path.Combine(Path.GetTempPath(), "pos-lan-probe-" + Guid.NewGuid().ToString("N") + ".db3");
        using var certificate = CreateCertificate();
        try
        {
            var users = new SqliteUserStore(path);
            var shifts = new SqliteWorkSessionStore(path);
            var hasher = new Pbkdf2PasswordHasher();
            var now = DateTimeOffset.UtcNow;
            Assert.True(await users.TryCreateFirstAsync(new UserAccount("admin", "admin", "ADMIN", "Admin",
                UserRole.Administrator, hasher.Hash("password"), PermissionClaimCatalog.EveryPermission, true, now, now)));
            await using var host = new LanApiTransportProbe(new LanSessionRegistry(users, shifts, hasher));
            await host.StartLoopbackAsync(certificate);
            Assert.Equal("https", host.BaseAddress!.Scheme);
            Assert.True(host.BaseAddress.Port is > 0 and < 65536, host.BaseAddress.ToString());
            using var handler = new HttpClientHandler { UseProxy = false, ServerCertificateCustomValidationCallback = (_, peer, _, _) =>
                peer is not null && peer.Thumbprint == certificate.Thumbprint };
            using var client = new HttpClient(handler) { BaseAddress = host.BaseAddress };
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("api/v1/health")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("api/v1/me")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("api/v1/login",
                new { username = "admin", password = "wrong" })).StatusCode);
            var response = await client.PostAsJsonAsync("api/v1/login", new { username = "admin", password = "password" });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var token = (await response.Content.ReadFromJsonAsync<LanLoginResponse>())!.Token;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("api/v1/me")).StatusCode); // no shift
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("api/v1/tables")).StatusCode); // no store/licence
            await shifts.SaveAsync(new WorkSession("shift", "admin", "admin", UserRole.Administrator,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, now));
            var actor = await client.GetFromJsonAsync<LanActor>("api/v1/me");
            Assert.Equal("admin", actor?.UserId);
            Assert.Equal("shift", actor?.WorkSessionId);
            var admin = (await ((IUserStore)users).FindByIdAsync("admin"))!;
            await users.SaveAsync(admin with { IsActive = false });
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("api/v1/me")).StatusCode);
            await users.SaveAsync(admin);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("api/v1/me")).StatusCode); // revoked
            var fresh = (await (await client.PostAsJsonAsync("api/v1/login",
                new { username = "admin", password = "password" })).Content.ReadFromJsonAsync<LanLoginResponse>())!.Token;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fresh);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("api/v1/me")).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("api/v1/logout", null)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("api/v1/me")).StatusCode);
            var pin = Convert.ToHexString(SHA256.HashData(certificate.RawData));
            Assert.Throws<ArgumentException>(() => new LanPinnedClient(new Uri("http://127.0.0.1/"), pin));
            Assert.Throws<ArgumentException>(() => new LanPinnedClient(new Uri("https://example.com/"), pin));
            Assert.Throws<ArgumentException>(() => new LanPinnedClient(new Uri("https://8.8.8.8/"), pin));
            Assert.Throws<ArgumentException>(() => new LanPinnedClient(new Uri("https://192.168.1.4/path"), pin));
            Assert.Throws<ArgumentException>(() => new LanPinnedClient(host.BaseAddress, "wrong"));
            foreach (var origin in new[] { "https://10.0.2.2:443/", "https://172.16.1.1/", "https://192.168.1.4/", "https://[fd00::1]/" })
                using (var privateClient = new LanPinnedClient(new Uri(origin), pin)) { /* explicit pin, no request */ }
            using (var wrongPin = new LanPinnedClient(host.BaseAddress, new string('0', 64)))
            {
                Assert.False(await wrongPin.HealthAsync());
                Assert.False(await wrongPin.LoginAsync("admin", "password"));
            }
            using (var probeClient = new LanPinnedClient(host.BaseAddress, pin))
            {
                Assert.True(await probeClient.HealthAsync());
                Assert.Null(await probeClient.MeAsync());
                Assert.True(await probeClient.LoginAsync("admin", "password"));
                var session = Assert.IsType<LanSessionSnapshot>(await probeClient.SessionAsync());
                Assert.Equal("admin", session.UserId);
                Assert.True(session.HasOpenShift);
                Assert.Contains(PosPermission.SalesAccess, session.Permissions);
                Assert.Equal("admin", (await probeClient.MeAsync())?.UserId);
                await probeClient.LogoutAsync();
                Assert.Null(await probeClient.MeAsync());
            }
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await client.PostAsJsonAsync("api/v1/login",
                new { username = "admin", password = new string('x', 5000) })).StatusCode);
            for (var attempt = 0; attempt < 6; attempt++)
                await client.PostAsJsonAsync("api/v1/login", new { username = "admin", password = "wrong" });
            Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync("api/v1/login",
                new { username = "admin", password = "wrong" })).StatusCode);
        }
        finally { try { File.Delete(path); } catch (IOException) { } }
    }

    [Fact]
    public async Task Pinned_plain_bill_create_requires_current_shift_ignores_licence_and_replays_original_intent_only()
    {
        var path = Path.Combine(Path.GetTempPath(), "pos-lan-plain-" + Guid.NewGuid().ToString("N") + ".db3");
        using var certificate = CreateCertificate();
        try
        {
            var users = new SqliteUserStore(path);
            var shifts = new SqliteWorkSessionStore(path);
            var hasher = new Pbkdf2PasswordHasher();
            var now = DateTimeOffset.UtcNow;
            Assert.True(await users.TryCreateFirstAsync(new UserAccount("admin", "admin", "ADMIN", "Admin",
                UserRole.Administrator, hasher.Hash("password"), PermissionClaimCatalog.EveryPermission, true, now, now)));
            var tables = new SqliteDiningTableStore(path);
            await tables.SaveAreaAsync(new("area", "Sảnh"));
            await tables.SaveTableAsync(new("table", "area", "Bàn 1"));
            await new SqliteProductStore(path).SaveAsync(new Product("tea", "Trà", 20_000m, "Trà"));
            var revision = (await tables.TablesAsync()).Single().UpdatedAt!.Value.ToString("O");
            var command = new LanCreatePlainBillCommand(Guid.NewGuid(), "table", revision, [new("tea", 2)]);
            var status = new LicenseStatus(LicenseState.Active, now, now.AddDays(30), 30, "active",
                LicensedModules: [LicenseModules.Sales, LicenseModules.Tables], LastPaidOrderReference: "paid-test");
            var bills = new SqliteOpenBillStore(path);
            await using var host = new LanApiTransportProbe(new LanSessionRegistry(users, shifts, hasher),
                currentLicense: _ => Task.FromResult(status), plainBillCreates: bills);
            await host.StartLoopbackAsync(certificate);
            using var handler = new HttpClientHandler { UseProxy = false,
                ServerCertificateCustomValidationCallback = (_, peer, _, _) =>
                    peer is not null && peer.Thumbprint == certificate.Thumbprint };
            using var client = new HttpClient(handler) { BaseAddress = host.BaseAddress };
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("api/v1/bills/plain", command)).StatusCode);
            var login = await client.PostAsJsonAsync("api/v1/login", new { username = "admin", password = "password" });
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await login.Content.ReadFromJsonAsync<LanLoginResponse>())!.Token);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("api/v1/bills/plain", command)).StatusCode);
            await shifts.SaveAsync(new WorkSession("shift", "admin", "admin", UserRole.Administrator,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, now));
            Assert.Empty(await bills.ActiveAsync());
            // Licence enforcement removed (owner decision 2026-10-26): a Sales-only paid tier no longer
            // blocks a table bill; only the live shift (above) gates it.
            status = status with { LicensedModules = [LicenseModules.Sales] };
            var created = await client.PostAsJsonAsync("api/v1/bills/plain", command);
            Assert.Equal(HttpStatusCode.OK, created.StatusCode);
            var applied = (await created.Content.ReadFromJsonAsync<LanCreateBillResult>())!;
            Assert.Equal(LanCreateBillOutcome.Applied, applied.Outcome);
            using (var pinned = new LanPinnedClient(host.BaseAddress!, Convert.ToHexString(SHA256.HashData(certificate.RawData))))
            {
                Assert.Null(await pinned.FindCommittedPlainBillAsync(command));
                Assert.True(await pinned.LoginAsync("admin", "password"));
                Assert.Equal(applied with { Outcome = LanCreateBillOutcome.Replayed },
                    await pinned.FindCommittedPlainBillAsync(command));
                Assert.Null(await pinned.FindCommittedPlainBillAsync(command with { Lines = [new("tea", 3)] }));
                Assert.Equal(LanCreateBillOutcome.Replayed,
                    (await pinned.CreatePlainBillAsync(command))?.Outcome);
                Assert.Equal(LanCreateBillOutcome.Conflict,
                    (await pinned.CreatePlainBillAsync(command with { CommandId = Guid.NewGuid() }))?.Outcome);
            }
            var replay = await client.PostAsJsonAsync("api/v1/bills/plain", command);
            Assert.Equal(LanCreateBillOutcome.Replayed,
                (await replay.Content.ReadFromJsonAsync<LanCreateBillResult>())!.Outcome);
            Assert.Equal(HttpStatusCode.OK,
                (await client.PostAsJsonAsync("api/v1/bills/plain/receipt", command)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound,
                (await client.PostAsJsonAsync("api/v1/bills/plain/receipt",
                    command with { Lines = [new("tea", 3)] })).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,
                (await client.PostAsJsonAsync("api/v1/bills/plain",
                    command with { Lines = [new("tea", 3)] })).StatusCode);
            status = status with { State = LicenseState.Expired };
            var expiredReceipt = await client.PostAsJsonAsync("api/v1/bills/plain/receipt", command);
            Assert.Equal(HttpStatusCode.OK, expiredReceipt.StatusCode);
            Assert.Equal(applied with { Outcome = LanCreateBillOutcome.Replayed },
                await expiredReceipt.Content.ReadFromJsonAsync<LanCreateBillResult>());
            Assert.Single(await bills.ActiveAsync());
            Assert.Equal(applied.OrderCode, (await tables.TablesAsync()).Single().CurrentOrderCode);
        }
        finally { try { File.Delete(path); } catch (IOException) { } }
    }

    [Fact]
    public async Task Pinned_tables_query_rechecks_permission_and_shift_ignores_licence_and_never_exposes_order_codes()
    {
        var path = Path.Combine(Path.GetTempPath(), "pos-lan-tables-" + Guid.NewGuid().ToString("N") + ".db3");
        using var certificate = CreateCertificate();
        try
        {
            var users = new SqliteUserStore(path);
            var shifts = new SqliteWorkSessionStore(path);
            var tables = new SqliteDiningTableStore(path);
            var hasher = new Pbkdf2PasswordHasher();
            var now = DateTimeOffset.UtcNow;
            var admin = new UserAccount("admin", "admin", "ADMIN", "Admin", UserRole.Administrator,
                hasher.Hash("password"), PermissionClaimCatalog.EveryPermission, true, now, now);
            Assert.True(await users.TryCreateFirstAsync(admin));
            var area = DiningArea.Create("Sảnh");
            await tables.SaveAreaAsync(area);
            await tables.SaveTableAsync(DiningTable.Create(area.Id, "Bàn 1") with { CurrentOrderCode = "SECRET-ORDER-CODE" });
            await tables.SaveTableAsync(DiningTable.Create(area.Id, "Bàn ẩn") with { IsArchived = true });
            var status = new LicenseStatus(LicenseState.Active, now, now.AddMonths(1), 30, "active",
                LicensedModules: [LicenseModules.Sales, LicenseModules.Tables], LastPaidOrderReference: "paid-test");
            await using var host = new LanApiTransportProbe(new LanSessionRegistry(users, shifts, hasher), tables,
                _ => Task.FromResult(status));
            await host.StartLoopbackAsync(certificate);
            using var client = new LanPinnedClient(host.BaseAddress!, Convert.ToHexString(SHA256.HashData(certificate.RawData)));
            Assert.Null(await client.TablesAsync());
            Assert.True(await client.LoginAsync("admin", "password"));
            var clientLicense = Assert.IsType<LicenseStatus>(await client.LicenseAsync());
            Assert.Equal(LicenseState.Active, clientLicense.State);
            Assert.Contains(LicenseModules.Tables, clientLicense.LicensedModules);
            Assert.Null(await client.TablesAsync()); // open shift required
            await shifts.SaveAsync(new WorkSession("shift", "admin", "admin", UserRole.Administrator,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, now));
            var visible = Assert.IsType<LanTablesSnapshot>(await client.TablesAsync());
            Assert.Single(visible.Areas);
            Assert.Equal("Bàn 1", Assert.Single(visible.Tables).Name);
            Assert.DoesNotContain("SECRET-ORDER-CODE", System.Text.Json.JsonSerializer.Serialize(visible));
            // Licence enforcement removed (owner decision 2026-10-26): tier/expiry changes never hide tables.
            status = status with { LicensedModules = [LicenseModules.Sales] };
            Assert.NotNull(await client.TablesAsync());
            status = status with { LicensedModules = [LicenseModules.Tables] };
            Assert.NotNull(await client.TablesAsync());
            status = status with { LicensedModules = [LicenseModules.Sales, LicenseModules.Tables], State = LicenseState.Expired };
            Assert.DoesNotContain("SECRET-ORDER-CODE", System.Text.Json.JsonSerializer.Serialize(Assert.IsType<LanTablesSnapshot>(await client.TablesAsync())));
            status = status with { State = LicenseState.Active };
            await shifts.MarkClosedAsync("shift", DateTimeOffset.UtcNow, "admin");
            Assert.Null(await client.TablesAsync()); // shift closed after token issuance
            await shifts.SaveAsync(new WorkSession("shift-reopened", "admin", "admin", UserRole.Administrator,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Afternoon, 0, DateTimeOffset.UtcNow));
            Assert.NotNull(await client.TablesAsync());
            await users.SaveAsync(new UserAccount("cashier", "cashier", "CASHIER", "Cashier", UserRole.Cashier,
                hasher.Hash("password"), AccessPolicy.CashierDefaults, true, now, now));
            await shifts.SaveAsync(new WorkSession("cashier-shift", "cashier", "Cashier", UserRole.Cashier,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, now));
            using var cashierClient = new LanPinnedClient(host.BaseAddress!, Convert.ToHexString(SHA256.HashData(certificate.RawData)));
            Assert.True(await cashierClient.LoginAsync("cashier", "password"));
            Assert.NotNull(await cashierClient.TablesAsync());
            var role = (await ((IRoleStore)users).FindByIdAsync(AccessPolicy.CashierRoleId))!;
            var reduced = role with { Claims = new HashSet<PosPermission> { PosPermission.ReportsHistory }, UpdatedAt = DateTimeOffset.UtcNow };
            Assert.True((await users.SaveManagedAsync(reduced, "admin", admin.Permissions, true)).Success);
            Assert.Null(await cashierClient.TablesAsync());
            Assert.True((await users.SaveManagedAsync(role, "admin", admin.Permissions, true)).Success);
            Assert.Null(await cashierClient.TablesAsync()); // token revoked on permission loss
            await users.SaveAsync(admin with { IsActive = false });
            Assert.Null(await client.TablesAsync());
        }
        finally { try { File.Delete(path); } catch (IOException) { } }
    }

    [Fact]
    public async Task Pinned_menu_is_display_only_and_rechecks_shift_and_role_but_not_licence()
    {
        var path = Path.Combine(Path.GetTempPath(), "pos-lan-menu-" + Guid.NewGuid().ToString("N") + ".db3");
        using var certificate = CreateCertificate();
        try
        {
            var users = new SqliteUserStore(path);
            var shifts = new SqliteWorkSessionStore(path);
            var products = new SqliteProductStore(path);
            var hasher = new Pbkdf2PasswordHasher();
            var now = DateTimeOffset.UtcNow;
            var admin = new UserAccount("admin", "admin", "ADMIN", "Admin", UserRole.Administrator,
                hasher.Hash("password"), PermissionClaimCatalog.EveryPermission, true, now, now);
            Assert.True(await users.TryCreateFirstAsync(admin));
            var coffee = new Product("Coffee", 15000m, "Drinks");
            await products.SaveAsync(coffee);
            await products.SaveAsync(new Product("Hidden", 100m, "Drinks") with { IsAvailable = false });
            await products.SaveAsync(new Product("Archived", 100m, "Drinks") with { IsArchived = true });
            var license = new LicenseStatus(LicenseState.Active, now, now.AddMonths(1), 30, "active",
                LicensedModules: [LicenseModules.Sales], LastPaidOrderReference: "paid-test");
            await using var host = new LanApiTransportProbe(new LanSessionRegistry(users, shifts, hasher),
                currentLicense: _ => Task.FromResult(license), products: products);
            await host.StartLoopbackAsync(certificate);
            using var client = new LanPinnedClient(host.BaseAddress!, Convert.ToHexString(SHA256.HashData(certificate.RawData)));
            Assert.Null(await client.MenuAsync());
            Assert.True(await client.LoginAsync("admin", "password"));
            Assert.Null(await client.MenuAsync()); // no shift
            await shifts.SaveAsync(new WorkSession("shift", "admin", "admin", UserRole.Administrator,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, now));
            var item = Assert.Single((await client.MenuAsync())!.Items, p => p.Id == coffee.Id);
            Assert.Equal(coffee.Id, item.Id);
            Assert.Equal(15000m, item.DisplayPrice);
            Assert.DoesNotContain("Archived", System.Text.Json.JsonSerializer.Serialize(await client.MenuAsync()));
            await products.SaveAsync(coffee with { Price = 16000m });
            Assert.Equal(16000m, Assert.Single((await client.MenuAsync())!.Items, p => p.Id == coffee.Id).DisplayPrice);
            // Licence enforcement removed (owner decision 2026-10-26): tier/expiry never hides the menu.
            license = license with { LicensedModules = [LicenseModules.Tables] };
            Assert.NotNull(await client.MenuAsync());
            license = license with { LicensedModules = [LicenseModules.Sales], State = LicenseState.Expired };
            Assert.NotNull(await client.MenuAsync());
            license = license with { State = LicenseState.Active };
            await shifts.MarkClosedAsync("shift", DateTimeOffset.UtcNow, "admin");
            Assert.Null(await client.MenuAsync());
            await shifts.SaveAsync(new WorkSession("shift2", "admin", "admin", UserRole.Administrator,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Afternoon, 0, DateTimeOffset.UtcNow));
            Assert.NotNull(await client.MenuAsync());
            await users.SaveAsync(admin with { IsActive = false });
            Assert.Null(await client.MenuAsync());
        }
        finally { try { File.Delete(path); } catch (IOException) { } }
    }

    [Fact]
    public void Prototype_protocol_rejects_incompatible_health()
    {
        Assert.True(LanProtocol.IsCompatible(new LanHealthResponse("ready", LanProtocol.Version)));
        Assert.False(LanProtocol.IsCompatible(new LanHealthResponse("ready", LanProtocol.Version + 1)));
        Assert.False(LanProtocol.IsCompatible(new LanHealthResponse("offline", LanProtocol.Version)));
        Assert.False(LanProtocol.IsCompatible(null));
    }

    [Fact]
    public async Task Active_bills_discovery_redacts_cart_and_rechecks_shift_but_not_licence()
    {
        var path = Path.Combine(Path.GetTempPath(), "pos-lan-bills-" + Guid.NewGuid().ToString("N") + ".db3");
        using var certificate = CreateCertificate();
        try
        {
            var users = new SqliteUserStore(path);
            var shifts = new SqliteWorkSessionStore(path);
            var bills = new SqliteOpenBillStore(path);
            var hasher = new Pbkdf2PasswordHasher();
            var now = DateTimeOffset.UtcNow;
            Assert.True(await users.TryCreateFirstAsync(new UserAccount("admin", "admin", "ADMIN", "Admin",
                UserRole.Administrator, hasher.Hash("password"), PermissionClaimCatalog.EveryPermission, true, now, now)));
            var license = new LicenseStatus(LicenseState.Active, now, now.AddMonths(1), 30, "active",
                LicensedModules: [LicenseModules.Sales], LastPaidOrderReference: "paid-test");
            await using var host = new LanApiTransportProbe(new LanSessionRegistry(users, shifts, hasher),
                currentLicense: _ => Task.FromResult(license), openBills: bills);
            await host.StartLoopbackAsync(certificate);
            using var client = new LanPinnedClient(host.BaseAddress!, Convert.ToHexString(SHA256.HashData(certificate.RawData)));
            Assert.Null(await client.ActiveBillsAsync());
            Assert.Null(await client.BillDetailAsync("bill-1"));
            Assert.True(await client.LoginAsync("admin", "password"));
            Assert.Null(await client.ActiveBillsAsync());
            Assert.Null(await client.BillDetailAsync("bill-1"));
            await shifts.SaveAsync(new WorkSession("shift", "admin", "admin", UserRole.Administrator,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, now));
            Assert.Empty((await client.ActiveBillsAsync())!.Bills);
            var cart = new Cart();
            cart.AssignOrderCode("ORD-LAN-BILL");
            cart.Add(new Product("coffee", "Cà phê", 10_000m, "Cafe"));
            cart.Lines[0].Note = "PRIVATE-CUSTOMER-NOTE";
            var saved = await bills.SaveAsync(OpenBill.Capture("bill-1", cart), "admin", "shift");
            var summary = Assert.Single((await client.ActiveBillsAsync())!.Bills);
            Assert.Equal(saved.Id, summary.Id);
            Assert.Equal(saved.OrderCode, summary.OrderCode);
            Assert.Equal(saved.Revision, summary.Revision);
            Assert.DoesNotContain("CartJson", System.Text.Json.JsonSerializer.Serialize(summary));
            var detail = Assert.IsType<LanBillDetail>(await client.BillDetailAsync(saved.Id));
            Assert.Equal(saved.Revision, detail.Bill.Revision);
            Assert.Equal("Cà phê", Assert.Single(detail.Lines).Name);
            Assert.Equal(10_000m, detail.Lines[0].DisplayUnitPrice);
            var detailJson = System.Text.Json.JsonSerializer.Serialize(detail);
            Assert.DoesNotContain("CartJson", detailJson);
            // The 2026-09-30 saved-line note feature intentionally exposes the line note to this
            // freshly authorised Sales actor only (needed to edit/clear it); anonymous/unlicensed/no-shift
            // requests above and below remain null.
            Assert.Equal("PRIVATE-CUSTOMER-NOTE", detail.Lines[0].Note);
            Assert.Null(await client.BillDetailAsync("missing"));
            Assert.Null(await client.BillDetailAsync(new string('x', 129)));
            var locked = await bills.TransitionAsync(saved.Id, saved.Revision, OpenBillState.PaymentInProgress, "admin", "shift");
            Assert.Equal(locked.Revision, (await client.BillDetailAsync(saved.Id))!.Bill.Revision);
            await bills.TransitionAsync(locked.Id, locked.Revision, OpenBillState.Paid, "admin", "shift");
            Assert.Null(await client.BillDetailAsync(saved.Id));
            // Licence enforcement removed (owner decision 2026-10-26): a tier without Sales no longer hides bills.
            license = license with { LicensedModules = [LicenseModules.Tables] };
            Assert.NotNull(await client.ActiveBillsAsync());
            Assert.Null(await client.BillDetailAsync(saved.Id)); // paid bill stays hidden for a non-licence reason
            license = license with { LicensedModules = [LicenseModules.Sales] };
            await shifts.MarkClosedAsync("shift", DateTimeOffset.UtcNow, "admin");
            Assert.Null(await client.ActiveBillsAsync());
            Assert.Null(await client.BillDetailAsync(saved.Id));
        }
        finally { try { File.Delete(path); } catch (IOException) { } }
    }

    [Fact]
    public async Task Pinned_bill_quantity_edit_requires_live_shift_not_licence_and_survives_lost_reply()
    {
        var path = Path.Combine(Path.GetTempPath(), "pos-lan-edit-" + Guid.NewGuid().ToString("N") + ".db3");
        using var certificate = CreateCertificate();
        try
        {
            var users = new SqliteUserStore(path);
            var shifts = new SqliteWorkSessionStore(path);
            var bills = new SqliteOpenBillStore(path);
            var products = new SqliteProductStore(path);
            var hasher = new Pbkdf2PasswordHasher();
            var now = DateTimeOffset.UtcNow;
            Assert.True(await users.TryCreateFirstAsync(new UserAccount("admin", "admin", "ADMIN", "Admin",
                UserRole.Administrator, hasher.Hash("password"), PermissionClaimCatalog.EveryPermission, true, now, now)));
            var tea = new Product("tea", "Trà", 20_000m, "Trà");
            await products.SaveAsync(tea);
            var cart = new Cart();
            cart.AssignOrderCode("ORD-LAN-EDIT");
            cart.Add(tea);
            var bill = await bills.SaveAsync(OpenBill.Capture("bill-edit", cart), "admin", "shift");
            var license = new LicenseStatus(LicenseState.Active, now, now.AddMonths(1), 30, "active",
                LicensedModules: [LicenseModules.Sales], LastPaidOrderReference: "paid-test");
            await using var host = new LanApiTransportProbe(new LanSessionRegistry(users, shifts, hasher),
                currentLicense: _ => Task.FromResult(license), openBills: bills, billEdits: bills);
            await host.StartLoopbackAsync(certificate);
            using var client = new LanPinnedClient(host.BaseAddress!, Convert.ToHexString(SHA256.HashData(certificate.RawData)));
            var intent = new LanChangeBillQuantityCommand(Guid.NewGuid(), bill.Id, bill.Revision, tea.Id, 1);
            Assert.Null(await client.ChangeBillQuantityAsync(intent));
            Assert.True(await client.LoginAsync("admin", "password"));
            Assert.Null(await client.ChangeBillQuantityAsync(intent));
            await shifts.SaveAsync(new WorkSession("shift", "admin", "admin", UserRole.Administrator,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, now));
            Assert.Null(await client.ChangeBillQuantityAsync(intent with { Delta = 0 }));
            using var observer = new LanPinnedClient(host.BaseAddress!, Convert.ToHexString(SHA256.HashData(certificate.RawData)));
            Assert.True(await observer.LoginAsync("admin", "password"));
            var watching = observer.WaitForBillRevisionAsync(bill.Id, bill.Revision);
            Assert.Equal(LanBillEditOutcome.Applied, (await client.ChangeBillQuantityAsync(intent))!.Outcome);
            var changed = await watching.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(bill.Revision + 1, changed?.Revision);
            Assert.Equal(LanBillEditOutcome.Applied, (await observer.FindCommittedBillQuantityAsync(intent))!.Outcome);
            Assert.Equal(LanBillEditOutcome.Replayed, (await client.ChangeBillQuantityAsync(intent))!.Outcome);
            Assert.Equal(LanBillEditOutcome.Applied, (await client.FindCommittedBillQuantityAsync(intent))!.Outcome);
            Assert.Null(await client.FindCommittedBillQuantityAsync(intent with { Delta = 2 }));
            Assert.Equal(2, Assert.Single((await observer.BillDetailAsync(bill.Id))!.Lines).Quantity);
            Assert.Equal(2, (await bills.AuditAsync(bill.Id)).Count);
            Assert.Equal(LanBillEditOutcome.Conflict, (await client.ChangeBillQuantityAsync(
                intent with { CommandId = Guid.NewGuid() }))!.Outcome);
            // Licence enforcement removed (owner decision 2026-10-26): replay and receipt stay available.
            license = license with { LicensedModules = [LicenseModules.Tables], State = LicenseState.Expired };
            Assert.Equal(LanBillEditOutcome.Replayed, (await client.ChangeBillQuantityAsync(intent))!.Outcome);
            Assert.Equal(LanBillEditOutcome.Applied, (await client.FindCommittedBillQuantityAsync(intent))!.Outcome);
            Assert.Equal(2, (await bills.AuditAsync(bill.Id)).Count);
            await shifts.MarkClosedAsync("shift", DateTimeOffset.UtcNow, "admin");
            Assert.Null(await client.ChangeBillQuantityAsync(intent));
            Assert.Null(await client.FindCommittedBillQuantityAsync(intent));
        }
        finally { try { File.Delete(path); } catch (IOException) { } }
    }

    [Fact]
    public async Task Bill_lock_is_atomic_idempotent_actor_bound_and_never_records_payment()
    {
        var path = Path.Combine(Path.GetTempPath(), "pos-lan-lock-" + Guid.NewGuid().ToString("N") + ".db3");
        using var certificate = CreateCertificate();
        try
        {
            var users = new SqliteUserStore(path);
            var shifts = new SqliteWorkSessionStore(path);
            var bills = new SqliteOpenBillStore(path);
            var hasher = new Pbkdf2PasswordHasher();
            var now = DateTimeOffset.UtcNow;
            Assert.True(await users.TryCreateFirstAsync(new UserAccount("admin", "admin", "ADMIN", "Admin",
                UserRole.Administrator, hasher.Hash("password"), PermissionClaimCatalog.EveryPermission, true, now, now)));
            var license = new LicenseStatus(LicenseState.Active, now, now.AddMonths(1), 30, "active",
                LicensedModules: [LicenseModules.Sales], LastPaidOrderReference: "paid-test");
            await using var host = new LanApiTransportProbe(new LanSessionRegistry(users, shifts, hasher),
                currentLicense: _ => Task.FromResult(license), openBills: bills, billLocks: bills);
            await host.StartLoopbackAsync(certificate);
            using var client = new LanPinnedClient(host.BaseAddress!, Convert.ToHexString(SHA256.HashData(certificate.RawData)));
            var cart = new Cart();
            cart.AssignOrderCode("ORD-LAN-LOCK");
            cart.Add(new Product("coffee", "Cà phê", 10_000m, "Cafe"));
            var saved = await bills.SaveAsync(OpenBill.Capture("bill-lock", cart), "admin", "shift");
            var intent = new LanLockBillCommand(Guid.NewGuid(), saved.Id, saved.Revision);
            Assert.Null(await client.LockBillAsync(intent));
            Assert.True(await client.LoginAsync("admin", "password"));
            Assert.Null(await client.LockBillAsync(intent));
            await shifts.SaveAsync(new WorkSession("shift", "admin", "admin", UserRole.Administrator,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, now));
            Assert.Equal(LanBillLockOutcome.Applied, (await client.LockBillAsync(intent))!.Outcome);
            Assert.Equal(LanBillLockOutcome.Replayed, (await client.LockBillAsync(intent))!.Outcome);
            Assert.Equal(LanBillLockOutcome.Applied, (await client.FindCommittedBillLockAsync(intent))!.Outcome);
            var reopened = new SqliteOpenBillStore(path);
            Assert.Equal(intent, (await reopened.FindCommittedAsync(intent.CommandId, "admin", "shift"))!.Command);
            Assert.Null(await reopened.FindCommittedAsync(intent.CommandId, "admin", "other-shift"));
            Assert.Null(await client.FindCommittedBillLockAsync(intent with { ExpectedRevision = saved.Revision + 1 }));
            Assert.Equal(LanBillLockOutcome.Invalid,
                (await bills.LockAsync(intent with { BillId = "other" }, "admin", "shift")).Outcome);
            Assert.Equal(LanBillLockOutcome.Invalid,
                (await bills.LockAsync(intent, "admin", "other-shift")).Outcome);
            Assert.Equal(LanBillLockOutcome.Invalid,
                (await bills.LockAsync(intent, "different-actor", "shift")).Outcome);
            Assert.Null(await bills.FindCommittedAsync(intent.CommandId, "different-actor", "shift"));
            Assert.Equal(OpenBillState.PaymentInProgress, (await bills.FindAsync(saved.Id))!.State);
            Assert.Equal(2, (await bills.AuditAsync(saved.Id)).Count);
            Assert.Equal(LanBillLockOutcome.Conflict,
                (await client.LockBillAsync(new(Guid.NewGuid(), saved.Id, saved.Revision)))!.Outcome);
            // Licence enforcement removed (owner decision 2026-10-26): replay and receipt stay available.
            license = license with { LicensedModules = [LicenseModules.Tables], State = LicenseState.Expired };
            Assert.Equal(LanBillLockOutcome.Replayed, (await client.LockBillAsync(intent))!.Outcome);
            Assert.Equal(LanBillLockOutcome.Applied, (await client.FindCommittedBillLockAsync(intent))!.Outcome);
            Assert.Equal(2, (await bills.AuditAsync(saved.Id)).Count);
            await shifts.MarkClosedAsync("shift", DateTimeOffset.UtcNow, "admin");
            Assert.Null(await client.LockBillAsync(intent));
            Assert.Null(await client.FindCommittedBillLockAsync(intent));
        }
        finally { try { File.Delete(path); } catch (IOException) { } }
    }

    [Fact]
    public async Task Mark_clean_commits_once_and_survives_lost_reply_restart_revision_and_licence_changes()
    {
        var path = Path.Combine(Path.GetTempPath(), "pos-lan-command-" + Guid.NewGuid().ToString("N") + ".db3");
        using var certificate = CreateCertificate();
        try
        {
            var users = new SqliteUserStore(path);
            var shifts = new SqliteWorkSessionStore(path);
            var tables = new SqliteDiningTableStore(path);
            var hasher = new Pbkdf2PasswordHasher();
            var now = DateTimeOffset.UtcNow;
            Assert.True(await users.TryCreateFirstAsync(new UserAccount("admin", "admin", "ADMIN", "Admin",
                UserRole.Administrator, hasher.Hash("password"), PermissionClaimCatalog.EveryPermission, true, now, now)));
            var area = DiningArea.Create("Sảnh");
            await tables.SaveAreaAsync(area);
            var table = DiningTable.Create(area.Id, "Bàn 1") with { Status = DiningTableStatus.NeedsCleaning };
            await tables.SaveTableAsync(table);
            var status = new LicenseStatus(LicenseState.Active, now, now.AddMonths(1), 30, "active",
                LicensedModules: [LicenseModules.Sales, LicenseModules.Tables], LastPaidOrderReference: "paid-test");
            await using var host = new LanApiTransportProbe(new LanSessionRegistry(users, shifts, hasher), tables,
                _ => Task.FromResult(status), new SqliteLanTableCommandStore(path));
            await host.StartLoopbackAsync(certificate);
            var pin = Convert.ToHexString(SHA256.HashData(certificate.RawData));
            using var client = new LanPinnedClient(host.BaseAddress!, pin);
            Assert.True(await client.LoginAsync("admin", "password"));
            var intent = new LanCleanTableCommand(Guid.NewGuid(), table.Id,
                Assert.Single(await tables.TablesAsync()).UpdatedAt!.Value.ToString("O"));
            Assert.Null(await client.MarkCleanAsync(intent)); // shift is required for writes
            Assert.Null(await client.FindCommittedCleanAsync(intent));
            await shifts.SaveAsync(new WorkSession("shift", "admin", "admin", UserRole.Administrator,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, now));
            Assert.Equal(intent.ExpectedRevision, Assert.Single((await client.TablesAsync())!.Tables).Revision);
            Assert.Null(await client.MarkCleanAsync(intent with { ExpectedRevision = "" }));
            Assert.Equal(DiningTableStatus.NeedsCleaning, Assert.Single(await tables.TablesAsync()).Status);
            var applied = Assert.IsType<LanCleanTableResult>(await client.MarkCleanAsync(intent));
            Assert.Equal(LanCommandOutcome.Applied, applied.Outcome);
            Assert.NotEqual(intent.ExpectedRevision, applied.Revision);
            Assert.Equal(applied, await client.FindCommittedCleanAsync(intent));
            Assert.Null(await client.FindCommittedCleanAsync(intent with { TableId = "other-table" }));
            Assert.Null(await client.FindCommittedCleanAsync(intent with { ExpectedRevision = "other-revision" }));
            var committed = await new SqliteLanTableCommandStore(path).FindCommittedAsync(intent.CommandId, "admin", "shift");
            Assert.Equal(intent, committed?.Command);
            Assert.Equal(applied.Revision, committed?.ResultRevision);
            Assert.Null(await client.FindCommittedCleanAsync(intent with { CommandId = Guid.NewGuid() }));
            Assert.Equal(DiningTableStatus.Available, Assert.Single((await client.TablesAsync())!.Tables).Status);
            var audit = Assert.Single(await tables.AuditEventsAsync());
            Assert.Equal(intent.CommandId.ToString("N"), audit.Id);
            Assert.Equal(DiningTableAuditAction.StatusChanged, audit.Action);
            Assert.Equal("admin", audit.ActorId);
            Assert.Equal("shift", audit.WorkSessionId);
            Assert.Equal(table.Id, audit.SourceTableId);
            // Simulate a response lost after SQLite commit: a separate store instance uses the same ledger.
            var reopened = new SqliteLanTableCommandStore(path);
            Assert.Equal(LanCommandOutcome.Replayed, (await reopened.MarkCleanAsync(intent, "admin", "shift")).Outcome);
            Assert.Equal(LanCommandOutcome.Invalid, (await reopened.MarkCleanAsync(intent with { TableId = "different" }, "admin", "shift")).Outcome);
            Assert.Equal(LanCommandOutcome.Invalid, (await reopened.MarkCleanAsync(intent, "other", "shift")).Outcome);
            Assert.Equal(LanCommandOutcome.Invalid, (await reopened.MarkCleanAsync(intent, "admin", "other-shift")).Outcome);
            Assert.Null(await reopened.FindCommittedAsync(intent.CommandId, "other", "shift"));
            Assert.Null(await reopened.FindCommittedAsync(intent.CommandId, "admin", "other-shift"));
            Assert.Equal(LanCommandOutcome.Replayed, (await client.MarkCleanAsync(intent))!.Outcome);
            Assert.Single(await tables.AuditEventsAsync()); // retry must not duplicate audit
            var stale = await client.MarkCleanAsync(intent with { CommandId = Guid.NewGuid() });
            Assert.Equal(LanCommandOutcome.Conflict, stale?.Outcome);
            Assert.Equal(applied.Revision, stale?.Revision);
            Assert.Single(await tables.AuditEventsAsync()); // conflict is not a change
            var occupied = DiningTable.Create(area.Id, "Đang phục vụ") with
            {
                Status = DiningTableStatus.NeedsCleaning, CurrentOrderCode = "ORDER-REQUIRES-REVIEW"
            };
            await tables.SaveTableAsync(occupied);
            var occupiedRevision = (await tables.TablesAsync()).Single(t => t.Id == occupied.Id).UpdatedAt!.Value.ToString("O");
            Assert.Equal(LanCommandOutcome.Conflict, (await client.MarkCleanAsync(
                new LanCleanTableCommand(Guid.NewGuid(), occupied.Id, occupiedRevision)))?.Outcome);
            Assert.Equal("ORDER-REQUIRES-REVIEW", (await tables.TablesAsync()).Single(t => t.Id == occupied.Id).CurrentOrderCode);
            var paidTable = DiningTable.Create(area.Id, "Đã trả") with
            {
                Status = DiningTableStatus.NeedsCleaning, CurrentOrderCode = "ORD-LAN-PAID"
            };
            await tables.SaveTableAsync(paidTable);
            var paidCart = new Cart();
            paidCart.Add(new Product("coffee", "Cà phê", 10_000m, "Cafe"));
            paidCart.AttachDiningTable(new DiningTableSnapshot(paidTable.Id, paidTable.Name, area.Id, area.Name));
            var paidAt = DateTimeOffset.UtcNow;
            var payment = PaymentSession.Create("ORD-LAN-PAID", paidCart.Total, "admin", "Admin", "shift",
                paidAt, paidCart.PaymentSnapshotKey()).AddSucceededCash(paidCart.Total, paidCart.Total, paidAt);
            await new SqliteOrderStore(path).SavePaidAsync(
                Order.FromPaymentSession(paidCart, "ORD-LAN-PAID", paidAt, payment), payment);
            var paidRevision = (await tables.TablesAsync()).Single(t => t.Id == paidTable.Id).UpdatedAt!.Value.ToString("O");
            var paidIntent = new LanCleanTableCommand(Guid.NewGuid(), paidTable.Id, paidRevision);
            Assert.Equal(LanCommandOutcome.Applied, (await client.MarkCleanAsync(paidIntent))!.Outcome);
            Assert.Equal(LanCommandOutcome.Replayed, (await client.MarkCleanAsync(paidIntent))!.Outcome);
            Assert.Null((await tables.TablesAsync()).Single(t => t.Id == paidTable.Id).CurrentOrderCode);
            Assert.Contains(await tables.AuditEventsAsync(), row => row.Id == paidIntent.CommandId.ToString("N") &&
                row.SourceOrderCode == "ORD-LAN-PAID" && row.ActorId == "admin" && row.WorkSessionId == "shift");
            var savedAdmin = (await ((IUserStore)users).FindByIdAsync("admin"))!;
            await users.SaveAsync(savedAdmin with { IsActive = false });
            Assert.Null(await client.MarkCleanAsync(intent)); // revoked actor cannot even read receipt
            Assert.Null(await client.FindCommittedCleanAsync(intent));
            await users.SaveAsync(savedAdmin);
            Assert.Null(await client.MarkCleanAsync(intent)); // old bearer stays revoked
            Assert.True(await client.LoginAsync("admin", "password"));
            Assert.Equal(LanCommandOutcome.Replayed, (await client.MarkCleanAsync(intent))!.Outcome);
            // Licence enforcement removed (owner decision 2026-10-26): expiry or a missing Tables module no
            // longer hides the replay/receipt.
            status = status with { State = LicenseState.Expired };
            Assert.Equal(LanCommandOutcome.Replayed, (await client.MarkCleanAsync(intent))!.Outcome);
            Assert.Equal(applied, await client.FindCommittedCleanAsync(intent));
            status = status with { State = LicenseState.Active, LicensedModules = [LicenseModules.Sales] };
            Assert.Equal(LanCommandOutcome.Replayed, (await client.MarkCleanAsync(intent))!.Outcome);
            Assert.Equal(applied, await client.FindCommittedCleanAsync(intent));
            Assert.Equal(2, (await tables.AuditEventsAsync()).Count); // replays never duplicate audit
            status = status with { LicensedModules = [LicenseModules.Sales, LicenseModules.Tables] };
            await shifts.MarkClosedAsync("shift", DateTimeOffset.UtcNow, "admin");
            Assert.Null(await client.MarkCleanAsync(intent));
            Assert.Null(await client.FindCommittedCleanAsync(intent));
            await shifts.SaveAsync(new WorkSession("shift2", "admin", "admin", UserRole.Administrator,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Afternoon, 0, DateTimeOffset.UtcNow));
            Assert.Equal(LanCommandOutcome.Invalid, (await reopened.MarkCleanAsync(intent, "admin", "shift2")).Outcome); // receipt belongs to the original shift
            Assert.Null(await client.FindCommittedCleanAsync(intent));
        }
        finally { try { File.Delete(path); } catch (IOException) { } }
    }

    [Fact]
    public async Task Mark_clean_requires_paid_order_bound_to_same_table_before_clearing_retained_code()
    {
        var path = Path.Combine(Path.GetTempPath(), "pos-lan-paid-table-" + Guid.NewGuid().ToString("N") + ".db3");
        try
        {
            var tables = new SqliteDiningTableStore(path);
            var area = DiningArea.Create("Sảnh");
            await tables.SaveAreaAsync(area);
            var table = DiningTable.Create(area.Id, "Bàn 1") with
            {
                Status = DiningTableStatus.NeedsCleaning, CurrentOrderCode = "ORD-PAID"
            };
            await tables.SaveTableAsync(table);
            var revision = Assert.Single(await tables.TablesAsync()).UpdatedAt!.Value.ToString("O");
            var commands = new SqliteLanTableCommandStore(path);
            var intent = new LanCleanTableCommand(Guid.NewGuid(), table.Id, revision);
            Assert.Equal(LanCommandOutcome.Conflict, (await commands.MarkCleanAsync(intent, "admin", "shift")).Outcome);
            var cart = new Cart();
            cart.Add(new Product("coffee", "Cà phê", 10_000m, "Cafe"));
            cart.AttachDiningTable(new DiningTableSnapshot(table.Id, table.Name, area.Id, area.Name));
            var orders = new SqliteOrderStore(path);
            await orders.SaveAsync(Order.From(cart, "ORD-WRONG", DateTimeOffset.UtcNow, PaymentMethod.Cash, 20_000m));
            Assert.Equal(LanCommandOutcome.Conflict, (await commands.MarkCleanAsync(intent, "admin", "shift")).Outcome);
            var wrongCart = new Cart();
            wrongCart.Add(new Product("tea", "Trà", 10_000m, "Tea"));
            wrongCart.AttachDiningTable(new DiningTableSnapshot("other-table", "Bàn khác", area.Id, area.Name));
            await orders.SaveAsync(Order.From(wrongCart, "ORD-PAID", DateTimeOffset.UtcNow, PaymentMethod.Cash, 20_000m));
            Assert.Equal(LanCommandOutcome.Conflict, (await commands.MarkCleanAsync(intent, "admin", "shift")).Outcome);
            Assert.Equal("ORD-PAID", Assert.Single(await tables.TablesAsync()).CurrentOrderCode);
            Assert.Empty(await tables.AuditEventsAsync());

            var paidTable = DiningTable.Create(area.Id, "Bàn 2") with
            {
                Status = DiningTableStatus.NeedsCleaning, CurrentOrderCode = "ORD-MATCH"
            };
            await tables.SaveTableAsync(paidTable);
            var paidCart = new Cart();
            paidCart.Add(new Product("tea", "Trà", 10_000m, "Tea"));
            paidCart.AttachDiningTable(new DiningTableSnapshot(paidTable.Id, paidTable.Name, area.Id, area.Name));
            var paidAt = DateTimeOffset.UtcNow;
            var payment = PaymentSession.Create("ORD-MATCH", paidCart.Total, "admin", "Admin", "shift",
                paidAt, paidCart.PaymentSnapshotKey()).AddSucceededCash(paidCart.Total, paidCart.Total, paidAt);
            await orders.SavePaidAsync(Order.FromPaymentSession(paidCart, "ORD-MATCH", paidAt, payment), payment);
            var paidRevision = (await tables.TablesAsync()).Single(t => t.Id == paidTable.Id).UpdatedAt!.Value.ToString("O");
            var paidIntent = new LanCleanTableCommand(Guid.NewGuid(), paidTable.Id, paidRevision);
            await new SqliteOpenBillStore(path).ActiveAsync(); // initialize real bill schema
            using (var db = new SQLiteConnection(path))
                db.Execute("INSERT INTO open_bills (Id, OrderCode, CartJson, Revision, State) VALUES (?, ?, ?, ?, ?)",
                    "active-bill", "ORD-MATCH", "{}", 1, (int)OpenBillState.PaymentInProgress);
            Assert.Equal(LanCommandOutcome.Conflict, (await commands.MarkCleanAsync(paidIntent, "admin", "shift")).Outcome);
            using (var db = new SQLiteConnection(path))
                db.Execute("DELETE FROM open_bills WHERE Id = ?", "active-bill");
            using (var db = new SQLiteConnection(path))
                db.Execute("UPDATE payment_sessions SET Status = ? WHERE OrderCode = ?",
                    (int)PaymentSessionStatus.AwaitingPayment, "ORD-MATCH");
            Assert.Equal(LanCommandOutcome.Conflict, (await commands.MarkCleanAsync(paidIntent, "admin", "shift")).Outcome);
            using (var db = new SQLiteConnection(path))
                db.Execute("UPDATE payment_sessions SET Status = ? WHERE OrderCode = ?",
                    (int)PaymentSessionStatus.Paid, "ORD-MATCH");
            Assert.Equal(LanCommandOutcome.Applied, (await commands.MarkCleanAsync(paidIntent, "admin", "shift")).Outcome);
            Assert.Equal(LanCommandOutcome.Replayed, (await new SqliteLanTableCommandStore(path).MarkCleanAsync(paidIntent, "admin", "shift")).Outcome);
            var cleaned = (await tables.TablesAsync()).Single(t => t.Id == paidTable.Id);
            Assert.Equal(DiningTableStatus.Available, cleaned.Status);
            Assert.Null(cleaned.CurrentOrderCode);
            Assert.Equal("ORD-MATCH", Assert.Single(await tables.AuditEventsAsync()).SourceOrderCode);
            foreach (var state in new[] { OrderStatus.Cancelled, OrderStatus.Refunded })
            {
                var rejected = DiningTable.Create(area.Id, state.ToString()) with
                {
                    Status = DiningTableStatus.NeedsCleaning, CurrentOrderCode = "ORD-" + state
                };
                await tables.SaveTableAsync(rejected);
                var rejectedCart = new Cart();
                rejectedCart.Add(new Product("tea", "Trà", 10_000m, "Tea"));
                rejectedCart.AttachDiningTable(new DiningTableSnapshot(rejected.Id, rejected.Name, area.Id, area.Name));
                await orders.SaveAsync(Order.From(rejectedCart, rejected.CurrentOrderCode!, DateTimeOffset.UtcNow,
                    PaymentMethod.Cash, 20_000m) with { Status = state });
                var rejectedRevision = (await tables.TablesAsync()).Single(t => t.Id == rejected.Id).UpdatedAt!.Value.ToString("O");
                Assert.Equal(LanCommandOutcome.Conflict, (await commands.MarkCleanAsync(
                    new LanCleanTableCommand(Guid.NewGuid(), rejected.Id, rejectedRevision), "admin", "shift")).Outcome);
                Assert.Equal(rejected.CurrentOrderCode, (await tables.TablesAsync()).Single(t => t.Id == rejected.Id).CurrentOrderCode);
            }
            Assert.Single(await tables.AuditEventsAsync());
        }
        finally { try { File.Delete(path); } catch (IOException) { } }
    }

    [Fact]
    public async Task Competing_mark_clean_commands_allow_one_commit_and_one_conflict()
    {
        var path = Path.Combine(Path.GetTempPath(), "pos-lan-race-" + Guid.NewGuid().ToString("N") + ".db3");
        try
        {
            var tables = new SqliteDiningTableStore(path);
            var area = DiningArea.Create("Sảnh");
            await tables.SaveAreaAsync(area);
            var table = DiningTable.Create(area.Id, "Bàn 1") with { Status = DiningTableStatus.NeedsCleaning };
            await tables.SaveTableAsync(table);
            var revision = Assert.Single(await tables.TablesAsync()).UpdatedAt!.Value.ToString("O");
            var first = new LanCleanTableCommand(Guid.NewGuid(), table.Id, revision);
            var second = new LanCleanTableCommand(Guid.NewGuid(), table.Id, revision);
            var store1 = new SqliteLanTableCommandStore(path);
            var store2 = new SqliteLanTableCommandStore(path);
            var results = await Task.WhenAll(
                store1.MarkCleanAsync(first, "admin", "shift"),
                store2.MarkCleanAsync(second, "admin", "shift"));
            Assert.Equal(1, results.Count(result => result.Outcome == LanCommandOutcome.Applied));
            Assert.Equal(1, results.Count(result => result.Outcome == LanCommandOutcome.Conflict));
            Assert.Equal(DiningTableStatus.Available, Assert.Single(await tables.TablesAsync()).Status);
            Assert.Single(await tables.AuditEventsAsync());
            var winner = results[0].Outcome == LanCommandOutcome.Applied ? first : second;
            Assert.Equal(LanCommandOutcome.Replayed,
                (await new SqliteLanTableCommandStore(path).MarkCleanAsync(winner, "admin", "shift")).Outcome);
        }
        finally { try { File.Delete(path); } catch (IOException) { } }
    }

    private static void SetPinnedToken(LanPinnedClient client, string? token) => TokenField.SetValue(client, token);

    private static string? GetPinnedToken(LanPinnedClient client) => (string?)TokenField.GetValue(client);

    private static readonly System.Reflection.FieldInfo TokenField = typeof(LanPinnedClient).GetField("_token",
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

    private static X509Certificate2 CreateCertificate()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        var usages = new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") };
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(usages, false));
        using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-2), DateTimeOffset.UtcNow.AddHours(1));
        return X509CertificateLoader.LoadPkcs12(generated.Export(X509ContentType.Pkcs12), null,
            X509KeyStorageFlags.UserKeySet | X509KeyStorageFlags.Exportable);
    }
}
