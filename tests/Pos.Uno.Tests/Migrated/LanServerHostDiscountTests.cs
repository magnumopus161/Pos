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
/// Real pinned-HTTPS coverage of a discount on a Client-saved bill: the Client posts INTENT only and the Server
/// computes the money with its own calculator and the actor's real permissions.
/// </summary>
public sealed class LanServerHostDiscountTests
{
    private const string DraftRoute = "api/v1/bills/draft";
    private const string PrepareRoute = "api/v1/payments/session/prepare";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task The_server_prices_a_discount_intent_and_the_client_sends_no_amount()
    {
        using var f = await Fixture.CreateAsync();
        var command = new LanSaveDraftBillCommand(Guid.NewGuid(), [new("tea", 2, [], "")], Discounts:
            [new LanDraftDiscount(LanDraftDiscountKind.ManualPercentage, 10m, "Khuyến mãi khai trương")]);

        using var response = await f.PostAsync(DraftRoute, JsonContent.Create(command), f.Token);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{response.StatusCode}: {body}");

        var saved = JsonSerializer.Deserialize<LanDraftBillResult>(body, Json)!;
        Assert.Equal(LanDraftBillOutcome.Applied, saved.Outcome);
        // 2 x 20.000 = 40.000, the Server takes 10% (4.000), then 8% VAT on the net: 38.880. The request itself held
        // no amount at all - only the intent.
        Assert.Equal(38_880m, saved.Total);
        Assert.DoesNotContain("\"Amount\"", JsonSerializer.Serialize(command));
        Assert.DoesNotContain("38_880", JsonSerializer.Serialize(command));
        var adjustment = Assert.Single(f.Adjustments(saved.BillId!));
        Assert.Equal(PriceAdjustmentSource.Manual, adjustment.Source);
        Assert.Equal(10m, adjustment.RequestedValue);
        Assert.Equal(4_000m, adjustment.Amount);

        // The discounted bill prepares like any other: the projection carries the Server's own adjustment.
        var table = new SQLiteConnection(f.Database);
        using var prepared = await f.PostAsync(PrepareRoute, JsonContent.Create(new LanPrepareCheckoutCommand(
            Guid.NewGuid(), saved.BillId!, saved.Revision!.Value)), f.Token);
        var preparedBody = await prepared.Content.ReadAsStringAsync();
        Assert.True(prepared.StatusCode == HttpStatusCode.OK, $"{prepared.StatusCode}: {preparedBody}");
        var session = JsonSerializer.Deserialize<LanCheckoutPreparationResult>(preparedBody, Json)!;
        Assert.Equal(LanCheckoutPreparationOutcome.Applied, session.Outcome);
        Assert.Equal(38_880m, session.Session!.Total);
    }

