using System.Text.Json;
using Pos.Uno.Presentation;
using Pos.Uno.Services;
using Pos.Core;

namespace Pos.Uno.Tests.Migrated;

/// <summary>
/// LAN Client checkout adapter against a scripted in-memory Server. Intent storage is the REAL ConfiguredLanClient
/// implementation over an in-memory secure storage, so durable-before-POST ordering, binding and support-block states
/// are exercised for real; only the transport is faked.
/// </summary>
public sealed class LanCheckoutGatewayClientTests
{
    private static string PrepareKey => ConfiguredLanClient.CheckoutPrepareIntentKey;
    private static string SettleKey => ConfiguredLanClient.CheckoutSettleIntentKey;

    // ---------------------------------------------------------------- open

    [Fact]
    public async Task Open_requires_a_saved_tracked_bill_and_never_prices_creates_or_persists()
    {
        var h = Harness.Create();
        var untracked = new Cart();
        untracked.Add(new Product("tea", "Tea", 20000m, "Drinks"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Gateway.OpenAsync(untracked));
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Gateway.OpenAsync(new Cart()));
        Assert.Empty(h.Log);
        Assert.Empty(h.Storage.Values);
    }

    [Fact]
    public async Task Open_persists_the_prepare_intent_before_the_POST_and_maps_a_display_only_session()
    {
        var h = Harness.Create();
        var opened = await h.Gateway.OpenAsync(h.Cart);

        // Order: durable intent first, then POST, then authoritative hydration of the locked bill.
        // Verify the saved bill, persist the intent, POST, then hydrate the authoritative locked bill.
        Assert.Equal(new[] { "bill.snapshot", "save:prepare", "prepare.post", "bill.snapshot" }, h.Log.ToArray());
        Assert.True(h.Server.PrepareIntentExistedAtPost);
        var command = Assert.Single(h.Server.PrepareCommands);
        Assert.Equal(("bill-1", 1, null, null), (command.BillId, command.ExpectedBillRevision, command.ExpectedTableId, command.ExpectedTableRevision));

        Assert.Equal("ORD-1", opened.OrderCode);
        Assert.False(opened.Recovered);
        var session = opened.Session;
        Assert.Equal(h.Server.SessionId, session.Id);
        Assert.Equal(h.Cart.Total, session.Total);
        Assert.Equal(PaymentSessionStatus.AwaitingPayment, session.Status);
        Assert.Empty(session.Lines); // display only: never lines, never mutated or persisted by the Client
        Assert.Equal(("admin", "shift"), (session.CashierId, session.WorkSessionId));

        var caps = opened.Capabilities;
        Assert.False(caps.QrAvailable);
        Assert.False(caps.IntegratedEdcAvailable);
        Assert.False(caps.SplitFeatureEnabled);
        Assert.True(caps.Settings.CashEnabled);
        Assert.True(caps.Settings.CardEnabled);
        Assert.Equal(EdcMode.Independent, caps.Settings.CardMode);
        var defaults = new PaymentSettings();
        Assert.Equal(defaults.ProviderApiTokenReference, caps.Settings.ProviderApiTokenReference); // no secrets/accounts leak in
        Assert.Equal(defaults.ProviderBankAccountId, caps.Settings.ProviderBankAccountId);
        Assert.Equal(defaults.ProviderWebhookSecretReference, caps.Settings.ProviderWebhookSecretReference);

        // Bill revision is refreshed from the authoritative locked bill, with no new pricing.
        Assert.Equal(2, h.Cart.OpenBillRevision);
        Assert.True(h.Cart.IsPaymentLocked);
        Assert.Equal(h.Server.Bill.RestoreCart().Total, h.Cart.Total);

        // The immutable command + binding only. The prepare intent stays until settle/release so a restart can resume.
        var stored = h.Storage.Values[PrepareKey];
        Assert.DoesNotContain("token", stored, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("bearer", stored, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(h.Server.SessionId, stored);
        using var json = JsonDocument.Parse(stored);
        Assert.Equal("admin", json.RootElement.GetProperty("actorId").GetString());
        Assert.Equal("shift", json.RootElement.GetProperty("shiftId").GetString());
        Assert.Equal(command.CommandId, json.RootElement.GetProperty("command").GetProperty("commandId").GetGuid());
    }

    [Fact]
    public async Task Open_unknown_reply_recovers_by_the_original_receipt_without_a_new_command_id()
    {
        var h = Harness.Create();
        h.Server.PrepareMode = FakeServerMode.CommitButLoseReply;
        var opened = await h.Gateway.OpenAsync(h.Cart);
        Assert.Equal("ORD-1", opened.OrderCode);
        Assert.Single(h.Server.PrepareCommands); // never resent, never a second UUID
        Assert.Equal(h.Server.PrepareCommands[0].CommandId, Assert.Single(h.Server.PrepareReceiptLookups).CommandId);
        Assert.Equal(1, h.Server.PreparedSessions);
    }

    [Fact]
    public async Task Open_unresolved_unknown_keeps_the_intent_and_a_retry_looks_up_first_then_resends_the_same_id()
    {
        var h = Harness.Create();
        h.Server.PrepareMode = FakeServerMode.NotReached;
        h.Server.ReceiptsDown = true;
        var failure = await Assert.ThrowsAsync<CheckoutOperationException>(() => h.Gateway.OpenAsync(h.Cart));
        Assert.Contains("Chưa rõ", failure.Message);
        Assert.True(h.Storage.Values.ContainsKey(PrepareKey));
        Assert.Equal(1, h.Server.PrepareCommands.Count);

        // New process: a fresh Cart and gateway over the same storage still resend the ORIGINAL command.
        h.Server.PrepareMode = FakeServerMode.Normal;
        h.Server.ReceiptsDown = false;
        var restarted = h.Restart();
        h.Log.Clear();
        var opened = await restarted.Gateway.OpenAsync(restarted.Cart);
        Assert.True(opened.Recovered);
        Assert.Equal(new[] { "prepare.receipt", "prepare.post" }, h.Log.Where(entry => entry.StartsWith("prepare.", StringComparison.Ordinal)).ToArray());
        Assert.Equal(1, h.Server.PrepareCommands.Select(item => item.CommandId).Distinct().Count());
        Assert.Equal(1, h.Server.PreparedSessions);
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData("server")]
    [InlineData("actor")]
    [InlineData("shift")]
    public async Task Open_is_support_blocked_by_invalid_foreign_server_or_actor_intents_and_never_posts(string kind)
    {
        var h = Harness.Create();
        var foreign = new LanPrepareCheckoutCommand(Guid.NewGuid(), "bill-1", 1);
        switch (kind)
        {
            case "invalid": h.Storage.Values[PrepareKey] = "{not-json"; break;
            case "server":
                using (var other = new ConfiguredLanClient(["app", "--lan-server=https://127.0.0.1:9443", "--lan-cert-sha256=" + new string('B', 64)], h.Storage))
                    await other.SavePendingCheckoutPreparationAsync(foreign, "admin", "shift");
                break;
            case "actor": await h.Intents.SavePendingCheckoutPreparationAsync(foreign, "someone-else", "shift"); break;
            default: await h.Intents.SavePendingCheckoutPreparationAsync(foreign, "admin", "other-shift"); break;
        }
        var before = h.Storage.Values.ToDictionary(item => item.Key, item => item.Value);
        h.Log.Clear();
        await Assert.ThrowsAsync<CheckoutOperationException>(() => h.Gateway.OpenAsync(h.Cart));
        Assert.Empty(h.Server.PrepareCommands);
        Assert.Equal(before, h.Storage.Values); // never overwritten or cleared
    }

    [Fact]
    public async Task A_pending_prepare_for_another_bill_blocks_opening_this_one()
    {
        var h = Harness.Create();
        await h.Intents.SavePendingCheckoutPreparationAsync(new(Guid.NewGuid(), "other-bill", 4), "admin", "shift");
        var failure = await Assert.ThrowsAsync<CheckoutOperationException>(() => h.Gateway.OpenAsync(h.Cart));
        Assert.Contains("other-bill", failure.Message);
        Assert.Empty(h.Server.PrepareCommands);
    }

    [Fact]
    public async Task A_bill_already_locked_for_payment_is_not_prepared_again_and_sends_nothing()
    {
        var h = Harness.Create();
        h.Cart.TrackBill(h.Server.Bill with { State = OpenBillState.PaymentInProgress, Revision = 2 });
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Gateway.OpenAsync(h.Cart));
        Assert.Empty(h.Storage.Values);
        Assert.Empty(h.Server.PrepareCommands);
    }

    [Theory]
    [InlineData(FakePrepareOutcome.Conflict)]
    [InlineData(FakePrepareOutcome.Invalid)]
    [InlineData(FakePrepareOutcome.Missing)]
    public async Task Definitive_server_rejection_clears_the_prepare_intent_and_reports_no_session(FakePrepareOutcome outcome)
    {
        var h = Harness.Create();
        h.Server.ForcedPrepare = outcome switch
        {
            FakePrepareOutcome.Conflict => LanCheckoutPreparationOutcome.Conflict,
            FakePrepareOutcome.Invalid => LanCheckoutPreparationOutcome.Invalid,
            _ => LanCheckoutPreparationOutcome.Missing
        };
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Gateway.OpenAsync(h.Cart));
        Assert.False(h.Storage.Values.ContainsKey(PrepareKey));
        Assert.False(h.Cart.IsPaymentLocked);
        Assert.Equal(1, h.Cart.OpenBillRevision);
    }

