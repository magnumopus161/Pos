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
/// Real pinned-HTTPS coverage of the booking deposit over the LAN protocol: a booking is seated in the Server's own
/// database, the Client saves the bill that carries it, the Server prepares the session, and the deposit route applies
/// the booking's balance to that session. The Server stays the only authority throughout.
/// </summary>
public sealed class LanServerHostDepositTests
{
    private const string DraftRoute = "api/v1/bills/draft";
    private const string PrepareRoute = "api/v1/payments/session/prepare";
    private const string Route = "api/v1/payments/session/deposit";
    private const string Receipt = Route + "/receipt";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Deposit_applies_the_booking_balance_to_the_prepared_session_and_replays_exactly()
    {
        using var f = await Fixture.CreateAsync();
        Assert.Equal(50_000m, f.DepositBalance);
        // Collecting the deposit at booking time legitimately moved drawer cash; applying it must not move any more.
        var cashBefore = f.Rows("cash_movements");

        var applied = await f.DepositAsync(f.Deposit(), f.Token, HttpStatusCode.OK);

        // The session still needs 21.600 (one 20.000 line + 8% VAT), so the booking's 50.000 is capped, not consumed.
        Assert.Equal(LanCashPaymentOutcome.Applied, applied.Outcome);
        Assert.Equal(21_600m, applied.AppliedAmount);
        Assert.Equal(f.BillId, f.BillIdOf(applied.OrderCode!));
        var session = JsonSerializer.Deserialize<PaymentSession>(applied.SessionJson!, Json)!;
        var line = Assert.Single(session.Lines);
        Assert.Equal(PaymentMethod.DepositCredit, line.Method);
        Assert.Equal(f.Booking.Id, line.Reference);
        Assert.Equal(21_600m, line.Amount);
        // Nothing is sold and no drawer money moves: the bill is still locked for payment with no order, and applying
        // the deposit adds no cash movement beyond the one collecting it at booking time did.
        Assert.Equal(0, f.Rows("orders"));
        Assert.Equal(cashBefore, f.Rows("cash_movements"));
        Assert.Equal((int)OpenBillState.PaymentInProgress, f.Scalar<int>("SELECT State FROM open_bills"));

        // The exact receipt replays the same application; the session is never debited twice.
        var replay = await f.DepositAsync(f.Deposit(f.LastCommandId), f.Token, HttpStatusCode.OK);
        Assert.Equal(LanCashPaymentOutcome.Replayed, replay.Outcome);
        Assert.Equal(21_600m, replay.AppliedAmount);
        Assert.Single(JsonSerializer.Deserialize<PaymentSession>(replay.SessionJson!, Json)!.Lines);
        Assert.Equal(1, f.Rows("lan_cash_payment_commands"));

        // The receipt lookup answers the same thing, and a changed intent on that id is refused.
        var lookup = await f.DepositAsync(f.Deposit(f.LastCommandId), f.Token, HttpStatusCode.OK, receiptOnly: true);
        Assert.Equal(LanCashPaymentOutcome.Replayed, lookup.Outcome);
        var changed = await f.DepositAsync(f.Deposit(f.LastCommandId) with { ReservationId = Guid.NewGuid().ToString("N") },
            f.Token, HttpStatusCode.Conflict);
        Assert.Equal(LanCashPaymentOutcome.ChangedIntent, changed.Outcome);
        Assert.Single(JsonSerializer.Deserialize<PaymentSession>(
            (await f.DepositAsync(f.Deposit(f.LastCommandId), f.Token, HttpStatusCode.OK, receiptOnly: true)).SessionJson!, Json)!.Lines);
    }

