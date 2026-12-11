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

public sealed class LanServerHostQrRecoveryTests
{
    private const string Route = "api/v1/payments/qr/recover";
    private const string SettleRoute = "api/v1/payments/qr/settle";
    private const string SettlementReceiptRoute = SettleRoute + "/receipt";

    [Theory]
    [InlineData("anonymous")]
    [InlineData("revoked")]
    [InlineData("inactive")]
    [InlineData("permission")]
    public async Task Unauthorized_requests_never_query_or_change_prepared_intent(string denial)
    {
        using var f = await Fixture.CreateAsync();
        var token = f.Token;
        if (denial == "anonymous") token = null;
        if (denial == "revoked") f.Registry.Revoke(token);
        if (denial == "inactive")
            await f.Users.SaveAsync((await ((IUserStore)f.Users).FindByIdAsync("admin"))! with { IsActive = false });
        if (denial == "permission") token = await f.LoginAsync("limited");
        await f.AssertStatusAsync(f.Command, token, HttpStatusCode.Unauthorized);
        Assert.Empty(f.Provider.References);
        await f.AssertUnsettledAsync();
        Assert.Equal(f.Preparation.Session.Version, (await f.Orders.FindPaymentSessionAsync(f.Preparation.Session.OrderCode))!.Version);
    }

    [Fact]
    public async Task Live_shift_denial_keeps_authenticated_session_and_pending_receipt()
    {
        using var f = await Fixture.CreateAsync();
        await f.Shifts.MarkClosedAsync("shift", DateTimeOffset.UtcNow, "admin");
        await f.AssertStatusAsync(f.Command, f.Token, HttpStatusCode.Forbidden);
        using var session = new HttpRequestMessage(HttpMethod.Get, "api/v1/session");
        session.Headers.Authorization = new AuthenticationHeaderValue("Bearer", f.Token);
        using var response = await f.Client.SendAsync(session);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(f.Provider.References);
        await f.AssertUnsettledAsync();
    }

    // Licence enforcement removed (owner decision 2026-10-26): an expired or tier-limited licence no
    // longer denies QR recovery; the provider is queried and the observation is recorded.
    [Theory]
    [InlineData("expired")]
    [InlineData("sales")]
    [InlineData("tables")]
    public async Task Licence_state_never_denies_qr_recovery(string licence)
    {
        using var f = await Fixture.CreateAsync();
        ApplyLicence(f, licence);
        await f.AssertStatusAsync(f.Command, f.Token, HttpStatusCode.OK, LanQrRecoveryOutcome.Recorded);
        Assert.Single(f.Provider.References);
        Assert.Equal(PaymentSessionStatus.Paid, (await f.Orders.FindPaymentSessionAsync(f.Preparation.Session.OrderCode))!.Status);
        await f.AssertUnsettledAsync();
    }