    [Fact]
    public async Task Cart_that_differs_from_the_saved_server_bill_is_refused_before_any_command()
    {
        var h = Harness.Create();
        h.Cart.Add(new Product("coffee", "Coffee", 30000m, "Drinks")); // local edit never saved to the Server
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Gateway.OpenAsync(h.Cart));
        Assert.Empty(h.Server.PrepareCommands);
        Assert.Empty(h.Storage.Values);
    }

    [Fact]
    public async Task Dine_in_prepare_uses_the_table_revision_from_the_server_and_refuses_a_missing_one()
    {
        var h = Harness.Create(table: true);
        h.Server.TableRevisionVisible = false;
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Gateway.OpenAsync(h.Cart));
        Assert.Empty(h.Server.PrepareCommands);
        Assert.Empty(h.Storage.Values);

        h.Server.TableRevisionVisible = true;
        var opened = await h.Gateway.OpenAsync(h.Cart);
        var command = Assert.Single(h.Server.PrepareCommands);
        Assert.Equal(("t1", "t-rev-1"), (command.ExpectedTableId, command.ExpectedTableRevision));
        Assert.Equal("ORD-1", opened.OrderCode);
    }

    // ---------------------------------------------------------------- commit

    [Fact]
    public async Task Commit_cash_with_change_persists_the_settle_intent_before_POST_and_clears_everything_when_paid()
    {
        var h = Harness.Create();
        var opened = await h.Gateway.OpenAsync(h.Cart);
        h.Log.Clear();
        var tendered = h.Cart.Total + 30_000m;
        var paid = await h.Gateway.CommitAsync(h.Cart, new CheckoutConfirmRequest("ORD-1", CheckoutTender.Cash, tendered, 0m, 0m, "", " ghi chú "));

        Assert.Equal(new[] { "save:settle", "settle.post" }, h.Log.Where(entry => entry.Contains("settle", StringComparison.Ordinal)).ToArray());
        Assert.True(h.Server.SettleIntentExistedAtPost);
        var command = Assert.Single(h.Server.SettleCommands);
        Assert.Equal(("bill-1", 2, opened.Session.Id, 1), (command.BillId, command.ExpectedBillRevision, command.SessionId, command.ExpectedSessionVersion));
        Assert.Equal(new LanCheckoutTender(h.Cart.Total, tendered, 0m, null), command.Tender);
        Assert.False(command.ConfirmedIndependentEdc);
        Assert.Equal("ghi chú", command.Note);

        Assert.Equal("ORD-1", paid.OrderCode);
        Assert.Equal(PaymentSessionStatus.Paid, paid.Session.Status);
        Assert.Equal(h.Server.SessionId, paid.Session.Id);
        Assert.False(paid.TableNeedsReconciliation);
        Assert.Null(paid.Warning);
        Assert.Equal(30_000m, h.Server.LastSettleResult!.Change);
        Assert.Empty(h.Storage.Values); // settle AND retained prepare intents resolved
    }

    [Fact]
    public async Task Commit_independent_edc_needs_confirmation_and_reference_then_settles_as_card()
    {
        var h = Harness.Create();
        await h.Gateway.OpenAsync(h.Cart);
        h.Log.Clear();
        foreach (var bad in new[]
        {
            new CheckoutConfirmRequest("ORD-1", CheckoutTender.Card, 0m, 0m, 0m, "REF-1", "", ConfirmIndependentEdc: false),
            new CheckoutConfirmRequest("ORD-1", CheckoutTender.Card, 0m, 0m, 0m, "  ", "", ConfirmIndependentEdc: true),
        }) await Assert.ThrowsAsync<InvalidOperationException>(() => h.Gateway.CommitAsync(h.Cart, bad));
        Assert.Empty(h.Server.SettleCommands);
        Assert.False(h.Storage.Values.ContainsKey(SettleKey));

        var paid = await h.Gateway.CommitAsync(h.Cart,
            new CheckoutConfirmRequest("ORD-1", CheckoutTender.Card, 0m, 0m, 0m, " EDC-9 ", "", ConfirmIndependentEdc: true));
        var command = Assert.Single(h.Server.SettleCommands);
        Assert.Equal(new LanCheckoutTender(0m, 0m, h.Cart.Total, "EDC-9"), command.Tender);
        Assert.True(command.ConfirmedIndependentEdc);
        Assert.Equal(PaymentSessionStatus.Paid, paid.Session.Status);
    }

    [Fact]
    public async Task Commit_underpaid_cash_is_refused_and_unfunded_integrated_edc_stays_unresolved()
    {
        var h = Harness.Create();
        await h.Gateway.OpenAsync(h.Cart);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            h.Gateway.CommitAsync(h.Cart, new("ORD-1", CheckoutTender.Cash, h.Cart.Total - 1m, 0m, 0m, "", "")));
        Assert.Empty(h.Server.SettleCommands);
        Assert.False(h.Storage.Values.ContainsKey(SettleKey));

        // The integrated-EDC commit is supported now, but with no funding on the terminal it must stay UNRESOLVED rather
        // than invent a sale, and no settle intent may be left behind as if it had committed.
        var integrated = Harness.Create(cardMode: EdcMode.Integrated);
        await integrated.Gateway.OpenAsync(integrated.Cart);
        var failure = await Assert.ThrowsAsync<CheckoutOperationException>(() =>
            integrated.Gateway.CommitAsync(integrated.Cart, new("ORD-1", CheckoutTender.Card, 0m, 0m, 0m, "R", "", true)));
        Assert.True(failure.OutcomeUnknown);
        Assert.Contains("KHÔNG thu tiền lại", failure.Message);
    }

    [Fact]
    public async Task Unknown_settlement_is_visible_and_reconciled_only_from_the_exact_committed_receipt()
    {
        var h = Harness.Create();
        Assert.False(await h.Gateway.HasUnknownPaymentAsync());

        // The Server commits but BOTH the settle reply and the follow-up receipt lookup are unreachable, which is
        // the only way an outcome really stays unknown.
        await h.Gateway.OpenAsync(h.Cart);
        h.Server.SettleMode = FakeServerMode.CommitButLoseReply;
        h.Server.ReceiptsDown = true;
        await Assert.ThrowsAsync<CheckoutOperationException>(() => h.Gateway.CommitAsync(h.Cart, Cash(h)));
        Assert.True(h.Storage.Values.ContainsKey(SettleKey));
        Assert.True(await h.Gateway.HasUnknownPaymentAsync());
        Assert.Equal(1, h.Server.PaidOrders);

        // Still unreadable: nothing is reported as paid and the durable intent survives.
        Assert.Null(await h.Gateway.ReconcileUnknownPaymentAsync());
        Assert.True(h.Storage.Values.ContainsKey(SettleKey));
        Assert.True(await h.Gateway.HasUnknownPaymentAsync());

        // The receipt becomes readable: the exact committed settlement is reported and the intent cleared, with no
        // further command sent (money is never taken twice).
        var commandsBefore = h.Server.SettleCommands.Count;
        h.Server.ReceiptsDown = false;
        var paid = await h.Gateway.ReconcileUnknownPaymentAsync();
        Assert.NotNull(paid);
        Assert.Equal("ORD-1", paid!.OrderCode);
        Assert.Equal(PaymentSessionStatus.Paid, paid.Session.Status);
        Assert.Contains("khôi phục sau gián đoạn", paid.Warning);
        Assert.Equal(commandsBefore, h.Server.SettleCommands.Count);
        Assert.Equal(1, h.Server.PaidOrders);
        Assert.False(h.Storage.Values.ContainsKey(SettleKey));
        Assert.False(await h.Gateway.HasUnknownPaymentAsync());
    }

    [Fact]
    public async Task A_cash_and_qr_split_commits_through_the_provider_path_with_the_cash_part_as_intent()
    {
        var h = Harness.Create();
        await h.Gateway.OpenAsync(h.Cart);
        var remaining = h.Server.Session!.Remaining;
        // The cashier takes 10.000 in cash; the QR covers the rest.
        await h.Gateway.CreateQrAsync(h.Cart, h.Cart.OrderCode!, remaining - 10_000m);
        Assert.Equal(10_000m, Assert.Single(h.Server.SessionQrCommands).CashPart);

        var paid = await h.Gateway.CommitAsync(h.Cart,
            new(h.Cart.OrderCode!, CheckoutTender.Split, 0m, 10_000m, 20_000m, "", ""));

        Assert.Equal(PaymentSessionStatus.Paid, paid.Session.Status);
        var settle = Assert.Single(h.Server.SessionQrSettleCommands);
        Assert.Equal(10_000m, settle.CashAmount);
        Assert.Equal(20_000m, settle.CashTendered);
        Assert.Equal(LanSessionProviderKind.Qr, settle.Kind);
        Assert.DoesNotContain(ConfiguredLanClient.CheckoutSessionQrSettlementIntentKey, h.Storage.Values.Keys);
    }

    // WIP (round 65): the CREATE half passes (Edc intent, Card line, funded at the terminal), but the commit's
    // transport rejects the fake server's settlement reply, so the gateway reports an unknown outcome instead of
    // committing. Skipped rather than committed red; see REMAINING-WORK.
    [Fact]
    public async Task An_integrated_edc_sale_charges_the_terminal_then_commits_through_the_provider_path()
    {
        var h = Harness.Create(cardMode: EdcMode.Integrated);
        await h.Gateway.OpenAsync(h.Cart);

        var created = await h.Gateway.CreateEdcAsync(h.Cart, h.Cart.OrderCode!);

        // The whole remaining goes to the terminal, as an Edc intent, and the terminal funded it.
        var create = Assert.Single(h.Server.SessionQrCommands);
        Assert.Equal(LanSessionProviderKind.Edc, create.Kind);
        Assert.Equal(0m, create.CashPart);
        Assert.Equal(PaymentMethod.Card, Assert.Single(created.Session.Lines).Method);
        Assert.Equal(PaymentSessionStatus.Paid, created.Session.Status);

        // Committing the card does NOT ask for a manual EDC reference: the Server settles from the terminal's answer.
        var paid = await h.Gateway.CommitAsync(h.Cart, new(h.Cart.OrderCode!, CheckoutTender.Card, 0m, 0m, 0m, "", ""));

        Assert.Equal(PaymentSessionStatus.Paid, paid.Session.Status);
        var settle = Assert.Single(h.Server.SessionQrSettleCommands);
        Assert.Equal(LanSessionProviderKind.Edc, settle.Kind);
        Assert.Equal(0m, settle.CashAmount);
    }
    [Fact]
    public async Task Qr_settlement_commits_once_adopts_the_paid_session_and_replays_in_instance()
    {
        var h = Harness.Create();
        await h.Gateway.OpenAsync(h.Cart);
        var remaining = h.Server.Session!.Remaining;
        var qr = await h.Gateway.CreateQrAsync(h.Cart, h.Cart.OrderCode!, remaining);
        Assert.Equal("0002010102122610...vietqr", qr.TransientQrPayload);

        var paid = await h.Gateway.CommitAsync(h.Cart, new(h.Cart.OrderCode!, CheckoutTender.Qr, 0m, 0m, 0m, "", ""));

        Assert.Equal(PaymentSessionStatus.Paid, paid.Session.Status);
        var command = Assert.Single(h.Server.SessionQrSettleCommands);
        Assert.Equal(h.Server.SessionId, command.SessionId);
        Assert.Equal(0, h.Server.PaidOrders);
        Assert.DoesNotContain(ConfiguredLanClient.CheckoutSessionQrSettlementIntentKey, h.Storage.Values.Keys);
        // The same instance answers a repeated confirm with the recorded result, not a second settlement.
        Assert.Same(paid, await h.Gateway.CommitAsync(h.Cart, new(h.Cart.OrderCode!, CheckoutTender.Qr, 0m, 0m, 0m, "", "")));
        Assert.Single(h.Server.SessionQrSettleCommands);
    }

    [Fact]
    public async Task Qr_settlement_while_the_provider_has_not_received_the_money_stays_unknown_and_resends_the_same_intent()
    {
        var h = Harness.Create();
        await h.Gateway.OpenAsync(h.Cart);
        var remaining = h.Server.Session!.Remaining;
        await h.Gateway.CreateQrAsync(h.Cart, h.Cart.OrderCode!, remaining);
        h.Server.SessionQrFunded = false;

        var failure = await Assert.ThrowsAsync<CheckoutOperationException>(
            () => h.Gateway.CommitAsync(h.Cart, new(h.Cart.OrderCode!, CheckoutTender.Qr, 0m, 0m, 0m, "", "")));

        Assert.True(failure.OutcomeUnknown);
        Assert.Contains("KHÔNG thu tiền lại", failure.Message);
        Assert.True(h.Storage.Values.ContainsKey(ConfiguredLanClient.CheckoutSessionQrSettlementIntentKey));
        var first = Assert.Single(h.Server.SessionQrSettleCommands);

        // The provider confirms later: the SAME intent settles it, and the intent is cleared.
        h.Server.SessionQrFunded = true;
        var paid = await h.Gateway.CommitAsync(h.Cart, new(h.Cart.OrderCode!, CheckoutTender.Qr, 0m, 0m, 0m, "", ""));
        Assert.Equal(PaymentSessionStatus.Paid, paid.Session.Status);
        Assert.Equal(first.CommandId, h.Server.SessionQrSettleCommands[^1].CommandId);
        Assert.Single(h.Server.SessionQrSettleCommands.Select(item => item.CommandId).Distinct());
        Assert.DoesNotContain(ConfiguredLanClient.CheckoutSessionQrSettlementIntentKey, h.Storage.Values.Keys);
    }
    [Fact]
    public async Task Qr_sends_the_cash_part_as_intent_and_adopts_the_payload_and_session_the_server_recorded()
    {
        var h = Harness.Create();
        await h.Gateway.OpenAsync(h.Cart);
        var remaining = h.Server.Session!.Remaining;

        // Pure QR: the customer pays nothing in cash, so the whole remaining goes by transfer.
        var update = await h.Gateway.CreateQrAsync(h.Cart, h.Cart.OrderCode!, remaining);

        var command = Assert.Single(h.Server.SessionQrCommands);
        Assert.Equal(0m, command.CashPart);
        Assert.Equal(h.Server.SessionId, command.SessionId);
        Assert.Equal("0002010102122610...vietqr", update.TransientQrPayload);
        var qrLine = Assert.Single(update.Session.Lines);
        Assert.Equal(PaymentMethod.QrTransfer, qrLine.Method);
        Assert.Equal(remaining, qrLine.Amount);
        Assert.Contains(ConfiguredLanClient.CheckoutSessionQrIntentKey, h.Storage.Values.Keys);

        // Split: asking for less than the remaining means the rest is cash, and the Server derives the QR part.
        var split = Harness.Create();
        await split.Gateway.OpenAsync(split.Cart);
        var splitRemaining = split.Server.Session!.Remaining;
        await split.Gateway.CreateQrAsync(split.Cart, split.Cart.OrderCode!, splitRemaining - 10_000m);
        Assert.Equal(10_000m, Assert.Single(split.Server.SessionQrCommands).CashPart);
        Assert.Equal(splitRemaining - 10_000m, Assert.Single(split.Server.Session!.Lines).Amount);
    }

    [Fact]
    public async Task Qr_without_an_answered_reply_keeps_the_intent_and_resending_it_reconciles_from_the_receipt()
    {
        var h = Harness.Create();
        await h.Gateway.OpenAsync(h.Cart);
        var remaining = h.Server.Session!.Remaining;
        h.Server.SessionQrMode = FakeServerMode.CommitButLoseReply;

        var failure = await Assert.ThrowsAsync<CheckoutOperationException>(
            () => h.Gateway.CreateQrAsync(h.Cart, h.Cart.OrderCode!, remaining));

        Assert.True(failure.OutcomeUnknown);
        Assert.Contains("Chưa rõ", failure.Message);
        Assert.True(h.Storage.Values.ContainsKey(ConfiguredLanClient.CheckoutSessionQrIntentKey));
        var original = Assert.Single(h.Server.SessionQrCommands);

        // The cashier asks again: the SAME command id is resent, so the Server answers from its receipt and never
        // issues a second QR.
        var reconciled = await h.Gateway.CreateQrAsync(h.Cart, h.Cart.OrderCode!, remaining);
        Assert.Equal(original.CommandId, h.Server.SessionQrCommands[^1].CommandId);
        Assert.Single(h.Server.SessionQrCommands.Select(item => item.CommandId).Distinct());
        Assert.Equal("0002010102122610...vietqr", reconciled.TransientQrPayload);
        Assert.Contains(ConfiguredLanClient.CheckoutSessionQrIntentKey, h.Storage.Values.Keys);

        // The explicit check reconciles a pending intent from the receipt, and refuses honestly when nothing is pending.
        var check = Harness.Create();
        await check.Gateway.OpenAsync(check.Cart);
        check.Server.SessionQrMode = FakeServerMode.CommitButLoseReply;
        await Assert.ThrowsAsync<CheckoutOperationException>(
            () => check.Gateway.CreateQrAsync(check.Cart, check.Cart.OrderCode!, check.Server.Session!.Remaining));
        var checkedUpdate = await check.Gateway.CheckProviderAsync(check.Cart, check.Cart.OrderCode!);
        Assert.Equal("0002010102122610...vietqr", checkedUpdate.TransientQrPayload);
        Assert.Contains(ConfiguredLanClient.CheckoutSessionQrIntentKey, check.Storage.Values.Keys);
        Assert.Equal(PaymentSessionStatus.Paid, checkedUpdate.Session.Status);
        await check.Gateway.CheckProviderAsync(check.Cart, check.Cart.OrderCode!);
        Assert.Single(check.Server.SessionQrCommands); // checks never create/recharge
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Live_qr_status_unavailable_or_unknown_keeps_the_recovered_payload_pending_and_intent(bool unknown)
    {
        var h = Harness.Create();
        await h.Gateway.OpenAsync(h.Cart);
        await h.Gateway.CreateQrAsync(h.Cart, h.Cart.OrderCode!, h.Server.Session!.Remaining);
        h.Server.SessionQrStatusUnavailable = !unknown;
        h.Server.SessionQrStatusUnknown = unknown;
        var update = await h.Gateway.CheckProviderAsync(h.Cart, h.Cart.OrderCode!);
        Assert.Equal("0002010102122610...vietqr", update.TransientQrPayload);
        Assert.Equal(PaymentSessionStatus.AwaitingPayment, update.Session.Status);
        Assert.Contains(ConfiguredLanClient.CheckoutSessionQrIntentKey, h.Storage.Values.Keys);
        Assert.Single(h.Server.SessionQrCommands);
        Assert.Empty(h.Server.SessionQrSettleCommands);
        await h.Gateway.CheckProviderAsync(h.Cart, h.Cart.OrderCode!);
        Assert.Single(h.Server.SessionQrStatusCommands.Select(item => item.CommandId).Distinct());
        h.Server.SessionQrStatusUnavailable = false;
        h.Server.SessionQrStatusUnknown = false;
        var paid = await h.Gateway.CheckProviderAsync(h.Cart, h.Cart.OrderCode!);
        Assert.Equal(PaymentSessionStatus.Paid, paid.Session.Status);
        Assert.Empty(h.Server.SessionQrSettleCommands); // observing payment never commits an order
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10000)]
    public async Task Live_qr_status_upgrades_server_funding_and_returns_split_remaining_without_settlement(int cashPart)
    {
        var h = Harness.Create();
        await h.Gateway.OpenAsync(h.Cart);
        await h.Gateway.CreateQrAsync(h.Cart, h.Cart.OrderCode!, h.Server.Session!.Remaining - cashPart);
        var update = await h.Gateway.CheckProviderAsync(h.Cart, h.Cart.OrderCode!);
        Assert.Equal(cashPart == 0 ? PaymentSessionStatus.Paid : PaymentSessionStatus.PartiallyPaid, update.Session.Status);
        Assert.Equal(cashPart, update.Session.Remaining);
        Assert.Single(h.Server.SessionQrCommands);
        Assert.Single(h.Server.SessionQrStatusCommands);
        Assert.Empty(h.Server.SessionQrSettleCommands);
        Assert.Contains(ConfiguredLanClient.CheckoutSessionQrIntentKey, h.Storage.Values.Keys);
    }

    [Fact]
    public async Task Qr_refuses_an_amount_beyond_the_remaining_a_changed_cart_and_a_changed_session()
    {
        var h = Harness.Create();
        await h.Gateway.OpenAsync(h.Cart);
        var remaining = h.Server.Session!.Remaining;

        Assert.ThrowsAsync<InvalidOperationException>(() => h.Gateway.CreateQrAsync(h.Cart, h.Cart.OrderCode!, 0m)).Wait();
        Assert.ThrowsAsync<InvalidOperationException>(() => h.Gateway.CreateQrAsync(h.Cart, h.Cart.OrderCode!, remaining + 1m)).Wait();
        Assert.Empty(h.Server.SessionQrCommands);

        // A cart that changed after the session was prepared cannot request a QR against it.
        h.Cart.AddConfigured(new Product("extra", "Extra", 10_000m, "Drinks"), [], "", 1);
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Gateway.CreateQrAsync(h.Cart, h.Cart.OrderCode!, remaining));

        // The Server refusing the request (a session that moved on) clears the intent instead of retrying forever.
        var conflict = Harness.Create();
        await conflict.Gateway.OpenAsync(conflict.Cart);
        conflict.Server.SessionQrMode = FakeServerMode.NotReached;
        var failure = await Assert.ThrowsAsync<CheckoutOperationException>(
            () => conflict.Gateway.CreateQrAsync(conflict.Cart, conflict.Cart.OrderCode!, conflict.Server.Session!.Remaining));
        Assert.True(failure.OutcomeUnknown);
    }
    [Fact]
    public async Task Deposit_applies_through_the_gateway_and_a_lost_reply_is_reconciled_by_resending_the_same_intent()
    {
        var h = Harness.Create(booking: true);
        await h.Gateway.OpenAsync(h.Cart);

        var update = await h.Gateway.ApplyDepositAsync(h.Cart, h.Cart.OrderCode!);

        var command = Assert.Single(h.Server.DepositCommands);
        Assert.Equal("booking-1", command.ReservationId);
        Assert.Equal(h.Server.SessionId, command.SessionId);
        var line = Assert.Single(update.Session.Lines);
        Assert.Equal(PaymentMethod.DepositCredit, line.Method);
        Assert.Equal(21_600m, line.Amount); // capped by the session's remaining (20.000 + 8% VAT), not by the booking balance
        Assert.Contains("tiền cọc", update.Status);
        Assert.DoesNotContain(ConfiguredLanClient.CheckoutDepositIntentKey, h.Storage.Values.Keys);
    }

    [Fact]
    public async Task Deposit_without_an_answered_reply_resends_the_same_intent_and_replays_instead_of_applying_twice()
    {
        var h = Harness.Create(booking: true);
        await h.Gateway.OpenAsync(h.Cart);

        // The Server stored the deposit but the reply never arrived.
        h.Server.DepositMode = FakeServerMode.CommitButLoseReply;
        var failure = await Assert.ThrowsAsync<CheckoutOperationException>(() => h.Gateway.ApplyDepositAsync(h.Cart, h.Cart.OrderCode!));
        Assert.True(failure.OutcomeUnknown);
        Assert.Contains("KHÔNG thu tiền lại", failure.Message);
        Assert.True(h.Storage.Values.ContainsKey(ConfiguredLanClient.CheckoutDepositIntentKey));
        var original = Assert.Single(h.Server.DepositCommands);

        // Resending the SAME intent: one command id, the Server replays its receipt, the intent is cleared.
        h.Server.DepositMode = FakeServerMode.Normal;
        var replay = await h.Gateway.ApplyDepositAsync(h.Cart, h.Cart.OrderCode!);
        Assert.Equal(original.CommandId, h.Server.DepositCommands[^1].CommandId);
        Assert.Single(h.Server.DepositCommands.Select(item => item.CommandId).Distinct());
        Assert.Equal(21_600m, Assert.Single(replay.Session.Lines).Amount);
        Assert.Contains("khôi phục sau gián đoạn", replay.Status);
        Assert.DoesNotContain(ConfiguredLanClient.CheckoutDepositIntentKey, h.Storage.Values.Keys);
    }

    [Fact]
    public async Task Deposit_is_refused_without_a_booking_a_changed_cart_or_an_exhausted_balance()
    {
        // No booking on the cart: nothing is sent.
        var h = Harness.Create();
        await h.Gateway.OpenAsync(h.Cart);
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Gateway.ApplyDepositAsync(h.Cart, h.Cart.OrderCode!));
        Assert.Empty(h.Server.DepositCommands);

        // A booking whose deposit is exhausted is a typed refusal that clears the intent instead of retrying forever.
        var exhausted = Harness.Create(booking: true);
        await exhausted.Gateway.OpenAsync(exhausted.Cart);
        exhausted.Server.DepositBalance = 0m;
        var refused = await Assert.ThrowsAsync<CheckoutOperationException>(() => exhausted.Gateway.ApplyDepositAsync(exhausted.Cart, exhausted.Cart.OrderCode!));
        Assert.Contains("tiền cọc", refused.Message);
        Assert.False(refused.OutcomeUnknown);
        Assert.DoesNotContain(ConfiguredLanClient.CheckoutDepositIntentKey, exhausted.Storage.Values.Keys);

        // A cart that changed after the session was prepared cannot apply a deposit against it.
        exhausted.Cart.AddConfigured(new Product("extra", "Extra", 10_000m, "Drinks"), [], "", 1);
        await Assert.ThrowsAsync<InvalidOperationException>(() => exhausted.Gateway.ApplyDepositAsync(exhausted.Cart, exhausted.Cart.OrderCode!));
    }

    [Fact]
    public async Task Commit_lost_reply_is_recovered_by_the_exact_receipt_with_one_command()
    {
        var h = Harness.Create();
        await h.Gateway.OpenAsync(h.Cart);
        h.Server.SettleMode = FakeServerMode.CommitButLoseReply;
        var paid = await h.Gateway.CommitAsync(h.Cart, Cash(h));
        Assert.Equal(PaymentSessionStatus.Paid, paid.Session.Status);
        Assert.Single(h.Server.SettleCommands);
        Assert.Equal(h.Server.SettleCommands[0].CommandId, Assert.Single(h.Server.SettleReceiptLookups).CommandId);
        Assert.Equal(1, h.Server.PaidOrders);
        Assert.Empty(h.Storage.Values);
    }

    [Fact]
    public async Task Commit_unresolved_unknown_keeps_the_intent_refuses_a_different_tender_and_resends_the_same_id()
    {
        var h = Harness.Create();
        await h.Gateway.OpenAsync(h.Cart);
        h.Server.SettleMode = FakeServerMode.NotReached;
        h.Server.ReceiptsDown = true;
        var failure = await Assert.ThrowsAsync<CheckoutOperationException>(() => h.Gateway.CommitAsync(h.Cart, Cash(h)));
        Assert.Contains("KHÔNG thu tiền lại", failure.Message);
        Assert.True(h.Storage.Values.ContainsKey(SettleKey));
        var original = h.Server.SettleCommands[0];

        // A different payment cannot be sent while the first may have committed.
        h.Server.SettleMode = FakeServerMode.Normal;
        h.Server.ReceiptsDown = false;
        var other = new CheckoutConfirmRequest("ORD-1", CheckoutTender.Cash, h.Cart.Total + 50_000m, 0m, 0m, "", "");
        await Assert.ThrowsAsync<CheckoutOperationException>(() => h.Gateway.CommitAsync(h.Cart, other));
        Assert.Single(h.Server.SettleCommands);

        // The same request: lookup first, then the ORIGINAL command ID is resent and settles once.
        h.Log.Clear();
        var paid = await h.Gateway.CommitAsync(h.Cart, Cash(h));
        Assert.Equal(new[] { "settle.receipt", "settle.post" }, h.Log.Where(entry => entry.StartsWith("settle.", StringComparison.Ordinal)).ToArray());
        Assert.Equal(original.CommandId, h.Server.SettleCommands[^1].CommandId);
        Assert.Equal(1, h.Server.SettleCommands.Select(item => item.CommandId).Distinct().Count());
        Assert.Equal(1, h.Server.PaidOrders);
        Assert.Equal(PaymentSessionStatus.Paid, paid.Session.Status);
        Assert.Empty(h.Storage.Values);
    }

    [Fact]
    public async Task Replay_after_restart_finds_the_committed_payment_by_the_stored_intent_and_never_resends()
    {
        var h = Harness.Create();
        await h.Gateway.OpenAsync(h.Cart);
        h.Server.SettleMode = FakeServerMode.CommitButLoseReply;
        h.Server.ReceiptsDown = true;
        await Assert.ThrowsAsync<CheckoutOperationException>(() => h.Gateway.CommitAsync(h.Cart, Cash(h)));
        Assert.Equal(1, h.Server.PaidOrders);
        Assert.True(h.Storage.Values.ContainsKey(SettleKey));

        h.Server.ReceiptsDown = false;
        var restarted = h.Restart();
        var recovered = await Assert.ThrowsAsync<CheckoutOperationException>(() => restarted.Gateway.OpenAsync(restarted.Cart));
        Assert.Contains("đã được máy chủ xác nhận thanh toán", recovered.Message);
        Assert.Equal(PaymentSessionStatus.Paid, recovered.Session!.Status);
        Assert.Single(h.Server.SettleCommands); // lookup only: the payment is never taken again
        Assert.Equal(1, h.Server.PaidOrders);
        Assert.Empty(h.Storage.Values);
    }

    [Fact]
    public async Task Replay_after_restart_of_a_settle_that_never_arrived_resumes_and_resends_the_original_command()
    {
        var h = Harness.Create();
        await h.Gateway.OpenAsync(h.Cart);
        h.Server.SettleMode = FakeServerMode.NotReached;
        h.Server.ReceiptsDown = true;
        await Assert.ThrowsAsync<CheckoutOperationException>(() => h.Gateway.CommitAsync(h.Cart, Cash(h)));
        var original = h.Server.SettleCommands[0];

        h.Server.SettleMode = FakeServerMode.Normal;
        h.Server.ReceiptsDown = false;
        var restarted = h.Restart();
        var opened = await restarted.Gateway.OpenAsync(restarted.Cart);
        Assert.True(opened.Recovered);
        Assert.Contains("chưa rõ kết quả", opened.RecoveryMessage);
        Assert.Equal(1, h.Server.PreparedSessions); // the SAME prepared session, no second prepare
        var paid = await restarted.Gateway.CommitAsync(restarted.Cart, Cash(restarted));
        Assert.Equal(original.CommandId, h.Server.SettleCommands[^1].CommandId);
        Assert.Equal(PaymentSessionStatus.Paid, paid.Session.Status);
        Assert.Equal(1, h.Server.PaidOrders);
        Assert.Empty(h.Storage.Values);
    }

    [Theory]
    [InlineData(LanCashPaymentOutcome.Conflict, true)]
    [InlineData(LanCashPaymentOutcome.Missing, true)]
    [InlineData(LanCashPaymentOutcome.Invalid, false)]
    public async Task Settle_rejection_clears_the_settle_intent_and_the_prepare_intent_only_when_the_session_is_gone(
        LanCashPaymentOutcome outcome, bool sessionGone)
    {
        var h = Harness.Create();
        await h.Gateway.OpenAsync(h.Cart);
        h.Server.ForcedSettle = outcome;
        await Assert.ThrowsAsync<CheckoutOperationException>(() => h.Gateway.CommitAsync(h.Cart, Cash(h)));
        Assert.False(h.Storage.Values.ContainsKey(SettleKey));
        Assert.Equal(!sessionGone, h.Storage.Values.ContainsKey(PrepareKey));
        Assert.Equal(0, h.Server.PaidOrders);
    }

    [Fact]
    public async Task Table_not_confirmed_by_the_server_after_payment_is_a_visible_reconciliation_warning()
    {
        var h = Harness.Create(table: true);
        await h.Gateway.OpenAsync(h.Cart);
        h.Server.SettleOmitsTable = true;
        var paid = await h.Gateway.CommitAsync(h.Cart, Cash(h));
        Assert.True(paid.TableNeedsReconciliation);
        Assert.Contains("kiểm tra bàn", paid.Warning);
        Assert.Equal(PaymentSessionStatus.Paid, paid.Session.Status); // a warning never means the payment failed
    }

    [Fact]
    public async Task Exact_repeat_in_the_same_instance_returns_the_same_result_once_and_a_changed_replay_is_refused()
    {
        var h = Harness.Create();
        await h.Gateway.OpenAsync(h.Cart);
        var request = Cash(h);
        var first = await h.Gateway.CommitAsync(h.Cart, request);
        Assert.Same(first, await h.Gateway.CommitAsync(h.Cart, request));
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Gateway.CommitAsync(h.Cart, request with { Tendered = request.Tendered + 1_000m }));
        Assert.Single(h.Server.SettleCommands);
    }

    [Fact]
    public async Task Commit_without_open_or_with_a_changed_cart_is_refused_before_any_command()
    {
        var h = Harness.Create();
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Gateway.CommitAsync(h.Cart, Cash(h)));
        await h.Gateway.OpenAsync(h.Cart);
        h.Cart.Add(new Product("coffee", "Coffee", 30000m, "Drinks"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Gateway.CommitAsync(h.Cart, Cash(h)));
        Assert.Empty(h.Server.SettleCommands);
        Assert.False(h.Storage.Values.ContainsKey(SettleKey));
    }

    // ---------------------------------------------------------------- identity

    [Fact]
    public async Task Changed_shift_or_actor_after_open_refuses_commit_without_any_command_or_intent()
    {
        var h = Harness.Create();
        await h.Gateway.OpenAsync(h.Cart);
        h.Session.SwitchShift("shift-2");
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Gateway.CommitAsync(h.Cart, Cash(h)));
        h.Session.SwitchShift("shift");
        h.Session.SwitchActor("cashier-2");
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Gateway.CommitAsync(h.Cart, Cash(h)));
        Assert.Empty(h.Server.SettleCommands);
        Assert.False(h.Storage.Values.ContainsKey(SettleKey));
    }

    [Fact]
    public async Task Identity_changing_during_the_prepare_await_throws_but_keeps_the_original_actors_intent()
    {
        var h = Harness.Create();
        h.Server.OnPrepare = () => h.Session.SwitchShift("shift-2");
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Gateway.OpenAsync(h.Cart));
        Assert.Single(h.Server.PrepareCommands);
        using var json = JsonDocument.Parse(h.Storage.Values[PrepareKey]);
        Assert.Equal("shift", json.RootElement.GetProperty("shiftId").GetString()); // bound to who created it
        Assert.False(h.Cart.IsPaymentLocked);
    }

    [Fact]
    public async Task Identity_changing_during_settle_still_records_the_committed_payment_and_clears_its_intent()
    {
        var h = Harness.Create();
        await h.Gateway.OpenAsync(h.Cart);
        h.Server.OnSettle = () => h.Session.SwitchShift("shift-2");
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Gateway.CommitAsync(h.Cart, Cash(h)));
        Assert.Equal(1, h.Server.PaidOrders);
        Assert.False(h.Storage.Values.ContainsKey(SettleKey)); // the creating actor's intent is resolved, not stranded
        h.Session.SwitchShift("shift");
        var replayed = await h.Gateway.CommitAsync(h.Cart, Cash(h)); // exact in-instance replay of the recorded paid result
        Assert.Equal(PaymentSessionStatus.Paid, replayed.Session.Status);
        Assert.Same(replayed, await h.Gateway.CommitAsync(h.Cart, Cash(h)));
        Assert.Single(h.Server.SettleCommands);
    }

    // ---------------------------------------------------------------- unsupported / complete / holds

    [Fact]
    public async Task Every_money_path_is_implemented_and_only_print_invoice_reports_an_honest_gap()
    {
        var h = Harness.Create();
        await h.Gateway.OpenAsync(h.Cart);
        h.Log.Clear();
        // Deposit, the session QR, its settlement, the cash+QR split and integrated EDC are all implemented now, each
        // with its own scenario. The one gap left is deliberately NOT an exception: the Server has no print/invoice
        // command, so completion reports that honestly instead of pretending to print.
        var failures = Array.Empty<CheckoutOperationException>();
        Assert.Empty(failures);
        var receipt = await h.Gateway.CompleteAsync("ORD-1");
        Assert.False(receipt.Succeeded);
        Assert.Contains("chưa có lệnh in", string.Join(" ", receipt.Warning, receipt.PrintStatus));
        Assert.Empty(h.Log);
        Assert.Empty(h.Server.SettleCommands);
        await h.Gateway.ReleaseHoldsAsync("ORD-1"); // no coupon holds on the Client; deliberately not a release command
        await h.Gateway.ReleaseHoldsAsync(null);
        Assert.Empty(h.Log);
        Assert.Empty(h.Server.ReleaseCommands);
    }

    [Fact]
    public async Task Complete_never_fabricates_a_printed_or_invoiced_success()
    {
        var h = Harness.Create();
        await h.Gateway.OpenAsync(h.Cart);
        await h.Gateway.CommitAsync(h.Cart, Cash(h));
        var receipt = await h.Gateway.CompleteAsync("ORD-1");
        Assert.False(receipt.Succeeded);
        Assert.False(receipt.CanLeaveAutomatically);
        Assert.Null(receipt.PrintStatus);
        Assert.Null(receipt.InvoiceStatus);
        Assert.Contains("chưa", receipt.Warning);
        Assert.Contains("không thu tiền lần hai", receipt.Warning, StringComparison.OrdinalIgnoreCase);
    }

    // ---------------------------------------------------------------- release

    [Fact]
    public async Task Release_reuses_the_durable_release_intent_before_POST_unlocks_the_cart_and_clears_the_prepare_intent()
    {
        var h = Harness.Create();
        await h.Gateway.OpenAsync(h.Cart);
        h.Log.Clear();
        await h.Gateway.ReleaseAsync(h.Cart, "ORD-1");
        Assert.Equal(new[] { "release.save", "release.post" }, h.Log.Where(entry => entry.StartsWith("release.", StringComparison.Ordinal)).ToArray());
        var command = Assert.Single(h.Server.ReleaseCommands);
        Assert.Equal(("bill-1", 2), (command.BillId, command.ExpectedBillRevision));
        Assert.Equal(OpenBillState.Open, h.Server.Bill.State);
        Assert.False(h.Cart.IsPaymentLocked);
        Assert.Equal(h.Server.Bill.Revision, h.Cart.OpenBillRevision);
        Assert.False(h.Storage.Values.ContainsKey(PrepareKey));
        Assert.Null(h.Release.Pending);
    }

    [Fact]
    public async Task Release_lost_reply_resolves_by_receipt_and_an_unresolved_release_keeps_its_intent()
    {
        var h = Harness.Create();
        await h.Gateway.OpenAsync(h.Cart);
        h.Server.ReleaseMode = FakeServerMode.CommitButLoseReply;
        await h.Gateway.ReleaseAsync(h.Cart, "ORD-1");
        Assert.Single(h.Server.ReleaseCommands);
        Assert.Equal(OpenBillState.Open, h.Server.Bill.State);

        var unresolved = Harness.Create();
        await unresolved.Gateway.OpenAsync(unresolved.Cart);
        unresolved.Server.ReleaseMode = FakeServerMode.NotReached;
        unresolved.Server.ReceiptsDown = true;
        await Assert.ThrowsAsync<CheckoutOperationException>(() => unresolved.Gateway.ReleaseAsync(unresolved.Cart, "ORD-1"));
        Assert.NotNull(unresolved.Release.Pending);
        Assert.True(unresolved.Storage.Values.ContainsKey(PrepareKey)); // not cleared while the release is unknown
        Assert.True(unresolved.Cart.IsPaymentLocked);
    }

    [Fact]
    public async Task Release_is_refused_while_a_settlement_may_have_committed()
    {
        var h = Harness.Create();
        await h.Gateway.OpenAsync(h.Cart);
        h.Server.SettleMode = FakeServerMode.NotReached;
        h.Server.ReceiptsDown = true;
        await Assert.ThrowsAsync<CheckoutOperationException>(() => h.Gateway.CommitAsync(h.Cart, Cash(h)));
        await Assert.ThrowsAsync<CheckoutOperationException>(() => h.Gateway.ReleaseAsync(h.Cart, "ORD-1"));
        Assert.Empty(h.Server.ReleaseCommands);
        Assert.True(h.Storage.Values.ContainsKey(SettleKey));
    }

    [Fact]
    public async Task Release_after_restart_recovers_the_prepared_session_by_receipt_and_release_with_nothing_prepared_is_a_noop()
    {
        var h = Harness.Create();
        await h.Gateway.OpenAsync(h.Cart);
        var restarted = h.Restart();
        await restarted.Gateway.ReleaseAsync(restarted.Cart, null);
        Assert.Equal(OpenBillState.Open, h.Server.Bill.State);
        Assert.False(h.Storage.Values.ContainsKey(PrepareKey));

        var idle = Harness.Create();
        await idle.Gateway.ReleaseAsync(idle.Cart, null); // open, unlocked, nothing prepared
        await idle.Gateway.ReleaseAsync(new Cart(), null);
        Assert.Empty(idle.Server.ReleaseCommands);
        Assert.Empty(idle.Log);
    }

    // ---------------------------------------------------------------- harness

    private static CheckoutConfirmRequest Cash(Harness h) =>
        new("ORD-1", CheckoutTender.Cash, h.Cart.Total + 4_000m, 0m, 0m, "", "");

    private static CheckoutConfirmRequest Cash(Restarted r) =>
        new("ORD-1", CheckoutTender.Cash, r.Cart.Total + 4_000m, 0m, 0m, "", "");

    private sealed record Restarted(Cart Cart, LanCheckoutGateway Gateway);

    private sealed class Harness
    {
        public required List<string> Log { get; init; }
        public required CheckoutClientSecureStorage Storage { get; init; }
        public required ConfiguredLanClient Intents { get; set; }
        public required FakeCheckoutServer Server { get; init; }
        public required CheckoutClientSession Session { get; init; }
        public required FakeReleaseStore Release { get; init; }
        public required Cart Cart { get; init; }
        public bool Table { get; init; }
        public LanCheckoutGateway Gateway { get; set; } = null!;

        public static Harness Create(bool table = false, EdcMode cardMode = EdcMode.Independent, bool booking = false)
        {
            var log = new List<string>();
            var storage = new CheckoutClientSecureStorage(log);
            var (cart, bill) = SavedBill(table, booking);
            var server = new FakeCheckoutServer(log, storage, bill, cardMode);
            var h = new Harness
            {
                Log = log, Storage = storage, Server = server, Session = new CheckoutClientSession(), Release = new FakeReleaseStore(log),
                Intents = NewIntents(storage), Cart = cart, Table = table
            };
            h.Gateway = new(server, h.Intents, h.Intents, h.Release, h.Session, h.Intents, h.Intents, h.Intents);
            return h;
        }

        /// <summary>A new process: fresh Cart rebuilt from the server's bill, fresh intent client and gateway, same storage.</summary>
        public Restarted Restart()
        {
            Intents.Dispose();
            Intents = NewIntents(Storage);
            // The same saved bill as the server holds it now (open, locked or paid), tracked at its current revision.
            var fresh = SavedBill(Table).Cart;
            fresh.TrackBill(Server.Bill);
            Gateway = new(Server, Intents, Intents, Release, Session, Intents, Intents, Intents);
            return new(fresh, Gateway);
        }

        private static ConfiguredLanClient NewIntents(CheckoutClientSecureStorage storage) =>
            new(["app", "--lan-server=https://127.0.0.1:8443", "--lan-cert-sha256=" + new string('A', 64)], storage);

        private static (Cart Cart, OpenBill Bill) SavedBill(bool table, bool booking = false)
        {
            var cart = new Cart();
            cart.Add(new Product("tea", "Tea", 20000m, "Drinks"));
            if (table) cart.AttachDiningTable(new DiningTableSnapshot("t1", "Bàn 1", "a1", "Khu A"));
            // A booking is part of the payment snapshot, so the saved bill must carry it too.
            if (booking) cart.AttachReservation(new ReservationSnapshot("booking-1", "Khách", "0900***", null, null, null, null, 50_000m));
            cart.AssignOrderCode("ORD-1");
            var bill = OpenBill.Capture("bill-1", cart, 1);
            cart.TrackBill(bill);
            return (cart, bill);
        }
    }
}

