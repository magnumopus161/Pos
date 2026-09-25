using System.Security.Cryptography;
using System.Text;

namespace Pos.Portal.Web;

/// <summary>Result of starting a purchase: the stored order, where to pay, per-field errors and warnings.</summary>
public sealed record PortalPurchaseResult(
    PortalOrder? Order,
    PortalPaymentIntent? Payment,
    IReadOnlyDictionary<string, string> Errors,
    string? Warning)
{
    public bool Succeeded => Order is not null && Errors.Count == 0;
}

/// <summary>What the buyer (or the operator) gets back when a licence is requested.</summary>
public sealed record PortalLicenseDownload(string FileName, string Content, PortalOrder Order);

/// <summary>Outcome of a provider notification, used for logging and for the webhook response.</summary>
public enum PortalPaymentOutcome
{
    LicenseIssued,
    AlreadyPaid,
    AmountMismatch,
    UnknownOrder,
    NotSucceeded,
}

/// <summary>
/// The whole purchase workflow in one place: validate, record the order, ask the provider for a payment
/// link, then turn a confirmed payment into a signed licence. Nothing here trusts the browser: the amount
/// always comes from the published catalogue and payment always comes from a verified provider notification.
/// </summary>
public sealed class PortalCheckoutService(
    PortalOptions options,
    PortalOrderStore orders,
    PortalAccountStore accounts,
    PortalLicenseSigner signer,
    IEnumerable<IPortalPaymentGateway> gateways,
    PortalSubscriptionPriceSchedule? subscriptionPrices = null)
{
    readonly PortalSubscriptionPriceSchedule _subscriptionPrices = subscriptionPrices ?? new();
    readonly IReadOnlyDictionary<string, IPortalPaymentGateway> _gateways = gateways
        .GroupBy(gateway => gateway.Name, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

    /// <summary>The gateway configured for this deployment, falling back to manual bank transfer.</summary>
    public IPortalPaymentGateway Gateway =>
        _gateways.TryGetValue(options.Provider, out var configured) ? configured : _gateways[PortalOptions.ManualProvider];

    /// <summary>Internal billing preparation. Caller must bind accountId to an authenticated session;
    /// not exposed via the guest purchase form until mail verification and session/CSRF are available.</summary>
    public async Task<PortalPurchaseResult> PrepareSubscriptionAsync(
        PortalAccountStore accounts, string accountId, string planCode, string billingPeriod,
        string organizationName, string? subscriptionId = null, CancellationToken cancellationToken = default)
    {
        if (Gateway.Name != PortalOptions.PayOsProvider)
            throw new InvalidOperationException("Thuê bao chỉ hỗ trợ xác nhận tự động qua PayOS.");
        if (BlockerList().Count > 0) throw new InvalidOperationException("Chưa cấu hình cổng thanh toán và khóa ký.");
        var account = await accounts.FindVerifiedAsync(accountId)
            ?? throw new InvalidOperationException("Tài khoản chưa được xác minh.");
        var plan = PortalPlanCatalog.Find(planCode)
            ?? throw new InvalidOperationException("Gói thuê bao không hợp lệ.");
        if (billingPeriod is not ("monthly" or "yearly"))
            throw new InvalidOperationException("Kỳ thuê bao không hợp lệ.");
        var rate = _subscriptionPrices.ForPlan(plan.Code);
        if (string.IsNullOrWhiteSpace(organizationName) || organizationName.Trim().Length is < 2 or > 120)
            throw new InvalidOperationException("Tên quán phải có 2–120 ký tự.");
        if (!string.IsNullOrWhiteSpace(subscriptionId)
            && !await orders.IsSubscriptionOwnedByAsync(subscriptionId, account.Id))
            throw new InvalidOperationException("Thuê bao không thuộc tài khoản này.");
        var id = string.IsNullOrWhiteSpace(subscriptionId) ? Guid.NewGuid().ToString("N") : subscriptionId;
        var order = await orders.CreateAsync(plan, account.Email, "", account.Email,
            organizationName.Trim(), Gateway.Name, null, account.Id, id, billingPeriod,
            billingPeriod == "monthly" ? rate.Monthly : rate.Yearly);
        try
        {
            var payment = await Gateway.CreateAsync(order, cancellationToken);
            if (!string.IsNullOrWhiteSpace(payment.CheckoutUrl))
            {
                order.ProviderCheckoutUrl = payment.CheckoutUrl;
                await orders.SetCheckoutUrlAsync(order.ProviderOrderCode, payment.CheckoutUrl);
            }
            return new PortalPurchaseResult(await orders.FindByReferenceAsync(order.Reference) ?? order,
                payment, new Dictionary<string, string>(), null);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return new PortalPurchaseResult(order, null, new Dictionary<string, string>(),
                $"Đã lưu đơn {order.Reference} nhưng chưa tạo được link thanh toán ({exception.Message}).");
        }
    }

    /// <summary>Reasons the purchase step cannot run yet, shown instead of a payment button.</summary>
    public IReadOnlyList<string> BlockerList()
    {
        var blockers = new List<string>(options.PurchaseBlockers());
        if (signer.CanIssue && !VerifyKeyPairSafely(out var keyError)) blockers.Add(keyError!);
        return blockers;
    }

    bool VerifyKeyPairSafely(out string? error)
    {
        error = null;
        try
        {
            if (signer.VerifyKeyPair()) return true;
            error = "Khóa ký license không khớp khóa xác minh đã cấu hình trên app.";
            return false;
        }
        catch (Exception exception)
        {
            error = exception.Message;
            return false;
        }
    }

    /// <summary>Tra cứu đơn: the reference must be paired with the phone used at purchase.</summary>
    public async Task<PortalOrder?> FindForLookupAsync(string? reference, string? phone)
    {
        var order = await orders.FindByReferenceAsync(reference ?? "");
        if (order is null) return null;
        var normalized = PortalOrderStore.NormalizePhone(phone);
        if (normalized.Length < 9) return null;
        return string.Equals(order.BuyerPhone, normalized, StringComparison.Ordinal) ? order : null;
    }

    public async Task<PortalOrder?> FindByReferenceAsync(string? reference) =>
        await orders.FindByReferenceAsync(reference ?? "");

    /// <summary>Recent orders for the reconciliation page.</summary>
    public async Task<IReadOnlyList<PortalOrder>> ListRecentAsync(int take = 50) => await orders.ListAsync(take);

    /// <summary>
    /// Returns the licence file for a paid order. The download token is the buyer's secret; a missing or
    /// wrong token never reveals the licence, and an unpaid order never has one to reveal.
    /// </summary>
    public async Task<(PortalLicenseDownload? License, string? Error)> GetLicenseAsync(string? reference, string? token)
    {
        var order = await FindByReferenceAsync(reference);
        if (order is null) return (null, "Không tìm thấy đơn hàng.");
        if (!string.IsNullOrWhiteSpace(order.SubscriptionId) || !string.IsNullOrWhiteSpace(order.AccountId))
            return (null, "Licence thuê bao chỉ được tải từ tài khoản đã đăng nhập; chức năng này chưa mở.");
        if (!Collateral(order.DownloadToken, token)) return (null, "Link tải license không hợp lệ.");
        if (!order.IsPaid) return (null, "Đơn hàng chưa được xác nhận thanh toán.");

        try
        {
            var issued = await EnsureLicenseAsync(order);
            return (new PortalLicenseDownload($"lic-{order.Reference}.bblicense", issued.LicenseJson!, issued), null);
        }
        catch (Exception exception) when (exception is InvalidOperationException or InvalidDataException)
        {
            return (null, exception.Message);
        }
    }

    /// <summary>Internal account-scoped download. Public callers must derive accountId from an
    /// authenticated server session, never from a query/form body.</summary>
    public async Task<(string? Content, string? Error)> GetSubscriptionLicenseAsync(string accountId, string reference)
    {
        if (await accounts.FindVerifiedAsync(accountId) is null)
            return (null, "Cần đăng nhập tài khoản đã xác minh.");
        var period = await orders.FindOwnedPeriodAsync(accountId, reference);
        if (period is null) return (null, "Không tìm thấy licence kỳ của tài khoản.");
        return (period.LicenseJson, null);
    }

    /// <summary>Issues the licence once and stores it, so re-downloads and key rotation stay consistent.</summary>
    public async Task<PortalOrder> EnsureLicenseAsync(PortalOrder order)
    {
        if (!string.IsNullOrWhiteSpace(order.LicenseJson)) return order;

        var issuedAt = order.PaidAtUtc ?? DateTimeOffset.UtcNow;
        var json = signer.IssueLicenseFile(order, issuedAt);
        await orders.AttachLicenseAsync(order.Id, json, DateTimeOffset.UtcNow);
        return await orders.FindByReferenceAsync(order.Reference) ?? order;
    }

    /// <summary>Webhook path: verify, match the amount, mark paid once and issue the licence.</summary>
    public async Task<(PortalPaymentOutcome Outcome, string? Reference)> HandleNotificationAsync(string body, CancellationToken cancellationToken = default)
    {
        var notification = Gateway.ParseNotification(body);
        var order = await orders.FindByProviderOrderCodeAsync(notification.ProviderOrderCode);
        if (order is null) return (PortalPaymentOutcome.UnknownOrder, null);
        if (!string.IsNullOrWhiteSpace(order.SubscriptionId) || !string.IsNullOrWhiteSpace(order.BillingPeriod))
        {
            if (await accounts.FindVerifiedAsync(order.AccountId) is null || order.PaymentProvider != PortalOptions.PayOsProvider)
                throw new InvalidOperationException("Đơn thuê bao chưa gắn tài khoản xác minh và PayOS.");
            if (!notification.Succeeded) return (PortalPaymentOutcome.NotSucceeded, order.Reference);
            if (notification.AmountVnd != order.AmountVnd)
            {
                await orders.TryMarkAmountMismatchAsync(notification.ProviderOrderCode,
                    $"PayOS báo {notification.AmountVnd} đ, đơn kỳ {order.AmountVnd} đ.");
                return (PortalPaymentOutcome.AmountMismatch, order.Reference);
            }
            var alreadyPaid = order.IsPaid;
            await orders.CommitPaidPeriodAsync(notification.ProviderOrderCode, notification.AmountVnd,
                notification.PaymentLinkId, notification.TransactionReference, signer);
            return (alreadyPaid ? PortalPaymentOutcome.AlreadyPaid : PortalPaymentOutcome.LicenseIssued, order.Reference);
        }
        if (!notification.Succeeded) return (PortalPaymentOutcome.NotSucceeded, order.Reference);

        if (notification.AmountVnd != order.AmountVnd)
        {
            await orders.TryMarkAmountMismatchAsync(notification.ProviderOrderCode,
                $"Cổng thanh toán báo {notification.AmountVnd} đ, giá niêm yết {order.AmountVnd} đ.");
            return (PortalPaymentOutcome.AmountMismatch, order.Reference);
        }

        var newlyPaid = await orders.TryMarkPaidAsync(notification.ProviderOrderCode,
            notification.PaymentLinkId, notification.TransactionReference);
        var current = await orders.FindByReferenceAsync(order.Reference) ?? order;
        if (newlyPaid)
        {
            await EnsureLicenseAsync(current);
            return (PortalPaymentOutcome.LicenseIssued, order.Reference);
        }
        return (PortalPaymentOutcome.AlreadyPaid, order.Reference);
    }

    /// <summary>Operator reconciliation: confirm a bank transfer and issue the licence by hand.</summary>
    public async Task<PortalOrder?> ConfirmPaymentAsync(string? reference, string? note)
    {
        var order = await FindByReferenceAsync(reference);
        if (order is null) return null;
        if (!string.IsNullOrWhiteSpace(order.SubscriptionId) || !string.IsNullOrWhiteSpace(order.BillingPeriod))
            throw new InvalidOperationException("Chưa hỗ trợ xác nhận thuê bao qua checkout mua vĩnh viễn.");

        if (order.PaymentPending)
        {
            await orders.TryMarkPaidAsync(order.ProviderOrderCode, null, "operator-confirmed");
        }

        var current = await orders.FindByReferenceAsync(order.Reference) ?? order;
        if (!string.IsNullOrWhiteSpace(note))
        {
            current.OperatorNote = note.Trim();
            await orders.UpdateAsync(current);
        }
        return current.IsPaid ? await EnsureLicenseAsync(current) : current;
    }

    static bool Collateral(string? expected, string? provided) =>
        !string.IsNullOrWhiteSpace(expected) && !string.IsNullOrWhiteSpace(provided)
        && CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(provided.Trim()));
}
