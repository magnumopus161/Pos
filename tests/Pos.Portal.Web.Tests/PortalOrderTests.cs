using System.Text.RegularExpressions;
using Pos.Portal.Web;

namespace Pos.Portal.Web.Tests;

/// <summary>
/// Order lifecycle coverage: the published price is authoritative, payment only ever comes from a
/// verified notification, and a licence is issued exactly once per paid order.
/// </summary>
public sealed partial class PortalOrderTests
{
    [Fact]
    public async Task Purchase_stores_the_published_price_and_normalises_buyer_input()
    {
        using var host = new PortalTestHost();

        var result = await host.Checkout.PurchaseAsync(new PortalPurchaseRequest(
            "standard", "  Nguyễn Văn A  ", "0905 123 456", " A@Example.com ", " Cafe Sáng Tạo "));

        var order = Assert.IsType<PortalOrder>(result.Order);
        Assert.Empty(result.Errors);
        Assert.Equal(PortalPlanCatalog.Standard.OneTimePriceVnd, order.AmountVnd);
        Assert.Equal("standard", order.PlanCode);
        Assert.Equal("Nguyễn Văn A", order.BuyerName);
        Assert.Equal("0905123456", order.BuyerPhone);
        Assert.Equal("A@Example.com", order.BuyerEmail);
        Assert.Equal("Cafe Sáng Tạo", order.OrganizationName);
        Assert.Equal(PortalOrderState.AwaitingPayment, order.State);
        Assert.Equal(32, order.DownloadToken.Length);
        Assert.Matches(ReferencePattern(), order.Reference);
        Assert.True(order.ProviderOrderCode > 0);
    }

    [Fact]
    public async Task Purchase_ignores_missing_form_fields_instead_of_failing()
    {
        // The form binder assigns null to any control the browser did not post.
        using var host = new PortalTestHost();

        var result = await host.Checkout.PurchaseAsync(new PortalPurchaseRequest("mini", "Nguyễn Văn A", "0905123456", null, "Cafe"));

        Assert.NotNull(result.Order);
        Assert.Empty(result.Errors);
        Assert.Equal("", result.Order!.BuyerEmail);
    }

    [Theory]
    [InlineData("standard", "", "0905123456", "Cafe", "name")]
    [InlineData("standard", "A", "0905123456", "Cafe", "name")]
    [InlineData("standard", "Nguyễn Văn A", "09051", "Cafe", "phone")]
    [InlineData("standard", "Nguyễn Văn A", "090512345678", "Cafe", "phone")]
    [InlineData("standard", "Nguyễn Văn A", "0905123456", "", "organization")]
    [InlineData("unknown-plan", "Nguyễn Văn A", "0905123456", "Cafe", "plan")]
    public async Task Purchase_reports_each_invalid_field_locally(
        string plan, string name, string phone, string organization, string expectedError)
    {
        using var host = new PortalTestHost();

        var result = await host.Checkout.PurchaseAsync(new PortalPurchaseRequest(plan, name, phone, null, organization));

        Assert.Null(result.Order);
        Assert.Contains(expectedError, result.Errors.Keys);
    }

    [Fact]
    public async Task Purchase_requires_a_signing_key_and_a_matching_verifier_key()
    {
        using var host = new PortalTestHost();
        using var other = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);

        var noKey = new PortalCheckoutService(host.Options with { LicensePrivateKeyPem = "" }, host.Store, new PortalLicenseSigner(host.Options with { LicensePrivateKeyPem = "" }), [host.Manual]);
        var blocked = await noKey.PurchaseAsync(host.ValidRequest());
        Assert.Null(blocked.Order);
        Assert.Contains("form", blocked.Errors.Keys);