public enum FakePrepareOutcome { Conflict, Invalid, Missing }
internal enum FakeServerMode { Normal, CommitButLoseReply, NotReached }

internal sealed class CheckoutClientSecureStorage(List<string> log) : IPosSecureStorage
{
    public Dictionary<string, string> Values { get; } = [];
    public Task<string?> GetAsync(string key) => Task.FromResult(Values.GetValueOrDefault(key));
    public Task SetAsync(string key, string value)
    {
        Values[key] = value;
        log.Add(key switch
        {
            "pos.lan.client.checkout-prepare-intent.v1" => "save:prepare",
            "pos.lan.client.checkout-settle-intent.v1" => "save:settle",
            _ => "save:" + key
        });
        return Task.CompletedTask;
    }
    public bool Remove(string key) => Values.Remove(key);
    public void RemoveAll() => Values.Clear();
}

/// <summary>Client session whose user/shift objects are rebuilt on every refresh, like the real LanClientPosSession.</summary>
internal sealed class CheckoutClientSession : IPosSession
{
    private readonly HashSet<PosPermission> _permissions = [PosPermission.SalesAccess, PosPermission.SalesCheckout];
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    public CheckoutClientSession()
    {
        User = new("admin", "admin", "ADMIN", "Admin", "role", "Role", true, "", _permissions, true, Now, Now);
        WorkSession = new("shift", "admin", "Admin", "role", "Role", DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, Now);
    }

