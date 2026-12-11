using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using Pos.Uno.Presentation;
using Pos.Uno.Services;
using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.Uno.Tests.Migrated;

/// <summary>
/// Real pinned-HTTPS coverage of the session QR over the LAN protocol: the Client states how much cash the customer
/// pays, and the Server derives the QR part from the session it prepared, persists the intent and records the
/// provider's answer exactly once.
/// </summary>
public sealed class LanServerHostSessionQrTests
{
    private const string DraftRoute = "api/v1/bills/draft";
    private const string PrepareRoute = "api/v1/payments/session/prepare";
    private const string Route = "api/v1/payments/qr/session";
    private const string Receipt = Route + "/receipt";
    private const string SettleRoute = Route + "/settle";
    private const string SettleReceipt = SettleRoute + "/receipt";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task The_server_derives_the_qr_and_records_it_once_with_a_receipt_for_recovery()
    {
        using var f = await Fixture.CreateAsync();

        var created = await f.QrAsync(f.Command(), f.Token, HttpStatusCode.OK);

        Assert.Equal(LanQrRecoveryOutcome.Recorded, created.Outcome);
        Assert.Equal("000201...vietqr", created.Payload);
        var qrLine = Assert.Single(created.Session!.Lines);
        Assert.Equal(PaymentMethod.QrTransfer, qrLine.Method);
        Assert.Equal(21_600m, qrLine.Amount);
        Assert.Equal("PAYOS-E2E-1", Assert.Single(qrLine.Attempts).ProviderReference);
        Assert.Equal(1, f.Provider.Creates);

        // The receipt reconciles a lost reply without asking the provider again, and the replay answers the same.
        var receipt = await f.QrAsync(f.Command(f.LastCommandId), f.Token, HttpStatusCode.OK, receiptOnly: true);
        Assert.Equal(LanQrRecoveryOutcome.Recorded, receipt.Outcome);
        Assert.Equal("000201...vietqr", receipt.Payload);
        var replay = await f.QrAsync(f.Command(f.LastCommandId), f.Token, HttpStatusCode.OK);
        Assert.Equal(LanQrRecoveryOutcome.Recorded, replay.Outcome);
        Assert.Equal(1, f.Provider.Creates);
    }

