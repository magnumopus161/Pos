using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Pos.Core;

namespace Pos.App.Tests;

/// <summary>
/// Prototype LAN sales screen. These tests pin the retry contract from ADR-001: one operator action
/// keeps one immutable command ID, and an ambiguous reply is resolved through the server receipt
/// lookup rather than by inventing a new intent.
/// </summary>
public sealed class LanClientSalesPageTests : BunitContext
{
    [Theory]
    [InlineData(LanQrPaymentIntentLoadStatus.Restored)]
    [InlineData(LanQrPaymentIntentLoadStatus.Invalid)]
    [InlineData(LanQrPaymentIntentLoadStatus.ServerMismatch)]
    public void Surviving_qr_state_blocks_competing_checkout_without_clearing_storage(LanQrPaymentIntentLoadStatus status)
    {
        var client = CheckoutClient();
        var store = new QrRecoveryStore(status);
        Services.AddSingleton<ILanBusinessClient>(client);
        Services.AddSingleton<ILanQrPaymentIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Contains("Không thu tiền lại", cut.Markup));
        Assert.True(Btn(cut, "EDC / chia tiền").HasAttribute("disabled"));
        Assert.Empty(client.CheckoutPosts);
        Assert.Empty(client.CashIntents);
        Assert.Equal(0, store.ClearCalls);
    }

    private sealed class QrRecoveryStore(LanQrPaymentIntentLoadStatus status) : ILanQrPaymentIntentStore
    {
        public int ClearCalls { get; private set; }
        public Task<LanQrPaymentIntentLoadResult> LoadPendingQrIntentAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new LanQrPaymentIntentLoadResult(status,
                status == LanQrPaymentIntentLoadStatus.Restored ? new(Guid.NewGuid(), "bill", 2) : null));
        public Task SavePendingQrIntentAsync(LanCreateQrPaymentCommand command, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Startup must not replace pending QR");
        public Task ClearPendingQrIntentAsync(Guid commandId, CancellationToken cancellationToken = default)
        { ClearCalls++; return Task.CompletedTask; }
    }

    private static RecordingBusinessClient CheckoutClient()
    {
        var client = new RecordingBusinessClient();
        client.Bills.Add(new("bill", "LAN-1", 2, OpenBillState.PaymentInProgress));
        client.BillDetails["bill"] = new(client.Bills[0], [new("tea", "Trà", 2, 20000)]);
        return client;
    }

    private static async Task OpenCheckoutAsync(IRenderedComponent<Pos.App.Components.Pages.LanClientSales> cut)
    {
        cut.WaitForAssertion(() => Assert.False(Btn(cut, "EDC / chia tiền").HasAttribute("disabled")));
        await ClickAsync(Btn(cut, "EDC / chia tiền"));
        cut.Find("#lan-checkout-reference").Change("EDC-TEST");
        cut.Find("#lan-checkout-confirmed").Change(true);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(10000, 15000)]
    public async Task Checkout_saves_exact_allocation_before_post_and_only_server_result_confirms(int cash, int tendered)
    {
        var client = CheckoutClient(); var store = new RecordingCheckoutIntentStore();
        client.CheckoutPostResult = new(LanCashPaymentOutcome.Applied, "LAN-1", "session", "bill", 3, Total: 40000, Change: tendered - cash);
        client.BeforeCheckoutPost = command => Assert.Equal(command, store.Pending);
        Services.AddSingleton<ILanBusinessClient>(client); Services.AddSingleton<ILanCheckoutPaymentIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        await OpenCheckoutAsync(cut);
        cut.Find("#lan-checkout-cash").Change(cash.ToString());
        cut.Find("#lan-checkout-tendered").Change(tendered.ToString());
        await ClickAsync(Btn(cut, "Ghi nhận thanh toán EDC/chia tiền"));
        var command = Assert.Single(client.CheckoutPosts);
        Assert.Equal(new LanCheckoutTender(cash, tendered, 40000 - cash, "EDC-TEST"), command.Tender);
        Assert.Equal(2, command.ExpectedBillRevision); Assert.True(command.ConfirmedIndependentEdc);
        Assert.Null(store.Pending); Assert.Contains("Đã thanh toán LAN-1", cut.Markup);
        Assert.Contains("EDC", cut.Markup); Assert.Empty(client.CashIntents);
    }

    [Fact]
    public async Task Checkout_invalid_inputs_render_local_errors_without_save_or_post()
    {
        var client = CheckoutClient(); var store = new RecordingCheckoutIntentStore();
        Services.AddSingleton<ILanBusinessClient>(client); Services.AddSingleton<ILanCheckoutPaymentIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        await OpenCheckoutAsync(cut);
        cut.Find("#lan-checkout-cash").Change("40001");
        cut.Find("#lan-checkout-tendered").Change("-1");
        cut.Find("#lan-checkout-reference").Change("");
        cut.Find("#lan-checkout-confirmed").Change(false);
        await ClickAsync(Btn(cut, "Ghi nhận thanh toán EDC/chia tiền"));
        foreach (var id in new[] { "cash", "tendered", "reference", "confirmed" })
            Assert.Equal("true", cut.Find("#lan-checkout-" + id).GetAttribute("aria-invalid"));
        Assert.Null(store.Pending); Assert.Empty(client.CheckoutPosts);
    }

    [Fact]
    public async Task Checkout_save_failure_never_posts_and_support_blocks()
    {
        var client = CheckoutClient(); var store = new RecordingCheckoutIntentStore { FailSave = true };
        Services.AddSingleton<ILanBusinessClient>(client); Services.AddSingleton<ILanCheckoutPaymentIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        await OpenCheckoutAsync(cut);
        await ClickAsync(Btn(cut, "Ghi nhận thanh toán EDC/chia tiền"));
        Assert.Empty(client.CheckoutPosts);
        Assert.Contains("Không lưu được yêu cầu EDC", cut.Markup);
        Assert.True(Btn(cut, "Thu tiền mặt").HasAttribute("disabled"));
    }

    [Fact]
    public async Task Checkout_unknown_result_retains_intent_and_receipt_recovery_never_reposts()
    {
        var client = CheckoutClient(); var store = new RecordingCheckoutIntentStore();
        Services.AddSingleton<ILanBusinessClient>(client); Services.AddSingleton<ILanCheckoutPaymentIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        await OpenCheckoutAsync(cut);
        await ClickAsync(Btn(cut, "Ghi nhận thanh toán EDC/chia tiền"));
        var command = Assert.Single(client.CheckoutPosts);
        Assert.Equal(command, store.Pending);
        Assert.True(Btn(cut, "Thu tiền mặt").HasAttribute("disabled"));
        client.CheckoutReceipt = new(LanCashPaymentOutcome.Replayed, "LAN-1", "session", "bill", 3, Total: 40000);
        await ClickAsync(Btn(cut, "Kiểm tra thanh toán EDC/chia tiền"));
        Assert.Single(client.CheckoutPosts); Assert.Null(store.Pending);
    }

    [Theory]
    [InlineData(LanCashPaymentOutcome.Conflict)]
    [InlineData(LanCashPaymentOutcome.Invalid)]
    [InlineData(LanCashPaymentOutcome.ChangedIntent)]
    public async Task Rejected_checkout_preserves_external_edc_evidence_and_blocks_recharge(LanCashPaymentOutcome outcome)
    {
        var client = CheckoutClient(); client.CheckoutPostResult = new(outcome);
        var store = new RecordingCheckoutIntentStore();
        Services.AddSingleton<ILanBusinessClient>(client); Services.AddSingleton<ILanCheckoutPaymentIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        await OpenCheckoutAsync(cut);
        await ClickAsync(Btn(cut, "Ghi nhận thanh toán EDC/chia tiền"));
        Assert.NotNull(store.Pending); Assert.Null(store.ClearedId);
        Assert.Contains("Giữ yêu cầu và chứng từ EDC", cut.Markup);
        Assert.True(Btn(cut, "Thu tiền mặt").HasAttribute("disabled"));
        Assert.True(Btn(cut, "Kiểm tra thanh toán EDC/chia tiền").HasAttribute("disabled"));
    }

    private static LanCheckoutPaymentCommand CheckoutCommand() => new(Guid.NewGuid(), "bill", 2,
        new(10000, 15000, 30000, "EDC-1"), ConfirmedIndependentEdc: true);

    [Fact]
    public async Task Restored_checkout_recovers_exact_receipt_for_absent_bill_without_post()
    {
        var client = new RecordingBusinessClient();
        var command = CheckoutCommand();
        var store = new RecordingCheckoutIntentStore { Pending = command };
        client.CheckoutReceipt = new(LanCashPaymentOutcome.Replayed, "LAN-1", "session", "bill", 3,
            Total: 40000, Tendered: 45000, Change: 5000);
        Services.AddSingleton<ILanBusinessClient>(client);
        Services.AddSingleton<ILanCheckoutPaymentIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-lan-checkout-recovery]")));
        Assert.True(Btn(cut, "Gửi đơn").HasAttribute("disabled"));
        await ClickAsync(Btn(cut, "Kiểm tra thanh toán EDC/chia tiền"));
        Assert.Equal(command, Assert.Single(client.CheckoutLookups));
        Assert.Null(store.Pending);
        Assert.Equal(command.CommandId, store.ClearedId);
        Assert.Empty(cut.FindAll("[data-lan-checkout-recovery]"));
        Assert.Contains("Đã thanh toán LAN-1", cut.Markup);
        Assert.Empty(client.CashIntents);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Unknown_or_network_error_checkout_receipt_retains_intent_and_blocks_writes(bool networkError)
    {
        var client = new RecordingBusinessClient { CheckoutLookupThrows = networkError };
        var command = CheckoutCommand();
        var store = new RecordingCheckoutIntentStore { Pending = command };
        Services.AddSingleton<ILanBusinessClient>(client);
        Services.AddSingleton<ILanCheckoutPaymentIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-lan-checkout-recovery]")));
        await ClickAsync(Btn(cut, "Kiểm tra thanh toán EDC/chia tiền"));
        await ClickAsync(Btn(cut, "Kiểm tra thanh toán EDC/chia tiền"));
        Assert.All(client.CheckoutLookups, x => Assert.Equal(command, x));
        Assert.Equal(2, client.CheckoutLookups.Count);
        Assert.Equal(command, store.Pending);
        Assert.Null(store.ClearedId);
        Assert.DoesNotContain("Đã thanh toán", cut.Markup);
        Assert.True(Btn(cut, "Gửi đơn").HasAttribute("disabled"));
    }

    [Fact]
    public async Task Checkout_and_edit_pending_support_block_without_selecting_or_clearing_either()
    {
        var client = new RecordingBusinessClient();
        var checkout = new RecordingCheckoutIntentStore { Pending = CheckoutCommand() };
        var edit = new RecordingBillEditIntentStore { Pending = LanBillEditIntent.ForQuantity(new(Guid.NewGuid(), "bill", 1, "tea", 1)) };
        Services.AddSingleton<ILanBusinessClient>(client);
        Services.AddSingleton<ILanCheckoutPaymentIntentStore>(checkout);
        Services.AddSingleton<ILanBillEditIntentStore>(edit);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Contains("nhiều yêu cầu LAN chưa đối soát", cut.Markup));
        Assert.True(Btn(cut, "Kiểm tra thanh toán EDC/chia tiền").HasAttribute("disabled"));
        Assert.NotNull(checkout.Pending); Assert.NotNull(edit.Pending);
        Assert.Empty(client.CheckoutLookups);
    }

    [Theory]
    [InlineData(LanCheckoutPaymentIntentLoadStatus.Invalid)]
    [InlineData(LanCheckoutPaymentIntentLoadStatus.ServerMismatch)]
    public async Task Invalid_checkout_storage_support_blocks_sales(LanCheckoutPaymentIntentLoadStatus status)
    {
        Services.AddSingleton<ILanBusinessClient>(new RecordingBusinessClient());
        Services.AddSingleton<ILanCheckoutPaymentIntentStore>(new RecordingCheckoutIntentStore { Status = status });
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Contains("Không đọc được yêu cầu EDC/chia tiền", cut.Markup));
        Assert.True(Btn(cut, "Gửi đơn").HasAttribute("disabled"));
        Assert.Empty(cut.FindAll("[data-lan-checkout-recovery]"));
    }

    [Fact]
    public async Task Checkout_receipt_for_wrong_bill_cannot_clear_or_confirm()
    {
        var command = CheckoutCommand();
        var client = new RecordingBusinessClient { CheckoutReceipt = new(LanCashPaymentOutcome.Replayed, "OTHER", "session", "other-bill", 3) };
        var store = new RecordingCheckoutIntentStore { Pending = command };
        Services.AddSingleton<ILanBusinessClient>(client);
        Services.AddSingleton<ILanCheckoutPaymentIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-lan-checkout-recovery]")));
        await ClickAsync(Btn(cut, "Kiểm tra thanh toán EDC/chia tiền"));
        Assert.Equal(command, store.Pending);
        Assert.Null(store.ClearedId);
        Assert.DoesNotContain("Đã thanh toán", cut.Markup);
    }

    [Fact]
    public async Task Checkout_clear_failure_keeps_recovery_block_and_never_reports_local_success()
    {
        var client = new RecordingBusinessClient { CheckoutReceipt = new(LanCashPaymentOutcome.Replayed, "LAN-1", "session", "bill", 3) };
        var store = new RecordingCheckoutIntentStore { Pending = CheckoutCommand(), FailClear = true };
        Services.AddSingleton<ILanBusinessClient>(client);
        Services.AddSingleton<ILanCheckoutPaymentIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-lan-checkout-recovery]")));
        await ClickAsync(Btn(cut, "Kiểm tra thanh toán EDC/chia tiền"));
        Assert.NotNull(store.Pending);
        Assert.True(Btn(cut, "Kiểm tra thanh toán EDC/chia tiền").HasAttribute("disabled"));
        Assert.DoesNotContain("Đã thanh toán LAN-1", cut.Markup);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Split_saves_observed_intent_before_post_and_blocks_on_storage_failure(bool failStorage)
    {
        var client = SplitClient();
        var store = new RecordingBillEditIntentStore { FailSave = failStorage };
        client.BeforeSplitPost = command => Assert.Equal(command, store.Pending!.Split);
        Services.AddSingleton<ILanBusinessClient>(client); Services.AddSingleton<ILanBillEditIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Contains("Tách đơn", cut.Markup));
        await ClickAsync(cut.Find("button[aria-label='Tách đơn LAN-1']"));
        await ClickAsync(cut.Find("#lan-split-target-list [data-slot='combobox-item']"));
        await ClickAsync(cut.Find("[data-split-line='0'] button[aria-label^='Tăng']"));
        client.Tables[client.Tables.FindIndex(t => t.Id == "target")] = client.Tables.Single(t => t.Id == "target") with { Revision = "newer" };
        await ClickAsync(Btn(cut, "Xác nhận tách đơn"));
        if (failStorage) { Assert.Empty(client.SplitPosts); Assert.Contains("Không lưu được yêu cầu", cut.Markup); return; }
        var command = Assert.Single(client.SplitPosts);
        Assert.Equal("observed", command.ExpectedSourceTableRevision);
        Assert.Equal("target-observed", command.ExpectedTargetTableRevision);
        Assert.Equal(new LanBillSplitLine(0, new string('A', 64), 1), Assert.Single(command.Lines));
        Assert.Null(store.Pending);
        Assert.True(Btn(cut, "Xác nhận tách đơn").HasAttribute("disabled"));
    }

    [Fact]
    public async Task Split_unknown_reuses_id_and_restart_recovers_receipt_without_reposting()
    {
        var client = SplitClient(); client.SplitReceiptAvailable = false;
        var store = new RecordingBillEditIntentStore();
        Services.AddSingleton<ILanBusinessClient>(client); Services.AddSingleton<ILanBillEditIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Contains("Tách đơn", cut.Markup));
        await ClickAsync(cut.Find("button[aria-label='Tách đơn LAN-1']"));
        await ClickAsync(cut.Find("#lan-split-target-list [data-slot='combobox-item']"));
        await ClickAsync(cut.Find("[data-split-line='0'] button[aria-label^='Tăng']"));
        await ClickAsync(Btn(cut, "Xác nhận tách đơn"));
        var original = Assert.Single(client.SplitPosts);
        await ClickAsync(Btn(cut, "Kiểm tra và thử lại tách đơn"));
        Assert.Equal(2, client.SplitPosts.Count);
        Assert.All(client.SplitPosts, c => Assert.Equal(original, c));
        cut.Dispose(); client.Bills.Clear(); client.SplitReceiptAvailable = true;
        var restart = Render<Pos.App.Components.Pages.LanClientSales>();
        restart.WaitForAssertion(() => Assert.Contains("Có lần sửa đơn chưa rõ kết quả", restart.Markup));
        await ClickAsync(Btn(restart, "Kiểm tra và thử lại sửa đơn"));
        Assert.Equal(2, client.SplitPosts.Count);
        Assert.Equal(original, client.SplitReceipts.Last()); Assert.Null(store.Pending);
    }

    private static RecordingBusinessClient SplitClient()
    {
        var client = FinalLineClient();
        var detail = client.BillDetails["bill"];
        client.BillDetails["bill"] = detail with { Lines = [detail.Lines[0] with { Quantity = 2 }] };
        client.Tables.Add(new("target", "area", "Bàn đích", DiningTableStatus.Available, 4, "target-observed"));
        return client;
    }

    [Fact]
    public async Task Split_requires_target_selected_quantity_and_nonempty_source()
    {
        var client = FinalLineClient();
        client.Tables.Add(new("target", "area", "Bàn đích", DiningTableStatus.Available, 4, "target-observed"));
        var store = new RecordingBillEditIntentStore();
        Services.AddSingleton<ILanBusinessClient>(client);
        Services.AddSingleton<ILanBillEditIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Contains("Tách đơn", cut.Markup));
        await ClickAsync(Btn(cut, "Tách đơn"));
        await ClickAsync(Btn(cut, "Xác nhận tách đơn"));
        Assert.Contains("Chọn bàn trống", cut.Find("#lan-split-bill").TextContent);
        Assert.Null(store.Pending);
        await ClickAsync(cut.Find("#lan-split-target-list [data-slot='combobox-item']"));
        await ClickAsync(Btn(cut, "Xác nhận tách đơn"));
        Assert.Contains("Chọn ít nhất một món", cut.Find("#lan-split-bill").TextContent);
        await ClickAsync(cut.Find("[data-split-line='0'] button[aria-label^='Tăng']"));
        await ClickAsync(Btn(cut, "Xác nhận tách đơn"));
        Assert.Contains("Giữ ít nhất một món", cut.Find("#lan-split-bill").TextContent);
        Assert.Null(store.Pending);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Transfer_validates_target_freezes_observed_revisions_and_saves_before_post(bool failStorage)
    {
        var client = FinalLineClient();
        client.Tables.Add(new("target", "area", "Bàn đích", DiningTableStatus.Available, 4, "target-observed"));
        var store = new RecordingBillEditIntentStore { FailSave = failStorage };
        client.BeforeTransferPost = command => Assert.Equal(command, store.Pending!.Transfer);
        Services.AddSingleton<ILanBusinessClient>(client);
        Services.AddSingleton<ILanBillEditIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Contains("Chuyển bàn", cut.Markup));
        await ClickAsync(Btn(cut, "Chuyển bàn"));
        await ClickAsync(Btn(cut, "Xác nhận chuyển bàn"));
        Assert.Empty(client.TransferPosts);
        Assert.Contains("Chọn bàn trống", cut.Find("#lan-transfer-bill").TextContent);
        await ClickAsync(cut.Find("#lan-transfer-target-list [data-slot='combobox-item']"));
        // Remote target changes after selection must not silently become a new observation.
        client.Tables[client.Tables.FindIndex(x => x.Id == "target")] = client.Tables.Single(x => x.Id == "target") with { Revision = "newer" };
        await ClickAsync(Btn(cut, "Xác nhận chuyển bàn"));
        if (failStorage)
        {
            Assert.Empty(client.TransferPosts);
            Assert.True(Btn(cut, "Xác nhận chuyển bàn").HasAttribute("disabled"));
            return;
        }
        var command = Assert.Single(client.TransferPosts);
        Assert.Equal("observed", command.ExpectedSourceTableRevision);
        Assert.Equal("target-observed", command.ExpectedTargetTableRevision);
        Assert.Equal(command, Assert.Single(client.TransferReceipts));
        Assert.Null(store.Pending);
        Assert.Equal("target", client.BillTables["bill"].TableId);
        Assert.True(Btn(cut, "Xác nhận chuyển bàn").HasAttribute("disabled"));
    }

    [Fact]
    public async Task Unconfirmed_transfer_retries_original_intent_and_restored_absent_bill_uses_receipt_only()
    {
        var client = FinalLineClient();
        client.Tables.Add(new("target", "area", "Bàn đích", DiningTableStatus.Available, 4, "target-observed"));
        client.TransferReceiptAvailable = false;
        var store = new RecordingBillEditIntentStore();
        Services.AddSingleton<ILanBusinessClient>(client);
        Services.AddSingleton<ILanBillEditIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Contains("Chuyển bàn", cut.Markup));
        await ClickAsync(Btn(cut, "Chuyển bàn"));
        await ClickAsync(cut.Find("#lan-transfer-target-list [data-slot='combobox-item']"));
        await ClickAsync(Btn(cut, "Xác nhận chuyển bàn"));
        var original = Assert.Single(client.TransferPosts);
        Assert.Contains("Chưa xác nhận", cut.Find("#lan-transfer-bill").TextContent);
        await ClickAsync(Btn(cut, "Kiểm tra và thử lại chuyển bàn"));
        Assert.Equal(2, client.TransferPosts.Count);
        Assert.All(client.TransferPosts, x => Assert.Equal(original, x));
        cut.Dispose();
        client.Bills.Clear();
        client.TransferReceiptAvailable = true;
        var restarted = Render<Pos.App.Components.Pages.LanClientSales>();
        restarted.WaitForAssertion(() => Assert.Contains("Có lần sửa đơn chưa rõ kết quả", restarted.Markup));
        await ClickAsync(Btn(restarted, "Kiểm tra và thử lại sửa đơn"));
        Assert.Equal(2, client.TransferPosts.Count);
        Assert.Null(store.Pending);
    }

    [Fact]
    public async Task Transfer_conflict_requires_fresh_explicit_selection_instead_of_rebasing_old_dialog()
    {
        var client = FinalLineClient();
        client.Tables.Add(new("target", "area", "Bàn đích", DiningTableStatus.Available, 4, "target-observed"));
        var store = new RecordingBillEditIntentStore();
        Services.AddSingleton<ILanBusinessClient>(client);
        Services.AddSingleton<ILanBillEditIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Contains("Chuyển bàn", cut.Markup));
        await ClickAsync(Btn(cut, "Chuyển bàn"));
        await ClickAsync(cut.Find("#lan-transfer-target-list [data-slot='combobox-item']"));
        client.Bills[0] = client.Bills[0] with { Revision = 2 };
        client.TransferResponse = new(LanBillEditOutcome.Conflict, 2);
        await ClickAsync(Btn(cut, "Xác nhận chuyển bàn"));
        var rejected = Assert.Single(client.TransferPosts);
        Assert.Equal(1, rejected.ExpectedRevision);
        Assert.Null(store.Pending);
        Assert.True(Btn(cut, "Xác nhận chuyển bàn").HasAttribute("disabled"));
        Assert.Contains("Đơn đã thay đổi", cut.Find("#lan-transfer-bill").TextContent);
        await ClickAsync(Btn(cut, "Chuyển bàn"));
        await ClickAsync(cut.Find("#lan-transfer-target-list [data-slot='combobox-item']"));
        client.TransferResponse = null;
        await ClickAsync(Btn(cut, "Xác nhận chuyển bàn"));
        var accepted = client.TransferPosts.Last();
        Assert.NotEqual(rejected.CommandId, accepted.CommandId);
        Assert.Equal(2, accepted.ExpectedRevision);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Merge_editor_observes_both_bills_and_tables_and_saves_before_any_post(bool failStorage)
    {
        var client = FinalLineClient();
        client.Tables.Add(new("target-table", "area", "Bàn đích", DiningTableStatus.Occupied, 4, "target-observed"));
        client.Bills.Add(new("target", "LAN-2", 3, OpenBillState.Open));
        client.BillDetails["target"] = new(client.Bills[1], []);
        client.BillTables["target"] = ("target-table", "target-observed");
        var store = new RecordingBillEditIntentStore { FailSave = failStorage };
        client.BeforeMergePost = c => Assert.Equal(c, store.Pending!.Merge);
        Services.AddSingleton<ILanBusinessClient>(client);
        Services.AddSingleton<ILanBillEditIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[aria-label='Gộp đơn LAN-1']")));
        await ClickAsync(cut.Find("button[aria-label='Gộp đơn LAN-1']"));
        await ClickAsync(Btn(cut, "Xác nhận gộp đơn"));
        Assert.Equal("true", cut.Find("#lan-merge-target").GetAttribute("aria-invalid"));
        await ClickAsync(cut.Find("#lan-merge-target-list [data-slot='combobox-item']"));
        await ClickAsync(Btn(cut, "Xác nhận gộp đơn"));
        if (failStorage) { Assert.Empty(client.MergePosts); Assert.Contains("Không lưu được yêu cầu", cut.Markup); return; }
        var command = Assert.Single(client.MergePosts);
        Assert.Equal(1, command.ExpectedSourceRevision); Assert.Equal(3, command.ExpectedTargetRevision);
        Assert.Equal("observed", command.ExpectedSourceTableRevision); Assert.Equal("target-observed", command.ExpectedTargetTableRevision);
        Assert.Null(store.Pending);
        Assert.True(Btn(cut, "Xác nhận gộp đơn").HasAttribute("disabled"));
    }

    [Fact]
    public async Task Merge_unknown_reply_retries_original_id_inside_dialog_and_restart_receipt_never_reposts()
    {
        var client = FinalLineClient();
        client.Tables.Add(new("target-table", "area", "Bàn đích", DiningTableStatus.Occupied, 4, "target-observed"));
        client.Bills.Add(new("target", "LAN-2", 1, OpenBillState.Open));
        client.BillDetails["target"] = new(client.Bills[1], []);
        client.BillTables["target"] = ("target-table", "target-observed");
        client.MergeReceiptAvailable = false;
        var store = new RecordingBillEditIntentStore();
        Services.AddSingleton<ILanBusinessClient>(client); Services.AddSingleton<ILanBillEditIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[aria-label='Gộp đơn LAN-1']")));
        await ClickAsync(cut.Find("button[aria-label='Gộp đơn LAN-1']"));
        await ClickAsync(cut.Find("#lan-merge-target-list [data-slot='combobox-item']"));
        await ClickAsync(Btn(cut, "Xác nhận gộp đơn"));
        var original = Assert.Single(client.MergePosts);
        await ClickAsync(Btn(cut, "Kiểm tra và thử lại gộp đơn"));
        Assert.Equal(2, client.MergePosts.Count);
        Assert.All(client.MergePosts, c => Assert.Equal(original, c));
        cut.Dispose();
        client.Bills.Clear(); client.MergeReceiptAvailable = true;
        var restart = Render<Pos.App.Components.Pages.LanClientSales>();
        restart.WaitForAssertion(() => Assert.Contains("Có lần sửa đơn chưa rõ kết quả", restart.Markup));
        await ClickAsync(Btn(restart, "Kiểm tra và thử lại sửa đơn"));
        Assert.Equal(2, client.MergePosts.Count);
        Assert.Equal(original, client.MergeReceipts.Last());
        Assert.Null(store.Pending);
    }

    private static RecordingBusinessClient FinalLineClient()
    {
        var client = OptionsClient();
        client.Tables.Add(new("table", "area", "Bàn 1", DiningTableStatus.Occupied, 4, "observed"));
        client.BillTables["bill"] = ("table", "observed");
        return client;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Final_line_void_requires_confirmation_and_storage_before_post(bool failStorage)
    {
        var client = FinalLineClient();
        var store = new RecordingBillEditIntentStore { FailSave = failStorage };
        client.BeforeVoidPost = command => Assert.Equal(command, store.Pending!.FinalLineVoid);
        Services.AddSingleton<ILanBusinessClient>(client);
        Services.AddSingleton<ILanBillEditIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[aria-label='Hủy đơn LAN-1 và trả bàn']")));
        Assert.Empty(cut.FindAll("button[aria-label='Xóa Trà khỏi đơn LAN-1']"));
        await ClickAsync(cut.Find("button[aria-label='Hủy đơn LAN-1 và trả bàn']"));
        Assert.Empty(client.VoidPosts);
        await ClickAsync(cut.FindAll("#lan-void-final-line button").Single(x => x.TextContent.Contains("Hủy đơn và trả bàn")));
        if (failStorage)
        {
            Assert.Empty(client.VoidPosts);
            Assert.True(cut.Find("button[aria-label='Hủy đơn LAN-1 và trả bàn']").HasAttribute("disabled"));
            return;
        }
        var command = Assert.Single(client.VoidPosts);
        Assert.Equal("observed", command.ExpectedTableRevision);
        Assert.Equal(new string('A', 64), command.ExpectedLineFingerprint);
        Assert.Equal(command, Assert.Single(client.VoidReceipts));
        Assert.Equal(LanBillEditIntentKind.FinalLineVoid, Assert.Single(store.SavedKinds));
        Assert.Null(store.Pending);
        Assert.Empty(client.Bills);
    }

    [Fact]
    public async Task Unconfirmed_final_void_retries_same_id_until_exact_receipt_is_available()
    {
        var client = FinalLineClient();
        client.VoidReceiptAvailable = false;
        var store = new RecordingBillEditIntentStore();
        Services.AddSingleton<ILanBusinessClient>(client);
        Services.AddSingleton<ILanBillEditIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[aria-label='Hủy đơn LAN-1 và trả bàn']")));
        await ClickAsync(cut.Find("button[aria-label='Hủy đơn LAN-1 và trả bàn']"));
        await ClickAsync(cut.FindAll("#lan-void-final-line button").Single(x => x.TextContent.Contains("Hủy đơn và trả bàn")));
        var original = Assert.Single(client.VoidPosts);
        Assert.NotNull(store.Pending);
        await ClickAsync(Btn(cut, "Kiểm tra và thử lại sửa đơn"));
        Assert.Equal(2, client.VoidPosts.Count);
        Assert.All(client.VoidPosts, command => Assert.Equal(original.CommandId, command.CommandId));
        client.VoidReceiptAvailable = true;
        await ClickAsync(Btn(cut, "Kiểm tra và thử lại sửa đơn"));
        Assert.Null(store.Pending);
        Assert.Equal(2, client.VoidPosts.Count);
    }

    [Fact]
    public async Task Restored_final_void_for_absent_bill_recovers_receipt_without_reposting()
    {
        var client = new RecordingBusinessClient();
        var command = new LanVoidFinalLineCommand(Guid.NewGuid(), "gone", 2, new string('A', 64), "table", "observed");
        var store = new RecordingBillEditIntentStore { Pending = LanBillEditIntent.ForFinalLineVoid(command) };
        Services.AddSingleton<ILanBusinessClient>(client);
        Services.AddSingleton<ILanBillEditIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Contains("Có lần sửa đơn chưa rõ kết quả", cut.Markup));
        await ClickAsync(Btn(cut, "Kiểm tra và thử lại sửa đơn"));
        Assert.Equal(command, Assert.Single(client.VoidReceipts));
        Assert.Empty(client.VoidPosts);
        Assert.Null(store.Pending);
    }

    [Fact]
    public async Task Addition_editor_validates_fields_and_options_then_persists_before_post()
    {
        var client = OptionsClient();
        client.Menu.Add(new("tea", "Trà", 20_000m, "Trà", null));
        var store = new RecordingBillEditIntentStore();
        client.BeforeAdditionPost = command => Assert.Equal(command.CommandId, store.Pending!.CommandId);
        Services.AddSingleton<ILanBusinessClient>(client);
        Services.AddSingleton<ILanBillEditIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[aria-label='Thêm món vào đơn LAN-1']")));
        await ClickAsync(cut.Find("button[aria-label='Thêm món vào đơn LAN-1']"));
        var save = cut.FindAll("#lan-line-options-editor button").Single(x => x.TextContent.Contains("Thêm món"));
        await ClickAsync(save);
        Assert.Equal("true", cut.Find("#lan-add-product").GetAttribute("aria-invalid"));
        await ClickAsync(cut.Find("#lan-add-product-list [data-slot='combobox-item']"));
        cut.Find("#lan-add-quantity").Change("0");
        await ClickAsync(save);
        Assert.Equal("true", cut.Find("#lan-add-quantity").GetAttribute("aria-invalid"));
        cut.Find("#lan-add-quantity").Change("2");
        await ClickAsync(save);
        Assert.Equal("true", cut.Find("#lan-line-option-size").GetAttribute("aria-invalid"));
        Assert.Empty(client.AdditionPosts);
        await ClickAsync(cut.Find("#lan-line-option-size-list [data-slot='combobox-item']"));
        cut.Find("#lan-add-note").Change("ít đá");
        await ClickAsync(save);
        var command = Assert.Single(client.AdditionPosts);
        Assert.Equal("tea", command.ProductId);
        Assert.Equal(2, command.Quantity);
        Assert.Equal("ít đá", command.Note);
        Assert.Equal(new LanBillOptionSelection("size", "large"), Assert.Single(command.Selections));
        Assert.Equal(LanBillEditIntentKind.LineAddition, Assert.Single(store.SavedKinds));
        Assert.Null(store.Pending);
    }

    [Fact]
    public async Task Unknown_addition_retries_original_id_and_never_replaces_pending_intent()
    {
        var client = OptionsClient();
        client.Menu.Add(new("tea", "Trà", 20_000m, "Trà", null));
        client.AdditionReceiptAvailable = false;
        var store = new RecordingBillEditIntentStore();
        Services.AddSingleton<ILanBusinessClient>(client);
        Services.AddSingleton<ILanBillEditIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[aria-label='Thêm món vào đơn LAN-1']")));
        await ClickAsync(cut.Find("button[aria-label='Thêm món vào đơn LAN-1']"));
        await ClickAsync(cut.Find("#lan-add-product-list [data-slot='combobox-item']"));
        await ClickAsync(cut.Find("#lan-line-option-size-list [data-slot='combobox-item']"));
        await ClickAsync(cut.FindAll("#lan-line-options-editor button").Single(x => x.TextContent.Contains("Thêm món")));
        var original = Assert.Single(client.AdditionPosts);
        Assert.NotNull(store.Pending);
        Assert.True(cut.Find("button[aria-label='Thêm món vào đơn LAN-1']").HasAttribute("disabled"));
        await ClickAsync(Btn(cut, "Kiểm tra và thử lại sửa đơn"));
        Assert.Equal(2, client.AdditionPosts.Count);
        Assert.All(client.AdditionPosts, command => Assert.Equal(original.CommandId, command.CommandId));
        client.AdditionReceiptAvailable = true;
        await ClickAsync(Btn(cut, "Kiểm tra và thử lại sửa đơn"));
        Assert.Null(store.Pending);
        Assert.Equal(2, client.AdditionPosts.Count);
    }

    [Fact]
    public async Task Addition_storage_failure_blocks_post_and_other_sales()
    {
        var client = OptionsClient();
        client.Menu.Add(new("coffee", "Cà phê", 30_000m, "Cà phê", null));
        var store = new RecordingBillEditIntentStore { FailSave = true };
        Services.AddSingleton<ILanBusinessClient>(client);
        Services.AddSingleton<ILanBillEditIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[aria-label='Thêm món vào đơn LAN-1']")));
        await ClickAsync(cut.Find("button[aria-label='Thêm món vào đơn LAN-1']"));
        await ClickAsync(cut.Find("#lan-add-product-list [data-slot='combobox-item']"));
        await ClickAsync(cut.FindAll("#lan-line-options-editor button").Single(x => x.TextContent.Contains("Thêm món")));
        Assert.Empty(client.AdditionPosts);
        Assert.True(cut.Find("button[aria-label='Thêm món vào đơn LAN-1']").HasAttribute("disabled"));
    }

    [Fact]
    public async Task Restored_addition_queries_exact_receipt_without_posting_for_absent_bill()
    {
        var client = new RecordingBusinessClient();
        var command = new LanAddBillLineCommand(Guid.NewGuid(), "gone", 3, "tea", 2, "note", [new("size", "large")]);
        var store = new RecordingBillEditIntentStore { Pending = LanBillEditIntent.ForLineAddition(command) };
        Services.AddSingleton<ILanBusinessClient>(client);
        Services.AddSingleton<ILanBillEditIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Contains("Có lần sửa đơn chưa rõ kết quả", cut.Markup));
        await ClickAsync(Btn(cut, "Kiểm tra và thử lại sửa đơn"));
        Assert.Equal(command, Assert.Single(client.AdditionReceipts));
        Assert.Null(store.Pending);
        Assert.Empty(client.AdditionPosts);
    }

    [Fact]
    public async Task Removal_requires_confirmation_persists_before_post_and_recovers_lost_reply()
    {
        var client = OptionsClient();
        client.BillDetails["bill"] = client.BillDetails["bill"] with { Lines =
            [client.BillDetails["bill"].Lines[0], new("coffee", "Cà phê", 1, 30_000m, LineFingerprint: new string('B', 64))] };
        var store = new RecordingBillEditIntentStore();
        client.BeforeRemovalPost = command => Assert.Equal(command, store.Pending!.LineRemoval);
        Services.AddSingleton<ILanBusinessClient>(client);
        Services.AddSingleton<ILanBillEditIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[aria-label='Xóa Trà khỏi đơn LAN-1']")));
        await ClickAsync(cut.Find("button[aria-label='Xóa Trà khỏi đơn LAN-1']"));
        Assert.Empty(client.RemovalPosts);
        await ClickAsync(Btn(cut, "Xóa dòng món"));
        var command = Assert.Single(client.RemovalPosts);
        Assert.Equal(0, command.LineIndex);
        Assert.Equal(new string('A', 64), command.ExpectedLineFingerprint);
        Assert.Equal(command, Assert.Single(client.RemovalReceipts));
        Assert.Null(store.Pending);
    }

    [Fact]
    public async Task Restored_removal_uses_exact_receipt_without_reposting_when_bill_is_absent()
    {
        var client = new RecordingBusinessClient();
        var command = new LanRemoveBillLineCommand(Guid.NewGuid(), "gone", 3, 1, new string('C', 64));
        var store = new RecordingBillEditIntentStore { Pending = LanBillEditIntent.ForLineRemoval(command) };
        Services.AddSingleton<ILanBusinessClient>(client);
        Services.AddSingleton<ILanBillEditIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Contains("Có lần sửa đơn chưa rõ kết quả", cut.Markup));
        await ClickAsync(Btn(cut, "Kiểm tra và thử lại sửa đơn"));
        cut.WaitForAssertion(() => Assert.Equal(command, Assert.Single(client.RemovalReceipts)));
        cut.WaitForAssertion(() => Assert.Null(store.Pending));
        Assert.Empty(client.RemovalPosts);
    }

    private static RecordingBusinessClient OptionsClient()
    {
        var client = new RecordingBusinessClient();
        client.Bills.Add(new("bill", "LAN-1", 1, OpenBillState.Open));
        client.BillDetails["bill"] = new(client.Bills[0],
            [new("tea", "Trà", 1, 20_000m, CanChangeQuantity: false,
                LineFingerprint: new string('A', 64), OptionSelections: [])]);
        client.OptionGroups.Add(new("size", "Cỡ", OptionSelectionMode.Single, 1, 1, 0,
            Values: [new("large", "Lớn", 5_000m, 0), new("retired", "Cũ", 0m, 1, IsAvailable: false)]));
        client.OptionAssignments.Add(new("tea", "size", 0, true));
        return client;
    }

    [Fact]
    public async Task Options_editor_validates_required_group_and_saves_ids_before_post()
    {
        var client = OptionsClient();
        var store = new RecordingBillEditIntentStore();
        client.BeforeOptionsPost = command => Assert.Equal(command.CommandId, store.Pending?.CommandId);
        Services.AddSingleton<ILanBusinessClient>(client);
        Services.AddSingleton<ILanBillEditIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[aria-label='Sửa lựa chọn Trà trong đơn LAN-1']")));
        await ClickAsync(cut.Find("button[aria-label='Sửa lựa chọn Trà trong đơn LAN-1']"));
        await ClickAsync(Btn(cut, "Lưu lựa chọn"));
        Assert.Empty(client.OptionPostIntents);
        Assert.Equal("true", cut.Find("#lan-line-option-size").GetAttribute("aria-invalid"));
        var items = cut.FindAll("#lan-line-option-size-list [data-slot='combobox-item']");
        Assert.Single(items);
        await ClickAsync(items.Single());
        await ClickAsync(Btn(cut, "Lưu lựa chọn"));
        var command = Assert.Single(client.OptionPostIntents);
        Assert.Equal(new LanBillOptionSelection("size", "large"), Assert.Single(command.Selections));
        Assert.Equal(0, command.LineIndex);
        Assert.Equal(new string('A', 64), command.ExpectedLineFingerprint);
        Assert.Equal(LanBillEditIntentKind.LineOptions, Assert.Single(store.SavedKinds));
        Assert.Null(store.Pending); // Lost response recovered by exact receipt.
    }

    [Fact]
    public async Task Unknown_options_reply_blocks_new_edits_and_retries_original_intent()
    {
        var client = OptionsClient();
        client.OptionsReceiptAvailable = false;
        var store = new RecordingBillEditIntentStore();
        Services.AddSingleton<ILanBusinessClient>(client);
        Services.AddSingleton<ILanBillEditIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[aria-label='Sửa lựa chọn Trà trong đơn LAN-1']")));
        await ClickAsync(cut.Find("button[aria-label='Sửa lựa chọn Trà trong đơn LAN-1']"));
        await ClickAsync(cut.Find("#lan-line-option-size-list [data-slot='combobox-item']"));
        await ClickAsync(Btn(cut, "Lưu lựa chọn"));
        var first = Assert.Single(client.OptionPostIntents);
        Assert.NotNull(store.Pending);
        Assert.True(Btn(cut, "Lưu lựa chọn").HasAttribute("disabled"));
        await ClickAsync(Btn(cut, "Kiểm tra và thử lại sửa đơn"));
        Assert.Equal(2, client.OptionPostIntents.Count);
        Assert.All(client.OptionPostIntents, x => Assert.Equal(first.CommandId, x.CommandId));
        Assert.All(client.OptionReceiptIntents, x => Assert.Equal(first.Selections, x.Selections));
        client.OptionsReceiptAvailable = true;
        await ClickAsync(Btn(cut, "Kiểm tra và thử lại sửa đơn"));
        Assert.Null(store.Pending);
        Assert.Equal(2, client.OptionPostIntents.Count);
    }

    [Fact]
    public async Task Multiple_options_enforces_maximum_and_optional_group_can_be_cleared()
    {
        var client = OptionsClient();
        client.OptionGroups[0] = new("size", "Cỡ", OptionSelectionMode.Multiple, 2, 2, 0,
            Values: [new("one", "Một", 0m, 0), new("two", "Hai", 1_000m, 1), new("three", "Ba", 2_000m, 2)]);
        client.OptionAssignments[0] = new("tea", "size", 0, false);
        var store = new RecordingBillEditIntentStore();
        Services.AddSingleton<ILanBusinessClient>(client);
        Services.AddSingleton<ILanBillEditIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[aria-label='Sửa lựa chọn Trà trong đơn LAN-1']")));
        await ClickAsync(cut.Find("button[aria-label='Sửa lựa chọn Trà trong đơn LAN-1']"));
        for (var i = 0; i < 3; i++)
            await ClickAsync(cut.FindAll("#lan-line-option-size-list [data-slot='combobox-item']").First());
        await ClickAsync(Btn(cut, "Lưu lựa chọn"));
        Assert.Empty(client.OptionPostIntents);
        Assert.Equal("true", cut.Find("#lan-line-option-size").GetAttribute("aria-invalid"));
        await ClickAsync(cut.Find("button[aria-label='Bỏ Một trong Cỡ']"));
        await ClickAsync(cut.Find("button[aria-label='Bỏ Hai trong Cỡ']"));
        await ClickAsync(cut.Find("button[aria-label='Bỏ Ba trong Cỡ']"));
        await ClickAsync(Btn(cut, "Lưu lựa chọn"));
        Assert.Empty(Assert.Single(client.OptionPostIntents).Selections);
        Assert.Null(store.Pending);
    }

    [Fact]
    public async Task Archived_assigned_group_is_disabled_and_cannot_be_silently_dropped()
    {
        var client = OptionsClient();
        client.OptionGroups[0] = client.OptionGroups[0] with { IsArchived = true, IsAvailable = false };
        Services.AddSingleton<ILanBusinessClient>(client);
        Services.AddSingleton<ILanBillEditIntentStore>(new RecordingBillEditIntentStore());
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[aria-label='Sửa lựa chọn Trà trong đơn LAN-1']")));
        await ClickAsync(cut.Find("button[aria-label='Sửa lựa chọn Trà trong đơn LAN-1']"));
        Assert.True(cut.Find("#lan-line-option-size").HasAttribute("disabled"));
        await ClickAsync(Btn(cut, "Lưu lựa chọn"));
        Assert.Empty(client.OptionPostIntents);
        Assert.Contains("Chọn đủ số lượng hợp lệ", cut.Markup);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Missing_group_or_storage_failure_never_posts_options(bool storageFails)
    {
        var client = OptionsClient();
        if (!storageFails) client.OptionGroups.Clear();
        Services.AddSingleton<ILanBusinessClient>(client);
        Services.AddSingleton<ILanBillEditIntentStore>(new RecordingBillEditIntentStore { FailSave = storageFails });
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[aria-label='Sửa lựa chọn Trà trong đơn LAN-1']")));
        await ClickAsync(cut.Find("button[aria-label='Sửa lựa chọn Trà trong đơn LAN-1']"));
        if (storageFails) await ClickAsync(cut.Find("#lan-line-option-size-list [data-slot='combobox-item']"));
        await ClickAsync(Btn(cut, "Lưu lựa chọn"));
        Assert.Empty(client.OptionPostIntents);
        Assert.Contains(storageFails ? "Không lưu được yêu cầu" : "Chọn đủ số lượng hợp lệ", cut.Markup);
    }

    [Fact]
    public async Task Configured_saved_line_shows_note_and_options_without_offering_unsupported_quantity_write()
    {
        var transport = new RecordingBusinessClient();
        transport.Bills.Add(new LanBillSummary("bill", "LAN-1", 1, OpenBillState.Open));
        transport.BillDetails["bill"] = new LanBillDetail(transport.Bills[0],
            [new LanBillLine("tea", "Trà", 1, 20_000m, "Không đá", ["Ít đường"], false, new string('F', 64))]);
        Services.AddSingleton<ILanBusinessClient>(transport);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Contains("Ghi chú: Không đá", cut.Markup));
        Assert.Contains("Ít đường", cut.Markup);
        var increase = cut.Find("button[aria-label='Tăng Trà trong đơn LAN-1']");
        Assert.True(increase.HasAttribute("disabled"));
        var note = cut.Find("button[aria-label='Sửa ghi chú Trà trong đơn LAN-1']");
        Assert.False(note.HasAttribute("disabled"));
        await ClickAsync(increase);
        Assert.Empty(transport.EditIntents);
    }

    [Fact]
    public async Task Lan_saved_line_note_saves_before_post_and_reloads_authoritative_note()
    {
        var store = new RecordingBillEditIntentStore();
        var transport = new RecordingBusinessClient();
        transport.Bills.Add(new LanBillSummary("bill", "LAN-1", 1, OpenBillState.Open));
        transport.BillDetails["bill"] = new LanBillDetail(transport.Bills[0],
            [new LanBillLine("tea", "Trà", 1, 20_000m, LineFingerprint: new string('A', 64))]);
        Services.AddSingleton<ILanBusinessClient>(transport);
        Services.AddSingleton<ILanBillEditIntentStore>(store);

        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[aria-label='Sửa ghi chú Trà trong đơn LAN-1']")));
        await ClickAsync(cut.Find("button[aria-label='Sửa ghi chú Trà trong đơn LAN-1']"));
        cut.Find("#lan-line-note").Change("ít đá");
        await ClickAsync(Btn(cut, "Lưu ghi chú"));

        cut.WaitForAssertion(() => Assert.Contains("Ghi chú: ít đá", cut.Markup));
        Assert.Single(transport.NoteIntents);
        Assert.Equal(LanBillEditIntentKind.LineNote, store.SavedKinds.Single());
        Assert.Null(store.Pending);
        Assert.Equal(transport.NoteIntents.Single().CommandId, store.ClearedId);
    }

    [Fact]
    public async Task Existing_note_can_be_cleared_even_when_quantity_edit_is_unsafe()
    {
        var store = new RecordingBillEditIntentStore();
        var transport = new RecordingBusinessClient();
        transport.Bills.Add(new LanBillSummary("bill", "LAN-1", 1, OpenBillState.Open));
        transport.BillDetails["bill"] = new LanBillDetail(transport.Bills[0],
            [new LanBillLine("tea", "Trà", 1, 20_000m, "Không đá", [], false, new string('G', 64))]);
        Services.AddSingleton<ILanBusinessClient>(transport);
        Services.AddSingleton<ILanBillEditIntentStore>(store);

        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Contains("Ghi chú: Không đá", cut.Markup));
        Assert.True(cut.Find("button[aria-label='Tăng Trà trong đơn LAN-1']").HasAttribute("disabled"));
        await ClickAsync(cut.Find("button[aria-label='Sửa ghi chú Trà trong đơn LAN-1']"));
        cut.Find("#lan-line-note").Change("");
        await ClickAsync(Btn(cut, "Lưu ghi chú"));

        cut.WaitForAssertion(() => Assert.DoesNotContain("Ghi chú:", cut.Markup));
        Assert.Equal("", Assert.Single(transport.NoteIntents).Note);
        Assert.Null(store.Pending);
    }

    [Fact]
    public async Task Configured_line_note_can_be_edited_by_fingerprint_without_quantity_permission()
    {
        var transport = new RecordingBusinessClient();
        transport.Bills.Add(new LanBillSummary("bill", "LAN-1", 1, OpenBillState.Open));
        transport.BillDetails["bill"] = new LanBillDetail(transport.Bills[0],
            [new LanBillLine("tea", "Trà", 1, 20_000m, null, ["Ít đường"], false, new string('H', 64))]);
        Services.AddSingleton<ILanBusinessClient>(transport);
        Services.AddSingleton<ILanBillEditIntentStore>(new RecordingBillEditIntentStore());

        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Contains("Ít đường", cut.Markup));
        Assert.True(cut.Find("button[aria-label='Tăng Trà trong đơn LAN-1']").HasAttribute("disabled"));
        var note = cut.Find("button[aria-label='Sửa ghi chú Trà trong đơn LAN-1']");
        Assert.False(note.HasAttribute("disabled"));
        await ClickAsync(note);
        cut.Find("#lan-line-note").Change("ít đá");
        await ClickAsync(Btn(cut, "Lưu ghi chú"));

        cut.WaitForAssertion(() => Assert.Contains("Ghi chú: ít đá", cut.Markup));
        Assert.Single(transport.NoteIntents);
    }

    [Fact]
    public async Task Committed_lost_note_response_receipt_clears_storage_without_repost()
    {
        var store = new RecordingBillEditIntentStore();
        var transport = new RecordingBusinessClient { LoseNoteReply = true, CommitNoteBeforeLostReply = true };
        transport.Bills.Add(new LanBillSummary("bill", "LAN-1", 1, OpenBillState.Open));
        transport.BillDetails["bill"] = new LanBillDetail(transport.Bills[0],
            [new LanBillLine("tea", "Trà", 1, 20_000m, LineFingerprint: new string('I', 64))]);
        Services.AddSingleton<ILanBusinessClient>(transport);
        Services.AddSingleton<ILanBillEditIntentStore>(store);

        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[aria-label='Sửa ghi chú Trà trong đơn LAN-1']")));
        await ClickAsync(cut.Find("button[aria-label='Sửa ghi chú Trà trong đơn LAN-1']"));
        cut.Find("#lan-line-note").Change("ít đá");
        await ClickAsync(Btn(cut, "Lưu ghi chú"));

        cut.WaitForAssertion(() => Assert.Contains("Ghi chú: ít đá", cut.Markup));
        Assert.Single(transport.NoteIntents);
        Assert.Equal(1, transport.NoteReceiptLookups);
        Assert.Null(store.Pending);
    }

    [Fact]
    public async Task Lost_note_response_receipt_then_retry_uses_same_command_id()
    {
        var store = new RecordingBillEditIntentStore();
        var transport = new RecordingBusinessClient { LoseNoteReply = true };
        transport.Bills.Add(new LanBillSummary("bill", "LAN-1", 1, OpenBillState.Open));
        transport.BillDetails["bill"] = new LanBillDetail(transport.Bills[0],
            [new LanBillLine("tea", "Trà", 1, 20_000m, LineFingerprint: new string('B', 64))]);
        Services.AddSingleton<ILanBusinessClient>(transport);
        Services.AddSingleton<ILanBillEditIntentStore>(store);

        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[aria-label='Sửa ghi chú Trà trong đơn LAN-1']")));
        await ClickAsync(cut.Find("button[aria-label='Sửa ghi chú Trà trong đơn LAN-1']"));
        cut.Find("#lan-line-note").Change("ít đường");
        await ClickAsync(Btn(cut, "Lưu ghi chú"));
        cut.WaitForAssertion(() => Assert.Contains("Chưa xác nhận được lần sửa đơn", cut.Markup));
        await ClickAsync(Btn(cut, "Kiểm tra và thử lại sửa đơn"));

        cut.WaitForAssertion(() => Assert.Contains("Ghi chú: ít đường", cut.Markup));
        Assert.Equal(2, transport.NoteIntents.Count);
        Assert.Equal(transport.NoteIntents[0].CommandId, transport.NoteIntents[1].CommandId);
        Assert.True(transport.NoteReceiptLookups >= 1);
        Assert.Null(store.Pending);
    }

    [Fact]
    public async Task Note_edit_storage_failure_never_posts()
    {
        var store = new RecordingBillEditIntentStore { FailSave = true };
        var transport = new RecordingBusinessClient();
        transport.Bills.Add(new LanBillSummary("bill", "LAN-1", 1, OpenBillState.Open));
        transport.BillDetails["bill"] = new LanBillDetail(transport.Bills[0],
            [new LanBillLine("tea", "Trà", 1, 20_000m, LineFingerprint: new string('C', 64))]);
        Services.AddSingleton<ILanBusinessClient>(transport);
        Services.AddSingleton<ILanBillEditIntentStore>(store);

        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[aria-label='Sửa ghi chú Trà trong đơn LAN-1']")));
        await ClickAsync(cut.Find("button[aria-label='Sửa ghi chú Trà trong đơn LAN-1']"));
        cut.Find("#lan-line-note").Change("ít đá");
        await ClickAsync(Btn(cut, "Lưu ghi chú"));

        cut.WaitForAssertion(() => Assert.Contains("Không lưu được yêu cầu sửa đơn", cut.Markup));
        Assert.Empty(transport.NoteIntents);
    }

    [Fact]
    public async Task Restored_options_intent_recovers_exact_receipt_without_reposting()
    {
        var command = new LanChangeBillLineOptionsCommand(Guid.NewGuid(), "bill", 1, 0,
            new string('D', 64), [new("size", "large")]);
        var store = new RecordingBillEditIntentStore { Pending = LanBillEditIntent.ForLineOptions(command) };
        var transport = new RecordingBusinessClient();
        Services.AddSingleton<ILanBusinessClient>(transport);
        Services.AddSingleton<ILanBillEditIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Contains("Có lần sửa đơn chưa rõ kết quả", cut.Markup));
        await ClickAsync(Btn(cut, "Kiểm tra và thử lại sửa đơn"));
        cut.WaitForAssertion(() => Assert.Null(store.Pending));
        var lookedUp = Assert.Single(transport.OptionReceiptIntents);
        Assert.Equal(command.CommandId, lookedUp.CommandId);
        Assert.Equal(command.Selections, lookedUp.Selections);
        Assert.Empty(transport.OptionPostIntents);
    }

    [Fact]
    public async Task Restored_note_intent_blocks_new_edits_until_exact_recovery()
    {
        var command = new LanChangeBillLineNoteCommand(Guid.NewGuid(), "bill", 1, 0, new string('D', 64), "ít đá");
        var store = new RecordingBillEditIntentStore { Pending = LanBillEditIntent.ForLineNote(command) };
        var transport = new RecordingBusinessClient();
        transport.Bills.Add(new LanBillSummary("bill", "LAN-1", 1, OpenBillState.Open));
        transport.BillDetails["bill"] = new LanBillDetail(transport.Bills[0],
            [new LanBillLine("tea", "Trà", 1, 20_000m, LineFingerprint: new string('D', 64))]);
        Services.AddSingleton<ILanBusinessClient>(transport);
        Services.AddSingleton<ILanBillEditIntentStore>(store);

        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Contains("Có lần sửa đơn chưa rõ kết quả", cut.Markup));
        Assert.True(cut.Find("button[aria-label='Sửa ghi chú Trà trong đơn LAN-1']").HasAttribute("disabled"));
        await ClickAsync(Btn(cut, "Kiểm tra và thử lại sửa đơn"));

        cut.WaitForAssertion(() => Assert.Contains("Ghi chú: ít đá", cut.Markup));
        Assert.Single(transport.NoteIntents);
        Assert.Equal(command.CommandId, transport.NoteIntents.Single().CommandId);
        Assert.Null(store.Pending);
    }

    [Fact]
    public async Task Note_text_length_validation_is_field_local_and_does_not_post()
    {
        var transport = new RecordingBusinessClient();
        transport.Bills.Add(new LanBillSummary("bill", "LAN-1", 1, OpenBillState.Open));
        transport.BillDetails["bill"] = new LanBillDetail(transport.Bills[0],
            [new LanBillLine("tea", "Trà", 1, 20_000m, LineFingerprint: new string('E', 64))]);
        Services.AddSingleton<ILanBusinessClient>(transport);
        Services.AddSingleton<ILanBillEditIntentStore>(new RecordingBillEditIntentStore());

        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[aria-label='Sửa ghi chú Trà trong đơn LAN-1']")));
        await ClickAsync(cut.Find("button[aria-label='Sửa ghi chú Trà trong đơn LAN-1']"));
        cut.Find("#lan-line-note").Change(new string('x', 501));
        await ClickAsync(Btn(cut, "Lưu ghi chú"));

        cut.WaitForAssertion(() => Assert.Contains("Ghi chú tối đa 500 ký tự", cut.Markup));
        Assert.Empty(transport.NoteIntents);
    }

    [Fact]
    public async Task Retrying_unknown_remote_quantity_edit_reuses_command_id_and_updates_authoritative_bill()
    {
        var transport = new RecordingBusinessClient { LoseEditReply = true };
        transport.Bills.Add(new LanBillSummary("bill", "LAN-1", 1, OpenBillState.Open));
        transport.BillDetails["bill"] = new LanBillDetail(transport.Bills[0], [new LanBillLine("tea", "Trà", 1, 20_000m)]);
        Services.AddSingleton<ILanBusinessClient>(transport);

        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[aria-label='Tăng Trà trong đơn LAN-1']")));
        await ClickAsync(cut.Find("button[aria-label='Tăng Trà trong đơn LAN-1']"));
        cut.WaitForAssertion(() => Assert.Contains("Chưa xác nhận được lần sửa đơn", cut.Markup));
        await ClickAsync(Btn(cut, "Kiểm tra và thử lại sửa đơn"));

        cut.WaitForAssertion(() => Assert.Equal(2, transport.Bills.Single().Revision));
        Assert.Equal(2, transport.BillDetails["bill"].Lines.Single().Quantity);
        Assert.Equal(2, transport.EditIntents.Count);
        Assert.Equal(transport.EditIntents[0].CommandId, transport.EditIntents[1].CommandId);
        Assert.Equal(2, transport.Bills.Single().Revision);
    }

    [Fact]
    public async Task Restored_remote_edit_blocks_new_edits_until_exact_receipt_recovery()
    {
        var intent = new LanChangeBillQuantityCommand(Guid.NewGuid(), "bill", 1, "tea", 1);
        var store = new RecordingBillEditIntentStore { Pending = LanBillEditIntent.ForQuantity(intent) };
        var transport = new RecordingBusinessClient();
        transport.Bills.Add(new LanBillSummary("bill", "LAN-1", 1, OpenBillState.Open));
        transport.BillDetails["bill"] = new LanBillDetail(transport.Bills[0], [new LanBillLine("tea", "Trà", 1, 20_000m)]);
        Services.AddSingleton<ILanBusinessClient>(transport);
        Services.AddSingleton<ILanBillEditIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Contains("Có lần sửa đơn chưa rõ kết quả", cut.Markup));
        Assert.True(cut.Find("button[aria-label='Tăng Trà trong đơn LAN-1']").HasAttribute("disabled"));
        await ClickAsync(Btn(cut, "Kiểm tra và thử lại sửa đơn"));
        cut.WaitForAssertion(() => Assert.Null(store.Pending));
        Assert.Single(transport.EditIntents);
        Assert.Equal(intent, transport.EditIntents.Single());
        Assert.Equal(intent.CommandId, store.ClearedId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Restored_edit_with_stale_or_missing_bill_retries_original_intent_before_clearing(bool stale)
    {
        var intent = new LanChangeBillQuantityCommand(Guid.NewGuid(), "bill", 1, "tea", 1);
        var store = new RecordingBillEditIntentStore { Pending = LanBillEditIntent.ForQuantity(intent) };
        var transport = new RecordingBusinessClient();
        if (stale)
        {
            transport.Bills.Add(new LanBillSummary("bill", "LAN-1", 2, OpenBillState.Open));
            transport.BillDetails["bill"] = new LanBillDetail(transport.Bills[0], [new LanBillLine("tea", "Trà", 3, 20_000m)]);
        }
        Services.AddSingleton<ILanBusinessClient>(transport);
        Services.AddSingleton<ILanBillEditIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Contains("Kiểm tra và thử lại sửa đơn", cut.Markup));
        await ClickAsync(Btn(cut, "Kiểm tra và thử lại sửa đơn"));
        cut.WaitForAssertion(() => Assert.Null(store.Pending));
        Assert.Equal(intent, Assert.Single(transport.EditIntents));
        Assert.Equal(intent.CommandId, store.ClearedId);
    }

    [Fact]
    public async Task Bill_edit_storage_failure_never_sends_command()
    {
        var store = new RecordingBillEditIntentStore { FailSave = true };
        var transport = new RecordingBusinessClient();
        transport.Bills.Add(new LanBillSummary("bill", "LAN-1", 1, OpenBillState.Open));
        transport.BillDetails["bill"] = new LanBillDetail(transport.Bills[0], [new LanBillLine("tea", "Trà", 1, 20_000m)]);
        Services.AddSingleton<ILanBusinessClient>(transport);
        Services.AddSingleton<ILanBillEditIntentStore>(store);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[aria-label='Tăng Trà trong đơn LAN-1']")));
        await ClickAsync(cut.Find("button[aria-label='Tăng Trà trong đơn LAN-1']"));
        cut.WaitForAssertion(() => Assert.Contains("Không lưu được yêu cầu sửa đơn", cut.Markup));
        Assert.Empty(transport.EditIntents);
        Assert.True(cut.Find("button[aria-label='Tăng Trà trong đơn LAN-1']").HasAttribute("disabled"));
    }

    [Fact]
    public void Simultaneous_restored_cash_and_edit_intents_require_support_instead_of_discarding_one()
    {
        var transport = new RecordingBusinessClient();
        transport.Bills.Add(new LanBillSummary("bill", "LAN-1", 2, OpenBillState.PaymentInProgress));
        transport.BillDetails["bill"] = new LanBillDetail(transport.Bills[0], [new LanBillLine("tea", "Trà", 1, 20_000m)]);
        var cash = new RecordingCashIntentStore { Pending = new(Guid.NewGuid(), "bill", 2, 50_000m) };
        var edit = new RecordingBillEditIntentStore { Pending = LanBillEditIntent.ForQuantity(new(Guid.NewGuid(), "bill", 1, "tea", 1)) };
        Services.AddSingleton<ILanBusinessClient>(transport);
        Services.AddSingleton<ILanCashPaymentIntentStore>(cash);
        Services.AddSingleton<ILanBillEditIntentStore>(edit);
        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Contains("nhiều yêu cầu LAN chưa đối soát", cut.Markup));
        Assert.NotNull(cash.Pending);
        Assert.NotNull(edit.Pending);
        Assert.True(Btn(cut, "Thu tiền mặt").HasAttribute("disabled"));
        Assert.True(Btn(cut, "Kiểm tra và thử lại sửa đơn").HasAttribute("disabled"));
    }

    [Fact]
    public async Task Lost_table_reservation_reply_is_recovered_before_bill_create()
    {
        var transport = new RecordingBusinessClient { LoseReserveReply = true };
        Seed(transport);
        Services.AddSingleton<ILanBusinessClient>(transport);

        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[aria-label='Thêm Trà']")));
        AddItemAndTable(cut);
        await ClickAsync(Btn(cut, "Gửi đơn"));

        cut.WaitForAssertion(() => Assert.Single(transport.CreateIntents));
        Assert.NotNull(transport.CreateIntents[0].ReservationId);
        Assert.Equal(transport.Reservations.Keys.Single(), transport.CreateIntents[0].ReservationId);
    }

    [Fact]
    public async Task Retrying_an_unresolved_create_reuses_the_same_command_id_and_never_duplicates_the_bill()
    {
        var transport = new RecordingBusinessClient { LoseCreateReply = true };
        Seed(transport);
        Services.AddSingleton<ILanBusinessClient>(transport);

        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[aria-label='Thêm Trà']")));

        AddItemAndTable(cut);
        await ClickAsync(Btn(cut, "Gửi đơn"));

        // First attempt: the reply is lost, so the screen must not claim success and must keep the cart.
        cut.WaitForAssertion(() => Assert.Contains("Chưa xác nhận được đơn", cut.Markup));
        Assert.Single(transport.CreateIntents);
        Assert.Empty(transport.CommittedBills);

        await ClickAsync(Btn(cut, "Gửi đơn"));
        cut.WaitForAssertion(() => Assert.Equal(2, transport.CreateIntents.Count));

        // A retry of the same unresolved action must not mint a second command ID.
        Assert.Equal(transport.CreateIntents[0].CommandId, transport.CreateIntents[1].CommandId);
        Assert.Equal(transport.CreateIntents[0].Lines.Single().ProductId,
            transport.CreateIntents[1].Lines.Single().ProductId);
        Assert.Equal(transport.CreateIntents[0].ExpectedTableRevision,
            transport.CreateIntents[1].ExpectedTableRevision);
        // At most one bill exists for one operator action, even after the ambiguous first attempt.
        Assert.Single(transport.CommittedBills);
    }

    [Fact]
    public async Task Changed_cart_is_a_new_intent_and_conflict_reloads_instead_of_overwriting()
    {
        var transport = new RecordingBusinessClient();
        Seed(transport);
        Services.AddSingleton<ILanBusinessClient>(transport);

        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[aria-label='Thêm Trà']")));
        AddItemAndTable(cut);

        transport.CreateOutcome = LanCreateBillOutcome.Conflict;
        await ClickAsync(Btn(cut, "Gửi đơn"));
        cut.WaitForAssertion(() => Assert.Contains("vừa thay đổi trên thiết bị khác", cut.Markup));
        Assert.Single(transport.CreateIntents);

        // The cart is still intact, so the operator can decide. Adding another unit is a new intent.
        cut.Find("button[aria-label='Tăng Trà']").Click();
        transport.CreateOutcome = LanCreateBillOutcome.Applied;
        await ClickAsync(Btn(cut, "Gửi đơn"));
        cut.WaitForAssertion(() => Assert.Equal(2, transport.CreateIntents.Count));
        Assert.NotEqual(transport.CreateIntents[0].CommandId, transport.CreateIntents[1].CommandId);
        Assert.Equal(2, transport.CreateIntents[1].Lines.Single().Quantity);
    }

    [Fact]
    public async Task Changed_cart_after_unknown_create_requires_receipt_lookup_and_explicit_reconciliation()
    {
        var transport = new RecordingBusinessClient { LoseCreateReply = true };
        Seed(transport);
        Services.AddSingleton<ILanBusinessClient>(transport);

        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button[aria-label='Thêm Trà']")));
        AddItemAndTable(cut);

        await ClickAsync(Btn(cut, "Gửi đơn"));
        cut.WaitForAssertion(() => Assert.Contains("Chưa xác nhận được đơn", cut.Markup));
        Assert.Single(transport.CreateIntents);

        cut.Find("button[aria-label='Tăng Trà']").Click();
        await ClickAsync(Btn(cut, "Gửi đơn"));

        cut.WaitForAssertion(() => Assert.Contains("Đã đối soát đơn trước", cut.Markup));
        Assert.Single(transport.CreateIntents);
        Assert.Equal(2, transport.CreateReceiptLookups);

        await ClickAsync(Btn(cut, "Đã đối soát đơn trước"));
        await ClickAsync(Btn(cut, "Gửi đơn"));
        cut.WaitForAssertion(() => Assert.Equal(2, transport.CreateIntents.Count));
        Assert.NotEqual(transport.CreateIntents[0].CommandId, transport.CreateIntents[1].CommandId);
        Assert.Equal(2, transport.CreateIntents[1].Lines.Single().Quantity);
    }

    [Fact]
    public async Task Changed_bill_revision_after_unknown_lock_requires_receipt_lookup_and_explicit_reconciliation()
    {
        var transport = new RecordingBusinessClient { LoseLockReply = true };
        transport.Bills.Add(new LanBillSummary("bill", "LAN-1", 1, OpenBillState.Open));
        Services.AddSingleton<ILanBusinessClient>(transport);

        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button"), x => x.TextContent.Contains("Khóa")));

        await ClickAsync(Btn(cut, "Khóa"));
        cut.WaitForAssertion(() => Assert.Contains("Chưa xác nhận được khóa đơn", cut.Markup));
        Assert.Single(transport.LockIntents);

        transport.Bills[0] = transport.Bills[0] with { Revision = 2 };
        await ClickAsync(Btn(cut, "Làm mới"));
        // Internal CAS revision is intentionally hidden from operators; next action
        // asserts that refreshed revision is used for reconciliation.
        await ClickAsync(Btn(cut, "Khóa"));

        cut.WaitForAssertion(() => Assert.Contains("Đã đối soát khóa đơn", cut.Markup));
        Assert.Single(transport.LockIntents);
        Assert.Equal(2, transport.LockReceiptLookups);

        await ClickAsync(Btn(cut, "Đã đối soát khóa đơn"));
        await ClickAsync(Btn(cut, "Khóa"));
        cut.WaitForAssertion(() => Assert.Equal(2, transport.LockIntents.Count));
        Assert.NotEqual(transport.LockIntents[0].CommandId, transport.LockIntents[1].CommandId);
        Assert.Equal(2, transport.LockIntents[1].ExpectedRevision);
    }

    [Fact]
    public async Task Unknown_lock_result_is_resolved_from_the_receipt_with_the_same_command_id()
    {
        var transport = new RecordingBusinessClient { LoseLockReply = true };
        transport.Bills.Add(new LanBillSummary("bill", "LAN-1", 1, OpenBillState.Open));
        Services.AddSingleton<ILanBusinessClient>(transport);

        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("button"), x => x.TextContent.Contains("Khóa")));

        await ClickAsync(Btn(cut, "Khóa"));
        cut.WaitForAssertion(() => Assert.Contains("Chưa xác nhận được khóa đơn", cut.Markup));
        Assert.Single(transport.LockIntents);
        Assert.Equal(1, transport.LockReceiptLookups);
        Assert.Empty(transport.CommittedLocks);

        await ClickAsync(Btn(cut, "Khóa"));
        cut.WaitForAssertion(() => Assert.Equal(2, transport.LockIntents.Count));
        // Locking is money-side intent: the retry must carry the original command ID, never a new one.
        Assert.Equal(transport.LockIntents[0].CommandId, transport.LockIntents[1].CommandId);
        Assert.Single(transport.CommittedLocks);
    }

    [Fact]
    public async Task Cash_ui_reuses_same_command_after_unknown_reply_and_receipt_recovery_clears_pending()
    {
        var transport = new RecordingBusinessClient { LoseCashReply = true, CashReceiptCommitsAfterLookup = true };
        transport.Bills.Add(new LanBillSummary("bill", "LAN-1", 2, OpenBillState.PaymentInProgress));
        transport.BillDetails["bill"] = new LanBillDetail(transport.Bills[0], [new LanBillLine("tea", "Trà", 2, 20_000m)]);
        var store = new RecordingCashIntentStore();
        Services.AddSingleton<ILanBusinessClient>(transport);
        Services.AddSingleton<ILanCashPaymentIntentStore>(store);

        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Contains("Thu tiền mặt", cut.Markup));
        cut.Find("#lan-cash-tendered-bill").Change("50000");

        await ClickAsync(Btn(cut, "Thu tiền mặt"));
        cut.WaitForAssertion(() => Assert.Contains("Kết quả thanh toán chưa rõ", cut.Markup));
        Assert.Single(transport.CashIntents);
        Assert.NotNull(store.Pending);

        await ClickAsync(Btn(cut, "Kiểm tra kết quả"));
        cut.WaitForAssertion(() => Assert.Contains("Đã thanh toán LAN-1", cut.Markup));
        Assert.Single(transport.CashIntents);
        Assert.Equal(2, transport.CashReceiptLookups);
        Assert.Null(store.Pending);
    }

    [Fact]
    public async Task Changed_tender_after_unknown_cash_requires_receipt_lookup_before_new_intent()
    {
        var transport = new RecordingBusinessClient { LoseCashReply = true };
        transport.Bills.Add(new LanBillSummary("bill", "LAN-1", 2, OpenBillState.PaymentInProgress));
        transport.BillDetails["bill"] = new LanBillDetail(transport.Bills[0], [new LanBillLine("tea", "Trà", 2, 20_000m)]);
        var store = new RecordingCashIntentStore();
        Services.AddSingleton<ILanBusinessClient>(transport);
        Services.AddSingleton<ILanCashPaymentIntentStore>(store);

        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Contains("Thu tiền mặt", cut.Markup));
        cut.Find("#lan-cash-tendered-bill").Change("50000");
        await ClickAsync(Btn(cut, "Thu tiền mặt"));
        cut.WaitForAssertion(() => Assert.Contains("Kết quả thanh toán chưa rõ", cut.Markup));

        cut.Find("#lan-cash-tendered-bill").Change("60000");
        await ClickAsync(Btn(cut, "Thu tiền mặt"));

        cut.WaitForAssertion(() => Assert.Contains("Còn một thanh toán chưa rõ", cut.Markup));
        Assert.Single(transport.CashIntents);
        Assert.Equal(2, transport.CashReceiptLookups);
        Assert.NotNull(store.Pending);
    }

    [Fact]
    public async Task Restart_after_pre_send_persistence_restores_pending_and_requires_receipt_before_payment()
    {
        var command = new LanCashPaymentCommand(Guid.NewGuid(), "bill", 2, 50_000m);
        var transport = new RecordingBusinessClient();
        transport.Bills.Add(new LanBillSummary("bill", "LAN-1", 2, OpenBillState.PaymentInProgress));
        transport.BillDetails["bill"] = new LanBillDetail(transport.Bills[0], [new LanBillLine("tea", "Trà", 2, 20_000m)]);
        var store = new RecordingCashIntentStore { Pending = command };
        Services.AddSingleton<ILanBusinessClient>(transport);
        Services.AddSingleton<ILanCashPaymentIntentStore>(store);

        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Contains("chưa rõ sau khi khởi động lại", cut.Markup));

        cut.Find("#lan-cash-tendered-bill").Change("60000");
        await ClickAsync(Btn(cut, "Thu tiền mặt"));

        cut.WaitForAssertion(() => Assert.Contains("Còn một thanh toán chưa rõ", cut.Markup));
        Assert.Empty(transport.CashIntents);
        Assert.True(transport.CashReceiptLookups > 0);
        Assert.Equal(command, store.Pending);
    }

    [Fact]
    public async Task Restart_after_lost_committed_response_recovers_from_receipt_and_clears_storage()
    {
        var command = new LanCashPaymentCommand(Guid.NewGuid(), "bill", 2, 50_000m);
        var transport = new RecordingBusinessClient();
        transport.Bills.Add(new LanBillSummary("bill", "LAN-1", 2, OpenBillState.PaymentInProgress));
        transport.BillDetails["bill"] = new LanBillDetail(transport.Bills[0], [new LanBillLine("tea", "Trà", 2, 20_000m)]);
        transport.CommittedCash.Add(command.CommandId.ToString("D"));
        var store = new RecordingCashIntentStore { Pending = command };
        Services.AddSingleton<ILanBusinessClient>(transport);
        Services.AddSingleton<ILanCashPaymentIntentStore>(store);

        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.WaitForAssertion(() => Assert.Contains("chưa rõ sau khi khởi động lại", cut.Markup));
        await ClickAsync(Btn(cut, "Kiểm tra kết quả thanh toán"));

        cut.WaitForAssertion(() => Assert.Contains("Đã thanh toán LAN-1", cut.Markup));
        Assert.Empty(transport.CashIntents);
        Assert.Null(store.Pending);
    }

    [Theory]
    [InlineData(LanCashPaymentIntentLoadStatus.Invalid, "không hợp lệ")]
    [InlineData(LanCashPaymentIntentLoadStatus.Invalid, "không hợp lệ do JSON hỏng")]
    [InlineData(LanCashPaymentIntentLoadStatus.Invalid, "phiên bản/trạng thái thanh toán LAN đã lưu không hợp lệ")]
    [InlineData(LanCashPaymentIntentLoadStatus.ServerMismatch, "máy chủ khác")]
    public async Task Invalid_or_mismatched_storage_blocks_page_actions_without_overwriting_storage(
        LanCashPaymentIntentLoadStatus status, string text)
    {
        var transport = new RecordingBusinessClient();
        Seed(transport);
        transport.Bills.Add(new LanBillSummary("open", "LAN-OPEN", 1, OpenBillState.Open));
        transport.Bills.Add(new LanBillSummary("bill", "LAN-1", 2, OpenBillState.PaymentInProgress));
        transport.BillDetails["bill"] = new LanBillDetail(transport.Bills[1], [new LanBillLine("tea", "Trà", 2, 20_000m)]);
        var store = new RecordingCashIntentStore { ForcedLoad = new(status, null, text) };
        Services.AddSingleton<ILanBusinessClient>(transport);
        Services.AddSingleton<ILanCashPaymentIntentStore>(store);

        var cut = Render<Pos.App.Components.Pages.LanClientSales>();

        cut.WaitForAssertion(() => Assert.Contains(text, cut.Markup));
        Assert.Contains("hỗ trợ", cut.Markup);
        Assert.Contains("Không tạo đơn, khóa đơn, thu tiền", cut.Markup);
        Assert.All(cut.FindAll("button").Where(x => x.TextContent.Contains("Thêm") || x.TextContent.Contains("Gửi đơn") || x.TextContent.Contains("Khóa") || x.TextContent.Contains("Thu tiền mặt")),
            button => Assert.True(button.HasAttribute("disabled"), $"{button.TextContent.Trim()} must be disabled."));

        // Resolve and dispatch each event on the renderer to prevent an async workspace refresh
        // invalidating the captured event-handler id between Find and Click.
        await cut.InvokeAsync(() => ClickAsync(cut.Find("button[aria-label='Thêm Trà']")));
        await cut.InvokeAsync(() => ClickAsync(Btn(cut, "Gửi đơn")));
        await cut.InvokeAsync(() => ClickAsync(Btn(cut, "Khóa")));
        await cut.InvokeAsync(() => cut.Find("#lan-cash-tendered-bill").Change("50000"));
        await cut.InvokeAsync(() => ClickAsync(Btn(cut, "Thu tiền mặt")));

        Assert.Empty(transport.CreateIntents);
        Assert.Empty(transport.LockIntents);
        Assert.Empty(transport.CashIntents);
        Assert.Equal(0, store.SaveCount);
        Assert.Equal(0, store.ClearCount);
        Assert.Null(store.Pending);
    }

    [Fact]
    public async Task Receipt_unavailable_or_unauthorized_preserves_pending_storage()
    {
        var command = new LanCashPaymentCommand(Guid.NewGuid(), "bill", 2, 50_000m);
        var transport = new RecordingBusinessClient();
        transport.Bills.Add(new LanBillSummary("bill", "LAN-1", 2, OpenBillState.PaymentInProgress));
        transport.BillDetails["bill"] = new LanBillDetail(transport.Bills[0], [new LanBillLine("tea", "Trà", 2, 20_000m)]);
        var store = new RecordingCashIntentStore { Pending = command };
        Services.AddSingleton<ILanBusinessClient>(transport);
        Services.AddSingleton<ILanCashPaymentIntentStore>(store);

        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        await ClickAsync(Btn(cut, "Kiểm tra kết quả thanh toán"));

        cut.WaitForAssertion(() => Assert.Contains("Kết quả thanh toán chưa rõ", cut.Markup));
        Assert.Equal(command, store.Pending);
    }

    [Fact]
    public async Task Cancellation_after_pre_send_persistence_preserves_pending_without_local_success()
    {
        var transport = new RecordingBusinessClient { CancelCash = true };
        transport.Bills.Add(new LanBillSummary("bill", "LAN-1", 2, OpenBillState.PaymentInProgress));
        transport.BillDetails["bill"] = new LanBillDetail(transport.Bills[0], [new LanBillLine("tea", "Trà", 2, 20_000m)]);
        var store = new RecordingCashIntentStore();
        Services.AddSingleton<ILanBusinessClient>(transport);
        Services.AddSingleton<ILanCashPaymentIntentStore>(store);

        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        cut.Find("#lan-cash-tendered-bill").Change("50000");
        await ClickAsync(Btn(cut, "Thu tiền mặt"));

        cut.WaitForAssertion(() => Assert.NotNull(store.Pending));
        Assert.DoesNotContain("Đã thanh toán", cut.Markup);
    }

    [Fact]
    public async Task Release_payment_persists_before_send_and_clears_only_after_authoritative_result()
    {
        var transport = new RecordingBusinessClient();
        transport.Bills.Add(new LanBillSummary("bill", "LAN-1", 2, OpenBillState.PaymentInProgress));
        transport.Tables.Add(new LanTableSummary("table", "area", "Bàn 1", DiningTableStatus.AwaitingPayment, 4, "table-rev"));
        transport.BillTables["bill"] = ("table", "Bàn 1");
        transport.BillDetails["bill"] = new LanBillDetail(transport.Bills[0], [new LanBillLine("tea", "Trà", 2, 20_000m)]);
        var store = new RecordingReleaseIntentStore();
        Services.AddSingleton<ILanBusinessClient>(transport);
        Services.AddSingleton<ILanReleasePaymentIntentStore>(store);

        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        await ClickAsync(Btn(cut, "Hủy phiên chưa có giao dịch"));

        cut.WaitForAssertion(() => Assert.Single(transport.ReleaseIntents));
        Assert.Equal(1, store.SaveCount);
        Assert.Equal(1, store.ClearCount);
        Assert.Null(store.Pending);
        Assert.Equal("table", transport.ReleaseIntents[0].ExpectedTableId);
        Assert.Equal("table-rev", transport.ReleaseIntents[0].ExpectedTableRevision);
    }

    [Fact]
    public async Task Lost_release_response_recovers_exact_receipt_without_second_command()
    {
        var transport = new RecordingBusinessClient { LoseReleaseReply = true };
        transport.Bills.Add(new LanBillSummary("bill", "LAN-1", 2, OpenBillState.PaymentInProgress));
        transport.Tables.Add(new LanTableSummary("table", "area", "Bàn 1", DiningTableStatus.AwaitingPayment, 4, "table-rev"));
        transport.BillTables["bill"] = ("table", "Bàn 1");
        transport.BillDetails["bill"] = new LanBillDetail(transport.Bills[0], [new LanBillLine("tea", "Trà", 2, 20_000m)]);
        var store = new RecordingReleaseIntentStore();
        Services.AddSingleton<ILanBusinessClient>(transport);
        Services.AddSingleton<ILanReleasePaymentIntentStore>(store);

        var cut = Render<Pos.App.Components.Pages.LanClientSales>();
        await ClickAsync(Btn(cut, "Hủy phiên chưa có giao dịch"));

        cut.WaitForAssertion(() => Assert.Equal(1, transport.ReleaseReceiptLookups));
        Assert.Single(transport.ReleaseIntents);
        Assert.Equal(transport.ReleaseIntents[0].CommandId, store.LastClearedCommandId);
        Assert.Null(store.Pending);
    }

    private static void Seed(RecordingBusinessClient transport)
    {
        transport.Tables.Add(new LanTableSummary("table", "area", "Bàn 1", DiningTableStatus.Available, 4,
            "2026-09-30T00:00:00.0000000+00:00"));
        transport.Menu.Add(new LanMenuItem("tea", "Trà", 20_000m, "Trà", "cat"));
    }

    private static AngleSharp.Dom.IElement Btn(
        IRenderedComponent<Pos.App.Components.Pages.LanClientSales> cut, string label)
    {
        var buttons = cut.FindAll("button").Where(x => x.TextContent.Contains(label)).ToArray();
        return buttons.FirstOrDefault(x => string.Equals(x.TextContent.Trim(), label, StringComparison.Ordinal))
            ?? buttons.First();
    }

    private static Task ClickAsync(AngleSharp.Dom.IElement element) => element.ClickAsync(new MouseEventArgs());

    private static void AddItemAndTable(IRenderedComponent<Pos.App.Components.Pages.LanClientSales> cut)
    {
        cut.Find("button[aria-label='Thêm Trà']").Click();
        // The real Combobox opens from ui.js; the Blazor selection callback is on the item.
        cut.Find("#lan-client-table-list [data-slot='combobox-item']").Click();
    }

    private sealed class RecordingBusinessClient : ILanBusinessClient
    {
        internal List<LanTableSummary> Tables { get; } = [];
        internal List<LanMenuItem> Menu { get; } = [];
        internal List<MenuOptionGroup> OptionGroups { get; } = [];
        internal List<ProductOptionAssignment> OptionAssignments { get; } = [];
        internal List<LanBillSummary> Bills { get; } = [];
        internal List<LanCreatePlainBillCommand> CreateIntents { get; } = [];
        internal List<LanLockBillCommand> LockIntents { get; } = [];
        internal List<LanChangeBillQuantityCommand> EditIntents { get; } = [];
        internal List<LanChangeBillLineNoteCommand> NoteIntents { get; } = [];
        internal List<LanCashPaymentCommand> CashIntents { get; } = [];
        internal List<LanReleasePaymentCommand> ReleaseIntents { get; } = [];
        internal Dictionary<Guid, string> Reservations { get; } = [];
        internal Dictionary<string, LanBillDetail> BillDetails { get; } = new(StringComparer.Ordinal);
        internal Dictionary<string, (string? TableId, string? Revision)> BillTables { get; } = new(StringComparer.Ordinal);
        internal List<string> CommittedBills { get; } = [];
        internal List<string> CommittedLocks { get; } = [];
        internal List<string> CommittedCash { get; } = [];
        internal List<string> CommittedReleases { get; } = [];
        internal Dictionary<Guid, int> CommittedNotes { get; } = [];
        internal bool LoseReserveReply { get; init; }
        internal bool LoseCreateReply { get; init; }
        internal bool LoseLockReply { get; init; }
        internal bool LoseEditReply { get; init; }
        internal bool LoseNoteReply { get; init; }
        internal bool CommitNoteBeforeLostReply { get; init; }
        internal bool LoseCashReply { get; init; }
        internal bool LoseReleaseReply { get; init; }
        internal bool CancelCash { get; init; }
        internal bool CashReceiptCommitsAfterLookup { get; init; }
        internal int CreateReceiptLookups { get; private set; }
        internal int LockReceiptLookups { get; private set; }
        internal int CashReceiptLookups { get; private set; }
        internal int NoteReceiptLookups { get; private set; }
        internal int ReleaseReceiptLookups { get; private set; }
        internal LanCreateBillOutcome CreateOutcome { get; set; } = LanCreateBillOutcome.Applied;

        public Task<LanWorkspaceSnapshot?> WorkspaceSnapshotAsync(CancellationToken cancellationToken = default)
        {
            var details = Bills.Select(bill =>
            {
                var detail = BillDetails.TryGetValue(bill.Id, out var existing)
                    ? existing
                    : new LanBillDetail(bill, []);
                var total = detail.Lines.Sum(line => line.DisplayUnitPrice * line.Quantity);
                var table = BillTables.TryGetValue(bill.Id, out var assigned) ? assigned : (null, null);
                return new LanWorkspaceBillDetail(new LanWorkspaceBillSummary(bill.Id, bill.OrderCode, bill.Revision,
                    bill.State, table.TableId, table.Revision), detail.Lines, total, 0m, total);
            }).ToArray();
            return Task.FromResult<LanWorkspaceSnapshot?>(new LanWorkspaceSnapshot(LanProtocol.Version, 1, null, 0,
                DateTimeOffset.UtcNow, new LanWorkspaceCapabilities([], [], [], 64, 8, true, [], true, true, true),
                new LanMenuSnapshot(Menu.ToArray(), OptionGroups: OptionGroups.ToArray(), OptionAssignments: OptionAssignments.ToArray()), new LanTablesSnapshot([], Tables.ToArray()), details, []));
        }

        public Task<LanWorkspaceEventPage?> WorkspaceEventsAsync(string? epoch, long afterSequence, int limit = 64,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<LanWorkspaceEventPage?>(new LanWorkspaceEventPage(epoch, afterSequence, false, []));

        public Task<LanTablesSnapshot?> TablesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<LanTablesSnapshot?>(new LanTablesSnapshot([], Tables.ToArray()));

        public Task<LanMenuSnapshot?> MenuAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<LanMenuSnapshot?>(new LanMenuSnapshot(Menu.ToArray()));

        public Task<LanActiveBillsSnapshot?> ActiveBillsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<LanActiveBillsSnapshot?>(new LanActiveBillsSnapshot(Bills.ToArray()));

        public Task<LanActiveBillCursorSnapshot?> ActiveBillCursorAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<LanActiveBillCursorSnapshot?>(new LanActiveBillCursorSnapshot(null, 0, Bills.ToArray()));

        public Task<LanBillEventPage?> BillEventsAsync(string? epoch, long afterSequence,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<LanBillEventPage?>(new LanBillEventPage(epoch, afterSequence, false, []));

        public Task<LanBillDetail?> BillDetailAsync(string id, CancellationToken cancellationToken = default) =>
            Task.FromResult(BillDetails.TryGetValue(id, out var detail) ? detail : null);

        public Task<LanTableReservationResult?> ReserveTableAsync(LanReserveTableCommand command,
            CancellationToken cancellationToken = default)
        {
            var index = Tables.FindIndex(table => table.Id == command.TableId && table.Revision == command.ExpectedTableRevision &&
                table.Status == DiningTableStatus.Available);
            if (index < 0) return Task.FromResult<LanTableReservationResult?>(new(LanTableReservationOutcome.Conflict));
            var revision = command.ExpectedTableRevision + ":reserved";
            Tables[index] = Tables[index] with { Status = DiningTableStatus.Occupied, Revision = revision };
            Reservations[command.ReservationId] = command.TableId;
            if (LoseReserveReply) return Task.FromResult<LanTableReservationResult?>(null);
            return Task.FromResult<LanTableReservationResult?>(new(LanTableReservationOutcome.Applied, command.TableId,
                revision, DiningTableStatus.Occupied));
        }

        public Task<LanTableReservationResult?> MoveTableReservationAsync(LanMoveTableReservationCommand command,
            CancellationToken cancellationToken = default) => Task.FromResult<LanTableReservationResult?>(null);

        public Task<LanTableReservationResult?> ReleaseTableReservationAsync(LanReleaseTableReservationCommand command,
            CancellationToken cancellationToken = default)
        {
            Reservations.Remove(command.ReservationId);
            return Task.FromResult<LanTableReservationResult?>(new(LanTableReservationOutcome.Applied, command.TableId,
                command.ExpectedTableRevision + ":released", DiningTableStatus.Available));
        }

        public Task<LanTableReservationResult?> FindTableReservationAsync(Guid reservationId,
            CancellationToken cancellationToken = default)
        {
            if (!Reservations.TryGetValue(reservationId, out var tableId))
                return Task.FromResult<LanTableReservationResult?>(null);
            var table = Tables.Single(item => item.Id == tableId);
            return Task.FromResult<LanTableReservationResult?>(new(LanTableReservationOutcome.Replayed, table.Id,
                table.Revision, table.Status));
        }

        public Task<LanCreateBillResult?> CreatePlainBillAsync(LanCreatePlainBillCommand command,
            CancellationToken cancellationToken = default)
        {
            CreateIntents.Add(command);
            if (LoseCreateReply && CreateIntents.Count == 1) return Task.FromResult<LanCreateBillResult?>(null);
            if (CreateOutcome == LanCreateBillOutcome.Applied)
            {
                CommittedBills.Add(command.CommandId.ToString("D"));
                Bills.Add(new LanBillSummary("bill-" + CommittedBills.Count, "LAN-" + CommittedBills.Count, 1,
                    OpenBillState.Open));
            }
            return Task.FromResult<LanCreateBillResult?>(new LanCreateBillResult(CreateOutcome,
                CreateOutcome == LanCreateBillOutcome.Applied ? "bill" : null,
                CreateOutcome == LanCreateBillOutcome.Applied ? "LAN-1" : null,
                CreateOutcome == LanCreateBillOutcome.Applied ? 1 : null));
        }

        public Task<LanCreateBillResult?> FindCommittedPlainBillAsync(LanCreatePlainBillCommand intent,
            CancellationToken cancellationToken = default)
        {
            CreateReceiptLookups++;
            // The server only confirms an intent it actually committed; a lost reply on an
            // uncommitted intent must stay unknown rather than be reported as success.
            var committed = CommittedBills.Contains(intent.CommandId.ToString("D"));
            return Task.FromResult(committed
                ? new LanCreateBillResult(LanCreateBillOutcome.Replayed, "bill", "LAN-1", 1)
                : (LanCreateBillResult?)null);
        }

        public Task<LanBillEditResult?> ChangeBillQuantityAsync(LanChangeBillQuantityCommand command,
            CancellationToken cancellationToken = default)
        {
            EditIntents.Add(command);
            if (LoseEditReply && EditIntents.Count == 1) return Task.FromResult<LanBillEditResult?>(null);
            var billIndex = Bills.FindIndex(item => item.Id == command.BillId && item.Revision == command.ExpectedRevision);
            if (billIndex < 0) return Task.FromResult<LanBillEditResult?>(new(LanBillEditOutcome.Conflict,
                Bills.FirstOrDefault(item => item.Id == command.BillId)?.Revision));
            var detail = BillDetails[command.BillId];
            var lines = detail.Lines.Select(line => line.ProductId == command.ProductId
                ? line with { Quantity = line.Quantity + command.Delta } : line).ToArray();
            var updated = Bills[billIndex] with { Revision = Bills[billIndex].Revision + 1 };
            Bills[billIndex] = updated;
            BillDetails[command.BillId] = new(updated, lines);
            return Task.FromResult<LanBillEditResult?>(new(LanBillEditOutcome.Applied, updated.Revision));
        }

        public Task<LanBillEditResult?> FindCommittedBillQuantityAsync(LanChangeBillQuantityCommand intent,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<LanBillEditResult?>(null);

        internal List<LanSplitBillCommand> SplitPosts { get; } = [];
        internal List<LanSplitBillCommand> SplitReceipts { get; } = [];
        internal Action<LanSplitBillCommand>? BeforeSplitPost { get; set; }
        internal bool SplitReceiptAvailable { get; set; } = true;
        public Task<LanSplitBillResult?> SplitBillAsync(LanSplitBillCommand command, CancellationToken cancellationToken = default)
        {
            BeforeSplitPost?.Invoke(command); SplitPosts.Add(command);
            return Task.FromResult<LanSplitBillResult?>(null);
        }
        public Task<LanSplitBillResult?> FindCommittedBillSplitAsync(LanSplitBillCommand command, CancellationToken cancellationToken = default)
        {
            SplitReceipts.Add(command);
            return Task.FromResult<LanSplitBillResult?>(SplitReceiptAvailable ? new(LanBillEditOutcome.Replayed, command.ExpectedSourceRevision + 1) : null);
        }
        internal List<LanMergeBillCommand> MergePosts { get; } = [];
        internal List<LanMergeBillCommand> MergeReceipts { get; } = [];
        internal Action<LanMergeBillCommand>? BeforeMergePost { get; set; }
        internal bool MergeReceiptAvailable { get; set; } = true;
        public Task<LanMergeBillResult?> MergeBillAsync(LanMergeBillCommand command, CancellationToken cancellationToken = default)
        {
            BeforeMergePost?.Invoke(command); MergePosts.Add(command);
            return Task.FromResult<LanMergeBillResult?>(null);
        }
        public Task<LanMergeBillResult?> FindCommittedBillMergeAsync(LanMergeBillCommand command, CancellationToken cancellationToken = default)
        {
            MergeReceipts.Add(command);
            return Task.FromResult<LanMergeBillResult?>(MergeReceiptAvailable ? new(LanBillEditOutcome.Applied, command.ExpectedTargetRevision + 1) : null);
        }
        internal List<LanTransferBillCommand> TransferPosts { get; } = [];
        internal List<LanTransferBillCommand> TransferReceipts { get; } = [];
        internal Action<LanTransferBillCommand>? BeforeTransferPost { get; set; }
        internal bool TransferReceiptAvailable { get; set; } = true;
        internal LanTransferBillResult? TransferResponse { get; set; }
        public Task<LanTransferBillResult?> TransferBillAsync(LanTransferBillCommand command, CancellationToken cancellationToken = default)
        {
            BeforeTransferPost?.Invoke(command);
            TransferPosts.Add(command);
            return Task.FromResult(TransferResponse);
        }
        public Task<LanTransferBillResult?> FindCommittedBillTransferAsync(LanTransferBillCommand command, CancellationToken cancellationToken = default)
        {
            TransferReceipts.Add(command);
            if (!TransferReceiptAvailable) return Task.FromResult<LanTransferBillResult?>(null);
            var billIndex = Bills.FindIndex(x => x.Id == command.BillId);
            if (billIndex >= 0)
            {
                Bills[billIndex] = Bills[billIndex] with { Revision = command.ExpectedRevision + 1 };
                BillTables[command.BillId] = (command.TargetTableId, "transferred-target");
            }
            return Task.FromResult<LanTransferBillResult?>(new(LanBillEditOutcome.Applied, command.ExpectedRevision + 1));
        }
        internal List<LanVoidFinalLineCommand> VoidPosts { get; } = [];
        internal List<LanVoidFinalLineCommand> VoidReceipts { get; } = [];
        internal Action<LanVoidFinalLineCommand>? BeforeVoidPost { get; set; }
        internal bool VoidReceiptAvailable { get; set; } = true;
        public Task<LanVoidFinalLineResult?> VoidFinalLineAsync(LanVoidFinalLineCommand command, CancellationToken cancellationToken = default)
        {
            BeforeVoidPost?.Invoke(command);
            VoidPosts.Add(command);
            return Task.FromResult<LanVoidFinalLineResult?>(null);
        }
        public Task<LanVoidFinalLineResult?> FindCommittedFinalLineVoidAsync(LanVoidFinalLineCommand command, CancellationToken cancellationToken = default)
        {
            VoidReceipts.Add(command);
            if (!VoidReceiptAvailable) return Task.FromResult<LanVoidFinalLineResult?>(null);
            Bills.RemoveAll(x => x.Id == command.BillId);
            var index = Tables.FindIndex(x => x.Id == command.TableId);
            if (index >= 0) Tables[index] = Tables[index] with { Status = DiningTableStatus.Available, Revision = "released" };
            return Task.FromResult<LanVoidFinalLineResult?>(new(LanBillEditOutcome.Applied, command.ExpectedRevision + 1));
        }
        internal List<LanAddBillLineCommand> AdditionPosts { get; } = [];
        internal List<LanAddBillLineCommand> AdditionReceipts { get; } = [];
        internal Action<LanAddBillLineCommand>? BeforeAdditionPost { get; set; }
        internal bool AdditionReceiptAvailable { get; set; } = true;
        public Task<LanBillEditResult?> AddBillLineAsync(LanAddBillLineCommand command, CancellationToken cancellationToken = default)
        {
            BeforeAdditionPost?.Invoke(command);
            AdditionPosts.Add(command);
            return Task.FromResult<LanBillEditResult?>(null);
        }
        public Task<LanBillEditResult?> FindCommittedBillLineAdditionAsync(LanAddBillLineCommand command, CancellationToken cancellationToken = default)
        {
            AdditionReceipts.Add(command);
            return Task.FromResult<LanBillEditResult?>(AdditionReceiptAvailable
                ? new(LanBillEditOutcome.Applied, command.ExpectedRevision + 1) : null);
        }
        internal List<LanRemoveBillLineCommand> RemovalPosts { get; } = [];
        internal List<LanRemoveBillLineCommand> RemovalReceipts { get; } = [];
        internal Action<LanRemoveBillLineCommand>? BeforeRemovalPost { get; set; }
        public Task<LanBillEditResult?> RemoveBillLineAsync(LanRemoveBillLineCommand command, CancellationToken cancellationToken = default)
        {
            BeforeRemovalPost?.Invoke(command);
            RemovalPosts.Add(command);
            return Task.FromResult<LanBillEditResult?>(null);
        }
        public Task<LanBillEditResult?> FindCommittedBillLineRemovalAsync(LanRemoveBillLineCommand command, CancellationToken cancellationToken = default)
        {
            RemovalReceipts.Add(command);
            return Task.FromResult<LanBillEditResult?>(new(LanBillEditOutcome.Replayed, command.ExpectedRevision + 1));
        }

        internal List<LanChangeBillLineOptionsCommand> OptionReceiptIntents { get; } = [];
        internal List<LanChangeBillLineOptionsCommand> OptionPostIntents { get; } = [];
        internal bool OptionsReceiptAvailable { get; set; } = true;
        internal Action<LanChangeBillLineOptionsCommand>? BeforeOptionsPost { get; set; }

        public Task<LanBillEditResult?> ChangeBillLineOptionsAsync(LanChangeBillLineOptionsCommand command,
            CancellationToken cancellationToken = default)
        {
            BeforeOptionsPost?.Invoke(command);
            OptionPostIntents.Add(command);
            return Task.FromResult<LanBillEditResult?>(null);
        }

        public Task<LanBillEditResult?> FindCommittedBillLineOptionsAsync(LanChangeBillLineOptionsCommand intent,
            CancellationToken cancellationToken = default)
        {
            OptionReceiptIntents.Add(intent);
            return Task.FromResult<LanBillEditResult?>(OptionsReceiptAvailable
                ? new(LanBillEditOutcome.Replayed, intent.ExpectedRevision + 1) : null);
        }

        public Task<LanBillEditResult?> ChangeBillLineNoteAsync(LanChangeBillLineNoteCommand command,
            CancellationToken cancellationToken = default)
        {
            NoteIntents.Add(command);
            if (LoseNoteReply && NoteIntents.Count == 1)
            {
                if (CommitNoteBeforeLostReply) ApplyLineNote(command);
                return Task.FromResult<LanBillEditResult?>(null);
            }
            return Task.FromResult<LanBillEditResult?>(ApplyLineNote(command));
        }

        public Task<LanBillEditResult?> FindCommittedBillLineNoteAsync(LanChangeBillLineNoteCommand intent,
            CancellationToken cancellationToken = default)
        {
            NoteReceiptLookups++;
            return Task.FromResult(CommittedNotes.TryGetValue(intent.CommandId, out var revision)
                ? new LanBillEditResult(LanBillEditOutcome.Replayed, revision)
                : null);
        }

        private LanBillEditResult ApplyLineNote(LanChangeBillLineNoteCommand command)
        {
            if (CommittedNotes.TryGetValue(command.CommandId, out var replayRevision))
                return new(LanBillEditOutcome.Replayed, replayRevision);
            var billIndex = Bills.FindIndex(item => item.Id == command.BillId && item.Revision == command.ExpectedRevision);
            if (billIndex < 0 || !BillDetails.TryGetValue(command.BillId, out var detail) ||
                command.LineIndex < 0 || command.LineIndex >= detail.Lines.Count ||
                !string.Equals(detail.Lines[command.LineIndex].LineFingerprint, command.ExpectedLineFingerprint, StringComparison.Ordinal))
                return new(LanBillEditOutcome.Conflict, Bills.FirstOrDefault(item => item.Id == command.BillId)?.Revision);
            var lines = detail.Lines.ToArray();
            lines[command.LineIndex] = lines[command.LineIndex] with { Note = command.Note };
            var updated = Bills[billIndex] with { Revision = Bills[billIndex].Revision + 1 };
            Bills[billIndex] = updated;
            BillDetails[command.BillId] = new(updated, lines);
            CommittedNotes[command.CommandId] = updated.Revision;
            return new(LanBillEditOutcome.Applied, updated.Revision);
        }

        public Task<LanLockBillResult?> LockBillAsync(LanLockBillCommand command,
            CancellationToken cancellationToken = default)
        {
            LockIntents.Add(command);
            if (LoseLockReply && LockIntents.Count == 1) return Task.FromResult<LanLockBillResult?>(null);
            CommittedLocks.Add(command.CommandId.ToString("D"));
            return Task.FromResult<LanLockBillResult?>(new LanLockBillResult(LanBillLockOutcome.Applied, 2));
        }

        public Task<LanLockBillResult?> FindCommittedBillLockAsync(LanLockBillCommand intent,
            CancellationToken cancellationToken = default)
        {
            LockReceiptLookups++;
            var committed = CommittedLocks.Contains(intent.CommandId.ToString("D"));
            return Task.FromResult(committed
                ? new LanLockBillResult(LanBillLockOutcome.Replayed, 2)
                : (LanLockBillResult?)null);
        }

        public List<LanCheckoutPaymentCommand> CheckoutPosts { get; } = [];
        public LanCashPaymentResult? CheckoutPostResult { get; set; }
        public Action<LanCheckoutPaymentCommand>? BeforeCheckoutPost { get; set; }
        public Task<LanCashPaymentResult?> PayCheckoutAsync(LanCheckoutPaymentCommand command, CancellationToken cancellationToken = default)
        {
            BeforeCheckoutPost?.Invoke(command); CheckoutPosts.Add(command);
            return Task.FromResult(CheckoutPostResult);
        }
        public LanCashPaymentResult? CheckoutReceipt { get; set; }
        public bool CheckoutLookupThrows { get; set; }
        public List<LanCheckoutPaymentCommand> CheckoutLookups { get; } = [];
        public Task<LanCashPaymentResult?> FindCommittedCheckoutPaymentAsync(LanCheckoutPaymentCommand intent, CancellationToken cancellationToken = default)
        {
            CheckoutLookups.Add(intent);
            if (CheckoutLookupThrows) throw new HttpRequestException("offline");
            return Task.FromResult(CheckoutReceipt);
        }

        public Task<LanCashPaymentResult?> PayCashAsync(LanCashPaymentCommand command,
            CancellationToken cancellationToken = default)
        {
            CashIntents.Add(command);
            if (CancelCash) throw new OperationCanceledException();
            if (LoseCashReply && CashIntents.Count == 1) return Task.FromResult<LanCashPaymentResult?>(null);
            CommittedCash.Add(command.CommandId.ToString("D"));
            return Task.FromResult<LanCashPaymentResult?>(CashResult(command, LanCashPaymentOutcome.Applied));
        }

        public Task<LanCashPaymentResult?> FindCommittedCashPaymentAsync(LanCashPaymentCommand intent,
            CancellationToken cancellationToken = default)
        {
            CashReceiptLookups++;
            if (CashReceiptCommitsAfterLookup && CashReceiptLookups == 2)
                CommittedCash.Add(intent.CommandId.ToString("D"));
            var committed = CommittedCash.Contains(intent.CommandId.ToString("D"));
            return Task.FromResult(committed ? CashResult(intent, LanCashPaymentOutcome.Replayed) : null);
        }

        public Task<LanReleasePaymentResult?> ReleasePaymentAsync(LanReleasePaymentCommand command,
            CancellationToken cancellationToken = default)
        {
            ReleaseIntents.Add(command);
            CommittedReleases.Add(command.CommandId.ToString("D"));
            var index = Bills.FindIndex(item => item.Id == command.BillId);
            if (index >= 0) Bills[index] = Bills[index] with
            {
                Revision = command.ExpectedBillRevision + 1,
                State = OpenBillState.Open
            };
            if (LoseReleaseReply) return Task.FromResult<LanReleasePaymentResult?>(null);
            return Task.FromResult<LanReleasePaymentResult?>(ReleaseResult(command, LanReleasePaymentOutcome.Applied));
        }

        public Task<LanReleasePaymentResult?> FindCommittedReleasePaymentAsync(LanReleasePaymentCommand intent,
            CancellationToken cancellationToken = default)
        {
            ReleaseReceiptLookups++;
            return Task.FromResult(CommittedReleases.Contains(intent.CommandId.ToString("D"))
                ? ReleaseResult(intent, LanReleasePaymentOutcome.Replayed)
                : null);
        }

        private static LanReleasePaymentResult ReleaseResult(LanReleasePaymentCommand command,
            LanReleasePaymentOutcome outcome) => new(outcome, command.BillId, command.ExpectedBillRevision + 1,
                OpenBillState.Open, command.ExpectedTableId, command.ExpectedTableRevision,
                command.ExpectedTableId is null ? null : DiningTableStatus.Occupied);

        private static LanCashPaymentResult CashResult(LanCashPaymentCommand command, LanCashPaymentOutcome outcome) =>
            new(outcome, "LAN-1", "session", command.BillId, command.ExpectedBillRevision + 1, "table", "table-rev",
                40_000m, command.Tendered, command.Tendered - 40_000m, DateTimeOffset.UtcNow);

        public Task<LanCleanTableResult?> MarkCleanAsync(LanCleanTableCommand command,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<LanCleanTableResult?>(new LanCleanTableResult(LanCommandOutcome.Applied, "r"));

        public Task<LanCleanTableResult?> FindCommittedCleanAsync(LanCleanTableCommand intent,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<LanCleanTableResult?>(null);
    }

    private sealed class RecordingBillEditIntentStore : ILanBillEditIntentStore
    {
        public LanBillEditIntent? Pending { get; set; }
        public Guid? ClearedId { get; private set; }
        public List<LanBillEditIntentKind> SavedKinds { get; } = [];
        public bool FailSave { get; set; }
        public Task SavePendingBillEditAsync(LanBillEditIntent intent, CancellationToken cancellationToken = default)
        {
            if (FailSave) throw new InvalidOperationException("Storage unavailable");
            if (Pending is not null && Pending != intent) throw new InvalidOperationException("Changed intent");
            SavedKinds.Add(intent.Kind);
            Pending = intent;
            return Task.CompletedTask;
        }
        public Task<LanBillEditIntentLoadResult> LoadPendingBillEditAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Pending is { } intent
                ? new LanBillEditIntentLoadResult(LanBillEditIntentLoadStatus.Restored, intent)
                : new LanBillEditIntentLoadResult(LanBillEditIntentLoadStatus.None));
        public Task ClearPendingBillEditAsync(Guid commandId, CancellationToken cancellationToken = default)
        {
            if (Pending?.CommandId == commandId) { Pending = null; ClearedId = commandId; }
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingReleaseIntentStore : ILanReleasePaymentIntentStore
    {
        public LanReleasePaymentCommand? Pending { get; private set; }
        public int SaveCount { get; private set; }
        public int ClearCount { get; private set; }
        public Guid? LastClearedCommandId { get; private set; }

        public Task SavePendingReleasePaymentIntentAsync(LanReleasePaymentCommand command,
            CancellationToken cancellationToken = default)
        {
            SaveCount++;
            Pending = command;
            return Task.CompletedTask;
        }

        public Task<LanReleasePaymentIntentLoadResult> LoadPendingReleasePaymentIntentAsync(
            CancellationToken cancellationToken = default) => Task.FromResult(Pending is null
                ? LanReleasePaymentIntentLoadResult.None()
                : LanReleasePaymentIntentLoadResult.Restored(Pending));

        public Task ClearPendingReleasePaymentIntentAsync(Guid commandId,
            CancellationToken cancellationToken = default)
        {
            ClearCount++;
            LastClearedCommandId = commandId;
            if (Pending?.CommandId == commandId) Pending = null;
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingCheckoutIntentStore : ILanCheckoutPaymentIntentStore
    {
        public LanCheckoutPaymentCommand? Pending { get; set; }
        public LanCheckoutPaymentIntentLoadStatus? Status { get; set; }
        public Guid? ClearedId { get; private set; }
        public bool FailClear { get; set; }
        public bool FailSave { get; set; }
        public Task SavePendingCheckoutIntentAsync(LanCheckoutPaymentCommand command, CancellationToken cancellationToken = default)
        { if (FailSave) throw new IOException("storage failed"); Pending = command; return Task.CompletedTask; }
        public Task<LanCheckoutPaymentIntentLoadResult> LoadPendingCheckoutIntentAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Status is { } status ? new LanCheckoutPaymentIntentLoadResult(status) :
                Pending is { } command ? LanCheckoutPaymentIntentLoadResult.Restored(command) : LanCheckoutPaymentIntentLoadResult.None());
        public Task ClearPendingCheckoutIntentAsync(Guid commandId, CancellationToken cancellationToken = default)
        {
            if (!FailClear && Pending?.CommandId == commandId) { Pending = null; ClearedId = commandId; }
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingCashIntentStore : ILanCashPaymentIntentStore
    {
        public LanCashPaymentCommand? Pending { get; set; }
        public LanCashPaymentIntentLoadResult? ForcedLoad { get; init; }
        public int SaveCount { get; private set; }
        public int ClearCount { get; private set; }

        public Task SavePendingCashIntentAsync(LanCashPaymentCommand command, CancellationToken cancellationToken = default)
        {
            SaveCount++;
            Pending = command;
            return Task.CompletedTask;
        }

        public Task<LanCashPaymentIntentLoadResult> LoadPendingCashIntentAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ForcedLoad ?? (Pending is null
                ? LanCashPaymentIntentLoadResult.None()
                : LanCashPaymentIntentLoadResult.Restored(Pending)));

        public Task ClearPendingCashIntentAsync(Guid commandId, CancellationToken cancellationToken = default)
        {
            ClearCount++;
            if (Pending?.CommandId == commandId) Pending = null;
            return Task.CompletedTask;
        }
    }
}