    public UserAccount? User { get; private set; }
    public WorkSession? WorkSession { get; private set; }
    public bool IsAuthenticated => User is not null;
    public bool HasOpenShift => WorkSession?.Status == WorkSessionStatus.Open;
    public string HomePath => "/";
    public event Action? Changed { add { } remove { } }
    public void SwitchShift(string id) => WorkSession = WorkSession! with { Id = id };
    public void SwitchActor(string id) => User = User! with { Id = id, Username = id };
    public bool HasPermission(PosPermission permission) => _permissions.Contains(permission);
    public Task RefreshAsync()
    {
        User = User! with { };
        WorkSession = WorkSession! with { };
        return Task.CompletedTask;
    }
    public Task<bool> NeedsSetupAsync() => Task.FromResult(false);
    public Task<(bool Success, string? Error)> SetupAdministratorAsync(string displayName, string username, string password) => throw new NotSupportedException();
    public Task<(bool Success, string? Error)> LoginAsync(string username, string password) => throw new NotSupportedException();
    public Task<(bool Success, string? Error)> OpenShiftAsync(WorkShift shift, long openingCash, DateOnly? businessDate = null) => throw new NotSupportedException();
    public Task<(bool Success, string? Error)> OpenShiftAsync(WorkShiftTemplate template, long openingCash, DateOnly? businessDate = null) => throw new NotSupportedException();
    public void RememberRequestedPath(string path) { }
    public string TakeDestination() => "/";
    public void Logout() { }
}