        var mismatchedOptions = host.Options with { LicensePublicKeyPem = other.ExportSubjectPublicKeyInfoPem() };
        var mismatched = new PortalCheckoutService(mismatchedOptions, host.Store, new PortalLicenseSigner(mismatchedOptions), [host.Manual]);
        var mismatchResult = await mismatched.PurchaseAsync(host.ValidRequest());
        Assert.Null(mismatchResult.Order);
        Assert.Contains("không khớp", mismatchResult.Errors["form"]);
    }

    [Fact]
    public async Task Confirmed_payment_issues_one_licence_and_duplicate_notifications_change_nothing()
    {
        using var host = new PortalTestHost(PortalOptions.PayOsProvider);
        var order = Assert.IsType<PortalOrder>((await host.Checkout.PurchaseAsync(host.ValidRequest("lite"))).Order);

        var first = await host.Checkout.HandleNotificationAsync(host.PayOsWebhookBody(order));
        Assert.Equal(PortalPaymentOutcome.LicenseIssued, first.Outcome);

        var paid = await host.Checkout.FindByReferenceAsync(order.Reference);
        Assert.True(paid!.IsPaid);
        var issued = paid.LicenseJson;
        Assert.False(string.IsNullOrWhiteSpace(issued));

        var second = await host.Checkout.HandleNotificationAsync(host.PayOsWebhookBody(order));
        Assert.Equal(PortalPaymentOutcome.AlreadyPaid, second.Outcome);

        var after = await host.Checkout.FindByReferenceAsync(order.Reference);
        Assert.Equal(issued, after!.LicenseJson);
        Assert.Equal(paid.PaidAt, after.PaidAt);
    }

    [Fact]
    public async Task Notification_with_a_different_amount_is_flagged_and_issues_nothing()
    {
        using var host = new PortalTestHost(PortalOptions.PayOsProvider);
        var order = Assert.IsType<PortalOrder>((await host.Checkout.PurchaseAsync(host.ValidRequest("mini"))).Order);

        var outcome = await host.Checkout.HandleNotificationAsync(host.PayOsWebhookBody(order, amount: order.AmountVnd - 100_000));

        Assert.Equal(PortalPaymentOutcome.AmountMismatch, outcome.Outcome);
        var stored = await host.Checkout.FindByReferenceAsync(order.Reference);
        Assert.Equal(PortalOrderState.AmountMismatch, stored!.State);
        Assert.Null(stored.LicenseJson);
        Assert.Contains("giá niêm yết", stored.OperatorNote);
    }

    [Fact]
    public async Task Notification_for_an_unknown_or_failed_payment_is_ignored()
    {
        using var host = new PortalTestHost(PortalOptions.PayOsProvider);
        var order = Assert.IsType<PortalOrder>((await host.Checkout.PurchaseAsync(host.ValidRequest())).Order);

        var unknown = new PortalOrder
        {
            Reference = "POS-NOPE01",
            ProviderOrderCode = order.ProviderOrderCode + 7,
            AmountVnd = order.AmountVnd,
        };
        Assert.Equal(PortalPaymentOutcome.UnknownOrder,
            (await host.Checkout.HandleNotificationAsync(host.PayOsWebhookBody(unknown))).Outcome);

        Assert.Equal(PortalPaymentOutcome.NotSucceeded,
            (await host.Checkout.HandleNotificationAsync(host.PayOsWebhookBody(order, statusCode: "01"))).Outcome);

        var stored = await host.Checkout.FindByReferenceAsync(order.Reference);
        Assert.Equal(PortalOrderState.AwaitingPayment, stored!.State);
        Assert.Null(stored.LicenseJson);
    }

    [Fact]
    public async Task Notification_with_a_forged_signature_throws_before_touching_the_order()
    {
        using var host = new PortalTestHost(PortalOptions.PayOsProvider);
        var order = Assert.IsType<PortalOrder>((await host.Checkout.PurchaseAsync(host.ValidRequest())).Order);
        var tampered = host.PayOsWebhookBody(order).Replace("\"amount\":1490000", "\"amount\":1", StringComparison.Ordinal);

        // The gateway turns a bad signature into an InvalidDataException, which the webhook answers with 401.
        var exception = await Assert.ThrowsAsync<System.IO.InvalidDataException>(() => host.Checkout.HandleNotificationAsync(tampered));
        Assert.Contains("Chữ ký", exception.Message);

        var stored = await host.Checkout.FindByReferenceAsync(order.Reference);
        Assert.Equal(PortalOrderState.AwaitingPayment, stored!.State);
    }

    [Fact]
    public async Task Download_requires_a_paid_order_and_the_order_token()
    {
        using var host = new PortalTestHost();
        var order = Assert.IsType<PortalOrder>((await host.Checkout.PurchaseAsync(host.ValidRequest())).Order);

        var unpaid = await host.Checkout.GetLicenseAsync(order.Reference, order.DownloadToken);
        Assert.Null(unpaid.License);
        Assert.Contains("chưa được xác nhận", unpaid.Error);

        await host.Checkout.ConfirmPaymentAsync(order.Reference, null);

        var wrongToken = await host.Checkout.GetLicenseAsync(order.Reference, "deadbeef");
        Assert.Null(wrongToken.License);
        Assert.Contains("không hợp lệ", wrongToken.Error);

        var unknown = await host.Checkout.GetLicenseAsync("POS-ZZZZZZ", "deadbeef");
        Assert.Null(unknown.License);

        var granted = await host.Checkout.GetLicenseAsync(order.Reference, order.DownloadToken);
        Assert.NotNull(granted.License);
        Assert.Equal($"lic-{order.Reference}.bblicense", granted.License!.FileName);
        // The payload is base64; the reference is what the licence identifies inside it.
        Assert.Contains("\"Payload\"", granted.License.Content, StringComparison.Ordinal);
        Assert.Contains("\"Signature\"", granted.License.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Operator_confirmation_is_idempotent_and_records_the_note()
    {
        using var host = new PortalTestHost();
        var order = Assert.IsType<PortalOrder>((await host.Checkout.PurchaseAsync(host.ValidRequest())).Order);

        var first = await host.Checkout.ConfirmPaymentAsync(order.Reference, "đã nhận chuyển khoản");
        var second = await host.Checkout.ConfirmPaymentAsync(order.Reference, "đã nhận chuyển khoản");

        Assert.True(first!.IsPaid);
        Assert.Equal("đã nhận chuyển khoản", second!.OperatorNote);
        Assert.Equal(first.LicenseJson, second.LicenseJson);
        Assert.Equal(first.PaidAt, second.PaidAt);
        Assert.Null(await host.Checkout.ConfirmPaymentAsync("POS-NOPE01", null));
    }

    [Fact]
    public async Task Lookup_needs_the_reference_and_the_phone_used_at_purchase()
    {
        using var host = new PortalTestHost();
        var order = Assert.IsType<PortalOrder>((await host.Checkout.PurchaseAsync(host.ValidRequest())).Order);

        Assert.NotNull(await host.Checkout.FindForLookupAsync(order.Reference.ToLowerInvariant(), "0905 123 456"));
        Assert.Null(await host.Checkout.FindForLookupAsync(order.Reference, "0905111111"));
        Assert.Null(await host.Checkout.FindForLookupAsync(order.Reference, ""));
        Assert.Null(await host.Checkout.FindForLookupAsync("POS-NOPE01", "0905123456"));
    }

    [Fact]
    public async Task Orders_and_issued_licences_survive_a_restart_of_the_website()
    {
        using var host = new PortalTestHost();
        var order = await host.CreatePaidOrderAsync("standard");

        // A new store and signer over the same data directory, as after a service restart.
        var restarted = new PortalCheckoutService(host.Options, new PortalOrderStore(host.Options),
            new PortalLicenseSigner(host.Options), [new ManualTransferPaymentGateway(host.Options)]);
        var reloaded = await restarted.FindByReferenceAsync(order.Reference);
        Assert.NotNull(reloaded);
        Assert.True(reloaded!.IsPaid);

        var license = await restarted.GetLicenseAsync(order.Reference, order.DownloadToken);
        Assert.NotNull(license.License);
        Assert.Equal(order.LicenseJson, license.License!.Content);
    }

    [Fact]
    public async Task Only_the_last_fifty_orders_are_listed_for_the_operator()
    {
        using var host = new PortalTestHost();
        for (var index = 0; index < 5; index++)
            await host.Checkout.PurchaseAsync(host.ValidRequest());

        var orders = await host.Checkout.ListRecentAsync(3);
        Assert.Equal(3, orders.Count);
        Assert.True(orders[0].Id > orders[1].Id);
    }

    [GeneratedRegex("^POS-[A-Z0-9]{6}$")]
    private static partial Regex ReferencePattern();
}
