using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Pos.Uno.Presentation;
using Pos.Uno.Services;
using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.Uno.Tests.Migrated;

/// <summary>
/// Real pinned-HTTPS coverage of POST /api/v1/payments/session/settle (+ /receipt) over a session created by the
/// existing /payments/session/prepare route.
/// </summary>
public sealed class LanServerHostPreparedSettlementTests
{
    private const string PrepareRoute = "api/v1/payments/session/prepare";
    private const string Route = "api/v1/payments/session/settle";
    private const string Receipt = Route + "/receipt";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Theory]
    [InlineData("anonymous")]
    [InlineData("revoked")]
    [InlineData("inactive")]
    [InlineData("permission")]
    public async Task Fresh_bearer_permission_guards_cover_settle_and_receipt(string denial)
    {
        using var f = await Fixture.CreateAsync();
        string? token = f.Token;
        if (denial == "anonymous") token = null;
        if (denial == "revoked") f.Registry.Revoke(token);
        if (denial == "inactive") await f.Users.SaveAsync((await ((IUserStore)f.Users).FindByIdAsync("admin"))! with { IsActive = false });
        if (denial == "permission") token = await f.LoginAsync("limited");
        foreach (var route in new[] { Route, Receipt })
            await f.AssertStatusAsync(route, f.Cash(), HttpStatusCode.Unauthorized, token);
        await f.AssertUntouchedAsync();
    }

    [Fact]
    public async Task Fresh_shift_fails_closed_even_for_takeaway()
    {
        using var f = await Fixture.CreateAsync();
        await f.Shifts.MarkClosedAsync("shift", DateTimeOffset.UtcNow, "admin");
        foreach (var route in new[] { Route, Receipt })
            await f.AssertStatusAsync(route, f.Cash(), HttpStatusCode.Forbidden, f.Token);
        await f.AssertUntouchedAsync();
    }

    // Licence enforcement removed (owner decision 2026-10-26): expired or tier-limited licences never deny
    // settlement; the command still commits exactly once and the receipt replays it.
    [Theory]
    [InlineData("expired")]
    [InlineData("sales")]
    [InlineData("tables")]
    public async Task Licence_state_never_denies_settlement_or_receipt(string licence)
    {
        using var f = await Fixture.CreateAsync();
        if (licence == "expired") f.License.Status = f.License.Status with { State = LicenseState.Expired };
        if (licence is "sales" or "tables") f.License.Status = f.License.Status with
        {
            LicensedModules = licence == "sales" ? [LicenseModules.Tables] : [LicenseModules.Sales],
            LastPaidOrderReference = "test-subscription", Perpetual = false
        };
        var command = f.Cash();
        var result = await f.ResultAsync(Route, command);
        Assert.Equal(LanCashPaymentOutcome.Applied, result.Outcome);
        Assert.Equal(result with { Outcome = LanCashPaymentOutcome.Replayed }, await f.ResultAsync(Receipt, command));
        Assert.Equal(LanCashPaymentOutcome.Replayed, (await f.ResultAsync(Route, command)).Outcome);
    }

    [Theory]
    [InlineData("missing", HttpStatusCode.NotImplemented)]
    [InlineData("store", HttpStatusCode.ServiceUnavailable)]
    public async Task Optional_missing_and_outage_are_unresolved_retryable_and_leak_nothing(string fault, HttpStatusCode expected)
    {
        using var f = await Fixture.CreateAsync(fault);
        var command = f.Cash();
        foreach (var route in new[] { Route, Receipt })
        {
            using var response = await f.PostAsync(route, JsonContent.Create(command), f.Token);
            Assert.Equal(expected, response.StatusCode);
            Assert.Equal("", await response.Content.ReadAsStringAsync());
        }
        // Validation still precedes the absent-store decision, so a malformed body is a plain 400.
        if (fault == "missing") await f.AssertStatusAsync(Route, command with { CommandId = Guid.Empty }, HttpStatusCode.BadRequest, f.Token);
        await f.AssertUntouchedAsync();
        f.License.Throw = false;
        await f.RestartAsync();
        Assert.Equal(LanCashPaymentOutcome.Applied, (await f.ResultAsync(Route, command)).Outcome);
    }

    [Fact]
    public async Task A_licence_read_outage_no_longer_affects_settlement()
    {
        // Licence enforcement was removed: an unreadable distribution/licence state must never make a payment
        // request fail or become unavailable. (It used to be a retryable 503.)
        using var f = await Fixture.CreateAsync("license");
        var command = f.Cash();
        using (var response = await f.PostAsync(Route, JsonContent.Create(command), f.Token))
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(LanCashPaymentOutcome.Replayed, (await f.ResultAsync(Route, command)).Outcome); // committed exactly once
    }

    [Fact]
    public async Task Prepare_then_settle_cash_with_change_end_to_end_over_https()
    {
        using var f = await Fixture.CreateAsync();
        // Receipt is unresolved (404), not inferred, before anything is settled.
        var command = f.Cash(f.Total + 30_000m);
        await f.AssertStatusAsync(Receipt, command, HttpStatusCode.NotFound, f.Token);
        await f.AssertUntouchedAsync();

        var result = await f.ResultAsync(Route, command);
        Assert.Equal(LanCashPaymentOutcome.Applied, result.Outcome);
        Assert.Equal(f.Total, result.Total);
        Assert.Equal(f.Total + 30_000m, result.Tendered);
        Assert.Equal(30_000m, result.Change);
        Assert.Equal(f.Prepared.Session!.Id, result.PaymentSessionId); // THAT stored session
        Assert.Equal(f.Prepared.OrderCode, result.OrderCode);
        Assert.Equal(f.Prepared.BillRevision + 1, result.BillRevision);
        Assert.NotNull(result.PaidAt);

        var session = (await f.Orders.FindPaymentSessionAsync(result.OrderCode!))!;
        Assert.Equal(PaymentSessionStatus.Paid, session.Status);
        Assert.Equal(f.Prepared.Session.Version + 1, session.Version);
        Assert.Equal("admin", session.CashierId);
        Assert.Equal("shift", session.WorkSessionId);
        var line = Assert.Single(session.Lines);
        Assert.Equal(PaymentMethod.Cash, line.Method);
        Assert.Equal(f.Total, line.Amount);
        Assert.Equal(OpenBillState.Paid, (await f.Store.FindAsync(f.PrepareCommand.BillId))!.State);
        Assert.Equal(1, f.Rows("orders"));
        Assert.Equal(1, f.Rows("payment_sessions"));
        Assert.Equal(1, f.Rows("lan_cash_payment_commands"));
        var ledger = await new SqliteCashLedgerStore(f.Database).BySessionAsync("shift");
        Assert.Single(ledger, m => m.Type == CashMovementType.CashSale && m.Amount == f.Total + 30_000m);
        Assert.Single(ledger, m => m.Type == CashMovementType.Change && m.Amount == 30_000m);

        // Exact receipt now resolves with the same projection; a replay is immutable and creates nothing.
        var replay = result with { Outcome = LanCashPaymentOutcome.Replayed };
        Assert.Equal(replay, await f.ResultAsync(Receipt, command));
        Assert.Equal(replay, await f.ResultAsync(Route, command));
        Assert.Equal(1, f.Rows("orders"));
        Assert.Equal(1, f.Rows("lan_cash_payment_commands"));
        Assert.Equal(2, ledger.Count(m => m.Type is CashMovementType.CashSale or CashMovementType.Change));
    }

    [Fact]
    public async Task Prepare_then_settle_split_cash_and_independent_edc_end_to_end_over_https()
    {
        using var f = await Fixture.CreateAsync();
        var command = f.Edc(cash: 8_000m, tendered: 10_000m, reference: "EDC-777");
        var result = await f.ResultAsync(Route, command);
        Assert.Equal(LanCashPaymentOutcome.Applied, result.Outcome);
        Assert.Equal(f.Total, result.Total);
        Assert.Equal(10_000m, result.Tendered);
        Assert.Equal(2_000m, result.Change);
        Assert.Equal(f.Prepared.Session!.Id, result.PaymentSessionId);

        var session = (await f.Orders.FindPaymentSessionAsync(result.OrderCode!))!;
        Assert.Equal(PaymentSessionStatus.Paid, session.Status);
        Assert.Equal(2, session.Lines.Count);
        Assert.Equal(8_000m, Assert.Single(session.Lines, l => l.Method == PaymentMethod.Cash).Amount);
        Assert.Equal(f.Total - 8_000m, Assert.Single(session.Lines, l => l.Method == PaymentMethod.Card).Amount);
        Assert.Equal(1, f.Rows("orders"));
        Assert.Equal(OpenBillState.Paid, (await f.Store.FindAsync(f.PrepareCommand.BillId))!.State);
        Assert.Equal(result with { Outcome = LanCashPaymentOutcome.Replayed }, await f.ResultAsync(Receipt, command));
    }

    [Fact]
    public async Task Card_only_independent_edc_requires_operator_confirmation_and_reference()
    {
        using var f = await Fixture.CreateAsync();
        var card = new LanCheckoutTender(0m, 0m, f.Total, "EDC-1");
        foreach (var invalid in new[]
        {
            f.Command(card),                                              // not confirmed
            f.Command(card with { CardReference = null }) with { ConfirmedIndependentEdc = true },
            f.Command(card with { CardReference = "  " }) with { ConfirmedIndependentEdc = true },
        }) await f.AssertStatusAsync(Route, invalid, HttpStatusCode.BadRequest, f.Token);
        await f.AssertUntouchedAsync();

        var applied = await f.ResultAsync(Route, f.Command(card) with { ConfirmedIndependentEdc = true });
        Assert.Equal(LanCashPaymentOutcome.Applied, applied.Outcome);
        Assert.Equal(0m, applied.Change);
        var session = (await f.Orders.FindPaymentSessionAsync(applied.OrderCode!))!;
        Assert.Equal(PaymentMethod.Card, Assert.Single(session.Lines).Method);
    }

    [Fact]
    public async Task Committed_but_unavailable_reply_recovers_by_exact_receipt_without_a_second_payment()
    {
        using var f = await Fixture.CreateAsync("lost-reply");
        var command = f.Cash(f.Total + 4_000m);
        await f.AssertStatusAsync(Route, command, HttpStatusCode.ServiceUnavailable, f.Token);
        using (var unavailable = await f.PostAsync(Route, JsonContent.Create(command), f.Token))
            Assert.Equal("", await unavailable.Content.ReadAsStringAsync());
        // The store really committed; the client only lost the reply.
        Assert.Equal(OpenBillState.Paid, (await f.Store.FindAsync(f.PrepareCommand.BillId))!.State);
        var receipt = await f.ResultAsync(Receipt, command);
        Assert.Equal(LanCashPaymentOutcome.Replayed, receipt.Outcome);
        Assert.Equal(4_000m, receipt.Change);
        // Receipt of a different intent stays unresolved.
        await f.AssertStatusAsync(Receipt, command with { CommandId = Guid.NewGuid() }, HttpStatusCode.NotFound, f.Token);

        await f.RestartAsync();
        Assert.Equal(receipt, await f.ResultAsync(Receipt, command));
        Assert.Equal(receipt, await f.ResultAsync(Route, command));
        Assert.Equal(1, f.Rows("orders"));
        Assert.Equal(1, f.Rows("lan_cash_payment_commands"));
        Assert.Equal(1, f.Rows("payment_sessions"));
        var ledger = await new SqliteCashLedgerStore(f.Database).BySessionAsync("shift");
        Assert.Single(ledger, m => m.Type == CashMovementType.CashSale);
    }

    [Fact]
    public async Task Exact_receipt_survives_restart_and_changed_intent_or_other_identity_is_never_inferred()
    {
        using var f = await Fixture.CreateAsync();
        var command = f.Cash();
        var applied = await f.ResultAsync(Route, command);
        var replay = applied with { Outcome = LanCashPaymentOutcome.Replayed };
        // Receipt must stay read-only/immutable even if later configuration is broken.
        using (var db = new SQLiteConnection(f.Database))
            db.Execute("INSERT OR REPLACE INTO settings(Key,TextValue) VALUES('payment-settings',?)", "broken-secret-settings");
        await f.RestartAsync();
        Assert.Equal(replay, await f.ResultAsync(Receipt, command));

        // Same CommandId with any different payload: 409 on settle, unresolved 404 on receipt.
        foreach (var changed in new[]
        {
            command with { Tender = command.Tender with { CashTendered = command.Tender.CashTendered + 1 } },
            command with { CustomerName = "Someone else" },
            command with { Note = "changed" },
        })
        {
            var conflict = await f.ResultAsync(Route, changed, HttpStatusCode.Conflict);
            Assert.Equal(LanCashPaymentOutcome.ChangedIntent, conflict.Outcome);
            await f.AssertStatusAsync(Receipt, changed, HttpStatusCode.NotFound, f.Token);
        }
        // A CommandId already used by the preparation ledger can never be replayed as a payment.
        var crossed = command with { CommandId = f.PrepareCommand.CommandId };
        Assert.Equal(LanCashPaymentOutcome.ChangedIntent, (await f.ResultAsync(Route, crossed, HttpStatusCode.Conflict)).Outcome);
        await f.AssertStatusAsync(Receipt, crossed, HttpStatusCode.NotFound, f.Token);

        var other = await f.LoginAsync("other");
        await f.AssertStatusAsync(Receipt, command, HttpStatusCode.NotFound, other);
        await f.Shifts.MarkClosedAsync("shift", DateTimeOffset.UtcNow, "admin");
        await f.Shifts.SaveAsync(NewShift("replacement", "admin"));
        await f.AssertStatusAsync(Receipt, command, HttpStatusCode.NotFound, f.Token);
        Assert.Equal(1, f.Rows("orders"));
        Assert.Equal(1, f.Rows("lan_cash_payment_commands"));
    }

    [Fact]
    public async Task Stale_version_revision_wrong_session_other_actor_and_missing_bill_never_settle()
    {
        using var f = await Fixture.CreateAsync();
        var good = f.Cash();
        var wrongSession = good with { CommandId = Guid.NewGuid(), SessionId = Guid.NewGuid().ToString("N") };
        var cases = new (LanSettlePreparedCheckoutCommand Command, HttpStatusCode Status, LanCashPaymentOutcome Outcome)[]
        {
            (good with { ExpectedSessionVersion = good.ExpectedSessionVersion + 1 }, HttpStatusCode.Conflict, LanCashPaymentOutcome.Conflict),
            (good with { CommandId = Guid.NewGuid(), ExpectedBillRevision = good.ExpectedBillRevision + 1 }, HttpStatusCode.Conflict, LanCashPaymentOutcome.Conflict),
            (wrongSession, HttpStatusCode.Conflict, LanCashPaymentOutcome.Conflict),
            (good with { CommandId = Guid.NewGuid(), BillId = "no-such-bill" }, HttpStatusCode.NotFound, LanCashPaymentOutcome.Missing),
        };
        foreach (var item in cases)
        {
            var result = await f.ResultAsync(Route, item.Command with { CommandId = item.Command.CommandId == good.CommandId ? Guid.NewGuid() : item.Command.CommandId }, item.Status);
            Assert.Equal(item.Outcome, result.Outcome);
            await f.AssertUntouchedAsync();
        }
        // Another cashier/shift cannot settle this cashier's prepared session; their receipt lookup is unresolved.
        var other = await f.LoginAsync("other");
        using (var response = await f.PostAsync(Route, JsonContent.Create(good), other))
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        await f.AssertStatusAsync(Receipt, good, HttpStatusCode.NotFound, other);
        await f.AssertUntouchedAsync();

        // After the winner settles, a different command for the same session is a stale conflict, not a second payment.
        Assert.Equal(LanCashPaymentOutcome.Applied, (await f.ResultAsync(Route, good)).Outcome);
        var late = await f.ResultAsync(Route, good with { CommandId = Guid.NewGuid() }, HttpStatusCode.Conflict);
        Assert.Equal(LanCashPaymentOutcome.Conflict, late.Outcome);
        Assert.Equal(1, f.Rows("orders"));
        Assert.Equal(1, f.Rows("lan_cash_payment_commands"));
    }

    [Fact]
    public async Task Payload_cannot_spoof_actor_shift_total_or_settings()
    {
        using var f = await Fixture.CreateAsync();
        var command = f.Cash(f.Total + 1_000m);
        var node = JsonSerializer.SerializeToNode(command, Json)!.AsObject();
        node["actorId"] = "other"; node["actorName"] = "Spoof"; node["cashierId"] = "other";
        node["shiftId"] = "other-shift"; node["workSessionId"] = "other-shift";
        node["total"] = 1; node["orderCode"] = "SPOOF-ORDER";
        node["session"] = new JsonObject { ["total"] = 1, ["cashierId"] = "other" };
        node["paymentSettings"] = new JsonObject { ["apiKey"] = "spoof-secret" };
        using var response = await f.PostAsync(Route, new StringContent(node.ToJsonString(), Encoding.UTF8, "application/json"), f.Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<LanCashPaymentResult>(body, Json)!;
        Assert.Equal(LanCashPaymentOutcome.Applied, result.Outcome);
        Assert.Equal(f.Total, result.Total);
        Assert.Equal(f.Prepared.OrderCode, result.OrderCode);
        foreach (var secret in new[] { "spoof", "apiKey", "paymentSettings", "other-shift", "cashierId", "workSessionId", "actor" })
            Assert.DoesNotContain(secret, body, StringComparison.OrdinalIgnoreCase);

        var session = (await f.Orders.FindPaymentSessionAsync(result.OrderCode!))!;
        Assert.Equal("admin", session.CashierId);
        Assert.Equal("shift", session.WorkSessionId);
        Assert.Equal(f.Total, session.Total);
        var ledger = new SqliteCashLedgerStore(f.Database);
        Assert.NotEmpty(await ledger.BySessionAsync("shift"));
        Assert.DoesNotContain(await ledger.BySessionAsync("other-shift"),
            m => m.Type is CashMovementType.CashSale or CashMovementType.Change);
        Assert.Equal(1, f.Rows("orders"));
        // The persisted exact intent is the real (actor-free) command, so the same body replays without the spoofed fields.
        Assert.Equal(LanCashPaymentOutcome.Replayed, (await f.ResultAsync(Receipt, command)).Outcome);
    }

    [Fact]
    public async Task Malformed_and_out_of_bound_requests_are_rejected_on_both_routes_without_persisting()
    {
        using var f = await Fixture.CreateAsync();
        var c = f.Cash();
        var tender = c.Tender;
        var longText = new string('x', 129);
        var invalid = new LanSettlePreparedCheckoutCommand[]
        {
            c with { CommandId = Guid.Empty }, c with { BillId = "" }, c with { BillId = " bill" },
            c with { BillId = "bill\u0001" }, c with { BillId = new string('b', 129) },
            c with { ExpectedBillRevision = 0 }, c with { ExpectedBillRevision = -1 }, c with { ExpectedBillRevision = int.MaxValue },
            c with { ExpectedSessionVersion = 0 }, c with { ExpectedSessionVersion = -1 }, c with { ExpectedSessionVersion = int.MaxValue },
            c with { SessionId = "" }, c with { SessionId = "not-a-session" },
            c with { SessionId = Guid.Parse(c.SessionId).ToString("D") },
            c with { SessionId = c.SessionId.ToUpperInvariant() + "" == c.SessionId ? c.SessionId + "0" : c.SessionId.ToUpperInvariant() },
            c with { SessionId = Guid.Empty.ToString("N") },
            c with { Tender = tender with { CashAmount = -1m } },
            c with { Tender = tender with { CashAmount = 1.5m } },
            c with { Tender = tender with { CashTendered = tender.CashTendered + 0.5m } },
            c with { Tender = tender with { CashAmount = 1_000_000_001m, CashTendered = 1_000_000_001m } },
            c with { Tender = new(0m, 0m, 0m, null) },
            c with { Tender = tender with { CashTendered = tender.CashAmount - 1 } },
            c with { Tender = new(0m, 10m, f.Total, "ref"), ConfirmedIndependentEdc = true },
            c with { Tender = tender with { CardAmount = 1m } },
            c with { Tender = tender with { CardReference = "ref" } },
            c with { ConfirmedIndependentEdc = true },
            f.Edc() with { Tender = new(8_000m, 10_000m, f.Total - 8_000m, "bad\u0001ref") },
            f.Edc() with { Tender = new(8_000m, 10_000m, f.Total - 8_000m, new string('r', 129)) },
            c with { CustomerName = longText }, c with { CustomerName = "a\u0001" },
            c with { Note = new string('n', 501) }, c with { Note = "n\u0001" },
        };
        foreach (var route in new[] { Route, Receipt })
        {
            foreach (var item in invalid) await f.AssertStatusAsync(route, item, HttpStatusCode.BadRequest, f.Token);
            foreach (var body in new[] { "", "null", "{", "[]", "{}", "{\"commandId\":\"not-a-guid\"}",
                "{\"tender\":null}", JsonSerializer.Serialize(c, Json).PadRight(4097) })
            {
                using var response = await f.PostAsync(route, new StringContent(body, Encoding.UTF8, "application/json"), f.Token);
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            }
            var tenderNull = JsonSerializer.SerializeToNode(c, Json)!.AsObject();
            tenderNull["tender"] = null;
            using var noTender = await f.PostAsync(route, new StringContent(tenderNull.ToJsonString(), Encoding.UTF8, "application/json"), f.Token);
            Assert.Equal(HttpStatusCode.BadRequest, noTender.StatusCode);
        }
        await f.AssertUntouchedAsync();

        // Store-level invalid: valid shape that does not exactly allocate the stored total (under/overpay) or disabled method.
        foreach (var bad in new[]
        {
            c with { Tender = new(f.Total - 1m, f.Total, 0m, null) },
            c with { Tender = new(f.Total + 1m, f.Total + 1m, 0m, null) },
            f.Edc(cash: 8_000m) with { Tender = new(8_000m, 10_000m, 500m, "EDC-1") },
        })
        {
            var result = await f.ResultAsync(Route, bad, HttpStatusCode.BadRequest);
            Assert.Equal(LanCashPaymentOutcome.Invalid, result.Outcome);
        }
        await f.AssertUntouchedAsync();

        // Unreadable payment settings fail closed, disclosing nothing from the stored value.
        using (var db = new SQLiteConnection(f.Database))
            db.Execute("INSERT OR REPLACE INTO settings(Key,TextValue) VALUES('payment-settings',?)", "broken-secret-settings");
        using (var response = await f.PostAsync(Route, JsonContent.Create(c), f.Token))
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.DoesNotContain("broken-secret-settings", await response.Content.ReadAsStringAsync());
        }
        await f.AssertUntouchedAsync();
        using (var db = new SQLiteConnection(f.Database)) db.Execute("DELETE FROM settings WHERE Key='payment-settings'");

        // Boundary: maximum identifier length passes validation (Missing bill) and an exactly 4096-byte body is accepted.
        var maximum = c with { BillId = new string('b', 128), ExpectedBillRevision = int.MaxValue - 1, ExpectedSessionVersion = int.MaxValue - 1 };
        await f.AssertStatusAsync(Route, maximum, HttpStatusCode.NotFound, f.Token);
        var exact = JsonSerializer.Serialize(c, Json).PadRight(4096);
        Assert.Equal(4096, Encoding.UTF8.GetByteCount(exact));
        using var accepted = await f.PostAsync(Route, new StringContent(exact, Encoding.UTF8, "application/json"), f.Token);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    }

    [Fact]
    public async Task Concurrent_same_command_commits_once_and_competing_commands_conflict()
    {
        using var f = await Fixture.CreateAsync();
        var command = f.Cash();
        var results = await Task.WhenAll(f.ResultAsync(Route, command), f.ResultAsync(Route, command));
        Assert.Single(results, r => r.Outcome == LanCashPaymentOutcome.Applied);
        Assert.Single(results, r => r.Outcome == LanCashPaymentOutcome.Replayed);
        Assert.Equal(results[0] with { Outcome = LanCashPaymentOutcome.Applied }, results[1] with { Outcome = LanCashPaymentOutcome.Applied });
        Assert.Equal(1, f.Rows("orders"));
        Assert.Equal(1, f.Rows("lan_cash_payment_commands"));
        Assert.Equal(1, f.Rows("payment_sessions"));

        // Fresh fixture: two DIFFERENT commands race for one prepared session; exactly one wins.
        using var g = await Fixture.CreateAsync();
        var statuses = await Task.WhenAll(g.StatusAsync(Route, g.Cash()), g.StatusAsync(Route, g.Cash(g.Total + 1_000m)));
        Assert.Single(statuses, s => s == HttpStatusCode.OK);
        Assert.Single(statuses, s => s == HttpStatusCode.Conflict);
        Assert.Equal(1, g.Rows("orders"));
        Assert.Equal(1, g.Rows("lan_cash_payment_commands"));
        Assert.Equal(1, g.Rows("payment_sessions"));
    }

    private static WorkSession NewShift(string id, string actor) => new(id, actor, actor, UserRole.Administrator,
        DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, DateTimeOffset.UtcNow);

    private sealed class Fixture : IDisposable
    {
        public required string Root { get; init; }
        public required string Database { get; init; }
        public required SqliteUserStore Users { get; init; }
        public required SqliteWorkSessionStore Shifts { get; init; }
        public required LanSessionRegistry Registry { get; init; }
        public required MutableLicense License { get; init; }
        public required LanPrepareCheckoutCommand PrepareCommand { get; init; }
        public SqliteOpenBillStore Store { get; private set; } = null!;
        public SqliteOrderStore Orders { get; private set; } = null!;
        public LanCheckoutPreparationResult Prepared { get; private set; } = null!;
        public LanServerHost Host { get; private set; } = null!;
        public HttpClient Client { get; private set; } = null!;
        public string Token { get; private set; } = null!;
        public decimal Total => Prepared.Session!.Total;

        public static async Task<Fixture> CreateAsync(string? fault = null)
        {
            var root = Path.Combine(Path.GetTempPath(), "pos-settle-host-" + Guid.NewGuid().ToString("N"));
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
            var draft = await new SqliteOpenBillStore(database).SaveDraftBillAsync(new(Guid.NewGuid(), [new("tea", 1, [], "")]), "admin", "shift");
            Assert.Equal(LanDraftBillOutcome.Applied, draft.Outcome);
            var f = new Fixture
            {
                Root = root, Database = database, Users = users, Shifts = shifts,
                Registry = new(users, shifts, hasher),
                License = new(new(LicenseState.Active, now, now.AddDays(30), 30, "active", LicensedModules: [LicenseModules.Sales, LicenseModules.Tables])),
                PrepareCommand = new(Guid.NewGuid(), draft.BillId!, draft.Revision!.Value)
            };
            await f.StartAsync(fault);
            // Preparation goes through the existing HTTPS route, before any injected licence outage.
            using var prepared = await f.PostAsync(PrepareRoute, JsonContent.Create(f.PrepareCommand), f.Token);
            Assert.Equal(HttpStatusCode.OK, prepared.StatusCode);
            f.Prepared = (await prepared.Content.ReadFromJsonAsync<LanCheckoutPreparationResult>(Json))!;
            Assert.Equal(LanCheckoutPreparationOutcome.Applied, f.Prepared.Outcome);
            f.License.Throw = fault == "license";
            return f;
        }

        public LanSettlePreparedCheckoutCommand Command(LanCheckoutTender tender) => new(Guid.NewGuid(), PrepareCommand.BillId,
            Prepared.BillRevision!.Value, Prepared.Session!.Id, Prepared.Session.Version, tender);

        public LanSettlePreparedCheckoutCommand Cash(decimal? tendered = null) =>
            Command(new(Total, tendered ?? Total + 6_000m, 0m, null)) with { CustomerName = "An", Note = "note" };

        public LanSettlePreparedCheckoutCommand Edc(decimal cash = 8_000m, decimal tendered = 10_000m, string? reference = "EDC-1") =>
            Command(new(cash, tendered, Total - cash, reference)) with { ConfirmedIndependentEdc = true };

        private async Task StartAsync(string? fault)
        {
            Store = new SqliteOpenBillStore(Database);
            Orders = new SqliteOrderStore(Database);
            ILanPreparedSettlementStore? settle = fault switch
            {
                "missing" => null,
                "store" => new UnavailableSettleStore(),
                "lost-reply" => new LostReplySettleStore(Orders),
                _ => Orders
            };
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            Host = new(Registry, License, Root, ["--lan-listen=127.0.0.1", $"--lan-port={port}"],
                checkoutPreparation: Store, preparedSettlement: settle);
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
            await StartAsync(null);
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

        public async Task AssertStatusAsync(string route, LanSettlePreparedCheckoutCommand command, HttpStatusCode status, string? token)
        {
            using var response = await PostAsync(route, JsonContent.Create(command), token);
            Assert.Equal(status, response.StatusCode);
        }

        public async Task<HttpStatusCode> StatusAsync(string route, LanSettlePreparedCheckoutCommand command)
        {
            using var response = await PostAsync(route, JsonContent.Create(command), Token);
            return response.StatusCode;
        }

        public async Task<LanCashPaymentResult> ResultAsync(string route, LanSettlePreparedCheckoutCommand command, HttpStatusCode status = HttpStatusCode.OK)
        {
            using var response = await PostAsync(route, JsonContent.Create(command), Token);
            Assert.Equal(status, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<LanCashPaymentResult>(Json))!;
        }

        public int Rows(string table)
        {
            using var db = new SQLiteConnection(Database);
            return db.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=?", table) == 0
                ? 0 : db.ExecuteScalar<int>($"SELECT COUNT(*) FROM {table}");
        }

        /// <summary>Nothing financial changed: still the prepared PaymentInProgress bill and AwaitingPayment session.</summary>
        public async Task AssertUntouchedAsync()
        {
            Assert.Equal(0, Rows("orders"));
            // Opening-cash rows exist per shift; no sale/change movement may have been written.
            Assert.DoesNotContain(await new SqliteCashLedgerStore(Database).BySessionAsync("shift"),
                m => m.Type is CashMovementType.CashSale or CashMovementType.Change);
            Assert.Equal(0, Rows("lan_cash_payment_commands"));
            var bill = (await Store.FindAsync(PrepareCommand.BillId))!;
            Assert.Equal(OpenBillState.PaymentInProgress, bill.State);
            Assert.Equal(Prepared.BillRevision, bill.Revision);
            var session = (await Orders.FindPaymentSessionAsync(Prepared.OrderCode!))!;
            Assert.Equal(PaymentSessionStatus.AwaitingPayment, session.Status);
            Assert.Equal(Prepared.Session!.Version, session.Version);
            Assert.Empty(session.Lines);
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

    private sealed class LostReplySettleStore(ILanPreparedSettlementStore store) : ILanPreparedSettlementStore
    {
        public async Task<LanCashPaymentResult> SettlePreparedCheckoutAsync(LanSettlePreparedCheckoutCommand command, string actorId, string shiftId)
        {
            await store.SettlePreparedCheckoutAsync(command, actorId, shiftId);
            throw new IOException("private lost committed reply");
        }
        public Task<LanCashPaymentResult?> FindPreparedCheckoutSettlementAsync(LanSettlePreparedCheckoutCommand command, string actorId, string shiftId) =>
            store.FindPreparedCheckoutSettlementAsync(command, actorId, shiftId);
    }

    private sealed class UnavailableSettleStore : ILanPreparedSettlementStore
    {
        public Task<LanCashPaymentResult> SettlePreparedCheckoutAsync(LanSettlePreparedCheckoutCommand command, string actorId, string shiftId) => throw new IOException("private store outage");
        public Task<LanCashPaymentResult?> FindPreparedCheckoutSettlementAsync(LanSettlePreparedCheckoutCommand command, string actorId, string shiftId) => throw new IOException("private store outage");
    }
}