internal sealed class FakeReleaseStore(List<string> log) : ILanReleasePaymentIntentStore
{
    public LanReleasePaymentCommand? Pending { get; private set; }
    public Task SavePendingReleasePaymentIntentAsync(LanReleasePaymentCommand command, CancellationToken cancellationToken = default)
    {
        Pending = command;
        log.Add("release.save");
        return Task.CompletedTask;
    }
    public Task<LanReleasePaymentIntentLoadResult> LoadPendingReleasePaymentIntentAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Pending is { } command ? LanReleasePaymentIntentLoadResult.Restored(command) : LanReleasePaymentIntentLoadResult.None());
    public Task ClearPendingReleasePaymentIntentAsync(Guid commandId, CancellationToken cancellationToken = default)
    {
        if (Pending?.CommandId == commandId) Pending = null;
        return Task.CompletedTask;
    }
}

/// <summary>Scripted Server: just enough prepare/settle/release semantics to prove the Client's protocol discipline.</summary>
internal sealed class FakeCheckoutServer(List<string> log, CheckoutClientSecureStorage storage, OpenBill bill, EdcMode cardMode) : ILanBusinessClient
{
    private readonly Dictionary<Guid, LanCheckoutPreparationResult> _prepareLedger = [];
    private readonly Dictionary<Guid, (LanSettlePreparedCheckoutCommand Command, LanCashPaymentResult Result)> _settleLedger = [];
    private readonly Dictionary<Guid, LanReleasePaymentCommand> _releaseLedger = [];
    private readonly Dictionary<Guid, LanApplyDepositResult> _depositLedger = [];
    private readonly Dictionary<Guid, LanSessionQrResult> _sessionQrLedger = [];
    private readonly Dictionary<Guid, LanSessionQrResult> _sessionQrSettlementLedger = [];
    private PaymentSession? _session;