    [Fact]
    public async Task A_discount_without_the_permission_is_refused_by_the_server_and_no_bill_is_created()
    {
        using var f = await Fixture.CreateAsync();
        var token = await f.LoginAsync("limited");
        var command = new LanSaveDraftBillCommand(Guid.NewGuid(), [new("tea", 2, [], "")], Discounts:
            [new LanDraftDiscount(LanDraftDiscountKind.ManualPercentage, 10m, "Không có quyền")]);

        using var response = await f.PostAsync(DraftRoute, JsonContent.Create(command), token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(f.Bills());
    }

    [Theory]
    [InlineData(DraftRoute, "command")]
    [InlineData(DraftRoute, "price-override")]
    [InlineData(DraftRoute, "kitchen-sent")]
    [InlineData(DraftRoute, "discount")]
    [InlineData(DraftRoute, "selection")]
    [InlineData("api/v1/bills/draft/receipt", "command")]
    [InlineData("api/v1/bills/draft/receipt", "price-override")]
    [InlineData("api/v1/bills/draft/receipt", "kitchen-sent")]
    [InlineData("api/v1/bills/draft/receipt", "discount")]
    [InlineData("api/v1/bills/draft/receipt", "selection")]
    public async Task Draft_routes_reject_unknown_money_or_workflow_members_without_receipt(string route, string shape)
    {
        using var f = await Fixture.CreateAsync();
        IReadOnlyList<LanDraftBillOptionSelection> selections = [];
        if (shape == "selection")
        {
            await new SqliteOptionGroupStore(f.Database).SaveAsync(new MenuOptionGroup("size", "Size",
                OptionSelectionMode.Single, 1, 1, 0, Values: [new MenuOptionValue("large", "Large", 0m, 0)]));
            await new SqliteProductOptionAssignmentStore(f.Database).SaveForProductAsync("tea", [new("tea", "size", 0, true)]);
            selections = [new("size", "large")];
        }
        var command = new LanSaveDraftBillCommand(Guid.NewGuid(), [new("tea", 2, selections, "")], Discounts:
            [new LanDraftDiscount(LanDraftDiscountKind.ManualPercentage, 10m, "Khuyến mãi khai trương")]);
        using var response = await f.PostAsync(route, UnknownMemberContent(command, shape), f.Token);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(f.Bills());
        Assert.Null(await new SqliteOpenBillStore(f.Database).FindDraftBillReceiptAsync(command, "admin", "shift"));
    }

    [Fact]
    public async Task Unknown_replay_fields_cannot_replace_an_existing_draft_receipt()
    {
        using var f = await Fixture.CreateAsync();
        var command = new LanSaveDraftBillCommand(Guid.NewGuid(), [new("tea", 2, [], "")]);
        using var savedResponse = await f.PostAsync(DraftRoute, JsonContent.Create(command), f.Token);
        Assert.Equal(HttpStatusCode.OK, savedResponse.StatusCode);
        var saved = JsonSerializer.Deserialize<LanDraftBillResult>(await savedResponse.Content.ReadAsStringAsync(), Json)!;
        var before = Assert.Single(f.Bills());
        var store = new SqliteOpenBillStore(f.Database);
        var originalReceipt = await store.FindDraftBillReceiptAsync(command, "admin", "shift");
        Assert.Equal(saved with { Outcome = LanDraftBillOutcome.Replayed }, originalReceipt);

        using var badSave = await f.PostAsync(DraftRoute, UnknownMemberContent(command, "command"), f.Token);
        using var badLookup = await f.PostAsync("api/v1/bills/draft/receipt", UnknownMemberContent(command, "command"), f.Token);
        Assert.Equal(HttpStatusCode.BadRequest, badSave.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badLookup.StatusCode);
        Assert.Equal(originalReceipt, await store.FindDraftBillReceiptAsync(command, "admin", "shift"));
        var after = Assert.Single(f.Bills());
        Assert.Equal(before.Id, after.Id);
        Assert.Equal(before.Revision, after.Revision);
        Assert.Equal(before.CartJson, after.CartJson);
    }

    private static StringContent UnknownMemberContent(LanSaveDraftBillCommand command, string shape)
    {
        var payload = JsonNode.Parse(JsonSerializer.Serialize(command, Json))!.AsObject();
        switch (shape)
        {
            case "command": payload["total"] = 38_880m; break;
            case "price-override": payload["lines"]![0]!.AsObject()["overrideUnitPrice"] = 15_000m; break;
            case "kitchen-sent": payload["lines"]![0]!.AsObject()["preparationStatus"] = "Sent"; break;
            case "discount": payload["discounts"]![0]!.AsObject()["approvedBy"] = "admin"; break;
            case "selection": payload["lines"]![0]!["selections"]![0]!.AsObject()["price"] = 5_000m; break;
            default: throw new ArgumentOutOfRangeException(nameof(shape), shape, "Unknown draft member case.");
        }
        return new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");
    }

    private sealed record LoginResponse(string Token);

    private sealed class Fixture : IDisposable
    {
        public required string Root { get; init; }
        public required string Database { get; init; }
        public LanServerHost Host { get; private set; } = null!;
        public HttpClient Client { get; private set; } = null!;
        public string Token { get; private set; } = null!;

        public static async Task<Fixture> CreateAsync()
        {
            var root = Path.Combine(Path.GetTempPath(), "pos-discount-host-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            var database = Path.Combine(root, "pos.db3");
            var users = new SqliteUserStore(database);
            var hasher = new Pbkdf2PasswordHasher();
            var now = DateTimeOffset.UtcNow;
            var claims = PermissionClaimCatalog.EveryPermission;
            Assert.True(await users.TryCreateFirstAsync(new UserAccount("admin", "admin", "ADMIN", "Admin",
                UserRole.Administrator, hasher.Hash("password"), claims, true, now, now)));
            // Sales access, an open shift, but no discount permission.
            var role = new RoleRecord("cashier", "Cashier", "CASHIER", "test", true,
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

            var f = new Fixture { Root = root, Database = database };
            await f.StartAsync(users, shifts);
            return f;
        }

        private async Task StartAsync(SqliteUserStore users, SqliteWorkSessionStore shifts)
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            Host = new(new LanSessionRegistry(users, shifts, new Pbkdf2PasswordHasher()),
                new MutableLicense(new(LicenseState.Active, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(30), 30,
                    "active", LicensedModules: [LicenseModules.Sales, LicenseModules.Tables])),
                Root, ["--lan-listen=127.0.0.1", $"--lan-port={port}"], draftBills: new SqliteOpenBillStore(Database),
                checkoutPreparation: new SqliteOpenBillStore(Database));
            await Host.StartAsync();
            var pin = Convert.FromHexString(Host.CertificateSha256!);
            Client = new(new HttpClientHandler
            {
                UseProxy = false, AllowAutoRedirect = false,
                ServerCertificateCustomValidationCallback = (_, cert, _, _) =>
                    cert is not null && CryptographicOperations.FixedTimeEquals(SHA256.HashData(cert.RawData), pin)
            }) { BaseAddress = Host.Origin, Timeout = TimeSpan.FromSeconds(20) };
            Token = await LoginAsync("admin");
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

        public IReadOnlyList<PriceAdjustment> Adjustments(string billId) =>
            new SqliteOpenBillStore(Database).FindAsync(billId).GetAwaiter().GetResult()!
                .RestoreCart().Adjustments;

        public IReadOnlyList<OpenBill> Bills() =>
            new SqliteOpenBillStore(Database).ActiveAsync().GetAwaiter().GetResult();

        public void Dispose()
        {
            Client?.Dispose();
            Host?.Dispose();
            try { Directory.Delete(Root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}