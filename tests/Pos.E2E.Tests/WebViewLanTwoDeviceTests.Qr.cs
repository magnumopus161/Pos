using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
using Pos.Tests;
using SQLite;

namespace Pos.E2E.Tests;

// Real Server + Client role processes and WebViews, not an in-process/API-only fixture.
// Synthetic QR preparation/funding is arranged in the real isolated Server store because
// creation/provider-query/operator QR UI is deliberately not activated yet. These scenarios
// cover the explicit settlement boundary, not live PayOS or Client QR SecureStorage recovery.
public sealed partial class WebViewLanTwoDeviceTests
{
    private const string QrSettleRoute = "api/v1/payments/qr/settle";
    private const string QrReceiptRoute = QrSettleRoute + "/receipt";

    [TestCase(false)]
    [TestCase(true)]
    [Category("LanQrSettlement")]
    public async Task Windows_QR_explicit_settlement_and_lost_reply_restart_prove_one_committed_order(bool loseResponse)
    {
        await using var f = await QrWebViewFixture.CreateAsync(loseResponse: loseResponse);
        await f.FundAsync();
        Assert.That(await f.Api.FindCommittedQrSettlementAsync(f.Command), Is.Null,
            "Provider-funded session is not a committed order receipt.");
        var pending = f.Api.SettleQrPaymentAsync(f.Command);
        await f.WaitForCommittedAsync();
        if (loseResponse)
        {
            // Server commits first. Kill/restart both actual role processes while its reply
            // is intentionally delayed; original immutable command is retained by this test.
            await f.RestartBothAsync();
            Assert.That(await pending, Is.Null, "Lost HTTP response must not fabricate success.");
            Assert.That((await f.Api.FindCommittedQrSettlementAsync(f.Command))!.Outcome,
                Is.EqualTo(LanQrSettlementOutcome.Replayed));
        }
        else Assert.That((await pending)!.Outcome, Is.EqualTo(LanQrSettlementOutcome.Applied));
        await f.AssertClientCommittedSnapshotAsync();
        var beforeReplay = await f.CountsAsync();
        Assert.That((await f.Api.SettleQrPaymentAsync(f.Command))!.Outcome, Is.EqualTo(LanQrSettlementOutcome.Replayed));
        await f.RestartBothAsync();
        var receipt = await f.Api.FindCommittedQrSettlementAsync(f.Command);
        Assert.That(receipt, Is.Not.Null);
        Assert.That(receipt!.Outcome, Is.EqualTo(LanQrSettlementOutcome.Replayed));
        Assert.That(receipt.OrderCode, Is.EqualTo(f.Bill.OrderCode));
        Assert.That(receipt.BillId, Is.EqualTo(f.Command.BillId));
        Assert.That(receipt.BillRevision, Is.EqualTo(f.Command.ExpectedBillRevision + 2));
        Assert.That(receipt.Total, Is.EqualTo(f.Preparation.Session.Total));
        Assert.That(receipt.TableId, Is.EqualTo("qr-e2e-table"));
        Assert.That(receipt.TableRevision, Is.Not.Empty);
        Assert.That(await f.CountsAsync(), Is.EqualTo(beforeReplay));
        await f.AssertCommittedAsync();
        await f.AssertCommittedVisibleInServerHistoryAsync();
        using var rawReceipt = await f.Raw.PostAsJsonAsync(QrReceiptRoute, f.Command);
        Assert.That(rawReceipt.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var projection = JsonDocument.Parse(await rawReceipt.Content.ReadAsStringAsync());
        var allowed = new[] { "outcome", "orderCode", "billId", "billRevision", "tableId", "tableRevision", "total" };
        Assert.That(projection.RootElement.EnumerateObject().Select(p => p.Name), Is.EquivalentTo(allowed));
        Assert.That(await f.Client.Page.Locator("#blazor-error-ui").IsVisibleAsync(), Is.False);
        Assert.That(File.Exists(Path.Combine(f.Client.DataDirectory, "pos.db3")), Is.False);
    }

    [Test]
    [Category("LanQrSettlement")]
    public async Task Windows_QR_unfunded_conflict_and_funded_receipt_absence_never_settle_or_clear_as_paid()
    {
        await using var f = await QrWebViewFixture.CreateAsync();
        var before = await f.CountsAsync();
        Assert.That((await f.Api.SettleQrPaymentAsync(f.Command))!.Outcome, Is.EqualTo(LanQrSettlementOutcome.Conflict));
        Assert.That(await f.Api.FindCommittedQrSettlementAsync(f.Command), Is.Null);
        Assert.That(await f.CountsAsync(), Is.EqualTo(before));
        await f.FundAsync();
        var afterFunding = await f.CountsAsync(includeSchema: true);
        Assert.That(await f.Api.FindCommittedQrSettlementAsync(f.Command), Is.Null);
        Assert.That(await f.CountsAsync(includeSchema: true), Is.EqualTo(afterFunding));
        await f.RestartBothAsync();
        Assert.That(await f.Api.FindCommittedQrSettlementAsync(f.Command), Is.Null);
        Assert.That(await f.CountsAsync(includeSchema: true), Is.EqualTo(afterFunding));
        await f.AssertUnsettledAsync();
        await f.AssertClientSeesLockedBillAsync();
    }

    [Test]
    [Category("LanQrSettlement")]
    public async Task Windows_QR_disabled_new_creation_does_not_strand_verified_settlement_or_restart_receipt()
    {
        await using var f = await QrWebViewFixture.CreateAsync();
        await f.FundAsync();
        await new SqliteSettingsStore(f.Database).SetPaymentSettingsAsync(new PaymentSettings());
        Assert.That((await f.Api.SettleQrPaymentAsync(f.Command))!.Outcome, Is.EqualTo(LanQrSettlementOutcome.Applied));
        var counts = await f.CountsAsync();
        await f.RestartBothAsync();
        Assert.That((await f.Api.FindCommittedQrSettlementAsync(f.Command))!.Outcome, Is.EqualTo(LanQrSettlementOutcome.Replayed));
        Assert.That((await f.Api.SettleQrPaymentAsync(f.Command))!.Outcome, Is.EqualTo(LanQrSettlementOutcome.Replayed));
        Assert.That(await f.CountsAsync(), Is.EqualTo(counts));
        await f.AssertCommittedAsync();
    }

    [TestCase(QrSettleRoute)]
    [TestCase(QrReceiptRoute)]
    [Category("LanQrSettlement")]
    public async Task Windows_QR_invalid_boundary_and_oversized_commands_do_not_write(string route)
    {
        await using var f = await QrWebViewFixture.CreateAsync();
        var before = await f.CountsAsync();
        foreach (var invalid in new[]
        {
            f.Command with { CommandId = Guid.Empty }, f.Command with { BillId = "" },
            f.Command with { BillId = new string('x', 129) }, f.Command with { BillId = "bad\nidentifier" },
            f.Command with { ExpectedBillRevision = 0 }, f.Command with { ExpectedBillRevision = -1 }
        })
        {
            using var result = await f.Raw.PostAsJsonAsync(route, invalid);
            Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }
        foreach (var json in new[] { "", "null", "{", "[]", "{}", new string(' ', 4097) })
        {
            using var result = await f.Raw.PostAsync(route, new StringContent(json, Encoding.UTF8, "application/json"));
            Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        }
        using (var maximumBillId = await f.Raw.PostAsJsonAsync(route, f.Command with { BillId = new string('x', 128) }))
            Assert.That(maximumBillId.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), "A bounded but missing bill is not malformed input.");
        var commandJson = JsonSerializer.Serialize(f.Command, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var exactBoundary = commandJson + new string(' ', 4096 - Encoding.UTF8.GetByteCount(commandJson));
        using var boundaryResult = await f.Raw.PostAsync(route, new StringContent(exactBoundary, Encoding.UTF8, "application/json"));
        Assert.That(boundaryResult.StatusCode,
            Is.EqualTo(route == QrSettleRoute ? HttpStatusCode.Conflict : HttpStatusCode.NotFound));
        Assert.That(await f.CountsAsync(), Is.EqualTo(before));
        await f.AssertUnsettledAsync();
    }

    [TestCase("anonymous")]
    [TestCase("revoked")]
    [TestCase("inactive")]
    [TestCase("permission")]
    [TestCase("shift")]
    [Category("LanQrSettlement")]
    public async Task Windows_QR_settlement_and_receipt_deny_fresh_auth_permission_and_shift(string denial)
    {
        await using var f = await QrWebViewFixture.CreateAsync();
        await f.FundAsync();
        var before = await f.CountsAsync(includeSchema: true);
        if (denial == "anonymous") f.Raw.DefaultRequestHeaders.Authorization = null;
        if (denial == "revoked")
        {
            using var logout = await f.Raw.PostAsync("api/v1/logout", new StringContent("{}"));
            Assert.That(logout.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        }
        if (denial == "inactive")
        {
            var users = new SqliteUserStore(f.Database);
            await users.SaveAsync((await ((IUserStore)users).FindByIdAsync(f.Actor.UserId))! with { IsActive = false });
        }
        if (denial == "permission") await f.LoginLimitedRawAsync();
        if (denial == "shift") await new SqliteWorkSessionStore(f.Database).MarkClosedAsync(f.Actor.WorkSessionId!, DateTimeOffset.UtcNow, f.Actor.UserId);
        foreach (var route in new[] { QrSettleRoute, QrReceiptRoute })
        {
            using var result = await f.Raw.PostAsJsonAsync(route, f.Command);
            Assert.That(result.StatusCode, Is.EqualTo(denial == "shift" ? HttpStatusCode.Forbidden : HttpStatusCode.Unauthorized));
        }
        Assert.That(await f.CountsAsync(includeSchema: true), Is.EqualTo(before));
        await f.AssertUnsettledAsync();
    }

    [TestCase("expired")]
    [TestCase("sales")]
    [TestCase("tables")]
    [Category("LanQrSettlement")]
    public async Task Windows_QR_signed_native_licence_denial_preserves_funded_intent_across_restart(string denial)
    {
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        await using var f = await QrWebViewFixture.CreateAsync(serverEnvironment: new Dictionary<string, string>
        { ["POS_LICENSE_PUBLIC_KEY_PEM"] = signer.ExportSubjectPublicKeyInfoPem() });
        await f.FundAsync();
        var before = await f.CountsAsync();
        var now = DateTimeOffset.UtcNow;
        var entitlement = denial == "expired"
            ? new LicenseEntitlement("qr-expired-e2e", "Standard", now.AddDays(-60), now.AddDays(-30), 14)
            : new LicenseEntitlement("qr-module-e2e-" + denial, "Synthetic subscription", now.AddDays(-1), now.AddDays(30),
                Modules: denial == "sales" ? [LicenseModules.Tables, LicenseModules.Reports] : [LicenseModules.Sales, LicenseModules.Reports],
                LastPaidOrderReference: "SYNTHETIC-QR-SUBSCRIPTION");
        await f.Server.Page.EvaluateAsync("() => Blazor.navigateTo('/support')");
        await f.Server.Page.Locator("#distribution-status").WaitForAsync();
        var licensePath = Path.Combine(f.Server.ArtifactDirectory, "synthetic-qr-" + denial + ".bblicense");
        Directory.CreateDirectory(f.Server.ArtifactDirectory);
        await File.WriteAllTextAsync(licensePath, JsonSerializer.Serialize(TestSignedEnvelopeSigner.Sign(entitlement, signer)));
        try
        {
            await f.Server.Page.Locator("#distribution-license-file").SetInputFilesAsync(licensePath);
            var import = f.Server.Page.Locator("#distribution-import-license");
            await Assertions.Expect(import).ToBeEnabledAsync();
            await import.FocusAsync();
            await f.Server.Page.Keyboard.PressAsync("Enter");
            await Assertions.Expect(f.Server.Page.Locator("#distribution-status")).ToContainTextAsync(denial == "expired" ? "Hết hạn" : "Hoạt động");
            for (var restart = 0; restart < 2; restart++)
            {
                foreach (var route in new[] { QrSettleRoute, QrReceiptRoute })
                {
                    using var result = await f.Raw.PostAsJsonAsync(route, f.Command);
                    Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
                }
                Assert.That(await f.CountsAsync(), Is.EqualTo(before));
                await f.AssertUnsettledAsync();
                Assert.That((await new SqliteOrderStore(f.Database).FindPaymentSessionAsync(f.Bill.OrderCode))!.Status,
                    Is.EqualTo(PaymentSessionStatus.Paid), "Denied settlement retains verified funding, not a new unpaid attempt.");
                if (restart == 0)
                {
                    await f.Server.RestartAsync(childArguments:
                        ["--lan-listen=127.0.0.1", $"--lan-port={f.Port}", "--e2e-bootstrap", "--e2e-mode=authenticated", "--e2e-lan-qr-settlement"]);
                    await f.Server.Page.EvaluateAsync("() => Blazor.navigateTo('/support')");
                    await Assertions.Expect(f.Server.Page.Locator("#distribution-status")).ToContainTextAsync(denial == "expired" ? "Hết hạn" : "Hoạt động");
                    Assert.That(await CertificatePinAsync(f.Port), Is.EqualTo(f.Pin));
                    await f.LoginRawAsync();
                }
            }
            Assert.That(await f.Server.Page.Locator("#blazor-error-ui").IsVisibleAsync(), Is.False);
        }
        finally { File.Delete(licensePath); }
    }

    [Test]
    [Category("LanQrSettlement")]
    public async Task Windows_QR_changed_intent_actor_or_shift_cannot_retrieve_committed_receipt()
    {
        await using var f = await QrWebViewFixture.CreateAsync();
        await f.FundAsync();
        Assert.That((await f.Api.SettleQrPaymentAsync(f.Command))!.Outcome, Is.EqualTo(LanQrSettlementOutcome.Applied));
        var before = await f.CountsAsync();
        foreach (var changed in new[]
        {
            f.Command with { CommandId = Guid.NewGuid() }, f.Command with { BillId = "other" },
            f.Command with { ExpectedBillRevision = f.Command.ExpectedBillRevision + 1 }
        })
        {
            Assert.That(await f.Api.FindCommittedQrSettlementAsync(changed), Is.Null);
            Assert.That((await f.Api.SettleQrPaymentAsync(changed))!.Outcome, Is.EqualTo(LanQrSettlementOutcome.Missing));
        }
        await f.LoginOtherActorRawAsync();
        foreach (var route in new[] { QrSettleRoute, QrReceiptRoute })
        {
            using var result = await f.Raw.PostAsJsonAsync(route, f.Command);
            Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        }
        await new SqliteWorkSessionStore(f.Database).MarkClosedAsync(f.Actor.WorkSessionId!, DateTimeOffset.UtcNow, f.Actor.UserId);
        await new SqliteWorkSessionStore(f.Database).SaveAsync(QrShift("qr-new-shift", f.Actor.UserId, UserRole.Administrator));
        await f.LoginRawAsync();
        foreach (var route in new[] { QrSettleRoute, QrReceiptRoute })
        {
            using var result = await f.Raw.PostAsJsonAsync(route, f.Command);
            Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        }
        Assert.That(await f.CountsAsync(), Is.EqualTo(before));
        await f.AssertCommittedAsync();
    }

    [Test]
    [Category("LanQrSettlement")]
    public async Task Windows_QR_concurrent_identical_settlement_commits_once_with_idempotent_replay()
    {
        await using var f = await QrWebViewFixture.CreateAsync();
        await f.FundAsync();
        using var second = new LanPinnedClient(f.Origin, f.Pin);
        Assert.That(await second.LoginAsync("admin-e2e", "E2e-secure-123!"), Is.True);
        var results = await Task.WhenAll(f.Api.SettleQrPaymentAsync(f.Command), second.SettleQrPaymentAsync(f.Command));
        Assert.That(results.All(result => result is not null), Is.True);
        Assert.That(results.Count(result => result!.Outcome == LanQrSettlementOutcome.Applied), Is.EqualTo(1));
        Assert.That(results.Count(result => result!.Outcome == LanQrSettlementOutcome.Replayed), Is.EqualTo(1));
        Assert.That(results.Select(result => result!.OrderCode).Distinct().Count(), Is.EqualTo(1));
        var counts = await f.CountsAsync();
        Assert.That((await second.FindCommittedQrSettlementAsync(f.Command))!.Outcome, Is.EqualTo(LanQrSettlementOutcome.Replayed));
        Assert.That(await f.CountsAsync(), Is.EqualTo(counts));
        await f.AssertCommittedAsync();
    }

    [Test]
    [Category("LanQrSettlement")]
    public async Task Windows_QR_concurrent_changed_intent_cannot_replace_original_commit_or_receipt()
    {
        await using var f = await QrWebViewFixture.CreateAsync();
        await f.FundAsync();
        using var second = new LanPinnedClient(f.Origin, f.Pin);
        Assert.That(await second.LoginAsync("admin-e2e", "E2e-secure-123!"), Is.True);
        // A competing VALID preparation on this bill is structurally prohibited:
        // PrepareQrAsync rejects any existing PaymentSession for the same OrderCode,
        // and increments the bill revision atomically. This case tests an unprepared
        // competing UUID, not two valid funded intents for the same bill.
        var competingPreparation = await new SqliteOrderStore(f.Database).PrepareQrAsync(
            f.Command with { CommandId = Guid.NewGuid(), ExpectedBillRevision = f.Command.ExpectedBillRevision + 1 },
            f.Actor.UserId, f.Actor.DisplayName, f.Actor.WorkSessionId!);
        Assert.That(competingPreparation.Outcome, Is.EqualTo(LanQrPreparationOutcome.Conflict));
        var changed = f.Command with { CommandId = Guid.NewGuid() };
        var results = await Task.WhenAll(f.Api.SettleQrPaymentAsync(f.Command), second.SettleQrPaymentAsync(changed));
        Assert.That(results[0]!.Outcome, Is.EqualTo(LanQrSettlementOutcome.Applied));
        Assert.That(results[1]!.Outcome, Is.EqualTo(LanQrSettlementOutcome.Missing));
        Assert.That(await second.FindCommittedQrSettlementAsync(changed), Is.Null);
        Assert.That((await second.FindCommittedQrSettlementAsync(f.Command))!.Outcome, Is.EqualTo(LanQrSettlementOutcome.Replayed));
        Assert.That(Scalar<int>(f.Database, "SELECT COUNT(*) FROM lan_qr_settlement_commands WHERE CommandId=?", changed.CommandId.ToString("D")), Is.Zero);
        await f.AssertCommittedAsync();
        await f.AssertClientCommittedSnapshotAsync();
    }

    [Test]
    [Category("LanQrSettlement")]
    public async Task Windows_QR_corrupt_settlement_receipt_fails_closed_without_duplicate_order()
    {
        await using var f = await QrWebViewFixture.CreateAsync();
        await f.FundAsync();
        Assert.That((await f.Api.SettleQrPaymentAsync(f.Command))!.Outcome, Is.EqualTo(LanQrSettlementOutcome.Applied));
        var db = new SQLiteAsyncConnection(f.Database);
        var counts = await f.CountsAsync();
        // Test-only corruption injection; no production recovery instruction may edit a ledger.
        foreach (var invalidJson in new[] { "{", "null", "{}", "{\"Outcome\":1}" })
        {
            await db.ExecuteAsync("UPDATE lan_qr_settlement_commands SET ResultJson=? WHERE CommandId=?", invalidJson, f.Command.CommandId.ToString("D"));
            Assert.That(await f.Api.FindCommittedQrSettlementAsync(f.Command), Is.Null);
            Assert.That((await f.Api.SettleQrPaymentAsync(f.Command))!.Outcome, Is.EqualTo(LanQrSettlementOutcome.Conflict));
            Assert.That(await f.CountsAsync(), Is.EqualTo(counts));
        }
        await f.AssertCommittedAsync();
    }

    [Test]
    [Category("LanQrSettlement")]
    public async Task Windows_QR_unregistered_routes_remain_unavailable_and_operator_capability_disabled()
    {
        await using var f = await QrWebViewFixture.CreateAsync(mountSettlement: false);
        foreach (var route in new[] { QrSettleRoute, QrReceiptRoute })
        {
            using var result = await f.Raw.PostAsJsonAsync(route, f.Command);
            Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        }
        var workspace = await f.Api.WorkspaceSnapshotAsync();
        Assert.That(workspace, Is.Not.Null);
        Assert.That(workspace!.Capabilities.UnsupportedWorkflows, Does.Contain("qr-payment"));
        Assert.That(workspace.Capabilities.Actions, Does.Not.Contain("payment.qr"));
        Assert.That(await f.Client.Page.GetByRole(AriaRole.Button, new() { Name = "QR PayOS", Exact = true }).CountAsync(), Is.Zero);
        Assert.That(await f.Client.Page.Locator("#blazor-error-ui").IsVisibleAsync(), Is.False);
        await f.AssertUnsettledAsync();
    }

    [Test]
    [Category("LanQrSettlement")]
    public async Task Windows_QR_disconnect_before_commit_retains_original_intent_and_retry_commits_once()
    {
        await using var f = await QrWebViewFixture.CreateAsync();
        await f.FundAsync();
        var original = f.Command;
        var before = await f.CountsAsync(includeSchema: true);
        await f.Server.StopForRecoveryAsync();
        Assert.That(await f.Api.SettleQrPaymentAsync(original), Is.Null);
        Assert.That(await f.Api.FindCommittedQrSettlementAsync(original), Is.Null);
        Assert.That(f.Command, Is.EqualTo(original));
        Assert.That(await f.CountsAsync(includeSchema: true), Is.EqualTo(before));
        await f.AssertUnsettledAsync();
        await f.RestartBothAsync();
        var beforeReceipt = await f.CountsAsync(includeSchema: true);
        Assert.That(await f.Api.FindCommittedQrSettlementAsync(original), Is.Null);
        Assert.That(await f.CountsAsync(includeSchema: true), Is.EqualTo(beforeReceipt));
        Assert.That((await f.Api.SettleQrPaymentAsync(original))!.Outcome, Is.EqualTo(LanQrSettlementOutcome.Applied));
        var committed = await f.CountsAsync();
        Assert.That((await f.Api.FindCommittedQrSettlementAsync(original))!.Outcome, Is.EqualTo(LanQrSettlementOutcome.Replayed));
        Assert.That((await f.Api.SettleQrPaymentAsync(original))!.Outcome, Is.EqualTo(LanQrSettlementOutcome.Replayed));
        Assert.That(await f.CountsAsync(), Is.EqualTo(committed));
        await f.AssertCommittedAsync();
        await f.AssertClientCommittedSnapshotAsync();
    }

    [Test]
    [Category("LanQrSettlement")]
    public async Task Windows_QR_precancelled_settlement_and_receipt_preserve_original_intent_and_bearer()
    {
        await using var f = await QrWebViewFixture.CreateAsync();
        await f.FundAsync();
        var before = await f.CountsAsync(includeSchema: true);
        var original = f.Command;
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.ThrowsAsync<OperationCanceledException>(async () => await f.Api.SettleQrPaymentAsync(original, cancellation.Token));
        Assert.ThrowsAsync<OperationCanceledException>(async () => await f.Api.FindCommittedQrSettlementAsync(original, cancellation.Token));
        Assert.That(f.Command, Is.EqualTo(original));
        Assert.That(await f.CountsAsync(includeSchema: true), Is.EqualTo(before));
        Assert.That((await f.Api.SessionAsync())!.UserId, Is.EqualTo(f.Actor.UserId));
        Assert.That(await f.Api.FindCommittedQrSettlementAsync(original), Is.Null);
        await f.AssertUnsettledAsync();
        Assert.That((await f.Api.SettleQrPaymentAsync(original))!.Outcome, Is.EqualTo(LanQrSettlementOutcome.Applied));
        await f.AssertCommittedAsync();
    }

    [TestCase(QrSettleRoute)]
    [TestCase(QrReceiptRoute)]
    [Category("LanQrSettlement")]
    public async Task Windows_QR_live_original_bearer_checkout_claim_downgrade_denies_both_routes(string route)
    {
        await using var f = await QrWebViewFixture.CreateAsync();
        await f.FundAsync();
        var before = await f.CountsAsync(includeSchema: true);
        var originalBearer = f.Raw.DefaultRequestHeaders.Authorization;
        var db = new SQLiteAsyncConnection(f.Database);
        var changed = await db.ExecuteAsync("DELETE FROM role_claims WHERE RoleId = ? AND ClaimKey = ?",
            AccessPolicy.AdministratorRoleId, PermissionClaimCatalog.Key(PosPermission.SalesCheckout));
        Assert.That(changed, Is.EqualTo(1));
        using var result = await f.Raw.PostAsJsonAsync(route, f.Command);
        Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(f.Raw.DefaultRequestHeaders.Authorization, Is.EqualTo(originalBearer),
            "Each route has its own fixture/token: a previous 401 revokes it and would hide a missing permission recheck on the second route.");
        Assert.That(await f.CountsAsync(includeSchema: true), Is.EqualTo(before));
        await f.AssertUnsettledAsync();
    }

    [Test]
    [Category("LanQrSettlement")]
    public async Task Windows_QR_wrong_actual_server_pin_cannot_commit_or_read_receipt()
    {
        await using var f = await QrWebViewFixture.CreateAsync();
        await f.FundAsync();
        var before = await f.CountsAsync(includeSchema: true);
        var wrongPin = (f.Pin[0] == '0' ? "1" : "0") + f.Pin[1..];
        using var wrong = new HttpClient(new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (_, certificate, _, _) => certificate is not null &&
                Convert.ToHexString(SHA256.HashData(certificate.RawData)).Equals(wrongPin, StringComparison.OrdinalIgnoreCase)
        }) { BaseAddress = f.Origin, Timeout = TimeSpan.FromSeconds(10) };
        wrong.DefaultRequestHeaders.Authorization = f.Raw.DefaultRequestHeaders.Authorization;
        foreach (var route in new[] { QrSettleRoute, QrReceiptRoute })
            Assert.ThrowsAsync<HttpRequestException>(async () =>
            {
                using var ignored = await wrong.PostAsJsonAsync(route, f.Command);
            });
        Assert.That(await f.CountsAsync(includeSchema: true), Is.EqualTo(before));
        Assert.That(await f.Api.FindCommittedQrSettlementAsync(f.Command), Is.Null);
        await f.AssertUnsettledAsync();
    }

    [Test]
    [Category("LanQrSettlement")]
    public async Task Windows_QR_wrong_actor_and_new_shift_cannot_settle_funded_original_intent()
    {
        await using var f = await QrWebViewFixture.CreateAsync();
        await f.FundAsync();
        var before = await f.CountsAsync(includeSchema: true);
        await f.LoginOtherActorRawAsync();
        foreach (var route in new[] { QrSettleRoute, QrReceiptRoute })
        {
            using var result = await f.Raw.PostAsJsonAsync(route, f.Command);
            Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        }
        await new SqliteWorkSessionStore(f.Database).MarkClosedAsync(f.Actor.WorkSessionId!, DateTimeOffset.UtcNow, f.Actor.UserId);
        await new SqliteWorkSessionStore(f.Database).SaveAsync(QrShift("qr-new-unsettled-shift", f.Actor.UserId, UserRole.Administrator));
        await f.LoginRawAsync();
        foreach (var route in new[] { QrSettleRoute, QrReceiptRoute })
        {
            using var result = await f.Raw.PostAsJsonAsync(route, f.Command);
            Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        }
        Assert.That(await f.CountsAsync(includeSchema: true), Is.EqualTo(before));
        await f.AssertUnsettledAsync();
    }

    private static WorkSession QrShift(string id, string user, UserRole role) => new(id, user, user, role,
        DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0L, DateTimeOffset.Now);

    private sealed class QrWebViewFixture : IAsyncDisposable
    {
        public required WebViewApp Server { get; init; }
        public required WebViewApp Client { get; init; }
        public required string ServerExe { get; init; }
        public required string ClientExe { get; init; }
        public required int Port { get; init; }
        public required string Pin { get; init; }
        public required LanPinnedClient Api { get; init; }
        public required HttpClient Raw { get; init; }
        public required LanSessionSnapshot Actor { get; init; }
        public required OpenBill Bill { get; init; }
        public required LanCreateQrPaymentCommand Command { get; init; }
        public required LanQrPaymentPreparation Preparation { get; init; }
        public required IReadOnlyList<CashMovement> CashLedgerBaseline { get; init; }
        public string Database => Path.Combine(Server.DataDirectory, "pos.db3");
        public Uri Origin => new($"https://127.0.0.1:{Port}/");

        public static async Task<QrWebViewFixture> CreateAsync(bool loseResponse = false, bool mountSettlement = true,
            IReadOnlyDictionary<string, string>? serverEnvironment = null)
        {
            var serverExe = Environment.GetEnvironmentVariable("POS_E2E_LAN_SERVER_APP_PATH");
            var clientExe = Environment.GetEnvironmentVariable("POS_E2E_LAN_CLIENT_APP_PATH");
            if (!File.Exists(serverExe) || !File.Exists(clientExe))
                Assert.Ignore("Set POS_E2E_LAN_SERVER_APP_PATH and POS_E2E_LAN_CLIENT_APP_PATH to fresh Debug role builds.");
            var port = FreePort();
            var server = await WebViewApp.StartAsync("open-shift", "/", childEnvironment: serverEnvironment, childArguments:
                ["--lan-listen=127.0.0.1", $"--lan-port={port}",
                    mountSettlement ? "--e2e-lan-qr-settlement" : "--e2e-no-qr-settlement",
                    loseResponse ? "--e2e-lan-drop-first-qr-settlement-response" : "--e2e-no-qr-response-fault"], executablePath: serverExe);
            WebViewApp? client = null;
            LanPinnedClient? api = null;
            HttpClient? raw = null;
            try
            {
                await server.Page.GetByPlaceholder("Tìm kiếm sản phẩm...").WaitForAsync(new() { Timeout = 30000 });
                var database = Path.Combine(server.DataDirectory, "pos.db3");
                // The Server seeds its own first-run rows lazily (find-then-insert) while this test store writes to
                // the same file, so a Busy write lock or a losing UNIQUE insert is a harness race, not a product
                // failure: retry, and skip rows that are already there.
                var tables = new SqliteDiningTableStore(database);
                var products = new SqliteProductStore(database);
                for (var attempt = 1; ; attempt++)
                {
                    try
                    {
                        if ((await tables.TablesAsync()).All(table => table.Id != "qr-e2e-table"))
                        {
                            await tables.SaveAreaAsync(new("qr-e2e-area", "QR E2E area"));
                            await tables.SaveTableAsync(new("qr-e2e-table", "qr-e2e-area", "QR E2E table"));
                        }
                        if ((await products.AllAsync()).All(product => product.Id != "qr-e2e-tea"))
                            await products.SaveAsync(new Product("qr-e2e-tea", "QR E2E tea", 20000m, "Trà"));
                        break;
                    }
                    catch (SQLiteException error) when (attempt < 6 &&
                        (error.Message.Contains("UNIQUE constraint failed", StringComparison.Ordinal) ||
                         error.Result is SQLite3.Result.Busy or SQLite3.Result.Locked))
                    {
                        await Task.Delay(250 * attempt);
                    }
                }
                var pin = await CertificatePinAsync(port);
                var origin = new Uri($"https://127.0.0.1:{port}/");
                client = await WebViewApp.StartAsync(childArguments:
                    [$"--lan-server={origin}", $"--lan-cert-sha256={pin}",
                     "--e2e-reset-lan-cash-intent", "--e2e-reset-lan-checkout-intent", "--e2e-reset-lan-bill-edit-intent",
                     "--e2e-reset-lan-draft-intent", "--e2e-reset-lan-qr-intent"],
                    executablePath: clientExe);
                await LoginLanClientAsync(client);
                foreach (var page in new[] { server.Page, client.Page })
                    Assert.That(await page.EvaluateAsync<bool>("""
                        () => [...document.styleSheets].some(sheet => {
                            if (!sheet.href?.endsWith('/_content/BlazorHybrid.TitleBarKit/titlebar.css')) return false;
                            try { return [...sheet.cssRules].some(rule => rule.selectorText === '.bh-titlebar'); }
                            catch { return false; }
                        })
                        """), Is.True, "Fresh published titlebar stylesheet must be loaded from its real RCL namespace.");
                // Create the saved bill through the shared sales page, then lock it through the authoritative LAN
                // lock command — the same route the operator's "lock for payment" uses. The shared checkout would
                // instead open a payment session, and QR preparation deliberately refuses a bill that already has
                // one (SqliteOrderStore.LanQr line 60-63), because the QR command is a separate money path.
                await PairFixture.AddItemToCartAsync(client.Page, "QR E2E tea");
                await PairFixture.SelectSharedTableAsync(client.Page, "QR E2E table");
                await PairFixture.SaveCurrentBillAsync(client);
                await PairFixture.ReopenSalesPageAsync(client);
                api = new(origin, pin);
                Assert.That(await api.LoginAsync("admin-e2e", "E2e-secure-123!"), Is.True);
                var actor = (await api.SessionAsync())!;
                Assert.That(actor.WorkSessionId, Is.Not.Empty);
                var openBills = new SqliteOpenBillStore(database);
                var orders = new SqliteOrderStore(database);
                var saved = (await openBills.ActiveAsync()).Single();
                Assert.That(saved.State, Is.EqualTo(OpenBillState.Open));
                // The Client's own page is live while this runs and can still touch the saved bill, so a lost CAS
                // is retried with a fresh command id (a durable command rejects a changed payload on replay).
                LanLockBillResult? locked = null;
                for (var attempt = 0; attempt < 10; attempt++)
                {
                    var latest = (await openBills.FindAsync(saved.Id))!;
                    if (latest.State == OpenBillState.PaymentInProgress) { locked = null; break; }
                    locked = await api.LockBillAsync(new(Guid.NewGuid(), saved.Id, latest.Revision));
                    if (locked?.Outcome == LanBillLockOutcome.Applied) break;
                    await Task.Delay(300);
                }
                var bill = (await openBills.FindAsync(saved.Id))!;
                Assert.That(locked?.Outcome ?? LanBillLockOutcome.Applied, Is.EqualTo(LanBillLockOutcome.Applied),
                    $"lock outcome {locked?.Outcome} on revision {bill.Revision}");
                Assert.That(bill.State, Is.EqualTo(OpenBillState.PaymentInProgress));
                await new SqliteSettingsStore(database).SetPaymentSettingsAsync(new(QrEnabled: true,
                    ProviderBankAccountId: "synthetic-e2e-client", ProviderApiTokenReference: PayOsCredentialReferences.ApiKey,
                    ProviderMerchantAccountReference: PayOsCredentialReferences.ChecksumKey));
                var command = new LanCreateQrPaymentCommand(Guid.NewGuid(), bill.Id, bill.Revision);
                var prepared = await orders.PrepareQrAsync(command, actor.UserId, actor.DisplayName, actor.WorkSessionId!);
                Assert.That(prepared.Outcome, Is.EqualTo(LanQrPreparationOutcome.Prepared));
                var shift = await new SqliteWorkSessionStore(database).FindAsync(actor.WorkSessionId!);
                Assert.That(shift, Is.Not.Null);
                Assert.That(shift!.OpeningCash, Is.EqualTo(1_000_000m), "E2eStartupOptions open-shift seeds legitimate opening cash.");
                var cashLedgerBaseline = await new SqliteCashLedgerStore(database).BySessionAsync(actor.WorkSessionId!);
                Assert.That(cashLedgerBaseline, Has.Count.EqualTo(1));
                Assert.That(cashLedgerBaseline.Single().Type, Is.EqualTo(CashMovementType.OpeningCash));
                Assert.That(cashLedgerBaseline.Single().Amount, Is.EqualTo(shift.OpeningCash));
                Assert.That(cashLedgerBaseline.Single().IdempotencyKey, Is.EqualTo($"cash-opening:{shift.Id}"));
                raw = new HttpClient(new HttpClientHandler
                {
                    UseProxy = false, AllowAutoRedirect = false,
                    ServerCertificateCustomValidationCallback = (_, cert, _, _) => cert is not null
                        && CryptographicOperations.FixedTimeEquals(SHA256.HashData(cert.RawData), Convert.FromHexString(pin))
                }) { BaseAddress = origin, Timeout = TimeSpan.FromSeconds(20) };
                var fixture = new QrWebViewFixture
                {
                    Server = server, Client = client, ServerExe = serverExe!, ClientExe = clientExe!, Port = port, Pin = pin,
                    Api = api, Raw = raw, Actor = actor, Bill = bill, Command = command, Preparation = prepared.Preparation!,
                    CashLedgerBaseline = cashLedgerBaseline
                };
                await fixture.LoginRawAsync();
                // Positive native-WebView evidence: the shared sales page rendered from a completed Client load.
                await Assertions.Expect(client.Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync(new() { Timeout = 30000 });
                Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False);
                return fixture;
            }
            catch
            {
                await CaptureFailureAsync(server, client, "qr-fixture-setup");
                raw?.Dispose(); api?.Dispose();
                try { if (client is not null) await client.DisposeAsync(); }
                finally { await server.DisposeAsync(); }
                throw;
            }
        }

        public async Task FundAsync()
        {
            var observed = await new SqliteOrderStore(Database).ApplyQrProviderResultAsync(Command, Preparation.Session.Version,
                new(PaymentAttemptStatus.Succeeded, "synthetic-qr-e2e-link", "synthetic-qr-e2e-transaction",
                    Amount: Preparation.Session.Total, Verification: PaymentVerificationLevel.ProviderApi), Actor.UserId, Actor.WorkSessionId!);
            Assert.That(observed.Outcome, Is.EqualTo(LanQrObservationOutcome.Recorded));
            Assert.That(observed.Session!.Status, Is.EqualTo(PaymentSessionStatus.Paid));
        }

        public async Task RestartBothAsync()
        {
            await Server.RestartAsync(childArguments:
                ["--lan-listen=127.0.0.1", $"--lan-port={Port}", "--e2e-bootstrap", "--e2e-mode=authenticated", "--e2e-lan-qr-settlement"]);
            await Server.Page.GetByPlaceholder("Tìm kiếm sản phẩm...").WaitForAsync(new() { Timeout = 30000 });
            Assert.That(await CertificatePinAsync(Port), Is.EqualTo(Pin), "Restart must preserve the enrolled identity.");
            // Recovery restart: NO intent resets, so the stored settle intent survives and can reconcile.
            await Client.RestartAsync(childArguments: [$"--lan-server={Origin}", $"--lan-cert-sha256={Pin}"]);
            await LoginLanClientAsync(Client);
            Assert.That(await Api.LoginAsync("admin-e2e", "E2e-secure-123!"), Is.True);
            await LoginRawAsync();
            Assert.That((await Api.SessionAsync())!.WorkSessionId, Is.EqualTo(Actor.WorkSessionId));
        }

        public async Task LoginRawAsync(string username = "admin-e2e", string password = "E2e-secure-123!")
        {
            Raw.DefaultRequestHeaders.Authorization = null;
            using var response = await Raw.PostAsJsonAsync("api/v1/login", new { username, password });
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            using var login = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Raw.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.RootElement.GetProperty("token").GetString());
        }

        public async Task LoginLimitedRawAsync()
        {
            var users = new SqliteUserStore(Database);
            var now = DateTimeOffset.Now;
            var role = new RoleRecord("qr-limited-role", "QR limited", "QR LIMITED", "synthetic E2E", true,
                new HashSet<PosPermission> { PosPermission.SalesAccess }, now, now);
            Assert.That((await ((IRoleStore)users).SaveManagedAsync(role, Actor.UserId, PermissionClaimCatalog.EveryPermission, confirmAccessReduction: true)).Success, Is.True);
            Assert.That((await users.SaveManagedAsync(new UserAccount("qr-limited-user", "qr-limited-user", "QR-LIMITED-USER", "QR limited",
                role.Id, role.Name, true, new Pbkdf2PasswordHasher().Hash("E2e-secure-123!"), role.Claims, true, now, now),
                Actor.UserId, PermissionClaimCatalog.EveryPermission)).Success, Is.True);
            await new SqliteWorkSessionStore(Database).SaveAsync(QrShift("qr-limited-shift", "qr-limited-user", UserRole.Cashier));
            await LoginRawAsync("qr-limited-user");
        }

        public async Task LoginOtherActorRawAsync()
        {
            var users = new SqliteUserStore(Database);
            var now = DateTimeOffset.Now;
            Assert.That((await users.SaveManagedAsync(new UserAccount("qr-other-user", "qr-other-user", "QR-OTHER-USER", "QR other",
                UserRole.Administrator, new Pbkdf2PasswordHasher().Hash("E2e-secure-123!"), PermissionClaimCatalog.EveryPermission, true, now, now),
                Actor.UserId, PermissionClaimCatalog.EveryPermission)).Success, Is.True);
            await new SqliteWorkSessionStore(Database).SaveAsync(QrShift("qr-other-shift", "qr-other-user", UserRole.Administrator));
            await LoginRawAsync("qr-other-user");
        }

        public async Task WaitForCommittedAsync()
        {
            var store = new SqliteOpenBillStore(Database);
            for (var attempt = 0; attempt < 200; attempt++)
            {
                if ((await store.FindAsync(Bill.Id))?.State == OpenBillState.Paid) return;
                await Task.Delay(100);
            }
            Assert.Fail("Real Server QR commit did not complete.");
        }

        public async Task<string> CountsAsync(bool includeSchema = false)
        {
            var db = new SQLiteAsyncConnection(Database);
            var counts = new List<string>();
            foreach (var table in new[] { "orders", "payment_sessions", "open_bill_audit", "dining_table_audit_events", "lan_workspace_events",
                "lan_qr_preparation_commands", "lan_qr_settlement_commands" })
            {
                // Observe absent ledgers without creating them. Settlement may initialize
                // its ledger; receipt-only/network-denial checks compare existence as well.
                var exists = await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = ?", table);
                var count = exists == 0 ? 0 : await db.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM {table}");
                counts.Add($"{table}:{count}" + (includeSchema ? $":exists={exists}" : ""));
            }
            return string.Join(",", counts);
        }

        public async Task AssertUnsettledAsync()
        {
            Assert.That((await new SqliteOpenBillStore(Database).FindAsync(Bill.Id))!.State, Is.EqualTo(OpenBillState.PaymentInProgress));
            Assert.That((await new SqliteDiningTableStore(Database).TablesAsync()).Single(t => t.Id == "qr-e2e-table").Status,
                Is.EqualTo(DiningTableStatus.Occupied));
            Assert.That(Scalar<int>(Database, "SELECT COUNT(*) FROM orders WHERE Code=?", Bill.OrderCode), Is.Zero);
            Assert.That(await new SqliteCashLedgerStore(Database).BySessionAsync(Actor.WorkSessionId!), Is.EqualTo(CashLedgerBaseline),
                "QR settlement/recovery must preserve the complete legitimate opening-cash ledger and add no cash effects.");
        }

        public async Task AssertCommittedAsync()
        {
            Assert.That((await new SqliteOpenBillStore(Database).FindAsync(Bill.Id))!.State, Is.EqualTo(OpenBillState.Paid));
            Assert.That((await new SqliteDiningTableStore(Database).TablesAsync()).Single(t => t.Id == "qr-e2e-table").Status,
                Is.EqualTo(DiningTableStatus.NeedsCleaning));
            Assert.That(Scalar<int>(Database, "SELECT COUNT(*) FROM orders WHERE Code=?", Bill.OrderCode), Is.EqualTo(1));
            Assert.That(Scalar<int>(Database, "SELECT COUNT(*) FROM payment_sessions WHERE OrderCode=?", Bill.OrderCode), Is.EqualTo(1));
            Assert.That(Scalar<int>(Database, "SELECT COUNT(*) FROM lan_qr_settlement_commands WHERE CommandId=?", Command.CommandId.ToString("D")), Is.EqualTo(1));
            Assert.That(Scalar<int>(Database, "SELECT COUNT(*) FROM lan_workspace_events WHERE Kind='payment.qr.settled'"), Is.EqualTo(1));
            Assert.That(await new SqliteCashLedgerStore(Database).BySessionAsync(Actor.WorkSessionId!), Is.EqualTo(CashLedgerBaseline),
                "QR settlement/recovery must preserve the complete legitimate opening-cash ledger and add no cash effects.");
            var order = (await new SqliteOrderStore(Database).ByDateAsync(DateOnly.FromDateTime(DateTime.Today))).Single(o => o.Code == Bill.OrderCode);
            Assert.That(order.Total, Is.EqualTo(Preparation.Session.Total));
            Assert.That(order.Payments.Single().Method, Is.EqualTo(PaymentMethod.QrTransfer));
            Assert.That(order.Payments.Single().Amount, Is.EqualTo(order.Total));
        }

        public async Task AssertClientCommittedSnapshotAsync()
        {
            var snapshot = await Api.WorkspaceSnapshotAsync();
            Assert.That(snapshot, Is.Not.Null);
            Assert.That(snapshot!.Bills.Any(item => item.Bill.Id == Bill.Id), Is.False,
                "Committed bill must leave the active Client workspace snapshot.");
            var tombstone = snapshot.Tombstones.Single(item => item.BillId == Bill.Id);
            Assert.That(tombstone.FinalState, Is.EqualTo(OpenBillState.Paid));
            Assert.That(tombstone.FinalRevision, Is.EqualTo(Command.ExpectedBillRevision + 2));
            Assert.That(tombstone.PaymentSessionId, Is.EqualTo(Preparation.Session.Id));
            Assert.That(snapshot.Tables.Tables.Single(table => table.Id == "qr-e2e-table").Status,
                Is.EqualTo(DiningTableStatus.NeedsCleaning));
            // Positive native-WebView evidence: the shared pages only render this from a completed Client load.
            // Raw API state alone does not prove UI consumption.
            await Client.Page.EvaluateAsync("() => Blazor.navigateTo('/bills')");
            await Assertions.Expect(Client.Page.GetByTestId("bill-editor")).ToHaveCountAsync(0, new() { Timeout = 30000 });
            await Assertions.Expect(Client.Page.GetByRole(AriaRole.Button, new() { Name = "Tiếp tục thanh toán", Exact = true })).ToHaveCountAsync(0);
            // The paid bill is gone from the Client's active list, and the shared sales page still mounts.
            await PairFixture.ReopenSalesPageAsync(Client);
            await Assertions.Expect(Client.Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync(new() { Timeout = 30_000 });
            // NeedsCleaning has no status badge in the shared UI and must not become selectable as Available.
            await PairFixture.OpenSharedTableChoicesAsync(Client.Page);
            var choices = Client.Page.Locator("#sales-service-location-list [data-slot='combobox-item']");
            await Assertions.Expect(choices.Filter(new() { HasText = "QR E2E table" })).ToHaveCountAsync(0, new() { Timeout = 20000 });
            await Client.Page.Keyboard.PressAsync("Escape");
            Assert.That(await Client.Page.GetByRole(AriaRole.Button, new() { Name = "QR PayOS", Exact = true }).CountAsync(), Is.Zero);
            Assert.That(await Client.Page.Locator("#blazor-error-ui").IsVisibleAsync(), Is.False);
            Assert.That(File.Exists(Path.Combine(Client.DataDirectory, "pos.db3")), Is.False);
        }

        /// <summary>
        /// The Client's own view of a locked bill: the shared open-bills page offers to continue the payment,
        /// which only renders from authoritative Server state. Replaces the prototype's "Đang thanh toán" badge.
        /// </summary>
        public async Task AssertClientSeesLockedBillAsync()
        {
            await Client.Page.EvaluateAsync("() => Blazor.navigateTo('/bills')");
            var continueButton = Client.Page.GetByRole(AriaRole.Button, new() { Name = "Tiếp tục thanh toán", Exact = true });
            if (await continueButton.CountAsync() == 0)
            {
                // The list loads asynchronously and the editor binds to the first bill.
                await Client.Page.Locator("[data-testid='open-bill']").First.ClickAsync();
            }
            await Assertions.Expect(continueButton).ToBeVisibleAsync(new() { Timeout = 30000 });
            Assert.That(await Client.Page.GetByText("Đã thanh toán", new() { Exact = false }).CountAsync(), Is.Zero);
            Assert.That(await Client.Page.Locator("#blazor-error-ui").IsVisibleAsync(), Is.False);
        }

        public async Task AssertCommittedVisibleInServerHistoryAsync()
        {
            await Server.Page.EvaluateAsync("() => Blazor.navigateTo('/orders')");
            var search = Server.Page.GetByRole(AriaRole.Textbox, new() { Name = "Tìm đơn hàng", Exact = true });
            await search.WaitForAsync();
            await search.FillAsync(Bill.OrderCode);
            await Assertions.Expect(Server.Page.Locator($"button[data-target='order-{Bill.OrderCode}']")).ToBeVisibleAsync();
            await Server.Page.EvaluateAsync("() => Blazor.navigateTo('/history')");
            var historySearch = Server.Page.GetByRole(AriaRole.Textbox, new() { Name = "Tìm giao dịch", Exact = true });
            await historySearch.WaitForAsync();
            await historySearch.FillAsync(Bill.OrderCode);
            await Assertions.Expect(Server.Page.Locator($"button[data-target='history-{Bill.OrderCode}']")).ToBeVisibleAsync();
            await Server.Page.EvaluateAsync("() => Blazor.navigateTo('/reports/daily')");
            await Assertions.Expect(Server.Page.GetByRole(AriaRole.Heading,
                new() { Name = "Báo cáo doanh thu cuối ngày", Exact = true })).ToBeVisibleAsync(new() { Timeout = 30000 });
            var totalText = Preparation.Session.Total.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("vi-VN")) + " ₫";
            ILocator Metric(string label) => Server.Page.Locator("[data-slot='card']")
                .Filter(new() { Has = Server.Page.GetByText(label, new() { Exact = true }) })
                .Locator("[data-slot='card-content'] p");
            await Assertions.Expect(Metric("Doanh thu thuần")).ToHaveTextAsync(totalText);
            await Assertions.Expect(Metric("Đơn hoàn tất")).ToHaveTextAsync("1");
            await Assertions.Expect(Metric("Trung bình / đơn")).ToHaveTextAsync(totalText);
            var qrPayment = Server.Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Chuyển khoản QR" });
            await Assertions.Expect(qrPayment.GetByRole(AriaRole.Cell).Nth(2)).ToHaveTextAsync(totalText);
            var product = Server.Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "QR E2E tea" });
            await Assertions.Expect(product.GetByRole(AriaRole.Cell).Nth(2)).ToHaveTextAsync("1");
            var employee = Server.Page.GetByRole(AriaRole.Row).Filter(new() { HasText = Actor.DisplayName });
            await Assertions.Expect(employee.GetByRole(AriaRole.Cell).Last).ToHaveTextAsync(totalText);
            await Server.Page.GetByRole(AriaRole.Button, new() { Name = "Làm mới", Exact = true }).ClickAsync();
            await Assertions.Expect(Metric("Đơn hoàn tất")).ToHaveTextAsync("1");
            Assert.That(await Server.Page.Locator("#blazor-error-ui").IsVisibleAsync(), Is.False);
        }

        private static async Task CaptureFailureAsync(WebViewApp server, WebViewApp? client, string stage)
        {
            // Synthetic isolated test profiles only. Capture before Dispose deletes them;
            // diagnostic capture failures must not prevent either process being cleaned up.
            foreach (var (app, role) in new[] { (server, "server"), (client, "client") })
            {
                if (app is null) continue;
                try { await app.CaptureAsync($"{stage}-{role}"); }
                catch (Exception error) { TestContext.Progress.WriteLine($"QR {role} failure evidence unavailable: {error.GetType().Name}"); }
            }
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                if (TestContext.CurrentContext.Result.Outcome.Status == NUnit.Framework.Interfaces.TestStatus.Failed)
                    await CaptureFailureAsync(Server, Client, "qr-scenario-failure");
            }
            finally
            {
                Raw.Dispose(); Api.Dispose();
                try { await Client.DisposeAsync(); }
                finally
                {
                    try
                    {
                        await Server.StopForRecoveryAsync();
                        // Close only this isolated fixture's pooled test connection,
                        // after the native authority has stopped; never reset all pools.
                        await new SQLiteAsyncConnection(Database).CloseAsync();
                        await new SQLiteAsyncConnection(Database, SQLiteOpenFlags.ReadWrite |
                            SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache).CloseAsync();
                    }
                    finally { await Server.DisposeAsync(); }
                }
            }
        }
    }
}