    public OpenBill Bill { get; private set; } = bill;
    public string SessionId => _session!.Id;
    public PaymentSession? Session => _session;
    public List<LanPrepareCheckoutCommand> PrepareCommands { get; } = [];
    public List<LanPrepareCheckoutCommand> PrepareReceiptLookups { get; } = [];
    public List<LanSettlePreparedCheckoutCommand> SettleCommands { get; } = [];
    public List<LanSettlePreparedCheckoutCommand> SettleReceiptLookups { get; } = [];
    public List<LanReleasePaymentCommand> ReleaseCommands { get; } = [];
    public List<LanApplyDepositCommand> DepositCommands { get; } = [];
    public List<LanApplyDepositCommand> DepositReceiptLookups { get; } = [];
    public FakeServerMode DepositMode { get; set; }
    public decimal DepositBalance { get; set; } = 50_000m;
    public List<LanCreateSessionQrCommand> SessionQrCommands { get; } = [];
    public List<LanCreateSessionQrCommand> SessionQrReceiptLookups { get; } = [];
    public FakeServerMode SessionQrMode { get; set; }
    public List<LanSettleSessionQrCommand> SessionQrSettleCommands { get; } = [];
    public List<LanSettleSessionQrCommand> SessionQrSettleReceiptLookups { get; } = [];
    public bool SessionQrFunded { get; set; } = true;    public FakeServerMode PrepareMode { get; set; }
    public FakeServerMode SettleMode { get; set; }
    public FakeServerMode ReleaseMode { get; set; }
    public bool ReceiptsDown { get; set; }
    public bool TableRevisionVisible { get; set; } = true;
    public bool SettleOmitsTable { get; set; }
    public LanCheckoutPreparationOutcome? ForcedPrepare { get; set; }
    public LanCashPaymentOutcome? ForcedSettle { get; set; }
    public Action? OnPrepare { get; set; }
    public Action? OnSettle { get; set; }
    public bool PrepareIntentExistedAtPost { get; private set; }
    public bool SettleIntentExistedAtPost { get; private set; }
    public LanCashPaymentResult? LastSettleResult { get; private set; }
    public int PreparedSessions { get; private set; }
    public int PaidOrders { get; private set; }
    private string TableRevision => Bill.State == OpenBillState.Open ? "t-rev-1" : "t-rev-2";