    [Fact]
    public async Task Deposit_is_refused_without_the_deposit_permission_and_never_writes()
    {
        using var f = await Fixture.CreateAsync();
        // Only the booking-time deposit collection moved cash; the refused application must add nothing.
        var cashBefore = f.Rows("cash_movements");

        // 'limited' has sales access and an open shift but not ReservationsDeposits.
        var token = await f.LoginAsync("limited");
        var refused = await f.DepositAsync(f.Deposit(), token, HttpStatusCode.Unauthorized);

        Assert.Equal(LanCashPaymentOutcome.Invalid, refused.Outcome);
        Assert.Equal(0, f.Rows("lan_cash_payment_commands"));
        Assert.Equal(0, f.Rows("orders"));
        Assert.Equal(cashBefore, f.Rows("cash_movements"));
        Assert.Equal(0, f.SessionLines());

        // A malformed intent is refused before storage, and an anonymous caller gets nothing either.
        Assert.Equal(HttpStatusCode.BadRequest,
            (await f.PostAsync(Route, JsonContent.Create(f.Deposit() with { ReservationId = " " }), f.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await f.PostAsync(Route, JsonContent.Create(f.Deposit()), null)).StatusCode);
        Assert.Equal(0, f.Rows("lan_cash_payment_commands"));
    }

    [Fact]
    public async Task Deposit_is_refused_when_the_session_or_the_booking_moved_on()
    {
        using var f = await Fixture.CreateAsync();

        // A stale session version or a stale bill revision is a conflict, not an application.
        Assert.Equal(LanCashPaymentOutcome.Conflict,
            (await f.DepositAsync(f.Deposit() with { ExpectedSessionVersion = f.BillRevision + 5 },
                f.Token, HttpStatusCode.Conflict)).Outcome);
        Assert.Equal(LanCashPaymentOutcome.Conflict,
            (await f.DepositAsync(f.Deposit() with { ExpectedBillRevision = f.BillRevision + 5 },
                f.Token, HttpStatusCode.Conflict)).Outcome);
        // A booking id that names no booking (or one with no balance) is the caller's mistake, so it is a typed refusal
        // rather than a conflict - and nothing is written either way.
        Assert.Equal(LanCashPaymentOutcome.Invalid,
            (await f.DepositAsync(f.Deposit() with { ReservationId = Guid.NewGuid().ToString("N") },
                f.Token, HttpStatusCode.BadRequest)).Outcome);
        Assert.Equal(0, f.Rows("lan_cash_payment_commands"));
        Assert.Equal(0, f.SessionLines());
    }

    private sealed record LoginResponse(string Token);

    private sealed class Fixture : IDisposable
    {
        public required string Root { get; init; }
        public required string Database { get; init; }
        public required LanSessionRegistry Registry { get; init; }
        public required MutableLicense License { get; init; }
        public required Reservation Booking { get; init; }
        public required decimal DepositBalance { get; init; }
        public string BillId { get; private set; } = "";
        public int BillRevision { get; private set; }
        public LanPreparedCheckoutSession Session { get; private set; } = null!;
        public LanServerHost Host { get; private set; } = null!;
        public HttpClient Client { get; private set; } = null!;
        public string Token { get; private set; } = null!;
        public Guid LastCommandId { get; private set; }

        public static async Task<Fixture> CreateAsync()
        {
            var root = Path.Combine(Path.GetTempPath(), "pos-deposit-host-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            var database = Path.Combine(root, "pos.db3");
            var users = new SqliteUserStore(database);
            var shifts = new SqliteWorkSessionStore(database);
            var hasher = new Pbkdf2PasswordHasher();
            var now = DateTimeOffset.UtcNow;
            var claims = PermissionClaimCatalog.EveryPermission;
            Assert.True(await users.TryCreateFirstAsync(new UserAccount("admin", "admin", "ADMIN", "Admin",
                UserRole.Administrator, hasher.Hash("password"), claims, true, now, now)));
            // Sales access and checkout, but NOT the reservation-deposit permission.
            var role = new RoleRecord("cashier", "Cashier", "CASHIER", "test", true,
                new HashSet<PosPermission> { PosPermission.SalesAccess, PosPermission.SalesCheckout }, now, now);
            Assert.True((await ((IRoleStore)users).SaveManagedAsync(role, "admin", claims, confirmAccessReduction: true)).Success);
            Assert.True((await users.SaveManagedAsync(new UserAccount("limited", "limited", "LIMITED", "Limited", role.Id, role.Name,
                true, hasher.Hash("password"), role.Claims, true, now, now), "admin", claims)).Success);
            await shifts.SaveAsync(new WorkSession("shift", "admin", "Admin", UserRole.Administrator,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, now));
            await shifts.SaveAsync(new WorkSession("limited-shift", "limited", "Limited", UserRole.Cashier,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, now));
            await new SqliteProductStore(database).SaveAsync(new("tea", "Tea", 20_000m, "Drinks"));
            await new SqliteSettingsStore(database).SetVatRateAsync(0.08m);
            var tables = new SqliteDiningTableStore(database);
            await tables.SaveAreaAsync(new("area", "Area"));
            await tables.SaveTableAsync(new("table", "area", "Table"));
            var table = (await tables.TablesAsync()).Single();
            var area = (await tables.AreasAsync()).Single();

            // A real booking with a cash deposit, seated at the table the same way the reservations page seats it.
            var bookings = new SqliteReservationStore(database);
            var startsAt = now.AddHours(1);
            var booking = Reservation.Create(ReservationKind.Booking, startsAt, startsAt.AddHours(2), 2,
                "Khách E2E", "0900000000", ReservationSource.Phone);
            await bookings.SaveAsync(booking, "admin", false, "");
            await bookings.RecordDepositAsync(DepositEntryType.Received,
                new(booking.Id, 50_000m, DepositTenderMethod.Cash, "seed-" + booking.Id), "admin", "Admin", "shift");
            await bookings.TransitionAsync(new(booking.Id, ReservationStatus.Confirmed), "admin");
            await bookings.TransitionAsync(new(booking.Id, ReservationStatus.Arrived), "admin");
            var seated = await bookings.TransitionAsync(new(booking.Id, ReservationStatus.Seated,
                TableId: table.Id, TableName: table.Name, AreaId: area.Id, AreaName: area.Name, OrderCode: "ORD-BOOK-1"), "admin");
            Assert.Equal(ReservationStatus.Seated, seated.Status);

            var f = new Fixture
            {
                Root = root, Database = database, Registry = new(users, shifts, hasher),
                License = new(new(LicenseState.Active, now, now.AddDays(30), 30, "active",
                    LicensedModules: [LicenseModules.Sales, LicenseModules.Tables])),
                Booking = seated, DepositBalance = await bookings.DepositBalanceAsync(booking.Id)
            };
            await f.StartAsync();
            return f;
        }

        private async Task StartAsync()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            var orders = new SqliteOrderStore(Database);
            var bills = new SqliteOpenBillStore(Database);
            Host = new(Registry, License, Root, ["--lan-listen=127.0.0.1", $"--lan-port={port}"],
                draftBills: bills, checkoutPreparation: bills, preparedDeposit: orders);
            await Host.StartAsync();
            var pin = Convert.FromHexString(Host.CertificateSha256!);
            Client = new(new HttpClientHandler
            {
                UseProxy = false, AllowAutoRedirect = false,
                ServerCertificateCustomValidationCallback = (_, cert, _, _) =>
                    cert is not null && CryptographicOperations.FixedTimeEquals(SHA256.HashData(cert.RawData), pin)
            }) { BaseAddress = Host.Origin, Timeout = TimeSpan.FromSeconds(20) };
            Token = await LoginAsync("admin");

            // The Client saves the bill that carries the booking, exactly as the shared save path does.
            var table = new SQLiteConnection(Database);
            var revision = table.ExecuteScalar<string>("SELECT UpdatedAt FROM dining_tables WHERE Id = 'table'");
            using var draft = await PostAsync(DraftRoute, JsonContent.Create(new LanSaveDraftBillCommand(
                Guid.NewGuid(), [new("tea", 1, [], "")], "table", revision, Guid.ParseExact(Booking.Id, "N"))), Token);
            Assert.Equal(HttpStatusCode.OK, draft.StatusCode);
            var saved = (await draft.Content.ReadFromJsonAsync<LanDraftBillResult>(Json))!;
            Assert.Equal(LanDraftBillOutcome.Applied, saved.Outcome);
            Assert.Equal("ORD-BOOK-1", saved.OrderCode);
            // Saving the bill advanced the table revision, so the prepare must use the current one.
            revision = table.ExecuteScalar<string>("SELECT UpdatedAt FROM dining_tables WHERE Id = 'table'");

            using var prepared = await PostAsync(PrepareRoute, JsonContent.Create(
                new LanPrepareCheckoutCommand(Guid.NewGuid(), saved.BillId!, saved.Revision!.Value, "table", revision)), Token);
            Assert.Equal(HttpStatusCode.OK, prepared.StatusCode);
            var result = (await prepared.Content.ReadFromJsonAsync<LanCheckoutPreparationResult>(Json))!;
            Assert.Equal(LanCheckoutPreparationOutcome.Applied, result.Outcome);
            Assert.Equal(21_600m, result.Session!.Total);
            Session = result.Session!;
            BillId = saved.BillId!;
            BillRevision = result.BillRevision!.Value;
        }

        public LanApplyDepositCommand Deposit(Guid? commandId = null) =>
            new(commandId ?? Guid.NewGuid(), BillId, BillRevision, Session.Id, Session.Version, Booking.Id);

        public async Task<LanApplyDepositResult> DepositAsync(LanApplyDepositCommand command, string? token,
            HttpStatusCode expected, bool receiptOnly = false)
        {
            LastCommandId = command.CommandId;
            using var response = await PostAsync(receiptOnly ? Receipt : Route, JsonContent.Create(command), token);
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode == expected, $"expected {expected} but was {response.StatusCode}: {body}");
            return string.IsNullOrWhiteSpace(body)
                ? new(LanCashPaymentOutcome.Invalid, null, null, 0m, null)
                : JsonSerializer.Deserialize<LanApplyDepositResult>(body, Json)!;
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
            // A refused request can leave a table that was never created.
            return db.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name = ?", table) == 0
                ? 0 : db.ExecuteScalar<int>($"SELECT COUNT(*) FROM {table}");
        }
        public T Scalar<T>(string sql) => new SQLiteConnection(Database).ExecuteScalar<T>(sql);
        public int SessionLines()
        {
            var json = new SQLiteConnection(Database).ExecuteScalar<string>("SELECT SessionJson FROM payment_sessions LIMIT 1");
            return string.IsNullOrEmpty(json) ? 0
                : JsonSerializer.Deserialize<PaymentSession>(json, Json)!.Lines.Count;
        }
        public string BillIdOf(string orderCode) =>
            new SQLiteConnection(Database).ExecuteScalar<string>("SELECT Id FROM open_bills WHERE OrderCode = ?", orderCode);

        public void Dispose()
        {
            Client?.Dispose();
            Host?.Dispose();
            try { Directory.Delete(Root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}

/// <summary>Licence status the fixture can flip, mirroring the other host fixtures.</summary>
internal sealed class MutableLicense(LicenseStatus status) : ILicenseStatusSource
{
    public bool Throw { get; set; }
    public LicenseStatus Status { get; set; } = status;
    public event Action? LicenseChanged { add { } remove { } }
    public Task<LicenseStatus> GetLicenseStatusAsync(CancellationToken cancellationToken = default) =>
        Throw ? throw new IOException("private licence outage") : Task.FromResult(Status);
}