    [Fact]
    public async Task The_route_guards_permission_shape_and_provider_failure_without_ever_faking_a_qr()
    {
        using var f = await Fixture.CreateAsync();

        // Anonymous and an actor without checkout rights are refused before any intent exists.
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.PostAsync(Route, JsonContent.Create(f.Command()), null)).StatusCode);
        var limited = await f.LoginAsync("limited");
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await f.PostAsync(Route, JsonContent.Create(f.Command()), limited)).StatusCode);
        // A malformed intent (blank booking of fields) is refused before storage.
        Assert.Equal(HttpStatusCode.BadRequest,
            (await f.PostAsync(Route, JsonContent.Create(f.Command() with { SessionId = "nope" }), f.Token)).StatusCode);
        Assert.Equal(0, f.Rows("lan_session_qr_commands"));

        // A provider outage is UNRESOLVED: 503, no payload, and the receipt must not claim a QR exists.
        f.Provider.Fail = true;
        var failed = await f.QrAsync(f.Command(), f.Token, HttpStatusCode.ServiceUnavailable);
        Assert.Equal(LanQrRecoveryOutcome.Unknown, failed.Outcome);
        Assert.Equal(0, f.Rows("lan_cash_payment_commands"));
        Assert.Equal(1, f.Provider.Creates);
        Assert.Equal(HttpStatusCode.NotFound,
            (await f.PostAsync(Receipt, JsonContent.Create(f.Command(f.LastCommandId)), f.Token)).StatusCode);

        // The Server's own split setting decides whether a cash part is allowed at all.
        var splitOff = await f.QrAsync(f.Command() with { CashPart = 1_000m }, f.Token, HttpStatusCode.Conflict);
        Assert.Equal(LanQrRecoveryOutcome.Conflict, splitOff.Outcome);
        Assert.Equal(1, f.Provider.Creates);
    }

    [Fact]
    public async Task The_server_settles_a_provider_confirmed_qr_and_answers_a_replay_from_its_receipt()
    {
        using var f = await Fixture.CreateAsync();
        var created = await f.QrAsync(f.Command(), f.Token, HttpStatusCode.OK);
        Assert.Equal(LanQrRecoveryOutcome.Recorded, created.Outcome);

        var settled = await f.SettleAsync(f.SettleCommand(), f.Token, HttpStatusCode.OK);

        Assert.Equal(LanQrRecoveryOutcome.Recorded, settled.Outcome);
        Assert.Equal(PaymentSessionStatus.Paid, settled.Session!.Status);
        Assert.Equal(1, f.Rows("orders"));
        Assert.Equal(1, f.Provider.StatusQueries);
        // The receipt answers a replay without a second order and without asking the provider again.
        var receipt = await f.SettleAsync(f.SettleCommand(f.LastCommandId), f.Token, HttpStatusCode.OK, receiptOnly: true);
        Assert.Equal(LanQrRecoveryOutcome.Recorded, receipt.Outcome);
        var replay = await f.SettleAsync(f.SettleCommand(f.LastCommandId), f.Token, HttpStatusCode.OK);
        Assert.Equal(LanQrRecoveryOutcome.Recorded, replay.Outcome);
        Assert.Equal(1, f.Rows("orders"));
        Assert.Equal(1, f.Provider.StatusQueries);

        // An unreachable provider leaves the settlement unresolved and commits nothing.
        using var q = await Fixture.CreateAsync();
        await q.QrAsync(q.Command(), q.Token, HttpStatusCode.OK);
        q.Provider.Status = PaymentAttemptStatus.Succeeded;
        q.Provider.FailStatus = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable,
            (await q.PostAsync(SettleRoute, JsonContent.Create(q.SettleCommand()), q.Token)).StatusCode);
        Assert.Equal(0, q.Rows("orders"));
    }
    [Fact]
    public async Task Live_status_authorizes_and_observes_payment_without_order_or_cash_audit_and_receipt_is_read_only()
    {
        using var f = await Fixture.CreateAsync();
        // Baseline before any provider observation: the fixture's own shift-opening rows are not this test's effect.
        var cashBefore = f.Rows("cash_movements");
        var created = await f.QrAsync(f.Command(), f.Token, HttpStatusCode.OK);
        var command = new LanSessionQrStatusCommand(Guid.NewGuid(), f.BillId, f.BillRevision,
            f.SessionId, created.Session!.Version);
        const string statusRoute = Route + "/status";
        const string statusReceipt = statusRoute + "/receipt";
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await f.PostAsync(statusRoute, JsonContent.Create(command), null)).StatusCode);
        var limited = await f.LoginAsync("limited");
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await f.PostAsync(statusRoute, JsonContent.Create(command), limited)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await f.PostAsync(statusRoute, JsonContent.Create(command with { SessionId = "bad" }), f.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await f.PostAsync(statusRoute,
            JsonContent.Create(command with { ExpectedSessionVersion = command.ExpectedSessionVersion + 1 }), f.Token)).StatusCode);
        Assert.Equal(0, f.Provider.StatusQueries);
        f.Provider.FailStatus = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable,
            (await f.PostAsync(statusRoute, JsonContent.Create(command), f.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await f.PostAsync(statusReceipt, JsonContent.Create(command), f.Token)).StatusCode);
        Assert.Equal(1, f.Provider.StatusQueries);
        f.Provider.FailStatus = false;
        using var observed = await f.PostAsync(statusRoute, JsonContent.Create(command), f.Token);
        Assert.Equal(HttpStatusCode.OK, observed.StatusCode);
        var result = await observed.Content.ReadFromJsonAsync<LanSessionQrResult>(Json);
        Assert.Equal(PaymentSessionStatus.Paid, result!.Session!.Status);
        // Orders must not appear from an observation, and the observation must not move cash. The fixture's own two
        // work sessions legitimately write their `cash-opening:<shift>` movement rows, so cash is compared to the
        // baseline taken before the refresh instead of to an absolute zero.
        Assert.Equal(0, f.Rows("orders"));
        Assert.Equal(cashBefore, f.Rows("cash_movements"));
        Assert.Equal(1, f.Provider.Creates);
        var queries = f.Provider.StatusQueries;
        Assert.Equal(HttpStatusCode.OK, (await f.PostAsync(statusReceipt, JsonContent.Create(command), f.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await f.PostAsync(statusRoute, JsonContent.Create(command), f.Token)).StatusCode);
        Assert.Equal(queries, f.Provider.StatusQueries);
        Assert.Equal(0, f.Rows("orders"));
    }

    private sealed record LoginResponse(string Token);

    [Fact]
    public async Task The_prepare_response_claims_the_operations_the_server_can_actually_perform()
    {
        using var f = await Fixture.CreateAsync();
        // The fixture mounts a QR adapter, so the claim must say so; the default card mode is INDEPENDENT (operator
        // confirms on the terminal), which needs no adapter - so the card operation is claimable while the derived
        // "integrated EDC available" the Client shows stays false because the mode is not integrated.
        Assert.True(f.Caps!.CanCreateQr, "a Server with a mounted QR adapter must claim the dynamic QR");
        Assert.True(f.Caps.CanComplete, "the Server can commit the order");
        Assert.True(f.Caps.CanAdvanceCard, "independent card confirmation needs no adapter");
        Assert.Equal(EdcMode.Independent, f.Caps.CardMode);
    }
    private sealed class SyntheticQrProvider : IPaymentProvider
    {
        public string Key => "PayOS"; // the Server refuses any other key, including a synthetic one
        public int Creates { get; private set; }
        public bool Fail { get; set; }
        public Task<PaymentProviderResult> CreateAsync(PaymentProviderRequest request, CancellationToken cancellationToken = default)
        {
            Creates++;
            if (Fail) return Task.FromException<PaymentProviderResult>(new HttpRequestException("provider down"));
            return Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Pending, "PAYOS-E2E-1", "TXN-1",
                "000201...vietqr", DateTimeOffset.Now.AddMinutes(15)));
        }
        public int StatusQueries { get; private set; }
        public bool FailStatus { get; set; }
        public PaymentAttemptStatus Status { get; set; } = PaymentAttemptStatus.Succeeded;
        public Task<PaymentProviderResult> GetStatusAsync(string providerReference, CancellationToken cancellationToken = default)
        {
            StatusQueries++;
            if (FailStatus) return Task.FromException<PaymentProviderResult>(new HttpRequestException("provider down"));
            // The domain refuses to fund on an unverified answer, so the provider must bring evidence.
            return Task.FromResult(new PaymentProviderResult(Status, providerReference, "TXN-1", "", null,
                Amount: 21_600m, Verification: PaymentVerificationLevel.ProviderApi));
        }
        public Task<PaymentProviderResult> CancelAsync(string providerReference, CancellationToken cancellationToken = default) =>
            Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Cancelled, providerReference));
    }

    private sealed class Fixture : IDisposable
    {
        public required string Root { get; init; }
        public required string Database { get; init; }
        public required SyntheticQrProvider Provider { get; init; }
        public string BillId { get; private set; } = "";
        public string SessionId { get; private set; } = "";
        public int SessionVersion { get; private set; }
        public int BillRevision { get; private set; }
        public Guid LastCommandId { get; private set; }
        /// <summary>The capabilities the Server reported for the LIVE prepare (not the frozen receipt).</summary>
        public LanCheckoutCapabilities? Caps { get; private set; }
        public LanServerHost Host { get; private set; } = null!;
        public HttpClient Client { get; private set; } = null!;
        public string Token { get; private set; } = null!;

        public static async Task<Fixture> CreateAsync()
        {
            var root = Path.Combine(Path.GetTempPath(), "pos-session-qr-host-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            var database = Path.Combine(root, "pos.db3");
            var users = new SqliteUserStore(database);
            var hasher = new Pbkdf2PasswordHasher();
            var now = DateTimeOffset.UtcNow;
            var claims = PermissionClaimCatalog.EveryPermission;
            Assert.True(await users.TryCreateFirstAsync(new UserAccount("admin", "admin", "ADMIN", "Admin",
                UserRole.Administrator, hasher.Hash("password"), claims, true, now, now)));
            // Sales access but no checkout right: the QR route must refuse it.
            var role = new RoleRecord("sales", "Sales", "SALES", "test", true,
                new HashSet<PosPermission> { PosPermission.SalesAccess }, now, now);
            Assert.True((await ((IRoleStore)users).SaveManagedAsync(role, "admin", claims, confirmAccessReduction: true)).Success);
            Assert.True((await users.SaveManagedAsync(new UserAccount("limited", "limited", "LIMITED", "Limited",
                role.Id, role.Name, true, hasher.Hash("password"), role.Claims, true, now, now), "admin", claims)).Success);
            var shifts = new SqliteWorkSessionStore(database);
            await shifts.SaveAsync(new WorkSession("shift", "admin", "Admin", UserRole.Administrator,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, now));
            await shifts.SaveAsync(new WorkSession("limited-shift", "limited", "Limited", UserRole.Cashier,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, now));
            await new SqliteProductStore(database).SaveAsync(new("tea", "Tea", 20_000m, "Drinks"));
            await new SqliteSettingsStore(database).SetVatRateAsync(0.08m);
            // QR on, split OFF on purpose: the route must refuse a cash part until the Server allows it.
            await new SqliteSettingsStore(database).SetPaymentSettingsAsync(new PaymentSettings(QrEnabled: true,
                SplitCashQrEnabled: false, ProviderBankAccountId: "test-client",
                ProviderApiTokenReference: PayOsCredentialReferences.ApiKey,
                ProviderMerchantAccountReference: PayOsCredentialReferences.ChecksumKey));

            var provider = new SyntheticQrProvider();
            var bills = new SqliteOpenBillStore(database);
            var orders = new SqliteOrderStore(database);
            var f = new Fixture
            {
                Root = root, Database = database, Provider = provider,
                Host = new(new LanSessionRegistry(users, shifts, hasher),
                    new MutableLicense(new(LicenseState.Active, now, now.AddDays(30), 30, "active",
                        LicensedModules: [LicenseModules.Sales, LicenseModules.Tables])),
                    root, ["--lan-listen=127.0.0.1", "--lan-port=" + FreePort()],
                    draftBills: bills, checkoutPreparation: bills,
                    sessionQr: new LanSessionQrCreation(orders, provider),
                    sessionQrSettlement: new LanSessionQrSettlement(orders, provider))
            };
            await f.StartAsync();
            return f;
        }

        private static int FreePort()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        private async Task StartAsync()
        {
            await Host.StartAsync();
            var pin = Convert.FromHexString(Host.CertificateSha256!);
            Client = new(new HttpClientHandler
            {
                UseProxy = false, AllowAutoRedirect = false,
                ServerCertificateCustomValidationCallback = (_, cert, _, _) =>
                    cert is not null && CryptographicOperations.FixedTimeEquals(SHA256.HashData(cert.RawData), pin)
            }) { BaseAddress = Host.Origin, Timeout = TimeSpan.FromSeconds(20) };
            Token = await LoginAsync("admin");

            using var draft = await PostAsync(DraftRoute, JsonContent.Create(
                new LanSaveDraftBillCommand(Guid.NewGuid(), [new("tea", 1, [], "")])), Token);
            var saved = JsonSerializer.Deserialize<LanDraftBillResult>(await draft.Content.ReadAsStringAsync(), Json)!;
            Assert.Equal(LanDraftBillOutcome.Applied, saved.Outcome);
            using var prepared = await PostAsync(PrepareRoute, JsonContent.Create(
                new LanPrepareCheckoutCommand(Guid.NewGuid(), saved.BillId!, saved.Revision!.Value)), Token);
            var session = JsonSerializer.Deserialize<LanCheckoutPreparationResult>(
                await prepared.Content.ReadAsStringAsync(), Json)!;
            Assert.Equal(LanCheckoutPreparationOutcome.Applied, session.Outcome);
            BillId = saved.BillId!;
            Caps = session.Capabilities;
            BillRevision = session.BillRevision!.Value;
            SessionId = session.Session!.Id;
            SessionVersion = session.Session.Version;
            Assert.Equal(21_600m, session.Session.Total);
        }

        public LanCreateSessionQrCommand Command(Guid? commandId = null) =>
            new(commandId ?? Guid.NewGuid(), BillId, BillRevision, SessionId, SessionVersion, 0m);

        public LanSettleSessionQrCommand SettleCommand(Guid? commandId = null) =>
            new(commandId ?? Guid.NewGuid(), BillId, BillRevision, SessionId, SessionVersion + 1);

        public async Task<LanSessionQrResult> SettleAsync(LanSettleSessionQrCommand command, string? token,
            HttpStatusCode expected, bool receiptOnly = false)
        {
            LastCommandId = command.CommandId;
            using var response = await PostAsync(receiptOnly ? SettleReceipt : SettleRoute, JsonContent.Create(command), token);
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode == expected, $"expected {expected} but was {response.StatusCode}: {body}");
            return string.IsNullOrWhiteSpace(body) ? new(LanQrRecoveryOutcome.Unknown)
                : JsonSerializer.Deserialize<LanSessionQrResult>(body, Json)!;
        }
        public async Task<LanSessionQrResult> QrAsync(LanCreateSessionQrCommand command, string? token,
            HttpStatusCode expected, bool receiptOnly = false)
        {
            LastCommandId = command.CommandId;
            using var response = await PostAsync(receiptOnly ? Receipt : Route, JsonContent.Create(command), token);
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode == expected, $"expected {expected} but was {response.StatusCode}: {body}");
            return string.IsNullOrWhiteSpace(body) ? new(LanQrRecoveryOutcome.Unknown)
                : JsonSerializer.Deserialize<LanSessionQrResult>(body, Json)!;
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

        public int Rows(string table)
        {
            var db = new SQLiteConnection(Database);
            return db.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name = ?", table) == 0
                ? 0 : db.ExecuteScalar<int>($"SELECT COUNT(*) FROM {table}");
        }

        public void Dispose()
        {
            Client?.Dispose();
            Host?.Dispose();
            try { Directory.Delete(Root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}