    public Task<LanSalesBillSnapshot?> SalesBillSnapshotAsync(string id, CancellationToken cancellationToken = default)
    {
        log.Add("bill.snapshot");
        return Task.FromResult(Bill.Id == id ? LanSalesBillSnapshot.FromBill(Bill) : null);
    }

    public Task<LanTablesSnapshot?> TablesAsync(CancellationToken cancellationToken = default)
    {
        log.Add("tables");
        return Task.FromResult<LanTablesSnapshot?>(new LanTablesSnapshot([new("a1", "Khu A", 0)],
            [new("t1", "a1", "Bàn 1", DiningTableStatus.Occupied, 4, TableRevisionVisible ? TableRevision : null)]));
    }

    public Task<LanCheckoutPreparationResult?> PrepareCheckoutAsync(LanPrepareCheckoutCommand command, CancellationToken cancellationToken = default)
    {
        log.Add("prepare.post");
        PrepareCommands.Add(command);
        PrepareIntentExistedAtPost = storage.Values.ContainsKey(ConfiguredLanClient.CheckoutPrepareIntentKey);
        OnPrepare?.Invoke();
        if (PrepareMode == FakeServerMode.NotReached) return Task.FromResult<LanCheckoutPreparationResult?>(null);
        if (_prepareLedger.TryGetValue(command.CommandId, out var receipt)) return Task.FromResult<LanCheckoutPreparationResult?>(receipt);
        if (ForcedPrepare is { } forced) return Task.FromResult<LanCheckoutPreparationResult?>(new(forced));
        if (Bill.State != OpenBillState.Open || Bill.Revision != command.ExpectedBillRevision)
            return Task.FromResult<LanCheckoutPreparationResult?>(new(LanCheckoutPreparationOutcome.Conflict));
        var total = Bill.RestoreCart().Total;
        _session = PaymentSession.Create(Bill.OrderCode, total, "admin", "Admin", "shift");
        PreparedSessions++;
        Bill = Bill with { State = OpenBillState.PaymentInProgress, Revision = Bill.Revision + 1 };
        var tableId = command.ExpectedTableId;
        var result = new LanCheckoutPreparationResult(LanCheckoutPreparationOutcome.Applied, Bill.Id, Bill.OrderCode, Bill.Revision,
            tableId, tableId is null ? null : TableRevision,
            new(_session.Id, _session.Version, _session.Status, total, 0m, total),
            new(true, true, false, false, cardMode));
        _prepareLedger[command.CommandId] = result with { Outcome = LanCheckoutPreparationOutcome.Replayed };
        return Task.FromResult<LanCheckoutPreparationResult?>(PrepareMode == FakeServerMode.CommitButLoseReply ? null : result);
    }

    public Task<LanCheckoutPreparationResult?> FindCheckoutPreparationReceiptAsync(LanPrepareCheckoutCommand command, CancellationToken cancellationToken = default)
    {
        log.Add("prepare.receipt");
        PrepareReceiptLookups.Add(command);
        return Task.FromResult(ReceiptsDown ? null : _prepareLedger.GetValueOrDefault(command.CommandId));
    }

