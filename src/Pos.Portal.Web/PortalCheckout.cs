using System.Security.Cryptography;
using System.Text;

namespace Pos.Portal.Web;

/// <summary>Buyer input from the purchase form. Prices never come from the browser.</summary>
/// <remarks>
/// Fields are nullable because the form binder assigns null to any control the browser did not post;
/// <see cref="PortalCheckoutService"/> normalises before validating or storing.
/// </remarks>
public sealed record PortalPurchaseRequest(
    string? PlanCode,
    string? BuyerName,
    string? BuyerPhone,
    string? BuyerEmail,
    string? OrganizationName);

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
    PortalLicenseSigner signer,
    IEnumerable<IPortalPaymentGateway> gateways)
{
    readonly IReadOnlyDictionary<string, IPortalPaymentGateway> _gateways = gateways
        .GroupBy(gateway => gateway.Name, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

    /// <summary>The gateway configured for this deployment, falling back to manual bank transfer.</summary>
    public IPortalPaymentGateway Gateway =>
        _gateways.TryGetValue(options.Provider, out var configured) ? configured : _gateways[PortalOptions.ManualProvider];

    public async Task<PortalPurchaseResult> PurchaseAsync(PortalPurchaseRequest request, CancellationToken cancellationToken = default)
    {
        // The browser can omit controls, so every field is trimmed and defaulted before it is used.
        var planCode = request.PlanCode?.Trim() ?? "";
        var buyerName = request.BuyerName?.Trim() ?? "";
        var buyerPhone = request.BuyerPhone?.Trim() ?? "";
        var buyerEmail = request.BuyerEmail?.Trim() ?? "";
        var organizationName = request.OrganizationName?.Trim() ?? "";
        var input = new PortalPurchaseRequest(planCode, buyerName, buyerPhone, buyerEmail, organizationName);

        var errors = new Dictionary<string, string>(Validate(input));
        var plan = PortalPlanCatalog.Find(planCode);
        if (plan is null) errors["plan"] = "Gói license không hợp lệ, vui lòng chọn lại.";

        var blockers = BlockerList();
        if (blockers.Count > 0)
            errors["form"] = string.Join(' ', blockers);

        if (errors.Count > 0 || plan is null)
            return new PortalPurchaseResult(null, null, errors, null);

        var order = await orders.CreateAsync(plan,
            buyerName,
            PortalOrderStore.NormalizePhone(buyerPhone),
            buyerEmail,
            organizationName,
            Gateway.Name,
            checkoutUrl: null);

        try
        {
            var payment = await Gateway.CreateAsync(order, cancellationToken);
            if (!string.IsNullOrWhiteSpace(payment.CheckoutUrl))
            {
                order.ProviderCheckoutUrl = payment.CheckoutUrl;
                await orders.UpdateAsync(order);
            }
            return new PortalPurchaseResult(order, payment, new Dictionary<string, string>(), null);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The order is kept so the operator can still confirm payment or re-send a link from /admin.
            return new PortalPurchaseResult(order, null, new Dictionary<string, string>(),
                $"Đã ghi nhận đơn {order.Reference} nhưng chưa tạo được link thanh toán ({exception.Message}). " +
                "Vui lòng liên hệ hỗ trợ kèm mã đơn để được gửi link hoặc thông tin chuyển khoản.");
        }
    }

    public IReadOnlyDictionary<string, string> Validate(PortalPurchaseRequest request)
    {
        var errors = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(request.BuyerName) || request.BuyerName!.Trim().Length < 2)
            errors["name"] = "Nhập tên người mua (ít nhất 2 ký tự).";

        var phone = PortalOrderStore.NormalizePhone(request.BuyerPhone);
        if (phone.Length is < 9 or > 11)
            errors["phone"] = "Nhập số điện thoại 9–11 số để tra cứu và nhận license.";

        if (!string.IsNullOrWhiteSpace(request.BuyerEmail)
            && (!request.BuyerEmail!.Contains('@') || !request.BuyerEmail.Contains('.')))
            errors["email"] = "Email không hợp lệ.";

        if (string.IsNullOrWhiteSpace(request.OrganizationName) || request.OrganizationName!.Trim().Length < 2)
            errors["organization"] = "Nhập tên quán hoặc tổ chức sẽ dùng license.";

        return errors;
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