    private static void ApplyLicence(Fixture f, string licence)
    {
        if (licence == "expired") f.License.Status = f.License.Status with { State = LicenseState.Expired };
        if (licence is "sales" or "tables")
            f.License.Status = f.License.Status with
            {
                LicensedModules = licence == "sales" ? [LicenseModules.Tables] : [LicenseModules.Sales],
                LastPaidOrderReference = "test-subscription", Perpetual = false
            };
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"commandId\":\"not-a-guid\",\"billId\":\"bill\",\"expectedBillRevision\":2}")]
    public async Task Malformed_body_is_400_without_provider_or_store_mutation(string body)
    {
        using var f = await Fixture.CreateAsync();
        using var response = await f.PostAsync(new StringContent(body, Encoding.UTF8, "application/json"), f.Token);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(f.Provider.References);
        await f.AssertUnsettledAsync();
    }

    [Fact]
    public async Task Command_and_body_bounds_reject_invalid_but_accept_exact_4096_byte_body()
    {
        using var f = await Fixture.CreateAsync();
        foreach (var invalid in new[]
        {
            f.Command with { CommandId = Guid.Empty }, f.Command with { BillId = "" },
            f.Command with { BillId = " " }, f.Command with { BillId = "bill\u0001" },
            f.Command with { BillId = new string('b', 129) },
            f.Command with { ExpectedBillRevision = 0 }, f.Command with { ExpectedBillRevision = -1 }
        }) await f.AssertStatusAsync(invalid, f.Token, HttpStatusCode.BadRequest);
        var json = JsonSerializer.Serialize(f.Command);
        var bounded = json.PadRight(4096, ' ');
        using (var oversized = await f.PostAsync(new StringContent(bounded + " ", Encoding.UTF8, "application/json"), f.Token))
            Assert.Equal(HttpStatusCode.BadRequest, oversized.StatusCode);
        Assert.Empty(f.Provider.References);
        using (var exact = await f.PostAsync(new StringContent(bounded, Encoding.UTF8, "application/json"), f.Token))
            Assert.Equal(HttpStatusCode.OK, exact.StatusCode);
        Assert.Equal(f.Preparation.QueryReference, Assert.Single(f.Provider.References));
        await f.AssertUnsettledAsync();
    }

    [Fact]
    public async Task Missing_actor_shift_and_changed_exact_intent_return_404_without_querying_provider()
    {
        using var f = await Fixture.CreateAsync();
        foreach (var missing in new[]
        {
            f.Command with { CommandId = Guid.NewGuid() }, f.Command with { BillId = "missing" },
            f.Command with { ExpectedBillRevision = f.Command.ExpectedBillRevision + 1 },
            f.Command with { BillId = new string('b', 128) }
        }) await f.AssertStatusAsync(missing, f.Token, HttpStatusCode.NotFound, LanQrRecoveryOutcome.Missing);
        var otherToken = await f.LoginAsync("other");
        await f.AssertStatusAsync(f.Command, otherToken, HttpStatusCode.NotFound, LanQrRecoveryOutcome.Missing);
        using (var spoof = await f.PostAsync(JsonContent.Create(new
        {
            f.Command.CommandId, f.Command.BillId, f.Command.ExpectedBillRevision,
            actorId = "admin", shiftId = "shift", amount = 21600, providerReference = "provider-link-secret"
        }), otherToken))
            Assert.Equal(HttpStatusCode.NotFound, spoof.StatusCode);
        await f.Shifts.MarkClosedAsync("shift", DateTimeOffset.UtcNow, "admin");
        await f.Shifts.SaveAsync(NewShift("replacement", "admin"));
        // Same bearer sees the fresh server shift, not the preparation's old shift.
        await f.AssertStatusAsync(f.Command, f.Token, HttpStatusCode.NotFound, LanQrRecoveryOutcome.Missing);
        Assert.Empty(f.Provider.References);
        await f.AssertUnsettledAsync();
    }

    [Theory]
    [InlineData("network")]
    [InlineData("timeout")]
    [InlineData("io")]
    [InlineData("json")]
    [InlineData("invalid-proof")]
    public async Task Unknown_provider_result_is_503_and_preserves_original_reference_for_retry(string fault)
    {
        using var f = await Fixture.CreateAsync();
        f.Provider.Fault = fault;
        await f.AssertStatusAsync(f.Command, f.Token, HttpStatusCode.ServiceUnavailable, LanQrRecoveryOutcome.Unknown);
        Assert.Equal(f.Preparation.Session.Version, (await f.Orders.FindPaymentSessionAsync(f.Preparation.Session.OrderCode))!.Version);
        Assert.NotNull(await f.Orders.FindQrPreparationAsync(f.Command, "admin", "shift"));
        f.Provider.Fault = null;
        await f.AssertStatusAsync(f.Command, f.Token, HttpStatusCode.OK, LanQrRecoveryOutcome.Recorded);
        Assert.Equal(new[] { f.Preparation.QueryReference, f.Preparation.QueryReference }, f.Provider.References);
        await f.AssertUnsettledAsync();
    }

    [Fact]
    public async Task Concurrent_session_observation_is_409_redacted_and_same_command_can_recover()
    {
        using var f = await Fixture.CreateAsync();
        f.Provider.BeforeReply = async () =>
        {
            var result = await f.Orders.ApplyQrProviderResultAsync(f.Command, f.Preparation.Session.Version,
                QueryProvider.Proof, "admin", "shift");
            Assert.Equal(LanQrObservationOutcome.Recorded, result.Outcome);
        };
        await f.AssertStatusAsync(f.Command, f.Token, HttpStatusCode.Conflict, LanQrRecoveryOutcome.Conflict);
        f.Provider.BeforeReply = null;
        await f.AssertStatusAsync(f.Command, f.Token, HttpStatusCode.OK, LanQrRecoveryOutcome.Recorded);
        Assert.Equal(2, f.Provider.References.Count);
        await f.AssertUnsettledAsync();
    }

    [Fact]
    public async Task Recorded_response_is_allowlisted_redacted_and_query_only_not_order_settlement()
    {
        using var f = await Fixture.CreateAsync();
        using var response = await f.PostAsync(JsonContent.Create(f.Command), f.Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(body);
        Assert.Equal(new[] { "orderCode", "outcome", "status", "total" }, document.RootElement.EnumerateObject().Select(p => p.Name).Order().ToArray());
        var safe = JsonSerializer.Deserialize<LanQrRecoveryResponse>(body, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(LanQrRecoveryOutcome.Recorded, safe!.Outcome);
        Assert.Equal(f.Preparation.Session.OrderCode, safe.OrderCode);
        Assert.Equal(21600m, safe.Total);
        Assert.Equal(PaymentSessionStatus.Paid, safe.Status);
        foreach (var secret in new[] { "provider-link-secret", "provider-tx-secret", "admin", "shift", f.Preparation.Session.Id,
            f.Preparation.AttemptId, f.Preparation.QueryReference, "SafeMetadata", "CashierId", "WorkSessionId", "Attempts" })
            Assert.DoesNotContain(secret, body, StringComparison.OrdinalIgnoreCase);
        var stored = (await f.Orders.FindPaymentSessionAsync(f.Preparation.Session.OrderCode))!;
        Assert.Equal("provider-link-secret", stored.Lines.Single().Attempts.Single().ProviderReference);
        await f.AssertUnsettledAsync();
        await f.AssertStatusAsync(f.Command, f.Token, HttpStatusCode.OK, LanQrRecoveryOutcome.Recorded);
        Assert.Equal(new[] { f.Preparation.QueryReference, "provider-link-secret" }, f.Provider.References);
        Assert.Equal(stored.Version, (await f.Orders.FindPaymentSessionAsync(stored.OrderCode))!.Version);
    }

    [Fact]
    public async Task Recovery_route_is_not_mounted_without_optional_helper()
    {
        using var f = await Fixture.CreateAsync(mountRecovery: false);
        await f.AssertStatusAsync(f.Command, f.Token, HttpStatusCode.NotFound);
        Assert.Empty(f.Provider.References);
        await f.AssertUnsettledAsync();
    }

    [Theory]
    [InlineData(LanQrRecoveryOutcome.Recorded)]
    [InlineData(LanQrRecoveryOutcome.Missing)]
    [InlineData(LanQrRecoveryOutcome.Conflict)]
    [InlineData(LanQrRecoveryOutcome.Unknown)]
    public async Task Pinned_transport_preserves_typed_route_outcomes_and_authenticated_session(LanQrRecoveryOutcome expected)
    {
        using var f = await Fixture.CreateAsync();
        using var client = new LanPinnedClient(f.Host.Origin, f.Host.CertificateSha256!);
        Assert.True(await client.LoginAsync("admin", "password"));
        var command = expected == LanQrRecoveryOutcome.Missing ? f.Command with { CommandId = Guid.NewGuid() } : f.Command;
        if (expected == LanQrRecoveryOutcome.Unknown) f.Provider.Fault = "network";
        if (expected == LanQrRecoveryOutcome.Conflict)
            f.Provider.BeforeReply = async () =>
            {
                var observed = await f.Orders.ApplyQrProviderResultAsync(f.Command, f.Preparation.Session.Version,
                    QueryProvider.Proof, "admin", "shift");
                Assert.Equal(LanQrObservationOutcome.Recorded, observed.Outcome);
            };
        var result = await client.RecoverQrPaymentAsync(command);
        Assert.NotNull(result);
        Assert.Equal(expected, result.Outcome);
        Assert.Equal("admin", (await client.SessionAsync())?.UserId);
        Assert.Equal(f.Command.CommandId, (await f.Orders.FindQrPreparationAsync(f.Command, "admin", "shift"))!.Preparation!.Command.CommandId);
        await f.AssertUnsettledAsync();
    }

    [Fact]
    public async Task Pinned_transport_keeps_bearer_on_403_but_clears_it_on_live_revocation_401()
    {
        using var f = await Fixture.CreateAsync();
        using var client = new LanPinnedClient(f.Host.Origin, f.Host.CertificateSha256!);
        Assert.True(await client.LoginAsync("admin", "password"));
        var unauthorized = 0;
        client.Unauthorized += () => unauthorized++;
        // Licence no longer produces 403; a closed shift is the remaining live 403 denial.
        await f.Shifts.MarkClosedAsync("shift", DateTimeOffset.UtcNow, "admin");
        Assert.Null(await client.RecoverQrPaymentAsync(f.Command));
        Assert.Equal("admin", (await client.SessionAsync())?.UserId);
        Assert.Equal(0, unauthorized);
        await f.Users.SaveAsync((await ((IUserStore)f.Users).FindByIdAsync("admin"))! with { IsActive = false });
        Assert.Null(await client.RecoverQrPaymentAsync(f.Command));
        Assert.Null(await client.SessionAsync());
        Assert.Equal(1, unauthorized);
        Assert.Empty(f.Provider.References);
        await f.AssertUnsettledAsync();
    }

    [Fact]
    public async Task Settlement_is_explicit_and_restart_receipt_proves_one_order_without_provider_queries()
    {
        using var f = await Fixture.CreateAsync();
        await f.AssertSettlementAsync(SettlementReceiptRoute, f.Command, f.Token, HttpStatusCode.NotFound, LanQrSettlementOutcome.Missing);
        await f.AssertSettlementAsync(SettleRoute, f.Command, f.Token, HttpStatusCode.Conflict, LanQrSettlementOutcome.Conflict);
        await f.AssertStatusAsync(f.Command, f.Token, HttpStatusCode.OK, LanQrRecoveryOutcome.Recorded);
        Assert.Equal(PaymentSessionStatus.Paid, (await f.Orders.FindPaymentSessionAsync(f.Preparation.Session.OrderCode))!.Status);
        await f.AssertSettlementAsync(SettlementReceiptRoute, f.Command, f.Token, HttpStatusCode.NotFound, LanQrSettlementOutcome.Missing);
        await f.AssertUnsettledAsync();
        var committed = await f.AssertSettlementAsync(SettleRoute, f.Command, f.Token, HttpStatusCode.OK, LanQrSettlementOutcome.Applied);
        Assert.Equal(f.Preparation.Session.OrderCode, committed.OrderCode);
        Assert.Equal(f.Command.BillId, committed.BillId);
        Assert.Equal(f.Command.ExpectedBillRevision + 2, committed.BillRevision);
        Assert.Equal("table", committed.TableId);
        Assert.NotNull(committed.TableRevision);
        Assert.Equal(21600m, committed.Total);
        var db = new SQLiteAsyncConnection(f.Database);
        var audits = await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM open_bill_audit");
        var events = await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM lan_workspace_events");
        var tableAudits = await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dining_table_audit_events");
        await f.RestartHostAsync();
        f.Provider.Fault = "network";
        for (var index = 0; index < 2; index++)
            Assert.Equal(committed with { Outcome = LanQrSettlementOutcome.Replayed },
                await f.AssertSettlementAsync(SettlementReceiptRoute, f.Command, f.Token, HttpStatusCode.OK, LanQrSettlementOutcome.Replayed));
        await f.AssertSettlementAsync(SettleRoute, f.Command, f.Token, HttpStatusCode.OK, LanQrSettlementOutcome.Replayed);
        Assert.Single(f.Provider.References);
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM orders"));
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM payment_sessions"));
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM lan_qr_settlement_commands"));
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM lan_workspace_events WHERE Kind='payment.qr.settled'"));
        Assert.Equal(audits, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM open_bill_audit"));
        Assert.Equal(events, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM lan_workspace_events"));
        Assert.Equal(tableAudits, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dining_table_audit_events"));
        Assert.Equal(OpenBillState.Paid, (await new SqliteOpenBillStore(f.Database).FindAsync(f.Command.BillId))!.State);
        Assert.Equal(DiningTableStatus.NeedsCleaning, (await new SqliteDiningTableStore(f.Database).TablesAsync()).Single().Status);
        await f.AssertCashUnchangedAsync();
    }

    [Theory]
    [InlineData("anonymous")]
    [InlineData("revoked")]
    [InlineData("permission")]
    [InlineData("shift")]
    public async Task Settlement_and_receipt_revalidate_auth_and_shift(string denial)
    {
        using var f = await Fixture.CreateAsync();
        await f.Orders.ApplyQrProviderResultAsync(f.Command, f.Preparation.Session.Version, QueryProvider.Proof, "admin", "shift");
        var token = f.Token;
        if (denial == "anonymous") token = null;
        if (denial == "revoked") f.Registry.Revoke(token);
        if (denial == "permission") token = await f.LoginAsync("limited");
        if (denial == "shift") await f.Shifts.MarkClosedAsync("shift", DateTimeOffset.UtcNow, "admin");
        var expected = denial is "anonymous" or "revoked" or "permission" ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden;
        foreach (var route in new[] { SettleRoute, SettlementReceiptRoute })
        {
            using var response = await f.PostAsync(JsonContent.Create(f.Command), token, route);
            Assert.Equal(expected, response.StatusCode);
        }
        Assert.Empty(f.Provider.References);
        await f.AssertUnsettledAsync();
    }

    // Licence enforcement removed (owner decision 2026-10-26): settlement and its receipt succeed exactly
    // once whatever the licence state; the provider is not re-queried.
    [Theory]
    [InlineData("expired")]
    [InlineData("sales")]
    [InlineData("tables")]
    public async Task Settlement_and_receipt_are_never_licence_denied(string licence)
    {
        using var f = await Fixture.CreateAsync();
        await f.Orders.ApplyQrProviderResultAsync(f.Command, f.Preparation.Session.Version, QueryProvider.Proof, "admin", "shift");
        ApplyLicence(f, licence);
        var committed = await f.AssertSettlementAsync(SettleRoute, f.Command, f.Token, HttpStatusCode.OK, LanQrSettlementOutcome.Applied);
        Assert.Equal(f.Preparation.Session.OrderCode, committed.OrderCode);
        Assert.Equal(committed with { Outcome = LanQrSettlementOutcome.Replayed },
            await f.AssertSettlementAsync(SettlementReceiptRoute, f.Command, f.Token, HttpStatusCode.OK, LanQrSettlementOutcome.Replayed));
        Assert.Empty(f.Provider.References);
        var db = new SQLiteAsyncConnection(f.Database);
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM orders"));
    }

    [Fact]
    public async Task Committed_settlement_receipt_does_not_leak_to_changed_payload_actor_or_shift()
    {
        using var f = await Fixture.CreateAsync();
        await f.Orders.ApplyQrProviderResultAsync(f.Command, f.Preparation.Session.Version, QueryProvider.Proof, "admin", "shift");
        await f.AssertSettlementAsync(SettleRoute, f.Command, f.Token, HttpStatusCode.OK, LanQrSettlementOutcome.Applied);
        foreach (var command in new[]
        {
            f.Command with { BillId = "other" }, f.Command with { ExpectedBillRevision = f.Command.ExpectedBillRevision + 1 },
            f.Command with { CommandId = Guid.NewGuid() }
        }) await f.AssertSettlementAsync(SettlementReceiptRoute, command, f.Token, HttpStatusCode.NotFound, LanQrSettlementOutcome.Missing);
        await f.AssertSettlementAsync(SettlementReceiptRoute, f.Command, await f.LoginAsync("other"), HttpStatusCode.NotFound, LanQrSettlementOutcome.Missing);
        await f.Shifts.MarkClosedAsync("shift", DateTimeOffset.UtcNow, "admin");
        await f.Shifts.SaveAsync(NewShift("replacement", "admin"));
        await f.AssertSettlementAsync(SettlementReceiptRoute, f.Command, f.Token, HttpStatusCode.NotFound, LanQrSettlementOutcome.Missing);
        Assert.Empty(f.Provider.References);
        Assert.Equal(1, await new SQLiteAsyncConnection(f.Database).ExecuteScalarAsync<int>("SELECT COUNT(*) FROM orders"));
    }

    [Theory]
    [InlineData(SettleRoute)]
    [InlineData(SettlementReceiptRoute)]
    public async Task Settlement_contracts_reject_malformed_control_character_and_unbounded_intents(string route)
    {
        using var f = await Fixture.CreateAsync();
        foreach (var command in new[]
        {
            f.Command with { CommandId = Guid.Empty }, f.Command with { BillId = "bill\u0001" },
            f.Command with { BillId = new string('b', 129) }, f.Command with { ExpectedBillRevision = 0 }
        })
        {
            using var invalid = await f.PostAsync(JsonContent.Create(command), f.Token, route);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }
        foreach (var body in new[] { "{", "null", "{}", JsonSerializer.Serialize(f.Command).PadRight(4097, ' ') })
        {
            using var invalid = await f.PostAsync(new StringContent(body, Encoding.UTF8, "application/json"), f.Token, route);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }
        Assert.Empty(f.Provider.References);
        await f.AssertUnsettledAsync();
    }

    [Fact]
    public async Task Settlement_contracts_remain_optional_and_do_not_advertise_operator_QR_support()
    {
        using var f = await Fixture.CreateAsync(mountSettlement: false);
        foreach (var route in new[] { SettleRoute, SettlementReceiptRoute })
        {
            using var response = await f.PostAsync(JsonContent.Create(f.Command), f.Token, route);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }
        await f.AssertUnsettledAsync();
        using var mounted = await Fixture.CreateAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/v2/workspace/snapshot");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", mounted.Token);
        using var snapshot = await mounted.Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, snapshot.StatusCode);
        using var document = JsonDocument.Parse(await snapshot.Content.ReadAsStringAsync());
        var capabilities = document.RootElement.GetProperty("capabilities");
        Assert.Contains("qr-payment", capabilities.GetProperty("unsupportedWorkflows").EnumerateArray().Select(item => item.GetString()));
        Assert.DoesNotContain(capabilities.GetProperty("actions").EnumerateArray(), item => item.GetString()!.StartsWith("payment.qr", StringComparison.Ordinal));
        Assert.Empty(mounted.Provider.References);
    }

    private static WorkSession NewShift(string id, string user) => new(id, user, user, UserRole.Administrator,
        DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, DateTimeOffset.UtcNow);

    private sealed class Fixture : IDisposable
    {
        public required string Root { get; init; }
        public required string Database { get; init; }
        public required SqliteUserStore Users { get; init; }
        public required SqliteWorkSessionStore Shifts { get; init; }
        public required SqliteOrderStore Orders { get; init; }
        public required LanSessionRegistry Registry { get; init; }
        public required MutableLicenseSource License { get; init; }
        public required QueryProvider Provider { get; init; }
        public required LanServerHost Host { get; set; }
        public required HttpClient Client { get; set; }
        public required string Token { get; set; }
        public required LanCreateQrPaymentCommand Command { get; init; }
        public required LanQrPaymentPreparation Preparation { get; init; }
        public required IReadOnlyList<CashMovement> CashBaseline { get; init; }

        public static async Task<Fixture> CreateAsync(bool mountRecovery = true, bool mountSettlement = true)
        {
            var root = Path.Combine(Path.GetTempPath(), "pos-qr-host-" + Guid.NewGuid().ToString("N"));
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
            await users.SaveManagedAsync(new UserAccount("limited", "limited", "LIMITED", "Limited", role.Id, role.Name,
                true, hasher.Hash("password"), role.Claims, true, now, now), "admin", claims);
            await users.SaveManagedAsync(new UserAccount("other", "other", "OTHER", "Other", UserRole.Administrator,
                hasher.Hash("password"), claims, true, now, now), "admin", claims);
            foreach (var user in new[] { "admin", "limited", "other" })
                await shifts.SaveAsync(NewShift(user == "admin" ? "shift" : user + "-shift", user));
            var tables = new SqliteDiningTableStore(database);
            await tables.SaveAreaAsync(new DiningArea("area", "Sảnh"));
            await tables.SaveTableAsync(new DiningTable("table", "area", "Bàn 1"));
            await new SqliteProductStore(database).SaveAsync(new Product("tea", "Trà", 20000m, "Trà"));
            var bills = new SqliteOpenBillStore(database);
            var revision = (await tables.TablesAsync()).Single().UpdatedAt!.Value.ToString("O");
            var created = await bills.CreatePlainBillAsync(new(Guid.NewGuid(), "table", revision, [new("tea", 1)]), "admin", "shift");
            var locked = await bills.LockAsync(new(Guid.NewGuid(), created.BillId!, created.Revision!.Value), "admin", "shift");
            await new SqliteSettingsStore(database).SetPaymentSettingsAsync(new PaymentSettings(QrEnabled: true,
                ProviderBankAccountId: "test-client", ProviderApiTokenReference: PayOsCredentialReferences.ApiKey,
                ProviderMerchantAccountReference: PayOsCredentialReferences.ChecksumKey));
            var orders = new SqliteOrderStore(database);
            var command = new LanCreateQrPaymentCommand(Guid.NewGuid(), created.BillId!, locked.Revision!.Value);
            var prepared = await orders.PrepareQrAsync(command, "admin", "Admin", "shift");
            Assert.Equal(LanQrPreparationOutcome.Prepared, prepared.Outcome);
            var registry = new LanSessionRegistry(users, shifts, hasher);
            // Licence seam controls denial only; business identity/receipts/observation use real SQLite.
            var license = new MutableLicenseSource(new(LicenseState.Active, now, now.AddDays(30), 30, "active",
                LicensedModules: [LicenseModules.Sales, LicenseModules.Tables]));
            var provider = new QueryProvider();
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            var host = new LanServerHost(registry, license, root, ["--lan-listen=127.0.0.1", $"--lan-port={port}"],
                workspaceSnapshots: new SqliteLanWorkspaceStore(database),
                workspaceEvents: new SqliteLanWorkspaceStore(database),
                qrRecovery: mountRecovery ? new LanQrPaymentRecovery(orders, orders, provider) : null,
                qrPayments: mountSettlement ? orders : null);
            await host.StartAsync();
            var pin = Convert.FromHexString(host.CertificateSha256!);
            var client = new HttpClient(new HttpClientHandler
            {
                UseProxy = false, AllowAutoRedirect = false,
                ServerCertificateCustomValidationCallback = (_, cert, _, _) => cert is not null &&
                    CryptographicOperations.FixedTimeEquals(SHA256.HashData(cert.RawData), pin)
            }) { BaseAddress = host.Origin, Timeout = TimeSpan.FromSeconds(15) };
            using var login = await client.PostAsJsonAsync("api/v1/login", new { username = "admin", password = "password" });
            login.EnsureSuccessStatusCode();
            var token = (await login.Content.ReadFromJsonAsync<LoginResponse>())!.Token;
            // Opening the shift creates a legitimate OpeningCash row. QR must
            // leave the entire ledger unchanged, not pretend the opened shift has none.
            var cashBaseline = (await new SqliteCashLedgerStore(database).BySessionAsync("shift")).ToArray();
            Assert.Single(cashBaseline);
            Assert.Equal(CashMovementType.OpeningCash, cashBaseline[0].Type);
            Assert.Equal(0m, cashBaseline[0].Amount);
            return new() { Root = root, Database = database, Users = users, Shifts = shifts, Orders = orders,
                Registry = registry, License = license, Provider = provider, Host = host, Client = client,
                Token = token, Command = command, Preparation = prepared.Preparation!, CashBaseline = cashBaseline };
        }

        public async Task<string> LoginAsync(string user)
        {
            using var response = await Client.PostAsJsonAsync("api/v1/login", new { username = user, password = "password" });
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<LoginResponse>())!.Token;
        }

        public async Task RestartHostAsync()
        {
            Client.Dispose();
            Host.Dispose();
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            var orders = new SqliteOrderStore(Database);
            Host = new LanServerHost(Registry, License, Root, ["--lan-listen=127.0.0.1", $"--lan-port={port}"],
                workspaceSnapshots: new SqliteLanWorkspaceStore(Database),
                qrRecovery: new LanQrPaymentRecovery(orders, orders, Provider), qrPayments: orders);
            await Host.StartAsync();
            var pin = Convert.FromHexString(Host.CertificateSha256!);
            Client = new HttpClient(new HttpClientHandler
            {
                UseProxy = false, AllowAutoRedirect = false,
                ServerCertificateCustomValidationCallback = (_, cert, _, _) => cert is not null &&
                    CryptographicOperations.FixedTimeEquals(SHA256.HashData(cert.RawData), pin)
            }) { BaseAddress = Host.Origin, Timeout = TimeSpan.FromSeconds(15) };
            Token = await LoginAsync("admin");
        }

        public async Task<LanQrSettlementResponse> AssertSettlementAsync(string route, LanCreateQrPaymentCommand command,
            string? token, HttpStatusCode status, LanQrSettlementOutcome outcome)
        {
            using var response = await PostAsync(JsonContent.Create(command), token, route);
            Assert.Equal(status, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync();
            if (route == SettlementReceiptRoute && status == HttpStatusCode.NotFound)
            {
                Assert.Equal(LanQrSettlementOutcome.Missing, outcome);
                Assert.True(string.IsNullOrWhiteSpace(body));
                return new(outcome);
            }
            using var document = JsonDocument.Parse(body);
            Assert.Equal(new[] { "billId", "billRevision", "orderCode", "outcome", "tableId", "tableRevision", "total" },
                document.RootElement.EnumerateObject().Select(property => property.Name).Order().ToArray());
            var safe = JsonSerializer.Deserialize<LanQrSettlementResponse>(body, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            Assert.Equal(outcome, safe.Outcome);
            foreach (var secret in new[] { "provider-link-secret", "provider-tx-secret", "admin", "shift", Preparation.Session.Id,
                Preparation.AttemptId, Preparation.QueryReference, "SafeMetadata", "CashierId", "WorkSessionId", "Attempts" })
                Assert.DoesNotContain(secret, body, StringComparison.OrdinalIgnoreCase);
            if (outcome is not (LanQrSettlementOutcome.Applied or LanQrSettlementOutcome.Replayed))
                Assert.Equal(new LanQrSettlementResponse(outcome), safe);
            return safe;
        }

        public async Task<HttpResponseMessage> PostAsync(HttpContent content, string? token, string route = Route)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, route) { Content = content };
            if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await Client.SendAsync(request);
        }

        public async Task AssertStatusAsync(LanCreateQrPaymentCommand command, string? token, HttpStatusCode status,
            LanQrRecoveryOutcome? outcome = null)
        {
            using var response = await PostAsync(JsonContent.Create(command), token);
            Assert.Equal(status, response.StatusCode);
            if (outcome is null) return;
            var body = await response.Content.ReadAsStringAsync();
            using var document = JsonDocument.Parse(body);
            Assert.Equal(new[] { "orderCode", "outcome", "status", "total" },
                document.RootElement.EnumerateObject().Select(p => p.Name).Order().ToArray());
            var safe = JsonSerializer.Deserialize<LanQrRecoveryResponse>(body, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            Assert.Equal(outcome, safe!.Outcome);
            if (outcome == LanQrRecoveryOutcome.Recorded) return;
            Assert.Null(safe.OrderCode);
            Assert.Null(safe.Total);
            Assert.Null(safe.Status);
        }

        public async Task AssertCashUnchangedAsync() => Assert.Equal(CashBaseline,
            await new SqliteCashLedgerStore(Database).BySessionAsync("shift"));

        public async Task AssertUnsettledAsync()
        {
            Assert.NotNull(await Orders.FindQrPreparationAsync(Command, "admin", "shift"));
            Assert.Equal(OpenBillState.PaymentInProgress, (await new SqliteOpenBillStore(Database).FindAsync(Command.BillId))!.State);
            Assert.Equal(DiningTableStatus.Occupied, (await new SqliteDiningTableStore(Database).TablesAsync()).Single().Status);
            await AssertCashUnchangedAsync();
            var db = new SQLiteAsyncConnection(Database);
            Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM orders"));
            Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM payment_sessions"));
            Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM lan_qr_preparation_commands"));
        }

        public void Dispose()
        {
            Client.Dispose();
            Host.Dispose();
            // SQLite pooled connections can keep the unique test directory open on Windows.
            try { Directory.Delete(Root, true); } catch (IOException) { }
        }
    }

    private sealed record LoginResponse(string Token);
    private sealed class MutableLicenseSource(LicenseStatus status) : ILicenseStatusSource
    {
        public LicenseStatus Status { get; set; } = status;
        public event Action? LicenseChanged { add { } remove { } }
        public Task<LicenseStatus> GetLicenseStatusAsync(CancellationToken cancellationToken = default) => Task.FromResult(Status);
    }

    private sealed class QueryProvider : IPaymentProvider
    {
        public static PaymentProviderResult Proof => new(PaymentAttemptStatus.Succeeded, "provider-link-secret", "provider-tx-secret",
            Amount: 21600m, Verification: PaymentVerificationLevel.ProviderApi);
        public string Key => "PayOS";
        public string? Fault { get; set; }
        public Func<Task>? BeforeReply { get; set; }
        public List<string> References { get; } = [];
        public Task<PaymentProviderResult> CreateAsync(PaymentProviderRequest request, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Recovery must never create a QR request");
        public Task<PaymentProviderResult> CancelAsync(string reference, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Recovery must never cancel an unknown QR");
        public async Task<PaymentProviderResult> GetStatusAsync(string reference, CancellationToken cancellationToken = default)
        {
            References.Add(reference);
            if (BeforeReply is not null) await BeforeReply();
            return Fault switch
            {
                "network" => throw new HttpRequestException("test lost reply"),
                "timeout" => throw new OperationCanceledException("test provider timeout"),
                "io" => throw new IOException("test lost body"),
                "json" => throw new JsonException("test malformed provider body"),
                "invalid-proof" => Proof with { Verification = PaymentVerificationLevel.Unverified },
                _ => Proof
            };
        }
    }
}