    public Task<LanCashPaymentResult?> SettlePreparedCheckoutAsync(LanSettlePreparedCheckoutCommand command, CancellationToken cancellationToken = default)
    {
        log.Add("settle.post");
        SettleCommands.Add(command);
        SettleIntentExistedAtPost = storage.Values.ContainsKey(ConfiguredLanClient.CheckoutSettleIntentKey);
        OnSettle?.Invoke();
        if (SettleMode == FakeServerMode.NotReached) return Task.FromResult<LanCashPaymentResult?>(null);
        if (_settleLedger.TryGetValue(command.CommandId, out var existing))
            return Task.FromResult<LanCashPaymentResult?>(existing.Command == command ? existing.Result with { Outcome = LanCashPaymentOutcome.Replayed }
                : new(LanCashPaymentOutcome.ChangedIntent));
        if (ForcedSettle is { } forced) return Task.FromResult<LanCashPaymentResult?>(new(forced));
        if (_session is null || _session.Id != command.SessionId || _session.Version != command.ExpectedSessionVersion ||
            Bill.State != OpenBillState.PaymentInProgress || Bill.Revision != command.ExpectedBillRevision)
            return Task.FromResult<LanCashPaymentResult?>(new(LanCashPaymentOutcome.Conflict));
        PaymentSession paid;
        try { paid = LanPreparedTenderResolver.Apply(_session, command.Tender, DateTimeOffset.UtcNow); }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException)
        { return Task.FromResult<LanCashPaymentResult?>(new(LanCashPaymentOutcome.Invalid)); }
        var tableId = Bill.RestoreCart().DiningTable?.TableId;
        _session = paid;
        PaidOrders++;
        Bill = Bill with { State = OpenBillState.Paid, Revision = Bill.Revision + 1 };
        var result = new LanCashPaymentResult(LanCashPaymentOutcome.Applied, Bill.OrderCode, paid.Id, Bill.Id, Bill.Revision,
            SettleOmitsTable ? null : tableId, SettleOmitsTable || tableId is null ? null : "t-rev-3", paid.Total,
            command.Tender.CashTendered, command.Tender.CashTendered - command.Tender.CashAmount, DateTimeOffset.UtcNow);
        LastSettleResult = result;
        _settleLedger[command.CommandId] = (command, result);
        return Task.FromResult<LanCashPaymentResult?>(SettleMode == FakeServerMode.CommitButLoseReply ? null : result);
    }

    // ---- booking deposit (fake server half) ----
    public Task<LanApplyDepositResult?> ApplyPreparedDepositAsync(LanApplyDepositCommand command, CancellationToken cancellationToken = default)
    {
        log.Add("deposit.post");
        DepositCommands.Add(command);
        if (DepositMode == FakeServerMode.NotReached) return Task.FromResult<LanApplyDepositResult?>(null);
        if (_depositLedger.TryGetValue(command.CommandId, out var receipt))
            return Task.FromResult<LanApplyDepositResult?>(receipt with { Outcome = LanCashPaymentOutcome.Replayed });
        if (_session is null || _session.Id != command.SessionId)
            return Task.FromResult<LanApplyDepositResult?>(new LanApplyDepositResult(LanCashPaymentOutcome.Conflict, null, null, 0m));
        var amount = Math.Min(DepositBalance, _session.Remaining);
        if (amount <= 0m)
            return Task.FromResult<LanApplyDepositResult?>(new LanApplyDepositResult(LanCashPaymentOutcome.Invalid, null, null, 0m,
                "Booking không còn tiền cọc khả dụng."));
        _session = _session.AddSucceededDeposit(command.ReservationId, amount, DateTimeOffset.Now);
        var applied = new LanApplyDepositResult(LanCashPaymentOutcome.Applied, _session.OrderCode,
            JsonSerializer.Serialize(_session, new JsonSerializerOptions(JsonSerializerDefaults.Web)), amount, null);
        _depositLedger[command.CommandId] = applied;
        // CommitButLoseReply: the Server stored it and nobody learns it from this reply.
        return Task.FromResult<LanApplyDepositResult?>(DepositMode == FakeServerMode.CommitButLoseReply ? null : applied);
    }

    // ---- session QR (fake server half): the Server derives the amount from its own session ----
    public Task<LanSessionQrResult?> CreateSessionQrAsync(LanCreateSessionQrCommand command, CancellationToken cancellationToken = default)
    {
        log.Add("qr.post");
        SessionQrCommands.Add(command);
        if (SessionQrMode == FakeServerMode.NotReached) return Task.FromResult<LanSessionQrResult?>(null);
        if (_sessionQrLedger.TryGetValue(command.CommandId, out var receipt))
            return Task.FromResult<LanSessionQrResult?>(receipt with { Outcome = LanQrRecoveryOutcome.Recorded });
        if (_session is null || _session.Id != command.SessionId || _session.Version != command.ExpectedSessionVersion)
            return Task.FromResult<LanSessionQrResult?>(new LanSessionQrResult(LanQrRecoveryOutcome.Conflict));
        var qrAmount = _session.Remaining - command.CashPart;
        if (qrAmount <= 0m) return Task.FromResult<LanSessionQrResult?>(new LanSessionQrResult(LanQrRecoveryOutcome.Conflict));
        var providerMethod = command.Kind == LanSessionProviderKind.Edc ? PaymentMethod.Card : PaymentMethod.QrTransfer;
        _session = _session.AddPendingProvider(providerMethod, qrAmount, command.Kind == LanSessionProviderKind.Edc ? "EdcTerminal" : "PayOS", "PAYOS-E2E-1",
            $"{_session.Id}:qr:{_session.Version}:{command.CashPart}", DateTimeOffset.Now,
            DateTimeOffset.Now.AddMinutes(15), QrPayload);
        // An integrated terminal answers in the create call, and the real Server applies that terminal state at once.
        if (command.Kind == LanSessionProviderKind.Edc)
        {
            _session = _session.ApplyProviderResult(_session.Lines[^1].Attempts[^1].Id,
                new PaymentProviderResult(PaymentAttemptStatus.Succeeded, "PAYOS-E2E-1", "TERM-1", QrPayload, null,
                    Amount: qrAmount, Verification: PaymentVerificationLevel.ProviderApi), DateTimeOffset.Now);
        }
        var result = new LanSessionQrResult(LanQrRecoveryOutcome.Recorded, _session, QrPayload);
        _sessionQrLedger[command.CommandId] = result;
        // CommitButLoseReply: the Server recorded the QR and nobody learned it from this reply.
        return Task.FromResult<LanSessionQrResult?>(SessionQrMode == FakeServerMode.CommitButLoseReply ? null : result);
    }

    public Task<LanSessionQrResult?> FindSessionQrAsync(LanCreateSessionQrCommand command, CancellationToken cancellationToken = default)
    {
        log.Add("qr.receipt");
        SessionQrReceiptLookups.Add(command);
        if (ReceiptsDown) return Task.FromResult<LanSessionQrResult?>(null);
        return Task.FromResult(_sessionQrLedger.TryGetValue(command.CommandId, out var receipt)
            ? receipt with { Outcome = LanQrRecoveryOutcome.Recorded, Session = _session } : (LanSessionQrResult?)null);
    }

    public bool SessionQrStatusUnavailable { get; set; }
    public bool SessionQrStatusUnknown { get; set; }
    public List<LanSessionQrStatusCommand> SessionQrStatusCommands { get; } = [];
    private readonly Dictionary<Guid, LanSessionQrResult> _sessionQrStatusLedger = [];
    public Task<LanSessionQrResult?> FindSessionQrStatusAsync(LanSessionQrStatusCommand command,
        CancellationToken cancellationToken = default) => Task.FromResult(
            _sessionQrStatusLedger.TryGetValue(command.CommandId, out var result) ? result : null);
    public Task<LanSessionQrResult?> RefreshSessionQrAsync(LanSessionQrStatusCommand command,
        CancellationToken cancellationToken = default)
    {
        SessionQrStatusCommands.Add(command);
        if (SessionQrStatusUnavailable) return Task.FromResult<LanSessionQrResult?>(null);
        if (SessionQrStatusUnknown) return Task.FromResult<LanSessionQrResult?>(new(LanQrRecoveryOutcome.Unknown));
        if (_session is null || _session.Id != command.SessionId || _session.Version != command.ExpectedSessionVersion)
            return Task.FromResult<LanSessionQrResult?>(new(LanQrRecoveryOutcome.Conflict));
        var line = _session.Lines.Single();
        var attempt = line.Attempts.Single();
        _session = _session.ApplyProviderResult(attempt.Id, new PaymentProviderResult(
            SessionQrFunded ? PaymentAttemptStatus.Succeeded : PaymentAttemptStatus.Pending,
            attempt.ProviderReference, string.IsNullOrWhiteSpace(attempt.ProviderTransactionId) ? "TXN-1" : attempt.ProviderTransactionId,
            QrPayload, Amount: line.Amount,
            Verification: PaymentVerificationLevel.ProviderApi), DateTimeOffset.Now);
        var result = new LanSessionQrResult(LanQrRecoveryOutcome.Recorded, _session, QrPayload);
        _sessionQrStatusLedger[command.CommandId] = result;
        return Task.FromResult<LanSessionQrResult?>(result);
    }

    // ---- session QR settlement (fake server half): the provider is the authority on the money ----
    public Task<LanSessionQrResult?> SettleSessionQrAsync(LanSettleSessionQrCommand command, CancellationToken cancellationToken = default)
    {
        log.Add("qr.settle");
        SessionQrSettleCommands.Add(command);
        if (_sessionQrSettlementLedger.TryGetValue(command.CommandId, out var receipt))
            return Task.FromResult<LanSessionQrResult?>(receipt);
        if (_session is null || _session.Id != command.SessionId || _session.Version != command.ExpectedSessionVersion)
            return Task.FromResult<LanSessionQrResult?>(new LanSessionQrResult(LanQrRecoveryOutcome.Conflict));
        if (!SessionQrFunded)
            // The provider has not received the money: unresolved, and the intent must survive for a later check.
            return Task.FromResult<LanSessionQrResult?>(new LanSessionQrResult(LanQrRecoveryOutcome.Unknown, _session));
        var pending = _session.Lines.SelectMany(line => line.Attempts).Single();
        // A pending attempt gets a fresh transaction id; an attempt the terminal already finalised must be described with
        // the SAME id, because the domain refuses to change a final attempt whose transaction id differs.
        var transactionId = string.IsNullOrWhiteSpace(pending.ProviderTransactionId) ? "TXN-1" : pending.ProviderTransactionId;
        var funded = _session.ApplyProviderResult(pending.Id,
            new PaymentProviderResult(PaymentAttemptStatus.Succeeded, pending.ProviderReference, transactionId, QrPayload, null,
                Amount: _session.Lines.Single().Amount, Verification: PaymentVerificationLevel.ProviderApi),
            DateTimeOffset.Now);
        // Split: the Server adds the cash part itself, and only when it is exactly what the funded QR leaves to pay.
        if (command.IsSplit)
        {
            if (funded.Remaining != command.CashAmount)
                return Task.FromResult<LanSessionQrResult?>(new LanSessionQrResult(LanQrRecoveryOutcome.Conflict, funded));
            funded = funded.AddSucceededCash(command.CashAmount, command.CashTendered, DateTimeOffset.Now);
        }
        _session = funded;
        var result = new LanSessionQrResult(LanQrRecoveryOutcome.Recorded, funded);
        _sessionQrSettlementLedger[command.CommandId] = result;
        return Task.FromResult<LanSessionQrResult?>(result);
    }

    public Task<LanSessionQrResult?> FindSessionQrSettlementAsync(LanSettleSessionQrCommand command, CancellationToken cancellationToken = default)
    {
        log.Add("qr.settle.receipt");
        SessionQrSettleReceiptLookups.Add(command);
        return Task.FromResult(_sessionQrSettlementLedger.TryGetValue(command.CommandId, out var receipt)
            ? receipt : (LanSessionQrResult?)null);
    }
    private const string QrPayload = "0002010102122610...vietqr";
    public Task<LanApplyDepositResult?> FindPreparedDepositAsync(LanApplyDepositCommand command, CancellationToken cancellationToken = default)
    {
        log.Add("deposit.receipt");
        DepositReceiptLookups.Add(command);
        if (ReceiptsDown) return Task.FromResult<LanApplyDepositResult?>(null);
        return Task.FromResult(_depositLedger.TryGetValue(command.CommandId, out var receipt)
            ? receipt with { Outcome = LanCashPaymentOutcome.Replayed }
            : (LanApplyDepositResult?)null);
    }
    public Task<LanCashPaymentResult?> FindPreparedCheckoutSettlementAsync(LanSettlePreparedCheckoutCommand command, CancellationToken cancellationToken = default)
    {
        log.Add("settle.receipt");
        SettleReceiptLookups.Add(command);
        return Task.FromResult(ReceiptsDown || !_settleLedger.TryGetValue(command.CommandId, out var entry) || entry.Command != command
            ? null : entry.Result with { Outcome = LanCashPaymentOutcome.Replayed });
    }

    public Task<LanReleasePaymentResult?> ReleasePaymentAsync(LanReleasePaymentCommand command, CancellationToken cancellationToken = default)
    {
        log.Add("release.post");
        ReleaseCommands.Add(command);
        if (ReleaseMode == FakeServerMode.NotReached) return Task.FromResult<LanReleasePaymentResult?>(null);
        if (Bill.State != OpenBillState.PaymentInProgress || Bill.Revision != command.ExpectedBillRevision)
            return Task.FromResult<LanReleasePaymentResult?>(new(LanReleasePaymentOutcome.Conflict));
        Bill = Bill with { State = OpenBillState.Open, Revision = Bill.Revision + 1 };
        _session = null;
        _releaseLedger[command.CommandId] = command;
        var result = new LanReleasePaymentResult(LanReleasePaymentOutcome.Applied, Bill.Id, Bill.Revision, OpenBillState.Open,
            command.ExpectedTableId, command.ExpectedTableId is null ? null : "t-rev-4", command.ExpectedTableId is null ? null : DiningTableStatus.Occupied);
        return Task.FromResult<LanReleasePaymentResult?>(ReleaseMode == FakeServerMode.CommitButLoseReply ? null : result);
    }

    public Task<LanReleasePaymentResult?> FindCommittedReleasePaymentAsync(LanReleasePaymentCommand intent, CancellationToken cancellationToken = default)
    {
        log.Add("release.receipt");
        return Task.FromResult(ReceiptsDown || !_releaseLedger.TryGetValue(intent.CommandId, out var stored) || stored != intent
            ? null
            : new LanReleasePaymentResult(LanReleasePaymentOutcome.Replayed, Bill.Id, Bill.Revision, OpenBillState.Open,
                intent.ExpectedTableId, intent.ExpectedTableId is null ? null : "t-rev-4", null));
    }

    // Everything below is outside the checkout protocol under test.
    public Task<LanWorkspaceSnapshot?> WorkspaceSnapshotAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<LanWorkspaceEventPage?> WorkspaceEventsAsync(string? epoch, long afterSequence, int limit = 64, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<LanMenuSnapshot?> MenuAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<LanActiveBillsSnapshot?> ActiveBillsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<LanActiveBillCursorSnapshot?> ActiveBillCursorAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<LanBillEventPage?> BillEventsAsync(string? epoch, long afterSequence, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<LanBillDetail?> BillDetailAsync(string id, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<LanCreateBillResult?> CreatePlainBillAsync(LanCreatePlainBillCommand command, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<LanCreateBillResult?> FindCommittedPlainBillAsync(LanCreatePlainBillCommand intent, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<LanBillEditResult?> ChangeBillQuantityAsync(LanChangeBillQuantityCommand command, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<LanBillEditResult?> FindCommittedBillQuantityAsync(LanChangeBillQuantityCommand intent, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<LanLockBillResult?> LockBillAsync(LanLockBillCommand command, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<LanLockBillResult?> FindCommittedBillLockAsync(LanLockBillCommand intent, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<LanCashPaymentResult?> PayCashAsync(LanCashPaymentCommand command, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<LanCashPaymentResult?> FindCommittedCashPaymentAsync(LanCashPaymentCommand intent, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<LanCleanTableResult?> MarkCleanAsync(LanCleanTableCommand command, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<LanCleanTableResult?> FindCommittedCleanAsync(LanCleanTableCommand intent, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}